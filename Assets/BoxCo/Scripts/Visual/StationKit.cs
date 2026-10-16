using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The faces of the two instruments that read a parcel: the scanner's screen symbols and the
    /// scales' dial.
    ///
    /// The symbols are built out of the same little boxes as everything else rather than drawn as
    /// sprites, because they are objects in the room - lit by the depot's lamps, seen at an angle,
    /// read from a metre away - and a flat sprite among faceted meshes is the one thing that looks
    /// pasted on. They are also the only place in the game that says "cold" or "fragile" at all.
    /// </summary>
    public static class StationKit
    {
        public static Renderer NamePlate(Transform panel, Material backing)
        {
            var readout = new GameObject("NameReadout").transform;
            readout.SetParent(panel, false);
            readout.localPosition = new Vector3(0f, -0.105f, 0f);
            PartKit.Box(readout, "NameBacking", new Vector3(0f, 0f, 0.016f),
                new Vector3(0.49f, 0.11f, 0.006f), backing);
            GameObject plate = PartKit.Place(readout, "RecipientName",
                new Vector3(0f, 0f, 0.024f), MeshKit.Decal(), backing);
            plate.transform.localScale = new Vector3(0.48f, 0.09f, 1f);
            return plate.GetComponent<Renderer>();
        }

        /// <summary>
        /// A six-armed snowflake, flat in XY, `size` across. Cold.
        /// </summary>
        public static Transform Snowflake(Transform parent, Material material, float size)
        {
            var root = new GameObject("Snowflake").transform;
            root.SetParent(parent, false);

            float arm = size * 0.5f;
            float thick = size * 0.09f;

            for (int i = 0; i < 3; i++)
            {
                GameObject spoke = PartKit.Box(root, "Arm", Vector3.zero,
                    new Vector3(size, thick, thick * 0.6f), material);
                spoke.transform.localRotation = Quaternion.Euler(0f, 0f, i * 60f);
            }

            // The little forks at the ends are what stop it reading as an asterisk.
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f;
                Vector3 outward = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                foreach (int s in new[] { -1, 1 })
                {
                    GameObject fork = PartKit.Box(root, "Fork", outward * (arm * 0.62f),
                        new Vector3(size * 0.22f, thick * 0.8f, thick * 0.6f), material);
                    fork.transform.localRotation = Quaternion.Euler(0f, 0f, angle + s * 45f);
                }
            }

            return root;
        }

        /// <summary>
        /// The stemmed glass every carrier prints on a fragile box, flat in XY, `size` tall.
        /// </summary>
        public static Transform Glass(Transform parent, Material material, float size)
        {
            var root = new GameObject("Glass").transform;
            root.SetParent(parent, false);

            float thick = size * 0.07f;
            float bowl = size * 0.34f;

            // Bowl: a cup narrowing downwards, drawn as two slanted sides and a base.
            foreach (int s in new[] { -1, 1 })
            {
                GameObject side = PartKit.Box(root, "Bowl", new Vector3(s * bowl * 0.42f, size * 0.24f, 0f),
                    new Vector3(thick, size * 0.42f, thick * 0.6f), material);
                side.transform.localRotation = Quaternion.Euler(0f, 0f, s * 14f);
            }

            PartKit.Box(root, "Rim", new Vector3(0f, size * 0.45f, 0f),
                new Vector3(bowl * 1.05f, thick, thick * 0.6f), material);

            PartKit.Box(root, "Stem", new Vector3(0f, -size * 0.1f, 0f),
                new Vector3(thick, size * 0.32f, thick * 0.6f), material);

            PartKit.Box(root, "Foot", new Vector3(0f, -size * 0.3f, 0f),
                new Vector3(bowl * 0.95f, thick, thick * 0.6f), material);

            // The crack: what makes it "fragile" rather than "drinks".
            GameObject crack = PartKit.Box(root, "Crack", new Vector3(bowl * 0.1f, size * 0.26f, thick * 0.4f),
                new Vector3(thick * 0.8f, size * 0.3f, thick * 0.4f), material);
            crack.transform.localRotation = Quaternion.Euler(0f, 0f, 28f);

            return root;
        }

        /// <summary>
        /// A dial face: a disc, a white sector and a red one, and the ticks between them. Returns the
        /// needle's pivot, which the caller turns - zero degrees is the left end of the sweep.
        /// </summary>
        public static Transform Dial(
            Transform parent, float radius, Material faceM, Material whiteM, Material redM, Material needleM)
        {
            var root = new GameObject("Dial").transform;
            root.SetParent(parent, false);

            GameObject face = PartKit.Cylinder(root, "Face", Vector3.zero, radius, 0.02f, faceM, 16);
            face.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // The two zones as arcs of short ticks, so the reading is a position rather than a number.
            for (int i = 0; i <= 20; i++)
            {
                float t = i / 20f;
                float angle = Mathf.Lerp(200f, -20f, t);
                Vector3 outward = Quaternion.Euler(0f, 0f, angle) * Vector3.right;

                bool red = t > 0.65f;
                float length = i % 5 == 0 ? radius * 0.2f : radius * 0.12f;
                GameObject tick = PartKit.Box(root, red ? "Tick_Red" : "Tick_White",
                    outward * (radius * 0.82f) + Vector3.back * 0.013f,
                    new Vector3(length, radius * 0.06f, 0.008f), red ? redM : whiteM);
                tick.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            var pivot = new GameObject("Needle").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = Vector3.back * 0.02f;

            PartKit.Box(pivot, "Pointer", new Vector3(radius * 0.36f, 0f, 0f),
                new Vector3(radius * 0.78f, radius * 0.07f, 0.01f), needleM);

            PartKit.Cylinder(root, "Cap", Vector3.back * 0.026f, radius * 0.1f, 0.012f, needleM, 8)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            return pivot;
        }
    }
}
