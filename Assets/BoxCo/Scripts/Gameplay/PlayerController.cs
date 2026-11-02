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
        [Tooltip("Speeds, height and reach come from the balance config (GDD v2.1 §10); these two do not, " +
                 "because neither is in the GDD and neither is worth a designer's attention.")]
        [SerializeField] private float jumpSpeed = 4.5f;

        [SerializeField] private float gravity = -18f;

        [Header("Look")]
        [SerializeField] private float lookSensitivity = 0.1f;

        private CharacterController _controller;
        private ParcelCarrier _carrier;
        private JackDriver _driver;
        private BalanceConfig _balance;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _sprintAction;
        private InputAction _jumpAction;
        private InputAction _crouchAction;
        private float _yaw;
        private float _pitch;
        private float _targetYaw;
        private float _targetPitch;
        private float _yawVelocity;
        private float _pitchVelocity;
        private float _verticalSpeed;
        private bool _sprintLatched;
        private bool _crouchLatched;
        private bool _crouched;
        private float _crouchBlend;
        private readonly Collider[] _standingHits = new Collider[32];

        // The normal eye, and how far the camera has gone over to the jack's working position (0 to 1).
        private Vector3 _eye;
        private float _work;
        private bool _wasDriving;
        private float _previousFrameYaw;

        public float HeadYaw => cameraPivot != null ? Mathf.DeltaAngle(0f, cameraPivot.localEulerAngles.y) : _yaw;
        public float HeadPitch => _pitch;
        public bool IsCrouched => _crouched;

        private void Awake()
        {
            _carrier = GetComponent<ParcelCarrier>();
            _balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;

            _controller = GetComponent<CharacterController>();
            if (_controller == null)
            {
                // Added from code so the scene file stays trivial while this controller is disposable.
                _controller = gameObject.AddComponent<CharacterController>();
                _controller.radius = 0.35f;
                _controller.slopeLimit = 45f;
                _controller.stepOffset = 0.3f;
            }

            if (cameraPivot == null)
            {
                Debug.LogError("[BOXCO] Player controller has no camera pivot assigned.", this);
            }

            // The body is built from the config rather than from the prefab, so the one place a
            // designer reads "рост 1,7, камера 1,55" is the one place that sets them.
            float height = _balance != null ? _balance.playerHeight : 1.7f;
            _controller.height = height;
            _controller.center = new Vector3(0f, height * 0.5f, 0f);

            if (cameraPivot != null)
            {
                Vector3 eye = cameraPivot.localPosition;
                cameraPivot.localPosition =
                    new Vector3(eye.x, _balance != null ? _balance.playerEyeHeight : 1.55f, eye.z);
                _eye = cameraPivot.localPosition;
            }
        }

        // Added to the avatar once ownership is known, later than this wakes up, so looked up on demand.
        private JackDriver Driver => _driver != null ? _driver : _driver = GetComponent<JackDriver>();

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

            // At the jack's handle the body is placed by the handle, not walked: no movement, no running,
            // no jumping, and the look has limits of its own (§10.2).
            bool driving = Driver != null && Driver.IsDriving;
            UpdateCrouch(driving);
            UpdateWorkCamera(driving);

            if (Cursor.lockState == CursorLockMode.Locked && !inspecting)
            {
                ApplyLook(driving);
            }

            if (!driving)
            {
                ApplyMovement();
            }
        }

        /// <summary>
        /// The jack's working camera (§10.2): raised above the normal eye and set back from the handle by
        /// shares of the character's height, eased in and out over the mode's blend. Local only - the avatar
        /// others see keeps its height. Taking the handle points the look along the chassis at the working pitch; from
        /// then on where the eyes go is the player's, with no recentring.
        /// </summary>
        private void UpdateWorkCamera(bool driving)
        {
            if (driving != _wasDriving)
            {
                _wasDriving = driving;
                if (driving)
                {
                    _previousFrameYaw = Driver.FrameYaw;
                    _targetYaw = 0f;
                    _targetPitch = _balance != null ? _balance.jackCameraPitch : 10f;
                }
                else
                {
                    // Return to body-relative walking look without a jump at full steering lock.
                    float head = HeadYaw;
                    _yaw = Mathf.Clamp(head, -(_balance != null ? _balance.headYawLeft : 80f),
                        _balance != null ? _balance.headYawRight : 80f);
                    transform.Rotate(0f, head - _yaw, 0f, Space.World);
                    _targetYaw = _yaw;
                    _yawVelocity = 0f;
                }
            }

            float seconds = _balance != null ? _balance.jackModeBlendSeconds : 0.2f;
            _work = Mathf.MoveTowards(_work, driving ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, seconds));
            if (cameraPivot == null || _balance == null)
            {
                return;
            }

            float height = _balance.playerHeight;
            Vector3 eye = _eye;
            eye.y = Mathf.Lerp(_eye.y, _balance.crouchEyeHeight, _crouchBlend);
            var work = new Vector3(
                eye.x,
                eye.y + _balance.jackCameraRaise * height,
                _balance.jackStandDistance - _balance.jackCameraBack * height);
            float t = _work * _work * (3f - 2f * _work);
            cameraPivot.localPosition = Vector3.Lerp(eye, work, t);
        }

        private void UpdateCrouch(bool driving)
        {
            if (_crouchAction == null || _controller == null)
            {
                return;
            }

            bool wantsCrouch;
            if (GameSettings.CrouchIsToggle)
            {
                if (_crouchAction.WasPressedThisFrame())
                {
                    _crouchLatched = !_crouchLatched;
                }

                wantsCrouch = _crouchLatched;
            }
            else
            {
                _crouchLatched = false;
                wantsCrouch = _crouchAction.IsPressed();
            }

            if (driving)
            {
                wantsCrouch = false;
                _crouchLatched = false;
            }

            if (!wantsCrouch && _crouched && !CanStand())
            {
                wantsCrouch = true;
            }

            _crouched = wantsCrouch;
            if (_crouched)
            {
                _sprintLatched = false;
            }

            float standing = _balance != null ? _balance.playerHeight : 1.8f;
            float crouching = _balance != null ? _balance.crouchHeight : 1.15f;
            float capsuleHeight = _crouched ? crouching : standing;
            _controller.height = capsuleHeight;
            _controller.center = Vector3.up * capsuleHeight * 0.5f;

            float seconds = _balance != null ? _balance.crouchBlendSeconds : 0.15f;
            _crouchBlend = Mathf.MoveTowards(_crouchBlend, _crouched ? 1f : 0f,
                Time.deltaTime / Mathf.Max(0.01f, seconds));
        }

        private bool CanStand()
        {
            float height = _balance != null ? _balance.playerHeight : 1.8f;
            float radius = Mathf.Max(0.01f, _controller.radius - 0.02f);
            Vector3 feet = transform.position;
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * (radius + 0.03f),
                feet + Vector3.up * (height - radius), radius, _standingHits, ~0,
                QueryTriggerInteraction.Ignore);
            if (count == _standingHits.Length)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                Collider hit = _standingHits[i];
                if (hit != null && !hit.transform.IsChildOf(transform))
                {
                    return false;
                }
            }

            return true;
        }

        private void ApplyLook(bool driving)
        {
            if (_lookAction == null || cameraPivot == null)
            {
                return;
            }

            Vector2 delta = _lookAction.ReadValue<Vector2>() * lookSensitivity * GameSettings.MouseSensitivity;
            float left = _balance != null ? _balance.headYawLeft : 80f;
            float right = _balance != null ? _balance.headYawRight : 80f;
            float up = _balance != null ? _balance.headPitchUp : 60f;
            float down = _balance != null ? _balance.headPitchDown : 70f;
            float smooth = _balance != null ? _balance.headLookSmoothSeconds : 0.035f;

            // Steering moves the body under the camera. The look sector is relative to the chassis.
            if (driving && _balance != null)
            {
                left = right = _balance.jackLookYaw;
                up = _balance.jackLookUp - _balance.jackCameraPitch;
                down = _balance.jackCameraPitch + _balance.jackLookDown;

                float frameTurn = Mathf.DeltaAngle(_previousFrameYaw, Driver.FrameYaw);
                _previousFrameYaw = Driver.FrameYaw;
                if (_work >= 1f)
                {
                    // Keep a world bearing through a moving turn until the edge of the sector reaches it.
                    _targetYaw -= frameTurn;
                    _yaw -= frameTurn;
                }

                if (_work < 1f)
                {
                    smooth = Mathf.Max(smooth, _balance.jackModeBlendSeconds * 0.35f);
                }
            }

            _targetYaw += delta.x;
            if (!driving)
            {
                // C200: past the head's limit the body turns with it, so turning on the spot never stops dead.
                // Deviates from §10's "the body turns only with WASD"; the head still leads by up to the limit.
                float overflow = _targetYaw > right ? _targetYaw - right : _targetYaw < -left ? _targetYaw + left : 0f;
                if (overflow != 0f)
                {
                    transform.Rotate(0f, overflow, 0f, Space.World);
                    _targetYaw -= overflow;
                    _yaw -= overflow;
                }
            }

            _targetYaw = Mathf.Clamp(_targetYaw, -left, right);
            _targetPitch = Mathf.Clamp(_targetPitch - delta.y, -up, down);
            _yaw = Mathf.Clamp(Mathf.SmoothDampAngle(_yaw, _targetYaw, ref _yawVelocity, smooth), -left, right);
            _pitch = Mathf.Clamp(Mathf.SmoothDampAngle(_pitch, _targetPitch, ref _pitchVelocity, smooth), -up, down);
            float localYaw = driving ? Mathf.DeltaAngle(transform.eulerAngles.y, Driver.FrameYaw + _yaw) : _yaw;
            cameraPivot.localRotation = Quaternion.Euler(_pitch, localYaw, 0f);
        }

        private void ApplyMovement()
        {
            Vector2 input = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;

            // An L box in the arms is the one thing that slows a walk (§02). It does not slow a run:
            // running with one is the player's decision, and the box already fills the view.
            float walk = _balance != null ? _balance.walkSpeed : 2.5f;
            if (_carrier != null && _carrier.IsCarrying && _carrier.Carried.SizeClass == ParcelSize.Large)
            {
                walk = _balance != null ? _balance.walkSpeedCarryingLarge : 2f;
            }

            float speed = _crouched
                ? (_balance != null ? _balance.crouchSpeed : 1.4f)
                : (IsSprinting() && _balance != null ? _balance.sprintSpeed : walk);

            // Movement takes the view's horizontal bearing. The body follows that bearing rather than
            // the movement vector, so strafing and walking backward never pull the camera sideways.
            Vector3 forward = cameraPivot != null ? cameraPivot.forward : transform.forward;
            Vector3 right = cameraPivot != null ? cameraPivot.right : transform.right;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();
            Vector3 direction = forward * input.y + right * input.x;
            direction = Vector3.ClampMagnitude(direction, 1f);

            if (direction.sqrMagnitude > 0.001f)
            {
                float previousFacing = transform.eulerAngles.y;
                float turnRate = _balance != null ? _balance.bodyTurnDegreesPerSecond : 540f;
                transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.LookRotation(forward), turnRate * Time.deltaTime);
                float turned = Mathf.DeltaAngle(previousFacing, transform.eulerAngles.y);
                float left = _balance != null ? _balance.headYawLeft : 80f;
                float rightLimit = _balance != null ? _balance.headYawRight : 80f;
                _yaw = Mathf.Clamp(_yaw - turned, -left, rightLimit);
                _targetYaw = Mathf.Clamp(_targetYaw - turned, -left, rightLimit);
                if (cameraPivot != null)
                {
                    cameraPivot.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
                }
            }

            Vector3 horizontal = direction * speed;

            if (_controller.isGrounded)
            {
                // A small downward bias keeps isGrounded stable on slopes and seams between boxes.
                _verticalSpeed = -2f;
                // Looking closely at what is held (§10): walking and running carry on, jumping does not.
                bool inspecting = _carrier != null && _carrier.IsInspecting;
                if (_jumpAction != null && _jumpAction.WasPressedThisFrame() && !inspecting && !_crouched)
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
            if (_crouched)
            {
                _sprintLatched = false;
                return false;
            }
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
