using Emberdelve.Components;
using Emberdelve.Rules;
using Mob = Emberdelve.Rules.CryptPostPlan.Kind;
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
            ref var map = ref SystemAPI.GetSingleton<FloorMap>().Plan.Value;
            var plan = map.Message;
            ref var floor = ref SystemAPI.GetSingleton<FloorCatalog>().Value.Value.Floors[plan.Floor-1];
            var sites = state.EntityManager.GetBuffer<SpawnPoint>(owner,true);
            var room = SystemAPI.GetSingleton<SliceRoom>();
            var recipes = SystemAPI.GetSingleton<ItemRecipes>();
            var loot = SystemAPI.GetSingleton<LootRoom>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            var enemies = ecb.AddBuffer<EnemySpawn>(owner);
            if (floor.Mini) CryptPosts(ref floor,ref map,grid,enemies);
            foreach (var site in sites)
            {
                if (!floor.Mini && site.Room != 0)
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

            ecb.AddComponent(owner,new EnemyPostCount { Value = enemies.Length });
            if (target.Bots > 0)
            {
                var choices = SystemAPI.GetSingletonBuffer<RoomLoadout>(true);
                var used = new FixedList512Bytes<int>();
                foreach (var post in enemies) used.Add(post.Home);
                var patrol = ecb.AddBuffer<BotPatrolStop>(owner);
                if (target.Solo) patrol.Add(new BotPatrolStop { Cell = grid.Start });
                var roomEntity = SystemAPI.GetSingletonEntity<SliceRoom>();
                for (int i = 0; i < target.Bots; i++)
                {
                    bool solo = target.Solo;
                    int id = -100-i;
                    int cell = solo ? Landing(grid,sites,used,i) : grid.Index(sites[0].Post);
                    used.Add(cell);
                    if (solo) patrol.Add(new BotPatrolStop { Cell = cell });
                    // The solo roster fills seats after the owner, alternating archer and warrior.
                    var kit = (i & 1) == 0 ? SliceLoadout.Archer : SliceLoadout.Warrior;
                    var bot = ecb.Instantiate(solo ? choices[(int)kit].Prefab : room.Player);
                    ecb.SetComponent(bot,new GhostOwner { NetworkId = -1 });
                    ecb.SetComponent(bot,new FloorResident { Floor = plan.Floor });
                    ecb.SetComponent(bot,new PlayerIdentity { Value = id });
                    ecb.SetComponent(bot,new PartyMember { Slot = i+2 });
                    ecb.SetComponent(bot,LocalTransform.FromPosition(grid.Center(cell)+math.up()*.02f));
                    ecb.AddComponent(bot,new BotTag());
                    ecb.AddComponent(bot,new BotBrain { Rival = solo, Patrol = (i+2)%(target.Bots+1) });
                    ecb.AddComponent(bot,new PathRequest { Goal = cell });
                    ecb.AddBuffer<PathStep>(bot);
                    ecb.AppendToBuffer(roomEntity,new RosterChange
                        { Player = id, Joined = true, Bot = true, Slot = i+2, Actor = bot });
                }
            }
            ecb.Playback(state.EntityManager);
        }

        // Use the connected component already validated for the character capsule.
        private static void CryptPosts(ref FloorSpec floor, ref FloorPlan map, NavGrid grid, DynamicBuffer<EnemySpawn> orders)
        {
            var corners = new bool[map.Cells.Length];
            for (int c = 0; c < corners.Length; ++c)
                corners[c] = floor.Modules[map.Cells[c].Module].AmbushCorner;
            var plan = new CryptPostPlan(map.Message.Seed,0,8,corners);
            // Bell Keepers are paused in ECS. Keep their posts empty without rerolling the other roles.
            const int bellLimit = 0;
            int bells = 0;
            for (int c = 0; c < map.Cells.Length; ++c)
            {
                var cell = map.Cells[c];
                float yaw = 90f*cell.Turns;
                var center = new float3(c%3,0,c/3)*floor.Size;
                int ordinal = 0;
                for (int i = 0; i < floor.Posts.Length; ++i)
                {
                    var post = floor.Posts[i];
                    if (post.Module != cell.Module) continue;
                    var point = center+math.rotate(quaternion.RotateY(math.radians(yaw)),post.Position);
                    int home = FloorNavigation.Nearest(grid,point,c);
                    if (home < 0) continue;
                    Mob kind = post.Boss ? Mob.Knight : plan.Post(c,++ordinal);
                    if (kind == Mob.None || (kind == Mob.Bell && bells++ >= bellLimit)) continue;
                    int patrol = home;
                    if (kind == Mob.Archer || kind == Mob.Mage)
                    {
                        for (int j = 0; j < map.Seams.Length; ++j)
                        {
                            var seam = map.Seams[j];
                            if (j == map.Message.Passage || seam.Fill != SeamFill.Open || (seam.A != c && seam.B != c)) continue;
                            int other = seam.A == c ? seam.B : seam.A;
                            if (other <= 0 || other == plan.Refuge) continue;
                            var inward = new float3(seam.IntoX,0,seam.IntoZ)*(seam.A == c ? 1 : -1);
                            var far = new float3(seam.X,0,seam.Z)-inward*3;
                            int node = FloorNavigation.Nearest(grid,far,other);
                            if (node < 0 || math.distancesq(grid.Center(node).xz,far.xz) > 1) continue;
                            patrol = node;
                            break;
                        }
                    }
                    orders.Add(new EnemySpawn { Kind = kind, Yaw = yaw+post.Yaw, Home = home, Patrol = patrol });
                }
            }
        }

        // Spread the first wave across rooms, then use the furthest free cells in each.
        private static int Landing(NavGrid grid, DynamicBuffer<SpawnPoint> sites, FixedList512Bytes<int> used, int seat)
        {
            int best = -1;
            float clearance = -1;
            ref var nodes = ref grid.Graph.Value.Nodes;
            for (int offset = 0; offset < sites.Length; ++offset)
            {
                int room = (seat+1+offset)%sites.Length;
                for (int j = 0; j < nodes.Length; ++j)
                {
                    if (!nodes[j].Walkable || nodes[j].Links == 0 || grid.Room(j) != room) continue;
                    var p = grid.Center(j);
                    float space = math.min(math.distancesq(p,sites[room].Chest), math.distancesq(p,sites[room].Post));
                    space = math.min(space,math.distancesq(p,grid.Center(grid.Start))*.12f);
                    for (int n = 0; n < used.Length; ++n)
                        space = math.min(space,math.distancesq(p,grid.Center(used[n])));
                    if (space <= clearance) continue;
                    clearance = space;
                    best = j;
                }
                if (clearance >= 4) return best;
            }
            if (best < 0 || clearance < 1) throw new System.InvalidOperationException("No free bot landing");
            return best;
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
            var profiles = SystemAPI.GetSingletonBuffer<EnemyProfile>(true);
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            for (int i = 0; i < orders.Length; ++i)
            {
                var job = orders[i];
                var actor = ecb.Instantiate(room.Enemy);
                ecb.SetComponent(actor,new PlayerIdentity { Value = job.Identity != 0 ? job.Identity : -1-i });
                ecb.SetComponent(actor,new FloorResident { Floor = floor });
                var kind = job.Kind == Mob.None ? Mob.Axeman : job.Kind;
                var profile = profiles[(int)kind-1];
                var stats = profile.Kit.Value.Stats;
                ecb.SetComponent(actor,new CombatKitRef { Value = profile.Kit });
                ecb.SetComponent(actor,stats);
                ecb.SetComponent(actor,new Health { Value = stats.MaxHealth, Max = stats.MaxHealth });
                ecb.SetComponent(actor,new ViewPrefabId { Value = ViewPrefabId.Monster(kind) });
                ecb.SetComponent(actor,new AttackChoice { Dormant = job.Kind != Mob.None && profile.Stats.Wake > 0 });
                ecb.SetComponent(actor,LocalTransform.FromPositionRotation(grid.Center(job.Home)+math.up()*.02f,
                    quaternion.RotateY(math.radians(job.Yaw))));
                ecb.AddComponent(actor,new EnemyBrain { Home = job.Home, Patrol = job.Patrol, Stats = profile.Stats });
                ecb.AddComponent(actor,new AggroTarget());
                ecb.AddComponent(actor,new PathRequest { Goal = job.Patrol });
                ecb.AddBuffer<PathStep>(actor);
            }
            orders.Clear();
            ecb.Playback(state.EntityManager);
        }
    }
}
