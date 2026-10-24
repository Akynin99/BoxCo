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

        [Tooltip("Sun direction as euler angles. X is height above the horizon; Y swings it across the " +
                 "depot from morning to evening.")]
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
    /// Where a piece stands on the depot floor and which way it faces: x east and z north, in metres from
    /// the middle of the warehouse, and a yaw in degrees about the upright. A piece faces its local +Z.
    /// </summary>
    [System.Serializable]
    public struct FloorSpot
    {
        public Vector2 position;
        public float yaw;

        public FloorSpot(float x, float z, float yaw)
        {
            position = new Vector2(x, z);
            this.yaw = yaw;
        }

        public Vector3 Point => new Vector3(position.x, 0f, position.y);

        public Quaternion Rotation => Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>The things a player can hold in their hands, as far as how they are shown (GDD §10).</summary>
    public enum HeldItemKind : byte
    {
        Box = 0,
        Stamp = 1,
        Rag = 2,
        Knife = 3,
        Mop = 4,
        Rubbish = 5
    }

    /// <summary>
    /// How one kind of held item is shown to the person holding it: where it sits on the screen while carried,
    /// and how it is turned there and in the close look (§10 «Предмет в руках», «Осмотр»). Size is never a
    /// scale on the object - a world object that left the hands still wearing one would stay that size - but
    /// a distance from the camera, so the item is always the same share of the screen however large it is.
    /// </summary>
    [System.Serializable]
    public struct HeldPose
    {
        public HeldItemKind kind;

        [Tooltip("Where the middle of the item sits on screen while carried: x from the left, y from the " +
                 "bottom, both 0 to 1. §10: about 80% across and 85% down from the top.")]
        public Vector2 carryScreen;

        [Tooltip("The nearest the item comes to the camera while carried, in metres.")]
        public float carryDepth;

        [Tooltip("Largest side of the item as a share of the screen's height while carried. A big box is " +
                 "pushed back until it is no more than this; zero means no limit (a mop is meant to leave " +
                 "the frame).")]
        public float carryMaxFraction;

        [Tooltip("How the item is turned while carried, so its characteristic part faces the camera: the " +
                 "box shows its near top corner, the stamp its grip and drum.")]
        public Vector3 carryAngles;

        [Tooltip("Largest side of the item as a share of the screen's height in the close look (§10: " +
                 "55-65%).")]
        public float inspectFraction;

        [Tooltip("How the item is turned at the start of the close look.")]
        public Vector3 inspectAngles;
    }

    /// <summary>
    /// The prototype scene (GDD «Сцена прототипа», scheme in Docs/GDD/img) as a handful of numbers: the
    /// warehouse in the middle, the client zone off its west wall, the staff room off its south wall, the
    /// unloading yard outside its east wall, and the street with its road to the north. The room metrics
    /// are «не определены» (§06, tech plan C36); these keep the scheme's proportions at a scale close to the
    /// old hall.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Depot Greybox Config", fileName = "DepotGreyboxConfig")]
    public sealed class DepotGreyboxConfig : ScriptableObject
    {
        [Header("Rooms (the origin is the middle of the warehouse; x east, z north)")]
        [Tooltip("The warehouse. Every other room hangs off one of its walls.")]
        public Vector2 warehouseSize = new Vector2(16f, 18f);

        public float wallHeight = 4f;
        public float wallThickness = 0.3f;

        [Tooltip("Doorways between rooms and the client zone's street door.")]
        public float doorWidth = 1.6f;

        public float doorHeight = 2.3f;

        [Tooltip("West of the warehouse, its north wall in line with the warehouse's.")]
        public Vector2 clientZoneSize = new Vector2(12.5f, 12.5f);

        [Tooltip("South of the warehouse and as wide as it.")]
        public Vector2 staffRoomSize = new Vector2(16f, 10.5f);

        [Tooltip("The unloading yard: outdoors, east of the garage gates, open to the east where the truck " +
                 "comes in, its north wall in line with the warehouse's.")]
        public Vector2 yardSize = new Vector2(11f, 13f);

        public float yardWallHeight = 2.4f;

        [Tooltip("The door from the warehouse into the client zone (18), along the warehouse's west wall. It " +
                 "opens behind the counter.")]
        public float clientDoorZ = 6f;

        [Tooltip("The door from the warehouse into the staff room, along the warehouse's south wall.")]
        public float staffDoorX = 1.5f;

        [Tooltip("The client zone's street door. It is cut above the queue rather than in the corner the " +
                 "scheme draws it in: clients walk in from the street in a straight line (tech plan C161).")]
        public float entranceWidth = 2f;

        [Header("Roof (indoors everywhere but the yard; one skylight over the warehouse)")]
        public Color ceilingColor = new Color(0.42f, 0.44f, 0.48f);

        [Tooltip("The glass opening in the warehouse roof, in metres. The one patch of real sun indoors, " +
                 "which also makes the time of day readable without stepping outside.")]
        public Vector2 skylightSize = new Vector2(5f, 4f);

        [Tooltip("Where the skylight sits on the warehouse roof.")]
        public Vector2 skylightOffset = new Vector2(0f, 1f);

        [Header("Street and yard")]
        [Tooltip("From the warehouse's north wall to the middle of the road.")]
        public float roadDistance = 11f;

        public float roadWidth = 6f;

        [Tooltip("The garage gates (8) in the warehouse's east wall. Wider than the truck (§4.3), so a player " +
                 "can still step outside past a docked one.")]
        public float gateWidth = 5f;

        [Tooltip("Where along the east wall the gates are centred. The truck docks on the same line.")]
        public float gateCentreZ = 2f;

        [Tooltip("The gap at the yard's north-east corner where the footpath leads up to the road.")]
        public float yardFootpathWidth = 2.5f;

        [Tooltip("The large skip outdoors by the unloading area (§6.1). Scenery until T08 makes it work.")]
        public FloorSpot skipSpot = new FloorSpot(16.8f, -2.4f, 0f);

        public Vector3 skipSize = new Vector3(2f, 1.3f, 1.4f);

        [Header("The pallet")]
        public float palletBaseHeight = 0.12f;
        public Color palletBaseColor = new Color(0.5f, 0.4f, 0.24f);

        [Tooltip("The shrink film over the unopened layers. Translucent, no collider - it is a picture " +
                 "of how much work is left, not a wall.")]
        public Color palletFilmColor = new Color(0.75f, 0.8f, 0.85f, 0.35f);

        [Tooltip("Where the first day's pallet stands, inside the gates. Later pallets arrive on the " +
                 "vehicle and go wherever the crew roll them.")]
        public Vector2 firstPalletSpot = new Vector2(4.6f, 4.4f);

        [Header("Moving furniture (night; the ghost that shows where a piece would go)")]
        public Color furnitureGhostFree = new Color(0.45f, 0.85f, 0.5f, 0.35f);
        public Color furnitureGhostBlocked = new Color(0.9f, 0.35f, 0.3f, 0.35f);

        [Header("The vehicle (backs into the gates from the east, open end west)")]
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

        [Tooltip("How far east of its docked position the vehicle waits between evenings, past the yard.")]
        public float truckStreetDistance = 14f;

        [Header("Dispatch button (red, inside the warehouse, beside the gates)")]
        public float dispatchButtonHeight = 1.3f;
        public Vector3 dispatchButtonSize = new Vector3(0.5f, 0.5f, 0.12f);
        public Color dispatchButtonColor = new Color(0.72f, 0.24f, 0.2f);

        [Header("Client zone: the counter (13) and the queue (14)")]
        [Tooltip("How many service counters there are. The scheme has one; any more stand further south " +
                 "along the same line.")]
        public int serviceWindowCount = 1;

        [Tooltip("The middle of the first counter. It runs north to south near the client zone's east wall; " +
                 "clients stand west of it, the crew east of it, reached through door 18.")]
        public Vector2 serviceCounterSpot = new Vector2(-10.8f, 6f);

        [Tooltip("The counter in storage cells: its length north to south, its depth across, and the clear " +
                 "space above. This is where a parcel physically changes hands in either direction, so it " +
                 "is a storage surface like any shelf.")]
        public int serviceCounterLengthCells = 30;

        public int serviceCounterDepthCells = 10;
        public int serviceCounterHeadroomCells = 13;
        public float serviceCounterHeight = 0.95f;

        [Tooltip("How far west of the counter's edge a client stands.")]
        public float customerStandOffset = 0.7f;

        [Tooltip("Where the front of the queue stands along the counter, from its middle. The queue runs " +
                 "north from there, towards the street door.")]
        public float customerQueueStart = -1f;

        public float customerQueueSpacing = 1.3f;

        [Tooltip("How far north of their place in the queue a client appears - out on the road - and walks " +
                 "in from.")]
        public float customerApproachDistance = 13f;

        [Tooltip("Where over a client's feet their speech bubble hangs, in metres.")]
        public float customerSpeechHeight = 2.05f;

        [Tooltip("How far from the camera a client can still be heard - past this the bubble is not drawn, " +
                 "so a street full of people does not become a wall of bubbles.")]
        public float customerSpeechDistance = 9f;

        [Tooltip("Waiting chairs (15) along the client zone's west wall, facing into the room. Each has a " +
                 "seat point (DepotGreyboxBuilder.WaitingSeat) for clients to sit on.")]
        public int waitingChairCount = 4;

        [Tooltip("The northernmost chair; the rest follow it south.")]
        public Vector2 waitingChairsStart = new Vector2(-19.85f, 6.5f);

        public float waitingChairSpacing = 1f;

        [Tooltip("The water cooler (16) and the small bin (17), in the client zone's south-west corner.")]
        public Vector2 coolerSpot = new Vector2(-19.75f, -2.9f);

        public Vector2 clientBinSpot = new Vector2(-18.7f, -3f);

        [Header("Open button (green, on the client zone's east wall behind the counter)")]
        [Tooltip("Where along that wall it hangs.")]
        public float openButtonZ = 3.8f;

        public float openButtonHeight = 1.3f;
        public Vector3 openButtonSize = new Vector3(0.5f, 0.5f, 0.12f);
        public Color openButtonColor = new Color(0.35f, 0.6f, 0.38f);

        [Header("Staff room: the lobby before the first shift")]
        [Tooltip("Where the crew appears - before the first shift and whenever somebody joins later.")]
        public Vector2 crewSpawnSpot = new Vector2(0f, -14.5f);

        [Tooltip("Sideways gap between players appearing together.")]
        public float crewSpacing = 1.6f;

        [Tooltip("The invite and start buttons, on the staff room's north wall: x of the pair's middle.")]
        public float lobbyButtonsX = -3f;

        public float waitingButtonHeight = 1.3f;
        public Vector3 waitingButtonSize = new Vector3(0.6f, 0.6f, 0.14f);
        public Color inviteButtonColor = new Color(0.36f, 0.52f, 0.72f);
        public Color startButtonColor = new Color(0.35f, 0.6f, 0.38f);

        [Tooltip("The corner sofa (1): the seat in its corner. One arm runs north from it along the east " +
                 "wall, the other west along the south wall.")]
        public FloorSpot sofaSpot = new FloorSpot(7.35f, -18.85f, 0f);

        [Tooltip("Coffee table (2), floor plant (6) and the coffee corner (7) along the south wall.")]
        public Vector2 coffeeTableSpot = new Vector2(5.6f, -16.8f);

        public Vector2 plantSpot = new Vector2(-7.3f, -18.95f);
        public FloorSpot coffeeCornerSpot = new FloorSpot(-1.2f, -19.05f, 0f);

        [Header("The fridge (cold cargo spends the night here or it goes off)")]
        [Tooltip("Where a fridge stands once bought: against the warehouse's north wall, west of the scanner.")]
        public FloorSpot fridgeSpot = new FloorSpot(-5.3f, 8.35f, 0f);

        public Vector2Int fridgeCells = new Vector2Int(20, 8);
        public int fridgeShelfCount = 2;
        public Color fridgeColor = new Color(0.42f, 0.62f, 0.78f);

        [Tooltip("Whether the depot owns a fridge on day one. Without one no cold cargo arrives (§03's " +
                 "content gate), which is what makes buying it a decision rather than a chore.")]
        public bool startsWithFridge = false;

        [Header("The repair table (10; spoiled cargo is restored here, one kit at a time)")]
        [Tooltip("Against the warehouse's east wall, south of the gates, its kit shelf facing into the room.")]
        public FloorSpot benchSpot = new FloorSpot(7.25f, -6.6f, 90f);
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

        [Tooltip("The player's desk (4) in the staff room, against its west wall: the laptop that buys " +
                 "things and the tablet that edits the stamp. Whoever uses it stands on its local -Z side.")]
        public FloorSpot baseDeskSpot = new FloorSpot(-7.2f, -13.6f, -90f);

        public float baseDeskHeight = 0.8f;

        [Tooltip("Side of the square the chosen drawing is worked on, in metres.")]
        public float editorFieldSize = 0.26f;

        [Tooltip("How high and how far back the camera sits while the strip is being read.")]
        public float editorViewHeight = 0.42f;

        public float editorViewBack = 0.3f;

        [Header("Fitting cabins (12; GDD v2.1 §05)")]
        [Tooltip("How many cabins the depot starts with. The next one is bought from the ledger, and the " +
                 "whole point of the first being alone is that the crew want the second.")]
        public int startingCabins = 1;

        [Tooltip("Where each cabin stands, by number: along the client zone's south wall from its east " +
                 "corner, doors facing north. A cabin past the end of the list follows on westward.")]
        public FloorSpot[] cabinSpots =
        {
            new FloorSpot(-9f, -2.6f, 180f),
            new FloorSpot(-10.8f, -2.6f, 180f),
            new FloorSpot(-12.6f, -2.6f, 180f)
        };

        public Vector3 fittingCabinSize = new Vector3(1.4f, 2.2f, 1.4f);
        public float fittingShelfHeight = 0.9f;
        public Color fittingCabinColor = new Color(0.46f, 0.42f, 0.45f);
        public Color fittingDoorColor = new Color(0.34f, 0.31f, 0.34f);

        [Header("Rubbish")]
        [Tooltip("Where the mobile bin starts in the warehouse, beside the scales.")]
        public Vector2 rubbishBinSpot = new Vector2(3.6f, -0.6f);

        [Tooltip("Footprint of the liftable base under the mobile bin, across and along the forks.")]
        public Vector2 binPalletSize = new Vector2(1.1f, 0.9f);

        [Tooltip("Where a carried heap of film sits in the hands.")]
        public Vector3 rubbishHandOffset = new Vector3(0f, -0.2f, 0.1f);

        [Header("The pallet jack")]
        [Tooltip("Where the jack (11) is parked: the warehouse's north-east corner, near the gates.")]
        public Vector2 jackHomeSpot = new Vector2(3.8f, 7.6f);

        public float jackHomeYaw = 180f;

        [Tooltip("Where the jack rolls relative to whoever is pushing it: ahead of their feet.")]
        public Vector3 jackHandOffset = new Vector3(0f, 0f, 0.55f);

        [Tooltip("Where a pallet sits on the jack, from the jack's own origin.")]
        public Vector3 jackForkOffset = new Vector3(0f, 0.06f, 0.95f);

        [Header("Held items (GDD §10)")]
        [Tooltip("One row per kind of thing a player can hold: how it sits on their screen while carried and " +
                 "while looked at closely. Rows are matched by kind, not by place in the list.")]
        public HeldPose[] heldPoses =
        {
            new HeldPose { kind = HeldItemKind.Box, carryScreen = new Vector2(0.8f, 0.15f), carryDepth = 0.6f, carryMaxFraction = 0.5f, carryAngles = Vector3.zero, inspectFraction = 0.6f, inspectAngles = Vector3.zero },
            new HeldPose { kind = HeldItemKind.Stamp, carryScreen = new Vector2(0.8f, 0.15f), carryDepth = 0.45f, carryMaxFraction = 0f, carryAngles = new Vector3(-40f, -20f, 5f), inspectFraction = 0.6f, inspectAngles = new Vector3(-140f, 0f, 0f) },
            new HeldPose { kind = HeldItemKind.Rag, carryScreen = new Vector2(0.8f, 0.15f), carryDepth = 0.45f, carryMaxFraction = 0f, carryAngles = new Vector3(-45f, -15f, 0f), inspectFraction = 0.6f, inspectAngles = new Vector3(-75f, 0f, 0f) },
            new HeldPose { kind = HeldItemKind.Knife, carryScreen = new Vector2(0.8f, 0.15f), carryDepth = 0.45f, carryMaxFraction = 0f, carryAngles = new Vector3(-30f, -35f, 0f), inspectFraction = 0.6f, inspectAngles = new Vector3(-30f, -60f, 0f) },
            new HeldPose { kind = HeldItemKind.Mop, carryScreen = new Vector2(0.78f, 0.45f), carryDepth = 1.1f, carryMaxFraction = 0f, carryAngles = new Vector3(0f, 0f, -20f), inspectFraction = 0.6f, inspectAngles = Vector3.zero },
            new HeldPose { kind = HeldItemKind.Rubbish, carryScreen = new Vector2(0.8f, 0.2f), carryDepth = 0.65f, carryMaxFraction = 0.45f, carryAngles = new Vector3(-35f, 0f, 0f), inspectFraction = 0.5f, inspectAngles = new Vector3(-50f, 0f, 0f) },
        };

        [Tooltip("How long the item takes to come into the carry position and to go to and from the close " +
                 "look (§10: about 0.2 s).")]
        public float heldTransitionSeconds = 0.2f;

        [Tooltip("What other players see of the hands: where the held item sits in front of the body while " +
                 "carried and while it is being looked at (chest height), in the avatar's own space.")]
        public Vector3 remoteCarryHand = new Vector3(0.28f, 0.95f, 0.55f);

        public Vector3 remoteInspectHand = new Vector3(0f, 1.25f, 0.5f);

        [Tooltip("How far the avatar's arms are raised forward, in degrees, carrying and looking closely.")]
        public float remoteCarryArmPitch = 45f;

        public float remoteInspectArmPitch = 75f;

        [Tooltip("How far the avatar's head tips down to look at what it holds up, in degrees.")]
        public float remoteInspectHeadPitch = 28f;

        [Tooltip("Where a released or thrown box leaves the hands from (C202): the middle of the box this high " +
                 "above the player's feet, in metres. The held view is drawn wherever it fits the screen, so it " +
                 "cannot be the starting point.")]
        public float releaseHeight = 1.2f;

        [Tooltip("How far in front of the player's middle a released box starts, in metres, before it is " +
                 "pulled back toward the player until it touches nothing.")]
        public float releaseReach = 0.7f;

        [Tooltip("Gap kept between a released box and the floor or a wall at its start, in metres.")]
        public float releaseClearance = 0.02f;

        /// <summary>The pose row for a kind of item, or a plain one if the table has none.</summary>
        public HeldPose HeldPoseOf(HeldItemKind kind)
        {
            if (heldPoses != null)
            {
                foreach (HeldPose pose in heldPoses)
                {
                    if (pose.kind == kind)
                    {
                        return pose;
                    }
                }
            }

            return new HeldPose
            {
                kind = kind,
                carryScreen = new Vector2(0.8f, 0.15f),
                carryDepth = 0.6f,
                carryMaxFraction = 0.5f,
                carryAngles = Vector3.zero,
                inspectFraction = 0.6f,
                inspectAngles = Vector3.zero
            };
        }

        [Header("Tools")]
        [Tooltip("The tool panel (21): a pegboard on the warehouse's west wall holding the stamp, the knife " +
                 "and the rag on a ledge. Flat on the wall, so it takes no floor. z along the wall.")]
        public float toolPanelZ = 0.9f;

        [Tooltip("Height of the ledge the tools stand on.")]
        public float toolPanelHeight = 1.15f;

        public float toolPanelWidth = 1.2f;

        [Tooltip("The mop in its bucket (22), in the staff room's north-west corner.")]
        public Vector2 mopBucketSpot = new Vector2(-6.9f, -10.2f);

        [Tooltip("The news board (3) on the staff room's north wall: x along the wall, y the height of its centre.")]
        public Vector2 newsBoardSpot = new Vector2(5f, 1.55f);

        public float mopLength = 1.3f;

        [Header("Intake: the scanner and the scales")]
        [Tooltip("The scanner (19), against the warehouse's north wall near the door to the client zone.")]
        public Vector2 scannerSpot = new Vector2(-2.2f, 8.1f);

        [Tooltip("Where the scales (20) stand once bought: the middle of the warehouse. T10 puts them on a " +
                 "pallet.")]
        public FloorSpot scalesSpot = new FloorSpot(0f, 1.5f, 0f);

        [Tooltip("Whether the depot owns the scales on day one. Without them no heavy cargo arrives.")]
        public bool startsWithScales = true;

        [Tooltip("Footprint of the liftable base under the scales, across and along the forks.")]
        public Vector2 scalesPalletSize = new Vector2(1.1f, 1.1f);

        [Tooltip("Cells of the scanner's bed. Eight takes the widest shape, which is the point of it.")]
        public int scannerCells = 8;

        [Tooltip("Overall length of the belt, including input, tunnel and output, in metres.")]
        public float scannerBeltLength = 2.4f;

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
        [Tooltip("Not on the scheme (§04 «ящик утилизации» still exists): kept in the warehouse, next to the " +
                 "repair table (tech plan C164).")]
        public Vector2 utiliserSpot = new Vector2(6.9f, -3.3f);

        public Vector3 utiliserSize = new Vector3(1.6f, 1.1f, 1.6f);
        public Color utiliserColor = new Color(0.3f, 0.32f, 0.3f);

        [Header("Puddles")]
        public Color puddleColor = new Color(0.35f, 0.5f, 0.62f, 0.6f);

        [Header("Racks (measured in storage cells, not metres)")]
        [Tooltip("Where each rack stands, by index. Rack 0 is the starting shelf (9) along the " +
                 "warehouse's west wall; the others are where a bought one lands until it is moved.")]
        public FloorSpot[] rackSpots =
        {
            new FloorSpot(-7.4f, -5.6f, 90f),
            new FloorSpot(-4.2f, -8.4f, 0f),
            new FloorSpot(-7.4f, -2.6f, 90f),
            new FloorSpot(-1f, -8.4f, 0f)
        };

        [Tooltip("Racks the depot opens with, starting at index 0. More racks may be bought.")]
        public int startingRacks = 1;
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

        [Header("Depot lamps (under the roofs, these are most of what the crew works by)")]
        public float lampHeight = 3.6f;

        [Tooltip("Brightest each lamp burns, at full night.")]
        public float lampIntensity = 4.5f;

        public float lampRange = 11f;
        public Color lampColor = new Color(1f, 0.93f, 0.78f);

        [Header("Colours")]
        public Color floorColor = new Color(0.32f, 0.32f, 0.34f);
        public Color wallColor = new Color(0.55f, 0.53f, 0.48f);
        [Tooltip("The yard's asphalt apron.")]
        public Color dockFloorColor = new Color(0.36f, 0.37f, 0.39f);
        public Color customerFloorColor = new Color(0.78f, 0.74f, 0.66f);
        public Color staffFloorColor = new Color(0.62f, 0.5f, 0.36f);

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
