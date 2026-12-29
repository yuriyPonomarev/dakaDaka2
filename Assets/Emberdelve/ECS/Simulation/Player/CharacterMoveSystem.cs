using Emberdelve.Components;
using Emberdelve.Stats;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.CharacterController;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using Kcc = Unity.CharacterController.KinematicCharacterUtilities;

namespace Emberdelve.Simulation.Player
{
    // Netcode moves the whole physics group (including AfterPhysics) under predicted fixed step.
    [BurstCompile, UpdateInGroup(typeof(KinematicCharacterPhysicsUpdateGroup))]
    public partial struct CharacterMoveSystem : ISystem
    {
        private KinematicCharacterUpdateContext _context;

        public void OnCreate(ref SystemState state)
        {
            _context.OnSystemCreate(ref state);
            state.RequireForUpdate<SliceRoom>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.TryGetSingleton<FloorTransit>(out var travel) && travel.Active)
            {
                foreach (var body in SystemAPI.Query<RefRW<KinematicCharacterBody>>().WithAll<PartyMember,Simulate>())
                {
                    body.ValueRW.RelativeVelocity = float3.zero;
                    body.ValueRW.IsGrounded = false;
                }
            }
            _context.OnSystemUpdate(ref state, SystemAPI.Time, SystemAPI.GetSingleton<PhysicsWorldSingleton>());
            state.Dependency = new MoveJob { Context = _context }.Schedule(state.Dependency);
        }

        [BurstCompile, WithAll(typeof(Simulate))]
        private partial struct MoveJob : IJobEntity, IJobEntityChunkBeginEnd
        {
            public KinematicCharacterUpdateContext Context;
            public bool OnChunkBegin(in ArchetypeChunk chunk, int index, bool useMask, in v128 mask)
            {
                Context.EnsureCreationOfTmpCollections();
                return true;
            }
            public void OnChunkEnd(in ArchetypeChunk chunk, int index, bool useMask, in v128 mask, bool executed) { }

