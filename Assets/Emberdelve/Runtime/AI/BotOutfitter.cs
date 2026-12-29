#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Player;

namespace Emberdelve.AI
{
    /// <summary>
    /// User request, 26 November 2026: every bot enters the raid in a random set of catalog armor and with random weapons.
    /// Runs on the server right after the bot's class kit is seeded, through the ordinary bag-to-slot equip path, so each piece is a
    /// real Common item with its own uid that drops with the bot like any other gear.
    /// - Armor: each of head, chest, legs, hands, feet and back gets a random catalog piece of that slot, or stays empty.
    /// - A melee class (ranged weapon not in its first main hand): a random melee weapon in the first main hand; a one-handed weapon
    ///   usually keeps the class shield. The class second set (the Warrior's crossbow and its seeded bolts) stays.
    /// - A ranged class: the class bow and its seeded arrows stay; the second set's main hand gets a random melee weapon.
    ///   Swapping the ranged weapon itself would leave it empty: only the class kit is granted ammunition.
    /// Kit pieces a random piece replaces are discarded, so a bot carries one kit. The roll is seeded by the raid seed and the player id.
    /// </summary>
    public static class BotOutfitter
    {
        public static bool Enabled = true;
        public const double EmptyArmorSlotChance = 0.25;
        public const double ShieldChance = 0.7;

        static readonly EquipmentSlot[] ArmorSlots =
            { EquipmentSlot.Head, EquipmentSlot.Chest, EquipmentSlot.Legs, EquipmentSlot.Hands, EquipmentSlot.Feet, EquipmentSlot.Back };

        /// <summary>Dresses and arms the bot; returns a one-line summary for the log (what was worn, or why a piece was skipped).</summary>
        public static string Apply(PlayerRig rig, ulong raidSeed)
        {
            if (!Enabled) return "disabled";
            Inventory bag = rig != null ? rig.Inventory : null;
            Equipment gear = rig != null ? rig.Equipment : null;
            ItemCatalog catalog = bag != null ? bag.Catalog : null;
            if (bag == null || gear == null || catalog == null || catalog.Items == null) return "no bag, gear or catalog";
            gear.Initialize(rig); // bound in Awake for a spawned prefab; explicit for a rig assembled without it (fixtures)

            var random = new Random(unchecked((int)(raidSeed ^ (raidSeed >> 32)) * 486187739 + rig.PlayerId * 7919));
            var notes = new List<string>();

            foreach (EquipmentSlot slot in ArmorSlots)
            {
                List<ItemData> pieces = Collect(catalog, i => i.kind == ItemKind.Armor && i.equipSlot == slot && i.grantedWeapon == null);
                if (pieces.Count == 0 || random.NextDouble() < EmptyArmorSlotChance) continue;
                Note(notes, Wear(rig, pieces[random.Next(pieces.Count)], slot));
            }

            List<ItemData> melee = Collect(catalog, i => i.kind == ItemKind.Weapon && i.equipSlot == EquipmentSlot.Weapon
                && i.grantedWeapon != null && !i.grantedWeapon.IsRanged && i.grantedWeapon.weaponId != Emberdelve.Data.WeaponData.TorchId);
            if (melee.Count > 0)
            {
                ItemData pick = melee[random.Next(melee.Count)];
                WeaponData first = gear.WeaponOfSet(0);
                bool rangedClass = first != null && first.IsRanged;
                Note(notes, Wear(rig, pick, rangedClass ? EquipmentSlot.AltWeapon : EquipmentSlot.Weapon));
                bool oneHanded = pick.grantedWeapon.Hands == HandUse.OneHanded;
                if (!rangedClass && oneHanded && random.NextDouble() >= ShieldChance && gear.EquippedInstance(EquipmentSlot.OffHand) != null)
                    Note(notes, TakeOff(rig, EquipmentSlot.OffHand));
            }

            rig.InitializeVitals(); // a spawn is a run start: fill the pools the worn gear now sets
            return notes.Count > 0 ? string.Join(" ", notes) : "nothing";
        }

        static List<ItemData> Collect(ItemCatalog catalog, Func<ItemData, bool> accept)
        {
            var list = new List<ItemData>();
            foreach (ItemData item in catalog.Items) if (item != null && accept(item)) list.Add(item);
            return list;
        }

        static void Note(List<string> notes, string note) { if (!string.IsNullOrEmpty(note)) notes.Add(note); }

        /// <summary>Mints the item into the bag, wears it in the slot and discards whatever it displaced (the kit piece, a shield).</summary>
        static string Wear(PlayerRig rig, ItemData item, EquipmentSlot slot)
        {
            Inventory bag = rig.Inventory; Equipment gear = rig.Equipment;
            ItemInstance current = gear.EquippedInstance(slot);
            if (current != null && current.Definition == item) return item.itemId;

            var before = new HashSet<Guid>();
            for (int i = 0; i < bag.Slots.Count; i++) { var instance = bag.InstanceAt(i); if (instance != null) before.Add(instance.Uid); }
            var displaced = new List<Guid>();
            foreach (EquipmentSlot s in new[] { slot, EquipmentSlots.OffHandOf(EquipmentSlots.SetOf(slot)) })
            {
                var worn = gear.EquippedInstance(s);
                if (worn != null) displaced.Add(worn.Uid);
            }

            if (!bag.TryAdd(item, 1, out string reason)) return item.itemId + "(no room: " + reason + ")";
            int index = -1;
            for (int i = 0; i < bag.Slots.Count && index < 0; i++) { var instance = bag.InstanceAt(i); if (instance != null && !before.Contains(instance.Uid)) index = i; }
            if (index < 0) return item.itemId + "(not minted)";
            if (!gear.TryEquipFromInventory(index, slot, out reason))
            {
                bag.TryRemoveAt(index, 1);
                return item.itemId + "(refused: " + reason + ")";
            }
            foreach (Guid uid in displaced)
            {
                int left = bag.IndexOfInstance(uid);
                if (left >= 0) bag.TryRemoveAt(left, 1);
            }
            return item.itemId;
        }

        static string TakeOff(PlayerRig rig, EquipmentSlot slot)
        {
            ItemInstance worn = rig.Equipment.EquippedInstance(slot);
            if (worn == null) return null;
            if (!rig.Equipment.TryUnequip(slot, out string reason)) return "-" + worn.Definition.itemId + "(kept: " + reason + ")";
            int left = rig.Inventory.IndexOfInstance(worn.Uid);
            if (left >= 0) rig.Inventory.TryRemoveAt(left, 1);
            return "-" + worn.Definition.itemId;
        }
    }
}
#endif
