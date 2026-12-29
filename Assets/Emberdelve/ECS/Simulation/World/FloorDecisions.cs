using Unity.Burst;
using Emberdelve.Components;
using Emberdelve.Rules;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace Emberdelve.Simulation.World
{
    internal static class Sight
    {
        public static CollisionFilter Level => new CollisionFilter
        { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)CollisionLayers.World };

        public static bool Clear(CollisionWorld world, float3 from, float3 to)
        {
            return !world.CastRay(new RaycastInput { Start = from+math.up()*1.25f, End = to+math.up()*1.25f,
                Filter = Level });
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(CommandStage),OrderFirst = true),UpdateBefore(typeof(BrainSystem))]
    [BurstCompile]
    public partial struct PerceptionSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NavGrid>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
            uint step = SystemAPI.GetSingleton<NetworkTime>().ServerTick.TickIndexForValidTick;
            foreach (var (target,pose,hp,floor,actor) in SystemAPI.Query<RefRW<AggroTarget>,RefRO<LocalTransform>,
                RefRO<Health>,RefRO<FloorResident>>().WithEntityAccess())
            {
                ref var focus = ref target.ValueRW;
                ref var brain = ref SystemAPI.GetComponentRW<EnemyBrain>(actor).ValueRW;
                var stats = brain.Stats;
                if (focus.Actor != Entity.Null && (!SystemAPI.HasComponent<Health>(focus.Actor) ||
                    SystemAPI.GetComponent<Health>(focus.Actor).Value <= 0)) focus = default;
                if (hp.ValueRO.Value <= 0) { focus = default; continue; }
                if (focus.Memory > 0 && --focus.Memory == 0) focus = default;
                if ((step+(uint)actor.Index)%6 != 0) continue;
                focus.Visible = false;
                if (brain.Heard != Entity.Null && (!SystemAPI.HasComponent<Health>(brain.Heard) ||
                    SystemAPI.GetComponent<Health>(brain.Heard).Value <= 0 ||
                    math.distance(SystemAPI.GetComponent<LocalTransform>(brain.Heard).Position.xz,pose.ValueRO.Position.xz) > stats.Hearing))
                    brain.Heard = Entity.Null;
                float best = float.MaxValue;
                foreach (var (candidate,other,life,motion,entity) in SystemAPI.Query<RefRO<LocalTransform>,
                    RefRO<FloorResident>,RefRO<Health>,RefRO<MoveState>>().WithAll<PartyMember>().WithEntityAccess())
                {
                    if (other.ValueRO.Floor != floor.ValueRO.Floor || life.ValueRO.Value <= 0) continue;
                    float3 delta = candidate.ValueRO.Position-pose.ValueRO.Position;
                    float distance = math.length(delta.xz);
                    if (distance >= best) continue;
                    // One last-known point per entry. Hearing cannot follow a player through a closed door.
                    bool heard = distance <= stats.Hearing && entity != brain.Heard;
                    bool seen = distance <= stats.Sight && (distance <= 3.5f ||
                        math.dot(math.normalizesafe(delta.xz),math.forward(pose.ValueRO.Rotation).xz) >= stats.Cone);
                    seen = seen && Sight.Clear(world,pose.ValueRO.Position,candidate.ValueRO.Position);
                    if (!seen && (!heard || focus.Visible || (focus.Actor != Entity.Null && focus.Actor != entity))) continue;
                    if (distance <= stats.Hearing) brain.Heard = entity;
                    best = distance;
                    focus = new AggroTarget { Actor = entity, Position = candidate.ValueRO.Position, Memory = stats.Memory, Visible = seen };
                }
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(CommandStage),OrderFirst = true),UpdateBefore(typeof(PathfindSystem))]
    [BurstCompile]
    public partial struct BrainSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (SystemAPI.TryGetSingleton<SliceRoom>(out var arena) && arena.FreezeEnemies) return;
