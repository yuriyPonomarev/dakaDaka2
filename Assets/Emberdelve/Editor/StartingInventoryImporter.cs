#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Emberdelve.Authoring;
using Emberdelve.Components;
using Emberdelve.Data;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    internal sealed class StartingInventoryImporter : IStartingInventory
    {
        public LootGrant[] Read(SliceLoadout preset, Action<Object> track)
        {
            var path = preset == SliceLoadout.Archer ? "Assets/Emberdelve/Data/Class_Archer.asset"
                : EmberdelveEcsSliceBuilder.Warrior;
            var hero = AssetDatabase.LoadAssetAtPath<CharacterClassData>(path);
            if (!hero) throw new InvalidOperationException(path);
            track(hero);
            var result = new List<LootGrant>();
            for (int i = 0; i < hero.startingItems.Length; ++i)
            {
                var definition = hero.startingItems[i];
                if (!definition) throw new InvalidOperationException($"{path} starting item {i}");
                track(definition);
                int left = hero.StartingCount(i);
                while (left > 0)
                {
                    var grant = Grant(definition, Mathf.Min(left, definition.StackLimitForFootprint));
                    result.Add(grant);
                    left -= grant.Stack.Count;
                }
            }
            return result.ToArray();
        }

        internal static LootGrant Grant(ItemData definition, int count, int rarity = 0)
        {
            var footprint = definition.EffectiveFootprint;
            return new LootGrant { Stack = new InventoryItem
            {
                Item = AssetIdentity.Number(AssetIdentity.Key(definition)),
                Width = footprint.x, Height = footprint.y, Count = count, Limit = definition.StackLimitForFootprint,
                Rarity = rarity, SearchTicks = Mathf.CeilToInt(Emberdelve.Items.LootSearchRules.SecondsFor(rarity) * SliceRoom.Hz)
            } };
        }
    }
}
#endif
