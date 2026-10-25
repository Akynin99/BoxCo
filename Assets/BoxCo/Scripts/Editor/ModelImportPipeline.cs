#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using BoxCo.Data;
using UnityEditor;
using UnityEngine;

namespace BoxCo.EditorTools
{
    /// <summary>
    /// Turns a generated model dropped into Art/Models into something the game picks up by itself.
    ///
    /// One folder per piece, named after the piece's id (Docs/MODELS.md): Art/Models/WaterCooler/... holding
    /// one model file and its textures as a generator exports them - base colour, and optionally _normal,
    /// _metallic and _roughness. On import this sets up the model and textures, bakes URP's metallic-smoothness
    /// map (URP Lit reads smoothness from the metallic map's alpha; generators export roughness), writes a URP
    /// Lit material and a prefab next to them, and points the model library at the prefab.
    ///
    /// Re-exporting a model into the same folder is the whole of updating it. Nothing here is hand-authored
    /// YAML on purpose: these are Unity-serialised objects, and guessing their layout breaks on an upgrade.
    /// </summary>
    internal sealed class ModelImportPipeline : AssetPostprocessor
    {
        private const string ModelsRoot = "Assets/BoxCo/Art/Models/";
        private const string LibraryPath = "Assets/BoxCo/Content/Config/ModelLibrary.asset";
        private const string BaseMaterialPath = "Assets/BoxCo/Resources/GreyboxBase.mat";
        private const int MaxTextureSize = 1024;

        private const string NormalSuffix = "_normal";
        private const string MetallicSuffix = "_metallic";
        private const string RoughnessSuffix = "_roughness";
        private const string BakedSuffix = "_metallicsmoothness";

        private static readonly HashSet<string> Pending = new HashSet<string>(StringComparer.Ordinal);

        // ---------------------------------------------------------------------------------------------------
        // Import settings
        // ---------------------------------------------------------------------------------------------------

        private void OnPreprocessModel()
        {
            if (!IsUnderModels(assetPath))
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.addCollider = false;
            importer.isReadable = false;

            // The pipeline writes one URP Lit material per piece; whatever the file carries would only be a
            // second, Standard-shader copy that renders magenta in a URP build.
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        private void OnPreprocessTexture()
        {
            if (!IsUnderModels(assetPath))
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            importer.maxTextureSize = MaxTextureSize;
            importer.mipmapEnabled = true;

            if (name.EndsWith(NormalSuffix))
            {
                importer.textureType = TextureImporterType.NormalMap;
            }
            else if (name.EndsWith(MetallicSuffix) || name.EndsWith(RoughnessSuffix) || name.EndsWith(BakedSuffix))
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
            }
            else
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
            }
        }

        private static void OnPostprocessAllAssets(
            string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (string path in imported)
            {
                // Only what a person drops in starts a build. What the build writes itself - the material, the
                // prefab, the baked map - would otherwise start it again, forever.
                if (!IsUnderModels(path) || IsGenerated(path))
                {
                    continue;
                }

                string id = IdOf(path);
                if (!string.IsNullOrEmpty(id))
                {
                    Pending.Add(id);
                }
            }

            if (Pending.Count > 0)
            {
                // Writing assets from inside an import pass is asking for trouble; the next editor tick is fine.
                EditorApplication.delayCall -= BuildPending;
                EditorApplication.delayCall += BuildPending;
            }
        }

        [MenuItem("BOXCO/Models/Rebuild All")]
        private static void RebuildAll()
        {
            if (!AssetDatabase.IsValidFolder(ModelsRoot.TrimEnd('/')))
            {
                Debug.Log("[BOXCO] No Art/Models folder yet - nothing to build.");
                return;
            }

            // Re-imported, not just rebuilt: files that arrived before this pipeline existed still carry the
            // default settings - their own materials, a normal map read as colour.
            foreach (string folder in AssetDatabase.GetSubFolders(ModelsRoot.TrimEnd('/')))
            {
                AssetDatabase.ImportAsset(folder, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
                Pending.Add(Path.GetFileName(folder));
            }

            BuildPending();
        }

        private static void BuildPending()
        {
            var ids = new List<string>(Pending);
            Pending.Clear();
            foreach (string id in ids)
            {
                try
                {
                    Build(id);
                }
                catch (Exception exception)
                {
                    Debug.LogError($"[BOXCO] Model '{id}' could not be built: {exception.Message}");
                }
            }

            AssetDatabase.SaveAssets();
        }

        // ---------------------------------------------------------------------------------------------------
        // One piece
        // ---------------------------------------------------------------------------------------------------

        private static void Build(string id)
        {
            string folder = ModelsRoot + id;
            if (!AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            GameObject model = FindModel(folder, id);
            if (model == null)
            {
                return;
            }

            FindTextures(folder, out Texture2D baseColour, out string normal, out string metallic, out string roughness);
            Texture2D baked = BakeMetallicSmoothness(folder, id, metallic, roughness);
            Material material = WriteMaterial(folder, id, baseColour, normal, baked);
            GameObject prefab = WritePrefab(folder, id, model, material);

            ModelLibrary library = AssetDatabase.LoadAssetAtPath<ModelLibrary>(LibraryPath);
            if (library == null)
            {
                Debug.LogError($"[BOXCO] No model library at {LibraryPath}; '{id}' was built but nothing will use it.");
                return;
            }

            library.EditorUpsert(id, prefab);
            EditorUtility.SetDirty(library);
            Debug.Log($"[BOXCO] Model '{id}' is in the library. Fit, turn and scale are set on {LibraryPath}.");
        }

        private static GameObject FindModel(string folder, string id)
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { folder });
            if (guids.Length == 0)
            {
                Debug.LogWarning($"[BOXCO] Art/Models/{id} has no model file (FBX) yet.");
                return null;
            }

            if (guids.Length > 1)
            {
                Debug.LogWarning($"[BOXCO] Art/Models/{id} has {guids.Length} model files; using the first. Keep one per folder.");
            }

            return AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        private static void FindTextures(
            string folder, out Texture2D baseColour, out string normal, out string metallic, out string roughness)
        {
            baseColour = null;
            normal = metallic = roughness = null;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                if (name.EndsWith(BakedSuffix))
                {
                    continue;
                }

                if (name.EndsWith(NormalSuffix))
                {
                    normal = path;
                }
                else if (name.EndsWith(MetallicSuffix))
                {
                    metallic = path;
                }
                else if (name.EndsWith(RoughnessSuffix))
                {
                    roughness = path;
                }
                else if (baseColour == null || name.Contains("base") || name.Contains("albedo") || name.Contains("diffuse"))
                {
                    baseColour = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                }
            }
        }

