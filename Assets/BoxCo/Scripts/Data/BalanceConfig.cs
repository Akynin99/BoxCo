using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// Every tunable number in one asset. No balance value may be hardcoded anywhere else - the whole
    /// point is that tuning a day never requires touching or recompiling code.
    ///
    /// GDD v2 has no numbers yet (§07 is explicit about it), so everything here is a placeholder tagged
    /// as ambiguity B2 in the tech plan. Two of its laws do bind this file: nothing in it may be a
    /// deadline, and nothing random it drives may lead to a penalty.
    ///
    /// Config assets use plain public fields on purpose: they are a designer-facing blob of numbers, not
    /// a contract, and twenty read-only properties would only get in the way.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Balance Config", fileName = "BalanceConfig")]
    public sealed class BalanceConfig : ScriptableObject
    {
        [Header("Multiplayer")]
        [Tooltip("Total crew size, including the host. Relay reserves the remaining connections.")]
        [Range(2, 16)]
        public int maxPlayers = 4;

        [Header("Day pacing (no deadlines - these pace presentation, they never punish)")]
        [Tooltip("The look-around beat between closing the svodka and the first client setting out. " +
                 "Pacing, not pressure: nothing is lost when it ends (placeholder B1).")]
        public float morningSeconds = 10f;

        [Tooltip("How many people stand in the active queue, the one being served included (§5.2).")]
        public int activeQueueSize = 2;

        [Tooltip("How fast a client walks up. Presentation only - the queue slot replicates, the walk " +
                 "to it is worked out on each machine.")]
        public float customerWalkSpeed = 1.6f;

        [Tooltip("Average belt travel speed in metres per second. Travel accelerates from rest; " +
                 "duration is travel distance divided by this speed.")]
        public float scannerBeltSpeed = 1.95f;

        [Tooltip("Seconds the scanner result remains visible after the parcel exits the tunnel (§02.1).")]
        public float scannerResultSeconds = 5f;

        [Tooltip("Film heaps the mobile bin holds before it must be emptied at the outdoor skip (§6).")]
        public int binCapacity = 5;

        [Header("Volume (crew-scaled: two players land between the solo and four-player numbers)")]
        [Tooltip("Parcels in day one's pallet with a single player.")]
        public int parcelsDayOneSolo = 10;

        [Tooltip("Introductory manifest and visits, independent of crew size and news.")]
        public int firstDayParcels = 6;
        public int firstDayClients = 4;
        public FirstDayProperty[] firstDayProperties =
        {
            new FirstDayProperty { id = "fragile", fragile = true },
            new FirstDayProperty { id = "heavy", heavy = true },
            new FirstDayProperty { id = "cold", storage = StorageKind.Cold }
        };

        public int parcelsDayOneFourPlayers = 26;

        [Tooltip("Extra parcels per day after the first. Volume must outgrow capacity - that is the " +
                 "game's whole pressure (GDD v2 §01).")]
        public int parcelsPerDayGrowth = 2;

        public int parcelsPerDayMax = 60;

        [Tooltip("Clients per day who bring returns rather than collect.")]
        public int bringersDayOne = 2;

        [Tooltip("One more bringer every this many days.")]
        public int bringersGrowthDays = 3;

        [Tooltip("Most boxes one bringer turns up with. They put down what fits on the counter and " +
                 "hold the rest, so a big armful is a queue that stops until the counter is cleared.")]
        public int bringerParcelsMax = 3;

        [Tooltip("Progress at which clients start coming to send parcels of their own (§05: 'открывается по " +
                 "прогрессии'). Placeholder threshold, tech plan C32.")]
        public int shipmentsUnlockProgress = 15;

        [Tooltip("Clients per day who come to send a parcel, once shipments are unlocked.")]
        public int shippersPerDay = 1;

        [Tooltip("Most boxes one sender brings.")]
        public int shipperParcelsMax = 1;

        [Header("Parcel generation")]
        [Tooltip("The six shapes of GDD §02: size in grid cells, internal class and share of the cargo. " +
                 "The day's pallet is dealt by these weights, so every shape arrives once a day is big " +
                 "enough to hold them all.")]
        public ParcelShapeEntry[] parcelShapes =
        {
            new ParcelShapeEntry { id = "cube", shape = ParcelShape.CompactCube, widthCells = 2, depthCells = 2, heightCells = 2, sizeClass = ParcelSize.Small, weight = 2f },
            new ParcelShapeEntry { id = "small", shape = ParcelShape.SmallRectangular, widthCells = 3, depthCells = 2, heightCells = 2, sizeClass = ParcelSize.Small, weight = 2f },
            new ParcelShapeEntry { id = "standard", shape = ParcelShape.Standard, widthCells = 4, depthCells = 3, heightCells = 3, sizeClass = ParcelSize.Medium, weight = 2f },
            new ParcelShapeEntry { id = "long", shape = ParcelShape.Long, widthCells = 6, depthCells = 3, heightCells = 2, sizeClass = ParcelSize.Medium, weight = 2f },
            new ParcelShapeEntry { id = "wide", shape = ParcelShape.Wide, widthCells = 8, depthCells = 6, heightCells = 4, sizeClass = ParcelSize.Large, weight = 1f },
            new ParcelShapeEntry { id = "tall", shape = ParcelShape.Tall, widthCells = 6, depthCells = 4, heightCells = 7, sizeClass = ParcelSize.Large, weight = 1f },
        };

        [Tooltip("Chance a generated parcel is fragile. No consequence until M6 - the flag exists and " +
                 "shows on the card so the language is learnable before the rule arrives.")]
        [Range(0f, 1f)]
        public float fragileChance = 0.15f;

        [Tooltip("Chance a generated parcel needs cold. There is a fridge now, and the stripe on the " +
                 "lid says which boxes belong in it, so this is a rule the player can always keep.")]
        [Range(0f, 1f)]
        public float coldChance = 0.18f;

        [Tooltip("Share of the manifest that is heavy. Invisible until the scales are used, so this is " +
                 "how often the crew pay for not weighing things.")]
        public float heavyChance = 0.22f;

        [Tooltip("How many layers below it a heavy box crushes before it stops, one per night (§03).")]
        public int heavyCrushLayers = 2;

        [Header("Damage")]
        [Tooltip("Packing kits on the bench shelf on the first morning. Nothing refills them: every " +
                 "kit after these is bought from the ledger at night (GDD v2.2 §03, §04).")]
        public int startingKits = 3;

        [Tooltip("Charged the moment a parcel is spoiled by us. This is a buyout, not a fine: the " +
                 "aggregator will not take back what we broke, so we pay for it and it becomes ours.")]
        public int penaltySpoiled = 40;

        [Tooltip("Paid for discarding a spoiled parcel in a rubbish container. A pittance - it is a way to get " +
                 "the floor back, never a way to earn.")]
        public int utiliserPay = 3;

        [Tooltip("Reputation lost when a spoiled parcel is handed to a client anyway. Allowed on " +
                 "purpose: fix it, refuse them, or give them the dented one and wear it (GDD v2 §05).")]
        public int reputationSpoiledHandover = 2;

        [Tooltip("Radius of the puddle the wet leaves when it reaches a surface, in metres. GDD v2.1 §03 " +
                 "says one metre across.")]
        public float puddleRadius = 0.5f;

        [Tooltip("How long the mop has to be held on a puddle to clear it. An action's length, never " +
                 "a deadline - nothing is lost while it is being cleaned.")]
        public float puddleCleanSeconds = 1.6f;

        [Header("Money (we are a ПВЗ: commission per handed-over parcel; the only minus is a buyout)")]
        [Tooltip("Commission per parcel a client collected, indexed by the shape's internal class " +
                 "(Small, Medium, Large). The class is never shown; paying by it is tech plan C37.")]
        public int[] commissionBySize = { 6, 9, 14 };

        [Tooltip("Paid per outbound parcel the evening vehicle carries away.")]
        public int shippedPayPerParcel = 4;

        [Header("Progress and reputation")]
        [Tooltip("Progress per handled parcel - collected or shipped. Progress only ever goes up.")]
        public int progressPerParcel = 1;

        [Tooltip("Reputation lost when a player refuses a client (the E key).")]
        public int reputationRefuseStep = 1;

        [Tooltip("Reputation gained for a day with zero refusals.")]
        public int reputationCleanDayBonus = 1;

        [Header("The vehicle")]
        [Tooltip("How long the vehicle takes to drive in and to pull away. Pure theatre - nothing is " +
                 "scored during either - but it is also the only moment the crew sees the evening begin.")]
        public float truckArrivalSeconds = 4f;

        public float truckDepartureSeconds = 3.5f;

        [Header("Garage gate proximity")]
        public float gateOpenDistance = 3.5f;
        public float gateCloseDistance = 5f;
        public float gateCloseDelaySeconds = 5f;
        public float gateMinimumOpenSeconds = 5f;
        public float gateMoveSeconds = 0.8f;

        [Header("The pallet")]
        [Tooltip("Edge of the square pallet base, in cells. The manifest is stood on it in towers, so " +
                 "this and the height together decide how much one pallet can bring.")]
        public int palletCells = 15;

        [Tooltip("How tall the load may be, in cells - the film's height. Twenty-three cells of 0.1 m is " +
                 "a pallet a player can see over the top of.")]
        public int palletHeightCells = 23;

        [Header("Performance")]
        [Tooltip("Hard cap on parcels alive in the world at once.")]
        public int maxActiveParcels = 150;

        [Header("Stack stability")]
        [Tooltip("Tallest free standing stack, in cells. A parcel on the floor has no shelf above it, " +
                 "so this is what stops towers nobody could reach the top of.")]
        public int floorStackMaxCells = 15;

        [Tooltip("Tilt of the bottom parcel, in degrees, past which a free standing stack topples.")]
        public float stackTiltBreakDegrees = 25f;

        [Tooltip("Collision impulse from another parcel that knocks a free standing stack apart.")]
        public float stackImpactBreakImpulse = 2.5f;

        [Tooltip("How fast a player has to be moving to knock a stack over by walking into it.")]
        public float stackBumpSpeed = 2.5f;

        [Header("The fitting room (GDD v2.1 §05)")]
        [Tooltip("How long a client spends behind the closed door. Theatre of a fixed length like the " +
                 "vehicles, not a deadline: nothing can be lost while it runs and nobody is waiting on it.")]
        public float fittingSeconds = 6f;

        [Tooltip("How often a client keeps what they came for. The rest change their mind, which costs " +
                 "nobody anything - §04 allows randomness exactly where it cannot become a penalty.")]
        [Range(0f, 1f)]
        public float clientKeepChance = 0.72f;

        [Header("Marking (GDD v2.1 §02.1)")]
        [Tooltip("Drawings on the stamp's drum. §02.1 wants always enough for the properties of the " +
                 "current stage plus a few of the player's own (tech plan C6).")]
        public int stampSlots = 4;

        [Tooltip("Technical ceiling for marks and smudges per parcel, clamped to 1024 for bounded " +
                 "late-join traffic and decal geometry. Existing marks are never evicted.")]
        public int stampPrintsPerParcel = 1024;

        [Tooltip("Linear eraser width in drawing pixels. Four makes a 4 by 4 pixel eraser on the 32 by 32 mask.")]
        public float stampEraserWidth = 4f;

        [Tooltip("Base side length of a printed mark as a fraction of the box's smallest side, before stampPrintScale.")]
        public float stampPrintSize = 0.33f;

        [Tooltip("Linear multiplier for the printed mark. Two doubles its side to 0.66 of the box's smallest side.")]
        public float stampPrintScale = 2f;

        [Tooltip("How close the rag has to be aimed to catch a mark, as a fraction of the print's size.")]
        public float stampWipeRadius = 0.9f;

        [Header("The player (GDD v2.1 §10)")]
        [Tooltip("Standing height in metres. The character controller's capsule.")]
        public float playerHeight = 1.8f;

        [Tooltip("Camera height from the floor. Lower than the top of the head, as eyes are.")]
        public float playerEyeHeight = 1.70f;

        [Tooltip("Capsule height while crouching, in metres.")]
        public float crouchHeight = 1.15f;

        [Tooltip("Eye height while crouching, in metres.")]
        public float crouchEyeHeight = 1.02f;

        [Tooltip("Walking speed while crouching, in m/s.")]
        public float crouchSpeed = 1.4f;

        [Tooltip("Seconds for the camera and visible body to settle into or out of a crouch.")]
        public float crouchBlendSeconds = 0.15f;

        [Tooltip("Walking speed, m/s.")]
        public float walkSpeed = 2.5f;

        [Tooltip("Walking speed while carrying an L box, m/s. The only thing size does to movement.")]
        public float walkSpeedCarryingLarge = 2f;

        [Tooltip("Running speed, m/s. Not in the GDD's control scheme (tech plan C7) - an accessibility " +
                 "extra over a shift's worth of walking, and one line to remove if it is unwanted.")]
        public float sprintSpeed = 6.3f;

        [Tooltip("How far the player can reach, in metres.")]
        public float interactReach = 1.8f;

        [Tooltip("How far away a piece of furniture may be set down while it is being moved at night. " +
                 "Longer than an arm: a rack is placed from across the aisle, not from a metre away.")]
        public float furnitureReach = 4f;

        [Header("Camera and head (§10)")]
        [Tooltip("Maximum head yaw to the left of the body, in degrees.")]
        public float headYawLeft = 80f;

        [Tooltip("Maximum head yaw to the right of the body, in degrees.")]
        public float headYawRight = 80f;

        [Tooltip("Maximum upward head pitch, in degrees.")]
        public float headPitchUp = 60f;

        [Tooltip("Maximum downward head pitch, in degrees.")]
        public float headPitchDown = 70f;

        [Tooltip("How quickly a moving body faces the camera's horizontal heading, in degrees per second (C90).")]
        public float bodyTurnDegreesPerSecond = 540f;

        [Tooltip("Time for small mouse movements to settle, in seconds (C90).")]
        public float headLookSmoothSeconds = 0.035f;

        [Tooltip("Time for remote head poses to settle between network updates (C90).")]
        public float remoteHeadSmoothSeconds = 0.10f;

        [Tooltip("Minimum interval between head aim updates to the host, in seconds (C91).")]
        public float headAimSendInterval = 0.05f;

        [Header("The jack: working camera and look (GDD §10.2)")]
        [Tooltip("The working camera is this share of the character's height above the normal eye (§10.2: 0.14 × H).")]
        public float jackCameraRaise = 0.14f;

        [Tooltip("The working camera is this share of the character's height back from the handle (§10.2: 0.20 × H).")]
        public float jackCameraBack = 0.20f;

        [Tooltip("The working camera's starting pitch, degrees down (§10.2: about 10°).")]
        public float jackCameraPitch = 10f;

        [Tooltip("How far the look turns either side of the jack frame, degrees (§10.2: 45° left and right).")]
        public float jackLookYaw = 45f;

        [Tooltip("How far the look goes up from the working pitch, degrees (§10.2: about 30°).")]
        public float jackLookUp = 30f;

        [Tooltip("How far the look goes down from the working pitch, degrees (§10.2: about 45°).")]
        public float jackLookDown = 45f;

        [Tooltip("Taking or letting go of the handle: how long the body and the camera take to get there, " +
                 "seconds (§10.2: about 0.2 s).")]
        public float jackModeBlendSeconds = 0.2f;

        [Header("The jack: forks and getting under a pallet (GDD §10.2)")]
        [Tooltip("Wheel notches up from the bottom to transport height (§10.2: exactly three on the manual jack).")]
        public int jackPumpsToLift = 3;

        [Tooltip("Maximum approach angle for fork alignment assistance, degrees.")]
        public float jackAssistAngle = 38f;

        [Tooltip("...and only this close to centred, as a share of the load's width.")]
        public float jackAssistLateral = 0.30f;

        [Tooltip("How far before the fork tips reach the load the help starts, metres. Not in the GDD (C121).")]
        public float jackAssistReach = 0.4f;

        [Tooltip("How quickly the help straightens and centres, per metre driven: the share corrected over a " +
                 "metre is 1 - e^-gain. Not in the GDD (C121).")]
        public float jackAssistGain = 2.5f;

        [Tooltip("Properly under a load - the click, the glow, and the first pump takes it: no more than this " +
                 "far off straight, degrees. Not in the GDD (C121).")]
        public float jackAttachAngle = 30f;

        [Tooltip("...no more than this far off centre, metres (C121).")]
        public float jackAttachLateral = 0.18f;

        [Tooltip("...and no more than this short of fully in, metres (C121).")]
        public float jackAttachDepth = 0.26f;

        [Tooltip("How far one pump raises the forks, metres; transport height is this times the pumps. " +
                 "Not in the GDD (C121).")]
        public float jackForkStep = 0.03f;

        [Tooltip("How long the forks take to sink from transport height to the bottom, seconds. Not in the GDD (C121).")]
        public float jackLowerSeconds = 1.2f;

        [Header("The jack: motion (GDD §10.2; numbers are placeholders, C121)")]
        [Tooltip("Rolling speed pushing the handle (W), m/s.")]
        public float jackPushSpeed = 1.3f;

        [Tooltip("Rolling speed pulling the handle (S), m/s.")]
        public float jackPullSpeed = 1.0f;

        [Tooltip("How quickly the jack gets up to speed and stops, m/s².")]
        public float jackAcceleration = 5f;

        [Tooltip("How far the handle swings either side of the frame, degrees.")]
        public float jackSteerMax = 60f;

        [Tooltip("How fast the handle swings while A or D is held, degrees per second.")]
        public float jackSteerRate = 120f;

        [Header("The jack: shape (metres from the caster under the handle base; model and motion share it)")]
        [Tooltip("Where the forks begin: the carriage face, which a load's near edge rests against.")]
        public float jackForkStart = 0.30f;

        public float jackForkLength = 1.5f;

        [Tooltip("Caster to the rollers near the fork tips: the pivot model's wheelbase.")]
        public float jackWheelbase = 1.7f;

        [Tooltip("How far behind the caster the grip is, and how high.")]
        public float jackHandleReach = 0.45f;

        public float jackHandleHeight = 1.0f;

        [Tooltip("How far behind the grip the driver's feet are.")]
        public float jackStandDistance = 0.35f;

        [Header("The jack: network and what others see")]
        [Tooltip("Time for a watched jack to settle on each new pose from the host, seconds.")]
        public float jackRemoteSmoothSeconds = 0.1f;

        [Tooltip("The driver's own jack is put back on the host's pose when the two are this far apart, metres " +
                 "- only when the host refused a pose (C120).")]
        public float jackSnapDistance = 0.75f;

        [Tooltip("Slack on the host's speed check of the driver's poses: 1 is exactly the top speed.")]
        public float jackPoseSlack = 1.5f;

        [Tooltip("How far a driver's arms are raised forward to the handle, as other players see them, degrees.")]
        public float jackDriverArmPitch = 40f;

        [Header("Throwing (GDD v2.1 §10.1)")]
        [Tooltip("The drop key pressed for less than this is a release - the item leaves the hands and " +
                 "falls - and held longer it is a throw wind-up (§10: 0.25 s, to be tuned after the tests).")]
        public float dropTapSeconds = 0.25f;

        [Tooltip("How long the throw key is held to reach full power, in seconds, counted from the end of " +
                 "the tap.")]
        public float throwChargeSeconds = 0.85f;

        [Tooltip("Launch speed of an ordinary box at no charge and at full charge, m/s.")]
        public float throwSpeedMin = 2.5f;

        public float throwSpeedMax = 9f;

        [Tooltip("Mass of an ordinary box. Size and weight are unrelated (§02.1), so this does not " +
                 "vary by size - only the heavy property will, once the scales arrive.")]
        public float parcelMass = 8f;

        [Tooltip("What the heavy property multiplies mass by. A heavy box is thrown, but not far.")]
        public float heavyMassFactor = 3.5f;

        [Tooltip("Of the throw's speed, how much the boxes riding on top inherit when a stack is thrown.")]
        public float stackThrowInherit = 0.45f;

        [Tooltip("How widely the top boxes of a thrown stack scatter, m/s sideways.")]
        public float stackThrowScatter = 1.6f;

        /// <summary>
        /// What one box weighs. Size is not part of it by design: §02.1 makes weight a hidden property
        /// that cannot be read off the model, which is the whole reason the scales exist.
        /// </summary>
        public float GetParcelMass(bool heavy) => parcelMass * (heavy ? Mathf.Max(1f, heavyMassFactor) : 1f);

        /// <summary>
        /// Launch speed for a given charge and mass. Heavier boxes leave the hands slower, so weight is
        /// read in how far a thrown box lands rather than in a number - which is the point of hiding it.
        /// </summary>
        public float ThrowSpeed(float charge, float mass)
        {
            float speed = Mathf.Lerp(throwSpeedMin, throwSpeedMax, Mathf.Clamp01(charge));
            return speed * Mathf.Clamp(parcelMass / Mathf.Max(0.01f, mass), 0.25f, 1f);
        }

        [Header("Storage grid")]
        [Tooltip("Edge of one storage cell in metres - the 10 cm placement grid of GDD §06. Every shape " +
                 "and every surface is a whole number of these.")]
        public float cellSize = 0.1f;

        [Tooltip("Highest a surface may be, in metres from the floor, for anything to be put on it (§06). " +
                 "Measured to the surface - the top of a shelf or of a box - not to what goes on it, so a box " +
                 "whose top ends above this takes nothing on top of it.")]
        public float maxSupportHeight = 1.7f;

        [Header("The shop (the ledger on the base desk, at night; GDD v2.2 §04: kits always, at a fixed price)")]
        [Tooltip("Every line the ledger offers, in ledger order. The network sends the index; ids are for " +
                 "saves. Prices and thresholds are placeholders (tech plan C25).")]
        public ShopEntry[] shop =
        {
            new ShopEntry { id = "kit", title = "Набор для перепаковки", kind = EquipmentKind.PackingKit, price = 25, progressRequired = 0, maxOwned = 0 },
            new ShopEntry { id = "rack", title = "Стеллаж", kind = EquipmentKind.Rack, price = 120, progressRequired = 0, maxOwned = 4 },
            new ShopEntry { id = "fridge", title = "Холодильник", kind = EquipmentKind.Fridge, price = 300, progressRequired = 12, maxOwned = 1 },
            new ShopEntry { id = "cabin", title = "Вторая примерочная", kind = EquipmentKind.FittingCabin, price = 220, progressRequired = 18, maxOwned = 2 },
        };

        /// <summary>The table row for a shape, matched by its shape rather than by its place in the list.</summary>
        public bool TryGetShape(ParcelShape shape, out ParcelShapeEntry entry)
        {
            if (parcelShapes != null)
            {
                foreach (ParcelShapeEntry row in parcelShapes)
                {
                    if (row.shape == shape)
                    {
                        entry = row;
                        return true;
                    }
                }
            }

            entry = default;
            return false;
        }

        /// <summary>
        /// Size in cells: x wide, y tall, z deep - the order a Unity box is measured in. A shape missing
        /// from the table is one cell each way and an error, so a typo in the asset is loud but not fatal.
        /// </summary>
        public Vector3Int GetParcelFootprint(ParcelShape shape)
        {
            if (!TryGetShape(shape, out ParcelShapeEntry entry))
            {
                Debug.LogError($"[BOXCO] No size authored for parcel shape {shape}.", this);
                return Vector3Int.one;
            }

            return new Vector3Int(
                Mathf.Max(1, entry.widthCells), Mathf.Max(1, entry.heightCells), Mathf.Max(1, entry.depthCells));
        }

        /// <summary>Box dimensions in metres. Always derived, never authored, so nothing can disagree.</summary>
        public Vector3 GetParcelDimensions(ParcelShape shape)
        {
            return (Vector3)GetParcelFootprint(shape) * cellSize;
        }

        /// <summary>The internal class of a shape. Only the commission and the carrying speed may ask.</summary>
        public ParcelSize GetSizeClass(ParcelShape shape)
        {
            return TryGetShape(shape, out ParcelShapeEntry entry) ? entry.sizeClass : ParcelSize.Medium;
        }

        /// <summary>Commission for a size class, with a safe fallback if the table is short.</summary>
        public int GetCommission(ParcelSize size)
        {
            int index = (int)size;
            if (commissionBySize == null || index < 0 || index >= commissionBySize.Length)
            {
                Debug.LogError($"[BOXCO] No commission authored for parcel size {size}.", this);
                return 0;
            }

            return commissionBySize[index];
        }
    }
}
