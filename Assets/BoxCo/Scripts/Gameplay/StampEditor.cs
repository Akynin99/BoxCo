using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using BoxCo.UI;
using BoxCo.Visual;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The base desk: where the stamp is seated, and where its drawings are made.
    ///
    /// §02.1 puts the editor here and says this desk will later collect the money, the purchases and
    /// the upgrades too. For now it carries the stamp's holder, the rag, and the tablet you press to
    /// start drawing - and the unrolled drum, which is built once and kept hidden, because a strip of
    /// paper with a slot on every frame is not something to allocate each time somebody opens it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BaseDesk : MonoBehaviour, IInteractable
    {
        public static BaseDesk Instance { get; private set; }

        /// <summary>The unrolled strip and everything on it. Off until the editor is open.</summary>
        public Transform Rig { get; private set; }

        /// <summary>One panel per slot, in a row along the strip.</summary>
        public Transform[] Panels { get; private set; }

        /// <summary>The big square the chosen drawing is worked on.</summary>
        public Renderer Field { get; private set; }

        /// <summary>The pencil that stands in for the crosshair while drawing.</summary>
        public Transform Pencil { get; private set; }

        /// <summary>The tab at the end of the strip that finishes the job.</summary>
        public Transform DoneTab { get; private set; }

        /// <summary>Where the tab lies when nobody is pointing at it. Read once, before anything moves it.</summary>
        public Vector3 DoneTabRest { get; private set; }

        /// <summary>Where the camera stands to read the strip.</summary>
        public Transform ViewPose { get; private set; }

        public void Configure(
            Transform rig, Transform[] panels, Renderer field, Transform pencil, Transform doneTab,
            Transform viewPose)
        {
            Rig = rig;
            Panels = panels;
            Field = field;
            Pencil = pencil;
            DoneTab = doneTab;
            DoneTabRest = doneTab != null ? doneTab.localPosition : Vector3.zero;
            ViewPose = viewPose;
            SetRigVisible(false);
        }

        public void SetRigVisible(bool visible)
        {
            if (Rig != null)
            {
                Rig.gameObject.SetActive(visible);
            }
        }

        private void OnEnable() => Instance = this;

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            // The stamp has to be seated in the holder first: drawing on a drum that is not in the machine
            // is not a thing a tablet can do (§02.1 «Вход»).
            StampHolder holder = StampHolder.Instance;
            if (holder != null && holder.IsDocked)
            {
                prompt = "[ЛКМ] Рисовать печати";
                return true;
            }

            GameSession session = GameSession.Instance;
            int who = session != null ? session.HolderOf(ToolKind.Stamp) : -1;
            if (who >= 0 && NetworkPlayer.Local != null && who == NetworkPlayer.Local.OwnerId)
            {
                prompt = "Сначала вставить штамп в держатель";
            }
            else if (who >= 0)
            {
                prompt = $"Штамп занят: {NetworkPlayer.NameFor(who)}";
            }
            else
            {
                prompt = "Нужен штамп: принесите его и вставьте в держатель";
            }

            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            StampHolder holder = StampHolder.Instance;
            if (holder != null && holder.IsDocked)
            {
                StampEditor.Ensure(interactor.gameObject).Open(this);
            }
        }
    }

    /// <summary>
    /// The cradle on the base desk that the stamp is seated in to be edited (§02.1 «Вход»).
    ///
    /// The stamp has one home, its place on the tool panel, and one replicated fact about it: whose hands it
    /// is in. This is not a second home. Seating the stamp is something the person holding it does to it, and
    /// it stays theirs while it is seated - which is also what the host needs, because it takes a finished
    /// drawing from whoever holds the stamp and from nobody else, and what keeps the stamp a single shared
    /// thing: nobody else can take it while it sits in somebody's cradle. So the seated state is local to
    /// that person's machine, and it is simply a way of showing the stamp: the copy in the cradle appears,
    /// the real one stops being drawn in the hand. It ends when the person takes the stamp out, hangs it up,
    /// looks at it closely, or walks away from the desk (taking it with them, in hand again).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StampHolder : MonoBehaviour, IInteractable
    {
        public static StampHolder Instance { get; private set; }

        private Transform _dummy;
        private StampFace _face;
        private int _faces = 1;
        private SharedTool _stamp;

        /// <summary>The stamp is seated here, by the person at this machine.</summary>
        public bool IsDocked { get; private set; }

        public void Configure(Transform dummy, StampFace face, int faces)
        {
            _dummy = dummy;
            _face = face;
            _faces = Mathf.Max(1, faces);
            ShowSeated(false);
        }

        private void OnEnable() => Instance = this;

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            SetDocked(false);
        }

        private static bool LocalHoldsStamp
        {
            get
            {
                GameSession session = GameSession.Instance;
                NetworkPlayer me = NetworkPlayer.Local;
                return session != null && me != null && session.HolderOf(ToolKind.Stamp) == me.OwnerId;
            }
        }

        private void Update()
        {
            if (!IsDocked)
            {
                return;
            }

            GameSession session = GameSession.Instance;
            NetworkPlayer me = NetworkPlayer.Local;
            if (!LocalHoldsStamp || me.Carrier == null || me.Carrier.IsInspecting || IsFarFrom(me))
            {
                SetDocked(false);
                return;
            }

            // The copy shows the same drawing the real stamp has.
            _face?.Show(session.StampSlot, _faces);
        }

        private bool IsFarFrom(NetworkPlayer player)
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            float reach = registry != null && registry.Balance != null ? registry.Balance.interactReach : 1.8f;
            Vector3 gap = player.transform.position - transform.position;
            gap.y = 0f;
            return gap.magnitude > reach * 2f;
        }

        private void SetDocked(bool docked)
        {
            if (IsDocked == docked)
            {
                return;
            }

            IsDocked = docked;
            ShowSeated(docked);

            if (_stamp == null)
            {
                _stamp = SharedTool.Find(ToolKind.Stamp);
            }

            if (_stamp != null)
            {
                _stamp.SetHidden(docked);
            }
        }

        private void ShowSeated(bool seated)
        {
            if (_dummy != null)
            {
                _dummy.gameObject.SetActive(seated);
            }
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            GameSession session = GameSession.Instance;
            int who = session != null ? session.HolderOf(ToolKind.Stamp) : -1;

            if (LocalHoldsStamp)
            {
                prompt = IsDocked ? "[ЛКМ] Достать штамп из держателя" : "[ЛКМ] Вставить штамп в держатель";
            }
            else if (who >= 0)
            {
                prompt = $"Держатель штампа — штамп занят: {NetworkPlayer.NameFor(who)}";
            }
            else
            {
                prompt = "Держатель штампа — штамп висит на панели, принесите его сюда";
            }

            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (LocalHoldsStamp)
            {
                SetDocked(!IsDocked);
            }
        }
    }

    /// <summary>
    /// Drawing a stamp's symbols: the drum unrolled on the desk as a strip of paper, a pencil, and a
    /// tab that says done.
    ///
    /// The fifth hand state of §10 - "режим станции" - and the only one in the game: the world keeps
    /// running, the player cannot walk or act in it, and everything they can touch is on the desk in
    /// front of them. Deliberately not a screen: §02.1 asks for a physical, non-electronic tablet, and
    /// this is a real strip of paper looked at by a real camera.
    ///
    /// The drawings are local until the tab is pressed. Then each one that changed goes to the host as a
    /// thousand bits and comes back to everybody as a new revision of that slot, which leaves every print
    /// already made exactly as it was.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StampEditor : MonoBehaviour
    {
        // How long the pencil takes to turn over, and the one thing it needs to know about itself.
        private const float FlipSeconds = 0.12f;

        /// <summary>One slot as it is being worked on: the bits, and the picture of them the paper shows.</summary>
        private sealed class Draft
        {
            public bool[] Pixels;
            public Texture2D Texture;
            public Material Material;
            public bool Dirty;
        }

        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private InteractionHud _hud;
        private PauseMenu _pause;
        private Camera _playerCamera;

        private BaseDesk _desk;
        private Camera _camera;
        private Draft[] _drafts;
        private int _slot = -1;
        private float _flip;
        private BalanceConfig _balance;
        private Vector2Int _lastCell = new Vector2Int(-1, -1);

        // Escape finishes the editor and is also the pause menu's key. The menu comes back a frame later, so
        // the press that closed this does not also open that.
        private bool _pauseWaiting;
        private int _closedFrame;

        public static StampEditor Ensure(GameObject player)
        {
            var editor = player.GetComponent<StampEditor>();
            return editor != null ? editor : player.AddComponent<StampEditor>();
        }

        public bool IsOpen => _desk != null;

        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _interactor = GetComponent<PlayerInteractor>();
            _hud = GetComponent<InteractionHud>();
            _pause = GetComponent<PauseMenu>();
            _playerCamera = GetComponentInChildren<Camera>(true);
            _balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
        }

        private void OnDisable()
        {
            if (IsOpen)
            {
                Close(publish: false);
            }
        }

        public void Open(BaseDesk desk)
        {
            StampHolder holder = StampHolder.Instance;
            if (IsOpen || desk == null || desk.ViewPose == null || _balance == null
                || holder == null || !holder.IsDocked)
            {
                return;
            }

            _desk = desk;
            desk.SetRigVisible(true);

            SetPlayerEnabled(false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            BuildCamera();

            // The strip shows what the drum has now, whatever was drawn since it was last open - by anybody.
            _drafts = new Draft[desk.Panels.Length];
            for (int i = 0; i < desk.Panels.Length; i++)
            {
                ShowOnPanel(i, StampSlots.MaterialOf(i, StampSlots.LatestRevision(i)));
            }

            _flip = 0f;
            ApplyFlip();
            SelectSlot(GameSession.Instance != null ? GameSession.Instance.StampSlot : 0);
        }

        /// <summary>
        /// Leaves the editor. `publish` is the difference between pressing the tab and walking away:
        /// the tab sends every drawing that was changed, and every other way out throws the working copies away.
        /// </summary>
        public void Close(bool publish)
        {
            if (!IsOpen)
            {
                return;
            }

            if (publish && _drafts != null)
            {
                for (int i = 0; i < _drafts.Length; i++)
                {
                    if (_drafts[i] != null && _drafts[i].Dirty)
                    {
                        GameSession.Instance?.RequestStampDrawing((byte)i, StampSlots.PackMask(_drafts[i].Pixels));
                    }
                }
            }

            // Everything back as it was found, so the next visit starts from rest.
            if (_desk.DoneTab != null)
            {
                _desk.DoneTab.localPosition = _desk.DoneTabRest;
            }

            _desk.SetRigVisible(false);
            _desk = null;
            _slot = -1;

            if (_drafts != null)
            {
                foreach (Draft draft in _drafts)
                {
                    if (draft != null)
                    {
                        Destroy(draft.Material);
                        Destroy(draft.Texture);
                    }
                }

                _drafts = null;
            }

            if (_camera != null)
            {
                Destroy(_camera.gameObject);
                _camera = null;
            }

            // Only the component was switched off, never its object: the audio listener lives on it,
            // and a scene with none of those spends the whole visit in silence.
            if (_playerCamera != null)
            {
                _playerCamera.enabled = true;
            }

            SetPlayerEnabled(true);
        }

        private void Update()
        {
            if (_pauseWaiting && Time.frameCount != _closedFrame)
            {
                _pauseWaiting = false;
                if (_pause != null)
                {
                    _pause.enabled = true;
                }
            }

            if (!IsOpen || Mouse.current == null)
            {
                return;
            }

            if ((GameConsole.Local != null && GameConsole.Local.IsOpen)
                || Time.frameCount == GameConsole.ClosedFrame)
            {
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                // Escape is the spare way out of the editor (§02.1), and it keeps the drawing: the
                // tab and Escape both finish, because a strip of paper does not have a cancel.
                Close(publish: true);
                return;
            }

            // The pencil turns over while the right button is down and back when it comes up, wherever it is.
            _flip = Mathf.MoveTowards(_flip, Mouse.current.rightButton.isPressed ? 1f : 0f, Time.deltaTime / FlipSeconds);
            ApplyFlip();

            // The pencil is the pointer over the paper; off the paper there is nothing to draw with, so the
            // ordinary cursor is back.
            bool overRig = AimAtRig(out RaycastHit hit);
            if (_hud != null && _hud.StampEditorContainsPointer(Mouse.current.position.ReadValue()))
            {
                Cursor.visible = true;
                HoverTab(false);
                _lastCell = new Vector2Int(-1, -1);
                return;
            }
            Cursor.visible = !overRig;

            bool overTab = overRig && (hit.transform == _desk.DoneTab || hit.transform.IsChildOf(_desk.DoneTab));
            HoverTab(overTab);

            if (!overRig)
            {
                _lastCell = new Vector2Int(-1, -1);
                return;
            }

            if (_desk.Pencil != null)
            {
                _desk.Pencil.position = hit.point + Vector3.up * (ToolKit.PencilLength * 0.5f);
            }

            if (overTab)
            {
                _lastCell = new Vector2Int(-1, -1);
                if (Mouse.current.leftButton.wasPressedThisFrame)
                {
                    Close(publish: true);
                }

                return;
            }

            for (int i = 0; i < _desk.Panels.Length; i++)
            {
                if (_desk.Panels[i] != null && hit.transform.IsChildOf(_desk.Panels[i])
                    && Mouse.current.leftButton.wasPressedThisFrame)
                {
                    SelectSlot(i);
                    return;
                }
            }

            if (_desk.Field != null && hit.transform == _desk.Field.transform)
            {
                Paint(hit);
            }
            else
            {
                // Out of the square mid-stroke: the line starts afresh when the pencil comes back, rather
                // than being ruled across the paper from where it left.
                _lastCell = new Vector2Int(-1, -1);
            }
        }

        /// <summary>
        /// What the mouse is over on the desk. The editor does its own picking rather than borrowing
        /// the player's aim: the player is switched off, and everything here is within arm's length of
        /// a camera that is not theirs.
        /// </summary>
        private bool AimAtRig(out RaycastHit hit)
        {
            hit = default;
            if (_camera == null)
            {
                return false;
            }

            Ray ray = _camera.ScreenPointToRay(Mouse.current.position.ReadValue());
            return Physics.Raycast(ray, out hit, 4f, ~0, QueryTriggerInteraction.Ignore)
                   && hit.transform.IsChildOf(_desk.Rig);
        }

        /// <summary>
        /// Ink where the mouse is, rubber where the right button is - §02.1's pencil turned over.
        ///
        /// Painted as a line from the last cell to this one rather than a dot per frame, or a quick
        /// drag would leave a row of freckles at whatever the frame rate happens to be.
        /// </summary>
        private void Paint(RaycastHit hit)
        {
            bool ink = Mouse.current.leftButton.isPressed;
            bool rub = Mouse.current.rightButton.isPressed;
            if (!ink && !rub)
            {
                _lastCell = new Vector2Int(-1, -1);
                return;
            }

            Draft draft = _slot >= 0 ? _drafts[_slot] : null;
            if (draft == null)
            {
                return;
            }

            Vector3 local = _desk.Field.transform.InverseTransformPoint(hit.point);
            int n = StampSlots.Resolution;
            var cell = new Vector2Int(
                Mathf.Clamp(Mathf.FloorToInt((local.x + 0.5f) * n), 0, n - 1),
                Mathf.Clamp(Mathf.FloorToInt((local.y + 0.5f) * n), 0, n - 1));

            // Both buttons down is the rubber: the pencil is turned over, and the turned pencil cannot write.
            bool write = ink && !rub;
            if (_lastCell.x >= 0)
            {
                int steps = Mathf.Max(Mathf.Abs(cell.x - _lastCell.x), Mathf.Abs(cell.y - _lastCell.y));
                for (int i = 1; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    Brush(draft, Mathf.RoundToInt(Mathf.Lerp(_lastCell.x, cell.x, t)),
                        Mathf.RoundToInt(Mathf.Lerp(_lastCell.y, cell.y, t)), write);
                }
            }
            Brush(draft, cell.x, cell.y, write);

            _lastCell = cell;
            draft.Texture.Apply(false);
        }

        private void Brush(Draft draft, int x, int y, bool ink)
        {
            float width = ink ? 1f : Mathf.Clamp(_balance.stampEraserWidth, 1f, StampSlots.Resolution);
            int first = Mathf.CeilToInt(-width * 0.5f);
            int last = Mathf.CeilToInt(width * 0.5f) - 1;
            for (int dy = first; dy <= last; dy++)
            {
                for (int dx = first; dx <= last; dx++)
                {
                    Set(draft, x + dx, y + dy, ink);
                }
            }
        }

        /// <summary>Only this working copy changes; Done/Escape publishes it as an ordinary new revision.</summary>
        public void ClearSelectedDrawing()
        {
            if (!IsOpen || _slot < 0 || _drafts == null)
            {
                return;
            }
            Draft draft = _drafts[_slot];
            if (draft == null)
            {
                return;
            }
            for (int y = 0; y < StampSlots.Resolution; y++)
            {
                for (int x = 0; x < StampSlots.Resolution; x++)
                {
                    Set(draft, x, y, false);
                }
            }
            _lastCell = new Vector2Int(-1, -1);
            draft.Texture.Apply(false);
        }

        private static void Set(Draft draft, int x, int y, bool ink)
        {
            int n = StampSlots.Resolution;
            if (x < 0 || y < 0 || x >= n || y >= n || draft.Pixels[y * n + x] == ink)
            {
                return;
            }

            draft.Pixels[y * n + x] = ink;
            draft.Dirty = true;

            // The ink the prints will be made in, so what is on the paper is what comes off the stamp.
            draft.Texture.SetPixel(x, y, ink ? StampSlots.Ink : Color.clear);
        }

        private void SelectSlot(int slot)
        {
            if (_desk == null || slot < 0 || slot >= _desk.Panels.Length)
            {
                return;
            }

            _slot = slot;
            _lastCell = new Vector2Int(-1, -1);

            // A slot is worked on from the first time it is picked until the tab is pressed, however many
            // others are picked in between, and its strip frame shows the work as it goes.
            if (_drafts[slot] == null)
            {
                _drafts[slot] = NewDraft(slot);
                ShowOnPanel(slot, _drafts[slot].Material);
            }

            if (_desk.Field != null)
            {
                _desk.Field.sharedMaterial = _drafts[slot].Material;
            }

            // The chosen slot stands a little proud of the strip, which is the whole of "selected".
            for (int i = 0; i < _desk.Panels.Length; i++)
            {
                if (_desk.Panels[i] != null)
                {
                    Vector3 at = _desk.Panels[i].localPosition;
                    _desk.Panels[i].localPosition = new Vector3(at.x, i == slot ? 0.012f : 0f, at.z);
                }
            }
        }

        private static Draft NewDraft(int slot)
        {
            int n = StampSlots.Resolution;
            var draft = new Draft
            {
                Pixels = StampSlots.UnpackLatest(slot),
                Texture = new Texture2D(n, n, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                }
            };

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    draft.Texture.SetPixel(x, y, draft.Pixels[y * n + x] ? StampSlots.Ink : Color.clear);
                }
            }

            draft.Texture.Apply(false);
            draft.Material = MaterialKit.Decal(draft.Texture);
            return draft;
        }

        private void ShowOnPanel(int slot, Material material)
        {
            Transform drawing = _desk.Panels[slot] != null ? _desk.Panels[slot].Find("Drawing") : null;
            var renderer = drawing != null ? drawing.GetComponent<Renderer>() : null;
            if (renderer != null && material != null)
            {
                renderer.sharedMaterial = material;
            }
        }

        /// <summary>
        /// Turns the pencil about its own middle, so the end that touches the paper is the point or the
        /// rubber, and the half turn passes through lying flat (§02.1: «Удержание ПКМ переворачивает карандаш
        /// резинкой вниз»).
        /// </summary>
        private void ApplyFlip()
        {
            if (_desk != null && _desk.Pencil != null)
            {
                _desk.Pencil.localRotation = Quaternion.Euler(Mathf.SmoothStep(0f, 180f, _flip), 0f, 0f);
            }
        }

        /// <summary>
        /// The tab slides a little towards the person drawing while the mouse is on it, and back when it
        /// leaves - wherever the mouse has gone, which is why this runs every frame and not only over the tab.
        /// </summary>
        private void HoverTab(bool hovered)
        {
            if (_desk.DoneTab == null)
            {
                return;
            }

            Vector3 rest = _desk.DoneTabRest;
            Vector3 at = _desk.DoneTab.localPosition;
            _desk.DoneTab.localPosition = new Vector3(at.x, at.y, Mathf.Lerp(
                at.z, rest.z - (hovered ? 0.03f : 0f), 1f - Mathf.Exp(-14f * Time.deltaTime)));
        }

        private void BuildCamera()
        {
            var host = new GameObject("[StampEditorCamera]");
            host.transform.SetPositionAndRotation(_desk.ViewPose.position, _desk.ViewPose.rotation);

            _camera = host.AddComponent<Camera>();
            _camera.fieldOfView = 46f;
            _camera.nearClipPlane = 0.03f;
            _camera.farClipPlane = 30f;

            if (_playerCamera != null)
            {
                _playerCamera.enabled = false;
            }
        }

        /// <summary>
        /// Puts the player down the way the pause menu does, and the pause menu with them - two
        /// components both answering Escape is how one press does two things.
        /// </summary>
        private void SetPlayerEnabled(bool value)
        {
            if (_controller != null)
            {
                _controller.enabled = value;
            }

            if (_interactor != null)
            {
                _interactor.enabled = value;
            }

            if (_hud != null)
            {
                _hud.SetStampEditor(value ? null : this);
            }

            if (_pause == null)
            {
                return;
            }

            if (!value)
            {
                _pause.enabled = false;
            }
            else if (isActiveAndEnabled)
            {
                _pauseWaiting = true;
                _closedFrame = Time.frameCount;
            }
            else
            {
                _pause.enabled = true;
            }
        }
    }
}
