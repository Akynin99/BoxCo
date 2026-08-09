using BoxCo.Data;
using FishNet;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Spawns parcels. Everything a parcel is made of comes from data, which is why there is one prefab for
    /// every parcel type in the game rather than one prefab per type.
    ///
    /// Only the server may create parcels. A client that spawned its own would be inventing cargo, and the
    /// host would have no idea it existed - the first rule of the whole architecture is that game state has
    /// exactly one writer.
    /// </summary>
    public static class ParcelFactory
    {
        // Handed out in order rather than rolled, so two parcels on the same rack never read alike. Two
        // digits is what fits on a sticker; after a hundred parcels the numbers come round again, which is
        // only a problem once a shift is long enough for a customer to still be waiting by then.
        private static int _nextPickupCode;

        public static Parcel Create(
            ParcelDefinition definition,
            DefinitionRegistry registry,
            Vector3 position,
            Transform parent = null,
            int defectIndex = -1)
        {
            if (definition == null || registry == null || registry.Balance == null)
            {
                Debug.LogError("[BOXCO] Cannot spawn a parcel without a definition and a loaded registry.");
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

            // Resolved before anything is instantiated. The index is the only thing about a parcel type that
            // crosses the network, so a type the registry cannot number is a parcel that would arrive on
            // every client as an unidentifiable box - better to refuse to make it than to ship it broken.
            int definitionIndex = registry.IndexOfParcel(definition);
            if (definitionIndex < 0)
            {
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

            // Set before spawning: the definition index rides along with the spawn message, so a client never
            // sees a parcel that exists but has no idea what it is.
            // A type may be authored as always broken; a caller may break an ordinary one. The instance is
            // what carries it either way, so the two are resolved into one number here and nowhere else.
            if (defectIndex < 0 && definition.Defect != null)
            {
                defectIndex = registry.IndexOfDefect(definition.Defect);
            }

            _nextPickupCode = _nextPickupCode % 99 + 1;
            parcel.ServerInitialize(definitionIndex, _nextPickupCode, defectIndex, registry);
            InstanceFinder.ServerManager.Spawn(parcel.gameObject);

            return parcel;
        }
    }
}
