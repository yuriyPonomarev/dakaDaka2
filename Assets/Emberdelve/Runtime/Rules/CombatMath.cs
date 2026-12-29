using System;

namespace Emberdelve.Rules
{
    public static class CombatMath
    {
        // Match DamageResolver.ResolveSwing. The flat bonus must not be scaled by the blade zone.
        public static float Swing(float damage, float pattern, float combo, float zone, float flat, float power, float location)
        {
            // The Mono authority keeps its local accumulator at full precision until Finalize.
            double amount = damage;
            amount *= Math.Max(.05f, pattern);
            amount *= Math.Max(.05f, combo);
            amount *= Math.Max(0, zone);
            amount += Math.Max(0, flat);
            amount *= Math.Max(0, power);
            amount *= Math.Max(0, location);
            return Math.Max(1f, (float)amount);
        }

        // Held and worn points share one speed floor, including on the character preview.
        public const float PenaltyPointScale = 300f;
        public const float MinHeldFactor = .5f;

        public static float HeldFactor(float main, float off, float worn)
        {
            float points = (main > 0f ? main : 0f) + (off > 0f ? off : 0f);
            if (worn > 0f) points += worn;
            return Math.Max(MinHeldFactor, 1f - points / PenaltyPointScale);
        }

        public static float SanitizeArmorRating(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) || value < 0f ? 0f : value;

        public static bool GuardReadySeconds(float heldSince, float now, float delay) =>
            !float.IsNaN(heldSince) && !float.IsNaN(now) && now - heldSince >= Math.Max(0f, delay) - 1e-4f;

        public static bool UseRecordedGuard(bool enemy, bool bot) => enemy || bot;
        public static bool Ready(int heldTicks, int delay) => heldTicks >= delay;
        public static float PhysicalReduction(float armor)
        {
            if (!(armor > 10) || float.IsInfinity(armor)) return 0;
            if (armor >= 500) return Math.Min(.95f, .939f + .001f * (armor - 500));
            if (armor >= 350) return Interpolate(armor, 350, 500, .789f, .939f);
            if (armor >= 250) return Interpolate(armor, 250, 350, .589f, .789f);
            if (armor >= 150) return Interpolate(armor, 150, 250, .289f, .589f);
            if (armor >= 100) return Interpolate(armor, 100, 150, .189f, .289f);
            if (armor >= 50) return Interpolate(armor, 50, 100, .139f, .189f);
            if (armor >= 40) return Interpolate(armor, 40, 50, .119f, .139f);
            if (armor >= 30) return Interpolate(armor, 30, 40, .089f, .119f);
            if (armor >= 19) return Interpolate(armor, 19, 30, .045f, .089f);
            return Interpolate(armor, 10, 19, 0, .045f);
        }

        private static float Interpolate(float r, float a, float b, float min, float max) =>
            min + (max - min) * ((r - a) / (b - a));
    }
}
