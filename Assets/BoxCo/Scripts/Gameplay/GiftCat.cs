using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One cat in the choir: an imported model made to stand on the floor at a sensible size, a hat, an
    /// envelope it may or may not be holding, and the small whole-body motions that pass for singing.
    ///
    /// The models have no rig, so nothing here bends a limb. Every movement is the whole cat - a nod, a
    /// lean, a hop - applied to a rig transform between the placed root and the model. That is also
    /// what keeps the angular look intact: a cube-shouldered cat that squashed and stretched would stop
    /// being a cube-shouldered cat.
    ///
    /// Motion time is quantised to a low frame rate on purpose. The models are PS1-shaped, and a
    /// stepped motion suits them where a smooth one would look like a modern rig underneath.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GiftCat : MonoBehaviour, IInteractable
    {
        private GiftScene _scene;
        private GiftSceneConfig _config;
        private Transform _rig;
        private Transform _envelope;
        private Transform _hat;
        private BoxCollider _hitBox;
        private GiftCatTuning _tuning;
        private float _height;
        private float _width;
        private float _depth;
        private float _breathPhase;

        // Impulses. Each is a start time and a length; the pose is evaluated from them every frame.
        private float _hopStart = -10f;
        private float _hopSeconds = 0.3f;
        private float _hopHeight;
        private float _nodStart = -10f;
        private float _nodSeconds = 0.28f;
        private float _nodStrength;
        private float _petStart = -10f;
        private float _swayTarget;
        private float _sway;

        // A hop that travels: the root moves while the rig arcs, so the cat lands somewhere new.
        private Vector3 _moveFrom;
        private Vector3 _moveTo;
        private float _moveStart = -10f;
        private float _moveSeconds;

        public int Index { get; private set; }
        public string Name { get; private set; }
        public bool IsLead { get; set; }
        public bool IsCourier { get; set; }
        public bool IsPettable { get; set; }
        public bool HasEnvelope { get; private set; }

        /// <summary>The cat's height after scaling; the smallest cat is picked by this.</summary>
        public float Height => _height;

        /// <summary>The middle of the body in the world, for the aim check and for where its voice comes from.</summary>
        public Vector3 Centre => transform.TransformPoint(0f, _height * 0.5f, 0f);

        public bool IsMoving => Time.time - _moveStart < _moveSeconds;

        public void Build(
            GiftScene scene, GiftSceneConfig config, VisualTheme theme, GameObject model,
            int index, float scale, int seed)
        {
            _scene = scene;
            _config = config;
            Index = index;
            Name = config.CatName(index);
            _tuning = config.TuningFor(index);
            _breathPhase = seed * 1.7f;

            _rig = new GameObject("Rig").transform;
            _rig.SetParent(transform, false);

            AttachModel(model, scale);
            AttachHat(theme, seed);
            AttachEnvelope(theme);

            // The hit box is the cat's real footprint plus a small margin - no more, because the cats
            // stand shoulder to shoulder and a fat box on the front one swallows the aim meant for
            // its neighbour. The aim probe is already a sphere; it forgives enough on its own.
            _hitBox = gameObject.AddComponent<BoxCollider>();
            float pad = config.hitPadding;
            _hitBox.center = new Vector3(0f, _height * 0.5f, 0f);
            _hitBox.size = new Vector3(_width + pad * 2f, _height + pad * 2f, _depth + pad * 2f);
        }

        /// <summary>
        /// Stands the model on the floor at the wanted height, whatever its export scale and origin.
        /// Measured off the renderers rather than trusted: Meshy exports come in at any size and with
        /// the origin wherever the generator felt like putting it.
        /// </summary>
        private void AttachModel(GameObject model, float scale)
        {
            var mount = new GameObject("Model").transform;
            mount.SetParent(_rig, false);

            GameObject instance;
            try
            {
                instance = Instantiate(model, mount);
            }
            catch (System.InvalidCastException)
            {
                // A model reference that points at the wrong object inside its file. The config has to
                // be rewired from the editor; a cat with no body is better than a scene that stops.
                Debug.LogError(
                    "[BOXCO] A choir model reference is not a model root. In the editor: BOXCO > Rewire Choir Models.",
                    this);
                _height = _config.catHeight * scale;
                _width = _height;
                _depth = _height;
                return;
            }

            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.Euler(_config.modelRotationOffset);
            instance.transform.localScale = Vector3.one;

            // Colliders on an imported model are its own business, and would fight the hit box.
            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
            {
                Destroy(collider);
            }

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                _height = _config.catHeight * scale;
                _width = _height;
                _depth = _height;
                return;
            }

            // Measured in the mount's own frame, corner by corner, rather than off the renderers' world
            // boxes: a world box is axis-aligned, so a cat already turned towards the player would
            // measure wider than it is, and the hit box and the hat would both inherit the error.
            Bounds bounds = LocalBounds(mount, renderers);

            float wanted = _config.catHeight * scale * (1f + _tuning.scale);
            float factor = bounds.size.y > 0.0001f ? wanted / bounds.size.y : 1f;

            // Recentred so the feet touch the origin and the body is centred over it. The centre is in
            // the mount's own unscaled units, and the whole correction is scaled once - mixing scaled
            // and unscaled is how half the choir ended up hovering.
            Vector3 centre = bounds.center;
            Vector3 offset = new Vector3(-centre.x, -centre.y + bounds.size.y * 0.5f, -centre.z) * factor;
            offset.y += _tuning.lift;

            mount.localScale = Vector3.one * factor;
            mount.localPosition = offset;

            _height = wanted;
            _width = bounds.size.x * factor;
            _depth = bounds.size.z * factor;

            // A cat on four legs is longer than it is tall. One that measures taller than it is long is
            // almost certainly standing on its face, which is a rotation offset problem, not a cat.
            if (bounds.size.y > 1.35f * Mathf.Max(bounds.size.x, bounds.size.z))
            {
                Debug.LogWarning(
                    $"[BOXCO] Cat model '{model.name}' is taller than it is long after the rotation offset - " +
                    "check modelRotationOffset in the gift scene config.", this);
            }
        }

        /// <summary>
        /// The box round every mesh under `frame`, in `frame`'s own space: each mesh's own bounds, its
        /// eight corners carried through its transform and back into the frame. Exact for any
        /// rotation, where a world box is only exact for none.
        /// </summary>
        private static Bounds LocalBounds(Transform frame, Renderer[] renderers)
        {
            var bounds = new Bounds();
            bool any = false;

            foreach (Renderer renderer in renderers)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                Mesh mesh = filter != null
                    ? filter.sharedMesh
                    : (renderer as SkinnedMeshRenderer)?.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }

                Bounds own = mesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3(
                        (corner & 1) == 0 ? own.min.x : own.max.x,
                        (corner & 2) == 0 ? own.min.y : own.max.y,
                        (corner & 4) == 0 ? own.min.z : own.max.z);

                    Vector3 local = frame.InverseTransformPoint(renderer.transform.TransformPoint(point));
                    if (!any)
                    {
                        bounds = new Bounds(local, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(local);
                    }
                }
            }

            return bounds;
        }

        private void AttachHat(VisualTheme theme, int seed)
        {
            float size = _height * _config.hatSize;
            _hat = GiftChoirKit.Hat(_rig, theme, seed, size);
            _hat.localPosition = new Vector3(
                0f,
                _height * (_config.hatUp + _tuning.hatUp),
                _depth * 0.5f * (_config.hatForward + _tuning.hatForward));
            _hat.localRotation = Quaternion.Euler(
                _config.hatTiltDegrees + _tuning.hatTilt, 0f, (seed % 2 == 0 ? 1f : -1f) * 8f);
        }

        /// <summary>
        /// The envelope hangs off a point in front of the face, like something held in the teeth. The
        /// point is a fraction of the cat's own height and depth rather than a bone, so it lands about
        /// right on any of the models and can be nudged from the config for the odd one out.
        /// </summary>
        private void AttachEnvelope(VisualTheme theme)
        {
            _envelope = GiftChoirKit.Envelope(_rig, theme, _height * _config.envelopeSize);
            _envelope.localPosition = new Vector3(
                0f,
                _height * (_config.envelopeMouthUp + _tuning.envelopeUp),
                _depth * 0.5f * (_config.envelopeMouthForward + _tuning.envelopeForward));
            _envelope.localRotation = Quaternion.Euler(_config.envelopeTiltDegrees, 0f, 4f);
            _envelope.gameObject.SetActive(false);
        }

        public void SetEnvelope(bool held)
        {
            HasEnvelope = held;
            if (_envelope != null)
            {
                _envelope.gameObject.SetActive(held);
            }
        }

        // -------------------------------------------------------------------------------------------------
        // Motion.
        // -------------------------------------------------------------------------------------------------

        public void Nod(float strength, float seconds = 0.28f)
        {
            _nodStart = Time.time;
            _nodSeconds = seconds;
            _nodStrength = strength;
        }

        public void Hop(float height, float seconds = 0.32f)
        {
            _hopStart = Time.time;
            _hopSeconds = seconds;
            _hopHeight = height;
        }

        /// <summary>Which way the body leans while singing: -1, 0 or 1. Eased into, never snapped.</summary>
        public void SetSway(float direction)
        {
            _swayTarget = Mathf.Clamp(direction, -1f, 1f);
        }

        /// <summary>A hop that carries the cat to a new spot on the floor.</summary>
        public void HopTo(Vector3 worldTarget, float seconds)
        {
            _moveFrom = transform.position;
            _moveTo = worldTarget;
            _moveStart = Time.time;
            _moveSeconds = Mathf.Max(0.05f, seconds);
            Hop(_config.hopHeight * 1.6f, _moveSeconds);
        }

        public void Pet()
        {
            _petStart = Time.time;
        }

        private void Update()
        {
            if (_rig == null || _config == null)
            {
                return;
            }

            float now = Time.time;
            float step = Mathf.Max(1f, _config.motionStepsPerSecond);
            float t = Mathf.Floor(now * step) / step;

            // Travel first, on the root: the rig's own hop rides on top of it.
            if (now - _moveStart < _moveSeconds)
            {
                float u = Mathf.Clamp01((t - _moveStart) / _moveSeconds);
                transform.position = Vector3.Lerp(_moveFrom, _moveTo, Mathf.SmoothStep(0f, 1f, u));
            }
            else if (_moveStart > 0f && transform.position != _moveTo && now - _moveStart < _moveSeconds + 0.5f)
            {
                transform.position = _moveTo;
            }

            float y = Mathf.Sin(t * 2.1f + _breathPhase) * _height * 0.006f;

            float hopU = (t - _hopStart) / _hopSeconds;
            if (hopU >= 0f && hopU <= 1f)
            {
                y += Mathf.Sin(hopU * Mathf.PI) * _hopHeight;
            }

            float pitch = 0f;
            float nodU = (t - _nodStart) / _nodSeconds;
            if (nodU >= 0f && nodU <= 1f)
            {
                // Down fast, up slow: the head drops on the note and drifts back before the next one.
                float curve = nodU < 0.3f ? nodU / 0.3f : 1f - (nodU - 0.3f) / 0.7f;
                pitch = curve * _config.nodDegrees * _nodStrength;
            }

            _sway = Mathf.MoveTowards(_sway, _swayTarget, Time.deltaTime * 2.5f);
            float roll = Mathf.Sin(t * 1.9f + _breathPhase) * _config.swayDegrees * _sway;

            float petU = (t - _petStart) / 0.9f;
            if (petU >= 0f && petU <= 1f)
            {
                // A wobble that dies away, and a lean into the hand.
                float fade = 1f - petU;
                roll += Mathf.Sin(petU * Mathf.PI * 5f) * 7f * fade;
                pitch -= 6f * Mathf.Sin(petU * Mathf.PI);
                y += Mathf.Abs(Mathf.Sin(petU * Mathf.PI * 2.5f)) * _height * 0.03f * fade;
            }

            _rig.localPosition = new Vector3(0f, y, 0f);
            _rig.localRotation = Quaternion.Euler(pitch, 0f, roll);
        }

        // -------------------------------------------------------------------------------------------------
        // Interaction.
        // -------------------------------------------------------------------------------------------------

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            if (IsCourier && HasEnvelope && !IsMoving)
            {
                prompt = "[ЛКМ] Взять письмо";
                return true;
            }

            if (IsPettable && _scene != null && _scene.CanPet)
            {
                prompt = $"[ЛКМ] Погладить — {Name}";
                return true;
            }

            prompt = Name;
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            _scene?.OnCatInteract(this);
        }
    }
}
