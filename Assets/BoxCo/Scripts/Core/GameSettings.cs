using System;
using FishNet;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoxCo.Core
{
    /// <summary>
    /// Everything the player sets for themselves, and the only place it is written down.
    ///
    /// These are not game state. Volumes, key bindings and a frame cap belong to the machine somebody is
    /// sitting at, not to the depot - they are never replicated, never in the save file, and a client and a
    /// host may disagree about all of them. That is why they live in PlayerPrefs rather than anywhere near
    /// the host's authoritative world.
    /// </summary>
    public static class GameSettings
    {
        /// <summary>Caps offered in the graphics section, highest first.</summary>
        public static readonly int[] FrameRateOptions = { 240, 165, 144, 120, 90, 60, 30 };

        private const string VolumeKey = "boxco.volume.";
        private const string SensitivityKey = "boxco.look.sensitivity";
        private const string SprintToggleKey = "boxco.sprint.toggle";
        private const string CrouchToggleKey = "boxco.crouch.toggle";
        private const string FrameRateKey = "boxco.graphics.framerate";
        private const string InvalidGhostKey = "boxco.placement.hideInvalidGhost";
        private const string BindingsKey = "boxco.input.bindings";

        private static readonly float[] Volumes = { 1f, 1f, 1f };

        private static float _mouseSensitivity = 1f;
        private static bool _sprintIsToggle;
        private static bool _crouchIsToggle = true;
        private static int _frameRateCap = 60;

        /// <summary>Raised whenever anything changes, so open UI and live audio follow without polling.</summary>
        public static event Action Changed;

        public static float MouseSensitivity
        {
            get => _mouseSensitivity;
            set
            {
                _mouseSensitivity = Mathf.Clamp(value, 0.2f, 3f);
                PlayerPrefs.SetFloat(SensitivityKey, _mouseSensitivity);
                Commit();
            }
        }

        public static bool SprintIsToggle
        {
            get => _sprintIsToggle;
            set
            {
                _sprintIsToggle = value;
                PlayerPrefs.SetInt(SprintToggleKey, value ? 1 : 0);
                Commit();
            }
        }

        public static bool CrouchIsToggle
        {
            get => _crouchIsToggle;
            set
            {
                _crouchIsToggle = value;
                PlayerPrefs.SetInt(CrouchToggleKey, value ? 1 : 0);
                Commit();
            }
        }

        public static bool HideInvalidGhost
        {
            get => PlayerPrefs.GetInt(InvalidGhostKey, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(InvalidGhostKey, value ? 1 : 0);
                Commit();
            }
        }

        public static int FrameRateCap
        {
            get => _frameRateCap;
            set
            {
                _frameRateCap = Mathf.Max(1, value);
                PlayerPrefs.SetInt(FrameRateKey, _frameRateCap);
                ApplyFrameRate();
                Commit();
            }
        }

        public static float VolumeOf(AudioBus bus)
        {
            int index = (int)bus;
            return index >= 0 && index < Volumes.Length ? Volumes[index] : 1f;
        }

        public static void SetVolume(AudioBus bus, float value)
        {
            int index = (int)bus;
            if (index < 0 || index >= Volumes.Length)
            {
                return;
            }

            Volumes[index] = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(VolumeKey + bus, Volumes[index]);
            AudioBuses.Apply();
            Commit();
        }

        /// <summary>
        /// Reads everything back and applies it.
        ///
        /// Deliberately without an "already loaded" latch, and the frame cap is why. Statics survive
        /// entering play mode when domain reloading is off, but engine state like the target frame rate does
        /// not - so a latch means the second play session skips the one call that was actually doing
        /// anything, and the setting looks like it was never saved. Half a dozen PlayerPrefs reads cost
        /// nothing next to a setting that silently stops applying.
        /// </summary>
        public static void Load()
        {
            foreach (AudioBus bus in Enum.GetValues(typeof(AudioBus)))
            {
                Volumes[(int)bus] = PlayerPrefs.GetFloat(VolumeKey + bus, 1f);
            }

            _mouseSensitivity = PlayerPrefs.GetFloat(SensitivityKey, 1f);
            _sprintIsToggle = PlayerPrefs.GetInt(SprintToggleKey, 0) == 1;
            _crouchIsToggle = PlayerPrefs.GetInt(CrouchToggleKey, 1) == 1;

            // Sixty by default rather than uncapped: this is a co-op game people will run alongside a voice
            // client, and an unbounded frame rate on a greybox burns a laptop for nothing.
            _frameRateCap = PlayerPrefs.GetInt(FrameRateKey, 60);

            ApplyFrameRate();
            AudioBuses.Apply();
        }

        /// <summary>
        /// Restores rebound keys. Called once the input asset exists, which is later than everything else
        /// here - the actions are a project setting and are not loaded before the first scene.
        /// </summary>
        public static void LoadBindings(InputActionAsset actions)
        {
            if (actions == null)
            {
                return;
            }

            string json = PlayerPrefs.GetString(BindingsKey, string.Empty);
            if (!string.IsNullOrEmpty(json))
            {
                actions.LoadBindingOverridesFromJson(json);
            }
        }

        public static void SaveBindings(InputActionAsset actions)
        {
            if (actions == null)
            {
                return;
            }

            PlayerPrefs.SetString(BindingsKey, actions.SaveBindingOverridesAsJson());
            Commit();
        }

        public static void ResetBindings(InputActionAsset actions)
        {
            if (actions == null)
            {
                return;
            }

            actions.RemoveAllBindingOverrides();
            PlayerPrefs.DeleteKey(BindingsKey);
            Commit();
        }

        /// <summary>
        /// Puts the frame cap in force everywhere that has an opinion about it.
        ///
        /// FishNet is the complication. Its NetworkManager writes Application.targetFrameRate itself every
        /// time a server or client starts, from a per-manager value that defaults to five hundred - so a cap
        /// applied before the scene loads is silently overwritten the moment the depot joins its session,
        /// which is why this looked like a setting that never saved. Telling FishNet the number instead of
        /// racing it leaves exactly one writer.
        ///
        /// Public because the session has to ask for it again once the managers exist; nothing is set up yet
        /// when the settings first load.
        /// </summary>
        public static void ApplyFrameRate()
        {
            // VSync outranks targetFrameRate, so a cap that is quietly ignored is the usual reason a setting
            // like this appears to do nothing.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = _frameRateCap;

            if (InstanceFinder.NetworkManager == null)
            {
                return;
            }

            var capped = (ushort)Mathf.Clamp(_frameRateCap, 1, 500);
            InstanceFinder.ServerManager.SetFrameRate(capped);
            InstanceFinder.ClientManager.SetFrameRate(capped);
        }

        private static void Commit()
        {
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
