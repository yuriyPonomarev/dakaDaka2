using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Meshy-generated player weapons (25 November 2026): short sword, rapier, two-handed sword and crossbow. Source downloads, prompts,
    /// task IDs and hashes live in SourceArt/AI/Meshy/PlayerWeapons/manifest.json; the FBX and PBR maps here are byte copies of them.
    /// Import: readable mesh (the weapon normaliser measures it), no imported materials, no animation. Material: URP Lit with the
    /// Meshy base color and normal map and a metallic/smoothness map packed from the metallic and roughness maps (smoothness = 1 - roughness).
    /// </summary>
    public sealed class EmberdelveMeshyWeapons : AssetPostprocessor
    {
        public const string Root = "Assets/Emberdelve/Art/Models/AI/Meshy/PlayerWeapons";
        public const string ShortSwordModel = Root + "/ShortSword/ShortSword.fbx";
        public const string RapierModel = Root + "/Rapier/Rapier.fbx";
        public const string TwoHandedSwordModel = Root + "/TwoHandedSword/TwoHandedSword.fbx";
        public const string CrossbowModel = Root + "/Crossbow/Crossbow.fbx";
        public static readonly string[] Models = { ShortSwordModel, RapierModel, TwoHandedSwordModel, CrossbowModel };

        private const string PackedName = "MetallicSmoothness.png";

        public static bool IsMeshyWeapon(string assetPath) { return assetPath != null && assetPath.StartsWith(Root + "/", StringComparison.Ordinal); }

        /// <summary>Meshy player armor (EmberdelveMeshyArmor) shares this import and material path.</summary>
        public const string ArmorRoot = "Assets/Emberdelve/Art/Models/AI/Meshy/PlayerArmor";

        private static bool IsMeshyImport(string assetPath) { return IsMeshyWeapon(assetPath) || (assetPath != null && assetPath.StartsWith(ArmorRoot + "/", StringComparison.Ordinal)); }

        private void OnPreprocessModel()
        {
            if (!IsMeshyImport(assetPath)) return;
            ModelImporter importer = (ModelImporter)assetImporter;
            EmberdelveOpenGameArtImport.ApplyModelSettings(importer);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        private void OnPreprocessTexture()
        {
            if (!IsMeshyImport(assetPath)) return;
            TextureImporter importer = (TextureImporter)assetImporter;
            string file = Path.GetFileName(assetPath);
            importer.maxTextureSize = 2048;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.textureType = file == "normal.png" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = file == "base_color.png";
            importer.isReadable = file == "metallic.png" || file == "roughness.png";
            if (file == PackedName) importer.alphaSource = TextureImporterAlphaSource.FromInput;
        }

        private static string Folder(string modelPath) { return Path.GetDirectoryName(modelPath).Replace('\\', '/'); }

        public static string MaterialPath(string modelPath)
        {
            return Folder(modelPath) + "/" + Path.GetFileNameWithoutExtension(modelPath) + ".mat";
        }

        /// <summary>The URP Lit material of one Meshy weapon model; created (with its packed metallic/smoothness map) when missing.</summary>
        public static Material MaterialFor(string modelPath)
        {
            string path = MaterialPath(modelPath);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            string textures = Folder(modelPath) + "/Textures";
            string packedPath = textures + "/" + PackedName;
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath) == null) WritePacked(textures, packedPath);

            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = Path.GetFileNameWithoutExtension(path) };
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "/base_color.png"));
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "/normal.png"));
            material.SetFloat("_BumpScale", 1f);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath));
            material.SetFloat("_Smoothness", 1f);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void WritePacked(string textures, string packedPath)
        {
            Texture2D metallic = AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "/metallic.png");
            Texture2D roughness = AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "/roughness.png");
            if (metallic == null || roughness == null) throw new InvalidOperationException("Meshy weapon maps missing in " + textures);
            Color32[] metals = metallic.GetPixels32();
            Color32[] roughs = roughness.GetPixels32();
            Color32[] pixels = new Color32[metals.Length];
            for (int y = 0; y < metallic.height; y++)
                for (int x = 0; x < metallic.width; x++)
                {
                    int rx = x * roughness.width / metallic.width;
                    int ry = y * roughness.height / metallic.height;
                    byte metal = metals[y * metallic.width + x].r;
                    pixels[y * metallic.width + x] = new Color32(metal, metal, metal, (byte)(255 - roughs[ry * roughness.width + rx].r));
                }

            Texture2D packed = new Texture2D(metallic.width, metallic.height, TextureFormat.RGBA32, false, true);
            try
            {
                packed.SetPixels32(pixels);
                packed.Apply();
                File.WriteAllBytes(packedPath, packed.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(packed); }
            AssetDatabase.ImportAsset(packedPath, ImportAssetOptions.ForceSynchronousImport);
        }

        /// <summary>Creates the four materials (idempotent).</summary>
        public static void EnsureMaterials()
        {
            for (int i = 0; i < Models.Length; i++)
                if (AssetDatabase.LoadAssetAtPath<GameObject>(Models[i]) != null) MaterialFor(Models[i]);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Mirror batch review (-executeMethod): first-person stills of the Meshy blades at rest and through their first swing pattern,
        /// written to Logs/acceptance/meshy-weapons-20261125/first-person. Stills only; not a motion review.
        /// </summary>
        public static void CaptureReview()
        {
            if (Application.isBatchMode)
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Emberdelve/Scenes/Lobby.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
            const string evidence = "Logs/acceptance/meshy-weapons-20261125/first-person";
            Directory.CreateDirectory(evidence);
            var files = new System.Collections.Generic.List<string>();
            foreach (string weaponId in new[] { "ashen_short_sword", "ember_rapier", "two_handed_sword" })
            {
                var weapon = EmberdelveViewmodelPreview.FindWeapon(weaponId);
                string shield = weaponId == "ashen_short_sword" ? "emberbulwark_shield" : null;
                files.Add(EmberdelveViewmodelPreview.FirstPersonPattern(evidence + "/" + weaponId + "-rest.png", weaponId, shield, null, -1f, 0f));
                Emberdelve.Data.SwingPatternData pattern = null;
                foreach (var p in weapon.swingPatterns) if (p != null) { pattern = p; break; }
                if (pattern == null) continue;
                var timing = pattern.Timing;
                float[] samples = { timing.Windup, timing.Windup + timing.Active * .5f, timing.ActiveEnd };
                for (int i = 0; i < samples.Length; i++)
                    files.Add(EmberdelveViewmodelPreview.FirstPersonPattern(evidence + "/" + weaponId + "-swing" + i + ".png", weaponId, shield, pattern, samples[i], 0f));
            }
            EmberdelveViewmodelPreview.Sheet(evidence + "/sheet.png", files, 4, 640, 360);
            Debug.Log("[Emberdelve][MeshyWeapons] review captured: " + files.Count + " frames");
        }

        /// <summary>Assigns the weapon's material to every slot of every renderer of an unpacked instance of its model.</summary>
        public static void ApplyMaterial(string modelPath, GameObject instance)
        {
            Material material = MaterialFor(modelPath);
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] materials = renderers[r].sharedMaterials;
                if (materials.Length == 0) materials = new Material[1];
                for (int m = 0; m < materials.Length; m++) materials[m] = material;
                renderers[r].sharedMaterials = materials;
            }
        }
    }
}
