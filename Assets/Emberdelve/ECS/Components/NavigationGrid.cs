using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.AI
{
    public interface INavigationProvider
    {
        bool TryFindPath(Vector3 from, Vector3 to, List<Vector3> path);
        bool IsWalkableWorld(Vector3 world);
    }
}

namespace Emberdelve.Core
{
    public interface INavigationGrid
    {
        bool Available { get; }
        int Width { get; }
        int Height { get; }
        float CellSize { get; }
        Vector3 Origin { get; }
        string Mask { get; }
        byte[] SurfaceLinks { get; }
        bool HasSurfaceHeights { get; }
        bool HasSurfaceLinks { get; }
        bool IsInside(int x, int y);
        bool IsWalkable(int x, int y);
        bool CanTraverse(int x, int y, int nextX, int nextY);
        Vector3 CellCenter(int x, int y);
        VectorInt CellFromWorld(Vector3 world);
    }

    public readonly struct VectorInt : System.IEquatable<VectorInt>
    {
        public readonly int x;
        public readonly int y;
        public VectorInt(int xValue, int yValue) { x = xValue; y = yValue; }
        public override int GetHashCode() => x * 73856093 ^ y * 19349663;
        public bool Equals(VectorInt other) => other.x == x && other.y == y;
        public override bool Equals(object obj) => obj is VectorInt other && Equals(other);
        public override string ToString() => $"({x},{y})";
    }
}
