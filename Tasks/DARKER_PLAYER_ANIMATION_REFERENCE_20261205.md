# Dark and Darker player first-person animation reference: 5 December 2026

On 5 December the user set the direction: bosses are out for now, and the main focus is the player's animations. This report records how the original's player attacks, guards, blocks and parries look from the first-person camera. It measures that against our first-person presentation and lists candidate changes.

The [mob study](DARKER_MOB_COMBAT_REFERENCE_20261205.md) from the same day covers hitboxes, hit windows, hit-stop and block and parry rules. This report covers only what the player sees of their own weapon and camera.

**Boundary.** The same boundary as the mob study applies. Exported meshes, clips and JSON stay on D: as reference only. Nothing is imported into the project, retraced or retargeted. We take timing, screen layout and camera behaviour, and we author our own motion in our procedural first-person system.

**Labels.** *Decoded* means read directly from the game's data. *Measured* means computed by our tools from the decoded meshes and clips. *Inference* means our interpretation. *Proposal* means a change we have not made.

## Sources

| Prefix | Path | What it holds |
|---|---|---|
| **E** | `D:/DarkAndDarker-tools/FModel-nov-2026/app/Output/Exports/DungeonCrawler/Content/DungeonCrawler/` | FModel export; see the mob study for details. Player data comes from `Characters/Player/BP_PlayerCharacter.json`, the body `Characters/Player/Meshes/SK_DC_PC_Male_Body.psk`, and per weapon `Item/Weapon/<Weapon>/Animations/AM_*.json` (montages) and `AS_*.psa` (clips), plus the `SK_<Weapon>.psk` mesh. |
| **S** | `D:/DarkAndDarker-study/Player/` | Our measurements. Each weapon has a `<Weapon>/fp_study.md` and `fp_study.json`. Studied weapons: ArmingSword, Falchion, ShortSword, Rapier, Longsword, Zweihander, Torch, BareHands, HeaterShield, Longbow and Crossbow. `compare/compare_<Weapon>.{md,json,svg,png}` holds the comparison with ours for ArmingSword, ShortSword, Rapier and Zweihander. |

The tools are in `Tools/DarkerReference/`:

- `player_fp_study.py` samples the reference. It plays each montage's clip on the body skeleton at 30 Hz and puts the camera on the `camera` bone with the original's field of view. It records the grip, blade tip, both hands and elbows in the aim frame and on the screen.
- `our_fp_motion.py` is a Python port of our first-person swing presentation as of 5 December. It covers `SwingPatternData.Evaluate`/`ActivePose`, `SwingMotion.TrySample` (FirstPerson and FirstPersonTwoHanded frames, including `SampleBothHands`) and `FirstPersonArmsDriver.CutBlend`. It reads the weapon and pattern assets from `Assets/Emberdelve`.
- `compare_fp.py` runs both and writes the comparison. It needs numpy from the user site, so run it without `-I`.

```
python -I player_fp_study.py <E> ArmingSword D:/DarkAndDarker-study           # add --attach weapon_l for ShortSword
python compare_fp.py D:/DarkAndDarker-study D:/DarkAndDarker-study/Player/compare
```

**Frame.** All positions are in the aim frame, in metres: x right, y up, z forward from the eye. Screen positions run from −1 to 1 within each game's own field of view; a value outside that range is off screen. Blade direction is given as yaw/pitch in degrees, where positive yaw is right and positive pitch is up.

## 1. Camera and rig

- **Decoded:**
  - The first-person `CameraComponent` attaches to the body mesh bone `camera`. The bone chain is `Root > camera_root > camera_rot_root (+130 cm) > camera (+38 cm)`, so the eye stands 168.5 cm above the feet.
  - The field of view is 106° horizontal, which is 73.5° vertical at 16:9.
  - The third-person boom hangs from `camera_rot_root`, with an arm length of 110 and a side offset of 40.
- **Decoded:** the weapon attaches at `weapon_r`, a child of `ik_hand_r`; `fk_weapon_r` gives the same result. The off-hand weapon uses `weapon_l`.
- **Decoded:**
  - Attacks, guards, blocks and reactions are montages on the `UpperBody` slot.
  - Blend-in times are 0.05–0.25 s and blend-out times are 0.20–0.70 s.
  - Each montage holds one clip.
  - The combo order comes from `Event.Attack.SetNextAttack.Primary.AttackNN` marks.
  - The next attack may start at `Event.Attack.Transition`.
- **Measured:** the root does not move in any player montage.
- **Measured: the camera bone never rotates.** Its rotation stays at 0° in every montage of every studied weapon. It only translates, because the animated upper body carries it.
- **Inference:** the view direction comes from the player's aim and not from the animation. Attacks lean the eye forward and sideways, and blocks push it back, but they never turn the view.

**Ours.** Our vertical field of view is 68°, about 100° horizontal at 16:9, which is close to the reference. Our camera moves only with walk bob and breathing. It does not move with attacks, guards or blocks.

### Camera translation per montage (measured)

These offsets are relative to the standing eye, in cm. Forward is positive. "Side" is the full span of sideways motion; its sign has not been verified against the screen.

| Montage | ArmingSword | Rapier | Zweihander | Longsword |
|---|---|---|---|---|
| Stand_Attack_01 | fwd −3..9, down 4, side 9 | fwd 0..19, down 8 | fwd −3..24, down 13, side 19 | fwd 0..15, down 5 |
| Stand_Attack_02 | fwd 0..13, down 6, side 18 | fwd 0..18, down 9 | fwd 0..23, down 13, side 26 | fwd 0..7, down 5 |
| Stand_Attack_03 | fwd 0..18, down 6, side 11 | fwd 0..23, down 9 | fwd −4..12, down 2 | fwd −4..9, down 5 |
| Guard (loop) | fwd −6..5, **down 8** | down 8 | **down 14** | fwd −9..5, **down 17** |
| Block_Weak / Mid / Heavy | back 9 / 15 / 16, down 8 / 9 / 11 | back 5 / 10 / 12 | down 13 / 14 / 15 | back 7 / 12 / 8, down 17 / 17 / 20 |
| Deflect (own parry) | back 6..fwd 3, down 12 | fwd −5..8, down 12 | fwd 1..9, down 16 | back 6..13, down 17 |
| Deflected (own attack parried) | **fwd 5..16, down 13** | fwd 3..18, down 13 | fwd 1..8, down 14 | fwd 2..16, down 15 |
| Guard_Attack (riposte) | fwd −5..17, down 12, side 16 | fwd up to 19, down 12 | fwd −15..18, down 14 | fwd 0..13, down 12 |

The ShortSword and Falchion follow the same pattern. The ShortSword attacks lean forward 11–19 cm, and its blocks push the eye back 13–19 cm. The Falchion's numbers for guard, block and deflect equal the ArmingSword's, so the two weapons share those clips (inference). Its attacks lean little, at most 7 cm back and 4 cm forward.

The pattern: the eye drops 8–17 cm into a guard. It leans 7–26 cm forward into strikes, up to 36 cm on the Zweihander's heavy attack 04. A block pushes it back 5–19 cm; the Zweihander's blocks mostly keep the guard's drop instead. A parried attack throws it forward and down by up to about 16–18 cm.

## 2. Montage inventory and timing (decoded)

Times are in seconds. "Hit" is the `Event.Attack.Collision.On` window. "Next" is `Event.Attack.Transition`, the earliest start of the next combo step.

| Weapon | Attacks: length / hit / next | Guard | Riposte (Guard_Attack) | Block W/M/H, Deflect, Deflected |
|---|---|---|---|---|
| ArmingSword | 1: 1.80 / 0.399–0.603 / 0.838; 2: 1.60 / 0.400–0.557 / 0.933; 3: 1.97 / 0.600–0.754 / end | 2.40 (PreLoop/Loop/End) | 1.60 / 0.431–0.636 | 0.45 / 0.90 / 1.30, 1.00, 1.27 |
| Falchion | 1: 1.87 / 0.650–0.816 / 1.200; 2: 1.77 / 0.615–0.743 / 1.147; 3: 2.00 / 0.767–0.885 | 2.40 | 1.50 / 0.475–0.602 | same lengths |
| ShortSword (off-hand) | 1: 1.40 / 0.512–0.633 / 0.733; 2: 1.47 / 0.500–0.633 / 0.833; 3: 1.60 / 0.615–0.787 | 2.40 | 1: 1.37 / 0.385–0.503; 2: 1.25 / 0.382–0.561 | same lengths |
| Rapier | 1: 1.07 / 0.433–0.502 / 0.614; 2: 1.40 / 0.669–0.748 / 0.928; 3: 1.50 / 0.651–0.731 / 0.971; 4: 1.37 / 0.596–0.679 (loops on 4) | 2.40 | 1: 1.30 / 0.458–0.624; 2: 1.13 / 0.355–0.488 | 0.45 / 0.90 / 1.30, 1.00, 1.27 |
| Longsword | 1: 2.17 / 0.932–1.161 / 1.444; 2: 1.87 / 0.679–0.913 / 0.967; 3: 1.97 / 0.757–0.990 | 2.50 (+ Block section) | 1: 1.53 / 0.333–0.500; 2: 1.53 / 0.433–0.567 | 0.45 / 0.90 / 1.30, 1.00, 1.13 |
| Zweihander | 1: 2.20 / 0.929–1.172 / 1.506; 2: 2.13 / 0.795–1.033 / 1.600; 3: 2.17 / 0.967–1.200; heavy 04: 4.03, two hits | 2.50 (+ Block section) | 2.23 / 0.765–0.881 | 0.45 / 0.90 / 1.30, 1.00, 1.13 |

- **Decoded: the ShortSword is an off-hand weapon in the reference.**
  - Its ability `GA_ShortSwordAttack01` is tagged `Ability.Player.Act.Attack.SecondaryAttack.Press.Attack01`.
  - Its montages are `AM_ShortSword_Attack_0N` and chain through `SetNextAttack.Secondary.*`.
  - **Measured:** only `weapon_l` puts the blade in a hand.
- **Ours, for comparison:** our swing timings already follow these windows; they were ported in November. For example, `arming_cut_1` has a wind-up of 0.399 s, an active phase of 0.204 s and a recovery of 0.234 s. That sums to 0.837 s, which matches the reference transition at 0.838 s. Timing is therefore not the gap; the gap is the path the weapon takes on the screen.

## 3. What a reference attack looks like on screen (measured)

ArmingSword attack 1, sampled at 30 Hz. This matches the user's own in-game recording described on 25 November: the hand rises to the upper right while the blade lies back flat, then the cut enters at the right, crosses the middle as it sinks, and leaves at the lower left. The blade line stays at 63–66° on screen during the strike.

