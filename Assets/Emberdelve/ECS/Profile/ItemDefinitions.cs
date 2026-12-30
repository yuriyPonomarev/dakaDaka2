using System.Collections.Generic;
using Emberdelve.Data;

namespace Emberdelve.Items
{
    /// <summary>
    /// How an item definition becomes one authoritative gear category. The snapshot never carries a category
    /// and a caller never passes one to a factory: the category is resolved from the definition by a resolver
    /// the process trusts, and an affix definition's own allowedCategories is then checked against it.
    /// </summary>
    public delegate bool ItemCategoryResolver(ItemData definition, out AffixCategory category, out string reason);

    /// <summary>
    /// The default trusted mapping from the equipment slots this project actually has to the affix categories.
    /// Weapon and OffHand are held gear, so a shield resolves to Armor (it protects) and a blade to Weapon;
    /// Head/Chest/Hands are Armor, Legs and Feet are Boots, Necklace and both rings are Jewelry (D3b); anything carried rather than worn resolves to None, which is
    /// only ever legal for an item with no affixes.
    ///
    /// U2B11: Back (the cloak slot) resolves to <see cref="AffixCategory.Cloak"/>, so a cloak rolls the
    /// Cloak-category affixes through the same default resolver as every other slot. An authority built with
    /// an explicit resolver delegate remains the way to override the mapping.
    /// </summary>
    public static class ItemCategoryRules
    {
        /// <summary>The mapping itself, usable directly as an <see cref="ItemCategoryResolver"/>.</summary>
        public static bool TryFromEquipmentSlot(ItemData definition, out AffixCategory category, out string reason)
        {
            category = AffixCategory.None;

            if (definition == null)
            {
                reason = "no item definition to map to a gear category";
                return false;
            }

            return GearCategories.TryResolve(definition.equipSlot, definition.itemId, out category, out reason);
        }

        /// <summary>The resolver an authority uses when the caller does not supply one.</summary>
        public static readonly ItemCategoryResolver DefaultResolver = TryFromEquipmentSlot;
    }

    /// <summary>
    /// The trusted catalog an item instance is allowed to be built against: item definitions by stable item
    /// id, affix definitions by stable affix id (validated once, here, with the U2B1 catalog rules), and the
    /// category resolver that decides which gear family a definition belongs to.
    ///
    /// It is a read-only index built atomically: if any entry is null, any id is malformed or any id is
    /// duplicated, the whole authority is refused with a reason and a null output, because an ambiguous
    /// lookup is exactly the hole a snapshot would be pushed through. Nothing here rolls, mints, repairs or
    /// modifies a definition asset.
    ///
    /// "Trusted" means this process's own data. It is not a network authority: a client that builds its own
    /// catalog can build whatever that catalog contains, which is why minting loot and granting ownership
    /// belong to the server (U3B/U4A) and not to these types.
    /// </summary>
    public sealed class ItemInstanceAuthority
    {
        private readonly ItemDefinitionIndex<ItemData, AffixDefinition> _index;
        private readonly ItemCategoryResolver _categoryResolver;

        private ItemInstanceAuthority(ItemDefinitionIndex<ItemData, AffixDefinition> index, ItemCategoryResolver resolver)
        {
            _index = index;
            _categoryResolver = resolver;
        }

        public static bool TryCreate(IReadOnlyList<ItemData> items, IReadOnlyList<AffixDefinition> affixes,
            ItemCategoryResolver categoryResolver, out ItemInstanceAuthority authority, out string reason)
        {
            authority = null;
            if (!ItemDefinitionIndex<ItemData, AffixDefinition>.TryCreate(items, affixes,
                item => item == null ? (false, null) : (true, item.itemId),
                affix => affix == null ? null : affix.id, AffixCatalog.TryValidate, out var index, out reason))
                return false;
            authority = new ItemInstanceAuthority(index, categoryResolver ?? ItemCategoryRules.DefaultResolver);
            return true;
        }

        public static bool TryCreate(IReadOnlyList<ItemData> items, IReadOnlyList<AffixDefinition> affixes,
            out ItemInstanceAuthority authority, out string reason)
        {
            return TryCreate(items, affixes, null, out authority, out reason);
        }

        public int ItemCount => _index.ItemCount;
        public int AffixCount => _index.AffixCount;
        public IReadOnlyList<ItemData> Items => _index.Items;
        public IReadOnlyList<AffixDefinition> AffixDefinitions => _index.OrderedAffixes;
        public bool HasItem(string id) => _index.HasItem(id);
        public bool HasAffix(string id) => _index.HasAffix(id);
        public bool TryResolveItem(string itemId, out ItemData definition, out string reason) =>
            _index.TryResolveItem(itemId, out definition, out reason);
        public bool TryResolveAffix(string affixId, out AffixDefinition definition, out string reason) =>
            _index.TryResolveAffix(affixId, AffixDefinition.IsStableId, out definition, out reason);

        /// <summary>
        /// The authoritative gear category of one definition, from the resolver this authority was built
        /// with. A resolver that reports a failure is a failure; a resolver that returns a multi-category or
        /// unknown set is reported by the instance validation, not narrowed here.
        /// </summary>
        public bool TryCategory(ItemData definition, out AffixCategory category, out string reason)
        {
            return _categoryResolver(definition, out category, out reason);
        }
    }
}
