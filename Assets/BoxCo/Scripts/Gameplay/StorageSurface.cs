using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// A rectangular surface parcels can be placed on, divided into cells. A shelf is one; so is the top
    /// face of every parked parcel, which is what makes stacking work without a second system.
    ///
    /// The transform sits at the corner of cell (0,0), on the surface plane. It must stay unscaled: parcels
    /// are parented to it, and a scaled surface would resize whatever is standing on it.
    ///
    /// A parcel stacked here rests on this one surface entirely - a box never bridges two boxes below it.
    /// That keeps support a single reference rather than a search, and keeps the rule easy to see from the
    /// player's side: it fits on that box, or it does not (GDD §10). Several smaller boxes may share one
    /// top, each inside it.
    ///
    /// Every check takes the quarter turn the box would stand at, because boxes are not square: which
    /// cells a box needs depends on which way round it goes down.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StorageSurface : MonoBehaviour, IInteractable
    {
        // Shared scratch buffer for the physical check: called for one surface per frame, main thread only,
        // and never held past the end of the call.
        private static readonly Collider[] OverlapBuffer = new Collider[16];

        [SerializeField] private Vector2Int cells = new Vector2Int(8, 3);
        [SerializeField] private int headroomCells = 3;
        [SerializeField] private float cellSize = 0.3f;
        [SerializeField] private string displayName = "shelf";

        private CellGrid _grid;
        private string _placementLockedReason;

        /// <summary>Parcel this surface belongs to, or null for a shelf.</summary>
        public Parcel Owner { get; private set; }

        /// <summary>
        /// Only cargo flagged outbound may be placed here - the truck bed. The flag replicates with the
        /// parcel, so the prediction and the host read the same answer.
        /// </summary>
        public bool OutboundOnly { get; set; }

        /// <summary>
        /// Whole cargo only - a shelf, the fridge, the vehicle.
        ///
        /// This is the GDD's "полка = защита" as one flag: a shelf is where nothing comes to harm, and
        /// the price of that is that it will not hold anything already harmed. Broken boxes live on the
        /// floor, where they are in the way, which is exactly the pressure they are meant to be.
        /// </summary>
        public bool IntactOnly { get; set; }

        /// <summary>Cold cargo left here overnight keeps. Anywhere else it goes off.</summary>
        public bool KeepsCold { get; set; }

        /// <summary>
        /// Network identity for a shelf, assigned in build order. Negative means this surface is not a shelf
        /// and is identified by its owning parcel instead.
        /// </summary>
        public int ShelfId { get; private set; } = -1;

        public void AssignShelfId(int id)
        {
            ShelfId = id;
            SurfaceRegistry.RegisterShelf(id, this);
        }

        public Vector2Int Cells => cells;
        public int HeadroomCells => headroomCells;
        public float CellSize => cellSize;
        public string DisplayName => displayName;
        public CellGrid Grid => _grid ??= new CellGrid(cells);

        public void Configure(Vector2Int size, int headroom, float cell, string label, Parcel owner = null)
        {
            cells = size;
            headroomCells = headroom;
            cellSize = cell;
            displayName = label;
            Owner = owner;
            _grid = new CellGrid(size);
        }

        /// <summary>
        /// Updates only the free height above. A parcel keeps whatever is stacked on it while it is carried
        /// from one shelf to another, so re-running Configure here would silently forget that load.
        /// </summary>
        public void SetHeadroom(int headroom)
        {
            headroomCells = headroom;
        }

        /// <summary>
        /// Cargo comes off this surface but never goes on - a pallet layer. The host still parks the
        /// manifest here through ServerPark, which bypasses CanPlace on purpose: the lock is a rule for
        /// players, not for the world arranging itself.
        /// </summary>
        public void SetPlacementLocked(string reason)
        {
            _placementLockedReason = reason;
        }

        /// <summary>
        /// The quarter turn a parcel would be judged at here when the caller does not say: in somebody's
        /// hands, the turn their carrier would put it down at - the same one it sends with the request - and
        /// otherwise the turn it already stands at.
        /// </summary>
        public byte OrientationOf(Parcel parcel)
        {
            if (parcel == null)
            {
                return 0;
            }

            if (parcel.State == ParcelState.Held)
            {
                var carrier = parcel.GetComponentInParent<ParcelCarrier>();
                return carrier != null ? carrier.OrientationOn(this) : (byte)0;
            }

            return parcel.Orientation;
        }

        /// <summary>Cell the player is pointing at for this parcel, at the turn it would go down at.</summary>
        public Vector2Int GetOriginCell(Vector3 worldPoint, Parcel parcel)
        {
            return GetOriginCell(worldPoint, parcel.FootprintOn(OrientationOf(parcel)));
        }

        /// <summary>Cell the player is pointing at, shifted so the footprint centres on it and stays inside.</summary>
        public Vector2Int GetOriginCell(Vector3 worldPoint, Vector2Int footprint)
        {
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            int x = Mathf.RoundToInt(local.x / cellSize - footprint.x * 0.5f);
            int y = Mathf.RoundToInt(local.z / cellSize - footprint.y * 0.5f);

            return new Vector2Int(
                Mathf.Clamp(x, 0, Mathf.Max(0, cells.x - footprint.x)),
                Mathf.Clamp(y, 0, Mathf.Max(0, cells.y - footprint.y)));
        }

        /// <summary>Where the parcel's centre ends up when it sits at this origin cell.</summary>
        public Vector3 GetPlacementPosition(Parcel parcel, Vector2Int origin)
        {
            return GetPlacementPosition(parcel, origin, OrientationOf(parcel));
        }

        public Vector3 GetPlacementPosition(Parcel parcel, Vector2Int origin, byte orientation)
        {
            Vector2Int footprint = parcel.FootprintOn(orientation);
            var local = new Vector3(
                (origin.x + footprint.x * 0.5f) * cellSize,
                parcel.Dimensions.y * 0.5f,
                (origin.y + footprint.y * 0.5f) * cellSize);

            return transform.TransformPoint(local);
        }

        public bool CanPlace(Parcel parcel, Vector2Int origin, out string reason)
        {
            return CanPlace(parcel, origin, OrientationOf(parcel), out reason);
        }

        public bool CanPlace(Parcel parcel, Vector2Int origin, byte orientation, out string reason)
        {
            if (parcel == null)
            {
                reason = null;
                return false;
            }

            // A surface can be switched off while it still exists - the truck bed once the truck has gone.
            // Checked here rather than at the prompt so the host refuses it too, since a client that has not
            // heard about the phase yet will happily predict a placement onto it.
            if (!enabled)
            {
                reason = $"{displayName} закрыт";
                return false;
            }

            if (_placementLockedReason != null)
            {
                reason = _placementLockedReason;
                return false;
            }

            // The top of a box still sitting on the pallet is not a shelf: building on it would defeat
            // the top-down rule and put cargo inside the film.
            if (Owner != null && Owner.PalletLayer != null)
            {
                reason = "Сначала снять с паллета";
                return false;
            }

            if (OutboundOnly && !AllOutbound(parcel))
            {
                reason = "Это не к отправке";
                return false;
            }

            if (IntactOnly && !AllIntact(parcel))
            {
                reason = $"Испорченное не кладут: {displayName}";
                return false;
            }

            // Only a loose box can have fallen over. A parked one was put down square and lid up, however
            // far round it was turned, so its top face is always there to build on.
            if (Owner != null && Owner.State == ParcelState.Loose && !Owner.IsUpright)
            {
                reason = "Коробка завалилась";
                return false;
            }

            if (Owner != null && Owner.IsUnsettled)
            {
                reason = "Коробка ещё движется";
                return false;
            }

            // On a box top this is §10's whole stacking rule: the footprint lies inside the face below,
            // with nothing hanging over the edge.
            Vector2Int footprint = parcel.FootprintOn(orientation);
            if (footprint.x > cells.x || footprint.y > cells.y)
            {
                reason = $"Не влезает: {displayName}";
                return false;
            }

            // The whole tower has to fit, not just the box in hand. Everything stacked on it lies inside it
            // by the stacking rule, so the base decides the footprint and the tower decides the height.
            if (parcel.StackHeightCells > headroomCells)
            {
                reason = $"Стопка высока: {displayName}";
                return false;
            }

            if (!Grid.IsFree(origin, footprint))
            {
                reason = "Здесь занято";
                return false;
            }

            if (IsBlocked(parcel, origin, footprint))
            {
                reason = "Что-то мешает";
                return false;
            }

            reason = null;
            return true;
        }

        /// <summary>The whole tower has to be whole, or a broken box rides a good one onto the shelf.</summary>
        private static bool AllIntact(Parcel parcel)
        {
            if (!parcel.IsIntact)
            {
                return false;
            }

            if (parcel.Top != null)
            {
                foreach (Parcel child in parcel.Top.Grid.Occupants)
                {
                    if (!AllIntact(child))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// The whole carried tower has to be flagged, not just the box in hand - one unflagged parcel
        /// riding on a flagged one would smuggle itself onto the vehicle.
        /// </summary>
        private static bool AllOutbound(Parcel parcel)
        {
            if (!parcel.IsOutbound)
            {
                return false;
            }

            if (parcel.Top != null)
            {
                foreach (Parcel child in parcel.Top.Grid.Occupants)
                {
                    if (!AllOutbound(child))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Order matters and is not obvious: the parcel leaves its previous surface as part of being parked,
        /// and when that previous surface is this one - which happens whenever the same placement is applied
        /// twice - releasing after occupying would erase the entry that was just made. Park first, then claim
        /// the cells, and applying the same placement any number of times lands on the same state.
        /// </summary>
        public void Place(Parcel parcel, Vector2Int origin, byte orientation = 0)
        {
            parcel.SetParked(this, origin, orientation);
            Grid.Occupy(origin, parcel.FootprintXZ, parcel);
        }

        public void Remove(Parcel parcel)
        {
            Grid.Release(parcel);
        }

        /// <summary>
        /// Is anything physically standing in the space this parcel would take. The grid only knows about
        /// parcels that were placed properly; a parcel someone threw onto the shelf is loose, registered
        /// nowhere, and snapping a kinematic box into it is how PhysX gets asked to fling something.
        /// </summary>
        private bool IsBlocked(Parcel parcel, Vector2Int origin, Vector2Int footprint)
        {
            // The carrier stands right at the shelf, so their own body overlaps the lower cells and must not
            // veto their own placement. Anyone else leaning into the rack does.
            CharacterController carrierBody = parcel.GetComponentInParent<CharacterController>();

            // The swept volume covers the entire tower, not just the base box.
            float stackHeight = parcel.StackHeightCells * cellSize;
            var local = new Vector3(
                (origin.x + footprint.x * 0.5f) * cellSize,
                stackHeight * 0.5f,
                (origin.y + footprint.y * 0.5f) * cellSize);

            // Slightly inset, so a neighbouring parcel that merely touches this space is not counted.
            var halfExtents = new Vector3(footprint.x * cellSize, stackHeight, footprint.y * cellSize) * 0.5f * 0.95f;
            int count = Physics.OverlapBoxNonAlloc(
                transform.TransformPoint(local), halfExtents, OverlapBuffer, transform.rotation,
                ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider other = OverlapBuffer[i];
                if (other == null)
                {
                    continue;
                }

                // The carried parcel has its collider disabled, so it can never be found here itself.
                if (other.GetComponentInParent<Parcel>() != null)
                {
                    return true;
                }

                if (other is CharacterController body && body != carrierBody)
                {
                    return true;
                }
            }

            return false;
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = null;
            if (!interactor.Carrier.IsCarrying)
            {
                return false;
            }

            // A parcel on the floor is a perfectly good base - building a stack down there and carrying it up
            // in one trip is the point. One in somebody's hands is not, and neither is one lying on its side:
            // a tipped box offers no top face, so it offers no prompt and no ghost either.
            if (Owner != null && Owner.State == ParcelState.Held)
            {
                return false;
            }

            if (Owner != null && Owner.State == ParcelState.Loose && !Owner.IsUpright)
            {
                return false;
            }

            Parcel carried = interactor.Carrier.Carried;
            Vector2Int origin = GetOriginCell(interactor.AimPoint, carried);

            prompt = CanPlace(carried, origin, out string reason)
                ? $"[ЛКМ] Поставить: {displayName}"
                : reason;

            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            Parcel carried = interactor.Carrier.Carried;
            if (carried == null)
            {
                return;
            }

            interactor.Carrier.RequestPlace(this, GetOriginCell(interactor.AimPoint, carried));
        }
    }
}
