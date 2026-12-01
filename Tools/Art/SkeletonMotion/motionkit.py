"""Shared pose tools for the skeleton roster (v4 rig, 60 FPS archive).

Run inside Blender. Poses are dicts bone -> (location, rotation_quaternion, scale)
in pose-bone basis space. The armature object must sit at the world origin.
"""
from math import acos, sqrt
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

ROOT = Path(__file__).resolve().parents[3]
ARCHIVE = ROOT / 'SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.blend'
FPS = 60
FINGERS = ('Thumb', 'Index', 'Middle', 'Ring', 'Little')


def smooth(t):
    t = min(1.0, max(0.0, t))
    return t * t * (3 - 2 * t)


def ramp(f, a, b):
    """0 before a, 1 after b, smoothstep between."""
    if b <= a:
        return 1.0 if f >= b else 0.0
    return smooth((f - a) / (b - a))


def window(f, a, b, c, d):
    return ramp(f, a, b) * (1 - ramp(f, c, d))


def load_actions(names):
    names = list(dict.fromkeys(names))
    with bpy.data.libraries.load(str(ARCHIVE), link=False) as (data, imported):
        missing = set(names) - set(data.actions)
        assert not missing, missing
        imported.actions = list(names)
    out = {}
    for name, a in zip(names, imported.actions):
        a.name = 'SRC ' + name
        out[name] = a
    return out


def is_finger(name):
    return name.startswith(FINGERS)


class Poser:
    def __init__(self, rig):
        self.rig = rig
        self.pb = rig.pose.bones
        rig.animation_data_create()
        for pb in self.pb:
            pb.rotation_mode = 'QUATERNION'
        # parents before children
        order, seen = [], set()

        def visit(bone):
            order.append(bone.name)
            for child in bone.children:
                visit(child)
        for bone in rig.data.bones:
            if bone.parent is None:
                visit(bone)
        self.order = order

    def update(self):
        bpy.context.view_layer.update()

    def capture(self):
        return {n: (self.pb[n].location.copy(), self.pb[n].rotation_quaternion.copy(),
                    self.pb[n].scale.copy()) for n in self.order}

    def apply(self, pose, update=True):
        for n, (loc, rot, scl) in pose.items():
            pb = self.pb[n]
            pb.location, pb.rotation_quaternion, pb.scale = loc, rot, scl
        if update:
            self.update()

    def rest(self):
        for pb in self.pb:
            pb.location = (0, 0, 0)
            pb.rotation_quaternion = (1, 0, 0, 0)
            pb.scale = (1, 1, 1)

    def sample(self, action, frames):
        """Basis poses of an archive action; bones without curves stay at rest."""
        ad = self.rig.animation_data
        out = []
        for f in frames:
            ad.action = action
            ad.action_slot = action.slots[0]
            self.rest()
            whole = int(np.floor(f))
            bpy.context.scene.frame_set(whole, subframe=float(f - whole))
            out.append(self.capture())
        ad.action = None
        return out

    # world (armature-space) helpers -------------------------------------
    def m(self, name):
        return self.pb[name].matrix.copy()

    def head(self, name):
        return self.pb[name].head.copy()

    def set_matrix(self, name, matrix, update=True):
        self.pb[name].matrix = matrix
        if update:
            self.update()

    def rotate_about(self, name, rotation, pivot=None, update=True):
        """Rotate a bone (and its subtree) in armature space about a pivot."""
        pivot = self.head(name) if pivot is None else pivot
        r = rotation.to_matrix().to_4x4()
        self.set_matrix(name, Matrix.Translation(pivot) @ r @ Matrix.Translation(-pivot) @ self.m(name), update)

    def aim_bone(self, name, target_dir, update=True):
        cur = (self.pb[name].tail - self.pb[name].head).normalized()
        self.rotate_about(name, cur.rotation_difference(target_dir.normalized()), update=update)

    def two_bone_ik(self, upper, lower, hand, target, pole_hint=None, keep_hand=True):
        """Move `hand` head to target, bending in the current elbow plane."""
        a, b, c = self.head(upper), self.head(lower), self.head(hand)
        hand_rot = self.m(hand).to_3x3()
        l1, l2 = (b - a).length, (c - b).length
        line = target - a
        dist = min(l1 + l2 - 1e-4, max(abs(l1 - l2) + 1e-3, line.length))
        axis = line.normalized()
        bend = (b - a) - axis * (b - a).dot(axis)
        if pole_hint is not None:
            bend = bend + pole_hint
        if bend.length < 1e-6:
            bend = Vector((0, 0, -1)) - axis * axis.z
        bend.normalize()
        along = (l1 * l1 - l2 * l2 + dist * dist) / (2 * dist)
        elbow = a + axis * along + bend * sqrt(max(0.0, l1 * l1 - along * along))
        self.aim_bone(upper, elbow - a)
        self.aim_bone(lower, (a + axis * dist) - self.head(lower))
        if keep_hand:
            self.set_matrix(hand, Matrix.Translation(self.head(hand)) @ hand_rot.to_4x4())


