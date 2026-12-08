# Crypt mini-map (30 Nov 2026)

Owner request: model low-poly map modules from location references, pick several and build them in game. Owner chose six modules
(corridors, ruined chapel, dark library, royal vault, columbarium, stepped altar) assembled at once as one mini-map, with
"more ruin" and the same low-poly look (Processional Crypt study style, see `project-low-poly-style-preferred`).
Owner approved the 3 x 2 plan on 30 Nov.

1 Dec: owner asked for the mini-map in the unified environment style ([rule](../Art/ENVIRONMENT_STYLE.md)). The modules are now built in the masonry rules with the demo's material and lamps; layouts are unchanged (the masonry uses its own random generator and dry-runs the primitives it replaces). Numbers and evidence in `Docs/CURRENT_WORK.md` (crypt mini-map section) and `Logs/acceptance/minimap-masonry/`.

Reference: [decoded module facts](CRYPT_MINIMAP_REFERENCE_20261130.md) (D = decoded, I = inference, N = not decodable).

## Plan (approved)

| | West (col 0) | Middle (col 1) | East (col 2) |
|---|---|---|---|
| North (row 1) | Library | Chapel | Vault (boss, exit portal) |
| South (row 0) | Cemetery (start) | Corridors | Pyramid |

Module centres (world): Cemetery (-32,0,0), Corridors (0,0,0), Pyramid (32,0,0), Library (-32,0,32), Chapel (0,0,32),
Vault (32,0,32). Open sockets (local coordinates of the module; S/N sockets are at x = -8/+8, E/W sockets at z = -8/+8):

| Module | Open | Collapsed (rubble-stopped doorway) |
|---|---|---|
| Cemetery | E z-8, N x-8 | E z+8, N x+8 |
| Corridors | W z-8, E z-8, E z+8, N x+8 | W z+8, N x-8 |
| Pyramid | W z-8, W z+8, N x+8 | N x-8 |
| Library | S x-8, E z+8 | S x+8, E z-8 |
| Chapel | S x+8, W z+8, E z-8 | S x-8, W z-8, E z+8 |
| Vault | S x+8, W z-8 | S x-8, W z+8 |

All other sockets are plain wall (map rim).

From the reference [D]: 32 x 32 m module, 4 m kit grid, 6 m walls, two sockets per side 8 m from the middle, doorway
2 x 2.7 m on the entry plane. Our choices: the arrangement, open/collapsed sockets, round-arched doorway heads, the
boss (the reference Vault has no boss), extra ruin in the Library (reference has none), compressed tall vaults.

## Code layout

`Assets/DakaDakaCryptDemo/Editor/MiniMap/` (partial class `CryptDemoBuilder`, namespace `DakaDaka.CryptDemo.EditorTools`):

- `MiniMapFrame.cs` - module contract (read its header comment), `MiniModule`, the perimeter `Shell`, floor/ceiling and
  ruin helpers (`MiniFloor`, `MiniCeiling`, `Block`, `Rubble`, `Chips`, `FallenDrums`, `BrokenShaft`). Coordinator-owned.
- `CryptMiniMapBuilder.cs` - scene assembly, menu `DakaDaka/Crypt Demo/Build Mini Map`, `MiniCapture`. Coordinator-owned.
- `MiniMap_<Module>.cs` - one module each, `static void MM_<Module>(MiniModule m)`. One worker per file.
- `Assets/DakaDakaCryptDemo/CryptMiniMapLamps.cs` - runtime lamp streamer (the shader takes 24 lamps; the map has more).

Scene `Assets/DakaDakaCryptDemo/CryptMiniMap.unity`, generated assets `CryptMiniMap_Generated.asset`.

## Shared primitives (in `Editor/CryptDemoBuilder.cs`, all private static, usable from the partial class)

World-space unless stated. Read the bodies before use.

- `Geo` mesh accumulator: `g.Tri`, `g.Quad(a,b,d,e,facing,col)`.
- `Skin(g, o, U, V, N, w, h, tw, th, pal, arches)` dressed masonry over a rectangle o + U*[0,w] + V*[0,h] facing N, with
  `Arch(uc, hw, spring)` openings (uc along U). `Ring` voussoirs and `Reveal` jambs/soffit for those arches.
