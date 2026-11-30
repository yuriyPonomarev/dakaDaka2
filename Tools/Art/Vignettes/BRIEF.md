# Crypt mini-map vignettes in Blender (owner, 30 Nov: "remodel the scenes in Blender, more detailed and beautiful")

The small story scenes of the crypt mini-map are currently built in C# from boxes (`DetDeadAdventurer`, `DetDeadCamp`,
`DetBarricade`, `DetOfferingShrine`, `DetCollapsedShelf`, `DetRatNest` in
`Assets/DakaDakaCryptDemo/Editor/MiniMap/MiniMapDetail.cs`). They are remodelled in Blender by script, exported as
static meshes with vertex colours, and the coordinator swaps them into the map.

## Style (binding)

- Project standard: realistic low-poly (`Docs/AI-Pipeline/ASSET_STANDARDS.md#realistic-low-poly-and-anatomy`). Real
  scale and construction; anatomically coherent bones and bodies. Faceted, flat-shaded, chamfered edges on hard
  pieces, more shape detail than the box versions (folds, torn edges, splinters, rivets, bevelled planks, wax drips),
  but no sculpted noise and no smooth shading.
- No textures, no transparency: colour is a per-face (corner) vertex colour attribute named `Col`, FLOAT_COLOR,
  CORNER domain. Vary colour per face slightly (x0.93-1.06) like the existing stone; darken crevices and undersides.
- Vertex colour ALPHA selects the surface kind of the demo shader: alpha = kind / 10. 0 stone/bone/cloth (default),
  1 wood, 2 metal, 4 flame, 6 skin, 7 glass/crystal. Do NOT use 5 (that kind multiplies a fixed crimson texture).
- Palettes (sRGB 0-255). Measured: FBX export with colors_type='SRGB' converts the stored value linear -> sRGB, so
  store the LINEARISED value per channel, c_lin = ((c/255+0.055)/1.055)**2.4 (c/255 > 0.04045) else (c/255)/12.92;
  alpha (kind/10) is not converted. Axes measured: Blender -Y -> Unity +Z, +Z -> +Y, +X -> Unity -X (mirrored).
  - stone ashlar (104,104,96) (96,96,88) (88,88,80) (112,112,104); dressed trim (144,136,112) (152,136,120) (128,120,104)
  - bone (206,198,172) (190,182,156) (214,206,182); dark crevice (22,20,18)
  - wood planks kind 1 (104,64,30) (92,58,28) (116,74,36) (84,52,26); burnt/pitch (46,34,26) kind 1
  - iron kind 2 (72,66,58) dark (54,50,46); steel kind 2 (150,152,154)
  - cloth/rags kind 0 muted: (84,44,34) (52,60,78) (60,78,52) (98,74,40) (70,40,60) (110,90,60); burlap (150,124,82) (138,114,76)
  - wax (214,200,162) (222,210,176); clay (150,86,54) (138,78,48); parchment (206,190,150); rope (96,72,44)
  - moss (70,86,62) (62,78,58); ash (90,88,84) (60,58,56); coal (40,28,24)
  - flame kind 4: outer (255,100,20), core (255,214,90). For a flame to sway in the shader, its vertices need UV map
    `UVMap` with u = height fraction within the flame (0 at the root, 1 at the tip; root must be 0) and v = a per-flame
    seed in 0..1; every non-flame vertex gets u = 0.
- Budgets (triangles, whole exported mesh): dead adventurer <= 5000 each pose, dead camp <= 5000, barricade segment
  <= 1800 each, offering shrine <= 3000, collapsed shelf <= 3000, rat nest <= 2400 (both raised for the 30 Nov remodel:
  barricade.py builds the salvaged-furniture barricades, rat_nest.py the straw-and-rag nest with rats).

## Frames and footprints (Unity local after export; origin on the FLOOR)

Exported so that Unity +Z is the side facing into the room ("front") and +Y is up. In Blender: front = -Y, up = +Z,
and Unity +X = Blender +X is NOT guaranteed (FBX may mirror X): keep left/right-sensitive things noted in the report
and the coordinator will check and fix the handedness in Unity.

| Model file (Assets/DakaDakaCryptDemo/Models/Vignettes/) | Origin | Footprint (Unity local, metres) |
|---|---|---|
| DeadAdventurer_Sitting.fbx | floor under the pelvis | wall plane at z = -0.40 (back leans on it); legs reach z <= +1.15; pack on one side within x +-0.75; height <= 1.1 |
| DeadAdventurer_Lying.fbx | floor under the pelvis | lies along z: z -1.0..+1.0, x -0.7..+0.7 |
| DeadCamp.fbx | floor at the fire centre | x,z within +-2.0; nothing taller than 1.3 except a tripod <= 1.5 |
| Barricade_A.fbx / Barricade_B.fbx / Barricade_C.fbx | floor, centre of one 1.2 m segment | x -0.6..+0.6, z -0.5..+0.7 (stakes point +Z), height <= 1.5; the three variants tile side by side |
| OfferingShrine.fbx | floor at the wall foot, wall behind at z = 0 | x -0.63..+0.63, z 0..+0.6, height <= 1.7; report the local position of the candle cluster (the coordinator adds the lamp there) |
| CollapsedShelf.fbx | floor where the shelf's foot was (against the wall at z = 0) | x -0.9..+0.9; the fallen shelf lies toward +Z to z <= 1.8, spill to z <= 2.6, height <= 0.7 |
| RatNest.fbx | floor at the centre | radius <= 0.45, height <= 0.3 |

All parts rest ON the floor plane (no floating, nothing below z=0 in Blender except <= 1 cm sinking for contact).

## How to work

- Blender 5.2, headless: `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/Vignettes/<your_script>.py`
  (from the checkout root). Template for clearing, colouring, chamfers, export and review renders:
  `Tools/Art/GiantSkull/build_giant_skull.py` (read it). NEVER call `bpy.ops.wm.read_factory_settings` (it wipes the
  user's Blender extensions); clear the scene by removing objects and data blocks.
- Export each model: one joined mesh object, modifiers applied, flat faces, FBX with
  `axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
  mesh_smooth_type='FACE', colors_type='SRGB', object_types={'MESH'}, use_selection=True`, plus a .blend source in
  `SourceArt/Original/Vignettes/`.
- Review renders (EEVEE, vertex colour as base colour, a key and a fill light; see the skull script) to
  `Logs/acceptance/crypt-minimap/vignettes/<Model>-<view>.png`: front three-quarter, side, top, and a close-up. READ
  your renders and iterate until the piece looks right (at least two improvement rounds): proportions, contact with
  the floor and wall, no floating parts, no interpenetration that shows, readable silhouette from 3-6 m.
- Deterministic: seed any randomness (`random.Random(<fixed>)`).
- Print the triangle count and bounding box per export.

## Do not

- Do not touch Unity, git, other workers' scripts or any file outside your own script(s), your exports, your .blend
  sources and your review renders.
- Do not use textures, alpha cut-outs, kind 5, or assets from the raid's high-poly art. The project's approved v4
  skeleton may be used for anatomy (see the adventurer brief).
