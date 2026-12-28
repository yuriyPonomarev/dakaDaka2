using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Components
{
    // One authority per slice. The public subset is sent with each owner's ghost.
    public enum RaidPhase : byte { Assembling, Waiting, Running, Expired, Defeated }
    public enum FloorStatus : byte { Building, Ready, Closed }

    public struct RaidSettings : IComponentData { public int DurationTicks; public int Bots; }
    public struct RaidSeed : IComponentData { public int Value; }
    public struct RaidState : IComponentData
    {
        public RaidPhase Phase;
        public bool Finished => Phase == RaidPhase.Expired || Phase == RaidPhase.Defeated;
    }
    public struct FloorPhase : IComponentData { public int Number; public FloorStatus Status; }
    public struct PopulationTarget : IComponentData
    {
        public int Bots, Enemies;
        public bool Requested, Ready;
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
        public int DurationTicks, RemainingTicks;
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

        public bool Finished => Phase == RaidPhase.Expired || Phase == RaidPhase.Defeated;

        public int SecondsLeft(NetworkTick now)
        {
            if (Phase == RaidPhase.Expired) return 0;
            int ticks = RaidClock.Remaining(now,Started,DurationTicks);
            return ticks == 0 ? 0 : 1+(ticks-1)/SliceRoom.Hz;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup)),UpdateAfter(typeof(ItemStage)),UpdateBefore(typeof(SpawnStage))]
    public partial class RaidStage : ComponentSystemGroup { }
}