- `Tile`, `Box(g, min, max, col, bevel)` (chamfered 44 tris; bevel 0 -> 12 tris), `Hexa(g, p[8], col, bevel)`,
  `Block(g, centre, size, rotation, col, bevel)`, `Limb(g, a, b, ra, rb, col)` square-section shaft between two points,
  `Drum(g, c, in0, out0, y0, in1, out1, y1, n, pal, oneColour, bevel)` ring/solid of n blocks (y relative to c),
  `Disc`, `Vault(g, origin, axis, length, across, span, rise, n, web, ribPal, ribs)` barrel vault,
  `Column(g, x, z)` octagonal column 2.4 m at WORLD x,z on y = 0 (adds its own collider), `Gargoyle(g, matrix)`.
- Ruin: `Rubble(g, c, radius, height, stones, pal)`, `Chips`, `FallenDrums(g, start, dir, radius, drumLength, drums, pal)`,
  `BrokenShaft(g, base, radius, height, pal)`. Floors/ceilings: `MiniFloor(m, x0, z0, x1, z1, y, pal, crack)` (local, adds
  collider), `MiniCeiling(m, x0, z0, x1, z1, y)`.
- Palettes: `Ashlar`, `Floor`, `Trim`, `Web`, `Niche`, `Moss`, `Grim`, `Iron`, `Water`, `Ember`, `Oak`; `Pick(pal)`,
  `Shade(col, k)`, `R(a, b)` random (seeded, deterministic), `V3`.
- Study props in `miniKit` (`Kit`): `sarcA/B/C`, `plinth`, `brazier`, `sconce`, `relief`, `windowBack`, `windowSide`,
  `inlayBig`, `inlaySmall`, `corona`, `coffer`, `standard`, `warrior`, `archer` (casts face -Z). Place with `m.Put`. See
  `Props()` in CryptDemoBuilder.cs for sizes, pivots and how they were used.
- Lamp tints used so far: candle (1.45, 0.88, 0.38), fire (2.86, 1.48, 0.59), corona (2.07, 1.24, 0.53), cool fill
  (0.35, 0.75, 1.0), moon (0.24, 1.29, 1.61); falloff 0.12 (wide) .. 0.9 (tight). See `Lamps()` and `CourtLamps()`.

## Status

- 30 Nov: frame written and compiled; placeholder modules build (6 x ~45k triangles), all 5384 floor cells joined by
  navigation, exit reachable. Stills `Logs/acceptance/crypt-minimap/frame/` (too dark to judge joins; real lamps come
  with the modules).
- Modules: six Sonnet workers in parallel, one file each, no Unity access; the coordinator compiled, built and reviewed.
  Review rounds: Pyramid (nav stairs, skull shape, arches on the door axes), Library (budget, light, collapse),
  Corridors and Vault (stair rule). Coordinator edits: Library well haze pool -> cool shaft (the shader's pools are
  always warm); a dim warm lamp inside every open doorway (frame).
- Nav finding (binding rule added to the contract): the bake samples cell centres at local k+0.5; a stair tread edge
  on or near such a coordinate breaks the link (pyramid top and corridor chamber were unreachable). Monster stairs now
  use 0.25 m treads with edges at .125/.375/.625/.875 (or >= 0.5 m treads for rings).
- Build 30 Nov (working Editor, `BuildMiniMap`): 500,110 architecture triangles (Cemetery 76k, Corridors 71k, Pyramid
  82k, Library 104k, Chapel 86k, Vault 81k), 940 colliders, 116 lamps (streamed 24 at a time), 7 chests, 15 posts
  incl. the Oathbroken Knight boss. Nav: 3847 cells reachable from the start, every post and chest reachable, exit
  reachable. Stills per module in `Logs/acceptance/crypt-minimap/<module>/`.
