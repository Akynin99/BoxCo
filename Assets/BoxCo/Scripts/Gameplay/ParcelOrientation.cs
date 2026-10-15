using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The four ways a box may sit on a shelf, and which of them best keeps the side a player was
    /// looking at looking back at them.
    ///
    /// Four, not twenty-four: a box always goes down the right way up. Its lid is the face other boxes
    /// stack on, so a box laid on its side would be a hole in the middle of a rack that nothing could be
    /// built over. Turning one over in the hands to read it is free; putting it away is done properly.
    ///
    /// That leaves only the turn about the shelf's own upright, in quarters, which is what makes this an
    /// index rather than a rotation on the wire. Boxes are not square any more (GDD 02), so the turn
    /// also decides which cells a box takes: an odd quarter lays its width along the surface's depth.
    /// </summary>
    public static class ParcelOrientation
    {
        private static readonly Quaternion[] Table =
        {
            Quaternion.identity,
            Quaternion.AngleAxis(90f, Vector3.up),
            Quaternion.AngleAxis(180f, Vector3.up),
            Quaternion.AngleAxis(270f, Vector3.up)
        };

        public static int Count => Table.Length;

        /// <summary>
        /// One orientation by index, relative to the surface. Out of range answers with the square one -
        /// a byte off the wire is not to be trusted, and a box facing front is never wrong, only dull.
        /// </summary>
        public static Quaternion Get(int index) =>
            index >= 0 && index < Table.Length ? Table[index] : Quaternion.identity;

        /// <summary>
        /// A ground plan as it lies on the surface after the turn: a quarter or three quarters round
        /// swaps width and depth, a half turn changes nothing. Out of range reads as square, like Get.
        /// </summary>
        public static Vector2Int Turn(Vector2Int plan, int index) =>
            index == 1 || index == 3 ? new Vector2Int(plan.y, plan.x) : plan;

        /// <summary>
        /// Which quarter turn to put the box down at, given how it is being held and which way the player
        /// is standing. Both are in the surface's own frame, so a shelf that is not square to the world
        /// still gets a box square to the shelf.
        ///
        /// It asks the question the player would ask - which side of this box am I looking at, and which
        /// turn puts that side back towards me - rather than simply taking the smallest turn. The two
        /// agree whenever the box is anywhere near square already. They part company once it has been
        /// rolled about: the smallest turn can leave the side they were reading pointing away from them,
        /// which is the one outcome this is here to prevent.
        /// </summary>
        public static byte Nearest(Quaternion held, Vector3 toPlayer)
        {
            // Flattened onto the shelf: a quarter turn moves nothing vertically, so the up and down parts
            // of either direction are noise in this comparison.
            var flat = new Vector3(toPlayer.x, 0f, toPlayer.z);
            if (flat.sqrMagnitude < 0.0001f)
            {
                return Squarest(held);
            }

            flat.Normalize();

            // Which of the box's own sides is the one currently looking at the player.
            Vector3 facing = Quaternion.Inverse(held) * flat;
            facing.y = 0f;

            // Nothing to preserve: they are holding it lid-first, so no turn about the upright can bring
            // that face round. Stand it up with the smallest movement instead.
            if (facing.sqrMagnitude < 0.0001f)
            {
                return Squarest(held);
            }

            facing.Normalize();

            byte best = 0;
            float bestDot = float.MinValue;
            for (byte i = 0; i < Table.Length; i++)
            {
                float towards = Vector3.Dot(Table[i] * facing, flat);
                if (towards > bestDot)
                {
                    bestDot = towards;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>The quarter turn closest to how the box is already being held.</summary>
        private static byte Squarest(Quaternion held)
        {
            byte best = 0;
            float bestAngle = float.MaxValue;

            for (byte i = 0; i < Table.Length; i++)
            {
                float angle = Quaternion.Angle(held, Table[i]);
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = i;
                }
            }

            return best;
        }
    }
}