def blend_pose(a, b, w, bones=None):
    out = dict(a)
    for n in (bones if bones is not None else a):
        la, ra, sa = a[n]
        lb, rb, sb = b[n]
        rb = rb.copy()
        rb.make_compatible(ra)
        out[n] = (la.lerp(lb, w), ra.slerp(rb, w), sa.lerp(sb, w))
    return out


def additive(base, ref, cur, w, bones):
    """base * (ref^-1 * cur)^w for the listed bones."""
    out = dict(base)
    for n in bones:
        delta = ref[n][1].inverted() @ cur[n][1]
        delta = Quaternion().slerp(delta, w)
        out[n] = (base[n][0] + (cur[n][0] - ref[n][0]) * w, base[n][1] @ delta, base[n][2])
    return out


def mirror_quat(q):
    return Quaternion((q.w, q.x, -q.y, -q.z))


def write_action(rig, name, poses, scale_bones=(), loc_bones=None, always_loc=()):
    """Bake per-frame basis poses (60 FPS, frame 1..N) into a new action."""
    old = bpy.data.actions.get(name)
    if old is not None:
        bpy.data.actions.remove(old)
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    slot = action.slots.new('OBJECT', rig.name)
    bag = action.layers.new('Motion').strips.new(type='KEYFRAME').channelbag(slot, ensure=True)
    frames = np.arange(1, len(poses) + 1, dtype=np.float32)
    bones = list(poses[0])
    if loc_bones is None:
        loc_bones = [n for n in bones if any(p[n][0].length > 1e-6 for p in poses)]
    loc_bones = set(loc_bones) | {'Hips'} | set(always_loc) | set(scale_bones)

    def channel(bone, kind, rows):
        path = rig.pose.bones[bone].path_from_id(kind)
        for comp, values in enumerate(zip(*rows)):
            curve = bag.fcurves.new(path, index=comp, group_name=bone)
            curve.keyframe_points.add(len(values))
            keys = np.column_stack((frames, np.array(values, dtype=np.float32)))
            curve.keyframe_points.foreach_set('co', keys.ravel())
            curve.keyframe_points.foreach_set('interpolation', np.full(len(values), 1, dtype=np.int32))
            curve.update()

    for bone in bones:
        quats = []
        for p in poses:
            q = p[bone][1].normalized()
            if quats:
                q.make_compatible(quats[-1])
            quats.append(q)
        channel(bone, 'rotation_quaternion', [tuple(q) for q in quats])
        if bone in loc_bones:
            channel(bone, 'location', [tuple(p[bone][0]) for p in poses])
        if bone in scale_bones:
            channel(bone, 'scale', [tuple(p[bone][2]) for p in poses])
    action.frame_range = (1, len(poses))
    return action


def set_action(rig, action, frame=1):
    rig.animation_data.action = action
    rig.animation_data.action_slot = action.slots[0]
    bpy.context.scene.frame_set(frame)
    bpy.context.view_layer.update()


def strip_travel(poser, poses, bone='Hips'):
    """Remove the straight-line ground travel of the root bone (in-place loop)."""
    poser.apply(poses[0])
    start = poser.head(bone)
    poser.apply(poses[-1])
    end = poser.head(bone)
    drift = end - start
    drift.z = 0
    n = len(poses) - 1
    out = []
    for i, p in enumerate(poses):
        poser.apply(p)
        m = poser.m(bone)
        m.translation -= drift * (i / n)
        poser.set_matrix(bone, m)
        q = dict(p)
        q[bone] = (poser.pb[bone].location.copy(), p[bone][1], p[bone][2])
        out.append(q)
    return out, drift.length / (n / FPS)


def lowest_point(objects, graph=None):
    graph = graph or bpy.context.evaluated_depsgraph_get()
    low = 1e9
    for o in objects:
        ev = o.evaluated_get(graph)
        arr = np.empty(len(ev.data.vertices) * 3, dtype=np.float32)
        ev.data.vertices.foreach_get('co', arr)
        mw = np.array(ev.matrix_world)
        pts = arr.reshape(-1, 3) @ mw[:3, :3].T + mw[:3, 3]
        low = min(low, float(pts[:, 2].min()))
    return low


def angle(a, b):
    return np.degrees(acos(max(-1.0, min(1.0, a.normalized().dot(b.normalized())))))


def segment_distance(p, a, b):
    ab = b - a
    t = max(0.0, min(1.0, (p - a).dot(ab) / max(1e-9, ab.dot(ab))))
    return (p - (a + ab * t)).length, t


