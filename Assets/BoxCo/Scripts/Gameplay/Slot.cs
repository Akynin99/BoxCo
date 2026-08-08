using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One resting place for exactly one parcel.
    ///
    /// A slot's transform sits on the shelf surface; a parked parcel is lifted by half its own height so
    /// boxes of different sizes all rest on the shelf rather than sinking into it. The transform must stay
    /// unscaled - a parcel is parented to it, and a scaled slot would silently resize the box.
    ///
    /// From milestone M2 the occupancy of a whole rack is one replicated record set, and this component
    /// becomes the local view of one entry in it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Slot : MonoBehaviour
    {
        [Tooltip("Largest parcel this slot accepts. Shelves refuse XL by design.")]
        [SerializeField] private ParcelSize maxSize = ParcelSize.Large;

        // Shared scratch buffer: the overlap test is called for a handful of slots per frame, always from
        // the main thread, and never keeps the results past the end of the call.
        private static readonly Collider[] OverlapBuffer = new Collider[16];

        public Parcel Occupant { get; private set; }
        public bool IsFree => Occupant == null;
        public ParcelSize MaxSize => maxSize;

        /// <summary>Used by the rack builder, which creates slots from config rather than from a prefab.</summary>
        internal void ConfigureMaxSize(ParcelSize size)
        {
            maxSize = size;
        }

        /// <summary>
        /// Size test only, ignoring whether anything is here. Size classes are declared smallest first, so
        /// an ordinary comparison is the fit test. Kept separate from <see cref="IsFree"/> so the player can
        /// be told which of the two is the actual problem.
        /// </summary>
        public bool AcceptsSize(Parcel parcel)
        {
            return parcel != null && parcel.Definition != null && parcel.Definition.Size <= maxSize;
        }

        /// <summary>
        /// The physical test: is anything actually standing in this space right now.
        ///
        /// A slot can be free on paper and occupied in fact - a thrown parcel that happened to land on the
        /// shelf is loose, not parked, so nothing has registered it. Snapping a second parcel into the same
        /// space would spawn a kinematic box inside a dynamic one, and PhysX resolves that by flinging one
        /// of them across the depot.
        ///
        /// Only parcels and other players count. Shelves, walls and floors are always overlapping something
        /// here and are not in the way of anything.
        /// </summary>
        public bool IsBlocked(Parcel parcel)
        {
            if (parcel == null)
            {
                return false;
            }

            // The carrier is standing right at the shelf, so their own body overlaps the lower slots and
            // must not veto their own placement. Anyone else leaning into the rack does.
            CharacterController carrierBody = parcel.GetComponentInParent<CharacterController>();

            // Slightly inset, so a neighbouring parcel that merely touches this space is not counted.
            Vector3 halfExtents = parcel.Dimensions * 0.5f * 0.95f;
            int count = Physics.OverlapBoxNonAlloc(
                GetWorldRestPosition(parcel), halfExtents, OverlapBuffer, transform.rotation,
                ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider other = OverlapBuffer[i];
                if (other == null)
                {
                    continue;
                }

                // The carried parcel has its collider disabled, so it can never be found here itself.
                if (other.GetComponentInParent<Parcel>() != null)
                {
                    return true;
                }

                if (other is CharacterController body && body != carrierBody)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Everything that must be true before a parcel may be snapped in here.</summary>
        public bool Accepts(Parcel parcel)
        {
            return IsFree && AcceptsSize(parcel) && !IsBlocked(parcel);
        }

        public Vector3 GetLocalRestPosition(Parcel parcel)
        {
            return new Vector3(0f, parcel.Dimensions.y * 0.5f, 0f);
        }

        public Vector3 GetWorldRestPosition(Parcel parcel)
        {
            return transform.TransformPoint(GetLocalRestPosition(parcel));
        }

        internal void SetOccupant(Parcel parcel)
        {
            Occupant = parcel;
        }

        /// <summary>Releases the slot, but only if the caller is the parcel actually standing in it.</summary>
        internal void Clear(Parcel parcel)
        {
            if (Occupant == parcel)
            {
                Occupant = null;
            }
        }
    }
}
