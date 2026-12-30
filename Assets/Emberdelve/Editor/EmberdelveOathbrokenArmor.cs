#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Emberdelve.AI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    public static class EmberdelveOathbrokenArmor
    {
        private const string Folder = EmberdelveOathbrokenKnight.ModelFolder;
        private const string Finishes = Folder + "/Finishes";
        public const string ModelPath = Folder + "/OathbrokenKnight-Armor.fbx";
        public const string PrefabPath = EmberdelveOathbrokenKnight.ResourceFolder + "/Enemy_OathbrokenKnight_Visual.prefab";

        private static readonly (string Source, string File, bool Metal)[] FinishesByName =
        {
            ("Cuirass _ rubbed gunmetal", "cuirass", true),
            ("Blackened iron", "iron", true),
            ("Burnished edges", "edge", true),
            ("Aged brass", "brass", true),
            ("Sword steel", "sword", true),
            ("Harness leather", "leather", false),
            ("Dark lining", "lining", false),
            ("Madder linen", "cloth", false),
            ("Madder linen _ heraldic front", "heraldry", false),
        };

        [MenuItem("Emberdelve/Art/Rebuild Oathbroken Knight Armor Preview")]
        public static void Rebuild()
        {
            var shader = Shader.Find("Emberdelve/Lit Speckle");
            if (shader == null) throw new InvalidOperationException("The armor finish needs the URP Lit shader.");

            var materials = new Dictionary<string, Material>();
            foreach (var finish in FinishesByName)
                materials.Add(finish.Source, BuildFinish(shader, finish.File, finish.Metal));

            Import(ModelPath, materials, animated: false);
            Import(EmberdelveOathbrokenKnight.ModelPath, materials, animated: true);
            PreserveAnimationStudy();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, preview);
                instance.name = "OathbrokenKnightVisual";
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                if (instance.TryGetComponent(out Animator animator))
                    UnityEngine.Object.DestroyImmediate(animator);
                PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath, out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save the static Oathbroken Knight prefab.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        private static void PreserveAnimationStudy()
        {
            string study = EmberdelveOathbrokenKnight.PrefabPath;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(study) != null) return;
            var current = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (current != null && current.GetComponent<OathbrokenKnightVisual>() != null)
            {
                if (!AssetDatabase.CopyAsset(PrefabPath, study))
                    throw new InvalidOperationException("Could not preserve the existing animation study.");
                return;
            }
            EmberdelveOathbrokenKnight.Rebuild();
        }

        private static void Import(string path, Dictionary<string, Material> materials, bool animated)
        {
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                throw new InvalidOperationException($"Missing the knight model at {path}.");
            if (!animated)
            {
                importer.importAnimation = false;
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.optimizeGameObjects = false;
                importer.importTangents = ModelImporterTangents.CalculateMikk;
            }
            var remaps = importer.GetExternalObjectMap();
            bool changed = false;
            foreach (var entry in materials)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), entry.Key);
                if (remaps.TryGetValue(id, out var current) && current == entry.Value) continue;
                importer.AddRemap(id, entry.Value);
                changed = true;
            }
            if (!animated || changed)
                importer.SaveAndReimport();
        }

        private static Material BuildFinish(Shader shader, string finish, bool metal)
        {
            string path = $"{Finishes}/OK_{finish}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BaseMap", ReadTexture($"{finish}-basecolor", srgb: true));
            material.SetFloat("_Metallic", metal ? 1f : 0f);
            material.SetFloat("_Smoothness", metal ? 1f : .23f);
            if (metal)
            {
                material.SetTexture("_BumpMap", ReadTexture($"{finish}-normal", srgb: false, normal: true));
                material.SetTexture("_MetallicGlossMap", ReadTexture($"{finish}-metallic-smoothness", srgb: false));
                material.EnableKeyword("_NORMALMAP");
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static Texture2D ReadTexture(string name, bool srgb, bool normal = false)
        {
            string path = $"{Finishes}/{name}.png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException($"Missing the finish map at {path}.");
            var kind = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.sRGBTexture != srgb || importer.textureType != kind || importer.maxTextureSize != 1024)
            {
                importer.textureType = kind;
                importer.sRGBTexture = srgb;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
#endif
