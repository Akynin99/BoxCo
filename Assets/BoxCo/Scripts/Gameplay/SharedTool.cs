using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The hand tools the depot owns. One of each for the whole crew, by design: GDD v2.1 §02.1 gives
    /// four players a single stamp and says to watch whether waiting for it becomes a problem, and a
    /// mop is the same kind of thing.
    /// </summary>
    public enum ToolKind : byte
    {
        Mop = 0
    }

    /// <summary>
    /// A tool with a home on the wall: scenery every machine builds, and one replicated number saying
    /// whose hands it is in.
    ///
    /// Not a networked object, and the reason is the home. A tool is either in somebody's hands or back
    /// in its bracket - it is never lying in the middle of the floor - so there is no position to
    /// replicate, only a holder. That turns the whole of sharing a tool into one int on the session and
    /// leaves the object itself as scenery, which is what every other fixture in the depot is.
    ///
    /// It also means the crew cannot lose the mop, which is a kindness rather than a simplification:
    /// the thing the GDD wants to be scarce is the *tool*, not the memory of where somebody left it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SharedTool : MonoBehaviour, IInteractable
    {
        private ToolKind _kind;
        private Transform _home;
        private Collider _collider;
        private Vector3 _handOffset;
        private Vector3 _handAngles;
        private int _shownHolder = -2;

        public ToolKind Kind => _kind;

        /// <summary>Whose hands it is in right now, or -1 for "in its bracket".</summary>
        public int Holder => GameSession.Instance != null ? GameSession.Instance.HolderOf(_kind) : -1;

        public void Configure(ToolKind kind, Transform home, Vector3 handOffset, Vector3 handAngles)
        {
            _kind = kind;
            _home = home;
            _handOffset = handOffset;
            _handAngles = handAngles;
            _collider = GetComponentInChildren<Collider>();
        }

        private void Update()
        {
            int holder = Holder;
            if (holder == _shownHolder)
            {
                return;
            }

            _shownHolder = holder;

            NetworkPlayer owner = holder >= 0 ? NetworkPlayer.Find(holder) : null;
            Transform hand = owner != null && owner.Carrier != null ? owner.Carrier.Hand : null;

            if (hand != null)
            {
                transform.SetParent(hand, false);
                transform.localPosition = _handOffset;
                transform.localRotation = Quaternion.Euler(_handAngles);
            }
            else if (_home != null)
            {
                transform.SetParent(_home, false);
                transform.localPosition = Vector3.zero;
                transform.localRotation = Quaternion.identity;
            }

            // Nothing to aim at while somebody is holding it - least of all for the person holding it,
            // whose own tool would otherwise sit between them and everything they point at.
            if (_collider != null)
            {
                _collider.enabled = holder < 0;
            }
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            string name = NameOf(_kind);
            int holder = Holder;

            if (holder >= 0)
            {
                prompt = holder == (NetworkPlayer.Local != null ? NetworkPlayer.Local.OwnerId : -2)
                    ? $"{name} — в руках"
                    : $"{name} — занята: {NetworkPlayer.NameFor(holder)}";
                return true;
            }

            if (interactor.Carrier.IsCarrying)
            {
                prompt = $"{name} — сначала освободить руки";
                return true;
            }

            prompt = $"[ЛКМ] Взять: {name}";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (Holder < 0 && !interactor.Carrier.IsCarrying)
            {
                GameSession.Instance?.RequestTakeTool((byte)_kind);
            }
        }

        public static string NameOf(ToolKind kind) => kind switch
        {
            ToolKind.Mop => "швабра",
            _ => "инструмент"
        };
    }

    /// <summary>
    /// The player's side of a tool: what they are holding, and the rule that they can only hold one
    /// thing at a time.
    ///
    /// §10 makes the hand states exclusive - a box, a tool, or nothing - and this is the half of that
    /// rule which is about tools. The other half lives in the carrier, which asks this before it lets
    /// anybody pick a box up.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ToolBelt : MonoBehaviour
    {
        private static readonly ToolKind[] AllKinds = (ToolKind[])System.Enum.GetValues(typeof(ToolKind));

        private NetworkPlayer _player;

        /// <summary>The tool in these hands, or null.</summary>
        public ToolKind? Held
        {
            get
            {
                GameSession session = GameSession.Instance;
                if (session == null || _player == null)
                {
                    return null;
                }

                foreach (ToolKind kind in AllKinds)
                {
                    if (session.HolderOf(kind) == _player.OwnerId)
                    {
                        return kind;
                    }
                }

                return null;
            }
        }

        public bool HasTool => Held.HasValue;

        public bool IsHolding(ToolKind kind) => Held == kind;

        /// <summary>Puts whatever is in these hands back in its bracket.</summary>
        public void PutBack()
        {
            ToolKind? held = Held;
            if (held.HasValue)
            {
                GameSession.Instance?.RequestDropTool((byte)held.Value);
            }
        }

        private void Awake()
        {
            _player = GetComponent<NetworkPlayer>();
        }
    }

    /// <summary>Builds the tools and the brackets they live in. Scenery, like the bench.</summary>
    public static class ToolRackBuilder
    {
        public static void Build(Transform root, DepotGreyboxConfig config, VisualTheme theme, Vector3 at)
        {
            var bracket = new GameObject("MopBracket").transform;
            bracket.SetParent(root, false);
            bracket.localPosition = at;

            Material metal = MaterialKit.Matte(theme.metalDark);
            PartKit.Box(bracket, "Plate", new Vector3(0f, config.mopRestHeight, -0.06f),
                new Vector3(0.1f, 0.24f, 0.05f), metal);

            PartKit.Cylinder(bracket, "Hook", new Vector3(0f, config.mopRestHeight, -0.02f),
                0.02f, 0.1f, metal, 6).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // "In its place" is a transform, not a position: the mop stands on the floor and leans
            // back into the hook, which is where a mop actually lives and what the hook is for.
            var home = new GameObject("MopHome").transform;
            home.SetParent(bracket, false);
            home.localPosition = new Vector3(0f, 0.02f, 0f);
            home.localRotation = Quaternion.Euler(14f, 0f, 0f);

            Transform mop = ToolKit.Mop(root, theme, config.mopLength);
            mop.SetParent(home, false);

            mop.gameObject.AddComponent<SharedTool>().Configure(
                ToolKind.Mop, home, config.mopHandOffset, config.mopHandAngles);
        }
    }
}
