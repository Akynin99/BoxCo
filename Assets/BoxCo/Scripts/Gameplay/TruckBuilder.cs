using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds the truck: a bed that is an ordinary storage surface, three walls, a roof and an open end on
    /// its +X side, with the cab on its -X side. The depot turns it to back its open end up to the gates.
    ///
    /// The truck is scenery with a cell grid on it, not a networked object. Its geometry is deterministic, so
    /// every machine builds the same one; what actually has to agree between machines is which parcel sits in
    /// which cell of the bed, and that already replicates through the placement a parcel carries.
    /// </summary>
    public static class TruckBuilder
    {
        /// <summary>Returns the truck root, whose bed is the storage surface the shift needs.</summary>
        public static Transform Build(
            DepotGreyboxConfig config, BalanceConfig balance, Vector3 centre, Transform parent)
        {
            if (config == null || balance == null)
            {
                Debug.LogError("[BOXCO] Cannot build the truck without a greybox config and a balance config.");
                return null;
            }

            float cell = balance.cellSize;
            int cellsWide = Mathf.Max(1, config.truckBedCells.x);
            int cellsDeep = Mathf.Max(1, config.truckBedCells.y);
            int headroom = Mathf.Max(1, config.truckBedHeadroomCells);

            float width = cellsWide * cell;
            float depth = cellsDeep * cell;
            float height = headroom * cell;
            float panel = config.truckPanelThickness;
            float bedY = config.truckBedHeight;

            var root = new GameObject("Truck").transform;
            root.SetParent(parent, false);
            root.localPosition = centre;

            // The anchor sits at the corner where cell (0,0) begins, and owns the bed board as a child so that
            // a ray hitting the floor of the truck resolves to the surface rather than to nothing.
            var anchor = new GameObject("Bed").transform;
            anchor.SetParent(root, false);
            anchor.localPosition = new Vector3(-width * 0.5f, bedY, -depth * 0.5f);
            anchor.localRotation = Quaternion.identity;

            CreateBox(anchor, "Board",
                new Vector3(width * 0.5f, -panel * 0.5f, depth * 0.5f),
                new Vector3(width, panel, depth), config.truckColor);

            // The open end faces east, towards the gate into the hall, so the walk from the rack room to the
            // cargo is a straight line.
            CreateBox(root, "Wall_West",
                new Vector3(-(width + panel) * 0.5f, bedY + height * 0.5f, 0f),
                new Vector3(panel, height, depth + panel * 2f), config.truckColor);

            CreateBox(root, "Wall_North",
                new Vector3(0f, bedY + height * 0.5f, (depth + panel) * 0.5f),
                new Vector3(width, height, panel), config.truckColor);

            CreateBox(root, "Wall_South",
                new Vector3(0f, bedY + height * 0.5f, -(depth + panel) * 0.5f),
                new Vector3(width, height, panel), config.truckColor);

            CreateBox(root, "Roof",
                new Vector3(0f, bedY + height + panel * 0.5f, 0f),
                new Vector3(width, panel, depth + panel * 2f), config.truckColor);

            // Added last: the surface reads what is under it when it wakes, and an empty bed would be cached
            // as the truth for the rest of the session.
            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cellsWide, cellsDeep), headroom, cell, "машина");
            surface.AssignShelfId(SurfaceIds.TruckBed);

            // The bed only takes cargo that is actually leaving. This one flag is the whole difference
            // between loading and losing: a parcel that is not flagged outbound still has a client coming.
            surface.OutboundOnly = true;

            // And only whole cargo: the aggregator will not take back what we broke. That is what leaves
            // a spoiled box our problem, and why there is a utiliser to put it down.
            surface.IntactOnly = true;

            // Everything below is dressing: the cab, the wheels, the lights. It rides the same root the
            // hull does, so the rig that drives the truck in and out moves all of it for free.
            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            if (theme != null)
            {
                Transform visual = PartKit.VisualRoot(root);
                VehicleKit.TruckCab(visual, theme, config.truckColor, width, depth, bedY);
                VehicleKit.TruckRunningGear(visual, theme, width, depth, bedY);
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
