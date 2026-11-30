# Combat review fixes and additions - 30 Nov 2026

User request (30 Nov): fix what the combat review found (except the guard break, which stays off by design), split and commit all uncommitted work, clean up dead code, then add the missing mechanics the review listed, committing as it goes.

## Uncommitted work, committed in blocks

Snapshot taken at about 03:50. Eleven commits by meaning: rapier chain (58906bde5), Oathbroken Knight and enemy attack variants with the two-strike swing (4a7f44657), reaction feedback (391b051b5), dungeon relief and furnishing (862db9c06), crypt mini-map and demo scenes (33ef3aff0), Ashen Warden visual (8e522f8a6) and its maul swings (d8e7e95a9), character art studies (8b23b6d6f), Blender pipeline and agent skills (1ee2dd752), Coplay MCP package (fffec7e01). Mixed files were split by hunk.

Not committed on purpose:
- material and line-ending drift: `Art/Materials/*.mat`, `Art/ThirdParty/*`, Oasis `Cliff_Ramp`, three ProjectSettings files with only line-ending changes (project rule);
- about 530 MB of Blender sources (`*.blend`), review videos (`*.mp4`) and PNG-frame archives (`*.zip`), and the third-party `SkeletonWarrior_Unity.zip`: no Git LFS is set up and none of these were ever tracked; they wait for an owner decision;
- files other sessions changed after the snapshot (the knight and the crypt mini-map were still being edited).

## Cleanup

- `WeaponData.riposteWithOffhandShield` and the dead argument of `RiposteRules.KitCanRiposte` removed (e49949c7c).
- The rejected, unreferenced Meshy player armor (429 MB under `Art/Models/AI/Meshy/PlayerArmor` and `SourceArt/AI/Meshy/PlayerArmor`) and a Blender backup moved to `D:/DakaDaka-archive/20261130-rejected-meshy-armor`; `*.blend1` ignored.
- A 2 GB temporary pack left in `.git/objects/pack` by an aborted operation on 16 Nov moved to `D:/DakaDaka-archive/20261130-git-tmp-pack`; `git fsck --connectivity-only` clean.
- Kept on purpose: the arc-less `SubmitAttack` melee path (no runtime caller, but ten gate damage-formula probes use it) and the `AllowLegacyPatternSelection` test seam; removing them means rewriting those probes.

## Fixes

- Pierce damage (bows, crossbow, rapier, skeleton arrows) ignored armor; armor now mitigates Physical and Pierce (a514fd28f).
- Two-strike target budget is per strike; `TryGetGuardReduction` uses the authority's tuning; stale FinishSwing comment; the skills' no-op charge factor; EnemySweep expects the Warden's two maul patterns (4d6ac2cfc).

## Additions

| Commit | What | Reference basis |
|---|---|---|
| a87bd8aae | Reactions on other bodies (1.25x), on bow and crossbow guards, local sound; protocol 51 | montage timing; poses ours |
| 5488b9aeb | Shown hit-stop (x0.08 for 0.22 s, catches up by the swing end); view kick on reactions | reference hit-stop; presentation only |
| e5a458412 | Ranged move multipliers as data: draw x0.65, reload x0.5; bow release recovery 0.97 s | port report values |
| 1284fcdcc | Shielded monsters block (Ashen Warden, 100 degree front, between its attacks); heavy blows stagger monsters 0.6 s with 2.5 s immunity | our design (native code) |
| 805e3d74a | Armor curve PDR(rating) with 95 % cap and penetration; item ratings back on the reference scale | decoded caps; wiki curve shape (see ARMOR_RULES) |
| 533131a0f | Bleed and Burn damage over time; servitor claw bleeds 5/3 s, cinder club burns 9/3 s | decoded status values |

Decoded sources used: `Item/Weapon/ArmingSword/Animations/AM_ArmingSword_Deflected`, `AM_ArmingSword_Block_*`, `Data/Generated/V2/Constant/Constant/Id_Constant_Attribute_Max/MinPhysicalDamageReduction`, `Data/Generated/V2/ActorStatus/StatusEffect/Id_ActorStatusEffect_{PantherAttackHitBleed,Rupture_Bleeding,FireArrow_Burning,Halberd_Burn,TorchAttackHitSlow}` under `D:/DarkAndDarker-decoded/pakchunk500-Windows/DungeonCrawler/Content/DungeonCrawler/`. Not decodable: bone tracks of the reaction montages, CurveTable rows (the armor curve), the burn and bleed tick period, monster guard and stagger rules.

