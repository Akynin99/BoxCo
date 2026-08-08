using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Occupancy of one rectangular storage surface, measured in cells.
    ///
    /// Plain data, no Unity object: the same structure describes a shelf and the top face of a parcel, and
    /// from milestone M2 it is what gets replicated - a grid of parcel ids is cheap to send and trivial to
    /// rebuild on a late joiner, which a pile of scene objects is not.
    ///
    /// The distinct occupant list is kept alongside the cells because walking a stack is a per-frame
    /// operation once the placement ghost has to measure the tower in the player's hands.
    /// </summary>
    public sealed class CellGrid
    {
        private readonly Parcel[,] _cells;
        private readonly List<Parcel> _occupants = new List<Parcel>();

        public CellGrid(Vector2Int size)
        {
            Size = new Vector2Int(Mathf.Max(0, size.x), Mathf.Max(0, size.y));
            _cells = new Parcel[Size.x, Size.y];
        }

        /// <summary>Grid extent in cells: x along the surface's right, y along its forward.</summary>
        public Vector2Int Size { get; }

        /// <summary>Every parcel standing on this surface, each listed once.</summary>
        public IReadOnlyList<Parcel> Occupants => _occupants;

        public bool IsEmpty => _occupants.Count == 0;

        public bool InBounds(Vector2Int origin, Vector2Int footprint)
        {
            return origin.x >= 0
                   && origin.y >= 0
                   && origin.x + footprint.x <= Size.x
                   && origin.y + footprint.y <= Size.y;
        }

        public bool IsFree(Vector2Int origin, Vector2Int footprint)
        {
            if (!InBounds(origin, footprint))
            {
                return false;
            }

            for (int x = origin.x; x < origin.x + footprint.x; x++)
            {
                for (int y = origin.y; y < origin.y + footprint.y; y++)
                {
                    if (_cells[x, y] != null)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public void Occupy(Vector2Int origin, Vector2Int footprint, Parcel parcel)
        {
            for (int x = origin.x; x < origin.x + footprint.x; x++)
            {
                for (int y = origin.y; y < origin.y + footprint.y; y++)
                {
                    _cells[x, y] = parcel;
                }
            }

            if (!_occupants.Contains(parcel))
            {
                _occupants.Add(parcel);
            }
        }

        /// <summary>Clears every cell held by this parcel, wherever it sat.</summary>
        public void Release(Parcel parcel)
        {
            for (int x = 0; x < Size.x; x++)
            {
                for (int y = 0; y < Size.y; y++)
                {
                    if (_cells[x, y] == parcel)
                    {
                        _cells[x, y] = null;
                    }
                }
            }

            _occupants.Remove(parcel);
        }
    }
}
