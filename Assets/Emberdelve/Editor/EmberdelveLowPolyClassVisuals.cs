#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Builds the low-poly Warrior and Archer player visuals from the parts files written by
    /// Tools/Art/LowPolyPlayers/build.py (SourceArt/Original/LowPolyPlayers/&lt;Class&gt;_parts.json; the format is
    /// described in the file's "format" field). One Mesh asset and one SkinnedMeshRenderer per part, skinned to the
    /// unified human rig by bone name, so every clip and procedural pose of that rig applies unchanged.
    /// Writes only new assets; the existing class prefabs and class data are not touched.
    /// </summary>
    public static class EmberdelveLowPolyClassVisuals
    {
        public const string SourceFolder = "SourceArt/Original/LowPolyPlayers";
        public const string Art = "Assets/Emberdelve/Art/Models/LowPolyPlayers";
        public const string Folder = "Assets/Emberdelve/Resources/Emberdelve/PlayerVisuals";
        public const string ControllerFolder = "Assets/Emberdelve/Art/Models/GrimPlayers";
        public const string MaterialPath = Art + "/LowPolyPlayer.mat";
        public const string CharacterShader = "DakaDaka/Low Poly Character";
        public const string CryptShader = "DakaDaka/Crypt Demo/Faceted Surface";

        /// <summary>
        /// False: the material uses LowPolyCharacter.shader (grain fixed to the rest pose, URP lights and shadows).
        /// True: it uses the crypt demo's Faceted Surface shader as it is. The meshes are the same for both.
        /// </summary>
        public const bool UseCryptShader = false;

        public static readonly string[] Classes = { "Warrior", "Archer" };

        /// <summary>Name prefixes EquippedArmorView relies on; "Body" and "QuiverBack" are always visible.</summary>
        static readonly string[] Prefixes =
        {
            "Body", "QuiverBack", "Hood", "GreatHelm", "Cuirass", "Shoulder", "Tabard", "Belt", "Bracer", "Glove", "Gauntlet",
            "Trouser", "LegArmor", "Boot", "Greave", "Cloak"
        };

        [Serializable]
        class PartsFile
        {
            public string format;
            public string character;
            public Part[] parts;
            public FitBone[] fitting;
        }

        [Serializable]
        class FitBone
        {
            public string name;
            public float[] point, turn;
        }

        [Serializable]
        class Part
        {
            public string name;
            public string[] bones;
            public float[] v, n, c, a, ww;
            public int[] t, wi;
        }

        [MenuItem("Emberdelve/Visual/Build Low-Poly Player Visuals")]
        public static void BuildBatch()
        {
            EmberdelveVisualSetup.EnsureFolder(Art);
            EmberdelveVisualSetup.EnsureFolder(Folder);
            Material material = PlayerMaterial();
            Saved.Clear();
            foreach (string className in Classes) Build(className, material);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            VerifySavedMeshes();
        }

        /// <summary>Path and vertex count of every part mesh written by this build.</summary>
        static readonly List<(string Path, int Vertices, int Indices)> Saved = new List<(string, int, int)>();

        /// <summary>
        /// Reads every part mesh back from disk. A mesh replaced with EditorUtility.CopySerialized was once saved with
        /// its indices but no vertex buffer (m_VertexCount 0), so the characters drew nothing in the game.
        /// </summary>
        static void VerifySavedMeshes()
        {
            foreach (var (path, vertices, indices) in Saved)
            {
                var loaded = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (loaded != null) Resources.UnloadAsset(loaded);
                loaded = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                int read = loaded != null ? loaded.vertexCount : -1;
                int readIndices = loaded != null ? (int)loaded.GetIndexCount(0) : -1;
                if (read != vertices || readIndices != indices)
                    throw new InvalidOperationException("Low-poly players: " + path + " reads back with " + read + " vertices and " + readIndices +
                                                        " indices, expected " + vertices + " and " + indices + ".");
            }
            Debug.Log("[LowPolyPlayers] " + Saved.Count + " part meshes read back from disk with all their vertices.");
        }

        static Material PlayerMaterial()
        {
            string shaderName = UseCryptShader ? CryptShader : CharacterShader;
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException("Low-poly players: shader '" + shaderName + "' was not found.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader) { name = "LowPolyPlayer" };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
            }
            return material;
        }

        static PartsFile Load(string className)
        {
            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, SourceFolder, className + "_parts.json");
            if (!File.Exists(path))
                throw new FileNotFoundException("Low-poly players: run Tools/Art/LowPolyPlayers/build.py first; missing " + path);
            var file = JsonUtility.FromJson<PartsFile>(File.ReadAllText(path));
            if (file == null || file.parts == null || file.parts.Length == 0)
                throw new InvalidOperationException("Low-poly players: no parts in " + path);
            return file;
        }

        // A standalone fitting model. Both class controllers use the same avatar and strides.
        // Keep it outside Resources until a class explicitly selects this visual.
        [MenuItem("Emberdelve/Visual/Build Ragged Player")]
        public static void BuildRagged() => BuildFittingModel("Ragged");

        [MenuItem("Emberdelve/Visual/Build Ragged Warrior")]
        public static void BuildRaggedWarrior() => BuildFittingModel("RaggedWarrior");

        static void BuildFittingModel(string model)
        {
            Saved.Clear();
            Build(model, PlayerMaterial(), "Warrior", Art + "/" + model + ".prefab");
            AssetDatabase.SaveAssets();
            VerifySavedMeshes();
        }

        // The bare man worn gear goes over (Tools/Art/LowPolyPlayers/doll.py): hair, shirt and trousers are separate parts
        // named for the slots that hide them. Outside Resources until a class selects it.
        [MenuItem("Emberdelve/Visual/Build Player Doll")]
        public static void BuildPlayerDoll()
        {
            Saved.Clear();
            Build("PlayerDoll", PlayerMaterial(), "Warrior", Art + "/PlayerDoll.prefab");
            AssetDatabase.SaveAssets();
            VerifySavedMeshes();
        }

        // Rest matrices are expressed in model metres, before the Humanoid T-pose correction.
        // Apply absolute deltas to the imported rotations, then keep the original muscle axes
        // in the avatar definition. The fitting pose must not become the animation T-pose.
        static void FitWarrior(Animator animator, Dictionary<string, Transform> bones, FitBone[] fit)
        {
            if (fit == null || fit.Length == 0) throw new InvalidDataException("Rebuild RaggedWarrior with ragged.py warrior.");
            var description = animator.avatar.humanDescription;
            var rotations = bones.ToDictionary(b => b.Key, b => b.Value.rotation);
            var moved = new HashSet<string>();
            foreach (var b in fit)
            {
                if (!bones.ContainsKey(b.name) || !moved.Add(b.name) ||
                    b.point?.Length != 3 || b.turn?.Length != 4)
                    throw new InvalidDataException("Invalid RaggedWarrior bone " + b.name);
            }
            void ApplyRest()
            {
                foreach (var b in fit)
                {
                    var rotation = new Quaternion(b.turn[0], b.turn[1], b.turn[2], b.turn[3]);
                    bones[b.name].SetPositionAndRotation(new Vector3(b.point[0], b.point[1], b.point[2]), rotation * rotations[b.name]);
                }
            }
            ApplyRest();

            var skeleton = description.skeleton;
            for (int i = 0; i < skeleton.Length; ++i)
                if (moved.Contains(skeleton[i].name))
                    skeleton[i].position = bones[skeleton[i].name].localPosition;
            description.skeleton = skeleton;
            var modelName = animator.name;
            Avatar fitted;
            try
            {
                animator.name = skeleton[0].name;
                fitted = AvatarBuilder.BuildHumanAvatar(animator.gameObject, description);
            }
            finally { animator.name = modelName; }
            if (!fitted || !fitted.isHuman || !fitted.isValid)
                throw new InvalidOperationException("Failed to build RaggedWarrior humanoid.");
            fitted.name = "RaggedWarriorAvatar";
            var path = Art + "/RaggedWarriorAvatar.asset";
            var saved = AssetDatabase.LoadAssetAtPath<Avatar>(path);
            if (saved == null)
            {
                AssetDatabase.CreateAsset(fitted, path);
                saved = fitted;
            }
            else
            {
                EditorUtility.CopySerialized(fitted, saved);
                EditorUtility.SetDirty(saved);
                Object.DestroyImmediate(fitted);
            }
            animator.avatar = saved;
            // Avatar construction can restore the imported pose. Bind the mesh to the
            // fitted rest pose, including its A-pose rotations, after installing the avatar.
            ApplyRest();
            foreach (var b in fit)
                if (Vector3.Distance(bones[b.name].position, new Vector3(b.point[0], b.point[1], b.point[2])) > .0001f)
                    throw new InvalidOperationException("RaggedWarrior rest position mismatch: " + b.name);
        }

        static void Build(string className, Material material, string motionClass = null, string prefabPath = null)
        {
            motionClass ??= className;
            PartsFile file = Load(className);
            string source = EmberdelveUnifiedHuman.ModelPath;
            var sourceModel = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            if (sourceModel == null) throw new InvalidOperationException("Low-poly players: missing " + source);
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerFolder + "/" + motionClass + ".controller");
            if (controller == null)
                throw new InvalidOperationException("Low-poly players: missing " + ControllerFolder + "/" + motionClass + ".controller");

            var root = new GameObject(className + "Avatar");
            try
            {
                var model = Object.Instantiate(sourceModel, root.transform);
                model.name = "HumanModel";
                var animator = model.GetComponent<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(source).OfType<Avatar>().First(a => a.isHuman);
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.runtimeAnimatorController = controller;
                // The Animator is not evaluated here: the bind poses below are taken from the model's rest pose,
                // root at the origin, which is the pose the parts were modelled in (human_rest.json).

                var byName = new Dictionary<string, Transform>();
                foreach (Transform bone in model.GetComponentsInChildren<Transform>(true))
                    if (!byName.ContainsKey(bone.name)) byName.Add(bone.name, bone);
                if (!byName.TryGetValue("root", out Transform hips))
                    throw new InvalidOperationException("Low-poly players: the rig has no bone named 'root' (Hips).");

                if (className == "RaggedWarrior") FitWarrior(animator, byName, file.fitting);

                // the rig's own body stays in the prefab, switched off
                foreach (var original in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    original.gameObject.SetActive(false);

                var seen = new HashSet<string>();
                int triangles = 0;
                foreach (Part part in file.parts)
                {
                    if (string.IsNullOrEmpty(part.name) || !Prefixes.Any(p => part.name.StartsWith(p, StringComparison.Ordinal)))
                        throw new InvalidOperationException("Low-poly players: part '" + part.name + "' of " + className + " has no known name prefix.");
                    if (!seen.Add(part.name))
                        throw new InvalidOperationException("Low-poly players: part '" + part.name + "' of " + className + " is listed twice.");

                    var go = new GameObject(part.name);
                    go.transform.SetParent(model.transform, false);
                    var bones = new Transform[part.bones.Length];
                    for (int i = 0; i < bones.Length; i++)
                        if (!byName.TryGetValue(part.bones[i], out bones[i]))
                            throw new InvalidOperationException("Low-poly players: " + className + "/" + part.name + " needs bone '" + part.bones[i] + "', which the rig does not have.");

                    Mesh mesh = SaveMesh(BuildMesh(className, part, go.transform, bones), className + "_" + part.name);
                    var renderer = go.AddComponent<SkinnedMeshRenderer>();
                    renderer.sharedMesh = mesh;
                    renderer.bones = bones;
                    renderer.rootBone = hips;
                    renderer.sharedMaterial = material;
                    renderer.updateWhenOffscreen = true;
                    renderer.quality = SkinQuality.Bone4;
                    renderer.shadowCastingMode = ShadowCastingMode.On;
                    renderer.receiveShadows = true;
                    // bounds in the root bone's space, for when updateWhenOffscreen is turned off
                    renderer.localBounds = InSpaceOf(hips, go.transform, mesh.bounds);
                    triangles += mesh.triangles.Length / 3;
                }
                if (!seen.Contains("Body"))
                    throw new InvalidOperationException("Low-poly players: " + className + " has no 'Body' part.");

                // Same rig and the same Walk/Run clips as the class's grim body, so the same measured strides
                // (PlayerAvatar matches the gait rate to them; without the component it falls back to the skeleton default).
                var strides = root.AddComponent<Emberdelve.AI.LocomotionStrides>();
                var grim = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/" + motionClass + ".prefab");
                var grimStrides = grim != null ? grim.GetComponent<Emberdelve.AI.LocomotionStrides>() : null;
                if (grimStrides == null)
                    throw new InvalidOperationException("Low-poly players: " + Folder + "/" + motionClass + ".prefab has no LocomotionStrides to copy.");
                strides.walk = grimStrides.walk;
                strides.run = grimStrides.run;

                prefabPath ??= Folder + "/" + className + "LowPoly.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log("Low-poly players: " + prefabPath + ", " + file.parts.Length + " parts, " + triangles + " triangles, shader '" + material.shader.name + "'.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// The parts file is in Unity world space at the rest pose. Vertices go into the part transform's local space;
        /// vertex colours are stored sRGB-encoded with the surface kind in alpha (the crypt shaders' convention);
        /// the rest position goes to UV1 for the character shader's grain.
        /// </summary>
        static Mesh BuildMesh(string className, Part part, Transform partTransform, Transform[] bones)
        {
            int count = part.v.Length / 3;
            if (part.n.Length != count * 3 || part.c.Length != count * 3 || part.a.Length != count || part.wi.Length != count * 4 || part.ww.Length != count * 4)
                throw new InvalidOperationException("Low-poly players: " + className + "/" + part.name + " has arrays of different lengths.");

            Matrix4x4 toLocal = partTransform.worldToLocalMatrix;
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var colors = new Color[count];
            var rest = new List<Vector3>(count);
            var weights = new BoneWeight[count];
            for (int i = 0; i < count; i++)
            {
                var world = new Vector3(part.v[i * 3], part.v[i * 3 + 1], part.v[i * 3 + 2]);
                vertices[i] = toLocal.MultiplyPoint3x4(world);
                normals[i] = toLocal.MultiplyVector(new Vector3(part.n[i * 3], part.n[i * 3 + 1], part.n[i * 3 + 2])).normalized;
                colors[i] = new Color(Mathf.LinearToGammaSpace(part.c[i * 3]), Mathf.LinearToGammaSpace(part.c[i * 3 + 1]),
                    Mathf.LinearToGammaSpace(part.c[i * 3 + 2]), part.a[i]);
                rest.Add(world);

                float w0 = part.ww[i * 4], w1 = part.ww[i * 4 + 1], w2 = part.ww[i * 4 + 2], w3 = part.ww[i * 4 + 3];
                float sum = w0 + w1 + w2 + w3;
                if (sum <= 0f) throw new InvalidOperationException("Low-poly players: " + className + "/" + part.name + " vertex " + i + " has no weight.");
                for (int k = 0; k < 4; k++)
                {
                    int index = part.wi[i * 4 + k];
                    if (index < 0 || index >= bones.Length)
                        throw new InvalidOperationException("Low-poly players: " + className + "/" + part.name + " vertex " + i + " names bone index " + index + ".");
                }
                weights[i] = new BoneWeight
                {
                    boneIndex0 = part.wi[i * 4], weight0 = w0 / sum,
                    boneIndex1 = part.wi[i * 4 + 1], weight1 = w1 / sum,
                    boneIndex2 = part.wi[i * 4 + 2], weight2 = w2 / sum,
                    boneIndex3 = part.wi[i * 4 + 3], weight3 = w3 / sum
                };
            }
            foreach (int index in part.t)
                if (index < 0 || index >= count)
                    throw new InvalidOperationException("Low-poly players: " + className + "/" + part.name + " has a triangle index out of range.");

            var bind = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) bind[i] = bones[i].worldToLocalMatrix * partTransform.localToWorldMatrix;

            var mesh = new Mesh { name = className + "_" + part.name };
            if (count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors = colors;
            mesh.SetUVs(1, rest);
            mesh.triangles = part.t;
            mesh.boneWeights = weights;
            mesh.bindposes = bind;
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = Art + "/" + name + ".asset";
            Saved.Add((path, mesh.vertexCount, (int)mesh.GetIndexCount(0)));
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            // Copied through the Mesh API: EditorUtility.CopySerialized left the saved asset without vertices.
            existing.Clear();
            existing.indexFormat = mesh.indexFormat;
            existing.vertices = mesh.vertices;
            existing.normals = mesh.normals;
            existing.colors = mesh.colors;
            var rest = new List<Vector3>();
            mesh.GetUVs(1, rest);
            existing.SetUVs(1, rest);
            existing.triangles = mesh.triangles;
            existing.boneWeights = mesh.boneWeights;
            existing.bindposes = mesh.bindposes;
            existing.bounds = mesh.bounds;
            existing.name = name;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        static Bounds InSpaceOf(Transform target, Transform from, Bounds bounds)
        {
            Matrix4x4 m = target.worldToLocalMatrix * from.localToWorldMatrix;
            var result = new Bounds(m.MultiplyPoint3x4(bounds.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                result.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return result;
        }
    }
}
#endif
