using System;
using System.Collections.Generic;

namespace Emberdelve.Rules
{
    // One cold calculation at floor creation. Only the resulting cells and seams enter the world.
    public struct ModuleRule
    {
        public uint Id;
        public int Kind, Sides, Role, Sockets;
        public bool Library, AmbushCorner;
    }

    public struct FloorCell
    {
        public int Module, Turns, Open, Role, Spawn;
        public uint Pack() => (uint)(Module | Turns << 16 | Open << 18 | Role << 22 | Spawn << 24);
        public static FloorCell Unpack(uint bits) => new FloorCell
        {
            Module = (int)(bits & 65535), Turns = (int)(bits >> 16 & 3), Open = (int)(bits >> 18 & 15),
            Role = (int)(bits >> 22 & 3), Spawn = (int)(bits >> 24)
        };
    }

    public enum SeamFill : byte { Wall, Rubble, Door, Open }

    public struct FloorSeam
    {
        public int X, Z, IntoX, IntoZ, A, B;
        public SeamFill Fill;
        public bool Through => Fill == SeamFill.Door || Fill == SeamFill.Open;
    }

    public sealed class FloorLayout
    {
        public readonly FloorCell[] Cells = new FloorCell[9];
        public readonly List<FloorSeam> Seams = new List<FloorSeam>(72);
        public int Passage = -1;
    }

    // One deterministic plan for both the authority's posts and every peer's loot.
    public class CryptPostPlan
    {
        public enum Kind { None, Archer, Mage, Widow, Axeman, Bell, Knight }
        readonly int _entry, _vault, _refuge, _ambush, _heavy;
        readonly int[] _roll;
        public int Refuge => _refuge;
        public int Ambush => _ambush;
        public const int BellLimit = 2;
        public static bool Corner(string id) => id == "Prison" || id == "Library" || id == "Torture";

        public CryptPostPlan(int seed, int entry, int vault, bool[] corners)
        {
            _entry = entry;
            _vault = vault;
            var order = new List<int>();
            var rng = new EncounterStream(seed ^ 0x6C51);
            _roll = new int[corners.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                _roll[i] = rng.Next(6);
                if (i != _entry && i != _vault) order.Add(i);
            }
            for (int i = order.Count - 1; i > 0; i--)
            { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            _refuge = order[0];
            order.RemoveAt(0);
            int corner = order.FindIndex(i => corners[i]);
            _ambush = order[System.Math.Max(0, corner)];
            order.Remove(_ambush);
            _heavy = order[0];
        }

        public bool IsGuarded(int c) => c == _vault || c == _ambush || c == _heavy;
        public int ChestLimit(int c) => c == _vault ? 4 : c == _entry || c == _refuge ? 2 : 3;
        public int TreasureBonus(int c) => c == _vault ? 300 : IsGuarded(c) ? 70 : c == _refuge || c == _entry ? -200 : 0;

        public Kind Post(int c, int ordinal)
        {
            if (c == _refuge || c == _entry) return Kind.None;
            if (c == _vault) return ordinal == 1 ? Kind.Axeman : Kind.None;
            if (ordinal == 3) return Kind.Bell;
            if (ordinal == 1)
            {
                if (c == _heavy) return Kind.Axeman;
                return c == _ambush || _roll[c] == 0 ? Kind.Widow : Kind.None;
            }
            if (ordinal != 2) return Kind.None;
            return _roll[c] % 2 == 0 ? Kind.Archer : Kind.Mage;
        }

        // Preserve the seeded subtractive sequence used by existing maps, independently
        // of the current runtime's Random implementation. Only used at floor creation.
        private sealed class EncounterStream
        {
            private readonly int[] ring = new int[55];
            private int cursor;
            private static int Subtract(int a, int b)
            {
                int value = unchecked(a-b);
                return value < 0 ? value+int.MaxValue : value;
            }

            internal EncounterStream(int seed)
            {
                int last = 161803398 - (seed == int.MinValue ? int.MaxValue : Math.Abs(seed));
                ring[54] = last;
                int next = 1;
                for (int i = 1; i < 55; i++)
                {
                    ring[i*21%55-1] = next;
                    (last,next) = (next,Subtract(last,next));
                }
                for (int pass = 0; pass < 4; ++pass)
                    for (int i = 0; i < 55; ++i) ring[i] = Subtract(ring[i],ring[(i+31)%55]);
            }

            internal int Next(int limit)
            {
                int sample = Subtract(ring[cursor],ring[(cursor+21)%55]);
                if (sample == int.MaxValue) --sample;
                ring[cursor] = sample;
                cursor = (cursor+1)%55;
                return (int)(sample * (1.0/int.MaxValue) * limit);
            }
        }
    }

