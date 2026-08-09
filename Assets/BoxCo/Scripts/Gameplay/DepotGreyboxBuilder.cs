using System.Collections.Generic;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Assembles the placeholder depot shell out of boxes: floor, four walls, a dock gate in the west
    /// wall, a pickup window in the north wall, and floor pads marking where the stations will go.
    ///
    /// Generated at runtime rather than authored, because the real floor plan is still an open question
    /// (A12) and a temporary layout that is a handful of numbers is cheaper to argue about than geometry.
    /// This whole file disappears when the authored layout lands in milestone M3.
    /// </summary>
    public static class DepotGreyboxBuilder
    {
        private const float PadThickness = 0.02f;

        public static Transform Build(
            DepotGreyboxConfig config,
            BalanceConfig balance,
            IReadOnlyList<DestinationDefinition> destinations,
            Transform parent)
        {
            if (config == null)
            {
                Debug.LogError("[BOXCO] No greybox config assigned in the definition registry.");
                return null;
            }

            // Ids from a previous session must not resolve to shelves that no longer exist.
            SurfaceRegistry.Clear();

            var root = new GameObject("Greybox").transform;
            root.SetParent(parent, false);

            float width = config.interiorSize.x;
            float depth = config.interiorSize.y;
            float thickness = config.wallThickness;
            float height = config.wallHeight;

            BuildFloor(root, config, width, depth, thickness);
            BuildSolidWalls(root, config, width, depth, thickness, height);
            BuildWestWallWithDockGate(root, config, width, depth, thickness, height);
            BuildNorthWallWithWindow(root, config, width, depth, thickness, height);
            BuildStationPads(root, config, balance, width, depth, destinations);

            return root;
        }

        private static void BuildFloor(Transform root, DepotGreyboxConfig config, float width, float depth, float thickness)
        {
            CreateBox(
                root,
                "Floor",
                new Vector3(0f, -thickness * 0.5f, 0f),
                new Vector3(width + thickness * 2f, thickness, depth + thickness * 2f),
                config.floorColor);
        }

        private static void BuildSolidWalls(
            Transform root, DepotGreyboxConfig config, float width, float depth, float thickness, float height)
        {
            // South (-Z) and east (+X) have no openings in the placeholder layout.
            CreateBox(
                root,
                "Wall_South",
                new Vector3(0f, height * 0.5f, -(depth * 0.5f + thickness * 0.5f)),
                new Vector3(width + thickness * 2f, height, thickness),
                config.wallColor);

            CreateBox(
                root,
                "Wall_East",
                new Vector3(width * 0.5f + thickness * 0.5f, height * 0.5f, 0f),
                new Vector3(thickness, height, depth),
                config.wallColor);
        }

        private static void BuildWestWallWithDockGate(
            Transform root, DepotGreyboxConfig config, float width, float depth, float thickness, float height)
        {
            // Full height gate centred on Z = 0: trucks back straight into it.
            float x = -(width * 0.5f + thickness * 0.5f);
            float halfGate = Mathf.Clamp(config.dockOpeningWidth, 0f, depth) * 0.5f;
            float segmentLength = depth * 0.5f - halfGate;

            if (segmentLength <= 0f)
            {
                Debug.LogWarning("[BOXCO] Dock opening is as wide as the west wall; no wall segments left.");
                return;
            }

            float segmentCenter = halfGate + segmentLength * 0.5f;

            CreateBox(
                root,
                "Wall_West_South",
                new Vector3(x, height * 0.5f, -segmentCenter),
                new Vector3(thickness, height, segmentLength),
                config.wallColor);

            CreateBox(
                root,
                "Wall_West_North",
                new Vector3(x, height * 0.5f, segmentCenter),
                new Vector3(thickness, height, segmentLength),
                config.wallColor);
        }

        private static void BuildNorthWallWithWindow(
            Transform root, DepotGreyboxConfig config, float width, float depth, float thickness, float height)
        {
            float z = depth * 0.5f + thickness * 0.5f;
            float halfWindow = config.windowOpeningWidth * 0.5f;
            float limit = width * 0.5f - halfWindow;
            float windowX = Mathf.Clamp(config.windowOffsetX, -limit, limit);

            float sill = Mathf.Max(0f, config.windowSillHeight);
            float openingTop = Mathf.Min(height, sill + Mathf.Max(0f, config.windowOpeningHeight));

            float westSegment = windowX - halfWindow - (-width * 0.5f);
            float eastSegment = width * 0.5f - (windowX + halfWindow);

            if (westSegment > 0f)
            {
                CreateBox(
                    root,
                    "Wall_North_West",
                    new Vector3(-width * 0.5f + westSegment * 0.5f, height * 0.5f, z),
                    new Vector3(westSegment, height, thickness),
                    config.wallColor);
            }

            if (eastSegment > 0f)
            {
                CreateBox(
                    root,
                    "Wall_North_East",
                    new Vector3(width * 0.5f - eastSegment * 0.5f, height * 0.5f, z),
                    new Vector3(eastSegment, height, thickness),
                    config.wallColor);
            }

            if (sill > 0f)
            {
                CreateBox(
                    root,
                    "Window_Counter",
                    new Vector3(windowX, sill * 0.5f, z),
                    new Vector3(config.windowOpeningWidth, sill, thickness),
                    config.wallColor);
            }

            if (openingTop < height)
            {
                CreateBox(
                    root,
                    "Window_Lintel",
                    new Vector3(windowX, (openingTop + height) * 0.5f, z),
                    new Vector3(config.windowOpeningWidth, height - openingTop, thickness),
                    config.wallColor);
            }
        }

        private static void BuildStationPads(
            Transform root,
            DepotGreyboxConfig config,
            BalanceConfig balance,
            float width,
            float depth,
            IReadOnlyList<DestinationDefinition> destinations)
        {
            CreatePad(
                root,
                "Pad_Dock",
                new Vector3(-width * 0.5f + config.dockPadSize.x * 0.5f, 0f, 0f),
                config.dockPadSize,
                config.dockPadColor);

            CreatePad(
                root,
                "Pad_PickupWindow",
                new Vector3(config.windowOffsetX, 0f, depth * 0.5f - 1.5f),
                new Vector2(config.windowOpeningWidth + 1f, 2.5f),
                config.windowPadColor);

            CreatePad(
                root,
                "Pad_Isolator",
                config.isolatorPadCenter,
                config.isolatorPadSize,
                config.isolatorPadColor);

            if (destinations == null)
            {
                return;
            }

            // One pad per sorting destination, in registry order, coloured by its sign colour. These are
            // markers only: real racks with real slots arrive in M1 and M3.
            for (int i = 0; i < destinations.Count; i++)
            {
                DestinationDefinition destination = destinations[i];
                if (destination == null)
                {
                    continue;
                }

                var center = new Vector3(config.zonePadFirstX + i * config.zonePadSpacing, 0f, config.zonePadZ);

                CreatePad(
                    root,
                    $"Pad_Sector_{destination.Letter}",
                    center,
                    config.zonePadSize,
                    destination.SignColor);

                RackBuilder.Build(config, balance, destination, i, center, root);
            }
        }

        private static void CreateBox(Transform parent, string name, Vector3 center, Vector3 size, Color color)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = center;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(color);
        }

        private static void CreatePad(Transform parent, string name, Vector3 center, Vector2 size, Color color)
        {
            // Pads are walk-over markers, so they get no collider of their own.
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = name;
            pad.transform.SetParent(parent, false);
            pad.transform.localPosition = new Vector3(center.x, PadThickness * 0.5f, center.z);
            pad.transform.localScale = new Vector3(size.x, PadThickness, size.y);
            pad.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(color);
            Object.Destroy(pad.GetComponent<Collider>());
        }
    }
}
