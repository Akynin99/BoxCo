using BoxCo.Data;
using FishNet;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>Everything a parcel is, decided before it exists. The factory turns one of these into a box.</summary>
    public struct ParcelSpec
    {
        public ParcelShape Shape;
        public StorageKind Storage;
        public bool Fragile;

        /// <summary>Heavy enough to crush what it stands on overnight. Unrelated to size (§02.1).</summary>
        public bool Heavy;

        public short Zone;

        /// <summary>Born flagged for the evening vehicle - a return a client brought in.</summary>
        public bool Outbound;
    }

    /// <summary>
    /// Spawns parcels. There is one parcel prefab in the game; everything a box is arrives as a spec,
    /// and the label number is handed out here so no two boxes in a session read alike.
    ///
    /// Only the server may create parcels. A client that spawned its own would be inventing cargo, and
    /// the host would have no idea it existed - the first rule of the whole architecture is that game
    /// state has exactly one writer.
    /// </summary>
    public static class ParcelFactory
    {
        // Handed out in order rather than rolled, so codes never repeat within a session. Four digits on
        // the label; starts high enough to look like a real waybill rather than a counter.
        private static short _nextNumber = 999;

        public static Parcel Create(
            DefinitionRegistry registry,
            Vector3 position,
            ParcelSpec spec,
            Transform parent = null)
        {
            if (registry == null || registry.Balance == null)
            {
                Debug.LogError("[BOXCO] Cannot spawn a parcel without a loaded registry.");
                return null;
            }

            if (!InstanceFinder.IsServerStarted)
            {
                Debug.LogError("[BOXCO] Only the server spawns parcels; this call came from a client.");
                return null;
            }

            if (registry.ParcelPrefab == null)
            {
                Debug.LogError("[BOXCO] The definition registry has no parcel prefab assigned.");
                return null;
            }

            GameObject instance = Object.Instantiate(registry.ParcelPrefab, position, Quaternion.identity, parent);
            var parcel = instance.GetComponent<Parcel>();
            if (parcel == null)
            {
                Debug.LogError("[BOXCO] The parcel prefab has no Parcel component.");
                Object.Destroy(instance);
                return null;
            }

            _nextNumber = (short)(_nextNumber >= 9999 ? 1000 : _nextNumber + 1);

            // Set before spawning: the spec rides along with the spawn message, so a client never sees a
            // parcel that exists but has no idea what it is.
            parcel.ServerInitialize(spec, _nextNumber);
            InstanceFinder.ServerManager.Spawn(parcel.gameObject);

            return parcel;
        }
    }
}
