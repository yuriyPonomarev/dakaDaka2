using System.Collections.Generic;
using System.Globalization;
using Emberdelve.Components;
using Emberdelve.Data;
using Emberdelve.Items;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Flow
{
    // Trusted profile boundary. No snapshot, item ID or rolled value is accepted by the login RPC.
    public static class EcsLoadoutSnapshot
    {
        public static bool TryStage(EntityManager em, Entity connection, int preset, string document,
            ItemCatalog catalog, ItemUidRegistry ledger, out string reason)
        {
            reason = "Invalid entry connection or preset";
            if (!em.WorldUnmanaged.IsServer() || !em.HasComponent<NetworkId>(connection) ||
                em.HasComponent<NetworkStreamInGame>(connection) || em.HasComponent<EntryLoadout>(connection)) return false;
            using var query = em.CreateEntityQuery(typeof(ItemRecipes), typeof(RoomLoadout));
            if (query.CalculateEntityCount() != 1) return false;
            var choices = query.GetSingletonBuffer<RoomLoadout>(true);
            if ((uint)preset >= (uint)choices.Length) return false;
            var kit = em.GetComponentData<CombatKitRef>(choices[preset].Prefab).Value;
            var recipes = query.GetSingleton<ItemRecipes>();
            if (!LoadoutSnapshot.TryFromJson(document, out var saved, out reason)) return false;
            if (!saved.ChecksumMatches()) { reason = "Loadout checksum"; return false; }
            var others = ledger?.WithoutOwners(Inventory.SnapshotContainerId, Equipment.SnapshotContainerId);
            if (!ContainerSnapshotValidator.TryValidate(saved.bag, catalog, others, ContainerKinds.Bag, out var bag, out reason) ||
                !ContainerSnapshotValidator.TryValidate(saved.equipment, catalog, others, ContainerKinds.Equipment, out var gear, out reason))
                return false;
            reason = "Invalid loadout dimensions, belt, weapon or duplicate identity";
            if (bag.Width != 10 || bag.Height != 5 || bag.ContainerId != Inventory.SnapshotContainerId ||
                gear.ContainerId != Equipment.SnapshotContainerId) return false;
            var occupied = new HashSet<(ulong, ulong)>();
            using (var existing = em.CreateEntityQuery(typeof(InventoryItem)))
            using (var actors = existing.ToEntityArray(Allocator.Temp))
                foreach (var actor in actors)
                    foreach (var item in em.GetBuffer<InventoryItem>(actor, true))
                        occupied.Add((item.ProfileHigh, item.ProfileLow));
            using (var pending = em.CreateEntityQuery(typeof(LootGrant)))
            using (var actors = pending.ToEntityArray(Allocator.Temp))
                foreach (var actor in actors)
                    foreach (var row in em.GetBuffer<LootGrant>(actor, true))
                        occupied.Add((row.Stack.ProfileHigh, row.Stack.ProfileLow));

            var grants = new List<LootGrant>();
            var belt = new string[LoadoutSnapshot.BeltSlotCount];
            uint active = 0;
            ref var book = ref recipes.Book.Value;
            foreach (var container in new[] { bag, gear })
            foreach (var entry in container.Entries)
            {
                ItemSpec definition = default;
                for (int i = 0; i < book.Items.Length; i++)
                    if (book.Items[i].Key.ToString() == entry.Definition.itemId) { definition = book.Items[i]; break; }
                if (definition.Stack.Item == 0) return false;
                var grant = new LootGrant { Stack = definition.Stack, Positioned = true };
                ref var stack = ref grant.Stack;
                stack.Count = entry.Quantity;
                stack.X = container == bag ? entry.Origin.x : -1;
                stack.Y = container == bag ? entry.Origin.y : (int)entry.Slot;
                if (entry.Instance != null)
                {
                    string uid = entry.Instance.UidText;
                    stack.ProfileHigh = ulong.Parse(uid.Substring(0,16), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    stack.ProfileLow = ulong.Parse(uid.Substring(16), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    if (!occupied.Add((stack.ProfileHigh, stack.ProfileLow))) return false;
                    stack.Rarity = (int)entry.Instance.Rarity;
                    stack.SearchTicks = book.Search[stack.Rarity];
                    foreach (var affix in entry.Instance.Affixes)
                    {
                        uint key = 2166136261;
                        foreach (char c in affix.Id) key = unchecked((key ^ c) * 16777619);
                        grant.Properties.Add(new ItemAffix { Property = key, Stat = (int)affix.StatKey, Value = affix.Value });
                    }
                }
                if (container == gear && EquipmentSlots.IsMainHand(entry.Slot))
                {
                    if (definition.Weapon != kit.Value.Sword && definition.Weapon != kit.Value.Bow) return false;
                    if (entry.Slot == EquipmentSlots.MainHandOf(saved.weaponSet)) active = definition.Weapon;
                    stack.Y = definition.Weapon == kit.Value.Sword ? 1 : 12;
                    if (grants.Exists(x => x.Stack.X == -1 && x.Stack.Y == (definition.Weapon == kit.Value.Sword ? 1 : 12)))
                        return false;
                }
                if (container == bag && stack.X >= bag.Width)
                    belt[stack.X - bag.Width] = entry.Instance == null ? "i:" + entry.Definition.itemId : "u:" + entry.Instance.UidText;
                grants.Add(grant);
            }
            if (active == 0) return false;
            for (int i = 0; i < belt.Length; ++i)
                if ((belt[i] ?? "") != saved.belt[i]) return false;
            em.AddBuffer<LootGrant>(connection).CopyFrom(grants.ToArray());
            em.AddComponentData(connection, new EntryLoadout { Preset = preset, Weapon = active });
            reason = null;
            return true;
        }
    }
}
