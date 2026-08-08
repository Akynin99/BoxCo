using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>Where a parcel is right now. The host owns this value from milestone M2 onwards.</summary>
    public enum ParcelState
    {
        /// <summary>Lying in the world under its own physics.</summary>
        Loose = 0,

        /// <summary>Carried by a player: kinematic, parented to a hand, no collider.</summary>
        Held = 1,

        /// <summary>Snapped into a slot: kinematic, but still solid so it can be picked back up.</summary>
        Parked = 2
    }

    /// <summary>
    /// Runtime state of one parcel in the world, and the only place its physics mode is changed.
    ///
    /// The state transitions here are deliberately plain method calls today. In milestone M2 this becomes a
    /// networked object where the host performs exactly these transitions after validating a request, and
    /// clients replay them from replicated state - so the set of transitions must stay small and explicit.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Parcel : MonoBehaviour, IInteractable
    {
        private Rigidbody _body;
        private Collider _collider;

        public ParcelDefinition Definition { get; private set; }
        public ParcelState State { get; private set; } = ParcelState.Loose;
        public Slot Slot { get; private set; }

        /// <summary>Box dimensions in metres. The mesh is a unit cube, so scale is the size.</summary>
        public Vector3 Dimensions => transform.localScale;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _collider = GetComponent<Collider>();
        }

        public void Initialize(ParcelDefinition definition)
        {
            Definition = definition;
        }

        public string DisplayName => Definition != null ? Definition.Id : name;

        internal void SetHeld(Transform hand)
        {
            DetachFromSlot();
            State = ParcelState.Held;

            // GDD rule: a carried item has no physics at all. Dropping the collider as well keeps the box
            // from shoving the carrier around and from catching on doorframes while being carried.
            _body.isKinematic = true;
            _collider.enabled = false;

            transform.SetParent(hand, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        internal void SetLoose(Vector3 impulse)
        {
            DetachFromSlot();
            State = ParcelState.Loose;

            transform.SetParent(null, true);
            _collider.enabled = true;
            _body.isKinematic = false;

            if (impulse != Vector3.zero)
            {
                _body.linearVelocity = Vector3.zero;
                _body.AddForce(impulse, ForceMode.VelocityChange);
            }
        }

        internal void SetParked(Slot slot)
        {
            DetachFromSlot();
            State = ParcelState.Parked;
            Slot = slot;

            _body.isKinematic = true;
            _collider.enabled = true;

            transform.SetParent(slot.transform, false);
            transform.localPosition = slot.GetLocalRestPosition(this);
            transform.localRotation = Quaternion.identity;
        }

        private void DetachFromSlot()
        {
            if (Slot == null)
            {
                return;
            }

            Slot previous = Slot;
            Slot = null;
            previous.Clear(this);
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            if (interactor.Carrier.IsCarrying)
            {
                prompt = null;
                return false;
            }

            prompt = $"[E] Pick up {DisplayName}";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            interactor.Carrier.RequestPickUp(this);
        }
    }
}
