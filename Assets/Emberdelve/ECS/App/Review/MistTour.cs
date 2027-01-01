#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.View;
using Unity.Mathematics;
using UnityEngine;

namespace Emberdelve.Review
{
    /// <summary>One flight through every room of a floor, down to its deep tiers and up to its galleries (-ember-sample-mist-tour).
    /// The walk grid ends 2 m under the floor, so the way is found on the ground of the mist.</summary>
    internal static class MistTour
    {
        private const int Stride = 4, Width = MistGround.Size / Stride;

        public static string Plan(MistGround ground, Vector3 start, List<(Vector3 Eye, Quaternion Turn, Vector3 Foot)> path)
        {
            const int count = Width * Width * 2;
            float pitch = ground.Texel * Stride;
            int Column(int node) { int c = node / 2; return (c / Width * Stride + Stride / 2) * MistGround.Size + c % Width * Stride + Stride / 2; }
            float Height(int node) => (node & 1) == 0 ? ground.Upper[Column(node)] : ground.Lower[Column(node)];
            Vector3 Foot(int node)
            {
                int i = Column(node);
                float2 at = ground.Origin + (new float2(i % MistGround.Size, i / MistGround.Size) + .5f) * ground.Texel;
                return new Vector3(at.x, Height(node), at.y);
            }
            var valid = new bool[count];
            for (int i = 0; i < count; ++i)
                valid[i] = ground.Open[Column(i)] && ((i & 1) == 0 || ground.Lower[Column(i)] < ground.Upper[Column(i)] - .5f);
            bool Clear(int a, int b)
            {
                Vector3 from = Foot(a), to = Foot(b);
                for (int k = 1; k < 5; ++k)
                {
                    var at = Vector3.Lerp(from, to, k / 5f);
                    int i = ground.Column(new float2(at.x, at.z));
                    if (!ground.Open[i] || Mathf.Min(Mathf.Abs(ground.Upper[i] - at.y), Mathf.Abs(ground.Lower[i] - at.y)) > .4f) return false;
                }
                return true;
            }
            var links = new int[count][];
            for (int i = 0; i < count; ++i)
            {
                var found = new List<int>();
                if (valid[i])
                    for (int dz = -1; dz <= 1; ++dz)
                        for (int dx = -1; dx <= 1; ++dx)
                        {
                            int x = i / 2 % Width + dx, z = i / 2 / Width + dz;
                            if (dx == 0 && dz == 0 || x < 0 || z < 0 || x >= Width || z >= Width) continue;
                            for (int tier = 0; tier < 2; ++tier)
                            {
                                int j = (z * Width + x) * 2 + tier;
                                if (valid[j] && Mathf.Abs(Height(j) - Height(i)) < 1.1f * (dx != 0 && dz != 0 ? 1.4f : 1) && Clear(i, j)) { found.Add(j); break; }
                            }
                        }
                links[i] = found.ToArray();
            }
            // Distance to the nearest wall, prop or edge.
            var gap = Enumerable.Repeat(1000f, count).ToArray();
            var queue = new Queue<int>();
            for (int i = 0; i < count; ++i) if (valid[i] && links[i].Length < 8) { gap[i] = 0; queue.Enqueue(i); }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                foreach (int j in links[i]) if (gap[j] > gap[i] + pitch) { gap[j] = gap[i] + pitch; queue.Enqueue(j); }
            }
            (int[] Cost, int[] Before) Reach(int from)
            {
                var cost = Enumerable.Repeat(int.MaxValue, count).ToArray();
                var before = Enumerable.Repeat(-1, count).ToArray();
                var open = new SortedSet<(int Cost, int Node)> { (0, from) };
                cost[from] = 0;
                while (open.Count > 0)
                {
                    var (c, i) = open.Min;
                    open.Remove((c, i));
                    foreach (int j in links[i])
                    {
                        int next = c + (int)(10 * Vector3.Distance(Foot(i), Foot(j)) / pitch * (1 + 3 * Mathf.Max(0, 1.6f - gap[j])));
                        if (next >= cost[j]) continue;
                        open.Remove((cost[j], j));
                        cost[j] = next;
                        before[j] = i;
                        open.Add((next, j));
                    }
                }
                return (cost, before);
            }
            int at = Enumerable.Range(0, count).Where(i => valid[i] && links[i].Length > 0).OrderBy(i => (Foot(i) - start).sqrMagnitude).First();
            var first = Reach(at);
            // The most open spot of every room, and of its deep tier (+9) and its gallery (+18) where it has one.
            var goals = new Dictionary<int, (float Worth, int Node)>();
            var size = new int[27];
            for (int i = 0; i < count; ++i)
            {
                if (first.Cost[i] == int.MaxValue) continue;
                int x = i / 2 % Width, z = i / 2 / Width, span = Width / 3, room = Mathf.Min(x / span, 2) + Mathf.Min(z / span, 2) * 3;
                float h = Height(i);
                bool gallery = h > 1.5f && (i & 1) == 0 && ground.Bare[Column(i)];
                if (Mathf.Abs(h) > .6f && h > -1.5f && !gallery) continue;
                int key = room + (gallery ? 18 : h < -1.5f ? 9 : 0);
                size[key]++;
                float2 off = new float2(x % span - span / 2, z % span - span / 2) * pitch;
                float worth = Mathf.Min(gap[i], 2.5f) * 8 - math.length(off);
                if (!goals.TryGetValue(key, out var best) || worth > best.Worth) goals[key] = (worth, i);
            }
            for (int key = 9; key < 27; ++key) if (size[key] < 12) goals.Remove(key);
            int rooms = goals.Keys.Count(k => k < 9), high = goals.Keys.Count(k => k > 17), deep = goals.Count - rooms - high;
            var nodes = new List<int> { at };
            var visited = new List<string>();
            int last = -20;
            while (goals.Count > 0)
            {
                var (cost, before) = Reach(at);
                // From a room down to its deep tier and up to its gallery, then on to the nearest room.
                int here = goals.ContainsKey(last + 9) && cost[goals[last + 9].Node] < int.MaxValue ? last + 9 : last + 18;
                var next = goals.ContainsKey(here) && cost[goals[here].Node] < int.MaxValue ? goals.First(g => g.Key == here)
                    : goals.OrderBy(g => cost[g.Value.Node] + (g.Key > 8 ? 100000 : 0)).First();
                last = next.Key % 9;
                goals.Remove(next.Key);
                visited.Add(next.Key % 9 + (next.Key > 17 ? "high" : next.Key > 8 ? "deep" : ""));
                var part = new List<int>();
                for (int i = next.Value.Node; i != at; i = before[i]) part.Add(i);
                part.Reverse();
                nodes.AddRange(part);
                at = next.Value.Node;
            }
            var line = new List<Vector3>();
            for (int i = 0; i + 1 < nodes.Count; ++i)
                for (int k = 0; k < 5; ++k) line.Add(Vector3.Lerp(Foot(nodes[i]), Foot(nodes[i + 1]), k / 5f));
            line = Soften(line, 5, 2);
            var along = new float[line.Count];
            for (int i = 1; i < line.Count; ++i) along[i] = along[i - 1] + Vector3.Distance(line[i], line[i - 1]);
            float length = along[^1];
            int frames = Mathf.CeilToInt(length / 3.8f * 60);
            Vector3 At(float d)
            {
                int f = Array.BinarySearch(along, d), i = Mathf.Clamp(f < 0 ? ~f : f, 1, line.Count - 1);
                return Vector3.Lerp(line[i - 1], line[i], (d - along[i - 1]) / Mathf.Max(1e-4f, along[i] - along[i - 1]));
            }
            var yaw = new float[frames];
            var tilt = new float[frames];
            for (int k = 0; k < frames; ++k)
            {
                float d = length * k / (frames - 1f);
                var ahead = At(Mathf.Min(length, d + 2.4f)) - At(Mathf.Max(0, Mathf.Min(d, length - 2.4f)));
                float flat = Mathf.Sqrt(ahead.x * ahead.x + ahead.z * ahead.z);
                float now = flat < .1f ? (k > 0 ? yaw[k - 1] : 0) : Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
                yaw[k] = k == 0 ? now : yaw[k - 1] + Mathf.DeltaAngle(yaw[k - 1], now);
                // The look follows the way down and up the stairs.
                tilt[k] = 9 - .55f * Mathf.Atan2(ahead.y, Mathf.Max(.5f, flat)) * Mathf.Rad2Deg;
            }
            for (int round = 0; round < 3; ++round) { yaw = Smooth(yaw, 45); tilt = Smooth(tilt, 45); }
            for (int k = 0; k < frames; ++k)
            {
                float d = length * k / (frames - 1f);
                var foot = At(d);
                path.Add((foot + Vector3.up * 1.65f, Quaternion.Euler(tilt[k], yaw[k] + 16 * Mathf.Sin(d * .33f), 0), foot));
            }
            return FormattableString.Invariant($"rooms={rooms} deep={deep} galleries={high} way={string.Join(">", visited)} length={length:F0}m frames={frames}");
        }

