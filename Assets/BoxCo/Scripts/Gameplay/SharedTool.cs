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
        Mop = 0,
        Stamp = 1,
        Rag = 2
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
        private Vector3 _focusOffset;
        private Transform _drum;
        private int _drumFaces;
        private int _shownHolder = -2;
        private float _focus;

        /// <summary>
        /// Brought up in front of the face to be fiddled with - the drum of a stamp, say. Set by
        /// whoever is holding it; purely local, because the gesture is not something the depot has to
        /// agree about, only its result.
        /// </summary>
        public bool Focused { get; set; }

        public ToolKind Kind => _kind;

        /// <summary>Whose hands it is in right now, or -1 for "in its bracket".</summary>
        public int Holder => GameSession.Instance != null ? GameSession.Instance.HolderOf(_kind) : -1;

        public void Configure(ToolKind kind, Transform home, Vector3 handOffset, Vector3 handAngles)
        {
            _kind = kind;
            _home = home;
            _handOffset = handOffset;
            _handAngles = handAngles;
            _focusOffset = handOffset;
            _collider = GetComponentInChildren<Collider>();
        }

        /// <summary>A tool with something to read on it: where it goes when it is brought up close.</summary>
        public void ConfigureFocus(Vector3 focusOffset, Transform drum, int drumFaces)
        {
            _focusOffset = focusOffset;
            _drum = drum;
            _drumFaces = Mathf.Max(1, drumFaces);
        }

        /// <summary>Turns the drum so the given slot is the one facing the player.</summary>
        public void ShowSlot(int slot)
        {
            if (_drum != null)
            {
                _drum.localRotation = Quaternion.Euler(-360f / _drumFaces * slot, 0f, 0f);
            }
        }

        private void Update()
        {
            int holder = Holder;
            if (holder != _shownHolder)
            {
                _shownHolder = holder;
                Reparent(holder);
            }

            if (holder < 0)
            {
                Focused = false;
                _focus = 0f;
                return;
            }

            // Eased rather than snapped: the stamp comes up to be read and goes back down, and a tool
            // that teleported between the two would read as a glitch rather than as a gesture.
            _focus = Mathf.MoveTowards(_focus, Focused ? 1f : 0f, 6f * Time.deltaTime);
            transform.localPosition = Vector3.Lerp(_handOffset, _focusOffset, _focus);
            transform.localRotation = Quaternion.Slerp(
                Quaternion.Euler(_handAngles), Quaternion.identity, _focus);
        }

        private void Reparent(int holder)
        {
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

        /// <summary>The tool of a kind anywhere in the depot. There is only ever one of each.</summary>
        public static SharedTool Find(ToolKind kind)
        {
            foreach (SharedTool tool in Object.FindObjectsByType<SharedTool>(FindObjectsSortMode.None))
            {
                if (tool._kind == kind)
                {
                    return tool;
                }
            }

            return null;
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
            ToolKind.Stamp => "штамп",
            ToolKind.Rag => "тряпочка",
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
        /// <summary>The stamp and the rag, on their own little bench where cargo is read.</summary>
        public static void BuildMarking(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme, Vector3 at)
        {
            Visual.StampSlots.Ensure(balance.stampSlots, config.stampInkColor);

            var bench = new GameObject("MarkingBench").transform;
            bench.SetParent(root, false);
            bench.localPosition = at;

            Material metal = MaterialKit.Matte(theme.metalDark);
            PartKit.Box(bench, "Top", new Vector3(0f, config.markingBenchHeight, 0f),
                new Vector3(0.7f, 0.06f, 0.4f), MaterialKit.Matte(theme.wood));

            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(bench, "Leg", new Vector3(s * 0.3f, config.markingBenchHeight * 0.5f, 0f),
                    new Vector3(0.06f, config.markingBenchHeight, 0.3f), metal);
            }

            BuildTool(bench, ToolKind.Stamp, new Vector3(-0.18f, config.markingBenchHeight + 0.03f, 0f),
                config, theme, balance);

            BuildTool(bench, ToolKind.Rag, new Vector3(0.2f, config.markingBenchHeight + 0.03f, 0f),
                config, theme, balance);
        }

        private static void BuildTool(
            Transform bench, ToolKind kind, Vector3 at, DepotGreyboxConfig config, VisualTheme theme,
            BalanceConfig balance)
        {
            var home = new GameObject($"{kind}Home").transform;
            home.SetParent(bench, false);
            home.localPosition = at;

            Transform tool;
            Transform drum = null;
            if (kind == ToolKind.Stamp)
            {
                tool = ToolKit.Stamp(home, theme, config.stampInkColor, balance.stampSlots, out drum);
            }
            else
            {
                tool = ToolKit.Rag(home, theme);
            }

            var shared = tool.gameObject.AddComponent<SharedTool>();
            shared.Configure(kind, home, config.stampHandOffset, config.stampHandAngles);
            if (kind == ToolKind.Stamp)
            {
                shared.ConfigureFocus(config.stampFocusOffset, drum, balance.stampSlots);
            }
        }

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
