using System.Collections.Generic;
using Emberdelve.AI;
using Emberdelve.Core;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Level.Tests
{
    /// <summary>
    /// The scene reuses the same search buffers within each grid. Its routes must stay those of a plain breadth-first search
    /// over the same neighbour order, whatever map another pathfinder searched just before.
    /// </summary>
    public sealed class NavGridSearchTests
    {
        private static readonly int[] StepX = { 1, -1, 0, 0, 1, 1, -1, -1 }, StepY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        [Test]
        public void SharedMovesRespectChangedLinksAndBlockedCorners()
        {
            var grid = ScriptableObject.CreateInstance<NavGridData>();
            try
            {
                grid.width = grid.height = 2;
                grid.mask = "....";
                grid.surfaceLinks = new byte[] { 21, 4, 1, 0 };
                var a = grid.Routes;
                var b = new NavGridPathfinder(grid);
                Assert.AreSame(a, grid.Routes);
                var path = new List<Vector3>();
                var start = grid.CellCenter(0, 0);
                var end = grid.CellCenter(1, 1);
                Assert.True(a.TryFindPath(start, end, path));
                Assert.AreEqual(2, path.Count);
                grid.surfaceLinks[1] = 0;
                Assert.True(b.TryFindPath(start, end, path));
                Assert.AreEqual(3, path.Count);
                Assert.True(grid.Routes.TryFindPath(start, end, path));
                Assert.AreEqual(3, path.Count);
                grid.mask = "..#.";
                Assert.False(a.TryFindPath(start, end, path));
                grid.mask = "....";
                grid.surfaceLinks = new byte[] { 21, 4, 1, 0 };
                Assert.True(b.TryFindPath(start, end, path));
                Assert.AreEqual(2, path.Count);
            }
            finally { Object.DestroyImmediate(grid); }
        }

        [Test] public void RoutesAreThoseOfAPlainSearchOnMapsSearchedInTurn()
        {
            var random = new System.Random(20261222);
            var grids = new NavGridData[24];
            var finders = new NavGridPathfinder[grids.Length];
            try
            {
                for (int g = 0; g < grids.Length; g++)
                {
                    grids[g] = RandomGrid(random);
                    finders[g] = new NavGridPathfinder(grids[g]);
                }
                var path = new List<Vector3>();
                int routes = 0, nearest = 0, circles = 0;
                for (int i = 0; i < 1200; i++)
                {
                    int g = random.Next(grids.Length);
                    NavGridData grid = grids[g];
                    var start = new VectorInt(random.Next(grid.width), random.Next(grid.height));
                    var goal = new VectorInt(random.Next(grid.width), random.Next(grid.height));
                    if (!grid.IsWalkable(start.x, start.y) || !grid.IsWalkable(goal.x, goal.y)) continue;
                    Vector3 from = grid.CellCenter(start.x, start.y), to = grid.CellCenter(goal.x, goal.y);

                    List<Vector3> expected = Plain(grid, start, cell => cell.Equals(goal), goal, false, out _);
                    Assert.AreEqual(expected != null, finders[g].TryFindPath(from, to, path), "route found, case " + i);
                    if (expected != null) { CollectionAssert.AreEqual(expected, path, "route, case " + i); routes++; }

                    expected = Plain(grid, start, cell => cell.Equals(goal), goal, true, out bool reached);
                    Assert.True(finders[g].TryFindPathOrNearest(from, to, path, out bool got));
                    Assert.AreEqual(reached, got, "goal reached, case " + i);
                    CollectionAssert.AreEqual(expected, path, "route to the goal or the nearest cell, case " + i);
                    if (!reached) nearest++;

                    float radius = 1.5f + 4f * (float)random.NextDouble();
                    var center = new Vector2(to.x, to.z);
                    expected = Plain(grid, start, cell =>
                    {
                        Vector3 world = grid.CellCenter(cell.x, cell.y);
                        return (new Vector2(world.x, world.z) - center).sqrMagnitude <= radius * radius;
                    }, goal, false, out _);
                    Assert.AreEqual(expected != null, finders[g].TryFindPathInsideCircle(from, center, radius, path), "circle found, case " + i);
                    if (expected != null) { CollectionAssert.AreEqual(expected, path, "circle, case " + i); circles++; }
                }
                Assert.Greater(routes, 100);
                Assert.Greater(nearest, 50);
                Assert.Greater(circles, 100);
            }
            finally { foreach (NavGridData grid in grids) if (grid != null) Object.DestroyImmediate(grid); }
        }

        private static NavGridData RandomGrid(System.Random random)
        {
            var grid = ScriptableObject.CreateInstance<NavGridData>();
            grid.width = random.Next(3, 48);
            grid.height = random.Next(3, 48);
            grid.cellSize = 1f;
            var mask = new char[grid.width * grid.height];
            double walls = .1 + .3 * random.NextDouble();
            for (int i = 0; i < mask.Length; i++) mask[i] = random.NextDouble() < walls ? '#' : '.';
            grid.mask = new string(mask);
            if (random.Next(2) == 0) return grid;
            grid.surfaceHeights = new float[mask.Length];
            grid.surfaceLinks = new byte[mask.Length];
            for (int i = 0; i < mask.Length; i++) grid.surfaceLinks[i] = (byte)(random.Next(256) | random.Next(256));
            return grid;
        }

        private static List<Vector3> Plain(NavGridData grid, VectorInt start, System.Func<VectorInt, bool> done, VectorInt target, bool orNearest, out bool reached)
        {
            var frontier = new Queue<VectorInt>();
            var cameFrom = new Dictionary<VectorInt, VectorInt> { [start] = start };
            var cells = new List<VectorInt>();
            frontier.Enqueue(start);
            reached = false;
            VectorInt end = start;
            while (frontier.Count > 0 && !reached)
            {
                VectorInt at = frontier.Dequeue();
                cells.Add(at);
                if (done(at)) { reached = true; end = at; break; }
                for (int i = 0; i < StepX.Length; i++)
                {
                    int dx = StepX[i], dy = StepY[i];
                    var next = new VectorInt(at.x + dx, at.y + dy);
                    if (!grid.CanTraverse(at.x, at.y, next.x, next.y)) continue;
                    if (dx != 0 && dy != 0 && !(grid.CanTraverse(at.x, at.y, next.x, at.y) && grid.CanTraverse(at.x, at.y, at.x, next.y)
                        && grid.CanTraverse(next.x, at.y, next.x, next.y) && grid.CanTraverse(at.x, next.y, next.x, next.y))) continue;
                    if (cameFrom.ContainsKey(next)) continue;
                    cameFrom[next] = at;
                    frontier.Enqueue(next);
                }
            }
            if (!reached)
            {
                if (!orNearest) return null;
                long best = long.MaxValue;
                foreach (VectorInt cell in cells)
                {
                    long dx = cell.x - target.x, dy = cell.y - target.y, d = dx * dx + dy * dy;
                    if (d < best) { best = d; end = cell; }
                }
            }
            var route = new List<VectorInt> { end };
            while (!cameFrom[end].Equals(end)) { end = cameFrom[end]; route.Add(end); }
            route.Reverse();
            for (int i = route.Count - 2; i > 0; i--)
            {
                VectorInt a = route[i - 1], b = route[i], c = route[i + 1];
                if ((b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x) == 0) route.RemoveAt(i);
            }
            return route.ConvertAll(cell => grid.CellCenter(cell.x, cell.y));
        }
    }
}
