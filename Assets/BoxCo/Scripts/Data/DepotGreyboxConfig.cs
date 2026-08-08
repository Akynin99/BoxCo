using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// Dimensions of the placeholder depot shell. This exists so the temporary layout is a handful of
    /// numbers rather than authored geometry - the real floor plan lands once the designer sketches one
    /// (open question A12), and this asset is deleted with it.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Depot Greybox Config", fileName = "DepotGreyboxConfig")]
    public sealed class DepotGreyboxConfig : ScriptableObject
    {
        [Header("Shell")]
        public Vector2 interiorSize = new Vector2(24f, 16f);
        public float wallHeight = 4f;
        public float wallThickness = 0.3f;

        [Header("Dock opening (west wall)")]
        public float dockOpeningWidth = 6f;
        public Vector2 dockPadSize = new Vector2(5f, 6f);

        [Header("Pickup window (north wall)")]
        public float windowOffsetX = 8f;
        public float windowOpeningWidth = 3f;
        public float windowSillHeight = 1.1f;
        public float windowOpeningHeight = 1.4f;

        [Header("Sorting zone pads")]
        public Vector2 zonePadSize = new Vector2(4f, 3f);
        public float zonePadZ = -4.5f;
        public float zonePadSpacing = 4.6f;
        public float zonePadFirstX = -6.9f;

        [Header("Isolator pad")]
        public Vector3 isolatorPadCenter = new Vector3(-9f, 0f, 6f);
        public Vector2 isolatorPadSize = new Vector2(3f, 3f);

        [Header("Colours")]
        public Color floorColor = new Color(0.32f, 0.32f, 0.34f);
        public Color wallColor = new Color(0.55f, 0.53f, 0.48f);
        public Color dockPadColor = new Color(0.62f, 0.5f, 0.2f);
        public Color isolatorPadColor = new Color(0.65f, 0.2f, 0.18f);
        public Color windowPadColor = new Color(0.25f, 0.45f, 0.6f);
    }
}
