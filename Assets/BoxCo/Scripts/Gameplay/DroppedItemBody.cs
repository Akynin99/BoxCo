using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using UnityEngine;

namespace BoxCo.Gameplay
{
    public struct DroppedPose
    {
        public Vector3 Position;
        public Quaternion Rotation;
    }

    // Tools and film are depot scenery. Only their loose poses travel over the network.
    [DisallowMultipleComponent]
    public sealed class DroppedItemBody : MonoBehaviour
    {
        private Rigidbody _body;
        private Collider _probe;
        private bool _showingLoose;

        private void Awake()
        {
            _probe = GetComponent<Collider>();
            _body = gameObject.AddComponent<Rigidbody>();
            _body.isKinematic = true;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        public DroppedPose Pose => new DroppedPose { Position = _body.position, Rotation = _body.rotation };
        public static int ToolKey(ToolKind kind) => -1 - (int)kind;

        public static bool ValidRelease(Vector3 direction, float charge) =>
            StampPrint.IsFinite(direction) && direction.sqrMagnitude >= 0.99f && direction.sqrMagnitude <= 1.01f
            && charge >= 0f && charge <= 1f;

        public static bool InReach(NetworkPlayer player, Collider target, BalanceConfig balance)
        {
            if (target == null || !target.enabled || balance == null) return false;
            Physics.SyncTransforms();
            Vector3 eye = player.transform.position + Vector3.up * (player.Crouched ? balance.crouchEyeHeight : balance.playerEyeHeight);
            Vector3 gap = target.ClosestPoint(eye) - eye;
            float distance = gap.magnitude;
            if (distance > balance.interactReach + 0.3f) return false;
            if (distance <= 0.001f) return true;
            foreach (RaycastHit hit in Physics.RaycastAll(eye, gap / distance, distance,
                         Physics.DefaultRaycastLayers & ~HeldItemView.Mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != target && !hit.transform.IsChildOf(player.transform)
                    && hit.distance + 0.001f < distance) return false;
            }
            return true;
        }

        // Sweep from the carrier to the release point so an empty spot beyond a wall cannot be chosen.
        // At the endpoint the carrier must also be clear, before any of the colliders become dynamic.
        public static bool TryReleasePose(NetworkPlayer player, Vector3 direction, Bounds local, Quaternion rotation,
            out Vector3 position)
        {
            position = default;
            Physics.SyncTransforms();
            DepotGreyboxConfig config = GameContext.Instance.Registry.Greybox;
            Vector3 forward = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = player.transform.forward;
            Vector3 half = local.extents + Vector3.one * config.releaseClearance;
            Vector3 axis = Quaternion.Inverse(rotation) * forward;
            float depth = Mathf.Abs(axis.x) * half.x + Mathf.Abs(axis.y) * half.y + Mathf.Abs(axis.z) * half.z;
            CharacterController capsule = player.GetComponent<CharacterController>();
            float radius = capsule != null ? capsule.radius : 0f;
            float distance = Mathf.Max(config.releaseReach, radius + depth + config.releaseClearance);
            Vector3 start = player.transform.position + Vector3.up * Mathf.Max(config.releaseHeight, half.y + config.releaseClearance);
            int mask = Physics.DefaultRaycastLayers & ~HeldItemView.Mask;
            if (Physics.Raycast(start, forward, distance, mask, QueryTriggerInteraction.Ignore)) return false;
            foreach (RaycastHit hit in Physics.BoxCastAll(start, half, forward, rotation, distance, mask,
                         QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(player.transform)) return false;
            }
            Vector3 centre = start + forward * distance;
            if (Physics.CheckBox(centre, half, rotation, mask, QueryTriggerInteraction.Ignore)) return false;
            position = centre - rotation * local.center;
            return true;
        }

        internal bool Launch(NetworkPlayer player, Vector3 direction, bool thrown, float charge, BalanceConfig balance)
        {
            Bounds bounds;
            if (_probe is BoxCollider box) bounds = new Bounds(box.center, box.size);
            else if (_probe is CapsuleCollider pole)
                bounds = new Bounds(pole.center, new Vector3(pole.radius * 2f, pole.height, pole.radius * 2f));
            else return false;

            Quaternion rotation = Quaternion.Euler(0f, player.transform.eulerAngles.y, 0f);
            if (!TryReleasePose(player, direction, bounds, rotation, out Vector3 at)) return false;

            transform.SetParent(null, true);
            transform.SetPositionAndRotation(at, rotation);
            _body.position = at;
            _body.rotation = rotation;
            _probe.enabled = true;
            // Tools and film use the existing standard-item mass until individual masses are authored.
            _body.mass = balance.parcelMass;
            _body.isKinematic = false;
            _body.linearVelocity = thrown ? direction.normalized * balance.ThrowSpeed(charge, _body.mass) : Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.WakeUp();
            _showingLoose = true;
            return true;
        }

        internal void ShowLoose(DroppedPose pose, bool server)
        {
            if (server) return;
            if (!_showingLoose) transform.SetParent(null, true);
            _probe.enabled = true;
            float blend = _showingLoose ? 1f - Mathf.Exp(-Time.deltaTime * 24f) : 1f;
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, pose.Position, blend),
                Quaternion.Slerp(transform.rotation, pose.Rotation, blend));
            _showingLoose = true;
        }

        internal void StopLoose()
        {
            if (!_showingLoose) return;
            _body.isKinematic = true;
            _showingLoose = false;
        }
    }
}
