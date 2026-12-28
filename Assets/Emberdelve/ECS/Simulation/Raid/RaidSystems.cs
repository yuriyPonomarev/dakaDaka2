using Unity.Burst;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using Unity.Mathematics;
using Unity.Transforms;
using Emberdelve.Rules;

namespace Emberdelve.Simulation.Raid
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage),OrderFirst = true)]
    [BurstCompile]
    public partial struct RosterSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();

        [BurstCompile]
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
            int floor = SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message.Floor;
            if (target.Floor != floor) target = new PopulationTarget { Floor = floor };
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
                target.Solo = SystemAPI.TryGetSingleton<LaunchRequest>(out var launch) && launch.Mode == LaunchMode.Offline;
                target.Bots = target.Solo ? math.max(0,RoyaleRoster.MaxParticipants-players)
                    : SystemAPI.GetSingleton<RaidSettings>().Bots;
                target.Requested = true;
            }
            if (!SystemAPI.TryGetSingleton<EnemyPostCount>(out var posts)) return;
            target.Enemies = posts.Value;
            int enemies = 0;
            foreach (var resident in SystemAPI.Query<RefRO<FloorResident>>().WithAll<EnemyBrain>())
                if (resident.ValueRO.Floor == floor) ++enemies;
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
            var target = SystemAPI.GetSingleton<PopulationTarget>();
            if (SystemAPI.GetSingleton<RaidState>().Finished) return;
            var tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            if (!tick.IsValid) return;
            ref var clock = ref SystemAPI.GetSingletonRW<RaidClock>().ValueRW;
            if (target.Floor != clock.Floor) clock = new RaidClock { Floor = target.Floor, RaidStarted = clock.RaidStarted };
            if (!target.Ready || SystemAPI.GetSingleton<FloorTransit>().Active) return;
            if (!clock.RaidStarted.IsValid) clock.RaidStarted = tick;
            if (!clock.Started.IsValid)
            {
                clock.Started = tick;
                clock.DurationTicks = SystemAPI.GetSingleton<RaidSettings>().DurationTicks;
            }
            clock.RemainingTicks = RaidClock.Remaining(tick,clock.Started,clock.DurationTicks);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(FloorTransitSystem))]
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
            var transit = SystemAPI.GetSingleton<FloorTransit>();
            if (transit.TimedOut) { raid.Phase = RaidPhase.Expired; return; }
            if (transit.Active) { raid.Phase = RaidPhase.Transit; return; }
            if (!clock.Started.IsValid) { raid.Phase = RaidPhase.Waiting; return; }
            if (SystemAPI.GetSingleton<ExtractionPoint>().Complete) { raid.Phase = RaidPhase.Extracted; return; }
            if (clock.Expired) { raid.Phase = RaidPhase.Expired; return; }
            bool present = false, survivors = false;
            foreach (var player in SystemAPI.GetSingletonBuffer<RosterEntry>(true))
            {
                if (player.Bot) continue;
                if (player.Connected) present = true;
                // Disconnect alone is not a death or a successful extraction.
                if (player.Connected && !player.Eliminated) survivors = true;
            }
            raid.Phase = present && !survivors ? RaidPhase.Defeated : RaidPhase.Running;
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
                raid.Phase == RaidPhase.Assembling || raid.Phase == RaidPhase.Transit ? FloorStatus.Building : FloorStatus.Ready;
            SystemAPI.SetSingleton(new FloorPhase { Number = map.Plan.Value.Message.Floor, Status = status });
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage),OrderLast = true)]
    [BurstCompile]
    public partial struct RaidSnapshotSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RaidSettings>();

        [BurstCompile]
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
            if (!SystemAPI.TryGetSingleton<NavGrid>(out var grid)) return;
            var gates = SystemAPI.GetSingleton<DescentPortal>();
            var holds = SystemAPI.GetSingletonBuffer<GroupHold>(true);
            data.Gates = gates.Groups;
            data.Required = clock.Floor == RaidProgressRules.FinalFloor ? SystemAPI.GetSingleton<RaidSettings>().ExitTicks :
                RaidProgressRules.TeamSeconds*SliceRoom.Hz;
            data.Radius = SystemAPI.GetSingleton<ZoneState>().Radius;
            float center = grid.Origin+grid.Width*grid.Pitch*.5f;
            foreach (var hold in holds) if (hold.Ticks < data.Required) ++data.Waiting;
            foreach (var (snapshot,position,actor) in SystemAPI.Query<RefRW<RaidSnapshot>,RefRO<LocalTransform>>()
                         .WithNone<BotTag>().WithEntityAccess())
            {
                data.Held = 0;
                foreach (var hold in holds) if (hold.Actor == actor) data.Held = hold.Ticks;
                data.Outside = data.Radius > 0 && math.lengthsq(position.ValueRO.Position.xz-center) > data.Radius*data.Radius;
                snapshot.ValueRW = data;
            }
        }
    }
}
