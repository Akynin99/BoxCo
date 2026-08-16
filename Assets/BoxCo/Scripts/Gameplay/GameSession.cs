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
    /// Runs the day. The truck is the clock: it arrives loaded with cargo addressed to this town, and the
    /// moment the last parcel comes off its bed the same truck becomes the outbound one.
    ///
    /// Everything here is a host decision. Clients ask to send the truck or to start the next shift and read
    /// the phase, the money and the report; nothing about the day is decided anywhere else, which is what
    /// stops two players from ending the same shift twice.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameSession : NetworkBehaviour
    {
        /// <summary>The one session in the scene. Null until the host has spawned it.</summary>
        public static GameSession Instance { get; private set; }

        private readonly SyncVar<ShiftPhase> _phase = new SyncVar<ShiftPhase>(ShiftPhase.Idle);
        private readonly SyncVar<int> _shiftNumber = new SyncVar<int>(0);
        private readonly SyncVar<int> _money = new SyncVar<int>(0);
        private readonly SyncVar<uint> _shiftEndTick = new SyncVar<uint>(0);

        /// <summary>
        /// When the current phase began.
        ///
        /// This is what lets presentation be derived rather than sent: a truck driving in for four seconds
        /// needs no moving transform on the wire, only the moment it set off. A client that joins mid-journey
        /// works out the same position as everybody else.
        /// </summary>
        private readonly SyncVar<uint> _phaseStartTick = new SyncVar<uint>(0);

        /// <summary>
        /// The tick the empty mail car was released, or zero while it is still docked. Set once, when the
        /// last player steps off after the shift has begun; every client derives the departure from it.
        /// </summary>
        private readonly SyncVar<uint> _trainLeftTick = new SyncVar<uint>(0);
        private readonly SyncVar<ShiftReport> _report = new SyncVar<ShiftReport>(default);

        /// <summary>Registry indices of the destinations this shift's truck is visiting.</summary>
        private readonly SyncList<int> _route = new SyncList<int>();

        /// <summary>Everything that happened today, in order, with whose fault it was.</summary>
        private readonly SyncList<ShiftEvent> _events = new SyncList<ShiftEvent>();

        // Host only. A misroute is not a loss: the parcel comes back in a later manifest, so the definition
        // index of every parcel sent to the wrong town waits here until a truck arrives to return it.
        private readonly List<int> _returns = new List<int>();
        private readonly List<Parcel> _scratch = new List<Parcel>();
        private readonly List<Customer> _queue = new List<Customer>();
        private readonly List<StorageSurface> _counters = new List<StorageSurface>();

        // What was standing on each counter last frame. A customer only speaks up about a parcel that has
        // just arrived; repeating themselves at whatever is already lying there would be noise.
        private readonly List<HashSet<int>> _counterSeen = new List<HashSet<int>>();

        private StorageSurface _bed;
        private DefinitionRegistry _registry;
        private uint _nextCustomerTick;

        // Registry indices of the defects still waiting for a box to be loaded into. A list rather than a
        // count, because a test shift asks for one of each kind and not merely for three of something.
        private readonly List<int> _defectsToLoad = new List<int>();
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

        public ShiftPhase Phase => _phase.Value;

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

        public bool TrainDeparted => _trainLeftTick.Value != 0;

        public float SecondsSinceTrainLeft
        {
            get
            {
                if (_trainLeftTick.Value == 0)
                {
                    return 0f;
                }

                uint now = TimeManager.Tick;
                return now <= _trainLeftTick.Value
                    ? 0f
                    : (float)((now - _trainLeftTick.Value) * TimeManager.TickDelta);
            }
        }
        public int ShiftNumber => _shiftNumber.Value;
        public int Money => _money.Value;
        public ShiftReport Report => _report.Value;
        public IEnumerable<ShiftEvent> Events => _events;

        /// <summary>Seconds before the truck leaves on its own. Zero once the deadline has passed.</summary>
        public float SecondsRemaining
        {
            get
            {
                if (_phase.Value != ShiftPhase.Unloading && _phase.Value != ShiftPhase.Loading)
                {
                    return 0f;
                }

                uint now = TimeManager.Tick;
                uint end = _shiftEndTick.Value;
                return now >= end ? 0f : (float)((end - now) * TimeManager.TickDelta);
            }
        }

        /// <summary>Where the truck is going today, for the sign on the wall.</summary>
        public string RouteLabel()
        {
            if (_registry == null || _route.Count == 0)
            {
                return "nowhere";
            }

            var label = new System.Text.StringBuilder();
            for (int i = 0; i < _route.Count; i++)
            {
                DestinationDefinition destination = _registry.GetDestination(_route[i]);
                if (destination == null)
                {
                    continue;
                }

                if (label.Length > 0)
                {
                    label.Append(" + ");
                }

                label.Append(destination.DisplayName);
            }

            return label.Length > 0 ? label.ToString() : "nowhere";
        }

        public bool IsOnRoute(DestinationDefinition destination)
        {
            if (destination == null || _registry == null)
            {
                return false;
            }

            int index = _registry.IndexOfDestination(destination);
            for (int i = 0; i < _route.Count; i++)
            {
                if (_route[i] == index)
                {
                    return true;
                }
            }

            return false;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Instance = this;
            _registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            _bed = SurfaceRegistry.Resolve(SurfaceKind.Shelf, SurfaceIds.TruckBed);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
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

            // The bed is scenery every machine builds for itself, so the session finds it by the id it was
            // built with rather than by a reference that would have to survive a scene rebuild.
            _bed = SurfaceRegistry.Resolve(SurfaceKind.Shelf, SurfaceIds.TruckBed);
            if (_bed == null)
            {
                Debug.LogError("[BOXCO] No truck bed in the depot, so no shift can run.", this);
                return;
            }

            CollectCounters();

            // The shift does not start with the session. Everyone waits in the room until somebody presses
            // the button, which is the entire point of having a room.
            SetPhase(ShiftPhase.Waiting);
        }

        /// <summary>
        /// Stops or restarts the day. Every deadline in the shift is a tick number, so the time that passed
        /// while nothing was happening is handed back to each of them on the way out - otherwise a pause
        /// would quietly cost the crew a minute of their shift and a customer their patience.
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
                _shiftEndTick.Value += slept;
                _phaseStartTick.Value += slept;
                if (_trainLeftTick.Value != 0)
                {
                    _trainLeftTick.Value += slept;
                }
                _nextCustomerTick += slept;
                foreach (Customer customer in _queue)
                {
                    if (customer != null)
                    {
                        customer.ServerAddPatience(slept);
                    }
                }
            }

            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
        }

        private void Update()
        {
            if (_bed == null)
            {
                return;
            }

            // Every machine, host included: a truck that has driven away must not accept cargo, and the bed
            // is the only thing standing between a player and loading one that has already gone.
            _bed.enabled = _phase.Value == ShiftPhase.Unloading || _phase.Value == ShiftPhase.Loading;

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

            if (_phase.Value == ShiftPhase.TrainArriving)
            {
                if (SecondsInPhase >= _registry.Balance.trainArrivalSeconds)
                {
                    SetPhase(ShiftPhase.TruckArriving);
                }

                return;
            }

            ReleaseTrainWhenEmpty();

            // The two driving phases are on a timer of their own. Nothing is scored while either runs;
            // they exist so the day visibly begins and ends somewhere other than a number changing.
            if (_phase.Value == ShiftPhase.TruckArriving)
            {
                if (SecondsInPhase >= _registry.Balance.truckArrivalSeconds)
                {
                    StartUnloading();
                }

                return;
            }

            if (_phase.Value == ShiftPhase.TruckLeaving)
            {
                if (SecondsInPhase >= _registry.Balance.truckDepartureSeconds)
                {
                    SetPhase(ShiftPhase.Report);
                }

                return;
            }

            // Emptying the truck is what opens it for loading. Putting something back in closes it again,
            // which is correct rather than a loophole: the phase describes the truck, not the players.
            if (_phase.Value == ShiftPhase.Unloading && _bed.Grid.IsEmpty)
            {
                SetPhase(ShiftPhase.Loading);
                Debug.Log($"[BOXCO] Truck empty. Loading for {RouteLabel()}.");
            }

            bool running = _phase.Value == ShiftPhase.Unloading || _phase.Value == ShiftPhase.Loading;
            if (running)
            {
                UpdateCustomers();
            }

            if (running && TimeManager.Tick >= _shiftEndTick.Value)
            {
                Debug.Log("[BOXCO] The shift ran out, so the truck left on its own.");
                Dispatch();
            }
        }

        /// <summary>
        /// Lets the mail car go once the shift has begun and nobody is left aboard or in its doorway.
        ///
        /// The host is the only machine that can decide this, because it is the only one holding everyone's
        /// replicated position. It stamps a tick and never touches the car itself - the theatre of leaving
        /// is derived from that stamp on every client.
        /// </summary>
        private void ReleaseTrainWhenEmpty()
        {
            if (_trainLeftTick.Value != 0 || _registry.Greybox == null)
            {
                return;
            }

            // Never while the crew is still boarding. This ran during Waiting once, and at session start the
            // avatar list is briefly empty because nobody has spawned yet - which read as "everyone has
            // left", released the car, and squeezed the first player through the wall of a carriage that was
            // already pulling out from under them.
            if (_phase.Value == ShiftPhase.Idle || _phase.Value == ShiftPhase.Waiting
                || _phase.Value == ShiftPhase.TrainArriving)
            {
                return;
            }

            Bounds clearance = DepotGreyboxBuilder.TrainClearance(_registry.Greybox);
            bool anyoneKnown = false;
            foreach (NetworkPlayer player in NetworkPlayer.All)
            {
                if (player == null)
                {
                    continue;
                }

                anyoneKnown = true;
                if (clearance.Contains(player.transform.position))
                {
                    return;
                }
            }

            // An empty list is somebody who has not spawned, not somebody who has left. The host always has
            // an avatar once the session is really running, so a car released off an empty list is always
            // wrong.
            if (!anyoneKnown)
            {
                return;
            }

            _trainLeftTick.Value = TimeManager.Tick;
            Debug.Log("[BOXCO] Everyone is off the mail car, so it pulls out.");
        }

        /// <summary>
        /// The only way the phase ever changes, so its start tick can never go unstamped.
        /// </summary>
        private void SetPhase(ShiftPhase phase)
        {
            _phase.Value = phase;
            _phaseStartTick.Value = TimeManager.Tick;
        }

        /// <summary>
        /// Starts the first shift and brings the crew in from the waiting room.
        ///
        /// Anyone may press it. There is no host-only rule in a game with no roles, and a lobby where three
        /// people wait on one person to notice a button is a worse problem than an impatient start.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestStartShift(NetworkConnection sender = null)
        {
            if (_phase.Value != ShiftPhase.Waiting)
            {
                return;
            }

            PrepareShift();
            SetPhase(ShiftPhase.TrainArriving);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestDispatch(NetworkConnection sender = null)
        {
            if (_phase.Value != ShiftPhase.Loading)
            {
                return;
            }

            Dispatch();
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestNextShift(NetworkConnection sender = null)
        {
            if (_phase.Value != ShiftPhase.Report)
            {
                return;
            }

            PrepareShift();
            SetPhase(ShiftPhase.TruckArriving);
        }

        // -------------------------------------------------------------------------------------------------
        // Host side day.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Everything a shift needs before anybody can touch it, done while the truck is still driving in.
        ///
        /// The clock deliberately does not start here. A crew whose twelve minutes began while they watched
        /// a lorry reverse would be right to complain, so the deadline is set when the doors open.
        /// </summary>
        private void PrepareShift()
        {
            if (_registry == null || _registry.Balance == null)
            {
                Debug.LogError("[BOXCO] No balance config, so no shift can be scheduled.", this);
                return;
            }

            BalanceConfig balance = _registry.Balance;

            _shiftNumber.Value += 1;
            RollRoute(balance);

            _events.Clear();
            _nextCustomerTick = TimeManager.Tick + Seconds(balance.customerIntervalSeconds);

            // A fresh report rather than the previous one edited: every line has to be about this day, and a
            // counter that is only reset when something happens to it reads as a total when it is not.
            _report.Value = new ShiftReport { ShiftNumber = _shiftNumber.Value, MoneyAfter = _money.Value };

            ChooseDefectsForToday(balance);
            FillTruck(balance);
            Debug.Log($"[BOXCO] Shift {_shiftNumber.Value} loaded. Truck is going to {RouteLabel()}.");
        }

        /// <summary>The doors are open and the day is now being timed.</summary>
        private void StartUnloading()
        {
            BalanceConfig balance = _registry.Balance;
            uint length = (uint)Mathf.Max(1f, balance.shiftLengthSeconds / (float)TimeManager.TickDelta);
            _shiftEndTick.Value = TimeManager.Tick + length;
            _nextCustomerTick = TimeManager.Tick + Seconds(balance.customerIntervalSeconds);

            SetPhase(ShiftPhase.Unloading);
        }

        private void RollRoute(BalanceConfig balance)
        {
            var remote = new List<int>();
            IReadOnlyList<DestinationDefinition> destinations = _registry.Destinations;
            for (int i = 0; i < destinations.Count; i++)
            {
                if (destinations[i] != null && destinations[i].IsRemote)
                {
                    remote.Add(i);
                }
            }

            _route.Clear();
            if (remote.Count == 0)
            {
                Debug.LogWarning("[BOXCO] No remote destinations authored, so the truck has nowhere to go.");
                return;
            }

            int min = Mathf.Clamp(balance.truckRoutesMin, 1, remote.Count);
            int max = Mathf.Clamp(balance.truckRoutesMax, min, remote.Count);
            int count = Random.Range(min, max + 1);

            for (int i = 0; i < count; i++)
            {
                int pick = Random.Range(0, remote.Count);
                _route.Add(remote[pick]);
                remote.RemoveAt(pick);
            }
        }

        /// <summary>
        /// Loads the truck with cargo addressed to this town, plus anything a previous shift sent to the
        /// wrong place. Returns come first: they are cargo the depot already failed once, and burying them
        /// under a fresh manifest would be the second failure.
        /// </summary>
        private void FillTruck(BalanceConfig balance)
        {
            int target = ManifestSize(balance);
            int loaded = 0;

            for (int i = _returns.Count - 1; i >= 0 && loaded < target; i--)
            {
                ParcelDefinition definition = _registry.GetParcel(_returns[i]);
                _returns.RemoveAt(i);
                if (definition != null && TryLoadIntoTruck(definition, target - loaded))
                {
                    loaded++;
                }
            }

            List<ParcelDefinition> inbound = CollectTypes(local: true);
            if (inbound.Count == 0)
            {
                Debug.LogWarning("[BOXCO] No parcel types addressed to this town, so the truck arrived empty.");
                return;
            }

            while (loaded < target)
            {
                ParcelDefinition definition = PickWeighted(inbound);
                if (definition == null || !TryLoadIntoTruck(definition, target - loaded))
                {
                    break;
                }

                loaded++;
            }

            Debug.Log($"[BOXCO] Truck arrived with {loaded} parcels.");
        }

        /// <summary>
        /// How much cargo this truck brings, scaled to how many people are here to move it.
        ///
        /// Both ends of the range are authored; a crew of two lands a third of the way between them. Without
        /// this the solo number is what four people get, and four people would empty it in a minute.
        /// </summary>
        private int ManifestSize(BalanceConfig balance)
        {
            int crew = Mathf.Clamp(ServerManager.Clients.Count, 1, 4);
            float t = (crew - 1) / 3f;
            return Mathf.Max(0, Mathf.RoundToInt(
                Mathf.Lerp(balance.parcelsPerShiftSolo, balance.parcelsPerShiftFourPlayers, t)));
        }

        /// <summary>
        /// Defects a player has some way of noticing - a sound, or something to look at. Authoring one with
        /// neither keeps it out of the world until somebody gives it a signal, rather than shipping a penalty
        /// nobody can avoid.
        /// </summary>
        private List<int> DetectableDefects()
        {
            var detectable = new List<int>();
            IReadOnlyList<DefectDefinition> defects = _registry.Defects;
            for (int i = 0; i < defects.Count; i++)
            {
                if (defects[i] != null && defects[i].IsDetectable)
                {
                    detectable.Add(i);
                }
            }

            return detectable;
        }

        private int RollDefect()
        {
            List<int> detectable = DetectableDefects();
            return detectable.Count == 0 ? -1 : detectable[Random.Range(0, detectable.Count)];
        }

        /// <summary>
        /// Which defects this truck is bringing, decided before a single box is loaded.
        ///
        /// The first shift of a session can be made to carry one of every kind. That is a test aid and says
        /// so: four defects in fourteen parcels is not a day anybody should have to work, but it is the only
        /// way to see all four behaving without restarting until the dice cooperate.
        /// </summary>
        private void ChooseDefectsForToday(BalanceConfig balance)
        {
            _defectsToLoad.Clear();
            List<int> detectable = DetectableDefects();
            if (detectable.Count == 0)
            {
                return;
            }

            if (balance.firstShiftHasEveryDefect && _shiftNumber.Value == 1)
            {
                _defectsToLoad.AddRange(detectable);
                Debug.Log($"[BOXCO] Test shift: the first truck carries all {detectable.Count} defects.");
                return;
            }

            int count = Random.Range(
                Mathf.Max(0, balance.defectsPerShiftMin), Mathf.Max(0, balance.defectsPerShiftMax) + 1);

            for (int i = 0; i < count; i++)
            {
                _defectsToLoad.Add(detectable[Random.Range(0, detectable.Count)]);
            }
        }

        /// <summary>
        /// Whether the next box off the pile is the broken one.
        ///
        /// The chance climbs as the load runs out, so a shift that promised four defects delivers four. A
        /// flat coin toss quietly under-delivers, and a shift that silently brought three when it said four
        /// is the sort of thing that gets blamed on the player.
        /// </summary>
        private int TakeDefectFor(int remaining)
        {
            if (_defectsToLoad.Count == 0)
            {
                return -1;
            }

            float chance = (float)_defectsToLoad.Count / Mathf.Max(1, remaining);
            if (Random.value >= chance)
            {
                return -1;
            }

            int index = Random.Range(0, _defectsToLoad.Count);
            int defectIndex = _defectsToLoad[index];
            _defectsToLoad.RemoveAt(index);
            return defectIndex;
        }

        private bool TryLoadIntoTruck(ParcelDefinition definition, int remaining)
        {
            // The bed decides how much a day can hold. Nothing is lost by not fitting - it simply was never
            // put on this truck.
            if (!TryFindSlot(_bed, definition, out Vector2Int origin))
            {
                return false;
            }

            int defectIndex = TakeDefectFor(remaining);
            Parcel parcel = ParcelFactory.Create(definition, _registry, _bed.transform.position, null, defectIndex);
            if (parcel == null)
            {
                // Put it back rather than losing it, or a truck that ran out of room would also quietly lose
                // the defect it was supposed to be carrying.
                if (defectIndex >= 0)
                {
                    _defectsToLoad.Add(defectIndex);
                }

                return false;
            }

            parcel.ServerPark(_bed, origin);
            return true;
        }

        /// <summary>
        /// First free footprint on a surface for a parcel type that does not exist yet.
        ///
        /// Asked before spawning rather than after, so nothing is ever created only to be destroyed in the
        /// same frame - a spawn and a despawn both cross the network. Scanned rather than checked through
        /// CanPlace, because that test is physical and there is no box to test with.
        /// </summary>
        private bool TryFindSlot(StorageSurface surface, ParcelDefinition definition, out Vector2Int origin)
        {
            Vector3Int cells = _registry.Balance.GetParcelFootprint(definition.Size);
            var footprint = new Vector2Int(cells.x, cells.z);
            for (int y = 0; y + footprint.y <= surface.Cells.y; y++)
            {
                for (int x = 0; x + footprint.x <= surface.Cells.x; x++)
                {
                    var candidate = new Vector2Int(x, y);
                    if (surface.Grid.IsFree(candidate, footprint))
                    {
                        origin = candidate;
                        return true;
                    }
                }
            }

            origin = default;
            return false;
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
                _counterSeen.Add(new HashSet<int>());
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

                // Their parcel left the world without being handed over. That should not be reachable, so it
                // says so loudly rather than leaving somebody standing at a window nobody can ever satisfy.
                if (customer.Errand == CustomerErrand.Collect && customer.Wanted == null)
                {
                    Debug.LogError(
                        $"[BOXCO] The parcel {customer.WantedCode()} was waiting for has gone. Dismissing them.", this);
                    Dismiss(customer);
                    continue;
                }

                if (customer.SecondsLeft > 0f)
                {
                    continue;
                }

                // Nobody's name on this one. A customer who gave up waited through everything the crew was
                // doing instead, and picking one player to blame for that would be a lie.
                Log(ShiftEventKind.CustomerLeft, -1, -balance.penaltyCustomerLeft, -1);
                Charge(balance.penaltyCustomerLeft);
                Dismiss(customer);
            }

            WatchCounters(balance);

            if (_queue.Count < Mathf.Max(1, balance.customerQueueMax) && TimeManager.Tick >= _nextCustomerTick)
            {
                SpawnCustomer(balance);
                _nextCustomerTick = TimeManager.Tick + Seconds(balance.customerIntervalSeconds);
            }
        }

        private void SpawnCustomer(BalanceConfig balance)
        {
            if (_registry.CustomerPrefab == null || _counters.Count == 0)
            {
                return;
            }

            // Collecting needs a parcel that actually exists here; posting only needs a town the truck goes
            // to. When there is nothing to collect the queue is all posters, which is exactly what an empty
            // depot should look like.
            Parcel wanted = PickCollectable();
            List<ParcelDefinition> outbound = CollectTypes(local: false);
            bool canPost = outbound.Count > 0 && _route.Count > 0;

            CustomerErrand errand;
            if (wanted != null && canPost)
            {
                errand = Random.value < 0.5f ? CustomerErrand.Collect : CustomerErrand.Post;
            }
            else if (wanted != null)
            {
                errand = CustomerErrand.Collect;
            }
            else if (canPost)
            {
                errand = CustomerErrand.Post;
            }
            else
            {
                return;
            }

            // Both errands carry a parcel type: the poster's is what will be spawned, the collector's is what
            // lets their slip name a sector without the parcel itself having to exist on that client.
            int definitionIndex = -1;
            int pickupCode = 0;
            var postedTypes = new List<int>();

            if (errand == CustomerErrand.Collect)
            {
                definitionIndex = _registry.IndexOfParcel(wanted.Definition);
                pickupCode = wanted.PickupCodeNumber;
                if (definitionIndex < 0)
                {
                    return;
                }
            }
            else
            {
                // Posted parcels are addressed to somewhere today's truck is going. A parcel for any other
                // town would be correct by the design and unplayable in a milestone with no tomorrow.
                int armful = Random.Range(1, Mathf.Max(1, balance.customerPostParcelsMax) + 1);
                for (int i = 0; i < armful; i++)
                {
                    ParcelDefinition posted = PickForRoute(outbound);
                    int index = posted != null ? _registry.IndexOfParcel(posted) : -1;
                    if (index >= 0)
                    {
                        postedTypes.Add(index);
                    }
                }

                if (postedTypes.Count == 0)
                {
                    return;
                }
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
                errand,
                windowIndex: 0,
                queueSlot: _queue.Count,
                patienceEndTick: TimeManager.Tick + Seconds(balance.customerPatienceSeconds),
                parcelObjectId: errand == CustomerErrand.Collect ? wanted.ObjectId : -1,
                definitionIndex: definitionIndex,
                pickupCode: pickupCode,
                postedTypes: postedTypes);

            InstanceFinder.ServerManager.Spawn(instance);
            _queue.Add(customer);

            Debug.Log(errand == CustomerErrand.Collect
                ? $"[BOXCO] Customer wants {customer.WantedCode()}, currently on '{Whereabouts(wanted)}'."
                : $"[BOXCO] Customer is posting {postedTypes.Count} parcels to {customer.PostedTown()}.");
        }

        /// <summary>
        /// A parcel somebody could turn up asking for, that nobody is already waiting for.
        ///
        /// Cargo still on the truck counts. A customer does not know or care whether their parcel has been
        /// unloaded yet, so early in a shift they will often ask for something that is still on the bed -
        /// which is a reason to unload rather than a mistake.
        /// </summary>
        private Parcel PickCollectable()
        {
            var candidates = new List<Parcel>();
            foreach (Parcel parcel in SurfaceRegistry.AllParcels)
            {
                if (parcel == null || parcel.Definition == null || parcel.Definition.Destination == null)
                {
                    continue;
                }

                if (!parcel.Definition.Destination.IsLocal || IsSpokenFor(parcel))
                {
                    continue;
                }

                candidates.Add(parcel);
            }

            return candidates.Count == 0 ? null : candidates[Random.Range(0, candidates.Count)];
        }

        /// <summary>Where a parcel is, in words, for the log. Worth having the first time one cannot be found.</summary>
        private string Whereabouts(Parcel parcel)
        {
            if (parcel.State == ParcelState.Held)
            {
                return $"held by {NetworkPlayer.NameFor(parcel.LastHandledBy)}";
            }

            if (parcel.Surface == null)
            {
                return "the floor";
            }

            return parcel.StackRoot.Surface == _bed ? "the truck" : parcel.Surface.DisplayName;
        }

        private bool IsSpokenFor(Parcel parcel)
        {
            foreach (Customer customer in _queue)
            {
                if (customer != null && customer.Errand == CustomerErrand.Collect && customer.Wanted == parcel)
                {
                    return true;
                }
            }

            return false;
        }

        private ParcelDefinition PickForRoute(List<ParcelDefinition> outbound)
        {
            var onRoute = new List<ParcelDefinition>();
            foreach (ParcelDefinition definition in outbound)
            {
                if (IsOnRoute(definition.Destination))
                {
                    onRoute.Add(definition);
                }
            }

            return onRoute.Count > 0 ? PickWeighted(onRoute) : null;
        }

        /// <summary>
        /// Watches every counter for the parcel its customer is waiting for.
        ///
        /// Handing over is not an action a player takes: a customer reads the code off the box in front of
        /// them and either it is theirs or it is not. That makes the counter a search rather than a decision,
        /// which is the right shape - the hard part of this job is finding B-14 on a rack, not passing it
        /// through a window once found.
        /// </summary>
        private void WatchCounters(BalanceConfig balance)
        {
            for (int w = 0; w < _counters.Count; w++)
            {
                StorageSurface counter = _counters[w];
                Customer customer = HeadOfQueue(w);

                if (customer != null && customer.Errand == CustomerErrand.Post)
                {
                    ServePoster(customer, counter);
                    continue;
                }

                Parcel wanted = customer != null ? customer.Wanted : null;

                HashSet<int> seen = _counterSeen[w];
                _scratch.Clear();
                _scratch.AddRange(counter.Grid.Occupants);

                Parcel matched = null;
                foreach (Parcel parcel in _scratch)
                {
                    if (parcel == wanted)
                    {
                        matched = parcel;
                        continue;
                    }

                    // Newly arrived and not theirs. Said to whoever put it there, and only once.
                    if (wanted != null && seen.Add(parcel.ObjectId))
                    {
                        Notify(parcel.LastHandledBy, $"Не моя — я за {customer.WantedCode()}");
                    }
                }

                seen.Clear();
                foreach (Parcel parcel in _scratch)
                {
                    seen.Add(parcel.ObjectId);
                }

                _scratch.Clear();

                if (matched == null)
                {
                    continue;
                }

                // Anything standing on it belongs to somebody else, so it comes off before the parcel goes.
                matched.BreakStack();

                int pay = balance.GetPayout(matched.Definition.Size);
                int typeIndex = _registry.IndexOfParcel(matched.Definition);
                Log(ShiftEventKind.Delivered, matched.LastHandledBy, pay, typeIndex);
                Earn(pay);

                // Paid in full: the customer got what they came for. The report still says who handed over a
                // parcel that was audibly wrong, which is the whole point of a report that names people.
                if (matched.IsDefective)
                {
                    Log(ShiftEventKind.DeliveredDefective, matched.LastHandledBy, 0, typeIndex);
                }
                seen.Remove(matched.ObjectId);
                Remove(matched);
                Dismiss(customer);
            }
        }

        /// <summary>
        /// A customer who came to post something puts their parcels on the counter and waits for them to be
        /// taken. Nothing is pressed at either end: they put down what fits, and they leave when the counter
        /// no longer holds anything of theirs.
        /// </summary>
        private void ServePoster(Customer customer, StorageSurface counter)
        {
            while (customer.Undropped.Count > 0)
            {
                ParcelDefinition definition = _registry.GetParcel(customer.Undropped[0]);
                if (definition == null)
                {
                    customer.Undropped.RemoveAt(0);
                    continue;
                }

                // No room right now. They hold on to the rest rather than losing it, and try again once the
                // crew has cleared some space - which is what makes a full counter cost time.
                if (!TryFindSlot(counter, definition, out Vector2Int origin))
                {
                    break;
                }

                int defectIndex = Random.value < _registry.Balance.postedDefectChance ? RollDefect() : -1;
                Parcel parcel = ParcelFactory.Create(
                    definition, _registry, counter.transform.position, null, defectIndex);
                if (parcel == null)
                {
                    customer.Undropped.RemoveAt(0);
                    continue;
                }

                parcel.ServerPark(counter, origin);
                customer.Dropped.Add(parcel.ObjectId);
                customer.Undropped.RemoveAt(0);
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

                // Nothing is paid here. A parcel earns when it leaves on the right truck, and paying at both
                // ends would count the same job twice.
                Log(ShiftEventKind.TookIn, parcel.LastHandledBy, 0, _registry.IndexOfParcel(parcel.Definition));

                ShiftReport report = _report.Value;
                report.TakenInCount++;
                _report.Value = report;
            }

            if (customer.Undropped.Count == 0 && customer.Dropped.Count == 0)
            {
                Dismiss(customer);
            }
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

        /// <summary>Removes a customer and closes the gap behind them, so the queue never has a hole in it.</summary>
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
            InstanceFinder.ServerManager.Despawn(customer.gameObject);

            for (int i = index; i < _queue.Count; i++)
            {
                if (_queue[i] != null)
                {
                    _queue[i].ServerSetQueueSlot(i);
                }
            }
        }

        private void ClearQueue()
        {
            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                if (_queue[i] != null)
                {
                    InstanceFinder.ServerManager.Despawn(_queue[i].gameObject);
                }
            }

            _queue.Clear();
        }

        private void Dispatch()
        {
            // Before the bed is counted, so a defect that was loaded goes off here rather than being paid for
            // as freight. It never leaves; the day ends with it.
            SettleDefects();

            _scratch.Clear();
            foreach (Parcel occupant in _bed.Grid.Occupants)
            {
                occupant.CollectStack(_scratch);
            }

            BalanceConfig balance = _registry.Balance;
            foreach (Parcel parcel in _scratch)
            {
                DestinationDefinition destination = parcel.Definition != null ? parcel.Definition.Destination : null;
                int index = parcel.Definition != null ? _registry.IndexOfParcel(parcel.Definition) : -1;

                if (IsOnRoute(destination))
                {
                    int pay = balance.GetPayout(parcel.Definition.Size);
                    Log(ShiftEventKind.Shipped, parcel.LastHandledBy, pay, index);
                    Earn(pay);

                    ShiftReport shipped = _report.Value;
                    shipped.ShippedCount++;
                    shipped.ShippedPay += pay;
                    _report.Value = shipped;
                }
                else
                {
                    Log(ShiftEventKind.Misrouted, parcel.LastHandledBy, -balance.penaltyWrongDestination, index);
                    Charge(balance.penaltyWrongDestination);

                    ShiftReport wrong = _report.Value;
                    wrong.MisroutedCount++;
                    wrong.MisroutePenalty += balance.penaltyWrongDestination;
                    _report.Value = wrong;

                    // Charged once and gone from the depot, but not gone from the game: a later truck brings
                    // it back, still addressed where it always was.
                    if (index >= 0)
                    {
                        _returns.Add(index);
                    }
                }
            }

            foreach (Parcel parcel in _scratch)
            {
                Remove(parcel);
            }

            _scratch.Clear();
            ClearQueue();

            ShiftReport report = _report.Value;
            report.MoneyAfter = _money.Value;
            _report.Value = report;

            // Counted already, but the door has to come down and the lorry has to pull away before the
            // day is over. Nothing can be reached through a closing door, so nothing is lost by the wait.
            SetPhase(ShiftPhase.TruckLeaving);
            Debug.Log($"[BOXCO] Truck left. Shipped {report.ShippedCount}, misrouted {report.MisroutedCount}.");
        }

        /// <summary>
        /// What the end of the day does to everything that was still broken.
        ///
        /// A defect only counts as handled while the parcel is standing in the pen for its own kind. Anything
        /// else - on a shelf, in the truck, in somebody's hands, in the wrong isolator - goes off when the
        /// shift ends and takes itself with it.
        ///
        /// Anything that did spend the night in the right pen wakes up as ordinary cargo. That is what keeps
        /// an isolator a place rather than a bin: contained is a state a parcel passes through on the way
        /// back to being deliverable, not the end of its life.
        /// </summary>
        private void SettleDefects()
        {
            _scratch.Clear();
            foreach (Parcel parcel in SurfaceRegistry.AllParcels)
            {
                if (parcel != null && parcel.IsDefective)
                {
                    _scratch.Add(parcel);
                }
            }

            foreach (Parcel parcel in _scratch)
            {
                int typeIndex = parcel.Definition != null ? _registry.IndexOfParcel(parcel.Definition) : -1;

                if (parcel.IsContained)
                {
                    // No money either way. Not losing a hundred and fifty is the reward.
                    Log(ShiftEventKind.Neutralised, parcel.LastHandledBy, 0, typeIndex);
                    parcel.ServerClearDefect();
                    continue;
                }

                DefectDefinition defect = parcel.ActiveDefect;
                int penalty = defect != null ? defect.MissedPenalty : 0;

                Log(ShiftEventKind.MissedDefect, parcel.LastHandledBy, -penalty, typeIndex);
                Charge(penalty);

                parcel.BreakStack();
                Remove(parcel);
            }

            _scratch.Clear();
        }

        /// <summary>
        /// Sends the customer at the window home empty handed.
        ///
        /// The way out of a queue that cannot move: a parcel really can be gone, and without this the person
        /// standing in front of the window blocks everyone behind them for their full ninety seconds while
        /// the crew can do nothing about it.
        /// </summary>
        public void ServerTurnAwayCustomer(Customer customer, int clientId)
        {
            if (!IsServerStarted || customer == null || customer.QueueSlot != 0 || !_queue.Contains(customer))
            {
                return;
            }

            int penalty = _registry.Balance.penaltyTurnedAway;
            Log(ShiftEventKind.TurnedAway, clientId, -penalty, -1);
            Charge(penalty);
            Dismiss(customer);
        }

        // -------------------------------------------------------------------------------------------------
        // Small host side helpers. Money and the log move together on purpose: a change to the wallet that
        // nobody is named for is exactly the thing the report exists to prevent.
        // -------------------------------------------------------------------------------------------------

        private uint Seconds(float seconds) => (uint)Mathf.Max(1f, seconds / (float)TimeManager.TickDelta);

        private void Earn(int amount)
        {
            _money.Value += amount;
        }

        private void Charge(int amount)
        {
            _money.Value -= amount;
        }

        private void Log(ShiftEventKind kind, int clientId, int amount, int definitionIndex)
        {
            _events.Add(new ShiftEvent
            {
                Kind = (byte)kind,
                ClientId = clientId,
                Amount = amount,
                DefinitionIndex = definitionIndex
            });

            ShiftReport report = _report.Value;
            switch (kind)
            {
                case ShiftEventKind.Delivered:
                    report.DeliveredCount++;
                    report.DeliveredPay += amount;
                    break;

                case ShiftEventKind.CustomerLeft:
                    report.CustomersLeftCount++;
                    report.CustomersLeftPenalty += -amount;
                    break;

                case ShiftEventKind.MissedDefect:
                    report.MissedDefectCount++;
                    report.MissedDefectPenalty += -amount;
                    break;

                case ShiftEventKind.Neutralised:
                    report.NeutralisedCount++;
                    break;

                case ShiftEventKind.TurnedAway:
                    report.TurnedAwayCount++;
                    report.TurnedAwayPenalty += -amount;
                    break;

                case ShiftEventKind.DeliveredDefective:
                    report.DeliveredDefectiveCount++;
                    break;

                default:
                    return;
            }

            _report.Value = report;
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

        private List<ParcelDefinition> CollectTypes(bool local)
        {
            var pool = new List<ParcelDefinition>();
            IReadOnlyList<ParcelDefinition> parcels = _registry.Parcels;
            for (int i = 0; i < parcels.Count; i++)
            {
                ParcelDefinition definition = parcels[i];
                if (definition == null || definition.Destination == null)
                {
                    continue;
                }

                // Defects are authored and audible already, but the isolator arrives with M4 and a parcel
                // that has nowhere to go is a punishment rather than a mechanic.
                if (definition.HasDefect || definition.Destination.IsLocal != local)
                {
                    continue;
                }

                pool.Add(definition);
            }

            return pool;
        }

        private static ParcelDefinition PickWeighted(List<ParcelDefinition> pool)
        {
            if (pool.Count == 0)
            {
                return null;
            }

            float total = 0f;
            foreach (ParcelDefinition definition in pool)
            {
                total += definition.SpawnWeight;
            }

            if (total <= 0f)
            {
                return pool[Random.Range(0, pool.Count)];
            }

            float roll = Random.value * total;
            foreach (ParcelDefinition definition in pool)
            {
                roll -= definition.SpawnWeight;
                if (roll <= 0f)
                {
                    return definition;
                }
            }

            return pool[pool.Count - 1];
        }
    }
}
