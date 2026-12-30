#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Player;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Stills of the player's body with the arming sword at the moments the reference study renders its own body
    /// (Tools/DarkerReference/player_tp_pose_obj.py + render_tp_poses_blender.py): the ready stance, the held guard, each strike
    /// at phases 0.667, 1.25, 1.75, 2 and 3, a mid and a heavy held hit and being parried, from the same side and front cameras,
    /// so the two can be laid side by side. The body goes through the game's own presentation (<see cref="RemoteWeaponPresentation"/>
    /// and its sword table, <see cref="BodySwordMotion"/>) on the warrior class body with its idle and sword arm clips.
    /// Batch: -executeMethod Emberdelve.EditorTools.EmberdelveSwordPhaseSheet.RenderBatch (test mirror only).
    /// </summary>
    public static class EmberdelveSwordPhaseSheet
    {
        public const string Folder = "Logs/review/sword-phase-sheet";
        private const string SwordId = "arming_sword";
        private const int Size = 640;
        private const float EyeHeight = 1.66f, Fov = 50f, Pitch = 4f;
        // The cameras of the reference renders (body frame: x right, y up, z ahead; looking along -x and -z).
        private static readonly Vector3 SideCamera = new Vector3(2.6f, 1.25f, 0.35f), FrontCamera = new Vector3(0f, 1.25f, 3.0f);
        private static readonly float[] Phases = { 0.667f, 1.25f, 1.75f, 2f, 3f };

        private struct Scene
        {
            public string Name, Pattern; public bool Guard, Swing; public float Elapsed; public SwingTiming Timing; public CombatReactionState Reaction;
        }

        public static void RenderBatch()
        {
            if (EditorBuildSettings.scenes.Length > 0)
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, UnityEditor.SceneManagement.OpenSceneMode.Single);
            Render();
        }

        [MenuItem("Emberdelve/Debug/Render Sword Phase Sheet (Edit Mode)")]
        public static void Render()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[PhaseSheet] leave Play mode first"); return; }
            WeaponData sword = EmberdelveViewmodelPreview.FindWeapon(SwordId);
            CharacterClassData warrior = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
            if (sword == null || warrior == null || warrior.characterVisual == null) { Debug.LogError("[PhaseSheet] no arming_sword or warrior body"); return; }
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.CreateDirectory(Folder);
            var tuning = new CombatFlowTuning();
            var scenes = new List<Scene> { new Scene { Name = "ready" }, new Scene { Name = "guard", Guard = true } };
            string[] labels = { "cut1", "cut2", "thrust" };
            for (int step = 0; step < sword.comboSteps.Length && step < labels.Length; step++)
            {
                ComboStep cs = sword.comboSteps[step];
                SwingPatternData pattern = sword.swingPatterns[cs.patternIndex];
                SwingTiming timing = pattern.TimingFor(cs.windupScale, cs.recoveryScale, step == sword.comboSteps.Length - 1 ? sword.comboFinisherRecovery : 0f, cs.activeScale);
                AddStrike(scenes, labels[step], pattern, timing);
            }
            if (sword.riposteSwingPatterns != null && sword.riposteSwingPatterns.Length > 0)
            {
                SwingPatternData riposte = sword.swingPatterns[sword.riposteSwingPatterns[0]];
                AddStrike(scenes, "riposte", riposte, riposte.Timing);
            }
            AddReaction(scenes, "block_mid_s0_35", CombatReactionKind.BlockMid, CombatReactionRules.BlockSeconds(CombatReactionKind.BlockMid, tuning), 0.35f, true);
            AddReaction(scenes, "block_heavy_s0_35", CombatReactionKind.BlockHeavy, CombatReactionRules.BlockSeconds(CombatReactionKind.BlockHeavy, tuning), 0.35f, true);
            AddReaction(scenes, "deflected_s0_2", CombatReactionKind.Deflected, tuning.deflectedSeconds, 0.2f, false);

            GameObject prefab = warrior.characterVisual;
            foreach (Scene scene in scenes)
            {
                foreach (bool side in new[] { true, false })
                {
                    Scene s = scene;
                    string path = Folder + "/" + s.Name + (side ? "_side" : "_front") + ".png";
                    EmberdelveViewmodelPreview.Capture(path, Size, Size, Fov, true, (root, camera) =>
                    {
                        Vector3 origin = EmberdelveViewmodelPreview.Origin;
                        camera.transform.SetPositionAndRotation(origin + (side ? SideCamera : FrontCamera), Quaternion.Euler(Pitch, side ? -90f : 180f, 0f));
                        string state = Pose(root, prefab, origin, s);
                        if (side) Debug.Log("[PhaseSheet] " + s.Name + ": " + state);
                    }, 0.05f);
                }
            }
            Debug.Log("[PhaseSheet] " + scenes.Count * 2 + " stills in " + Folder);
        }

        private static void AddStrike(List<Scene> scenes, string label, SwingPatternData pattern, in SwingTiming timing)
        {
            BodySwordMotion.TryFind(pattern.patternId, out BodySwordMotion.Move move);
            float tail = move != null ? move.TailSeconds : 0f;
            foreach (float phase in Phases)
                scenes.Add(new Scene
                {
                    Name = label + "_p" + phase.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture).Replace('.', '_'),
                    Pattern = pattern.patternId, Swing = true, Elapsed = BodySwordMotion.SecondsAt(phase, timing, tail), Timing = timing,
                });
        }

        private static void AddReaction(List<Scene> scenes, string name, CombatReactionKind kind, float seconds, float share, bool guard) =>
            scenes.Add(new Scene { Name = name, Guard = guard, Reaction = new CombatReactionState(kind, (1f - share) * seconds, seconds) });

        private static string Pose(Transform root, GameObject prefab, Vector3 origin, in Scene s)
        {
            var body = new GameObject("PlayerBody");
            body.transform.SetParent(root, false);
            body.transform.SetPositionAndRotation(origin, Quaternion.identity);
            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            model.transform.SetParent(body.transform, false);
            Animator animator = model.GetComponentInChildren<Animator>(true);
            AnimationClip idle = EmberdelveAvatarReview.FindClip(animator, "Idle");
            if (idle != null) EmberdelveFirstPersonArms.Evaluate(animator, idle, 0f);
            EmberdelveAvatarReview.OverlayArms(animator, EmberdelveEnemyVisualFactory.FindClip("Sword_Idle"), idle, 0f);

            var frame = new SwingFrame(origin + new Vector3(0f, EyeHeight, 0f), Quaternion.identity);
            var tracker = new BodySwordMotion.Tracker();
            // A still: the tracker is run once to settle (a held guard is up, nothing fades), then the body is posed from it.
            BodySwordMotion.Step(tracker, s.Pattern, s.Swing, s.Elapsed, s.Timing, false, 0f, 0f, s.Guard, s.Reaction, false, float.PositiveInfinity, out _);
            RemoteWeaponPresentation presentation = body.AddComponent<RemoteWeaponPresentation>();
            presentation.BindBody(body.transform, model);
            presentation.SwordTracker = tracker;
            presentation.Present(SwordId, "", s.Pattern ?? "", s.Guard, s.Swing, s.Elapsed, s.Timing, frame, bot: true);
            presentation.PresentReaction(s.Reaction);
            presentation.PoseNow(float.PositiveInfinity);
            return tracker.State + (presentation.PosedFromTable ? "" : " (not from the table)");
        }
    }
}
#endif
