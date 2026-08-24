using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One pallet's existence, as the network sees it. The record is everything a machine needs to
    /// build the scenery for itself: which spot it stands on and how tall each layer is. What is *in*
    /// the layers replicates parcel by parcel through ordinary placements, so this stays tiny.
    ///
    /// Layer heights are packed four bits per layer, bottom first, because a SyncList element has to be
    /// a flat struct. Height zero means no layer.
    /// </summary>
    public struct PalletRecord
    {
        public ushort Number;
        public byte Spot;
        public uint LayerHeights;

        public int LayerCount
        {
            get
            {
                int count = 0;
                while (count < 8 && HeightOf(count) > 0)
                {
                    count++;
                }

                return count;
            }
        }

        public int HeightOf(int layer) => (int)((LayerHeights >> (layer * 4)) & 0xF);
    }

    /// <summary>
    /// The pallet standing in the bay: local scenery over replicated truth.
    ///
    /// The base, the layer surfaces and the film are built by every machine from the record; the boxes
    /// on the layers are networked parcels parked there like anywhere else. The film is the only moving
    /// part - it drops to the top of the highest layer that still holds anything, so "how much is left"
    /// is read across the room without a single number on the wire.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Pallet : MonoBehaviour
    {
        private readonly List<PalletLayer> _layers = new List<PalletLayer>();
        private Transform _film;
        private float _baseTop;
        private float _cellSize;

        public ushort Number { get; private set; }

        internal IReadOnlyList<PalletLayer> Layers => _layers;

        public void Configure(ushort number, List<PalletLayer> layers, Transform film, float baseTop, float cellSize)
        {
            Number = number;
            _layers.Clear();
            _layers.AddRange(layers);
            _film = film;
            _baseTop = baseTop;
            _cellSize = cellSize;
        }

        /// <summary>Anything at all still standing on any layer.</summary>
        public bool IsEmpty
        {
            get
            {
                foreach (PalletLayer layer in _layers)
                {
                    if (layer != null && !layer.Surface.Grid.IsEmpty)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <summary>True while any layer above this one still holds something - the top-down rule.</summary>
        internal bool IsCovered(int layerIndex)
        {
            for (int i = layerIndex + 1; i < _layers.Count; i++)
            {
                if (_layers[i] != null && !_layers[i].Surface.Grid.IsEmpty)
                {
                    return true;
                }
            }

            return false;
        }

        private void Update()
        {
            if (_film == null)
            {
                return;
            }

            // The film wraps everything below the open layer. With one layer left it lies flat on the
            // base; gone entirely once the pallet is bare boards.
            int topOccupied = -1;
            for (int i = _layers.Count - 1; i >= 0; i--)
            {
                if (_layers[i] != null && !_layers[i].Surface.Grid.IsEmpty)
                {
                    topOccupied = i;
                    break;
                }
            }

            if (topOccupied <= 0)
            {
                _film.gameObject.SetActive(false);
                return;
            }

            float covered = _layers[topOccupied].BottomLocalY - _baseTop;
            _film.gameObject.SetActive(true);
            _film.localPosition = new Vector3(0f, _baseTop + covered * 0.5f, 0f);

            Vector3 scale = _film.localScale;
            _film.localScale = new Vector3(scale.x, Mathf.Max(0.02f, covered), scale.z);
        }
    }

    /// <summary>
    /// Marks one layer surface as belonging to a pallet, which is what the top-down rule and the
    /// no-putting-back rule hang off. The surface itself is an ordinary StorageSurface - parcels park
    /// on it exactly like on a shelf, which is what makes late join free.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PalletLayer : MonoBehaviour
    {
        public Pallet Owner { get; private set; }
        public int LayerIndex { get; private set; }
        public StorageSurface Surface { get; private set; }

        /// <summary>Local Y of this layer's standing plane, for the film to wrap up to.</summary>
        public float BottomLocalY { get; private set; }

        public void Configure(Pallet owner, int layerIndex, StorageSurface surface, float bottomLocalY)
        {
            Owner = owner;
            LayerIndex = layerIndex;
            Surface = surface;
            BottomLocalY = bottomLocalY;
        }

        /// <summary>A parcel here may only be taken once every layer above is empty.</summary>
        public bool IsCovered => Owner != null && Owner.IsCovered(LayerIndex);
    }
}
