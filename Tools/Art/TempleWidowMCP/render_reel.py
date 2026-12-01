"""Headless review renders for the Temple Widow MCP study.

    blender -b --python-exit-code 9 --python Tools/Art/TempleWidowMCP/render_reel.py -- [--stills] [--video]

--stills: front and side stills of Guard and the attack key frames (one PNG sheet per clip).
--video:  every clip at 30 fps (from the 60 fps actions), three-quarter view that follows the
          root, composed into one labelled MP4 with Blender's sequencer.
Opens the saved .blend; never writes it back.
"""
from math import radians
from pathlib import Path
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]
SRC = ROOT / 'SourceArt/Original/TempleWidowMCP/TempleWidowMCP.blend'
OUT = ROOT / 'Logs/acceptance/temple-widow-mcp'
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
bpy.ops.wm.open_mainfile(filepath=str(SRC), use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects['Skeleton_v4']
rig.hide_render = True
scene.view_layers[0].material_override = None
try:
    scene.render.engine = 'BLENDER_EEVEE'
except TypeError:
    scene.render.engine = 'BLENDER_EEVEE_NEXT'
scene.eevee.taa_render_samples = 16
scene.render.film_transparent = False
world = scene.world
bg = next(n for n in world.node_tree.nodes if n.type == 'BACKGROUND')
bg.inputs[0].default_value = (0.20, 0.17, 0.15, 1)
bg.inputs[1].default_value = 0.8

# floor
if 'TW_ReviewFloor' not in bpy.data.objects:
    me = bpy.data.meshes.new('TW_ReviewFloor')
    me.from_pydata([(-6, -8, 0), (6, -8, 0), (6, 4, 0), (-6, 4, 0)], [], [(0, 1, 2, 3)])
    floor = bpy.data.objects.new('TW_ReviewFloor', me)
    scene.collection.objects.link(floor)
    m = bpy.data.materials.new('TW_ReviewFloor')
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    b.inputs['Base Color'].default_value = (0.11, 0.095, 0.085, 1)
    b.inputs['Roughness'].default_value = 0.9
    me.materials.append(m)
    # 0.5 m grid lines so travel and foot sliding are readable
    for i in range(-12, 9):
        for axis in (0, 1):
            lm = bpy.data.meshes.new('grid')
            if axis:
                y = i * 0.5
                lm.from_pydata([(-6, y - 0.004, 0.001), (6, y - 0.004, 0.001), (6, y + 0.004, 0.001), (-6, y + 0.004, 0.001)], [], [(0, 1, 2, 3)])
            else:
                x = i * 0.5
                if abs(x) > 6:
                    continue
                lm.from_pydata([(x - 0.004, -8, 0.001), (x + 0.004, -8, 0.001), (x + 0.004, 4, 0.001), (x - 0.004, 4, 0.001)], [], [(0, 1, 2, 3)])
            lo = bpy.data.objects.new('grid', lm)
            scene.collection.objects.link(lo)
            gm = bpy.data.materials.get('TW_Grid') or bpy.data.materials.new('TW_Grid')
            gm.diffuse_color = (0.2, 0.18, 0.16, 1)
            gm.use_nodes = True
            next(n for n in gm.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Base Color'].default_value = (0.2, 0.18, 0.16, 1)
            lm.materials.append(gm)

cam_data = bpy.data.cameras.new('Reel')
cam = bpy.data.objects.new('Reel', cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
cam_data.lens = 50
CLIPS = [('Guard', 1), ('Run', 3), ('LeapStrike', 1), ('SpinSlash', 1), ('HookUppercut', 2), ('Hit', 2), ('Death', 1)]


def use(name):
    a = bpy.data.actions[name]
    rig.animation_data.action = a
    rig.animation_data.action_slot = a.slots[0]
    return a


def hips_xy():
    h = rig.matrix_world @ rig.pose.bones['Hips'].head
    return Vector((h.x, h.y, 1.0))


def aim(target, direction, dist):
    d = Vector(direction).normalized()
    cam.location = target + d * dist
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()


def stills():
    scene.render.resolution_x, scene.render.resolution_y = 640, 720
    keys = {'Guard': [1], 'Run': [1, 10, 19, 28], 'LeapStrike': [1, 19, 25, 38, 55, 61, 68, 97],
            'SpinSlash': [1, 25, 31, 40, 49, 58, 64, 70, 80, 121],
            'HookUppercut': [1, 12, 22, 27, 30, 33, 36, 39, 46, 60, 70],
            'Hit': [1, 5, 10, 20, 28, 37],
            'Death': [1, 7, 19, 38, 52, 62, 72, 78, 86, 121]}
    cam_data.type = 'ORTHO'
    cam_data.ortho_scale = 2.4
    for clip, frames in keys.items():
        use(clip)
        for f in frames:
            scene.frame_set(f)
            t = hips_xy()
            for view, d in (('front', (0, -1, 0.12)), ('side', (1, 0, 0.12))):
                aim(t, d, 6)
                scene.render.filepath = str(OUT / 'stills' / f'{clip}_{f:03d}_{view}.png')
                bpy.ops.render.render(write_still=True)


def video():
    scene.render.resolution_x, scene.render.resolution_y = 960, 720
    cam_data.type = 'PERSP'
    frames_dir = OUT / 'frames'
    n = 0
    order = []
    for clip, loops in CLIPS:
        a = use(clip)
        last = int(a.frame_range[1])
        start = n
        for loop in range(loops):
            # cyclic clips repeat without their duplicated last frame
            end = last - 1 if clip in ('Guard', 'Run') else last
            for f in range(1, end + 1, 2):
                scene.frame_set(f)
                aim(hips_xy(), (0.75, -1.0, 0.25), 6.2)
                scene.render.filepath = str(frames_dir / f'{n:05d}.png')
                bpy.ops.render.render(write_still=True)
                n += 1
        order.append((clip, start, n))
    # compose with the sequencer
    seq_scene = bpy.data.scenes.new('Reel')
    seq_scene.render.resolution_x, seq_scene.render.resolution_y = 960, 720
    seq_scene.render.fps = 30
    seq = seq_scene.sequence_editor_create()
    files = sorted(frames_dir.glob('*.png'))[:n]
    strips = seq.strips if hasattr(seq, 'strips') else seq.sequences
    img = strips.new_image('frames', str(files[0]), 1, 1)
    for f in files[1:]:
        img.elements.append(f.name)
    for clip, a, b in order:
        txt = strips.new_effect(clip, 'TEXT', 2, frame_start=a + 1, length=b - a) \
            if 'length' in strips.new_effect.__doc__ else strips.new_effect(clip, 'TEXT', 2, frame_start=a + 1, frame_end=b + 1)
        txt.text = f'Temple Widow - {clip}'
        txt.font_size = 34
        txt.location = (0.03, 0.94)
        txt.anchor_x = 'LEFT'
    seq_scene.frame_start, seq_scene.frame_end = 1, n
    r = seq_scene.render
    r.image_settings.media_type = 'VIDEO' if hasattr(r.image_settings, 'media_type') else r.image_settings.file_format
    r.image_settings.file_format = 'FFMPEG'
    r.ffmpeg.format = 'MPEG4'
    r.ffmpeg.codec = 'H264'
    r.ffmpeg.constant_rate_factor = 'HIGH'
    r.filepath = str(OUT / 'TempleWidow-MCP-Animations.mp4')
    with bpy.context.temp_override(scene=seq_scene):
        bpy.ops.render.render(animation=True, scene=seq_scene.name)
    print('VIDEO', r.filepath, n, 'frames')


if '--stills' in args:
    stills()
    print('STILLS done')
if '--video' in args:
    video()
