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

        // A real contact still absorbs the whole hit. Gear and passives reduce
        // the kick and the time spent reacting, never widening the guard or granting parry.
        public static ReactionRequest BlockReaction(ref CombatProfile kit, float power, float resist, float recoilReduction)
        {
            float remaining = 1f - math.saturate(recoilReduction);
            float ratio = resist > 0 ? power * remaining / resist : 0;
            int force = ratio >= kit.BlockThresholds.y ? 2 : ratio >= kit.BlockThresholds.x ? 1 : 0;
            return new ReactionRequest
            {
                Kind = 1, Strength = (byte)(force + 1),
                Duration = math.max(1, (int)math.round(kit.BlockTicks[force] * remaining))
            };
        }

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
                    var contact = hit.Payload.Contact;
                    var guard = new GuardState { Shield = contact == GuardContact.Shield, Bow = contact == GuardContact.Bow };
                    bool parry = contact == GuardContact.Parry;
                    bool blocked = contact != GuardContact.Flesh;
                    if (contact == GuardContact.Resolve)
                    {
                        bool ready = CombatTrace.SelectGuard(enemy, SystemAPI.HasComponent<BotTag>(target),
                            SystemAPI.GetComponent<GuardState>(target), SystemAPI.GetBuffer<GuardHistory>(target),
                            hit.Tick, hit.BodyTick, k.GuardDelay, out guard);
                        blocked = ready && CombatTrace.Covered(ref k, hit, guard, out parry);
                    }
                    if (blocked)
                    {
                        metrics.Blocks++;
                        if (!hit.Payload.Ranged)
                        {
                            if (!guard.Shield && !guard.Bow && k.Riposte >= 0)
                                SystemAPI.GetBuffer<ParryEvent>(target).Add(new ParryEvent { Tick = hit.Tick, Cancel = !parry });
                            int deflect = SystemAPI.HasComponent<CombatKitRef>(entity)
                                ? SystemAPI.GetComponent<CombatKitRef>(entity).Value.Value.Deflect : k.Deflect;
                            SystemAPI.GetBuffer<ReactionRequest>(entity).Add(new ReactionRequest { Kind = 2, Duration = deflect });
                        }
                        else
                        {
                            var arrows = SystemAPI.GetBuffer<ProjectileState>(entity);
                            if (hit.Arrow >= 0 && hit.Arrow < arrows.Length) arrows.ElementAt(hit.Arrow).Remaining = 0;
                        }
                        float resist = guard.Shield ? k.ShieldResist : guard.Bow ? k.BowResist : k.GuardResist;
                        var defender = SystemAPI.GetComponent<StatBlock>(target);
                        SystemAPI.GetBuffer<ReactionRequest>(target).Add(
                            BlockReaction(ref k, hit.Payload.Power, resist, defender.BlockRecoilReduction));
                    }
                    else
                    {
                        // Only the server knows whether a contact got past the guard. Publish
                        // one stop per swing, but refresh the marker for each new impact.
                        if (SystemAPI.HasComponent<WeaponState>(entity))
                        {
                            ref var hands = ref SystemAPI.GetComponentRW<WeaponState>(entity).ValueRW;
                            if (hands.ConfirmedHit != hit.Tick || hit.Zone == Core.HitLocation.Head)
                                hands.HitZone = hit.Zone;
                            hands.ConfirmedHit = hit.Tick;
                            if (!hit.Payload.Ranged && hands.Started.IsValid &&
                                (!hands.FirstMeleeHit.IsValid || hands.Started.IsNewerThan(hands.FirstMeleeHit)))
                                hands.FirstMeleeHit = hit.Tick;
                        }
                        if (!enemy)
                        {
                            ref var hurt = ref SystemAPI.GetComponentRW<HitReaction>(target).ValueRW;
                            hurt.Impact = hit.Tick;
                            hurt.ImpactDirection = math.normalizesafe(hit.Payload.Ranged
                                ? (hit.End - hit.Start).xz : (hit.Defender - origin.ValueRO.Position).xz);
                        }
                        if (hit.Payload.SlowTicks > 0 && hit.Payload.Slow < 1)
                            SystemAPI.GetBuffer<ApplyStatus>(target).Add(new ApplyStatus { Source = id, Kind = 1,
                                Value = hit.Payload.Slow, Duration = hit.Payload.SlowTicks });
                        if (hit.Payload.DotDamage > 0 && hit.Payload.DotTicks > 0)
                            SystemAPI.GetBuffer<ApplyStatus>(target).Add(new ApplyStatus { Source = id,
                                Kind = hit.Payload.DotKind, Value = hit.Payload.DotDamage, Duration = hit.Payload.DotTicks });
                        if (enemy && hit.Payload.Power >= k.StaggerResist && k.Stagger > 0)
                            SystemAPI.GetBuffer<ReactionRequest>(target).Add(new ReactionRequest { Kind = 3,
                                Duration = k.Stagger, Immunity = k.Immunity,
                                Push = math.normalizesafe((hit.Defender - origin.ValueRO.Position) * new float3(1,0,1)) * .1f });
                    }
                    float reduction = hit.Payload.BypassArmor ? 0 : CombatMath.PhysicalReduction(SystemAPI.GetComponent<StatBlock>(target).Armor);
                    float damage = math.max(1, hit.Payload.Damage * (1 - reduction));
                    if (hit.Payload.Ranged && hit.Payload.Falloff > 0) damage = math.max(1, damage * hit.Payload.Falloff);
                    SystemAPI.GetBuffer<DamageEvent>(target).Add(new DamageEvent { Tick = hit.Tick, Source = id,
                        Amount = blocked ? 0 : damage, Zone = hit.Zone,
                        Point = hit.Point, Blocked = blocked });
                }
                hits.Clear();
            }
        }
    }
}
