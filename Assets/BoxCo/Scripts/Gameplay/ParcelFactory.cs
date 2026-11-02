using BoxCo.Data;
using FishNet;
using System.Collections.Generic;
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

        /// <summary>Born flagged for the evening vehicle - a return a client brought in.</summary>
        public bool Outbound;

        public bool TryAdd(ParcelPropertyEntry entry, bool cold, bool heavy)
        {
            if ((entry.heavy && !heavy) || (entry.storage == StorageKind.Cold && !cold)
                || (entry.storage != StorageKind.Normal && Storage != StorageKind.Normal && Storage != entry.storage))
                return false;
            Fragile |= entry.fragile;
            Heavy |= entry.heavy;
            if (entry.storage != StorageKind.Normal) Storage = entry.storage;
            return true;
        }

        public void RollProperties(BalanceConfig balance, bool cold, bool heavy)
        {
            foreach (ParcelPropertyEntry entry in balance.parcelProperties)
                if (entry.chance >= 1f || UnityEngine.Random.value < entry.chance)
                    TryAdd(entry, cold, heavy);
        }
    }

    /// <summary>
    /// Spawns parcels. There is one parcel prefab in the game; everything a box is arrives as a spec,
    /// and an unused recipient is picked here so no two live boxes have the same name.
    ///
    /// Only the server may create parcels. A client that spawned its own would be inventing cargo, and
    /// the host would have no idea it existed - the first rule of the whole architecture is that game
    /// state has exactly one writer.
    /// </summary>
    public static class ParcelFactory
    {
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

            string[] names = registry.CustomerLines != null ? registry.CustomerLines.recipientNames : null;
            if (names == null || names.Length == 0)
            {
                Debug.LogError("[BOXCO] Cannot spawn a parcel without recipient names.");
                return null;
            }

            var usedNames = new HashSet<string>();
            foreach (Parcel live in SurfaceRegistry.AllParcels)
            {
                if (live != null && live.Recipient >= 0 && live.Recipient < names.Length)
                {
                    usedNames.Add(names[live.Recipient]);
                }
            }

            int start = Random.Range(0, names.Length);
            int recipient = -1;
            for (int i = 0; i < names.Length; i++)
            {
                int candidate = (start + i) % names.Length;
                if (!string.IsNullOrWhiteSpace(names[candidate]) && !usedNames.Contains(names[candidate]))
                {
                    recipient = candidate;
                    break;
                }
            }

            if (recipient < 0)
            {
                Debug.LogError("[BOXCO] Cannot spawn a parcel: all recipient names are in use.");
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

            // Set before spawning: the spec rides along with the spawn message, so a client never sees a
            // parcel that exists but has no idea what it is.
            parcel.ServerInitialize(spec, (short)recipient);
            InstanceFinder.ServerManager.Spawn(parcel.gameObject);

            return parcel;
        }
    }
}
