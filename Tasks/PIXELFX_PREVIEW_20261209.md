# Pixelfx preview — 9 December 2026

The preview is at `Assets/Emberdelve/Scenes/PixelfxPreview.unity`. Open it and enter Play. All three effects replay together every four seconds. In the Game view, `1`, `2`, and `3` replay the splash, pickup flash, and dust respectively. `Space` replays all three. The camera uses the game's 68° vertical FOV and the standing player prefab's 1.66 m eye height. The scene uses the existing `Crypt_Entry` environment, with scene-local preview lighting and a shallow puddle prop.

## Imported assets

Pixelfx source checkout: sibling `../pixelfx-upstream-20261209`, commit `5294518ce7c72e48b6100a744596e0acf57f2826`. `Assets/Emberdelve/Art/ThirdParty/Pixelfx/` contains the MIT license, upstream notices, palette options, SHA-256 hashes, exports and original JSON timing. Only the three exported effects were imported. Each sheet was produced by running `node tools/render.mjs <effect> --sheet --no-actor --opts '<options from manifest.json>'` from the pinned clone.

| Catalog effect | Prefab in `Assets/Emberdelve/Prefabs/VFX/Pixelfx/` | Atlas | JSON timing | Unity size |
|---|---|---|---|---|
| `water/splash` | `PixelFx_Splash.prefab` | 1232 × 1100 | 76 × 33 ms | 124 px/m |
| `pickups/collect-burst` | `PixelFx_PickupFlash.prefab` | 784 × 648 | 42 × 33 ms | 130 px/m |
| `impacts/heavy-landing` | `PixelFx_DustCloud.prefab` | 880 × 800 | 49 × 33 ms | 104 px/m |

The builder slices the sheets into native sprites using the JSON rectangles and converts the frame durations into cumulative millisecond endpoints. At runtime, `PixelFxPlayer` plays a one-shot on enable and exposes `Play()` for replay or pooling. The textures are uncompressed RGBA with Point filtering and mipmaps off. All three prefabs use the transparent URP Sprite Unlit material with depth testing and no depth writes. The pickup uses the camera's rotation and anchors at the burst center, 30 source pixels above the sheet's ground origin. The puddle splash and dust use their exported ground pivots and are anchored to floor contact points, with a small surface offset. The watered-down teal, warm gold and lighter stone palettes were chosen for the crypt.

To regenerate the Unity output after exporting, run from the project root using the connected authoring Editor.

```powershell
unity command script run --project-path (git rev-parse --show-toplevel) -- --file Tools/Art/BuildPixelFxPreview.cs --entry BuildPixelFxPreview.Build
```

The test scene is opened directly for review. The three prefabs are staged for evaluation in the preview scene.

## Verification

- Unity 6000.2.5f1, URP 17.2.0, `PC_High`, Direct3D 11 on Windows. The active platform was `StandaloneWindows64`. Scope was the visible Unity Editor Play Mode on the synchronized review mirror, with an isolated profile. A standalone Player build remains unverified.
- At 1280 × 720, all three effects were visually distinguishable at the normal 4.8–5.8 m framing and at 6.8–7.7 m. The low dust cloud was subtler than the other two at the far position. The second version placed the surface effects on clear tiles and increased the size and contrast of the dust. No opaque atlas borders were visible. A foreground opaque block fully occluded the pickup flash. The flash faced the camera in each pass.
- SHA-256, transparent/partially transparent/opaque atlas pixels, every imported Unity rect, frame reference and accumulated duration were checked against the originals. The focused `RaidReadabilityTests` fixture passed 10/10 in `Logs/runs/20261209-132251-675/`.
- `Logs/acceptance/pixelfx-20261209-r2/` contains the 11.67 s Unity Recorder MP4, normal/far/occluded screenshots, runtime measurements and verification summary. The 30 fps video and the stereo 48 kHz AAC game audio decoded successfully. The review Editor exited and the development Editor stayed open.
- The harness planner was broad in the mixed checkout. Verification was scoped to the existing readability fixture and the dedicated effect scene. Existing dirty material files were preserved and the authoring Editor's incidental `.mat` changes were restored byte-for-byte from the checkpoint. Unity generated `.meta` files for two pre-existing untracked partial scripts on import.

