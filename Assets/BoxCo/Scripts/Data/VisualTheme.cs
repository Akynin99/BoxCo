using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// The one palette and the visual rules every procedural model is built from.
    ///
    /// One asset rather than colours scattered through the builders, for the same reason the UI palette
    /// is one block at the top of one USS file: looking like one game is a property of a list short
    /// enough to read, and restyling the whole world should be editing this asset, not hunting code.
    ///
    /// The arrays exist for controlled variety - a tree picks one of three greens, a customer one of six
    /// outfits - and everything picks by seed, never by Random, so every machine builds the same world.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Visual Theme", fileName = "VisualTheme")]
    public sealed class VisualTheme : ScriptableObject
    {
        [Header("Bevels (the whole low-poly look is soft edges on simple shapes)")]
        [Tooltip("Edge chamfer on small props: parcels, kits, buttons.")]
        public float bevelSmall = 0.02f;

        [Tooltip("Edge chamfer on furniture and vehicles.")]
        public float bevelMedium = 0.05f;

        [Header("Cardboard and packaging")]
        public Color cardboard = new Color(0.76f, 0.60f, 0.42f);
        public Color cardboardLight = new Color(0.82f, 0.68f, 0.51f);
        public Color cardboardDark = new Color(0.62f, 0.47f, 0.32f);
        public Color[] parcelShapeColors =
        {
            new Color(0.96f, 0.82f, 0.53f),
            new Color(0.88f, 0.51f, 0.25f),
            new Color(0.66f, 0.34f, 0.20f),
            new Color(0.93f, 0.65f, 0.29f),
            new Color(0.70f, 0.27f, 0.22f),
            new Color(0.91f, 0.61f, 0.50f)
        };

        public Color ParcelColor(ParcelShape shape)
        {
            int index = (int)shape;
            return parcelShapeColors != null && index >= 0 && index < parcelShapeColors.Length
                ? parcelShapeColors[index] : cardboard;
        }

        public Color cardboardWet = new Color(0.32f, 0.30f, 0.27f);
        public Color cardboardWetStreak = new Color(0.19f, 0.18f, 0.17f);
        public Color tape = new Color(0.87f, 0.82f, 0.70f);
        public Color tapeWet = new Color(0.62f, 0.58f, 0.48f);
        public Color printInk = new Color(0.10f, 0.09f, 0.08f);
        [Tooltip("Colour of a wiped print on the three dry cardboard tints.")]
        public Color smudgeColor = new Color(0.3f, 0.25f, 0.2f);
        [Tooltip("Colour of a wiped print on wet cardboard, lighter so it remains visible.")]
        public Color smudgeWetColor = new Color(0.58f, 0.49f, 0.39f);
        [Tooltip("Peak opacity of the ragged stain left by a wiped print.")]
        [Range(0f, 1f)] public float smudgeOpacity = 0.65f;
        public Color label = new Color(0.93f, 0.91f, 0.85f);

        [Header("Structures and machines")]
        public Color metal = new Color(0.63f, 0.66f, 0.70f);
        public Color metalDark = new Color(0.36f, 0.39f, 0.44f);
        public Color wood = new Color(0.55f, 0.42f, 0.28f);
        public Color rubber = new Color(0.16f, 0.16f, 0.18f);
        public Color glass = new Color(0.62f, 0.78f, 0.86f);
        public Color headlight = new Color(1.0f, 0.95f, 0.75f);

        [Header("Paint accents")]
        public Color paintRed = new Color(0.78f, 0.30f, 0.26f);
        public Color paintGreen = new Color(0.38f, 0.62f, 0.40f);
        public Color paintBlue = new Color(0.32f, 0.50f, 0.68f);
        public Color paintYellow = new Color(0.88f, 0.72f, 0.30f);
        public Color hazard = new Color(0.90f, 0.75f, 0.25f);
        public Color hazardDark = new Color(0.20f, 0.20f, 0.22f);

        [Header("Landscape")]
        public Color asphalt = new Color(0.33f, 0.34f, 0.36f);
        public Color grass = new Color(0.48f, 0.62f, 0.38f);
        public Color earth = new Color(0.52f, 0.44f, 0.34f);
        public Color trunk = new Color(0.42f, 0.32f, 0.24f);
        public Color rock = new Color(0.55f, 0.54f, 0.52f);
        public Color mountain = new Color(0.47f, 0.50f, 0.58f);
        public Color mountainSnow = new Color(0.92f, 0.94f, 0.97f);

        [Tooltip("Foliage greens, picked by seed so a forest is varied but never random twice.")]
        public Color[] foliage =
        {
            new Color(0.34f, 0.52f, 0.32f),
            new Color(0.42f, 0.60f, 0.34f),
            new Color(0.28f, 0.46f, 0.34f)
        };

        [Header("People")]
        public Color[] skin =
        {
            new Color(0.87f, 0.68f, 0.55f),
            new Color(0.72f, 0.52f, 0.38f),
            new Color(0.55f, 0.40f, 0.30f)
        };

        [Tooltip("Customer outfits. Collectors and bringers tint these towards their errand colour.")]
        public Color[] outfit =
        {
            new Color(0.62f, 0.54f, 0.44f),
            new Color(0.48f, 0.55f, 0.62f),
            new Color(0.58f, 0.48f, 0.58f),
            new Color(0.50f, 0.60f, 0.50f),
            new Color(0.66f, 0.58f, 0.40f),
            new Color(0.45f, 0.50f, 0.60f)
        };

        public Color[] hair =
        {
            new Color(0.24f, 0.18f, 0.14f),
            new Color(0.48f, 0.34f, 0.20f),
            new Color(0.65f, 0.58f, 0.48f),
            new Color(0.30f, 0.30f, 0.32f)
        };

        [Tooltip("Trousers, kept to a few sober pairs so crowds read calm.")]
        public Color[] legs =
        {
            new Color(0.32f, 0.36f, 0.44f),
            new Color(0.38f, 0.35f, 0.30f),
            new Color(0.28f, 0.30f, 0.34f)
        };

        /// <summary>Deterministic pick: the same seed always dresses the same person, on every machine.</summary>
        public static T Pick<T>(T[] from, int seed, T fallback)
        {
            if (from == null || from.Length == 0)
            {
                return fallback;
            }

            return from[Mathf.Abs(seed) % from.Length];
        }
    }
}