def rigid_to_skinned(obj, rig, weight_fn):
    """Convert a bone-parented rigid mesh to an armature-deformed mesh.

    weight_fn(armature_space_point_in_current_pose) -> {bone: weight}; the remainder goes
    to the original parent bone. Vertex positions are moved to rest space.
    """
    assert obj.parent == rig and obj.parent_type == 'BONE', obj.name
    parent = obj.parent_bone
    pose_m = rig.pose.bones[parent].matrix
    # vertices: world -> armature space -> parent bone rest space
    to_rest = rig.data.bones[parent].matrix_local @ pose_m.inverted() @ rig.matrix_world.inverted()
    world = obj.matrix_world.copy()
    obj.data = obj.data.copy()
    mesh = obj.data
    weights = []
    to_arm = rig.matrix_world.inverted()
    for v in mesh.vertices:
        p = world @ v.co
        w = {k: x for k, x in weight_fn(to_arm @ p).items() if x > 1e-3}
        total = sum(w.values())
        if total > 1:
            w = {k: x / total for k, x in w.items()}
            total = 1
        w[parent] = w.get(parent, 0) + 1 - total
        weights.append(w)
        v.co = to_rest @ p
    obj.parent_type = 'OBJECT'
    obj.parent_bone = ''
    obj.parent = rig
    obj.matrix_parent_inverse = Matrix.Identity(4)
    obj.matrix_basis = Matrix.Identity(4)
    groups = {}
    for i, w in enumerate(weights):
        for bone, x in w.items():
            if bone not in groups:
                groups[bone] = obj.vertex_groups.new(name=bone)
            groups[bone].add([i], x, 'REPLACE')
    mod = obj.modifiers.new('Armature', 'ARMATURE')
    mod.object = rig
    return obj


def planted_speed(poser, poses, feet=('Toes_L', 'Toes_R')):
    """Ground speed implied by an in-place loop: horizontal speed of the lower foot."""
    pos = []
    for p in poses:
        poser.apply(p)
        pos.append([poser.head(f) for f in feet])
    speeds = []
    for i in range(1, len(pos)):
        low = min(range(len(feet)), key=lambda k: pos[i][k].z)
        d = pos[i][low] - pos[i - 1][low]
        d.z = 0
        speeds.append(d.length * FPS)
    speeds.sort()
    return float(np.median(speeds))


def to_arm(rig, p):
    """World point -> armature space (the roster rigs sit below the origin)."""
    return rig.matrix_world.inverted() @ p


def _avg_quat(qs, ws):
    ref = qs[len(qs) // 2]
    acc = Quaternion((0, 0, 0, 0))
    for q, w in zip(qs, ws):
        q = q.copy()
        if q.dot(ref) < 0:
            q.negate()
        acc = Quaternion((acc.w + q.w * w, acc.x + q.x * w, acc.y + q.y * w, acc.z + q.z * w))
    return acc.normalized()


def smooth_cycle(poses, passes=1, closed=True):
    """Cyclic [1,4,6,4,1] smoothing of every bone; poses[-1] == poses[0] when closed."""
    kernel = (1, 4, 6, 4, 1)
    total = sum(kernel)
    ring = poses[:-1] if closed else poses
    n = len(ring)
    for _ in range(passes):
        out = []
        for i in range(n):
            idx = [(i + k - 2) % n if closed else min(n - 1, max(0, i + k - 2)) for k in range(5)]
            pose = {}
            for b in ring[i]:
                ws = [k / total for k in kernel]
                loc = sum((ring[j][b][0] * w for j, w in zip(idx, ws)), Vector())
                rot = _avg_quat([ring[j][b][1] for j in idx], ws)
                pose[b] = (loc, rot, ring[i][b][2])
            out.append(pose)
        ring = out
    return ring + [ring[0]] if closed else ring


def ground_clip(poser, poses, objects, mode='constant', sigma=4.0):
    """Shift the root so the mesh rests on z=0: one offset for the clip, or a
    cyclically smoothed per-frame offset (mode='smooth')."""
    lows = []
    for p in poses:
        poser.apply(p)
        lows.append(lowest_point(objects))
    lows = np.array(lows)
    if mode == 'constant':
        offsets = np.full(len(poses), -lows.min())
    else:
        n = len(lows) - 1
        ring = lows[:n]
        r = int(3 * sigma)
        k = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2)
        k /= k.sum()
        sm = np.array([sum(ring[(i + j) % n] * k[j + r] for j in range(-r, r + 1)) for i in range(n)])
        offsets = np.append(-sm, -sm[0])
    out = []
    for p, d in zip(poses, offsets):
        poser.apply(p)
        m = poser.m('Hips')
        m.translation.z += float(d)
        poser.set_matrix('Hips', m)
        q = dict(p)
        q['Hips'] = (poser.pb['Hips'].location.copy(), p['Hips'][1], p['Hips'][2])
        out.append(q)
    return out, float(offsets.min()), float(offsets.max())


def resample(poses, start, end, count):
    """count poses evenly spaced from index start to index end (floats allowed, inclusive)."""
    out = []
    for k in range(count):
        x = start + (end - start) * (k / max(1, count - 1))
        i = int(np.floor(x))
        i = max(0, min(len(poses) - 1, i))
        j = min(len(poses) - 1, i + 1)
        out.append(blend_pose(poses[i], poses[j], float(x - i)))
    return out
