using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Emberdelve.View
{
    // Turns the floors into the two layers of mist and paints them into maps.
    internal sealed partial class MistGround
    {
        /// <summary>Marks a column without a layer, in <see cref="AssignLayers"/> and <see cref="Spread"/>.</summary>
        private const float NoLayer = 1000;

        // The layer of the main floor thins out towards every edge and stair down. It goes on under the stairs up. The layer of a pit
        // reaches into its walls, where nobody sees it, so its border never shows.
        [BurstCompile]
        private struct AssignLayers : IJob
        {
            public float Texel;
            [ReadOnly] public Tiers Tiers;
            [ReadOnly] public NativeArray<float4> Stairs;
            [ReadOnly] public NativeArray<bool> Bare;
            [ReadOnly] public NativeArray<bool> Lid;
            /// <summary>Height of the layer here. y 0 where it lies, <see cref="NoLayer"/> where it does not.
            /// Nothing: where the layer of the main floor has to end.</summary>
            public NativeArray<float2> Main, Pit, Nothing;
            public NativeArray<float4> Spans;

            public void Execute()
            {
                float4 span = new float4(float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
                for (int i = 0; i < ColumnCount; ++i)
                {
                    Main[i] = Pit[i] = Nothing[i] = new float2(0, NoLayer);
                    bool falls = false;
                    for (int node = i * 2; node < i * 2 + 2; ++node)
                    {
                        if (!Tiers.Exists(node)) continue;
                        float h = Tiers.Height(node);
                        // The main floor may not reach out over the blocks in a sunken hall.
                        if (Bare[node]) { falls |= h < BlocksBelow; continue; }
                        if (Stairs[node].z > OnStairs || LowStep(node, h) || Ledge(i, h)) { falls = true; continue; }
                        if (h > Deep) { Main[i] = new float2(h, 0); span.xy = new float2(math.min(span.x, h), math.max(span.y, h)); }
                        else { Pit[i] = new float2(h, 0); span.zw = new float2(math.min(span.z, h), math.max(span.w, h)); }
                    }
                    if (Main[i].y > 0 && (falls || Pit[i].y == 0 && !Lid[i])) Nothing[i] = 0;
                }
                DropHeaps(Pit);
                LowerRubble(Main);
                Spans[0] = span;
            }

            // The last steps down into a pit lie half on its floor and hardly count as stairs. The layer of the pit would climb onto them
            // and stand over the flight as a cloud. It goes on under them instead.
            private bool LowStep(int node, float h)
            {
                if (h > Deep || Stairs[node].z <= TouchesStairs) return false;
                for (int d = 0; d < 4; ++d)
                    for (int steps = 1; steps <= 2; ++steps)
                    {
                        if (!Beside(node / 2, d, steps, out int j) || !Tiers.Open[j]) continue;
                        float drop = h - Tiers.Near(j, h);
                        if (drop > .1f && drop < .5f) return true;
                    }
                return false;
            }

            // A heap of rubble stands in the mist. The floor goes on under it.
            private void DropHeaps(NativeArray<float2> layer)
            {
                var seen = new NativeArray<bool>(layer.Length, Allocator.Temp);
                var part = new NativeList<int>(Allocator.Temp);
                var small = new NativeList<int>(Allocator.Temp);
                for (int first = 0; first < layer.Length; ++first)
                {
                    if (seen[first] || layer[first].y > 0) continue;
                    part.Clear();
                    part.Add(first);
                    seen[first] = true;
                    bool raised = false;
                    for (int k = 0; k < part.Length; ++k)
                        for (int d = 0; d < 4; ++d)
                        {
                            if (!Beside(part[k], d, 1, out int j) || layer[j].y > 0) continue;
                            float drop = layer[part[k]].x - layer[j].x;
                            raised |= drop > .25f;
                            if (seen[j] || math.abs(drop) > .25f) continue;
                            seen[j] = true;
                            part.Add(j);
                        }
                    if (raised && part.Length * Texel * Texel < 6) small.AddRange(part.AsArray());
                }
                foreach (int i in small) layer[i] = new float2(0, NoLayer);
            }

            // Stairs that end in front of a block nobody can step onto: a flight has broken down and its rubble covers the landing. The mist
            // lies on the landing. On top of the block it would hang in the air.
            private void LowerRubble(NativeArray<float2> layer)
            {
                var seen = new NativeArray<bool>(layer.Length, Allocator.Temp);
                var part = new NativeList<int>(Allocator.Temp);
                for (int first = 0; first < layer.Length; ++first)
                {
                    if (seen[first] || layer[first].y > 0) continue;
                    part.Clear();
                    part.Add(first);
                    seen[first] = true;
                    int4 stairs = 0;
                    float landing = float.MaxValue;
                    for (int k = 0; k < part.Length; ++k)
                        for (int d = 0; d < 4; ++d)
                        {
                            if (!Beside(part[k], d, 1, out int j) || !Tiers.Open[j]) continue;
                            float drop = layer[part[k]].x - Tiers.Upper[j];
                            if (math.abs(drop) < .05f)
                            {
                                if (seen[j] || layer[j].y > 0) continue;
                                seen[j] = true;
                                part.Add(j);
                            }
                            else if (drop > .45f && drop < .95f && StairsDown(j, d))
                            {
                                ++stairs[d];
                                landing = math.min(landing, Tiers.Upper[j]);
                            }
                        }
                    float area = part.Length * Texel * Texel;
                    if (area < 1 || area > 12 || math.cmax(stairs) < 8) continue;
                    foreach (int i in part) layer[i] = new float2(landing, 0);
                }
            }

            private bool StairsDown(int i, int side)
            {
                for (int steps = 0; steps < 4; ++steps)
                    if (Beside(i, side, steps, out int j) && Stairs[j * 2].z > PartOfStairs && math.dot(Stairs[j * 2].xy, Sides[side]) >= .7f) return true;
                return false;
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
                            if (!Beside(i, d, k, out int j) || !Tiers.Open[j]) { ++ends; break; }
                            float near = Tiers.Near(j, h);
                            if (math.abs(near - h) < .25f) { ++width; continue; }
                            if (h - near > 1.1f && !ClosedPit(Tiers, Lid, j)) { ++drops; ++ends; }
                            break;
                        }
                    if (width <= 4 && drops > 0 && ends == 2) return true;
                }
                return false;
            }
        }

        // Something at the main floor covers the pit here, like an altar over a crypt.
        private static bool ClosedPit(in Tiers tiers, in NativeArray<bool> lid, int i) => lid[i] && tiers.Upper[i] < MainFrom;

        // Value and distance of the nearest column with a layer.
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
                        int step = (round & 1) == 0 ? -1 : 1, i = step < 0 ? k : Near.Length - 1 - k;
                        for (int n = 0; n < 4; ++n)
                        {
                            if (!Passed(i, step, n, out int j, out float away)) continue;
                            float reach = Near[j].y + Texel * away;
                            if (reach < Near[i].y) Near[i] = new float2(Near[j].x, reach);
                        }
                    }
            }
        }

        [BurstCompile]
        private struct Paint : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float2> Main, Pit, Nothing;
            [ReadOnly] public NativeArray<bool> Lid;
            [ReadOnly] public Tiers Tiers;
            [WriteOnly] public NativeArray<half4> Pixels;
            [WriteOnly] public NativeArray<float> Floor;

            public void Execute(int i)
            {
                // The rims are only looked for where there is mist.
                float main = Share(Main[i].y, Nothing[i].y), pit = 1 - math.smoothstep(.3f, .9f, Pit[i].y);
                if (main > 0) main *= Rim(Main, i, .45f, false);
                if (pit > 0) pit *= Rim(Pit, i, 1f, true);
                if (Pit[i].x > SunkenHall) pit *= .5f;
                Pixels[i] = new half4(new float4(Foot(Main, i), main, Foot(Pit, i), pit));
                Floor[i] = Pit[i].y < Main[i].y && !Lid[i] ? Pit[i].x : Main[i].x;
            }

            // The lowest height around. So the slope the map has between two steps lies inside the upper one and its face stays clear.
            // The low steps of a sunken floor lie under the mist.
            private static float Foot(NativeArray<float2> near, int i)
            {
                float low = near[i].x;
                for (int dz = -1; dz <= 1; ++dz)
                    for (int dx = -1; dx <= 1; ++dx)
                    {
                        float other = near[Clamped(i, dx, dz)].x;
                        if (other < near[i].x - .25f) low = math.min(low, other);
                    }
                return low;
            }

            // Mist drains from the rim of a tier. Otherwise it would end there like a wall. With ground it also ends where the floor itself
            // falls away, at a stairwell or a hole. It would hang in the air there.
            private float Rim(NativeArray<float2> near, int i, float drop, bool ground)
            {
                float away = 100, low = near[i].x - drop;
                for (int dz = -4; dz <= 4; ++dz)
                    for (int dx = -4; dx <= 4; ++dx)
                    {
                        int j = Clamped(i, dx, dz);
                        if (near[j].x < low || ground && FloorUnder(j, near[i].x) < low) away = math.min(away, dx * dx + dz * dz);
                    }
                return math.smoothstep(.5f, 4.5f, math.sqrt(away));
            }

            // The floor of a column at this height or under it. Nothing to fall onto where there is none.
            private float FloorUnder(int i, float height)
            {
                const float step = .3f;
                if (!Tiers.Open[i]) return height;
                if (Tiers.Upper[i] < height + step) return Tiers.Upper[i];
                return Tiers.Lower[i] < height + step ? Tiers.Lower[i] : height;
            }

            private static int Clamped(int i, int dx, int dz) =>
                math.clamp(i / Size + dz, 0, Size - 1) * Size + math.clamp(i % Size + dx, 0, Size - 1);

            // Far from every floor lie walls and the void between the rooms.
            private static float Share(float away, float nothing) =>
                (1 - math.smoothstep(-.4f, .2f, away < nothing ? -nothing : away)) * (1 - math.smoothstep(.5f, 1.1f, away));
        }

        // Lowered parts of the main floor count over about a metre, so that no step shows as a line in the mist. The shader counts every
        // pit as lowered itself.
        [BurstCompile]
        private struct Surround : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float> WallGap, Floor;
            [WriteOnly] public NativeArray<Color32> Pixels;

            public void Execute(int i)
            {
                const int fine = Size / MapSize, reach = 4;
                int u = i % MapSize, v = i / MapSize;
                float sum = 0, all = 0;
                for (int dv = -reach; dv <= reach; ++dv)
                    for (int du = -reach; du <= reach; ++du)
                    {
                        int x = u + du, z = v + dv;
                        float near = reach + 1 - math.length(new float2(du, dv));
                        if (near <= 0 || x < 0 || z < 0 || x >= MapSize || z >= MapSize) continue;
                        float height = Floor[z * fine * Size + x * fine];
                        if (height < Deep) continue;
                        all += near;
                        sum += near * math.smoothstep(.1f, .6f, -height);
                    }
                float here = Floor[v * fine * Size + u * fine];
                float walls = 1 - math.smoothstep(1f, 6.5f, WallGap[v * fine * Size + u * fine]);
                Pixels[i] = new Color32((byte)(255 * walls), 0, all > 0 ? (byte)(255 * sum / all) : (byte)0, here <= Deep && here > SunkenHall ? (byte)255 : (byte)0);
            }
        }
    }
}
