# Player armor set, inventory icons and armor loot (26 November 2026)

User requests:
- "сделай нормальные миниатюры для инвентаря для оружия, брони и т.д.";
- add more armor, including trousers and a helmet.

The worn Meshy armor was rejected ("плохо выглядит"). The user's earlier "давай сам сгенерируй 8 предметов" meant: model them yourself, not with Meshy. The pieces were then authored in code (Fable worker). Their icons were accepted.

## Items

The item data lives in `Editor/EmberdelveMeshyArmor.cs` (`Specs`, `EnsureItems`). The file name is historical; the class holds item data only.

**Reference source.** Decoded common-rarity (2001) armor of the same kind in `D:/DarkAndDarker-decoded/pakchunk500-Windows/.../V2/ItemProperty/ItemProperty/Id_ItemProperty_Primary_<Name>_2001.json`, with footprints from `.../V2/Item/Item/Id_Item_<Name>_2001.json`.

**How the reference values are used.**
- The move penalty is in reference points, exactly as in the reference.
- Armor = reference armor rating / 5. This is our choice: under the project rule `100/(100+rating)` (ARMOR_RULES.md), a full reference-scale kit would cut physical damage by more than half.
- Other reference properties are not ported: headshot reduction, projectile reduction, magic resistance, luck and the like.

| Item id | Slot | Footprint | Armor | Move penalty | Other | Reference |
|---|---|---|---|---|---|---|
| leather_cap | Head | 2x2 | 3 | 5 | – | LeatherCap: AR 14, move -5 |
| kettle_hat | Head | 2x2 | 4 | 8 | – | KettleHat: AR 18-19, move -8 |
| barbute | Head | 2x2 | 5 | 10 | – | BarbutaHelm: AR 22-23, move -10 |
| cloth_trousers | Legs | 2x3 | 2 | 5 | – | ClothPants: AR 10, move -5 |
| padded_leggings | Legs | 2x3 | 3 | 6 | – | PaddedLeggings: AR 14, move -6 |
| plate_legs | Legs | 2x3 | 6 | 18 | – | PlatePants: AR 30-33, move -18 |
| padded_gambeson | Chest | 2x3 | 8 | 15 | max health +3 | HeavyGambeson: AR 40, move -15, max health +3 |
| mail_hauberk | Chest | 2x3 | 10 | 20 | – | ScaledArmor (chain): AR 51, move -20 |

## Models

All eight pieces are original meshes authored in code by `Editor/EmberdelveAuthoredArmor.cs` (menu Emberdelve/Visual/Build Authored Armor). Assets are in `Art/Models/Equipment/AuthoredArmor/`; display prefabs are `Prefabs/Visual/Equipment/IV_<id>.prefab`; entries are in `Resources/Emberdelve/ItemVisualCatalog.asset`.

**Helmets.**
- Rigid shells on the Head bone.
- The fit grows until no covered head point lies outside the shell; the build fails if one does.
- Points outside: 0/289 (leather cap), 0/224 (kettle hat), 0/1884 (barbute).

**Garments.** One skinned mesh each, derived from the Human body mesh, so they keep the body's skin weights.

**Triangle counts.**

| Item | Triangles |
|---|---|
| leather_cap | 4,816 |
| kettle_hat | 4,570 |
| barbute | 8,952 |
| cloth_trousers | 7,686 |
| padded_leggings | 7,410 |
| plate_legs | 11,684 |
| padded_gambeson | 14,548 |
| mail_hauberk | 14,028 |

**Runtime change.** `EquippedArmorView`: a Chest item now also hides the class model's `Belt`, `Buckle` and `BeltPouch` parts.

**Rejected Meshy generations.** 192 credits (8 references at 9, 8 models at 15). Balance 869 before.
- Downloads stay in `SourceArt/AI/Meshy/PlayerArmor/`, with `manifest.json` holding prompts, task ids, settings and SHA-256.
- Imports stay under `Art/Models/AI/Meshy/PlayerArmor/`.
- Nothing references them. Delete them later only with the user's agreement.

