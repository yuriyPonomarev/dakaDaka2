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
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(ContactStage), OrderFirst = true)]
    [BurstCompile]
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
            if (time.IsPartialTick) return;
            bool server = state.WorldUnmanaged.IsServer();
            if (!CombatClock.Fresh(time, server)) return;
            var now = time.ServerTick;
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>().PhysicsWorld;
            bool saved = SystemAPI.TryGetSingleton<PhysicsWorldHistorySingleton>(out var history);
            var bodies = new NativeList<int>(Allocator.Temp);
            var histories = SystemAPI.GetBufferLookup<GuardHistory>(true);
            foreach (var (pose, kit, contacts, queue, actor) in SystemAPI.Query<
                         RefRO<LocalTransform>, RefRO<CombatKitRef>, DynamicBuffer<MeleeContact>, DynamicBuffer<HitCandidate>>()
                         .WithAll<Simulate>().WithEntityAccess())
            {
                bool enemy = SystemAPI.HasComponent<EnemyTag>(actor);
                int indexInKit, age;
                quaternion aim;
                float pitch = 0f;
                if (enemy)
                {
                    if (!server) continue;
                    var swing = SystemAPI.GetComponent<AttackChoice>(actor);
                    if (!swing.Committed || swing.Recoil.IsValid || !swing.Swing.IsValid) continue;
                    indexInKit = swing.Variant;
                    age = now.TicksSince(swing.Swing)-swing.Telegraph;
                    aim = quaternion.LookRotationSafe(swing.Direction,math.up());
                }
                else
                {
                    var weapon = SystemAPI.GetComponent<WeaponState>(actor);
                    if (weapon.Phase != AttackPhase.Active) continue;
                    indexInKit = weapon.Step;
                    age = now.TicksSince(weapon.Started);
                    var angles = SystemAPI.GetComponent<LookAngles>(actor).Degrees;
                    aim = CombatClock.Rotation(angles);
                    pitch = angles.y;
                }
                ref var k = ref kit.ValueRO.Value.Value;
                ref var step = ref k.Steps[indexInKit];
                if (age < step.Windup || age > step.ActiveEnd) continue;
                int start = 0;
                while (start < step.Path.Length && step.Path[start].Tick < age) start++;
                float3 eye = pose.ValueRO.Position + math.up() * (SystemAPI.GetComponent<MoveState>(actor).Crouched ? k.LowEye : k.Eye);
                var stats = SystemAPI.GetComponent<StatBlock>(actor);
                bool delayed = server && !SystemAPI.HasComponent<BotTag>(actor) && !SystemAPI.HasComponent<EnemyTag>(actor);
                uint back = delayed ? SystemAPI.GetComponent<CommandDataInterpolationDelay>(actor).Delay + 1u : 0;
                var world = CombatTrace.Snapshot(now, back, saved, history, ref physics, out var seen);
                for (int j = start; j < step.Path.Length && step.Path[j].Tick == age; ++j)
                {
                    CombatTrace.Edge(ref step, j, pitch, out var grip, out var edge);
                    float3 a = eye + math.rotate(aim, grip);
                    float3 tip = eye + math.rotate(aim, edge);
                    float3 b = tip;
                    bool wall = CombatTrace.ClipWall(world, a, ref b, step.Radius,out var obstacle);
                    CombatTrace.Bodies(world, a, b, step.Radius, ref bodies, server);
                    // A guard can intercept a blade before a body is in reach. Clip the
                    // sample to the nearest ready guard, preserving earlier flesh hits.
                    HitCandidate block = default;
                    float nearest = float.PositiveInfinity;
                    if (server && contacts.Length < step.Targets)
                    {
                        for (int index = 0; index < bodies.Length; ++index)
                        {
                            var body = world.Bodies[bodies[index]];
                            var target = body.Entity;
                            if (target == actor || (enemy && !SystemAPI.HasComponent<PartyMember>(target)) ||
                                !SystemAPI.HasBuffer<HitVolume>(target) ||
                                SystemAPI.GetComponent<Health>(target).Value <= 0) continue;
                            ref var defense = ref SystemAPI.GetComponent<CombatKitRef>(target).Value.Value;
                            if (!CombatTrace.SelectGuard(SystemAPI.HasComponent<EnemyTag>(target),
                                    SystemAPI.HasComponent<BotTag>(target), SystemAPI.GetComponent<GuardState>(target),
                                    histories[target], now, seen,
                                    defense.GuardDelay, out var guard)) continue;
                            bool touched = false;
                            foreach (var old in contacts)
                                if (old.Hit.Target == target) { touched = true; break; }
                            if (touched) continue;
                            bool low = CombatTrace.Crouched(SystemAPI.HasComponent<MoveState>(target) &&
                                SystemAPI.GetComponent<MoveState>(target).Crouched, histories[target], now, seen);
                            var hit = new HitCandidate { Target = target, BodyTick = seen, Tick = now, Start = a, End = b,
                                Radius = step.Radius, Defender = body.WorldFromBody.pos + math.up() * (low ? defense.LowEye : defense.Eye),
                                Payload = new DamagePayload { Power = step.Power } };
                            if (!CombatTrace.Covered(ref defense, hit, guard, out bool parry, out float fraction) ||
                                fraction >= nearest) continue;
                            // A blade behind a wounded arm cannot retroactively guard it.
                            if (fraction > 0 && CombatTrace.Touch(body.WorldFromBody, SystemAPI.GetBuffer<HitVolume>(target),
                                    a, math.lerp(a,b,math.max(0, fraction - 1e-5f)), step.Radius, out _, out _, out _,
                                    low ? defense.LowEye : 0f)) continue;
                            hit.Point = math.lerp(a,b,fraction);
                            hit.Payload.Contact = guard.Shield ? GuardContact.Shield : guard.Bow ? GuardContact.Bow :
                                parry ? GuardContact.Parry : GuardContact.Blade;
                            nearest = fraction;
                            block = hit;
                        }
                        if (block.Target != Entity.Null) b = block.Point;
                    }
                    for (int index = 0; index < bodies.Length; ++index)
                    {
                        var body = world.Bodies[bodies[index]];
                        var target = body.Entity;
                        if (target == actor || target == block.Target || (enemy && !SystemAPI.HasComponent<PartyMember>(target)) ||
                            !SystemAPI.HasBuffer<HitVolume>(target) ||
                            SystemAPI.GetComponent<Health>(target).Value <= 0) continue;
                        int slot = 0;
                        while (slot < contacts.Length && contacts[slot].Hit.Target != target) slot++;
                        if (slot == contacts.Length && contacts.Length >= step.Targets) continue;
                        if (slot < contacts.Length && contacts[slot].Sent) continue;
                        ref var defense = ref SystemAPI.GetComponent<CombatKitRef>(target).Value.Value;
                        bool low = CombatTrace.Crouched(SystemAPI.HasComponent<MoveState>(target) &&
                            SystemAPI.GetComponent<MoveState>(target).Crouched, histories[target], now, seen);
                        if (!CombatTrace.Touch(body.WorldFromBody, SystemAPI.GetBuffer<HitVolume>(target),
                            a, b, step.Radius, out var zone, out var point, out var depth, low ? defense.LowEye : 0f)) continue;
                        if (slot == contacts.Length)
                            contacts.Add(new MeleeContact { Depth = -1, Close = math.min(step.Path.Length - 1, j + step.Window) });
                        ref var pending = ref contacts.ElementAt(slot);
                        if (!CombatTrace.Better(depth, zone, pending.Depth, pending.Hit.Zone)) continue;
                        pending.Depth = depth;
                        float zoneScale = CombatTrace.ZoneScale(ref k, a, tip, point);
                        pending.Hit = new HitCandidate { Target = target, BodyTick = seen, Tick = now, Zone = zone,
                            Start = a, End = b, Point = point, Radius = step.Radius,
                            Defender = body.WorldFromBody.pos + math.up() * (low ? defense.LowEye : defense.Eye),
                            Payload = new DamagePayload { Contact = GuardContact.Flesh, Power = step.Power, Slow = k.SwordSlow, SlowTicks = k.SwordSlowTicks,
                                BypassArmor = k.BypassArmor, DotKind = k.DotKind, DotTicks = k.DotTicks, DotDamage = k.DotDamage,
                                Damage = CombatMath.Swing(k.SwordDamage, step.PatternScale, step.ComboScale, zoneScale,
                                    stats.Flat, stats.Melee, k.Location[(int)zone]) } };
                    }
                    bool intercepted = block.Target != Entity.Null && contacts.Length < step.Targets;
                    for (int n = 0; n < contacts.Length; n++)
                    {
                        ref var pending = ref contacts.ElementAt(n);
                        if (pending.Sent || (!intercepted && !wall && j < pending.Close)) continue;
                        pending.Sent = true;
                        pending.Hit.Tick = now;
                        queue.Add(pending.Hit);
                    }
                    if (intercepted)
                    {
                        queue.Add(block);
                        contacts.Add(new MeleeContact { Hit = block, Sent = true });
                        break;
                    }
                    if (!wall) continue;
                    // A descending slash can clip the rack or paving at the side of
                    // a low cask. Only assist the first solid under the reticle,
                    // within this weapon's reach. Never trace through another prop.
                    if (delayed && pitch > 0 && contacts.IsEmpty && !SystemAPI.HasBuffer<PropHit>(obstacle))
                    {
                        float3 aimed = eye + math.forward(aim) * step.PropReach;
                        if (CombatTrace.ClipWall(world, eye, ref aimed, .025f, out var direct) &&
                            SystemAPI.HasComponent<FloorProp>(direct) && SystemAPI.HasBuffer<PropHit>(direct) &&
                            !SystemAPI.GetComponent<FloorProp>(direct).Pottery)
                        {
                            obstacle = direct;
                            b = aimed;
                        }
                    }
                    if (server && SystemAPI.HasBuffer<PropHit>(obstacle))
                        SystemAPI.GetBuffer<PropHit>(obstacle).Add(new PropHit
                            { Amount = (k.SwordDamage * step.PatternScale * step.ComboScale + stats.Flat)*stats.Melee });
                    if (enemy)
                    {
                        ref var stopped = ref SystemAPI.GetComponentRW<AttackChoice>(actor).ValueRW;
                        stopped.Recoil = now;
                        stopped.Active = age-step.Windup;
                        stopped.Recovery = step.Recoil;
                    }
                    else SystemAPI.GetBuffer<StrikeStop>(actor).Add(new StrikeStop { Tick = now });
                    if (CombatClock.Fresh(time, server))
                    {
                        SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW.WallHits++;
                        SystemAPI.GetBuffer<CueEvent>(actor).Add(CombatClock.Cue(CueKind.Metal, now,
                            SystemAPI.GetComponent<PlayerIdentity>(actor).Value, b));
                    }
                    break;
                }
            }
            bodies.Dispose();
        }
    }
}
