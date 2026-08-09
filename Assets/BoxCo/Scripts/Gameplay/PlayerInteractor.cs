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
        private float _releaseHeldSince = -1f;
        private bool _throwFired;
        private PlacementGhost _ghost;
        private IInteractable _target;
        private Parcel _highlighted;

        public ParcelCarrier Carrier { get; private set; }

        /// <summary>
        /// The parcel under the crosshair, whatever the aim actually resolved to. Aiming at a box while
        /// carrying resolves to that box's top face, and the player still means the box.
        /// </summary>
        public Parcel Focus { get; private set; }

        /// <summary>Where the aim ray met the world this frame; the far end when it hit nothing.</summary>
        public Vector3 AimPoint { get; private set; }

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
        }

        private void OnDisable()
        {
            if (_ghost != null)
            {
                _ghost.Hide();
            }

            // A remote player's interactor is disabled the moment it spawns, and a parcel left glowing
            // because of it would glow on everyone's screen.
            SetFocus(null);
        }

        private void Update()
        {
            UpdateTarget();

            if (_interactAction != null && _interactAction.WasPressedThisFrame())
            {
                Activate();
            }

            // Its own key rather than the context action. Sending somebody away costs money and cannot be
            // taken back, and the interact button gets pressed several hundred times a shift a metre from
            // the queue.
            if (_refuseAction != null && _refuseAction.WasPressedThisFrame() && _target is Customer customer)
            {
                customer.RequestTurnAway();
            }

            UpdateRelease();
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
                Prompt = "[Q] Положить     [удержать Q] Бросить";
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

            _ghost.Show(
                carried,
                surface.GetPlacementPosition(carried, origin),
                surface.transform.rotation,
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