            public void Execute(Entity entity, RefRW<LocalTransform> pose, RefRW<KinematicCharacterProperties> props,
                RefRW<KinematicCharacterBody> body, RefRW<PhysicsCollider> shape,
                in CharacterTuning tuning, in MoveParams move, ref MoveState motion, DynamicBuffer<MoveImpulse> requests,
                DynamicBuffer<KinematicCharacterHit> hits, DynamicBuffer<StatefulKinematicCharacterHit> states,
                DynamicBuffer<KinematicCharacterDeferredImpulse> impulses, DynamicBuffer<KinematicVelocityProjectionHit> planes)
            {
                var motor = new CharacterMotor
                {
                    Data = new KinematicCharacterDataAccess(entity, pose, props, body, shape, hits, states, impulses, planes)
                };
                var settings = tuning;
                float3 delta = default;
                // A mid-jump death drops onto the floor underneath the loot marker.
                // Discard the final hit's push and any remaining ascent, keeping gravity.
                if (shape.ValueRO.Value == tuning.Fallen)
                    body.ValueRW.RelativeVelocity = math.up() * math.min(0f, body.ValueRO.RelativeVelocity.y);
                else
                    foreach (var request in requests) delta += request.Delta;
                requests.Clear();
                motor.Step(ref settings, ref Context, in move, ref motion, delta);
            }
        }
    }

    internal struct CharacterMotor : IKinematicCharacterProcessor<CharacterTuning>
    {
        public KinematicCharacterDataAccess Data;
        private Entity passTarget;

        public void Step(ref CharacterTuning tuning, ref KinematicCharacterUpdateContext context,
            in MoveParams move, ref MoveState state, float3 delta)
        {
            ref var body = ref Data.CharacterBody.ValueRW;
            ref var position = ref Data.LocalTransform.ValueRW.Position;
            var properties = Data.CharacterProperties.ValueRO;
            var shape = Data.PhysicsCollider.ValueRO;
            float dt = context.Time.DeltaTime;
            passTarget = move.PassTarget;
            float3 before = position;
            Kcc.Update_Initialize(in this, ref tuning, ref context, ref body, Data.CharacterHitsBuffer,
                Data.DeferredImpulsesBuffer, Data.VelocityProjectionHits, dt);
            Kcc.Update_Grounding(in this, ref tuning, ref context, ref body, Data.CharacterEntity, properties,
                shape, Data.LocalTransform.ValueRO, Data.VelocityProjectionHits, Data.CharacterHitsBuffer, ref position);

            state.Crouched = move.Crouch;
            // Legacy PlayerMovement checks a foot sphere before applying gravity. The old
            // controller skin is 3 cm, whereas KCC leaves its contact offset under the feet.
            // Keep the landing bias separate from the actual support used by the motor.
            const float skin = .03f, groundOffset = -.22f;
            float3 probe = position + math.up() * (groundOffset + skin - Kcc.Constants.CollisionOffset);
            bool feetNearGround = body.IsGrounded || context.PhysicsWorld.CollisionWorld.CheckSphere(
                probe, tuning.Steps.CharacterWidthForStepGroundingCheck * .5f,
                new CollisionFilter { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)CollisionLayers.World });
            if (feetNearGround)
            {
                float airTime = state.AirTicks * dt;
                if (airTime > MovementModifierRules.LandingAirTime)
                {
                    // LandingTicks also triggers the landing sound on a normal jump.
                    state.LandingTicks = (int)math.ceil(MovementModifierRules.LandingSlowTime / dt);
                    state.HardLanding = MovementModifierRules.HardLanding(airTime,body.RelativeVelocity.y,
                        tuning.Gravity,tuning.Class.Value.jumpHeight);
                }
                state.AirTicks = 0;
                state.JumpCooldown = math.max(0, state.JumpCooldown - 1);
            }
            else state.AirTicks++;
            bool moving = math.lengthsq(move.Direction) > .01f;
            float target = moving ? move.Speed * (state.LandingTicks > 0 && state.HardLanding ? MovementModifierRules.Landed : 1f) : 0;
            state.LandingTicks = math.max(0, state.LandingTicks - 1);
            // The acceleration integrator follows the allowed input velocity. KCC
            // projects the actual displacement onto each stair and wall separately.
            // Reapplying that projection to the next tick compounds the loss.
            float along = math.dot(state.Drive, move.Direction.xz);
            float carry = math.min(math.length(state.Drive), math.max(0, along) / .9396926f);
            float requested = math.abs(target - carry) > .05f
                ? math.lerp(carry, target, math.saturate(dt * tuning.Acceleration)) : target;
            requested = math.clamp(requested, 0, target);
            // The proximity probe reaches half a metre below the feet. Keep falling at
            // full speed until actual support, including the last part of a jump.
            float vertical = body.IsGrounded && body.RelativeVelocity.y < 0 ? -2f : body.RelativeVelocity.y;
            float3 velocity = move.Direction * requested + delta / dt;
            if (feetNearGround && move.Jump && state.JumpCooldown == 0)
            {
                body.IsGrounded = false;
                vertical = math.sqrt(-2f * tuning.Gravity * tuning.Class.Value.jumpHeight);
                state.JumpCooldown = (int)math.ceil(.2f / dt);
            }
            if (body.IsGrounded)
            {
                float3 normal = body.GroundHit.Normal;
                if (normal.y > .1f) velocity.y = -math.dot(normal, velocity) / normal.y;
                state.Surface = 1;
            }
            else
            {
                velocity.y = math.max(-55f, vertical + tuning.Gravity * dt);
                state.Surface = 0;
            }
            body.RelativeVelocity = velocity;
            Kcc.Update_PreventGroundingFromFutureSlopeChange(in this, ref tuning, ref context, Data.CharacterEntity,
                ref body, properties, shape, in tuning.Steps);
            Kcc.Update_MovementAndDecollisions(in this, ref tuning, ref context, Data.CharacterEntity, ref body,
                properties, shape, Data.LocalTransform.ValueRO, Data.VelocityProjectionHits, Data.CharacterHitsBuffer,
                Data.DeferredImpulsesBuffer, ref position);
            state.Planar = (position.xz-before.xz)/math.max(.00001f,dt);
            state.Drive = move.Direction.xz * requested;
            Kcc.Update_ProcessStatefulCharacterHits(Data.CharacterHitsBuffer, Data.StatefulHitsBuffer);
        }

        public void UpdateGroundingUp(ref CharacterTuning t, ref KinematicCharacterUpdateContext c) =>
            Kcc.Default_UpdateGroundingUp(ref Data.CharacterBody.ValueRW, Data.LocalTransform.ValueRO.Rotation);

        public bool CanCollideWithHit(ref CharacterTuning t, ref KinematicCharacterUpdateContext c, in BasicHit hit) =>
            (passTarget == Entity.Null || hit.Entity != passTarget) && PhysicsUtilities.IsCollidable(hit.Material);

        public bool IsGroundedOnHit(ref CharacterTuning t, ref KinematicCharacterUpdateContext c,
            in BasicHit hit, int evaluation) =>
            Kcc.Default_IsGroundedOnHit(in this, ref t, ref c, Data.CharacterEntity, Data.PhysicsCollider.ValueRO,
                Data.CharacterBody.ValueRO, Data.CharacterProperties.ValueRO, in hit, in t.Steps, evaluation);

        public void OnMovementHit(ref CharacterTuning t, ref KinematicCharacterUpdateContext c,
            ref KinematicCharacterHit hit, ref float3 direction, ref float distance, float3 original, float fraction)
        {
            Kcc.Default_OnMovementHit(in this, ref t, ref c, ref Data.CharacterBody.ValueRW, Data.CharacterEntity,
                Data.CharacterProperties.ValueRO, Data.PhysicsCollider.ValueRO, Data.LocalTransform.ValueRO,
                ref Data.LocalTransform.ValueRW.Position, Data.VelocityProjectionHits, ref hit, ref direction,
                ref distance, original, fraction, t.Steps.StepHandling, t.Steps.MaxStepHeight,
                t.Steps.CharacterWidthForStepGroundingCheck);
        }

        public void OverrideDynamicHitMasses(ref CharacterTuning t, ref KinematicCharacterUpdateContext c,
            ref PhysicsMass mass, ref PhysicsMass other, BasicHit hit) { }

        public void ProjectVelocityOnHits(ref CharacterTuning t, ref KinematicCharacterUpdateContext c, ref float3 velocity,
            ref bool grounded, ref BasicHit ground, in DynamicBuffer<KinematicVelocityProjectionHit> hits, float3 original) =>
            Kcc.Default_ProjectVelocityOnHits(ref velocity, ref grounded, ref ground, in hits, original,
                t.Steps.ConstrainVelocityToGroundPlane, in Data.CharacterBody.ValueRO);
    }
}
