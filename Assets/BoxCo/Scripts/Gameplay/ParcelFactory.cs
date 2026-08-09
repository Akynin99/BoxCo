using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Builds a parcel object from a definition. Everything a parcel is made of comes from data, which is
    /// why there is no parcel prefab per type and never will be.
    ///
    /// Milestone M2 replaces the raw primitive with a networked prefab; the entry point stays the same.
    /// </summary>
    public static class ParcelFactory
    {
        public static Parcel Create(
            ParcelDefinition definition,
            DefinitionRegistry registry,
            Vector3 position,
            Transform parent = null)
        {
            BalanceConfig balance = registry != null ? registry.Balance : null;
            if (definition == null || balance == null)
            {
                Debug.LogError("[BOXCO] Cannot spawn a parcel without a definition and a balance config.");
                return null;
            }

            Vector3 dimensions = balance.GetParcelDimensions(definition.Size);

            // Unscaled root, scaled mesh child. Anything parented to a parcel - its top surface, the boxes
            // stacked on it - would otherwise inherit the box dimensions as a scale factor.
            var root = new GameObject($"Parcel_{definition.Id}");
            root.transform.SetPositionAndRotation(position, Quaternion.identity);

            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.name = "Mesh";
            Object.Destroy(mesh.GetComponent<Collider>());
            mesh.transform.SetParent(root.transform, false);
            mesh.transform.localScale = dimensions;

            var box = root.AddComponent<BoxCollider>();
            box.size = dimensions;

            // Free physics only matters while a parcel is falling. From M2 a carried parcel is kinematic and
            // parented to the hand instead, which is the rule that keeps carrying off the network.
            root.AddComponent<Rigidbody>();

            root.AddComponent<ParcelView>().Apply(definition, mesh.GetComponent<MeshRenderer>());

            // Parcel caches the rigidbody and the collider in Awake, and Awake runs the instant a component
            // is added - so it goes on last, once the physics components already exist.
            var parcel = root.AddComponent<Parcel>();
            parcel.Initialize(definition, balance);

            // A defect announces itself and nothing else does. This is the whole detection mechanic.
            if (definition.HasDefect)
            {
                root.AddComponent<ParcelAudio>().Play(definition.Defect, registry.Audio);
            }

            if (parent != null)
            {
                root.transform.SetParent(parent, true);
            }

            return parcel;
        }
    }
}
