"""Render the fireball burst close up at 30 frames a second: a hit on the floor, then a hit on a body.

Run from the checkout root after fireball.py:
    blender -b --factory-startup --python Tools/Art/EmberKeeper/burst_video.py
then join the frames:
    blender -b --factory-startup --python Tools/Art/EmberKeeper/encode_video.py -- Logs/acceptance/ember-keeper-animation/burst-frames Logs/acceptance/ember-keeper-animation/Fireball-Burst.mp4

The floor hit has the burst centred on the floor, so the floor hides its lower half; the
body hit has it 1.2 m up beside a grey stand-in, with the floor-only mesh hidden, as the
game does it.
"""
from math import cos, sin
from pathlib import Path

import bpy
from mathutils import Vector as V

ROOT = Path.cwd()
OUT = ROOT / 'SourceArt/Original/EmberKeeper'
FRAMES = ROOT / 'Logs/acceptance/ember-keeper-animation/burst-frames'
FRAMES.mkdir(parents=True, exist_ok=True)
for old in FRAMES.glob('*.png'):
    old.unlink()
bpy.ops.wm.open_mainfile(filepath=str(OUT / 'EmberKeeper-Fireball.blend'), use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects['Ember_Fireball']
ground_mesh = bpy.data.objects['Fireball | ground']
action = bpy.data.actions['Fireball_Explode']
rig.animation_data.action = action
rig.animation_data.action_slot = action.slots[0]

stone = bpy.data.materials.new('Preview | stone')
stone.use_nodes = True
shader = next(n for n in stone.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
shader.inputs['Base Color'].default_value = (.11, .10, .095, 1)
shader.inputs['Roughness'].default_value = .9
floor_data = bpy.data.meshes.new('Preview | floor')
floor_data.from_pydata([(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [], [(0, 1, 2, 3)])
floor_data.materials.append(stone)
floor = bpy.data.objects.new('Preview | floor', floor_data)
scene.collection.objects.link(floor)
# the player stand-in for the body hit, 1.82 m tall, its chest where the ball meets it
rings = [(.0, .16), (.10, .19), (.95, .21), (1.42, .24), (1.50, .10), (1.58, .11), (1.74, .12), (1.82, .0)]
points, faces = [], []
for height, radius in rings:
    points += [(radius * cos(6.2832 * k / 8), radius * sin(6.2832 * k / 8), height) for k in range(8)]
for j in range(len(rings) - 1):
    faces += [(j * 8 + k, j * 8 + (k + 1) % 8, (j + 1) * 8 + (k + 1) % 8, (j + 1) * 8 + k) for k in range(8)]
body_data = bpy.data.meshes.new('Preview | stand-in')
body_data.from_pydata(points, [], faces)
grey = bpy.data.materials.new('Preview | grey')
grey.use_nodes = True
next(n for n in grey.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Base Color'].default_value = (.20, .22, .26, 1)
body_data.materials.append(grey)
stand_in = bpy.data.objects.new('Preview | stand-in', body_data)
stand_in.location = (0, .30, 0)
scene.collection.objects.link(stand_in)
lamp = bpy.data.objects.new('Preview | burst light', bpy.data.lights.new('Preview | burst light', 'POINT'))
lamp.data.color = (1, .58, .24)
lamp.data.shadow_soft_size = .3
scene.collection.objects.link(lamp)
fill = bpy.data.objects.new('Preview | cool fill', bpy.data.lights.new('Preview | cool fill', 'SUN'))
fill.data.color, fill.data.energy = (.55, .65, 1.), .25
fill.rotation_euler = (.9, 0, .6)
scene.collection.objects.link(fill)
lens = bpy.data.cameras.new('Preview | camera')
lens.lens = 32
camera = bpy.data.objects.new('Preview | camera', lens)
scene.collection.objects.link(camera)
scene.camera = camera
world = scene.world or bpy.data.worlds.new('World')
scene.world = world
world.use_nodes = True
background = next(n for n in world.node_tree.nodes if n.type == 'BACKGROUND')
background.inputs['Color'].default_value = (.012, .011, .010, 1)
scene.render.engine = 'BLENDER_EEVEE'
scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage = 1280, 720, 100
scene.view_settings.view_transform = 'Standard'
if hasattr(scene, 'eevee') and hasattr(scene.eevee, 'taa_render_samples'):
    scene.eevee.taa_render_samples = 32

last = int(action.frame_range[1])
index = 0
for height, label in ((0., 'floor'), (1.2, 'body')):
    rig.location = (0, 0, height)
    ground_mesh.hide_render = height > 0
    stand_in.hide_render = height == 0
    target = V((0, 0, max(.75, height)))
    camera.location = target + V((.55, -1, .30)).normalized() * 8.5
    camera.rotation_euler = (target - camera.location).to_track_quat('-Z', 'Y').to_euler()
    lamp.location = (0, -.4, height + .5)
    for frame in list(range(1, last + 1, 2)) + [last] * 10:          # 30 frames a second, then a third of a second of floor
        scene.frame_set(frame)
        bones = rig.pose.bones
        lamp.data.energy = 420 * max(bones['Flash'].scale) / 4.2 + 160 * max(bones['Blaze'].scale) + 8
        scene.render.filepath = str(FRAMES / ('%05d.png' % index))
        bpy.ops.render.render(write_still=True)
        index += 1
    for _ in range(8):                                                # a short dark beat between the two hits
        scene.frame_set(1)
        lamp.data.energy = 0
        rig.location = (0, 0, -50)
        scene.render.filepath = str(FRAMES / ('%05d.png' % index))
        bpy.ops.render.render(write_still=True)
        index += 1
print('BURST_FRAMES', index, flush=True)
