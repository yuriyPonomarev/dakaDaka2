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
    [UpdateInGroup(typeof(ContactStage)), UpdateAfter(typeof(ProjectileMoveSystem)), UpdateAfter(typeof(MeleeSweepSystem))]
    public partial struct HitResolveSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();

        public void OnUpdate(ref SystemState state)
        {
            bool server = state.WorldUnmanaged.IsServer();
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            ref var metrics = ref SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW;
            foreach (var (hits, actor, origin, cues, entity) in SystemAPI.Query<DynamicBuffer<HitCandidate>,
                         RefRO<PlayerIdentity>, RefRO<LocalTransform>, DynamicBuffer<CueEvent>>().WithAll<Simulate>().WithEntityAccess())
            {
                foreach (var hit in hits)
                {
                    var target = hit.Target;
                    if (!SystemAPI.HasBuffer<DamageEvent>(target) || SystemAPI.GetComponent<Health>(target).Value <= 0) continue;
                    metrics.Contacts++;
                    int id = actor.ValueRO.Value;
                    if (!server)
                    {
                        // Do not inspect BotTag and never infer the server's block result on the attacker.
                        metrics.Neutral++;
                        var neutral = CombatClock.Cue(CueKind.ImpactFlash, hit.Tick, id, hit.Point);
                        neutral.Tint = new float4(.72f,.76f,.8f,1);
                        neutral.Duration = .06f;
                        neutral.Strength = .07f;
                        neutral.Flags = CueFlags.Local;
                        cues.Add(neutral);
                        continue;
                    }
                    if (hit.BodyTick.IsValid && hit.Tick.TicksSince(hit.BodyTick) > 0)
                    {
                        metrics.HistoricHits++;
                        metrics.LargestDelay = math.max(metrics.LargestDelay, (uint)hit.Tick.TicksSince(hit.BodyTick));
                    }
                    bool enemy = SystemAPI.HasComponent<EnemyTag>(target);
                    ref var k = ref SystemAPI.GetComponent<CombatKitRef>(target).Value.Value;
                    bool ready = CombatTrace.SelectGuard(enemy, SystemAPI.HasComponent<BotTag>(target),
                        SystemAPI.GetComponent<GuardState>(target), SystemAPI.GetBuffer<GuardHistory>(target),
                        hit.Tick, hit.BodyTick, k.GuardDelay, out var guard);
                    bool blocked = ready && CombatTrace.Covered(ref k, hit, guard);
                    if (blocked)
                    {
                        metrics.Blocks++;
                        if (!hit.Payload.Ranged)
                        {
                            if (!guard.Shield && !guard.Bow && k.Riposte >= 0)
                                SystemAPI.GetBuffer<ParryEvent>(target).Add(new ParryEvent { Tick = hit.Tick });
                            SystemAPI.GetBuffer<ReactionRequest>(entity).Add(new ReactionRequest { Kind = 2, Duration = k.Deflect });
                        }
                        else
                        {
                            var arrows = SystemAPI.GetBuffer<ProjectileState>(entity);
                            if (hit.Arrow >= 0 && hit.Arrow < arrows.Length) arrows.ElementAt(hit.Arrow).Remaining = 0;
                        }
                        SystemAPI.GetBuffer<ReactionRequest>(target).Add(new ReactionRequest { Kind = 1, Duration = k.Block });
                    }
                    else
                    {
                        if (hit.Payload.SlowTicks > 0 && hit.Payload.Slow < 1)
                            SystemAPI.GetBuffer<ApplyStatus>(target).Add(new ApplyStatus { Source = id, Kind = 1,
                                Value = hit.Payload.Slow, Duration = hit.Payload.SlowTicks });
                        if (enemy && hit.Payload.Power >= k.StaggerResist && k.Stagger > 0)
                            SystemAPI.GetBuffer<ReactionRequest>(target).Add(new ReactionRequest { Kind = 3,
                                Duration = k.Stagger, Immunity = k.Immunity,
                                Push = math.normalizesafe((hit.Defender - origin.ValueRO.Position) * new float3(1,0,1)) * .1f });
                    }
                    float reduction = CombatMath.PhysicalReduction(SystemAPI.GetComponent<StatBlock>(target).Armor);
                    SystemAPI.GetBuffer<DamageEvent>(target).Add(new DamageEvent { Tick = hit.Tick, Source = id,
                        Amount = blocked ? 0 : math.max(1, hit.Payload.Damage * (1 - reduction)), Zone = hit.Zone,
                        Point = hit.Point, Blocked = blocked });
                }
                hits.Clear();
            }
        }
    }
}
