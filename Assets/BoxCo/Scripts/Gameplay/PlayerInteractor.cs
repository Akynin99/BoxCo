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
        [SerializeField] private float reach = 3f;

        [Tooltip("Thickness of the aim probe. A hairline ray from eye height barely catches a box on the " +
                 "floor, and the player would have to stare straight down to pick anything up.")]
        [SerializeField] private float aimRadius = 0.12f;

        [Tooltip("How far ahead of the camera the probe starts, so it never begins inside the player.")]
        [SerializeField] private float aimSkin = 0.25f;

        [SerializeField] private LayerMask hitMask = ~0;

        [Tooltip("How long the release key has to be down before letting go becomes a throw. Long enough " +
                 "that a normal press never throws, short enough that a throw does not feel like a wind-up.")]
        [SerializeField] private float throwHoldSeconds = 0.25f;

        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private InputAction _interactAction;
        private InputAction _releaseAction;
        private InputAction _refuseAction;
        private InputAction _inspectAction;
        private InputAction _lookAction;
        private float _releaseHeldSince = -1f;
        private bool _throwFired;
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

        /// <summary>Where the aim ray met the world this frame; the far end when it hit nothing.</summary>
        public Vector3 AimPoint { get; private set; }

        /// <summary>
        /// A wrapped parcel this player is looking at and could open right now.
        ///
        /// Only what they are aiming at, because a wrapped parcel can never be in anybody's hands: it is
        /// not freight, it cannot be picked up, and it is opened standing where it was left.
        /// </summary>
        public Parcel SpecialInReach =>
            Focus != null && Focus.IsSpecial && !Focus.IsOpened ? Focus : null;

        /// <summary>What the on-screen prompt should say, or null when there is nothing to offer.</summary>
        public string Prompt { get; private set; }

        private void Awake()
        {
            Carrier = GetComponent<ParcelCarrier>();
            if (aimSource == null)
            {
                Debug.LogError("[BOXCO] Player interactor has no aim source assigned.", this);
                aimSource = transform;
            }

            _ghost = PlacementGhost.Create();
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

            // A remote player's interactor is disabled the moment it spawns, and a parcel left glowing
            // because of it would glow on everyone's screen.
            SetFocus(null);
        }

        private void Update()
        {
            UpdateInspect();
            UpdateTarget();

            if (_interactAction != null && _interactAction.WasPressedThisFrame())
            {
                Activate();
            }

            UpdateMopping();

            if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
            {
                OpenSpecial();
            }

            // Its own key rather than the context action. Refusing somebody costs reputation and cannot be
            // taken back, and the interact button gets pressed several hundred times a day a metre from
            // the queue.
            if (_refuseAction != null && _refuseAction.WasPressedThisFrame() && _target is Customer customer)
            {
                customer.RequestRefuse();
            }

            UpdateRelease();
        }

        /// <summary>
        /// Takes the wrapping off the parcel being aimed at. The host decides; this only asks - and then
        /// tells the local scene to get ready, because what follows the opening is for the person who
        /// opened it, on their own screen.
        /// </summary>
        private void OpenSpecial()
        {
            Parcel parcel = SpecialInReach;
            if (parcel != null)
            {
                parcel.ServerRequestOpen();
                GiftScene.Instance?.BeginAfterOpening(parcel);
            }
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

            if (_mopping != null && (_mopping != aimed || !holding || Carrier.IsCarrying))
            {
                _mopping.StopCleaning();
                _mopping = null;
            }

            if (aimed != null && holding && !Carrier.IsCarrying)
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
            if (_inspectAction == null || !Carrier.IsCarrying || !_inspectAction.IsPressed())
            {
                Carrier.StopInspecting();
                return;
            }

            Vector2 delta = _lookAction != null ? _lookAction.ReadValue<Vector2>() : Vector2.zero;
            Carrier.Inspect(delta);
        }

        /// <summary>
        /// One key for both ways of giving a parcel up: a tap puts it down, holding throws it.
        ///
        /// Letting go has its own key rather than sharing the context action. Sorting means running up to a
        /// rack and pressing interact several hundred times a shift, and a mis-aimed press that drops the
        /// parcel on the floor instead of shelving it is a punishment for the game's own imprecision.
        ///
        /// The tap and the hold are told apart here rather than by a Hold interaction on the binding. That
        /// interaction swallows the press until it has decided what it was, which made an earlier key feel
        /// broken; timing it locally keeps the tap instant, which is the case that happens all shift.
        /// </summary>
        private void UpdateRelease()
        {
            if (_releaseAction == null)
            {
                return;
            }

            if (_releaseAction.WasPressedThisFrame())
            {
                _releaseHeldSince = Time.unscaledTime;
                _throwFired = false;
            }

            // Fires while the key is still down rather than waiting for the release, so a throw happens at
            // the moment it was decided on and not a beat later.
            if (!_throwFired && _releaseHeldSince >= 0f && _releaseAction.IsPressed()
                && Time.unscaledTime - _releaseHeldSince >= throwHoldSeconds)
            {
                _throwFired = true;
                if (Carrier.IsCarrying)
                {
                    Carrier.RequestThrow(aimSource.forward);
                }
            }

            if (!_releaseAction.WasReleasedThisFrame())
            {
                return;
            }

            if (!_throwFired && _releaseHeldSince >= 0f && Carrier.IsCarrying)
            {
                Carrier.RequestDrop();
            }

            _releaseHeldSince = -1f;
            _throwFired = false;
        }

        private void UpdateTarget()
        {
            _target = null;
            Prompt = null;
            Parcel focus = null;

            Vector3 direction = aimSource.forward;
            Vector3 origin = aimSource.position + direction * aimSkin;
            float distance = Mathf.Max(0f, reach - aimSkin);
            AimPoint = origin + direction * distance;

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
                focus = hit.collider.GetComponentInParent<Parcel>();
            }

            // Carrying something and aiming at nothing useful still has an answer, so say what it is.
            if (_target == null && Carrier.IsCarrying)
            {
                Prompt = "[Q] Положить     [удержать Q] Бросить     [удержать ПКМ] Повертеть";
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

        private void Activate()
        {
            if (_target != null)
            {
                _target.Interact(this);
            }
        }
    }
}