        /// <summary>
        /// URP Lit's metallic map: metal in red, smoothness in alpha. Re-baked only when a source is newer,
        /// so re-importing the folder does not churn the file.
        /// </summary>
        private static Texture2D BakeMetallicSmoothness(string folder, string id, string metallicPath, string roughnessPath)
        {
            if (metallicPath == null && roughnessPath == null)
            {
                return null;
            }

            string outPath = $"{folder}/{id}{BakedSuffix}.png";
            DateTime outTime = File.Exists(outPath) ? File.GetLastWriteTimeUtc(outPath) : DateTime.MinValue;
            bool stale = (metallicPath != null && File.GetLastWriteTimeUtc(metallicPath) > outTime)
                         || (roughnessPath != null && File.GetLastWriteTimeUtc(roughnessPath) > outTime);

            if (stale)
            {
                Texture2D metal = ReadPixels(metallicPath);
                Texture2D rough = ReadPixels(roughnessPath);
                Texture2D size = rough != null ? rough : metal;
                var output = new Texture2D(size.width, size.height, TextureFormat.RGBA32, false, true);
                var pixels = new Color[size.width * size.height];
                for (int y = 0; y < size.height; y++)
                {
                    float v = (y + 0.5f) / size.height;
                    for (int x = 0; x < size.width; x++)
                    {
                        float u = (x + 0.5f) / size.width;
                        float m = metal != null ? metal.GetPixelBilinear(u, v).r : 0f;
                        float r = rough != null ? rough.GetPixelBilinear(u, v).r : 0.5f;
                        pixels[y * size.width + x] = new Color(m, m, m, 1f - r);
                    }
                }

                output.SetPixels(pixels);
                File.WriteAllBytes(outPath, output.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(output);
                if (metal != null) UnityEngine.Object.DestroyImmediate(metal);
                if (rough != null) UnityEngine.Object.DestroyImmediate(rough);
                AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        /// <summary>Straight from the file, so the importer never has to be made readable.</summary>
        private static Texture2D ReadPixels(string path)
        {
            if (path == null)
            {
                return null;
            }

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            texture.LoadImage(File.ReadAllBytes(path));
            return texture;
        }

        private static Material WriteMaterial(string folder, string id, Texture2D baseColour, string normalPath, Texture2D baked)
        {
            string path = $"{folder}/{id}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                // Cloned from the base material rather than built from a shader looked up by name: the same
                // URP Lit every procedural piece uses, and a reference a build cannot lose.
                var template = AssetDatabase.LoadAssetAtPath<Material>(BaseMaterialPath);
                material = new Material(template) { name = id };
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BaseMap", baseColour);

            Texture2D normal = normalPath != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) : null;
            material.SetTexture("_BumpMap", normal);
            SetKeyword(material, "_NORMALMAP", normal != null);

            material.SetTexture("_MetallicGlossMap", baked);
            SetKeyword(material, "_METALLICSPECGLOSSMAP", baked != null);
            material.SetFloat("_SmoothnessTextureChannel", 0f);
            material.SetFloat("_Smoothness", baked != null ? 1f : 0.3f);
            material.SetFloat("_Metallic", 0f);

            EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject WritePrefab(string folder, string id, GameObject model, Material material)
        {
            string path = $"{folder}/{id}.prefab";
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                instance.name = id;
                foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    var slots = new Material[Mathf.Max(1, renderer.sharedMaterials.Length)];
                    for (int i = 0; i < slots.Length; i++)
                    {
                        slots[i] = material;
                    }

                    renderer.sharedMaterials = slots;
                }

                foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
                {
                    UnityEngine.Object.DestroyImmediate(collider);
                }

                return PrefabUtility.SaveAsPrefabAsset(instance, path);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        // ---------------------------------------------------------------------------------------------------

        private static void SetKeyword(Material material, string keyword, bool on)
        {
            if (on)
            {
                material.EnableKeyword(keyword);
            }
            else
            {
                material.DisableKeyword(keyword);
            }
        }

        private static bool IsUnderModels(string path) =>
            path != null && path.StartsWith(ModelsRoot, StringComparison.Ordinal);

        private static bool IsGenerated(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            string extension = Path.GetExtension(path).ToLowerInvariant();
            return extension == ".mat" || extension == ".prefab" || name.EndsWith(BakedSuffix);
        }

        /// <summary>The first folder under Art/Models: Art/Models/WaterCooler/anything/below → WaterCooler.</summary>
        private static string IdOf(string path)
        {
            string rest = path.Substring(ModelsRoot.Length);
            int slash = rest.IndexOf('/');
            return slash > 0 ? rest.Substring(0, slash) : null;
        }
    }
}
#endif