    public static class FloorLayoutRules
    {
        private const int Entry = 1, Exit = 6, Bridge = 7;

        private struct Stream
        {
            private uint state;
            internal Stream(uint seed) => state = seed == 0 ? 0xA341316Cu : seed;
            private uint Bits()
            {
                uint x = state;
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                return state = x;
            }
            public int Next(int limit) => limit <= 1 ? 0 : (int)(Bits() % (uint)limit);
            public float Unit() => (Bits() & 0xFFFFFF) / 16777216f;
            public void Shuffle(List<int> list)
            {
                for (int i = list.Count - 1; i > 0; --i)
                {
                    int j = Next(i + 1);
                    (list[i],list[j]) = (list[j],list[i]);
                }
            }
        }

        // World sides are N, E, S, W in clockwise order.
        public static int Neighbor(int cell, int side) => side switch
        {
            0 => cell < 6 ? cell + 3 : -1,
            1 => cell % 3 < 2 ? cell + 1 : -1,
            2 => cell >= 3 ? cell - 3 : -1,
            3 => cell % 3 > 0 ? cell - 1 : -1,
            _ => -1
        };

        private static int Rotate(int mask, int turns) => ((mask << turns) | (mask >> (4 - turns))) & 15;

        private static void Connect(FloorCell[] cells, int cell, int side)
        {
            int other = Neighbor(cell,side);
            cells[cell].Open |= 1 << side;
            cells[other].Open |= 1 << (side ^ 2);
        }

        private static int Role(int index) => index == 0 ? 1 : index == 8 ? 2 : 0;

        public static bool TryPlan(int seed, ModuleRule[] modules, bool mini, out FloorLayout result)
        {
            result = null;
            if (modules == null || modules.Length == 0 || modules.Length > 65536) return false;
            if (mini) return TryCrypt(seed,modules,out result);
            var rng = new Stream(unchecked((uint)seed) ^ 0x9E3779B9u);
            var layout = new FloorLayout();
            var cells = layout.Cells;
            int[] stack = new int[9], candidates = new int[4], used = new int[8];
            int visited = 1, depth = 1;
            while (depth > 0)
            {
                int c = stack[depth - 1], count = 0;
                for (int d = 0; d < 4; ++d)
                {
                    int n = Neighbor(c,d);
                    if (n >= 0 && (visited & (1 << n)) == 0) candidates[count++] = d;
                }
                if (count == 0) { depth--; continue; }
                int side = candidates[rng.Next(count)], next = Neighbor(c,side);
                Connect(cells,c,side);
                visited |= 1 << next;
                stack[depth++] = next;
            }
            for (int c = 0; c < 9; ++c)
            for (int d = 0; d < 2; ++d)
                if (Neighbor(c,d) >= 0 && (cells[c].Open & (1 << d)) == 0 && rng.Next(100) < 28) Connect(cells,c,d);
            if ((cells[4].Open & 5) != 5 && (cells[4].Open & 10) != 10)
            {
                int d = rng.Next(2);
                Connect(cells,4,d);
                Connect(cells,4,d ^ 2);
            }
            var options = new List<int>();
            for (int c = 0; c < cells.Length; ++c)
            {
                options.Clear();
                int minimum = int.MaxValue;
                for (int m = 0; m < modules.Length; ++m)
                {
                    var rule = modules[m];
                    if ((uint)rule.Kind >= used.Length) return false;
                    if ((rule.Kind == Entry) != (c == 0) || (rule.Kind == Exit) != (c == 8) ||
                        (rule.Kind == Bridge) != (c == 4)) continue;
                    int usage = used[rule.Kind];
                    if (usage > minimum) continue;
                    for (int t = 0; t < 4; ++t)
                    {
                        int open = cells[c].Open;
                        int ends = Rotate(5,t);
                        if (c == 4 && (open & ends) != ends) continue;
                        if ((Rotate(rule.Sides,t) & open) != open) continue;
                        if (usage < minimum) { minimum = usage; options.Clear(); }
                        options.Add(m * 4 + t);
                    }
                }
                if (options.Count == 0) return false;
                int pick = options[rng.Next(options.Count)];
                used[modules[pick/4].Kind]++;
                cells[c].Module = pick/4;
                cells[c].Turns = pick%4;
                cells[c].Spawn = c;
                cells[c].Role = Role(c);
            }
            result = layout;
            return true;
        }

