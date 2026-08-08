using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Translucent box showing where the carried parcel would land. Purely local feedback: it is never
    /// networked, and other players never see another player's ghost.
    /// </summary>
    internal sealed class PlacementGhost : MonoBehaviour
    {
        private MeshRenderer _renderer;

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
            return ghost;
        }

        public void Show(Slot slot, Parcel parcel)
        {
            if (slot == null || parcel == null)
            {
                Hide();
                return;
            }

            transform.SetPositionAndRotation(slot.GetWorldRestPosition(parcel), slot.transform.rotation);

            // Slightly inset so the ghost never z-fights with the shelf or with a neighbouring box.
            transform.localScale = parcel.Dimensions * 0.98f;
            _renderer.enabled = true;
        }

        public void Hide()
        {
            _renderer.enabled = false;
        }
    }
}
