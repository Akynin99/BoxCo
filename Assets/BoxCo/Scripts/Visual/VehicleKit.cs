using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The dressing that turns a physical hull into a vehicle: wheels, a cab, lights, frames, running
    /// gear. Everything here is pure decoration under a VisualRoot - the hulls the players walk on and
    /// load cargo into are built by the gameplay builders and keep their colliders exactly as they were.
    /// </summary>
    public static class VehicleKit
    {
        /// <summary>A wheel with a tyre and a hub, axle along Z (sideways on a vehicle that runs along X).</summary>
        public static void Wheel(Transform parent, string name, Vector3 centre, float radius, VisualTheme theme)
        {
            GameObject tyre = PartKit.Cylinder(parent, name, centre, radius, radius * 0.55f,
                MaterialKit.Matte(theme.rubber), 10);
            tyre.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            GameObject hub = PartKit.Cylinder(parent, name + "_Hub", centre, radius * 0.45f, radius * 0.62f,
                MaterialKit.Matte(theme.metal), 8);
            hub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        /// <summary>
        /// The truck's cab, bolted to the west end of the cargo hull: body, windshield, grille, bumper,
        /// headlights and mirrors. Purely visual - it hangs outside the bay wall, where nobody can walk.
        /// </summary>
        public static void TruckCab(
            Transform visual, VisualTheme theme, Color paint, float hullWidth, float hullDepth, float bedY)
        {
            Material body = MaterialKit.Matte(paint);
            Material dark = MaterialKit.Matte(theme.metalDark);
            float cabLength = hullWidth * 0.55f;
            float cabHeight = 1.9f;
            float x = -(hullWidth * 0.5f + cabLength * 0.5f + 0.06f);

            PartKit.Box(visual, "Cab", new Vector3(x, bedY + cabHeight * 0.5f - 0.15f, 0f),
                new Vector3(cabLength, cabHeight, hullDepth * 0.92f), body, theme.bevelMedium * 2f);

            // The windshield leans back a little; a perfectly upright pane reads as a wall with paint on.
            GameObject glass = PartKit.Box(visual, "Windshield",
                new Vector3(x - cabLength * 0.5f, bedY + cabHeight * 0.62f, 0f),
                new Vector3(0.06f, cabHeight * 0.42f, hullDepth * 0.78f), MaterialKit.Matte(theme.glass));
            glass.transform.localRotation = Quaternion.Euler(0f, 0f, -8f);

            PartKit.Box(visual, "Grille", new Vector3(x - cabLength * 0.5f - 0.02f, bedY + 0.42f, 0f),
                new Vector3(0.08f, 0.5f, hullDepth * 0.7f), dark, theme.bevelSmall);

            PartKit.Box(visual, "Bumper", new Vector3(x - cabLength * 0.5f - 0.06f, bedY + 0.06f, 0f),
                new Vector3(0.14f, 0.22f, hullDepth * 0.98f), MaterialKit.Matte(theme.metal), theme.bevelSmall);

            Material lamp = MaterialKit.Emissive(theme.headlight);
            float lampZ = hullDepth * 0.38f;
            PartKit.Box(visual, "Headlight_L", new Vector3(x - cabLength * 0.5f - 0.05f, bedY + 0.34f, lampZ),
                new Vector3(0.08f, 0.14f, 0.22f), lamp);
            PartKit.Box(visual, "Headlight_R", new Vector3(x - cabLength * 0.5f - 0.05f, bedY + 0.34f, -lampZ),
                new Vector3(0.08f, 0.14f, 0.22f), lamp);

            // Door seams: thin dark inlays on both cab sides, with a handle each. Doors the eye can find
            // without doors the geometry has to have.
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(visual, "Door_Seam", new Vector3(x + cabLength * 0.12f, bedY + cabHeight * 0.42f, s * (hullDepth * 0.46f + 0.012f)),
                    new Vector3(cabLength * 0.56f, cabHeight * 0.72f, 0.02f), dark, theme.bevelSmall);
                PartKit.Box(visual, "Door_Handle", new Vector3(x + cabLength * 0.3f, bedY + cabHeight * 0.5f, s * (hullDepth * 0.46f + 0.03f)),
                    new Vector3(0.16f, 0.05f, 0.03f), MaterialKit.Matte(theme.metal));
                PartKit.Box(visual, "Cab_Window", new Vector3(x + cabLength * 0.1f, bedY + cabHeight * 0.68f, s * (hullDepth * 0.46f + 0.015f)),
                    new Vector3(cabLength * 0.44f, cabHeight * 0.3f, 0.02f), MaterialKit.Matte(theme.glass));
            }
        }

        /// <summary>Six wheels and a side skirt under a cargo hull that runs along X.</summary>
        public static void TruckRunningGear(
            Transform visual, VisualTheme theme, float hullWidth, float hullDepth, float bedY)
        {
            float radius = Mathf.Max(0.24f, bedY * 1.15f);
            float z = hullDepth * 0.5f - radius * 0.1f;

            foreach (int s in new[] { -1, 1 })
            {
                Wheel(visual, "Wheel_Front", new Vector3(-hullWidth * 0.62f, radius * 0.82f, s * z), radius, theme);
                Wheel(visual, "Wheel_Mid", new Vector3(hullWidth * 0.18f, radius * 0.82f, s * z), radius, theme);
                Wheel(visual, "Wheel_Rear", new Vector3(hullWidth * 0.42f, radius * 0.82f, s * z), radius, theme);

                PartKit.Box(visual, "Skirt", new Vector3(-hullWidth * 0.08f, bedY * 0.55f, s * (hullDepth * 0.5f + 0.02f)),
                    new Vector3(hullWidth * 0.7f, bedY * 0.5f, 0.04f), MaterialKit.Matte(theme.metalDark));
            }
        }
    }
}