**Why the generated garments failed.**
- Closed shells capped the waist, neck and cuffs.
- Lowered sleeves were fused to the flanks.
- These became webs and discs once skinned.

**Editor pitfalls hit along the way.**
- Rewriting an already loaded mesh with `EditorUtility.CopySerialized` left its GPU copy stale in editor renders.
- `recompile_status` can report the previous compile; confirm that the new code is loaded before trusting a render.

## Inventory icons

`Editor/EmberdelveItemIcons.cs` (menu Emberdelve/Visual/Bake Item Icons) renders every catalog item from the model the game shows:
- weapons from their first-person view model;
- potions and bandages from their procedural visual;
- everything else from the world model.

**Format.** Transparent, at the item's grid aspect (256 px per cell). Weapons and ammunition turn in the picture plane to fill their slot; worn gear, bottles and trinkets stand upright.

**Output.** `Art/Models/Equipment/Icons/<itemId>.png` (32 items), assigned to `ItemVisualCatalog` entries. Items without a world model, such as potions, get an icon-only entry.

**Review sheet.** `Logs/acceptance/item-icons-20261126/inventory-icons.png`.

## Loot

`EmberdelveAssetLibrary.ApplyArmorLoot` runs after `ApplySwordFamilyLoot` in BuildAll. It appends entries after every older one, as U2B11 and U5B did:

| Table | Added items | Weight | Rarity |
|---|---|---|---|
| Supply | leather_cap, cloth_trousers | 1 each | Common |
| Ember | kettle_hat, padded_leggings, padded_gambeson | 2 each | Uncommon |
| Sealed | barbute, plate_legs, mail_hauberk | 2 each | Rare |

Rarity is set in `ApplyLootRarityProfiles`.

**Effect on seeded rolls.** The added weight changes every seeded roll on these tables. Entry counts go from 5/6/5 to 7/9/8. The gate expectations were updated in AffixProfile and CloakSlot, and the LootGoldenCapture rows were re-recorded (see Verification).

## Evidence

**Worn renders.** In `Logs/acceptance/meshy-armor-20261126/`:
- `worn-sheet.png`: four outfits in Idle, Walk, Run and Block, from front, side and back;
- `helmets-closeup.png`;
- `README.txt`;
- `before-meshy/`: the rejected version.

These are editor preview stills of single frames, not motion and not Play.

## Verification

See CURRENT_WORK for the run ids and results.

## Open

**Known visual limitations (from the authoring report):**
- the cloth trousers read as thick hose;
- the gambeson and hauberk skirt swings out behind a lifted thigh when running;
- the quilting wobbles on the shoulders;
- the steel is bright and clean;
- the cuisses and greaves are open half-shells.

**Not checked:**
- the Archer body;
- the first-person view;
- the in-game look in Play;
- network observers.

**Not ported:** the reference's secondary armor properties.

## Standard body and random bot kits (26 November 2026)

User request: "замени для воина и лучника модельку на стандартную, чтобы на них нормально сидели броня и оружие, также всем ботам выдай случайные комплекты брони и оружия".

**Warrior body.**
- `Class_Warrior` pointed at the Meshy `CryptDelver` body (installed 18 Nov). The armor is fitted to the Human body, so it did not fit.
- The class now uses the Human `PlayerVisuals/Warrior.prefab`. The Archer already did.
- The Warrior controller got `LocoScale`, and the prefab got `LocomotionStrides`.

**Bot kits.** `Runtime/AI/BotOutfitter.cs` (rules in its summary). It runs on the server after the class kit is seeded and uses the ordinary bag-to-slot equip path. Every piece is a Common item with its own uid and drops with the bot.

**Evidence.**
- Stills: `Logs/acceptance/bot-kits-20261126/sheet.png`.
- Gates: see CURRENT_WORK.

**Not checked:**
- the bots in Play;
- network observers watching an outfitted bot;
- the cloak simulation over the new armor.
