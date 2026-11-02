using System.Collections.Generic;
using System.Linq;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Gameplay;
using BoxCo.UI;
using FishNet.Connection;
using FishNet.Component.Transforming;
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

        internal static NetworkPlayer SenderFor(NetworkBehaviour target, NetworkConnection sender)
        {
            if (sender == null || !sender.IsActive || !sender.IsAuthenticated || !target.Observers.Contains(sender))
            {
                return null;
            }
            NetworkPlayer player = Find(sender.ClientId);
            return player != null && player.Owner == sender ? player : null;
        }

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
        private readonly SyncVar<bool> _crouched = new SyncVar<bool>(false);

        // What other players are shown of the hands: whether this player is looking closely at what they hold,
        // and how they have turned it (§10 «Отображение для других игроков»). Zero is "not turned".
        private readonly SyncVar<bool> _inspecting = new SyncVar<bool>(false);
        private readonly SyncVar<uint> _heldTurn = new SyncVar<uint>(0);

        private PlayerController _controller;
        private CharacterController _capsule;
        private PlayerInteractor _interactor;
        private ParcelCarrier _carrier;
        private InteractionHud _hud;
        private GameObject _viewRoot;
        private Renderer[] _bodyRenderers;
        private Transform _headPivot;
        private Transform _bodyRoot;
        private Transform _armPivotLeft;
        private Transform _armPivotRight;
        private ushort _lastSentHeadAim = ushort.MaxValue;
        private bool _lastSentCrouched;
        private float _crouchVisual;
        private float _nextHeadAimSendTime;
        private bool _lastSentInspecting;
        private uint _lastSentHeldTurn;
        private float _nextHeldSendTime;

        // How far this machine has eased the avatar into holding something, into looking at it, and into
        // holding the jack's handle.
        private float _remoteHold;
        private float _remoteInspect;
        private float _remoteDrive;
        private Quaternion _remoteTurn = Quaternion.identity;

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
        internal bool Crouched => _crouched.Value;

        private int _crewSlot;
        private NetworkTransform _movementSync;
        private static readonly RaycastHit[] BumpHits = new RaycastHit[32];
        private static readonly Collider[] BumpContacts = new Collider[32];

        public override void OnStartServer()
        {
            base.OnStartServer();
            // Transport connection IDs keep increasing across reconnects. Reuse a slot in the room.
            _crewSlot = 0;
            while (Players.Values.Any(other => other != null && other != this && other._crewSlot == _crewSlot))
                _crewSlot++;
            Teleport(DepotGreyboxBuilder.CrewSpawn(Greybox, _crewSlot));
            _capsule = GetComponent<CharacterController>();
            _movementSync = GetComponent<NetworkTransform>();
            _movementSync.OnDataReceived += CheckRemoteBump;
            Players[OwnerId] = this;
            Debug.Log($"[BOXCO/NET] Player spawned on server: owner={OwnerId}.");
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _movementSync.OnDataReceived -= CheckRemoteBump;
            Debug.Log($"[BOXCO/NET] Player removed on server: owner={OwnerId}.");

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

            DetachHandScenery();
            Players.Remove(OwnerId);
        }

        // A remote avatar is advanced by NetworkTransform on the host, never by CharacterController.Move.
        // Test its received movement against the host's parcels, including a controller stopped at skin distance.
        private void CheckRemoteBump(NetworkTransform.TransformData previous, NetworkTransform.TransformData next)
        {
            GameSession session = GameSession.Instance;
            if (Owner.IsLocalClient || _capsule == null || session == null || session.JackState.Driver == OwnerId
                || previous.Tick == 0 || next.Tick <= previous.Tick
                || !StampPrint.IsFinite(previous.Position) || !StampPrint.IsFinite(next.Position)) return;
            Vector3 step = next.Position - previous.Position;
            float distance = step.magnitude;
            float dt = (float)((next.Tick - previous.Tick) * TimeManager.TickDelta);
            BalanceConfig balance = session.Balance;
            if (balance == null || distance <= 0f || distance > _capsule.height
                || distance > balance.sprintSpeed * dt + _capsule.skinWidth
                || new Vector2(step.x, step.z).magnitude < balance.stackBumpSpeed * dt - 0.005f) return;

            Vector3 centre = previous.Position + _capsule.center;
            float radius = _capsule.radius;
            Vector3 axis = Vector3.up * Mathf.Max(0f, _capsule.height * 0.5f - radius);
            int mask = Physics.DefaultRaycastLayers & ~HeldItemView.Mask;
            int hits = Physics.CapsuleCastNonAlloc(centre - axis, centre + axis, radius, step / distance,
                BumpHits, distance + _capsule.skinWidth, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++) Parcel.Bump(BumpHits[i].collider);
            centre += step;
            int contacts = Physics.OverlapCapsuleNonAlloc(centre - axis, centre + axis, radius, BumpContacts,
                mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < contacts; i++) Parcel.Bump(BumpContacts[i]);
        }

        private void DetachHandScenery()
        {
            // The avatar despawn can precede a release delta on a guest. Keep the stack and shared scenery alive.
            if (!IsServerStarted && _carrier != null && _carrier.Carried != null && _carrier.Carried.transform.IsChildOf(transform))
                _carrier.Carried.transform.SetParent(null, true);
            foreach (DroppedItemBody item in GetComponentsInChildren<DroppedItemBody>(true))
                item.transform.SetParent(null, true);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            DetachHandScenery();
            Debug.Log($"[BOXCO/NET] Player removed on client: owner={OwnerId}, local={IsOwner}.");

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
            Debug.Log($"[BOXCO/NET] Player spawned on client: owner={OwnerId}, local={IsOwner}.");

            gameObject.name = IsOwner ? "Player (local)" : $"Player (remote {OwnerId})";

            if (IsOwner)
            {
                Local = this;
            }

            _bodyRenderers = PlayerBodyBuilder.Build(transform, OwnerId, bodyHeight, bodyRadius);
            _capsule = GetComponent<CharacterController>();
            _headPivot = transform.Find("VisualRoot/HeadPivot");
            _bodyRoot = transform.Find("VisualRoot");
            _armPivotLeft = transform.Find("VisualRoot/ArmPivot_L");
            _armPivotRight = transform.Find("VisualRoot/ArmPivot_R");

            // The owner is inside their own head, so their body is only ever in the way. Everyone else needs
            // to be visible - that is the entire point of a co-op depot.
            foreach (Renderer renderer in _bodyRenderers)
            {
                renderer.enabled = !IsOwner;
            }
        }

        internal void EnableLocalGameplay()
        {
            gameObject.AddComponent<ToolBelt>();
            gameObject.AddComponent<JackDriver>();
            gameObject.AddComponent<PauseMenu>();
            SetLocalPartsEnabled(true);
            GameConsole.Local?.OnPlayerReady();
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
                    if (_controller.IsCrouched != _lastSentCrouched)
                    {
                        _lastSentCrouched = _controller.IsCrouched;
                        ServerSetCrouched(_lastSentCrouched);
                    }

                    ushort aim = PackHeadAim(_controller.HeadYaw, _controller.HeadPitch);
                    if (aim != _lastSentHeadAim && Time.unscaledTime >= _nextHeadAimSendTime)
                    {
                        BalanceConfig sendBalance = GameContext.Instance != null && GameContext.Instance.Registry != null
                            ? GameContext.Instance.Registry.Balance
                            : null;
                        float interval = sendBalance != null ? sendBalance.headAimSendInterval : 0.05f;
                        _nextHeadAimSendTime = Time.unscaledTime + Mathf.Max(0.05f, interval);
                        _lastSentHeadAim = aim;
                        ServerSetHeadAim(aim);
                    }
                }

                SendHeldState();
                return;
            }

            float yaw = (sbyte)(_headAim.Value & 0xff);
            float pitch = (sbyte)(_headAim.Value >> 8);
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            float smooth = balance != null ? balance.remoteHeadSmoothSeconds : 0.10f;
            float blend = smooth > 0f ? 1f - Mathf.Exp(-Time.deltaTime / smooth) : 1f;

            if (_bodyRoot != null && balance != null)
            {
                float seconds = Mathf.Max(0.01f, balance.crouchBlendSeconds);
                _crouchVisual = Mathf.MoveTowards(_crouchVisual, _crouched.Value ? 1f : 0f,
                    Time.deltaTime / seconds);
                float scale = Mathf.Lerp(1f, balance.crouchHeight / balance.playerHeight, _crouchVisual);
                _bodyRoot.localScale = new Vector3(1f, scale, 1f);
                if (_capsule != null)
                {
                    float height = _crouched.Value ? balance.crouchHeight : balance.playerHeight;
                    _capsule.height = height;
                    _capsule.center = Vector3.up * height * 0.5f;
                }
            }

            // Looking at what they hold up: the head tips down towards it, and follows its turning a little.
            float inspect = ShowHeldItem(blend);
            DepotGreyboxConfig config = Greybox;
            float tip = config != null ? config.remoteInspectHeadPitch * inspect : 0f;
            float follow = inspect * 0.15f * Mathf.DeltaAngle(0f, _remoteTurn.eulerAngles.y);

            Quaternion target = Quaternion.Euler(pitch + tip, yaw + follow, 0f);
            _headPivot.localRotation = Quaternion.Slerp(_headPivot.localRotation, target, blend);
        }

        /// <summary>
        /// The owner's side: tells the host whether they are looking closely at what they hold and how they
        /// have turned it, when either changes and no more often than the head is told. The final state is
        /// always sent, because the comparison is against what was last sent and not against the last frame.
        /// </summary>
        private void SendHeldState()
        {
            if (_carrier == null || Time.unscaledTime < _nextHeldSendTime)
            {
                return;
            }

            bool inspecting = _carrier.IsInspecting;
            uint turn = _carrier.HeldKind.HasValue ? PackTurn(_carrier.HeldTurn) : 0u;
            if (inspecting == _lastSentInspecting && turn == _lastSentHeldTurn)
            {
                return;
            }

            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            float interval = balance != null ? balance.headAimSendInterval : 0.05f;
            _nextHeldSendTime = Time.unscaledTime + Mathf.Max(0.05f, interval);
            _lastSentInspecting = inspecting;
            _lastSentHeldTurn = turn;
            ServerSetHeldState(inspecting, turn);
        }

        [ServerRpc]
        private void ServerSetHeldState(bool inspecting, uint turn)
        {
            _inspecting.Value = inspecting;
            _heldTurn.Value = turn;
        }

        /// <summary>
        /// Another player's hands, as this machine shows them: the item in the hand in front of the body, or
        /// - when they look at it closely - up at chest height with the arms raised a little more. Eased over
        /// the same fifth of a second the owner sees. Returns how far into the close look they are, 0 to 1.
        /// At the jack's handle both arms reach forward to the grip, whatever else.
        /// </summary>
        private float ShowHeldItem(float turnBlend)
        {
            DepotGreyboxConfig config = Greybox;
            if (_carrier == null || config == null)
            {
                return 0f;
            }

            HeldItemKind? kind = ParcelCarrier.KindHeldBy(this);
            float step = Time.deltaTime / Mathf.Max(0.02f, config.heldTransitionSeconds);
            _remoteHold = Mathf.MoveTowards(_remoteHold, kind.HasValue ? 1f : 0f, step);
            _remoteInspect = Mathf.MoveTowards(_remoteInspect, kind.HasValue && _inspecting.Value ? 1f : 0f, step);

            float inspect = _remoteInspect * _remoteInspect * (3f - 2f * _remoteInspect);
            _remoteTurn = Quaternion.Slerp(_remoteTurn, UnpackTurn(_heldTurn.Value), turnBlend);

            if (_carrier.Hand != null)
            {
                _carrier.Hand.localPosition = Vector3.Lerp(config.remoteCarryHand, config.remoteInspectHand, inspect);
            }

            _carrier.ShowRemote(kind, _remoteTurn, inspect, config);

            // Both arms for a box, which takes two hands; the right one alone for anything else.
            float raise = Mathf.Lerp(config.remoteCarryArmPitch, config.remoteInspectArmPitch, inspect) * _remoteHold;

            // Both hands on the jack's handle (§10.2 «Отображение для других игроков»): the body itself is
            // already at the handle's end and facing along it, because the driver's machine put it there.
            GameSession session = GameSession.Instance;
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            bool driving = session != null && session.JackState.Driver == OwnerId;
            _remoteDrive = Mathf.MoveTowards(_remoteDrive, driving ? 1f : 0f, step);
            float grip = (balance != null ? balance.jackDriverArmPitch : 40f) * _remoteDrive;

            if (_armPivotRight != null)
            {
                _armPivotRight.localRotation = Quaternion.Euler(-Mathf.Max(raise, grip), 0f, 0f);
            }

            if (_armPivotLeft != null)
            {
                float left = kind == HeldItemKind.Box ? raise : 0f;
                _armPivotLeft.localRotation = Quaternion.Euler(-Mathf.Max(left, grip), 0f, 0f);
            }

            return inspect;
        }

        // A quaternion in 32 bits: which component is largest, then the other three at ten bits each. The
        // largest one is rebuilt from them, because the four of a unit quaternion are not independent. A
        // valid turn never packs to zero, so zero stands for "not turned".
        private const float PackRange = 0.70710678f;

        private static uint PackTurn(Quaternion turn)
        {
            turn = Quaternion.Normalize(turn);
            var c = new Vector4(turn.x, turn.y, turn.z, turn.w);

            int largest = 0;
            for (int i = 1; i < 4; i++)
            {
                if (Mathf.Abs(c[i]) > Mathf.Abs(c[largest]))
                {
                    largest = i;
                }
            }

            float sign = c[largest] < 0f ? -1f : 1f;
            uint packed = (uint)largest << 30;
            int shift = 20;
            for (int i = 0; i < 4; i++)
            {
                if (i == largest)
                {
                    continue;
                }

                float v = Mathf.Clamp(c[i] * sign, -PackRange, PackRange) / PackRange;
                packed |= (uint)Mathf.RoundToInt((v * 0.5f + 0.5f) * 1023f) << shift;
                shift -= 10;
            }

            return packed;
        }

        private static Quaternion UnpackTurn(uint packed)
        {
            if (packed == 0)
            {
                return Quaternion.identity;
            }

            int largest = (int)(packed >> 30);
            var c = Vector4.zero;
            float sumSquares = 0f;
            int shift = 20;
            for (int i = 0; i < 4; i++)
            {
                if (i == largest)
                {
                    continue;
                }

                float v = (((packed >> shift) & 1023u) / 1023f - 0.5f) * 2f * PackRange;
                c[i] = v;
                sumSquares += v * v;
                shift -= 10;
            }

            c[largest] = Mathf.Sqrt(Mathf.Max(0f, 1f - sumSquares));
            return new Quaternion(c.x, c.y, c.z, c.w);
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
            if (balance != null && GameSession.Instance != null && GameSession.Instance.JackState.Driver == OwnerId)
            {
                // The transmitted head is body-relative; the driver looks relative to the chassis.
                float steer = GameSession.Instance.JackState.Steer;
                left = balance.jackLookYaw + steer;
                right = balance.jackLookYaw - steer;
                up = balance.jackLookUp - balance.jackCameraPitch;
                down = balance.jackCameraPitch + balance.jackLookDown;
            }

            float yaw = Mathf.Clamp((sbyte)(aim & 0xff), -left, right);
            float pitch = Mathf.Clamp((sbyte)(aim >> 8), -up, down);
            _headAim.Value = PackHeadAim(yaw, pitch);
        }

        [ServerRpc]
        private void ServerSetCrouched(bool crouched)
        {
            _crouched.Value = crouched;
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

    internal static class CoopTrace
    {
        internal static void Log(NetworkBehaviour target, string action, string stage, int actor, string detail = "")
        {
            string role = target.IsServerStarted ? "host" : "guest";
            Debug.Log($"[BOXCO/NET] role={role} action={action} object={target.ObjectId} actor={actor} stage={stage} {detail}");
        }
    }
}
