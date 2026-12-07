using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Player;
using Part = Emberdelve.EditorTools.EmberdelveBodyContacts.Part;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Holds every human animation of the project to the skeleton rules (owner, 6 Dec 2026: joint ranges and no limb or weapon
    /// passing through the body apply to all animations): <see cref="HumanJointRanges"/> for the joints, <see cref="EmberdelveBodyContacts"/>
    /// for the meshes. Three kinds of subject:
    /// - body: a class body (other players, bots) posed by the game's own presentation (<see cref="RemoteWeaponPresentation"/>)
    ///   with each melee weapon through ready, guard, the whole combo, the riposte and the reactions, and with each bow and
    ///   crossbow through ready, the shot, the reload, the guard and the blocks, at 60 Hz with its state carried from frame
    ///   to frame as in the game;
    /// - first person: the first-person arms posed by their driver for each melee weapon's patterns, at 60 Hz, and for each
    ///   bow and crossbow through the guard, the draw and the reload;
    /// - clip: every clip of every humanoid character prefab (mobs, class bodies, arms), sampled alone at 30 Hz.
    /// Writes Logs/review/anatomy-audit/report.md and report.json. Batch: -executeMethod Emberdelve.EditorTools.EmberdelveAnatomyAudit.RunBatch (test mirror only).
    /// </summary>
    public static class EmberdelveAnatomyAudit
    {
        public const string Folder = "Logs/review/anatomy-audit";
        /// <summary>Degrees past a range, and metres of depth, below which a frame is not counted (reading noise).</summary>
        public const float AngleTolerance = 1f, DepthTolerance = .005f, StretchTolerance = .01f;
        private const float EyeHeight = 1.66f, BodyRate = 60f, ClipRate = 30f;
        private static readonly string[] PrefabFolders = { "Assets/Emberdelve", "Assets/DakaDakaCryptDemo" };

        /// <summary>What one subject showed: frames, and per joint and per pair of parts the worst and how often.</summary>
        public sealed class Subject
        {
            public string Kind, Name, Coverage = "";
            public int Frames;
            public readonly float[] Worst = new float[HumanJointRanges.MotionCount * 2], WorstValue = new float[HumanJointRanges.MotionCount * 2];
            public readonly string[] WorstAt = new string[HumanJointRanges.MotionCount * 2];
            public readonly int[] Over = new int[HumanJointRanges.MotionCount * 2];
            public readonly bool[] Read = new bool[HumanJointRanges.MotionCount * 2];
            public readonly Dictionary<string, Contact> Contacts = new Dictionary<string, Contact>();
            public int FramesWithFault, StretchFrames;
            public float Stretch; public string StretchAt;
            /// <summary>
            /// Bodies only: the most each hand turned against its upper arm in one frame (degrees per 1/60 s; right, left) and
            /// where. A hand flipping from one end of the forearm's turn to the other shows as 150 degrees or more.
            /// </summary>
            public readonly float[] HandTurn = new float[2];
            public readonly string[] HandTurnAt = new string[2];
            /// <summary>
            /// Bodies only: the largest change of each hand's turning speed in the body's space from one frame to the next (degrees
            /// per 1/60 s, per 1/60 s; right, left) and where. A cut speeds up and slows down over several frames; a hand or a whole
            /// arm that jumps and comes back shows as the jump and its return added together.
            /// </summary>
            public readonly float[] HandJerk = new float[2];
            public readonly string[] HandJerkAt = new string[2];
        }

        public sealed class Contact { public int Frames; public float Depth; public string At, First; public int Crossings; }

        /// <summary>Joint lines of a subject past their ranges: "motion side: worst (range) at".</summary>
        public static List<string> JointFaults(Subject s)
        {
            var list = new List<string>();
            for (int i = 0; i < s.Worst.Length; i++)
            {
                if (s.Over[i] == 0) continue;
                var motion = (HumanJointRanges.Motion)(i / 2);
                HumanJointRanges.Range r = HumanJointRanges.Ranges[i / 2];
                list.Add(motion + (HumanJointRanges.Paired(motion) ? (i % 2 == 0 ? " R" : " L") : "") + ": " + F(s.WorstValue[i]) + " (" + F(r.Min, "0") + ".." + F(r.Max, "0") + ") at " + s.WorstAt[i] + ", " + s.Over[i] + " frames");
            }
            return list;
        }

        public static void RunBatch()
        {
            int faults = Run();
            Debug.Log("[AnatomyAudit] done, subjects with faults: " + faults);
        }

        [MenuItem("Emberdelve/Debug/Anatomy Audit (Edit Mode)")]
        public static int Run()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[AnatomyAudit] leave Play mode first"); return -1; }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(Folder);
            var subjects = new List<Subject>();
            var weapons = Melee();
            try
            {
                foreach (string classPath in new[] { "Assets/Emberdelve/Data/Class_Warrior.asset", "Assets/Emberdelve/Data/Class_Archer.asset" })
                {
                    var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>(classPath);
                    if (data == null || data.characterVisual == null) continue;
                    foreach (WeaponData weapon in weapons) Progress(subjects, AuditBody(data.characterVisual, Path.GetFileNameWithoutExtension(classPath), weapon));
                    foreach (WeaponData weapon in Ranged()) Progress(subjects, AuditBody(data.characterVisual, Path.GetFileNameWithoutExtension(classPath), weapon));
                }
                foreach (WeaponData weapon in weapons) { Subject s = AuditFirstPerson(weapon); if (s != null) Progress(subjects, s); }
                foreach (WeaponData weapon in Ranged()) { Subject s = AuditFirstPersonRanged(weapon); if (s != null) Progress(subjects, s); }
                foreach (GameObject prefab in HumanPrefabs()) foreach (Subject s in AuditClips(prefab)) Progress(subjects, s);
            }
            finally { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }
            return Write(subjects);
        }

        private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();

        private static void Progress(List<Subject> subjects, Subject s)
        {
            subjects.Add(s);
            Debug.Log("[AnatomyAudit] " + subjects.Count + ": " + s.Name + ", " + s.Frames + " frames, " + s.FramesWithFault + " with a fault, " + (Clock.ElapsedMilliseconds / 1000f).ToString("0", CultureInfo.InvariantCulture) + " s");
        }

        /// <summary>The bows and crossbows a body can hold (one per weapon id).</summary>
        public static List<WeaponData> Ranged()
        {
            var list = new List<WeaponData>();
            foreach (string guid in AssetDatabase.FindAssets("t:WeaponData"))
            {
                var w = AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GUIDToAssetPath(guid));
                if (w == null || !w.IsRanged || list.Any(x => x.weaponId == w.weaponId)) continue;
                list.Add(w);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.weaponId, b.weaponId));
            return list;
        }

        /// <summary>The melee weapons a body can swing (one per weapon id).</summary>
        public static List<WeaponData> Melee()
        {
            var list = new List<WeaponData>();
            foreach (string guid in AssetDatabase.FindAssets("t:WeaponData"))
            {
                var w = AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GUIDToAssetPath(guid));
                if (w == null || w.IsRanged || w.isUnarmed || w.IsShield || w.weaponId == HandheldTorchVisual.WeaponId) continue;
                if (w.swingPatterns == null || w.swingPatterns.Length == 0 || w.comboSteps == null || w.comboSteps.Length == 0) continue;
                if (list.Any(x => x.weaponId == w.weaponId)) continue;
                list.Add(w);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.weaponId, b.weaponId));
            return list;
        }

        // ---- What a frame is checked for ------------------------------------------------------------------------------------

        private static readonly float[] Values = new float[HumanJointRanges.MotionCount * 2];

        private static void Check(Subject s, HumanJointRanges.Body body, EmberdelveBodyContacts contacts, string at)
        {
            s.Frames++;
            bool fault = false;
            HumanJointRanges.Measure(body, Values);
            for (int i = 0; i < Values.Length; i++)
            {
                float v = Values[i];
                if (float.IsNaN(v)) continue;
                s.Read[i] = true;
                float beyond = HumanJointRanges.Ranges[i / 2].Beyond(v);
                if (beyond <= AngleTolerance) continue;
                fault = true; s.Over[i]++;
                if (beyond > s.Worst[i]) { s.Worst[i] = beyond; s.WorstValue[i] = v; s.WorstAt[i] = at; }
            }
            float stretch = body.Stretch();
            if (stretch > StretchTolerance)
            {
                fault = true; s.StretchFrames++;
                if (stretch > s.Stretch) { s.Stretch = stretch; s.StretchAt = at; }
            }
            if (contacts != null)
            {
                contacts.Sample();
                foreach (EmberdelveBodyContacts.Hit hit in contacts.Test())
                {
                    if (hit.Depth < DepthTolerance) continue;
                    fault = true;
                    string key = hit.A + " / " + hit.B;
                    if (!s.Contacts.TryGetValue(key, out Contact c)) s.Contacts[key] = c = new Contact { First = at };
                    c.Frames++; c.Crossings = Mathf.Max(c.Crossings, hit.Crossings);
                    if (hit.Depth > c.Depth) { c.Depth = hit.Depth; c.At = at; }
                }
            }
            if (fault) s.FramesWithFault++;
        }

        // ---- Bodies posed by the game's presentation --------------------------------------------------------------------

        private sealed class BodyRun
        {
            public Subject S; public GameObject Root; public Animator Animator; public AnimationClip Idle, Arms; public RemoteWeaponPresentation P;
            public BodySwordMotion.Tracker Table = new BodySwordMotion.Tracker(); public HumanJointRanges.Body Body; public EmberdelveBodyContacts Contacts;
            public WeaponData Weapon; public float Clock; public SwingFrame Frame;
            public bool Drawing, Reloading, Loaded; public float Charge, Progress;
            public int Steps; public System.Diagnostics.Stopwatch Watch = System.Diagnostics.Stopwatch.StartNew();
            public readonly Quaternion[] LastHand = new Quaternion[2]; public bool HasLastHand;
            public readonly Quaternion[] LastWorld = new Quaternion[2]; public readonly Vector3[] LastSpin = new Vector3[2]; public bool HasLastSpin;
        }

        // How far each hand turned against its upper arm since the last frame (the forearm's turn and the wrist together).
        private static void CheckHandTurn(BodyRun run, string at, float dt)
        {
            HumanJointRanges.Body body = run.Body;
            for (int side = 0; side < 2; side++)
            {
                Transform upper = body.UpperArm[side], hand = body.Hand[side];
                if (upper == null || hand == null) continue;
                Quaternion q = Quaternion.Inverse(upper.rotation) * hand.rotation;
                Quaternion w = Quaternion.Inverse(run.Root.transform.rotation) * hand.rotation;
                float scale = (1f / 60f) / Mathf.Max(dt, 1e-4f);
                if (run.HasLastHand)
                {
                    float turn = Quaternion.Angle(run.LastHand[side], q) * scale;
                    if (turn > run.S.HandTurn[side]) { run.S.HandTurn[side] = turn; run.S.HandTurnAt[side] = at; }
                    (w * Quaternion.Inverse(run.LastWorld[side])).ToAngleAxis(out float angle, out Vector3 axis);
                    if (angle > 180f) angle -= 360f;
                    Vector3 spin = float.IsNaN(axis.x) ? Vector3.zero : axis * (angle * scale);
                    if (run.HasLastSpin)
                    {
                        float jerk = (spin - run.LastSpin[side]).magnitude * scale;
                        if (jerk > run.S.HandJerk[side]) { run.S.HandJerk[side] = jerk; run.S.HandJerkAt[side] = at; }
                    }
                    run.LastSpin[side] = spin;
                }
                run.LastHand[side] = q; run.LastWorld[side] = w;
            }
            run.HasLastSpin = run.HasLastHand;
            run.HasLastHand = true;
        }

        /// <summary>A class body with a melee weapon through the game's presentation (see the class summary); <paramref name="meshes"/> off reads only the joints.</summary>
        public static Subject AuditBody(GameObject prefab, string className, WeaponData weapon, bool meshes = true)
        {
            var s = new Subject { Kind = "body", Name = className.Replace("Class_", "") + " body, " + weapon.weaponId };
            var run = new BodyRun { S = s, Weapon = weapon };
            run.Root = new GameObject("AuditBody");
            run.Root.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin, Quaternion.identity);
            try
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                model.transform.SetParent(run.Root.transform, false);
                run.Animator = model.GetComponentInChildren<Animator>(true);
                run.Body = HumanJointRanges.Body.From(run.Animator);
                if (run.Body == null) { s.Coverage = "not humanoid"; return s; }
                run.Idle = EmberdelveAvatarReview.FindClip(run.Animator, "Idle");
                run.Arms = EmberdelveEnemyVisualFactory.FindClip("Sword_Idle");
                run.P = run.Root.AddComponent<RemoteWeaponPresentation>();
                run.P.BindBody(run.Root.transform, model);
                run.P.SwordTracker = run.Table;
                run.Frame = new SwingFrame(EmberdelveViewmodelPreview.Origin + new Vector3(0f, EyeHeight, 0f), Quaternion.identity);
                // The weapon object exists after the first Present; the contacts are bound after it.
                Step(run, null, default, false, false, 0f, default, 0f, "bind", check: false);
                if (meshes) run.Contacts = new EmberdelveBodyContacts(run.Animator, run.Root.transform);
                s.Coverage = (run.Contacts != null ? run.Contacts.Coverage : "joints only") +
                             (BodySwordMotion.Covers(weapon) || BodyRangedMotion.Covers(weapon) ? "; posed from the measured table" : "; posed by the arm solver");

                var tuning = new CombatFlowTuning();
                float dt = 1f / BodyRate;
                if (weapon.IsRanged) { RangedScript(run, tuning, dt); return s; }
                Hold(run, "ready", .5f, dt, guard: false);
                Look(run, "look", dt, guard: false);
                Hold(run, "guard", 1f, dt, guard: true);
                Look(run, "look in guard", dt, guard: true);
                Hold(run, "lower", .5f, dt, guard: false);
                for (int step = 0; step < weapon.comboSteps.Length; step++)
                {
                    ComboStep cs = weapon.comboSteps[step];
                    if (cs.patternIndex < 0 || cs.patternIndex >= weapon.swingPatterns.Length) continue;
                    SwingPatternData pattern = weapon.swingPatterns[cs.patternIndex];
                    SwingTiming timing = pattern.TimingFor(cs.windupScale, cs.recoveryScale, step == weapon.comboSteps.Length - 1 ? weapon.comboFinisherRecovery : 0f, cs.activeScale);
                    Strike(run, "combo " + (step + 1) + " " + pattern.patternId, pattern, timing, dt);
                }
                Hold(run, "after combo", 1f, dt, guard: false);
                if (weapon.riposteSwingPatterns != null && weapon.riposteSwingPatterns.Length > 0)
                {
                    SwingPatternData riposte = weapon.swingPatterns[weapon.riposteSwingPatterns[0]];
                    Hold(run, "guard before riposte", .5f, dt, guard: true);
                    Strike(run, "riposte " + riposte.patternId, riposte, riposte.Timing, dt);
                    Hold(run, "after riposte", 1f, dt, guard: false);
                }
                Hold(run, "guard", .4f, dt, guard: true);
                React(run, "block mid", CombatReactionKind.BlockMid, CombatReactionRules.BlockSeconds(CombatReactionKind.BlockMid, tuning), dt, guard: true);
                React(run, "block heavy", CombatReactionKind.BlockHeavy, CombatReactionRules.BlockSeconds(CombatReactionKind.BlockHeavy, tuning), dt, guard: true);
                Hold(run, "lower", .5f, dt, guard: false);
                SwingPatternData first = weapon.swingPatterns[Mathf.Clamp(weapon.comboSteps[0].patternIndex, 0, weapon.swingPatterns.Length - 1)];
                SwingTiming t0 = first.Timing;
                for (float e = 0f; e < t0.ActiveEnd; e += dt) Step(run, first, t0, false, true, e, default, dt, "parried strike " + Seconds(e));
                React(run, "parried", CombatReactionKind.Deflected, tuning.deflectedSeconds, dt, guard: false);
                Hold(run, "after parried", 1f, dt, guard: false);
            }
            finally
            {
                run.Contacts?.Dispose();
                Object.DestroyImmediate(run.Root);
            }
            return s;
        }

        /// <summary>
        /// A bow or crossbow through ready, the shot (a bow drawn, held at full draw and loosed; a crossbow fired), the
        /// reload, the guard and the three blocks, fed as the game feeds a remote body (draw charge, reload progress, loaded).
        /// </summary>
        private static void RangedScript(BodyRun run, CombatFlowTuning tuning, float dt)
        {
            WeaponData w = run.Weapon;
            bool crossbow = BodyRangedMotion.IsCrossbow(w);
            run.Loaded = crossbow;
            Hold(run, "ready", 1f, dt, guard: false);
            Look(run, "look", dt, guard: false);
            if (crossbow)
            {
                run.Loaded = false;
                Hold(run, "shot", 1f, dt, guard: false);
            }
            else
            {
                run.Drawing = true;
                for (float t = 0f; t < w.drawTime + 1.5f; t += dt)
                {
                    run.Charge = Mathf.Clamp01(t / Mathf.Max(w.drawTime, .01f));
                    Step(run, null, default, false, false, 0f, default, dt, (t < w.drawTime ? "draw " : "full draw ") + Seconds(t));
                }
                run.Drawing = false;
                Hold(run, "loosed", 1f, dt, guard: false);
                run.Charge = 0f;
            }
            run.Reloading = true;
            float reload = Mathf.Max(w.reloadTime, .1f);
            for (float t = 0f; t < reload; t += dt)
            {
                run.Progress = Mathf.Clamp01(t / reload);
                Step(run, null, default, false, false, 0f, default, dt, "reload " + Seconds(t));
            }
            run.Reloading = false; run.Progress = 0f;
            if (crossbow) run.Loaded = true;
            Hold(run, "after reload", 1f, dt, guard: false);
            if (!w.CanRangedGuard) return;
            Hold(run, "guard", 1f, dt, guard: true);
            Look(run, "look in guard", dt, guard: true);
            React(run, "block weak", CombatReactionKind.BlockWeak, CombatReactionRules.BlockSeconds(CombatReactionKind.BlockWeak, tuning), dt, guard: true);
            React(run, "block mid", CombatReactionKind.BlockMid, CombatReactionRules.BlockSeconds(CombatReactionKind.BlockMid, tuning), dt, guard: true);
            React(run, "block heavy", CombatReactionKind.BlockHeavy, CombatReactionRules.BlockSeconds(CombatReactionKind.BlockHeavy, tuning), dt, guard: true);
            Hold(run, "lower", 1f, dt, guard: false);
        }

        private static void Hold(BodyRun run, string label, float seconds, float dt, bool guard)
        {
            for (float t = 0f; t < seconds; t += dt) Step(run, null, default, guard, false, 0f, default, dt, label + " " + Seconds(t));
        }

        /// <summary>How long <see cref="LookPitch"/> sweeps the view (s).</summary>
        public const float LookSeconds = 7f;
        private static readonly Vector2[] LookKeys =
        {
            new Vector2(0f, 0f), new Vector2(.4f, 0f), new Vector2(1.2f, 45f), new Vector2(1.5f, 45f), new Vector2(2f, 85f), new Vector2(2.4f, 85f),
            new Vector2(3.4f, 0f), new Vector2(3.7f, 0f), new Vector2(4.5f, -45f), new Vector2(4.8f, -45f), new Vector2(5.3f, -85f), new Vector2(5.7f, -85f),
            new Vector2(6.7f, 0f), new Vector2(7f, 0f),
        };

        /// <summary>
        /// The view pitch (degrees, + up) of the review's look sweep at a time: level, up to 45 and 85 (PlayerLook's limit),
        /// level, down to -45 and -85, level, holding at each, eased between (at most about 130 degrees a second).
        /// </summary>
        public static float LookPitch(float t)
        {
            if (t <= LookKeys[0].x) return LookKeys[0].y;
            for (int k = 1; k < LookKeys.Length; k++)
                if (t <= LookKeys[k].x)
                    return Mathf.Lerp(LookKeys[k - 1].y, LookKeys[k].y, Mathf.SmoothStep(0f, 1f, (t - LookKeys[k - 1].x) / (LookKeys[k].x - LookKeys[k - 1].x)));
            return LookKeys[LookKeys.Length - 1].y;
        }

        /// <summary>The view swept up and down (<see cref="LookPitch"/>): the body leans towards it (BodyAimOffset), then level again.</summary>
        private static void Look(BodyRun run, string label, float dt, bool guard)
        {
            SwingFrame level = run.Frame;
            for (float t = 0f; t < LookSeconds; t += dt)
            {
                float pitch = LookPitch(t);
                run.Frame = new SwingFrame(level.Eye, Quaternion.Euler(-pitch, 0f, 0f));
                Step(run, null, default, guard, false, 0f, default, dt, label + " " + pitch.ToString("0") + " deg " + Seconds(t));
            }
            run.Frame = level;
        }

        private static void Strike(BodyRun run, string label, SwingPatternData pattern, SwingTiming timing, float dt)
        {
            for (float e = 0f; e < timing.Total; e += dt) Step(run, pattern, timing, false, true, e, default, dt, label + " " + Seconds(e));
        }

        private static void React(BodyRun run, string label, CombatReactionKind kind, float seconds, float dt, bool guard)
        {
            for (float t = 0f; t < seconds; t += dt)
                Step(run, null, default, guard, false, 0f, new CombatReactionState(kind, seconds - t, seconds), dt, label + " " + Seconds(t));
        }

        private static void Step(BodyRun run, SwingPatternData pattern, SwingTiming timing, bool guard, bool swing, float elapsed, CombatReactionState reaction, float dt, string at, bool check = true)
        {
            run.Clock += dt;
            if (run.Idle != null)
            {
                float idleAt = run.Idle.length > 0f ? Mathf.Repeat(run.Clock / run.Idle.length, 1f) : 0f;
                EmberdelveFirstPersonArms.Evaluate(run.Animator, run.Idle, idleAt * run.Idle.length);
                EmberdelveAvatarReview.OverlayArms(run.Animator, run.Arms, run.Idle, idleAt);
            }
            run.P.Present(run.Weapon.weaponId, "", pattern != null ? pattern.patternId : "", guard, swing, elapsed, timing, run.Frame, bot: true);
            if (run.Weapon.IsRanged)
            {
                run.P.PresentCrossbowLoaded(run.Weapon.weaponId, run.Loaded);
                run.P.PresentDraw(run.Weapon.weaponId, run.Drawing, run.Charge);
                run.P.PresentReload(run.Weapon.weaponId, run.Reloading, run.Progress);
            }
            run.P.PresentReaction(reaction);
            run.P.PoseNow(dt);
            if (check) { Check(run.S, run.Body, run.Contacts, at); CheckHandTurn(run, at, dt); }
            // A slow subject says where it is, so a stall can be told from slow work.
            if (++run.Steps % 300 == 0)
                Debug.Log("[AnatomyAudit]   " + run.S.Name + ": " + run.Steps + " frames, at " + at + ", " + (run.Watch.ElapsedMilliseconds / 1000f).ToString("0", CultureInfo.InvariantCulture) + " s");
        }

        // ---- First-person arms ------------------------------------------------------------------------------------------

        /// <summary>The first-person arms with a melee weapon through its patterns (see the class summary).</summary>
        public static Subject AuditFirstPerson(WeaponData weapon)
        {
            WeaponViewModelSet set = WeaponViewModelSet.Load();
            if (set == null || set.armsPrefab == null) return null;
            var s = new Subject { Kind = "first person", Name = "arms, " + weapon.weaponId };
            var root = new GameObject("AuditFirstPerson");
            root.transform.position = EmberdelveViewmodelPreview.Origin;
            EmberdelveBodyContacts contacts = null;
            try
            {
                var camObject = new GameObject("Camera");
                camObject.transform.SetParent(root.transform, false);
                camObject.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin + new Vector3(0f, EyeHeight, 0f), Quaternion.identity);
                Camera camera = camObject.AddComponent<Camera>();
                camera.fieldOfView = 68f;
                GameObject arms = (GameObject)PrefabUtility.InstantiatePrefab(set.armsPrefab);
                arms.transform.SetParent(camera.transform, false);
                FirstPersonArmsDriver driver = arms.GetComponent<FirstPersonArmsDriver>();
                Animator animator = arms.GetComponentInChildren<Animator>(true);
                HumanJointRanges.Body body = HumanJointRanges.Body.From(animator);
                if (driver == null || body == null) { s.Coverage = "no driver or not humanoid"; return s; }
                driver.Bind(null, camera, set);
                driver.SetWeapons(weapon, null);
                EmberdelveViewmodelPreview.PoseArms(arms, driver, camera, null, -1f, 0f);
                contacts = new EmberdelveBodyContacts(animator, arms.transform);
                s.Coverage = contacts.Coverage + "; each pose solved alone (no blend between frames)";
                float dt = 1f / BodyRate;
                EmberdelveViewmodelPreview.PoseArms(arms, driver, camera, null, -1f, 0f); Check(s, body, contacts, "ready");
                EmberdelveViewmodelPreview.PoseArms(arms, driver, camera, null, -1f, 1f); Check(s, body, contacts, "guard");
                foreach (SwingPatternData pattern in weapon.swingPatterns)
                {
                    if (pattern == null) continue;
                    SwingTiming timing = pattern.Timing;
                    for (float e = 0f; e < timing.Total; e += dt)
                    {
                        EmberdelveViewmodelPreview.PoseArms(arms, driver, camera, pattern, e, 0f, timing);
                        Check(s, body, contacts, pattern.patternId + " " + Seconds(e));
                    }
                }
            }
            finally
            {
                contacts?.Dispose();
                Object.DestroyImmediate(root);
            }
            return s;
        }

        /// <summary>
        /// The first-person arms with a bow (rest, guard, the draw to full and the reload) or a crossbow (rest, guard, the
        /// reload), posed by the driver's own ranged poses as the bow review does, at 60 steps through each motion.
        /// </summary>
        public static Subject AuditFirstPersonRanged(WeaponData weapon)
        {
            WeaponViewModelSet set = WeaponViewModelSet.Load();
            if (set == null || set.armsPrefab == null) return null;
            var s = new Subject { Kind = "first person", Name = "arms, " + weapon.weaponId };
            var root = new GameObject("AuditFirstPersonRanged");
            root.transform.position = EmberdelveViewmodelPreview.Origin;
            EmberdelveBodyContacts contacts = null;
            try
            {
                var camObject = new GameObject("Camera");
                camObject.transform.SetParent(root.transform, false);
                camObject.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin + new Vector3(0f, EyeHeight, 0f), Quaternion.identity);
                Camera camera = camObject.AddComponent<Camera>();
                camera.fieldOfView = 68f;
                GameObject arms = (GameObject)PrefabUtility.InstantiatePrefab(set.armsPrefab);
                arms.transform.SetParent(camera.transform, false);
                FirstPersonArmsDriver driver = arms.GetComponent<FirstPersonArmsDriver>();
                Animator animator = arms.GetComponentInChildren<Animator>(true);
                HumanJointRanges.Body body = HumanJointRanges.Body.From(animator);
                if (driver == null || body == null) { s.Coverage = "no driver or not humanoid"; return s; }
                driver.Bind(null, camera, set);
                driver.SetWeapons(weapon, null);
                WeaponVisualRig rig = WeaponVisualBuilder.Build(weapon, camera.transform, camera.transform);
                driver.SetVisual(rig);
                AnimationClip idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(EmberdelveFirstPersonArms.ClipPath(FirstPersonArmsDriver.IdleState));
                BowPresentation bow = rig.GetComponentInChildren<BowPresentation>();
                bool crossbow = BodyRangedMotion.IsCrossbow(weapon);
                contacts = new EmberdelveBodyContacts(animator, root.transform);
                s.Coverage = contacts.Coverage + "; each pose solved alone (no blend between frames)";
                const int Steps = 60;
                void Pose(string at, bool guard, float draw, float reload)
                {
                    if (idle != null) EmberdelveFirstPersonArms.PoseInstance(arms, idle, 0.3f);
                    rig.SetGuardHeld(guard);
                    if (crossbow) driver.PoseCrossbow(camera.transform, rig.transform, reload >= 0f, Mathf.Max(reload, 0f), guard);
                    else if (bow != null)
                    {
                        rig.SetDrawProgress(draw);
                        if (guard) driver.PoseBowGuard(camera.transform, bow);
                        else driver.PoseBow(camera.transform, bow, draw, reload);
                    }
                    Check(s, body, contacts, at);
                }
                Pose("ready", false, 0f, -1f);
                if (weapon.CanRangedGuard) Pose("guard", true, 0f, -1f);
                if (!crossbow) for (int i = 0; i <= Steps; i++) Pose("draw " + F(i / (float)Steps, "0.00"), false, i / (float)Steps, -1f);
                for (int i = 0; i <= Steps; i++) Pose("reload " + F(i / (float)Steps, "0.00"), false, 0f, i / (float)Steps);
            }
            finally
            {
                contacts?.Dispose();
                Object.DestroyImmediate(root);
            }
            return s;
        }

        // ---- Clips of every humanoid character ----------------------------------------------------------------------------

        private static IEnumerable<GameObject> HumanPrefabs()
        {
            var seen = new HashSet<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", PrefabFolders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                Animator animator = prefab.GetComponentInChildren<Animator>(true);
                if (animator == null || animator.avatar == null || !animator.avatar.isHuman || animator.runtimeAnimatorController == null) continue;
                // Copies of one character (a networked copy of an enemy visual, say) are audited once.
                string key = animator.avatar.name + "|" + animator.runtimeAnimatorController.name + "|" +
                             string.Join(",", prefab.GetComponentsInChildren<Renderer>(true).Select(r => r.name).OrderBy(n => n));
                if (!seen.Add(key)) continue;
                yield return prefab;
            }
        }

        private static IEnumerable<Subject> AuditClips(GameObject prefab)
        {
            var list = new List<Subject>();
            string prefabPath = AssetDatabase.GetAssetPath(prefab);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin, Quaternion.identity);
            EmberdelveBodyContacts contacts = null;
            try
            {
                Animator animator = instance.GetComponentInChildren<Animator>(true);
                HumanJointRanges.Body body = HumanJointRanges.Body.From(animator);
                if (body == null) return list;
                contacts = new EmberdelveBodyContacts(animator, instance.transform);
                foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips.Distinct())
                {
                    if (clip == null) continue;
                    var s = new Subject { Kind = "clip", Name = Path.GetFileNameWithoutExtension(prefabPath) + " / " + clip.name, Coverage = contacts.Coverage };
                    float length = Mathf.Max(clip.length, 0f);
                    int frames = Mathf.Max(1, Mathf.CeilToInt(length * ClipRate));
                    for (int f = 0; f <= frames; f++)
                    {
                        float t = Mathf.Min(length, f / ClipRate);
                        EmberdelveFirstPersonArms.Evaluate(animator, clip, t);
                        Check(s, body, contacts, Seconds(t));
                    }
                    list.Add(s);
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[AnatomyAudit] " + prefabPath + ": " + e.Message); }
            finally
            {
                contacts?.Dispose();
                Object.DestroyImmediate(instance);
            }
            return list;
        }

        // ---- Report --------------------------------------------------------------------------------------------------------

        private static string Seconds(float t) => t.ToString("0.000", CultureInfo.InvariantCulture) + " s";
        private static string F(float v, string format = "0.0") => v.ToString(format, CultureInfo.InvariantCulture);

        private static int Write(List<Subject> subjects)
        {
            var md = new StringBuilder();
            var json = new StringBuilder("{\"angleTolerance\":" + F(AngleTolerance) + ",\"depthTolerance\":" + F(DepthTolerance, "0.000") + ",\"subjects\":[");
            int faulty = 0;
            md.AppendLine("# Anatomy audit");
            md.AppendLine();
            md.AppendLine("Joint ranges (`HumanJointRanges`), meshes passing through each other (`EmberdelveBodyContacts`). A frame counts past " + F(AngleTolerance) + " degrees or " + F(DepthTolerance * 100f) + " cm.");
            md.AppendLine();
            md.AppendLine("| Range | Motion | Min | Max |");
            md.AppendLine("|---|---|---|---|");
            for (int m = 0; m < HumanJointRanges.MotionCount; m++)
                md.AppendLine("| " + (HumanJointRanges.Motion)m + " | " + HumanJointRanges.Ranges[m].What + " | " + F(HumanJointRanges.Ranges[m].Min, "0") + " | " + F(HumanJointRanges.Ranges[m].Max, "0") + " |");
            md.AppendLine();
            for (int k = 0; k < subjects.Count; k++)
            {
                Subject s = subjects[k];
                if (s.FramesWithFault > 0) faulty++;
                md.AppendLine("## " + s.Kind + ": " + s.Name);
                md.AppendLine();
                md.AppendLine(s.Frames + " frames, " + s.FramesWithFault + " with a fault. " + s.Coverage + ".");
                var joints = new List<string>(); var notRead = new List<string>();
                for (int i = 0; i < s.Worst.Length; i++)
                {
                    var motion = (HumanJointRanges.Motion)(i / 2);
                    if (!HumanJointRanges.Paired(motion) && i % 2 == 1) continue;
                    string name = motion + (HumanJointRanges.Paired(motion) ? (i % 2 == 0 ? " R" : " L") : "");
                    if (!s.Read[i]) { notRead.Add(name); continue; }
                    if (s.Over[i] == 0) continue;
                    HumanJointRanges.Range r = HumanJointRanges.Ranges[i / 2];
                    joints.Add("| " + name + " | " + F(s.WorstValue[i]) + " | " + F(r.Min, "0") + ".." + F(r.Max, "0") + " | " + F(s.Worst[i]) + " | " + s.Over[i] + " | " + s.WorstAt[i] + " |");
                }
                if (joints.Count > 0)
                {
                    md.AppendLine();
                    md.AppendLine("| Joint | Worst | Range | Past by | Frames | At |");
                    md.AppendLine("|---|---|---|---|---|---|");
                    foreach (string line in joints) md.AppendLine(line);
                }
                if (s.Contacts.Count > 0)
                {
                    md.AppendLine();
                    md.AppendLine("| Through each other | Depth (cm) | Frames | Deepest at | First at |");
                    md.AppendLine("|---|---|---|---|---|");
                    foreach (var pair in s.Contacts.OrderByDescending(p => p.Value.Depth))
                        md.AppendLine("| " + pair.Key + " | " + F(pair.Value.Depth * 100f) + " | " + pair.Value.Frames + " | " + pair.Value.At + " | " + pair.Value.First + " |");
                }
                if (s.StretchFrames > 0) { md.AppendLine(); md.AppendLine("Bones stretched or shortened: up to " + F(s.Stretch * 100f) + " % at " + s.StretchAt + ", " + s.StretchFrames + " frames."); }
                if (s.Kind == "body") { md.AppendLine(); md.AppendLine("Fastest hand turn against the upper arm (degrees per 1/60 s): right " + F(s.HandTurn[0]) + " at " + s.HandTurnAt[0] + ", left " + F(s.HandTurn[1]) + " at " + s.HandTurnAt[1] + ". Largest change of a hand's turning speed (degrees per 1/60 s, per 1/60 s): right " + F(s.HandJerk[0]) + " at " + s.HandJerkAt[0] + ", left " + F(s.HandJerk[1]) + " at " + s.HandJerkAt[1] + "."); }
                if (notRead.Count > 0) { md.AppendLine(); md.AppendLine("Not read: " + string.Join(", ", notRead) + "."); }
                md.AppendLine();

                json.Append(k > 0 ? "," : "").Append("{\"kind\":\"").Append(s.Kind).Append("\",\"name\":\"").Append(s.Name.Replace("\"", "'")).Append("\",\"frames\":").Append(s.Frames)
                    .Append(",\"faultFrames\":").Append(s.FramesWithFault).Append(",\"stretch\":").Append(F(s.Stretch, "0.0000")).Append(",\"stretchFrames\":").Append(s.StretchFrames).Append(",\"joints\":[");
                bool firstJoint = true;
                for (int i = 0; i < s.Worst.Length; i++)
                {
                    if (s.Over[i] == 0) continue;
                    json.Append(firstJoint ? "" : ",").Append("{\"motion\":\"").Append((HumanJointRanges.Motion)(i / 2)).Append("\",\"side\":").Append(i % 2)
                        .Append(",\"worst\":").Append(F(s.WorstValue[i], "0.00")).Append(",\"past\":").Append(F(s.Worst[i], "0.00")).Append(",\"frames\":").Append(s.Over[i])
                        .Append(",\"at\":\"").Append(s.WorstAt[i]).Append("\"}");
                    firstJoint = false;
                }
                json.Append("],\"contacts\":[");
                bool firstContact = true;
                foreach (var pair in s.Contacts)
                {
                    json.Append(firstContact ? "" : ",").Append("{\"pair\":\"").Append(pair.Key).Append("\",\"depth\":").Append(F(pair.Value.Depth, "0.0000"))
                        .Append(",\"frames\":").Append(pair.Value.Frames).Append(",\"at\":\"").Append(pair.Value.At).Append("\"}");
                    firstContact = false;
                }
                json.Append("]}");
            }
            json.Append("]}");
            md.Insert(0, "");
            File.WriteAllText(Path.Combine(Folder, "report.md"), md.ToString());
            File.WriteAllText(Path.Combine(Folder, "report.json"), json.ToString());
            Debug.Log("[AnatomyAudit] " + subjects.Count + " subjects, " + faulty + " with faults, report in " + Folder);
            return faulty;
        }
    }
}
