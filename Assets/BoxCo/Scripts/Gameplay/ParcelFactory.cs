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
        public static Parcel Create(
            ParcelDefinition definition,
            DefinitionRegistry registry,
            Vector3 position,
            Transform parent = null)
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
            parcel.ServerInitialize(definition, registry);
            InstanceFinder.ServerManager.Spawn(parcel.gameObject);

            return parcel;
        }
    }
}
