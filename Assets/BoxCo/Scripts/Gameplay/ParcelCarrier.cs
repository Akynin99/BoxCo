using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Holds at most one parcel and owns every way of letting go of it.
    ///
    /// Each action is split into <c>CanX</c> and <c>ApplyX</c> on purpose. Today <c>RequestX</c> simply runs
    /// both locally. In milestone M2 the request becomes a server RPC, the host runs the same <c>CanX</c> as
    /// its validation and the same <c>ApplyX</c> as its mutation, and clients run <c>ApplyX</c> from
    /// replicated state. Keeping the seam here now means the networking layer adds no new rules.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParcelCarrier : MonoBehaviour
    {
        [Tooltip("Transform the carried parcel hangs off. The player root, never the camera: the camera " +
                 "pitches when the player looks up or down, and a carried box would tilt with it.")]
        [SerializeField] private Transform handParent;

        [SerializeField] private Vector3 handLocalPosition = new Vector3(0.35f, 0.8f, 0.8f);
        [SerializeField] private float throwSpeed = 6.5f;

        private readonly List<Parcel> _releaseBuffer = new List<Parcel>();

        private Transform _hand;

        public Parcel Carried { get; private set; }
        public bool IsCarrying => Carried != null;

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

        public void RequestPickUp(Parcel parcel)
        {
            if (CanPickUp(parcel))
            {
                ApplyPickUp(parcel);
            }
        }

        public bool CanPlace(StorageSurface surface, Vector2Int originCell)
        {
            return IsCarrying && surface != null && surface.CanPlace(Carried, originCell, out string _);
        }

        public void RequestPlace(StorageSurface surface, Vector2Int originCell)
        {
            if (CanPlace(surface, originCell))
            {
                ApplyPlace(surface, originCell);
            }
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
                ApplyRelease(Vector3.zero, breakStack: false);
            }
        }

        public void RequestThrow(Vector3 direction)
        {
            if (IsCarrying)
            {
                ApplyRelease(direction.normalized * throwSpeed, breakStack: true);
            }
        }

        private void ApplyPickUp(Parcel parcel)
        {
            parcel.SetHeld(_hand);
            Carried = parcel;
        }

        private void ApplyPlace(StorageSurface surface, Vector2Int originCell)
        {
            Parcel parcel = Carried;
            Carried = null;
            surface.Place(parcel, originCell);
        }

        private void ApplyRelease(Vector3 impulse, bool breakStack)
        {
            Parcel parcel = Carried;
            Carried = null;

            if (!breakStack)
            {
                parcel.SetLoose(impulse);
                return;
            }

            // A thrown tower comes apart in the air. Keeping it rigid would mean nesting kinematic bodies
            // inside a flying one, which PhysX does not model, and a stack that survives being hurled across
            // the depot is a worse answer than one that scatters.
            _releaseBuffer.Clear();
            parcel.CollectStack(_releaseBuffer);
            for (int i = _releaseBuffer.Count - 1; i >= 0; i--)
            {
                _releaseBuffer[i].SetLoose(impulse);
            }
        }
    }
}
