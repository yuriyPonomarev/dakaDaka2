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
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [BurstCompile, UpdateInGroup(typeof(CommandStage))]
    public partial struct SteeringSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Patrol a short lane between the two duellists. The client only interpolates this ghost.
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
