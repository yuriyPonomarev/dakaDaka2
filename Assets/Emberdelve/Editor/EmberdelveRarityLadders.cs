#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Emberdelve.Data;
using Emberdelve.Items;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Rarity ladders of the loot tables that drop gear (owner, 30 Nov 2026: "make purple, orange and red items drop").
    /// Each ladder is one decoded drop-rate table of the reference game, with its Poor and Artifact columns removed
    /// (our ladder has neither) and its "no drop" column removed (our tables decide whether something drops on their
    /// own; the ladder only picks the tier of each gear unit that did drop). Weights are the reference values out of
    /// 10,000. Sources and the adaptation are recorded in Docs/Tasks/LOOT_RARITY_LADDERS_20261130.md.
    ///
    /// Supply chest  <- ID_Droprate_LowRate                 (wooden chests, barrels, common coffins)
    /// Ember chest   <- ID_Droprate_HighRate                (ornate chests)
    /// Ashen Warden  <- ID_Droprate_Monsters_SubBosses      (skeleton champions and other sub-bosses)
    /// Jeweler cache <- ID_Droprate_Accessory_OrnateSmall_N_Mid (jewelry from ornate chests)
    /// Sealed chest  <- ID_Droprate_VeryHighRate_3001       (the high-roller row: our only relic-locked container is the
    ///                                                       one source of Legendary and Unique, an original choice)
    ///
    /// Idempotent: rerunning rewrites the same rungs. A table whose ladder can pick an affix-rolling tier also gets the
    /// shared affix catalog when it has none, because a ladder with no catalog to roll from is refused.
    /// </summary>
    internal static class EmberdelveRarityLadders
    {
        private static readonly (string file, int[] weights)[] Profiles =
        {
            // weights by rank: Common, Uncommon, Rare, Epic, Legendary, Unique
            ("Loot_SupplyChest.asset", new[] { 6680, 3000, 300, 20, 0, 0 }),
            ("Loot_EmberChest.asset", new[] { 0, 7250, 2500, 250, 0, 0 }),
            ("Loot_Enemy_AshenWarden.asset", new[] { 0, 7250, 2500, 250, 0, 0 }),
            ("Loot_JewelerCache.asset", new[] { 0, 0, 7000, 2900, 100, 0 }),
            ("Loot_SealedChest.asset", new[] { 0, 0, 0, 7900, 1800, 300 }),
        };

        [MenuItem("Emberdelve/Data/Apply Loot Rarity Ladders")]
        public static void ApplyFromMenu()
        {
            Apply();
            AssetDatabase.SaveAssets();
        }

        public static void Apply()
        {
            ItemCatalog catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(EmberdelveAssetLibrary.ItemCatalogPath);
            AffixDefinition[] shared = null;
            if (catalog != null && catalog.AffixCount > 0)
            {
                shared = new AffixDefinition[catalog.AffixCount];
                for (int i = 0; i < shared.Length; i++) shared[i] = catalog.Affixes[i];
            }

            foreach ((string file, int[] weights) in Profiles)
            {
                LootTable table = AssetDatabase.LoadAssetAtPath<LootTable>(EmberdelvePaths.Data + "/" + file);
                if (table == null)
                {
                    Debug.LogWarning("[Emberdelve][Loot] rarity ladder skipped, table missing: " + file);
                    continue;
                }

                bool changed = false;
                RarityWeight[] wanted = Rungs(weights);
                if (!SameRungs(table.rarityLadder, wanted))
                {
                    table.rarityLadder = wanted;
                    changed = true;
                }

                if (table.AffixCatalogCount == 0 && RollsAffixes(weights) && shared != null)
                {
                    table.affixCatalog = (AffixDefinition[])shared.Clone();
                    changed = true;
                }

                if (changed) EditorUtility.SetDirty(table);

                List<string> problems = table.Validate();
                for (int i = 0; i < problems.Count; i++) Debug.LogWarning("[Emberdelve][Loot] " + problems[i]);
            }
        }

        private static RarityWeight[] Rungs(int[] weightsByRank)
        {
            List<RarityWeight> rungs = new List<RarityWeight>();
            for (int i = 0; i < weightsByRank.Length && i < AffixRarities.ByRank.Length; i++)
            {
                if (weightsByRank[i] > 0) rungs.Add(new RarityWeight(AffixRarities.ByRank[i], weightsByRank[i]));
            }
            return rungs.ToArray();
        }

        private static bool RollsAffixes(int[] weightsByRank)
        {
            for (int i = 0; i < weightsByRank.Length && i < AffixRarities.ByRank.Length; i++)
            {
                if (weightsByRank[i] > 0 && AffixRarities.RollsAffixes(AffixRarities.ByRank[i])) return true;
            }
            return false;
        }

        private static bool SameRungs(RarityWeight[] current, RarityWeight[] wanted)
        {
            if (current == null || current.Length != wanted.Length) return false;
            for (int i = 0; i < wanted.Length; i++)
            {
                if (current[i] == null || current[i].rarity != wanted[i].rarity || current[i].weight != wanted[i].weight) return false;
            }
            return true;
        }
    }
}
#endif
