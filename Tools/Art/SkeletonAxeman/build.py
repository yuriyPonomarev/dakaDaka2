"""Assemble the Skeleton Axeman: the bare v4 roster skeleton with the great axe (axe.py) in its hands.

Run from the checkout root, after axe.py:
    blender -b --factory-startup --python-exit-code 9 --python Tools/Art/SkeletonAxeman/build.py

Writes SourceArt/Original/SkeletonAxeman/SkeletonAxeman.blend (rig Skeleton_v4, body AnatomicalSkeleton, the axe skinned
whole to an added bone Axe under Hand_R) and SkeletonAxeman.json (budget, grip, finger wraps).

Grip (measured on the reference SkeletonAxeman, Tools/DarkerReference/mob_bones.py tracks, every frame of idle, walk, the
three attacks and the hit): in the hand frame F (wrist to middle knuckle), A (pinky to index knuckle, square to F), N
(back of the hand) the haft runs along 0.524 F + 0.849 A - 0.058 N, the blade edge points 0.846 F - 0.520 A + 0.058 N and
the haft axis passes 0.754 L along F, 0.171 L towards the pinky and 0.209 L on the palm side of the wrist (L = wrist to
middle knuckle). Both hands hold with the thumb towards the head. Our hands keep that relation (the haft is pushed off the
palm until it clears the metacarpals); the fingers are curled round the haft here (our own fit), the same wrap in every
clip because the haft never moves in the hand.
"""
import json
import sys
from collections import Counter
from math import radians
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

ROOT = Path.cwd()
sys.path.insert(0, str(ROOT / 'Tools/Art/SkeletonMotion'))
import motionkit as mk  # noqa: E402

OUT = ROOT / 'SourceArt/Original/SkeletonAxeman'
TRIANGLE_LIMIT = 20_000
GRIP = 0.335                      # axe.py: centre of the rear-hand wrap, metres from the butt
HAFT_R = {'R': .0205, 'L': .0180}  # haft half width with the leather wrap (rear hand) and bare (front hand)
FINGER_R = .0085                  # finger bone half thickness of the v4 skeleton
H_HF = Vector((.524, .849, -.058)).normalized()
E_HF = Vector((.846, -.520, .058)).normalized()
C_HF = Vector((.754, -.171, -.209))
REDUCE = {'Hips': .85, 'Toes': .75, 'Foot': .85}    # the 20k budget: pelvis and feet are the densest hidden-ish pieces
FINGERS = ('Index', 'Middle', 'Ring', 'Little')


def log(*a):
    print('AXEMAN', *a, flush=True)


