using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Throws the lid off an opened parcel: up off the rim, over in an arc, and down flat on the floor
    /// beside the box.
    ///
    /// Scripted rather than dropped into physics. A rigid body would be more honest and would also
    /// occasionally wedge the lid inside the box, bounce it under a rack or send it through the counter -
    /// and this is a lid that has one job, once, in front of somebody who is meant to be enjoying it.
    ///
    /// Runs on unscaled time so a solo pause cannot leave a lid hanging in the air.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GiftLid : MonoBehaviour
    {
        /// <summary>How long the throw takes. Public because what comes next waits for the lid to land.</summary>
        public const float FlightSeconds = 0.85f;

        private Vector3 _from;
        private Vector3 _to;
        private float _arc;
        private float _spin;
        private float _startedAt;

        /// <summary>Sets up the throw from where the lid is now. Local space, so the box may stand anywhere.</summary>
        public void Throw(float boxSize)
        {
            _from = transform.localPosition;

            // Landing to one side and a little forward, so it never covers the thing it just uncovered.
            _to = new Vector3(boxSize * 0.95f, boxSize * 0.03f, boxSize * 0.28f);
            _arc = boxSize * 0.55f;
            _spin = 165f;
            _startedAt = Time.unscaledTime;
        }

        private void Update()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - _startedAt) / FlightSeconds);

            // Eased out of the box and eased into the floor, with a parabola on top: the straight line
            // alone reads as a lid sliding, which is not what a lid coming off a box does.
            float travel = Mathf.SmoothStep(0f, 1f, t);
            Vector3 position = Vector3.Lerp(_from, _to, travel);
            position.y += _arc * Mathf.Sin(travel * Mathf.PI);
            transform.localPosition = position;

            // Most of the turn happens early, while it is still climbing, so it is clearly off and over
            // before it settles rather than rolling on the ground at the end.
            transform.localRotation = Quaternion.Euler(0f, 0f, -_spin * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.35f)));

            if (t >= 1f)
            {
                Destroy(this);
            }
        }
    }
}
