using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Flat lit materials created at runtime for placeholder geometry. Deliberately not asset files: the
    /// greybox is temporary, and material assets would only invite an art pass on throwaway geometry.
    /// </summary>
    internal static class GreyboxMaterials
    {
        private const string LitShaderName = "Universal Render Pipeline/Lit";

        private static readonly Dictionary<Color, Material> ColorCache = new Dictionary<Color, Material>();
        private static Material _parcelBase;
        private static Shader _litShader;

        /// <summary>Opaque material of a given colour, shared between every object that asks for it.</summary>
        public static Material Shared(Color color)
        {
            if (ColorCache.TryGetValue(color, out Material cached) && cached != null)
            {
                return cached;
            }

            var material = new Material(LitShader) { color = color, name = $"Greybox_{ColorUtility.ToHtmlStringRGB(color)}" };
            ColorCache[color] = material;
            return material;
        }

        /// <summary>
        /// One material for every parcel in the world. Per parcel tint and label go through a property
        /// block instead of material instances, so a hundred boxes stay a handful of draw calls.
        /// </summary>
        public static Material ParcelBase
        {
            get
            {
                if (_parcelBase == null)
                {
                    _parcelBase = new Material(LitShader) { name = "Parcel_Base" };
                }

                return _parcelBase;
            }
        }

        private static Shader LitShader
        {
            get
            {
                if (_litShader != null)
                {
                    return _litShader;
                }

                _litShader = Shader.Find(LitShaderName);
                if (_litShader == null)
                {
                    Debug.LogError($"[BOXCO] Shader '{LitShaderName}' not found. Is the URP asset assigned?");
                    _litShader = Shader.Find("Standard");
                }

                return _litShader;
            }
        }
    }
}
