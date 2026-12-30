#if UNITY_EDITOR
using System;
using System.Linq;
using Emberdelve.Authoring;
using Emberdelve.Components;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Skills;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    internal sealed class ItemRecipeImporter : IItemRecipes
    {
        internal static LootTable[] Tables() => AssetDatabase.FindAssets("t:LootTable", new[] { "Assets/Emberdelve/Data" })
            .Select(guid => AssetDatabase.LoadAssetAtPath<LootTable>(AssetDatabase.GUIDToAssetPath(guid)))
            .OrderBy(t => t.tableId, StringComparer.Ordinal).ToArray();

        internal static uint Key(Object asset) => AssetIdentity.Number(AssetIdentity.Key(asset));

        public BlobAssetReference<ItemBook> Build(Action<Object> track)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(EmberdelveAssetLibrary.ItemCatalogPath);
            track(catalog);
            if (!catalog.TryGetAuthority(out var authority, out var error)) throw new InvalidOperationException(error);
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var book = ref builder.ConstructRoot<ItemBook>();
            var search = builder.Allocate(ref book.Search, 6);
            for (int i = 0; i < search.Length; ++i)
                search[i] = Mathf.CeilToInt(LootSearchRules.SecondsFor(i) * SliceRoom.Hz);
            var definitions = authority.Items.OrderBy(item => Key(item)).ToArray();
            var items = builder.Allocate(ref book.Items, definitions.Length);
            var stack = new CharacterStatStack();
            for (int i = 0; i < items.Length; i++)
            {
                var item = definitions[i];
                track(item);
                if (Key(item) == 0 || (i > 0 && Key(item) == Key(definitions[i - 1])))
                    throw new InvalidOperationException(item.itemId);
                if (item.grantedWeapon) track(item.grantedWeapon);
                if (item.IsRecoveredAmmo)
                {
                    var weapon = catalog?.FindRangedWeapon(item.ammoWeaponId);
                    if (!weapon || weapon.recoveredAmmo != item)
                        throw new InvalidOperationException("Unmatched ammunition " + item.itemId);
                    track(weapon);
                    if (weapon.rangedGuardShape == RangedGuardShape.Crossbow) book.Bolt = Key(item);
                    else if (weapon.rangedGuardShape == RangedGuardShape.Bow) book.Arrow = Key(item);
                }
                stack.SetSource(CharacterStatStack.EquipmentSourceKey, item.statModifiers, null);
                items[i] = new ItemSpec
                {
                    Key = new FixedString128Bytes(item.itemId),
                    Name = new FixedString128Bytes(item.displayName ?? item.itemId),
                    Stack = StartingInventoryImporter.Grant(item, 1).Stack,
                    Slot = (int)item.equipSlot, BeltLimit = QuickBeltRules.StackLimit(item),
                    Weapon = item.grantedWeapon ? Key(item.grantedWeapon) : 0,
                    TwoHanded = item.grantedWeapon && item.grantedWeapon.Hands == HandUse.TwoHanded,
                    Bandage = item.IsBandage,
                    Heal = item.healAmount, Channel = Mathf.CeilToInt(item.useChannelSeconds * SliceRoom.Hz),
                    Duration = Mathf.CeilToInt(item.healOverTimeSeconds * SliceRoom.Hz),
                    Attributes = item.AttributeBonusTotals,
                    Bonus = new Components.StatModifier
                    {
                        Regen = item.StatTotal(SkillStat.ManaRegen), Armor = item.StatTotal(SkillStat.Armor), Mana = item.StatTotal(SkillStat.MaxMana),
                        Health = item.StatTotal(SkillStat.MaxHealth), Movement = CombatProfileImporter.Movement(stack),
                        BlockRecoilReduction = stack.Flat(SkillStat.BlockReduction),
                        GearPenalty = item.GrantsWeapon ? 0f : Mathf.Max(0,item.moveSpeedPenalty)/Combat.CombatFlowRules.PenaltyPointScale,
                        Melee = item.StatTotal(SkillStat.MeleeDamage), Ranged = item.StatTotal(SkillStat.RangedDamage)
                    }
                };
            }
            if (book.Arrow == 0 || book.Bolt == 0) throw new InvalidOperationException("Missing arrows or bolts");
            var sources = Tables();
            book.ChestTable = Array.FindIndex(sources, t => t.tableId == "ember_chest");
            book.EnemyTable = Array.FindIndex(sources, t => t.tableId == "enemy_hollow_servitor");
            if (book.ChestTable < 0 || book.EnemyTable < 0) throw new InvalidOperationException("Missing room loot tables");
            var tables = builder.Allocate(ref book.Tables, sources.Length);
            for (int i = 0; i < sources.Length; ++i)
            {
                var source = sources[i];
                track(source);
                if (source.EntryCount == 0) throw new InvalidOperationException(source.name);
                var properties = (source.affixCatalog ?? Array.Empty<AffixDefinition>()).OrderBy(x => x.id, StringComparer.Ordinal).ToArray();
                foreach (var prop in properties)
                {
                    track(prop);
                    if (!authority.TryResolveAffix(prop.id, out var expected, out error) || expected != prop ||
                        !prop.TryValidate(out error) || prop.weight <= 0) throw new InvalidOperationException(prop.id + error);
                }
                ref var table = ref tables[i];
                table.First = source.guaranteeFirstEntry;
                table.Rolls = Mathf.Max(1, source.maxRolls);
                table.Empty = Mathf.Max(0, source.nothingWeight);
                table.Weight = checked((int)source.RarityLadderTotalWeight);
                var counts = builder.Allocate(ref table.Counts, 6);
                var ladder = builder.Allocate(ref table.Ladder, 6);
                int needed = 0, total = 0;
                for (int j = 0; j < counts.Length; ++j)
                {
                    AffixRarities.TryExpectedAffixCount(j, out int count);
                    counts[j] = count;
                    ladder[j] = source.LadderWeightOf((AffixRarity)j);
                    total += ladder[j];
                    if (ladder[j] > 0) needed = Math.Max(needed, count);
                }
                if (total != table.Weight || (source.UsesRarityLadder && total == 0)) throw new InvalidOperationException(source.name);
                var rows = builder.Allocate(ref table.Entries, source.EntryCount);
                for (int j = 0; j < rows.Length; ++j)
                {
                    var entry = source.entries[j];
                    var item = entry.item;
                    if (!item || !authority.TryResolveItem(item.itemId, out var trusted, out error) || trusted != item ||
                        !AffixRarities.IsKnown(entry.affixRarity) || (!entry.RequestsGearInstance && entry.RequestsRolledGear))
                        throw new InvalidOperationException(source.name + " entry " + j);
                    ref var row = ref rows[j];
                    row.Min = entry.EffectiveMin;
                    row.Max = entry.EffectiveMax;
                    row.Weight = entry.EffectiveWeight;
                    row.Copies = entry.EffectiveCopies;
                    row.Stack = StartingInventoryImporter.Grant(item, 1, (int)entry.affixRarity).Stack;
                    row.Gear = entry.RequestsGearInstance;
                    if (!row.Gear) continue;
                    BakePool(ref row.Properties, item, total == 0 ? counts[row.Stack.Rarity] : needed, false);
                }

                // A rival can wear gear that is not itself a chest drop. Reuse the
                // authored ladder and property catalogue without adding new chest entries.
                if (i == book.ChestTable)
                {
                    if (needed == 0) throw new InvalidOperationException(source.name + " missing rival rarity ladder");
                    var pools = builder.Allocate(ref book.RivalProperties, definitions.Length);
                    for (int j = 0; j < definitions.Length; j++)
                        if (definitions[j].IsEquippable)
                            BakePool(ref pools[j], definitions[j], needed, true);
                }

                void BakePool(ref BlobArray<DropProperty> destination, ItemData item, int required, bool rival)
                {
                    if (!authority.TryCategory(item, out var category, out var why)) throw new InvalidOperationException(why);
                    var eligible = properties.Where(x => x.AllowsCategory(category));
                    if (rival && category == AffixCategory.Weapon && item.grantedWeapon)
                    {
                        var inactive = item.grantedWeapon.IsRanged ? AffixStatKey.MeleeDamage : AffixStatKey.ProjectileDamage;
                        eligible = eligible.Where(x => x.statKey != inactive);
                    }
                    var candidates = eligible.ToArray();
                    var pool = builder.Allocate(ref destination, candidates.Length);
                    if (pool.Length > 64 || pool.Length < required ||
                        candidates.Select(x => x.statKey).Distinct().Count() != pool.Length)
                        throw new InvalidOperationException(source.name + " invalid pool for " + item.name);
                    for (int k = 0; k < pool.Length; k++)
                    {
                        var prop = candidates[k];
                        pool[k] = new DropProperty
                        {
                            Id = AssetIdentity.Number(prop.id), Stat = (int)prop.statKey,
                            Min = prop.minValue, Step = prop.step, Weight = prop.weight,
                            Points = 1 + (long)Math.Round(((double)prop.maxValue - prop.minValue) / prop.step, MidpointRounding.AwayFromZero)
                        };
                    }
                }
            }
            return builder.CreateBlobAssetReference<ItemBook>(Allocator.Persistent);
        }
    }
}
#endif
