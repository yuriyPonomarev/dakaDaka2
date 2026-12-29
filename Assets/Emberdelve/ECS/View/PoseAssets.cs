using System;
using Emberdelve.Data;

namespace Emberdelve.View
{
    // Discover already loaded templates by their concrete asset type, without scanning unrelated assets.
    internal static class PoseAssets
    {
        internal static Func<IWeaponPose[]> LoadedWeapons;
        internal static Func<IHeldItem[]> LoadedItems;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static Func<int> BlockerMask;
#endif
    }
}
