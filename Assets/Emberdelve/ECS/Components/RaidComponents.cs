using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Components
{
    // One authority per slice. The public subset is sent with each owner's ghost.
    public enum RaidPhase : byte { Assembling, Waiting, Running, Expired, Defeated, Transit, Extracted }
    public enum FloorStatus : byte { Building, Ready, Closed }

    public struct RaidSettings : IComponentData { public int DurationTicks, Bots, ExitTicks; }
    public struct GateSites : IComponentData
    {
        public int A, B, C;
        public int Cell(int i) => i == 0 ? A : i == 1 ? B : C;
    }
    public struct ZoneState : IComponentData { public int Floor, Second, Phase; public float Radius; }
    public struct DescentPortal : IComponentData { public int Groups, Capacity; public bool Complete; }
    public struct ExtractionPoint : IComponentData { public bool Open, Complete; }
    public struct GroupHold : IBufferElementData
    {
        public Entity Actor;
        public int Gate, Ticks, Floor;
        public NetworkTick Hurt;
    }
    // Server-only reservation. The old ghost leaves immediately. Exactly one
    // actor on the destination floor can claim its seat and inventory buffers.
    public struct RivalArrival : IComponentData
    {
        public int Floor, Slot, Player;
        public SliceLoadout Preset;
        public Health Health;
        public Mana Mana;
        public StatBlock Stats;
        public AmmoState Ammo;
        public WeaponState Hands;
        public InventoryVersion Version;
        public ContainerInfo Bag;
    }
    public struct FloorTransit : IComponentData
    {
        public int Destination;
        public NetworkTick Begin;
        public bool Active, TimedOut;
    }
    public struct RunResultData : IRpcCommand
    {
        public ulong Number;
        public RaidPhase Outcome;
        public int Floor, Player, Stacks, Units, ElapsedTicks;
    }
    public struct ResultAck : IRpcCommand { public ulong Number; }
    public struct RaidReceipt : IComponentData { public RunResultData Result; }
    public struct ResultSent : IComponentData
    {
        public RunResultData Result;
        public AmmoState Ammo;
        public int WeaponSet;
        public int BowReserve, CrossbowReserve;
    }
    public struct ExtractedStack : IBufferElementData { public InventoryItem Value; }
    public struct ExtractedStat : IBufferElementData { public ItemAffix Value; }
    public struct ResultAccepted : IComponentData { }
    public struct PreparedRaid : IComponentData { }
    public struct DevSpawnRequest : IComponentData { public int Room; }
    public struct RaidSeed : IComponentData { public int Value; }
    public struct RaidState : IComponentData
    {
        public RaidPhase Phase;
        public bool Finished => Phase == RaidPhase.Expired || Phase == RaidPhase.Defeated || Phase == RaidPhase.Extracted;
    }
    public struct FloorPhase : IComponentData { public int Number; public FloorStatus Status; }
    public struct PopulationTarget : IComponentData
    {
        public int Floor, Bots, Enemies;
        public bool Requested, Ready, Solo;
    }
    public struct RosterEntry : IBufferElementData
    {
        public Entity Actor;
        public int Player, Slot;
        public bool Bot, Connected, Eliminated;
    }
    public struct RaidClock : IComponentData
    {
        public NetworkTick Started;
        public int DurationTicks, RemainingTicks, Floor;
        public NetworkTick RaidStarted;
        public bool Expired => Started.IsValid && DurationTicks > 0 && RemainingTicks == 0;

        public static int Remaining(NetworkTick now, NetworkTick started, int duration)
        {
            if (!now.IsValid || !started.IsValid || duration <= 0) return 0;
            int age = now.TicksSince(started);
            return age < 0 ? duration : age >= duration ? 0 : duration-age;
        }
    }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct RaidSnapshot : IComponentData
    {
        [GhostField] public int Floor;
        [GhostField] public RaidPhase Phase;
        [GhostField] public NetworkTick Started;
        [GhostField] public int DurationTicks;
        [GhostField] public int Members;
        [GhostField] public int Alive;
        [GhostField] public int Gates, Held, Required, Waiting;
        [GhostField(Quantization = 10)] public float Radius;
        [GhostField] public bool Outside;

        public bool Finished => Phase == RaidPhase.Expired || Phase == RaidPhase.Defeated || Phase == RaidPhase.Extracted;

        public int SecondsLeft(NetworkTick now)
        {
            if (Phase == RaidPhase.Expired) return 0;
            int ticks = RaidClock.Remaining(now,Started,DurationTicks);
            return ticks == 0 ? 0 : 1+(ticks-1)/SliceRoom.Hz;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup)),UpdateAfter(typeof(ItemStage)),UpdateAfter(typeof(FloorAssemblyStage)),UpdateBefore(typeof(SpawnStage))]
    public partial class RaidStage : ComponentSystemGroup { }
}
