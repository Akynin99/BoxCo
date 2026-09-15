using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Temporary offline first person controller so there is something to walk the greybox with.
    ///
    /// In milestone M2 the avatar becomes a networked object whose movement stays client authoritative -
    /// the host owns the world, not player poses - so none of this code is meant to survive as is.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform cameraPivot;

        [Header("Movement")]
        [SerializeField] private float walkSpeed = 4f;
        [SerializeField] private float sprintSpeed = 6.5f;
        [SerializeField] private float jumpSpeed = 4.5f;
        [SerializeField] private float gravity = -18f;

        [Header("Look")]
        [SerializeField] private float lookSensitivity = 0.1f;
        [SerializeField] private float maxPitch = 85f;

        [Header("Crouch")]
        [Tooltip("Standing height times this is the crouched height. The eye drops by the same fraction.")]
        [SerializeField] private float crouchFraction = 0.6f;

        [SerializeField] private float crouchSpeedFactor = 0.55f;

        [Tooltip("How fast the body folds and unfolds, in heights per second.")]
        [SerializeField] private float crouchSpeed = 6f;

        private CharacterController _controller;
        private ParcelCarrier _carrier;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _sprintAction;
        private InputAction _jumpAction;
        private InputAction _crouchAction;
        private InputAction _crouchToggleAction;
        private bool _crouchLatched;
        private float _pitch;
        private float _verticalSpeed;
        private bool _sprintLatched;

        // Measured off the prefab once, so the crouch is a fraction of whatever the body is rather than
        // a second set of numbers that has to agree with the first.
        private float _standHeight;
        private float _standEye;
        private float _crouch;

        private void Awake()
        {
            _carrier = GetComponent<ParcelCarrier>();
            _controller = GetComponent<CharacterController>();
            if (_controller == null)
            {
                // Added from code so the scene file stays trivial while this controller is disposable.
                _controller = gameObject.AddComponent<CharacterController>();
                _controller.height = 1.8f;
                _controller.radius = 0.35f;
                _controller.center = new Vector3(0f, 0.9f, 0f);
                _controller.slopeLimit = 45f;
                _controller.stepOffset = 0.3f;
            }

            if (cameraPivot == null)
            {
                Debug.LogError("[BOXCO] Player controller has no camera pivot assigned.", this);
            }

            _standHeight = _controller.height;
            _standEye = cameraPivot != null ? cameraPivot.localPosition.y : _standHeight * 0.9f;
        }

        private void OnEnable()
        {
            InputActionAsset actions = InputSystem.actions;
            if (actions == null)
            {
                Debug.LogError("[BOXCO] No project wide input actions asset assigned in project settings.", this);
                enabled = false;
                return;
            }

            _moveAction = actions.FindAction("Player/Move");
            _lookAction = actions.FindAction("Player/Look");
            _sprintAction = actions.FindAction("Player/Sprint");
            _jumpAction = actions.FindAction("Player/Jump");
            _crouchAction = actions.FindAction("Player/Crouch");
            _crouchToggleAction = actions.FindAction("Player/CrouchToggle");
            actions.FindActionMap("Player")?.Enable();

            SetCursorLocked(true);
        }

        private void OnDisable()
        {
            SetCursorLocked(false);
        }

        private void Update()
        {
            // The svodka has a clickable button, so it borrows the cursor the same way a menu does - but
            // through this component's own lock, because two owners of the cursor lock is how you get a
            // menu you cannot click. Movement stays alive; only the look is surrendered with the mouse.
            GameSession session = GameSession.Instance;
            bool summary = session != null && session.Phase == ShiftPhase.Summary;
            SetCursorLocked(!summary);

            // Escape belongs to the pause menu, which switches this component off - and switching it off is
            // what frees the cursor. Turning a box over borrows the mouse the same way, without unlocking
            // it: the head stays still while the hands work.
            bool inspecting = _carrier != null && _carrier.IsInspecting;
            if (Cursor.lockState == CursorLockMode.Locked && !inspecting)
            {
                ApplyLook();
            }

            ApplyCrouch();
            ApplyMovement();
        }

        /// <summary>
        /// Two keys, two habits: one is held and ends when it is let go, the other flips and stays.
        /// Either way standing up waits for headroom - a body that unfolds into a shelf is pushed
        /// through the floor by the controller's own depenetration.
        /// </summary>
        private void ApplyCrouch()
        {
            if (_crouchToggleAction != null && _crouchToggleAction.WasPressedThisFrame())
            {
                _crouchLatched = !_crouchLatched;
            }

            bool held = _crouchAction != null && _crouchAction.IsPressed();
            bool wanted = held || _crouchLatched;
            if (!wanted && _crouch > 0f && !HasHeadroom())
            {
                wanted = true;
            }

            float target = wanted ? 1f : 0f;
            if (Mathf.Approximately(_crouch, target))
            {
                return;
            }

            _crouch = Mathf.MoveTowards(_crouch, target, crouchSpeed * Time.deltaTime);

            float height = Mathf.Lerp(_standHeight, _standHeight * crouchFraction, _crouch);
            _controller.height = height;
            _controller.center = new Vector3(0f, height * 0.5f, 0f);

            if (cameraPivot != null)
            {
                Vector3 eye = cameraPivot.localPosition;
                eye.y = Mathf.Lerp(_standEye, _standEye * crouchFraction, _crouch);
                cameraPivot.localPosition = eye;
            }
        }

        private bool HasHeadroom()
        {
            // From the top of the crouched capsule up to where the standing head would be.
            float crouched = _standHeight * crouchFraction;
            Vector3 from = transform.position + Vector3.up * (crouched - _controller.radius);
            float rise = _standHeight - crouched + 0.05f;
            return !Physics.SphereCast(
                from, _controller.radius * 0.9f, Vector3.up, out RaycastHit _, rise, ~0, QueryTriggerInteraction.Ignore);
        }

        private void ApplyLook()
        {
            if (_lookAction == null || cameraPivot == null)
            {
                return;
            }

            Vector2 delta = _lookAction.ReadValue<Vector2>() * lookSensitivity * GameSettings.MouseSensitivity;
            transform.Rotate(Vector3.up, delta.x, Space.World);

            _pitch = Mathf.Clamp(_pitch - delta.y, -maxPitch, maxPitch);
            cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        private void ApplyMovement()
        {
            Vector2 input = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
            float speed = IsSprinting() ? sprintSpeed : walkSpeed;
            speed = Mathf.Lerp(speed, walkSpeed * crouchSpeedFactor, _crouch);

            Vector3 horizontal = (transform.right * input.x + transform.forward * input.y) * speed;

            if (_controller.isGrounded)
            {
                // A small downward bias keeps isGrounded stable on slopes and seams between boxes.
                _verticalSpeed = -2f;
                if (_jumpAction != null && _jumpAction.WasPressedThisFrame())
                {
                    _verticalSpeed = jumpSpeed;
                }
            }
            else
            {
                _verticalSpeed += gravity * Time.deltaTime;
            }

            _controller.Move((horizontal + Vector3.up * _verticalSpeed) * Time.deltaTime);
        }

        /// <summary>
        /// Held or latched, depending on the setting. A shift is twelve minutes of running, and holding a key
        /// for all of it is the kind of thing people quietly stop playing over.
        /// </summary>
        private bool IsSprinting()
        {
            if (_sprintAction == null)
            {
                return false;
            }

            if (!GameSettings.SprintIsToggle)
            {
                _sprintLatched = false;
                return _sprintAction.IsPressed();
            }

            if (_sprintAction.WasPressedThisFrame())
            {
                _sprintLatched = !_sprintLatched;
            }

            return _sprintLatched;
        }

        /// <summary>
        /// Walking into a free standing stack knocks it over. The character controller is not a rigidbody,
        /// so it transfers no impulse of its own - without this a player could stroll straight through a
        /// tower and leave it untouched.
        /// </summary>
        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;

            if (balance == null || _controller.velocity.magnitude < balance.stackBumpSpeed)
            {
                return;
            }

            var parcel = hit.collider.GetComponentInParent<Parcel>();
            if (parcel == null)
            {
                return;
            }

            Parcel root = parcel.StackRoot;
            if (root.State == ParcelState.Loose)
            {
                root.BreakStack();
            }
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
