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
        HandUse Hands { get; }
        IItemCard recoveredAmmo { get; }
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
        string ammoWeaponId { get; }
        bool CanStack { get; }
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
        SkillSlot slot { get; }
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
