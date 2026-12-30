#if UNITY_EDITOR
using System;
using Emberdelve.Authoring;
using Emberdelve.Combat;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Player;
using Emberdelve.Skills;
using Emberdelve.Stats;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    // Only the adapter depends on legacy classes. The simulation sees immutable values and paths.
    internal sealed class CombatProfileImporter : ICombatImporter
    {
        private static int Ticks(float seconds) => Mathf.CeilToInt(seconds * SliceRoom.Hz - .0001f);
        private static uint Id(Object obj) => AssetIdentity.Number(AssetIdentity.Key(obj));

        internal static MovementBonuses Movement(CharacterStatStack stack) => new MovementBonuses
        {
            Percent = new float3(stack.Multiplier(SkillStat.MoveSpeed), stack.Multiplier(SkillStat.SprintSpeed),
                stack.Multiplier(SkillStat.CrouchSpeed)) - 1f,
            Flat = new float3(stack.Flat(SkillStat.MoveSpeed), stack.Flat(SkillStat.SprintSpeed),
                stack.Flat(SkillStat.CrouchSpeed))
        };

        internal static (WeaponData melee, WeaponData ranged) Equipment(SliceLoadout preset, CharacterClassData hero)
        {
            WeaponData Load(string name) =>
                AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_" + name + ".asset");
            var melee = preset switch
            {
                SliceLoadout.Archer => hero.secondaryWeapon,
                SliceLoadout.ShortSword => Load("AshenShortSword"),
                SliceLoadout.Greatsword => Load("TwoHandedSword"),
                SliceLoadout.Torch => Load("PitchTorch"),
                SliceLoadout.Fists => Load("UnarmedFists"),
                SliceLoadout.ClubAndBoneBow => Load("CinderClub"),
                SliceLoadout.Claw => Load("HollowClaw"),
                SliceLoadout.Axe => Load("SkeletonGreatAxe"),
                SliceLoadout.Maul => Load("WardenMaul"),
                SliceLoadout.Daggers => Load("WidowDaggers"),
                _ => hero.primaryWeapon
            };
            var ranged = preset switch
            {
                SliceLoadout.Warrior => hero.secondaryWeapon,
                SliceLoadout.Archer => hero.primaryWeapon,
                SliceLoadout.ClubAndBoneBow => Load("BoneBow"),
                _ => Load("HollowBow")
            };
            if (!melee || !ranged || melee.IsRanged || !ranged.IsRanged)
                throw new InvalidOperationException($"Invalid combat loadout {preset}");
            return (melee, ranged);
        }

        public BlobAssetReference<CombatProfile> Build(bool enemy, SliceLoadout preset, Action<Object> track) =>
            Build(enemy,preset,track,null);

        public EquippableKit[] Kits(SliceLoadout owner, Action<Object> track)
        {
            EquippableKit Make(SliceLoadout visual, bool ranged = false)
            {
                var value = Build(false, owner, track, null, visual, ranged);
                return new EquippableKit
                {
                    Value = value, Visual = visual, Ranged = ranged,
                    Weapon = ranged ? value.Value.Bow : value.Value.Sword
                };
            }
            // Only main-hand items from the playable catalog, plus the empty-hand profile.
            return new[]
            {
                Make(SliceLoadout.Fists), Make(SliceLoadout.Warrior), Make(SliceLoadout.Archer),
                Make(SliceLoadout.ShortSword), Make(SliceLoadout.Greatsword), Make(SliceLoadout.Torch),
                Make(SliceLoadout.Warrior, true), Make(SliceLoadout.Archer, true)
            };
        }

        internal static BlobAssetReference<CombatProfile> Build(bool enemy, SliceLoadout preset, Action<Object> track,
            EnemyData monster, SliceLoadout? held = null, bool ranged = false)
        {
            T Load<T>(string name) where T : Object
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>("Assets/Emberdelve/Data/" + name + ".asset");
                if (!asset) throw new InvalidOperationException(name);
                track(asset);
                return asset;
            }

            var warrior = Load<CharacterClassData>("Class_Warrior");
            var archer = Load<CharacterClassData>("Class_Archer");
            var skeleton = monster ? monster : Load<EnemyData>("Enemy_SkeletonAxeman");
            var hero = preset == SliceLoadout.Archer ? archer : warrior;
            var (sword, bow) = Equipment(preset, hero);
            var shieldWeapon = held.HasValue ? warrior.offhandShield : hero.offhandShield;
            if (held.HasValue)
            {
                var gear = Equipment(held.Value, held.Value == SliceLoadout.Archer ? archer : warrior);
                if (ranged) bow = gear.ranged;
                else sword = gear.melee;
            }
            if (enemy && skeleton.attackWeapon)
            {
                if (skeleton.IsArcher) bow = skeleton.attackWeapon;
                else sword = skeleton.attackWeapon;
            }
            track(Resources.Load<TextAsset>("Emberdelve/WeaponContactPaths") ??
                throw new InvalidOperationException("Missing baked weapon contact library"));
            track(sword);
            track(bow);
            if (shieldWeapon) track(shieldWeapon);
            if (hero.attributeCurveProfile) track(hero.attributeCurveProfile);
            foreach (var passive in hero.passiveSkills) if (passive) track(passive);
            var stat = new StatsComponent();
            stat.Initialize(hero);
            var stack = new CharacterStatStack();
            stack.Build(hero);
            var stats = EffectiveStatsResolver.Capture(hero, stat, stack, null, null, default);
            var flow = CombatFlowTuning.Default;

            using var builder = new BlobBuilder(Allocator.Temp);
            ref var k = ref builder.ConstructRoot<CombatProfile>();
            k.BaseAttributes = hero.BaseAttributes;
            k.Ground = new MovementStats { Walk = stats.WalkSpeed, Sprint = stats.SprintSpeed, Crouch = stats.CrouchSpeed };
            var interaction = AttributeCurveProfile.CaptureInteraction(hero.attributeCurveProfile);
            var search = builder.Allocate(ref k.SearchByCharisma,AttributeLimits.MaxScore+1);
            for (int cha = AttributeLimits.MinScore; cha < search.Length; ++cha)
                search[cha] = interaction.Evaluate(cha);
            k.DefaultMovement = Movement(stack);
            var curve = AttributeCurveProfile.CaptureMovement(hero.attributeCurveProfile);
            var action = AttributeCurveProfile.CaptureAction(hero.attributeCurveProfile);
            var speeds = builder.Allocate(ref k.SpeedsByDexterity, AttributeLimits.MaxScore + 1);
            var actions = builder.Allocate(ref k.ActionTicksByDexterity, AttributeLimits.MaxScore + 1);
            for (int dex = AttributeLimits.MinScore; dex < speeds.Length; dex++)
            {
                // Keep the unmodified speeds. The selected passives and worn items stack before clamping walk.
                speeds[dex] = new float2(stat.Bases.MoveSpeed, hero.sprintSpeed) * curve.Evaluate(dex);
                float factor = action.Evaluate(dex);
                actions[dex] = new int2(Ticks(ActionSpeedRules.DrawDuration(bow.drawTime, factor)),
                    Ticks(ActionSpeedRules.ReloadDuration(bow.reloadTime, factor)));
            }
            k.Stats = new StatBlock
            {
                MaxHealth = enemy ? skeleton.maxHealth : stats.MaxHealth, MaxMana = enemy ? 0 : stats.MaxMana,
                Dexterity = hero.BaseAttributes.Dexterity,
                BlockRecoilReduction = enemy ? 0 : stack.Flat(SkillStat.BlockReduction),
                SearchSpeed = stats.InteractionSpeedFactor,
                Melee = enemy ? 1 : stats.GetOutgoingDamageMultiplier(sword),
                Ranged = enemy ? 1 : stats.GetOutgoingDamageMultiplier(bow),
                Flat = enemy ? 0 : stats.GetFlatWeaponDamageBonus(sword),
                ArrowFlat = enemy ? 0 : stats.GetFlatWeaponDamageBonus(bow),
                Armor = enemy ? 0 : stats.ArmorRating, Movement = 1
            };
            k.Regen = enemy ? 0 : stats.HealthRegenPerSecond;
            k.RegenDelay = Ticks(stats.HealthRegenDelay);
            k.ManaRegen = enemy ? 0 : stats.ManaRegenPerSecond;
            k.ManaDelay = Ticks(stats.ManaRegenDelay);
            k.Eye = enemy ? AI.EnemyAgent.AttackEyeHeight : hero.standEyeHeight;
            k.LowEye = hero.crouchEyeHeight;
            k.Arc = enemy ? skeleton.blockArcDegrees : hero.blockArc;
            k.GuardMove = hero.guardSpeedMultiplier;
            k.GuardDelay = Ticks(flow.guardReadySeconds);
            k.GuardResist = DefenseProfile.Resolve(hero, sword, null, 0).ImpactResist;
            k.ShieldResist = DefenseProfile.Resolve(hero, sword, shieldWeapon, 0).ImpactResist;
            k.BowResist = DefenseProfile.Resolve(hero, bow, null, 0).ImpactResist;
            k.BowPower = bow.impactPower;
            k.BlockThresholds = new float2(flow.blockReactionMidRatio, flow.blockReactionHeavyRatio);
            k.BlockTicks = new int3(Ticks(CombatFlowRules.BlockReactionSeconds(0, 1, flow)),
                Ticks(CombatFlowRules.BlockReactionSeconds(flow.blockReactionMidRatio, 1, flow)),
                Ticks(CombatFlowRules.BlockReactionSeconds(flow.blockReactionHeavyRatio, 1, flow)));
            k.BlockMove = flow.blockReactionMoveMultiplier;
            k.DeflectMove = flow.deflectedMoveMultiplier;
            k.Deflect = Ticks(sword.twoHanded ? flow.deflectedTwoHandedSeconds : flow.deflectedSeconds);
            k.Stagger = Ticks(skeleton.staggerSeconds);
            k.Immunity = Ticks(skeleton.staggerImmunitySeconds);
            k.StaggerResist = skeleton.staggerImpactResist;
            k.Preset = preset;
            k.VisualPreset = held ?? preset;
            k.HasShield = !enemy && !ranged && shieldWeapon && !sword.twoHanded &&
                (held.HasValue || preset == SliceLoadout.Training || preset == SliceLoadout.Warrior || preset == SliceLoadout.ShortSword);
            k.BladeGuard = sword.CanBlock;
            k.BypassArmor = !DamageResolver.IsArmorMitigated(sword.damageType);
            k.ProjectileBypassArmor = !DamageResolver.IsArmorMitigated(bow.damageType);
            k.RangedGuard = bow.CanBowGuard || bow.CanCrossbowGuard;
            k.UnshieldedMove = CombatFlowRules.HeldFactor(sword, null, false);
            k.DotKind = (int)sword.hitDotKind;
            k.DotTicks = Ticks(sword.hitDotDuration);
            k.DotDamage = sword.hitDotDamage;
            k.Sword = Id(sword);
            k.SwordDamage = sword.DamageAtRange(0);
            k.SwordMove = CombatFlowRules.HeldFactor(sword, k.HasShield ? shieldWeapon : null, k.HasShield);
            k.SwordSlow = sword.hitSlowMultiplier;
            k.SwordSlowTicks = Ticks(sword.hitSlowDuration);
            k.Bow = Id(bow);
            k.BowMove = CombatFlowRules.HeldFactor(bow, null, false);
            k.DrawMove = bow.drawMoveMultiplier;
            k.ReloadMove = bow.reloadMoveMultiplier;
            k.BowSlow = bow.hitSlowMultiplier;
            k.BowSlowTicks = Ticks(bow.hitSlowDuration);
            k.Magazine = bow.magazineSize;
            k.Reserve = bow == warrior.secondaryWeapon ? warrior.secondaryStartingReserveAmmo :
                k.Magazine > 0 ? archer.startingReserveAmmo : 0;
            k.Draw = actions[k.Stats.Dexterity].x;
            k.Reload = actions[k.Stats.Dexterity].y;
            k.FireDelay = Ticks(Mathf.Max(bow.cooldown, bow.releaseRecoverySeconds));
            k.ReloadWhileHeld = bow.reloadWhileHeld;
            k.Speed = bow.projectileSpeed;
            k.Gravity = bow.projectileGravity;
            k.Range = bow.rangedRange;
            k.Radius = bow.projectileRadius;
            k.ArrowDamage = bow.baseDamage;
            k.MinCharge = bow.minChargeToFire;
            k.WeakShot = bow.minChargeDamageScale;
            k.Lifetime = Ticks(bow.projectileMaxFlightTime);
            var falloff = builder.Allocate(ref k.Falloff, bow.projectileFalloff.Length);
            for (int i = 0; i < falloff.Length; ++i)
                falloff[i] = new float2(bow.projectileFalloff[i].time, bow.projectileFalloff[i].scale);

            var guard = GuardBladePose.Resolve(Vector3.zero, Quaternion.identity, true, sword.twoHanded);
            k.ParryRegion = sword.parryBladeRegion;
            k.BladeCenter = guard.Center;
            k.BladeHalf = guard.HalfExtents;
            k.BladeRotation = guard.Rotation;
            var shield = GuardShieldPose.Resolve(Vector3.zero, Quaternion.identity);
            k.ShieldCenter = shield.Position;
            k.ShieldRotation = shield.Rotation;
            k.ShieldHalf = new float3(0, 0, (GuardShieldShape.Front - GuardShieldShape.Back) * shield.Scale / 2);
            k.ShieldCenter += math.rotate(k.ShieldRotation, new float3(0,0,(GuardShieldShape.Front + GuardShieldShape.Back)*shield.Scale/2));
            var outline = builder.Allocate(ref k.Outline, GuardShieldShape.OutlinePoints.Count);
            for (int i = 0; i < outline.Length; ++i) outline[i] = (float2)GuardShieldShape.OutlinePoints[i] * shield.Scale;
            bool crossbow = bow.CanCrossbowGuard;
            k.BowCenter = crossbow ? CrossbowGuardPose.RaisedPosition : BowGuardPose.RaisedPosition;
            k.BowRotation = crossbow ? CrossbowGuardPose.RaisedRotation : BowGuardPose.RaisedRotation;
            var parts = builder.Allocate(ref k.BowParts, crossbow ? CrossbowGuardPose.PartCount : BowGuardPose.PartCount);
            for (int i = 0; i < parts.Length; ++i)
                parts[i] = crossbow
                    ? new EdgeSample { A = CrossbowGuardPose.Part(i).Center, B = CrossbowGuardPose.Part(i).Size * .5f }
                    : new EdgeSample { A = BowGuardPose.Part(i).Center, B = BowGuardPose.Part(i).Size * .5f };

            var zones = builder.Allocate(ref k.Zones, sword.impactZones.Length);
            for (int i = 0; i < zones.Length; ++i)
                zones[i] = new float2(sword.impactZones[i].from, sword.impactZones[i].multiplier);
            var location = builder.Allocate(ref k.Location, 7);
            for (int i = 0; i < location.Length; ++i)
                location[i] = HitLocationTable.Default.Multiplier((HitLocation)i);
            bool creature = enemy && !skeleton.IsArcher && !skeleton.IsAlarmRinger;
            k.ComboLength = !creature && sword.HasComboChain ? sword.ComboLength : sword.swingPatterns.Length;
            k.Riposte = !creature && sword.CanRiposteWeapon ? k.ComboLength : -1;
            k.RiposteTicks = Ticks(sword.riposteWindow);
            k.RiposteGap = Ticks(sword.riposteStrikeGap);
            var steps = builder.Allocate(ref k.Steps, k.ComboLength + (creature ? 0 : sword.RiposteStrikeCount));
            for (int i = 0; i < steps.Length; ++i)
            {
                bool counter = i >= k.ComboLength;
                int index = counter ? sword.riposteSwingPatterns[i - k.ComboLength] :
                    !creature && sword.HasComboChain ? sword.comboSteps[i].patternIndex : i;
                var pattern = sword.swingPatterns[index];
                track(pattern);
                var t = counter ? pattern.Timing : sword.ComboTiming(creature ? 0 : i, pattern);
                var timed = ActionSpeedRules.Resolve(t.Windup, t.Active, t.Recovery, t.WallRecoil,
                    sword.cooldown, enemy ? 1f : stats.ActionSpeedFactor, 0);
                ref var step = ref steps[i];
                step.Pattern = index;
                step.Windup = Ticks(timed.Windup);
                step.ActiveEnd = Ticks(timed.Windup + timed.Active);
                step.End = Ticks(timed.Total);
                step.ChainEnd = creature ? step.End : counter ? step.End + k.RiposteTicks : Ticks(timed.Windup + timed.Active + sword.ComboWindowAfter(i));
                step.Recoil = Ticks(timed.WallRecoil);
                step.PatternScale = pattern.damageMultiplier;
                step.ComboScale = counter ? sword.riposteDamageMultiplier :
                    !creature && sword.HasComboChain ? sword.comboSteps[i].damageMultiplier : 1f;
                step.Power = sword.impactPower * Mathf.Max(.01f, pattern.impactPowerScale);
                step.Movement = new float3(pattern.windupMoveMultiplier, pattern.activeMoveMultiplier, pattern.recoveryMoveMultiplier);
                step.Targets = pattern.maxTargets;
                bool axe = creature && sword.weaponId == "skeleton_great_axe";
                var contact = WeaponContactPath.Find(sword, pattern, axe);
                step.BotReach = Mathf.Max(.7f,sword.reach*.75f);
                step.PropReach = step.BotReach;
                if (contact != null) step.BotReach = Mathf.Clamp(contact.Forward*.8f,.65f,step.BotReach);
                if (creature)
                {
                    step.StartBand = pattern.enemyStartDistance;
                    if (step.StartBand.y <= 0) step.StartBand.y = contact == null ? skeleton.attackRange :
                        Mathf.Min(skeleton.attackRange,contact.Forward+.1f);
                    step.TravelStop = pattern.enemyTravelStop;
                    step.PassThrough = pattern.enemyPassThrough;
                    step.FollowUp = pattern.enemyFollowUp;
                    if (skeleton.enemyId == EnemyData.TempleWidowId)
                    {
                        // Root spacing against a standing torso. Leave clearance for both
                        // daggers on landing, without extending either blade's hit volume.
                        if (!pattern.HasEnemyTravel) step.StartBand.y = Mathf.Min(skeleton.attackRange,1.15f);
                        else if (!step.PassThrough) step.TravelStop = 1.04f;
                    }
                    if (pattern.HasEnemyTravel)
                    {
                        step.TravelLength = pattern.enemyTravel.Evaluate(1f);
                        const float dt = 1f/SliceRoom.Hz;
                        int start = Ticks(Mathf.Max(.05f,skeleton.attackWindup));
                        int hit = start+step.Windup, recover = start+step.ActiveEnd, end = start+step.End;
                        var travel = builder.Allocate(ref step.Travel,end+1);
                        float last = 0;
                        for (int tick = 0; tick <= end; ++tick)
                        {
                            var phase = tick < hit ? new AI.EnemyAttackPhase(1,tick*dt,hit*dt) :
                                tick < recover ? new AI.EnemyAttackPhase(2,(tick-hit)*dt,(recover-hit)*dt) :
                                new AI.EnemyAttackPhase(3,(tick-recover)*dt,(end-recover)*dt);
                            float wanted = pattern.enemyTravel.Evaluate(phase.NormalizedTime(pattern,index));
                            travel[tick] = last = Mathf.Max(last,wanted);
                        }
                    }
                }
                int samples = SwingGeometry.SampleCount(pattern, sword, flow.swingTurnCeilingDegPerSec, timed.Active, axe);
                var warning = BladeWarning.Describe(pattern,sword,Vector3.zero,0,0,flow,samples,axe);
                step.Radius = warning.SweepRadius;
                if (!creature && contact != null && !contact.fixedAim)
                {
                    step.AimStride = contact.tips.Length / WeaponContactPath.PitchCount;
                    step.PitchStep = WeaponContactPath.PitchStep;
                    if (contact.tips.Length != contact.bases.Length || step.AimStride < 2 ||
                        step.AimStride * WeaponContactPath.PitchCount != contact.tips.Length)
                        throw new InvalidOperationException("Invalid contact grid: " + pattern.patternId);
                    var grid = builder.Allocate(ref step.AimGrid, contact.tips.Length);
                    for (int j = 0; j < grid.Length; ++j)
                        grid[j] = new AimEdge { A = contact.bases[j], B = contact.tips[j] };
                }
                int blades = warning.Paired ? 2 : 1;
                if (creature)
                {
                    if (pattern.HasEnemyClipWindows) step.ClipWindow = new float2(pattern.enemyClipWindows.y,pattern.enemyClipWindows.z);
                    else
                    {
                        AI.EnemyAttackPhase.SweepWindow(index,out float lo,out float hi);
                        step.ClipWindow = new float2(lo,hi);
                    }
                    // Project the same 64 intervals as EnemyAgent without loading weapon assets on clients.
                    var preview = BladeWarning.Describe(pattern,sword,Vector3.zero,0,0,null,64,axe);
                    var marks = builder.Allocate(ref step.Warning,(preview.SampleCount+1)*blades);
                    var local = new SwingFrame(Vector3.zero,Quaternion.identity);
                    for (int hand = 0; hand < blades; ++hand)
                    for (int j = 0; j <= preview.SampleCount; ++j)
                    {
                        preview.SegmentAt(local,j,out var a,out var b,hand != 0);
                        marks[hand*(preview.SampleCount+1)+j] = new WarningSegment { A = a, B = b,
                            Travel = preview.RemainingTravel(j,0,float.PositiveInfinity,index) };
                    }
                }
                step.Window = blades*math.clamp((int)math.ceil(samples * math.saturate(pattern.contactWindow / t.Active)), 0, samples);
                var path = builder.Allocate(ref step.Path, (samples + 1)*blades);
                var frame = new SwingFrame(Vector3.zero, Quaternion.identity);
                for (int j = 0; j <= samples; ++j)
                for (int hand = 0; hand < blades; ++hand)
                {
                    warning.SegmentAt(frame,j,out var a,out var b,hand != 0);
                    path[j*blades+hand] = new EdgeSample { A = a, B = b, Tick = Ticks(timed.Windup + timed.Active * j / samples) };
                }
            }

            var pool = AssetDatabase.LoadAssetAtPath<SkillPool>("Assets/Emberdelve/Resources/Emberdelve/SkillPool.asset");
            if (!pool) throw new InvalidOperationException("Missing shared skill pool");
            track(pool);
            // Preserve the practice hall's four built-in offsets. Shared abilities
            // follow them in exactly the order used by the lobby.
            var abilities = builder.Allocate(ref k.Abilities,4+pool.universalActives.Length);
            for (int i = 0; i < abilities.Length; ++i)
            {
                var skill = i < 4 ? (i < 2 ? warrior : archer).activeSkills[i % 2] : pool.universalActives[i-4];
                track(skill);
                abilities[i] = new AbilitySpec
                {
                    Id = Id(skill), Kind = (int)skill.effect, Cost = skill.EffectiveManaCost,
                    Cooldown = Ticks(SkillCooldownRules.Duration(skill.EffectiveCooldown, stats.SkillCooldownFactor)),
                    Count = skill.projectileCount, Targets = skill.IsProjectileSkill ? skill.projectileMaxTargets : skill.maxTargets,
                    Distance = skill.dashDistance, Duration = Ticks(skill.dashDuration), Radius = skill.radius,
                    Speed = skill.projectileSpeedMultiplier, Gravity = skill.projectileGravityMultiplier,
                    Damage = skill.damageMultiplier, Flat = skill.flatDamage, Spread = skill.spreadDegrees,
                    Buff = skill.selfStatus == StatusKind.None ? 0 : Ticks(skill.selfStatusDuration), BuffScale = skill.selfStatusMagnitude,
                    Slow = skill.targetStatus == StatusKind.None ? 0 : Ticks(skill.targetStatusDuration), SlowScale = skill.targetStatusMagnitude
                };
            }
            if (!enemy)
            {
                // Capture paired passives with the same stat stack as the classic
                // character. The actor already includes the default pair.
                int count = hero.passiveSkills.Length+pool.universalPassives.Length;
                var ids = builder.Allocate(ref k.PassiveIds,count);
                var pairs = builder.Allocate(ref k.PassivePairs,count*count);
                SkillData Perk(int i) => i < hero.passiveSkills.Length ? hero.passiveSkills[i] :
                    pool.universalPassives[i-hero.passiveSkills.Length];
                for (int i = 0; i < count; ++i)
                {
                    track(Perk(i));
                    ids[i] = Id(Perk(i));
                    for (int j = 0; j < i; ++j)
                    {
                        var mods = new System.Collections.Generic.List<Emberdelve.Data.StatModifier>(Perk(i).modifiers);
                        mods.AddRange(Perk(j).modifiers);
                        stack.SetSource(CharacterStatStack.PassiveSourceKey,mods,null);
                        var selected = EffectiveStatsResolver.Capture(hero,stat,stack,null,null,default);
                        var change = new Emberdelve.Components.StatModifier
                        {
                            Source = Emberdelve.Components.StatModifier.PassiveSource, Health = selected.MaxHealth-stats.MaxHealth,
                            Mana = selected.MaxMana-stats.MaxMana,
                            Armor = selected.ArmorRating-stats.ArmorRating,
                            Regen = selected.ManaRegenPerSecond-stats.ManaRegenPerSecond,
                            Melee = selected.GetOutgoingDamageMultiplier(sword)-k.Stats.Melee,
                            Ranged = selected.GetOutgoingDamageMultiplier(bow)-k.Stats.Ranged,
                            BlockRecoilReduction = stack.Flat(SkillStat.BlockReduction) - k.Stats.BlockRecoilReduction,
                            Movement = Movement(stack)
                        };
                        pairs[i*count+j] = pairs[j*count+i] = change;
                    }
                }
            }
            return builder.CreateBlobAssetReference<CombatProfile>(Allocator.Persistent);
        }
    }
}
#endif
