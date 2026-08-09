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
    ///
    /// The F1 sheet lives here rather than in a component of its own, and for one reason: there can only be
    /// one owner of Escape, of the cursor and of whether the player can move. Two scripts each reading
    /// Escape and each switching the controller off is how a menu ends up half open.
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

        private const float PanelWidth = 520f;
        private const float RowHeight = 26f;

        private Screen _screen = Screen.Closed;
        private Tab _tab = Tab.Audio;

        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private GUIStyle _titleStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _helpStyle;
        private GUIStyle _helpHeadingStyle;
        private GUIStyle _keyStyle;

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
            // Read straight off the device rather than through actions. Escape is what leaves a rebind, so it
            // must be the one key that can never itself be rebound, and a help sheet that stops opening
            // because somebody rebound its key is a help sheet nobody can get back.
            if (Keyboard.current == null)
            {
                return;
            }

            if (Keyboard.current.f1Key.wasPressedThisFrame)
            {
                ToggleHelp();
                return;
            }

            if (!Keyboard.current.escapeKey.wasPressedThisFrame)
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
                    break;

                default:
                    Close();
                    break;
            }
        }

        /// <summary>
        /// The sheet does not stop the world - reading what the keys do is not a reason for everyone else's
        /// depot to freeze, and on a host playing alone it would pause a shift over a glance at the controls.
        /// It does take the controls away, so nobody walks into a rack while reading.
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
            // it go when it sleeps, so there is one owner of the cursor rather than two disagreeing ones.
            SetPlayerEnabled(false);

            if (pauseWorld)
            {
                GameSession.Instance?.SetWorldPaused(true);
            }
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

            GUI.color = new Color(0f, 0f, 0f, _screen == Screen.Help ? 0.72f : 0.75f);
            GUI.DrawTexture(new Rect(0f, 0f, UnityEngine.Screen.width, UnityEngine.Screen.height),
                Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (_screen == Screen.Help)
            {
                DrawHelp();
                return;
            }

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

        /// <summary>
        /// Two halves: what the keys do on the left, what the depot expects of you on the right.
        ///
        /// Russian, unlike every other string in the game. That is a deliberate exception for a sheet whose
        /// only readers right now are the two people making this - and it is also the first place the
        /// language question (A19) will have to be answered for real, because a Russian help sheet over
        /// English prompts is not a state anything ships in.
        /// </summary>
        private void DrawHelp()
        {
            _helpStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            _helpHeadingStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.62f, 0.78f, 0.95f) }
            };

            _keyStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Bold
            };

            float margin = 56f;
            float columnWidth = (UnityEngine.Screen.width - margin * 3f) * 0.5f;
            float top = 92f;
            float height = UnityEngine.Screen.height - top - 64f;

            GUI.Label(new Rect(margin, 32f, UnityEngine.Screen.width, 44f), "Как играть", _titleStyle);

            GUILayout.BeginArea(new Rect(margin, top, columnWidth, height));
            GUILayout.Label("УПРАВЛЕНИЕ", _helpHeadingStyle);
            GUILayout.Space(6f);
            KeyRow("Движение", MoveKeys());
            KeyRow("Бег", KeyFor("Sprint"));
            KeyRow("Прыжок", KeyFor("Jump"));
            KeyRow("Взять, положить, нажать", KeyFor("Interact"));
            KeyRow("Положить под ноги", KeyFor("Drop"));
            KeyRow("Бросить", KeyFor("Drop") + " (удержать)");
            KeyRow("Отказать клиенту", KeyFor("Refuse"));
            KeyRow("Эта справка", "F1");
            KeyRow("Меню", "Esc");

            GUILayout.Space(18f);
            GUILayout.Label("ГРУЗ", _helpHeadingStyle);
            GUILayout.Space(6f);
            Bullet("Коробка встаёт на другую, если она не шире.");
            Bullet("Стопка рассыпается от броска, от удара другой коробкой, если в неё врезаться "
                   + "или если поставить её криво.");
            Bullet("Всё, на что можно что-то положить, — это сетка клеток: полка, кузов, прилавок, "
                   + "поддон и крышка любой коробки.");
            GUILayout.EndArea();

            GUILayout.BeginArea(new Rect(margin * 2f + columnWidth, top, columnWidth, height));
            GUILayout.Label("СМЕНА", _helpHeadingStyle);
            GUILayout.Space(6f);
            Bullet("Грузовик в западном боксе привозит посылки для этого города. Разгрузи его на южный "
                   + "ряд стеллажей, по буквам секторов.");
            Bullet("Погрузка открывается сама, как только кузов пуст. На отправку идёт то, что лежит "
                   + "на северном ряду.");
            Bullet("Красная кнопка в боксе отправляет грузовик и завершает день. Она же начинает "
                   + "следующий — склад остаётся как был.");
            Bullet("Маршрут дня — один-два случайных города, написан в шапке. Отправишь не туда — штраф, "
                   + "но посылка вернётся следующим грузовиком.");

            GUILayout.Space(14f);
            GUILayout.Label("ОКНО", _helpHeadingStyle);
            GUILayout.Space(6f);
            Bullet("Песочный клиент называет код. Положи коробку с этим кодом на прилавок — заберёт сам. "
                   + "Чужую не возьмёт и скажет об этом.");
            Bullet("Синий клиент сам выкладывает одну-три посылки и уходит, когда прилавок разберут.");
            Bullet("У каждого девяносто секунд терпения. Ушёл сам — штраф.");

            GUILayout.Space(14f);
            GUILayout.Label("БРАК", _helpHeadingStyle);
            GUILayout.Space(6f);
            Bullet("Тикает — слышно. Воняет — зелёное облако. Шевелится — коробка дрожит. "
                   + "Течёт — синий фонтанчик из крышки.");
            Bullet("Отнеси на поддон в изоляторе с нужной табличкой, к югу от зала. На поддоне замолкает, "
                   + "снимешь — начинается снова.");
            Bullet("Ночь в правильном изоляторе делает посылку обычной.");
            Bullet("Осталась сломанной к отъезду грузовика — срабатывает, пропадает и дорого стоит.");

            GUILayout.Space(14f);
            GUILayout.Label("ОТЧЁТ", _helpHeadingStyle);
            GUILayout.Space(6f);
            Bullet("Заработок отдельно за выданное и за отправленное, каждый штраф своей строкой "
                   + "и кто что сделал поимённо.");
            GUILayout.EndArea();

            GUI.Label(new Rect(margin, UnityEngine.Screen.height - 48f, UnityEngine.Screen.width, 30f),
                "F1 или Esc — закрыть", _labelStyle);
        }

        private void KeyRow(string action, string key)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(action, _helpStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label(key, _keyStyle, GUILayout.Width(160f));
            GUILayout.EndHorizontal();
        }

        private void Bullet(string text)
        {
            GUILayout.Label("\u2022  " + text, _helpStyle);
            GUILayout.Space(4f);
        }

        /// <summary>
        /// Reads the keys off the bindings rather than writing them down. Every one of them can be rebound in
        /// the settings, and a help sheet that still names the defaults is worse than none.
        /// </summary>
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
                    return InputControlPath.ToHumanReadableString(
                        binding.effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice);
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

                keys.Append(InputControlPath.ToHumanReadableString(
                    binding.effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice));
            }

            return keys.Length > 0 ? keys.ToString() : "?";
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

            // What the engine says it is doing, next to what was asked for. Without this there is no way to
            // tell a setting that failed to save from one that saved and is being ignored, and the two have
            // nothing in common except how they look.
            GUILayout.Label(
                $"Chosen {GameSettings.FrameRateCap}, engine reports {Application.targetFrameRate}, "
                + $"vsync {QualitySettings.vSyncCount}.", _labelStyle);

            GUILayout.Label(
                "Vertical sync is switched off, or the monitor would overrule this. The Unity editor caps "
                + "the Game view on its own terms, so the number only really means anything in a build.",
                _labelStyle);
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
