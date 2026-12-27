using Emberdelve.Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace Emberdelve.Simulation.Combat
{
    [BurstCompile, UpdateInGroup(typeof(StrikeStage))]
    public partial struct WeaponActionSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            bool server = state.WorldUnmanaged.IsServer();
            foreach (var (cmd, weapon, actor, pose, cues, tuning) in SystemAPI.Query<RefRO<PlayerCommand>,
                         RefRW<WeaponState>, RefRO<PlayerIdentity>, RefRO<LocalTransform>, DynamicBuffer<CueEvent>, RefRO<StrikeTuning>>()
                         .WithAll<Simulate>())
            {
                if (!cmd.ValueRO.Attack.IsSet || weapon.ValueRO.Weapon == 0) continue;
                var last = weapon.ValueRO.Started;
                if (last.IsValid && time.ServerTick.TicksSince(last) < tuning.ValueRO.ReadyTick) continue;
                weapon.ValueRW.Started = time.ServerTick;
                weapon.ValueRW.Swings++;
                if (!server && !time.IsFirstTimeFullyPredictingTick)
                {
                    SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW.Replayed++;
                    continue;
                }
                SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW.Swings++;
                cues.Add(new CueEvent { Tick = time.ServerTick, Type = CueKind.Swing, Source = actor.ValueRO.Value,
                    Point = pose.ValueRO.Position + math.up(), Strength = .8f, Pitch = 1 });
            }
        }
    }

    [BurstCompile, UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(WeaponActionSystem))]
    public partial struct MeleeSweepSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SliceRoom>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            bool server = state.WorldUnmanaged.IsServer();
            if (time.IsPartialTick || (!server && !time.IsFirstTimeFullyPredictingTick)) return;
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>().PhysicsWorld;
            bool saved = SystemAPI.TryGetSingleton<PhysicsWorldHistorySingleton>(out var history);
            foreach (var (weapon, pose, delay, hits, entity) in SystemAPI.Query<RefRO<WeaponState>,
                         RefRO<LocalTransform>, RefRO<CommandDataInterpolationDelay>, DynamicBuffer<HitCandidate>>()
                         .WithAll<Simulate>().WithEntityAccess())
            {
                if (!weapon.ValueRO.Started.IsValid ||
                    time.ServerTick.TicksSince(weapon.ValueRO.Started) != SystemAPI.GetComponent<StrikeTuning>(entity).ContactTick)
                    continue;
                uint back = server ? math.min(delay.ValueRO.Delay + 1u, SliceRoom.History - 1u) : 0u;
                var world = physics.CollisionWorld;
                var used = time.ServerTick;
                if (server && saved && history.LatestStoredTick.IsValid)
                    history.GetCollisionWorldFromTick(time.ServerTick, back, ref physics, out world, out _, out used);
                float3 forward = pose.ValueRO.Forward();
                float3 origin = pose.ValueRO.Position + math.up() + forward * .58f;
                if (!world.SphereCast(origin, .21f, forward, 1.65f, out var hit, CollisionMatrix.For(CollisionLayers.Projectile))
                    || hit.Entity == entity || !SystemAPI.HasComponent<Health>(hit.Entity)) continue;
                ref var counts = ref SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW;
                counts.Contacts++;
                if (!server) continue;
                if (used.IsValid && time.ServerTick.TicksSince(used) > 0)
                {
                    counts.HistoricHits++;
                    counts.LargestDelay = math.max(counts.LargestDelay, (uint)time.ServerTick.TicksSince(used));
                }
                hits.Add(new HitCandidate { Target = hit.Entity, Point = hit.Position, Tick = time.ServerTick });
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [BurstCompile, UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(MeleeSweepSystem))]
    public partial struct HitResolveSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (actor, hits) in SystemAPI.Query<RefRO<PlayerIdentity>, DynamicBuffer<HitCandidate>>().WithAll<Simulate>())
            {
                foreach (var hit in hits)
                    if (SystemAPI.HasBuffer<DamageEvent>(hit.Target) && SystemAPI.GetComponent<Health>(hit.Target).Value > 0)
                        SystemAPI.GetBuffer<DamageEvent>(hit.Target).Add(new DamageEvent
                            { Source = actor.ValueRO.Value, Amount = 5, Tick = hit.Tick, Point = hit.Point });
                hits.Clear();
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [BurstCompile, UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(HitResolveSystem))]
    public partial struct DamageApplySystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (hp, damage, cues) in SystemAPI.Query<RefRW<Health>, DynamicBuffer<DamageEvent>,
                         DynamicBuffer<CueEvent>>().WithAll<Simulate>())
            {
                foreach (var hit in damage)
                {
                    hp.ValueRW.Value = math.max(0, hp.ValueRO.Value - hit.Amount);
                    SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW.Applied++;
                    cues.Add(new CueEvent { Source = hit.Source, Type = CueKind.Impact, Tick = hit.Tick,
                        Point = hit.Point, Strength = 1, Pitch = 1 });
                    cues.Add(new CueEvent { Source = hit.Source, Type = CueKind.ImpactFlash, Tick = hit.Tick,
                        Point = hit.Point, Strength = .22f, Duration = .18f, Tint = new float4(1, .7f, .3f, 1) });
                }
                damage.Clear();
            }
        }
    }
}
