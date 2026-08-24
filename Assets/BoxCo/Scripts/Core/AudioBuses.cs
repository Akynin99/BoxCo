using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Core
{
    /// <summary>Which volume slider a sound answers to.</summary>
    public enum AudioBus : byte
    {
        Music = 0,
        Effects = 1,
        Interface = 2
    }

    /// <summary>
    /// Scales every sound in the game by the slider it belongs to.
    ///
    /// Deliberately not an AudioMixer. A mixer is an asset with exposed parameters that has to be authored,
    /// wired and kept in step with the code that reads it; this is a list of sources and a multiplier, which
    /// is all three sliders currently need. When effects need routing rather than volume - reverb inside the
    /// fitting room, ducking under a bang - a mixer replaces this without any call site changing.
    ///
    /// A source registers the volume it wants at full slider, because the slider multiplies that rather than
    /// replacing it: a parcel's tick and the room tone are not meant to be equally loud.
    /// </summary>
    public static class AudioBuses
    {
        private readonly struct Entry
        {
            public Entry(AudioSource source, AudioBus bus, float baseVolume)
            {
                Source = source;
                Bus = bus;
                BaseVolume = baseVolume;
            }

            public AudioSource Source { get; }
            public AudioBus Bus { get; }
            public float BaseVolume { get; }
        }

        private static readonly List<Entry> Sources = new List<Entry>();

        public static void Register(AudioSource source, AudioBus bus, float baseVolume)
        {
            if (source == null)
            {
                return;
            }

            Sources.Add(new Entry(source, bus, baseVolume));
            source.volume = baseVolume * GameSettings.VolumeOf(bus);
        }

        /// <summary>Re-applies every slider. Sources whose object has gone are dropped as they are found.</summary>
        public static void Apply()
        {
            for (int i = Sources.Count - 1; i >= 0; i--)
            {
                Entry entry = Sources[i];
                if (entry.Source == null)
                {
                    Sources.RemoveAt(i);
                    continue;
                }

                entry.Source.volume = entry.BaseVolume * GameSettings.VolumeOf(entry.Bus);
            }
        }
    }
}
