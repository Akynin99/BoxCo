using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The depot's room tone: looping machine noise spread around the hall.
    ///
    /// This began as the GDD v1 audio spike (find the ticking parcel by ear); the hidden-defect mechanic
    /// went with that GDD, and the ambience stayed because a silent warehouse reads as a bug. The name
    /// stays until authored sound replaces the whole thing.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DepotAudioSpike : MonoBehaviour
    {
        [Header("Ambience")]
        [Tooltip("Machine noise is spread around the room rather than played flat, so the building has " +
                 "a direction to it.")]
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
                Debug.LogError("[BOXCO] Ambience needs an audio config on the definition registry.", this);
                return;
            }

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
    }
}
