using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// The cats' voices, in one asset that takes recordings dropped straight in.
    ///
    /// Three sounds carry the scene: the one that makes the player turn round, the one the song is
    /// sung with, and the one the cat with the letter says at the end. The song is one recording
    /// shifted to every note, so it needs to know what note that recording is - and rather than ask
    /// for a number nobody has, it listens to the clip and works the note out, unless one is given.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Choir Sounds", fileName = "ChoirSounds")]
    public sealed class ChoirSounds : ScriptableObject
    {
        [Header("The three that matter")]
        [Tooltip("One questioning meow, from the middle cat, to make the player look round.")]
        public AudioClip call;

        [Tooltip("The meow the tune is sung with. Every note is this clip shifted in pitch.")]
        public AudioClip singing;

        [Tooltip("What the cat with the letter says after the song.")]
        public AudioClip final;

        [Header("Optional")]
        [Tooltip("The note the singing clip is sung at, as a MIDI number (60 = middle C). Leave 0 and it is " +
                 "measured from the recording when the scene first needs it.")]
        public int singingMidi;

        [Tooltip("Other recordings for the cats behind the lead, one per cat in turn. Empty means they all " +
                 "use the singing clip, told apart only by interval and detune.")]
        public AudioClip[] singingOthers;

        [Tooltip("Played when a cat is stroked. Silent if empty.")]
        public AudioClip purr;

        private int _measuredMidi;
        private AudioClip _measuredFrom;

        /// <summary>The singing clip's note: declared if it was, measured otherwise, 72 if neither works.</summary>
        public int SingingMidi
        {
            get
            {
                if (singingMidi > 0)
                {
                    return singingMidi;
                }

                if (singing == null)
                {
                    return 72;
                }

                if (_measuredFrom != singing)
                {
                    _measuredFrom = singing;
                    _measuredMidi = PitchOf(singing);
                }

                return _measuredMidi;
            }
        }

        /// <summary>
        /// The pitch of a recording, by autocorrelation over the loudest stretch of it.
        ///
        /// Good enough for a meow: one voice, one note that wanders a little. It is not a tuner. The
        /// loudest stretch is used because a meow starts with breath and ends with a fall, and the
        /// note somebody would name is the open vowel in the middle.
        /// </summary>
        private static int PitchOf(AudioClip clip)
        {
            const int fallback = 72;
            if (clip == null || clip.samples == 0 || clip.channels == 0)
            {
                return fallback;
            }

            // Clips are not preloaded in this project, and an unloaded clip reads back as nothing.
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                clip.LoadAudioData();
            }

            var data = new float[clip.samples * clip.channels];
            if (clip.loadState != AudioDataLoadState.Loaded || !clip.GetData(data, 0))
            {
                Debug.LogWarning($"[BOXCO] Could not read '{clip.name}' to find its note - set singingMidi by hand. Assuming C5.");
                return fallback;
            }

            // Mixed down to one channel.
            int channels = clip.channels;
            int length = clip.samples;
            var mono = new float[length];
            for (int i = 0; i < length; i++)
            {
                float sum = 0f;
                for (int c = 0; c < channels; c++)
                {
                    sum += data[i * channels + c];
                }

                mono[i] = sum / channels;
            }

            int rate = clip.frequency;
            int window = Mathf.Min(length, Mathf.RoundToInt(rate * 0.06f));
            if (window < 64)
            {
                return fallback;
            }

            // The loudest window, by energy, stepping in quarter windows.
            int bestStart = 0;
            float bestEnergy = -1f;
            for (int start = 0; start + window <= length; start += Mathf.Max(1, window / 4))
            {
                float energy = 0f;
                for (int i = start; i < start + window; i++)
                {
                    energy += mono[i] * mono[i];
                }

                if (energy > bestEnergy)
                {
                    bestEnergy = energy;
                    bestStart = start;
                }
            }

            if (bestEnergy <= 0f)
            {
                return fallback;
            }

            // Normalised autocorrelation across the range a cat can sing, best lag wins.
            int minLag = Mathf.Max(1, rate / 1200);
            int maxLag = Mathf.Min(window / 2, rate / 70);
            float bestScore = -1f;
            int bestLag = 0;
            for (int lag = minLag; lag <= maxLag; lag++)
            {
                float dot = 0f;
                float a = 0f;
                float b = 0f;
                for (int i = bestStart; i < bestStart + window - lag; i++)
                {
                    float x = mono[i];
                    float y = mono[i + lag];
                    dot += x * y;
                    a += x * x;
                    b += y * y;
                }

                float score = a > 0f && b > 0f ? dot / Mathf.Sqrt(a * b) : -1f;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestLag = lag;
                }
            }

            if (bestLag == 0 || bestScore < 0.3f)
            {
                Debug.LogWarning($"[BOXCO] No clear note in '{clip.name}' - set singingMidi by hand. Assuming C5.");
                return fallback;
            }

            float hz = (float)rate / bestLag;
            int midi = Mathf.RoundToInt(69f + 12f * Mathf.Log(hz / 440f, 2f));
            Debug.Log($"[BOXCO] '{clip.name}' sings at about {hz:0} Hz, MIDI {midi}.");
            return midi;
        }
    }
}
