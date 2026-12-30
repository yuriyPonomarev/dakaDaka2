#if UNITY_EDITOR
using System.Collections.Generic;
using Emberdelve.Combat;
using Emberdelve.AI;
using System.Linq;
using Emberdelve.Data;
using Emberdelve.Player;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    public static class WeaponContactBake
    {
        const string Root = "Assets/Emberdelve/";
        const int Steps = 32;

        public static WeaponContactPath.Library MeasureAll()
        {
            const int angles = WeaponContactPath.PitchCount;
            var output = new List<WeaponContactPath>();
            foreach (string name in new[] { "ArmingSword", "AshenShortSword", "EmberRapier", "TwoHandedSword", "PitchTorch", "UnarmedFists" })
            {
                var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(Root + "Data/Weapon_" + name + ".asset");
                var indices = new SortedSet<int>();
                foreach (var step in weapon.comboSteps) indices.Add(step.patternIndex);
                foreach (int i in weapon.riposteSwingPatterns) indices.Add(i);
                if (indices.Count == 0) indices.Add(0);
                foreach (int i in indices)
                {
                    var path = new WeaponContactPath
                    {
                        weapon = weapon.weaponId, pattern = weapon.swingPatterns[i].patternId,
                        radius = weapon.isUnarmed ? .075f : weapon.weaponId == "pitch_torch" ? .07f : .045f,
                        bases = new Vector3[(Steps + 1) * angles], tips = new Vector3[(Steps + 1) * angles]
                    };
                    for (int k = 0; k < angles; k++) Measure(weapon, weapon.swingPatterns[i], path, k, Mathf.Lerp(-85, 85, k / (angles - 1f)));
                    output.Add(path);
                }
            }
            MeasureWidow(output);
            MeasureAxes(output);
            return new WeaponContactPath.Library { paths = output.ToArray() };
        }

        // Two formerly sword-wielding enemies now use the axeman's Cleave and Sweep
        // clips in slots 0 and 1. Scale around the feet, not the attack eye.
        static void MeasureAxes(List<WeaponContactPath> output)
        {
            var axe = AssetDatabase.LoadAssetAtPath<WeaponData>(Root + "Data/Weapon_SkeletonGreatAxe.asset");
            foreach (string name in new[] { "HollowServitor", "AshenWarden" })
            {
                var enemy = AssetDatabase.LoadAssetAtPath<EnemyData>(Root + "Data/Enemy_" + name + ".asset");
                var weapon = enemy.attackWeapon;
                for (int i = 0; i < weapon.swingPatterns.Length; i++)
                {
                    var p = axe.swingPatterns[i];
                    var path = new WeaponContactPath
                    {
                        weapon = weapon.weaponId, pattern = weapon.swingPatterns[i].patternId, axeBody = true,
                        fixedAim = true, radius = p.sweepRadius * enemy.BodyScale,
                        bases = new Vector3[Steps + 1], tips = new Vector3[Steps + 1]
                    };
                    Vector3 eye = Vector3.up * EnemyAgent.AttackEyeHeight;
                    var frame = new SwingFrame(eye, Quaternion.identity);
                    for (int n = 0; n <= Steps; n++)
                    {
                        SwingGeometry.PathSegment(frame, p, p.BladeLength(axe), n / (float)Steps, out var a, out var b);
                        path.bases[n] = a * enemy.BodyScale - eye;
                        path.tips[n] = b * enemy.BodyScale - eye;
                    }
                    output.Add(path);
                }
            }
        }

        static void MeasureWidow(List<WeaponContactPath> output)
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(Root + "Data/Weapon_WidowDaggers.asset");
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Art/Models/Original/TempleWidow/TempleWidow.fbx"));
            var mesh = new Mesh();
            try
            {
                var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var hook = renderers.Single(s => s.name.StartsWith("TW_HookDagger"));
                var leaf = renderers.Single(s => s.name.StartsWith("TW_LeafDagger"));
                var clips = EmberdelveRosterEnemies.Clips(Root + "Art/Models/Original/TempleWidow/TempleWidow.fbx");
                var eye = Vector3.up * EnemyAgent.AttackEyeHeight;
                var bones = model.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith("_R") || t.name.EndsWith("_L")).ToDictionary(t => t.name, t => t);
                void Dagger(SkinnedMeshRenderer skin, string side, out Vector3 grip, out Vector3 tip)
                {
                    // Same grip frame as the original TempleWidowMCP/gear.py.
                    Vector3 centre = Vector3.zero;
                    foreach (string f in new[] { "Index", "Middle", "Ring", "Little" })
                        centre += bones[f + "1_" + side].position + bones[f + "2_" + side].position;
                    centre = Vector3.Lerp(centre / 8, bones["Hand_" + side].position, .05f);
                    skin.BakeMesh(mesh);
                    Vector3 far = centre;
                    foreach (Vector3 v in mesh.vertices)
                    {
                        Vector3 point = skin.transform.TransformPoint(v);
                        if ((point - centre).sqrMagnitude > (far - centre).sqrMagnitude) far = point;
                    }
                    grip = centre - eye;
                    tip = far - eye;
                }
                for (int i = 0; i < 3; i++)
                {
                    var pattern = weapon.swingPatterns[i];
                    var clip = i == 2 ? clips["SpinSlash"] : AssetDatabase.LoadAssetAtPath<AnimationClip>(
                        Root + "Art/Models/Original/TempleWidow/EnemyVisual_TempleWidow_" + (i == 0 ? "Attack" : "Overhead") + ".anim");
                    var path = new WeaponContactPath
                    {
                        weapon = weapon.weaponId, pattern = pattern.patternId, fixedAim = true, radius = .065f,
                        bases = new Vector3[Steps + 1], tips = new Vector3[Steps + 1],
                        leftBases = new Vector3[i == 0 ? 0 : Steps + 1], leftTips = new Vector3[i == 0 ? 0 : Steps + 1]
                    };
                    for (int n = 0; n <= Steps; n++)
                    {
                        float time = new EnemyAttackPhase(2, n / (float)Steps, 1f).NormalizedTime(pattern, i);
                        clip.SampleAnimation(model, time * clip.length);
                        Dagger(hook, "R", out path.bases[n], out path.tips[n]);
                        if (i != 0) Dagger(leaf, "L", out path.leftBases[n], out path.leftTips[n]);
                    }
                    output.Add(path);
                }
            }
            finally { Object.DestroyImmediate(mesh); Object.DestroyImmediate(model); }
        }

        // Use the same input layers and pre-roll for calibration and wall checks.
        public static System.Action<float,float> BeginPreview(Animator body, RemoteWeaponPresentation view,
            WeaponData weapon, SwingPatternData pattern, SwingTiming timing, SwingFrame frame)
        {
            var idle = EmberdelveAvatarReview.FindClip(body, "Idle");
            var arms = EmberdelveEnemyVisualFactory.FindClip("Sword_Idle");
            float clock = 0f;
            void Step(float at, float dt)
            {
                clock += dt;
                float phase = Mathf.Repeat(clock / idle.length, 1f);
                EmberdelveFirstPersonArms.Evaluate(body, idle, phase * idle.length);
                EmberdelveAvatarReview.OverlayArms(body, arms, idle, phase);
                view.Present(weapon.weaponId, "", at < 0 ? "" : pattern.patternId, false,
                    at >= 0, Mathf.Max(0, at), timing, frame, bot: true);
                view.PoseNow(dt);
            }
            for (int i = 0; i < 36; i++) Step(-1, 1f/60);
            int windup = Mathf.CeilToInt(timing.Windup * 60);
            for (int i = 0; i <= windup; i++) Step(timing.Windup*i/windup, timing.Windup/windup);
            return Step;
        }

        static void Measure(WeaponData weapon, SwingPatternData pattern, WeaponContactPath path, int k, float pitch)
        {
            var root = new GameObject("ContactProbe");
            try
            {
                var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Resources/Emberdelve/PlayerVisuals/Warrior.prefab"), root.transform);
                var animator = model.GetComponentInChildren<Animator>(true);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                var frame = new SwingFrame(Vector3.up * 1.66f, 0f, pitch);
                var timing = pattern.Timing;
                var Step = BeginPreview(animator, view, weapon, pattern, timing, frame);
                var held = root.transform.Find("RemoteMainHand");
                float size = weapon.isUnarmed ? 0f : WeaponViewModelSet.Load().Find(weapon.weaponId).length;
                for (int n = 0; n <= Steps; n++)
                {
                    float u = n / (float)Steps;
                    if (n > 0) Step(timing.Windup + u*timing.Active, timing.Active/Steps);
                    Vector3 grip, tip;
                    if (weapon.isUnarmed)
                    {
                        grip = animator.GetBoneTransform(HumanBodyBones.RightHand).position;
                        tip = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal).position;
                    }
                    else
                    {
                        grip = held.position;
                        tip = held.TransformPoint(Vector3.up * size);
                    }
                    int index = k * (Steps + 1) + n;
                    path.bases[index] = Quaternion.Inverse(frame.Rotation) * (grip - frame.Eye);
                    path.tips[index] = Quaternion.Inverse(frame.Rotation) * (tip - frame.Eye);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
#endif
