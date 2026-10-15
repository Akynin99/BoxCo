using System;
using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// The internal size class of a shape (GDD §02 «Рабочая классификация размеров»). Never shown, never
    /// printed, never scanned, and never a permission for placement - what fits is decided by the
    /// shape's real cells. Exactly two things may read it: the commission table (tech plan C37) and the
    /// slower walk with a large box (§06).
    /// </summary>
    public enum ParcelSize : byte
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    /// <summary>
    /// The six authored boxes of GDD §02 «Формы для прототипа». What each one measures lives in
    /// BalanceConfig.parcelShapes, so a size is tuned in the asset and never here.
    /// </summary>
    public enum ParcelShape : byte
    {
        CompactCube = 0,
        SmallRectangular = 1,
        Standard = 2,
        Long = 3,
        Wide = 4,
        Tall = 5
    }

    /// <summary>
    /// One row of the shape table: how big a shape is in grid cells, its internal class and how often
    /// it arrives. Height is its own number because a box has a defined top (§02 «Внешняя форма») and
    /// is only ever turned about the upright.
    /// </summary>
    [Serializable]
    public struct ParcelShapeEntry
    {
        [Tooltip("Stable lowercase id, for saves and designers.")]
        public string id;

        public ParcelShape shape;

        [Tooltip("Width, depth and height in grid cells - the GDD's W × D × H divided by the cell size.")]
        public int widthCells;

        public int depthCells;
        public int heightCells;

        [Tooltip("Internal class. Read by the commission and the carrying speed only, never by placement.")]
        public ParcelSize sizeClass;

        [Tooltip("Relative share of this shape in a day's cargo.")]
        public float weight;
    }

    /// <summary>
    /// The storage condition printed as the colour stripe on the lid. Only Normal spawns in M5 - Cold
    /// arrives with the fridge and the overnight damage cycle in M6. Dry is retired by GDD v2.1 §02 and
    /// stays in the enum only so that older data still reads; nothing spawns it.
    /// </summary>
    public enum StorageKind : byte
    {
        Normal = 0,
        Cold = 1,
        Dry = 2
    }

    /// <summary>
    /// What shape the box is in.
    ///
    /// Damp and Crushed are mechanically one state - spoiled - with two looks. The look is not
    /// decoration: it is how the player learns *what they did wrong*. Wet means a cold parcel was left
    /// out; dented means it was thrown or crushed. Same rules, different lesson (GDD v2 §02).
    ///
    /// Opened is not damage at all. It is what comes back out of a fitting room (M7), and it cannot be
    /// handed over again or repaired - it simply has to leave.
    /// </summary>
    public enum ParcelCondition : byte
    {
        Intact = 0,
        Damp = 1,
        Crushed = 2,
        Opened = 3
    }

    /// <summary>
    /// Why a box ended up spoiled. Carried into the svodka so the day can say what happened rather
    /// than only how much it cost.
    /// </summary>
    public enum DamageCause : byte
    {
        /// <summary>Fragile, and thrown.</summary>
        Thrown = 0,

        /// <summary>Needed cold and spent the night out of the fridge.</summary>
        WentWarm = 1,

        /// <summary>Stood in a puddle overnight.</summary>
        Soaked = 2,

        /// <summary>Wet came down from the box above.</summary>
        Seeped = 3,

        /// <summary>Spent the night under something heavy.</summary>
        Pressed = 4
    }
}
