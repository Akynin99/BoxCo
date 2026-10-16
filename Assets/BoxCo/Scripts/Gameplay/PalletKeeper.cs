using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Keeps the local pallet scenery matching the session's replicated pallet list - which pallets
    /// exist, whether each is cut, and where each one is.
    ///
    /// A reconcile in Update rather than SyncList callbacks, on every machine including the host: the
    /// same code path cannot disagree with itself, there is no callback-ordering to reason about, and a
    /// late joiner needs nothing special - their first Update builds whatever the list says exists and
    /// puts it where the list says it is.
    ///
    /// The pose is derived, never driven. A pallet on the bed rides the vehicle by being parented to
    /// it; one on a jack rides the jack; one on the floor stands at the pose the host wrote when it
    /// was set down. So a pallet crossing the depot on a jack costs the wire nothing at all - the jack's
    /// holder is already replicated, and the holder's avatar is already moving.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PalletKeeper : MonoBehaviour
    {
        public static PalletKeeper Instance { get; private set; }

        private readonly Dictionary<ushort, Pallet> _built = new Dictionary<ushort, Pallet>();
        private readonly List<ushort> _stale = new List<ushort>();

        private void OnEnable()
        {
            Instance = this;
        }

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            GameSession session = GameSession.Instance;
            if (session == null)
            {
                return;
            }

            EnsureBuilt(session);

            DepotGreyboxConfig greybox = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Greybox
                : null;

            foreach (PalletRecord record in session.Pallets)
            {
                if (!_built.TryGetValue(record.Number, out Pallet pallet) || pallet == null)
                {
                    continue;
                }

                // The cut is animated here because this is the frame the machine learns of it; a
                // record that arrives already cut builds bare and never gets here uncut.
                if (record.IsCut && !pallet.IsCut)
                {
                    pallet.SetCut(animate: true);
                }

                Place(pallet, record, greybox);
            }

            // Tear down what the list no longer holds. The host removes a record when a pallet is thrown into
            // the skip; every machine sweeps the scenery away on its next frame.
            _stale.Clear();
            foreach (KeyValuePair<ushort, Pallet> entry in _built)
            {
                if (!session.HasPallet(entry.Key))
                {
                    _stale.Add(entry.Key);
                }
            }

            foreach (ushort number in _stale)
            {
                Pallet pallet = _built[number];
                _built.Remove(number);
                if (pallet != null)
                {
                    Destroy(pallet.gameObject);
                }
            }
        }

        /// <summary>
        /// Puts one pallet where its record says. Three homes: the vehicle's bed, the fork of somebody's
        /// jack, or a pose on the floor. Reparenting rather than following, so that parcels parked on
        /// the base - already children of it - come along for free.
        /// </summary>
        private void Place(Pallet pallet, PalletRecord record, DepotGreyboxConfig greybox)
        {
            Transform target = null;
            Vector3 local = Vector3.zero;
            Quaternion rotation = Quaternion.identity;

            if (record.IsCarried)
            {
                NetworkPlayer carrier = NetworkPlayer.Find(record.Carrier);
                SharedTool jack = SharedTool.Find(ToolKind.Jack);
                if (carrier != null && jack != null && jack.Holder == record.Carrier)
                {
                    target = jack.transform;
                    local = greybox != null ? greybox.jackForkOffset : new Vector3(0f, 0f, 0.9f);
                }
            }
            else if (record.IsOnBed)
            {
                StorageSurface bed = SurfaceRegistry.Resolve(SurfaceKind.Shelf, SurfaceIds.TruckBed);
                if (bed != null)
                {
                    // The bed anchor is the corner of cell (0,0); the pallet stands in the middle of it.
                    target = bed.transform;
                    Vector2Int cells = bed.Cells;
                    float cell = bed.CellSize;
                    local = new Vector3(cells.x * cell * 0.5f, 0f, cells.y * cell * 0.5f);
                }
            }

            if (target != null)
            {
                if (pallet.transform.parent != target)
                {
                    pallet.transform.SetParent(target, false);
                }

                pallet.transform.localPosition = local;
                pallet.transform.localRotation = rotation;
                return;
            }

            if (pallet.transform.parent != transform)
            {
                pallet.transform.SetParent(transform, false);
            }

            pallet.transform.localPosition = new Vector3(record.X, 0f, record.Z);
            pallet.transform.localRotation = Quaternion.Euler(0f, record.Yaw, 0f);
        }

        /// <summary>Builds every recorded pallet that does not exist here yet.</summary>
        public void EnsureBuilt(GameSession session)
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (registry == null || registry.Greybox == null || registry.Balance == null)
            {
                return;
            }

            foreach (PalletRecord record in session.Pallets)
            {
                if (_built.ContainsKey(record.Number))
                {
                    continue;
                }

                Pallet pallet = PalletBuilder.Build(registry.Greybox, registry.Balance, record, transform);
                _built[record.Number] = pallet;
                Place(pallet, record, registry.Greybox);
            }
        }

        /// <summary>The built pallet for a record, for the host to park cargo on.</summary>
        public Pallet Find(ushort number) => _built.TryGetValue(number, out Pallet pallet) ? pallet : null;

        /// <summary>
        /// Whether a pallet of this footprint could stand at this pose without being inside anything.
        ///
        /// A physics question, not a list of spots: GDD v2.2 §04 says the geometry of the depot is the
        /// only limit on where a pallet goes. The pallet being set down is excluded from the test, as
        /// is the person setting it down.
        /// </summary>
        public static bool IsFloorFree(Vector3 footprint, Vector3 at, float yaw, Pallet self)
        {
            // Shrunk a little so a pallet can be put down snugly beside another, and lifted off the
            // floor so the floor itself is not a hit.
            Vector3 half = new Vector3(footprint.x * 0.48f, footprint.y * 0.48f, footprint.z * 0.48f);
            Vector3 centre = at + Vector3.up * (footprint.y * 0.5f + 0.03f);
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);

            Collider[] hits = Physics.OverlapBox(centre, half, rotation, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider hit in hits)
            {
                if (hit == null)
                {
                    continue;
                }

                if (self != null && hit.transform.IsChildOf(self.transform))
                {
                    continue;
                }

                if (hit.GetComponentInParent<NetworkPlayer>() != null || hit.GetComponentInParent<SharedTool>() != null)
                {
                    continue;
                }

                return false;
            }

            return true;
        }
    }
}
