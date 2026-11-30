# Crypt mini-map: decoded reference facts (Dark and Darker Crypt modules)

Date 2026-11-30. Read-only research. Cm everywhere (UE units); module centre = level origin; +X east, +Y south in UE
("N" below = -Y). Raw dumps: `D:/DarkAndDarker-decoded/_crypt/` (per-module `*_A/_D/_S.json`, `mesh_bounds.json`).
Labels: **[D]** decoded from data, **[I]** inference, **[N]** not decodable here.

## 0. How it was decoded
- Module levels are in `pakchunk2802-Windows[_0_P]/.../Maps/Dungeon/Modules/Crypt/{Center,Edge}/<Module>/`. The `_0_P` patch
  `_A` files are byte-identical in size to the base ones. Each module is split into sublevels **[D]** (per
  `DCDungeonModuleDataAsset`: `SubLevelAssetA/D/D_HR/S`):
  `_A` = art (static meshes, lights, props), `_D` = gameplay (spawners, altars, levers), `_HR_D` = high-risk variant of D,
  `_S` = sound (Wwise rooms and acoustic portals). Meaning of letters A/D/S is **[I]** from content; HR = high risk.
- `Tools/DarkerReference/zen_decode.py` was run unchanged. Result: every `StaticMeshComponent` decodes (mesh package,
  `RelativeLocation/Rotation/Scale3D`), so full mesh placement lists are real. `StaticMeshActor`, `PointLight`,
  `Brush` actors and Blueprint actors (`BP_*`) do NOT decode (schema index error / "class is not native"). For BP actors
  only class name and root component location are known; their properties (spawn ids, door state) are **[N]**.
- Mesh sizes come from collision `ConvexElems.ElemBox` of the mesh package (`mesh_bounds.json`, 301 of the top 400 meshes);
  meshes with box/trimesh collision only have no size here.
- Dungeon module data (`Data/Generated/V2/Dungeon/DungeonModule/Id_DungeonModule_*.json`) decodes fine and gives module
  `Size`, type, flags and sublevel paths. Dungeon layout tables (`Dungeon/Id_Dungeon_RandomCrypt_*`) decode shifted by bytes
  (garbage values) -> layout dimensions from them are **[N]**.

## 1. Footprint, grid, Center vs Edge
- Every module (Center and Edge, all 12 inspected) has `Size = [1, 1]` **[D]** (only `CenterTower` is `[2, 2]`).
- Module Blueprint `BP_DungeonModule` has `Box` component `BoxExtent = (1600, 1600, 2500)` **[D]** =
  **3200 x 3200 cm (32 m) footprint, 5000 cm (50 m) tall trigger/aura box**, centred on the level origin.
- Measured mesh extents per module are X/Y = +-1575..1600 in every module **[D]** (content fills exactly the 3200 box).
- Z range of content across modules: about -800 .. +1850 (cm), module "entry plane" is z = 0 (see sockets) **[D]**.
- Kit grid **[D from collision boxes]**: wall piece 400 x 50 x 600; thick wall 400 x 125 x 600; 8 m wall 800 x 50 x 600;
  floor tile `SM_Floor_01` 400 x 400 x 50 (top at z=0); `SM_Floor_Large*` 800 x 800 x 50; half floor 200 x 400;
  column 135..185 square x 600; pilaster 81 x 81 x 600; stair tile `SM_Stair_Tileable_03` 400 w x 222 deep x 100 high,
  `_02` 400 x 422 x 200, `_01` 400 x 637 x 304. So **the building grid is 400 cm (4 m), a module is 8 x 8 tiles,
  storey wall height is 600 cm**, vertical steps 100/200/300.
- Layout map `Maps/Dungeon/Layouts/Crypt_5x5_R_P` (and `_HR_R_P`): name says 5 x 5 modules **[D name]**. Its nav-bounds brush
  is 20000 x 20000 (+-10000), height +-2500 **[D]**. Arena 1x1 layout (`Arena_Crypt_Vault_P`) has a +-5000 bound. The bounds do
  not scale with cell count, so **cell pitch is NOT decoded**; 3200 (= module box) is the natural guess **[I]**.
  `BuildData/Crypt/Crypt_01_N_L*` are only baked lighting/nav data (320 byte header) - no layout info.
  Module placement transforms are produced at runtime (not in any map) **[N]**.
