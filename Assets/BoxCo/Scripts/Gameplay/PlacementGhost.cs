using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Translucent preview of where the carried load would land, tinted when it may go there and red when it
    /// may not.
    ///
    /// It draws the whole tower rather than just the box at the bottom: the base is what the rules are about,
    /// but the shape the player is trying to fit is the stack, and a preview that hides three quarters of it
    /// answers the wrong question. Purely local feedback - never networked, never seen by other players.
    /// </summary>
    internal sealed class PlacementGhost : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color AllowedColor = new Color(0.843f, 0.949f, 0.988f, 0.32f);
        private static readonly Color BlockedColor = new Color(0.9f, 0.25f, 0.2f, 0.32f);

        private readonly List<MeshRenderer> _boxes = new List<MeshRenderer>();
        private readonly List<Parcel> _stack = new List<Parcel>();

        private MaterialPropertyBlock _propertyBlock;

        public static PlacementGhost Create()
        {
            var root = new GameObject("[PlacementGhost]");
            var ghost = root.AddComponent<PlacementGhost>();
            ghost._propertyBlock = new MaterialPropertyBlock();
            return ghost;
        }

        /// <summary>
        /// Draws the carried stack as it would stand at the given pose. The stack's own transforms already
        /// hold the relative layout, so each box is simply re-hung off the target pose.
        /// </summary>
        public void Show(Parcel baseParcel, Vector3 position, Quaternion rotation, bool allowed)
        {
            if (baseParcel == null)
            {
                Hide();
                return;
            }

            _stack.Clear();
            baseParcel.CollectStack(_stack);

            Transform origin = baseParcel.transform;
            Quaternion inverseOrigin = Quaternion.Inverse(origin.rotation);
            Color tint = allowed ? AllowedColor : BlockedColor;

            for (int i = 0; i < _stack.Count; i++)
            {
                Parcel parcel = _stack[i];
                MeshRenderer box = GetBox(i);

                Vector3 localPosition = origin.InverseTransformPoint(parcel.transform.position);
                Quaternion localRotation = inverseOrigin * parcel.transform.rotation;

                box.transform.SetPositionAndRotation(
                    position + rotation * localPosition,
                    rotation * localRotation);

                // Slightly inset so the ghost never z-fights with a shelf or with a neighbouring box.
                box.transform.localScale = parcel.Dimensions * 0.98f;

                box.GetPropertyBlock(_propertyBlock);
                _propertyBlock.SetColor(BaseColorId, tint);
                box.SetPropertyBlock(_propertyBlock);
                box.enabled = true;
            }

            for (int i = _stack.Count; i < _boxes.Count; i++)
            {
                _boxes[i].enabled = false;
            }
        }

        public void Hide()
        {
            foreach (MeshRenderer box in _boxes)
            {
                box.enabled = false;
            }
        }

        private MeshRenderer GetBox(int index)
        {
            while (_boxes.Count <= index)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"GhostBox_{_boxes.Count}";
                go.transform.SetParent(transform, false);

                // Destroy only takes effect at the end of the frame, and for that one frame a stray collider
                // would block the player's own aim probe.
                Collider collider = go.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);

                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = GreyboxMaterials.Ghost;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.enabled = false;
                _boxes.Add(renderer);
            }

            return _boxes[index];
        }
    }
}
