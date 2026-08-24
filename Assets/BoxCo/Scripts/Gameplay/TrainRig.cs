using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One band of scenery sliding past the windows. Layers at different fractions of the train's speed
    /// are the whole parallax: the fence sprints, the forest walks, the mountains barely turn their
    /// heads - which is what sells distance without a single extra polygon.
    /// </summary>
    public sealed class ScrollLayer
    {
        public readonly List<Transform> Segments = new List<Transform>();
        public readonly List<float> Homes = new List<float>();
        public float WrapLength = 1f;
        public float SpeedFactor = 1f;
        public float Scroll;

        public ScrollLayer(List<Transform> segments, float wrapLength, float speedFactor)
        {
            Segments.AddRange(segments);
            foreach (Transform segment in segments)
            {
                Homes.Add(segment.localPosition.z);
            }

            WrapLength = Mathf.Max(1f, wrapLength);
            SpeedFactor = speedFactor;
        }
    }

    /// <summary>
    /// Runs the mail car's theatre: scenery sliding past its windows while the crew is still choosing, the
    /// slow-down when the shift is started, the door into the depot, and the departure once everyone has
    /// stepped off.
    ///
    /// The car never travels anywhere. It is docked against the depot the whole time and the journey is the
    /// scenery moving, because a vehicle that really carried players would need moving-platform physics for
    /// a trick nobody can see through from inside. The windows face away from the depot, so there is nothing
    /// in view to give it away.
    ///
    /// Nothing here replicates. The phase, its start tick and the tick the car was released already do, and
    /// every machine derives the same scenery speed, door state and departure position from them - the
    /// conveyor rule again. A client that joins late computes where the car must be by now, rather than
    /// watching a journey it missed.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrainRig : MonoBehaviour
    {
        /// <summary>Door slide speed, and the pause between sealing the doorway and pulling out.</summary>
        private const float DoorSpeed = 3f;

        private const float DepartDelaySeconds = 0.9f;
        private const float DepartTravel = 400f;

        private Transform _door;
        private Vector3 _doorClosedPosition;
        private float _doorSlide;
        private Vector3 _dockPosition;
        private readonly List<ScrollLayer> _layers = new List<ScrollLayer>();

        private AudioSource _wheels;
        private AudioConfig _audio;

        public void Configure(Transform door, float doorSlide, List<ScrollLayer> layers)
        {
            _door = door;
            _doorClosedPosition = door != null ? door.localPosition : Vector3.zero;
            _doorSlide = doorSlide;
            _dockPosition = transform.localPosition;

            _layers.Clear();
            _layers.AddRange(layers);

            _audio = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Audio
                : null;

            if (_audio != null)
            {
                // Parented to the car, so it rides along when the car finally pulls out and recedes on
                // its own instead of needing a fade written for it.
                _wheels = Sfx.CreateLoop(transform, "Wheels", _audio.trainWheelLoop,
                    _audio.trainMinDistance, _audio.trainMaxDistance);
            }
        }

        private void Update()
        {
            GameSession session = GameSession.Instance;
            ScrollScenery(session);
            MoveDoor(session);
            MoveCar(session);
            UpdateWheels(session);
        }

        /// <summary>
        /// The wheels, driven by exactly the number that drives the scenery.
        ///
        /// So the slowing down is not a fade written to a length - it is the same speed curve the eye is
        /// watching, and if the arrival is ever retimed the sound follows without being told. Volume and
        /// pitch both come off it: a train winding down drops in level and in note together.
        /// </summary>
        private void UpdateWheels(GameSession session)
        {
            if (_wheels == null)
            {
                return;
            }

            float cruise = session != null && session.Balance != null
                ? Mathf.Max(0.01f, session.Balance.trainCruiseSpeed)
                : 14f;

            float speed = Mathf.Clamp01(CurrentSpeed(session) / cruise);

            _wheels.volume = speed * _audio.trainVolume * GameSettings.VolumeOf(AudioBus.Effects);
            _wheels.pitch = Mathf.Lerp(_audio.trainPitchSlow, _audio.trainPitchCruise, speed);

            // Silenced rather than left running at zero: an inaudible loop is still a voice in the mix,
            // and this one is alive for the whole session.
            bool audible = speed > 0.01f;
            if (_wheels.isPlaying != audible)
            {
                if (audible)
                {
                    _wheels.Play();
                }
                else
                {
                    _wheels.Pause();
                }
            }
        }

        /// <summary>
        /// How fast the car is going, whichever kind of moving it is doing: the imaginary journey while
        /// the crew waits, or the real one once it has been let go.
        /// </summary>
        private static float CurrentSpeed(GameSession session)
        {
            float cruising = CruiseSpeed(session);
            if (cruising > 0f || session == null || !session.TrainDeparted)
            {
                return cruising;
            }

            float t = Mathf.Max(0f, session.SecondsSinceTrainLeft - DepartDelaySeconds);
            float acceleration = session.Balance != null ? session.Balance.trainDepartAcceleration : 3.5f;

            // Out of earshot once it has run out of track, so the loop stops rather than idling forever
            // on a car nobody will ever see again.
            return 0.5f * acceleration * t * t >= DepartTravel ? 0f : acceleration * t;
        }

        /// <summary>
        /// The journey. Every layer streams past at its own fraction of the train's speed and wraps its
        /// pieces back ahead of the ride, easing to a stop together over the arrival phase.
        /// </summary>
        private void ScrollScenery(GameSession session)
        {
            float speed = CruiseSpeed(session);
            if (speed <= 0f)
            {
                return;
            }

            foreach (ScrollLayer layer in _layers)
            {
                layer.Scroll = Mathf.Repeat(
                    layer.Scroll + speed * layer.SpeedFactor * Time.deltaTime, layer.WrapLength);

                for (int i = 0; i < layer.Segments.Count; i++)
                {
                    Transform segment = layer.Segments[i];
                    if (segment == null)
                    {
                        continue;
                    }

                    float z = Mathf.Repeat(layer.Homes[i] - layer.Scroll + layer.WrapLength * 0.5f,
                                  layer.WrapLength) - layer.WrapLength * 0.5f;

                    Vector3 position = segment.localPosition;
                    position.z = z;
                    segment.localPosition = position;
                }
            }
        }

        private static float CruiseSpeed(GameSession session)
        {
            if (session == null)
            {
                return 0f;
            }

            BalanceConfig balance = session.Balance;
            float cruise = balance != null ? balance.trainCruiseSpeed : 14f;

            switch (session.Phase)
            {
                case ShiftPhase.Waiting:
                    return cruise;

                case ShiftPhase.TrainArriving:
                    float duration = balance != null ? balance.trainArrivalSeconds : 5f;
                    float t = Mathf.Clamp01(session.SecondsInPhase / Mathf.Max(0.01f, duration));
                    return cruise * (1f - t * t * (3f - 2f * t));

                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Open only between arrival and departure. While the door is shut the doorway is a wall, which is
        /// what makes the depot escape-proof without anybody checking anything.
        /// </summary>
        private void MoveDoor(GameSession session)
        {
            if (_door == null)
            {
                return;
            }

            bool open = session != null && !session.TrainDeparted
                        && session.Phase != ShiftPhase.Idle
                        && session.Phase != ShiftPhase.Waiting
                        && session.Phase != ShiftPhase.TrainArriving;

            Vector3 target = _doorClosedPosition + (open ? Vector3.forward * _doorSlide : Vector3.zero);
            _door.localPosition = Vector3.MoveTowards(_door.localPosition, target, DoorSpeed * Time.deltaTime);
        }

        private void MoveCar(GameSession session)
        {
            if (session == null || !session.TrainDeparted)
            {
                transform.localPosition = _dockPosition;
                return;
            }

            // Derived from elapsed time rather than integrated, so a late joiner sees the car where it must
            // be by now - usually long gone - rather than at the start of a journey they missed.
            float t = Mathf.Max(0f, session.SecondsSinceTrainLeft - DepartDelaySeconds);
            float acceleration = session.Balance != null ? session.Balance.trainDepartAcceleration : 3.5f;
            float travelled = Mathf.Min(DepartTravel, 0.5f * acceleration * t * t);
            transform.localPosition = _dockPosition + Vector3.forward * travelled;
        }
    }
}
