using Mob = Emberdelve.Rules.CryptPostPlan.Kind;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;

namespace Emberdelve.Components
{
    // Baked in module space. Links follow the legacy E W N S NE SE NW SW bit order.
    public struct TerrainSample { public float Height; public byte Links, BodyLinks; public bool Walkable, Fits; }
    public struct RoomSurface
    {
        public int Width;
        public float Pitch;
        public float3 Entry, Exit, Post, Chest;
        public BlobArray<TerrainSample> Cells;
    }
    public struct RoomTerrain : IComponentData
    {
        public BlobAssetReference<RoomSurface> Surface;
        public BlobAssetReference<Collider> Solid;
    }
    public struct FloorShapes : IComponentData
    {
        public BlobAssetReference<Collider> Door, Jamb, Wall, WallPair, Rubble, RubblePair, Barrel, Lamp, Closure, Passage, Lever;
    }
    public struct EnemyProfile : IBufferElementData
    {
        public EnemyStats Stats;
        public BlobAssetReference<CombatProfile> Kit;
    }
    public struct EnemyStats
    {
        public Mob Kind;
        public float4 Tint;
        public float Reach, Patrol, Chase, Sight, Cone, Hearing, Arc, Turn;
        public float Flee, Hold, Angle, Underhand, UnderhandChance, MinSpeed, Splash, SplashDamage;
        public int Alarm, Wake, Recovery;
        public bool Ranged;
        public int Windup, Cooldown, Memory;
    }

    public enum PropKind : byte { Wall, Door, Barrel, Lamp, Closure, Passage, Lever }
    public struct FloorProp : IComponentData { public PropKind Kind; public int Index, Room; }
    public struct PassageLever : IComponentData
    {
        public float3 Threshold;
        public bool Open;
    }
    public struct PassageBurn : IBufferElementData
    {
        public Entity Actor;
        public NetworkTick Until;
    }
    public struct DoorLatch : IComponentData
    {
        public bool Open;
        // Server-only traffic, independent of the replicated door bit.
        public Entity Passing;
        public float Side;
        public NetworkTick Until;
    }
    public struct WorldLight : IComponentData { public bool Dark; }
    public struct Breakable : IComponentData { public float Remaining; }
    public struct PropHit : IBufferElementData { public float Amount; }
    public struct PropState : IComponentData { public bool Changed; }
    // A bit per local prop. The owner's snapshot includes changes made before the player joined.
    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct FloorChanges : IComponentData
    {
        [GhostField] public ulong Doors;
        [GhostField] public uint Broken;
        [GhostField] public uint Dark;
    }
    public struct FloorResident : IComponentData { [GhostField] public int Floor; }
    public struct RoomVisibility : IComponentData, IEnableableComponent { }
    public struct SpawnPoint : IBufferElementData
    {
        public int Room;
        public float3 Post, Chest;
    }
    public struct FloorNode
    {
        public float Height;
        public byte Links;
        public bool Walkable;
    }
    public struct FloorGraph { public BlobArray<FloorNode> Nodes; }
    public struct NavGrid : IComponentData
    {
        public BlobAssetReference<FloorGraph> Graph;
        public int Width, Start, Goal;
        public float Origin, Pitch;
        public int Index(float3 p)
        {
            int2 cell = (int2)math.floor((p.xz-Origin)/Pitch);
            return math.all(cell >= 0 & cell < Width) ? cell.y * Width + cell.x : -1;
        }
        public float3 Center(int i) => new float3(Origin+(i%Width+.5f)*Pitch,
            Graph.Value.Nodes[i].Height,Origin+(i/Width+.5f)*Pitch);
        public int Room(int i) => i%Width/(Width/3) + i/Width/(Width/3)*3;
    }
    // Avoid is a temporary obstruction, encoded as cell + 1 (zero means none).
    public struct PathRequest : IComponentData { public int Goal, Avoid; }
    public struct PathStep : IBufferElementData { public int Cell; }
    public struct AggroTarget : IComponentData { public Entity Actor; public float3 Position; public int Memory; public bool Visible; }
    public struct EnemyBrain : IComponentData
    {
        public EnemyStats Stats;
        public int Home, Patrol, RingIn, RetreatTicks;
        public bool Returning, Retreating, Cornered;
        public int TravelBands, LastTravel, Pending, Stalled;
        public float FleeLow;
        public bool Approaching;
        public Entity Heard;
        public uint Decisions;
    }
    public struct AttackChoice : IComponentData
    {
        [GhostField] public NetworkTick Swing;
        [GhostField] public int Windup, Variant;
        [GhostField] public NetworkTick Recoil;
        [GhostField(Quantization = 1000)] public float3 Direction;
        [GhostField(Quantization = 100)] public float AimDistance;
        public bool Committed;
        public int Telegraph;
        public bool InSwing(NetworkTick tick) => Swing.IsValid && tick.TicksSince(Swing) < Anticipation+Active+Recovery;
        [GhostField] public int Wake;
        [GhostField] public bool Alarmed, Dormant;
        [GhostField] public int Anticipation, Active, Recovery;
        [GhostField] public NetworkTick Burst;
        [GhostField] public float3 Contact;
        [GhostField] public bool OnBody;
        public int Cooldown;
        public Entity Victim;
    }
    public struct BotBrain : IComponentData
    {
        public Entity Target;
        public int Patrol, Gate, Hold, Failures, StalledTicks;
        public float2 ProgressAnchor;
        public NetworkTick LootScan, Repath, Hurt;
        public float YawVelocity;
        public bool Searched, Rival, SeekingSafety, Leaving, Outfitted;
    }
    public struct BotPatrolStop : IBufferElementData { public int Cell; }
    public struct EnemyPostCount : IComponentData { public int Value; }
    public struct EnemySpawn : IBufferElementData
    {
        public int Home, Patrol, Identity;
        public Mob Kind;
        public float Yaw;
    }
}
