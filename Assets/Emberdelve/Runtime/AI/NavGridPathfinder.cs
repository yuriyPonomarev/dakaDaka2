using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Emberdelve.Core;

namespace Emberdelve.AI
{
    /// <summary>
    /// Everything enemy movement needs from navigation. Today NavGridPathfinder implements it from a
    /// hand-authored grid; a NavMeshSurface from com.unity.ai.navigation can implement the same
    /// interface later without touching EnemyBrain or EnemyAgent.
    /// </summary>
    public interface INavigationProvider
    {
        bool TryFindPath(Vector3 from, Vector3 to, List<Vector3> path);
        bool IsWalkableWorld(Vector3 world);
    }

    /// <summary>Breadth-first search over NavGridData cells, with corner-cutting disabled.</summary>
    public sealed class NavGridPathfinder : INavigationProvider
    {
        private static readonly VectorInt[] Steps =
        {
            new VectorInt(1, 0), new VectorInt(-1, 0), new VectorInt(0, 1), new VectorInt(0, -1),
            new VectorInt(1, 1), new VectorInt(1, -1), new VectorInt(-1, 1), new VectorInt(-1, -1)
        };

        private readonly NavGridData _grid;

        // Scratch of the search in progress, by cell index (y * width + x). Shared: every search runs on the main thread and is
        // over before the next one begins. A cell is seen when its mark is this search's.
        private static int[] _marks = new int[0], _parents = new int[0], _queue = new int[0];
        private static int _mark;
        private static readonly List<VectorInt> _chain = new List<VectorInt>(64);
        private int _reached;       // cells of _queue the last search went through, in its order

        // All agents on the same floor share the eight legal moves from each cell.
        // Keep a snapshot because doors and tests can edit links in place between searches.
        private sealed class Moves
        {
            public int Width;
            public string Mask;
            public byte[] Links, Allowed;
        }

        private static readonly ConditionalWeakTable<NavGridData, Moves> FloorMoves =
            new ConditionalWeakTable<NavGridData, Moves>();

        private byte[] LegalMoves()
        {
            if (!_grid.HasSurfaceLinks) return null;
            var moves = FloorMoves.GetOrCreateValue(_grid);
            var links = _grid.surfaceLinks;
            if (moves.Width == _grid.width && moves.Mask == _grid.mask && links.AsSpan().SequenceEqual(moves.Links))
                return moves.Allowed;

            var allowed = new byte[links.Length];
            for (int index = 0; index < links.Length; index++)
            {
                if (links[index] == 0) continue;
                var cell = Cell(index);
                for (int i = 0; i < Steps.Length; i++)
                {
                    if ((links[index] & (1 << i)) == 0) continue;
                    var next = new VectorInt(cell.x + Steps[i].x, cell.y + Steps[i].y);
                    if (CanStep(cell, next)) allowed[index] |= (byte)(1 << i);
                }
            }
            moves.Width = _grid.width;
            moves.Mask = _grid.mask;
            moves.Links = (byte[])links.Clone();
            moves.Allowed = allowed;
            return allowed;
        }

        public NavGridPathfinder(NavGridData grid)
        {
            _grid = grid;
        }

        public bool HasGrid => _grid != null;
        public bool HasSurfaceHeights => _grid != null && _grid.HasSurfaceHeights;

        public bool IsWalkableWorld(Vector3 world)
        {
            if (_grid == null) return true;
            VectorInt cell = _grid.CellFromWorld(world);
            return _grid.IsWalkable(cell.x, cell.y);
        }

        public bool TryFindPath(Vector3 from, Vector3 to, List<Vector3> path)
        {
            path.Clear();
            if (_grid == null || _grid.width <= 0 || _grid.height <= 0) return false;

            VectorInt start = ResolveWalkable(_grid.CellFromWorld(from));
            VectorInt goal = ResolveWalkable(_grid.CellFromWorld(to));

            if (start.x < 0 || goal.x < 0) return false;
            return Search(start, goal, false, default, 0f, path);
        }

