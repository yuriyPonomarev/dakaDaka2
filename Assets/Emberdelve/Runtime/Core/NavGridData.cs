using UnityEngine;

namespace Emberdelve.Core
{
    /// <summary>
    /// Hand-authored navigation data for the blockout level: a walkable/blocked grid that the enemy
    /// pathfinder uses. It exists so the prototype needs no baked NavMesh (which cannot be produced
    /// without opening the editor). Swap it for com.unity.ai.navigation NavMeshSurface later without
    /// touching enemy logic: only INavigationProvider has to be re-implemented.
    /// </summary>
    [CreateAssetMenu(menuName = "Emberdelve/05 Nav Grid", fileName = "EmberdelveNavGrid")]
    public class NavGridData : ScriptableObject, INavigationGrid
    {
        bool INavigationGrid.Available => this != null;
        int INavigationGrid.Width => width;
        int INavigationGrid.Height => height;
        Vector3 INavigationGrid.Origin => origin;
        float INavigationGrid.CellSize => cellSize;
        string INavigationGrid.Mask => mask;
        byte[] INavigationGrid.SurfaceLinks => surfaceLinks;

        // The scene queries paths synchronously. Each grid owns its scratch buffers until it is unloaded.
        private AI.NavGridPathfinder _routes;
        public AI.NavGridPathfinder Routes => _routes ??= new AI.NavGridPathfinder(this);

        public int width;
        public int height;
        public float cellSize = 2f;
        public Vector3 origin;
        public float navPlaneHeight = 0f;
        [Tooltip("One character per cell. '.' walkable, '#' blocked. Rows are concatenated.")]
        public string mask = string.Empty;
        // Optional runtime surface bake. Empty arrays preserve legacy flat-grid behavior.
        public float[] surfaceHeights;
        public byte[] surfaceLinks;
        public bool HasSurfaceHeights => surfaceHeights != null && surfaceHeights.Length == width * height;
        public bool HasSurfaceLinks => surfaceLinks != null && surfaceLinks.Length == width * height;

        public bool CanTraverse(int x, int y, int nextX, int nextY)
        {
            if (!IsWalkable(x, y) || !IsWalkable(nextX, nextY)) return false;
            int dx = nextX - x, dy = nextY - y;
            if (Mathf.Abs(dx) > 1 || Mathf.Abs(dy) > 1 || (dx == 0 && dy == 0)) return false;
            if (!HasSurfaceLinks) return true;
            int direction = dx == 1 ? (dy == 0 ? 0 : dy == 1 ? 4 : 5) :
                dx == -1 ? (dy == 0 ? 1 : dy == 1 ? 6 : 7) : dy == 1 ? 2 : 3;
            return (surfaceLinks[y * width + x] & (1 << direction)) != 0;
        }

        public bool IsInside(int x, int y) => x >= 0 && y >= 0 && x < width && y < height;

        public bool IsWalkable(int x, int y)
        {
            if (!IsInside(x, y)) return false;
            int index = y * width + x;
            if (index >= mask.Length) return false;
            return mask[index] != '#';
        }

        public Vector3 CellCenter(int x, int y) =>
            origin + new Vector3((x + 0.5f) * cellSize, HasSurfaceHeights && IsInside(x, y) ? surfaceHeights[y * width + x] : navPlaneHeight, (y + 0.5f) * cellSize);

        public VectorInt CellFromWorld(Vector3 world) => new VectorInt(
            Mathf.FloorToInt((world.x - origin.x) / cellSize),
            Mathf.FloorToInt((world.z - origin.z) / cellSize));

        public Vector3 WorldFromCellCenterSafe(VectorInt cell) => CellCenter(Mathf.Clamp(cell.x, 0, width - 1), Mathf.Clamp(cell.y, 0, height - 1));
    }
}
