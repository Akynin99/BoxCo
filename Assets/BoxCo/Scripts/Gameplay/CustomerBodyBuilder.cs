using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// A person at the window: a low-poly body under a VisualRoot, and the one collider the aim probe
    /// needs on the gameplay root itself.
    ///
    /// The jacket still carries the errand. Who is collecting and who is bringing decides whether a
    /// player runs for a rack or comes empty handed, and that has to be readable from across the room -
    /// so the errand tints the outfit hard enough to survive the distance.
    /// </summary>
    internal static class CustomerBodyBuilder
    {
        private static readonly Color CollectTint = new Color(0.78f, 0.68f, 0.44f);
        private static readonly Color BringTint = new Color(0.40f, 0.56f, 0.72f);
        private static readonly Color ShipTint = new Color(0.52f, 0.70f, 0.50f);

        public static void Build(Transform parent, CustomerErrand errand)
        {
            const float height = 1.7f;
            const float radius = 0.28f;

            // The one collider on a customer, and it is what the aim probe finds. It belongs to the
            // gameplay root, not the visual - swapping the body for an authored model must never move
            // the thing the crosshair reads.
            var probe = parent.gameObject.AddComponent<CapsuleCollider>();
            probe.height = height;
            probe.radius = radius;
            probe.center = new Vector3(0f, height * 0.5f, 0f);

            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            if (theme == null)
            {
                return;
            }

            // Seeded off the instance id: stable for this person's lifetime, different between people in
            // the same queue. Nothing about looks replicates - the errand does, and the rest is local
            // dressing that only has to be consistent, not identical across machines.
            int seed = Mathf.Abs(parent.GetInstanceID());
            Color jacket = Color.Lerp(
                VisualTheme.Pick(theme.outfit, seed, CollectTint),
                errand == CustomerErrand.Bring ? BringTint : errand == CustomerErrand.Ship ? ShipTint : CollectTint,
                0.65f);

            CharacterKit.Build(parent, theme, height, jacket, seed, cap: errand != CustomerErrand.Collect);
        }

        public static void SetSeated(Transform parent, bool seated)
        {
            Transform body = parent.Find("VisualRoot");
            if (body == null)
            {
                return;
            }

            const float height = 1.7f;
            float legHeight = height * 0.42f;
            body.localPosition = seated
                ? new Vector3(0f, DecorKit.ChairSeatHeight - legHeight, 0f)
                : Vector3.zero;

            for (int i = 0; i < 2; i++)
            {
                Transform leg = body.Find(i == 0 ? "Leg_L" : "Leg_R");
                if (leg == null)
                {
                    continue;
                }

                float x = height * 0.075f * (i == 0 ? -0.7f : 0.7f);
                leg.localPosition = seated
                    ? new Vector3(x, legHeight, legHeight * 0.45f)
                    : new Vector3(x, legHeight * 0.5f, 0f);
                leg.localRotation = seated ? Quaternion.Euler(80f, 0f, 0f) : Quaternion.identity;
            }
        }
    }
}
