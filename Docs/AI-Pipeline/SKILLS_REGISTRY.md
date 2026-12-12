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
| [dakadaka-environment-style](../../.agents/skills/dakadaka-environment-style/SKILL.md) | Crypt environment style: masonry forms, the demo's stone colours and lamps ([rule](../Art/ENVIRONMENT_STYLE.md)) | CryptDemoBuilder, review-mirror walkthroughs, walk_compare.py |
| `dakadaka-character-rigging` | Rig structure, weights, retargeting and sockets | Blender, Unity ModelImporter |
| [dakadaka-combat-animation](../../.agents/skills/dakadaka-combat-animation/SKILL.md) | Author full-body motion, locomotion, equipment carry and transitions | Blender, clip data, Unity mirror |
| [dakadaka-animation-executor](../../.agents/skills/dakadaka-animation-executor/SKILL.md) | Own each animation revision, its numbered MP4 and the handoff back to the assigned director | Game camera or authoring preview, collaboration |
| [dakadaka-animation-art-director](../../.agents/skills/dakadaka-animation-art-director/SKILL.md) | Independently review motion, give timecoded corrections and verify the next recording | MP4 playback, frame inspection, current-chat verdict through the coordinator |
| [dakadaka-motion-reference](../../.agents/skills/dakadaka-motion-reference/SKILL.md) | Annotate every source video frame with a full-body skeleton and compare the sampled rig pose | Video frames, timed landmarks, paired renders |
| [dakadaka-animation-contacts](../../.agents/skills/dakadaka-animation-contacts/SKILL.md) | Check weapon/body and arm/arm intersections, grip and foot contacts throughout clips and blends | Evaluated meshes, subframe sampling, re-import |
| [dakadaka-reference-timing](../../.agents/skills/dakadaka-reference-timing/SKILL.md) | Timing card of a reference weapon or mob (hit windows, transition, combo close, guard ready, reaction template) before any animation or timing change ([rules](../Art/REFERENCE_ANIMATION_RULES.md)) | anim_inventory.py, timing_card.py |
| [dakadaka-weapon-body-port](../../.agents/skills/dakadaka-weapon-body-port/SKILL.md) | Port a weapon's third-person body motion from the reference onto our bodies; gaze lean plan | player_tp_study.py, player_bones.py, body_keys.py, stick_compare.py, anatomy audit |
| [dakadaka-mob-animation](../../.agents/skills/dakadaka-mob-animation/SKILL.md) | Mob attack phases, homing, root lunge, additive flinch, stagger, hitboxes and weapon sweeps | timing_card.py, mob_study.py, mob_overlay.py, Blender overlay |
| [dakadaka-motion-qa](../../.agents/skills/dakadaka-motion-qa/SKILL.md) | Check exported body sticks for hand flips, out-and-back blade and joint jumps, compared with the reference | motion_qa.py, stick export batch, AnatomyRangeTests |
| `dakadaka-asset-validator` | Machine-readable geometry, UV and skin checks | Blender, JSON validator |
| `dakadaka-unity-importer` | FBX/import settings, clips, prefabs and gameplay review handoff | Unity Pipeline MCP |
| `unity-3d-prompts`, `meshy-unity-assets`, `tripo-unity-assets` | Existing asset briefs and provider workflows | Project art prompts and provider tools |

External EL4CTEO, blender-modeler and DCC agent skills are pending. The code and workflows above use the normal Codex project-skill layout. See [the test report](TEST_REPORT.md) for discovery evidence and limits.
