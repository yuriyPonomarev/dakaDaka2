---
name: dakadaka-character-rigging
description: Create or evaluate Blender armatures, IK/FK, weights, deform clips, retargeting, weapon sockets or Unity Humanoid and Generic avatars for DakaDaka.
---

# character rigging

Use the project [asset pipeline](../../../Docs/AI-Pipeline/README.md) and [asset standards](../../../Docs/AI-Pipeline/ASSET_STANDARDS.md).

- Inspect the current Unity avatar, bone paths, sockets, root motion policy and supported clips. Pick Humanoid when the verified humanoid avatar and retargeting are required. Use Generic for props, creature-specific rigs or rigs with an explicit custom hierarchy.
- Separate control and export skeletons when tools require it. Bake evaluated animation on the deform skeleton, preserve the rest pose and sockets, normalize vertex weights, and check influence count. Inspect forearm twist and extreme shoulder, knee, and hip poses. Confirm orientation and unit scale after Unity import.
- Hanging cloth on a monster (skirt, tabard, cape) is simulated in Unity. Keep each piece a separate skinned object named `Cloth_<Part>`, with its top edge on the bone it hangs from, and leave it out of the merged game mesh (`bake_game.py cloth=<spec.json>`). Then add its Unity bake. See [Blender](../../../Docs/AI-Pipeline/BLENDER_WORKFLOW.md#hanging-cloth-that-unity-simulates) and [Unity](../../../Docs/AI-Pipeline/UNITY_IMPORT_WORKFLOW.md#simulated-cloth).
- Example: use the Generic fixture to verify bone bindings, then measure a character's shoulder and elbow deformation on the target rig. Finish with a rig source, clips, rest/extreme views, a weight report and the Unity Avatar check.
