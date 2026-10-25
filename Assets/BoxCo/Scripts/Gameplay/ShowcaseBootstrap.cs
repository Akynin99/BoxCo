using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.UI;
using BoxCo.Visual;
using UnityEngine;
using UnityEngine.UIElements;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The model gallery: every procedurally generated thing in the game, laid out on one green field
    /// with a fly camera and the day on four keys.
    ///
    /// This is a workbench, not a level. It exists so the whole visual kit can be judged side by side
    /// under every light of the day without playing a shift to reach each piece - and because a style is
    /// only a style when everything is seen together.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShowcaseBootstrap : MonoBehaviour
    {
        private void Start()
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (registry == null || registry.Theme == null || registry.Greybox == null || registry.Balance == null)
            {
                Debug.LogError("[BOXCO] Showcase cannot start: configs are not loaded.", this);
                return;
            }

            // Ids from a previous scene must not resolve into this one. The builders reused here register
            // surfaces exactly as they do in the depot; nothing in the gallery ever reads them.
            SurfaceRegistry.Clear();

            VisualTheme theme = registry.Theme;
            DepotGreyboxConfig greybox = registry.Greybox;
            BalanceConfig balance = registry.Balance;

            BuildGround(theme);
            BuildExhibits(theme, greybox, balance);

            var daylight = gameObject.AddComponent<DaylightRig>();
            daylight.Configure(greybox, new List<Light>(), new List<Renderer>());
            daylight.OverridePosition = 0.35f;

            BuildVisitor(daylight);
            BuildKeyList();
        }

        private void BuildGround(VisualTheme theme)
        {
            // One big soft-green slab. No collider: the visitor's height is held by the controller, and
            // an exhibition where you can stand inside the truck is a feature.
            PartKit.Box(transform, "Ground", new Vector3(0f, -0.11f, 0f),
                new Vector3(160f, 0.2f, 160f), MaterialKit.Matte(theme.grass));
        }

        /// <summary>
        /// The collection, in loose rows: vehicles at the back, depot furniture in the middle, parcels
        /// and people up front, landscape scattered around the edge.
        /// </summary>
        private void BuildExhibits(VisualTheme theme, DepotGreyboxConfig greybox, BalanceConfig balance)
        {
            // Vehicles.
            Transform truck = TruckBuilder.Build(greybox, balance, new Vector3(8f, 0f, 14f), transform);
            truck.localRotation = Quaternion.Euler(0f, 25f, 0f);

            // Depot furniture.
            RackBuilder.Build(greybox, balance, 0, new Vector3(-10f, 0f, 2f), transform);
            RackBuilder.Build(greybox, balance, 1, new Vector3(-6f, 0f, 2f), transform);

            var palletRecord = new PalletRecord { Number = 1, Cut = 0 };
            Pallet pallet = PalletBuilder.Build(greybox, balance, palletRecord, transform);
            pallet.transform.localPosition = new Vector3(-1.5f, 0f, 2f);

            // People: one of each jacket that exists in the game.
            CharacterKit.Build(Pedestal("Collector", new Vector3(2.5f, 0f, 2f)), theme, 1.7f,
                new Color(0.78f, 0.68f, 0.44f), seed: 11, cap: false);
            CharacterKit.Build(Pedestal("Bringer", new Vector3(3.7f, 0f, 2f)), theme, 1.7f,
                new Color(0.40f, 0.56f, 0.72f), seed: 23, cap: true);
            CharacterKit.Build(Pedestal("Player", new Vector3(4.9f, 0f, 2f)), theme, 1.8f,
                new Color(0.85f, 0.62f, 0.25f), seed: 3, cap: true);

            // Parcels: every shape in the table whole, then the spoiled faces on standard boxes.
            int shapeCount = balance.parcelShapes != null ? balance.parcelShapes.Length : 0;
            for (int i = 0; i < shapeCount; i++)
            {
                BuildParcelExhibit(theme, greybox, balance, balance.parcelShapes[i].shape,
                    new Vector3(7f + i * 1.2f, 0f, 2f), ParcelFlags.None);
            }

            float spoiledX = 7f + shapeCount * 1.2f;
            BuildParcelExhibit(theme, greybox, balance, ParcelShape.Standard,
                new Vector3(spoiledX, 0f, 2f), ParcelFlags.Wet);
            BuildParcelExhibit(theme, greybox, balance, ParcelShape.Standard,
                new Vector3(spoiledX + 1.2f, 0f, 2f), ParcelFlags.Crushed);
            BuildParcelExhibit(theme, greybox, balance, ParcelShape.Standard,
                new Vector3(spoiledX + 2.4f, 0f, 2f), ParcelFlags.Wet | ParcelFlags.Crushed);

            // Decor, twice: the procedural piece in front, the same piece as the model library dresses it
            // behind - the quickest way to judge a newly generated model against what it replaces.
            BuildDecorRow(theme, greybox, 7f, false);
            BuildDecorRow(theme, greybox, 10f, true);

            // Landscape, in a loose arc so the fog and the parallax pieces can be judged at depth.
            for (int i = 0; i < 6; i++)
            {
                float x = -14f + i * 5.5f;
                if (i % 2 == 0)
                {
                    EnvironmentKit.Fir(transform, theme, new Vector3(x, 0f, -8f), i * 7 + 1);
                }
                else
                {
                    EnvironmentKit.Tree(transform, theme, new Vector3(x, 0f, -8f), i * 7 + 2);
                }

                EnvironmentKit.Bush(transform, theme, new Vector3(x + 1.4f, 0f, -6.5f), i * 7 + 3);
            }

            EnvironmentKit.Boulder(transform, theme, new Vector3(-16f, 0f, -6f), 41);
            EnvironmentKit.Pole(transform, theme, new Vector3(16f, 0f, -7f), 5);
            EnvironmentKit.Lamp(transform, theme, new Vector3(14f, 0f, -6f));
            EnvironmentKit.Fence(transform, theme, new Vector3(18f, 0f, -2f), 6f, 9);
            EnvironmentKit.Hill(transform, theme, new Vector3(0f, -0.6f, -26f), 61);
            EnvironmentKit.Mountain(transform, theme, new Vector3(-20f, 0f, -46f), 71);
            EnvironmentKit.Mountain(transform, theme, new Vector3(14f, 0f, -52f), 72);
        }

        private void BuildDecorRow(VisualTheme theme, DepotGreyboxConfig greybox, float z, bool dressed)
        {
            bool was = ModelSwap.Enabled;
            ModelSwap.Enabled = dressed;
            try
            {
                float x = -14f;
                DecorKit.CornerSofa(transform, theme, new Vector3(x, 0f, z), 180f);
                x += 3.5f;
                DecorKit.CoffeeTable(transform, theme, new Vector3(x, 0f, z), 0f);
                x += 1.6f;
                DecorKit.OfficeChair(transform, theme, new Vector3(x, 0f, z), 0f);
                x += 1.2f;
                DecorKit.Plant(transform, theme, new Vector3(x, 0f, z));
                x += 1.6f;
                DecorKit.CoffeeCorner(transform, theme, new Vector3(x, 0f, z), 0f);
                x += 2f;
                DecorKit.WaterCooler(transform, theme, new Vector3(x, 0f, z), 0f);
                x += 1f;
                DecorKit.WaitingChair(transform, theme, new Vector3(x, 0f, z), 0f, out Transform _);
                x += 1f;
                DecorKit.CashRegister(transform, theme, new Vector3(x, 0f, z), 0f);
                x += 0.8f;
                DecorKit.SmallBin(transform, theme, new Vector3(x, 0f, z));
                x += 0.8f;
                DecorKit.Laptop(transform, theme, new Vector3(x, 0f, z), 0f);
                x += 1.2f;
                DecorKit.Pegboard(transform, theme, new Vector3(x, 1.2f, z), 0f, 1.4f);
                x += 1.6f;
                DecorKit.MopBucket(transform, theme, new Vector3(x, 0f, z));
                x += 2f;
                DecorKit.Skip(transform, theme, new Vector3(x, 0f, z), 0f, greybox.skipSize);
            }
            finally
            {
                ModelSwap.Enabled = was;
            }
        }

        private Transform Pedestal(string name, Vector3 at)
        {
            var stand = new GameObject(name).transform;
            stand.SetParent(transform, false);
            stand.localPosition = at;
            return stand;
        }

        /// <summary>A parcel's look without a parcel: no network, no collider, just the kit's output.</summary>
        private void BuildParcelExhibit(
            VisualTheme theme, DepotGreyboxConfig greybox, BalanceConfig balance,
            ParcelShape shape, Vector3 at, ParcelFlags flags)
        {
            Vector3 dims = balance.GetParcelDimensions(shape);
            Transform stand = Pedestal($"Parcel_{shape}_{flags}", at + Vector3.up * (dims.y * 0.5f));

            MeshRenderer body = ParcelVisualKit.Build(
                stand, theme, dims, out Transform visualRoot);

            // The same face the game pulls, applied by hand because there is no Parcel here to pull it.
            Color[] tints = greybox.conditionColors;
            bool wet = (flags & ParcelFlags.Wet) != 0;
            bool crushed = (flags & ParcelFlags.Crushed) != 0;
            int index = wet ? 1 : crushed ? 2 : 0;
            if (tints != null && index < tints.Length && flags != ParcelFlags.None)
            {
                var block = new MaterialPropertyBlock();
                body.GetPropertyBlock(block);
                block.SetColor(Shader.PropertyToID("_BaseColor"), tints[index]);
                body.SetPropertyBlock(block);
            }

            if (wet || crushed)
            {
                visualRoot.localScale = crushed
                    ? new Vector3(0.94f, 0.88f, 1.03f)
                    : new Vector3(1.02f, 0.9f, 1.02f);
            }
        }

        private void BuildVisitor(DaylightRig daylight)
        {
            var visitor = new GameObject("Visitor");
            visitor.transform.position = new Vector3(0f, 1.6f, -14f);

            var camera = visitor.AddComponent<Camera>();
            camera.fieldOfView = 65f;
            visitor.AddComponent<AudioListener>();
            visitor.AddComponent<ShowcaseController>().Configure(daylight);
        }

        /// <summary>The key list, pinned to the left edge, built from the same catalog every menu uses.</summary>
        private void BuildKeyList()
        {
            UiCatalog catalog = UiCatalog.Load();
            if (catalog == null || catalog.PanelSettings == null || catalog.ShowcaseScreen == null)
            {
                return;
            }

            var host = new GameObject("[ShowcaseUi]");
            host.transform.SetParent(transform, false);
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = catalog.PanelSettings;

            VisualElement root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            VisualElement screen = MenuScreens.Mount(root, catalog.ShowcaseScreen);
            screen.pickingMode = PickingMode.Ignore;

            VisualElement list = screen.Q<VisualElement>("showcase-keys");
            if (list == null)
            {
                return;
            }

            AddKeyRow(list, "Ходить", "WASD");
            AddKeyRow(list, "Бег", "Shift");
            AddKeyRow(list, "Полёт вкл/выкл", "F");
            AddKeyRow(list, "Вверх / вниз в полёте", "E / Q");
            AddKeyRow(list, "Утро · день · вечер · ночь", "1 · 2 · 3 · 4");
            AddKeyRow(list, "В главное меню", "Esc");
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
