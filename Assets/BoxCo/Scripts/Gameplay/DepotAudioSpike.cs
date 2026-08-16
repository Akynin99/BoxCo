using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The audio test rig from the GDD: a noisy depot, a pile of parcels, one of which ticks.
    ///
    /// This is a measurement, not a feature. It answers whether a defective parcel can be located by ear
    /// before any of the systems that depend on that are built, and it is deleted once the answer is known.
    /// Disable the component to play the depot normally.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DepotAudioSpike : MonoBehaviour
    {
        [Header("Scatter")]
        [SerializeField] private int decoyParcels = 9;
        [SerializeField] private Vector3 scatterCenter = new Vector3(0f, 1f, 0f);
        [SerializeField] private float scatterRadius = 7f;

        [Header("Ambience")]
        [Tooltip("Machine noise is spread around the room rather than played flat, or there is no room tone " +
                 "to hunt through and the test is easier than the real game.")]
        [SerializeField] private Vector3[] ambiencePoints =
        {
            new Vector3(-9f, 1.5f, 0f),
            new Vector3(-3f, 1.5f, -5f),
            new Vector3(3f, 1.5f, -5f),
            new Vector3(9f, 1.5f, 4f)
        };

        /// <summary>
        /// Room tone, built on every machine. Ambience is presentation, not game state: it is deterministic
        /// scenery that each client can make for itself, and routing it through the server would be both
        /// pointless traffic and - as happened once - a silent client when the spawn path became server only.
        /// </summary>
        public void BuildAmbience(DefinitionRegistry registry, Transform parent)
        {
            AudioConfig audio = registry.Audio;
            if (audio == null)
            {
                Debug.LogError("[BOXCO] Audio spike needs an audio config on the definition registry.", this);
                return;
            }

            BuildAmbience(audio, parent);
        }

        /// <summary>The parcels themselves are game state, so only the server lays them out.</summary>
        public void SpawnParcels(DefinitionRegistry registry, Transform parent)
        {
            ParcelDefinition ticking = FindDefectiveParcel(registry);
            if (ticking == null)
            {
                Debug.LogError("[BOXCO] Audio spike found no parcel type carrying a defect.", this);
                return;
            }

            if (ticking.Defect.LoopSound == null)
            {
                Debug.LogWarning(
                    $"[BOXCO] Defect '{ticking.Defect.Id}' has no loop sound assigned, so the spike is silent. " +
                    "Drop a clip into the defect asset.", this);
            }

            SpawnDecoys(registry, ticking, parent);

            Vector3 position = ScatterPoint();
            ParcelFactory.Create(ticking, registry, position, parent);

            // Needed to score the test afterwards. Do not read the console before running it.
            Debug.Log($"[BOXCO] Audio spike: the ticking parcel is at x {position.x:0.0}, z {position.z:0.0}.");
        }

        private void BuildAmbience(AudioConfig audio, Transform parent)
        {
            if (audio.ambienceLoop == null)
            {
                Debug.LogWarning("[BOXCO] Audio config has no ambience loop, so the depot will be silent.", this);
                return;
            }

            foreach (Vector3 point in ambiencePoints)
            {
                var go = new GameObject("Ambience");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = point;

                var source = go.AddComponent<AudioSource>();
                source.clip = audio.ambienceLoop;
                source.loop = true;
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = audio.ambienceMinDistance;
                source.maxDistance = audio.ambienceMaxDistance;
                source.dopplerLevel = 0f;

                // Not registered with the audio bus: the gate owns this volume outright, every frame,
                // sliders included, because two writers taking turns is how a volume ends up wrong.
                go.AddComponent<AmbienceGate>().Configure(source, audio.ambienceVolume);

                // Offset the start of each loop so four copies of one clip do not phase into a single tone.
                source.time = Random.Range(0f, audio.ambienceLoop.length);
                source.Play();
            }
        }

        private void SpawnDecoys(DefinitionRegistry registry, ParcelDefinition exclude, Transform parent)
        {
            var clean = new List<ParcelDefinition>();
            foreach (ParcelDefinition definition in registry.Parcels)
            {
                if (definition != null && definition != exclude && !definition.HasDefect)
                {
                    clean.Add(definition);
                }
            }

            if (clean.Count == 0)
            {
                return;
            }

            for (int i = 0; i < decoyParcels; i++)
            {
                ParcelFactory.Create(clean[i % clean.Count], registry, ScatterPoint(), parent);
            }
        }

        private static ParcelDefinition FindDefectiveParcel(DefinitionRegistry registry)
        {
            foreach (ParcelDefinition definition in registry.Parcels)
            {
                if (definition != null && definition.HasDefect)
                {
                    return definition;
                }
            }

            return null;
        }

        private Vector3 ScatterPoint()
        {
            Vector2 offset = Random.insideUnitCircle * scatterRadius;
            return scatterCenter + new Vector3(offset.x, 0f, offset.y);
        }
    }
}
