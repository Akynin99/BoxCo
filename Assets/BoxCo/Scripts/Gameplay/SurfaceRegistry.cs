using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>What kind of thing a parcel is standing on.</summary>
    public enum SurfaceKind : byte
    {
        None = 0,
        Shelf = 1,
        ParcelTop = 2
    }

    /// <summary>
    /// Turns a storage surface into a number and back.
    ///
    /// A surface cannot be sent over the wire as a reference, and it must not be sent as a transform path
    /// either - the depot is generated, and paths would break the moment the layout changes. Shelves get an
    /// id at build time, which is stable because every machine builds the same racks from the same config in
    /// the same order. The top of a parcel needs no id of its own: it is identified by the parcel under it.
    /// </summary>
    public static class SurfaceRegistry
    {
        private static readonly Dictionary<int, StorageSurface> Shelves = new Dictionary<int, StorageSurface>();
        private static readonly Dictionary<int, Parcel> Parcels = new Dictionary<int, Parcel>();

        /// <summary>
        /// Called when the depot is rebuilt, so shelf ids from a previous session cannot resolve.
        ///
        /// Parcels are deliberately left alone. They register when they spawn and unregister when they
        /// despawn, and on a joining client the connection can complete before the depot finishes building -
        /// wiping them here would silently unregister parcels that very much still exist.
        /// </summary>
        public static void Clear()
        {
            Shelves.Clear();
        }

        public static void RegisterShelf(int id, StorageSurface surface)
        {
            if (Shelves.TryGetValue(id, out StorageSurface existing) && existing != surface)
            {
                Debug.LogError($"[BOXCO] Two shelves claim id {id}. Placement will land on the wrong one.", surface);
                return;
            }

            Shelves[id] = surface;
        }

        /// <summary>
        /// Every parcel that currently exists here. The host uses it to answer "what is in this depot" when a
        /// customer turns up asking for something; a client sees only what it has been told about, which is
        /// the same set, because parcels are not culled yet.
        /// </summary>
        public static IEnumerable<Parcel> AllParcels => Parcels.Values;

        public static void RegisterParcel(int objectId, Parcel parcel) => Parcels[objectId] = parcel;

        public static void UnregisterParcel(int objectId) => Parcels.Remove(objectId);

        public static Parcel FindParcel(int objectId) =>
            Parcels.TryGetValue(objectId, out Parcel parcel) ? parcel : null;

        /// <summary>Rebuilds a surface from what travelled over the network.</summary>
        public static StorageSurface Resolve(SurfaceKind kind, int id)
        {
            switch (kind)
            {
                case SurfaceKind.Shelf:
                    return Shelves.TryGetValue(id, out StorageSurface shelf) ? shelf : null;

                case SurfaceKind.ParcelTop:
                    Parcel owner = FindParcel(id);
                    return owner != null ? owner.Top : null;

                default:
                    return null;
            }
        }

        /// <summary>Describes a surface in the two numbers that a parcel replicates.</summary>
        public static bool Describe(StorageSurface surface, out SurfaceKind kind, out int id)
        {
            kind = SurfaceKind.None;
            id = 0;

            if (surface == null)
            {
                return false;
            }

            if (surface.Owner != null)
            {
                kind = SurfaceKind.ParcelTop;
                id = surface.Owner.ObjectId;
                return true;
            }

            if (surface.ShelfId >= 0)
            {
                kind = SurfaceKind.Shelf;
                id = surface.ShelfId;
                return true;
            }

            Debug.LogError($"[BOXCO] Surface '{surface.name}' has no id, so nothing can be placed on it.", surface);
            return false;
        }
    }
}
