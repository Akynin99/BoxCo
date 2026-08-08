using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// Every tunable number in one asset. No balance value may be hardcoded anywhere else - the whole
    /// point is that tuning a shift never requires touching or recompiling code.
    ///
    /// Config assets use plain public fields on purpose: they are a designer-facing blob of numbers, not
    /// a contract, and twenty read-only properties would only get in the way.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Balance Config", fileName = "BalanceConfig")]
    public sealed class BalanceConfig : ScriptableObject
    {
        [Header("Shift")]
        public float shiftLengthSeconds = 720f;
        public float truckIntervalSeconds = 90f;

        [Tooltip("How long a truck waits at the dock before leaving with whatever is still on board.")]
        public float truckStaySeconds = 45f;

        [Header("Volume")]
        [Tooltip("Parcels per shift with a single player. Four players get the four player number.")]
        public int parcelsPerShiftSolo = 35;

        public int parcelsPerShiftFourPlayers = 110;
        public int defectsPerShiftMin = 1;
        public int defectsPerShiftMax = 2;

        [Header("Payout")]
        [Tooltip("Base payout per delivered parcel, indexed by ParcelSize.")]
        public int[] payoutBySize = { 8, 12, 16, 20 };

        [Tooltip("Payout for a perishable parcel that reached its customer in time.")]
        public int payoutColdRoute = 30;

        [Header("Penalties")]
        public int penaltyWrongDestination = 25;
        public int penaltyBrokenFragile = 60;
        public int penaltyMissedDefect = 150;
        public int penaltyCustomerLeft = 15;

        [Header("Customers")]
        // Not specified in the GDD. Placeholder until the designer sets an actual patience curve.
        public float customerPatienceSeconds = 90f;

        [Header("Performance")]
        [Tooltip("Hard cap on parcels alive in the world at once. Excess stays inside truck manifests.")]
        public int maxActiveParcels = 150;

        [Header("Parcel dimensions (metres, indexed by ParcelSize)")]
        public Vector3[] parcelDimensions =
        {
            new Vector3(0.35f, 0.28f, 0.35f),
            new Vector3(0.5f, 0.4f, 0.5f),
            new Vector3(0.7f, 0.55f, 0.6f),
            new Vector3(0.95f, 0.75f, 0.8f)
        };

        /// <summary>Box dimensions for a size class, with a safe fallback if the table is short.</summary>
        public Vector3 GetParcelDimensions(ParcelSize size)
        {
            int index = (int)size;
            if (parcelDimensions == null || index < 0 || index >= parcelDimensions.Length)
            {
                Debug.LogError($"[BOXCO] No dimensions authored for parcel size {size}.", this);
                return Vector3.one * 0.5f;
            }

            return parcelDimensions[index];
        }

        /// <summary>Base payout for a size class, ignoring route bonuses and penalties.</summary>
        public int GetPayout(ParcelSize size)
        {
            int index = (int)size;
            if (payoutBySize == null || index < 0 || index >= payoutBySize.Length)
            {
                Debug.LogError($"[BOXCO] No payout authored for parcel size {size}.", this);
                return 0;
            }

            return payoutBySize[index];
        }
    }
}
