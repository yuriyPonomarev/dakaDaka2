"""Build the six-pair rib cage directly between the two reviewed Bell Keeper meshes."""
import math
import runpy
from pathlib import Path

import bmesh
import bpy

ROOT = Path.cwd()
SOURCE = ROOT / "SourceArt/Original/BellKeeper"
islands = runpy.run_path(str(ROOT / "Tools/Art/BellKeeper/refine_anatomy.py"))["islands"]


def open_version(number):
    bpy.ops.wm.open_mainfile(
        filepath=str(SOURCE / f"BellKeeper-anatomy-v{number}.blend"),
        load_ui=False, use_scripts=False,
    )
    body = bpy.data.objects["AnatomicalSkeleton"]
    bm = bmesh.new()
    bm.from_mesh(body.data)
    return body, bm


def ribs_by_side(body, bm, count):
    """Ring/side order comes from add_ribs in refine_anatomy.py."""
    chest = body.vertex_groups["Chest"].index
    weights = bm.verts.layers.deform.active
    sides = {1: [], -1: []}
    for component in islands(bm):
        if len(component) != 16 * 6 or not all(v[weights].get(chest, 0) == 1 for v in component):
            continue
        ring_order = sorted(component, key=lambda v: v.index)
        side = 1 if ring_order[0].co.x > 0 else -1
        assert all(side * v.co.x > 0 for v in component)
        sides[side].append(ring_order)
    for rows in sides.values():
        rows.sort(key=lambda rib: rib[0].co.z, reverse=True)
        assert len(rows) == count
    return sides


def sample(rows, height):
    """Sample each longitudinal ring at the same fraction of the thorax height."""
    position = height * (len(rows) - 1)
    upper = math.floor(position)
    lower = math.ceil(position)
    return [a.lerp(b, position - upper) for a, b in zip(rows[upper], rows[lower])]


def coordinates(sides):
    return {side: [[v.co.copy() for v in rib] for rib in rows] for side, rows in sides.items()}


old_body, old_bm = open_version(2)
compact = coordinates(ribs_by_side(old_body, old_bm, 5))
old_bm.free()
body, bm = open_version(3)
ribs = ribs_by_side(body, bm, 7)
open_cage = coordinates(ribs)
for side, rows in ribs.items():
    # Retain the existing UVs, vertices and chest weights of the six closest rows.
    retained = rows[:3] + rows[4:]
    for index, rib in enumerate(retained):
        fraction = index / 5
        a = sample(compact[side], fraction)
        b = sample(open_cage[side], fraction)
        for vertex, first, second in zip(rib, a, b):
            vertex.co = first.lerp(second, .5)
    bmesh.ops.delete(bm, geom=rows[3], context="VERTS")
bm.to_mesh(body.data)
bm.free()
body.data.update()
bpy.context.view_layer.update()
bpy.data.texts["Source and modifications"].write(
    "Revision 4: six costal pairs, interpolated between the reviewed v2 and v3 meshes.\n"
)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / "BellKeeper-anatomy-v4.blend"))

