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
        Parked = 2
    }

    /// <summary>
    /// Runtime state of one parcel, and the only place its physics mode is changed.
    ///
    /// There is one parcel prefab for every parcel type in the game. What a parcel *is* travels as a single
    /// integer - its index in the definition registry - and each client builds the box from that. This is the
    /// content engine meeting the network: adding a hundred parcel types adds no prefabs and no bytes.
    ///
    /// The object is built as an unscaled root with a scaled mesh child. Scaling the root would be simpler by
    /// one line and would then quietly resize the top surface, the collider and everything stacked on it,
    /// because children inherit scale.
    ///
    /// Stacking rides on the hierarchy locally, but that parenting is never what replicates: a parcel
    /// replicates the surface it stands on and the cell it starts at, and every client rebuilds the tower.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Parcel : NetworkBehaviour, IInteractable
    {
        private readonly SyncVar<int> _definitionIndex = new SyncVar<int>(-1);
        private readonly SyncVar<int> _pickupCode = new SyncVar<int>(0);

        /// <summary>
        /// Which defect this particular box has, or -1 for a sound one.
        ///
        /// State on the instance rather than on the type, because the whole mechanic is that a defect cannot
        /// be seen coming. A parcel type that is always broken is a label the player learns to read, and once
        /// they can read it there is nothing left to listen for.
        /// </summary>
        private readonly SyncVar<int> _defectIndex = new SyncVar<int>(-1);
        private readonly SyncVar<ParcelPlacement> _placement = new SyncVar<ParcelPlacement>(ParcelPlacement.Loose);
        private readonly List<Parcel> _stackBuffer = new List<Parcel>();

        private Rigidbody _body;
        private Collider _collider;
        private FishNet.Component.Transforming.NetworkTransform _networkTransform;
        private StorageSurface _top;
        private ParcelPlacement _appliedPlacement = ParcelPlacement.Loose;
        private bool _built;
        private ParcelAudio _audio;
        private DefectVisual _visual;
        private float _tiltBreakDegrees = 25f;
        private float _impactBreakImpulse = 2.5f;
        private int _floorStackMaxCells = 6;

        public ParcelDefinition Definition { get; private set; }
        public ParcelState State { get; private set; } = ParcelState.Loose;

        /// <summary>Size in cells: x wide, y tall, z deep. Always whole cells, by design.</summary>
        public Vector3Int Footprint { get; private set; }

        /// <summary>Ground plan in cells - what a surface has to have free to take this parcel.</summary>
        public Vector2Int FootprintXZ => new Vector2Int(Footprint.x, Footprint.z);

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
        /// Standing square enough to be built on. A box that came to rest on its side or against a wall has a
        /// top face pointing sideways, and anything placed on it would hang in the air.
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

        public string DisplayName => Definition != null ? Definition.Id : name;

        /// <summary>
        /// What a customer reads out at the window: the sector letter and a number, so a code says both which
        /// rack to walk to and which of the parcels on it is the right one.
        /// </summary>
        public string PickupCode
        {
            get
            {
                string letter = Definition != null && Definition.Destination != null
                    ? Definition.Destination.Letter
                    : "?";

                return $"{letter}-{_pickupCode.Value:00}";
            }
        }

        /// <summary>The number half of the code, for anything that has to quote it without holding the box.</summary>
        public int PickupCodeNumber => _pickupCode.Value;

        /// <summary>What is wrong with this box, or null. Never shown anywhere the player can read it.</summary>
        public DefectDefinition ActiveDefect
        {
            get
            {
                if (_defectIndex.Value < 0)
                {
                    return null;
                }

                DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
                return registry != null ? registry.GetDefect(_defectIndex.Value) : null;
            }
        }

        public bool IsDefective => _defectIndex.Value >= 0;

        /// <summary>
        /// Standing in the room meant for its own defect, itself or as part of a tower that is.
        ///
        /// Derived rather than stored: where a parcel is already replicates, and a second value saying the
        /// same thing is a second value that can disagree with the first.
        /// </summary>
        public bool IsContained
        {
            get
            {
                if (!IsDefective)
                {
                    return true;
                }

                StorageSurface surface = StackRoot.Surface;
                Isolator isolator = surface != null ? surface.GetComponent<Isolator>() : null;
                return isolator != null && isolator.DefectIndex == _defectIndex.Value;
            }
        }

        /// <summary>
        /// Host only: the last player to pick this parcel up or put it down. This is the whole attribution
        /// mechanism - a mistake at the window or in the truck belongs to whoever put the box there, and
        /// nothing else about a parcel remembers a person.
        /// </summary>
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
            _definitionIndex.OnChange += OnDefinitionIndexChanged;
            _defectIndex.OnChange += OnDefectIndexChanged;
            _placement.OnChange += OnPlacementChanged;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            SurfaceRegistry.RegisterParcel(ObjectId, this);
            Build(_definitionIndex.Value);

            // A late joiner sees a depot mid-shift, with parcels already in hands and on shelves.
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

            ApplyPlacement(next);
        }

        /// <summary>Rebuilds the local world from what the host says, without judging any of it.</summary>
        private void ApplyPlacement(ParcelPlacement placement)
        {
            // Whoever was holding this has to be told they no longer are. Only the machine that made the
            // decision cleared its own copy; every other machine kept a player standing there with a parcel
            // that is now on a shelf - hands full forever, unable to pick anything up again.
            ReleaseFormerCarrier(placement);
            _appliedPlacement = placement;

            // A parcel's transform is only worth syncing while it is falling. Held, it hangs off a hand that
            // is already replicated; parked, it is derived from a surface and a cell that are already
            // replicated. Syncing it anyway is not just wasted traffic - it actively fights the parenting,
            // and it would drag a predicted pickup back onto the floor until the host confirmed it.
            if (_networkTransform != null)
            {
                _networkTransform.enabled = placement.State == ParcelState.Loose;
            }

            switch (placement.State)
            {
                case ParcelState.Held:
                    NetworkPlayer carrier = NetworkPlayer.Find(placement.CarrierId);
                    if (carrier == null || carrier.Carrier == null)
                    {
                        return;
                    }

                    carrier.Carrier.SetCarried(this);
                    SetHeld(carrier.Carrier.Hand);
                    break;

                case ParcelState.Parked:
                    StorageSurface surface = SurfaceRegistry.Resolve(placement.SurfaceKind, placement.SurfaceId);
                    if (surface == null)
                    {
                        Debug.LogWarning(
                            $"[BOXCO] Parcel {DisplayName} is parked on a surface this machine cannot find " +
                            $"({placement.SurfaceKind} {placement.SurfaceId}).", this);
                        return;
                    }

                    surface.Place(this, new Vector2Int(placement.CellX, placement.CellY));
                    break;

                default:
                    SetLoose(Vector3.zero);
                    break;
            }

            // Wherever it ended up, that may have been in or out of an isolator.
            bool contained = IsContained;
            if (_audio != null)
            {
                _audio.SetMuted(contained);
            }

            if (_visual != null)
            {
                _visual.SetHidden(contained);
            }
        }

        /// <summary>
        /// Called on the server only, before the object is spawned. Takes the registry index rather than the
        /// definition because that index is what travels: the caller has to have resolved it anyway, and a
        /// parcel that spawned without one would be a box nobody can name.
        /// </summary>
        public void ServerInitialize(int definitionIndex, int pickupCode, int defectIndex, DefinitionRegistry registry)
        {
            _definitionIndex.Value = definitionIndex;
            _pickupCode.Value = pickupCode;
            _defectIndex.Value = defectIndex;
            Build(definitionIndex);
        }

        /// <summary>
        /// Host only: a night in the right pen and it is ordinary cargo again.
        ///
        /// This is what stops an isolator being a place things go to stay forever. Without it a contained
        /// parcel can never be delivered, never be shipped and never be thrown out, and the pens silently
        /// fill up over a long session until there is nowhere left to put the next one.
        /// </summary>
        internal void ServerClearDefect()
        {
            if (IsServerStarted)
            {
                _defectIndex.Value = -1;
                StopDefectPresentation();
            }
        }

        private void OnDefectIndexChanged(int previous, int next, bool asServer)
        {
            if (!asServer && next < 0)
            {
                StopDefectPresentation();
            }
        }

        /// <summary>
        /// Takes the noise and the haze off a parcel that is no longer broken. Destroying the components
        /// rather than switching them off, because there is no way back: a cured parcel cannot break again.
        /// </summary>
        private void StopDefectPresentation()
        {
            if (_audio != null)
            {
                Destroy(_audio);
                _audio = null;
            }

            if (_visual != null)
            {
                Destroy(_visual);
                _visual = null;
            }
        }

        private void OnDefinitionIndexChanged(int previous, int next, bool asServer)
        {
            if (!asServer)
            {
                Build(next);
            }
        }

        /// <summary>
        /// Turns an index into an actual box. Runs once per client; the guard matters because the host is
        /// both, and because the value can arrive either with the spawn or as a change afterwards.
        /// </summary>
        private void Build(int definitionIndex)
        {
            if (_built || definitionIndex < 0)
            {
                return;
            }

            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            ParcelDefinition definition = registry != null ? registry.GetParcel(definitionIndex) : null;
            if (definition == null)
            {
                Debug.LogError($"[BOXCO] Parcel spawned with unknown definition index {definitionIndex}.", this);
                return;
            }

            _built = true;
            Definition = definition;

            BalanceConfig balance = registry.Balance;
            Footprint = balance.GetParcelFootprint(definition.Size);
            Dimensions = balance.GetParcelDimensions(definition.Size);
            _tiltBreakDegrees = balance.stackTiltBreakDegrees;
            _impactBreakImpulse = balance.stackImpactBreakImpulse;
            _floorStackMaxCells = balance.floorStackMaxCells;

            gameObject.name = $"Parcel_{definition.Id}";

            if (_collider is BoxCollider box)
            {
                box.size = Dimensions;
            }

            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.name = "Mesh";
            Destroy(mesh.GetComponent<Collider>());
            mesh.transform.SetParent(transform, false);
            mesh.transform.localScale = Dimensions;

            var view = GetComponent<ParcelView>();
            if (view != null)
            {
                view.Apply(definition, mesh.GetComponent<MeshRenderer>());
            }

            // The top face becomes a grid of its own, anchored at the corner where cell (0,0) starts.
            var anchor = new GameObject("Top").transform;
            anchor.SetParent(transform, false);
            anchor.localPosition = new Vector3(-Dimensions.x * 0.5f, Dimensions.y * 0.5f, -Dimensions.z * 0.5f);
            anchor.localRotation = Quaternion.identity;

            _top = anchor.gameObject.AddComponent<StorageSurface>();
            _top.Configure(FootprintXZ, 0, balance.cellSize, DisplayName, this);

            // A parcel starts life on the floor, where the limit is how high a stack may get rather than what
            // fits under a shelf.
            RefreshHeadroom(_floorStackMaxCells);

            DefectDefinition defect = _defectIndex.Value >= 0 ? registry.GetDefect(_defectIndex.Value) : null;
            if (defect != null)
            {
                _audio = gameObject.AddComponent<ParcelAudio>();
                _audio.Play(defect, registry.Audio);

                _visual = gameObject.AddComponent<DefectVisual>();
                _visual.Play(defect, Dimensions, mesh.transform);
            }
        }

        // ---------------------------------------------------------------------------------------------
        // Requests and decisions.
        //
        // A client asks; the host decides. The validation the host runs is the very same Can* method the
        // client used to draw its prompt, so the two can never drift into disagreeing about the rules - the
        // client is simply predicting an answer it does not get to give.
        // ---------------------------------------------------------------------------------------------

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

            ApplyPlacement(placement);
        }

        /// <summary>Puts this client back on the authoritative state after a refused request.</summary>
        [TargetRpc]
        private void TargetRefuse(NetworkConnection connection, string reason)
        {
            ApplyPlacement(_placement.Value);
            NetworkPlayer.LocalNotice(reason);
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
            NetworkPlayer player = sender != null ? NetworkPlayer.Find(sender.ClientId) : null;
            if (player == null || player.Carrier == null || !player.Carrier.CanPickUp(this))
            {
                Refuse(sender, "Someone got there first");
                return;
            }

            player.Carrier.SetCarried(this);
            LastHandledBy = sender.ClientId;
            ServerApply(ParcelPlacement.HeldBy(sender.ClientId));
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestPlace(SurfaceKind kind, int surfaceId, int cellX, int cellY, NetworkConnection sender = null)
        {
            NetworkPlayer player = sender != null ? NetworkPlayer.Find(sender.ClientId) : null;
            StorageSurface surface = SurfaceRegistry.Resolve(kind, surfaceId);
            var cell = new Vector2Int(cellX, cellY);

            if (player == null || player.Carrier == null || player.Carrier.Carried != this)
            {
                Refuse(sender, "You are not holding that");
                return;
            }

            // Split rather than combined: a missing surface short circuits the call that would have produced
            // a reason, and there would be no reason to send.
            if (surface == null)
            {
                Refuse(sender, "That spot is gone");
                return;
            }

            if (!surface.CanPlace(this, cell, out string reason))
            {
                Refuse(sender, reason ?? "That spot is gone");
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
                CellY = cell.y
            });
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestRelease(Vector3 impulse, bool breakStack, NetworkConnection sender = null)
        {
            NetworkPlayer player = sender != null ? NetworkPlayer.Find(sender.ClientId) : null;
            if (player == null || player.Carrier == null || player.Carrier.Carried != this)
            {
                Refuse(sender, "You are not holding that");
                return;
            }

            player.Carrier.SetCarried(null);

            // A thrown tower comes apart in the air; a tower set down deliberately stays standing.
            if (breakStack)
            {
                BreakStack();
            }

            ServerRelease(impulse);
        }

        /// <summary>Server side release, also used when a stack is knocked apart.</summary>
        internal void ServerRelease(Vector3 impulse)
        {
            ServerApply(ParcelPlacement.Loose);

            if (impulse != Vector3.zero)
            {
                _body.linearVelocity = Vector3.zero;
                _body.AddForce(impulse, ForceMode.VelocityChange);
            }
        }

        /// <summary>
        /// Puts a parcel on a surface with no player behind it - a truck manifest, or cargo the depot is
        /// seeded with. It skips the checks the request path runs because there is nobody to refuse: this is
        /// the host arranging its own world, not answering a client.
        /// </summary>
        internal void ServerPark(StorageSurface surface, Vector2Int origin)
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
                CellY = origin.y
            });
        }

        private void ServerApply(ParcelPlacement placement)
        {
            _placement.Value = placement;
            ApplyPlacement(placement);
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
            _body.isKinematic = true;

            // GDD rule: a carried item has no physics at all. The whole tower goes solid-free, not just the
            // box in hand, or the load on top would keep bumping into doorframes and into the carrier.
            SetStackCollidersEnabled(false);

            transform.SetParent(hand, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        internal void SetLoose(Vector3 impulse)
        {
            LeaveSurface();
            State = ParcelState.Loose;

            transform.SetParent(null, true);

            // Physics runs in one place. On a client the box is kinematic and simply follows what the
            // network transform reports, or two simulations would fight over the same falling box.
            _body.isKinematic = !IsServerStarted;

            // A stack set down keeps standing, so everything riding on it becomes solid again too.
            SetStackCollidersEnabled(true);

            // Back on the floor, so the tower is measured against the free standing limit again rather than
            // against whichever shelf it used to sit under.
            RefreshHeadroom(_floorStackMaxCells);

        }

        internal void SetParked(StorageSurface surface, Vector2Int origin)
        {
            LeaveSurface();
            State = ParcelState.Parked;
            Surface = surface;
            OriginCell = origin;

            _body.isKinematic = true;
            SetStackCollidersEnabled(true);

            transform.SetParent(surface.transform, false);
            transform.position = surface.GetPlacementPosition(this, origin);
            transform.rotation = surface.transform.rotation;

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

            _stackBuffer.Clear();
            CollectStack(_stackBuffer);

            // Top down, so each parcel leaves its supporting surface before that surface is freed.
            for (int i = _stackBuffer.Count - 1; i >= 1; i--)
            {
                _stackBuffer[i].ServerRelease(Vector3.zero);
            }
        }

        private void Update()
        {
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

            int stacked = StackedCount;
            prompt = stacked > 0
                ? $"[LMB] Pick up {DisplayName} and {stacked} on top"
                : $"[LMB] Pick up {DisplayName}";

            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            interactor.Carrier.RequestPickUp(this);
        }
    }
}
