# Installation and recovery

The project runner uses the existing Blender installation and keeps test output out of Unity Assets. Start with `Test-Environment.ps1` and check [the tool registry](TOOL_REGISTRY.md). Commands below are for continuing setup on an authorized Windows session with package network access and the needed user-profile permissions. Review sources and snapshot each affected configuration before editing it.

## Blender and base dependencies

Use Blender 5.2.5 LTS already installed at `C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`. Keep 5.3 alongside it. In a session that needs a custom executable use `$env:BLENDER_EXE = 'C:\path\to\blender.exe'`. Verify the version via the diagnostic script. Existing Git, Python 3.10, Node 24 LTS, npm, uv and uvx are enough for the tested project path. For new packages install their supported Python version alongside the current system Python if required. Check winget IDs and release availability first. [Blender LTS](https://www.blender.org/download/lts/) · [uv installation](https://docs.astral.sh/uv/getting-started/installation/).

## DCC MCP Blender and downstream plugins

1. Choose the Windows Extension ZIP from the official release or the documented startup-hook installation. Use Blender 5.2's bundled Python for the startup-hook route. The install runbook currently pins the tested Core range to `>=0.20.0,<0.21.0`. Check wheel and release metadata before choosing versions. Use the CLI's host dry run before enabling a startup hook, and verify the receipt and Blender host ping after launch.
2. Install the official DCC agent marketplace plugin using the project's current README. Check discovery with the CLI shipped for the same Core release. Different upstream docs use `dcc-mcp-cli` and `dccmcp`; verify with the installed command's help. Verify local-only listener addresses and typed schemas. Call scene read/create, geometry and UV edits, materials, topology inspection, armature, preview, save and export on a disposable scene.
3. Optionally install MCP for Blender as a separate integration. Its docs support `uvx mcp-for-blender install-addon` and a stdio bridge through `uvx mcp-for-blender`. The setup wizard can also write Codex config and enable the addon. Use the explicit install path when isolating the change. The repo documents a visual integration under `integrations/codex`; inspect it before adding its marketplace. Verify the local bridge and viewport separately. Check for duplicated registrations and occupied ports before using both.
   
[DCC install runbook](https://github.com/dcc-mcp/dcc-mcp-blender/blob/main/install.md) · [DCC agent plugins](https://github.com/dcc-mcp/dcc-mcp-agent-plugins) · [MCP for Blender](https://github.com/ahujasid/mcp-for-blender).

## Skills and extensions

- EL4CTEO documents its project install in `install/install.ps1` with `-Agent codex -Project <checkout>`. Review the installer and its exact parameter behavior. Snapshot matching project skills first. Confirm the new names are distinct and that Codex discovers them. Test one bpy workflow on a sandbox asset. [EL4CTEO](https://github.com/EL4CTEO/blender-skills).
- For Blender Modeler, inspect the repo then install the `blender-modeler` folder in a supported `.agents/skills` location. Verify `python scripts/bmod.py --where` with the installed Blender and run one multiview loop. [Blender Modeler](https://github.com/calebrisc/blender-modeler).
- Rigify is a candidate for Humanoid authoring. Node Wrangler, LoopTools, F2 and Extra Mesh Objects are conveniences. Check each release's manifest, license and 5.2 compatibility before enabling it. The installed Blender includes `bpy.ops.object.quadriflow_remesh`; test it on duplicates. Inspect topology and preserve hard edges and art-critical joints. [Extension catalog](https://extensions.blender.org/) · [Rigify docs](https://docs.blender.org/manual/en/latest/addons/rigify/index.html).
- Review [luckystrker/blender-skill](https://github.com/luckystrker/blender-skill) after the primary Blender skills to identify any additional capability needed by the project.

## Optional Blender add-ons

Each agent decides whether to use these add-ons based on the asset, the installed Blender version and the existing rig or material setup. Use native Blender tools or project scripts whenever they fit the task. These add-ons are local conveniences. The standard pipeline, exports and acceptance checks run independently of them.

### Free options for Blender 5.2.5 LTS

- **Rigify 0.6.10** is bundled and enabled in the working profile. Use its humanoid and quadruped templates when they fit the asset. The functional check generated a complete rig from the cat template. [Rigify templates](https://docs.blender.org/UATEST/manual/en/4.5/addons/rigging/rigify/basics.html)
- **Moveset Free 1.3.12** generates procedural humanoid animation and supports bone mapping for custom rigs. The check baked a 24-frame walk Action on its mannequin and verified animated curves. Use the existing motion workflow when the asset already uses the project's v4 rig. [Blender Extensions](https://extensions.blender.org/add-ons/moveset/)
- **Face Shape Key Rig 1.0.244** adds controllers for facial shape keys. The check moved a generated slider and measured the resulting change in a Smile shape key. Live capture and audio lip-sync were outside this check. [Blender Extensions](https://extensions.blender.org/add-ons/face-shapekey-rig/)
- **Ucupaint 3.0.2** builds layered PBR materials with masks. The check created two color layers and an image mask and verified that the layer group was connected to Principled BSDF. [Blender Extensions](https://extensions.blender.org/add-ons/ucupaint/)
- **Mat-Baker 1.2.0** exports PBR maps. The check baked a material with a procedural bump using the Unity URP preset and read back 256 px textures, including Metallic in red and Smoothness in alpha. The project's [atlas script](../../Tools/Art/SkeletonMotion/bake_game.py) is available for the skeleton roster. [Blender Extensions](https://extensions.blender.org/add-ons/mat-baker/)

The four downloadable extensions came from Blender Extensions. Their archives matched the SHA-256 values in Blender's catalog. All four were installed and loaded from the working profile in a fresh Blender process. The functional checks ran on disposable scenes with the project Blender executable on 30 November 2026. A run with `--factory-startup` starts with factory preferences. Enable the chosen add-on in that process when the task needs it. Local evidence is under `Logs/ai-pipeline/optional-blender-addons-20261130/`.

### Commercial options from the reference list

- **Instant Rigger and Animator** creates and binds a humanoid rig and previews library clips. Consider it for a new unrigged character in a neutral pose. For the existing skeleton roster, keep the v4 rig and use the project's animation workflow. The author tested on Blender 5.2 for Windows. [Author documentation](https://superhivemarket.com/products/instant-rigger-and-animator-auto-rig-animate-and-export-humanoid-characters-/docs)
- **Animal Rigger Pro** builds and weights quadruped rigs. Consider it for dog-, cat- or horse-like anatomy. The author lists Blender 5.2. [Author page](https://superhivemarket.com/products/animal-rigger-pro)
- **Faceit** creates facial controls and shape keys and imports facial motion capture. Consider it when a character needs expressive facial animation. The author lists Blender 5.2. [Author page](https://superhivemarket.com/products/faceit)
- **Smart Material Painter** creates layered PBR materials with procedural masks for details like wear and grime. The author lists 5.0 as the upper version in the product details. Verify the release on a disposable Blender 5.2 scene before using it on a production asset. [Author page](https://superhivemarket.com/products/pbr-texturing-addon)
- **SimpleBake** bakes materials into texture maps, including shared atlases and high-to-low detail transfer. The author lists Blender 5.2. The roster's scripted URP atlas bake is also available. [Author page](https://superhivemarket.com/products/simplebake---simple-pbr-and-other-baking-in-blender-2) · [Project bake script](../../Tools/Art/SkeletonMotion/bake_game.py)

The 30 November 2026 inventory found none of these five commercial options in the working Blender 5.2.5 LTS profile. For an authorized installation, use the release ZIP from the author or the store order, then confirm the add-on is enabled in the target profile and exercise its relevant operation in a disposable scene. [Superhive download instructions](https://support.superhivemarket.com/article/16-how-to-find-retrieve-purchases) · [Blender extension preferences](https://docs.blender.org/manual/en/latest/editors/preferences/extensions.html)

## Unity, Meshy and Blockbench

- The existing Unity Pipeline MCP passed live Edit Mode checks. Keep `unity` and `unity_ci` bound to their respective paths. The local CLI is 1.0.1 and advertises 1.1.0. If an update is approved, recheck both bindings and console. CoplayDev supports the installed Unity family. For an independent comparison verify the stable tag and use `https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#<verified-tag>` in an isolated disposable copy that fits the project's verification rules. Check imports, prefabs, Console, Animator and tests before proposing project adoption. [CoplayDev installation](https://coplaydev.github.io/unity-mcp/getting-started/install) · [releases](https://github.com/CoplayDev/unity-mcp/releases) · [IvanMurzak alternative](https://github.com/IvanMurzak/Unity-MCP).
- Meshy MCP balance is verified. When testing the local CLI, run `meshy auth status` via the diagnostic and `meshy balance` with a reachable API. Keep credentials private and retain the existing server config. Compare the balance and active account only if the service connection exposes both. [Meshy API](https://docs.meshy.ai/) · [CLI package](https://www.npmjs.com/package/meshy-cli).
- Blockbench needs 5.2 or newer for the current bridge's full features. Verify the Windows installer and download both release JS assets. Review them and load `blockbench_mcp.js` via the plugin dialog. Register the absolute `mcp-server.js` path with the installed Node; use the documented `BB_BRIDGE_PORT` (default 8188) after checking listeners. Invoke `get_status`, create geometry and a texture, test UV and produce a supported export and screenshot. [Blockbench](https://www.blockbench.net/downloads) · [Bridge releases](https://github.com/RenasDemirbas/BlockBenchMCP/releases).

## Troubleshooting

- If Blender starts but fails to render animation, check media type `VIDEO` on Blender 5.2 before setting the FFmpeg format. Prefer the project's script wrapper so nonzero Blender Python failures propagate.
- If the Unity Generic Animator is missing an Avatar, set `avatarSetup=CreateFromThisModel` and reimport. Compare against the production avatar before applying on existing assets.
- If Unity CLI reports the main Editor as unreachable but MCP `editor_status` returns the correct project and a fresh heartbeat, use MCP. For the mirror, check the host process-enumeration and ownership requirements in the project harness.
- If DNS or the cache prevents installation, obtain the verified deployment artifacts in an authorized network-enabled session. Restore any changed configuration from its scoped backup if a verified install breaks an existing tool.

See [current machine setup and live status](TOOL_CONNECTIONS.md) for the 28 November follow-up.
