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
                        WorldAudio.AtPoint(WorldSound.Jump,point,.6f,1);
                    if (motion.ValueRO.LandingTicks > local.Landing)
                        WorldAudio.AtPoint(WorldSound.Land,point,.62f,1);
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
                float stride = motion.ValueRO.Crouched ? .72f : 1.55f;
                if (local.Distance < stride) continue;
                local.Distance -= stride;
                WorldAudio.AtPoint(motion.ValueRO.Surface == 2 ? WorldSound.StepWood : WorldSound.Step,
                    point, motion.ValueRO.Crouched ? .22f : .45f, 1);
            }
        }
    }
}
