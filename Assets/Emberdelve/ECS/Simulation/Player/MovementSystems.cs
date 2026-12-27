using Emberdelve.Components;
using Emberdelve.Stats;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace Emberdelve.Simulation.Player
{
    [BurstCompile, UpdateInGroup(typeof(MovementStage), OrderFirst = true)]
    public partial struct StatRecalcSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (tuning, stats) in SystemAPI.Query<RefRO<CharacterTuning>, RefRW<MovementStats>>().WithAll<Simulate>())
            {
                ref var cls = ref tuning.ValueRO.Class.Value;
                stats.ValueRW = new MovementStats { Walk = cls.moveSpeed, Sprint = cls.sprintSpeed, Crouch = cls.crouchSpeed };
            }
        }
    }

    [BurstCompile, UpdateInGroup(typeof(MovementStage)), UpdateAfter(typeof(StatRecalcSystem))]
    public partial struct MoveParamsSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            foreach (var (cmd, stats, tuning, motion, pose, shape, output) in
                SystemAPI.Query<RefRO<PlayerCommand>, RefRO<MovementStats>, RefRO<CharacterTuning>, RefRO<MoveState>,
                    RefRO<LocalTransform>, RefRW<PhysicsCollider>, RefRW<MoveParams>>().WithAll<Simulate>())
            {
                var input = cmd.ValueRO;
                ref var cls = ref tuning.ValueRO.Class.Value;
                bool low = motion.ValueRO.Crouched;
                if (input.Crouch.IsSet)
                {
                    float3 feet = pose.ValueRO.Position;
                    if (!low || !world.CheckCapsule(feet + math.up() * (cls.crouchHeight - .3f),
                            feet + math.up() * (cls.standHeight - .32f), .31f,
                            new CollisionFilter { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)CollisionLayers.World }))
                        low = !low;
                }
                shape.ValueRW.Value = low ? tuning.ValueRO.Crouching : tuning.ValueRO.Standing;
                float2 axes = input.Move;
                float speed = low ? stats.ValueRO.Crouch : input.Sprint ? stats.ValueRO.Sprint : stats.ValueRO.Walk;
                float3 local = math.lengthsq(axes) > .01f ? math.normalizesafe(new float3(axes.x, 0, axes.y)) : default;
                output.ValueRW = new MoveParams
                {
                    Speed = speed * MovementModifierRules.BackwardFactor(axes.x, axes.y),
                    Direction = math.rotate(quaternion.RotateY(math.radians(input.Aim.x)), local),
                    Jump = input.Jump.IsSet && !low, Crouch = low
                };
            }
            foreach (var (steer, stats, output) in SystemAPI.Query<RefRO<Steering>, RefRO<MovementStats>, RefRW<MoveParams>>()
                         .WithAll<Simulate>())
                output.ValueRW = new MoveParams { Direction = steer.ValueRO.Direction, Speed = stats.ValueRO.Walk };
        }
    }

    [BurstCompile, UpdateInGroup(typeof(AimStage))]
    public partial struct LookSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (cmd, angles, pose) in SystemAPI.Query<RefRO<PlayerCommand>, RefRW<LookAngles>, RefRW<LocalTransform>>()
                         .WithAll<Simulate>())
            {
                angles.ValueRW.Degrees = cmd.ValueRO.Aim;
                pose.ValueRW.Rotation = quaternion.RotateY(math.radians(cmd.ValueRO.Aim.x));
            }
        }
    }
}
