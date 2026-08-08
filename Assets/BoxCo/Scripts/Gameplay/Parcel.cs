using System.Collections.Generic;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>Where a parcel is right now. The host owns this value from milestone M2 onwards.</summary>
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
    /// The object is built as an unscaled root with a scaled mesh child. Scaling the root would be simpler
    /// by one line and would then quietly resize the top surface, the collider and everything stacked on it,
    /// because children inherit scale.
    ///
    /// Stacking rides on the hierarchy rather than on bookkeeping: parcels standing on this one are children
    /// of its top anchor, so lifting this parcel lifts the whole tower with no extra code. Only the base
    /// changes state - the parcels above stay parked, on a surface that happens to be moving.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Parcel : MonoBehaviour, IInteractable
    {
        private readonly List<Parcel> _stackBuffer = new List<Parcel>();

        private Rigidbody _body;
        private Collider _collider;
        private StorageSurface _top;
        private float _tiltBreakDegrees;
        private float _impactBreakImpulse;
        private int _floorStackMaxCells;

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
        /// Standing square enough to be built on. A box that came to rest on its side or against a wall has
        /// a top face pointing sideways, and anything placed on it would hang in the air.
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

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _collider = GetComponent<Collider>();
        }

        public void Initialize(ParcelDefinition definition, BalanceConfig balance)
        {
            Definition = definition;
            Footprint = balance.GetParcelFootprint(definition.Size);
            Dimensions = balance.GetParcelDimensions(definition.Size);
            _tiltBreakDegrees = balance.stackTiltBreakDegrees;
            _impactBreakImpulse = balance.stackImpactBreakImpulse;
            _floorStackMaxCells = balance.floorStackMaxCells;

            // The top face becomes a grid of its own, anchored at the corner where cell (0,0) starts.
            var anchor = new GameObject("Top").transform;
            anchor.SetParent(transform, false);
            anchor.localPosition = new Vector3(-Dimensions.x * 0.5f, Dimensions.y * 0.5f, -Dimensions.z * 0.5f);
            anchor.localRotation = Quaternion.identity;

            _top = anchor.gameObject.AddComponent<StorageSurface>();
            _top.Configure(FootprintXZ, 0, balance.cellSize, DisplayName, this);

            // A parcel starts life on the floor, where the limit is how high a stack may get rather than
            // what fits under a shelf.
            RefreshHeadroom(_floorStackMaxCells);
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
            _body.isKinematic = false;

            // A stack set down keeps standing, so everything riding on it becomes solid again too.
            SetStackCollidersEnabled(true);

            // Back on the floor, so the tower is measured against the free standing limit again rather than
            // against whichever shelf it used to sit under.
            RefreshHeadroom(_floorStackMaxCells);

            if (impulse != Vector3.zero)
            {
                _body.linearVelocity = Vector3.zero;
                _body.AddForce(impulse, ForceMode.VelocityChange);
            }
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
            if (!HasStackedParcels)
            {
                return;
            }

            _stackBuffer.Clear();
            CollectStack(_stackBuffer);

            // Top down, so each parcel leaves its supporting surface before that surface is freed.
            for (int i = _stackBuffer.Count - 1; i >= 1; i--)
            {
                _stackBuffer[i].SetLoose(Vector3.zero);
            }
        }

        private void Update()
        {
            // Only a free standing tower can topple. Parked towers are held by a shelf, carried ones by a
            // player, and a parcel with nothing on top has nothing to lose.
            if (State != ParcelState.Loose || !HasStackedParcels)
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
            Parcel root = StackRoot;
            if (root.State != ParcelState.Loose || !root.HasStackedParcels)
            {
                return;
            }

            // Landing on the floor must not undo a deliberate drop, so only a hit from another parcel
            // counts. Players knocking a stack over is handled by the player controller.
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
                parcel._collider.enabled = enabled;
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
                ? $"[E] Pick up {DisplayName} and {stacked} on top"
                : $"[E] Pick up {DisplayName}";

            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            interactor.Carrier.RequestPickUp(this);
        }
    }
}
