using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds the mail car the crew waits in: floor, walls, ceiling, a row of windows down the outward
    /// side, benches, and the invite and start buttons on the end wall.
    ///
    /// The doorway side is the depot's own east wall - the car sits flush against it, its opening cut to the
    /// same doorway, sealed by the depot's sliding door. That is the truck-and-garage arrangement again: the
    /// vehicle is what plugs the hole, so an open door never leads anywhere but inside.
    ///
    /// Everything is primitives on purpose. This whole file is one replacement seam: when the authored car
    /// model arrives, this Build swaps to instantiating it, and nothing that calls it changes.
    /// </summary>
    public static class TrainBuilder
    {
        public static Transform Build(DepotGreyboxConfig config, Vector3 centre, Transform parent)
        {
            float length = config.trainCarLength;
            float width = config.trainCarWidth;
            float height = config.trainInteriorHeight;
            float panel = config.trainPanelThickness;
            float floor = config.trainFloorHeight;

            var root = new GameObject("Train").transform;
            root.SetParent(parent, false);
            root.localPosition = centre;

            CreateBox(root, "Floor",
                new Vector3(0f, floor - panel * 0.5f, 0f),
                new Vector3(width, panel, length), config.trainColor);

            CreateBox(root, "Ceiling",
                new Vector3(0f, floor + height + panel * 0.5f, 0f),
                new Vector3(width + panel * 2f, panel, length + panel * 2f), config.trainColor);

            // End caps, full height from the ground so nothing shows under the raised floor.
            CreateBox(root, "Wall_North",
                new Vector3(0f, (floor + height) * 0.5f, (length + panel) * 0.5f),
                new Vector3(width + panel * 2f, floor + height, panel), config.trainColor);

            CreateBox(root, "Wall_South",
                new Vector3(0f, (floor + height) * 0.5f, -(length + panel) * 0.5f),
                new Vector3(width + panel * 2f, floor + height, panel), config.trainColor);

            BuildWindowWall(root, config);
            BuildDoorWall(root, config);

            // Benches under the windows, because a waiting room with nowhere to sit reads as a corridor.
            float benchX = width * 0.5f - 0.42f;
            CreateBox(root, "Bench_North",
                new Vector3(benchX, floor + 0.22f, length * 0.22f),
                new Vector3(0.55f, 0.44f, length * 0.3f), config.rackColor);

            CreateBox(root, "Bench_South",
                new Vector3(benchX, floor + 0.22f, -length * 0.22f),
                new Vector3(0.55f, 0.44f, length * 0.3f), config.rackColor);

            // Both buttons on the north end wall, a stride apart, facing down the car.
            BuildButton<InviteButton>(root, config, "InviteButton", -0.7f, config.inviteButtonColor);
            BuildButton<StartShiftButton>(root, config, "StartShiftButton", 0.7f, config.startButtonColor);

            // The outside dressing - underframe, bogies, roof, frames - under its own VisualRoot on the
            // same transform, so the departure carries the whole car and not just its walls.
            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            if (theme != null)
            {
                VehicleKit.TrainDressing(PartKit.VisualRoot(root), theme, config);
            }

            return root;
        }

        /// <summary>The outward wall: solid bands above and below the windows, mullions between them.</summary>
        private static void BuildWindowWall(Transform root, DepotGreyboxConfig config)
        {
            float length = config.trainCarLength;
            float height = config.trainInteriorHeight;
            float floor = config.trainFloorHeight;
            float x = (config.trainCarWidth + config.trainPanelThickness) * 0.5f;
            float sill = config.trainWindowSillHeight;
            float windowTop = sill + config.trainWindowHeight;
            float panel = config.trainPanelThickness;

            CreateBox(root, "Wall_Window_Bottom",
                new Vector3(x, (floor + sill) * 0.5f, 0f),
                new Vector3(panel, floor + sill, length), config.trainColor);

            CreateBox(root, "Wall_Window_Top",
                new Vector3(x, floor + (windowTop + height) * 0.5f, 0f),
                new Vector3(panel, height - windowTop, length), config.trainColor);

            // Solid stretches between evenly spread windows, walked out with a cursor.
            int count = Mathf.Max(1, config.trainWindowCount);
            float step = length / (count + 1);
            float half = config.trainWindowWidth * 0.5f;
            float bandY = floor + sill + config.trainWindowHeight * 0.5f;
            float cursor = -length * 0.5f;

            for (int i = 0; i <= count; i++)
            {
                float gapStart = i < count ? -length * 0.5f + step * (i + 1) - half : length * 0.5f;
                if (gapStart > cursor)
                {
                    float centre = (cursor + gapStart) * 0.5f;
                    CreateBox(root, $"Wall_Window_Mullion_{i}",
                        new Vector3(x, bandY, centre),
                        new Vector3(panel, config.trainWindowHeight, gapStart - cursor), config.trainColor);
                }

                cursor = gapStart + config.trainWindowWidth;
            }
        }

        /// <summary>The depot side: two full-height stretches beside the doorway, and a lintel above it.</summary>
        private static void BuildDoorWall(Transform root, DepotGreyboxConfig config)
        {
            float length = config.trainCarLength;
            float height = config.trainInteriorHeight;
            float floor = config.trainFloorHeight;
            float x = -(config.trainCarWidth + config.trainPanelThickness) * 0.5f;
            float half = config.trainDoorWidth * 0.5f;
            float panel = config.trainPanelThickness;
            float side = (length * 0.5f - half) * 0.5f + half;

            CreateBox(root, "Wall_Door_North",
                new Vector3(x, (floor + height) * 0.5f, side),
                new Vector3(panel, floor + height, length * 0.5f - half), config.trainColor);

            CreateBox(root, "Wall_Door_South",
                new Vector3(x, (floor + height) * 0.5f, -side),
                new Vector3(panel, floor + height, length * 0.5f - half), config.trainColor);

            CreateBox(root, "Wall_Door_Lintel",
                new Vector3(x, (config.trainDoorHeight + floor + height) * 0.5f, 0f),
                new Vector3(panel, floor + height - config.trainDoorHeight, config.trainDoorWidth),
                config.trainColor);
        }

        private static void BuildButton<T>(
            Transform root, DepotGreyboxConfig config, string name, float offsetX, Color color)
            where T : Component
        {
            Vector3 size = config.waitingButtonSize;
            float z = config.trainCarLength * 0.5f - size.z * 0.5f - 0.05f;

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(root, false);
            box.transform.localPosition =
                new Vector3(offsetX, config.trainFloorHeight + config.waitingButtonHeight, z);
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(color);
            box.AddComponent<T>();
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
    }
}
