"""Render the baked greatsword clips beside the Mixamo catalogue frames.

Run on the blend written by greatsword_mixamo.py:
blender -b <out>/OathbrokenKnight-GreatSword.blend --python Tools/Art/OathbrokenKnight/review_mixamo_grip.py
        -- <reference-root> <sheet.png> [azimuth-degrees] [close]
With "close" the camera frames the hands at 1.5 m instead of the whole body.
<reference-root> holds Attack/, Spin/, Heavy/, Power/ with the catalogue
preview frames at 10 Hz (NNN.png), extracted from
SourceArt/LocalOnly/Models/OathbrokenKnight/mixamo-trace/Mixamo-vs-Oathbroken-84-frames.zip.
"""
import math
from pathlib import Path
import sys

import bpy
import numpy as np
from mathutils import Vector

arguments = sys.argv[sys.argv.index('--') + 1:]
REFERENCE = Path(arguments[0])
SHEET = Path(arguments[1])
AZIMUTH = math.radians(float(arguments[2])) if len(arguments) > 2 else math.radians(-20)
CELL = 360
CLOSE = 'close' in arguments[3:]
# Clip, catalogue folder and catalogue frame numbers (10 Hz) to compare.
PAIRS = [
    ('Aggro', 'Power', (0, 6, 10, 14)),
    ('Attack', 'Attack', (1, 4, 7, 9, 12)),
    ('Spin', 'Spin', (3, 6, 7, 10, 14)),
    ('Heavy', 'Heavy', (5, 13, 15, 16, 17)),
]

scene = bpy.context.scene
rig = next(obj for obj in scene.objects if obj.type == 'ARMATURE')
try:
    scene.render.engine = 'BLENDER_WORKBENCH'
except TypeError:
    pass
scene.display.shading.light = 'STUDIO'
scene.display.shading.color_type = 'MATERIAL'
scene.display.shading.show_shadows = False
scene.render.resolution_x = scene.render.resolution_y = CELL
scene.render.film_transparent = False
scene.render.image_settings.file_format = 'PNG'
camera_data = bpy.data.cameras.new('Review')
camera_data.lens = 50
camera = bpy.data.objects.new('Review', camera_data)
scene.collection.objects.link(camera)
scene.camera = camera


def aim_camera():
    if CLOSE:
        hands = [rig.matrix_world @ rig.pose.bones['Hand_' + side].head for side in 'RL']
        target, distance = (hands[0] + hands[1]) / 2, 1.5
    else:
        target, distance = Vector((0, 0, 1.0)), 4.6
    camera.location = target + Vector((math.sin(AZIMUTH), -math.cos(AZIMUTH), .08)) * distance
    camera.rotation_euler = (target - camera.location).to_track_quat('-Z', 'Y').to_euler()


def pixels(path):
    image = bpy.data.images.load(str(path))
    width, height = image.size
    data = np.array(image.pixels[:], dtype=np.float32).reshape(height, width, 4)
    bpy.data.images.remove(image)
    side = min(width, height)
    rows = ((np.arange(CELL) + .5) * side / CELL + (height - side) / 2).astype(int)
    cols = ((np.arange(CELL) + .5) * side / CELL + (width - side) / 2).astype(int)
    return data[rows][:, cols]


def render(action_name, frame):
    action = bpy.data.actions[action_name]
    rig.animation_data.action = action
    rig.animation_data.action_slot = action.slots[0]
    scene.frame_set(frame)
    aim_camera()
    scene.render.filepath = str(SHEET.parent / '_cell.png')
    bpy.ops.render.render(write_still=True)
    return pixels(SHEET.parent / '_cell.png')


cells = []
for clip, folder, indices in PAIRS:
    for index in indices:
        reference = pixels(REFERENCE / folder / f'{index:03d}.png')
        ours = render(clip, 1 + 3 * index)
        cells.append(np.concatenate((reference, ours), axis=1))
columns = 3
while len(cells) % columns:
    cells.append(np.ones_like(cells[0]))
rows = [np.concatenate(cells[i:i + columns], axis=1) for i in range(0, len(cells), columns)]
sheet = np.concatenate(rows[::-1], axis=0)
height, width = sheet.shape[:2]
image = bpy.data.images.new('sheet', width, height, alpha=True)
image.pixels = sheet.ravel()
image.filepath_raw = str(SHEET)
image.file_format = 'PNG'
image.save()
(SHEET.parent / '_cell.png').unlink(missing_ok=True)
print('SHEET', SHEET, width, height)
