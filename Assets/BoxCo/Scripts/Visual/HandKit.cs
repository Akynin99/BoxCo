using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The player's own forearm and hand, shown only while something is being carried.
    ///
    /// GDD v2.1 §10 asks for two things at once: nothing on screen when the hands are free, and the
    /// carried thing visible bottom-right "together with the hand". So this is not a first-person rig -
    /// it is one arm that exists only while there is something in it, built from the same faceted
    /// primitives as everything else so a cardboard box and the hand under it belong to one world.
    ///
    /// Built in the hand's own space, reaching back and down towards where a shoulder would be, so it
    /// reads as the player's arm rather than as a prop floating beside the box.
    /// </summary>
    public static class HandKit
    {
        /// <summary>
        /// One arm under whatever the hand is holding. `reach` is roughly how far the hand sits from the
        /// body, which is what decides how much forearm there is to draw.
        /// </summary>
        public static Transform Build(Transform parent, VisualTheme theme, float reach)
        {
            var root = new GameObject("Arm").transform;
            root.SetParent(parent, false);

            Color skin = VisualTheme.Pick(theme.skin, 0, new Color(0.85f, 0.65f, 0.5f));
            Material skinM = MaterialKit.Matte(skin);
            Material sleeveM = MaterialKit.Matte(theme.paintBlue);

            // Back towards the body and a little down: the box is in front of the chest, the elbow is not.
            var shoulder = new Vector3(0.12f, -0.34f, -reach);
            var wrist = new Vector3(0.02f, -0.08f, -0.1f);
            Vector3 along = wrist - shoulder;
            float length = along.magnitude;
            Vector3 middle = (shoulder + wrist) * 0.5f;

            GameObject sleeve = PartKit.Cylinder(root, "Sleeve", middle, 0.058f, length * 0.62f, sleeveM, 6);
            sleeve.transform.localPosition = Vector3.Lerp(shoulder, wrist, 0.31f);
            sleeve.transform.localRotation = Quaternion.FromToRotation(Vector3.up, along);

            GameObject forearm = PartKit.Cylinder(root, "Forearm", middle, 0.05f, length * 0.5f, skinM, 6);
            forearm.transform.localPosition = Vector3.Lerp(shoulder, wrist, 0.72f);
            forearm.transform.localRotation = Quaternion.FromToRotation(Vector3.up, along);

            // The hand itself: a palm slab and a thumb, no fingers. At this size and this frame rate of
            // attention, fingers read as noise - the silhouette is the whole of it.
            GameObject palm = PartKit.Box(root, "Palm", wrist, new Vector3(0.085f, 0.045f, 0.12f), skinM, 0.015f);
            palm.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, along);

            PartKit.Box(root, "Thumb", wrist + new Vector3(-0.05f, 0.02f, 0.03f),
                new Vector3(0.03f, 0.03f, 0.06f), skinM, 0.01f);

            return root;
        }
    }
}