- **Wind-up, 0–0.37 s.**
  - The grip rises from the lower right edge, screen (+0.43, −0.96), to the upper right, (+0.44, +0.47); in the aim frame it ends at (0.19, 0.11, 0.32).
  - **The grip stays in view the whole time.**
  - The blade turns from upright (pitch 79°) to lying flat back over the shoulder (yaw −156°, pitch 0°). The tip is never on screen.
- **Strike, 0.40–0.60 s.**
  - The grip travels from (0.16, 0.08, 0.41) to (−0.35, −0.69, 0.29), a straight line of 0.93 m. It goes from upper right, across the body, to below the lower left.
  - The blade sweeps from pointing back (−175°) to forward-left and down (−25°, −36°).
- **Recovery, 0.63–0.83 s.** The follow-through wraps behind the body (z < 0), out of view.
- **Attack 2.**
  - The wind-up brings the hand to the **upper left**, screen (−0.74, +0.50).
  - The cut runs to the lower right, from (−0.20, 0.10, 0.32) to (0.50, −0.60, 0.32), and is 80% in view.
- **Attack 3 is a thrust.**
  - A deep chamber on the right at about shoulder height, 13–22 cm behind the eye plane: grip (0.41, −0.23, −0.22).
  - A thrust to (0.16, −0.14, 0.56), screen (+0.22, −0.35).
  - The recovery returns to the stance over 1.2 s.
- **Stance.** At the start of attack 1 and the end of attack 3:
  - the grip is at (0.22, −0.28, 0.40), on the lower right edge of the screen;
  - the blade stands nearly upright, at pitch 79°, and runs out of the top of the view.

  This pose comes from montage start and end frames; the idle clip itself was not sampled.

## 4. Comparison with ours (measured, reference against our port)

The images are `D:/DarkAndDarker-study/Player/compare/compare_<Weapon>.png`:

- the top row is the reference and the bottom row is ours;
- each column is a combo step;
- blue is the wind-up, red the strike, green the recovery and grey our return to the ready pose;
- dots mark the grip and lines mark the blade.

### ArmingSword (`arming_cut_1`, `arming_cut_2`, `arming_thrust`)

| Point | Reference | Ours |
|---|---|---|
| Stance / ready | grip (0.22, −0.28, 0.40), blade upright, pitch 79 | grip (0.25, −0.36, 0.52), just below the frame; blade leans forward, pitch 28 |
| Cut 1 wind-up | grip **100% in view**, ends upper right (0.19, 0.11, 0.32); blade flat back over the shoulder (−156 / 0) | grip 25% in view, leaves the top-right corner (0.33, 0.16, 0.26); blade points up-right (73 / 68) |
| Cut 1 strike | 0.93 m, upper right to below lower left, across the body | 0.57 m, mostly straight down to the bottom centre (0.01, −0.41, 0.30) |
| Cut 1 recovery | wraps behind the body | parks below the frame |
| Cut 2 wind-up | ends **upper left**, screen (−0.74, +0.50) | ends upper right, screen (+0.81, +0.85) |
| Cut 2 strike | upper left to lower right, 0.99 m | upper centre to lower right, 0.43 m |
| Thrust | chamber on the right, behind the eye plane (0.41, −0.23, −0.22); thrust to (0.16, −0.14, 0.56) | from (0.30, −0.21, 0.22) to (0.07, −0.13, 0.63) — close |

### Rapier (ours is the user's chain from pass 7e: thrust right, thrust left, diagonal R→L, diagonal L→R)

The reference chain is a thrust, a short down-right flick at the lower right, a downward flick in the centre, and a flat cut from left to right at chest height. The order differs from ours by the user's choice, so only the geometry is comparable.

- The reference keeps the rapier hand low and in front: y −0.21 to −0.47, z 0.42 to 0.65.
- Its tip is in view in 100% of every active phase.
- The reference thrust starts near the centre, at (−0.14, −0.30, 0.46), and travels 0.21 m. Ours starts off screen right, at (0.29, −0.21, 0.22), and travels 0.48 m.
- Our diagonals show the tip 0–33% of the time.

### Zweihander (ours is the user's chain from pass 7d: thrust, swing R→L, swing L→R)

The reference order is cut R→L, cut L→R, then thrust.

- The reference cuts are flat, with blade pitch between 1° and 8°. They are wide: the R→L grip runs from (0.42, −0.09, 0.26) to (−0.48, −0.19, 0.03), 0.93 m.
- Our swings start with the blade raised at pitch 35–36°, which ends at 9–10°, and travel 0.37–0.51 m.
- The reference thrust chambers behind the eye plane at z 0.01 and ends at (0.12, −0.12, 0.59). Ours ends at (0.04, −0.24, 0.51).

### ShortSword (ours is the user's choice from pass 5f, closing with a thrust)

The reference, mirrored into the right hand for the comparison, runs as follows:

1. A diagonal cut from upper right to lower left, from (0.11, 0.09, 0.47) to (−0.12, −0.62, 0.37).
2. A thrust.
3. A wide flat sweep from left to right.

Our `short_cut_1` runs from upper right to the lower right, in the opposite horizontal direction. The bigger difference is the hand: in the reference this weapon is held and swung in the left hand.

## 5. Guard, block and parry poses

### Guard (measured, guard loop at 1.0 s)

| Weapon | Grip (m) | Blade yaw / pitch | Reads as |
|---|---|---|---|
| ArmingSword, Falchion | (0.30, 0.03, 0.31) | −60 / −3 | blade laid flat across the view to the left at eye height |
| Rapier | (0.20, 0.10, 0.30) | −21 / −10 | point forward-left, nearly level |
| ShortSword (left hand) | (−0.17, 0.04, 0.41) | 82 / −14 | mirror of the arming guard, flat across to the right |
| Longsword | (−0.20, 0.18, 0.14), left hand (−0.26, 0.15, −0.01) | 19 / −19 | hands high on the left, blade down across to the right; tip at screen (0.11, −0.23) |
| Zweihander | (0.23, 0.15, 0.20), left hand (0.34, 0.11, 0.10) | −22 / −13 | hands high on the right, blade down across to the left; tip at screen (−0.13, −0.14) |
| BareHands | (0.02, 0.13, 0.21) | — | fists up in front of the face |
| HeaterShield | left hand (0.03, −0.23, 0.41) | — | shield low and centred |

**Ours** (`GuardBladeBox.GuardBladePose`):

- **One-handed: a high "ox" ward.** The hand is at (0.24, −0.02, 0.42), and the blade points forward and down, at yaw −14° and pitch −30°. The reference one-handed guard lays the blade almost flat across the view instead.
- **Two-handed: the user's capture of the hanging parry.** The hands are at (−0.36, 0.20, 0.06), the blade is at yaw +22° and pitch −12°, and the tip sits at viewport (0.56, 0.43). This **matches the reference Longsword guard** almost exactly: yaw +19°, pitch −19°, tip at viewport (0.55, 0.38). The Zweihander's guard is its mirror image.

### Block and parry reactions (measured, ArmingSword; other weapons in the same files)

Offsets are measured from the guard grip.

| Reaction | Peak | Grip at peak | Reads as |
|---|---|---|---|
| Block_Weak (0.45 s) | 0.10 s | 2 cm back, down and in | a small knock; the blade stays flat |
| Block_Mid (0.90 s) | 0.23 s | 18 cm down, 12 cm back | pushed down and in; the blade tips down 15° |
| Block_Heavy (1.30 s) | 0.53 s | 54 cm down, 58 cm back, out of view | the guard is thrown down past the hip |
| Deflect, own parry (1.00 s) | 0.40 s | 32 cm left, 22 cm down, 12 cm forward | a beat that sweeps the blade down and to the left in front, then back to guard |
| Deflected, own attack parried (1.27 s) | 0.27 s | 0.55 m below the eye, below the view | the weapon drops out of view while the eye lurches forward and down |

**Ours** (`CombatReactionPose`): its comment says the reference bone tracks were not decodable, so the shapes are our own. They now are decodable, and the measurements above show a difference:

- **Blocks.** Ours pushes the hand back by 4–11 cm by level, slightly up, with the blade tipped back. The reference pushes it **down** as well, and the heavy block knocks it out of view.
- **Deflected.** Ours throws the weapon back and **up**, over the shoulder. The reference drops it **down and out of view**, with a forward and downward lurch of the eye.

## 6. Limits

- **Our side is a port.**
  - It is Python ported from the C# as of 5 December, and it was not sampled in Unity: no Unity instance was available.
  - It reproduces the grip and blade line. It does not reproduce the arm solve, the hand IK, or what the mesh hides.
  - It must be rerun after any change to those files, and every change still needs the Unity mirror check.
- **Montages were sampled alone.** The reference was sampled without blending between montages, without the locomotion layer under the `UpperBody` slot, and without the anim blueprint's additive layers. The blend times are recorded but not applied.
- **The two games use different fields of view.** The reference uses 106° horizontal and we use 68° vertical. Screen positions are given in each game's own view.
- **The stance came from montage frames.** The stance pose was read from the first and last frames of the attack montages, not from an idle clip. Third person was not studied.
- **Hit-stop is not modelled.** Hit-stop and stuck slow-down are left out of these paths; see section 6 of the mob study.

## 7. Candidate changes (proposals; 1, 2, 3, 5 and 6 made, see section 8)

The user's earlier choices stay as they are: the rapier, two-handed and short-sword chain orders, and the two-handed guard from the user's capture. Each change below needs a Hands/Visual gate and a 30 Hz motion review on the mirror before acceptance.

1. **Arming cut 2 from the upper left.** Start `arming_cut_2` from the off side (`offSideStart`, `SwingMotion.OffSideHighStart`) and cut down to the lower right. The arming chain order is not a recorded user choice.
2. **Keep the wind-up in view and lay the blade back.**
   - Bring the cocked hand from `CockPoint` (0.52, 0.24, 0.20) toward about (0.20, 0.11, 0.32), the upper right of the screen.
   - Lay the blade flat back over the shoulder instead of pointing it up and right.
   - `CockPoint` is shared by every cut, so the rapier and short-sword cuts change too.
3. **A longer, crossing strike.** Make one-handed cuts end below the lower left (about −0.35, −0.69) and not at the bottom centre, for a chord of about 0.9 m instead of 0.57 m.
   - Within the user's two-handed order, make the two-handed swings flatter and wider: blade pitch near 0° and a chord near 0.9 m.
4. **Ready pose.** Move the grip closer, to about (0.22, −0.28, 0.40), and stand the blade nearly upright. The current ready pose was an agent choice (commit 7eb53fe93), but the player sees it constantly, so ask first.
5. **Camera translation without rotation.** Give each attack, guard, block and reaction a small eye-offset curve, using the measured values from section 1:
   - a lean forward into strikes, of 9–18 cm one-handed and up to 24 cm two-handed;
   - a drop of 8–17 cm into the guard;
   - a push back of 5–16 cm on a block;
   - a lurch forward and down of about 15 cm when parried.

   This is the largest change in feel. It may also need a comfort setting.
