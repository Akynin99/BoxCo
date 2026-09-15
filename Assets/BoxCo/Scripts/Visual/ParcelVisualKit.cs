using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// What a parcel looks like: a chamfered cardboard box, a tape band over the lid and down both
    /// sides, a white label, the storage stripe across the lid and the zone tab on the front.
    ///
    /// The box is the most numerous object in the game, so this stays a handful of parts sharing cached
    /// meshes and cached materials - a hundred parcels are still a few batches. Everything gameplay
    /// reads from a distance keeps its place: stripe on the lid, tab on the front, exactly where the
    /// greybox versions were.
    /// </summary>
    public static class ParcelVisualKit
    {
        /// <summary>Builds the look under its own root and returns the body renderer for tinting.</summary>
        /// <summary>
        /// A plain sealed box. Nothing on it says what is inside or how it must be kept: GDD v2.1 §02.1
        /// makes cold, fragile and heavy invisible, readable only through the scanner and the scales,
        /// and a stripe on the lid would have given all three away for free. What stays is what a real
        /// box shows - its size, its tape, its waybill and where it is going.
        /// </summary>
        public static MeshRenderer Build(
            Transform parent, VisualTheme theme, DepotGreyboxConfig greybox,
            Vector3 size, Color zoneColor, out Transform visualRoot)
        {
            visualRoot = PartKit.VisualRoot(parent);

            float d = Mathf.Min(size.x, size.y);
            float skin = d * 0.012f;

            GameObject body = PartKit.Box(visualRoot, "Body", Vector3.zero, size,
                MaterialKit.Matte(theme.cardboard), theme.bevelSmall + d * 0.03f);

            Material tape = MaterialKit.Matte(theme.tape);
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

            // The label and the zone tab share the front face, like a waybill and a routing sticker.
            PartKit.Box(visualRoot, "Label",
                new Vector3(-size.x * 0.16f, size.y * 0.14f, size.z * 0.5f + skin * 0.5f),
                new Vector3(size.x * 0.40f, size.y * 0.30f, skin), MaterialKit.Matte(theme.label));

            PartKit.Box(visualRoot, "ZoneTab",
                new Vector3(size.x * 0.26f, size.y * 0.14f, size.z * 0.5f + skin * 0.5f),
                new Vector3(size.x * 0.20f, size.y * 0.30f, skin), MaterialKit.Matte(zoneColor));

            return body.GetComponent<MeshRenderer>();
        }
    }
}
