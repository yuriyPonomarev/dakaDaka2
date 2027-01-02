#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.Components;
using UnityEngine;

namespace Emberdelve.Review
{
    /// <summary>Camera ways over the walk grid of a floor, for any recording.</summary>
    internal static class WalkPath
    {
        /// <summary>Pictures at the end of a flight in which the camera stands still: four seconds.</summary>
        internal const int Hold = 240;

        internal struct Step
        {
            public Vector3 Eye;
            public Quaternion Turn;
            /// <summary>The cell of the walk grid under the camera.</summary>
            public int Cell;
        }

        /// <summary>A low, slow flight of 1.5 m/s at 60 pictures a second, away from walls and around corners in wide curves. The camera
        /// stops for four seconds at the end. Empty if the way is too short.</summary>
        /// <param name="to">The last cell, or 0 to go as far as 16 m.</param>
        internal static List<Step> Plan(NavGrid grid, int from, int to)
        {
            var steps = new List<Step>();
            var cells = Route(grid,from,to);
            // Even spacing, then a wide average rounds the corners of the grid.
            var even = new List<Vector3>();
            var under = new List<int>();
            for (int i = 0; i+1 < cells.Count; ++i)
                for (int k = 0; k < 10; ++k) { even.Add(Vector3.Lerp(grid.Center(cells[i]),grid.Center(cells[i+1]),k*.1f)); under.Add(cells[i]); }
            if (even.Count < 30) { Debug.LogWarning($"[RaidSample] short flight {from}-{to}"); return steps; }
            var soft = Soften(even,Mathf.RoundToInt(20/grid.Pitch),3);
            var along = new float[soft.Count];
            for (int i = 1; i < soft.Count; ++i) along[i] = along[i-1]+Vector3.Distance(soft[i],soft[i-1]);
            float length = along[^1];
            int Behind(float d) { int i = Array.BinarySearch(along,d); return i < 0 ? ~i : i; }
            Vector3 At(float d)
            {
                int i = Mathf.Clamp(Behind(d),1,along.Length-1);
                return Vector3.LerpUnclamped(soft[i-1],soft[i],(d-along[i-1])/Mathf.Max(1e-4f,along[i]-along[i-1]));
            }
            int frames = Mathf.CeilToInt(length/1.5f*60);
            for (int k = 0; k <= frames; ++k)
            {
                float d = length*Mathf.Lerp(k/(float)frames,Mathf.SmoothStep(0,1,k/(float)frames),.5f), near = Mathf.Min(d,length-.5f);
                var ahead = At(near+5)-At(near);
                ahead.y = 0;
                steps.Add(new Step { Eye = At(d)+Vector3.up*1.25f, Turn = Quaternion.LookRotation(ahead)*Quaternion.Euler(9,0,0),
                    Cell = under[Mathf.Clamp(Behind(d),0,under.Count-1)] });
            }
            for (int k = 0; k < Hold; ++k) steps.Add(steps[^1]);
            Debug.Log(FormattableString.Invariant($"[RaidSample] flight {from}-{cells[^1]} {length:F1}m frames={steps.Count}"));
            return steps;
        }

        // The shortest way over cells with room for the camera on all sides.
        private static List<int> Route(NavGrid grid, int from, int to)
        {
            ref var nodes = ref grid.Graph.Value.Nodes;
            int width = grid.Width, clear = Mathf.Max(1,Mathf.RoundToInt(1.3f/grid.Pitch));
            var open = new bool[nodes.Length];
            for (int i = 0; i < nodes.Length; ++i)
            {
                int x = i%width, z = i/width;
                if (x < clear || z < clear || x >= width-clear || z >= width-clear) continue;
                open[i] = true;
                for (int dz = -clear; dz <= clear && open[i]; ++dz)
                for (int dx = -clear; dx <= clear && open[i]; ++dx)
                    open[i] = nodes[i+dz*width+dx].Walkable && Mathf.Abs(nodes[i+dz*width+dx].Height-nodes[i].Height) < .3f;
            }
            // The hero may stand closer to a wall than the camera may fly.
            if (!open[from])
            {
                var near = Enumerable.Range(0,nodes.Length).Where(i => open[i]).ToArray();
                if (near.Length == 0) return new List<int>();
                var start = grid.Center(from);
                from = near.OrderBy(i => Unity.Mathematics.math.distancesq(grid.Center(i),start)).First();
            }
            var before = Enumerable.Repeat(-1,nodes.Length).ToArray();
            var distance = new int[nodes.Length];
            var queue = new Queue<int>();
            queue.Enqueue(from);
            before[from] = from;
            int last = from;
            while (queue.Count > 0)
            {
                last = queue.Dequeue();
                if (to > 0 ? last == to : distance[last]*grid.Pitch >= 16) break;
                foreach (int n in new[] { 1,-1,width,-width,width+1,width-1,-width+1,-width-1 })
                {
                    int next = last+n;
                    if (next < 0 || next >= nodes.Length || !open[next] || before[next] >= 0) continue;
                    before[next] = last;
                    distance[next] = distance[last]+1;
                    queue.Enqueue(next);
                }
            }
            if (to > 0 && last != to) Debug.LogWarning($"[RaidSample] no room for the camera at {to}, the flight ends at {last}");
            var route = new List<int> { last };
            while (route[^1] != from) route.Add(before[route[^1]]);
            route.Reverse();
            return route;
        }

        /// <summary>The heading with the most open floor ahead.</summary>
        internal static float LongestView(NavGrid grid, int cell)
        {
            ref var nodes = ref grid.Graph.Value.Nodes;
            var from = grid.Center(cell);
            float best = 0, longest = -1;
            for (float yaw = 0; yaw < 360; yaw += 10)
            {
                var way = (Unity.Mathematics.float3)(Quaternion.Euler(0,yaw,0)*Vector3.forward);
                float far = 0;
                while (far < 25)
                {
                    int next = grid.Index(from+way*(far+.4f));
                    if (next < 0 || !nodes[next].Walkable || Mathf.Abs(nodes[next].Height-from.y) > 1) break;
                    far += .4f;
                }
                if (far > longest) { longest = far; best = yaw; }
            }
            return best;
        }

        /// <summary>Averages every point with its neighbours. The ends stay where they are.</summary>
        internal static List<Vector3> Soften(List<Vector3> line, int reach, int rounds)
        {
            for (int round = 0; round < rounds; ++round)
            {
                var source = line;
                line = source.Select((_,i) =>
                {
                    int r = Mathf.Min(reach,i,source.Count-1-i);
                    var sum = Vector3.zero;
                    for (int k = -r; k <= r; ++k) sum += source[i+k];
                    return sum/(2*r+1);
                }).ToList();
            }
            return line;
        }
    }
}
#endif
