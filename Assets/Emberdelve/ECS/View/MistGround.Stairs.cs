using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Emberdelve.View
{
    // The mist that runs down the stairs. A flight is one rectangle from wall to wall, whatever lies on its steps, so its layer has neither
    // holes nor gaps at the sides. The shader adds it up along the view ray, so it has no surface whose edge could show.
    internal sealed partial class MistGround
    {
        private struct Climb
        {
            public float2 Way;
            public int First, Count;
        }

        // Neighbouring steps with the same way down.
        [BurstCompile]
        private struct Flood : IJob
        {
            private const int FewestSteps = 15;
            [ReadOnly] public Tiers Tiers;
            [ReadOnly] public NativeArray<bool> Bare;
            [ReadOnly] public NativeArray<float4> Slopes, Stairs;
            public NativeList<int> Nodes;
            public NativeList<Climb> Found;

            private bool Climbs(int node) => Tiers.Exists(node) && !Bare[node] && Stairs[node].z > PartOfStairs;

            public void Execute()
            {
                var seen = new NativeArray<bool>(ColumnCount * 2, Allocator.Temp);
                for (int first = 0; first < seen.Length; ++first)
                {
                    if (seen[first] || !Climbs(first)) continue;
                    float2 way = Straight(Stairs[first].xy);
                    int start = Nodes.Length;
                    Nodes.Add(first);
                    seen[first] = true;
                    for (int k = start; k < Nodes.Length; ++k)
                        for (int d = 0; d < 4; ++d)
                        {
                            if (!Beside(Nodes[k] / 2, d, 1, out int j)) continue;
                            for (int to = j * 2; to < j * 2 + 2; ++to)
                            {
                                if (seen[to] || !Climbs(to) || math.abs(Slopes[to].z - Slopes[Nodes[k]].z) > .6f || math.dot(Stairs[to].xy, way) < .7f) continue;
                                seen[to] = true;
                                Nodes.Add(to);
                            }
                        }
                    if (Nodes.Length - start >= FewestSteps) Found.Add(new Climb { Way = way, First = start, Count = Nodes.Length - start });
                    else Nodes.ResizeUninitialized(start);
                }
            }

            private static float2 Straight(float2 way) => math.abs(way.x) > math.abs(way.y) ? new float2(math.sign(way.x), 0) : new float2(0, math.sign(way.y));
        }

        // What lies beside one row of a flight. x how far its side is from the start, y how deep it falls there, -1 a wall.
        [BurstCompile]
        private struct Flank : IJobParallelFor
        {
            private const float DeepestDrop = 9;
            [ReadOnly] public Probe Probe;
            [ReadOnly] public NativeArray<float3> From;
            public float3 Out;
            [WriteOnly] public NativeArray<float2> Result;

            public void Execute(int k)
            {
                float3 from = From[k], to = from + Out, up = new float3(0, .3f, 0);
                float wall = Probe.Way(from, to), higher = Probe.Way(from + up, to + up);
                wall = wall < 0 ? higher : higher < 0 ? wall : math.min(wall, higher);
                var result = new float2(wall >= 0 ? wall : 1.5f * Probe.Texel, wall >= 0 ? -1 : 0);
                if (wall < 0)
                {
                    float3 under = new float3(0, -.5f, 0);
                    float back = Probe.Way(to + under, from + under);
                    if (back > 0)
                    {
                        result.x = math.distance(from, to) - back;
                        float3 over = from + Out * (result.x + .12f);
                        float drop = Probe.Way(over, over - new float3(0, DeepestDrop, 0));
                        result.y = drop < 0 ? DeepestDrop : drop - FlankHeight;
                    }
                }
                Result[k] = result;
            }
        }
        /// <summary>How high over the steps <see cref="Flank"/> looks for walls.</summary>
        private const float FlankHeight = .24f;

        private void RunDownStairs(Probe probe, Tiers tiers, NativeArray<float4> slopes, NativeArray<float4> stairs, NativeArray<bool> bareTiers, PuffList puffs)
        {
            var layer = new StairLayer();
            foreach (var steps in FindSteps(tiers, slopes, stairs, bareTiers))
            {
                var flight = StairFlight.Fit(this, tiers, slopes, steps);
                if (flight == null) continue;
                flight.FindSides(probe);
                layer.Add(flight);
                MarkStairs(flight.Low, flight.High);
                flight.FallFromOpenSides(puffs);
#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
                ReviewFlights.Add(flight.Describe());
#endif
            }
            (Flow, Steps) = layer.Build();
        }

        // The mist of a pit stays low around the stairs that lead down there. Its banks would stand over the last steps as clouds.
        private void MarkStairs(float3 low, float3 high)
        {
            const float near = 1, far = 3;
            if (low.y > SunkenHall) return;
            float texel = Width / MapSize;
            int2 first = math.clamp((int2)((low.xz - far - Origin) / texel), 0, MapSize - 1);
            int2 last = math.clamp((int2)((high.xz + far - Origin) / texel), 0, MapSize - 1);
            for (int v = first.y; v <= last.y; ++v)
                for (int u = first.x; u <= last.x; ++u)
                {
                    float2 at = Origin + (new float2(u, v) + .5f) * texel;
                    float away = math.length(math.max(math.max(low.xz - at, at - high.xz), 0));
                    byte mark = (byte)(255 * (1 - math.smoothstep(near, far, away)));
                    ref var cell = ref Surroundings[v * MapSize + u];
                    if (mark > cell.a) cell.a = mark;
                }
        }

        // The columns of one flight and the room they take, in columns down the way and to the left of it.
        private sealed class StepGroup
        {
            public readonly float2 Way;
            public readonly List<int> Nodes = new();
            private float2 rows = new(float.MaxValue, float.MinValue), across = new(float.MaxValue, float.MinValue), heights = new(float.MaxValue, float.MinValue);

            public StepGroup(float2 way) => Way = way;

            public void Add(int node, float height)
            {
                var at = new float2(node / 2 % Size, node / 2 / Size);
                Nodes.Add(node);
                Widen(ref rows, math.dot(at, Way));
                Widen(ref across, math.dot(at, LeftOf(Way)));
                Widen(ref heights, height);
            }

            public void Join(StepGroup other)
            {
                Nodes.AddRange(other.Nodes);
                Widen(ref rows, other.rows);
                Widen(ref across, other.across);
                Widen(ref heights, other.heights);
            }

            /// <summary>The next one goes on where this one ends, just as wide and as steep.</summary>
            public bool GoesOnIn(StepGroup next) =>
                math.dot(Way, next.Way) >= .5f && next.rows.x > rows.x && math.abs(next.rows.x - rows.y) < 10 &&
                math.all(math.abs(across - next.across) < 3) && math.abs(heights.x - next.heights.y) < 1.2f;

            private static void Widen(ref float2 range, float2 by) => range = new float2(math.min(range.x, by.x), math.max(range.y, by.y));
        }

        private static float2 LeftOf(float2 way) => new(-way.y, way.x);

        private static List<StepGroup> FindSteps(Tiers tiers, NativeArray<float4> slopes, NativeArray<float4> stairs, NativeArray<bool> bareTiers)
        {
            var groups = new List<StepGroup>();
            using (var nodes = new NativeList<int>(8192, Allocator.TempJob))
            using (var found = new NativeList<Climb>(64, Allocator.TempJob))
            {
                new Flood { Tiers = tiers, Slopes = slopes, Stairs = stairs, Bare = bareTiers, Nodes = nodes, Found = found }.Run();
                foreach (var climb in found)
                {
                    var group = new StepGroup(climb.Way);
                    for (int k = climb.First; k < climb.First + climb.Count; ++k) group.Add(nodes[k], slopes[nodes[k]].z);
                    groups.Add(group);
                }
            }
            // Rubble on the steps can cut a flight in two.
            for (int a = 0; a < groups.Count; ++a)
                for (int b = 0; b < groups.Count; ++b)
                {
                    if (a == b || !groups[a].GoesOnIn(groups[b])) continue;
                    groups[a].Join(groups[b]);
                    groups.RemoveAt(b);
                    if (b < a) --a;
                    b = -1;
                }
            return groups;
        }

        // A straight flight, row by row down its way. Side 0 is the right one as one goes down, side 1 the left one.
        private sealed class StairFlight
        {
            /// <summary>Rows that reach onto the floors at both ends.</summary>
            private const int Spare = 2;
            /// <summary>A side falls off where it is this much lower, in metres.</summary>
            private const float OpenDrop = .5f;

            private readonly float2 origin, way, left;
            private readonly float texel, rightEdge, leftEdge;
            private readonly int top;
            private readonly float[] height;
            private readonly float[] ahead;
            private readonly float[][] side = new float[2][];
            /// <summary>How deep it falls at the sides. Negative: a wall. 0: something level or low beside them.</summary>
            private readonly float[][] fall = new float[2][];

            private StairFlight(MistGround ground, float2 way, int top, float[] height, float rightEdge, float leftEdge)
            {
                origin = ground.Origin;
                texel = ground.Texel;
                this.way = way;
                left = LeftOf(way);
                this.top = top;
                this.height = height;
                this.rightEdge = rightEdge;
                this.leftEdge = leftEdge;
                ahead = new float[height.Length];
                for (int k = 0; k < height.Length; ++k) ahead[k] = math.dot(Place(k, 0), way);
            }

            private float2 Place(int k, float across) => origin + (way * (k - Spare + top) + left * across + .5f) * texel;

            private Vector3 Point(int k, float across)
            {
                float2 at = way * ahead[k] + left * across;
                return new Vector3(at.x, height[k], at.y);
            }

            /// <summary>The rectangle that fits these steps, or null where they are no flight of stairs.</summary>
            public static StairFlight Fit(MistGround ground, Tiers tiers, NativeArray<float4> slopes, StepGroup steps)
            {
                int Row(int node) => (int)math.dot(new float2(node / 2 % Size, node / 2 / Size), steps.Way);
                int Across(int node) => (int)math.dot(new float2(node / 2 % Size, node / 2 / Size), LeftOf(steps.Way));
                int top = int.MaxValue, bottom = int.MinValue, low = int.MaxValue, high = int.MinValue;
                foreach (int node in steps.Nodes)
                {
                    top = math.min(top, Row(node));
                    bottom = math.max(bottom, Row(node));
                    low = math.min(low, Across(node));
                    high = math.max(high, Across(node));
                }
                int rows = bottom - top + 1;
                if (rows < 5) return null;
                var filled = new int[high - low + 1];
                var height = new float[rows + 2 * Spare];
                var count = new int[height.Length];
                foreach (int node in steps.Nodes)
                {
                    filled[Across(node) - low]++;
                    height[Row(node) - top + Spare] += slopes[node].z;
                    count[Row(node) - top + Spare]++;
                }
                // Single columns beside the flight do not widen it.
                int last = filled.Length - 1, begin = 0;
                while (begin < last && filled[begin] < .4f * rows) ++begin;
                while (last > begin && filled[last] < .4f * rows) --last;
                if (last - begin < 3) return null;
                Average(height, count, rows);
                // A heap of rubble is steep as well, but no row of it is level.
                float rough = 0;
                foreach (int node in steps.Nodes) rough += math.abs(tiers.Height(node) - height[Row(node) - top + Spare]);
                if (rough / steps.Nodes.Count > .19f) return null;
                var flight = new StairFlight(ground, steps.Way, top, height, begin + low, last + low);
                flight.ReachOntoFloors(ground, tiers, rows, (begin + last) * .5f + low);
                return flight;
            }

            // Rows without a step lie between their neighbours.
            private static void Average(float[] height, int[] count, int rows)
            {
                for (int k = Spare; k < Spare + rows; ++k) if (count[k] > 0) height[k] /= count[k];
                for (int k = Spare + 1; k < Spare + rows; ++k)
                {
                    if (count[k] > 0) continue;
                    int next = k;
                    while (count[next] == 0) ++next;
                    height[k] = math.lerp(height[k - 1], height[next], 1f / (next - k + 1));
                }
            }

            private void ReachOntoFloors(MistGround ground, Tiers tiers, int rows, float middle)
            {
                for (int k = 0; k < Spare; ++k)
                {
                    Extend(Spare - 1 - k, Spare - k);
                    Extend(Spare + rows + k, Spare + rows + k - 1);
                }
                void Extend(int to, int near)
                {
                    float level = tiers.Near(ground.ColumnAt(Place(to, middle)), height[near]);
                    height[to] = math.abs(level - height[near]) < .5f ? level : height[near];
                }
            }

            /// <summary>Looks for walls and drops on both sides.</summary>
            public void FindSides(Probe probe)
            {
                for (int s = 0; s < 2; ++s)
                {
                    float outwards = s == 0 ? -1 : 1;
                    float2 begins = origin + (left * ((s == 0 ? rightEdge : leftEdge) - outwards) + .5f) * texel;
                    float inner = math.dot(begins, left);
                    using var from = new NativeArray<float3>(height.Length, Allocator.TempJob);
                    using var beside = new NativeArray<float2>(height.Length, Allocator.TempJob);
                    var starts = from;
                    for (int k = 0; k < height.Length; ++k)
                    {
                        float2 at = begins + way * ((k - Spare + top) * texel);
                        starts[k] = new float3(at.x, height[k] + FlankHeight, at.y);
                    }
                    new Flank { Probe = probe, From = from, Out = new float3(left.x, 0, left.y) * outwards, Result = beside }.Schedule(height.Length, 8).Complete();
                    var edge = new float[height.Length];
                    var drop = new float[height.Length];
                    for (int k = 0; k < height.Length; ++k)
                    {
                        edge[k] = inner + outwards * beside[k].x;
                        drop[k] = beside[k].y;
                    }
                    side[s] = WithoutOutliers(edge);
                    fall[s] = WithoutOutliers(drop);
                    // No row sticks out of the flight.
                    var sorted = (float[])side[s].Clone();
                    Array.Sort(sorted);
                    float usual = sorted[sorted.Length / 2];
                    for (int k = 0; k < height.Length; ++k)
                        side[s][k] = s == 0 ? math.max(side[s][k], usual - .06f) : math.min(side[s][k], usual + .06f);
                }
            }

            // A barrel on a step is no wall: the middle one of five rows counts.
            private static float[] WithoutOutliers(float[] source)
            {
                var result = new float[source.Length];
                var five = new float[5];
                for (int k = 0; k < source.Length; ++k)
                {
                    for (int n = 0; n < 5; ++n) five[n] = source[math.clamp(k + n - 2, 0, source.Length - 1)];
                    Array.Sort(five);
                    result[k] = five[2];
                }
                return result;
            }

            /// <summary>What the shader reads, three rows as in <see cref="MistGround.Steps"/>, and the corners of the box around them.</summary>
            public (Vector4[] Line, Vector4[] Sides, Vector4[] Box, Vector3[] Corners) Measure()
            {
                // The box follows the straight line from the top to the bottom. Steps and landings leave it a little.
                int rows = height.Length;
                float above = 0, beneath = 0;
                float2 wide = new float2(float.MaxValue, float.MinValue);
                var line = new Vector4[rows];
                var sides = new Vector4[rows];
                // 1 a wall, -1 a drop, 0 level ground.
                static float Kind(float drop) => drop < 0 ? 1 : -math.smoothstep(.3f, .6f, drop);
                for (int k = 0; k < rows; ++k)
                {
                    float off = height[k] - math.lerp(height[0], height[^1], k / (rows - 1f));
                    above = math.max(above, off);
                    beneath = math.min(beneath, off);
                    wide = new float2(math.min(wide.x, side[0][k]), math.max(wide.y, side[1][k]));
                    line[k] = new Vector4(height[k], side[0][k], side[1][k], math.smoothstep(0, 4, math.min(k, rows - 1 - k)));
                    sides[k] = new Vector4(Kind(fall[0][k]), Kind(fall[1][k]), 0, 0);
                }
                wide += new float2(-.2f, .2f);
                float2 slab = new float2(beneath - .3f, above + .85f);
                var box = new[] { new Vector4(ahead[0], (rows - 1) * texel, height[0], height[^1]), new Vector4(wide.x, wide.y, slab.x, slab.y), new Vector4(rows, 0, 0, 0) };
                var corners = new Vector3[8];
                for (int c = 0; c < 8; ++c)
                {
                    int end = (c & 1) == 0 ? 0 : rows - 1;
                    corners[c] = Point(end, (c & 2) == 0 ? wide.x : wide.y) + Vector3.up * ((c & 4) == 0 ? slab.x : slab.y);
                }
                return (line, sides, box, corners);
            }

            public Vector2 Way => way;
            /// <summary>The corners of the room it takes.</summary>
            public float3 Low => math.min(math.min(Point(0, side[0][0]), Point(0, side[1][0])), math.min(Point(height.Length - 1, side[0][^1]), Point(height.Length - 1, side[1][^1])));
            public float3 High => math.max(math.max(Point(0, side[0][0]), Point(0, side[1][0])), math.max(Point(height.Length - 1, side[0][^1]), Point(height.Length - 1, side[1][^1])));

            public void FallFromOpenSides(PuffList puffs)
            {
                for (int s = 0; s < 2; ++s)
                    for (int k = 0; k + 1 < height.Length - Spare; ++k)
                    {
                        if (fall[s][k] <= OpenDrop || fall[s][k + 1] <= OpenDrop) continue;
                        float drop = math.min(fall[s][k], fall[s][k + 1]), strength = math.saturate((drop - .4f) / .6f);
                        // The fall begins inside the wall at its upper end. From the corner itself it would only grow dense some steps on.
                        Vector3 from = Point(k, side[s][k]);
                        if (k == 0 || fall[s][k - 1] <= OpenDrop) from -= new Vector3(way.x, 0, way.y) * .3f;
                        puffs.Add(from, Point(k + 1, side[s][k + 1]), s == 0 ? -left : left, drop, strength, strength);
                    }
            }

#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
            internal (Vector3 Top, Vector3 Bottom, float Width, float OpenRight, float OpenLeft) Describe()
            {
                float Open(int s) => Array.FindAll(fall[s], drop => drop > OpenDrop).Length / (float)height.Length;
                int end = height.Length - 1, half = height.Length / 2;
                return (Point(0, (side[0][0] + side[1][0]) * .5f), Point(end, (side[0][end] + side[1][end]) * .5f), side[1][half] - side[0][half], Open(0), Open(1));
            }
#endif
        }

        // All flights of a level as one mesh of boxes and one texture of rows.
        private sealed class StairLayer
        {
            private readonly List<Vector4[]> rows = new();
            private readonly List<Vector3> points = new();
            private readonly List<Vector4> flow = new();
            private readonly List<int> faces = new();

            public void Add(StairFlight flight)
            {
                var (line, sides, box, corners) = flight.Measure();
                int start = points.Count;
                foreach (var corner in corners)
                {
                    points.Add(corner);
                    flow.Add(new Vector4(flight.Way.x, flight.Way.y, rows.Count, 0));
                }
                Vector3 core = (corners[0] + corners[7]) * .5f;
                for (int q = 0; q < 6; ++q)
                {
                    // Corners of one face. Its front looks outwards.
                    int axis = 1 << (q >> 1), u = axis == 1 ? 2 : 1, v = axis == 4 ? 2 : 4;
                    int p0 = (q & 1) * axis, p1 = p0 + u, p2 = p0 + v, p3 = p0 + u + v;
                    if (Vector3.Dot(Vector3.Cross(corners[p1] - corners[p0], corners[p2] - corners[p0]), corners[p0] - core) < 0) (p1, p2) = (p2, p1);
                    foreach (int corner in new[] { p0, p1, p2, p3, p2, p1 }) faces.Add(start + corner);
                }
                rows.Add(line);
                rows.Add(sides);
                rows.Add(box);
            }

            public (Mesh Boxes, Texture2D Rows) Build()
            {
                int length = 3, count = math.max(1, rows.Count);
                foreach (var row in rows) length = math.max(length, row.Length);
                var texels = new Vector4[length * count];
                for (int v = 0; v < rows.Count; ++v) rows[v].CopyTo(texels, v * length);
                var texture = new Texture2D(length, count, TextureFormat.RGBAFloat, false, true)
                    { name = "Floor mist steps", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                texture.SetPixelData(texels, 0);
                texture.Apply(false, true);
                return (BuildMesh("Floor mist on stairs", points, flow, null, faces), texture);
            }
        }
    }
}
