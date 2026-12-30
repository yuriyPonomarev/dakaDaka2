#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.AI;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Level;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Game visuals and data for the two original roster skeletons (30 Nov):
    ///  - the Saltmarsh Archer replaces the Hollow Bowman's visual (EnemyVisual_Archer): its own bow, arrow and quiver are in the mesh,
    ///    and its Attack clip follows the game's bow timeline (EnemyAttackPhase: arrow from the quiver, draw, release, lower);
    ///  - the Bell Keeper (EnemyVisual_BellKeeper, Enemy_BellKeeper): a non-combatant that flees and rings, rousing its module.
    /// Clips come from the baked FBX files (Tools/Art/SkeletonMotion); strides and bell strike times from their clips.json.
    /// </summary>
    internal static class EmberdelveRosterEnemies
    {
        private const string ArcherDir = "Assets/Emberdelve/Art/Models/Original/SaltmarshArcher/";
        private const string BellDir = "Assets/Emberdelve/Art/Models/Original/BellKeeperTailored/";
        private const string NetVisuals = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/";
        private const string Data = "Assets/Emberdelve/Data/";
        private const string ArcherClips = "Logs/acceptance/saltmarsh-archer-animation/clips.json";
        private const string BellClips = "Logs/acceptance/bell-keeper-animation/clips.json";
        public const int BellKeeperSpawnCount = 2;

        [MenuItem("Emberdelve/Visual/Build Saltmarsh Archer and Bell Keeper")]
        public static void BuildAll()
        {
            bool archer = BuildArcherVisual();
            EnemyData bell = EnsureBellKeeperData();
            bool keeper = BuildBellKeeperVisual();
            AssetDatabase.SaveAssets();
            Debug.Log("[Emberdelve][Roster] archer visual " + archer + ", bell keeper data " + (bell != null) + ", visual " + keeper);
        }

        // ------------------------------------------------------------------ archer

        internal static bool BuildArcherVisual()
        {
            Dictionary<string, AnimationClip> clips = Clips(ArcherDir + "SaltmarshArcher.fbx");
            var meta = ClipMeta(ArcherClips);
            if (clips == null || meta == null) return false;
            string path = ArcherDir + "EnemyVisual_Archer.controller";   // the controller carries the variant name (proxy and kind checks)
            AnimatorController c = NewController(path, false);
            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState idle = State(sm, "Idle", clips["Idle"], new Vector3(250, 0));
            AnimatorState walk = State(sm, "Walk", clips["Walk"], new Vector3(250, 90), LocomotionGait.ScaleParameter);
            AnimatorState run = State(sm, "Run", clips["Run"], new Vector3(250, 180), LocomotionGait.ScaleParameter);
            AnimatorState attack = State(sm, "Attack", clips["Attack"], new Vector3(520, 0), EnemyVisualDriver.AttackSpeedParameter);
            AnimatorState hit = State(sm, "Hit", clips["Hit"], new Vector3(520, 90));
            AnimatorState death = State(sm, "Death", clips["Death"], new Vector3(520, 180));
            sm.defaultState = idle;
            Locomotion(idle, walk, run);
            Exit(attack, idle, .9f, .15f);
            Exit(hit, idle, .85f, .1f);
            Any(sm, attack, .08f, EnemyVisualDriver.AttackTrigger);
            Any(sm, hit, .05f, EnemyVisualDriver.HitTrigger);
            AnyDeath(sm, death);
            EditorUtility.SetDirty(c);
            if (!SaveVisual("Archer", ArcherDir + "SaltmarshArcher.fbx", ArcherDir + "SaltmarshArcher.mat", c,
                Speed(meta, "Walk"), Speed(meta, "Run"), null)) return false;
            // The skirt and cape grids live on the saved visual, so every rebuild bakes them again.
            EmberdelveMobCloth.BakeSaltmarshArcher();
            return true;
        }

        // ------------------------------------------------------------------ bell keeper

        internal static EnemyData EnsureBellKeeperData()
        {
            EnemyData servitor = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "Enemy_HollowServitor.asset");
            DungeonLayoutData layout = AssetDatabase.LoadAssetAtPath<DungeonLayoutData>(Data + "DungeonLayout_AshenHalls.asset");
            if (servitor == null || layout == null) { Debug.LogError("[Emberdelve][BellKeeper] Enemy_HollowServitor / DungeonLayout_AshenHalls missing."); return null; }

            string path = Data + "Enemy_BellKeeper.asset";
            EnemyData bell = AssetDatabase.LoadAssetAtPath<EnemyData>(path);
            if (bell == null)
            {
                bell = ScriptableObject.CreateInstance<EnemyData>();
                EditorUtility.CopySerialized(servitor, bell);
                AssetDatabase.CreateAsset(bell, path);
            }
            bell.name = "Enemy_BellKeeper";
            bell.enemyId = "bell_keeper";
            bell.displayName = "Bell Keeper";
            bell.isElite = false;
            bell.maxHealth = 45;
            bell.attackWeapon = null;
            bell.ringsAlarm = true;
            bell.alarmInterval = 1.5f;
            bell.alarmSafeDistance = 14f;
            bell.patrolSpeed = .88f;     // the slow walk at playback 1
            bell.patrolRadius = 6f;
            bell.chaseSpeed = 3.1f;      // flight
            bell.turnRate = 360f;
            bell.sightRange = 18f;
            bell.sightCone = 160f;
            bell.hearingRange = 10f;
            bell.memoryDuration = 8f;
            bell.investigateTime = 4f;
            bell.blockReduction = 0f;
            bell.staggerImpactResist = 0f;
            bell.dropTable = servitor.dropTable;
            bell.lootTable = servitor.lootTable;
            bell.lootRolls = 1;
            bell.lootDropChance = .7f;
            EditorUtility.SetDirty(bell);

            // Spawn records next to Servitor records (the modular assembler relocates every record into a combat room).
            int existing = layout.enemySpawns.Count(spec => spec != null && spec.enemy == bell);
            var servitorCells = layout.enemySpawns.Where(spec => spec != null && spec.enemy == servitor).Select(spec => spec.cell).ToList();
            for (int i = existing; i < BellKeeperSpawnCount; i++)
            {
                Vector2Int cell = servitorCells.Count > 0 ? servitorCells[(i * 3 + 2) % servitorCells.Count] : new Vector2Int(3, 3);
                layout.enemySpawns.Add(new EnemySpawnSpec { cell = cell, enemy = bell });
            }
            EditorUtility.SetDirty(layout);
            AssetDatabase.SaveAssets();
            return bell;
        }

        internal static bool BuildBellKeeperVisual()
        {
            Dictionary<string, AnimationClip> clips = Clips(BellDir + "BellKeeperTailored.fbx");
            var meta = ClipMeta(BellClips);
            if (clips == null || meta == null) return false;
            string path = BellDir + "EnemyVisual_BellKeeper.controller";
            AnimatorController c = NewController(path, true);
            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState idle = State(sm, "Idle", clips["Idle"], new Vector3(250, 0));
            AnimatorState walk = State(sm, "Walk", clips["SlowWalk"], new Vector3(250, 90), LocomotionGait.ScaleParameter);
            AnimatorState look = State(sm, "LookAround", clips["LookAround"], new Vector3(0, 0));
            AnimatorState alarm = State(sm, "Alarm", clips["Alarm"], new Vector3(520, 0));
            AnimatorState ring = State(sm, "Ring", clips["RingOverhead"], new Vector3(520, 90));
            AnimatorState flee = State(sm, "Run", clips["FleeRing"], new Vector3(520, 180), LocomotionGait.ScaleParameter);
            AnimatorState attack = State(sm, "Attack", clips["Idle"], new Vector3(760, 0), EnemyVisualDriver.AttackSpeedParameter);
            AnimatorState hit = State(sm, "Hit", clips["Hit"], new Vector3(760, 90));
            AnimatorState death = State(sm, "Death", clips["Death"], new Vector3(760, 180));
            sm.defaultState = idle;
            const string alarmed = BellRingerAudio.AlarmedParameter;

            // Calm: stand, walk slowly, now and then peer around.
            Cond(Link(idle, walk, .25f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Greater, .2f));
            Cond(Link(walk, idle, .25f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Less, .1f));
            Exit(idle, look, 2f, .4f);
            Exit(look, idle, .97f, .4f);
            Cond(Link(look, walk, .3f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Greater, .2f));
            // Alarm: lift the bell, then ring standing or in flight.
            foreach (AnimatorState calm in new[] { idle, walk, look })
                Cond(Link(calm, alarm, .15f), (alarmed, AnimatorConditionMode.If, 0f));
            Exit(alarm, ring, .95f, .05f);
            Cond(Link(alarm, flee, .2f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Greater, 1.2f));
            Cond(Link(ring, flee, .2f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Greater, .8f));
            Cond(Link(flee, ring, .25f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Less, .5f));
            foreach (AnimatorState loud in new[] { alarm, ring, flee })
                Cond(Link(loud, idle, .45f), (alarmed, AnimatorConditionMode.IfNot, 0f));
            Exit(attack, idle, .9f, .15f);
            Exit(hit, idle, .85f, .1f);
            // A hit flinches a calm keeper only; a ringing one keeps ringing.
            AnimatorStateTransition hitAny = Any(sm, hit, .05f, EnemyVisualDriver.HitTrigger);
            hitAny.AddCondition(AnimatorConditionMode.IfNot, 0f, alarmed);
            AnyDeath(sm, death);
            EditorUtility.SetDirty(c);

            var strikes = new List<BellRingerAudio.StateStrikes>();
            foreach (var (state, clip) in new[] { ("Alarm", "Alarm"), ("Ring", "RingOverhead"), ("Run", "FleeRing") })
            {
                var entry = meta[clip];
                int frames = (int)entry["frames"];
                var times = entry["bell_strikes"]?["frames"]?.Select(t => Mathf.Clamp01((float)t / (frames - 1))).ToArray() ?? new float[0];
                strikes.Add(new BellRingerAudio.StateStrikes { state = state, times = times });
            }
            if (!SaveVisual(EnemyData.BellKeeperVisual, BellDir + "BellKeeperTailored.fbx", BellDir + "BellKeeperTailored.mat", c,
                Speed(meta, "SlowWalk"), Speed(meta, "FleeRing"), strikes.ToArray())) return false;
            // The cape and stole grids live on the saved visual, so every rebuild bakes them again.
            EmberdelveMobCloth.BakeBellKeeper();
            return true;
        }

        // ------------------------------------------------------------------ shared

        private static bool SaveVisual(string variant, string fbxPath, string materialPath, AnimatorController controller,
            float walkStride, float runStride, BellRingerAudio.StateStrikes[] strikes)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (fbx == null || material == null) { Debug.LogError("[Emberdelve][Roster] missing " + fbxPath + " or " + materialPath); return false; }
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("EnemyVisual_" + variant);
                SceneManager.MoveGameObjectToScene(root, preview);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, preview);
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                Animator animator = model.GetComponentInChildren<Animator>() ?? model.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                    r.sharedMaterials = Enumerable.Repeat(material, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();

                var driver = new SerializedObject(root.AddComponent<EnemyVisualDriver>());
                driver.FindProperty("animator").objectReferenceValue = animator;
                ParticleSystem blood = EmberdelveBloodEffect.Create(root.transform);
                blood.transform.localPosition = Vector3.up * 1.15f;
                driver.FindProperty("bloodEffect").objectReferenceValue = blood;
                driver.ApplyModifiedPropertiesWithoutUndo();
                var strides = root.AddComponent<LocomotionStrides>();
                strides.walk = walkStride;
                strides.run = runStride;
                if (strikes != null) root.AddComponent<BellRingerAudio>().Configure(animator, strikes);

                string path = NetVisuals + "EnemyVisual_" + variant + ".prefab";
                if (PrefabUtility.SaveAsPrefabAsset(root, path) == null) { Debug.LogError("[Emberdelve][Roster] could not save " + path); return false; }
                Debug.Log("[Emberdelve][Roster] saved " + path + " strides walk " + walkStride + " run " + runStride);
                return true;
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        internal static Dictionary<string, AnimationClip> Clips(string fbxPath)
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<AnimationClip>().Where(a => !a.name.StartsWith("__preview__"))
                .ToDictionary(a => a.name);
            if (clips.Count == 0) Debug.LogError("[Emberdelve][Roster] no clips in " + fbxPath + "; run Tools/Art/SkeletonMotion/import_unity.csx first.");
            return clips.Count > 0 ? clips : null;
        }

        internal static Newtonsoft.Json.Linq.JObject ClipMeta(string relative)
        {
            string file = Path.Combine(Path.GetDirectoryName(Application.dataPath), relative);
            if (!File.Exists(file)) { Debug.LogError("[Emberdelve][Roster] missing " + relative); return null; }
            return (Newtonsoft.Json.Linq.JObject)Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file))["clips"];
        }

        internal static float Speed(Newtonsoft.Json.Linq.JObject meta, string clip) =>
            meta[clip]?["ground_speed_mps"] != null ? (float)meta[clip]["ground_speed_mps"] : LocomotionGait.WalkStride;

        internal static AnimatorController NewController(string path, bool alarm)
        {
            AssetDatabase.DeleteAsset(path);
            AnimatorController c = AnimatorController.CreateAnimatorControllerAtPath(path);
            c.AddParameter(EnemyVisualDriver.SpeedParameter, AnimatorControllerParameterType.Float);
            c.AddParameter(new AnimatorControllerParameter { name = EnemyVisualDriver.AttackSpeedParameter, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            c.AddParameter(EnemyVisualDriver.AttackTrigger, AnimatorControllerParameterType.Trigger);
            c.AddParameter(EnemyVisualDriver.HitTrigger, AnimatorControllerParameterType.Trigger);
            c.AddParameter(EnemyVisualDriver.DeadParameter, AnimatorControllerParameterType.Bool);
            c.AddParameter(new AnimatorControllerParameter { name = LocomotionGait.ScaleParameter, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            if (alarm) c.AddParameter(BellRingerAudio.AlarmedParameter, AnimatorControllerParameterType.Bool);
            return c;
        }

        internal static AnimatorState State(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 at, string speedParameter = null)
        {
            if (clip == null) throw new InvalidOperationException("Missing clip for state " + name);
            AnimatorState state = sm.AddState(name, at);
            state.motion = clip;
            if (speedParameter != null) { state.speedParameter = speedParameter; state.speedParameterActive = true; }
            return state;
        }

        internal static AnimatorStateTransition Link(AnimatorState from, AnimatorState to, float duration)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.exitTime = .9f;
            t.duration = duration;
            return t;
        }

        internal static AnimatorStateTransition Cond(AnimatorStateTransition t, (string parameter, AnimatorConditionMode mode, float threshold) c)
        {
            t.AddCondition(c.mode, c.threshold, c.parameter);
            return t;
        }

        internal static void Exit(AnimatorState from, AnimatorState to, float exitTime, float duration)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.duration = duration;
        }

        internal static void Locomotion(AnimatorState idle, AnimatorState walk, AnimatorState run)
        {
            Cond(Link(idle, walk, .12f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Greater, .2f));
            Cond(Link(idle, run, .12f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Greater, LocomotionGait.RunFrom));
            Cond(Link(walk, idle, .12f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Less, .1f));
            Cond(Link(walk, run, .12f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Greater, LocomotionGait.RunFrom));
            Cond(Link(run, walk, .12f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Less, LocomotionGait.RunFrom - .3f));
            Cond(Link(run, idle, .12f), (EnemyVisualDriver.SpeedParameter, AnimatorConditionMode.Less, .1f));
        }

        internal static AnimatorStateTransition Any(AnimatorStateMachine sm, AnimatorState to, float duration, string trigger)
        {
            AnimatorStateTransition t = sm.AddAnyStateTransition(to);
            t.duration = duration;
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            t.AddCondition(AnimatorConditionMode.IfNot, 0f, EnemyVisualDriver.DeadParameter);
            return t;
        }

        internal static void AnyDeath(AnimatorStateMachine sm, AnimatorState death)
        {
            AnimatorStateTransition t = sm.AddAnyStateTransition(death);
            t.duration = .1f;
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0f, EnemyVisualDriver.DeadParameter);
        }
    }
}
#endif
