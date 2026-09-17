using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Assembles the placeholder depot: a central rack hall with rooms hanging off its walls - the truck bay
    /// (and the pallet spots) to the west, the customer room with the service windows to the north, and the
    /// mail car docked to the east.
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

            float hallHalfX = config.hallSize.x * 0.5f;
            float hallHalfZ = config.hallSize.y * 0.5f;
            float half = config.doorWidth * 0.5f;

            BuildFloor(root, "Floor_Hall", Vector3.zero, config.hallSize, config.floorColor, config);

            // Hall walls, each carrying the doorways of whatever is attached beyond it.
            var northDoors = new List<Vector2> { new Vector2(-half, half) };
            var westDoors = new List<Vector2> { new Vector2(-half, half) };

            BuildWallAlongX(root, "Wall_Hall_North", hallHalfZ, config.hallSize.x, northDoors, config);
            BuildWallAlongX(root, "Wall_Hall_South", -hallHalfZ, config.hallSize.x, new List<Vector2>(), config);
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
            FittingRoomBuilder.Build(root, config, balance);
            BuildRacks(root, config, balance);
            BuildFridge(root, config, balance, hallHalfZ);
            BuildPackingBench(root, config, balance, hallHalfZ);
            VisualTheme toolTheme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;
            if (toolTheme != null)
            {
                ToolRackBuilder.Build(root, config, toolTheme,
                    new Vector3(config.mopBracketOffset.x, 0f, -hallHalfZ + config.mopBracketOffset.y));

                ToolRackBuilder.BuildBaseDesk(root, config, balance, toolTheme,
                    new Vector3(-hallHalfX + config.baseDeskOffset.x, 0f, config.baseDeskOffset.y));

                float bayCentreX = -(config.hallSize.x * 0.5f + config.truckBaySize.x * 0.5f);
                ToolRackBuilder.BuildJack(root, config, toolTheme,
                    new Vector3(bayCentreX + config.jackHomeOffset.x, 0f, config.jackHomeOffset.y));

                RubbishBinBuilder.Build(root, config, toolTheme,
                    new Vector3(bayCentreX + config.rubbishBinOffset.x, 0f, config.rubbishBinOffset.y));
            }

            IntakeBuilder.Build(root, config, balance,
                new Vector3(-hallHalfX + config.intakeOffset.x, 0f, config.intakeOffset.y));
            BuildTrainDock(root, config);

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

            BuildDaylight(root, config, hallHalfX, hallHalfZ);
            BuildFloorMarkings(root, config, balance);
            BuildCeilings(root, config);
            BuildSurroundings(root, config);

            return root;
        }

        /// <summary>
        /// The world on the depot's other two window sides: the customers' street to the north and the
        /// lorry's road to the west, each with ground under it - people and vehicles were walking on air
        /// before this - and hedged with seeded scenery.
        ///
        /// The functional strips stay empty on purpose. Everything decorative is collider-free anyway,
        /// but nothing at all is placed where customers queue or where the lorry drives: scenery frames a
        /// route, it never stands in one.
        /// </summary>
        private static void BuildSurroundings(Transform root, DepotGreyboxConfig config)
        {
            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            if (theme == null)
            {
                return;
            }

            var world = new GameObject("Surroundings").transform;
            world.SetParent(root, false);

            float hallHalfX = config.hallSize.x * 0.5f;
            float hallHalfZ = config.hallSize.y * 0.5f;

            // One big lawn under everything, sunk a little so the depot floors, the roads and the eastern
            // railway ground all sit proud of it rather than z-fighting with it.
            PartKit.Box(world, "Lawn", new Vector3(-6f, -0.22f, 0f),
                new Vector3(130f, 0.2f, 120f), MaterialKit.Matte(theme.grass * 0.96f));

            BuildTruckRoad(world, config, theme, hallHalfX);
            BuildCustomerStreet(world, config, theme, hallHalfZ);

            // The far backdrop for both directions, past everything functional.
            EnvironmentKit.Hill(world, theme, new Vector3(-30f, -0.8f, 26f), 301);
            EnvironmentKit.Mountain(world, theme, new Vector3(-44f, 0f, 40f), 302);
            EnvironmentKit.Mountain(world, theme, new Vector3(-52f, 0f, -18f), 303);
            EnvironmentKit.Hill(world, theme, new Vector3(10f, -0.9f, 34f), 304);
        }

        /// <summary>The road west: asphalt the lorry's whole run, a dashed centre line, verges dressed.</summary>
        private static void BuildTruckRoad(
            Transform world, DepotGreyboxConfig config, VisualTheme theme, float hallHalfX)
        {
            float wallX = -(hallHalfX + config.truckBaySize.x);
            float cell = 0.25f;
            float roadWidth = config.truckBedCells.y * cell + 4f;
            float roadLength = config.truckStreetDistance + 14f;
            float centreX = wallX - roadLength * 0.5f;

            // Top face exactly at y = 0, like the depot floors, so the wheels the truck stands on and the
            // hazard paint inside all meet one ground plane.
            PartKit.Box(world, "Road", new Vector3(centreX, -0.15f, 0f),
                new Vector3(roadLength, 0.3f, roadWidth), MaterialKit.Matte(theme.asphalt));

            for (int i = 0; i < Mathf.FloorToInt(roadLength / 2.4f); i++)
            {
                PartKit.Box(world, "Road_Dash",
                    new Vector3(wallX - 1.6f - i * 2.4f, 0.006f, 0f),
                    new Vector3(1.1f, 0.012f, 0.14f), MaterialKit.Matte(theme.paintYellow));
            }

            // Verges: lamps on the depot side, trees and stones on the far one, all clear of the tarmac.
            float north = roadWidth * 0.5f + 1.2f;
            for (int i = 0; i < 4; i++)
            {
                float x = wallX - 4f - i * 8f;
                EnvironmentKit.Lamp(world, theme, new Vector3(x, 0f, north));
                int seed = 310 + i;

                float south = -(roadWidth * 0.5f + 1.5f + EnvironmentKit.Hash01(seed, 1) * 3f);
                if (i % 2 == 0)
                {
                    EnvironmentKit.Fir(world, theme, new Vector3(x - 2f, 0f, south), seed);
                }
                else
                {
                    EnvironmentKit.Tree(world, theme, new Vector3(x - 2f, 0f, south), seed);
                }

                EnvironmentKit.Bush(world, theme, new Vector3(x + 2.5f, 0f, south + 1f), seed + 40);
            }

            EnvironmentKit.Boulder(world, theme, new Vector3(wallX - 20f, 0f, north + 2f), 351);
            EnvironmentKit.Fence(world, theme, new Vector3(wallX - 11f, 0f, north + 3.4f), 10f, 352)
                .localRotation = Quaternion.Euler(0f, 90f, 0f);
        }

        /// <summary>
        /// The street north: a paved forecourt reaching past the end of the queue, a pavement edge, and
        /// a hedge of scenery beyond it that frames the walk without ever standing in it.
        /// </summary>
        private static void BuildCustomerStreet(
            Transform world, DepotGreyboxConfig config, VisualTheme theme, float hallHalfZ)
        {
            float wallZ = hallHalfZ + config.customerRoomSize.y;
            float queueReach = config.customerStandOffset + 4 * config.customerQueueSpacing;
            float depth = queueReach + config.customerApproachDistance + 2f;
            float width = config.customerRoomSize.x + 8f;

            PartKit.Box(world, "Forecourt", new Vector3(0f, -0.15f, wallZ + depth * 0.5f),
                new Vector3(width, 0.3f, depth), MaterialKit.Matte(theme.asphalt));

            // A kerb line where the paving meets the lawn - the one detail that makes it a street.
            PartKit.Box(world, "Kerb", new Vector3(0f, 0.03f, wallZ + depth),
                new Vector3(width, 0.1f, 0.24f), MaterialKit.Matte(theme.metal * 1.05f));

            foreach (int s in new[] { -1, 1 })
            {
                EnvironmentKit.Lamp(world, theme,
                    new Vector3(s * (width * 0.5f - 1.2f), 0f, wallZ + 2.5f));

                // The green sides of the forecourt, outside the walk-in corridor.
                for (int i = 0; i < 3; i++)
                {
                    int seed = 370 + i * 3 + (s + 1);
                    float x = s * (width * 0.5f + 2.5f + EnvironmentKit.Hash01(seed, 1) * 2f);
                    float z = wallZ + 2f + i * (depth * 0.35f);

                    if (i == 1)
                    {
                        EnvironmentKit.Tree(world, theme, new Vector3(x, 0f, z), seed);
                    }
                    else
                    {
                        EnvironmentKit.Bush(world, theme, new Vector3(x, 0f, z), seed);
                    }
                }
            }

            // Beyond the kerb: a fence with trees behind it, where the town would carry on.
            float beyond = wallZ + depth + 1.6f;
            EnvironmentKit.Fence(world, theme, new Vector3(-width * 0.28f, 0f, beyond), 9f, 381)
                .localRotation = Quaternion.Euler(0f, 90f, 0f);
            EnvironmentKit.Fence(world, theme, new Vector3(width * 0.28f, 0f, beyond), 9f, 382)
                .localRotation = Quaternion.Euler(0f, 90f, 0f);

            for (int i = 0; i < 5; i++)
            {
                int seed = 390 + i;
                float x = -width * 0.45f + i * (width * 0.22f);
                float z = beyond + 2.5f + EnvironmentKit.Hash01(seed, 2) * 3f;

                if (i % 2 == 0)
                {
                    EnvironmentKit.Fir(world, theme, new Vector3(x, 0f, z), seed);
                }
                else
                {
                    EnvironmentKit.Tree(world, theme, new Vector3(x, 0f, z), seed);
                }
            }

            EnvironmentKit.Pole(world, theme, new Vector3(width * 0.42f, 0f, beyond + 1f), 399);
        }

        /// <summary>
        /// Roofs over the hall, the bay and the customer room, with one glazed skylight over the hall's
        /// central aisle. The skylight is the room's only real sun: the day still reads indoors because
        /// a patch of it moves across the floor, while everything else lives by the lamps - which is
        /// what finally makes evening in here look like evening.
        /// </summary>
        private static void BuildCeilings(Transform root, DepotGreyboxConfig config)
        {
            float y = config.wallHeight;
            float thick = config.wallThickness;

            // The bay and the customer room are plain slabs.
            float bayCentreX = -(config.hallSize.x * 0.5f + config.truckBaySize.x * 0.5f);
            CreateBox(root, "Ceiling_Bay",
                new Vector3(bayCentreX, y + thick * 0.5f, 0f),
                new Vector3(config.truckBaySize.x, thick, config.truckBaySize.y), config.ceilingColor);

            float customerCentreZ = config.hallSize.y * 0.5f + config.customerRoomSize.y * 0.5f;
            CreateBox(root, "Ceiling_Customer",
                new Vector3(0f, y + thick * 0.5f, customerCentreZ),
                new Vector3(config.customerRoomSize.x, thick, config.customerRoomSize.y), config.ceilingColor);

            // The hall's roof is four slabs around the opening.
            float hw = config.hallSize.x * 0.5f;
            float hd = config.hallSize.y * 0.5f;
            float sx = config.skylightSize.x * 0.5f;
            float sz = config.skylightSize.y * 0.5f;
            float ox = Mathf.Clamp(config.skylightOffset.x, -hw + sx + 0.5f, hw - sx - 0.5f);
            float oz = Mathf.Clamp(config.skylightOffset.y, -hd + sz + 0.5f, hd - sz - 0.5f);

            CreateBox(root, "Ceiling_Hall_W",
                new Vector3((-hw + (ox - sx)) * 0.5f, y + thick * 0.5f, 0f),
                new Vector3(ox - sx + hw, thick, config.hallSize.y), config.ceilingColor);

            CreateBox(root, "Ceiling_Hall_E",
                new Vector3((hw + (ox + sx)) * 0.5f, y + thick * 0.5f, 0f),
                new Vector3(hw - (ox + sx), thick, config.hallSize.y), config.ceilingColor);

            CreateBox(root, "Ceiling_Hall_N",
                new Vector3(ox, y + thick * 0.5f, (hd + (oz + sz)) * 0.5f),
                new Vector3(config.skylightSize.x, thick, hd - (oz + sz)), config.ceilingColor);

            CreateBox(root, "Ceiling_Hall_S",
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
        /// Paint on the concrete: a zone-coloured strip in front of every rack, and hazard stripes at
        /// the garage doorway and around the utiliser. Paint is how a real depot tells its floor what it
        /// is for, and it makes the zones legible before a single box is shelved.
        /// </summary>
        private static void BuildFloorMarkings(Transform root, DepotGreyboxConfig config, BalanceConfig balance)
        {
            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            if (theme == null)
            {
                return;
            }

            var paint = new GameObject("FloorPaint").transform;
            paint.SetParent(root, false);

            // One strip per zone, on the aisle side of its rack, in the rack's own sign colour.
            int zones = config.rackZones != null ? config.rackZones.Length : 0;
            int southCount = (zones + 1) / 2;
            int northCount = zones / 2;
            float width = Mathf.Max(1, config.shelfCellsWide) * balance.cellSize;

            for (int zone = 0; zone < zones; zone++)
            {
                bool south = zone % 2 == 0;
                int count = south ? southCount : northCount;
                int position = zone / 2;

                float x = -(count - 1) * config.rackSpacing * 0.5f + position * config.rackSpacing;
                float z = (south ? config.rackRowSouthZ : config.rackRowNorthZ) + (south ? 0.9f : -0.9f);

                PartKit.Box(paint, $"Zone_{zone}", new Vector3(x, 0.006f, z),
                    new Vector3(width, 0.012f, 0.24f), MaterialKit.Matte(config.ZoneColor(zone)));
            }

            // Hazard stripes across the bay doorway - the one place a vehicle drives through people.
            float doorwayX = -config.hallSize.x * 0.5f;
            BuildHazardStrip(paint, theme, new Vector3(doorwayX, 0.006f, 0f), config.doorWidth + 1f, true);

            float bayCentreX = -(config.hallSize.x * 0.5f + config.truckBaySize.x * 0.5f);
            BuildHazardStrip(paint, theme,
                new Vector3(bayCentreX - 2.5f, 0.006f, -config.truckBaySize.y * 0.5f + 2.6f),
                config.utiliserSize.x + 1f, false);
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
        /// The depot's own lamps, and the rig that turns them up as the day goes down.
        ///
        /// Under a roof whose one skylight is the only real sun, the lamps are most of what the crew works
        /// by. They hang where a warehouse hangs them - down the middle of the hall, over the bay and over
        /// the service window - on cords that reach the actual ceiling.
        /// </summary>
        private static void BuildDaylight(
            Transform root, DepotGreyboxConfig config, float hallHalfX, float hallHalfZ)
        {
            var lampRoot = new GameObject("Lamps").transform;
            lampRoot.SetParent(root, false);

            var lamps = new List<Light>();
            var fixtures = new List<Renderer>();

            // Two rows down the hall, straddling the racks rather than sitting inside them.
            for (int i = 0; i < 3; i++)
            {
                float x = -hallHalfX * 0.55f + i * hallHalfX * 0.55f;
                AddLamp(lampRoot, config, new Vector3(x, config.lampHeight, hallHalfZ * 0.5f), lamps, fixtures);
                AddLamp(lampRoot, config, new Vector3(x, config.lampHeight, -hallHalfZ * 0.5f), lamps, fixtures);
            }

            // The bay, where the pallets stand and the evening's loading happens.
            float bayCentreX = -(hallHalfX + config.truckBaySize.x * 0.5f);
            AddLamp(lampRoot, config, new Vector3(bayCentreX, config.lampHeight, 2.5f), lamps, fixtures);
            AddLamp(lampRoot, config, new Vector3(bayCentreX, config.lampHeight, -2.5f), lamps, fixtures);

            // Over the counter, which is the one place a player has to read small print.
            float customerZ = hallHalfZ + config.customerRoomSize.y * 0.5f;
            AddLamp(lampRoot, config, new Vector3(0f, config.lampHeight, customerZ), lamps, fixtures);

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

            // Shadows off: seven shadow-casting point lights in a room full of boxes is a real cost, and
            // the greybox has nothing worth the shadow.
            light.shadows = LightShadows.None;
            lamps.Add(light);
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

            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            if (theme != null)
            {
                Transform rails = EnvironmentKit.Rails(root, theme, config.sceneryLength, 1.6f);
                rails.localPosition = new Vector3(centre.x, 0f, 0f);
            }

            Transform train = TrainBuilder.Build(config, centre, root);

            // The far ground does not scroll - distant land appears still from a train anyway, and the
            // motion is carried entirely by the scenery layers streaming past over it.
            float sceneryX = centre.x + config.trainCarWidth * 0.5f + config.sceneryDistance;
            CreateBox(root, "SceneryGround",
                new Vector3(sceneryX + 16f, -0.08f, 0f),
                new Vector3(44f, 0.12f, config.sceneryLength),
                theme != null ? theme.grass * 0.9f : config.floorColor * 0.6f);

            var layers = new List<ScrollLayer>();
            if (theme != null)
            {
                layers.Add(BuildSceneryLayer(root, theme, sceneryX, 0, config.sceneryLength, 1f));
                layers.Add(BuildSceneryLayer(root, theme, sceneryX + 9f, 1, config.sceneryLength, 0.45f));
                layers.Add(BuildSceneryLayer(root, theme, sceneryX + 26f, 2, config.sceneryLength, 0.12f));
            }

            train.gameObject.AddComponent<TrainRig>()
                .Configure(door.transform, config.trainDoorWidth, layers);
        }

        /// <summary>
        /// One band of the journey. Depth picks the cast: the near band gets poles, fences, bushes and
        /// boulders flicking past; the middle a forest and soft hills; the far one mountains. Everything
        /// is seeded by its slot index, so every machine grows the same landscape - and the pieces are
        /// the very transforms the rig wraps back ahead of the ride, so a finite strip reads as a long
        /// journey.
        /// </summary>
        private static ScrollLayer BuildSceneryLayer(
            Transform root, VisualTheme theme, float x, int depth, float length, float speedFactor)
        {
            var layerRoot = new GameObject($"Scenery_{depth}").transform;
            layerRoot.SetParent(root, false);
            layerRoot.localPosition = new Vector3(x, 0f, 0f);

            var segments = new List<Transform>();
            float spacing = depth == 0 ? 6f : depth == 1 ? 9f : 24f;
            int count = Mathf.Max(1, Mathf.FloorToInt(length / spacing));

            for (int i = 0; i < count; i++)
            {
                float z = -length * 0.5f + (i + 0.5f) * spacing;
                int seed = depth * 1000 + i;
                float drift = (EnvironmentKit.Hash01(seed, 90) - 0.5f) * spacing * 0.5f;
                var at = new Vector3((EnvironmentKit.Hash01(seed, 91) - 0.5f) * 3f, 0f, z + drift);

                Transform piece;
                switch (depth)
                {
                    case 0:
                        float roll = EnvironmentKit.Hash01(seed, 92);
                        if (i % 3 == 0)
                        {
                            piece = EnvironmentKit.Pole(layerRoot, theme, at, seed);
                        }
                        else if (roll < 0.4f)
                        {
                            piece = EnvironmentKit.Bush(layerRoot, theme, at, seed);
                        }
                        else if (roll < 0.7f)
                        {
                            piece = EnvironmentKit.Boulder(layerRoot, theme, at, seed);
                        }
                        else
                        {
                            piece = EnvironmentKit.Fence(layerRoot, theme, at, spacing * 0.8f, seed);
                        }

                        break;

                    case 1:
                        piece = EnvironmentKit.Hash01(seed, 93) < 0.6f
                            ? EnvironmentKit.Fir(layerRoot, theme, at, seed)
                            : EnvironmentKit.Tree(layerRoot, theme, at, seed);

                        if (i % 4 == 1)
                        {
                            EnvironmentKit.Hill(layerRoot, theme,
                                at + new Vector3(6f, -0.5f, 0f), seed + 500).SetParent(piece, true);
                        }

                        break;

                    default:
                        piece = EnvironmentKit.Mountain(layerRoot, theme, at + new Vector3(6f, 0f, 0f), seed);
                        break;
                }

                segments.Add(piece);
            }

            return new ScrollLayer(segments, length, speedFactor);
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
            // West of the pallet spots and clear of the lorry's run to the dock: the bay is crowded,
            // and a chute standing inside a pallet would be a chute nobody can reach.
            BuildUtiliser(root, config, new Vector3(centreX - 2.5f, 0f, -halfZ + 1.5f));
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

        /// <summary>
        /// The fridge: the only place cold cargo survives the night.
        ///
        /// Built like a rack because it is one - the same shelves and the same grid - with two flags on
        /// its surfaces. That is the whole of the cold chain: a shelf that keeps, and a stripe on a lid
        /// that says which boxes need one.
        /// </summary>
        private static void BuildFridge(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, float hallHalfZ)
        {
            float cell = balance.cellSize;
            int shelves = Mathf.Max(1, config.fridgeShelfCount);
            int cellsWide = Mathf.Max(1, config.fridgeCells.x);
            int cellsDeep = Mathf.Max(1, config.fridgeCells.y);
            int headroom = Mathf.Max(1, config.shelfHeadroomCells);

            float width = cellsWide * cell;
            float depth = cellsDeep * cell;
            float spacing = headroom * cell + config.rackShelfThickness;
            float topShelfY = config.rackFirstShelfHeight + (shelves - 1) * spacing;
            float bodyHeight = topShelfY + spacing;

            var body = new GameObject("Fridge").transform;
            body.SetParent(root, false);
            body.localPosition = new Vector3(config.fridgeOffsetX, 0f, hallHalfZ - depth * 0.5f - 0.4f);

            // A back and two sides, so it reads as a cabinet rather than as a blue rack.
            CreateBox(body, "Back",
                new Vector3(0f, bodyHeight * 0.5f, depth * 0.5f),
                new Vector3(width + 0.12f, bodyHeight, 0.1f), config.fridgeColor);

            CreateBox(body, "Side_Left",
                new Vector3(-(width + 0.1f) * 0.5f, bodyHeight * 0.5f, 0f),
                new Vector3(0.1f, bodyHeight, depth + 0.1f), config.fridgeColor);

            CreateBox(body, "Side_Right",
                new Vector3((width + 0.1f) * 0.5f, bodyHeight * 0.5f, 0f),
                new Vector3(0.1f, bodyHeight, depth + 0.1f), config.fridgeColor);

            CreateBox(body, "Top",
                new Vector3(0f, bodyHeight + 0.05f, 0f),
                new Vector3(width + 0.12f, 0.1f, depth + 0.1f), config.fridgeColor * 1.15f);

            for (int shelf = 0; shelf < shelves; shelf++)
            {
                float shelfY = config.rackFirstShelfHeight + shelf * spacing;

                var anchor = new GameObject($"Shelf_{shelf}").transform;
                anchor.SetParent(body, false);
                anchor.localPosition = new Vector3(
                    -width * 0.5f, shelfY + config.rackShelfThickness * 0.5f, -depth * 0.5f);
                anchor.localRotation = Quaternion.identity;

                CreateBox(anchor, "Board",
                    new Vector3(width * 0.5f, -config.rackShelfThickness * 0.5f, depth * 0.5f),
                    new Vector3(width, config.rackShelfThickness, depth), config.fridgeColor * 0.85f);

                var surface = anchor.gameObject.AddComponent<StorageSurface>();
                surface.Configure(new Vector2Int(cellsWide, cellsDeep), headroom, cell, "холодильник");
                surface.AssignShelfId(SurfaceIds.Fridge + shelf);
                surface.KeepsCold = true;
            }
        }

        /// <summary>
        /// The packing bench, and the day's kits laid out on the shelf under it.
        ///
        /// The kits are objects rather than a counter in the corner of the screen, because "two repairs
        /// left" ought to be something the crew can see from across the hall and argue about.
        /// </summary>
        private static void BuildPackingBench(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, float hallHalfZ)
        {
            float cell = balance.cellSize;
            int cellsWide = Mathf.Max(1, config.benchCells.x);
            int cellsDeep = Mathf.Max(1, config.benchCells.y);
            float width = cellsWide * cell;
            float depth = cellsDeep * cell;

            var bench = new GameObject("PackingBench").transform;
            bench.SetParent(root, false);
            bench.localPosition = new Vector3(config.benchOffsetX, 0f, -hallHalfZ + depth * 0.5f + 0.6f);

            CreateBox(bench, "Top",
                new Vector3(0f, config.benchHeight - 0.04f, 0f),
                new Vector3(width + 0.12f, 0.08f, depth + 0.12f), config.benchColor);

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

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cellsWide, cellsDeep),
                Mathf.Max(1, config.benchHeadroomCells), cell, "стол упаковки");
            surface.AssignShelfId(SurfaceIds.PackingBench);

            // A low shelf across the front, so the kits sit on something and a shrinking pile reads as
            // a shrinking pile rather than as boxes hanging in the air.
            CreateBox(bench, "KitShelf",
                new Vector3(0f, 0.28f, -depth * 0.5f - 0.16f),
                new Vector3(width + 0.12f, 0.06f, 0.3f), config.benchColor * 0.9f);

            var kits = new List<Transform>();
            int capacity = Mathf.Max(1, balance.restorationKitsPerDay);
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

        /// <summary>The chute in the bay, where hopeless cargo goes to stop taking up floor.</summary>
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
            BuildOpenButton(root, config, centreZ + halfZ);
        }

        /// <summary>
        /// The green button beside the window: ends the night and puts the svodka up. It lives where the
        /// clients are served because opening up is what it means - the same wall a ПВЗ hangs its sign on.
        /// </summary>
        private static void BuildOpenButton(Transform root, DepotGreyboxConfig config, float streetWallZ)
        {
            Vector3 size = config.openButtonSize;
            float x = -config.customerRoomSize.x * 0.5f + 1.2f;

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "OpenButton";
            box.transform.SetParent(root, false);
            box.transform.localPosition = new Vector3(
                x, config.openButtonHeight, streetWallZ - (config.wallThickness + size.z) * 0.5f);
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(config.openButtonColor);
            box.AddComponent<OpenButton>();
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

        /// <summary>
        /// One rack per zone, in two facing rows. Rack ids stay tied to the zone index rather than the
        /// position in a row, so rearranging the rows can never renumber a shelf.
        /// </summary>
        private static void BuildRacks(Transform root, DepotGreyboxConfig config, BalanceConfig balance)
        {
            int zones = config.rackZones != null ? config.rackZones.Length : 0;
            if (zones == 0)
            {
                Debug.LogWarning("[BOXCO] No zones authored, so the hall has no racks.");
                return;
            }

            int southCount = (zones + 1) / 2;
            int northCount = zones / 2;

            for (int zone = 0; zone < zones; zone++)
            {
                bool south = zone % 2 == 0;
                int count = south ? southCount : northCount;
                int position = zone / 2;

                float x = -(count - 1) * config.rackSpacing * 0.5f + position * config.rackSpacing;
                float z = south ? config.rackRowSouthZ : config.rackRowNorthZ;
                RackBuilder.Build(config, balance, zone, new Vector3(x, 0f, z), root);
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
        /// wall's own coordinates, which is what lets one wall carry several openings without the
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
