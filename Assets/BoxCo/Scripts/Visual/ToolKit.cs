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
        /// The stamp: an applicator body with a vertical drum of the player's own drawings in it.
        ///
        /// The drum is a real wheel with the drawings on its faces, not a menu - §02.1 wants the
        /// current symbol readable on the device itself, with no screen anywhere. Returned separately
        /// so the thing that scrolls it can turn it.
        /// </summary>
        public static Transform Stamp(Transform parent, VisualTheme theme, Color ink, int slots, out Transform drum)
        {
            var root = new GameObject("Stamp").transform;
            root.SetParent(parent, false);

            Material shell = MaterialKit.Matte(theme.metalDark);
            Material grip = MaterialKit.Matte(theme.rubber);
            Material pad = MaterialKit.Matte(ink);

            // A body the size of a price gun, held with the pad pointing away from the wrist.
            PartKit.Box(root, "Body", new Vector3(0f, 0.09f, 0f), new Vector3(0.09f, 0.14f, 0.13f), shell, 0.012f);
            PartKit.Box(root, "Grip", new Vector3(0f, 0.02f, -0.02f), new Vector3(0.05f, 0.06f, 0.07f), grip, 0.01f);
            PartKit.Box(root, "Pad", new Vector3(0f, 0.17f, 0f), new Vector3(0.07f, 0.02f, 0.07f), pad);

            // The drum: one flat face per slot around an axle running across the tool, so a roll of the
            // mouse brings the next drawing round to the top.
            drum = new GameObject("Drum").transform;
            drum.SetParent(root, false);
            drum.localPosition = new Vector3(0f, 0.095f, 0.085f);

            slots = Mathf.Max(1, slots);
            float radius = 0.055f;
            PartKit.Cylinder(drum, "Core", Vector3.zero, radius * 0.55f, 0.07f, shell, 8)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            for (int i = 0; i < slots; i++)
            {
                float angle = 360f / slots * i;
                Vector3 outward = Quaternion.Euler(angle, 0f, 0f) * Vector3.up;

                Material face = StampSlots.MaterialOf(i, StampSlots.LatestRevision(i));
                GameObject plate = PartKit.Place(drum, $"Slot_{i}", outward * (radius + 0.002f),
                    MeshKit.Decal(), face != null ? face : pad);

                plate.transform.localRotation = Quaternion.LookRotation(outward, Vector3.right);
                plate.transform.localScale = new Vector3(0.06f, 0.06f, 1f);

                // A backing plate behind each drawing, or the drum would be a ring of floating symbols.
                PartKit.Box(drum, $"Face_{i}", outward * radius * 0.86f,
                    new Vector3(0.062f, 0.022f, 0.062f), shell)
                    .transform.localRotation = Quaternion.LookRotation(outward, Vector3.right);
            }

            var probe = root.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(0f, 0.1f, 0.02f);
            probe.size = new Vector3(0.16f, 0.22f, 0.24f);

            return root;
        }

        /// <summary>
        /// The pallet jack: two forks on wheels and a tiller. Modelled with the forks along +Z, so a
        /// pallet on it sits at the fork offset straight ahead of whoever is pushing.
        /// </summary>
        public static Transform Jack(Transform parent, VisualTheme theme)
        {
            var root = new GameObject("Jack").transform;
            root.SetParent(parent, false);

            Material paint = MaterialKit.Matte(theme.paintRed);
            Material steel = MaterialKit.Matte(theme.metal);
            Material rubber = MaterialKit.Matte(theme.rubber);

            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(root, "Fork", new Vector3(s * 0.27f, 0.055f, 0.85f), new Vector3(0.16f, 0.06f, 1.2f), paint, 0.01f);
                PartKit.Cylinder(root, "Wheel", new Vector3(s * 0.27f, 0.045f, 1.35f), 0.045f, 0.1f, rubber, 8)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }

            PartKit.Box(root, "Carriage", new Vector3(0f, 0.16f, 0.22f), new Vector3(0.7f, 0.3f, 0.2f), paint, 0.015f);
            PartKit.Cylinder(root, "Wheel_Rear", new Vector3(0f, 0.09f, 0.1f), 0.09f, 0.16f, rubber, 8)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            GameObject tiller = PartKit.Cylinder(root, "Tiller", new Vector3(0f, 0.7f, -0.12f), 0.025f, 1.05f, steel, 6);
            tiller.transform.localRotation = Quaternion.Euler(-28f, 0f, 0f);
            PartKit.Box(root, "Handle", new Vector3(0f, 1.15f, -0.38f), new Vector3(0.42f, 0.05f, 0.05f), rubber, 0.01f);

            var probe = root.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(0f, 0.4f, 0.5f);
            probe.size = new Vector3(0.9f, 0.9f, 1.9f);

            return root;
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
}
