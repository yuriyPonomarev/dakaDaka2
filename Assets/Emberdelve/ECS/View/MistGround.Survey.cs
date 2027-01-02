using Emberdelve.Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Physics;

namespace Emberdelve.View
{
    // Finds the floors, walls, stairs and galleries of a level.
    internal sealed partial class MistGround
    {
        /// <summary>Most surfaces kept per column.</summary>
        private const int MaxSurfaces = 8;
        private const float Top = 12f, Bottom = -9f;

        private struct Probe
        {
            [ReadOnly] public NativeArray<Room> Rooms;
            public float2 Origin;
            public float Texel;

            private static CollisionFilter Solids => new() { BelongsTo = ~0u, CollidesWith = (uint)CollisionLayers.World };
            public float2 At(int x, int z) => Origin + (new float2(x, z) + .5f) * Texel;
            // By the middle of the column: 512 columns do not divide evenly between three rooms.
            private static int Cell(int x, int z) => (2 * x + 1) * 3 / (2 * Size) + (2 * z + 1) * 3 / (2 * Size) * 3;

            public void Down(int x, int z, float from, float to, ref NativeList<RaycastHit> hits)
            {
                hits.Clear();
                var room = Rooms[Cell(x, z)];
                if (!room.Solid.IsCreated) return;
                var inside = math.inverse(room.Place);
                float2 at = At(x, z);
                room.Solid.Value.CastRay(new RaycastInput
                {
                    Start = math.transform(inside, new float3(at.x, from, at.y)), End = math.transform(inside, new float3(at.x, to, at.y)),
                    Filter = Solids
                }, ref hits);
            }

            /// <summary>How far one can go from here to there before something solid, or -1 if nothing is in the way.</summary>
            public float Way(float3 from, float3 to)
            {
                int column = ColumnAt(from.xz, Origin, Texel);
                var room = Rooms[Cell(column % Size, column / Size)];
                if (!room.Solid.IsCreated) return -1;
                var inside = math.inverse(room.Place);
                return room.Solid.Value.CastRay(new RaycastInput { Start = math.transform(inside, from), End = math.transform(inside, to), Filter = Solids }, out var hit)
                    ? hit.Fraction * math.distance(from, to) : -1;
            }

            public bool Free(int x, int z, float height)
            {
                var room = Rooms[Cell(x, z)];
                if (!room.Solid.IsCreated) return false;
                float2 at = At(x, z);
                return !room.Solid.Value.CalculateDistance(new PointDistanceInput
                    { Position = math.transform(math.inverse(room.Place), new float3(at.x, height, at.y)), MaxDistance = .01f, Filter = Solids });
            }
        }

        // Every surface with room to stand on, the lowest first.
        [BurstCompile]
        private struct Columns : IJobParallelFor
        {
            /// <summary>Room one needs over a surface to stand on it, in metres.</summary>
            private const float Headroom = 1.3f;

            [ReadOnly] public Probe Probe;
            [NativeDisableParallelForRestriction] public NativeArray<float> Heights;
            [NativeDisableParallelForRestriction] public NativeArray<byte> Counts;
            /// <summary>Something closes this column near the main floor, whether one can stand on it or not.</summary>
            [NativeDisableParallelForRestriction] public NativeArray<bool> Lid;

            public void Execute(int z)
            {
                var hits = new NativeList<RaycastHit>(32, Allocator.Temp);
                var found = new NativeList<float>(32, Allocator.Temp);
                for (int x = 0; x < Size; ++x)
                {
                    Probe.Down(x, z, Top, Bottom, ref hits);
                    found.Clear();
                    foreach (var hit in hits) if (hit.SurfaceNormal.y > .5f) found.Add(math.lerp(Top, Bottom, hit.Fraction));
                    found.Sort();
                    int i = z * Size + x, n = 0;
                    float last = float.MinValue;
                    foreach (float h in found) Lid[i] |= h > MainFrom && h < MainTo;
                    for (int k = 0; k < found.Length && n < MaxSurfaces; ++k)
                    {
                        float h = found[k];
                        if (h - last < .1f || !Stands(found, k) || !Probe.Free(x, z, h + .2f) || !Probe.Free(x, z, h + .75f) || !Probe.Free(x, z, h + Headroom)) continue;
                        Heights[i * MaxSurfaces + n++] = last = h;
                    }
                    Counts[i] = (byte)n;
                }
            }

