# Unity import workflow

The main Editor at `DakaDaka_clean_handoff` is for Edit Mode inspection and authoring. Use `unity_ci` and the existing harness for automated Play, scene opening for runtime review and network gates. Check `editor_status` before mutation and verify the project path and stopped Play state. See [the Unity pipeline contract](../../AGENTS.md#unity-pipeline).

## Fixture

1. Run the Blender smoke from the primary checkout. Read `Tools/Art/AssetPipeline/unity_fixture.csx` and pass its UTF-8 contents to `unity.script_eval`. It checks the project identity, rejects Play Mode, refuses an existing test folder, and uses an isolated preview scene.
2. Review the result and `Logs/ai-pipeline/smoke/unity-report.json`. The script imports the FBX with file scale and Generic Avatar, assigns three URP Lit materials, creates a controller and box collider, samples the imported clip, saves a prefab and exports a self-contained Unity package. Unity's existing item-preview code renders an isolated PNG.
3. Check Unity Console and open scene status before and after. The script cleans up its own isolated test folder. The exported prefab package remains under `Tools/LocalOnly/Fixtures/Smoke`. The collider is a rest-pose bounding box for import proof. An animated gameplay collider needs the matching runtime behavior.

## Production import

- Inspect the target ModelImporter and prefab before changing them. Retain existing Unity GUIDs. Compare the bind/rest dimensions and root forward direction against a known object. Use Humanoid when the project needs its retargeting; verify the actual Avatar. For Generic use a deliberate root hierarchy, clip ranges, looping and root motion policy.
- Map base color, normal, and metallic/smoothness to the approved URP material path. Match texture sRGB, normal usage and alpha settings. Inspect point filtering and atlas padding if the asset uses the local pixel-art study convention. Avoid imposing that convention on all art.
- Inspect the assigned prefab, attach points, collider, bone references, optional LOD Group, Animator states, and first/third-person pose. Sample clips and compare the rendered result with the brief. Record actual editor and runtime evidence separately.

## Simulated cloth

Every monster import with hanging cloth (skirt, tabard, cape) connects it to the cloth simulation before the prefab is accepted. The Blender side is in [the Blender workflow](BLENDER_WORKFLOW.md#hanging-cloth-that-unity-simulates). The design, budget and measurements are in [the cloth report](../Tasks/MOB_CLOTH_20261201.md).

1. Check the import. Each simulated piece must be its own skinned renderer named `Cloth_<Part>`, or carry a distinct prefix such as the knight's `Madder tabard`. The prefab must contain the model as a nested instance, so the bake can reach the imported mesh.
2. Add a `Spec` to `Assets/Emberdelve/Editor/EmberdelveMobCloth.cs`, with:
   - the prefab path, the anchor bone (Hips for skirts, Chest for capes) and the renderer prefix;
   - a unique `gridName` for each cloth on the monster;
   - `ringAroundAnchor` for a cape that wraps the torso;
   - `columns` × rows giving 40-100 points;
   - the pinned-row depth (shoulder or belt parts above it keep their authored skin);
   - the row follow rates and gravity: for cloth that should swing freely, wrap the rates in `LooseRows` and use `LooseGravity` (the archer's and the Ember Keeper's cloth); full rates keep it close to the drape (the knight's tabard);
   - body capsules between bone pairs: the legs, plus the arm and chest for capes.
   Copy the nearest existing spec: `OathbrokenTabard`, `SaltmarshSkirt`, `SaltmarshMantle`, `BellKeeperCape` or `BellKeeperStole`.
3. Call the bake from the prefab builder right after it saves the prefab. Examples: `EmberdelveOathbrokenKnight` and `EmberdelveRosterEnemies.BuildArcherVisual`. A rebuild must never drop the cloth. Add a menu item for a manual rebake.
4. Read the bake log line: renderers, grid points and capsule radii. Each radius is measured from the body skinned to that bone, leaving every `Cloth_*` renderer out. A skeleton's limbs give the 4 cm minimum. A capsule much wider than the limb it stands for means other clothes skinned to that bone were measured. The Bell Keeper's belt linen, skinned to the thighs, made a 15 cm thigh. Fix such a capsule with `capsuleRadius`. A grid far outside 40-100 points means the spec needs another look.
5. Step the clips in Edit Mode at 30 Hz with `MobClothSimulation.Simulate`, or walk the visual with `Tools/Art/ClothSwingProbe.cs` on a mirror (it prints how far the hem moves). The solver behaves alike at every frame rate. Check four things:
   - no NaN;
   - no point inside a leg or arm capsule while standing or moving;
   - the cloth settles back to within a few centimetres in Idle;
   - edge stretch no worse than the imported skin on the same clip.
   `MobClothTests` and the archer and Bell Keeper numbers in the report are the reference. A piece that stretches more than its authored skin is better left skinned. The Bell Keeper's 27 cm belt linen, which follows the thighs, is one example. Leave it out of the `cloth=` spec.
6. Look at it in motion on the mirror (`Tools/Art/OathbrokenKnight/KnightClothReview.cs` records a close-up), and record the result in the asset's report.

The cloth is presentation only. `ClothBudget` decides per frame which monsters simulate, so there is nothing to wire for the network or the server.

The existing Unity Pipeline provides inspection, imports, script evaluation and focused test entry points. CoplayDev remains a candidate for an independently verified setup. See [configuration](INSTALLATION.md).
