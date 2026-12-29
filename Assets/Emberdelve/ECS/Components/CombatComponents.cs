using Emberdelve.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

namespace Emberdelve.Components
{
    // Immutable local-space paths are sampled by the original geometry implementation at bake time.
    public struct AimEdge { public float3 A, B; }
    public struct EdgeSample { public float3 A, B; public int Tick; }
    public struct WarningSegment { public float3 A, B; public float Travel; }
    public struct SwingStep
    {
        public int Pattern, Windup, ActiveEnd, End, ChainEnd, Recoil, Targets, Window;
        public float Radius, PatternScale, ComboScale, Power;
        public float3 Movement;
        public BlobArray<EdgeSample> Path;
        // Only moving-aim weapons need the original, regularly spaced animation samples.
        public BlobArray<AimEdge> AimGrid;
        public int AimStride;
        public float PitchStep;
        public BlobArray<WarningSegment> Warning;
        public float2 ClipWindow;
        public float BotReach, PropReach;
        public float2 StartBand;
        public int FollowUp;
        public float TravelStop, TravelLength;
        public bool PassThrough;
        public BlobArray<float> Travel;
    }
    public struct AbilitySpec
    {
        public uint Id;
        public int Kind, Cooldown, Count, Targets, Duration, Buff, Slow;
        public float Cost, Distance, Radius, Spread, Damage, Flat, Speed, Gravity, BuffScale, SlowScale;
        public bool UsesBow => Kind == 3 || Kind == 4;

        // A selected slot holds an ID, not a cooldown index. Training and
        // uncustomized loadouts retain their weapon/class-specific defaults.
        public static int IndexForSlot(ref CombatProfile kit, DynamicBuffer<SkillSlot> selected, int slot, bool ranged)
        {
            if (selected.Length != 4)
                return kit.Preset == SliceLoadout.Archer || (kit.Preset == SliceLoadout.Training && ranged) ? slot + 2 : slot;
            uint id = selected[slot].Skill;
            for (int i = 0; i < kit.Abilities.Length; ++i)
                if (kit.Abilities[i].Id == id) return i;
            return kit.Abilities.Length;
        }
    }
    // Stable IDs on the isolated room's RPC. The server validates both preset and class.
    public enum SliceLoadout
    {
        Training, Warrior, Archer, ShortSword, Greatsword, Torch, Fists,
        ClubAndBoneBow, Claw, Axe, Maul, Daggers
    }
    public struct CombatProfile
    {
        public Stats.AttributeScores BaseAttributes;
        public MovementStats Ground;
        public MovementBonuses DefaultMovement;
        public BlobArray<float2> SpeedsByDexterity;
        public BlobArray<float> SearchByCharisma;
        public BlobArray<int2> ActionTicksByDexterity;
        public int DrawTicks(StatBlock stats) => stats.Dexterity > 0 && stats.Dexterity < ActionTicksByDexterity.Length
            ? ActionTicksByDexterity[stats.Dexterity].x : Draw;
        public int ReloadTicks(StatBlock stats) => stats.Dexterity > 0 && stats.Dexterity < ActionTicksByDexterity.Length
            ? ActionTicksByDexterity[stats.Dexterity].y : Reload;
        public StatBlock Stats;
        public float Regen, ManaRegen, Eye, LowEye, Arc, GuardMove, GuardResist;
        public int RegenDelay, ManaDelay, GuardDelay, Deflect, Stagger, Immunity;
        public float ShieldResist, BowResist, BowPower, BlockMove, DeflectMove;
        public float2 BlockThresholds;
        public int3 BlockTicks;
        public float StaggerResist;
        public uint Sword, Bow;
        public SliceLoadout Preset, VisualPreset;
        public readonly bool IsPrimary(uint weapon) => weapon == (Preset == SliceLoadout.Archer ? Bow : Sword);
        public bool HasShield, BladeGuard, RangedGuard, BypassArmor, ProjectileBypassArmor;
        public float UnshieldedMove, DotDamage;
        public int DotKind, DotTicks;
        public int ComboLength, Riposte, RiposteTicks, RiposteGap;
        public float SwordDamage, SwordSlow, SwordMove, BowMove, DrawMove, ReloadMove, BowSlow;
        public int SwordSlowTicks, BowSlowTicks;
        public BlobArray<SwingStep> Steps;
        public BlobArray<float2> Zones;
        public BlobArray<float> Location;
        public BlobArray<AbilitySpec> Abilities;
        public BlobArray<uint> PassiveIds;
        public BlobArray<StatModifier> PassivePairs;
        public int Magazine, Reserve, Draw, Reload, FireDelay, Lifetime;
        public bool ReloadWhileHeld;
        public float ArrowDamage, Speed, Gravity, Range, Radius, MinCharge, WeakShot;
        public BlobArray<float2> Falloff;
        public float2 ParryRegion;
        public float3 BladeCenter, BladeHalf, ShieldCenter, ShieldHalf;
        public quaternion BladeRotation, ShieldRotation, BowRotation;
        public float3 BowCenter;
        public BlobArray<EdgeSample> BowParts;
        public BlobArray<float2> Outline;
    }
    public struct CombatKitRef : IComponentData { public BlobAssetReference<CombatProfile> Value; }
    public struct StatBlock : IComponentData
    {
        [GhostField] public float MaxHealth;
        [GhostField] public float MaxMana;
        [GhostField] public float Melee;
        [GhostField] public float Ranged;
        [GhostField] public float Flat;
        [GhostField] public float ArrowFlat;
        [GhostField] public float Armor;
        [GhostField] public float Movement;
        [GhostField] public float GearPenalty;
        [GhostField] public int Dexterity;
        [GhostField] public float BlockRecoilReduction;
        [GhostField] public float3 SpeedBonus;
        [GhostField] public float BonusRegen;
        [GhostField] public float SearchSpeed;
    }
    // Components are walk, sprint and crouch. A zero-initialized modifier is neutral.
    public struct MovementBonuses
    {
        public float3 Percent, Flat;