        // Preserve the original FNV wire fingerprint, including optional party mode.
        public static uint LayoutHash(int seed, uint catalog, int mode, FloorCell[] cells)
        {
            uint hash = 2166136261;
            void Add(int b) => hash = unchecked((hash ^ (byte)b) * 16777619);
            for (int i = 0; i < 32; i += 8) Add(seed >> i);
            for (int i = 0; i < 32; i += 8) Add((int)(catalog >> i));
            foreach (var cell in cells)
            {
                Add(cell.Module);
                Add(cell.Module >> 8);
                Add(cell.Turns);
                Add(cell.Open);
                Add(cell.Role);
                Add(cell.Spawn);
            }
            if (mode != 0) { Add(0x52); Add(mode); }
            return hash;
        }

        public static bool ValidCells(ModuleRule[] modules, bool mini, FloorCell[] cells)
        {
            if (cells.Length != 9) return false;
            int reached = 1;
            for (int c = 0; c < 9; ++c)
            {
                var cell = cells[c];
                if ((uint)cell.Module >= modules.Length || cell.Spawn != c || cell.Role != Role(c) ||
                    (uint)cell.Turns > 3 || (uint)cell.Open > 15) return false;
                var m = modules[cell.Module];
                if (mini)
                {
                    if (m.Role != cell.Role) return false;
                    for (int i = 0; i < c; i++) if (cells[i].Module == cell.Module) return false;
                }
                else
                {
                    if ((m.Kind == Entry) != (c == 0) || (m.Kind == Exit) != (c == 8) || (m.Kind == Bridge) != (c == 4))
                        return false;
                    if ((Rotate(m.Sides,cell.Turns) & cell.Open) != cell.Open) return false;
                    if (c == 4 && (Rotate(5,cell.Turns) & cell.Open) != Rotate(5,cell.Turns)) return false;
                }
                for (int d = 0; d < 4; ++d)
                {
                    if ((cell.Open & (1 << d)) == 0) continue;
                    int n = Neighbor(c,d);
                    if (n < 0 || (cells[n].Open & (1 << (d ^ 2))) == 0) return false;
                }
            }
            for (int pass = 0; pass < 8 && reached != 511; ++pass)
                for (int c = 0; c < 9; ++c)
                    if ((reached & (1 << c)) != 0)
                        for (int d = 0; d < 4; ++d)
                            if ((cells[c].Open & (1 << d)) != 0) reached |= 1 << Neighbor(c,d);
            return reached == 511;
        }

        // Crypt floor. Keep the two 8 m offsets on each side and the legacy draw order.
        private static readonly int[] CryptOrder = { 3, 1, 2, 0 };