- Owner follow-up (30 Nov): model the big skull in Blender; furnish the modules and give every light a physical
  source; take nothing from the raid's high-poly art.
  - Skull: `Tools/Art/GiantSkull/build_giant_skull.py` (headless Blender 5.2 via `Invoke-Blender.ps1`; booleans of
    shaped primitives, one-segment chamfer, per-face vertex colours in the shader's kinds, ember pupils kind 4,
    sRGB colours) -> `Assets/DakaDakaCryptDemo/Models/GiantSkull.fbx` (1306 triangles, 4.9 x 5.9 x 7.0 m) and
    `SourceArt/Original/GiantSkull/GiantSkull.blend`; review renders `Logs/acceptance/crypt-minimap/skull/`. Placed by
    `PyrGiantSkull` at (0, 10, 0) facing west with the module's chains. Original model; the reference only fixes
    that a giant skull hangs over the LowPyramid altar.
  - Owner review: "too angular - round its forms". The boolean blockout is now re-skinned (voxel remesh 0.11 m,
    smooth 0.8 x 14, decimate to ~3.2k; jaw 0.13 m, 1.0 x 30, ~1k; teeth two-segment bevels): 5892 triangles,
    4.7 x 5.8 x 6.9 m, flat-shaded facets on a round silhouette. In-game stills `pyramid/09-..`, `10-..`.
    Then "remove half the teeth at random": 4 of 8 upper and 4 of 7 lower kept (seed 7331, repeatable), upper
    sockets set 0.15 m into the maxilla; 5136 triangles.
- Owner (30 Nov): every module gets an upper and a lower level. Assignment: Cemetery + ossuary gallery +4.2
  (pit -5 is the lower); Corridors + undercroft -4.5 and mezzanine +3.6; Chapel + crypt -4 under the altar end
  (galleries +4 are the upper); Library + archive -4 (balcony +5 is the upper); Vault + gallery +5 and ossuary
  crypt -4; Pyramid gallery made walkable at +5 (crypt -4 is the lower). New levels are player-only: monster nav
  bakes the lowest floor between -2 and +4.25 per cell.
- Owner (30 Nov): skull gaze built (`CryptSkullGaze.cs`, crown pivot, chains meet in one ring) then switched off at
  the owner's request (`SkullGaze = false` in CryptMiniMapBuilder; the component and the ring stay).
