using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Core
{
    /// <summary>
    /// Process wide service holder. Created automatically before the first scene loads, so entering play
    /// mode from any scene - not only Boot - gives the same initialised content registry. That matters
    /// daily: iterating on the depot means pressing Play in Depot, not walking through the boot flow.
    ///
    /// This is where the network manager and the host side services will hang off from milestone M2.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameContext : MonoBehaviour
    {
        private const string RegistryResourcePath = "DefinitionRegistry";

        public static GameContext Instance { get; private set; }

        /// <summary>All authored content. Null only if the registry asset is missing or broken.</summary>
        public DefinitionRegistry Registry { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void CreateOnLaunch()
        {
            if (Instance != null)
            {
                return;
            }

            var host = new GameObject("[GameContext]");
            DontDestroyOnLoad(host);
            Instance = host.AddComponent<GameContext>();
            Instance.Initialize();
        }

        private void Initialize()
        {
            // Before the registry, because a volume or a frame cap applies to whatever loads next, and the
            // player set these long before this session started.
            GameSettings.Load();
            GameSettings.LoadBindings(UnityEngine.InputSystem.InputSystem.actions);

            Registry = Resources.Load<DefinitionRegistry>(RegistryResourcePath);
            if (Registry == null)
            {
                Debug.LogError(
                    $"[BOXCO] No definition registry found at Resources/{RegistryResourcePath}. No content will load.");
                return;
            }

            Registry.Build();
            Debug.Log(
                $"[BOXCO] Content loaded: {Registry.Parcels.Count} parcel types, " +
                $"{Registry.Destinations.Count} destinations, {Registry.Defects.Count} defects. " +
                $"Catalog {Registry.CatalogHash}.");
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
