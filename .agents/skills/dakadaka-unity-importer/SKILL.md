---
name: dakadaka-unity-importer
description: Import reviewed DakaDaka FBX, textures, avatars, clips, materials, colliders, LOD groups and prefabs into the existing Unity project and verify the result.
---

# unity importer

Use the project [asset pipeline](../../../Docs/AI-Pipeline/README.md) and [asset standards](../../../Docs/AI-Pipeline/ASSET_STANDARDS.md).

- Confirm MCP project path and editor role against `AGENTS.md`. Inspect the existing importer and production prefab. Import into an isolated directory for tests or replace the verified production asset in place to keep its GUID. Choose model scale, axis conversion, read/write settings and rig type from the target workflow.
- Start with URP material mappings used by nearby assets. Name clips and set looping explicitly. Verify Avatar and Animator bindings by sampling an imported clip. Check collider dimensions and pivots in Unity. Add an LODGroup only when the asset or profiling warrants it.
- Example: run the fixture's C# script through Unity MCP in Edit Mode to create and archive an isolated prefab. Inspect Console before and after. Use the CI mirror for automated Play checks. Finish with asset GUID/path, prefab and render/test evidence.
