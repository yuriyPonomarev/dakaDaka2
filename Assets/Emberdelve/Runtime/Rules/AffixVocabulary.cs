using System;
using Emberdelve.Stats;

namespace Emberdelve.Data
{
    /// <summary>What a passive is allowed to change. Consumed through CharacterStatStack.</summary>
    public enum SkillStat
    {
        MoveSpeed = 0,
        SprintSpeed = 1,
        CrouchSpeed = 2,
        MeleeDamage = 3,
        RangedDamage = 4,
        BlockReduction = 5,
        MaxMana = 6,
        ManaRegen = 7,
        MaxHealth = 8,
        /// <summary>
        /// Physical armor POINTS (Docs/Design/ARMOR_RULES.md, U2B8). Appended after the existing 0..8 values so
        /// every already-authored modifier keeps its numeric meaning. It is a FLAT rating summed once over the
        /// passives and worn gear that declare it, read through the defender contract the rig implements and
        /// mitigated by <see cref="Emberdelve.Combat.DamageResolver"/> on Physical damage only. It is not a pool,
        /// not a multiplier and deliberately not <see cref="BlockReduction"/>: an armor affix never becomes guard.
        /// </summary>
        Armor = 9,
    }

    /// <summary>
    /// The allowlisted affix stat keys from Docs/Design/ITEM_AFFIXES.md: the six ability scores plus the
    /// functional equipment stats an affix is allowed to move. Typed on purpose - a definition, an instance
    /// record or a server packet names one of these values and never a free-form string, so an unknown key
    /// is a rejection at the type boundary instead of a dictionary lookup that quietly yields zero.
    ///
    /// The first six values deliberately mirror SixAttribute's numbering, but the conversion below is an
    /// explicit checked mapping, not a cast the callers are expected to know: AffixStatKey and SkillStat
    /// (what a passive changes) are separate vocabularies and neither is derived from the other.
    /// </summary>
    public enum AffixStatKey
    {
        Strength = 0,
        Dexterity = 1,
        Constitution = 2,
        Intelligence = 3,
        Wisdom = 4,
        Charisma = 5,
        Armor = 6,
        MaxHealth = 7,
        MaxMana = 8,
        MoveSpeed = 9,
        MeleeDamage = 10,
        ProjectileDamage = 11,
        ManaRegen = 12,
    }

    public enum AffixStatRouteKind
    {
        Attribute = 0,
        SkillStatFlat = 1,
        WeaponBaseDamageFlat = 2,
    }

    public enum WeaponBaseDamageChannel
    {
        Melee = 0,
        Projectile = 1,
    }

    /// <summary>Immutable runtime destination for one allowlisted affix key.</summary>
    public readonly struct AffixStatRoute
    {
        public readonly AffixStatRouteKind Kind;
        public readonly SixAttribute Attribute;
        public readonly SkillStat SkillStat;
        public readonly WeaponBaseDamageChannel WeaponDamageChannel;

        private AffixStatRoute(AffixStatRouteKind kind, SixAttribute attribute, SkillStat skillStat,
            WeaponBaseDamageChannel weaponDamageChannel)
        {
            Kind = kind;
            Attribute = attribute;
            SkillStat = skillStat;
            WeaponDamageChannel = weaponDamageChannel;
        }

        internal static AffixStatRoute ForAttribute(SixAttribute attribute) =>
            new AffixStatRoute(AffixStatRouteKind.Attribute, attribute, default, default);

        internal static AffixStatRoute ForSkill(SkillStat stat) =>
            new AffixStatRoute(AffixStatRouteKind.SkillStatFlat, default, stat, default);

        internal static AffixStatRoute ForWeaponDamage(WeaponBaseDamageChannel channel) =>
            new AffixStatRoute(AffixStatRouteKind.WeaponBaseDamageFlat, default, default, channel);
    }

    /// <summary>
    /// Canonical names, prototype per-key bands and the checked mappings for AffixStatKey. Pure and
    /// stateless: nothing here reads an asset, and every method is total over the enum's legal values.
    /// </summary>
    public static class AffixStatKeys
    {
        /// <summary>Number of allowlisted keys.</summary>
        public const int KeyCount = 13;

