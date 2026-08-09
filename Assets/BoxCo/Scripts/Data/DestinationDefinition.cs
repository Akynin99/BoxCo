using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// One address a parcel can carry. The letter is what the player reads off the box and off the sector
    /// sign, so it doubles as the pickup code prefix.
    ///
    /// An address means one of two things depending on which way the cargo is going, and the flag below is
    /// what tells them apart. A *local* destination is a part of this town: parcels addressed there arrive by
    /// truck and are sorted into that sector to wait for their customer. A *remote* destination is somewhere
    /// the truck drives to: parcels addressed there are handed in by customers and wait for a truck whose
    /// route includes it. Both still own a rack sector - the difference is which direction the cargo moves,
    /// not how it is stored.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Destination", fileName = "Dest_")]
    public sealed class DestinationDefinition : ContentDefinition
    {
        [SerializeField] private string letter = "A";
        [SerializeField] private string displayName = "Sector A";
        [SerializeField] private Color signColor = Color.white;

        [Tooltip("Off: a sector of this town, reached by customers walking in. On: a town the truck drives " +
                 "to, and therefore a possible route for the day.")]
        [SerializeField] private bool remote;

        public string Letter => letter;
        public string DisplayName => displayName;
        public Color SignColor => signColor;

        /// <summary>True when the truck can drive here, which is what makes it a valid outbound address.</summary>
        public bool IsRemote => remote;

        /// <summary>True when this is a sector of this town, which is where inbound cargo gets sorted.</summary>
        public bool IsLocal => !remote;
    }
}
