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
        [Tooltip("The garage doorway has no width of its own - it is cut to the truck that seals it, which " +
                 "is what makes walking out to the street impossible rather than merely discouraged.")]
        public Vector2 truckBaySize = new Vector2(12f, 12f);

        [Header("The truck (parked in the bay, open end facing the hall)")]
        [Tooltip("The cargo bed, in storage cells. This is the whole capacity of a day in both directions: " +
                 "what arrives has to come out of it, and what ships has to fit back in.")]
        public Vector2Int truckBedCells = new Vector2Int(12, 8);

        [Tooltip("Cells of clear space above the bed. It decides how high cargo can be stacked, and it is " +
                 "also the ceiling players walk under, so it has to stay well clear of their 1.8 m.")]
        public int truckBedHeadroomCells = 8;

        [Tooltip("Lip at the open end. Players walk in rather than climb in, so this must stay under the " +
                 "character controller's 0.3 m step.")]
        public float truckBedHeight = 0.25f;
        public float truckPanelThickness = 0.12f;
        public Color truckColor = new Color(0.3f, 0.36f, 0.44f);

        [Tooltip("How far west of its docked position the truck waits between shifts, out on the street.")]
        public float truckStreetDistance = 14f;

        [Tooltip("Window beside the garage door. High enough that nobody can step through it, which is the " +
                 "only reason the crew is allowed to see the street at all.")]
        public float dockWindowWidth = 2.4f;

        public float dockWindowSillHeight = 1.2f;
        public float dockWindowHeight = 1.3f;
        public float dockWindowOffset = 3.2f;

        [Header("Dispatch button (on the bay wall)")]
        public float dispatchButtonHeight = 1.3f;
        public Vector3 dispatchButtonSize = new Vector3(0.5f, 0.5f, 0.12f);
        public Color dispatchButtonColor = new Color(0.72f, 0.24f, 0.2f);

        [Header("Customer room (north of the hall)")]
        public Vector2 customerRoomSize = new Vector2(14f, 7f);
        public int serviceWindowCount = 1;
        public float serviceWindowWidth = 3f;
        public float windowSillHeight = 1.1f;
        public float windowOpeningHeight = 1.4f;

        [Tooltip("The counter inside each window, in storage cells deep. This is where a parcel physically " +
                 "changes hands in either direction, so it is a storage surface like any shelf.")]
        public int serviceCounterDepthCells = 3;

        public int serviceCounterHeadroomCells = 4;

        [Tooltip("How far outside the wall the first customer stands, and the gap between those behind them.")]
        public float customerStandOffset = 1.1f;

        public float customerQueueSpacing = 1.3f;

        [Tooltip("How far beyond the back of the queue a customer appears and starts walking in from.")]
        public float customerApproachDistance = 6f;

        [Header("The mail car (docked against the hall's east wall)")]
        [Tooltip("The crew's lobby is a train car sitting flush against the depot, windows facing away. " +
                 "The doorway in the hall's east wall is sealed by the car itself, truck-and-garage style.")]
        public float trainCarLength = 12f;

        public float trainCarWidth = 3f;
        public float trainInteriorHeight = 2.5f;
        public float trainPanelThickness = 0.12f;

        [Tooltip("Floor lip above the depot floor. Must stay under the character controller's 0.3 m step.")]
        public float trainFloorHeight = 0.15f;

        public float trainDoorWidth = 2f;
        public float trainDoorHeight = 2.1f;
        public int trainWindowCount = 3;
        public float trainWindowWidth = 1.6f;
        public float trainWindowSillHeight = 1.05f;
        public float trainWindowHeight = 1f;
        public Color trainColor = new Color(0.24f, 0.34f, 0.31f);

        [Tooltip("The fake world outside the windows: how far away it stands, how long the loop is, and " +
                 "how densely the posts and buildings come.")]
        public float sceneryDistance = 5f;

        public float sceneryLength = 90f;
        public float sceneryPostSpacing = 7.5f;

        public float waitingButtonHeight = 1.3f;
        public Vector3 waitingButtonSize = new Vector3(0.6f, 0.6f, 0.14f);
        public Color inviteButtonColor = new Color(0.36f, 0.52f, 0.72f);
        public Color startButtonColor = new Color(0.35f, 0.6f, 0.38f);

        [Tooltip("Sideways gap between players standing in a row, used in the waiting room and on arrival.")]
        public float crewSpacing = 1.6f;

        [Header("Isolator rooms (south of the hall, one per defect type)")]
        public Vector2 isolatorRoomSize = new Vector2(5f, 5f);
        public float isolatorRoomGap = 1f;

        [Tooltip("The pen inside each isolator, in storage cells. A defect only counts as contained while " +
                 "the parcel is standing on it, so this is how much bad cargo one room can hold.")]
        public Vector2Int isolatorPenCells = new Vector2Int(8, 8);

        public int isolatorPenHeadroomCells = 6;
        public float isolatorPenHeight = 0.2f;
        public Color isolatorPenColor = new Color(0.55f, 0.5f, 0.2f);

        [Header("Sorting racks in the hall")]
        [Tooltip("Cargo waiting for a customer sorts into one row, cargo waiting for a truck into the other. " +
                 "Same racks, opposite directions of travel.")]
        public float inboundRackRowZ = -3.4f;

        public float outboundRackRowZ = 3.4f;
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
