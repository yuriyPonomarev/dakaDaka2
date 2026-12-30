#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Player;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Video frames (30 per second) of every melee combo and block, posed through the first-person driver the way the game drives it:
    /// combo steps chained through <see cref="FirstPersonArmsDriver.CutBlend"/> stepped at 60 Hz, the block raised and lowered with the
    /// driver's guard rates and its 0.14 s eased hand transition, the blade guard pose from <see cref="GuardBladePose"/>, then the held
    /// hits (light, mid, heavy) on the raised guard and a strike that is parried. The camera is carried by the combat eye
    /// (<see cref="CombatEyeMotion"/>) the way the game renders it, and the reactions push the hands (<see cref="CombatReactionPose"/>).
    /// Edit-mode renders without game audio; Tools/Art/assemble_combo_video.py turns the frames into MP4.
    /// Batch: -executeMethod Emberdelve.EditorTools.EmberdelveComboVideo.RenderBatch (test mirror only).
    /// </summary>
    public static class EmberdelveComboVideo
    {
        public const string Folder = "Logs/review/combo-video";
        private const int Width = 960, Height = 540;
        private const float Dt = 1f / 60f;
        private const float GuardTransitionSeconds = 0.14f;   // FirstPersonArmsDriver.GuardTransitionSeconds

        private static readonly string[][] Loadouts =
        {
            new[] { "ashen_short_sword", "emberbulwark_shield" },
            new[] { "arming_sword", null },
            new[] { "ember_rapier", null },
            new[] { "two_handed_sword", null },
        };

        public static void RenderBatch()
        {
            if (EditorBuildSettings.scenes.Length > 0)
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, UnityEditor.SceneManagement.OpenSceneMode.Single);
            Render();
        }

        public static void Render()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[ComboVideo] leave Play mode first"); return; }
            foreach (string[] loadout in Loadouts) Render(loadout[0], loadout[1]);
        }

        private static float FieldOfView()
        {
            GameConfig config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
            return config != null ? config.fieldOfView : 68f;
        }

        private static void Render(string swordId, string shieldId)
        {
            WeaponData sword = EmberdelveViewmodelPreview.FindWeapon(swordId);
            WeaponData shield = shieldId != null ? EmberdelveViewmodelPreview.FindWeapon(shieldId) : null;
            if (sword == null) { Debug.LogWarning("[ComboVideo] no weapon " + swordId); return; }
            string folder = Folder + "/" + swordId;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            float fov = FieldOfView();
            int frame = 0, tick = 0;

            // ---- block: 0.3 s at rest, press, hold until 1.3 s, release, 0.7 s more.
            bool bladeGuard = shield == null && sword.CanBlock;
            Vector3 restBase = FirstPersonArmsDriver.PatternRest;
            Quaternion restRotation = WeaponVisualRig.ReadyRotation;
            Vector3 guardBase = restBase; Quaternion guardRotation = restRotation;
            if (bladeGuard) GuardBladePose.ResolveRoot(Vector3.zero, Quaternion.identity, true, out guardBase, out guardRotation, sword.twoHanded);
            float guardBlend = 0f;
            bool held = false;
            float changedAt = float.NegativeInfinity;
            Vector3 fromBase = restBase; Quaternion fromRotation = restRotation;
            Vector3 shownBase = restBase; Quaternion shownRotation = restRotation;
            var eye = new CombatEyeMotion.Follower();
            bool shieldHeld = shield != null;
            for (float t = 0f; t < 2.0f; t += Dt, tick++)
            {
                bool want = t >= 0.3f && t < 1.3f;
                if (want != held)
                {
                    fromBase = shownBase; fromRotation = shownRotation;
                    changedAt = t;
                    held = want;
                }
                Vector3 targetBase = held ? guardBase : restBase;
                Quaternion targetRotation = held ? guardRotation : restRotation;
                float ease = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - changedAt) / GuardTransitionSeconds));
                shownBase = Vector3.Lerp(fromBase, targetBase, ease);
                shownRotation = Quaternion.Slerp(fromRotation, targetRotation, ease);
                float target = held ? 1f : 0f;
                guardBlend = Mathf.MoveTowards(guardBlend, target, (target > guardBlend ? FirstPersonArmsDriver.GuardRaiseRate : FirstPersonArmsDriver.GuardLowerRate) * Dt);
                Vector3 e = eye.Step(CombatEyeMotion.Guard(guardBlend, shieldHeld, sword.twoHanded), Dt);
                if (tick % 2 != 0) continue;
                Vector3 b = shownBase; Quaternion r = shownRotation; float g = guardBlend; bool h = held;
                Shoot(folder, frame++, fov, sword, shield, e, (driver, camera) =>
                {
                    driver.SetBlock(h);
                    driver.Pose(camera.transform, camera, b, r, g, Vector3.zero, Vector3.zero);
                });
            }

            // ---- held hits on the raised guard: light, mid, heavy (the reaction lengths of the reference), 0.3 s between them.
            int reactionFrames = 0;
            if (bladeGuard || shieldHeld)
            {
                CombatReactionKind[] hits = { CombatReactionKind.BlockWeak, CombatReactionKind.BlockMid, CombatReactionKind.BlockHeavy };
                float[] lengths = { 0.45f, 0.9f, 1.3f };
                for (int i = 0; i < hits.Length; i++)
                {
                    for (float t = 0f; t < lengths[i] + 0.3f; t += Dt, tick++)
                    {
                        guardBlend = Mathf.MoveTowards(guardBlend, 1f, FirstPersonArmsDriver.GuardRaiseRate * Dt);
                        var state = t < lengths[i] ? new CombatReactionState(hits[i], lengths[i] - t, lengths[i]) : CombatReactionState.None;
                        Vector3 e = eye.Step(CombatEyeMotion.Guard(guardBlend, shieldHeld, sword.twoHanded) + CombatEyeMotion.Reaction(state), Dt);
                        if (tick % 2 != 0) continue;
                        CombatReactionPose.Offset push = CombatReactionPose.Sample(state, shieldHeld);
                        float g = guardBlend;
                        reactionFrames++;
                        Shoot(folder, frame++, fov, sword, shield, e, (driver, camera) =>
                        {
                            driver.SetBlock(true);
                            driver.ReactionOffset = push;
                            driver.Pose(camera.transform, camera, guardBase, guardRotation, g, push.Right, push.Left);
                        });
                    }
                }
                for (float t = 0f; t < 0.5f; t += Dt, tick++)
                {
                    guardBlend = Mathf.MoveTowards(guardBlend, 0f, FirstPersonArmsDriver.GuardLowerRate * Dt);
                    Vector3 e = eye.Step(CombatEyeMotion.Guard(guardBlend, shieldHeld, sword.twoHanded), Dt);
                    if (tick % 2 != 0) continue;
                    float g = guardBlend;
                    reactionFrames++;
                    Shoot(folder, frame++, fov, sword, shield, e, (driver, camera) =>
                    {
                        driver.SetBlock(false);
                        driver.Pose(camera.transform, camera, Vector3.Lerp(restBase, guardBase, g), Quaternion.Slerp(restRotation, guardRotation, g), g, Vector3.zero, Vector3.zero);
                    });
                }
            }

            // ---- combo: the chain as a held attack plays it, then 0.6 s back to ready.
            var cut = new FirstPersonArmsDriver.CutBlend();
            FirstPersonArmsDriver.ReadyPoseFor(sword, null, out Vector3 readyHand, out Quaternion readyRotation);
            cut.SetReady(readyHand, readyRotation);
            float shieldLower = 0f, swingWeight = 0f;
            bool chain = sword.comboSteps != null && sword.comboSteps.Length > 0;
            int steps = chain ? sword.comboSteps.Length : 1;
            for (int step = 0; step <= steps; step++)
            {
                bool tail = step == steps;
                SwingPatternData pattern = null; SwingTiming timing = default;
                if (!tail && chain)
                {
                    ComboStep cs = sword.comboSteps[step];
                    pattern = sword.swingPatterns[cs.patternIndex];
                    timing = pattern.TimingFor(cs.windupScale, cs.recoveryScale, step == sword.comboSteps.Length - 1 ? sword.comboFinisherRecovery : 0f, cs.activeScale);
                }
                else if (!tail)
                {
                    pattern = sword.swingPatterns[0];
                    timing = pattern.Timing;
                }
                float length = tail ? 0.6f : timing.Total;
                for (float t = 0f; t < length; t += Dt, tick++)
                {
                    FirstPersonArmsDriver.SwingView view = cut.Step(!tail, pattern, timing, t, sword.twoHanded, Dt);
                    shieldLower = Mathf.MoveTowards(shieldLower, tail ? 0f : 1f, (tail ? FirstPersonArmsDriver.ShieldReturnRate : FirstPersonArmsDriver.ShieldDropRate) * Dt);
                    swingWeight = Mathf.MoveTowards(swingWeight, tail ? 0f : 1f, (tail ? 6f : 10f) * Dt);
                    Vector3 e = eye.Step(tail ? Vector3.zero : CombatEyeMotion.Swing(pattern, timing, t, sword.twoHanded), Dt);
                    if (tick % 2 != 0) continue;
                    float lower = shieldLower, weight = swingWeight;
                    Shoot(folder, frame++, fov, sword, shield, e, (driver, camera) =>
                    {
                        driver.SetBlock(false);
                        driver.Pose(camera.transform, camera, FirstPersonArmsDriver.PatternRest, WeaponVisualRig.ReadyRotation, 0f, Vector3.zero, Vector3.zero,
                            swingBlend: weight, strikeBlend: 0f, shieldLower: lower, swingTrail: 0f, swingView: view);
                    });
                }
            }
            // ---- a strike parried halfway through: the swing stops, the weapon drops and the eye lurches (Deflected, 1.267 s).
            int parriedFrames = 0;
            SwingPatternData first = sword.swingPatterns != null && sword.swingPatterns.Length > 0 ? sword.swingPatterns[chain ? sword.comboSteps[0].patternIndex : 0] : null;
            if (first != null)
            {
                SwingTiming ft = first.Timing;
                float parriedAt = ft.Windup + ft.Active * 0.5f, deflected = 1.267f;
                for (float t = 0f; t < parriedAt + deflected + 0.5f; t += Dt, tick++)
                {
                    bool swinging = t < parriedAt;
                    FirstPersonArmsDriver.SwingView view = cut.Step(swinging, first, ft, t, sword.twoHanded, Dt);
                    float since = t - parriedAt;
                    var state = !swinging && since < deflected ? new CombatReactionState(CombatReactionKind.Deflected, deflected - since, deflected) : CombatReactionState.None;
                    shieldLower = Mathf.MoveTowards(shieldLower, swinging ? 1f : 0f, (swinging ? FirstPersonArmsDriver.ShieldDropRate : FirstPersonArmsDriver.ShieldReturnRate) * Dt);
                    swingWeight = Mathf.MoveTowards(swingWeight, swinging ? 1f : 0f, (swinging ? 10f : 6f) * Dt);
                    Vector3 e = eye.Step((swinging ? CombatEyeMotion.Swing(first, ft, t, sword.twoHanded) : Vector3.zero) + CombatEyeMotion.Reaction(state), Dt);
                    if (tick % 2 != 0) continue;
                    CombatReactionPose.Offset push = CombatReactionPose.Sample(state, shieldHeld);
                    float lower = shieldLower, weight = swingWeight;
                    parriedFrames++;
                    Shoot(folder, frame++, fov, sword, shield, e, (driver, camera) =>
                    {
                        driver.SetBlock(false);
                        driver.ReactionOffset = push;
                        driver.Pose(camera.transform, camera, FirstPersonArmsDriver.PatternRest, WeaponVisualRig.ReadyRotation, 0f, push.Right, push.Left,
                            swingBlend: weight, strikeBlend: 0f, shieldLower: lower, swingTrail: 0f, swingView: view);
                    });
                }
            }
            File.WriteAllText(folder + "/info.json", "{\"weapon\":\"" + swordId + "\",\"shield\":" + (shieldId != null ? "\"" + shieldId + "\"" : "null") +
                ",\"fps\":30,\"frames\":" + frame + ",\"blockFrames\":60,\"reactionFrames\":" + reactionFrames + ",\"comboSteps\":" + steps + ",\"parriedFrames\":" + parriedFrames + "}");
            Debug.Log("[ComboVideo] " + swordId + ": " + frame + " frames");
        }

        private static void Shoot(string folder, int index, float fov, WeaponData sword, WeaponData shield, Vector3 eye, System.Action<FirstPersonArmsDriver, Camera> pose)
        {
            EmberdelveViewmodelPreview.Capture(folder + "/f" + index.ToString("0000") + ".png", Width, Height, fov, true, (root, camera) =>
            {
                // The combat eye moves the camera itself here (an edit-mode still has no aim to keep); the arms are its children.
                camera.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin + new Vector3(0f, 1.66f, 0f) + eye, Quaternion.identity);
                GameObject back = GameObject.CreatePrimitive(PrimitiveType.Cube);
                back.transform.SetParent(root, false);
                back.transform.localPosition = new Vector3(0f, 1.5f, 3.5f);
                back.transform.localScale = new Vector3(8f, 3f, 0.3f);
                Collider collider = back.GetComponent<Collider>();
                if (collider != null) Object.DestroyImmediate(collider);
                Material wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Stone_Wall.mat");
                if (wall != null) back.GetComponent<Renderer>().sharedMaterial = wall;

                WeaponViewModelSet set = WeaponViewModelSet.Load();
                GameObject arms = (GameObject)PrefabUtility.InstantiatePrefab(set.armsPrefab);
                arms.transform.SetParent(camera.transform, false);
                FirstPersonArmsDriver driver = arms.GetComponent<FirstPersonArmsDriver>();
                driver.Bind(null, camera, set);
                driver.SetWeapons(sword, shield);
                EmberdelveFirstPersonArms.PoseInstance(arms, AssetDatabase.LoadAssetAtPath<AnimationClip>(EmberdelveFirstPersonArms.ClipPath(FirstPersonArmsDriver.IdleState)), 0.3f);
                pose(driver, camera);
            }, 0.05f);
        }
    }
}
#endif
