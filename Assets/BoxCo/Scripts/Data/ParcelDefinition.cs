using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// A parcel type: one mesh size, one sticker, one line of data. This asset is the content engine the
    /// whole production budget rests on - a content update is new assets, not new code.
    ///
    /// Everything here is immutable authored data. Anything that changes while a parcel is alive in the
    /// world (who carries it, which slot it sits in, whether its defect has been triggered) belongs to
    /// the runtime parcel state instead, never to this asset.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Parcel", fileName = "Parcel_")]
    public sealed class ParcelDefinition : ContentDefinition
    {
        [Header("Shape and routing")]
        [SerializeField] private ParcelSize size = ParcelSize.Medium;
        [SerializeField] private ParcelRoute route = ParcelRoute.Normal;
        [SerializeField] private DestinationDefinition destination;

        [Tooltip("Leave empty for a clean parcel. Roughly one parcel in a hundred should carry a defect.")]
        [SerializeField] private DefectDefinition defect;

        [Header("Label")]
        [Tooltip("The sticker texture. This is where the content of a content update actually lives.")]
        [SerializeField] private Texture2D labelTexture;

        [Tooltip("Used to tell parcels apart while the sticker art does not exist yet.")]
        [SerializeField] private Color labelTint = Color.white;

        [Header("Reveal and spawning")]
        [Tooltip("What was inside. Shown only on the end of shift report - never modelled in 3D.")]
        [TextArea(2, 4)]
        [SerializeField] private string revealText = "";

        [Tooltip("Relative chance of this type appearing in a truck manifest.")]
        [SerializeField] private float spawnWeight = 1f;

        // The GDD lists broken fragile cargo in the balance table and the end of shift report, but the
        // demo scope does not list fragile handling as a mechanic (open question A2). The flag is carried
        // in data so enabling it later costs no schema change; nothing reads it yet.
        [SerializeField] private bool fragile;

        public ParcelSize Size => size;
        public ParcelRoute Route => route;
        public DestinationDefinition Destination => destination;
        public DefectDefinition Defect => defect;
        public bool HasDefect => defect != null;
        public Texture2D LabelTexture => labelTexture;
        public Color LabelTint => labelTint;
        public string RevealText => revealText;
        public float SpawnWeight => Mathf.Max(0f, spawnWeight);
        public bool Fragile => fragile;
    }
}
