using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Presentation for one parcel: the sticker from its definition applied to the mesh child.
    ///
    /// A pure view. It owns no state, decides nothing and never talks to the network - the authoritative
    /// parcel state lives next to it on the same object and is replicated separately from milestone M2.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParcelView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        /// <summary>How far towards white a parcel goes while the player is aiming at it.</summary>
        private const float HighlightBlend = 0.55f;

        private MaterialPropertyBlock _propertyBlock;
        private MeshRenderer _renderer;
        private bool _highlighted;

        public ParcelDefinition Definition { get; private set; }

        /// <summary>Applies everything the definition says about how this parcel looks.</summary>
        public void Apply(ParcelDefinition definition, MeshRenderer renderer)
        {
            if (definition == null || renderer == null)
            {
                Debug.LogError("[BOXCO] Cannot apply a parcel view without a definition and a renderer.", this);
                return;
            }

            Definition = definition;
            _renderer = renderer;
            renderer.sharedMaterial = GreyboxMaterials.ParcelBase;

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
        /// One place that writes the property block. Tint and highlight both land in the same colour, so
        /// setting either separately would erase the other.
        /// </summary>
        private void Repaint()
        {
            if (Definition == null || _renderer == null)
            {
                return;
            }

            Color tint = _highlighted
                ? Color.Lerp(Definition.LabelTint, Color.white, HighlightBlend)
                : Definition.LabelTint;

            _propertyBlock ??= new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorId, tint);
            if (Definition.LabelTexture != null)
            {
                _propertyBlock.SetTexture(BaseMapId, Definition.LabelTexture);
            }

            _renderer.SetPropertyBlock(_propertyBlock);
        }
    }
}
