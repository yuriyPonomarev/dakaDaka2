#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using UnityEngine;

namespace Emberdelve.Review
{
    // Bound alongside the raid's presentation and profile. Unbound probes must fail the sample.
    public static class RaidInspection
    {
        public static Func<bool> ProfileLeased;
        public static Func<Camera, int> CheckVisibility;
    }
}
#endif
