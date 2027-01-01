using System.Collections.Generic;
using Emberdelve.Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.View
{
    /// <summary>
    /// The ground the floor mist lies on, read once per level from the collision of the rooms. The walk grid knows neither the
    /// tiers deeper than 2 m nor a floor under another one. Holds two tiers per column, the stairs with their way down and
    /// the open edges the mist falls from. The main floor and the pits get a layer each, which ends softly at its borders.
    /// Galleries and the stairs up to them stay bare.
    /// </summary>
    public sealed class MistGround
    {
        public struct Room
        {
            public BlobAssetReference<Unity.Physics.Collider> Solid;
            public RigidTransform Place;
        }

        public const int Size = 512;
        private const int Layers = 8;
        private const float Top = 12f, Bottom = -9f, Step = .5f;

        /// <summary>Heights of the upper and the lower tier. Equal where there is one. Continued under walls and props.</summary>
        public readonly float[] Upper = new float[Size * Size], Lower = new float[Size * Size];
        /// <summary>Somebody can stand in this column.</summary>
        public readonly bool[] Open = new bool[Size * Size];
        /// <summary>Walls, without furniture. And the distance to them in metres.</summary>
        public NativeArray<bool> Wall;
        public NativeArray<float> WallGap;
        public readonly float Texel;
        public readonly float2 Origin;

        /// <summary>r height of the main floor, g how much of its layer is here, b and a the same for the pits. Heights go on
        /// beyond their floor, so the map can be read smoothly.</summary>
        public Texture2D Map { get; private set; }
        /// <summary>The upper tier of this column is a gallery or a stair up to one.</summary>
        public readonly bool[] Bare = new bool[Size * Size];
        /// <summary>The floor the mist lies on here: the main floor, or else the pit.</summary>
        public NativeArray<float> Base;
        /// <summary>Lowest and highest main floor, lowest and highest pit. The lowest is above the highest where there is none.</summary>
        public Vector4 Span { get; private set; }
        /// <summary>A slanted box around the mist of every flight of stairs. UV: way down, row of the flight in <see cref="Steps"/>.</summary>
        public Mesh Flow { get; private set; }
        /// <summary>Three rows per flight, columns go down it. 1: height, left and right side, strength. 2: what is at these sides, see
        /// <see cref="Lay"/>. 3: three texels with the measures of the box.</summary>
        public Texture2D Steps { get; private set; }
        /// <summary>Puffs that roll over the open edges, four points each at the edge itself.
        /// UV0: corner, seed, strength. UV1: way out, depth of the fall.</summary>
        public Mesh Falls { get; private set; }

        public MistGround(NavGrid grid, NativeArray<Room> rooms)
        {
            Origin = grid.Origin;
            Texel = grid.Width * grid.Pitch / Size;
            const int columns = Size * Size;
            using var heights = new NativeArray<float>(columns * Layers, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            using var counts = new NativeArray<byte>(columns, Allocator.TempJob);
            using var upper = new NativeArray<float>(columns, Allocator.TempJob);
            using var lower = new NativeArray<float>(columns, Allocator.TempJob);
            using var open = new NativeArray<bool>(columns, Allocator.TempJob);
            var wall = Wall = new NativeArray<bool>(columns, Allocator.Persistent);
            var gap = WallGap = new NativeArray<float>(columns, Allocator.Persistent);
            using var slopes = new NativeArray<float4>(columns * 2, Allocator.TempJob);
            using var stairs = new NativeArray<float4>(columns * 2, Allocator.TempJob);
            using var pixels = new NativeArray<half4>(columns, Allocator.TempJob);
            using var edges = new NativeList<Edge>(4096, Allocator.TempJob);
            using var lid = new NativeArray<bool>(columns, Allocator.TempJob);
            using var bare = new NativeArray<bool>(columns * 2, Allocator.TempJob);
            var ground = Base = new NativeArray<float>(columns, Allocator.Persistent);
            using var spans = new NativeArray<float4>(1, Allocator.TempJob);
            using var nearMain = new NativeArray<float2>(columns, Allocator.TempJob);
            using var nearPit = new NativeArray<float2>(columns, Allocator.TempJob);
            using var nearGap = new NativeArray<float2>(columns, Allocator.TempJob);

            var probe = new Probe { Rooms = rooms, Origin = Origin, Texel = Texel };
            var job = new Columns { Probe = probe, Heights = heights, Counts = counts, Lid = lid }.Schedule(Size, 8);
            job = new Reach { Grid = grid, Origin = Origin, Texel = Texel, Heights = heights, Counts = counts, Upper = upper, Lower = lower,
                Open = open, Wall = wall, Gap = gap }.Schedule(job);
            job = new Slopes { Texel = Texel, Upper = upper, Lower = lower, Open = open, Result = slopes }.Schedule(Size, 8, job);
            job = new Stairs { Upper = upper, Lower = lower, Open = open, Slope = slopes, Result = stairs }.Schedule(Size, 8, job);
            job = new Galleries { Upper = upper, Lower = lower, Open = open, Stairs = stairs, Bare = bare }.Schedule(job);
            var rims = new Edges { Probe = probe, Upper = upper, Lower = lower, Open = open, Stairs = stairs, Bare = bare, Lid = lid, Found = edges }.Schedule(job);
            job = new Sort { Texel = Texel, Upper = upper, Lower = lower, Open = open, Stairs = stairs, Bare = bare, Lid = lid, Main = nearMain, Pit = nearPit, Gap = nearGap, Spans = spans }.Schedule(job);
            job = JobHandle.CombineDependencies(new Spread { Texel = Texel, Near = nearMain }.Schedule(job),
                new Spread { Texel = Texel, Near = nearPit }.Schedule(job), new Spread { Texel = Texel, Near = nearGap }.Schedule(job));
            job = new Paint { Main = nearMain, Pit = nearPit, Gap = nearGap, Lid = lid, Pixels = pixels, Base = ground }.Schedule(columns, 4096, job);
            rims.Complete();
            job.Complete();

            upper.CopyTo(Upper);
            lower.CopyTo(Lower);
            open.CopyTo(Open);
            for (int i = 0; i < columns; ++i) Bare[i] = bare[i * 2];
            Map = new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true)
                { name = "Floor mist ground", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Map.SetPixelData(pixels, 0);
            Map.Apply(false, true);
            Span = spans[0];
            var puffs = new PuffList();
            RunStairs(probe, upper, lower, open, slopes, stairs, bare, puffs);
            RollOverEdges(edges, puffs);
            Falls = puffs.Build();
        }

        public void Release()
        {
            CoreUtils.Destroy(Map);
            CoreUtils.Destroy(Flow);
            CoreUtils.Destroy(Steps);
            if (Base.IsCreated) { Base.Dispose(); Wall.Dispose(); WallGap.Dispose(); }
            CoreUtils.Destroy(Falls);
        }

        public int Column(float2 at)
        {
            int2 c = math.clamp((int2)math.floor((at - Origin) / Texel), 0, Size - 1);
            return c.y * Size + c.x;
        }

        /// <summary>The floor something with its foot at this height stands on.</summary>
        public float Under(float3 foot)
        {
            int i = Column(foot.xz);
            return foot.y > Upper[i] - .35f ? Upper[i] : Lower[i];
        }

        /// <summary>A straight flight of stairs the mist runs down. x and z of the ends, and the sides it falls from.</summary>
        public struct Flight
        {
            public Vector3 Top, Bottom;
            public float Width, OpenLeft, OpenRight;
        }

        public readonly List<Flight> Flights = new();

        private struct Edge
        {
            public int Side, Line, Along;
            /// <summary>Lip: where the face of the wall under the edge is, along the way out.</summary>
            public float Height, Drop, Lip;
        }

        private static readonly int2[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

        // ---------------------------------------------------------------- collision queries

        private struct Probe
        {
            [ReadOnly] public NativeArray<Room> Rooms;
            public float2 Origin;
            public float Texel;

            private static CollisionFilter Solids => new() { BelongsTo = ~0u, CollidesWith = (uint)CollisionLayers.World };
            public float2 At(int x, int z) => Origin + (new float2(x, z) + .5f) * Texel;
            // By the middle of the column: 512 columns do not divide evenly between three rooms.
            private static int Cell(int x, int z) => (2 * x + 1) * 3 / (2 * Size) + (2 * z + 1) * 3 / (2 * Size) * 3;

            public void Down(int x, int z, float from, float to, ref NativeList<Unity.Physics.RaycastHit> hits)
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
                int2 c = math.clamp((int2)math.floor((from.xz - Origin) / Texel), 0, Size - 1);
                var room = Rooms[Cell(c.x, c.y)];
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
            [ReadOnly] public Probe Probe;
            [NativeDisableParallelForRestriction] public NativeArray<float> Heights;
            [NativeDisableParallelForRestriction] public NativeArray<byte> Counts;
            /// <summary>Something closes this column near the main floor, whether one can stand on it or not.</summary>
            [NativeDisableParallelForRestriction] public NativeArray<bool> Lid;

            public void Execute(int z)
            {
                var hits = new NativeList<Unity.Physics.RaycastHit>(32, Allocator.Temp);
                var found = new NativeList<float>(32, Allocator.Temp);
                for (int x = 0; x < Size; ++x)
                {
                    Probe.Down(x, z, Top, Bottom, ref hits);
                    found.Clear();
                    foreach (var hit in hits) if (hit.SurfaceNormal.y > .5f) found.Add(math.lerp(Top, Bottom, hit.Fraction));
                    found.Sort();
                    int i = z * Size + x, n = 0;
                    float last = float.MinValue;
                    foreach (float h in found) Lid[i] |= h > -1.2f && h < 1.5f;
                    for (int k = 0; k < found.Length && n < Layers; ++k)
                    {
                        float h = found[k];
                        if (h - last < .1f || !Probe.Free(x, z, h + .2f) || !Probe.Free(x, z, h + .75f) || !Probe.Free(x, z, h + 1.3f)) continue;
                        Heights[i * Layers + n++] = last = h;
                    }
                    Counts[i] = (byte)n;
                }
            }
        }

        // Keeps what can be walked to from the walk grid, so no table tops and no wall tops, and every wide ground below the main
        // floor, with or without a way down. Then continues the floors under the rest.
        [BurstCompile]
        private struct Reach : IJob
        {
            public NavGrid Grid;
            public float2 Origin;
            public float Texel;
            [ReadOnly] public NativeArray<float> Heights;
            [ReadOnly] public NativeArray<byte> Counts;
            public NativeArray<float> Upper, Lower, Gap;
            public NativeArray<bool> Open, Wall;

            public void Execute()
            {
                ref var nodes = ref Grid.Graph.Value.Nodes;
                var seen = new NativeArray<bool>(Heights.Length, Allocator.Temp);
                var queue = new NativeQueue<int>(Allocator.Temp);
                var dropped = new NativeList<int>(Allocator.Temp);
                for (int i = 0; i < Counts.Length; ++i)
                {
                    float2 at = Origin + (new float2(i % Size, i / Size) + .5f) * Texel;
                    int node = Grid.Index(new float3(at.x, 0, at.y));
                    if (node < 0 || !nodes[node].Walkable) continue;
                    for (int k = 0; k < Counts[i]; ++k)
                        if (math.abs(Heights[i * Layers + k] - nodes[node].Height) < .3f) { seen[i * Layers + k] = true; queue.Enqueue(i * Layers + k); }
                }
                var region = new NativeList<int>(Allocator.Temp);
                Spread(queue, seen, region);
                for (int first = 0; first < Counts.Length; ++first)
                    for (int k = 0; k < Counts[first]; ++k)
                    {
                        if (seen[first * Layers + k] || Heights[first * Layers + k] > -.6f) continue;
                        region.Clear();
                        seen[first * Layers + k] = true;
                        queue.Enqueue(first * Layers + k);
                        Spread(queue, seen, region);
                        if (region.Length * Texel * Texel < 5) foreach (int small in region) dropped.Add(small);
                    }
                foreach (int small in dropped) seen[small] = false;
                for (int i = 0; i < Counts.Length; ++i)
                {
                    float low = float.MaxValue, high = float.MinValue;
                    for (int k = 0; k < Counts[i]; ++k)
                    {
                        if (!seen[i * Layers + k]) continue;
                        low = math.min(low, Heights[i * Layers + k]);
                        high = math.max(high, Heights[i * Layers + k]);
                    }
                    Open[i] = high >= low;
                    if (!Open[i]) continue;
                    Upper[i] = high;
                    Lower[i] = low;
                }
                Walls();
                var known = new NativeArray<float>(Counts.Length, Allocator.Temp);
                for (int i = 0; i < known.Length; ++i)
                {
                    known[i] = Open[i] ? 0 : 1000;
                    Gap[i] = Wall[i] ? 0 : 1000;
                }
                for (int pass = 0; pass < 2; ++pass)
                    for (int k = 0; k < known.Length; ++k)
                    {
                        int i = pass == 0 ? k : known.Length - 1 - k, x = i % Size, z = i / Size, step = pass == 0 ? -1 : 1;
                        for (int n = 0; n < 4; ++n)
                        {
                            int nx = x + (n == 1 ? 0 : n == 3 ? -step : step), nz = z + (n == 0 ? 0 : step);
                            if (nx < 0 || nz < 0 || nx >= Size || nz >= Size) continue;
                            int j = nz * Size + nx;
                            float reach = n < 2 ? Texel : Texel * 1.414f;
                            Gap[i] = math.min(Gap[i], Gap[j] + reach);
                            if (known[j] + reach >= known[i]) continue;
                            known[i] = known[j] + reach;
                            Upper[i] = Upper[j];
                            Lower[i] = Lower[j];
                        }
                    }
            }

            private void Spread(NativeQueue<int> queue, NativeArray<bool> seen, NativeList<int> region)
            {
                while (queue.TryDequeue(out int from))
                {
                    region.Add(from);
                    int i = from / Layers, x = i % Size, z = i / Size;
                    for (int d = 0; d < 4; ++d)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = z + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx < 0 || nz < 0 || nx >= Size || nz >= Size) continue;
                        int j = nz * Size + nx;
                        for (int k = 0; k < Counts[j]; ++k)
                        {
                            int to = j * Layers + k;
                            if (seen[to] || math.abs(Heights[to] - Heights[from]) > Step) continue;
                            seen[to] = true;
                            queue.Enqueue(to);
                        }
                    }
                }
            }

            // Blocked columns form walls when they join into a long shape. Small islands are furniture.
            private void Walls()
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
                    {
                        int x = island[k] % Size, z = island[k] / Size;
                        for (int d = 0; d < 4; ++d)
                        {
                            int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = z + (d == 2 ? 1 : d == 3 ? -1 : 0);
                            if (nx < 0 || nz < 0 || nx >= Size || nz >= Size) continue;
                            int j = nz * Size + nx;
                            if (seen[j] || Open[j]) continue;
                            seen[j] = true;
                            island.Add(j);
                        }
                    }
                    if (island.Length * Texel * Texel >= 40) foreach (int i in island) Wall[i] = true;
                }
            }
        }

        // The plane through the floor around a column: x and z slope, height of the plane here, and whether it is as steep as stairs.
        [BurstCompile]
        private struct Slopes : IJobParallelFor
        {
            public float Texel;
            [ReadOnly] public NativeArray<float> Upper, Lower;
            [ReadOnly] public NativeArray<bool> Open;
            [NativeDisableParallelForRestriction] public NativeArray<float4> Result;

            public void Execute(int z)
            {
                const int radius = 3;
                for (int x = 0; x < Size; ++x)
                    for (int tier = 0; tier < 2; ++tier)
                    {
                        int i = z * Size + x;
                        if (!Open[i] || tier == 1 && Lower[i] == Upper[i]) continue;
                        float h = tier == 0 ? Upper[i] : Lower[i], n = 0, sx = 0, sz = 0, sh = 0, xx = 0, zz = 0, xz = 0, xh = 0, zh = 0;
                        for (int dz = -radius; dz <= radius; ++dz)
                            for (int dx = -radius; dx <= radius; ++dx)
                            {
                                int nx = x + dx, nz = z + dz;
                                if (nx < 0 || nz < 0 || nx >= Size || nz >= Size || !Open[nz * Size + nx]) continue;
                                int j = nz * Size + nx;
                                float near = math.abs(Upper[j] - h) < math.abs(Lower[j] - h) ? Upper[j] : Lower[j];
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
                        Result[i * 2 + tier] = new float4(slope, mean, steep > .33f && steep < 1.7f && !Terraces(x, z, h, slope) ? 1 : 0);
                    }
            }

            // Tiers of a dais rise as steeply as stairs, but in leaps. All stairs have treads of 0.2 m.
            private bool Terraces(int x, int z, float h, float2 slope)
            {
                int2 up = math.abs(slope.x) > math.abs(slope.y) ? new int2(1, 0) : new int2(0, 1);
                int leaps = 0;
                for (int dz = -3; dz <= 3; ++dz)
                    for (int dx = -3; dx <= 3; ++dx)
                    {
                        int ax = x + dx, az = z + dz, bx = ax + up.x, bz = az + up.y;
                        if (ax < 0 || az < 0 || bx >= Size || bz >= Size || ax >= Size || az >= Size || !Open[az * Size + ax] || !Open[bz * Size + bx]) continue;
                        float a = Near(az * Size + ax, h), b = Near(bz * Size + bx, h);
                        if (math.max(math.abs(a - h), math.abs(b - h)) < 1.3f && math.abs(a - b) > .32f) ++leaps;
                    }
                return leaps >= 3;
            }

            private float Near(int i, float h) => math.abs(Upper[i] - h) < math.abs(Lower[i] - h) ? Upper[i] : Lower[i];
        }

        // Stairs lean one way. Heaps of rubble do not. Result: the way down, how much of a stair this is, and the strength of
        // the running sheets, which covers the whole width up to the walls
        // and fades within half a metre of an open side.
        [BurstCompile]
        private struct Stairs : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float> Upper, Lower;
            [ReadOnly] public NativeArray<bool> Open;
            [ReadOnly] public NativeArray<float4> Slope;
            [NativeDisableParallelForRestriction] public NativeArray<float4> Result;

            public void Execute(int z)
            {
                const int radius = 3;
                for (int x = 0; x < Size; ++x)
                    for (int tier = 0; tier < 2; ++tier)
                    {
                        int i = z * Size + x;
                        if (!Open[i] || tier == 1 && Lower[i] == Upper[i]) continue;
                        float h = tier == 0 ? Upper[i] : Lower[i], all = 0, steep = 0, sum = 0, side = 100;
                        float2 way = 0;
                        for (int dz = -radius; dz <= radius; ++dz)
                            for (int dx = -radius; dx <= radius; ++dx)
                            {
                                int nx = x + dx, nz = z + dz;
                                float away = math.sqrt(dx * dx + dz * dz);
                                if (nx < 0 || nz < 0 || nx >= Size || nz >= Size || !Open[nz * Size + nx]) { side = math.min(side, away + 1); continue; }
                                int j = nz * Size + nx, other = math.abs(Upper[j] - h) <= math.abs(Lower[j] - h) ? 0 : 1;
                                if (math.abs((other == 0 ? Upper[j] : Lower[j]) - h) > 1.3f) { side = math.min(side, away); continue; }
                                all++;
                                var s = Slope[j * 2 + other];
                                if (s.w == 0) { side = math.min(side, away); continue; }
                                steep++;
                                way += s.xy;
                                sum += math.length(s.xy);
                            }
                        if (steep < 4 || math.length(way) < .88f * sum) continue;
                        Result[i * 2 + tier] = new float4(-math.normalize(way), math.smoothstep(.12f, .7f, steep / all), math.smoothstep(0, 2.5f, side - .5f));
                    }
            }
        }

        // A gallery has a floor under it, or goes on from such a place. A solid platform that ends in a
        // drop all around is one too. A pyramid goes down in tiers and keeps its mist. The stairs and landings that lead up to a gallery belong to it.
        [BurstCompile]
        private struct Galleries : IJob
        {
            [ReadOnly] public NativeArray<float> Upper, Lower;
            [ReadOnly] public NativeArray<bool> Open;
            [ReadOnly] public NativeArray<float4> Stairs;
            public NativeArray<bool> Bare;

            public void Execute()
            {
                Platforms();
                var queue = new NativeQueue<int>(Allocator.Temp);
                for (int i = 0; i < Open.Length; ++i)
                    if (Bare[i * 2] || Open[i] && Upper[i] - Lower[i] > 2 && Upper[i] > 1.9f) { Bare[i * 2] = true; queue.Enqueue(i * 2); }
                while (queue.TryDequeue(out int from))
                {
                    int i = from / 2;
                    float h = (from & 1) == 0 ? Upper[i] : Lower[i];
                    for (int d = 0; d < 4; ++d)
                    {
                        int x = i % Size + Sides[d].x, z = i / Size + Sides[d].y, j = z * Size + x;
                        if (x < 0 || z < 0 || x >= Size || z >= Size || !Open[j]) continue;
                        for (int tier = 0; tier < 2; ++tier)
                        {
                            int to = j * 2 + tier;
                            float next = tier == 0 ? Upper[j] : Lower[j];
                            if (tier == 1 && next == Upper[j] || Bare[to] || math.abs(next - h) > .5f || next < .7f && Stairs[to].z <= .05f) continue;
                            Bare[to] = true;
                            queue.Enqueue(to);
                        }
                    }
                }
            }

            private void Platforms()
            {
                var seen = new NativeArray<bool>(Open.Length, Allocator.Temp);
                var part = new NativeList<int>(Allocator.Temp);
                for (int first = 0; first < Open.Length; ++first)
                {
                    if (seen[first] || !High(first)) continue;
                    part.Clear();
                    part.Add(first);
                    seen[first] = true;
                    int drops = 0, tiers = 0;
                    for (int k = 0; k < part.Length; ++k)
                        for (int d = 0; d < 4; ++d)
                        {
                            // The next floor, if need be behind a parapet.
                            float h = Upper[part[k]];
                            for (int away = 1; away <= 4; ++away)
                            {
                                int x = part[k] % Size + Sides[d].x * away, z = part[k] / Size + Sides[d].y * away, j = z * Size + x;
                                if (x < 0 || z < 0 || x >= Size || z >= Size) break;
                                if (!Open[j]) continue;
                                float drop = h - Upper[j];
                                if (away == 1 && math.abs(drop) <= .15f && High(j))
                                {
                                    if (!seen[j]) { seen[j] = true; part.Add(j); }
                                }
                                else if (drop > 1.15f) ++drops;
                                else if (drop > .3f) ++tiers;
                                break;
                            }
                        }
                    if (part.Length >= 60 && drops >= 20 && drops > 4 * tiers) foreach (int i in part) Bare[i * 2] = true;
                }
            }

            private bool High(int i) => Open[i] && Upper[i] > 1.2f && Stairs[i * 2].z <= .5f;
        }

        // Where the upper tier ends openly over a drop. A parapet holds the mist back.
        [BurstCompile]
        private struct Edges : IJob
        {
            [ReadOnly] public Probe Probe;
            [ReadOnly] public NativeArray<float> Upper, Lower;
            [ReadOnly] public NativeArray<bool> Open;
            [ReadOnly] public NativeArray<float4> Stairs;
            [ReadOnly] public NativeArray<bool> Bare;
            [ReadOnly] public NativeArray<bool> Lid;
            public NativeList<Edge> Found;

            // One can only stand some way off the wall, so the first free column below lies up to half a metre out. Looking back from there
            // finds the wall itself. Without one the border between the columns counts.
            private float Lip(int x, int z, int2 way, float h, int k, float border)
            {
                float2 at = Probe.At(x, z);
                float3 back = new float3(-way.x, 0, -way.y) * ((k + 1.5f) * Probe.Texel);
                float near = -1;
                for (float down = .15f; down < .5f; down += .2f)
                {
                    float3 from = new float3(at.x, h - down, at.y);
                    float hit = Probe.Way(from, from + back);
                    if (hit >= 0 && (near < 0 || hit < near)) near = hit;
                }
                int axis = way.x != 0 ? 0 : 1;
                return near < 0 ? border : at[axis] - way[axis] * near - Probe.Origin[axis];
            }

            public void Execute()
            {
                var hits = new NativeList<Unity.Physics.RaycastHit>(32, Allocator.Temp);
                for (int i = 0; i < Open.Length; ++i)
                {
                    if (!Open[i] || Bare[i * 2] || Stairs[i * 2].z > .3f) continue;
                    int x = i % Size, z = i / Size;
                    float h = Upper[i];
                    for (int d = 0; d < 4; ++d)
                    {
                        int2 way = new int2(d == 0 ? 1 : d == 1 ? -1 : 0, d == 2 ? 1 : d == 3 ? -1 : 0);
                        // Collision has narrow ledges inside visible walls. A real floor goes on for a metre behind its edge.
                        int floor = 0;
                        for (int k = 1; k <= 5; ++k)
                        {
                            int bx = x - way.x * k, bz = z - way.y * k, b = bz * Size + bx;
                            if (bx >= 0 && bz >= 0 && bx < Size && bz < Size && Open[b] && math.abs(Upper[b] - h) < .3f) ++floor;
                        }
                        if (floor < 4) continue;
                        for (int k = 1; k <= 4; ++k)
                        {
                            int nx = x + way.x * k, nz = z + way.y * k;
                            if (nx < 0 || nz < 0 || nx >= Size || nz >= Size) break;
                            int j = nz * Size + nx;
                            if (Open[j])
                            {
                                // An altar over a crypt is no edge.
                                if (Lid[j] && Upper[j] < -1.2f) break;
                                // The nearest floor under the edge decides how deep the mist can fall.
                                float drop = h - (Upper[j] < h - .1f ? Upper[j] : Lower[j]);
                                if (math.abs(Upper[j] - h) < .7f || drop < 1.1f) break;
                                int line = (d < 2 ? x : z) + ((d & 1) == 0 ? k : 1 - k);
                                Found.Add(new Edge { Side = d, Line = line, Along = d < 2 ? z : x, Height = h, Drop = drop, Lip = Lip(nx, nz, way, h, k, line * Probe.Texel) });
                                break;
                            }
                            // Low enough to roll over, and no wall.
                            if (!Probe.Free(nx, nz, h + .15f) || !Probe.Free(nx, nz, h + .5f)) break;
                            Probe.Down(nx, nz, h + .5f, h - .3f, ref hits);
                            bool raised = false;
                            foreach (var hit in hits) raised |= math.lerp(h + .5f, h - .3f, hit.Fraction) > h + .12f;
                            if (raised) break;
                        }
                    }
                }
            }
        }

        // The layer of the main floor thins out towards every edge and stair down. It goes on under the stairs up. The layer of a pit reaches into its walls, where
        // nobody sees it, so its border never shows.
        [BurstCompile]
        private struct Sort : IJob
        {
            private const float Deep = -1.5f;
            public float Texel;
            [ReadOnly] public NativeArray<float> Upper, Lower;
            [ReadOnly] public NativeArray<bool> Open;
            [ReadOnly] public NativeArray<float4> Stairs;
            [ReadOnly] public NativeArray<bool> Bare;
            [ReadOnly] public NativeArray<bool> Lid;
            /// <summary>Height of the layer here. y 0 where it lies, 1000 where it does not.</summary>
            public NativeArray<float2> Main, Pit, Gap;
            public NativeArray<float4> Spans;

            public void Execute()
            {
                int count = Open.Length;
                NativeArray<float2> main = Main, pit = Pit, gap = Gap;
                float4 span = new float4(float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
                for (int i = 0; i < count; ++i)
                {
                    main[i] = pit[i] = gap[i] = new float2(0, 1000);
                    if (!Open[i]) continue;
                    bool falls = false;
                    for (int tier = 0; tier < 2; ++tier)
                    {
                        float h = tier == 0 ? Upper[i] : Lower[i];
                        if (tier == 1 && h == Upper[i] || Bare[i * 2 + tier]) continue;
                        if (Stairs[i * 2 + tier].z > .5f || Ledge(i, h)) { falls = true; continue; }
                        if (h > Deep) { main[i] = new float2(h, 0); span.xy = new float2(math.min(span.x, h), math.max(span.y, h)); }
                        else { pit[i] = new float2(h, 0); span.zw = new float2(math.min(span.z, h), math.max(span.w, h)); }
                    }
                    if (main[i].y > 0 && (falls || pit[i].y == 0 && !Lid[i])) gap[i] = 0;
                }
                Heaps(pit);
                Rubble(main);
                Spans[0] = span;
            }

            // A heap of rubble stands in the mist. The floor goes on under it.
            private void Heaps(NativeArray<float2> near)
            {
                var seen = new NativeArray<bool>(near.Length, Allocator.Temp);
                var part = new NativeList<int>(Allocator.Temp);
                var small = new NativeList<int>(Allocator.Temp);
                for (int first = 0; first < near.Length; ++first)
                {
                    if (seen[first] || near[first].y > 0) continue;
                    part.Clear();
                    part.Add(first);
                    seen[first] = true;
                    bool raised = false;
                    for (int k = 0; k < part.Length; ++k)
                        for (int d = 0; d < 4; ++d)
                        {
                            int x = part[k] % Size + Sides[d].x, z = part[k] / Size + Sides[d].y, j = z * Size + x;
                            if (x < 0 || z < 0 || x >= Size || z >= Size || near[j].y > 0) continue;
                            float drop = near[part[k]].x - near[j].x;
                            raised |= drop > .25f;
                            if (seen[j] || math.abs(drop) > .25f) continue;
                            seen[j] = true;
                            part.Add(j);
                        }
                    if (raised && part.Length * Texel * Texel < 6) small.AddRange(part.AsArray());
                }
                foreach (int i in small) near[i] = new float2(0, 1000);
            }

            // Stairs that end in front of a block nobody can step onto: a flight has broken down and its rubble covers the landing. The mist
            // lies on the landing. On top of the block it would hang in the air.
            private void Rubble(NativeArray<float2> near)
            {
                var seen = new NativeArray<bool>(near.Length, Allocator.Temp);
                var part = new NativeList<int>(Allocator.Temp);
                for (int first = 0; first < near.Length; ++first)
                {
                    if (seen[first] || near[first].y > 0) continue;
                    part.Clear();
                    part.Add(first);
                    seen[first] = true;
                    int4 stairs = 0;
                    float landing = float.MaxValue;
                    for (int k = 0; k < part.Length; ++k)
                        for (int d = 0; d < 4; ++d)
                        {
                            int x = part[k] % Size + Sides[d].x, z = part[k] / Size + Sides[d].y, j = z * Size + x;
                            if (x < 0 || z < 0 || x >= Size || z >= Size || !Open[j]) continue;
                            float drop = near[part[k]].x - Upper[j];
                            if (math.abs(drop) < .05f)
                            {
                                if (seen[j] || near[j].y > 0) continue;
                                seen[j] = true;
                                part.Add(j);
                            }
                            else if (drop > .45f && drop < .95f)
                                for (int n = 0; n < 4; ++n)
                                {
                                    int ahead = (z + Sides[d].y * n) * Size + x + Sides[d].x * n;
                                    if (ahead < 0 || ahead >= near.Length || Stairs[ahead * 2].z <= .3f || math.dot(Stairs[ahead * 2].xy, Sides[d]) < .7f) continue;
                                    ++stairs[d];
                                    landing = math.min(landing, Upper[j]);
                                    break;
                                }
                        }
                    float area = part.Length * Texel * Texel;
                    if (area < 1 || area > 12 || math.cmax(stairs) < 8) continue;
                    foreach (int i in part) near[i] = new float2(landing, 0);
                }
            }

            // Collision has narrow ledges over the pits that lie inside visible walls. Mist on one would hang on the bare wall.
            private bool Ledge(int i, float h)
            {
                for (int axis = 0; axis < 4; axis += 2)
                {
                    int width = 1, drops = 0, ends = 0;
                    for (int d = axis; d < axis + 2; ++d)
                        for (int k = 1; k <= 4; ++k)
                        {
                            int x = i % Size + Sides[d].x * k, z = i / Size + Sides[d].y * k, j = z * Size + x;
                            if (x < 0 || z < 0 || x >= Size || z >= Size || !Open[j]) { ++ends; break; }
                            float near = math.abs(Upper[j] - h) <= math.abs(Lower[j] - h) ? Upper[j] : Lower[j];
                            if (math.abs(near - h) < .25f) { ++width; continue; }
                            if (h - near > 1.1f && !(Lid[j] && Upper[j] < -1.2f)) { ++drops; ++ends; }
                            break;
                        }
                    if (width <= 4 && drops > 0 && ends == 2) return true;
                }
                return false;
            }
        }

        // Value and distance of the nearest known column.
        [BurstCompile]
        private struct Spread : IJob
        {
            public float Texel;
            public NativeArray<float2> Near;

            public void Execute()
            {
                for (int round = 0; round < 4; ++round)
                    for (int k = 0; k < Near.Length; ++k)
                    {
                        int step = (round & 1) == 0 ? -1 : 1, i = step < 0 ? k : Near.Length - 1 - k, x = i % Size, z = i / Size;
                        for (int n = 0; n < 4; ++n)
                        {
                            int nx = x + (n == 1 ? 0 : n == 3 ? -step : step), nz = z + (n == 0 ? 0 : step);
                            if (nx < 0 || nz < 0 || nx >= Size || nz >= Size) continue;
                            var other = Near[nz * Size + nx];
                            float reach = other.y + (n < 2 ? Texel : Texel * 1.414f);
                            if (reach < Near[i].y) Near[i] = new float2(other.x, reach);
                        }
                    }
            }
        }

        [BurstCompile]
        private struct Paint : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float2> Main, Pit, Gap;
            [ReadOnly] public NativeArray<bool> Lid;
            [WriteOnly] public NativeArray<half4> Pixels;
            [WriteOnly] public NativeArray<float> Base;

            public void Execute(int i)
            {
                // The rims are only looked for where there is mist.
                float main = Share(Main[i].y, Gap[i].y), pit = 1 - math.smoothstep(.3f, .9f, Pit[i].y);
                if (main > 0) main *= Rim(Main, i, .45f);
                if (pit > 0) pit *= Rim(Pit, i, 1f);
                // A sunken hall gets less than a real pit.
                if (Pit[i].x > -2) pit *= .5f;
                Pixels[i] = new half4(new float4(Foot(Main, i), main, Foot(Pit, i), pit));
                Base[i] = Pit[i].y < Main[i].y && !Lid[i] ? Pit[i].x : Main[i].x;
            }

            // The lowest height around. So the slope the map has between two steps lies inside the upper one and its face stays clear.
            // The low steps of a sunken floor lie under the mist.
            private static float Foot(NativeArray<float2> near, int i)
            {
                float low = near[i].x;
                for (int dz = -1; dz <= 1; ++dz)
                    for (int dx = -1; dx <= 1; ++dx)
                    {
                        int x = math.clamp(i % Size + dx, 0, Size - 1), z = math.clamp(i / Size + dz, 0, Size - 1);
                        float other = near[z * Size + x].x;
                        if (other < near[i].x - .25f) low = math.min(low, other);
                    }
                return low;
            }

            // Mist drains from the rim of a tier. Otherwise it would end there like a wall.
            private static float Rim(NativeArray<float2> near, int i, float drop)
            {
                float away = 100;
                for (int dz = -4; dz <= 4; ++dz)
                    for (int dx = -4; dx <= 4; ++dx)
                    {
                        int x = math.clamp(i % Size + dx, 0, Size - 1), z = math.clamp(i / Size + dz, 0, Size - 1);
                        if (near[z * Size + x].x < near[i].x - drop) away = math.min(away, dx * dx + dz * dz);
                    }
                return math.smoothstep(.5f, 4.5f, math.sqrt(away));
            }

            // Far from every floor lie walls and the void between the rooms.
            private static float Share(float away, float gap) =>
                (1 - math.smoothstep(-.4f, .2f, away < gap ? -gap : away)) * (1 - math.smoothstep(.5f, 1.1f, away));
        }

        // ---------------------------------------------------------------- running mist

        private static Mesh Sheet(string name, List<Vector3> points, List<Vector4> first, List<Vector4> second, List<int> faces)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            if (faces.Count == 0) return mesh;
            mesh.SetVertices(points);
            mesh.SetUVs(0, first);
            if (second != null) mesh.SetUVs(1, second);
            mesh.SetTriangles(faces, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000);
            mesh.UploadMeshData(true);
            return mesh;
        }

        private struct Climb
        {
            public float2 Way;
            public int First, Count;
        }

        // Neighbouring steps with the same way down.
        [BurstCompile]
        private struct Flood : IJob
        {
            [ReadOnly] public NativeArray<float> Upper, Lower;
            [ReadOnly] public NativeArray<bool> Open, Bare;
            [ReadOnly] public NativeArray<float4> Slopes, Stairs;
            public NativeList<int> Nodes;
            public NativeList<Climb> Found;

            private bool Climbs(int node) =>
                Open[node / 2] && ((node & 1) == 0 || Lower[node / 2] != Upper[node / 2]) && !Bare[node] && Stairs[node].z > .3f;

            public void Execute()
            {
                var seen = new NativeArray<bool>(Size * Size * 2, Allocator.Temp);
                for (int first = 0; first < seen.Length; ++first)
                {
                    if (seen[first] || !Climbs(first)) continue;
                    float2 way = Straight(Stairs[first].xy);
                    int start = Nodes.Length;
                    Nodes.Add(first);
                    seen[first] = true;
                    for (int k = start; k < Nodes.Length; ++k)
                    {
                        int i = Nodes[k] / 2;
                        for (int d = 0; d < 4; ++d)
                        {
                            int x = i % Size + Sides[d].x, z = i / Size + Sides[d].y;
                            if (x < 0 || z < 0 || x >= Size || z >= Size) continue;
                            for (int tier = 0; tier < 2; ++tier)
                            {
                                int to = (z * Size + x) * 2 + tier;
                                if (seen[to] || !Climbs(to) || math.abs(Slopes[to].z - Slopes[Nodes[k]].z) > .6f || math.dot(Stairs[to].xy, way) < .7f) continue;
                                seen[to] = true;
                                Nodes.Add(to);
                            }
                        }
                    }
                    if (Nodes.Length - start >= 15) Found.Add(new Climb { Way = way, First = start, Count = Nodes.Length - start });
                    else Nodes.ResizeUninitialized(start);
                }
            }
        }

        // What lies beside one row of a flight. x how far its side is from the start, y how deep it falls there, -1 a wall.
        [BurstCompile]
        private struct Flank : IJobParallelFor
        {
            [ReadOnly] public Probe Probe;
            [ReadOnly] public NativeArray<float3> From;
            public float3 Out;
            [WriteOnly] public NativeArray<float2> Result;

            public void Execute(int k)
            {
                float3 from = From[k], to = from + Out, up = new float3(0, .3f, 0);
                float wall = Probe.Way(from, to), upper = Probe.Way(from + up, to + up);
                wall = wall < 0 ? upper : upper < 0 ? wall : math.min(wall, upper);
                var result = new float2(wall >= 0 ? wall : 1.5f * Probe.Texel, wall >= 0 ? -1 : 0);
                if (wall < 0)
                {
                    float3 under = new float3(0, -.5f, 0);
                    float back = Probe.Way(to + under, from + under);
                    if (back > 0)
                    {
                        result.x = math.distance(from, to) - back;
                        float3 over = from + Out * (result.x + .12f);
                        float drop = Probe.Way(over, over - new float3(0, 9, 0));
                        result.y = drop < 0 ? 9 : drop - .24f;
                    }
                }
                Result[k] = result;
            }
        }

        // A thin layer over every flight. A flight is one rectangle from wall to wall, whatever lies on its steps, so the layer has neither holes nor gaps
        // at the sides. The shader adds it up along the view ray, so it has no surface whose edge could show. From an open side the mist falls.
        private void RunStairs(Probe probe, NativeArray<float> upper, NativeArray<float> lower, NativeArray<bool> open, NativeArray<float4> slopes, NativeArray<float4> stairs, NativeArray<bool> bare, PuffList puffs)
        {
            var profiles = new List<Vector4[]>();
            var points = new List<Vector3>();
            var flow = new List<Vector4>();
            var faces = new List<int>();
            var flights = new List<(float2 Way, List<int> Part)>();
            using (var nodes = new NativeList<int>(8192, Allocator.TempJob))
            using (var found = new NativeList<Climb>(64, Allocator.TempJob))
            {
                new Flood { Upper = upper, Lower = lower, Open = open, Slopes = slopes, Stairs = stairs, Bare = bare, Nodes = nodes, Found = found }.Run();
                foreach (var climb in found)
                {
                    var part = new List<int>(climb.Count);
                    for (int k = 0; k < climb.Count; ++k) part.Add(nodes[climb.First + k]);
                    flights.Add((climb.Way, part));
                }
            }
            // Rubble on the steps can cut a flight in two.
            for (int a = 0; a < flights.Count; ++a)
                for (int b = 0; b < flights.Count; ++b)
                {
                    if (a == b || !Continues(slopes, flights[a], flights[b])) continue;
                    flights[a].Part.AddRange(flights[b].Part);
                    flights.RemoveAt(b);
                    if (b < a) --a;
                    b = -1;
                }
            foreach (var (way, part) in flights) Lay(probe, slopes, part, way, profiles, points, flow, faces, puffs);
            int length = 3;
            foreach (var row in profiles) length = math.max(length, row.Length);
            var texels = new Vector4[length * math.max(1, profiles.Count)];
            for (int v = 0; v < profiles.Count; ++v) profiles[v].CopyTo(texels, v * length);
            Steps = new Texture2D(length, math.max(1, profiles.Count), TextureFormat.RGBAFloat, false, true)
                { name = "Floor mist steps", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Steps.SetPixelData(texels, 0);
            Steps.Apply(false, true);
            Flow = Sheet("Floor mist on stairs", points, flow, null, faces);
        }

        // The second flight goes on where the first one ends, just as wide and as steep.
        private static bool Continues(NativeArray<float4> slopes, (float2 Way, List<int> Part) upper, (float2 Way, List<int> Part) lower)
        {
            if (math.dot(upper.Way, lower.Way) < .5f) return false;
            float2 left = new float2(-upper.Way.y, upper.Way.x);
            (float4 Box, float2 Ends) Measure(List<int> part)
            {
                var box = new float4(float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
                var ends = new float2(float.MinValue, float.MaxValue);
                foreach (int node in part)
                {
                    var at = new float2(node / 2 % Size, node / 2 / Size);
                    float row = math.dot(at, upper.Way), across = math.dot(at, left);
                    box = new float4(math.min(box.x, row), math.max(box.y, row), math.min(box.z, across), math.max(box.w, across));
                    ends = new float2(math.max(ends.x, slopes[node].z), math.min(ends.y, slopes[node].z));
                }
                return (box, ends);
            }
            var (a, high) = Measure(upper.Part);
            var (b, low) = Measure(lower.Part);
            return b.x > a.x && math.abs(b.x - a.y) < 10 && math.abs(a.z - b.z) < 3 && math.abs(a.w - b.w) < 3 && math.abs(high.y - low.x) < 1.2f;
        }

        private static float2 Straight(float2 way) => math.abs(way.x) > math.abs(way.y) ? new float2(math.sign(way.x), 0) : new float2(0, math.sign(way.y));

        private void Lay(Probe probe, NativeArray<float4> slopes, List<int> part, float2 way, List<Vector4[]> profiles, List<Vector3> points, List<Vector4> flow, List<int> faces, PuffList puffs)
        {
            // Rows across the flight, counted down it. Left and right as one goes down.
            const int spare = 2;
            float2 left = new float2(-way.y, way.x);
            int Row(int i) => (int)math.dot(new float2(i % Size, i / Size), way);
            int Across(int i) => (int)math.dot(new float2(i % Size, i / Size), left);
            int top = int.MaxValue, bottom = int.MinValue, low = int.MaxValue, high = int.MinValue;
            foreach (int node in part)
            {
                top = math.min(top, Row(node / 2));
                bottom = math.max(bottom, Row(node / 2));
                low = math.min(low, Across(node / 2));
                high = math.max(high, Across(node / 2));
            }
            int rows = bottom - top + 1;
            if (rows < 5) return;
            var filled = new int[high - low + 1];
            var height = new float[rows + 2 * spare];
            var count = new int[height.Length];
            foreach (int node in part)
            {
                filled[Across(node / 2) - low]++;
                height[Row(node / 2) - top + spare] += slopes[node].z;
                count[Row(node / 2) - top + spare]++;
            }
            // Single columns beside the flight do not widen it.
            int last = filled.Length - 1, begin = 0;
            while (begin < last && filled[begin] < .4f * rows) ++begin;
            while (last > begin && filled[last] < .4f * rows) --last;
            if (last - begin < 3) return;
            for (int k = spare; k < spare + rows; ++k) if (count[k] > 0) height[k] /= count[k];
            for (int k = spare + 1; k < spare + rows; ++k)
            {
                if (count[k] > 0) continue;
                int next = k;
                while (count[next] == 0) ++next;
                height[k] = math.lerp(height[k - 1], height[next], 1f / (next - k + 1));
            }
            // A heap of rubble is steep as well, but no row of it is level.
            float rough = 0;
            foreach (int node in part) rough += math.abs(((node & 1) == 0 ? Upper : Lower)[node / 2] - height[Row(node / 2) - top + spare]);
            if (rough / part.Count > .19f) return;
            float middle = (begin + last) * .5f + low;
            float2 Place(float row, float across) => Origin + (way * row + left * across + .5f) * Texel;
            // Both ends reach onto the floors there.
            for (int end = 0; end < 2; ++end)
                for (int k = 0; k < spare; ++k)
                {
                    int to = end == 0 ? spare - 1 - k : spare + rows + k, near = end == 0 ? to + 1 : to - 1;
                    int column = Column(Place(to - spare + top, middle));
                    float floor = math.abs(Upper[column] - height[near]) < math.abs(Lower[column] - height[near]) ? Upper[column] : Lower[column];
                    height[to] = math.abs(floor - height[near]) < .5f ? floor : height[near];
                }
            // Where the steps end on both sides. Negative fall: a wall. 0: something level or low beside them.
            var side = new float[2][];
            var fall = new float[2][];
            for (int s = 0; s < 2; ++s)
            {
                float2 outwards = s == 0 ? -left : left;
                float edge = s == 0 ? begin + low : last + low;
                side[s] = new float[height.Length];
                fall[s] = new float[height.Length];
                float2 begins = Place(0, edge - (s == 0 ? -1 : 1));
                float inner = math.dot(begins, left);
                using var from = new NativeArray<float3>(height.Length, Allocator.TempJob);
                using var beside = new NativeArray<float2>(height.Length, Allocator.TempJob);
                var starts = from;
                for (int k = 0; k < height.Length; ++k)
                {
                    float2 at = begins + way * ((k - spare + top) * Texel);
                    starts[k] = new float3(at.x, height[k] + .24f, at.y);
                }
                new Flank { Probe = probe, From = from, Out = new float3(outwards.x, 0, outwards.y), Result = beside }.Schedule(height.Length, 8).Complete();
                for (int k = 0; k < height.Length; ++k)
                {
                    fall[s][k] = beside[k].y;
                    side[s][k] = inner + (s == 0 ? -beside[k].x : beside[k].x);
                }
                side[s] = Even(side[s]);
                fall[s] = Even(fall[s]);
                // No row sticks out of the flight.
                var sorted = (float[])side[s].Clone();
                System.Array.Sort(sorted);
                float usual = sorted[sorted.Length / 2];
                for (int k = 0; k < height.Length; ++k) side[s][k] = s == 0 ? math.max(side[s][k], usual - .06f) : math.min(side[s][k], usual + .06f);
            }
            int open0 = 0, open1 = 0;
            var ahead = new float[height.Length];
            for (int k = 0; k < height.Length; ++k)
            {
                ahead[k] = math.dot(Place(k - spare + top, 0), way);
                if (fall[0][k] > .5f) ++open0;
                if (fall[1][k] > .5f) ++open1;
            }
            Vector3 Point(int k, float across, float up) { float2 xz = way * ahead[k] + left * across; return new Vector3(xz.x, height[k] + up, xz.y); }
            // The box follows the straight line from the top to the bottom. Steps and landings leave it a little.
            int rowsAll = height.Length;
            float length = (rowsAll - 1) * Texel, above = 0, beneath = 0;
            var line = new Vector4[rowsAll];
            var sides = new Vector4[rowsAll];
            float2 wide = new float2(float.MaxValue, float.MinValue);
            // 1 a wall, -1 a drop, 0 level ground.
            static float Kind(float drop) => drop < 0 ? 1 : -math.smoothstep(.3f, .6f, drop);
            for (int k = 0; k < rowsAll; ++k)
            {
                float off = height[k] - math.lerp(height[0], height[^1], k / (rowsAll - 1f));
                above = math.max(above, off);
                beneath = math.min(beneath, off);
                wide = new float2(math.min(wide.x, side[0][k]), math.max(wide.y, side[1][k]));
                line[k] = new Vector4(height[k], side[0][k], side[1][k], math.smoothstep(0, 4, math.min(k, rowsAll - 1 - k)));
                sides[k] = new Vector4(Kind(fall[0][k]), Kind(fall[1][k]), 0, 0);
            }
            wide += new float2(-.2f, .2f);
            float2 slab = new float2(beneath - .3f, above + .85f);
            int start = points.Count;
            for (int c = 0; c < 8; ++c)
            {
                float2 xz = way * ahead[(c & 1) == 0 ? 0 : rowsAll - 1] + left * ((c & 2) == 0 ? wide.x : wide.y);
                points.Add(new Vector3(xz.x, ((c & 1) == 0 ? height[0] : height[^1]) + ((c & 4) == 0 ? slab.x : slab.y), xz.y));
                flow.Add(new Vector4(way.x, way.y, profiles.Count, 0));
            }
            Vector3 core = (points[start] + points[start + 7]) * .5f;
            for (int q = 0; q < 6; ++q)
            {
                // Corners of one face. Its front looks outwards.
                int axis = 1 << (q >> 1), first = (q & 1) * axis, u = axis == 1 ? 2 : 1, v = axis == 4 ? 2 : 4;
                int p0 = start + first, p1 = p0 + u, p2 = p0 + v, p3 = p0 + u + v;
                bool turned = Vector3.Dot(Vector3.Cross(points[p1] - points[p0], points[p2] - points[p0]), points[p0] - core) < 0;
                faces.Add(p0); faces.Add(turned ? p2 : p1); faces.Add(turned ? p1 : p2);
                faces.Add(p3); faces.Add(turned ? p1 : p2); faces.Add(turned ? p2 : p1);
            }
            profiles.Add(line);
            profiles.Add(sides);
            profiles.Add(new[] { new Vector4(ahead[0], length, height[0], height[^1]), new Vector4(wide.x, wide.y, slab.x, slab.y), new Vector4(rowsAll, 0, 0, 0) });
            for (int s = 0; s < 2; ++s)
                for (int k = 0; k + 1 < height.Length - spare; ++k)
                {
                    if (fall[s][k] <= .5f || fall[s][k + 1] <= .5f) continue;
                    float drop = math.min(fall[s][k], fall[s][k + 1]);
                    float2 outwards = s == 0 ? -left : left;
                    float full = math.saturate((drop - .4f) / .6f);
                    // The fall begins inside the wall at its upper end. From the corner itself it would only grow dense some steps on.
                    Vector3 from = Point(k, side[s][k], 0);
                    if (k == 0 || fall[s][k - 1] <= .5f) from -= new Vector3(way.x, 0, way.y) * .3f;
                    puffs.Add(from, Point(k + 1, side[s][k + 1], 0), outwards, drop, full, full);
                }
            Flights.Add(new Flight { Top = Point(0, (side[0][0] + side[1][0]) * .5f, 0), Bottom = Point(height.Length - 1, (side[0][^1] + side[1][^1]) * .5f, 0),
                Width = side[1][height.Length / 2] - side[0][height.Length / 2], OpenRight = open0 / (float)height.Length, OpenLeft = open1 / (float)height.Length });
        }

        // A barrel on a step is no wall: the middle one of five rows counts.
        private static float[] Even(float[] source)
        {
            var result = new float[source.Length];
            var five = new float[5];
            for (int k = 0; k < source.Length; ++k)
            {
                for (int n = 0; n < 5; ++n) five[n] = source[math.clamp(k + n - 2, 0, source.Length - 1)];
                System.Array.Sort(five);
                result[k] = five[2];
            }
            return result;
        }

        // Small soft puffs, four points each at the edge itself.
        private sealed class PuffList
        {
            private const float PerMetre = 42;
            private readonly List<Vector3> points = new();
            private readonly List<Vector4> corners = new(), ways = new();
            private readonly List<int> faces = new();
            private Unity.Mathematics.Random random = new(71);
            private float rest;

            public void Add(Vector3 from, Vector3 to, float2 way, float drop, float first, float last)
            {
                rest += Vector3.Distance(from, to) * PerMetre;
                for (; rest >= 1; --rest)
                {
                    float run = random.NextFloat(), seed = random.NextFloat();
                    var lip = Vector3.Lerp(from, to, run);
                    int at = points.Count;
                    for (int c = 0; c < 4; ++c)
                    {
                        points.Add(lip);
                        corners.Add(new Vector4((c & 1) * 2 - 1, (c >> 1) * 2 - 1, seed, .64f * math.lerp(first, last, run)));
                        ways.Add(new Vector4(way.x, way.y, math.min(.6f, drop - .2f), 0));
                    }
                    faces.Add(at); faces.Add(at + 2); faces.Add(at + 1);
                    faces.Add(at + 1); faces.Add(at + 2); faces.Add(at + 3);
                }
            }

            public Mesh Build() => Sheet("Floor mist falls", points, corners, ways, faces);
        }

        // Small soft puffs roll over every open edge and sink about half a metre.
        private void RollOverEdges(NativeList<Edge> edges, PuffList puffs)
        {
            var sorted = new List<Edge>(edges.Length);
            foreach (var edge in edges) sorted.Add(edge);
            sorted.Sort((a, b) => a.Side != b.Side ? a.Side.CompareTo(b.Side) : a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Along.CompareTo(b.Along));
            for (int from = 0; from < sorted.Count;)
            {
                int to = from + 1;
                while (to < sorted.Count && sorted[to].Side == sorted[from].Side && sorted[to].Line == sorted[from].Line &&
                       sorted[to].Along - sorted[to - 1].Along <= 2 && math.abs(sorted[to].Height - sorted[to - 1].Height) < .12f) ++to;
                float2 way = Sides[sorted[from].Side], along = math.abs(way.yx);
                float length = (sorted[to - 1].Along - sorted[from].Along + 1) * Texel;
                if (length > .9f)
                    for (int k = from; k < to; ++k)
                    {
                        var edge = sorted[k];
                        float begin = (edge.Along - sorted[from].Along) * Texel, end = (k + 1 < to ? sorted[k + 1].Along : edge.Along + 1) * Texel - sorted[from].Along * Texel;
                        float2 lip = Origin + math.abs(way) * edge.Lip + along * (edge.Along * Texel), next = lip + along * (end - begin);
                        float Strength(float run) => math.saturate(math.min(run, length - run) / .2f + .6f);
                        puffs.Add(new Vector3(lip.x, edge.Height, lip.y), new Vector3(next.x, edge.Height, next.y), way, edge.Drop, Strength(begin), Strength(end));
                    }
                from = to;
            }
        }
    }
}
