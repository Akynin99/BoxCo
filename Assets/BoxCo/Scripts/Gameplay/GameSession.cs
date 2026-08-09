using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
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
        private readonly SyncVar<ShiftReport> _report = new SyncVar<ShiftReport>(default);

        /// <summary>Registry indices of the destinations this shift's truck is visiting.</summary>
        private readonly SyncList<int> _route = new SyncList<int>();

        // Host only. A misroute is not a loss: the parcel comes back in a later manifest, so the definition
        // index of every parcel sent to the wrong town waits here until a truck arrives to return it.
        private readonly List<int> _returns = new List<int>();
        private readonly List<Parcel> _scratch = new List<Parcel>();

        private StorageSurface _bed;
        private DefinitionRegistry _registry;

        public ShiftPhase Phase => _phase.Value;
        public int ShiftNumber => _shiftNumber.Value;
        public int Money => _money.Value;
        public ShiftReport Report => _report.Value;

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

            BeginShift();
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

            // Emptying the truck is what opens it for loading. Putting something back in closes it again,
            // which is correct rather than a loophole: the phase describes the truck, not the players.
            if (_phase.Value == ShiftPhase.Unloading && _bed.Grid.IsEmpty)
            {
                _phase.Value = ShiftPhase.Loading;
                Debug.Log($"[BOXCO] Truck empty. Loading for {RouteLabel()}.");
            }

            bool running = _phase.Value == ShiftPhase.Unloading || _phase.Value == ShiftPhase.Loading;
            if (running && TimeManager.Tick >= _shiftEndTick.Value)
            {
                Debug.Log("[BOXCO] The shift ran out, so the truck left on its own.");
                Dispatch();
            }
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

            BeginShift();
        }

        // -------------------------------------------------------------------------------------------------
        // Host side day.
        // -------------------------------------------------------------------------------------------------

        private void BeginShift()
        {
            if (_registry == null || _registry.Balance == null)
            {
                Debug.LogError("[BOXCO] No balance config, so no shift can be scheduled.", this);
                return;
            }

            BalanceConfig balance = _registry.Balance;

            _shiftNumber.Value += 1;
            RollRoute(balance);

            uint length = (uint)Mathf.Max(1f, balance.shiftLengthSeconds / (float)TimeManager.TickDelta);
            _shiftEndTick.Value = TimeManager.Tick + length;

            FillTruck(balance);
            SeedOutboundCargo(balance);

            _phase.Value = ShiftPhase.Unloading;
            Debug.Log($"[BOXCO] Shift {_shiftNumber.Value} started. Truck is going to {RouteLabel()}.");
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
            int target = Mathf.Max(0, balance.parcelsPerShiftSolo);
            int loaded = 0;

            for (int i = _returns.Count - 1; i >= 0 && loaded < target; i--)
            {
                ParcelDefinition definition = _registry.GetParcel(_returns[i]);
                _returns.RemoveAt(i);
                if (definition != null && TryLoadIntoTruck(definition))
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
                if (definition == null || !TryLoadIntoTruck(definition))
                {
                    break;
                }

                loaded++;
            }

            Debug.Log($"[BOXCO] Truck arrived with {loaded} parcels.");
        }

        private bool TryLoadIntoTruck(ParcelDefinition definition)
        {
            Parcel parcel = ParcelFactory.Create(definition, _registry, _bed.transform.position);
            if (parcel == null)
            {
                return false;
            }

            if (!TryFindBedSlot(parcel, out Vector2Int origin))
            {
                // The bed decides how much a day can hold. Nothing is lost by not fitting - it simply was
                // never put on this truck.
                InstanceFinder.ServerManager.Despawn(parcel.gameObject);
                return false;
            }

            parcel.ServerPark(_bed, origin);
            return true;
        }

        /// <summary>
        /// First free footprint on the bed, scanned rather than checked through CanPlace: a parcel that has
        /// only just spawned is still standing where it was created, and the physical overlap test would
        /// veto it against itself.
        /// </summary>
        private bool TryFindBedSlot(Parcel parcel, out Vector2Int origin)
        {
            Vector2Int footprint = parcel.FootprintXZ;
            for (int y = 0; y + footprint.y <= _bed.Cells.y; y++)
            {
                for (int x = 0; x + footprint.x <= _bed.Cells.x; x++)
                {
                    var candidate = new Vector2Int(x, y);
                    if (_bed.Grid.IsFree(candidate, footprint))
                    {
                        origin = candidate;
                        return true;
                    }
                }
            }

            origin = default;
            return false;
        }

        /// <summary>
        /// Drops a few outbound parcels on the hall floor at the start of a shift.
        ///
        /// Placeholder, and a deliberately crude one: outbound cargo is supposed to arrive in the hands of
        /// customers at the window, and until that queue exists there would be nothing at all to load the
        /// truck with. Delete this the day customers can hand a parcel in.
        /// </summary>
        private void SeedOutboundCargo(BalanceConfig balance)
        {
            List<ParcelDefinition> outbound = CollectTypes(local: false);
            if (outbound.Count == 0)
            {
                return;
            }

            int count = Mathf.Max(0, balance.leftoverOutboundParcels);
            for (int i = 0; i < count; i++)
            {
                ParcelDefinition definition = PickWeighted(outbound);
                if (definition == null)
                {
                    continue;
                }

                var position = new Vector3(-3f + i * 1.2f, 1.2f, 5f);
                ParcelFactory.Create(definition, _registry, position);
            }
        }

        private void Dispatch()
        {
            _scratch.Clear();
            foreach (Parcel occupant in _bed.Grid.Occupants)
            {
                occupant.CollectStack(_scratch);
            }

            // A fresh report rather than the previous one edited: every line has to be about this day, and a
            // counter that is only reset when something happens to it reads as a total when it is not.
            var report = new ShiftReport { ShiftNumber = _shiftNumber.Value };

            BalanceConfig balance = _registry.Balance;
            foreach (Parcel parcel in _scratch)
            {
                DestinationDefinition destination = parcel.Definition != null ? parcel.Definition.Destination : null;
                if (IsOnRoute(destination))
                {
                    report.ShippedCount++;
                    report.ShippedPay += balance.GetPayout(parcel.Definition.Size);
                }
                else
                {
                    report.MisroutedCount++;
                    report.MisroutePenalty += balance.penaltyWrongDestination;

                    // Charged once and gone from the depot, but not gone from the game: a later truck brings
                    // it back, still addressed where it always was.
                    int index = _registry.IndexOfParcel(parcel.Definition);
                    if (index >= 0)
                    {
                        _returns.Add(index);
                    }
                }
            }

            foreach (Parcel parcel in _scratch)
            {
                if (parcel.Surface != null)
                {
                    parcel.Surface.Remove(parcel);
                }

                InstanceFinder.ServerManager.Despawn(parcel.gameObject);
            }

            _scratch.Clear();

            _money.Value += report.ShippedPay + report.DeliveredPay - report.MisroutePenalty;
            report.MoneyAfter = _money.Value;
            _report.Value = report;

            _phase.Value = ShiftPhase.Report;
            Debug.Log($"[BOXCO] Truck left. Shipped {report.ShippedCount}, misrouted {report.MisroutedCount}.");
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
