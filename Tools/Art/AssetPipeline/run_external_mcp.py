"""Launch the project-local Blender or Coplay server with Python 3.10.

Packages are installed separately in Tools/External/mcp-python-packages.
This does not install an application addon or register a Codex connection.
"""
import os
from pathlib import Path
import runpy
import site
import sys


def main():
    root = Path(__file__).resolve().parents[3]
    if len(sys.argv) < 2 or sys.argv[1] not in ("blender", "coplay"):
        raise SystemExit("Usage: run_external_mcp.py blender|coplay [server arguments]")
    kind = sys.argv.pop(1)
    packages = root / "Tools/External/mcp-python-packages"
    if not packages.is_dir():
        raise SystemExit("Missing local packages; see Docs/AI-Pipeline/TOOL_CONNECTIONS.md")
    if sys.version_info[:2] != (3, 10):
        raise SystemExit("These local dependency wheels require Python 3.10.")
    sys.path.insert(0, str(packages))
    site.addsitedir(str(packages))
    os.environ.setdefault("DISABLE_TELEMETRY", "1")
    os.environ.setdefault("UNITY_MCP_LOG_DIR", str(root / "Logs/tool-setup/coplay"))
    # Leave normal app/Editor discovery intact. Smoke runs supply a separate
    # APPDATA directory at the process boundary to isolate their local state.
    runpy.run_module("blender_mcp" if kind == "blender" else "main", run_name="__main__")


if __name__ == "__main__":
    main()
