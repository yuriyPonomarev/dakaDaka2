# Dark and Darker reference decoder

Read-only tools that turn the local extracted game packages into JSON so system design can be checked against
decoded facts (AGENTS.md, "Required Dark and Darker reference"). Standard-library Python 3.10, no downloads.
The game executable is only read; nothing is run, injected or patched. Decoded output is game-derived: keep it
outside the repository and never copy assets from it into the project.

## Rebuild

```powershell
$tools = "Tools/DarkerReference"
$out   = "D:/DarkAndDarker-decoded"
python -I $tools/cityhash.py
python -I $tools/reflect_db.py "C:/Program Files (x86)/Steam/steamapps/common/Dark and Darker/DungeonCrawler/Binaries/Win64/DungeonCrawler.exe" "$out/schema_steam_0.18.161.json"
python -I $tools/reflect_db.py "C:/DarkAndDarkerTest/Dark and Darker Test/DungeonCrawler/Binaries/Win64/DungeonCrawler.exe" "$out/schema_test_0.17.153.json"
$schemas = "$out/schema_steam_0.18.161.json;$out/schema_test_0.17.153.json"
$root = "C:/Users/yrapa/Downloads/DarkAndDarker-extracted"
$c = "pakchunk500-Windows/DungeonCrawler/Content/DungeonCrawler"
python -I $tools/zen_decode.py $schemas $out $root "$c/Data/Generated/V2/**/*.uheader" "$c/Item/**/AM_*.uheader" "$c/Item/**/GA_*.uheader" "$c/Projectile/**/*.uheader" "$c/Data/GameplayAbility/**/*.uheader"
python -I $tools/weapon_sheet.py $out ArmingSword RecurveBow
python -I $tools/montage_summary.py "$out/$c/Item/Weapon/ArmingSword"
```

`zen_decode.py <schemas> - <file.uheader>` prints one package. Patch chunks (`*_0_P`) override base chunks; decode
the patch path when a file exists in both.

## How it works

- Cooked properties are "unversioned": a header of (skip, count) fragments selects indices in the class's property
  list, values follow without names. Order: the class's own properties, then each parent's.
- `reflect_db.py` finds every `FClassParams` in the executable, reads its property array, names the class from the
  UTF-16 literals of its registration function and links the parent through the dependency singleton. Structs and
  enums are resolved through the function pointers stored in the property parameters.
- Exports name their class by a hash of `/Script/<Module>.<Class>` (CityHash64, `cityhash.py`).
- A Blueprint default object is decoded with the first native class in its parent chain (followed across packages).

## Limits

- The extraction was cooked by a build between the two installed executables. A table can therefore fail with both
  schemas; the decoder reports it (`error` / `tail`) instead of guessing. After a game update rebuild the schema
  from the new executable and keep the older one in the list.
- Blueprint graphs, native code, Blueprint-added variables, C++ constructor defaults and animation tracks are not
  decoded. Montage notifies (events with times) are.
- An export is trusted only when its bytes are consumed exactly. Sub-objects usually end with `tail 4`; their
  listed properties are still correct, but check a surprising value against a second asset.

## Models, animations and hitboxes (FModel export)

Meshes, skeletons and animation tracks are not decoded by `zen_decode.py`. They are exported read-only from the
installed Steam client with FModel (CUE4Parse) and studied with the scripts below. Export output stays on D:.

- FModel 4.4.4.0: `D:/DarkAndDarker-tools/FModel-nov-2026/app/FModel.exe`. Game directory: the Steam install.
  UE version `GAME_UE5_8` (the executable says UE 5.8; `GAME_UE5_4` fails on name batches). The `.utoc` files are not
  encrypted. Mappings: generated from our own schema, no third-party `.usmap`. Discord Rich Presence: `Never`.
  FModel downloads `zlib-ng2.dll` on first start and reads news from `api.fmodel.app`.
- Export formats: ActorX (`.psk` with the skeleton and sockets, `.psa` per clip) plus property JSON. Blend spaces
  have no ActorX export (their JSON exports).

```powershell
$tools = "Tools/DarkerReference"
$exp   = "D:/DarkAndDarker-tools/FModel-nov-2026/app/Output/Exports/DungeonCrawler/Content/DungeonCrawler"
python -I $tools/usmap_writer.py D:/DarkAndDarker-decoded/schema_steam_2026120409.json D:/DarkAndDarker-tools/mappings/DungeonCrawler_2026120409.usmap
python -I $tools/mob_study.py $exp Characters/Monster/Skeleton/SkeletonAxeman D:/DarkAndDarker-study --data D:/DarkAndDarker-decoded
python -I $tools/mob_overlay.py $exp Characters/Monster/Skeleton/SkeletonAxeman D:/DarkAndDarker-study
& "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe" -b --python $tools/render_overlay_blender.py -- D:/DarkAndDarker-study/SkeletonAxeman/overlay D:/DarkAndDarker-study/SkeletonAxeman/study.json
```

