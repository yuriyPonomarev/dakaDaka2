using Unity.Burst;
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
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(DamageStage))]
    [BurstCompile]
    public partial struct StatusTickSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            foreach (var (pending, effects, damage, dirty, pose, stats) in SystemAPI.Query<DynamicBuffer<ApplyStatus>,
                         DynamicBuffer<StatusEffect>, DynamicBuffer<DamageEvent>, DynamicBuffer<StatsDirty>, RefRO<LocalTransform>, RefRO<StatBlock>>())
            {
                foreach (var request in pending)
                {
                    if (request.Duration <= 0 || request.Kind < 1 || request.Kind > 4) continue;
                    int i = 0;
                    while (i < effects.Length && effects[i].Kind != request.Kind) ++i;
                    if (i == effects.Length) effects.Add(default);
                    var old = effects[i];
                    var until = CombatClock.After(now, request.Duration);
                    float strength = request.Value;
                    if (request.Kind >= 3)
                    {
                        // One entry per damage type. Replace only if the new total covers the unpaid damage.
                        // Preserve the pulse clock, but start accruing the replacement at this tick.
                        if (request.Value < (double)old.Value * old.Seconds + old.Owed) continue;
                        float seconds = request.Duration / (float)SliceRoom.Hz;
                        effects.ElementAt(i) = new StatusEffect { Kind = request.Kind, Source = request.Source,
                            Seconds = seconds, Value = request.Value / seconds, End = until,
                            Next = old.Next.IsValid ? old.Next : CombatClock.After(now, SliceRoom.Hz - 1) };
                        continue;
                    }
                    if (CombatClock.Waiting(now, old.End))
                    {
                        if (old.End.IsNewerThan(until)) until = old.End;
                        strength = request.Kind == 1 ? math.min(old.Value, strength) : math.max(old.Value, strength);
                    }
                    effects.ElementAt(i) = new StatusEffect { Kind = request.Kind, Source = request.Source, Value = strength,
                        End = until, Next = old.Next.IsValid ? old.Next : CombatClock.After(now, SliceRoom.Hz) };
                    if (dirty.IsEmpty) dirty.Add(default);
                }
                pending.Clear();
                for (int i = effects.Length - 1; i >= 0; --i)
                {
                    var effect = effects[i];
                    if (effect.Kind >= 3)
                    {
                        const float dt = 1f / SliceRoom.Hz;
                        float step = math.min(dt, effect.Seconds);
                        // StatusComponent on Mono rounds once on storing Owed. Rounding
                        // the product first in Burst shifts the 9-tick bleed by one ULP.
                        effect.Owed = (float)(effect.Owed + (double)effect.Value * step);
                        effect.Seconds -= step;
                        bool ending = effect.Seconds <= .001f;
                        if (ending) effect.Owed = (float)(effect.Owed + (double)effect.Value * effect.Seconds);
                        if (ending || !CombatClock.Waiting(now, effect.Next))
                        {
                            float amount = effect.Owed;
                            if (effect.Kind == 3) amount *= 1f - CombatMath.PhysicalReduction(stats.ValueRO.Armor);
                            if (effect.Owed >= .01f) damage.Add(new DamageEvent { Amount = amount, Tick = now,
                                Source = effect.Source, Point = pose.ValueRO.Position + math.up() });
                            effect.Owed = 0;
                            effect.Next = CombatClock.After(now, SliceRoom.Hz);
                        }
                        effects.ElementAt(i) = effect;
                        if (!ending) continue;
                    }
                    else if (CombatClock.Waiting(now, effect.End)) continue;
                    effects.RemoveAtSwapBack(i);
                    if (dirty.IsEmpty) dirty.Add(default);
                }
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(DamageStage), OrderLast = true), UpdateAfter(typeof(StatusTickSystem))]
    [BurstCompile]
    public partial struct DamageApplySystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var room = SystemAPI.GetSingletonEntity<SliceRoom>();
            ref var metrics = ref SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW;
            foreach (var (hp, stats, requests, cues, id) in SystemAPI.Query<RefRW<Health>, RefRO<StatBlock>,
                         DynamicBuffer<DamageEvent>, DynamicBuffer<CueEvent>, RefRO<PlayerIdentity>>())
            {
                ref var h = ref hp.ValueRW;
                h.Max = stats.ValueRO.MaxHealth;
                h.Value = math.min(h.Value, h.Max);
                foreach (var evt in requests)
                {
                    if (h.Value <= 0 || evt.Amount < 0 || !math.isfinite(evt.Amount)) continue;
                    if (evt.Healing)
                    {
                        if (!h.Hurt.IsValid || h.Hurt != evt.Tick) h.Value = math.min(h.Max, h.Value + evt.Amount);
                        continue;
                    }
                    if (SystemAPI.HasBuffer<CombatLedger>(room))
                        SystemAPI.GetBuffer<CombatLedger>(room).Add(new CombatLedger { Source = evt.Source,
                            Target = id.ValueRO.Value, Tick = evt.Tick, Amount = evt.Amount, Zone = evt.Zone, Blocked = evt.Blocked });
                    if (!evt.Blocked)
                    {
                        h.Hurt = evt.Tick; // RiposteSystem also observes damage from statuses and skills.
                        h.Value = math.max(0, h.Value - evt.Amount);
                        metrics.Applied++;
                        metrics.TotalDamage += evt.Amount;
                    }
                    cues.Add(CombatClock.Cue(evt.Blocked ? CueKind.Parry : CueKind.Impact, evt.Tick, evt.Source, evt.Point));
                    var fx = CombatClock.Cue(evt.Blocked ? CueKind.ParrySparks : CueKind.Blood, evt.Tick, evt.Source, evt.Point);
                    fx.Duration = .18f;
                    fx.Strength = .22f;
                    fx.Tint = evt.Blocked ? new float4(1,.75f,.3f,1) : new float4(.55f,.015f,.02f,1);
                    cues.Add(fx);
                }
                requests.Clear();
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(DamageStage), OrderLast = true), UpdateAfter(typeof(DamageApplySystem))]
    [BurstCompile]
    public partial struct DeathSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            foreach (var (hp, id, pose, cues, actor) in SystemAPI.Query<RefRO<Health>, RefRO<PlayerIdentity>,
                         RefRO<LocalTransform>, DynamicBuffer<CueEvent>>().WithDisabled<Dead>().WithEntityAccess())
            {
                if (hp.ValueRO.Value > 0) continue;
                SystemAPI.SetComponentEnabled<Dead>(actor, true);
                SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW.Kills++;
                cues.Add(CombatClock.Cue(SystemAPI.HasComponent<EnemyTag>(actor) ? CueKind.EnemyDeath : CueKind.Death,
                    tick, id.ValueRO.Value, pose.ValueRO.Position));
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(DamageStage), OrderLast = true), UpdateAfter(typeof(DeathSystem))]
    [BurstCompile]
    public partial struct HitReactionSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            foreach (var (stateRef, queue, impulses) in SystemAPI.Query<RefRW<HitReaction>, DynamicBuffer<ReactionRequest>,
                         DynamicBuffer<MoveImpulse>>())
            {
                ref var reaction = ref stateRef.ValueRW;
                if (!CombatClock.Waiting(now, reaction.Until)) reaction.Kind = 0;
                foreach (var request in queue)
                {
                    if (request.Kind < reaction.Kind || (request.Kind == 3 && CombatClock.Waiting(now, reaction.ImmuneUntil))) continue;
                    reaction.Strength = request.Strength;
                    reaction.Duration = request.Duration;
                    reaction.Kind = request.Kind;
                    reaction.Until = CombatClock.After(now, request.Duration);
                    if (request.Immunity > 0) reaction.ImmuneUntil = CombatClock.After(now, request.Immunity);
                    if (math.lengthsq(request.Push) > 0) impulses.Add(new MoveImpulse { Delta = request.Push });
                }
                queue.Clear();
            }
        }
    }
}
