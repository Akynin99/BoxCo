using UnityEngine;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// Every UI Toolkit asset the game needs at runtime, in one place.
    ///
    /// Menus are created from code on objects that only exist at runtime - the pause menu attaches to
    /// whoever the local player turns out to be - so there is no scene object to serialize references onto.
    /// The assets are found through this one catalog in Resources instead. That makes it the third thing
    /// loaded by name at startup, after the definition registry and the greybox material, and the list
    /// should stay that short.
    ///
    /// The asset itself is created and wired by UiAssetBootstrap in the editor, never by hand: PanelSettings
    /// is a Unity-authored type whose serialized layout is not worth guessing in YAML.
    /// </summary>
    public sealed class UiCatalog : ScriptableObject
    {
        [SerializeField] private PanelSettings panelSettings;
        [SerializeField] private VisualTreeAsset mainMenuScreen;
        [SerializeField] private VisualTreeAsset multiplayerScreen;
        [SerializeField] private VisualTreeAsset pauseScreen;
        [SerializeField] private VisualTreeAsset settingsScreen;
        [SerializeField] private VisualTreeAsset helpScreen;
        [SerializeField] private VisualTreeAsset inviteScreen;
        [SerializeField] private VisualTreeAsset hudScreen;
        [SerializeField] private VisualTreeAsset showcaseScreen;
        [SerializeField] private VisualTreeAsset shopScreen;
        [SerializeField] private VisualTreeAsset consoleScreen;

        public PanelSettings PanelSettings => panelSettings;
        public VisualTreeAsset MainMenuScreen => mainMenuScreen;
        public VisualTreeAsset MultiplayerScreen => multiplayerScreen;
        public VisualTreeAsset PauseScreen => pauseScreen;
        public VisualTreeAsset SettingsScreen => settingsScreen;
        public VisualTreeAsset HelpScreen => helpScreen;
        public VisualTreeAsset InviteScreen => inviteScreen;
        public VisualTreeAsset HudScreen => hudScreen;
        public VisualTreeAsset ShowcaseScreen => showcaseScreen;
        public VisualTreeAsset ShopScreen => shopScreen;
        public VisualTreeAsset ConsoleScreen => consoleScreen;

        public bool IsComplete =>
            panelSettings != null && mainMenuScreen != null && multiplayerScreen != null
            && pauseScreen != null && settingsScreen != null && helpScreen != null
            && inviteScreen != null && hudScreen != null && showcaseScreen != null && shopScreen != null
            && consoleScreen != null;

        public static UiCatalog Load() => Resources.Load<UiCatalog>("UiCatalog");

#if UNITY_EDITOR
        /// <summary>Editor-only wiring, so the fields can stay private without a custom inspector.</summary>
        public void EditorWire(
            PanelSettings panel, VisualTreeAsset mainMenu, VisualTreeAsset multiplayer,
            VisualTreeAsset pause, VisualTreeAsset settings, VisualTreeAsset help,
            VisualTreeAsset invite, VisualTreeAsset hud, VisualTreeAsset showcase, VisualTreeAsset shop,
            VisualTreeAsset console)
        {
            consoleScreen = console;
            shopScreen = shop;
            showcaseScreen = showcase;
            panelSettings = panel;
            mainMenuScreen = mainMenu;
            multiplayerScreen = multiplayer;
            pauseScreen = pause;
            settingsScreen = settings;
            helpScreen = help;
            inviteScreen = invite;
            hudScreen = hud;
        }
#endif
    }
}
