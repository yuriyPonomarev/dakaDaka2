using Emberdelve.Components;
using Emberdelve.Rules;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Simulation.Raid
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Local console only. No RPC registers or accepts developer requests.
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(RaidPhaseSystem))]
    public partial struct DevSpawnSystem : ISystem
    {
        private int serial;
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<DevSpawnRequest>();
            state.RequireForUpdate<NavGrid>();
            state.RequireForUpdate<LaunchRequest>();
        }
        public void OnUpdate(ref SystemState state)
        {
            int room = SystemAPI.GetSingleton<DevSpawnRequest>().Room;
            state.EntityManager.DestroyEntity(SystemAPI.GetSingletonEntity<DevSpawnRequest>());
            if (SystemAPI.GetSingleton<LaunchRequest>().Mode != LaunchMode.Offline ||
                SystemAPI.GetSingleton<RaidState>().Phase != RaidPhase.Running ||
                (uint)room >= 9 || serial >= 32) return;
            var grid = SystemAPI.GetSingleton<NavGrid>();
            var site = SystemAPI.GetSingletonBuffer<SpawnPoint>(true)[room];
            SystemAPI.GetSingletonBuffer<EnemySpawn>().Add(new EnemySpawn {
                Home = grid.Index(site.Post), Patrol = grid.Index(site.Chest), Identity = -200-serial++ });
        }
    }
