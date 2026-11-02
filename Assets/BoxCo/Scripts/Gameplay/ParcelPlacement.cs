using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Everything the network needs to know about where one parcel is.
    ///
    /// Deliberately one struct rather than several separate values. Sent apart, the state could arrive a
    /// frame before the surface it refers to, and a client would briefly believe a parcel is parked on
    /// nothing. One value changes once, atomically, and never describes a situation that never existed.
    /// </summary>
    public struct ParcelPlacement
    {
        public ParcelState State;

        /// <summary>Client id of whoever is carrying it; meaningless unless the state is Held.</summary>
        public int CarrierId;

        public SurfaceKind SurfaceKind;

        /// <summary>Shelf id, or the network object id of the parcel underneath.</summary>
        public int SurfaceId;

        public int CellX;
        public int CellY;

        /// <summary>
        /// Which way round the box sits on the surface, as one of four quarter turns about the shelf's
        /// upright. Zero is square to the shelf, which is what everything the host places itself gets,
        /// so an untouched placement means exactly what it used to.
        ///
        /// It rides in this struct rather than in the parcel's transform because it is placement: it only
        /// means anything relative to the surface, it must survive a late join, and it must arrive in the
        /// same message as the cell it belongs to.
        /// </summary>
        public byte Orientation;

        // The world pose at detachment. Initial loose spawns already carry their current world transform.
        public bool HasReleasePose;
        public Vector3 ReleasePosition;
        public Quaternion ReleaseRotation;

        public static ParcelPlacement Loose => new ParcelPlacement
        {
            State = ParcelState.Loose,
            CarrierId = -1,
            SurfaceKind = SurfaceKind.None
        };

        public static ParcelPlacement HeldBy(int carrierId) => new ParcelPlacement
        {
            State = ParcelState.Held,
            CarrierId = carrierId,
            SurfaceKind = SurfaceKind.None
        };
    }
}
