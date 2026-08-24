using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The world outside the depot: trees, bushes, rocks, hills, mountains, posts, lamps, fences, rails
    /// and platforms. Everything a journey is made of, and everything the showcase lays out.
    ///
    /// Variety is seeded, never rolled. Every piece takes a seed and derives its size, colour pick and
    /// proportions from it with a small hash, so the same seed is the same tree on every machine - which
    /// is what lets scenery be built locally everywhere without a byte on the wire.
    /// </summary>
    public static class EnvironmentKit
    {
        /// <summary>A cheap deterministic 0..1 from a seed and a salt. Never UnityEngine.Random.</summary>
        public static float Hash01(int seed, int salt)
        {
            float h = Mathf.Sin(seed * 12.9898f + salt * 78.233f) * 43758.5453f;
            return h - Mathf.Floor(h);
        }

        private static float Range(int seed, int salt, float min, float max)
            => Mathf.Lerp(min, max, Hash01(seed, salt));

        /// <summary>A fir: a trunk and two or three stacked crown cones. The classic diorama tree.</summary>
        public static Transform Fir(Transform parent, VisualTheme theme, Vector3 at, int seed)
        {
            var root = new GameObject("Fir").transform;
            root.SetParent(parent, false);
            root.localPosition = at;

            float height = Range(seed, 1, 2.2f, 3.6f);
            float crownR = height * Range(seed, 2, 0.26f, 0.34f);
            Color green = VisualTheme.Pick(theme.foliage, seed, theme.grass);
            Material leaf = MaterialKit.Matte(green);

            PartKit.Frustum(root, "Trunk", new Vector3(0f, height * 0.14f, 0f),
                height * 0.05f, height * 0.035f, height * 0.28f, MaterialKit.Matte(theme.trunk), 6);

            int tiers = 2 + (int)(Hash01(seed, 3) * 2f);
            for (int i = 0; i < tiers; i++)
            {
                float t = (float)i / tiers;
                float y = height * (0.3f + 0.62f * t);
                float r = crownR * (1f - t * 0.55f);
                PartKit.Frustum(root, $"Crown_{i}", new Vector3(0f, y, 0f),
                    r, r * 0.1f, height * 0.42f, leaf, 7);
            }

            root.localRotation = Quaternion.Euler(0f, Range(seed, 4, 0f, 360f), 0f);
            return root;
        }

        /// <summary>A leafy tree: a trunk and a faceted blob, slightly squashed so no two read alike.</summary>
        public static Transform Tree(Transform parent, VisualTheme theme, Vector3 at, int seed)
        {
            var root = new GameObject("Tree").transform;
            root.SetParent(parent, false);
            root.localPosition = at;

            float height = Range(seed, 1, 2.4f, 3.4f);
            float crownR = height * Range(seed, 2, 0.30f, 0.4f);
            Color green = VisualTheme.Pick(theme.foliage, seed + 1, theme.grass);

            PartKit.Frustum(root, "Trunk", new Vector3(0f, height * 0.25f, 0f),
                height * 0.06f, height * 0.045f, height * 0.5f, MaterialKit.Matte(theme.trunk), 6);

            GameObject crown = PartKit.Sphere(root, "Crown",
                new Vector3(0f, height * 0.68f, 0f), crownR, MaterialKit.Matte(green));
            crown.transform.localScale = new Vector3(1f, Range(seed, 3, 0.82f, 1.05f), 1f);

            root.localRotation = Quaternion.Euler(0f, Range(seed, 4, 0f, 360f), 0f);
            return root;
        }

        /// <summary>A bush: one or two low blobs. Filler that keeps the ground line from being a ruler.</summary>
        public static Transform Bush(Transform parent, VisualTheme theme, Vector3 at, int seed)
        {
            var root = new GameObject("Bush").transform;
            root.SetParent(parent, false);
            root.localPosition = at;

            Color green = VisualTheme.Pick(theme.foliage, seed + 2, theme.grass);
            float r = Range(seed, 1, 0.35f, 0.6f);
            GameObject blob = PartKit.Sphere(root, "Blob", new Vector3(0f, r * 0.7f, 0f), r, MaterialKit.Matte(green));
            blob.transform.localScale = new Vector3(1.15f, 0.75f, 1.05f);

            if (Hash01(seed, 2) > 0.5f)
            {
                PartKit.Sphere(root, "Blob_2", new Vector3(r * 0.8f, r * 0.5f, r * 0.3f), r * 0.7f,
                    MaterialKit.Matte(green * 0.92f)).transform.localScale = new Vector3(1.1f, 0.7f, 1f);
            }

            return root;
        }

        /// <summary>A boulder, jittered by seed.</summary>
        public static Transform Boulder(Transform parent, VisualTheme theme, Vector3 at, int seed)
        {
            var root = new GameObject("Boulder").transform;
            root.SetParent(parent, false);
            root.localPosition = at;

            float r = Range(seed, 1, 0.3f, 0.8f);
            PartKit.Rock(root, "Rock", new Vector3(0f, r * 0.55f, 0f), r, seed, MaterialKit.Matte(theme.rock));
            root.localRotation = Quaternion.Euler(0f, Range(seed, 2, 0f, 360f), 0f);
            return root;
        }

        /// <summary>A soft green hill for the middle distance: a wide squashed blob, not a landform.</summary>
        public static Transform Hill(Transform parent, VisualTheme theme, Vector3 at, int seed)
        {
            var root = new GameObject("Hill").transform;
            root.SetParent(parent, false);
            root.localPosition = at;

            float r = Range(seed, 1, 6f, 11f);
            GameObject dome = PartKit.Sphere(root, "Dome", Vector3.zero, r,
                MaterialKit.Matte(Color.Lerp(theme.grass, theme.earth, Hash01(seed, 2) * 0.4f)));
            dome.transform.localScale = new Vector3(1.4f, Range(seed, 3, 0.22f, 0.34f), 1f);
            return root;
        }

        /// <summary>A far mountain: two or three overlapping peaks with snow caps.</summary>
        public static Transform Mountain(Transform parent, VisualTheme theme, Vector3 at, int seed)
        {
            var root = new GameObject("Mountain").transform;
            root.SetParent(parent, false);
            root.localPosition = at;

            int peaks = 2 + (int)(Hash01(seed, 1) * 2f);
            for (int i = 0; i < peaks; i++)
            {
                float h = Range(seed, 10 + i, 9f, 17f);
                float r = h * Range(seed, 20 + i, 0.55f, 0.75f);
                float z = (i - (peaks - 1) * 0.5f) * r * 0.9f;

                PartKit.Frustum(root, $"Peak_{i}", new Vector3(0f, h * 0.5f, z),
                    r, 0f, h, MaterialKit.Matte(theme.mountain), 6);

                // The snow cap is a smaller cone nested into the tip - two materials, no texture.
                PartKit.Frustum(root, $"Snow_{i}", new Vector3(0f, h * 0.8f, z),
                    r * 0.22f, 0f, h * 0.22f, MaterialKit.Matte(theme.mountainSnow), 6);
            }

            return root;
        }

        /// <summary>A telegraph pole with a crossarm - the near layer's beat, flicking past the windows.</summary>
        public static Transform Pole(Transform parent, VisualTheme theme, Vector3 at, int seed)
        {
            var root = new GameObject("Pole").transform;
            root.SetParent(parent, false);
            root.localPosition = at;

            float h = Range(seed, 1, 3.2f, 3.8f);
            Material wood = MaterialKit.Matte(theme.wood);
            PartKit.Frustum(root, "Post", new Vector3(0f, h * 0.5f, 0f), 0.07f, 0.055f, h, wood, 6);
            PartKit.Box(root, "Crossarm", new Vector3(0f, h * 0.88f, 0f),
                new Vector3(0.08f, 0.08f, 0.9f), wood, 0.01f);
            return root;
        }

        /// <summary>A platform lamp: post, curved arm, glowing head. Lights nothing - it is scenery.</summary>
        public static Transform Lamp(Transform parent, VisualTheme theme, Vector3 at)
        {
            var root = new GameObject("Lamp").transform;
            root.SetParent(parent, false);
            root.localPosition = at;

            Material metal = MaterialKit.Matte(theme.metalDark);
            PartKit.Frustum(root, "Post", new Vector3(0f, 1.5f, 0f), 0.06f, 0.045f, 3f, metal, 6);
            PartKit.Box(root, "Arm", new Vector3(0.22f, 3.02f, 0f), new Vector3(0.5f, 0.06f, 0.06f), metal);
            PartKit.Frustum(root, "Shade", new Vector3(0.44f, 2.94f, 0f), 0.16f, 0.06f, 0.14f, metal, 8);
            PartKit.Box(root, "Bulb", new Vector3(0.44f, 2.86f, 0f),
                new Vector3(0.12f, 0.04f, 0.12f), MaterialKit.Emissive(theme.headlight));
            return root;
        }

        /// <summary>A run of track: two rails on sleepers, along Z. Replaces the two long boxes.</summary>
        public static Transform Rails(Transform parent, VisualTheme theme, float length, float gauge)
        {
            var root = new GameObject("Rails").transform;
            root.SetParent(parent, false);

            Material steel = MaterialKit.Matte(theme.metal);
            Material sleeperM = MaterialKit.Matte(theme.wood);

            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(root, "Rail", new Vector3(s * gauge * 0.5f, 0.14f, 0f),
                    new Vector3(0.1f, 0.12f, length), steel, 0.02f);
            }

            int sleepers = Mathf.Max(2, Mathf.FloorToInt(length / 0.8f));
            for (int i = 0; i < sleepers; i++)
            {
                float z = -length * 0.5f + (i + 0.5f) * (length / sleepers);
                PartKit.Box(root, "Sleeper", new Vector3(0f, 0.045f, z),
                    new Vector3(gauge + 0.7f, 0.09f, 0.24f), sleeperM, 0.015f);
            }

            return root;
        }

        /// <summary>A stretch of fence: posts and two horizontal bars, along Z.</summary>
        public static Transform Fence(Transform parent, VisualTheme theme, Vector3 at, float length, int seed)
        {
            var root = new GameObject("Fence").transform;
            root.SetParent(parent, false);
            root.localPosition = at;

            Material wood = MaterialKit.Matte(theme.wood);
            int posts = Mathf.Max(2, Mathf.FloorToInt(length / 1.4f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float z = -length * 0.5f + i * (length / (posts - 1));
                PartKit.Box(root, "Post", new Vector3(0f, 0.42f, z),
                    new Vector3(0.09f, 0.84f + Hash01(seed, i) * 0.06f, 0.09f), wood, 0.012f);
            }

            PartKit.Box(root, "Bar_Top", new Vector3(0f, 0.68f, 0f), new Vector3(0.05f, 0.08f, length), wood);
            PartKit.Box(root, "Bar_Low", new Vector3(0f, 0.34f, 0f), new Vector3(0.05f, 0.08f, length), wood);
            return root;
        }
    }
}
