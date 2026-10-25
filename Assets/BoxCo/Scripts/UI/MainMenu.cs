using BoxCo.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// The offline main menu, and the last screen before a session exists.
    ///
    /// It decides one thing and writes it down: host, or join this code. The depot scene reads that note
    /// when it loads (SessionIntent) - which is what keeps the launcher free of any knowledge about menus,
    /// and keeps pressing Play directly in the depot working exactly as it did.
    ///
    /// The cursor is free here and there is no player to disable, so unlike the pause menu this one owns
    /// nothing but its own screens.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenu : MonoBehaviour
    {
        private enum Screen
        {
            Root,
            Multiplayer,
            Settings
        }

        private VisualElement _rootScreen;
        private VisualElement _multiplayerScreen;
        private VisualElement _settingsScreen;
        private TextField _codeField;
        private Label _connectionStatus;
        private SettingsPanel _settings;

        private Screen _screen = Screen.Root;

        private void Start()
        {
            // Fully qualified: UI Toolkit has a Cursor type of its own, and `using UnityEngine.UIElements`
            // makes the bare name ambiguous.
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            BuildUi();
        }

        private void Update()
        {
            if ((GameConsole.Local != null && GameConsole.Local.IsOpen)
                || Time.frameCount == GameConsole.ClosedFrame)
            {
                return;
            }

            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            if (_settings != null && Time.frameCount == _settings.RebindClosedFrame)
            {
                return;
            }

            if (_settings != null && _settings.IsRebinding)
            {
                _settings.CancelRebind();
                return;
            }

            // Escape walks back one screen and stops at the root. There is nothing behind the main menu, and
            // quitting the game on a stray keypress is not a thing a menu should do.
            if (_screen != Screen.Root)
            {
                Show(Screen.Root);
            }
        }

        private void BuildUi()
        {
            UiCatalog catalog = UiCatalog.Load();
            if (catalog == null || !catalog.IsComplete)
            {
                Debug.LogError(
                    "[BOXCO] UI catalog is missing or incomplete, so there is no main menu. "
                    + "In the editor: BOXCO > Rebuild UI Catalog.", this);
                enabled = false;
                return;
            }

            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = catalog.PanelSettings;

            VisualElement root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;

            _rootScreen = MenuScreens.Mount(root, catalog.MainMenuScreen);
            _multiplayerScreen = MenuScreens.Mount(root, catalog.MultiplayerScreen);
            _settingsScreen = MenuScreens.Mount(root, catalog.SettingsScreen);

            _rootScreen.Q<Button>("multiplayer").clicked += () => Show(Screen.Multiplayer);
            _rootScreen.Q<Button>("settings").clicked += () => Show(Screen.Settings);
            _rootScreen.Q<Button>("quit").clicked += Quit;

            // Customisation is a button with nothing behind it yet, and it says so rather than pretending.
            Button customise = _rootScreen.Q<Button>("customise");
            customise.SetEnabled(false);

            _rootScreen.Q<Button>("showcase").clicked += () =>
                SceneManager.LoadScene(SceneNames.Showcase, LoadSceneMode.Single);

            _codeField = _multiplayerScreen.Q<TextField>("join-code");
            _codeField.SetValueWithoutNotify(SessionIntent.JoinCode);
            _connectionStatus = _multiplayerScreen.Q<Label>("connection-status");
            _connectionStatus.text = SessionIntent.Error;
            MenuScreens.SetVisible(_connectionStatus, !string.IsNullOrEmpty(SessionIntent.Error));
            MenuScreens.SetVisible(_multiplayerScreen.Q<Button>("connection-cancel"), false);
            _multiplayerScreen.Q<Button>("create").clicked += CreateRoom;
            _multiplayerScreen.Q<Button>("join").clicked += JoinRoom;
            _multiplayerScreen.Q<Button>("multiplayer-back").clicked += () => Show(Screen.Root);

            _settings = new SettingsPanel(_settingsScreen, () => Show(Screen.Root));

            Show(string.IsNullOrEmpty(SessionIntent.Error) ? Screen.Root : Screen.Multiplayer);
        }

        private void Show(Screen screen)
        {
            _screen = screen;
            MenuScreens.SetVisible(_rootScreen, screen == Screen.Root);
            MenuScreens.SetVisible(_multiplayerScreen, screen == Screen.Multiplayer);
            MenuScreens.SetVisible(_settingsScreen, screen == Screen.Settings);

            if (screen == Screen.Settings)
            {
                _settings.Refresh();
            }
        }

        private void CreateRoom()
        {
            SessionIntent.Host();
            SceneManager.LoadScene(SceneNames.Depot, LoadSceneMode.Single);
        }

        private void JoinRoom()
        {
            if (!SessionIntent.IsValidCode(_codeField.value))
            {
                _connectionStatus.text = "Введите код комнаты: от 6 до 12 латинских букв или цифр.";
                MenuScreens.SetVisible(_connectionStatus, true);
                _codeField.Focus();
                Debug.LogWarning("[BOXCO/NET] Join rejected in menu: invalid room code format.");
                return;
            }

            SessionIntent.Join(_codeField.value);
            SceneManager.LoadScene(SceneNames.Depot, LoadSceneMode.Single);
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
