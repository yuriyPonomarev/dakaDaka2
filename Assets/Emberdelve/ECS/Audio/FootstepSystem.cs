using Emberdelve.Components;
using Emberdelve.Feedback;
using Unity.CharacterController;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace Emberdelve.Audio
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class FootstepSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            if (SystemAPI.HasSingleton<ObserverClient>()) return;
            foreach (var (phase, pose, body, motion) in SystemAPI.Query<RefRW<FootstepPhase>, RefRO<LocalTransform>,
                         RefRO<KinematicCharacterBody>, RefRO<MoveState>>())
            {
                ref var local = ref phase.ValueRW;
                var point = pose.ValueRO.Position;
                float distance = math.distance(local.Previous.xz, point.xz);
                if (local.Started && distance < 1)
                {
                    if (motion.ValueRO.JumpCooldown > local.Cooldown)
                    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        local.JumpRequests++;
#endif
                        WorldAudio.AtPoint(WorldSound.Jump,point,.6f,1);
                    }
                    if (motion.ValueRO.LandingTicks > local.Landing)
                    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        local.LandingRequests++;
#endif
                        WorldAudio.AtPoint(WorldSound.Land,point,.62f,1);
                    }
                }
                local.Cooldown = motion.ValueRO.JumpCooldown;
                local.Landing = motion.ValueRO.LandingTicks;
                local.Previous = point;
                if (!local.Started || !body.ValueRO.IsGrounded || distance >= 1)
                {
                    local.Started = true;
                    local.Distance = 0;
                    continue;
                }
                local.Distance += distance;
                float stride = FootstepPhase.Stride(motion.ValueRO.Crouched);
                if (local.Distance < stride) continue;
                local.Distance -= stride;
                float gain = FootstepPhase.Gain(motion.ValueRO.Crouched);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                local.Requests++;
                local.LastGain = gain;
#endif
                WorldAudio.AtPoint(motion.ValueRO.Surface == 2 ? WorldSound.StepWood : WorldSound.Step, point, gain, 1);
            }
        }
    }
}
