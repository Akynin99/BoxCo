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
        Knife = 3
    }

    /// <summary>
    /// A shared tool can be in its bracket, in a player's hand or loose in the depot.
    /// The session replicates the holder and the host's physics pose while loose.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SharedTool : MonoBehaviour, IInteractable
    {
        private ToolKind _kind;
        private Transform _home;
        private Collider _collider;
        private Visual.StampFace _face;
        private int _faceSlots = 1;
        private int _previewSlot;
        private int _previewFrame = -10;
        public DroppedItemBody Body { get; private set; }
        internal Collider Probe => _collider;
        internal Collider HomeProbe { get; private set; }
        private bool _hidden;

        public ToolKind Kind => _kind;

        /// <summary>Whose hands it is in right now, or -1 when unheld.</summary>
        public int Holder => GameSession.Instance != null ? GameSession.Instance.HolderOf(_kind) : -1;

        /// <summary>
        /// A tool and its home. Where it sits in the hand is not its own business: the holder's carrier lays
        /// every held item the same way (<see cref="ParcelCarrier.ApplyHeldItemPose"/>), from the pose table.
        /// </summary>
        public void Configure(ToolKind kind, Transform home, VisualTheme theme)
        {
            _kind = kind;
            _home = home;
            _collider = GetComponent<Collider>();
            Body = gameObject.AddComponent<DroppedItemBody>();
            if (kind != ToolKind.Mop)
            {
                PartKit.Box(home, "Bracket", new Vector3(0f, 0.025f, -0.04f),
                    new Vector3(0.16f, 0.05f, 0.05f), MaterialKit.Matte(theme.metal));
            }
            var hook = home.gameObject.AddComponent<BoxCollider>();
            hook.center = new Vector3(0f, 0.08f, 0f);
            hook.size = new Vector3(0.24f, 0.18f, 0.2f);
            hook.enabled = false;
            HomeProbe = hook;
            home.gameObject.AddComponent<ToolHome>().Configure(this);
        }

        /// <summary>
        /// Draws the tool or not, without moving it. The stamp seated in the desk's holder is still in its
        /// holder's hands as far as the host is concerned - the host only takes a drawing from whoever holds
        /// the stamp - so what changes is what everybody sees: the holder shows it, and the hand does not.
        /// </summary>
        public void SetHidden(bool hidden)
        {
            if (_hidden == hidden)
            {
                return;
            }

            _hidden = hidden;
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = !hidden;
            }
        }

        /// <summary>A tool with something to read on it: the card on the stamp's back.</summary>
        public void ConfigureFace(Visual.StampFace face, int slots)
        {
            _face = face;
            _faceSlots = Mathf.Max(1, slots);
        }

        /// <summary>
        /// Shows a slot on the card this frame - the one being rolled to in the holder's close look. Without
        /// a call the card shows the session's selected slot, which is what every other machine sees.
        /// </summary>
        public void ShowSlot(int slot)
        {
            _previewSlot = slot;
            _previewFrame = Time.frameCount;
            _face?.Show(slot, _faceSlots);
        }

        private void Update()
        {
            if (_face != null && Time.frameCount - _previewFrame > 1 && GameSession.Instance != null)
            {
                _face.Show(GameSession.Instance.StampSlot, _faceSlots);
            }

            GameSession session = GameSession.Instance;
            int holder = Holder;
            HomeProbe.enabled = holder >= 0;
            if (holder < 0 && session != null && session.TryGetDropped(DroppedItemBody.ToolKey(_kind), out DroppedPose pose))
            {
                Body.ShowLoose(pose, session.IsServerStarted);
                return;
            }
            Body.StopLoose();
            NetworkPlayer owner = holder >= 0 ? NetworkPlayer.Find(holder) : null;
            Transform target = owner != null && owner.Carrier != null ? owner.Carrier.Hand : _home;
            if (target != null && transform.parent != target)
            {
                transform.SetParent(target, false);
                transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            _collider.enabled = holder < 0;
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
            ToolKind.Knife => "нож",
            _ => "инструмент"
        };
    }

    public sealed class ToolHome : MonoBehaviour, IInteractable
    {
        private SharedTool _tool;

        public void Configure(SharedTool tool) => _tool = tool;

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = null;
            if (interactor.HeldTool != _tool.Kind) return false;
            prompt = $"[ЛКМ] Вернуть на место: {SharedTool.NameOf(_tool.Kind)}";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (interactor.HeldTool == _tool.Kind)
                GameSession.Instance?.RequestReturnTool((byte)_tool.Kind);
        }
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

        private void Awake()
        {
            _player = GetComponent<NetworkPlayer>();
        }
    }

    /// <summary>Builds the tools and the brackets they live in. Scenery, like the bench.</summary>
    public static class ToolRackBuilder
    {
        /// <summary>
        /// The player's desk in the staff room (prototype scene, 4): the laptop that buys things at night,
        /// the tablet that opens the stamp editor, and the unrolled drum lying ready but switched off.
        /// Whoever uses it stands on its local -Z side.
        /// </summary>
        public static void BuildBaseDesk(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme, Vector3 at,
            float yaw)
        {
            Visual.StampSlots.Ensure(balance.stampSlots, config.stampInkColor);

            var desk = new GameObject("BaseDesk").transform;
            desk.SetParent(root, false);
            desk.localPosition = at;
            desk.localRotation = Quaternion.Euler(0f, yaw, 0f);

            float top = config.baseDeskHeight;
            Material metal = MaterialKit.Matte(theme.metalDark);
            Material wood = MaterialKit.Matte(theme.wood);

            PartKit.Box(desk, "Top", new Vector3(0f, top, 0f), new Vector3(1.4f, 0.06f, 0.6f), wood, 0.012f);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(desk, "Leg", new Vector3(s * 0.62f, top * 0.5f, 0f),
                    new Vector3(0.07f, top, 0.5f), metal);
            }

            // Solid below the top only, so the laptop and the tablet above it are still what the aim finds.
            var body = desk.gameObject.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, (top - 0.04f) * 0.5f, 0f);
            body.size = new Vector3(1.4f, top - 0.04f, 0.6f);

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

            // The laptop at the other end of the desk, screen towards whoever stands there: purchases,
            // expansion and, later, letters and progression (prototype scene §5.1).
            Transform laptop = DecorKit.Laptop(desk, theme, new Vector3(-0.4f, top + 0.003f, 0.05f), 180f);
            var laptopProbe = laptop.gameObject.AddComponent<BoxCollider>();
            laptopProbe.center = new Vector3(0f, 0.1f, 0f);
            laptopProbe.size = new Vector3(0.38f, 0.24f, 0.3f);
            laptop.gameObject.AddComponent<ShopLedger>();

            // Where the stamp is seated to be edited, at the back of the desk clear of the unrolled strip.
            BuildStampHolder(desk, config, balance, theme, new Vector3(0.17f, top, 0.22f));

            // Added last, when everything it is handed already exists.
            tablet.gameObject.AddComponent<BaseDesk>()
                .Configure(rig, panels, field, pencil, doneTab, viewPose);
        }

        /// <summary>
        /// The stamp's holder on the desk (§02.1 «Редактор печатей»): a cradle that leans the stamp back with
        /// the selected drawing facing whoever stands at the desk. The stamp itself hangs on the tool panel -
        /// that is its one home - and is only ever seated here by the person holding it, so the cradle shows
        /// a copy of the stamp for as long as that person keeps it seated (<see cref="StampHolder"/>).
        /// </summary>
        private static void BuildStampHolder(
            Transform desk, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme, Vector3 at)
        {
            var holder = new GameObject("StampHolder").transform;
            holder.SetParent(desk, false);
            holder.localPosition = at;

            Material metal = MaterialKit.Matte(theme.metalDark);
            Material steel = MaterialKit.Matte(theme.metal);
            PartKit.Box(holder, "Base", new Vector3(0f, 0.01f, 0f), new Vector3(0.15f, 0.02f, 0.15f), metal, 0.005f);

            var seat = new GameObject("Seat").transform;
            seat.SetParent(holder, false);
            seat.localPosition = new Vector3(0f, 0.105f, -0.01f);
            seat.localRotation = Quaternion.Euler(10f, 0f, 0f);
            PartKit.Box(seat, "Rest", new Vector3(0f, 0.08f, -0.13f), new Vector3(0.11f, 0.16f, 0.012f), steel, 0.004f);

            // A copy of the stamp for the cradle to show; the real one is never moved off its owner's hand.
            Transform dummy = ToolKit.Stamp(seat, theme, config.stampInkColor, balance.stampSlots, out Visual.StampFace face);
            Object.Destroy(dummy.GetComponent<Collider>());

            var probe = holder.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(0f, 0.1f, 0f);
            probe.size = new Vector3(0.17f, 0.2f, 0.17f);

            holder.gameObject.AddComponent<StampHolder>().Configure(dummy, face, balance.stampSlots);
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

            // The pencil, standing point down wherever the hand is; the editor turns it over to rub out.
            pencil = ToolKit.Pencil(rig, theme, Visual.StampSlots.Ink);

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

        /// <summary>
        /// The tool panel on the warehouse wall (prototype scene, 21): a pegboard with the stamp, the knife
        /// and the rag standing on its ledge. `at` is the middle of the ledge, against the wall face; the
        /// panel faces local +Z, away from the wall.
        /// </summary>
        public static void BuildToolPanel(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme, Vector3 at,
            float yaw)
        {
            Visual.StampSlots.Ensure(balance.stampSlots, config.stampInkColor);

            Transform panel = DecorKit.Pegboard(root, theme, at, yaw, config.toolPanelWidth);
            panel.name = "ToolPanel";

            float step = config.toolPanelWidth / 3f;
            BuildTool(panel, ToolKind.Stamp, new Vector3(-step, 0f, 0.07f), config, theme, balance);
            BuildTool(panel, ToolKind.Knife, new Vector3(0f, 0f, 0.07f), config, theme, balance);
            BuildTool(panel, ToolKind.Rag, new Vector3(step, 0f, 0.07f), config, theme, balance);
        }

        /// <summary>One tool, its home, and the little extras a tool with a face needs.</summary>
        private static void BuildTool(
            Transform holder, ToolKind kind, Vector3 at, DepotGreyboxConfig config, VisualTheme theme,
            BalanceConfig balance)
        {
            var home = new GameObject($"{kind}Home").transform;
            home.SetParent(holder, false);
            home.localPosition = at;

            Transform tool;
            Visual.StampFace face = null;
            switch (kind)
            {
                case ToolKind.Stamp:
                    tool = ToolKit.Stamp(home, theme, config.stampInkColor, balance.stampSlots, out face);
                    home.localRotation = Quaternion.Euler(-25f, 0f, 0f);
                    break;

                case ToolKind.Knife:
                    tool = ToolKit.Knife(home, theme);
                    break;

                default:
                    tool = ToolKit.Rag(home, theme);
                    break;
            }

            var shared = tool.gameObject.AddComponent<SharedTool>();
            shared.Configure(kind, home, theme);
            if (kind == ToolKind.Stamp)
            {
                shared.ConfigureFace(face, balance.stampSlots);
            }
        }

        /// <summary>The mop standing in its bucket in the staff room (prototype scene, 22).</summary>
        public static void BuildMopBucket(Transform root, DepotGreyboxConfig config, VisualTheme theme, Vector3 at)
        {
            Transform bucket = DecorKit.MopBucket(root, theme, at);

            // "In its place" is a transform, not a position: the mop stands in the bucket, leaning on its
            // rim, which is where a mop actually lives.
            var home = new GameObject("MopHome").transform;
            home.SetParent(bucket, false);
            home.localPosition = new Vector3(0f, 0.04f, -0.04f);
            home.localRotation = Quaternion.Euler(-8f, 0f, 0f);

            Transform mop = ToolKit.Mop(root, theme, config.mopLength);
            mop.SetParent(home, false);

            mop.gameObject.AddComponent<SharedTool>().Configure(ToolKind.Mop, home, theme);
        }
    }
}
