using System;
using System.Collections.Generic;
using System.Linq;

namespace Emberdelve.Items
{
    public interface IAmmoCarrier
    {
        bool HasAmmoConfiguration { get; }
        string PrimaryId { get; }
        string SecondaryId { get; }
        int PrimaryLimit { get; }
        int SecondaryLimit { get; }
    }

    public interface IAmmoCatalog
    {
        bool HasAmmoDefinitions { get; }
        bool IsRangedWeapon(string weaponId);
        bool TryGetMagazine(string itemId, out string weaponId, out int capacity);
    }

    /// <summary>Validate ownership, magazine sizes and reserves against a read-only loadout.</summary>
    public static class AmmoCarryRules
    {
        public static int Capacity(IAmmoCarrier character, string weaponId)
        {
            if (character == null || !character.HasAmmoConfiguration) return 0;
            if (character.PrimaryId != null && character.PrimaryId == weaponId)
                return Math.Max(0, character.PrimaryLimit);
            if (character.SecondaryId != null && character.SecondaryId == weaponId)
                return Math.Max(0, character.SecondaryLimit);
            return Math.Max(0, Math.Max(character.PrimaryLimit, character.SecondaryLimit));
        }

        public static bool TryValidate(this OfflineAmmunition ammo, IEnumerable<ItemSnapshot> owned, IAmmoCatalog catalog, IAmmoCarrier character, out string reason)
        {
            if (!ammo.ValidateRecords(out reason)) return false;
            if (owned == null || catalog == null || !catalog.HasAmmoDefinitions ||
                character == null || !character.HasAmmoConfiguration) { reason = "Missing ammunition ownership context"; return false; }
            var items = owned.ToArray();
            foreach (var entry in ammo.loaded)
            {
                var matches = items.Where(i => i != null && i.uid == entry.uid).ToArray();
                if (matches.Length != 1 || !catalog.TryGetMagazine(matches[0].itemId, out var weapon, out int size) ||
                    weapon != entry.weaponId || entry.magazine > Math.Max(1, Math.Min(size, 99)))
                { reason = "Loaded ammunition does not match an owned weapon or magazine capacity"; return false; }
            }
            foreach (var entry in ammo.carried)
                if (!catalog.IsRangedWeapon(entry.weaponId) || entry.quantity > Capacity(character, entry.weaponId))
                { reason = "Invalid carried ammunition type or capacity"; return false; }
            foreach (var entry in ammo.stored)
                if (!catalog.IsRangedWeapon(entry.weaponId) || entry.quantity > OfflineAmmunition.StoredCapacity)
                { reason = "Invalid stored ammunition type or capacity"; return false; }
            reason = null; return true;
        }
    }
}