## LowPolyCrypt comparison

The same prefabs were staged for recording in `Assets/DakaDakaLowPolyTest/LowPolyCrypt.unity` on the isolated review mirror. This used its original lights, player eye camera, torch and sword. The recording helper placed the effects in front of the tombs for two views from 2.4–3.7 m at 68° FOV. The first attempt's view passed behind the skeleton's shield, which hid the splash. The final recording moved the camera to the adjacent aisle and shows the splash at left, the pickup flash at center and the dust at right. The low-poly scene placements were made in memory for the recording.

`Logs/acceptance/pixelfx-lowpoly-20261209-r2/` contains the video with game audio, screenshots and measurements. Replay the review with `Tools/Art/RunPixelFxReview.ps1 -LowPoly -Tag <fresh-tag>` after synchronizing the review mirror. The focused readability fixture passed 10/10 in `Logs/runs/20261209-133521-585/`.

## Pixelfx on the 3D hand torch

`fire/torch` was evaluated on the first-person hand torch in `LowPolyCrypt`. `Tools/Art/ExportPixelFxTorch.mjs` renders the pinned pixelfx source with the illustrated hardware omitted, a reduced baked halo, and the pivot at the flame base. The MIT notice accompanies the 720 × 720 RGBA sheet in the evidence directory. `RunPixelFxReview.ps1 -TorchAtlas <atlas-directory> -Tag <fresh-tag>` puts the 60 frames on the existing torch-head transform in Play Mode at 61 px/m using the Point-filtered URP sprite material. The torch model masks the flame through the cage and the scene's point light continues flickering. The comparison uses the unmodified first-person torch pose, so some sparks and smoke rise out of the top of the frame.

`Logs/acceptance/pixelfx-torch-3d-20261209/pixelfx-torch-3d.mp4` shows the original flame for 2.1 s, then the Pixelfx flame as the player camera moves and turns. Verified on the isolated review mirror in Windows Editor Play Mode using URP PC_High with DX11, 1280 × 720 at 30 fps. The MP4 and the silent scene audio track decoded successfully. `HandheldTorchTests` passed 2/2 in `Logs/runs/20261209-135503-206/`. The effect was staged in memory for the comparison.

## Third-person torch view

The third-person review uses the playable Warrior class model and Pitch Torch, posed through `RemoteWeaponPresentation` in its normal idle. The review camera uses the existing `LowPolyCrypt` at 68° and orbits the Warrior's right side at 2.28 m, from 144° behind to 38° in front. The 60-frame torch effect uses the same 61 px/m scale, mounted at the gameplay prefab's flame socket. The sprite turns toward the camera around the vertical axis. The mesh, default torch light and weapon pose come from the game. The existing light blooms strongly on the Warrior's helmet and shoulder at some angles. This was an in-memory visual evaluation of the flame.

`Logs/acceptance/pixelfx-torch-third-person-20261209/` contains the eight-second Play Mode video and rear, profile and front three-quarter stills. The torch origin follows the hand socket and the sprite pivot follows the flame socket throughout the test (both deviations recorded as 0.00 mm). Windows Editor with URP PC_High, Direct3D 11, 1280 × 720 at 30 fps. The MP4 and the silent scene audio track decoded successfully. `HandheldTorchTests` passed 2/2 in `Logs/runs/20261209-140321-560/`. To reproduce, add `-ThirdPerson` to the torch review command.

## 3D voxel torch

`Assets/Emberdelve/Prefabs/VFX/Pixelfx/PixelFx_VoxelTorch.prefab` is a reusable volumetric preview with the pivot at the flame base. `Tools/Art/BuildPixelFxVoxelTorch.cs` uses the pinned `fire/torch` export and its frame durations. Each horizontal pixel run becomes an elliptical section of a 3D voxel mesh. The source palette, timing and animated silhouette are retained, and rising flames, sparks and smoke gain animated depth. Meshes contain only exposed cell faces. Fire writes depth and smoke alpha-blends in URP. The renderer is independent of the camera orientation and the equipped torch provides the flickering point light.

