using BoxCo.Net;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Holds at most one parcel and turns intent into a request.
    ///
    /// It no longer changes anything itself. Each <c>RequestX</c> asks the host, the host runs the very same
    /// <c>CanX</c> as its validation, and the parcel's replicated placement is what moves the box on every
    /// machine including this one. The local check stays only to avoid asking for something obviously
    /// impossible - it is a prediction of the answer, never the answer.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParcelCarrier : MonoBehaviour
    {
        [Tooltip("Transform the carried parcel hangs off. The player root, never the camera: the camera " +
                 "pitches when the player looks up or down, and a carried box would tilt with it.")]
        [SerializeField] private Transform handParent;

        [SerializeField] private Vector3 handLocalPosition = new Vector3(0.35f, 0.8f, 0.8f);
        [SerializeField] private float throwSpeed = 6.5f;

        private Transform _hand;

        public Parcel Carried { get; private set; }
        public bool IsCarrying => Carried != null;

        /// <summary>Where a carried parcel hangs. Other machines need it to show what this player holds.</summary>
        public Transform Hand => _hand;

        /// <summary>Called from replicated state rather than from input; the host has already decided.</summary>
        internal void SetCarried(Parcel parcel) => Carried = parcel;

        private void Awake()
        {
            if (handParent == null)
            {
                Debug.LogError("[BOXCO] Parcel carrier has no hand parent assigned; falling back to itself.", this);
                handParent = transform;
            }

            _hand = new GameObject("Hand").transform;
            _hand.SetParent(handParent, false);
            _hand.localPosition = handLocalPosition;
            _hand.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// Whatever is stacked on the parcel comes with it - a tower is lifted as one, not unstacked box by
        /// box. Everything above is already parented to it, so the tower follows for free.
        /// </summary>
        public bool CanPickUp(Parcel parcel)
        {
            return !IsCarrying && parcel != null && parcel.State != ParcelState.Held;
        }

        /// <summary>Client id of the person at this machine, or -1 before their avatar exists.</summary>
        private static int LocalClientId => NetworkPlayer.Local != null ? NetworkPlayer.Local.OwnerId : -1;

        public void RequestPickUp(Parcel parcel)
        {
            // The local check is a courtesy that saves a pointless round trip; the host runs the same one and
            // its answer is the only one that counts. Showing the result immediately is not a shortcut past
            // that - it is a prediction the host can and will overturn.
            if (!CanPickUp(parcel))
            {
                return;
            }

            parcel.PredictPlacement(ParcelPlacement.HeldBy(LocalClientId));
            parcel.ServerRequestPickUp();
        }

        public bool CanPlace(StorageSurface surface, Vector2Int originCell)
        {
            return IsCarrying && surface != null && surface.CanPlace(Carried, originCell, out string _);
        }

        public void RequestPlace(StorageSurface surface, Vector2Int originCell)
        {
            if (!CanPlace(surface, originCell)
                || !SurfaceRegistry.Describe(surface, out SurfaceKind kind, out int surfaceId))
            {
                return;
            }

            Parcel parcel = Carried;
            parcel.PredictPlacement(new ParcelPlacement
            {
                State = ParcelState.Parked,
                CarrierId = -1,
                SurfaceKind = kind,
                SurfaceId = surfaceId,
                CellX = originCell.x,
                CellY = originCell.y
            });

            parcel.ServerRequestPlace(kind, surfaceId, originCell.x, originCell.y);
        }

        /// <summary>
        /// Sets the parcel down: straight down, upright, and with whatever is stacked on it left standing.
        /// No nudge forward and no spin - a deliberate put-down is the one release that must be predictable,
        /// because it is how a player parks a tower they spent time building.
        /// </summary>
        public void RequestDrop()
        {
            if (IsCarrying)
            {
                Parcel parcel = Carried;
                parcel.PredictPlacement(ParcelPlacement.Loose);
                parcel.ServerRequestRelease(Vector3.zero, breakStack: false);
            }
        }

        public void RequestThrow(Vector3 direction)
        {
            if (IsCarrying)
            {
                // Only the leaving-the-hands part is predicted. The flight itself belongs to the host, and a
                // second simulation guessing at it would only have to be corrected.
                Parcel parcel = Carried;
                parcel.PredictPlacement(ParcelPlacement.Loose);
                parcel.ServerRequestRelease(direction.normalized * throwSpeed, breakStack: true);
            }
        }

    }
}
