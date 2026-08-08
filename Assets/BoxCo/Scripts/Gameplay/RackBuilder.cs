using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds one storage rack: side panels, shelves and the slot anchors on top of them.
    ///
    /// Generated rather than authored for the same reason the depot shell is - the floor plan is still an
    /// open question, and a rack that is six numbers in a config is cheaper to re-argue than a prefab.
    ///
    /// The slot anchors are children of the rack root, never of a shelf. Shelf boxes are scaled primitives,
    /// and a parcel parented to a scaled transform would silently inherit that scale.
    /// </summary>
    public static class RackBuilder
    {
        public static SlotGroup Build(
            DepotGreyboxConfig config,
            DestinationDefinition destination,
            Vector3 position,
            Transform parent)
        {
            string label = destination != null ? destination.Letter : "?";
            var root = new GameObject($"Rack_{label}").transform;
            root.SetParent(parent, false);
            root.localPosition = position;

            int shelves = Mathf.Max(1, config.rackShelfCount);
            int perShelf = Mathf.Max(1, config.rackSlotsPerShelf);
            float width = perShelf * config.rackSlotSpacing;
            float topShelfY = config.rackFirstShelfHeight + (shelves - 1) * config.rackShelfSpacing;
            float panelHeight = topShelfY + config.rackShelfSpacing * 0.5f;

            Color color = destination != null ? destination.SignColor : config.rackColor;

            CreatePanel(root, "Panel_Left",
                new Vector3(-width * 0.5f, panelHeight * 0.5f, 0f),
                new Vector3(config.rackShelfThickness, panelHeight, config.rackDepth), config.rackColor);

            CreatePanel(root, "Panel_Right",
                new Vector3(width * 0.5f, panelHeight * 0.5f, 0f),
                new Vector3(config.rackShelfThickness, panelHeight, config.rackDepth), config.rackColor);

            // A coloured strip across the top is the sector sign until real signage exists.
            CreatePanel(root, "Sign",
                new Vector3(0f, panelHeight, 0f),
                new Vector3(width, 0.16f, config.rackDepth * 0.35f), color);

            for (int shelf = 0; shelf < shelves; shelf++)
            {
                float shelfY = config.rackFirstShelfHeight + shelf * config.rackShelfSpacing;

                CreatePanel(root, $"Shelf_{shelf}",
                    new Vector3(0f, shelfY, 0f),
                    new Vector3(width, config.rackShelfThickness, config.rackDepth), config.rackColor);

                float surfaceY = shelfY + config.rackShelfThickness * 0.5f;
                for (int i = 0; i < perShelf; i++)
                {
                    float x = -width * 0.5f + config.rackSlotSpacing * (i + 0.5f);
                    CreateSlot(root, $"Slot_{shelf}_{i}", new Vector3(x, surfaceY, 0f), config.rackMaxParcelSize);
                }
            }

            // Added last on purpose: AddComponent runs Awake immediately, and SlotGroup collects its slots
            // there. Attaching it before the slots exist leaves the rack permanently reporting no free slot.
            return root.gameObject.AddComponent<SlotGroup>();
        }

        private static void CreatePanel(Transform parent, string name, Vector3 center, Vector3 size, Color color)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = center;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(color);
        }

        private static void CreateSlot(Transform parent, string name, Vector3 position, ParcelSize maxSize)
        {
            var anchor = new GameObject(name).transform;
            anchor.SetParent(parent, false);
            anchor.localPosition = position;
            anchor.localRotation = Quaternion.identity;

            Slot slot = anchor.gameObject.AddComponent<Slot>();
            slot.ConfigureMaxSize(maxSize);
        }
    }
}
