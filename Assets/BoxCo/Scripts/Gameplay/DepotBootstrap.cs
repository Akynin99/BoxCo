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
        [SerializeField] private int sampleParcelCount = 6;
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

            Transform greybox = DepotGreyboxBuilder.Build(registry.Greybox, registry.Balance, transform);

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
            // With a session running, the cargo in the depot is the pallet's manifest and what clients
            // hand in. Sample parcels would be neither, and they would be scored as if they were.
            if (SpawnSession(registry))
            {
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
            if (registry.Balance == null)
            {
                Debug.LogWarning("[BOXCO] No balance config, so no sample parcels were spawned.", this);
                return;
            }

            // Cycle through the shapes and zones so the row exercises the whole generator, not one box.
            int zones = registry.Greybox != null && registry.Greybox.rackZones != null
                ? Mathf.Clamp(registry.Greybox.startingRacks, 1, Mathf.Max(1, registry.Greybox.rackZones.Length))
                : 1;

            ParcelShapeEntry[] shapes = registry.Balance.parcelShapes;
            int shapeCount = shapes != null ? shapes.Length : 0;

            for (int i = 0; i < sampleParcelCount; i++)
            {
                Vector3 position = sampleSpawnOrigin + new Vector3(i * sampleSpawnSpacing, 0f, 0f);
                ParcelFactory.Create(registry, position, new ParcelSpec
                {
                    Shape = shapeCount > 0 ? shapes[i % shapeCount].shape : ParcelShape.Standard,
                    Storage = StorageKind.Normal,
                    Fragile = i % 4 == 1,
                    Zone = (short)(i % zones),
                    Outbound = false
                }, parent);
            }
        }
    }
}
