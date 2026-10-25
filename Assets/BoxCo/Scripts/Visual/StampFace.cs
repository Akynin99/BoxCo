using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The card on the back of the stamp: the drawing currently selected, and under it "slot / slots", so the
    /// player can tell which of the drawings the stamp will print. Pure look - whoever owns the stamp says
    /// which slot to show; this only draws it, and redraws when the drawings themselves change.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StampFace : MonoBehaviour
    {
        private Renderer _drawing;
        private Renderer _count;
        private Color _ink;
        private int _slot = -1;
        private int _total = -1;
        private int _version = -1;

        public void Configure(Renderer drawing, Renderer count, Color ink)
        {
            _drawing = drawing;
            _count = count;
            _ink = ink;
        }

        /// <summary>Shows a slot, counted from zero, out of <paramref name="total"/>. Cheap to call every frame.</summary>
        public void Show(int slot, int total)
        {
            total = Mathf.Max(1, total);
            slot = Mathf.Clamp(slot, 0, total - 1);
            if (slot == _slot && total == _total && _version == StampSlots.DrawingVersion)
            {
                return;
            }

            _slot = slot;
            _total = total;
            _version = StampSlots.DrawingVersion;

            Material drawing = StampSlots.MaterialOf(slot, StampSlots.LatestRevision(slot));
            if (_drawing != null && drawing != null)
            {
                _drawing.sharedMaterial = drawing;
            }

            if (_count != null)
            {
                _count.sharedMaterial = ParcelPrintKit.Name($"{slot + 1}/{total}", _ink);
            }
        }
    }
}
