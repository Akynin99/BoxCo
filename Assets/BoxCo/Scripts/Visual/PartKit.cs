using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// Puts MeshKit shapes into the scene as pure decoration: a mesh, a material, a transform, and
    /// deliberately never a collider. Physics belongs to the gameplay objects that already exist; what
    /// comes out of here is the look hung onto them.
    ///
    /// Every model in the game is a handful of these calls under one parent, which is what makes a
    /// procedural model replaceable: the parent is the seam, and an authored prefab drops in by building
    /// nothing.
    /// </summary>
    public static class PartKit
    {
        /// <summary>The standard visual container. Gameplay owns the parent; everything under this is look.</summary>
        public static Transform VisualRoot(Transform parent, string name = "VisualRoot")
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            return root;
        }

        public static GameObject Box(
            Transform parent, string name, Vector3 centre, Vector3 size, Material material, float bevel = 0f)
            => Place(parent, name, centre, MeshKit.Box(size, bevel), material);

        public static GameObject Cylinder(
            Transform parent, string name, Vector3 centre, float radius, float height,
            Material material, int segments = 8)
            => Place(parent, name, centre, MeshKit.Cylinder(radius, height, segments), material);

        public static GameObject Frustum(
            Transform parent, string name, Vector3 centre, float bottomRadius, float topRadius,
            float height, Material material, int segments = 8)
            => Place(parent, name, centre, MeshKit.Frustum(bottomRadius, topRadius, height, segments), material);

        public static GameObject Sphere(
            Transform parent, string name, Vector3 centre, float radius, Material material)
            => Place(parent, name, centre, MeshKit.Sphere(radius), material);

        public static GameObject Rock(
            Transform parent, string name, Vector3 centre, float radius, int seed, Material material)
            => Place(parent, name, centre, MeshKit.Rock(radius, seed), material);

        public static GameObject Place(
            Transform parent, string name, Vector3 centre, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = centre;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }
    }
}
