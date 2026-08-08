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
        [SerializeField] private float reach = 2.6f;
        [SerializeField] private LayerMask hitMask = ~0;

        private InputAction _interactAction;
        private InputAction _throwAction;
        private PlacementGhost _ghost;
        private IInteractable _target;

        public ParcelCarrier Carrier { get; private set; }

        /// <summary>Where the aim ray met the world this frame; the origin when it hit nothing.</summary>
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
            _throwAction = actions.FindAction("Player/Attack");
        }

        private void OnDisable()
        {
            if (_ghost != null)
            {
                _ghost.Hide();
            }
        }

        private void Update()
        {
            UpdateTarget();

            if (_interactAction != null && _interactAction.WasPressedThisFrame())
            {
                Activate();
            }

            if (_throwAction != null && _throwAction.WasPressedThisFrame() && Carrier.IsCarrying)
            {
                Carrier.RequestThrow(aimSource.forward);
            }
        }

        private void UpdateTarget()
        {
            _target = null;
            Prompt = null;
            Slot ghostSlot = null;

            var ray = new Ray(aimSource.position, aimSource.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, reach, hitMask, QueryTriggerInteraction.Ignore))
            {
                AimPoint = hit.point;

                var interactable = hit.collider.GetComponentInParent<IInteractable>();
                if (interactable != null && interactable.TryGetPrompt(this, out string prompt))
                {
                    _target = interactable;
                    Prompt = prompt;
                }
                else
                {
                    // The ray lands on whatever is nearest, and on a half full rack that is usually a box
                    // already on the shelf. Fall through to the rack behind it, or carrying a parcel up to
                    // a rack that is not quite empty would offer no way to put it down.
                    var behind = hit.collider.GetComponentInParent<SlotGroup>();
                    if (behind != null && !ReferenceEquals(behind, interactable)
                        && behind.TryGetPrompt(this, out string behindPrompt))
                    {
                        _target = behind;
                        Prompt = behindPrompt;
                    }
                }

                if (_target is SlotGroup group && Carrier.IsCarrying)
                {
                    group.TryGetBestSlot(Carrier.Carried, AimPoint, out ghostSlot);
                }
            }
            else
            {
                AimPoint = ray.origin;
            }

            // Carrying something and aiming at nothing useful still has an answer: put it down.
            if (_target == null && Carrier.IsCarrying)
            {
                Prompt = "[E] Put down     [LMB] Throw";
            }

            if (ghostSlot != null)
            {
                _ghost.Show(ghostSlot, Carrier.Carried);
            }
            else
            {
                _ghost.Hide();
            }
        }

        private void Activate()
        {
            if (_target != null)
            {
                _target.Interact(this);
            }
            else if (Carrier.IsCarrying)
            {
                Carrier.RequestDrop();
            }
        }
    }
}
