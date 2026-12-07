# Dark and Darker mob and melee combat reference: 5 December 2026

The user asked for a detailed study of how the original builds its mobs: models, animations, hitboxes, and attack, block and parry timing. The study's purpose is for us to author our own low-poly mobs and animations that line up with their hitboxes in the same way. This report records verified facts, our own measurements, and the adaptation we intend.

**Boundary.** The exported meshes, clips and JSON stay on D: as reference only. Nothing from them is imported into the project, retraced, retargeted or copied. We take proportions, hitbox layout, timing and mechanics, and we author original low-poly geometry and motion. This follows the [asset sources rule](../Docs/ASSET_PLAN.md#asset-sources-and-usage-rights) and the [low-poly anatomy standard](../Docs/AI-Pipeline/ASSET_STANDARDS.md#realistic-low-poly-and-anatomy).

**Labels.** *Decoded* means read directly from the game's data. *Measured* means computed by our tools from the decoded meshes, clips and sockets. *Inference* means our interpretation, which the data does not state.

## Sources

| Prefix | Path | What it holds |
|---|---|---|
| **E** | `D:/DarkAndDarker-tools/FModel-nov-2026/app/Output/Exports/DungeonCrawler/Content/DungeonCrawler/` | FModel 4.4.4.0 export of the installed Steam client (`…/Dark and Darker/DungeonCrawler/Content/Paks`, UE 5.8 packages, not encrypted; mappings from our own `usmap_writer.py`). Meshes `.psk`, clips `.psa`, property JSON. Covers `Characters/Monster`, `Characters/Player` (105 psk, 1042 psa, 1303 json) and `Item/Weapon` (491 psk, 283 pskx, 2219 psa, 6179 json). 97 exports failed, all blend spaces. |
| **V** | `D:/DarkAndDarker-decoded/pakchunk500-Windows/DungeonCrawler/Content/DungeonCrawler/` | Our own decoder's JSON (constants, MeleeAttack data, monster stats). See [Tools/DarkerReference/README.md](../Tools/DarkerReference/README.md). |
| **S** | `D:/DarkAndDarker-study/` | Our measurements. Each mob has a `<Mob>/study.md` and `study.json`. `_all_mobs.json` holds the batch over 131 mob folders, and `SkeletonAxeman/hitbox_attack_sheet.png` is the visual check. |

Tools are in `Tools/DarkerReference/`:

- `mob_study.py` measures one mob.
- `mob_overlay.py` writes OBJ overlays.
- `render_overlay_blender.py` renders those overlays.
- `usmap_writer.py` writes the mappings file.

The README section "Models, animations and hitboxes (FModel export)" lists the commands and the export conventions. Two conventions matter most:

- **Measured: the ActorX export is mirrored.** Y is negated and bone quaternions are conjugated. Shapes read from JSON need the `mirror_quat` placement to land on the skin: it covers 92% of the skin, against 84% unmirrored.
- **Measured: socket positions agree.** Positions computed from JSON with that placement match the psk socket bones exactly.

## 1. Three collision layers per character (decoded)

1. **Movement capsule** (`CapsuleComponent`).
   - Player: radius 40 cm, half height 93 cm. Mesh offset (0, 0, −97), rotated −90° in yaw. Source: `E/Characters/Player/…/BP_PlayerCharacter.json`.
   - Most monster blueprints inherit the capsule. Only 2 of 131 override it.
2. **Damage hitboxes.** These are `BP_DCHitBox_C` components (native `DCHitBoxComponent`, a `BoxComponent`).
   - Each box uses collision profile `HitBox`. It ignores every channel except the custom `Hit` channel, which it overlaps.
   - Each box is attached to a bone through `SCS_Node.AttachToName`.
   - `BoxExtent` is a half extent, multiplied by `RelativeScale3D`.
   - Each box carries an `EHitBoxType`: 0 None, 1 Head, 2 Body, 3 Arm, 4 Leg, 5 Hand, 6 Foot, 7 Custom.
3. **Physics bodies** (`PhysicsAsset`). These are for ragdoll and physics only, separate from damage.

**Damage multipliers (decoded).** Source: `V/Data/Generated/V2/Constant/Constant/Id_Constant_Hitbox_*.json`.

| Type | Damage % |
|---|---|
| Head | 150 |
| Body | 100 |
| None | 100 |
| Arm | 80 |
| Hand | 70 |
| Leg | 60 |
| Foot | 50 |

- `Hitbox_Default` has no value.
- The constant `HitboxState_Defending` is 0.9. Its use is native code and not decoded.

**Player boxes (decoded sizes, measured coverage).** Sizes are full sizes in the bone frame, with X along the bone. Source: `S/Player/study.md`.

| Box | Bone | Size (cm) | Offset along the bone (X, cm) |
|---|---|---|---|
| Head | head | 30×20×20 | 5 |
| Body ×3 | spine_01, spine_02, spine_03 | 32×24×32 each | 0 |
| Arm | upperarm | 40×16×16 | 15 |
| Arm | lowerarm | 32×8×8 | 10 |
| Hand | hand | 8×8×8 | 5 |
| Leg | thigh | 32×16×16 | 20 |
| Leg | calf | 56×16×16 | 20 |
| Foot | foot | 8×24×16 | 10, also −10 on Y |

Only 56% of the body vertices fall inside any box. Thighs, forearms, pelvis and feet are largely uncovered. The boxes are deliberately smaller than the silhouette. *Inference:* the gaps are intentional, so that grazing hits miss.

**Pilot mob: SkeletonAxeman.** Height 186.6 cm, 32,258 triangles, 133 bones. Source: `S/SkeletonAxeman/study.md`, verified visually in `hitbox_attack_sheet.png`. It has 10 boxes:

| Box | Bone | Size (cm) |
|---|---|---|
| Head | head (offset +5) | 20³ |
| Body | spine_02 | 64×20×32 |
| Arm and Hand | upper and lower arms | 40×6×6 |
| Leg | thighs | 50×8×8 |
| "Foot" | calves | 50×8×8 |

The boxes cover 78% of the body vertices. Head and jaw, pelvis, neck and feet are uncovered.

**Statistics over all mobs (measured).** Source: `S/_all_mobs.json`.

- 131 mob folders. 104 define hitboxes in their own SCS; the other 27 (mostly fire, ice and pirate variants) define none there. *Inference:* those inherit their boxes from a parent class we did not resolve.
- Hitbox count: median 10 (p10 2, p90 18).
- Body vertices inside any box: median 65% (p10 41%, p90 91%).
- Bipeds 150–230 cm tall (37 mobs): median 11 boxes, 73% coverage.
- Longest box side as a fraction of mob height, for humanoids: head 0.16, body 0.30, arm 0.20, leg 0.26.
- Types used: Leg 314, Body 205, Arm 199, Foot 170, Hand 143, Head 109, Custom 22. Another 86 boxes keep the class-default type, which is not decoded.
- 19 boxes have type Head on a non-head bone. Examples are Abomination `hand_r`, shark dorsal fins and `PirateSwordman spine_05`. These are decoded as they are; we do not know whether they are intended.

**Adaptation.**

- Give every mob the same three layers: a movement capsule, typed bone-attached damage boxes on a dedicated hit layer, and an optional ragdoll set.
- Damage boxes follow bones, not the mesh. Author them in each bone's frame, with X along the bone.
- Size the boxes slightly inside the silhouette, aiming for 65–80% vertex coverage, and keep the head box small.
- Use the multiplier table as a starting point, not as a match claim.

## 2. How weapons hit: sockets swept during hit windows

### Collision sockets (decoded)

- Sockets are named `CS_<part>?Ch=<channel>?Tag=<hit tag>_<n>` and sit on the weapon or limb bones.
- Some names are longer than 64 characters. These exist in full only in the skeleton JSON, because `.psk` truncates bone names.
- Monster sockets usually sit on `weapon_r` or on the limb itself (claws, jaws, tails).
- **Arming sword** (`E/Item/Weapon/…/ArmingSword`):
  - `Hit.01` covers the outer blade, 40–82 cm from the grip. It uses damage effect `ExecDamageWeaponRatio` 1000.
  - `Hit.02` covers the inner blade, 12–38 cm from the grip, at 900.
- **Player arm sockets** sit every 2–3 cm along upperarm and lowerarm, on channel `Event.Attack.Collision.On.Stuck.Primary/Secondary`.
  - Their event fires about 0.13 s before `Collision.On`.
  - *Inference:* this is a wall check that stops a swing started inside geometry.
- **SkeletonWarlord sockets** carry `?Req=State.ActorStatus.Buff.Monster.SkeletonWarlord.LvN`, on levels 1–50.
  - Each level adds 3 sockets, 15 cm further out along the blade, from 95–105 cm up to 800–810 cm.
  - Its blueprint lists these tags in `Gameplay Tag Lv Apply`.
  - So the blade's hit reach grows with a buff. Our tracks count only the sockets that have no `Req`.

### Hit window (decoded)

- A `DCAnimNotify_SendGameplayEventTagsToSelf` notify state with:
  - `BeginEventTag = Event.Attack.Collision.On[.01/.02]`
  - `EndEventTag = Event.Attack.Collision.Off`
  - optional `EventTag = Event.Attack.Hit[.0x]`
- While the window is open, the sockets whose `Ch` matches the tag are traced.
- `DCGATA_LineCollision` traces lines between socket positions from frame to frame. The socket's `Tag` selects the damage effect.
- Trail notifies are cosmetic and are not hit windows.

### Damage and impact (decoded)

- Example: `GA_SkeletonAxeman_Attack1` deals `ExecDamageWeaponRatio` 1500 with `ExecImpactPower` 5, tagged `Type.Damage.Demolition` and `Type.Damage.Melee`.
- Impact power is compared with the target's `ImpactResistance` and `ImpactEndurance`. The comparison is native code and not decoded.

### Hit-stop and stuck (decoded)

Source: `V/Data/Generated/V2/MeleeAttack/MeleeAttack/*.json`, 196 assets.

- **Hit-stop on a successful hit.** `HitPlayRate` is most often 0.08, with a range of 0.05–0.15. `HitPlayRateDuration` is most often 0.22 s; other common values are 0.25, 0.12 and 0.2.
  - Example: the arming sword's Attack01 plays at 0.08× for 0.22 s.
- **Static object stuck.** On hitting a wall the animation plays at −0.1 (backwards) for 0.1 s, then blends out over 0.6 s. 178 assets use this.
- **Shield stuck** has weak, mid and heavy durations, usually 0.3 s, and 0.5 s for heavy weapons. Most assets leave the play rate at the class default, which is not decoded.
- **Monsters** mostly use `Id_MeleeAttack_GA_MonsterCantStuck`:
  - hit-stop at 0.15× for 0.12 s
  - `CanStuckByShield = false`
  - when blocked, the animation runs at −0.3 for 0.3 s with a 1.0 s blend-out
- **Combo damage.** `DamageRatio` per combo step is commonly 1.05, then 1.1, with 1.5 for special attacks. `ParryRiposteDamageRatio` is 1.5 or 1.75.
- **Combo input.** `Id_Constant_PlayerMeleeAttackComboInputQueueTime` is 0.2 s.

**Adaptation.**

- Put typed sockets along each weapon edge and along claws.
- Open hit windows with animation events, not with collider toggles. Each physics step, sweep segments between the previous and current socket positions.
- Inner and outer blade zones can carry different damage.
- Add a short hit-stop on a successful hit (play rate about 0.08 for about 0.2 s), and a bounce-back on walls.
- The server decides the hit, as before. The animation events only state when to sweep.

## 3. Attack timing (measured)

Wind-up is montage time until the window opens. Active is the window length. Recovery is time from the window's close to the montage end. Montage time maps to clip time per segment, through StartPos, AnimStartTime and play rate.

| Set | Attacks | Wind-up (median, p10–p90) | Active | Recovery | Montage | Reach from the root during the window | Lunge at window close |
|---|---|---|---|---|---|---|---|
| All mobs | 403 | 0.96 s (0.57–1.93) | 0.28 s (0.17–0.76) | 1.49 s (0.84–2.48) | 2.88 s (1.97–4.3) | 178 cm, 0.86 × height | — |
| Bipeds 150–230 cm (25 mobs) | 121 | 1.00 s (0.69–1.44) | 0.27 s (0.17–0.40) | 1.62 s (1.01–2.17) | 2.94 s | 160 cm (95–210), 0.83 × height | 91 cm (0–227) |

Per mob, medians over that mob's attacks:

| Mob | Height (cm) | Boxes | Coverage | Attacks | Wind-up (s) | Active (s) | Recovery (s) | Reach from root (cm) | Lunge (cm) |
|---|---|---|---|---|---|---|---|---|---|
| SkeletonFootman | 182 | 8 | 78% | 3 | 0.90 | 0.21 | 2.05 | 193 | 78 |
| SkeletonAxeman | 187 | 10 | 78% | 3 | 1.02 | 0.24 | 0.99 | 150 | 179 |
| SkeletonGuardman | 182 | 8 | 78% | 2 | 0.81 | 0.12 | 1.95 | 190 | 39 |
| SkeletonChampion | 192 | 9 | 80% | 6 | 0.91 | 0.36 | 1.64 | 183 | 90 |
| SkeletonWarlord | 202 | 10 | 85% | 16 | 1.39 | 0.27 | 1.73 | 182 | 215 |
| Zombie | 183 | 10 | 43% | 6 | 1.32 | 0.27 | 2.11 | 116 | 71 |
| Ghoul | 186 | 18 | 80% | 6 | 0.75 | 0.19 | 1.23 | 110 | 182 |
| Mummy | 184 | 10 | 65% | 8 | 1.40 | 0.23 | 1.90 | 107 | 76 |
| GoblinWarrior | 151 | 10 | 46% | 6 | 0.45 | 0.21 | 0.81 | 148 | 0 |
| DemonBerserker | 211 | 12 | 58% | 7 | 0.83 | 0.21 | 1.43 | 222 | 132 |
| LivingArmor | 232 | 15 | 95% | 8 | 0.93 | 0.26 | 1.83 | 168 | 103 |
| CaveTroll | 313 | 10 | 42% | 11 | 0.96 | 0.32 | 2.41 | 291 | 177 |
| Cyclops | 240 | 12 | 70% | 11 | 2.27 | 0.21 | 2.94 | 190 | 104 |

### SkeletonAxeman attacks

- **Attack1, overhead chop.** The window is 1.07–1.13 s, only 64 ms. The root lunges about 170 cm. Reach is 179 cm from the root and 351 cm from the start, at heights −2 to 216 cm.
- **Attack2, horizontal sweep.** The window is 0.80–1.04 s. The blade sweeps from −100° to +110° at 103–148 cm.
- **Attack3.** The first segment plays at 0.7 rate, and the blade sweeps from −158° to +113°.
- **Turning.** `RotationSpeed` is 7, 10 and 5 per attack (decoded). The mob keeps turning toward its target during the wind-up.
- **Root motion.** It lives in the clips (`bEnableRootMotion`), so lunges are authored motion, not code.

### Player, arming sword

Windows and notifies are decoded; reach is measured.

| Montage | Length | Window | Other notifies | Reach and path |
|---|---|---|---|---|
| Attack_01 | 1.80 s | 0.399–0.603 s (205 ms) | Stuck check 0.268, Transition 0.838, combo window close 1.13 | About 155 cm from the root, 49–234 cm high, diagonal from 19° to −37° |
| Attack_02 | 1.60 s | 0.400–0.557 s | — | About 153 cm, sweeping from about −29° to 59°; fastest socket 5.2k cm/s |
| Attack_03 (thrust, Pierce) | 1.97 s | 0.600–0.754 s | — | 151 cm, at 141–167 cm high |
| Riposte (Guard_Attack_01) | 1.60 s | 0.431–0.636 s | — | Damage ×1.5 |

**Montage notifies used for control (decoded):**

- `Event.Movement.Homing`
- `Event.Attack.Transition`, after which a new action may cancel the recovery
- `Event.Attack.SetNextAttack.*`
- `Event.Attack.ComboWindow.Close`
- `Event.Input.PrimaryAttack.Enable` and `Event.Input.SecondaryAttack.Enable`
- `Sound.Attack.Ignite`

**Adaptation.**

- Long, readable wind-ups (about 1 s for mobs), short active windows (0.15–0.3 s) and long recoveries are the punish window.
- Reach about 0.85 × the mob's height from the root, plus an authored lunge.
- Mobs keep turning toward the target during the wind-up and stop turning once the window opens.
- Our clips must reproduce the phase lengths, not the poses.

## 4. Block, parry, riposte and stagger

- **Guard (decoded).** The player's Guard montage runs 2.4 s, in sections PreLoop, Loop and End.
  - `Event.Item.ImpactGuard.Ready` fires 0.15 s in, so blocking works only after 0.15 s.
  - Secondary input is enabled at 0.316 s.
  - The heater shield's Guard is 2.5 s, with Ready at 0.15 s.
- **Block reactions (decoded).** `DCBlockReactionAbility` chooses a montage by impact strength: weak, mid or heavy.

  | Reaction | Length | Play rate | Shield blend-in |
  |---|---|---|---|
  | Block_Weak | 0.45 s | — | 0.05 s |
  | Block_Mid | 0.90 s | 1.11 | 0.10 s |
  | Block_Heavy | 1.30 s | 1.15 | 0.15 s |

  The rule that classifies a hit as weak, mid or heavy is native code and not decoded. *Inference:* it uses `ImpactPower` against `ImpactResistance` and `ImpactEndurance`.
- **Parry (decoded).**
  - `MontageToPlayOnParrying` plays Deflect (1.0 s) on the defender.
  - The attacker plays its `AnimationSet.DeflectedMontage`, which is 1.27 s for the arming sword.
  - `DCPlayerGuardAbility` waits for the deflect event, and `ItemActor` has `bUseGuardSurface` and `GuardSurfaceActivateTag`.
  - *Inference:* a parry is a weapon guard surface meeting the attacker's sockets inside a short window. The exact parry window is not decoded.
  - The riposte that follows deals ×1.5–1.75 (`ParryRiposteDamageRatio`).
  - The player also has a directional `BS_Blocked` set (`AS_Blocked_C/D/L/R/U`).
- **Shield slam (decoded).** The heater shield's Slam window is 0.292–0.531 s.
- **Mobs when hit (decoded).**
  - Most hit reactions are an additive clip in local space, for example `SM_SkeletonAxeman_Hit`, 1.03 s, `AAT_LocalSpaceBase`. It plays over the current motion and does not interrupt an attack.
  - Some mobs have a separate stagger ability, for example `GA_SkeletonFootmanStaggered` with a 1.81 s montage.
  - The shield skeleton (`SkeletonGuardman`) has a `CounterAttack` ability.
  - Mobs have no Deflect montages. Their melee data has `CanStuckByShield = false`, and the blocked reaction is the −0.3 play rate described above.
  - The Mimic is the only mob with Block montages.
- **Project invariant.** Our "shields never parry" rule matches the reference: shields block, and parry belongs to the weapon guard.

**Adaptation.**

- Guard with a 0.15 s arming delay.
- Block reactions in three strengths, selected by impact against resistance; our thresholds are our own design.
- Parry through a weapon surface, then Deflected on the attacker, then a riposte at ×1.5.
- Mob flinches as additive layers, with staggers reserved for heavy impact.

## 5. Model and low-poly guidance

- **Mesh budgets (measured).** The original mobs are high-poly: median 28,685 triangles and 147 bones; p10 is 3.0k triangles and 66 bones, p90 is 62.5k and 296. Our low-poly style needs far fewer triangles. We keep proportions and joint positions so that bone-attached boxes and sockets transfer.
- **Proportions.** Each `study.md` holds a table of height, pelvis and head height, shoulder width, and limb segment lengths. Use these as a proportion check, never as geometry.
- **Skeleton.** Most bipeds share the UE mannequin naming: `pelvis`, `spine_01–03`, `upperarm`, `lowerarm`, `hand`, `thigh`, `calf`, `foot`, `ball`, `weapon_r`. Hitboxes and sockets hang off these bones only. Twist bones carry a few extra Arm boxes.
- **Order of work.** Author the mesh first. Then the bone boxes, aiming for 65–80% coverage. Then the weapon sockets. Then the attack clips, keeping the phase timing above. Then check the box and sweep overlay in the same way as our SkeletonAxeman sheet.

## Limits

- **Not decoded:**
  - the native selection logic for weak, mid and heavy block reactions
  - the exact parry window and the guard-surface geometry rule
  - how `HitboxState_Defending` is used
  - how impact and poise are resolved
  - class-default values for null melee fields, such as the shield-stuck play rate
  - the default hitbox type for 86 boxes
  - the inherited hitboxes of 27 mobs
- **One mob is not tracked.** PirateSwiftBlade's 4 hit windows have no collision sockets in its skeleton, so we could not track them. It also has no hitboxes in its own SCS.
- **Reach needs context.**
  - Reach measured from the start position includes the root lunge.
  - Long creatures (centipede, stingray, giant spider) reach far beyond their height.
  - Use reach divided by height only for bipeds.
- **Blend spaces failed.** The 97 blend-space exports failed, so locomotion blend spaces are not studied.
- **Not reviewed in motion.** The measurements were not compared against gameplay recordings. All motion facts come from montage data and clip sampling.
- **FModel notes.** FModel downloaded `zlib-ng2.dll` on first start and contacts `api.fmodel.app`. Its Discord presence was set to Never.
