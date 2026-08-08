using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// A set of slots the player treats as one target - a rack, a pallet truck bed, the fridge, the window
    /// counter.
    ///
    /// Placement always targets the slot the player is actually looking at, never a more convenient one
    /// nearby. Quietly redirecting a parcel to a free neighbour saves a moment of aiming and costs trust:
    /// the player aims at one square, the box lands in another, and the rule stops being learnable. An
    /// unavailable slot is shown as unavailable instead, and the reason is spelled out.
    ///
    /// Taking a parcel back out is not an interaction on the group: the parked box keeps its collider, so
    /// the player simply aims at the box itself.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SlotGroup : MonoBehaviour, IInteractable
    {
        [SerializeField] private string displayName = "rack";

        private Slot[] _slots;

        public string DisplayName => displayName;

        private void Awake()
        {
            _slots = GetComponentsInChildren<Slot>(true);
            if (_slots.Length == 0)
            {
                Debug.LogWarning($"[BOXCO] Slot group '{name}' has no slots underneath it.", this);
            }
        }

        /// <summary>The slot the player is pointing at: the one closest to where the aim ray landed.</summary>
        public bool TryGetAimedSlot(Vector3 aimPoint, out Slot aimed)
        {
            aimed = null;
            if (_slots == null)
            {
                return false;
            }

            float bestDistance = float.MaxValue;
            foreach (Slot slot in _slots)
            {
                if (slot == null)
                {
                    continue;
                }

                float distance = (slot.transform.position - aimPoint).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    aimed = slot;
                }
            }

            return aimed != null;
        }

        /// <summary>
        /// Whether this parcel may go into this slot, and if not, what to tell the player. The reason is
        /// always about the slot being aimed at, so it matches what the ghost is showing.
        /// </summary>
        public bool CanPlace(Parcel parcel, Slot slot, out string reason)
        {
            if (slot == null || parcel == null)
            {
                reason = null;
                return false;
            }

            if (!slot.AcceptsSize(parcel))
            {
                reason = $"Too large for the {displayName}";
                return false;
            }

            if (!slot.IsFree)
            {
                reason = "This slot is taken";
                return false;
            }

            if (slot.IsBlocked(parcel))
            {
                reason = "Something is in the way";
                return false;
            }

            reason = null;
            return true;
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = null;
            if (!interactor.Carrier.IsCarrying)
            {
                return false;
            }

            if (!TryGetAimedSlot(interactor.AimPoint, out Slot slot))
            {
                return false;
            }

            prompt = CanPlace(interactor.Carrier.Carried, slot, out string reason)
                ? $"[E] Place on the {displayName}"
                : reason;

            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (TryGetAimedSlot(interactor.AimPoint, out Slot slot))
            {
                interactor.Carrier.RequestPlace(slot);
            }
        }
    }
}