- Center vs Edge **[D/I]**: both folders hold `Size [1,1]` modules of identical footprint. Flags on module assets:
  `bEdgeOnly` is set only on AdmirerRoom, Barracks, HighPriestOssuary, UndergroundAltar (all in `Edge/`). Other `Edge/`
  modules (Chapel, LowPyramid, CrossRoad, Hallways, Cemetery_03) have no such flag. Reading: Edge/ = pool allowed at the map rim,
  Center/ = interior pool; a few Edge modules are forced to the rim **[I]**. Other flags: `bHasAltar` (Chapel, LowPyramid,
  Cemetery_01, CorridorCrypt, CrossRoad, FourWayConnect), `bHasBoss` (only `DarkRitualRoom_01`), `bIsRare` (TorchboundVault,
  MadCorridors, BlindfallPit, Lightless*), `bHasGroupDown` (FourWayConnect, LargeRoomPit), `bHasKey` (CenterTower, TreasureRoom_01).

## 2. Connections (entrances) on the module edge  [D]
Strongest result. In 10 of 12 modules the edge is built from the same socket convention:
- **8 sockets per module: 2 per side, centred at +-800 cm along the side (1600 apart), on the plane |x| or |y| = 1575.**
- Door piece `SM_Door_Wall_A` (400 w x 50 x 600 h wall; collision: two posts x -200..-100 and 100..200 up to 270, lintel 270..600):
  **doorway = 200 wide x 270 high** inside a 400 x 600 wall. Placed 8x (one per socket) at
  (+-1575,+-800) and (+-800,+-1575) in CorridorCrypt, TorchboundVault, CrossRoad; 5 of 8 in Cemetery_01 (3 sockets other
  pieces). FourWayConnect uses the lower variant `SM_Door_wall` 512 x 32 x 364 at the same 8 places.
- Sockets sit at z = 0 (door base z=0). Interior floor varies per module (below). Stairs at the socket: Vault
  `SM_Stair_Tileable_03` x8 at (+-1555,+-800)/(+-800,+-1555) z=-80; CrossRoad `SM_Stair_02` x18 stepping down 3 flights
  (-200/-380/-560) from each socket; TorchboundVault `SM_Stair_02` x8 at +-1200/+-570 z=-154; Connector_01 stair at
  (795,-1555) z=-200; FourWayConnect `SM_Stair_Tileable_01` at the sockets z=-400.
- Door-frame flankers: `SM_Stair_Plinth_01` (62 x 639 x 333) x16 at +-600 and +-990 along each side in CorridorCrypt
  (4 per side, flank the 2 doors); `SM_Pilaster_01` at +-600/+-660/+-940.
- Other edge-door forms: Library `SM_Entrance02` (118 x 278 x 366) x4 at about (+-1290, +-767) etc. (inside the rim);
  Cemetery_01 `SM_Entrance01`; LowPyramid `SM_Arch_Top_03` + `SM_Wall_Bottom_Half_01` at +-800 (z=330/276) on all 8;
  TorchboundVault extra inner `SM_Door_flame_stone_01` x8 at (+-1200,+-600).
- Chapel and Library: no socket pieces found at +-800 (edges are walls/supports); their rim openings are **[N]**
  (Chapel S side has `SM_Wooden_Support` at +-664/+-1236 framing gaps centred about +-950 **[I]**).
- Gameplay door actors (BP, names only): `BP_WoodenDoorWithLock` (Chapel 7, in side rooms), `BP_DoubleWoodenDoor`
  (Chapel main door at (0,-915), yaw -90), `BP_WoodenDoorWithSquareGrating` (Cemetery_01 at (1256,-858)),
  `BP_Portcullis`, `BP_CryptSecretWallDoor02`, TorchboundVault: `Crypt_TouchboundVault_Door_1..4`, `MovingWall_1`, `SM_TorchboundVaultDoor_01`.
- Existing project note: our modules use 4 doorway sockets (CRYPT_CONTENT_20261109); original has 8 (2/side) **[D]**.
- Sound-level doorways: `_S` holds `DCAkAcousticPortal` (5 in CorridorCrypt) = door/arch openings between audio rooms; 7
  `AkRoom` volumes in CorridorCrypt (corner rooms at about (+-1000,+-1000), centre, N and S rooms). Useful as room-split hint.

