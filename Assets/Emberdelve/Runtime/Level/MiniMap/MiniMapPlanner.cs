using System;
using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>What fills one doorway socket of the random crypt mini-map.</summary>
    public enum SocketFill : byte { Wall, Rubble, Door, Open }

    /// <summary>
    /// Docking and door rules of the random crypt mini-map (owner's choices of 30 Nov: a 3 x 3 grid, doors closed at
    /// the start, monsters never open them). Probabilities are per doorway socket.
    /// </summary>
    [Serializable]
    public sealed class MiniMapRules
    {
        [Min(1)] public int width = 3, height = 3;
        [Tooltip("Extra links beyond the spanning tree: loops, as in the network raid (28%).")]
        [Range(0f, 1f)] public float loopChance = 0.3f;
        [Tooltip("Owner, 2 Dec 2026: no room is a dead end where its doorways allow a second way out. A room left with one link takes every other link its doorways allow, and arrangements that still leave a dead end are tried again (relaxed in the last quarter of the attempts).")]
        public bool noDeadEnds = true;
        [Tooltip("The network raid (owner, 2 Dec 2026): the start in cell 0 and the exit in the opposite corner, as the raid's plan requires.")]
        public bool fixedCorners;
        public bool reservePassage;
        [Tooltip("On a linked edge, each socket pair usable from both sides becomes a door with this chance ...")]
        [Range(0f, 1f)] public float doorChance = 0.6f;
        [Tooltip("... an open archway with this chance, and otherwise a rubble-stopped doorway. Every linked edge keeps at least one door or archway.")]
        [Range(0f, 1f)] public float openChance = 0.25f;
        [Tooltip("On an edge that is not linked, a socket pair usable from both sides is rubble with this chance, otherwise bricked up.")]
        [Range(0f, 1f)] public float unlinkedRubbleChance = 0.4f;
        [Tooltip("A usable doorway with no partner (map rim or the neighbour has none there) is rubble with this chance, otherwise bricked up.")]
        [Range(0f, 1f)] public float lonelyRubbleChance = 0.3f;
        [Tooltip("The exit room is at least this many linked steps from the start room (relaxed by one if no plan is found).")]
        [Min(1)] public int minStartExitSteps = 3;
        [Min(1)] public int attempts = 4000;
    }

    public struct MiniModuleSpec
    {
        public string id;
        public MiniMapModuleData.Role role;
        public int usableSockets;
    }

    /// <summary>One planned doorway socket in map space (cell x, y has its centre at (32x, 0, 32y)).</summary>
    public struct PlannedSocket
    {
        public Vector3 position;   // on the boundary between the cells, entry plane
        public Vector3 intoA;      // horizontal unit vector from the boundary into cell A
        public int cellA, cellB;   // cellB = -1: no partner, A's half is filled alone
        public SocketFill fill;
    }

    public sealed class MiniMapPlan
    {
        public int seed, width, height, startCell, exitCell, startExitSteps;
        public int[] cellModule, cellTurns;
        public int passage = -1;
        public readonly List<PlannedSocket> sockets = new List<PlannedSocket>();
        public readonly List<Vector2Int> links = new List<Vector2Int>();

        public Vector3 CellCentre(int cell) => new Vector3(cell % width * MiniMapPlanner.ModuleSize, 0f, cell / width * MiniMapPlanner.ModuleSize);
    }

    /// <summary>
    /// Deterministic planner for the random crypt mini-map: places modules on the grid with quarter turns so that
    /// every room is reachable through doorways usable on both sides, then decides what fills each doorway. Uses its
    /// own xorshift stream (never UnityEngine.Random), so a seed always gives the same map.
    ///
    /// Docking rules: (1) the start module and the exit module are always on the map, the others fill the remaining
    /// cells in random order; (2) every module turns by a random quarter; (3) two neighbours can link only through a
    /// doorway both of them marked usable at the same spot; (4) all rooms join through a random spanning tree grown
    /// from the start, plus random loops; with noDeadEnds every room has at least two links (owner, 2 Dec 2026);
    /// (5) the exit lies at least minStartExitSteps links from the start.
    /// Door rules: see <see cref="MiniMapRules"/>; the map rim is always wall.
    /// </summary>
    public static class MiniMapPlanner
    {
        public const float ModuleSize = 32f;

        // local socket geometry: outward unit and along unit per side (0 S, 1 E, 2 N, 3 W)
        private static readonly int[] OutX = { 0, 1, 0, -1 }, OutZ = { -1, 0, 1, 0 };
        private static readonly int[] AlongX = { 1, 0, 1, 0 }, AlongZ = { 0, 1, 0, 1 };

        private static void Turn(ref int x, ref int z, int turns)
        {
            for (int i = 0; i < (turns & 3); i++) { int t = x; x = z; z = -t; } // clockwise from above: +Z -> +X
        }

        /// <summary>Map-space key (x, z doubled to stay integral) and outward direction of a module's local socket.</summary>
        private static void SocketWorld(int cell, int width, int turns, int side, int k, out long key, out int outX, out int outZ)
        {
            int x = OutX[side] * 16 + AlongX[side] * (k == 0 ? -8 : 8);
            int z = OutZ[side] * 16 + AlongZ[side] * (k == 0 ? -8 : 8);
            int ox = OutX[side], oz = OutZ[side];
            Turn(ref x, ref z, turns);
            Turn(ref ox, ref oz, turns);
            int wx = cell % width * 32 + x, wz = cell / width * 32 + z;
            key = ((long)(wx + 100000) << 32) | (uint)(wz + 100000);
            outX = ox; outZ = oz;
        }

        public static bool TryCreate(int seed, IReadOnlyList<MiniModuleSpec> modules, MiniMapRules rules, out MiniMapPlan plan, out string reason)
        {
            plan = null;
            reason = string.Empty;
            int w = Mathf.Max(1, rules.width), h = Mathf.Max(1, rules.height), cells = w * h;
            var starts = new List<int>(); var exits = new List<int>(); var normals = new List<int>();
            for (int i = 0; i < modules.Count; i++)
            {
                if (modules[i].role == MiniMapModuleData.Role.Start) starts.Add(i);
                else if (modules[i].role == MiniMapModuleData.Role.Exit) exits.Add(i);
                else normals.Add(i);
            }
            if (starts.Count == 0 || exits.Count == 0) { reason = "the catalog needs a start and an exit module"; return false; }
            if (normals.Count + 2 < cells) { reason = "the catalog has " + (normals.Count + 2) + " modules for " + cells + " cells"; return false; }

            var rng = new XorShift(unchecked((uint)seed) ^ 0x6C8E9CF5u);
            int[] module = new int[cells], turns = new int[cells];
            var usableKeys = new Dictionary<long, List<(int cell, int ox, int oz)>>();
            bool[,] possible = new bool[cells, cells], linked = new bool[cells, cells];

            for (int attempt = 0; attempt < rules.attempts; attempt++)
            {
                int minSteps = attempt < rules.attempts / 2 ? rules.minStartExitSteps : Mathf.Max(1, rules.minStartExitSteps - 1);
                // modules: start, exit, then shuffled normals; shuffled into the cells; random quarter turns
                var pick = new List<int> { starts[rng.Next(starts.Count)], exits[rng.Next(exits.Count)] };
                var pool = new List<int>(normals);
                Shuffle(pool, ref rng);
                for (int i = 0; pick.Count < cells; i++) pick.Add(pool[i]);
                if (rules.fixedCorners)
                {
                    // start first, exit last, the rest shuffled between them
                    var middle = pick.GetRange(2, pick.Count - 2);
                    Shuffle(middle, ref rng);
                    int startModule = pick[0], exitModule = pick[1];
                    pick.Clear(); pick.Add(startModule); pick.AddRange(middle); pick.Add(exitModule);
                }
                else Shuffle(pick, ref rng);
                int startCell = -1, exitCell = -1;
                for (int c = 0; c < cells; c++)
                {
                    module[c] = pick[c];
                    turns[c] = rng.Next(4);
                    if (modules[pick[c]].role == MiniMapModuleData.Role.Start) startCell = c;
                    if (modules[pick[c]].role == MiniMapModuleData.Role.Exit) exitCell = c;
                }

                // usable doorways in map space, and which neighbour pairs share at least one
                usableKeys.Clear();
                for (int c = 0; c < cells; c++)
                    for (int s = 0; s < 8; s++)
                    {
                        if ((modules[module[c]].usableSockets & (1 << s)) == 0) continue;
                        SocketWorld(c, w, turns[c], s / 2, s % 2, out long key, out int ox, out int oz);
                        if (!usableKeys.TryGetValue(key, out var list)) usableKeys[key] = list = new List<(int, int, int)>();
                        list.Add((c, ox, oz));
                    }
                Array.Clear(possible, 0, possible.Length);
                foreach (var list in usableKeys.Values)
                    if (list.Count == 2) possible[list[0].cell, list[1].cell] = possible[list[1].cell, list[0].cell] = true;

                // spanning tree from the start over possible links (random depth-first), then loops
                Array.Clear(linked, 0, linked.Length);
                var visited = new bool[cells];
                var stack = new List<int> { startCell };
                visited[startCell] = true;
                int reached = 1;
                while (stack.Count > 0)
                {
                    int cur = stack[stack.Count - 1];
                    var next = new List<int>();
                    foreach (int n in Neighbours(cur, w, h)) if (!visited[n] && possible[cur, n]) next.Add(n);
                    if (next.Count == 0) { stack.RemoveAt(stack.Count - 1); continue; }
                    int pickN = next[rng.Next(next.Count)];
                    linked[cur, pickN] = linked[pickN, cur] = true;
                    visited[pickN] = true; reached++;
                    stack.Add(pickN);
                }
                if (reached < cells) continue;
                for (int c = 0; c < cells; c++)
                    foreach (int n in Neighbours(c, w, h))
                        if (n > c && possible[c, n] && !linked[c, n] && rng.Next01() < rules.loopChance)
                            linked[c, n] = linked[n, c] = true;
                if (rules.noDeadEnds)
                {
                    for (int c = 0; c < cells; c++)
                        if (Degree(c, linked, w, h) < 2)
                            foreach (int n in Neighbours(c, w, h))
                                if (possible[c, n]) linked[c, n] = linked[n, c] = true;
                    if (attempt < rules.attempts * 3 / 4 && DeadEnds(linked, w, h) > 0) continue;
                }
                int steps = Steps(startCell, exitCell, linked, w, h);
                if (steps < minSteps) continue;

                // accepted: fill every usable doorway
                plan = new MiniMapPlan { seed = seed, width = w, height = h, startCell = startCell, exitCell = exitCell, startExitSteps = steps,
                    cellModule = (int[])module.Clone(), cellTurns = (int[])turns.Clone() };
                for (int c = 0; c < cells; c++)
                    foreach (int n in Neighbours(c, w, h))
                        if (n > c && linked[c, n]) plan.links.Add(new Vector2Int(c, n));
                var pairByEdge = new Dictionary<long, List<int>>();
                foreach (var kv in usableKeys)
                {
                    var list = kv.Value;
                    var a = list[0];
                    Vector3 pos = KeyToPosition(kv.Key);
                    if (list.Count == 1)
                    {
                        plan.sockets.Add(new PlannedSocket { position = pos, intoA = new Vector3(-a.ox, 0, -a.oz), cellA = a.cell, cellB = -1,
                            fill = rng.Next01() < rules.lonelyRubbleChance ? SocketFill.Rubble : SocketFill.Wall });
                        continue;
                    }
                    var b = list[1];
                    int ca = Mathf.Min(a.cell, b.cell), cb = Mathf.Max(a.cell, b.cell);
                    var first = a.cell == ca ? a : b;
                    SocketFill fill;
                    if (linked[ca, cb])
                    {
                        float r = rng.Next01();
                        fill = r < rules.doorChance ? SocketFill.Door : r < rules.doorChance + rules.openChance ? SocketFill.Open : SocketFill.Rubble;
                    }
                    else fill = rng.Next01() < rules.unlinkedRubbleChance ? SocketFill.Rubble : SocketFill.Wall;
                    long edge = ((long)ca << 16) | (uint)cb;
                    if (!pairByEdge.TryGetValue(edge, out var idx)) pairByEdge[edge] = idx = new List<int>();
                    idx.Add(plan.sockets.Count);
                    plan.sockets.Add(new PlannedSocket { position = pos, intoA = new Vector3(-first.ox, 0, -first.oz), cellA = ca, cellB = cb, fill = fill });
                }
                // every linked edge keeps a way through
                foreach (var kv in pairByEdge)
                {
                    int ca = (int)(kv.Key >> 16), cb = (int)(kv.Key & 0xFFFF);
                    if (!linked[ca, cb]) continue;
                    bool through = false;
                    foreach (int i in kv.Value) if (plan.sockets[i].fill == SocketFill.Door || plan.sockets[i].fill == SocketFill.Open) through = true;
                    if (through) continue;
                    int fix = kv.Value[rng.Next(kv.Value.Count)];
                    var s = plan.sockets[fix]; s.fill = SocketFill.Door; plan.sockets[fix] = s;
                }
                // stable order (dictionary order is not part of the contract)
                plan.sockets.Sort((p, q) => p.position.x != q.position.x ? p.position.x.CompareTo(q.position.x) : p.position.z.CompareTo(q.position.z));
                if (rules.reservePassage)
                {
                    plan.passage = CryptPassage.Select(plan, modules);
                    if (plan.passage < 0) { plan = null; continue; }
                }
                return true;
            }
            reason = "no connected arrangement in " + rules.attempts + " attempts (too few usable doorways?)";
            return false;
        }

        private static Vector3 KeyToPosition(long key) => new Vector3((int)(key >> 32) - 100000, 0f, (int)(uint)(key & 0xFFFFFFFF) - 100000);

        private static IEnumerable<int> Neighbours(int c, int w, int h)
        {
            int x = c % w, y = c / w;
            if (x > 0) yield return c - 1;
            if (x < w - 1) yield return c + 1;
            if (y > 0) yield return c - w;
            if (y < h - 1) yield return c + w;
        }

        private static int Degree(int c, bool[,] linked, int w, int h)
        {
            int d = 0;
            foreach (int n in Neighbours(c, w, h)) if (linked[c, n]) d++;
            return d;
        }

        /// <summary>Rooms with a single link (a 1 x 1 map has none).</summary>
        public static int DeadEnds(bool[,] linked, int w, int h)
        {
            int dead = 0;
            for (int c = 0; c < w * h; c++) if (w * h > 1 && Degree(c, linked, w, h) < 2) dead++;
            return dead;
        }

        private static int Steps(int from, int to, bool[,] linked, int w, int h)
        {
            var dist = new int[w * h];
            for (int i = 0; i < dist.Length; i++) dist[i] = -1;
            var q = new Queue<int>();
            q.Enqueue(from); dist[from] = 0;
            while (q.Count > 0)
            {
                int c = q.Dequeue();
                foreach (int n in Neighbours(c, w, h))
                    if (linked[c, n] && dist[n] < 0) { dist[n] = dist[c] + 1; q.Enqueue(n); }
            }
            return dist[to];
        }

        private static void Shuffle(List<int> list, ref XorShift rng)
        {
            for (int i = list.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); int t = list[i]; list[i] = list[j]; list[j] = t; }
        }

        private struct XorShift
        {
            private uint _s;
            public XorShift(uint seed) { _s = seed == 0 ? 0xA341316Cu : seed; }
            private uint NextUInt() { uint x = _s; x ^= x << 13; x ^= x >> 17; x ^= x << 5; _s = x; return x; }
            public int Next(int max) => max <= 1 ? 0 : (int)(NextUInt() % (uint)max);
            public float Next01() => (NextUInt() & 0xFFFFFF) / 16777216f;
        }
    }
}