6. **Reactions.** Reshape `CombatReactionPose` to the measured directions: blocks push down as well as back, a heavy block throws the guard out of view, and Deflected drops the weapon down rather than up. These shapes were our guess until now.
7. **One-handed guard (ask first).** The reference lays the blade flat across the view at eye height, while ours is a forward-pointing ox ward. The two-handed guard already matches the reference Longsword and stays.
8. **Short sword hand (design question).** In the reference it is an off-hand weapon. Ours is a one-handed main-hand weapon (`WeaponData.Hands` is `OneHanded`), swung in the right hand. Changing that is a design decision, not an animation fix.

## 8. Implementation (5 December 2026, uncommitted)

The user asked for the proposals in order. Proposals 1, 2, 3, 5 and 6 are in; 4 and 7 (ready pose, one-handed guard) are rendered as variants for the user to choose and the defaults are unchanged. Proposal 8 is a design question and is not touched.

1. **Arming sword strikes (proposals 1-3).** A per-pattern flag, `SwingPatternData.crossBodyCut`, set on `Pattern_ArmingCut1`, `Pattern_ArmingCut2` and `Pattern_ArmingRiposte` (cut 2 and the riposte also get `offSideStart`). Only the one-handed first-person frame draws it (`SwingMotion.SampleCrossBody`); third-person bodies, two-handed swords, the rapier, short sword and every hit volume are unchanged.
   - Wind-up: the hand stays in the picture, raised on the side the cut starts from; the blade stands up, then lies flat back over the shoulder.
   - Strike: a 0.88 chord across the body, driven forward, crossing to below the far side; the blade passes over the top at a third of the strike.
   - Port (`Tools/DarkerReference/our_fp_motion.py`) against the reference: wind-up end (+0.47, +0.43) against (+0.44, +0.47) on screen, chord 0.87 m against 0.93 m, cut 2 start (−0.50, +0.46) against (−0.46, +0.43).
   - The Falchion keeps its wind-up out of view in the reference too, so this is a flag, not a change of the shared frame.
2. **Camera translation (proposal 5).** `CombatEyeMotion` gives the target eye offset (lean into strikes, drop into the guard, push on a held hit, lurch when parried); `CombatEyeView` applies it only to rendering, through the camera's view matrix. The camera transform, aim origin, swing segments and block volumes do not move. The arms follow the eye, so every pose keeps its place in the picture.
   - Known trade-off: while guarding, the drawn guard is 8-13 cm away (in the world) from the authority's block volume. Option: drop the block volume with the eye.
   - No rotation, as in the reference. No comfort setting yet.
3. **Reactions (proposal 6).** `CombatReactionPose` uses the measured directions: held hits push down and back (heavy throws the guard out of the picture), Deflected drops the weapon below the picture. A shield keeps its own push; bows and crossbows keep the old push (`rangedGuard`). Guard broken has no reference clip and stays our own.
4. **Variants (proposals 4 and 7).** `Emberdelve/Debug/Render Sword Pose Variants (Edit Mode)` (`EmberdelvePoseVariants`) renders three ready poses and three one-handed guards to `Logs/review/pose-variants`.

Review tools: `EmberdelveComboVideo` now carries the eye and adds held hits (light, mid, heavy) and a parried strike to every weapon's video.

### Verification (5 December, DakaDaka_ci, run `Logs/runs/20261205-210252-714`)

- Gates: Hands 92/0, Visual 216/0, SweptMelee 1201/0, ProjectileBlock 210/0.
- EditMode 1830 tests, 11 failed, none in this slice. Ten are enemy visuals, enemy weapons, the bone bow's hands and `cinder_club` mapping (other agents' uncommitted work). The eleventh, `FirstPersonSwingTests.Sweep_GoesTheWayOfThePattern("Swing_Spin")` (hand x −0.344 against a bound of −0.346), runs the static presentation path, which none of this slice's hunks reach in Edit Mode (no SwingView, eye offset zero, no reaction); not proven by a run without the slice.
- Motion review at 30 fps through `CutBlend` (`Logs/review/combo-video-20261205/*.mp4`, frames on the mirror):
  - Arming combo: the wind-up stays in the picture with the blade laid back, the strikes cross the body, cut 2 starts from the upper left. After each cut the hand is out of the picture for about 0.5 s; the reference does the same (grip seen 0% in recovery, 8% in the next wind-up).
  - Held hits: a light hit barely moves the guard, a mid hit pushes it to the bottom edge, a heavy hit throws it out of the picture; back in pose before the lockout ends. Two-handed guards take the same push; the reference Longsword and Zweihander blocks also push down and back, the mid one already out of the picture (`reactions.txt` measurements: Longsword mid (−0.06, −0.10, −0.16), heavy (−0.10, −0.62, −0.31)).
  - Parried strike: the weapon drops below the picture at mid-strike and comes back to ready.
  - Shield reactions unchanged.
- Not checked: Play mode in a live raid (the eye offset is applied through the render callback only there), the network gates (no authority code changed), a comfort setting.

### Owner's pick and its check (6 December 2026, uncommitted)

- The owner picked "ready C, guard C": ready hand (0.24, −0.32, 0.46), Euler(−55, −14, 0); one-handed guard hand (0.27, 0.01, 0.36), Euler(16, −38, 0) (between our earlier pose and the reference's, section 3 and 5). The guard is `GuardBladePose`, so the authority's block volume moved with it.
- Run `Logs/runs/20261206-012708-146` (DakaDaka_ci): Hands 92/0, SweptMelee 1201/0, NetCombat 395/0, Visual 216/0 (marked FAIL by a bus-connection line in the log, not by a check), EditMode the same 11 failures as on 5 Dec; ProjectileBlock 207/8.
  - Seven failures: the gate's riposte probe at 5 % of the blade crossed it along the blade's own sideways axis, which now starts the stroke beside the defender's head (the hilt is at face height); the head volume (0.22 m around the eye) was 2 mm closer than the blade. The probe now strikes square to the blade from the front, as an attacker would; the expectation is unchanged. Rerun `Logs/runs/20261206-020355-530`: ProjectileBlock 210/1 (only the arrow below), Visual 216/0, Hands 92/0.
  - One failure is a real change: guard C's blade runs from (0.22, −0.01, 0.42) to (−0.30, −0.26, 1.09) about the eye, so a frontal arrow at the chest (`CombatCenter`, 0.58 m below the eye) passes 0.40 m from it, beyond the 0.24 m catch radius; the earlier guard missed it by 0.07 m. Coverage of torso-line arrows by direction (our geometry, computed from `GuardBladePose` and the hit volumes): earlier guard 0° to +15° (right), guard C none, guard C with the tip at 30° −15° to 0°, guard C with a 0.42 m catch radius −30° to 0° but the head covered from −45° to +75°. The reference guard (blade flat across the face) would not cover the chest either; whether its block stops arrows is not decoded.
- The owner chose to lower the tip: `GuardBladeRotation` is Euler(30, −38, 0). The blade now runs from (0.23, −0.03, 0.42) to (−0.24, −0.47, 1.02) about the eye; the frontal chest arrow passes 0.22 m from it, inside the 0.24 m catch radius (chest covered from −15° to 0°, head from −15° to +60°). Run `Logs/runs/20261206-032522-705` (D:/DakaDaka_mirrors/ci2): ProjectileBlock 210/0, Hands 92/0, Visual 216/0, SweptMelee 1201/0; EditMode `Emberdelve.Tests.Visual` 359 tests, the same 9 failures as before (enemy Quaternius meshes and controllers, Warrior prefab and weapons, cinder_club mapping, Swing_Spin direction). NetCombat was not rerun: DakaDaka_ci holds a stale lock (below). The first pick stays as `pose-variants/guard_c_first_pick_tip16.png`.
- Seen from outside (owner, 6 Dec: "not first person, from the mobs' or bots' side"): `EmberdelveOpponentView.RenderOutside` stages the same five series with the opponent as a bot body (archer class body, arming sword, the presentation every body gets) and renders a side view square to the duel line and a view over the bot's left shoulder, without first-person arms. A strike into a guard now stops where the authority would stop it: the first share of the active phase at which `SwingGeometry.PathSegment` (with the pattern's sweep radius) meets `GuardBladePose.Resolve` of the defender (`ContactShare`); the stopped body recoils. The first render with a fixed 45 % stop showed the bot's overhead cut halting high in the air, about a metre from the player's sword. With the authority's contact the arming sword's first cut meets a raised guard at 63.8 % of its active phase from 1.9 m. Videos: `Logs/review/duel-outside-20261206/duel_side.mp4`, `duel_bot_shoulder.mp4` (748 frames, 30 fps; checked frame by frame through the parry and riposte).
  - Seen from outside, the blades meet and the stopped cut recoils, but the body's shown guard (`RemoteWeaponPresentation.GuardGrip/GuardBlade`: blade upright in front of the chest) is not guard C (blade across the face, tip low left), which is what the authority blocks with; at contact the attacker's blade passes the drawn guard blade by a few centimetres before it stops. Proposal: lay the body's one-handed guard along guard C, inside a body's arm reach.
  - Tool limitation, not the game: in Edit Mode the body's arm takes a strike or guard pose in one frame (the game blends in over 1/14 s and out over 1/7 s), so guard-to-riposte shows a one-frame jump.
- Review: `EmberdelveOpponentView` renders the duel seen by the opponent (`Logs/review/opponent-view-20261206/`); the combo videos were re-rendered with the new defaults (`Logs/review/combo-video-20261206/`; the 5 Dec MP4s had zero timestamps and played for 0.03 s, fixed in `Tools/Art/assemble_combo_video.py`).

## 9. Body attacks and blocks from the reference (6 December 2026, uncommitted)

The owner, after the outside duel: the reference's characters attack and block differently; look closely at their attacks and blocks and carry them over exactly. This pass changes how a body (a bot, another player) moves a one-handed arming sword seen from outside. First person and the authority are unchanged.

### What was measured (reference, third person)

- One montage serves both of the reference's views; its third-person motion was measured on `AM_ArmingSword_Stand_Attack_01/02/03`, `Guard_Attack_01` (riposte), `Guard`, `Block_Weak/Mid/Heavy` and `Deflected` by `Tools/DarkerReference/player_tp_study.py` (now also the spine and head turn). Numbers: `D:/DarkAndDarker-study/Player/ArmingSword/tp_study.md`. Body frame in cm, x right, y up, z ahead, origin on the ground under the pelvis; the eye at (0, 168.5, 0.5).
- Guard (held loop): grip about 0.28 m right, 0.03 m below the eye, 0.42 m ahead; the blade lies almost flat across the face (yaw −59°, pitch −3°), tip to the left. Ours in first person and the authority's block volume is guard C (section 8: Euler(30, −38, 0), tip 30° down).
- Strikes turn the whole body: the pelvis turns up to 67° on planted feet, the chest yaw spans −88° to +85° over the combo, the head stays looking ahead. The feet stand staggered (left 0.30 m ahead, right 0.23 m back, knees bent).
- The reference sword measures 0.82 m from grip to tip.
- Key rate: the reference stores its animation keys at 30 per second (all 38 arming sword clips; 7454 of 7704 exported player, weapon and monster clips, the rest mostly 60 or 24; ActorX writes frames / length, the keys span frames − 1 intervals). The engine interpolates between keys every rendered frame. Ours poses the body every rendered frame too (`Time.deltaTime`); the 30 fps of our review videos is only their frame rate, chosen to line up with the reference's keys.

