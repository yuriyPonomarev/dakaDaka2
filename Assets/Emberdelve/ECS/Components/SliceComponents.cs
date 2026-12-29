using System.Collections.Generic;
using Unity.CharacterController;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;

namespace Emberdelve.Components
{
    // Worlds without a raid room never run this simulation.
    public struct SliceRoom : IComponentData
    {
        public Entity Player, Enemy;
        public bool FreezeEnemies;
        public const int Protocol = 22, Hz = 90, History = 32;
    }

    public struct PlayerCommand : IInputComponentData
    {
        public float2 Move, Aim;
        public bool Sprint, Guard, Interact, AttackHeld, CancelDraw;
        // A belt selection is persistent. The server verifies ownership and the actual pocket.
        public ulong BeltWeapon;
        public InputEvent Jump, Crouch, Attack, Release, Swap, WeaponOne, WeaponTwo, ChangeUtility, Offhand, Reload, FirstSkill, SecondSkill;
    }

    public struct ObserverClient : IComponentData { }
    public struct InputLocked : IComponentData, IEnableableComponent { }
    public struct SliceControl : IComponentData
    {
        public PlayerCommand Next;
        public bool Automated, Locked, BagOpen, LootOpen, EffectsOpen, FreeCamera;
        // Client focus and selection only. The server validates the stack on every use.
        public int Wheel;
        public int2 Sectors;
        public ulong HeldUid;
        public uint HeldItem;
        public bool UseHeld, ChangeUtility;
        public int Preset;
        public uint Skills;
        public float2 Aim;
    }
    public struct LookAngles : IComponentData
    {
        [GhostField(Quantization = 100)] public float2 Degrees;
    }
    public struct MoveState : IComponentData
    {
        [GhostField] public bool Crouched;
        [GhostField(Quantization = 1000)] public float2 Planar;
        [GhostField(Quantization = 1000)] public float2 Drive;
        public readonly float Speed => math.length(Planar);
        [GhostField] public int AirTicks;
        [GhostField] public int LandingTicks;
        [GhostField] public bool HardLanding;
        [GhostField] public int JumpCooldown;
        [GhostField] public byte Surface;
    }
    public struct MoveParams : IComponentData
    {
        public float3 Direction;
        public float Speed;
        public bool Jump, Crouch;
        public Entity PassTarget;
    }
    public struct DoorShape : IComponentData
    {
        public BlobAssetReference<Collider> Closed;
        public bool Open;
    }
    public struct MovementStats : IComponentData { public float Walk, Sprint, Crouch; }
    public struct CharacterTuning : IComponentData
    {
        public BasicStepAndSlopeHandlingParameters Steps;
        public BlobAssetReference<CharacterClassBlob> Class;
        public BlobAssetReference<Collider> Standing, Crouching, Fallen;
        public float Gravity, Acceleration;
    }
    public struct ClassRef : IComponentData { [GhostField] public uint Id; }
    public struct PlayerIdentity : IComponentData { [GhostField] public int Value; }
    public struct PartyMember : IComponentData { [GhostField] public int Slot; }
    public struct EnemyTag : IComponentData { }
    public struct Steering : IComponentData { public float3 Direction; public float Speed; public Entity PassTarget; }
    public struct ViewPrefabId : IComponentData
    {
        [GhostField] public int Value;
        // 1 and 3 are player rigs. The training dummy still uses 2.
        public static int Monster(Rules.CryptPostPlan.Kind kind) => 3+(int)kind;
        public static Rules.CryptPostPlan.Kind Role(int id) =>
            id > 3 ? (Rules.CryptPostPlan.Kind)(id-3) : Rules.CryptPostPlan.Kind.None;
    }
    public struct ViewId : ICleanupComponentData { public int Value; }
    public struct FootstepPhase : IComponentData
    {
        public float Distance;
        public float3 Previous;
        public bool Started;
        public int Cooldown, Landing;
        public static float Stride(bool crouched) => crouched ? .72f : 1.55f;
        public static float Gain(bool crouched) => crouched ? .22f : .45f;
        // This type is baked into the player subscene. Its layout must be identical
        // in the baking Editor and the Player. Only the writes in FootstepSystem are conditional.
        public int Requests, JumpRequests, LandingRequests;
        public float LastGain;
    }
    public struct Health : IComponentData
    {
        [GhostField] public float Value;
        [GhostField] public float Max;
        [GhostField] public NetworkTick Hurt;
    }
    public struct SkillSlot : IBufferElementData { [GhostField] public uint Skill; }
    // Local contact history must survive prediction rollback, including a snapshot that
    // reaches the owner before it has predicted the first full tick of an attack.
    public struct SwingWindow : IComponentData
    {
        public int Ordinal;
        public bool Open;

