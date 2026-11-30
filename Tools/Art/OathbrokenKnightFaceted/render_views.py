"""Render the faceted knight in the concept's four views and stitch them.

Run: Invoke-Blender.ps1 Tools/Art/OathbrokenKnightFaceted/render_views.py -- <out.png> [naked] [size]
"""
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
SRC = ROOT / "SourceArt/Original/OathbrokenKnightFaceted/OathbrokenKnightFaceted.blend"
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
out = (Path(args[0]) if args else ROOT / "Docs/Art/References/OathbrokenKnightFaceted/four-views.png")
out = out if out.is_absolute() else (ROOT / out)
naked = "naked" in args
W, Hh = 640, 1000

bpy.ops.wm.open_mainfile(filepath=str(SRC), load_ui=False)
scene = bpy.context.scene
if naked:
    for name in ("Armor", "Cloth", "Sword"):
        bpy.data.collections[name].hide_render = True
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = W, Hh
scene.render.film_transparent = False
scene.view_settings.view_transform = "Standard"
scene.view_settings.exposure = 0.0
world = bpy.data.worlds.new("ConceptStudio") if not scene.world else scene.world
scene.world = world
world.use_nodes = True
bg = world.node_tree.nodes["Background"]
bg.inputs["Color"].default_value = (0.135, 0.098, 0.088, 1)
bg.inputs["Strength"].default_value = 1.0


def light(name, kind, loc, energy, color, size=1.0):
    d = bpy.data.lights.new(name, kind)
    d.energy = energy
    d.color = color
    if kind == "AREA":
        d.size = size
    o = bpy.data.objects.new(name, d)
    o.location = loc
    scene.collection.objects.link(o)
    direction = Vector((0, 0, 1.0)) - Vector(loc)
    o.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    return o


light("Key", "AREA", (-2.2, -3.0, 3.2), 520, (1.0, 0.93, 0.84), 2.0)
light("Fill", "AREA", (3.0, -2.5, 1.6), 140, (0.95, 0.9, 0.9), 3.0)
light("Rim", "AREA", (0.5, 3.5, 2.8), 320, (1.0, 0.95, 0.9), 2.0)
light("Bounce", "AREA", (0.0, -2.0, -0.6), 60, (1.0, 0.85, 0.75), 4.0)

cam_data = bpy.data.cameras.new("ReviewCam")
cam_data.lens = 85
cam = bpy.data.objects.new("ReviewCam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
target = Vector((0.03, 0.0, 0.93))
dist0 = 4.7
for a_ in args:
    if a_.startswith("focus="):
        x_, y_, z_, d_ = (float(v) for v in a_[6:].split(","))
        target, dist0 = Vector((x_, y_, z_)), d_
# concept order: three-quarter (right side toward camera), front, right profile, back
VIEWS = (("three-quarter", -32), ("front", 0), ("right", -90), ("back", 180))
frames = []
for name, deg in VIEWS:
    a = math.radians(deg)
    dist = dist0
    cam.location = target + Vector((math.sin(a) * dist, -math.cos(a) * dist, 0.25))
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
    path = out.parent / f"_{out.stem}_{name}.png"
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(str(path))
    px = np.array(img.pixels[:], dtype=np.float32).reshape(Hh, W, 4)
    frames.append(px)
    bpy.data.images.remove(img)
    path.unlink()
sheet = np.concatenate(frames, axis=1)
res = bpy.data.images.new("sheet", W * len(frames), Hh, alpha=True)
res.pixels = sheet.ravel()
res.filepath_raw = str(out)
res.file_format = "PNG"
out.parent.mkdir(parents=True, exist_ok=True)
res.save()
print("wrote", out)