#endif
            var grid = SystemAPI.GetSingleton<NavGrid>();
            foreach (var (brain,focus,request,pose,attack,hp) in SystemAPI.Query<RefRW<EnemyBrain>,RefRO<AggroTarget>,
                RefRW<PathRequest>,RefRO<LocalTransform>,RefRW<AttackChoice>,RefRO<Health>>())
            {
                ref var mind = ref brain.ValueRW;
                ref var action = ref attack.ValueRW;
                var stats = mind.Stats;
                bool hunting = focus.ValueRO.Actor != Entity.Null;
                var position = pose.ValueRO.Position;
                action.Alarmed = false;
                if (hp.ValueRO.Value <= 0) continue;
                if (action.Dormant)
                {
                    if (!hunting && !hp.ValueRO.Hurt.IsValid) continue;
                    action.Dormant = false;
                    action.Wake = 1;
                }
                if (action.Wake > 0)
                {
                    if (action.Wake < stats.Wake) { ++action.Wake; continue; }
                    action.Wake = 0;
                }

                int goal = mind.Returning ? mind.Home : mind.Patrol;
                if (!hunting)
                {
                    mind.Retreating = mind.Cornered = mind.Approaching = false;
                    mind.Pending = mind.TravelBands = mind.RetreatTicks = 0;
                    mind.RingIn = 0;
                    if (mind.Patrol != mind.Home && math.distancesq(position.xz,grid.Center(goal).xz) < .16f)
                    {
                        mind.Returning = !mind.Returning;
                        goal = mind.Returning ? mind.Home : mind.Patrol;
                    }
                    request.ValueRW.Goal = goal;
                    continue;
                }
                var threat = focus.ValueRO.Position;
                float distance = math.distance(position.xz,threat.xz);
                if (stats.Alarm > 0)
                {
                    action.Alarmed = true;
                    if (--mind.RingIn <= 0)
                    {
                        mind.RingIn = stats.Alarm;
                        int room = grid.Room(grid.Index(position));
                        foreach (var (ally,other,attention) in SystemAPI.Query<RefRO<EnemyBrain>,RefRO<LocalTransform>,RefRW<AggroTarget>>())
                        {
                            if (ally.ValueRO.Stats.Alarm > 0 || grid.Room(grid.Index(other.ValueRO.Position)) != room ||
                                attention.ValueRO.Actor != Entity.Null) continue;
                            attention.ValueRW = focus.ValueRO;
                            attention.ValueRW.Memory = ally.ValueRO.Stats.Memory;
                            attention.ValueRW.Visible = false;
                        }
                    }
                    int away = distance < stats.Flee ? FloorNavigation.Retreat(grid,position,threat) : -1;
                    mind.Retreating = away >= 0;
                    request.ValueRW.Goal = away >= 0 ? away : grid.Index(position);
                    continue;
                }
                if (stats.Ranged)
                {
                    if (distance >= stats.Flee) mind.Cornered = false;
                    mind.Approaching = !focus.ValueRO.Visible || distance > stats.Reach-(mind.Approaching ? 1.5f : 0);
                    if (!focus.ValueRO.Visible || distance >= stats.Hold || action.Windup > 0) mind.Retreating = false;
                    else if (!mind.Retreating && !mind.Cornered && distance < stats.Flee)
                    {
                        mind.Retreating = true;
                        mind.RetreatTicks = 8*SliceRoom.Hz;
                        mind.FleeLow = distance;
                        mind.Stalled = 0;
                    }
                    if (mind.Retreating)
                    {
                        int away = FloorNavigation.Retreat(grid,position,threat);
                        if (distance > mind.FleeLow+.3f) { mind.FleeLow = distance; mind.Stalled = 0; }
                        mind.FleeLow = math.min(mind.FleeLow,distance);
                        float speed = distance < stats.Flee ? stats.Chase : math.max(stats.Patrol,stats.Chase*.6f);
                        float stallLimit = (.8f+.6f/math.max(.1f,speed))*SliceRoom.Hz;
                        if (away >= 0 && ++mind.Stalled <= stallLimit && --mind.RetreatTicks > 0)
                        {
                            request.ValueRW.Goal = away;
                            continue;
                        }
                        mind.Retreating = false;
                        mind.Cornered = true;
                    }
                }
                request.ValueRW.Goal = FloorNavigation.Nearest(grid,threat);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(StrikeStage))]
    [BurstCompile]
    public partial struct AttackChoiceSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NavGrid>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }
        // Pattern order is the order in WeaponData. Roll on entry into a travel
        // band, then keep the choice until the windup or until the route closes.
        private static bool CanTravel(CollisionWorld world, float3 from, float3 direction, float distance, ref SwingStep step)
        {
            float length = step.PassThrough ? step.TravelLength :
                math.min(step.TravelLength,math.max(0,distance-step.TravelStop));
            if (length <= .05f) return true;
            if (world.SphereCast(from+math.up()*.9f,.3f,direction,length+.3f,Sight.Level)) return false;
            float3 land = from+direction*length+math.up()*1.2f;
            return world.CastRay(new RaycastInput { Start = land, End = land-math.up()*2, Filter = Sight.Level },
                out var floor) && math.abs(floor.Position.y-from.y) < .35f;
        }

        private static int Pick(ref EnemyBrain mind, uint key, int mask)
        {
            int rank = (int)(math.hash(new uint2(key,++mind.Decisions)) % (uint)math.countbits(mask));
            while (rank-- > 0) mask &= mask-1;
            return math.tzcnt(mask);
        }

        private static int Choose(ref EnemyBrain mind, ref CombatProfile kit, uint key, CollisionWorld world,
            float3 from, float3 direction, float distance)
        {
            int candidates = 0, travel = 0;
            for (int i = 0; i < kit.ComboLength; ++i)
            {
                ref var step = ref kit.Steps[i];
                if (distance > step.StartBand.y || distance < step.StartBand.x) continue;
                if (step.Travel.Length > 0)
                {
                    if (!CanTravel(world,from,direction,distance,ref step)) continue;
                    travel |= 1 << i;
                }
                candidates |= 1 << i;
            }
            int entered = travel & ~mind.TravelBands;
            mind.TravelBands = travel;
            int pinned = mind.Pending-1;
            if (pinned >= 0 && (candidates & (1 << pinned)) != 0) return pinned;
            if (pinned >= 0 && kit.Steps[pinned].Travel.Length == 0 && distance > kit.Steps[pinned].StartBand.y) return -1;
            mind.Pending = 0;
            if (entered != 0)
            {
                int variant = Pick(ref mind,key,travel);
                uint chance = variant+1 == mind.LastTravel ? 30u : 60u;
                if (math.hash(new uint2(key,++mind.Decisions))%100 < chance)
                {
                    mind.Pending = mind.LastTravel = variant+1;
                    return variant;
                }
            }
            if (distance > mind.Stats.Reach) return -1;
            // At point blank even a long axe must be able to swing. Its
            // forward motion will be capped by the authored stopping distance.
            if (candidates == 0)
                for (int i = 0; i < kit.ComboLength; ++i)
                    if (distance < kit.Steps[i].StartBand.x && !kit.Steps[i].PassThrough) candidates |= 1 << i;
            return candidates == 0 ? -1 : Pick(ref mind,key,candidates);
        }

        private static float Headroom(CollisionWorld world,float3 from,float eye)
        {
            return world.CastRay(new RaycastInput { Start = from, End = from+math.up()*30, Filter = Sight.Level },
                out var hit) ? hit.Position.y-eye : 30;
        }

        private static void Cancel(ref AttackChoice attack)
        {
            attack.Swing = attack.Recoil = default;
            attack.Victim = Entity.Null;
            attack.Windup = 0;
            attack.Committed = false;
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (SystemAPI.TryGetSingleton<SliceRoom>(out var arena) && arena.FreezeEnemies) return;
#endif
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
            SystemAPI.TryGetSingleton<RaidSeed>(out var seed);
            foreach (var (attack,pose,hp,focus,kit,reaction,brain,actor) in SystemAPI.Query<RefRW<AttackChoice>,
                RefRO<LocalTransform>,RefRO<Health>,RefRO<AggroTarget>,RefRO<CombatKitRef>,
                RefRO<HitReaction>,RefRW<EnemyBrain>>().WithEntityAccess())
            {
                ref var action = ref attack.ValueRW;
                ref var mind = ref brain.ValueRW;
                var stats = mind.Stats;
                if (action.Dormant || action.Wake > 0 || stats.Alarm > 0) continue;
                if (action.Cooldown > 0) --action.Cooldown;
                if (hp.ValueRO.Value <= 0 || reaction.ValueRO.Kind >= 2)
                {
                    Cancel(ref action);
                    continue;
                }
                ref var profile = ref kit.ValueRO.Value.Value;
                if (action.Swing.IsValid && !stats.Ranged && SystemAPI.HasComponent<LocalTransform>(action.Victim))
                {
                    var toVictim = SystemAPI.GetComponent<LocalTransform>(action.Victim).Position-pose.ValueRO.Position;
                    action.AimDistance = math.max(0,math.dot(toVictim,action.Direction));
                }
                if (action.Windup == 0 && action.Swing.IsValid)
                {
                    if (action.InSwing(now)) continue;
                    if (action.Committed && !action.Recoil.IsValid)
                    {
                        int follow = profile.Steps[action.Variant].FollowUp;
                        if ((uint)follow < (uint)profile.ComboLength)
                        {
                            mind.Pending = follow+1;
                            action.Cooldown = 0;
                        }
                    }
                    Cancel(ref action);
                }
                bool charging = action.Windup > 0;
                if (!charging && (action.Cooldown > 0 || mind.Retreating)) continue;
                var victim = focus.ValueRO.Actor;
                if (!focus.ValueRO.Visible || (charging && action.Victim != victim) ||
                    !SystemAPI.HasComponent<Health>(victim) || SystemAPI.GetComponent<Health>(victim).Value <= 0)
                {
                    if (charging) Cancel(ref action);
                    continue;
                }
                float3 from = pose.ValueRO.Position, to = SystemAPI.GetComponent<LocalTransform>(victim).Position;
                float3 delta = to-from;
                float distance = math.length(delta.xz);
                float3 direction = math.normalizesafe(new float3(delta.x,0,delta.z),math.forward(pose.ValueRO.Rotation));
                float center = SystemAPI.GetComponent<MoveState>(victim).Crouched ? .6f : .95f;
                float reach = stats.Reach;
                if (charging) reach = stats.Ranged ? 1.25f*reach : 1.35f*profile.Steps[action.Variant].StartBand.y;
                if (((charging || stats.Ranged) && distance > reach) ||
                    (!stats.Ranged && math.abs(delta.y+center-1.15f) > 1.1f) ||
                    (stats.Ranged && math.dot(direction,math.forward(pose.ValueRO.Rotation)) < stats.Arc) ||
                    !Sight.Clear(world,from,to))
                {
                    if (charging) Cancel(ref action);
                    continue;
                }
                if (!charging)
                {
                    if (stats.Kind == CryptPostPlan.Kind.Widow || stats.Kind == CryptPostPlan.Kind.Axeman)
                    {
                        // Give the backstep a bounded window, including after a widow spin.
                        // A corner must never prevent an enemy from fighting back.
                        var guard = SystemAPI.HasComponent<GuardState>(victim)
                            ? SystemAPI.GetComponent<GuardState>(victim) : default;
                        if (distance < MeleeSpacing.Minimum(stats.Kind,guard) && mind.RetreatTicks < SliceRoom.Hz*2/5)
                        {
                            ++mind.RetreatTicks;
                            continue;
                        }
                        mind.RetreatTicks = 0;
                    }
                    uint key = math.hash(new int2(seed.Value,SystemAPI.GetComponent<PlayerIdentity>(actor).Value));
                    int variant = 0, lead = stats.Windup, active = (int)math.ceil(.08f*SliceRoom.Hz), recovery = stats.Recovery;
                    if (stats.Ranged)
                    {
                        if (mind.Approaching) continue;
                        if (stats.Underhand > 0 && math.hash(new uint2(key,++mind.Decisions)) / 4294967296f < stats.UnderhandChance)
                            variant = 1;
                    }
                    else
                    {
                        variant = Choose(ref mind,ref profile,key,world,from,direction,distance);
                        if (variant < 0) continue;
                        ref var step = ref profile.Steps[variant];
                        lead += step.Windup;
                        active = step.ActiveEnd-step.Windup;
                        recovery = step.End-step.ActiveEnd;
                        mind.Pending = 0;
                        SystemAPI.GetBuffer<MeleeContact>(actor).Clear();
                    }
                    action.Victim = victim;
                    action.Direction = direction;
                    action.AimDistance = distance;
                    action.Variant = variant;
                    action.Swing = now;
                    action.Telegraph = action.Windup = stats.Windup;
                    action.Anticipation = lead;
                    action.Active = active;
                    action.Recovery = recovery;
                    continue;
                }
                if (stats.Ranged) { action.Direction = direction; action.AimDistance = distance; }
                if (--action.Windup > 0) continue;
                action.Cooldown = stats.Cooldown;
                if (!stats.Ranged)
                {
                    // After commitment the blade can miss or hit a different player.
                    action.Committed = true;
                    continue;
                }
                float3 origin = from+math.up()*profile.Eye;
                float3 point = to+math.up()*center;
                var flight = point-origin;
                distance = math.max(.01f,distance);
                float speed = profile.Speed, gravity = profile.Gravity;
                float3 velocity;
                float angle = action.Variant == 1 ? stats.Underhand : stats.Angle;
                if (angle > 0)
                {
                    float3 middle = (origin+point)*.5f;
                    middle.y = math.max(origin.y,point.y);
                    float roof = math.min(Headroom(world,origin,origin.y),Headroom(world,middle,origin.y));
                    while (true)
                    {
                        float rise = distance*math.tan(angle)-flight.y;
                        float t = math.sqrt(2*math.max(.001f,rise)/math.max(.001f,gravity));
                        float launch = distance/(t*math.cos(angle));
                        float up = launch*math.sin(angle);
                        if (angle <= math.radians(12f) || up*up <= 2*gravity*(roof-.4f))
                        {
                            speed = math.clamp(launch,stats.MinSpeed,speed);
                            break;
                        }
                        angle = math.max(math.radians(12f),angle-math.radians(4f));
                    }
                    velocity = (direction*math.cos(angle)+math.up()*math.sin(angle))*speed;
                }
                else
                {
                    float v2 = speed*speed;
                    float disc = v2*v2-gravity*(gravity*distance*distance+2*flight.y*v2);
                    if (disc < 0 || speed <= 0) continue;
                    float t = math.sqrt(2*math.lengthsq(flight)/(v2-gravity*flight.y+math.sqrt(disc)));
                    if (t <= .0001f) continue;
                    velocity = flight/t+math.up()*(.5f*gravity*t);
                }
                SystemAPI.GetBuffer<ProjectileState>(actor).Add(new ProjectileState { Born = now, Position = origin,
                    Velocity = velocity, Gravity = gravity, Power = profile.ArrowDamage, Remaining = 1 });
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(CommandStage),OrderFirst = true),UpdateBefore(typeof(PathfindSystem))]
    [BurstCompile]
    public partial struct BotPlanSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var grid = SystemAPI.GetSingleton<NavGrid>();
            uint tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick.TickIndexForValidTick;
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            SystemAPI.TryGetSingleton<RaidClock>(out var clock);
            SystemAPI.TryGetSingleton<DescentPortal>(out var gates);
            SystemAPI.TryGetSingleton<GateSites>(out var sites);
            float forecast = RaidProgressRules.Radius(clock.DurationTicks-clock.RemainingTicks+10*SliceRoom.Hz,
                clock.DurationTicks,grid.Width*grid.Pitch,out _);
            bool hasRoute = SystemAPI.TryGetSingletonBuffer<BotPatrolStop>(out var stops,true) && !stops.IsEmpty;
            foreach (var (bot,request,pose,floor,health,self) in SystemAPI.Query<RefRW<BotBrain>,RefRW<PathRequest>,
                RefRO<LocalTransform>,RefRO<FloorResident>,RefRO<Health>>().WithEntityAccess())
            {
                if (health.ValueRO.Value <= 0) continue;
                bool rival = bot.ValueRO.Rival;
                // Stagger the classic quarter-second decision. Movement and aim still run every tick.
                if (rival && ((tick+(uint)self.Index)*4)%SliceRoom.Hz >= 4) continue;
                float3 from = pose.ValueRO.Position;
                float center = grid.Origin+grid.Width*grid.Pitch*.5f;
                ref var plan = ref bot.ValueRW;
                float radius = math.length(from.xz-center);
                plan.SeekingSafety = rival && clock.Started.IsValid && radius > math.max(0,forecast-(plan.SeekingSafety ? 3.5f : 2f));
                if (rival && plan.Repath.IsValid && !plan.Repath.IsNewerThan(now))
                {
                    var route = SystemAPI.GetBuffer<PathStep>(self);
                    if (route.IsEmpty && request.ValueRO.Goal != grid.Index(from) && plan.Target == Entity.Null)
                    {
                        if (++plan.Failures >= 3 && hasRoute)
                        {
                            plan.Patrol = (plan.Patrol+1)%stops.Length;
                            plan.Failures = 0;
                        }
                    }
                    else plan.Failures = 0;
                    route.Clear();
                    request.ValueRW.Avoid = 0;
                    plan.Repath = default;
                }
                if (rival && !plan.Repath.IsValid)
                {
                    plan.Repath = now;
                    plan.Repath.Add((uint)(SliceRoom.Hz*6/10));
                }
                Entity target = Entity.Null;
                float best = 24*24;
                if (rival)
                {
                    foreach (var (candidate,hp,resident,player) in SystemAPI.Query<RefRO<LocalTransform>,RefRO<Health>,
                        RefRO<FloorResident>>().WithAll<PartyMember>().WithEntityAccess())
                    {
                        if (player == self || hp.ValueRO.Value <= 0 || floor.ValueRO.Floor != resident.ValueRO.Floor) continue;
                        float dist = math.distancesq(candidate.ValueRO.Position,from);
                        if (dist >= best || !Sight.Clear(world,from,candidate.ValueRO.Position)) continue;
                        target = player;
                        best = dist;
                    }
                }
                else
                {
                    // A party companion engages monsters. Solo rivals pursue other entrants
                    // like RoyaleBotController, without automatically clearing every room.
                    best = 8*8;
                    foreach (var (enemy,life,other,actor) in SystemAPI.Query<RefRO<LocalTransform>,RefRO<Health>,
                        RefRO<FloorResident>>().WithAll<EnemyBrain>().WithEntityAccess())
                    {
                        if (life.ValueRO.Value <= 0 || floor.ValueRO.Floor != other.ValueRO.Floor) continue;
                        float distance = math.distancesq(enemy.ValueRO.Position,from);
                        if (distance >= best) continue;
                        target = actor;
                        best = distance;
                    }
                }
                if (rival)
                {
                    if (target == Entity.Null || plan.SeekingSafety || clock.RemainingTicks <= 60*SliceRoom.Hz)
                    {
                        int gate = 0;
                        best = 24*24;
                        for (int i = 0; i < gates.Groups; ++i)
                        {
                            int cell = sites.Cell(i);
                            float3 pos = grid.Center(cell);
                            float d = math.distancesq(pos,from);
                            if (d >= best || !Sight.Clear(world,from,pos)) continue;
                            best = d;
                            gate = cell+1;
                        }
                        if (gate != 0)
                        {
                            if (plan.Gate != gate) plan.Hold = 0;
                            plan.Gate = gate;
                            plan.Target = Entity.Null;
                            request.ValueRW.Goal = gate-1;
                            continue;
                        }
                    }
                    plan.Gate = plan.Hold = 0;
                    if (plan.SeekingSafety)
                    {
                        plan.Target = Entity.Null;
                        float2 safe = center + math.normalizesafe(from.xz-center)*math.max(0,forecast-4);
                        int goal = FloorNavigation.Nearest(grid,new float3(safe.x,0,safe.y));
                        request.ValueRW.Goal = goal >= 0 && math.length(grid.Center(goal).xz-center) < forecast-3.5f ?
                            goal : FloorNavigation.Nearest(grid,new float3(center,0,center),4);
                        continue;
                    }
                    if (target == Entity.Null)
                    {
                        if (SystemAPI.HasComponent<ContainerInfo>(plan.Target) &&
                            SystemAPI.GetComponent<ContainerInfo>(plan.Target).Kind == ContainerKind.Ground &&
                            Sight.Clear(world,from,SystemAPI.GetComponent<LocalTransform>(plan.Target).Position))
                            target = plan.Target;
                        if (target == Entity.Null && (!plan.LootScan.IsValid || !plan.LootScan.IsNewerThan(now)))
                        {
                            plan.LootScan = now;
                            plan.LootScan.Add(SliceRoom.Hz);
                            best = 12*12;
                            foreach (var (loot,pos,item) in SystemAPI.Query<RefRO<ContainerInfo>,RefRO<LocalTransform>>()
                                .WithAll<Interactable>().WithEntityAccess())
                            {
                                if (loot.ValueRO.Kind != ContainerKind.Ground) continue;
                                float d = math.distancesq(from,pos.ValueRO.Position);
                                if (d >= best || !Sight.Clear(world,from,pos.ValueRO.Position)) continue;
                                target = item;
                                best = d;
                            }
                        }
                    }
                }
                int room = 0;
                if (!rival && target == Entity.Null && !bot.ValueRO.Searched)
                {
                    foreach (var (chest,location,entity) in SystemAPI.Query<RefRO<ChestState>,RefRO<LocalTransform>>().WithEntityAccess())
                    {
                        if (grid.Room(grid.Index(location.ValueRO.Position)) != room) continue;
                        if (chest.ValueRO.Open) bot.ValueRW.Searched = true;
                        else target = entity;
                        break;
                    }
                }
                bot.ValueRW.Target = target;
                if (target != Entity.Null)
                    request.ValueRW.Goal = FloorNavigation.Nearest(grid,SystemAPI.GetComponent<LocalTransform>(target).Position);
                else if (rival && hasRoute)
                {
                    // RoyaleFloorCoordinator patrols the player landings in seat order.
                    int next = bot.ValueRO.Patrol;
                    if (math.distancesq(from.xz,grid.Center(stops[next].Cell).xz) < .8f*.8f)
                        bot.ValueRW.Patrol = next = (next+1)%stops.Length;
                    request.ValueRW.Goal = stops[next].Cell;
                }
                else request.ValueRW.Goal = grid.Goal;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(CommandStage),OrderFirst = true),UpdateAfter(typeof(PathfindSystem))]
    [BurstCompile]
    public partial struct BotCommandSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        private static bool ClearWalk(NavGrid grid, CollisionWorld world, float3 from, float3 to)
        {
            float3 delta = to-from;
            if (math.abs(delta.y) > .35f) return false;
            delta.y = 0;
            float length = math.length(delta);
            if (length < .01f) return true;
            float3 dir = delta/length;
            const float width = .42f;
            float3 side = math.cross(math.up(),dir)*width;
            ref var nodes = ref grid.Graph.Value.Nodes;
            int samples = (int)math.ceil(length/(grid.Pitch*.5f));
            for (int line = -1; line <= 1; ++line)
            {
                int previous = -1;
                for (int i = 0; i <= samples; ++i)
                {
                    int cell = grid.Index(from+side*line+dir*math.min(length,i*grid.Pitch*.5f));
                    if (cell < 0 || !nodes[cell].Walkable || math.abs(nodes[cell].Height-from.y) > .35f ||
                        (previous >= 0 && !FloorNavigation.Linked(grid,previous,cell))) return false;
                    previous = cell;
                }
            }
            return !world.CapsuleCast(from+math.up()*(width+.4f),from+math.up()*1.4f,width,dir,length,Sight.Level);
        }

        private static float3 Follow(NavGrid grid,CollisionWorld world,float3 position,DynamicBuffer<PathStep> path)
        {
            // Even within 45 cm of a corner, keep it until the next leg is
            // actually clear. Follow consumes a precise point at 6.5 cm.
            for (int skip = math.min(8,path.Length-1); skip > 0; --skip)
            {
                if (!ClearWalk(grid,world,position,grid.Center(path[path.Length-1-skip].Cell))) continue;
                path.ResizeUninitialized(path.Length-skip);
                break;
            }
            return FloorNavigation.Follow(grid,position,path);
        }

        // Inspect the next segments, including shortcuts. A nearby route can run
        // parallel to the wall or turn away without using this opening.
        private static bool Crosses(NavGrid grid, LocalTransform door, float3 local, DynamicBuffer<PathStep> path)
        {
            if (math.abs(local.x) > 1.65f || math.abs(local.z) > 2.85f || math.abs(local.y) > 2.2f) return false;
            for (int i = path.Length-1; i >= math.max(0,path.Length-8); --i)
            {
                float3 next = door.InverseTransformPoint(grid.Center(path[i].Cell));
                if (local.z*next.z <= 0 && math.abs(next.z-local.z) > .001f)
                    return math.abs(math.lerp(local.x,next.x,local.z/(local.z-next.z))) < 1f;
                local = next;
            }
            return false;
        }

        private void ReserveDoors(ref SystemState state, NavGrid grid, NetworkTick tick)
        {
            foreach (var (door,pose) in SystemAPI.Query<RefRW<DoorLatch>,RefRO<LocalTransform>>())
            {
                ref var lane = ref door.ValueRW;
                var frame = pose.ValueRO;
                Entity best = Entity.Null;
                float score = float.MaxValue, side = 0;
                foreach (var (brain,body,hp,path,bot) in SystemAPI.Query<RefRO<BotBrain>,RefRO<LocalTransform>,
                    RefRO<Health>,DynamicBuffer<PathStep>>().WithEntityAccess())
                {
                    if (!brain.ValueRO.Rival || brain.ValueRO.Leaving || hp.ValueRO.Value <= 0) continue;
                    float3 local = frame.InverseTransformPoint(body.ValueRO.Position);
                    bool owns = bot == lane.Passing;
                    float depth = local.z*lane.Side;
                    // Finish the exit even if the planner has already built a route
                    // from the far cell. Never consume a waypoint on the way back.
                    if (owns && depth <= -.95f)
                    {
                        path.Clear();
                        continue;
                    }
                    if (!(owns && depth <= 0 && math.abs(local.x) < 1f) && !Crosses(grid,frame,local,path)) continue;
                    if (owns && lane.Until.IsNewerThan(tick)) { best = bot; break; }
                    float distance = math.lengthsq(local.xz) + (owns ? 16f : 0f);
                    if (distance > score || (distance == score && bot.Index >= best.Index)) continue;
                    best = bot;
                    score = distance;
                    side = owns ? lane.Side : math.select(-1f,1f,local.z >= 0);
                }
                if (best == lane.Passing && (best == Entity.Null || lane.Until.IsNewerThan(tick))) continue;
                lane.Passing = best;
                lane.Side = side;
                lane.Until = tick;
                lane.Until.Add(2*SliceRoom.Hz);
            }
        }

        private static float3 WaitAside(NavGrid grid, CollisionWorld world, LocalTransform door, float3 p, float3 local)
        {
            float side = math.select(-1f,1f,local.z >= 0);
            float lateral = math.select(-1.15f,1.15f,local.x >= 0);
            float depth = math.max(1.35f,math.abs(local.z))*side;
            for (int i = 0; i < 3; ++i)
            {
                float3 goal = door.TransformPoint(new float3(i == 2 ? local.x : lateral,local.y,depth));
                if (math.distancesq(p,goal) < .12f*.12f) return default;
                if (ClearWalk(grid,world,p,goal)) return math.normalizesafe(goal-p);
                lateral = -lateral;
            }
            return default;
        }

        private static void CheckProgress(NavGrid grid, float3 position, float3 travel, bool moving,
            NetworkTick now, ref BotBrain brain, ref PathRequest request, DynamicBuffer<PathStep> path)
        {
            // A valid path does not imply progress. A pillar or another actor
            // can stop the controller before it consumes the next waypoint.
            if (!moving || brain.StalledTicks == 0 || math.distancesq(position.xz,brain.ProgressAnchor) >= .2f*.2f)
            {
                brain.ProgressAnchor = position.xz;
                brain.StalledTicks = moving ? 1 : 0;
                return;
            }
            if (++brain.StalledTicks < SliceRoom.Hz*2/3) return;
            brain.StalledTicks = 0;
            int start = FloorNavigation.Nearest(grid,position);
            if (start < 0) return;
            int cell = grid.Index(position+travel*(.75f*grid.Pitch));
            if (cell < 0 || cell == start) cell = grid.Index(grid.Center(start)+travel*grid.Pitch);
            if (cell < 0 || cell == start) return;
            request.Avoid = cell+1;
            path.Clear();
            // Give the detour time to get around the obstacle before normal
            // periodic replanning resumes. The shared floor graph stays intact.
            brain.Repath = now;
            brain.Repath.Add(2*SliceRoom.Hz);
        }

        // Critically damped turn, using the same response and speed limits as RoyaleBotController.
        private static float Turn(float yaw,float target,ref float velocity)
        {
            const float smooth = .12f, rate = 540f, dt = 1f/SliceRoom.Hz;
            const float omega = 2/smooth, x = omega*dt;
            const float decay = 1/(1+x+.48f*x*x+.235f*x*x*x);
            float delta = target-yaw;
            delta -= 360f*math.round(delta/360f);
            float change = math.clamp(-delta,-rate*smooth,rate*smooth);
            float step = (velocity+omega*change)*dt;
            velocity = (velocity-omega*step)*decay;
            float turn = (change+step)*decay-change;
            if (delta > 0 ? turn > delta : turn < delta) { velocity = 0; turn = delta; }
            return yaw+turn;
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var grid = SystemAPI.GetSingleton<NavGrid>();
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            ReserveDoors(ref state,grid,now);
            foreach (var (bot,pose,cmd,path,hp,focus,weapon,self) in SystemAPI.Query<RefRW<BotBrain>,RefRO<LocalTransform>,
                RefRW<PlayerCommand>,DynamicBuffer<PathStep>,RefRO<Health>,RefRO<InteractionTarget>,RefRO<WeaponState>>().WithEntityAccess())
            {
                ref var input = ref cmd.ValueRW;
                ref var plan = ref bot.ValueRW;
                input = default;
                if (hp.ValueRO.Value <= 0 || plan.Leaving) continue;
                var p = pose.ValueRO.Position;
                ref var request = ref SystemAPI.GetComponentRW<PathRequest>(self).ValueRW;
                var travel = plan.Rival && request.Avoid == 0 ? Follow(grid,world,p,path) : FloorNavigation.Follow(grid,p,path);
                var direction = travel;
                var angles = SystemAPI.GetComponent<LookAngles>(self).Degrees;
                var target = plan.Target;
                ref var kit = ref SystemAPI.GetComponent<CombatKitRef>(self).Value.Value;
                bool bow = weapon.ValueRO.Weapon == kit.Bow && kit.Bow != 0;
                var draw = SystemAPI.GetComponent<DrawState>(self);
                var ammo = SystemAPI.GetComponent<AmmoState>(self);
                bool depleted = bow && kit.Magazine > 0 && ammo.Loaded == 0 && ammo.Reserve == 0;
                if (depleted) input.Swap.Set();
                bool engagement = false;
                if (plan.Gate > 0 && math.distancesq(grid.Center(plan.Gate-1),p) <= RaidProgressRules.Reach*RaidProgressRules.Reach)
                {
                    input.Interact = true;
                    travel = default;
                    engagement = true;
                }
                else if (SystemAPI.HasComponent<LocalTransform>(target) &&
                    (!SystemAPI.HasComponent<Health>(target) || SystemAPI.GetComponent<Health>(target).Value > 0))
                {
                    var delta = SystemAPI.GetComponent<LocalTransform>(target).Position-p;
                    float distance = math.length(delta.xz);
                    bool loot = SystemAPI.HasComponent<ContainerInfo>(target) && !SystemAPI.HasComponent<PartyMember>(target);
                    bool clear = !plan.Rival || Sight.Clear(world,p,p+delta);
                    if (loot && distance <= 1.6f && clear)
                    {
                        engagement = true;
                        direction = delta;
                        travel = default;
                        input.Aim.y = math.degrees(math.atan2(kit.Eye-delta.y,distance));
                        input.Interact = !plan.Rival || focus.ValueRO.Value == target;
                    }
                    else if (!loot && clear)
                    {
                        engagement = true;
                        direction = delta;
                        var toward = math.normalizesafe(new float3(delta.x,0,delta.z));
                        bool facing = !plan.Rival || math.dot(math.forward(pose.ValueRO.Rotation),toward) >= .9f;
                        float drop = bow ? .5f*kit.Gravity*math.pow(distance/math.max(kit.Speed,1),2) : 0;
                        float height = SystemAPI.GetComponent<MoveState>(target).Crouched ? .65f : 1.3f;
                        input.Aim.y = math.degrees(math.atan2(kit.Eye-height-delta.y-drop,distance));
                        if (!bow)
                        {
                            int next = SystemAPI.GetComponent<ComboState>(self).Next;
                            int index = weapon.ValueRO.Phase == AttackPhase.Idle ? next : weapon.ValueRO.Step;
                            ref var step = ref kit.Steps[(uint)index < (uint)kit.Steps.Length ? index : 0];
                            float reach = plan.Rival ? step.BotReach : 1.4f;
                            float gap = math.length(delta)-reach;
                            if (gap <= 0) travel = default;
                            else if (plan.Rival && gap <= 1.6f && ClearWalk(grid,world,p,p+delta-toward*reach))
                                travel = toward;
                            float closing = math.max(0,math.dot(SystemAPI.GetComponent<MoveState>(self).Planar,toward.xz));
                            float advance = math.min(1.6f,closing*step.Movement.x*step.Windup/SliceRoom.Hz);
                            input.AttackHeld = facing && (gap <= 0 || (math.dot(travel,toward) > .9f && gap <= advance));
                        }
                        else if (!depleted && math.length(delta) <= 9f)
                        {
                            travel = default;
                            input.AttackHeld = true;
                            if (draw.Start.IsValid)
                            {
                                if (draw.Charge >= .95f) input.Release.Set();
                            }
                            else if (kit.Magazine == 0 || ammo.Loaded > 0) input.Attack.Set();
                            else if (ammo.Reserve > 0) input.Reload.Set();
                        }
                    }
                }
                bool waiting = false;
                Entity passage = Entity.Null;
                if (plan.Rival && !input.Interact && !input.AttackHeld && math.lengthsq(travel) > .01f)
                {
                    foreach (var (latch,frame,door) in SystemAPI.Query<RefRO<DoorLatch>,RefRO<LocalTransform>>().WithEntityAccess())
                    {
                        var lane = latch.ValueRO;
                        if (lane.Passing == Entity.Null) continue;
                        var doorway = frame.ValueRO;
                        var local = doorway.InverseTransformPoint(p);
                        if (lane.Passing != self && !Crosses(grid,doorway,local,path)) continue;
                        passage = door;
                        waiting = lane.Passing != self;
                        if (waiting) travel = WaitAside(grid,world,doorway,p,local);
                        else
                        {
                            // Align before entering. The open hinge still has a collider.
                            float z = math.abs(local.x) > .2f && local.z*lane.Side > .5f ? .8f : -1.15f;
                            float3 goal = doorway.TransformPoint(new float3(0,local.y,z*lane.Side));
                            travel = math.normalizesafe(goal-p);
                        }
                        if (!engagement) direction = waiting || !lane.Open ? doorway.Position-p : travel;
                        break;
                    }
                }
                var facingObject = focus.ValueRO.Value;
                if (!waiting && (passage == Entity.Null || passage == facingObject) &&
                    SystemAPI.HasComponent<DoorLatch>(facingObject) && !SystemAPI.GetComponent<DoorLatch>(facingObject).Open)
                    input.Interact = true;
                if (!engagement && SystemAPI.HasComponent<Breakable>(facingObject) && weapon.ValueRO.Phase == AttackPhase.Idle)
                {
                    if (bow && !draw.Start.IsValid) input.Swap.Set();
                    else if (!bow) input.AttackHeld = true;
                }
                input.Aim.x = math.degrees(math.atan2(direction.x,direction.z));
                if (!plan.Rival)
                {
                    input.Move.y = math.lengthsq(travel) > 0 ? 1 : 0;
                    continue;
                }
                if (math.lengthsq(direction.xz) > .0001f) input.Aim.x = Turn(angles.x,input.Aim.x,ref plan.YawVelocity);
                else { input.Aim.x = angles.x; plan.YawVelocity = 0; }
                const float pitchStep = 360f/SliceRoom.Hz;
                input.Aim.y = angles.y+math.clamp(input.Aim.y-angles.y,-pitchStep,pitchStep);
                bool moving = !waiting && math.lengthsq(travel) > .01f && !input.Interact && !input.AttackHeld &&
                    weapon.ValueRO.Phase == AttackPhase.Idle && !draw.Start.IsValid;
                CheckProgress(grid,p,travel,moving,now,ref plan,ref request,path);
                input.Move = math.rotate(quaternion.RotateY(math.radians(-input.Aim.x)),travel).xz;
            }
        }
    }
}
