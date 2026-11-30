"""Save chosen frames of a video as PNGs (Blender's own decoder, no ffmpeg needed) and print its frame count and size.

  blender -b --factory-startup --python video_frames.py -- <video.mp4> <out_prefix> <frame> [<frame> ...]
"""
import bpy, sys

a = sys.argv[sys.argv.index('--') + 1:]
src, prefix, frames = a[0], a[1], [int(f) for f in a[2:]]
clip = bpy.data.movieclips.load(src)
print('INFO frames', clip.frame_duration, 'size', tuple(clip.size), 'fps', clip.fps)
sc = bpy.context.scene
for o in list(sc.objects):
    bpy.data.objects.remove(o, do_unlink=True)
sc.sequence_editor_create()
strips = sc.sequence_editor.strips if hasattr(sc.sequence_editor, 'strips') else sc.sequence_editor.sequences
strip = strips.new_movie('v', src, 1, 1)
sc.render.resolution_x, sc.render.resolution_y = clip.size
sc.render.resolution_percentage = 100
sc.frame_start, sc.frame_end = 1, clip.frame_duration
try:
    sc.render.image_settings.media_type = 'IMAGE'
except Exception:
    pass
sc.render.image_settings.file_format = 'PNG'
for f in frames:
    sc.frame_set(f)
    sc.render.filepath = f'{prefix}_{f:04d}.png'
    bpy.ops.render.render(write_still=True)
    print('FRAME', sc.render.filepath)
