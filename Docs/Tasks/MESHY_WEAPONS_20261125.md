# Meshy player weapons (25 November 2026)

## Request and scope

The user connected Meshy to Claude Code and asked to model missing game assets, starting with player weapons: find suitable free models first, generate the rest. Slice: replace the stand-in meshes of the short sword, rapier, two-handed sword and crossbow. Gameplay data (reach, patterns, guard geometry) is unchanged.

Owned files: `Editor/EmberdelveMeshyWeapons.cs` (new), `Editor/EmberdelveWeaponModels.cs` (specs and mapping), `Art/Models/AI/Meshy/PlayerWeapons/**`, `Prefabs/Visual/Weapons/WV_meshy_*.prefab`, `Resources/Emberdelve/WeaponViewModelSet.asset`, `SourceArt/AI/Meshy/PlayerWeapons/**`, `Docs/ASSET_PLAN.md` entry. Checkpoint: `Logs/harness/before-meshy-weapons.json`.

## Sourcing

- Poly Haven API (522 models): only weapons already imported (estoc, dagger, mace, war hammer, hatchet, kite shield) plus katana/saber/machete; no bow, crossbow, rapier or longsword.
- CGTrader free listings: "Royalty Free" / "Editorial" licences, not CC0; not used.
- Meshy community tags (CC0 per Meshy): HTTP 403 for automated access; not reviewed.

## Generation (user-approved, 111 credits, balance 980 -> 869)

References: nano-banana-pro, 9 credits each. Models: image-to-3d, smart-topology meshy-t2.5, meshy-7 PBR 2K, 15 credits each. Prompts, task IDs and file hashes: `SourceArt/AI/Meshy/PlayerWeapons/manifest.json`.

| Asset | Triangles | Result |
|---|---|---|
| Short sword | 8,275 | integrated as `ashen_short_sword` |
| Two-handed sword | 8,252 | integrated as `two_handed_sword` |
| Rapier, first | 12,379 | rejected: blade split near the tip, white smear on the blade |
| Rapier, retry at 20k faces | 20,310 | integrated as `ember_rapier`; open slot at the fuller near the guard, accepted by the user |
| Crossbow | 8,000 | imported, not integrated |

The held model is scaled to the damage blade length by `FirstPersonArmsDriver.ModelScaleFor` / `RemoteWeaponPresentation`, so the visual size follows gameplay data.

## Verification

- Working Editor import: one mesh and one submesh per weapon, readable, URP Lit material with packed metallic/smoothness.
- Prefab renders (PreviewRenderUtility, not gameplay evidence): `Logs/acceptance/meshy-weapons-20261125/*_side.png`, `*_hilt.png`, `crossbow_*.png`.
- EditMode `WeaponViewModelTests`: 41/42; the failure is the known `cinder_club` mapping baseline.
- Mirror run `Logs/runs/20261125-171909-467`: Hands 92/0, Visual 216/0 (PASS, 204.9 s). Planner selected all gates for the inherited mixed tree; this slice changes only weapon visuals, so the bounded selection follows the verification matrix for arms/visual.
- After mapping the rapier: EditMode `WeaponViewModelTests` 41/42 (same `cinder_club` baseline); mirror run `Logs/runs/20261125-174826-519`: Hands 92/0, Visual 216/0; capture `capture-mirror-2.log`, 12 stills including `ember_rapier`. The rapier's slot shows near the guard at rest as a forked forte.
- Mirror batch `EmberdelveMeshyWeapons.CaptureReview` (log `capture-mirror.log`): 8 first-person stills of both swords at rest and through their first pattern, `Logs/acceptance/meshy-weapons-20261125/first-person/`. Grips sit in the hand and the two-hander is held in both hands. Stills only: no motion review, no Play recording, no observer view.

## Grip correction (user feedback, 25 Nov)

The user's screenshot showed the short sword held by the blade. Cause: `FirstPersonArmsDriver.GuardHoldShift` slid the held model 0.11 prefab units down through the fist, a value measured for the old estoc's long handle. Measured on the Meshy meshes (median radius along the blade axis): short sword handle -0.024..0.076 under the guard, rapier -0.053..0.085 under the quillon block. New shifts 0.026 and 0.016 centre the fist (index to little knuckle about 0.09) on the handle: short sword knuckles at -0.035..0.055, rapier -0.045..0.045, measured with the posed arms in an isolated preview scene. The two-hander keeps 0.10 (main hand under the guard, second hand lower on its long handle).

## Two-handed block regression (found by the mirror EditMode suite)

