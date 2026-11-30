# External tool setup

Verified on 28 November 2026 from the DakaDaka_clean_handoff checkout. The directory Logs/ai-pipeline/recheck-20261128 contains the repeatable fixture, MCP replies, tool schemas, screenshots, and the diagnostic JSON. See the [production workflow](README.md) and the [earlier fixture report](TEST_REPORT.md).

| Component | Version | Installed | Configured | Tested | Result |
|---|---|---|---|---|---|
| Blender and bpy | 5.2.5 LTS, Python 3.13.13 | Yes | User PATH and BLENDER_EXE, project wrapper | Eevee and Cycles CUDA/OptiX renders, FBX, GLB, UV, armature, PNG, H.264 | PASS |
| Git, Python, Node, npm, uv, uvx | 2.51.0, 3.10.11, 24.21.0, 11.19.0, 0.6.3, 0.6.3 | Yes | Existing installations | Version probes and package installation | PASS |
| Codex Desktop and CLI | 26.1120.6357.0, 0.171.0-alpha.13.2 | Yes | Existing app and user MCP config | Fresh app-server found 29 Blender, 9 DakaDaka and 4 DCC plugin skills | PASS |
| DCC MCP Blender, Core and CLI | 0.2.30, 0.20.53, 0.23.2 | Yes | Extension enabled and Codex plugin 0.19.125 installed | Direct HTTP with 187 tool schemas. Scene query, mesh creation and change, materials, UV, armature, validation, viewport, blend and GLB passed. | PARTIAL |
| MCP for Blender | 2.3.4, visual Codex plugin 2.1.1 | Yes | Blender addon enabled, protocol 16, loopback 9876 | Scene, Python, geometry and materials, animation frame change, wireframe and shaded viewport PNGs | PASS |
| EL4CTEO / Blender Modeler | 28 workflow skills plus Blender Modeler | Yes | Project skill discovery | Modeler found Blender 5.2.5, ran a geometry audit and wrote clay and shaded turnarounds | PASS |
| DakaDaka project skills | 9 specialized workflows | Yes | Project scope | Discovered by fresh Codex and used for the Blender and Unity fixtures | PASS |
| Blender extensions and native tools | Rigify 0.6.10, Node Wrangler 4.1.0, LoopTools 4.7.7, F2 1.8.5, Extra Mesh Objects 0.4.1 | Yes | All five enabled in 5.2. Native UV and QuadriFlow available. | Addon imports and native operators, authored UV unwrap and rig | PASS |
| Unity Pipeline | Unity 6000.2.5f1, URP 17.2.0, Pipeline 0.9.0-exp.1 | Yes | Main bridge unity, port 7801 | Real scene and Console, FBX, URP materials, collider, controller, prefab and clip sampling | PASS |
| CoplayDev Unity MCP | 10.3.0 | Yes | Pinned UPM Git tag, Codex coplay-unity, local stdio | Initialized 48 tools and read Emberdelve_ModularCrypts and Console from the working Editor | PASS |
| Meshy MCP and CLI | Hosted MCP, CLI 0.8.5 | Yes | Existing credentials and registrations | Both MCPs and the Windows CLI each returned 657 credits. Existing GLB read by Blender. | PASS |
| Blockbench and MCP | 5.2.2 and 1.11.1.1 | Yes | Windows app and Codex server installed, local port 8188 | MCP handshake works. Bridge status cannot reach the in-app plugin. | PARTIAL |
| Unity CI / Play | Unity 6000.2.5f1 | Yes | Existing unity_ci binding | Project mirror has a Unity lock and no available owned Pipeline instance for this task. | SKIPPED |

## Remaining work

- **DCC auto-discovery.** Blender and its Streamable HTTP endpoint are live. The standalone CLI's local registry returned zero instances despite successful typed calls through the advertised Blender endpoint. Read the endpoint from the Blender startup log and use dccmcp --base-url <endpoint> mcp initialize for the verified direct CLI path. Inspect the stored dcc-live-schemas.json and dcc-live-results.json for the working tool schemas. dcc-geometry-uv-recheck.json records the corrected arguments to move_object and unwrap_uvs.
- **Blockbench host plugin.** Codex starts the stdio server. At 127.0.0.1:8188, get_status returned “Blockbench is running but the ‘Blockbench MCP Bridge’ plugin did not connect within 10 s.” The Blockbench app needs to load the checksum-verified blockbench_mcp.js through File → Plugins → Load Plugin from File. UI installation is waiting for the owner's confirmation. Modeling, screenshot, UV and export in the live Blockbench app remain unverified.
- **Unity Play.** The mirror guard returned “the mirror has a Unity lock. Leave the lock intact.” Keep the working Editor in Edit Mode. Resume recorded Play and network proof when the mirror becomes available.
- **Optional candidates.** The luckystrker Blender skill duplicates the installed scene, review and export workflows and targets a different bridge configuration. IvanMurzak is an alternative to the two working Unity bridges. Winget was unavailable in the task shell. Existing base dependencies and direct official releases supplied the needed installers.
- **Versions and account.** Meshy CLI 0.8.8 and Unity CLI 1.1.0 are available. The tested installations used 0.8.5 and 1.0.1 respectively. The free balance calls returned the same total. The bridges did not expose a common account identifier.

