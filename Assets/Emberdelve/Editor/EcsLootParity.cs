using System;
using System.Collections.Generic;
using Emberdelve.Authoring;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.Items;
using Emberdelve.Simulation.Items;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    internal static class EcsLootParity
    {
        public static void Check(EntityManager live)
        {
            using var q = live.CreateEntityQuery(typeof(ItemRecipes));
            var recipes = q.GetSingleton<ItemRecipes>();
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(EmberdelveAssetLibrary.ItemCatalogPath);
            using var world = new World("Entry and loot", WorldFlags.GameServer);
            var em = world.EntityManager;
            var room = em.CreateEntity(typeof(ItemRecipes));
            em.SetComponentData(room, recipes);
            var grants = em.AddBuffer<LootGrant>(em.CreateEntity());
            var tables = ItemRecipeImporter.Tables();
            var issuer = ItemIdentityIssuer.CreateSeeded(new DeterministicRng(0x0123456789ABCDEFUL));
            var drops = new List<LootDrop>();
            var keys = new Dictionary<ItemData,uint>();
            int rolls = 0, units = 0, properties = 0;
            void Compare(int table, ulong seed)
            {
                var source = tables[table];
                if (!source.TryRollSeeded(seed, drops, catalog, issuer, out var error))
                    throw new InvalidOperationException(source.name + " " + error);
                grants.Clear();
                LootRollSystem.Roll(ref recipes.Book.Value, table, seed, grants);
                void Fail(int index) => throw new InvalidOperationException($"Loot mismatch {source.tableId} seed={seed:X16} row={index}");
                int at = 0;
                foreach (var drop in drops)
                {
                    if (!keys.TryGetValue(drop.Item, out uint key)) keys.Add(drop.Item, key = ItemRecipeImporter.Key(drop.Item));
                    int left = drop.Amount;
                    while (left > 0)
                    {
                        if (at >= grants.Length) Fail(at);
                        var actual = grants[at];
                        int n = Math.Min(left, drop.Item.StackLimitForFootprint);
                        if (actual.Stack.Item != key || actual.Stack.Count != n || actual.Stack.Rarity != (int)drop.Rarity ||
                            actual.Properties.Length != (drop.Instance?.AffixCount ?? 0)) Fail(at);
                        for (int j = 0; j < actual.Properties.Length; ++j)
                        {
                            var property = actual.Properties[j];
                            var expected = drop.Instance.Affixes[j];
                            if (property.Property != AssetIdentity.Number(expected.Id) || property.Stat != (int)expected.StatKey ||
                                property.Value != expected.Value) Fail(at);
                            properties++;
                        }
                        units += n;
                        left -= n;
                        ++at;
                    }
                }
                if (at != grants.Length) Fail(at);
                ++rolls;
            }
            void Golden(string name, ulong seed) => Compare(Array.FindIndex(tables, t => t.tableId == name), seed);
            Golden("ember_chest",0x0123456789ABCDEFUL);
            Golden("ember_chest",0x0BADF00D12345678UL);
            Golden("sealed_chest",0xCAFEBABE87654321UL);
            Golden("sealed_chest",0x1020304050607080UL);
            Golden("supply_chest",0x3141592653589793UL);
            Golden("enemy_hollow_servitor",0x2718281828459045UL);
            for (int table = 0; table < tables.Length; ++table)
                for (ulong seed = 0; seed < 1000; ++seed) Compare(table, seed);
            Debug.Log($"[Items] loot parity tables={tables.Length} seeds=1000 golden=6 rolls={rolls} units={units} affixes={properties}");
            grants.Clear();
            CheckEntry(live, em, room, catalog, issuer);
        }

        private static void CheckEntry(EntityManager live, EntityManager em, Entity room, ItemCatalog catalog, ItemIdentityIssuer issuer)
        {
            var sword = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Emberdelve/Data/Item_ArmingSwordItem.asset");
            var bandage = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Emberdelve/Data/Item_LinenBandage.asset");
            if (!issuer.TryCreateInstance(sword, 1, AffixRarity.Common, Array.Empty<AffixRecord>(), catalog.Authority,
                    out var instance, out var error)) throw new InvalidOperationException(error);
            var saved = new LoadoutSnapshot
            {
                bag = new ContainerSnapshot { containerId = "bag", kind = ContainerKinds.Bag, width = 10, height = 5,
                    entries = new[] { new ContainerEntry { x = 10, item = new ItemSnapshot { uid = "", itemId = bandage.itemId,
                        quantity = 1, affixes = Array.Empty<AffixSnapshot>() } } } },
                equipment = new ContainerSnapshot { containerId = "equipment", kind = ContainerKinds.Equipment,
                    entries = new[] { new ContainerEntry { slot = EquipmentSlot.Weapon.ToString(), item = instance.ToSnapshot() } } }
            };
            saved.belt[0] = "i:" + bandage.itemId;
            string original = saved.Seal().ToJson();
            using var query = live.CreateEntityQuery(typeof(RoomLoadout));
            var prefab = em.CreateEntity(typeof(CombatKitRef));
            em.SetComponentData(prefab, live.GetComponentData<CombatKitRef>(query.GetSingletonBuffer<RoomLoadout>(true)[0].Prefab));
            em.AddBuffer<RoomLoadout>(room).Add(new RoomLoadout { Prefab = prefab });
            var conn = em.CreateEntity(typeof(NetworkId));
            saved.bag.entries[0].x = 9;
            if (EcsLoadoutSnapshot.TryStage(em, conn, 0, saved.ToJson(), catalog, null, out _) || em.HasBuffer<LootGrant>(conn))
                throw new InvalidOperationException("Damaged loadout published");
            if (!EcsLoadoutSnapshot.TryStage(em, conn, 0, original, catalog, null, out error))
                throw new InvalidOperationException("Entry " + error);
            var staged = em.GetBuffer<LootGrant>(conn);
            if (staged.Length != 2 || staged[0].Stack.X != 10 || staged[1].Stack.X != -1 ||
                $"{staged[1].Stack.ProfileHigh:x16}{staged[1].Stack.ProfileLow:x16}" != instance.UidText)
                throw new InvalidOperationException("Gear identity or belt lost");
            if (EcsLoadoutSnapshot.TryStage(em, em.CreateEntity(typeof(NetworkId)), 0, original, catalog, null, out _))
                throw new InvalidOperationException("Repeated profile UID");
            Debug.Log("[Items] entry checksum, belt, equipment, 128-bit identity and duplicate refusal OK");

            // A warrior can take a sword and a rapier, both melee, into different sets.
            em.DestroyEntity(conn);
            var warrior = query.GetSingletonBuffer<RoomLoadout>(true)[(int)SliceLoadout.Warrior].Prefab;
            em.SetComponentData(prefab, live.GetComponentData<CombatKitRef>(warrior));
            em.AddBuffer<EquippableKit>(prefab).CopyFrom(live.GetBuffer<EquippableKit>(warrior, true));
            var rapier = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Emberdelve/Data/Item_EmberFangBlade.asset");
            if (!issuer.TryCreateInstance(rapier, 1, AffixRarity.Common, Array.Empty<AffixRecord>(), catalog.Authority,
                    out var blade, out error)) throw new InvalidOperationException(error);
            uint id = ItemRecipeImporter.Key(rapier.grantedWeapon);
            var choices = em.GetBuffer<EquippableKit>(prefab, true);
            if (!EquippableKit.TryFind(choices,id,out var equipped) || equipped.Value.Value.Sword != id ||
                equipped.Value.Value.Preset != SliceLoadout.Warrior || equipped.Visual != SliceLoadout.Archer ||
                equipped.Value.Value.VisualPreset != equipped.Visual || !equipped.Value.Value.HasShield ||
                !EquippableKit.TryFind(choices,0,out var bare) || bare.Visual != SliceLoadout.Fists ||
                bare.Value.Value.Preset != SliceLoadout.Warrior || bare.Value.Value.VisualPreset != bare.Visual)
                throw new InvalidOperationException("Warrior rapier or unarmed profile missing");
            saved.bag.entries[0].x = 10;
            saved.weaponSet = 1;
            var alternate = new ContainerEntry { slot = EquipmentSlot.AltWeapon.ToString(), item = blade.ToSnapshot() };
            saved.equipment.entries = new[] { saved.equipment.entries[0], alternate };
            conn = em.CreateEntity(typeof(NetworkId));
            if (!EcsLoadoutSnapshot.TryStage(em, conn, 0, saved.Seal().ToJson(), catalog, null, out error))
                throw new InvalidOperationException("Two melee sets: " + error);
            var selected = em.GetComponentData<EntryLoadout>(conn);
            bool positioned = false;
            foreach (var grant in em.GetBuffer<LootGrant>(conn))
                if (grant.Stack.Item == ItemRecipeImporter.Key(rapier) && grant.Stack.X == -1 &&
                    grant.Stack.Y == (int)EquipmentSlot.AltWeapon) positioned = true;
            if (selected.Set != 1 || selected.Weapon != id || !positioned)
                throw new InvalidOperationException("Second melee set lost its weapon or position");
            em.DestroyEntity(conn);
            saved.equipment.entries = new[] { saved.equipment.entries[0] };
            conn = em.CreateEntity(typeof(NetworkId));
            if (EcsLoadoutSnapshot.TryStage(em, conn, 0, saved.Seal().ToJson(), catalog, null, out _) ||
                em.HasBuffer<LootGrant>(conn) || em.HasComponent<EntryLoadout>(conn))
                throw new InvalidOperationException("Empty secondary set accepted as active");
            em.DestroyEntity(conn);
            saved.weaponSet = 0;
            saved.equipment.entries = new[] { alternate };
            conn = em.CreateEntity(typeof(NetworkId));
            if (!EcsLoadoutSnapshot.TryStage(em, conn, 0, saved.Seal().ToJson(), catalog, null, out error) ||
                em.GetComponentData<EntryLoadout>(conn).Weapon != bare.Weapon)
                throw new InvalidOperationException("Empty main hand did not resolve to fists: " + error);
            Debug.Log("[Items] warrior rapier, two melee sets and empty hand OK");
        }
    }
}
