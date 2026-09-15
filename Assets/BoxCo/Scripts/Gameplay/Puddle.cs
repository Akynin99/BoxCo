using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One puddle, as the network sees it: where it is and how wide. Everything else about it - the disc
    /// on the floor, the colour, the way it catches the lamp light - each machine makes for itself.
    /// </summary>
    public struct PuddleRecord
    {
        public ushort Number;
        public float X;

        /// <summary>Height of the surface it lies on: the floor, or a shelf, or a table.</summary>
        public float Y;

        public float Z;
        public float Radius;
    }

    /// <summary>
    /// A puddle on whatever surface the wet reached - the floor, a shelf, a table: the visible price of
    /// leaving cold cargo out.
    ///
    /// It is the reason the floor is not free storage. Anything standing in one when the night turns goes
    /// damp, so a puddle is not mess to be tidied at leisure - it is a patch of floor that has stopped
    /// being usable until somebody mops it.
    ///
    /// Cleaning is held, not tapped, and the hold is an action's length rather than a deadline: nothing
    /// is lost while it runs, and letting go simply stops it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Puddle : MonoBehaviour, IInteractable
    {
        private ushort _number;
        private float _radius;
        private float _cleanSeconds = 1.6f;
        private float _heldSince = -1f;

        public ushort Number => _number;
        public float Radius => _radius;

        public void Configure(PuddleRecord record, float cleanSeconds)
        {
            _number = record.Number;
            _radius = record.Radius;
            _cleanSeconds = Mathf.Max(0.1f, cleanSeconds);
        }

        /// <summary>Whether a box whose underside is at `bottomY` over `point` is standing in this puddle.</summary>
        public bool Covers(Vector3 point, float bottomY) =>
            Reaches(transform.position, transform.position.y, _radius, point, bottomY);

        /// <summary>
        /// The geometry of a puddle on its own, for puddles that have no object yet: within the radius
        /// on the surface, and on that surface - a puddle on a shelf does not wet the floor under it.
        /// </summary>
        public static bool Reaches(Vector3 centre, float surfaceY, float radius, Vector3 point, float bottomY)
        {
            if (Mathf.Abs(bottomY - surfaceY) > 0.2f)
            {
                return false;
            }

            float dx = point.x - centre.x;
            float dz = point.z - centre.z;
            return dx * dx + dz * dz <= radius * radius;
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            // A puddle is the one thing on the floor a player walks up to expecting to be able to do
            // something about, so it always answers - even when the answer is what to go and fetch.
            if (!HasMop(interactor))
            {
                prompt = interactor.Carrier.IsCarrying
                    ? "Лужа — нужна швабра, и свободные руки"
                    : "Лужа — нужна швабра";
                return true;
            }

            prompt = _heldSince >= 0f
                ? $"Убираю… {Mathf.RoundToInt(Progress * 100f)}%"
                : "[удержать ЛКМ] Убрать лужу";

            return true;
        }

        private static bool HasMop(PlayerInteractor interactor)
        {
            var belt = interactor.GetComponent<ToolBelt>();
            return belt != null && belt.IsHolding(ToolKind.Mop);
        }

        private float Progress =>
            _heldSince < 0f ? 0f : Mathf.Clamp01((Time.unscaledTime - _heldSince) / _cleanSeconds);

        /// <summary>
        /// The interact key is a press, and mopping is a hold, so the press only starts it. The interactor
        /// keeps it alive frame by frame for as long as the key is down and the aim has not wandered off.
        /// </summary>
        public void Interact(PlayerInteractor interactor)
        {
            if (HasMop(interactor) && _heldSince < 0f)
            {
                _heldSince = Time.unscaledTime;
            }
        }

        /// <summary>Called by the interactor while the key is held on this puddle.</summary>
        internal void KeepCleaning()
        {
            if (_heldSince < 0f)
            {
                _heldSince = Time.unscaledTime;
                return;
            }

            if (Progress < 1f)
            {
                return;
            }

            _heldSince = -1f;
            GameSession.Instance?.RequestCleanPuddle(_number);
        }

        /// <summary>Let go, or looked away. Mopping starts over rather than resuming half done.</summary>
        internal void StopCleaning()
        {
            _heldSince = -1f;
        }
    }

    /// <summary>
    /// Keeps the local puddles matching the session's replicated list, the same way the pallet keeper
    /// does: a reconcile every frame on every machine, so a late joiner needs no special case and the
    /// host runs exactly the same code as everybody else.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PuddleKeeper : MonoBehaviour
    {
        public static PuddleKeeper Instance { get; private set; }

        private readonly System.Collections.Generic.Dictionary<ushort, Puddle> _built =
            new System.Collections.Generic.Dictionary<ushort, Puddle>();

        private readonly System.Collections.Generic.List<ushort> _stale =
            new System.Collections.Generic.List<ushort>();

        private void OnEnable() => Instance = this;

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Every puddle standing right now, for the overnight pass to test cargo against.</summary>
        public System.Collections.Generic.IEnumerable<Puddle> All => _built.Values;

        private void Update()
        {
            GameSession session = GameSession.Instance;
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (session == null || registry == null || registry.Greybox == null || registry.Balance == null)
            {
                return;
            }

            foreach (PuddleRecord record in session.Puddles)
            {
                if (_built.ContainsKey(record.Number))
                {
                    continue;
                }

                _built[record.Number] = Build(record, registry);
            }

            _stale.Clear();
            foreach (var entry in _built)
            {
                if (!session.HasPuddle(entry.Key))
                {
                    _stale.Add(entry.Key);
                }
            }

            foreach (ushort number in _stale)
            {
                Puddle puddle = _built[number];
                _built.Remove(number);
                if (puddle != null)
                {
                    Destroy(puddle.gameObject);
                }
            }
        }

        private Puddle Build(PuddleRecord record, DefinitionRegistry registry)
        {
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = $"Puddle_{record.Number}";
            disc.transform.SetParent(transform, false);
            disc.transform.localPosition = new Vector3(record.X, record.Y + 0.012f, record.Z);

            // A cylinder's own height is two units, so a flat disc is a very small y scale.
            disc.transform.localScale = new Vector3(record.Radius * 2f, 0.01f, record.Radius * 2f);
            disc.GetComponent<MeshRenderer>().sharedMaterial =
                GreyboxMaterials.Translucent(registry.Greybox.puddleColor);

            // A cylinder arrives with a capsule collider, and squashed flat that is a dome a metre
            // across standing invisibly on the floor - players would walk into the edge of a puddle. A
            // thin slab instead: solid, because the aim probe ignores triggers and mopping needs a hit,
            // but only a centimetre proud, which the character controller steps over without noticing.
            Object.Destroy(disc.GetComponent<Collider>());
            disc.AddComponent<BoxCollider>();

            var puddle = disc.AddComponent<Puddle>();
            puddle.Configure(record, registry.Balance.puddleCleanSeconds);
            return puddle;
        }
    }
}
