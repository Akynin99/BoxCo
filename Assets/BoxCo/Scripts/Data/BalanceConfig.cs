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
        [Tooltip("Hard end of the day. The truck leaves on its own when this runs out, so a crew that never " +
                 "presses the dispatch button still gets a report.")]
        public float shiftLengthSeconds = 720f;

        [Header("The truck")]
        [Tooltip("How many destinations one truck visits. Rolled fresh every day from the remote " +
                 "destinations, so a parcel may have to wait for a shift whose route includes its town.")]
        public int truckRoutesMin = 1;

        public int truckRoutesMax = 2;

        [Tooltip("How long the truck takes to drive in and to pull away. Pure theatre - nothing is scored " +
                 "during either - but it is also the only moment the crew can see the day begin.")]
        public float truckArrivalSeconds = 4f;

        public float truckDepartureSeconds = 3.5f;

        [Header("The mail car")]
        [Tooltip("How long the car spends slowing down once the shift is started. The journey outside the " +
                 "windows eases to a stop over exactly this long, and the door opens at the end.")]
        public float trainArrivalSeconds = 5f;

        [Tooltip("How fast the world slides past the windows while the crew is still choosing.")]
        public float trainCruiseSpeed = 14f;

        [Tooltip("How hard the empty car accelerates away once the last player steps off.")]
        public float trainDepartAcceleration = 3.5f;

        [Header("Volume")]
        [Tooltip("Parcels in the truck with a single player. Four players get the four player number. " +
                 "Whatever does not fit on the bed is not loaded, so this is a target rather than a promise.")]
        public int parcelsPerShiftSolo = 14;

        public int parcelsPerShiftFourPlayers = 45;
        [Tooltip("How many parcels in one truckload are broken. Rolled onto ordinary types at spawn: a " +
                 "defect is a property of the box in front of you, never of a kind of box.")]
        public int defectsPerShiftMin = 1;

        public int defectsPerShiftMax = 2;

        [Tooltip("Chance that a parcel handed in over the counter is broken. The second door for defects, " +
                 "and the nastier one - nobody vouched for what a stranger put on the counter.")]
        [Range(0f, 1f)]
        public float postedDefectChance = 0.08f;

        [Tooltip("Test aid: the first truck of a session carries one of every defect there is, ignoring the " +
                 "counts above. Turn it off to play the shift as it is meant to be balanced.")]
        public bool firstShiftHasEveryDefect = true;

        [Header("Payout")]
        [Tooltip("Base payout per parcel, indexed by ParcelSize. Paid when a customer collects it, and " +
                 "again in the other direction when the truck carries one away to the right town.")]
        public int[] payoutBySize = { 8, 12, 16, 20 };

        [Tooltip("Payout for a perishable parcel that reached its customer in time.")]
        public int payoutColdRoute = 30;

        [Header("Penalties")]
        [Tooltip("Charged once, when a truck leaves carrying a parcel for a town it is not visiting. The " +
                 "parcel itself is not lost - a later truck brings it back to be shipped properly.")]
        public int penaltyWrongDestination = 25;

        public int penaltyBrokenFragile = 60;
        public int penaltyMissedDefect = 150;
        public int penaltyCustomerLeft = 15;

        [Tooltip("Sending a customer away because their parcel cannot be found. Cheaper than making them " +
                 "wait out their patience - being told is better than being ignored - but never free, or " +
                 "clearing the queue would beat serving it.")]
        public int penaltyTurnedAway = 10;

        [Header("Customers")]
        // Not specified in the GDD. Placeholder until the designer sets an actual patience curve.
        public float customerPatienceSeconds = 90f;

        [Tooltip("Gap between arrivals. The queue is what makes the window a bottleneck, so this and the " +
                 "queue length together decide whether sorting or serving is the harder job.")]
        public float customerIntervalSeconds = 14f;

        [Tooltip("How many customers can be at one window at once, the one being served included.")]
        public int customerQueueMax = 4;

        [Tooltip("How fast a customer walks up to the window. Presentation only - where they belong in the " +
                 "queue replicates, the walk to it is worked out on each machine.")]
        public float customerWalkSpeed = 1.6f;

        [Tooltip("Most parcels one person turns up to post. They put down what fits on the counter and hold " +
                 "the rest, so a big armful is a queue that stops moving until the counter is cleared.")]
        public int customerPostParcelsMax = 3;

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
