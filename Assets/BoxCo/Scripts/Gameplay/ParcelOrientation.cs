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
        /// The four quarter turns, nearest first, to try when putting the box down (§10): the turn closest
        /// to how it is held, then the next closest, and so on. `held` and `toPlayer` are in the surface's
        /// own frame, so a shelf that is not square to the world still gets a box square to the shelf.
        ///
        /// "How it is held" is worked out the way the player would see it: which side of this box is
        /// looking at me, and which turn puts that side back towards me. That agrees with the smallest turn
        /// whenever the box is anywhere near square already; once it has been rolled about, the smallest
        /// turn can leave the side they were reading pointing away, which is the outcome this prevents.
        /// Ties go to the lower index, so the order is the same on every machine.
        /// </summary>
        public static void Rank(Quaternion held, Vector3 toPlayer, byte[] into)
        {
            float wanted = WantedTurn(held, toPlayer);

            for (byte i = 0; i < Table.Length; i++)
            {
                // Insertion by distance from the wanted angle: four entries, no allocation.
                float distance = Mathf.Abs(Mathf.DeltaAngle(90f * i, wanted));
                int at = i;
                while (at > 0 && Mathf.Abs(Mathf.DeltaAngle(90f * into[at - 1], wanted)) > distance + 0.001f)
                {
                    into[at] = into[at - 1];
                    at--;
                }

                into[at] = i;
            }
        }

        /// <summary>The turn the player is asking for, in degrees about the upright; not yet a quarter.</summary>
        private static float WantedTurn(Quaternion held, Vector3 toPlayer)
        {
            // Flattened onto the shelf: a quarter turn moves nothing vertically, so the up and down parts
            // of either direction are noise in this comparison.
            var flat = new Vector3(toPlayer.x, 0f, toPlayer.z);
            if (flat.sqrMagnitude >= 0.0001f)
            {
                flat.Normalize();

                // Which of the box's own sides is the one currently looking at the player.
                Vector3 facing = Quaternion.Inverse(held) * flat;
                facing.y = 0f;

                if (facing.sqrMagnitude >= 0.0001f)
                {
                    // Table[i] * facing has to point back at the player.
                    return Vector3.SignedAngle(facing, flat, Vector3.up);
                }
            }

            // Nothing to preserve: they are holding it lid-first, so no turn about the upright can bring
            // a side round. Stand it up with the smallest movement from how it lies.
            Vector3 heading = held * Vector3.forward;
            heading.y = 0f;
            if (heading.sqrMagnitude < 0.0001f)
            {
                heading = held * Vector3.right;
                heading.y = 0f;
            }

            return heading.sqrMagnitude < 0.0001f ? 0f : Vector3.SignedAngle(Vector3.forward, heading, Vector3.up);
        }
    }
}
