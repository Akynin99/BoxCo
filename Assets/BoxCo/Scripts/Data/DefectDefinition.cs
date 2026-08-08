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
        [SerializeField] private GameObject effectPrefab;

        [Header("Economy")]
        [Tooltip("Charged once at the end of the shift if the parcel never reached the isolator.")]
        [SerializeField] private int missedPenalty = 150;
        [SerializeField] private string reportLine = "Defective parcel reached a customer";

        public DefectBehaviour Behaviour => behaviour;
        public string DisplayName => displayName;
        public AudioClip LoopSound => loopSound;
        public GameObject EffectPrefab => effectPrefab;
        public int MissedPenalty => missedPenalty;
        public string ReportLine => reportLine;
    }
}
