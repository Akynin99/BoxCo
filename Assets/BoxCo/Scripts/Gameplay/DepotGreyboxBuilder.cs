using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Assembles the prototype scene (GDD «Сцена прототипа»): the warehouse in the middle, the client zone
    /// off its west wall, the staff room off its south wall, the unloading yard outside the garage gates in
    /// its east wall, and the street with its road to the north. The origin is the middle of the warehouse.
    ///
    /// Generated rather than authored while the floor plan is still settling (ambiguity B7). This whole
    /// file is meant to be deleted once the layout is worth building by hand.
    /// </summary>
    public static class DepotGreyboxBuilder
    {
        public static Transform Build(DepotGreyboxConfig config, BalanceConfig balance, Transform parent)
        {
            if (config == null || balance == null)
            {
                Debug.LogError("[BOXCO] The definition registry needs both a greybox config and a balance config.");
                return null;
            }

            // Ids from a previous session must not resolve to shelves that no longer exist.
            SurfaceRegistry.Clear();

            var root = new GameObject("Greybox").transform;
            root.SetParent(parent, false);

            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            BuildWarehouse(root, config, balance);
            BuildClientZone(root, config, balance, theme);
            BuildStaffRoom(root, config, balance, theme);
            BuildYard(root, config, theme);

            // Racks, the fridge, the scales and the cabins are not scenery: they are what the depot
            // owns, and the session's equipment list says which of them exist and where. The keeper
            // builds them from that list on every machine, purchases included.
            var equipment = new GameObject("Equipment");
            equipment.transform.SetParent(root, false);
            equipment.AddComponent<EquipmentKeeper>();

            IntakeBuilder.Build(root, config, balance, Flat(config.scannerSpot));

            // Puddles follow the session's replicated list the way pallets do; each machine reconciles
            // its own from here, so a late joiner walks into the same mess as everybody else.
            var puddles = new GameObject("Puddles");
            puddles.transform.SetParent(root, false);
            puddles.AddComponent<PuddleKeeper>();

            // Pallet scenery follows the session's replicated records; the keeper reconciles them from
            // here on every machine, so nothing about a pallet needs a build step of its own.
            var pallets = new GameObject("Pallets");
            pallets.transform.SetParent(root, false);
            pallets.AddComponent<PalletKeeper>();

            // And the film that comes off them, which lies about until somebody bins it.
            var rubbish = new GameObject("Rubbish");
            rubbish.transform.SetParent(root, false);
            rubbish.AddComponent<RubbishKeeper>();

            BuildDaylight(root, config);
            BuildFloorMarkings(root, config, theme);
            BuildCeilings(root, config);
            BuildSurroundings(root, config, theme);

            return root;
        }

        // -------------------------------------------------------------------------------------------------
        // Where things are. Shared with whatever has to stand people and pallets where the rooms are, and
        // computed from the same numbers the rooms were built from, so nothing about a position replicates.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Where the crew appears: in the staff room, which is both the lobby before the first shift and
        /// the way into the depot for anybody joining later. Spread sideways by index, so four people never
        /// arrive inside one another.
        /// </summary>
        public static Vector3 CrewSpawn(DepotGreyboxConfig config, int index)
        {
            // Centred on the spot and alternating out: 0, +1, -1, +2 ... so a crew of any size stays tidy.
            int step = (index + 1) / 2;
            float sign = index % 2 == 0 ? 1f : -1f;
            return new Vector3(config.crewSpawnSpot.x + step * sign * config.crewSpacing, 0f, config.crewSpawnSpot.y);
        }

        /// <summary>Where the first day's pallet stands, inside the gates.</summary>
        public static Vector3 FirstPalletSpot(DepotGreyboxConfig config) => Flat(config.firstPalletSpot);

        /// <summary>
        /// Where a client stands at a counter: west of it, the front of the queue near its middle and the
        /// rest of the queue running north towards the street door.
        /// </summary>
        public static Vector3 CustomerStand(DepotGreyboxConfig config, int windowIndex, int queueSlot)
        {
            Vector3 counter = CounterCentre(config, windowIndex);
            float x = counter.x - CounterDepth(config) * 0.5f - config.customerStandOffset;
            float z = counter.z + config.customerQueueStart + queueSlot * config.customerQueueSpacing;
            return new Vector3(x, 0f, z);
        }

        /// <summary>
        /// One waiting chair's seat: where a sitting client's hips go and the way they face (into the
        /// client zone, east). Counted from the north end of the row.
        /// </summary>
        public static Pose WaitingSeat(DepotGreyboxConfig config, int index)
        {
            Vector3 chair = WaitingChairSpot(config, index);
            var facing = Quaternion.Euler(0f, 90f, 0f);
            return new Pose(chair + facing * new Vector3(0f, DecorKit.ChairSeatHeight, 0.02f), facing);
        }

        private static Vector3 WaitingChairSpot(DepotGreyboxConfig config, int index) =>
            new Vector3(config.waitingChairsStart.x, 0f, config.waitingChairsStart.y - index * config.waitingChairSpacing);

        private static Vector3 CounterCentre(DepotGreyboxConfig config, int index) =>
            new Vector3(config.serviceCounterSpot.x, 0f,
                config.serviceCounterSpot.y - index * (CounterLength(config) + 2f));

        private static float CounterLength(DepotGreyboxConfig config) =>
            Mathf.Max(1, config.serviceCounterLengthCells) * Cell();

        private static float CounterDepth(DepotGreyboxConfig config) =>
            Mathf.Max(1, config.serviceCounterDepthCells) * Cell();

        private static float Cell()
        {
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            return balance != null ? balance.cellSize : 0.1f;
        }

        private static Vector3 Flat(Vector2 xz) => new Vector3(xz.x, 0f, xz.y);

        // -------------------------------------------------------------------------------------------------
        // The warehouse (8-11, 19-21).
        // -------------------------------------------------------------------------------------------------

        private static void BuildWarehouse(Transform root, DepotGreyboxConfig config, BalanceConfig balance)
        {
            float hx = config.warehouseSize.x * 0.5f;
            float hz = config.warehouseSize.y * 0.5f;
            float door = config.doorWidth * 0.5f;

            BuildFloor(root, "Floor_Warehouse", Vector3.zero, config.warehouseSize, config.floorColor, config);

            WallX(root, "Wall_Warehouse_North", hz, -hx, hx, null, config.wallHeight, config);

            WallX(root, "Wall_Warehouse_South", -hz, -hx, hx,
                new List<Vector2> { new Vector2(config.staffDoorX - door, config.staffDoorX + door) },
                config.wallHeight, config);
            LintelX(root, "Lintel_StaffDoor", -hz, config.staffDoorX, config.doorWidth, config.doorHeight, config);

            WallZ(root, "Wall_Warehouse_West", -hx, -hz, hz,
                new List<Vector2> { new Vector2(config.clientDoorZ - door, config.clientDoorZ + door) },
                config.wallHeight, config);
            LintelZ(root, "Lintel_ClientDoor", -hx, config.clientDoorZ, config.doorWidth, config.doorHeight, config);

            BuildGates(root, config, balance, hx);

            BuildPackingBench(root, config, balance);
            BuildUtiliser(root, config, Flat(config.utiliserSpot));
            BuildDispatchButton(root, config, hx);

            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            if (theme != null)
            {
                // Flat on the west wall, its ledge facing into the warehouse: it takes no floor (§4.2).
                ToolRackBuilder.BuildToolPanel(root, config, balance, theme,
                    new Vector3(-hx + config.wallThickness * 0.5f, config.toolPanelHeight, config.toolPanelZ), 90f);

                JackBuilder.Build(root, config, balance, theme, Flat(config.jackHomeSpot));
                RubbishBinBuilder.Build(root, config, theme, Flat(config.rubbishBinSpot));
            }
        }

        /// <summary>
        /// The garage gates (8) in the east wall, the roll-up door that seals them, and the truck that backs
        /// up to them from the east.
        ///
        /// The opening is wider than the truck (§4.3): the door still only rises with the truck, but once
        /// it is docked there is a gap either side of it to step outside through.
        /// </summary>
        private static void BuildGates(Transform root, DepotGreyboxConfig config, BalanceConfig balance, float wallX)
        {
            float hz = config.warehouseSize.y * 0.5f;
            float cell = balance.cellSize;
            float bedDepth = Mathf.Max(1, config.truckBedCells.y) * cell + config.truckPanelThickness * 2f;
            float width = Mathf.Max(config.gateWidth, bedDepth + 0.5f);
            float half = width * 0.5f;
            float openingHeight = config.truckBedHeight + Mathf.Max(1, config.truckBedHeadroomCells) * cell;
            float z = config.gateCentreZ;

            WallZ(root, "Wall_Warehouse_East", wallX, -hz, hz,
                new List<Vector2> { new Vector2(z - half, z + half) }, config.wallHeight, config);

            CreateBox(root, "Gate_Lintel",
                new Vector3(wallX, (openingHeight + config.wallHeight) * 0.5f, z),
                new Vector3(config.wallThickness, config.wallHeight - openingHeight, width), config.wallColor);

            // The door hangs in the opening and slides up out of sight behind the lintel.
            GameObject door = GameObject.CreatePrimitive(PrimitiveType.Cube);
            door.name = "Gate_Door";
            door.transform.SetParent(root, false);
            door.transform.localPosition = new Vector3(wallX, openingHeight * 0.5f, z);
            door.transform.localScale = new Vector3(config.wallThickness * 0.6f, openingHeight, width);
            door.GetComponent<MeshRenderer>().sharedMaterial =
                GreyboxMaterials.Shared(config.dispatchButtonColor * 0.7f);

            // Docked with the open end of the bed at the wall, facing west; waiting out east of the yard.
            float truckLength = Mathf.Max(1, config.truckBedCells.x) * cell;
            var dock = new Vector3(wallX + truckLength * 0.5f, 0f, z);
            Vector3 street = dock + Vector3.right * config.truckStreetDistance;

            Transform truck = TruckBuilder.Build(config, balance, dock, root);
            truck.localRotation = Quaternion.Euler(0f, 180f, 0f);
            truck.gameObject.AddComponent<TruckRig>()
                .Configure(door.transform, dock, street, openingHeight);
        }

        /// <summary>
        /// The repair table (10), and the day's kits laid out on the shelf under it.
        ///
        /// The kits are objects rather than a counter in the corner of the screen, because "two repairs
        /// left" ought to be something the crew can see from across the hall and argue about.
        /// </summary>
        private static void BuildPackingBench(Transform root, DepotGreyboxConfig config, BalanceConfig balance)
        {
            float cell = balance.cellSize;
            int cellsWide = Mathf.Max(1, config.benchCells.x);
            int cellsDeep = Mathf.Max(1, config.benchCells.y);
            float width = cellsWide * cell;
            float depth = cellsDeep * cell;

            var bench = new GameObject("PackingBench").transform;
            bench.SetParent(root, false);
            bench.localPosition = config.benchSpot.Point;
            bench.localRotation = config.benchSpot.Rotation;

            CreateBox(bench, "Leg_Left",
                new Vector3(-width * 0.45f, config.benchHeight * 0.5f, 0f),
                new Vector3(0.1f, config.benchHeight, depth * 0.9f), config.benchColor * 0.8f);

            CreateBox(bench, "Leg_Right",
                new Vector3(width * 0.45f, config.benchHeight * 0.5f, 0f),
                new Vector3(0.1f, config.benchHeight, depth * 0.9f), config.benchColor * 0.8f);

            var anchor = new GameObject("Surface").transform;
            anchor.SetParent(bench, false);
            anchor.localPosition = new Vector3(-width * 0.5f, config.benchHeight, -depth * 0.5f);
            anchor.localRotation = Quaternion.identity;

            // The table top is the anchor's own child, so a ray that hits the table resolves to the bench's
            // surface. As a sibling of the anchor it was a table the aim could not put anything on.
            CreateBox(anchor, "Top",
                new Vector3(width * 0.5f, -0.04f, depth * 0.5f),
                new Vector3(width + 0.12f, 0.08f, depth + 0.12f), config.benchColor);

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cellsWide, cellsDeep),
                Mathf.Max(1, config.benchHeadroomCells), cell, "стол для починки");
            surface.AssignShelfId(SurfaceIds.PackingBench);

            // A low shelf across the front, so the kits sit on something and a shrinking pile reads as
            // a shrinking pile rather than as boxes hanging in the air.
            CreateBox(bench, "KitShelf",
                new Vector3(0f, 0.28f, -depth * 0.5f - 0.16f),
                new Vector3(width + 0.12f, 0.06f, 0.3f), config.benchColor * 0.9f);

            var kits = new List<Transform>();
            int capacity = Mathf.Max(1, config.kitShelfCapacity);
            for (int i = 0; i < capacity; i++)
            {
                float x = -width * 0.5f + (i + 0.5f) * (width / capacity);
                GameObject kit = GameObject.CreatePrimitive(PrimitiveType.Cube);
                kit.name = $"Kit_{i}";
                Object.Destroy(kit.GetComponent<Collider>());
                kit.transform.SetParent(bench, false);
                kit.transform.localPosition = new Vector3(x, 0.35f, -depth * 0.5f - 0.16f);
                kit.transform.localScale = new Vector3(0.2f, 0.14f, 0.22f);
                kit.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(config.kitColor);
                kits.Add(kit.transform);
            }

            // Added last: it reads the surface beneath it when it wakes, and the kits it is handed.
            bench.gameObject.AddComponent<PackingBench>().Configure(surface, kits);
        }

        /// <summary>The chute by the repair table, where hopeless cargo goes to stop taking up floor.</summary>
        private static void BuildUtiliser(Transform root, DepotGreyboxConfig config, Vector3 at)
        {
            Vector3 size = config.utiliserSize;

            GameObject bin = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bin.name = "Utiliser";
            bin.transform.SetParent(root, false);
            bin.transform.localPosition = at + Vector3.up * (size.y * 0.5f);
            bin.transform.localScale = size;
            bin.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(config.utiliserColor);
            bin.AddComponent<Utiliser>();

            CreateBox(root, "Utiliser_Rim",
                at + Vector3.up * (size.y + 0.04f),
                new Vector3(size.x * 1.05f, 0.08f, size.z * 1.05f), config.utiliserColor * 1.5f);
        }

        /// <summary>The red button, on the inside of the east wall just north of the gates.</summary>
        private static void BuildDispatchButton(Transform root, DepotGreyboxConfig config, float wallX)
        {
            Vector3 size = config.dispatchButtonSize;
            float z = config.gateCentreZ + config.gateWidth * 0.5f + 0.8f;

            // Proud of the wall rather than flush with it, so the aim probe can find it from the floor.
            BuildWallButton<DispatchButton>(root, "DispatchButton",
                new Vector3(wallX - (config.wallThickness + size.z) * 0.5f, config.dispatchButtonHeight, z),
                90f, size, config.dispatchButtonColor);
        }

        // -------------------------------------------------------------------------------------------------
        // The client zone (12-18).
        // -------------------------------------------------------------------------------------------------

        private static void BuildClientZone(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme)
        {
            float hx = config.warehouseSize.x * 0.5f;
            float hz = config.warehouseSize.y * 0.5f;
            Vector2 size = config.clientZoneSize;
            float west = -hx - size.x;
            float south = hz - size.y;
            var centre = new Vector3(-hx - size.x * 0.5f, 0f, hz - size.y * 0.5f);

            BuildFloor(root, "Floor_ClientZone", centre, size, config.customerFloorColor, config);

            // The street door sits over the queue: clients walk in from the road in a straight line.
            float entranceX = CustomerStand(config, 0, 0).x;
            float halfEntrance = config.entranceWidth * 0.5f;
            WallX(root, "Wall_Client_North", hz, west, -hx,
                new List<Vector2> { new Vector2(entranceX - halfEntrance, entranceX + halfEntrance) },
                config.wallHeight, config);
            LintelX(root, "Lintel_Entrance", hz, entranceX, config.entranceWidth, config.doorHeight, config);

            WallZ(root, "Wall_Client_West", west, south, hz, null, config.wallHeight, config);
            WallX(root, "Wall_Client_South", south, west, -hx, null, config.wallHeight, config);

            int count = Mathf.Max(1, config.serviceWindowCount);
            for (int i = 0; i < count; i++)
            {
                BuildServiceCounter(root, config, balance, theme, i);
            }

            // On the client side of the warehouse wall, behind the counter: opening up is what it means.
            Vector3 openSize = config.openButtonSize;
            BuildWallButton<OpenButton>(root, "OpenButton",
                new Vector3(-hx - (config.wallThickness + openSize.z) * 0.5f, config.openButtonHeight, config.openButtonZ),
                90f, openSize, config.openButtonColor);

            if (theme == null)
            {
                return;
            }

            for (int i = 0; i < Mathf.Max(0, config.waitingChairCount); i++)
            {
                DecorKit.WaitingChair(root, theme, WaitingChairSpot(config, i), 90f, out Transform _);
            }

            Transform cooler = DecorKit.WaterCooler(root, theme, Flat(config.coolerSpot), 90f);
            Solid(cooler, new Vector3(0f, DecorKit.CoolerSize.y * 0.5f, 0f), DecorKit.CoolerSize);
            DecorKit.SmallBin(root, theme, Flat(config.clientBinSpot));
        }

        /// <summary>
        /// One counter (13): a storage surface running north to south, a solid body under it, and the
        /// cash register on a stretch past its north end where cargo does not go.
        ///
        /// It is the same component as a shelf on purpose. A parcel changes hands in both directions here -
        /// out to a client collecting one, in from a client posting one - and both of those are already
        /// nothing more than placing and picking up.
        /// </summary>
        private static void BuildServiceCounter(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme, int index)
        {
            float cell = balance.cellSize;
            int cellsLong = Mathf.Max(1, config.serviceCounterLengthCells);
            int cellsDeep = Mathf.Max(1, config.serviceCounterDepthCells);
            int headroom = Mathf.Max(1, config.serviceCounterHeadroomCells);
            float length = cellsLong * cell;
            float depth = cellsDeep * cell;
            float height = config.serviceCounterHeight;
            const float registerEnd = 0.5f;
            Vector3 centre = CounterCentre(config, index);

            var anchor = new GameObject($"Counter_{index}").transform;
            anchor.SetParent(root, false);
            anchor.localPosition = new Vector3(centre.x - depth * 0.5f, height, centre.z - length * 0.5f);
            anchor.localRotation = Quaternion.identity;

            // Owned by the surface anchor, so a ray hitting the top resolves to the counter.
            CreateBox(anchor, "Board",
                new Vector3(depth * 0.5f, -config.rackShelfThickness * 0.5f, length * 0.5f),
                new Vector3(depth, config.rackShelfThickness, length), config.rackColor);

            CreateBox(root, $"Counter_{index}_Body",
                new Vector3(centre.x, (height - config.rackShelfThickness) * 0.5f, centre.z + registerEnd * 0.5f),
                new Vector3(depth * 0.9f, height - config.rackShelfThickness, length + registerEnd), config.rackColor * 0.85f);

            CreateBox(root, $"Counter_{index}_End",
                new Vector3(centre.x, height - config.rackShelfThickness * 0.5f, centre.z + (length + registerEnd) * 0.5f),
                new Vector3(depth, config.rackShelfThickness, registerEnd), config.rackColor);

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cellsDeep, cellsLong), headroom, cell, "прилавок");
            surface.AssignShelfId(SurfaceIds.ServiceWindow + index);

            if (theme != null)
            {
                // Its screen faces the clients' side.
                DecorKit.CashRegister(root, theme,
                    new Vector3(centre.x, height, centre.z + (length + registerEnd) * 0.5f), 90f);
            }
        }

        // -------------------------------------------------------------------------------------------------
        // The staff room (1-7, 22): the player's desk, the news, the lobby buttons, somewhere to sit.
        // -------------------------------------------------------------------------------------------------

        private static void BuildStaffRoom(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme)
        {
            float hz = config.warehouseSize.y * 0.5f;
            Vector2 size = config.staffRoomSize;
            float hx = size.x * 0.5f;
            float south = -hz - size.y;
            var centre = new Vector3(0f, 0f, -hz - size.y * 0.5f);

            BuildFloor(root, "Floor_StaffRoom", centre, size, config.staffFloorColor, config);

            // The north wall is the warehouse's own, and it already has the door.
            WallZ(root, "Wall_Staff_West", -hx, south, -hz, null, config.wallHeight, config);
            WallZ(root, "Wall_Staff_East", hx, south, -hz, null, config.wallHeight, config);
            WallX(root, "Wall_Staff_South", south, -hx, hx, null, config.wallHeight, config);

            // The lobby's two buttons, on the staff room side of the warehouse wall.
            float wallFace = -hz - config.wallThickness * 0.5f;
            LobbyButtonsBuilder.Build(root, config, new Vector3(config.lobbyButtonsX, 0f, wallFace));

            if (theme == null)
            {
                return;
            }

            NewsBoardBuilder.Build(root, theme,
                new Vector3(config.newsBoardSpot.x, config.newsBoardSpot.y, wallFace - 0.02f), 180f);

            ToolRackBuilder.BuildBaseDesk(root, config, balance, theme,
                config.baseDeskSpot.Point, config.baseDeskSpot.yaw);

            // The office chair (5) on the side of the desk its user stands on, facing it.
            Quaternion desk = config.baseDeskSpot.Rotation;
            DecorKit.OfficeChair(root, theme, config.baseDeskSpot.Point + desk * new Vector3(0f, 0f, -0.7f),
                config.baseDeskSpot.yaw);

            ToolRackBuilder.BuildMopBucket(root, config, theme, Flat(config.mopBucketSpot));

            Transform sofa = DecorKit.CornerSofa(root, theme, config.sofaSpot.Point, config.sofaSpot.yaw);
            float half = DecorKit.SofaDepth * 0.5f;
            Solid(sofa, new Vector3(0f, 0.41f, -half + DecorKit.SofaLongArm * 0.5f),
                new Vector3(DecorKit.SofaDepth, 0.82f, DecorKit.SofaLongArm));
            Solid(sofa, new Vector3(half - DecorKit.SofaShortArm * 0.5f, 0.41f, 0f),
                new Vector3(DecorKit.SofaShortArm, 0.82f, DecorKit.SofaDepth));

            Transform table = DecorKit.CoffeeTable(root, theme, Flat(config.coffeeTableSpot), 90f);
            Solid(table, new Vector3(0f, DecorKit.CoffeeTableSize.y * 0.5f, 0f), DecorKit.CoffeeTableSize);

            Transform coffee = DecorKit.CoffeeCorner(root, theme, config.coffeeCornerSpot.Point, config.coffeeCornerSpot.yaw);
            Solid(coffee, new Vector3(0f, DecorKit.CoffeeCornerSize.y * 0.5f, 0f), DecorKit.CoffeeCornerSize);

            DecorKit.Plant(root, theme, Flat(config.plantSpot));
        }

        // -------------------------------------------------------------------------------------------------
        // The unloading yard: outdoors, walled north and south, open to the east where the truck comes in.
        // -------------------------------------------------------------------------------------------------

        private static void BuildYard(Transform root, DepotGreyboxConfig config, VisualTheme theme)
        {
            float hx = config.warehouseSize.x * 0.5f;
            float hz = config.warehouseSize.y * 0.5f;
            Vector2 size = config.yardSize;
            float east = hx + size.x;
            float south = hz - size.y;
            var centre = new Vector3(hx + size.x * 0.5f, 0f, hz - size.y * 0.5f);

            BuildFloor(root, "Floor_Yard", centre, size, config.dockFloorColor, config);

            float path = Mathf.Clamp(config.yardFootpathWidth, 0f, size.x);
            WallX(root, "Wall_Yard_North", hz, hx, east,
                new List<Vector2> { new Vector2(east - path, east) }, config.yardWallHeight, config);
            WallX(root, "Wall_Yard_South", south, hx, east, null, config.yardWallHeight, config);

            if (theme == null)
            {
                return;
            }

            Transform skip = DecorKit.Skip(root, theme, config.skipSpot.Point, config.skipSpot.yaw, config.skipSize);
            Solid(skip, new Vector3(0f, config.skipSize.y * 0.5f, 0f), config.skipSize);
            skip.gameObject.AddComponent<SkipBin>();
        }

        // -------------------------------------------------------------------------------------------------
        // Roofs, lamps and paint.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Roofs over the three rooms - the yard is outdoors - with one glazed skylight over the warehouse.
        /// The skylight is the warehouse's only real sun: the day still reads indoors because a patch of it
        /// moves across the floor, while everything else lives by the lamps.
        /// </summary>
        private static void BuildCeilings(Transform root, DepotGreyboxConfig config)
        {
            float y = config.wallHeight;
            float thick = config.wallThickness;
            float hw = config.warehouseSize.x * 0.5f;
            float hd = config.warehouseSize.y * 0.5f;

            Vector2 client = config.clientZoneSize;
            CreateBox(root, "Ceiling_Client",
                new Vector3(-hw - client.x * 0.5f, y + thick * 0.5f, hd - client.y * 0.5f),
                new Vector3(client.x, thick, client.y), config.ceilingColor);

            Vector2 staff = config.staffRoomSize;
            CreateBox(root, "Ceiling_Staff",
                new Vector3(0f, y + thick * 0.5f, -hd - staff.y * 0.5f),
                new Vector3(staff.x, thick, staff.y), config.ceilingColor);

            // The warehouse roof is four slabs around the opening.
            float sx = config.skylightSize.x * 0.5f;
            float sz = config.skylightSize.y * 0.5f;
            float ox = Mathf.Clamp(config.skylightOffset.x, -hw + sx + 0.5f, hw - sx - 0.5f);
            float oz = Mathf.Clamp(config.skylightOffset.y, -hd + sz + 0.5f, hd - sz - 0.5f);

            CreateBox(root, "Ceiling_Warehouse_W",
                new Vector3((-hw + (ox - sx)) * 0.5f, y + thick * 0.5f, 0f),
                new Vector3(ox - sx + hw, thick, config.warehouseSize.y), config.ceilingColor);

            CreateBox(root, "Ceiling_Warehouse_E",
                new Vector3((hw + (ox + sx)) * 0.5f, y + thick * 0.5f, 0f),
                new Vector3(hw - (ox + sx), thick, config.warehouseSize.y), config.ceilingColor);

            CreateBox(root, "Ceiling_Warehouse_N",
                new Vector3(ox, y + thick * 0.5f, (hd + (oz + sz)) * 0.5f),
                new Vector3(config.skylightSize.x, thick, hd - (oz + sz)), config.ceilingColor);

            CreateBox(root, "Ceiling_Warehouse_S",
                new Vector3(ox, y + thick * 0.5f, (-hd + (oz - sz)) * 0.5f),
                new Vector3(config.skylightSize.x, thick, oz - sz + hd), config.ceilingColor);

            BuildSkylight(root, config, new Vector3(ox, y, oz));
        }

        /// <summary>
        /// The glazing: a frame, two glazing bars, and a pane that keeps its collider so a thrown box
        /// bounces back into play instead of retiring to the roof forever - but casts no shadow, or the
        /// glass would block the very sun it exists to let in.
        /// </summary>
        private static void BuildSkylight(Transform root, DepotGreyboxConfig config, Vector3 centre)
        {
            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            float sx = config.skylightSize.x;
            float sz = config.skylightSize.y;
            float thick = config.wallThickness;
            Color frame = theme != null ? theme.metalDark : config.wallColor;

            CreateBox(root, "Skylight_Frame_N",
                centre + new Vector3(0f, thick * 0.5f, sz * 0.5f),
                new Vector3(sx + 0.2f, thick, 0.14f), frame);
            CreateBox(root, "Skylight_Frame_S",
                centre + new Vector3(0f, thick * 0.5f, -sz * 0.5f),
                new Vector3(sx + 0.2f, thick, 0.14f), frame);
            CreateBox(root, "Skylight_Frame_W",
                centre + new Vector3(-sx * 0.5f, thick * 0.5f, 0f),
                new Vector3(0.14f, thick, sz), frame);
            CreateBox(root, "Skylight_Frame_E",
                centre + new Vector3(sx * 0.5f, thick * 0.5f, 0f),
                new Vector3(0.14f, thick, sz), frame);

            // Glazing bars split the pane in thirds, which is what reads as a window from the floor.
            for (int i = -1; i <= 1; i += 2)
            {
                CreateBox(root, "Skylight_Bar",
                    centre + new Vector3(i * sx / 6f, thick * 0.5f, 0f),
                    new Vector3(0.08f, thick * 0.8f, sz), frame);
            }

            GameObject pane = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pane.name = "Skylight_Glass";
            pane.transform.SetParent(root, false);
            pane.transform.localPosition = centre + new Vector3(0f, thick * 0.45f, 0f);
            pane.transform.localScale = new Vector3(sx, 0.05f, sz);

            var renderer = pane.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GreyboxMaterials.Translucent(
                theme != null ? new Color(theme.glass.r, theme.glass.g, theme.glass.b, 0.22f)
                              : new Color(0.6f, 0.75f, 0.85f, 0.22f));
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// Paint: hazard stripes inside the gates - the one place a vehicle drives at people - and in front
        /// of the utiliser; in the yard, an arrow pointing the truck in and a stripe along the open edge.
        /// </summary>
        private static void BuildFloorMarkings(Transform root, DepotGreyboxConfig config, VisualTheme theme)
        {
            if (theme == null)
            {
                return;
            }

            var paint = new GameObject("FloorPaint").transform;
            paint.SetParent(root, false);

            float hx = config.warehouseSize.x * 0.5f;
            float hz = config.warehouseSize.y * 0.5f;

            BuildHazardStrip(paint, theme, new Vector3(hx - 0.6f, 0.006f, config.gateCentreZ),
                config.gateWidth + 0.6f, true);

            Vector3 utiliser = Flat(config.utiliserSpot);
            BuildHazardStrip(paint, theme,
                new Vector3(utiliser.x - config.utiliserSize.x * 0.5f - 0.45f, 0.006f, utiliser.z),
                config.utiliserSize.z + 0.6f, true);

            float yardEast = hx + config.yardSize.x;
            BuildHazardStrip(paint, theme,
                new Vector3(yardEast - 0.3f, 0.006f, hz - config.yardSize.y * 0.5f), config.yardSize.y, true);

            // The arrow: a shaft and two angled strokes, pointing west at the gates.
            Material white = MaterialKit.Matte(theme.label);
            var arrowAt = new Vector3(hx + config.yardSize.x * 0.55f, 0.008f, config.gateCentreZ);
            PartKit.Box(paint, "Arrow_Shaft", arrowAt + new Vector3(0.6f, 0f, 0f), new Vector3(2.4f, 0.012f, 0.45f), white);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(paint, "Arrow_Head", arrowAt + new Vector3(-0.45f, 0f, s * 0.42f),
                    new Vector3(1.3f, 0.012f, 0.4f), white).transform.localRotation = Quaternion.Euler(0f, s * 40f, 0f);
            }
        }

        /// <summary>Alternating paint blocks, along Z across a doorway or along X in front of a thing.</summary>
        private static void BuildHazardStrip(
            Transform parent, VisualTheme theme, Vector3 centre, float length, bool alongZ)
        {
            const float block = 0.35f;
            int count = Mathf.Max(2, Mathf.RoundToInt(length / block));

            for (int i = 0; i < count; i++)
            {
                float offset = -length * 0.5f + (i + 0.5f) * (length / count);
                Vector3 at = centre + (alongZ ? new Vector3(0f, 0f, offset) : new Vector3(offset, 0f, 0f));
                Vector3 size = alongZ
                    ? new Vector3(0.5f, 0.012f, length / count)
                    : new Vector3(length / count, 0.012f, 0.5f);

                PartKit.Box(parent, "Hazard", at, size,
                    MaterialKit.Matte(i % 2 == 0 ? theme.hazard : theme.hazardDark));
            }
        }

        /// <summary>
        /// The depot's own lamps, and the rig that turns them up as the day goes down: two rows down the
        /// warehouse, and two each over the client zone and the staff room. The yard is outdoors and
        /// lives by the sky.
        /// </summary>
        private static void BuildDaylight(Transform root, DepotGreyboxConfig config)
        {
            var lampRoot = new GameObject("Lamps").transform;
            lampRoot.SetParent(root, false);

            var lamps = new List<Light>();
            var fixtures = new List<Renderer>();
            float y = config.lampHeight;
            float hx = config.warehouseSize.x * 0.5f;
            float hz = config.warehouseSize.y * 0.5f;

            for (int row = -1; row <= 1; row++)
            {
                AddLamp(lampRoot, config, new Vector3(-hx * 0.5f, y, row * hz * 0.6f), lamps, fixtures);
                AddLamp(lampRoot, config, new Vector3(hx * 0.5f, y, row * hz * 0.6f), lamps, fixtures);
            }

            Vector2 client = config.clientZoneSize;
            float clientX = -hx - client.x * 0.5f;
            float clientZ = hz - client.y * 0.5f;
            AddLamp(lampRoot, config, new Vector3(clientX, y, clientZ + client.y * 0.25f), lamps, fixtures);
            AddLamp(lampRoot, config, new Vector3(clientX, y, clientZ - client.y * 0.25f), lamps, fixtures);

            Vector2 staff = config.staffRoomSize;
            float staffZ = -hz - staff.y * 0.5f;
            AddLamp(lampRoot, config, new Vector3(-staff.x * 0.25f, y, staffZ), lamps, fixtures);
            AddLamp(lampRoot, config, new Vector3(staff.x * 0.25f, y, staffZ), lamps, fixtures);

            root.gameObject.AddComponent<DaylightRig>().Configure(config, lamps, fixtures);
        }

        private static void AddLamp(
            Transform parent, DepotGreyboxConfig config, Vector3 position,
            List<Light> lamps, List<Renderer> fixtures)
        {
            var host = new GameObject("Lamp").transform;
            host.SetParent(parent, false);
            host.localPosition = position;

            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            // A pendant rather than a floating slab: a cord from above and a conical shade. The shade is
            // the one renderer the daylight rig tints, so the fixture list stays one entry per lamp.
            if (theme != null)
            {
                float drop = Mathf.Max(0.1f, config.wallHeight - config.lampHeight);
                PartKit.Cylinder(host, "Cord", new Vector3(0f, drop * 0.5f, 0f), 0.015f, drop,
                    MaterialKit.Matte(theme.metalDark), 6);
            }

            GameObject shade = PartKit.Frustum(host, "Shade", Vector3.zero, 0.36f, 0.1f, 0.26f,
                GreyboxMaterials.Shared(config.lampColor), 10);
            var renderer = shade.GetComponent<MeshRenderer>();
            fixtures.Add(renderer);

            var lightHost = new GameObject("Light");
            lightHost.transform.SetParent(host, false);
            lightHost.transform.localPosition = new Vector3(0f, -0.2f, 0f);

            var light = lightHost.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = config.lampColor;
            light.range = config.lampRange;
            light.intensity = 0f;

            // Shadows off: ten shadow-casting point lights in rooms full of boxes is a real cost, and the
            // greybox has nothing worth the shadow.
            light.shadows = LightShadows.None;
            lamps.Add(light);
        }

        // -------------------------------------------------------------------------------------------------
        // Outside: the road, the two paths down from it, the truck's lane, scenery, and the edge of the world.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// The street. One road along the north; a footpath down to the client zone's door and another to
        /// the yard's corner (the scheme's two paths); a lane east of the yard that the truck waits on and
        /// backs in from. Everything decorative is collider-free and stays off every route.
        ///
        /// The scene is open now - a player can walk out of the client zone onto the street - so a ring of
        /// invisible walls keeps everybody on the near side of the scenery.
        /// </summary>
        private static void BuildSurroundings(Transform root, DepotGreyboxConfig config, VisualTheme theme)
        {
            var world = new GameObject("Surroundings").transform;
            world.SetParent(root, false);

            float hx = config.warehouseSize.x * 0.5f;
            float hz = config.warehouseSize.y * 0.5f;
            float roadZ = hz + config.roadDistance;
            float roadHalf = config.roadWidth * 0.5f;
            float yardEast = hx + config.yardSize.x;
            float laneEnd = yardEast + config.truckStreetDistance + 4f;
            float westEdge = -hx - config.clientZoneSize.x - 14f;
            float eastEdge = laneEnd + 6f;
            float southEdge = -hz - config.staffRoomSize.y - 8f;
            float northEdge = roadZ + roadHalf + 8f;

            BuildBoundary(world, westEdge, eastEdge, southEdge, northEdge, config.wallHeight);

            // Ground must exist even without the visual theme, throughout the playable boundary.
            var ground = new GameObject("OutdoorGround").transform;
            ground.SetParent(world, false);
            ground.localPosition = new Vector3((westEdge + eastEdge) * 0.5f, -0.22f,
                (southEdge + northEdge) * 0.5f);
            ground.gameObject.AddComponent<BoxCollider>().size =
                new Vector3(eastEdge - westEdge, 0.2f, northEdge - southEdge);

            if (theme == null)
            {
                return;
            }

            Material asphalt = MaterialKit.Matte(theme.asphalt);
            Material paving = MaterialKit.Matte(theme.metal * 0.9f);

            // One big lawn under everything, sunk a little so floors and roads sit proud of it.
            float lawnX = (westEdge + eastEdge) * 0.5f;
            float lawnZ = (southEdge + northEdge) * 0.5f;
            PartKit.Box(world, "Lawn", new Vector3(lawnX, -0.22f, lawnZ),
                new Vector3(eastEdge - westEdge + 60f, 0.2f, northEdge - southEdge + 60f),
                MaterialKit.Matte(theme.grass * 0.96f));

            float roadLength = eastEdge - westEdge;
            GroundBox(world, "Road", new Vector3(lawnX, -0.15f, roadZ),
                new Vector3(roadLength, 0.3f, config.roadWidth), asphalt);
            for (float x = westEdge + 1.5f; x < eastEdge - 1f; x += 3f)
            {
                PartKit.Box(world, "Road_Dash", new Vector3(x, 0.006f, roadZ),
                    new Vector3(1.4f, 0.012f, 0.14f), MaterialKit.Matte(theme.label));
            }

            foreach (int s in new[] { -1, 1 })
            {
                GroundBox(world, "Kerb", new Vector3(lawnX, 0.03f, roadZ + s * (roadHalf + 0.12f)),
                    new Vector3(roadLength, 0.1f, 0.24f), MaterialKit.Matte(theme.metal * 1.05f));
            }

            // The footpath to the client zone's door, and the one to the yard's corner.
            float entranceX = CustomerStand(config, 0, 0).x;
            Path(world, "Path_Client", entranceX, hz, roadZ - roadHalf, config.entranceWidth + 0.6f, paving);
            float yardPath = Mathf.Clamp(config.yardFootpathWidth, 0f, config.yardSize.x);
            Path(world, "Path_Yard", yardEast - yardPath * 0.5f, hz, roadZ - roadHalf, yardPath, paving);

            // The truck's lane: east from the yard along the gates' line, then up to the road.
            float laneZ = config.gateCentreZ;
            GroundBox(world, "Lane", new Vector3((yardEast + laneEnd) * 0.5f, -0.15f, laneZ),
                new Vector3(laneEnd - yardEast, 0.3f, 4.2f), asphalt);
            GroundBox(world, "Lane_Turn", new Vector3(laneEnd - 2f, -0.15f, (laneZ - 2.1f + roadZ) * 0.5f),
                new Vector3(4f, 0.3f, roadZ - laneZ + 2.1f), asphalt);

            // Lamps along the road's near side, clear of both paths.
            for (int i = 0; i < 6; i++)
            {
                float x = westEdge + 6f + i * (roadLength - 12f) / 5f;
                if (Mathf.Abs(x - entranceX) < 2.5f || Mathf.Abs(x - (yardEast - yardPath * 0.5f)) < 2.5f
                    || Mathf.Abs(x - (laneEnd - 2f)) < 3f)
                {
                    x += 3.5f;
                }

                EnvironmentKit.Lamp(world, theme, new Vector3(x, 0f, roadZ - roadHalf - 1.2f));
            }

            // A hedge of trees beyond the road and down both sides, never on a path or the lane.
            for (int i = 0; i < 8; i++)
            {
                int seed = 400 + i;
                float x = westEdge + 4f + i * (roadLength - 8f) / 7f;
                float z = roadZ + roadHalf + 3f + EnvironmentKit.Hash01(seed, 1) * 3f;
                Tree(world, theme, new Vector3(x, 0f, z), seed);
            }

            for (int i = 0; i < 4; i++)
            {
                int seed = 420 + i;
                float z = southEdge + 3f + i * (roadZ - roadHalf - southEdge - 6f) / 3f;
                Tree(world, theme, new Vector3(westEdge + 3f + EnvironmentKit.Hash01(seed, 2) * 4f, 0f, z), seed);
                Tree(world, theme, new Vector3(eastEdge - 3f - EnvironmentKit.Hash01(seed, 3) * 2f, 0f,
                    Mathf.Min(z, laneZ - 4f - i * 2f)), seed + 50);
            }

            for (int i = 0; i < 5; i++)
            {
                int seed = 440 + i;
                float x = -config.staffRoomSize.x * 0.5f - 3f + i * (config.staffRoomSize.x + 6f) / 4f;
                EnvironmentKit.Bush(world, theme, new Vector3(x, 0f, southEdge + 2.5f), seed);
            }

            // The far backdrop, past everything functional.
            EnvironmentKit.Hill(world, theme, new Vector3(-30f, -0.8f, northEdge + 18f), 301);
            EnvironmentKit.Mountain(world, theme, new Vector3(-44f, 0f, northEdge + 32f), 302);
            EnvironmentKit.Mountain(world, theme, new Vector3(westEdge - 20f, 0f, -18f), 303);
            EnvironmentKit.Hill(world, theme, new Vector3(16f, -0.9f, northEdge + 22f), 304);
        }

        private static void Path(Transform parent, string name, float x, float fromZ, float toZ, float width, Material paving)
        {
            GroundBox(parent, name, new Vector3(x, -0.14f, (fromZ + toZ) * 0.5f),
                new Vector3(width, 0.3f, Mathf.Abs(toZ - fromZ)), paving);
        }

        private static void GroundBox(Transform parent, string name, Vector3 centre, Vector3 size, Material material)
        {
            GameObject ground = PartKit.Box(parent, name, centre, size, material);
            ground.AddComponent<BoxCollider>().size = size;
        }

        private static void Tree(Transform parent, VisualTheme theme, Vector3 at, int seed)
        {
            if (seed % 2 == 0)
            {
                EnvironmentKit.Fir(parent, theme, at, seed);
            }
            else
            {
                EnvironmentKit.Tree(parent, theme, at, seed);
            }
        }

        /// <summary>Four invisible walls around the playable ground. Colliders only, nothing drawn.</summary>
        private static void BuildBoundary(Transform parent, float west, float east, float south, float north, float height)
        {
            var edge = new GameObject("WorldEdge").transform;
            edge.SetParent(parent, false);

            void Side(string name, Vector3 centre, Vector3 size)
            {
                var side = new GameObject(name);
                side.transform.SetParent(edge, false);
                side.transform.localPosition = centre;
                side.AddComponent<BoxCollider>().size = size;
            }

            float midX = (west + east) * 0.5f;
            float midZ = (south + north) * 0.5f;
            Side("Edge_North", new Vector3(midX, height * 0.5f, north), new Vector3(east - west, height, 0.5f));
            Side("Edge_South", new Vector3(midX, height * 0.5f, south), new Vector3(east - west, height, 0.5f));
            Side("Edge_West", new Vector3(west, height * 0.5f, midZ), new Vector3(0.5f, height, north - south));
            Side("Edge_East", new Vector3(east, height * 0.5f, midZ), new Vector3(0.5f, height, north - south));
        }

        // -------------------------------------------------------------------------------------------------
        // Primitives.
        // -------------------------------------------------------------------------------------------------

        private static void BuildWallButton<T>(
            Transform root, string name, Vector3 position, float yaw, Vector3 size, Color color) where T : Component
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(root, false);
            box.transform.localPosition = position;
            box.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(color);
            box.AddComponent<T>();
        }

        /// <summary>A box collider on its own child, for decor a player must not walk through.</summary>
        private static void Solid(Transform piece, Vector3 centre, Vector3 size)
        {
            var solid = new GameObject("Solid");
            solid.transform.SetParent(piece, false);
            var box = solid.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
        }

        private static void BuildFloor(
            Transform root, string name, Vector3 centre, Vector2 size, Color color, DepotGreyboxConfig config)
        {
            CreateBox(root, name,
                new Vector3(centre.x, -config.wallThickness * 0.5f, centre.z),
                new Vector3(size.x, config.wallThickness, size.y), color);
        }

        /// <summary>
        /// A wall running along X at a fixed Z from one x to another, cut by any number of gaps given as
        /// world x intervals.
        /// </summary>
        private static void WallX(
            Transform root, string name, float z, float fromX, float toX, List<Vector2> gaps, float height,
            DepotGreyboxConfig config)
        {
            foreach (Vector2 segment in Segments(fromX, toX, gaps))
            {
                CreateBox(root, name,
                    new Vector3((segment.x + segment.y) * 0.5f, height * 0.5f, z),
                    new Vector3(segment.y - segment.x, height, config.wallThickness), config.wallColor);
            }
        }

        /// <summary>A wall running along Z at a fixed X, cut by gaps given as world z intervals.</summary>
        private static void WallZ(
            Transform root, string name, float x, float fromZ, float toZ, List<Vector2> gaps, float height,
            DepotGreyboxConfig config)
        {
            foreach (Vector2 segment in Segments(fromZ, toZ, gaps))
            {
                CreateBox(root, name,
                    new Vector3(x, height * 0.5f, (segment.x + segment.y) * 0.5f),
                    new Vector3(config.wallThickness, height, segment.y - segment.x), config.wallColor);
            }
        }

        /// <summary>The wall over a doorway in a wall along X: from the door's top to the ceiling.</summary>
        private static void LintelX(
            Transform root, string name, float z, float x, float width, float doorHeight, DepotGreyboxConfig config)
        {
            CreateBox(root, name, new Vector3(x, (doorHeight + config.wallHeight) * 0.5f, z),
                new Vector3(width, config.wallHeight - doorHeight, config.wallThickness), config.wallColor);
        }

        private static void LintelZ(
            Transform root, string name, float x, float z, float width, float doorHeight, DepotGreyboxConfig config)
        {
            CreateBox(root, name, new Vector3(x, (doorHeight + config.wallHeight) * 0.5f, z),
                new Vector3(config.wallThickness, config.wallHeight - doorHeight, width), config.wallColor);
        }

        /// <summary>Turns a wall's extent and its holes into the solid stretches between them.</summary>
        private static List<Vector2> Segments(float from, float to, List<Vector2> gaps)
        {
            var segments = new List<Vector2>();
            float cursor = from;

            if (gaps != null)
            {
                gaps.Sort((a, b) => a.x.CompareTo(b.x));
                foreach (Vector2 gap in gaps)
                {
                    float start = Mathf.Clamp(gap.x, cursor, to);
                    if (start > cursor)
                    {
                        segments.Add(new Vector2(cursor, start));
                    }

                    cursor = Mathf.Max(cursor, Mathf.Clamp(gap.y, cursor, to));
                }
            }

            if (cursor < to)
            {
                segments.Add(new Vector2(cursor, to));
            }

            return segments;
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