Run `Logs/runs/20261125-180730-797` (Visual EditMode filter, 300 tests, 10 failed): `FirstPersonSwingTests.TwoHandedGuard_BlockBoxIsTheDrawnBlade_AndTheTipEndsBesideTheCrosshair` was new (drawn tip 0.193 m short of the authoritative block box end; it passed in every earlier run). The other nine failures predate this slice (same tests fail in runs 20261125-143621 .. 164638). Cause: the Meshy two-hander was normalised to 1.1 m instead of the old long_sword's 1.25 m, and the guard box (gameplay data) ends at that drawn tip. Fix: `meshy_two_handed_sword` Length 1.25 (visual only; the box is unchanged). The test passes in the working Editor.

## Combo and block video (user request)

`Editor/EmberdelveComboVideo.cs` (mirror batch `RenderBatch`) renders 30 frames per second through the first-person driver: block raised at 0.3 s and released at 1.3 s with `GuardRaiseRate`/`GuardLowerRate` and the 0.14 s eased hand transition (blade guard pose from `GuardBladePose`, shield for the short sword), then the full combo chained through `CutBlend` stepped at 60 Hz, then 0.6 s back to ready; FOV from the game config. `Tools/Art/assemble_combo_video.py` (PyAV, H.264) wrote `Logs/acceptance/meshy-weapons-20261125/video/{ashen_short_sword,arming_sword,ember_rapier,two_handed_sword,all}.mp4` (162/183/189/204 frames). Mirror run before rendering: `Logs/runs/20261125-215730-660`, Hands 92/0, Visual 216/0, Visual EditMode 291/300 (the nine older failures).

Edit-mode render: no game audio, no enemy, no Play recording. During the short sword, rapier and two-hander combos the arms leave the frame for 0.3-0.9 s stretches (frame occupancy map in the session); the earlier pre-swap render `Logs/review/combo/chain-short-30hz.png` shows the same gaps, so this is the current swing motion, not the model swap. In the two-hander's block the new crossguard shows in the top-left corner.

## Open

1. Rapier: the retry's see-through slot at the fuller (`meshy_rapier_v2_side.png`) was accepted by the user. If it reads badly in play, a new reference with a solid blade without a fuller costs 9 + 15 credits.
2. Crossbow fitting pass: done 26 Nov (section below).
3. User in-game review of the short sword and two-handed sword (first person and observer).
4. Bow: separate riser mesh plus a limb rig for the procedural draw.


## Crossbow integrated (26 November 2026)

User request: "подключи арбалет".

**What stays authoritative.** The procedural crossbow still defines everything gameplay uses:
- the `CrossbowGuardPose` boxes (the server's guard sweep);
- the string and its reload pull;
- the bolt and the muzzle.

**Fitting.** `EmberdelveMeshyWeapons.BuildCrossbow` (menu Emberdelve/Visual/Build Meshy Crossbow) fits the generated model over it:
- It cuts out the modelled string: 33 connected pieces, 901 of 8,000 triangles, along the two lines from the prod tip knobs to the nut. The tip knobs stay.
- It turns the model into the crossbow root frame (+Z muzzle) at scale 0.70. The prod span (0.50 m) then matches the limb box (0.52 m).
- It puts the prod tips on the string's rest line (x +-0.25, z -0.025).
- It saves `Crossbow/Crossbow_Fitted.asset` and `Prefabs/Visual/Weapons/WV_meshy_crossbow.prefab`, and fills the new `WeaponViewModelSet.crossbowModel` and `crossbowStringTip` fields.

**Runtime.** `CrossbowAppearance.UseModel`, called from `WeaponVisualBuilder.Build`, works the same in first person and on bodies:
- it shows the model;
- it stops rendering the stock, prod, prod centre, trigger and blockout fittings (their boxes stay);
- it keeps the pistol grip, adding a small leather mount that closes the 2 cm gap to the stock;
- it hangs the string from the model's prod tips (`WeaponVisualRig.SetCrossbowStringTip`).

**Our choice: proportions.** The model's stock runs back toward the shoulder. The blockout stock ran forward of the prod, so the visible stock no longer matches the stock guard box (the prod does).

**Left hand.** `FirstPersonArmsDriver.CrossbowSupportGrip` moved from z 0.24 to (0, -0.06, 0.09), under the prod mount; the old point held air in front of the shorter model.

**Tests.** `CrossbowHands_*` now checks that exactly one crossbow body is drawn (the model when the set has one). The crossbow's unmapped reason was updated.

**Evidence.**
- Stills: `Logs/acceptance/crossbow-20261126/` (`sheet.png`: model vs guard boxes, first person at rest / reload / loaded / guard; `bodies.png`).
- EditMode in the working Editor: Crossbow filter 20/20.
- Mirror run `Logs/runs/20261126-161104-903`:
  - Hands 92/0, Visual 216/0;
  - EditMode 1684 tests, 9 failures, all baseline;
  - `CrossbowHands_*(True)` (left palm 0.0816 > 0.08 since 25 Nov) now passes.

**Not checked:** Play, network observers, motion.