Correction to the review: the bow already slowed its wielder while drawing (a fixed x0.55); only the reload slowdown and the release recovery were missing.

## Evidence

Working Editor (clean_handoff): 0 compile errors after each slice. EditMode: CombatReaction 9/9, AvatarCombatWire 20/20, HitStopTime 2/2, RangedMoveMultiplier 2/2, EnemyGuardAndStagger 3/3, ArmorCurve 2/2, DamageOverTime 3/3, RiposteRules 27/27, RiposteData 16/16, SwordFamily 8/8, GuardTimingRules 5/5, NetLaunchArgs 27/27, HandsRules 5/6 (the failing case is the known bone_bow hand-use baseline).

Mirror: run `Logs/runs/20261130-040528-749` passed ProjectileBlock 210/0, CombatHud 140/0, Riposte 147/0 on the reaction slice; the batch editor was then closed from outside by another session's script during CombatFlow. A second run (CombatFlow, SweptMelee, EnemySweep, ArmorAffix, CombatAuthority, Hands, Visual, NetCombat) is queued and waits for another session's open mirror Editor to close. Nothing was reviewed in play or in motion.

Full mirror run `Logs/runs/20261130-052027-941` (all 71 gates and EditMode, 05:20-06:08): 58 gates passed. Failures by cause:
- this session's rules, expectations fixed in 36a46c3ca: CloakSlot and SweptMelee (old armor formula), DrawSpeed (bow release recovery), smoke off-axis windup (bleed ticks counted as strikes);
- stale since earlier data changes, fixed in de292ab12: KitState (bow reload 2.5 s), LoadoutD3c (armor move penalties), MultiPlayer (recorded Foley clip names), EnemyAttackVariantTests (Warden has two maul attacks); smoke riposte fixture (random monster attack) in 36a46c3ca;
- unchanged baseline, same counts as on 21-26 Nov: RarityLadder 7, Slots 3, ContainerSnapshot 23, AttributeSkill 12, smoke HUD passives and skill cooldown, HandsRules bone_bow;
- other sessions' enemy art, left to them: EnemySweep maul direction and overhead end, EditMode maul sweep direction, Quaternius variant strides, Cinder Warden variant, Warrior facing and hammer, `cinder_club` without a model (also RetroVisual), Swing_Spin 0.002 short.
Rerun `Logs/runs/20261130-062250-930`: CloakSlot 5348/0, SweptMelee 1201/0, DrawSpeed 253/0, KitState 68/0, LoadoutD3c 247/0, MultiPlayer 149/0; EditMode 12 failures, all in the baseline or enemy-art lists above.
Combat smoke `Logs/runs/20261130-064833-499` after f98d4dd07 (a pinned monster attack stayed random at close range): 251/3, the off-axis windup passes. Still failing: the HUD passive names and skill-slot cooldown text (baseline since 24 Nov), and, until the next commit, the riposte fixture. Its cause: since 162735fad a raised guard intercepts only after the 0.15 s guard-ready delay, and the fixture searched three frames after raising it, so it saw no guard blade at any pitch. With the wait, combat smoke `Logs/runs/20261130-095003-805` runs the riposte path end to end (265 checks); only the HUD passive names and the skill-slot cooldown text fail.

## Open

- Mirror gates above, then CloakSlot, InventoryUi, ProjectileSim, NetSkill for the armor change, and an in-game look at reactions, hit-stop, the Warden's block and stagger.
- The Warden has no shield-raise animation; no HUD icon for bleed or burn.
- Not implemented for lack of a source: projectile damage reduction, magic resistance, true damage, arrow drag. New weapon families (dagger, spear, axe, mace) need models and swing data: a separate task.

## Second review: remaining bugs and reference mismatches (30 Nov, evening)