### What our body does now

- `Assets/Emberdelve/Runtime/Player/BodySwordMotion.cs` (new): sparse key poses at the phase marks (12 per strike, 7 per reaction, 5 per guard raise or lower) for ready, the guard loop, `arming_cut_1`, `arming_cut_2`, `arming_thrust`, `arming_riposte` and the reactions Deflected, BlockWeak, BlockMid, BlockHeavy. A key holds the sword grip, blade direction, both elbows, the free hand, and the pelvis, chest and head turn, in metres from the eye in the aim frame. Phases 0–1 wind-up, 1–2 active, 2–3 recovery, 3–4 the way back to ready; the keys are placed in seconds by the authority's `SwingTiming` and joined by cubic Hermite curves. Only these poses are kept: no curve, clip or mesh of the reference is copied or imported, the reference data stays on D:.
- `BodySwordMotion.Step` and `Tracker` choose what a body shows each frame: being parried or guard-broken first, then the own strike, its recoil, a held hit, the guard (raised over 0.4 s), its lowering (0.4 s), the way back, ready; every change of source crossfades (strike 0.2 s, reaction and guard 0.15 s, ready 0.25 s).
- `RemoteWeaponPresentation.PoseFromTable`: turns the hips with the feet kept in place (two-bone leg IK), shares the rest of the turn between spine and chest, counter-turns the neck (limit 80°), reaches the sword hand with the elbow as pole and aims the blade exactly (forearm twist up to 80°, then the hand), reaches the free hand (not with a shield). It is used for one-handed weapons whose pattern has a table (now the arming sword); other weapons keep the earlier presentation.
- Our timings equal the reference's marks (wind-up / active / recovery, s): cut 1 0.399 / 0.204 / 0.234, cut 2 0.4 / 0.157 / 0.376, thrust 0.6 / 0.154 / 0.913, riposte 0.431 / 0.205 / 0.299.
- Ours, with no reference motion behind it: a strike stopped by a guard or wall recoils from where it stopped back to ready; guard broken is shown with the heavy block's shape.

### Review tools

- `EmberdelveOpponentView` keeps one tracker per body between frames (it rebuilds the bodies every frame), so the blends and the way back to ready play as in the game; `info.json` lists each body's state per frame.
- `EmberdelveSwordPhaseSheet` (new, not run yet): stills of our body at the reference renders' phases and cameras.
- `Tools/DarkerReference/player_tp_pose_obj.py` and `render_tp_poses_blender.py` (new) pose the reference's own body at the same moments and render them on D: for the side-by-side check; nothing from them enters the project.

### Verification

- Hands 92/0 on the current runtime code: `Logs/runs/20261206-042154-153` (D:/DakaDaka_mirrors/ci2).
- Reference against ours from one side camera at the same phases: `Logs/review/dad-motion-compare-20261206/reference_vs_ours_side.mp4` (287 frames, 30 fps; reference left, ours right) and the sheets `ready_guard_cut1.png`, `cut2_thrust.png`, `riposte_reactions.png`. Ready, guard, both cuts, the thrust, the riposte, mid and heavy blocks and being parried match in hand, blade, elbows and body turn; around phase 1.25 the two differ slightly because the fast active phase falls between frames.
- Outside duel again with the new body motion: `Logs/review/duel-outside-dad-20261206/duel_side.mp4`, `duel_bot_shoulder.mp4` (748 frames, 30 fps). Checked frame by frame: cut 1 into cut 2, cut 2 into the thrust and the way back to ready are continuous; the bot's strike meets the guard, recoils and is parried into the reference's parried pose while the player ripostes; the feet stay planted.
- Not run: Visual, SweptMelee, EditMode `Emberdelve.Tests.Visual`, NetCombat, the phase sheet render. All four mirrors (DakaDaka_ci, D:/DakaDaka_mirrors/review, ci2, ci3) hold stale `Temp/UnityLockfile` files left by batch runs of this pass that stopped (a compile error, then a method missing on a mirror synced before the file existed); no Editor process holds them. The mirror guard says to leave them; the owner decides.

### Open

- Guard: the body now draws the reference's flat guard, but first person and the authority's block volume are still guard C. Moving them too would reopen the chest-arrow cover settled in section 8.
- Sword length: the body holds the arming sword model at its own size (0.95 m), the authority sweeps 1.32 m, the reference's sword is 0.82 m.
- Legs: the stance comes from our idle; the reference stands staggered with bent knees.
- Other weapons (short sword, rapier, longsword, zweihander) still use the earlier presentation.

## 10. Whole body, joint ranges, stick comparison, bow and crossbow (6 December 2026, uncommitted)

The owner, the same night: the body's animations did not obey the skeleton rules (joint ranges, no limb through the body); those rules apply to every animation of the project. Then: draw primitive bones on the reference and on ours, they must coincide; then bow and crossbow shooting, reload and block; then low-poly Warrior and Archer models with all of it applied.

### Why the rules were not applied

`HumanJointRanges` and the contact checks existed, but only the first-person arm solver and the earlier body solver consulted them. The table path of section 9 posed the pelvis, spine, head and arms from the keys directly and never read the ranges; the legs kept the idle clip's stance. Nothing audited a body, a first-person pose or a clip as a whole.

### What changed

- Keys: `Tools/DarkerReference/body_keys.py` (new) writes the key tables from the reference's stick skeletons (`player_bones.py`, now with the clip's root). Each phase's ends are keys; more keys go in at the frame the runtime's interpolation reproduces worst until every joint of every 30 Hz frame is within 2 cm (a turn counts as the arc of a 30 cm lever). Arming sword: `BodySwordMotion.Keys.cs` (101 keys for the four strikes, 3–11 per reaction, 7–8 per guard raise and lower). Bow and crossbow: `BodyRangedMotion.Keys.cs` (bow draw 29, release 11, reload 28, guard raise 9 and lower 7, blocks 4 / 6 / 16; crossbow shot 4, reload 47, guard 9 and 9, blocks 5 / 8 / 12).
- Stance: every key now holds the whole body: the hip joints' midpoint, both knees and ankles (from the root on the ground; the ankles counted from each rig's rest ankle, ours 7.4 cm, the reference's 14.0 cm), and the pelvis, chest, head and feet turns. `RemoteWeaponPresentation.PoseStance` places the pelvis, turns the chest and head inside the spine and neck ranges (the lower spine and the neck take half), and reaches each leg with the knee towards the key's, the knee bent at most `KneeMostBent`, the thigh's roll and the ankle kept inside their ranges. A walking body keeps its gait's legs (`PresentStance`, set by `PlayerAvatar`); the stance blends back in at 6 per second when it stops.
- Bow and crossbow (`BodyRangedMotion.cs`, new): ready, draw, full-draw hold, release, reload, guard raise, guard loop, guard lower, the three blocks; crossbow ready, shot, reload. The draw follows the authority's charge, the reload its progress, the shot the loaded flag. The weapon is placed where the reference holds its own (the bow's string as drawn, 39.6 cm at full draw), both wrists to the key's with the elbows towards the key's, both hands turned so their fingers and palms face as the key's, the arrow in the string hand on its way to the string. Reference marks used: longbow attack 0–2.0 s draw, hold to 3.47 s, release 3.52 s; longbow reload event 2.50 s of 2.97; crossbow attack 0.8 s, shot at 0.067 s; crossbow reload event 2.67 s of 3.46; guards raise over 0.4 s. Our weapon data already used these times (hollow bow draw 1.5 s, reload 2.5 s; crossbow draw 0.3 s, reload 2.67 s).
- Audit (`EmberdelveAnatomyAudit`, `-executeMethod Emberdelve.EditorTools.EmberdelveAnatomyAudit.RunBatch`): every class body with every melee, bow and crossbow weapon through the game's presentation, the first-person arms with every weapon (melee patterns; bow draw and reload; crossbow reload; guards), and every clip of every humanoid prefab, at 60 Hz (clips 30 Hz). Joint ranges per frame and mesh-through-mesh contacts per pair of body parts and held items. The contact grid now keeps long triangles out of its cells (a two-handed blade's faces walked thousands of cells a frame).
- Stick comparison: `EmberdelveBodyBonesExport.ExportAllBatch` writes our bodies' sticks for the arming sword, longbow and crossbow clips on the reference's clock (`Logs/review/stick-bones/ours/`); `Tools/DarkerReference/stick_compare.py --align root --ankle-rest 14.0:7.4` compares and draws them.

### Skeletons differ

Measured from the two rigs (cm, reference / ours): upper arm 27.6 / 26.0, forearm 26.8 / 27.5, thigh 42.6 / 44.2, shin 40.1 / 45.1, shoulder joints apart 37.3 / 39.6, hip joints apart 18.2 / 22.2, pelvis to neck 61.5 / 58.4, ankle bone at rest above the ground 14.0 / 7.4. With the hands, the weapon, the pelvis and the ankles placed where the reference has them, the elbows, the knees and the head bone can only coincide within these differences; they are compared by angle as well as by position.

### Before (the section 9 table path, pelvis-aligned)

`Logs/review/stick-bones/compare_before/summary.md`: no clip matched; mean key-joint distance 12–18 cm per clip, the worst 22–102 cm (the feet in ready and blocks, the sword hand in the strikes, up to 1.02 m in the third strike).

### After (root-aligned, `Logs/review/stick-bones/compare_final/`)

Ours from `EmberdelveBodyBonesExport.ExportAllBatch` on DakaDaka_ci (run `20261206-070831-906` synced it), compared with `stick_compare.py --align root --ankle-rest 14.0:7.4`; videos `<clip>_reference_vs_ours.mp4` for all 24 clips. Mean of the key joints (both hands, elbows, knees, ankles, head) per clip, cm:

