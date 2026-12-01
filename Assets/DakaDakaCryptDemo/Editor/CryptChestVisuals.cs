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
        private const string MaterialPath = Folder + "/LowPolyChest.mat";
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

            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader) { name = "LowPolyChest" };
                material.SetFloat("_FlameScale", 0f);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }

            var entries = new ChestVisualSet.Entry[Kinds.Length];
            for (int i = 0; i < Kinds.Length; i++)
            {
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
