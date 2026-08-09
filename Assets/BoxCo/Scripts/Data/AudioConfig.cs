using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// Soundscape settings. Small for now because it exists to answer one question early: can a ticking
    /// parcel be found by ear in a working depot. The GDD is blunt that if the mix does not carry the tick,
    /// the entire defect mechanic - the isolator, the 150 penalty, half the comedy - does not exist.
    ///
    /// It grows into the real mix in milestone M4, where these sources move onto named mixer groups.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Audio Config", fileName = "AudioConfig")]
    public sealed class AudioConfig : ScriptableObject
    {
        [Header("Warehouse ambience")]
        [Tooltip("Looping machine noise. Stands in for the conveyors until they exist.")]
        public AudioClip ambienceLoop;

        public float ambienceVolume = 0.7f;
        public float ambienceMinDistance = 3f;
        public float ambienceMaxDistance = 22f;

        [Header("Defect sources")]
        [Tooltip("Loud enough to notice across a noisy room, quiet enough that it still has to be hunted for.")]
        public float defectVolume = 1f;

        public float defectMinDistance = 1.5f;
        public float defectMaxDistance = 16f;

        [Tooltip("Logarithmic keeps a source audible far away while still giving a usable direction sense.")]
        public AudioRolloffMode defectRolloff = AudioRolloffMode.Logarithmic;
    }
}
