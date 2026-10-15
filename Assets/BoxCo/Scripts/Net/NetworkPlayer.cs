using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Gameplay;
using BoxCo.UI;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace BoxCo.Net
{
    /// <summary>
    /// Decides which parts of a player avatar belong to the person sitting in front of this machine.
    ///
    /// Everything that reads input, owns the camera or draws to the screen exists once per game, not once per
    /// avatar. A remote player is a body that moves; a local player is a body plus a camera, a controller and
    /// a HUD. Getting this wrong shows up immediately as two audio listeners and a camera that follows
    /// somebody else.
    ///
    /// Movement stays client authoritative: this is co-op, nobody is cheating, and running the host's
    /// simulation of your own legs would add latency to the one thing that must never have any.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkPlayer : NetworkBehaviour
    {
        /// <summary>
        /// Every avatar in the session by client id. Replicated parcel state names its carrier with a
        /// number, and this is what turns that number back into a pair of hands.
        /// </summary>
        private static readonly Dictionary<int, NetworkPlayer> Players = new Dictionary<int, NetworkPlayer>();

        public static NetworkPlayer Find(int clientId) =>
            Players.TryGetValue(clientId, out NetworkPlayer player) ? player : null;

        /// <summary>Every avatar in the session. The host reads their replicated positions off this.</summary>
        public static IEnumerable<NetworkPlayer> All => Players.Values;

        /// <summary>The avatar belonging to the person at this machine, or null before one spawns.</summary>
        public static NetworkPlayer Local { get; private set; }

        /// <summary>Says something to whoever is sitting here. Refusals from the host arrive this way.</summary>
        public static void LocalNotice(string message)
        {
            if (Local != null && Local._hud != null)
            {
                Local._hud.ShowNotice(message);
            }
        }

        /// <summary>
        /// What this player is called in the report. A placeholder: the connection number is the only name
        /// the host has until there is a lobby or a Steam identity to ask, and it changes between sessions,
        /// so nothing may ever store it.
        /// </summary>
        public static string NameFor(int clientId) =>
            clientId < 0 ? "Ничья" : $"Игрок {clientId + 1}";

        /// <summary>Host side: says something to this one player and nobody else.</summary>
        public void Notice(string message)
        {
            if (IsServerStarted && Owner != null)
            {
                TargetNotice(Owner, message);
            }
        }

        [TargetRpc]
        private void TargetNotice(NetworkConnection connection, string message)
        {
            LocalNotice(message);
        }

        [Header("Placeholder body")]
        [SerializeField] private float bodyHeight = 1.8f;
        [SerializeField] private float bodyRadius = 0.35f;

        private readonly SyncVar<ushort> _headAim = new SyncVar<ushort>(0);

        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private ParcelCarrier _carrier;
        private InteractionHud _hud;
        private GameObject _viewRoot;
        private Renderer[] _bodyRenderers;
        private Transform _headPivot;
        private ushort _lastSentHeadAim = ushort.MaxValue;
        private float _nextHeadAimSendTime;

        private void Awake()
        {
            // Found rather than wired: the prefab is assembled by hand in the editor, and four inspector
            // references that must be re-dragged after every restructure are four chances to ship a broken
            // avatar.
            _controller = GetComponent<PlayerController>();
            _interactor = GetComponent<PlayerInteractor>();
            _carrier = GetComponent<ParcelCarrier>();
            _hud = GetComponent<InteractionHud>();

            Camera view = GetComponentInChildren<Camera>(true);
            _viewRoot = view != null ? view.gameObject : null;

            // Off until ownership is known, so a remote avatar never grabs the camera for a frame.
            SetLocalPartsEnabled(false);
        }

        public ParcelCarrier Carrier => _carrier;

        public override void OnStartServer()
        {
            base.OnStartServer();
            Players[OwnerId] = this;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();

            // A player who drops out must not take a parcel with them. The box falls where they stood, which
            // is both the least surprising outcome and the only one that leaves the cargo recoverable.
            if (_carrier != null && _carrier.Carried != null)
            {
                Parcel abandoned = _carrier.Carried;
                _carrier.SetCarried(null);
                abandoned.ServerRelease(Vector3.zero);
            }

            // And the mop goes back on its hook rather than leaving with them.
            GameSession.Instance?.ServerReleaseToolsOf(OwnerId);

            Players.Remove(OwnerId);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();

            if (Local == this)
            {
                Local = null;
            }

            if (!IsServerStarted)
            {
                Players.Remove(OwnerId);
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Players[OwnerId] = this;

            SetLocalPartsEnabled(IsOwner);
            gameObject.name = IsOwner ? "Player (local)" : $"Player (remote {OwnerId})";

            if (IsOwner)
            {
                Local = this;
                gameObject.AddComponent<ToolBelt>();

                // Added here rather than authored on the prefab: it is meaningless on a remote avatar, and a
                // component that must be dragged on by hand is a component that will be missing one day.
                gameObject.AddComponent<PauseMenu>();
            }

            _bodyRenderers = PlayerBodyBuilder.Build(transform, OwnerId, bodyHeight, bodyRadius);
            _headPivot = transform.Find("VisualRoot/HeadPivot");

            if (IsOwner)
            {
                PlaceOnArrival();
            }

            // The owner is inside their own head, so their body is only ever in the way. Everyone else needs
            // to be visible - that is the entire point of a co-op depot.
            foreach (Renderer renderer in _bodyRenderers)
            {
                renderer.enabled = !IsOwner;
            }
        }

        private void LateUpdate()
        {
            if (!IsClientStarted || _headPivot == null)
            {
                return;
            }

            if (IsOwner)
            {
                if (_controller != null)
                {
                    ushort aim = PackHeadAim(_controller.HeadYaw, _controller.HeadPitch);
                    if (aim != _lastSentHeadAim && Time.unscaledTime >= _nextHeadAimSendTime)
                    {
                        BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                            ? GameContext.Instance.Registry.Balance
                            : null;
                        float interval = balance != null ? balance.headAimSendInterval : 0.05f;
                        _nextHeadAimSendTime = Time.unscaledTime + Mathf.Max(0.05f, interval);
                        _lastSentHeadAim = aim;
                        ServerSetHeadAim(aim);
                    }
                }

                return;
            }

            float yaw = (sbyte)(_headAim.Value & 0xff);
            float pitch = (sbyte)(_headAim.Value >> 8);
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            float smooth = balance != null ? balance.remoteHeadSmoothSeconds : 0.10f;
            float blend = smooth > 0f ? 1f - Mathf.Exp(-Time.deltaTime / smooth) : 1f;
            Quaternion target = Quaternion.Euler(pitch, yaw, 0f);
            _headPivot.localRotation = Quaternion.Slerp(_headPivot.localRotation, target, blend);
        }

        private static ushort PackHeadAim(float yaw, float pitch)
        {
            byte packedYaw = unchecked((byte)(sbyte)Mathf.RoundToInt(yaw));
            byte packedPitch = unchecked((byte)(sbyte)Mathf.RoundToInt(pitch));
            return (ushort)(packedYaw | packedPitch << 8);
        }

        [ServerRpc]
        private void ServerSetHeadAim(ushort aim)
        {
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            float left = balance != null ? balance.headYawLeft : 80f;
            float right = balance != null ? balance.headYawRight : 80f;
            float up = balance != null ? balance.headPitchUp : 60f;
            float down = balance != null ? balance.headPitchDown : 70f;
            float yaw = Mathf.Clamp((sbyte)(aim & 0xff), -left, right);
            float pitch = Mathf.Clamp((sbyte)(aim >> 8), -up, down);
            _headAim.Value = PackHeadAim(yaw, pitch);
        }

        /// <summary>
        /// Puts a newly spawned player where the session currently is.
        ///
        /// Somebody arriving before the shift starts belongs in the waiting room; somebody who joined halfway
        /// through a day belongs on the depot floor, because the room they missed has nothing in it and no
        /// way out. One check, and late joining needs no special case anywhere else.
        /// </summary>
        private void PlaceOnArrival()
        {
            GameSession session = GameSession.Instance;
            bool aboard = session == null
                          || session.Phase == ShiftPhase.Idle
                          || session.Phase == ShiftPhase.Waiting
                          || session.Phase == ShiftPhase.TrainArriving;

            Teleport(aboard
                ? DepotGreyboxBuilder.WaitingStand(Greybox, OwnerId)
                : DepotGreyboxBuilder.CrewSpawn(Greybox, OwnerId));
        }

        /// <summary>
        /// A character controller writes the transform every frame it is enabled, so setting a position
        /// underneath one is undone before it is ever drawn. Switching it off around the move is the
        /// documented way, and the only one that survives a teleport of any distance.
        /// </summary>
        private void Teleport(Vector3 position)
        {
            var controller = GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = false;
                transform.position = position;
                controller.enabled = true;
                return;
            }

            transform.position = position;
        }

        private static DepotGreyboxConfig Greybox =>
            GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Greybox
                : null;

        private void SetLocalPartsEnabled(bool enabled)
        {
            if (_viewRoot != null)
            {
                _viewRoot.SetActive(enabled);
            }

            if (_controller != null)
            {
                _controller.enabled = enabled;
            }

            if (_interactor != null)
            {
                _interactor.enabled = enabled;
            }

            if (_carrier != null)
            {
                _carrier.enabled = enabled;
            }

            if (_hud != null)
            {
                _hud.enabled = enabled;
            }
        }
    }
}
