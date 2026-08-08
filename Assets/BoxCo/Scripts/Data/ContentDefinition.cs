using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// Base class for every data-driven content asset.
    ///
    /// The string id is the stable identity used by save files and designer references. Over the network
    /// content travels as a registry index instead, because ids are far too expensive to send per parcel.
    /// </summary>
    public abstract class ContentDefinition : ScriptableObject
    {
        [SerializeField] private string id;

        public string Id => id;

        /// <summary>
        /// An empty id silently breaks every registry lookup, so fall back to the asset file name.
        /// </summary>
        protected virtual void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                id = name.ToLowerInvariant();
            }
        }
    }
}
