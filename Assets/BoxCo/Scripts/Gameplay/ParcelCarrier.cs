using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Holds at most one parcel and turns intent into a request - and, for whatever is in the hands, is
    /// where the close look is decided (§10 «Осмотр»).
    ///
    /// It no longer changes anything itself. Each <c>RequestX</c> asks the host, the host runs the very same
    /// <c>CanX</c> as its validation, and the parcel's replicated placement is what moves the box on every
    /// machine including this one. The local check stays only to avoid asking for something obviously
    /// impossible - it is a prediction of the answer, never the answer.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParcelCarrier : MonoBehaviour
    {
        [Tooltip("Transform the carried parcel hangs off on other machines' view of this avatar. The player " +
                 "root, never the camera: the camera pitches when the player looks up or down, and a carried " +
                 "box would tilt with it. On the owner's own machine the hand is moved under their camera.")]
        [SerializeField] private Transform handParent;

        [SerializeField] private Vector3 handLocalPosition = new Vector3(0.35f, 0.8f, 0.8f);

        [Tooltip("Degrees of turn per pixel of mouse movement while looking closely at an item. Independent " +
                 "of the look sensitivity: turning a box over and turning your head are different gestures.")]
        [SerializeField] private float inspectSensitivity = 0.4f;

        // How often the size of what is held is measured again, in frames. It only changes when something
        // is added to or taken off a stack.
        private const int MeasureEveryFrames = 20;

        private Transform _hand;
        private Transform _eye;
        private Transform _arm;
        private Camera _eyeCamera;
        private NetworkPlayer _player;
        private ToolBelt _tools;
        private ThrowGauge _gauge;
        private HeldItemView _view;
        private BalanceConfig _balance;
        private float _chargeStartedAt = -1f;

        private HeldItemKind? _kind;
        private Transform _itemRoot;
        private Vector3 _centre;
        private float _side = 0.3f;
        private int _measuredFrame = -MeasureEveryFrames;
        private Quaternion _poseRotation = Quaternion.identity;
        private Quaternion _turn = Quaternion.identity;

        public Parcel Carried { get; private set; }
        public bool IsCarrying => Carried != null;

        /// <summary>Where a carried parcel hangs. Other machines need it to show what this player holds.</summary>
        public Transform Hand => _hand;

        /// <summary>
        /// Shorter than this and the drop key is a release, not a throw (§10). Read off the balance so it
        /// can be tuned after the tests the GDD asks for.
        /// </summary>
        private float TapSeconds => _balance != null ? Mathf.Max(0.05f, _balance.dropTapSeconds) : 0.25f;

        /// <summary>
        /// True while a throw is being wound up: the key has been held past a tap. Until then nothing is
        /// shown, so a tap never flashes the box across the screen and back.
        /// </summary>
        public bool IsCharging =>
            _chargeStartedAt >= 0f && IsCarrying && Time.unscaledTime - _chargeStartedAt >= TapSeconds;

        /// <summary>How far the wind-up has got, 0 to 1. It starts filling once the tap is over.</summary>
        public float Charge
        {
            get
            {
                if (_chargeStartedAt < 0f)
                {
                    return 0f;
                }

                float full = _balance != null ? Mathf.Max(0.05f, _balance.throwChargeSeconds) : 0.85f;
                return Mathf.Clamp01((Time.unscaledTime - _chargeStartedAt - TapSeconds) / full);
            }
        }

        /// <summary>
        /// True while the player is looking closely at what they hold (§10): the item is in the middle of
        /// the screen and the mouse turns it, not the head. The controller reads it to leave the camera
        /// alone and to stop jumping, and the interactor to stop reaching for anything else.
        /// </summary>
        public bool IsInspecting { get; private set; }

        /// <summary>What is in these hands, as far as how it is shown, or null for nothing.</summary>
        public HeldItemKind? HeldKind => _kind;

        /// <summary>
        /// How the player has turned what they hold, relative to the way the pose shows it. The box's
        /// version of this is the one thing that ties the close look to putting it down: the turn it lands
        /// at is chosen from it (<see cref="RankOrientations"/>).
        ///
        /// Replicated to the other players, a little at a time, so they see the box turned in the hands.
        /// </summary>
        public Quaternion HeldTurn => _turn;

        /// <summary>The turn the pose alone gives the item: carry tilt, close-look tilt, or in between.</summary>
        public Quaternion PoseRotation => _poseRotation;

        /// <summary>Called from replicated state rather than from input; the host has already decided.</summary>
        internal void SetCarried(Parcel parcel)
        {
            // Letting go of a box: it leaves the hand lid up, whatever tilt the pose gave it (§10 «Отпустить»:
            // a box keeps its top face on top). Done here because this runs on every machine just before the
            // parcel is put down or set loose, which keeps the turn about the upright and drops the rest.
            if (parcel == null && Carried != null)
            {
                Vector3 facing = Carried.transform.rotation * Vector3.forward;
                facing.y = 0f;
                Carried.transform.rotation = facing.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(facing.normalized, Vector3.up)
                    : Quaternion.Euler(0f, Carried.transform.eulerAngles.y, 0f);
            }

            Carried = parcel;

            // A box arrives in the hand facing front, however it was sitting on the shelf. Carrying over
            // its old rotation would look tidier and would be a lie: the turn is local, so every other
            // machine would keep showing the box the way it was, and no two screens would agree.
            _turn = Quaternion.identity;
            _itemRoot = null;
            IsInspecting = false;
            CancelCharge();
        }

        // -------------------------------------------------------------------------------------------------
        // The drop key: a tap lets go, a hold winds up a throw (§10).
        // -------------------------------------------------------------------------------------------------

        /// <summary>The drop key went down. What it means is only known once it comes up, or is held long enough.</summary>
        public void BeginPress()
        {
            if (IsCarrying && _chargeStartedAt < 0f)
            {
                _chargeStartedAt = Time.unscaledTime;
            }
        }

        /// <summary>Forgets a press with nothing done. Escape, a menu, a change of mind.</summary>
        public void CancelCharge()
        {
            _chargeStartedAt = -1f;
            _gauge?.Hide();
        }

        /// <summary>
        /// The drop key came up. Short: the box leaves the hands and falls, nothing more - the stack with
        /// it, and a fragile box unharmed. Long: it is thrown, at a speed that comes from how long the key
        /// was held and from what the box weighs, so a heavy box lands short of a light one thrown just as
        /// hard - which is how weight is read at all before the scales exist.
        /// </summary>
        public void EndPress(Vector3 direction)
        {
            if (_chargeStartedAt < 0f || !IsCarrying)
            {
                CancelCharge();
                return;
            }

            bool thrown = IsCharging;
            float charge = Charge;
            CancelCharge();

            if (!thrown)
            {
                RequestDrop();
                return;
            }

            float speed = _balance != null
                ? _balance.ThrowSpeed(charge, Carried.Mass)
                : Mathf.Lerp(2.5f, 9f, charge);
            RequestThrow(direction, speed);
        }

        // -------------------------------------------------------------------------------------------------
        // The close look.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Asks for the close look to be on or off, and says whether it is. Asked every frame with the state
        /// of the inspect key; the answer is no whenever there is nothing in the hands, or the drop key is
        /// down - a short press ends the look first and then lets go, a long one ends it and starts the
        /// wind-up (§10) - so neither needs a rule of its own.
        /// </summary>
        public bool SetInspectWanted(bool wanted)
        {
            IsInspecting = wanted && _kind.HasValue && _chargeStartedAt < 0f;
            return IsInspecting;
        }

        /// <summary>
        /// Turns what is held by a mouse movement, about the middle of it: the way the near face moves is the
        /// way the mouse moves. The stamp stays aimed at the eye; its drawing is selected with the wheel
        /// by the interactor.
        ///
        /// The turn is worked out on the screen and then expressed back in the item's own frame, so dragging
        /// right always turns the box to the right whatever it has already been turned to.
        /// </summary>
        public void Inspect(Vector2 delta)
        {
            if (!IsInspecting || !_kind.HasValue || _kind == HeldItemKind.Stamp || delta.sqrMagnitude <= 0f)
            {
                return;
            }

            Quaternion onScreen =
                Quaternion.AngleAxis(-delta.x * inspectSensitivity, Vector3.up)
                * Quaternion.AngleAxis(delta.y * inspectSensitivity, Vector3.right);

            _turn = Quaternion.Normalize(Quaternion.Inverse(_poseRotation) * onScreen * _poseRotation * _turn);
        }

        /// <summary>
        /// The four quarter turns, nearest to how the box is turned in the hands first (§10, §06).
        ///
        /// The turn read is the one the player chose - <see cref="HeldTurn"/>, seen from the way they are
        /// facing - and not the pose that shows it: how the carry tilts the box towards the camera, or how
        /// far through the close look it is, says nothing about how they want it to land. Both it and the
        /// direction they are standing in are handed over in the surface's own frame, because square means
        /// square to the shelf. The turn itself is local to this machine; what crosses the network is the
        /// one that was chosen.
        /// </summary>
        public void RankOrientations(StorageSurface surface, byte[] into)
        {
            if (Carried == null || surface == null)
            {
                for (byte i = 0; i < into.Length; i++)
                {
                    into[i] = i;
                }

                return;
            }

            Transform facing = _eye != null ? _eye : transform;
            Quaternion intoSurface = Quaternion.Inverse(surface.transform.rotation);
            Quaternion heldInWorld = Quaternion.Euler(0f, facing.eulerAngles.y, 0f) * _turn;
            Quaternion held = intoSurface * heldInWorld;

            // Back down the line of sight is where the player is standing, near enough: they are looking
            // at the shelf they are about to put this on.
            Vector3 toPlayer = intoSurface * -facing.forward;

            ParcelOrientation.Rank(held, toPlayer, into);
        }

        // -------------------------------------------------------------------------------------------------
        // Presentation.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Which kind of thing a player is holding, or null. Worked out from replicated state alone, so it
        /// answers the same for the player at this machine and for everyone else's avatar.
        /// </summary>
        public static HeldItemKind? KindHeldBy(NetworkPlayer player)
        {
            if (player == null)
            {
                return null;
            }

            if (player.Carrier != null && player.Carrier.Carried != null)
            {
                return HeldItemKind.Box;
            }

            GameSession session = GameSession.Instance;
            if (session == null)
            {
                return null;
            }

            int id = player.OwnerId;
            if (session.HolderOf(ToolKind.Stamp) == id)
            {
                return HeldItemKind.Stamp;
            }

            if (session.HolderOf(ToolKind.Rag) == id)
            {
                return HeldItemKind.Rag;
            }

            if (session.HolderOf(ToolKind.Knife) == id)
            {
                return HeldItemKind.Knife;
            }

            if (session.HolderOf(ToolKind.Mop) == id)
            {
                return HeldItemKind.Mop;
            }

            return session.RubbishCarriedBy(id) >= 0 ? HeldItemKind.Rubbish : (HeldItemKind?)null;
        }

        /// <summary>
        /// Another player's avatar, as far as this carrier is concerned: what they are holding, how far into
        /// the close look they are and how they have turned it. Called every frame by the avatar, since this
        /// component is switched off on every machine but its owner's.
        /// </summary>
        internal void ShowRemote(HeldItemKind? kind, Quaternion turn, float inspect01, DepotGreyboxConfig config)
        {
            SetKind(kind);
            _turn = turn;

            if (kind.HasValue && config != null)
            {
                HeldPose pose = config.HeldPoseOf(kind.Value);
                _poseRotation = Quaternion.Slerp(
                    Quaternion.Euler(pose.carryAngles), Quaternion.Euler(pose.inspectAngles), inspect01);
            }
            else
            {
                _poseRotation = Quaternion.identity;
            }

            ApplyHeldItemPose();
        }

        /// <summary>
        /// Lays what is held in the hand: turned about its own middle by the pose and the player's turn
        /// together. Everything held goes through here, whoever is looking - the item's own scripts never
        /// place it - which is what keeps the box in the middle of its stack and the stamp's drum facing the
        /// right way on every machine.
        /// </summary>
        internal void ApplyHeldItemPose()
        {
            if (_hand == null || !_kind.HasValue)
            {
                return;
            }

            if (_itemRoot == null)
            {
                _itemRoot = ResolveItemRoot();
                _measuredFrame = -MeasureEveryFrames;
            }

            if (_itemRoot == null || _itemRoot.parent != _hand)
            {
                return;
            }

            if (Time.frameCount - _measuredFrame >= MeasureEveryFrames)
            {
                _measuredFrame = Time.frameCount;
                HeldItemView.Measure(_itemRoot, out _centre, out _side);
            }

            Quaternion rotation = _poseRotation * _turn;
            _itemRoot.localRotation = rotation;
            _itemRoot.localPosition = -(rotation * _centre);
        }

        private void SetKind(HeldItemKind? kind)
        {
            if (kind == _kind)
            {
                return;
            }

            _kind = kind;
            _itemRoot = null;
            _turn = Quaternion.identity;
            IsInspecting = IsInspecting && kind.HasValue;
            _view?.Reset();
        }

        private Transform ResolveItemRoot()
        {
            switch (_kind)
            {
                case HeldItemKind.Box:
                    return Carried != null ? Carried.transform : null;

                case HeldItemKind.Stamp:
                    return ToolRoot(ToolKind.Stamp);
                case HeldItemKind.Rag:
                    return ToolRoot(ToolKind.Rag);
                case HeldItemKind.Knife:
                    return ToolRoot(ToolKind.Knife);
                case HeldItemKind.Mop:
                    return ToolRoot(ToolKind.Mop);

                case HeldItemKind.Rubbish:
                    GameSession session = GameSession.Instance;
                    RubbishKeeper keeper = RubbishKeeper.Instance;
                    int number = session != null && _player != null ? session.RubbishCarriedBy(_player.OwnerId) : -1;
                    Rubbish heap = keeper != null && number >= 0 ? keeper.Find((ushort)number) : null;
                    return heap != null ? heap.transform : null;
            }

            return null;
        }

        private static Transform ToolRoot(ToolKind kind)
        {
            SharedTool tool = SharedTool.Find(kind);
            return tool != null ? tool.transform : null;
        }

        private void LateUpdate()
        {
            // After the hand's parent has moved for the frame, so the item does not lag a frame behind the
            // camera it is attached to.
            if (_hand == null)
            {
                return;
            }

            EnsureView();
            SetKind(KindHeldBy(_player));

            // The item was taken off the player: by the host, by being dropped, by a menu. The look has no
            // item to be about any more.
            if (IsInspecting && (!_kind.HasValue || IsCharging))
            {
                IsInspecting = false;
            }

            bool charging = IsCharging;
            if (_view != null)
            {
                _view.Tick(_kind, _side, IsInspecting, charging);
                _poseRotation = _view.PoseRotation;
            }

            ApplyHeldItemPose();
            _view?.ApplyLayers();

            // Nothing in the hands, nothing on screen (§10): the arm exists only while it is holding
            // a tool - and it goes out of the way of the power bar. C201: never under a box, whose fitted
            // distance puts the hand inside it; the avatar others see keeps its own arm.
            if (_arm != null)
            {
                _arm.gameObject.SetActive(_kind.HasValue && _kind != HeldItemKind.Box && !charging);
            }

            if (charging && _gauge != null)
            {
                _gauge.Show(Carried, Charge);
            }
        }

        /// <summary>
        /// Moves the hand under the player's camera the first time this machine's own carrier runs. It is
        /// only ever enabled for the person sitting here, so every other avatar keeps its hand on its body -
        /// which is exactly the hand the rest of the crew see.
        /// </summary>
        private void EnsureView()
        {
            if (_view != null || _eyeCamera == null)
            {
                return;
            }

            DepotGreyboxConfig config = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Greybox
                : null;
            if (config == null)
            {
                return;
            }

            _view = HeldItemView.Create(_eyeCamera, _hand, config);
        }

        private void OnDisable()
        {
            IsInspecting = false;
        }

        private void Awake()
        {
            if (handParent == null)
            {
                Debug.LogError("[BOXCO] Parcel carrier has no hand parent assigned; falling back to itself.", this);
                handParent = transform;
            }

            _player = GetComponent<NetworkPlayer>();
            _balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;

            _hand = new GameObject("Hand").transform;
            _hand.SetParent(handParent, false);
            _hand.localPosition = handLocalPosition;
            _hand.localRotation = Quaternion.identity;

            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;
            if (theme != null)
            {
                _arm = HandKit.Build(_hand, theme, 0.6f);
                _arm.gameObject.SetActive(false);
                _gauge = ThrowGauge.Create(_hand, theme);
            }

            // The camera, for what the player is facing. Found rather than wired, because a reference that
            // has to be re-dragged after every restructure is one that will be missing one day.
            _eyeCamera = GetComponentInChildren<Camera>(true);
            _eye = _eyeCamera != null ? _eyeCamera.transform : null;
        }

        /// <summary>
        /// Hands hold one thing (§10): not a box while a tool is in them, and never two boxes. A tower
        /// is one thing - everything stacked on it comes along, which is the point of a tower.
        /// </summary>
        public bool CanPickUp(Parcel parcel)
        {
            return !IsCarrying && !HoldingTool && parcel != null && parcel.CanBeTaken(out string _);
        }

        /// <summary>True while a tool or a heap of rubbish is occupying these hands.</summary>
        public bool HoldingTool
        {
            get
            {
                // Through the belt rather than through what is shown: the jack fills the hands too, and is
                // not a held item as far as how it is drawn.
                _tools ??= GetComponent<ToolBelt>();
                return _tools != null && (_tools.HasTool || _tools.HasRubbish);
            }
        }

        /// <summary>Client id of the person at this machine, or -1 before their avatar exists.</summary>
        private static int LocalClientId => NetworkPlayer.Local != null ? NetworkPlayer.Local.OwnerId : -1;

        public void RequestPickUp(Parcel parcel)
        {
            // The local check is a courtesy that saves a pointless round trip; the host runs the same one and
            // its answer is the only one that counts. Showing the result immediately is not a shortcut past
            // that - it is a prediction the host can and will overturn.
            if (!CanPickUp(parcel))
            {
                return;
            }

            CoopTrace.Log(parcel, "pickup", "request", LocalClientId);
            parcel.PredictPlacement(ParcelPlacement.HeldBy(LocalClientId));
            parcel.ServerRequestPickUp();
        }

        /// <summary>
        /// Asks to put the carried stack where <see cref="StorageSurface.FindPlacement"/> said. Returns false
        /// without asking anyone when the client already knows it does not fit - the caller shows the refusal.
        /// Otherwise the placement is predicted at once, and the host runs the same check on what is sent:
        /// if it disagrees the box snaps back into the hands and the owner is told the same way.
        /// </summary>
        public bool RequestPlace(StorageSurface surface, StorageSurface.Placement placement)
        {
            if (!IsCarrying || surface == null || !placement.Fits
                || !SurfaceRegistry.Describe(surface, out SurfaceKind kind, out int surfaceId))
            {
                return false;
            }

            Parcel parcel = Carried;
            parcel.PredictPlacement(new ParcelPlacement
            {
                State = ParcelState.Parked,
                CarrierId = -1,
                SurfaceKind = kind,
                SurfaceId = surfaceId,
                CellX = placement.Origin.x,
                CellY = placement.Origin.y,
                Orientation = placement.Orientation
            });

            parcel.ServerRequestPlace(kind, surfaceId, placement.Origin.x, placement.Origin.y, placement.Orientation);
            return true;
        }

        /// <summary>
        /// Lets go (§10): the box, and everything stacked on it, leaves the hands where it is and falls
        /// under physics. No impulse, so a fragile box is not spoiled, and the tower is not broken apart.
        /// </summary>
        public void RequestDrop()
        {
            if (IsCarrying)
            {
                Parcel parcel = Carried;
                parcel.PredictPlacement(ParcelPlacement.Loose);
                parcel.MoveClearOf(_player, Facing);
                parcel.ServerRequestRelease(Vector3.zero, breakStack: false, Facing);
            }
        }

        public void RequestThrow(Vector3 direction, float speed)
        {
            if (IsCarrying)
            {
                // Only the leaving-the-hands part is predicted. The flight itself belongs to the host, and a
                // second simulation guessing at it would only have to be corrected.
                Parcel parcel = Carried;
                parcel.PredictPlacement(ParcelPlacement.Loose);
                parcel.MoveClearOf(_player, Facing);
                parcel.ServerRequestRelease(direction.normalized * speed, breakStack: true, Facing);
            }
        }

        /// <summary>Where the player is looking, for the host to start a released box in front of them.</summary>
        private Vector3 Facing => _eye != null ? _eye.forward : transform.forward;
    }
}
