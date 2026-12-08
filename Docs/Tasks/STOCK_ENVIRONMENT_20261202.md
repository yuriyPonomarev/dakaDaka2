# Stock environment models: library, conversion, showroom (2 Dec 2026)

## Request

Owner: find free environment models on open stocks (free3d, archive3d, TurboSquid, clara.io, Sketchfab) to replace what the agents modelled, show them, then download the picks and build a test scene with them. Picks (board numbering): 4, 10, 13, 21, 22, 23, 27, 28, 32, 33, 35, 36, 39, 41, 43, 48, 57, 59, 63, 64, 66, 67, 68, 69, 70, 71, plus the Sketchfab "mossy stone arch bridge" (B1). All models live in `D:\DakaKada_models` (path as the owner typed it), sorted by group.

Board of candidates: https://claude.ai/artifact/FyoUA2nHqBLZSkvyJiBqps (71 models; free3d "personal use" models were left out).

## Licensing (verified on the source pages / Sketchfab API on 2 Dec)

- Sketchfab: 20 models CC BY 4.0 (attribution required), 1 CC0 (27, Virtual Museums of Małopolska). Credits lines: `Assets/Emberdelve/Art/ThirdParty/StockEnvironment/CREDITS.md`.
- TurboSquid free products (21, 22, 23 by Werniech; 66 by Sean Mair; 70, 71 by 3DAssetForge): TurboSquid 3D Model License. No attribution required; the files may not be redistributed on their own, so they must stay out of any public repository or public source bundle. Repository visibility was not checked (no GitHub login in this shell); decide before committing.
- Source pages, creators, exact licenses and SHA-256 of every downloaded and shipped file: `D:\DakaKada_models\manifest.json` and `Assets/Emberdelve/Art/ThirdParty/StockEnvironment/manifest.json`, written by `Tools/Art/StockEnvironment/manifest.py` from `Tools/Art/StockEnvironment/sources.json`.

## Pipeline

1. `Tools/Art/StockEnvironment/convert.py` (Blender 5.2 headless, `--factory-startup --disable-autoexec`): GLB / FBX / .blend in, meshes baked to world space, armature helpers and an author's ground plane dropped (`altar_ruins`: material `Plane001Mat`), FBX in metres with Y up, textures copied byte for byte, `convert.json` with each material's maps, factors, alpha mode and double-sidedness. Loose TurboSquid texture sets are matched by name (BaseColor/Diffuse, Normal, Roughness, Metalness, AO, Spec). Unlit glTF materials take their first image as colour. Output: `D:\DakaKada_models\<group>\<model>\unity\`.
2. Copy to `Assets/Emberdelve/Art/ThirdParty/StockEnvironment/<id>/` with textures capped at 2048 px (the importer's limit; 4K originals stay on D:). 26 models, about 600 MB.
3. `Assets/Emberdelve/Editor/EmberdelveStockEnvironment.cs`: URP Lit materials from the passport (glTF metallic-roughness and loose metal/roughness packed into the URP mask, AO as occlusion, a legacy specular map read as half smoothness), import rules (no cameras, lights, animation, compression; materials remapped by name), and the showroom `Assets/DakaDakaCryptDemo/StockEnvironmentShowroom.unity` with a review route beside it. Menu: DakaDaka/Stock Environment.
4. Review: `Tools/Art/StockShowroomReview.cs`, mirror-only, records a 30 Hz tour along the route plus a still per model.

## Scale (author units to real size)

From measured part sizes: cm-authored models x0.01 (essential kit, coffins, braziers, torch, gate, bones, graves), FPS extras x0.008 (table 0.78 m), cave walls x0.1 (pieces 3.4 m high), unit-normalised models to a real dimension: bridge x9 (9 m long), sarcophagus x0.004 (2.5 m long), skull x0.21, skeleton x0.88 (1.75 m), candelabra x0.85 (1.7 m), lantern x0.0018 (0.45 m with handle), iron maiden x0.08 (2.1 m with head), cage x0.45, door x0.8 (leaf 2.4 m), pottery x0.8, altar ruins x0.12 (arches 3.6 m). These are judgement calls; the showroom shows them for the owner to correct.

## Not done / limits

- 66 Ball and Chain: the free download is a 3ds Max scene (`chain.max`) only; Blender cannot read it. Not converted.
- The working Editor was not running (Unity CLI found no Pipeline instance), so materials and the showroom are built on the review mirror and the generated files copied back.
- Not yet placed in the game's raid scenes; the environment style rule (`Docs/Art/ENVIRONMENT_STYLE.md`) still names the crypt demo's faceted stone. Record the owner's decision in that rule when stock models enter the raid.

## Evidence

- Conversion: 26/26 Blender runs exit 0 (`D:\DakaKada_models\*\*\unity\convert.log`).
- Review mirror `D:\DakaDaka_mirrors\review`, synced by `Tools/Run-All.ps1 -Purpose review -SkipGates -EditMode` (compile + `EnemyAttackVariantTests` 6/6 each time; first run `Logs/runs/20261202-145117-560`). Batch build `EmberdelveStockEnvironment.BatchBuild`: 65 materials for 26 models, showroom with real sizes logged (`Logs/acceptance/stock-showroom-20261202/build.log`). Generated metas, materials, masks, scene and route copied back to this checkout (541 files, GUIDs as generated on the mirror).
- Play tour (`Tools/Art/StockShowroomReview.cs`, 30 Hz, 1920x1080) in `Logs/acceptance/stock-showroom-20261202/`: MP4, phone copy, a still per stop, contact sheet, `result.txt`.
  - Take 1 (139 s, 26 stops): PASS, but too dark to judge, models showed their backs (glTF fronts face +Z), wide kits seen from 30 m. Fixed: models turned to the camera side, showroom light raised above the raid's on purpose, wide kits walked in parts (37 stops).
  - Take 2 (182 s): readable; altar ruins black. Cause: the glTF metallic/roughness factors were dropped (the author's map is all metal, the factor 0). Fixed in `convert.py` (factors recorded) and the mask packer (factors applied); 14 materials across 7 models were affected.
  - Take 3 (182 s): PASS, no console errors; small props (skull, lantern, torch) too small in frame. Fixed: closer and lower camera for small props.
  - Take 4 (182 s, 37 stops): PASS, no console errors; small props framed close. This is the take sent to the owner: `stock-showroom-tour.mp4` (phone copy `stock-showroom-tour-phone.mp4`, 24 MB) and `contact-sheet.jpg`. Earlier takes' results and key stills: `take1/` to `take3/`.
- Not verified: the models in the raid's real lighting and modules, collisions (the showroom models have no colliders), triangle budget in the raid (heaviest: sarcophagus scan 128k, essential kit 235k for 58 pieces, iron maiden 68k).
