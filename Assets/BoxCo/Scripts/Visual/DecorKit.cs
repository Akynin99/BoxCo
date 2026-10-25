using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The furniture of the prototype scene that does nothing but be there: the staff room's sofa, tables,
    /// chair, plant and coffee corner; the client zone's waiting chairs, cooler, cash register and bin; the
    /// laptop, the tool panel, the mop bucket and the skip outside.
    ///
    /// Pure look, like every kit here: no colliders and no state. Whatever a player must not walk through
    /// is made solid by the builder that places it, which also knows where it stands. Every piece stands on
    /// its own origin on the floor and faces its local +Z.
    ///
    /// Each piece is replaceable by an authored model under its own name (`ModelSwap`, Docs/MODELS.md): what
    /// is built here stays as the fallback and as the size the model is fitted to.
    /// </summary>
    public static class DecorKit
    {
        /// <summary>Depth of the sofa's seat and back, and the length of its two arms, in metres.</summary>
        public const float SofaDepth = 0.9f;

        public const float SofaLongArm = 4.2f;
        public const float SofaShortArm = 2.4f;

        public static readonly Vector3 CoffeeTableSize = new Vector3(1f, 0.42f, 0.6f);
        public static readonly Vector3 CoffeeCornerSize = new Vector3(1.8f, 0.86f, 0.55f);
        public static readonly Vector3 CoolerSize = new Vector3(0.36f, 1.35f, 0.36f);

        /// <summary>Height of a waiting chair's seat, where a sitting client's hips go.</summary>
        public const float ChairSeatHeight = 0.45f;

        /// <summary>
        /// An L-shaped sofa whose corner seat is on the origin. The long arm runs along +Z with its back
        /// on the +X side, the short arm along -X with its back on the -Z side - so at yaw 0 it fits a
        /// south-east corner, facing into the room.
        /// </summary>
        public static Transform CornerSofa(Transform parent, VisualTheme theme, Vector3 at, float yaw)
        {
            Transform root = Piece(parent, "CornerSofa", at, yaw);
            Material fabric = MaterialKit.Matte(theme.paintBlue * 0.85f);
            Material cushion = MaterialKit.Matte(theme.paintBlue);
            Material feet = MaterialKit.Matte(theme.metalDark);

            const float seat = 0.42f;
            const float back = 0.82f;
            const float backDepth = 0.22f;
            float half = SofaDepth * 0.5f;

            // The long arm: corner seat included, so the two arms overlap in the corner square.
            float longCentre = -half + SofaLongArm * 0.5f;
            PartKit.Box(root, "Base_Long", new Vector3(0f, seat * 0.5f, longCentre),
                new Vector3(SofaDepth, seat, SofaLongArm), fabric, theme.bevelSmall);
            PartKit.Box(root, "Back_Long", new Vector3(half - backDepth * 0.5f, back * 0.5f, longCentre),
                new Vector3(backDepth, back, SofaLongArm), fabric, theme.bevelSmall);

            float shortCentre = half - SofaShortArm * 0.5f;
            PartKit.Box(root, "Base_Short", new Vector3(shortCentre, seat * 0.5f, 0f),
                new Vector3(SofaShortArm, seat, SofaDepth), fabric, theme.bevelSmall);
            PartKit.Box(root, "Back_Short", new Vector3(shortCentre, back * 0.5f, -half + backDepth * 0.5f),
                new Vector3(SofaShortArm, back, backDepth), fabric, theme.bevelSmall);

            // Arm rests at the two free ends.
            PartKit.Box(root, "Arm_Long", new Vector3(0f, 0.55f, -half + SofaLongArm - 0.1f),
                new Vector3(SofaDepth, 0.26f, 0.2f), fabric, theme.bevelSmall);
            PartKit.Box(root, "Arm_Short", new Vector3(half - SofaShortArm + 0.1f, 0.55f, 0f),
                new Vector3(0.2f, 0.26f, SofaDepth), fabric, theme.bevelSmall);

            // Seat cushions, a shade lighter, so it reads as upholstery rather than a block.
            for (int i = 0; i < 3; i++)
            {
                PartKit.Box(root, "Cushion", new Vector3(-0.05f, seat + 0.05f, 0.75f + i * 1.05f),
                    new Vector3(SofaDepth - backDepth - 0.06f, 0.1f, 0.98f), cushion, theme.bevelSmall);
            }

            PartKit.Box(root, "Cushion", new Vector3(-1.0f, seat + 0.05f, 0.05f),
                new Vector3(1.2f, 0.1f, SofaDepth - backDepth - 0.06f), cushion, theme.bevelSmall);

            PartKit.Box(root, "Foot", new Vector3(0f, 0.03f, -half + SofaLongArm - 0.2f),
                new Vector3(0.6f, 0.06f, 0.06f), feet);
            PartKit.Box(root, "Foot", new Vector3(half - SofaShortArm + 0.2f, 0.03f, 0f),
                new Vector3(0.06f, 0.06f, 0.6f), feet);
            return ModelSwap.Dress(root);
        }

        /// <summary>A low wooden table in front of the sofa, with a magazine on it.</summary>
        public static Transform CoffeeTable(Transform parent, VisualTheme theme, Vector3 at, float yaw)
        {
            Transform root = Piece(parent, "CoffeeTable", at, yaw);
            Vector3 size = CoffeeTableSize;
            Material wood = MaterialKit.Matte(theme.wood);

            PartKit.Box(root, "Top", new Vector3(0f, size.y - 0.025f, 0f), new Vector3(size.x, 0.05f, size.z),
                wood, 0.01f);
            Legs(root, size, MaterialKit.Matte(theme.wood * 0.8f));

            PartKit.Box(root, "Magazine", new Vector3(0.2f, size.y + 0.006f, 0.05f),
                new Vector3(0.22f, 0.01f, 0.3f), MaterialKit.Matte(theme.paintRed)).transform.localRotation =
                Quaternion.Euler(0f, 12f, 0f);
            return ModelSwap.Dress(root);
        }

        /// <summary>A swivel office chair: a star foot, a gas column, a seat and a back on the -Z side.</summary>
        public static Transform OfficeChair(Transform parent, VisualTheme theme, Vector3 at, float yaw)
        {
            Transform root = Piece(parent, "OfficeChair", at, yaw);
            Material dark = MaterialKit.Matte(theme.rubber);
            Material metal = MaterialKit.Matte(theme.metal);

            for (int i = 0; i < 5; i++)
            {
                GameObject leg = PartKit.Box(root, "Leg", new Vector3(0f, 0.05f, 0f),
                    new Vector3(0.05f, 0.04f, 0.6f), metal);
                leg.transform.localRotation = Quaternion.Euler(0f, i * 72f, 0f);
            }

            PartKit.Cylinder(root, "Column", new Vector3(0f, 0.25f, 0f), 0.03f, 0.36f, metal, 8);
            PartKit.Box(root, "Seat", new Vector3(0f, 0.46f, 0f), new Vector3(0.48f, 0.08f, 0.46f), dark, 0.03f);
            PartKit.Box(root, "Back", new Vector3(0f, 0.78f, -0.22f), new Vector3(0.44f, 0.52f, 0.06f), dark, 0.03f);
            return ModelSwap.Dress(root);
        }

        /// <summary>A floor plant: a pot and a loose crown of leaves.</summary>
        public static Transform Plant(Transform parent, VisualTheme theme, Vector3 at)
        {
            Transform root = Piece(parent, "Plant", at, 0f);
            PartKit.Frustum(root, "Pot", new Vector3(0f, 0.2f, 0f), 0.16f, 0.2f, 0.4f,
                MaterialKit.Matte(theme.paintRed * 0.8f), 10);

            Color green = VisualTheme.Pick(theme.foliage, 7, theme.grass);
            Material leaves = MaterialKit.Matte(green);
            PartKit.Cylinder(root, "Stem", new Vector3(0f, 0.6f, 0f), 0.02f, 0.5f, MaterialKit.Matte(theme.trunk), 6);
            PartKit.Sphere(root, "Crown", new Vector3(0f, 0.95f, 0f), 0.3f, leaves);
            PartKit.Sphere(root, "Crown", new Vector3(0.14f, 0.78f, 0.08f), 0.2f, MaterialKit.Matte(green * 0.9f));
            PartKit.Sphere(root, "Crown", new Vector3(-0.12f, 0.8f, -0.1f), 0.22f, leaves);
            return ModelSwap.Dress(root);
        }

        /// <summary>
        /// The coffee corner: a cabinet with a coffee machine, a few mugs and a bowl of fruit on it.
        /// Its back is on the -Z side, against a wall.
        /// </summary>
        public static Transform CoffeeCorner(Transform parent, VisualTheme theme, Vector3 at, float yaw)
        {
            Transform root = Piece(parent, "CoffeeCorner", at, yaw);
            Vector3 size = CoffeeCornerSize;
            float top = size.y;

            PartKit.Box(root, "Cabinet", new Vector3(0f, top * 0.5f, 0f), size, MaterialKit.Matte(theme.wood), 0.015f);
            PartKit.Box(root, "Doors", new Vector3(0f, top * 0.45f, size.z * 0.5f + 0.005f),
                new Vector3(size.x * 0.94f, top * 0.8f, 0.01f), MaterialKit.Matte(theme.wood * 0.85f));

            Material machine = MaterialKit.Matte(theme.metalDark);
            PartKit.Box(root, "Machine", new Vector3(-0.55f, top + 0.21f, -0.05f), new Vector3(0.3f, 0.42f, 0.34f),
                machine, 0.02f);
            PartKit.Box(root, "Spout", new Vector3(-0.55f, top + 0.2f, 0.13f), new Vector3(0.1f, 0.04f, 0.06f),
                MaterialKit.Matte(theme.metal));
            PartKit.Box(root, "Light", new Vector3(-0.55f, top + 0.34f, 0.125f), new Vector3(0.04f, 0.02f, 0.01f),
                MaterialKit.Emissive(theme.paintGreen));

            Material mug = MaterialKit.Matte(theme.label);
            for (int i = 0; i < 3; i++)
            {
                PartKit.Cylinder(root, "Mug", new Vector3(-0.15f + i * 0.12f, top + 0.05f, 0.08f), 0.04f, 0.1f,
                    i == 1 ? MaterialKit.Matte(theme.paintRed) : mug, 8);
            }

            PartKit.Frustum(root, "Bowl", new Vector3(0.5f, top + 0.04f, 0f), 0.09f, 0.16f, 0.08f, mug, 10);
            Color[] fruit = { theme.paintYellow, theme.paintRed, theme.paintGreen, theme.hazard };
            for (int i = 0; i < fruit.Length; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                PartKit.Sphere(root, "Fruit",
                    new Vector3(0.5f + Mathf.Cos(a) * 0.06f, top + 0.12f, Mathf.Sin(a) * 0.06f), 0.05f,
                    MaterialKit.Matte(fruit[i]));
            }

            return ModelSwap.Dress(root);
        }

        /// <summary>A water cooler: a cabinet with two taps on the +Z side and a blue bottle on top.</summary>
        public static Transform WaterCooler(Transform parent, VisualTheme theme, Vector3 at, float yaw)
        {
            Transform root = Piece(parent, "WaterCooler", at, yaw);
            Vector3 size = CoolerSize;
            float body = size.y - 0.42f;

            PartKit.Box(root, "Body", new Vector3(0f, body * 0.5f, 0f), new Vector3(size.x, body, size.z),
                MaterialKit.Matte(theme.label), 0.02f);
            PartKit.Box(root, "Taps", new Vector3(0f, body * 0.78f, size.z * 0.5f + 0.02f),
                new Vector3(0.16f, 0.06f, 0.04f), MaterialKit.Matte(theme.paintRed));
            PartKit.Box(root, "Tray", new Vector3(0f, body * 0.55f, size.z * 0.5f + 0.03f),
                new Vector3(0.2f, 0.02f, 0.08f), MaterialKit.Matte(theme.metalDark));
            PartKit.Cylinder(root, "Bottle", new Vector3(0f, body + 0.2f, 0f), 0.14f, 0.4f,
                MaterialKit.Translucent(new Color(theme.paintBlue.r, theme.paintBlue.g, theme.paintBlue.b, 0.6f)), 12);
            return ModelSwap.Dress(root);
        }

        /// <summary>
        /// One waiting chair facing +Z. `seat` is where a sitting client's hips go, facing the way the
        /// chair faces.
        /// </summary>
        public static Transform WaitingChair(
            Transform parent, VisualTheme theme, Vector3 at, float yaw, out Transform seat)
        {
            Transform root = Piece(parent, "WaitingChair", at, yaw);
            Material frame = MaterialKit.Matte(theme.metalDark);
            Material shell = MaterialKit.Matte(theme.paintBlue * 0.7f);

            PartKit.Box(root, "Seat", new Vector3(0f, ChairSeatHeight - 0.03f, 0f), new Vector3(0.48f, 0.06f, 0.46f),
                shell, 0.02f);
            PartKit.Box(root, "Back", new Vector3(0f, 0.72f, -0.22f), new Vector3(0.48f, 0.5f, 0.05f), shell, 0.02f);
            Legs(root, new Vector3(0.44f, ChairSeatHeight - 0.06f, 0.42f), frame);

            seat = new GameObject("Seat").transform;
            seat.SetParent(root, false);
            seat.localPosition = new Vector3(0f, ChairSeatHeight, 0.02f);
            return ModelSwap.Dress(root);
        }

        /// <summary>A cash register for the counter top: a body, a keypad and a little screen facing -Z.</summary>
        public static Transform CashRegister(Transform parent, VisualTheme theme, Vector3 at, float yaw)
        {
            Transform root = Piece(parent, "CashRegister", at, yaw);
            Material body = MaterialKit.Matte(theme.metalDark);

            PartKit.Box(root, "Drawer", new Vector3(0f, 0.05f, 0f), new Vector3(0.38f, 0.1f, 0.36f), body, 0.01f);
            GameObject keys = PartKit.Box(root, "Keys", new Vector3(0f, 0.13f, 0.03f),
                new Vector3(0.3f, 0.06f, 0.22f), MaterialKit.Matte(theme.metal), 0.01f);
            keys.transform.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            PartKit.Box(root, "Screen", new Vector3(0f, 0.27f, -0.13f), new Vector3(0.22f, 0.12f, 0.03f),
                MaterialKit.Emissive(theme.paintGreen * 0.7f));
            PartKit.Box(root, "Neck", new Vector3(0f, 0.18f, -0.13f), new Vector3(0.05f, 0.1f, 0.03f), body);
            return ModelSwap.Dress(root);
        }

        /// <summary>A small pedal bin.</summary>
        public static Transform SmallBin(Transform parent, VisualTheme theme, Vector3 at)
        {
            Transform root = Piece(parent, "SmallBin", at, 0f);
            PartKit.Cylinder(root, "Body", new Vector3(0f, 0.22f, 0f), 0.15f, 0.44f, MaterialKit.Matte(theme.metal), 12);
            PartKit.Cylinder(root, "Lid", new Vector3(0f, 0.455f, 0f), 0.155f, 0.03f,
                MaterialKit.Matte(theme.metalDark), 12);
            return ModelSwap.Dress(root);
        }

        /// <summary>An open laptop: the base on the origin, the screen hinged up at its -Z edge.</summary>
        public static Transform Laptop(Transform parent, VisualTheme theme, Vector3 at, float yaw)
        {
            Transform root = Piece(parent, "Laptop", at, yaw);
            Material shell = MaterialKit.Matte(theme.metal);

            PartKit.Box(root, "Base", new Vector3(0f, 0.01f, 0f), new Vector3(0.34f, 0.02f, 0.24f), shell, 0.004f);
            PartKit.Box(root, "Keys", new Vector3(0f, 0.021f, 0.02f), new Vector3(0.28f, 0.002f, 0.1f),
                MaterialKit.Matte(theme.metalDark));

            var hinge = new GameObject("Lid").transform;
            hinge.SetParent(root, false);
            hinge.localPosition = new Vector3(0f, 0.02f, -0.12f);
            hinge.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            PartKit.Box(hinge, "Back", new Vector3(0f, 0.11f, -0.006f), new Vector3(0.34f, 0.22f, 0.012f), shell, 0.004f);
            PartKit.Box(hinge, "Screen", new Vector3(0f, 0.11f, 0.001f), new Vector3(0.3f, 0.18f, 0.002f),
                MaterialKit.Emissive(theme.paintBlue * 0.8f));
            return ModelSwap.Dress(root);
        }

        /// <summary>
        /// A pegboard with a ledge across its foot, back on the -Z side. The ledge top is at the origin's
        /// height, so tools stood on it sit at `y = 0` of this transform.
        /// </summary>
        public static Transform Pegboard(Transform parent, VisualTheme theme, Vector3 at, float yaw, float width)
        {
            Transform root = Piece(parent, "Pegboard", at, yaw);
            const float height = 0.8f;

            PartKit.Box(root, "Board", new Vector3(0f, height * 0.5f - 0.05f, -0.02f), new Vector3(width, height, 0.02f),
                MaterialKit.Matte(theme.cardboard), 0.005f);

            Material hole = MaterialKit.Matte(theme.cardboardDark * 0.7f);
            int columns = Mathf.Max(2, Mathf.FloorToInt(width / 0.1f));
            for (int x = 0; x < columns; x++)
            {
                for (int y = 0; y < 7; y++)
                {
                    PartKit.Box(root, "Hole",
                        new Vector3(-width * 0.5f + (x + 0.5f) * (width / columns), 0.03f + y * 0.1f, -0.009f),
                        new Vector3(0.015f, 0.015f, 0.002f), hole);
                }
            }

            PartKit.Box(root, "Ledge", new Vector3(0f, -0.015f, 0.07f), new Vector3(width, 0.03f, 0.16f),
                MaterialKit.Matte(theme.wood), 0.005f);
            PartKit.Box(root, "Lip", new Vector3(0f, 0.01f, 0.145f), new Vector3(width, 0.04f, 0.01f),
                MaterialKit.Matte(theme.wood * 0.85f));
            return ModelSwap.Dress(root);
        }

        /// <summary>A mop bucket with a wringer, open at the top for the mop to stand in.</summary>
        public static Transform MopBucket(Transform parent, VisualTheme theme, Vector3 at)
        {
            Transform root = Piece(parent, "MopBucket", at, 0f);
            Material plastic = MaterialKit.Matte(theme.paintYellow);

            PartKit.Frustum(root, "Bucket", new Vector3(0f, 0.15f, 0f), 0.2f, 0.24f, 0.3f, plastic, 12);
            PartKit.Box(root, "Wringer", new Vector3(0f, 0.34f, 0.12f), new Vector3(0.26f, 0.08f, 0.12f),
                MaterialKit.Matte(theme.metalDark), 0.01f);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Cylinder(root, "Caster", new Vector3(s * 0.15f, 0.02f, s * 0.12f), 0.025f, 0.04f,
                    MaterialKit.Matte(theme.rubber), 6);
            }

            return ModelSwap.Dress(root);
        }

        /// <summary>The outdoor skip: a tapered green body with a lid, sized by `size`, open end +Z.</summary>
        public static Transform Skip(Transform parent, VisualTheme theme, Vector3 at, float yaw, Vector3 size)
        {
            Transform root = Piece(parent, "Skip", at, yaw);
            Material green = MaterialKit.Matte(theme.paintGreen * 0.8f);

            PartKit.Box(root, "Body", new Vector3(0f, size.y * 0.5f + 0.08f, 0f),
                new Vector3(size.x, size.y - 0.16f, size.z), green, theme.bevelSmall);
            PartKit.Box(root, "Lid", new Vector3(0f, size.y + 0.02f, 0f), new Vector3(size.x + 0.06f, 0.06f, size.z + 0.06f),
                MaterialKit.Matte(theme.metalDark), theme.bevelSmall);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(root, "Rib", new Vector3(s * size.x * 0.3f, size.y * 0.5f + 0.08f, size.z * 0.5f + 0.02f),
                    new Vector3(0.08f, size.y - 0.2f, 0.04f), green);
                PartKit.Cylinder(root, "Wheel", new Vector3(s * size.x * 0.38f, 0.08f, 0f), 0.08f, 0.06f,
                    MaterialKit.Matte(theme.rubber), 8).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }

            return ModelSwap.Dress(root);
        }

        private static Transform Piece(Transform parent, string name, Vector3 at, float yaw)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = at;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return root;
        }

        /// <summary>Four legs under a top of this size, standing just inside its corners.</summary>
        private static void Legs(Transform root, Vector3 size, Material material)
        {
            float x = size.x * 0.5f - 0.05f;
            float z = size.z * 0.5f - 0.05f;
            foreach (int sx in new[] { -1, 1 })
            {
                foreach (int sz in new[] { -1, 1 })
                {
                    PartKit.Box(root, "Leg", new Vector3(sx * x, size.y * 0.5f, sz * z),
                        new Vector3(0.05f, size.y, 0.05f), material);
                }
            }
        }
    }
}
