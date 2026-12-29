using System.Collections.Generic;

namespace Emberdelve.Data
{
    public interface IPassiveSkill
    {
        string DisplayName { get; }
        string ShortSummary { get; }
        IReadOnlyList<StatModifier> Modifiers { get; }
    }

    public interface IPassiveSource
    {
        // Negative means no source was configured. An explicitly empty list still owns a slot.
        int PassiveCount { get; }
        IPassiveSkill PassiveAt(int index);
    }

    public enum SkillModifierMode
    {
        /// <summary>value = 1.2 means +20% of the base value.</summary>
        Multiplier = 0,
        /// <summary>value = 0.12 means add 0.12 to the base value.</summary>
        Flat = 1,
    }

    /// <summary>One stat change a passive makes. A passive may carry several of them.</summary>
    [System.Serializable]
    public struct StatModifier
    {
        public SkillStat stat;
        public SkillModifierMode mode;
        public float value;

        public StatModifier(SkillStat stat, SkillModifierMode mode, float value)
        {
            this.stat = stat;
            this.mode = mode;
            this.value = value;
        }

        public override string ToString()
        {
            if (stat == SkillStat.BlockReduction)
            {
                float reduction = mode == SkillModifierMode.Multiplier ? value - 1f : value;
                return $"{-100f * reduction:0.#}% block recoil";
            }
            return mode == SkillModifierMode.Multiplier
                ? $"{stat} x{value:F2}"
                : $"{stat} +{value:F2}";
        }
    }
}
