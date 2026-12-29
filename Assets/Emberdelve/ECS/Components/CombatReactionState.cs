using UnityEngine;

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
}
