using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// How the sky looks during one part of the day. Four of these are the whole lighting model: the day
    /// eases from one to the next, and nothing else in the game decides what time it looks like.
    /// </summary>
    [System.Serializable]
    public struct SkyState
    {
        [Tooltip("Colour and strength of the sun. Night is a dim blue standing in for a moon.")]
        public Color sunColor;

        public float sunIntensity;

        [Tooltip("Sun direction as euler angles. X is height above the horizon; Y swings it from the " +
                 "train side of the depot in the morning to the truck bay side in the evening.")]
        public Vector3 sunAngles;

        [Tooltip("Flat ambient light - what fills the shadows. This is most of what sells the hour.")]
        public Color ambient;

        [Tooltip("How brightly the depot's own lamps burn, 0 to 1. Daylight needs none.")]
        [Range(0f, 1f)]
        public float lamps;

        [Tooltip("Overhead sky colour, seen through the windows and above the roofless hall.")]
        public Color skyZenith;

        [Tooltip("Sky colour down at the horizon. The gap between this and the zenith is the whole mood.")]
        public Color skyHorizon;

        [Tooltip("How bright the stars are. Zero in daylight; they only belong to the small hours.")]
        public float stars;
    }

    /// <summary>
    /// Dimensions of the placeholder depot shell. This exists so the temporary layout is a handful of
    /// numbers rather than authored geometry - the real floor plan is an open GDD question (B7), and
    /// this asset is deleted once the designer sketches one.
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

        [Header("Roof (the hall is indoors now; one skylight is where the sky comes in)")]
        public Color ceilingColor = new Color(0.42f, 0.44f, 0.48f);

        [Tooltip("The glass opening over the central aisle, in metres. The one patch of real sun the " +
                 "hall gets, which also makes the time of day readable without stepping outside.")]
        public Vector2 skylightSize = new Vector2(7f, 4.5f);

        [Tooltip("Where the skylight sits on the hall's roof.")]
        public Vector2 skylightOffset = Vector2.zero;

        [Header("Truck bay (west of the hall; pallets stand here)")]
        [Tooltip("The garage doorway has no width of its own - it is cut to the vehicle that seals it, " +
                 "which is what makes walking out to the street impossible rather than merely discouraged.")]
        public Vector2 truckBaySize = new Vector2(12f, 12f);

        [Tooltip("Gap between pallet spots along the bay, and how far into the bay they stand.")]

        public float palletBaseHeight = 0.12f;
        public Color palletBaseColor = new Color(0.5f, 0.4f, 0.24f);

        [Tooltip("The shrink film over the unopened layers. Translucent, no collider - it is a picture " +
                 "of how much work is left, not a wall.")]
        public Color palletFilmColor = new Color(0.75f, 0.8f, 0.85f, 0.35f);

        [Header("Moving furniture (night; the ghost that shows where a piece would go)")]
        public Color furnitureGhostFree = new Color(0.45f, 0.85f, 0.5f, 0.35f);
        public Color furnitureGhostBlocked = new Color(0.9f, 0.35f, 0.3f, 0.35f);

        [Header("The vehicle (parked in the bay, open end facing the hall)")]
        [Tooltip("The cargo bed, in storage cells. It only accepts outbound-flagged cargo, and its area " +
                 "is the evening's shipping capacity (placeholder B8: what does not fit ships tomorrow).")]
        public Vector2Int truckBedCells = new Vector2Int(30, 25);

        [Tooltip("Cells of clear space above the bed. It decides how high cargo can be stacked, and it " +
                 "is also the ceiling players walk under, so it has to stay well clear of their 1.8 m.")]
        public int truckBedHeadroomCells = 25;

        [Tooltip("Lip at the open end. Players walk in rather than climb in, so this must stay under " +
                 "the character controller's 0.3 m step.")]
        public float truckBedHeight = 0.25f;
        public float truckPanelThickness = 0.12f;
        public Color truckColor = new Color(0.3f, 0.36f, 0.44f);

        [Tooltip("How far west of its docked position the vehicle waits between evenings, out on the street.")]
        public float truckStreetDistance = 14f;

        [Tooltip("Window beside the garage door. High enough that nobody can step through it, which is " +
                 "the only reason the crew is allowed to see the street at all.")]
        public float dockWindowWidth = 2.4f;

        public float dockWindowSillHeight = 1.2f;
        public float dockWindowHeight = 1.3f;
        public float dockWindowOffset = 3.2f;

        [Header("Dispatch button (red, on the bay wall)")]
        public float dispatchButtonHeight = 1.3f;
        public Vector3 dispatchButtonSize = new Vector3(0.5f, 0.5f, 0.12f);
        public Color dispatchButtonColor = new Color(0.72f, 0.24f, 0.2f);

        [Header("Customer room (north of the hall)")]
        public Vector2 customerRoomSize = new Vector2(14f, 7f);
        public int serviceWindowCount = 1;
        public float serviceWindowWidth = 3f;
        public float windowSillHeight = 1.1f;
        public float windowOpeningHeight = 1.4f;

        [Tooltip("The counter inside each window, in storage cells deep. This is where a parcel " +
                 "physically changes hands in either direction, so it is a storage surface like any shelf.")]
        public int serviceCounterDepthCells = 10;

        public int serviceCounterHeadroomCells = 13;

        [Tooltip("How far outside the wall the first client stands, and the gap between those behind them.")]
        public float customerStandOffset = 1.1f;

        public float customerQueueSpacing = 1.3f;

        [Tooltip("How far beyond the back of the queue a client appears and starts walking in from.")]
        public float customerApproachDistance = 6f;

        [Tooltip("Where over a client's feet their speech bubble hangs, in metres.")]
        public float customerSpeechHeight = 2.05f;

        [Tooltip("How far from the camera a client can still be heard - past this the bubble is not drawn, " +
                 "so a street full of people does not become a wall of codes.")]
        public float customerSpeechDistance = 9f;

        [Header("Open button (green, beside the service window, inside)")]
        public float openButtonHeight = 1.3f;
        public Vector3 openButtonSize = new Vector3(0.5f, 0.5f, 0.12f);
        public Color openButtonColor = new Color(0.35f, 0.6f, 0.38f);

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
        public float trainDoorHeight = 2.4f;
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

        [Tooltip("Sideways gap between players standing in a row, in the car and on arrival.")]
        public float crewSpacing = 1.6f;

        [Header("Zones (placeholder B4: labels name the racks, codes are ЗОНА-NNNN)")]
        [Tooltip("One rack per zone. The two-letter label is what a client reads out and what the rack " +
                 "sign says; sorting by it is player convention, never a scored rule.")]
        public string[] rackZones = { "АД", "БХ", "ВК", "ГМ" };

        [Tooltip("Sign and card-chip colour per zone, cycled if there are more zones than colours.")]
        public Color[] zoneColors =
        {
            new Color(0.85f, 0.6f, 0.25f),
            new Color(0.35f, 0.55f, 0.8f),
            new Color(0.45f, 0.7f, 0.4f),
            new Color(0.7f, 0.45f, 0.7f)
        };

        [Header("The fridge (cold cargo spends the night here or it goes off)")]
        [Tooltip("Where along the hall's north wall the fridge stands, and how much it holds.")]
        public float fridgeOffsetX = -7.5f;

        public Vector2Int fridgeCells = new Vector2Int(20, 8);
        public int fridgeShelfCount = 2;
        public Color fridgeColor = new Color(0.42f, 0.62f, 0.78f);

        [Tooltip("Whether the depot owns a fridge on day one. Without one no cold cargo arrives (§03's " +
                 "content gate), which is what makes buying it a decision rather than a chore.")]
        public bool startsWithFridge = false;

        [Header("The packing bench (spoiled cargo is restored here, one kit at a time)")]
        public float benchOffsetX = 4.5f;
        public Vector2Int benchCells = new Vector2Int(15, 10);
        public int benchHeadroomCells = 15;
        public float benchHeight = 0.75f;
        public Color benchColor = new Color(0.52f, 0.44f, 0.3f);

        [Tooltip("How many kits fit on the shelf under the bench. Kits are bought by the piece and stay " +
                 "until spent, so this is the only cap on stockpiling them.")]
        public int kitShelfCapacity = 6;
        public Color kitColor = new Color(0.8f, 0.72f, 0.45f);

        [Tooltip("The ink the stamp prints in, and the colour a rubbed-off mark leaves behind.")]
        public Color stampInkColor = new Color(0.16f, 0.17f, 0.2f);

        [Tooltip("Where the base desk stands, from the hall's west wall and along it. §02.1 says this " +
                 "desk will later carry the money, the purchases and the upgrades as well.")]
        public Vector2 baseDeskOffset = new Vector2(2.4f, 1.8f);

        public float baseDeskHeight = 0.8f;

        [Tooltip("Side of the square the chosen drawing is worked on, in metres.")]
        public float editorFieldSize = 0.26f;

        [Tooltip("How high and how far back the camera sits while the strip is being read.")]
        public float editorViewHeight = 0.42f;

        public float editorViewBack = 0.3f;

        [Tooltip("Where a small tool sits in the hand, and how it is turned there.")]
        public Vector3 stampHandOffset = new Vector3(0.14f, -0.32f, 0.06f);

        public Vector3 stampHandAngles = new Vector3(-16f, 0f, -8f);

        [Tooltip("Where the stamp comes up to when its drum is being rolled - close, and square on.")]
        public Vector3 stampFocusOffset = new Vector3(0.04f, -0.08f, 0.3f);

        [Header("Fitting cabins (GDD v2.1 §05)")]
        [Tooltip("How many cabins the depot starts with. The next one is bought from the ledger, and the " +
                 "whole point of the first being alone is that the crew want the second.")]
        public int startingCabins = 1;

        public Vector3 fittingCabinSize = new Vector3(1.4f, 2.2f, 1.4f);
        public float fittingCabinSpacing = 1.7f;

        [Tooltip("Where the row starts, along the street wall and out from it.")]
        public Vector2 fittingRowOffset = new Vector2(-4.5f, 1.2f);

        public float fittingShelfHeight = 0.9f;
        public Color fittingCabinColor = new Color(0.46f, 0.42f, 0.45f);
        public Color fittingDoorColor = new Color(0.34f, 0.31f, 0.34f);

        [Tooltip("Where a client stands to hand the box back, beside the window and out of the queue.")]
        public Vector2 fittingReturnOffset = new Vector2(1.6f, 0.9f);

        [Tooltip("Where the first day's pallet stands, from the bay's middle. Later pallets arrive on the " +
                 "vehicle and go wherever the crew roll them.")]
        public Vector2 firstPalletOffset = new Vector2(1.5f, 0f);

        [Header("Rubbish")]
        [Tooltip("Where the bin stands in the bay, from the bay's middle.")]
        public Vector2 rubbishBinOffset = new Vector2(-1.5f, -4.2f);

        [Tooltip("Where a carried heap of film sits in the hands.")]
        public Vector3 rubbishHandOffset = new Vector3(0f, -0.2f, 0.1f);

        [Header("The pallet jack")]
        [Tooltip("Where the jack is parked in the bay, from the bay's middle.")]
        public Vector2 jackHomeOffset = new Vector2(-1.5f, 3.5f);

        public float jackHomeYaw = 90f;

        [Tooltip("Where the jack rolls relative to whoever is pushing it: ahead of their feet.")]
        public Vector3 jackHandOffset = new Vector3(0f, 0f, 0.55f);

        [Tooltip("Where a pallet sits on the jack, from the jack's own origin.")]
        public Vector3 jackForkOffset = new Vector3(0f, 0.06f, 0.95f);

        [Header("Tools")]
        [Tooltip("Where the mop's bracket is, from the hall's south wall and along it.")]
        public Vector2 mopBracketOffset = new Vector2(-2.6f, 0.45f);

        [Tooltip("The news board on the hall's south wall: x along the wall, y the height of its centre.")]
        public Vector2 newsBoardOffset = new Vector2(-6.5f, 1.55f);

        [Tooltip("How high up the wall the mop hangs.")]
        public float mopRestHeight = 1.25f;

        public float mopLength = 1.3f;

        [Tooltip("Where the mop sits in the hand, and how it is turned there.")]
        public Vector3 mopHandOffset = new Vector3(0.05f, -0.55f, -0.15f);

        public Vector3 mopHandAngles = new Vector3(-22f, 0f, 14f);

        [Header("Intake: the scanner and the scales")]
        [Tooltip("Where the pair stands, measured from the hall's west wall inwards and from its middle.")]
        public Vector2 intakeOffset = new Vector2(2.2f, -1.6f);

        [Tooltip("Distance between the two instruments along the wall.")]
        public float intakeSpacing = 2f;

        [Tooltip("Whether the depot owns the scales on day one. Without them no heavy cargo arrives.")]
        public bool startsWithScales = false;

        [Tooltip("Cells of the scanner's bed. Eight takes the widest shape, which is the point of it.")]
        public int scannerCells = 8;

        public int scannerHeadroomCells = 10;
        public float scannerHeight = 0.8f;
        public Color scannerColor = new Color(0.58f, 0.6f, 0.64f);

        [Tooltip("The screen when nothing is on the bed, and when it has an answer.")]
        public Color scannerScreenIdle = new Color(0.12f, 0.14f, 0.15f);

        public Color scannerScreenLive = new Color(0.16f, 0.4f, 0.42f);

        [Tooltip("The symbols on the screen: a snowflake for cold, a cracked glass for fragile.")]
        public Color scannerInkColor = new Color(0.75f, 0.95f, 1f);

        [Tooltip("Cells of the weighing pan.")]
        public int scalesCells = 8;

        public int scalesHeadroomCells = 10;
        public float scalesHeight = 0.7f;
        public float scalesDialHeight = 0.55f;
        public float scalesDialRadius = 0.22f;
        public Color scalesColor = new Color(0.66f, 0.63f, 0.58f);
        public Color scalesDialColor = new Color(0.93f, 0.92f, 0.88f);

        [Tooltip("The dial's two zones. White is an ordinary box, red is a heavy one - there is no " +
                 "number in between, because §02.1 gives the reading and not the weight.")]
        public Color scalesLightColor = new Color(0.25f, 0.26f, 0.28f);

        public Color scalesHeavyColor = new Color(0.78f, 0.22f, 0.2f);
        public Color scalesNeedleColor = new Color(0.15f, 0.15f, 0.17f);

        [Header("The utiliser (hopeless cargo goes down here for a pittance)")]
        public Vector3 utiliserSize = new Vector3(1.6f, 1.1f, 1.6f);
        public Color utiliserColor = new Color(0.3f, 0.32f, 0.3f);

        [Header("Puddles")]
        public Color puddleColor = new Color(0.35f, 0.5f, 0.62f, 0.6f);

        [Header("Racks (measured in storage cells, not metres)")]
        [Tooltip("Zones alternate between the two rows: even zones south, odd zones north.")]
        public float rackRowSouthZ = -3.4f;

        public float rackRowNorthZ = 3.4f;
        public float rackSpacing = 5.4f;

        [Tooltip("Racks the depot opens with, zone 0 upwards. The rest of the zones are bought, and cargo " +
                 "is only ever addressed to a zone that has a rack.")]
        public int startingRacks = 2;
        public int rackShelfCount = 2;
        public int shelfCellsWide = 20;
        public int shelfCellsDeep = 8;

        [Tooltip("Cells of clear space above each shelf. This is what decides which parcels fit and how " +
                 "high they can be stacked; the physical shelf spacing is derived from it.")]
        public int shelfHeadroomCells = 8;

        [Tooltip("Headroom of the topmost shelf only. Seven cells is the tallest shape standing alone and " +
                 "nothing stacked over it - at that height a tower is over the player's head.")]
        public int topShelfHeadroomCells = 7;

        public float rackFirstShelfHeight = 0.55f;
        public float rackShelfThickness = 0.08f;
        public float rackSignHeight = 0.16f;
        public Color rackColor = new Color(0.44f, 0.43f, 0.4f);

        [Header("Parcel look")]
        [Tooltip("Tint per condition: intact, damp, crushed, opened. The look is what tells the player " +
                 "which mistake they made, so these have to read apart at a glance.")]
        public Color[] conditionColors =
        {
            new Color(0.62f, 0.50f, 0.36f),
            new Color(0.34f, 0.33f, 0.30f),
            new Color(0.46f, 0.38f, 0.29f),
            new Color(0.58f, 0.52f, 0.44f)
        };

        [Tooltip("Cardboard. One colour for every box - what varies is the stripe and the size.")]
        public Color parcelColor = new Color(0.62f, 0.5f, 0.36f);

        [Tooltip("Colour per storage kind: Normal, Cold, Dry. It was the stripe on a box lid until " +
                 "GDD v2.1 §02.1 made storage a hidden property; it now colours the scanner's screen, " +
                 "which is the only place the answer is shown at all.")]
        public Color[] storageStripeColors =
        {
            new Color(0.55f, 0.55f, 0.55f),
            new Color(0.3f, 0.55f, 0.85f),
            new Color(0.85f, 0.75f, 0.3f)
        };

        [Header("Daylight (four keys; the day slides continuously between them as work gets done)")]
        [Tooltip("The sky the day is drawn on. Its own material asset, so the sun is never drawn - only " +
                 "the light moves. Leave empty and the scene keeps whatever skybox it had.")]
        public Material skybox;

        public SkyState skyMorning = new SkyState
        {
            sunColor = new Color(1f, 0.89f, 0.76f),
            sunIntensity = 1.15f,
            sunAngles = new Vector3(16f, -70f, 0f),
            ambient = new Color(0.26f, 0.26f, 0.30f),
            lamps = 0.35f,
            skyZenith = new Color(0.30f, 0.45f, 0.68f),
            skyHorizon = new Color(0.86f, 0.72f, 0.58f),
            stars = 0f
        };

        public SkyState skyDay = new SkyState
        {
            sunColor = new Color(1f, 0.97f, 0.89f),
            sunIntensity = 1.7f,
            sunAngles = new Vector3(62f, -25f, 0f),
            ambient = new Color(0.31f, 0.32f, 0.34f),
            lamps = 0f,
            skyZenith = new Color(0.26f, 0.45f, 0.78f),
            skyHorizon = new Color(0.70f, 0.82f, 0.94f),
            stars = 0f
        };

        public SkyState skyEvening = new SkyState
        {
            sunColor = new Color(1f, 0.62f, 0.34f),
            sunIntensity = 1f,
            sunAngles = new Vector3(9f, 105f, 0f),
            ambient = new Color(0.27f, 0.20f, 0.18f),
            lamps = 0.65f,
            skyZenith = new Color(0.20f, 0.24f, 0.45f),
            skyHorizon = new Color(0.92f, 0.46f, 0.24f),
            stars = 0.15f
        };

        public SkyState skyNight = new SkyState
        {
            sunColor = new Color(0.48f, 0.58f, 0.88f),
            sunIntensity = 0.14f,
            sunAngles = new Vector3(46f, 150f, 0f),
            ambient = new Color(0.09f, 0.10f, 0.15f),
            lamps = 1f,
            skyZenith = new Color(0.02f, 0.03f, 0.07f),
            skyHorizon = new Color(0.06f, 0.08f, 0.14f),
            stars = 1.15f
        };

        [Tooltip("Where midday and dusk sit on the day, 0 morning to 1 night. Everything between two " +
                 "keys is blended, so these decide how long the depot spends bright and how long amber.")]
        [Range(0.05f, 0.95f)]
        public float skyMiddayAt = 0.35f;

        [Range(0.05f, 0.95f)]
        public float skyDuskAt = 0.72f;

        [Tooltip("How quickly the light catches up with where the day has got to, as a rate: 0.8 settles " +
                 "over about three seconds. The day moves in steps - one client served, one box loaded - " +
                 "and this is what turns each step into a slide. Lower is dreamier, higher is snappier.")]
        public float skyEaseSpeed = 0.8f;

        [Header("Depot lamps (the hall has no roof, so these are what night leaves behind)")]
        public float lampHeight = 3.6f;

        [Tooltip("Brightest each lamp burns, at full night.")]
        public float lampIntensity = 4.5f;

        public float lampRange = 11f;
        public Color lampColor = new Color(1f, 0.93f, 0.78f);

        [Header("Colours")]
        public Color floorColor = new Color(0.32f, 0.32f, 0.34f);
        public Color wallColor = new Color(0.55f, 0.53f, 0.48f);
        public Color dockFloorColor = new Color(0.42f, 0.36f, 0.24f);
        public Color customerFloorColor = new Color(0.26f, 0.33f, 0.4f);

        /// <summary>Zone label for a zone index, safe against a short or empty list.</summary>
        public string ZoneLabel(int zone)
        {
            if (rackZones == null || rackZones.Length == 0)
            {
                return "??";
            }

            return rackZones[Mathf.Abs(zone) % rackZones.Length];
        }

        /// <summary>Zone colour for a zone index, cycled.</summary>
        public Color ZoneColor(int zone)
        {
            if (zoneColors == null || zoneColors.Length == 0)
            {
                return Color.grey;
            }

            return zoneColors[Mathf.Abs(zone) % zoneColors.Length];
        }

        /// <summary>Stripe colour for a storage kind, safe against a short list.</summary>
        public Color StorageStripeColor(StorageKind storage)
        {
            int index = (int)storage;
            if (storageStripeColors == null || index < 0 || index >= storageStripeColors.Length)
            {
                return Color.grey;
            }

            return storageStripeColors[index];
        }
    }
}
