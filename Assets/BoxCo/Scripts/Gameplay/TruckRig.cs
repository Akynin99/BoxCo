using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Drives the vehicle in and out, raises the garage door to meet it, and makes the noise both of them
    /// would make.
    ///
    /// Nothing here replicates. The phase and the tick it started on already do, and both are enough for
    /// every machine to work out where a lorry that left at a known moment must be by now - which is the
    /// conveyor rule from the plan applied to a lorry. Sending a moving transform for a vehicle whose whole
    /// path is a straight line between two numbers would be paying for something everyone can derive.
    ///
    /// Cargo rides along for free: a parked parcel is parented to the bed surface and takes its position
    /// from the cell it sits in, so the vehicle arrives loaded without a single parcel being told it moved.
    ///
    /// The door is what makes the doorway safe. It only opens once the vehicle is nearly docked, and the
    /// bed's open end fills the opening exactly, so there is never a frame where the depot has a hole to the
    /// street. That is a property of the geometry rather than a rule anybody has to enforce.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TruckRig : MonoBehaviour
    {
        /// <summary>How much of the approach is spent with the door already moving.</summary>
        private const float DoorFraction = 0.3f;

        private Transform _door;
        private Vector3 _dockPosition;
        private Vector3 _streetPosition;
        private Vector3 _doorClosedPosition;
        private float _doorTravel;

        private AudioConfig _audio;
        private AudioSource _engine;
        private AudioSource _doorLoop;

        // How far the gate is held open for somebody at it, 0 to 1. It is what lets the crew take a pallet
        // out to the skip between evenings (tech plan C111).
        private float _proximity;
        private bool _heldOpen;
        private float _openedAt;
        private float _farSince = -1f;
        private BalanceConfig _balance;

        private float _lastOpen = -1f;
        private bool _doorWasMoving;
        private bool _wasDocked;

        public void Configure(
            Transform door, Vector3 dockPosition, Vector3 streetPosition, float doorTravel)
        {
            _door = door;
            _dockPosition = dockPosition;
            _streetPosition = streetPosition;
            _doorClosedPosition = door != null ? door.localPosition : Vector3.zero;
            _doorTravel = doorTravel;

            _audio = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Audio
                : null;

            if (_audio != null)
            {
                // On the lorry and on the door, so each is heard from where it is happening rather than
                // from wherever the rig's own object sits.
                _engine = Sfx.CreateLoop(transform, "Engine", _audio.truckEngineLoop,
                    _audio.truckMinDistance, _audio.truckMaxDistance);

                _doorLoop = Sfx.CreateLoop(door, "DoorRattle", _audio.garageDoorLoop,
                    _audio.garageDoorMinDistance, _audio.garageDoorMaxDistance);
            }

            _balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance : null;
            Apply(0f);
        }

        private void Update()
        {
            GameSession session = GameSession.Instance;
            if (session == null)
            {
                return;
            }

            Apply(Docked(session));
            UpdateEngine(session);
        }

        /// <summary>
        /// How far in the vehicle is: nought out on the street, one docked against the wall.
        ///
        /// Read from the phase and the time spent in it, so a client that joined halfway through an arrival
        /// still puts the lorry where it should be rather than at the start of a journey it missed.
        /// </summary>
        private static float Docked(GameSession session)
        {
            BalanceConfig balance = session.Balance;
            float elapsed = session.SecondsInPhase;

            switch (session.Phase)
            {
                case ShiftPhase.TruckArriving:
                    return balance == null ? 1f : Mathf.Clamp01(elapsed / Mathf.Max(0.01f, balance.truckArrivalSeconds));

                case ShiftPhase.Evening:
                    return 1f;

                case ShiftPhase.TruckLeaving:
                    return balance == null
                        ? 0f
                        : 1f - Mathf.Clamp01(elapsed / Mathf.Max(0.01f, balance.truckDepartureSeconds));

                default:
                    return 0f;
            }
        }

        private void Apply(float docked)
        {
            transform.localPosition = Vector3.Lerp(_streetPosition, _dockPosition, Smooth(docked));

            if (_door == null)
            {
                return;
            }

            // Vehicle presentation and pedestrian clearance both hold the same gate open.
            float open = Mathf.InverseLerp(1f - DoorFraction, 1f, docked);
            float wanted = GateHeldOpen(open) ? 1f : 0f;
            float seconds = _balance != null ? _balance.gateMoveSeconds : 0.8f;
            _proximity = Mathf.MoveTowards(_proximity, wanted, Time.deltaTime / Mathf.Max(0.01f, seconds));
            open = Mathf.Max(open, Smooth(_proximity));
            _door.localPosition = _doorClosedPosition + Vector3.up * (_doorTravel * open);

            UpdateDoorSound(open);
        }

        private bool GateHeldOpen(float vehicleOpen)
        {
            if (_balance == null)
            {
                return false;
            }

            float openDistance = Mathf.Max(0f, _balance.gateOpenDistance);
            float closeDistance = Mathf.Max(openDistance + 0.01f, _balance.gateCloseDistance);
            bool near = SomebodyAtTheGate(openDistance);
            bool withinClose = SomebodyAtTheGate(closeDistance);
            float now = Time.time;
            if (near || vehicleOpen > 0f)
            {
                if (!_heldOpen)
                {
                    _openedAt = now;
                }
                _heldOpen = true;
            }

            if (withinClose || vehicleOpen > 0f)
            {
                _farSince = -1f;
            }
            else if (_farSince < 0f)
            {
                _farSince = now;
            }

            // Count the minimum hold from reaching the open position, not from starting the motor.
            if (_heldOpen && _proximity < 1f)
            {
                _openedAt = now;
            }

            if (_heldOpen && _farSince >= 0f
                && now - _farSince >= Mathf.Max(0f, _balance.gateCloseDelaySeconds)
                && now - _openedAt >= Mathf.Max(0f, _balance.gateMinimumOpenSeconds))
            {
                _heldOpen = false;
            }

            return _heldOpen;
        }

        private bool SomebodyAtTheGate(float distance)
        {
            Vector3 gate = _door.position;
            foreach (NetworkPlayer player in NetworkPlayer.All)
            {
                if (player == null)
                {
                    continue;
                }

                Vector3 gap = player.transform.position - gate;
                gap.y = 0f;
                if (gap.sqrMagnitude <= distance * distance)
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateDoorSound(float open)
        {
            if (_audio == null)
            {
                return;
            }

            bool moving = _lastOpen >= 0f && !Mathf.Approximately(open, _lastOpen);

            if (_doorLoop != null)
            {
                _doorLoop.volume = moving
                    ? _audio.garageDoorVolume * GameSettings.VolumeOf(AudioBus.Effects)
                    : 0f;

                if (_doorLoop.isPlaying != moving)
                {
                    if (moving)
                    {
                        _doorLoop.Play();
                    }
                    else
                    {
                        _doorLoop.Pause();
                    }
                }
            }

            // Stopped this frame, was moving last frame, and parked at one end of its travel. That is a
            // door arriving - as opposed to one that has been sitting shut since the scene loaded.
            if (_doorWasMoving && !moving && (open <= 0f || open >= 1f))
            {
                Sfx.PlayAt(_audio.garageDoorThud, _door.position, _audio.garageDoorThudVolume,
                    _audio.garageDoorMinDistance, _audio.garageDoorMaxDistance);
            }

            _doorWasMoving = moving;
            _lastOpen = open;
        }

        /// <summary>
        /// The engine, loud in proportion to how fast the lorry is actually rolling.
        ///
        /// The speed is the derivative of the same smoothstep that moves it, so the revs peak halfway
        /// through the journey and fall away at both ends by themselves. Deriving it beats measuring the
        /// position between frames: the answer is the same on every machine and does not depend on the
        /// frame rate.
        /// </summary>
        private void UpdateEngine(GameSession session)
        {
            if (_engine == null)
            {
                return;
            }

            BalanceConfig balance = session.Balance;
            float t;
            switch (session.Phase)
            {
                case ShiftPhase.TruckArriving:
                    t = balance == null ? 1f : Mathf.Clamp01(session.SecondsInPhase / Mathf.Max(0.01f, balance.truckArrivalSeconds));
                    break;

                case ShiftPhase.TruckLeaving:
                    t = balance == null ? 1f : Mathf.Clamp01(session.SecondsInPhase / Mathf.Max(0.01f, balance.truckDepartureSeconds));
                    break;

                default:
                    t = -1f;
                    break;
            }

            // d/dt of t*t*(3-2t) is 6t(1-t), which peaks at 1.5 in the middle. Scaled back to 0..1.
            float speed = t < 0f ? 0f : Mathf.Clamp01(6f * t * (1f - t) / 1.5f);

            _engine.volume = speed * _audio.truckVolume * GameSettings.VolumeOf(AudioBus.Effects);
            _engine.pitch = Mathf.Lerp(_audio.truckPitchIdle, _audio.truckPitchDriving, speed);

            bool audible = speed > 0.01f;
            if (_engine.isPlaying != audible)
            {
                if (audible)
                {
                    _engine.Play();
                }
                else
                {
                    _engine.Pause();
                }
            }

            // Docked this frame, having not been a moment ago: the brake goes off once, here.
            bool docked = session.Phase == ShiftPhase.Evening;
            if (docked && !_wasDocked && _audio != null)
            {
                Sfx.PlayAt(_audio.truckBrake, transform.position, _audio.truckBrakeVolume,
                    _audio.truckMinDistance, _audio.truckMaxDistance);
            }

            _wasDocked = docked;
        }

        /// <summary>Eases both ends, so the vehicle rolls up rather than snapping into place.</summary>
        private static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
