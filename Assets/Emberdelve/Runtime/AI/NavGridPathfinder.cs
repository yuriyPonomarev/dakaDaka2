using System.Collections.Generic;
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
        private readonly Queue<VectorInt> _frontier = new Queue<VectorInt>();
        private readonly Dictionary<VectorInt, VectorInt> _cameFrom = new Dictionary<VectorInt, VectorInt>();
        private readonly List<VectorInt> _cells = new List<VectorInt>(256);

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

            // The search above left every reachable cell in _cells: route to the one nearest to the goal.
            VectorInt target = _grid.CellFromWorld(to);
            if (_cells.Count == 0) return false;
            VectorInt best = _cells[0];
            long bestDistance = long.MaxValue;
            for (int i = 0; i < _cells.Count; i++)
            {
                long dx = _cells[i].x - target.x, dy = _cells[i].y - target.y;
                long d = dx * dx + dy * dy;
                if (d < bestDistance) { bestDistance = d; best = _cells[i]; }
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
            _frontier.Clear();
            _cameFrom.Clear();
            _cells.Clear();

            _frontier.Enqueue(start);
            _cameFrom[start] = start;

            bool found = false;

            while (_frontier.Count > 0)
            {
                VectorInt current = _frontier.Dequeue();
                _cells.Add(current);

                Vector3 world = area ? _grid.CellCenter(current.x, current.y) : default;
                if (area ? (new Vector2(world.x, world.z) - center).sqrMagnitude <= radius * radius : current.Equals(goal))
                {
                    goal = current;
                    found = true;
                    break;
                }

                for (int i = 0; i < Steps.Length; i++)
                {
                    VectorInt next = new VectorInt(current.x + Steps[i].x, current.y + Steps[i].y);
                    if (!_grid.CanTraverse(current.x, current.y, next.x, next.y)) continue;

                    if (Steps[i].x != 0 && Steps[i].y != 0)
                    {
                        if (!_grid.CanTraverse(current.x, current.y, current.x + Steps[i].x, current.y)) continue;
                        if (!_grid.CanTraverse(current.x, current.y, current.x, current.y + Steps[i].y)) continue;
                        if (!_grid.CanTraverse(current.x + Steps[i].x, current.y, next.x, next.y)) continue;
                        if (!_grid.CanTraverse(current.x, current.y + Steps[i].y, next.x, next.y)) continue;
                    }

                    if (_cameFrom.ContainsKey(next)) continue;

                    _cameFrom[next] = current;
                    _frontier.Enqueue(next);
                }
            }

            if (!found) return false;

            List<VectorInt> cells = BuildCellPath(goal);
            Simplify(cells);

            for (int i = 0; i < cells.Count; i++)
            {
                path.Add(_grid.CellCenter(cells[i].x, cells[i].y));
            }

            return path.Count > 0;
        }

        private List<VectorInt> BuildCellPath(VectorInt goal)
        {
            List<VectorInt> reversed = new List<VectorInt>(32);
            VectorInt current = goal;
            int guard = _grid.width * _grid.height + 8;

            while (guard-- > 0)
            {
                reversed.Add(current);
                VectorInt parent = _cameFrom[current];
                if (parent.Equals(current)) break;
                current = parent;
            }

            reversed.Reverse();
            return reversed;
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