            // The top of a bookcase right under a ceiling is no floor. A thin ceiling fits between the heights that are looked at.
            private static bool Stands(NativeList<float> found, int k)
            {
                for (int above = k + 1; above < found.Length && found[above] < found[k] + Headroom; ++above)
                    if (found[above] > found[k] + .2f) return false;
                return true;
            }
        }

        // Keeps what can be walked to from the walk grid, so no table tops and no wall tops, and every wide ground below the main
        // floor, with or without a way down. Then continues the floors under the rest.
        [BurstCompile]
        private struct Reach : IJob
        {
            /// <summary>The highest step one can walk up, in metres.</summary>
            private const float Step = .5f;
            /// <summary>Smallest ground below the main floor, and smallest wall, in square metres.</summary>
            private const float PitArea = 5, WallArea = 40;
            /// <summary>Farther than any distance in the level.</summary>
            private const float Unknown = 1000;

            public NavGrid Grid;
            public float2 Origin;
            public float Texel;
            [ReadOnly] public NativeArray<float> Heights;
            [ReadOnly] public NativeArray<byte> Counts;
            /// <summary>WallGap: distance to the nearest wall in metres.</summary>
            public NativeArray<float> Upper, Lower, WallGap;
            public NativeArray<bool> Open, Wall;

            public void Execute()
            {
                var seen = new NativeArray<bool>(Heights.Length, Allocator.Temp);
                var queue = new NativeQueue<int>(Allocator.Temp);
                var region = new NativeList<int>(Allocator.Temp);
                StartOnWalkGrid(queue, seen);
                Walk(queue, seen, region);
                AddLowGround(queue, seen, region);
                for (int i = 0; i < Counts.Length; ++i)
                {
                    float low = float.MaxValue, high = float.MinValue;
                    for (int k = 0; k < Counts[i]; ++k)
                    {
                        if (!seen[i * MaxSurfaces + k]) continue;
                        low = math.min(low, Heights[i * MaxSurfaces + k]);
                        high = math.max(high, Heights[i * MaxSurfaces + k]);
                    }
                    Open[i] = high >= low;
                    if (!Open[i]) continue;
                    Upper[i] = high;
                    Lower[i] = low;
                }
                FindWalls();
                ContinueFloors();
            }

            private void StartOnWalkGrid(NativeQueue<int> queue, NativeArray<bool> seen)
            {
                ref var nodes = ref Grid.Graph.Value.Nodes;
                for (int i = 0; i < Counts.Length; ++i)
                {
                    float2 at = Origin + (new float2(i % Size, i / Size) + .5f) * Texel;
                    int node = Grid.Index(new float3(at.x, 0, at.y));
                    if (node < 0 || !nodes[node].Walkable) continue;
                    for (int k = 0; k < Counts[i]; ++k)
                        if (math.abs(Heights[i * MaxSurfaces + k] - nodes[node].Height) < .3f) { seen[i * MaxSurfaces + k] = true; queue.Enqueue(i * MaxSurfaces + k); }
                }
            }

            private void AddLowGround(NativeQueue<int> queue, NativeArray<bool> seen, NativeList<int> region)
            {
                var dropped = new NativeList<int>(Allocator.Temp);
                for (int first = 0; first < Counts.Length; ++first)
                    for (int k = 0; k < Counts[first]; ++k)
                    {
                        if (seen[first * MaxSurfaces + k] || Heights[first * MaxSurfaces + k] > -.6f) continue;
                        region.Clear();
                        seen[first * MaxSurfaces + k] = true;
                        queue.Enqueue(first * MaxSurfaces + k);
                        Walk(queue, seen, region);
                        if (region.Length * Texel * Texel < PitArea) foreach (int small in region) dropped.Add(small);
                    }
                foreach (int small in dropped) seen[small] = false;
            }

