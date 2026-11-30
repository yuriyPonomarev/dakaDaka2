# Project skills

These workflows are project-scoped under `.agents/skills/<name>/SKILL.md`. Authoring and validation use the [Blender wrapper](BLENDER_WORKFLOW.md), and Unity work uses the [Unity workflow](UNITY_IMPORT_WORKFLOW.md).

| Skill | Use | Main tools |
|---|---|---|
| `dakadaka-art-style` | Art direction, palette, silhouettes and texture consistency | Blender previews, project art references, Unity |
| [dakadaka-style-review](../../.agents/skills/dakadaka-style-review/SKILL.md) | Compare concepts, renders and icons against a versioned family reference, record revisions and acceptance | Style card, paired images, in-game evidence |
| [dakadaka-low-poly-modeling](../../.agents/skills/dakadaka-low-poly-modeling/SKILL.md) | Reference-driven silhouette, hard-surface topology, cloth fit and scoped triangle budgets | Blender, matched views, re-import |
| [dakadaka-pbr-metal](../../.agents/skills/dakadaka-pbr-metal/SKILL.md) | Forged metal, contact wear, roughness and reflectance diagnosis | PBR textures, two-light review, export |
| `dakadaka-character-modeler` | Character and anatomy, hands and feet, bind-pose mesh | Blender, geometry validator, Unity |
| `dakadaka-weapon-modeler` | Weapon/shield geometry, axes, grips and cameras | Blender, item assets, Unity |
| `dakadaka-first-person-arms` | Forearms, grip constraints, equipment clearance | Blender, Hands and Visual checks |
| `dakadaka-dungeon-kit` | Modular crypt geometry, join depths and door/stair motion | Blender, project references, Unity mirror |
| `dakadaka-character-rigging` | Rig structure, weights, retargeting and sockets | Blender, Unity ModelImporter |
| [dakadaka-combat-animation](../../.agents/skills/dakadaka-combat-animation/SKILL.md) | Author full-body motion, locomotion, equipment carry and transitions | Blender, clip data, Unity mirror |
| [dakadaka-motion-reference](../../.agents/skills/dakadaka-motion-reference/SKILL.md) | Annotate every source video frame with a full-body skeleton and compare the sampled rig pose | Video frames, timed landmarks, paired renders |
| [dakadaka-animation-contacts](../../.agents/skills/dakadaka-animation-contacts/SKILL.md) | Check weapon/body and arm/arm intersections, grip and foot contacts throughout clips and blends | Evaluated meshes, subframe sampling, re-import |
| `dakadaka-asset-validator` | Machine-readable geometry, UV and skin checks | Blender, JSON validator |
| `dakadaka-unity-importer` | FBX/import settings, clips, prefabs and gameplay review handoff | Unity Pipeline MCP |
| `unity-3d-prompts`, `meshy-unity-assets`, `tripo-unity-assets` | Existing asset briefs and provider workflows | Project art prompts and provider tools |

External EL4CTEO, blender-modeler and DCC agent skills are pending. The code and workflows above use the normal Codex project-skill layout. See [the test report](TEST_REPORT.md) for discovery evidence and limits.
