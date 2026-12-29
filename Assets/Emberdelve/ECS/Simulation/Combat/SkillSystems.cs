using Emberdelve.Components;
using Emberdelve.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using Emberdelve.Rules;
using Unity.Physics;

namespace Emberdelve.Simulation.Combat
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(ReloadSystem))]
    public partial struct SkillCastSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            var tick = time.ServerTick;
            foreach (var (cmd, cast, kit, cooldown, mana, weapon, actor) in SystemAPI.Query<DynamicBuffer<ActionIntent>,
                         RefRW<SkillCast>, RefRO<CombatKitRef>, DynamicBuffer<Cooldown>, RefRO<Mana>, RefRO<WeaponState>>()
                         .WithAll<Simulate>().WithEntityAccess())
            {
                ref var k = ref kit.ValueRO.Value.Value;
                if (cast.ValueRO.Start.IsValid)
                {
                    if (tick.TicksSince(cast.ValueRO.Start) < k.Abilities[cast.ValueRO.Index].Duration) continue;
                    cast.ValueRW = default;
                }
                if (cmd.IsEmpty || cmd[0].CancelDraw || cmd[0].Block || cmd[0].Reload) continue;
                bool ranged = weapon.ValueRO.Weapon == k.Bow;
                var draw = SystemAPI.GetComponent<DrawState>(actor);
                bool prepared = draw.PreparedSkill != 0;
                if (!prepared && (cmd[0].Skill < 1 || cmd[0].Skill > 2)) continue;
                int index = prepared ? draw.PreparedSkill - 1 :
                    AbilitySpec.IndexForSlot(ref k,SystemAPI.GetBufferLookup<SkillSlot>(true)[actor],cmd[0].Skill-1,ranged);
                if ((uint)index >= k.Abilities.Length || index >= cooldown.Length || CombatClock.Waiting(tick, cooldown[index].Ready))
                {
                    if (prepared) cmd.ElementAt(0).CancelDraw = true;
                    continue;
                }
                var skill = k.Abilities[index];
                // A simultaneous attack confirms a bow skill and takes priority over other skills.
                if (mana.ValueRO.Value < skill.Cost || (!skill.UsesBow && (prepared || cmd[0].Press)))
                {
                    if (prepared) cmd.ElementAt(0).CancelDraw = true;
                    continue;
                }
                if (skill.UsesBow)
                {
                    var ammo = SystemAPI.GetComponent<AmmoState>(actor);
                    if (!ranged || ammo.ReloadEnd.IsValid || ammo.Loaded < skill.Count || CombatClock.Waiting(tick, draw.Ready))
                    {
                        if (prepared) cmd.ElementAt(0).CancelDraw = true;
                        continue;
                    }
                    // Only the ranged system changes the draw. Confirm a queued click once
                    // the validated ability reaches full charge, including on prediction replay.
                    if (!prepared || !(draw.ReleaseQueued || cmd[0].Press) ||
                        tick.TicksSince(draw.Start) < math.max(1, draw.DrawTicks))
                    {
                        cmd.ElementAt(0).NockSkill = index + 1;
                        continue;
                    }
                }
                cast.ValueRW = new SkillCast { Index = index, Start = tick,
                    Direction = SystemAPI.GetComponent<LocalTransform>(actor).Forward() };
                cooldown.ElementAt(index) = new Cooldown { Ready = CombatClock.After(tick, skill.Cooldown) };
                if (!state.WorldUnmanaged.IsServer()) continue;
                SystemAPI.GetBuffer<SpendMana>(actor).Add(new SpendMana { Value = skill.Cost });
                SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW.Casts++;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(SkillCastSystem))]
    public partial struct SkillEffectSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            foreach (var (cast, kit, pose, id, entity) in SystemAPI.Query<RefRO<SkillCast>, RefRO<CombatKitRef>,
                         RefRO<LocalTransform>, RefRO<PlayerIdentity>>().WithAll<Simulate>().WithEntityAccess())
            {
                if (cast.ValueRO.Start != time.ServerTick) continue;
                var skill = kit.ValueRO.Value.Value.Abilities[cast.ValueRO.Index];
                if (skill.UsesBow)
                {
                    SystemAPI.GetBuffer<FireRequest>(entity).Add(new FireRequest { Shot = skill, Charge = 1 });
                    continue;
                }
                if (!state.WorldUnmanaged.IsServer() || skill.Kind != 2) continue;
                if (skill.Buff > 0) SystemAPI.GetBuffer<ApplyStatus>(entity).Add(new ApplyStatus
                    { Source = id.ValueRO.Value, Kind = 2, Duration = skill.Buff, Value = skill.BuffScale });
                if (skill.Slow <= 0 && skill.Flat <= 0) continue;
                int count = 0;
                foreach (var (target, health, victim) in SystemAPI.Query<RefRO<LocalTransform>, RefRO<Health>>()
                             .WithAll<EnemyTag, Simulate>().WithEntityAccess())
                {
                    if (health.ValueRO.Value <= 0 || math.distancesq(target.ValueRO.Position, pose.ValueRO.Position) > skill.Radius*skill.Radius)
                        continue;
                    if (skill.Slow > 0) SystemAPI.GetBuffer<ApplyStatus>(victim).Add(new ApplyStatus { Source = id.ValueRO.Value,
                        Kind = 1, Duration = skill.Slow, Value = skill.SlowScale });
                    if (skill.Flat > 0) SystemAPI.GetBuffer<DamageEvent>(victim).Add(new DamageEvent { Tick = time.ServerTick, Source = id.ValueRO.Value,
                        Amount = skill.Flat, Point = target.ValueRO.Position + math.up() });
                    if (++count == skill.Targets) break;
                }
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(SkillCastSystem))]
    public partial struct DashSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            foreach (var (cast, kit, impulses, hp) in SystemAPI.Query<RefRO<SkillCast>, RefRO<CombatKitRef>,
                         DynamicBuffer<MoveImpulse>, RefRO<Health>>().WithAll<Simulate>())
            {
                if (!cast.ValueRO.Start.IsValid || hp.ValueRO.Value <= 0) continue;
                var skill = kit.ValueRO.Value.Value.Abilities[cast.ValueRO.Index];
                int age = time.ServerTick.TicksSince(cast.ValueRO.Start);
                if (skill.Kind != 1 || age < 0 || age >= skill.Duration) continue;
                impulses.Add(new MoveImpulse { Delta = cast.ValueRO.Direction * (skill.Distance / skill.Duration) });
            }
        }
    }
}
