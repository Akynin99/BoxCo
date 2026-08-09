using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// Dimensions of the placeholder depot shell. This exists so the temporary layout is a handful of
    /// numbers rather than authored geometry - the real floor plan lands once the designer sketches one
    /// (open question A12), and this asset is deleted with it.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Depot Greybox Config", fileName = "DepotGreyboxConfig")]
    public sealed class DepotGreyboxConfig : ScriptableObject
    {
        [Header("Shell")]
        [Tooltip("The central rack hall. Every other room hangs off one of its walls.")]
        public Vector2 hallSize = new Vector2(24f, 16f);

        public float wallHeight = 4f;
        public float wallThickness = 0.3f;
        public float doorWidth = 3f;

        [Header("Truck bay (west of the hall)")]
        public Vector2 truckBaySize = new Vector2(12f, 12f);
        public float dockGateWidth = 6f;

        [Header("Customer room (north of the hall)")]
        public Vector2 customerRoomSize = new Vector2(14f, 7f);
        public int serviceWindowCount = 1;
        public float serviceWindowWidth = 3f;
        public float windowSillHeight = 1.1f;
        public float windowOpeningHeight = 1.4f;

        [Header("Isolator rooms (south of the hall, one per defect type)")]
        public Vector2 isolatorRoomSize = new Vector2(5f, 5f);
        public float isolatorRoomGap = 1f;

        [Header("Sorting racks in the hall")]
        public float rackRowZ = 0f;
        public float rackSpacing = 5.4f;

        [Header("Sorting racks (measured in storage cells, not metres)")]
        public int rackShelfCount = 2;
        public int shelfCellsWide = 8;
        public int shelfCellsDeep = 3;

        [Tooltip("Cells of clear space above each shelf. This is what decides which parcels fit and how " +
                 "high they can be stacked; the physical shelf spacing is derived from it.")]
        public int shelfHeadroomCells = 3;

        public float rackFirstShelfHeight = 0.55f;
        public float rackShelfThickness = 0.08f;
        public float rackSignHeight = 0.16f;
        public Color rackColor = new Color(0.44f, 0.43f, 0.4f);

        [Header("Colours")]
        public Color floorColor = new Color(0.32f, 0.32f, 0.34f);
        public Color wallColor = new Color(0.55f, 0.53f, 0.48f);
        public Color dockFloorColor = new Color(0.42f, 0.36f, 0.24f);
        public Color isolatorFloorColor = new Color(0.4f, 0.24f, 0.22f);
        public Color customerFloorColor = new Color(0.26f, 0.33f, 0.4f);
    }
}