The 60 frames loop over 1,980 ms at a voxel size of 1/61 m. Individual frames have 6,400–8,200 vertices. The shared mesh file is 17.0 MB on disk in Unity's text serialization. The assets were evaluated on one equipped torch in the isolated review Editor. The MIT license in the generated asset folder covers the Pixelfx-derived data. To regenerate, export the flame atlas with `Tools/Art/ExportPixelFxTorch.mjs`, then invoke `BuildPixelFxVoxelTorch.Build` with the atlas directory using Unity Pipeline. Use the existing review command with `-ThirdPerson -Voxel` for the capture.

The first visible pass found that the opaque fire was lost during depth priming. Rendering the fire in the URP transparent stage with depth writes, before the blended smoke, restored the flame in all three views. `Logs/acceptance/pixelfx-voxel-torch-20261209-r2/` contains the final 9.7 s H.264 recording and stills. The first 1.7 s show the 2D reference from the same camera, followed by the voxel flame and the 106° orbit. The runtime displayed all 60 meshes with up to 0.262 m of depth across the effect and measured 0.00 mm separation from the torch socket. The footage is from Unity 6000.2.5f1 Windows Editor Play Mode, URP `PC_High` with Direct3D 11, 1280 × 720 at 30 fps. The focused `HandheldTorchTests` fixture passed 2/2 (`Logs/runs/20261209-141505-442/`). The existing point light still blooms on the helmet at some angles. The mesh effect is available as a standalone prefab and the game integration awaits style review.

## Round flame revision

The owner asked for a circular cross-section. The existing prefab now builds the flame core as a tapered surface with 24-sided circular rings. The connected flame pixels drive each ring's radius, height, centre shift and colours. Adjacent rings smooth the silhouette. Detached embers use small rounded meshes, and the smoke retains its pixel texture and spatial motion. The existing socket, 1,980 ms loop and room lighting are used for the comparison.

The runtime check measured 1,444 sections across all 60 animated meshes. The largest X/Z diameter difference and the angular radius variation were both below 0.001 mm. The generated mesh file is now 12.74 MB. `Logs/acceptance/pixelfx-round-torch-20261209/` contains the 12.8 s Play Mode recording, the three orbit stills and the close-up from above. The recording switches to the circular 3D version after 1.7 s. The MP4 and the silent scene audio track decoded successfully. `HandheldTorchTests` passed 2/2 (`Logs/runs/20261209-143417-815/`).

## Original low-poly flame with Pixelfx accents

The owner chose the original low-poly flame with an additional effect. `Assets/DakaDakaLowPolyTest/LowPolyCrypt.unity` now has `Assets/Emberdelve/Prefabs/VFX/Pixelfx/PixelFx_TorchAccents.prefab` parented at the hand torch's flame base. The accent bake uses the detached Pixelfx embers and a faint smoke plume, compressed vertically to stay near the existing first-person flame. The eight native flame meshes still flicker through `LowPolyFlicker` and the existing point light illuminates the room. The scene builder also places the accent prefab, so rebuilding the test scene preserves the effect.

`BuildPixelFxVoxelTorch.BuildAccents` takes the same pinned `fire/torch` atlas directory. `Tools/Art/RunPixelFxReview.ps1 -TorchAccents -Tag <fresh-tag>` records the saved scene. The artifact `Logs/acceptance/lowpoly-torch-accents-20261209/lowpoly-torch-accents.mp4` shows the original flame for 1.7 seconds before enabling the accents in the review. The final Play Mode checks kept all eight original renderers and the native light active, measured 60 distinct accent meshes and confirmed the native flame still flickers. The 8.33 s video and silent scene audio track decoded successfully. `HandheldTorchTests` passed 2/2 (`Logs/runs/20261209-150153-545/`). The higher embers and smoke can leave the top of the frame at the existing first-person framing.
