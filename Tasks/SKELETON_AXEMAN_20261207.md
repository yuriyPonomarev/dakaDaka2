# Skeleton axeman: state on 8 December 2026 (accepted by the owner, committed)

The owner asked for a skeleton axeman mob that uses the reference game's animation timing. The only new model is a great axe in our style.

## Sources

- **Timing card:** `D:/DarkAndDarker-study/AnimInventory/cards/SkeletonAxeman.md`. These are decoded values:

  | Montage | Length (s) | Hit window (s) | Transition (s) |
  |---|---|---|---|
  | AM_SkeletonAxeman_Attack1_Edited | 2.867 | 1.071..1.134 | 1.352 |
  | Attack2_Edited | 2.033 | 0.801..1.044 | none |
  | Attack3_Edited | 2.316 | 1.022..1.338 | none |

- **Stats, decoded:** Health 70, weapon damage 24, damage ratios 1.5 / 1.7 / 1.7, MoveSpeedBase 100 (the same as the footman's).
- **Key poses:** measured from the reference psk/psa exports on D:. Nothing is imported or retargeted.

## Done

- **Great axe:** modelled in our style.
  - Script: `Tools/Art/SkeletonAxeman/axe.py`.
  - Model: `SourceArt/Original/SkeletonAxeman/GreatAxe.blend`.
  - Sheet: `Docs/Art/References/SkeletonAxeman/GreatAxe-Sheet.png`.
- **Body:** the bare v4 roster skeleton, built by `Tools/Art/SkeletonAxeman/build.py`.
- **Clips:** `Tools/Art/SkeletonAxeman/animate.py` authors Idle, Walk, Cleave, Sweep, RisingSweep, Hit and Death on the montage clock.
  - The final run has 0 axe-in-body frames and 0 floor frames in every clip.
  - motion_qa `--ref` reports 0 findings.
  - Per-frame jumps are close to the reference. In Death, the hand peaks at 18.1 cm against 12.9, and the head at 21.6 cm against 21.6.
  - QA output is in `Logs/acceptance/skeleton-axeman-animation/`.
  - The sheets are `Docs/Art/References/SkeletonAxeman/Attacks-Sheet.png` and `Locomotion-Hit-Death-Sheet.png`. They are clay renders.
- **Death pop fixed** (it was a 32 cm hand jump at 1.10–1.17 s):
  - Once the reference axe comes to rest (from 0.933 s), the axe holds one constant shift.
  - The contact loop keeps its best round.
  - The loose skull is placed each frame from the reference head direction.
- **Shared tool fix:** `Tools/Art/SkeletonMotion/bake_game.py` now clears a view layer's `material_override`. Before the fix, the clay override of a review file baked a black atlas.
- **Game export:** `SourceArt/Original/SkeletonAxeman/SkeletonAxeman-Game.{blend,fbx,glb}` with an atlas.
- **Unity integration:**
  - Builder: `Assets/Emberdelve/Editor/EmberdelveSkeletonAxeman.cs`, menu Emberdelve/Visual/Build Skeleton Axeman. It produces the import, a URP Lit material, the controller and the prefab `Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_SkeletonAxeman.prefab`.
  - Data:
    - `Enemy_SkeletonAxeman`: HP 70, telegraph 0.5 s, attack range 2.0, the servitor's speeds.
    - `Weapon_SkeletonGreatAxe`: 24 damage.
    - `Pattern_Axeman{Cleave,Sweep,RisingSweep}`: multipliers 1.5, 1.7 and 1.7, with travel from `SkeletonAxeman-travel.json`.
  - Timeline: `Assets/Emberdelve/Runtime/AI/SkeletonAxemanTimeline.cs` is the single source of clip windows for the builder and for network clients.
  - Network: visual kind 10 and wire version 10. Its own attack states play on clients (`NetEnemyViews.IsAxemanVisual`).
  - Mini-map: an axeman spawns in some ordinary rooms (`MiniMapAssembler`).
  - `skeleton_great_axe` is listed as enemy-only in `EmberdelveWeaponModels.Unmapped`.

## Our choices and divergences

These are inference or our own choices, not decoded values:

- **Recovery end.** Sweep and RisingSweep have no transition mark. Their recovery ends 0.218 s after the blow, the same gap as Attack1's.
- **Telegraph and lead.** The telegraph is 0.5 s and the lead is 0.14 s.
- **Impact.** Impact is 12, kept from the claw. The reference ExecImpactPower is 5, on a different scale.
- **Hit shapes (8 Dec).** Each hit shape is the path of our own axe in our clip over its blow window, measured by the builder (`EmberdelveSkeletonAxeman.AxePath`). It is not the reference's hitbox, which is not decoded.
  - The model is sampled at 9 keys from the blow's start to its end, in the enemy's aim frame: the eye is 1.2 m above the root and +Z is the facing.
  - The base is the grip (the `Axe` bone). The blade points to the middle of the cutting edge, which is found on the mesh.
  - The blade is 0.913 m long; the sweep radius is 0.202 m, half the edge's 0.403 m height.
  - The weapon reach (1.775 m) makes the effective reach 1.935 m, the farthest edge point plus the radius.
  - Cleave: overhead, pitch −84° to +30°, yaw within 1–8°, the edge reaching 1.55 m ahead.
  - Sweep: left to right, yaw −117° to +108°, about level with the eye.
  - Rising sweep: left to right, yaw −179° to +115°, from behind the body.
  - The sweeps start beside or behind the body, as the clips do, so their telegraph wedges are wide (225° and 294°).
  - A blade within 25° of vertical takes the yaw of its neighbours, so the cleave's top keeps one plane.
- **Way back to ready (8 Dec).** After the recovery the axeman's attack clip plays on at clip speed to its end. The controller's exit transition then blends into Idle (0.2 s). On the server this is in `EnemyVisualDriver`; network clients do the same in `NetEnemyViews`.
  - A chase (ground speed above 0.6 m/s) breaks the way back off into locomotion with a 0.3 s blend.
  - The attack cooldown is 2.4 s (it was 2.0), so the cleave's 2.867 s clip can finish before the next telegraph. This is our choice; the reference AI's delay is not decoded.
  - The axeman's sweep (variant 1) uses its own yaw range for the telegraph wedge, not the claw overhead's narrow strip.
- **Travel.** Travel is forward-only, so the cleave's 35 cm backward tail is dropped.
- **Pose differences:**
  - Knees are 4–21° straighter.
  - The left elbow is 8–10° straighter in attacks.
- **Death.** Our limbs stay jointed, and the resting axe lies about 47–51 cm from the reference's place.
- **Hit.** Hit is full-body here; the reference's Hit is additive.

## Verification (8 December 2026)

- **EditMode on mirrors:**
  - NetEnemyPresentationWireTests passed 32 of 32 (`Logs/runs/20261207-234251-198`).
  - The weapon model test for `skeleton_great_axe` passes.
  - The Visual namespace has other failures, outside this slice. They come from other agents' uncommitted work: Warrior class body ranges, class arms, Quaternius run stride, Undead mannequin meshes, `cinder_club`, and the Warrior enemy prefab (`Logs/runs/20261207-235646-905`).
- **Mini-map scenes:** `CryptMiniMap`, `CryptMiniMap_NoDetail` and `CryptMiniMap_RaidLook` now reference the axeman's data and prefab. These are the same two fields that `CryptMiniMapBuilder` and `MiniMapRaidInstall` write. Without them no axeman spawned. Two axemen spawn per raid.
- **Mirror Play recording:** made on the ci3 mirror with `Tools/Art/SkeletonAxeman/AxemanPlayReview.cs`.
  - Outputs: `Logs/acceptance/skeleton-axeman-play/skeleton-axeman-play.mp4`, `sheet.png` and `play-log.txt`.
  - Each attack plays its own clip state: Cleave, Sweep and RisingSweep.
  - Damage dealt: cleave 36 (24 × 1.5), sweep 40.8 (24 × 1.7), rising sweep 61.2. The 61.2 is 24 × 1.7 × 1.5, apparently with the head multiplier.
  - A light hit plays Hit (70 → 62 HP). The death drops the bones, and the skull separates.
- **Recording note.** `Camera.CopyFrom(gameCamera)` copies the game camera's explicit view matrix, so the copy keeps rendering from the game camera's fixed place. This also hit the test kit's own free camera, which copies the game camera. Call `ResetWorldToCameraMatrix()` and `ResetProjectionMatrix()` after copying.

- **Review artefacts fixed (8 Dec).** The player's missing head and shaking in the first recording came from the review script, not the game:
  - The head was folded by `BodyFirstPersonView`, as in first person. The review now sets `KeepHead`.
  - The review aimed the player from the camera, which sits in the animated head. Each frame's turn moved the head and so the next aim: yaw steps up to 76° a frame, 186 reversals (`trace-eye.csv`). Aiming from a fixed point 1.6 m above the root gives 0° yaw steps and a 1.1 cm head step at p95 (`trace-fixed.csv`, `skeleton-axeman-play-fixed.mp4`).

## Open

1. **Owner review:** accepted on 8 Dec ("давай комитить скелета"), after the hit shapes, the way back and the review fixes.
2. **Mini-map spawn not committed.** The axeman's spawn hookup lives in files that hold other agents' uncommitted work: `MiniMapAssembler.cs` (a new file, not in HEAD), `CryptMiniMapBuilder.cs` and the three mini-map scenes. It goes in with that work. Until then the committed raid spawns no axeman.
3. **Attack choice** (fixed 8 Dec): the shared `EnemyAgent` rule now also swaps an attack whose band's far edge is nearer than the target. The rising sweep (band 1.2–2.6 m) had started from 3.3 m and missed. This also applies to the Temple Widow's spin (band 4.2–5.0 m).
4. **The axe head reads very dark** under the raid's light. Check it against the owner's taste.
5. **Committed** with our hunks only. The network kind is 10 and the wire version 10; kinds 7–9 are other enemies' visuals, still uncommitted. The slice was compiled on HEAD alone with Unity's compiler (every Emberdelve assembly, the tests and Assembly-CSharp).
