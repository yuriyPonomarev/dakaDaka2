namespace Emberdelve.Rules
{
    public static class EmberSealRules
    {
        public static bool Touches(float x, float y, float z) =>
            System.Math.Abs(x) <= .99f && System.Math.Abs(z) <= .43f && y >= -.16f && y <= .22f;
    }
}
