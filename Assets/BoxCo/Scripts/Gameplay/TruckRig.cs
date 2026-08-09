using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Drives the truck in and out, and raises the garage door to meet it.
    ///
    /// Nothing here replicates. The phase and the tick it started on already do, and both are enough for
    /// every machine to work out where a truck that left at a known moment must be by now - which is the
    /// conveyor rule from the plan applied to a lorry. Sending a moving transform for a vehicle whose whole
    /// path is a straight line between two numbers would be paying for something everyone can derive.
    ///
    /// Cargo rides along for free: a parked parcel is parented to the bed surface and takes its position
    /// from the cell it sits in, so the truck arrives loaded without a single parcel being told it moved.
    ///
    /// The door is what makes the doorway safe. It only opens once the truck is nearly docked, and the bed's
    /// open end fills the opening exactly, so there is never a frame where the depot has a hole to the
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

        public void Configure(
            Transform door, Vector3 dockPosition, Vector3 streetPosition, float doorTravel)
        {
            _door = door;
            _dockPosition = dockPosition;
            _streetPosition = streetPosition;
            _doorClosedPosition = door != null ? door.localPosition : Vector3.zero;
            _doorTravel = doorTravel;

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
        }

        /// <summary>
        /// How far in the truck is: nought out on the street, one docked against the wall.
        ///
        /// Read from the phase and the time spent in it, so a client that joined halfway through an arrival
        /// still puts the truck where it should be rather than at the start of a journey it missed.
        /// </summary>
        private static float Docked(GameSession session)
        {
            BalanceConfig balance = session.Balance;
            float elapsed = session.SecondsInPhase;

            switch (session.Phase)
            {
                case ShiftPhase.TruckArriving:
                    return balance == null ? 1f : Mathf.Clamp01(elapsed / Mathf.Max(0.01f, balance.truckArrivalSeconds));

                case ShiftPhase.Unloading:
                case ShiftPhase.Loading:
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

            // Shut until the truck is nearly in, so the opening is never a way out to the street.
            float open = Mathf.InverseLerp(1f - DoorFraction, 1f, docked);
            _door.localPosition = _doorClosedPosition + Vector3.up * (_doorTravel * open);
        }

        /// <summary>Eases both ends, so the truck rolls up rather than snapping into place.</summary>
        private static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