        private static void Sockets(ModuleRule[] modules, FloorLayout layout, Dictionary<int,int> indices)
        {
            layout.Seams.Clear();
            indices.Clear();
            for (int c = 0; c < 9; c++)
            {
                var cell = layout.Cells[c];
                int mask = modules[cell.Module].Sockets;
                for (int s = 0; s < 8; ++s)
                {
                    if ((mask & (1 << s)) == 0) continue;
                    int ox = s/2 == 1 ? 1 : s/2 == 3 ? -1 : 0;
                    int oz = s/2 == 2 ? 1 : s/2 == 0 ? -1 : 0;
                    int offset = s%2 == 0 ? -8 : 8;
                    int x = ox != 0 ? ox*16 : offset, z = oz != 0 ? oz*16 : offset;
                    for (int t = 0; t < cell.Turns; ++t)
                    {
                        (x,z) = (z,-x);
                        (ox,oz) = (oz,-ox);
                    }
                    x += c%3 * 32;
                    z += c/3 * 32;
                    int key = (x + 16) * 128 + z + 16;
                    if (indices.TryGetValue(key,out int at))
                    {
                        var seam = layout.Seams[at];
                        seam.B = c;
                        layout.Seams[at] = seam;
                    }
                    else
                    {
                        indices.Add(key, layout.Seams.Count);
                        layout.Seams.Add(new FloorSeam { X = x, Z = z, IntoX = -ox, IntoZ = -oz, A = c, B = -1 });
                    }
                }
            }
        }

        private static int Direction(int a, int b) => b - a == 1 ? 1 : 0;
        private static bool Single(int bits) => (bits & (bits - 1)) == 0;

        private static bool TryCrypt(int seed, ModuleRule[] modules, out FloorLayout result)
        {
            result = null;
            var starts = new List<int>();
            var exits = new List<int>();
            var normal = new List<int>();
            for (int i = 0; i < modules.Length; ++i)
                (modules[i].Role == 1 ? starts : modules[i].Role == 2 ? exits : normal).Add(i);
            if (starts.Count == 0 || exits.Count == 0 || normal.Count < 7) return false;
            var layout = new FloorLayout();
            var cells = layout.Cells;
            var pool = new List<int>(normal.Count);
            var middle = new List<int>(7);
            var indices = new Dictionary<int,int>(72);
            var rng = new Stream(unchecked((uint)seed) ^ 0x6C8E9CF5u);
            int[] possible = new int[9], stack = new int[9], options = new int[4];
            for (int attempt = 0; attempt < 4000; ++attempt)
            {
                int start = starts[rng.Next(starts.Count)], exit = exits[rng.Next(exits.Count)];
                pool.Clear();
                pool.AddRange(normal);
                rng.Shuffle(pool);
                middle.Clear();
                for (int i = 0; i < 7; ++i) middle.Add(pool[i]);
                rng.Shuffle(middle);
                for (int i = 0; i < 9; i++)
                {
                    cells[i] = new FloorCell { Module = i == 0 ? start : i == 8 ? exit : middle[i-1],
                        Turns = rng.Next(4), Role = Role(i), Spawn = i };
                    possible[i] = 0;
                }
                Sockets(modules,layout,indices);
                foreach (var seam in layout.Seams)
                {
                    if (seam.B < 0) continue;
                    int side = Direction(seam.A,seam.B);
                    possible[seam.A] |= 1 << side;
                    possible[seam.B] |= 1 << (side ^ 2);
                }
                int visited = 1, depth = 1;
                stack[0] = 0;
                while (depth > 0)
                {
                    int c = stack[depth - 1], count = 0;
                    foreach (int side in CryptOrder)
                        if ((possible[c] & (1 << side)) != 0 && (visited & (1 << Neighbor(c,side))) == 0)
                            options[count++] = side;
                    if (count == 0) { depth--; continue; }
                    int d = options[rng.Next(count)], n = Neighbor(c,d);
                    Connect(cells,c,d);
                    visited |= 1 << n;
                    stack[depth++] = n;
                }
                if (visited != 511) continue;
                for (int c = 0; c < 9; ++c)
                    for (int d = 1; d >= 0; --d)
                        if ((possible[c] & ~cells[c].Open & (1 << d)) != 0 && rng.Unit() < .3f) Connect(cells,c,d);
                for (int c = 0; c < 9; ++c)
                    if (Single(cells[c].Open))
                        foreach (int d in CryptOrder)
                            if ((possible[c] & (1 << d)) != 0) Connect(cells,c,d);
                if (attempt < 3000 && Array.Exists(cells, cell => Single(cell.Open))) continue;
                // The two fixed corners of a 3x3 connected grid are always at least four steps apart.
                FillSeams(layout,ref rng);
                layout.Passage = Passage(layout,modules);
                if (layout.Passage < 0) continue;
                result = layout;
                return true;
            }
            return false;
        }

