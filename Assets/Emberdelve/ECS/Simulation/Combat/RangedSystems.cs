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
    [UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(GuardSystem))]
    [BurstCompile]
    public partial struct ReloadSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            foreach (var (ammo, draw, kit, weapon, requests, cues, entity) in SystemAPI.Query<RefRW<AmmoState>, RefRO<DrawState>,
                         RefRO<CombatKitRef>, RefRO<WeaponState>, DynamicBuffer<ActionIntent>, DynamicBuffer<CueEvent>>()
                         .WithAll<Simulate>().WithEntityAccess())
            {
                ref var a = ref ammo.ValueRW;
                ref var k = ref kit.ValueRO.Value.Value;
                if (weapon.ValueRO.Weapon != k.Bow || requests.IsEmpty || requests[0].Block)
                {
                    a.ReloadEnd = default;
                    continue;
                }
                if (a.ReloadEnd.IsValid)
                {
                    if (CombatClock.Waiting(time.ServerTick, a.ReloadEnd)) continue;
                    int count = math.min(a.Reserve, k.Magazine - a.Loaded);
                    if (state.WorldUnmanaged.IsServer() && SystemAPI.HasComponent<EntryLoadout>(entity))
                    {
                        var entry = SystemAPI.GetComponent<EntryLoadout>(entity);
                        if (entry.PreparedAmmo)
                        {
                            var items = SystemAPI.GetBufferLookup<InventoryItem>(true)[entity];
                            count = entry.ReserveAmmo(items, SystemAPI.GetBuffer<UseDebit>(entity), count);
                        }
                    }
                    a.Loaded += count;
                    a.Reserve -= count;
                    a.ReloadEnd = default;
                }
                if (!requests[0].Reload || draw.ValueRO.Start.IsValid || a.Loaded >= k.Magazine || a.Reserve <= 0) continue;
                a.ReloadTicks = k.ReloadTicks(SystemAPI.GetComponent<StatBlock>(entity));
                a.ReloadEnd = CombatClock.After(time.ServerTick, a.ReloadTicks);
                if (CombatClock.Fresh(time, state.WorldUnmanaged.IsServer()))
                    cues.Add(CombatClock.Cue(CueKind.Reload, time.ServerTick, SystemAPI.GetComponent<PlayerIdentity>(entity).Value,
                        SystemAPI.GetComponent<LocalTransform>(entity).Position));
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(SkillEffectSystem))]
    [BurstCompile]
    public partial struct RangedActionSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            var tick = time.ServerTick;
            foreach (var (ammo, draw, kit, weapon, requests, fire, actor) in SystemAPI.Query<RefRW<AmmoState>, RefRW<DrawState>,
                         RefRO<CombatKitRef>, RefRO<WeaponState>, DynamicBuffer<ActionIntent>, DynamicBuffer<FireRequest>>()
                         .WithAll<Simulate>().WithEntityAccess())
            {
                ref var d = ref draw.ValueRW;
                ref var k = ref kit.ValueRO.Value.Value;
                ref var a = ref ammo.ValueRW;
                if (weapon.ValueRO.Weapon != k.Bow || requests.IsEmpty || requests[0].Block ||
                    requests[0].CancelDraw || a.ReloadEnd.IsValid || (k.Magazine > 0 && a.Loaded <= 0))
                {
                    d = new DrawState { Ready = d.Ready };
                    fire.Clear();
                    continue;
                }
                var cmd = requests[0];
                if (CombatClock.Waiting(tick, d.Ready))
                {
                    d.Pending = cmd.Held && (cmd.Press || d.Pending);
                    fire.Clear();
                    continue;
                }
                if (cmd.NockSkill > 0)
                {
                    if (d.PreparedSkill != cmd.NockSkill)
                        d = new DrawState { PreparedSkill = cmd.NockSkill, Start = tick, Ready = d.Ready,
                            DrawTicks = k.DrawTicks(SystemAPI.GetComponent<StatBlock>(actor)) };
                    d.ReleaseQueued |= cmd.Press;
                    d.Charge = math.saturate(tick.TicksSince(d.Start) / (float)math.max(1, d.DrawTicks));
                    continue;
                }
                if (d.PreparedSkill != 0)
                {
                    // A missing intent must not turn a skill into an ordinary mouse-up shot.
                    if (fire.IsEmpty) continue;
                    d = new DrawState { Ready = d.Ready };
                }
                if (fire.IsEmpty)
                {
                    // Within one input tick mouse-up can end the old draw and mouse-down
                    // can start the next. The up edge must never release the new draw.
                    bool drawing = d.Start.IsValid;
                    bool repressed = cmd.Release && cmd.Press && cmd.Held;
                    bool begin = cmd.Press || (d.Pending && cmd.Held);
                    d.Pending = false;
                    if (drawing && !cmd.Held && !cmd.Release)
                    {
                        // Losing input focus or a bot losing its target is not a shot.
                        d.Start = default;
                        d.Charge = 0;
                        continue;
                    }
                    if (!drawing)
                    {
                        if (!begin) continue;
                        d.Start = tick;
                        d.DrawTicks = k.DrawTicks(SystemAPI.GetComponent<StatBlock>(actor));
                    }
                    d.Charge = math.saturate(tick.TicksSince(d.Start) / (float)math.max(d.DrawTicks > 0 ? d.DrawTicks : k.Draw, 1));
                    if (!cmd.Release || (!drawing && repressed)) continue;
                    d.Start = default;
                    d.Pending = repressed;
                    if (d.Charge < k.MinCharge) { d.Charge = 0; continue; }
                    fire.Add(new FireRequest { Charge = d.Charge, Shot = new AbilitySpec
                        { Count = 1, Targets = 1, Speed = 1, Gravity = 1, Damage = 1 } });
                }
                else d.Pending = false;
                int count = fire[0].Shot.Count;
                if (k.Magazine > 0)
                {
                    if (a.Loaded < count) { fire.Clear(); continue; }
                    a.Loaded -= count;
                }
                d.Ready = CombatClock.After(tick, k.FireDelay);
                d.Charge = 0;
                if (CombatClock.Fresh(time, state.WorldUnmanaged.IsServer()))
                    SystemAPI.GetBuffer<CueEvent>(actor).Add(CombatClock.Cue(CueKind.Bow, tick,
                        SystemAPI.GetComponent<PlayerIdentity>(actor).Value, SystemAPI.GetComponent<LocalTransform>(actor).Position));
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(ContactStage))]
    [BurstCompile]
    public partial struct ProjectileSpawnSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            foreach (var (requests, missiles, origin, aim, kit, stats, actor) in SystemAPI.Query<DynamicBuffer<FireRequest>,
                         DynamicBuffer<ProjectileState>, RefRO<LocalTransform>, RefRO<LookAngles>, RefRO<CombatKitRef>, RefRO<StatBlock>>()
                         .WithAll<Simulate>().WithEntityAccess())
            {
                if (requests.IsEmpty) continue;
                ref var k = ref kit.ValueRO.Value.Value;
                float3 eye = origin.ValueRO.Position + math.up() * (SystemAPI.GetComponent<MoveState>(actor).Crouched ? k.LowEye : k.Eye);
                var request = requests[0];
                var spec = request.Shot;
                uint recovered = 0;
                if (state.WorldUnmanaged.IsServer() && k.Magazine > 0 && !SystemAPI.HasComponent<BotTag>(actor) &&
                    !SystemAPI.HasComponent<EnemyTag>(actor) && SystemAPI.TryGetSingleton<ItemRecipes>(out var recipes))
                    recovered = k.VisualPreset == SliceLoadout.Warrior ? recipes.Book.Value.Bolt : recipes.Book.Value.Arrow;
                requests.Clear();
                // This is predicted ghost state, so restore the entries on resimulation. Only publish once.
                for (int i = 0; i < spec.Count; ++i)
                {
                    float yaw = spec.Count == 1 ? 0 : (i / (float)(spec.Count - 1) - .5f) * spec.Spread;
                    var direction = math.forward(CombatClock.Rotation(aim.ValueRO.Degrees + new float2(yaw, 0)));
                    float power = (k.ArrowDamage + stats.ValueRO.ArrowFlat) * math.lerp(k.WeakShot, 1, request.Charge);
                    missiles.Add(new ProjectileState { Weapon = k.Bow, Recovered = recovered, Born = time.ServerTick, Lane = i, Origin = eye, Position = eye,
                        Velocity = direction * (k.Speed * spec.Speed), Gravity = k.Gravity * spec.Gravity,
                        Power = power * stats.ValueRO.Ranged * spec.Damage, Remaining = spec.Targets });
                }
                if (CombatClock.Fresh(time, state.WorldUnmanaged.IsServer()))
                    SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW.Arrows += spec.Count;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(ContactStage)), UpdateAfter(typeof(ProjectileSpawnSystem))]
    [BurstCompile]
    public partial struct ProjectileMoveSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SliceRoom>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }

        public static float Scale(ref CombatProfile kit, float age)
        {
            if (kit.Falloff.Length == 0) return 1f;
            float2 previous = kit.Falloff[0];
            for (int i = 1; i < kit.Falloff.Length; ++i)
            {
                float2 next = kit.Falloff[i];
                if (age <= next.x) return math.lerp(previous.y, next.y, math.saturate((age - previous.x)/(next.x - previous.x)));
                previous = next;
            }
            return previous.y;
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            bool server = state.WorldUnmanaged.IsServer();
            var now = time.ServerTick;
            var physics = SystemAPI.GetSingleton<PhysicsWorldSingleton>().PhysicsWorld;
            bool saved = SystemAPI.TryGetSingleton<PhysicsWorldHistorySingleton>(out var history);
            var bodies = new NativeList<int>(Allocator.Temp);
            var histories = SystemAPI.GetBufferLookup<GuardHistory>(true);
            foreach (var (missiles, prior, kit, queue, actor) in SystemAPI.Query<DynamicBuffer<ProjectileState>, DynamicBuffer<ProjectileHit>,
                         RefRO<CombatKitRef>, DynamicBuffer<HitCandidate>>().WithAll<Simulate>().WithEntityAccess())
            {
                if (missiles.IsEmpty) continue;
                bool monster = SystemAPI.HasComponent<EnemyTag>(actor);
                if (monster && !server) continue;
                bool delayed = server && !SystemAPI.HasComponent<BotTag>(actor) && !monster;
                var stats = monster && SystemAPI.HasComponent<EnemyBrain>(actor) ?
                    SystemAPI.GetComponent<EnemyBrain>(actor).Stats : default;
                var world = CombatTrace.Snapshot(now, delayed ? SystemAPI.GetComponent<CommandDataInterpolationDelay>(actor).Delay + 1u : 0,
                    saved, history, ref physics, out var seen);
                for (int i = 0; i < missiles.Length; ++i)
                {
                    var arrow = missiles[i];
                    int age = now.TicksSince(arrow.Born);
                    if (age < 0 || arrow.Remaining <= 0) continue;
                    var profile = kit.ValueRO.Value;
                    if (arrow.Weapon != 0 && profile.Value.Bow != arrow.Weapon && SystemAPI.HasBuffer<EquippableKit>(actor) &&
                        EquippableKit.TryFind(SystemAPI.GetBufferLookup<EquippableKit>(true)[actor], arrow.Weapon, out var launched))
                        profile = launched.Value;
                    ref var k = ref profile.Value;
                    float3 a = arrow.Position, v = arrow.Velocity;
                    var flight = new Ballistics.BallisticState(a.x, a.y, a.z, v.x, v.y, v.z);
                    var next = Ballistics.ProjectileBallistics.Advance(in flight, arrow.Gravity, 1f / SliceRoom.Hz);
                    float3 b = new float3(next.PX, next.PY, next.PZ);
                    bool wall = CombatTrace.ClipWall(world, a, ref b, k.Radius,out var obstacle);
                    arrow.Position = b;
                    arrow.Velocity = new float3(next.VX, next.VY, next.VZ);
                    arrow.Range += math.distance(a,b);
                    Entity direct = Entity.Null;
                    CombatTrace.Bodies(world, a, b, k.Radius, ref bodies);
                    for (int j = 0; j < bodies.Length && arrow.Remaining > 0; ++j)
                    {
                        var body = world.Bodies[bodies[j]];
                        var target = body.Entity;
                        if (target == actor || (monster && SystemAPI.HasComponent<EnemyTag>(target)) || !SystemAPI.HasBuffer<HitVolume>(target) ||
                            SystemAPI.GetComponent<Health>(target).Value <= 0) continue;
                        bool repeat = false;
                        foreach (var h in prior) if (h.Target == target && h.Born == arrow.Born && h.Lane == arrow.Lane) repeat = true;
                        if (repeat) continue;
                        ref var defense = ref SystemAPI.GetComponent<CombatKitRef>(target).Value.Value;
                        bool low = CombatTrace.Crouched(SystemAPI.HasComponent<MoveState>(target) &&
                            SystemAPI.GetComponent<MoveState>(target).Crouched, histories[target], now, seen);
                        if (!CombatTrace.Touch(body.WorldFromBody, SystemAPI.GetBuffer<HitVolume>(target),
                            a, b, k.Radius, out var zone, out var point, out _, low ? defense.LowEye : 0f)) continue;
                        prior.Add(new ProjectileHit { Born = arrow.Born, Lane = arrow.Lane, Target = target });
                        arrow.Remaining--;
                        direct = target;
                        if (!CombatClock.Fresh(time, server)) continue;
                        queue.Add(new HitCandidate { Target = target, Tick = now, BodyTick = seen, Zone = zone, Arrow = i,
                            Start = a - math.normalizesafe(v) * math.min(1, arrow.Range - math.distance(a,b)),
                            End = b, Point = point, Radius = k.Radius, Defender = body.WorldFromBody.pos + math.up() * (low ? defense.LowEye : defense.Eye),
                            Payload = new DamagePayload { Ranged = true, Power = k.BowPower, Slow = k.BowSlow, SlowTicks = k.BowSlowTicks,
                                Damage = arrow.Power * k.Location[(int)zone], BypassArmor = monster && k.ProjectileBypassArmor,
                            Falloff = Scale(ref k, (age + 1f) / SliceRoom.Hz) } });
                    }
                    if (wall && server && arrow.Remaining > 0 && SystemAPI.HasBuffer<PropHit>(obstacle))
                        SystemAPI.GetBuffer<PropHit>(obstacle).Add(new PropHit { Amount = arrow.Power });
                    if (wall || arrow.Range >= k.Range || age + 1 >= k.Lifetime) arrow.Remaining = 0;
                    if (stats.Splash > 0 && arrow.Remaining == 0)
                    {
                        var attack = SystemAPI.GetComponent<AttackChoice>(actor);
                        attack.Burst = now;
                        attack.Contact = b;
                        attack.OnBody = direct != Entity.Null;
                        SystemAPI.SetComponent(actor,attack);
                        // Never apply both direct and area damage to the same body.
                        foreach (var (pose,life,victim) in SystemAPI.Query<RefRO<LocalTransform>,RefRO<Health>>()
                            .WithAll<PartyMember>().WithEntityAccess())
                        {
                            if (victim == direct || life.ValueRO.Value <= 0) continue;
                            float3 center = pose.ValueRO.Position+math.up();
                            float3 end = center;
                            if (math.distancesq(center,b) > stats.Splash*stats.Splash ||
                                CombatTrace.ClipWall(world,b,ref end,.01f,out _)) continue;
                            queue.Add(new HitCandidate { Target = victim, Tick = now, BodyTick = now,
                                Zone = Core.HitLocation.Body, Arrow = i, Start = b, End = center, Point = center,
                                Radius = k.Radius, Defender = pose.ValueRO.Position+math.up()*SystemAPI.GetComponent<CombatKitRef>(victim).Value.Value.Eye,
                                Payload = new DamagePayload { Ranged = true, Power = k.BowPower,
                                    Damage = stats.SplashDamage, BypassArmor = k.ProjectileBypassArmor } });
                        }
                    }
                    missiles.ElementAt(i) = arrow;
                }
            }
            bodies.Dispose();
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(ContactStage)), UpdateAfter(typeof(HitResolveSystem))]
    [BurstCompile]
    public partial struct ProjectileEndSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            bool server = state.WorldUnmanaged.IsServer();
            // Only the server records recoverable rounds. The item stage creates the pickup.
            foreach (var (arrows, hits) in SystemAPI.Query<DynamicBuffer<ProjectileState>, DynamicBuffer<ProjectileHit>>().WithAll<Simulate>())
            for (int i = arrows.Length - 1; i >= 0; --i)
            {
                var shot = arrows[i];
                if (shot.Remaining > 0) continue;
                if (server && shot.Recovered != 0 && SystemAPI.TryGetSingleton<ItemRecipes>(out var recipes) &&
                    SystemAPI.TryGetSingletonBuffer<RecoveredRound>(out var drops))
                    Recover(ref recipes.Book.Value, SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld, drops, shot);
                for (int j = hits.Length - 1; j >= 0; --j)
                    if (hits[j].Born == shot.Born && hits[j].Lane == shot.Lane) hits.RemoveAtSwapBack(j);
                arrows.RemoveAtSwapBack(i);
            }
        }

        // Match the classic pickup on the supporting surface. Use the same grant,
        // identity, visibility and access checks as any other loose item.
        private static void Recover(ref ItemBook book, CollisionWorld world, DynamicBuffer<RecoveredRound> drops, in ProjectileState shot)
        {
            var stack = book.Lookup(shot.Recovered).Stack;
            if (stack.Item == 0 || !math.all(math.isfinite(shot.Position))) return;
            float3 point = shot.Position - math.normalizesafe(shot.Velocity) * .06f;
            if (!world.CastRay(new RaycastInput
            {
                Start = point + math.up() * .15f, End = point - math.up() * 100f,
                Filter = new CollisionFilter { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)CollisionLayers.World }
            }, out var hit) || hit.SurfaceNormal.y < .45f) return;
            stack.Count = 1;
            drops.Add(new RecoveredRound { Stack = stack, Position = hit.Position + math.up() * .24f });
        }
    }
}
