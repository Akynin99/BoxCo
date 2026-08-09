using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Flat lit materials for placeholder geometry, all cloned from one template asset.
    ///
    /// The template must be a real asset, not a <c>Shader.Find</c> call. A shader only ends up in a player
    /// build if something in the build references it, and URP's Lit shader is not in the project's Always
    /// Included Shaders list - so a runtime lookup succeeds in the editor and returns null in a build. That
    /// is how the entire greybox once shipped magenta while looking correct in play mode.
    /// </summary>
    internal static class GreyboxMaterials
    {
        private const string TemplateResourcePath = "GreyboxBase";
        private const string GhostResourcePath = "GhostBase";
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private static readonly Dictionary<Color, Material> ColorCache = new Dictionary<Color, Material>();
        private static readonly Dictionary<Color, Material> TranslucentCache = new Dictionary<Color, Material>();
        private static Material _template;
        private static Material _parcelBase;
        private static Material _ghost;

        /// <summary>Translucent material for the placement preview. Shared; never modified at runtime.</summary>
        public static Material Ghost
        {
            get
            {
                if (_ghost == null)
                {
                    _ghost = Resources.Load<Material>(GhostResourcePath);
                    if (_ghost == null)
                    {
                        Debug.LogError($"[BOXCO] Missing Resources/{GhostResourcePath}.mat for the placement ghost.");
                    }
                }

                return _ghost;
            }
        }

        /// <summary>
        /// Translucent material of a given colour, cloned from the same asset the placement ghost uses.
        ///
        /// Cloned from an asset rather than built from a shader lookup, for the reason in the class comment:
        /// a material found by name at runtime is a material that is not in the player build.
        /// </summary>
        public static Material Translucent(Color color)
        {
            if (TranslucentCache.TryGetValue(color, out Material cached) && cached != null)
            {
                return cached;
            }

            Material template = Ghost;
            Material material = template != null
                ? new Material(template) { name = $"Translucent_{ColorUtility.ToHtmlStringRGBA(color)}" }
                : null;

            if (material != null)
            {
                material.SetColor(BaseColorId, color);
            }

            TranslucentCache[color] = material;
            return material;
        }

        /// <summary>Opaque material of a given colour, shared between every object that asks for it.</summary>
        public static Material Shared(Color color)
        {
            if (ColorCache.TryGetValue(color, out Material cached) && cached != null)
            {
                return cached;
            }

            Material material = Clone($"Greybox_{ColorUtility.ToHtmlStringRGB(color)}");
            if (material != null)
            {
                material.SetColor(BaseColorId, color);
            }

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
                    _parcelBase = Clone("Parcel_Base");
                }

                return _parcelBase;
            }
        }

        private static Material Clone(string name)
        {
            Material template = Template;
            if (template == null)
            {
                return null;
            }

            return new Material(template) { name = name };
        }

        private static Material Template
        {
            get
            {
                if (_template != null)
                {
                    return _template;
                }

                _template = Resources.Load<Material>(TemplateResourcePath);
                if (_template == null)
                {
                    Debug.LogError(
                        $"[BOXCO] Missing Resources/{TemplateResourcePath}.mat. Placeholder geometry will " +
                        "render magenta. This asset is what pulls the URP Lit shader into player builds.");
                }

                return _template;
            }
        }
    }
}
