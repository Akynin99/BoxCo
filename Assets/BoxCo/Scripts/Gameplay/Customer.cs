using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>Which way the cargo is meant to move at the window.</summary>
    /// <summary>
    /// Where a client is in the fitting, if they are in one at all. Replicated, because it is what
    /// every machine derives their position and the cabin door from.
    /// </summary>
    public enum FitStep : byte
    {
        None = 0,

        /// <summary>Walking to the cabin with the box.</summary>
        ToCabin = 1,

        /// <summary>Behind the closed door.</summary>
        Inside = 2,

        /// <summary>Done with it and walking off the way they came.</summary>
        Leaving = 3,
        Returning = 4
    }

    /// <summary>
    /// The last thing that happened to a client worth saying something about. Picks which list of
    /// <see cref="CustomerLinesConfig"/> their line comes from, and - with the fit step - when it shows.
    /// </summary>
    public enum CustomerMoment : byte
    {
        /// <summary>Walked up to the window: their name, or the returns.</summary>
        Arrived = 0,
        HandedOver = 1,
        HandedOverSpoiled = 2,
        Kept = 3,
        Declined = 4,
        Refused = 5,
        ReturnsTaken = 6
    }

    public enum CustomerErrand : byte
    {
        /// <summary>Here to collect the parcel that was born theirs.</summary>
        Collect = 0,

        /// <summary>Here to hand in returns, which leave on the evening vehicle.</summary>
        Bring = 1,

        /// <summary>
        /// Here to send a parcel of their own (§05's third request, unlocked by progress). Handled at the
        /// counter exactly like returns - put down, taken in, off on the evening vehicle - but the box is
        /// the client's own, so it can be cold, fragile or heavy like anything off a pallet.
        /// </summary>
        Ship = 2
    }

    /// <summary>
    /// One person at a service window.
    ///
    /// A client is planned, never rolled: they exist because a parcel on some pallet is theirs, so asking
    /// for something the depot never had is impossible by construction (GDD v2 §05). They enter through
    /// the street door, walk to their queue slot or waiting chair, and have no patience meter - the day
    /// is a finite list, not a race.
    ///
    /// Neither errand needs a keypress. A collector recognizes what lands on the counter and
    /// takes their parcel or does not; a bringer puts theirs down and waits for the counter to be
    /// cleared. The one button is E - the player's own refusal, which is a decision, not a transaction.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Customer : NetworkBehaviour, IInteractable
    {
        private readonly SyncVar<byte> _errand = new SyncVar<byte>((byte)CustomerErrand.Collect);
        private readonly SyncVar<int> _windowIndex = new SyncVar<int>(0);
        private readonly SyncVar<int> _queueSlot = new SyncVar<int>(0);
        private readonly SyncVar<int> _chairIndex = new SyncVar<int>(-1);

        /// <summary>Collect: the parcel they are owed. Bring: nothing, theirs do not exist yet.</summary>
        private readonly SyncVar<int> _parcelObjectId = new SyncVar<int>(-1);

        /// <summary>Which cabin they went into, or -1. Drives the door on every machine.</summary>
        private readonly SyncVar<sbyte> _cabin = new SyncVar<sbyte>(-1);

        private readonly SyncVar<byte> _fitStep = new SyncVar<byte>((byte)FitStep.None);

        /// <summary>
        /// Whether they will keep it, decided as they go in rather than as they come out.
        ///
        /// Replicated because the sounds through the door give it away on purpose (§05): a pleased
        /// "mmm" means they are keeping it, silence means they are not, and every machine has to play
        /// the same hint or the hint is a lie on one of them.
        /// </summary>
        private readonly SyncVar<bool> _keeps = new SyncVar<bool>(true);

        /// <summary>What they last had reason to say something about, and which of the lines for it.</summary>
        private readonly SyncVar<byte> _moment = new SyncVar<byte>((byte)CustomerMoment.Arrived);

        private readonly SyncVar<byte> _line = new SyncVar<byte>(0);

        /// <summary>
        /// Collect: their recipient index, carried by the client themself. Read from here rather than
        /// from the parcel, because the prompt must work on a machine the parcel has not reached yet.
        /// </summary>
        private readonly SyncVar<short> _recipient = new SyncVar<short>(-1);

        /// <summary>Bring: how many boxes they turned up with, for the prompt.</summary>
        private readonly SyncVar<byte> _bringCount = new SyncVar<byte>(0);

        /// <summary>
        /// Their parcel no longer exists - binned, most likely. Replicated rather than worked out on
        /// each machine, because a client that has not been told about the despawn yet would otherwise
        /// show a person waiting patiently for a box the host knows is gone.
        /// </summary>
        private readonly SyncVar<bool> _parcelGone = new SyncVar<bool>(false);

        private bool _placed;
        // X/Z and yaw in one snapshot so a joining observer starts on the current walking segment.
        private readonly SyncVar<Vector3> _pose = new SyncVar<Vector3>();
        private readonly CustomerRoute _route = new CustomerRoute();

        internal static Customer Find(int id) => Everyone.Find(c => c != null && c.ObjectId == id);

        internal static Vector3 Street(DepotGreyboxConfig config, bool leaving)
        {
            Vector3 front = DepotGreyboxBuilder.CustomerStand(config, 0, 0);
            return front + Vector3.forward * config.customerApproachDistance
                + Vector3.right * ((leaving ? 1f : -1f) * config.entranceWidth * 0.22f);
        }

        // Host only. What is still in their arms, and what they have put down and not seen collected yet.
        private readonly List<ParcelSpec> _undropped = new List<ParcelSpec>();
        private readonly List<int> _dropped = new List<int>();

        public CustomerErrand Errand => (CustomerErrand)_errand.Value;

        /// <summary>Puts boxes on the counter rather than waiting for one: returns, or a shipment.</summary>
        public bool BringsParcels => Errand != CustomerErrand.Collect;

        public int Cabin => _cabin.Value;
        public FitStep Fitting => (FitStep)_fitStep.Value;
        public bool IsFitting => Fitting != FitStep.None;

        /// <summary>Every client in the depot right now, for the cabins to ask who is in them.</summary>
        public static IEnumerable<Customer> All => Everyone;

        private static readonly List<Customer> Everyone = new List<Customer>();

        /// <summary>Host only: sends them off to a cabin with what they came for.</summary>
        internal void ServerBeginFitting(int cabin, bool keeps, int author)
        {
            ServedBy = author;
            _cabin.Value = (sbyte)cabin;
            _keeps.Value = keeps;
            _fitStep.Value = (byte)FitStep.ToCabin;
        }

        /// <summary>
        /// Host only: something happened worth a remark. The line is a roll across the whole byte and
        /// wrapped into whatever list it lands in on each machine, so the host never needs the text - and a
        /// designer lengthening a list changes which line is said, never whether one is.
        /// </summary>
        internal void ServerSay(CustomerMoment moment)
        {
            _moment.Value = (byte)moment;
            _line.Value = (byte)UnityEngine.Random.Range(0, 256);
        }

        /// <summary>Whether this one walks off with it. Known from the moment the door shuts.</summary>
        public bool KeepsIt => _keeps.Value;

        /// <summary>Host only: moves them along the fitting.</summary>
        internal void ServerSetFitStep(FitStep step)
        {
            _fitStep.Value = (byte)step;
        }

        /// <summary>Where this client is trying to be right now, on every machine alike.</summary>
        public Vector3 StandPoint
        {
            get
            {
                DepotGreyboxConfig greybox =
                    GameContext.Instance != null && GameContext.Instance.Registry != null
                        ? GameContext.Instance.Registry.Greybox
                        : null;
                if (greybox == null)
                {
                    return transform.position;
                }

                switch (Fitting)
                {
                    case FitStep.ToCabin:
                    case FitStep.Inside:
                        FittingCabin cabin = FittingRooms.At(_cabin.Value);
                        return cabin != null && cabin.Inside != null
                            ? cabin.Inside.position
                            : FittingRoomBuilder.CabinSpot(greybox, _cabin.Value);

                    case FitStep.Returning:
                        // The other end of the counter remains reachable while the front client is served.
                        return DepotGreyboxBuilder.CustomerStand(greybox, _windowIndex.Value, 0)
                               + Vector3.forward * (greybox.serviceCounterLengthCells
                                   * GameContext.Instance.Registry.Balance.cellSize * 0.55f);
                    case FitStep.Leaving:
                        return Street(greybox, true);

                    default:
                        if (_chairIndex.Value >= 0)
                        {
                            Pose seat = DepotGreyboxBuilder.WaitingSeat(greybox, _chairIndex.Value);
                            return new Vector3(seat.position.x, 0f, seat.position.z);
                        }

                        return DepotGreyboxBuilder.CustomerStand(
                            greybox, _windowIndex.Value, _queueSlot.Value);
                }
            }
        }

        /// <summary>Whether they have got where they are going, whatever that is at the moment.</summary>
        public bool AtStandPoint
        {
            get
            {
                Vector3 gap = transform.position - StandPoint;
                gap.y = 0f;
                return gap.sqrMagnitude < 0.09f;
            }
        }
        internal int ServedBy { get; private set; } = -1;
        public int WindowIndex => _windowIndex.Value;
        public int QueueSlot => _queueSlot.Value;
        public int ChairIndex => _chairIndex.Value;

        public CustomerMoment Moment => (CustomerMoment)_moment.Value;

        /// <summary>
        /// What this client is saying out loud right now, or null. Each moment has its own stretch of the
        /// visit it is said over: the arrival line while they stand at the window, the thanks on the walk
        /// to the cabin, the verdict on the walk out. Everything that decides it already replicates - the
        /// moment and the line number are two bytes - and the words come from the lines config on each
        /// machine (tech plan C29, C30).
        /// </summary>
        public string SpokenLine
        {
            get
            {
                bool showing;
                switch (Moment)
                {
                    case CustomerMoment.Arrived:
                        showing = _queueSlot.Value == 0 && !IsFitting && HasArrived;
                        break;
                    case CustomerMoment.HandedOver:
                    case CustomerMoment.HandedOverSpoiled:
                        showing = Fitting == FitStep.ToCabin;
                        break;
                    default:
                        showing = Fitting == FitStep.Leaving || Fitting == FitStep.Returning;
                        break;
                }

                if (!showing)
                {
                    return null;
                }

                DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
                string[] lines = LinesFor(registry != null ? registry.CustomerLines : null);
                if (lines == null || lines.Length == 0)
                {
                    // Nothing authored for this moment is silence, except at the window, where a client
                    // who says nothing would leave the crew guessing what to fetch.
                    if (Moment != CustomerMoment.Arrived)
                    {
                        return null;
                    }

                    switch (Errand)
                    {
                        case CustomerErrand.Bring:
                            return $"Возврат, {_bringCount.Value} шт.";
                        case CustomerErrand.Ship:
                            return "Отправить посылку";
                        default:
                            return $"Мне на имя {WantedName()}";
                    }
                }

                return lines[_line.Value % lines.Length]
                    .Replace("{name}", WantedName())
                    .Replace("{count}", _bringCount.Value.ToString());
            }
        }

        private string[] LinesFor(CustomerLinesConfig config)
        {
            if (config == null)
            {
                return null;
            }

            switch (Moment)
            {
                case CustomerMoment.Arrived:
                    switch (Errand)
                    {
                        case CustomerErrand.Bring:
                            return config.arrivedWithReturns;
                        case CustomerErrand.Ship:
                            return config.arrivedWithShipment;
                        default:
                            return config.arrived;
                    }
                case CustomerMoment.HandedOver:
                    return config.handedOver;
                case CustomerMoment.HandedOverSpoiled:
                    return config.handedOverSpoiled;
                case CustomerMoment.Kept:
                    return config.kept;
                case CustomerMoment.Declined:
                    return config.declined;
                case CustomerMoment.Refused:
                    return config.refused;
                case CustomerMoment.ReturnsTaken:
                    return config.returnsTaken;
                default:
                    return null;
            }
        }

        /// <summary>Host side: which parcel this client is owed, or null once it has gone.</summary>
        private Parcel _serverOrder;
        public Parcel Wanted => IsServerStarted ? _serverOrder : SurfaceRegistry.FindParcel(_parcelObjectId.Value);

        /// <summary>
        /// Standing in their place rather than still walking to it.
        ///
        /// This is what paces the queue. The next person sets off when the one in front of them has
        /// arrived, so the stream of clients is spaced by how long it takes to walk in - never by a
        /// countdown, which is the one thing GDD v2 forbids outright.
        ///
        /// The host evaluates its route position for admission. Observers use the displayed position
        /// for the arrival line.
        /// </summary>
        public bool HasArrived
        {
            get
            {
                DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
                if (registry == null || registry.Greybox == null || !_placed)
                {
                    return false;
                }

                Vector3 stand = StandPoint;

                // Flat distance: the stand is on the floor and the customer's own origin is too, but a
                // height difference would otherwise keep somebody "walking" forever.
                Vector3 here = transform.position;
                return (new Vector2(here.x - stand.x, here.z - stand.z)).sqrMagnitude < 0.04f;
            }
        }

        /// <summary>Host side: the returns they have not managed to put on the counter yet.</summary>
        internal List<ParcelSpec> Undropped => _undropped;

        /// <summary>Host side: ids of the parcels they put down that are still sitting there.</summary>
        internal List<int> Dropped => _dropped;

        /// <summary>Called on the server before spawning, so the errand arrives with the person.</summary>
        public void ServerInitialize(
            CustomerErrand errand, int windowIndex, int queueSlot, int chairIndex,
            int parcelObjectId, short recipient, int bringCount)
        {
            transform.position = Street(GameContext.Instance.Registry.Greybox, false);
            PublishPose();
            _errand.Value = (byte)errand;
            _windowIndex.Value = windowIndex;
            _queueSlot.Value = queueSlot;
            _chairIndex.Value = chairIndex;
            _parcelObjectId.Value = parcelObjectId;
            _serverOrder = SurfaceRegistry.FindParcel(parcelObjectId);
            _recipient.Value = recipient;
            _bringCount.Value = (byte)Mathf.Clamp(bringCount, 0, 255);
            ServerSay(CustomerMoment.Arrived);
        }

        /// <summary>Whether the host has already worked out that their parcel is not coming.</summary>
        public bool ToldParcelGone => _parcelGone.Value;

        /// <summary>Host side: there is nothing left in the depot for this person.</summary>
        public void ServerMarkParcelGone()
        {
            _parcelGone.Value = true;
        }

        /// <summary>Host side: someone ahead in the queue left, so shuffle up.</summary>
        public void ServerSetQueueSlot(int slot)
        {
            _queueSlot.Value = slot;
            _chairIndex.Value = -1;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            // The register the cabins read to find out who is behind their door. On every machine,
            // because every machine shuts its own doors.
            if (!Everyone.Contains(this))
            {
                Everyone.Add(this);
            }

            PlaceAtWindow();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (!IsServerStarted) Everyone.Remove(this);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (!Everyone.Contains(this)) Everyone.Add(this);
            PlaceAtWindow();
        }

        public override void OnStopServer()
        {
            Everyone.Remove(this);
            base.OnStopServer();
        }

        private void PublishPose()
        {
            var at = transform.position;
            _pose.Value = new Vector3(at.x, transform.eulerAngles.y, at.z);
        }

        private void Update() => PlaceAtWindow();

        private void PlaceAtWindow()
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (registry == null || registry.Greybox == null) return;
            bool firstPose = !_placed;
            if (firstPose)
            {
                _placed = true;
                CustomerBodyBuilder.Build(transform, Errand);
                gameObject.name = $"Customer_{Errand}";
            }
            if (IsServerStarted)
            {
                Vector3 goal = StandPoint;
                Vector3 before = transform.position;
                Vector3 next = _route.Step(this, registry.Greybox, before, goal,
                    registry.Balance.customerWalkSpeed * Time.deltaTime);
                transform.position = next;
                if ((next - before).sqrMagnitude > 0.000001f)
                    transform.rotation = Quaternion.LookRotation(next - before);
                else if (!IsFitting && HasArrived)
                    transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                PublishPose();
            }
            else
            {
                Vector3 pose = _pose.Value;
                Vector3 target = new Vector3(pose.x, 0f, pose.z);
                transform.position = firstPose ? target : Vector3.MoveTowards(transform.position, target,
                    registry.Balance.customerWalkSpeed * Time.deltaTime);
                transform.rotation = Quaternion.Euler(0f, pose.y, 0f);
            }
            CustomerBodyBuilder.SetSeated(transform, ChairIndex >= 0 && AtStandPoint && !IsFitting);
        }

        // -------------------------------------------------------------------------------------------------
        // Interaction. The client is the thing you act on; the counter is only where the parcel sits.
        // -------------------------------------------------------------------------------------------------

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            if (Fitting == FitStep.Returning)
            {
                prompt = AtStandPoint ? "Освободите место на стойке для возврата" : "Несёт возврат к стойке";
                return true;
            }
            if (IsFitting)
            {
                prompt = null;
                return false;
            }
            if (_queueSlot.Value != 0 || !HasArrived)
            {
                prompt = "Ждёт своей очереди";
                return true;
            }

            if (Errand == CustomerErrand.Bring)
            {
                prompt = "Сдаёт возвраты на стойку     [E] Выпроводить";
                return true;
            }

            if (Errand == CustomerErrand.Ship)
            {
                prompt = "Сдаёт посылку на отправку     [E] Выпроводить";
                return true;
            }

            if (_parcelGone.Value)
            {
                prompt = "Этой посылки в депо нет     [E] Отказать (репутация)";
                return true;
            }

            // The only thing to press is the one that admits defeat. Collecting is settled by what lands on
            // the counter, and the name is in the client's own speech bubble; all this adds is the refusal.
            prompt = "Ждёт свою посылку     [E] Отказать (репутация)";
            return true;
        }

        /// <summary>
        /// Nothing to do. A client is something to read rather than something to press: what settles either
        /// errand is what is on the counter, and the prompt above is the whole interaction.
        /// </summary>
        public void Interact(PlayerInteractor interactor)
        {
        }

        /// <summary>The name the client says at the window.</summary>
        public string WantedName()
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            return registry != null && registry.CustomerLines != null
                ? registry.CustomerLines.RecipientName(_recipient.Value)
                : string.Empty;
        }

        /// <summary>
        /// The player's refusal. Costs reputation for a collector; a bringer is simply seen out. Cannot
        /// be taken back, which is why it is its own key and not the interact button.
        /// </summary>
        public void RequestRefuse()
        {
            if (_queueSlot.Value == 0)
            {
                ServerRequestRefuse();
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestRefuse(NetworkConnection sender = null)
        {
            GameSession.Instance?.ServerRefuseCustomer(this, sender != null ? sender.ClientId : -1);
        }
    }
}
