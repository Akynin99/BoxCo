using System.Collections.Generic;
using BoxCo.Net;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>Local bench presentation. Only an explicit kit request can repair shared parcel state.</summary>
    [DisallowMultipleComponent]
    public sealed class PackingBench : MonoBehaviour
    {
        public static PackingBench Instance { get; private set; }
        private readonly List<Transform> _kits = new List<Transform>();
        public StorageSurface Surface { get; private set; }
        public int KitCapacity => _kits.Count;

        public void Configure(StorageSurface surface, List<Transform> kits)
        {
            Surface = surface;
            _kits.AddRange(kits);
            for (int i = 0; i < _kits.Count; i++)
            {
                _kits[i].gameObject.AddComponent<PackingKit>().Configure(this, i);
            }
        }

        private void OnEnable() => Instance = this;
        private void OnDisable() { if (Instance == this) Instance = null; }

        public void ContentsChanged() => GameSession.Instance?.ServerInvalidateBench();

        // Multiple damaged boxes require the player to isolate the intended one instead of repairing
        // an arbitrary grid occupant. Healthy boxes can remain on the table.
        public Parcel RepairTarget()
        {
            Parcel target = null;
            if (Surface == null) return null;
            foreach (Parcel parcel in Surface.Grid.Occupants)
            {
                if (parcel == null || !parcel.IsSpoiled) continue;
                if (target != null && target != parcel) return null;
                target = parcel;
            }
            return target;
        }

        public Collider KitCollider(int index) => index >= 0 && index < _kits.Count
            ? _kits[index].GetComponent<Collider>() : null;

        private void Update()
        {
            GameSession session = GameSession.Instance;
            if (session == null) return;
            session.ServerRefreshRepairStock();
            for (int i = 0; i < _kits.Count; i++)
                _kits[i].gameObject.SetActive(session.RepairCharge(i) != 0);
        }

        /// <summary>Use the same physical targets as ordinary aiming, never a station-centre distance.</summary>
        internal static bool CanReach(NetworkPlayer player, Collider target, float reach)
        {
            if (player == null || target == null || !target.enabled || !target.gameObject.activeInHierarchy) return false;
            var balance = GameSession.Instance.Balance;
            foreach (float height in new[] { balance.playerEyeHeight, balance.crouchEyeHeight })
            {
                Vector3 eye = player.transform.position + Vector3.up * height;
                Vector3 gap = target.bounds.center - eye;
                if (gap.sqrMagnitude < 0.000001f) continue;
                if (Physics.Raycast(eye, gap.normalized, out RaycastHit hit, reach,
                    ~HeldItemView.Mask, QueryTriggerInteraction.Ignore) && hit.collider == target) return true;
            }
            return false;
        }
    }

    /// <summary>A specific visible consumable; token and bench version make old clicks expire.</summary>
    public sealed class PackingKit : MonoBehaviour, IInteractable
    {
        private PackingBench _bench;
        private int _index;
        public void Configure(PackingBench bench, int index) { _bench = bench; _index = index; }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            Parcel target = _bench.RepairTarget();
            prompt = interactor.Carrier.IsCarrying || interactor.HandsBusy ? "Для ремонта освободите руки"
                : target == null ? "Оставьте на столе одну испорченную коробку"
                : "[ЛКМ] Использовать заряд для ремонта";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            Parcel target = _bench.RepairTarget();
            if (session != null && target != null && !interactor.HandsBusy && !interactor.Carrier.IsCarrying)
                session.RequestRepair(target, _index, session.RepairCharge(_index), session.BenchVersion);
        }
    }
}
