# Unity import workflow

The main Editor at `DakaDaka_clean_handoff` is for Edit Mode inspection and authoring. Use `unity_ci` and the existing harness for automated Play, scene opening for runtime review and network gates. Check `editor_status` before mutation and verify the project path and stopped Play state. See [the Unity pipeline contract](../../AGENTS.md#unity-pipeline).

## Fixture

1. Run the Blender smoke from the primary checkout. Read `Tools/Art/AssetPipeline/unity_fixture.csx` and pass its UTF-8 contents to `unity.script_eval`. It checks the project identity, rejects Play Mode, refuses an existing test folder, and uses an isolated preview scene.
2. Review the result and `Logs/ai-pipeline/smoke/unity-report.json`. The script imports the FBX with file scale and Generic Avatar, assigns three URP Lit materials, creates a controller and box collider, samples the imported clip, saves a prefab and exports a self-contained Unity package. Unity's existing item-preview code renders an isolated PNG.
3. Check Unity Console and open scene status before and after. The script cleans up its own isolated test folder. The exported prefab package remains under `Logs/ai-pipeline/smoke`. The collider is a rest-pose bounding box for import proof. An animated gameplay collider needs the matching runtime behavior.

## Production import

- Inspect the target ModelImporter and prefab before changing them. Retain existing Unity GUIDs. Compare the bind/rest dimensions and root forward direction against a known object. Use Humanoid when the project needs its retargeting; verify the actual Avatar. For Generic use a deliberate root hierarchy, clip ranges, looping and root motion policy.
- Map base color, normal, and metallic/smoothness to the approved URP material path. Match texture sRGB, normal usage and alpha settings. Inspect point filtering and atlas padding if the asset uses the local pixel-art study convention. Avoid imposing that convention on all art.
- Inspect the assigned prefab, attach points, collider, bone references, optional LOD Group, Animator states, and first/third-person pose. Sample clips and compare the rendered result with the brief. Record actual editor and runtime evidence separately.

The existing Unity Pipeline provides inspection, imports, script evaluation and focused test entry points. CoplayDev remains a candidate for an independently verified setup. See [configuration](INSTALLATION.md).
