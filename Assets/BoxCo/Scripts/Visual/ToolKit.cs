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