bpy.ops.wm.open_mainfile(filepath=str(mk.ARCHIVE), use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects['Skeleton_v4']
body = bpy.data.objects['AnatomicalSkeleton']
for name in ('Fill', 'Key', 'Rim', 'Silhouette review'):
    ob = bpy.data.objects.get(name)
    if ob is not None:
        bpy.data.objects.remove(ob)
for action in list(bpy.data.actions):
    bpy.data.actions.remove(action)
rig.animation_data_create()
rig.animation_data.action = None
for pb in rig.pose.bones:
    pb.matrix_basis.identity()
bpy.context.view_layer.update()


def triangles(objects):
    graph = bpy.context.evaluated_depsgraph_get()
    total = 0
    for o in objects:
        m = o.evaluated_get(graph).data
        m.calc_loop_triangles()
        total += len(m.loop_triangles)
    return total


# ---------------------------------------------------------------- budget: a light collapse of the pelvis and feet
def reduce_body():
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    before = set(scene.objects)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.separate(type='LOOSE')
    bpy.ops.object.mode_set(mode='OBJECT')
    pieces = [body] + sorted(set(scene.objects) - before, key=lambda o: o.name)
    for piece in pieces:
        if len(piece.data.polygons) < 8:
            continue
        labels = Counter()
        for v in piece.data.vertices:
            g = max(v.groups, key=lambda g: g.weight, default=None)
            if g is not None:
                labels[piece.vertex_groups[g.group].name.removesuffix('_L').removesuffix('_R')] += 1
        label = labels.most_common(1)[0][0] if labels else ''
        if label in REDUCE:
            mod = piece.modifiers.new('Game mesh reduction', 'DECIMATE')
            mod.decimate_type = 'COLLAPSE'
            mod.ratio = REDUCE[label]
            mod.use_collapse_triangulate = True
            with bpy.context.temp_override(object=piece, active_object=piece):
                if len(piece.modifiers) > 1:
                    bpy.ops.object.modifier_move_to_index(modifier=mod.name, index=0)
                bpy.ops.object.modifier_apply(modifier=mod.name)
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for piece in pieces:
        piece.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    assert bpy.context.object == body and body.modifiers[0].type == 'ARMATURE'


body_before = triangles([body])
reduce_body()
body_after = triangles([body])
log('body triangles', body_before, '->', body_after)

# ---------------------------------------------------------------- the axe
with bpy.data.libraries.load(str(OUT / 'GreatAxe.blend'), link=False) as (src, dst):
    dst.objects = ['Great Axe']
axe = dst.objects[0]
scene.collection.objects.link(axe)
axe.parent = None
axe_local_z = [v.co.z for v in axe.data.vertices]
assert -.05 < min(axe_local_z) < 0 and abs(max(abs(v.co.x) for v in axe.data.vertices) - .28) < .05, 'axe.py frame: butt of the haft at z = 0, spike below'
P = mk.Poser(rig)
P.rest()
P.update()


def hand_frame(side):
    """Armature-space hand frame: wrist, F (to the middle knuckle), A (pinky to index, square to F), N (back of the hand), L."""
    h = P.head('Hand_' + side)
    f = P.head('Middle1_' + side) - h
    length = f.length
    f.normalize()
    a = P.head('Index1_' + side) - P.head('Little1_' + side)
    a = (a - f * f.dot(a)).normalized()
    # our frame is right-handed and the reference's left-handed: the reference's (A x F) for the right hand is F x A here
    n = f.cross(a) if side == 'R' else a.cross(f)
    return h, f, a, n, length


def in_frame(frame, v):
    _, f, a, n, _ = frame
    return f * v.x + a * v.y + n * v.z


def grip_line(side, push=0.0):
    """Haft axis through the fist: centre point, haft direction, blade direction (armature space)."""
    fr = hand_frame(side)
    h, f, a, n, length = fr
    centre = h + in_frame(fr, C_HF) * length - n * push
    return centre, in_frame(fr, H_HF).normalized(), in_frame(fr, E_HF).normalized()


GROUP = {g.index: g.name for g in body.vertex_groups}


def hand_points(side, posed=True):
    """Armature-space vertices of the palm and the finger bones of one hand (the skin follows the current pose)."""
    graph = bpy.context.evaluated_depsgraph_get()
    ev = body.evaluated_get(graph)
    to_arm = rig.matrix_world.inverted() @ body.matrix_world
    names = {'Hand_' + side} | {f'{f}{i}_{side}' for f in FINGERS for i in (1, 2, 3)} | {f'Thumb{i}_{side}' for i in (1, 2)}
    palm, fingers = [], []
    for v, ve in zip(body.data.vertices, ev.data.vertices):
        if not v.groups:
            continue
        g = GROUP[max(v.groups, key=lambda g: g.weight).group]
        if g in names:
            (palm if g == 'Hand_' + side else fingers).append(to_arm @ ve.co)
    return palm, fingers


def axis_distance(p, centre, direction):
    d = p - centre
    return (d - direction * direction.dot(d)).length, direction.dot(d)


def palm_push(side):
    """How far the haft must move further to the palm side (-N) so that no palm vertex is inside it, and the clearance left."""
    palm, _ = hand_points(side)
    centre, hd, _ = grip_line(side)
    fr = hand_frame(side)
    n = fr[3]
    radius = HAFT_R[side] + .002
    push = 0.0
    for _ in range(60):
        c = centre - n * push
        worst = min((axis_distance(p, c, hd)[0] for p in palm if abs(axis_distance(p, c, hd)[1]) < .08), default=9)
        if worst >= radius:
            break
        push += .001
    return push, worst


# ---------------------------------------------------------------- finger wraps round the haft (our fit)
def chain_points(points, axis, angles):
    """Rotate a finger chain (joint list) about axis through each joint in turn; returns the new joint positions."""
    pts = [p.copy() for p in points]
    for i, ang in enumerate(angles):
        q = Quaternion(axis, ang)
        pivot = pts[i]
        for k in range(i + 1, len(pts)):
            pts[k] = pivot + q @ (pts[k] - pivot)
    return pts


def wrap_cost(pts, centre, hd, target):
    cost = 0.0
    for i, p in enumerate(pts[1:], 1):
        d, along = axis_distance(p, centre, hd)
        miss = d - target
        cost += (miss * miss) * (1 if miss > 0 else 30)
        # samples along the phalanx: no part may sink into the haft
        q = (pts[i - 1] + p) * .5
        dq, _ = axis_distance(q, centre, hd)
        if dq < target:
            cost += 30 * (target - dq) ** 2
    return cost


def fit_finger(side, finger, centre, hd, n, thumb=False):
    names = [f'{finger}{i}_{side}' for i in ((1, 2) if thumb else (1, 2, 3))]
    joints = [P.head(nm) for nm in names] + [P.pb[names[-1]].tail.copy()]
    seg = (joints[1] - joints[0]).normalized()
    # curl axis: square to the finger, such that a positive turn moves the tip towards the palm (-N)
    axis = seg.cross(-n).normalized()
    target = HAFT_R[side] + FINGER_R
    angles = [0.0] * (len(joints) - 1)
    best = wrap_cost(chain_points(joints, axis, angles), centre, hd, target)
    for step in (radians(8), radians(4), radians(2), radians(1), radians(.5)):
        improved = True
        while improved:
            improved = False
            for i in range(len(angles)):
                for sgn in (1, -1):
                    trial = list(angles)
                    trial[i] = min(radians(115), max(radians(-15), trial[i] + sgn * step))
                    c = wrap_cost(chain_points(joints, axis, trial), centre, hd, target)
                    if c < best - 1e-12:
                        best, angles, improved = c, trial, True
    # apply as armature-space turns, joint by joint
    for nm, ang in zip(names, angles):
        P.rotate_about(nm, Quaternion(axis, ang))
    pts = chain_points(joints, axis, angles)
    dist = [axis_distance(p, centre, hd)[0] for p in pts[1:]]
    return {'angles_deg': [round(np.degrees(a), 1) for a in angles], 'joint_to_axis_cm': [round(d * 100, 2) for d in dist]}


report = {'body_triangles_before': body_before, 'body_triangles': body_after, 'reduce': REDUCE}
grips = {}
fits = {}
for side in ('R', 'L'):
    push, clear = palm_push(side)
    centre, hd, ed = grip_line(side, push)
    fr = hand_frame(side)
    fits[side] = {}
    for finger in FINGERS:
        fits[side][finger] = fit_finger(side, finger, centre, hd, fr[3])
    fits[side]['Thumb'] = fit_finger(side, 'Thumb', centre, hd, fr[3], thumb=True)
    # finger basis rotations (local, rest-relative): the same in every clip
    names = [f'{f}{i}_{side}' for f in FINGERS for i in (1, 2, 3)] + [f'Thumb{i}_{side}' for i in (1, 2)]
    grips[side] = {nm: list(P.pb[nm].rotation_quaternion) for nm in names}
    # the grip relation in the hand frame (our hand), for animate.py
    h, f, a, n, length = hand_frame(side)
    M = Matrix((f, a, n))
    grips[side + '_relation'] = {'centre_hf': list(M @ (centre - h)), 'haft_hf': list(M @ hd), 'edge_hf': list(M @ ed),
                                 'palm_push_m': round(push, 4), 'palm_clearance_m': round(clear, 4), 'hand_length_m': round(length, 4)}
    log('grip', side, 'push %.3f clearance %.4f' % (push, clear), json.dumps(fits[side]))

# ---------------------------------------------------------------- the Axe bone (right hand) and the rigid skin
P.update()
centre, hd, ed = grip_line('R', grips['R_relation']['palm_push_m'])
side_axis = hd.cross(ed).normalized()
M_axe = Matrix((ed, side_axis, hd)).transposed().to_4x4()      # axe local X = edge, Y = Z x X, Z = haft
M_axe.translation = centre - hd * GRIP
# the fingers were curled in pose mode; the rest pose (bind) stays the archive's open hand
finger_pose = {nm: P.pb[nm].rotation_quaternion.copy() for side in ('R', 'L') for nm in grips[side]}
P.rest()
P.update()
axe.matrix_world = rig.matrix_world @ M_axe
bpy.context.view_layer.objects.active = rig
for o in bpy.context.view_layer.objects:
    o.select_set(False)
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
eb = rig.data.edit_bones.new('Axe')
eb.head = centre
eb.tail = centre + hd * .30
eb.align_roll(ed.cross(hd))
eb.parent = rig.data.edit_bones['Hand_R']
eb.use_connect = False
eb.use_deform = True
bpy.ops.object.mode_set(mode='OBJECT')
P = mk.Poser(rig)
bone_x = (rig.data.bones['Axe'].matrix_local.to_3x3().col[0]).normalized()
assert bone_x.dot(ed) > .999, bone_x
world = axe.matrix_world.copy()
axe.parent = rig
axe.matrix_parent_inverse = rig.matrix_world.inverted()
axe.matrix_world = world
group = axe.vertex_groups.new(name='Axe')
group.add(list(range(len(axe.data.vertices))), 1.0, 'REPLACE')
mod = axe.modifiers.new('Armature', 'ARMATURE')
mod.object = rig
total = triangles([body, axe])
log('total triangles', total)
assert total <= TRIANGLE_LIMIT, total

# grip check: with the fingers curled, the hand skin against the haft (closest approach per bone group)
for nm, q in finger_pose.items():
    P.pb[nm].rotation_quaternion = q
P.update()
contact = {}
for side in ('R', 'L'):
    palm, fingers = hand_points(side)
    c, hdir, _ = grip_line(side, grips[side + '_relation']['palm_push_m'])
    dp = min(axis_distance(p, c, hdir)[0] for p in palm if abs(axis_distance(p, c, hdir)[1]) < .08)
    df = sorted(axis_distance(p, c, hdir)[0] for p in fingers)
    inside = sum(1 for d in df if d < HAFT_R[side] - .002)
    contact[side] = {'palm_min_axis_cm': round(dp * 100, 2), 'finger_min_axis_cm': round(df[0] * 100, 2),
                     'finger_vertices_inside_haft': inside, 'finger_vertices': len(df)}
log('contact', json.dumps(contact))
P.rest()
P.update()

report.update({'axe_triangles': triangles([axe]), 'triangles': total, 'limit': TRIANGLE_LIMIT, 'grip_m': GRIP,
               'haft_radius_m': HAFT_R, 'finger_fits': fits, 'grip_contact': contact,
               'axe_bone': {'head': list(rig.data.bones['Axe'].head_local), 'tail': list(rig.data.bones['Axe'].tail_local)},
               'finger_grip': {k: v for k, v in grips.items()}})
OUT.mkdir(parents=True, exist_ok=True)
(OUT / 'SkeletonAxeman.json').write_text(json.dumps(report, indent=1), encoding='utf-8')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'SkeletonAxeman.blend'))
log('saved', OUT / 'SkeletonAxeman.blend')
