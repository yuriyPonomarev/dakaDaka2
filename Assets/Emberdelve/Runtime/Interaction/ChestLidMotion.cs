using UnityEngine;
using Emberdelve.Feedback;

namespace Emberdelve.Interaction
{
    /// <summary>
    /// How a chest lid opens (owner, 30 Nov 2026: a light opening animation, and an opened chest stays open). Presentation
    /// only, shared by the blockout lid (the collider) and the model lid so both move together: the latch gives a few
    /// degrees first, then the lid swings up, slows, passes the rest angle slightly and settles back onto it. Once at rest it
    /// never closes again; the chest's Opened state is what keeps it there, on the server and on every client.
    /// </summary>
    public static class ChestLidMotion
    {
        /// <summary>Seconds from closed to resting open.</summary>
        public const float Seconds = 0.75f;

        /// <summary>Degrees the latch lifts the front edge before the swing.</summary>
        public const float HitchDegrees = 4f;

        private const float HitchShare = 0.12f;
        private const float Overshoot = 1.4f;   // ease-out-back constant: about 7 % past the rest angle

        /// <summary>The lid angle (degrees) <paramref name="seconds"/> after the chest started opening.</summary>
        public static float Angle(float seconds, float openAngle)
        {
            if (seconds <= 0f || openAngle <= 0f) return 0f;
            if (seconds >= Seconds) return openAngle;

            float u = seconds / Seconds;
            float hitch = Mathf.Min(HitchDegrees, openAngle);
            if (u < HitchShare) return hitch * Mathf.Sin(u / HitchShare * Mathf.PI * 0.5f);

            float v = (u - HitchShare) / (1f - HitchShare) - 1f;
            float eased = 1f + (Overshoot + 1f) * v * v * v + Overshoot * v * v;
            return Mathf.LerpUnclamped(hitch, openAngle, eased);
        }

        /// <summary>The opening sound of each chest kind.</summary>
        public static WorldSound OpenSound(ChestVariant variant)
        {
            switch (variant)
            {
                case ChestVariant.Supply: return WorldSound.ChestOpenSupply;
                case ChestVariant.Sealed: return WorldSound.ChestOpenSealed;
                case ChestVariant.Jeweler: return WorldSound.ChestOpenJeweler;
                default: return WorldSound.ChestOpenEmber;
            }
        }
    }
}
