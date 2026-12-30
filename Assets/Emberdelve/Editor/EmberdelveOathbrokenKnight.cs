#if UNITY_EDITOR
using System;
using System.Linq;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    public static class EmberdelveOathbrokenKnight
    {
        public const string ModelFolder = "Assets/Emberdelve/Art/Models/Original/OathbrokenKnight";
        public const string ModelPath = ModelFolder + "/OathbrokenKnight-GreatSword.fbx";
        public const string ResourceFolder = "Assets/Emberdelve/Resources/Emberdelve/Developer";
        public const string EnemyPath = ResourceFolder + "/Enemy_OathbrokenKnight.asset";
        public const string PrefabPath = ModelFolder + "/OathbrokenKnight-AnimationStudy.prefab";

        private const float Telegraph = .38f;
        private const float Radius = .105f;
        private static readonly string[] States = { "Idle", "Advance", "Retreat", "Aggro", "Attack", "Spin", "Heavy", "Hit", "Death" };
        // Active windows in normalised clip time, measured on the Mixamo clips from the blade tip speed and
        // position relative to the root (29 Nov). Slash: the tip passes in front from the knight's left to his right
        // at 19-27 m/s. High Spin: the front-left pass at .214 through the full turn to the low finish at .665.
        // Casting: the overhead drop from .465 to .500, when the tip is still 0.21 m above the floor. A window that
        // reaches the floor (.507) makes the authority recoil the swing off the level and cuts the planted-blade
        // recovery short (in Play on 29 Nov the swing ended 0.7 s after contact instead of after 2.35 s).
        private static readonly Vector2[] Contact =
        {
            new Vector2(.430f, .560f),
            new Vector2(.214f, .665f),
            new Vector2(.465f, .500f)
        };
        // Owner request, 30 Nov: High Spin plays at half speed and is a two-stroke combo. The second stroke starts
        // at clip time .55, between the eye-level circle and the raise into the downward cut.
        private static readonly float[] Slow = { 1f, 2f, 1f };
        private static readonly float[][] SecondStrokes = { new float[0], new[] { .55f }, new float[0] };
        // Owner choice, 30 Nov: High Spin starts farther out. Its lunge carries the left toes 1.67 m ahead of the root,
        // so nearer than 2.05 m (toes + the player's 0.34 m capsule + 4 cm; the knight halts about 2.10 m out) he makes another attack instead; the eye-level
        // circle reaches about 2.0 m along the line to the target plus the target's own width, so it starts by 2.25 m.
        private static readonly Vector2[] StartDistance = { Vector2.zero, new Vector2(2.05f, 2.25f), Vector2.zero };
        private static readonly SwingKind[] Kinds =
        {
            SwingKind.HorizontalLeftToRight, SwingKind.HorizontalRightToLeft, SwingKind.Overhead
        };

        [MenuItem("Emberdelve/Art/Rebuild Oathbroken Knight Animation Study")]
        public static void Rebuild()
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null) throw new InvalidOperationException("Import the fitted Oathbroken Knight FBX first.");
            if (!AssetDatabase.IsValidFolder(ResourceFolder))
                AssetDatabase.CreateFolder("Assets/Emberdelve/Resources/Emberdelve", "Developer");

            var takes = importer.defaultClipAnimations;
            var assigned = States.Select(state =>
            {
                var take = takes.Single(candidate => candidate.takeName.Split('|').Last() == state);
                take.name = state;
                take.loopTime = state == "Idle" || state == "Advance" || state == "Retreat";
                take.loopPose = take.loopTime;
                take.keepOriginalOrientation = true;
                take.keepOriginalPositionY = true;
                take.keepOriginalPositionXZ = true;
                take.lockRootRotation = true;
                take.lockRootHeightY = true;
                take.lockRootPositionXZ = true;
                return take;
            }).ToArray();

            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.optimizeGameObjects = false;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.clipAnimations = assigned;
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), TrailMaterialName), BuildTrailMaterial());
            importer.SaveAndReimport();
            var clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
                .ToDictionary(clip => clip.name);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var weapon = GetOrCreate<WeaponData>(ModelFolder + "/Weapon_OathbrokenGreatSword.asset");
            weapon.weaponId = "oathbroken_greatsword";
            weapon.displayName = "Oathbroken Greatsword";
            weapon.damageType = DamageType.Physical;
            weapon.baseDamage = 24f;
            weapon.hitSphereRadius = Radius;
            weapon.reach = 2.45f;
            weapon.cooldown = .8f;
            weapon.impactPower = 3f;
            weapon.swingPatterns = new SwingPatternData[Contact.Length];
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, preview);
                instance.name = "OathbrokenKnightVisual";
                var animator = instance.GetComponent<Animator>();
                if (animator == null || animator.avatar == null || !animator.avatar.isValid)
                    throw new InvalidOperationException("The fitted model has no valid Generic avatar.");

                var bones = instance.GetComponentsInChildren<Transform>();
                Transform bladeBase = bones.Single(bone => bone.name == "BladeBase");
                Transform bladeTip = bones.Single(bone => bone.name == "BladeTip");
                for (int variant = 0; variant < Contact.Length; variant++)
                {
                    string state = OathbrokenKnightVisual.AttackState(variant);
                    weapon.swingPatterns[variant] = Bake(
                        instance, bladeBase, bladeTip, weapon, clips[state], variant, Contact[variant]);
                }

                var controller = BuildController(clips);
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                clips["Idle"].SampleAnimation(instance, 0f);
                // The baked blade trail leaves the sword's rest bounds during a strike, and it is light, not a body.
                var trail = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == TrailMaterialName);
                trail.updateWhenOffscreen = true;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.skinnedMotionVectors = false;
                AddHitVolumes(bones);
                var visual = instance.AddComponent<OathbrokenKnightVisual>();
                var serialized = new SerializedObject(visual);
                SerializedProperty windows = serialized.FindProperty("contactWindows");
                windows.arraySize = Contact.Length;
                for (int i = 0; i < Contact.Length; i++)
                    windows.GetArrayElementAtIndex(i).vector2Value = Contact[i];
                serialized.FindProperty("hitSeconds").floatValue = clips["Hit"].length;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath, out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save the greatsword preview prefab.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }

            var enemy = GetOrCreate<EnemyData>(EnemyPath);
            enemy.enemyId = EnemyData.OathbrokenKnightId;
            enemy.displayName = "Oathbroken Knight";
            enemy.maxHealth = 115;
            enemy.attackWeapon = weapon;
            enemy.attackRange = 2.15f;
            enemy.attackWindup = Telegraph;
            enemy.attackCooldown = 1.15f;
            enemy.wakeDurationOverride = clips["Aggro"].length;
            enemy.patrolSpeed = 0f;
            enemy.chaseSpeed = 1.23f;
            // Owner decision, 30 Nov: the knight never backs away from a player who walks into him.
            enemy.meleeRetreatDistance = 0f;
            enemy.meleeRetreatSpeed = 0f;
            Save(weapon);
            Save(enemy);
            // The tabard's cloth grid lives on the saved prefab, so every rebuild bakes it again.
            EmberdelveMobCloth.BakeOathbrokenTabard();
            Debug.Log($"[Oathbroken Knight] 8 Mixamo states and the original death clip; aggro {enemy.wakeDurationOverride:F2}s.");
        }

        private static AnimatorController BuildController(System.Collections.Generic.IReadOnlyDictionary<string, AnimationClip> clips)
        {
            const string path = ModelFolder + "/OathbrokenKnight-GreatSword.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path)
                ?? AnimatorController.CreateAnimatorControllerAtPath(path);
            var machine = controller.layers[0].stateMachine;
            foreach (string stateName in States)
            {
                var state = machine.states.SingleOrDefault(node => node.state.name == stateName).state ?? machine.AddState(stateName);
                state.motion = clips[stateName];
                if (stateName == "Idle") machine.defaultState = state;
                Save(state);
            }
            Save(machine);
            Save(controller);
            return controller;
        }

        private static SwingPatternData Bake(GameObject body, Transform bladeBase, Transform bladeTip,
            WeaponData weapon, AnimationClip clip, int variant, Vector2 contact)
        {
            var pattern = GetOrCreate<SwingPatternData>(ModelFolder + "/Swing_" + clip.name + ".asset");
            pattern.patternId = "oathbroken_" + clip.name.ToLowerInvariant();
            pattern.kind = Kinds[variant];
            pattern.enemyStartDistance = StartDistance[variant];
            pattern.damageMultiplier = variant == 0 ? 1f : variant == 1 ? 1.3f : 1.55f;
            pattern.impactPowerScale = variant == 0 ? 1f : variant == 1 ? 1.25f : 1.5f;
            float length = clip.length * Slow[variant];
            pattern.windupTime = Mathf.Max(0f, length * contact.x - Telegraph);
            pattern.activeTime = length * (contact.y - contact.x);
            pattern.recoveryTime = length * (1f - contact.y);
            pattern.strikeStarts = SecondStrokes[variant].Select(t => Mathf.InverseLerp(contact.x, contact.y, t)).ToArray();
            pattern.wallRecoilTime = .56f;
            pattern.sweepRadius = Radius;
            Vector3 origin = Vector3.up * EnemyAgent.AttackEyeHeight;
            int samples = Mathf.CeilToInt(pattern.activeTime * 90f) + 1;
            var keys = new SwingKey[samples];
            float farthest = 0f;
            float bladeLength = 0f;
            float yaw = 0f;
            for (int i = 0; i < samples; i++)
            {
                float step = (float)i / (samples - 1);
                clip.SampleAnimation(body, clip.length * Mathf.Lerp(contact.x, contact.y, step));
                Vector3 guard = body.transform.InverseTransformPoint(bladeBase.position) - origin;
                Vector3 tip = body.transform.InverseTransformPoint(bladeTip.position) - origin;
                Vector3 blade = tip - guard;
                Vector3 direction = blade.normalized;
                float nextYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                yaw = i == 0 ? nextYaw : yaw + Mathf.DeltaAngle(yaw, nextYaw);
                float pitch = -Mathf.Asin(direction.y) * Mathf.Rad2Deg;
                keys[i] = new SwingKey(step, guard, yaw, pitch);
                farthest = Mathf.Max(farthest, tip.magnitude + Radius);
                bladeLength = blade.magnitude;
            }
            pattern.keys = keys;
            pattern.reachScale = farthest / (weapon.reach + weapon.hitSphereRadius);
            pattern.reachInset = farthest - Radius - bladeLength;
            clip.SampleAnimation(body, 0f);
            Vector3 hand = body.transform.InverseTransformPoint(bladeBase.position);
            Vector3 resting = (body.transform.InverseTransformPoint(bladeTip.position) - hand).normalized;
            pattern.restBase = hand - origin;
            pattern.restYaw = Mathf.Atan2(resting.x, resting.z) * Mathf.Rad2Deg;
            pattern.restPitch = -Mathf.Asin(resting.y) * Mathf.Rad2Deg;
            if (!pattern.Validate(out string reason)) throw new InvalidOperationException(pattern.patternId + " " + reason);
            Save(pattern);
            return pattern;
        }

        /// <summary>
        /// Damage zones that follow the animated bones, so the spin, the lunge and the hit reaction move them with
        /// the body. EnemyAgent picks these up instead of its static humanoid layout; melee sweeps and projectiles
        /// both test them. Sizes come from the armour bounds in the idle pose (helm 0.40 m wide, cuirass 0.54 m).
        /// </summary>
        private static void AddHitVolumes(Transform[] bones)
        {
            Transform Bone(string name) => bones.Single(bone => bone.name == name);
            Transform head = Bone("Head"), neck = Bone("Neck"), chest = Bone("Chest"), spine = Bone("Spine"), hips = Bone("Hips");
            Add(head, HitLocation.Head, "Head", head.position + Vector3.up * .10f, head.position + Vector3.up * .10f, .165f);
            Add(chest, HitLocation.Body, "Chest", spine.position + Vector3.up * .06f, Vector3.Lerp(chest.position, neck.position, .55f), .23f);
            Add(hips, HitLocation.Body, "Pelvis", hips.position - Vector3.up * .04f, hips.position + Vector3.up * .06f, .19f);
            foreach (string side in new[] { "_L", "_R" })
            {
                Transform upper = Bone("UpperArm" + side), lower = Bone("LowerArm" + side), hand = Bone("Hand" + side);
                Transform thigh = Bone("UpperLeg" + side), shin = Bone("LowerLeg" + side), foot = Bone("Foot" + side), toes = Bone("Toes" + side);
                Add(upper, HitLocation.Arms, "UpperArm" + side, upper.position, lower.position, .085f);
                Add(lower, HitLocation.Arms, "LowerArm" + side, lower.position, hand.position, .07f);
                Add(hand, HitLocation.Hands, "Hand" + side, hand.position, hand.position, .07f);
                Add(thigh, HitLocation.Legs, "UpperLeg" + side, thigh.position, shin.position, .105f);
                Add(shin, HitLocation.Legs, "LowerLeg" + side, shin.position, foot.position + Vector3.up * .05f, .08f);
                Add(foot, HitLocation.Feet, "Foot" + side, foot.position, toes.position, .07f);
            }
        }

        private static void Add(Transform bone, HitLocation location, string name, Vector3 worldA, Vector3 worldB, float radius)
        {
            var holder = new GameObject("Hit_" + name);
            holder.transform.SetParent(bone, false);
            holder.AddComponent<SceneHitVolume>().Configure(location, bone.InverseTransformPoint(worldA), bone.InverseTransformPoint(worldB), radius);
        }

        /// <summary>Name of the baked trail ribbon and of its material in the FBX (greatsword_mixamo.py).</summary>
        public const string TrailMaterialName = "Blade trail";
        public const string TrailMaterialPath = ModelFolder + "/OathbrokenKnight-BladeTrail.mat";

        /// <summary>
        /// The blade trail (owner request and reference clip, 30 Nov): a translucent pale ribbon. Its colour and the fade along
        /// the tail are baked into the ribbon's vertex colours; the material only blends them over the scene, unlit and two-sided.
        /// </summary>
        private static Material BuildTrailMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) throw new InvalidOperationException("The blade trail needs the URP Particles/Unlit shader.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(TrailMaterialPath);
            if (material == null)
            {
                material = new Material(shader) { name = "OathbrokenKnight-BladeTrail" };
                AssetDatabase.CreateAsset(material, TrailMaterialPath);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static T GetOrCreate<T>(string path) where T : ScriptableObject
        {
            T value = AssetDatabase.LoadAssetAtPath<T>(path);
            if (value != null) return value;
            value = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(value, path);
            return value;
        }

        private static void Save(UnityEngine.Object asset)
        {
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }
    }
}
#endif
