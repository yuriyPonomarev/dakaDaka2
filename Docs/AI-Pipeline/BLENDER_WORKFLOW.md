# Blender workflow

Use the LTS installation selected by `Find-Blender.ps1`. It honors a configured `BLENDER_EXE`, checks the installed 5.2 version, then uses PATH. `Invoke-Blender.ps1` passes arguments to embedded Python and reports script errors as failed commands.

```powershell
$tool = './Tools/Art/AssetPipeline'
$asset = 'Logs/ai-pipeline/smoke/FixtureSword.blend'
& "$tool/Invoke-Blender.ps1" "$tool/validate_asset.py" $asset Logs/ai-pipeline/smoke/fixture.json --closed --max-triangles 500 --fixture
& "$tool/Invoke-Blender.ps1" "$tool/render_asset.py" $asset Logs/ai-pipeline/smoke/views --video
& "$tool/Invoke-Blender.ps1" "$tool/render_asset.py" $asset Logs/ai-pipeline/smoke/wire --mode wireframe --views front three-quarter --gpu OPTIX
& "$tool/Invoke-Blender.ps1" "$tool/render_asset.py" $asset Logs/ai-pipeline/smoke/clay --mode clay --views front three-quarter --gpu CUDA
```

Omit `--fixture` for general assets. It imposes fixture-specific length, skinning and clip checks. Use `--closed` for closed solids, including opaque hard-surface parts when the brief requires it. Review seam-split vertices, negative transforms, texture dimensions, zero-area geometry, boundaries and local/rest-pose sizes. `--allow-uv-overlap` retains UV measurement and permits declared overlap. `--skip-uv-overlap` omits the per-mesh UV pair calculation for a quick inventory or dense inputs. Shared atlases across multiple objects, modifiers, self-intersections and actual runtime skinning require additional checks.

The renderer supports front, back, left, right, top, bottom and two three-quarter views. `--frame` chooses a sampled pose for T/A, grip, idle or a joint extreme. Use `--frames 1 9 16 24` to render a set of labeled frame files for a contact sheet. `--perspective` enables a presentation camera and `--video` writes an H.264 MP4 over the authored frame range. It opens the source without auto-running embedded scripts and does not save camera or material overrides. It uses neutral studio lights. Use a Unity camera with the intended URP profile for dungeon lighting and first-person motion.

For character work, capture front and side proportions, weight extremes and equipment poses. For architecture, check both connector orientations and near and far play-camera views. Fix issues visible in the renders and rerun the affected checks. See [Blender's CLI reference](https://docs.blender.org/manual/en/latest/advanced/command_line/arguments.html).
