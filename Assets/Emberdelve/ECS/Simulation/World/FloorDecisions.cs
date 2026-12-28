using Unity.Burst;
using Emberdelve.Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace Emberdelve.Simulation.World
{
    internal static class Sight
    {
        public static bool Clear(CollisionWorld world, float3 from, float3 to)
        {
            return !world.CastRay(new RaycastInput { Start = from+math.up()*1.25f, End = to+math.up()*1.25f,
                Filter = new CollisionFilter { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)CollisionLayers.World } });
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
                var stats = SystemAPI.GetComponent<EnemyBrain>(actor).Stats;
                if (focus.Actor != Entity.Null && (!SystemAPI.HasComponent<Health>(focus.Actor) ||
                    SystemAPI.GetComponent<Health>(focus.Actor).Value <= 0)) focus = default;
                if (hp.ValueRO.Value <= 0) { focus = default; continue; }
                if (focus.Memory > 0 && --focus.Memory == 0) focus = default;
                if ((step+(uint)actor.Index)%6 != 0) continue;
                focus.Visible = false;
                float best = float.MaxValue;
                foreach (var (candidate,other,life,motion,entity) in SystemAPI.Query<RefRO<LocalTransform>,
                    RefRO<FloorResident>,RefRO<Health>,RefRO<MoveState>>().WithAll<PartyMember>().WithEntityAccess())
                {
                    if (other.ValueRO.Floor != floor.ValueRO.Floor || life.ValueRO.Value <= 0) continue;
                    float3 delta = candidate.ValueRO.Position-pose.ValueRO.Position;
                    float distance = math.length(delta);
                    if (distance >= best) continue;
                    bool heard = distance <= stats.Hearing && !motion.ValueRO.Crouched && motion.ValueRO.Speed > .2f;
                    bool seen = distance <= stats.Sight && (distance < math.min(stats.Reach,2f) ||
                        math.dot(math.normalizesafe(delta),math.forward(pose.ValueRO.Rotation)) >= stats.Cone);
                    seen = seen && Sight.Clear(world,pose.ValueRO.Position,candidate.ValueRO.Position);
                    if (!heard && !seen) continue;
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
                    mind.Retreating = mind.Cornered = false;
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
                    if (!focus.ValueRO.Visible || distance >= stats.Hold || action.Windup > 0) mind.Retreating = false;
                    else if (!mind.Retreating && !mind.Cornered && distance < stats.Flee)
                    {
                        mind.Retreating = true;
                        mind.RetreatTicks = 8*SliceRoom.Hz;
                    }
                    if (mind.Retreating)
                    {
                        int away = FloorNavigation.Retreat(grid,position,threat);
                        if (away >= 0 && --mind.RetreatTicks > 0) { request.ValueRW.Goal = away; continue; }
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
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
            foreach (var (attack,pose,hp,focus,kit,reaction,hits,actor) in SystemAPI.Query<RefRW<AttackChoice>,
                RefRO<LocalTransform>,RefRO<Health>,RefRO<AggroTarget>,RefRO<CombatKitRef>,
                RefRO<HitReaction>,DynamicBuffer<HitCandidate>>().WithEntityAccess())
            {
                ref var action = ref attack.ValueRW;
                var mind = SystemAPI.GetComponent<EnemyBrain>(actor);
                var stats = mind.Stats;
                if (action.Dormant || action.Wake > 0 || stats.Alarm > 0) continue;
                if (action.Cooldown > 0) --action.Cooldown;
                if (hp.ValueRO.Value <= 0 || reaction.ValueRO.Kind >= 2)
                {
                    action.Windup = 0;
                    action.Swing = default;
                    continue;
                }
                bool release = action.Windup > 0;
                // Losing the draw target cancels the shot. Do not spend the cooldown
                // or let the bow finish its release animation through cover.
                if (release && stats.Ranged && (focus.ValueRO.Actor != action.Victim || !focus.ValueRO.Visible ||
                    math.distancesq(focus.ValueRO.Position.xz,pose.ValueRO.Position.xz) > stats.Reach*stats.Reach*1.5625f))
                {
                    action = default;
                    continue;
                }
                if (release ? --action.Windup > 0 : action.Cooldown > 0 || mind.Retreating) continue;
                var victim = release ? action.Victim : focus.ValueRO.Actor;
                if (!SystemAPI.HasComponent<Health>(victim) || SystemAPI.GetComponent<Health>(victim).Value <= 0) continue;
                float3 to = SystemAPI.GetComponent<LocalTransform>(victim).Position;
                float3 delta = to-pose.ValueRO.Position;
                ref var profile = ref kit.ValueRO.Value.Value;
                float range = stats.Reach*(release && stats.Ranged ? 1.25f : 1);
                if (math.lengthsq(delta.xz) > range*range ||
                    math.dot(math.normalizesafe(delta),math.forward(pose.ValueRO.Rotation)) < stats.Arc ||
                    !Sight.Clear(world,pose.ValueRO.Position,to))
                {
                    if (release && stats.Ranged) action = default;
                    continue;
                }
                if (!release)
                {
                    int active = stats.Ranged ? (int)math.ceil(.08f*SliceRoom.Hz) :
                        profile.Steps[0].ActiveEnd-profile.Steps[0].Windup;
                    int recovery = stats.Ranged ? stats.Recovery : profile.Steps[0].End-profile.Steps[0].ActiveEnd;
                    action = new AttackChoice { Victim = victim, Swing = now, Windup = stats.Windup,
                        Anticipation = stats.Windup, Active = active, Recovery = recovery,
                        Cooldown = stats.Windup+stats.Cooldown };
                    continue;
                }
                float3 point = to+math.up()*1.2f;
                if (stats.Ranged)
                {
                    float3 origin = pose.ValueRO.Position+math.up()*1.5f;
                    var flight = point-origin;
                    float distance = math.max(.01f,math.length(flight.xz));
                    float speed = profile.Speed, gravity = profile.Gravity;
                    float3 velocity;
                    float angle = stats.Angle;
                    if (angle > 0)
                    {
                        float rise = distance*math.tan(angle)-flight.y;
                        float t = math.sqrt(2*math.max(.001f,rise)/math.max(.001f,gravity));
                        speed = math.clamp(distance/(t*math.cos(angle)),stats.MinSpeed,speed);
                        velocity = (math.normalizesafe(flight*new float3(1,0,1))*math.cos(angle)+math.up()*math.sin(angle))*speed;
                    }
                    else
                    {
                        // Low arc, solved for flight time. Keep this on Burst and avoid
                        // cancellation when the target is close or gravity is small.
                        float v2 = speed*speed;
                        float disc = v2*v2-gravity*(gravity*distance*distance+2*flight.y*v2);
                        if (disc < 0 || speed <= 0) continue;
                        float t = math.sqrt(2*math.lengthsq(flight)/(v2-gravity*flight.y+math.sqrt(disc)));
                        if (t <= .0001f) continue;
                        velocity = flight/t+math.up()*(.5f*gravity*t);
                    }
                    SystemAPI.GetBuffer<ProjectileState>(actor).Add(new ProjectileState { Born = now, Position = origin,
                        Velocity = velocity, Gravity = gravity, Power = profile.ArrowDamage, Remaining = 1 });
                    continue;
                }
                hits.Add(new HitCandidate { Target = victim, Tick = now, BodyTick = now,
                    Zone = Core.HitLocation.Body, Start = pose.ValueRO.Position+math.up()*1.35f,
                    End = point, Point = point, Radius = profile.Steps[0].Radius,
                    Defender = to+math.up()*SystemAPI.GetComponent<CombatKitRef>(victim).Value.Value.Eye,
                    Payload = new DamagePayload { Damage = profile.SwordDamage*profile.Steps[0].PatternScale, Power = profile.Steps[0].Power,
                        Slow = profile.SwordSlow, SlowTicks = profile.SwordSlowTicks,
                        DotKind = profile.DotKind, DotTicks = profile.DotTicks, DotDamage = profile.DotDamage,
                        BypassArmor = profile.BypassArmor } });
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
            SystemAPI.TryGetSingleton<ZoneState>(out var zone);
            bool hasRoute = SystemAPI.TryGetSingletonBuffer<BotPatrolStop>(out var stops,true) && !stops.IsEmpty;
            foreach (var (bot,request,pose,floor,health,self) in SystemAPI.Query<RefRW<BotBrain>,RefRW<PathRequest>,
                RefRO<LocalTransform>,RefRO<FloorResident>,RefRO<Health>>().WithEntityAccess())
            {
                if (health.ValueRO.Value <= 0) continue;
                bool rival = bot.ValueRO.Rival;
                // Stagger the classic quarter-second decision. Movement and aim still run every tick.
                if (rival && (tick+(uint)self.Index)%(SliceRoom.Hz/4) != 0) continue;
                float3 from = pose.ValueRO.Position;
                float center = grid.Origin+grid.Width*grid.Pitch*.5f;
                if (rival && zone.Radius > 0 && math.length(from.xz-center) > zone.Radius-2)
                {
                    bot.ValueRW.Target = Entity.Null;
                    request.ValueRW.Goal = FloorNavigation.Nearest(grid,new float3(center,0,center),4);
                    continue;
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
                int room = rival ? grid.Room(grid.Index(from)) : 0;
                if (target == Entity.Null && !bot.ValueRO.Searched)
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
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var grid = SystemAPI.GetSingleton<NavGrid>();
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
            foreach (var (bot,pose,cmd,path,hp,focus,weapon,self) in SystemAPI.Query<RefRO<BotBrain>,RefRO<LocalTransform>,
                RefRW<PlayerCommand>,DynamicBuffer<PathStep>,RefRO<Health>,RefRO<InteractionTarget>,RefRO<WeaponState>>().WithEntityAccess())
            {
                ref var input = ref cmd.ValueRW;
                input = default;
                if (hp.ValueRO.Value <= 0) continue;
                var p = pose.ValueRO.Position;
                var direction = FloorNavigation.Follow(grid,p,path);
                var travel = direction;
                var angles = SystemAPI.GetComponent<LookAngles>(self).Degrees;
                var target = bot.ValueRO.Target;
                bool moving = math.lengthsq(direction) > 0;
                var profile = SystemAPI.GetComponent<CombatKitRef>(self).Value;
                ref var kit = ref profile.Value;
                bool bow = weapon.ValueRO.Weapon == kit.Bow && kit.Bow != 0;
                var draw = SystemAPI.GetComponent<DrawState>(self);
                bool shot = false;
                if (SystemAPI.HasComponent<LocalTransform>(target) &&
                    (!SystemAPI.HasComponent<Health>(target) || SystemAPI.GetComponent<Health>(target).Value > 0))
                {
                    var delta = SystemAPI.GetComponent<LocalTransform>(target).Position-p;
                    bool loot = SystemAPI.HasComponent<ChestState>(target);
                    float reach = loot ? 1.6f : bow ? 9f : 1.4f;
                    bool clear = loot || !bot.ValueRO.Rival || Sight.Clear(world,p,p+delta);
                    if (bot.ValueRO.Rival && clear && !loot) direction = delta;
                    if (math.lengthsq(delta.xz) < reach*reach && clear)
                    {
                        direction = delta;
                        moving = false;
                        float distance = math.length(delta.xz);
                        float drop = bow && !loot ? .5f*kit.Gravity*math.pow(distance/math.max(kit.Speed,1),2) : 0;
                        input.Aim.y = math.degrees(math.atan2((loot ? 1.2f : .28f)-delta.y-drop,distance));
                        if (loot) input.Interact = true;
                        else if (!bow) input.AttackHeld = !bot.ValueRO.Rival ||
                            math.dot(math.forward(pose.ValueRO.Rotation).xz,math.normalizesafe(delta.xz)) >= .9f;
                        else
                        {
                            shot = true;
                            input.AttackHeld = true;
                            var ammo = SystemAPI.GetComponent<AmmoState>(self);
                            if (draw.Start.IsValid)
                            {
                                if (draw.Charge >= .95f) input.Release.Set();
                            }
                            else if (kit.Magazine == 0 || ammo.Loaded > 0) input.Attack.Set();
                            else if (ammo.Reserve > 0) input.Reload.Set();
                            else input.Swap.Set();
                        }
                    }
                }
                var facing = focus.ValueRO.Value;
                if (SystemAPI.HasComponent<DoorLatch>(facing) && !SystemAPI.GetComponent<DoorLatch>(facing).Open)
                    input.Interact = true;
                if (!shot && SystemAPI.HasComponent<Breakable>(facing) && weapon.ValueRO.Phase == AttackPhase.Idle)
                {
                    if (bow && !draw.Start.IsValid) input.Swap.Set();
                    else if (!bow) input.AttackHeld = true;
                }
                input.Aim.x = math.degrees(math.atan2(direction.x,direction.z));
                if (!bot.ValueRO.Rival)
                {
                    input.Move.y = moving ? 1 : 0;
                    continue;
                }
                // Follow the route independently of the view as in RoyaleBotController.
                // Keep the last heading at rest and turn through the shorter arc.
                float turn = math.lengthsq(direction.xz) > .0001f ? input.Aim.x-angles.x : 0;
                turn -= 360f*math.round(turn/360f);
                const float yawStep = 540f/SliceRoom.Hz, pitchStep = 360f/SliceRoom.Hz;
                input.Aim.x = angles.x+math.clamp(turn,-yawStep,yawStep);
                input.Aim.y = angles.y+math.clamp(input.Aim.y-angles.y,-pitchStep,pitchStep);
                if (moving) input.Move = math.rotate(quaternion.RotateY(math.radians(-input.Aim.x)),travel).xz;
            }
        }
    }
}
