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

        public BlobAssetReference<CombatProfile> Build(bool enemy, Action<Object> track)
        {
            T Load<T>(string name) where T : Object
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>("Assets/Emberdelve/Data/" + name + ".asset");
                if (!asset) throw new InvalidOperationException(name);
                track(asset);
                return asset;
            }

            var hero = Load<CharacterClassData>("Class_Warrior");
            var archer = Load<CharacterClassData>("Class_Archer");
            var skeleton = Load<EnemyData>("Enemy_SkeletonAxeman");
            var sword = hero.primaryWeapon;
            var bow = Load<WeaponData>("Weapon_HollowBow");
            track(sword);
            track(hero.offhandShield);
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
            k.Stats = new StatBlock
            {
                MaxHealth = enemy ? skeleton.maxHealth : stats.MaxHealth, MaxMana = enemy ? 0 : stats.MaxMana,
                Melee = enemy ? 1 : stats.GetOutgoingDamageMultiplier(sword),
                Ranged = enemy ? 1 : stats.GetOutgoingDamageMultiplier(bow),
                Armor = enemy ? 0 : stats.ArmorRating, Movement = 1
            };
            k.Regen = enemy ? 0 : stats.HealthRegenPerSecond;
            k.RegenDelay = Ticks(stats.HealthRegenDelay);
            k.ManaRegen = enemy ? 0 : stats.ManaRegenPerSecond;
            k.ManaDelay = Ticks(stats.ManaRegenDelay);
            k.Eye = hero.standEyeHeight;
            k.LowEye = hero.crouchEyeHeight;
            k.Arc = enemy ? skeleton.blockArcDegrees : hero.blockArc;
            k.GuardMove = hero.guardSpeedMultiplier;
            k.GuardDelay = Ticks(flow.guardReadySeconds);
            k.GuardResist = sword.impactResist;
            k.Block = Ticks(CombatFlowRules.BlockReactionSeconds(sword.impactPower, sword.impactResist, flow));
            k.Deflect = Ticks(flow.deflectedSeconds);
            k.Stagger = Ticks(skeleton.staggerSeconds);
            k.Immunity = Ticks(skeleton.staggerImmunitySeconds);
            k.StaggerResist = skeleton.staggerImpactResist;
            k.Sword = Id(sword);
            k.SwordDamage = sword.DamageAtRange(0);
            k.SwordMove = CombatFlowRules.HeldFactor(sword, hero.offhandShield, true);
            k.SwordSlow = sword.hitSlowMultiplier;
            k.SwordSlowTicks = Ticks(sword.hitSlowDuration);
            k.Bow = Id(bow);
            k.BowMove = CombatFlowRules.HeldFactor(bow, null, false);
            k.DrawMove = bow.drawMoveMultiplier;
            k.ReloadMove = bow.reloadMoveMultiplier;
            k.BowSlow = bow.hitSlowMultiplier;
            k.BowSlowTicks = Ticks(bow.hitSlowDuration);
            k.Magazine = bow.magazineSize;
            k.Reserve = archer.startingReserveAmmo;
            k.Draw = Ticks(ActionSpeedRules.DrawDuration(bow.drawTime, stats.ActionSpeedFactor));
            k.Reload = Ticks(ActionSpeedRules.ReloadDuration(bow.reloadTime, stats.ActionSpeedFactor));
            k.FireDelay = Ticks(bow.cooldown);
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

            var guard = GuardBladePose.Resolve(Vector3.zero, Quaternion.identity, true);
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
            k.BowCenter = BowGuardPose.RaisedPosition;
            k.BowRotation = BowGuardPose.RaisedRotation;
            var parts = builder.Allocate(ref k.BowParts, BowGuardPose.PartCount);
            for (int i = 0; i < parts.Length; ++i)
                parts[i] = new EdgeSample { A = BowGuardPose.Part(i).Center, B = BowGuardPose.Part(i).Size * .5f };

            var zones = builder.Allocate(ref k.Zones, sword.impactZones.Length);
            for (int i = 0; i < zones.Length; ++i)
                zones[i] = new float2(sword.impactZones[i].from, sword.impactZones[i].multiplier);
            var location = builder.Allocate(ref k.Location, 7);
            for (int i = 0; i < location.Length; ++i)
                location[i] = HitLocationTable.Default.Multiplier((HitLocation)i);
            k.ComboLength = sword.ComboLength;
            k.Riposte = sword.CanRiposteWeapon ? sword.ComboLength : -1;
            k.RiposteTicks = Ticks(sword.riposteWindow);
            var steps = builder.Allocate(ref k.Steps, k.ComboLength + sword.RiposteStrikeCount);
            for (int i = 0; i < steps.Length; ++i)
            {
                bool counter = i >= sword.ComboLength;
                int index = counter ? sword.riposteSwingPatterns[i - sword.ComboLength] : sword.comboSteps[i].patternIndex;
                var pattern = sword.swingPatterns[index];
                track(pattern);
                var t = counter ? pattern.Timing : sword.ComboTiming(i, pattern);
                var timed = ActionSpeedRules.Resolve(t.Windup, t.Active, t.Recovery, t.WallRecoil,
                    sword.cooldown, stats.ActionSpeedFactor, 0);
                ref var step = ref steps[i];
                step.Pattern = index;
                step.Windup = Ticks(timed.Windup);
                step.ActiveEnd = Ticks(timed.Windup + timed.Active);
                step.End = Ticks(timed.Total);
                step.ChainEnd = counter ? 0 : Ticks(timed.Windup + timed.Active + sword.ComboWindowAfter(i));
                step.Recoil = Ticks(timed.WallRecoil);
                step.Radius = pattern.sweepRadius;
                step.PatternScale = pattern.damageMultiplier;
                step.ComboScale = counter ? sword.riposteDamageMultiplier : sword.comboSteps[i].damageMultiplier;
                step.Power = sword.impactPower * Mathf.Max(.01f, pattern.impactPowerScale);
                step.Movement = new float3(pattern.windupMoveMultiplier, pattern.activeMoveMultiplier, pattern.recoveryMoveMultiplier);
                step.Targets = pattern.maxTargets;
                int samples = SwingGeometry.SampleCount(pattern, sword, flow.swingTurnCeilingDegPerSec, timed.Active);
                step.Window = math.clamp((int)math.ceil(samples * math.saturate(pattern.contactWindow / t.Active)), 0, samples);
                var path = builder.Allocate(ref step.Path, samples + 1);
                var frame = new SwingFrame(Vector3.zero, Quaternion.identity);
                for (int j = 0; j <= samples; ++j)
                {
                    SwingGeometry.PathSegment(frame, pattern, pattern.BladeLength(sword), j / (float)samples, out var a, out var b);
                    path[j] = new EdgeSample { A = a, B = b, Tick = Ticks(timed.Windup + timed.Active * j / samples) };
                }
            }

            var abilities = builder.Allocate(ref k.Abilities, 4);
            for (int i = 0; i < abilities.Length; ++i)
            {
                var skill = (i < 2 ? hero : archer).activeSkills[i % 2];
                track(skill);
                abilities[i] = new AbilitySpec
                {
                    Id = Id(skill), Kind = (int)skill.effect, Cost = skill.EffectiveManaCost,
                    Cooldown = Ticks(SkillCooldownRules.Duration(skill.EffectiveCooldown, stats.SkillCooldownFactor)),
                    Count = skill.projectileCount, Targets = skill.IsProjectileSkill ? skill.projectileMaxTargets : skill.maxTargets,
                    Distance = skill.dashDistance, Duration = Ticks(skill.dashDuration), Radius = skill.radius,
                    Speed = skill.projectileSpeedMultiplier, Gravity = skill.projectileGravityMultiplier,
                    Damage = skill.damageMultiplier, Flat = skill.flatDamage, Spread = skill.spreadDegrees,
                    Buff = Ticks(skill.selfStatusDuration), BuffScale = skill.selfStatusMagnitude,
                    Slow = Ticks(skill.targetStatusDuration), SlowScale = skill.targetStatusMagnitude
                };
            }
            return builder.CreateBlobAssetReference<CombatProfile>(Allocator.Persistent);
        }
    }
}
