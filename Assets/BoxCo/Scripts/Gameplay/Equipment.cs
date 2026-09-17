using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One piece of the depot that was bought or came with it, as the network sees it: what it is,
    /// which one of its kind it is, and where it stands. Six numbers - the same shape as a pallet's
    /// record and for the same reason: every machine builds the thing itself from these, a late
    /// joiner gets the whole depot in one list, and rearranging (M9.2) is writing a new pose.
    /// </summary>
    public struct EquipmentRecord
    {
        public ushort Number;

        /// <summary>An <see cref="EquipmentKind"/>. Never the kit, which is a count rather than a thing.</summary>
        public byte Kind;

        /// <summary>Which of its kind: the rack's zone, the cabin's number. Zero for the singletons.</summary>
        public byte Index;

        public float X;
        public float Z;
        public float Yaw;

        public EquipmentKind KindOf => (EquipmentKind)Kind;
    }

    /// <summary>
    /// One built piece, as something to aim at: at night, with free hands, it can be moved. The
    /// footprint is measured off its own meshes when it is built, boxes excluded, so the floor test
    /// and the ghost both know how big it is without any builder saying so.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EquipmentPiece : MonoBehaviour, IInteractable
    {
        public ushort Number { get; private set; }

        public EquipmentKind Kind { get; private set; }

        /// <summary>Local-space bounds of the piece itself, measured at build time.</summary>
        public Bounds Footprint { get; private set; }

        public void Configure(ushort number, EquipmentKind kind, Bounds footprint)
        {
            Number = number;
            Kind = kind;
            Footprint = footprint;
        }

        public string Title
        {
            get
            {
                switch (Kind)
                {
                    case EquipmentKind.Rack: return "стеллаж";
                    case EquipmentKind.Fridge: return "холодильник";
                    case EquipmentKind.Scales: return "весы";
                    case EquipmentKind.FittingCabin: return "примерочную";
                    default: return "это";
                }
            }
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            GameSession session = GameSession.Instance;
            if (session == null)
            {
                prompt = null;
                return false;
            }

            if (session.Phase != ShiftPhase.Night)
            {
                prompt = "Переставлять — только ночью";
                return true;
            }

            if (interactor.Carrier.IsCarrying || interactor.HandsBusy)
            {
                prompt = "Передвинуть — нужны свободные руки";
                return true;
            }

            prompt = $"[ЛКМ] Передвинуть {Title}";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            if (session == null || session.Phase != ShiftPhase.Night
                || interactor.Carrier.IsCarrying || interactor.HandsBusy)
            {
                return;
            }

            FurnitureMover.Ensure(interactor.gameObject).Begin(this);
        }
    }

    /// <summary>
    /// Where equipment stands when nobody has said otherwise: the spots the greybox used to build it
    /// on, kept so a purchase lands somewhere sensible until the crew move it (M9.2). The rack row is
    /// laid out for the full set of zones so a rack bought later does not shuffle the ones before it.
    /// </summary>
    public static class EquipmentSpots
    {
        public static Vector3 Default(EquipmentKind kind, int index, DepotGreyboxConfig config, BalanceConfig balance)
        {
            switch (kind)
            {
                case EquipmentKind.Rack:
                    return Rack(config, index);
                case EquipmentKind.Fridge:
                    return Fridge(config, balance);
                case EquipmentKind.Scales:
                    return Scales(config);
                case EquipmentKind.FittingCabin:
                    return FittingRoomBuilder.CabinSpot(config, index);
                default:
                    return Vector3.zero;
            }
        }

        public static Vector3 Rack(DepotGreyboxConfig config, int zone)
        {
            int zones = config.rackZones != null ? Mathf.Max(1, config.rackZones.Length) : 1;
            int southCount = (zones + 1) / 2;
            int northCount = zones / 2;

            bool south = zone % 2 == 0;
            int count = south ? southCount : northCount;
            int position = zone / 2;

            float x = -(count - 1) * config.rackSpacing * 0.5f + position * config.rackSpacing;
            float z = south ? config.rackRowSouthZ : config.rackRowNorthZ;
            return new Vector3(x, 0f, z);
        }

        public static Vector3 Fridge(DepotGreyboxConfig config, BalanceConfig balance)
        {
            float depth = Mathf.Max(1, config.fridgeCells.y) * balance.cellSize;
            return new Vector3(config.fridgeOffsetX, 0f, config.hallSize.y * 0.5f - depth * 0.5f - 0.4f);
        }

        public static Vector3 Scales(DepotGreyboxConfig config)
        {
            float hallHalfX = config.hallSize.x * 0.5f;
            return new Vector3(-hallHalfX + config.intakeOffset.x, 0f, config.intakeOffset.y + config.intakeSpacing);
        }
    }

    /// <summary>
    /// Keeps the local depot matching the session's equipment list, the way the pallet keeper keeps
    /// the pallets: reconcile every frame, build what is missing, stand everything where the record
    /// says. Parcels are parented to the shelves they stand on, so a rack that moves takes its boxes
    /// with it for free.
    ///
    /// Without a session - the offline door, pressing Play with no network manager - it builds the
    /// starting set on its own, so the depot still has shelves to iterate against.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EquipmentKeeper : MonoBehaviour
    {
        public static EquipmentKeeper Instance { get; private set; }

        private readonly Dictionary<ushort, Transform> _built = new Dictionary<ushort, Transform>();
        private readonly Dictionary<ushort, EquipmentRecord> _known = new Dictionary<ushort, EquipmentRecord>();
        private readonly List<ushort> _stale = new List<ushort>();
        private readonly List<EquipmentRecord> _offline = new List<EquipmentRecord>();
        private bool _seededOffline;

        private void OnEnable()
        {
            Instance = this;

            // Cabins from a previous scene must not answer for this one.
            FittingRooms.Clear();
        }

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public Transform Find(ushort number) => _built.TryGetValue(number, out Transform built) ? built : null;

        public EquipmentPiece FindPiece(ushort number)
        {
            Transform built = Find(number);
            return built != null ? built.GetComponent<EquipmentPiece>() : null;
        }

        /// <summary>
        /// Whether a piece would stand clear at a pose: its own footprint, shrunk a little so it can go
        /// snugly beside a neighbour and lifted off the floor so the floor is not a hit. Ignores itself
        /// and the boxes on it, people, and tools - the same list a pallet ignores. The walls are
        /// colliders, so the room's shape needs no rule of its own (§04: geometry is the limit).
        /// </summary>
        public static bool IsFloorFree(EquipmentPiece piece, Vector3 at, float yaw)
        {
            if (piece == null)
            {
                return false;
            }

            Bounds footprint = piece.Footprint;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 centre = at + rotation * footprint.center + Vector3.up * 0.03f;
            Vector3 half = footprint.extents * 0.96f;

            Collider[] hits = Physics.OverlapBox(centre, half, rotation, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider hit in hits)
            {
                if (hit == null || hit.transform.IsChildOf(piece.transform))
                {
                    continue;
                }

                if (hit.GetComponentInParent<NetworkPlayer>() != null || hit.GetComponentInParent<SharedTool>() != null)
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        /// <summary>
        /// What a depot owns on its first morning: a few racks, one cabin, and whatever the config
        /// says it starts with. Both the host's seed and the offline door read this, so they agree.
        /// </summary>
        public static void StartingRecords(DepotGreyboxConfig config, BalanceConfig balance, List<EquipmentRecord> into)
        {
            ushort number = 0;
            int zones = config.rackZones != null ? config.rackZones.Length : 0;
            int racks = Mathf.Clamp(config.startingRacks, 0, zones);
            for (int zone = 0; zone < racks; zone++)
            {
                into.Add(Make(++number, EquipmentKind.Rack, zone, config, balance));
            }

            int cabins = Mathf.Max(0, config.startingCabins);
            for (int cabin = 0; cabin < cabins; cabin++)
            {
                into.Add(Make(++number, EquipmentKind.FittingCabin, cabin, config, balance));
            }

            if (config.startsWithFridge)
            {
                into.Add(Make(++number, EquipmentKind.Fridge, 0, config, balance));
            }

            if (config.startsWithScales)
            {
                into.Add(Make(++number, EquipmentKind.Scales, 0, config, balance));
            }
        }

        public static EquipmentRecord Make(
            ushort number, EquipmentKind kind, int index, DepotGreyboxConfig config, BalanceConfig balance)
        {
            Vector3 at = EquipmentSpots.Default(kind, index, config, balance);
            return new EquipmentRecord
            {
                Number = number,
                Kind = (byte)kind,
                Index = (byte)index,
                X = at.x,
                Z = at.z,
                Yaw = 0f
            };
        }

        private void Update()
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (registry == null || registry.Greybox == null || registry.Balance == null)
            {
                return;
            }

            GameSession session = GameSession.Instance;
            IReadOnlyList<EquipmentRecord> records;
            if (session != null)
            {
                records = session.EquipmentRecords;
            }
            else
            {
                if (!_seededOffline)
                {
                    _seededOffline = true;
                    StartingRecords(registry.Greybox, registry.Balance, _offline);
                }

                records = _offline;
            }

            foreach (EquipmentRecord record in records)
            {
                if (!_built.TryGetValue(record.Number, out Transform built) || built == null)
                {
                    built = Build(record, registry);
                    if (built == null)
                    {
                        continue;
                    }

                    // Measured before it is posed: built at the origin, so world bounds are local bounds.
                    built.gameObject.AddComponent<EquipmentPiece>()
                        .Configure(record.Number, record.KindOf, MeasureFootprint(built));
                    _built[record.Number] = built;
                }

                _known[record.Number] = record;
                built.localPosition = new Vector3(record.X, 0f, record.Z);
                built.localRotation = Quaternion.Euler(0f, record.Yaw, 0f);
            }

            _stale.Clear();
            foreach (KeyValuePair<ushort, Transform> entry in _built)
            {
                if (!Has(records, entry.Key))
                {
                    _stale.Add(entry.Key);
                }
            }

            foreach (ushort number in _stale)
            {
                Transform built = _built[number];
                _built.Remove(number);
                _known.Remove(number);
                if (built != null)
                {
                    Destroy(built.gameObject);
                }
            }
        }

        private static Bounds MeasureFootprint(Transform built)
        {
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool any = false;
            foreach (Renderer renderer in built.GetComponentsInChildren<Renderer>())
            {
                if (renderer == null || renderer.GetComponentInParent<Parcel>() != null)
                {
                    continue;
                }

                if (!any)
                {
                    bounds = renderer.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return bounds;
        }

        private static bool Has(IReadOnlyList<EquipmentRecord> records, ushort number)
        {
            for (int i = 0; i < records.Count; i++)
            {
                if (records[i].Number == number)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Builds at the keeper's origin and lets the reconcile pose it. Each builder is the one the
        /// greybox used to call itself; the only thing that changed is who decides where.
        /// </summary>
        private Transform Build(EquipmentRecord record, DefinitionRegistry registry)
        {
            DepotGreyboxConfig config = registry.Greybox;
            BalanceConfig balance = registry.Balance;

            switch (record.KindOf)
            {
                case EquipmentKind.Rack:
                    return RackBuilder.Build(config, balance, record.Index, Vector3.zero, transform);
                case EquipmentKind.Fridge:
                    return FridgeBuilder.Build(transform, config, balance);
                case EquipmentKind.Scales:
                    return IntakeBuilder.BuildScales(transform, config, balance);
                case EquipmentKind.FittingCabin:
                    return FittingRoomBuilder.BuildCabin(transform, config, balance, record.Index);
                default:
                    Debug.LogError($"[BOXCO] No builder for equipment kind {record.Kind}.", this);
                    return null;
            }
        }
    }

    /// <summary>
    /// The fridge: a cabinet of shelves whose one difference from a rack is `KeepsCold`, which is the
    /// whole of the cold chain. Built at the origin; the keeper stands it where the record says.
    /// </summary>
    public static class FridgeBuilder
    {
        public static Transform Build(Transform root, DepotGreyboxConfig config, BalanceConfig balance)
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

            return body;
        }

        private static void CreateBox(Transform parent, string name, Vector3 centre, Vector3 size, Color color)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = centre;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(color);
        }
    }
}
