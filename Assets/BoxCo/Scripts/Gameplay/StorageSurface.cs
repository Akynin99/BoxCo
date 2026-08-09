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
    /// player's side: it fits on that box, or it does not.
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

        /// <summary>Parcel this surface belongs to, or null for a shelf.</summary>
        public Parcel Owner { get; private set; }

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
            Vector2Int footprint = parcel.FootprintXZ;
            var local = new Vector3(
                (origin.x + footprint.x * 0.5f) * cellSize,
                parcel.Dimensions.y * 0.5f,
                (origin.y + footprint.y * 0.5f) * cellSize);

            return transform.TransformPoint(local);
        }

        public bool CanPlace(Parcel parcel, Vector2Int origin, out string reason)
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
                reason = $"The {displayName} is closed";
                return false;
            }

            if (Owner != null && !Owner.IsUpright)
            {
                reason = "That parcel is tipped over";
                return false;
            }

            if (Owner != null && Owner.IsUnsettled)
            {
                reason = "That parcel is still moving";
                return false;
            }

            Vector2Int footprint = parcel.FootprintXZ;
            if (footprint.x > cells.x || footprint.y > cells.y)
            {
                reason = $"Too large for the {displayName}";
                return false;
            }

            // The whole tower has to fit, not just the box in hand. Everything stacked on it is narrower or
            // equal by the stacking rule, so the base decides the footprint and the tower decides the height.
            if (parcel.StackHeightCells > headroomCells)
            {
                reason = $"The stack is too tall for the {displayName}";
                return false;
            }

            if (!Grid.IsFree(origin, footprint))
            {
                reason = "This space is taken";
                return false;
            }

            if (IsBlocked(parcel, origin))
            {
                reason = "Something is in the way";
                return false;
            }

            reason = null;
            return true;
        }

        /// <summary>
        /// Order matters and is not obvious: the parcel leaves its previous surface as part of being parked,
        /// and when that previous surface is this one - which happens whenever the same placement is applied
        /// twice - releasing after occupying would erase the entry that was just made. Park first, then claim
        /// the cells, and applying the same placement any number of times lands on the same state.
        /// </summary>
        public void Place(Parcel parcel, Vector2Int origin)
        {
            parcel.SetParked(this, origin);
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
        private bool IsBlocked(Parcel parcel, Vector2Int origin)
        {
            // The carrier stands right at the shelf, so their own body overlaps the lower cells and must not
            // veto their own placement. Anyone else leaning into the rack does.
            CharacterController carrierBody = parcel.GetComponentInParent<CharacterController>();

            // The swept volume covers the entire tower, not just the base box.
            Vector2Int footprint = parcel.FootprintXZ;
            float stackHeight = parcel.StackHeightCells * cellSize;
            var local = new Vector3(
                (origin.x + footprint.x * 0.5f) * cellSize,
                stackHeight * 0.5f,
                (origin.y + footprint.y * 0.5f) * cellSize);

            // Slightly inset, so a neighbouring parcel that merely touches this space is not counted.
            var halfExtents = new Vector3(parcel.Dimensions.x, stackHeight, parcel.Dimensions.z) * 0.5f * 0.95f;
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
            if (Owner != null && (Owner.State == ParcelState.Held || !Owner.IsUpright))
            {
                return false;
            }

            Parcel carried = interactor.Carrier.Carried;
            Vector2Int origin = GetOriginCell(interactor.AimPoint, carried.FootprintXZ);

            prompt = CanPlace(carried, origin, out string reason)
                ? $"[LMB] Place on the {displayName}"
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

            interactor.Carrier.RequestPlace(this, GetOriginCell(interactor.AimPoint, carried.FootprintXZ));
        }
    }
}
