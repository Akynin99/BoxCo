using BoxCo.Gameplay;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The few kinds of surface the style allows, each backed by the one greybox template asset so the
    /// URP Lit shader is always in the build (the magenta-warehouse lesson).
    ///
    /// Matte is almost everything. Emissive exists for lamps, headlights and signal lights - things that
    /// must read as "on" even at night when nothing else lights them. Both cache by colour, so a hundred
    /// callers asking for cardboard get one material and one batch.
    /// </summary>
    public static class MaterialKit
    {
        private static readonly System.Collections.Generic.Dictionary<Color, Material> EmissiveCache =
            new System.Collections.Generic.Dictionary<Color, Material>();

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        /// <summary>The default surface: coloured, matte, shared.</summary>
        public static Material Matte(Color color) => GreyboxMaterials.Shared(color);

        /// <summary>See-through, for film and glass. Shared per colour.</summary>
        public static Material Translucent(Color color) => GreyboxMaterials.Translucent(color);

        /// <summary>
        /// A surface that glows its own colour. The glow is baked into the material rather than driven,
        /// so this is for things that are simply on - a lamp that dims goes through a property block.
        /// </summary>
        public static Material Emissive(Color color)
        {
            if (EmissiveCache.TryGetValue(color, out Material cached) && cached != null)
            {
                return cached;
            }

            Material material = new Material(Matte(color)) { name = $"Emissive_{ColorUtility.ToHtmlStringRGB(color)}" };
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetColor(BaseColorId, color);
            material.SetColor(EmissionColorId, color * 1.6f);

            EmissiveCache[color] = material;
            return material;
        }
    }
}
