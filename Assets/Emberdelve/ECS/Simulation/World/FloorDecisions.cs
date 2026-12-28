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
    public partial struct PerceptionSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NavGrid>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }
        public void OnUpdate(ref SystemState state)
        {
            var stats = SystemAPI.GetSingleton<FloorShapes>().Enemy;
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
            uint step = SystemAPI.GetSingleton<NetworkTime>().ServerTick.TickIndexForValidTick;
            foreach (var (target,pose,hp,floor,actor) in SystemAPI.Query<RefRW<AggroTarget>,RefRO<LocalTransform>,
                RefRO<Health>,RefRO<FloorResident>>().WithEntityAccess())
            {
                ref var focus = ref target.ValueRW;
                if (hp.ValueRO.Value <= 0) { focus = default; continue; }
                if (focus.Memory > 0 && --focus.Memory == 0) focus = default;
                if ((step+(uint)actor.Index)%6 != 0) continue;
                float best = float.MaxValue;
                foreach (var (candidate,other,life,motion,entity) in SystemAPI.Query<RefRO<LocalTransform>,
                    RefRO<FloorResident>,RefRO<Health>,RefRO<MoveState>>().WithAll<PartyMember>().WithEntityAccess())
                {
                    if (other.ValueRO.Floor != floor.ValueRO.Floor || life.ValueRO.Value <= 0) continue;
                    float3 delta = candidate.ValueRO.Position-pose.ValueRO.Position;
                    float distance = math.length(delta);
                    if (distance >= best) continue;
                    bool heard = distance <= stats.Hearing && !motion.ValueRO.Crouched && motion.ValueRO.Speed > .2f;
                    bool seen = distance <= stats.Sight && (distance < stats.Reach ||
                        math.dot(math.normalizesafe(delta),math.forward(pose.ValueRO.Rotation)) >= stats.Cone);
                    if (!heard && (!seen || !Sight.Clear(world,pose.ValueRO.Position,candidate.ValueRO.Position))) continue;
                    best = distance;
                    focus = new AggroTarget { Actor = entity, Position = candidate.ValueRO.Position, Memory = stats.Memory };
                }
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(CommandStage),OrderFirst = true),UpdateBefore(typeof(PathfindSystem))]
    public partial struct BrainSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        public void OnUpdate(ref SystemState state)
        {
            var grid = SystemAPI.GetSingleton<NavGrid>();
            foreach (var (brain,focus,request,pose) in SystemAPI.Query<RefRW<EnemyBrain>,RefRO<AggroTarget>,
                RefRW<PathRequest>,RefRO<LocalTransform>>())
            {
                var goal = brain.ValueRO.Returning ? brain.ValueRO.Home : brain.ValueRO.Patrol;
                if (focus.ValueRO.Actor != Entity.Null)
                    goal = FloorNavigation.Nearest(grid,focus.ValueRO.Position);
                else if (math.distancesq(pose.ValueRO.Position,grid.Center(goal)) < .16f)
                {
                    brain.ValueRW.Returning = !brain.ValueRO.Returning;
                    goal = brain.ValueRO.Returning ? brain.ValueRO.Home : brain.ValueRO.Patrol;
                }
                request.ValueRW.Goal = goal;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(StrikeStage))]
    public partial struct AttackChoiceSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NavGrid>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }
        public void OnUpdate(ref SystemState state)
        {
            var stats = SystemAPI.GetSingleton<FloorShapes>().Enemy;
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
            foreach (var (attack,pose,hp,focus,kit,reaction,hits) in SystemAPI.Query<RefRW<AttackChoice>,
                RefRO<LocalTransform>,RefRO<Health>,RefRO<AggroTarget>,RefRO<CombatKitRef>,
                RefRO<HitReaction>,DynamicBuffer<HitCandidate>>())
            {
                ref var action = ref attack.ValueRW;
                if (action.Cooldown > 0) --action.Cooldown;
                if (hp.ValueRO.Value <= 0 || reaction.ValueRO.Kind >= 2)
                {
                    action.Windup = 0;
                    action.Swing = default;
                    continue;
                }
                bool release = action.Windup > 0;
                if (release ? --action.Windup > 0 : action.Cooldown > 0) continue;
                var victim = release ? action.Victim : focus.ValueRO.Actor;
                if (!SystemAPI.HasComponent<Health>(victim) || SystemAPI.GetComponent<Health>(victim).Value <= 0) continue;
                float3 to = SystemAPI.GetComponent<LocalTransform>(victim).Position;
                float3 delta = to-pose.ValueRO.Position;
                if (math.lengthsq(delta) > stats.Reach*stats.Reach ||
                    math.dot(math.normalizesafe(delta),math.forward(pose.ValueRO.Rotation)) < stats.Arc ||
                    !Sight.Clear(world,pose.ValueRO.Position,to)) continue;
                if (!release)
                {
                    action = new AttackChoice { Victim = victim, Swing = now, Windup = stats.Windup,
                        Cooldown = stats.Windup+stats.Cooldown };
                    continue;
                }
                ref var profile = ref kit.ValueRO.Value.Value;
                float3 point = to+math.up()*1.2f;
                hits.Add(new HitCandidate { Target = victim, Tick = now, BodyTick = now,
                    Zone = Core.HitLocation.Body, Start = pose.ValueRO.Position+math.up()*1.35f,
                    End = point, Point = point, Radius = profile.Steps[0].Radius,
                    Defender = to+math.up()*SystemAPI.GetComponent<CombatKitRef>(victim).Value.Value.Eye,
                    Payload = new DamagePayload { Damage = profile.SwordDamage, Power = profile.Steps[0].Power,
                        BypassArmor = profile.BypassArmor } });
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(CommandStage),OrderFirst = true),UpdateBefore(typeof(PathfindSystem))]
    public partial struct BotPlanSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        public void OnUpdate(ref SystemState state)
        {
            var grid = SystemAPI.GetSingleton<NavGrid>();
            foreach (var (bot,request,pose,floor) in SystemAPI.Query<RefRW<BotBrain>,RefRW<PathRequest>,
                RefRO<LocalTransform>,RefRO<FloorResident>>())
            {
                Entity target = Entity.Null;
                float best = 8*8;
                foreach (var (enemy,life,other,actor) in SystemAPI.Query<RefRO<LocalTransform>,RefRO<Health>,
                    RefRO<FloorResident>>().WithAll<EnemyBrain>().WithEntityAccess())
                {
                    if (life.ValueRO.Value <= 0 || floor.ValueRO.Floor != other.ValueRO.Floor) continue;
                    float distance = math.distancesq(enemy.ValueRO.Position,pose.ValueRO.Position);
                    if (distance < best) { target = actor; best = distance; }
                }
                if (target == Entity.Null && !bot.ValueRO.Searched)
                {
                    foreach (var (chest,location,entity) in SystemAPI.Query<RefRO<ChestState>,RefRO<LocalTransform>>().WithEntityAccess())
                    {
                        if (grid.Room(grid.Index(location.ValueRO.Position)) != 0) continue;
                        if (chest.ValueRO.Open) bot.ValueRW.Searched = true;
                        else target = entity;
                        break;
                    }
                }
                bot.ValueRW.Target = target;
                request.ValueRW.Goal = target == Entity.Null ? grid.Goal :
                    FloorNavigation.Nearest(grid,SystemAPI.GetComponent<LocalTransform>(target).Position);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(CommandStage),OrderFirst = true),UpdateAfter(typeof(PathfindSystem))]
    public partial struct BotCommandSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        public void OnUpdate(ref SystemState state)
        {
            var grid = SystemAPI.GetSingleton<NavGrid>();
            foreach (var (bot,pose,cmd,path,hp,focus,weapon) in SystemAPI.Query<RefRO<BotBrain>,RefRO<LocalTransform>,
                RefRW<PlayerCommand>,DynamicBuffer<PathStep>,RefRO<Health>,RefRO<InteractionTarget>,RefRO<WeaponState>>())
            {
                ref var input = ref cmd.ValueRW;
                input = default;
                if (hp.ValueRO.Value <= 0) continue;
                var p = pose.ValueRO.Position;
                var direction = FloorNavigation.Follow(grid,p,path);
                var target = bot.ValueRO.Target;
                bool moving = math.lengthsq(direction) > 0;
                if (SystemAPI.HasComponent<LocalTransform>(target))
                {
                    var delta = SystemAPI.GetComponent<LocalTransform>(target).Position-p;
                    bool loot = SystemAPI.HasComponent<ChestState>(target);
                    if (math.lengthsq(delta.xz) < (loot ? 1.6f : 1.4f)*(loot ? 1.6f : 1.4f))
                    {
                        direction = delta;
                        moving = false;
                        input.Aim.y = math.degrees(math.atan2(loot ? 1.2f : .28f,math.length(delta.xz)));
                        if (loot) input.Interact = true;
                        else if (weapon.ValueRO.Phase == AttackPhase.Idle) input.Attack.Set();
                    }
                }
                var facing = focus.ValueRO.Value;
                if (SystemAPI.HasComponent<DoorLatch>(facing) && !SystemAPI.GetComponent<DoorLatch>(facing).Open)
                    input.Interact = true;
                if (SystemAPI.HasComponent<Breakable>(facing) && weapon.ValueRO.Phase == AttackPhase.Idle)
                    input.Attack.Set();
                input.Aim.x = math.degrees(math.atan2(direction.x,direction.z));
                input.Move.y = moving ? 1 : 0;
            }
        }
    }
}
