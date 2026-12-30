#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Emberdelve.Data;
using Emberdelve.Player;
using Emberdelve.Items;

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
        internal static string Apply(ITrainingOutfit gear, int playerId, ulong raidSeed)
        {
            if (!Enabled) return "disabled";
            ItemCatalog catalog = gear?.Catalog;
            if (catalog == null || catalog.Items == null) return "no bag, gear or catalog";

            var random = new Random(unchecked((int)(raidSeed ^ (raidSeed >> 32)) * 486187739 + playerId * 7919));
            var notes = new List<string>();

            foreach (EquipmentSlot slot in ArmorSlots)
            {
                List<ItemData> pieces = Collect(catalog, i => i.kind == ItemKind.Armor && i.equipSlot == slot && i.grantedWeapon == null);
                if (pieces.Count == 0 || random.NextDouble() < EmptyArmorSlotChance) continue;
                Note(notes, gear.Wear(pieces[random.Next(pieces.Count)], slot));
            }

            List<ItemData> melee = Collect(catalog, i => i.kind == ItemKind.Weapon && i.equipSlot == EquipmentSlot.Weapon
                && i.grantedWeapon != null && !i.grantedWeapon.IsRanged && i.grantedWeapon.weaponId != Emberdelve.Data.WeaponData.TorchId);
            if (melee.Count > 0)
            {
                ItemData pick = melee[random.Next(melee.Count)];
                WeaponData first = gear.WeaponOfSet(0);
                bool rangedClass = first != null && first.IsRanged;
                Note(notes, gear.Wear(pick, rangedClass ? EquipmentSlot.AltWeapon : EquipmentSlot.Weapon));
                bool oneHanded = pick.grantedWeapon.Hands == HandUse.OneHanded;
                if (!rangedClass && oneHanded && random.NextDouble() >= ShieldChance && gear.HasOffhand)
                    Note(notes, gear.TakeOff(EquipmentSlot.OffHand));
            }

            gear.FillVitals();
            return notes.Count > 0 ? string.Join(" ", notes) : "nothing";
        }

        static List<ItemData> Collect(ItemCatalog catalog, Func<ItemData, bool> accept)
        {
            var list = new List<ItemData>();
            foreach (ItemData item in catalog.Items) if (item != null && accept(item)) list.Add(item);
            return list;
        }

        static void Note(List<string> notes, string note) { if (!string.IsNullOrEmpty(note)) notes.Add(note); }
    }
}
#endif
