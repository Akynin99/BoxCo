using BoxCo.Core;
using BoxCo.Data;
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
    ///
    /// The aim reaches a surface only through a solid inside it or one marked for it
    /// (<see cref="SurfaceProxy"/>, which spells out the rule). Whoever builds a surface owns that.
    ///
    /// A placement is asked for in one step by <see cref="FindPlacement"/> - the turn, the cell and whether
    /// it fits - and the host runs the same <see cref="CanPlace"/> on what the client sends, so the ghost,
    /// the prediction and the host's answer cannot disagree about the rules.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StorageSurface : MonoBehaviour, IInteractable
    {
        // Shared scratch buffer for the physical check: called for one surface per frame, main thread only,
        // and never held past the end of the call.
        private static readonly Collider[] OverlapBuffer = new Collider[32];

        // Scratch for ranking the four quarter turns; main thread only, like the buffer above.
        private static readonly byte[] TurnOrder = new byte[4];

        // How far in from the edges the physical check looks. Real furniture is not built to the cell: a
        // rack's upright is a few centimetres inside the first cell, and a box that merely brushes it has
        // not "intersected" anything the player could see.
        private const float OverlapSkin = 0.05f;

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
        /// The truck refuses damage, including any spoiled box riding in a carried tower. Opening is
        /// not damage: a returned box still belongs on the outbound vehicle.
        /// </summary>
        public bool NotSpoiledOnly { get; set; }

        /// <summary>Cold cargo left here overnight keeps. Anywhere else it goes off.</summary>
        public bool KeepsCold { get; set; }

        /// <summary>Station beds accept one centred parcel and never a tower.</summary>
        public bool SingleItemOnly { get; set; }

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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // After everything around it has been built, one frame on.
        private void Start() => SurfaceProxy.Audit(this);
#endif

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

        /// <summary>Where a carried box would go on this surface: the turn, the cell, and whether it may.</summary>
        public readonly struct Placement
        {
            public Placement(Vector2Int origin, byte orientation, bool fits)
            {
                Origin = origin;
                Orientation = orientation;
                Fits = fits;
            }

            public Vector2Int Origin { get; }
            public byte Orientation { get; }
            public bool Fits { get; }
        }

        /// <summary>
        /// Picks how the carried stack goes down at the aimed point (§10): the quarter turn nearest to how
        /// the box is turned in the hands if it fits, otherwise the next nearest, and so on. When none of
        /// the four fits, the nearest turn is returned with <c>Fits = false</c>, so the ghost still shows
        /// where the player is pointing and the click is the thing that says no.
        /// </summary>
        public Placement FindPlacement(Parcel parcel, ParcelCarrier carrier, Vector3 aimPoint)
        {
            carrier.RankOrientations(this, TurnOrder);

            Placement nearest = default;
            for (int rank = 0; rank < TurnOrder.Length; rank++)
            {
                byte turn = TurnOrder[rank];
                Vector2Int origin = GetOriginCell(aimPoint, parcel.FootprintOn(turn));
                if (CanPlace(parcel, origin, turn))
                {
                    return new Placement(origin, turn, true);
                }

                if (rank == 0)
                {
                    nearest = new Placement(origin, turn, false);
                }
            }

            return nearest;
        }

        /// <summary>
        /// Whether this surface is a place a box can be put at all right now - the only thing that decides
        /// if there is a ghost and if a click means anything. It deliberately says nothing about whether
        /// this particular box would fit: the game does not tell the player before they try (§10).
        /// </summary>
        public bool OffersPlacement
        {
            get
            {
                if (!isActiveAndEnabled || _placementLockedReason != null)
                {
                    return false;
                }

                if (Owner == null)
                {
                    return true;
                }

                // The top of a box in somebody's arms, of one still sealed on a pallet, or of one lying on
                // its side is not a place: there is no top face there to build on.
                // Once the film is cut, the tops of the boxes standing on the pallet are places like any other.
                return Owner.State != ParcelState.Held
                       && (Owner.PalletLayer == null || !Owner.PalletLayer.IsSealed)
                       && !(Owner.State == ParcelState.Loose && !Owner.IsUpright);
            }
        }

        /// <summary>Cell the player is pointing at, shifted so the footprint centres on it and stays inside.</summary>
        public Vector2Int GetOriginCell(Vector3 worldPoint, Vector2Int footprint)
        {
            if (SingleItemOnly)
            {
                return new Vector2Int(
                    Mathf.Max(0, (cells.x - footprint.x) / 2),
                    Mathf.Max(0, (cells.y - footprint.y) / 2));
            }

            Vector3 local = transform.InverseTransformPoint(worldPoint);
            int x = Mathf.RoundToInt(local.x / cellSize - footprint.x * 0.5f);
            int y = Mathf.RoundToInt(local.z / cellSize - footprint.y * 0.5f);

            return new Vector2Int(
                Mathf.Clamp(x, 0, Mathf.Max(0, cells.x - footprint.x)),
                Mathf.Clamp(y, 0, Mathf.Max(0, cells.y - footprint.y)));
        }

        /// <summary>Where the parcel's centre ends up when it sits at this origin cell, turned this way.</summary>
        public Vector3 GetPlacementPosition(Parcel parcel, Vector2Int origin, byte orientation)
        {
            Vector2Int footprint = parcel.FootprintOn(orientation);
            var local = new Vector3(
                (origin.x + footprint.x * 0.5f) * cellSize,
                parcel.Dimensions.y * 0.5f,
                (origin.y + footprint.y * 0.5f) * cellSize);

            return transform.TransformPoint(local);
        }

        /// <summary>
        /// Every check §10 lists, on the whole carried stack: this surface is open and takes the cargo, what
        /// it is resting on is sound, its top is within reach, the footprint is inside the zone with nothing
        /// hanging over, the stack fits under whatever is above, the cells are free and nothing - another
        /// box, a player, furniture, the building - is in the way.
        ///
        /// No reason comes back, on purpose: a refusal is shown as a shaking ghost and a dull sound, never
        /// as words (§10), so there is nothing for a reason to be used for.
        /// </summary>
        public bool CanPlace(Parcel parcel, Vector2Int origin, byte orientation)
        {
            if (parcel == null)
            {
                return false;
            }

            // A surface can be switched off while it still exists - the truck bed once the truck has gone.
            // Checked here as well as in what the player is offered, so the host refuses it too, since a
            // client that has not heard about the phase yet will happily predict a placement onto it.
            if (!enabled || _placementLockedReason != null)
            {
                return false;
            }

            // A box still sealed on a pallet, in somebody's arms or lying on its side has no top to build
            // on; one that is still moving has no settled top yet.
            if (Owner != null && (!OffersPlacement || Owner.IsUnsettled))
            {
                return false;
            }

            if (Owner != null && Owner.Surface != null && Owner.Surface.SingleItemOnly)
            {
                return false;
            }

            if (SingleItemOnly && (!Grid.IsEmpty || parcel.HasStackedParcels
                                   || origin != GetOriginCell(Vector3.zero, parcel.FootprintOn(orientation))))
            {
                return false;
            }

            // §06: measured to this surface, not to the box going on it - so a box whose top ends above the
            // limit simply cannot be built on.
            if (transform.position.y > MaxSupportHeight + 0.005f)
            {
                return false;
            }

            if (OutboundOnly && !AllOutbound(parcel))
            {
                return false;
            }

            if (NotSpoiledOnly && !AllNotSpoiled(parcel))
            {
                return false;
            }

            // On a box top this is §10's whole stacking rule: the footprint lies inside the face below,
            // with nothing hanging over the edge.
            Vector2Int footprint = parcel.FootprintOn(orientation);
            if (footprint.x > cells.x || footprint.y > cells.y)
            {
                return false;
            }

            // The whole tower has to fit, not just the box in hand. Everything stacked on it lies inside it
            // by the stacking rule, so the base decides the footprint and the tower decides the height.
            if (parcel.StackHeightCells > headroomCells)
            {
                return false;
            }

            return Grid.IsFree(origin, footprint) && !IsBlocked(parcel, origin, footprint);
        }

        private static float MaxSupportHeight
        {
            get
            {
                BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                    ? GameContext.Instance.Registry.Balance
                    : null;
                return balance != null ? balance.maxSupportHeight : 1.7f;
            }
        }

        /// <summary>A damaged box anywhere in the tower cannot ride the vehicle under a sound one.</summary>
        private static bool AllNotSpoiled(Parcel parcel)
        {
            if (parcel.IsSpoiled)
            {
                return false;
            }

            if (parcel.Top != null)
            {
                foreach (Parcel child in parcel.Top.Grid.Occupants)
                {
                    if (!AllNotSpoiled(child))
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
            GetComponentInParent<PackingBench>()?.ContentsChanged();
            parcel.StackRoot.RefreshStackColliders();
        }

        public void Remove(Parcel parcel)
        {
            Grid.Release(parcel);
            GetComponentInParent<PackingBench>()?.ContentsChanged();
        }

        /// <summary>
        /// Is anything physically in the space the whole stack would take. The grid only knows about parcels
        /// that were placed properly; a parcel someone threw onto the shelf is loose, registered nowhere,
        /// and snapping a kinematic box into it is how PhysX gets asked to fling something. Anything else
        /// solid counts too - a player, a rack's upright, a wall, the scanner's hood (§10).
        ///
        /// What does not count: this surface's own board, the carrier's body (they stand right at the shelf),
        /// and a puddle, which is a centimetre of paint rather than an obstacle.
        /// </summary>
        private bool IsBlocked(Parcel parcel, Vector2Int origin, Vector2Int footprint)
        {
            Transform carrierBody = parcel.GetComponentInParent<CharacterController>() != null
                ? parcel.GetComponentInParent<CharacterController>().transform
                : null;

            // The swept volume covers the entire tower, not just the base box, a little in from every side.
            float stackHeight = parcel.StackHeightCells * cellSize;
            var local = new Vector3(
                (origin.x + footprint.x * 0.5f) * cellSize,
                stackHeight * 0.5f,
                (origin.y + footprint.y * 0.5f) * cellSize);

            var halfExtents = new Vector3(
                Mathf.Max(0.01f, footprint.x * cellSize * 0.5f - OverlapSkin),
                Mathf.Max(0.01f, stackHeight * 0.5f - 0.02f),
                Mathf.Max(0.01f, footprint.y * cellSize * 0.5f - OverlapSkin));

            int count = Physics.OverlapBoxNonAlloc(
                transform.TransformPoint(local), halfExtents, OverlapBuffer, transform.rotation,
                ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider other = OverlapBuffer[i];
                if (other == null || other.transform.IsChildOf(transform))
                {
                    continue;
                }

                // The carried parcel has its collider disabled, so it can never be found here itself.
                if (carrierBody != null && other.transform.IsChildOf(carrierBody))
                {
                    continue;
                }

                if (other.GetComponentInParent<Puddle>() != null)
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// Whether a click here means anything, and if so just "put it here". The prompt never says whether
        /// the box will fit: that is the ghost's job to show only after the click (§10).
        /// </summary>
        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = null;
            if (!interactor.Carrier.IsCarrying || !OffersPlacement)
            {
                return false;
            }

            prompt = $"[ЛКМ] Поставить: {displayName}";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            Parcel carried = interactor.Carrier.Carried;
            if (carried == null)
            {
                return;
            }

            Placement placement = FindPlacement(carried, interactor.Carrier, interactor.AimPoint);
            if (!interactor.Carrier.RequestPlace(this, placement))
            {
                interactor.ShowPlacementRefused();
            }
        }
    }
}
