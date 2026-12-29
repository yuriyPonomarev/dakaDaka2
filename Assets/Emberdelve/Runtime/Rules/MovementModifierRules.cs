using System;

namespace Emberdelve.Stats
{
    /// <summary>
    /// Reference movement modifiers that multiply the resolved ground speed (decoded MovementModifier assets:
    /// Id_MovementModifier_Crouch 0.65, BackwardMove 0.6, Landed 0.65; constants LandingSlowAirTimeThreshold 0.4 s and
    /// LandingSlowTime 0.1 s). How a diagonal backward move is weighted is not decoded: here the slowdown grows with the
    /// backward share of the input, so a pure backpedal is x0.6 and a sideways strafe is not slowed.
    /// </summary>
    public static class MovementModifierRules
    {
        public const float Crouch = 0.65f;
        public const float Backward = 0.6f;
        public const float Landed = 0.65f;
        /// <summary>Minimum air time for a landing penalty (reference LandingSlowAirTimeThreshold).</summary>
        public const float LandingAirTime = 0.4f;
        /// <summary>Seconds the landing slowdown lasts (reference LandingSlowTime).</summary>
        public const float LandingSlowTime = 0.1f;

        // A level jump also lasts over 0.4 s. Only penalize a descent faster than
        // this class's takeoff speed, while keeping the air-time gate for small steps.
        public static bool HardLanding(float airTime, float verticalSpeed, float gravity, float jumpHeight) =>
            airTime > LandingAirTime && verticalSpeed < 0f && verticalSpeed * verticalSpeed > -2f * gravity * jumpHeight;

        /// <summary>
        /// Multiplier for a move input (x = strafe, y = forward, magnitude at most 1): 1 for forward and sideways moves,
        /// <see cref="Backward"/> for a straight backpedal, in between by the backward share of the direction.
        /// </summary>
        public static float BackwardFactor(float strafe, float forward)
        {
            float length = (float)Math.Sqrt(strafe * strafe + forward * forward);
            if (!(length > 0.0001f) || !(forward < 0f)) return 1f;
            float backShare = Math.Min(1f, -forward / length);
            return 1f + (Backward - 1f) * backShare;
        }
    }
}
