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
        private static readonly System.Collections.Generic.Dictionary<Color, Material> TapeCache =
            new System.Collections.Generic.Dictionary<Color, Material>();

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        /// <summary>The default surface: coloured, matte, shared.</summary>
        public static Material Matte(Color color) => GreyboxMaterials.Shared(color);

        public static Material Tape(Color color)
        {
            if (TapeCache.TryGetValue(color, out Material cached))
            {
                return cached;
            }

            Material material = new Material(Matte(color)) { name = "Parcel_Tape" };
            if (material.HasProperty(SmoothnessId))
            {
                material.SetFloat(SmoothnessId, 0.28f);
            }

            TapeCache[color] = material;
            return material;
        }

        /// <summary>See-through, for film and glass. Shared per colour.</summary>
        public static Material Translucent(Color color) => GreyboxMaterials.Translucent(color);

        /// <summary>
        /// A mark lying on another surface: a stamped print, a smudge. Cloned from the same ghost
        /// asset the placement preview uses, because that is the project's one transparent material
        /// and a material found by a shader lookup is a material that is not in the player build.
        ///
        /// One material per drawing rather than a property block: these are textures, not tints, and
        /// there are a dozen of them in the whole game.
        /// </summary>
        public static Material Decal(Texture texture)
        {
            var material = new Material(Translucent(Color.white)) { name = "Decal" };
            material.SetColor(BaseColorId, Color.white);
            material.mainTexture = texture;

            if (material.HasProperty(BaseMapId))
            {
                material.SetTexture(BaseMapId, texture);
            }

            return material;
        }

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
