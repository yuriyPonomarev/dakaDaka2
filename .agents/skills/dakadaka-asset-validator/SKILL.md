---
name: dakadaka-asset-validator
description: Measure DakaDaka Blender, FBX or GLB geometry, triangle budget, normals, manifoldness, UV overlaps, materials, transforms, skin weights, clips and export readiness.
---

# asset validator

Use the project [asset pipeline](../../../Docs/AI-Pipeline/README.md) and [asset standards](../../../Docs/AI-Pipeline/ASSET_STANDARDS.md).

- Run `Tools/Art/AssetPipeline/validate_asset.py` via the Blender wrapper in `Docs/AI-Pipeline/README.md`. Record rest-pose world dimensions and source revision. Review every issue and warning before interpreting the result. Use `--closed` only for parts required to be solids. Record mirrored islands, intended open boundaries, UV tiling and seam-split vertices as asset-specific decisions.
- Check texture maps and full atlas overlaps in Blender when parts share an atlas. Review evaluated modifiers, inter-part intersections, naming and animation contact separately. Use JSON evidence plus front, side, three-quarter and wireframe views.
- Example: validate the fixture with `--fixture --closed --max-triangles 500`. Finish with the report, the preview, a Unity round-trip when integration is in scope and a list of unverified checks.
