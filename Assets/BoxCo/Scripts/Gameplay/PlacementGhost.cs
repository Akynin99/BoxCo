using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The preview of where the carried stack would land (§10): one milky, cold-tinted, translucent copy of
    /// every box in it with a thin light outline, no textures, no shadow and no collider.
    ///
    /// It draws the whole tower rather than just the box at the bottom: the base is what the rules are about,
    /// but the shape the player is trying to fit is the stack, and a preview that hides three quarters of it
    /// answers the wrong question.
    ///
    /// It never says in advance whether the spot will be allowed. The only thing it ever does besides sit
    /// there is <see cref="Refuse"/>: after a click that was turned down it goes red for half a second and
    /// shakes sideways, and then goes back to being neutral. Purely local - never networked, never seen by
    /// other players.
    /// </summary>
    internal sealed class PlacementGhost : MonoBehaviour
    {
        private const float RefusedSeconds = 0.5f;

        // One full swing right, left and back: two quick deflections and a return, over a fifth of a second.
        private const float ShakeSeconds = 0.2f;
        private const float ShakeAmplitude = 0.02f;
        private const float OutlineThickness = 0.012f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color MilkColor = new Color(0.86f, 0.94f, 1f, 0.4f);
        private static readonly Color RefusedColor = new Color(0.9f, 0.25f, 0.2f, 0.4f);
        private static readonly Color OutlineColor = new Color(0.93f, 0.97f, 1f);
        private static readonly Color OutlineRefusedColor = new Color(1f, 0.55f, 0.5f);

        private readonly List<GhostBox> _boxes = new List<GhostBox>();
        private readonly List<Parcel> _stack = new List<Parcel>();

        private MaterialPropertyBlock _propertyBlock;
        private float _refusedAt = float.NegativeInfinity;
        private Vector3 _shakeAxis = Vector3.right;

        /// <summary>One box of the preview: the body, and the twelve edges that outline it.</summary>
        private sealed class GhostBox
        {
            public Transform Root;
            public Transform Body;
            public MeshRenderer BodyRenderer;
            public readonly List<MeshRenderer> Edges = new List<MeshRenderer>(12);
        }

        public static PlacementGhost Create()
        {
            var root = new GameObject("[PlacementGhost]");
            var ghost = root.AddComponent<PlacementGhost>();
            ghost._propertyBlock = new MaterialPropertyBlock();
            return ghost;
        }

        /// <summary>
        /// Turns the ghost red and shakes it for a moment. `sideways` is the player's right, flattened: the
        /// camera and the real box do not move, only this does.
        /// </summary>
        public void Refuse(Vector3 sideways)
        {
            _refusedAt = Time.unscaledTime;
            _shakeAxis = sideways;
        }

        /// <summary>
        /// Draws the carried stack as it would stand at the given pose. The stack's own transforms already
        /// hold the relative layout, so each box is simply re-hung off the target pose.
        /// </summary>
        public void Show(Parcel baseParcel, Vector3 position, Quaternion rotation)
        {
            if (baseParcel == null)
            {
                Hide();
                return;
            }

            _stack.Clear();
            baseParcel.CollectStack(_stack);

            float since = Time.unscaledTime - _refusedAt;
            bool refused = since >= 0f && since < RefusedSeconds;
            Vector3 shake = since >= 0f && since < ShakeSeconds
                ? _shakeAxis * (ShakeAmplitude * Mathf.Sin(since / ShakeSeconds * Mathf.PI * 2f))
                : Vector3.zero;

            Transform origin = baseParcel.transform;
            Quaternion inverseOrigin = Quaternion.Inverse(origin.rotation);

            for (int i = 0; i < _stack.Count; i++)
            {
                Parcel parcel = _stack[i];
                GhostBox box = GetBox(i);

                Vector3 localPosition = origin.InverseTransformPoint(parcel.transform.position);
                Quaternion localRotation = inverseOrigin * parcel.transform.rotation;

                box.Root.SetPositionAndRotation(
                    position + shake + rotation * localPosition,
                    rotation * localRotation);

                // Slightly inset so the ghost never z-fights with a shelf or with a neighbouring box.
                Vector3 size = parcel.Dimensions * 0.98f;
                box.Body.localScale = size;
                PlaceEdges(box, size);

                box.BodyRenderer.GetPropertyBlock(_propertyBlock);
                _propertyBlock.SetColor(BaseColorId, refused ? RefusedColor : MilkColor);
                box.BodyRenderer.SetPropertyBlock(_propertyBlock);
                box.BodyRenderer.enabled = true;

                Material outline = OutlineMaterial(refused);
                foreach (MeshRenderer edge in box.Edges)
                {
                    edge.sharedMaterial = outline;
                    edge.enabled = true;
                }
            }

            for (int i = _stack.Count; i < _boxes.Count; i++)
            {
                SetVisible(_boxes[i], false);
            }
        }

        public void Hide()
        {
            foreach (GhostBox box in _boxes)
            {
                SetVisible(box, false);
            }
        }

        private static void SetVisible(GhostBox box, bool visible)
        {
            box.BodyRenderer.enabled = visible;
            foreach (MeshRenderer edge in box.Edges)
            {
                edge.enabled = visible;
            }
        }

        // The outline is opaque, drawn from the same shared materials the depot's greybox uses, so it is
        // in the build without anything having to be found by name at runtime.
        private static Material OutlineMaterial(bool refused) =>
            GreyboxMaterials.Shared(refused ? OutlineRefusedColor : OutlineColor);

        /// <summary>Lays the twelve edge bars along the corners of a box of this size.</summary>
        private static void PlaceEdges(GhostBox box, Vector3 size)
        {
            Vector3 half = size * 0.5f;
            int index = 0;

            for (int axis = 0; axis < 3; axis++)
            {
                for (int a = -1; a <= 1; a += 2)
                {
                    for (int b = -1; b <= 1; b += 2)
                    {
                        Transform edge = box.Edges[index++].transform;
                        var centre = Vector3.zero;
                        var scale = new Vector3(OutlineThickness, OutlineThickness, OutlineThickness);

                        switch (axis)
                        {
                            case 0:
                                centre = new Vector3(0f, a * half.y, b * half.z);
                                scale.x = size.x + OutlineThickness;
                                break;
                            case 1:
                                centre = new Vector3(a * half.x, 0f, b * half.z);
                                scale.y = size.y + OutlineThickness;
                                break;
                            default:
                                centre = new Vector3(a * half.x, b * half.y, 0f);
                                scale.z = size.z + OutlineThickness;
                                break;
                        }

                        edge.localPosition = centre;
                        edge.localScale = scale;
                    }
                }
            }
        }

        private GhostBox GetBox(int index)
        {
            while (_boxes.Count <= index)
            {
                var box = new GhostBox();
                box.Root = new GameObject($"GhostBox_{_boxes.Count}").transform;
                box.Root.SetParent(transform, false);

                GameObject body = CreateCube("Body", box.Root);
                box.Body = body.transform;
                box.BodyRenderer = body.GetComponent<MeshRenderer>();
                box.BodyRenderer.sharedMaterial = GreyboxMaterials.Ghost;

                for (int i = 0; i < 12; i++)
                {
                    GameObject edge = CreateCube($"Edge_{i}", box.Root);
                    box.Edges.Add(edge.GetComponent<MeshRenderer>());
                }

                SetVisible(box, false);
                _boxes.Add(box);
            }

            return _boxes[index];
        }

        /// <summary>A cube with nothing but its renderer: no collider, no shadow, nothing to receive one.</summary>
        private static GameObject CreateCube(string name, Transform parent)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);

            // Destroy only takes effect at the end of the frame, and for that one frame a stray collider
            // would block the player's own aim probe.
            Collider collider = go.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }
    }
}
