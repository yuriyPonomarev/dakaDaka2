using Emberdelve.Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace Emberdelve.Simulation.World
{
    public static class FloorNavigation
    {
        private static int2 Offset(int d) => new int2(d == 0 || d == 4 || d == 5 ? 1 :
            d == 1 || d >= 6 ? -1 : 0, d == 2 || d == 4 || d == 6 ? 1 : d == 3 || d == 5 || d == 7 ? -1 : 0);

        private static int Rotate(int d, int turns)
        {
            for (int i = 0; i < turns; ++i)
                d = d switch { 0 => 3, 1 => 2, 2 => 0, 3 => 1, 4 => 5, 5 => 7, 6 => 4, _ => 6 };
            return d;
        }

        public static void Copy(ref RoomSurface local, RoomPlacement room, NativeArray<FloorNode> target)
        {
            int n = local.Width;
            for (int i = 0; i < local.Cells.Length; ++i)
            {
                var cell = local.Cells[i];
                int x = i%n, z = i/n;
                for (int t = 0; t < room.Choice.Turns; ++t) (x,z) = (z,n-1-x);
                int index = x+room.Cell%3*n+(z+room.Cell/3*n)*3*n;
                byte links = 0;
                for (int d = 0; d < 8; ++d)
                    if ((cell.BodyLinks & (1 << d)) != 0) links |= (byte)(1 << Rotate(d,room.Choice.Turns));
                target[index] = new FloorNode { Height = cell.Height, Walkable = cell.Fits, Links = links };
            }
        }

        public static void Stitch(ref FloorPlan plan, NavGrid grid, NativeArray<FloorNode> cells)
        {
            if (plan.Seams.Length > 0)
            {
                for (int i = 0; i < plan.Seams.Length; ++i)
                {
                    var seam = plan.Seams[i];
                    if (i == plan.Message.Passage || !seam.Through || seam.B < 0) continue;
                    Join(grid,cells,new float3(seam.X,0,seam.Z),seam.IntoX != 0);
                }
                return;
            }
            int n = grid.Width/3;
            for (int c = 0; c < 9; ++c)
            {
                float3 center = new float3(c%3+.5f,0,c/3+.5f)*n*grid.Pitch;
                if ((plan.Cells[c].Open & 1) != 0) Join(grid,cells,center+new float3(0,0,n*grid.Pitch*.5f),false);
                if ((plan.Cells[c].Open & 2) != 0) Join(grid,cells,center+new float3(n*grid.Pitch*.5f,0,0),true);
            }
        }

        private static void Join(NavGrid grid, NativeArray<FloorNode> cells, float3 seam, bool east)
        {
            for (int lane = -1; lane <= 1; lane += 2)
            {
                int i = grid.Index(seam+(east ? new float3(-1,0,lane) : new float3(lane,0,-1))*grid.Pitch*.5f);
                int j = i+(east ? 1 : grid.Width);
                if (i < 0 || j >= cells.Length) continue;
                var a = cells[i];
                var b = cells[j];
                if (!a.Walkable || !b.Walkable || math.abs(a.Height-b.Height) > .25f) continue;
                a.Links |= (byte)(east ? 1 : 4);
                b.Links |= (byte)(east ? 2 : 8);
                cells[i] = a;
                cells[j] = b;
            }
        }

        // Keep freestanding props out of door lanes and reserve their footprint before pathfinding.
        public static int Reserve(NavGrid grid, NativeArray<FloorNode> cells, int room, float3 near)
        {
            int best = -1;
            float score = float.MaxValue;
            int n = grid.Width/3;
            for (int z = 2; z < n-2; ++z)
            for (int x = 2; x < n-2; ++x)
            {
                int i = room%3*n+x+(room/3*n+z)*grid.Width;
                if (!cells[i].Walkable || math.countbits((uint)cells[i].Links) < 5) continue;
                var point = new float3(grid.Origin+(i%grid.Width+.5f)*grid.Pitch,cells[i].Height,
                    grid.Origin+(i/grid.Width+.5f)*grid.Pitch);
                float cost = math.distancesq(point,near)+((cells[i].Links & 15) == 15 ? 16 : 0);
                if (cost < score) { best = i; score = cost; }
            }
            if (best < 0) return best;
            cells[best] = new FloorNode { Height = cells[best].Height };
            for (int z = -1; z <= 1; ++z)
            for (int x = -1; x <= 1; ++x)
            {
                int i = best+x+z*grid.Width;
                var cell = cells[i];
                for (int d = 0; d < 8; ++d)
                {
                    int2 offset = Offset(d);
                    if ((x+offset.x == 0 && z+offset.y == 0) ||
                        (d >= 4 && ((x+offset.x == 0 && z == 0) || (z+offset.y == 0 && x == 0))))
                        cell.Links &= (byte)~(1 << d);
                }
                cells[i] = cell;
            }
            return best;
        }

        // Restrict spawn candidates to the largest continuous walkable surface.
        public static void SelectRegion(NativeArray<FloorNode> cells, int width)
        {
            using var labelsMemory = new NativeArray<int>(cells.Length,Allocator.Temp);
            var labels = labelsMemory;
            using var queueMemory = new NativeArray<int>(cells.Length,Allocator.Temp);
            var queue = queueMemory;
            int best = 0, count = 0;
            for (int i = 0; i < cells.Length; ++i)
            {
                if (!cells[i].Walkable || labels[i] != 0) continue;
                queue[0] = i;
                labels[i] = i+1;
                int tail = 1;
                for (int h = 0; h < tail; ++h)
                {
                    int at = queue[h];
                    int links = cells[at].Links;
                    for (int d = 0; d < 8; ++d)
                    {
                        if ((links & (1 << d)) == 0) continue;
                        var off = Offset(d);
                        int next = at + off.x + width*off.y;
                        if (labels[next] != 0 || !cells[next].Walkable) continue;
                        labels[next] = i+1;
                        queue[tail++] = next;
                    }
                }
                if (tail > count) { count = tail; best = i+1; }
            }
            if (best == 0) throw new System.InvalidOperationException("No walkable rooms");
            for (int i = 0; i < cells.Length; ++i)
                if (labels[i] != best) cells[i] = new FloorNode { Height = cells[i].Height };
        }

        // Use the first legal landing in room/row order like TryPlaceRoyaleParties.
        // The module's authoring anchor can face a sealed exit after rotation.
        public static int FirstLanding(NavGrid grid, float3 chest, int fallback)
        {
            int side = grid.Width/3;
            ref var cells = ref grid.Graph.Value.Nodes;
            for (int z = 1; z < side-1; z += 2)
            for (int x = 1; x < side-1; x += 2)
            {
                int i = z*grid.Width+x;
                if (!cells[i].Walkable || cells[i].Links == 0 || math.abs(cells[i].Height) > .1f ||
                    math.distancesq(chest,grid.Center(i)) < 4) continue;
                if (cells[i+grid.Width].Walkable) return i;
            }
            return fallback;
        }

        // Follow only connected neighbours. A cornered archer must still be able to shoot.
        public static int Retreat(NavGrid grid, float3 from, float3 threat)
        {
            int cell = grid.Index(from);
            if (cell < 0) return -1;
            ref var nodes = ref grid.Graph.Value.Nodes;
            int at = cell;
            for (int i = 0; i < (int)math.ceil(3f/grid.Pitch); ++i)
            {
                float best = math.distancesq(grid.Center(at).xz,threat.xz);
                int next = at;
                for (int d = 0; d < 8; ++d)
                {
                    if ((nodes[at].Links & (1 << d)) == 0) continue;
                    int2 offset = Offset(d);
                    int candidate = at+offset.x+offset.y*grid.Width;
                    if ((uint)candidate >= (uint)nodes.Length || !nodes[candidate].Walkable) continue;
                    float distance = math.distancesq(grid.Center(candidate).xz,threat.xz);
                    if (distance <= best) continue;
                    best = distance;
                    next = candidate;
                }
                if (next == at) break;
                at = next;
            }
            return cell == at ? -1 : at;
        }

        public static int Nearest(NavGrid grid, float3 point, int room = -1)
        {
            int index = grid.Index(point);
            ref var nodes = ref grid.Graph.Value.Nodes;
            if (index >= 0 && nodes[index].Walkable && (room < 0 || grid.Room(index) == room)) return index;
            int best = -1;
            float score = float.MaxValue;
            for (int i = 0; i < nodes.Length; ++i)
            {
                if (!nodes[i].Walkable || (room >= 0 && grid.Room(i) != room)) continue;
                float dist = math.distancesq(point,grid.Center(i));
                if (dist < score) { best = i; score = dist; }
            }
            return best;
        }

        public static bool Linked(NavGrid grid, int from, int to)
        {
            if (from == to) return true;
            int x = to%grid.Width-from%grid.Width, z = to/grid.Width-from/grid.Width;
            if (math.abs(x) > 1 || math.abs(z) > 1) return false;
            int d = z == 0 ? (x > 0 ? 0 : 1) : x == 0 ? (z > 0 ? 2 : 3) :
                (x > 0 ? 4 : 6)+(z > 0 ? 0 : 1);
            return (grid.Graph.Value.Nodes[from].Links & (1 << d)) != 0;
        }

        // Reverse order so consuming a step never shifts a buffer.
        public static void Search(NavGrid grid, int start, int goal, DynamicBuffer<PathStep> path, int avoid = -1)
        {
            path.Clear();
            if (goal < 0 || start < 0 || goal == start) return;
            ref var nodes = ref grid.Graph.Value.Nodes;
            using var queueMemory = new NativeArray<int>(nodes.Length,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
            var queue = queueMemory;
            using var parentMemory = new NativeArray<int>(nodes.Length,Allocator.Temp);
            var parent = parentMemory;
            queue[0] = start;
            parent[start] = -1;
            int tail = 1;
            for (int h = 0; h < tail; ++h)
            {
                int at = queue[h], links = nodes[at].Links;
                for (int d = 0; d < 8; ++d)
                {
                    if ((links & (1 << d)) == 0) continue;
                    int2 off = Offset(d);
                    int next = at+off.x+off.y*grid.Width;
                    if (parent[next] != 0 || !nodes[next].Walkable) continue;
                    if (avoid >= 0 && (next == avoid || (d >= 4 &&
                        (at+off.x == avoid || at+off.y*grid.Width == avoid)))) continue;
                    parent[next] = at+1;
                    if (next == goal)
                    {
                        for (int k = next; k != start; k = parent[k]-1) path.Add(new PathStep { Cell = k });
                        return;
                    }
                    queue[tail++] = next;
                }
            }
        }

        public static float3 Follow(NavGrid grid, float3 position, DynamicBuffer<PathStep> path)
        {
            while (path.Length > 0)
            {
                var delta = (grid.Center(path[path.Length-1].Cell)-position)*new float3(1,0,1);
                if (math.lengthsq(delta) > .065f*.065f) return math.normalize(delta);
                path.RemoveAt(path.Length-1);
            }
            return default;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(FloorAssemblyStage)),UpdateAfter(typeof(FloorBuildSystem))]
    public partial struct NavGridBuildSystem : ISystem
    {
        private BlobAssetReference<FloorGraph> graph;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<FloorShapes>();
            state.RequireForUpdate<FloorBuilt>();
        }
        public void OnDestroy(ref SystemState state)
        {
            if (graph.IsCreated) graph.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.HasSingleton<NavGrid>()) return;
            if (graph.IsCreated) graph.Dispose();
            var map = SystemAPI.GetSingleton<FloorMap>();
            ref var plan = ref map.Plan.Value;
            ref var floor = ref SystemAPI.GetSingleton<FloorCatalog>().Value.Value.Floors[plan.Message.Floor-1];
            var templates = SystemAPI.GetSingletonBuffer<RoomTemplate>(true);
            var first = SystemAPI.GetComponent<RoomTerrain>(templates[floor.FirstTemplate].Prefab);
            var grid = new NavGrid { Pitch = first.Surface.Value.Pitch, Width = first.Surface.Value.Width*3,
                Origin = floor.Offset-floor.Size*.5f };
            using var cells = new NativeArray<FloorNode>(grid.Width*grid.Width,Allocator.Temp);
            using var spawnsMemory = new NativeArray<SpawnPoint>(9,Allocator.Temp);
            var spawns = spawnsMemory;
            float3 entry = default, exit = default;
            foreach (var (surface,placement,pose) in SystemAPI.Query<RefRO<RoomTerrain>,RefRO<RoomPlacement>,RefRO<LocalTransform>>())
            {
                ref var local = ref surface.ValueRO.Surface.Value;
                var transform = pose.ValueRO;
                int c = placement.ValueRO.Cell;
                FloorNavigation.Copy(ref local,placement.ValueRO,cells);
                if (c == 0) entry = transform.TransformPoint(local.Entry);
                if (c == 8) exit = transform.TransformPoint(local.Exit);
                spawns[c] = new SpawnPoint { Room = c, Post = transform.TransformPoint(local.Post),
                    Chest = transform.TransformPoint(local.Chest) };
            }
            FloorNavigation.Stitch(ref plan,grid,cells);
            var barrels = new FixedList64Bytes<int>();
            var lamps = new FixedList64Bytes<int>();
            for (int c = 0; c < 9; ++c)
            {
                barrels.Add(FloorNavigation.Reserve(grid,cells,c,spawns[c].Chest+new float3(2,0,2)));
                lamps.Add(FloorNavigation.Reserve(grid,cells,c,spawns[c].Post-new float3(2,0,2)));
            }
            FloorNavigation.SelectRegion(cells,grid.Width);
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<FloorGraph>();
            var nodes = builder.Allocate(ref root.Nodes,cells.Length);
            for (int i = 0; i < cells.Length; ++i) nodes[i] = cells[i];
            graph = grid.Graph = builder.CreateBlobAssetReference<FloorGraph>(Allocator.Persistent);
            grid.Start = FloorNavigation.Nearest(grid,entry,0);
            if (floor.Mini)
                grid.Start = FloorNavigation.FirstLanding(grid,spawns[0].Chest,grid.Start);
            grid.Goal = FloorNavigation.Nearest(grid,exit,8);
            if (grid.Start < 0 || grid.Goal < 0) throw new System.InvalidOperationException("Entry or exit disconnected");
            var owner = SystemAPI.GetSingletonEntity<FloorMap>();
            var shapes = SystemAPI.GetSingleton<FloorShapes>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            var sites = ecb.AddBuffer<SpawnPoint>(owner);
            for (int c = 0; c < 9; ++c)
            {
                var site = spawns[c];
                int post = FloorNavigation.Nearest(grid,site.Post,c);
                int chest = FloorNavigation.Nearest(grid,site.Chest,c);
                if (post < 0 || chest < 0) throw new System.InvalidOperationException("Unreachable room " + c);
                site.Post = grid.Center(post);
                site.Chest = grid.Center(chest);
                sites.Add(site);
                int edge = barrels[c], light = lamps[c];
                if (edge >= 0) FloorFixtures.Put(ecb,PropKind.Barrel,c,c,grid.Center(edge)+math.up()*.61f,
                    quaternion.identity,shapes.Barrel);
                if (light >= 0 && light != edge) FloorFixtures.Put(ecb,PropKind.Lamp,c,c,grid.Center(light)+math.up()*.8f,
                    quaternion.identity,shapes.Lamp);
            }
            float center = grid.Origin+grid.Width*grid.Pitch*.5f;
            float offset = grid.Width*grid.Pitch*.14f;
            ecb.AddComponent(owner,new GateSites {
                A = FloorNavigation.Nearest(grid,new float3(center,0,center),4),
                B = FloorNavigation.Nearest(grid,new float3(center-offset,0,center-offset),4),
                C = FloorNavigation.Nearest(grid,new float3(center+offset,0,center+offset),4) });
            ecb.AddComponent(owner,grid);
            ecb.Playback(state.EntityManager);
        }
    }

    [BurstCompile]
    [WithNone(typeof(Dead))]
    public partial struct RouteJob : IJobEntity
    {
        public NavGrid Grid;
        private void Execute(in PathRequest request, in LocalTransform pose, ref DynamicBuffer<PathStep> path)
        {
            if (path.Length > 0 && path[0].Cell == request.Goal) return;
            if (path.IsEmpty && request.Goal == Grid.Index(pose.Position)) return;
            int start = FloorNavigation.Nearest(Grid,pose.Position);
            int blocked = request.Avoid-1;
            if (blocked == start || blocked == request.Goal) blocked = -1;
            FloorNavigation.Search(Grid,start,request.Goal,path,blocked);
            // A temporarily occupied doorway may be the only way through.
            if (path.IsEmpty && blocked >= 0) FloorNavigation.Search(Grid,start,request.Goal,path);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(CommandStage),OrderFirst = true)]
    [BurstCompile]
    public partial struct PathfindSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.Dependency = new RouteJob { Grid = SystemAPI.GetSingleton<NavGrid>() }.ScheduleParallel(state.Dependency);
        }
    }
}
