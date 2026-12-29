namespace Emberdelve.Combat
{
    public static class WallContactRules
    {
        // Preserve the grazing threshold of the original 92-step rapier grid on denser sweeps.
        public static bool EntersWall(float normalStep, int count) =>
            normalStep < -.001f * System.Math.Min(1f, 92f / count);
    }
}
