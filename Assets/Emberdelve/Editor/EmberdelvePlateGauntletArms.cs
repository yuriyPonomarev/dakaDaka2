#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// First-person arms per player class: plate gauntlets (warrior), fingerless leather gloves (archer) and velvet mage gloves
    /// (mage). Each mesh is authored in Blender (Tools/Art/FirstPersonHands/build.py) and fitted onto the Crypt Delver skeleton
    /// (fit_crypt_delver.py with the glove set). For each variant this builder copies the Crypt Delver arms prefab (avatar,
    /// controller, grips and driver settings stay), moves its finger joints to the authored knuckles, rebinds the authored mesh to
    /// its bones and turns off the worn-glove overlay (the gloves are part of the mesh). Install writes the class table and the
    /// default arms of the WeaponViewModelSet. The Crypt Delver prefab itself is not changed.
    /// </summary>
    public sealed class EmberdelvePlateGauntletArms : AssetPostprocessor
    {
        public sealed class Variant
        {
            public string classId, folder, stem, materialPrefix;
            public string Source => "SourceArt/Original/FirstPersonHands/" + stem + ".fbx";
            public string ModelPath => folder + "/" + stem + ".fbx";
            public string MeshPath => folder + "/" + stem + ".asset";
            public string PrefabPath => folder + "/" + stem + ".prefab";
        }

        private const string ModelsRoot = "Assets/Emberdelve/Art/Models/FirstPerson/";
        public const string MaterialFolder = EmberdelveFirstPersonArms.MaterialFolder;
        public static readonly Variant Plate = new Variant { classId = "warrior", folder = ModelsRoot + "PlateGauntlets", stem = "PlateGauntletArms", materialPrefix = "PlateGauntlet_" };
        public static readonly Variant Leather = new Variant { classId = "archer", folder = ModelsRoot + "LeatherGloves", stem = "LeatherGloveArms", materialPrefix = "LeatherGlove_" };
        public static readonly Variant Velvet = new Variant { classId = "mage", folder = ModelsRoot + "VelvetGloves", stem = "VelvetGloveArms", materialPrefix = "VelvetGlove_" };
        public static readonly Variant[] Variants = { Plate, Leather, Velvet };
        public const string PrefabPath = ModelsRoot + "PlateGauntlets/PlateGauntletArms.prefab";

        private static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Little" };
        private static readonly string[] Segments = { "Proximal", "Intermediate", "Distal" };

        // Blender material values (linear base colour, roughness, metallic).
        private static readonly Dictionary<string, (Color color, float roughness, float metallic)> Looks =
            new Dictionary<string, (Color, float, float)>
            {
                { "FP_Skin", (new Color(0.70f, 0.50f, 0.40f), 0.62f, 0f) },
                { "FP_Nail", (new Color(0.80f, 0.63f, 0.56f), 0.40f, 0f) },
                { "FP_Iron", (new Color(0.46f, 0.46f, 0.47f), 0.42f, 0.92f) },
                { "FP_LeatherDark", (new Color(0.10f, 0.07f, 0.05f), 0.72f, 0f) },
                { "FP_Leather", (new Color(0.33f, 0.19f, 0.10f), 0.62f, 0f) },
                { "FP_LeatherPanel", (new Color(0.22f, 0.12f, 0.06f), 0.55f, 0f) },
                { "FP_Brass", (new Color(0.66f, 0.48f, 0.20f), 0.38f, 1f) },
                { "FP_Velvet", (new Color(0.15f, 0.018f, 0.045f), 0.90f, 0f) },
                { "FP_Gold", (new Color(1.0f, 0.77f, 0.34f), 0.36f, 1f) },
                { "FP_SilkLining", (new Color(0.62f, 0.50f, 0.28f), 0.42f, 0f) },
                { "FP_Sapphire", (new Color(0.10f, 0.26f, 0.78f), 0.08f, 0f) },
            };

        private void OnPreprocessModel()
        {
            if (!Variants.Any(v => v.ModelPath == assetPath)) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            importer.importAnimation = false;
            importer.isReadable = true;
            importer.optimizeGameObjects = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }

        [MenuItem("Emberdelve/Visual/Build Class Glove Arms")]
        public static void MenuBuild() { Debug.Log("[ClassGloveArms] " + Build(true)); }

        /// <summary>Builds the three class arms; install points the WeaponViewModelSet's class table (and default: plate) at them.</summary>
        public static string Build(bool install)
        {
            var report = Variants.Select(v => v.stem + ": " + Build(v)).ToList();
            if (install)
            {
                WeaponViewModelSet set = WeaponViewModelSet.Load();
                set.armsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Plate.PrefabPath);
                set.classArms = Variants.Select(v => new WeaponViewModelSet.ClassArms
                    { classId = v.classId, prefab = AssetDatabase.LoadAssetAtPath<GameObject>(v.PrefabPath) }).ToArray();
                EditorUtility.SetDirty(set);
                AssetDatabase.SaveAssets();
                report.Add("installed: default plate; " + string.Join(", ", Variants.Select(v => v.classId + " -> " + v.stem)));
            }
            return string.Join("\n", report);
        }

        public static string Build(Variant variant)
        {
            if (!File.Exists(variant.Source)) throw new FileNotFoundException(variant.Source);
            EmberdelveVisualSetup.EnsureFolder(variant.folder);
            File.Copy(variant.Source, variant.ModelPath, true);
            AssetDatabase.ImportAsset(variant.ModelPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(variant.ModelPath);
            if (model == null) throw new InvalidOperationException("Import failed: " + variant.ModelPath);

            GameObject ours = Object.Instantiate(model);
            GameObject root = PrefabUtility.LoadPrefabContents(EmberdelveMeshyCharacter.ArmsPrefab);
            try
            {
                SkinnedMeshRenderer source = ours.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
                SkinnedMeshRenderer target = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
                Dictionary<string, Transform> ourBones = ByName(ours);
                Dictionary<string, Transform> theirBones = ByName(root);

                // The two skeletons share their body joints; only the finger joints differ. Map ours onto theirs.
                Matrix4x4 map = Frame(theirBones) * Frame(ourBones).inverse;
                float worst = 0f;
                int compared = 0;
                foreach (var pair in ourBones)
                {
                    if (IsFinger(pair.Key) || !theirBones.TryGetValue(pair.Key, out Transform other)) continue;
                    worst = Mathf.Max(worst, (map.MultiplyPoint3x4(pair.Value.position) - other.position).magnitude);
                    compared++;
                }
                if (compared < 10 || worst > 0.01f)
                    throw new InvalidOperationException($"Skeletons do not line up: {compared} joints, worst {worst * 1000f:0.0} mm.");

                // Vertices in world space at the authored rest pose (linear blend skinning with the import's bind poses).
                Mesh src = source.sharedMesh;
                Vector3[] v = src.vertices, n = src.normals;
                BoneWeight[] w = src.boneWeights;
                Matrix4x4[] skin = source.bones.Select((b, i) => b.localToWorldMatrix * src.bindposes[i]).ToArray();
                var world = new Vector3[v.Length];
                var worldNormals = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    Matrix4x4 m = Blend(skin, w[i]);
                    world[i] = map.MultiplyPoint3x4(m.MultiplyPoint3x4(v[i]));
                    worldNormals[i] = map.MultiplyVector(m.MultiplyVector(n[i])).normalized;
                }

                // Move the prefab's finger joints to the authored knuckles (rotations stay: the avatar and the grip poses drive them).
                int moved = 0;
                foreach (string side in new[] { "Left", "Right" })
                    foreach (string segment in Segments)
                        foreach (string digit in Digits)
                        {
                            string name = side + digit + segment;
                            if (ourBones.TryGetValue(name, out Transform a) && theirBones.TryGetValue(name, out Transform b))
                            {
                                b.position = map.MultiplyPoint3x4(a.position);
                                moved++;
                            }
                        }

                // Rebind to the prefab bones in their saved pose.
                var bones = target.bones.ToList();
                var index = new Dictionary<string, int>();
                for (int i = 0; i < bones.Count; i++) if (bones[i] != null && !index.ContainsKey(bones[i].name)) index[bones[i].name] = i;
                int Remap(int ourIndex)
                {
                    string name = source.bones[ourIndex].name;
                    if (index.TryGetValue(name, out int found)) return found;
                    if (!theirBones.TryGetValue(name, out Transform bone)) throw new InvalidOperationException("No bone " + name);
                    bones.Add(bone);
                    return index[name] = bones.Count - 1;
                }
                var weights = w.Select(x => new BoneWeight
                {
                    boneIndex0 = Remap(x.boneIndex0), weight0 = x.weight0, boneIndex1 = Remap(x.boneIndex1), weight1 = x.weight1,
                    boneIndex2 = Remap(x.boneIndex2), weight2 = x.weight2, boneIndex3 = Remap(x.boneIndex3), weight3 = x.weight3,
                }).ToArray();
                Matrix4x4 toLocal = target.transform.worldToLocalMatrix;

                Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(variant.MeshPath);
                if (mesh == null)
                {
                    mesh = new Mesh();
                    AssetDatabase.CreateAsset(mesh, variant.MeshPath);
                }
                mesh.Clear();
                mesh.name = variant.stem;
                mesh.indexFormat = v.Length > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.vertices = world.Select(p => toLocal.MultiplyPoint3x4(p)).ToArray();
                mesh.normals = worldNormals.Select(d => toLocal.MultiplyVector(d).normalized).ToArray();
                mesh.uv = src.uv;
                mesh.boneWeights = weights;
                mesh.bindposes = bones.Select(b => b.worldToLocalMatrix * target.transform.localToWorldMatrix).ToArray();
                mesh.subMeshCount = src.subMeshCount;
                var materials = new Material[src.subMeshCount];
                Material[] imported = source.sharedMaterials;
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    mesh.SetTriangles(src.GetTriangles(s), s);
                    string key = s < imported.Length && imported[s] != null ? imported[s].name : "";
                    materials[s] = EnsureMaterial(key, variant.materialPrefix);
                }
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                EditorUtility.SetDirty(mesh);

                target.bones = bones.ToArray();
                target.sharedMesh = mesh;
                target.sharedMaterials = materials;
                target.localBounds = mesh.bounds;
                target.gameObject.name = variant.stem;
                // The gloves are modelled into the arms: an equipped glove item must not be drawn over them in first person.
                var driver = new SerializedObject(root.GetComponent<FirstPersonArmsDriver>());
                driver.FindProperty("drawWornGloves").boolValue = false;
                driver.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, variant.PrefabPath);
                AssetDatabase.SaveAssets();
                return $"joints compared {compared}, worst {worst * 1000f:0.00} mm; finger joints moved {moved}; " +
                       $"triangles {mesh.triangles.Length / 3}, vertices {mesh.vertexCount}, materials {string.Join("/", materials.Select(m => m.name))}";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
                Object.DestroyImmediate(ours);
            }
        }

        private static bool IsFinger(string name) => Digits.Any(d => name.Contains(d)) && Segments.Any(s => name.EndsWith(s));

        private static Dictionary<string, Transform> ByName(GameObject root)
        {
            var map = new Dictionary<string, Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (!map.ContainsKey(t.name)) map.Add(t.name, t);
            return map;
        }

        /// <summary>Similarity frame of a humanoid skeleton: origin at the hips, x across the hands, y toward the head, scale = hand span.</summary>
        private static Matrix4x4 Frame(Dictionary<string, Transform> bones)
        {
            Vector3 origin = bones["Hips"].position;
            Vector3 x = bones["LeftHand"].position - bones["RightHand"].position;
            float span = x.magnitude;
            x /= span;
            Vector3 up = bones["Head"].position - origin;
            up = (up - Vector3.Dot(up, x) * x).normalized;
            return Matrix4x4.TRS(origin, Quaternion.LookRotation(Vector3.Cross(x, up), up), Vector3.one * span);
        }

        private static Matrix4x4 Blend(Matrix4x4[] skin, BoneWeight w)
        {
            Matrix4x4 m = new Matrix4x4();
            void Add(int i, float weight)
            {
                if (weight <= 0f) return;
                for (int k = 0; k < 16; k++) m[k] += skin[i][k] * weight;
            }
            Add(w.boneIndex0, w.weight0);
            Add(w.boneIndex1, w.weight1);
            Add(w.boneIndex2, w.weight2);
            Add(w.boneIndex3, w.weight3);
            return m;
        }

        /// <summary>64 px point-filtered base map: the material colour with a per-pixel value grit, as on the study assets.</summary>
        private static Texture2D EnsureGrit(string path, Color colour, int seed)
        {
            const int size = 64;
            var random = new System.Random(seed);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                float k = 0.90f + (float)random.NextDouble() * 0.14f;
                pixels[i] = new Color(colour.r * k, colour.g * k, colour.b * k, 1f);
            }
            texture.SetPixels32(pixels);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.sRGBTexture = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material EnsureMaterial(string name, string prefix)
        {
            if (!Looks.TryGetValue(name, out var look)) throw new InvalidOperationException("Unknown authored material '" + name + "'.");
            string asset = prefix + name.Replace("FP_", "");
            string path = MaterialFolder + "/" + asset + ".mat";
            Texture2D texture = EnsureGrit(MaterialFolder + "/" + asset + ".png", look.color.gamma, name.Aggregate(17, (h, c) => h * 31 + c));
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Emberdelve/Lit Speckle"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.name = asset;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 1f - look.roughness);
            material.SetFloat("_Metallic", look.metallic);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
#endif