            private void Walk(NativeQueue<int> queue, NativeArray<bool> seen, NativeList<int> region)
            {
                while (queue.TryDequeue(out int from))
                {
                    region.Add(from);
                    for (int d = 0; d < 4; ++d)
                    {
                        if (!Beside(from / MaxSurfaces, d, 1, out int j)) continue;
                        for (int k = 0; k < Counts[j]; ++k)
                        {
                            int to = j * MaxSurfaces + k;
                            if (seen[to] || math.abs(Heights[to] - Heights[from]) > Step) continue;
                            seen[to] = true;
                            queue.Enqueue(to);
                        }
                    }
                }
            }

            // Blocked columns form walls when they join into a long shape. Small islands are furniture.
            private void FindWalls()
            {
                var seen = new NativeArray<bool>(Open.Length, Allocator.Temp);
                var island = new NativeList<int>(Allocator.Temp);
                for (int first = 0; first < Open.Length; ++first)
                {
                    if (seen[first] || Open[first]) continue;
                    island.Clear();
                    island.Add(first);
                    seen[first] = true;
                    for (int k = 0; k < island.Length; ++k)
                        for (int d = 0; d < 4; ++d)
                        {
                            if (!Beside(island[k], d, 1, out int j) || seen[j] || Open[j]) continue;
                            seen[j] = true;
                            island.Add(j);
                        }
                    if (island.Length * Texel * Texel >= WallArea) foreach (int i in island) Wall[i] = true;
                }
            }

            private void ContinueFloors()
            {
                var known = new NativeArray<float>(Counts.Length, Allocator.Temp);
                for (int i = 0; i < known.Length; ++i)
                {
                    known[i] = Open[i] ? 0 : Unknown;
                    WallGap[i] = Wall[i] ? 0 : Unknown;
                }
                for (int step = -1; step <= 1; step += 2)
                    for (int k = 0; k < known.Length; ++k)
                    {
                        int i = step < 0 ? k : known.Length - 1 - k;
                        for (int n = 0; n < 4; ++n)
                        {
                            if (!Passed(i, step, n, out int j, out float away)) continue;
                            WallGap[i] = math.min(WallGap[i], WallGap[j] + Texel * away);
                            if (known[j] + Texel * away >= known[i]) continue;
                            known[i] = known[j] + Texel * away;
                            Upper[i] = Upper[j];
                            Lower[i] = Lower[j];
                        }
                    }
            }
        }

        // The plane through the floor around a column: x and z slope, height of the plane here, and whether it is as steep as stairs.
        [BurstCompile]
        private struct Slopes : IJobParallelFor
        {
            private const int Radius = 3;
            public float Texel;
            [ReadOnly] public Tiers Tiers;
            [NativeDisableParallelForRestriction] public NativeArray<float4> Result;

            public void Execute(int z)
            {
                for (int node = z * Size * 2; node < (z + 1) * Size * 2; ++node)
                    if (Tiers.Exists(node)) Result[node] = Fit(node / 2 % Size, z, Tiers.Height(node));
            }

            // Least squares over the floor within reach.
            private float4 Fit(int x, int z, float h)
            {
                float n = 0, sx = 0, sz = 0, sh = 0, xx = 0, zz = 0, xz = 0, xh = 0, zh = 0;
                for (int dz = -Radius; dz <= Radius; ++dz)
                    for (int dx = -Radius; dx <= Radius; ++dx)
                    {
                        int j = (z + dz) * Size + x + dx;
                        if (!Inside(x + dx, z + dz) || !Tiers.Open[j]) continue;
                        float near = Tiers.Near(j, h);
                        float2 away = new float2(dx, dz) * Texel;
                        if (math.abs(near - h) > .32f + 1.1f * math.length(away)) continue;
                        n++; sx += away.x; sz += away.y; sh += near;
                        xx += away.x * away.x; zz += away.y * away.y; xz += away.x * away.y; xh += away.x * near; zh += away.y * near;
                    }
                float2 slope = 0;
                float mean = h;
                if (n >= 18)
                {
                    float vx = xx - sx * sx / n, vz = zz - sz * sz / n, cx = xz - sx * sz / n, hx = xh - sx * sh / n, hz = zh - sz * sh / n;
                    float det = vx * vz - cx * cx;
                    if (det > 1e-4f)
                    {
                        slope = new float2(hx * vz - hz * cx, hz * vx - hx * cx) / det;
                        mean = (sh - slope.x * sx - slope.y * sz) / n;
                    }
                }
                float steep = math.length(slope);
                return new float4(slope, mean, steep > .33f && steep < 1.7f && !Terraces(x, z, h, slope) ? 1 : 0);
            }

