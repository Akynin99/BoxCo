using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Marks a storage surface as the safe place for one kind of defect.
    ///
    /// A separate component rather than a field on the surface: an isolator is a rule about what a place
    /// means, and every other surface in the depot means nothing at all. One room takes ticking, the next
    /// takes leaking, and a parcel is only contained when it is standing in the right one - putting a ticking
    /// box in the room for the smelly ones is a mistake the depot should be able to make.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Isolator : MonoBehaviour
    {
        [SerializeField] private int defectIndex = -1;

        /// <summary>Registry index of the defect this room neutralises.</summary>
        public int DefectIndex => defectIndex;

        public void Configure(int index)
        {
            defectIndex = index;
        }
    }
}
