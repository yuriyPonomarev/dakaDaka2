using UnityEngine;
using Emberdelve.Data;

namespace Emberdelve.Combat
{
    /// <summary>
    /// A combat reaction the authority has put on an entity: a lockout that already exists in the rules (block reaction,
    /// parried attacker, broken guard) given a name, so presentation can show it. The numeric order is the wire value.
    /// Reference: upper-body montages AM_ArmingSword_Block_Weak / _Mid / _Heavy (0.45 / 0.90 / 1.30 s) and
    /// AM_ArmingSword_Deflected (1.267 s); a broken guard is our own stagger (CombatFlowTuning.guardStaggerSeconds).
    /// </summary>
    public enum CombatReactionKind : byte
    {
        None = 0,
        /// <summary>A light hit was held: the defender's guard is pushed a little and it cannot begin an ordinary attack.</summary>
        BlockWeak = 1,
        BlockMid = 2,
        BlockHeavy = 3,
        /// <summary>This entity's attack was parried: it cannot attack and moves slowly.</summary>
        Deflected = 4,
        /// <summary>This entity's guard was broken: it cannot raise the guard and moves slowly.</summary>
        GuardBroken = 5,
    }

    /// <summary>One reaction as presentation sees it: what it is, how long it lasts and how much of it is left.</summary>
    public readonly struct CombatReactionState
    {
        public readonly CombatReactionKind Kind;
        public readonly float Remaining;
        public readonly float Duration;

        public CombatReactionState(CombatReactionKind kind, float remaining, float duration)
        {
            bool sane = kind != CombatReactionKind.None && Finite(remaining) && Finite(duration) && duration > 0f && remaining > 0f;
            Kind = sane ? kind : CombatReactionKind.None;
            Duration = sane ? duration : 0f;
            Remaining = sane ? Mathf.Min(remaining, duration) : 0f;
        }

        public static CombatReactionState None => default;

        public bool IsActive => Kind != CombatReactionKind.None && Remaining > 0f;

        /// <summary>0 when the reaction begins, 1 when it is over.</summary>
        public float Progress => IsActive ? Mathf.Clamp01(1f - Remaining / Duration) : 1f;

        public bool IsBlock => Kind == CombatReactionKind.BlockWeak || Kind == CombatReactionKind.BlockMid || Kind == CombatReactionKind.BlockHeavy;

        /// <summary>The same reaction <paramref name="seconds"/> later (it ends, it never turns into another).</summary>
        public CombatReactionState Advanced(float seconds) =>
            !IsActive || !(seconds > 0f) ? this : new CombatReactionState(Kind, Remaining - seconds, Duration);

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    /// <summary>Anything that can say which combat reaction an entity is in (the combat authority).</summary>
    public interface ICombatReactionSource
    {
        bool TryGetCombatReaction(int combatId, out CombatReactionState state);
    }

    /// <summary>Pure rules of combat reactions. No scene access.</summary>
    public static class CombatReactionRules
    {
        /// <summary>
        /// How hard a held hit was: weak, mid or heavy by impact power against the defender's impact resist. A hit without
        /// impact power, or a defender without a resist value, is weak. The thresholds are ours (the reference rule is native).
        /// </summary>
        public static CombatReactionKind BlockKind(float impactPower, float impactResist, CombatFlowTuning tuning)
        {
            if (tuning == null) return CombatReactionKind.BlockWeak;
            if (float.IsNaN(impactPower) || float.IsNaN(impactResist) || impactPower <= 0f || impactResist <= 0f) return CombatReactionKind.BlockWeak;
            float ratio = impactPower / impactResist;
            if (ratio >= tuning.blockReactionHeavyRatio) return CombatReactionKind.BlockHeavy;
            if (ratio >= tuning.blockReactionMidRatio) return CombatReactionKind.BlockMid;
            return CombatReactionKind.BlockWeak;
        }

        /// <summary>Seconds a block reaction of this kind lasts under <paramref name="tuning"/>.</summary>
        public static float BlockSeconds(CombatReactionKind kind, CombatFlowTuning tuning)
        {
            if (tuning == null) return 0f;
            switch (kind)
            {
                case CombatReactionKind.BlockHeavy: return Mathf.Max(0f, tuning.blockReactionHeavySeconds);
                case CombatReactionKind.BlockMid: return Mathf.Max(0f, tuning.blockReactionMidSeconds);
                case CombatReactionKind.BlockWeak: return Mathf.Max(0f, tuning.blockReactionWeakSeconds);
                default: return 0f;
            }
        }

        /// <summary>
        /// The one reaction to show when several run at once: a broken guard over a parried attack over a block reaction
        /// (the stronger lockout is the one that decides what the entity can do).
        /// </summary>
        public static CombatReactionState Pick(in CombatReactionState guardBroken, in CombatReactionState deflected, in CombatReactionState block)
        {
            if (guardBroken.IsActive) return guardBroken;
            if (deflected.IsActive) return deflected;
            return block.IsActive ? block : CombatReactionState.None;
        }

        /// <summary>Short HUD text for a reaction.</summary>
        public static string Label(CombatReactionKind kind)
        {
            switch (kind)
            {
                case CombatReactionKind.BlockWeak: return "BLOCKED";
                case CombatReactionKind.BlockMid: return "BLOCKED  HARD";
                case CombatReactionKind.BlockHeavy: return "BLOCKED  HEAVY";
                case CombatReactionKind.Deflected: return "PARRIED";
                case CombatReactionKind.GuardBroken: return "GUARD BROKEN";
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Presentation weight of a reaction at <paramref name="progress"/> (0..1): a fast rise over the first
        /// <paramref name="attack"/> of the reaction, held, then an eased return over its last <paramref name="release"/>.
        /// 0 outside the reaction. Used for the knock-back of the hands; the lockout itself is the authority's.
        /// </summary>
        public static float Envelope(float progress, float attack, float release)
        {
            if (float.IsNaN(progress) || progress <= 0f || progress >= 1f) return 0f;
            float a = Mathf.Clamp(attack, 0.01f, 0.5f);
            float r = Mathf.Clamp(release, 0.01f, 1f - a);
            if (progress < a) return Mathf.SmoothStep(0f, 1f, progress / a);
            float releaseStart = 1f - r;
            if (progress <= releaseStart) return 1f;
            return 1f - Mathf.SmoothStep(0f, 1f, (progress - releaseStart) / r);
        }
    }
}
