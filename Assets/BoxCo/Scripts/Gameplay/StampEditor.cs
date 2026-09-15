using BoxCo.Core;
using BoxCo.Data;
using BoxCo.UI;
using BoxCo.Visual;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The base desk: where the stamp lives, and where its drawings are made.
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
            // The stamp has to be in its holder, which is this desk. Holding it in your hand and
            // pressing the tablet would mean drawing on a drum that is not in the machine.
            if (GameSession.Instance != null && GameSession.Instance.HolderOf(ToolKind.Stamp) >= 0)
            {
                prompt = "Сначала вставить штамп в держатель";
                return true;
            }

            if (interactor.Carrier.IsCarrying || interactor.HoldingTool)
            {
                prompt = "Планшет — нужны свободные руки";
                return true;
            }

            prompt = "[ЛКМ] Рисовать печати";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (GameSession.Instance != null && GameSession.Instance.HolderOf(ToolKind.Stamp) >= 0)
            {
                return;
            }

            if (!interactor.Carrier.IsCarrying && !interactor.HoldingTool)
            {
                StampEditor.Ensure(interactor.gameObject).Open(this);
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
    /// The drawing is local until the tab is pressed. Then it goes to the host as a thousand bits and
    /// comes back to everybody as a new revision of that slot, which leaves every print already made
    /// exactly as it was.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StampEditor : MonoBehaviour
    {
        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private InteractionHud _hud;
        private PauseMenu _pause;
        private Camera _playerCamera;

        private BaseDesk _desk;
        private Camera _camera;
        private Texture2D _working;
        private Material _workingMaterial;
        private bool[] _pixels;
        private int _slot = -1;
        private BalanceConfig _balance;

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
            if (IsOpen || desk == null || desk.ViewPose == null || _balance == null)
            {
                return;
            }

            _desk = desk;
            desk.SetRigVisible(true);

            SetPlayerEnabled(false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            BuildCamera();
            SelectSlot(GameSession.Instance != null ? GameSession.Instance.StampSlot : 0);
        }

        /// <summary>
        /// Leaves the editor. `publish` is the difference between pressing the tab and walking away:
        /// the tab sends the drawing, and every other way out throws the working copy away.
        /// </summary>
        public void Close(bool publish)
        {
            if (!IsOpen)
            {
                return;
            }

            if (publish && _slot >= 0 && _pixels != null)
            {
                GameSession.Instance?.RequestStampDrawing((byte)_slot, StampSlots.PackMask(_pixels));
            }

            _desk.SetRigVisible(false);
            _desk = null;
            _slot = -1;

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
            if (!IsOpen || Mouse.current == null)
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

            if (!AimAtRig(out RaycastHit hit))
            {
                return;
            }

            MovePencil(hit.point);

            if (hit.transform == _desk.DoneTab || hit.transform.IsChildOf(_desk.DoneTab))
            {
                HoverTab(true);
                if (Mouse.current.leftButton.wasPressedThisFrame)
                {
                    Close(publish: true);
                }

                return;
            }

            HoverTab(false);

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

            Vector3 local = _desk.Field.transform.InverseTransformPoint(hit.point);
            int n = StampSlots.Resolution;
            var cell = new Vector2Int(
                Mathf.Clamp(Mathf.FloorToInt((local.x + 0.5f) * n), 0, n - 1),
                Mathf.Clamp(Mathf.FloorToInt((local.y + 0.5f) * n), 0, n - 1));

            if (_lastCell.x >= 0)
            {
                int steps = Mathf.Max(Mathf.Abs(cell.x - _lastCell.x), Mathf.Abs(cell.y - _lastCell.y));
                for (int i = 1; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    Set(Mathf.RoundToInt(Mathf.Lerp(_lastCell.x, cell.x, t)),
                        Mathf.RoundToInt(Mathf.Lerp(_lastCell.y, cell.y, t)), ink);
                }
            }
            else
            {
                Set(cell.x, cell.y, ink);
            }

            _lastCell = cell;
            _working.Apply(false);
        }

        private Vector2Int _lastCell = new Vector2Int(-1, -1);

        private void Set(int x, int y, bool ink)
        {
            int n = StampSlots.Resolution;
            if (x < 0 || y < 0 || x >= n || y >= n)
            {
                return;
            }

            _pixels[y * n + x] = ink;

            Color ink32 = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Greybox.stampInkColor
                : Color.black;

            _working.SetPixel(x, y, ink ? ink32 : Color.clear);
        }

        private void SelectSlot(int slot)
        {
            if (_desk == null || slot < 0 || slot >= _desk.Panels.Length)
            {
                return;
            }

            _slot = slot;
            _pixels = StampSlots.UnpackLatest(slot);
            _lastCell = new Vector2Int(-1, -1);

            int n = StampSlots.Resolution;
            if (_working == null)
            {
                _working = new Texture2D(n, n, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };

                _workingMaterial = MaterialKit.Decal(_working);
            }

            Color ink = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Greybox.stampInkColor
                : Color.black;

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    _working.SetPixel(x, y, _pixels[y * n + x] ? ink : Color.clear);
                }
            }

            _working.Apply(false);

            if (_desk.Field != null)
            {
                _desk.Field.sharedMaterial = _workingMaterial;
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

        private void MovePencil(Vector3 at)
        {
            if (_desk.Pencil == null)
            {
                return;
            }

            _desk.Pencil.position = at;

            // Turned over when the right button is down: the same pencil, rubber end first (§02.1).
            bool rubbing = Mouse.current.rightButton.isPressed;
            _desk.Pencil.localRotation = Quaternion.Euler(rubbing ? 180f : 0f, 0f, 0f);
        }

        private void HoverTab(bool hovered)
        {
            if (_desk.DoneTab == null)
            {
                return;
            }

            Vector3 at = _desk.DoneTab.localPosition;
            _desk.DoneTab.localPosition = new Vector3(at.x, at.y, Mathf.Lerp(
                at.z, _deskTabRest + (hovered ? 0.03f : 0f), 1f - Mathf.Exp(-14f * Time.deltaTime)));
        }

        private float _deskTabRest;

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

            _deskTabRest = _desk.DoneTab != null ? _desk.DoneTab.localPosition.z : 0f;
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
                _hud.enabled = value;
            }

            if (_pause != null)
            {
                _pause.enabled = value;
            }
        }
    }
}
