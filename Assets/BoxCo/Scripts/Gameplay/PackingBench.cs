using System.Collections.Generic;
using FishNet;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The bench spoiled cargo is put back together on, and the pile of packing kits that pays for it.
    ///
    /// A kit is a thing on a table rather than a number in a corner of the screen, so "three repairs
    /// left" is something the crew can see across the room and argue about. Putting a broken box down
    /// here spends one; putting a whole box down here does nothing but take up the bench.
    ///
    /// The repair itself is host business - it changes a parcel's state - but the bench is scenery every
    /// machine builds, and the kits it shows are read straight off the session's replicated count.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PackingBench : MonoBehaviour
    {
        public static PackingBench Instance { get; private set; }

        private readonly List<Parcel> _scratch = new List<Parcel>();
        private readonly List<Transform> _kits = new List<Transform>();
        private StorageSurface _surface;

        public void Configure(StorageSurface surface, List<Transform> kits)
        {
            _surface = surface;
            _kits.Clear();
            _kits.AddRange(kits);
        }

        private void OnEnable() => Instance = this;

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>How many kits the bench can show. The session decides how many are actually left.</summary>
        public int KitCapacity => _kits.Count;

        private void Update()
        {
            GameSession session = GameSession.Instance;
            if (session == null || _surface == null)
            {
                return;
            }

            // The pile shrinks as the day's kits are spent. Read rather than counted down locally, so
            // every machine shows the same table.
            for (int i = 0; i < _kits.Count; i++)
            {
                if (_kits[i] != null)
                {
                    _kits[i].gameObject.SetActive(i < session.KitsLeft);
                }
            }

            if (!InstanceFinder.IsServerStarted)
            {
                return;
            }

            // Anything broken standing on the bench gets mended, one kit each, oldest first by the order
            // the grid hands them back. Nothing is pressed: putting it down is the whole instruction.
            _scratch.Clear();
            _scratch.AddRange(_surface.Grid.Occupants);
            foreach (Parcel parcel in _scratch)
            {
                if (parcel != null && parcel.IsSpoiled)
                {
                    session.ServerRestoreOnBench(parcel);
                }
            }

            _scratch.Clear();
        }
    }

    /// <summary>
    /// The chute hopeless cargo goes down.
    ///
    /// It takes only what is already broken - there is no way to throw away good stock by accident - and
    /// pays a pittance for it. That is the honest trade the GDD asks for: floor space against money,
    /// where the money is never worth having and the space always is.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Utiliser : MonoBehaviour, IInteractable
    {
        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = null;
            Parcel carried = interactor.Carrier.Carried;
            if (carried == null)
            {
                prompt = "Утилизатор — для испорченного";
                return true;
            }

            if (!carried.IsSpoiled)
            {
                prompt = "Целое выбрасывать незачем";
                return true;
            }

            if (carried.StackedCount > 0)
            {
                prompt = "Сначала снять то, что сверху";
                return true;
            }

            prompt = "[ЛКМ] Выбросить";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            Parcel carried = interactor.Carrier.Carried;
            if (carried != null && carried.IsSpoiled && carried.StackedCount == 0)
            {
                GameSession.Instance?.RequestUtilise(carried);
            }
        }
    }
}
