using UnityEngine;
using Emberdelve.Data;

namespace Emberdelve.Combat
{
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
    }
}
