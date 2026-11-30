"""Dump rest-pose joint landmarks of the approved SkeletonWarrior benchmark.

Run: powershell -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/OathbrokenKnightFaceted/landmarks.py
Writes SourceArt/Original/OathbrokenKnightFaceted/benchmark-landmarks.json
"""
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile

import bpy

ROOT = Path(__file__).resolve().parents[3]
ARCHIVE = ROOT / "SourceArt/References/SkeletonWarrior/SkeletonWarrior_Unity.zip"
OUT = ROOT / "SourceArt/Original/OathbrokenKnightFaceted/benchmark-landmarks.json"

with ZipFile(ARCHIVE) as archive, TemporaryDirectory() as tmp:
    archive.extract("SkeletonWarrior.blend", tmp)
    bpy.ops.wm.open_mainfile(filepath=str(Path(tmp) / "SkeletonWarrior.blend"), load_ui=False, use_scripts=False)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    mw = arm.matrix_world
    bones = {}
    for b in arm.data.bones:
        h = mw @ b.head_local
        t = mw @ b.tail_local
        bones[b.name] = {"head": [round(c, 4) for c in h], "tail": [round(c, 4) for c in t],
                         "parent": b.parent.name if b.parent else None}
    meshes = {}
    for o in bpy.data.objects:
        if o.type != "MESH":
            continue
        pts = [o.matrix_world @ v.co for v in o.data.vertices]
        lo = [min(p[i] for p in pts) for i in range(3)]
        hi = [max(p[i] for p in pts) for i in range(3)]
        meshes[o.name] = {"min": [round(c, 4) for c in lo], "max": [round(c, 4) for c in hi],
                          "tris": sum(len(p.vertices) - 2 for p in o.data.polygons)}
OUT.parent.mkdir(parents=True, exist_ok=True)
OUT.write_text(json.dumps({"armature": arm.name, "bones": bones, "meshes": meshes}, indent=1), encoding="utf-8")
print("wrote", OUT, len(bones), "bones")
