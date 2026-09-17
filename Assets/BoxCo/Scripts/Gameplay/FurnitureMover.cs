using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.UI;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Moving a piece of the depot at night: a translucent copy of it follows the aim across the
    /// floor, snapped to the storage cell and turned in quarter steps, green where it would fit and
    /// red where it would not. The real thing does not move - with its boxes still on it - until the
    /// host accepts the set-down, so nothing is ever half-way between two places on the wire.
    ///
    /// Not a hand state: the player walks and looks as usual while the ghost is out, and only the
    /// interact keys are borrowed. Whatever ends the night ends this too.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FurnitureMover : MonoBehaviour
    {
        private const float TurnStep = 90f;

        private PlayerInteractor _interactor;
        private BalanceConfig _balance;
        private DepotGreyboxConfig _greybox;

        private EquipmentPiece _piece;
        private Transform _ghost;
        private readonly List<Renderer> _ghostRenderers = new List<Renderer>();
        private Material _free;
        private Material _blocked;
        private bool _tintedFree;

        private float _yaw;
        private Vector3 _at;
        private bool _hasSpot;
        private bool _canPlace;

        public bool IsMoving => _piece != null;

        public string Prompt { get; private set; }

        public static FurnitureMover Ensure(GameObject player)
        {
            var mover = player.GetComponent<FurnitureMover>();
            return mover != null ? mover : player.AddComponent<FurnitureMover>();
        }

        private void Awake()
        {
            _interactor = GetComponent<PlayerInteractor>();
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            _balance = registry != null ? registry.Balance : null;
            _greybox = registry != null ? registry.Greybox : null;
        }

        private void OnDisable() => Cancel();

        public void Begin(EquipmentPiece piece)
        {
            if (IsMoving || piece == null || _greybox == null || _balance == null)
            {
                return;
            }

            _piece = piece;
            _yaw = Mathf.Round(piece.transform.eulerAngles.y / TurnStep) * TurnStep;
            _at = piece.transform.position;
            _hasSpot = true;
            BuildGhost(piece);
        }

        public void Cancel()
        {
            if (_ghost != null)
            {
                Destroy(_ghost.gameObject);
                _ghost = null;
            }

            _ghostRenderers.Clear();
            _piece = null;
            Prompt = null;
        }

        /// <summary>One frame of the mode, driven by the interactor while it is the interactor's turn.</summary>
        public void Tick()
        {
            GameSession session = GameSession.Instance;
            if (!IsMoving || session == null || session.Phase != ShiftPhase.Night || _interactor == null)
            {
                Cancel();
                return;
            }

            if (_interactor.DropAction != null && _interactor.DropAction.WasPressedThisFrame())
            {
                Cancel();
                return;
            }

            if (_interactor.InspectAction != null && _interactor.InspectAction.WasPressedThisFrame())
            {
                _yaw = Mathf.Repeat(_yaw + TurnStep, 360f);
            }

            UpdateSpot();

            _canPlace = _hasSpot && EquipmentKeeper.IsFloorFree(_piece, _at, _yaw);
            if (_ghost != null)
            {
                _ghost.position = _at;
                _ghost.rotation = Quaternion.Euler(0f, _yaw, 0f);
                Tint(_canPlace);
            }

            string turn = $"[{InputNames.KeyFor("Inspect")}] Повернуть     {InputNames.KeyFor("Drop")} Отменить";
            Prompt = _canPlace
                ? $"[{InputNames.KeyFor("Interact")}] Поставить здесь     {turn}"
                : $"Здесь не встанет     {turn}";

            if (_canPlace && _interactor.InteractAction != null && _interactor.InteractAction.WasPressedThisFrame())
            {
                session.RequestMoveEquipment(_piece.Number, _at, _yaw);
                Cancel();
            }
        }

        /// <summary>
        /// Where the aim meets the floor, on the cell grid. The reach is longer than an arm's because
        /// a rack is looked at from across an aisle, not from a metre away.
        /// </summary>
        private void UpdateSpot()
        {
            Transform aim = _interactor.AimSource;
            float reach = Mathf.Max(0.5f, _balance.furnitureReach);
            float cell = Mathf.Max(0.01f, _balance.cellSize);

            Vector3 origin = aim.position;
            Vector3 direction = aim.forward;

            // Every hit considered, so the player's own body and the ghost never count as the floor.
            RaycastHit[] hits = Physics.RaycastAll(origin, direction, reach, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 point = Vector3.zero;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null || hit.distance >= best || hit.collider.transform.IsChildOf(transform)
                    || (_ghost != null && hit.collider.transform.IsChildOf(_ghost)))
                {
                    continue;
                }

                best = hit.distance;
                point = hit.point;
            }

            _hasSpot = best < float.MaxValue;
            if (!_hasSpot)
            {
                return;
            }

            _at = new Vector3(
                Mathf.Round(point.x / cell) * cell,
                0f,
                Mathf.Round(point.z / cell) * cell);
        }

        /// <summary>
        /// The ghost: every mesh of the piece except its boxes, at the same place relative to the
        /// root, in one see-through material. Built from the piece rather than by the piece's builder
        /// so it registers no surfaces and answers no prompts.
        /// </summary>
        private void BuildGhost(EquipmentPiece piece)
        {
            _free = GreyboxMaterials.Translucent(_greybox.furnitureGhostFree);
            _blocked = GreyboxMaterials.Translucent(_greybox.furnitureGhostBlocked);

            _ghost = new GameObject("FurnitureGhost").transform;
            _ghost.position = piece.transform.position;
            _ghost.rotation = piece.transform.rotation;

            Transform root = piece.transform;
            foreach (MeshRenderer source in piece.GetComponentsInChildren<MeshRenderer>())
            {
                if (source == null || source.GetComponentInParent<Parcel>() != null)
                {
                    continue;
                }

                var filter = source.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                {
                    continue;
                }

                Matrix4x4 relative = root.worldToLocalMatrix * source.transform.localToWorldMatrix;
                var copy = new GameObject(source.name);
                copy.transform.SetParent(_ghost, false);
                copy.transform.localPosition = relative.GetPosition();
                copy.transform.localRotation = relative.rotation;
                copy.transform.localScale = relative.lossyScale;

                copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = copy.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _free;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _ghostRenderers.Add(renderer);
            }

            _tintedFree = true;
        }

        private void Tint(bool free)
        {
            if (_tintedFree == free)
            {
                return;
            }

            _tintedFree = free;
            Material material = free ? _free : _blocked;
            foreach (Renderer renderer in _ghostRenderers)
            {
                if (renderer != null)
                {
                    renderer.sharedMaterial = material;
                }
            }
        }
    }
}
