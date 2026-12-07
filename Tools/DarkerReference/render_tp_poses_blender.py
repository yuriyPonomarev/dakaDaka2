"""Render player_tp_pose_obj.py output with Blender (headless, Workbench): the reference body, head and weapon at each scene,
from the same side and front cameras as our sheet (Assets/Emberdelve/Editor/EmberdelveSwordPhaseSheet.cs).

usage: blender -b --factory-startup --python render_tp_poses_blender.py -- <tp_poses dir> [width height] [views]
Writes <tp_poses dir>/render/<scene>_<view>.png for the views (comma separated; default side,front; "duel" is the side camera
of the outside duel video, EmberdelveOpponentView, at 960x540). Clears its scene by hand (no read_factory_settings).
"""
import json
import math
import os
import sys

import bpy
from mathutils import Vector

# Our cameras in the body frame (metres; Unity axes x right, y up, z ahead) and their pitch down; vertical field of view.
CAMERAS = {'side': ((2.6, 1.25, 0.35), (-1.0, 0.0, 0.0)), 'front': ((0.0, 1.25, 3.0), (0.0, 0.0, -1.0)),
           'duel': ((3.6, 1.45, 0.95), (-1.0, 0.0, 0.0))}
PITCH, FOV = 4.0, 50.0


def to_blender(v):
    return Vector((v[0], v[2], v[1]))


def material(name, rgb):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (rgb[0], rgb[1], rgb[2], 1.0)
    return m


def clear():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for mesh in list(bpy.data.meshes):
        bpy.data.meshes.remove(mesh)


def load(path, mat):
    before = set(bpy.data.objects)
    bpy.ops.wm.obj_import(filepath=path, forward_axis='Y', up_axis='Z')
    for o in [o for o in bpy.data.objects if o not in before]:
        o.data.materials.clear()
        o.data.materials.append(mat)
        o.data.shade_flat()


def floor():
    bpy.ops.mesh.primitive_plane_add(size=8.0, location=(0.0, 0.0, 0.0))
    bpy.context.active_object.data.materials.append(material('floor', (0.22, 0.21, 0.2)))


def main():
    args = sys.argv[sys.argv.index('--') + 1:]
    folder = args[0]
    width, height = (int(args[1]), int(args[2])) if len(args) >= 3 else (640, 640)
    views = args[3].split(',') if len(args) >= 4 else ['side', 'front']
    scenes = json.load(open(os.path.join(folder, 'scenes.json'), encoding='utf-8'))
    out = os.path.join(folder, 'render')
    os.makedirs(out, exist_ok=True)
    scene = bpy.context.scene
    try:
        scene.render.engine = 'BLENDER_WORKBENCH'
    except TypeError as e:
        print('engine: %s' % e)
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'MATERIAL'
    scene.display.shading.show_cavity = True
    scene.display.shading.show_backface_culling = False
    scene.render.resolution_x, scene.render.resolution_y = width, height
    scene.render.resolution_percentage = 100
    if scene.world is None:
        scene.world = bpy.data.worlds.new('world')
    scene.world.color = (0.08, 0.08, 0.09)
    body, head, steel = material('body', (0.62, 0.58, 0.52)), material('head', (0.55, 0.5, 0.45)), material('steel', (0.85, 0.85, 0.9))
    for s in scenes:
        clear()
        floor()
        load(os.path.join(folder, s['scene'] + '_body.obj'), body)
        load(os.path.join(folder, s['scene'] + '_head.obj'), head)
        load(os.path.join(folder, s['scene'] + '_weapon.obj'), steel)
        for view in views:
            position, ahead = CAMERAS[view]
            data = bpy.data.cameras.new('cam')
            data.sensor_fit = 'VERTICAL'
            data.angle_y = math.radians(FOV)
            cam = bpy.data.objects.new('cam', data)
            scene.collection.objects.link(cam)
            p = math.radians(PITCH)
            look = Vector((ahead[0] * math.cos(p), -math.sin(p), ahead[2] * math.cos(p)))
            cam.location = to_blender(position)
            cam.rotation_euler = to_blender(look).to_track_quat('-Z', 'Y').to_euler()
            scene.camera = cam
            scene.render.filepath = os.path.join(out, '%s_%s.png' % (s['scene'], view))
            bpy.ops.render.render(write_still=True)
            bpy.data.objects.remove(cam, do_unlink=True)
        print('[tp_poses] %s' % s['scene'])


main()
