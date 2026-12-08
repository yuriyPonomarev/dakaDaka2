# First-person hands and gloves (30 Nov 2026, awaiting owner review)

Original low-poly forearms and hands for the first-person view, with three glove sets on the same rig. Everything is built in code by `Tools/Art/FirstPersonHands/build.py`; no Meshy, library or BodyParts3D geometry.

Run: `Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/FirstPersonHands/build.py`. Review renders: `render.py`; export re-import check: `check_export.py`; sheets: `sheet.py`.

## Contents

| Object (R and L) | Triangles per arm | Materials | Construction |
|---|---|---|---|
| `Hands_Bare` | 3,144 | skin, nail | smooth skinning, forearm to fingertips |
| `Gloves_Metal` | 6,018 | iron, dark leather | plate gauntlet over a dark leather under-glove. A 14.6 cm cuff flares from 10 to 34 mm over the forearm, with a medial ridge, a raised line below the wrist, a 4 mm rolled rim and ten rivets; it is rigid on the forearm. On the hand, five stacked lames, each 1.2 mm proud of the previous one (6–11 mm over the back of the hand; at the sides only 5–7 mm, narrowed after the owner said the plate over the fingers was too wide): two wrist lames, a back plate with an embossed ridge, a metacarpal lame and a knuckle plate with four spikes (owner request, 30 Nov): six-sided cones 15 mm tall (little finger 12 mm), 8.6 mm wide at the collar, on a hexagonal washer, leaning 22° forward toward the fingers. Finger plates follow the owner's hourglass-gauntlet reference (30 Nov, revised after "plates, not discs"). They are flat, slightly arched plates lying on the back of each finger, as wide as the finger, edges turned down a third of the finger's half-height, leather visible below. Each phalanx has one: the first with a pyramid boss and a rivet, the middle with a rivet, the last a spatulate tip. They overlap like tiles and are rigid on their own bones. Under every joint (knuckle, PIP, DIP; thumb MCP and IP) a flat lame 14–17 mm long lies under the plates. Its weights slide from bone to bone like the skin, so it bends with the joint and no gap opens in a grip or a fist. The thumb has a wider wing plate over the metacarpal. |
| `Gloves_Leather` | 1,892 | leather, darker leather, brass | fingerless glove cut straight across the middle of the first phalanx (thumb: proximal phalanx), with a turned-in hem; raised back panel, knuckle guard strip, flared cuff, wrist strap with buckle |
| `Gloves_Velvet` | 2,556 | velvet, gold, silk lining, sapphire | mage gloves of fitted wine velvet, 1.9 mm over the skin. Long cuff flared to 42 mm with eight dagged points, silk lining, gold edge, three gold trims and gold studs on the points. Gold embroidery on the back: three converging "points" lines and a lozenge. Gold medallion with a sapphire on the cuff; signet ring with a stone on the index finger over the glove. |

Each glove is worn over the bare hand, with the same skin weights (plates: rigid). A full set with the bare arms is 7.0k (leather) to 9.9k (gauntlets) triangles for both arms.

Owner revision on 30 Nov: the gauntlets were made bulkier, like real plate; the leather gloves became fingerless; the cloth gloves are now for mages, so they were replaced with expensive, aristocratic velvet gloves.

Rig `FirstPersonArmsRig`: 35 bones, Unity humanoid names (`RightLowerArm`, `RightHand`, `RightIndexProximal` … `LeftThumbDistal`) under `Root`. Both arms point along +Y in Blender with palms down; the wrists are 36 cm apart. Clip `Review` (frames 1/12/24/36: rest, grip, fist with a 35° wrist bend, open hand) exists only for deformation review.

Anatomy: forearm 27 cm (elbow to wrist), hand 19.5 cm (wrist to middle fingertip), palm 8.3 cm wide. The thumb is rotated against the palm and its metacarpal sits in a thenar mass. Fingers are slightly flexed and spread at rest. Nails are inset on all ten distal phalanges. Faceted shading with a per-face `Grit` colour attribute, as on the faceted study assets.

## Evidence

- Build: voxel fusion of anatomical volumes, then QuadriFlow quads (1,542 per arm). QuadriFlow cancels on the dense voxel mesh, so a collapse pass to 8 % runs first.
- FBX and GLB re-import in Blender: 8 meshes, 35 bones, the clip, all materials per face, no unweighted vertices, the same triangle counts and sizes (`FirstPersonHands.reimport.json`).
- [Review sheet](../../../Logs/acceptance/first-person-hands/final-v2/FirstPersonHands-Sheet.png): rows bare, gauntlets, leather, velvet; columns back, two three-quarter views, whole arm, fist with bent wrist. [First-person camera, grip pose](../../../Logs/acceptance/first-person-hands/final-v2/FirstPersonHands-FP.png). The first version (cloth gloves) is in `final/`.

## Ring finger fix (30 Nov)

The owner noticed a defect on the bare ring finger: its base sat on a ledge and narrowed at the knuckle. Cause: the middle and ring finger volumes overlapped at the knuckles (19 mm apart, radii summing to 19.5 mm), so voxel fusion welded them. The knuckles were moved apart and the base radii reduced (index -27, middle -6.5, ring 13.5, little 31.5 mm; base half-widths 9.4/9.6/9.0/7.8 mm), leaving about 1.3 mm between finger bases above the palm webbing. [Before](../../../Logs/acceptance/first-person-hands/ring/Bare_fingers_f01.png) / [after](../../../Logs/acceptance/first-person-hands/ring-fixed/Bare_fingers_f01.png). Bare hand now 2,802 triangles per arm.

## In the game: plate gauntlet arms (30 Nov)

