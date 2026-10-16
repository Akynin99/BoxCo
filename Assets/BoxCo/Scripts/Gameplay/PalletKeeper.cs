using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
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
    /// it; one on the jack rides the jack's forks; one on the floor stands at the pose the host wrote when
    /// it was set down. So a pallet crossing the depot on the jack costs the wire nothing of its own - the
    /// jack's pose is already replicated.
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
        /// Puts one pallet where its record says. Three homes: the vehicle's bed, the jack's forks, or a
        /// pose on the floor. Reparenting rather than following, so that parcels parked on
        /// the base - already children of it - come along for free.
        /// </summary>
        private void Place(Pallet pallet, PalletRecord record, DepotGreyboxConfig greybox)
        {
            Transform target = null;
            Vector3 local = Vector3.zero;
            Quaternion rotation = Quaternion.identity;

            GameSession session = GameSession.Instance;
            Jack jack = Jack.Instance;
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            if (session != null && session.PalletOnJack(record.Number) && jack != null && balance != null)
            {
                // Centred on the forks, its near edge against the carriage, turned the way it was taken.
                int turn = session.JackState.LoadTurn;
                JackLoad load = pallet.GetComponent<JackLoad>();
                float half = load != null ? load.HalfDepth(turn) : pallet.Footprint.z * 0.5f;
                target = jack.Seat;
                local = new Vector3(0f, 0f, JackGeometry.SeatDistance(balance, half));
                rotation = Quaternion.Euler(0f, -90f * turn, 0f);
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

                // Something the jack can lift (T10 gives other things the same component).
                pallet.gameObject.AddComponent<JackLoad>().Configure(JackLoadKind.Pallet, record.Number, pallet.Footprint);
                Place(pallet, record, registry.Greybox);
            }
        }

        /// <summary>The built pallet for a record, for the host to park cargo on.</summary>
        public Pallet Find(ushort number) => _built.TryGetValue(number, out Pallet pallet) ? pallet : null;
    }
}
