using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Keeps the local pallet scenery matching the session's replicated pallet list.
    ///
    /// A reconcile in Update rather than SyncList callbacks, on every machine including the host: the
    /// same code path cannot disagree with itself, there is no callback-ordering to reason about, and a
    /// late joiner needs nothing special - their first Update builds whatever the list says exists.
    ///
    /// The host also builds through here synchronously (EnsureBuilt) right after adding a record, so it
    /// can park parcels on layers that already exist in the same frame.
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

            // The cut is the one thing about a pallet that changes after it is built. Animated here
            // because this is the frame the machine learns of it - a late joiner never gets here with
            // an uncut copy, since a record that arrives already cut builds bare.
            foreach (PalletRecord record in session.Pallets)
            {
                if (record.IsCut && _built.TryGetValue(record.Number, out Pallet built) && built != null && !built.IsCut)
                {
                    built.SetCut(animate: true);
                }
            }

            // Tear down what the list no longer holds. The host removes a record once a pallet is bare
            // boards; every machine sweeps the scenery away on its next frame.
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

                _built[record.Number] = PalletBuilder.Build(registry.Greybox, registry.Balance, record, transform);
            }
        }

        /// <summary>The built pallet for a record, for the host to park cargo on.</summary>
        public Pallet Find(ushort number) => _built.TryGetValue(number, out Pallet pallet) ? pallet : null;
    }
}
