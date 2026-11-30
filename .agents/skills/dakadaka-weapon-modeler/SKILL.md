---
name: dakadaka-weapon-modeler
description: Author or revise DakaDaka game weapon and shield meshes such as swords, axes, maces, daggers, spears and bows, with first-person and third-person size, pivots, sockets and UVs.
---

# weapon modeler

Use the project [asset pipeline](../../../Docs/AI-Pipeline/README.md) and [asset standards](../../../Docs/AI-Pipeline/ASSET_STANDARDS.md).

- Inspect the matching item asset, view model, grab offsets, third-person attachments and animation. Choose a triangle budget by camera coverage. Retain pivot and axes when replacing an existing model.
- Put the model pivot on the established grip. Measure total length, usable handle length, and the support hand, guard, and shield centers. For a bow use separate parts when the animation flexes limbs or moves the string. Inspect at retrieval distance and through the actual first-person camera at idle, attack and block.
- Example fixture: generate `FixtureSword.blend` via the pipeline README and compare the 1.115 m measured length with Unity. Finish with FBX, UV/material check, fit and hitbox evidence. Keep existing gameplay hitboxes and timing unless they are in scope.
