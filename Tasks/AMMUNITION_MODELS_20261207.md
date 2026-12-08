# Arrows, bolts and their inventory icons (7 Dec 2026)

Owner request (7 Dec 2026): "Давай замоделим стрелы и болты, также 2д миниатюры для инвентаря". Model the arrows and crossbow bolts, and make 2D inventory thumbnails for them.

Second request the same day: upright 1×3 and 1×2 slots and icons, no bundles, up to 40 in a stack. See [the second request](#second-request-loose-arrows-and-bolts-in-upright-slots-7-dec-2026). Third request: the bundles are deleted from the project; see [the third request](#third-request-bundles-deleted-7-dec-2026). The bundle models described below no longer exist.

Status: uncommitted, awaiting owner review.

## Scope

Every arrow and bolt the game draws used to be a stack of Unity cubes: a shaft box, two crossed feather boxes and a flat head box. Each one now comes from one low-poly model generator:

- flight (`ProjectileVisual`), including network replicas;
- the arrow on the first-person and third-person bow, and the handful of a reload (`BowPresentation`);
- the bolt in the crossbow (`WeaponVisualRig` / `WeaponVisualBuilder`);
- the hip quiver of the remote and third-person avatars (`RemoteWeaponPresentation.PlaceQuiver`);
- the ground and inventory models of `arrow_bundle`, `bolt_bundle`, `recovered_arrow` and `recovered_bolt`.

The four icons were re-baked from these ground models by the existing icon baker (`EmberdelveItemIcons`).

## Reference (FModel psk export, measured)

Root: `D:/DarkAndDarker-tools/FModel-nov-2026/app/Output/Exports/DungeonCrawler/Content/DungeonCrawler/`. The measurements come from vertex bounds and per-part clusters of the exported meshes, made with my scratchpad scripts. Values are rounded.

| Mesh | Measured |
|---|---|
| `Item/Weapon/Longbow/SK_Longbow_Arrow.psk` | 68.3 cm overall; 7 cm bodkin; shaft Ø 1.0 cm; 4 vanes 13.4 × 1.74 cm; 2.6 mm nock slot |
| `Item/Weapon/RecurveBow/SK_RecurveBow_Arrow.psk` | 69.6 cm overall; four-blade broadhead 4.7 × 2.06 cm on a socket; shaft Ø 1.3 cm; thread wraps at both fletching ends; 3 parabolic vanes, 13 cm long and up to 2.4 cm off the shaft; nock 1.44 cm |
| `Item/Weapon/SurvivalBow/SM_SurvivalBow_Arrow.psk` | leaf head 2.9 cm wide |
| `Item/Weapon/Crossbow/SM_Crossbow_Bolt_Holder.psk` | bolt 33 cm; square bodkin about 7 cm and about 1 cm across; shaft about 1.2 cm; 2 vanes in one plane, about 8 × 1.4 cm |
| `Item/Weapon/*/SK_*_Quiver.psk`, `SM_SurvivalBow_Arrow_Holder.psk`, `Item/Weapon/Crossbow/SK_Crossbow.psk` | how many shafts a quiver shows, and where the bolt lies in the crossbow |

**Inference, not measured:** materials and colours. The reference meshes were measured as geometry only; the palette is ours (see below).

## Design (original model, reference proportions)

Code: `Assets/Emberdelve/Runtime/Combat/AmmunitionGeometry.cs`. It builds flat-faced meshes with per-face vertex colours for the project's low-poly character shader (`DakaDaka/Low Poly Character`, as the class bodies and gloves use). Material: `Resources/Emberdelve/AmmunitionLowPoly.mat`. The nock is at the model's origin and the point is along +Z.

**Arrow.** A six-sided shaft (Ø about 1 cm) that swells slightly at mid-length, with these parts:

- a horn self nock with two prongs and a 3.2 mm slot;
- oxblood thread whippings at both ends of the fletching;
- oxblood and black cresting rings;
- three shield-cut vanes, 12 cm long. The oxblood cock feather points away from the bow (+X); the other two are grey feather;
- a steel socket with a leaf-shaped broadhead, 2.6 cm wide and 5.6 cm long.

**Bolt.** A six-sided dark-wood shaft with these parts:

- a butt cap;
- a linen binding and a black band;
- a barrel that swells to Ø 1.3 cm;
- an iron socket with a square bodkin, 1.3 cm across;
- two parchment vanes in one plane, 8 cm long.

**Lengths.**

| Use | Arrow | Bolt |
|---|---|---|
| On the string and in the reload handful | 0.69 m | — |
| In the crossbow and in flight | 0.85 m in flight | 0.50 m (`WeaponData.projectileLength`) |
| Hip quiver (heads hidden in the case) | 0.45 m | — |
| Ground and icon models | 0.70 m | 0.42 m |

The flight lengths stay the weapon data's, because they only matter cosmetically. The flight model is drawn 2.2 times thicker with a streak (`ProjectileVisual.MakeFlightReadable`, unchanged), so that it reads at 40 m/s. The reference bolt is 33 cm; ours is longer because the crossbow model's groove is longer. **Open decision:** whether to change `projectileLength` to the reference lengths (arrow 0.70, bolt 0.33–0.42).

**Bundles.** Five shafts in a slightly fanned row. Each shaft is rolled differently, so the vanes do not line up. The row is tied with two cord bands with knots, at 30 % and 60 % of the length.

**Items.**

| Item | Model |
|---|---|
| `arrow_bundle` | sheaf of 5 arrows |
| `bolt_bundle` | sheaf of 5 bolts |
| `recovered_arrow` | one arrow, rolled 60° so that both the head and the fletching read |
| `recovered_bolt` | one bolt |

The builder is `Editor/EmberdelveAmmunitionModels.cs` (menu *Emberdelve/Visual/Build Ammunition Models And Icons*; batch `BuildBatch`). It refills the existing `Prefabs/Items/Loot/Loot_<id>.prefab` through `PrefabUtility.LoadPrefabContents`, so the root keeps the file ID the visual catalog points at, and it asserts that the catalog still points at it. It deletes the obsolete per-material meshes of the earlier ground model (`<id>_{AshWood,ForgedIron,GreyFeather,FlaxCord}.asset`). `EmberdelveLootModels` now skips these four items, and its old arrow and bolt code was removed. `EmberdelveItemIcons.Bake(ids, folder)` re-bakes only the four icons.

## Code changes

| File | Change |
|---|---|
| `Runtime/Combat/AmmunitionGeometry.cs` (new) | the generator: arrow, bolt, bundle, cached meshes, material |
| `Resources/Emberdelve/AmmunitionLowPoly.mat` (new) | a copy of the low-poly player material |
| `Runtime/Combat/ProjectileVisual.cs` | `CreateModel` uses the generator; the box parts were removed |
| `Runtime/Player/BowPresentation.cs` | the nocked arrow and the reload handful use the generator |
| `Runtime/Player/WeaponVisualRig.cs` | the crossbow bolt is a model, not a scaled box; `BoltLength` replaces `_arrow.localScale.z` |
| `Runtime/Player/RemoteWeaponPresentation.cs` | the quiver holds 5 arrow models instead of 4 boxes |
| `Tests/EditMode/Visual/FirstPersonSwingTests.cs` | the crossbow test reads `visual.BoltLength`; the expectation is unchanged |
| `Editor/EmberdelveAmmunitionModels.cs` (new) | ground models, icons and review frames |
| `Editor/EmberdelveItemIcons.cs` | `Bake(itemIds, evidenceFolder)` for a subset |
| `Editor/EmberdelveLootModels.cs` | leaves the four ammunition items to the new builder |

## Measured result

| Model | Triangles | Vertices |
|---|---|---|
| Arrow (any length) | 281 | 559 |
| Bolt (any length) | 184 | 368 |
| `arrow_bundle` (5 arrows, 2 bands) | 1,525 | — |
| `bolt_bundle` (5 bolts, 2 bands) | 1,040 | — |

Bounds of the ground models (m): `arrow_bundle` 0.077 × 0.714 × 0.045; `bolt_bundle` 0.087 × 0.428 × 0.041; `recovered_arrow` 0.046 × 0.700 × 0.044; `recovered_bolt` 0.037 × 0.420 × 0.015. The four prefabs keep their GUIDs and root file IDs (`Loot_recovered_bolt` root `1201802236390114134`, the ID the visual catalog references). `ItemVisualCatalog.asset` came back byte-identical, and the icon `.meta` files are unchanged.

## Evidence

All of it is under `Logs/review/ammunition-20261207/`, rendered in Edit Mode on the test mirrors.

| File | Shows |
|---|---|
| `models-sheet.png` | side and top line-up: the old box arrow, the new arrow (0.69 m) and the bolt (0.50 m), with a 10 cm scale; close-ups of the heads, fletching and nock; the four ground models |
| `game-sheet.png` | first-person bow while nocking, at half draw and at full draw; loaded crossbow; both shafts in flight, from the side and from behind; the four items on the floor at a standing player's eye |
| `inventory-icons.png` | every inventory icon on its slots |
| `icons-before-after.png` | the four old icons (top) against the new ones (bottom) |
| `assets.txt`, `icons.txt` | the measurements above |
| `avatar/` | third-person bow (carried, draw 0.06–1.0) and crossbow on the archer and warrior bodies, with the hip quiver |

Mirror runs:

- `ci3`: sync, compile and `BowGuardShapeTests` 10/10 (run `20261207-164809-942`), then `EmberdelveAmmunitionModels.BuildBatch`, exit 0. Its log is `Logs/review/ammunition-build-20261207.log`.
- `review`: `FirstPersonSwingTests` 227/228 (run `20261207-164146-621`). `CrossbowLoadedVisual_FollowsAmmoAndReloadWithoutMovingMuzzle` and every other crossbow and bow test pass. The one failure is `Sweep_GoesTheWayOfThePattern("Swing_Spin")`, 2 mm short. It fails the same way in every run since 04:39 today, before this slice.
- `DakaDaka_ci`, run `20261207-165254-131`: gates Hands 92/0, Visual 216/0, DrawSpeed 253/0, LootPipeline 9942/0, ProjectileBlock 210/0. EditMode `Emberdelve.Tests.Visual`: 374 tests, 13 failures, all in other agents' areas: `AnatomyRangeTests` (3), `EnemyVisualQuaterniusTests` (5), `WeaponViewModelTests` (4) and `Swing_Spin`.

**Review artefact, fixed.** The first close-ups were rendered at the preview origin, 4 km from the world origin. There the shader's facet normals, which come from screen derivatives of the world position, turned into per-pixel noise. The close frames are now rendered near the world origin, on a layer of their own. Gameplay is not affected: in game a pixel covers far more than the float step.

## Limits

- Not run in Play. In-game lighting (crypt lamps) differs from the preview's two directional lights.
- The flight model's 2.2× thickening and the streak are unchanged. Whether the new model reads better in flight than the box needs a Play recording.
- The skeleton archer was not rendered. Its bow (`EnemyBowRig`) is built by `BowPresentation`, so it now nocks the new arrow, scaled with the bow. Its flights go through `ProjectileVisual`, so they show the new arrow too.
- The colours are an original palette; the reference was used only for proportions.

## Second request: loose arrows and bolts in upright slots (7 Dec 2026)

Owner request: "Сделай размер слота для стрел и болтов по вертикали и миниатюры тоже не по диагонали, а по вертикали, также связки нужно упразднить - просто в стаке и стрел и болтов должно помещаться до 40 штук". Owner answers: "Только предметы" (arrows and bolts become stack items; the per-weapon reserve stays and a stack loads into it piece by piece) and "1×3 и 1×2".

**Reference (decoded, `D:/DarkAndDarker-decoded/pakchunk500-Windows/DungeonCrawler/Content/DungeonCrawler/Data/Generated/V2/Item/`).**

| Record | Measured |
|---|---|
| `Item/Id_Item_Arrow_2001.json` | `MiscType` `Type.Item.Misc.Ammo.Arrow`, `InventoryWidth` 1, `InventoryHeight` 3, `MaxCount` 30 |
| `Item/Id_Item_Bolt_2001.json` | `MiscType` `Type.Item.Misc.Ammo.Bolt`, `InventoryWidth` 1, `InventoryHeight` 2, `MaxCount` 20 |

Our adaptation: the same slot sizes; a stack holds 40 of either (owner's number, not the reference's 30 and 20). The reference has no bundle item. We keep our per-weapon reserve (the owner's choice), so arrows in the bag are loaded into it.

**Items.** `recovered_arrow` ("Arrow") and `recovered_bolt` ("Bolt") are now the only arrow and bolt items. Their IDs stay, so saves and the visual catalog keep working.

| Item | Slot | Stack | Use |
|---|---|---|---|
| `recovered_arrow` | 1×3 | 40 | loads as many arrows as the bow's reserve has room for; the rest stay in the stack |
| `recovered_bolt` | 1×2 | 40 | the same for the crossbow |
| `arrow_bundle`, `bolt_bundle` | — | — | deleted in the third request (below); an old save gets eight loose rounds for each |

**Where the bundles were, and what replaced them.**

| Source | Before | Now |
|---|---|---|
| Archer's starting kit (`Class_Archer`, new `startingItemCounts`) | 1 arrow bundle (8 arrows) | 8 arrows |
| Supply chest (`Loot_SupplyChest`) | 1–2 bundles | 8–16 arrows |
| Hollow Servitor and Hollow Bowman drops | 1 bundle | 6–10 arrows |
| Ashen Halls layout and the three scenes baked from it (`Emberdelve_Crypts`, `_Level01`, `_ModularCrypts`): two pickups each | 1 bundle | 8 arrows |
| Legacy enemy drop lists (`Enemy_BellKeeper`, `_EmberKeeper`, `_HollowBowman`, `_HollowServitor`, `_TempleWidow`; checked only) | bundle | arrow |
| Quartermaster (offline preparation) | both bundles, and single arrows and bolts at 5 gold each | arrows and bolts only, one stack of 10 for 20 gold |

The rounds per source stay the same on average (a bundle held 8).

**Code.**

| File | Change |
|---|---|
| `Runtime/Combat/RangedCombat.cs` | `ReserveSpace`: rounds the reserve can still take |
| `Runtime/Items/LocalInventoryAuthority.cs` | using loose ammunition consumes `min(stack, reserve space)` units in one committed command and grants that many; a full reserve refuses and keeps the stack; packs unchanged |
| `Runtime/Items/Inventory.cs` | `TryConsumeStackSilently` takes several units (it took exactly one); `GiveStartingItems(items, counts)` |
| `Runtime/Items/OfflineProfile.cs` | `UnpackAmmo` loads what fits and leaves the rest; shop stock without bundles; `BuyLot` (10 for loose rounds) and its price; starting kits use the class's counts |
| `Runtime/Data/CharacterClassData.cs` | `startingItemCounts` and `StartingCount(i)` |
| `Runtime/Player/ClassLoadout.cs` | passes the counts (one line; the file has other agents' changes) |
| `Runtime/UI/RaidPreparationScreen.cs`, `Runtime/UI/ItemTooltip.cs` | "LOAD SELECTED" for loose rounds, "x10" on the shop row, a tooltip line |
| `Editor/EmberdelveAssetLibrary.cs` | builder: `Arrows` and `Bolts` with their slot, stack and description, and every bundle source above |
| `Editor/EmberdelveAmmunitionModels.cs`, `Editor/EmberdelveItemIcons.cs` | upright icon (below) |
| `Editor/EmberdelveLootPipelineGate.cs` | the Servitor drop check counts arrows; the expectation is the old 0.53 drops per kill × 8 rounds |
| `Editor/EmberdelveContainerSnapshotGate.cs` | gives the starting kit with its counts, as `ClassLoadout` does |

**Icon.** A handful of three shafts standing upright in the tall slot: heads up, nocks gathered at the bottom, heads fanned 2.4° (arrows) or 4.2° (bolts), each shaft rolled differently so the vanes read. The icon baker no longer turns these two items towards the slot's diagonal. The ground model stays one shaft.

**Tests.**

- New `RecoveredAmmoTests.LooseStackLoadsOnlyWhatFitsAndKeepsTheRest` (arrow and bolt), through the real inventory authority. It checks the 1×3 and 1×2 slots, 40 in a stack and the 41st starting a new stack. With 3 of 20 in the reserve, a stack of 40 loads 17 and keeps 23. A full reserve refuses, and replaying the accepted command loads nothing. Room for 5 loads 5. A smaller stack loads whole and is retired. Rounds are conserved at every step.
- New `OfflineAmmunitionTests.ShopSellsLooseRoundsOnlyAndLoadingAStackKeepsWhatDoesNotFit`: no bundle is for sale; purchases merge into one stack; loading keeps what does not fit; a full reserve refuses without changes; the result survives a reopen.
- `CarriedAmmoRuntimeTests.RealInventoryUseRefusesOversizedPack…` became `RealInventoryUseLoadsOnlyWhatFitsAndKeepsTheRestOfTheStack`. The old test bought a bundle, which is no longer sold. The new one proves the raid path with the combat authority: room for one loads exactly one, and then a full reserve refuses without a revision.
- `OfflineAmmunitionTests` and `CarriedAmmoRuntimeTests` buy loose bolts (the shop's stack of 10) instead of a bundle. `InventoryInitializationTests` gives the archer kit with its counts and checks the units.

Results: see "Second request: results" below.

## Second request: results

**Icons.** `Art/Models/Equipment/Icons/recovered_arrow.png` is now 256×768 (1×3) and `recovered_bolt.png` 256×512 (1×2); the `.meta` files are unchanged. Re-baked by `EmberdelveAmmunitionModels.BuildBatch` on `ci3` (log `Logs/review/ammunition-build-20261207b.log`).

| File (`Logs/review/ammunition-20261207/loose/`) | Shows |
|---|---|
| `icons-before-after.png` | arrow and bolt on inventory slots: committed (1×1), first pass (1×1, diagonal), now (1×3 and 1×2, upright) |
| `inventory-icons.png` | every ammunition icon on its slots |
| `icons.txt` | sizes and measurements |

**Mirror runs.**

| Run | Mirror | Result |
|---|---|---|
| `20261207-171903-095` | `ci3` | compile clean; `RecoveredAmmoTests` 5/5 |
| `20261207-171923-529` | `ci2` | EditMode `Emberdelve.Combat.Tests` 309 tests, 2 failures, neither in this slice: `EnemySwingDirectionTests` (Maul sweep) and `HandsRulesTests` (`bone_bow` one-handed; other agents changed `Weapon_BoneBow` and the patterns). Every ammunition and profile fixture passes: `OfflineAmmunitionTests` 17, `CarriedAmmoRuntimeTests` 5, `OfflineProfileTests` 17, `InventoryInitializationTests` 1, `QuickBeltMigrationTests` 3, `AmmoOwnershipRuntimeTests` 8, `AmmoOwnershipTests` 5, `CarriedAmmoKitStateTests` 6, `PhysicalQuickBeltTests` 6. Gates: LootPipeline 9942/0, InventoryAuthority 116/0, LoadoutD3c 247/0, ChestPartial 17/0, InventoryStackId 56/0. |

Failures in that run and what was done:

- `LootGoldenCapture` 53/2: the two drops that were bundles are now arrows, `supply-a index=1 recovered_arrow amount=12` and `hollow-a index=1 recovered_arrow amount=10`. Every other line (seeds, rarities, UIDs, affixes) is unchanged, so the goldens in `Editor/EmberdelveLootGoldenCaptureGate.cs` were updated for these two lines only.
- `ItemCatalog` 163/1, "builder output equals the tree the gate started on". This slice's three item assets differed from the builder's output only in Unity's serialization (the long description wrapped, the full field set in its order). They now hold the builder's output byte for byte. The same check also reports files other agents changed (`DungeonLayout_AshenHalls` yaw and offset, `Enemy_HollowBowman`/`_HollowServitor` cast and ranged fields, `Pattern_*`, `Class_Warrior`, `EmberdelveGameConfig`, the warden enemies); those are not this slice's.
- `ContainerSnapshot` 1029/23: the same 23 failures with the same messages as since 30 November (physical belt slot, newer-schema equipment); not this slice's.

After the fixes:

- Run `20261207-173022-912` (`ci2`): LootGoldenCapture 53/0, LootPipeline 9942/0. ItemCatalog still listed `Item_RecoveredArrow` and `Item_RecoveredBolt`. They were equal to the builder's output except for line endings: the checkout writes CRLF (`core.autocrlf=true`), and Unity rewrote them in LF because the builder marked them dirty on every build. `LooseAmmunition` in `Editor/EmberdelveAssetLibrary.cs` now marks the asset dirty only when the description, slot or stack actually changes.
- Run `20261207-173229-725` (`ci2`): `RecoveredAmmoTests` 5/5, LootGoldenCapture 53/0. ItemCatalog 163/1 still fails, but none of this slice's files is in its list any more: no item, class, loot or scene asset. What remains are other agents' files: `Class_Warrior`, `EmberdelveGameConfig`, the two wardens, `Pattern_*`, `Weapon_*`, and three files this slice also edits (`DungeonLayout_AshenHalls`, `Enemy_HollowBowman`, `Enemy_HollowServitor`). In those three, the builder only adds new fields from other agents' schema changes (`yaw`, `offset`, `cast*`, `ranged*`, `ringsAlarm` and similar). No arrow or bundle reference differs.
- Run `20261207-173014-091` (`DakaDaka_ci`): NetInventory 148 checks, 0 failures. The gate is still marked FAIL by the known NullReferenceException in URP's SSAO settings stripper during the player build, the same one recorded in CURRENT_WORK since 2 December; it does not come from this slice.

**Limits.**

- Not run in Play; the inventory screen with the tall slots was not seen in game. The icons were checked on slot mock-ups at the slot's aspect.
- A pickup on the floor shows one arrow, even for a stack of 8.
- (Superseded by the third request: the bundles are deleted.)
- The reserve per weapon stays (owner's choice): arrows in the bag are loaded into it, not drawn from the bag shot by shot. How the reference feeds the bow from the bag was not decoded.

## Third request: bundles deleted (7 Dec 2026)

Owner: "Связки удали, мы же договаривались что их не останется в проекте". The second pass had kept the two bundle items in the catalog for old saves; now they are gone from the project.

**Deleted.** `Data/Item_ArrowBundle.asset`, `Data/Item_BoltBundle.asset`, `Prefabs/Items/Loot/Loot_arrow_bundle.prefab`, `Loot_bolt_bundle.prefab`, `Art/Models/Equipment/Icons/arrow_bundle.png`, `bolt_bundle.png`, `Art/Models/Loot/arrow_bundle_Ammunition.asset`, `bolt_bundle_Ammunition.asset`, each with its `.meta`. Nothing else referenced them except the two catalogs.

| File | Change |
|---|---|
| `Data/EmberdelveItemCatalog.asset`, `Resources/Emberdelve/ItemVisualCatalog.asset` | the two bundle entries removed |
| `Editor/EmberdelveAssetLibrary.cs` | no bundle items; the builder no longer creates them |
| `Editor/EmberdelveAmmunitionModels.cs` | builds only the arrow and the bolt (ground model and upright icon) |
| `Runtime/Combat/AmmunitionGeometry.cs` | the tied-sheaf mesh (`BuildBundle`) and its two helpers removed |
| `Runtime/Items/LocalInventoryAuthority.cs`, `Runtime/Items/OfflineProfile.cs` | one rule for every arrow and bolt item: use loads as many units as the reserve has room for; the "open the whole pack" branch and its messages are gone; the shop stock and lot no longer test for one round per item |
| `Runtime/UI/RaidPreparationScreen.cs`, `Runtime/UI/ItemTooltip.cs` | the button is always "LOAD SELECTED"; no "Grants N ammo" line |
| `Runtime/Player/BowPresentation.cs` | the bow's reload handful (four arrows in the hand, not an item) is named `ReloadArrows` instead of `ArrowBundle` |
| `Scenes/Emberdelve_Crypts`, `_Level01`, `_ModularCrypts` | the two arrow pickups renamed `Loot_Arrow Bundle_1/6` → `Loot_Arrow_1/6`, the name the level builder gives them now |
| `Editor/EmberdelveInventoryAuthorityGate.cs` | the ammunition checks use arrows. The two-unit success fixture now leaves exactly one round of room in the reserve, so it still proves that one use consumes one exact unit and grants it; the remaining arrow is then quick-loaded |
| `Editor/EmberdelveContainerSnapshotGate.cs`, `Editor/EmberdelveInventoryUiChecks.cs`, `Editor/EmberdelveLoadoutD3cGate.cs`, `Tests/EditMode/Combat/QuickBeltMigrationTests.cs` | the bundle as sample item replaced by the arrow (stackable, usable, not storable on the belt) |

**Old saves.** Without the item, a profile that holds a bundle would no longer open (validation refuses an unknown item). The owner's `archer.json` holds one arrow bundle in the stash at (0, 0). `OfflineProfile` now keeps a table of removed items, the only place where the two old IDs remain (`arrow_bundle` → 8 `recovered_arrow`, `bolt_bundle` → 8 `recovered_bolt`). When a profile opens, each bundle in the stash or the bag becomes eight loose rounds in the same container. Rounds that do not fit go to the stored reserve of the matching weapon. The result is saved at once, and the previous file stays as `.bak`.

New tests in `OfflineAmmunitionTests`:

- `BundlesInAnOldSaveOpenAsLooseRoundsWithoutLossAndAreSavedOnce`: two arrow bundles in the stash become 16 arrows, and a bolt bundle in the bag becomes 8 bolts. Nothing else moves. The file is rewritten without bundles, the `.bak` keeps them, and a second open changes nothing.
- `BundleRoundsThatDoNotFitTheBagGoToTheStoredReserveWithoutLoss`: 960 bolts from 120 bundles. The bag is filled first in stacks of at most 40; the rest goes to the crossbow's stored reserve; every round is kept.

**Runs after the deletion.**

- `20261207-175904-405` (`ci3`): EditMode `Emberdelve.Tests.NetInventory` 108/0, including `RecoveredAmmoTests`. The run is marked FAIL only because `-Set none` is not a gate name.
- `20261207-175904-402` (`ci2`): gates InventoryAuthority 116/0, LoadoutD3c 247/0, LootGoldenCapture 53/0, LootPipeline 9942/0, ChestPartial 17/0, InventoryStackId 56/0.
  - ContainerSnapshot: 1029/23, the same 23 messages as before the deletion.
  - ItemCatalog: 159/1, only other agents' files (the catalog itself matches the builder).
  - EditMode `Emberdelve.Combat.Tests`: 311 tests, 4 failures. Two are old (Maul sweep, `bone_bow`). The other two were caused by this change: `CorpseLootManifestTests` and `StackSplitTests(1,10,0)` both took the first matching item of the catalog, which used to be the bundle. Their fixtures now state what they need: a stack limit of at least 3, and not storable on the belt. Rerun `20261207-180752-971`: 311 tests, 2 failures, only the two old ones.
- `20261207-175946-165` (`DakaDaka_ci`): NetInventory 148/4. The four failures are in the floor-loot proof. After the server staged client B behind cover (LOS check verified), B's server body fell below the floor (`air ... ymax=-0.243`), so B's pickup was accepted instead of refused, and the contest, replay and dead-player steps that follow failed in a cascade. The item is a sword (gear), not ammunition; the build log says inputs changed during the build (other agents were editing). Rerun `20261207-222112-533` (`DakaDaka_ci`): NetInventory 148/4 again, the same four floor-loot checks. Evidence (`DakaDaka_ci/Builds/net-inventory/<stamp>/floor-loot-proof/logs/server.log`): the raid seed is random each run (`raidSeedSource=entropy`); run 180035 used the same fixture spot as the passing 173051 run and still failed, so the layout is not the cause. In every failing run the server logs `stage=blocked ... verified=True`, but B's server body does not stay at the staged point (222236: staged origin z=73.02, body at z=71.23, y=-0.55), so its request is in sight and is accepted. In the passing run B stayed at the staged point and was refused. Nothing in this slice touches movement, teleport or line of sight, no loot table references a deleted bundle guid, and the item is a sword. The only runtime change in this path since the passing run is another agent's uncommitted first-person body work (`PlayerAvatar.cs` now binds `BodyFirstPersonView` to the locally controlled body; `BodyFirstPersonView.cs` is new). Inference, not proven: that change alters how the client reconciles a server teleport. Left to its owner; not fixed here.
- Not run: the inventory UI smoke flow (`RunInventoryUiFlow`, changed fixture item), Play.

## Next

Owner review. Then commit the files listed above, the four new mesh assets and the `.meta` files, and the deletions of the sixteen old meshes.