        /// <summary>The floors as raw numbers, to choose places and to look at them as a map.</summary>
        public static void Dump(MistGround ground, string path)
        {
            using var file = new System.IO.BinaryWriter(System.IO.File.Create(path));
            file.Write(MistGround.Size); file.Write(ground.Texel); file.Write(ground.Origin.x); file.Write(ground.Origin.y);
            foreach (float h in ground.Upper) file.Write(h);
            foreach (float h in ground.Lower) file.Write(h);
            foreach (bool open in ground.Open) file.Write(open);
            foreach (bool bare in ground.Bare) file.Write(bare);
            foreach (var f in ground.Flights)
                Debug.Log(FormattableString.Invariant($"[RaidSample] flight top={f.Top.x:F2}:{f.Top.y:F2}:{f.Top.z:F2} bottom={f.Bottom.x:F2}:{f.Bottom.y:F2}:{f.Bottom.z:F2} width={f.Width:F2} openLeft={f.OpenLeft:F2} openRight={f.OpenRight:F2}"));
            Debug.Log(FormattableString.Invariant($"[RaidSample] mist ground span={ground.Span} bare={ground.Bare.Count(b => b)} stairs={ground.Flights.Count} puffs={ground.Falls.vertexCount / 4}"));
        }

        private static float[] Smooth(float[] source, int reach)
        {
            var sum = new double[source.Length + 1];
            for (int k = 0; k < source.Length; ++k) sum[k + 1] = sum[k] + source[k];
            return source.Select((_, k) =>
            {
                int r = Math.Min(reach, Math.Min(k, source.Length - 1 - k));
                return (float)((sum[k + r + 1] - sum[k - r]) / (2 * r + 1));
            }).ToArray();
        }

        private static List<Vector3> Soften(List<Vector3> line, int reach, int rounds)
        {
            for (int round = 0; round < rounds; ++round)
            {
                var source = line;
                line = source.Select((_, i) =>
                {
                    int r = Mathf.Min(reach, Mathf.Min(i, source.Count - 1 - i));
                    var sum = Vector3.zero;
                    for (int k = -r; k <= r; ++k) sum += source[i + k];
                    return sum / (2 * r + 1);
                }).ToList();
            }
            return line;
        }
    }
}
#endif
