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
        public static GameObject Create(
            ParcelDefinition definition,
            BalanceConfig balance,
            Vector3 position,
            Transform parent = null)
        {
            if (definition == null || balance == null)
            {
                Debug.LogError("[BOXCO] Cannot spawn a parcel without a definition and a balance config.");
                return null;
            }

            GameObject parcel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            parcel.transform.SetPositionAndRotation(position, Quaternion.identity);

            parcel.AddComponent<ParcelView>().Apply(definition, balance);

            // Free physics only matters while a parcel is falling. From M2 a carried parcel is kinematic
            // and parented to the hand instead, which is the rule that keeps carrying off the network.
            parcel.AddComponent<Rigidbody>();

            // Parcel caches the rigidbody and the collider in Awake, and Awake runs the instant a component
            // is added - so it has to go on last, once the physics components already exist.
            parcel.AddComponent<Parcel>().Initialize(definition);

            if (parent != null)
            {
                parcel.transform.SetParent(parent, true);
            }

            return parcel;
        }
    }
}
