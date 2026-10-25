using System.Collections.Generic;
using BoxCo.Data;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// What the person holding something sees of it (§10 «Предмет в руках»): the item and a hand at the
    /// lower right of the screen, brought to the middle for a close look, drawn by a camera of their own.
    ///
    /// The held thing is the very same world object every other machine sees on the avatar's hand; only on
    /// this machine is the hand moved under the player's camera and the item drawn by an overlay camera on a
    /// layer of its own. That is what lets it never sink into a wall or a shelf, and never stand in the way
    /// of the interaction ray: the ray ignores the layer, and the overlay camera clears depth before it draws.
    ///
    /// Purely local. Nobody else needs to see where on this player's screen the item is - only that they
    /// hold it, and that is what the avatar's own hand is for.
    /// </summary>
    internal sealed class HeldItemView : MonoBehaviour
    {
        /// <summary>
        /// The layer the held item is drawn on. A number rather than a name, so nothing in the project's
        /// layer list has to be edited for it; the project uses no layer above the UI one.
        /// </summary>
        public const int Layer = 30;

        public static int Mask => 1 << Layer;

        private struct Seen
        {
            public int Layer;
            public ShadowCastingMode Shadows;
            public bool ReceiveShadows;
            public int Frame;
        }

        private static readonly List<Renderer> MeasureBuffer = new List<Renderer>();

        private readonly Dictionary<Renderer, Seen> _seen = new Dictionary<Renderer, Seen>();
        private readonly List<Renderer> _scan = new List<Renderer>();
        private readonly List<Renderer> _gone = new List<Renderer>();

        private Camera _base;
        private Camera _overlay;
        private UniversalAdditionalCameraData _baseData;
        private Transform _hand;
        private DepotGreyboxConfig _config;

        private float _inspect;
        private float _charge;
        private float _appear;
        private int _frame;

        /// <summary>
        /// How the item is turned by the pose alone: the carry tilt, the close look's, or in between. The
        /// player's own turning of the item comes on top of it, and is not part of it.
        /// </summary>
        public Quaternion PoseRotation { get; private set; } = Quaternion.identity;

        public static HeldItemView Create(Camera baseCamera, Transform hand, DepotGreyboxConfig config)
        {
            var host = new GameObject("[HeldItemCamera]");
            host.transform.SetParent(baseCamera.transform, false);

            var view = host.AddComponent<HeldItemView>();
            view._base = baseCamera;
            view._hand = hand;
            view._config = config;

            Camera overlay = host.AddComponent<Camera>();
            overlay.CopyFrom(baseCamera);
            overlay.cullingMask = Mask;
            overlay.clearFlags = CameraClearFlags.Depth;

            // Close enough for a stamp held up to the face, and no further than an arm's length plus a mop.
            overlay.nearClipPlane = 0.02f;
            overlay.farClipPlane = 10f;
            overlay.depth = baseCamera.depth + 1f;
            view._overlay = overlay;

            // An overlay in the base camera's stack, with the depth cleared first: the item is drawn over
            // the world whatever the world has in front of it. URP exposes clearDepth read-only from code; an
            // overlay camera clears depth by default, which is the setting this needs.
            UniversalAdditionalCameraData overlayData = overlay.GetUniversalAdditionalCameraData();
            overlayData.renderType = CameraRenderType.Overlay;
            overlayData.renderPostProcessing = false;

            view._baseData = baseCamera.GetUniversalAdditionalCameraData();
            view._baseData.cameraStack.Add(overlay);
            baseCamera.cullingMask &= ~Mask;

            hand.SetParent(host.transform, false);
            return view;
        }

        private void OnDestroy()
        {
            foreach (KeyValuePair<Renderer, Seen> entry in _seen)
            {
                Restore(entry.Key, entry.Value);
            }

            _seen.Clear();

            if (_baseData != null && _overlay != null)
            {
                _baseData.cameraStack.Remove(_overlay);
            }

            if (_base != null)
            {
                _base.cullingMask |= Mask;
            }
        }

        /// <summary>
        /// Moves the hand to where the item belongs on the screen right now, easing between the carry
        /// position, the close look in the middle of the screen and the throw wind-up (§10: about 0.2 s,
        /// no sway, no lag).
        /// </summary>
        public void Tick(HeldItemKind? kind, float side, bool inspecting, bool charging)
        {
            if (_base == null || _hand == null || _config == null)
            {
                return;
            }

            _overlay.fieldOfView = _base.fieldOfView;

            float step = Time.unscaledDeltaTime / Mathf.Max(0.02f, _config.heldTransitionSeconds);
            _inspect = Mathf.MoveTowards(_inspect, inspecting ? 1f : 0f, step);
            _charge = Mathf.MoveTowards(_charge, charging ? 1f : 0f, step);
            _appear = Mathf.MoveTowards(_appear, kind.HasValue ? 1f : 0f, step);

            if (!kind.HasValue)
            {
                return;
            }

            HeldPose pose = _config.HeldPoseOf(kind.Value);
            float tanHalf = Mathf.Tan(_base.fieldOfView * 0.5f * Mathf.Deg2Rad);

            // Never so near that the front of the item is inside the lens.
            float clearance = side * 0.5f + 0.06f;

            float carryDepth = pose.carryDepth;
            if (pose.carryMaxFraction > 0f)
            {
                carryDepth = Mathf.Max(carryDepth, DepthFor(side, pose.carryMaxFraction, tanHalf));
            }

            carryDepth = Mathf.Max(carryDepth, clearance);

            float inspectDepth = Mathf.Max(DepthFor(side, pose.inspectFraction, tanHalf), clearance);
            float chargeDepth = Mathf.Max(DepthFor(side, 0.45f, tanHalf), clearance, 0.5f);

            Vector3 carry = ViewPoint(pose.carryScreen, carryDepth, tanHalf);
            Vector3 look = ViewPoint(new Vector2(0.5f, 0.5f), inspectDepth, tanHalf);
            Vector3 windUp = ViewPoint(new Vector2(0.5f, 0.5f), chargeDepth, tanHalf);

            float toLook = Smooth(_inspect);
            float toWindUp = Smooth(_charge);
            float arriving = 1f - Smooth(_appear);

            Vector3 position = Vector3.Lerp(carry, look, toLook);
            position = Vector3.Lerp(position, windUp, toWindUp);

            // Coming into the hand: up from below the edge of the screen rather than appearing.
            position += new Vector3(0.1f, -0.4f, 0f) * arriving;

            Quaternion carryTurn = Quaternion.Euler(pose.carryAngles);
            Quaternion lookTurn = Quaternion.Euler(pose.inspectAngles);

            // The stamp is aimed rather than angled: the card on its back turns to face the eye from wherever
            // the item sits, upright, so the muzzle points straight away. Hand-picked angles missed twice.
            if (kind.Value == HeldItemKind.Stamp)
            {
                carryTurn = FaceEye(carry, Visual.ToolKit.StampFaceNormal, Visual.ToolKit.StampFaceUp);
                lookTurn = FaceEye(look, Visual.ToolKit.StampFaceNormal, Visual.ToolKit.StampFaceUp);
            }

            Quaternion rotation = Quaternion.Slerp(carryTurn, lookTurn, toLook);
            rotation = Quaternion.Slerp(rotation, Quaternion.identity, toWindUp);

            _hand.localPosition = position;
            _hand.localRotation = Quaternion.identity;
            PoseRotation = rotation;
        }

        /// <summary>
        /// The turn that points an item's local <paramref name="normal"/> from <paramref name="at"/> (camera
        /// space) straight at the camera, with its local <paramref name="up"/> as close to the screen's up as
        /// that allows.
        /// </summary>
        public static Quaternion FaceEye(Vector3 at, Vector3 normal, Vector3 up)
        {
            Vector3 toEye = at.sqrMagnitude > 0.0001f ? -at.normalized : Vector3.back;
            return Quaternion.LookRotation(toEye, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(normal, up));
        }

        /// <summary>Forgets where the last item was: the next one comes up from the edge of the screen.</summary>
        public void Reset()
        {
            _inspect = 0f;
            _charge = 0f;
            _appear = 0f;
        }

        /// <summary>
        /// Puts everything under the hand on the layer the overlay camera draws, and takes it off again
        /// when it leaves. Run every frame while something is held: an item arrives in the hand in the
        /// middle of a frame, and a frame spent drawn by the world camera would show it inside the room.
        /// </summary>
        public void ApplyLayers()
        {
            _frame++;
            if (_hand == null)
            {
                return;
            }

            _hand.GetComponentsInChildren(true, _scan);
            foreach (Renderer renderer in _scan)
            {
                if (renderer == null)
                {
                    continue;
                }

                if (!_seen.TryGetValue(renderer, out Seen seen))
                {
                    seen = new Seen
                    {
                        Layer = renderer.gameObject.layer,
                        Shadows = renderer.shadowCastingMode,
                        ReceiveShadows = renderer.receiveShadows
                    };

                    renderer.gameObject.layer = Layer;

                    // A held item casts no shadow on the room and takes none from it: it is drawn on top of
                    // the world, not in it.
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }

                seen.Frame = _frame;
                _seen[renderer] = seen;
            }

            _gone.Clear();
            foreach (KeyValuePair<Renderer, Seen> entry in _seen)
            {
                if (entry.Key == null || entry.Value.Frame != _frame)
                {
                    _gone.Add(entry.Key);
                }
            }

            foreach (Renderer renderer in _gone)
            {
                if (renderer != null)
                {
                    Restore(renderer, _seen[renderer]);
                }

                _seen.Remove(renderer);
            }
        }

        private static void Restore(Renderer renderer, Seen seen)
        {
            if (renderer == null)
            {
                return;
            }

            renderer.gameObject.layer = seen.Layer;
            renderer.shadowCastingMode = seen.Shadows;
            renderer.receiveShadows = seen.ReceiveShadows;
        }

        /// <summary>
        /// The middle of an item and its largest side, in the item's own space, measured off everything
        /// that draws under it - for a stack, the whole stack. The middle is what the item turns about, so
        /// it turns in place rather than swinging about wherever its origin happens to be.
        /// </summary>
        public static void Measure(Transform item, out Vector3 centre, out float side)
        {
            centre = Vector3.zero;
            side = 0.3f;
            if (!MeasureBounds(item, out Bounds bounds))
            {
                return;
            }

            centre = bounds.center;
            side = Mathf.Max(0.05f, bounds.size.x, bounds.size.y, bounds.size.z);
        }

        /// <summary>Everything that draws under an item, as one box in the item's own space.</summary>
        public static bool MeasureBounds(Transform item, out Bounds bounds)
        {
            bounds = new Bounds();
            if (item == null)
            {
                return false;
            }

            List<Renderer> renderers = MeasureBuffer;
            item.GetComponentsInChildren(false, renderers);

            Matrix4x4 toItem = item.worldToLocalMatrix;
            bool any = false;

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled)
                {
                    continue;
                }

                Bounds local = renderer.localBounds;
                Matrix4x4 matrix = toItem * renderer.localToWorldMatrix;
                Vector3 min = local.min;
                Vector3 max = local.max;

                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? min.x : max.x,
                        (i & 2) == 0 ? min.y : max.y,
                        (i & 4) == 0 ? min.z : max.z);
                    Vector3 point = matrix.MultiplyPoint3x4(corner);

                    if (!any)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            return any;
        }

        /// <summary>A point on the screen at a depth, in the camera's own space. y is from the bottom.</summary>
        private Vector3 ViewPoint(Vector2 screen, float depth, float tanHalf)
        {
            float halfHeight = tanHalf * depth;
            float halfWidth = halfHeight * _base.aspect;
            return new Vector3((screen.x * 2f - 1f) * halfWidth, (screen.y * 2f - 1f) * halfHeight, depth);
        }

        /// <summary>How far away something of this size is when it fills this share of the screen's height.</summary>
        private static float DepthFor(float side, float fraction, float tanHalf) =>
            side / (2f * Mathf.Max(0.05f, fraction) * tanHalf);

        private static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
