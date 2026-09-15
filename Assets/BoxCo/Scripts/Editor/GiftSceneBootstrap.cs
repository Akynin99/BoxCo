#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using BoxCo.Data;
using UnityEditor;
using UnityEngine;

namespace BoxCo.EditorTools
{
    /// <summary>
    /// Points the gift scene config at the cat models, the way the UI bootstrap points the catalog at
    /// its screens.
    ///
    /// The models cannot be referenced by hand. An imported model's root object has a file id that the
    /// importer hashes out of the node name, and the one id a person can guess - the legacy prefab
    /// object - deserialises into something that is not a GameObject and fails the cast the moment it
    /// is instantiated. So the editor writes the references itself, from the folder, and Unity saves
    /// the ids it actually uses. Runs after every reload and repairs whatever is missing or broken; the
    /// menu item redoes the whole list on demand.
    /// </summary>
    [InitializeOnLoad]
    internal static class GiftSceneBootstrap
    {
        private const string ConfigPath = "Assets/BoxCo/Content/Config/GiftSceneConfig.asset";
        private const string ModelsFolder = "Assets/BoxCo/Content/Models";

        static GiftSceneBootstrap()
        {
            EditorApplication.delayCall += EnsureWired;
        }

        [MenuItem("BOXCO/Rewire Choir Models")]
        private static void RewireMenuItem() => Wire(force: true, log: true);

        private static void EnsureWired()
        {
            var config = AssetDatabase.LoadAssetAtPath<GiftSceneConfig>(ConfigPath);
            if (config != null && !ListIsSound(config.cats))
            {
                Wire(force: false, log: false);
            }
        }

        /// <summary>
        /// Whether every entry is a real model root. A broken reference is not null - it is a wrapper
        /// around the wrong native object - so the only honest test is to ask it for a renderer and see
        /// whether that throws.
        /// </summary>
        private static bool ListIsSound(GameObject[] cats)
        {
            if (cats == null || cats.Length == 0)
            {
                return false;
            }

            foreach (GameObject cat in cats)
            {
                try
                {
                    if (cat == null || cat.GetComponentInChildren<Renderer>(true) == null)
                    {
                        return false;
                    }
                }
                catch (System.Exception)
                {
                    return false;
                }
            }

            return true;
        }

        private static void Wire(bool force, bool log)
        {
            var config = AssetDatabase.LoadAssetAtPath<GiftSceneConfig>(ConfigPath);
            if (config == null)
            {
                if (log)
                {
                    Debug.LogError($"[BOXCO] No gift scene config at {ConfigPath}.");
                }

                return;
            }

            var models = new List<GameObject>();
            if (Directory.Exists(ModelsFolder))
            {
                string[] files = Directory.GetFiles(ModelsFolder, "*.fbx", SearchOption.AllDirectories);
                System.Array.Sort(files, System.StringComparer.Ordinal);
                foreach (string file in files)
                {
                    string path = file.Replace('\\', '/');
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (model != null)
                    {
                        models.Add(model);
                    }
                }
            }

            if (models.Count == 0)
            {
                if (log)
                {
                    Debug.LogError($"[BOXCO] No models found under {ModelsFolder}, so the choir has nobody in it.");
                }

                return;
            }

            if (!force && ListIsSound(config.cats))
            {
                return;
            }

            config.cats = models.ToArray();
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            if (log)
            {
                Debug.Log($"[BOXCO] Choir models rewired: {models.Count} cats, in folder order.");
            }
        }
    }
}
#endif
