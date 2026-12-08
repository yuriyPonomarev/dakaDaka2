using UnityEngine;

namespace Emberdelve.Feedback
{
    /// <summary>
    /// Balance between the exploration and combat music loops (0 = exploration, 1 = combat). Combat facts
    /// raise it quickly; it holds while fighting continues and falls back slowly once the fight is over, so
    /// a short pause between swings never drops the combat music. Pure rule: tests drive it directly.
    /// </summary>
    public sealed class CombatMusicBlend
    {
        public const float RiseSeconds = 1.5f;
        public const float HoldSeconds = 8f;
        public const float ReleaseSeconds = 6f;

        private float _hold;

        public float Mix { get; private set; }
        public bool Engaged => _hold > 0f;

        /// <summary>Equal-power gains: the two loops share their bed, their distinct layers are uncorrelated.</summary>
        public float ExplorationGain => Mathf.Cos(Mix * Mathf.PI * .5f);
        public float CombatGain => Mathf.Sin(Mix * Mathf.PI * .5f);

        /// <summary>A hit, a block or an enemy wind-up against the local player.</summary>
        public void NoteCombat() => _hold = HoldSeconds;

        public void Reset()
        {
            _hold = 0f;
            Mix = 0f;
        }

        public float Advance(float deltaTime, bool engagedNow)
        {
            if (deltaTime < 0f) deltaTime = 0f;
            _hold = engagedNow ? HoldSeconds : Mathf.Max(0f, _hold - deltaTime);
            Mix = _hold > 0f
                ? Mathf.Min(1f, Mix + deltaTime / RiseSeconds)
                : Mathf.Max(0f, Mix - deltaTime / ReleaseSeconds);
            return Mix;
        }
    }
}
