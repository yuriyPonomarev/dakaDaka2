"""Render every baked Oathbroken Knight clip in sequence into one labelled MP4.

blender -b <out>/OathbrokenKnight-GreatSword.blend --python Tools/Art/OathbrokenKnight/render_clip_reel.py
        -- <video.mp4> [frames-folder] [--assemble-only]
"""
from pathlib import Path
import math
import sys

import bpy
from mathutils import Vector

arguments = sys.argv[sys.argv.index('--') + 1:]
ASSEMBLE_ONLY = '--assemble-only' in arguments
arguments = [a for a in arguments if a != '--assemble-only']
VIDEO = Path(arguments[0])
FRAMES = Path(arguments[1]) if len(arguments) > 1 else VIDEO.parent / (VIDEO.stem + '-frames')
FRAMES.mkdir(parents=True, exist_ok=True)
# Clip, caption, number of loops.
CLIPS = [
    ('Idle', 'Great Sword Idle - stance', 2),
    ('Aggro', 'Great Sword Power Up - aggro', 1),
    ('Advance', 'Great Sword Walk (1) - advance', 3),
    ('Attack', 'Great Sword Slash - attack', 1),
    ('Spin', 'Great Sword High Spin Attack - strong attack', 1),
    ('Heavy', 'Great Sword Casting - heavy attack', 1),
    ('Retreat', 'Great Sword Walk - retreat', 2),
    ('Hit', 'Great Sword Impact - hit reaction', 1),
    ('Death', 'Death (authored)', 1),
]

scene = bpy.context.scene
rig = next(obj for obj in scene.objects if obj.type == 'ARMATURE')
engines = [item.identifier for item in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items]
scene.render.engine = next((e for e in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE') if e in engines), 'BLENDER_WORKBENCH')
scene.render.resolution_x, scene.render.resolution_y = 1280, 720
scene.render.resolution_percentage = 100
scene.render.fps, scene.render.fps_base = 30, 1
scene.render.image_settings.file_format = 'PNG'
scene.render.film_transparent = False

camera_data = bpy.data.cameras.new('Reel')
camera_data.lens = 40
camera = bpy.data.objects.new('Reel', camera_data)
scene.collection.objects.link(camera)
scene.camera = camera
target = Vector((0, -.25, 1.05))
azimuth = math.radians(-28)
camera.location = target + Vector((math.sin(azimuth) * 4.4, -math.cos(azimuth) * 4.4, .55))
camera.rotation_euler = (target - camera.location).to_track_quat('-Z', 'Y').to_euler()

ranges = []
index = 0
for clip, caption, loops in CLIPS:
    action = bpy.data.actions[clip]
    rig.animation_data.action = action
    rig.animation_data.action_slot = action.slots[0]
    first, last = map(round, action.frame_range)
    start = index
    for _ in range(loops):
        for frame in range(first, last + 1):
            if not ASSEMBLE_ONLY:
                scene.frame_set(frame)
                scene.render.filepath = str(FRAMES / f'{index:05d}.png')
                bpy.ops.render.render(write_still=True)
            index += 1
    ranges.append((start, index, caption))
    print('CLIP', clip, start, index, flush=True)

# Assemble the frames with captions in the sequencer of a separate scene.
edit = bpy.data.scenes.new('Reel edit')
edit.render.resolution_x, edit.render.resolution_y = 1280, 720
edit.render.resolution_percentage = 100
edit.render.fps, edit.render.fps_base = 30, 1
editor = edit.sequence_editor_create()
strips = editor.strips if hasattr(editor, 'strips') else editor.sequences
files = sorted(FRAMES.glob('*.png'))
images = strips.new_image('frames', str(files[0]), channel=1, frame_start=1)
for path in files[1:]:
    images.elements.append(path.name)
images.frame_final_duration = len(files)
for start, end, caption in ranges:
    text = strips.new_effect(name=caption[:60], type='TEXT', channel=2, frame_start=start + 1,
                             length=end - start) if 'length' in strips.new_effect.__doc__ else \
        strips.new_effect(name=caption[:60], type='TEXT', channel=2, frame_start=start + 1, frame_end=end + 1)
    text.text = caption
    text.font_size = 34
    text.location = (.03, .93)
    text.anchor_x = 'LEFT'
    text.use_shadow = True
edit.frame_start, edit.frame_end = 1, len(files)
if hasattr(edit.render.image_settings, 'media_type'):
    edit.render.image_settings.media_type = 'VIDEO'
edit.render.image_settings.file_format = 'FFMPEG'
edit.render.ffmpeg.format = 'MPEG4'
edit.render.ffmpeg.codec = 'H264'
edit.render.ffmpeg.constant_rate_factor = 'HIGH'
edit.render.filepath = str(VIDEO)
bpy.ops.render.render(animation=True, scene=edit.name)
print('VIDEO', VIDEO, len(files), flush=True)
