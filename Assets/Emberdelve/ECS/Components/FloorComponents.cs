using Emberdelve.Rules;
using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Components
{
    public struct FloorSeed : IComponentData { public int Floor, Seed, Mode; }
    public struct FloorCatalog : IComponentData { public BlobAssetReference<FloorDefinitions> Value; }
    public struct FloorDefinitions { public BlobArray<FloorSpec> Floors; }
    public struct FloorSpec
    {
        public uint CatalogHash, ContentHash;
        public float Size, Offset;
        public int FirstTemplate;
        public bool Mini;
        public BlobArray<ModuleRule> Modules;
        public BlobArray<MonsterPost> Posts;
    }
    public struct MonsterPost
    {
        public int Module;
        public Unity.Mathematics.float3 Position;
        public float Yaw;
        public bool Boss;
    }
    public struct RoomTemplate : IBufferElementData { public Entity Prefab; }
    public struct RoomPlacement : IComponentData
    {
        public uint Module;
        public int Floor, Cell;
        public FloorCell Choice;
    }
    public struct RoomLink : IBufferElementData { public int Side; public Entity Other; }

    public struct FloorPlan
    {
        public FloorPlanMessage Message;
        public BlobArray<FloorCell> Cells;
        public BlobArray<FloorSeam> Seams;
    }
    public struct FloorMap : IComponentData { public BlobAssetReference<FloorPlan> Plan; }
    public struct FloorBuilt : IComponentData { public uint Fingerprint; }
    public struct FloorPlanSent : IComponentData { public uint Fingerprint; }

    // One reliable RPC. A cell packs its module index, turn, open sides, role and spawn slot.
    // 9 rooms with at most 8 half-sockets each need at most 144 bits of fill data.
    public struct FloorPlanMessage : IRpcCommand
    {
        public int Version, Floor, Seed, Mode, SeamCount, Passage;
        public uint Catalog, Content, Layout;
        public uint C0, C1, C2, C3, C4, C5, C6, C7, C8;
        public ulong Fill0, Fill1, Fill2;
    }

    // Protocol 18 has a new RPC identity. A six-word floor acknowledgement from
    // earlier builds cannot be decoded as a loadout with a missing skill word.
    public struct FloorAdmissionRpc : IRpcCommand
    {
        public int Version, Preset, Floor, Seed;
        public uint ClassId, Fingerprint, Skills;
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup)), UpdateAfter(typeof(GhostSimulationSystemGroup))]
    public partial class FloorAssemblyStage : ComponentSystemGroup { }
}
