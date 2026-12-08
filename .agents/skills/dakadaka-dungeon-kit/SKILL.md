---
name: dakadaka-dungeon-kit
description: Create or review modular DakaDaka dungeon architecture and furniture, including crypt walls, floors, ceilings, arches, gates, stairs, columns, torches and chests.
---

# dungeon kit

Use the project [asset pipeline](../../../Docs/AI-Pipeline/README.md) and [asset standards](../../../Docs/AI-Pipeline/ASSET_STANDARDS.md). Shapes, stone colour and light of crypt architecture follow the [environment style](../dakadaka-environment-style/SKILL.md).

- Inspect the production module prefabs, connectors and relevant design data. For crypt architecture start with `Docs/Tasks/DARKER_MODULE_REFERENCE_20261122.md` and the local reference contract in `AGENTS.md`. Record what the reference establishes and retain original geometry, textures and layout where needed.
- Measure the existing connector and floor grid in Unity, including y offsets, facing and pivot convention. Author stable seams, support depth, modular UV alignment and collision. Use separate assets for moving parts. Test mirror orientations, threshold walking and near/far camera sweeps over more than one seed.
- Example: join a stair landing to two hall modules and inspect tread risers, side contact, collision and coincident opaque faces. Verify with `Tools/LocalTesting/unity-tester/references/graphical-review.md`. Finish with exact mesh/module paths and visible evidence of joins.
