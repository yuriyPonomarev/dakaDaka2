"""Repack the project's NGO 2.7.0 with distinct Editor assembly identities for NetCode 1.10.
Run against the original Unity registry cache. Never edits the supplied directory.
"""
import argparse
import gzip
import io
import json
from pathlib import Path
import tarfile

PACKAGE = "com.unity.netcode.gameobjects"
OUTPUT = PACKAGE + "-2.7.0-dakadaka.tgz"
EDITOR = b'"Unity.Netcode.Editor"'
TESTS = b'"Unity.Netcode.Editor.Tests"'
MAPPINGS = {EDITOR: b'"Unity.Netcode.GameObjects.Editor"', TESTS: b'"Unity.Netcode.GameObjects.Editor.Tests"'}
# Keep rootNamespace, filenames and MonoScript GUIDs untouched. CodeGen already has a unique name.
CHANGES = {
    "Editor/Unity.Netcode.Editor.asmdef": [b'"name": ' + EDITOR],
    "Tests/Editor/Unity.Netcode.Editor.Tests.asmdef": [TESTS, EDITOR],
    "Editor/AssemblyInfo.cs": [TESTS],
    "Runtime/AssemblyInfo.cs": [EDITOR, TESTS],
}


def pack(source):
    meta = json.loads((source / "package.json").read_text(encoding="utf-8-sig"))
    if meta["name"] != PACKAGE or meta["version"] != "2.7.0":
        raise ValueError("Expected Unity's original NGO 2.7.0")
    result = io.BytesIO()
    edited = set()
    with gzip.GzipFile(fileobj=result, mode="wb", mtime=0) as stream, \
            tarfile.open(fileobj=stream, mode="w") as archive:
        for path in sorted(source.rglob("*"), key=lambda p: p.as_posix()):
            name = path.relative_to(source).as_posix()
            if not path.is_file() or name.startswith(("Documentation~/", ".")):
                continue
            data = path.read_bytes()
            for token in CHANGES.get(name, []):
                if data.count(token) != 1:
                    raise ValueError(f"{name}: unexpected upstream identity {token}")
                old = TESTS if TESTS in token else EDITOR
                data = data.replace(token, token.replace(old, MAPPINGS[old]))
                edited.add(name)
            item = tarfile.TarInfo("package/" + name)
            item.size = len(data)
            archive.addfile(item, io.BytesIO(data))
    if edited != CHANGES.keys():
        raise ValueError("Incomplete source package")
    return result.getvalue()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="directory with the original 2.7.0 package.json")
    args = parser.parse_args()
    data = pack(args.source)
    destination = Path(__file__).resolve().parents[2] / "Packages" / OUTPUT
    if destination.exists() and destination.read_bytes() != data:
        raise SystemExit("Local archive differs. Check the upstream package and diff before replacing it.")
    if not destination.exists():
        destination.write_bytes(data)
    print(destination.name, len(data))
