using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds one storage rack: side panels, shelves carrying a cell grid each, and a sector sign.
    ///
    /// Every physical measurement is derived from the cell size and a count of cells, never authored
    /// separately. That is what stops the geometry and the placement rules from drifting apart: a shelf is
    /// exactly as deep as the cells it offers, and the gap above it is exactly the headroom it advertises.
    ///
    /// Generated rather than authored because the floor plan is still an open question (A12), and a rack
    /// that is six numbers in a config is cheaper to re-argue than a prefab. This file goes away in M3.
    /// </summary>
    public static class RackBuilder
    {
        /// <summary>
        /// Shelf ids are assigned from the rack index and the shelf index rather than a running counter, so
        /// they stay stable if racks are ever built in a different order or only some of them are rebuilt.
        /// </summary>
        private const int ShelvesPerRackIdSpace = 16;

        public static Transform Build(
            DepotGreyboxConfig config,
            BalanceConfig balance,
            DestinationDefinition destination,
            int rackIndex,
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

            Color signColor = destination != null ? destination.SignColor : config.rackColor;
            CreateBox(root, "Sign",
                new Vector3(0f, panelHeight + config.rackSignHeight * 0.5f, 0f),
                new Vector3(width, config.rackSignHeight, depth * 0.35f), signColor);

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

                // Rack ids grow with the number of racks, and everything that is not a rack starts above
                // the ceiling. Sixty-two racks would silently start putting cargo in the truck.
                int shelfId = rackIndex * ShelvesPerRackIdSpace + shelf;
                if (shelfId >= SurfaceIds.RackIdCeiling)
                {
                    Debug.LogError(
                        $"[BOXCO] Rack {rackIndex} would take shelf id {shelfId}, which belongs to "
                        + "something else. Raise SurfaceIds.RackIdCeiling.");
                }

                var surface = anchor.gameObject.AddComponent<StorageSurface>();
                surface.Configure(new Vector2Int(cellsWide, cellsDeep), headroom, cell, $"стеллаж {label}");
                surface.AssignShelfId(shelfId);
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
