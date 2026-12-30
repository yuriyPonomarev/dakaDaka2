#if UNITY_EDITOR
namespace Emberdelve.EditorTools
{
    // Keep the established build entry point on the current human-proportioned art pipeline.
    public static class EmberdelveClassVisuals
    {
        public static void BuildAndPackage() => EmberdelveGrimClassVisuals.BuildAndPackage();
    }
}
#endif
