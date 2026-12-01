"""Take the forward travel out of the Temple Widow's leap and spin: in the game the code moves the enemy.

    blender -b --factory-startup --python-exit-code 9 --python Tools/Art/TempleWidowMCP/root_travel.py

Owner, 1 Dec 2026: the code moves the enemy, not the clip. anim.py authors LeapStrike (2.8 m) and SpinSlash
(3.4 m) with the body travelling forward (-Y). This pass, run after anim.py's bake_all and before export.py,
measures each frame's forward travel of the Hips (the root bone, so the whole body moves with it), makes it
monotonic (a crouch that draws the hips back is posture, not travel), subtracts it from the Hips keys, and
writes the curve to TempleWidowMCP-travel.json (metres forward per frame, 60 FPS) for the enemy code to move
the agent along. Played together, clip plus code give the authored motion with the feet where they were.
It saves the .blend in place; a fresh bake_all puts the travel back, so run this again after one.
"""
from pathlib import Path
import json

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]
SRC = ROOT / 'SourceArt/Original/TempleWidowMCP/TempleWidowMCP.blend'
OUT = SRC.with_name('TempleWidowMCP-travel.json')
CLIPS = ('LeapStrike', 'SpinSlash')
FORWARD = Vector((0, -1, 0))                          # armature space: -Y forward, Z up

bpy.ops.wm.open_mainfile(filepath=str(SRC), use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects['Skeleton_v4']
hips = rig.pose.bones['Hips']
assert hips.parent is None, 'Hips must be the root bone'
rest = rig.data.bones['Hips'].matrix_local.to_3x3()
to_local = rest.inverted()
state = rig.animation_data


def channels(action):
    """The F-curves of an action: Blender 5 keeps them in the channel bag of the action's slot."""
    if hasattr(action, 'fcurves'):
        return action.fcurves
    return action.layers[0].strips[0].channelbag(action.slots[0]).fcurves


report = {'fps': 60, 'forward': 'Unity +Z of the prefab (Blender -Y)', 'clips': {}}

for name in CLIPS:
    action = bpy.data.actions[name]
    state.action = action
    if hasattr(state, 'action_slot') and action.slots:
        state.action_slot = action.slots[0]
    first, last = (int(round(x)) for x in action.frame_range)
    frames = list(range(first, last + 1))
    head = []
    for f in frames:
        scene.frame_set(f)
        head.append(hips.head.copy())                 # armature space, the action applied
    already = abs((head[-1] - head[0]).dot(FORWARD))
    if already < .05:
        print('SKIP', name, 'travels', round(already, 3), 'm: already taken out', flush=True)
        report['clips'][name] = json.loads(OUT.read_text(encoding='utf-8'))['clips'][name] if OUT.exists() else None
        continue
    raw = [(h - head[0]).dot(FORWARD) for h in head]
    travel, most = [], 0.
    for r in raw:                                     # monotonic: posture may draw the hips back, travel never does
        most = max(most, r)
        travel.append(most)
    total = travel[-1]
    # the Hips location keys are in its rest frame: an armature-space shift d becomes rest^-1 @ d
    curves = [c for c in channels(action) if c.data_path == 'pose.bones["Hips"].location']
    assert len(curves) == 3, (name, len(curves))
    by_frame = {f: i for i, f in enumerate(frames)}
    moved = 0
    for curve in curves:
        for key in curve.keyframe_points:
            i = by_frame.get(int(round(key.co.x)))
            if i is None:
                continue
            shift = to_local @ (FORWARD * travel[i])
            key.co.y -= shift[curve.array_index]
            key.handle_left.y -= shift[curve.array_index]
            key.handle_right.y -= shift[curve.array_index]
            moved += 1
        curve.update()
    assert moved >= 3 * len(frames) * .9, (name, moved, len(frames))
    # check: the hips now stay put along the travel, apart from posture
    left = []
    for f in frames:
        scene.frame_set(f)
        left.append((hips.head - head[0]).dot(FORWARD))
    report['clips'][name] = {'frames': len(frames), 'seconds': (len(frames) - 1) / 60, 'total_m': round(total, 4),
                             'travel_m': [round(t, 4) for t in travel],
                             'hips_forward_left_m': [round(min(left), 3), round(max(left), 3)]}
    print('TRAVEL', name, 'total', round(total, 3), 'm over', len(frames), 'frames; hips left within',
          report['clips'][name]['hips_forward_left_m'], flush=True)

state.action = bpy.data.actions['Guard']
if hasattr(state, 'action_slot') and bpy.data.actions['Guard'].slots:
    state.action_slot = bpy.data.actions['Guard'].slots[0]
scene.frame_set(1)
bpy.ops.wm.save_mainfile()
OUT.write_text(json.dumps(report, indent=1) + '\n', encoding='utf-8')
print('SAVED', SRC.name, OUT.name, flush=True)
