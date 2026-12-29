using Emberdelve.Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace Emberdelve.Simulation.World
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [BurstCompile, UpdateInGroup(typeof(MovementStage), OrderLast = true)]
    public partial struct ColliderStateSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (door, shape) in SystemAPI.Query<RefRO<DoorShape>, RefRW<PhysicsCollider>>())
                shape.ValueRW.Value = door.ValueRO.Open ? default : door.ValueRO.Closed;
            if (!SystemAPI.TryGetSingleton<FloorShapes>(out var shapes)) return;
            FloorChanges snapshot = default;
            if (state.WorldUnmanaged.IsServer())
            {
                foreach (var changes in SystemAPI.Query<RefRO<FloorChanges>>())
                { snapshot = changes.ValueRO; break; }
            }
            else
            {
                foreach (var changes in SystemAPI.Query<RefRO<FloorChanges>>().WithAll<GhostOwnerIsLocal>())
                    snapshot = changes.ValueRO;
            }
            // During descent the owner may still have the previous floor's snapshot.
            if (!SystemAPI.TryGetSingleton<FloorBuilt>(out var built) || snapshot.Layout != built.Fingerprint) return;
            foreach (var (prop,status,collider) in SystemAPI.Query<RefRO<FloorProp>,RefRW<PropState>,RefRW<PhysicsCollider>>())
            {
                int i = prop.ValueRO.Index;
                bool changed = prop.ValueRO.Kind switch
                {
                    PropKind.Door or PropKind.Lever or PropKind.Passage => (snapshot.Doors & (1ul << i)) != 0,
                    PropKind.Barrel => status.ValueRO.Changed || snapshot.IsBroken(i),
                    PropKind.Lamp => (snapshot.Dark & (1u << i)) != 0,
                    _ => false
                };
                if (status.ValueRO.Changed == changed) continue;
                status.ValueRW.Changed = changed;
                if (prop.ValueRO.Kind == PropKind.Door)
                    collider.ValueRW.Value = changed ? shapes.Jamb : shapes.Door;
                if (prop.ValueRO.Kind == PropKind.Passage)
                    collider.ValueRW.Value = changed ? default : shapes.Passage;
                if (prop.ValueRO.Kind == PropKind.Lever)
                    collider.ValueRW.Value = changed ? default : shapes.Lever;
                if (prop.ValueRO.Kind == PropKind.Barrel)
                    collider.ValueRW.Value = default;
            }
        }
    }

    internal static class MeleeSpacing
    {
        // If a raised shield is already inside the axeman's swing, make room for the
        // short sweep before committing. Other enemies keep their usual close attacks.
        public static float Minimum(Rules.CryptPostPlan.Kind kind, in GuardState guard)
        {
            if (kind == Rules.CryptPostPlan.Kind.Widow) return 1.05f;
            return kind == Rules.CryptPostPlan.Kind.Axeman && guard.Shield && guard.Raised.IsValid ? 1.46f : 0f;
        }

        public static float3 Backstep(CollisionWorld world, float3 position, float3 aim, float room)
        {
            float3 back = -math.normalizesafe(aim);
            float3 side = math.cross(math.up(),back);
            // Prefer a straight step, then try the two diagonals. Use the actual
            // floor and walls here because the step can be shorter than a grid cell.
            for (int i = 0; i < 3; ++i)
            {
                float3 dir = i == 0 ? back : math.normalizesafe(back+(i == 1 ? side : -side));
                if (world.SphereCast(position+math.up()*.85f,.33f,dir,room,Sight.Level)) continue;
                float3 end = position+dir*room;
                if (world.CastRay(new RaycastInput { Start = end+math.up()*.25f,
                    End = end-math.up()*.25f, Filter = Sight.Level },out var hit) && hit.SurfaceNormal.y > .7f) return dir;
            }
            return default;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [BurstCompile, UpdateInGroup(typeof(CommandStage))]
    public partial struct SteeringSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (SystemAPI.TryGetSingleton<SliceRoom>(out var room) && room.FreezeEnemies)
            {
                foreach (var movement in SystemAPI.Query<RefRW<Steering>>().WithAll<EnemyTag>())
                    movement.ValueRW = default;
                return;
            }
#endif
            if (SystemAPI.TryGetSingleton<NavGrid>(out var grid))
            {
                var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
                foreach (var (pose, steer, hp, path, focus, attack, brain, actor) in SystemAPI.Query<RefRW<LocalTransform>,
                    RefRW<Steering>, RefRO<Health>, DynamicBuffer<PathStep>, RefRO<AggroTarget>, RefRO<AttackChoice>, RefRO<EnemyBrain>>().WithEntityAccess())
                {
                    var dir = FloorNavigation.Follow(grid,pose.ValueRO.Position,path);
                    bool hunting = focus.ValueRO.Actor != Entity.Null;
                    var mind = brain.ValueRO;
                    var stats = mind.Stats;
                    var aim = hunting && !mind.Retreating ? focus.ValueRO.Position-pose.ValueRO.Position : dir;
                    aim.y = 0;
                    bool idle = hp.ValueRO.Value <= 0 || attack.ValueRO.Dormant || attack.ValueRO.Wake > 0;
                    var swing = attack.ValueRO;
                    bool striking = !stats.Ranged && swing.InSwing(now);
                    float speed = hunting ? stats.Chase : stats.Patrol;
                    if (mind.Retreating && stats.Ranged && math.distance(pose.ValueRO.Position.xz,focus.ValueRO.Position.xz) >= stats.Flee)
                        speed = math.max(stats.Patrol,speed*.6f);
                    bool close = stats.Ranged ? !mind.Approaching : math.lengthsq(aim) < stats.Reach*stats.Reach*.5625f;
                    if (idle || striking || swing.Windup > 0 || (hunting && !mind.Retreating &&
                        (stats.Alarm > 0 || (close && focus.ValueRO.Visible)))) dir = default;
                    if (!idle && !striking && swing.Windup == 0 && hunting && focus.ValueRO.Visible &&
                        (stats.Kind == Rules.CryptPostPlan.Kind.Widow || stats.Kind == Rules.CryptPostPlan.Kind.Axeman) &&
                        SystemAPI.HasComponent<LocalTransform>(focus.ValueRO.Actor))
                    {
                        // The perception position can be six ticks old. Brake against the
                        // live target and leave a small margin inside the attack's range.
                        aim = SystemAPI.GetComponent<LocalTransform>(focus.ValueRO.Actor).Position-pose.ValueRO.Position;
                        aim.y = 0;
                        float distance = math.length(aim);
                        var guard = SystemAPI.HasComponent<GuardState>(focus.ValueRO.Actor)
                            ? SystemAPI.GetComponent<GuardState>(focus.ValueRO.Actor) : default;
                        float minimum = MeleeSpacing.Minimum(stats.Kind,guard);
                        bool axe = stats.Kind == Rules.CryptPostPlan.Kind.Axeman;
                        float stop = axe ? stats.Reach*.75f : stats.Reach-.04f;
                        if (distance > stop) speed = math.min(speed,(distance-stop)*SliceRoom.Hz);
                        else dir = default;
                        if (distance < minimum && distance > .001f)
                        {
                            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
                            dir = MeleeSpacing.Backstep(world,pose.ValueRO.Position,aim,stop-distance);
                            speed = math.min(axe ? stats.Chase : stats.Patrol,(stop-distance)*SliceRoom.Hz);
                        }
                    }
                    Entity pass = Entity.Null;
                    if (!idle && striking && !swing.Recoil.IsValid)
                    {
                        aim = swing.Direction;
                        int age = now.TicksSince(swing.Swing);
                        ref var step = ref SystemAPI.GetComponent<CombatKitRef>(actor).Value.Value.Steps[swing.Variant];
                        if (step.PassThrough && age <= swing.Anticipation+swing.Active) pass = swing.Victim;
                        if ((uint)age < (uint)step.Travel.Length && SystemAPI.GetComponent<HitReaction>(actor).Kind < 2)
                        {
                            float travel = step.Travel[age]-(age > 0 ? step.Travel[age-1] : 0);
                            if (!step.PassThrough && SystemAPI.HasComponent<LocalTransform>(swing.Victim))
                            {
                                var delta = SystemAPI.GetComponent<LocalTransform>(swing.Victim).Position-pose.ValueRO.Position;
                                travel = math.min(travel,math.dot(delta,aim)-step.TravelStop);
                            }
                            if (travel > .0001f) SystemAPI.GetBuffer<MoveImpulse>(actor).Add(new MoveImpulse { Delta = aim*travel });
                        }
                    }
                    steer.ValueRW = new Steering { Direction = dir, Speed = speed, PassTarget = pass };
                    if (!idle && math.lengthsq(aim) > .001f)
                    {
                        float3 facing = math.forward(pose.ValueRO.Rotation);
                        float yaw = math.atan2(facing.x,facing.z);
                        float turn = math.atan2(aim.x,aim.z)-yaw;
                        turn -= 2*math.PI*math.round(turn/(2*math.PI));
                        pose.ValueRW.Rotation = quaternion.RotateY(yaw+(striking && swing.Committed ? turn : math.clamp(turn,-stats.Turn,stats.Turn)));
                    }
                }
                return;
            }
            // Training room only.
            foreach (var (pose, steer, hp) in SystemAPI.Query<RefRW<LocalTransform>, RefRW<Steering>, RefRO<Health>>()
                         .WithAll<EnemyTag, Simulate>())
            {
                float x = pose.ValueRO.Position.x;
                float side = x > .34f ? -1 : x < -.34f || steer.ValueRO.Direction.x == 0 ? 1 : steer.ValueRO.Direction.x;
                steer.ValueRW.Direction = hp.ValueRO.Value > 0 ? new float3(side, 0, 0) : default;
                pose.ValueRW.Rotation = quaternion.RotateY(side * math.PI * .5f);
            }
        }
    }
}
