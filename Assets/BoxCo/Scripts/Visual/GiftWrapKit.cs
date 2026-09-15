using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// A parcel that turned up wrapped: bright paper with a polka dot print, ribbon crossing the lid and
    /// running down all four sides, a bow on top, and a slow drift of confetti rising off it.
    ///
    /// It has to be recognisable from across the hall, from any angle, and in a warehouse that spends
    /// half the day dim - so the ribbon goes round every face rather than sitting on the lid, and the
    /// confetti and the ribbon carry their own light. Everything else in this depot is brown cardboard
    /// and grey concrete; this is the one object allowed to be loud.
    /// </summary>
    public static class GiftWrapKit
    {
        /// <summary>Builds the look under its own root and returns the paper renderer for tinting.</summary>
        public static MeshRenderer Build(
            Transform parent, VisualTheme theme, Vector3 size, Color paper, Color ribbon,
            out Transform visualRoot)
        {
            visualRoot = PartKit.VisualRoot(parent);

            float skin = Mathf.Min(size.x, size.y) * 0.014f;

            // The ribbon glows a little of its own accord. Not for spectacle: the depot runs on lamplight
            // from the afternoon onwards, and a parcel that goes as grey as everything else after dusk
            // would stop being findable exactly when it matters.
            Material ribbonM = MaterialKit.Emissive(ribbon);
            float band = size.x * 0.14f;

            GameObject body = PartKit.Box(visualRoot, "Paper", Vector3.zero, size,
                MaterialKit.Matte(paper), theme.bevelSmall + size.x * 0.02f);

            BuildDots(visualRoot, theme, size, skin);

            // Two bands crossing on the lid and wrapping right round the box, so the ribbon reads from
            // above, from the side and from behind - a box you can only identify from the front would be
            // missed on a shelf.
            PartKit.Box(visualRoot, "Ribbon_Lid_X",
                new Vector3(0f, size.y * 0.5f + skin * 0.5f, 0f),
                new Vector3(band, skin, size.z * 1.002f), ribbonM);

            PartKit.Box(visualRoot, "Ribbon_Lid_Z",
                new Vector3(0f, size.y * 0.5f + skin * 0.5f, 0f),
                new Vector3(size.x * 1.002f, skin, band), ribbonM);

            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(visualRoot, "Ribbon_Side_Z",
                    new Vector3(0f, 0f, s * (size.z * 0.5f + skin * 0.5f)),
                    new Vector3(band, size.y * 1.002f, skin), ribbonM);

                PartKit.Box(visualRoot, "Ribbon_Side_X",
                    new Vector3(s * (size.x * 0.5f + skin * 0.5f), 0f, 0f),
                    new Vector3(skin, size.y * 1.002f, band), ribbonM);
            }

            BuildBow(visualRoot, size, band, ribbonM);
            BuildConfetti(visualRoot, theme, size);
            return body.GetComponent<MeshRenderer>();
        }

        /// <summary>
        /// The same parcel built as a box that can actually be opened: a hollow base with walls, and a
        /// separate lid the caller can throw off.
        ///
        /// The carried parcel is one solid block because nothing ever looks inside it. This one is for
        /// the moment somebody does, so it is hollow, and the lid is its own transform with the bow and
        /// the crossed ribbon riding on it - lifting the lid has to take the bow with it or the illusion
        /// dies in the first frame of the animation.
        ///
        /// Standing on its own base rather than centred, and base plus lid come to exactly `size`: this
        /// replaces a parcel out in the world, and a box that changed height or sank into the floor the
        /// moment it opened would give the whole trick away.
        /// </summary>
        public static Transform BuildOpenable(Transform parent, VisualTheme theme, float size, out Transform lid)
        {
            var root = new GameObject("GiftBox").transform;
            root.SetParent(parent, false);

            Material paperM = MaterialKit.Matte(theme.giftPaper);
            Material ribbonM = MaterialKit.Emissive(theme.giftRibbon);

            float wall = size * 0.035f;
            float height = size * 0.86f;
            float band = size * 0.14f;
            float half = size * 0.5f;
            float bevel = size * 0.02f;

            var body = new GameObject("Base").transform;
            body.SetParent(root, false);

            PartKit.Box(body, "Floor", new Vector3(0f, wall * 0.5f, 0f),
                new Vector3(size, wall, size), paperM, bevel);

            foreach (int s2 in new[] { -1, 1 })
            {
                PartKit.Box(body, "Wall_Z", new Vector3(0f, height * 0.5f, s2 * (half - wall * 0.5f)),
                    new Vector3(size, height, wall), paperM, bevel);

                PartKit.Box(body, "Wall_X", new Vector3(s2 * (half - wall * 0.5f), height * 0.5f, 0f),
                    new Vector3(wall, height, size - wall * 2f), paperM, bevel);
            }

            // Ribbon down all four outer walls, meeting the lid's cross where the two halves join.
            foreach (int s2 in new[] { -1, 1 })
            {
                PartKit.Box(body, "Ribbon_Z", new Vector3(0f, height * 0.5f, s2 * (half + 0.002f)),
                    new Vector3(band, height, 0.006f), ribbonM);

                PartKit.Box(body, "Ribbon_X", new Vector3(s2 * (half + 0.002f), height * 0.5f, 0f),
                    new Vector3(0.006f, height, band), ribbonM);
            }

            // The print, on the four walls only: a lid carries the bow, and dots under it would be lost.
            Material dotM = MaterialKit.Matte(theme.giftDot);
            float r = size * 0.06f;
            foreach (int a in new[] { -1, 1 })
            {
                foreach (int b in new[] { -1, 1 })
                {
                    float y = height * (b > 0 ? 0.72f : 0.3f);
                    Spot(body, dotM, new Vector3(a * size * 0.27f, y, half + 0.004f), r, Vector3.forward);
                    Spot(body, dotM, new Vector3(a * size * 0.27f, y, -(half + 0.004f)), r, Vector3.forward);
                    Spot(body, dotM, new Vector3(half + 0.004f, y, a * size * 0.27f), r, Vector3.right);
                    Spot(body, dotM, new Vector3(-(half + 0.004f), y, a * size * 0.27f), r, Vector3.right);
                }
            }

            // The lid: a plate with a short skirt, sitting on the base with a hair of overhang.
            lid = new GameObject("Lid").transform;
            lid.SetParent(root, false);
            lid.localPosition = new Vector3(0f, height, 0f);

            float lidSize = size * 1.05f;
            float lidHeight = size * 0.14f;
            float plate = size * 0.04f;

            PartKit.Box(lid, "Plate", new Vector3(0f, lidHeight - plate * 0.5f, 0f),
                new Vector3(lidSize, plate, lidSize), paperM, bevel);

            foreach (int s2 in new[] { -1, 1 })
            {
                PartKit.Box(lid, "Skirt_Z", new Vector3(0f, lidHeight * 0.5f, s2 * (lidSize * 0.5f - wall * 0.5f)),
                    new Vector3(lidSize, lidHeight, wall), paperM, bevel);

                PartKit.Box(lid, "Skirt_X", new Vector3(s2 * (lidSize * 0.5f - wall * 0.5f), lidHeight * 0.5f, 0f),
                    new Vector3(wall, lidHeight, lidSize - wall * 2f), paperM, bevel);
            }

            PartKit.Box(lid, "Ribbon_Lid_X", new Vector3(0f, lidHeight + 0.003f, 0f),
                new Vector3(band, 0.006f, lidSize * 1.002f), ribbonM);

            PartKit.Box(lid, "Ribbon_Lid_Z", new Vector3(0f, lidHeight + 0.003f, 0f),
                new Vector3(lidSize * 1.002f, 0.006f, band), ribbonM);

            BuildBow(lid, new Vector3(lidSize, lidHeight * 2f, lidSize), band, ribbonM);
            return root;
        }

        /// <summary>
        /// The polka dot print. One dot in each quarter of every face - the ribbon already divides each
        /// face into quarters, so the dots land in the spaces it leaves rather than fighting it, and the
        /// print reads as a pattern instead of as scattered specks.
        /// </summary>
        private static void BuildDots(Transform root, VisualTheme theme, Vector3 size, float skin)
        {
            Material dot = MaterialKit.Matte(theme.giftDot);
            float r = size.x * 0.075f;
            Vector3 half = size * 0.5f;

            foreach (int a in new[] { -1, 1 })
            {
                foreach (int b in new[] { -1, 1 })
                {
                    float ox = a * size.x * 0.27f;
                    float oy = b * size.y * 0.27f;
                    float oz = b * size.z * 0.27f;
                    float oz2 = a * size.z * 0.27f;

                    Spot(root, dot, new Vector3(ox, oy, half.z + skin * 0.6f), r, Vector3.forward);
                    Spot(root, dot, new Vector3(ox, oy, -(half.z + skin * 0.6f)), r, Vector3.forward);
                    Spot(root, dot, new Vector3(half.x + skin * 0.6f, oy, oz2), r, Vector3.right);
                    Spot(root, dot, new Vector3(-(half.x + skin * 0.6f), oy, oz2), r, Vector3.right);
                    Spot(root, dot, new Vector3(ox, half.y + skin * 0.6f, oz), r, Vector3.up);
                }
            }
        }

        /// <summary>One printed dot: a flat disc lying against a face, thin enough to read as ink.</summary>
        private static void Spot(Transform root, Material material, Vector3 at, float radius, Vector3 normal)
        {
            GameObject spot = PartKit.Cylinder(root, "Dot", at, radius, 0.004f, material, 10);

            // A cylinder stands on Y, so only the two side faces need turning onto their normal.
            if (normal == Vector3.forward)
            {
                spot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }
            else if (normal == Vector3.right)
            {
                spot.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
        }

        /// <summary>
        /// Four loops and a knot. Built from flat boxes turned on two axes rather than from anything
        /// curved: at this size the eye reads the shape and the tilt, never the geometry.
        /// </summary>
        private static void BuildBow(Transform root, Vector3 size, float band, Material ribbon)
        {
            float knotY = size.y * 0.5f + band * 0.22f;
            float loop = size.x * 0.30f;

            for (int i = 0; i < 4; i++)
            {
                GameObject petal = PartKit.Box(root, $"Bow_Loop_{i}",
                    Vector3.zero, new Vector3(loop, band * 0.5f, band * 0.85f), ribbon, band * 0.2f);

                // Placed by rotating the whole loop about the knot, so all four sit at the same lean and
                // the same distance without four sets of hand-written coordinates.
                float yaw = i * 90f + 45f;
                petal.transform.localRotation = Quaternion.Euler(0f, yaw, 28f);
                petal.transform.localPosition =
                    new Vector3(0f, knotY + band * 0.24f, 0f)
                    + Quaternion.Euler(0f, yaw, 0f) * new Vector3(loop * 0.52f, 0f, 0f);
            }

            PartKit.Box(root, "Bow_Knot", new Vector3(0f, knotY + band * 0.3f, 0f),
                new Vector3(band * 0.8f, band * 0.7f, band * 0.8f), ribbon, band * 0.25f);

            // Two tails trailing off the knot onto the lid: the detail that stops it looking like a
            // propeller and starts it looking like something somebody tied.
            foreach (int s in new[] { -1, 1 })
            {
                GameObject tail = PartKit.Box(root, "Bow_Tail",
                    Vector3.zero, new Vector3(band * 0.55f, band * 0.2f, size.z * 0.34f), ribbon);
                tail.transform.localRotation = Quaternion.Euler(-22f, s * 34f, 0f);
                tail.transform.localPosition = new Vector3(
                    s * band * 0.2f, knotY, s * size.z * 0.16f);
            }
        }

        /// <summary>
        /// A slow rise of little cubes off the lid.
        ///
        /// Mesh particles rather than billboards, because everything else here is faceted and a sprite
        /// would be the one flat thing in the room. Simulated in the box's own space so that carrying it
        /// does not leave a comet's tail behind the player.
        /// </summary>
        private static void BuildConfetti(Transform root, VisualTheme theme, Vector3 size)
        {
            var host = new GameObject("Confetti");
            host.transform.SetParent(root, false);
            host.transform.localPosition = new Vector3(0f, size.y * 0.55f, 0f);

            var particles = host.AddComponent<ParticleSystem>();

            // Emission has to be switched off before anything else is touched: a system configured while
            // it is already running spits a burst of default white spheres on the first frame.
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = false;
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = particles.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = 1.5f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x * 0.035f, size.x * 0.07f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.045f;
            main.maxParticles = 24;
            main.startColor = new ParticleSystem.MinMaxGradient(theme.giftRibbon, theme.giftDot);

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(size.x * 0.7f, 0.02f, size.z * 0.7f);

            ParticleSystem.RotationOverLifetimeModule spin = particles.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-1.6f, 1.6f);

            // Fading out at the top rather than vanishing, or the drift ends in a row of popping cubes.
            ParticleSystem.ColorOverLifetimeModule fade = particles.colorOverLifetime;
            fade.enabled = true;
            fade.color = new ParticleSystem.MinMaxGradient(new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                alphaKeys = new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.25f),
                    new GradientAlphaKey(0f, 1f)
                }
            });

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = MeshKit.Box(Vector3.one, 0.12f);
            renderer.sharedMaterial = MaterialKit.Emissive(theme.giftRibbon);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            emission.enabled = true;
            emission.rateOverTime = 7f;
            particles.Play();
        }
    }
}
