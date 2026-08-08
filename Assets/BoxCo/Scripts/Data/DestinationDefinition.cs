using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// One sorting destination: a storage sector the parcel has to end up in. The letter is what the
    /// player reads off the box and off the sector sign, so it doubles as the pickup code prefix.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Destination", fileName = "Dest_")]
    public sealed class DestinationDefinition : ContentDefinition
    {
        [SerializeField] private string letter = "A";
        [SerializeField] private string displayName = "Sector A";
        [SerializeField] private Color signColor = Color.white;

        public string Letter => letter;
        public string DisplayName => displayName;
        public Color SignColor => signColor;
    }
}
