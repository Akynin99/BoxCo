using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using Random = UnityEngine.Random;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Runs the day: Утро → День → Вечер → Ночь → Сводка, none of it on a clock. Every phase ends with
    /// an event or a button, which is GDD v2's first law, and the day's length is the finite list of
    /// clients planned when its pallet was packed.
    ///
    /// Everything here is a host decision. Clients ask - to start, to dispatch, to open, to refuse - and
    /// read the phase, the money, the meters and the svodka; nothing about the day is decided anywhere
    /// else, which is what stops two players from ending the same day twice.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameSession : NetworkBehaviour
    {
        /// <summary>The one session in the scene. Null until the host has spawned it.</summary>
        public static GameSession Instance { get; private set; }

        private readonly SyncVar<ShiftPhase> _phase = new SyncVar<ShiftPhase>(ShiftPhase.Idle);
        private readonly SyncVar<int> _dayNumber = new SyncVar<int>(0);
        private readonly SyncVar<int> _money = new SyncVar<int>(0);
        private readonly SyncVar<int> _progress = new SyncVar<int>(0);
        private readonly SyncVar<int> _reputation = new SyncVar<int>(0);

        /// <summary>Clients still to come today plus those standing in the queue - the day's fuel gauge.</summary>
        private readonly SyncVar<int> _clientsLeft = new SyncVar<int>(0);

        /// <summary>
        /// How much of the current phase's work is done, 0 to 1.
        ///
        /// This is the day's clock, and it is made of work rather than seconds: during the day it is the
        /// clients served, during the evening the outbound cargo loaded. The sky is drawn from it, so the
        /// light moves because the crew moved it. Replicated because only the host can count the work, and
        /// it costs nothing on the wire - it changes when a client leaves or a box lands, not every frame.
        /// </summary>
        private readonly SyncVar<float> _workProgress = new SyncVar<float>(0f);

        /// <summary>
        /// When the current phase began.
        ///
        /// This is what lets presentation be derived rather than sent: a vehicle driving in for four
        /// seconds needs no moving transform on the wire, only the moment it set off. A client that
        /// joins mid-journey works out the same position as everybody else.
        /// </summary>
        private readonly SyncVar<uint> _phaseStartTick = new SyncVar<uint>(0);

        private readonly SyncVar<ShiftReport> _report = new SyncVar<ShiftReport>(default);

        /// <summary>Everything that happened today, in order, with whose fault it was.</summary>
        private readonly SyncList<ShiftEvent> _events = new SyncList<ShiftEvent>();

        /// <summary>
        /// Every pallet currently standing, as records each machine builds scenery from. What is on the
        /// layers replicates parcel by parcel; this list only says the pallets exist.
        /// </summary>
        private readonly SyncList<PalletRecord> _pallets = new SyncList<PalletRecord>();

        /// <summary>
        /// The jack: where it stands, its handle, its forks, who drives it and what rides it (§10.2). Written
        /// every tick while it is being pushed, by the host, from what the driver's machine says.
        /// </summary>
        private readonly SyncVar<JackRecord> _jack = new SyncVar<JackRecord>(JackRecord.Unplaced);

        // Host only: when the driver's last pose was taken, which is what its speed is measured against.
        private float _jackPoseTime;
        private uint _jackPoseRevision;

        /// <summary>
        /// Who holds each hand tool, or -1. An unheld tool is at home unless it has a loose pose.
        /// </summary>
        private readonly SyncList<int> _toolHolders = new SyncList<int>();
        // Nonnegative keys are film numbers. Negative keys are encoded tool kinds.
        private readonly SyncDictionary<int, DroppedPose> _dropped = new SyncDictionary<int, DroppedPose>();
        private readonly Dictionary<int, DroppedItemBody> _looseBodies = new Dictionary<int, DroppedItemBody>();

        internal bool TryGetDropped(int key, out DroppedPose pose) => _dropped.TryGetValue(key, out pose);

        private void PublishLooseItems()
        {
            foreach (var entry in _looseBodies)
            {
                if (entry.Value == null) continue;
                DroppedPose pose = entry.Value.Pose;
                DroppedPose last = _dropped[entry.Key];
                if (pose.Position != last.Position || pose.Rotation != last.Rotation)
                    _dropped[entry.Key] = pose;
            }
        }

        private void StopLooseItem(int key)
        {
            if (_looseBodies.TryGetValue(key, out DroppedItemBody body))
            {
                body.StopLoose();
                _looseBodies.Remove(key);
                _dropped.Remove(key);
            }
        }

        /// <summary>
        /// Which drawing the stamp's drum is turned to. One drum, so one number for the whole depot -
        /// and replicated rather than local, so the next player to pick the stamp up finds it where
        /// the last one left it, and so everyone's copy of the tool shows the same face.
        ///
        /// Written when a selection settles rather than while the drum is rolling: the gesture is
        /// local, the answer is shared.
        /// </summary>
        private readonly SyncVar<byte> _stampSlot = new SyncVar<byte>(0);

        /// <summary>
        /// Every drawing anybody has made, in the order they were made, so a slot's revisions can be
        /// rebuilt from scratch by a machine that was not there.
        ///
        /// A plain list and two RPCs rather than a SyncList: the payload is a byte array per entry,
        /// which a SyncList of structs cannot carry, and the traffic is a hundred and twenty-eight
        /// bytes on the rare occasion somebody finishes a drawing.
        /// </summary>
        private readonly List<(byte slot, byte revision, byte[] mask)> _drawings = new List<(byte, byte, byte[])>();
        private readonly byte[] _stampRevisions = new byte[Visual.StampSlots.MaxSlots];

        /// <summary>The film off every pallet that was ever cut and not yet binned.</summary>
        private readonly SyncList<RubbishRecord> _rubbish = new SyncList<RubbishRecord>();
        private readonly SyncVar<RubbishBinRecord> _bin = new SyncVar<RubbishBinRecord>();

        private ushort _rubbishCounter;

        /// <summary>Every puddle on the floor. Same idea as the pallets: a record, not a GameObject.</summary>
        private readonly SyncList<PuddleRecord> _puddles = new SyncList<PuddleRecord>();

        /// <summary>Packing kits left on the bench today. Finite, and visibly so.</summary>
        private readonly SyncVar<int> _kitsLeft = new SyncVar<int>(0);

        /// <summary>
        /// What the depot owns and where it stands - racks, the fridge, the scales, the cabins. Every
        /// machine builds its depot from this list, so a purchase is one record added and a late
        /// joiner walks into the same shop floor as everybody else.
        /// </summary>
        private readonly SyncList<EquipmentRecord> _equipment = new SyncList<EquipmentRecord>();

        private ushort _equipmentCounter;

        /// <summary>
        /// Today's news: an index into the registry's sorted world events, or -1 for none. Replicated
        /// because the board and the morning screen read it; what the event *does* happened on the host
        /// the evening before, when the day's cargo was packed.
        /// </summary>
        private readonly SyncVar<short> _newsToday = new SyncVar<short>(-1);

        /// <summary>Host only: the event the next pallet was packed under, announced when that day begins.</summary>
        private short _newsTomorrow = -1;

        /// <summary>One planned visit to the window. The day is the list of these.</summary>
        private struct PlannedClient
        {
            public CustomerErrand Errand;
            public int ParcelObjectId;
            public short Recipient;
            public int BringCount;
        }

        // Host only.
        private readonly List<PlannedClient> _todayPlan = new List<PlannedClient>();
        private readonly List<PlannedClient> _deferredDayTwo = new List<PlannedClient>();
        private readonly List<PlannedClient> _tomorrowPlan = new List<PlannedClient>();
        private readonly List<Parcel> _scratch = new List<Parcel>();

        // Host only, and not replicated: the night pass is the only reader. Both are rebuilt every night
        // from the parcels that still exist, so a despawned box leaves nothing behind.
        private readonly Dictionary<int, int> _wetBlame = new Dictionary<int, int>();
        private readonly Dictionary<int, CrushCount> _crushCounts = new Dictionary<int, CrushCount>();

        /// <summary>How many layers a heavy box has pressed, and which box it was resting on when it did.</summary>
        private struct CrushCount
        {
            public int Support;
            public int Layers;
        }
        private readonly List<Customer> _queue = new List<Customer>();
        private readonly List<Customer> _waiting = new List<Customer>();

        /// <summary>
        /// Clients who have their box and are trying it on. Off the queue, so the window keeps
        /// working while they do (§05), and the day is not over until they are done.
        /// </summary>
        /// <summary>
        /// Clients out of the queue but still in the depot: off to a cabin, behind its door, or walking
        /// back out to the street - including anyone who was refused, who leaves on foot so they can say
        /// something on the way rather than vanishing at the counter.
        /// </summary>
        private readonly List<Customer> _fitting = new List<Customer>();

        // When each of them shut the door behind themselves.
        private readonly Dictionary<Customer, float> _fittingSince = new Dictionary<Customer, float>();
        private readonly List<StorageSurface> _counters = new List<StorageSurface>();


        private StorageSurface _bed;
        private DefinitionRegistry _registry;
        private int _refusalsToday;

        // How many clients today started with, so what is left can be read as a fraction.
        private int _clientsToday;
        private ushort _palletCounter;

        // Host only: whether tonight's vehicle has already been told to stay or go once its pallet was out.
        private bool _departureDecided;
        private ushort _puddleCounter;
        private bool _worldPaused;
        private uint _pausedAtTick;

        /// <summary>
        /// Whether stopping the world is a legal thing to ask for.
        ///
        /// Only when one person is playing. Pausing is a solo courtesy; with a second player in the depot it
        /// would be one person freezing somebody else's game, and there is no version of that worth having.
        /// </summary>
        public bool CanPauseWorld => IsServerStarted && ServerManager.Clients.Count <= 1;

        public bool WorldPaused => _worldPaused;

        /// <summary>
        /// Hands a joiner every drawing made before they arrived, in order, so their slots end up with
        /// the same revisions as everybody else's - which is what makes an old print on a box look the
        /// same on their screen as on the screen of whoever stamped it.
        /// </summary>
        public override void OnSpawnServer(NetworkConnection connection)
        {
            base.OnSpawnServer(connection);

            CoopTrace.Log(this, "session", "observer-spawn", connection.ClientId, $"scene={gameObject.scene.name}");
            foreach ((byte slot, byte revision, byte[] mask) in _drawings)
            {
                TargetStampDrawing(connection, slot, revision, mask);
            }
        }

        /// <summary>Publishes a finished drawing. Only whoever is holding the stamp may.</summary>
        public void RequestStampDrawing(byte slot, byte[] mask) => ServerRequestStampDrawing(slot, mask);

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestStampDrawing(byte slot, byte[] mask, NetworkConnection sender = null)
        {
            if (sender == null || _registry == null || _registry.Balance == null
                || slot >= _registry.Balance.stampSlots || slot >= _stampRevisions.Length
                || mask == null || mask.Length != Visual.StampSlots.MaskBytes
                || HolderOf(ToolKind.Stamp) != sender.ClientId)
            {
                return;
            }

            // Revision is a byte in every print record. Never wrap it and silently redraw old prints.
            if (_stampRevisions[slot] == byte.MaxValue)
            {
                Notify(sender.ClientId, "Достигнут технический предел версий рисунка; используйте другой слот");
                return;
            }

            byte revision = ++_stampRevisions[slot];
            _drawings.Add((slot, revision, mask));
            ObserversStampDrawing(slot, revision, mask);
        }

        internal bool HasStampRevision(byte slot, byte revision) =>
            IsServerStarted && slot < _stampRevisions.Length && _registry != null && _registry.Balance != null
            && slot < _registry.Balance.stampSlots && revision == _stampRevisions[slot];

        [ObserversRpc(BufferLast = false)]
        private void ObserversStampDrawing(byte slot, byte revision, byte[] mask)
        {
            Visual.StampSlots.LoadRevision(slot, revision, mask);
        }

        [TargetRpc]
        private void TargetStampDrawing(NetworkConnection connection, byte slot, byte revision, byte[] mask)
        {
            Visual.StampSlots.LoadRevision(slot, revision, mask);
        }

        /// <summary>The drum's chosen drawing.</summary>
        public byte StampSlot => _stampSlot.Value;

        /// <summary>Settles the drum on a slot. Only whoever is holding the stamp may.</summary>
        public void RequestStampSlot(byte slot) => ServerRequestStampSlot(slot);

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestStampSlot(byte slot, NetworkConnection sender = null)
        {
            if (sender != null && _registry != null && _registry.Balance != null
                && HolderOf(ToolKind.Stamp) == sender.ClientId
                && slot < _registry.Balance.stampSlots && slot < _stampRevisions.Length)
            {
                _stampSlot.Value = slot;
            }
        }

        /// <summary>Whose hands a tool is in, or -1. Safe before the list exists.</summary>
        public int HolderOf(ToolKind kind)
        {
            int index = (int)kind;
            return index >= 0 && index < _toolHolders.Count ? _toolHolders[index] : -1;
        }

        /// <summary>Asks for a tool. Refused if somebody already has it, or if these hands are full.</summary>
        public void RequestTakeTool(byte kind) => ServerRequestTakeTool(kind);

        /// <summary>Puts a tool back in its bracket.</summary>
        public void RequestReturnTool(byte kind) => ServerRequestReturnTool(kind);

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestTakeTool(byte kind, NetworkConnection sender = null)
        {
            if (sender == null || kind >= _toolHolders.Count || _toolHolders[kind] >= 0)
            {
                return;
            }

            // One thing in the hands at a time (§10). Checked here as well as on the client, because
            // the client's check is a prediction and this one is the rule.
            NetworkPlayer player = NetworkPlayer.SenderFor(this, sender);
            SharedTool tool = SharedTool.Find((ToolKind)kind);
            if (player == null || tool == null || !HandsFree(sender.ClientId)
                || !DroppedItemBody.InReach(player, tool.Probe, Balance)) return;

            StopLooseItem(DroppedItemBody.ToolKey((ToolKind)kind));
            ServerSetToolHolder(kind, sender.ClientId);
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestReturnTool(byte kind, NetworkConnection sender = null)
        {
            NetworkPlayer player = NetworkPlayer.SenderFor(this, sender);
            if (player == null || kind >= _toolHolders.Count || _toolHolders[kind] != sender.ClientId) return;
            SharedTool tool = SharedTool.Find((ToolKind)kind);
            if (tool != null && DroppedItemBody.InReach(player, tool.HomeProbe, Balance))
                ServerSetToolHolder(kind, -1);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestReleaseItem(int key, Vector3 direction, bool thrown, float charge,
            NetworkConnection sender = null)
        {
            NetworkPlayer player = NetworkPlayer.SenderFor(this, sender);
            if (player == null || !DroppedItemBody.ValidRelease(direction, charge) || !WorldReady) return;

            DroppedItemBody body;
            int rubbishIndex = -1;
            if (key < 0)
            {
                if (key < -_toolHolders.Count || _toolHolders[-1 - key] != sender.ClientId) return;
                body = SharedTool.Find((ToolKind)(-1 - key))?.Body;
            }
            else
            {
                if (key > ushort.MaxValue) return;
                for (int i = 0; i < _rubbish.Count; i++)
                {
                    if (_rubbish[i].Number == key && _rubbish[i].Carrier == sender.ClientId)
                    {
                        rubbishIndex = i;
                        break;
                    }
                }
                if (rubbishIndex < 0) return;
                body = RubbishKeeper.Instance?.Find((ushort)key)?.Body;
            }
            if (body == null || !body.Launch(player, direction, thrown, charge, Balance))
            {
                player.Notice("Недостаточно места перед вами");
                return;
            }

            _looseBodies[key] = body;
            _dropped[key] = body.Pose;
            if (key < 0)
                ServerSetToolHolder(-1 - key, -1);
            else
            {
                RubbishRecord record = _rubbish[rubbishIndex];
                record.Carrier = -1;
                _rubbish[rubbishIndex] = record;
            }
        }

        /// <summary>
        /// Host side: hangs every tool this player was holding back on its bracket, and lets go of the jack's
        /// handle if they held it - the jack stays where it is, forks and load as they were (§10.2).
        /// </summary>
        internal void ServerReleaseToolsOf(int clientId)
        {
            ServerDropRubbishOf(clientId);
            ServerReleaseJackOf(clientId);

            for (int i = 0; i < _toolHolders.Count; i++)
            {
                if (_toolHolders[i] == clientId)
                {
                    ServerSetToolHolder(i, -1);
                }
            }
        }

        private void ServerSetToolHolder(int kind, int clientId)
        {
            if (!IsServerStarted)
            {
                return;
            }

            _toolHolders[kind] = clientId;
        }

        internal bool WorldReady => _bed != null && Balance != null && Phase != ShiftPhase.Idle && JackState.IsPlaced;
        public ShiftPhase Phase => _phase.Value;
        public int DayNumber => _dayNumber.Value;
        public int Money => _money.Value;
        public int Progress => _progress.Value;
        public int Reputation => _reputation.Value;
        public int ClientsLeftToday => _clientsLeft.Value;
        public ShiftReport Report => _report.Value;
        public IEnumerable<ShiftEvent> Events => _events;
        public IEnumerable<PalletRecord> Pallets => _pallets;
        public IEnumerable<PuddleRecord> Puddles => _puddles;
        public int KitsLeft => _kitsLeft.Value;

        public WorldEventDefinition TodayNews => _registry != null ? _registry.EventAt(_newsToday.Value) : null;

        public IReadOnlyList<EquipmentRecord> EquipmentRecords => _equipment;

        public int Owned(EquipmentKind kind)
        {
            int count = 0;
            foreach (EquipmentRecord record in _equipment)
            {
                if (record.Kind == (byte)kind)
                {
                    count++;
                }
            }

            return count;
        }

        public int RackCount => Owned(EquipmentKind.Rack);
        public bool HasFridge => Owned(EquipmentKind.Fridge) > 0;
        public bool HasScales => Owned(EquipmentKind.Scales) > 0;

        public int KitShelfCapacity => _registry != null && _registry.Greybox != null
            ? Mathf.Max(1, _registry.Greybox.kitShelfCapacity)
            : 1;

        public bool HasPuddle(ushort number)
        {
            foreach (PuddleRecord record in _puddles)
            {
                if (record.Number == number)
                {
                    return true;
                }
            }

            return false;
        }

        public bool HasPallet(ushort number)
        {
            foreach (PalletRecord record in _pallets)
            {
                if (record.Number == number)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// How far through the current phase the depot is, 0 to 1, on any machine.
        ///
        /// Two kinds of phase answer differently, and the difference is the design: a phase with work in
        /// it - the day, the evening - answers with the work done, so the light follows the crew. A phase
        /// that is only a beat of theatre - the morning, a vehicle driving - answers with the time it has
        /// been running, because watching a lorry is the entire content of it.
        /// </summary>
        public float PhaseProgress
        {
            get
            {
                BalanceConfig balance = Balance;
                if (balance == null)
                {
                    return 0f;
                }

                switch (_phase.Value)
                {
                    case ShiftPhase.Day:
                    case ShiftPhase.Evening:
                        return _workProgress.Value;

                    case ShiftPhase.Morning:
                        return Fraction(balance.morningSeconds);

                    case ShiftPhase.TruckArriving:
                        return Fraction(balance.truckArrivalSeconds);

                    case ShiftPhase.TruckLeaving:
                        return Fraction(balance.truckDepartureSeconds);

                    default:
                        return 0f;
                }
            }
        }

        private float Fraction(float ofSeconds) =>
            Mathf.Clamp01(SecondsInPhase / Mathf.Max(0.01f, ofSeconds));

        /// <summary>How long the current phase has been running, on any machine.</summary>
        public float SecondsInPhase
        {
            get
            {
                uint now = TimeManager.Tick;
                uint start = _phaseStartTick.Value;
                return now <= start ? 0f : (float)((now - start) * TimeManager.TickDelta);
            }
        }

        /// <summary>Tunables, for presentation that has to agree with the host about how long things take.</summary>
        public BalanceConfig Balance => _registry != null ? _registry.Balance : null;

        public override void OnStartClient()
        {
            base.OnStartClient();
            Instance = this;
            _registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            Visual.StampSlots.Reset(_registry != null && _registry.Balance != null ? _registry.Balance.stampSlots : 4);
            _bed = SurfaceRegistry.Resolve(SurfaceKind.Shelf, SurfaceIds.TruckBed);
            _phase.OnChange += TracePhase;
            _jack.OnChange += TraceJack;
            CoopTrace.Log(this, "session", "snapshot", ClientManager.Connection.ClientId,
                $"phase={Phase} jackDriver={JackState.Driver} jackAt=({JackState.X:F2},{JackState.Z:F2})");
        }

        private bool _tracedJackMotion;
        private void TraceJack(JackRecord previous, JackRecord next, bool asServer)
        {
            if (asServer != IsServerStarted) return;
            if (previous.Driver != next.Driver)
            {
                _tracedJackMotion = false;
                CoopTrace.Log(this, "jack", "driver", next.Driver, $"previous={previous.Driver}");
            }
            if (!_tracedJackMotion && next.IsDriven && (previous.X != next.X || previous.Z != next.Z))
            {
                _tracedJackMotion = true;
                CoopTrace.Log(this, "jack", "moving", next.Driver, $"at=({next.X:F2},{next.Z:F2})");
            }
        }

        private void TracePhase(ShiftPhase previous, ShiftPhase next, bool asServer)
        {
            if (asServer == IsServerStarted && previous != next)
                CoopTrace.Log(this, "phase", "applied", -1, $"from={previous} to={next}");
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            _phase.OnChange -= TracePhase;
            _jack.OnChange -= TraceJack;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Instance = this;
            _registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            _drawings.Clear();
            System.Array.Clear(_stampRevisions, 0, _stampRevisions.Length);

            // The bed is scenery every machine builds for itself, so the session finds it by the id it was
            // built with rather than by a reference that would have to survive a scene rebuild.
            _bed = SurfaceRegistry.Resolve(SurfaceKind.Shelf, SurfaceIds.TruckBed);
            if (_bed == null)
            {
                Debug.LogError("[BOXCO] No truck bed in the depot, so no day can run.", this);
                return;
            }

            CollectCounters();

            // One entry per tool the game knows about, all in their brackets. Filled here rather than
            // at declaration because a SyncList's contents are the host's to decide.
            _toolHolders.Clear();
            foreach (ToolKind kind in System.Enum.GetValues(typeof(ToolKind)))
            {
                _toolHolders.Add(-1);
            }

            if (_registry != null && _registry.Greybox != null)
            {
                _jack.Value = JackRecord.Parked(_registry.Greybox.jackHomeSpot, _registry.Greybox.jackHomeYaw);
                Vector2 at = _registry.Greybox.rubbishBinSpot;
                _bin.Value = new RubbishBinRecord { Placed = 1, X = at.x, Z = at.y };
            }

            SeedStartingEquipment();

            // The day does not start with the session. Everyone waits in the staff room until somebody
            // presses the button on its wall.
            SetPhase(ShiftPhase.Waiting);
            TimeManager.OnPostTick += PublishLooseItems;
        }

        public override void OnStopServer()
        {
            TimeManager.OnPostTick -= PublishLooseItems;
            _looseBodies.Clear();
            base.OnStopServer();
        }

        /// <summary>
        /// Stops or restarts the world. The few moving deadlines are tick numbers, so the time that
        /// passed while nothing was happening is handed back to each of them on the way out.
        /// </summary>
        public void SetWorldPaused(bool paused)
        {
            if (!IsServerStarted || _worldPaused == paused || (paused && !CanPauseWorld))
            {
                return;
            }

            _worldPaused = paused;

            if (paused)
            {
                _pausedAtTick = TimeManager.Tick;
            }
            else
            {
                uint slept = TimeManager.Tick - _pausedAtTick;
                _phaseStartTick.Value += slept;
            }

            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
        }

        private void Update()
        {
            if (_bed == null)
            {
                _bed = SurfaceRegistry.Resolve(SurfaceKind.Shelf, SurfaceIds.TruckBed);
                if (_bed == null) return;
            }

            // Every machine, host included: a vehicle that is not docked must not accept cargo, and the
            // bed is the only thing standing between a player and loading one that has already gone.
            _bed.enabled = _phase.Value == ShiftPhase.Evening;
            RefreshBedLock();

            if (!IsServerStarted)
            {
                return;
            }

            // Somebody joined a paused game. Their world would be frozen and nothing they did would take, so
            // the pause loses rather than the second player.
            if (_worldPaused)
            {
                if (!CanPauseWorld)
                {
                    SetWorldPaused(false);
                }

                return;
            }

            ServerUpdateWorkProgress();
            ServerUpdateJack();

            switch (_phase.Value)
            {
                // The look-around beat. Pacing, not pressure: nothing can be lost while it runs, so a
                // fixed length does not violate the no-timers law.
                case ShiftPhase.Morning:
                    if (SecondsInPhase >= _registry.Balance.morningSeconds)
                    {
                        StartDay();
                    }

                    break;

                case ShiftPhase.Day:
                    UpdateCustomers();
                    _clientsLeft.Value = _todayPlan.Count + _queue.Count + _waiting.Count + _fitting.Count;
                    if (_todayPlan.Count == 0 && _queue.Count == 0 && _waiting.Count == 0 && _fitting.Count == 0)
                    {
                        StartEvening();
                    }

                    break;

                case ShiftPhase.TruckArriving:
                    if (SecondsInPhase >= _registry.Balance.truckArrivalSeconds)
                    {
                        SetPhase(ShiftPhase.Evening);
                    }

                    break;

                case ShiftPhase.Evening:
                    ServerCheckAutoDeparture();
                    break;

                case ShiftPhase.TruckLeaving:
                    if (SecondsInPhase >= _registry.Balance.truckDepartureSeconds)
                    {
                        SetPhase(ShiftPhase.Night);
                    }

                    break;
            }
        }

        /// <summary>
        /// The moment the evening's pallet is fully out of the bed (§10.1, §04): if nothing is waiting to be
        /// shipped anywhere in the depot, the vehicle leaves by itself; otherwise it stays, and the red
        /// button is the way to send it off once the crew have loaded it (tech plan C35, revised by C110).
        /// Decided once, at that moment, and not again: a vehicle that drove off the instant the last
        /// waiting box was loaded would not wait for the crew to finish.
        /// </summary>
        private void ServerCheckAutoDeparture()
        {
            if (_departureDecided || PalletInVehicle)
            {
                return;
            }

            _departureDecided = true;
            if (OutboundWaiting == 0)
            {
                Debug.Log("[BOXCO] The pallet is out and nothing is waiting to ship, so the vehicle leaves.");
                Dispatch();
            }
        }

        /// <summary>
        /// Outbound boxes that are not on the vehicle: on the counter, on a shelf, in somebody's arms. What
        /// the vehicle would be leaving behind.
        /// </summary>
        public int OutboundWaiting
        {
            get
            {
                int waiting = 0;
                foreach (Parcel parcel in SurfaceRegistry.AllParcels)
                {
                    if (parcel != null && parcel.IsOutbound && parcel.StackRoot.Surface != _bed)
                    {
                        waiting++;
                    }
                }

                return waiting;
            }
        }

        /// <summary>
        /// Recounts how much of this phase's work is behind us. Host only - it is the only machine that
        /// can see the whole depot at once.
        ///
        /// Deliberately monotonic: taking a box back off the lorry does not put the sun back up. Work that
        /// gets undone still happened, and a sunset that ran backwards every time somebody rearranged the
        /// bed would read as a bug rather than as a correction.
        /// </summary>
        private void ServerUpdateWorkProgress()
        {
            float done;
            switch (_phase.Value)
            {
                case ShiftPhase.Day:
                    done = _clientsToday <= 0
                        ? 1f
                        : 1f - (float)(_todayPlan.Count + _queue.Count + _waiting.Count) / _clientsToday;
                    break;

                case ShiftPhase.Evening:
                    done = LoadedFraction();
                    break;

                default:
                    return;
            }

            _workProgress.Value = Mathf.Max(_workProgress.Value, Mathf.Clamp01(done));
        }

        /// <summary>
        /// How much of what is leaving tonight is already on the bed. An evening with nothing to ship is
        /// finished before it began, which is the honest answer: there is no work left to watch.
        /// </summary>
        private float LoadedFraction()
        {
            int total = 0;
            int loaded = 0;

            foreach (Parcel parcel in SurfaceRegistry.AllParcels)
            {
                if (parcel == null || !parcel.IsOutbound)
                {
                    continue;
                }

                total++;
                if (parcel.StackRoot.Surface == _bed)
                {
                    loaded++;
                }
            }

            return total == 0 ? 1f : (float)loaded / total;
        }

        /// <summary>
        /// The only way the phase ever changes, so its start tick can never go unstamped.
        /// </summary>
        private void SetPhase(ShiftPhase phase)
        {
            _phase.Value = phase;
            _phaseStartTick.Value = TimeManager.Tick;
            _departureDecided = false;

            // Each phase measures its own work from zero. Cleared here rather than by each caller, for the
            // same reason the tick is stamped here: one place, and it cannot be forgotten.
            _workProgress.Value = 0f;
        }

        // -------------------------------------------------------------------------------------------------
        // The buttons. Anyone may press any of them: there is no host-only rule in a game with no roles,
        // and a lobby where three people wait on one person to notice a button is a worse problem than an
        // impatient press.
        // -------------------------------------------------------------------------------------------------

        private void RejectAction(NetworkConnection sender, string action, string reason)
        {
            CoopTrace.Log(this, action, "rejected", sender?.ClientId ?? -1, reason);
            if (sender != null && sender.IsActive && Observers.Contains(sender))
                TargetActionRefused(sender, action, reason);
        }

        [TargetRpc]
        private void TargetActionRefused(NetworkConnection connection, string action, string reason)
        {
            CoopTrace.Log(this, action, "refusal-received", ClientManager.Connection.ClientId, reason);
        }

        // The button sends the phase the player saw. A delayed or duplicate press cannot
        // become the next button action, even when one physical button serves several phases.
        public void RequestPhaseChange(ShiftPhase expected)
        {
            uint started = _phaseStartTick.Value;
            CoopTrace.Log(this, "phase", "request", ClientManager.Connection.ClientId, $"phase={expected} start={started}");
            ServerRequestPhaseChange(expected, started);
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestPhaseChange(ShiftPhase expected, uint started, NetworkConnection sender = null)
        {
            string request = $"phase={expected} start={started}";
            NetworkPlayer actor = NetworkPlayer.SenderFor(this, sender);
            if (actor == null)
            {
                RejectAction(sender, "phase", request + " sender-not-ready");
                return;
            }
            if (Phase != expected || _phaseStartTick.Value != started)
            {
                RejectAction(sender, "phase", request + $" stale current={Phase}");
                return;
            }

            if (expected == ShiftPhase.Summary && _report.Value.DayNumber != _dayNumber.Value)
            {
                RejectAction(sender, "phase", request + " summary-not-ready");
                return;
            }
            if (expected != ShiftPhase.Summary
                && (StartShiftButton.Instance == null
                    || !PackingBench.CanReach(actor, StartShiftButton.Instance.GetComponent<Collider>(), Balance.interactReach)))
            {
                RejectAction(sender, "phase", request + " button-out-of-reach");
                return;
            }

            switch (expected)
            {
                case ShiftPhase.Waiting:
                    if (!PrepareDayOne())
                    {
                        RejectAction(sender, "phase", "introductory-manifest-unavailable");
                        return;
                    }
                    SetPhase(ShiftPhase.Morning);
                    break;
                case ShiftPhase.Evening when !PalletInVehicle:
                    Dispatch();
                    break;
                case ShiftPhase.Night:
                    CloseDay();
                    break;
                case ShiftPhase.Summary:
                    BeginNextDay();
                    break;
                default:
                    RejectAction(sender, "phase", request + " action-unavailable");
                    return;
            }
            CoopTrace.Log(this, "phase", "accepted", sender.ClientId, request + $" to={Phase}");
        }

        // -------------------------------------------------------------------------------------------------
        // Host side day.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Everything the session needs before the crew steps off the car: day one's pallet already
        /// standing (GDD v2 §04 leans that way) and its clients planned.
        /// </summary>
        private bool PrepareDayOne()
        {
            if (_registry == null || _registry.Balance == null)
            {
                Debug.LogError("[BOXCO] No balance config, so no day can be scheduled.", this);
                return false;
            }

            _dayNumber.Value = 1;
            _refusalsToday = 0;
            _events.Clear();
            _report.Value = new ShiftReport { DayNumber = 1, MoneyAfter = _money.Value };

            _newsTomorrow = PickNews(1);
            _newsToday.Value = _newsTomorrow;

            if (!SpawnPalletForDay(1)) return false;
            PromoteTomorrowPlan();
            _kitsLeft.Value = Mathf.Max(0, _registry.Balance.startingKits);
            Debug.Log($"[BOXCO] Day 1 prepared: {_todayPlan.Count} clients coming.");
            return true;
        }

        /// <summary>The window opens and the first client sets out at once.</summary>
        private void StartDay()
        {
            SetPhase(ShiftPhase.Day);
        }

        /// <summary>The last client has gone; the vehicle sets off with tomorrow aboard.</summary>
        private void StartEvening()
        {
            _clientsLeft.Value = 0;

            // Tomorrow's news is decided now, because it can change how much tomorrow's pallet carries.
            // The crew read it in the morning, as the reason the day is the size it is (§01, §09).
            _newsTomorrow = PickNews(_dayNumber.Value + 1);

            // Packed while the vehicle is still out on the street, so it rides in on the bed and the
            // crew watch it arrive - which is the whole of "the vehicle brings the pallet" (§01 v2.2).
            SpawnPalletForDay(_dayNumber.Value + 1);
            SetPhase(ShiftPhase.TruckArriving);
        }

        /// <summary>
        /// Counts the vehicle out and starts it moving. Everything on the bed is outbound by the bed's
        /// own rule, so this is a straight tally rather than a judgement.
        /// </summary>
        private void Dispatch()
        {
            BalanceConfig balance = _registry.Balance;

            _scratch.Clear();
            foreach (Parcel occupant in _bed.Grid.Occupants)
            {
                occupant.CollectStack(_scratch);
            }

            ShiftReport report = _report.Value;
            foreach (Parcel parcel in _scratch)
            {
                Earn(balance.shippedPayPerParcel);
                _progress.Value += balance.progressPerParcel;
                report.ShippedCount++;
                report.ShippedPay += balance.shippedPayPerParcel;
                report.ProgressGained += balance.progressPerParcel;
                Log(ShiftEventKind.Shipped, parcel.LastHandledBy, balance.shippedPayPerParcel, 0);
            }

            _report.Value = report;

            foreach (Parcel parcel in _scratch)
            {
                Remove(parcel);
            }

            _scratch.Clear();

            // Counted already, but the door has to come down and the vehicle has to pull away before the
            // evening is over. Nothing can be reached through a closing door, so nothing is lost by the wait.
            SetPhase(ShiftPhase.TruckLeaving);
            Debug.Log($"[BOXCO] Vehicle left with {report.ShippedCount} outbound.");
        }

        /// <summary>
        /// The night ends: the day is judged and the svodka goes up. The clean-day bonus lands here so
        /// the svodka can show it - the accusation screen also gets to hand out the one compliment.
        /// </summary>
        private void CloseDay()
        {
            BalanceConfig balance = _registry.Balance;

            // Before the svodka is stamped: the night is part of the day being closed, and its damage
            // has to be in the numbers the crew are about to read.
            ServerRunTheNight();

            ShiftReport report = _report.Value;

            // Clean means clean: nobody turned away and nothing broken. Damage is counted from the
            // report rather than a counter of its own, because the report is already the day's truth.
            bool spotless = _refusalsToday == 0 && _report.Value.SpoiledCount == 0;
            if (spotless && balance.reputationCleanDayBonus != 0)
            {
                _reputation.Value += balance.reputationCleanDayBonus;
                report.ReputationDelta += balance.reputationCleanDayBonus;
            }

            report.MoneyAfter = _money.Value;
            _report.Value = report;
            SetPhase(ShiftPhase.Summary);
        }

        /// <summary>A fresh day: yesterday's evening pallet becomes today's work.</summary>
        private void BeginNextDay()
        {
            _dayNumber.Value += 1;
            _refusalsToday = 0;
            _events.Clear();
            _report.Value = new ShiftReport { DayNumber = _dayNumber.Value, MoneyAfter = _money.Value };

            // Kits are not refilled: what is on the shelf is what was bought (§03).
            _newsToday.Value = _newsTomorrow;
            PromoteTomorrowPlan();
            SetPhase(ShiftPhase.Morning);
            Debug.Log($"[BOXCO] Day {_dayNumber.Value}: {_todayPlan.Count} clients coming.");
        }

        private void PromoteTomorrowPlan()
        {
            _todayPlan.Clear();
            _todayPlan.AddRange(_tomorrowPlan);
            _tomorrowPlan.Clear();
            _clientsLeft.Value = _todayPlan.Count;

            // Remembered, because the day's progress is what is left measured against what there was.
            _clientsToday = _todayPlan.Count;
        }

        // -------------------------------------------------------------------------------------------------
        // The pallet and the plan.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Packs one day's pallet and plans its clients. The pallet *is* the day: every box on it gets an
        /// owner who will come for it, so the client list and the cargo can never disagree.
        /// </summary>
        private bool SpawnPalletForDay(int day)
        {
            BalanceConfig balance = _registry.Balance;
            PalletKeeper keeper = PalletKeeper.Instance;
            if (keeper == null)
            {
                Debug.LogError("[BOXCO] No pallet keeper in the scene, so no cargo can arrive.", this);
                return false;
            }

            int alive = CountAliveParcels();
            int target = Mathf.Clamp(ManifestSize(balance, day), 0,
                Mathf.Max(0, balance.maxActiveParcels - alive));

            if (day == 1 && (target != balance.firstDayParcels || target <= 0
                || balance.firstDayClients < 1 || balance.firstDayClients > target))
            {
                Debug.LogError("[BOXCO] Introductory counts cannot be satisfied by the current capacity.", this);
                return false;
            }

            // Specs first, boxes later: the record has to exist before a single parcel can be parked.
            var specs = new List<ParcelSpec>(target);
            // §03's content gate: special cargo does not arrive before the thing that handles it.
            // No fridge, no cold; no scales, no heavy.
            bool cold = HasFridge;
            bool heavy = HasScales;
            List<ParcelShape> shapes = DealShapes(balance, target);

            for (int i = 0; i < target; i++)
            {
                specs.Add(new ParcelSpec
                {
                    Shape = shapes[i],
                    Storage = cold && Random.value < balance.coldChance ? StorageKind.Cold : StorageKind.Normal,
                    Fragile = Random.value < balance.fragileChance,
                    Heavy = heavy && Random.value < balance.heavyChance,
                    Outbound = false
                });
            }

            if (day == 1)
            {
                if (!cold || !heavy)
                {
                    Debug.LogError("[BOXCO] Day one requires the starting fridge and scales.", this);
                    return false;
                }
                FirstDayProperty[] properties = balance.firstDayProperties;
                for (int i = 0; properties != null && i < properties.Length; i++)
                {
                    int slot = i % specs.Count;
                    ParcelSpec spec = specs[slot];
                    spec.Fragile |= properties[i].fragile;
                    spec.Heavy |= properties[i].heavy;
                    if (properties[i].storage != StorageKind.Normal) spec.Storage = properties[i].storage;
                    specs[slot] = spec;
                }
            }

            // Big boxes low, small boxes high: sorted by ground plan and stood in towers, a box only ever
            // on one whose top it fits inside. Any tower comes apart from any box up, once the film is cut.
            specs.Sort((a, b) => CompareForPacking(balance, a, b));
            if (day == 1 && !FitsIntro(specs, balance))
            {
                // Shape diversity is secondary to a complete introductory manifest. Retain every property.
                bool fits = false;
                foreach (ParcelShapeEntry shape in balance.parcelShapes)
                {
                    if (shape.weight <= 0f) continue;
                    for (int i = 0; i < specs.Count; i++)
                    {
                        ParcelSpec spec = specs[i];
                        spec.Shape = shape.shape;
                        specs[i] = spec;
                    }
                    if (FitsIntro(specs, balance)) { fits = true; break; }
                }
                if (!fits)
                {
                    Debug.LogError("[BOXCO] No legal introductory shape set fits the pallet.", this);
                    return false;
                }
            }


            // Day one's pallet is already on the floor when the crew walk in - there was no evening
            // for it to arrive in (tech plan C22). Every later one arrives on the vehicle's bed and is
            // the crew's to get off it.
            Vector3 firstSpot = FirstPalletSpot();
            _palletCounter++;
            var record = new PalletRecord
            {
                Number = _palletCounter,
                Cut = 0,
                OnBed = (byte)(day == 1 ? 0 : 1),
                X = firstSpot.x,
                Z = firstSpot.z,
                Yaw = 0f
            };

            _pallets.Add(record);

            // Synchronously, so the base exists on the host in this very frame and the parcels can be
            // parked on it. Clients race the record against the cargo and retry the placement.
            keeper.EnsureBuilt(this);
            Pallet pallet = keeper.Find(record.Number);
            if (pallet == null)
            {
                _pallets.RemoveAt(_pallets.Count - 1);
                Debug.LogError("[BOXCO] Pallet scenery failed to build on the host.", this);
                return false;
            }

            int packed = PackTowers(pallet, specs, balance);
            Debug.Log($"[BOXCO] Pallet {record.Number} packed for day {day}: {packed} of {specs.Count} parcels.");

            if (day == 1)
            {
                if (packed != balance.firstDayParcels)
                {
                    foreach (PlannedClient plan in _tomorrowPlan) Remove(SurfaceRegistry.FindParcel(plan.ParcelObjectId));
                    _tomorrowPlan.Clear();
                    for (int i = _pallets.Count - 1; i >= 0; i--)
                        if (_pallets[i].Number == record.Number) _pallets.RemoveAt(i);
                    Debug.LogError("[BOXCO] Introductory cargo creation failed; waiting for corrected content.", this);
                    return false;
                }
                ShufflePlan(_tomorrowPlan);
                int today = Mathf.Clamp(balance.firstDayClients, 0, _tomorrowPlan.Count);
                _deferredDayTwo.AddRange(_tomorrowPlan.GetRange(today, _tomorrowPlan.Count - today));
                _tomorrowPlan.RemoveRange(today, _tomorrowPlan.Count - today);
            }
            else
            {
                if (day == 2)
                {
                    foreach (PlannedClient deferred in _deferredDayTwo)
                        if (SurfaceRegistry.FindParcel(deferred.ParcelObjectId) != null) _tomorrowPlan.Add(deferred);
                    _deferredDayTwo.Clear();
                }
                PlanBringers(balance, day);
                ShufflePlan(_tomorrowPlan);
            }
            return true;
        }

        /// <summary>Where the first day's pallet stands: in the bay, clear of the vehicle's run.</summary>
        private Vector3 FirstPalletSpot() => DepotGreyboxBuilder.FirstPalletSpot(_registry.Greybox);

        public IEnumerable<RubbishRecord> RubbishRecords => _rubbish;

        public bool HasRubbish(ushort number)
        {
            foreach (RubbishRecord record in _rubbish)
            {
                if (record.Number == number)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The film this player is carrying, if any, as its record number; -1 for none.</summary>
        public int RubbishCarriedBy(int clientId)
        {
            foreach (RubbishRecord record in _rubbish)
            {
                if (record.Carrier == clientId)
                {
                    return record.Number;
                }
            }

            return -1;
        }

        // -------------------------------------------------------------------------------------------------
        // Rubbish. Picked up, put down, thrown away: three requests, one rule about hands.
        // -------------------------------------------------------------------------------------------------

        public void RequestTakeRubbish(ushort number) => ServerRequestTakeRubbish(number);

        public RubbishBinRecord BinState => _bin.Value;

        public void RequestBinRubbish(ushort number, bool outdoor) => ServerRequestBinRubbish(number, outdoor);

        public void RequestEmptyBin() => ServerRequestEmptyBin();

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestTakeRubbish(ushort number, NetworkConnection sender = null)
        {
            NetworkPlayer player = NetworkPlayer.SenderFor(this, sender);
            if (player == null || !HandsFree(sender.ClientId))
            {
                return;
            }

            for (int i = 0; i < _rubbish.Count; i++)
            {
                RubbishRecord record = _rubbish[i];
                if (record.Number != number || record.IsCarried)
                {
                    continue;
                }

                Rubbish heap = RubbishKeeper.Instance != null ? RubbishKeeper.Instance.Find(number) : null;
                if (heap == null) return;
                if (!DroppedItemBody.InReach(player, heap.GetComponent<Collider>(), Balance))
                {
                    player.Notice("Слишком далеко");
                    return;
                }

                StopLooseItem(number);
                record.Carrier = sender.ClientId;
                _rubbish[i] = record;
                return;
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestBinRubbish(ushort number, bool outdoor, NetworkConnection sender = null)
        {
            if (sender == null || _registry == null || _registry.Balance == null || _registry.Greybox == null)
            {
                return;
            }

            NetworkPlayer player = NetworkPlayer.Find(sender.ClientId);
            RubbishBinRecord bin = _bin.Value;
            Vector3 target = outdoor ? _registry.Greybox.skipSpot.Point
                : RubbishBin.Instance != null ? RubbishBin.Instance.transform.position : Vector3.zero;
            if (player == null || (!outdoor && RubbishBin.Instance == null)
                || Flat(target - player.transform.position) > _registry.Balance.interactReach + 0.8f)
            {
                return;
            }

            if (!outdoor && bin.Fill >= _registry.Balance.binCapacity)
            {
                player.Notice("Бак полон — к уличному контейнеру");
                return;
            }

            for (int i = 0; i < _rubbish.Count; i++)
            {
                if (_rubbish[i].Number == number && _rubbish[i].Carrier == sender.ClientId)
                {
                    _rubbish.RemoveAt(i);
                    if (!outdoor)
                    {
                        bin.Fill++;
                        _bin.Value = bin;
                    }

                    return;
                }
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestEmptyBin(NetworkConnection sender = null)
        {
            if (sender == null || _registry == null || _registry.Greybox == null || _bin.Value.Fill == 0)
            {
                return;
            }

            NetworkPlayer player = NetworkPlayer.Find(sender.ClientId);
            if (player == null || !BinAtSkip(player.transform.position))
            {
                return;
            }

            RubbishBinRecord bin = _bin.Value;
            bin.Fill = 0;
            _bin.Value = bin;
        }

        public bool BinAtSkip(Vector3 playerPosition)
        {
            JackRecord jack = _jack.Value;
            if (Balance == null || _registry.Greybox == null || jack.IsDriven || jack.IsLowering
                || jack.Forks < Balance.jackPumpsToLift
                || !jack.Carries(JackLoadKind.RubbishBin, 0))
            {
                return false;
            }

            DepotGreyboxConfig greybox = _registry.Greybox;
            Vector3 skip = greybox.skipSpot.Point;
            float half = Mathf.Max(greybox.binPalletSize.x, greybox.binPalletSize.y) * 0.5f;
            return Flat(skip - playerPosition) <= SkipReach && Flat(skip - jack.WorldSeat) <= SkipReach + half;
        }

        /// <summary>Host side: the film a leaving player was carrying lands where they stood.</summary>
        private void ServerDropRubbishOf(int clientId)
        {
            for (int i = 0; i < _rubbish.Count; i++)
            {
                RubbishRecord record = _rubbish[i];
                if (record.Carrier != clientId)
                {
                    continue;
                }

                NetworkPlayer player = NetworkPlayer.Find(clientId);
                Vector3 at = player != null ? player.transform.position : Vector3.zero;
                record.Carrier = -1;
                record.X = at.x;
                record.Z = at.z;
                record.Yaw = 0f;
                _rubbish[i] = record;
            }
        }

        /// <summary>
        /// Whether this player's hands are empty: no box, no tool, no rubbish. The one rule of §10,
        /// asked here by the host for everything a client can only predict.
        /// </summary>
        internal bool HandsFree(int clientId)
        {
            NetworkPlayer player = NetworkPlayer.Find(clientId);
            if (player == null || (player.Carrier != null && player.Carrier.Carried != null))
            {
                return false;
            }

            for (int i = 0; i < _toolHolders.Count; i++)
            {
                if (_toolHolders[i] == clientId)
                {
                    return false;
                }
            }

            if (_jack.Value.Driver == clientId)
            {
                return false;
            }

            return RubbishCarriedBy(clientId) < 0;
        }

        /// <summary>Whether any pallet is still on the vehicle's bed. The bed and the button both ask.</summary>
        public bool PalletOnBed
        {
            get
            {
                foreach (PalletRecord record in _pallets)
                {
                    if (record.IsOnBed)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        // -------------------------------------------------------------------------------------------------
        // The jack (§10.1, §10.2). One record says all of it: where it stands, how its handle is turned, how
        // high the forks are, who holds the handle and what rides the forks. The driver's machine moves it
        // and says where it went; the host checks the claim and writes it down. Who drives, every pump and
        // every lowering are the host's decisions, like everything that moves cargo.
        // -------------------------------------------------------------------------------------------------

        /// <summary>The jack as the host last wrote it.</summary>
        public JackRecord JackState => _jack.Value;

        /// <summary>Whether this pallet is riding the jack's forks.</summary>
        public bool PalletOnJack(ushort number) => _jack.Value.Carries(JackLoadKind.Pallet, number);

        /// <summary>How long ago a tick was, on any machine.</summary>
        public float SecondsSinceTick(uint tick)
        {
            uint now = TimeManager.Tick;
            return now <= tick ? 0f : (float)((now - tick) * TimeManager.TickDelta);
        }

        /// <summary>Takes the handle. Refused if somebody already has it, or if these hands are full.</summary>
        public void RequestDriveJack()
        {
            CoopTrace.Log(this, "jack", "request", ClientManager.Connection.ClientId);
            ServerRequestDriveJack();
        }

        /// <summary>Lets go of the handle. The jack stays where it is, forks and load as they are (§10.2).</summary>
        public void RequestLeaveJack() => ServerRequestLeaveJack();

        /// <summary>The driver's machine, every tick it moved: where the jack is now.</summary>
        public void RequestJackPose(Vector3 origin, float yaw, float steer, uint revision) =>
            ServerRequestJackPose(origin.x, origin.z, yaw, steer, revision);

        /// <summary>One notch of the wheel up: one pump.</summary>
        public void RequestJackPump() => ServerRequestJackPump();

        /// <summary>One notch down: the lever to lowering, and the forks sink to the bottom.</summary>
        public void RequestJackLower() => ServerRequestJackLower();

        /// <summary>Asks the host to throw an empty grounded pallet into the skip outside.</summary>
        public void RequestDisposePallet(ushort number) => ServerRequestDisposePallet(number);

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestDriveJack(NetworkConnection sender = null)
        {
            JackRecord jack = _jack.Value;
            NetworkPlayer player = NetworkPlayer.SenderFor(this, sender);
            if (player == null || !WorldReady || jack.IsDriven || !HandsFree(sender.ClientId))
            {
                string reason = player == null ? "sender-not-ready" : !WorldReady ? "world-not-ready"
                    : jack.IsDriven ? "already-driven" : "hands-full";
                RejectAction(sender, "jack", reason);
                return;
            }

            // Within ordinary reach of any part of it - the whole collider answers (§10.2) - on the host's
            // own copy of the jack.
            Jack body = Jack.Instance;
            if (body == null)
            {
                RejectAction(sender, "jack", "jack-not-built");
                return;
            }

            float nearest = float.MaxValue;
            Vector3 eye = player.transform.position + Vector3.up * 1f;
            foreach (Collider part in body.GetComponentsInChildren<Collider>())
            {
                if (part.GetComponentInParent<JackLoad>() != null)
                {
                    continue;
                }

                nearest = Mathf.Min(nearest, Flat(part.ClosestPoint(eye) - eye));
            }

            if (nearest > _registry.Balance.interactReach + 0.3f)
            {
                RejectAction(sender, "jack", $"out-of-reach distance={nearest:F2}");
                player.Notice("Слишком далеко");
                return;
            }

            CoopTrace.Log(this, "jack", "accepted", sender.ClientId);
            _jackPoseRevision = 0;
            jack.Driver = sender.ClientId;
            _jack.Value = jack;
            _jackPoseTime = Time.time;
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestLeaveJack(NetworkConnection sender = null)
        {
            if (sender != null)
            {
                ServerReleaseJackOf(sender.ClientId);
            }
        }

        /// <summary>
        /// Host side: whoever holds the handle lets go. The jack stays where it stands with its forks and
        /// whatever is on them as they were (§10.2) - the same whether they pressed the button or left.
        /// </summary>
        private void ServerReleaseJackOf(int clientId)
        {
            JackRecord jack = _jack.Value;
            if (clientId < 0 || jack.Driver != clientId)
            {
                return;
            }

            jack.Driver = -1;
            _jack.Value = jack;
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestJackPose(float x, float z, float yaw, float steer, uint revision, NetworkConnection sender = null)
        {
            JackRecord jack = _jack.Value;
            if (sender == null || _registry == null || jack.Driver != sender.ClientId || revision != _jackPoseRevision
                || float.IsNaN(x) || float.IsNaN(z) || float.IsNaN(yaw) || float.IsNaN(steer))
            {
                return;
            }

            // The motion and what it runs into are the driver's machine's (tech plan C120); this only refuses
            // what no push could have done since the last pose - faster than the jack goes, or a handle past
            // its stop. A refused pose leaves the record where it was, and the driver's machine snaps back.
            BalanceConfig balance = _registry.Balance;
            float elapsed = Mathf.Min(Time.time - _jackPoseTime, 0.5f);
            float fastest = Mathf.Max(balance.jackPushSpeed, balance.jackPullSpeed);
            float allowed = fastest * (balance.jackPoseSlack * elapsed + 2f * (float)TimeManager.TickDelta);
            float moved = new Vector2(x - jack.X, z - jack.Z).magnitude;
            bool turned = Mathf.Abs(Mathf.DeltaAngle(jack.Yaw, yaw)) > 0.001f;
            if (moved > allowed || Mathf.Abs(steer) > balance.jackSteerMax + 1f
                || float.IsInfinity(yaw)
                || (moved == 0f && turned)
                || (jack.HoldsChassis(balance) && moved > 0f))
            {
                // Poses already in flight use the old revision. One reliable correction covers them all.
                if (_jackPoseRevision == 0)
                {
                    string reason = moved > allowed ? "speed" : Mathf.Abs(steer) > balance.jackSteerMax + 1f
                        ? "steer-limit" : jack.HoldsChassis(balance) ? "chassis-held" : "invalid-yaw";
                    CoopTrace.Log(this, "jack", "pose-rejected", sender.ClientId, reason);
                }
                TargetCorrectJackPose(sender, jack, ++_jackPoseRevision);
                return;
            }

            jack.X = x;
            jack.Z = z;
            jack.Yaw = Mathf.Repeat(yaw, 360f);
            jack.Steer = steer;
            _jack.Value = jack;
            _jackPoseTime = Time.time;
        }

        [TargetRpc]
        private void TargetCorrectJackPose(NetworkConnection connection, JackRecord record, uint revision)
        {
            if (revision == 1)
                CoopTrace.Log(this, "jack", "pose-correction", record.Driver);
            NetworkPlayer.Local?.GetComponent<JackDriver>()?.CorrectPose(record, revision);
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestJackPump(NetworkConnection sender = null)
        {
            JackRecord jack = _jack.Value;
            if (sender == null || _registry == null || jack.Driver != sender.ClientId || jack.IsLowering)
            {
                return;
            }

            BalanceConfig balance = _registry.Balance;
            int pumps = Mathf.Max(1, balance.jackPumpsToLift);
            if (jack.Forks >= pumps)
            {
                return;
            }

            if (!jack.HasLoad)
            {
                float ground = JackGeometry.GroundAt(JackGeometry.Middle(jack.Origin, jack.Yaw, balance)
                    + Vector3.up * (Jack.Instance != null ? Jack.Instance.Ground : 0f));
                JackLoad taken = JackGeometry.FindSeated(jack.Origin, jack.Yaw, ground, balance);
                if (taken == null || (taken.Kind == JackLoadKind.Pallet && !HasPallet(taken.Number)))
                {
                    return;
                }

                jack.LoadKind = taken.Kind;
                jack.Load = taken.Number;
                Vector3 offset = Quaternion.Euler(0f, -jack.Yaw, 0f) * (taken.transform.position - jack.Origin);
                jack.LoadOffset = new Vector2(offset.x, offset.z);
                jack.LoadYaw = Mathf.DeltaAngle(jack.Yaw, taken.transform.eulerAngles.y);
                if (taken.Kind == JackLoadKind.Pallet)
                {
                    ServerPalletOntoJack(taken);
                }
                else if (taken.Kind == JackLoadKind.Scales)
                {
                    ServerScalesOntoJack(taken);
                }
                else if (taken.Kind == JackLoadKind.RubbishBin)
                {
                    ServerBinOntoJack(taken);
                }
            }

            jack.Forks++;
            _jack.Value = jack;
            RefreshBedLock();
        }

        /// <summary>A pallet the forks have taken is off the bed, wherever the jack is (§10.1).</summary>
        private void ServerPalletOntoJack(JackLoad taken)
        {
            for (int i = 0; i < _pallets.Count; i++)
            {
                PalletRecord record = _pallets[i];
                if (record.Number != taken.Number)
                {
                    continue;
                }

                Vector3 at = taken.transform.position;
                record.X = at.x;
                record.Z = at.z;
                record.Yaw = taken.transform.eulerAngles.y;
                record.OnBed = 0;
                _pallets[i] = record;
            }
        }

        private void ServerScalesOntoJack(JackLoad taken)
        {
            for (int i = 0; i < _equipment.Count; i++)
            {
                EquipmentRecord record = _equipment[i];
                if (record.Number != taken.Number || record.KindOf != EquipmentKind.Scales)
                {
                    continue;
                }

                Vector3 at = taken.transform.position;
                record.X = at.x;
                record.Z = at.z;
                record.Yaw = taken.transform.eulerAngles.y;
                _equipment[i] = record;
                return;
            }
        }

        private void ServerBinOntoJack(JackLoad taken)
        {
            RubbishBinRecord record = _bin.Value;
            Vector3 at = taken.transform.position;
            record.X = at.x;
            record.Z = at.z;
            record.Yaw = taken.transform.eulerAngles.y;
            _bin.Value = record;
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestJackLower(NetworkConnection sender = null)
        {
            JackRecord jack = _jack.Value;
            if (sender == null || jack.Driver != sender.ClientId || !jack.CanLower)
            {
                return;
            }

            jack.Lowering = 1;
            jack.LowerTick = TimeManager.Tick;
            _jack.Value = jack;
        }

        /// <summary>
        /// Host side, every frame: forks that have finished sinking are at the bottom, and whatever rode them
        /// stands where they set it down - on the floor, or back on the vehicle's bed if that is where it was.
        /// </summary>
        private void ServerUpdateJack()
        {
            JackRecord jack = _jack.Value;
            if (!jack.IsLowering || SecondsSinceTick(jack.LowerTick) < JackGeometry.LowerSeconds(jack, _registry.Balance))
            {
                return;
            }

            JackLoadKind kind = jack.LoadKind;
            ushort number = jack.Load;

            // Where the pallet stands goes out before the forks let go of it, for the same reason as taking it.
            if (kind == JackLoadKind.Pallet)
            {
                ServerSetPalletDown(number, jack);
            }
            else if (kind == JackLoadKind.Scales)
            {
                ServerSetScalesDown(number, jack);
            }
            else if (kind == JackLoadKind.RubbishBin)
            {
                ServerSetBinDown(jack);
            }

            jack.Forks = 0;
            jack.Lowering = 0;
            jack.LoadKind = JackLoadKind.None;
            jack.Load = 0;
            jack.LoadOffset = Vector2.zero;
            jack.LoadYaw = 0f;
            _jack.Value = jack;
            RefreshBedLock();
        }

        private void ServerSetPalletDown(ushort number, JackRecord jack)
        {
            Vector3 seat = jack.WorldSeat;
            for (int i = 0; i < _pallets.Count; i++)
            {
                PalletRecord record = _pallets[i];
                if (record.Number != number)
                {
                    continue;
                }

                record.X = seat.x;
                record.Z = seat.z;
                record.Yaw = jack.WorldLoadYaw;

                // Set down inside the vehicle it goes back on the bed - the only place a pallet stands in there.
                record.OnBed = (byte)(IsOverBed(seat) ? 1 : 0);
                _pallets[i] = record;
            }
        }

        private void ServerSetScalesDown(ushort number, JackRecord jack)
        {
            Vector3 seat = jack.WorldSeat;
            for (int i = 0; i < _equipment.Count; i++)
            {
                EquipmentRecord record = _equipment[i];
                if (record.Number != number || record.KindOf != EquipmentKind.Scales)
                {
                    continue;
                }

                record.X = seat.x;
                record.Z = seat.z;
                record.Yaw = jack.WorldLoadYaw;
                _equipment[i] = record;
                return;
            }
        }

        private void ServerSetBinDown(JackRecord jack)
        {
            Vector3 seat = jack.WorldSeat;
            RubbishBinRecord record = _bin.Value;
            record.X = seat.x;
            record.Z = seat.z;
            record.Yaw = jack.WorldLoadYaw;
            _bin.Value = record;
        }

        private float SkipReach => _registry.Balance.interactReach
            + Mathf.Max(_registry.Greybox.skipSize.x, _registry.Greybox.skipSize.z) * 0.5f + 0.6f;

        // Both the prompt and the host select against the recorded floor pose. A carried pallet's
        // floor pose is stale until lowering finishes.
        public Pallet GroundPalletAtSkip(Vector3 playerPosition)
        {
            PalletKeeper keeper = PalletKeeper.Instance;
            if (keeper == null || Balance == null || _registry.Greybox == null)
            {
                return null;
            }

            Vector3 skip = _registry.Greybox.skipSpot.Point;
            if (Flat(playerPosition - skip) > SkipReach)
            {
                return null;
            }

            Pallet nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (PalletRecord record in _pallets)
            {
                if (record.IsOnBed || PalletOnJack(record.Number))
                {
                    continue;
                }

                Pallet pallet = keeper.Find(record.Number);
                if (pallet == null)
                {
                    continue;
                }

                Vector3 at = new Vector3(record.X, 0f, record.Z);
                float distance = Flat(at - skip);
                if (distance > SkipReach + pallet.Footprint.z * 0.5f
                    || Flat(playerPosition - at) > _registry.Balance.interactReach + pallet.Footprint.z)
                {
                    continue;
                }

                if (nearest == null || (pallet.IsEmpty && !nearest.IsEmpty)
                    || (pallet.IsEmpty == nearest.IsEmpty && distance < nearestDistance))
                {
                    nearest = pallet;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestDisposePallet(ushort number, NetworkConnection sender = null)
        {
            NetworkPlayer player = sender != null ? NetworkPlayer.Find(sender.ClientId) : null;
            if (player == null || _jack.Value.Driver == sender.ClientId || PalletOnJack(number))
            {
                return;
            }

            Pallet pallet = GroundPalletAtSkip(player.transform.position);
            if (pallet == null || pallet.Number != number || !pallet.IsEmpty)
            {
                return;
            }

            for (int i = 0; i < _pallets.Count; i++)
            {
                if (_pallets[i].Number == number)
                {
                    // A placement RPC may arrive before the keeper destroys this surface.
                    pallet.Base.enabled = false;
                    _pallets.RemoveAt(i);
                    return;
                }
            }
        }

        private static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }

        /// <summary>
        /// Whether the evening's cargo, or the jack, is still inside the vehicle: a pallet on the bed, or the
        /// jack - loaded or not - standing over it. A pallet on the forks is out only once wheeled clear of
        /// the bed (§10.1 «после полного извлечения»), and an empty jack left in there would leave with it.
        /// </summary>
        public bool PalletInVehicle
        {
            get
            {
                foreach (PalletRecord record in _pallets)
                {
                    if (record.IsOnBed)
                    {
                        return true;
                    }
                }

                JackRecord jack = _jack.Value;
                if (!jack.IsPlaced || _registry == null)
                {
                    return false;
                }

                Vector3 far = jack.Origin + JackGeometry.Forward(jack.Yaw)
                              * (_registry.Balance.jackForkStart + _registry.Balance.jackForkLength);
                return IsOverBed(jack.Origin) || IsOverBed(far);
            }
        }

        private bool IsOverBed(Vector3 world)
        {
            if (_bed == null)
            {
                return false;
            }

            Vector3 local = _bed.transform.InverseTransformPoint(world);
            float width = _bed.Cells.x * _bed.CellSize;
            float depth = _bed.Cells.y * _bed.CellSize;
            return local.x >= 0f && local.x <= width && local.z >= 0f && local.z <= depth;
        }

        /// <summary>
        /// The bed takes no outbound while a pallet is on it: the pallet comes off first, then loading
        /// (C20). The lock is a reason string on the surface, the same mechanism the pallet's own base
        /// uses, so a client's prediction refuses it for the same words the host will.
        /// </summary>
        private void RefreshBedLock()
        {
            _bed?.SetPlacementLocked(PalletOnBed ? "Сначала выгрузить паллет" : null);
        }

        // -------------------------------------------------------------------------------------------------
        // The shop. The ledger on the base desk, read at night: kits by the piece, equipment by the
        // record. Everything here is the host's decision; a client's copy of CanBuy only decides which
        // lines are worth pressing, and it refuses for the same words the host will.
        // -------------------------------------------------------------------------------------------------

        /// <summary>How many of a line may be owned.</summary>
        public int LimitOf(ShopEntry entry)
        {
            return entry.maxOwned;
        }

        public bool CanBuy(int index, out string reason)
        {
            reason = null;
            if (_registry == null || _registry.Balance == null || _registry.Balance.shop == null
                || index < 0 || index >= _registry.Balance.shop.Length)
            {
                reason = "Такого в журнале нет";
                return false;
            }

            ShopEntry entry = _registry.Balance.shop[index];
            if (_phase.Value != ShiftPhase.Night)
            {
                reason = "Только ночью";
                return false;
            }

            if (_progress.Value < entry.progressRequired)
            {
                reason = $"Откроется при прогрессе {entry.progressRequired}";
                return false;
            }

            if (entry.kind == EquipmentKind.PackingKit)
            {
                if (_kitsLeft.Value >= KitShelfCapacity)
                {
                    reason = "На полке верстака нет места";
                    return false;
                }
            }
            else
            {
                int limit = LimitOf(entry);
                if (Owned(entry.kind) >= limit)
                {
                    reason = limit <= 1 ? "Уже есть" : "Больше не поместится";
                    return false;
                }
            }

            if (_money.Value < entry.price)
            {
                reason = "Не хватает денег";
                return false;
            }

            return true;
        }

        public void RequestBuy(int index) => ServerRequestBuy((byte)index);

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestBuy(byte index, NetworkConnection sender = null)
        {
            if (sender == null)
            {
                return;
            }

            if (!CanBuy(index, out string reason))
            {
                Notify(sender.ClientId, reason);
                return;
            }

            ShopEntry entry = _registry.Balance.shop[index];
            _money.Value -= entry.price;

            if (entry.kind == EquipmentKind.PackingKit)
            {
                _kitsLeft.Value += 1;
            }
            else
            {
                // The next of its kind, on the spot the greybox would have built it: index n for the
                // n-th rack, cabin n for the n-th cabin. Moving it is M9.2's business.
                _equipmentCounter++;
                _equipment.Add(EquipmentKeeper.Make(
                    _equipmentCounter, entry.kind, Owned(entry.kind), _registry.Greybox, _registry.Balance));
            }

            ShiftReport report = _report.Value;
            report.PurchaseCount++;
            report.PurchaseSpend += entry.price;
            _report.Value = report;

            Log(ShiftEventKind.Purchased, sender.ClientId, -entry.price, 0);
            Notify(sender.ClientId, $"Куплено: {entry.title}");
            Debug.Log($"[BOXCO] Bought {entry.id} for ${entry.price}.");
        }

        public void RequestMoveEquipment(ushort number, Vector3 at, float yaw) =>
            ServerRequestMoveEquipment(number, at, yaw);

        /// <summary>
        /// Rearranging (GDD v2.2 §01: night only). The pose is the only thing that changes; the boxes on
        /// the piece are parented to its shelves and come along on every machine by themselves.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestMoveEquipment(ushort number, Vector3 at, float yaw, NetworkConnection sender = null)
        {
            if (sender == null || _registry == null || _registry.Balance == null)
            {
                return;
            }

            if (_phase.Value != ShiftPhase.Night)
            {
                Notify(sender.ClientId, "Переставлять — только ночью");
                return;
            }

            if (!HandsFree(sender.ClientId))
            {
                return;
            }

            for (int i = 0; i < _equipment.Count; i++)
            {
                EquipmentRecord record = _equipment[i];
                if (record.Number != number)
                {
                    continue;
                }

                if (record.KindOf == EquipmentKind.Scales)
                {
                    NetworkPlayer.Find(sender.ClientId)?.Notice("Весы переставляют рохлей");
                    return;
                }

                NetworkPlayer player = NetworkPlayer.Find(sender.ClientId);
                EquipmentPiece piece = EquipmentKeeper.Instance != null ? EquipmentKeeper.Instance.FindPiece(number) : null;
                if (player == null || piece == null)
                {
                    return;
                }

                Vector3 gap = at - player.transform.position;
                gap.y = 0f;
                Bounds footprint = piece.Footprint;
                float reach = _registry.Balance.furnitureReach + Mathf.Max(footprint.size.x, footprint.size.z);
                if (gap.magnitude > reach)
                {
                    player.Notice("Слишком далеко");
                    return;
                }

                yaw = Mathf.Repeat(Mathf.Round(yaw / 90f) * 90f, 360f);
                at.y = 0f;
                if (!EquipmentKeeper.IsFloorFree(piece, at, yaw))
                {
                    player.Notice("Здесь не встанет");
                    return;
                }

                record.X = at.x;
                record.Z = at.z;
                record.Yaw = yaw;
                _equipment[i] = record;
                return;
            }
        }

        /// <summary>What the depot opens with, from the config. The keeper on every machine builds it.</summary>
        private void SeedStartingEquipment()
        {
            _equipment.Clear();
            if (_registry == null || _registry.Greybox == null || _registry.Balance == null)
            {
                return;
            }

            var starting = new List<EquipmentRecord>();
            EquipmentKeeper.StartingRecords(_registry.Greybox, _registry.Balance, starting);
            foreach (EquipmentRecord record in starting)
            {
                _equipment.Add(record);
            }

            _equipmentCounter = (ushort)starting.Count;
        }

        private static bool FitsIntro(List<ParcelSpec> specs, BalanceConfig balance)
        {
            int edge = Mathf.Max(1, balance.palletCells);
            var used = new bool[edge, edge];
            var tops = new List<Vector3Int>();
            var heights = new List<int>();
            foreach (ParcelSpec spec in specs)
            {
                Vector3Int size = balance.GetParcelFootprint(spec.Shape);
                var plan = new Vector2Int(size.x, size.z);
                if (size.y > balance.palletHeightCells) return false;
                int best = -1;
                for (int i = 0; i < tops.Count; i++)
                {
                    Vector3Int top = tops[i];
                    if (heights[i] + size.y <= balance.palletHeightCells
                        && TryFitInside(plan, new Vector2Int(top.x, top.z), out _)
                        && (best < 0 || top.x * top.z < tops[best].x * tops[best].z)) best = i;
                }
                if (best >= 0)
                {
                    tops[best] = size;
                    heights[best] += size.y;
                    continue;
                }
                bool placed = false;
                for (byte turn = 0; turn < 2 && !placed; turn++)
                {
                    Vector2Int footprint = ParcelOrientation.Turn(plan, turn);
                    for (int y = 0; y + footprint.y <= edge && !placed; y++)
                        for (int x = 0; x + footprint.x <= edge && !placed; x++)
                        {
                            bool free = true;
                            for (int dx = 0; dx < footprint.x; dx++)
                                for (int dy = 0; dy < footprint.y; dy++) free &= !used[x + dx, y + dy];
                            if (!free) continue;
                            for (int dx = 0; dx < footprint.x; dx++)
                                for (int dy = 0; dy < footprint.y; dy++) used[x + dx, y + dy] = true;
                            placed = true;
                        }
                }
                if (!placed) return false;
                tops.Add(size);
                heights.Add(size.y);
            }
            return true;
        }

        private struct Tower
        {
            public Parcel Top;

            /// <summary>The top box's face in cells, in its own frame - the frame its top grid uses.</summary>
            public Vector2Int TopPlan;

            public int Height;
        }

        /// <summary>
        /// Stands the manifest on the pallet in towers - each box on the base or on a box whose top it
        /// fits inside, turned a quarter if that is what it takes, centred on it, up to the film - and
        /// plans the owner of every box put down.
        ///
        /// Towers rather than layers, because the crew may now take any box with whatever stands on it:
        /// a box has to be resting on something that leaves with it, and a layer plate does not. One box
        /// per top keeps every tower readable; it is not trying to be the tightest packing.
        /// </summary>
        private int PackTowers(Pallet pallet, List<ParcelSpec> specs, BalanceConfig balance)
        {
            StorageSurface baseSurface = pallet.Base;
            int maxHeight = Mathf.Max(1, balance.palletHeightCells);
            var towers = new List<Tower>();
            int packed = 0;

            foreach (ParcelSpec spec in specs)
            {
                Vector3Int size = balance.GetParcelFootprint(spec.Shape);
                var plan = new Vector2Int(size.x, size.z);

                // The tower whose top fits this box most snugly, if it has room left under the film.
                int best = -1;
                byte bestTurn = 0;
                for (int i = 0; i < towers.Count; i++)
                {
                    Tower tower = towers[i];
                    if (tower.Height + size.y > maxHeight || !TryFitInside(plan, tower.TopPlan, out byte turn))
                    {
                        continue;
                    }

                    if (best < 0 || Area(tower.TopPlan) < Area(towers[best].TopPlan))
                    {
                        best = i;
                        bestTurn = turn;
                    }
                }

                StorageSurface onto;
                Vector2Int origin;
                byte orientation;
                if (best >= 0)
                {
                    onto = towers[best].Top.Top;
                    orientation = bestTurn;
                    Vector2Int turned = ParcelOrientation.Turn(plan, orientation);
                    Vector2Int top = towers[best].TopPlan;
                    origin = new Vector2Int((top.x - turned.x) / 2, (top.y - turned.y) / 2);
                }
                else if (TryFindSlot(baseSurface, plan, out origin, out orientation))
                {
                    onto = baseSurface;
                }
                else
                {
                    continue;
                }

                Parcel parcel = ParcelFactory.Create(_registry, baseSurface.transform.position, spec);
                if (parcel == null)
                {
                    continue;
                }

                parcel.ServerPark(onto, origin, orientation);
                if (parcel.Surface != onto)
                {
                    Remove(parcel);
                    continue;
                }
                packed++;

                if (best >= 0)
                {
                    Tower tower = towers[best];
                    tower.Top = parcel;
                    tower.TopPlan = plan;
                    tower.Height += size.y;
                    towers[best] = tower;
                }
                else
                {
                    towers.Add(new Tower { Top = parcel, TopPlan = plan, Height = size.y });
                }

                _tomorrowPlan.Add(new PlannedClient
                {
                    Errand = CustomerErrand.Collect,
                    ParcelObjectId = parcel.ObjectId,
                    Recipient = (short)parcel.Recipient
                });
            }

            if (packed < specs.Count)
            {
                Debug.LogWarning($"[BOXCO] Pallet ran out of room; {specs.Count - packed} parcels not sent.");
            }

            return packed;
        }

        private static int Area(Vector2Int plan) => plan.x * plan.y;

        /// <summary>Larger ground plan first, then taller, then by shape, so the same manifest always packs the same way.</summary>
        private static int CompareForPacking(BalanceConfig balance, ParcelSpec a, ParcelSpec b)
        {
            Vector3Int sa = balance.GetParcelFootprint(a.Shape);
            Vector3Int sb = balance.GetParcelFootprint(b.Shape);
            int byArea = (sb.x * sb.z).CompareTo(sa.x * sa.z);
            if (byArea != 0)
            {
                return byArea;
            }

            int byHeight = sb.y.CompareTo(sa.y);
            return byHeight != 0 ? byHeight : a.Shape.CompareTo(b.Shape);
        }

        /// <summary>
        /// Whether a ground plan lies inside a face, square or turned a quarter, and which. Square is tried
        /// first, so a box that fits both ways goes down the way it was described.
        /// </summary>
        private static bool TryFitInside(Vector2Int plan, Vector2Int face, out byte orientation)
        {
            for (byte turn = 0; turn < 2; turn++)
            {
                Vector2Int turned = ParcelOrientation.Turn(plan, turn);
                if (turned.x <= face.x && turned.y <= face.y)
                {
                    orientation = turn;
                    return true;
                }
            }

            orientation = 0;
            return false;
        }

        private void PlanBringers(BalanceConfig balance, int day)
        {
            int count = balance.bringersDayOne + (day - 1) / Mathf.Max(1, balance.bringersGrowthDays);
            for (int i = 0; i < count; i++)
            {
                _tomorrowPlan.Add(new PlannedClient
                {
                    Errand = CustomerErrand.Bring,
                    ParcelObjectId = -1,
                    BringCount = Random.Range(1, Mathf.Max(1, balance.bringerParcelsMax) + 1)
                });
            }

            // Planned the evening before, so the threshold is read against the progress the crew had
            // when the vehicle came - the day that crosses it is the last one without senders.
            if (_progress.Value < balance.shipmentsUnlockProgress)
            {
                return;
            }

            for (int i = 0; i < Mathf.Max(0, balance.shippersPerDay); i++)
            {
                _tomorrowPlan.Add(new PlannedClient
                {
                    Errand = CustomerErrand.Ship,
                    ParcelObjectId = -1,
                    BringCount = Random.Range(1, Mathf.Max(1, balance.shipperParcelsMax) + 1)
                });
            }
        }

        private static void ShufflePlan(List<PlannedClient> plan)
        {
            for (int i = plan.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (plan[i], plan[j]) = (plan[j], plan[i]);
            }
        }

        /// <summary>
        /// How much cargo one day brings, scaled to the crew and growing with the day number - volume
        /// must outgrow capacity, that is the game's pressure.
        /// </summary>
        private int ManifestSize(BalanceConfig balance, int day)
        {
            if (day == 1) return balance.firstDayParcels;
            int crew = Mathf.Clamp(ServerManager.Clients.Count, 1, 4);
            float t = (crew - 1) / 3f;
            float dayOne = Mathf.Lerp(balance.parcelsDayOneSolo, balance.parcelsDayOneFourPlayers, t);
            int size = Mathf.Min(balance.parcelsPerDayMax,
                Mathf.RoundToInt(dayOne) + balance.parcelsPerDayGrowth * (day - 1));

            // The news the pallet is packed under. Always a smaller day, never a harder one: fewer clients
            // is less money, not a punishment the crew could not have avoided (§09, and the second law).
            WorldEventDefinition news = _registry.EventAt(_newsTomorrow);
            if (news != null && news.Effect == WorldEventEffect.FewerClients)
            {
                size = Mathf.Max(1, Mathf.RoundToInt(size * Mathf.Clamp01(news.Magnitude)));
            }

            return size;
        }

        /// <summary>
        /// Host side: a weighted draw over the world events for the given day. Only news, and at most a
        /// quieter day, can come of it - an event that costs the crew something would be randomness
        /// leading to a penalty. Day one never draws an event that changes anything.
        /// </summary>
        private short PickNews(int day)
        {
            IReadOnlyList<WorldEventDefinition> events = _registry.WorldEvents;
            int total = 0;
            for (int i = 0; i < events.Count; i++)
            {
                if (CanBeNews(events[i], day))
                {
                    total += events[i].Weight;
                }
            }

            if (total <= 0)
            {
                return -1;
            }

            int roll = Random.Range(0, total);
            for (int i = 0; i < events.Count; i++)
            {
                if (!CanBeNews(events[i], day))
                {
                    continue;
                }

                roll -= events[i].Weight;
                if (roll < 0)
                {
                    return (short)i;
                }
            }

            return -1;
        }

        private static bool CanBeNews(WorldEventDefinition definition, int day) =>
            definition != null && definition.Weight > 0 && (day > 1 || definition.AllowedOnDayOne);

        /// <summary>One shape, rolled by the table's weights - a client's own box or a return.</summary>
        private static ParcelShape RollShape(BalanceConfig balance)
        {
            ParcelShapeEntry[] table = balance.parcelShapes;
            if (table == null || table.Length == 0)
            {
                return ParcelShape.Standard;
            }

            var weights = new float[table.Length];
            for (int i = 0; i < table.Length; i++)
            {
                weights[i] = table[i].weight;
            }

            return table[RollIndex(weights)].shape;
        }

        /// <summary>
        /// A day's worth of shapes, dealt rather than rolled: each shape gets its whole share of the
        /// manifest, and only the leftover fractions are drawn by chance. So a day of ten holds all six
        /// shapes in the table's proportions instead of whatever a run of dice happened to say.
        /// </summary>
        private static List<ParcelShape> DealShapes(BalanceConfig balance, int count)
        {
            var dealt = new List<ParcelShape>(count);
            ParcelShapeEntry[] table = balance.parcelShapes;
            if (table == null || table.Length == 0)
            {
                for (int i = 0; i < count; i++)
                {
                    dealt.Add(ParcelShape.Standard);
                }

                return dealt;
            }

            float total = 0f;
            var weights = new float[table.Length];
            for (int i = 0; i < table.Length; i++)
            {
                weights[i] = Mathf.Max(0f, table[i].weight);
                total += weights[i];
            }

            var leftovers = new float[table.Length];
            for (int i = 0; i < table.Length; i++)
            {
                float share = total > 0f ? count * weights[i] / total : 0f;
                int whole = Mathf.FloorToInt(share);
                leftovers[i] = share - whole;
                for (int n = 0; n < whole && dealt.Count < count; n++)
                {
                    dealt.Add(table[i].shape);
                }
            }

            // Each leftover slot goes to one shape, weighted by the fraction it was short, and that shape
            // is then out of the draw - none can come back with more than its share rounded up. Only a
            // rounding crumb or an all-zero table falls through to a plain roll.
            while (dealt.Count < count)
            {
                int pick = RollIndex(leftovers);
                if (pick >= 0)
                {
                    leftovers[pick] = 0f;
                }
                else
                {
                    pick = Mathf.Max(0, RollIndex(weights));
                }

                dealt.Add(table[pick].shape);
            }

            return dealt;
        }

        /// <summary>A weighted pick over non-negative weights, or -1 when they are all zero.</summary>
        private static int RollIndex(float[] weights)
        {
            float total = 0f;
            foreach (float weight in weights)
            {
                total += Mathf.Max(0f, weight);
            }

            if (total <= 0f)
            {
                return -1;
            }

            float roll = Random.value * total;
            for (int i = 0; i < weights.Length; i++)
            {
                roll -= Mathf.Max(0f, weights[i]);
                if (roll <= 0f && weights[i] > 0f)
                {
                    return i;
                }
            }

            for (int i = weights.Length - 1; i >= 0; i--)
            {
                if (weights[i] > 0f)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int CountAliveParcels()
        {
            int count = 0;
            foreach (Parcel parcel in SurfaceRegistry.AllParcels)
            {
                if (parcel != null)
                {
                    count++;
                }
            }

            return count;
        }

        // -------------------------------------------------------------------------------------------------
        // The window. Host side.
        // -------------------------------------------------------------------------------------------------

        private void CollectCounters()
        {
            _counters.Clear();
            int windows = _registry.Greybox != null ? Mathf.Max(1, _registry.Greybox.serviceWindowCount) : 1;
            for (int i = 0; i < windows; i++)
            {
                StorageSurface counter = SurfaceRegistry.Resolve(SurfaceKind.Shelf, SurfaceIds.ServiceWindow + i);
                if (counter == null)
                {
                    Debug.LogError($"[BOXCO] Window {i} has no counter, so nothing can be handed over there.", this);
                    continue;
                }

                _counters.Add(counter);
            }
        }

        private void UpdateCustomers()
        {
            BalanceConfig balance = _registry.Balance;

            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                Customer customer = _queue[i];
                if (customer == null)
                {
                    _queue.RemoveAt(i);
                    continue;
                }

                // Their parcel is gone - written off in the rubbish container, most likely, which is a thing a
                // player is allowed to decide. They are not dismissed for free: somebody has to walk over
                // and turn them away, and pay the reputation for it. That is the whole point of having a
                // refusal key, and quietly clearing the queue instead would hand back the cost.
                if (customer.Errand == CustomerErrand.Collect && customer.Wanted == null && !customer.ToldParcelGone)
                {
                    customer.ServerMarkParcelGone();
                }
            }

            for (int i = _waiting.Count - 1; i >= 0; i--)
            {
                Customer customer = _waiting[i];
                if (customer == null)
                {
                    _waiting.RemoveAt(i);
                }
                else if (customer.Errand == CustomerErrand.Collect && customer.Wanted == null
                         && !customer.ToldParcelGone)
                {
                    customer.ServerMarkParcelGone();
                }
            }

            PromoteWaiting();

            WatchCounters(balance);
            UpdateFittings(balance);

            int queueSize = Mathf.Max(1, balance.activeQueueSize);
            int chairCount = _registry.Greybox != null ? Mathf.Max(0, _registry.Greybox.waitingChairCount) : 0;
            Vector3 entrance = Customer.Street(_registry.Greybox, false);
            if (_todayPlan.Count > 0
                && (_queue.Count < queueSize || _waiting.Count < chairCount)
                && LastArrivingCustomerHasArrived()
                && CustomerRoute.ClearOfCustomers(null, entrance, entrance))
            {
                SpawnFromPlan();
            }
        }

        private bool LastArrivingCustomerHasArrived()
        {
            Customer last = _waiting.Count > 0 ? _waiting[_waiting.Count - 1]
                : _queue.Count > 0 ? _queue[_queue.Count - 1] : null;
            return last == null || last.HasArrived;
        }

        private int FirstFreeChair(int chairCount)
        {
            for (int i = 0; i < chairCount; i++)
            {
                if (!_waiting.Exists(customer => customer != null && customer.ChairIndex == i))
                {
                    return i;
                }
            }

            return -1;
        }

        private void PromoteWaiting()
        {
            int queueSize = Mathf.Max(1, _registry.Balance.activeQueueSize);
            while (_queue.Count < queueSize && _waiting.Count > 0)
            {
                Customer customer = _waiting[0];
                _waiting.RemoveAt(0);
                if (customer == null)
                {
                    continue;
                }

                customer.ServerSetQueueSlot(_queue.Count);
                _queue.Add(customer);
            }
        }

        private void SpawnFromPlan()
        {
            if (_registry.CustomerPrefab == null || _counters.Count == 0 || _todayPlan.Count == 0)
            {
                return;
            }

            int queueSize = Mathf.Max(1, _registry.Balance.activeQueueSize);
            bool joinsQueue = _queue.Count < queueSize && _waiting.Count == 0;
            int chairIndex = joinsQueue
                ? -1
                : FirstFreeChair(_registry.Greybox != null ? Mathf.Max(0, _registry.Greybox.waitingChairCount) : 0);
            if (!joinsQueue && chairIndex < 0)
            {
                return;
            }

            PlannedClient plan = _todayPlan[0];
            _todayPlan.RemoveAt(0);

            // A collector whose parcel is somehow gone is a plan entry, not a person - skip it.
            if (plan.Errand == CustomerErrand.Collect && SurfaceRegistry.FindParcel(plan.ParcelObjectId) == null)
            {
                Debug.LogError("[BOXCO] A planned client's parcel does not exist; skipping them.", this);
                return;
            }

            GameObject instance = Instantiate(_registry.CustomerPrefab);
            var customer = instance.GetComponent<Customer>();
            if (customer == null)
            {
                Debug.LogError("[BOXCO] The customer prefab has no Customer component.", this);
                Destroy(instance);
                return;
            }

            customer.ServerInitialize(
                plan.Errand,
                windowIndex: 0,
                queueSlot: joinsQueue ? _queue.Count : -1,
                chairIndex: chairIndex,
                parcelObjectId: plan.ParcelObjectId,
                recipient: plan.Errand == CustomerErrand.Collect ? plan.Recipient : (short)-1,
                bringCount: plan.BringCount);

            if (plan.Errand != CustomerErrand.Collect)
            {
                BalanceConfig balance = _registry.Balance;

                // A sender's box is their own and arrives sealed, so it can be anything a pallet box can
                // be - under the same content gates. Returns stay plain, as they always were.
                bool own = plan.Errand == CustomerErrand.Ship;

                for (int i = 0; i < plan.BringCount; i++)
                {
                    customer.Undropped.Add(new ParcelSpec
                    {
                        Shape = RollShape(balance),
                        Storage = own && HasFridge && Random.value < balance.coldChance
                            ? StorageKind.Cold
                            : StorageKind.Normal,
                        Fragile = Random.value < balance.fragileChance,
                        Heavy = own && HasScales && Random.value < balance.heavyChance,
                        Outbound = true
                    });
                }
            }

            InstanceFinder.ServerManager.Spawn(instance);
            if (joinsQueue)
            {
                _queue.Add(customer);
            }
            else
            {
                _waiting.Add(customer);
            }

            Debug.Log(plan.Errand == CustomerErrand.Bring ? $"[BOXCO] A client is bringing {plan.BringCount} returns."
                : plan.Errand == CustomerErrand.Ship ? $"[BOXCO] A client is sending {plan.BringCount} parcels."
                : $"[BOXCO] A client is coming for {customer.WantedName()}.");
        }

        internal Customer CollectorAt(StorageSurface surface)
        {
            int window = _counters.IndexOf(surface);
            Customer head = window >= 0 ? HeadOfQueue(window) : null;
            return head != null && !head.BringsParcels ? head : null;
        }

        /// <summary>A player offer waits for its collector to arrive and a cabin to become available.</summary>
        private void WatchCounters(BalanceConfig balance)
        {
            for (int w = 0; w < _counters.Count; w++)
            {
                StorageSurface counter = _counters[w];
                Customer customer = HeadOfQueue(w);

                if (customer != null && customer.BringsParcels)
                {
                    ServeBringer(customer, counter);
                    continue;
                }

                Parcel wanted = customer != null ? customer.Wanted : null;

                if (wanted == null || !customer.HasArrived) continue;
                Parcel matched = null;
                foreach (Parcel parcel in counter.Grid.Occupants)
                {
                    if (parcel == null || parcel.OfferAuthor < 0 || parcel.OfferRecipient != customer) continue;
                    if (parcel == wanted)
                    {
                        matched = parcel;
                        continue;
                    }
                    Notify(parcel.OfferAuthor, $"Не моя — я за {customer.WantedName()}");
                    parcel.ClearOffer();
                }

                if (matched == null)
                {
                    continue;
                }

                // Every cabin is busy. The box stays on the counter and so does the queue, which is
                // exactly the pressure a second cabin is meant to relieve (§05).
                int cabin = FittingRooms.FirstFree();
                if (cabin < 0)
                {
                    continue;
                }

                // Anything standing on it belongs to somebody else, so it comes off before the parcel goes.
                matched.BreakStack();

                // Handing over a dented box costs standing right here, at the moment the player chooses
                // to do it - not later, and not depending on what the client then decides. That is the
                // third of §05's three outcomes: fix it, refuse them, or wear it.
                if (matched.IsSpoiled)
                {
                    int step = balance.reputationSpoiledHandover;
                    _reputation.Value -= step;

                    ShiftReport marked = _report.Value;
                    marked.HandedOverSpoiledCount++;
                    marked.ReputationDelta -= step;
                    _report.Value = marked;

                    Log(ShiftEventKind.HandedOverSpoiled, matched.OfferAuthor, 0, -step);
                }

                ServerBeginFitting(customer, matched, cabin);
            }
        }

        /// <summary>
        /// A client with returns puts them on the counter and waits for them to be taken. Nothing is
        /// pressed at either end: they put down what fits, and they leave when the counter no longer
        /// holds anything of theirs.
        /// </summary>
        private void ServeBringer(Customer customer, StorageSurface counter)
        {
            if (customer.QueueSlot != 0 || customer.ChairIndex >= 0 || customer.IsFitting || !customer.HasArrived)
            {
                return;
            }

            while (customer.Undropped.Count > 0)
            {
                ParcelSpec spec = customer.Undropped[0];

                // No room right now. They hold on to the rest rather than losing it, and try again once the
                // crew has cleared some space - which is what makes a full counter cost time.
                Vector3Int size = _registry.Balance.GetParcelFootprint(spec.Shape);
                if (!TryFindSlot(counter, new Vector2Int(size.x, size.z), out Vector2Int origin, out byte turn))
                {
                    break;
                }

                Parcel parcel = ParcelFactory.Create(_registry, counter.transform.position, spec);
                if (parcel == null)
                {
                    break;
                }

                parcel.ServerPark(counter, origin, turn);
                if (parcel.Surface != counter)
                {
                    Remove(parcel);
                    break;
                }

                customer.Undropped.RemoveAt(0);
                customer.Dropped.Add(parcel.ObjectId);
            }

            // Anything no longer standing on this counter has been taken into the depot. Picked up, shelved,
            // thrown across the room - all of them mean the same thing to the person who brought it.
            for (int i = customer.Dropped.Count - 1; i >= 0; i--)
            {
                Parcel parcel = SurfaceRegistry.FindParcel(customer.Dropped[i]);
                if (parcel != null && parcel.StackRoot.Surface == counter)
                {
                    continue;
                }

                customer.Dropped.RemoveAt(i);
                if (parcel == null)
                {
                    continue;
                }

                ShiftReport report = _report.Value;
                report.TakenInCount++;
                _report.Value = report;
                Log(ShiftEventKind.TookIn, parcel.LastHandledBy, 0, 0);
            }

            if (customer.Undropped.Count == 0 && customer.Dropped.Count == 0)
            {
                customer.ServerSay(CustomerMoment.ReturnsTaken);
                Dismiss(customer);
            }
        }

        /// <summary>
        /// The first free spot for a ground plan, scanning row by row - square if it goes anywhere square,
        /// turned a quarter only if it does not.
        /// </summary>
        private static bool TryFindSlot(
            StorageSurface surface, Vector2Int plan, out Vector2Int origin, out byte orientation, Customer returner = null)
        {
            float closest = float.PositiveInfinity;
            origin = default;
            orientation = 0;
            for (byte turn = 0; turn < 2; turn++)
            {
                Vector2Int footprint = ParcelOrientation.Turn(plan, turn);
                for (int y = 0; y + footprint.y <= surface.Cells.y; y++)
                {
                    for (int x = 0; x + footprint.x <= surface.Cells.x; x++)
                    {
                        var candidate = new Vector2Int(x, y);
                        if (surface.Grid.IsFree(candidate, footprint))
                        {
                            if (returner != null)
                            {
                                Vector3 spot = surface.GetPlacementPosition(returner.Wanted, candidate, turn);
                                float distance = (spot - returner.transform.position).sqrMagnitude;
                                if (distance >= closest || !surface.CanPlace(returner.Wanted, candidate, turn)) continue;
                                closest = distance;
                            }
                            origin = candidate;
                            orientation = turn;
                            if (returner == null) return true;
                        }
                    }
                }
            }

            return !float.IsPositiveInfinity(closest);
        }

        /// <summary>
        /// Off to a cabin with it. They leave the queue at once, which is what lets the next person be
        /// served while this one is behind a door - §05 is explicit that the window does not stop.
        /// </summary>
        private void ServerBeginFitting(Customer customer, Parcel parcel, int cabin)
        {
            FittingCabin booth = FittingRooms.At(cabin);
            if (booth == null || booth.Shelf == null)
            {
                return;
            }

            int index = _queue.IndexOf(customer);
            if (index >= 0)
            {
                _queue.RemoveAt(index);
                for (int i = index; i < _queue.Count; i++)
                {
                    _queue[i]?.ServerSetQueueSlot(i);
                }

                PromoteWaiting();
            }

            _fitting.Add(customer);

            // Rolled now rather than when the door opens, so the sounds from inside can be honest
            // about what is coming. It is a roll nobody can be punished by, which is the only kind
            // §04 allows.
            float chance = _registry.Balance.clientKeepChance;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_nextFittingReturns)
            {
                _nextFittingReturns = false;
                chance = 0f;
            }
#endif
            customer.ServerBeginFitting(cabin, chance >= 1f || (chance > 0f && Random.value < chance), parcel.OfferAuthor);
            customer.ServerSay(parcel.IsSpoiled ? CustomerMoment.HandedOverSpoiled : CustomerMoment.HandedOver);

            parcel.ServerCarryWith(customer);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool _nextFittingReturns;

        internal bool QueueFittingReturn()
        {
            if (!IsServerInitialized || Phase != ShiftPhase.Day) return false;
            _nextFittingReturns = true;
            return true;
        }
#endif

        /// <summary>
        /// Moves every fitting along: in, behind the door for a while, then out and away.
        ///
        /// The time behind the door is a fixed beat, like a vehicle arriving. Nothing can be lost while
        /// it runs and nobody is waiting on it to act, so it paces rather than presses.
        /// </summary>
        private void UpdateFittings(BalanceConfig balance)
        {
            for (int i = _fitting.Count - 1; i >= 0; i--)
            {
                Customer customer = _fitting[i];
                if (customer == null)
                {
                    _fitting.RemoveAt(i);
                    continue;
                }

                switch (customer.Fitting)
                {
                    case FitStep.ToCabin:
                        if (customer.AtStandPoint)
                        {
                            customer.ServerSetFitStep(FitStep.Inside);
                            _fittingSince[customer] = Time.time;
                        }

                        break;

                    case FitStep.Inside:
                        if (_fittingSince.TryGetValue(customer, out float since)
                            && Time.time - since >= balance.fittingSeconds)
                        {
                            _fittingSince.Remove(customer);
                            ServerFinishFitting(customer, balance);
                        }

                        break;

                    case FitStep.Returning:
                        TryReturnParcel(customer);
                        break;

                    default:
                        if (customer.AtStandPoint)
                        {
                            Parcel carried = customer.Wanted;
                            if (customer.Moment == CustomerMoment.Kept && carried != null && carried.IsCarriedBy(customer))
                                Remove(carried);
                            _fitting.RemoveAt(i);
                            _fittingSince.Remove(customer);
                            InstanceFinder.ServerManager.Despawn(customer.gameObject);
                        }

                        break;
                }
            }
        }

        /// <summary>
        /// The door opens. They either walk off with it, or leave it on the counter for the evening
        /// vehicle - and either way the box is open now, which is not damage (§02).
        /// </summary>
        private void ServerFinishFitting(Customer customer, BalanceConfig balance)
        {
            Parcel parcel = customer.Wanted;
            if (parcel != null && !parcel.IsCarriedBy(customer)) parcel = null;
            customer.ServerSetFitStep(customer.KeepsIt || parcel == null ? FitStep.Leaving : FitStep.Returning);
            customer.ServerSay(customer.KeepsIt ? CustomerMoment.Kept : CustomerMoment.Declined);

            if (parcel == null)
            {
                return;
            }

            parcel.ServerOpen();

            if (customer.KeepsIt)
            {
                int pay = balance.GetCommission(parcel.SizeClass);
                Earn(pay);
                _progress.Value += balance.progressPerParcel;

                ShiftReport report = _report.Value;
                report.DeliveredCount++;
                report.DeliveredPay += pay;
                report.ProgressGained += balance.progressPerParcel;
                _report.Value = report;

                Log(ShiftEventKind.Delivered, customer.ServedBy, pay, 0);
                return;
            }
            parcel.ServerSetOutbound();
        }

        private void TryReturnParcel(Customer customer)
        {
            if (!customer.AtStandPoint) return;
            Parcel parcel = customer.Wanted;
            if (parcel == null || !parcel.IsCarriedBy(customer))
            {
                customer.ServerSetFitStep(FitStep.Leaving);
                return;
            }
            StorageSurface counter = _counters[customer.WindowIndex];
            // Search from the hand towards the far end, so the first clear cells are beside the returner.
            if (!TryFindSlot(counter, parcel.FootprintOn(0), out Vector2Int origin, out byte turn, customer)) return;
            parcel.ServerPark(counter, origin, turn);
            if (parcel.Surface != counter) return;
            customer.ServerSetFitStep(FitStep.Leaving);
            ShiftReport declined = _report.Value;
            declined.TakenInCount++;
            _report.Value = declined;
        }

        private Customer HeadOfQueue(int windowIndex)
        {
            foreach (Customer customer in _queue)
            {
                if (customer != null && customer.WindowIndex == windowIndex && customer.QueueSlot == 0)
                {
                    return customer;
                }
            }

            return null;
        }

        /// <summary>Removes a client and closes the gap behind them, so the queue never has a hole in it.</summary>
        private void Dismiss(Customer customer)
        {
            int index = _queue.IndexOf(customer);
            if (index < 0)
            {
                return;
            }

            _queue.RemoveAt(index);
            if (customer == null)
            {
                return;
            }

            // Leaving with their own parcels. Whatever the crew already took off the counter stays taken -
            // that half of the errand is done - but nobody abandons boxes on a counter and walks away.
            foreach (int objectId in customer.Dropped)
            {
                Remove(SurfaceRegistry.FindParcel(objectId));
            }

            customer.Dropped.Clear();

            // Out on foot, the way a client leaves a cabin: the walk is where their parting line is said,
            // and the fitting pass despawns them once they reach the street.
            customer.ServerSetFitStep(FitStep.Leaving);
            _fitting.Add(customer);

            for (int i = index; i < _queue.Count; i++)
            {
                if (_queue[i] != null)
                {
                    _queue[i].ServerSetQueueSlot(i);
                }
            }

            PromoteWaiting();
        }

        /// <summary>
        /// A player's refusal - the one deliberate way to turn a client away, and it costs standing
        /// rather than money (GDD v2 §05). The parcel they came for goes back to the aggregator on the
        /// evening vehicle (placeholder B5), so a refusal also frees the shelf space.
        /// </summary>
        public void ServerRefuseCustomer(Customer customer, int clientId)
        {
            NetworkPlayer player = NetworkPlayer.Find(clientId);
            if (!IsServerStarted || player == null || customer == null || !customer.HasArrived
                || customer.QueueSlot != 0 || !_queue.Contains(customer)
                || (player.transform.position - customer.transform.position).sqrMagnitude
                    > Mathf.Pow(Balance.interactReach + 0.4f, 2f))
            {
                return;
            }

            customer.ServerSay(CustomerMoment.Refused);

            // Sending a bringer away is not a refusal in the scored sense - nothing was asked of us.
            if (customer.BringsParcels)
            {
                Dismiss(customer);
                return;
            }

            BalanceConfig balance = _registry.Balance;
            int step = balance.reputationRefuseStep;

            _reputation.Value -= step;
            _refusalsToday++;

            ShiftReport report = _report.Value;
            report.RefusedCount++;
            report.ReputationDelta -= step;
            _report.Value = report;

            Log(ShiftEventKind.Refused, clientId, 0, -step);

            Parcel wanted = customer.Wanted;
            if (wanted != null)
            {
                wanted.ServerSetOutbound();
            }

            Dismiss(customer);
        }

        // -------------------------------------------------------------------------------------------------
        // Damage. The one place in the game money goes backwards, and every route into it is something a
        // player did rather than something that happened to them.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Host side: charge the buyout for a parcel we have broken, and put it in the day's log.
        ///
        /// It is a buyout and not a fine, and that difference is the reason disposal returns a small payment: the
        /// aggregator will not take back what we damaged, so we pay for the item and it becomes ours - to
        /// throw away, or one day to sell.
        /// </summary>
        internal void ServerReportDamage(Parcel parcel, DamageCause cause, int clientId)
        {
            if (!IsServerStarted || parcel == null || parcel.IsSpoiled)
            {
                return;
            }

            int penalty = _registry.Balance.penaltySpoiled;
            _money.Value -= penalty;

            ShiftReport report = _report.Value;
            report.SpoiledCount++;
            report.SpoiledPenalty += penalty;
            _report.Value = report;

            Log(ShiftEventKind.Spoiled, clientId, -penalty, 0);
            Debug.Log($"[BOXCO] Parcel {parcel.ObjectId} spoiled: {cause}.");
        }

        private readonly SyncList<uint> _repairCharges = new SyncList<uint>();
        private readonly SyncVar<uint> _benchVersion = new SyncVar<uint>(0);
        private uint _nextRepairCharge;
        public uint BenchVersion => _benchVersion.Value;
        public uint RepairCharge(int index) => index >= 0 && index < _repairCharges.Count ? _repairCharges[index] : 0;

        internal void ServerInvalidateBench()
        {
            if (IsServerStarted) _benchVersion.Value++;
        }

        internal void ServerRefreshRepairStock()
        {
            PackingBench bench = PackingBench.Instance;
            if (!IsServerStarted || bench == null) return;
            while (_repairCharges.Count < bench.KitCapacity) _repairCharges.Add(0);
            int active = 0;
            foreach (uint token in _repairCharges) if (token != 0) active++;
            int wanted = Mathf.Clamp(KitsLeft, 0, bench.KitCapacity);
            for (int i = _repairCharges.Count - 1; i >= 0 && active > wanted; i--)
                if (_repairCharges[i] != 0) { _repairCharges[i] = 0; active--; }
            for (int i = 0; i < _repairCharges.Count && active < wanted; i++)
                if (_repairCharges[i] == 0)
                {
                    // Zero means absent. Never recycle a token when a consumed slot is refilled.
                    if (++_nextRepairCharge == 0) ++_nextRepairCharge;
                    _repairCharges[i] = _nextRepairCharge;
                    active++;
                }
        }

        public void RequestRepair(Parcel parcel, int kit, uint charge, uint version) =>
            ServerRequestRepair(parcel, kit, charge, version);

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestRepair(Parcel parcel, int kit, uint charge, uint version, NetworkConnection sender = null)
        {
            ServerRefreshRepairStock();
            PackingBench bench = PackingBench.Instance;
            NetworkPlayer player = NetworkPlayer.SenderFor(this, sender);
            if (player == null || Balance == null || !HandsFree(sender.ClientId) || bench == null
                || parcel == null || !parcel.IsSpawned || !parcel.IsSpoiled || parcel.State != ParcelState.Parked
                || parcel.Surface != bench.Surface || bench.RepairTarget() != parcel || version != BenchVersion
                || charge == 0 || RepairCharge(kit) != charge || KitsLeft <= 0
                || !PackingBench.CanReach(player, bench.KitCollider(kit), Balance.interactReach)) return;

            // Consume the exact token before mutating the box; a second RPC cannot spend it again.
            _repairCharges[kit] = 0;
            _kitsLeft.Value--;
            _benchVersion.Value++;
            parcel.ServerRestore();
            ShiftReport report = _report.Value;
            report.RestoredCount++;
            _report.Value = report;
            Log(ShiftEventKind.Restored, sender.ClientId, 0, 0);
        }

        /// <summary>Asks the host to write a broken parcel off. Anyone may - it is in their own hands.</summary>
        public void RequestUtilise(Parcel parcel, bool outdoor = true)
        {
            if (parcel != null)
            {
                ServerRequestUtilise(parcel, outdoor);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestUtilise(Parcel parcel, bool outdoor, NetworkConnection sender = null)
        {
            NetworkPlayer player = NetworkPlayer.SenderFor(this, sender);
            Collider target = outdoor ? SkipBin.Instance?.GetComponentInChildren<Collider>()
                : RubbishBin.Instance?.GetComponent<Collider>();
            if (player == null || Balance == null || parcel == null || !parcel.IsSpawned
                || !parcel.IsSpoiled || parcel.StackedCount > 0 || parcel.State != ParcelState.Held
                || player.Carrier == null || player.Carrier.Carried != parcel
                || !PackingBench.CanReach(player, target, Balance.interactReach)) return;
            if (!outdoor && _bin.Value.Fill >= Balance.binCapacity)
            {
                player.Notice("Бак полон — к уличному контейнеру");
                return;
            }

            if (!outdoor)
            {
                RubbishBinRecord bin = _bin.Value;
                bin.Fill++;
                _bin.Value = bin;
            }
            int pay = _registry.Balance.utiliserPay;
            _money.Value += pay;

            ShiftReport report = _report.Value;
            report.UtilisedCount++;
            report.UtilisedPay += pay;
            _report.Value = report;

            Log(ShiftEventKind.Utilised, sender != null ? sender.ClientId : -1, pay, 0);

            player.Carrier.SetCarried(null);

            Remove(parcel);
        }

        /// <summary>Asks the host to cut a pallet's film. Anyone with free hands may.</summary>
        public void RequestCutPallet(ushort number) => ServerRequestCutPallet(number);

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestCutPallet(ushort number, NetworkConnection sender = null)
        {
            NetworkPlayer cutter = sender != null ? NetworkPlayer.Find(sender.ClientId) : null;
            for (int i = 0; i < _pallets.Count; i++)
            {
                if (_pallets[i].Number != number || _pallets[i].IsCut)
                {
                    continue;
                }

                // A struct in a SyncList changes by being written back whole; that is the one write
                // every machine's keeper reacts to.
                PalletRecord record = _pallets[i];
                record.Cut = 1;
                _pallets[i] = record;

                // The film does not vanish: it lands beside the pallet, and from there it is the
                // crew's to carry to the bin or to trip over (§04 v2.2).
                // A pallet in the vehicle or on the jack is not on the floor, so the film cannot lie beside it:
                // it lands at the feet of whoever cut it. A pallet standing on the floor keeps its film beside.
                Pallet pallet = PalletKeeper.Instance != null ? PalletKeeper.Instance.Find(number) : null;
                Vector3 beside;
                if ((record.IsOnBed || PalletOnJack(record.Number)) && cutter != null)
                {
                    beside = cutter.transform.position + cutter.transform.forward * 0.8f;
                }
                else
                {
                    beside = pallet != null
                        ? pallet.transform.position + pallet.transform.right * (pallet.Footprint.x * 0.5f + 0.6f)
                        : new Vector3(record.X + 1.2f, 0f, record.Z);
                }

                _rubbishCounter++;
                _rubbish.Add(new RubbishRecord
                {
                    Number = _rubbishCounter,
                    Carrier = -1,
                    X = beside.x,
                    Z = beside.z,
                    Yaw = record.Yaw + 35f
                });

                return;
            }
        }

        /// <summary>Asks the host to take a puddle away. The mopping itself has already happened.</summary>
        public void RequestCleanPuddle(ushort number) => ServerRequestCleanPuddle(number);

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestCleanPuddle(ushort number, NetworkConnection sender = null)
        {
            for (int i = 0; i < _puddles.Count; i++)
            {
                if (_puddles[i].Number == number)
                {
                    _puddles.RemoveAt(i);
                    return;
                }
            }
        }

        /// <summary>
        /// What the night does to cargo left in the wrong place (GDD §03).
        ///
        /// Run as the night ends, so the svodka can name who left what where - and the morning is the
        /// first time anybody sees the damp boxes and the puddles under them. Splitting the accusation
        /// from the sight of it is deliberate, and is the co-op loop the GDD is built around.
        ///
        /// The passes, in an order that matters. What was already wet when the night began is remembered
        /// first, because only that spreads tonight. Then yesterday's puddles soak what stands in them;
        /// cold cargo out of the fridge goes wet and wets the box it rests on in the same night; every
        /// box that was already wet wets the one directly under it; the heavy boxes press; and wherever
        /// a wet box stands on a surface with nothing under it, a puddle appears and soaks what touches it.
        /// </summary>
        private void ServerRunTheNight()
        {
            BalanceConfig balance = _registry.Balance;

            var standing = new List<Puddle>();
            if (PuddleKeeper.Instance != null)
            {
                standing.AddRange(PuddleKeeper.Instance.All);
            }

            _scratch.Clear();
            foreach (Parcel parcel in SurfaceRegistry.AllParcels)
            {
                if (parcel != null && !parcel.StackRoot.InHands)
                {
                    _scratch.Add(parcel);
                }
            }

            // The snapshot that makes the cascade one layer a night: a box first wetted below does not
            // spread until the next night, whatever order the passes run in.
            var wetBefore = new HashSet<Parcel>();
            foreach (Parcel parcel in _scratch)
            {
                if (parcel.Wet)
                {
                    wetBefore.Add(parcel);
                }
            }

            // 1. Standing in a puddle. Only the box actually touching the surface - anything stacked on
            // it is above the wet, which is a reason to stack rather than scatter.
            foreach (Parcel parcel in _scratch)
            {
                if (parcel.Wet || parcel.RestsOnParcel)
                {
                    continue;
                }

                foreach (Puddle puddle in standing)
                {
                    if (puddle != null && puddle.Covers(parcel.transform.position, parcel.BottomY))
                    {
                        Wet(parcel, DamageCause.Soaked, parcel.LastHandledBy);
                        break;
                    }
                }
            }

            // 2. Cold cargo keeps only in the fridge. Stacked on a box that is in the fridge counts: what
            // matters is the surface the whole tower stands on. The one exception to a layer a night: the
            // box that goes off tonight wets the box it rests on in the same night.
            foreach (Parcel parcel in _scratch)
            {
                if (parcel.Storage != StorageKind.Cold || wetBefore.Contains(parcel))
                {
                    continue;
                }

                StorageSurface support = parcel.StackRoot.Surface;
                if (support != null && support.KeepsCold)
                {
                    continue;
                }

                Wet(parcel, DamageCause.WentWarm, parcel.LastHandledBy);
                Parcel under = SupportOf(parcel);
                if (under != null)
                {
                    Wet(under, DamageCause.Seeped, BlameOf(parcel));
                }
            }

            // 3. Every box that was wet before tonight wets the one directly under it, whatever made it
            // wet and wherever the box that started it is now. Never sideways, and with no depth limit: a
            // wet box is a source for as long as it stays wet.
            foreach (Parcel source in _scratch)
            {
                if (!wetBefore.Contains(source))
                {
                    continue;
                }

                Parcel under = SupportOf(source);
                if (under != null)
                {
                    Wet(under, DamageCause.Seeped, BlameOf(source));
                }
            }

            // 3b. Weight. A heavy box presses the box it rests on, and one layer further the next night if
            // it has not been moved onto something else - two layers and no further (§03). Separate from
            // the wet, and able to land on the same box: a crushed box that is also soaked is still one
            // spoiled box.
            ServerPressHeavyBoxes(Mathf.Max(1, balance.heavyCrushLayers));

            // 4. A wet box standing on a surface with nothing under it leaves a puddle there, the night the
            // wet reaches the surface and every night after while no puddle covers it. The puddle takes
            // every other whole box touching that surface within it, the same night.
            var soaked = new List<(Parcel parcel, int blame)>();
            foreach (Parcel parcel in _scratch)
            {
                if (!parcel.Wet || parcel.RestsOnParcel)
                {
                    continue;
                }

                Vector3 at = parcel.transform.position;
                float y = parcel.BottomY;
                if (AnyPuddleCovers(standing, at, y))
                {
                    continue;
                }

                int blame = BlameOf(parcel);
                SpawnPuddle(at, y, balance.puddleRadius);
                foreach (Parcel other in _scratch)
                {
                    if (other != parcel && !other.Wet && !other.RestsOnParcel
                        && Puddle.Reaches(at, y, balance.puddleRadius, other.transform.position, other.BottomY))
                    {
                        soaked.Add((other, blame));
                    }
                }
            }

            foreach ((Parcel parcel, int blame) in soaked)
            {
                Wet(parcel, DamageCause.Soaked, blame);
            }

            ForgetWhatIsGone();
            _scratch.Clear();
        }

        /// <summary>
        /// The one box this one rests on directly - or null on a surface of the depot. A box has a single
        /// support however many boxes stand on it, so "the layer under" is never ambiguous.
        /// </summary>
        private static Parcel SupportOf(Parcel parcel) =>
            parcel.Surface != null ? parcel.Surface.Owner : null;

        /// <summary>
        /// Who the wet on this box is down to: whoever started the cascade, carried down the stack, so a
        /// layer five boxes below the cold one is still the cold box's owner's doing.
        /// </summary>
        private int BlameOf(Parcel parcel) =>
            _wetBlame.TryGetValue(parcel.ObjectId, out int blame) ? blame : parcel.LastHandledBy;

        /// <summary>
        /// Presses the box under every heavy box (§03). The count belongs to the heavy box and the box it
        /// is resting on: put it down on a different box and it starts again from one layer, take it off
        /// onto a surface and the old stack is left as it is.
        /// </summary>
        private void ServerPressHeavyBoxes(int maxLayers)
        {
            var kept = new Dictionary<int, CrushCount>();
            foreach (Parcel heavy in _scratch)
            {
                if (!heavy.Heavy)
                {
                    continue;
                }

                Parcel support = SupportOf(heavy);
                if (support == null)
                {
                    continue;
                }

                if (!_crushCounts.TryGetValue(heavy.ObjectId, out CrushCount count)
                    || count.Support != support.ObjectId)
                {
                    count = new CrushCount { Support = support.ObjectId, Layers = 0 };
                }

                // Layers are counted by place, not by state: the second night presses the box two down
                // whether or not the first one was already broken by something else.
                Parcel target = support;
                for (int layer = 0; layer < count.Layers && target != null; layer++)
                {
                    target = SupportOf(target);
                }

                if (count.Layers < maxLayers && target != null)
                {
                    ServerReportDamage(target, DamageCause.Pressed, heavy.LastHandledBy);
                    target.ServerCrush();
                    count.Layers++;
                }

                kept[heavy.ObjectId] = count;
            }

            _crushCounts.Clear();
            foreach (KeyValuePair<int, CrushCount> entry in kept)
            {
                _crushCounts[entry.Key] = entry.Value;
            }
        }

        /// <summary>Drops the blame of boxes that are dry again or gone, so a restored box starts clean.</summary>
        private void ForgetWhatIsGone()
        {
            var live = new HashSet<int>();
            foreach (Parcel parcel in SurfaceRegistry.AllParcels)
            {
                if (parcel != null && parcel.Wet)
                {
                    live.Add(parcel.ObjectId);
                }
            }

            var gone = new List<int>();
            foreach (int id in _wetBlame.Keys)
            {
                if (!live.Contains(id))
                {
                    gone.Add(id);
                }
            }

            foreach (int id in gone)
            {
                _wetBlame.Remove(id);
            }
        }

        private void Wet(Parcel parcel, DamageCause cause, int blame)
        {
            if (parcel == null || parcel.Wet)
            {
                return;
            }

            ServerReportDamage(parcel, cause, blame);
            parcel.ServerWet();
            _wetBlame[parcel.ObjectId] = blame;
        }

        private bool AnyPuddleCovers(List<Puddle> puddles, Vector3 at, float bottomY)
        {
            foreach (Puddle puddle in puddles)
            {
                if (puddle != null && puddle.Covers(at, bottomY))
                {
                    return true;
                }
            }

            // Also the ones spawned a moment ago in this same pass, which have no object yet.
            foreach (PuddleRecord record in _puddles)
            {
                if (Puddle.Reaches(new Vector3(record.X, record.Y, record.Z), record.Y, record.Radius, at, bottomY))
                {
                    return true;
                }
            }

            return false;
        }

        private void SpawnPuddle(Vector3 at, float surfaceY, float radius)
        {
            _puddleCounter++;
            _puddles.Add(new PuddleRecord
            {
                Number = _puddleCounter,
                X = at.x,
                Y = surfaceY,
                Z = at.z,
                Radius = Mathf.Max(0.2f, radius)
            });
        }

        // -------------------------------------------------------------------------------------------------
        // Small host side helpers. Money and the log move together on purpose: a change to the wallet that
        // nobody is named for is exactly the thing the svodka exists to prevent.
        // -------------------------------------------------------------------------------------------------

        private void Earn(int amount)
        {
            _money.Value += amount;
        }

        private void Log(ShiftEventKind kind, int clientId, int amount, int reputation)
        {
            _events.Add(new ShiftEvent
            {
                Kind = (byte)kind,
                ClientId = clientId,
                Amount = amount,
                Reputation = reputation
            });
        }

        private void Notify(int clientId, string message)
        {
            NetworkPlayer player = NetworkPlayer.Find(clientId);
            if (player != null)
            {
                player.Notice(message);
            }
        }

        /// <summary>Takes a parcel out of the world, freeing the cells it was standing in first.</summary>
        private static void Remove(Parcel parcel)
        {
            if (parcel == null)
            {
                return;
            }

            if (parcel.Surface != null)
            {
                parcel.Surface.Remove(parcel);
            }

            InstanceFinder.ServerManager.Despawn(parcel.gameObject);
        }
    }
}
