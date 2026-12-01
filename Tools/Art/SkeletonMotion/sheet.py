"""Contact sheets of baked clips: one row per clip, picked frames, given views.

blender -b <animated.blend> --python sheet.py -- <rig> <out.png> <view,view> <Clip:f,f,f;Clip:f,f> [scale]
"""
import sys
from pathlib import Path

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import motionkit as mk  # noqa: E402
import review  # noqa: E402

argv = sys.argv[sys.argv.index('--') + 1:]
rig_name, out, views, spec = argv[:4]
scale = float(argv[4]) if len(argv) > 4 else 2.2
size = (int(argv[5]), int(argv[6])) if len(argv) > 6 else (360, 440)
zc = float(argv[7]) if len(argv) > 7 else None
rig = bpy.data.objects[rig_name]
scene = bpy.context.scene
review.setup_render(scene, size[0], size[1], 6)
cam = review.review_camera(scene)
extra = {'left_q': Vector((.8, -1, .15)), 'right_q': Vector((-.8, -1, .15)), 'top': Vector((0, -.2, 1)),
         'back': Vector((0, 1, .15)), 'right': Vector((-1, 0, .1)), 'left': Vector((1, 0, .1))}
studio = [o for o in scene.objects if o.name.startswith('Studio')]
cells = []
rows = [r.split(':') for r in spec.split(';')]
columns = max(len(r[1].split(',')) for r in rows)
for clip, frames in rows:
    action = bpy.data.actions[clip]
    frames = [int(x) for x in frames.split(',')]
    for view in views.split(','):
        direction = review.VIEWS.get(view, extra.get(view))
        for o in studio:
            o.hide_render = view in ('back', 'back_three_quarter', 'left', 'top')
        row = []
        for f in frames:
            mk.set_action(rig, action, f)
            hip = rig.pose.bones['Hips'].head
            target = Vector((hip.x, hip.y, zc if zc is not None else max(.55, min(1.0, hip.z * .85))))
            review.aim(cam, target, direction, scale)
            row.append(review.render_to_array(scene, Path(out).with_suffix('.cell.png')))
        while len(row) < columns:
            row.append(row[-1] * 0)
        cells.extend(row)
review.contact_sheet(cells, columns, out)
Path(out).with_suffix('.cell.png').unlink(missing_ok=True)
print('SHEET', out, flush=True)