## 3. Storeys / heights
Cluster of floor levels (z, from placement histograms **[D]**): 0 (entry), -400 (lower level, 4 m down), +100, +400/+500
(gallery/balcony), +600, +1000.. (upper bridges/ceiling). Modules are multi-storey, entry plane z=0.
Descents: `BP_DownStair` + `BP_Portcullis_FixedStairs_Medium_OnlyActivate` + `BP_MapIconFixedStairDown` (stairs down to next
dungeon floor) in Chapel (-1409,1241,4), Vault (-1185,-1037,-53), FourWayConnect (1056,-469,111); `BP_Ladder_02` in
Library and Cemetery_02.

## 4. Per module

### 4.1 Corridors / connectors
Packages: Center/CorridorCrypt, Center/Connector_01, Center/FourWayConnect, Edge/Hallways, Edge/CrossRoad (all `_A/_D/_S`).
- **CorridorCrypt** (489 meshes, 102 unique, z -380..850, 7 point lights): clean example of the socket convention (8 doors, 16
  stair plinths). Counts: Floor_01 53 + Floor01 19, columns 55 (`SM_Column_03` 25, ruined `SM_Column_Ruined_07/08` 11,
  `SM_Brick_Column_Ruined_02` 8), `SM_ArcadeWall01a` 16, archways 27 (Ruined_05/06 x6), `SM_Debris_01` 14, `StairsDamage01` 5,
  jails 7, 4 `SM_GraveRecess01`. Interior: an inner cross: cells at (+-600,+-800) with `SM_Jail02a`/`Archway_02/_8x12_05` x4
  and `Stairs01` (z -380) into 4 lower side rooms; barrel-vault (`SM_Barrel_Ceiling_01`) corridors; `SM_arch_frame` at z=850.
  `_D`: altar (20,-1430) + `BP_Statue01` (0,800) + 18 spawners (SkeletonGuardsman, SpiderMummy, chests).
- **Connector_01** (743 meshes, z -494..610): no door-wall pieces; sockets are arches/stairs (`SM_Stair_02` z -200/-400,
  `SM_Arch_Top_04` z 280, `Archway_Ruined_05`), Wall_Ruined 32, Wall_Thick_Ruined 14, `Trim_05_Ruined_01` 11, Debris 12,
  jail cages/portcullis (`SM_Portcullis_01` 2 at (1154..1435,301)), secret door walls 3. `SM_Bridge_07` at (-1286,-1068).
- **FourWayConnect** (1085 meshes, z -792..615; two-three levels at -400 / +100 / +600): `SM_Door_wall` x8 at sockets;
  `SM_Bridge_04` x7 (z -400) + `SM_Bridge_05` x4 (z +100, 800 x 450 x 600) with `SM_Bridge_Parapet_02` x7 = bridges over a
  centre; archways 36, stairs 27, Wall_Ruined 30, Wall_Thick_Ruined 7, `SM_Window_Bars_01` 11; `BP_DownStair` at (1056,-469).
- **Hallways** (Edge, 728 meshes, z -616..711): `SM_Wall_Thick_01` 73, `SM_Arch_Top_01` 15 (z~200 arcade), `SM_Archway_02` x8
  (z -400), ruins: Wall_Ruined 19, Debris 17+12, `Trim_05_Ruined_01` 6, wooden floor ruined 6; secret door frames, plaque, `BP_PedestalPortal`.
- **CrossRoad** (Edge, 763 meshes, z -627..857): 8 `SM_Door_Wall_A`, 18 `SM_Stair_02` (descending 3 flights at each socket to z=-560),
  **most ruin of all: `SM_Brick_Column_Ruined_01` x91 (150 x 150 x 600)**, `Brick_Column_Ruined_03` 11, `Floor_Ruined_05` 17,
  `Wall_Thick_Ruined_06` 17, `Trim_05_Ruined_01` 21, Debris 18; `BP_FloorPortal` x9; single/double wooden door arches; bars x3.
- Spawners (ids from `_D` imports): skeletons (guardsman/melee/ranged), mummy, spider mummy, zombie, chests, pots, barrels,
  floor spikes, wall spikes, altar of sacrifice, statues, phantom flower.

### 4.2 Chapel (Edge/Chapel: Crypt_Chapel_A/D/HR_D/S)
- 832 meshes (132 unique), z -242..1410, **84 PointLight actors** (mostly warm white (255,245,230)) + 1 spot.
- Plan **[D]**: nave along Y: main double door at (0,-915), apse/altar at the +Y end (`BP_AltarOfSacrifice` (-19,1080,95) on a raised
  `SM_Floor_Large_03` at z=95, `SM_Statue_04` giant 2.9x at (0,1487)). Arcade columns at x=+-440 every 500 in Y
  (Y = -650..830), side aisles to x=+-960 (`Column04` x12 at x=+-960, windows `SM_Window_02` x6 + bars x4 at x=+-960).
