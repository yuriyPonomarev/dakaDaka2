#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.AI;
using Emberdelve.Ballistics;
using Emberdelve.Core;
using Emberdelve.Data;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Game data and visuals of two more original roster skeletons (owner, 1 Dec 2026: "connect them in Unity and place them on our
    /// main map"):
    ///  - the Ember Keeper, a skeleton mage that lobs a fireball in an arc. It is a ranged undead (its attack weapon is a projectile
    ///    weapon), so it keeps its distance and looses through the same validated projectile authority as the archers, but as a
    ///    caster (EnemyData.IsCaster): a 35 degree overhand or 50 degree underhand lob with the speed solved for the target, its throw clips at their own pace (no hold
    ///    at full draw), its own sound and no aim strip. The fireball is <see cref="WeaponData.projectilePrefab"/> (it bursts where the flight ends) and deals splash and a
    ///    burn. Reference (decoded Dark and Darker): Id_MonsterEffect_SkeletonMage (MaxHealthAdd 50, MoveSpeedBase 100),
    ///    Id_MonsterEffect_SkeletonMage_Attack_Damage (15 magical fire, impact 4), ..._Attack_Damage_Radius (another 15 round the
    ///    impact), Id_ActorStatusEffect_SkeletonMage_Attack_Damage_Aoe (a fire floor, 30). Our adaptation: the fire floor is the
    ///    burn status the impact and the splash put on a body; the splash radius, the flight speed and the arc are ours.
    ///  - the Temple Widow, a fast dagger ambusher with two attacks on her own daggers: the hook uppercut and the leap with a double
    ///    stab, which the code carries 2.9 m forward (SwingPatternData.enemyTravel; the travel was taken out of the clip by
    ///    Tools/Art/TempleWidowMCP/root_travel.py), and the spinning bullet leap, carried 6 m on its clip's own timeline. Reference for her speed: Id_MonsterEffect_SkeletonRoyalGuard, the dagger
    ///    skeleton (MoveSpeedBase 180 against 100 for the footman).
    /// Both wear their own cloth on the shared MobClothSimulation (the mage's ankle-length robe, the widow's short mantle).
    /// Run after Tools/Art/EmberKeeper/import_unity.csx and Tools/Art/TempleWidowMCP/import_unity.csx (FBX import, clips, materials).
    /// </summary>
    internal static class EmberdelveCryptCasters
    {
        private const string KeeperDir = "Assets/Emberdelve/Art/Models/Original/EmberKeeper/";
        private const string WidowDir = "Assets/Emberdelve/Art/Models/Original/TempleWidow/";
        private const string NetVisuals = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/";
        private const string Data = "Assets/Emberdelve/Data/";
        private const string KeeperClips = "Logs/acceptance/ember-keeper-animation/clips.json";
        public const string KeeperVisualPath = NetVisuals + "EnemyVisual_" + EnemyData.EmberKeeperVisual + ".prefab";
        public const string WidowVisualPath = NetVisuals + "EnemyVisual_" + EnemyData.TempleWidowVisual + ".prefab";
        /// <summary>Ground speed of the widow's sprint loop at playback 1 (anim.py: about 4 m/s).</summary>
        private const float WidowRunStride = 4.0f;

        [MenuItem("Emberdelve/Visual/Build Ember Keeper and Temple Widow")]
        public static void BuildAll()
        {
            WeaponData fireball = EnsureFireball();
            EnemyData keeper = EnsureKeeperData(fireball);
            EnemyData widow = EnsureWidowData();
            bool keeperVisual = BuildKeeperVisual();
            bool widowVisual = BuildWidowVisual();
            AssetDatabase.SaveAssets();
            Debug.Log("[Emberdelve][CryptCasters] fireball " + (fireball != null) + ", ember keeper data " + (keeper != null) + " visual " + keeperVisual
                + ", temple widow data " + (widow != null) + " visual " + widowVisual);
        }

        // ------------------------------------------------------------------ data

        internal static WeaponData EnsureFireball()
        {
            WeaponData bow = AssetDatabase.LoadAssetAtPath<WeaponData>(Data + "Weapon_BoneBow.asset");
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(KeeperDir + "EmberKeeperFireball.prefab");
            if (bow == null || model == null) { Debug.LogError("[Emberdelve][CryptCasters] Weapon_BoneBow or EmberKeeperFireball.prefab missing."); return null; }
            // under Resources so network clients find the keeper's fireball by id (NetCombatFx.SpellWeapon)
            string path = "Assets/Emberdelve/Resources/Emberdelve/NetWeapons/Weapon_EmberKeeperFireball.asset";
            WeaponData ball = AssetDatabase.LoadAssetAtPath<WeaponData>(path);
            if (ball == null)
            {
                ball = ScriptableObject.CreateInstance<WeaponData>();
                EditorUtility.CopySerialized(bow, ball);
                AssetDatabase.CreateAsset(ball, path);
            }
            ball.name = "Weapon_EmberKeeperFireball";
            ball.weaponId = "ember_keeper_fireball";
            ball.displayName = "Ember Keeper's Fireball";
            ball.kind = WeaponKind.Ranged;
            ball.damageType = DamageType.Fire;
            ball.baseDamage = 15f;                 // reference impact: 15 magical fire
            ball.impactPower = 4f;                 // reference ExecImpactPower 4
            ball.armorPenetration = 0f;
            ball.ammoDisplayName = "";
            ball.recoveredAmmo = null;
            ball.magazineSize = 0;
            ball.rangedRange = 30f;
            ball.projectileSpeed = 14f;            // the hardest throw: a 24 degree lob reaches about 13 m
            ball.projectileSpeedMin = 7f;          // the softest: about 5 m; the caster picks the speed for its target (EnemyAgent.CastCharge)
            ball.minChargeDamageScale = 1f;        // a soft throw burns as hard as a strong one
            ball.projectileGravity = 9.81f;        // a true arc; at 8 m the ball rises about 0.8 m over the hand
            ball.projectileMaxFlightTime = 3f;
            ball.projectileRadius = 0.17f;         // the authority collides with half of it: the 8.5 cm core of the ball
            ball.projectileLength = 0.17f;
            ball.projectileTrailMaterial = null;
            ball.projectileFalloff = new ProjectileFalloffKey[0];
            ball.falloffMinScale = 1f;             // a spell does not weaken with distance
            ball.projectilePrefab = model;
            ball.projectileSplashRadius = 1.6f;    // our choice: the burst's fire ball is about 2.3 m across
            ball.projectileSplashDamage = 15f;     // reference radius hit: 15 magical fire
            ball.hitDotKind = StatusKind.Burn;     // the reference fire floor (30) as a burn on what the fire touched
            ball.hitDotDamage = 30f;
            ball.hitDotDuration = 3f;
            ball.hitSlowMultiplier = 1f;
            ball.hitSlowDuration = 0f;
            EditorUtility.SetDirty(ball);
            return ball;
        }

        internal static EnemyData EnsureKeeperData(WeaponData fireball)
        {
            EnemyData bowman = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "Enemy_HollowBowman.asset");
            if (bowman == null || fireball == null) { Debug.LogError("[Emberdelve][CryptCasters] Enemy_HollowBowman or the fireball missing."); return null; }
            string path = Data + "Enemy_EmberKeeper.asset";
            EnemyData keeper = AssetDatabase.LoadAssetAtPath<EnemyData>(path);
            if (keeper == null)
            {
                keeper = ScriptableObject.CreateInstance<EnemyData>();
                EditorUtility.CopySerialized(bowman, keeper);
                AssetDatabase.CreateAsset(keeper, path);
            }
            keeper.name = "Enemy_EmberKeeper";
            keeper.enemyId = EnemyData.EmberKeeperId;
            keeper.displayName = "Ember Keeper";
            keeper.isElite = false;
            keeper.maxHealth = 50;                 // reference MaxHealthAdd 50 (footman 67, our servitor 70)
            keeper.attackWeapon = fireball;
            keeper.attackWindup = 1.8f;            // the throw clip releases at 1.80 s: the draw of the fire is the telegraph
            // Our caster rule (the reference mage's throw is native code): the lob of the owner-approved overhand throw (24 degrees),
            // the clip at its own pace, released at 1.80 of 3.10 s.
            // Owner, 1 Dec 2026 (review): a higher parabola, and the underhand throw too. Overhand 35 degrees (about 1.3 m over the hand at
            // 8 m), underhand 50 degrees (about 2.3 m), half the throws each; in a low room the lob flattens (EnemyAgent.CastAngle).
            keeper.castLaunchAngle = 35f;
            keeper.castReleaseFraction = 1.8f / 3.1f;
            keeper.castUnderhandAngle = 50f;
            keeper.castUnderhandReleaseFraction = 2.1f / 3.4f;     // the underhand clip releases at 2.10 of 3.40 s
            keeper.castUnderhandChance = .5f;
            keeper.castRecoverySeconds = 3.1f - 1.8f - EnemyAttackPhase.ArcherReleaseSeconds;   // the same 1.22 s for both throws
            keeper.attackCooldown = 3.2f;
            keeper.rangedMinDistance = 6f;
            keeper.rangedMaxDistance = 13f;
            keeper.rangedFleeDistance = 3.5f;
            keeper.ringsAlarm = false;
            // The keeper's only gait is the slow staff walk (0.26 m/s at playback 1); the gait plays it up to 2.4x.
            keeper.patrolSpeed = .45f;
            keeper.chaseSpeed = .6f;
            keeper.patrolRadius = 4f;
            keeper.turnRate = 300f;
            keeper.sightRange = 20f;
            keeper.sightCone = 130f;
            keeper.hearingRange = 9f;
            keeper.blockReduction = 0f;
            EditorUtility.SetDirty(keeper);
            return keeper;
        }

        internal static EnemyData EnsureWidowData()
        {
            EnemyData servitor = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "Enemy_HollowServitor.asset");
            if (servitor == null) { Debug.LogError("[Emberdelve][CryptCasters] Enemy_HollowServitor missing."); return null; }
            string path = Data + "Enemy_TempleWidow.asset";
            EnemyData widow = AssetDatabase.LoadAssetAtPath<EnemyData>(path);
            if (widow == null)
            {
                widow = ScriptableObject.CreateInstance<EnemyData>();
                EditorUtility.CopySerialized(servitor, widow);
                AssetDatabase.CreateAsset(widow, path);
            }
            widow.name = "Enemy_TempleWidow";
            widow.enemyId = EnemyData.TempleWidowId;
            widow.displayName = "Temple Widow";
            widow.isElite = false;
            widow.maxHealth = 60;
            widow.attackWeapon = EnsureWidowDaggers(servitor.attackWeapon) ?? servitor.attackWeapon;
            widow.attackWindup = .45f;                     // an ambusher: short warning
            widow.attackCooldown = 1.5f;
            widow.ringsAlarm = false;
            // Reference dagger skeleton moves at 1.8x the footman; her sprint loop is about 4 m/s. She has no walk loop yet, so she
            // patrols at the slowest rate the sprint loop still reads at (half speed).
            widow.patrolSpeed = 2.0f;
            widow.chaseSpeed = 4.0f;
            widow.patrolRadius = 5f;
            widow.turnRate = 600f;
            widow.sightRange = 14f;
            widow.sightCone = 150f;
            widow.hearingRange = 11f;
            widow.blockReduction = 0f;
            EditorUtility.SetDirty(widow);
            return widow;
        }

        private const string WidowTravel = "SourceArt/Original/TempleWidowMCP/TempleWidowMCP-travel.json";
        /// <summary>The Animator state of the widow's spinning leap (SwingPatternData.enemyStateName).</summary>
        private const string SpinState = "Spin";

        /// <summary>
        /// The widow's paired daggers: the Servitor's claw (damage, guards, impact) with her own two attacks, copies of its patterns so
        /// the shared ones stay untouched. 0: the hook uppercut (the claw's slash). 1: the leap (the claw's overhead chop), started from
        /// 2.8..4.4 m, whose 2.9 m of travel the code moves her along (<see cref="SwingPatternData.enemyTravel"/>, from the curve
        /// root_travel.py took out of the clip, on the leap's retimed clip time).
        /// </summary>
        internal static WeaponData EnsureWidowDaggers(WeaponData claw)
        {
            if (claw == null || claw.swingPatterns == null || claw.swingPatterns.Length < 2) { Debug.LogError("[Emberdelve][CryptCasters] the claw has no slash and overhead patterns."); return null; }
            SwingPatternData Copy(SwingPatternData source, string name)
            {
                string path = Data + name + ".asset";
                var pattern = AssetDatabase.LoadAssetAtPath<SwingPatternData>(path);
                if (pattern == null)
                {
                    pattern = ScriptableObject.CreateInstance<SwingPatternData>();
                    EditorUtility.CopySerialized(source, pattern);
                    AssetDatabase.CreateAsset(pattern, path);
                }
                else EditorUtility.CopySerialized(source, pattern);
                pattern.name = name;
                return pattern;
            }
            SwingPatternData hook = Copy(claw.swingPatterns[0], "Pattern_WidowHook");
            hook.patternId = "widow_hook";
            hook.enemyTravel = new AnimationCurve();
            hook.enemyPassThrough = false;
            hook.enemyFollowUp = -1;
            EditorUtility.SetDirty(hook);

            SwingPatternData leap = Copy(claw.swingPatterns[1], "Pattern_WidowLeap");
            leap.patternId = "widow_leap";
            // phases sized to the clip: crouch, take-off and flight (0..0.80 s) in the windup, the stab before landing (0.80..1.00 s)
            // in the active window, the landing and rise (1.00..1.60 s) in the recovery
            leap.windupTime = .35f;
            leap.activeTime = .20f;
            leap.recoveryTime = .55f;
            leap.enemyStartDistance = new Vector2(2.6f, 4.2f);
            leap.enemyTravelStop = .7f;
            leap.enemyPassThrough = false;
            leap.enemyFollowUp = -1;
            leap.enemyTravel = TravelCurve("LeapStrike", LeapMap);
            EditorUtility.SetDirty(leap);

            string weaponPath = Data + "Weapon_WidowDaggers.asset";
            WeaponData daggers = AssetDatabase.LoadAssetAtPath<WeaponData>(weaponPath);
            if (daggers == null)
            {
                daggers = ScriptableObject.CreateInstance<WeaponData>();
                EditorUtility.CopySerialized(claw, daggers);
                AssetDatabase.CreateAsset(daggers, weaponPath);
            }
            daggers.name = "Weapon_WidowDaggers";
            daggers.weaponId = "widow_daggers";
            daggers.displayName = "Widow's Daggers";
            // 2: the spinning bullet (SpinSlash): the claw's slash as its sweep, on the clip's own timeline (crouch to 0.52 s, flight and
            // the spinning blades from 0.80 s, landing at 1.22 s, rise to 2.0 s). Owner, 1 Dec 2026: a 6 m bullet that flies THROUGH the
            // player, cutting them with the spinning blades, lands behind their back and follows with the hook uppercut from there: the
            // clip's 3.44 m of travel is stretched to 6 m on the clip's timing, the blow lasts 0.80..1.30 s, it does not stop at the body,
            // and it starts from 4.2..5.0 m, so it lands 1.0..1.8 m behind; the hook is chained without the pause between attacks.
            SwingPatternData spin = Copy(claw.swingPatterns[0], "Pattern_WidowSpin");
            spin.patternId = "widow_spin";
            spin.windupTime = .35f;
            spin.activeTime = .50f;
            spin.recoveryTime = .70f;
            spin.enemyStartDistance = new Vector2(4.2f, 5.0f);   // beyond the leap's band, so each is its own choice
            spin.enemyTravelStop = .7f;
            spin.enemyPassThrough = true;
            spin.enemyFollowUp = 0;                               // the hook uppercut, from behind
            spin.enemyClipWindows = new Vector4(.52f / 2f, .80f / 2f, 1.30f / 2f, 1f);
            spin.enemyChopLeadSeconds = .28f;
            spin.enemyStateName = SpinState;
            spin.enemyClipSeconds = 2f;
            // the travel keeps the clip's own timing (push-off 0.40 s to landing 1.22 s): it flies through the player in mid-air
            spin.enemyTravel = TravelCurve("SpinSlash", new[] { (0f, 0f), (1f, 2f) }, SpinLength);
            EditorUtility.SetDirty(spin);
            daggers.swingPatterns = new[] { hook, leap, spin };
            EditorUtility.SetDirty(daggers);
            return daggers;
        }

        /// <summary>The leap's clip time (seconds of LeapStrike) on the overhead timeline of the game (normalized time of the Overhead state).</summary>
        private static readonly (float u, float s)[] LeapMap = {
            (0f, 0f), (EnemyAttackPhase.OverheadRaiseEnd, .70f), (EnemyAttackPhase.OverheadSweepStart, .80f),
            (EnemyAttackPhase.OverheadSweepEnd, 1.00f), (EnemyAttackPhase.OverheadRecoveryEnd, 1.60f), (1f, 1.60f) };

        /// <summary>Metres the spinning bullet carries the widow (the clip authored 3.44 m).</summary>
        private const float SpinLength = 6f;

        private static AnimationCurve TravelCurve(string clip, (float u, float s)[] map, float length = 0f)
        {
            string file = Path.Combine(Path.GetDirectoryName(Application.dataPath), WidowTravel);
            var entry = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file))["clips"][clip];
            float[] travel = entry["travel_m"].Select(t => (float)t).ToArray();
            int fps = 60;
            var keys = new List<Keyframe>();
            for (int i = 0; i <= 80; i++)
            {
                float u = i / 80f;
                float seconds = MapTime(map, u);
                float frame = Mathf.Clamp(seconds * fps, 0f, travel.Length - 1);
                int f0 = Mathf.FloorToInt(frame), f1 = Mathf.Min(travel.Length - 1, f0 + 1);
                float scale = length > 0f ? length / Mathf.Max(0.01f, travel[travel.Length - 1]) : 1f;
                keys.Add(new Keyframe(u, Mathf.Lerp(travel[f0], travel[f1], frame - f0) * scale));
            }
            var curve = new AnimationCurve(keys.ToArray());
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }
            return curve;
        }

        // ------------------------------------------------------------------ visuals

        internal static bool BuildKeeperVisual()
        {
            string fbx = KeeperDir + "EmberKeeper.fbx";
            Dictionary<string, AnimationClip> clips = EmberdelveRosterEnemies.Clips(fbx);
            var meta = EmberdelveRosterEnemies.ClipMeta(KeeperClips);
            if (clips == null || meta == null) return false;
            // A caster, not a bow: the throw clip plays at its own pace on the caster timeline (EnemyAttackPhase.CasterNormalizedTime):
            // the brain's windup (1.8 s, EnsureKeeperData) runs the clip to its release, the recovery plays the rest (EnemyData.castRecoverySeconds).
            AnimationClip attack = clips["Attack"];
            AssetDatabase.DeleteAsset(KeeperDir + "EnemyVisual_EmberKeeper_Attack.anim");    // the bow-timeline retime of the first version
            string path = KeeperDir + "EnemyVisual_EmberKeeper.controller";
            AnimatorController c = EmberdelveRosterEnemies.NewController(path, false);
            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState idle = EmberdelveRosterEnemies.State(sm, "Idle", clips["Idle"], new Vector3(250, 0));
            AnimatorState walk = EmberdelveRosterEnemies.State(sm, "Walk", clips["Walk"], new Vector3(250, 90), LocomotionGait.ScaleParameter);
            AnimatorState run = EmberdelveRosterEnemies.State(sm, "Run", clips["Walk"], new Vector3(250, 180), LocomotionGait.ScaleParameter);
            AnimatorState throwing = EmberdelveRosterEnemies.State(sm, "Attack", attack, new Vector3(520, 0), EnemyVisualDriver.AttackSpeedParameter);
            AnimatorState underhand = EmberdelveRosterEnemies.State(sm, "AttackUnderhand", clips["AttackUnderhand"], new Vector3(520, -90), EnemyVisualDriver.AttackSpeedParameter);
            EmberdelveRosterEnemies.Exit(underhand, idle, .9f, .15f);
            AnimatorState hit = EmberdelveRosterEnemies.State(sm, "Hit", clips["Idle"], new Vector3(520, 90));   // no flinch clip yet
            AnimatorState death = EmberdelveRosterEnemies.State(sm, "Death", clips["Death"], new Vector3(520, 180));
            sm.defaultState = idle;
            EmberdelveRosterEnemies.Locomotion(idle, walk, run);
            EmberdelveRosterEnemies.Exit(throwing, idle, .9f, .15f);
            EmberdelveRosterEnemies.Exit(hit, idle, .5f, .1f);
            EmberdelveRosterEnemies.Any(sm, throwing, .08f, EnemyVisualDriver.AttackTrigger);
            EmberdelveRosterEnemies.Any(sm, hit, .05f, EnemyVisualDriver.HitTrigger);
            EmberdelveRosterEnemies.AnyDeath(sm, death);
            EditorUtility.SetDirty(c);
            float walkStride = (float)meta["EmberKeeper_Walk"]["speed_m_per_s"];
            if (!SaveVisual(EnemyData.EmberKeeperVisual, fbx, c, walkStride, walkStride, clips.Values, root =>
            {
                // The brazier light follows the Flame bone (Assembly-CSharp component, added by name from this editor assembly).
                Type fireType = Type.GetType("Emberdelve.Art.EmberKeeperFire, Assembly-CSharp");
                Transform flame = Find(root, "Flame"), bowl = Find(root, "Mount_BrazierFire");
                if (fireType == null || flame == null || bowl == null) { Debug.LogWarning("[Emberdelve][CryptCasters] no brazier light (EmberKeeperFire / Flame / Mount_BrazierFire missing)."); return; }
                var lamp = new GameObject("BrazierLight");
                lamp.transform.SetParent(bowl, false);
                Light light = lamp.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, .58f, .24f);
                light.shadows = LightShadows.None;
                var fire = new SerializedObject(root.AddComponent(fireType));
                fire.FindProperty("flameBone").objectReferenceValue = flame;
                fire.FindProperty("brazierLight").objectReferenceValue = light;
                fire.ApplyModifiedPropertiesWithoutUndo();
                light.intensity = fire.FindProperty("fullIntensity").floatValue;
                light.range = fire.FindProperty("fullRange").floatValue;
            })) return false;

            // The ankle-length robe swings on the shared mob cloth: held over the chest and shoulders, free from the ribs down.
            string robe = RendererName(fbx, "torn soot-black robe");
            if (robe == null) { Debug.LogWarning("[Emberdelve][CryptCasters] the keeper's robe renderer was not found; no cloth."); return true; }
            Debug.Log("[Mob cloth] Ember Keeper robe: " + EmberdelveMobCloth.Bake(new EmberdelveMobCloth.Spec
            {
                prefabPath = KeeperVisualPath,
                folder = KeeperDir + "Cloth",
                anchorBone = "Chest",
                rendererPrefix = robe,
                gridName = EmberdelveMobCloth.GridName + "_Robe",
                ringAroundAnchor = true,
                columns = 12,
                rowSpacing = .14f,
                pinDepth = .30f,
                // loose: at the old pull the robe kept within 2 cm of the drape at the keeper's slow walk (owner: "looks static")
                followRate = EmberdelveMobCloth.LooseRows(0f, 14f, 7f, 5f, 4f, 4f, 4f, 4f, 4f, 4f, 4f),
                gravityScale = EmberdelveMobCloth.LooseGravity,
                capsules = new[] { ("Chest", "Neck"), ("Spine", "Chest"), ("UpperArm_L", "LowerArm_L"), ("LowerArm_L", "Hand_L"),
                    ("UpperArm_R", "LowerArm_R"), ("LowerArm_R", "Hand_R"), ("UpperLeg_L", "LowerLeg_L"), ("LowerLeg_L", "Foot_L"),
                    ("UpperLeg_R", "LowerLeg_R"), ("LowerLeg_R", "Foot_R") },
                // the apron and the charred under-rags are skinned to the thighs and would be measured as thigh
                capsuleRadius = new[] { 0f, 0f, 0f, 0f, 0f, 0f, .085f, .06f, .085f, .06f },
            }));
            return true;
        }

        internal static bool BuildWidowVisual()
        {
            string fbx = WidowDir + "TempleWidow.fbx";
            Dictionary<string, AnimationClip> clips = EmberdelveRosterEnemies.Clips(fbx);
            if (clips == null) return false;
            // The uppercut retimed onto the sword timeline the Servitor's swing is scrubbed on (EnemyAttackPhase): crouch and draw the
            // hook back until RaiseEnd, the last of the wind-up to SweepStart, the strike (0.36..0.49 s in the clip) over the sweep
            // window, the follow-through and return to the guard by RecoveryEnd.
            AnimationClip hook = clips["HookUppercut"];
            AnimationClip attack = Warp(hook, hook.length, WidowDir + "EnemyVisual_TempleWidow_Attack.anim", new[] {
                (0f, 0f), (EnemyAttackPhase.RaiseEnd, .30f), (EnemyAttackPhase.SweepStart, .36f), (EnemyAttackPhase.SweepEnd, .49f),
                (EnemyAttackPhase.RecoveryEnd, hook.length), (1f, hook.length) });
            string path = WidowDir + "EnemyVisual_TempleWidow.controller";
            AnimatorController c = EmberdelveRosterEnemies.NewController(path, false);
            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState idle = EmberdelveRosterEnemies.State(sm, "Idle", clips["Guard"], new Vector3(250, 0));
            AnimatorState walk = EmberdelveRosterEnemies.State(sm, "Walk", clips["Run"], new Vector3(250, 90), LocomotionGait.ScaleParameter);
            AnimatorState run = EmberdelveRosterEnemies.State(sm, "Run", clips["Run"], new Vector3(250, 180), LocomotionGait.ScaleParameter);
            AnimatorState strike = EmberdelveRosterEnemies.State(sm, "Attack", attack, new Vector3(520, 0), EnemyVisualDriver.AttackSpeedParameter);
            // The leap on the overhead timeline (EnemyAttackPhase.Overhead*); in place: the code moves her along its travel.
            AnimationClip leapClip = Warp(clips["LeapStrike"], clips["LeapStrike"].length, WidowDir + "EnemyVisual_TempleWidow_Overhead.anim", LeapMap);
            AnimatorState leapState = EmberdelveRosterEnemies.State(sm, EnemyAttackPhase.OverheadState, leapClip, new Vector3(520, -90), EnemyVisualDriver.AttackSpeedParameter);
            EmberdelveRosterEnemies.Exit(leapState, idle, .95f, .15f);
            // The spinning leap plays its clip as it is (its pattern carries the timeline), in place: the code moves her.
            AnimatorState spinState = EmberdelveRosterEnemies.State(sm, SpinState, clips["SpinSlash"], new Vector3(520, -180), EnemyVisualDriver.AttackSpeedParameter);
            EmberdelveRosterEnemies.Exit(spinState, idle, .95f, .15f);
            AnimatorState hit = EmberdelveRosterEnemies.State(sm, "Hit", clips["Hit"], new Vector3(520, 90));
            AnimatorState death = EmberdelveRosterEnemies.State(sm, "Death", clips["Death"], new Vector3(520, 180));
            sm.defaultState = idle;
            EmberdelveRosterEnemies.Locomotion(idle, walk, run);
            EmberdelveRosterEnemies.Exit(strike, idle, .9f, .15f);
            EmberdelveRosterEnemies.Exit(hit, idle, .85f, .1f);
            EmberdelveRosterEnemies.Any(sm, strike, .08f, EnemyVisualDriver.AttackTrigger);
            EmberdelveRosterEnemies.Any(sm, hit, .05f, EnemyVisualDriver.HitTrigger);
            EmberdelveRosterEnemies.AnyDeath(sm, death);
            EditorUtility.SetDirty(c);
            if (!SaveVisual(EnemyData.TempleWidowVisual, fbx, c, WidowRunStride, WidowRunStride, clips.Values, null)) return false;

            // The short mantle trails on the shared mob cloth: held over the shoulders and blades, free from the ribs down.
            Debug.Log("[Mob cloth] Temple Widow mantle: " + EmberdelveMobCloth.Bake(new EmberdelveMobCloth.Spec
            {
                prefabPath = WidowVisualPath,
                folder = WidowDir + "Cloth",
                anchorBone = "Chest",
                rendererPrefix = "TW_Mantle",
                gridName = EmberdelveMobCloth.GridName + "_Mantle",
                ringAroundAnchor = true,
                columns = 12,
                rowSpacing = .10f,
                pinDepth = .14f,
                followRate = EmberdelveMobCloth.LooseRows(0f, 14f, 7f, 5f, 4f, 4f, 4f),
                gravityScale = EmberdelveMobCloth.LooseGravity,
                capsules = new[] { ("Chest", "Neck"), ("Spine", "Chest"), ("UpperArm_L", "LowerArm_L"), ("UpperArm_R", "LowerArm_R") },
            }));
            // The wide trouser legs below the knee (cut off by export.py) sway round each shin; the cuff is pulled back to the
            // drape hardest, so it stays at the ankle. Above the knee the trousers stay on the skeleton (a hanging grid cannot bend
            // with the knee).
            foreach (string side in new[] { "L", "R" })
                Debug.Log("[Mob cloth] Temple Widow trouser leg " + side + ": " + EmberdelveMobCloth.Bake(new EmberdelveMobCloth.Spec
                {
                    prefabPath = WidowVisualPath,
                    folder = WidowDir + "Cloth",
                    anchorBone = "LowerLeg_" + side,
                    anchorPointsDown = true,                  // the shin runs from the knee down to the ankle
                    rendererPrefix = "TW_PantsLeg_" + side,
                    gridName = EmberdelveMobCloth.GridName + "_Trouser" + side,
                    ringAroundAnchor = true,
                    columns = 10,
                    rowSpacing = .08f,
                    pinDepth = .05f,
                    followRate = EmberdelveMobCloth.LooseRowsBy(EmberdelveMobCloth.TrouserShare, 0f, 16f, 9f, 7f, 7f, 9f, 12f),
                    gravityScale = .5f * EmberdelveMobCloth.TrouserShare,
                    capsules = new[] { ("LowerLeg_" + side, "Foot_" + side) },
                    capsuleRadius = new[] { .05f },
                }));
            return true;
        }

        // ------------------------------------------------------------------ shared

        /// <summary>
        /// The visual: the imported model (its own materials, remapped by the import scripts) under a root with the presentation-only
        /// <see cref="EnemyVisualDriver"/>, blood and measured strides. Skinned bounds are measured over every clip and hung on the
        /// armature, because the effect bones that clips shrink to nothing would otherwise carry them.
        /// </summary>
        internal static bool SaveVisual(string variant, string fbxPath, AnimatorController controller, float walkStride, float runStride,
            IEnumerable<AnimationClip> clips, Action<GameObject> extra)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null) { Debug.LogError("[Emberdelve][CryptCasters] missing " + fbxPath); return false; }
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
                FitBounds(model, clips);

                var driver = new SerializedObject(root.AddComponent<EnemyVisualDriver>());
                driver.FindProperty("animator").objectReferenceValue = animator;
                ParticleSystem blood = EmberdelveBloodEffect.Create(root.transform);
                blood.transform.localPosition = Vector3.up * 1.15f;
                driver.FindProperty("bloodEffect").objectReferenceValue = blood;
                driver.ApplyModifiedPropertiesWithoutUndo();
                var strides = root.AddComponent<LocomotionStrides>();
                strides.walk = walkStride;
                strides.run = runStride;
                extra?.Invoke(root);

                string path = NetVisuals + "EnemyVisual_" + variant + ".prefab";
                if (PrefabUtility.SaveAsPrefabAsset(root, path) == null) { Debug.LogError("[Emberdelve][CryptCasters] could not save " + path); return false; }
                Debug.Log("[Emberdelve][CryptCasters] saved " + path + " strides walk " + walkStride + " run " + runStride);
                return true;
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        internal static void FitBounds(GameObject model, IEnumerable<AnimationClip> clips)
        {
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (skins.Length == 0) return;
            Transform armature = skins[0].bones[0];
            while (armature.parent != null && armature.parent != model.transform) armature = armature.parent;
            var boxes = new Bounds[skins.Length];
            var filled = new bool[skins.Length];
            var baked = new Mesh();
            foreach (var clip in clips)
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt(clip.length * 15f));
                for (int i = 0; i <= steps; i++)
                {
                    clip.SampleAnimation(model, clip.length * i / steps);
                    for (int k = 0; k < skins.Length; k++)
                    {
                        skins[k].BakeMesh(baked, true);
                        if (baked.bounds.size.sqrMagnitude < 1e-8f) continue;
                        foreach (var vertex in baked.vertices)
                        {
                            var point = armature.InverseTransformPoint(skins[k].transform.TransformPoint(vertex));
                            if (!filled[k]) { filled[k] = true; boxes[k] = new Bounds(point, Vector3.zero); } else boxes[k].Encapsulate(point);
                        }
                    }
                }
            }
            Object.DestroyImmediate(baked);
            for (int k = 0; k < skins.Length; k++)
            {
                if (!filled[k]) continue;
                boxes[k].Expand(.25f);            // cloth swings past the skinned poses
                skins[k].rootBone = armature;
                skins[k].localBounds = boxes[k];
                skins[k].updateWhenOffscreen = false;
            }
            clips.First().SampleAnimation(model, 0f);
        }

        /// <summary>
        /// A copy of <paramref name="source"/> with its time remapped: <paramref name="map"/> pairs normalized time of the new clip with
        /// seconds of the source, linear between pairs. Every curve is resampled at 60 Hz with linear tangents.
        /// </summary>
        private static AnimationClip Warp(AnimationClip source, float length, string path, (float u, float s)[] map)
        {
            var clip = new AnimationClip { name = Path.GetFileNameWithoutExtension(path), frameRate = 60f };
            int frames = Mathf.Max(2, Mathf.CeilToInt(length * 60f));
            foreach (var binding in AnimationUtility.GetCurveBindings(source))
            {
                AnimationCurve curve = AnimationUtility.GetEditorCurve(source, binding);
                var keys = new Keyframe[frames + 1];
                for (int i = 0; i <= frames; i++)
                {
                    float u = i / (float)frames;
                    keys[i] = new Keyframe(u * length, curve.Evaluate(MapTime(map, u)));
                }
                for (int i = 0; i <= frames; i++)
                {
                    float back = i > 0 ? (keys[i].value - keys[i - 1].value) / (keys[i].time - keys[i - 1].time) : 0f;
                    float ahead = i < frames ? (keys[i + 1].value - keys[i].value) / (keys[i + 1].time - keys[i].time) : back;
                    keys[i].inTangent = i > 0 ? back : ahead;
                    keys[i].outTangent = ahead;
                }
                AnimationUtility.SetEditorCurve(clip, binding, new AnimationCurve(keys));
            }
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        private static float MapTime((float u, float s)[] map, float u)
        {
            if (u <= map[0].u) return map[0].s;
            for (int i = 1; i < map.Length; i++)
                if (u <= map[i].u)
                    return Mathf.Lerp(map[i - 1].s, map[i].s, (u - map[i - 1].u) / Mathf.Max(1e-5f, map[i].u - map[i - 1].u));
            return map[map.Length - 1].s;
        }

        private static Transform Find(GameObject root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        private static string RendererName(string fbxPath, string contains)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            return model == null ? null : model.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Select(r => r.name).FirstOrDefault(n => n.IndexOf(contains, StringComparison.Ordinal) >= 0);
        }
    }
}
#endif
