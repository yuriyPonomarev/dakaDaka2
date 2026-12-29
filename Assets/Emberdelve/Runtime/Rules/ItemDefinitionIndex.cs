using System;
using System.Collections.Generic;
using Emberdelve.Data;

namespace Emberdelve.Items
{
    /// <summary>Slot mapping and identifier checks shared by catalog import, loot and profile restore.</summary>
    public static class GearCategories
    {
        public static bool TryResolve(EquipmentSlot slot, string itemId, out AffixCategory category, out string reason)
        {
            category = AffixCategory.None;
            switch (slot)
            {
                case EquipmentSlot.None:
                    reason = null;
                    return true;
                case EquipmentSlot.Weapon:
                    category = AffixCategory.Weapon;
                    reason = null;
                    return true;
                case EquipmentSlot.OffHand:
                    category = AffixCategory.Armor;
                    reason = null;
                    return true;
                case EquipmentSlot.Head:
                    category = AffixCategory.Armor;
                    reason = null;
                    return true;
                case EquipmentSlot.Chest:
                    category = AffixCategory.Armor;
                    reason = null;
                    return true;
                case EquipmentSlot.Legs:
                    category = AffixCategory.Boots;
                    reason = null;
                    return true;
                case EquipmentSlot.Back:
                    category = AffixCategory.Cloak;
                    reason = null;
                    return true;
                // D3b. Hands are armour; Feet are boots (Footpad Boots moved from Legs to Feet); a necklace and both ring
                // slots are Jewelry, a family of their own that never rolls armour or move speed.
                case EquipmentSlot.Hands:
                    category = AffixCategory.Armor;
                    reason = null;
                    return true;
                case EquipmentSlot.Feet:
                    category = AffixCategory.Boots;
                    reason = null;
                    return true;
                case EquipmentSlot.Necklace:
                case EquipmentSlot.RingLeft:
                case EquipmentSlot.RingRight:
                    category = AffixCategory.Jewelry;
                    reason = null;
                    return true;
                default:
                    reason = $"{itemId} declares equipment slot value {(int)slot}, " +
                            $"which is not a slot this project has";
                    return false;
            }
        }

    }

    /// <summary>Ordinal index over the supplied definitions in their original order. Exposes no mutation API.</summary>
    public sealed class ItemDefinitionIndex<TItem, TAffix> where TItem : class where TAffix : class
    {
        public delegate bool AffixValidator(IReadOnlyList<TAffix> definitions, out string reason);

        private readonly Dictionary<string, TItem> _items;
        private readonly Dictionary<string, TAffix> _affixes;
        private readonly IReadOnlyList<TItem> _itemOrder;
        private readonly IReadOnlyList<TAffix> _affixOrder;

        private ItemDefinitionIndex(Dictionary<string, TItem> items, Dictionary<string, TAffix> affixes,
            List<TItem> itemOrder, List<TAffix> affixOrder)
        {
            _items = items;
            _affixes = affixes;
            _itemOrder = itemOrder.AsReadOnly();
            _affixOrder = affixOrder.AsReadOnly();
        }

        public static bool TryCreate(IReadOnlyList<TItem> items, IReadOnlyList<TAffix> affixes,
            Func<TItem, (bool exists, string id)> readItem, Func<TAffix, string> readAffixId,
            AffixValidator validateAffixes, out ItemDefinitionIndex<TItem, TAffix> index, out string reason)
        {
            index = null;
            if (items == null)
            {
                reason = "item catalog is null";
                return false;
            }

            if (items.Count == 0)
            {
                reason = "item catalog is empty";
                return false;
            }

            if (affixes == null)
            {
                reason = "affix catalog is null (pass an empty list for a Common-only authority)";
                return false;
            }

            Dictionary<string, TItem> itemIndex = new Dictionary<string, TItem>(StringComparer.Ordinal);
            List<TItem> itemOrder = new List<TItem>(items.Count);

            for (int i = 0; i < items.Count; i++)
            {
                TItem item = items[i];
                var (exists, id) = readItem(item);
                if (!exists)
                {
                    reason = $"item catalog entry {i} is null";
                    return false;
                }

                if (!ItemIdentityRules.IsStableItemId(id, out reason))
                {
                    reason = $"item catalog entry {i}: {reason}";
                    return false;
                }

                if (itemIndex.ContainsKey(id))
                {
                    reason = $"item catalog entry {i}: duplicate item id '{id}'";
                    return false;
                }

                itemIndex[id] = item;
                itemOrder.Add(item);
            }

            if (affixes.Count > 0 && !validateAffixes(affixes, out reason))
            {
                reason = $"affix catalog is invalid: {reason}";
                return false;
            }

            Dictionary<string, TAffix> affixIndex = new Dictionary<string, TAffix>(StringComparer.Ordinal);
            List<TAffix> affixOrder = new List<TAffix>(affixes.Count);

            for (int i = 0; i < affixes.Count; i++)
            {
                TAffix affix = affixes[i];
                string id = readAffixId(affix);
                if (id == null)
                {
                    reason = $"affix catalog entry {i} is null";
                    return false;
                }

                if (affixIndex.ContainsKey(id))
                {
                    reason = $"affix catalog entry {i}: duplicate affix id '{id}'";
                    return false;
                }

                affixIndex[id] = affix;
                affixOrder.Add(affix);
            }


            index = new ItemDefinitionIndex<TItem, TAffix>(itemIndex, affixIndex, itemOrder, affixOrder);
            reason = null;
            return true;
        }

        public int ItemCount => _items.Count;
        public int AffixCount => _affixes.Count;

        /// <summary>Read-only views of what was accepted, in the order it was supplied.</summary>
        public IReadOnlyList<TItem> Items => _itemOrder;
        public IReadOnlyList<TAffix> OrderedAffixes => _affixOrder;

        public bool HasItem(string itemId)
        {
            return !string.IsNullOrEmpty(itemId) && _items.ContainsKey(itemId);
        }

        public bool HasAffix(string affixId)
        {
            return !string.IsNullOrEmpty(affixId) && _affixes.ContainsKey(affixId);
        }

        /// <summary>
        /// Exact ordinal lookup by the id a snapshot names. An unknown, empty or malformed id is a refusal
        /// with a reason and a null definition - never a nearest match, a prefix match or a case-insensitive
        /// one.
        /// </summary>
        public bool TryResolveItem(string itemId, out TItem definition, out string reason)
        {
            definition = null;

            if (!ItemIdentityRules.IsStableItemId(itemId, out reason))
            {
                reason = $"cannot resolve an item: {reason}";
                return false;
            }

            if (!_items.TryGetValue(itemId, out definition))
            {
                reason = $"unknown item id '{itemId}': it is not in the trusted item catalog";
                return false;
            }

            reason = null;
            return true;
        }

        public bool TryResolveAffix(string affixId, Func<string, bool> isStable, out TAffix definition, out string reason)
        {
            definition = null;

            if (!isStable(affixId))
            {
                reason = $"affix id '{affixId}' is not a stable affix id";
                return false;
            }

            if (!_affixes.TryGetValue(affixId, out definition))
            {
                reason = $"unknown affix id '{affixId}': it is not in the trusted affix catalog";
                return false;
            }

            reason = null;
            return true;
        }
    }
}
