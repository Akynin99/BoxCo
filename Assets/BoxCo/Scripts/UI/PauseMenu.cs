using BoxCo.Core;
using BoxCo.Gameplay;
using BoxCo.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// The pause menu, the settings behind it and the F1 help sheet.
    ///
    /// One component owns every full-screen menu in the depot, for the reason it always has: there can only
    /// be one owner of Escape, of the cursor and of whether the player can move. What is on each screen
    /// lives in UXML; this file only decides which screen is up.
    ///
    /// It stops the world only when one person is playing. With somebody else in the depot the menu is a
    /// window over a game that carries on, which is the honest behaviour and the only one that does not let
    /// one player freeze another.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PauseMenu : MonoBehaviour
    {
        private enum Screen
        {
            Closed,
            Root,
            Settings,
            Help,
            Invite
        }

        /// <summary>
        /// The menu belonging to the person at this machine, so a button on a wall can open a panel.
        ///
        /// A static because the alternative is threading a reference from the greybox builder through the
        /// interaction system to a component that is added at runtime, to reach the one instance that was
        /// ever going to be the answer.
        /// </summary>
        public static PauseMenu Local { get; private set; }

        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private InteractionHud _hud;

        private GameObject _uiHost;
        private VisualElement _pauseScreen;
        private VisualElement _settingsScreen;
        private VisualElement _helpScreen;
        private VisualElement _inviteScreen;
        private TextField _codeField;
        private Label _worldStateLabel;
        private SettingsPanel _settings;

        private Screen _screen = Screen.Closed;
        private bool _showInitialInvite;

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
            _showInitialInvite = SessionLauncher.Local != null
                && SessionLauncher.Local.IsRelay && SessionLauncher.Local.IsHost;
        }

        private void OnDisable()
        {
            _settings?.CancelRebind();
            if (IsOpen)
            {
                Close();
            }

            // Unconditionally, because this component is what stopped the world and the session it would ask
            // may already be gone - leaving tears both down in an order nobody controls, and a time scale
            // left at zero survives into the next play session.
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        private void OnDestroy()
        {
            if (Local == this)
            {
                Local = null;
            }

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

            if ((GameConsole.Local != null && GameConsole.Local.IsOpen)
                || Time.frameCount == GameConsole.ClosedFrame)
            {
                return;
            }

            if (_showInitialInvite)
            {
                _showInitialInvite = false;
                OpenInvite();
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
            if (_settings != null && Time.frameCount == _settings.RebindClosedFrame)
            {
                return;
            }

            if (_settings != null && _settings.IsRebinding)
            {
                _settings.CancelRebind();
                return;
            }

            switch (_screen)
            {
                case Screen.Closed:
                    Open(Screen.Root, pauseWorld: true);
                    break;

                case Screen.Settings:
                case Screen.Invite:
                    _screen = Screen.Root;
                    ApplyVisibility();
                    break;

                default:
                    Close();
                    break;
            }
        }

        /// <summary>
        /// Opens the invite panel, from the pause menu or from the button on the waiting room wall.
        ///
        /// Like the help sheet it does not stop the world: reading a room code out to somebody is no reason
        /// for a depot with other people in it to freeze.
        /// </summary>
        public void OpenInvite()
        {
            if (_uiHost == null)
            {
                return;
            }

            if (_screen == Screen.Closed)
            {
                Open(Screen.Invite, pauseWorld: false);
            }
            else
            {
                _screen = Screen.Invite;
                ApplyVisibility();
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

            // The jack's keys stop with the rest; the hands stay on the handle.
            var driver = GetComponent<JackDriver>();
            if (driver != null)
            {
                driver.enabled = value;
            }

            // The hud draws on its own schedule and would sit on top of the menu.
            if (_hud != null)
            {
                _hud.enabled = value;
            }
        }

        /// <summary>
        /// Back to the main menu, which ends the session for everybody if this player is the host. There is
        /// no host migration, by plan, so the honest thing is to let the teardown do it: leaving the depot
        /// destroys the session launcher, and its teardown closes the sockets.
        /// </summary>
        private void LeaveToMainMenu()
        {
            Close();
            SessionIntent.Clear();
            SceneManager.LoadScene(SceneNames.Boot, LoadSceneMode.Single);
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

            _pauseScreen = MenuScreens.Mount(root, catalog.PauseScreen);
            _settingsScreen = MenuScreens.Mount(root, catalog.SettingsScreen);
            _helpScreen = MenuScreens.Mount(root, catalog.HelpScreen);
            _inviteScreen = MenuScreens.Mount(root, catalog.InviteScreen);

            _worldStateLabel = _pauseScreen.Q<Label>("world-state");
            _pauseScreen.Q<Button>("resume").clicked += Close;
            _pauseScreen.Q<Button>("invite").clicked += OpenInvite;
            _pauseScreen.Q<Button>("main-menu").clicked += LeaveToMainMenu;
            _pauseScreen.Q<Button>("quit").clicked += MenuScreens.QuitGame;
            _pauseScreen.Q<Button>("settings").clicked += () =>
            {
                _screen = Screen.Settings;
                ApplyVisibility();
            };

            _settings = new SettingsPanel(_settingsScreen, () =>
            {
                _screen = Screen.Root;
                ApplyVisibility();
            });

            _codeField = _inviteScreen.Q<TextField>("room-code");
            _inviteScreen.Q<Button>("copy-code").clicked += () =>
                GUIUtility.systemCopyBuffer = SessionLauncher.RoomCode;
            _inviteScreen.Q<Button>("invite-close").clicked += Close;

            Local = this;
            ApplyVisibility();
        }

        private void ApplyVisibility()
        {
            MenuScreens.SetVisible(_pauseScreen, _screen == Screen.Root);
            MenuScreens.SetVisible(_settingsScreen, _screen == Screen.Settings);
            MenuScreens.SetVisible(_helpScreen, _screen == Screen.Help);
            MenuScreens.SetVisible(_inviteScreen, _screen == Screen.Invite);

            if (_screen == Screen.Invite && _codeField != null)
            {
                _codeField.SetValueWithoutNotify(SessionLauncher.RoomCode);
                bool hasCode = !string.IsNullOrEmpty(SessionLauncher.RoomCode);
                _inviteScreen.Q<Button>("copy-code").SetEnabled(hasCode);
                _inviteScreen.Q<Label>("invite-note").text = hasCode
                    ? "Для подключения нужен интернет. Код действует, пока хост остаётся в игре."
                    : "Это локальный запуск для разработки. Для игры через интернет создайте комнату из главного меню.";
            }

            if (_screen == Screen.Root && _worldStateLabel != null)
            {
                GameSession session = GameSession.Instance;
                _worldStateLabel.text = session != null && session.WorldPaused
                    ? "Склад остановлен."
                    : "Склад работает дальше — в нём есть кто-то ещё.";
            }

            if (_screen == Screen.Settings)
            {
                _settings.Refresh();
            }

            if (_screen == Screen.Help)
            {
                FillHelpKeys();
            }
        }

        // -------------------------------------------------------------------------------------------------
        // Help sheet.
        // -------------------------------------------------------------------------------------------------

        private void FillHelpKeys()
        {
            VisualElement list = _helpScreen.Q<VisualElement>("key-list");
            if (list == null)
            {
                return;
            }

            list.Clear();
            AddKeyRow(list, "Движение", InputNames.MoveKeys());
            AddKeyRow(list, "Бег", InputNames.KeyFor("Sprint"));
            AddKeyRow(list, "Присесть / встать", InputNames.KeyFor("Crouch"));
            AddKeyRow(list, "Прыжок", InputNames.KeyFor("Jump"));
            AddKeyRow(list, "Взять; положить на полку, стол, коробку", InputNames.KeyFor("Interact"));
            AddKeyRow(list, "Повертеть коробку в руках", InputNames.KeyFor("Inspect") + " (удержать)");
            AddKeyRow(list, "Взять инструмент, положить обратно", InputNames.KeyFor("Interact"));
            AddKeyRow(list, "Печать на коробке", InputNames.KeyFor("Interact") + " (со штампом)");
            AddKeyRow(list, "Выбрать печать на барабане", InputNames.KeyFor("Inspect") + " (удержать)");
            AddKeyRow(list, "Рохля: взяться за рукоять / отпустить", InputNames.KeyFor("Interact"));
            AddKeyRow(list, "Рохля: толкать / тянуть", "W / S");
            AddKeyRow(list, "Рохля: поворот (только в движении)", "W или S + A / D");
            AddKeyRow(list, "Рохля: качнуть вилы (три раза — паллет поднят)", "колесо вверх");
            AddKeyRow(list, "Рохля: опустить вилы", "колесо вниз");
            AddKeyRow(list, "Разрезать плёнку", InputNames.KeyFor("Interact") + " (с ножом)");
            AddKeyRow(list, "Поднять плёнку, выбросить в контейнер", InputNames.KeyFor("Interact"));
            AddKeyRow(list, "Бросить плёнку на пол", InputNames.KeyFor("Drop"));
            AddKeyRow(list, "Рисовать печати", "планшет на столе базы");
            AddKeyRow(list, "Закупки (только ночью)", "журнал на столе базы");
            AddKeyRow(list, "Передвинуть мебель (ночью)", InputNames.KeyFor("Interact") + " по стойке или стенке");
            AddKeyRow(list, "Мебель: поставить / повернуть / отмена",
                InputNames.KeyFor("Interact") + " / " + InputNames.KeyFor("Inspect") + " / " + InputNames.KeyFor("Drop"));
            AddKeyRow(list, "В редакторе: рисовать / стирать", "ЛКМ / ПКМ");
            AddKeyRow(list, "Убрать лужу шваброй", InputNames.KeyFor("Interact") + " (удержать)");
            AddKeyRow(list, "Отпустить: упадёт на пол", InputNames.KeyFor("Drop") + " (нажать)");
            AddKeyRow(list, "Бросить", InputNames.KeyFor("Drop") + " (удержать)");
            AddKeyRow(list, "Отказать клиенту", InputNames.KeyFor("Refuse"));
            AddKeyRow(list, "Эта справка", "F1");
            AddKeyRow(list, "Отладочная панель", "F2");
            AddKeyRow(list, "Консоль", "` / ~");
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
    }
}
