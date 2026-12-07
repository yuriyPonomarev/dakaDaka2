"""Render mob_overlay.py output with Blender (headless): mesh in grey, damage hitboxes as coloured
wire boxes, the weapon's hit-window sweep as an orange surface. Front, side and top orthographic views
per scene.

usage: blender -b --python render_overlay_blender.py -- <overlay dir> <study.json>
Writes <overlay dir>/<scene>_<view>.png. Does not reset Blender preferences.
"""
import json
import math
import os
import sys

import bpy
from mathutils import Vector

COLORS = {'Head': (0.95, 0.15, 0.15), 'Body': (0.15, 0.45, 0.95), 'Arm': (0.15, 0.8, 0.3),
          'Hand': (0.6, 0.9, 0.2), 'Leg': (0.85, 0.3, 0.9), 'Foot': (0.95, 0.75, 0.1)}


def material(name, rgb, alpha=1.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (rgb[0], rgb[1], rgb[2], alpha)
    return m


def load(path, mat, wire=0.0):
    before = set(bpy.data.objects)
    bpy.ops.wm.obj_import(filepath=path, forward_axis='Y', up_axis='Z')
    objs = [o for o in bpy.data.objects if o not in before]
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(mat)
        if wire:
            mod = o.modifiers.new('wire', 'WIREFRAME')
            mod.thickness = wire
    return objs


def clear():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for me in list(bpy.data.meshes):
        bpy.data.meshes.remove(me)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:]
    odir, study_path = argv[0], argv[1]
    manifest = json.load(open(os.path.join(odir, 'overlay.json')))
    study = json.load(open(study_path, encoding='utf-8'))
    fx, fy, _ = study['axes']['forward']
    fwd = Vector((fx, -fy, 0.0)).normalized()  # undo the export mirror, as the OBJs do
    right = Vector((fwd.y, -fwd.x, 0.0))
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    shading = scene.display.shading
    shading.light = 'STUDIO'
    shading.color_type = 'MATERIAL'
    shading.show_cavity = True
    scene.render.resolution_x, scene.render.resolution_y = 900, 1100
    scene.render.film_transparent = False
    world = bpy.data.worlds.get('World') or bpy.data.worlds.new('World')
    scene.world = world
    world.color = (0.08, 0.08, 0.09)
    for s in manifest['scenes']:
        clear()
        objs = load(os.path.join(odir, s['mesh']), material('body', (0.62, 0.6, 0.56)))
        for b in s['boxes']:
            objs += load(os.path.join(odir, b['file']), material('hb_' + b['type'], COLORS.get(b['type'], (1, 1, 1))), wire=0.8)
        if s.get('sweep'):
            objs += load(os.path.join(odir, s['sweep']), material('sweep', (1.0, 0.45, 0.05)))
        bpy.context.view_layer.update()
        pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
        lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
        hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
        center, size = (lo + hi) * 0.5, (hi - lo).length
        cam_data = bpy.data.cameras.new('cam')
        cam_data.type = 'ORTHO'
        cam_data.ortho_scale = size * 0.95
        cam_data.clip_end = size * 10
        cam = bpy.data.objects.new('cam', cam_data)
        scene.collection.objects.link(cam)
        scene.camera = cam
        views = {'front': fwd, 'side': right, 'top': Vector((0, 0, 1))}
        for vname, d in views.items():
            cam.location = center + d * size * 2.0
            up = fwd if vname == 'top' else Vector((0, 0, 1))
            cam.rotation_euler = (-d).to_track_quat('-Z', 'Y' if vname != 'top' else 'Y').to_euler()
            if vname == 'top':
                look = -d
                rot = look.to_track_quat('-Z', 'Y')
                cam.rotation_euler = rot.to_euler()
                cam.rotation_euler.z = math.atan2(-fwd.x, fwd.y) + math.pi
            scene.render.filepath = os.path.join(odir, '%s_%s.png' % (s['name'], vname))
            bpy.ops.render.render(write_still=True)
    print('rendered', len(manifest['scenes']), 'scenes')


main()
