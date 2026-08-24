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

        [Tooltip("Degrees of turn per pixel of mouse movement while inspecting. Independent of the look " +
                 "sensitivity: turning a box over and turning your head are different gestures.")]
        [SerializeField] private float inspectSensitivity = 0.4f;

        private Transform _hand;
        private Transform _eye;

        public Parcel Carried { get; private set; }
        public bool IsCarrying => Carried != null;

        /// <summary>Where a carried parcel hangs. Other machines need it to show what this player holds.</summary>
        public Transform Hand => _hand;

        /// <summary>
        /// True while the player is turning the box over.
        ///
        /// The controller reads it to leave the camera alone: the same mouse cannot be aiming the head and
        /// rolling a box at once, and a box that could only be inspected while the room spun would be no
        /// use for reading a label.
        /// </summary>
        public bool IsInspecting { get; private set; }

        /// <summary>
        /// How the carried box is turned, relative to the hand.
        ///
        /// Local to this machine on purpose. Nobody else needs to watch you turn a box over - what the
        /// depot has to agree on is which way round it ends up on the shelf, and that travels with the
        /// placement. Replicating the turning itself would be a quaternion on the wire every frame
        /// somebody is fiddling, to show a gesture that ends in a value everyone gets anyway.
        /// </summary>
        private Quaternion _handRotation = Quaternion.identity;

        /// <summary>Called from replicated state rather than from input; the host has already decided.</summary>
        internal void SetCarried(Parcel parcel)
        {
            Carried = parcel;

            // A box arrives in the hand facing front, however it was sitting on the shelf. Carrying over
            // its old rotation would look tidier and would be a lie: this rotation is local, so every
            // other machine would keep showing the box the way it was, and no two screens would agree.
            _handRotation = Quaternion.identity;
            IsInspecting = false;
        }

        /// <summary>
        /// Turns the box in the hands: sideways by the horizontal drag, over by the vertical one.
        ///
        /// The turn is composed in world axes and then expressed back in the hand's frame, so dragging
        /// right always rolls the box to the right whatever the box has already been turned to - the
        /// alternative accumulates in the box's own axes and stops matching the mouse after two turns.
        /// </summary>
        public void Inspect(Vector2 delta)
        {
            IsInspecting = true;
            if (Carried == null || _hand == null || delta.sqrMagnitude <= 0f)
            {
                return;
            }

            Vector3 right = _eye != null ? _eye.right : transform.right;
            Quaternion world = _hand.rotation * _handRotation;

            world = Quaternion.AngleAxis(delta.x * inspectSensitivity, Vector3.up)
                    * Quaternion.AngleAxis(-delta.y * inspectSensitivity, right)
                    * world;

            _handRotation = Quaternion.Inverse(_hand.rotation) * world;
            Carried.SetHandRotation(_handRotation);
        }

        public void StopInspecting() => IsInspecting = false;

        /// <summary>
        /// Which quarter turn this box would land at on a given surface.
        ///
        /// Worked out from the box's actual world rotation rather than from the stored hand rotation, so
        /// the answer is the one the player can see. Both it and the direction they are standing in are
        /// handed over in the surface's own frame, because square means square to the shelf.
        /// </summary>
        public byte OrientationOn(StorageSurface surface)
        {
            if (Carried == null || surface == null)
            {
                return 0;
            }

            Quaternion intoSurface = Quaternion.Inverse(surface.transform.rotation);
            Quaternion held = intoSurface * Carried.transform.rotation;

            // Back down the line of sight is where the player is standing, near enough: they are looking
            // at the shelf they are about to put this on.
            Vector3 toPlayer = intoSurface * -(_eye != null ? _eye.forward : transform.forward);

            return ParcelOrientation.Nearest(held, toPlayer);
        }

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

            // The camera, for the axis a vertical drag turns the box about. Found rather than wired,
            // because a reference that has to be re-dragged after every restructure is one that will be
            // missing one day.
            Camera view = GetComponentInChildren<Camera>(true);
            _eye = view != null ? view.transform : null;
        }

        /// <summary>
        /// Whatever is stacked on the parcel comes with it - a tower is lifted as one, not unstacked box by
        /// box. Everything above is already parented to it, so the tower follows for free.
        /// </summary>
        public bool CanPickUp(Parcel parcel)
        {
            return !IsCarrying && parcel != null && parcel.CanBeTaken(out string _);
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

            // Read before the parcel leaves the hand, because it is read off the box's world rotation and
            // the placement is about to change it.
            byte orientation = OrientationOn(surface);

            parcel.PredictPlacement(new ParcelPlacement
            {
                State = ParcelState.Parked,
                CarrierId = -1,
                SurfaceKind = kind,
                SurfaceId = surfaceId,
                CellX = originCell.x,
                CellY = originCell.y,
                Orientation = orientation
            });

            parcel.ServerRequestPlace(kind, surfaceId, originCell.x, originCell.y, orientation);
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
