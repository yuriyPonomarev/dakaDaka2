using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Simulation.Raid
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage),OrderFirst = true)]
    public partial struct RosterSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();

        public void OnUpdate(ref SystemState state)
        {
            var changes = SystemAPI.GetSingletonBuffer<RosterChange>();
            if (!SystemAPI.HasSingleton<RaidSettings>())
            {
                changes.Clear();
                return;
            }
            var roster = SystemAPI.GetSingletonBuffer<RosterEntry>();
            foreach (var change in changes)
            {
                int index = 0;
                while (index < roster.Length && (change.Joined
                    ? roster[index].Slot != change.Slot : roster[index].Player != change.Player)) ++index;
                if (!change.Joined)
                {
                    if (index < roster.Length) roster.ElementAt(index).Connected = false;
                    continue;
                }
                // A duplicate admission cannot revive an eliminated actor.
                if (index < roster.Length && roster[index].Actor == change.Actor) continue;
                var member = new RosterEntry { Actor = change.Actor, Player = change.Player, Slot = change.Slot,
                    Connected = true, Bot = change.Bot };
                if (index == roster.Length) roster.Add(member);
                else roster[index] = member;
            }
            changes.Clear();
            for (int i = 0; i < roster.Length; ++i)
            {
                ref var entry = ref roster.ElementAt(i);
                if (!entry.Connected || entry.Eliminated) continue;
                if (!SystemAPI.HasComponent<Health>(entry.Actor)) entry.Connected = false;
                else if (SystemAPI.GetComponent<Health>(entry.Actor).Value <= 0) entry.Eliminated = true;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage))]
    public partial struct PopulationSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RaidSettings>();
            state.RequireForUpdate<NavGrid>();
        }

        public void OnUpdate(ref SystemState state)
        {
            ref var target = ref SystemAPI.GetSingletonRW<PopulationTarget>().ValueRW;
            if (target.Ready) return;
            int players = 0, bots = 0;
            foreach (var entry in SystemAPI.GetSingletonBuffer<RosterEntry>(true))
            {
                if (!entry.Connected || entry.Eliminated) continue;
                if (entry.Bot) ++bots;
                else ++players;
            }
            if (players == 0) return;
            if (!target.Requested)
            {
                target.Bots = SystemAPI.GetSingleton<RaidSettings>().Bots;
                target.Enemies = SystemAPI.GetSingletonBuffer<SpawnPoint>(true).Length-1;
                target.Requested = true;
            }
            int enemies = 0;
            foreach (var resident in SystemAPI.Query<RefRO<FloorResident>>().WithAll<EnemyBrain>())
                if (resident.ValueRO.Floor == SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message.Floor) ++enemies;
            target.Ready = bots >= target.Bots && enemies >= target.Enemies;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(PopulationSystem))]
    public partial struct RaidClockSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RaidSettings>();

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.GetSingleton<PopulationTarget>().Ready || SystemAPI.GetSingleton<RaidState>().Finished) return;
            var tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            if (!tick.IsValid) return;
            ref var clock = ref SystemAPI.GetSingletonRW<RaidClock>().ValueRW;
            if (!clock.Started.IsValid)
            {
                clock.Started = tick;
                clock.DurationTicks = SystemAPI.GetSingleton<RaidSettings>().DurationTicks;
            }
            clock.RemainingTicks = RaidClock.Remaining(tick,clock.Started,clock.DurationTicks);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(RaidClockSystem))]
    public partial struct RaidPhaseSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RaidSettings>();

        public void OnUpdate(ref SystemState state)
        {
            ref var raid = ref SystemAPI.GetSingletonRW<RaidState>().ValueRW;
            if (raid.Finished || !SystemAPI.HasSingleton<NavGrid>()) return;
            if (raid.Phase == RaidPhase.Assembling)
            {
                var map = SystemAPI.GetSingleton<FloorMap>();
                SystemAPI.SetSingleton(new RaidSeed { Value = map.Plan.Value.Message.Seed });
                raid.Phase = RaidPhase.Waiting;
            }
            var clock = SystemAPI.GetSingleton<RaidClock>();
            if (!clock.Started.IsValid) return;
            if (clock.Expired) { raid.Phase = RaidPhase.Expired; return; }
            bool humans = false, survivors = false;
            foreach (var player in SystemAPI.GetSingletonBuffer<RosterEntry>(true))
            {
                if (player.Bot) continue;
                humans = true;
                // Disconnect alone is not a death or a successful extraction.
                if (!player.Eliminated) survivors = true;
            }
            raid.Phase = humans && !survivors ? RaidPhase.Defeated : RaidPhase.Running;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(RaidPhaseSystem))]
    public partial struct FloorFlowSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RaidSettings>();

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<FloorMap>(out var map)) return;
            var raid = SystemAPI.GetSingleton<RaidState>();
            var status = raid.Finished ? FloorStatus.Closed :
                raid.Phase == RaidPhase.Assembling ? FloorStatus.Building : FloorStatus.Ready;
            SystemAPI.SetSingleton(new FloorPhase { Number = map.Plan.Value.Message.Floor, Status = status });
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage),OrderLast = true)]
    public partial struct RaidSnapshotSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RaidSettings>();

        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<RaidClock>();
            var data = new RaidSnapshot { Phase = SystemAPI.GetSingleton<RaidState>().Phase,
                Floor = SystemAPI.GetSingleton<FloorPhase>().Number,
                Started = clock.Started, DurationTicks = clock.DurationTicks };
            foreach (var player in SystemAPI.GetSingletonBuffer<RosterEntry>(true))
            {
                if (!player.Connected) continue;
                ++data.Members;
                if (!player.Eliminated) ++data.Alive;
            }
            foreach (var (snapshot,resident) in SystemAPI.Query<RefRW<RaidSnapshot>,RefRO<FloorResident>>().WithNone<BotTag>())
                if (resident.ValueRO.Floor == data.Floor) snapshot.ValueRW = data;
        }
    }
}