        /// <summary>
        /// Like <see cref="TryFindPath"/>, but when the goal cannot be reached the path leads to the reachable cell nearest to it
        /// (straight-line distance on the grid). <paramref name="reachedGoal"/> tells the two apart. False only when the start
        /// itself is off the grid or nothing at all is reachable.
        /// </summary>
        public bool TryFindPathOrNearest(Vector3 from, Vector3 to, List<Vector3> path, out bool reachedGoal)
        {
            reachedGoal = false;
            path.Clear();
            if (_grid == null || _grid.width <= 0 || _grid.height <= 0) return false;

            VectorInt start = ResolveWalkable(_grid.CellFromWorld(from));
            if (start.x < 0) return false;
            VectorInt goal = ResolveWalkable(_grid.CellFromWorld(to));
            // An off-grid goal still floods the reachable area (no cell equals (-1, -1)), so the fallback below has cells to pick from.
            if (Search(start, goal.x >= 0 ? goal : new VectorInt(-1, -1), false, default, 0f, path))
            {
                reachedGoal = true;
                return true;
            }

            // The search above left every reachable cell in _queue: route to the one nearest to the goal.
            VectorInt target = _grid.CellFromWorld(to);
            if (_reached == 0) return false;
            VectorInt best = Cell(_queue[0]);
            long bestDistance = long.MaxValue;
            for (int i = 0; i < _reached; i++)
            {
                VectorInt cell = Cell(_queue[i]);
                long dx = cell.x - target.x, dy = cell.y - target.y;
                long d = dx * dx + dy * dy;
                if (d < bestDistance) { bestDistance = d; best = cell; }
            }
            List<VectorInt> cells = BuildCellPath(best);
            Simplify(cells);
            for (int i = 0; i < cells.Count; i++) path.Add(_grid.CellCenter(cells[i].x, cells[i].y));
            return path.Count > 0;
        }

        /// <summary>Finds the nearest reachable cell inside an area, rather than snapping its centre
        /// onto a possibly disconnected room. Uses the same stairs and corner rules as point routes.</summary>
        public bool TryFindPathInsideCircle(Vector3 from, Vector2 center, float radius, List<Vector3> path)
        {
            path.Clear();
            if (_grid == null || _grid.width <= 0 || _grid.height <= 0 || radius < 0f
                || float.IsNaN(radius) || float.IsInfinity(radius)
                || float.IsNaN(center.x) || float.IsInfinity(center.x)
                || float.IsNaN(center.y) || float.IsInfinity(center.y)) return false;
            VectorInt start = ResolveWalkable(_grid.CellFromWorld(from));
            return start.x >= 0 && Search(start, default, true, center, radius, path);
        }

        private bool Search(VectorInt start, VectorInt goal, bool area, Vector2 center, float radius, List<Vector3> path)
        {
            int size = _grid.width * _grid.height;
            if (_marks.Length < size)
            {
                _marks = new int[size];
                _parents = new int[size];
                _queue = new int[size];
                _mark = 0;
            }
            if (_mark == int.MaxValue) { System.Array.Clear(_marks, 0, _marks.Length); _mark = 0; }
            _mark++;

            int head = 0, tail = 0, first = Index(start.x, start.y);
            _marks[first] = _mark;
            _parents[first] = first;
            _queue[tail++] = first;

            bool found = false;
            byte[] moves = LegalMoves();

            while (head < tail)
            {
                int index = _queue[head++];
                VectorInt current = Cell(index);

                Vector3 world = area ? _grid.CellCenter(current.x, current.y) : default;
                if (area ? (new Vector2(world.x, world.z) - center).sqrMagnitude <= radius * radius : current.Equals(goal))
                {
                    goal = current;
                    found = true;
                    break;
                }

                for (int i = 0; i < Steps.Length; i++)
                {
                    if (moves != null && (moves[index] & (1 << i)) == 0) continue;
                    var next = new VectorInt(current.x + Steps[i].x, current.y + Steps[i].y);
                    if (moves == null && !_grid.IsInside(next.x, next.y)) continue;
                    int nextIndex = Index(next.x, next.y);
                    if (_marks[nextIndex] == _mark) continue;
                    if (moves == null && !CanStep(current, next)) continue;

                    _marks[nextIndex] = _mark;
                    _parents[nextIndex] = index;
                    _queue[tail++] = nextIndex;
                }
            }

            _reached = head;
            if (!found) return false;

            List<VectorInt> cells = BuildCellPath(goal);
            Simplify(cells);

            for (int i = 0; i < cells.Count; i++)
            {
                path.Add(_grid.CellCenter(cells[i].x, cells[i].y));
            }

            return path.Count > 0;
        }

