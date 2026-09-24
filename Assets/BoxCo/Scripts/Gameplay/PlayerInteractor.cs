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

        [Tooltip("Slots of the stamp's drum per pixel of mouse movement while it is being rolled.")]
        [SerializeField] private float drumSensitivity = 0.02f;

        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private BalanceConfig _balance;
        private FurnitureMover _mover;
        private ToolBelt _tools;
        private SharedTool _stamp;
        private bool _rollingDrum;
        private float _drumAt;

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

        /// <summary>
        /// Where a box in the arms would be set down: the surface under whatever the player is looking
        /// at. Not the aim point - looking at a wall means the floor below it, not the wall.
        /// </summary>
        public Vector3 PlacePoint { get; private set; }

        /// <summary>Whether the aim found anywhere to set a box down at all.</summary>
        public bool HasPlacePoint { get; private set; }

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

        private static bool CanLowerPallet(Pallet pallet) =>
            PalletKeeper.IsFloorFree(pallet.Footprint, pallet.transform.position, pallet.transform.eulerAngles.y, pallet);

        /// <summary>The pallet riding this player's jack, or null.</summary>
        public Pallet CarriedPallet
        {
            get
            {
                GameSession session = GameSession.Instance;
                PalletKeeper keeper = PalletKeeper.Instance;
                NetworkPlayer me = NetworkPlayer.Local;
                if (session == null || keeper == null || me == null)
                {
                    return null;
                }

                foreach (PalletRecord record in session.Pallets)
                {
                    if (record.Carrier == me.OwnerId)
                    {
                        return keeper.Find(record.Number);
                    }
                }

                return null;
            }
        }

        private ToolBelt Belt => _tools ??= GetComponent<ToolBelt>();

        /// <summary>What the on-screen prompt should say, or null when there is nothing to offer.</summary>
        public string Prompt { get; private set; }

        private void Awake()
        {
            Carrier = GetComponent<ParcelCarrier>();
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

            // Opening the pause menu switches this component off, and if that happened mid-turn the flag
            // would still be set when it came back - leaving the camera locked with nothing holding it.
            Carrier.StopInspecting();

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

            UpdateInspect();
            UpdateTarget();

            if (_interactAction != null && _interactAction.WasPressedThisFrame())
            {
                Activate();
            }

            UpdateMopping();

            // Its own key rather than the context action. Refusing somebody costs reputation and cannot be
            // taken back, and the interact button gets pressed several hundred times a day a metre from
            // the queue.
            if (_refuseAction != null && _refuseAction.WasPressedThisFrame() && _target is Customer customer)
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
        /// Holding the inspect key turns the box in the hands instead of turning the head.
        ///
        /// It costs nothing when the hands are empty - the key simply does not apply - so there is no need
        /// to explain why it sometimes works. The camera stands still while it is held, because the mouse
        /// cannot be doing both, and a box you can only examine while the room spins is no use for
        /// reading the code off a label.
        /// </summary>
        private void UpdateInspect()
        {
            bool held = _inspectAction != null && _inspectAction.IsPressed();
            Vector2 delta = _lookAction != null ? _lookAction.ReadValue<Vector2>() : Vector2.zero;

            if (HeldTool == ToolKind.Stamp)
            {
                UpdateDrum(held, delta);
                return;
            }

            if (!held || !Carrier.IsCarrying)
            {
                Carrier.StopInspecting();
                return;
            }

            Carrier.Inspect(delta);
        }

        /// <summary>
        /// Rolling the stamp's drum: hold the same key that turns a box over, move the mouse up and
        /// down, and whichever drawing ends up facing you is the one it will print (§02.1).
        ///
        /// The roll is local and continuous; only the slot it lands on is told to the host, once, when
        /// the key comes up. A drum that replicated while it spun would be a dozen messages to say
        /// one number.
        /// </summary>
        private void UpdateDrum(bool held, Vector2 delta)
        {
            SharedTool stamp = Stamp;
            if (stamp == null)
            {
                return;
            }

            GameSession session = GameSession.Instance;
            int slots = _balance != null ? Mathf.Max(1, _balance.stampSlots) : 1;

            if (held && !_rollingDrum)
            {
                _rollingDrum = true;
                _drumAt = session != null ? session.StampSlot : 0;
            }

            if (held)
            {
                _drumAt = Mathf.Repeat(_drumAt - delta.y * drumSensitivity, slots);
                stamp.Focused = true;
                stamp.ShowSlot(Mathf.RoundToInt(_drumAt) % slots);
                return;
            }

            if (_rollingDrum)
            {
                _rollingDrum = false;
                stamp.Focused = false;
                session?.RequestStampSlot((byte)(Mathf.RoundToInt(_drumAt) % slots));
            }

            if (session != null)
            {
                stamp.ShowSlot(session.StampSlot);
            }
        }

        /// <summary>The depot's one stamp, found once and remembered.</summary>
        private SharedTool Stamp => _stamp != null ? _stamp : _stamp = SharedTool.Find(ToolKind.Stamp);

        /// <summary>
        /// The throw, and only the throw (GDD v2.1 §10): hold to wind up, let go to throw. Setting a box
        /// down is the interact key now, which is what lets this one mean one thing.
        ///
        /// A tap is therefore a weak throw rather than a put-down, and that is the design: §03 spoils a
        /// fragile box for *choosing* to throw it, whatever the power - so the key that throws must never
        /// also be the key that does not.
        /// </summary>
        private void UpdateThrow()
        {
            if (_releaseAction == null)
            {
                return;
            }

            if (_releaseAction.WasPressedThisFrame() && Carrier.IsCarrying)
            {
                Carrier.BeginCharge();
            }

            if (Carrier.IsCharging && _releaseAction.WasReleasedThisFrame())
            {
                Carrier.ReleaseCharge(aimSource.forward);
            }
        }

        private void UpdateTarget()
        {
            _target = null;
            Prompt = null;
            Parcel focus = null;

            Vector3 direction = aimSource.forward;
            Vector3 origin = aimSource.position + direction * aimSkin;
            float reach = _balance != null ? _balance.interactReach : 1.8f;
            float distance = Mathf.Max(0f, reach - aimSkin);
            AimPoint = origin + direction * distance;
            AimNormal = -direction;
            UpdatePlacePoint(origin, direction, distance);

            // A thick probe rather than a hairline ray, and every hit considered rather than only the
            // closest: sweeping a sphere at a box on the floor often clips the floor first, and the floor
            // is not something the player can do anything with.
            int count = Physics.SphereCastNonAlloc(
                origin, aimRadius, direction, _hits, distance, hitMask, QueryTriggerInteraction.Ignore);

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

            // A pallet on the jack is a wall of boxes in front of the camera: whatever the aim finds is the
            // load itself, and the floor cannot be aimed at through it. So nothing is a target while one
            // rides the forks, and the pallet goes down where it is - a jack is lowered, not aimed.
            Pallet riding = CarriedPallet;
            if (riding != null)
            {
                _target = null;
                focus = null;
                Prompt = CanLowerPallet(riding)
                    ? "[ЛКМ] Опустить паллет"
                    : "Здесь паллет не встанет — отвезите туда, где свободно";
            }

            // Carrying something and aiming at nothing useful still has an answer, so say what it is.
            else if (Carrier.IsCharging)
            {
                Prompt = $"Отпустить {InputNames.KeyFor("Drop")} — бросок     [ЛКМ] Отменить и поставить";
            }
            else if (_target == null && CarriedRubbish != null)
            {
                Prompt = HasPlacePoint ? "[ЛКМ] Бросить плёнку здесь" : "Плёнка в руках — к контейнеру";
            }
            else if (_target == null && HoldingTool)
            {
                Prompt = $"[ЛКМ] Повесить на место: {SharedTool.NameOf(HeldTool.Value)}";
            }
            else if (_target == null && Carrier.IsCarrying)
            {
                Prompt = HasPlacePoint
                    ? $"[ЛКМ] Поставить     [удержать {InputNames.KeyFor("Drop")}] Бросить     "
                      + $"[удержать {InputNames.KeyFor("Inspect")}] Повертеть"
                    : $"[удержать {InputNames.KeyFor("Drop")}] Бросить     "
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
            target = collider.GetComponentInParent<IInteractable>();
            if (target != null && target.TryGetPrompt(this, out prompt))
            {
                return true;
            }

            var parcel = collider.GetComponentInParent<Parcel>();
            StorageSurface surface = parcel != null ? parcel.Top : collider.GetComponentInParent<StorageSurface>();

            if (surface != null && !ReferenceEquals(surface, target) && surface.isActiveAndEnabled
                && surface.TryGetPrompt(this, out prompt))
            {
                target = surface;
                return true;
            }

            target = null;
            prompt = null;
            return false;
        }

        private void UpdateGhost()
        {
            if (_target is not StorageSurface surface || !Carrier.IsCarrying)
            {
                _ghost.Hide();
                return;
            }

            Parcel carried = Carrier.Carried;
            Vector2Int origin = surface.GetOriginCell(AimPoint, carried.FootprintXZ);
            bool allowed = surface.CanPlace(carried, origin, out string _);

            // Shown in the orientation it would actually land in, not square to the shelf. The preview is
            // the only place a player can check that the face they turned towards themselves is the face
            // that will end up looking back at them.
            Quaternion orientation =
                surface.transform.rotation * ParcelOrientation.Get(Carrier.OrientationOn(surface));

            _ghost.Show(
                carried,
                surface.GetPlacementPosition(carried, origin),
                orientation,
                allowed);
        }

        /// <summary>
        /// Where an ЛКМ would set the box down: straight down from whatever the aim met, so looking at
        /// a wall means the floor at its foot and looking at a table means the table.
        /// </summary>
        private void UpdatePlacePoint(Vector3 origin, Vector3 direction, float distance)
        {
            Vector3 aimed = origin + direction * distance;
            if (Physics.Raycast(origin, direction, out RaycastHit ahead, distance, hitMask, QueryTriggerInteraction.Ignore)
                && !ahead.collider.transform.IsChildOf(transform))
            {
                aimed = ahead.point;
            }

            // Down from a little above, so a point already on the floor finds the floor rather than
            // starting inside it.
            HasPlacePoint = Physics.Raycast(
                aimed + Vector3.up * 0.4f, Vector3.down, out RaycastHit below, 2.5f, hitMask,
                QueryTriggerInteraction.Ignore) && !below.collider.transform.IsChildOf(transform);

            PlacePoint = HasPlacePoint ? below.point : aimed;
        }

        /// <summary>
        /// The interact key. It acts on whatever is under the crosshair; with a box in the arms and
        /// nothing under the crosshair to act on, it sets the box down where the player is looking -
        /// which is the same gesture as putting it on a shelf, aimed somewhere with no shelf.
        /// </summary>
        private void Activate()
        {
            if (Carrier.IsCharging)
            {
                Carrier.CancelCharge();
            }

            // A pallet on the jack goes down exactly where it is riding, if the floor under it is free.
            Pallet carried = CarriedPallet;
            if (carried != null)
            {
                if (CanLowerPallet(carried))
                {
                    GameSession.Instance?.RequestDropPallet(
                        carried.Number, carried.transform.position, carried.transform.eulerAngles.y);
                }

                return;
            }

            if (_target != null)
            {
                _target.Interact(this);
                return;
            }

            // Rubbish goes down where the player is looking. It has no home, and that is the point of
            // it: dropped anywhere but the bin, it stays anywhere but the bin.
            Rubbish rubbish = CarriedRubbish;
            if (rubbish != null)
            {
                if (HasPlacePoint)
                {
                    GameSession.Instance?.RequestDropRubbish(rubbish.Number, PlacePoint, transform.eulerAngles.y);
                }

                return;
            }

            // A tool in the hands goes back on its bracket. It has a home to go to, so "put down"
            // means "put away" - which is also the only way to get it off your hands from anywhere.
            if (HoldingTool)
            {
                Belt.PutBack();
                return;
            }

            if (!Carrier.IsCarrying)
            {
                return;
            }

            // Nowhere in front of them to put it - looking at the sky, or over a drop. It goes at their
            // feet rather than nowhere, because a key that sometimes does nothing reads as broken.
            if (HasPlacePoint)
            {
                Carrier.RequestPlaceAt(PlacePoint);
            }
            else
            {
                Carrier.RequestDrop();
            }
        }
    }
}
