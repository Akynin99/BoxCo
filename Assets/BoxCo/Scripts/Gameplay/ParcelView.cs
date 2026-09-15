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
        private VisualTheme _theme;
        private Vector3 _dimensions;
        private Color _baseColor = Color.grey;
        private bool _highlighted;
        private bool _wrapped;
        private bool _opened;

        /// <summary>Builds the whole look from what the parcel is. Called once, from the parcel's build.</summary>
        public void Build(Parcel parcel, DefinitionRegistry registry)
        {
            if (parcel == null || registry == null || registry.Greybox == null || registry.Theme == null)
            {
                Debug.LogError("[BOXCO] Cannot build a parcel view without the parcel and its configs.", this);
                return;
            }

            _greybox = registry.Greybox;
            _theme = registry.Theme;
            _dimensions = parcel.Dimensions;
            _wrapped = parcel.IsSpecial;

            _body = _wrapped
                ? GiftWrapKit.Build(
                    transform, registry.Theme, parcel.Dimensions,
                    registry.Theme.giftPaper, registry.Theme.giftRibbon, out _visualRoot)
                : ParcelVisualKit.Build(
                    transform, registry.Theme, _greybox, parcel.Dimensions,
                    _greybox.StorageStripeColor(parcel.Storage), _greybox.ZoneColor(parcel.Zone),
                    out _visualRoot);

            _rootScale = _visualRoot.localScale;
            ApplyCondition(parcel.Condition);

            // Somebody joining late walks into a box that was opened before they arrived, so the swap is
            // part of building the view and not only something that happens while they watch.
            if (parcel.IsOpened)
            {
                ApplyOpened();
            }
        }

        /// <summary>
        /// Takes the wrapping off where the box stands: the sealed parcel becomes a hollow one with a
        /// lid, and the lid is thrown clear of it.
        ///
        /// The swap happens inside the same object, at the same size, on the same spot, because the box
        /// that was in the player's hands a second ago has to be the box now sitting on the floor. No
        /// camera moves and nothing else in the depot is touched.
        /// </summary>
        public void ApplyOpened()
        {
            if (_opened || !_wrapped || _theme == null)
            {
                return;
            }

            _opened = true;

            if (_visualRoot != null)
            {
                Destroy(_visualRoot.gameObject);
            }

            // Dropped by half its height: the openable box is built standing on its base, while a parcel
            // is measured from its middle.
            _visualRoot = GiftWrapKit.BuildOpenable(transform, _theme, _dimensions.x, out Transform lid);
            _visualRoot.localPosition = new Vector3(0f, -_dimensions.y * 0.5f, 0f);
            _rootScale = _visualRoot.localScale;

            // Nothing left for a tint to touch - the paper is the point, and Repaint knows to sit this
            // one out.
            _body = null;

            lid.gameObject.AddComponent<GiftLid>().Throw(_dimensions.x);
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
            // A wrapped parcel keeps its paper whatever happens to it. Nothing in the game can spoil one,
            // so the damaged tints would only ever be reachable by a bug - and washing the wrapping grey
            // is exactly the kind of bug that would go unnoticed.
            if (_wrapped)
            {
                Repaint();
                return;
            }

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
                    ParcelCondition.Opened => Vector3.Scale(_rootScale, new Vector3(1f, 1.06f, 1f)),
                    _ => _rootScale
                };
            }

            Repaint();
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
