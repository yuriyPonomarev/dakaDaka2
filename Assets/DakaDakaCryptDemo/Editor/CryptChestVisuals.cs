using Emberdelve.Interaction;
using Emberdelve.Level;
using UnityEditor;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    /// <summary>
    /// The low-poly loot chests of the crypt maps (owner, 30 Nov 2026). The meshes come from Blender
    /// (Tools/Art/LootChests/build.py writes Models/Chests/*.fbx: a Body with its Lid as a child, metres, front +Z, vertex
    /// colours in the faceted shader's kinds). This builder makes one prefab per chest kind on the crypt's faceted surface
    /// material and a chest visual set that the mini-map hands to the chest spawner (ChestVisualSet.Override), so the raid
    /// keeps its own chest models. Idempotent.
    /// </summary>
    public static class CryptChestVisuals
    {
        public const string Folder = "Assets/DakaDakaCryptDemo/Models/Chests";
        public const string SetPath = Folder + "/LowPolyChestVisualSet.asset";
        private const string MaterialPrefix = "LowPolyChest_";
        private const string Shader = "DakaDaka/Crypt Demo/Faceted Surface";

        // sizeScale (owner, 1 Dec 2026: bigger, easier to notice): the small jeweler cache grows the most
        private static readonly (ChestVariant variant, string name, float scale)[] Kinds =
        {
            (ChestVariant.Supply, "SupplyChest", 1.25f),
            (ChestVariant.Ember, "EmberChest", 1.25f),
            (ChestVariant.Sealed, "SealedChest", 1.2f),
            (ChestVariant.Jeweler, "JewelerCache", 1.5f),
        };

        [MenuItem("DakaDaka/Crypt Demo/Build Low-Poly Chests")]
        public static void BuildMenu()
        {
            ChestVisualSet set = Ensure();
            Debug.Log(set != null ? "[CryptChests] chest set ready: " + SetPath : "[CryptChests] chest set NOT built (see warnings)");
        }

        /// <summary>The chest set, building prefabs and material first if needed. Null when a mesh or the shader is missing.</summary>
        public static ChestVisualSet Ensure()
        {
            Shader shader = UnityEngine.Shader.Find(Shader);
            if (shader == null) { Debug.LogWarning("[CryptChests] the faceted surface shader is not imported yet"); return null; }

            var entries = new ChestVisualSet.Entry[Kinds.Length];
            for (int i = 0; i < Kinds.Length; i++)
            {
                Material material = ChestMaterial(Kinds[i].name, shader);
                GameObject prefab = BuildPrefab(Kinds[i].name, material);
                if (prefab == null) return null;
                entries[i] = new ChestVisualSet.Entry
                {
                    variant = Kinds[i].variant, model = prefab, tint = Color.white, lidNameContains = "_Lid", frontSign = 1f, openAngle = 60f,   // owner: open lid rests 60 degrees from the base (1 Dec)
                    sizeScale = Kinds[i].scale,
                    lidPivotIsHinge = true,   // build.py puts each lid's origin on its hinge line
                };
            }

            ChestVisualSet set = AssetDatabase.LoadAssetAtPath<ChestVisualSet>(SetPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<ChestVisualSet>();
                set.entries = entries;
                AssetDatabase.CreateAsset(set, SetPath);
            }
            else
            {
                set.entries = entries;
                EditorUtility.SetDirty(set);
            }

            AssetDatabase.SaveAssets();
            return set;
        }

        /// <summary>
        /// One material per chest: the faceted shader with the chest's baked albedo (build.py writes Name_Albedo.png; the
        /// faces use the shader's textured kinds 5 and 8). Owner, 1 Dec 2026: flat colours looked like a draft.
        /// </summary>
        private static Material ChestMaterial(string name, Shader shader)
        {
            string texturePath = Folder + "/" + name + "_Albedo.png";
            if (AssetImporter.GetAtPath(texturePath) is TextureImporter textures)
            {
                bool changed = false;
                if (!textures.sRGBTexture) { textures.sRGBTexture = true; changed = true; }
                if (textures.maxTextureSize != 1024) { textures.maxTextureSize = 1024; changed = true; }
                if (textures.anisoLevel != 4) { textures.anisoLevel = 4; changed = true; }
                if (textures.alphaSource != TextureImporterAlphaSource.None) { textures.alphaSource = TextureImporterAlphaSource.None; changed = true; }
                if (changed) textures.SaveAndReimport();
            }
            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (albedo == null) Debug.LogWarning("[CryptChests] missing " + texturePath + " (run Tools/Art/LootChests/build.py)");

            string path = Folder + "/" + MaterialPrefix + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = MaterialPrefix + name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetFloat("_FlameScale", 0f);
            material.SetTexture("_Standard", albedo);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject BuildPrefab(string name, Material material)
        {
            string fbx = Folder + "/" + name + ".fbx";
            if (AssetImporter.GetAtPath(fbx) is ModelImporter importer)
            {
                bool changed = false;
                if (importer.materialImportMode != ModelImporterMaterialImportMode.None) { importer.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
                if (importer.importAnimation) { importer.importAnimation = false; changed = true; }
                if (importer.importCameras || importer.importLights) { importer.importCameras = false; importer.importLights = false; changed = true; }
                if (importer.animationType != ModelImporterAnimationType.None) { importer.animationType = ModelImporterAnimationType.None; changed = true; }
                if (importer.importNormals != ModelImporterNormals.Import) { importer.importNormals = ModelImporterNormals.Import; changed = true; }
                if (changed) importer.SaveAndReimport();
            }

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (model == null) { Debug.LogWarning("[CryptChests] missing " + fbx + " (run Tools/Art/LootChests/build.py)"); return null; }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                instance.name = name;
                foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
                return PrefabUtility.SaveAsPrefabAsset(instance, Folder + "/" + name + ".prefab");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