        private int Index(int x, int y) => y * _grid.width + x;
        private VectorInt Cell(int index) => new VectorInt(index % _grid.width, index / _grid.width);

        private List<VectorInt> BuildCellPath(VectorInt goal)
        {
            _chain.Clear();
            int current = Index(goal.x, goal.y);
            int guard = _grid.width * _grid.height + 8;

            while (guard-- > 0)
            {
                _chain.Add(Cell(current));
                int parent = _parents[current];
                if (parent == current) break;
                current = parent;
            }

            _chain.Reverse();
            return _chain;
        }

        /// <summary>
        /// A straight walk from one point to the other crosses only walkable cells, and each crossing is one the search
        /// itself would take: linked at its surface, with no corner cut. A line across an unlinked edge (a ledge or a
        /// drop into a pit) is refused even when the cells on both sides are walkable.
        /// </summary>
        public bool CanWalkStraight(Vector3 from, Vector3 to)
        {
            if (_grid == null) return true;
            VectorInt cell = _grid.CellFromWorld(from);
            if (!_grid.IsWalkable(cell.x, cell.y)) return false;
            Vector3 delta = to - from;
            delta.y = 0f;
            int samples = Mathf.CeilToInt(delta.magnitude / (_grid.cellSize * .25f));
            for (int i = 1; i <= samples; i++)
            {
                VectorInt next = _grid.CellFromWorld(from + delta * (i / (float)samples));
                if (next.Equals(cell)) continue;
                if (!CanStep(cell, next)) return false;
                cell = next;
            }
            return true;
        }

        private bool CanStep(VectorInt current, VectorInt next)
        {
            int dx = next.x - current.x, dy = next.y - current.y;
            if (!_grid.CanTraverse(current.x, current.y, next.x, next.y)) return false;
            if (dx == 0 || dy == 0) return true;
            return _grid.CanTraverse(current.x, current.y, current.x + dx, current.y)
                && _grid.CanTraverse(current.x, current.y, current.x, current.y + dy)
                && _grid.CanTraverse(current.x + dx, current.y, next.x, next.y)
                && _grid.CanTraverse(current.x, current.y + dy, next.x, next.y);
        }

        /// <summary>Removes waypoints that lie on a straight line between their neighbours.</summary>
        private static void Simplify(List<VectorInt> cells)
        {
            for (int i = cells.Count - 2; i > 0; i--)
            {
                VectorInt a = cells[i - 1];
                VectorInt b = cells[i];
                VectorInt c = cells[i + 1];

                int d1x = b.x - a.x, d1y = b.y - a.y;
                int d2x = c.x - b.x, d2y = c.y - b.y;

                if (d1x * d2y - d1y * d2x == 0) cells.RemoveAt(i);
            }
        }

        private VectorInt ResolveWalkable(VectorInt cell)
        {
            if (_grid.IsWalkable(cell.x, cell.y)) return cell;

            for (int radius = 1; radius <= 3; radius++)
            {
                for (int dy = -radius; dy <= radius; dy++)
                {
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        if (Mathf.Abs(dx) != radius && Mathf.Abs(dy) != radius) continue;
                        VectorInt candidate = new VectorInt(cell.x + dx, cell.y + dy);
                        if (_grid.IsWalkable(candidate.x, candidate.y)) return candidate;
                    }
                }
            }

            return new VectorInt(-1, -1);
        }
    }
}
