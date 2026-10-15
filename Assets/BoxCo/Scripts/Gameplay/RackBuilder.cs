using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds one storage rack: side panels, shelves carrying a cell grid each, and a zone sign.
    ///
    /// Every physical measurement is derived from the cell size and a count of cells, never authored
    /// separately. That is what stops the geometry and the placement rules from drifting apart: a shelf is
    /// exactly as deep as the cells it offers, and the gap above it is exactly the headroom it advertises.
    ///
    /// Generated rather than authored because the floor plan is still an open question (B7), and a rack
    /// that is six numbers in a config is cheaper to re-argue than a prefab.
    /// </summary>
    public static class RackBuilder
    {
        /// <summary>
        /// Shelf ids are assigned from the zone index and the shelf index rather than a running counter,
        /// so they stay stable if racks are ever built in a different order or only some are rebuilt.
        /// </summary>
        private const int ShelvesPerRackIdSpace = 16;

        public static Transform Build(
            DepotGreyboxConfig config,
            BalanceConfig balance,
            int zone,
            Vector3 position,
            Transform parent)
        {
            if (config == null || balance == null)
            {
                Debug.LogError("[BOXCO] Cannot build a rack without a greybox config and a balance config.");
                return null;
            }

            string label = config.ZoneLabel(zone);
            var root = new GameObject($"Rack_{label}").transform;
            root.SetParent(parent, false);
            root.localPosition = position;

            float cell = balance.cellSize;
            int shelves = Mathf.Max(1, config.rackShelfCount);
            int cellsWide = Mathf.Max(1, config.shelfCellsWide);
            int cellsDeep = Mathf.Max(1, config.shelfCellsDeep);
            int headroom = Mathf.Max(1, config.shelfHeadroomCells);

            float width = cellsWide * cell;
            float depth = cellsDeep * cell;
            float shelfSpacing = headroom * cell + config.rackShelfThickness;
            float topShelfY = config.rackFirstShelfHeight + (shelves - 1) * shelfSpacing;

            // Uprights run a full shelf gap past the top shelf, so the top shelf offers the same headroom as
            // every other one, and the sign sits above them rather than inside the space parcels occupy.
            float panelHeight = topShelfY + shelfSpacing;
            var panelSize = new Vector3(config.rackShelfThickness, panelHeight, depth);

            CreateBox(root, "Panel_Left",
                new Vector3(-width * 0.5f, panelHeight * 0.5f, 0f), panelSize, config.rackColor);

            CreateBox(root, "Panel_Right",
                new Vector3(width * 0.5f, panelHeight * 0.5f, 0f), panelSize, config.rackColor);

            // The sign is the zone colour - the same colour as the tab on every box addressed here, so
            // matching box to rack is one colour comparison from across the hall.
            CreateBox(root, "Sign",
                new Vector3(0f, panelHeight + config.rackSignHeight * 0.5f, 0f),
                new Vector3(width, config.rackSignHeight * 3f, depth * 0.35f), config.ZoneColor(zone));

            for (int shelf = 0; shelf < shelves; shelf++)
            {
                float shelfY = config.rackFirstShelfHeight + shelf * shelfSpacing;
                float surfaceY = shelfY + config.rackShelfThickness * 0.5f;

                // The surface anchor sits at the corner where cell (0,0) begins, and owns the shelf board as
                // a child so that a ray hitting the board resolves to this surface.
                var anchor = new GameObject($"Shelf_{shelf}").transform;
                anchor.SetParent(root, false);
                anchor.localPosition = new Vector3(-width * 0.5f, surfaceY, -depth * 0.5f);
                anchor.localRotation = Quaternion.identity;

                CreateBox(anchor, "Board",
                    new Vector3(width * 0.5f, -config.rackShelfThickness * 0.5f, depth * 0.5f),
                    new Vector3(width, config.rackShelfThickness, depth), config.rackColor);

                // Rack ids grow with the number of zones, and everything that is not a rack starts above
                // the ceiling. Sixty-two zones would silently start putting cargo in the truck.
                int shelfId = zone * ShelvesPerRackIdSpace + shelf;
                if (shelfId >= SurfaceIds.RackIdCeiling)
                {
                    Debug.LogError(
                        $"[BOXCO] Zone {zone} would take shelf id {shelfId}, which belongs to "
                        + "something else. Raise SurfaceIds.RackIdCeiling.");
                }

                // The top shelf takes less: it is over the player's head, so a box goes up there alone
                // rather than as a tower. Expressed as headroom rather than as geometry, so the shelf
                // says why - and as cells, never as a size class, so every shape still fits.
                int shelfHeadroom = shelf == shelves - 1
                    ? Mathf.Clamp(config.topShelfHeadroomCells, 1, headroom)
                    : headroom;

                var surface = anchor.gameObject.AddComponent<StorageSurface>();
                surface.Configure(new Vector2Int(cellsWide, cellsDeep), shelfHeadroom, cell, $"стеллаж {label}");
                surface.AssignShelfId(shelfId);

                // A shelf takes anything, whole or not (GDD v2.2 §04): a spoiled box is a full box that
                // can be shelved, stacked and stacked on. What it is not is cargo the vehicle will
                // accept - that rule lives on the bed, the one surface that still refuses it.
            }

            return root;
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
