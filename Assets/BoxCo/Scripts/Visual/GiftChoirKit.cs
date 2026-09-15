using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The party props for the choir: a paper hat, an envelope, and a burst of confetti.
    ///
    /// All of it is faceted primitives in the gift's own colours, so a cat from outside the project wears
    /// something that belongs to the depot's world rather than to its own. Pure look, like the rest of the
    /// kit - nothing here has a collider or an opinion about gameplay.
    /// </summary>
    public static class GiftChoirKit
    {
        /// <summary>
        /// A cone with a pompom, standing on its base at the parent's origin. `size` is the cone's height.
        /// </summary>
        public static Transform Hat(Transform parent, VisualTheme theme, int seed, float size)
        {
            var root = new GameObject("Hat").transform;
            root.SetParent(parent, false);

            Color[] papers = { theme.giftPaper, theme.paintBlue, theme.paintGreen, theme.giftRibbon, theme.paintYellow };
            Color paper = papers[Mathf.Abs(seed) % papers.Length];
            Material paperM = MaterialKit.Matte(paper);
            Material trimM = MaterialKit.Emissive(theme.giftDot);

            float radius = size * 0.42f;

            // Six segments, not eight: at this size the facets have to be visible to read as paper.
            PartKit.Frustum(root, "Cone", new Vector3(0f, size * 0.5f, 0f), radius, 0f, size, paperM, 6);
            PartKit.Cylinder(root, "Brim", new Vector3(0f, size * 0.012f, 0f), radius * 1.12f, size * 0.025f, trimM, 6);
            PartKit.Sphere(root, "Pompom", new Vector3(0f, size * 1.02f, 0f), size * 0.13f, trimM);

            // One band around the cone, offset per cat so the row is not five of the same hat.
            float bandAt = 0.35f + 0.25f * ((Mathf.Abs(seed) / papers.Length) % 2);
            float bandRadius = Mathf.Lerp(radius, 0f, bandAt) * 1.03f;
            PartKit.Cylinder(root, "Band", new Vector3(0f, size * bandAt, 0f), bandRadius, size * 0.06f, trimM, 6);

            return root;
        }

        /// <summary>
        /// The spot of light over the choir, and nothing to hang it from: no shade, no cord, no bulb.
        /// It comes from wherever the depot's own lamps come from, which is nowhere in particular, and
        /// a fixture on a cord over a doorway drew the eye up from the cats it was meant to light.
        ///
        /// The one light the scene brings with it; it points straight down from the parent's origin.
        /// </summary>
        public static Transform Lamp(Transform parent, Color color, float intensity, float range, float spotAngle)
        {
            var root = new GameObject("Lamp").transform;
            root.SetParent(parent, false);

            var lightHost = new GameObject("Light");
            lightHost.transform.SetParent(root, false);
            lightHost.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var light = lightHost.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = spotAngle;
            light.innerSpotAngle = spotAngle * 0.55f;

            // Soft shadows from this one light only: it is the one place in the depot where a shadow
            // is worth its cost, because the point of the lamp is what it does to the cats under it.
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.7f;

            return root;
        }

        /// <summary>
        /// The five-by-seven glyphs the pennants can carry. Rows top to bottom, '#' is a cube. Only what
        /// the phrase needs and a few neighbours; anything else on a pennant is left blank.
        /// </summary>
        private static readonly System.Collections.Generic.Dictionary<char, string[]> Glyphs =
            new System.Collections.Generic.Dictionary<char, string[]>
            {
                ['A'] = new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
                ['B'] = new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." },
                ['C'] = new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." },
                ['D'] = new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." },
                ['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
                ['H'] = new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
                ['I'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "#####" },
                ['L'] = new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
                ['N'] = new[] { "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#" },
                ['O'] = new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
                ['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
                ['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
                ['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
                ['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
                ['U'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
                ['Y'] = new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." },
                ['!'] = new[] { "..#..", "..#..", "..#..", "..#..", "..#..", ".....", "..#.." },
            };

        /// <summary>
        /// A string of pennants hung between two points, one letter to a flag. The string sags in the
        /// middle the way a real one does - a parabola stands in for the catenary and nobody can tell -
        /// and every flag hangs straight down off it, facing +Z.
        ///
        /// The ends are at x = ±width/2 at the parent's origin height; `sag` is how far the middle drops.
        /// </summary>
        public static Transform Garland(Transform parent, VisualTheme theme, string text, float width, float sag)
        {
            var root = new GameObject("Garland").transform;
            root.SetParent(parent, false);

            Material stringM = MaterialKit.Matte(theme.rubber);
            Material letterM = MaterialKit.Emissive(theme.giftDot);
            Color[] cloths = { theme.giftPaper, theme.paintBlue, theme.paintYellow, theme.paintGreen, theme.giftRibbon };

            const int segments = 28;
            Vector3 PointAt(float t) => new Vector3((t - 0.5f) * width, -sag * (1f - Mathf.Pow(2f * t - 1f, 2f)), 0f);

            // The string: short straight pieces along the curve, thin enough to read as cord.
            for (int i = 0; i < segments; i++)
            {
                Vector3 a = PointAt((float)i / segments);
                Vector3 b = PointAt((float)(i + 1) / segments);
                GameObject piece = PartKit.Cylinder(root, "String", (a + b) * 0.5f, 0.006f, (b - a).magnitude, stringM, 4);
                piece.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            }

            // Two little hooks where it is tied off.
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Sphere(root, "Hook", new Vector3(s * width * 0.5f, 0f, 0f), 0.02f, stringM);
            }

            string phrase = (text ?? string.Empty).ToUpperInvariant();
            int slots = phrase.Length;
            if (slots == 0)
            {
                return root;
            }

            float flagWidth = Mathf.Min(0.18f, width / (slots + 1) * 0.92f);
            float flagHeight = flagWidth * 1.3f;
            float pixel = flagWidth / 8f;

            for (int i = 0; i < slots; i++)
            {
                char letter = phrase[i];
                if (letter == ' ')
                {
                    continue;
                }

                float t = (i + 1f) / (slots + 1f);
                Vector3 at = PointAt(t);

                var flag = new GameObject($"Flag_{letter}").transform;
                flag.SetParent(root, false);
                flag.localPosition = at;

                Material clothM = MaterialKit.Matte(cloths[i % cloths.Length]);
                PartKit.Box(flag, "Cloth", new Vector3(0f, -flagHeight * 0.5f - 0.01f, 0f),
                    new Vector3(flagWidth, flagHeight, 0.006f), clothM);

                if (!Glyphs.TryGetValue(letter, out string[] rows))
                {
                    continue;
                }

                // Five by seven cubes, centred on the cloth, a hair proud of its face on both sides so
                // the word reads from the hall as well as from the counter.
                float left = -2f * pixel;
                float top = -flagHeight * 0.5f - 0.01f + 3f * pixel;
                for (int r = 0; r < rows.Length; r++)
                {
                    for (int c = 0; c < rows[r].Length; c++)
                    {
                        if (rows[r][c] != '#')
                        {
                            continue;
                        }

                        PartKit.Box(flag, "Px", new Vector3(left + c * pixel, top - r * pixel, 0f),
                            new Vector3(pixel * 0.95f, pixel * 0.95f, 0.012f), letterM);
                    }
                }
            }

            return root;
        }

        /// <summary>
        /// A box for a cat to stand on, standing on the parent's origin. `height` is where its top is.
        ///
        /// Every box is its own shape and colour, by seed rather than by roll: a row of identical
        /// crates reads as furniture, a row of odd ones reads as whatever was to hand. Some are two
        /// boxes stacked, which is also how the row gets its different heights.
        /// </summary>
        public static Transform Pedestal(Transform parent, VisualTheme theme, int seed, float size, float variety,
            out float height)
        {
            var root = new GameObject("Pedestal").transform;
            root.SetParent(parent, false);

            Color[] paints =
            {
                theme.cardboard, theme.paintBlue, theme.paintGreen, theme.paintRed, theme.paintYellow,
                theme.giftPaper, theme.cardboardDark
            };
            int s = Mathf.Abs(seed);
            Color paint = paints[s % paints.Length];
            Material paintM = MaterialKit.Matte(paint);
            Material tapeM = MaterialKit.Matte(theme.tape);
            float bevel = size * 0.04f;

            // Three independent fixed patterns off the seed, so width, depth and height do not move together.
            float u1 = ((s * 7919 + 13) % 100) / 99f;
            float u2 = ((s * 104729 + 41) % 100) / 99f;
            float u3 = ((s * 1301 + 7) % 100) / 99f;
            float width = size * (1f + variety * (u1 - 0.5f) * 2f);
            float depth = size * (1f + variety * (u2 - 0.5f) * 2f);
            float body = size * (0.85f + variety * (u3 - 0.5f) * 2f);

            PartKit.Box(root, "Body", new Vector3(0f, body * 0.5f, 0f), new Vector3(width, body, depth), paintM, bevel);
            PartKit.Box(root, "Tape", new Vector3(0f, body + 0.002f, 0f),
                new Vector3(width * 0.18f, 0.004f, depth * 1.004f), tapeM);

            height = body;

            // Every other one is two boxes: a smaller one on top, turned a little, in a second colour.
            if (s % 2 == 1)
            {
                Color second = paints[(s / 2 + 3) % paints.Length];
                Material secondM = MaterialKit.Matte(second);
                float topSize = Mathf.Min(width, depth) * 0.72f;
                float topHeight = size * 0.42f;

                GameObject top = PartKit.Box(root, "Top", new Vector3(0f, body + topHeight * 0.5f, 0f),
                    new Vector3(topSize, topHeight, topSize), secondM, bevel);
                top.transform.localRotation = Quaternion.Euler(0f, (u2 - 0.5f) * 24f, 0f);
                height = body + topHeight;
            }

            return root;
        }

        /// <summary>
        /// A sealed envelope, `width` across, centred on the parent's origin with its face along +Z.
        /// </summary>
        public static Transform Envelope(Transform parent, VisualTheme theme, float width)
        {
            var root = new GameObject("Envelope").transform;
            root.SetParent(parent, false);

            float height = width * 0.66f;
            float thickness = width * 0.05f;

            Material paperM = MaterialKit.Matte(theme.label);
            Material foldM = MaterialKit.Matte(theme.tape);
            Material sealM = MaterialKit.Emissive(theme.giftPaper);

            PartKit.Box(root, "Body", Vector3.zero, new Vector3(width, height, thickness), paperM, thickness * 0.3f);

            // The flap: two strips from the top corners down to the middle, drawn a hair proud of the face.
            float flapLength = Mathf.Sqrt(width * width * 0.25f + height * height * 0.25f);
            float flapAngle = Mathf.Atan2(height * 0.5f, width * 0.5f) * Mathf.Rad2Deg;
            foreach (int s in new[] { -1, 1 })
            {
                GameObject strip = PartKit.Box(root, "Flap",
                    new Vector3(s * width * 0.25f, height * 0.25f, thickness * 0.5f + 0.001f),
                    new Vector3(flapLength, height * 0.06f, 0.002f), foldM);
                strip.transform.localRotation = Quaternion.Euler(0f, 0f, -s * flapAngle);
            }

            // Wax seal where the flap lands, and a little paw pressed into it.
            Transform seal = PartKit.Cylinder(root, "Seal", new Vector3(0f, -height * 0.02f, thickness * 0.5f + 0.003f),
                width * 0.09f, 0.004f, sealM, 8).transform;
            seal.localRotation = Quaternion.Euler(90f, 0f, 0f);

            Material padM = MaterialKit.Matte(theme.giftDot);
            float pawZ = thickness * 0.5f + 0.0065f;
            Paw(root, padM, new Vector3(0f, -height * 0.02f, pawZ), width * 0.05f);

            return root;
        }

        /// <summary>A paw print facing +Z: a pad and four toes.</summary>
        private static void Paw(Transform parent, Material material, Vector3 at, float size)
        {
            var paw = new GameObject("Paw").transform;
            paw.SetParent(parent, false);
            paw.localPosition = at;

            Dot(paw, material, new Vector3(0f, -size * 0.25f, 0f), size * 0.42f);
            Dot(paw, material, new Vector3(-size * 0.55f, size * 0.35f, 0f), size * 0.2f);
            Dot(paw, material, new Vector3(-size * 0.2f, size * 0.62f, 0f), size * 0.2f);
            Dot(paw, material, new Vector3(size * 0.2f, size * 0.62f, 0f), size * 0.2f);
            Dot(paw, material, new Vector3(size * 0.55f, size * 0.35f, 0f), size * 0.2f);
        }

        private static void Dot(Transform parent, Material material, Vector3 at, float radius)
        {
            GameObject dot = PartKit.Cylinder(parent, "Dot", at, radius, 0.002f, material, 6);
            dot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        /// <summary>
        /// One burst of little cubes thrown up from a point, gone after a few seconds. Fire and forget:
        /// the object destroys itself once the last piece has landed.
        /// </summary>
        public static void ConfettiBurst(Vector3 position, VisualTheme theme, float radius, int count = 90)
        {
            var host = new GameObject("[Confetti]");
            host.transform.position = position;

            var particles = host.AddComponent<ParticleSystem>();

            // Emission off before anything else is touched, or the first frame is a burst of default
            // white spheres - the same trap the gift wrapping's confetti walks around.
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = false;
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.55f;
            main.maxParticles = count;
            main.startColor = new ParticleSystem.MinMaxGradient(theme.giftRibbon, theme.giftPaper);

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = radius;

            ParticleSystem.RotationOverLifetimeModule spin = particles.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-3f, 3f);

            ParticleSystem.LimitVelocityOverLifetimeModule drag = particles.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.4f;

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = MeshKit.Box(Vector3.one, 0.12f);
            renderer.sharedMaterial = MaterialKit.Emissive(theme.giftDot);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            particles.Play();

            Object.Destroy(host, 3.5f);
        }
    }
}
