using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Core
{
    /// <summary>
    /// Plays the one-off sounds and hands out the looping ones, so no caller has to know how an
    /// AudioSource is set up or which slider it answers to.
    ///
    /// Every entry point takes a missing clip as "this sound has not been found yet" and stays silent.
    /// That is what lets the whole game be wired for sound before a single file exists: an empty slot
    /// costs nothing, breaks nothing, and is filled by dropping a file into the audio config.
    /// </summary>
    public static class Sfx
    {
        private static AudioSource _interface;

        private static AudioConfig Config =>
            GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Audio
                : null;

        // -------------------------------------------------------------------------------------------------
        // Interface. One flat source that outlives every scene, because menus do.
        // -------------------------------------------------------------------------------------------------

        public static void PlayUiHover()
        {
            AudioConfig audio = Config;
            if (audio != null)
            {
                PlayFlat(audio.uiHover, audio.uiHoverVolume);
            }
        }

        public static void PlayUiClick()
        {
            AudioConfig audio = Config;
            if (audio != null)
            {
                PlayFlat(audio.uiClick, audio.uiClickVolume);
            }
        }

        private static void PlayFlat(AudioClip clip, float volume)
        {
            if (clip == null)
            {
                return;
            }

            if (_interface == null)
            {
                var host = new GameObject("[UiAudio]");
                Object.DontDestroyOnLoad(host);
                _interface = host.AddComponent<AudioSource>();
                _interface.playOnAwake = false;

                // Flat: an interface has no position in the world, and panning a menu click to the left
                // because the player happens to be facing east is nonsense.
                _interface.spatialBlend = 0f;
            }

            // The slider is read at the moment of playing rather than kept on the source, because
            // PlayOneShot mixes several clips through one source and each wants its own level.
            _interface.PlayOneShot(clip, volume * GameSettings.VolumeOf(AudioBus.Interface));
        }

        // -------------------------------------------------------------------------------------------------
        // The world.
        // -------------------------------------------------------------------------------------------------

        /// <summary>The clunk of a button on a wall, at the button.</summary>
        public static void PlayButton(Vector3 position)
        {
            AudioConfig audio = Config;
            if (audio != null)
            {
                PlayAt(audio.buttonPress, position, audio.buttonVolume,
                    audio.buttonMinDistance, audio.buttonMaxDistance);
            }
        }

        /// <summary>
        /// A one-shot at a point in the world, on a source that cleans itself up.
        ///
        /// A source per shot rather than a pool: these fire a handful of times a day, and a pool would be
        /// machinery guarding against a cost that is not there.
        /// </summary>
        public static void PlayAt(
            AudioClip clip, Vector3 position, float volume, float minDistance, float maxDistance, float pitch = 1f)
        {
            if (clip == null)
            {
                return;
            }

            var host = new GameObject($"[Sfx] {clip.name}");
            host.transform.position = position;

            AudioSource source = Configure(
                host, clip, volume * GameSettings.VolumeOf(AudioBus.Effects), minDistance, maxDistance);
            source.loop = false;
            source.pitch = Mathf.Max(0.05f, pitch);
            source.Play();

            // A pitched-down clip plays longer than it is; the host waits for the sound, not the file.
            Object.Destroy(host, clip.length / source.pitch + 0.1f);
        }

        /// <summary>
        /// A looping source parented to something that moves, handed back for the caller to drive.
        ///
        /// Deliberately not registered with the audio buses. Every loop this hands out has its volume
        /// driven by something - a train's speed, an engine's revs - and a bus writing the same field
        /// whenever a slider moves would be a second writer taking turns with the first. The caller owns
        /// the volume outright and multiplies the slider in itself, the way the room tone's gate does.
        ///
        /// Returns null when there is no clip, and every caller has to cope with that.
        /// </summary>
        public static AudioSource CreateLoop(
            Transform parent, string name, AudioClip clip, float minDistance, float maxDistance)
        {
            if (clip == null || parent == null)
            {
                return null;
            }

            var host = new GameObject(name);
            host.transform.SetParent(parent, false);

            AudioSource source = Configure(host, clip, 0f, minDistance, maxDistance);
            source.loop = true;
            source.Play();
            return source;
        }

        private static AudioSource Configure(
            GameObject host, AudioClip clip, float volume, float minDistance, float maxDistance)
        {
            var source = host.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = volume;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;

            // Off everywhere: the only things that move fast here are a train and a lorry on rails and
            // rails of their own, and a doppler shift on a looping clatter reads as a wobble.
            source.dopplerLevel = 0f;
            return source;
        }
    }
}
