# DakaDaka 3D asset pipeline

Use Blender 5.2 LTS with the project PowerShell wrapper for reproducible authoring, validation and preview. Use the existing Unity Pipeline MCP for Edit Mode import, asset inspection and an isolated prefab check. If a generated asset adds value, use the project Meshy workflow and ask for the exact cost approval before submitting a paid task. See [installation and recovery](INSTALLATION.md), [tool registry](TOOL_REGISTRY.md), [project skills](SKILLS_REGISTRY.md) and the [verified results](TEST_REPORT.md).

Agents can choose [optional Blender add-ons](INSTALLATION.md#optional-blender-add-ons) based on the task and local availability. The Blender-to-Unity workflow and verification also work with Blender's native tools and the project scripts.

## Keep a series consistent

1. **Brief.** Select the production family and intended camera in the [visual bible](VISUAL_STYLE.md). Open its reference images. Record the traits to preserve, allowed differences and reference revision in the [asset style card](ASSET_STYLE_CARD.md). The card includes a filled crypt prop brief.
2. **Concept.** Give the artist or generator the card and the selected images. Where a tool only accepts text, carry the images forward to review. Inspect silhouette, construction and dominant materials at display size. For a new family, keep the first representative provisional until the owner selects its look. For an established family, use its accepted representative across the batch.
3. **Production.** For 3D, follow the Blender and Unity steps below. Keep the source concept, preserve the shared materials where appropriate, and compare the import against the same reference. For inventory icons render the game model using the existing [item icon renderer](../../Assets/Emberdelve/Editor/EmberdelveItemIcons.cs) and compare within the inventory footprint.
4. **Review and revision.** Run the [style review skill](../../.agents/skills/dakadaka-style-review/SKILL.md). Record the observed difference and a frame to repeat after correction. A concept decision covers shape and surface intent. Game asset acceptance follows the project's in-game procedure.
5. **Library.** Keep the source, revision, reference IDs or paths, settings, comparison and decision in the asset's existing report. Add a durable image and decision to the bible when a family reference is accepted. If a generator changes, replay a representative card against the same images before applying it to the rest of the series.

## Produce an asset

1. Inspect the existing art, game camera, attachment, expected movement and relevant gameplay data. Record the asset's source, dimensions, pivot, axes, material budget, target triangle count and expected clips. For generated inputs follow [the asset source rules](../ASSET_PLAN.md#asset-sources-and-usage-rights).
2. Block out mesh and silhouette in Blender. Compare actual multiview previews against the brief, revise and check the new render. Author UVs and materials. Add skinning, sockets and clips when the asset needs them.
3. Run the [validator](BLENDER_WORKFLOW.md) and check anything that requires visual judgment, including shared texture atlas, part intersections, grip, joints or seams. Save the source and report.
4. Export FBX and verify scale, orientation and animation over the [Unity round-trip](UNITY_IMPORT_WORKFLOW.md). Use GLB for interchange when the recipient supports it.
5. Review production use under [the project visual procedure](../../Tools/LocalTesting/unity-tester/references/graphical-review.md). Record the preview, Unity proof, remaining limitations and acceptance status.

## Reproduce the smoke

From the primary checkout in PowerShell:

```powershell
git rev-parse --show-toplevel
& .\Tools\Art\AssetPipeline\Test-Environment.ps1 -ReportPath Logs/ai-pipeline/smoke/environment.json
& .\Tools\Art\AssetPipeline\Invoke-Smoke.ps1 -Video
```

By default, Blender writes the editable scene and FBX and GLB exports to `Tools/LocalOnly/Fixtures/Smoke`. It writes metrics, PNGs and an MP4 to `Logs/ai-pipeline/smoke`. Use the [Unity workflow](UNITY_IMPORT_WORKFLOW.md) to generate and archive the isolated prefab. Evidence and intermediate files belong outside the production Assets tree. For actual production paths, keep editable sources under `SourceArt` and use the corresponding existing Unity asset family under `Assets/Emberdelve`.

See [current machine setup and live status](TOOL_CONNECTIONS.md) for the 28 November follow-up.
