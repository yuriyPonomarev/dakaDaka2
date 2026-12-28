using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace Emberdelve.Simulation.World
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SpawnStage))]
    public partial struct FloorPopulateSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NavGrid>();
            state.RequireForUpdate<PartyMember>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var owner = SystemAPI.GetSingletonEntity<NavGrid>();
            var target = SystemAPI.GetSingleton<PopulationTarget>();
            if (!target.Requested || SystemAPI.HasBuffer<EnemySpawn>(owner)) return;
            var grid = SystemAPI.GetSingleton<NavGrid>();
            var plan = SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message;
            var sites = state.EntityManager.GetBuffer<SpawnPoint>(owner,true);
            var room = SystemAPI.GetSingleton<SliceRoom>();
            var recipes = SystemAPI.GetSingleton<ItemRecipes>();
            var loot = SystemAPI.GetSingleton<LootRoom>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            var enemies = ecb.AddBuffer<EnemySpawn>(owner);
            foreach (var site in sites)
            {
                if (site.Room != 0 && enemies.Length < target.Enemies)
                {
                    enemies.Add(new EnemySpawn { Home = grid.Index(site.Post), Patrol = grid.Index(site.Chest) });
                }
                var chest = ecb.CreateEntity();
                ecb.AddComponent(chest,new ContainerInfo { Kind = ContainerKind.Chest, Width = 10, Height = 6 });
                ecb.AddComponent(chest,new ItemPlacement { Position = site.Chest+math.up()*.43f });
                ecb.AddComponent(chest,new ChestState());
                ecb.AddComponent(chest,new LootRoll { Table = recipes.Book.Value.ChestTable,
                    Seed = loot.Seed ^ ((ulong)(site.Room+1) << 32) });
                ecb.AddComponent(chest,new InventoryVersion());
                ecb.AddBuffer<InventoryItem>(chest);
                ecb.AddBuffer<ItemAffix>(chest);
                ecb.AddBuffer<LootGrant>(chest);
            }

            if (target.Bots > 0)
            {
                var bot = ecb.Instantiate(room.Player);
                ecb.SetComponent(bot,new GhostOwner { NetworkId = -1 });
                ecb.SetComponent(bot,new FloorResident { Floor = plan.Floor });
                ecb.SetComponent(bot,new PlayerIdentity { Value = -100 });
                ecb.SetComponent(bot,new PartyMember { Slot = 2 });
                ecb.SetComponent(bot,LocalTransform.FromPosition(sites[0].Post+math.up()*.02f));
                ecb.AddComponent(bot,new BotTag());
                ecb.AddComponent(bot,new BotBrain());
                ecb.AddComponent(bot,new PathRequest { Goal = grid.Goal });
                ecb.AddBuffer<PathStep>(bot);
                ecb.AppendToBuffer(SystemAPI.GetSingletonEntity<SliceRoom>(),new RosterChange
                    { Player = -100, Joined = true, Bot = true, Slot = 2, Actor = bot });
            }
            ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SpawnStage)),UpdateAfter(typeof(FloorPopulateSystem))]
    public partial struct EnemySpawnSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        public void OnUpdate(ref SystemState state)
        {
            var root = SystemAPI.GetSingletonEntity<NavGrid>();
            if (!state.EntityManager.HasBuffer<EnemySpawn>(root)) return;
            var orders = state.EntityManager.GetBuffer<EnemySpawn>(root);
            if (orders.IsEmpty) return;
            var grid = SystemAPI.GetSingleton<NavGrid>();
            var room = SystemAPI.GetSingleton<SliceRoom>();
            int floor = SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message.Floor;
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            for (int i = 0; i < orders.Length; ++i)
            {
                var job = orders[i];
                var actor = ecb.Instantiate(room.Enemy);
                ecb.SetComponent(actor,new PlayerIdentity { Value = job.Identity != 0 ? job.Identity : -1-i });
                ecb.SetComponent(actor,new FloorResident { Floor = floor });
                ecb.SetComponent(actor,LocalTransform.FromPosition(grid.Center(job.Home)+math.up()*.02f));
                ecb.AddComponent(actor,new EnemyBrain { Home = job.Home, Patrol = job.Patrol });
                ecb.AddComponent(actor,new AggroTarget());
                ecb.AddComponent(actor,new PathRequest { Goal = job.Patrol });
                ecb.AddBuffer<PathStep>(actor);
            }
            orders.Clear();
            ecb.Playback(state.EntityManager);
        }
    }
}