        private static void FillSeams(FloorLayout layout, ref Stream rng)
        {
            var seams = layout.Seams;
            for (int i = 0; i < seams.Count; ++i)
            {
                var s = seams[i];
                float roll = rng.Unit();
                if (s.B < 0) s.Fill = roll < .3f ? SeamFill.Rubble : SeamFill.Wall;
                else if ((layout.Cells[s.A].Open & (1 << Direction(s.A,s.B))) == 0)
                    s.Fill = roll < .4f ? SeamFill.Rubble : SeamFill.Wall;
                else s.Fill = roll < .6f ? SeamFill.Door : roll < .6f + .25f ? SeamFill.Open : SeamFill.Rubble;
                seams[i] = s;
            }
            // Each edge has one or two arches. Resolve in order of first appearance, before sorting.
            int seen = 0;
            for (int i = 0; i < seams.Count; ++i)
            {
                var s = seams[i];
                if (s.B < 0) continue;
                int side = Direction(s.A,s.B), bit = 1 << (2*s.A+side);
                if ((seen & bit) != 0 || (layout.Cells[s.A].Open & (1 << side)) == 0) continue;
                seen |= bit;
                if (s.Through) continue;
                int other = -1;
                for (int j = i + 1; j < seams.Count; ++j)
                    if (s.A == seams[j].A && s.B == seams[j].B) { other = j; break; }
                if (other >= 0 && seams[other].Through) continue;
                int at = other >= 0 && rng.Next(2) != 0 ? other : i;
                var chosen = seams[at];
                chosen.Fill = SeamFill.Door;
                seams[at] = chosen;
            }
            seams.Sort(Compare);
        }

        private static int Compare(FloorSeam a, FloorSeam b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z);

        private static int Passage(FloorLayout layout, ModuleRule[] modules)
        {
            int best = -1, score = -1;
            var seams = layout.Seams;
            for (int i = 0; i < seams.Count; ++i)
            {
                var s = seams[i];
                if (s.B < 0) continue;
                if (s.Through)
                {
                    bool alternative = false;
                    for (int j = 0; j < seams.Count; ++j)
                        if (j != i && seams[j].A == s.A && seams[j].B == s.B && seams[j].Through) alternative = true;
                    if (!alternative) continue;
                }
                bool library = modules[layout.Cells[s.A].Module].Library || modules[layout.Cells[s.B].Module].Library;
                int rank = (library ? 8 : 0) + (s.Through ? 0 : 4) + (s.Fill == SeamFill.Door ? 1 : 0);
                if (rank > score) { best = i; score = rank; }
            }
            return best;
        }

        // Clients rebuild socket coordinates from authored modules. They never run the random planner.
        public static bool RestoreSeams(ModuleRule[] modules, FloorLayout layout, SeamFill[] fills)
        {
            Sockets(modules,layout,new Dictionary<int,int>(72));
            if (layout.Seams.Count != fills.Length) return false;
            layout.Seams.Sort(Compare);
            var links = new FloorCell[9];
            for (int i = 0; i < fills.Length; ++i)
            {
                var s = layout.Seams[i];
                s.Fill = fills[i];
                if (s.Through)
                {
                    if (s.B < 0) return false;
                    Connect(links,s.A,Direction(s.A,s.B));
                }
                layout.Seams[i] = s;
            }
            for (int c = 0; c < 9; ++c) if (links[c].Open != layout.Cells[c].Open) return false;
            return layout.Passage >= 0 && layout.Passage == Passage(layout,modules);
        }
    }
}
