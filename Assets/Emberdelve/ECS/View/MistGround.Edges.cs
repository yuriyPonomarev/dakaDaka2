using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Emberdelve.View
{
    // The mist that rolls over open edges.
    internal sealed partial class MistGround
    {
        private struct Edge
        {
            /// <summary>Which of the <see cref="Sides"/> it opens to, the border between two columns it runs on and the place along it.</summary>
            public int Side, Line, Along;
            /// <summary>Lip: where the face of the wall under the edge is, along the way out.</summary>
            public float Height, Drop, Lip;
        }

        // Where the upper tier ends openly over a drop. A parapet holds the mist back.
        [BurstCompile]
        private struct Edges : IJob
        {
            [ReadOnly] public Probe Probe;
            [ReadOnly] public Tiers Tiers;
            [ReadOnly] public NativeArray<float4> Stairs;
            [ReadOnly] public NativeArray<bool> Bare;
            [ReadOnly] public NativeArray<bool> Lid;
            public NativeList<Edge> Found;

            public void Execute()
            {
                var hits = new NativeList<Unity.Physics.RaycastHit>(32, Allocator.Temp);
                for (int i = 0; i < ColumnCount; ++i)
                {
                    if (!Tiers.Open[i] || Bare[i * 2] || Stairs[i * 2].z > PartOfStairs) continue;
                    for (int d = 0; d < 4; ++d)
                        if (RealFloor(i, d)) Follow(i, d, ref hits);
                }
            }

            // Collision has narrow ledges inside visible walls. A real floor goes on for a metre behind its edge.
            private bool RealFloor(int i, int side)
            {
                int floor = 0;
                for (int k = 1; k <= 5; ++k)
                    if (Beside(i, side, -k, out int behind) && Tiers.Open[behind] && math.abs(Tiers.Upper[behind] - Tiers.Upper[i]) < .3f) ++floor;
                return floor >= 4;
            }

            // Goes outwards to the nearest floor under the edge, which decides how deep the mist can fall.
            private void Follow(int i, int side, ref NativeList<Unity.Physics.RaycastHit> hits)
            {
                float h = Tiers.Upper[i];
                for (int k = 1; k <= 4; ++k)
                {
                    if (!Beside(i, side, k, out int j)) return;
                    int x = j % Size, z = j / Size;
                    if (!Tiers.Open[j])
                    {
                        if (RollsOver(x, z, h, ref hits)) continue;
                        return;
                    }
                    if (ClosedPit(Tiers, Lid, j)) return;
                    float drop = h - (Tiers.Upper[j] < h - .1f ? Tiers.Upper[j] : Tiers.Lower[j]);
                    if (math.abs(Tiers.Upper[j] - h) < .7f || drop < 1.1f) return;
                    bool alongZ = side < 2;
                    int line = (alongZ ? i % Size : i / Size) + ((side & 1) == 0 ? k : 1 - k);
                    Found.Add(new Edge { Side = side, Line = line, Along = alongZ ? i / Size : i % Size, Height = h, Drop = drop,
                        Lip = Lip(x, z, Sides[side], h, k, line * Probe.Texel) });
                    return;
                }
            }

            // Low enough to roll over, and no wall.
            private bool RollsOver(int x, int z, float h, ref NativeList<Unity.Physics.RaycastHit> hits)
            {
                const float above = .5f, below = .3f;
                if (!Probe.Free(x, z, h + .15f) || !Probe.Free(x, z, h + above)) return false;
                Probe.Down(x, z, h + above, h - below, ref hits);
                foreach (var hit in hits) if (math.lerp(h + above, h - below, hit.Fraction) > h + .12f) return false;
                return true;
            }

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
                while (to < sorted.Count && GoesOn(sorted[to - 1], sorted[to])) ++to;
                AddRun(sorted, from, to, puffs);
                from = to;
            }
        }

        private static bool GoesOn(Edge edge, Edge next) =>
            next.Side == edge.Side && next.Line == edge.Line && next.Along - edge.Along <= 2 && math.abs(next.Height - edge.Height) < .12f;

        // One straight edge. The mist thins out at both of its ends.
        private void AddRun(List<Edge> edges, int from, int to, PuffList puffs)
        {
            float2 way = Sides[edges[from].Side], along = math.abs(way.yx);
            float length = (edges[to - 1].Along - edges[from].Along + 1) * Texel;
            if (length <= .9f) return;
            float Strength(float run) => math.saturate(math.min(run, length - run) / .2f + .6f);
            for (int k = from; k < to; ++k)
            {
                var edge = edges[k];
                int until = k + 1 < to ? edges[k + 1].Along : edge.Along + 1;
                float begin = (edge.Along - edges[from].Along) * Texel, end = until * Texel - edges[from].Along * Texel;
                float2 lip = Origin + math.abs(way) * edge.Lip + along * (edge.Along * Texel), next = lip + along * (end - begin);
                puffs.Add(new Vector3(lip.x, edge.Height, lip.y), new Vector3(next.x, edge.Height, next.y), way, edge.Drop, Strength(begin), Strength(end));
            }
        }

        // Small soft puffs, four points each at the edge itself.
        private sealed class PuffList
        {
            private const float PerMetre = 42, Strength = .64f, DeepestFall = .6f;
            private readonly List<Vector3> points = new();
            private readonly List<Vector4> corners = new(), ways = new();
            private readonly List<int> faces = new();
            private Unity.Mathematics.Random random = new(71);
            private float rest;

            /// <summary>Puffs along a piece of an edge. first and last: how strong they are at its ends.</summary>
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
                        corners.Add(new Vector4((c & 1) * 2 - 1, (c >> 1) * 2 - 1, seed, Strength * math.lerp(first, last, run)));
                        ways.Add(new Vector4(way.x, way.y, math.min(DeepestFall, drop - .2f), 0));
                    }
                    faces.Add(at); faces.Add(at + 2); faces.Add(at + 1);
                    faces.Add(at + 1); faces.Add(at + 2); faces.Add(at + 3);
                }
            }

            public Mesh Build() => BuildMesh("Floor mist falls", points, corners, ways, faces);
        }
    }
}
