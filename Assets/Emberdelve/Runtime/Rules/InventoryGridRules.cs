namespace Emberdelve.Rules
{
    // Validate extents before adding a network-provided coordinate to a width or height.
    public static class InventoryGridRules
    {
        public static bool Fits(int columns, int rows, int x, int y, int width, int height) =>
            width > 0 && height > 0 && columns >= width && rows >= height &&
            x >= 0 && y >= 0 && x <= columns - width && y <= rows - height;

        public static bool Overlap(int x, int y, int w, int h, int u, int v, int a, int b) =>
            (long)x < (long)u + a && (long)u < (long)x + w &&
            (long)y < (long)v + b && (long)v < (long)y + h;

        public static int MergeAmount(int source, int destination, int limit) =>
            source > 0 && destination > 0 && destination < limit ? System.Math.Min(source, limit - destination) : 0;
    }
}
