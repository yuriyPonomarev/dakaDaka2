# DakaDaka: floor-loot network verification

## Scope and finding

Active slice: restore the development-only NetInventory floor-loot fixture. A blocked request must leave the exact item on the floor, then an unobstructed contest must transfer its UID to exactly one bag. Replay and dead-player rejection must still hold. No changes to the production pickup/authority rules, scenes, or player movement.

Historical evidence: `DakaDaka_ci/Builds/net-inventory/20261208-205822/floor-loot-proof/logs/server.log`. Map seed `-1134362362`, layout hash `E81D38B5`, full raid seed `0x6034F79FDC57F699`. The stage first verified LOS rejection for UID `b84658e0c71849c99cd8a860f5c3bb4d` with origin and item at Y=0.450 m. `PlayerRig.InteractionOrigin` is one metre above the transform; the staged transform was Y=-0.550 m. The later request was accepted before the wall was removed. The next movement sample records root position (64.749, -0.550, 53.970), about 1.20 m horizontally from staging (64.650, -0.550, 55.167), consistent with the controller being displaced by collision. On that run this invalidated the subsequent contest, replay and dead-player checks. This evidence concerns the development scenario; it does not demonstrate a regular raid pickup through a stable wall.

## Change and reference

- `Assets/Emberdelve/Net/NetServer.cs`: the fixture validates floor support under both actors in addition to capsule clearance. The occlusion stage restores B to the previously checked position and places a thin test wall on the ray outside the player's capsule. Only the development fixture uses this geometry.
- `Assets/Emberdelve/Editor/EmberdelveNetInventoryGate.cs`: ties staging and rejection to the actual fixture actor, event and pickup; checks that the other actor is denied the exact contested pickup and that the UID exists in only the winning bag. If the blocked stage does not hold, it does not report later checks against the contaminated sequence.
- Local reference examined: `C:/Users/yrapa/Downloads/DarkAndDarker-extracted/pakchunk1700-Windows/DungeonCrawler/Content/DungeonCrawler/UI/Widgets/Game/Common/WB_InteractionCircleGauge.uheader`. The decoded symbol names identify a presentation progress gauge (Percent, SetPercent, RoundProgressBar); they do not establish authoritative LOS or collision behavior. No design or gameplay rule is adapted in this test-only slice.

## Verification

Planner conservatively selected 11 network gates plus EditMode because the fixture lives in NetServer. Only development fixture code and the NetInventory assertions changed; run NetInventory and the focused Emberdelve.Tests.NetInventory fixture. Check the original projected map seed and a different control layout. Require actual server and two client results; EditMode alone does not close the slice.

Fixed regression layout (same seed and layout hash; different full raid seed): run `Logs/runs/20261211-001142-960`. EditMode 110/110; NetInventory 149/149. The server log in `DakaDaka_ci/Builds/net-inventory/20261211-001405/floor-loot-proof/logs/server.log` confirms rejection on the blocked ray, one accepted exact UID after removing the wall, the other claimant rejected, and replay and dead-player rejection. Late join agreed with the two-client floor state. Control layout: run `Logs/runs/20261211-001716-691`, map seed `11` / hash `285686EB`, NetInventory 149/149. The server and clients agreed on the same rejection and exact transfer sequence on this different layout. These are development builds and automated sessions, not full hands-on raid acceptance.

Unmodified baseline on another layout: run `Logs/runs/20261211-000557-795`, NetInventory 148/148, no failed checks; map seed `1903901692`, hash `29E626B1`. The old fixture can pass on a different geometry, so this is not evidence that the regression layout is fixed.
