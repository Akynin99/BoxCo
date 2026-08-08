using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Presentation for one parcel: box dimensions from its size class, sticker from its definition.
    ///
    /// This is a pure view. It owns no state, decides nothing and will never talk to the network - the
    /// authoritative parcel state lands next to it in milestone M2 as a separate component.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class ParcelView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        private MaterialPropertyBlock _propertyBlock;

        public ParcelDefinition Definition { get; private set; }

        /// <summary>Applies everything the definition says about how this parcel looks.</summary>
        public void Apply(ParcelDefinition definition, BalanceConfig balance)
        {
            if (definition == null || balance == null)
            {
                Debug.LogError("[BOXCO] Cannot apply a parcel view without a definition and a balance config.", this);
                return;
            }

            Definition = definition;
            transform.localScale = balance.GetParcelDimensions(definition.Size);
            gameObject.name = $"Parcel_{definition.Id}";

            var renderer = GetComponent<MeshRenderer>();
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
