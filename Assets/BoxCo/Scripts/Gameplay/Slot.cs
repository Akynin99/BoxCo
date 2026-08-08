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

        public Parcel Occupant { get; private set; }
        public bool IsFree => Occupant == null;
        public ParcelSize MaxSize => maxSize;

        /// <summary>Used by the rack builder, which creates slots from config rather than from a prefab.</summary>
        internal void ConfigureMaxSize(ParcelSize size)
        {
            maxSize = size;
        }

        /// <summary>
        /// Size classes are declared smallest first, so an ordinary comparison is the fit test.
        /// </summary>
        public bool Accepts(Parcel parcel)
        {
            return IsFree && parcel != null && parcel.Definition != null && parcel.Definition.Size <= maxSize;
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