At the owner's request the first-person arms in Unity were switched to the plate gauntlets.

- `Tools/Art/FirstPersonHands/fit_crypt_delver.py` fits the gauntlets and the bare forearm onto the in-game skeleton (`CryptWarriorHero.fbx`, 58 bones). The hand moves rigidly onto the target wrist and palm plane, scaled 0.977 (right) / 1.053 (left). The forearm stretches 1.16× along its axis. The wrist seam is 0 mm. Skin inside the gauntlet is removed. It writes `PlateGauntletArms.{fbx,blend,json}`.
- `Assets/Emberdelve/Editor/EmberdelvePlateGauntletArms.cs` (menu `Emberdelve/Visual/Build Plate Gauntlet Arms`) copies `CryptDelverArms.prefab` to `Assets/Emberdelve/Art/Models/FirstPerson/PlateGauntlets/PlateGauntletArms.prefab`. The avatar, controller, grips and driver settings are kept. It moves the 30 finger joints to the authored knuckles (rotations stay with the avatar and the grip poses) and rebinds the mesh: 15,128 triangles (spikes, flat finger plates, bending joint lames), 3 URP Lit materials with 64 px grit maps in `Art/Materials/FirstPerson/PlateGauntlet_*`. It then sets `WeaponViewModelSet.armsPrefab` to the new prefab. 29 body joints of both skeletons line up within 0.00 mm. `CryptDelverArms.prefab` is unchanged; to go back, set `armsPrefab` to it again.
- Working Editor, Edit Mode: `WeaponViewModelTests.Arms*` 5/5. The submesh check now requires one material per submesh and at least two (the bare arms had exactly two: sleeves and hands). `FirstPersonSwingTests` 178 passed, 34 skipped by design, 1 failed: `Sweep_GoesTheWayOfThePattern(Swing_Spin)` gives the same -0.343994 with the old arms, so that failure predates this change. The other three `WeaponViewModelTests` failures (Warrior facing, `Weapon_RustyHammer`, `cinder_club`) concern enemies and weapon data.
- Narrowed hand lames: [Blender fist](../../../Logs/acceptance/first-person-hands/narrow/Metal_front_f24.png), [Unity grip](../../../Logs/acceptance/first-person-hands/unity-narrow/1-grip-front.png).
- Flat finger plates: [Blender](../../../Logs/acceptance/first-person-hands/plates/Metal_fingers_f01.png), [Blender fist](../../../Logs/acceptance/first-person-hands/plates/Metal_front_f24.png), [Unity sword grip](../../../Logs/acceptance/first-person-hands/unity-plates/3-grip-inner.png). Before them, ring-shaped scales (`scales2/`, `unity-scales2/`) read as discs. The first attempt used short rigid half-angle bridges; the game grip (PIP 85°) still opened gaps (`unity-scales/3-grip-inner.png`).
- Knuckle spikes after the rebuild: [Blender](../../../Logs/acceptance/first-person-hands/spikes/Metal_closein_f01.png), [Unity grip](../../../Logs/acceptance/first-person-hands/unity-spikes/2-grip-side.png); `WeaponViewModelTests.Arms*` 5/5 again.
- [Unity frames](../../../Logs/acceptance/first-person-hands/unity-final/PlateGauntlets-Unity.png): bow, two-handed sword, and four close views of the sword grip (game driver and idle pose). Before/after stills are in `Logs/acceptance/first-person-hands/unity/`.

## Arms by player class (30 Nov)

The owner asked for the first-person arms to follow the player class: warrior in plate gauntlets, archer in the fingerless leather gloves, mage in the velvet gloves. `fit_crypt_delver.py <Metal|Leather|Velvet>` fits each set to the in-game skeleton (bare skin removed inside the glove, kept on the leather glove's open fingers). `Emberdelve/Visual/Build Class Glove Arms` builds `PlateGauntletArms`, `LeatherGloveArms` (9,184 triangles) and `VelvetGloveArms` (8,308) under `Art/Models/FirstPerson/`. It writes `WeaponViewModelSet.classArms` (warrior, archer, mage) and keeps the plate arms as the default for any other class. `ClassLoadout` creates the arms of the applied class and rebuilds them when the class changes. These prefabs set `FirstPersonArmsDriver.drawWornGloves` off: an equipped Hands item (Graspwrap Gloves) is no longer drawn over them in first person. Bodies seen by other players are unchanged. There is no mage class yet, so the velvet arms wait for `classId: mage`.

Working Editor, Edit Mode: new `WeaponViewModelTests.ClassArms_WearTheClassGloves_AndDoNotDrawWornGlovesOverThem` passes, with all five `Arms*` tests. The same three unrelated failures as before (Warrior enemy facing, `Weapon_RustyHammer`, `cinder_club`). [Frames per class](../../../Logs/acceptance/first-person-hands/class-arms/ClassArms.png): sword, bow and torch in first person, and the sword grip close up. Not yet: Play with a class switch, mirror Hands/Visual gates.

## Not done

- Only the plate gauntlets are in the game, and they are always shown: the arms do not yet change with the equipped hand item (an equipped glove item is still drawn over them by `EquippedArmorView`). The leather and velvet sets are not in Unity. Not seen in Play or in motion; mirror gates Hands/Visual were not run.
- In a tight fist the leather back panel lifts off the hand and the knuckles fold coarsely. The rigid gauntlet cuff stays on the forearm when the wrist bends. Only stills were reviewed.
- No textures; colour is material plus per-face grit (weaker on velvet). Velvet sheen and gold read only through the material; the review renders use a dark studio, so gold looks darker than it will under torchlight.
