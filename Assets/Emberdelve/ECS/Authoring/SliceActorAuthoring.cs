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
#if UNITY_EDITOR
    public interface IStartingInventory
    {
        LootGrant[] Read(SliceLoadout preset, System.Action<Object> track);
    }
    public interface ICombatImporter
    {
        BlobAssetReference<CombatProfile> Build(bool enemy, SliceLoadout preset, System.Action<Object> track);
        EquippableKit[] Kits(SliceLoadout owner, System.Action<Object> track);
    }
#endif
    public sealed class SliceActorAuthoring : MonoBehaviour
    {
        public bool Enemy;
        public SliceLoadout Preset;
        public uint ClassId, Weapon;
        public uint[] Skills;
        public float Walk, Sprint, Crouch, Jump, Standing, Low;
        public float Windup, Cycle;
        public int Hp;
        public float Radius = .34f, Step = .32f, Slope = 52f, Snap = .33f;

#if UNITY_EDITOR
        private sealed class ActorBaker : Baker<SliceActorAuthoring>
        {
            private BlobAssetReference<Collider> Capsule(float radius, float height, bool fallen = false)
            {
                var filter = CollisionMatrix.For(CollisionLayers.Body);
                // The corpse still settles on the floor, without obstructing a living actor or a projectile.
                if (fallen) filter.CollidesWith = (uint)CollisionLayers.World;
                var blob = Unity.Physics.CapsuleCollider.Create(new CapsuleGeometry
                {
                    Radius = radius, Vertex0 = new float3(0, radius, 0), Vertex1 = new float3(0, height - radius, 0)
                }, filter);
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
                var types = UnityEditor.TypeCache.GetTypesDerivedFrom<ICombatImporter>();
                if (types.Count != 1) throw new System.InvalidOperationException("Combat importer required");
                var loader = (ICombatImporter)System.Activator.CreateInstance(types[0]);
                var combat = loader.Build(a.Enemy, a.Preset, asset => DependsOn(asset));
                AddBlobAsset(ref combat, out _);
                ref var profile = ref combat.Value;
                using var builder = new BlobBuilder(Allocator.Temp);
                ref var cls = ref builder.ConstructRoot<CharacterClassBlob>();
                cls.ContentId = a.ClassId;
                cls.moveSpeed = a.Enemy ? a.Walk : profile.Ground.Walk;
                cls.sprintSpeed = a.Enemy ? a.Sprint : profile.Ground.Sprint;
                cls.crouchSpeed = a.Enemy ? a.Crouch : profile.Ground.Crouch;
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
                    Standing = Capsule(a.Radius, a.Standing), Crouching = Capsule(a.Radius, a.Low),
                    Fallen = Capsule(a.Radius, a.Low, fallen: true)
                };
                AddComponent(entity, tuning);
                AddSharedComponent(entity, new PhysicsWorldIndex());
                AddComponent(entity, new PhysicsCollider { Value = tuning.Standing });
                var stats = profile.Stats;
                AddComponent(entity, new CombatKitRef { Value = combat });
                AddComponent(entity, stats);
                AddComponent(entity, new Health { Max = stats.MaxHealth, Value = stats.MaxHealth });
                AddComponent(entity, new Mana { Max = stats.MaxMana, Value = stats.MaxMana });
                AddComponent<Dead>(entity);
                SetComponentEnabled<Dead>(entity, false);
                AddComponent<GuardState>(entity);
                AddComponent<HitReaction>(entity);
                AddComponent<RiposteWindow>(entity);
                AddBuffer<GuardHistory>(entity);
                AddBuffer<StatModifier>(entity);
                AddBuffer<StatsDirty>(entity);
                AddBuffer<SpendMana>(entity);
                AddBuffer<MoveImpulse>(entity);
                AddBuffer<ParryEvent>(entity);
                AddBuffer<ReactionRequest>(entity);
                AddBuffer<ApplyStatus>(entity);
                AddBuffer<StatusEffect>(entity);
                AddBuffer<ActionIntent>(entity);
                var volumes = AddBuffer<HitVolume>(entity);
                // HitVolumeLayout.EnsureHumanoid, in actor space.
                void CapsuleZone(Core.HitLocation zone, float x, float lo, float hi, float radius) =>
                    volumes.Add(new HitVolume { Zone = zone, A = new float3(x, lo, 0), B = new float3(x, hi, 0), Radius = radius });
                CapsuleZone(Core.HitLocation.Head, 0, 1.85f, 1.85f, .24f);
                CapsuleZone(Core.HitLocation.Body, 0, 1, 1.45f, .33f);
                for (int i = -1; i <= 1; i += 2)
                {
                    CapsuleZone(Core.HitLocation.Arms, .43f*i, 1.05f, 1.45f, .10f);
                    CapsuleZone(Core.HitLocation.Legs, .16f*i, .50f, .80f, .13f);
                    CapsuleZone(Core.HitLocation.Feet, .16f*i, .12f, .25f, .12f);
                }
                AddComponent(entity, new ViewPrefabId { Value = a.Enemy ? 2 : a.Preset == SliceLoadout.Archer ? 3 : 1 });
                AddComponent(entity, new ClassRef { Id = a.ClassId });
                AddComponent<MovementStats>(entity);
                AddComponent<MoveState>(entity);
                AddComponent<MoveParams>(entity);
                AddComponent<LookAngles>(entity);
                AddComponent<FloorResident>(entity);
                AddComponent<FootstepPhase>(entity);
                AddBuffer<CueEvent>(entity);
                AddBuffer<DamageEvent>(entity);
                AddBuffer<ProjectileState>(entity);
                AddBuffer<ProjectileHit>(entity);
                AddBuffer<MeleeContact>(entity);
                if (a.Enemy)
                {
                    AddComponent<EnemyTag>(entity);
                    AddComponent<AttackChoice>(entity);
                    AddBuffer<HitCandidate>(entity);
                    AddComponent<Steering>(entity);
                    AddComponent(entity, new PlayerIdentity { Value = -1 });
                    return;
                }
                if (a.Preset == SliceLoadout.Warrior || a.Preset == SliceLoadout.Archer)
                {
                    var kits = AddBuffer<EquippableKit>(entity);
                    foreach (var entry in loader.Kits(a.Preset, asset => DependsOn(asset)))
                    {
                        var kit = entry;
                        AddBlobAsset(ref kit.Value, out _);
                        kits.Add(kit);
                    }
                }
                AddComponent<FloorChanges>(entity);
                AddComponent<RaidSnapshot>(entity);
                AddComponent<PlayerCommand>(entity);
                AddComponent<InputLocked>(entity);
                AddComponent<PlayerIdentity>(entity);
                AddComponent<PartyMember>(entity);
                AddComponent<ComboState>(entity);
                AddComponent<SwingWindow>(entity);
                AddComponent<DrawState>(entity);
                AddComponent<SkillCast>(entity);
                AddComponent(entity, new AmmoState { Loaded = profile.Magazine, Reserve = profile.Reserve });
                AddBuffer<FireRequest>(entity);
                AddBuffer<StrikeStop>(entity);
                var timers = AddBuffer<Cooldown>(entity);
                for (int i = 0; i < profile.Abilities.Length; i++) timers.Add(default);
                AddComponent(entity, new WeaponState { Unshielded = !profile.HasShield });
                AddBuffer<HitCandidate>(entity);
                AddBuffer<SkillSlot>(entity);
                AddComponent(entity, new ContainerInfo { Kind = ContainerKind.Bag, Width = 10, Height = 5 });
                AddComponent<InventoryVersion>(entity);
                AddBuffer<InventoryItem>(entity);
                AddBuffer<ItemAffix>(entity);
                AddComponent<InteractionTarget>(entity);
                AddComponent<HoldProgress>(entity);
                AddBuffer<InteractionDone>(entity);
                AddComponent<ContainerAccess>(entity);
                AddBuffer<SearchProgress>(entity);
                AddBuffer<RevealedAffix>(entity);
                AddBuffer<NearbyLoot>(entity);
                AddBuffer<EquipmentSlotRef>(entity);
                AddBuffer<BeltSlot>(entity);
                AddComponent<EquipmentRevision>(entity);
                AddComponent<ActiveWeapon>(entity);
                AddComponent<GuardShapeRef>(entity);
                AddComponent<ConsumableUse>(entity);
                AddComponent<UtilityAppearance>(entity);
                AddBuffer<HealOverTime>(entity);
                AddBuffer<UseOrder>(entity);
                AddBuffer<UseDebit>(entity);
                var sources = UnityEditor.TypeCache.GetTypesDerivedFrom<IStartingInventory>();
                if (sources.Count != 1) throw new System.InvalidOperationException("Inventory importer required");
                var items = (IStartingInventory)System.Activator.CreateInstance(sources[0]);
                var grants = AddBuffer<LootGrant>(entity);
                foreach (var grant in items.Read(a.Preset, asset => DependsOn(asset))) grants.Add(grant);
            }
        }
#endif
    }
}
