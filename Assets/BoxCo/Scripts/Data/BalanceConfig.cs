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

        [Header("Stack stability")]
        [Tooltip("Tallest free standing stack, in cells. A parcel on the floor has no shelf above it, so " +
                 "this is what stops players from building towers they could never reach the top of.")]
        public int floorStackMaxCells = 6;

        [Tooltip("Tilt of the bottom parcel, in degrees, past which a free standing stack topples.")]
        public float stackTiltBreakDegrees = 25f;

        [Tooltip("Collision impulse from another parcel that knocks a free standing stack apart.")]
        public float stackImpactBreakImpulse = 2.5f;

        [Tooltip("How fast a player has to be moving to knock a stack over by walking into it.")]
        public float stackBumpSpeed = 2.5f;

        [Header("Storage grid")]
        [Tooltip("Edge of one storage cell in metres. Every parcel is a whole number of cells on every axis, " +
                 "so this number scales the entire cargo scale of the game at once.")]
        public float cellSize = 0.3f;

        [Header("Parcel footprints (whole cells: x wide, y tall, z deep), indexed by ParcelSize")]
        public Vector3Int[] parcelFootprints =
        {
            new Vector3Int(1, 1, 1),
            new Vector3Int(2, 1, 2),
            new Vector3Int(2, 2, 2),
            new Vector3Int(3, 2, 3)
        };

        /// <summary>Cell footprint for a size class, with a safe fallback if the table is short.</summary>
        public Vector3Int GetParcelFootprint(ParcelSize size)
        {
            int index = (int)size;
            if (parcelFootprints == null || index < 0 || index >= parcelFootprints.Length)
            {
                Debug.LogError($"[BOXCO] No footprint authored for parcel size {size}.", this);
                return Vector3Int.one;
            }

            Vector3Int footprint = parcelFootprints[index];
            return new Vector3Int(Mathf.Max(1, footprint.x), Mathf.Max(1, footprint.y), Mathf.Max(1, footprint.z));
        }

        /// <summary>Box dimensions in metres. Always derived, never authored, so nothing can disagree.</summary>
        public Vector3 GetParcelDimensions(ParcelSize size)
        {
            Vector3Int footprint = GetParcelFootprint(size);
            return new Vector3(footprint.x, footprint.y, footprint.z) * cellSize;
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
