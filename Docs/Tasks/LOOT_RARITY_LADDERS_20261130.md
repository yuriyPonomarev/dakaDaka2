# Loot rarity ladders (30 November 2026)

Owner request, 30 November: the six-tier ladder (Common white, Uncommon green, Rare blue, Epic purple, Legendary orange, Unique red), then "make purple, orange and red items drop". Before this slice no table declared a rarity ladder, so gear dropped only at the per-entry tier (Common..Rare).

## Reference facts (decoded)

Source: `D:/DarkAndDarker-decoded/pakchunk500-Windows/DungeonCrawler/Content/DungeonCrawler/Data/Generated/V2/`, decoded from `C:/Users/yrapa/Downloads/DarkAndDarker-extracted` with `Tools/DarkerReference`.

- `LootDrop/LootDropRate/ID_Droprate_*.json`: `LootDropRateItemArray` of (`LuckGrade`, `DropRate`), grades 0..8.
- Grade to rarity: `LootDrop/LootDrop/ID_Lootdrop_Drop_Caskets.json` lists one item per grade (grade 1 `Id_Item_Armet_1001` .. grade 7 `Id_Item_Armet_7001`), and `Item/Item/Id_Item_Armet_<n>.json` `RarityType` gives 1001 Poor, 2001 Common, 3001 Uncommon, 4001 Rare, 5001 Epic, 6001 Legend, 7001 Unique. So grade 0 = no drop, 1 Poor, 2 Common, 3 Uncommon, 4 Rare, 5 Epic, 6 Legendary, 7 Unique, 8 Artifact (8 inferred from the order; no 8001 Armet exists).
- Which containers use which rate: `LootDrop/LootDropGroup/*.json` (`LootDropGroupItemArray` rows at `DungeonGrade` 0): LowRate - wooden chests, barrels, common coffins, mimics; MediumRate - caskets, flat chests, regular skeletons (`SkeletonFootman_Hard` etc.); HighRate - ornate chests, coffers, stone tombs; VeryHighRate - royal coffins, cursed chests, champions on Hard; MarvelousRate - marvelous chest; `Monsters_SubBosses` - skeleton champions and other sub-bosses.
- Base rows (grade 0), per 10,000: LowRate C 6680 / U 3000 / R 300 / E 20; MediumRate C 5450 / U 4000 / R 500 / E 50; HighRate U 7250 / R 2500 / E 250; VeryHighRate R 9000 / E 1000; Monsters_SubBosses U 7250 / R 2500 / E 250; Accessory_OrnateSmall_N_Mid (after its "no drop" column) R 70 / E 29 / L 1 of 100. No base row uses Poor.
- Graded rows: tables suffixed `_1001` .. `_5031` exist. The `x001` family adds a little Legendary (e.g. MediumRate_1001 L 10); the `3xxx` family is the only one with Unique (HighRate_3001 U 30, VeryHighRate_3001 E 7900 / L 1800 / U 300). `Dungeon/DungeonGrade/Id_DungeonGrade_Crypts_HR.json` shows `ItemRarityShow` Artifact for High Roller and Legend for Normal, so `3xxx` being the high-roller rows is an inference, not decoded linkage (the dungeon records' grade fields did not decode cleanly).

## Adaptation

Our game has one difficulty, so base rows are used, and the relic-locked sealed chest takes the high-roller row so every tier exists in play. Poor and Artifact columns are dropped (not in our ladder); the "no drop" column is dropped because our tables decide whether something drops on their own - the ladder only picks the tier of each gear unit that dropped.

| Our table | Reference row | C | U | R | E | L | Un |
|---|---|---|---|---|---|---|---|
| `Loot_SupplyChest` | LowRate | 6680 | 3000 | 300 | 20 | | |
| `Loot_EmberChest` | HighRate | | 7250 | 2500 | 250 | | |
| `Loot_Enemy_AshenWarden` | Monsters_SubBosses | | 7250 | 2500 | 250 | | |
| `Loot_JewelerCache` | Accessory_OrnateSmall_N_Mid | | | 7000 | 2900 | 100 | |
| `Loot_SealedChest` | VeryHighRate_3001 | | | | 7900 | 1800 | 300 |

Original choices: sealed chest as the only Legendary/Unique container source; Hollow Servitor and Bowman tables drop no gear, so they get no ladder.

Implementation: `Assets/Emberdelve/Editor/EmberdelveRarityLadders.cs` (menu `Emberdelve/Data/Apply Loot Rarity Ladders`, also called by the asset library build after the enemy drop tables). A ladder replaces the per-entry tier of every gear unit on its own random stream; which items drop and how many is unchanged. Tables that now roll affixes got the shared 13-affix catalog (the supply chest had none).

## Evidence

- Nine golden drop lines in `EmberdelveLootGoldenCaptureGate` re-recorded from run `20261130-223943-783`; only tier and affixes changed (items, amounts, uids and table lines identical).
- Gate checks that pinned an item's tier to its entry now accept any ladder tier with that tier's affix count: AffixProfile, CloakSlot, D3Content (jeweler cache), LootPipeline (Warden).
- Mirror runs `20261130-225506-814` and `20261130-225829-696`: LootGoldenCapture, AffixProfile, CloakSlot, D3Content, LootPipeline, ItemCatalog, LootRoller, ChestInstance, AffixDefinition, ItemInstance pass.
- Working Editor EditMode: Loot 39/39, Chest 31/31, Rarity 15/15. Network gates not run: the ladder changes no item, amount or count.

## Limits

- The crypt mini-map (default offline scene) uses only the supply table for its 11 chests, so there gear tops out at Epic (0.2 %). Legendary and Unique drop from the raid's sealed chests and jeweler cache.
- Balance is a straight copy of reference weights; no playtest yet.