| Clips | Mean | Worst (joint, when) |
|---|---|---|
| Ready, bow ready, crossbow ready | 3.4 / 1.8 / 1.6 | 9.1 left hand; 6–7 head (head bone convention, angles within 1°) |
| Cut 1, cut 2, thrust | 3.8 / 4.8 / 4.7 | 19–42 sword hand in the first 0.1 s (the hand-over from the step before), then within 8 cm |
| Riposte | 11.6 | 94.5 sword hand at 0.9 s: fixed in the keys since, not re-exported (below) |
| Guard; blocks weak / mid / heavy | 5.3; 3.0 / 3.2 / 4.7 | guard 36.6 left hand at 2.4 s: our export did not record the lowering (fixed, below); heavy block 31.9 right elbow |
| Deflected | 4.5 | 69.5 sword hand at frame 0: our cut ran to the end of its active phase before the parry (fixed, below) |
| Longbow attack, reload, guard, blocks | 2.4, 2.7, 4.2, 3.1–4.0 | 15–31 right elbow or hand (shoulders 7–10 cm lower than the reference's) |
| Crossbow shot, reload, guard, blocks | 1.8, 3.0, 3.2, 2.3–2.8 | 35.7 right elbow in the reload |

Chaining the combo in the exporter (cuts 2 and 3 start where the step before hands over, as the game chains them) took the worst sword-hand distance of cut 2 from 79 to 42 cm and of the thrust from 91 to 29 cm.

Found by the comparison, fixed, not yet re-exported (all four mirrors hold stale locks, below):
- Riposte and thrust keys: the reference has no transition mark on `Guard_Attack_01` or `Stand_Attack_03` (table above, "next": none), so the study put their recovery end at the montage's end (1.600 s, 1.967 s). The game frees the body at the pattern's own end (0.935 s, 1.667 s). The runtime placed the recovery key at our end, which squeezed 0.96 s of the reference's follow-through into 0.30 s: the hand jumped back to ready at 0.8–0.9 s. `body_keys.py` now ends the recovery at the pattern's end (read from `Pattern_*.asset`) and keeps the rest of the montage as the way back to ready (tails 0.67 s and 0.30 s, as cut 2's 0.67 s). Regenerated `BodySwordMotion.Keys.cs`: only these two moves changed; game timing is unchanged.
- Exporter, guard: records the reference's End section (the lowering, 0.4 s) after the 2.0 s hold.
- Exporter, deflected: the parried cut stops 40 % into its active phase, where our cut 1 passes within 10 cm of the pose the reference's Deflected montage starts from (the blades meet there), instead of at its end.
- Section 9 said our timings equal the reference's marks; that holds for the wind-up and active phases of all four, and for the recovery of the two cuts. The riposte's and thrust's recovery are ours (no reference mark).

### Low-poly Warrior and Archer applied to the classes

- `Class_Warrior.characterVisual` → `WarriorLowPoly.prefab` (guid f1d8b9a0583e67145836141048a45042, 10 parts, 6164 triangles); `Class_Archer.characterVisual` → `ArcherLowPoly.prefab` (guid 3190825ea062c1142900d4b8511cad94, 9 parts, 5663 triangles). Revert: Warrior `{fileID: 3628978846480869331, guid: c148745f40fe4834dade2a2c81dee4aa}`, Archer `{fileID: 6525311975237652020, guid: 46ab097b071e21d4f94fe3665be39217}`.
- Same rig, avatar and controllers as the grim bodies, so every clip, the body tables, the ranged tables and the stance apply unchanged. The builder now copies `LocomotionStrides` (walk 0.83, run 4.61 m/s) from the class's grim prefab; without it the gait rate fell back to the skeleton default.
- `EmberdelveBodyBonesExport.ExportAllWithFramesBatch` (new) renders every clip of the comparison on the class body from outside (front-right three-quarter and left side, 1280×640, 30 fps of the same 30 Hz steps); `Logs/review/class-model-clips/` gets the frames, and the scratch assembler writes one MP4 per weapon.
- Bodies were invisible (in the renders and in the game): `EmberdelveLowPolyClassVisuals.SaveMesh` used `EditorUtility.CopySerialized` into the existing mesh assets, which saved the indices without a vertex buffer, so every part mesh had 0 vertices after the second build. It now copies through the Mesh API (vertices, normals, colours, UV, triangles, bone weights, bind poses, bounds), and `BuildBatch` reloads every saved mesh from disk and throws if a vertex or index count differs (`[LowPolyPlayers] 19 part meshes read back from disk with all their vertices.`). `RenderFrame` logs every renderer's state on the first frame of each clip.

### Detailed models, about 20k triangles each (6 December 2026, owner request)

The owner asked for more detailed models of about 20,000 triangles each, and for a more muscular Warrior.

- Body (`body.py`, `lpmesh.py`):
  - The welded body grid is refined one level (`refine()`: quads into four, neighbours take the new midpoints; new vertices are projected back onto the reference body surface within −6…+12 mm), which takes it from 2,224 to 5,676 triangles.
  - `PHYSIQUES` adds muscle volume along the normals: capsules for deltoid, biceps, triceps, forearm, pectoral, serratus, trapezius, latissimus, infraspinatus, neck, gluteus, quadriceps, hamstrings and calf, at most 42 mm. Warrior `muscular` (scale 1.7), Archer `lean` (0).
  - The face is shared by both classes: eyes, lids, brows, nose, lips, ears and stubble.
  - Body: 5,820 triangles.
- Outfits are split into `warrior.py` and `archer.py`. `outfits.PHYSIQUE` picks the body for each class, and each class runs its own volume, contact and fist checks.
- Warrior, 19,102 triangles:
  - great helm of 24 sides with brass rim, brow band and face strap, breaths and 41 rivets;
  - pauldron cap and three lames;
  - gauntlets with a flared cuff, gadlings, couter and straps;
  - third fauld lame, turned edges, rivets and a dagged mail hem;
  - tabard with a cross on front and back;
  - belt with a buckle, studs and a chape;
  - cuisse keel, poleyn and wing, greave keel and straps, sabaton lames.
- Archer, 19,586 triangles:
  - hood, cowl and capelet in one piece with a dagged hem, liripipe and brooch;
  - laced jerkin with seams, collar band and hip slits;
  - bracer plate with three straps;
  - flared glove cuffs and a shooting tab;
  - belt with two pouches and a knife across the back;
  - ten-sided quiver with 16 fletched arrows and a baldric;
  - knee patches, garters, laced boots with cuffs, welt and heel.
- Contacts (Blender pose checks, rest, guard, lunge, cross, bowdraw, reload, fist, head turns and arm raises): no pair is deeper than before the pass. New small pairs, all under 2 mm: Warrior cuirass × tabard 1.0, cuirass × gauntlet 1.4 (guard), tabard × belt 1.5 (lunge).
- Pairs that were already there and remain:
  - finger × glove/gauntlet 4.2 mm, 15.1 in a fist;
  - Warrior pauldron × gauntlet 16–20 mm in the cross and bow-draw test poses;
  - body × mail on the upper back in the reload pose, 4.3 mm, seen in the render;
  - Archer draw hand × cowl 5.8 mm.
- Weak spots:
  - the elbow and knee wings are flat discs standing a few mm off the joint;
  - the Archer's shooting tab is hard to see;
  - stitch ridges are 1.5 mm high and show only up close.
- Review sheets: `SourceArt/Original/LowPolyPlayers/review/` (`Warrior_*`, `Archer_*`, `Body_*`, `Body_muscular_*`).
- Archer hood, owner request the same evening ("капюшон возьми тот что мы брали с меши, только стилизуй его под модель лучника"):
  - **Source and build:** `HoodCowl` is now the owner-supplied Meshy hood (`SourceArt/References/EmberKeeper/Meshy_AI_rogue_hood_20261130_generate.fbx`, already on the Ember Keeper and the Temple Widow). `archer.py` imports it at build time.
  - **Fit:** fitted to the human head with the brim at the brows and the face open. The air over the skull has a 23 mm median.
  - **Look and size:**
    - collapsed from 5,395 to 2,242 triangles;
    - faceted, in the Archer's wool with a darker lining;
    - the brow star smoothed away, the throat clasp brass.
  - **Replaced:** the earlier hood, cowl, capelet, liripipe and brooch. The Archer is now 19,924 triangles.
  - **Skinning:** crown and opening on the head, blended into the collar's body weights over z 1.575–1.625.
  - **Contacts that improved:** hood × quiver 0–1.5 mm in every pose, hood × body/jerkin gone in guard, cross and arm raises.
  - **Contacts that got worse:**
    - bow draw: glove × hood 8.9 mm (was 5.8) and body × hood 6.6 (was 3.9), where the draw hand lies on the collar;
    - head yaw −70 with pitch +40: jerkin × hood 3.6 (was 3.1).
  - **Known limits:**
    - the crown is blunter and squatter than supplied;
    - 11 faces were turned over by the collapse;
    - the inner wall is kept only where visible, so the mesh has 59 open edges at the hem.
  - **Licence:** the Meshy terms for this generation are the owner's to confirm, as for the Ember Keeper.

### Hands on the weapons (owner, 6 December 2026: "ПОЧЕМУ РУКИ НЕ НА ОРУЖИИ?", then "как-будто она вообще пропала")

- **Guard and blocks:** the reference keys no weapon side for the bow's and the crossbow's guard and blocks ("bind pose: not animated, only the grip follows the hand"). Our table copied the unkeyed weapon-bone offset, which put the bow 12 cm and the crossbow 5.5 cm off the wrist. `BodyRangedMotion.InBowHand` now keeps the weapon where the ready stance holds it, in the bow hand's own frame, through the guard, the blocks and the blends into them. Covered by `RangedHoldTests` (EditMode, under 5 mm).
- **Fingers:** the ranged path never closed the hands. `RemoteWeaponPresentation.KeyFist` now closes:
  - the bow hand always;
  - the other hand on the crossbow, and on the bow's string or arrows while it holds them.
- **Measurement:** `EmberdelveBodyBonesExport` logs `[HandsOnWeapon]` per clip: the palm centre's distance to the nearest drawn triangle of the held weapon, its maximum, the time and the part. Hidden renderers are skipped; the crossbow keeps its procedural boxes hidden under the fitted model.
- **Review videos showed a stale body:** the clip export renders every 30 Hz step inside one editor frame. A skinned mesh computes its bone matrices once per frame, so the Archer's frames showed a pose that was not the bones'. Proof: the exported joints projected through the review cameras.
  - Warrior: every joint lies on the drawn body.
  - Archer crossbow idle: the right forearm was drawn raised with an open hand, while the bone hand was on the stock.
  - Archer crossbow guard: the bone left hand was on the stock, the drawn one about 15 cm lower and open; the drawn stance was narrower than the bones'.
  - The same trap is in the 30 Nov Edit Mode render note. `Run` now sets `forceMatrixRecalculationPerRender` on every skinned renderer of the body. Other Edit Mode review tools that render several poses per frame may need the same.
- **Class hands:** owner, same evening: "МОДЕЛЬ РУК ЕСТЬ В ПРОЕКТЕ УЖЕ - ВОЗЬМИ ИХ, ДЛЯ ВОИНА ЛАТНЫЕ РУКИ, ДЛЯ ЛУЧНИКА КОЖА". The first-person hand sets from 30 Nov (`SourceArt/Original/FirstPersonHands`) replace the low-poly hands:
  - Warrior: `Gloves_Metal`;
  - Archer: `Gloves_Leather` with bare fingers;
  - both fitted onto the body rig's own joints; the rig is unchanged.
  - `Tools/Art/LowPolyPlayers/hands.py` (Sonnet worker, reviewed): the palm is placed rigidly; each finger segment goes onto its rig joint; weights are mapped by name; the cuff takes the forearm's ring weights. The body's own hand skin is cut. Stills: `SourceArt/Original/LowPolyPlayers/review/{Warrior,Archer}_{hands_open,fists}.png`.
  - Triangles: Warrior 19,102 → 28,538 (GauntletPlates 12,916), Archer 19,924 → 25,230 (GlovesLeather 7,826). Both are above the owner's 20k; the owner decides.
  - Open:
    - Archer wrist contact, 2.7–3.1 mm, not visible in the stills.
    - The rig's fingers are 0.7–0.85 of the source's length, so the plates are shortened.
    - The thumb base sits about 2 cm out.
    - The Archer's shooting tab was dropped with the old gloves.
- **Crossbow reload** (the hands were on nothing at 1.2–2.0 s). Measured in the reference's weapon frame (`AM_Crossbow_Stand_Reload.json` and its weapon clip; scratch tools `xbow_keys.py`, `xbow_plan.py`):
  - Left wrist:
    - 0–1.10 s: 11 cm ahead of the grip, 4.5 cm under the stock;
    - 1.10–1.23 s: regrips forward;
    - 1.23–2.40 s: under the prod, 29 cm ahead of the grip, 10 cm under the stock;
    - 2.40–2.50 s: regrips back near the grip.
  - The right hand holds the goat's-foot lever:
    - 0.47–0.73 s: by its claw, while it is laid on the stock;
    - 1.0 s: moves to its handle;
    - 1.3–2.2 s: draws it up and back over a ~37 cm arc.
  - Measured palm-to-claw distance (Bone001): 31–33 cm. The claw rides 7 cm behind the string's middle and 8 cm above the stock. Goatsfoot_Root swings under the stock, 21.5 cm from the claw, with a ~30° bend.
  - String: 27.7 cm ahead of the grip at rest, 9.5 cocked (decoded), drawn 1.30–2.20 s.
  - Cause: our crossbow's pistol grip hangs under the prod. The table put our prod at the reference's grip, so while the reference stands the crossbow upright ours sat 30 cm lower along its axis. The hands went to the reference's prod and lever, and ours has no lever.
  - Adaptation (`BodyRangedMotion.CrossbowReload.cs`, applied inside `Step`):
    - The crossbow slides 30 cm along its axis while it is lowered and tilted (0.43–1.10 s), so its string stands where the reference's does.
    - It drifts back 12 cm while the bolt is fetched, then the rest during the raise (3.15–3.46 s).
    - The left hand moves with it, takes our prod at the reference's regrip (1.10–1.23 s) and keeps it until the raise, then regrips onto the stock. The reference's second regrip, back to its grip, would cross our pistol grip.
    - Planned reach of the left arm: at most 0.95 of its length, except one frame at 1.13 s.
    - The right hand keeps the reference's path from the moment it leaves the stock.
    - The string is drawn on the reference's own timing.
    - The bolt is hidden until 2.85 s and seated by 3.05 s.
  - `CrossbowGoatsFoot` (ours; the reference's lever mesh is not decoded):
    - Parts: an iron bar, a leather handle (claw distance 32 ± 6.5 cm), a crossbar with two claws hooking the string, a 21.5 cm fork bent 30° under the stock.
    - Shown 0.40–2.50 s; posed after the arms.
    - Its handle points at the right fist's grip point from 1.0–1.2 s until 2.40 s.
  - Test: `RangedHoldTests.CrossbowReloadKeepsBothHandsOnTheCrossbowAndItsLever` checks that the left holds stay under 1 cm drift, the prod hold is within 3 cm of the prod, and the fist is on the handle. First-person behaviour is unchanged.
  - Result (Archer, `[HandsOnWeapon]` timeline every 0.2 s, export on DakaDaka_ci after `Logs/runs/20261206-224505-726` Hands PASS):
    - Left palm: 3.1–3.3 cm from the crossbow over 0–1.0 s, 3.9–4.1 cm under the prod from 1.2 s to the end. The ready hold itself is 3.1 cm. Before the fix the mean was 12.5 cm.
    - Right palm: 0.3–0.6 cm from the lever's shaft over 1.2–2.4 s (inside the leather handle). At 0.6 s it is on the lever (0.9 cm), at 1.0 s on the handle (2.2 cm).
    - Right hand away from the crossbow, as in the reference: 20.7 cm at 0.2 s (going for the lever), 33.8 cm at 2.6 s (fetching the bolt), 8.1 cm at 3.4 s. At 3.43 s the reference's own right wrist is still 9 cm above and 17 cm ahead of its hold (`xbow_keys.py`); it reaches the grip in the blend that follows.
    - Videos: `Logs/review/class-model-clips/` (archer_crossbow: reload is frames 74–177).

### Jerks in the strikes (owner, 6 December 2026: "меч дёргается на последнем кадре тычка, поправь чтобы такого ни в одной атаке не было")

Measured on the exported sticks at 30 Hz (blade turn per frame, out-and-back turns, stutters), then checked frame by frame in the video. Scratch tools: `flip_scan.py`, `jerk.py`, and a tracer of the solver's state. The tracer ran only in the test mirror and was removed.

Causes and fixes, all in `RemoteWeaponPresentation`:

1. **Thrust, 0.90–1.00 s: the hand turned 161° in one frame and back.** With the blade near the forearm's line, the twist asked for is ill-defined. The ±80° clamp then jumped from one end to the other.
   - Fix: of three turns (the one asked for, last frame's, and the range end it is held at), take the one whose blade is nearest the key's. Each degree of change costs `TwistKeep` (0.35) degrees of blade.
   - Rates: the turn changes at most `TwistRate` (900°/s); the sideways bend at most `SideRate` (600°/s).
2. **Riposte, 0.60 s: the elbow jumped 16 cm forward and back; the upper arm turned 64° in one frame.** The elbow's swing was an angle counted from `RightElbowHint` projected on the shoulder–wrist line. That reference flips when the line passes near the hint (here the grip passes beside the shoulder).
   - Fix: the elbow's own direction is kept, in the body's space, and swings towards the best one at most `SwivelRate` (360°/s).
   - The best swing is now refined between the 10° samples by a parabola. In 10° steps the elbow moved and stopped by turns.
3. **Thrust, after the lunge: the reference's blade stands still (0.5° per frame); ours turned 4–6° per frame for 0.3 s.** The hand was turned for the wrist position of one pass and drawn at the next pass's position. The sideways bend then drifted 15° away from the one the key asks for.
   - Fix: three passes. The arm reaches to the wrist the last pass solved.
   - Now: 0.5–2.4° per frame over 0.73–1.0 s, and the bend follows the key within 0.1°.
4. **Thrust recovery, 1.23 s: the turn chosen stepped 19° when the blade left the forearm's line.** The hand now shows the turn eased, critically damped over `TwistEase` (0.05 s). The choice itself continues from the turn chosen; easing the choice made the second cut stutter (4/8/8/2/7° per frame).
5. **Thrust end, 1.70 s: the grip's lean shifted from the thrust's 50° back to 20° at a constant 240°/s, starting at full speed.** It now eases over `CantEase` (0.08 s).
6. **Great sword, second slash, 0.80 s: the second hand turned 176° in 1/60 s.** Its fingers were the forearm projected across the handle, and they reverse when the forearm passes along the handle.
   - Fix: the fist's roll about the handle is kept unless the wrist would bend more by keeping it than `TwistKeep` of the roll. It rolls at most `TwistRate`.
7. **Great sword riposte from the guard: the hand jumped 58° in 1/60 s.** The guard's pose was replaced by the strike's first pose at once. Any change of the pose's source (guard, strike, next strike, recoil, reaction from the guard) is now taken up over `SwitchSeconds` (0.09 s).

Result (latest export, `Logs/review/class-model-clips/warrior_arming_sword.mp4`):
- No out-and-back turn and no stutter in any sword clip. Largest blade turn per frame: the riposte's cut, 60°, rising and falling over four frames.
- Thrust (frames 230–255): the blade holds after the lunge and lifts smoothly.
- Riposte (frames 308–320): wind-up, diagonal cut and follow-through with no elbow jump.
- Great sword combo and riposte: `Logs/review/class-model-clips/extra/warrior_great_sword_combo_riposte.mp4`, rendered from a scratch script on the mirror.

Test: `AnatomyRangeTests.BodiesTurnTheirHandsWithoutFlips` covers both bodies with every melee, bow and crossbow weapon through the audit script. It checks two limits:
- a hand turns at most 60° per 1/60 s against its upper arm;
- the hand's turning speed in the body's space changes at most 45 per 1/60 s from frame to frame (`HandJerk`). This catches a whole arm that jumps and comes back, which the first limit missed at the riposte.

Before the fixes the test failed on the great sword's left hand (176°). Now it passes. Highest values: arming sword right hand 32° and change 21; great sword left hand 48° and change 29; rapier, change 36 at the riposte.

Runs:
- `Logs/runs/20261207-000400-764` (ci2): EditMode `Emberdelve.Tests.Visual`, 366 tests, 12 failed. These are the same 12 as `20261206-225920-982`, none new.
  - `AnatomyRangeTests` sword faults that changed: the riposte's `ArmRoll R −157°` over 26 frames is gone, and so are `Forearm R −84°` and the heavy block's `WristSide R 44.7°`.
  - Great sword left arm: still out of range, as before (`Forearm L −164°`, before −172°; `WristSide L`). New: `WristBend L −176°` over 23 frames at 0.83 s of the second slash, where the fist now rolls instead of flipping.
- `Logs/runs/20261207-000400-775` (DakaDaka_ci): NetCombat 395/0. It is flagged FAIL only by the known `NullReferenceException` of URP's SSAO stripper during the player build.
- Hands PASS with every export, the last being `Logs/runs/20261206-235740-138` from the final render.

Open:
- The great sword's second arm is solved without joint ranges; its elbow should move so the forearm never lies along the handle.
- The first-person arms were not checked for jerks (`FirstPersonHandsStayInTheWristAndForearmRanges` still fails as before).

### No jerk anywhere (owner, 7 December 2026: "на 0.87 тоже рывок меча какой-то, посмотри все анимации, движения оружия и тела должны быть плавные на всех участках")

Every clip was scanned at 30 Hz on the exported sticks:
- the third difference of every joint and weapon point per frame, against the reference's at the same time (`smooth_scan.py`, `scan_summary.py`; scratch). A frame is flagged when ours exceeds the reference's by more than its own size;
- stop-and-go dips, against the reference's largest value anywhere in the clip (`abs_scan.py`).

Causes were traced with a tracer of the solver's state, which ran only in the test mirror. The same-time comparison is biased wherever our clock lags the clip's (below), so each flag was checked on per-frame speeds and in the video.

Causes and fixes:

1. **Thrust, 0.87 s: the sword turned in the hand.**
   - The grip's lean (`GripCant`) was eased towards the thrust's 50° at a fixed rate, one frame behind the solve.
   - The table path now shifts the handle in the fist by exactly what the wrist's sideways bend cannot give (`CantShiftFor`, inside the solve). The shift is limited to `CantLeast`–`CantMost` (5–70°) and followed over `CantFollow` (0.02 s).
   - The shift has no corner: it takes over from the wrist through a knee `CantKnee` (4°) wide and eases into both limits over `CantEase` (10°).
   - The other path eases the lean along the least-jerk curve (`EaseCant`, over `CantSeconds`).
2. **Every arm's reach stopped at a corner.** The arm was clamped hard at its full and shortest reach. A soft knee (`ArmReach`, `EaseUnder`; tanh over `ArmReachEase`, 3 cm) now eases into both ends.
3. **Bow guard: the arm locked straight.** The reference lifts its bow shoulder 38° into the guard, and ours stayed down. The ranged keys now carry each shoulder's rise and bearing from rest on the chest, applied by `SwingMotion.TurnClavicle` (tanh into 45°).
4. **Crossbow reload: the knee flipped.** The hip's roll is now read from the knee's hinge at any bend, weighted by how far the knee is bent (`HumanJointRanges.HipRollAtHinge`).
5. **Second cut, wind-up: the elbow swung 130° and back.**
   - The key's elbow was read from our shoulder, and our shoulder is not where the reference's is. The reference's rises 17 cm in the wind-up; ours rose 7.
   - Fix: the sword keys now carry the reference's shoulder joint and both shoulders' rise and bearing, as the ranged keys do. The collar bones turn by the key (`TurnClavicle`). The elbow's swing is read on the reference's own shoulder–grip line (`ElbowSure`, 10 cm: an all but straight arm pulls less).
   - A key elbow is also searched only within `SwivelWindow` (35°) of where the elbow is shown.
6. **Second cut, start: the arm stood still, then ran after the clip.**
   - The reference's strikes start already moving; its montages are blended in. The second cut's grip leaves at 30 cm a frame, the thrust's tip at 21.
   - Handed over from a body at rest, the shown pose fell up to 86 cm (tip) behind. It stood still at 0.13 s and then caught up at 15 cm a frame of elbow.
   - First fix: an eased clock over the whole wind-up (6s³−8s⁴+3s⁵). It removed the stop, but ran up to 1.5 times the clip's pace exactly where the riposte flicks its blade: the tip at 65 cm a frame (reference 47), the riposte's scan 1.5 → 3.0.
   - Fix: `BodySwordMotion.EasedClock`.
     - The clock starts still and reaches the clip's own pace over 35 % of the wind-up (the least-jerk ramp).
     - It makes up the lost time (a sixth of the wind-up) from 15 % to 115 % of it. The making-up is weighted by how slowly the clip's whole body moves there: (M/(M+m))², where m is the clip's motion and M its median.
     - The motion counts the toes too (`MotionPoints`, 15 cm along each foot), so the time is not made up while a foot rolls.
     - After that it is the clip's own clock, with no lag.
   - The shape was chosen on the reference's own sticks, with the solver left out (`warp_*.py`, scratch), among fixed and speed-aware shapes. With it, every strike's, guard's and reload's change of acceleration stays within 0.9–1.4 times the reference's around the same time (the old clock 1.2–1.8).
   - The guard's raise (sword, bow, crossbow) and the bow and crossbow reloads use the same clock. Block reactions keep the clip's own clock (a hit starts at once); their hand-over from the guard eases them in (below).
7. **Crossbow shot and bow release: the body stood still for two frames, then kicked.** A change of source is handed over from a body at rest as a new motion: the shown pose runs on at its own pace for two steps, then chases the target. The shot goes on from the aim, the release from the draw's hold.
   - Crossbow grip: 0, 2, 5, 2 cm a frame (reference 5, 4, 1); the elbow's change of acceleration 3.6 times the reference's largest in the clip.
   - Fix: `PoseHandOver.Step(..., start)` hands a source over from its own start. The shown pose takes the source's pace at once, and only the start's difference to the shown pose dies away. `BodyRangedMotion` passes the release's and the shot's first pose.
8. **Guard lowered (sword, bow, crossbow): the body stood still for two frames, then ran after the clip.** The reference's lowering starts at full pace, as its raise does (the sword's blade turning 22° a frame at once).
   - Sword: the right hand's turn 0, 0, 2, 15, 32, 40, 25° a frame against the reference's 22, 22, 22, 26, 23, 13.
   - Bow: the right hand's turn ran 8, 10° a frame and stopped at 1 in a frame where the reference's eases 7, 2, 1.
   - Fix: the lowering has its own `EasedClock` too (`LowerClock`, over `GuardLowerSeconds` and the bow's and crossbow's lowering lengths). The lowering lasts until that clock reaches its end.
   - Now, in degrees a frame:
     - sword: 1, 11, 20, 24, 29, 26, 14, 7, 4 (one rise and fall, four frames after the reference's);
     - bow: 6, 10, 10, 21, 21, 16, 16, 11, 8 (the hold at 10 is the reference's own: 14, 9, 12, 21);
     - crossbow: 2, 21, 45, 50, 35, 18, 5 (reference 52, 54, 44, 23, 10).
9. **Riposte, the free left elbow.** The elbow is kept from crossing in front of the chest. Searched in 5-degree steps from the key's elbow, it went out and back by a step (7, −6, 4° a frame). Where the key crossed the limit, it left the key by 22° within a frame.
   - Fix: the edge of what fits is bisected, and the bend's share across the chest is eased into its limit (`FreeElbowAcross` 0.25, tanh over `FreeElbowEase` 0.4). The swing that gives the eased share is solved for directly.
   - Now there is no step: the elbow moves 3, 6, 7, 8, 4.5, 5, 4, 1.4 cm a frame (reference 6, 6, 4, 2.5, 2, 2, 2, 2).
   - Its path still bends 50° at 0.23 s, where the reference's own left hand stops from 13 to 5 cm a frame. The key's elbow, read from our shoulder, crosses the chest there: its share is −0.64, ours is held at −0.24.
10. **Every ankle stopped at the end of its range.** It was clamped, about the shin × up (an axis that is none for an upright shin). It is now eased into its ends (`EaseIntoRange`, as the wrist's and the forearm's), turning the foot in the plane of the shin and the toes.
   - Turning the foot about its own side axis instead was tried. It turned the guard's right toes further from the reference's heading (24° against 36; the plane gives 30) and was dropped.

Not changed, by decision:
- **Block reactions keep a smooth start.** The reference's block clips start at full pace (the heavy block's elbow 19 cm a frame in the first frame). Its montages blend them in, linearly over 0.15 s:
  - `AM_ArmingSword_Block_Heavy` and `_Mid`: `BlendIn.BlendTime` 0.15;
  - the riposte: 0.2;
  - the second cut: the default 0.25.
  These were decoded from the montage exports on D:. Ours hands over along the least-jerk curve (the elbow 0.1, 0.5, 4, 11, 13, 15, 11.5, 8 cm a frame): one rise and fall, peaking about two frames later than the blended reference would. The scan flags it only against the raw clip.
- **The thrust's lunge turns the fist.**
  - At 0.60–0.70 s the key's hand asks for 76–84° of wrist bend towards the little finger. The reference's wrist bends 70°; ours stops at 38 (anatomy).
  - The handle shifts in the fist instead (`CantShiftFor`, 20 → 40 → 64 → 68°), so the blade stays on the key's line. The fist turns 23 and 28° a frame against the reference's 6 and 4.
  - Arm and blade match the reference's pace (elbow 33 cm a frame, reference 35).
  - Spreading the shift over more frames leaves the blade off the key's line by up to 14° and then catching up, which is the blade jerk fixed on 6 December. Left as it is, to review on video.
- **The riposte's fist turns on its handle at 0.20–0.33 s.**
  - The key's hand asks for up to 35° of wrist bend towards the thumb, rising 15° a frame. Ours has 18, and the handle's shift 15 more.
  - The fist turns 34, 41, 22, 27, 25° a frame (reference 24, 17, 17, 13, 6) while the blade eases 28, 34, 21, 10, 3. The easing of the shift's corners (item 1) did not change it.
  - The same mechanism shows at the start of the second cut: the fist 9, 20, 13, 33° a frame, the blade 10, 19, 25, 30.
- **The riposte's stepping right foot slides on its toes.**
  - Its toes move 1.6, 3.8, 2.3 cm a frame at 0.27–0.33 s, where the reference's stay within 1. The reference's ball of the foot moves 1.8 cm while its heel rises; ours moves 7.9.
  - Cause: our foot's proportions. Ankle to ball is 15.3 cm against the reference's 19.6. Over 0.23–0.33 s the key brings the ankle as far: 8.4 cm forward and 6 cm up (reference 7.8 and 3.7). Keeping our ball still would need the toes 76° down; the ankle's range gives 50.
  - The reference's foot turn, applied to our differently set foot, also swings our toes 26° sideways and back (reference 8).
  - Fix proposed: a heel lift placed from the ball, with the ankle derived from the ball while the heel is up.
  - The ankle also follows the clock's catch-up through the step: 4.9 cm a frame against the reference's 3.7. A per-point weighting of the clock did not reduce it offline.

Result: a scan of every clip against the reference at the same time, giving the worst ratio. "Before" is the first scan of 7 December, taken after the 0.87 s fix's first version.
- Sword:
  - ready 0;
  - first cut 1.4 → 1.2;
  - second cut 3.0 → 1.5 (its tail at 1.27 s, 8 cm against 3);
  - thrust 3.1 → 2.4 (the lunge's fist, above);
  - riposte 1.5 → 2.2 (its fist on the handle, above; the fist's shift came with item 1);
  - guard 2.0 → 1.3;
  - blocks: weak 1.0 → 0, mid 0, heavy 0 → 1.8 (the smooth start, above);
  - parried 1.6 → 1.3.
- Bow: idle 0; shot 1.5 → 1.3; reload 4.0 → 1.1; guard 3.2 → 1.4; blocks 0, 0, 1.7 (unchanged).
- Crossbow:
  - idle 0;
  - shot 1.5 → 0;
  - reload 0 → 1.2: from rest, the elbow takes the reference's opening flick (26, 21, 2 cm a frame) as 12, 32, 10;
  - guard 1.6 → 1.2;
  - blocks 0, 0, 1.1 (unchanged).

Motion QA (`Tools/DarkerReference/motion_qa.py --ref`, on the final export against `D:/DarkAndDarker-study/Player/<Weapon>/bones`; reports in scratch):
- sword: 0 findings in the body;
- bow: 0 findings in the body;
- crossbow: 1 finding, the reload at 0.133 s. The right hand turns 49° a frame about the forearm (threshold 45), and the elbow moves 1, 12, 32, 10 cm a frame.
  - This is the reference's own opening flick: its hand turns 27, 40, 26° a frame and its elbow moves 26, 21, 2 cm a frame in the first 0.1 s, which the tool counts as the edge.
  - The eased clock starts it from rest 0.1 s later. Offline, the clock alone gives the elbow 7, 17, 22, 3 cm a frame, so the solver adds the last third. Open, not shown to the owner as fixed.
  - The guard's two hand turns of 45 and 48° a frame at 2.13–2.17 s are the reference's too.

Video (`Logs/review/class-model-clips/`, exported with the final code): `warrior_arming_sword.mp4`, `archer_bow.mp4`, `archer_crossbow.mp4`. Checked frame by frame:
- the thrust after the lunge (frames 232–249);
- the riposte's wind-up and cut (298–315);
- the sword guard's lowering (428–439).

Runs:
- Hands PASS with every export; the final one is `Logs/runs/20261207-054132-532` (DakaDaka_ci).
- The anatomy audit ran to its end on DakaDaka_ci (40 subjects, 86 minutes; `Logs/review/anatomy-audit/report.md`). Every body frame still carries a fault: the upper arms through the head part, as on 6 December.
- `Logs/runs/20261207-054507-599` (ci2), EditMode `Emberdelve.Tests.Visual` on the final code: 371 tests, 12 failed. These are the same 12 as `20261207-000400-764`:
  - `AnatomyRangeTests` ×3;
  - `EnemyVisualQuaterniusTests` ×5;
  - `FirstPersonSwingTests` `Swing_Spin`;
  - `WeaponViewModelTests` ×3.
  `BodiesTurnTheirHandsWithoutFlips` passes.
- Not run: Visual, SweptMelee, NetCombat.

### Audit and mirrors

- The first audit with the low-poly bodies stopped on its first subject: `IndexOutOfRangeException` in `EmberdelveBodyContacts` (a vertex's main bone index past its renderer's bones). The parts files and the saved prefabs agree (every index inside its part's bone list, the serialized bone counts equal), so the renderer is not identified yet. The contact builder now names it in the log and leaves it out (the coverage line counts it) instead of stopping the audit.
- The three older audits on ci2, ci3 and review (pre-fix code, started 04:56–05:08) had not finished a subject after two hours at one core each; stopped. All four mirrors then held stale `Temp/UnityLockfile` files that no process held (DakaDaka_ci's from the stopped audit).
- Why the locks kept appearing: Unity deletes its lock only when it exits with code 0. A batch method that throws (exit 1), a crash or a stopped run leaves the file, and the guard refused on its mere existence. Owner decision, 6 Dec: `Assert-MirrorIdle` (`Tools/MirrorGuard.ps1`) now removes a lock that no process holds (an exclusive open succeeds) when no Unity has the mirror open; a held lock still refuses and stays. `Tools/tests/test_mirror_guard.py` 10/10, including a real held file; checked on a live batch run (its lock reads as held). Long jobs run on one mirror at a time.

The bow's limbs do not coincide although the hands, the grip and the string do: our hollow bow is shorter than the reference's longbow (at full draw its limb tips stand 20–30 cm inside the reference's). Weapon model size, not motion; the owner decides whether the bow grows.

Not verified yet (needs a mirror): the re-exported sticks with the riposte/thrust keys and the exporter fixes, the anatomy audit on the new code and bodies, the model videos, Visual, SweptMelee, EditMode `Emberdelve.Tests.Visual` (with `AnatomyRangeTests`), NetCombat.

## 11. Camera at the eyes, the bow's string hand, the arrow on the sight (8 December 2026, uncommitted)

The owner asked: what happens to the fingers when shooting the bow, why the camera leaves the head when looking down, why the hood shows in first person; shift the bow so the nocked arrow points at the screen centre in both views, and bind the camera rigidly to the eyes. Summary and test runs: [CURRENT_WORK](../Docs/CURRENT_WORK.md).

### Camera

- **Reference (section 1, decoded and measured):** the first-person camera is the body's `camera` bone. It translates with the animated upper body and never rotates.
- **Ours now:** the camera stands at the posed body's eyes every frame. `BodyFirstPersonView.EyeInHead` measures the eye bones' midpoint plus the eye surface in the head's frame at bind, or falls back to the class eye height. The camera turns only with the aim. The earlier limit on how far the camera may follow the head was removed.
- **Measured** (`body-side-video-20261208-r3`): 0.000 cm from the eyes over 823 frames in both views, at pitch +70 (down), +35, 0 and -50.
- **Head wear:** in first person a part carrying at least half its skin weight on the head is drawn as shadow only. This covers the Archer's hood (0.60) and the Warrior's great helm (0.91).

### String hand (reference longbow montages, measured)

`Tools/DarkerReference/finger_keys.py` poses the reference body (`SK_DC_PC_Male_Body`) with each montage's own animation at 30 Hz. For every finger it measures three signed bends in the plane across the knuckle line, towards the palm:
- knuckle: the wrist-to-knuckle line against the first segment;
- middle: the first segment against the second;
- end: the second segment against the end bone's turn.

| Table | Source |
|---|---|
| `StringReady` | `AS_Longbow_Stand_Idle`, first frame |
| `StringDraw` | `AM_Longbow_Stand_Attack` 0–2.0 s (phase = charge) |
| `StringRelease` | `AM_Longbow_Stand_Attack` 3.467 s to the end (phase over 0.926 s) |
| `StringReload` | `AM_Longbow_Reload` 0–2.5 s, then back to ready |
| `StringGuardRaise` / `StringGuardLower` | `AM_Longbow_Guard` 0–0.4 s / 1.567 s to the end |
| `StringBlockWeak` / `Mid` / `Heavy` | `AM_Longbow_Block_*` from the hit pose |

- **Full draw (reference):** the index finger is straight at the knuckle and bent 49° and 73° beyond it. The middle finger is bent 50°, 79° and 56°. The ring and little fingers curl into the palm (84/68/78 and 93/73/59).
- **After the shot:** the fingers open over about 0.3 s. The fastest change is 10.7° per 1/30 s.
- **Ours:** `RemoteWeaponPresentation.BendRightFingers` turns each segment from its knuckle's line by the summed bend. The end segment, which has no tip bone in our rig, turns by its own bend about the knuckle line. The tables hand over with the pose's blend. The little finger's knuckle is held to 90° by the joint limits (the reference reaches 92.5°).
- **Measured against the reference** (r3):
  - Mean 0.6–0.8° per state.
  - Worst joint: 4.3° in ready and release. In the draw, 16.6°: the index end joint 0.06 s into the hand-over blend (mean 1.8°).
  - Fastest change: 12.8° per frame.
  - First against third person at the same charge: 0.10° apart.

### Arrow on the sight

- **The problem:** the reference's hold puts the arrow beside the line of sight, so in our first person the nocked arrow pointed off the screen centre.
- **The rule:** a line is drawn through the centre of the view exactly when it lies in one plane with the view's axis. The sideways shift (along the view's right) that achieves this is solved from the posed eyes, the view's heading and the arrow's line on the string.
- **The solve:** it runs only while the arrow is on the string and the view's right makes up at least half of the plane's normal. Otherwise the last value is kept. The shown shift follows at most 0.4 m/s and is weighted by how far the bow is raised.
- **Every body gets it**, so third person shows the same pose.
- **Measured:**
  - The shift is 4.7–5.3 cm to the left.
  - At full draw the arrow's line passes 1.4 px from the centre of 1280×720 level and 1.5 px looking down.
  - The largest shift change is 1.25 cm per frame. Recording r2 had a 13 cm jump in one frame as the bow came down; this jump also turned the bow hand 64° and failed `BodiesTurnTheirHandsWithoutFlips`, which passes again.
  - First against third person, same draw: 0.09 cm apart.
  - The first draw after a spawn eases in from zero (2.3 cm apart from a body that had already shot).
- **The owner's extra 7 cm (8 December, after recording r3):** the aimed bow stands a further 7 cm left (`AimBowLeft`), weighted by the raise, on every body.
  - Recording r4: the shift at full draw is -11.7 to -12.3 cm.
  - The arrow's line now passes 30 px from the screen centre (32 px looking down). It still runs close to the centre, because the arrow is nearly parallel to the sight.
  - First and third person stay the same pose: finger joints 0.10° apart, and `BodiesTurnTheirHandsWithoutFlips` passes (`Logs/runs/20261208-044320-250`).
- **Back 5 cm right and canted 45° left (owner, 8 December, after recording r4):** the extra shift is now 2 cm (`AimBowLeft`).
  - The aimed bow is turned 45° with its top to the left (`AimBowCant`), about the arrow's line through the nock, weighted by the raise. The arrow keeps its line, and the hands, elbows and arrows turn with the bow.
  - Recording r5: the arrow line passes 10.7 px from the centre (11.6 px looking down). On screen the bow leans 34° top-left: the reference's full-draw hold already tilts it 11° top-right.
  - The bow hand keeps its place in the bow's frame within 1 cm, so the grip holds.
  - This is our change for the owner, not the reference's hold.
  - The owner kept it after r5: 45° from the hold (34° on screen), not 45° on screen.
- **Straight bow arm (owner, 8 December, after recording r5):** "the hand that holds the bow must be straight (not bent at the elbow) while drawing and shooting".
  - Measured: the reference's bow elbow is bent 46–50° from the full draw to the shot and 26° at the release (`AM_Longbow_Stand_Attack` 2.0–3.43 s and 3.47 s, from `S/Longbow/bones/AM_Longbow_Stand_Attack.json`; shoulder to wrist 49.9 of 54.4 cm). It bends 60–86° while the bow is raised.
  - Measured from our keys: the reference raises its bow over 0.45–0.8 of the draw and pulls the string over 0.7–0.9 (`BodyRangedMotion.Keys.cs` `BowDraw`).
  - Ours: the bow, both hands and the arrows move along the arrow's line until the bow arm is an arm's length, the elbow at 5° (`StraightBowArm`), fully from 75% of the raise, in the draw and the release. The arrow keeps its line and its place on the sight; the string hand's anchor goes about 9 cm ahead with the bow.
  - This is our change for the owner, not the reference's hold. Recording r6 (raise-weighted): bow elbow 7.0–7.2° at full straightening in both views, grip unchanged.
