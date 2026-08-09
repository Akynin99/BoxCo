using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using FishNet;
using FishNet.Transporting;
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

        private Transform _greybox;

        private void Start()
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (registry == null)
            {
                Debug.LogError("[BOXCO] Depot cannot start: no content registry loaded.", this);
                return;
            }

            Transform greybox = DepotGreyboxBuilder.Build(
                registry.Greybox, registry.Balance, registry.Destinations, registry.Defects, transform);

            _greybox = greybox;

            // Scenery every machine builds for itself: the shell above, and the room tone here.
            var ambience = GetComponent<DepotAudioSpike>();
            if (ambience != null && ambience.enabled)
            {
                ambience.BuildAmbience(registry, greybox);
            }

            // Parcels are game state, and game state has one writer. A client builds the same greybox for
            // itself - it is deterministic scenery - but waits to be told which parcels exist.
            //
            // The session usually is not up yet at this point, because the launcher starts it in the same
            // frame, so the spawn waits for the server rather than testing for it once and giving up.
            if (InstanceFinder.IsServerStarted)
            {
                SpawnWorld(registry);
            }
            else if (InstanceFinder.NetworkManager != null)
            {
                InstanceFinder.ServerManager.OnServerConnectionState += OnServerConnectionState;
            }
        }

        private void OnDestroy()
        {
            if (InstanceFinder.NetworkManager != null)
            {
                InstanceFinder.ServerManager.OnServerConnectionState -= OnServerConnectionState;
            }
        }

        private void OnServerConnectionState(ServerConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Started)
            {
                return;
            }

            InstanceFinder.ServerManager.OnServerConnectionState -= OnServerConnectionState;

            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (registry != null)
            {
                SpawnWorld(registry);
            }
        }

        private void SpawnWorld(DefinitionRegistry registry)
        {
            // With a shift running, the cargo in the depot is the truck's manifest and what customers hand
            // in. Sample parcels would be neither, and they would be scored as if they were.
            if (SpawnSession(registry))
            {
                return;
            }

            // The audio spike lays out its own parcels, so the ordinary sample row would only clutter it.
            var spike = GetComponent<DepotAudioSpike>();
            if (spike != null && spike.enabled)
            {
                spike.SpawnParcels(registry, _greybox);
                return;
            }

            SpawnSampleParcels(registry, _greybox);
        }

        private bool SpawnSession(DefinitionRegistry registry)
        {
            if (registry.SessionPrefab == null)
            {
                Debug.LogWarning("[BOXCO] No session prefab in the registry, so the depot runs without a shift.", this);
                return false;
            }

            GameObject instance = Instantiate(registry.SessionPrefab);
            InstanceFinder.ServerManager.Spawn(instance);
            return true;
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