## Install locations and configuration

- Blender 5.2.5 is at C:/Program Files/Blender Foundation/Blender 5.2/blender.exe. User BLENDER_EXE points there. Blender plugin state is under %APPDATA%/Blender Foundation/Blender/5.2. DCC uses extensions/user_default/dcc_mcp_blender. The community addon is scripts/addons/blender_mcp.py. The verified DCC host advertised 127.0.0.1:59987 with a local gateway on 9765. Its host port can change with each Blender launch. The community host uses 127.0.0.1:9876.
- User-side archives, reviewed upstream sources and installations are under C:/Users/yrapa/AI-Tools. DCC CLI is under C:/Users/yrapa/.local/bin. MCP for Blender and Coplay use separate Python environments under AI-Tools/mcp/mcp-for-blender and AI-Tools/mcp/unity-mcp.
- Blockbench is at AI-Tools/Blockbench/5.2.2-win64/Blockbench.exe. The local bridge files are at AI-Tools/mcp/blockbench-mcp. The GitHub x64 ZIP is for macOS. The Windows x64 installer was selected and verified against the release SHA-256.
- Codex registrations are in C:/Users/yrapa/.codex/config.toml. Installed additions are the dcc-mcp and mcp-for-blender marketplaces/plugins and the coplay-unity and blockbench MCP servers. The existing unity, unity_ci, meshy, tripo, godot, cua_repl and node_repl entries remain registered.
- Unity Coplay installs com.coplaydev.unity-mcp from the v10.3.0 tag in Packages/manifest.json and Packages/packages-lock.json. It is secondary to the existing Unity Pipeline and uses separate loopback stdio transport. Its Editor preferences snapshots are Logs/ai-pipeline/recheck-20261128/coplay-prefs-before.json and coplay-autoregister-before.json. Coplay auto-generated a duplicate unityMCP with the same pinned server. Auto-registration was disabled and the duplicate removed after a scoped backup.
- Backups are under C:/Users/yrapa/AI-Tools/backups/dakadaka-20261128-160220. They include the previous Codex config, PATH/BLENDER_EXE values and the two Unity package files. The pre-deduplication Codex snapshot is codex-config-before-coplay-deduplication.toml. No prior Blender userpref.blend existed at the recorded path.

## Fixture results

- A, C, D, E and H passed in Edit Mode. The sword contains 240 triangles and 3 materials. Its Generic Avatar and two-bone skin imported correctly, the clip sampled at 30.10 degrees, and the isolated URP prefab package and render were saved.
- B passed through both Blender hosts on the fixture. Typed DCC operations and the community viewport used separate local ports.
- F passed via read-only balance. No Meshy generation, credit charge, or model upload occurred. The existing Meshy sword GLB check found two degenerate source triangles.
- G passed via the app-server skills/list request. Blender Modeler produced its shaded and clay contact sheets on the fixture. Its warning about the sword sitting below the floor is expected for the authored grip pivot.

Run Tools/Art/AssetPipeline/Test-Environment.ps1 for local diagnostics. The optional -VerifyMeshyBalance switch performs the free authenticated balance check without recording a key or balance value. The [Ashen Warden report](../Tasks/ASHEN_WARDEN_20261128.md) records the production asset and Unity proof.

[Blender](https://www.blender.org/download/lts/) · [DCC MCP](https://github.com/dcc-mcp/dcc-mcp-blender/releases/tag/v0.2.30) · [DCC Codex plugin](https://github.com/dcc-mcp/dcc-mcp-agent-plugins) · [MCP for Blender](https://github.com/ahujasid/mcp-for-blender) · [EL4CTEO](https://github.com/EL4CTEO/blender-skills) · [Blender Modeler](https://github.com/calebrisc/blender-modeler) · [CoplayDev](https://github.com/CoplayDev/unity-mcp/releases/tag/v10.3.0) · [Blockbench](https://github.com/JannisX11/blockbench/releases/tag/v5.2.2) · [Blockbench MCP](https://github.com/RenasDemirbas/BlockBenchMCP/releases/tag/v1.11.1.1) · [Meshy](https://docs.meshy.ai/).

