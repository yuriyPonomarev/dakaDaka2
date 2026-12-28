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
            foreach (var (prop,status,collider) in SystemAPI.Query<RefRO<FloorProp>,RefRW<PropState>,RefRW<PhysicsCollider>>())
            {
                int i = prop.ValueRO.Index;
                bool changed = prop.ValueRO.Kind switch
                {
                    PropKind.Door => (snapshot.Doors & (1ul << i)) != 0,
                    PropKind.Barrel => (snapshot.Broken & (1u << i)) != 0,
                    PropKind.Lamp => (snapshot.Dark & (1u << i)) != 0,
                    _ => false
                };
                if (status.ValueRO.Changed == changed) continue;
                status.ValueRW.Changed = changed;
                if (prop.ValueRO.Kind == PropKind.Door)
                    collider.ValueRW.Value = changed ? shapes.Jamb : shapes.Door;
                if (prop.ValueRO.Kind == PropKind.Barrel)
                    collider.ValueRW.Value = changed ? default : shapes.Barrel;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [BurstCompile, UpdateInGroup(typeof(CommandStage))]
    public partial struct SteeringSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.TryGetSingleton<NavGrid>(out var grid))
            {
                foreach (var (pose, steer, hp, path, focus, attack, brain) in SystemAPI.Query<RefRW<LocalTransform>,
                    RefRW<Steering>, RefRO<Health>, DynamicBuffer<PathStep>, RefRO<AggroTarget>, RefRO<AttackChoice>, RefRO<EnemyBrain>>())
                {
                    var dir = FloorNavigation.Follow(grid,pose.ValueRO.Position,path);
                    bool hunting = focus.ValueRO.Actor != Entity.Null;
                    var mind = brain.ValueRO;
                    var stats = mind.Stats;
                    var aim = hunting && !mind.Retreating ? focus.ValueRO.Position-pose.ValueRO.Position : dir;
                    aim.y = 0;
                    bool idle = hp.ValueRO.Value <= 0 || attack.ValueRO.Dormant || attack.ValueRO.Wake > 0;
                    bool close = math.lengthsq(aim) < stats.Reach*stats.Reach*(stats.Ranged ? 1 : .5625f);
                    if (idle || attack.ValueRO.Windup > 0 || (hunting && !mind.Retreating &&
                        (stats.Alarm > 0 || (close && focus.ValueRO.Visible)))) dir = default;
                    steer.ValueRW = new Steering { Direction = dir, Speed = hunting ? stats.Chase : stats.Patrol };
                    if (!idle && (attack.ValueRO.Windup == 0 || stats.Ranged) && math.lengthsq(aim) > .001f)
                    {
                        float3 facing = math.forward(pose.ValueRO.Rotation);
                        float yaw = math.atan2(facing.x,facing.z);
                        float turn = math.atan2(aim.x,aim.z)-yaw;
                        turn -= 2*math.PI*math.round(turn/(2*math.PI));
                        pose.ValueRW.Rotation = quaternion.RotateY(yaw+math.clamp(turn,-stats.Turn,stats.Turn));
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