- Two storeys: floor z=0; **gallery at z=400** (`SM_Wooden_Floor_01` at (+-810..1090,1020..1360,400), `Ballustrade` x13 at z=400,
  second-level column row z=600 `SM_Column_07`/`Column_02`, `SM_Arch_Top_02` x12 at z=330..600), ceiling ribs `SM_arch_frame` x10
  at z=1410 spaced 500 in Y, `SM_roof_arch`. Stairs up to gallery: `SM_Stair_Tileable_02` x2 at (-345/397,965), `_01` x8 side stairs at x=+-1450 and
  (+-650..790,-1030). Corner tower: `SM_Brick_Column_01` stacked z=400/800 at (+-1170..1278,-246).
- Down stair (`BP_DownStair`) NW corner (-1409,1241), stairs `Tileable_03` z -119/-242 + `SM_Archway_01` (-1404,1494,-195) + portcullis.
- Counts: columns 88, walls 143 (ruined 23+15+4+...), arches 42 (ruined `Arch_Top_Ruined_01/02` x8), stairs 18, statues 12, doors 18.
- **Ruin (most variants of any module)**: `SM_Debris_01` 27, `SM_Debris_Floor_02` 16, `_07` 4, `_08` 8, `SM_Roots_01/02/03` 21, `SM_Wooden_Floor_Ruined_01` 6,
  `SM_Floor_Ruined_04/09` 9, `SM_Wall_Ruined` 23, `_08` 15, `SM_Wall_Thick_Ruined` 4, `SM_Column_Ruined_01/02/04/06` 7,
  `SM_Ballustrade_Ruined_02/03/07` 11, `SM_Window_01_Ruined_01`, `SM_Roof_8m_Ruined_01`, 63 spider webs.
- `_D`: skeleton archer/mage/melee/guardsman, DeathSkull, chests, `BP_PedestalPortal` (-916,356,398), `BP_Statue02` (890,730,400); 63 spawners.

### 4.3 Dark Magic Library (Center/DarkMagicLibrary_Center)
- 1050 meshes (85 unique), z -186..1192, 28 PointLight actors (cool blue (146,216,255) x18 + warm), flying books FX, 25 `BP_Chain`.
- **Two storeys + upper rail**: floor z=0 (`SM_Floor_01` x91), **balcony ring at z=500** (`SM_Railing1_01` x18, `_02` x27 along +-1240
  perimeter, `SM_Column1_02` x19 at z=500 on the rim), upper rail ring `SM_Railing1_06` x76 at z=980 (+-1565); roof `SM_Roof1_*` z=520.
  Stairs only `SM_Stairs3_01` x2 at (1278,-2,2) and (1274,498,247) (E side up to balcony); `BP_Ladder_02` x2.
- Entrances `SM_Entrance02` x4 at (1290,-767), (-12,1310), (-1297,3), (1247,767) (yaw 0/90/180/0); `SM_Door04` x3.
- Furniture: bookshelves ~190 (`SM_Bookshelf_A10` 71, `A03` 50, `A02` 37, ...), book stacks/piles 60+, crates 27, candles 59, chandelier x8, statues 20 (`SM_Statue_05` x8 at z=596,
  `_03` x12), gargoyles on stands x3, skulls/bones 46, `SM_Skeleton_Pile_05` x4, walls `SM_Wall_1_01` 40 (+half 29), pylons `SM_Pylon2/6` 29, columns `SM_Column1_01` x22 at z=0.
- **Ruin: none** (0 ruined meshes) - tidy hall. `_D`: 148 spawners, 3 floor levers, floor spikes x2, 4 bookshelf BPs, game-object linkers (puzzle).

