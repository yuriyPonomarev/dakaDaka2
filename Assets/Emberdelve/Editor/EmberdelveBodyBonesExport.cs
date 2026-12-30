#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Our body's stick skeleton, frame by frame, through the same moves as the reference's clips, in the schema of
    /// Tools/DarkerReference/player_bones.py: so Tools/DarkerReference/stick_compare.py can draw both skeletons over each
    /// other and measure where they part (owner, 6 Dec 2026: "draw primitive bones on the clips and compare them, they must
    /// coincide"). The body is posed by the game's presentation (<see cref="RemoteWeaponPresentation"/>, the measured table of
    /// <see cref="BodySwordMotion"/>) at 30 Hz, each move started from a settled ready stance.
    ///
    /// Body frame as the reference's: origin on the ground under the pelvis at the clip's first frame, x right, y up, z ahead,
    /// centimetres; "root" is where the body's root stands in that frame (stick_compare.py --align root). The "pelvis" joint is
    /// the hip joints' midpoint, where the reference's pelvis bone sits (our hips bone stands 6 cm behind them); "eye" is the
    /// game's aim eye, fixed on the root (the reference's is its camera bone, carried by the head).
    /// Output: Logs/review/stick-bones/ours/&lt;reference clip&gt;.json.
    /// </summary>
    public static class EmberdelveBodyBonesExport
    {
        public const string Folder = "Logs/review/stick-bones/ours";
        // The standing eye of a body in the game (CharacterClassData.standEyeHeight, PlayerLook.AimOrigin without a camera).
        private const float Hz = 30f, EyeHeight = 1.68f, Settle = 1f, PostRoll = .8f, ParryContactShare = .4f;
        /// <summary>
        /// Where the reference's spine_01..03 stand on its pelvis-to-neck line at rest (fractions of its length: 12.3, 31.4 and
        /// 44.8 cm of 61.3 cm). Our rig has a spine and a chest bone and no upper chest, so its spine_01..03 are the points at the
        /// same fractions of its own pelvis-spine-chest-neck line; the names then mean the same place on both trunks.
        /// </summary>
        private static readonly float[] SpineFractions = { .20f, .51f, .73f };

        private static readonly string[] Joints =
        {
            "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "head", "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
            "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r", "thigh_l", "calf_l", "foot_l", "ball_l", "thigh_r", "calf_r", "foot_r", "ball_r", "eye",
        };

        private static readonly HumanBodyBones[] Bones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, HumanBodyBones.LastBone,
        };

        private static readonly (string Name, HumanBodyBones Bone)[] Axes =
        {
            ("pelvis", HumanBodyBones.Hips), ("spine_03", HumanBodyBones.UpperChest), ("head", HumanBodyBones.Head), ("hand_l", HumanBodyBones.LeftHand),
            ("hand_r", HumanBodyBones.RightHand), ("foot_l", HumanBodyBones.LeftFoot), ("foot_r", HumanBodyBones.RightFoot),
        };

        private enum Kind { Ready, Strike, Riposte, Guard, Block, Deflected, BowAttack, Reload, CrossbowFire, RangedGuard, Look, LookGuard }

        private struct Clip
        {
            public string Name; public Kind Kind; public int Step; public CombatReactionKind Reaction; public float Seconds;
            public Clip(string name, Kind kind, float seconds, int step = 0, CombatReactionKind reaction = CombatReactionKind.None)
            { Name = name; Kind = kind; Seconds = seconds; Step = step; Reaction = reaction; }
        }

        // The arming sword's reference clips and the lengths they run for (s). Ours plays the same move for the same time.
        private static readonly Clip[] SwordClips =
        {
            new Clip("Ready", Kind.Ready, 2f),
            new Clip("AM_ArmingSword_Stand_Attack_01", Kind.Strike, 0f, 0),
            new Clip("AM_ArmingSword_Stand_Attack_02", Kind.Strike, 0f, 1),
            new Clip("AM_ArmingSword_Stand_Attack_03", Kind.Strike, 0f, 2),
            new Clip("AM_ArmingSword_Guard_Attack_01", Kind.Riposte, 0f),
            new Clip("AM_ArmingSword_Guard", Kind.Guard, 2f),
            new Clip("AM_ArmingSword_Block_Weak", Kind.Block, 0f, 0, CombatReactionKind.BlockWeak),
            new Clip("AM_ArmingSword_Block_Mid", Kind.Block, 0f, 0, CombatReactionKind.BlockMid),
            new Clip("AM_ArmingSword_Block_Heavy", Kind.Block, 0f, 0, CombatReactionKind.BlockHeavy),
            new Clip("AM_ArmingSword_Deflected", Kind.Deflected, 0f),
            new Clip("OURS_Sword_Look", Kind.Look, 0f),
            new Clip("OURS_Sword_Look_Guard", Kind.LookGuard, 0f),
        };

        // The rapier (BodySwordMotion.Rapier) in the archer's hand. Our chain's strikes are named after the reference montage
        // their body comes from where it is that montage's own place in the chain; the other two are ours (OURS_Rapier_*) and
        // compare with the montage named in BodySwordMotion.RapierKeys.cs (the thrust from the left: the body of Stand_Attack_01,
        // its hand on our own path; the diagonal down to the left: Guard_Attack_01; the diagonal down to the right: Stand_Attack_02).
        private static readonly Clip[] RapierClips =
        {
            new Clip("Rapier_Ready", Kind.Ready, 2f),
            new Clip("AM_Rapier_Stand_Attack_01", Kind.Strike, 0f, 0),
            new Clip("OURS_Rapier_Thrust_Left", Kind.Strike, 0f, 1),
            new Clip("OURS_Rapier_Diagonal_RL", Kind.Strike, 0f, 2),
            new Clip("OURS_Rapier_Diagonal_LR", Kind.Strike, 0f, 3),
            new Clip("AM_Rapier_Guard_Attack_01", Kind.Riposte, 0f),
            new Clip("AM_Rapier_Guard", Kind.Guard, 2f),
            new Clip("AM_Rapier_Block_Weak", Kind.Block, 0f, 0, CombatReactionKind.BlockWeak),
            new Clip("AM_Rapier_Block_Mid", Kind.Block, 0f, 0, CombatReactionKind.BlockMid),
            new Clip("AM_Rapier_Block_Heavy", Kind.Block, 0f, 0, CombatReactionKind.BlockHeavy),
            new Clip("AM_Rapier_Deflected", Kind.Deflected, 0f),
        };

        /// <summary>The rapier's clips only (Class_Archer's body), with their frames when <c>-emberFrames</c> is given. Test mirror only.</summary>
        public static void ExportRapierBatch()
        {
            var switched = new List<UnityEngine.Rendering.Universal.ScriptableRendererFeature>();
            bool frames = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-emberFrames") >= 0;
            if (frames) EmberdelveViewmodelPreview.SwitchOffRetro(switched);
            _renderFrames = frames;
            try { ExportSword("Assets/Emberdelve/Data/Class_Archer.asset", "ember_rapier", RapierClips); }
            finally
            {
                _renderFrames = false;
                foreach (var feature in switched) if (feature != null) feature.SetActive(true);
            }
        }

        // The bow's and the crossbow's reference clips (Longbow, Crossbow): ours runs the same states on the reference's clock
        // (the draw's charge over the reference's 2.0 s draw, its hold to 3.467 s, the release; a reload's progress up to the
        // reference's reload event, then its way back), so the shapes compare frame by frame.
        private static readonly Clip[] BowClips =
        {
            new Clip("AS_Longbow_Stand_Idle", Kind.Ready, 1.6f),
            new Clip("AM_Longbow_Stand_Attack", Kind.BowAttack, 4.393f),
            new Clip("AM_Longbow_Reload", Kind.Reload, 2.5f),
            new Clip("AM_Longbow_Guard", Kind.RangedGuard, 1.5667f),
            new Clip("AM_Longbow_Block_Weak", Kind.Block, 0f, 0, CombatReactionKind.BlockWeak),
            new Clip("AM_Longbow_Block_Mid", Kind.Block, 0f, 0, CombatReactionKind.BlockMid),
            new Clip("AM_Longbow_Block_Heavy", Kind.Block, 0f, 0, CombatReactionKind.BlockHeavy),
            new Clip("OURS_Bow_Look", Kind.Look, 0f),
        };
        private static readonly Clip[] CrossbowClips =
        {
            new Clip("AS_Crossbow_Stand_Idle", Kind.Ready, 1.6f),
            new Clip("AM_Crossbow_Stand_Attack", Kind.CrossbowFire, 0.8f),
            new Clip("AM_Crossbow_Stand_Reload", Kind.Reload, 2.673f),
            new Clip("AM_Crossbow_Guard", Kind.RangedGuard, 2.0f),
            new Clip("AM_Crossbow_Block_Weak", Kind.Block, 0f, 0, CombatReactionKind.BlockWeak),
            new Clip("AM_Crossbow_Block_Mid", Kind.Block, 0f, 0, CombatReactionKind.BlockMid),
            new Clip("AM_Crossbow_Block_Heavy", Kind.Block, 0f, 0, CombatReactionKind.BlockHeavy),
            new Clip("OURS_Crossbow_Look", Kind.Look, 0f),
        };

        public static void ExportBatch() => Export();

        /// <summary>Where <see cref="ExportAllWithFramesBatch"/> writes each clip's rendered frames (&lt;clip&gt;/f0000.png...).</summary>
        public const string FramesFolder = "Logs/review/class-model-clips";
        private const int FrameWidth = 1280, FrameHeight = 640;
        private static bool _renderFrames;

        /// <summary>
        /// The same clips with every recorded frame also rendered: the class body (Class_Warrior for the sword, Class_Archer for
        /// the bow and crossbow) seen from outside, from the front-right three-quarter (left half) and from its left side (right
        /// half), 30 frames a second of the same 30 Hz steps the bones are taken from. Test mirror only (batch).
        /// </summary>
        public static void ExportAllWithFramesBatch()
        {
            var switched = new List<UnityEngine.Rendering.Universal.ScriptableRendererFeature>();
            EmberdelveViewmodelPreview.SwitchOffRetro(switched);
            _renderFrames = true;
            try { ExportAllBatch(); }
            finally
            {
                _renderFrames = false;
                foreach (var feature in switched) if (feature != null) feature.SetActive(true);
            }
        }

        private static string _onlyPrefix;
        /// <summary>With <c>-emberCloseBow</c>: both cameras follow the bow's handle from 0.9 m (the bow hand on the grip).</summary>
        private static bool _closeOnBow;

        /// <summary>Only our look sweeps (OURS_*_Look*) with their frames: the lean towards the view seen from outside. Test mirror only.</summary>
        public static void ExportLookWithFramesBatch()
        {
            _onlyPrefix = "OURS_";
            try { ExportAllWithFramesBatch(); }
            finally { _onlyPrefix = null; }
        }

        /// <summary>
        /// Only the clips whose names start with the argument after <c>-emberClips</c> (default <c>AM_Crossbow_Stand_</c>: the
        /// crossbow's shot and reload), with their frames. Test mirror only.
        /// </summary>
        public static void ExportClipsWithFramesBatch()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(args, "-emberClips");
            _onlyPrefix = at >= 0 && at + 1 < args.Length ? args[at + 1] : "AM_Crossbow_Stand_";
            _closeOnBow = System.Array.IndexOf(args, "-emberCloseBow") >= 0;
            try { ExportAllWithFramesBatch(); }
            finally { _onlyPrefix = null; _closeOnBow = false; }
        }

        /// <summary>Every weapon's clips: the arming sword, the hollow bow (Longbow's), the ember crossbow (Crossbow's).</summary>
        public static void ExportAllBatch()
        {
            Export();
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Archer.asset");
            ExportRanged(data, "hollow_bow", BowClips, "bow");
            ExportRanged(data, "ember_crossbow", CrossbowClips, "crossbow");
        }

        [MenuItem("Emberdelve/Debug/Export Body Stick Bones (Bow And Crossbow)")]
        public static void ExportRangedMenu()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[StickBones] leave Play mode first"); return; }
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Archer.asset");
            ExportRanged(data, "hollow_bow", BowClips, "bow");
            ExportRanged(data, "ember_crossbow", CrossbowClips, "crossbow");
        }

        private static void ExportRanged(CharacterClassData data, string weaponId, Clip[] clips, string kind)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            WeaponData weapon = AssetDatabase.FindAssets("t:WeaponData").Select(g => AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GUIDToAssetPath(g)))
                .FirstOrDefault(w => w != null && w.weaponId == weaponId);
            if (weapon == null) { Debug.LogError("[StickBones] no weapon " + weaponId); return; }
            Directory.CreateDirectory(Folder);
            var tuning = new CombatFlowTuning();
            int written = 0;
            foreach (Clip clip in clips)
            {
                if (_onlyPrefix != null && !clip.Name.StartsWith(_onlyPrefix)) continue;
                using (var run = new Run(data.characterVisual, weapon, _renderFrames ? Path.Combine(FramesFolder, clip.Name) : null))
                {
                    var frames = new List<string>();
                    run.Loaded = kind == "crossbow";
                    run.Hold(Settle, guard: clip.Kind == Kind.Block, record: null);
                    run.Origin = run.Ground();
                    float dt = 1f / Hz;
                    switch (clip.Kind)
                    {
                        case Kind.Ready: run.Hold(clip.Seconds, false, frames); break;
                        case Kind.BowAttack:
                            for (int f = 0; f / Hz <= clip.Seconds + 1e-4f; f++)
                            {
                                float t = f / Hz;
                                run.Drawing = t < 3.4673f; run.Charge = Mathf.Clamp01(t / 2f);
                                run.Step(null, default, false, false, 0f, default, frames);
                            }
                            run.Drawing = false; run.Charge = 0f;
                            break;
                        case Kind.CrossbowFire:
                            run.Loaded = false;   // the shot: loaded until now, not any more
                            run.Hold(clip.Seconds, false, frames);
                            break;
                        case Kind.Reload:
                        {
                            float tail = kind == "crossbow" ? BodyRangedMotion.CrossbowReloadTailSeconds : BodyRangedMotion.BowReloadTailSeconds;
                            if (kind == "crossbow") run.Loaded = false;
                            for (int f = 0; f / Hz <= clip.Seconds + tail + 1e-4f; f++)
                            {
                                float t = f / Hz;
                                run.Reloading = t < clip.Seconds; run.Progress = Mathf.Clamp01(t / clip.Seconds);
                                if (!run.Reloading && kind == "crossbow") run.Loaded = true;
                                run.Step(null, default, false, false, 0f, default, frames);
                            }
                            run.Reloading = false;
                            break;
                        }
                        case Kind.RangedGuard:
                        {
                            float lower = kind == "crossbow" ? BodyRangedMotion.CrossbowGuardLowerSeconds : BodyRangedMotion.BowGuardLowerSeconds;
                            for (int f = 0; f / Hz <= clip.Seconds + lower + 1e-4f; f++)
                                run.Step(null, default, f / Hz < clip.Seconds, false, 0f, default, frames);
                            break;
                        }
                        case Kind.Look:
                        case Kind.LookGuard:
                            // Ours, no reference clip: the view swept up and down (EmberdelveAnatomyAudit.LookPitch), the body leaning towards it.
                            for (int f = 0; f / Hz <= EmberdelveAnatomyAudit.LookSeconds + 1e-4f; f++)
                            {
                                run.Look(EmberdelveAnatomyAudit.LookPitch(f / Hz));
                                run.Step(null, default, clip.Kind == Kind.LookGuard, false, 0f, default, frames);
                            }
                            run.Look(0f);
                            break;
                        case Kind.Block:
                        {
                            float length = CombatReactionRules.BlockSeconds(clip.Reaction, tuning);
                            for (int f = 0; f / Hz <= length + 1e-4f; f++)
                            {
                                float t = f / Hz;
                                run.Step(null, default, true, false, 0f, t < length ? new CombatReactionState(clip.Reaction, length - t, length) : default, frames);
                            }
                            break;
                        }
                    }
                    Write(clip.Name, weapon.weaponId, frames, run.RootAt(), kind);
                    Debug.Log("[HandsOnWeapon] " + clip.Name + ": " + run.GapReport());
                    if (clip.Kind == Kind.Reload) Debug.Log("[HandsOnWeapon] " + clip.Name + " timeline:\n    " + run.GapTimeline());
                    written++;
                }
            }
            Debug.Log("[StickBones] wrote " + written + " " + kind + " clips to " + Folder);
        }

        [MenuItem("Emberdelve/Debug/Export Body Stick Bones (Arming Sword)")]
        public static void Export() => ExportSword("Assets/Emberdelve/Data/Class_Warrior.asset", "arming_sword", SwordClips);

        // A one-handed sword's clips on a class body (the warrior's arming sword, the archer's rapier).
        private static void ExportSword(string classPath, string weaponId, Clip[] clips)
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[StickBones] leave Play mode first"); return; }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>(classPath);
            WeaponData sword = EmberdelveAnatomyAudit.Melee().First(w => w.weaponId == weaponId);
            Directory.CreateDirectory(Folder);
            var tuning = new CombatFlowTuning();
            int written = 0;
            foreach (Clip clip in clips)
            {
                if (_onlyPrefix != null && !clip.Name.StartsWith(_onlyPrefix)) continue;
                using (var run = new Run(data.characterVisual, sword, _renderFrames ? Path.Combine(FramesFolder, clip.Name) : null))
                {
                    var frames = new List<string>();
                    run.Hold(Settle, guard: clip.Kind == Kind.Block || clip.Kind == Kind.Riposte || clip.Kind == Kind.LookGuard, record: null);
                    run.Origin = run.Ground();
                    float seconds = clip.Seconds;
                    switch (clip.Kind)
                    {
                        case Kind.Ready: run.Hold(seconds, false, frames); break;
                        case Kind.Guard:
                            // The reference's Guard montage: raise and loop for 2.0 s, then its End section lowers the guard (2.0-2.4 s).
                            run.Hold(seconds, true, frames);
                            for (int f = 1; f / Hz <= BodySwordMotion.GuardLowerSeconds + 1e-4f; f++) run.Step(null, default, false, false, 0f, default, frames);
                            break;
                        case Kind.Strike:
                        case Kind.Riposte:
                        {
                            SwingPatternData pattern; SwingTiming timing;
                            if (clip.Kind == Kind.Riposte) { pattern = sword.swingPatterns[sword.riposteSwingPatterns[0]]; timing = pattern.Timing; }
                            else
                            {
                                ComboStep cs = sword.comboSteps[clip.Step];
                                pattern = sword.swingPatterns[cs.patternIndex];
                                timing = pattern.TimingFor(cs.windupScale, cs.recoveryScale, clip.Step == sword.comboSteps.Length - 1 ? sword.comboFinisherRecovery : 0f, cs.activeScale);
                            }
                            // The reference's second and third montages start where the one before hands over: the earlier
                            // strikes of the combo play first, unrecorded, as the game chains them.
                            if (clip.Kind == Kind.Strike)
                                for (int k = 0; k < clip.Step; k++)
                                {
                                    ComboStep before = sword.comboSteps[k];
                                    SwingPatternData p0 = sword.swingPatterns[before.patternIndex];
                                    SwingTiming t0 = p0.TimingFor(before.windupScale, before.recoveryScale, 0f, before.activeScale);
                                    for (float e = 0f; e < t0.Total; e += 1f / Hz) run.Step(p0, t0, false, true, e, default, null);
                                }
                            float end = BodySwordMotion.TryFind(pattern.patternId, out BodySwordMotion.Move move) ? BodySwordMotion.MoveEnd(move, timing) : timing.Total + .5f;
                            for (int f = 0; f / Hz <= end + 1e-4f; f++) run.Step(pattern, timing, false, true, f / Hz, default, frames);
                            // The reference's montage runs on past our move's end (back to ready): keep recording ready as long.
                            for (int f = 1; f / Hz <= PostRoll + 1e-4f; f++) run.Step(null, default, false, false, 0f, default, frames);
                            break;
                        }
                        case Kind.Look:
                        case Kind.LookGuard:
                            // Ours, no reference clip: the view swept up and down (EmberdelveAnatomyAudit.LookPitch), the body leaning towards it.
                            for (int f = 0; f / Hz <= EmberdelveAnatomyAudit.LookSeconds + 1e-4f; f++)
                            {
                                run.Look(EmberdelveAnatomyAudit.LookPitch(f / Hz));
                                run.Step(null, default, clip.Kind == Kind.LookGuard, false, 0f, default, frames);
                            }
                            run.Look(0f);
                            break;
                        case Kind.Block:
                        {
                            float length = CombatReactionRules.BlockSeconds(clip.Reaction, tuning);
                            for (int f = 0; f / Hz <= length + .5f; f++)
                            {
                                float t = f / Hz;
                                run.Step(null, default, true, false, 0f, t < length ? new CombatReactionState(clip.Reaction, length - t, length) : default, frames);
                            }
                            break;
                        }
                        case Kind.Deflected:
                        {
                            SwingPatternData first = sword.swingPatterns[sword.comboSteps[0].patternIndex];
                            SwingTiming t0 = first.Timing;
                            // Parried where the blades meet: 40 % into cut 1's active phase, where the cut passes the pose the
                            // reference's Deflected montage starts from (its sword hand within 10 cm of it there).
                            float contact = t0.Windup + ParryContactShare * t0.Active;
                            for (float e = 0f; e < contact; e += 1f / Hz) run.Step(first, t0, false, true, e, default, null);
                            run.Origin = run.Ground();
                            float length = tuning.deflectedSeconds;
                            for (int f = 0; f / Hz <= length + .5f; f++)
                            {
                                float t = f / Hz;
                                run.Step(null, default, false, false, 0f, t < length ? new CombatReactionState(CombatReactionKind.Deflected, length - t, length) : default, frames);
                            }
                            break;
                        }
                    }
                    Write(clip.Name, sword.weaponId, frames, run.RootAt());
                    written++;
                }
            }
            Debug.Log("[StickBones] wrote " + written + " clips to " + Folder);
        }

        private static readonly Dictionary<string, string> Lines = new Dictionary<string, string>
        {
            { "melee", "[[\"grip\",\"tip\"]]" },
            { "bow", "[[\"limb_a\",\"grip\",\"limb_b\"],[\"limb_a\",\"nock\",\"limb_b\"]]" },
            { "crossbow", "[[\"stock_end\",\"grip\",\"front\"]]" },
        };

        private static void Write(string clip, string weapon, List<string> frames, Vector3 root, string kind = "melee")
        {
            var json = new StringBuilder();
            json.Append("{\"source\":\"ours: RemoteWeaponPresentation + BodySwordMotion, Class_Warrior body, ").Append(weapon).Append("\",\"clip\":\"").Append(clip)
                .Append("\",\"hz\":").Append(S(Hz)).Append(",\"length\":").Append(S((frames.Count - 1) / Hz))
                .Append(",\"frame\":\"body frame: origin on the ground under the pelvis at t=0, x right, y up, z ahead; centimetres\",\"root\":").Append(V(root)).Append(",\"joints\":[")
                .Append(string.Join(",", Joints.Select(j => "\"" + j + "\""))).Append("],\"kind\":\"").Append(kind).Append("\",\"weapon_lines\":").Append(Lines[kind]).Append(",\"frames\":[\n").Append(string.Join(",\n", frames)).Append("\n],\"sections\":[],\"marks\":[]}\n");
            File.WriteAllText(Path.Combine(Folder, clip + ".json"), json.ToString());
        }

        private static string S(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string V(Vector3 v) => "[" + S(v.x) + "," + S(v.y) + "," + S(v.z) + "]";

        private sealed class Run : System.IDisposable
        {
            private readonly GameObject _root;
            private readonly Animator _animator;
            private readonly AnimationClip _idle, _arms;
            private readonly RemoteWeaponPresentation _p;
            private readonly WeaponData _weapon;
            private SwingFrame _frame;
            private readonly Dictionary<HumanBodyBones, Quaternion> _rest = new Dictionary<HumanBodyBones, Quaternion>();
            private float _clock;
            public Vector3 Origin;
            /// <summary>The ranged state shown (a bow's draw and charge, a reload and its progress, a crossbow loaded).</summary>
            public bool Drawing, Reloading, Loaded;
            public float Charge, Progress;
            private readonly string _framesTo;
            private Camera _front, _side;
            private RenderTexture _frontTarget, _sideTarget;
            private Texture2D _read;

            public Run(GameObject prefab, WeaponData weapon, string framesTo = null)
            {
                _weapon = weapon;
                _root = new GameObject("StickBonesBody");
                _root.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin, Quaternion.identity);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                model.transform.SetParent(_root.transform, false);
                // Every step of a clip renders within one editor frame, and a skinned mesh computes its bone matrices once per frame:
                // without this the frames showed a stale pose (owner, 6 Dec 2026: the archer's body animation "as if it were gone",
                // hands off the weapon while the bones held it).
                foreach (SkinnedMeshRenderer skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.forceMatrixRecalculationPerRender = true;
                _animator = model.GetComponentInChildren<Animator>(true);
                RestFromAvatar();
                _idle = EmberdelveAvatarReview.FindClip(_animator, "Idle");
                _arms = EmberdelveEnemyVisualFactory.FindClip("Sword_Idle");
                _p = _root.AddComponent<RemoteWeaponPresentation>();
                _p.BindBody(_root.transform, model);
                _p.SwordTracker = new BodySwordMotion.Tracker();
                _frame = new SwingFrame(EmberdelveViewmodelPreview.Origin + new Vector3(0f, EyeHeight, 0f), Quaternion.identity);
                _framesTo = framesTo;
                if (_framesTo != null) Stage();
            }

            /// <summary>Floor, the review lights (key and fill of EmberdelveViewmodelPreview.Capture) and two fixed cameras.</summary>
            private void Stage()
            {
                if (Directory.Exists(_framesTo)) foreach (string old in Directory.GetFiles(_framesTo, "f*.png")) File.Delete(old);
                Directory.CreateDirectory(_framesTo);
                Vector3 o = EmberdelveViewmodelPreview.Origin;
                GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
                plane.transform.SetParent(_root.transform, false);
                plane.transform.localScale = new Vector3(2f, 1f, 2f);
                Object.DestroyImmediate(plane.GetComponent<Collider>());
                plane.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Stone_Floor.mat");
                Light key = new GameObject("Key").AddComponent<Light>();
                key.transform.SetParent(_root.transform, false);
                key.type = LightType.Directional; key.color = new Color(1f, .74f, .5f); key.intensity = 1.5f; key.shadows = LightShadows.Soft;
                key.transform.rotation = Quaternion.Euler(35f, 200f, 0f);
                Light fill = new GameObject("Fill").AddComponent<Light>();
                fill.transform.SetParent(_root.transform, false);
                fill.type = LightType.Directional; fill.color = new Color(.55f, .62f, .85f); fill.intensity = .55f;
                fill.transform.rotation = Quaternion.Euler(25f, 20f, 0f);
                Vector3 aim = o + new Vector3(0f, 1.1f, .35f);
                // One target per camera (a viewport clear may wipe a shared target), read side by side into one frame.
                _frontTarget = new RenderTexture(FrameWidth / 2, FrameHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _sideTarget = new RenderTexture(FrameWidth / 2, FrameHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _front = Camera(o + new Vector3(2.3f, 1.6f, 3.6f), aim, _frontTarget);
                _side = Camera(o + new Vector3(-4.3f, 1.25f, .35f), aim, _sideTarget);
                _read = new Texture2D(FrameWidth, FrameHeight, TextureFormat.RGB24, false);
            }

            private Camera Camera(Vector3 at, Vector3 look, RenderTexture target)
            {
                var camera = new GameObject("ReviewCamera").AddComponent<Camera>();
                camera.transform.SetParent(_root.transform, false);
                camera.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
                camera.fieldOfView = 36f; camera.nearClipPlane = .05f; camera.farClipPlane = 60f;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.06f, .06f, .07f);
                camera.targetTexture = target; camera.enabled = false;
                return camera;
            }

            private void RenderFrame(int index)
            {
                BowPresentation bow = _closeOnBow ? _root.GetComponentInChildren<BowPresentation>() : null;
                if (bow != null)
                {
                    Vector3 grip = bow.transform.position;
                    _front.transform.SetPositionAndRotation(grip + new Vector3(.42f, .22f, .74f), Quaternion.LookRotation(-new Vector3(.42f, .22f, .74f)));
                    _side.transform.SetPositionAndRotation(grip + new Vector3(-.88f, .12f, .05f), Quaternion.LookRotation(-new Vector3(-.88f, .12f, .05f)));
                    _front.fieldOfView = _side.fieldOfView = 24f;
                }
                _front.Render();
                _side.Render();
                RenderTexture.active = _frontTarget;
                _read.ReadPixels(new Rect(0, 0, FrameWidth / 2, FrameHeight), 0, 0);
                RenderTexture.active = _sideTarget;
                _read.ReadPixels(new Rect(0, 0, FrameWidth / 2, FrameHeight), FrameWidth / 2, 0);
                _read.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(_framesTo, "f" + index.ToString("0000") + ".png"), _read.EncodeToPNG());
                if (index == 0) LogRenderers();
            }

            /// <summary>What the first frame drew from: every renderer of the staged body and weapons.</summary>
            private void LogRenderers()
            {
                var text = new System.Text.StringBuilder("[ClassModelFrames] " + Path.GetFileName(_framesTo) + " renderers:");
                foreach (Renderer r in _root.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    Material material = r.sharedMaterial;
                    text.Append("\n  ").Append(r.name).Append(r is SkinnedMeshRenderer ? " (skinned)" : "")
                        .Append(" active ").Append(r.gameObject.activeInHierarchy).Append(" enabled ").Append(r.enabled)
                        .Append(" visible ").Append(r.isVisible).Append(" bounds ").Append(r.bounds.center.ToString("F2")).Append(" size ").Append(r.bounds.size.ToString("F2"))
                        .Append(" mesh ").Append(mesh != null ? mesh.name + " " + mesh.vertexCount + " verts" : "none")
                        .Append(" shader ").Append(material != null && material.shader != null ? material.shader.name + (material.shader.isSupported ? "" : " UNSUPPORTED") : "none");
                }
                Debug.Log(text.ToString());
            }

            // The rig's rest rotations, from the avatar's own skeleton description (the prefab is saved in its idle pose).
            private void RestFromAvatar()
            {
                Avatar avatar = _animator.avatar;
                var local = avatar.humanDescription.skeleton.ToDictionary(b => b.name, b => b.rotation);
                foreach (HumanBodyBones b in Bones.Concat(Axes.Select(a => a.Bone)).Distinct())
                {
                    if (b == HumanBodyBones.LastBone) continue;
                    Transform t = _animator.GetBoneTransform(b);
                    if (t == null) continue;
                    Quaternion r = Quaternion.identity;
                    for (Transform x = t; x != null && x != _animator.transform; x = x.parent)
                        r = (local.TryGetValue(x.name, out Quaternion q) ? q : x.localRotation) * r;
                    _rest[b] = _animator.transform.rotation * r;
                }
            }

            public Vector3 Ground()
            {
                Vector3 hips = Pelvis();
                return new Vector3(hips.x, EmberdelveViewmodelPreview.Origin.y, hips.z);
            }

            /// <summary>The point at a fraction of the trunk's line from the hip joints' midpoint through the spine bones to the neck.</summary>
            private Vector3 SpineAt(float fraction)
            {
                var line = new List<Vector3> { Pelvis() };
                foreach (HumanBodyBones b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck })
                {
                    Transform t = _animator.GetBoneTransform(b);
                    if (t != null) line.Add(t.position);
                }
                float total = 0f;
                for (int k = 1; k < line.Count; k++) total += Vector3.Distance(line[k - 1], line[k]);
                float want = total * fraction;
                for (int k = 1; k < line.Count; k++)
                {
                    float d = Vector3.Distance(line[k - 1], line[k]);
                    if (want <= d && d > 1e-6f) return Vector3.Lerp(line[k - 1], line[k], want / d);
                    want -= d;
                }
                return line[line.Count - 1];
            }

            /// <summary>The hip joints' midpoint (the reference's pelvis bone stands there).</summary>
            private Vector3 Pelvis()
            {
                Transform l = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg), r = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                return l != null && r != null ? (l.position + r.position) * .5f : _animator.GetBoneTransform(HumanBodyBones.Hips).position;
            }

            /// <summary>The body's root on the ground in the clip's frame (cm).</summary>
            public Vector3 RootAt() => Local(_root.transform.position);

            /// <summary>Looks up (+) or down by a view pitch in degrees, from the same eye.</summary>
            public void Look(float pitchUp) => _frame = new SwingFrame(_frame.Eye, Quaternion.Euler(-pitchUp, 0f, 0f));

            public void Hold(float seconds, bool guard, List<string> record)
            {
                for (int f = 0; f / Hz <= seconds + 1e-4f; f++) Step(null, default, guard, false, 0f, default, record);
            }

            public void Step(SwingPatternData pattern, SwingTiming timing, bool guard, bool swing, float elapsed, CombatReactionState reaction, List<string> record)
            {
                float dt = 1f / Hz;
                _clock += dt;
                if (_idle != null)
                {
                    float idleAt = _idle.length > 0f ? Mathf.Repeat(_clock / _idle.length, 1f) : 0f;
                    EmberdelveFirstPersonArms.Evaluate(_animator, _idle, idleAt * _idle.length);
                    EmberdelveAvatarReview.OverlayArms(_animator, _arms, _idle, idleAt);
                }
                _p.Present(_weapon.weaponId, "", pattern != null ? pattern.patternId : "", guard, swing, elapsed, timing, _frame, bot: true);
                if (_weapon.IsRanged)
                {
                    _p.PresentCrossbowLoaded(_weapon.weaponId, Loaded);
                    _p.PresentDraw(_weapon.weaponId, Drawing, Charge);
                    _p.PresentReload(_weapon.weaponId, Reloading, Progress);
                }
                _p.PresentReaction(reaction);
                _p.PoseNow(dt);
                if (record != null && _weapon.IsRanged)
                {
                    Gap(true, ref _leftGap);
                    if (_p.RangedRightHolds) Gap(false, ref _rightGap);
                }
                if (record != null)
                {
                    record.Add(Frame((record.Count) / Hz));
                    if (_framesTo != null) RenderFrame(record.Count - 1);
                }
            }

            private Vector3 Local(Vector3 world) => (world - Origin) * 100f;

            private string Frame(float t)
            {
                var sb = new StringBuilder();
                sb.Append("{\"t\":").Append(S(t)).Append(",\"p\":[");
                for (int i = 0; i < Bones.Length; i++)
                {
                    Vector3 p;
                    if (Bones[i] == HumanBodyBones.LastBone) p = _frame.Eye;
                    else if (Bones[i] == HumanBodyBones.Hips) p = Pelvis();
                    else if (i >= 1 && i <= 3) p = SpineAt(SpineFractions[i - 1]);
                    else
                    {
                        Transform b = _animator.GetBoneTransform(Bones[i]);
                        if (b == null && Bones[i] == HumanBodyBones.UpperChest) b = _animator.GetBoneTransform(HumanBodyBones.Chest);
                        p = b != null ? b.position : Vector3.zero;
                    }
                    sb.Append(i > 0 ? "," : "").Append(V(Local(p)));
                }
                sb.Append("],\"axes\":{");
                bool firstAxis = true;
                foreach (var (name, bone) in Axes)
                {
                    HumanBodyBones use = bone;
                    Transform b = _animator.GetBoneTransform(use);
                    if (b == null && use == HumanBodyBones.UpperChest) { use = HumanBodyBones.Chest; b = _animator.GetBoneTransform(use); }
                    if (b == null || !_rest.TryGetValue(use, out Quaternion rest)) continue;
                    Quaternion turn = b.rotation * Quaternion.Inverse(rest);
                    sb.Append(firstAxis ? "" : ",").Append('"').Append(name).Append("\":{\"fwd\":").Append(V(turn * Vector3.forward)).Append(",\"up\":").Append(V(turn * Vector3.up)).Append('}');
                    firstAxis = false;
                }
                sb.Append("},\"weapon\":{");
                Transform held = _root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "RemoteMainHand");
                if (held != null && held.gameObject.activeInHierarchy)
                {
                    Vector3 grip = held.position, tip = grip;
                    float far = -1f;
                    foreach (MeshFilter mf in held.GetComponentsInChildren<MeshFilter>())
                    {
                        if (mf.sharedMesh == null) continue;
                        foreach (Vector3 v in mf.sharedMesh.vertices)
                        {
                            Vector3 w = mf.transform.TransformPoint(v);
                            float d = (w - grip).sqrMagnitude;
                            if (d > far) { far = d; tip = w; }
                        }
                    }
                    BowPresentation bow = held.GetComponentInChildren<BowPresentation>();
                    if (_weapon.IsRanged && bow != null)
                    {
                        Transform b = bow.transform;
                        sb.Append("\"grip\":").Append(V(Local(b.position))).Append(",\"nock\":").Append(V(Local(b.TransformPoint(bow.Nock))))
                            .Append(",\"limb_a\":").Append(V(Local(b.TransformPoint(BowSolidGeometry.Curve(1f, -1, bow.Draw)))))
                            .Append(",\"limb_b\":").Append(V(Local(b.TransformPoint(BowSolidGeometry.Curve(1f, 1, bow.Draw)))));
                    }
                    else if (_weapon.IsRanged)
                    {
                        // The crossbow's axis ends: its farthest points ahead of and behind its origin along its own forward.
                        Transform c = held;
                        float ahead = 0f, behind = 0f;
                        foreach (MeshFilter mf in held.GetComponentsInChildren<MeshFilter>())
                        {
                            // The reload's goat's-foot lever is not part of the crossbow's own length.
                            if (mf.sharedMesh == null || !mf.gameObject.activeInHierarchy || mf.GetComponentInParent<CrossbowGoatsFoot>() != null) continue;
                            foreach (Vector3 v in mf.sharedMesh.vertices)
                            {
                                float z = c.InverseTransformPoint(mf.transform.TransformPoint(v)).z;
                                ahead = Mathf.Max(ahead, z); behind = Mathf.Min(behind, z);
                            }
                        }
                        sb.Append("\"grip\":").Append(V(Local(c.position))).Append(",\"front\":").Append(V(Local(c.TransformPoint(0f, 0f, ahead))))
                            .Append(",\"stock_end\":").Append(V(Local(c.TransformPoint(0f, 0f, behind))));
                    }
                    else sb.Append("\"grip\":").Append(V(Local(grip))).Append(",\"tip\":").Append(V(Local(tip)));
                }
                sb.Append("}}");
                return sb.ToString();
            }

            // How far each holding palm's centre is from the held weapon's surface (owner, 6 Dec 2026: "ПОЧЕМУ РУКИ НЕ НА ОРУЖИИ?").
            private struct GapStat { public float Max, Sum, MaxAt; public int Frames; public string MaxPart; public StringBuilder Timeline; }
            private GapStat _leftGap, _rightGap;

            private void Gap(bool left, ref GapStat stat)
            {
                Transform hand = _animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                Transform index = _animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
                Transform little = _animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
                Transform middle = _animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                Transform held = _root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "RemoteMainHand");
                if (hand == null || index == null || little == null || middle == null || held == null || !held.gameObject.activeInHierarchy) return;
                Vector3 k = (index.position - little.position).normalized;
                Vector3 f = Vector3.ProjectOnPlane(middle.position - hand.position, k).normalized;
                Vector3 palm = (left ? -1f : 1f) * Vector3.Cross(f, k).normalized;
                Vector3 centre = Vector3.Lerp(hand.position, middle.position, .8f) + palm * .025f;
                float best = float.PositiveInfinity; string part = "";
                bool list = stat.Frames == 0;
                var parts = list ? new StringBuilder() : null;
                foreach (MeshFilter mf in held.GetComponentsInChildren<MeshFilter>())
                {
                    Renderer r = mf.GetComponent<Renderer>();
                    if (list) parts.Append("\n    ").Append(mf.name).Append(" active ").Append(mf.gameObject.activeInHierarchy).Append(" drawn ").Append(r != null && r.enabled)
                        .Append(" centre ").Append(r != null ? (r.bounds.center - centre).ToString("F3") : "-").Append(" size ").Append(r != null ? r.bounds.size.ToString("F3") : "-").Append(" from the palm");
                    if (mf.sharedMesh == null || !mf.gameObject.activeInHierarchy || r == null || !r.enabled) continue;
                    Vector3[] v = mf.sharedMesh.vertices; int[] t = mf.sharedMesh.triangles;
                    Vector3 local = mf.transform.InverseTransformPoint(centre);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 c = ClosestOnTriangle(local, v[t[i]], v[t[i + 1]], v[t[i + 2]]);
                        float d = (mf.transform.TransformPoint(c) - centre).sqrMagnitude;
                        if (d < best) { best = d; part = mf.name; }
                    }
                }
                if (list) Debug.Log("[HandsOnWeapon] " + Path.GetFileName(_framesTo ?? "") + (left ? " left" : " right") + " palm at " + centre.ToString("F3") + ", weapon parts:" + parts);
                if (float.IsInfinity(best)) return;
                float cm = Mathf.Sqrt(best) * 100f;
                if (cm > stat.Max) { stat.Max = cm; stat.MaxAt = stat.Frames / Hz; stat.MaxPart = part; }
                // Every 0.2 s: the time, the nearest part and how far (a reload changes what each hand holds).
                if (stat.Frames % 6 == 0) (stat.Timeline ??= new StringBuilder()).Append(' ').Append((stat.Frames / Hz).ToString("0.0", CultureInfo.InvariantCulture))
                    .Append(':').Append(part).Append(':').Append(cm.ToString("0.0", CultureInfo.InvariantCulture));
                stat.Sum += cm; stat.Frames++;
            }

            public string GapReport()
            {
                string S1(in GapStat s) => s.Frames == 0 ? "not holding" : "max " + s.Max.ToString("0.0", CultureInfo.InvariantCulture) + " cm at "
                    + s.MaxAt.ToString("0.00", CultureInfo.InvariantCulture) + " s (" + s.MaxPart + "), mean " + (s.Sum / s.Frames).ToString("0.0", CultureInfo.InvariantCulture) + " cm over " + s.Frames + " frames";
                return "left palm to weapon " + S1(_leftGap) + "; right palm " + S1(_rightGap);
            }

            /// <summary>Each palm's nearest weapon part and its distance (cm) every 0.2 s, from the clip's start.</summary>
            public string GapTimeline() => "left" + (_leftGap.Timeline != null ? _leftGap.Timeline.ToString() : " -") + "\n    right" + (_rightGap.Timeline != null ? _rightGap.Timeline.ToString() : " -");

            private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 ab = b - a, ac = c - a, ap = p - a;
                float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
                if (d1 <= 0f && d2 <= 0f) return a;
                Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
                if (d3 >= 0f && d4 <= d3) return b;
                float vc = d1 * d4 - d3 * d2;
                if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
                Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
                if (d6 >= 0f && d5 <= d6) return c;
                float vb = d5 * d2 - d1 * d6;
                if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
                float va = d3 * d6 - d5 * d4;
                if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
                float denom = 1f / (va + vb + vc);
                return a + ab * (vb * denom) + ac * (vc * denom);
            }

            public void Dispose()
            {
                if (_front != null) _front.targetTexture = null;
                if (_side != null) _side.targetTexture = null;
                if (_frontTarget != null) Object.DestroyImmediate(_frontTarget);
                if (_sideTarget != null) Object.DestroyImmediate(_sideTarget);
                if (_read != null) Object.DestroyImmediate(_read);
                if (_root != null) Object.DestroyImmediate(_root);
            }
        }
    }
}
#endif
