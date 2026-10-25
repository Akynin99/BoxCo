using BoxCo.Core;
using BoxCo.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The camera-person of the showcase: walks, flies, sprints, and turns the time of day by hand.
    ///
    /// Deliberately not the game's player. There is no session, no network, no collisions - the whole
    /// level is an exhibition, and a visitor who can walk through the exhibits gets closer to them than
    /// one who bumps into pedestals. Raw keys rather than the rebindable actions, because this is a dev
    /// room with its own key list printed on screen, not a place anyone's bindings follow them into.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShowcaseController : MonoBehaviour
    {
        private const float WalkSpeed = 4.5f;
        private const float FlySpeed = 7f;
        private const float SprintFactor = 2.6f;
        private const float LookSensitivity = 0.1f;
        private const float EyeHeight = 1.6f;

        private DaylightRig _daylight;
        private float _pitch;
        private bool _flying;

        public void Configure(DaylightRig daylight)
        {
            _daylight = daylight;
        }

        private void OnEnable()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Update()
        {
            if ((GameConsole.Local != null && GameConsole.Local.IsOpen)
                || Time.frameCount == GameConsole.ClosedFrame)
            {
                return;
            }

            Keyboard keys = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keys == null)
            {
                return;
            }

            if (keys.escapeKey.wasPressedThisFrame)
            {
                SceneManager.LoadScene(SceneNames.Boot, LoadSceneMode.Single);
                return;
            }

            if (keys.fKey.wasPressedThisFrame)
            {
                _flying = !_flying;
            }

            SetTimeOfDay(keys);
            Look(mouse);
            Move(keys);
        }

        /// <summary>The four keys are the four corners of the day the game itself blends between.</summary>
        private void SetTimeOfDay(Keyboard keys)
        {
            if (_daylight == null)
            {
                return;
            }

            if (keys.digit1Key.wasPressedThisFrame) { _daylight.OverridePosition = 0f; }
            if (keys.digit2Key.wasPressedThisFrame) { _daylight.OverridePosition = 0.35f; }
            if (keys.digit3Key.wasPressedThisFrame) { _daylight.OverridePosition = 0.78f; }
            if (keys.digit4Key.wasPressedThisFrame) { _daylight.OverridePosition = 1f; }
        }

        private void Look(Mouse mouse)
        {
            if (mouse == null)
            {
                return;
            }

            Vector2 delta = mouse.delta.ReadValue() * LookSensitivity * GameSettings.MouseSensitivity;
            transform.Rotate(Vector3.up, delta.x, Space.World);
            _pitch = Mathf.Clamp(_pitch - delta.y, -85f, 85f);

            Vector3 euler = transform.localEulerAngles;
            transform.localEulerAngles = new Vector3(_pitch, euler.y, 0f);
        }

        private void Move(Keyboard keys)
        {
            var input = Vector3.zero;
            if (keys.wKey.isPressed) { input += Vector3.forward; }
            if (keys.sKey.isPressed) { input += Vector3.back; }
            if (keys.aKey.isPressed) { input += Vector3.left; }
            if (keys.dKey.isPressed) { input += Vector3.right; }

            float speed = (_flying ? FlySpeed : WalkSpeed)
                          * (keys.leftShiftKey.isPressed ? SprintFactor : 1f);

            if (_flying)
            {
                // Free flight steers where the eye points; E and Q give straight lift for framing shots.
                Vector3 motion = transform.TransformDirection(input);
                if (keys.eKey.isPressed) { motion += Vector3.up; }
                if (keys.qKey.isPressed) { motion += Vector3.down; }
                transform.position += motion * (speed * Time.deltaTime);
                return;
            }

            // Walking is flight pressed flat: the same steering with the climb removed and the eye kept
            // at head height, and nothing to collide with because there is nothing here to fail at.
            Vector3 flat = transform.TransformDirection(input);
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.001f)
            {
                flat.Normalize();
            }

            Vector3 next = transform.position + flat * (speed * Time.deltaTime);
            next.y = EyeHeight;
            transform.position = next;
        }
    }
}