            // Tiers of a dais rise as steeply as stairs, but in leaps. All stairs have treads of 0.2 m.
            private bool Terraces(int x, int z, float h, float2 slope)
            {
                int2 up = math.abs(slope.x) > math.abs(slope.y) ? new int2(1, 0) : new int2(0, 1);
                int leaps = 0;
                for (int dz = -Radius; dz <= Radius; ++dz)
                    for (int dx = -Radius; dx <= Radius; ++dx)
                    {
                        int2 from = new int2(x + dx, z + dz), to = from + up;
                        int i = from.y * Size + from.x, j = to.y * Size + to.x;
                        if (!Inside(from.x, from.y) || !Inside(to.x, to.y) || !Tiers.Open[i] || !Tiers.Open[j]) continue;
                        float a = Tiers.Near(i, h), b = Tiers.Near(j, h);
                        if (math.max(math.abs(a - h), math.abs(b - h)) < 1.3f && math.abs(a - b) > .32f) ++leaps;
                    }
                return leaps >= 3;
            }
        }

        // Stairs lean one way. Heaps of rubble do not. Result: the way down, how much of a stair this is, and the strength of
        // the running mist, which covers the whole width up to the walls and fades within half a metre of an open side.
        [BurstCompile]
        private struct Stairs : IJobParallelFor
        {
            private const int Radius = 3;
            [ReadOnly] public Tiers Tiers;
            [ReadOnly] public NativeArray<float4> Slope;
            [NativeDisableParallelForRestriction] public NativeArray<float4> Result;

            public void Execute(int z)
            {
                for (int node = z * Size * 2; node < (z + 1) * Size * 2; ++node)
                    if (Tiers.Exists(node)) Result[node] = Judge(node / 2 % Size, z, Tiers.Height(node));
            }

            private float4 Judge(int x, int z, float h)
            {
                float all = 0, steep = 0, sum = 0, side = 100;
                float2 way = 0;
                for (int dz = -Radius; dz <= Radius; ++dz)
                    for (int dx = -Radius; dx <= Radius; ++dx)
                    {
                        float away = math.sqrt(dx * dx + dz * dz);
                        int j = (z + dz) * Size + x + dx;
                        if (!Inside(x + dx, z + dz) || !Tiers.Open[j]) { side = math.min(side, away + 1); continue; }
                        int node = j * 2 + Tiers.Nearest(j, h);
                        if (math.abs(Tiers.Height(node) - h) > 1.3f) { side = math.min(side, away); continue; }
                        all++;
                        var slope = Slope[node];
                        if (slope.w == 0) { side = math.min(side, away); continue; }
                        steep++;
                        way += slope.xy;
                        sum += math.length(slope.xy);
                    }
                if (steep < 4 || math.length(way) < .88f * sum) return 0;
                return new float4(-math.normalize(way), math.smoothstep(.12f, .7f, steep / all), math.smoothstep(0, 2.5f, side - .5f));
            }
        }

        // A gallery has a floor under it, or goes on from such a place. A solid platform that ends in a drop all around is one too.
        // A pyramid goes down in tiers and keeps its mist. The stairs and landings that lead up to a gallery belong to it.
        // Parapets, fallen columns and blocks that stand in a sunken hall stay bare as well.
        [BurstCompile]
        private struct Galleries : IJob
        {
            [ReadOnly] public Tiers Tiers;
            [ReadOnly] public NativeArray<float4> Stairs;
            public NativeArray<bool> Bare;

