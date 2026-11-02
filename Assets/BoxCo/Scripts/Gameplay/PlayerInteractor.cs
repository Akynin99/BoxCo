using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using BoxCo.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Turns what the player is looking at into a prompt and an action. One ray, one target, one verb -
    /// there is no inventory, no context wheel and no second interact key, because the game asks players to
    /// do this several hundred times per shift.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ParcelCarrier))]
    public sealed class PlayerInteractor : MonoBehaviour
    {
        [SerializeField] private Transform aimSource;

        [Tooltip("Thickness of the aim probe. A hairline ray from eye height barely catches a box on the " +
                 "floor, and the player would have to stare straight down to pick anything up.")]
        [SerializeField] private float aimRadius = 0.12f;

        [Tooltip("How far ahead of the camera the probe starts, so it never begins inside the player.")]
        [SerializeField] private float aimSkin = 0.25f;

        [SerializeField] private LayerMask hitMask = ~0;

        // How far in front of the player a dropped heap of film lands. Inside the host's reach check.
        private const float RubbishDropDistance = 0.7f;

        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private BalanceConfig _balance;
        private FurnitureMover _mover;
        private ToolBelt _tools;
        private JackDriver _driver;
        private SharedTool _stamp;
        private bool _rollingDrum;
        private int _drumAt;
        private float _drumScroll;
        private bool _stampSelectionPending;
        private Camera _aimCamera;

        private InputAction _interactAction;
        private InputAction _releaseAction;
        private InputAction _refuseAction;
        private InputAction _inspectAction;
        private InputAction _lookAction;
        private PlacementGhost _ghost;
        private IInteractable _target;
        private Parcel _highlighted;
        private Puddle _mopping;

        public ParcelCarrier Carrier { get; private set; }

        /// <summary>
        /// The parcel under the crosshair, whatever the aim actually resolved to. Aiming at a box while
        /// carrying resolves to that box's top face, and the player still means the box.
        /// </summary>
        public Parcel Focus { get; private set; }

        /// <summary>Whatever the crosshair is on and answering, or null.</summary>
        public IInteractable Target => _target;

        /// <summary>Where the aim ray met the world this frame; the far end when it hit nothing.</summary>
        /// <summary>Where the aim comes from - lent to the furniture mover, which casts its own ray.</summary>
        public Transform AimSource => aimSource;

        public InputAction InteractAction => _interactAction;
        public InputAction DropAction => _releaseAction;
        public InputAction InspectAction => _inspectAction;

        public Vector3 AimPoint { get; private set; }

        /// <summary>Which way the surface under the crosshair faces. A stamp needs it to find the face.</summary>
        public Vector3 AimNormal { get; private set; }

        /// <summary>The camera-centred ray, before the general interaction probe adds its skin.</summary>
        public Ray MarkRay => new Ray(_aimCamera != null ? _aimCamera.transform.position : aimSource.position,
            _aimCamera != null ? _aimCamera.transform.forward : aimSource.forward);

        public byte SelectedStampSlot => _rollingDrum ? (byte)_drumAt : (GameSession.Instance?.StampSlot ?? (byte)0);

        /// <summary>
        /// A mop or another tool is in these hands, so nothing else can be.
        ///
        /// The belt is looked up on demand rather than in Awake: it is added to the avatar only once
        /// ownership is known, which is later than this component wakes up.
        /// </summary>
        public bool HoldingTool => Belt != null && Belt.HasTool;

        /// <summary>Which tool, if any.</summary>
        public ToolKind? HeldTool => Belt != null ? Belt.Held : null;

        /// <summary>A tool or rubbish in the hands: nothing else can be picked up.</summary>
        public bool HandsBusy => HoldingTool || (Belt != null && Belt.HasRubbish);

        /// <summary>The heap of film this player is carrying, or null.</summary>
        public Rubbish CarriedRubbish
        {
            get
            {
                GameSession session = GameSession.Instance;
                RubbishKeeper keeper = RubbishKeeper.Instance;
                NetworkPlayer me = NetworkPlayer.Local;
                if (session == null || keeper == null || me == null)
                {
                    return null;
                }

                int number = session.RubbishCarriedBy(me.OwnerId);
                return number >= 0 ? keeper.Find((ushort)number) : null;
            }
        }

        /// <summary>
        /// A nearby pallet that still needs to be lowered before using the skip.
        /// </summary>
        public Pallet NearbyLiftedPallet
        {
            get
            {
                GameSession session = GameSession.Instance;
                PalletKeeper keeper = PalletKeeper.Instance;
                if (session == null || keeper == null || session.JackState.LoadKind != JackLoadKind.Pallet)
                {
                    return null;
                }

                Pallet pallet = keeper.Find(session.JackState.Load);
                if (pallet == null)
                {
                    return null;
                }

                Vector3 gap = pallet.transform.position - transform.position;
                gap.y = 0f;
                float reach = _balance != null ? _balance.interactReach : 1.8f;
                return gap.magnitude <= reach + pallet.Footprint.z ? pallet : null;
            }
        }

        private ToolBelt Belt => _tools ??= GetComponent<ToolBelt>();

        // Added to the avatar once ownership is known, later than this wakes up, so looked up on demand.
        private JackDriver Driver => _driver != null ? _driver : _driver = GetComponent<JackDriver>();

        /// <summary>What the on-screen prompt should say, or null when there is nothing to offer.</summary>
        public string Prompt { get; private set; }

        private void Awake()
        {
            Carrier = GetComponent<ParcelCarrier>();
            _aimCamera = GetComponentInChildren<Camera>(true);
            _balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;

            if (aimSource == null)
            {
                Debug.LogError("[BOXCO] Player interactor has no aim source assigned.", this);
                aimSource = transform;
            }

            _ghost = PlacementGhost.Create();
            _mover = FurnitureMover.Ensure(gameObject);
        }

        private void OnEnable()
        {
            InputActionAsset actions = InputSystem.actions;
            if (actions == null)
            {
                Debug.LogError("[BOXCO] No project wide input actions asset assigned in project settings.", this);
                enabled = false;
                return;
            }

            _interactAction = actions.FindAction("Player/Interact");
            _releaseAction = actions.FindAction("Player/Drop");
            _refuseAction = actions.FindAction("Player/Refuse");
            _inspectAction = actions.FindAction("Player/Inspect");

            // The same delta the camera uses. Read here rather than off the mouse directly so that
            // inspecting keeps working for anything the look is ever bound to.
            _lookAction = actions.FindAction("Player/Look");
        }

        private void OnDisable()
        {
            if (_ghost != null)
            {
                _ghost.Hide();
            }

            // Opening the pause menu switches this component off, and if that happened mid-look the flag
            // would still be set when it came back - leaving the camera locked with nothing holding it.
            Carrier.SetInspectWanted(false);
            _rollingDrum = false;
            _drumScroll = 0f;

            if (_mopping != null)
            {
                _mopping.StopCleaning();
                _mopping = null;
            }

            // A wind-up left running while the menu is open would fire the moment the key came back.
            Carrier.CancelCharge();

            // A remote player's interactor is disabled the moment it spawns, and a parcel left glowing
            // because of it would glow on everyone's screen.
            SetFocus(null);
        }

        private void Update()
        {
            // Furniture in the hands, so to speak: while the ghost is out it takes the aim and the keys,
            // and nothing else in the world is a target until it is set down or let go.
            if (_mover != null && _mover.IsMoving)
            {
                _target = null;
                _mover.Tick();
                Prompt = _mover.Prompt;
                return;
            }

            // At the jack's handle the hands are on it and the eyes are on the forks: nothing is a target,
            // the keys belong to the driving, and Q does nothing (§10.2). Including the frame the handle was
            // taken or let go of, so the click that did it is not used twice.
            JackDriver driver = Driver;
            if (driver != null && driver.OwnsInputThisFrame)
            {
                _target = null;
                SetFocus(null);
                _ghost.Hide();
                Prompt = driver.Prompt;
                return;
            }

            UpdateInspect();
            UpdateTarget();

            // Nothing else in the world can be reached while looking closely at what is in the hands (§10).
            if (_interactAction != null && _interactAction.WasPressedThisFrame() && !Carrier.IsInspecting)
            {
                Activate();
            }

            UpdateMopping();

            // Its own key rather than the context action. Refusing somebody costs reputation and cannot be
            // taken back, and the interact button gets pressed several hundred times a day a metre from
            // the queue.
            if (_refuseAction != null && _refuseAction.WasPressedThisFrame() && !Carrier.IsInspecting
                && _target is Customer customer)
            {
                customer.RequestRefuse();
            }

            UpdateThrow();
        }

        /// <summary>
        /// Keeps a mop going while the key is down and the aim has not wandered.
        ///
        /// The interact key is a press everywhere else in the game, and this is the one thing that takes
        /// a moment - so the press starts it and this keeps it alive. Look away or let go and it stops
        /// where it stood, because a half-mopped puddle that finished itself would be a lie.
        /// </summary>
        private void UpdateMopping()
        {
            bool holding = _interactAction != null && _interactAction.IsPressed();
            var aimed = _target as Puddle;

            if (_mopping != null && (_mopping != aimed || !holding || !Carrier.HoldingTool))
            {
                _mopping.StopCleaning();
                _mopping = null;
            }

            if (aimed != null && holding && Carrier.HoldingTool)
            {
                _mopping = aimed;
                aimed.KeepCleaning();
            }
        }

        /// <summary>
        /// Holding the inspect key is the close look at whatever is in the hands (§10): the item comes to the
        /// middle of the screen and the mouse turns it instead of the head. It costs nothing when the hands
        /// are empty - the carrier simply says no - so there is no need to explain why it sometimes works.
        ///
        /// The camera stands still while it is held, because the mouse cannot be doing both, and a box you
        /// can only examine while the room spins is no use for reading the name off a label.
        /// </summary>
        private void UpdateInspect()
        {
            bool wanted = _inspectAction != null && _inspectAction.IsPressed();
            bool inspecting = Carrier.SetInspectWanted(wanted);
            Vector2 delta = _lookAction != null ? _lookAction.ReadValue<Vector2>() : Vector2.zero;

            if (HeldTool == ToolKind.Stamp)
            {
                UpdateDrum();
                return;
            }

            _rollingDrum = false;
            _drumScroll = 0f;

            if (inspecting)
            {
                Carrier.Inspect(delta);
            }
        }

        /// <summary>
        /// The wheel selects drawings in either direction, in the carry pose and the close look.
        /// Preview stays local until the host accepts the selection; only the host writes the shared slot.
        /// </summary>
        private void UpdateDrum()
        {
            SharedTool stamp = Stamp;
            if (stamp == null)
            {
                return;
            }

            GameSession session = GameSession.Instance;
            int slots = _balance != null ? Mathf.Clamp(_balance.stampSlots, 1, Visual.StampSlots.MaxSlots) : 1;

            if (!_rollingDrum)
            {
                _rollingDrum = true;
                _drumAt = session != null ? session.StampSlot : 0;
                _stampSelectionPending = false;
            }

            if (_stampSelectionPending && session != null && session.StampSlot == _drumAt)
            {
                _stampSelectionPending = false;
            }

            if (!_stampSelectionPending && session != null)
            {
                _drumAt = session.StampSlot;
            }

            float scroll = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
            _drumScroll += scroll / (Mathf.Abs(scroll) >= 20f ? 120f : 1f);
            int steps = (int)_drumScroll;
            if (steps != 0)
            {
                _drumScroll -= steps;
                _drumAt = ((_drumAt + steps) % slots + slots) % slots;
                _stampSelectionPending = true;
                session?.RequestStampSlot((byte)_drumAt);
            }

            stamp.ShowSlot(_drumAt);
        }

        /// <summary>The depot's one stamp, found once and remembered.</summary>
        private SharedTool Stamp => _stamp != null ? _stamp : _stamp = SharedTool.Find(ToolKind.Stamp);

        /// <summary>
        /// The drop key (§10). Tapped, it lets go: a box leaves the hands where it is and falls, a heap of
        /// film is dropped in front of the player. Held past the tap, a box winds up a throw and is thrown
        /// when the key comes up; things that cannot be thrown ignore the hold - the film is already on the
        /// floor by then, and a tool has only its bracket.
        /// </summary>
        private void UpdateThrow()
        {
            if (_releaseAction == null)
            {
                return;
            }

            if (_releaseAction.WasPressedThisFrame())
            {
                if (Carrier.IsCarrying)
                {
                    Carrier.BeginPress();
                }
                else if (CarriedRubbish != null)
                {
                    DropRubbishAhead();
                }
            }

            if (_releaseAction.WasReleasedThisFrame())
            {
                Carrier.EndPress(aimSource.forward);
            }
        }

        /// <summary>
        /// Puts the film down just in front of the player's feet. It has no home, and that is the point of
        /// it: dropped anywhere but the bin, it stays anywhere but the bin.
        /// </summary>
        private void DropRubbishAhead()
        {
            Rubbish rubbish = CarriedRubbish;
            if (rubbish == null)
            {
                return;
            }

            Vector3 ahead = aimSource.forward;
            ahead.y = 0f;
            ahead = ahead.sqrMagnitude > 0.0001f ? ahead.normalized : transform.forward;

            GameSession.Instance?.RequestDropRubbish(
                rubbish.Number, transform.position + ahead * RubbishDropDistance, transform.eulerAngles.y);
        }

        /// <summary>
        /// Called when a placement was refused, by this machine's own check or by the host's: the ghost
        /// shakes and goes red, and one dull sound plays here and nowhere else (§10). No words.
        /// </summary>
        public void ShowPlacementRefused()
        {
            Vector3 sideways = aimSource.right;
            sideways.y = 0f;
            _ghost.Refuse(sideways.sqrMagnitude > 0.0001f ? sideways.normalized : Vector3.right);

            AudioConfig audio = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Audio
                : null;
            if (audio != null)
            {
                Sfx.PlayAt(audio.placeRefused, AimPoint, audio.placeRefusedVolume,
                    audio.placeRefusedMinDistance, audio.placeRefusedMaxDistance);
            }
        }

        /// <summary>The refusal as the host sends it back: this player's own interactor shows it.</summary>
        public static void NotifyPlacementRefused()
        {
            NetworkPlayer me = NetworkPlayer.Local;
            PlayerInteractor interactor = me != null ? me.GetComponent<PlayerInteractor>() : null;
            if (interactor != null)
            {
                interactor.ShowPlacementRefused();
            }
        }

        private void UpdateTarget()
        {
            _target = null;
            Prompt = null;
            Parcel focus = null;

            // Looking closely at what is held: nothing else is reachable, and there is nothing to say about
            // what is under the crosshair, because the crosshair is gone (§10).
            if (Carrier.IsInspecting)
            {
                Prompt = HeldTool == ToolKind.Stamp
                    ? "Колёсико — выбрать печать"
                    : "Мышь — повернуть предмет";
                SetFocus(null);
                _ghost.Hide();
                return;
            }

            Vector3 direction = aimSource.forward;
            Vector3 origin = aimSource.position + direction * aimSkin;
            float reach = _balance != null ? _balance.interactReach : 1.8f;
            float distance = Mathf.Max(0f, reach - aimSkin);
            AimPoint = origin + direction * distance;
            AimNormal = -direction;

            // Ordinary picking keeps its forgiving thick probe. Ink and the rag need an exact, occluded ray.
            int count;
            if (HeldTool == ToolKind.Stamp || HeldTool == ToolKind.Rag)
            {
                // Marking uses the first solid under the camera centre, including occluders. A sphere's
                // contact point can be off the crosshair, on an adjacent face, or beyond a foreground wall.
                count = Physics.Raycast(MarkRay, out RaycastHit markHit, reach,
                    hitMask & ~HeldItemView.Mask, QueryTriggerInteraction.Ignore) ? 1 : 0;
                if (count != 0)
                {
                    _hits[0] = markHit;
                }
            }
            else
            {
                count = Physics.SphereCastNonAlloc(
                    origin, aimRadius, direction, _hits, distance, hitMask & ~HeldItemView.Mask,
                    QueryTriggerInteraction.Ignore);
            }

            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.collider == null || hit.distance >= bestDistance || hit.collider.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (!TryResolve(hit.collider, out IInteractable candidate, out string prompt))
                {
                    continue;
                }

                bestDistance = hit.distance;
                _target = candidate;
                Prompt = prompt;
                AimPoint = hit.point;
                AimNormal = hit.normal;
                focus = hit.collider.GetComponentInParent<Parcel>();
            }

            // Carrying something and aiming at nothing useful still has an answer, so say what it is.
            if (Carrier.IsCharging)
            {
                Prompt = $"Отпустить {InputNames.KeyFor("Drop")} — бросок     [ЛКМ] Отменить";
            }
            else if (_target == null && CarriedRubbish != null)
            {
                Prompt = $"[{InputNames.KeyFor("Drop")}] Бросить плёнку     или отнести к контейнеру";
            }
            else if (_target == null && HoldingTool)
            {
                Prompt = $"[ЛКМ] Повесить на место: {SharedTool.NameOf(HeldTool.Value)}";
            }
            else if (_target == null && Carrier.IsCarrying)
            {
                Prompt = $"[{InputNames.KeyFor("Drop")}] Отпустить     [удержать {InputNames.KeyFor("Drop")}] Бросить     "
                         + $"[удержать {InputNames.KeyFor("Inspect")}] Повертеть";
            }

            SetFocus(focus);
            UpdateGhost();
        }

        private void SetFocus(Parcel parcel)
        {
            Focus = parcel;
            if (ReferenceEquals(_highlighted, parcel))
            {
                return;
            }

            // Cleared through the old reference rather than by asking every parcel to check itself: a box
            // that was despawned mid-aim leaves nothing to turn back off, and null is the right answer.
            if (_highlighted != null)
            {
                ParcelView previous = _highlighted.GetComponent<ParcelView>();
                if (previous != null)
                {
                    previous.SetHighlighted(false);
                }
            }

            _highlighted = parcel;
            if (parcel != null)
            {
                ParcelView view = parcel.GetComponent<ParcelView>();
                if (view != null)
                {
                    view.SetHighlighted(true);
                }
            }
        }

        /// <summary>
        /// Works out what a collider means to the player right now: the interactable it belongs to, or, when
        /// that has nothing to offer, the surface it presents. Aiming at a parked box while carrying means
        /// "stack mine on top of that one", which is the box's own top surface rather than the box.
        /// </summary>
        private bool TryResolve(Collider collider, out IInteractable target, out string prompt)
        {
            // A solid that stands for a surface (SurfaceProxy: the bench's table, a pallet's base board, the
            // scanner's body) speaks for it first - but only when the surface has something to offer. Whatever
            // else lives on that solid, a pallet that wants a jack, the scales that are moved by one, answers
            // as before when it does not.
            SurfaceProxy proxy = collider.GetComponentInParent<SurfaceProxy>();
            if (proxy != null && proxy.Target != null && proxy.Target.TryGetPrompt(this, out prompt))
            {
                target = proxy.Target;
                return true;
            }

            target = collider.GetComponentInParent<IInteractable>();
            if (target != null && target.TryGetPrompt(this, out prompt))
            {
                return true;
            }

            var parcel = collider.GetComponentInParent<Parcel>();
            StorageSurface surface = parcel != null ? parcel.Top : collider.GetComponentInParent<StorageSurface>();

            if (surface != null && !ReferenceEquals(surface, target) && surface.TryGetPrompt(this, out prompt))
            {
                target = surface;
                return true;
            }

            target = null;
            prompt = null;
            return false;
        }

        /// <summary>
        /// The ghost: shown only while a box is in the arms and the aim is on a place a box can go. It
        /// shows where the stack would land - the turn nearest to how the box is held that fits, or the
        /// nearest one if none does - and says nothing about whether that will be allowed (§10).
        /// </summary>
        private void UpdateGhost()
        {
            if (_target is not StorageSurface surface || !Carrier.IsCarrying)
            {
                _ghost.Hide();
                return;
            }

            Parcel carried = Carrier.Carried;
            StorageSurface.Placement placement = surface.FindPlacement(carried, Carrier, AimPoint);

            _ghost.Show(
                carried,
                surface.GetPlacementPosition(carried, placement.Origin, placement.Orientation),
                surface.transform.rotation * ParcelOrientation.Get(placement.Orientation));
        }

        /// <summary>
        /// The interact key. It acts on whatever is under the crosshair. With a box in the arms that is a
        /// place to put it - and nothing else: the floor is not one (§10), so aimed at the floor, a wall or
        /// the sky a box simply stays where it is, and Q is how it is let go.
        /// </summary>
        private void Activate()
        {
            if (Carrier.IsCharging)
            {
                Carrier.CancelCharge();
                return;
            }

            NetworkPlayer player = NetworkPlayer.Local;
            if (player != null)
            {
                string target = _target?.GetType().Name ?? "none";
                CoopTrace.Log(player, "interact", "click", player.OwnerId, $"target={target} at={AimPoint:F2}");
            }

            if (_target != null)
            {
                _target.Interact(this);
                return;
            }

            // A tool in the hands goes back on its bracket. It has a home to go to, so "put down"
            // means "put away" - which is also the only way to get it off your hands from anywhere.
            if (HoldingTool)
            {
                Belt.PutBack();
            }
        }
    }
}
