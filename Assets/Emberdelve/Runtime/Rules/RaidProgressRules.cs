using System;

namespace Emberdelve.Rules
{
    // Same breakpoints as RoyaleFloorEncounter. Integer ticks avoid boundary rounding.
    public static class RaidProgressRules
    {
        public const int FinalFloor = 3;
        public const int TeamSeconds = 2;
        public const float Reach = 2.45f;

        public static int Waves(int elapsed, int duration, int hz)
        {
            if (duration <= 0) return 3;
            if (elapsed < 0 || elapsed >= duration) return 0;
            long last = Math.Max(0,duration - 60L*hz);
            return elapsed >= last ? 3 : elapsed*5L >= last*4 ? 2 : elapsed*2L >= last ? 1 : 0;
        }

        public static float Radius(int elapsed, int duration, float side, out int phase)
        {
            float initial = side*.70710678f + 2;
            float final = Math.Min(initial*.65f,Math.Max(12f,side*.28f));
            float t = duration > 0 ? (float)elapsed/duration : 0;
            phase = t < .45f ? 1 : t < .8f ? 2 : 3;
            if (t <= .2f) return initial;
            if (t < .45f) return initial*(1-.3f*(t-.2f)*4);
            if (t <= .55f) return initial*.7f;
            if (t < .8f) return initial*.7f+(final-initial*.7f)*(t-.55f)*4;
            return final;
        }
    }
}
