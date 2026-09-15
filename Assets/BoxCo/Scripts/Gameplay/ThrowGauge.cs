using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The throw's power bar, drawn on the box rather than on the screen.
    ///
    /// GDD v2.1 §10 allows exactly one kind of screen indicator - a continuous value the player cannot
    /// otherwise judge - and names this as the example. It still belongs on the object: the box is
    /// already centred in front of the player while charging, the bar sits across it, and nothing is
    /// added to the HUD that would have to be hidden again everywhere else.
    ///
    /// Purely local. How hard somebody is winding up is not something the depot has to agree on; what
    /// it agrees on is where the box lands.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ThrowGauge : MonoBehaviour
    {
        private const float Width = 0.42f;
        private const float Height = 0.045f;

        private Transform _fill;
        private Transform _root;

        public static ThrowGauge Create(Transform parent, VisualTheme theme)
        {
            var host = new GameObject("[ThrowGauge]");
            host.transform.SetParent(parent, false);

            var gauge = host.AddComponent<ThrowGauge>();
            gauge.Build(theme);
            gauge.Hide();
            return gauge;
        }

        private void Build(VisualTheme theme)
        {
            _root = transform;

            Material trackM = MaterialKit.Matte(theme.hazardDark);
            Material fillM = MaterialKit.Emissive(theme.hazard);

            PartKit.Box(_root, "Track", Vector3.zero, new Vector3(Width, Height, 0.012f), trackM);

            // Anchored at its left edge, so growing it fills rightwards rather than from the middle.
            var pivot = new GameObject("Fill").transform;
            pivot.SetParent(_root, false);
            pivot.localPosition = new Vector3(-Width * 0.5f, 0f, -0.008f);
            PartKit.Box(pivot, "Bar", new Vector3(0.5f, 0f, 0f), new Vector3(1f, Height * 0.62f, 0.012f), fillM);
            _fill = pivot;
        }

        /// <summary>
        /// Puts the bar across the front of the box being wound up and fills it. `charge` is 0 to 1.
        ///
        /// Placed against the face turned towards the player rather than billboarded: the box is
        /// centred and square to them while charging, so there is nothing to billboard against, and a
        /// bar that quietly swivelled would be the one thing on screen not obeying the world.
        /// </summary>
        public void Show(Parcel parcel, float charge)
        {
            if (parcel == null)
            {
                Hide();
                return;
            }

            gameObject.SetActive(true);

            float halfDepth = parcel.Dimensions.z * 0.5f;
            _root.localPosition = new Vector3(0f, 0f, -halfDepth - 0.02f);
            _root.localRotation = Quaternion.identity;
            _fill.localScale = new Vector3(Mathf.Clamp01(charge) * Width, 1f, 1f);
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }
    }
}
