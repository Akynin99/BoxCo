using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Puts the depot scene together at play time: the placeholder shell plus a few sample parcels, so
    /// that the content pipeline is visible end to end without a single authored parcel prefab.
    /// </summary>
    public sealed class DepotBootstrap : MonoBehaviour
    {
        [Header("Sample parcels")]
        [SerializeField] private int sampleParcelCount = 3;
        [SerializeField] private Vector3 sampleSpawnOrigin = new Vector3(-1.2f, 1.2f, 2f);
        [SerializeField] private float sampleSpawnSpacing = 1.2f;

        private void Start()
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (registry == null)
            {
                Debug.LogError("[BOXCO] Depot cannot start: no content registry loaded.", this);
                return;
            }

            Transform greybox = DepotGreyboxBuilder.Build(
                registry.Greybox, registry.Balance, registry.Destinations, transform);
            SpawnSampleParcels(registry, greybox);
        }

        private void SpawnSampleParcels(DefinitionRegistry registry, Transform parent)
        {
            if (registry.Balance == null || registry.Parcels == null || registry.Parcels.Count == 0)
            {
                Debug.LogWarning("[BOXCO] No parcel types authored yet, so nothing was spawned.", this);
                return;
            }

            // Cycle through the authored types so the count is about how many boxes are handy to test
            // carrying and sorting with, not about how many parcel types happen to exist.
            for (int i = 0; i < sampleParcelCount; i++)
            {
                ParcelDefinition definition = registry.Parcels[i % registry.Parcels.Count];
                Vector3 position = sampleSpawnOrigin + new Vector3(i * sampleSpawnSpacing, 0f, 0f);
                ParcelFactory.Create(definition, registry.Balance, position, parent);
            }
        }
    }
}
