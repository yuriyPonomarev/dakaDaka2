using Emberdelve.Components;
using Emberdelve.Rules;
using Mob = Emberdelve.Rules.CryptPostPlan.Kind;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using Unity.Physics;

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
                    Seed = LootRoll.SourceSeed(loot.Seed, plan.Floor, LootSource.Chest, site.Room) });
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
                var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;
                if (target.Solo) used.Add(grid.Start);
                var patrol = ecb.AddBuffer<BotPatrolStop>(owner);
                if (target.Solo) patrol.Add(new BotPatrolStop { Cell = grid.Start });
                var roomEntity = SystemAPI.GetSingletonEntity<SliceRoom>();
                using var seatStorage = new NativeArray<Entity>(target.Bots,Allocator.Temp);
                var reservations = seatStorage;
                foreach (var (arrival,waiting) in SystemAPI.Query<RefRO<RivalArrival>>().WithEntityAccess())
                {
                    if (arrival.ValueRO.Floor != plan.Floor) continue;
                    int seat = arrival.ValueRO.Slot-2;
                    if (!target.Solo || (uint)seat >= (uint)target.Bots || reservations[seat] != Entity.Null)
                        throw new System.InvalidOperationException("Invalid rival arrival seat");
                    reservations[seat] = waiting;
                }
                for (int i = 0; i < target.Bots; i++)
                {
                    bool solo = target.Solo;
                    var transfer = reservations[i];
                    bool returning = transfer != Entity.Null;
                    var survivor = returning ? SystemAPI.GetComponent<RivalArrival>(transfer) : default;
                    // Replacements can reuse seats, never a departed rival's identity.
                    int id = returning ? survivor.Player : -100-i-(solo ? (plan.Floor-1)*RoyaleRoster.MaxParticipants : 0);
                    int cell = solo ? Landing(grid,world,sites,used,enemies,floor.Mini) : grid.Index(sites[0].Post);
                    used.Add(cell);
                    if (solo) patrol.Add(new BotPatrolStop { Cell = cell });
                    // The solo roster fills seats after the owner, alternating archer and warrior.
                    var random = Random.CreateFromIndex(math.hash(new int3(plan.Seed, plan.Floor, i+2)) & 0x7fffffffu);
                    var kit = (i & 1) == 0 ? SliceLoadout.Archer : random.NextInt(3) switch
                    {
                        1 => SliceLoadout.ShortSword, 2 => SliceLoadout.Greatsword, _ => SliceLoadout.Warrior
                    };
                    if (returning) kit = survivor.Preset;
                    var bot = ecb.Instantiate(solo ? choices[(int)kit].Prefab : room.Player);
                    if (returning)
                    {
                        ecb.SetComponent(bot,survivor.Health);
                        ecb.SetComponent(bot,survivor.Mana);
                        ecb.SetComponent(bot,survivor.Stats);
                        ecb.SetComponent(bot,survivor.Ammo);
                        ecb.SetComponent(bot,survivor.Hands);
                        ecb.SetComponent(bot,survivor.Version);
                        ecb.SetComponent(bot,survivor.Bag);
                        ecb.SetBuffer<InventoryItem>(bot).CopyFrom(SystemAPI.GetBuffer<InventoryItem>(transfer));
                        ecb.SetBuffer<ItemAffix>(bot).CopyFrom(SystemAPI.GetBuffer<ItemAffix>(transfer));
                        ecb.SetBuffer<LootGrant>(bot).CopyFrom(SystemAPI.GetBuffer<LootGrant>(transfer));
                        ecb.SetBuffer<SkillSlot>(bot).CopyFrom(SystemAPI.GetBuffer<SkillSlot>(transfer));
                        ecb.SetBuffer<Cooldown>(bot).CopyFrom(SystemAPI.GetBuffer<Cooldown>(transfer));
                        ecb.DestroyEntity(transfer);
                    }
                    else if (solo)
                    {
                        var profile = SystemAPI.GetComponent<CombatKitRef>(choices[(int)kit].Prefab).Value;
                        // Seed only new rivals. A returning rival must keep exactly the belt it carried.
                        var prefab = choices[(int)kit].Prefab;
                        var starting = SystemAPI.GetBuffer<LootGrant>(prefab);
                        int width = SystemAPI.GetComponent<ContainerInfo>(prefab).Width;
                        var grants = ecb.SetBuffer<LootGrant>(bot);
                        int pocket = 0;
                        foreach (var original in starting)
                        {
                            var grant = original;
                            if (!grant.Positioned && pocket < 6 &&
                                recipes.Book.Value.Lookup(grant.Stack.Item).BeltLimit >= grant.Stack.Count)
                            {
                                grant.Stack.X = width + pocket++;
                                grant.Stack.Y = 0;
                                grant.Positioned = true;
                            }
                            grants.Add(grant);
                        }
                        var seed = LootRoll.SourceSeed(loot.Seed, plan.Floor, LootSource.Rival, id);
                        bool shield = Outfit(grants, ref recipes.Book.Value, ref profile.Value, ref random, seed);
                        ecb.SetComponent(bot,new WeaponState { Unshielded = !shield });
                    }
                    ecb.SetComponent(bot,new GhostOwner { NetworkId = -1 });
                    ecb.SetComponent(bot,new FloorResident { Floor = plan.Floor });
                    ecb.SetComponent(bot,new PlayerIdentity { Value = id });
                    ecb.SetComponent(bot,new PartyMember { Slot = i+2 });
                    ecb.SetComponent(bot,LocalTransform.FromPosition(grid.Center(cell)+math.up()*.02f));
                    ecb.AddComponent(bot,new BotTag());
                    ecb.AddComponent(bot,new BotBrain { Rival = solo, Outfitted = returning, Patrol = (100+i)%(target.Bots+1) });
                    ecb.AddComponent(bot,new PathRequest { Goal = cell });
                    ecb.AddBuffer<PathStep>(bot);
                    ecb.AppendToBuffer(roomEntity,new RosterChange
                        { Player = id, Joined = true, Bot = true, Slot = i+2, Actor = bot });
                }
            }
            ecb.Playback(state.EntityManager);
        }

        // Add actual grants before ItemIdentitySystem reserves stack IDs. The blade
        // and alternate match the combat kit so a corpse cannot drop a phantom weapon.
        private static bool Outfit(DynamicBuffer<LootGrant> grants, ref ItemBook book, ref CombatProfile kit,
            ref Random random, ulong seed)
        {
            bool shield = kit.HasShield && random.NextFloat() < .7f;
            int first = grants.Length;
            FixedList64Bytes<int> worn = default;
            for (int slot = 1; slot <= 12; ++slot)
            {
                if (slot == 2 && !shield || slot > 8 && slot < 12) continue;
                if (slot >= 3 && slot <= 8 && random.NextFloat() < .25f) continue;
                int count = 0;
                int pick = -1;
                for (int i = 0; i < book.Items.Length; ++i)
                {
                    ref var item = ref book.Items[i];
                    if (slot == 1 || slot == 12)
                    {
                        if (item.Slot != 1 || item.Weapon != (slot == 1 ? kit.Sword : kit.Bow)) continue;
                    }
                    else if (item.Slot != slot || (slot != 2 && item.Weapon != 0)) continue;
                    if (random.NextInt(++count) == 0) pick = i;
                }
                if (pick < 0) continue;
                var stack = book.Items[pick].Stack;
                stack.X = -1;
                stack.Y = slot;
                worn.Add(pick);
                grants.Add(new LootGrant { Stack = stack, Positioned = true });
            }
            // One enhanced piece per new rival. Its actual worn instance grants the
            // bonus in combat and travels with the owner or the corpse unchanged.
            if (worn.Length > 0)
            {
                int at = random.NextInt(worn.Length);
                var roll = LootRoll.RollRivalGear(ref book, worn[at], seed);
                roll.Positioned = true;
                roll.Stack.X = -1;
                roll.Stack.Y = grants[first + at].Stack.Y;
                grants[first + at] = roll;
            }
            return shield;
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

        private static bool Exposed(CollisionWorld world,float3 a,float3 b)
        {
            if (math.distancesq(a,b) > 24f*24f) return false;
            for (int i = 0; i < 2; ++i)
            {
                float3 lift = math.up()*(i == 0 ? 1.2f : 1.7f);
                if (!world.CastRay(new RaycastInput { Start = a+lift, End = b+lift, Filter = Sight.Level })) return true;
            }
            return false;
        }

        // TryPlaceRoyaleParties maximizes the distance to the closest opposing
        // seat over the whole floor. Both torso and head must be behind cover.
        private static int Landing(NavGrid grid,CollisionWorld world,DynamicBuffer<SpawnPoint> sites,
            FixedList512Bytes<int> used,DynamicBuffer<EnemySpawn> posts,bool mini)
        {
            int side = grid.Width/3;
            ref var nodes = ref grid.Graph.Value.Nodes;
            int fallback = -1;
            float openDistance = 0;
            for (int pass = mini ? 0 : 1; pass < 2; ++pass)
            {
                int best = -1;
                float clearance = -1;
                int stride = pass == 0 ? 2 : 1;
                for (int room = 0; room < sites.Length; ++room)
                for (int z = stride-1; z < side; z += stride)
                for (int x = stride-1; x < side; x += stride)
                {
                    int j = (z+room/3*side)*grid.Width+x+room%3*side;
                    if (!nodes[j].Walkable || nodes[j].Links == 0 || math.abs(nodes[j].Height) > .1f) continue;
                    float3 p = grid.Center(j);
                    if (math.distancesq(p,sites[room].Chest) < 4) continue;
                    float space = float.MaxValue;
                    for (int n = 0; n < used.Length; ++n)
                        space = math.min(space,math.distancesq(p.xz,grid.Center(used[n]).xz));
                    if (space < 64 || space <= clearance) continue;
                    bool free = true;
                    for (int n = 0; n < posts.Length && free; ++n)
                        free = math.distancesq(grid.Center(posts[n].Home),p) >= 4;
                    if (!free || world.CheckCapsule(p+math.up()*.53f,p+math.up()*1.59f,.36f,Sight.Level)) continue;
                    if (space > openDistance) { fallback = j; openDistance = space; }
                    for (int n = 0; n < used.Length && free; ++n) free = !Exposed(world,p,grid.Center(used[n]));
                    if (!free) continue;
                    clearance = space;
                    best = j;
                }
                if (best >= 0) return best;
            }
            // Some lower floors have no further occluded cell. Keep minimum spacing.
            if (fallback >= 0) return fallback;
            throw new System.InvalidOperationException("No free bot landing");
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