`mob_study.py` writes `study.md`/`study.json`: proportions, movement capsule and AI distances, damage hitboxes
(`BP_DCHitBox` components) and how much of the skin they cover, physics bodies, collision sockets, every montage's
notifies, and for each hit window where the weapon's collision sockets are (reach, height, sweep, root lunge, speed).
`mob_overlay.py` writes OBJs of the skinned mesh, hitboxes and the swept weapon surface; the Blender script renders
front, side and top views.

Measured conventions (checked by fit, reported in every study):

- FModel's ActorX output is mirrored across the XZ plane. Bone rotations are conjugated (all bones); shapes placed
  from JSON (physics bodies, hitboxes) need their Y offset negated and their rotation mirrored. With that, physics
  bodies cover 92% of the skin they belong to, against 84% unmirrored.
- Montage time maps to clip time per segment (`StartPos`, `AnimStartTime`, `AnimPlayRate`); clips are sampled with
  interpolation.
- Hit windows are `DCAnimNotify_SendGameplayEventTagsToSelf` states whose `BeginEventTag` is
  `Event.Attack.Collision.On`. Trail notifies name the same sockets but are effects.
- Collision sockets are `CS_<part>?Ch=<channel>?Tag=<hit tag>?Req=<state tag>_<n>`. Full names come from the
  skeleton JSON (the `.psk` cuts bone names at 64 characters). A window drives the sockets whose `Ch` equals its
  `BeginEventTag` or a child tag. Sockets with `Req=` only count while the owner has that state (SkeletonWarlord's
  blade grows 15 cm per level buff), so attack tracks leave them out and `study.md` lists them separately.

Findings and adaptation: [Tasks/DARKER_MOB_COMBAT_REFERENCE_20261205.md](../../Tasks/DARKER_MOB_COMBAT_REFERENCE_20261205.md).

### Player first-person study

`player_fp_study.py <export root> <weapon folder> <out> [--attach weapon_r|weapon_l]` plays each of a weapon's
montages on the player body at 30 Hz with the camera on the `camera` bone (106° horizontal) and writes
`<out>/Player/<weapon>/fp_study.{md,json}`: grip, tip, hands and elbows in the aim frame and on screen, blade direction,
camera translation and rotation per phase. The ShortSword needs `--attach weapon_l` (an off-hand weapon there).
`compare_fp.py <study root> <out>` sets it against `our_fp_motion.py`, a Python port of our swing presentation as of
5 December 2026 (rerun or update the port after changing `SwingMotion`, `SwingPatternData` or
`FirstPersonArmsDriver.CutBlend`). It needs numpy from the user site, so run it without `-I`.

Findings: [Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md](../../Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md).

## Animation inventory, timing cards and motion QA

Rules and skills: [reference animation rules](../../Docs/Art/REFERENCE_ANIMATION_RULES.md) (owner request, 7 December 2026).
Output stays on D: under `D:/DarkAndDarker-study/AnimInventory/`.

- `anim_inventory.py scan <export root> <montages.json>` reads every montage and sequence under the export.
  It records slots, segments with play rates, sections, blend times, hit windows and the control notifies
  (transition, combo close, input enables, stuck, guard ready, equip/sheath, homing, trail). The 7 December run
  found 2,039 montages and 3,041 sequences. `anim_inventory.py report <montages.json> <inventory.md>` writes the
  cross-weapon and cross-mob summary.
- `timing_card.py <export root> <folder> [--inventory montages.json] [--out card.md]` writes one weapon's or mob's
  card (`Item/Weapon/<Weapon>` or `Characters/Monster/.../<Mob>`). The card has:
  - per-montage phases and marks;
  - the check against the shared block/deflect template;
  - attacks without a transition mark;
  - the folder's place among all attacks.

  Skill: `.agents/skills/dakadaka-reference-timing`.
- `motion_qa.py <track dir or files> [--ref <reference bones dir>] [--out report.md]` checks stick tracks (the
  `player_bones.py` schema) for:
  - hand flips about the forearm (`--flip 45` deg per 30 Hz frame; frames with a near-straight elbow are skipped);
  - out-and-back blade turns (`--blade 25`);
  - out-and-back hand or elbow jumps (`--jump 6` cm).

  Jerk is reported only. `--ref` marks findings the reference shows in the same phase ("ref too"). Exit code 1 when
  a finding is in the body of a clip and not shared with the reference. It needs numpy from the user site, so run it
  without `-I`. Skill: `.agents/skills/dakadaka-motion-qa`.
- `aim_offset_study.py <export root> [--out aim_offsets.md]` decodes the player's gaze lean: the
  `AO_Stand_Common` / `AO_Crouch_Common` mesh-space additives (per-bone angle and share of the view pitch) and the
  movement lean (`AO_Stand_Run`, `AO_Stand_Loop`). Port plan: `.agents/skills/dakadaka-weapon-body-port`, section
  "Наклон за взглядом".