- Owner (30 Nov): dense bluish fog in places. Shader `CryptDemoSurface.shader` gained up to 6 fog banks
  (`_CryptFog*`, ellipsoids with the pools' parabolic density, slow drift, colour (.30,.45,.58)); `CryptDemoLamps.Fog`,
  streamed nearest-first by `CryptMiniMapLamps`; older demo scenes set none (count 0). Banks placed by the coordinator
  in `Editor/MiniMap/MiniMapFog.cs`: pits, sunken floors, crypts and a few ground-floor corners, waist-to-chest high.
  Stills `Logs/acceptance/crypt-minimap/fog/`.
  Owner: "not so dense, larger particles" -> every bank's density halved, and the shader's `fogBank` breaks each
  bank into big drifting clumps (two octaves of value noise, ~1.9 m and ~0.95 m cells, sampled where the ray passes
  the bank's densest point, contrast with clear gaps). Stills `fog2/`.
  Owner: "можно партиклами" -> fog is now particles (`MiniFogParticles` in MiniMapFog.cs): one ParticleSystem per
  bank (16 banks), 2.2-4.2 m billboard puffs, 32 px point-filtered puff texture with stepped alpha, URP
  Particles/Unlit soft particles (camera depth texture on), slow drift and turn, fade in/out, count and opacity from
  the bank density. The shader's analytic banks are no longer fed. `MiniCapture` simulates the fog 20 s before a still.
  Stills `fog3/`. In-game motion not seen yet.
- Build 30 Nov, all six modules with both levels: 622,787 architecture triangles (Library 117k, Chapel 109k, Vault
  108k, Cemetery 102k, Corridors 95k, Pyramid 92k), 1618 colliders, 188 lamps; nav 3646 cells, every post, chest
  and the exit reachable.
- Committed 3b9980a47 (six modules, fog, skull).
- Owner (30 Nov): build the remaining four modules from the ten, make this map the main standard map, move the old
  high-poly to an archive. Owner choices: archive only the ENVIRONMENT (characters, weapons, animation, UI, logic
  stay until low-poly replacements exist), archive at `Archive/` outside `Assets`, main map OFFLINE first (network
  play on it is a later stage).
  - East wing, map 3 x 2 -> 5 x 2: Pit Hall (64,0,0), Torture rooms at the bridge (96,0,0), Prison tower (64,0,32),
    Urn chamber (96,0,32). Edges: Pyramid E z-8 open (E z+8 wall), PitHall N x-8 open / x+8 collapsed, PitHall E
    z-8 collapsed / z+8 open, Prison E z-8 open, Torture N x+8 open. The Vault has no east door. Reference kits
    [D]: LargeRoomPit, CenterTower (2 x 2 cells in the original; ours is 1 x 1), FourRooms, MummyRoom.
  - Default map: `EditorBuildSettings` now starts with `CryptMiniMap.unity`, then Lobby and ModularCrypts (kept
    for the network raid until it moves). Note: several review tools open `EditorBuildSettings.scenes[0]` and assumed
    the Lobby (EmberdelveBowReview, AvatarReview, ComboVideo, ComboReview); `EmberdelveLevelBuilder` and
    `EmberdelveProjectSetup` rewrite the scene list when run.
  - Archive phase 1 (done, git mv with .meta): the URP sample content (`Assets/Scenes` Garden/Oasis/Terminal/Cockpit,
    `Assets/SharedAssets`, `Assets/Tutorials`; 952 MB, no code or asset references from the game) and the raid-style
    twin of the crypt demo -> `Archive/HighPoly/`. Found by a dependency-closure query: kept roots = DakaDaka*
    folders, Emberdelve Resources/Data/Prefabs/Scenes/Settings/Audio, Kevin Iglesias, Settings
    (`Logs/archive-*.txt`).
  - Archive phase 2 (not done): the old raid environment itself. It is not separable by folder: raid scenes are
    assembled at runtime from module prefabs, layouts and doors in `Resources`/`Data` (DungeonModuleSceneAssembler,
    EmberdelveLevelBuilder, RoyaleFloorCoordinator), loaded by network play, gates and tests, and by review tools by
    path; the same ThirdParty/Materials/Models folders also hold character, weapon and equipment parts. Needs the
    mini-map to take over the raid flow (offline first) and the tests/gates moved, while other sessions are
    actively changing raid code.
- Note: commit 33ef3aff0 (04:03, not made by this session) already contains an early state of this work (frame
  and placeholder modules); everything since is uncommitted on top of it.
- Build 30 Nov (levels: Cemetery, Corridors, Pyramid, Library, Chapel done; Vault pending): 603k triangles (Library
  117k, Chapel 109k, Cemetery 102k, Corridors 95k, Pyramid 92k, Vault 88k), 1403 colliders, 176 lamps; nav 3632
  cells, every post, chest and the exit reachable. To check: stretched chain links in the corridor vault, low
  headroom at the undercroft side walls.
  - Kit: `Editor/MiniMap/MiniMapKit.cs` (Sonnet worker): 9 light sources that register their own lamps (candles,
    candelabrum, wall torch, brazier warm/cold, hanging lantern, chandelier, oil lamp, glow crystal) with swaying
    flame tongues (kind 4, uv.x = height fraction), ~20 furnishing props, all code-built.
  - Dressing pass: the six module workers, rule "every lamp has a visible source" (moonlight through roof holes and
    the frame's doorway fills excepted).
  - Dressed build 30 Nov 04:42 (working Editor): 544,942 architecture triangles (Cemetery 89k, Corridors 79k,
    Pyramid 87k, Library 108k, Chapel 94k, Vault 88k), 1055 colliders, 149 lamps (streamed), 7 chests. Nav: 3678
    cells reachable, every post, chest and the exit reachable. Coordinator fix: corridor alcove props (crate, urn,
    barrel, two sacks) blocked the chest's nav cells (low props reach the 0.55 m body capsule) - removed.
    Stills `Logs/acceptance/crypt-minimap/dressed/`.
- Known visual gaps: the exit portal surface is a flat unlit quad; the chapel vault
  rises above the 10 m shell so its end lunettes open onto darkness (accepted as ruin); camera-near-joint sweeps not
  done yet.
- NOT verified yet: Play on the mirror (walking all routes, fights, boss, chest loot, extraction), depth/joins sweeps.
- Committed fd7719c05 (east wing, default map, archive phase 1).
- Owner (30 Nov): "fill these maps with details". Detail kit `Editor/MiniMap/MiniMapDetail.cs` (Sonnet worker): wall
  wear (cracks, missing bricks, moss, salt streaks, runes, friezes, shackles, empty sconces), floor/ceiling detail
  (debris, puddles, drain grates, webs as thin strands, roots, stalactites) and vignettes (dead adventurer, dead
  camp, barricade with a 1.2 m gap, offering shrine with a candle lamp, collapsed shelf, rat nest), all geometry,
  no transparency. Each module worker then ran a detail pass (`<Prefix>Details`): light first (no walkable spot
  farther than ~6 m from a source), then wear on lit walls, floor and ceiling detail, 2-4 vignettes per module.
  - Lamps grew to 392 (30-50 per module), more than the shader's 24 at a time: the surface shader now takes 64
    (`_CryptLamp64*` globals, `CryptDemoLamps.MaxLamps = 64`); the old 24-lamp names still get the first 24 for
    another session's `CryptParticle.shader`.
  - Build 30 Nov: 1.164M architecture triangles (each module 100-130k), 2979 colliders, 392 lamps, 11 chests; nav
    5715 cells, every post, chest and the exit reachable (the 1.2 m barricade gaps in the prison tunnel, on the
    torture bridge and in the corridors pass). Stills `Logs/acceptance/crypt-minimap/detail/`. Remaining dark
    corners read as mood; the torture rooms are the darkest.
- Committed 7698c2e7a (detail pass).
- Owner (30 Nov): random map "like the network game", docking and door rules. Owner choices: 3 x 3 grid (9 of the
  10 modules per run), doors closed at the start, monsters never open them.
  - Pattern taken from the network raid (`DungeonModulePlanner`: seeded xorshift, spanning tree from the start plus
    ~28% loops, modules turned by quarter turns to fit the needed sockets, start/exit roles, doors via
    `DungeonDoorInteractable`), adapted to the reference socket convention (two doorways per side at +-8 m).
  - Modules are baked once into prefabs `Assets/DakaDakaCryptDemo/MiniMapModules/<id>.prefab` with a
    `MiniMapModuleData` passport (usable doorways, lamps, haze, monster posts, chests, start/exit).
  - Usable doorways are measured, not hand-written: each module is first built with all 8 doorways open; a doorway
    counts if a 0.3 m body capsule passes from the wall 2.25 m into the room and the landing 2.5 m in joins the
    room's main entry-plane floor on the module's own nav grid. Result: Cemetery E- E+ N- N+, Corridors E+ N+ W-,
    Pyramid all 8, Library S- S+ E- E+, Chapel all 8, Vault S+ W-, PitHall E- E+ N- N+ W- W+, Torture E- E+ N+ W- W+,
    Prison S- E-, Urns S+ E- W-. Unusable doorways are built as plain wall. 2 Dec (owner: "some modules have no way
    out into other modules"): Cemetery W-+, Library W-+, Urns N-+, Torture S-+ N-, PitHall S-+ opened (niche walls,
    shelves, gallery piers and props moved), so now Cemetery 6, Library 6, Urns 6, PitHall 8, Torture 8; Prison and
    Vault keep two doorways. The build report names what closes each remaining doorway.
  - Docking rules (`MiniMapPlanner`): start (Cemetery) and exit (Vault) always on the map, the others fill the
    remaining cells at random; random quarter turn each; neighbours can link only through a doorway usable on both
    sides at the same spot; random spanning tree from the start, then loops at 30%; exit at least 3 links from the
    start (2 if no plan is found); up to 4000 attempts. 2 Dec, `noDeadEnds` (on): a room left with one link takes every
    link its doorways allow, and arrangements that still leave a dead end are retried (relaxed in the last quarter of
    the attempts). Over 400 seeds: maps with a dead end 378 -> 0, links per map 8.4 -> 10.2.
  - Door rules (`MiniMapRules`, editable on the assembler): on a linked edge each shared doorway is a door 60% /
    open archway 25% / rubble 15%, and every linked edge keeps at least one door or archway; on an unlinked edge
    rubble 40% / bricked 60%; a usable doorway without a partner (rim or neighbour has none) rubble 30% / bricked
    70%. Doors: low-poly plank door with iron straps (`MiniMapPlugs.cs`), the raid's `DungeonDoorInteractable`
    with a new `ForbidEnemyOpening()` flag (monsters' AllowsEnemyOpening is false). Passable doorways get a warm
    fill lamp on both sides.
  - Runtime: `MiniMapAssembler` (execution order -11000) plans, places, fills doorways, bakes the 96 x 96 nav,
    builds the run layout (start, exit, reachable chests) and hands it to `RunDirector.SetRuntimeLayout` before the
    run starts, raises the monsters, moves the exit portal and feeds the lamp streamer. Seed 0 = a new map each run.
  - Evidence: editor seeds 1-3 all connected, exit 3-4 links from the start, every monster post and chest reachable
    (stills `Logs/acceptance/crypt-minimap/random/`). Mirror Play (run 20261130-103913-076 sync, random seed
    1401124773): map assembled, 9 doors closed with monster opening off, 22 monsters raised, player at the start, no
    console errors; the player opened a door through the game's interaction (blocker off, prompt "Close door";
    `play-door-open.png`). Not checked: a monster stopping at a closed door in play, walking the whole map,
    extraction, seams of turned modules from all sides.
- Committed b3ff86eda (random assembly).
- Owner (30 Nov): remodel the vignettes in Blender, more detailed and beautiful. Brief `Tools/Art/Vignettes/BRIEF.md`;
  three Sonnet workers modelled by headless-Blender scripts (`dead_adventurer.py`, `camp_and_nest.py`,
  `barricade_shrine_shelf.py`), reviewed their own renders, then one or two coordinator review rounds (rat nest was a
  flat disc, shelf read as a crate, adventurer boots floated off the feet / boxy tunic / skull facing wrong). Models in
  `Assets/DakaDakaCryptDemo/Models/Vignettes/`: DeadAdventurer_Sitting 4811 / _Lying 4773 tris (the project's
  rigged v4 skeleton `SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.glb`, posed and decimated, with
  boots, tunic, pack, weapon, torch stub, coins), DeadCamp 4992, Barricade_A/B/C 1034/1346/1392 (1.2 m tiling
  segments), OfferingShrine 2514 (one lit candle cluster, lamp added in code), CollapsedShelf 2831, RatNest 980.
  Sources `SourceArt/Original/Vignettes/*.blend`, renders `Logs/acceptance/crypt-minimap/vignettes/`, in-game stills
  `vignettes-ingame/`.
  - Measured export facts (now in the brief): FBX colors_type SRGB converts the stored value linear -> sRGB (store
    linearised palette values); Blender -Y -> Unity +Z, +X -> Unity -X. The giant skull had the same over-bright
    colours; its script now linearises too.
  - `MiniMapDetail.cs`: each vignette function places the model when present (lying adventurer 30% of the time,
    along the wall), keeps its colliders and the shrine's lamp; the box versions remain as fallbacks.
  - Rebuild: seeds 1-3 still connected with every post and chest reachable.

### Rat nest and barricade remodel (owner, 30 Nov: "the rat nest and barricade did not turn out well, remodel them")

- Rejected: the nest read as a ring of boulders; the barricade as a flat fence of saturated orange planks (a red box in game).
- `Tools/Art/Vignettes/rat_nest.py` (Sonnet worker, three review rounds): a low lopsided mound covered with straw blades
  (thin prisms), shredded cloth ribbons, fluff tufts, parchment, gnawed bones, candle stubs and droppings; a rat asleep
  in the cup and a dead rat on its side at the rim. 2388 tris, radius 0.50 m, height 0.12 m.
- `Tools/Art/Vignettes/barricade.py` (Sonnet worker, two review rounds), weathered wood, iron, dulled burlap:
  A = table tipped on its side with stakes, nailed diagonals and sandbags (1527 tris); B = stacked and broken crates,
  a cart wheel, a wedged barrel and sacks (1787); C = a cheval-de-frise beam with X stakes, a leaning strapped door
  and an upside-down chair (1216). The script checks for floating parts (0 in all three). Segments still 1.2 m and tile.
- The old builders in `camp_and_nest.py` / `barricade_shrine_shelf.py` were removed so they cannot overwrite the new
  exports; budgets in BRIEF.md raised (nest 2400, barricade segment 1800).
- Map rebuilt (`BuildMiniMap(false, 1)`): seeds 1-3 connected, exits, chests and all monster posts reachable.
- Evidence: renders `Logs/acceptance/crypt-minimap/vignettes/RatNest-*.png`, `Barricade_*.png` (incl. `Barricade_row-*`);
  in-game stills `vignettes-ingame/RatNest.png`, `RatNest-far.png`, `Barricade_A/B/C.png`.
- Limits: barricade spots in the modules are dark, so in game they read mostly by silhouette; small overlaps between
  straw blades and between stakes and furniture remain; not re-checked by a mirror Play run.

### Barricade lights, live rats with a networked squeak (owner, 30 Nov)

Request: "add light to the barricades, they are barely visible; animate the rats - when a player approaches they
scatter in all directions and squeak, audible to all other players nearby".

- Reference: the extracted reference has rats only as the druid's rat shape-shift (`ActorStatus/Buff/ShapeShift/Rat`,
  Wwise `Druid_Shapeshift_Rat_*`); no ambient rat nest or critter scatter was found by name. The mechanic is an
  original design.
- Barricades (`DetBarricadeLights` in MiniMapDetail.cs): a lantern on a lashed pole at the -X end with its arm over the
  attackers' side, and a pitch torch jammed into the last segment; lamps clipped to the barricade's surroundings.
- Rats: `Tools/Art/Vignettes/rat.py` -> `Rat_Idle/RunA/RunB.fbx` (400 tris each, two gallop phases); the sleeping rat
  was taken out of `RatNest.fbx` (2361 tris), the dead rat stays.
- `Emberdelve.Level.RatNest` (runtime): 3-5 rats rest on the bedding (height sampled from the nest mesh at build time),
  idle turns/sniffs; the authority (offline: local; networked: server) scatters them when a living player is within
  3.2 m (|dy| < 1.8), refills after 75 s with nobody within 10 m. The scatter is a fixed-60 Hz function of
  (seed, nest id, level geometry): seeded headings around the circle, 4.5 m/s +-20 %, wall probe and turn, no running
  off ledges, RunA/RunB swap at 16 Hz with bob/roll, dive into a crack after 1.1-2.0 s.
- Squeak: new `WorldSound.RatSqueak` (near 1 m, far 22 m), three clips from qubodup's CC0 "Squeaky Rat"
  (two isolated takes of one real rat recording and a double squeak; the pitch-shifted take is not used), built by
  `Tools/Audio/BuildRecordedFoley.py` (50 cues / 154 clips, `--verify` passed; the other 151 clips are byte-identical).
  Source, page hash and archive hash in `SourceArt/Audio/RecordedFoley/{provenance.json,LICENSES.md}`.
- Network: `Emberdelve.Net.NetRatNests` (added by NetBootstrap) sends each server decision to every client
  (`ember.world.rats.event.v1`, id/epoch/scattered/seed) and a 1 s snapshot (`...state.v1`) for late joiners; clients
  replay the same seeded scatter and play the squeak at the nest through their own WorldAudio, so only players within
  earshot hear it. Clients send nothing.
- Evidence: EditMode RatNestTests 6/6, RatNestWireTests 6/6, GameAudioTests 8/8, SpatialAudioTests 5/5 (working
  editor). Map rebuilt: 18 nests, seeds 1-3 connected with every post and chest reachable. Edit-mode scatter of all
  73 rats of seed 1 on the real map geometry: 60 ran > 1 m within 0.9 s, mean 2.33 m, 2 stayed < 0.3 m (against walls).
  Stills: `Logs/acceptance/crypt-minimap/vignettes-ingame/Barricade_lit_1.png`, `_2.png`, `RatNest_rats0/1.png`,
  `Logs/acceptance/crypt-minimap/rats-scatter/scatter_t0.25/0.50/0.90.png`.
- Not verified: Play mode on the mirror (closing the mirror Editor for the sync was not permitted), the squeak heard
  in game, and the network path in a real two-client session (the mini-map itself is still offline-only, so the
  replicator is exercised only by its wire tests).
