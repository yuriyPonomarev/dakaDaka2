using System;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.Items
{
    public static class AmmoCarryRules
    {
        public static int Capacity(CharacterClassData character, string weaponId)
        {
            if (character == null) return 0;
            if (character.primaryWeapon != null && character.primaryWeapon.weaponId == weaponId)
                return Math.Max(0, character.maxReserveAmmo);
            if (character.secondaryWeapon != null && character.secondaryWeapon.weaponId == weaponId)
                return Math.Max(0, character.secondaryMaxReserveAmmo);
            return Math.Max(0, Math.Max(character.maxReserveAmmo, character.secondaryMaxReserveAmmo));
        }

        public static WeaponData ResolveWeapon(ItemCatalog catalog, string weaponId) =>
            catalog?.Items.FirstOrDefault(i => i != null && i.grantedWeapon != null &&
                i.grantedWeapon.IsRanged && i.grantedWeapon.weaponId == weaponId)?.grantedWeapon;

        public static bool TryValidate(this OfflineAmmunition ammo, IEnumerable<ItemSnapshot> owned, ItemCatalog catalog, CharacterClassData character, out string reason)
        {
            if (!ammo.ValidateRecords(out reason)) return false;
            if (owned == null || catalog == null || character == null) { reason = "Missing ammunition ownership context"; return false; }
            var items = owned.ToArray();
            foreach (var entry in ammo.loaded)
            {
                var matches = items.Where(i => i != null && i.uid == entry.uid).ToArray();
                if (matches.Length != 1 || !catalog.TryResolveItem(matches[0].itemId, out var item, out _) ||
                    item.grantedWeapon == null || !item.grantedWeapon.IsRanged || item.grantedWeapon.weaponId != entry.weaponId ||
                    entry.magazine > Mathf.Clamp(item.grantedWeapon.magazineSize, 1, 99))
                { reason = "Loaded ammunition does not match an owned weapon or magazine capacity"; return false; }
            }
            foreach (var entry in ammo.carried)
                if (ResolveWeapon(catalog, entry.weaponId) == null || entry.quantity > AmmoCarryRules.Capacity(character, entry.weaponId))
                { reason = "Invalid carried ammunition type or capacity"; return false; }
            foreach (var entry in ammo.stored)
                if (ResolveWeapon(catalog, entry.weaponId) == null || entry.quantity > OfflineAmmunition.StoredCapacity)
                { reason = "Invalid stored ammunition type or capacity"; return false; }
            reason = null; return true;
        }
    }
}
