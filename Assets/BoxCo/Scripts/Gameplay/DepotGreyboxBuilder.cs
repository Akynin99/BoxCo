using System.Collections.Generic;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Assembles the placeholder depot: a central rack hall with rooms hanging off its walls - the truck bay
    /// to the west, the customer room with the service windows to the north, and one isolator room per defect
    /// type to the south.
    ///
    /// The isolators are counted from the registered defects rather than written down as a number. A defect
    /// is already an asset; its room should be too, or the two would drift the first time one is added.
    ///
    /// Generated rather than authored while the floor plan is still settling. This whole file is meant to be
    /// deleted once the layout is worth building by hand.
    /// </summary>
    public static class DepotGreyboxBuilder
    {
        public static Transform Build(
            DepotGreyboxConfig config,
            BalanceConfig balance,
            IReadOnlyList<DestinationDefinition> destinations,
            IReadOnlyList<DefectDefinition> defects,
            Transform parent)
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

            float hallHalfX = config.hallSize.x * 0.5f;
            float hallHalfZ = config.hallSize.y * 0.5f;
            float half = config.doorWidth * 0.5f;

            int isolatorCount = defects?.Count ?? 0;
            List<float> isolatorCentres = IsolatorCentres(config, isolatorCount);

            BuildFloor(root, "Floor_Hall", Vector3.zero, config.hallSize, config.floorColor, config);

            // Hall walls, each carrying the doorways of whatever is attached beyond it.
            var northDoors = new List<Vector2> { new Vector2(-half, half) };
            var westDoors = new List<Vector2> { new Vector2(-half, half) };
            var southDoors = new List<Vector2>();
            foreach (float centre in isolatorCentres)
            {
                southDoors.Add(new Vector2(centre - half, centre + half));
            }

            BuildWallAlongX(root, "Wall_Hall_North", hallHalfZ, config.hallSize.x, northDoors, config);
            BuildWallAlongX(root, "Wall_Hall_South", -hallHalfZ, config.hallSize.x, southDoors, config);
            BuildWallAlongZ(root, "Wall_Hall_West", -hallHalfX, config.hallSize.y, westDoors, config);
            // The east doorway is where the mail car docks; its sliding door seals it whenever no car is
            // standing against it, so it is never a way out.
            var trainDoor = new List<Vector2>
            {
                new Vector2(-config.trainDoorWidth * 0.5f, config.trainDoorWidth * 0.5f)
            };

            BuildWallAlongZ(root, "Wall_Hall_East", hallHalfX, config.hallSize.y, trainDoor, config);

            BuildTruckBay(root, config, balance, hallHalfX);
            BuildCustomerRoom(root, config, balance, hallHalfZ);
            BuildIsolators(root, config, balance, defects, isolatorCentres, hallHalfZ);
            BuildRacks(root, config, balance, destinations);
            BuildTrainDock(root, config);

            return root;
        }

        /// <summary>
        /// The mail car and everything around it: the doorway's lintel and sliding door, the trackbed and
        /// rails it stands on, and the looping scenery outside its windows.
        ///
        /// The car is the crew's lobby, docked flush against the hall's east wall from the first frame. It
        /// is going to be replaced by an authored train; the seams are TrainBuilder.Build for the car itself
        /// and the scenery loop here, and nothing else knows what either looks like.
        /// </summary>
        private static void BuildTrainDock(Transform root, DepotGreyboxConfig config)
        {
            float wallX = config.hallSize.x * 0.5f;
            float doorHeight = config.trainDoorHeight;

            CreateBox(root, "TrainDoor_Lintel",
                new Vector3(wallX, (doorHeight + config.wallHeight) * 0.5f, 0f),
                new Vector3(config.wallThickness, config.wallHeight - doorHeight, config.trainDoorWidth),
                config.wallColor);

            GameObject door = GameObject.CreatePrimitive(PrimitiveType.Cube);
            door.name = "TrainDoor";
            door.transform.SetParent(root, false);
            door.transform.localPosition = new Vector3(wallX, doorHeight * 0.5f, 0f);
            door.transform.localScale =
                new Vector3(config.wallThickness * 0.6f, doorHeight, config.trainDoorWidth);
            door.GetComponent<MeshRenderer>().sharedMaterial =
                GreyboxMaterials.Shared(config.trainColor * 0.8f);

            Vector3 centre = TrainCentre(config);

            CreateBox(root, "Trackbed",
                new Vector3(centre.x, -0.06f, 0f),
                new Vector3(config.trainCarWidth + 3.5f, 0.12f, config.sceneryLength),
                config.floorColor * 0.75f);

            var railColor = new Color(0.16f, 0.16f, 0.17f);
            CreateBox(root, "Rail_West",
                new Vector3(centre.x - 0.8f, 0.06f, 0f),
                new Vector3(0.15f, 0.12f, config.sceneryLength), railColor);

            CreateBox(root, "Rail_East",
                new Vector3(centre.x + 0.8f, 0.06f, 0f),
                new Vector3(0.15f, 0.12f, config.sceneryLength), railColor);

            Transform train = TrainBuilder.Build(config, centre, root);

            // The far ground does not scroll - distant land appears still from a train anyway, and the
            // motion is carried entirely by the posts and buildings streaming past.
            float sceneryX = centre.x + config.trainCarWidth * 0.5f + config.sceneryDistance;
            CreateBox(root, "SceneryGround",
                new Vector3(sceneryX + 2f, -0.08f, 0f),
                new Vector3(12f, 0.12f, config.sceneryLength), config.floorColor * 0.6f);

            var sceneryRoot = new GameObject("TrainScenery").transform;
            sceneryRoot.SetParent(root, false);
            sceneryRoot.localPosition = new Vector3(sceneryX, 0f, 0f);

            // Deterministic variety from the index, never from Random: every machine builds the same strip,
            // so what one player sees out the window is what everybody sees.
            var segments = new List<Transform>();
            int count = Mathf.Max(1, Mathf.FloorToInt(config.sceneryLength / config.sceneryPostSpacing));
            for (int i = 0; i < count; i++)
            {
                float z = -config.sceneryLength * 0.5f + i * config.sceneryPostSpacing;
                GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.transform.SetParent(sceneryRoot, false);

                if (i % 5 == 2)
                {
                    piece.name = $"Scenery_Building_{i}";
                    float tall = 2.2f + (i % 3) * 0.7f;
                    piece.transform.localPosition = new Vector3(1.6f, tall * 0.5f, z);
                    piece.transform.localScale = new Vector3(2.6f, tall, 2f);
                }
                else
                {
                    piece.name = $"Scenery_Post_{i}";
                    float tall = 1.1f + (i % 4) * 0.25f;
                    piece.transform.localPosition = new Vector3(0f, tall * 0.5f, z);
                    piece.transform.localScale = new Vector3(0.22f, tall, 0.22f);
                }

                piece.GetComponent<MeshRenderer>().sharedMaterial =
                    GreyboxMaterials.Shared(config.wallColor * 0.85f);
                segments.Add(piece.transform);
            }

            train.gameObject.AddComponent<TrainRig>()
                .Configure(door.transform, config.trainDoorWidth, segments, config.sceneryLength);
        }

        /// <summary>Where the car stands: flush against the outer face of the hall's east wall.</summary>
        public static Vector3 TrainCentre(DepotGreyboxConfig config)
        {
            float x = config.hallSize.x * 0.5f + config.wallThickness * 0.5f
                      + config.trainPanelThickness + config.trainCarWidth * 0.5f;
            return new Vector3(x, 0f, 0f);
        }

        /// <summary>
        /// The volume that must be empty of players before the car may leave, doorway margin included, so
        /// nobody is standing in the door as it seals.
        /// </summary>
        public static Bounds TrainClearance(DepotGreyboxConfig config)
        {
            // Reaches only a step past the doorway into the hall, so someone standing in the door blocks
            // the departure but the crew spawn just inside the depot does not - a player idling there would
            // otherwise hold the car forever.
            Vector3 centre = TrainCentre(config);
            return new Bounds(
                new Vector3(centre.x + 0.35f, 0f, 0f),
                new Vector3(config.trainCarWidth + 1.8f, 100f, config.trainCarLength + 3f));
        }

        /// <summary>
        /// Where one player stands while waiting, and where they arrive on the depot floor.
        ///
        /// Both are computed from the same config the rooms were built from, and both spread sideways by
        /// index, so four people never arrive inside one another. Nothing about a position replicates - every
        /// machine works out the same answer from the same numbers.
        /// </summary>
        public static Vector3 WaitingStand(DepotGreyboxConfig config, int index)
        {
            Vector3 centre = TrainCentre(config);
            return new Vector3(centre.x, config.trainFloorHeight, Spread(config, index));
        }

        /// <summary>Where the crew lands in the hall when the shift starts. Clear of both rack rows.</summary>
        public static Vector3 CrewSpawn(DepotGreyboxConfig config, int index)
        {
            float x = config.hallSize.x * 0.5f - 1.8f;
            return new Vector3(x, 0f, Spread(config, index));
        }

        private static float Spread(DepotGreyboxConfig config, int index)
        {
            // Centred on zero and alternating out: 0, +1, -1, +2 ... so a crew of any size stays tidy.
            int step = (index + 1) / 2;
            float sign = index % 2 == 0 ? 1f : -1f;
            return step * sign * config.crewSpacing;
        }

        /// <summary>Where each isolator door sits along the hall's south wall, spread around the middle.</summary>
        private static List<float> IsolatorCentres(DepotGreyboxConfig config, int count)
        {
            var centres = new List<float>(count);
            if (count <= 0)
            {
                return centres;
            }

            float step = config.isolatorRoomSize.x + config.isolatorRoomGap;
            float first = -(count - 1) * step * 0.5f;
            for (int i = 0; i < count; i++)
            {
                centres.Add(first + i * step);
            }

            return centres;
        }

        private static void BuildTruckBay(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, float hallHalfX)
        {
            Vector2 size = config.truckBaySize;
            float centreX = -(hallHalfX + size.x * 0.5f);
            var centre = new Vector3(centreX, 0f, 0f);

            BuildFloor(root, "Floor_TruckBay", centre, size, config.dockFloorColor, config);

            float halfX = size.x * 0.5f;
            float halfZ = size.y * 0.5f;

            // The wall facing the hall is the hall's own, and it already has the doorway.
            BuildWallAlongX(root, "Wall_Bay_North", halfZ, size.x, new List<Vector2>(), config, centreX);
            BuildWallAlongX(root, "Wall_Bay_South", -halfZ, size.x, new List<Vector2>(), config, centreX);

            BuildDock(root, config, balance, centreX - halfX, size.y);
            BuildDispatchButton(root, config, new Vector3(centreX + 2.5f, 0f, halfZ));
        }

        /// <summary>
        /// The outer wall of the bay: a garage doorway cut to the truck, a window beside it, and the truck
        /// itself waiting out on the street.
        ///
        /// The doorway is sized from the truck rather than from a number of its own. That is what makes it
        /// impossible to walk outside: when the door is up, the open end of the bed fills the opening
        /// exactly, and the door only rises once the truck is nearly there. Nobody has to check anything.
        ///
        /// The window is the other half of the deal - the crew is allowed to watch the street, so the truck
        /// arriving is something they see rather than something the interface announces - and it is set high
        /// enough that a character controller cannot step through it.
        /// </summary>
        private static void BuildDock(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, float wallX, float wallLength)
        {
            float cell = balance.cellSize;
            float openingWidth = Mathf.Max(1, config.truckBedCells.y) * cell + config.truckPanelThickness * 2f;
            float openingHeight = config.truckBedHeight + Mathf.Max(1, config.truckBedHeadroomCells) * cell;
            float half = openingWidth * 0.5f;

            float windowHalf = config.dockWindowWidth * 0.5f;
            float windowTop = config.dockWindowSillHeight + config.dockWindowHeight;

            // Both holes are cut full height first, then filled back in above and below - the wall builder
            // knows about gaps, not about lintels.
            var gaps = new List<Vector2>
            {
                new Vector2(-half, half),
                new Vector2(config.dockWindowOffset - windowHalf, config.dockWindowOffset + windowHalf)
            };

            BuildWallAlongZ(root, "Wall_Bay_Outer", wallX, wallLength, gaps, config);

            CreateBox(root, "Dock_Lintel",
                new Vector3(wallX, (openingHeight + config.wallHeight) * 0.5f, 0f),
                new Vector3(config.wallThickness, config.wallHeight - openingHeight, openingWidth),
                config.wallColor);

            CreateBox(root, "Dock_Window_Sill",
                new Vector3(wallX, config.dockWindowSillHeight * 0.5f, config.dockWindowOffset),
                new Vector3(config.wallThickness, config.dockWindowSillHeight, config.dockWindowWidth),
                config.wallColor);

            CreateBox(root, "Dock_Window_Lintel",
                new Vector3(wallX, (windowTop + config.wallHeight) * 0.5f, config.dockWindowOffset),
                new Vector3(config.wallThickness, config.wallHeight - windowTop, config.dockWindowWidth),
                config.wallColor);

            // The door hangs in the opening and slides up out of sight behind the lintel.
            GameObject door = GameObject.CreatePrimitive(PrimitiveType.Cube);
            door.name = "Dock_Door";
            door.transform.SetParent(root, false);
            door.transform.localPosition = new Vector3(wallX, openingHeight * 0.5f, 0f);
            door.transform.localScale =
                new Vector3(config.wallThickness * 0.6f, openingHeight, openingWidth);
            door.GetComponent<MeshRenderer>().sharedMaterial =
                GreyboxMaterials.Shared(config.dispatchButtonColor * 0.7f);

            // Docked so that the open end of the bed meets the wall, and waiting well back from it.
            float truckWidth = Mathf.Max(1, config.truckBedCells.x) * cell;
            var dock = new Vector3(wallX - truckWidth * 0.5f, 0f, 0f);
            var street = dock + Vector3.left * config.truckStreetDistance;

            Transform truck = TruckBuilder.Build(config, balance, dock, root);
            truck.gameObject.AddComponent<TruckRig>()
                .Configure(door.transform, dock, street, openingHeight);
        }

        private static void BuildDispatchButton(Transform root, DepotGreyboxConfig config, Vector3 wallPoint)
        {
            Vector3 size = config.dispatchButtonSize;

            // Proud of the wall rather than flush with it, so the aim probe can find it from inside the bay.
            var position = new Vector3(
                wallPoint.x,
                config.dispatchButtonHeight,
                wallPoint.z - (config.wallThickness + size.z) * 0.5f);

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "DispatchButton";
            box.transform.SetParent(root, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(config.dispatchButtonColor);
            box.AddComponent<DispatchButton>();
        }

        private static void BuildCustomerRoom(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, float hallHalfZ)
        {
            Vector2 size = config.customerRoomSize;
            float centreZ = hallHalfZ + size.y * 0.5f;
            var centre = new Vector3(0f, 0f, centreZ);

            BuildFloor(root, "Floor_CustomerRoom", centre, size, config.customerFloorColor, config);

            float halfX = size.x * 0.5f;
            float halfZ = size.y * 0.5f;

            BuildWallAlongZ(root, "Wall_Customer_West", -halfX, size.y, new List<Vector2>(), config, 0f, centreZ);
            BuildWallAlongZ(root, "Wall_Customer_East", halfX, size.y, new List<Vector2>(), config, 0f, centreZ);

            // The far wall is the street side: service windows are holes in it, not doorways, so a customer
            // never walks in. The counter below and the lintel above are what make it a window.
            BuildServiceWindows(root, config, balance, centreZ + halfZ, size.x);
        }

        private static void BuildServiceWindows(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, float z, float width)
        {
            int count = Mathf.Max(1, config.serviceWindowCount);
            float halfWindow = config.serviceWindowWidth * 0.5f;
            float sill = Mathf.Max(0f, config.windowSillHeight);
            float top = Mathf.Min(config.wallHeight, sill + Mathf.Max(0f, config.windowOpeningHeight));

            var gaps = new List<Vector2>(count);
            for (int i = 0; i < count; i++)
            {
                float centre = WindowOffsetX(config, width, i);
                gaps.Add(new Vector2(centre - halfWindow, centre + halfWindow));

                CreateBox(root, $"Window_Apron_{i}",
                    new Vector3(centre, sill * 0.5f, z),
                    new Vector3(config.serviceWindowWidth, sill, config.wallThickness), config.wallColor);

                if (top < config.wallHeight)
                {
                    CreateBox(root, $"Window_Lintel_{i}",
                        new Vector3(centre, (top + config.wallHeight) * 0.5f, z),
                        new Vector3(config.serviceWindowWidth, config.wallHeight - top, config.wallThickness),
                        config.wallColor);
                }

                BuildServiceCounter(root, config, balance, i, centre, z, sill);
            }

            BuildWallAlongX(root, "Wall_Customer_Street", z, width, gaps, config);
        }

        /// <summary>
        /// The counter under one window: a storage surface reaching from the wall into the room.
        ///
        /// It is the same component as a shelf on purpose. A parcel changes hands in both directions here -
        /// out to a customer collecting one, in from a customer posting one - and both of those are already
        /// nothing more than placing and picking up.
        /// </summary>
        private static void BuildServiceCounter(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance,
            int index, float centreX, float wallZ, float sill)
        {
            float cell = balance.cellSize;
            int cellsWide = Mathf.Max(1, Mathf.RoundToInt(config.serviceWindowWidth / cell));
            int cellsDeep = Mathf.Max(1, config.serviceCounterDepthCells);
            int headroom = Mathf.Max(1, config.serviceCounterHeadroomCells);

            float counterWidth = cellsWide * cell;
            float counterDepth = cellsDeep * cell;

            // Reaches inwards from the street wall, so it is the players who can put things on it.
            var anchor = new GameObject($"Counter_{index}").transform;
            anchor.SetParent(root, false);
            anchor.localPosition = new Vector3(centreX - counterWidth * 0.5f, sill, wallZ - counterDepth);
            anchor.localRotation = Quaternion.identity;

            CreateBox(anchor, "Board",
                new Vector3(counterWidth * 0.5f, -config.rackShelfThickness * 0.5f, counterDepth * 0.5f),
                new Vector3(counterWidth, config.rackShelfThickness, counterDepth), config.rackColor);

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cellsWide, cellsDeep), headroom, cell, "прилавок");
            surface.AssignShelfId(SurfaceIds.ServiceWindow + index);
        }

        /// <summary>Offset of one window along the street wall. Shared so customers stand where the hole is.</summary>
        private static float WindowOffsetX(DepotGreyboxConfig config, float wallWidth, int index)
        {
            int count = Mathf.Max(1, config.serviceWindowCount);
            float step = wallWidth / (count + 1);
            return -wallWidth * 0.5f + step * (index + 1);
        }

        /// <summary>
        /// Where a customer stands to be served at a window, counted outwards from the street wall. Built
        /// from the same numbers as the window itself: a queue that lines up somewhere else is worse than no
        /// queue at all.
        /// </summary>
        public static Vector3 CustomerStand(DepotGreyboxConfig config, int windowIndex, int queueSlot)
        {
            float wallZ = config.hallSize.y * 0.5f + config.customerRoomSize.y;
            float x = WindowOffsetX(config, config.customerRoomSize.x, windowIndex);
            float z = wallZ + config.customerStandOffset + queueSlot * config.customerQueueSpacing;
            return new Vector3(x, 0f, z);
        }

        private static void BuildIsolators(
            Transform root,
            DepotGreyboxConfig config,
            BalanceConfig balance,
            IReadOnlyList<DefectDefinition> defects,
            List<float> centres,
            float hallHalfZ)
        {
            if (defects == null)
            {
                return;
            }

            Vector2 size = config.isolatorRoomSize;
            float centreZ = -(hallHalfZ + size.y * 0.5f);
            float halfX = size.x * 0.5f;
            float halfZ = size.y * 0.5f;

            for (int i = 0; i < centres.Count && i < defects.Count; i++)
            {
                DefectDefinition defect = defects[i];
                string label = defect != null ? defect.Id : $"unknown_{i}";
                float centreX = centres[i];

                BuildFloor(root, $"Floor_Isolator_{label}", new Vector3(centreX, 0f, centreZ), size,
                    config.isolatorFloorColor, config);

                BuildWallAlongX(root, $"Wall_Isolator_{label}_Far", centreZ - halfZ, size.x,
                    new List<Vector2>(), config, centreX);
                BuildWallAlongZ(root, $"Wall_Isolator_{label}_West", centreX - halfX, size.y,
                    new List<Vector2>(), config, 0f, centreZ);
                BuildWallAlongZ(root, $"Wall_Isolator_{label}_East", centreX + halfX, size.y,
                    new List<Vector2>(), config, 0f, centreZ);

                BuildIsolatorPen(root, config, balance, i, defect, new Vector3(centreX, 0f, centreZ));
            }
        }

        /// <summary>
        /// The pen one kind of broken cargo has to end up standing on, and the sign that says which kind.
        ///
        /// The sign matters as much as the pen. A player can hear that something is ticking long before they
        /// know which door to carry it through, and a room that does not say what it is for turns a hearing
        /// test into a memory test.
        /// </summary>
        private static void BuildIsolatorPen(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance,
            int defectIndex, DefectDefinition defect, Vector3 centre)
        {
            float cell = balance.cellSize;
            int cellsWide = Mathf.Max(1, config.isolatorPenCells.x);
            int cellsDeep = Mathf.Max(1, config.isolatorPenCells.y);
            float width = cellsWide * cell;
            float depth = cellsDeep * cell;

            var anchor = new GameObject($"Pen_{defectIndex}").transform;
            anchor.SetParent(root, false);
            anchor.localPosition = new Vector3(
                centre.x - width * 0.5f, config.isolatorPenHeight, centre.z - depth * 0.5f);
            anchor.localRotation = Quaternion.identity;

            CreateBox(anchor, "Board",
                new Vector3(width * 0.5f, -config.isolatorPenHeight * 0.5f, depth * 0.5f),
                new Vector3(width, config.isolatorPenHeight, depth), config.isolatorPenColor);

            // On the far wall, facing whoever comes through the door.
            CreateBox(root, $"Sign_Isolator_{defectIndex}",
                new Vector3(centre.x, config.wallHeight * 0.6f, centre.z - config.isolatorRoomSize.y * 0.5f + 0.25f),
                new Vector3(config.isolatorRoomSize.x * 0.6f, config.rackSignHeight * 3f, 0.12f),
                defect != null ? config.isolatorFloorColor * 1.6f : config.wallColor);

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cellsWide, cellsDeep), Mathf.Max(1, config.isolatorPenHeadroomCells),
                cell, defect != null ? $"поддон: {defect.DisplayName}" : "поддон");
            surface.AssignShelfId(SurfaceIds.Isolator + defectIndex);

            anchor.gameObject.AddComponent<Isolator>().Configure(defectIndex);
        }

        private static void BuildRacks(
            Transform root,
            DepotGreyboxConfig config,
            BalanceConfig balance,
            IReadOnlyList<DestinationDefinition> destinations)
        {
            if (destinations == null)
            {
                return;
            }

            int inbound = 0;
            int outbound = 0;
            foreach (DestinationDefinition destination in destinations)
            {
                if (destination == null)
                {
                    continue;
                }

                if (destination.IsLocal)
                {
                    inbound++;
                }
                else
                {
                    outbound++;
                }
            }

            // Two rows facing each other: parcels waiting for a customer on one side, parcels waiting for a
            // truck on the other. Rack ids stay tied to the destination's position in the registry rather
            // than to its position in a row, so moving the rows around cannot renumber a shelf.
            int placedInbound = 0;
            int placedOutbound = 0;
            for (int i = 0; i < destinations.Count; i++)
            {
                DestinationDefinition destination = destinations[i];
                if (destination == null)
                {
                    continue;
                }

                bool local = destination.IsLocal;
                int count = local ? inbound : outbound;
                int position = local ? placedInbound++ : placedOutbound++;

                float x = -(count - 1) * config.rackSpacing * 0.5f + position * config.rackSpacing;
                float z = local ? config.inboundRackRowZ : config.outboundRackRowZ;
                RackBuilder.Build(config, balance, destination, i, new Vector3(x, 0f, z), root);
            }
        }

        private static void BuildFloor(
            Transform root, string name, Vector3 centre, Vector2 size, Color color, DepotGreyboxConfig config)
        {
            CreateBox(root, name,
                new Vector3(centre.x, -config.wallThickness * 0.5f, centre.z),
                new Vector3(size.x, config.wallThickness, size.y), color);
        }

        /// <summary>
        /// A wall running along X at a fixed Z, cut by any number of gaps. Gaps are given as intervals in the
        /// wall's own coordinates, which is what lets one hall wall carry four isolator doorways without the
        /// caller doing arithmetic.
        /// </summary>
        private static void BuildWallAlongX(
            Transform root, string name, float z, float length, List<Vector2> gaps,
            DepotGreyboxConfig config, float offsetX = 0f)
        {
            foreach (Vector2 segment in Segments(length, gaps))
            {
                float centre = (segment.x + segment.y) * 0.5f;
                CreateBox(root, name,
                    new Vector3(offsetX + centre, config.wallHeight * 0.5f, z),
                    new Vector3(segment.y - segment.x, config.wallHeight, config.wallThickness),
                    config.wallColor);
            }
        }

        private static void BuildWallAlongZ(
            Transform root, string name, float x, float length, List<Vector2> gaps,
            DepotGreyboxConfig config, float unusedX = 0f, float offsetZ = 0f)
        {
            foreach (Vector2 segment in Segments(length, gaps))
            {
                float centre = (segment.x + segment.y) * 0.5f;
                CreateBox(root, name,
                    new Vector3(x, config.wallHeight * 0.5f, offsetZ + centre),
                    new Vector3(config.wallThickness, config.wallHeight, segment.y - segment.x),
                    config.wallColor);
            }
        }

        /// <summary>Turns a wall length and its holes into the solid stretches between them.</summary>
        private static List<Vector2> Segments(float length, List<Vector2> gaps)
        {
            var segments = new List<Vector2>();
            float cursor = -length * 0.5f;
            float end = length * 0.5f;

            if (gaps != null)
            {
                gaps.Sort((a, b) => a.x.CompareTo(b.x));
                foreach (Vector2 gap in gaps)
                {
                    float from = Mathf.Clamp(gap.x, cursor, end);
                    if (from > cursor)
                    {
                        segments.Add(new Vector2(cursor, from));
                    }

                    cursor = Mathf.Max(cursor, Mathf.Clamp(gap.y, cursor, end));
                }
            }

            if (cursor < end)
            {
                segments.Add(new Vector2(cursor, end));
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
