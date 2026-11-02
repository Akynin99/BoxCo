using System;
using BoxCo.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// Wires the settings screen to the settings themselves.
    ///
    /// A plain class rather than a component, because the same screen is opened from two places that have
    /// nothing else in common: the main menu, which exists before any player does, and the pause menu, which
    /// hangs off a player avatar. Duplicating tab logic and a rebinding list across both is how the two
    /// quietly stop agreeing about what a setting does.
    ///
    /// It owns no state of its own beyond the tab and an in-flight rebind. Everything it shows is read from
    /// GameSettings, and everything it changes is written straight back there.
    /// </summary>
    public sealed class SettingsPanel
    {
        private enum Tab
        {
            Audio,
            Controls,
            Graphics
        }

        // Only what the game actually reads. The input asset still carries template actions nothing listens
        // to, and offering those for rebinding would be offering nothing.
        private static readonly string[] RebindableActions =
            { "Move", "Sprint", "Crouch", "Jump", "Interact", "Inspect", "Drop", "Refuse" };

        private readonly VisualElement _root;
        private readonly VisualElement _pageAudio;
        private readonly VisualElement _pageControls;
        private readonly VisualElement _pageGraphics;
        private readonly Button _tabAudio;
        private readonly Button _tabControls;
        private readonly Button _tabGraphics;
        private readonly ScrollView _rebindList;
        private readonly VisualElement _fpsRow;
        private readonly Label _fpsStatus;

        private Tab _tab = Tab.Audio;
        private InputActionRebindingExtensions.RebindingOperation _rebind;

        /// <summary>The frame a rebind stopped on, so its Escape does not also navigate the screen back.</summary>
        public int RebindClosedFrame { get; private set; } = -1;

        public bool IsRebinding => _rebind != null;

        public SettingsPanel(VisualElement root, Action onBack)
        {
            _root = root;
            _pageAudio = root.Q<VisualElement>("page-audio");
            _pageControls = root.Q<VisualElement>("page-controls");
            _pageGraphics = root.Q<VisualElement>("page-graphics");
            _tabAudio = root.Q<Button>("tab-audio");
            _tabControls = root.Q<Button>("tab-controls");
            _tabGraphics = root.Q<Button>("tab-graphics");
            _rebindList = root.Q<ScrollView>("rebind-list");
            _fpsRow = root.Q<VisualElement>("fps-row");
            _fpsStatus = root.Q<Label>("fps-status");

            _tabAudio.clicked += () => SelectTab(Tab.Audio);
            _tabControls.clicked += () => SelectTab(Tab.Controls);
            _tabGraphics.clicked += () => SelectTab(Tab.Graphics);
            root.Q<Button>("back").clicked += () => onBack();

            BindVolume("volume-music", AudioBus.Music, "Музыка");
            BindVolume("volume-effects", AudioBus.Effects, "Звуки");
            BindVolume("volume-interface", AudioBus.Interface, "Интерфейс");

            var sensitivity = root.Q<Slider>("mouse-sensitivity");
            sensitivity.lowValue = 0.2f;
            sensitivity.highValue = 3f;
            sensitivity.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            sensitivity.label = SensitivityLabel(GameSettings.MouseSensitivity);
            sensitivity.RegisterValueChangedCallback(evt =>
            {
                GameSettings.MouseSensitivity = evt.newValue;
                sensitivity.label = SensitivityLabel(GameSettings.MouseSensitivity);
            });

            var sprint = root.Q<Toggle>("sprint-toggle");
            sprint.SetValueWithoutNotify(GameSettings.SprintIsToggle);
            sprint.RegisterValueChangedCallback(evt => GameSettings.SprintIsToggle = evt.newValue);

            var ghost = root.Q<Toggle>("hide-invalid-ghost");
            ghost.SetValueWithoutNotify(GameSettings.HideInvalidGhost);
            ghost.RegisterValueChangedCallback(evt => GameSettings.HideInvalidGhost = evt.newValue);

            var crouch = root.Q<Toggle>("crouch-toggle");
            crouch.SetValueWithoutNotify(GameSettings.CrouchIsToggle);
            crouch.RegisterValueChangedCallback(evt => GameSettings.CrouchIsToggle = evt.newValue);

            root.Q<Button>("reset-bindings").clicked += () =>
            {
                GameSettings.ResetBindings(InputSystem.actions);
                RebuildRebindList();
            };

            BuildFpsRow();
            SelectTab(Tab.Audio);
        }

        /// <summary>Called when the screen becomes visible, so it never shows a value somebody else changed.</summary>
        public void Refresh()
        {
            _root.Q<Toggle>("crouch-toggle").SetValueWithoutNotify(GameSettings.CrouchIsToggle);
            _root.Q<Toggle>("hide-invalid-ghost").SetValueWithoutNotify(GameSettings.HideInvalidGhost);
            SelectTab(_tab);
        }

        public void CancelRebind()
        {
            // Taken off the field before cancelling: cancelling fires the callback, the callback clears the
            // field, and the obvious version of this method then disposes a null.
            InputActionRebindingExtensions.RebindingOperation operation = _rebind;
            if (operation == null)
            {
                return;
            }

            _rebind = null;
            RebindClosedFrame = Time.frameCount;
            operation.Cancel();
            operation.Dispose();
        }

        // -------------------------------------------------------------------------------------------------
        // Tabs.
        // -------------------------------------------------------------------------------------------------

        private void SelectTab(Tab tab)
        {
            _tab = tab;
            SetVisible(_pageAudio, tab == Tab.Audio);
            SetVisible(_pageControls, tab == Tab.Controls);
            SetVisible(_pageGraphics, tab == Tab.Graphics);
            _tabAudio.EnableInClassList("tab-button--selected", tab == Tab.Audio);
            _tabControls.EnableInClassList("tab-button--selected", tab == Tab.Controls);
            _tabGraphics.EnableInClassList("tab-button--selected", tab == Tab.Graphics);

            if (tab == Tab.Controls)
            {
                RebuildRebindList();
            }

            if (tab == Tab.Graphics)
            {
                RefreshGraphics();
            }
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element != null)
            {
                element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        // -------------------------------------------------------------------------------------------------
        // Audio and look.
        // -------------------------------------------------------------------------------------------------

        private void BindVolume(string elementName, AudioBus bus, string title)
        {
            var slider = _root.Q<Slider>(elementName);
            slider.lowValue = 0f;
            slider.highValue = 1f;
            slider.SetValueWithoutNotify(GameSettings.VolumeOf(bus));
            slider.label = VolumeLabel(title, GameSettings.VolumeOf(bus));
            slider.RegisterValueChangedCallback(evt =>
            {
                GameSettings.SetVolume(bus, evt.newValue);
                slider.label = VolumeLabel(title, GameSettings.VolumeOf(bus));
            });
        }

        private static string VolumeLabel(string title, float value) =>
            $"{title} — {Mathf.RoundToInt(value * 100f)}%";

        private static string SensitivityLabel(float value) => $"Чувствительность мыши — {value:0.00}";

        // -------------------------------------------------------------------------------------------------
        // Graphics.
        // -------------------------------------------------------------------------------------------------

        private void BuildFpsRow()
        {
            _fpsRow.Clear();
            foreach (int option in GameSettings.FrameRateOptions)
            {
                int captured = option;
                var button = new Button(() =>
                {
                    GameSettings.FrameRateCap = captured;
                    RefreshGraphics();
                })
                {
                    text = captured.ToString()
                };

                button.AddToClassList("tab-button");
                _fpsRow.Add(button);
            }
        }

        /// <summary>
        /// Shows what was asked for next to what the engine reports. Without both there is no telling a
        /// setting that failed to save from one that saved and is being ignored.
        /// </summary>
        private void RefreshGraphics()
        {
            int index = 0;
            foreach (VisualElement child in _fpsRow.Children())
            {
                child.EnableInClassList("tab-button--selected",
                    GameSettings.FrameRateOptions[index] == GameSettings.FrameRateCap);
                index++;
            }

            if (_fpsStatus != null)
            {
                _fpsStatus.text =
                    $"Выбрано {GameSettings.FrameRateCap}, движок держит {Application.targetFrameRate}, "
                    + $"vsync {QualitySettings.vSyncCount}. "
                    + "В редакторе Game view ограничивает кадры по-своему — настоящее число видно в билде.";
            }
        }

        // -------------------------------------------------------------------------------------------------
        // Rebinding.
        // -------------------------------------------------------------------------------------------------

        private void RebuildRebindList()
        {
            if (_rebindList == null)
            {
                return;
            }

            _rebindList.Clear();
            InputActionAsset actions = InputSystem.actions;
            if (actions == null)
            {
                return;
            }

            foreach (string actionName in RebindableActions)
            {
                InputAction action = actions.FindAction($"Player/{actionName}");
                if (action == null)
                {
                    continue;
                }

                for (int i = 0; i < action.bindings.Count; i++)
                {
                    InputBinding binding = action.bindings[i];
                    if (binding.isComposite || !InputNames.IsKeyboardOrMouse(binding))
                    {
                        continue;
                    }

                    _rebindList.Add(BuildRebindRow(action, i, InputNames.RowTitle(actionName, binding)));
                }
            }
        }

        private VisualElement BuildRebindRow(InputAction action, int bindingIndex, string title)
        {
            var row = new VisualElement();
            row.AddToClassList("rebind-row");

            var name = new Label(title);
            name.AddToClassList("key-name");
            row.Add(name);

            var button = new Button { text = InputNames.KeyLabel(action.bindings[bindingIndex]) };
            button.AddToClassList("rebind-button");
            button.clicked += () => StartRebind(action, bindingIndex, button);
            row.Add(button);

            return row;
        }

        private void StartRebind(InputAction action, int bindingIndex, Button button)
        {
            if (_rebind != null)
            {
                return;
            }

            // The action has to be off while it is being listened to, or the rebind sees its own input.
            action.Disable();
            button.text = "нажми клавишу…";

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
            RebindClosedFrame = Time.frameCount;
            action.Enable();
            RebuildRebindList();
        }
    }
}
