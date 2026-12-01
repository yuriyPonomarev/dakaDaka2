"""Labelled MP4 of baked clips at 30 FPS, two views side by side.

blender -b --factory-startup <Animated.blend> --python reel.py -- <rig> <out.mp4> <title> <Clip[*loops],Clip,...> [scale]
Loops play the given number of times (default 2 for looping clips listed with *2).
"""
import json
import sys
from pathlib import Path

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import motionkit as mk  # noqa: E402
import review  # noqa: E402

argv = sys.argv[sys.argv.index('--') + 1:]
rig_name, out, title, spec = argv[:4]
scale = float(argv[4]) if len(argv) > 4 else 2.6
out = Path(out)
frames_dir = Path(argv[5]) if len(argv) > 5 else out.parent / (out.stem + '-frames')
frames_dir.mkdir(parents=True, exist_ok=True)
zc = float(argv[6]) if len(argv) > 6 else None
rig = bpy.data.objects[rig_name]
scene = bpy.context.scene
W, H = 540, 640
review.setup_render(scene, W, H, 8)
cam = review.review_camera(scene)
views = (Vector((-.7, -1, .16)), Vector((-1, .05, .10)))
ordered, spans = [], []
for item in spec.split(','):
    name, _, rep = item.partition('*')
    rep = int(rep or 1)
    action = bpy.data.actions[name]
    last = round(action.frame_range[1])
    first = len(ordered) + 1
    steps = [f for _ in range(rep) for f in range(1, last + 1, 2)]
    for f in steps:
        mk.set_action(rig, action, f)
        hip = rig.pose.bones['Hips'].head
        target = Vector((hip.x, hip.y, zc if zc is not None else max(.5, min(1.1, hip.z * .92))))
        halves = []
        for d in views:
            review.aim(cam, target, d, scale)
            halves.append(review.render_to_array(scene, frames_dir / 'cell.png'))
        import numpy as np
        frame = np.concatenate(halves, axis=1)
        path = frames_dir / f'{len(ordered) + 1:05d}.png'
        review.save_array(frame, path)
        ordered.append(path.name)
    ordered.extend([ordered[-1]] * 10)
    spans.append({'clip': name, 'first': first, 'end': len(ordered) + 1, 'plays': rep})
    print('REEL', name, len(steps), flush=True)

edit = bpy.data.scenes.new('reel')
edit.render.resolution_x, edit.render.resolution_y = W * 2, H
edit.render.resolution_percentage = 100
edit.render.fps, edit.render.fps_base = 30, 1
edit.frame_start, edit.frame_end = 1, len(ordered)
strips = edit.sequence_editor_create().strips
images = strips.new_image('frames', str(frames_dir / ordered[0]), channel=1, frame_start=1)
for f in ordered[1:]:
    images.elements.append(f)
images.frame_final_duration = len(ordered)


def text(content, channel, start, end, y, size, color):
    t = strips.new_effect(name=content[:40], type='TEXT', channel=channel, frame_start=start, length=end - start)
    t.text = content
    t.location = (.03, y)
    t.anchor_x = 'LEFT'
    t.font_size = size
    t.color = color
    t.use_shadow = True


for i, s in enumerate(spans, 1):
    text(f'{title.upper()}   /   {i:02d} OF {len(spans)}', 2, s['first'], s['end'], .95, 18, (.91, .75, .50, 1))
    label = s['clip'] + ('   (loop x%d)' % s['plays'] if s['plays'] > 1 else '')
    text(label, 3, s['first'], s['end'], .895, 30, (1, .98, .92, 1))
edit.render.image_settings.media_type = 'VIDEO'
edit.render.image_settings.file_format = 'FFMPEG'
edit.render.ffmpeg.format = 'MPEG4'
edit.render.ffmpeg.codec = 'H264'
edit.render.ffmpeg.constant_rate_factor = 'HIGH'
edit.render.filepath = str(out)
bpy.ops.render.render(animation=True, scene=edit.name)
(out.parent / (out.stem + '-timeline.json')).write_text(
    json.dumps({'fps': 30, 'frames': len(ordered), 'clips': spans}, indent=2) + '\n', encoding='utf-8')
print('VIDEO', out, len(ordered), flush=True)
