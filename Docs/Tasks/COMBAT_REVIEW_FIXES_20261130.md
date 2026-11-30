# Combat review fixes and additions - 30 Nov 2026

User request (30 Nov): fix what the combat review found (except the guard break, which stays off by design), split and commit all uncommitted work, clean up dead code, then add the missing mechanics the review listed, committing as it goes.

## Uncommitted work, committed in blocks

Snapshot taken at about 03:50. Eleven commits by meaning: rapier chain (db42c3c63), Oathbroken Knight and enemy attack variants with the two-strike swing (1894e3d82), reaction feedback (159adbc83), dungeon relief and furnishing (c8cfc8bb0), crypt mini-map and demo scenes (e21e017e4), Ashen Warden visual (3095d0dd9) and its maul swings (4344f6858), character art studies (a6fc98c75), Blender pipeline and agent skills (d3e597ade), Coplay MCP package (f6fb327d2). Mixed files were split by hunk.

Not committed on purpose:
- material and line-ending drift: `Art/Materials/*.mat`, `Art/ThirdParty/*`, Oasis `Cliff_Ramp`, three ProjectSettings files with only line-ending changes (project rule);
- about 530 MB of Blender sources (`*.blend`), review videos (`*.mp4`) and PNG-frame archives (`*.zip`), and the third-party `SkeletonWarrior_Unity.zip`: no Git LFS is set up and none of these were ever tracked; they wait for an owner decision;
- files other sessions changed after the snapshot (the knight and the crypt mini-map were still being edited).

## Cleanup

- `WeaponData.riposteWithOffhandShield` and the dead argument of `RiposteRules.KitCanRiposte` removed (5822c3414).
- The rejected, unreferenced Meshy player armor (429 MB under `Art/Models/AI/Meshy/PlayerArmor` and `SourceArt/AI/Meshy/PlayerArmor`) and a Blender backup moved to `D:/DakaDaka-archive/20261130-rejected-meshy-armor`; `*.blend1` ignored.
- A 2 GB temporary pack left in `.git/objects/pack` by an aborted operation on 16 Nov moved to `D:/DakaDaka-archive/20261130-git-tmp-pack`; `git fsck --connectivity-only` clean.
- Kept on purpose: the arc-less `SubmitAttack` melee path (no runtime caller, but ten gate damage-formula probes use it) and the `AllowLegacyPatternSelection` test seam; removing them means rewriting those probes.

## Fixes

- Pierce damage (bows, crossbow, rapier, skeleton arrows) ignored armor; armor now mitigates Physical and Pierce (8adb3075f).
- Two-strike target budget is per strike; `TryGetGuardReduction` uses the authority's tuning; stale FinishSwing comment; the skills' no-op charge factor; EnemySweep expects the Warden's two maul patterns (8ebb108b7).

## Additions

| Commit | What | Reference basis |
|---|---|---|
| 3073618de | Reactions on other bodies (1.25x), on bow and crossbow guards, local sound; protocol 51 | montage timing; poses ours |
| 2780910b1 | Shown hit-stop (x0.08 for 0.22 s, catches up by the swing end); view kick on reactions | reference hit-stop; presentation only |
| 005494d8f | Ranged move multipliers as data: draw x0.65, reload x0.5; bow release recovery 0.97 s | port report values |
| 18feb8fc2 | Shielded monsters block (Ashen Warden, 100 degree front, between its attacks); heavy blows stagger monsters 0.6 s with 2.5 s immunity | our design (native code) |
| 46566f3b4 | Armor curve PDR(rating) with 95 % cap and penetration; item ratings back on the reference scale | decoded caps; wiki curve shape (see ARMOR_RULES) |
| 7af4ec7dd | Bleed and Burn damage over time; servitor claw bleeds 5/3 s, cinder club burns 9/3 s | decoded status values |

