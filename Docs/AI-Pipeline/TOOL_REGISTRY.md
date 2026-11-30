# Tools and configuration

| Tool | Version or source | Role and evidence |
|---|---|---|
| Blender | 5.2.5 LTS, GPL, `C:\Program Files\Blender Foundation\Blender 5.2\blender.exe` | Main authoring. Blender 5.3 is also present. Tested CLI, embedded Python 3.13.13, FBX/GLB, Eevee and both Cycles GPU backends. |
| Git, Python, Node, npm | Git 2.51.0.windows.1, Python 3.10.11, Node 24.21.0, npm 11.19.0 | Existing commands on PATH. Tool paths and versions are in the diagnostic JSON. |
| uv / uvx | 0.6.3, `%USERPROFILE%\.local\bin` | Existing dependency tooling. Offline package resolution did not find the requested Blender bridges in a writable cache. |
| Codex Desktop / CLI | Desktop package 26.1120.6357.0, bundled CLI 0.171.0-alpha.13.2 | Use `%CODEX_ELECTRON_RESOURCES_PATH%\codex.exe` in this session. The current user PATH refers to an older Desktop package. |
| Unity, Unity Pipeline | Unity 6000.2.5f1, URP 17.2.0, Unity CLI 1.0.1 | `unity`, main Project Pipeline registration reported port 7801. Live MCP tested. `unity_ci` is configured but had no active Pipeline instance. |
| Meshy MCP | Meshy hosted service via the session, plus a separate local `meshy` registration using `@meshy-ai/meshy-mcp-server` | Hosted balance works. The local registration and local CLI were not confirmed by an authenticated live call. |
| Meshy CLI | 0.8.5, `%APPDATA%\npm\meshy.ps1` | Local auth source exists. API verification needs a reachable endpoint. |
| DCC MCP, Agent Skills, Blender Modeler | Official upstream links and requirements in [installation](INSTALLATION.md) | Local install pending. Preserve package/extension versions and exact license metadata at installation. |
| MCP for Blender, CoplayDev, Blockbench MCP | Upstreams in [installation](INSTALLATION.md) | Candidate integrations. The verified Unity path currently uses the existing Pipeline. |

Local Codex configuration is at `%USERPROFILE%\.codex\config.toml`. Relevant user skills live under `%USERPROFILE%\.agents\skills`; project skills live under `.agents/skills`. The audit reads server names and enabled status. The pre-existing enabled names are `cua_repl`, `godot`, `meshy`, `node_repl`, `tripo`, `unity` and `unity_ci`. User and Unity package configuration files did not require edits for this verified workflow, so no config backup was created.

The connected Meshy MCP exposes text, image and multi-image generation, texturing, remeshing, UV, rigging, animation and text-to-motion. Select FBX/GLB when creating an approved task. Inspect actual CLI help and API schemas for operation flags and newer features. LOD chains, atlas construction and acceptance measurements are local Blender/Unity tasks in this pipeline. [Meshy API reference](https://docs.meshy.ai/).

See [current machine setup and live status](TOOL_CONNECTIONS.md) for the 28 November follow-up.
