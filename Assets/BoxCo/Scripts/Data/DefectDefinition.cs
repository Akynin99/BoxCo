using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// One kind of broken cargo. A defect is deliberately cheap: a behaviour flag, a looping sound, a
    /// particle effect and one line of report text. Adding another one is an asset, not a feature.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Defect", fileName = "Defect_")]
    public sealed class DefectDefinition : ContentDefinition
    {
        [SerializeField] private DefectBehaviour behaviour = DefectBehaviour.Ticking;
        [SerializeField] private string displayName = "Ticking";

        [Header("Presentation")]
        [Tooltip("Looping 3D sound that lets everyone nearby find the parcel. This is the whole mechanic.")]
        [SerializeField] private AudioClip loopSound;

        [Tooltip("Authored effect, once one exists. Until then the fields below generate a placeholder, so " +
                 "a defect can be findable long before anyone has made art for it.")]
        [SerializeField] private GameObject effectPrefab;

        [Tooltip("Radius of the generated haze in metres. Zero means this defect has nothing to look at, " +
                 "which is correct for anything meant to be found by ear.")]
        [SerializeField] private float effectRadius;

        [SerializeField] private float effectRate = 14f;
        [SerializeField] private Color effectColor = new Color(0.55f, 0.7f, 0.3f, 0.28f);

        [Tooltip("Negative drifts upwards and hangs, positive arcs back down. Everything leaves the lid; " +
                 "this is what decides whether it is a smell hanging over the box or a spout falling out of " +
                 "it, and that one number is the whole difference between the two.")]
        [SerializeField] private float effectGravity = -0.02f;

        [Tooltip("How hard it leaves the box. Slow enough and it is a haze; fast enough against gravity and " +
                 "it is a small fountain.")]
        [SerializeField] private float effectSpeed = 0.22f;

        [Header("Movement")]
        [Tooltip("How far the box twitches, in metres. Only the mesh moves - the collider, the cell grid and " +
                 "anything stacked on top all hang off the parcel root and stay exactly where they were.")]
        [SerializeField] private float shakeAmplitude;

        [SerializeField] private float shakeAngle;
        [SerializeField] private float shakeSpeed = 6f;

        [Header("Economy")]
        [Tooltip("Charged once at the end of the shift if the parcel never reached the isolator.")]
        [SerializeField] private int missedPenalty = 150;
        [SerializeField] private string reportLine = "Defective parcel reached a customer";

        public DefectBehaviour Behaviour => behaviour;
        public string DisplayName => displayName;
        public AudioClip LoopSound => loopSound;
        public GameObject EffectPrefab => effectPrefab;
        public float EffectRadius => effectRadius;
        public float EffectRate => Mathf.Max(0f, effectRate);
        public Color EffectColor => effectColor;
        public float EffectGravity => effectGravity;
        public float EffectSpeed => Mathf.Max(0f, effectSpeed);
        public float ShakeAmplitude => Mathf.Max(0f, shakeAmplitude);
        public float ShakeAngle => Mathf.Max(0f, shakeAngle);
        public float ShakeSpeed => Mathf.Max(0.01f, shakeSpeed);
        public bool Shakes => ShakeAmplitude > 0f || ShakeAngle > 0f;

        /// <summary>
        /// Whether a player has any way at all of noticing this. A defect nobody can sense is a penalty with
        /// no game attached to it, so the shift refuses to spawn one.
        /// </summary>
        public bool IsDetectable => loopSound != null || effectPrefab != null || effectRadius > 0f || Shakes;
        public int MissedPenalty => missedPenalty;
        public string ReportLine => reportLine;
    }
}
