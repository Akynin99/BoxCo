#if UNITY_EDITOR
using BoxCo.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BoxCo.EditorTools
{
    /// <summary>
    /// Creates and wires the UI Toolkit assets that cannot reasonably be written by hand.
    ///
    /// The UXML, USS and theme files are text and live in version control like code. PanelSettings and the
    /// catalog are Unity-serialized objects, so they are generated here instead: guessing their YAML layout
    /// is exactly the kind of thing that breaks silently on an editor upgrade. Runs after every domain
    /// reload and repairs whatever is missing, so a fresh checkout builds its own UI wiring.
    /// </summary>
    [InitializeOnLoad]
    internal static class UiAssetBootstrap
    {
        private const string ThemePath = "Assets/BoxCo/UI/BoxCoTheme.tss";
        private const string PanelSettingsPath = "Assets/BoxCo/UI/BoxCoPanelSettings.asset";
        private const string CatalogPath = "Assets/BoxCo/Resources/UiCatalog.asset";
        private const string MainMenuScreenPath = "Assets/BoxCo/UI/MainMenuScreen.uxml";
        private const string MultiplayerScreenPath = "Assets/BoxCo/UI/MultiplayerScreen.uxml";
        private const string PauseScreenPath = "Assets/BoxCo/UI/PauseScreen.uxml";
        private const string SettingsScreenPath = "Assets/BoxCo/UI/SettingsScreen.uxml";
        private const string HelpScreenPath = "Assets/BoxCo/UI/HelpScreen.uxml";
        private const string InviteScreenPath = "Assets/BoxCo/UI/InviteScreen.uxml";
        private const string HudScreenPath = "Assets/BoxCo/UI/HudScreen.uxml";
        private const string ShowcaseScreenPath = "Assets/BoxCo/UI/ShowcaseScreen.uxml";
        private const string ShopScreenPath = "Assets/BoxCo/UI/ShopScreen.uxml";
        private const string ConsoleScreenPath = "Assets/BoxCo/UI/ConsoleScreen.uxml";

        static UiAssetBootstrap()
        {
            // Delayed rather than immediate: during a reload the imports this depends on may not have
            // finished, and AssetDatabase writes from a static constructor are asking for trouble.
            EditorApplication.delayCall += EnsureBuilt;
        }

        [MenuItem("BOXCO/Rebuild UI Catalog")]
        private static void RebuildMenuItem() => Build(log: true);

        private static void EnsureBuilt()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UiCatalog>(CatalogPath);
            if (catalog == null || !catalog.IsComplete)
            {
                Build(log: false);
            }
        }

        private static void Build(bool log)
        {
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            var mainMenu = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MainMenuScreenPath);
            var multiplayer = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MultiplayerScreenPath);
            var pause = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PauseScreenPath);
            var settings = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SettingsScreenPath);
            var help = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HelpScreenPath);
            var invite = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(InviteScreenPath);
            var hud = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudScreenPath);
            var showcase = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ShowcaseScreenPath);
            var shop = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ShopScreenPath);
            var console = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ConsoleScreenPath);

            if (theme == null || mainMenu == null || multiplayer == null
                || pause == null || settings == null || help == null || invite == null || hud == null
                || showcase == null || shop == null || console == null)
            {
                Debug.LogError(
                    "[BOXCO] UI sources are missing or not imported yet, so the UI catalog was not built. "
                    + "Run BOXCO > Rebuild UI Catalog once the import finishes.");
                return;
            }

            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, PanelSettingsPath);
            }

            panel.themeStyleSheet = theme;

            // Scaled with the screen, which is one of the two reasons IMGUI had to go: a menu authored in
            // pixels was tiny on a 4K display. 1080p is the reference because the styles are authored in it.
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            EditorUtility.SetDirty(panel);

            var catalog = AssetDatabase.LoadAssetAtPath<UiCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<UiCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            catalog.EditorWire(panel, mainMenu, multiplayer, pause, settings, help, invite, hud, showcase, shop,
                console);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();

            if (log)
            {
                Debug.Log("[BOXCO] UI catalog rebuilt.");
            }
        }
    }
}
#endif
