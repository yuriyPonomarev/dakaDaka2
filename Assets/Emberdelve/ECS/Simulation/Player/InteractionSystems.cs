using Unity.Burst;
using Emberdelve.Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace Emberdelve.Simulation.Player
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(StrikeStage))]
    [BurstCompile]
    public partial struct InteractionTargetSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SliceRoom>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
            foreach (var (target, pose, look, move, kit, hp) in SystemAPI.Query<RefRW<InteractionTarget>,
                         RefRO<LocalTransform>, RefRO<LookAngles>, RefRO<MoveState>, RefRO<CombatKitRef>,
                         RefRO<Health>>().WithAll<Simulate>())
            {
                target.ValueRW.Value = Entity.Null;
                if (hp.ValueRO.Value <= 0) continue;
                ref var k = ref kit.ValueRO.Value.Value;
                float3 start = pose.ValueRO.Position + math.up() * (move.ValueRO.Crouched ? k.LowEye : k.Eye);
                float2 aim = look.ValueRO.Degrees;
                float3 forward = math.forward(quaternion.EulerZXY(math.radians(new float3(aim.y,aim.x,0))));
                const float reach = 3f;
                // The first solid wall terminates this ray, even when a chest is within reach behind it.
                var ray = new RaycastInput { Start = start, End = start + forward * reach, Filter = new CollisionFilter
                    { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)(CollisionLayers.World | CollisionLayers.Interact) } };
                if (world.CastRay(ray, out var hit) && SystemAPI.HasComponent<Interactable>(hit.Entity) &&
                    hit.Fraction * reach <= SystemAPI.GetComponent<Interactable>(hit.Entity).Reach)
                    target.ValueRW.Value = hit.Entity;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InteractionStage), OrderFirst = true)]
    [BurstCompile]
    public partial struct InteractionHoldSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (intent, focus, progress, events, hp) in SystemAPI.Query<RefRO<PlayerCommand>,
                         RefRO<InteractionTarget>, RefRW<HoldProgress>, DynamicBuffer<InteractionDone>, RefRO<Health>>())
            {
                var target = focus.ValueRO.Value;
                ref var hold = ref progress.ValueRW;
                if (!intent.ValueRO.Interact || hp.ValueRO.Value <= 0 || !SystemAPI.HasComponent<Interactable>(target))
                {
                    hold = default;
                    continue;
                }
                if (target != hold.Target) hold = new HoldProgress { Target = target };
                if (hold.Completed) continue;
                int required = SystemAPI.GetComponent<Interactable>(target).HoldTicks;
                if (SystemAPI.HasComponent<ChestState>(target) && SystemAPI.GetComponent<ChestState>(target).Open)
                    required = 0;
                if (++hold.Ticks < required) continue;
                hold.Completed = true;
                events.Add(new InteractionDone { Target = target });
            }
        }
    }
}