### 4.4 Vault (Center/Vault: Crypt_Vault_A/D/HR_D/S + Crypt_Vault_Arena_D; Center/TorchboundVault for the vault-with-doors variant)
- **Crypt_Vault** 401 meshes, z -295..1754, 25 PointLight + 11 spot (warm yellow (255,240,178)), 10 `BP_FogSheet`, 4 `BP_LightBeam` at z=2420.
- Plan **[D]**: octagonal central chamber. `SM_Floor_Middle` 250x250 (scale 1.9) at (0,0); 8 `SM_FloorSegment01` ring r~490; 8 `SM_Steps01`
  ring r~731 (1827 wide, z-25) = stepped dais; 8 `SM_Column_Big_03` ring r~810 (4 axial + 4 diagonal); 4 `SM_Banner01` at +-230; **4
  `SM_GraveRecess01` (397 x 183 x 326) + 4 statues (`SM_Statue06/07/08` scale 2) at z~480 on the diagonals r~780** = tomb niches/guardians on an
  upper tier; ceiling `SM_ceiling` z=460, dome trims `SM_CeilingTrim02` z 1503/1663; 4 hanging `SM_Cage01` z 709..1259. Outer room: 4x4
  `SM_Floor_Large` (z=-57), 41 `SM_Pilaster_01` + `SM_Column_05` x18 lining the walls (the +-600/+-940 columns frame the 8 sockets).
- Sockets: `SM_Stair_Tileable_03` x8 at z=-80 + `SM_Wall_Low_05` z 280 above each; floor is ~60 below the entry plane.
- Exit/down: `BP_DownStair` (-1185,-1037,-53) + `SM_Archway_01`/`Jail03a` at (-1188,-1354,-291) + portcullis (stairs down to next floor).
  `BP_FloorPortal` x10 (4 inner ring (+-420,+-300) r~550, 4 outer (~980,990), (40,-1280)...) - Blueprint with portal name only; role
  (extraction portal candidates) **[I]**. `_D`: spawner ids Mummy, Wraith, SkeletonChampion, DeathSkull, SkeletonRanged, Hoard01, ChestLarge/Medium,
  BlackRoseRandom; 44 spawners at wall midpoints (e.g. (6,-1415,-50)). **No boss flag/actor** in Vault (`bHasBoss` false) **[D]**.
- Ruin: `SM_Debris_Floor_02` 7, `SM_Wall_Ruined` 3 + `_08` 4 + `_09` 3, `SM_Trim_05_Ruined_01` 3, `ColumnDamage04/05` 3, `SM_Column_Ruined_02/04/06` 3.
- **TorchboundVault** (940 meshes, rare): 8 `SM_Door_Wall_A` at sockets + 8 `SM_Door_flame_stone_01` at (+-1200,+-600), stairs x16 (z -154/-171),
  central cross of 4 `SM_Archway_Thick_01` at +-449 (z 388) and 4 `Tileable_03` stairs at +-400 (a 9-cell vault with 4 moving doors), walls 364,
  columns 84 (`SM_Brick_Column_01` 24, `Pilaster_03a` 24), ruin 67 (Wall_Ruined 30, Thick_Ruined_07 8, Brick_Column_Ruined_01 8, Floor_Ruined_01 8). Hoard01, gold ore, pressure plates.

### 4.5 Cemetery / columbarium (Center/Cemetery_01, Cemetery_02; Edge/Cemetery_03 not inspected)
- **Cemetery_01** (401 meshes, z -17..630, 21 point lights cool (151,190,255)): open walled yard, **single level** (z mostly 0..630, no stairs).
  Low wall pieces `SM_Wall_3_01` x68 (197 x 502 x 160), `SM_Wall_1_01(+half)` 40, columns `SM_Column1_01` x26 (+`Column04` 6), niche plates `SM_NichePlate5` x3
  at (-1462,+-350,150) and (-176,-35), `SM_Grave_04` x2 at (814,-222),(795,198); monolithic shell pieces `SM_CemeteryV1_wall01` / `_connect01` / `_connect02`
  at (9,0,0) (door-like connect pieces ~294 x 208 x 205). 5 `SM_Door_Wall_A` + `SM_Entrance01` x2 at (1286,-790),(1286,811); 9 `SM_Skeleton_Pile_05`, 2 corpses, 3 statues (z=155).
  **Ruin: `SM_Column1Damage_01/02/04/05/06` x32 (broken columns), `SM_Debris_Floor_02` 17, `SM_Debris_01` 10, `SM_Rubble01/04` 6, `SM_Debris_Floor_01` 4**.
  `_D`: skeleton axeman/spearman/footman-from-fake-death, `AltarOfSacrifice`, `Coffin_02/04/05` (+`_R`), Hourglass loot; 60 spawners.
