using Emberdelve.Components;
using Unity.CharacterController;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;
using Collider = Unity.Physics.Collider;

namespace Emberdelve.Authoring
{
    // Only the scene builder reads legacy ScriptableObjects. Both worlds bake identical shapes.
    public sealed class SliceActorAuthoring : MonoBehaviour
    {
        public bool Enemy;
        public uint ClassId, Weapon;
        public uint[] Skills;
        public float Walk, Sprint, Crouch, Jump, Standing, Low;
        public float Windup, Cycle;
        public int Hp;
        public float Radius = .34f, Step = .32f, Slope = 52f, Snap = .33f;

        private sealed class ActorBaker : Baker<SliceActorAuthoring>
        {
            private BlobAssetReference<Collider> Capsule(float radius, float height)
            {
                var blob = Unity.Physics.CapsuleCollider.Create(new CapsuleGeometry
                {
                    Radius = radius, Vertex0 = new float3(0, radius, 0), Vertex1 = new float3(0, height - radius, 0)
                }, CollisionMatrix.For(CollisionLayers.Body));
                AddBlobAsset(ref blob, out _);
                return blob;
            }

            public override void Bake(SliceActorAuthoring a)
            {
                var props = AuthoringKinematicCharacterProperties.GetDefault();
                props.InterpolatePosition = props.InterpolateRotation = false;
                props.MaxGroundedSlopeAngle = a.Slope;
                props.GroundSnappingDistance = a.Snap;
                props.SnapToGround = true;
                KinematicCharacterUtilities.BakeCharacter(this, a, props);
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                var steps = BasicStepAndSlopeHandlingParameters.GetDefault();
                steps.StepHandling = true;
                steps.MaxStepHeight = a.Step;
                steps.CharacterWidthForStepGroundingCheck = 2 * a.Radius;
                using var builder = new BlobBuilder(Allocator.Temp);
                ref var cls = ref builder.ConstructRoot<CharacterClassBlob>();
                cls.ContentId = a.ClassId;
                cls.moveSpeed = a.Walk;
                cls.sprintSpeed = a.Sprint;
                cls.crouchSpeed = a.Crouch;
                cls.jumpHeight = a.Jump;
                cls.standHeight = a.Standing;
                cls.crouchHeight = a.Low;
                cls.maxHealth = a.Hp;
                cls.primaryWeapon = a.Weapon;
                var skills = builder.Allocate(ref cls.activeSkills, a.Skills.Length);
                for (int i = 0; i < skills.Length; ++i) skills[i] = a.Skills[i];
                var blob = builder.CreateBlobAssetReference<CharacterClassBlob>(Allocator.Persistent);
                AddBlobAsset(ref blob, out _);
                var tuning = new CharacterTuning
                {
                    Class = blob, Steps = steps, Gravity = -19f, Acceleration = 11f,
                    Standing = Capsule(a.Radius, a.Standing), Crouching = Capsule(a.Radius, a.Low)
                };
                AddComponent(entity, tuning);
                AddSharedComponent(entity, new PhysicsWorldIndex());
                AddComponent(entity, new PhysicsCollider { Value = tuning.Standing });
                AddComponent(entity, new Health { Max = a.Hp, Value = a.Hp });
                AddComponent(entity, new ViewPrefabId { Value = a.Enemy ? 2 : 1 });
                AddComponent(entity, new ClassRef { Id = a.ClassId });
                AddComponent<MovementStats>(entity);
                AddComponent<MoveState>(entity);
                AddComponent<MoveParams>(entity);
                AddComponent<LookAngles>(entity);
                AddComponent<FootstepPhase>(entity);
                AddBuffer<CueEvent>(entity);
                AddBuffer<DamageEvent>(entity);
                if (a.Enemy)
                {
                    AddComponent<EnemyTag>(entity);
                    AddComponent<Steering>(entity);
                    AddComponent(entity, new PlayerIdentity { Value = -1 });
                    return;
                }
                AddComponent<PlayerCommand>(entity);
                AddComponent<InputLocked>(entity);
                AddComponent<PlayerIdentity>(entity);
                AddComponent<PartyMember>(entity);
                AddComponent(entity, new StrikeTuning
                {
                    ContactTick = (int)math.round(a.Windup * SliceRoom.Hz),
                    ReadyTick = (int)math.ceil(a.Cycle * SliceRoom.Hz)
                });
                AddComponent<WeaponState>(entity);
                AddBuffer<HitCandidate>(entity);
                AddBuffer<SkillSlot>(entity);
                AddBuffer<LootGrant>(entity);
            }
        }
    }
}
