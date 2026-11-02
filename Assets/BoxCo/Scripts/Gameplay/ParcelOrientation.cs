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

        /// <summary>Nearest upright quarter-turn in surface coordinates. Ties use the lower index.</summary>
        public static void Rank(Quaternion held, byte[] into)
        {
            for (byte i = 0; i < Table.Length; i++)
            {
                float distance = Quaternion.Angle(held, Table[i]);
                int at = i;
                while (at > 0 && Quaternion.Angle(held, Table[into[at - 1]]) > distance + 0.001f)
                {
                    into[at] = into[at - 1];
                    at--;
                }
                into[at] = i;
            }
        }
    }
}
