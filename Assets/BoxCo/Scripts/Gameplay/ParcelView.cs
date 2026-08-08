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

        private MaterialPropertyBlock _propertyBlock;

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
            renderer.sharedMaterial = GreyboxMaterials.ParcelBase;

            _propertyBlock ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorId, definition.LabelTint);
            if (definition.LabelTexture != null)
            {
                _propertyBlock.SetTexture(BaseMapId, definition.LabelTexture);
            }

            renderer.SetPropertyBlock(_propertyBlock);
        }
    }
}