- **Cemetery_02** (570 meshes, z -586..679): **two levels**: upper z=0..680, **sunken level z -500..-586** (113 meshes at z -500: `SM_Floor_01` 54
  with debris/rubble), reached by `SM_CemeteryV2_stair` x2 (817 x 454 x 475) at (1093,960) and (1104,-956) and `SM_Ladder_02` at (510,226,-586);
  `SM_CemeteryV2_wall` (779 x 384 x 1000) x2 mirrored at (0,0,0); 2 `SM_Sarcophagus01` (253 x 174 x 188) at (+-615,-797), `GraveRecess01` x2 at z=-506, statues
  (`SM_Statue07/08` z 102), corpses x7, skeleton piles/bones 22, 2 Lothric weapon props. Ruin: `SM_Rubble01/02/04` 8, Debris_Floor 9, `Column1Damage` 4, `SM_Wooden_Floor_Ruined_02`.
  `_D`: coffins, skeleton axeman/spear/ranged, phantom flower, gems; 76 spawners + 3 spawner groups.

### 4.6 LowPyramid (Edge/LowPyramid: 2.84 MB json, the largest)
- 1215 meshes (131 unique), z -407..1845, 41 point lights warm (223,214,200), 14 `BP_Chain`, 8 `BP_TorchBold02_On` at z~616 on the +-1200 ring.
- Vertical structure **[D]** (5+ levels): lower crypt z -400 (162 meshes: `Archway_Ruined_02/03/04`, jails `Jail04a`, wooden stairs, metal door at (-359,-724)); entry plane z=0
  (`SM_Floor_Platform_02` 982 x 982 x 41 x4 at (+-480,+-480); 4 `SM_Stair_Tileable_02` (400 x 422 x 200) at (+-763,0)/(0,+-764) = **stepped altar rising from all 4 sides**);
  `SM_Floor_Large_04` 800 x 800 tiles at z=160 and z=210 (2 layers) at (+-400,+-400); `SM_Stair_Plinth_01` x8 at +-756 z~225; 6 `SM_Stair_Tileable_03` at r 310..490 z 255..341;
  summit `SM_Floor_Large_01` (z 280 and 350, scale 1.25-1.6) at (0,0); 4 `SM_Floor_Large_03` at (+-570,+-570,135).
  Upper: ring of 8 `Arch02` at (+-240,+-545)/(+-530,+-250) z=1145; **4 `SM_Bridge_Parapet_01` (1999 x 77 x 129) at (+-600,0)/(0,+-600) z=1322 = upper walkway square**; cap `SM_Floor_Large_03` (10,0,1799, 0.62).
  4 `SM_Cross` at (+-1285) z=790 (on the facade).
- **Giant skull**: `SM_GiantSkull01` x1 at (0,195,1190), scale 0.4 (collision hull 3164 x 1261 x 1470 before scale, so about 12.7 x 5 x 5.9 m), hung from 12 `SM_Cage01_CeilingHook` (scale 3, z 1005..1420) and chains
  `BP_Chain` x14; 6 fog sheets z 1080..1510, `BP_Skull` at (390,-203,350); 3 `GothicStatues004` (z 505 on altar tier, one at lower room), `GothicStatues006` huge (4x) at (-10,-1552,312).
- Edge sockets: `SM_Arch_Top_03` x16 at +-800 z=330 (both inner and outer rim, x=+-1296/+-1545), `SM_Wall_Bottom_Half_01` 37, `SM_Wooden_Door_01_L/R` pairs at (1290,-306/-507),(296/497,1296), `SM_Archway_Thick_01` x3, `Door_wall` x2 at (-1140,-1140).
- **Ruin**: `SM_Debris_Floor_02` 37, `SM_Debris_01` 26, `SM_Floor_Ruined_07` 7 + `_08` 2, `Wall_Thick_Ruined_07` 13, `_016` 3, `SM_Column_Ruined_02/05/06` 7, `WallDamaged03G` 2, `Archway_Ruined` x4, 130 spider webs.
- `_D`: AltarOfSacrifice, Coffin_06, Mummy, DeathSkull, chests (small/medium/large/ornate/special), phantom flower, floor/wall spikes, statues 03/04; 51 spawners + 3 groups.

