using BoxCo.Core;
using BoxCo.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoxCo.UI
{
    /// <summary>
    /// The pause menu and everything behind it, drawn with IMGUI like the rest of the interface.
    ///
    /// Escape opens it, Escape closes it, and Escape inside the settings goes back one screen rather than out
    /// of the game - a menu that dumps you back into the depot when you meant to leave a submenu is the
    /// single most common way to lose a rebind halfway through.
    ///
    /// It only stops the world when one person is playing. With a second player in the depot the menu is a
    /// window over a game that carries on without you, which is the honest behaviour and also the only one
    /// that does not let one person freeze somebody else.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PauseMenu : MonoBehaviour
    {
        private enum Screen
        {
            Closed,
            Root,
            Settings
        }

        private enum Tab
        {
            Audio,
            Controls,
            Graphics
        }

        private const float PanelWidth = 520f;
        private const float RowHeight = 26f;

        private Screen _screen = Screen.Closed;
        private Tab _tab = Tab.Audio;

        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private GUIStyle _titleStyle;
        private GUIStyle _labelStyle;

        private InputActionRebindingExtensions.RebindingOperation _rebind;
        private string _rebindLabel;
        private Vector2 _controlsScroll;

        public bool IsOpen => _screen != Screen.Closed;

        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _interactor = GetComponent<PlayerInteractor>();
        }

        private void OnDisable()
        {
            CancelRebind();
            if (IsOpen)
            {
                Close();
            }

            // Unconditionally, because this component is what stopped the world and the session it would ask
            // may already be gone - quitting from the menu tears both down in an order nobody controls, and a
            // time scale left at zero survives into the next play session.
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        private void Update()
        {
            // Read straight off the device rather than through an action: Escape is what leaves a rebind, so
            // it must be the one key that can never itself be rebound.
            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            if (_rebind != null)
            {
                CancelRebind();
                return;
            }

            switch (_screen)
            {
                case Screen.Closed:
                    Open();
                    break;

                case Screen.Settings:
                    _screen = Screen.Root;
                    break;

                default:
                    Close();
                    break;
            }
        }

        private void Open()
        {
            _screen = Screen.Root;

            // Disabling the controller is what frees the mouse - it locks the cursor when it wakes and lets
            // it go when it sleeps, so there is one owner of the cursor rather than two disagreeing ones.
            SetPlayerEnabled(false);
            GameSession.Instance?.SetWorldPaused(true);
        }

        private void Close()
        {
            _screen = Screen.Closed;
            SetPlayerEnabled(true);
            GameSession.Instance?.SetWorldPaused(false);
        }

        private void SetPlayerEnabled(bool value)
        {
            if (_controller != null)
            {
                _controller.enabled = value;
            }

            if (_interactor != null)
            {
                _interactor.enabled = value;
            }
        }

        private void OnGUI()
        {
            if (_screen == Screen.Closed)
            {
                return;
            }

            _titleStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            _labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 14 };

            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(new Rect(0f, 0f, UnityEngine.Screen.width, UnityEngine.Screen.height),
                Texture2D.whiteTexture);
            GUI.color = Color.white;

            float height = _screen == Screen.Root ? 200f : 440f;
            var panel = new Rect(
                (UnityEngine.Screen.width - PanelWidth) * 0.5f,
                (UnityEngine.Screen.height - height) * 0.5f,
                PanelWidth, height);

            GUILayout.BeginArea(panel, GUI.skin.box);
            if (_screen == Screen.Root)
            {
                DrawRoot();
            }
            else
            {
                DrawSettings();
            }

            GUILayout.EndArea();
        }

        private void DrawRoot()
        {
            GUILayout.Label("Paused", _titleStyle);

            GameSession session = GameSession.Instance;
            GUILayout.Label(
                session != null && session.WorldPaused
                    ? "The depot is stopped."
                    : "The depot keeps running - somebody else is in it.",
                _labelStyle);

            GUILayout.Space(12f);

            if (GUILayout.Button("Resume", GUILayout.Height(RowHeight + 6f)))
            {
                Close();
            }

            if (GUILayout.Button("Settings", GUILayout.Height(RowHeight + 6f)))
            {
                _screen = Screen.Settings;
            }

            if (GUILayout.Button("Quit", GUILayout.Height(RowHeight + 6f)))
            {
                Quit();
            }
        }

        private void DrawSettings()
        {
            GUILayout.Label("Settings", _titleStyle);

            GUILayout.BeginHorizontal();
            DrawTabButton("Audio", Tab.Audio);
            DrawTabButton("Controls", Tab.Controls);
            DrawTabButton("Graphics", Tab.Graphics);
            GUILayout.EndHorizontal();

            GUILayout.Space(10f);

            switch (_tab)
            {
                case Tab.Audio:
                    DrawAudio();
                    break;

                case Tab.Controls:
                    DrawControls();
                    break;

                default:
                    DrawGraphics();
                    break;
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Back", GUILayout.Height(RowHeight + 4f)))
            {
                _screen = Screen.Root;
            }
        }

        private void DrawTabButton(string label, Tab tab)
        {
            bool selected = _tab == tab;
            GUI.color = selected ? Color.white : new Color(1f, 1f, 1f, 0.55f);
            if (GUILayout.Button(label, GUILayout.Height(RowHeight)))
            {
                _tab = tab;
            }

            GUI.color = Color.white;
        }

        private void DrawAudio()
        {
            DrawVolume("Music", AudioBus.Music);
            DrawVolume("Sound effects", AudioBus.Effects);
            DrawVolume("Interface", AudioBus.Interface);

            GUILayout.Space(8f);
            GUILayout.Label(
                "Music and interface sounds do not exist yet, so those two sliders are being remembered "
                + "rather than heard.", _labelStyle);
        }

        private void DrawVolume(string label, AudioBus bus)
        {
            float value = GameSettings.VolumeOf(bus);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}  {Mathf.RoundToInt(value * 100f)}%", _labelStyle, GUILayout.Width(190f));
            float next = GUILayout.HorizontalSlider(value, 0f, 1f, GUILayout.Height(RowHeight));
            GUILayout.EndHorizontal();

            if (!Mathf.Approximately(next, value))
            {
                GameSettings.SetVolume(bus, next);
            }
        }

        private void DrawControls()
        {
            float sensitivity = GameSettings.MouseSensitivity;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Mouse sensitivity  {sensitivity:0.00}", _labelStyle, GUILayout.Width(190f));
            float nextSensitivity = GUILayout.HorizontalSlider(sensitivity, 0.2f, 3f, GUILayout.Height(RowHeight));
            GUILayout.EndHorizontal();
            if (!Mathf.Approximately(nextSensitivity, sensitivity))
            {
                GameSettings.MouseSensitivity = nextSensitivity;
            }

            bool toggle = GUILayout.Toggle(GameSettings.SprintIsToggle, "  Sprint toggles instead of being held");
            if (toggle != GameSettings.SprintIsToggle)
            {
                GameSettings.SprintIsToggle = toggle;
            }

            GUILayout.Space(8f);

            InputActionAsset actions = InputSystem.actions;
            if (actions == null)
            {
                GUILayout.Label("No input actions asset is assigned in project settings.", _labelStyle);
                return;
            }

            _controlsScroll = GUILayout.BeginScrollView(_controlsScroll, GUILayout.Height(190f));
            foreach (string actionName in RebindableActions)
            {
                InputAction action = actions.FindAction($"Player/{actionName}");
                if (action != null)
                {
                    DrawActionBindings(action);
                }
            }

            GUILayout.EndScrollView();

            if (GUILayout.Button("Reset to defaults", GUILayout.Height(RowHeight)))
            {
                GameSettings.ResetBindings(actions);
            }
        }

        // Only what the game actually reads. The input asset came from the Unity template and still carries
        // actions nothing is listening to; offering those to be rebound would be offering nothing.
        private static readonly string[] RebindableActions =
            { "Move", "Sprint", "Jump", "Interact", "Drop", "Refuse" };

        private void DrawActionBindings(InputAction action)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding binding = action.bindings[i];
                if (binding.isComposite || !IsKeyboardOrMouse(binding))
                {
                    continue;
                }

                string label = binding.isPartOfComposite
                    ? $"{action.name} {binding.name}"
                    : action.name;

                GUILayout.BeginHorizontal();
                GUILayout.Label(label, _labelStyle, GUILayout.Width(190f));

                bool waiting = _rebind != null && _rebindLabel == label;
                string shown = waiting
                    ? "press a key..."
                    : InputControlPath.ToHumanReadableString(
                        binding.effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice);

                if (GUILayout.Button(shown, GUILayout.Height(RowHeight)) && _rebind == null)
                {
                    StartRebind(action, i, label);
                }

                GUILayout.EndHorizontal();
            }
        }

        private static bool IsKeyboardOrMouse(InputBinding binding)
        {
            string path = binding.effectivePath;
            return !string.IsNullOrEmpty(path)
                   && (path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>"));
        }

        private void StartRebind(InputAction action, int bindingIndex, string label)
        {
            _rebindLabel = label;

            // The action has to be off while it is being listened to, or the rebind sees its own input.
            action.Disable();
            _rebind = action.PerformInteractiveRebinding(bindingIndex)
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.05f)
                .OnCancel(_ => FinishRebind(action))
                .OnComplete(_ =>
                {
                    FinishRebind(action);
                    GameSettings.SaveBindings(InputSystem.actions);
                })
                .Start();
        }

        private void FinishRebind(InputAction action)
        {
            _rebind?.Dispose();
            _rebind = null;
            _rebindLabel = null;
            action.Enable();
        }

        private void CancelRebind()
        {
            // Taken off the field before cancelling: cancelling fires the callback, the callback clears the
            // field, and the obvious version of this method then disposes a null.
            InputActionRebindingExtensions.RebindingOperation operation = _rebind;
            if (operation == null)
            {
                return;
            }

            _rebind = null;
            _rebindLabel = null;
            operation.Cancel();
            operation.Dispose();
        }

        private void DrawGraphics()
        {
            GUILayout.Label("Frame rate limit", _labelStyle);

            GUILayout.BeginHorizontal();
            foreach (int option in GameSettings.FrameRateOptions)
            {
                bool selected = GameSettings.FrameRateCap == option;
                GUI.color = selected ? Color.white : new Color(1f, 1f, 1f, 0.55f);
                if (GUILayout.Button(option.ToString(), GUILayout.Height(RowHeight)))
                {
                    GameSettings.FrameRateCap = option;
                }

                GUI.color = Color.white;
            }

            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("Vertical sync is off, otherwise the monitor would overrule this.", _labelStyle);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
