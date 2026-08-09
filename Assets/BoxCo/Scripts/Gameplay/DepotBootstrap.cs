using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using FishNet;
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

            // Parcels do not replicate yet - that is the next step of M2 - so a networked session spawns
            // none. An empty depot reads as "not built yet"; boxes that exist for one player and not for
            // another read as a bug, and would send us hunting one that is not there.
            if (InstanceFinder.NetworkManager != null)
            {
                Debug.Log("[BOXCO] Networked session: sample parcels are skipped until parcels replicate. " +
                          "Disable the NetworkManager object to iterate on carrying offline.");
                return;
            }

            // The audio spike lays out its own parcels, so the ordinary sample row would only clutter it.
            var spike = GetComponent<DepotAudioSpike>();
            if (spike != null && spike.enabled)
            {
                spike.Run(registry, greybox);
                return;
            }

            SpawnSampleParcels(registry, greybox);
        }

        private void SpawnSampleParcels(DefinitionRegistry registry, Transform parent)
        {
            if (registry.Balance == null || registry.Parcels == null || registry.Parcels.Count == 0)
            {
                Debug.LogWarning("[BOXCO] No parcel types authored yet, so nothing was spawned.", this);
                return;
            }

            // Clean types only: a defective parcel is for the audio spike, not for a row of test boxes that
            // would then tick at whoever is iterating on carrying.
            var clean = new List<ParcelDefinition>();
            foreach (ParcelDefinition definition in registry.Parcels)
            {
                if (definition != null && !definition.HasDefect)
                {
                    clean.Add(definition);
                }
            }

            if (clean.Count == 0)
            {
                return;
            }

            // Cycle through the authored types so the count is about how many boxes are handy to test
            // carrying and sorting with, not about how many parcel types happen to exist.
            for (int i = 0; i < sampleParcelCount; i++)
            {
                Vector3 position = sampleSpawnOrigin + new Vector3(i * sampleSpawnSpacing, 0f, 0f);
                ParcelFactory.Create(clean[i % clean.Count], registry, position, parent);
            }
        }
    }
}
