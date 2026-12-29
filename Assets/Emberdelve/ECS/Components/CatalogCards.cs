using System.Collections.Generic;
using Emberdelve.Core;
using Emberdelve.Stats;
using UnityEngine;

namespace Emberdelve.Data
{
    public static class SkillSockets
    {
        public const int Active = 2;
        public const int Passive = 2;
    }

    public enum SkillSlot
    {
        Active = 0,
        Passive = 1,
    }

    /// <summary>
    /// Which runtime behavior consumes this asset. The behavior is looked up in SkillBehaviorCatalog,
    /// so a new skill that reuses an existing effect kind is a new asset with no new code, and a new
    /// effect kind is one small behavior class plus one catalog line. Nothing branches on the class,
    /// the skill id or the display name anywhere in the runtime.
    /// </summary>
    public enum SkillEffectKind
    {
        None = 0,
        Dash = 1,
        AreaCry = 2,
        SpreadShot = 3,
        PiercingShot = 4,
        PassiveStat = 5,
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

    /// <summary>Read-only attributes needed by a tooltip or equipment slot.</summary>
    public interface IItemDescription
    {
        IItemCard Definition { get; }
        string UidText { get; }
        AffixRarity Rarity { get; }
        System.Collections.Generic.IReadOnlyList<Emberdelve.Items.AffixRecord> Affixes { get; }
    }

    public enum ConsumableUseKind { Potion = 0, Bandage = 1 }

    public enum ItemKind { Currency, Consumable, Relic, AmmoPack, Weapon, Armor }

    public interface IWeaponCard
    {
        string displayName { get; }
        string weaponId { get; }
        string ammoDisplayName { get; }
        float baseDamage { get; }
        float reach { get; }
        int magazineSize { get; }
        DamageType damageType { get; }
        bool IsRanged { get; }
    }

    public interface IItemCard : Emberdelve.Items.IBeltItem
    {
        string displayName { get; }
        string itemId { get; }
        string description { get; }
        EquipmentSlot equipSlot { get; }
        IWeaponCard grantedWeapon { get; }
        StatModifier[] statModifiers { get; }
        ItemKind kind { get; }
        int EffectiveMaxStack { get; }
        int value { get; }
        int healAmount { get; }
        int ammoGrant { get; }
        float moveSpeedPenalty { get; }
        float useChannelSeconds { get; }
        float healOverTimeSeconds { get; }
        Color iconColor { get; }
        Vector2Int EffectiveFootprint { get; }
        bool IsEquippable { get; }
        bool IsBandage { get; }
        bool IsRecoveredAmmo { get; }
        bool GrantsWeapon { get; }
        AttributeBonuses AttributeBonusTotals { get; }
        bool MatchesAmmo(IWeaponCard weapon);
    }

    public interface ISkillCard
    {
        string displayName { get; }
        string skillId { get; }
        string description { get; }
        string ShortSummary { get; }
        Color iconColor { get; }
        int EffectiveManaCost { get; }
        float EffectiveCooldown { get; }
        bool IsPassive { get; }
    }

    public interface IClassCard
    {
        string displayName { get; }
        string classId { get; }
        string description { get; }
        Color accentColor { get; }
        int maxHealth { get; }
        int maxReserveAmmo { get; }
        float moveSpeed { get; }
        float sprintSpeed { get; }
        float blockReduction { get; }
        IWeaponCard primaryWeapon { get; }
        IWeaponCard secondaryWeapon { get; }
        bool CanGuard { get; }
        IReadOnlyList<ISkillCard> Options(SkillSlot slot);
    }

    public interface IItemCards
    {
        IItemCard FindCard(string id);
    }
}
