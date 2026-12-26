# Loot outline · 26 December 2026

Scope: local F prompt, pickup / chest / body presentation, URP silhouette. No change to interaction targeting, item transfers, timing or networking. A loose arrow should be legible against stone. Only the available F loot target should be outlined, including when a hold is required. Losing focus, losing permission or opening UI should clear the effect.

Local reference inspected before implementation under `C:/Users/yrapa/Downloads/DarkAndDarker-extracted/pakchunk500-Windows_0_P/DungeonCrawler/Content/DungeonCrawler/Data/Generated/V2/Props/PropsInteract/`:
- `Id_PropsInteract_ChestSmallOpen.uheader` contains the primary interaction trigger, Close and MagicLock tags.
- `Id_PropsInteract_ChestLoot.uheader` contains the same primary trigger and a Lootable state tag.
These cooked name tables distinguish opening from looting. They establish neither runtime checks nor outline appearance. Use DakaDaka's own active prompt and CanInteract for both actions. A warm, depth-tested edge with a minimum screen thickness is an original presentation choice.

## Implementation

- `Interactor` shares the current prompt's permission result with the local aim camera. A disabled gameplay map or captured quick wheel suppresses the effect. Only `LootPickup`, `ChestInteractable` and `CorpseWorldInteractable` expose a visual root.
- `ChestVisualSet` links the separately placed model, including its lid. `EnemyAgent` passes the dying actor through the drop host to offline presentation. Offline bots supply their rig. The network server ignores the optional visual reference and replicas use their existing visible world marker. No transform is serialized to the wire.
- `LootOutlinePass` draws a temporary RG mask with the camera depth attachment, only for the selected target. A narrow, screen-space gold rim expands from visible pixels. The second channel excludes the whole silhouette, including areas occupied by the player's bow. A renderer list is reused while the model stays the same.

## Verification

The checkpoint `Logs/harness/before-loot-outline-2612.json` selected all 71 gates due to shared runtime inputs. Other concurrent work includes bot changes. Restricted verification to interaction, loot and camera behavior because this changes only presentation and propagation of a local visual reference. No reward, equipment, ownership, combat, world generation or protocol change.

- `Logs/runs/20261226-055052-074` compiled the runtime. InteractorPortalTargetTests passed 4/4.
- `Logs/runs/20261226-055135-275` passed CorpseContainerWireTests 11/11, ChestInstance 21/21, ChestPartial 17/17 and LootPipeline 9942/9942.
- Review mirror `20261226-055403-645` showed that a mask restricted to visible pixels also traced the bow where it obscured a chest. [Initial stills](../Logs/acceptance/loot-outline-2612/loot.png). The render pass and shader were then revised to exclude occluded interiors. Interaction and drop code remained unchanged.
- `Logs/runs/20261226-055927-189` compiled the revised pass and passed RecoveredAmmoTests 5/5. Verified the 15 implementation files against the synchronized review mirror by hash.
- Final review `20261226-060054-590` in hidden, silent Unity 6000.2.5f1, Direct3D 11. Isolated Solo archer, seed 26122026, map 5E2EBCA4, MainCamera offscreen 1600 × 900 (batch viewport 640 × 480). The review process exited successfully and released its lease. [Recording](../Logs/acceptance/loot-outline-2612-final/Loot.mp4) · [four targets](../Logs/acceptance/loot-outline-2612-final/loot.png) · [target log](../Logs/acceptance/loot-outline-2612-final/targets.tsv) · [measurements](../Logs/acceptance/loot-outline-2612-final/measurements.csv).
- The scratch review used the normal lobby and then staged the five targets in front of the player. It invoked ProjectileRecovery.TrySpawn, SpawnLoot, ChestSpawner.CreateChest and a lethal hit on a raid enemy. It called the two pickups' instant action directly. No simulated keyboard press, chest transfer, bot or live network client visual review. The video is five camera sweeps with cuts, 244 frames at 24 fps. Each target used the normal Interactor selection and permission check. The prompt was logged separately from the rendered camera.
- Compared pairs from the same frame with and without quick-wheel input capture. Pixels with a channel delta above 24 were 1245 for the arrow, 266 for the coins, 5100 for the available hold chest, 0 for the sealed chest and 11266 for the dead Ember Keeper. The pickups were spent and cleared. The line stops at the bow and no longer traces it across the chest. The control image for the sealed chest stayed unchanged.
- Uncommitted in a mixed checkout. Next review the effect in regular play, including the network client's existing corpse marker. Owner acceptance remains open.
