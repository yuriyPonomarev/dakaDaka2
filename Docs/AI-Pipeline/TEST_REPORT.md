# Asset pipeline verification

Later on 28 November: see [external installation and connection evidence](TOOL_CONNECTIONS.md). Network acquisition now works and local packages are installed; the original audit below is historical. Host activation and Codex registration still have separate permission/process blockers.

28 November 2026, DakaDaka development checkout. Windows x64 build 26300, RTX 5070 with driver 610.88 and 12,227 MiB VRAM. Approximately 159 GB free on C: at audit. C: and D: were visible. CIM process enumeration was denied. The live Unity MCP provided the process role, project path and editor state independently.

## Tools

| Tool | Version | Installed | Configured | Live proof | Status |
|---|---|---|---|---|---|
| Blender | 5.2.5 LTS | Yes, plus local 5.3 | Project wrapper | bpy, FBX/GLB, Eevee, CUDA, OptiX and H.264 | PASS |
| Git / Python / Node / npm / uv / uvx | 2.51.0 / 3.10.11 / 24.21.0 / 11.19.0 / 0.6.3 / 0.6.3 | Yes | Existing PATH | All version probes passed | PASS |
| Codex Desktop and bundled CLI | 26.1120.6357.0 / 0.171.0-alpha.13.2 | Yes | Explicit bundled executable | CLI version and MCP list passed. App-server startup failed in the restricted shell. | PARTIAL |
| DCC MCP Blender and DCC agent plugin | No local version | No | Pending | Blender import probes false. DCC core dependency absent offline and PyPI failed after three retries. | FAIL |
| EL4CTEO Agent Skills / Blender Modeler | No local version | No | Pending | The sources and documented Windows routes were reviewed. Local GitHub was unreachable. | FAIL |
| MCP for Blender / visual Codex plugin | No local version | No | Pending | Offline uv lookup found no package. Plugin documentation verified. | SKIPPED |
| Blender extensions | Local 5.2 user extensions absent at audit | No | Pending | Rigify and convenience extensions reviewed. QuadriFlow operator present. | PARTIAL |
| Unity Pipeline MCP | Editor 6000.2.5f1, URP 17.2.0 | Yes | Existing main bridge | Editor state, current scene, Console, hierarchy, FBX, prefab, URP render and Edit Mode tests. | PASS |
| Unity CLI | 1.0.1 | Yes | Existing | Main registration was visible on 7801. CLI status returned `STATUS_ALL_UNREACHABLE` in this shell. | PARTIAL |
| CoplayDev Unity MCP | No local version | No | Pending | Upstream install and release compatibility reviewed. Existing Unity Pipeline passed the needed Edit Mode proof. | SKIPPED |
| Meshy hosted MCP | Hosted | Yes | Existing | Free balance call returned 657 credits. No paid requests. | PASS |
| Local Meshy CLI and MCP registration | CLI 0.8.5 | Yes | Existing | CLI sees an environment credential. The authenticated API check failed; local Codex MCP is listed only. | PARTIAL |
| Blockbench / Blockbench MCP | No local version found | No | Pending | Official Windows and bundled JS bridge route reviewed. Network needed. | SKIPPED |
| DakaDaka project skills | Nine new project workflows | Project files present | Project scope | Project skills used directly for the fixture. Fresh Codex discovery probe blocked. | PARTIAL |
| Unity CI bridge / Play | Editor 6000.2.5f1 | Configured mirror | No active CI connection | `unity_ci` returned no Pipeline instance. | SKIPPED |

## Integration checks

| Test | Result | Evidence |
|---|---|---|
| A · Blender CLI | PASS | `.blend`, FBX and GLB saved. Seven Eevee views, wireframe, clay and GPU previews. Blender reopened the H.264 file as 400 × 400, 36 frames, 24 fps. |
| B · Blender MCP | FAIL | DCC MCP install blocked before a live MCP call. The equivalent mesh, material, UV, armature, save, export and preview operations passed through the Blender CLI/Python API. |
| C · Low-poly weapon | PASS | 240 triangles, 1.115 m, four closed parts, three distinct materials across four meshes, zero degenerate geometry or UV overlap in the source meshes. Inspected actual Blender and Unity views. |
| D · Rigging and animation | PASS | Two-bone bound fixture, normalized weights and an imported Generic `FixtureSweep` clip with 20 bindings, 1.458 s. Sampling `FixtureRig/Grip` produced 30.10° rotation. Rigid skinning was exercised; anatomical joint deformation is outside this fixture. |
| E · Unity integration | PASS | Unity read four skinned meshes, 240 tris, URP material assignments, valid Avatar, Animator Controller, BoxCollider and prefab. It measured 0.278 × 1.115 × 0.060 m with blade up. Unity archive contains the prefab, importer, controller and three materials. The EditMode locomotion fixture passed 7/7. Main scene before and after was Emberdelve_ModularCrypts and reported clean. Console reported zero errors. Isolated preview was rendered and the test directory removed. |
| F · Meshy | PARTIAL | Hosted balance passed. Existing Meshy sword GLB opened in Blender at 710 tris and 0.952 m. Validator found two degenerate triangles in that source. CLI balance returned `fetch failed (ENOTFOUND)`. |
| G · Skills discovery | PARTIAL | Nine project skill files and linked project paths are present. Validation and visual-control instructions were applied. Fresh app-server probing failed with SQLite code 14, then OS access denied after moving its SQLite state to a temporary directory. Upstream skills remained unavailable. |
| H · End-to-end | PASS in Edit Mode | Blender creation, geometry and UV inspection, review, FBX, Unity import, prefab and Unity render completed. CI Play checks remain open. |

## Blockers and recovery

- Package installation: GitHub failed with `getaddrinfo() thread failed to start`. PyPI returned DNS error 11001 after three retries with a writable temporary uv tool directory. Offline uv found neither DCC Core nor MCP for Blender. An authorized network-enabled session with package and user-profile access is required to finish the external installs and register them.
- Local account check: existing Meshy credentials were detected without recording them. The hosted MCP returned the balance, while the local API endpoint was unreachable. Repeat the CLI call from a reachable environment to verify that the local account matches. No new key is required for the current hosted workflow.
- Unity: use the working MCP when local CLI loopback is unavailable. An active CI mirror and the project process-ownership checks are required for automated Play. Unity CLI 1.1.0 is available. The installed 1.0.1 was retained.
- Project skills: retry `skills/list` from an authorized Codex session rooted at this checkout. Verify each upstream skill after install. Sources and project instructions remain reviewable directly in the checkout.

## Evidence and changes

Paths below are relative to the development checkout:

- `Tools/LocalOnly/Fixtures/Smoke/FixtureSword.blend`, `FixtureSword.fbx`, `FixtureSword.glb`, `FixtureSword.unitypackage`.
- `Logs/ai-pipeline/smoke/views/three-quarter.png`, `views/animation-0001-0036.mp4`, `wire/`, `clay/`, `fixture-contact-sheet.png`, `unity-preview.png`.
- `Logs/ai-pipeline/smoke/fixture.json`, `unity-report.json`, `meshy-sword.json`, `environment.json`.
- Reusable project code lives in `Tools/Art/AssetPipeline/`. The registry covers project skills created under `.agents/skills`.
- The development contract and current-work log link to these notes. No user config, PATH, MCP servers, Unity package manifest or gameplay source needed an edit. No backup was required. No commit or push.

Use Blender CLI/Python → JSON and actual visual review → FBX → existing Unity Pipeline MCP as the confirmed route. Inspect reports and renders for every production asset.