#endif

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(RaidClockSystem))]
    public partial struct ZoneSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RaidSettings>();
            state.RequireForUpdate<NavGrid>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<RaidClock>();
            if (!clock.Started.IsValid || clock.Expired || SystemAPI.GetSingleton<RaidState>().Finished) return;
            var grid = SystemAPI.GetSingleton<NavGrid>();
            int age = clock.DurationTicks-clock.RemainingTicks;
            int second = age/SliceRoom.Hz;
            ref var zone = ref SystemAPI.GetSingletonRW<ZoneState>().ValueRW;
            if (zone.Floor != clock.Floor) zone = new ZoneState { Floor = clock.Floor };
            zone.Radius = RaidProgressRules.Radius(age,clock.DurationTicks,grid.Width*grid.Pitch,out zone.Phase);
            if (second <= zone.Second || SystemAPI.GetSingleton<FloorTransit>().Active) return;
            zone.Second = second;
            float center = grid.Origin+grid.Width*grid.Pitch*.5f;
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            foreach (var (position,health,damage) in SystemAPI.Query<RefRO<LocalTransform>,RefRO<Health>,
                         DynamicBuffer<DamageEvent>>().WithAll<PartyMember>())
            {
                var point = position.ValueRO.Position;
                if (health.ValueRO.Value <= 0 || math.lengthsq(point.xz-center) <= zone.Radius*zone.Radius) continue;
                damage.Add(new DamageEvent { Tick = now, Amount = zone.Phase, Point = point+math.up() });
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(ZoneSystem))]
    public partial struct DescentSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RaidSettings>();
            state.RequireForUpdate<GateSites>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<RaidClock>();
            var holds = SystemAPI.GetSingletonBuffer<GroupHold>();
            var portal = new DescentPortal();
            bool exit = clock.Floor == RaidProgressRules.FinalFloor;
            if (!clock.Started.IsValid || clock.Expired || SystemAPI.GetSingleton<RaidState>().Finished ||
                SystemAPI.GetSingleton<FloorTransit>().Active)
            {
                holds.Clear();
                SystemAPI.SetSingleton(portal);
                return;
            }
            portal.Groups = exit ? 1 : RaidProgressRules.Waves(clock.DurationTicks-clock.RemainingTicks,clock.DurationTicks,SliceRoom.Hz);
            var grid = SystemAPI.GetSingleton<NavGrid>();
            var sites = SystemAPI.GetSingleton<GateSites>();
            int need = exit ? SystemAPI.GetSingleton<RaidSettings>().ExitTicks : RaidProgressRules.TeamSeconds*SliceRoom.Hz;
            using var departures = new EntityCommandBuffer(Unity.Collections.Allocator.Temp);
            // A solo rival holds its own exit. It cannot satisfy a human's
            // hold, occupy a party slot or change the party destination.
            foreach (var (mind,position,input,health,identity,entity) in SystemAPI.Query<RefRW<BotBrain>,
                         RefRO<LocalTransform>,RefRO<PlayerCommand>,RefRO<Health>,RefRO<PlayerIdentity>>().WithEntityAccess())
            {
                ref var bot = ref mind.ValueRW;
                if (!bot.Rival || bot.Leaving || bot.Gate == 0 || health.ValueRO.Value <= 0) continue;
                int cell = bot.Gate-1;
                bool active = false;
                for (int i = 0; i < portal.Groups; ++i) active |= sites.Cell(i) == cell;
                if (!active || !input.ValueRO.Interact || !bot.Hurt.Equals(health.ValueRO.Hurt) ||
                    math.distancesq(position.ValueRO.Position,grid.Center(cell)) > RaidProgressRules.Reach*RaidProgressRules.Reach)
                {
                    bot.Hold = 0;
                    bot.Hurt = health.ValueRO.Hurt;
                    continue;
                }
                if (++bot.Hold < need) continue;
                bot.Leaving = true;
                if (exit)
                {
                    SystemAPI.GetSingletonBuffer<BagDeparture>().Add(new BagDeparture { Actor = entity, Player = identity.ValueRO.Value });
                    continue;
                }
                // Do this in the successful hold tick, even if the party also
                // descends now and the whole old floor retires next update.
                var waiting = departures.CreateEntity();
                var hands = SystemAPI.GetComponent<WeaponState>(entity);
                var ammo = SystemAPI.GetComponent<AmmoState>(entity);
                ammo.ReloadEnd = default;
                departures.AddComponent(waiting,new RivalArrival
                {
                    Floor = clock.Floor+1, Slot = SystemAPI.GetComponent<PartyMember>(entity).Slot,
                    Player = identity.ValueRO.Value, Preset = SystemAPI.GetComponent<CombatKitRef>(entity).Value.Value.Preset,
                    Health = health.ValueRO, Mana = SystemAPI.GetComponent<Mana>(entity),
                    Stats = SystemAPI.GetComponent<StatBlock>(entity), Ammo = ammo,
                    Hands = new WeaponState { Weapon = hands.Weapon, Set = hands.Set, Unshielded = hands.Unshielded, Swings = hands.Swings },
                    Version = SystemAPI.GetComponent<InventoryVersion>(entity), Bag = SystemAPI.GetComponent<ContainerInfo>(entity)
                });
                departures.AddBuffer<InventoryItem>(waiting).CopyFrom(SystemAPI.GetBuffer<InventoryItem>(entity));
                departures.AddBuffer<ItemAffix>(waiting).CopyFrom(SystemAPI.GetBuffer<ItemAffix>(entity));
                departures.AddBuffer<LootGrant>(waiting).CopyFrom(SystemAPI.GetBuffer<LootGrant>(entity));
                departures.AddBuffer<SkillSlot>(waiting).CopyFrom(SystemAPI.GetBuffer<SkillSlot>(entity));
                departures.AddBuffer<Cooldown>(waiting).CopyFrom(SystemAPI.GetBuffer<Cooldown>(entity));
                departures.DestroyEntity(entity);
            }
            int common = -1;
            bool ready = true;
            foreach (var entry in SystemAPI.GetSingletonBuffer<RosterEntry>(true))
            {
                if (entry.Bot || !entry.Connected || entry.Eliminated) continue;
                var actor = entry.Actor;
                int index = portal.Capacity++;
                if (holds.Length == index) holds.Add(default);
                var hold = holds[index];
                int gate = -1;
                float best = RaidProgressRules.Reach*RaidProgressRules.Reach;
                var position = SystemAPI.GetComponent<LocalTransform>(actor).Position;
                for (int i = 0; i < portal.Groups; i++)
                {
                    float d = math.distancesq(position,grid.Center(sites.Cell(i)));
                    if (d <= best) { best = d; gate = i; }
                }
                var hurt = SystemAPI.GetComponent<Health>(actor).Hurt;
                if (hold.Actor != actor || hold.Gate != gate || hold.Floor != clock.Floor || !hold.Hurt.Equals(hurt))
                    hold = new GroupHold { Actor = actor, Gate = gate, Floor = clock.Floor, Hurt = hurt };
                bool held = gate >= 0 && SystemAPI.GetComponent<PlayerCommand>(actor).Interact &&
                    SystemAPI.GetComponent<FloorResident>(actor).Floor == clock.Floor;
                hold.Ticks = held ? math.min(need,hold.Ticks+1) : 0;
                holds[index] = hold;
                if (index == 0) common = gate;
                ready &= gate == common && hold.Ticks >= need;
            }
            holds.ResizeUninitialized(portal.Capacity);
            portal.Complete = portal.Capacity > 0 && ready;
            SystemAPI.SetSingleton(portal);
            if (!departures.IsEmpty) departures.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(DescentSystem))]
    public partial struct ExtractionSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RaidSettings>();

        public void OnUpdate(ref SystemState state)
        {
            var gates = SystemAPI.GetSingleton<DescentPortal>();
            bool open = SystemAPI.GetSingleton<RaidClock>().Floor == RaidProgressRules.FinalFloor && gates.Groups > 0;
            SystemAPI.SetSingleton(new ExtractionPoint { Open = open, Complete = open && gates.Complete });
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(ExtractionSystem))]
    public partial struct FloorTransitSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RaidSettings>();
            state.RequireForUpdate<NavGrid>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.GetSingleton<RaidState>().Finished) return;
            ref var travel = ref SystemAPI.GetSingletonRW<FloorTransit>().ValueRW;
            var tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            if (travel.Active)
            {
                if (tick.TicksSince(travel.Begin) >= 60*SliceRoom.Hz) { travel.TimedOut = true; return; }
                var population = SystemAPI.GetSingleton<PopulationTarget>();
                if (!population.Ready || population.Floor != travel.Destination) return;
                foreach (var peer in SystemAPI.Query<RefRO<ConnectionState>>().WithAll<NetworkStreamInGame>())
                    if (peer.ValueRO.Floor != travel.Destination) return;
                travel.Active = false;
                return;
            }
            int source = SystemAPI.GetSingleton<RaidClock>().Floor;
            if (source < RaidProgressRules.FinalFloor && SystemAPI.GetSingleton<DescentPortal>().Complete)
                travel = new FloorTransit { Active = true, Begin = tick, Destination = source+1 };
        }
    }
}
