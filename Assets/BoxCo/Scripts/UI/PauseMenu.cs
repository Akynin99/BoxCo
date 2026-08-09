using BoxCo.Core;
using BoxCo.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// The pause menu, the settings behind it and the F1 help sheet, running on UI Toolkit.
    ///
    /// One component owns every full-screen menu, for the reason it always has: there can only be one owner
    /// of Escape, of the cursor and of whether the player can move. What is on each screen lives in UXML;
    /// this file only decides which screen is up and what the widgets do.
    ///
    /// It stops the world only when one person is playing; with somebody else in the depot the menu is a
    /// window over a game that carries on, which is the honest behaviour and the only one that does not let
    /// one player freeze another. The file is saved with a UTF-8 BOM - it carries Cyrillic literals, and
    /// without the mark the compiler may read them in the system codepage.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PauseMenu : MonoBehaviour
    {
        private enum Screen
        {
            Closed,
            Root,
            Settings,
            Help
        }

        private enum Tab
        {
            Audio,
            Controls,
            Graphics
        }

        // Only what the game actually reads. The input asset still carries template actions nothing listens
        // to, and offering those for rebinding would be offering nothing.
        private static readonly string[] RebindableActions = { "Move", "Sprint", "Jump", "Interact", "Drop", "Refuse" };

        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private InteractionHud _hud;

        private GameObject _uiHost;
        private VisualElement _pauseScreen;
        private VisualElement _settingsScreen;
        private VisualElement _helpScreen;
        private Label _worldStateLabel;
        private Label _fpsStatusLabel;
        private VisualElement _fpsRow;
        private ScrollView _rebindList;
        private VisualElement _pageAudio;
        private VisualElement _pageControls;
        private VisualElement _pageGraphics;
        private Button _tabAudio;
        private Button _tabControls;
        private Button _tabGraphics;

        private Screen _screen = Screen.Closed;
        private Tab _tab = Tab.Audio;
        private InputActionRebindingExtensions.RebindingOperation _rebind;
        private int _rebindClosedFrame = -1;

        public bool IsOpen => _screen != Screen.Closed;

        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _interactor = GetComponent<PlayerInteractor>();
            _hud = GetComponent<InteractionHud>();
        }

        private void Start()
        {
            BuildUi();
        }

        private void OnDisable()
        {
            CancelRebind();
            if (IsOpen)
            {
                Close();
            }

            // Unconditionally, because this component is what stopped the world and the session it would ask
            // may already be gone - quitting tears both down in an order nobody controls, and a time scale
            // left at zero survives into the next play session.
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        private void OnDestroy()
        {
            if (_uiHost != null)
            {
                Destroy(_uiHost);
            }
        }

        private void Update()
        {
            if (_uiHost == null || Keyboard.current == null)
            {
                return;
            }

            // Read straight off the device rather than through actions. Escape is what leaves a rebind, so
            // it must be the one key that can never itself be rebound - and a help sheet that stopped
            // opening because its key was rebound is a help sheet nobody can get back.
            if (Keyboard.current.f1Key.wasPressedThisFrame)
            {
                ToggleHelp();
                return;
            }

            if (!Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            // A rebind cancelled by its own Escape resolves during input processing, before this runs. The
            // frame guard stops that same press from also navigating a screen back.
            if (Time.frameCount == _rebindClosedFrame)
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
                    Open(Screen.Root, pauseWorld: true);
                    break;

                case Screen.Settings:
                    _screen = Screen.Root;
                    ApplyVisibility();
                    break;

                default:
                    Close();
                    break;
            }
        }

        /// <summary>
        /// The sheet does not stop the world - reading what the keys do is no reason for everyone else's
        /// depot to freeze - but it does take the controls away, so nobody walks into a rack mid-sentence.
        /// </summary>
        private void ToggleHelp()
        {
            if (_screen == Screen.Help)
            {
                Close();
                return;
            }

            if (_screen == Screen.Closed)
            {
                Open(Screen.Help, pauseWorld: false);
            }
        }

        private void Open(Screen screen, bool pauseWorld)
        {
            _screen = screen;

            // Disabling the controller is what frees the mouse - it locks the cursor when it wakes and lets
            // go when it sleeps, so the cursor has one owner rather than two disagreeing ones.
            SetPlayerEnabled(false);

            if (pauseWorld)
            {
                GameSession.Instance?.SetWorldPaused(true);
            }

            ApplyVisibility();
        }

        private void Close()
        {
            _screen = Screen.Closed;
            SetPlayerEnabled(true);
            GameSession.Instance?.SetWorldPaused(false);
            ApplyVisibility();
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

            // The IMGUI hud draws on its own schedule and would sit on top of the menu.
            if (_hud != null)
            {
                _hud.enabled = value;
            }
        }

        // -------------------------------------------------------------------------------------------------
        // Construction. Runs once; screens are toggled by display style afterwards.
        // -------------------------------------------------------------------------------------------------

        private void BuildUi()
        {
            UiCatalog catalog = UiCatalog.Load();
            if (catalog == null || !catalog.IsComplete)
            {
                Debug.LogError(
                    "[BOXCO] UI catalog is missing or incomplete, so there are no menus. "
                    + "In the editor: BOXCO > Rebuild UI Catalog.", this);
                enabled = false;
                return;
            }

            _uiHost = new GameObject("[Menus]");
            var document = _uiHost.AddComponent<UIDocument>();
            document.panelSettings = catalog.PanelSettings;

            VisualElement root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;

            _pauseScreen = Mount(root, catalog.PauseScreen);
            _settingsScreen = Mount(root, catalog.SettingsScreen);
            _helpScreen = Mount(root, catalog.HelpScreen);

            BindPause();
            BindSettings();
            ApplyVisibility();
        }

        /// <summary>
        /// A cloned template arrives wrapped in a container with no layout of its own. Stretch it over the
        /// whole screen, or every overlay collapses to its content in the top-left corner.
        /// </summary>
        private static VisualElement Mount(VisualElement root, VisualTreeAsset asset)
        {
            TemplateContainer clone = asset.Instantiate();
            clone.style.position = Position.Absolute;
            clone.style.top = 0;
            clone.style.left = 0;
            clone.style.right = 0;
            clone.style.bottom = 0;
            root.Add(clone);
            return clone;
        }

        private void BindPause()
        {
            _worldStateLabel = _pauseScreen.Q<Label>("world-state");
            _pauseScreen.Q<Button>("resume").clicked += Close;
            _pauseScreen.Q<Button>("quit").clicked += Quit;
            _pauseScreen.Q<Button>("settings").clicked += () =>
            {
                _screen = Screen.Settings;
                ApplyVisibility();
            };
        }

        private void BindSettings()
        {
            _pageAudio = _settingsScreen.Q<VisualElement>("page-audio");
            _pageControls = _settingsScreen.Q<VisualElement>("page-controls");
            _pageGraphics = _settingsScreen.Q<VisualElement>("page-graphics");
            _tabAudio = _settingsScreen.Q<Button>("tab-audio");
            _tabControls = _settingsScreen.Q<Button>("tab-controls");
            _tabGraphics = _settingsScreen.Q<Button>("tab-graphics");
            _rebindList = _settingsScreen.Q<ScrollView>("rebind-list");
            _fpsRow = _settingsScreen.Q<VisualElement>("fps-row");
            _fpsStatusLabel = _settingsScreen.Q<Label>("fps-status");

            _tabAudio.clicked += () => SelectTab(Tab.Audio);
            _tabControls.clicked += () => SelectTab(Tab.Controls);
            _tabGraphics.clicked += () => SelectTab(Tab.Graphics);
            _settingsScreen.Q<Button>("back").clicked += () =>
            {
                _screen = Screen.Root;
                ApplyVisibility();
            };

            BindVolume("volume-music", AudioBus.Music, "Музыка");
            BindVolume("volume-effects", AudioBus.Effects, "Звуки");
            BindVolume("volume-interface", AudioBus.Interface, "Интерфейс");

            var sensitivity = _settingsScreen.Q<Slider>("mouse-sensitivity");
            sensitivity.lowValue = 0.2f;
            sensitivity.highValue = 3f;
            sensitivity.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            sensitivity.label = SensitivityLabel(GameSettings.MouseSensitivity);
            sensitivity.RegisterValueChangedCallback(evt =>
            {
                GameSettings.MouseSensitivity = evt.newValue;
                sensitivity.label = SensitivityLabel(GameSettings.MouseSensitivity);
            });

            var sprint = _settingsScreen.Q<Toggle>("sprint-toggle");
            sprint.SetValueWithoutNotify(GameSettings.SprintIsToggle);
            sprint.RegisterValueChangedCallback(evt => GameSettings.SprintIsToggle = evt.newValue);

            _settingsScreen.Q<Button>("reset-bindings").clicked += () =>
            {
                GameSettings.ResetBindings(InputSystem.actions);
                RebuildRebindList();
            };

            BuildFpsRow();
            SelectTab(Tab.Audio);
        }

        private void BindVolume(string elementName, AudioBus bus, string title)
        {
            var slider = _settingsScreen.Q<Slider>(elementName);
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
        // Screens.
        // -------------------------------------------------------------------------------------------------

        private void ApplyVisibility()
        {
            SetVisible(_pauseScreen, _screen == Screen.Root);
            SetVisible(_settingsScreen, _screen == Screen.Settings);
            SetVisible(_helpScreen, _screen == Screen.Help);

            if (_screen == Screen.Root && _worldStateLabel != null)
            {
                GameSession session = GameSession.Instance;
                _worldStateLabel.text = session != null && session.WorldPaused
                    ? "Склад остановлен."
                    : "Склад работает дальше — в нём есть кто-то ещё.";
            }

            if (_screen == Screen.Settings)
            {
                SelectTab(_tab);
            }

            if (_screen == Screen.Help)
            {
                FillHelpKeys();
            }
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element != null)
            {
                element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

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

        // -------------------------------------------------------------------------------------------------
        // Graphics tab.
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

            if (_fpsStatusLabel != null)
            {
                _fpsStatusLabel.text =
                    $"Выбрано {GameSettings.FrameRateCap}, движок держит {Application.targetFrameRate}, "
                    + $"vsync {QualitySettings.vSyncCount}. В редакторе Game view ограничивает кадры по-своему — настоящее число видно в билде.";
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
                    if (binding.isComposite || !IsKeyboardOrMouse(binding))
                    {
                        continue;
                    }

                    _rebindList.Add(BuildRebindRow(action, i, RowTitle(actionName, binding)));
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

            var button = new Button { text = KeyLabel(action.bindings[bindingIndex]) };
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
            _rebindClosedFrame = Time.frameCount;
            action.Enable();
            RebuildRebindList();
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
            operation.Cancel();
            operation.Dispose();
        }

        // -------------------------------------------------------------------------------------------------
        // Help sheet. Key names are read off the bindings rather than written down: every one of them can
        // be rebound, and a sheet that still names the defaults is worse than none.
        // -------------------------------------------------------------------------------------------------

        private void FillHelpKeys()
        {
            VisualElement list = _helpScreen.Q<VisualElement>("key-list");
            if (list == null)
            {
                return;
            }

            list.Clear();
            AddKeyRow(list, "Движение", MoveKeys());
            AddKeyRow(list, "Бег", KeyFor("Sprint"));
            AddKeyRow(list, "Прыжок", KeyFor("Jump"));
            AddKeyRow(list, "Взять, положить, нажать", KeyFor("Interact"));
            AddKeyRow(list, "Положить под ноги", KeyFor("Drop"));
            AddKeyRow(list, "Бросить", KeyFor("Drop") + " (удержать)");
            AddKeyRow(list, "Отказать клиенту", KeyFor("Refuse"));
            AddKeyRow(list, "Эта справка", "F1");
            AddKeyRow(list, "Меню", "Esc");
        }

        private static void AddKeyRow(VisualElement list, string action, string key)
        {
            var row = new VisualElement();
            row.AddToClassList("key-row");

            var name = new Label(action);
            name.AddToClassList("key-name");
            row.Add(name);

            var cap = new Label(key);
            cap.AddToClassList("key-cap");
            row.Add(cap);

            list.Add(row);
        }

        private static string RowTitle(string actionName, InputBinding binding)
        {
            string title = actionName switch
            {
                "Move" => "Движение",
                "Sprint" => "Бег",
                "Jump" => "Прыжок",
                "Interact" => "Действие",
                "Drop" => "Положить / бросить",
                "Refuse" => "Отказать клиенту",
                _ => actionName
            };

            if (!binding.isPartOfComposite)
            {
                return title;
            }

            string part = binding.name switch
            {
                "up" => "вперёд",
                "down" => "назад",
                "left" => "влево",
                "right" => "вправо",
                _ => binding.name
            };

            return $"{title} — {part}";
        }

        private static string KeyLabel(InputBinding binding) =>
            InputControlPath.ToHumanReadableString(
                binding.effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice);

        private static string KeyFor(string actionName)
        {
            InputActionAsset actions = InputSystem.actions;
            InputAction action = actions != null ? actions.FindAction($"Player/{actionName}") : null;
            if (action == null)
            {
                return "?";
            }

            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding binding = action.bindings[i];
                if (!binding.isComposite && IsKeyboardOrMouse(binding))
                {
                    return KeyLabel(binding);
                }
            }

            return "?";
        }

        private static string MoveKeys()
        {
            InputActionAsset actions = InputSystem.actions;
            InputAction move = actions != null ? actions.FindAction("Player/Move") : null;
            if (move == null)
            {
                return "?";
            }

            var keys = new System.Text.StringBuilder();
            for (int i = 0; i < move.bindings.Count; i++)
            {
                InputBinding binding = move.bindings[i];
                if (binding.isComposite || !binding.isPartOfComposite || !IsKeyboardOrMouse(binding))
                {
                    continue;
                }

                keys.Append(KeyLabel(binding));
            }

            return keys.Length > 0 ? keys.ToString() : "?";
        }

        private static bool IsKeyboardOrMouse(InputBinding binding)
        {
            string path = binding.effectivePath;
            return !string.IsNullOrEmpty(path)
                   && (path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>"));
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
