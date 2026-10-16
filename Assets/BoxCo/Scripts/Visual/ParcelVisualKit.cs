using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// What a parcel looks like: a chamfered cardboard box, a tape band over the lid and down both
    /// sides.
    ///
    /// The box is the most numerous object in the game, so this stays a handful of parts sharing cached
    /// meshes and cached materials - a hundred parcels are still a few batches. Everything gameplay
    /// reads from a distance is the box's shape and condition.
    /// </summary>
    public static class ParcelVisualKit
    {
        /// <summary>
        /// A plain sealed box. Nothing on it says what is inside or how it must be kept: GDD v2.1 §02.1
        /// makes cold, fragile and heavy invisible, readable only through the scanner and the scales,
        /// and a stripe on the lid would have given all three away for free. What stays is what a real
        /// box shows - its size and its tape.
        /// </summary>
        public static MeshRenderer Build(
            Transform parent, VisualTheme theme, Vector3 size, out Transform visualRoot)
        {
            visualRoot = PartKit.VisualRoot(parent);

            float d = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            float skin = d * 0.012f;
            float bevel = Mathf.Min(d * 0.12f, theme.bevelSmall + d * 0.06f);

            GameObject body = PartKit.Box(visualRoot, "Body", Vector3.zero, size,
                MaterialKit.Matte(theme.cardboard), bevel);

            Material tape = MaterialKit.Tape(theme.tape);
            float tapeW = size.x * 0.16f;

            // One band of tape, over the lid and wrapped down both open ends - the way a real box is
            // sealed, and an orientation cue for free: the band always runs across X.
            PartKit.Box(visualRoot, "Tape_Top",
                new Vector3(0f, size.y * 0.5f + skin * 0.5f, 0f),
                new Vector3(tapeW, skin, size.z * 0.98f), tape);

            PartKit.Box(visualRoot, "Tape_Front",
                new Vector3(0f, size.y * 0.18f, size.z * 0.5f + skin * 0.5f),
                new Vector3(tapeW, size.y * 0.62f, skin), tape);

            PartKit.Box(visualRoot, "Tape_Back",
                new Vector3(0f, size.y * 0.18f, -(size.z * 0.5f + skin * 0.5f)),
                new Vector3(tapeW, size.y * 0.62f, skin), tape);

            return body.GetComponent<MeshRenderer>();
        }

        public static Color Cardboard(VisualTheme theme, int objectId)
        {
            uint hash = unchecked((uint)objectId * 2246822519u);
            hash ^= hash >> 15;
            hash = unchecked(hash * 3266489917u);
            hash ^= hash >> 16;
            return (hash % 3u) switch
            {
                0 => theme.cardboardLight,
                1 => theme.cardboard,
                _ => theme.cardboardDark
            };
        }

        public static void SetShape(Transform root, Vector3 size, VisualTheme theme, bool crushed)
        {
            if (root == null)
            {
                return;
            }

            float d = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            float bevel = Mathf.Min(d * 0.12f, theme.bevelSmall + d * 0.06f);
            float skin = d * 0.012f;
            float tapeWidth = size.x * 0.16f;
            root.Find("Body").GetComponent<MeshFilter>().sharedMesh = crushed
                ? MeshKit.CrushedBox(size, bevel)
                : MeshKit.Box(size, bevel);

            foreach (string part in new[] { "Tape_Top", "Tape_Front", "Tape_Back" })
            {
                Transform tape = root.Find(part);
                MeshFilter filter = tape.GetComponent<MeshFilter>();
                Vector3 tapeSize = part == "Tape_Top"
                    ? new Vector3(tapeWidth, skin, size.z * 0.98f)
                    : new Vector3(tapeWidth, size.y * 0.62f, skin);
                filter.sharedMesh = crushed
                    ? MeshKit.CrushedPart(tapeSize, tape.localPosition, size, 0f)
                    : MeshKit.Box(tapeSize, 0f);
            }
        }
    }
}
