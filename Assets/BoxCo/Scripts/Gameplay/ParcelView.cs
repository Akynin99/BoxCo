using System.Collections.Generic;
using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Presentation for one parcel: the boxed-up look under a VisualRoot, the highlight, and the face
    /// it pulls when it is broken. The three reading distances of GDD v2 §02 - size and silhouette from
    /// across the room, the stripe and the tab from nearby, the code from the HUD card at arm's length.
    ///
    /// A pure view. It owns no state, decides nothing and never talks to the network - the authoritative
    /// parcel state lives next to it on the same object and replicates separately.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParcelView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>How far towards white a parcel goes while the player is aiming at it.</summary>
        private const float HighlightBlend = 0.55f;

        private MaterialPropertyBlock _propertyBlock;
        private MeshRenderer _body;
        private Transform _visualRoot;
        private Vector3 _rootScale = Vector3.one;
        private DepotGreyboxConfig _greybox;
        private BalanceConfig _balance;
        private Parcel _parcel;
        private Transform _prints;
        private Transform _flaps;
        private Color _baseColor = Color.grey;
        private bool _highlighted;

        /// <summary>Builds the whole look from what the parcel is. Called once, from the parcel's build.</summary>
        public void Build(Parcel parcel, DefinitionRegistry registry)
        {
            if (parcel == null || registry == null || registry.Greybox == null || registry.Theme == null)
            {
                Debug.LogError("[BOXCO] Cannot build a parcel view without the parcel and its configs.", this);
                return;
            }

            _greybox = registry.Greybox;
            _balance = registry.Balance;
            _parcel = parcel;

            _body = ParcelVisualKit.Build(
                transform, registry.Theme, _greybox, parcel.Dimensions,
                _greybox.ZoneColor(parcel.Zone), out _visualRoot);

            _rootScale = _visualRoot.localScale;
            ApplyCondition(parcel.Condition);

            // Late join walks into a depot whose boxes are already marked, so the marks are part of
            // building the look and not only something that happens while somebody watches.
            ApplyPrints();
        }

        /// <summary>
        /// What being broken looks like, and the point is that the two kinds look *different*.
        ///
        /// A dark, sagging box means somebody left cold cargo out overnight; a dented one means it was
        /// thrown or crushed. Both behave identically - the state is one state - but a player who cannot
        /// tell them apart never learns which mistake they made, and the whole design rests on the
        /// mistake being legible (GDD v2 §02).
        /// </summary>
        public void ApplyCondition(ParcelCondition condition)
        {
            if (_greybox != null)
            {
                int index = (int)condition;
                Color[] colors = _greybox.conditionColors;
                _baseColor = colors != null && index >= 0 && index < colors.Length
                    ? colors[index]
                    : _greybox.parcelColor;
            }

            if (_visualRoot != null)
            {
                // Squashed a little and unevenly, so a broken box reads from across the room by
                // silhouette and not only by tint - the far reading distance of the three.
                _visualRoot.localScale = condition switch
                {
                    ParcelCondition.Damp => Vector3.Scale(_rootScale, new Vector3(1.02f, 0.90f, 1.02f)),
                    ParcelCondition.Crushed => Vector3.Scale(_rootScale, new Vector3(0.94f, 0.88f, 1.03f)),
                    _ => _rootScale
                };
            }

            ApplyOpenFlaps(condition == ParcelCondition.Opened);

            Repaint();
        }

        /// <summary>
        /// The four flaps standing up off the lid of a box that has been opened.
        ///
        /// §05 asks for a separate model with a recognisable silhouette, and this is it: a scale
        /// change reads as damage, four flaps in the air read as "somebody has been in this". Built
        /// and thrown away rather than hidden, because a box is opened once in its life.
        /// </summary>
        private void ApplyOpenFlaps(bool opened)
        {
            if (_flaps != null)
            {
                Destroy(_flaps.gameObject);
                _flaps = null;
            }

            if (!opened || _parcel == null || _greybox == null)
            {
                return;
            }

            Vector3 size = _parcel.Dimensions;
            float thickness = Mathf.Min(size.x, size.z) * 0.02f;
            Material card = MaterialKit.Matte(_greybox.parcelColor);

            _flaps = PartKit.VisualRoot(transform, "Flaps");

            // Two along X and two along Z, hinged at the rim and leaning outwards.
            for (int i = 0; i < 4; i++)
            {
                bool alongX = i < 2;
                int sign = i % 2 == 0 ? 1 : -1;
                float half = (alongX ? size.z : size.x) * 0.5f;
                float span = (alongX ? size.x : size.z) * 0.96f;
                float length = half * 0.9f;

                Vector3 hinge = alongX
                    ? new Vector3(0f, size.y * 0.5f, sign * half)
                    : new Vector3(sign * half, size.y * 0.5f, 0f);

                var flap = new GameObject($"Flap_{i}").transform;
                flap.SetParent(_flaps, false);
                flap.localPosition = hinge;
                // Leaning out over the edge they are hinged on: a rotation about X tips a flap along
                // Z and one about Z tips it along X, which is why the two cases use opposite signs.
                flap.localRotation = alongX
                    ? Quaternion.Euler(sign * 62f, 0f, 0f)
                    : Quaternion.Euler(0f, 0f, sign * -62f);

                PartKit.Box(flap, "Card", new Vector3(0f, length * 0.5f, 0f),
                    alongX
                        ? new Vector3(span, length, thickness)
                        : new Vector3(thickness, length, span),
                    card);
            }
        }

        /// <summary>
        /// Redraws every mark on this box.
        ///
        /// Thrown away and rebuilt rather than kept in step one by one: a box carries a dozen marks at
        /// most, they change a handful of times in its life, and a diff would be more machinery than
        /// the thing it manages.
        ///
        /// The marks hang off the parcel rather than off the visual root, because the root is squashed
        /// when a box is damaged and a mark that stretched with the dent would read as a smear.
        /// </summary>
        public void ApplyPrints()
        {
            if (_parcel == null || _balance == null)
            {
                return;
            }

            if (_prints != null)
            {
                Destroy(_prints.gameObject);
            }

            IReadOnlyList<StampPrint> marks = _parcel.Prints;
            if (marks.Count == 0)
            {
                _prints = null;
                return;
            }

            StampSlots.Ensure(_balance.stampSlots, _greybox.stampInkColor);

            _prints = PartKit.VisualRoot(transform, "Prints");
            Vector3 size = _parcel.Dimensions;
            float side = Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * _balance.stampPrintSize;

            foreach (StampPrint mark in marks)
            {
                Material material = mark.IsSmudge
                    ? StampSlots.Smudge()
                    : StampSlots.MaterialOf(mark.Slot, mark.Revision);
                if (material == null)
                {
                    continue;
                }

                // A hair proud of the cardboard: enough to win the depth test, too little to see. The
                // face's own up axis is the hint, so the turn is never asked to pick one for a normal
                // that is already pointing at the world's up.
                StampPrint.AxesOf(mark.Face, out Vector3 _, out Vector3 up);
                GameObject quad = PartKit.Place(
                    _prints, mark.IsSmudge ? "Smudge" : $"Print_{mark.Slot}",
                    mark.LocalPosition(size, 0.004f), MeshKit.Decal(), material);

                quad.transform.localRotation = Quaternion.LookRotation(StampPrint.NormalOf(mark.Face), up);
                quad.transform.localScale = new Vector3(side, side, 1f);
            }
        }

        /// <summary>
        /// Lifts the parcel the player is aiming at out of the pile. Purely local: what one player is looking
        /// at is nobody else's business, and it must never travel.
        /// </summary>
        public void SetHighlighted(bool highlighted)
        {
            if (_highlighted == highlighted)
            {
                return;
            }

            _highlighted = highlighted;
            Repaint();
        }

        /// <summary>
        /// One place that writes the property block. Base colour and highlight both land in the same
        /// colour, so setting either separately would erase the other.
        /// </summary>
        private void Repaint()
        {
            if (_body == null)
            {
                return;
            }

            Color tint = _highlighted
                ? Color.Lerp(_baseColor, Color.white, HighlightBlend)
                : _baseColor;

            _propertyBlock ??= new MaterialPropertyBlock();
            _body.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorId, tint);
            _body.SetPropertyBlock(_propertyBlock);
        }
    }
}
