"""Check Unity's C# source graph against DakaDaka v3, without starting the Editor."""
import hashlib
import json
import os
from pathlib import Path
import statistics
import sys
import tempfile

import update as atlas

BASE = Path(__file__).with_name("layers.json")
ECS = "Assets/Emberdelve/ECS/"
TOOLS = {"Editor", "Tests"}
LAYERS = {"App", "Components", "Rules", "Profile", "Authoring", "Net", "View", "UI", "Audio",
          "Simulation.Player", "Simulation.Combat", "Simulation.Items", "Simulation.World",
          "Simulation.Raid"} | TOOLS


def allowed(source, target):
    if source == target or source in TOOLS:
        return True
    if target in TOOLS:
        return False
    return (source == "App" or target == "Rules" or
            (source != "Rules" and target == "Components"))


def layout_errors(assemblies):
    # Check even empty layers. Bee does not emit a response file until a layer has C#.
    for layer in sorted(LAYERS - {"Rules", "Editor"}):
        name = "Emberdelve." + layer
        if name not in assemblies or not assemblies[name][0].startswith(ECS):
            yield f"Missing target assembly in {ECS}: {name}"


def assembly_errors(assemblies):
    for name, (path, refs, *_) in assemblies.items():
        if not path.startswith(ECS):
            continue
        layer = name.removeprefix("Emberdelve.")
        if name != "Emberdelve." + layer or layer not in LAYERS:
            yield f"{path}: unknown target assembly {name}"
        for ref in refs:
            if not ref.startswith("Emberdelve.") and ref not in assemblies and not ref.startswith("GUID:"):
                continue  # Unity and package references
            other = ref.removeprefix("Emberdelve.")
            if (other not in LAYERS or ref not in assemblies or
                    (other not in {"Rules", "Editor"} and not assemblies[ref][0].startswith(ECS)) or
                    not allowed(layer, other)):
                yield f"{path}: forbidden reference {name} -> {ref}"


def runtime_graph(data, legacy):
    if data["pending"]:
        raise ValueError(f"Missing Unity compiler inputs: {data['pending']}. Import the project first.")
    layers = {}
    for path, name in zip(data["sources"], data["names"]):
        if name in ("Assembly-CSharp-Editor", "Emberdelve.Editor") or name.endswith(".Tests.EditMode"):
            continue
        layer = name.removeprefix("Emberdelve.") if path.startswith(ECS) else legacy.get(path)
        if layer not in LAYERS | {"Retire"}:
            raise ValueError(f"Assign a target layer in {BASE.name}: {path} ({name})")
        layers[path] = layer
    edges = {(path, data["sources"][int(j)]): line
             for path, row in zip(data["sources"], data["links"]) if path in layers
             for j, line in row.items() if data["sources"][int(j)] in layers}
    return layers, edges


def violations(layers, edges):
    # Reproduce v3: files retired at step 11 and review tools are tracked separately.
    return {(a, b): line for (a, b), line in edges.items()
            if "Retire" not in (layers[a], layers[b]) and layers[b] not in TOOLS
            and not allowed(layers[a], layers[b])}


def metrics(layers, edges):
    incoming = {p: set() for p in layers}
    for a, b in edges:
        incoming[b].add(a)
    # Vertices in the same strongly connected component have identical reverse closure.
    sizes = {}
    counts = []
    for path in incoming:
        visited, stack = {path}, [path]
        while stack:
            extra = incoming[stack.pop()] - visited
            visited.update(extra)
            stack.extend(extra)
        key = frozenset(visited)
        sizes[key] = sizes.get(key, 0) + 1
        counts.append(len(visited) - 1)
    return max(sizes.values()), statistics.median(counts)


def check(data, baseline, assemblies):
    layers, edges = runtime_graph(data, baseline["legacy"])
    bad = violations(layers, edges)
    accepted = {(a, b) for a, row in baseline["existing"].items() for b in row}
    cycle, radius = metrics(layers, edges)
    print(f"ECS layers: files={len(layers)} largest-cycle={cycle} median-dependents={radius:g} "
          f"violations={len(bad)} existing={len(accepted)} new={len(bad.keys() - accepted)}")
    errors = list(assembly_errors(assemblies))
    errors.extend(data.get("layoutErrors", ()))
    for a, b in sorted(bad.keys() - accepted):
        errors.append(f"{a}:{bad[a, b]} -> {b} ({layers[a]} -> {layers[b]})")
    return errors


def snapshot():
    paths = sorted(p for p in atlas.walk("Assets") if p.suffix in atlas.CODE)
    assemblies, spec = atlas.assemblies(paths)
    bee = atlas.bee_folder()
    # Use content, not the live diagram's timestamps. The watcher may be rebuilding
    # a different revision concurrently. Never write into its cache.
    digest = hashlib.sha256(atlas.dump(spec).encode())
    for p in paths + [atlas.HERE / "Program.cs", atlas.HERE / "Atlas.csproj"] + sorted(bee.glob("*.rsp")):
        digest.update(p.as_posix().encode() + b"\0" + hashlib.sha256(p.read_bytes()).digest())
    return digest.hexdigest(), assemblies, spec, bee


def main():
    os.chdir(atlas.ROOT)
    key, assemblies, spec, bee = snapshot()
    cache = Path("Logs/harness/ecs-layers")
    cache.mkdir(parents=True, exist_ok=True)
    file = cache / "index.json"
    previous = atlas.read(file) if file.exists() else {}
    if previous.get("key") == key:
        data = previous["data"]
    else:
        with tempfile.TemporaryDirectory(dir=cache) as tmp:
            atlas.OUT = Path(tmp)
            data = atlas.analyze(spec, bee, key)
            if snapshot()[0] != key:
                raise ValueError("Compiler inputs changed during analysis. Retry when import finishes.")
            if not data["pending"]:
                result = Path(tmp) / "index.json"
                result.write_text(atlas.dump({"key": key, "data": data}), encoding="utf-8")
                os.replace(result, file)
    errors = list(layout_errors(assemblies)) + check(data, atlas.read(BASE), assemblies)
    for problem in errors:
        print(problem, file=sys.stderr)
    return int(bool(errors))


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, OSError, RuntimeError) as error:
        sys.exit(f"ECS layer check failed: {error}")
