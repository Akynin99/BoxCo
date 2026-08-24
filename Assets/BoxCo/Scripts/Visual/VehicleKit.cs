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

        /// <summary>
        /// The mail car's outside: underframe, bogies, roof, window frames and a livery stripe. Sized off
        /// the same config the hull was built from, so the dressing always fits the body.
        /// </summary>
        public static void TrainDressing(Transform visual, VisualTheme theme, DepotGreyboxConfig config)
        {
            float length = config.trainCarLength;
            float width = config.trainCarWidth;
            float floor = config.trainFloorHeight;
            float height = config.trainInteriorHeight;
            float roofY = floor + height + config.trainPanelThickness;

            Material dark = MaterialKit.Matte(theme.metalDark);
            Material metal = MaterialKit.Matte(theme.metal);

            // The underframe closes the gap between the raised floor and the rails, and carries two
            // bogies. Without it the car floats; with it it sits.
            PartKit.Box(visual, "Underframe", new Vector3(0f, floor * 0.45f, 0f),
                new Vector3(width * 0.96f, floor * 0.9f, length * 0.98f), dark, theme.bevelSmall);

            foreach (int s in new[] { -1, 1 })
            {
                float z = s * length * 0.34f;
                PartKit.Box(visual, "Bogie", new Vector3(0f, 0.12f, z),
                    new Vector3(width * 0.7f, 0.2f, 1.5f), dark, theme.bevelSmall);

                foreach (int w in new[] { -1, 1 })
                {
                    GameObject wheel = PartKit.Cylinder(visual, "TrainWheel",
                        new Vector3(width * 0.32f, 0.16f, z + w * 0.55f), 0.16f, 0.1f, metal, 10);
                    wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
            }

            // A gently domed roof: a flat frustum the car's length, laid on its side would be wrong -
            // it stands upright and long, which the mesh cache treats as its own shape anyway.
            PartKit.Box(visual, "Roof", new Vector3(0f, roofY + 0.08f, 0f),
                new Vector3(width * 0.86f, 0.16f, length * 0.98f), MaterialKit.Matte(theme.metal),
                theme.bevelMedium * 1.6f);

            PartKit.Box(visual, "Roof_Vent", new Vector3(0f, roofY + 0.22f, length * 0.18f),
                new Vector3(0.3f, 0.14f, 0.5f), dark, theme.bevelSmall);

            // The livery stripe under the windows, on the side the depot never sees but the showcase and
            // the departure do.
            float x = (width + config.trainPanelThickness) * 0.5f + 0.012f;
            PartKit.Box(visual, "Livery", new Vector3(x, floor + config.trainWindowSillHeight * 0.55f, 0f),
                new Vector3(0.02f, 0.18f, length * 0.96f), MaterialKit.Matte(theme.paintYellow));

            // Window frames: a thin bright outline around each opening, computed the same way the wall's
            // mullions were so frame and hole can never drift apart.
            int count = Mathf.Max(1, config.trainWindowCount);
            float step = length / (count + 1);
            float sillY = floor + config.trainWindowSillHeight;
            for (int i = 0; i < count; i++)
            {
                float z = -length * 0.5f + step * (i + 1);
                float w = config.trainWindowWidth;
                float h = config.trainWindowHeight;

                PartKit.Box(visual, "Frame_Top", new Vector3(x, sillY + h + 0.03f, z),
                    new Vector3(0.02f, 0.06f, w + 0.12f), metal);
                PartKit.Box(visual, "Frame_Bottom", new Vector3(x, sillY - 0.03f, z),
                    new Vector3(0.02f, 0.06f, w + 0.12f), metal);
                PartKit.Box(visual, "Frame_L", new Vector3(x, sillY + h * 0.5f, z - w * 0.5f - 0.03f),
                    new Vector3(0.02f, h + 0.12f, 0.06f), metal);
                PartKit.Box(visual, "Frame_R", new Vector3(x, sillY + h * 0.5f, z + w * 0.5f + 0.03f),
                    new Vector3(0.02f, h + 0.12f, 0.06f), metal);
            }

            // Marker lights at both ends, so the car reads as a vehicle even standing still.
            Material lamp = MaterialKit.Emissive(theme.paintRed);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Box(visual, "Marker", new Vector3(x - 0.01f, roofY - 0.2f, s * (length * 0.5f - 0.15f)),
                    new Vector3(0.03f, 0.1f, 0.1f), lamp);
            }
        }
    }
}
