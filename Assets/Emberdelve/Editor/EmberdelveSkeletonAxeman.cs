#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.AI;
using Emberdelve.Data;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// The skeleton axeman (owner, 7 Dec 2026: "a skeleton axeman with the reference animations; only model a big great axe in our style"):
    /// the bare roster skeleton with our own great axe, its clips authored by Tools/Art/SkeletonAxeman/animate.py from measured reference
    /// key poses on the reference montage clock, baked to one atlas (Tools/Art/SkeletonMotion/bake_game.py) and exported with
    /// export_clips.py to <see cref="Dir"/>SkeletonAxeman.fbx.
    /// Reference, decoded (Id_MonsterEffect_SkeletonAxeman): MaxHealthAdd 70, PhysicalDamageWeapon 24, MoveSpeedBase 100 (the footman's),
    /// Attack1/2/3 ExecDamageWeaponRatio 1500/1700/1700 (36 / 40.8 / 40.8), ExecImpactPower 5. Timing: <see cref="SkeletonAxemanTimeline"/>.
    /// Our adaptation: the Servitor's claw (guards, impact rules) carries the three attacks; each hit shape is the path of our own axe head
    /// through its blow window in our clips (<see cref="AxePath"/>), so the damage follows what is drawn; the lunges are the clips' own
    /// travel, moved by the code.
    /// </summary>
    internal static class EmberdelveSkeletonAxeman
    {
        internal const string Dir = "Assets/Emberdelve/Art/Models/Original/SkeletonAxeman/";
        private const string Data = "Assets/Emberdelve/Data/";
        private const string Fbx = Dir + "SkeletonAxeman.fbx";
        private const string ClipsJson = "Logs/acceptance/skeleton-axeman-animation/clips.json";
        private const string TravelJson = "SourceArt/Original/SkeletonAxeman/SkeletonAxeman-travel.json";
        private static readonly string[] ClipNames = { "Idle", "Walk", "Cleave", "Sweep", "RisingSweep", "Hit", "Death" };
        /// <summary>The brain's share of every wind-up (EnemyData.attackWindup); each pattern adds the rest of its own.</summary>
        private const float Telegraph = .5f;

        [MenuItem("Emberdelve/Visual/Build Skeleton Axeman")]
        public static void BuildAll()
        {
            bool imported = ImportModel();
            EnemyData data = EnsureData();
            bool visual = imported && BuildVisual();
            AssetDatabase.SaveAssets();
            Debug.Log("[Emberdelve][SkeletonAxeman] import " + imported + ", data " + (data != null) + ", visual " + visual);
        }

        // ------------------------------------------------------------------ import

        internal static bool ImportModel()
        {
            var importer = AssetImporter.GetAtPath(Fbx) as ModelImporter;
            if (importer == null) { Debug.LogError("[Emberdelve][SkeletonAxeman] missing " + Fbx); return false; }
            string project = Path.GetDirectoryName(Application.dataPath);
            var meta = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(project, ClipsJson)))["clips"];
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.optimizeGameObjects = false;
            importer.useFileScale = true;
            importer.globalScale = 1f;
            importer.importCameras = false;
            importer.importLights = false;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();
            var takes = new List<ModelImporterClipAnimation>();
            foreach (ModelImporterClipAnimation take in importer.defaultClipAnimations)
            {
                string name = ClipNames.FirstOrDefault(n => take.takeName == n || take.takeName.EndsWith("|" + n));
                if (name == null) continue;
                take.name = name;
                take.loopTime = (bool)meta[name]["loop"];
                take.lockRootRotation = false;
                take.keepOriginalPositionY = true;
                takes.Add(take);
            }
            if (takes.Count != ClipNames.Length || takes.GroupBy(t => t.name).Any(g => g.Count() != 1))
            {
                Debug.LogError("[Emberdelve][SkeletonAxeman] takes " + string.Join(", ", importer.defaultClipAnimations.Select(t => t.takeName)));
                return false;
            }
            importer.clipAnimations = takes.ToArray();
            importer.SaveAndReimport();
            return EnsureMaterial() != null;
        }

        /// <summary>One URP Lit material on the baked atlas (BaseColor, MetallicSmoothness: R metal, A smoothness, Normal).</summary>
        private static Material EnsureMaterial()
        {
            Texture2D Texture(string suffix, bool srgb, bool normal)
            {
                string path = Dir + "Textures/SkeletonAxeman_" + suffix + ".png";
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) { Debug.LogError("[Emberdelve][SkeletonAxeman] missing " + path); return null; }
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = srgb;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;
                ti.mipmapEnabled = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 2048;
                ti.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            Shader lit = Shader.Find("Emberdelve/Lit Speckle");
            string matPath = Dir + "SkeletonAxeman.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(lit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.shader = lit;
            mat.SetTexture("_BaseMap", Texture("BaseColor", true, false));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_MetallicGlossMap", Texture("MetallicSmoothness", false, false));
            mat.SetFloat("_Metallic", 1f);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetTexture("_BumpMap", Texture("Normal", false, true));
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ data

        internal static EnemyData EnsureData()
        {
            EnemyData servitor = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "Enemy_HollowServitor.asset");
            if (servitor == null || servitor.attackWeapon == null) { Debug.LogError("[Emberdelve][SkeletonAxeman] Enemy_HollowServitor or its claw missing."); return null; }
            string path = Data + "Enemy_SkeletonAxeman.asset";
            EnemyData axeman = AssetDatabase.LoadAssetAtPath<EnemyData>(path);
            if (axeman == null)
            {
                axeman = ScriptableObject.CreateInstance<EnemyData>();
                EditorUtility.CopySerialized(servitor, axeman);
                AssetDatabase.CreateAsset(axeman, path);
            }
            axeman.name = "Enemy_SkeletonAxeman";
            axeman.enemyId = EnemyData.SkeletonAxemanId;
            axeman.displayName = "Skeleton Axeman";
            axeman.isElite = false;
            axeman.maxHealth = 70;                 // reference MaxHealthAdd 70
            axeman.attackWeapon = EnsureAxe(servitor.attackWeapon);
            axeman.attackWindup = Telegraph;       // each attack adds its own wind-up (pattern windupTime) to reach its clip's blow
            axeman.attackRange = 2.0f;             // the great axe: 1.46 m, held 0.34 m from its butt
            // Our choice (the reference AI's delay is not decoded): the cooldown runs from the telegraph's end, so 0.5 + 2.4 s lets the
            // longest clip (the cleave, 2.867 s) play its way back to ready before the next telegraph.
            axeman.attackCooldown = 2.4f;
            axeman.ringsAlarm = false;
            // reference MoveSpeedBase 100, the footman's: the Servitor's speeds (the walk clip plays faster for the chase)
            axeman.patrolSpeed = servitor.patrolSpeed;
            axeman.chaseSpeed = servitor.chaseSpeed;
            axeman.blockReduction = 0f;
            EditorUtility.SetDirty(axeman);
            return axeman;
        }

        /// <summary>
        /// The great axe: the claw's guard and impact rules with weapon damage 24 and the three attacks on their own clip windows.
        /// 0: the cleave (Attack1), 1: the sweep (Attack2), 2: the rising sweep (Attack3), each started from its lunge's distance band.
        /// </summary>
        internal static WeaponData EnsureAxe(WeaponData claw)
        {
            if (claw.swingPatterns == null || claw.swingPatterns.Length < 2) { Debug.LogError("[Emberdelve][SkeletonAxeman] the claw has no slash and overhead patterns."); return claw; }
            float[] ratio = { 1.5f, 1.7f, 1.7f };                         // reference ExecDamageWeaponRatio 1500 / 1700 / 1700
            Vector2[] start = { new Vector2(2.0f, 3.4f), new Vector2(1.8f, 3.2f), new Vector2(1.2f, 2.6f) };   // our bands round each lunge
            SwingPatternData[] shapes = { claw.swingPatterns[1], claw.swingPatterns[0], claw.swingPatterns[0] };
            if (!AxePath(out AxeShape[] measured, out float blade, out float radius)) return claw;
            float needed = 0f;                                            // eye to the farthest edge, over every key of every blow
            foreach (AxeShape m in measured)
                foreach (SwingKey k in m.keys)
                    needed = Mathf.Max(needed, (k.basePos + Quaternion.Euler(k.bladePitch, k.bladeYaw, 0f) * Vector3.forward * blade).magnitude + radius);
            var patterns = new SwingPatternData[SkeletonAxemanTimeline.Count];
            for (int i = 0; i < patterns.Length; i++)
            {
                string name = "Pattern_Axeman" + SkeletonAxemanTimeline.States[i];
                string path = Data + name + ".asset";
                var p = AssetDatabase.LoadAssetAtPath<SwingPatternData>(path);
                if (p == null)
                {
                    p = ScriptableObject.CreateInstance<SwingPatternData>();
                    AssetDatabase.CreateAsset(p, path);
                }
                EditorUtility.CopySerialized(shapes[i], p);
                p.name = name;
                p.patternId = "axeman_" + SkeletonAxemanTimeline.States[i].ToLowerInvariant();
                Vector3 s = SkeletonAxemanTimeline.Seconds[i];
                p.windupTime = s.x - Telegraph;
                p.activeTime = s.y - s.x;
                p.recoveryTime = s.z - s.y;
                p.damageMultiplier = ratio[i];
                p.enemyClipWindows = SkeletonAxemanTimeline.Windows(i);
                p.enemyChopLeadSeconds = SkeletonAxemanTimeline.LeadSeconds;
                p.enemyStateName = SkeletonAxemanTimeline.States[i];
                p.enemyClipSeconds = SkeletonAxemanTimeline.ClipSeconds[i];
                p.enemyStartDistance = start[i];
                p.enemyTravel = TravelCurve(SkeletonAxemanTimeline.States[i]);
                // The leading hand reaches 1.04 m on the chop and 0.82 m on the sweeps.
                // Leave room for the raised shield, while keeping the edge in striking range.
                p.enemyTravelStop = i == 0 ? 1.68f : 1.48f;
                p.enemyPassThrough = false;
                p.enemyFollowUp = -1;
                // the measured axe path: the head swept from the grip, the reach covering its farthest edge
                p.keys = measured[i].keys;
                p.kind = measured[i].kind;
                p.restBase = measured[i].rest.basePos;
                p.restYaw = measured[i].rest.bladeYaw;
                p.restPitch = measured[i].rest.bladePitch;
                p.restRoll = 0f;
                p.reachScale = 1f;
                p.sweepRadius = radius;
                p.reachInset = needed - radius - blade;
                p.offSideStart = false;
                p.crossBodyCut = false;
                p.strikeStarts = new float[0];
                EditorUtility.SetDirty(p);
                patterns[i] = p;
            }
            string weaponPath = Data + "Weapon_SkeletonGreatAxe.asset";
            WeaponData axe = AssetDatabase.LoadAssetAtPath<WeaponData>(weaponPath);
            if (axe == null)
            {
                axe = ScriptableObject.CreateInstance<WeaponData>();
                EditorUtility.CopySerialized(claw, axe);
                AssetDatabase.CreateAsset(axe, weaponPath);
            }
            axe.name = "Weapon_SkeletonGreatAxe";
            axe.weaponId = "skeleton_great_axe";
            axe.displayName = "Skeleton's Great Axe";
            axe.baseDamage = 24f;                  // reference PhysicalDamageWeapon 24
            axe.reach = needed - axe.hitSphereRadius;   // EffectiveReach = the farthest edge of the measured paths
            axe.swingPatterns = patterns;
            EditorUtility.SetDirty(axe);
            return axe;
        }

        internal struct AxeShape { public SwingKey[] keys; public SwingKey rest; public SwingKind kind; }

        /// <summary>
        /// The hit shapes from our own clips: the imported model is sampled through each blow window (clip seconds
        /// <see cref="SkeletonAxemanTimeline.Seconds"/> x..y, the pattern's active phase), and each key is the axe in the enemy's aim frame
        /// (origin the root plus <see cref="EnemyAgent"/>'s eye height 1.2 m, +Z the facing): the base at the grip (the Axe bone), the blade
        /// toward the middle of the head's cutting edge. The blade length is grip to edge; the sweep radius is half the edge's height.
        /// The head is found on the mesh itself: the vertices rigid on the Axe bone, its haft by principal axis, the edge the farthest out.
        /// </summary>
        internal static bool AxePath(out AxeShape[] shapes, out float blade, out float radius)
        {
            const float Eye = 1.2f;
            const int Keys = 9;
            shapes = null; blade = 0f; radius = 0f;
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
            Dictionary<string, AnimationClip> clips = EmberdelveRosterEnemies.Clips(Fbx);
            if (fbx == null || clips == null) { Debug.LogError("[Emberdelve][SkeletonAxeman] no model or clips to measure the axe path."); return false; }
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, preview);
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                SkinnedMeshRenderer skin = null; int bone = -1;
                foreach (SkinnedMeshRenderer s in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    for (int b = 0; b < s.bones.Length && bone < 0; b++)
                        if (s.bones[b] != null && s.bones[b].name == "Axe") { skin = s; bone = b; }
                if (skin == null) { Debug.LogError("[Emberdelve][SkeletonAxeman] no Axe bone in " + Fbx); return false; }
                Transform axeBone = skin.bones[bone];
                Mesh mesh = skin.sharedMesh;
                Vector3[] verts = mesh.vertices;
                BoneWeight[] weights = mesh.boneWeights;
                Matrix4x4 bind = mesh.bindposes[bone];
                var local = new List<Vector3>();
                for (int v = 0; v < verts.Length; v++)
                {
                    BoneWeight w = weights[v];
                    if ((w.boneIndex0 == bone && w.weight0 >= .99f)) local.Add(bind.MultiplyPoint3x4(verts[v]));
                }
                if (local.Count < 20) { Debug.LogError("[Emberdelve][SkeletonAxeman] only " + local.Count + " axe vertices."); return false; }
                // haft axis: principal axis of the axe vertices (power iteration), signed toward the far (head) end from the grip, then
                // again over the bare haft alone (grip to 0.5 m toward the head), so the head's mass does not tilt it
                Vector3 axis = Vector3.one.normalized;
                float lo = 0f, hi = 0f;
                for (int pass = 0; pass < 2; pass++)
                {
                    var set = pass == 0 ? local : local.FindAll(p => Vector3.Dot(p, axis) < .5f && (p - axis * Vector3.Dot(p, axis)).magnitude < .06f);
                    Vector3 mean = Vector3.zero; foreach (Vector3 p in set) mean += p; mean /= set.Count;
                    for (int it = 0; it < 64; it++)
                    {
                        Vector3 next = Vector3.zero;
                        foreach (Vector3 p in set) { Vector3 d = p - mean; next += d * Vector3.Dot(d, axis); }
                        axis = next.normalized;
                    }
                    lo = float.MaxValue; hi = float.MinValue;
                    foreach (Vector3 p in local) { float a = Vector3.Dot(p, axis); lo = Mathf.Min(lo, a); hi = Mathf.Max(hi, a); }
                    if (-lo > hi) { axis = -axis; float t = lo; lo = -hi; hi = -t; }
                }
                // the edge: of the head's vertices, those within 6 cm of the farthest from the haft line, on the farthest one's side
                Vector3 outward = Vector3.zero; float far = 0f;
                foreach (Vector3 p in local)
                {
                    if (Vector3.Dot(p, axis) < hi * .5f) continue;
                    Vector3 perp = p - axis * Vector3.Dot(p, axis);
                    if (perp.magnitude > far) { far = perp.magnitude; outward = perp.normalized; }
                }
                Vector3 edge = Vector3.zero; int count = 0; float edgeLo = float.MaxValue, edgeHi = float.MinValue;
                foreach (Vector3 p in local)
                {
                    if (Vector3.Dot(p, axis) < hi * .5f || Vector3.Dot(p, outward) < far - .06f) continue;
                    edge += p; count++;
                    float a = Vector3.Dot(p, axis); edgeLo = Mathf.Min(edgeLo, a); edgeHi = Mathf.Max(edgeHi, a);
                }
                edge /= Mathf.Max(1, count);
                blade = edge.magnitude;
                radius = Mathf.Clamp((edgeHi - edgeLo) * .5f, .12f, .25f);
                Debug.Log("[Emberdelve][SkeletonAxeman] axe: " + local.Count + " vertices, haft " + (hi - lo).ToString("F3") + " m (grip " + (-lo).ToString("F3")
                    + " from the butt), edge " + count + " vertices " + (edgeHi - edgeLo).ToString("F3") + " m tall, " + far.ToString("F3")
                    + " m off the haft; blade " + blade.ToString("F3") + " m, radius " + radius.ToString("F3") + " m");

                shapes = new AxeShape[SkeletonAxemanTimeline.Count];
                for (int i = 0; i < shapes.Length; i++)
                {
                    AnimationClip clip = clips[SkeletonAxemanTimeline.States[i]];
                    Vector3 s = SkeletonAxemanTimeline.Seconds[i];
                    SwingKey Sample(float seconds, float t, float previousYaw)
                    {
                        clip.SampleAnimation(model, seconds);
                        Vector3 grip = axeBone.position, head = axeBone.TransformPoint(edge);
                        Vector3 dir = (head - grip).normalized;
                        float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                        yaw = previousYaw + Mathf.DeltaAngle(previousYaw, yaw);
                        float pitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
                        return new SwingKey(t, grip - Vector3.up * Eye, yaw, pitch);
                    }
                    var keys = new SwingKey[Keys];
                    float last = 0f;
                    var text = new System.Text.StringBuilder();
                    for (int k = 0; k < Keys; k++)
                    {
                        float t = k / (float)(Keys - 1);
                        keys[k] = Sample(Mathf.Lerp(s.x, s.y, t), t, k == 0 ? 0f : last);
                        last = keys[k].bladeYaw;
                        Vector3 tip = keys[k].basePos + Quaternion.Euler(keys[k].bladePitch, keys[k].bladeYaw, 0f) * Vector3.forward * blade;
                        text.Append(" [" + t.ToString("F2") + " yaw " + keys[k].bladeYaw.ToString("F0") + " pitch " + keys[k].bladePitch.ToString("F0")
                            + " edge " + tip.ToString("F2") + "]");
                    }
                    Upright(keys);
                    float centre = 0f; foreach (SwingKey k in keys) centre += k.bladeYaw / Keys;
                    float shift = 360f * Mathf.Round(centre / 360f);
                    for (int k = 0; k < Keys; k++) keys[k].bladeYaw -= shift;
                    text.Append(" | upright-fixed yaw/pitch:");
                    foreach (SwingKey k in keys) text.Append(" " + k.bladeYaw.ToString("F0") + "/" + k.bladePitch.ToString("F0"));
                    SwingKey rest = Sample(0f, 0f, 0f);
                    float yawTurn = keys[Keys - 1].bladeYaw - keys[0].bladeYaw, pitchTurn = keys[Keys - 1].bladePitch - keys[0].bladePitch;
                    SwingKind kind = Mathf.Abs(pitchTurn) > Mathf.Abs(yawTurn) ? SwingKind.Overhead
                        : yawTurn > 0f ? SwingKind.HorizontalLeftToRight : SwingKind.HorizontalRightToLeft;
                    shapes[i] = new AxeShape { keys = keys, rest = rest, kind = kind };
                    Debug.Log("[Emberdelve][SkeletonAxeman] " + SkeletonAxemanTimeline.States[i] + " " + kind + ", yaw turn " + yawTurn.ToString("F0")
                        + ", pitch turn " + pitchTurn.ToString("F0") + ":" + text);
                }
                return true;
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        /// <summary>
        /// A blade within 25 degrees of vertical has no meaningful yaw (an overhead's top reads 170 degrees off): such a key takes the yaw
        /// interpolated between its nearest well-defined neighbours, and the pitch (beyond 90 when the blade leans back) that keeps its
        /// direction in that yaw's vertical plane. Its lateral error is at most sin(25 deg) of the blade's sideways lean.
        /// </summary>
        private static void Upright(SwingKey[] keys)
        {
            bool Defined(SwingKey k) => Mathf.Cos(k.bladePitch * Mathf.Deg2Rad) > Mathf.Sin(25f * Mathf.Deg2Rad);
            for (int i = 0; i < keys.Length; i++)
            {
                if (Defined(keys[i])) continue;
                int a = i - 1, b = i + 1;
                while (a >= 0 && !Defined(keys[a])) a--;
                while (b < keys.Length && !Defined(keys[b])) b++;
                if (a < 0 && b >= keys.Length) return;
                float yaw = a < 0 ? keys[b].bladeYaw : b >= keys.Length ? keys[a].bladeYaw
                    : Mathf.Lerp(keys[a].bladeYaw, keys[a].bladeYaw + Mathf.DeltaAngle(keys[a].bladeYaw, keys[b].bladeYaw), (i - a) / (float)(b - a));
                Vector3 dir = Quaternion.Euler(keys[i].bladePitch, keys[i].bladeYaw, 0f) * Vector3.forward;
                Vector3 ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                keys[i].bladeYaw = yaw;
                keys[i].bladePitch = -Mathf.Atan2(dir.y, Vector3.Dot(dir, ahead)) * Mathf.Rad2Deg;
            }
            // keep the corrected keys' yaw continuous with their neighbours (DeltaAngle against the previous key)
            for (int i = 1; i < keys.Length; i++) keys[i].bladeYaw = keys[i - 1].bladeYaw + Mathf.DeltaAngle(keys[i - 1].bladeYaw, keys[i].bladeYaw);
        }

        /// <summary>The clip's own forward travel (metres) against its normalized time (animate.py took it out of the clip).</summary>
        private static AnimationCurve TravelCurve(string clip)
        {
            string file = Path.Combine(Path.GetDirectoryName(Application.dataPath), TravelJson);
            var entry = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file))["clips"][clip];
            float[] travel = entry["travel_m"].Select(t => (float)t).ToArray();
            var keys = new List<Keyframe>();
            for (int i = 0; i <= 80; i++)
            {
                float u = i / 80f;
                float frame = u * (travel.Length - 1);
                int f0 = Mathf.FloorToInt(frame), f1 = Mathf.Min(travel.Length - 1, f0 + 1);
                keys.Add(new Keyframe(u, Mathf.Lerp(travel[f0], travel[f1], frame - f0)));
            }
            var curve = new AnimationCurve(keys.ToArray());
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }
            return curve;
        }

        // ------------------------------------------------------------------ visual

        internal static bool BuildVisual()
        {
            Dictionary<string, AnimationClip> clips = EmberdelveRosterEnemies.Clips(Fbx);
            var meta = EmberdelveRosterEnemies.ClipMeta(ClipsJson);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(Dir + "SkeletonAxeman.mat");
            if (clips == null || meta == null || mat == null) return false;
            string path = Dir + "EnemyVisual_SkeletonAxeman.controller";   // the controller carries the variant name (proxy and kind checks)
            AnimatorController c = EmberdelveRosterEnemies.NewController(path, false);
            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState idle = EmberdelveRosterEnemies.State(sm, "Idle", clips["Idle"], new Vector3(250, 0));
            AnimatorState walk = EmberdelveRosterEnemies.State(sm, "Walk", clips["Walk"], new Vector3(250, 90), LocomotionGait.ScaleParameter);
            AnimatorState run = EmberdelveRosterEnemies.State(sm, "Run", clips["Walk"], new Vector3(250, 180), LocomotionGait.ScaleParameter);
            // The shared "Attack" state (the trigger path without a server clock) plays the cleave; each attack has its own state the
            // phase clock scrubs (SkeletonAxemanTimeline). The clips stay in place: the code moves the body along each lunge.
            AnimatorState attack = EmberdelveRosterEnemies.State(sm, EnemyAttackPhase.DiagonalState, clips["Cleave"], new Vector3(520, 0), EnemyVisualDriver.AttackSpeedParameter);
            for (int i = 0; i < SkeletonAxemanTimeline.Count; i++)
            {
                string name = SkeletonAxemanTimeline.States[i];
                AnimatorState own = EmberdelveRosterEnemies.State(sm, name, clips[name], new Vector3(780, -90 + 90 * i), EnemyVisualDriver.AttackSpeedParameter);
                EmberdelveRosterEnemies.Exit(own, idle, .95f, .2f);
            }
            AnimatorState hit = EmberdelveRosterEnemies.State(sm, "Hit", clips["Hit"], new Vector3(520, 90));
            AnimatorState death = EmberdelveRosterEnemies.State(sm, "Death", clips["Death"], new Vector3(520, 180));
            sm.defaultState = idle;
            EmberdelveRosterEnemies.Locomotion(idle, walk, run);
            EmberdelveRosterEnemies.Exit(attack, idle, .95f, .2f);
            EmberdelveRosterEnemies.Exit(hit, idle, .85f, .1f);
            EmberdelveRosterEnemies.Any(sm, attack, .08f, EnemyVisualDriver.AttackTrigger);
            EmberdelveRosterEnemies.Any(sm, hit, .05f, EnemyVisualDriver.HitTrigger);
            EmberdelveRosterEnemies.AnyDeath(sm, death);
            EditorUtility.SetDirty(c);
            float stride = (float)meta["Walk"]["speed_m_per_s"];
            return EmberdelveCryptCasters.SaveVisual(EnemyData.SkeletonAxemanVisual, Fbx, c, stride, stride, clips.Values, root =>
            {
                foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                    if (!(r is ParticleSystemRenderer))
                        r.sharedMaterials = Enumerable.Repeat(mat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
            });
        }
    }
}
#endif
