using System.Collections.Generic;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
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
        private readonly List<Transform> _segments = new List<Transform>();
        private readonly List<float> _segmentHomes = new List<float>();
        private float _wrapLength = 1f;
        private float _scroll;

        public void Configure(Transform door, float doorSlide, List<Transform> segments, float wrapLength)
        {
            _door = door;
            _doorClosedPosition = door != null ? door.localPosition : Vector3.zero;
            _doorSlide = doorSlide;
            _dockPosition = transform.localPosition;
            _wrapLength = Mathf.Max(1f, wrapLength);

            _segments.Clear();
            _segmentHomes.Clear();
            foreach (Transform segment in segments)
            {
                _segments.Add(segment);
                _segmentHomes.Add(segment.localPosition.z);
            }
        }

        private void Update()
        {
            GameSession session = GameSession.Instance;
            ScrollScenery(session);
            MoveDoor(session);
            MoveCar(session);
        }

        /// <summary>
        /// The journey. Posts and buildings stream past the windows at cruise while the session waits, ease
        /// to a stop over the arrival phase, and never move again.
        /// </summary>
        private void ScrollScenery(GameSession session)
        {
            float speed = CruiseSpeed(session);
            if (speed <= 0f || _segments.Count == 0)
            {
                return;
            }

            _scroll = Mathf.Repeat(_scroll + speed * Time.deltaTime, _wrapLength);

            for (int i = 0; i < _segments.Count; i++)
            {
                float z = Mathf.Repeat(_segmentHomes[i] - _scroll + _wrapLength * 0.5f, _wrapLength)
                          - _wrapLength * 0.5f;

                Vector3 position = _segments[i].localPosition;
                position.z = z;
                _segments[i].localPosition = position;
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