## 5. Ruin / debris catalogue (all ruined variants found in the 12 modules)  [D]
Kit folder in parentheses (`Environment/Dungeon/Crypt/<kit>/Meshes`).
- Walls: `SM_Wall_Ruined` (159 uses, 4 kits), `SM_Wall_Ruined_04` (EightToOne_01), `_08` (38, Chapel), `_09` (Vault); `SM_Wall_Thick_Ruined` (20), `_01..016`
  (LowPyramid/EightToOne_01/FourRooms), `_06` 406 x 125 x 600 (Chapel), `_07` 279 x 125 x 601 (LowPyramid); `WallDamaged01/03G`; `StairsDamage01` (Asset).
- Columns: `SM_Brick_Column_Ruined_01` (99, Dungeon/Columns, 150 x 150 x 600), `_02` (EightToOne_01), `_03`; `SM_Column_Ruined_01/02/04/05/06` (Chapel),
  `_07` (174 x 174 x 471) `_08` (Dungeon); `SM_Column1Damage_01/02/04/05/06` (Cemetery_01); `ColumnDamage04/05` (CenterTower), `SM_ColumnDamage01/08` (LargeRoomPit).
- Arches: `SM_Arch_Top_Ruined_01/02`, `SM_Arch_8m_Ruined_01`, `SM_Archway_Ruined_01/05/06` (EightToOne_02), `_02/03/04` (LowPyramid), `SM_Archway_Thick_Ruined_01`, `SM_Archway_Tall_04_Ruined_01`.
- Floors: `SM_Floor_Ruined` + `_01..09`, `SM_Wooden_Floor_Ruined_01/02/09`, `SM_Debris_Floor_01..05/07/08`, `SM_Debris_01` (496 x 339 x 88, 140 uses), `SM_Debris_02`.
- Other: `SM_Ballustrade_Ruined_01/02/03/04/05/07`, `SM_Trim_05_Ruined_01` (45), `SM_Window_01_Ruined_01/03`, `SM_Roof_8m_Ruined_01`, `SM_Cage01_Broken`, `SM_Roots_01/02/03`,
  `SM_Rubble01/02/04` (FourRooms, 303 x 54 x 48), `rock01`.
- Ruin density by module (ruined/debris meshes of ~total): CrossRoad 229/763, Chapel 167/832, Connector_01 122/743, FourWayConnect 103/1085, LowPyramid 101/1215,
  Hallways 89/763?, Cemetery_01 75/401, CorridorCrypt 72/489, TorchboundVault 67/940, Vault 32/401, Cemetery_02 26/570, Library 0/1050.
  Original ruin is mostly: ruined brick columns, ruined wall segments, floor debris/rubble decals, broken balustrades, roots, plus skeleton piles.

## 6. Lights and props of note
- Light actors (`PointLight` classes, count; intensity/radius not decoded): Chapel 84 warm, Library 28 cool blue, Vault 25 + 11 spot warm yellow, LowPyramid 41 warm grey, FourWay 15, Hallways 17, Cemeteries 5..10 cool blue, corridors 2..7.
- Candle BPs: `BP_Candle_A`, `BP_CandleWall(On)`, `BP_Candles02/08`, `BP_CandleHolder_Bronze`, `BP_TorchBold02_On`, `BP_DungeonDown_IndicatorTorch`,
  `SM_Candelabra_Hanging_Lit_01`; hanging `BP_Chain`; `BP_FogSheet`; `BP_LightBeam` (Vault z 2420); `BP_FX_Placer_FlyingBook` (Library).
- Gameplay props placed: `BP_AltarOfSacrifice`, `BP_PedestalPortal`, `BP_FloorPortal`, `BP_FloorLever`/`WallLever`, `BP_FloorSpikes`, `BP_Portcullis`, `BP_CryptSecretWallDoor02`,
  `BP_GameObjectLinker` (links levers/doors), `BP_CommemorativePlaque`, `BP_Statue01/02`.

## 7. Limitations
- BP actor properties (spawner ids per instance, door states), lights' intensity/radius, Brush/volume shapes, module placement and layout tables are not decoded.
- Mesh sizes only where collision boxes exist; `SM_Column_Big_03`, `SM_Cross`, `SM_Railing1_*`, `SM_Wall_1_*`, `SM_Column1_*` have no convex bounds.
- Actor world transforms are root-component local values; actors attached to others (parents) were not resolved (most StaticMeshActors are roots).
- Chapel/Library rim openings, exact opening count of Cemetery/LowPyramid sockets, Cemetery_03/Sanctum/UndergroundAltar were not analysed.
- Side orientation: this note calls -Y "N"; the layout map's "North" label at +8795 X suggests UE +X may be map north **[I]** - do not rely on compass labels.
