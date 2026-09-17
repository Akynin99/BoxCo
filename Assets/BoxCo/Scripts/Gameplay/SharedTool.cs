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
        Rag = 2,

        /// <summary>The pallet jack. Pushed along the floor rather than held, but it is still "in hand".</summary>
        Jack = 3,

        Knife = 4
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
        private bool _grounded;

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

        /// <summary>
        /// A tool that stays on the floor - the jack - follows the holder's feet rather than their hand,
        /// so it rolls along in front of them instead of floating at chest height.
        /// </summary>
        public void ConfigureGrounded()
        {
            _grounded = true;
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

            if (holder < 0 || _grounded)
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
            if (_grounded && owner != null)
            {
                hand = owner.transform;
            }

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
                    : $"{name} — занято: {NetworkPlayer.NameFor(holder)}";
                return true;
            }

            if (interactor.Carrier.IsCarrying || interactor.HandsBusy)
            {
                prompt = $"{name} — сначала освободить руки";
                return true;
            }

            prompt = $"[ЛКМ] Взять: {name}";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (Holder < 0 && !interactor.Carrier.IsCarrying && !interactor.HandsBusy)
            {
                GameSession.Instance?.RequestTakeTool((byte)_kind);
            }
        }

        public static string NameOf(ToolKind kind) => kind switch
        {
            ToolKind.Mop => "швабра",
            ToolKind.Stamp => "штамп",
            ToolKind.Rag => "тряпочка",
            ToolKind.Jack => "рохля",
            ToolKind.Knife => "нож",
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

        /// <summary>A heap of film in these hands. Not a tool, but it fills them just the same.</summary>
        public bool HasRubbish =>
            GameSession.Instance != null && _player != null
            && GameSession.Instance.RubbishCarriedBy(_player.OwnerId) >= 0;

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
        /// <summary>
        /// The base desk: the stamp in its holder, the rag beside it, the tablet that opens the
        /// editor, and the unrolled drum lying ready but switched off.
        ///
        /// One piece of furniture rather than two, because §02.1's holder and the stamp's home are the
        /// same thing - "put the stamp back" and "put the stamp in the machine" are one gesture.
        /// </summary>
        public static void BuildBaseDesk(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme, Vector3 at)
        {
            Visual.StampSlots.Ensure(balance.stampSlots, config.stampInkColor);

            var desk = new GameObject("BaseDesk").transform;
            desk.SetParent(root, false);
            desk.localPosition = at;

            float top = config.baseDeskHeight;
            Material metal = MaterialKit.Matte(theme.metalDark);
            Material wood = MaterialKit.Matte(theme.wood);

            PartKit.Box(desk, "Top", new Vector3(0f, top, 0f), new Vector3(1.4f, 0.06f, 0.6f), wood, 0.012f);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(desk, "Leg", new Vector3(s * 0.62f, top * 0.5f, 0f),
                    new Vector3(0.07f, top, 0.5f), metal);
            }

            // The tablet: a slate of card on a little easel, pressed to start drawing.
            var tablet = new GameObject("Tablet").transform;
            tablet.SetParent(desk, false);
            tablet.localPosition = new Vector3(0.42f, top + 0.05f, 0.05f);
            tablet.localRotation = Quaternion.Euler(-62f, 0f, 0f);

            PartKit.Box(tablet, "Slate", Vector3.zero, new Vector3(0.3f, 0.38f, 0.02f),
                MaterialKit.Matte(theme.label), 0.008f);
            PartKit.Box(tablet, "Clip", new Vector3(0f, 0.17f, 0.016f),
                new Vector3(0.12f, 0.035f, 0.015f), metal);

            var probe = tablet.gameObject.AddComponent<BoxCollider>();
            probe.size = new Vector3(0.34f, 0.42f, 0.08f);

            Transform[] panels = BuildEditorRig(desk, config, balance, theme, top,
                out Renderer field, out Transform pencil, out Transform doneTab, out Transform viewPose,
                out Transform rig);

            BuildTool(desk, ToolKind.Stamp, new Vector3(-0.45f, top + 0.03f, 0f), config, theme, balance);
            BuildTool(desk, ToolKind.Rag, new Vector3(-0.15f, top + 0.03f, 0.02f), config, theme, balance);
            BuildTool(desk, ToolKind.Knife, new Vector3(0.1f, top + 0.03f, -0.12f), config, theme, balance);

            // The ledger: a closed book at the other end of the desk, where the money goes at night.
            var ledger = new GameObject("Ledger").transform;
            ledger.SetParent(desk, false);
            ledger.localPosition = new Vector3(-0.42f, top + 0.03f, 0.02f);
            ledger.localRotation = Quaternion.Euler(0f, -8f, 0f);
            PartKit.Box(ledger, "Cover", new Vector3(0f, 0.02f, 0f), new Vector3(0.24f, 0.04f, 0.32f),
                MaterialKit.Matte(theme.cardboardDark), 0.004f);
            PartKit.Box(ledger, "Pages", new Vector3(0.01f, 0.02f, 0f), new Vector3(0.22f, 0.03f, 0.3f),
                MaterialKit.Matte(theme.label));
            var ledgerProbe = ledger.gameObject.AddComponent<BoxCollider>();
            ledgerProbe.center = new Vector3(0f, 0.03f, 0f);
            ledgerProbe.size = new Vector3(0.28f, 0.08f, 0.36f);
            ledger.gameObject.AddComponent<ShopLedger>();

            // Added last, when everything it is handed already exists.
            tablet.gameObject.AddComponent<BaseDesk>()
                .Configure(rig, panels, field, pencil, doneTab, viewPose);
        }

        /// <summary>
        /// The drum unrolled: a strip of paper with one frame per slot, the big square the chosen one
        /// is worked on, a pencil, and the tab that finishes. Built once and left switched off.
        /// </summary>
        private static Transform[] BuildEditorRig(
            Transform desk, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme, float top,
            out Renderer field, out Transform pencil, out Transform doneTab, out Transform viewPose,
            out Transform rig)
        {
            rig = new GameObject("EditorRig").transform;
            rig.SetParent(desk, false);
            rig.localPosition = new Vector3(0f, top + 0.035f, 0f);

            Material paper = MaterialKit.Matte(theme.label);
            Material board = MaterialKit.Matte(theme.cardboardDark);

            // The strip itself, lying flat and running across the desk.
            int slots = Mathf.Max(1, balance.stampSlots);
            float frame = 0.08f;
            float stripWidth = slots * frame + 0.04f;
            PartKit.Box(rig, "Strip", new Vector3(0f, 0f, -0.17f),
                new Vector3(stripWidth, 0.004f, frame + 0.03f), paper);

            var panels = new Transform[slots];
            for (int i = 0; i < slots; i++)
            {
                float x = (i - (slots - 1) * 0.5f) * frame;

                var panel = new GameObject($"Panel_{i}").transform;
                panel.SetParent(rig, false);
                panel.localPosition = new Vector3(x, 0f, -0.17f);

                GameObject plate = PartKit.Place(panel, "Drawing", new Vector3(0f, 0.004f, 0f),
                    MeshKit.Decal(), Visual.StampSlots.MaterialOf(i, Visual.StampSlots.LatestRevision(i)));
                plate.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                plate.transform.localScale = new Vector3(frame * 0.8f, frame * 0.8f, 1f);

                var hit = panel.gameObject.AddComponent<BoxCollider>();
                hit.size = new Vector3(frame, 0.02f, frame);
                panels[i] = panel;
            }

            // The working square, bigger and nearer the reader than the strip.
            var fieldRoot = new GameObject("Field").transform;
            fieldRoot.SetParent(rig, false);
            fieldRoot.localPosition = new Vector3(-0.06f, 0.002f, 0.06f);
            fieldRoot.localRotation = Quaternion.Euler(90f, 0f, 0f);
            fieldRoot.localScale = Vector3.one * config.editorFieldSize;

            PartKit.Box(rig, "FieldBacking", new Vector3(-0.06f, 0f, 0.06f),
                new Vector3(config.editorFieldSize * 1.12f, 0.004f, config.editorFieldSize * 1.12f), board);

            GameObject sheet = PartKit.Place(fieldRoot, "Sheet", Vector3.zero, MeshKit.Decal(), paper);
            sheet.AddComponent<BoxCollider>().size = new Vector3(1f, 1f, 0.02f);
            field = sheet.GetComponent<Renderer>();

            // The pencil, standing point down wherever the hand is.
            pencil = new GameObject("Pencil").transform;
            pencil.SetParent(rig, false);
            PartKit.Cylinder(pencil, "Body", new Vector3(0f, 0.055f, 0f), 0.006f, 0.1f,
                MaterialKit.Matte(theme.paintYellow), 6);
            PartKit.Frustum(pencil, "Tip", new Vector3(0f, 0.004f, 0f), 0.006f, 0f, 0.016f,
                MaterialKit.Matte(config.stampInkColor), 6);
            PartKit.Cylinder(pencil, "Rubber", new Vector3(0f, 0.112f, 0f), 0.0065f, 0.018f,
                MaterialKit.Matte(theme.paintRed), 6);

            // The tab at the near edge, which slides out a little when the mouse is over it.
            doneTab = new GameObject("DoneTab").transform;
            doneTab.SetParent(rig, false);
            doneTab.localPosition = new Vector3(0.24f, 0f, 0.05f);
            PartKit.Box(doneTab, "Tab", Vector3.zero, new Vector3(0.1f, 0.006f, 0.05f),
                MaterialKit.Emissive(theme.hazard));
            doneTab.gameObject.AddComponent<BoxCollider>().size = new Vector3(0.11f, 0.03f, 0.06f);

            // Where the camera stands: over the desk, looking down the way somebody leaning on it does.
            viewPose = new GameObject("ViewPose").transform;
            viewPose.SetParent(rig, false);
            viewPose.localPosition = new Vector3(0f, config.editorViewHeight, -config.editorViewBack);
            // Aimed between the strip and the working square rather than at the rig's origin, so
            // both are well inside the frame - the strip sat on the very edge of it otherwise.
            viewPose.localRotation = Quaternion.LookRotation(
                new Vector3(0f, -config.editorViewHeight, config.editorViewBack - 0.055f).normalized,
                Vector3.up);

            return panels;
        }

        /// <summary>One tool, its home, and the little extras a tool with a face needs.</summary>
        private static void BuildTool(
            Transform desk, ToolKind kind, Vector3 at, DepotGreyboxConfig config, VisualTheme theme,
            BalanceConfig balance)
        {
            var home = new GameObject($"{kind}Home").transform;
            home.SetParent(desk, false);
            home.localPosition = at;

            Transform tool;
            Transform drum = null;
            switch (kind)
            {
                case ToolKind.Stamp:
                    tool = ToolKit.Stamp(home, theme, config.stampInkColor, balance.stampSlots, out drum);
                    break;

                case ToolKind.Knife:
                    tool = ToolKit.Knife(home, theme);
                    break;

                default:
                    tool = ToolKit.Rag(home, theme);
                    break;
            }

            var shared = tool.gameObject.AddComponent<SharedTool>();
            shared.Configure(kind, home, config.stampHandOffset, config.stampHandAngles);
            if (kind == ToolKind.Stamp)
            {
                shared.ConfigureFocus(config.stampFocusOffset, drum, balance.stampSlots);
            }
        }

        /// <summary>
        /// The pallet jack, parked against the bay wall. It is the one tool with no hook: it stands on
        /// the floor, and "in its place" is a painted rectangle.
        /// </summary>
        public static void BuildJack(Transform root, DepotGreyboxConfig config, VisualTheme theme, Vector3 at)
        {
            var home = new GameObject("JackHome").transform;
            home.SetParent(root, false);
            home.localPosition = at;
            home.localRotation = Quaternion.Euler(0f, config.jackHomeYaw, 0f);

            PartKit.Box(home, "Mark", new Vector3(0f, 0.004f, 0.6f), new Vector3(0.9f, 0.006f, 1.6f),
                MaterialKit.Matte(theme.hazard));

            Transform jack = ToolKit.Jack(home, theme);
            var shared = jack.gameObject.AddComponent<SharedTool>();
            shared.Configure(ToolKind.Jack, home, config.jackHandOffset, Vector3.zero);
            shared.ConfigureGrounded();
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