Decoded sources used: `Item/Weapon/ArmingSword/Animations/AM_ArmingSword_Deflected`, `AM_ArmingSword_Block_*`, `Data/Generated/V2/Constant/Constant/Id_Constant_Attribute_Max/MinPhysicalDamageReduction`, `Data/Generated/V2/ActorStatus/StatusEffect/Id_ActorStatusEffect_{PantherAttackHitBleed,Rupture_Bleeding,FireArrow_Burning,Halberd_Burn,TorchAttackHitSlow}` under `D:/DarkAndDarker-decoded/pakchunk500-Windows/DungeonCrawler/Content/DungeonCrawler/`. Not decodable: bone tracks of the reaction montages, CurveTable rows (the armor curve), the burn and bleed tick period, monster guard and stagger rules.

Correction to the review: the bow already slowed its wielder while drawing (a fixed x0.55); only the reload slowdown and the release recovery were missing.

## Evidence

Working Editor (clean_handoff): 0 compile errors after each slice. EditMode: CombatReaction 9/9, AvatarCombatWire 20/20, HitStopTime 2/2, RangedMoveMultiplier 2/2, EnemyGuardAndStagger 3/3, ArmorCurve 2/2, DamageOverTime 3/3, RiposteRules 27/27, RiposteData 16/16, SwordFamily 8/8, GuardTimingRules 5/5, NetLaunchArgs 27/27, HandsRules 5/6 (the failing case is the known bone_bow hand-use baseline).

Mirror: run `Logs/runs/20261130-040528-749` passed ProjectileBlock 210/0, CombatHud 140/0, Riposte 147/0 on the reaction slice; the batch editor was then closed from outside by another session's script during CombatFlow. A second run (CombatFlow, SweptMelee, EnemySweep, ArmorAffix, CombatAuthority, Hands, Visual, NetCombat) is queued and waits for another session's open mirror Editor to close. Nothing was reviewed in play or in motion.

Full mirror run `Logs/runs/20261130-052027-941` (all 71 gates and EditMode, 05:20-06:08): 58 gates passed. Failures by cause:
- this session's rules, expectations fixed in e0ddd3544: CloakSlot and SweptMelee (old armor formula), DrawSpeed (bow release recovery), smoke off-axis windup (bleed ticks counted as strikes);
- stale since earlier data changes, fixed in 8b2a1be12: KitState (bow reload 2.5 s), LoadoutD3c (armor move penalties), MultiPlayer (recorded Foley clip names), EnemyAttackVariantTests (Warden has two maul attacks); smoke riposte fixture (random monster attack) in e0ddd3544;
- unchanged baseline, same counts as on 21-26 Nov: RarityLadder 7, Slots 3, ContainerSnapshot 23, AttributeSkill 12, smoke HUD passives and skill cooldown, HandsRules bone_bow;
- other sessions' enemy art, left to them: EnemySweep maul direction and overhead end, EditMode maul sweep direction, Quaternius variant strides, Cinder Warden variant, Warrior facing and hammer, `cinder_club` without a model (also RetroVisual), Swing_Spin 0.002 short.
Rerun `Logs/runs/20261130-062250-930`: CloakSlot 5348/0, SweptMelee 1201/0, DrawSpeed 253/0, KitState 68/0, LoadoutD3c 247/0, MultiPlayer 149/0; EditMode 12 failures, all in the baseline or enemy-art lists above.
Combat smoke `Logs/runs/20261130-064833-499` after 15d0278ce (a pinned monster attack stayed random at close range): 251/3, the off-axis windup passes. Still failing: the HUD passive names and skill-slot cooldown text (baseline since 24 Nov), and, until the next commit, the riposte fixture. Its cause: since 162735fad a raised guard intercepts only after the 0.15 s guard-ready delay, and the fixture searched three frames after raising it, so it saw no guard blade at any pitch. With the wait, combat smoke `Logs/runs/20261130-095003-805` runs the riposte path end to end (265 checks); only the HUD passive names and the skill-slot cooldown text fail.

## Open

- Mirror gates above, then CloakSlot, InventoryUi, ProjectileSim, NetSkill for the armor change, and an in-game look at reactions, hit-stop, the Warden's block and stagger.
- The Warden has no shield-raise animation; no HUD icon for bleed or burn.
- Not implemented for lack of a source: projectile damage reduction, magic resistance, true damage, arrow drag. New weapon families (dagger, spear, axe, mace) need models and swing data: a separate task.