            public void Execute()
            {
                FindPlatforms();
                var queue = new NativeQueue<int>(Allocator.Temp);
                for (int i = 0; i < ColumnCount; ++i)
                    if (Bare[i * 2] || Tiers.Open[i] && Tiers.Upper[i] - Tiers.Lower[i] > 2 && Tiers.Upper[i] > UpperLevel) { Bare[i * 2] = true; queue.Enqueue(i * 2); }
                while (queue.TryDequeue(out int from))
                {
                    float h = Tiers.Height(from);
                    for (int d = 0; d < 4; ++d)
                    {
                        if (!Beside(from / 2, d, 1, out int j)) continue;
                        for (int to = j * 2; to < j * 2 + 2; ++to)
                        {
                            if (!Tiers.Exists(to) || Bare[to]) continue;
                            float next = Tiers.Height(to);
                            if (math.abs(next - h) > .5f || next < .7f && Stairs[to].z <= TouchesStairs) continue;
                            Bare[to] = true;
                            queue.Enqueue(to);
                        }
                    }
                }
                FindBlocks();
            }

            // Their tops lie between the floor of the hall and the main floor, with a drop nearly all around.
            private void FindBlocks()
            {
                const float level = .25f;
                const int fewestDrops = 10, largest = 600;
                var seen = new NativeArray<bool>(ColumnCount * 2, Allocator.Temp);
                var part = new NativeList<int>(Allocator.Temp);
                for (int first = 0; first < seen.Length; ++first)
                {
                    if (seen[first] || !Tiers.Exists(first) || Tiers.Height(first) <= Deep || Tiers.Height(first) >= BlocksBelow) continue;
                    part.Clear();
                    part.Add(first);
                    seen[first] = true;
                    int drops = 0, others = 0;
                    for (int k = 0; k < part.Length; ++k)
                        for (int d = 0; d < 4; ++d)
                        {
                            if (!Beside(part[k] / 2, d, 1, out int j) || !Tiers.Open[j]) { ++others; continue; }
                            float h = Tiers.Height(part[k]);
                            int to = j * 2 + Tiers.Nearest(j, h);
                            float drop = h - Tiers.Height(to);
                            if (drop > level) ++drops;
                            else if (drop < -level) ++others;
                            else if (!seen[to]) { seen[to] = true; part.Add(to); }
                        }
                    if (part.Length <= largest && drops >= fewestDrops && drops > 3 * others) foreach (int node in part) Bare[node] = true;
                }
            }

            private void FindPlatforms()
            {
                var seen = new NativeArray<bool>(ColumnCount, Allocator.Temp);
                var part = new NativeList<int>(Allocator.Temp);
                for (int first = 0; first < ColumnCount; ++first)
                {
                    if (seen[first] || !High(first)) continue;
                    part.Clear();
                    part.Add(first);
                    seen[first] = true;
                    int drops = 0, tiers = 0;
                    for (int k = 0; k < part.Length; ++k)
                        for (int d = 0; d < 4; ++d)
                            // The next floor, if need be behind a parapet.
                            for (int away = 1; away <= 4; ++away)
                            {
                                if (!Beside(part[k], d, away, out int j)) break;
                                if (!Tiers.Open[j]) continue;
                                float drop = Tiers.Upper[part[k]] - Tiers.Upper[j];
                                if (away == 1 && math.abs(drop) <= .15f && High(j))
                                {
                                    if (!seen[j]) { seen[j] = true; part.Add(j); }
                                }
                                else if (drop > 1.15f) ++drops;
                                else if (drop > .3f) ++tiers;
                                break;
                            }
                    if (part.Length >= 60 && drops >= 20 && drops > 4 * tiers) foreach (int i in part) Bare[i * 2] = true;
                }
            }

            private bool High(int i) => Tiers.Open[i] && Tiers.Upper[i] > UpperLevel && Stairs[i * 2].z <= OnStairs;
        }
    }
}
