using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// A set of slots the player treats as one target - a rack, a pallet truck bed, the fridge, the window
    /// counter. Aiming anywhere at it and pressing interact puts the carried parcel in the nearest slot
    /// that will take it, because a game about throughput must not ask players to aim at one shelf square.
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

        /// <summary>Free slot that accepts this parcel and lies closest to where the player is aiming.</summary>
        public bool TryGetBestSlot(Parcel parcel, Vector3 aimPoint, out Slot best)
        {
            best = null;
            if (parcel == null || _slots == null)
            {
                return false;
            }

            float bestDistance = float.MaxValue;
            foreach (Slot slot in _slots)
            {
                if (slot == null || !slot.Accepts(parcel))
                {
                    continue;
                }

                float distance = (slot.transform.position - aimPoint).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = slot;
                }
            }

            return best != null;
        }

        /// <summary>A slot that would take this parcel if nothing were physically standing in it.</summary>
        private bool HasSizeFit(Parcel parcel)
        {
            if (_slots == null)
            {
                return false;
            }

            foreach (Slot slot in _slots)
            {
                if (slot != null && slot.FitsSize(parcel))
                {
                    return true;
                }
            }

            return false;
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = null;
            if (!interactor.Carrier.IsCarrying)
            {
                return false;
            }

            Parcel carried = interactor.Carrier.Carried;
            if (!TryGetBestSlot(carried, interactor.AimPoint, out Slot _))
            {
                // Worth telling these two apart: a shelf blocked by a parcel someone threw there looks
                // exactly like an empty shelf, and "no free slot" in front of visibly free space reads as
                // a bug rather than as something the player can fix.
                prompt = HasSizeFit(carried)
                    ? $"Something is in the way on the {displayName}"
                    : $"No free slot on the {displayName} for this size";
                return true;
            }

            prompt = $"[E] Place on the {displayName}";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (TryGetBestSlot(interactor.Carrier.Carried, interactor.AimPoint, out Slot slot))
            {
                interactor.Carrier.RequestPlace(slot);
            }
        }
    }
}
