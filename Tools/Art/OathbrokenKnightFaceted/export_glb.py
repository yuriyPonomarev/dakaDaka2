"""Export the faceted knight and verify both files by re-importing them.

- OathbrokenKnightFaceted_Rigged.glb: 50-bone rig with rigid bone-parented parts (rest A-pose)
  plus a one-frame "ConceptPose" clip.
- OathbrokenKnightFaceted_Posed.glb: static meshes baked in the concept pose, no rig.

Run: Invoke-Blender.ps1 Tools/Art/OathbrokenKnightFaceted/export_glb.py
Writes both GLBs and glb-check.json next to the .blend.
"""
import json
from pathlib import Path

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]
DIR = ROOT / "SourceArt/Original/OathbrokenKnightFaceted"
RIGGED = DIR / "OathbrokenKnightFaceted_Rigged.glb"
POSED = DIR / "OathbrokenKnightFaceted_Posed.glb"
stale = DIR / "OathbrokenKnightFaceted.glb"
if stale.exists():
    stale.unlink()


def export(path, animations):
    for ob in bpy.context.scene.objects:
        ob.select_set(ob.type in {"MESH", "ARMATURE"})
    opts = dict(filepath=str(path), export_format="GLB", use_selection=True, export_yup=True, export_apply=True,
                export_animations=animations, export_skins=True)
    try:
        bpy.ops.export_scene.gltf(export_vertex_color="ACTIVE", **opts)
    except TypeError:
        bpy.ops.export_scene.gltf(**opts)


def clear():
    # Never use read_factory_settings here: it makes Blender treat the user's
    # extensions as disabled and delete their installed wheels.
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    for block in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.images, bpy.data.actions):
        for item in list(block):
            block.remove(item)


def check(path):
    clear()
    bpy.ops.import_scene.gltf(filepath=str(path))
    helpers = {o.name for o in bpy.context.scene.objects if any(c.name == "glTF_not_exported" for c in o.users_collection)}
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.name not in helpers]
    dg = bpy.context.evaluated_depsgraph_get()
    tris, lo, hi, mats, colored = 0, None, None, set(), 0
    for ob in meshes:
        me = ob.evaluated_get(dg).to_mesh()
        tris += sum(len(p.vertices) - 2 for p in me.polygons)
        colored += 1 if me.color_attributes else 0
        for v in me.vertices:
            w = ob.matrix_world @ v.co
            lo = w.copy() if lo is None else Vector(map(min, lo, w))
            hi = w.copy() if hi is None else Vector(map(max, hi, w))
        mats.update(m.name for m in ob.data.materials if m)
        ob.evaluated_get(dg).to_mesh_clear()
    return {"file": path.name, "bytes": path.stat().st_size, "mesh_objects": len(meshes), "triangles": tris,
            "with_color_attribute": colored, "materials": sorted(mats),
            "bounds_min": [round(c, 3) for c in lo], "bounds_max": [round(c, 3) for c in hi],
            "height_m": round(hi.z - lo.z, 3),
            "armature": any(o.type == "ARMATURE" for o in bpy.context.scene.objects),
            "actions": sorted(a.name for a in bpy.data.actions)}


blend = str(DIR / "OathbrokenKnightFaceted.blend")
bpy.ops.wm.open_mainfile(filepath=blend, load_ui=False)
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
action = bpy.data.actions.new("ConceptPose")
arm.animation_data_create().action = action
bpy.context.scene.frame_set(1)
for pb in arm.pose.bones:
    pb.keyframe_insert("location", frame=1)
    pb.keyframe_insert("rotation_quaternion" if pb.rotation_mode == "QUATERNION" else "rotation_euler", frame=1)
    pb.keyframe_insert("scale", frame=1)
export(RIGGED, True)

bpy.ops.wm.open_mainfile(filepath=blend, load_ui=False)
bpy.context.view_layer.update()
for ob in [o for o in bpy.context.scene.objects if o.type == "MESH"]:
    mw = ob.matrix_world.copy()
    ob.parent = None
    ob.matrix_world = mw
for ob in [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]:
    bpy.data.objects.remove(ob, do_unlink=True)
export(POSED, False)

report = {"rigged": check(RIGGED), "posed": check(POSED)}
(DIR / "glb-check.json").write_text(json.dumps(report, indent=1), encoding="utf-8")
print("GLBCHECK", json.dumps(report))