| Commit | Change | Source |
|---|---|---|
| 096f68ee2 | Weapon hit slows: arming sword x0.9/1 s, two-handed x0.82/1 s, recurve bow x0.85/0.7 s, crossbow x0.75/1 s | `ActorStatus/StatusEffect/Id_ActorStatusEffect_*AttackHitSlow` (`MoveSpeedMod` per mille; the maul's -250/1500 ms is the x0.75/1.5 s it had). Short sword: no reference file, unchanged |
| ac83800df | Combo input queue 0.2 s (was 0.5); head multiplier cap 2.0 (was 1.8) | constants (combo input queue, `MaxHeadshotDamageMod`) |
| 5509893cc | Linen bandage: 4 s, heals 15 (was 5 s, 25) | `Item/ItemEffect/Id_ItemEffect_BandageConsumeHealInstantToTarget_1001` (heal 15) |
| c7a704dca | Guard slowdown belongs to the held item: one-handed x0.75, bows/crossbow/two-handed x0.70, heater shield x0.65 | port report guard section, `HeaterShieldGuard` |
| 879d3d516 | Crouch = walk x0.65; backpedal x0.6; landing x0.65 for 0.1 s after > 0.4 s airborne; walk cap 4.3 x 500/300; protocol 53 | `MovementModifier/*` (Crouch, BackwardMove, Landed), Landing* constants, `CharacterMaxMoveSpeed`. Diagonal backpedal weighting is our choice |
| 9dfe79e0c | Monster impact endurance: lighter hits drain a pool of 5/3 the stagger resist; empty pool staggers | `Monster/MonsterEffect/*` (`ImpactResistance` 3, `MaxImpactEndurance` 5). Recovery after 2 s is ours |
| 0fcc55017 | Monster windup waits for the authority's lock (cooldown, deflected, block reaction, stagger); refused strike retried after 0.25 s; steps in when just outside reach; unreachable target routes to the nearest reachable cell, failed searches at most once a second | bug fixes (A2, A3, A4) |
| 58d5cd224 | Dash check allows a drop off a ledge (up to terminal velocity x time); rollback stands on the floor under the accepted point | bug fix |

Checked and not changed:
- A11 (an arrow losing damage when its shooter dies) does not happen: damage and bonuses are captured at launch, and a dead entity stays in the combat registry while its body exists. Only a player removed from the run (extraction, disconnect) takes its arrows in flight with it.
- The dash report compares the server's own simulated position: in networked play the server steps the movement, so the check is a safety net, not a cheat guard. Left as is.
- The bandage's reference move modifier while applying (x0.5, no jump) differs from ours (fast movement cancels); left for the section C decisions with potions.

Evidence: working Editor 0 compile errors after each block. EditMode: MovementModifierRules 2/2, MoveAckDashWire 3/3, PredictionState 4/4, PredictionReconciler 10/10, NetLaunchArgs 27/27, AttributeRules 14/14, PiecewiseLinearCurve 39/39, EnemyGuardAndStagger 5/5, EnemyMeleeBrain 3/3, HeightNavigation 10/10, EnemyArcher 13/13, EnemyDormancy 8/8, DungeonDoorInteractable 22/22, ExpandedRoomTraversal 18/18. Mirror gates for this batch have not run yet (another session holds the mirror Editor).

## Section C decisions (owner, 30 Nov)

| Question | Decision | Commit |
|---|---|---|
| Free sprint (the reference has none) | Keep free sprint: a deliberate difference | none |
| Interaction durations (reference door 3 s, chests 4-6 s, extraction 10 s) | Doors stay instant. Chests open almost at once (ember 0.4 s, sealed 0.6 s). Instead, a loot window's items are found one at a time, as in extraction shooters: each player's search runs on the server, each item takes 0.35-1.5 s by rarity, and an item not found yet cannot be taken. A found item pops in with a rarity flash and a rarity cue | 14b948a1a, 55cbf949e, 6490286f3 |
| Potions interrupted by movement or attacks | No: drinking cannot be interrupted (the code was right, the parity table was fixed) | ac6edf7ae |
| Friendly fire | On: party mates hurt each other with blows and projectiles. Battle Cry still picks only enemies | ccddbd5c9 |

Verification runs set `EMBER_LOOT_SEARCH=off`, so the container gates still empty a container at once; `LootSearchTests` (6/6) cover the search rule, the per-player clocks and the snapshot. The loot window's reveal, animation and sounds have not been seen or heard in play yet. Extraction keeps 3 s (not part of the decision).
