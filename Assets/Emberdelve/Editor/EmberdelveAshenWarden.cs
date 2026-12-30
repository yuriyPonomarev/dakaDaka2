#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.AI;
using Emberdelve.Data;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>Imports the original Blender Warden and samples its weapon for the live melee patterns.</summary>
    public static class EmberdelveAshenWarden
    {
        public const string ModelPath = "Assets/Emberdelve/Art/Models/Original/AshenWarden/AshenWarden.fbx";
        private const string ClipFolder = "Assets/Emberdelve/Art/Models/Original/AshenWarden/Clips";
        private const string AccessoryImportPath = "Assets/DakaDakaWardenAccessoryImport.fbx";
        private const string MaterialFolder = EmberdelveUndeadMaterials.Folder + "/AshenWarden";
        private const float BodyScale = EmberdelveEnemyVisualFactory.NormalHeight / 1.948f;

        private static readonly string[] States = { "Idle", "Walk", "Run", "Attack", "Overhead", "Hit", "Death" };

        private static readonly Dictionary<HumanBodyBones, string> BoneNames = new Dictionary<HumanBodyBones, string>
        {
            { HumanBodyBones.Hips, "Hips" }, { HumanBodyBones.Spine, "Spine" },
            { HumanBodyBones.Chest, "Chest" }, { HumanBodyBones.Neck, "Neck" }, { HumanBodyBones.Head, "Head" },
            { HumanBodyBones.LeftShoulder, "ShoulderL" }, { HumanBodyBones.RightShoulder, "ShoulderR" },
            { HumanBodyBones.LeftUpperArm, "UpperArmL" }, { HumanBodyBones.RightUpperArm, "UpperArmR" },
            { HumanBodyBones.LeftLowerArm, "LowerArmL" }, { HumanBodyBones.RightLowerArm, "LowerArmR" },
            { HumanBodyBones.LeftHand, "HandL" }, { HumanBodyBones.RightHand, "HandR" },
            { HumanBodyBones.LeftUpperLeg, "ThighL" }, { HumanBodyBones.RightUpperLeg, "ThighR" },
            { HumanBodyBones.LeftLowerLeg, "ShinL" }, { HumanBodyBones.RightLowerLeg, "ShinR" },
            { HumanBodyBones.LeftFoot, "FootL" }, { HumanBodyBones.RightFoot, "FootR" },
            { HumanBodyBones.LeftToes, "ToeL" }, { HumanBodyBones.RightToes, "ToeR" },
        };

        private static readonly (string Name, Color Color, float Metallic, float Smoothness)[] Surface =
        {
            ("AgedBone", new Color(.53f, .495f, .415f), 0f, .28f),
            ("ForgedIron", new Color(.22f, .24f, .24f), .64f, .52f),
            ("BlackenedSteel", new Color(.085f, .10f, .12f), .52f, .34f),
            ("TarnishedBrass", new Color(.35f, .20f, .085f), .48f, .44f),
            ("OxideRed", new Color(.22f, .032f, .024f), 0f, .28f),
            ("Hide", new Color(.10f, .052f, .029f), 0f, .28f),
            ("EyeSocket", new Color(.021f, .015f, .012f), 0f, .28f),
        };

        public static bool UsesOriginalModel(string variant) =>
            variant == "Warrior" && AssetImporter.GetAtPath(ModelPath) is ModelImporter;

        internal static AnimationClip Clip(string state) =>
            AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipFolder + "/Warden" + state + ".anim");

        private static AnimationClip ImportedClip(string state) =>
            AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().FirstOrDefault(clip => clip.name == "Warden" + state);

        [MenuItem("Emberdelve/Art/Rebuild Blender Ashen Warden")]
        public static void Rebuild()
        {
            if (!EnsureConfigured(true) || !EmberdelveEnemyVisualFactory.BuildOriginalWarrior() ||
                !EmberdelveAssetLibrary.RebuildOriginalWarriorSwings())
                throw new InvalidOperationException("Could not build the Blender Ashen Warden and both melee patterns.");
        }

        internal static bool EnsureConfigured(bool force = false)
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (importer == null || model == null) return false;

            if (!force && importer.animationType == ModelImporterAnimationType.Human &&
                Avatar()?.isValid == true && States.All(state => Clip(state) != null))
                return true;

            var rig = model.GetComponentsInChildren<Transform>(true);
            var mapped = new HashSet<string>(rig.Select(bone => bone.name));
            if (!BoneNames.Values.All(mapped.Contains))
            {
                Debug.LogError("[Ashen Warden] The FBX is missing a required bone.");
                return false;
            }

            var takes = new List<ModelImporterClipAnimation>();
            foreach (string state in States)
            {
                string take = "Warden" + state;
                var clip = importer.defaultClipAnimations.FirstOrDefault(candidate => candidate.takeName.Split('|').Last() == take);
                if (clip == null)
                {
                    Debug.LogError($"[Ashen Warden] The FBX is missing take {take}.");
                    return false;
                }

                clip.name = take;
                clip.loopTime = state == "Idle" || state == "Walk" || state == "Run";
                clip.lockRootRotation = true;
                clip.lockRootHeightY = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalOrientation = true;
                clip.keepOriginalPositionY = true;
                clip.keepOriginalPositionXZ = true;
                takes.Add(clip);
            }

            var human = importer.humanDescription;
            human.human = BoneNames.Select(pair => new HumanBone
            {
                humanName = HumanTrait.BoneName[(int)pair.Key],
                boneName = pair.Value,
                limit = new HumanLimit { useDefaultValues = true },
            }).ToArray();
            human.skeleton = rig.Select(bone => new SkeletonBone
            {
                name = bone.name, position = bone.localPosition, rotation = bone.localRotation, scale = bone.localScale,
            }).ToArray();
            human.armStretch = .05f;
            human.legStretch = .05f;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.humanDescription = human;
            importer.optimizeGameObjects = false;
            importer.importAnimation = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.clipAnimations = takes.ToArray();
            importer.SaveAndReimport();

            Avatar avatar = Avatar();
            bool ready = avatar != null && avatar.isValid && avatar.isHuman &&
                States.All(state => ImportedClip(state)?.humanMotion == true);
            if (!ready)
            {
                Debug.LogError("[Ashen Warden] Unity did not produce a valid Humanoid avatar and all seven Humanoid takes.");
                return false;
            }

            ImportAccessoryCurves();
            return true;
        }

        private static void ImportAccessoryCurves()
        {
            // The Humanoid importer drops animation on these non-human bones. Read their exact
            // transform curves from a Generic import of the same FBX and restore them on the clips.
            if (System.IO.File.Exists(AccessoryImportPath))
                throw new InvalidOperationException("The temporary Warden import path is occupied.");
            System.IO.File.Copy(ModelPath, AccessoryImportPath);
            try
            {
                AssetDatabase.ImportAsset(AccessoryImportPath, ImportAssetOptions.ForceSynchronousImport);
                var generic = (ModelImporter)AssetImporter.GetAtPath(AccessoryImportPath);
                generic.animationType = ModelImporterAnimationType.Generic;
                generic.animationCompression = ModelImporterAnimationCompression.Off;
                generic.importAnimation = true;
                generic.SaveAndReimport();
                var genericClips = AssetDatabase.LoadAllAssetsAtPath(AccessoryImportPath).OfType<AnimationClip>().ToArray();

                EmberdelveVisualSetup.EnsureFolder(ClipFolder);
                foreach (string state in States)
                {
                    var source = genericClips.FirstOrDefault(clip => clip.name.Split('|').Last() == "Warden" + state);
                    if (source == null) throw new InvalidOperationException("Missing accessory take: " + state);

                    EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(source).Where(binding =>
                        binding.path.EndsWith("/MaulGrip", StringComparison.Ordinal) ||
                        binding.path.EndsWith("/ShieldSocket", StringComparison.Ordinal)).ToArray();
                    if (bindings.Length == 0) throw new InvalidOperationException("No accessory curves in " + source.name);

                    AnimationClip combined = UnityEngine.Object.Instantiate(ImportedClip(state));
                    combined.name = "Warden" + state;
                    combined.hideFlags = HideFlags.None;
                    AnimationUtility.SetEditorCurves(combined, bindings,
                        bindings.Select(binding => AnimationUtility.GetEditorCurve(source, binding)).ToArray());
                    combined.EnsureQuaternionContinuity();

                    var existing = Clip(state);
                    if (existing == null) AssetDatabase.CreateAsset(combined, ClipFolder + "/" + combined.name + ".anim");
                    else
                    {
                        EditorUtility.CopySerialized(combined, existing);
                        UnityEngine.Object.DestroyImmediate(combined);
                    }
                }

                AssetDatabase.SaveAssets();
            }
            finally
            {
                AssetDatabase.DeleteAsset(AccessoryImportPath);
            }
        }

        private static Avatar Avatar() => AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();

        internal static Animator CreateModel(Transform parent, RuntimeAnimatorController controller, bool useGameMaterials)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = "Model";
            model.transform.SetParent(parent, false);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.transform.localScale = Vector3.one * BodyScale;

            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.avatar = Avatar();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            // The toe points forward in the authored bind pose. Keep that orientation in the agent's +Z frame.
            Transform ankle = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform toe = animator.GetBoneTransform(HumanBodyBones.LeftToes);
            if (ankle == null || toe == null) throw new InvalidOperationException("The Warden's Humanoid foot mapping is incomplete.");
            if (Vector3.Dot(toe.position - ankle.position, parent.forward) < 0f)
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            if (useGameMaterials) ApplyMaterials(model);
            return animator;
        }

        private static void ApplyMaterials(GameObject model)
        {
            EmberdelveVisualSetup.EnsureFolder(MaterialFolder);
            Shader shader = Shader.Find("Emberdelve/Lit Speckle");
            if (shader == null) throw new InvalidOperationException("URP Lit is missing.");
            var materials = new Dictionary<string, Material>();
            foreach (var surface in Surface)
            {
                string path = MaterialFolder + "/" + surface.Name + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader);
                    AssetDatabase.CreateAsset(material, path);
                }

                material.SetColor("_BaseColor", surface.Color);
                material.SetFloat("_Metallic", surface.Metallic);
                material.SetFloat("_Smoothness", surface.Smoothness);
                EditorUtility.SetDirty(material);
                materials.Add(surface.Name, material);
            }

            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(source =>
                {
                    if (source == null || !materials.TryGetValue(source.name, out Material result))
                        throw new InvalidOperationException("Unexpected Warden material: " + source?.name);
                    return result;
                }).ToArray();
            }
        }

        internal static bool TryBake(float scale, int keyCount, int variant, out SwingKey[] keys,
            out float reach, out float length, out SwingKey rest, out float activeSeconds)
        {
            keys = null;
            reach = length = activeSeconds = 0f;
            rest = default;
            var idle = Clip("Idle");
            var attack = Clip(EnemyAttackPhase.StateName(variant));
            if (idle == null || attack == null || keyCount < 2) return false;
            EnemyAttackPhase.SweepWindow(variant, out float start, out float end);

            var root = new GameObject("AshenWardenSweepBake");
            try
            {
                root.transform.localScale = Vector3.one * scale;
                Animator animator = CreateModel(root.transform, null, false);
                var bones = animator.GetComponentsInChildren<Transform>(true);
                Transform grip = bones.FirstOrDefault(bone => bone.name == "MaulGrip");
                Transform tip = bones.FirstOrDefault(bone => bone.name == "MaulTip");
                if (grip == null || tip == null) return false;

                Vector3 eye = Vector3.up * EnemyAgent.AttackEyeHeight;
                SwingKey Sample(AnimationClip clip, float time, float t)
                {
                    EmberdelveFirstPersonArms.Evaluate(animator, clip, time * clip.length);
                    Vector3 direction = (tip.position - grip.position).normalized;
                    float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                    float pitch = -Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
                    return new SwingKey(t, grip.position - eye, yaw, pitch);
                }

                rest = Sample(idle, .3f, 0f);
                length = Vector3.Distance(grip.position, tip.position);
                keys = new SwingKey[keyCount];
                for (int i = 0; i < keys.Length; i++)
                {
                    float t = i / (float)(keys.Length - 1);
                    var key = Sample(attack, Mathf.Lerp(start, end, t), t);
                    if (i > 0) key.bladeYaw = keys[i - 1].bladeYaw + Mathf.DeltaAngle(keys[i - 1].bladeYaw, key.bladeYaw);
                    keys[i] = key;
                    reach = Mathf.Max(reach, new Vector2(tip.position.x, tip.position.z).magnitude);
                }

                activeSeconds = Mathf.Round((end - start) * attack.length * EmberdelveEnemyVisualFactory.SweepPlaybackStretch * 100f) / 100f;
                return length > .2f && reach > .4f;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
#endif
