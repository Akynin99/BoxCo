using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Translucent box showing where the carried parcel would land, green when it may go there and red when
    /// it may not. Purely local feedback: it is never networked, and other players never see it.
    /// </summary>
    internal sealed class PlacementGhost : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color AllowedColor = new Color(0.843f, 0.949f, 0.988f, 0.32f);
        private static readonly Color BlockedColor = new Color(0.9f, 0.25f, 0.2f, 0.32f);

        private MeshRenderer _renderer;
        private MaterialPropertyBlock _propertyBlock;

        public static PlacementGhost Create()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "[PlacementGhost]";

            // Destroy only takes effect at the end of the frame, and for that one frame a stray collider
            // sitting at the world origin would block the player's aim probe.
            Collider collider = go.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);

            var ghost = go.AddComponent<PlacementGhost>();
            ghost._renderer = go.GetComponent<MeshRenderer>();
            ghost._renderer.sharedMaterial = GreyboxMaterials.Ghost;
            ghost._renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ghost._renderer.enabled = false;
            ghost._propertyBlock = new MaterialPropertyBlock();
            return ghost;
        }

        public void Show(Slot slot, Parcel parcel, bool allowed)
        {
            if (slot == null || parcel == null)
            {
                Hide();
                return;
            }

            transform.SetPositionAndRotation(slot.GetWorldRestPosition(parcel), slot.transform.rotation);

            // Slightly inset so the ghost never z-fights with the shelf or with a neighbouring box.
            transform.localScale = parcel.Dimensions * 0.98f;

            _renderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorId, allowed ? AllowedColor : BlockedColor);
            _renderer.SetPropertyBlock(_propertyBlock);

            _renderer.enabled = true;
        }

        public void Hide()
        {
            _renderer.enabled = false;
        }
    }
}
