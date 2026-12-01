# Low-poly loot chests in the crypt mini-map (30 November 2026)

Owner requests, 30 November: model the chests in the low-poly style in Blender (at most 15k polygons each), show them before
Unity (approved from the review sheets), then: an open state that stays open once anyone opened a chest, a light opening
animation, an opening sound, and every kind placed, more of them, over the whole low-poly map.

## Models

- Source: `Tools/Art/LootChests/build.py` (Blender 5.2, headless), review sheets `Tools/Art/LootChests/review.py`.
  Output: `Assets/DakaDakaCryptDemo/Models/Chests/<Name>.fbx` (Body with the Lid as a child, lid origin on the hinge line,
  front +Z, metres, flat normals, vertex colours whose alpha is the faceted shader's surface kind), the scene
  `SourceArt/Original/LootChests/LootChests.blend`, renders `Logs/acceptance/loot-chests/`.
- Triangles: Supply 3,292, Ember 4,772, Sealed 7,292, Jeweler cache 2,044. Sizes match `ChestSpawner.SizeFor`.
- Reference: chest families by name only (WoodChest / SimpleChest, OrnateChest, CursedSealedChest, GoldChest under
  `C:/Users/yrapa/Downloads/DarkAndDarker-extracted`); no geometry was decoded, the shapes are original.
- Unity: `DakaDaka/Crypt Demo/Build Low-Poly Chests` (`Assets/DakaDakaCryptDemo/Editor/CryptChestVisuals.cs`) makes one
  prefab per kind on `LowPolyChest.mat` (faceted surface shader) and `LowPolyChestVisualSet.asset`. The mini-map hands the
  set to the spawner (`ChestVisualSet.Override`), so the raid keeps its own chest models.

## Behaviour

- New chest kind `ChestVariant.Jeweler` (3) for the jeweler cache: 0.62 x 0.42 x 0.42 m, opened with the Ember hold.
- Open state: unchanged rule, now visible everywhere. The server keeps `Opened` for the rest of the run (empty or not) and
  replicates it; the lid never closes. A replica that first learns a chest is already open (late join) shows it open at
  once (`ChestInteractable.OpenedWithoutAnimation`) instead of replaying the opening.
- Animation: `ChestLidMotion` (shared by the collider lid and the model lid): the latch lifts the lid 4 degrees, then an
  eased swing that passes the rest angle by about 7 % and settles, 0.75 s in all (was a linear 150 deg/s swing).
- Sound: one cue per kind, three variants each, `Tools/Audio/synthesize_chest_open.py` (original synthesis, 48 kHz mono,
  not normalized on import): Supply hasp, dry pine creak and knock; Ember key clicks, latch, heavy creak with a thin hinge
  squeal and a low thump; Sealed chains sliding, the padlock dropping, a deep grinding creak over a low breath, a heavy
  settle; Jeweler a tiny clasp, a little hinge squeak, a soft tap and a faint glint. The old shared `ChestOpen` cue is no
  longer played by chests.

## Placement (crypt mini-map)

`MiniMapAssembler.PlaceChests`: every module's authored chest spot stays, plus up to 14 spots against a north or south wall
(the spawner turns chests only 0 or 180 degrees; facing is now passed per spawn as `ChestSpawnSpec.yaw` because the
mini-map's layout has no rooms to infer it from). A wall spot needs the cells either side and two rows in front reachable,
a wall within 1 m behind (raycast), floor at y = 0 and 2.2 m head room; it keeps 6 cells from other chests and 4 from the
start, the exit and monster posts, and is refused if it would cut any reachable cell off. Kinds by walking distance from
the start: sealed the deepest (n / 10, at least one), jeweler caches and ember chests spread over the deeper two thirds
(n / 7 and n / 3), supply the rest. Builder preview seeds 1-3: 24 chests each (11 supply, 8 ember, 3 jeweler, 2 sealed;
14 against walls), all reachable, exit reachable, all monster posts reachable.

## Clearance (1 December)

The first Play look found chests overlapping level pieces (a collider-less stone chunk inside a supply chest, a pillar, a
fallen block) and open lids tipping into walls and shelves. `MiniMapAssembler.TryClearShift` now tests every spot, authored
or against a wall, with the largest chest's box (1.40 x 0.96 x 1.08 m, back allowed 2 cm into the wall line) and with the
space the lid sweeps through (0.5 m behind the hinge, 0.35 m in front of it, 0.50-1.75 m high), against colliders on every
layer (dressing such as coffins, plinths and candelabra is off the level layer) and against every vertex of the assembled
meshes between 5 cm and 1.75 m (dressing without colliders). A chest that is not clear at the wall moves toward the open
side in 5 cm steps, up to 0.55 m (`ChestSpawnSpec.offset`); wall spots need three clear rows in front for that. Lids open
60 degrees from the base (owner request, 1 Dec; was 95). The sweep zone above was sized for 95 degrees and stays as a margin.
Authored spots that are not clear drop out and wall spots fill the map up to 24 chests (`targetChests`).

Mirror Play, four random seeds (542810353, 864757719, 1188899391, 1518074767): 24 chests each (11 supply, 8 ember,
3 jeweler, 2 sealed; 19-20 against walls, 5-6 authored spots dropped), 0 chest bodies with any collider or mesh vertex
inside, 0 of 24 open lids touching a collider or with a level vertex inside the lid's own box. Seed 25716861: each kind
captured closed, opening and open through the game path (sealed forced open for the look, it needs 60 recovered value):
`Logs/acceptance/loot-chests/in-game/InGame-Chests-Sheet.png`.

## Details, size and hinge (1 December, later)

Owner: more detail on every chest and bigger, so players notice them. `build.py` adds: Supply - nailed cleats front and back,
a burnt brand, straw under the lid, iron caps on the lid corners (4,628 tris); Ember - a moulded base, brass bosses where
straps cross bands, studs along the lid rims, an ember sigil on top, a ring pull (5,992); Sealed - two chains from the front
corners down to the padlock, runes cut in the plinth, spikes on the lid ridge, ribbons under the seal (9,488); Jeweler -
compartments inside, a velvet panel under the lid, pearls along the lid, side ring handles (2,580). Size: `ChestVisualSet.Entry.sizeScale`
(Supply and Ember 1.25, Sealed 1.2, Jeweler 1.5) multiplies the spawner's box, so collider and model grow together; the
placement clearance scales with the largest chest. The raid's set keeps 1 (a missing value reads as 1).

Hinge: the model driver guessed the hinge at the rear-bottom of the lid's bounds, about 7 cm too low on lids with a hasp
hanging below their front, so open lids dropped onto low props behind (`Cemetery_Drums`). `Entry.lidPivotIsHinge` makes it
use the lid's own origin, which `build.py` puts on the hinge line.

Mirror Play, seeds 1641924815, 1968436529, 147295541, 473161309: 24 chests each, 0 bodies and 0 of 24 open lids touching
the level; seed 799392807 captures: `Logs/acceptance/loot-chests/in-game-v2/InGame-Chests-Sheet.png`. Run
`20261201-140624-623`: ChestInstance, ChestPartial pass; RetroVisual chest checks pass (its 3 failures are other sessions'
enemies and weapons).

## Evidence

- Working Editor compile clean. EditMode: ChestLidMotionTests 3/3 (new), GameAudioTests 8/8, SpatialAudioTests 5/5,
  Chest 34/34, Loot 39/39.
- Mirror gates and a Play look in `CryptMiniMap`: see CURRENT_WORK (the mirror was held by another session's review).

## Limits

- Sounds were checked by measurement only (length, peak, loudness, spectrum), not by listening.
- Stills are not motion proof; the curve is covered by its tests and still needs an in-game look.
- The raid (Ashen Halls) keeps its older chest models; its jeweler cache table is still spawned there as a Supply chest.

## Textures (1 Dec)

Owner: the flat colours looked like a draft. `build.py` now gives each chest one UV map (smart project of body and lid
together) and bakes a 1024 px albedo in Cycles from a procedural material per palette entry: wood grain along the planks
with dark grain lines and plank tone, pitting and rust (iron) or tarnish (brass) in blotches and corners, ambient
occlusion dirt (5 cm) and brighter worn edges (pointiness). Faces become white with the faceted shader's textured kinds:
5 (atlas) and the new 8 (textured metal: atlas albedo with the metal light, without the procedural pits) in
`CryptDemoSurface.shader`. `CryptChestVisuals` makes one material per chest (`LowPolyChest_<Name>.mat`, `_Standard` =
`<Name>_Albedo.png`, sRGB, 1024, aniso 4); the shared `LowPolyChest.mat` was removed. Triangles are unchanged:
Supply 4,628, Ember 5,992, Sealed 9,488, Jeweler 2,580 (budget 15,000). Review renders open the lid at the game's 60 degrees.
