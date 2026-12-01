"""Join the frames rendered by render_animations.py --video into one MP4.

Run from the checkout root:
    blender -b --factory-startup --python Tools/Art/EmberKeeper/encode_video.py [-- <frames folder> <output.mp4>]

With the two arguments it joins any other folder of frames (the Unity review).
"""
import sys
from pathlib import Path

import bpy

ROOT = Path.cwd()
PROOF = ROOT / 'Logs/acceptance/ember-keeper-animation'
extra = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
source = ROOT / extra[0] if extra else PROOF / 'video-frames'
target = ROOT / extra[1] if extra else PROOF / 'EmberKeeper-Animations.mp4'
frames = sorted(source.glob('*.png'))
assert frames, 'render the frames first'
scene = bpy.context.scene
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
editor = scene.sequence_editor_create()
strips = editor.strips if hasattr(editor, 'strips') else editor.sequences
strip = strips.new_image('clips', str(frames[0]), 1, 1)
for frame in frames[1:]:
    strip.elements.append(frame.name)
scene.frame_start, scene.frame_end = 1, len(frames)
scene.render.fps = 30
scene.render.resolution_x, scene.render.resolution_y = 1280, 720
scene.render.resolution_percentage = 100
scene.view_settings.view_transform = 'Standard'
if hasattr(scene.render.image_settings, 'media_type'):
    scene.render.image_settings.media_type = 'VIDEO'
scene.render.image_settings.file_format = 'FFMPEG'
scene.render.ffmpeg.format = 'MPEG4'
scene.render.ffmpeg.codec = 'H264'
scene.render.ffmpeg.constant_rate_factor = 'HIGH'
scene.render.filepath = str(target)
bpy.ops.render.render(animation=True)
print('VIDEO', scene.render.filepath, len(frames), 'frames', flush=True)
