using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The hand tools, built from the same primitives as the rest of the depot.
    ///
    /// Each one is modelled standing upright on its own origin, so the bracket it hangs in and the
    /// hand that holds it are both just a transform to parent it under.
    /// </summary>
    public static class ToolKit
    {
        /// <summary>
        /// The stamp: a triggerless applicator, the print pad at the muzzle, and the drum of drawings in a
        /// housing at the rear where a hammer would be, showing one drawing through one window.
        ///
        /// The drum is a real wheel with the drawings on its faces, not a menu - §02.1 wants the
        /// current symbol readable on the device itself, with no screen anywhere. Returned separately
        /// so the thing that scrolls it can turn it. Only the face in the window is visible: an open drum
        /// showed the slot opposite the selected one as well, which read as two drawings at once.
        /// </summary>
        public static Transform Stamp(Transform parent, VisualTheme theme, Color ink, int slots, out Transform drum)
        {
            var root = new GameObject("Stamp").transform;
            root.SetParent(parent, false);

            Material shell = MaterialKit.Matte(theme.metalDark);
            Material grip = MaterialKit.Matte(theme.rubber);
            Material pad = MaterialKit.Matte(ink);

            PartKit.Box(root, "Slide", new Vector3(0f, 0.14f, 0.035f), new Vector3(0.085f, 0.06f, 0.23f), shell, 0.012f);
            PartKit.Box(root, "Grip", new Vector3(0f, 0.035f, -0.035f), new Vector3(0.06f, 0.15f, 0.065f), grip, 0.01f)
                .transform.localRotation = Quaternion.Euler(-17f, 0f, 0f);
            PartKit.Box(root, "Muzzle", new Vector3(0f, 0.14f, 0.16f), new Vector3(0.07f, 0.055f, 0.04f), shell);
            PartKit.Box(root, "PrintPad", new Vector3(0f, 0.14f, 0.183f), new Vector3(0.062f, 0.048f, 0.008f), pad);

            // The drum: one flat face per slot around an axle running across the tool. A roll of the mouse
            // brings the next drawing round into the window, whose direction is StampWindowNormal.
            drum = new GameObject("Drum").transform;
            drum.SetParent(root, false);
            drum.localPosition = StampDrumCentre;
            drum.localRotation = Quaternion.Euler(StampDrumRestAngle, 0f, 0f);

            BuildDrumHousing(root, shell);

            slots = Mathf.Max(1, slots);
            float radius = 0.05f;
            PartKit.Cylinder(drum, "Core", Vector3.zero, radius * 0.55f, 0.07f, shell, 8)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            for (int i = 0; i < slots; i++)
            {
                float angle = 360f / slots * i;
                Quaternion facing = Quaternion.Euler(angle, 0f, 0f);
                Vector3 outward = facing * Vector3.up;
                Vector3 imageUp = facing * Vector3.forward;

                Material face = StampSlots.MaterialOf(i, StampSlots.LatestRevision(i));
                GameObject plate = PartKit.Place(drum, $"Slot_{i}", outward * (radius + 0.002f),
                    MeshKit.Decal(), face != null ? face : pad);

                plate.transform.localRotation = Quaternion.LookRotation(outward, imageUp);
                plate.transform.localScale = new Vector3(0.075f, 0.075f, 1f);

                // A backing plate behind each drawing, or the drum would be a ring of floating symbols.
                PartKit.Box(drum, $"Face_{i}", outward * radius * 0.86f,
                    new Vector3(0.078f, 0.078f, 0.005f), shell)
                    .transform.localRotation = Quaternion.LookRotation(outward, imageUp);
            }

            var probe = root.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(0f, 0.105f, 0.035f);
            probe.size = new Vector3(0.12f, 0.28f, 0.32f);

            return root;
        }

        /// <summary>
        /// A closed box around the drum, square to the window, open only in the window itself: four bars
        /// framing it on the front and full walls everywhere else.
        /// </summary>
        private static void BuildDrumHousing(Transform root, Material shell)
        {
            var housing = new GameObject("DrumHousing").transform;
            housing.SetParent(root, false);
            housing.localPosition = StampDrumCentre;

            // Local +Z is the window's outward normal, local +Y the drawing's up.
            housing.localRotation = Quaternion.LookRotation(StampWindowNormal, StampWindowUp);

            const float inner = 0.068f;
            const float wall = 0.006f;
            const float outer = inner + wall;
            const float window = 0.064f;
            float bar = outer - window * 0.5f;

            PartKit.Box(housing, "Back", new Vector3(0f, 0f, -inner - wall * 0.5f),
                new Vector3(outer * 2f, outer * 2f, wall), shell);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(housing, "Side", new Vector3(s * (inner + wall * 0.5f), 0f, 0f),
                    new Vector3(wall, outer * 2f, inner * 2f), shell);
                PartKit.Box(housing, "Cap", new Vector3(0f, s * (inner + wall * 0.5f), 0f),
                    new Vector3(inner * 2f, wall, inner * 2f), shell);

                // The window's frame: bars above and below, then left and right between them.
                PartKit.Box(housing, "Frame", new Vector3(0f, s * (window * 0.5f + bar * 0.5f), inner + wall * 0.5f),
                    new Vector3(outer * 2f, bar, wall), shell);
                PartKit.Box(housing, "Frame", new Vector3(s * (window * 0.5f + bar * 0.5f), 0f, inner + wall * 0.5f),
                    new Vector3(bar, window, wall), shell);
            }
        }

        /// <summary>
        /// Rest angle of the drum about its axle, chosen so slot 0's face (drum +Y) points along
        /// <see cref="StampWindowNormal"/>: rotating +Y by -60° about X gives (0, 0.5, -0.866). Anything that
        /// shows a slot turns the drum to this minus the slot's own angle.
        /// </summary>
        public const float StampDrumRestAngle = -60f;

        /// <summary>Where the drum's axle runs, in the stamp's own frame: the rear top, where a hammer would be.</summary>
        public static readonly Vector3 StampDrumCentre = new Vector3(0f, 0.195f, -0.105f);

        /// <summary>
        /// The window's outward direction in the stamp's frame: back toward the holder's wrist and 30° up.
        /// Whatever presents the stamp to a camera aims this at the eye.
        /// </summary>
        public static readonly Vector3 StampWindowNormal = new Vector3(0f, 0.5f, -0.8660254f);

        /// <summary>The drawing's up as seen through the window, in the stamp's frame (drum +Z at rest).</summary>
        public static readonly Vector3 StampWindowUp = new Vector3(0f, 0.8660254f, 0.5f);

        /// <summary>Tip to rubber, in metres. The editor stands the pencil half of this above the paper.</summary>
        public const float PencilLength = 0.14f;

        /// <summary>
        /// The editor's pencil (§02.1 «Рисование»). Its origin is its middle, with the point down at -Y and the
        /// rubber up at +Y, so turning it over is a half turn about its own middle and the end that touches
        /// the paper is always <see cref="PencilLength"/> / 2 below that origin, whichever way up it is.
        /// </summary>
        public static Transform Pencil(Transform parent, VisualTheme theme, Color graphite)
        {
            var root = new GameObject("Pencil").transform;
            root.SetParent(parent, false);

            PartKit.Frustum(root, "Tip", new Vector3(0f, -0.06f, 0f), 0.0012f, 0.006f, 0.02f,
                MaterialKit.Matte(graphite), 6);
            PartKit.Cylinder(root, "Body", new Vector3(0f, -0.0025f, 0f), 0.006f, 0.095f,
                MaterialKit.Matte(theme.paintYellow), 6);
            PartKit.Cylinder(root, "Ferrule", new Vector3(0f, 0.051f, 0f), 0.0066f, 0.012f,
                MaterialKit.Matte(theme.metal), 6);
            PartKit.Cylinder(root, "Rubber", new Vector3(0f, 0.0635f, 0f), 0.0065f, 0.013f,
                MaterialKit.Matte(theme.paintRed), 6);

            return root;
        }

        /// <summary>
        /// The pallet jack (§10.2), built around the point it turns on: the origin is where the caster under
        /// the handle base meets the floor, and the forks run along +Z from there. Three parts move - the
        /// steering part (caster, tiller, handle, the lever and the two arrows on it) turns about the origin,
        /// the lift part (carriage and forks) rises, and the lever kicks - and they are handed back for the
        /// jack to drive. Look only: whoever builds this adds its colliders.
        /// </summary>
        public static JackParts Jack(
            Transform parent, VisualTheme theme, float forkStart, float forkLength, float wheelbase,
            float handleReach, float handleHeight)
        {
            var parts = new JackParts();
            var root = new GameObject("Jack").transform;
            root.SetParent(parent, false);
            parts.Root = root;

            Material paint = MaterialKit.Matte(theme.paintRed);
            Material steel = MaterialKit.Matte(theme.metal);
            Material rubber = MaterialKit.Matte(theme.rubber);
            Material panel = MaterialKit.Matte(theme.metalDark);

            // The rollers stay on the floor whatever the forks do: they are the fixed axle.
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Cylinder(root, "Roller", new Vector3(s * 0.27f, 0.035f, wheelbase), 0.035f, 0.08f, rubber, 8)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }

            // The lift part: carriage and forks, raised by the pumps.
            parts.Lift = new GameObject("Lift").transform;
            parts.Lift.SetParent(root, false);
            PartKit.Box(parts.Lift, "Carriage", new Vector3(0f, 0.22f, forkStart * 0.6f),
                new Vector3(0.62f, 0.32f, forkStart * 0.7f), paint, 0.015f);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(parts.Lift, "Fork", new Vector3(s * 0.27f, 0.05f, forkStart + forkLength * 0.5f),
                    new Vector3(0.16f, 0.07f, forkLength), paint, 0.01f);
            }

            parts.Seat = new GameObject("Seat").transform;
            parts.Seat.SetParent(parts.Lift, false);

            // The steering part, turning about the caster.
            parts.Steer = new GameObject("Steer").transform;
            parts.Steer.SetParent(root, false);

            parts.Caster = PartKit.Cylinder(parts.Steer, "Caster", new Vector3(0f, 0.08f, 0f), 0.08f, 0.07f, rubber, 10).transform;
            parts.Caster.localRotation = Quaternion.Euler(0f, 0f, 90f);
            PartKit.Box(parts.Steer, "Yoke", new Vector3(0f, 0.18f, 0f), new Vector3(0.13f, 0.1f, 0.1f), steel);
            PartKit.Cylinder(parts.Steer, "Pump", new Vector3(0f, 0.36f, 0.02f), 0.055f, 0.28f, paint, 10);

            // The tiller leans back from the pump to the grip at the height of the hands.
            var from = new Vector3(0f, 0.48f, 0f);
            var to = new Vector3(0f, handleHeight, -handleReach);
            Vector3 along = to - from;
            GameObject tiller = PartKit.Cylinder(parts.Steer, "Tiller", (from + to) * 0.5f, 0.022f, along.magnitude, steel, 6);
            tiller.transform.localRotation = Quaternion.FromToRotation(Vector3.up, along.normalized);
            PartKit.Box(parts.Steer, "Grip", to, new Vector3(0.42f, 0.045f, 0.045f), rubber, 0.01f);

            // The head of the handle, between the hands: the two arrows on a dark plate, facing the driver
            // looking down at them (§10.2 «Рычаг и стрелки на рукояти»).
            Vector3 head = to + new Vector3(0f, 0.035f, 0.035f);
            PartKit.Box(parts.Steer, "Plate", head, new Vector3(0.17f, 0.018f, 0.1f), panel, 0.006f);

            Material outline = MaterialKit.Emissive(theme.label);
            Material fill = MaterialKit.Emissive(theme.paintGreen);
            Arrow(parts.Steer, "Arrow_Up", head + new Vector3(-0.042f, 0.012f, 0f), true, outline, fill,
                out parts.UpOutline, out parts.UpFill);
            Arrow(parts.Steer, "Arrow_Down", head + new Vector3(0.042f, 0.012f, 0f), false, outline, fill,
                out parts.DownOutline, out parts.DownFill);

            // The lever beside the right hand, on a pivot of its own so it can kick and be held down.
            parts.Lever = new GameObject("Lever").transform;
            parts.Lever.SetParent(parts.Steer, false);
            parts.Lever.localPosition = to + new Vector3(0.12f, 0.02f, 0.02f);
            PartKit.Box(parts.Lever, "Rod", new Vector3(0f, 0.02f, -0.05f), new Vector3(0.014f, 0.014f, 0.11f), steel);
            PartKit.Box(parts.Lever, "Knob", new Vector3(0f, 0.03f, -0.105f), new Vector3(0.03f, 0.024f, 0.024f), panel, 0.006f);

            return parts;
        }

        /// <summary>
        /// One arrow, lying on the plate and pointing along it: a shaft and a three-sided head, drawn twice -
        /// a larger copy underneath as the outline, so the arrow reads even when its fill is dark.
        /// </summary>
        private static void Arrow(
            Transform parent, string name, Vector3 at, bool forward, Material outlineMaterial, Material fillMaterial,
            out Renderer[] outline, out Renderer[] fill)
        {
            var arrow = new GameObject(name).transform;
            arrow.SetParent(parent, false);
            arrow.localPosition = at;
            arrow.localRotation = Quaternion.Euler(0f, forward ? 0f : 180f, 0f);

            outline = ArrowShape(arrow, "Outline", 1.35f, -0.004f, outlineMaterial);
            fill = ArrowShape(arrow, "Fill", 1f, 0f, fillMaterial);
        }

        private static Renderer[] ArrowShape(Transform arrow, string name, float scale, float lift, Material material)
        {
            const float size = 0.05f;
            GameObject shaft = PartKit.Box(arrow, $"{name}_Shaft", new Vector3(0f, lift, -size * 0.3f * scale),
                new Vector3(size * 0.22f * scale, 0.006f, size * 0.55f * scale), material);
            GameObject tip = PartKit.Frustum(arrow, $"{name}_Head", new Vector3(0f, lift, size * 0.12f * scale),
                size * 0.42f * scale, 0f, size * 0.4f * scale, material, 3);
            tip.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tip.transform.localScale = new Vector3(1f, 1f, 0.25f);

            return new[] { shaft.GetComponent<Renderer>(), tip.GetComponent<Renderer>() };
        }

        /// <summary>
        /// A heap of cut film: a few crumpled translucent lumps, seeded so no two heaps are the same
        /// heap. Low and wide, the way plastic lies once it has been pulled off something.
        /// </summary>
        public static Transform FilmHeap(Transform parent, VisualTheme theme, Color filmColor, int seed)
        {
            var root = new GameObject("FilmHeap").transform;
            root.SetParent(parent, false);

            Material film = MaterialKit.Translucent(filmColor);
            var rng = new System.Random(seed * 131 + 7);

            for (int i = 0; i < 7; i++)
            {
                float x = (float)(rng.NextDouble() - 0.5) * 0.7f;
                float z = (float)(rng.NextDouble() - 0.5) * 0.6f;
                float size = 0.16f + (float)rng.NextDouble() * 0.16f;
                GameObject lump = PartKit.Box(root, "Lump", new Vector3(x, size * 0.4f, z),
                    new Vector3(size * 1.3f, size * 0.7f, size), film, size * 0.2f);
                lump.transform.localRotation = Quaternion.Euler(
                    (float)rng.NextDouble() * 30f - 15f,
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 30f - 15f);
            }

            // Solid but low: a pallet cannot be set down on it, a person steps over it.
            var probe = root.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(0f, 0.11f, 0f);
            probe.size = new Vector3(0.95f, 0.22f, 0.85f);

            return root;
        }

        /// <summary>A box knife: a handle with a stub of blade out of it.</summary>
        public static Transform Knife(Transform parent, VisualTheme theme)
        {
            var root = new GameObject("Knife").transform;
            root.SetParent(parent, false);

            PartKit.Box(root, "Handle", new Vector3(0f, 0.015f, 0f), new Vector3(0.03f, 0.03f, 0.14f),
                MaterialKit.Matte(theme.paintYellow), 0.006f);
            PartKit.Box(root, "Blade", new Vector3(0f, 0.018f, 0.1f), new Vector3(0.004f, 0.02f, 0.06f),
                MaterialKit.Matte(theme.metal));

            var probe = root.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(0f, 0.03f, 0.03f);
            probe.size = new Vector3(0.12f, 0.1f, 0.24f);

            return root;
        }

        /// <summary>The solvent rag: a folded cloth and the little bottle it is damp with.</summary>
        public static Transform Rag(Transform parent, VisualTheme theme)
        {
            var root = new GameObject("Rag").transform;
            root.SetParent(parent, false);

            Material cloth = MaterialKit.Matte(theme.glass * 0.9f);
            Material bottle = MaterialKit.Matte(theme.paintGreen);

            PartKit.Box(root, "Cloth", new Vector3(0f, 0.025f, 0f), new Vector3(0.14f, 0.05f, 0.12f), cloth, 0.02f);
            PartKit.Box(root, "Fold", new Vector3(0.02f, 0.055f, -0.01f), new Vector3(0.1f, 0.03f, 0.09f), cloth, 0.015f);
            PartKit.Cylinder(root, "Bottle", new Vector3(-0.08f, 0.05f, 0.02f), 0.025f, 0.1f, bottle, 6);

            var probe = root.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(-0.02f, 0.05f, 0f);
            probe.size = new Vector3(0.24f, 0.14f, 0.16f);

            return root;
        }

        /// <summary>A mop: a pole, a collar, and a flat grey head. `length` is the pole.</summary>
        public static Transform Mop(Transform parent, VisualTheme theme, float length)
        {
            var root = new GameObject("Mop").transform;
            root.SetParent(parent, false);

            Material pole = MaterialKit.Matte(theme.wood);
            Material metal = MaterialKit.Matte(theme.metal);
            Material head = MaterialKit.Matte(theme.glass * 0.8f);

            PartKit.Cylinder(root, "Pole", new Vector3(0f, length * 0.5f, 0f), 0.022f, length, pole, 6);
            PartKit.Cylinder(root, "Grip", new Vector3(0f, length * 0.9f, 0f), 0.028f, 0.16f, metal, 6);
            PartKit.Cylinder(root, "Collar", new Vector3(0f, 0.1f, 0f), 0.03f, 0.08f, metal, 6);

            // The head: a flat plate with the strands roughed in as a few thin slabs under it, which
            // is enough to read as a mop from the other side of the hall.
            PartKit.Box(root, "Head", new Vector3(0f, 0.045f, 0f), new Vector3(0.3f, 0.05f, 0.11f), metal);
            for (int i = 0; i < 5; i++)
            {
                float x = -0.11f + i * 0.055f;
                PartKit.Box(root, "Strand", new Vector3(x, 0.012f, 0f),
                    new Vector3(0.04f, 0.045f, 0.1f), head);
            }

            // One collider for the whole thing, so it is easy to aim at hanging on a wall.
            var probe = root.gameObject.AddComponent<CapsuleCollider>();
            probe.direction = 1;
            probe.height = length;
            probe.radius = 0.09f;
            probe.center = new Vector3(0f, length * 0.5f, 0f);

            return root;
        }
    }

    /// <summary>The moving parts of a built jack, for the thing that drives it.</summary>
    public struct JackParts
    {
        public Transform Root;

        /// <summary>Turns about the origin: caster, tiller, handle, lever, arrows.</summary>
        public Transform Steer;

        /// <summary>Rises with the pumps: carriage and forks.</summary>
        public Transform Lift;

        /// <summary>On the lift, at the carriage: where a load is parented.</summary>
        public Transform Seat;

        public Transform Lever;
        public Transform Caster;
        public Renderer[] UpFill;
        public Renderer[] UpOutline;
        public Renderer[] DownFill;
        public Renderer[] DownOutline;
    }
}
