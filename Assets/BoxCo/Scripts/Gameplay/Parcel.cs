using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>Where a parcel is right now. The host owns this value.</summary>
    public enum ParcelState
    {
        /// <summary>Lying in the world under its own physics.</summary>
        Loose = 0,

        /// <summary>Carried by a player: kinematic, parented to a hand, no collider.</summary>
        Held = 1,

        /// <summary>Placed on a storage surface: kinematic, but still solid so it can be picked back up.</summary>
        Parked = 2,
        WithCustomer = 3
    }

    /// <summary>
    /// Runtime state of one parcel, and the only place its physics mode is changed.
    ///
    /// Under GDD v2 a parcel has no type: it *is* its instance data - a shape, a storage condition, a
    /// fragile flag, a recipient and state flags - and all of it rides along with the spawn as sync vars.
    /// There is one parcel prefab in the game and every box is built from these few bytes.
    ///
    /// The object is built as an unscaled root with a scaled mesh child. Scaling the root would be
    /// simpler by one line and would then quietly resize the top surface, the collider and everything
    /// stacked on it, because children inherit scale.
    ///
    /// Stacking rides on the hierarchy locally, but that parenting is never what replicates: a parcel
    /// replicates the surface it stands on and the cell it starts at, and every client rebuilds the tower.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Parcel : NetworkBehaviour, IInteractable
    {
        private readonly SyncVar<byte> _shape = new SyncVar<byte>(0);
        private readonly SyncVar<byte> _storage = new SyncVar<byte>(0);
        private readonly SyncVar<byte> _flags = new SyncVar<byte>((byte)ParcelFlags.None);
        private readonly SyncVar<bool> _fragile = new SyncVar<bool>(false);

        /// <summary>
        /// Flagged for the evening vehicle: returns brought over the counter, and parcels whose client
        /// was refused (placeholder B5 - they go back to the aggregator rather than silting the depot).
        /// The truck bed only accepts flagged cargo, and the flag is what the check reads on every
        /// machine, prediction included.
        /// </summary>
        private readonly SyncVar<bool> _outbound = new SyncVar<bool>(false);

        /// <summary>
        /// Heavy. Replicated because what it does happens on the host, but never shown: the whole point
        /// is that it cannot be read off the box (§02.1) - only off the scales.
        /// </summary>
        private readonly SyncVar<bool> _heavy = new SyncVar<bool>(false);

        private readonly SyncVar<short> _recipient = new SyncVar<short>(-1);
        private readonly SyncVar<bool> _namePrinted = new SyncVar<bool>(false);
        private readonly SyncVar<byte> _nameFace = new SyncVar<byte>(0);
        private readonly SyncVar<uint> _scannerEntryTick = new SyncVar<uint>(0);
        private readonly SyncVar<bool> _scannerFinished = new SyncVar<bool>(false);
        /// <summary>
        /// The marks the crew have put on this box. Replicated, because a mark is the crew's own memory
        /// of what is inside and losing it on a rejoin would lose the whole point of marking.
        /// </summary>
        private readonly SyncList<StampPrint> _prints = new SyncList<StampPrint>();

        private readonly SyncVar<ParcelPlacement> _placement = new SyncVar<ParcelPlacement>(ParcelPlacement.Loose);
        private readonly List<Parcel> _stackBuffer = new List<Parcel>();

        private Rigidbody _body;
        private Vector3 _scatterFrom;
        private Collider _collider;
        private FishNet.Component.Transforming.NetworkTransform _networkTransform;
        private StorageSurface _top;
        private ParcelPlacement _appliedPlacement = ParcelPlacement.Loose;
        private bool _built;
        private float _tiltBreakDegrees = 25f;
        private float _impactBreakImpulse = 2.5f;
        private int _floorStackMaxCells = 15;

        // A placement that named a surface this machine has not built yet - a pallet record and the
        // parcels on it can arrive in either order. Retried every frame until the surface exists.
        private bool _placementPending;

        public ParcelState State { get; private set; } = ParcelState.Loose;

        public ParcelShape Shape => (ParcelShape)_shape.Value;

        /// <summary>
        /// The shape's internal class (§02). Read by the commission and the carrying speed and by nothing
        /// else - placement goes by cells, never by class.
        /// </summary>
        public ParcelSize SizeClass { get; private set; } = ParcelSize.Medium;
        public StorageKind Storage => (StorageKind)_storage.Value;
        public ParcelFlags Flags => (ParcelFlags)_flags.Value;
        public bool Wet => (Flags & ParcelFlags.Wet) != 0;
        public bool Crushed => (Flags & ParcelFlags.Crushed) != 0;
        public bool Opened => (Flags & ParcelFlags.Opened) != 0;
        public bool Fragile => _fragile.Value;
        public bool Heavy => _heavy.Value;

        /// <summary>Every mark on this box, in the order they were made.</summary>
        public IReadOnlyList<StampPrint> Prints => _prints;

        /// <summary>
        /// Wet and crushed are independently visible, but either makes the box spoiled.
        /// </summary>
        public bool IsSpoiled => Wet || Crushed;

        /// <summary>No state flags at all, including the ordinary opened result of a fitting.</summary>
        public bool IsIntact => !Wet && !Crushed && !Opened;
        public bool IsOutbound => _outbound.Value;
        public int Recipient => _recipient.Value;
        public bool NamePrinted => _namePrinted.Value;
        public uint ScannerEntryTick => _scannerEntryTick.Value;
        public bool ScannerFinished => _scannerFinished.Value;
        public byte NameFace => _nameFace.Value;

        /// <summary>Size in cells in the box's own frame: x wide, y tall, z deep. Always whole cells, by design.</summary>
        public Vector3Int Footprint { get; private set; }

        /// <summary>
        /// The quarter turn this box stands at on its surface. Zero while it is carried or loose: until it
        /// is put down there is no surface for the turn to be relative to.
        /// </summary>
        public byte Orientation { get; private set; }

        /// <summary>Ground plan in cells as it stands now - what it holds on the surface under it.</summary>
        public Vector2Int FootprintXZ => FootprintOn(Orientation);

        /// <summary>Ground plan in cells if it were put down at this quarter turn.</summary>
        public Vector2Int FootprintOn(int orientation) =>
            ParcelOrientation.Turn(new Vector2Int(Footprint.x, Footprint.z), orientation);

        /// <summary>Box dimensions in metres, derived from the footprint and the cell size.</summary>
        public Vector3 Dimensions { get; private set; }

        /// <summary>Surface this parcel stands on, or null when it is loose or carried.</summary>
        public StorageSurface Surface { get; private set; }

        public Vector2Int OriginCell { get; private set; }

        /// <summary>This parcel's own top face as a storage surface.</summary>
        public StorageSurface Top => _top;

        public bool HasStackedParcels => _top != null && !_top.Grid.IsEmpty;

        /// <summary>The parcel this whole tower rests on - the only one that is not standing on a parcel.</summary>
        public Parcel StackRoot
        {
            get
            {
                Parcel current = this;
                while (current.Surface != null && current.Surface.Owner != null)
                {
                    current = current.Surface.Owner;
                }

                return current;
            }
        }

        /// <summary>Still moving under its own physics, so nothing should be balanced on it yet.</summary>
        public bool IsUnsettled =>
            State == ParcelState.Loose && _body != null && _body.linearVelocity.sqrMagnitude > 0.04f;

        /// <summary>
        /// Standing square enough to be built on. A box that came to rest on its side or against a wall
        /// has a top face pointing sideways, and anything placed on it would hang in the air.
        /// </summary>
        public bool IsUpright => Vector3.Angle(transform.up, Vector3.up) <= _tiltBreakDegrees;

        /// <summary>
        /// Height in cells of this parcel plus the tallest tower standing on it. This is what has to fit
        /// under a shelf, since a parcel is never carried alone once something is sitting on it.
        /// </summary>
        public int StackHeightCells
        {
            get
            {
                int tallestAbove = 0;
                if (_top != null)
                {
                    foreach (Parcel child in _top.Grid.Occupants)
                    {
                        tallestAbove = Mathf.Max(tallestAbove, child.StackHeightCells);
                    }
                }

                return Footprint.y + tallestAbove;
            }
        }

        /// <summary>How many parcels are riding on this one, at any depth.</summary>
        public int StackedCount
        {
            get
            {
                int total = 0;
                if (_top != null)
                {
                    foreach (Parcel child in _top.Grid.Occupants)
                    {
                        total += 1 + child.StackedCount;
                    }
                }

                return total;
            }
        }

        /// <summary>
        /// The recipient belongs to this box from birth, but the crew reads it only after scanning.
        /// </summary>
        public string RecipientName
        {
            get
            {
                CustomerLinesConfig lines = GameContext.Instance != null && GameContext.Instance.Registry != null
                    ? GameContext.Instance.Registry.CustomerLines
                    : null;
                return lines != null ? lines.RecipientName(Recipient) : string.Empty;
            }
        }

        public string DisplayName => NamePrinted ? RecipientName : "Имя неизвестно — через сканер";

        /// <summary>Standing on another box rather than on a surface of the depot.</summary>
        public bool RestsOnParcel => Surface != null && Surface.Owner != null;

        /// <summary>World height of the underside, where a puddle would touch it.</summary>
        public float BottomY => transform.position.y - Dimensions.y * 0.5f;

        /// <summary>
        /// What this box weighs, in the rigid body's units. Read off the balance rather than stored,
        /// because the only thing that changes it is the heavy property, and that is data.
        /// </summary>
        public float Mass => _body != null ? _body.mass : 1f;

        /// <summary>The pallet base this tower stands on, or null when it is off the pallet.</summary>
        public PalletLayer PalletLayer
        {
            get
            {
                StorageSurface root = StackRoot.Surface;
                return root != null ? root.GetComponent<PalletLayer>() : null;
            }
        }

        // A successful player placement is an offer to the collector currently assigned to that counter.
        // Stock left there by other sources has no recipient even if a player handled it earlier.
        internal int OfferAuthor { get; private set; } = -1;
        internal Customer OfferRecipient { get; private set; }
        internal void ClearOffer()
        {
            OfferAuthor = -1;
            OfferRecipient = null;
        }

        internal bool IsCarriedBy(Customer customer) =>
            _appliedPlacement.State == ParcelState.WithCustomer && _appliedPlacement.CarrierId == customer.ObjectId;

        internal void ServerCarryWith(Customer customer)
        {
            if (IsServerStarted)
                ServerApply(new ParcelPlacement { State = ParcelState.WithCustomer, CarrierId = customer.ObjectId });
        }

        /// <summary>Host-side attribution for handling and damage.</summary>
        internal int LastHandledBy { get; private set; } = -1;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _collider = GetComponent<Collider>();

            // Speculative contacts stop a dropped box from ever getting inside the floor in the first place,
            // and the depenetration clamp makes sure that anything which does get in is walked out rather
            // than launched. Both are cheap; a box shot across the room by the solver is not.
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _body.maxDepenetrationVelocity = 1f;
            _networkTransform = GetComponent<FishNet.Component.Transforming.NetworkTransform>();
            _placement.OnChange += OnPlacementChanged;
            _flags.OnChange += OnFlagsChanged;
            _prints.OnChange += OnPrintsChanged;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            SurfaceRegistry.RegisterParcel(ObjectId, this);
            Build();

            // A late joiner sees a depot mid-day, with parcels already in hands and on shelves.
            if (!IsServerStarted)
            {
                ApplyPlacement(_placement.Value);
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SurfaceRegistry.RegisterParcel(ObjectId, this);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            SurfaceRegistry.UnregisterParcel(ObjectId);
        }

        /// <summary>
        /// Clears the hands of whoever held this parcel before, unless they are still holding it. Tracked
        /// locally rather than read from the change event, because the server applies its own decisions
        /// without one.
        /// </summary>
        private void ReleaseFormerCarrier(ParcelPlacement next)
        {
            if (_appliedPlacement.State != ParcelState.Held)
            {
                return;
            }

            if (next.State == ParcelState.Held && next.CarrierId == _appliedPlacement.CarrierId)
            {
                return;
            }

            NetworkPlayer previousCarrier = NetworkPlayer.Find(_appliedPlacement.CarrierId);
            if (previousCarrier != null && previousCarrier.Carrier != null
                && previousCarrier.Carrier.Carried == this)
            {
                previousCarrier.Carrier.SetCarried(null);
            }
        }

        private void OnPlacementChanged(ParcelPlacement previous, ParcelPlacement next, bool asServer)
        {
            // A host receives this twice, once as the server and once as its own client, and it already
            // applied the change at the moment it made the decision. Testing only the flag would let the
            // second delivery re-run the whole placement on the one machine that least needs it.
            if (asServer || IsServerStarted)
            {
                return;
            }

            if (next.State == ParcelState.Held)
                CoopTrace.Log(this, "pickup", "received", next.CarrierId);
            ApplyPlacement(next);
        }

        /// <summary>Rebuilds the local world from what the host says, without judging any of it.</summary>
        private void ApplyPlacement(ParcelPlacement placement, bool predicted = false)
        {
            // Whoever was holding this has to be told they no longer are. Only the machine that made the
            // decision cleared its own copy; every other machine kept a player standing there with a parcel
            // that is now on a shelf - hands full forever, unable to pick anything up again.
            ReleaseFormerCarrier(placement);
            _appliedPlacement = placement;
            _placementPending = false;

            // A parcel's transform is only worth syncing while it is falling. Held, it hangs off a hand that
            // is already replicated; parked, it is derived from a surface and a cell that are already
            // replicated. Syncing it anyway is not just wasted traffic - it actively fights the parenting,
            // and it would drag a predicted pickup back onto the floor until the host confirmed it.
            if (_networkTransform != null)
            {
                // FishNet drives interpolation from TimeManager even on a disabled component.
                bool loose = placement.State == ParcelState.Loose;
                _networkTransform.SetSynchronizePosition(loose);
                _networkTransform.SetSynchronizeRotation(loose);
            }

            switch (placement.State)
            {
                case ParcelState.Held:
                    NetworkPlayer carrier = NetworkPlayer.Find(placement.CarrierId);
                    if (carrier == null || carrier.Carrier == null || carrier.Carrier.Hand == null)
                    {
                        _placementPending = true;
                        return;
                    }

                    carrier.Carrier.SetCarried(this);
                    SetHeld(carrier.Carrier.Hand);
                    CoopTrace.Log(this, "pickup", predicted ? "predicted" : "attached", placement.CarrierId);
                    break;

                case ParcelState.WithCustomer:
                    Customer customer = Customer.Find(placement.CarrierId);
                    if (customer == null)
                    {
                        _placementPending = true;
                        return;
                    }
                    SetHeld(customer.transform);
                    State = ParcelState.WithCustomer;
                    transform.localPosition = new Vector3(0f, 0.96f, 0.25f + Dimensions.z * 0.5f);
                    break;
                case ParcelState.Parked:
                    StorageSurface surface = SurfaceRegistry.Resolve(placement.SurfaceKind, placement.SurfaceId);
                    if (surface == null)
                    {
                        // Usually a pallet whose record has not arrived yet. Kept and retried rather than
                        // dropped: the surface is on its way, and a warning per box would only say the
                        // network delivered two streams in the order networks deliver things.
                        _placementPending = true;
                        return;
                    }

                    surface.Place(
                        this, new Vector2Int(placement.CellX, placement.CellY), placement.Orientation);
                    break;

                default:
                    SetLoose(Vector3.zero);
                    break;
            }
        }

        /// <summary>
        /// Called on the server only, before the object is spawned, with everything this box is. The
        /// values ride the spawn message, so a client never sees a parcel it cannot describe.
        /// </summary>
        public void ServerInitialize(ParcelSpec spec, short recipient)
        {
            _shape.Value = (byte)spec.Shape;
            _storage.Value = (byte)spec.Storage;
            _fragile.Value = spec.Fragile;
            _heavy.Value = spec.Heavy;
            _outbound.Value = spec.Outbound;
            _recipient.Value = recipient;
            Build();
        }

        /// <summary>Host only: a completed scanner sweep permanently reveals the recipient.</summary>
        public void ServerPrintName(byte face)
        {
            if (!IsServerStarted || _namePrinted.Value || face > 5)
            {
                return;
            }

            _nameFace.Value = face;
            _namePrinted.Value = true;
        }

        internal void ServerFinishScan()
        {
            if (IsServerStarted)
            {
                _scannerFinished.Value = true;
            }
        }

        /// <summary>
        /// Host only: the client has had it open. Not damage (§02) - it is the ordinary outcome of a
        /// fitting, and the only thing it forbids is handing the same box to somebody else.
        /// </summary>
        internal void ServerOpen()
        {
            if (IsServerStarted && !Opened)
            {
                _flags.Value = (byte)(Flags | ParcelFlags.Opened);
                Repaint();
            }
        }

        /// <summary>Host only: flags this box for the evening vehicle. There is no way back off the list.</summary>
        internal void ServerSetOutbound()
        {
            if (IsServerStarted)
            {
                _outbound.Value = true;
            }
        }

        /// <summary>
        /// Host only: add wetness without discarding an existing dent or opened lid.
        /// </summary>
        internal void ServerWet()
        {
            if (!IsServerStarted || Wet)
            {
                return;
            }

            _flags.Value = (byte)(Flags | ParcelFlags.Wet);
            Repaint();

            // Deliberately nothing else: a box that spoils on a shelf stays on the shelf, load and all
            // (GDD v2.1 §03). The shelf refuses a spoiled box being *put* there; it does not push one off.
        }

        internal void ServerCrush()
        {
            if (IsServerStarted && !Crushed)
            {
                _flags.Value = (byte)(Flags | ParcelFlags.Crushed);
                Repaint();
            }
        }

        /// <summary>Host only: a packing kit clears both damage flags but cannot undo opening.</summary>
        internal void ServerRestore()
        {
            if (IsServerStarted && IsSpoiled)
            {
                _flags.Value = (byte)(Flags & ~(ParcelFlags.Wet | ParcelFlags.Crushed));

                // New packaging: the old marks and smudges go with the old cardboard, and the real
                // properties of what is inside do not (§02.1).
                _prints.Clear();
                Repaint();
            }
        }

        /// <summary>
        /// Puts a mark on a face. The host decides, as it does for everything about a box, but there is
        /// nothing here to cheat at: a mark costs nothing, means nothing to the game, and can be wiped.
        /// What is checked is only that it is physically a thing somebody could have done.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestStamp(
            byte slot, byte revision, Vector3 rayOrigin, Vector3 rayDirection, NetworkConnection sender = null)
        {
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            GameSession session = GameSession.Instance;
            if (balance == null || session == null || slot != session.StampSlot
                || !session.HasStampRevision(slot, revision)
                || !TryServerMark(sender, balance, ToolKind.Stamp, rayOrigin, rayDirection, out StampPrint mark))
            {
                return;
            }

            if (_prints.Count >= Mathf.Clamp(balance.stampPrintsPerParcel, 1, StampPrint.TechnicalLimit))
            {
                Refuse(sender, "Достигнут технический предел оттисков на коробке");
                return;
            }

            mark.Slot = slot;
            mark.Revision = revision;
            _prints.Add(mark);
        }

        /// <summary>
        /// Rubs the nearest mark off a face and leaves a smudge where it was (§02.1). A smudge can be
        /// rubbed at too, and simply does not go: only a full repack takes the cardboard back.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestWipe(Vector3 rayOrigin, Vector3 rayDirection, NetworkConnection sender = null)
        {
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            if (balance == null
                || !TryServerMark(sender, balance, ToolKind.Rag, rayOrigin, rayDirection, out StampPrint aimed))
            {
                return;
            }

            float reach = Mathf.Min(Dimensions.x, Mathf.Min(Dimensions.y, Dimensions.z))
                          * balance.stampPrintSize * balance.stampPrintScale
                          * Mathf.Max(0.1f, balance.stampWipeRadius);

            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _prints.Count; i++)
            {
                if (_prints[i].IsSmudge)
                {
                    continue;
                }

                float distance = _prints[i].DistanceTo(aimed, Dimensions);
                if (distance < bestDistance && distance <= reach)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            if (best < 0)
            {
                return;
            }

            StampPrint wiped = _prints[best];
            wiped.Slot = StampPrint.Smudge;
            wiped.Revision = 0;
            _prints[best] = wiped;
        }

        /// <summary>
        /// The client supplies an eye ray, never a trusted surface point. The host checks its origin
        /// against the player's standing/crouching eye range, then resolves the first solid itself.
        /// </summary>
        private bool TryServerMark(NetworkConnection sender, BalanceConfig balance, ToolKind tool,
            Vector3 origin, Vector3 direction, out StampPrint mark)
        {
            mark = default;
            NetworkPlayer player = sender != null ? NetworkPlayer.Find(sender.ClientId) : null;
            GameSession session = GameSession.Instance;
            if (player == null || session == null || session.HolderOf(tool) != sender.ClientId
                || State == ParcelState.Held || !StampPrint.IsFinite(origin) || !StampPrint.IsFinite(direction)
                || direction.sqrMagnitude < 0.99f || direction.sqrMagnitude > 1.01f)
            {
                return false;
            }

            // Movement snapshots and requests can arrive on adjacent ticks. This tolerance covers that
            // gap without allowing the eye to be moved to the far side of a parcel or a wall.
            const float eyeTolerance = 0.35f;
            Vector3 eye = player.transform.InverseTransformPoint(origin);
            if (new Vector2(eye.x, eye.z).sqrMagnitude > eyeTolerance * eyeTolerance
                || eye.y < Mathf.Min(balance.crouchEyeHeight, balance.playerEyeHeight) - eyeTolerance
                || eye.y > Mathf.Max(balance.crouchEyeHeight, balance.playerEyeHeight) + eyeTolerance)
            {
                return false;
            }

            Vector3 head = player.transform.TransformPoint(new Vector3(0f, eye.y, 0f));
            Vector3 eyeGap = origin - head;
            if (eyeGap.sqrMagnitude > 0.000001f && Physics.Raycast(head, eyeGap.normalized, eyeGap.magnitude,
                    ~HeldItemView.Mask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            if (!Physics.Raycast(origin, direction, out RaycastHit hit, balance.interactReach,
                    ~HeldItemView.Mask, QueryTriggerInteraction.Ignore)
                || hit.collider.GetComponentInParent<Parcel>() != this)
            {
                return false;
            }

            Vector3 point = transform.InverseTransformPoint(hit.point);
            Vector3 normal = transform.localToWorldMatrix.transpose.MultiplyVector(hit.normal);
            return StampPrint.FromLocalHit(point, normal, Dimensions, out mark);
        }

        private void OnPrintsChanged(
            SyncListOperation operation, int index, StampPrint previous, StampPrint next, bool asServer)
        {
            // Rebuild at most once per frame, even when the host receives several marking requests together.
            if (operation == SyncListOperation.Complete || asServer)
            {
                GetComponent<ParcelView>()?.InvalidatePrints();
            }
        }

        private void OnFlagsChanged(byte previous, byte next, bool asServer)
        {
            if (!asServer)
            {
                Repaint();
            }
        }

        private void Repaint()
        {
            var view = GetComponent<ParcelView>();
            if (view != null)
            {
                view.ApplyFlags(Flags);
            }
        }

        /// <summary>
        /// Turns the sync vars into an actual box. Runs once per machine; the guard matters because the
        /// host is both server and client, and because values can arrive with the spawn or just after.
        /// </summary>
        private void Build()
        {
            if (_built)
            {
                return;
            }

            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (registry == null || registry.Balance == null || registry.Greybox == null)
            {
                Debug.LogError("[BOXCO] Parcel cannot build itself without the configs loaded.", this);
                return;
            }

            _built = true;

            BalanceConfig balance = registry.Balance;
            Footprint = balance.GetParcelFootprint(Shape);
            Dimensions = balance.GetParcelDimensions(Shape);
            SizeClass = balance.GetSizeClass(Shape);

            // Weight is not size (§02.1): every box weighs the same until the heavy property lands with
            // the scales. What it changes is how far a thrown box goes, never how it is carried.
            _body.mass = balance.GetParcelMass(Heavy);
            _tiltBreakDegrees = balance.stackTiltBreakDegrees;
            _impactBreakImpulse = balance.stackImpactBreakImpulse;
            _floorStackMaxCells = balance.floorStackMaxCells;

            gameObject.name = $"Parcel_{Recipient}";

            if (_collider is BoxCollider box)
            {
                box.size = Dimensions;
            }

            // The look is entirely the view's business, under its own VisualRoot: this class owns the
            // collider, the surfaces and the physics, and never a mesh.
            var view = GetComponent<ParcelView>();
            if (view != null)
            {
                view.Build(this, registry);
            }

            // The top face becomes a grid of its own, anchored at the corner where cell (0,0) starts. It
            // stays in the box's own frame: a box is not square, so its grid only fits it one way round,
            // and whatever stands on it turns with it - a tower keeps its shape however it is put down.
            var anchor = new GameObject("Top").transform;
            anchor.SetParent(transform, false);
            anchor.localPosition = new Vector3(-Dimensions.x * 0.5f, Dimensions.y * 0.5f, -Dimensions.z * 0.5f);
            anchor.localRotation = Quaternion.identity;

            _top = anchor.gameObject.AddComponent<StorageSurface>();
            _top.Configure(new Vector2Int(Footprint.x, Footprint.z), 0, balance.cellSize, "посылка", this);

            // A parcel starts life on the floor, where the limit is how high a stack may get rather than
            // what fits under a shelf.
            RefreshHeadroom(_floorStackMaxCells);
        }

        // ---------------------------------------------------------------------------------------------
        // Requests and decisions.
        //
        // A client asks; the host decides. The validation the host runs is the very same Can* method the
        // client used to draw its prompt, so the two can never drift into disagreeing about the rules - the
        // client is simply predicting an answer it does not get to give.
        // ---------------------------------------------------------------------------------------------

        /// <summary>
        /// Whether this box may be taken right now, and if not, why not - the same words on the prompt,
        /// in the prediction and in the host's refusal.
        ///
        /// The pallet rule lives here: a layer is only reachable once every layer above it is empty, and
        /// nothing enforces it but this check, on every machine alike.
        /// </summary>
        public bool CanBeTaken(out string reason)
        {
            if (State == ParcelState.Held || State == ParcelState.WithCustomer)
            {
                reason = "Уже у кого-то в руках";
                return false;
            }

            if (Surface != null && Surface.GetComponentInParent<Scanner>() != null && !ScannerFinished)
            {
                reason = "Сканер ещё работает";
                return false;
            }

            PalletLayer layer = PalletLayer;
            if (layer != null && layer.IsSealed)
            {
                reason = "Сначала разрезать плёнку";
                return false;
            }

            reason = null;
            return true;
        }

        /// <summary>
        /// Shows the answer the client expects before the host has given it. Nothing tactile may wait for a
        /// round trip - a hundred milliseconds on every one of several hundred pickups per shift is the
        /// difference between a game about speed and a game about lag. If the host disagrees, it says so and
        /// the parcel snaps back; that costs the loser of a race a visible jolt, which is honest and rare.
        /// </summary>
        public void PredictPlacement(ParcelPlacement placement)
        {
            // The host is not predicting anything: its request executes immediately and for real.
            if (IsServerStarted)
            {
                return;
            }

            ApplyPlacement(placement, predicted: true);
        }

        /// <summary>Puts this client back on the authoritative state after a refused request.</summary>
        [TargetRpc]
        private void TargetRefuse(NetworkConnection connection, string reason)
        {
            CoopTrace.Log(this, "parcel", "refusal-received", ClientManager.Connection.ClientId, reason);
            ApplyPlacement(_placement.Value);
            NetworkPlayer.LocalNotice(reason);
        }

        /// <summary>
        /// The host said no to a placement. The box goes back into the hands as for any refusal, but there
        /// are no words: the owner gets the ghost's shake and the dull sound, the same as when their own
        /// check turned the click down (§10).
        /// </summary>
        [TargetRpc]
        private void TargetPlacementRefused(NetworkConnection connection)
        {
            ApplyPlacement(_placement.Value);
            PlayerInteractor.NotifyPlacementRefused();
        }

        private void RefusePlacement(NetworkConnection sender)
        {
            if (sender != null)
            {
                TargetPlacementRefused(sender);
            }
        }

        private void Refuse(NetworkConnection sender, string reason)
        {
            if (sender != null)
            {
                TargetRefuse(sender, reason);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestPickUp(NetworkConnection sender = null)
        {
            NetworkPlayer player = NetworkPlayer.SenderFor(this, sender);
            if (player == null || player.Carrier == null || player.Carrier.IsCarrying
                || GameSession.Instance == null || !GameSession.Instance.HandsFree(sender.ClientId))
            {
                CoopTrace.Log(this, "pickup", "rejected", sender?.ClientId ?? -1,
                    player == null ? "sender-not-ready" : "hands-unavailable");
                Refuse(sender, "Кто-то успел раньше");
                return;
            }

            if (!CanBeTaken(out string reason))
            {
                CoopTrace.Log(this, "pickup", "rejected", sender.ClientId, reason);
                Refuse(sender, reason);
                return;
            }

            CoopTrace.Log(this, "pickup", "accepted", sender.ClientId);
            LastHandledBy = sender.ClientId;
            ServerApply(ParcelPlacement.HeldBy(sender.ClientId));
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestPlace(
            SurfaceKind kind, int surfaceId, int cellX, int cellY, byte orientation,
            NetworkConnection sender = null)
        {
            NetworkPlayer player = sender != null ? NetworkPlayer.Find(sender.ClientId) : null;
            StorageSurface surface = SurfaceRegistry.Resolve(kind, surfaceId);
            var cell = new Vector2Int(cellX, cellY);

            if (player == null || player.Carrier == null || player.Carrier.Carried != this || surface == null)
            {
                RefusePlacement(sender);
                return;
            }

            // Bounded before it is used: the turn decides which cells the box takes, so it is checked
            // with the very turn it will be parked at - the one the client chose and predicted.
            byte turn = orientation < ParcelOrientation.Count ? orientation : (byte)0;
            if (!surface.CanPlace(this, cell, turn))
            {
                RefusePlacement(sender);
                return;
            }

            // The cells are claimed by applying the placement, not here. Claiming them twice used to be
            // harmless and is now simply redundant.
            player.Carrier.SetCarried(null);
            LastHandledBy = sender.ClientId;
            ServerApply(new ParcelPlacement
            {
                State = ParcelState.Parked,
                CarrierId = -1,
                SurfaceKind = kind,
                SurfaceId = surfaceId,
                CellX = cell.x,
                CellY = cell.y,
                Orientation = turn
            });
            OfferRecipient = GameSession.Instance?.CollectorAt(surface);
            if (OfferRecipient != null) OfferAuthor = sender.ClientId;
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestRelease(Vector3 impulse, bool breakStack, Vector3 facing,
            NetworkConnection sender = null)
        {
            NetworkPlayer player = sender != null ? NetworkPlayer.Find(sender.ClientId) : null;
            if (player == null || player.Carrier == null || player.Carrier.Carried != this)
            {
                Refuse(sender, "Ты это не держишь");
                return;
            }

            player.Carrier.SetCarried(null);
            LastHandledBy = sender.ClientId;

            // Before the tower comes apart, so every box of a thrown one starts from the clear spot too.
            MoveClearOf(player, facing);

            // A thrown tower comes apart in the air; a tower let go of stays together as it falls.
            if (breakStack)
            {
                BreakStack();
            }

            // Fragile means one thing and one thing only: do not throw this. A release carries no impulse,
            // so letting go of one is safe; a throw always does, and there is no dice roll here (GDD v2:
            // no randomness that penalises).
            if (impulse != Vector3.zero && Fragile && !Crushed)
            {
                GameSession.Instance?.ServerReportDamage(this, DamageCause.Thrown, sender.ClientId);
                ServerCrush();
            }

            ServerRelease(impulse);
        }

        /// <summary>
        /// C202: where a box leaving the hands starts. The held view draws it wherever it fits the screen, and
        /// on the host's own player that can be low, far or inside a wall, so it is not used: the whole stack
        /// goes in front of the player at chest height and is pulled back toward them until it touches
        /// nothing, with its bottom above whatever floor is under it. The pose is upright already
        /// (<see cref="ParcelCarrier.SetCarried"/>); only the position changes.
        /// </summary>
        internal void MoveClearOf(NetworkPlayer player, Vector3 facing)
        {
            DepotGreyboxConfig config = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Greybox
                : null;
            if (config == null || !HeldItemView.MeasureBounds(transform, out Bounds local))
            {
                return;
            }

            // Only the owner's view knows where they are looking; it can only choose a direction, never a place.
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.0001f)
            {
                facing = player.transform.forward;
                facing.y = 0f;
            }

            facing.Normalize();

            // A predicted release has already made the stack solid again, and it must not stand in its own way.
            SetStackCollidersEnabled(false);
            Quaternion rotation = transform.rotation;
            Vector3 extents = Vector3.Scale(local.extents, transform.lossyScale);
            float clearance = config.releaseClearance;
            Vector3 half = extents + Vector3.one * clearance;
            Vector3 feet = player.transform.position;
            int mask = Physics.DefaultRaycastLayers & ~HeldItemView.Mask;

            const float step = 0.05f;
            float reach = Mathf.Max(0f, config.releaseReach);
            Vector3 centre = feet + Vector3.up * config.releaseHeight;
            for (float distance = reach; ; distance = Mathf.Max(0f, distance - step))
            {
                centre = feet + facing * distance + Vector3.up * config.releaseHeight;

                // A tall tower would start with its bottom in the floor: lift it onto whatever is under it.
                Vector3 above = centre + Vector3.up * extents.y;
                if (Physics.Raycast(above, Vector3.down, out RaycastHit floor, extents.y * 2f + config.releaseHeight,
                        mask, QueryTriggerInteraction.Ignore))
                {
                    centre.y = Mathf.Max(centre.y, floor.point.y + extents.y + clearance);
                }

                if (distance <= 0f || IsClear(centre, half, rotation, mask, player))
                {
                    break;
                }
            }

            transform.position = centre - rotation * Vector3.Scale(local.center, transform.lossyScale);
            SetStackCollidersEnabled(State != ParcelState.Held);
            Physics.SyncTransforms();
        }

        private static readonly Collider[] ClearBuffer = new Collider[16];

        /// <summary>Nothing but the releasing player in the box's way. The held stack's colliders are off.</summary>
        private static bool IsClear(Vector3 centre, Vector3 half, Quaternion rotation, int mask, NetworkPlayer player)
        {
            int count = Physics.OverlapBoxNonAlloc(centre, half, ClearBuffer, rotation, mask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (ClearBuffer[i].GetComponentInParent<NetworkPlayer>() != player)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Server side release, also used when a stack is knocked apart.</summary>
        internal void ServerRelease(Vector3 impulse)
        {
            ServerApply(ParcelPlacement.Loose);
            if (_networkTransform != null)
            {
                // The first free pose is in world space again; refresh every axis for observers.
                _networkTransform.ForceSend();
                _networkTransform.Teleport();
            }

            if (impulse != Vector3.zero)
            {
                _body.linearVelocity = Vector3.zero;
                _body.AddForce(impulse, ForceMode.VelocityChange);
            }
        }

        /// <summary>
        /// Puts a parcel on a surface with no player behind it - a pallet manifest, or cargo the depot is
        /// seeded with. It skips the checks the request path runs because there is nobody to refuse: this is
        /// the host arranging its own world, not answering a client.
        /// </summary>
        internal void ServerPark(StorageSurface surface, Vector2Int origin, byte orientation = 0)
        {
            if (!IsServerStarted || !SurfaceRegistry.Describe(surface, out SurfaceKind kind, out int surfaceId))
            {
                return;
            }

            ServerApply(new ParcelPlacement
            {
                State = ParcelState.Parked,
                CarrierId = -1,
                SurfaceKind = kind,
                SurfaceId = surfaceId,
                CellX = origin.x,
                CellY = origin.y,
                Orientation = orientation < ParcelOrientation.Count ? orientation : (byte)0
            });
        }

        private void ServerApply(ParcelPlacement placement)
        {
            ClearOffer();
            _placement.Value = placement;
            ApplyPlacement(placement);
            // A scan belongs to one placement. Pickup and replacement can arrive in a single
            // network tick, before the scanner's next visual update observes the empty belt.
            bool scanning = placement.State == ParcelState.Parked && Surface != null
                && Surface.GetComponentInParent<Scanner>() != null;
            _scannerFinished.Value = false;
            _scannerEntryTick.Value = scanning ? TimeManager.Tick + 1 : 0;
        }

        /// <summary>This parcel followed by everything stacked on it, base first.</summary>
        public void CollectStack(List<Parcel> into)
        {
            into.Add(this);
            if (_top == null)
            {
                return;
            }

            foreach (Parcel child in _top.Grid.Occupants)
            {
                child.CollectStack(into);
            }
        }

        internal void SetHeld(Transform hand)
        {
            LeaveSurface();
            State = ParcelState.Held;
            Orientation = 0;
            _body.isKinematic = true;

            // GDD rule: a carried item has no physics at all. The whole tower goes solid-free, not just the
            // box in hand, or the load on top would keep bumping into doorframes and into the carrier.
            SetStackCollidersEnabled(false);

            transform.SetParent(hand, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// Turns the box in whoever's hands it is in. Only the machine of the player holding it calls
        /// this - the turning is a local gesture, and what the depot agrees on is where it lands.
        /// </summary>
        internal void SetHandRotation(Quaternion rotation)
        {
            if (State == ParcelState.Held)
            {
                transform.localRotation = rotation;
            }
        }

        internal void SetLoose(Vector3 impulse)
        {
            LeaveSurface();
            State = ParcelState.Loose;
            Orientation = 0;

            transform.SetParent(null, true);

            // Physics runs in one place. On a client the box is kinematic and simply follows what the
            // network transform reports, or two simulations would fight over the same falling box.
            _body.isKinematic = !IsServerStarted;

            if (impulse != Vector3.zero)
            {
                // Read before the tower comes apart: afterwards this box has nothing on it.
                _scatterFrom = impulse;
            }

            // A stack set down keeps standing, so everything riding on it becomes solid again too.
            SetStackCollidersEnabled(true);

            // Back on the floor, so the tower is measured against the free standing limit again rather than
            // against whichever shelf it used to sit under.
            RefreshHeadroom(_floorStackMaxCells);
        }

        internal void SetParked(StorageSurface surface, Vector2Int origin, byte orientation)
        {
            LeaveSurface();
            State = ParcelState.Parked;
            Surface = surface;
            OriginCell = origin;

            // Set before anything is measured: the turn decides which cells the box covers, so the
            // position below and the cells the surface claims next both read it.
            Orientation = orientation < ParcelOrientation.Count ? orientation : (byte)0;

            _body.isKinematic = true;
            SetStackCollidersEnabled(true);

            transform.SetParent(surface.transform, false);
            transform.position = surface.GetPlacementPosition(this, origin, Orientation);

            // Lid up and square to the shelf, turned to the quarter the player left it at.
            transform.localRotation = ParcelOrientation.Get(Orientation);

            // A tower can move to a shelf with different clearance, so the whole thing is re-measured.
            RefreshHeadroom(surface.HeadroomCells);
        }

        /// <summary>
        /// Spills everything standing on this parcel. A tower only survives being set down gently and left
        /// alone; anything that shoves it - a thrown parcel, a running player, an uneven landing - takes it
        /// apart, which is both what a real stack does and what keeps the physics honest.
        /// </summary>
        public void BreakStack()
        {
            // Collapsing a tower changes where several parcels are, which is game state. Only the host may
            // decide it; everyone else finds out because each freed parcel replicates its new placement.
            if (!IsServerStarted || !HasStackedParcels)
            {
                return;
            }

            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;

            _stackBuffer.Clear();
            CollectStack(_stackBuffer);

            // Top down, so each parcel leaves its supporting surface before that surface is freed.
            for (int i = _stackBuffer.Count - 1; i >= 1; i--)
            {
                _stackBuffer[i].ServerRelease(ScatterFor(_stackBuffer[i], balance));
            }

            _scatterFrom = Vector3.zero;
        }

        /// <summary>
        /// What one box riding on a thrown stack leaves with (§10.1): a share of the throw, thrown
        /// sideways at random, and slower the heavier it is.
        ///
        /// Random, and deliberately so - GDD v2 forbids randomness that *penalises*, and this cannot:
        /// every fragile box in a thrown stack is already spoiled by the decision to throw it, so where
        /// the pieces land changes the mess and nothing else.
        /// </summary>
        private Vector3 ScatterFor(Parcel rider, BalanceConfig balance)
        {
            if (_scatterFrom == Vector3.zero || balance == null || rider == null)
            {
                return Vector3.zero;
            }

            Vector3 inherited = _scatterFrom * balance.stackThrowInherit;
            float spread = balance.stackThrowScatter;
            var sideways = new Vector3(
                Random.Range(-spread, spread), Random.Range(0f, spread * 0.5f), Random.Range(-spread, spread));

            float mass = Mathf.Max(0.01f, rider.Mass);
            return (inherited + sideways) * Mathf.Clamp(balance.parcelMass / mass, 0.25f, 1f);
        }

        private void Update()
        {
            // A spawn snapshot may name a hand or surface this client has not built yet.
            if (_placementPending && !IsServerStarted)
            {
                ApplyPlacement(_placement.Value);
                if (_placementPending)
                {
                    return;
                }
            }

            // Only a free standing tower can topple. Parked towers are held by a shelf, carried ones by a
            // player, and a parcel with nothing on top has nothing to lose. And only the host judges it,
            // since toppling is a decision about the world rather than a picture of it.
            if (!IsServerStarted || State != ParcelState.Loose || !HasStackedParcels)
            {
                return;
            }

            if (!IsUpright)
            {
                BreakStack();
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsServerStarted)
            {
                return;
            }

            Parcel root = StackRoot;
            if (root.State != ParcelState.Loose || !root.HasStackedParcels)
            {
                return;
            }

            // Landing on the floor must not undo a deliberate drop, so only a hit from another parcel counts.
            // Players knocking a stack over is handled by the player controller.
            var other = collision.collider.GetComponentInParent<Parcel>();
            if (other == null || other.StackRoot == root)
            {
                return;
            }

            if (collision.impulse.magnitude >= root._impactBreakImpulse)
            {
                root.BreakStack();
            }
        }

        /// <summary>Pushes the remaining free height down the tower after it has been put somewhere new.</summary>
        private void RefreshHeadroom(int availableForThisParcel)
        {
            if (_top == null)
            {
                return;
            }

            _top.SetHeadroom(availableForThisParcel - Footprint.y);
            foreach (Parcel child in _top.Grid.Occupants)
            {
                child.RefreshHeadroom(_top.HeadroomCells);
            }
        }

        private void SetStackCollidersEnabled(bool enabled)
        {
            _stackBuffer.Clear();
            CollectStack(_stackBuffer);
            foreach (Parcel parcel in _stackBuffer)
            {
                // Switched off and on again rather than straight on. Unity forgets a collider's ignore pairs
                // when it is disabled, and that is the only way to forget them - a parcel that has just left
                // one tower for another must not still be phasing through its old neighbours.
                parcel._collider.enabled = false;
                parcel._collider.enabled = enabled;
            }

            if (enabled)
            {
                StackRoot.ApplyStackCollisionIgnores();
            }
        }

        /// <summary>
        /// Stops a tower from fighting itself.
        ///
        /// A parcel standing on another one stays kinematic while the parcel underneath falls, and a
        /// kinematic body has infinite mass: any contact between the two is resolved by moving the lower one,
        /// and the direction available is down. The floor then pushes it back out at depenetration speed. On
        /// screen that reads as the bottom box dipping a corner through the ground and firing upwards, taking
        /// the stack apart - which is exactly what it is.
        ///
        /// Ignoring the pairs also means a tower no longer reports collisions with itself, so the impact that
        /// breaks a stack can only ever come from outside it.
        /// </summary>
        private void ApplyStackCollisionIgnores()
        {
            _stackBuffer.Clear();
            CollectStack(_stackBuffer);

            for (int i = 0; i < _stackBuffer.Count; i++)
            {
                for (int j = i + 1; j < _stackBuffer.Count; j++)
                {
                    Collider above = _stackBuffer[i]._collider;
                    Collider below = _stackBuffer[j]._collider;
                    if (above != null && below != null && above.enabled && below.enabled)
                    {
                        Physics.IgnoreCollision(above, below, true);
                    }
                }
            }
        }

        private void LeaveSurface()
        {
            if (Surface == null)
            {
                return;
            }

            StorageSurface previous = Surface;
            Surface = null;
            previous.Remove(this);
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            if (interactor.Carrier.IsCarrying)
            {
                prompt = null;
                return false;
            }

            switch (interactor.HeldTool)
            {
                case ToolKind.Stamp:
                    prompt = "[ЛКМ] Печать     Колёсико — выбрать рисунок";
                    return true;

                case ToolKind.Rag:
                    prompt = "[ЛКМ] Стереть печать";
                    return true;

                case not null:
                    prompt = "Руки заняты инструментом";
                    return true;
            }

            if (interactor.HandsBusy)
            {
                prompt = "Руки заняты";
                return true;
            }

            if (!CanBeTaken(out string reason))
            {
                prompt = reason;
                return true;
            }

            int stacked = StackedCount;
            prompt = stacked > 0
                ? $"[ЛКМ] Взять — и {stacked} сверху"
                : "[ЛКМ] Взять";

            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            switch (interactor.HeldTool)
            {
                case ToolKind.Stamp:
                    MarkAt(interactor, wipe: false);
                    return;

                case ToolKind.Rag:
                    MarkAt(interactor, wipe: true);
                    return;

                case not null:
                    return;
            }

            if (interactor.HandsBusy)
            {
                return;
            }

            interactor.Carrier.RequestPickUp(this);
        }

        /// <summary>
        /// Turns where the player is pointing into a face and a spot on it, and asks the host to print
        /// or to rub out there.
        ///
        /// The point comes from the aim rather than from the box's middle, because §02.1 is specific:
        /// the mark lands where the crosshair is, it does not centre itself, and it does not appear on
        /// the other faces. Marking a box you cannot see the near side of is the player's problem.
        /// </summary>
        private void MarkAt(PlayerInteractor interactor, bool wipe)
        {
            Ray ray = interactor.MarkRay;
            if (wipe)
            {
                ServerRequestWipe(ray.origin, ray.direction);
                return;
            }

            byte slot = interactor.SelectedStampSlot;
            ServerRequestStamp(slot, Visual.StampSlots.LatestRevision(slot), ray.origin, ray.direction);
        }
    }
}