        public bool Observe(in WeaponState swing)
        {
            if (swing.Phase == AttackPhase.Idle) Open = false;
            if (swing.Phase != AttackPhase.Windup && swing.Phase != AttackPhase.Active) return false;
            if (Open && Ordinal == swing.Swings) return false;
            Ordinal = swing.Swings;
            Open = true;
            return true;
        }
    }
    public struct WeaponState : IComponentData
    {
        [GhostField] public NetworkTick Started;
        [GhostField] public uint Weapon;
        [GhostField] public int Set;
        [GhostField] public int Swings;
        [GhostField] public int Step;
        [GhostField] public AttackPhase Phase;
        [GhostField] public NetworkTick Stopped;
        [GhostField] public NetworkTick FirstMeleeHit;
        [GhostField] public NetworkTick ConfirmedHit;
        [GhostField] public Core.HitLocation HitZone;
        [GhostField] public bool Unshielded;
    }
    public struct HitCandidate : IBufferElementData
    {
        public Entity Target;
        public NetworkTick Tick, BodyTick;
        public float3 Point, Start, End, Defender;
        public float Radius;
        public Core.HitLocation Zone;
        public DamagePayload Payload;
        public int Arrow;
    }
    public struct DamageEvent : IBufferElementData
    {
        public int Source;
        public float Amount;
        public Core.HitLocation Zone;
        public bool Healing, Blocked;
        public NetworkTick Tick;
        public float3 Point;
    }

    public struct RoomLoadout : IBufferElementData { public Entity Prefab; }
    public struct FloorReady : IBufferElementData { public Entity Connection; public FloorAdmissionRpc Request; }
    public struct SpawnRequest : IBufferElementData { public Entity Connection; public int Id, Slot, Preset; }
    public struct RosterChange : IBufferElementData
    {
        public Entity Actor;
        public int Player, Slot;
        public bool Joined, Bot;
    }
    public struct ConnectionState : ICleanupComponentData
    {
        public Entity Character;
        public int Player, Slot, Preset, Floor;
        public uint Skills;
        public uint LastIntent;
        public NetworkTick LastRequest;
    }
    public struct SliceMetrics : IComponentData
    {
        public int Swings, SnapshotSwings, HistoricHits, Contacts, Applied, Replayed, Rejected;
        public uint LargestDelay;
        public int Blocks, Arrows, Neutral, Kills, WallHits, Casts;
        public float TotalDamage;
    }

    [GhostComponentVariation(typeof(KinematicCharacterBody), "DakaDaka body")]
    [GhostComponent]
    public struct CharacterBodyVariant
    {
        [GhostField(Quantization = 1000)] public float3 RelativeVelocity;
        [GhostField] public bool IsGrounded;
        [GhostField] public Entity ParentEntity;
        [GhostField(Quantization = 1000)] public float3 ParentLocalAnchorPoint;
    }

    public partial class CharacterVariants : DefaultVariantSystemBase
    {
        protected override void RegisterDefaultVariants(Dictionary<ComponentType, Rule> variants)
        {
            variants.Add(ComponentType.ReadWrite<KinematicCharacterBody>(), Rule.ForAll(typeof(CharacterBodyVariant)));
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PredictedFixedStepSimulationSystemGroup), OrderFirst = true)]
    public partial class CommandStage : ComponentSystemGroup { }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PredictedFixedStepSimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(CommandStage))]
    public partial class MovementStage : ComponentSystemGroup { }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(PredictedFixedStepSimulationSystemGroup))]
    public partial class AimStage : ComponentSystemGroup { }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(AimStage))]
    public partial class StrikeStage : ComponentSystemGroup { }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(GhostSimulationSystemGroup))]
    public partial class AdmissionStage : ComponentSystemGroup { }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(AdmissionStage))]
    public partial class SpawnStage : ComponentSystemGroup { }
}
