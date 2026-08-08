using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds one storage rack: side panels, shelves, a sector sign and the slot anchors on the shelves.
    ///
    /// Generated rather than authored for the same reason the depot shell is - the floor plan is still an
    /// open question, and a rack that is six numbers in a config is cheaper to re-argue than a prefab.
    ///
    /// What a slot accepts is derived from the space actually above it rather than declared, so the rule and
    /// the picture cannot drift apart. Changing shelf spacing changes what fits, with no second number to
    /// remember to update.
    ///
    /// The slot anchors are children of the rack root, never of a shelf. Shelf boxes are scaled primitives,
    /// and a parcel parented to a scaled transform would silently inherit that scale.
    /// </summary>
    public static class RackBuilder
    {
        public static SlotGroup Build(
            DepotGreyboxConfig config,
            BalanceConfig balance,
            DestinationDefinition destination,
            Vector3 position,
            Transform parent)
        {
            if (config == null || balance == null)
            {
                Debug.LogError("[BOXCO] Cannot build a rack without a greybox config and a balance config.");
                return null;
            }

            string label = destination != null ? destination.Letter : "?";
            var root = new GameObject($"Rack_{label}").transform;
            root.SetParent(parent, false);
            root.localPosition = position;

            int shelves = Mathf.Max(1, config.rackShelfCount);
            int perShelf = Mathf.Max(1, config.rackSlotsPerShelf);
            float width = perShelf * config.rackSlotSpacing;
            float topShelfY = config.rackFirstShelfHeight + (shelves - 1) * config.rackShelfSpacing;

            // The uprights carry a full shelf gap above the top shelf. Sizing them to half a gap left the
            // sign bar hanging inside the space parcels occupy, and anything above a small box grew through it.
            float panelHeight = topShelfY + config.rackShelfSpacing;
            float signBottom = panelHeight - config.rackSignHeight;

            Color signColor = destination != null ? destination.SignColor : config.rackColor;
            var panelSize = new Vector3(config.rackShelfThickness, panelHeight, config.rackDepth);

            CreatePanel(root, "Panel_Left",
                new Vector3(-width * 0.5f, panelHeight * 0.5f, 0f), panelSize, config.rackColor);

            CreatePanel(root, "Panel_Right",
                new Vector3(width * 0.5f, panelHeight * 0.5f, 0f), panelSize, config.rackColor);

            // A coloured strip across the top is the sector sign until real signage exists.
            CreatePanel(root, "Sign",
                new Vector3(0f, panelHeight - config.rackSignHeight * 0.5f, 0f),
                new Vector3(width, config.rackSignHeight, config.rackDepth * 0.35f), signColor);

            for (int shelf = 0; shelf < shelves; shelf++)
            {
                float shelfY = config.rackFirstShelfHeight + shelf * config.rackShelfSpacing;

                CreatePanel(root, $"Shelf_{shelf}",
                    new Vector3(0f, shelfY, 0f),
                    new Vector3(width, config.rackShelfThickness, config.rackDepth), config.rackColor);

                float surfaceY = shelfY + config.rackShelfThickness * 0.5f;
                float ceilingY = shelf + 1 < shelves
                    ? config.rackFirstShelfHeight + (shelf + 1) * config.rackShelfSpacing
                      - config.rackShelfThickness * 0.5f
                    : signBottom;

                float headroom = ceilingY - surfaceY;
                if (!TryGetLargestFit(balance, headroom, config.rackSlotSpacing, config.rackDepth,
                        config.rackMaxParcelSize, out ParcelSize accepted))
                {
                    Debug.LogWarning(
                        $"[BOXCO] Shelf {shelf} of '{root.name}' has only {headroom:0.00} m of headroom, " +
                        "too little for the smallest parcel. It gets no slots.");
                    continue;
                }

                for (int i = 0; i < perShelf; i++)
                {
                    float x = -width * 0.5f + config.rackSlotSpacing * (i + 0.5f);
                    CreateSlot(root, $"Slot_{shelf}_{i}", new Vector3(x, surfaceY, 0f), accepted);
                }
            }

            // Added last on purpose: AddComponent runs Awake immediately, and SlotGroup collects its slots
            // there. Attaching it before the slots exist leaves the rack permanently reporting no free slot.
            return root.gameObject.AddComponent<SlotGroup>();
        }

        /// <summary>
        /// Largest size that physically fits the space over a shelf, never exceeding the configured cap.
        /// False when even the smallest parcel would not fit, in which case the shelf is not usable at all.
        /// </summary>
        private static bool TryGetLargestFit(
            BalanceConfig balance,
            float headroom,
            float slotWidth,
            float shelfDepth,
            ParcelSize cap,
            out ParcelSize fit)
        {
            fit = ParcelSize.Small;
            bool any = false;

            for (int i = 0; i <= (int)cap; i++)
            {
                var size = (ParcelSize)i;
                Vector3 box = balance.GetParcelDimensions(size);
                if (box.y > headroom || box.x > slotWidth || box.z > shelfDepth)
                {
                    // Size classes are declared smallest first, so the first miss ends the search.
                    break;
                }

                fit = size;
                any = true;
            }

            return any;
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
