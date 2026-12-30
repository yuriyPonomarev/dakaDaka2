#if UNITY_EDITOR
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// The raid's particle fire for builders outside this assembly. The crypt mini-map's modules in the raid's look
    /// (owner, 2 Dec 2026) replace their faceted flame tongues with these, so braziers and torches burn the way the
    /// ModularCrypts rooms do.
    /// </summary>
    public static class DungeonFireVfx
    {
        /// <summary>The raid brazier's particle flame (core, tongues, embers, smoke) under <paramref name="anchor"/>.</summary>
        public static Transform BrazierFlame(Transform anchor, bool blue) => EmberdelveTorchFactory.BuildBrazierFlame(anchor, blue);

        /// <summary>The raid's soft torch flame (no sconce, no light) at <paramref name="localPosition"/> under <paramref name="parent"/>.</summary>
        public static Transform TorchFlame(Transform parent, Vector3 localPosition) => EmberdelveTorchFactory.BuildHandheldFlame(parent, localPosition);
    }
}
#endif
