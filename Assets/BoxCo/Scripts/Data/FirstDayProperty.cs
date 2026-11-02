using System;
namespace BoxCo.Data
{
    /// <summary>Authored property combinations the introductory manifest must contain.</summary>
    [Serializable]
    public struct FirstDayProperty
    {
        public string id;
        public bool fragile;
        public bool heavy;
        public StorageKind storage;
    }
}