        /// <summary>Only the declared enum values count; a cast of an arbitrary int is not a key.</summary>
        public static bool IsKnown(AffixStatKey key)
        {
            return key >= AffixStatKey.Strength && key <= AffixStatKey.ManaRegen;
        }

        /// <summary>The six ability-score keys.</summary>
        public static bool IsAttribute(AffixStatKey key)
        {
            return TryAsAttribute(key, out _);
        }

        /// <summary>
        /// Keys whose authored min/max/step and whose rolled values must be whole numbers (the amendment:
        /// "Attribute values are integers; other steps configured"). Armor, HP, mana, speed, damage and
        /// regen keep their own configured steps and are not forced integral.
        /// </summary>
        public static bool IsIntegralKey(AffixStatKey key)
        {
            return IsAttribute(key);
        }

        /// <summary>Canonical lowercase key, spelled exactly as the amendment's allowlist. Empty for an
        /// unknown value, which is how an illegal key shows up in a message instead of a silent "0".</summary>
        public static string Key(AffixStatKey key)
        {
            switch (key)
            {
                case AffixStatKey.Strength: return "strength";
                case AffixStatKey.Dexterity: return "dexterity";
                case AffixStatKey.Constitution: return "constitution";
                case AffixStatKey.Intelligence: return "intelligence";
                case AffixStatKey.Wisdom: return "wisdom";
                case AffixStatKey.Charisma: return "charisma";
                case AffixStatKey.Armor: return "armor";
                case AffixStatKey.MaxHealth: return "max_health";
                case AffixStatKey.MaxMana: return "max_mana";
                case AffixStatKey.MoveSpeed: return "move_speed";
                case AffixStatKey.MeleeDamage: return "melee_damage";
                case AffixStatKey.ProjectileDamage: return "projectile_damage";
                case AffixStatKey.ManaRegen: return "mana_regen";
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Player-facing name of a key ("max_health" shows as "Max health", "armor" as "Armour"). Pure display
        /// text: no rule, roll or save format reads it. Empty for an unknown value.
        /// </summary>
        public static string DisplayName(AffixStatKey key)
        {
            switch (key)
            {
                case AffixStatKey.Strength: return "Strength";
                case AffixStatKey.Dexterity: return "Dexterity";
                case AffixStatKey.Constitution: return "Constitution";
                case AffixStatKey.Intelligence: return "Intelligence";
                case AffixStatKey.Wisdom: return "Wisdom";
                case AffixStatKey.Charisma: return "Charisma";
                case AffixStatKey.Armor: return "Armour";
                case AffixStatKey.MaxHealth: return "Max health";
                case AffixStatKey.MaxMana: return "Max mana";
                case AffixStatKey.MoveSpeed: return "Move speed";
                case AffixStatKey.MeleeDamage: return "Melee damage";
                case AffixStatKey.ProjectileDamage: return "Projectile damage";
                case AffixStatKey.ManaRegen: return "Mana regen";
                default: return string.Empty;
            }
        }

        /// <summary>
        /// One rolled value as a player reads it: sign first ("+3 Strength", "-2 Strength", "+0.09 Move speed",
        /// "+0.2/s Mana regen"). A negative number never prints as "+-".
        /// </summary>
        public static string DisplayLine(AffixStatKey key, float value)
        {
            string number = IsIntegralKey(key)
                ? System.Math.Abs((int)System.Math.Round(value)).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : System.Math.Abs(value).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            string sign = value < 0f ? "-" : "+";
            string unit = key == AffixStatKey.ManaRegen ? "/s" : string.Empty;
            return sign + number + unit + " " + DisplayName(key);
        }

        /// <summary>
        /// Strict allowlist parse for the persistence/transfer boundary: only the canonical keys are
        /// accepted, compared after trimming and case folding. Anything else returns false and leaves the
        /// out parameter at the first legal key rather than guessing.
        /// </summary>
        public static bool TryParseKey(string raw, out AffixStatKey key)
        {
            key = AffixStatKey.Strength;
            if (string.IsNullOrEmpty(raw)) return false;

            string normalized = raw.Trim().ToLowerInvariant();
            for (int i = 0; i < KeyCount; i++)
            {
                AffixStatKey candidate = (AffixStatKey)i;
                if (Key(candidate) != normalized) continue;
                key = candidate;
                return true;
            }
            return false;
        }

        /// <summary>Checked conversion into the attribute rules' own enum. False for the seven non-attribute keys.</summary>
        public static bool TryAsAttribute(AffixStatKey key, out SixAttribute attribute)
        {
            attribute = SixAttribute.Strength;
            if (!TryGetRoute(key, out AffixStatRoute route) || route.Kind != AffixStatRouteKind.Attribute)
                return false;
            attribute = route.Attribute;
            return true;
        }

        private static readonly AffixStatRoute[] Routes =
        {
            AffixStatRoute.ForAttribute(SixAttribute.Strength),
            AffixStatRoute.ForAttribute(SixAttribute.Dexterity),
            AffixStatRoute.ForAttribute(SixAttribute.Constitution),
            AffixStatRoute.ForAttribute(SixAttribute.Intelligence),
            AffixStatRoute.ForAttribute(SixAttribute.Wisdom),
            AffixStatRoute.ForAttribute(SixAttribute.Charisma),
            AffixStatRoute.ForSkill(SkillStat.Armor),
            AffixStatRoute.ForSkill(SkillStat.MaxHealth),
            AffixStatRoute.ForSkill(SkillStat.MaxMana),
            AffixStatRoute.ForSkill(SkillStat.MoveSpeed),
            AffixStatRoute.ForWeaponDamage(WeaponBaseDamageChannel.Melee),
            AffixStatRoute.ForWeaponDamage(WeaponBaseDamageChannel.Projectile),
            AffixStatRoute.ForSkill(SkillStat.ManaRegen),
        };

        /// <summary>One authoritative destination for every legal affix key. Unknown numeric casts fail.</summary>
        public static bool TryGetRoute(AffixStatKey key, out AffixStatRoute route)
        {
            int index = (int)key;
            if ((uint)index >= (uint)Routes.Length)
            {
                route = default;
                return false;
            }
            route = Routes[index];
            return true;
        }

        /// <summary>
        /// The prototype per-key band and default step from Docs/Design/ITEM_AFFIXES.md: attributes +1..3,
        /// armor +1..6, max_health +5..15, max_mana +5..15, move_speed +0.03..0.12 m/s, melee_damage +1..4,
        /// projectile_damage +1..4, mana_regen +0.1..0.4/s. A definition may author a narrower band or step
        /// inside it; it may never author a wider one. False (and zeros) for an unknown key.
        /// </summary>
        public static bool TryPrototypeBand(AffixStatKey key, out float minValue, out float maxValue, out float step)
        {
            switch (key)
            {
                case AffixStatKey.Strength:
                case AffixStatKey.Dexterity:
                case AffixStatKey.Constitution:
                case AffixStatKey.Intelligence:
                case AffixStatKey.Wisdom:
                case AffixStatKey.Charisma:
                    minValue = 1f; maxValue = 3f; step = 1f; return true;
                case AffixStatKey.Armor:
                    minValue = 1f; maxValue = 6f; step = 1f; return true;
                case AffixStatKey.MaxHealth:
                    minValue = 5f; maxValue = 15f; step = 1f; return true;
                case AffixStatKey.MaxMana:
                    minValue = 5f; maxValue = 15f; step = 1f; return true;
                case AffixStatKey.MoveSpeed:
                    minValue = 0.03f; maxValue = 0.12f; step = 0.01f; return true;
                case AffixStatKey.MeleeDamage:
                    minValue = 1f; maxValue = 4f; step = 1f; return true;
                case AffixStatKey.ProjectileDamage:
                    minValue = 1f; maxValue = 4f; step = 1f; return true;
                case AffixStatKey.ManaRegen:
                    minValue = 0.1f; maxValue = 0.4f; step = 0.1f; return true;
                default:
                    minValue = 0f; maxValue = 0f; step = 0f; return false;
            }
        }
    }

    /// <summary>
    /// Which gear families an affix may roll on (the amendment's "profiles may restrict which affixes can
    /// roll on boots, cloak, armour, weapon"). Flags so one definition can name several families and so a
    /// later ItemData mapping is one lookup from an equipment slot to one of these bits - this slice does
    /// not add or rename any equipment slot.
    /// </summary>
    [Flags]
    public enum AffixCategory
    {
        None = 0,
        Boots = 1 << 0,
        Cloak = 1 << 1,
        Armor = 1 << 2,
        Weapon = 1 << 3,
        /// <summary>D3b: necklaces and rings. Armour and movement affixes never roll here (jewelry has no armour).</summary>
        Jewelry = 1 << 4,
    }

    /// <summary>Category-set rules: legal bits only, no silent widening of an authored set.</summary>
    public static class AffixCategories
    {
        /// <summary>The only bits this vocabulary knows.</summary>
        public const AffixCategory All =
            AffixCategory.Boots | AffixCategory.Cloak | AffixCategory.Armor | AffixCategory.Weapon | AffixCategory.Jewelry;

        /// <summary>At least one legal bit and no unknown bit (a hand-cast 16 or 3 is a failure, not a typo).</summary>
        public static bool IsKnownSet(AffixCategory categories)
        {
            int bits = (int)categories;
            if (bits == 0) return false;
            return (bits & ~(int)All) == 0;
        }

        /// <summary>Exactly one legal bit - the shape a rolled affix's target category must have.</summary>
        public static bool IsSingle(AffixCategory categories)
        {
            int bits = (int)categories;
            if (bits == 0) return false;
            if ((bits & ~(int)All) != 0) return false;
            return (bits & (bits - 1)) == 0;
        }

        /// <summary>Canonical names for a message. An unknown bit is reported as such rather than dropped.</summary>
        public static string Describe(AffixCategory categories)
        {
            int bits = (int)categories;
            if (bits == 0) return "none";

            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            for (int i = 0; i < 5; i++)
            {
                int bit = 1 << i;
                if ((bits & bit) == 0) continue;
                if (builder.Length > 0) builder.Append('|');
                builder.Append(((AffixCategory)bit).ToString().ToLowerInvariant());
            }

            int unknown = bits & ~(int)All;
            if (unknown != 0)
            {
                if (builder.Length > 0) builder.Append('|');
                builder.Append("unknown(").Append(unknown).Append(')');
            }

            return builder.ToString();
        }
    }

    /// <summary>
    /// Item rarity: the six-tier ladder the owner set on 30 November 2026 - Common (white), Uncommon (green),
    /// Rare (blue), Epic (purple), Legendary (orange), Unique (red) - on top of the original Common/Uncommon/Rare of
    /// Docs/Design/ITEM_AFFIXES.md. The numeric values are what saves, packets and assets store, so they are STABLE
    /// and append-only: Common=0, Uncommon=1, Rare=2 never change meaning, Epic=3, Legendary=4 and Unique=5 are
    /// appended. 6 belonged to the removed Poor tier and stays retired
    /// (<see cref="Emberdelve.Items.ItemRarityRules.RetiredPoor"/>).
    ///
    /// Treat the value as an identity, not an order. Never compare two AffixRarity values with a relational
    /// operator and never sort by (int): use <see cref="AffixRarities.Ordinal"/>, <see cref="AffixRarities.Compare"/> or
    /// <see cref="AffixRarities.IsAtLeast"/>, which rank Common &lt; Uncommon &lt; Rare &lt; Epic &lt; Legendary &lt;
    /// Unique. There is no Poor and no Artifact tier. This is the affix layer's own enum: no existing ItemKind/EquipmentSlot/
    /// SkillStat numeric value is changed.
    /// </summary>
    public enum AffixRarity
    {
        Common = 0,
        Uncommon = 1,
        Rare = 2,
        Epic = 3,
        Legendary = 4,
        Unique = 5,
    }

    /// <summary>
    /// Rarity rules that reject an unknown rarity instead of clamping it. A thin typed layer over
    /// <see cref="Emberdelve.Items.ItemRarityRules"/>, which owns the table (stored ints, ranks, affix counts) so the
    /// EditMode tests can exercise it without Unity.
    /// </summary>
    public static class AffixRarities
    {
        /// <summary>Number of tiers (6).</summary>
        public const int TierCount = Emberdelve.Items.ItemRarityRules.TierCount;

        /// <summary>Most affixes any tier rolls (5, Unique).</summary>
        public const int MaxAffixCount = Emberdelve.Items.ItemRarityRules.MaxAffixCount;

        /// <summary>Every tier from lowest to highest rank (Common first, Unique last).</summary>
        public static readonly AffixRarity[] ByRank =
        {
            AffixRarity.Common, AffixRarity.Uncommon, AffixRarity.Rare,
            AffixRarity.Epic, AffixRarity.Legendary, AffixRarity.Unique,
        };

        /// <summary>Only the declared members count; a cast of an arbitrary int is not a rarity.</summary>
        public static bool IsKnown(AffixRarity rarity)
        {
            return Emberdelve.Items.ItemRarityRules.IsKnownStored((int)rarity);
        }

        /// <summary>For data that has not been converted to the enum yet (a save file, a packet).</summary>
        public static bool IsKnownValue(int rawRarity)
        {
            return Emberdelve.Items.ItemRarityRules.IsKnownStored(rawRarity);
        }

        /// <summary>Rank of a tier: Common 0, Uncommon 1, Rare 2, Epic 3, Legendary 4, Unique 5. False for an unknown value.</summary>
        public static bool TryOrdinal(AffixRarity rarity, out int ordinal)
        {
            return Emberdelve.Items.ItemRarityRules.TryOrdinal((int)rarity, out ordinal);
        }

        /// <summary>Rank of a known tier, or -1 for an unknown value. Use for sorting keys.</summary>
        public static int Ordinal(AffixRarity rarity)
        {
            return TryOrdinal(rarity, out int ordinal) ? ordinal : -1;
        }

        /// <summary>The tier at a rank (0 Common .. 5 Unique). False outside 0..5.</summary>
        public static bool TryFromOrdinal(int ordinal, out AffixRarity rarity)
        {
            if (Emberdelve.Items.ItemRarityRules.TryStoredAtOrdinal(ordinal, out int stored))
            {
                rarity = (AffixRarity)stored;
                return true;
            }

            rarity = AffixRarity.Common;
            return false;
        }

        /// <summary>
        /// Tier order: negative when a ranks lower, 0 when the same, positive when higher. An unknown value ranks
        /// below every known tier (so a sort never throws), and two unknown values compare by their raw value only to
        /// keep the order total; callers that must reject unknowns check <see cref="IsKnown"/> first.
        /// </summary>
        public static int Compare(AffixRarity a, AffixRarity b)
        {
            int ra = Ordinal(a);
            int rb = Ordinal(b);
            if (ra != rb) return ra < rb ? -1 : 1;
            if (ra >= 0) return 0;
            int ia = (int)a;
            int ib = (int)b;
            return ia == ib ? 0 : (ia < ib ? -1 : 1);
        }

        /// <summary>True when both are known and a is the same tier as or above b.</summary>
        public static bool IsAtLeast(AffixRarity a, AffixRarity minimum)
        {
            return Emberdelve.Items.ItemRarityRules.IsAtLeast((int)a, (int)minimum);
        }

        /// <summary>True for a known tier that rolls at least one affix (Uncommon and above).</summary>
        public static bool RollsAffixes(AffixRarity rarity)
        {
            return TryExpectedAffixCount(rarity, out int count) && count > 0;
        }

        /// <summary>Display name ("Common" .. "Unique"); "Unknown" for an unknown value.</summary>
        public static string Name(AffixRarity rarity)
        {
            return Emberdelve.Items.ItemRarityRules.Name((int)rarity);
        }

        /// <summary>0/1/2/3/4/5 (Common..Unique). An unknown rarity returns false with count -1, never 0.</summary>
        public static bool TryExpectedAffixCount(AffixRarity rarity, out int count)
        {
            return Emberdelve.Items.ItemRarityRules.TryExpectedAffixCount((int)rarity, out count);
        }

        /// <summary>Same rule over a raw numeric rarity; an out-of-range value is rejected, not clamped.</summary>
        public static bool TryExpectedAffixCount(int rawRarity, out int count)
        {
            return Emberdelve.Items.ItemRarityRules.TryExpectedAffixCount(rawRarity, out count);
        }
    }
}