        public void Add(MovementBonuses other)
        {
            Percent = (1f + Percent) * (1f + other.Percent) - 1f;
            Flat += other.Flat;
        }

        public readonly float3 Delta(float2 speeds, MovementStats baseline)
        {
            float walk = Stats.AttributeRules.ClampMoveSpeed(speeds.x * (1f + Percent.x) + Flat.x);
            float sprint = speeds.y * (1f + Percent.y) + Flat.y;
            float crouch = walk * Stats.MovementModifierRules.Crouch * (1f + Percent.z) + Flat.z;
            return new float3(walk - baseline.Walk, sprint - baseline.Sprint, crouch - baseline.Crouch);
        }
    }

    public struct StatModifier : IBufferElementData
    {
        public const uint PassiveSource = 0x5045524b;
        public float Health, Mana, Melee, Ranged, Flat, ArrowFlat, Armor, Regen, GearPenalty, BlockRecoilReduction;
        public int Dexterity;
        public float SearchSpeed;
        public MovementBonuses Movement;
        public uint Source;
    }
    public struct StatsDirty : IBufferElementData { }
    public struct Mana : IComponentData
    {
        [GhostField] public float Value;
        [GhostField] public float Max;
        [GhostField] public NetworkTick Spent;
    }
    public struct SpendMana : IBufferElementData { public float Value; }
    [GhostEnabledBit] public struct Dead : IComponentData, IEnableableComponent { }
    [GhostComponent(PrefabType = GhostPrefabType.Server)] public struct BotTag : IComponentData { }
    public struct ActionIntent : IBufferElementData
    {
        public bool Press, Held, Release, Block, Reload, Swap, Offhand, CancelDraw;
        public int Skill;
        // Validated ability index + 1 for this tick. Recomputed on prediction replay.
        public int NockSkill;
    }
    public enum AttackPhase : byte { Idle, Windup, Active, Recovery, Recoil }
    public struct ComboState : IComponentData
    {
        [GhostField] public int Next;
        [GhostField] public NetworkTick Until;
        [GhostField] public NetworkTick Queued;
    }
    public struct GuardState : IComponentData
    {
        [GhostField] public NetworkTick Raised;
        [GhostField] public float2 Aim;
        [GhostField] public bool Shield;
        [GhostField] public bool Bow;
    }
    [InternalBufferCapacity(0)]
    public struct GuardHistory : IBufferElementData
    {
        public NetworkTick Tick;
        public GuardState State;
        public bool Crouched;
    }
    public struct RiposteWindow : IComponentData
    {
        [GhostField] public NetworkTick Granted;
        [GhostField] public NetworkTick Until;
    }
    public struct ParryEvent : IBufferElementData { public NetworkTick Tick; public bool Cancel; }
    public struct HitVolume : IBufferElementData { public float3 A, B; public float Radius; public HitLocation Zone; }
    public struct MeleeContact : IBufferElementData
    {
        public HitCandidate Hit;
        public float Depth;
        public int Close;
        public bool Sent;
    }
    public struct StrikeStop : IBufferElementData { [GhostField] public NetworkTick Tick; }
    public struct CombatLedger : IBufferElementData
    {
        public NetworkTick Tick;
        public int Source, Target;
        public HitLocation Zone;
        public float Amount;
        public bool Blocked;
    }
    // A real swing resolves the first surface before the deeper body sample
    // window closes. Synthetic contacts and projectiles still use Resolve.
    public enum GuardContact : byte { Resolve, Flesh, Blade, Parry, Shield, Bow }
    public struct DamagePayload
    {
        public GuardContact Contact;
        public float Damage, Power, Slow;
        public int SlowTicks, DotKind, DotTicks;
        public float DotDamage, Falloff;
        public bool Ranged, BypassArmor;
    }
    public struct HitReaction : IComponentData
    {
        [GhostField] public NetworkTick Until;
        [GhostField] public NetworkTick ImmuneUntil;
        // A direct wound overlays the pose. It never replaces guard or stagger.
        [GhostField] public NetworkTick Impact;
        [GhostField(Quantization = 100)] public float2 ImpactDirection;
        [GhostField] public byte Kind;
        [GhostField] public byte Strength;
        [GhostField] public int Duration;
    }
    public struct ReactionRequest : IBufferElementData { public int Duration, Immunity; public byte Kind, Strength; public float3 Push; }
    public struct MoveImpulse : IBufferElementData { [GhostField] public float3 Delta; }
    public struct DrawState : IComponentData
    {
        [GhostField] public NetworkTick Start;
        [GhostField] public NetworkTick Ready;
        [GhostField] public float Charge;
        [GhostField] public int DrawTicks;
        // A new press during shot recovery remains armed only while held, including on prediction replay.
        [GhostField] public bool Pending;
        // Zero means ordinary fire. Keep the ability index + 1 across predicted ticks.
        [GhostField] public int PreparedSkill;
        [GhostField] public bool ReleaseQueued;
    }
    public struct AmmoState : IComponentData
    {
        [GhostField] public int Loaded;
        [GhostField] public int Reserve;
        [GhostField] public NetworkTick ReloadEnd;
        [GhostField] public int ReloadTicks;
    }
    public struct FireRequest : IBufferElementData { public AbilitySpec Shot; public float Charge; }
    // A volley is owned by its shooter. Replicated entries are restored atomically at rollback.
    [InternalBufferCapacity(0)]
    public struct ProjectileState : IBufferElementData
    {
        [GhostField] public uint Weapon;
        [GhostField] public NetworkTick Born;
        [GhostField] public int Lane;
        [GhostField(Quantization = 1000)] public float3 Origin;
        [GhostField] public float3 Position;
        [GhostField] public float3 Velocity;
        [GhostField] public float Range;
        [GhostField] public float Gravity;
        [GhostField] public float Power;
        [GhostField] public int Remaining;
        // Set at launch on the server only. Changing kits in mid-air must not change the pickup.
        [GhostField(SendData = false)] public uint Recovered;
    }
    [InternalBufferCapacity(0)]
    public struct ProjectileHit : IBufferElementData
    {
        [GhostField] public NetworkTick Born;
        [GhostField] public int Lane;
        [GhostField] public Entity Target;
    }
    public struct Cooldown : IBufferElementData { [GhostField] public NetworkTick Ready; }
    public struct SkillCast : IComponentData
    {
        [GhostField] public int Index;
        [GhostField] public NetworkTick Start;
        [GhostField] public float3 Direction;
    }
    public struct ApplyStatus : IBufferElementData
    {
        public int Source, Kind, Duration;
        public float Value;
    }
    public struct StatusEffect : IBufferElementData
    {
        [GhostField] public int Kind;
        [GhostField] public int Source;
        [GhostField] public float Value;
        [GhostField] public NetworkTick End;
        [GhostField] public NetworkTick Next;
        [GhostField] public float Seconds, Owed;
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup)), UpdateAfter(typeof(StrikeStage))]
    public partial class ContactStage : ComponentSystemGroup { }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup)), UpdateAfter(typeof(ContactStage))]
    public partial class DamageStage : ComponentSystemGroup { }
}
