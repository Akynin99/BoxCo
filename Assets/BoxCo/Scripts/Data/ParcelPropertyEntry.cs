using System;
using UnityEngine;
namespace BoxCo.Data
{
    /// <summary>One cargo property or combination, introduced on day one and rolled on later manifests.</summary>
    [Serializable]
    public struct ParcelPropertyEntry
    {
        public string id;
        [Range(0f, 1f)] public float chance;
        public bool fragile;
        public bool heavy;
        public StorageKind storage;
    }
}
