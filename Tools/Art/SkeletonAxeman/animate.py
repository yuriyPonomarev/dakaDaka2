"""Animate the Skeleton Axeman: our key poses, measured on the reference SkeletonAxeman, on the reference montage clock.

Run from the checkout root after build.py:
    blender -b --factory-startup --python-exit-code 9 --python Tools/Art/SkeletonAxeman/animate.py -- [--ref <bones dir>]

<bones dir> (default D:/DarkAndDarker-study/SkeletonAxeman/bones) holds the reference stick tracks that
Tools/DarkerReference/mob_bones.py measured (30 Hz, body frame, centimetres). Nothing of them enters the project: each clip
keeps a few key times (phase marks, then the frame worst reproduced by our interpolation, until every joint is within 3 cm
and the axe within 5 cm, the body_keys.py rule), our rig is posed at those keys from the measured angles and directions,
and the motion between keys is our own monotone cubic. Proportions are ours: the legs and the stance scale by our leg
length (x1.116); the trunk, neck and head turn by the measured angles; the arms take the measured directions and then reach
our axe's own contact points (the right hand holds the leather wrap, the left hand slides on the bare ash, both with the
grip build.py fitted). Root travel (the lunges) is taken out of the clips: SourceArt/Original/SkeletonAxeman/
SkeletonAxeman-travel.json gives the metres the code moves the body (SwingPatternData.enemyTravel), per 60 Hz frame.

Writes SourceArt/Original/SkeletonAxeman/SkeletonAxeman-Animated.blend, the travel json, and under
Logs/acceptance/skeleton-axeman-animation/: clips.json (lengths, keys, marks, checks) and sticks/<reference clip>.json (our
sticks in the reference schema, travel added back, for Tools/DarkerReference/stick_compare.py and motion_qa.py).
"""
import json
import sys
from math import atan2, degrees, radians
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree

ROOT = Path.cwd()
sys.path.insert(0, str(ROOT / 'Tools/Art/SkeletonMotion'))
import motionkit as mk  # noqa: E402

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []


def arg(name, default):
    return argv[argv.index(name) + 1] if name in argv else default


REF = Path(arg('--ref', 'D:/DarkAndDarker-study/SkeletonAxeman/bones'))
OUT = ROOT / 'SourceArt/Original/SkeletonAxeman'
PROOF = ROOT / 'Logs/acceptance/skeleton-axeman-animation'
(PROOF / 'sticks').mkdir(parents=True, exist_ok=True)
FPS = 60
TOL_JOINT, TOL_AXE = 3.0, 5.0      # cm, on the 30 Hz reference frames
MAX_KEYS = 48
# our clip, reference track, kind ('loop', 'once', 'hold' = the last pose is the corpse)
CLIPS = [('Idle', 'SM_SkeletonAxeman_Idle', 'loop'),
         ('Walk', 'SM_SkeletonAxeman_Walk', 'loop'),
         ('Cleave', 'AM_SkeletonAxeman_Attack1_Edited', 'once'),
         ('Sweep', 'AM_SkeletonAxeman_Attack2_Edited', 'once'),
         ('RisingSweep', 'AM_SkeletonAxeman_Attack3_Edited', 'once'),
         ('Hit', 'SM_SkeletonAxeman_Hit', 'once'),
         ('Death', 'AM_SkeletonAxeman_Death_Edited', 'hold')]
ONLY = [c for c in arg('--clips', '').split(',') if c]
GRIP = 0.335
SLIDE = (0.56, 0.98)
REF_LEG = 45.5 + 42.8               # reference thigh + shin (study.md, rest pose)
REF_ANKLE = 6.1                     # reference ankle height with the foot flat (idle, planted feet)
REF_GRIP_R = 22.8                   # reference right palm on the haft, cm from the butt (idle, attacks, hit)
LET_GO = 6.0                        # cm: the reference left palm this far off the haft has let go (death)
FREE_LEFT = 'Death'
DEBUG = '--debug' in argv


def log(*a):
    print('ANIM', *a, flush=True)


bpy.ops.wm.open_mainfile(filepath=str(OUT / 'SkeletonAxeman.blend'), use_scripts=False)
scene = bpy.context.scene
scene.render.fps = FPS
rig = bpy.data.objects['Skeleton_v4']
body = bpy.data.objects['AnatomicalSkeleton']
axe = bpy.data.objects['Great Axe']
build = json.loads((OUT / 'SkeletonAxeman.json').read_text(encoding='utf-8'))
TO_ARM = rig.matrix_world.inverted()
P = mk.Poser(rig)
P.rest()
P.update()
REST = {n: P.m(n) for n in P.order}
NECK_LEN = (REST['Head'].translation - REST['Neck'].translation).length    # our skull's base off the neck's root
LEN = {n: (P.pb[n].tail - P.pb[n].head).length for n in P.order}
K = (LEN['UpperLeg_L'] + LEN['LowerLeg_L']) * 100 / REF_LEG
ANKLE0 = (rig.matrix_world @ P.head('Foot_L')).z - mk.lowest_point([body]) + 0.0   # ankle above the sole, rest pose
GRIPS = {side: {nm: Quaternion(q) for nm, q in build['finger_grip'][side].items()} for side in ('R', 'L')}
REL = {side: build['finger_grip'][side + '_relation'] for side in ('R', 'L')}
log('leg scale %.4f, ankle over sole %.4f m' % (K, ANKLE0))

# axe local points (the reference weapon points, measured the same way as mob_bones.py)
AX = [v.co.copy() for v in axe.data.vertices]
DEPTH = max(v.x for v in AX)
OUTER = [v for v in AX if v.x > DEPTH * .5]
AXE_PTS = {'butt': Vector((0, 0, min(v.z for v in AX))), 'top': Vector((0, 0, max(v.z for v in AX))),
           'grip': Vector((0, 0, GRIP + (35.41 - REF_GRIP_R) / 100)), 'edge': max(AX, key=lambda v: v.x).copy(),
           'edge_top': max(OUTER, key=lambda v: v.z).copy(), 'edge_low': min(OUTER, key=lambda v: v.z).copy()}
AXE_REST = rig.matrix_world.inverted() @ axe.matrix_world      # axe local -> armature space with the hand at rest


# ---------------------------------------------------------------- frames and conversions
def B(v):
    """Reference body frame (x right, y up, z ahead, cm) -> our world frame (right -X, up +Z, ahead -Y, metres)."""
    return Vector((-v[0], -v[2], v[1])) * .01


def R_of(v):
    """Our world (metres) -> reference body frame (cm)."""
    return [round(-v.x * 100, 2), round(v.z * 100, 2), round(-v.y * 100, 2)]


def unit(v):
    return v.normalized() if v.length > 1e-9 else v


def triad(a, b):
    a = unit(a)
    b = unit(b - a * a.dot(b))
    return Matrix((a, b, a.cross(b))).transposed()


def turn_between(a0, b0, a1, b1):
    """Rotation (3x3) taking the pair (a0, b0) to (a1, b1), each made square."""
    return triad(a1, b1) @ triad(a0, b0).transposed()


F0, U0 = Vector((0, -1, 0)), Vector((0, 0, 1))


def delta(axes):
    return turn_between(F0, U0, B(axes['fwd']), B(axes['up']))


def hip_mid():
    return (P.head('UpperLeg_L') + P.head('UpperLeg_R')) * .5


def hand_frame(side):
    h = P.head('Hand_' + side)
    f = P.head('Middle1_' + side) - h
    length = f.length
    f.normalize()
    a = P.head('Index1_' + side) - P.head('Little1_' + side)
    a = unit(a - f * f.dot(a))
    n = f.cross(a) if side == 'R' else a.cross(f)
    return h, Matrix((f, a, n)).transposed(), length


REST_HAND = {s: hand_frame(s)[1] for s in ('R', 'L')}


def set_hand_frame(side, frame3):
    """Turn Hand_<side> so its F/A/N frame becomes frame3 (columns), keeping the wrist."""
    cur = hand_frame(side)[1]
    m = P.m('Hand_' + side)
    rot = (frame3 @ cur.transposed() @ m.to_3x3()).to_4x4()
    rot.translation = m.translation
    P.set_matrix('Hand_' + side, rot)


def grip_frame(side, haft, edge_dir):
    """The hand frame (columns F, A, N, world) that holds a haft along `haft` with our grip, the blade at `edge_dir`."""
    r = REL[side]
    hf = Vector(r['haft_hf'])
    ef = Vector(r['edge_hf'])
    return turn_between(hf, ef, haft, edge_dir)


def fist_offset(side, frame3, length):
    return frame3 @ (Vector(REL[side]['centre_hf']))


def axe_frame():
    """Current axe pose in armature space: origin (butt), haft (+Z local), edge (+X local)."""
    m = P.m('Axe') @ rig.data.bones['Axe'].matrix_local.inverted() @ AXE_REST
    return m


def axe_point(local):
    return axe_frame() @ local


# ---------------------------------------------------------------- reference tracks
class Track:
    def __init__(self, name):
        d = json.loads((REF / (name + '.json')).read_text(encoding='utf-8'))
        self.d = d
        self.ix = {j: i for i, j in enumerate(d['joints'])}
        self.fr = d['frames']
        self.t = np.array([f['t'] for f in self.fr])
        self.root0 = np.array(self.fr[0]['root'])
        self.length = float(d['length'])
        h, nk = self.ix['head'], self.ix['neck_01']
        self.head_rest = float(np.linalg.norm(np.array(self.fr[0]['p'][h]) - np.array(self.fr[0]['p'][nk])))

    def travel(self, i):
        r = np.array(self.fr[i]['root']) - self.root0
        return np.array([r[0], 0.0, r[2]])

    def p(self, i, joint, world=False):
        v = np.array(self.fr[i]['p'][self.ix[joint]])
        return v if world else v - self.travel(i)

    def w(self, i, key, world=False):
        v = np.array(self.fr[i]['weapon'][key])
        return v if world else v - self.travel(i)

    def h(self, i, key):
        return np.array(self.fr[i]['hands'][key]) - self.travel(i)

    def features(self, i):
        """Points the keys must reproduce (cm): joints and axe in place, feet also with the travel kept (plants)."""
        pts = [self.p(i, j) for j in self.d['joints']]
        tol = [TOL_JOINT] * len(pts)
        for key in ('butt', 'top', 'edge'):
            pts.append(self.w(i, key))
            tol.append(TOL_AXE)
        for j in ('foot_l', 'foot_r', 'ball_l', 'ball_r'):
            pts.append(self.p(i, j, world=True))
            tol.append(TOL_JOINT * .5)
        return np.array(pts), np.array(tol)

    def marks(self):
        out = []
        for m in self.d.get('marks') or []:
            out.append({'t': round(m['t'], 4), 'name': m['name'], **({'dur': round(m['dur'], 4)} if m.get('dur') else {})})
        return out


def ref_hand(tr, i, side):
    """Reference hand frame (F, A, N) mapped to our world frame, and the palm-to-haft measures."""
    s = side.lower()
    h = tr.p(i, 'hand_' + s)
    mid = tr.h(i, 'middle_01_' + s)
    f = unit(B(mid - h))
    a = B(tr.h(i, 'index_01_' + s) - tr.h(i, 'pinky_01_' + s))
    a = unit(a - f * f.dot(a))
    # the reference's back-of-hand normal (Unity cross, left-handed) is F x A (right) / A x F (left) in our frame
    n = f.cross(a) if side == 'R' else a.cross(f)
    return Matrix((f, a, n)).transposed()


def ref_axe(tr, i):
    butt, top, edge, grip = (tr.w(i, k) for k in ('butt', 'top', 'edge', 'grip'))
    hd = unit(B(top - butt))
    e = B(edge - grip)
    e = unit(e - hd * hd.dot(e))
    return hd, e


def ref_slide(tr, i, side):
    """Where a palm holds the reference haft: cm from the butt along the haft, and the palm's distance off the axis."""
    s = side.lower()
    butt, top = tr.w(i, 'butt'), tr.w(i, 'top')
    hd = (top - butt) / np.linalg.norm(top - butt)
    palm = tr.p(i, 'hand_' + s) + .5 * (tr.h(i, 'middle_01_' + s) - tr.p(i, 'hand_' + s))
    along = float((palm - butt) @ hd)
    off = float(np.linalg.norm(palm - (butt + hd * along)))
    return along, off


def ref_roll(tr, i, hd, e):
    """Turn of the left hand about the haft against our right-hand grip (radians)."""
    frame = ref_hand(tr, i, 'L')
    ef = Vector(REL['R']['edge_hf'])
    u = frame @ ef
    a = unit(e - hd * hd.dot(e))
    b = unit(u - hd * hd.dot(u))
    return atan2(a.cross(b).dot(hd), a.dot(b))


# ---------------------------------------------------------------- interpolation (monotone cubic, shared with key choice)
def slopes(ts, vals, loop):
    n = len(ts)
    d = [(vals[i + 1] - vals[i]) / (ts[i + 1] - ts[i]) for i in range(n - 1)]
    m = []
    for i in range(n):
        if 0 < i < n - 1:
            a, b = d[i - 1], d[i]
        elif loop:
            a, b = d[-1], d[0]
        else:
            m.append(d[0] * 0)          # clips start and end at rest: flat ends
            continue
        same = (a * b) > 0
        with np.errstate(divide='ignore', invalid='ignore'):
            h = np.where(same, 2 * a * b / (a + b), 0.0)
        m.append(np.nan_to_num(h))
    return m


def cubic(ts, vals, t, loop=False, m=None):
    ts = np.asarray(ts)
    vals = [np.asarray(v, float) for v in vals]
    if m is None:
        m = slopes(ts, vals, loop)
    if t <= ts[0]:
        return vals[0]
    if t >= ts[-1]:
        return vals[-1]
    i = int(np.searchsorted(ts, t, side='right') - 1)
    h = ts[i + 1] - ts[i]
    s = (t - ts[i]) / h
    h00, h10, h01, h11 = 2 * s ** 3 - 3 * s ** 2 + 1, s ** 3 - 2 * s ** 2 + s, -2 * s ** 3 + 3 * s ** 2, s ** 3 - s ** 2
    return h00 * vals[i] + h10 * h * m[i] + h01 * vals[i + 1] + h11 * h * m[i + 1]


def choose_keys(tr, loop, must, cap=MAX_KEYS):
    feats = [tr.features(i) for i in range(len(tr.fr))]
    pts = np.array([f[0] for f in feats])
    tol = feats[0][1][:, None]
    n = len(tr.fr)
    keys = sorted(set([0, n - 1] + [int(round(x)) for x in must if 0 <= x <= n - 1]))
    while True:
        ts = tr.t[keys]
        vals = [pts[k] for k in keys]
        m = slopes(ts, vals, loop)
        worst, at = 0.0, None
        for i in range(n):
            if i in keys:
                continue
            err = np.linalg.norm(cubic(ts, vals, tr.t[i], loop, m) - pts[i], axis=1)[:, None] / tol
            e = float(err.max())
            if e > worst:
                worst, at = e, i
        if worst <= 1.0 or at is None or len(keys) >= cap:
            return keys, worst
        keys = sorted(keys + [at])


# ---------------------------------------------------------------- the pose at one key
def aim(name, target_dir):
    P.aim_bone(name, target_dir)


def turn_world(name, rot3):
    m = (rot3 @ REST[name].to_3x3()).to_4x4()
    m.translation = P.head(name)
    P.set_matrix(name, m)


def pole(tr, i, upper, mid, low):
    """Bend direction of a limb in our frame from the reference joints (elbow/knee off the root-to-end line)."""
    a, b, c = (B(tr.p(i, j)) for j in (upper, mid, low))
    axis = unit(c - a)
    v = (b - a) - axis * (b - a).dot(axis)
    return unit(v)


def ik(upper, lower, end, target, bend):
    """Two-bone reach with the bend (knee/elbow) towards `bend`; the end bone keeps its world turn."""
    P.two_bone_ik(upper, lower, end, target, pole_hint=bend * 0.5 if bend.length > 0 else None)
    a = P.head(upper)
    return (P.head(end) - target).length, (target - a).length - (LEN[upper] + LEN[lower])


def world_to_arm(p):
    return TO_ARM @ p


def stance(tr, i, joint):
    """Our world point for a reference leg joint (hip, ankle): scaled stance, the ankle height measured from the sole."""
    v = tr.p(i, joint)
    return Vector((-v[0] * K * .01, -v[2] * K * .01, ANKLE0 + (v[1] - REF_ANKLE) * K * .01))


def left_target(hd_w, e_w, roll, slide_m, origin):
    """Left wrist target and hand frame (armature space) for a palm at slide_m metres from the butt."""
    u = Quaternion(hd_w, roll) @ e_w
    frame3 = grip_frame('L', hd_w, u)
    centre = origin + hd_w * slide_m
    wrist = centre - frame3 @ Vector(REL['L']['centre_hf'])
    return wrist, frame3


def place_left(hd, e, roll, slide, origin):
    """Reach the left hand to the haft, sliding it along the bare ash if the arm is short; returns the slide used and the gap."""
    shoulder = P.head('UpperArm_L')
    reach = (LEN['UpperArm_L'] + LEN['LowerArm_L']) * .995
    best = None
    for s in [slide] + list(np.linspace(SLIDE[0], SLIDE[1], 22)):
        wrist, frame3 = left_target(hd, e, roll, s, origin)
        d = (wrist - shoulder).length
        score = (max(0.0, d - reach), abs(s - slide))
        if best is None or score < best[0]:
            best = (score, s, wrist, frame3)
        if s == slide and d <= reach:
            break
    _, s, wrist, frame3 = best
    return s, wrist, frame3


# ---------------------------------------------------------------- axe clearance: out of the trunk and legs, above the floor
# Our axe is longer and our arms shorter than the reference's, so the measured directions can sink the blade into the
# floor or pass the haft through a thigh. The right hand then carries the axe the least way out (a shift square to the
# haft, or a turn about the fist that lifts the lowest point); the left hand re-reaches afterwards. The arms are left out of
# the body test: the hands hold the haft and the forearms lie along it.
GROUND_BITE = 0.005                 # m: an axe point lower than this under the floor is in it
ARM_BONES = {n for n in P.order if n.startswith(('Shoulder_', 'UpperArm_', 'LowerArm_', 'Hand_')) or mk.is_finger(n)}


def _dominant(obj):
    names = {g.index: g.name for g in obj.vertex_groups}
    out = []
    for v in obj.data.vertices:
        best = max(v.groups, key=lambda g: g.weight, default=None)
        out.append(names.get(best.group, '') if best else '')
    return out


BODY_BONE = _dominant(body)
body.data.calc_loop_triangles()
_tris = np.array([t.vertices[:] for t in body.data.loop_triangles], dtype=np.int64)
_keep = np.array([not any(BODY_BONE[v] in ARM_BONES for v in tri) for tri in _tris])
BODY_TRIS = _tris[_keep]
TRI_BONE = []
for tri in BODY_TRIS:
    names = [BODY_BONE[v] for v in tri]
    TRI_BONE.append(max(set(names), key=names.count))
BODY_TRIS_L = BODY_TRIS.tolist()
SKULL_TRIS = [t for t, b in zip(BODY_TRIS_L, TRI_BONE) if b in ('Head', 'Jaw')]
BODY_TO_ARM = np.array(TO_ARM @ body.matrix_world)
P.rest()
P.update()
_rest_co = np.array([v.co[:] for v in body.data.vertices]) @ BODY_TO_ARM[:3, :3].T + BODY_TO_ARM[:3, 3]
_vg = {g.index: g.name for g in body.vertex_groups}
_wts = [[(_vg[g.group], g.weight) for g in v.groups if g.weight > 0 and _vg.get(g.group) in P.pb] for v in body.data.vertices]
REST_INV = {n: np.array(REST[n].inverted()) for n in P.order}


class SkinSet:
    """Body vertices deformed by their own weights (the Armature modifier's linear blend), for cheap floor tests."""
    def __init__(self, idx):
        idx = [i for i in idx if _wts[i]]
        self.bones = sorted({b for i in idx for b, _ in _wts[i]})
        col = {b: k for k, b in enumerate(self.bones)}
        W = np.zeros((len(idx), len(self.bones)))
        for r, i in enumerate(idx):
            for b, w in _wts[i]:
                W[r, col[b]] += w
        self.W = W / W.sum(axis=1, keepdims=True)
        self.p = _rest_co[idx]

    def points(self):
        out = np.zeros_like(self.p)
        for k, b in enumerate(self.bones):
            T = np.array(P.m(b)) @ REST_INV[b]
            out += self.W[:, k:k + 1] * (self.p @ T[:3, :3].T + T[:3, 3])
        return out


SKIN = {_b: SkinSet([i for i, x in enumerate(BODY_BONE) if x == _b]) for _b in set(BODY_BONE) if _b in P.pb}
HAND_BONES = {s: ['Hand_' + s] + [n for n in P.order if mk.is_finger(n) and n.endswith('_' + s)] for s in 'LR'}
TRUNK_BONES = [b for b in SKIN if b not in ARM_BONES]
axe.data.calc_loop_triangles()
AXE_TRIS = [t.vertices[:] for t in axe.data.loop_triangles]
AXN = np.array([v.co[:] for v in axe.data.vertices])
AXE_Z = (float(AXN[:, 2].min()), float(AXN[:, 2].max()))
WORLD = np.array(rig.matrix_world)
UP_ARM = (TO_ARM.to_3x3() @ Vector((0, 0, 1))).normalized()


def body_points():
    """The posed body's vertices in armature space (the evaluated mesh, our own deformation)."""
    dg = bpy.context.evaluated_depsgraph_get()
    ev = body.evaluated_get(dg)
    me = ev.to_mesh()
    co = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get('co', co)
    ev.to_mesh_clear()
    co = co.reshape(-1, 3)
    return co @ BODY_TO_ARM[:3, :3].T + BODY_TO_ARM[:3, 3]


def body_tree(pts):
    return BVHTree.FromPolygons(pts.tolist(), BODY_TRIS_L, all_triangles=True)


def axe_pts(M):
    m = np.array(M)
    return AXN @ m[:3, :3].T + m[:3, 3]


def axe_tree(pts):
    return BVHTree.FromPolygons(pts.tolist(), AXE_TRIS, all_triangles=True)


def lowest_world(pts):
    z = pts @ WORLD[2, :3] + WORLD[2, 3]
    i = int(np.argmin(z))
    return float(z[i]), i


def move_right(D):
    """Carry the right hand, and the axe it holds, by the rigid move D (armature space); the arm reaches by IK."""
    _, frame3, _ = hand_frame('R')
    wrist = D @ P.head('Hand_R')
    a, b = P.head('UpperArm_R'), P.head('LowerArm_R')
    line = unit(wrist - a)
    bend = unit((b - a) - line * line.dot(b - a))
    ik('UpperArm_R', 'LowerArm_R', 'Hand_R', wrist, bend)
    set_hand_frame('R', D.to_3x3() @ frame3)


def _closest_on_segment(p, a, b):
    ab = b - a
    s = 0.0 if ab.length_squared < 1e-12 else max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
    return a + ab * s


def _blocked(bt, M, d, t):
    """The axe shifted by d*t, then turned off the floor as finish() turns it, still in the body?"""
    return _blocked_by(bt, M, d * t)


def _blocked_by(bt, M, v):
    Mt = Matrix.Translation(v) @ M
    if lowest_world(axe_pts(Mt))[0] < 0.0:
        Mt = ground_turn(Mt)[0] @ Mt
    return bool(bt.overlap(axe_tree(axe_pts(Mt))))


def _clear_distance(bt, M, d):
    """Least shift along d that takes the axe out of the body, the floor turn included (m, with 4 mm to spare), or
    None past 24 cm."""
    lo, hi = 0.0, None
    for t in (0.005, 0.01, 0.02, 0.04, 0.07, 0.11, 0.16, 0.24):
        if _blocked(bt, M, d, t):
            lo = t
        else:
            hi = t
            break
    if hi is None:
        return None
    for _ in range(5):
        mid = (lo + hi) * .5
        if _blocked(bt, M, d, mid):
            lo = mid
        else:
            hi = mid
    return hi + 0.004 if not _blocked(bt, M, d, hi + 0.004) else hi


def push_candidates(pts_b, M, pairs, ring=0):
    """Shift directions square to the haft: off the bone line of the part the axe is in, off its contact, across both
    ways and up, plus `ring` directions evenly round the haft."""
    pa = axe_pts(M)
    bones = [TRI_BONE[i] for i, _ in pairs]
    bone = max(set(bones), key=bones.count)
    h, tl = P.head(bone), P.pb[bone].tail.copy()
    hd = unit(M.to_3x3() @ Vector((0, 0, 1)))
    ca = Vector(np.mean([pa[list(AXE_TRIS[j])].mean(axis=0) for _, j in pairs], axis=0))
    cb = Vector(np.mean([pts_b[BODY_TRIS[i]].mean(axis=0) for i, _ in pairs], axis=0))
    on_bone = _closest_on_segment(ca, h, tl)
    across = unit(hd.cross(tl - h))
    ex = unit(M.to_3x3() @ Vector((1, 0, 0)))
    ey = hd.cross(ex)
    ring_dirs = [ex * np.cos(a) + ey * np.sin(a) for a in np.linspace(0, 2 * np.pi, ring, endpoint=False)] if ring else []
    cands = []
    for d in [ca - on_bone, ca - cb, across, -across, UP_ARM] + ring_dirs:
        d = d - hd * hd.dot(d)
        if d.length > 1e-6:
            cands.append(d.normalized())
    return cands, bone


AHEAD_MAX = 0.12      # m: a shift ahead of the body is kept up to this before any shorter way round


def body_ahead():
    """The pelvis's forward direction in armature space."""
    return (P.m('Hips').to_3x3() @ REST['Hips'].to_3x3().inverted() @ F0).normalized()


def body_down():
    return (rig.matrix_world @ hip_mid()).z < BODY_DOWN


SMOOTH_ROUNDS = 4     # passes that smooth the per-frame pushes
JUMP_MAX_DEG = 12.0   # degrees of elbow swing or wrist turn change between neighbouring frames left alone
JUMP_MAX_M = 0.04     # m: largest push change between neighbouring frames left alone
PREFER_TURN = 0.20    # m of shift a half turn away from the neighbouring frame's way costs
PREFER_SLACK = 0.06   # m: a shift along the neighbouring frame's way is kept while it is at most this much longer


def push_out(bt, pts_b, M, pairs, prefer=None):
    """push_out_least, but a shift along `prefer` (the way the neighbouring frame went) when that is at most PREFER_SLACK
    longer than the least: neighbouring frames then go round the body on the same side instead of flipping."""
    d, t, bone = push_out_least(bt, pts_b, M, pairs)
    if prefer is None or prefer.length < 0.005:
        return d, t, bone
    hd = unit(M.to_3x3() @ Vector((0, 0, 1)))
    p = prefer - hd * hd.dot(prefer)
    if body_down():
        p.z = 0.0
    if p.length < 1e-4:
        return d, t, bone
    p.normalize()
    tp = _clear_distance(bt, M, p)
    if tp is not None and (d is None or tp <= t + PREFER_SLACK):
        return p, tp, bone
    # else the way round that costs least, counting a turn away from the neighbour's way as PREFER_TURN of length:
    # neighbouring frames then keep to one side of the body instead of flipping round it
    best = None
    for a in np.linspace(0, 2 * np.pi, 24, endpoint=False):
        q = Matrix.Rotation(a, 3, hd) @ p
        if body_down():
            q.z = 0.0
            if q.length < 1e-4:
                continue
            q.normalize()
        tq = _clear_distance(bt, M, q)
        if tq is None:
            continue
        cost = tq + PREFER_TURN * (1.0 - q.dot(p))
        if best is None or cost < best[2]:
            best = (q, tq, cost)
    if best is not None and (d is None or best[2] <= t + PREFER_TURN * (1.0 - d.dot(p))):
        return best[0], best[1], bone
    return d, t, bone


def push_out_least(bt, pts_b, M, pairs):
    """Direction and length of the shift, square to the haft, that clears the body: ahead of the body (in front of the
    thighs and the pelvis, the way a wielder carries a haft past the legs and the way the reference haft passes them)
    while that takes at most AHEAD_MAX, else the least shift round any side. A body that is down (the corpse) keeps its
    axe on the floor: the least level shift away from it."""
    cands, bone = push_candidates(pts_b, M, pairs, ring=12)
    if body_down():
        best = None
        for a in np.linspace(0, 2 * np.pi, 24, endpoint=False):
            d = Vector((np.cos(a), np.sin(a), 0.0))
            t = _clear_distance(bt, M, d)
            if t is not None and (best is None or t < best[1]):
                best = (d, t)
        if best:
            return best[0], best[1], bone
    hd = unit(M.to_3x3() @ Vector((0, 0, 1)))
    ahead = body_ahead()
    ahead = ahead - hd * hd.dot(ahead)
    if ahead.length > .3:
        ahead.normalize()
        t = _clear_distance(bt, M, ahead)
        if t is not None and t <= AHEAD_MAX:
            return ahead, t, bone
    best = None
    for d in cands:
        t = _clear_distance(bt, M, d)
        if t is not None and (best is None or t < best[1]):
            best = (d, t)
    return (best[0], best[1], bone) if best else (None, 0.0, bone)


def ease(k):
    """Weight of a push k frames away from its frame (eased to nothing over EASE frames)."""
    return mk.smooth(1.0 - abs(k) / (EASE + 1))


REACH_FULL = 0.98     # right arm stretched past this share of its length: a push is a turn of the wrist instead
TURN_MAX = 35.0       # degrees the wrist may turn the axe off the body


def reach_r():
    return (P.head('Hand_R') - P.head('UpperArm_R')).length / (LEN['UpperArm_R'] + LEN['LowerArm_R'])


def turn_out(bt, pts_b, M, pairs):
    """Least turn of the axe about the right wrist that clears the body (the arm stays where it is), as a rotation
    vector (axis times radians, armature space), or None past TURN_MAX."""
    w = P.head('Hand_R')
    pa = axe_pts(M)
    ca = Vector(np.mean([pa[list(AXE_TRIS[j])].mean(axis=0) for _, j in pairs], axis=0))
    r = ca - w
    cands, _ = push_candidates(pts_b, M, pairs, ring=12)
    best = None
    for d in cands:
        axis = r.cross(d)
        if axis.length < 1e-6:
            continue
        axis.normalize()

        def blocked(deg):
            D = Matrix.Translation(w) @ Matrix.Rotation(radians(deg), 4, axis) @ Matrix.Translation(-w)
            Mt = D @ M
            if lowest_world(axe_pts(Mt))[0] < 0.0:
                return True
            return bool(bt.overlap(axe_tree(axe_pts(Mt))))
        hi = None
        for deg in range(1, int(TURN_MAX) + 1):
            if best is not None and deg >= best[1]:
                break
            if not blocked(deg):
                hi = deg
                break
        if hi is None:
            continue
        lo = hi - 1.0
        for _ in range(5):
            mid = (lo + hi) * .5
            if blocked(mid):
                lo = mid
            else:
                hi = mid
        deg = hi + 0.5 if not blocked(hi + 0.5) else hi
        if best is None or deg < best[1]:
            best = (axis, deg)
    return None if best is None else best[0] * radians(best[1])


LYING = 0.35          # |haft . up| below this: the haft lies near level, and the axe rolls flat onto the floor
BODY_DOWN = 0.40      # m: hips lower than this, the body is down (the corpse) and a level axe lies on the floor
PITCH_MAX = 45.0      # degrees of turn about the fist before the rest is a lift


def _least_turn(M, pivot, axis, max_deg):
    """Least turn about `axis` through `pivot` (to 0.01 degree) that brings the axe's lowest point onto the floor."""
    def turn(a):
        return Matrix.Translation(pivot) @ Matrix.Rotation(radians(a), 4, axis) @ Matrix.Translation(-pivot)
    for k in range(1, int(max_deg * 2) + 1):
        deg = k * .5
        if lowest_world(axe_pts(turn(deg) @ M))[0] >= 0.0:
            lo, hi = deg - .5, deg
            for _ in range(6):
                mid = (lo + hi) * .5
                if lowest_world(axe_pts(turn(mid) @ M))[0] >= 0.0:
                    hi = mid
                else:
                    lo = mid
            return hi, turn(hi)
    return None, turn(max_deg)


def ground_turn(M):
    """The least move that lifts the axe's lowest point onto the floor: with the haft near level (a dropped axe, the
    corpse) a roll about the haft through the fist, so the blade lies flat; otherwise a turn about the fist that raises
    the lowest point (the chop stops on the floor), up to PITCH_MAX, and a lift for the rest.
    Returns (move, degrees, lift metres, 'roll' | 'pitch')."""
    pivot = M @ Vector((0, 0, GRIP))
    hd = unit(M.to_3x3() @ Vector((0, 0, 1)))
    if body_down() and abs(hd.dot(UP_ARM)) < LYING:
        rolls = [r for r in (_least_turn(M, pivot, hd, 90.0), _least_turn(M, pivot, -hd, 90.0)) if r[0] is not None]
        if rolls:
            deg, D = min(rolls, key=lambda r: r[0])
            return D, deg, 0.0, 'roll'
        # the head's socket is thicker than the haft: the roll that lifts it most, and a short lift for the rest
        best = None
        for k in range(0, 91):
            for sgn in (1, -1):
                D = Matrix.Translation(pivot) @ Matrix.Rotation(radians(2 * k * sgn), 4, hd) @ Matrix.Translation(-pivot)
                low = lowest_world(axe_pts(D @ M))[0]
                if best is None or low > best[0] + 1e-4:
                    best = (low, 2 * k, D)
        low, deg, D = best
        return Matrix.Translation(UP_ARM * -low) @ D, deg, -low, 'roll'
    pts = axe_pts(M)
    _, i = lowest_world(pts)
    axis = (Vector(pts[i]) - pivot).cross(UP_ARM)
    D, deg = Matrix.Identity(4), 0.0
    if axis.length > 1e-6:
        deg, D = _least_turn(M, pivot, axis.normalized(), PITCH_MAX)
        if deg is not None:
            return D, deg, 0.0, 'pitch'
        deg = PITCH_MAX
    low = lowest_world(axe_pts(D @ M))[0]
    return Matrix.Translation(UP_ARM * -low) @ D, deg, -low, 'pitch'


def settle_axe(bt):
    """A corpse's axe rests: it sinks onto the floor, or onto the body where the body is in the way, with the fist
    kept above the floor. Returns the drop (m)."""
    M = axe_frame()
    room = min(lowest_world(axe_pts(M))[0], bones_low(HAND_BONES['R']))
    if room <= 0.002:
        return 0.0
    lo, hi = 0.0, room
    if bt.overlap(axe_tree(axe_pts(Matrix.Translation(UP_ARM * -hi) @ M))):
        for _ in range(8):
            mid = (lo + hi) * .5
            if bt.overlap(axe_tree(axe_pts(Matrix.Translation(UP_ARM * -mid) @ M))):
                hi = mid
            else:
                lo = mid
        hi = lo
    if hi > 0.002:
        move_right(Matrix.Translation(UP_ARM * -hi))
    return hi


def clear_axe(info):
    """Carry the axe out of the trunk and legs and onto the floor; record what it took in the key info."""
    pts_b = body_points()
    bt = body_tree(pts_b)
    push, pitch, roll, lift, parts = 0.0, 0.0, 0.0, 0.0, []
    low = bones_low(HAND_BONES['R'])
    if low < 0.0:         # the fist on the axe is above the floor before the axe is laid on it
        move_right(Matrix.Translation(UP_ARM * -low))
        info['hand_r_lift_cm'] = round(-low * 100, 1)
    for _ in range(4):
        M = axe_frame()
        pairs = bt.overlap(axe_tree(axe_pts(M)))
        if pairs:
            d, t, bone = push_out(bt, pts_b, M, pairs)
            parts.append(bone)
            if d is not None:
                move_right(Matrix.Translation(d * t))
                push += t
        M = axe_frame()
        if lowest_world(axe_pts(M))[0] < 0.0:
            D, deg, up, kind = ground_turn(M)
            move_right(D)
            if kind == 'roll':
                roll += deg
            else:
                pitch += deg
            lift += up
        M = axe_frame()
        pa = axe_pts(M)
        if not bt.overlap(axe_tree(pa)) and lowest_world(pa)[0] >= -1e-4:
            break
    if body_down():
        settle = settle_axe(bt)
        if settle:
            info['axe_settle_cm'] = round(settle * 100, 1)
    pa = axe_pts(axe_frame())
    if push or pitch or roll or lift:
        info['axe_clear'] = {'push_cm': round(push * 100, 1), 'pitch_deg': round(pitch, 2), 'roll_deg': round(roll, 2),
                             'lift_cm': round(lift * 100, 1),
                             'parts': sorted(set(parts))}
    info['axe_body_pairs'] = len(bt.overlap(axe_tree(pa)))
    info['axe_lowest_cm'] = round(lowest_world(pa)[0] * 100, 2)


def axe_contacts():
    """The current pose's axe against the body (triangle pairs, arms left out) and the floor (lowest point, m)."""
    pts_b = body_points()
    pa = axe_pts(axe_frame())
    pairs = body_tree(pts_b).overlap(axe_tree(pa))
    low_b, i_b = lowest_world(pts_b)
    return len(pairs), lowest_world(pa)[0], sorted(set(TRI_BONE[i] for i, _ in pairs)), low_b, BODY_BONE[i_b]


TRUNK_BY_POINTS = {'Death'}   # the reference corpse folds its spine and its skull comes off: the trunk follows the joints
SKULL_OFF_CM = 1.0     # the reference skull this much further from the neck than at rest has come off
SKULL_REST = 0.08      # m: a loose skull this close above the floor, with the body down, lies on it


def skull_off():
    return P.pb['Head'].location.length > 0.005


def trunk_by_points(tr, i, r_head):
    """The spine and the neck along the reference joints (the corpse's spine folds where the chest's own turn would
    swing it back), and the skull, once the reference's has come off the neck, at the reference's place: our neck
    length plus the reference's separation scaled to our body, turned by the measured head angles."""
    aim('Spine', B(tr.p(i, 'spine_02') - tr.p(i, 'spine_01')))
    aim('Chest', B(tr.p(i, 'neck_01') - tr.p(i, 'spine_02')))
    v = tr.p(i, 'head') - tr.p(i, 'neck_01')
    sep = float(np.linalg.norm(v)) - tr.head_rest
    if sep < SKULL_OFF_CM:
        aim('Neck', B(v))
        turn_world('Head', r_head)
        return
    aim('Neck', P.pb['Chest'].tail - P.pb['Chest'].head)      # the bare neck goes on along the chest
    turn_world('Head', r_head)
    m = P.m('Head')
    m.translation = P.head('Neck') + unit(B(v)) * (NECK_LEN + sep * K * .01)
    P.set_matrix('Head', m)
    P.update()
    low = bones_low(['Head', 'Jaw'])
    if low < 0.0 or (body_down() and low < SKULL_REST):
        m = P.m('Head')
        m.translation += UP_ARM * -low
        P.set_matrix('Head', m)
        P.update()


def solve_key(tr, i, clip):
    P.rest()
    P.update()
    ax = tr.fr[i]['axes']
    # stance: the hips over the scaled pelvis, turned by the measured pelvis angle
    turn_world('Hips', delta(ax['pelvis']))
    target = stance(tr, i, 'pelvis')
    target_arm = world_to_arm(target)
    m = P.m('Hips')
    m.translation += target_arm - hip_mid()
    P.set_matrix('Hips', m)
    # trunk, neck and head by the measured angles (the lumbar and the neck split the turn between their neighbours)
    r_pel, r_chest, r_head = delta(ax['pelvis']), delta(ax['spine_03']), delta(ax['head'])
    q_pel, q_chest, q_head = (r.to_quaternion() for r in (r_pel, r_chest, r_head))
    turn_world('Spine', q_pel.slerp(q_chest, .5).to_matrix())
    turn_world('Chest', r_chest)
    turn_world('Neck', q_chest.slerp(q_head, .5).to_matrix())
    turn_world('Head', r_head)
    if clip in TRUNK_BY_POINTS:
        trunk_by_points(tr, i, r_head)
    # shoulders and arms along the measured directions
    for s in 'LR':
        u = s.lower()
        aim('Shoulder_' + s, B(tr.p(i, 'upperarm_' + u) - tr.p(i, 'clavicle_' + u)))
        aim('UpperArm_' + s, B(tr.p(i, 'lowerarm_' + u) - tr.p(i, 'upperarm_' + u)))
        aim('LowerArm_' + s, B(tr.p(i, 'hand_' + u) - tr.p(i, 'lowerarm_' + u)))
    # legs: the ankles on the scaled stance, knees bent the measured way, feet turned by the measured angle
    gaps = {}
    for s in 'LR':
        u = s.lower()
        aim('UpperLeg_' + s, B(tr.p(i, 'calf_' + u) - tr.p(i, 'thigh_' + u)))
        aim('LowerLeg_' + s, B(tr.p(i, 'foot_' + u) - tr.p(i, 'calf_' + u)))
        turn_world('Foot_' + s, delta(ax['foot_' + u]))
        gaps['foot_' + u], _ = ik('UpperLeg_' + s, 'LowerLeg_' + s, 'Foot_' + s, world_to_arm(stance(tr, i, 'foot_' + u)),
                                  pole(tr, i, 'thigh_' + u, 'calf_' + u, 'foot_' + u))
    # the axe: the right hand holds it at our wrap with the measured haft and blade directions (in every clip, the death
    # too: the reference's right palm stays 3.4 cm off the haft at 35 cm from the butt to the last frame)
    hd, e = ref_axe(tr, i)
    set_hand_frame('R', grip_frame('R', hd, e))
    for nm, q in GRIPS['R'].items():
        P.pb[nm].rotation_quaternion = q
    for nm, q in GRIPS['L'].items():
        P.pb[nm].rotation_quaternion = q
    P.update()
    info = {'t': float(tr.t[i])}
    clear_axe(info)
    ax3 = axe_frame()
    origin, hd_w, e_w = ax3.translation.copy(), (ax3.to_3x3() @ Vector((0, 0, 1))).normalized(), (ax3.to_3x3() @ Vector((1, 0, 0))).normalized()
    # the left hand on the haft (or free, once the reference lets go)
    along_r, _ = ref_slide(tr, i, 'R')
    along_l, off_l = ref_slide(tr, i, 'L')
    if clip == FREE_LEFT and off_l > LET_GO:
        set_hand_frame('L', ref_hand(tr, i, 'L'))
        info['left'] = 'free'
        info['slide'] = None
        info['roll'] = 0.0
    else:
        slide = min(SLIDE[1], max(SLIDE[0], GRIP + (along_l - along_r) / 100))
        roll = ref_roll(tr, i, hd, e)
        used, wrist, frame3 = place_left(hd_w, e_w, roll, slide, origin)
        if (wrist - P.head('UpperArm_L')).length > (LEN['UpperArm_L'] + LEN['LowerArm_L']) * .995:
            # still out of reach: bring the axe (and the right hand) towards the left shoulder by the shortfall
            short = (wrist - P.head('UpperArm_L')).length - (LEN['UpperArm_L'] + LEN['LowerArm_L']) * .99
            shift = unit(P.head('UpperArm_L') - wrist) * short
            rw = P.head('Hand_R') + shift
            r_frame = hand_frame('R')[1]
            ik('UpperArm_R', 'LowerArm_R', 'Hand_R', rw, pole(tr, i, 'upperarm_r', 'lowerarm_r', 'hand_r'))
            set_hand_frame('R', r_frame)
            ax3 = axe_frame()
            origin = ax3.translation.copy()
            used, wrist, frame3 = place_left(hd_w, e_w, roll, slide, origin)
            info['axe_shift_cm'] = round(shift.length * 100, 1)
        gap, _ = ik('UpperArm_L', 'LowerArm_L', 'Hand_L', wrist, pole(tr, i, 'upperarm_l', 'lowerarm_l', 'hand_l'))
        set_hand_frame('L', frame3)
        info.update({'left': 'haft', 'slide': round(used, 4), 'slide_wanted': round(slide, 4), 'roll': roll,
                     'left_gap_cm': round(gap * 100, 2)})
    info['foot_gap_cm'] = {k: round(v * 100, 2) for k, v in gaps.items()}
    P.update()
    return P.capture(), info


# ---------------------------------------------------------------- per-frame finish: legs and the left hand
def bones_low(bones):
    """Lowest point (world z, m) of the body vertices whose main bone is one of these, skinned by their weights."""
    low = 1e9
    for b in bones:
        sk = SKIN.get(b)
        if sk is not None and len(sk.p):
            low = min(low, lowest_world(sk.points())[0])
    return low


def turn_onto_floor(name, check, roll=False):
    """Turn bone `name` at its head so the `check` bones' vertices lie on the floor instead of in it (the toes bending at
    the ball, a foot that the leg cannot lift): the least turn either way that lifts them out, or else the turn that
    lifts them most; no turn if none helps. With `roll`, what the pitch leaves the bone rolls about its own length
    (a foot lying on its side)."""
    low0 = bones_low(check)
    if low0 >= -0.003:
        return 0.0
    head = P.head(name)
    along = unit(P.pb[name].tail - head)
    pitch = _turn_about(name, check, along.cross(UP_ARM), low0)
    if roll and bones_low(check) < -0.002:
        return pitch + _turn_about(name, check, along, bones_low(check))
    return pitch


def _turn_about(name, check, axis, low0):
    if axis.length < 1e-6:
        return 0.0
    head = P.head(name)
    axis = axis.normalized()
    m0 = P.m(name)

    def at(a):
        P.set_matrix(name, Matrix.Translation(head) @ Matrix.Rotation(radians(a), 4, axis) @ Matrix.Translation(-head) @ m0)
        return bones_low(check)
    best = (low0, 0.0)
    for k in range(1, 16):
        for a in (k * 3.0, -k * 3.0):
            low = at(a)
            if low >= -0.001:
                lo, hi = a - (3.0 if a > 0 else -3.0), a
                for _ in range(5):
                    mid = (lo + hi) * .5
                    if at(mid) >= -0.001:
                        hi = mid
                    else:
                        lo = mid
                at(hi)
                return abs(hi)
            if low > best[0] + 0.002:
                best = (low, a)
    at(best[1])
    return abs(best[1])


def elbow_off_floor(s):
    """An arm that lies in the floor swings its elbow up about the shoulder-to-wrist line (the hand and what it holds
    stay): the least swing either way that lifts it out, else the one that lifts it most. Returns degrees."""
    bones = ['UpperArm_' + s, 'LowerArm_' + s]
    low0 = bones_low(bones)
    if low0 >= -0.002:
        return 0.0
    sh = P.head('UpperArm_' + s)
    axis = unit(P.head('Hand_' + s) - sh)
    frame3 = hand_frame(s)[1]
    m0 = P.m('UpperArm_' + s)

    def at(a):
        P.set_matrix('UpperArm_' + s, Matrix.Translation(sh) @ Matrix.Rotation(radians(a), 4, axis)
                     @ Matrix.Translation(-sh) @ m0)
        set_hand_frame(s, frame3)
        return bones_low(bones)
    # the way that raises the elbow (decided by the elbow's height a little either way), so neighbouring frames agree
    elbow0 = P.head('LowerArm_' + s).z
    at(2.0)
    up = P.head('LowerArm_' + s).z >= elbow0
    sign = 1.0 if up else -1.0
    best = (low0, 0.0)
    for k in range(1, 37):
        a = 5.0 * k * sign
        low = at(a)
        if low >= -0.001:
            return abs(a)
        if low > best[0] + 0.002:
            best = (low, a)
    at(best[1])
    return abs(best[1])


def skull_over_axe():
    """A loose skull that rolls into the axe goes over it: the least lift (m) of the skull that clears the axe."""
    if not skull_off():
        return 0.0
    at = axe_tree(axe_pts(axe_frame()))
    m0 = P.m('Head')

    def blocked(h):
        m = m0.copy()
        m.translation += UP_ARM * h
        P.set_matrix('Head', m)
        return bool(BVHTree.FromPolygons(body_points().tolist(), SKULL_TRIS, all_triangles=True).overlap(at))
    if not blocked(0.0):
        return 0.0
    lo, hi = 0.0, None
    for h in (0.01, 0.02, 0.04, 0.07, 0.11, 0.16, 0.24):
        if blocked(h):
            lo = h
        else:
            hi = h
            break
    if hi is None:
        blocked(0.0)
        return 0.0
    for _ in range(5):
        mid = (lo + hi) * .5
        if blocked(mid):
            lo = mid
        else:
            hi = mid
    blocked(hi + 0.003)
    return hi + 0.003


def finish(pose, ankles, slide, roll, free_left, shift=None, turn=None, skull=None):
    P.apply(pose)
    gaps = {}
    if skull is not None and skull_off():
        # a loose skull between keys: at the reference's place for this very time (its local place, carried by a neck
        # that turns between the keys, would swing it about)
        m = P.m('Head')
        m.translation = P.head('Neck') + skull
        P.set_matrix('Head', m)
        P.update()

    def leg(s, target):
        hold = P.m('Foot_' + s).to_3x3()
        bend = (P.head('LowerLeg_' + s) - P.head('UpperLeg_' + s))
        line = unit(P.head('Foot_' + s) - P.head('UpperLeg_' + s))
        bend = unit(bend - line * line.dot(bend))
        gap, _ = ik('UpperLeg_' + s, 'LowerLeg_' + s, 'Foot_' + s, target, bend)
        m = hold.to_4x4()
        m.translation = P.head('Foot_' + s)
        P.set_matrix('Foot_' + s, m)
        return gap

    def legs():
        for s, target in zip('LR', ankles):
            gaps['foot_' + s] = leg(s, target)
            # our foot, turned as the reference's, may dip its ball under the floor: the ankle rises by that much,
            # the toes bend up onto the floor, and what the bend cannot lift the ankle takes as well
            lift = max(0.0, -bones_low(['Foot_' + s]))
            if lift:
                gaps['foot_' + s] = leg(s, target + UP_ARM * lift)
            bent = turn_onto_floor('Toes_' + s, ['Toes_' + s])
            if bent:
                gaps['toe_bend_deg'] = max(gaps.get('toe_bend_deg', 0.0), bent)
            rest = -bones_low(['Toes_' + s])
            if rest > 0.002:
                lift += rest
                gaps['foot_' + s] = leg(s, target + UP_ARM * lift)
            if lift:
                gaps['ankle_lift_cm'] = max(gaps.get('ankle_lift_cm', 0.0), lift * 100)
            if bones_low(['Foot_' + s, 'Toes_' + s]) < -0.002:     # the leg is straight and cannot lift: the foot turns
                gaps['foot_turn_deg'] = max(gaps.get('foot_turn_deg', 0.0),
                                            turn_onto_floor('Foot_' + s, ['Foot_' + s, 'Toes_' + s], roll=True))
    legs()
    # a body that is down (the corpse) rests on the floor: the hips rise by what lies under it, the feet stay
    loose = skull_off()
    if loose:             # a loose skull keeps off the floor by itself, the body does not rise for it
        low = bones_low(['Head', 'Jaw'])
        if low < 0.0:
            m = P.m('Head')
            m.translation += UP_ARM * -low
            P.set_matrix('Head', m)
            P.update()
            gaps['skull_lift_cm'] = -low * 100
    if (rig.matrix_world @ hip_mid()).z < BODY_DOWN:
        low = bones_low([b for b in TRUNK_BONES if not (loose and b in ('Head', 'Jaw'))])
        if low < 0.0:
            m = P.m('Hips')
            m.translation += UP_ARM * -low
            P.set_matrix('Hips', m)
            legs()
            gaps['body_lift_cm'] = -low * 100
    if shift is not None:
        move_right(Matrix.Translation(shift))
    if turn is not None and turn.length > 1e-6:      # the wrist turns the axe where the arm cannot carry it further
        w = P.head('Hand_R')
        move_right(Matrix.Translation(w) @ Matrix.Rotation(turn.length, 4, turn.normalized()) @ Matrix.Translation(-w))
    low = bones_low(HAND_BONES['R'])
    if low < 0.0:
        gaps['hand_r_lift_cm'] = -low * 100
    if low < 0.0:         # the fist on the axe stays above the floor
        move_right(Matrix.Translation(UP_ARM * -low))
    # between keys the blade may still dip under the floor: the least turn about the fist, frame by frame
    M = axe_frame()
    low = lowest_world(axe_pts(M))[0]
    if low < 0.0 and body_down():     # the keys laid the axe down; between them it only rises out of the floor
        move_right(Matrix.Translation(UP_ARM * -low))
        gaps['ground_lift_cm'] = -low * 100
    elif low < 0.0:
        D, deg, up, kind = ground_turn(M)
        move_right(D)
        gaps['ground_turn_deg'] = deg
        if up:
            gaps['ground_lift_cm'] = up * 100
    swing = elbow_off_floor('R')
    if swing:
        gaps['elbow_r_swing_deg'] = swing
    if not free_left:
        ax3 = axe_frame()
        origin, hd_w, e_w = ax3.translation.copy(), (ax3.to_3x3() @ Vector((0, 0, 1))).normalized(), (ax3.to_3x3() @ Vector((1, 0, 0))).normalized()
        used, wrist, frame3 = place_left(hd_w, e_w, roll, slide, origin)
        bend = (P.head('LowerArm_L') - P.head('UpperArm_L'))
        line = unit(wrist - P.head('UpperArm_L'))
        bend = unit(bend - line * line.dot(bend))
        gaps['hand_l'], _ = ik('UpperArm_L', 'LowerArm_L', 'Hand_L', wrist, bend)
        set_hand_frame('L', frame3)
        swing = elbow_off_floor('L')
        if swing:
            gaps['elbow_l_swing_deg'] = swing
    else:
        low = bones_low(['LowerArm_L'] + HAND_BONES['L'])
        if low < 0.0:     # the free hand lands on the floor, not in it
            frame3 = hand_frame('L')[1]
            wrist = P.head('Hand_L') + UP_ARM * -low
            bend = (P.head('LowerArm_L') - P.head('UpperArm_L'))
            line = unit(wrist - P.head('UpperArm_L'))
            bend = unit(bend - line * line.dot(bend))
            ik('UpperArm_L', 'LowerArm_L', 'Hand_L', wrist, bend)
            set_hand_frame('L', frame3)
            gaps['hand_l_lift_cm'] = -low * 100
        if bones_low(['UpperArm_L']) < 0.0:      # then the upper arm, if it lies under the floor, turns up at the shoulder
            sh = P.head('UpperArm_L')
            axis = unit(P.pb['UpperArm_L'].tail - sh).cross(UP_ARM)
            if axis.length > 1e-6:
                m0 = P.m('UpperArm_L')
                for k in range(1, 31):
                    P.set_matrix('UpperArm_L', Matrix.Translation(sh) @ Matrix.Rotation(radians(2 * k), 4, axis.normalized())
                                 @ Matrix.Translation(-sh) @ m0)
                    if bones_low(['UpperArm_L']) >= 0.0:
                        break
                gaps['arm_l_turn_deg'] = 2.0 * k
        swing = elbow_off_floor('L')
        if swing:
            gaps['elbow_l_swing_deg'] = swing
    # a body that is down with a shoulder still in the floor (the arm swings cannot lift the shoulder's end of it): the
    # whole body rises by that much, the feet stay
    if body_down():
        low = bones_low(['Shoulder_L', 'Shoulder_R', 'UpperArm_L', 'UpperArm_R'])
        if low < -0.002:
            m = P.m('Hips')
            m.translation += UP_ARM * -low
            P.set_matrix('Hips', m)
            legs()
            gaps['body_lift_cm'] = gaps.get('body_lift_cm', 0.0) + -low * 100
    over = skull_over_axe()
    if over:
        gaps['skull_over_axe_cm'] = over * 100
    P.update()
    return P.capture(), gaps


def interp_poses(key_t, key_poses, frame_t, loop):
    """Our monotone cubic through the key poses: every bone's local turn (sign-aligned) and the hips' place."""
    bones = list(key_poses[0])
    out = [dict() for _ in frame_t]
    for b in bones:
        qs = []
        for p in key_poses:
            q = p[b][1].copy()
            if qs and q.dot(qs[-1]) < 0:
                q.negate()
            qs.append(q)
        qv = [np.array(q) for q in qs]
        locs = [np.array(p[b][0]) for p in key_poses]
        mq = slopes(key_t, qv, loop)
        ml = slopes(key_t, locs, loop)
        for k, t in enumerate(frame_t):
            q = Quaternion(cubic(key_t, qv, t, loop, mq)).normalized()
            loc = Vector(cubic(key_t, locs, t, loop, ml))
            out[k][b] = (loc, q, key_poses[0][b][2].copy())
    return out


# ---------------------------------------------------------------- sticks in the reference schema (our side of the comparison)
UE = {'pelvis': None, 'spine_01': 'Spine', 'spine_02': 'Chest', 'spine_03': None, 'neck_01': 'Neck', 'head': 'Head',
      'clavicle_l': 'Shoulder_L', 'upperarm_l': 'UpperArm_L', 'lowerarm_l': 'LowerArm_L', 'hand_l': 'Hand_L',
      'clavicle_r': 'Shoulder_R', 'upperarm_r': 'UpperArm_R', 'lowerarm_r': 'LowerArm_R', 'hand_r': 'Hand_R',
      'thigh_l': 'UpperLeg_L', 'calf_l': 'LowerLeg_L', 'foot_l': 'Foot_L', 'ball_l': 'Toes_L',
      'thigh_r': 'UpperLeg_R', 'calf_r': 'LowerLeg_R', 'foot_r': 'Foot_R', 'ball_r': 'Toes_R'}
HANDS = {'index_01_%s': 'Index1_%s', 'middle_01_%s': 'Middle1_%s', 'pinky_01_%s': 'Little1_%s', 'thumb_01_%s': 'Thumb1_%s'}


def stick_frame(t, travel_m, origin):
    w = rig.matrix_world
    shift = Vector((0, -travel_m, 0))

    def at(p):
        return R_of(w @ p + shift - origin)

    pts = []
    for j, b in UE.items():
        if j == 'pelvis':
            pts.append(at(hip_mid()))
        elif j == 'spine_03':
            pts.append(at((P.head('Chest') + P.head('Neck')) * .5))
        else:
            pts.append(at(P.head(b)))
    hands = {}
    for side in 'lr':
        for k, b in HANDS.items():
            hands[k % side] = at(P.head(b % side.upper()))
    ax3 = axe_frame()
    weapon = {k: at(ax3 @ v) for k, v in AXE_PTS.items()}

    def axes(b):
        d = P.m(b).to_3x3() @ REST[b].to_3x3().transposed()
        f, u = d @ F0, d @ U0
        return {'fwd': [round(-f.x, 3), round(f.z, 3), round(-f.y, 3)], 'up': [round(-u.x, 3), round(u.z, 3), round(-u.y, 3)]}

    return {'t': round(t, 4), 'p': pts, 'hands': hands, 'weapon': weapon, 'root': R_of(shift - origin),
            'axes': {'pelvis': axes('Hips'), 'spine_03': axes('Chest'), 'head': axes('Head')}}


# ---------------------------------------------------------------- clips
CONTACT_ROUNDS = 3     # rounds that key every reference frame of a run still in contact
PUSH_ROUNDS = 8        # per-frame passes that carry the axe out of the body between keys
FIX_KEY_CM = 2.0       # an in-between lifted off the floor further than this, or
FIX_KEY_DEG = 10.0     # turned off it further than this, gets the reference frames round it as keys
LOCAL_MAX_M = 0.015    # a correction on its own frame only up to this (m) or
LOCAL_MAX_DEG = 3.0    # this turn; a larger one is eased over its neighbours as before
LOCAL_ROUNDS = 3       # then passes that correct only the frames still in contact
EASE = 3               # 60 Hz frames over which a per-frame push eases in and out


REST_ROUNDS = 12      # tries to find the one shift that clears a resting axe
REST_EASE = 8         # frames the shift eases into the rest


def axe_rest_t(tr, still_cm=1.0):
    """The time from which the reference axe (grip and top) stays within still_cm of its last place, or None if it
    never comes to rest before the clip's last quarter."""
    last = [tr.w(len(tr.fr) - 1, k) for k in ('grip', 'top')]
    i0 = len(tr.fr) - 1
    while i0 > 0 and all(np.linalg.norm(tr.w(i0 - 1, k) - last[j]) < still_cm for j, k in enumerate(('grip', 'top'))):
        i0 -= 1
    return float(tr.t[i0]) if tr.t[i0] < tr.length * .75 else None


def skull_at(tr, t):
    """The loose skull's place from our neck at time t (armature space, m), the reference's linearly between its
    frames, scaled as trunk_by_points does; None while the reference's skull is on its neck."""
    x = float(np.interp(t, tr.t, np.arange(len(tr.t))))
    i = min(int(np.floor(x)), len(tr.t) - 2)
    a = x - i
    v = (1 - a) * (tr.p(i, 'head') - tr.p(i, 'neck_01')) + a * (tr.p(i + 1, 'head') - tr.p(i + 1, 'neck_01'))
    sep = float(np.linalg.norm(v)) - tr.head_rest
    if sep < SKULL_OFF_CM:
        return None
    return unit(B(v)) * (NECK_LEN + sep * K * .01)


def run_clip(tr, clip, loop, must, extra):
    """Keys (the marks' and the fit's), our poses at them, and every 60 Hz frame finished."""
    keys, worst = choose_keys(tr, loop, must + extra, MAX_KEYS + len(extra))
    key_t = [float(tr.t[k]) for k in keys]
    key_poses, infos = [], []
    for k in keys:
        pose, info = solve_key(tr, k, clip)
        key_poses.append(pose)
        infos.append(info)
    if loop:
        key_poses[-1] = key_poses[0]
        infos[-1] = dict(infos[0], t=key_t[-1])
    n = int(round(tr.length * FPS)) + 1
    frame_t = [min(tr.length, f / FPS) for f in range(n)]
    poses = interp_poses(key_t, key_poses, frame_t, loop)
    # side tracks: travel (ours, metres), ankles (world with travel, held while planted), left slide and roll
    trav = [float(tr.travel(k)[2] * K / 100) for k in keys]
    ankles_w = {s: [] for s in 'lr'}
    for k in keys:
        for s in 'lr':
            v = stance(tr, k, 'foot_' + s)
            v.y -= tr.travel(k)[2] * K / 100
            ankles_w[s].append(np.array(v))
    planted = {s: [] for s in 'lr'}
    for a, b in zip(keys[:-1], keys[1:]):
        for s in 'lr':
            seg = [tr.p(i, 'foot_' + s, world=True) for i in range(a, b + 1)]
            planted[s].append(max(np.linalg.norm(x - seg[0]) for x in seg) < 1.0)
    slides = [inf['slide'] if inf['slide'] is not None else GRIP + .5 for inf in infos]
    rolls = [inf['roll'] for inf in infos]
    if loop:
        trav[-1] = trav[0]
        slides[-1], rolls[-1] = slides[0], rolls[0]
        for s in 'lr':
            ankles_w[s][-1] = ankles_w[s][0]
    m_tr = slopes(key_t, [np.array([x]) for x in trav], loop)
    m_sl = slopes(key_t, [np.array([x]) for x in slides], loop)
    m_ro = slopes(key_t, [np.array([x]) for x in rolls], loop)
    m_an = {s: slopes(key_t, ankles_w[s], loop) for s in 'lr'}
    for s in 'lr':      # planted spans hold still: no drift between equal keys
        for j, held in enumerate(planted[s]):
            if held:
                m_an[s][j] = m_an[s][j] * 0
                m_an[s][j + 1] = m_an[s][j + 1] * 0
                ankles_w[s][j + 1] = ankles_w[s][j].copy()
    worst_gap = {'hand_l': 0.0, 'foot_L': 0.0, 'foot_R': 0.0}
    w_ramp = None
    if clip == FREE_LEFT and any(inf['left'] == 'free' for inf in infos):
        t_free = min(inf['t'] for inf in infos if inf['left'] == 'free')
        t_haft = max([inf['t'] for inf in infos if inf['left'] == 'haft' and inf['t'] < t_free] or [0.0])
        w_ramp = (t_haft, t_free)
    inputs = []
    for f, t in enumerate(frame_t):
        tv = float(cubic(key_t, [np.array([x]) for x in trav], t, loop, m_tr)[0])
        sl = float(cubic(key_t, [np.array([x]) for x in slides], t, loop, m_sl)[0])
        ro = float(cubic(key_t, [np.array([x]) for x in rolls], t, loop, m_ro)[0])
        ank = []
        for s in 'lr':
            v = Vector(cubic(key_t, ankles_w[s], t, loop, m_an[s]))
            v.y += tv            # back into the clip's own (in-place) frame
            ank.append(world_to_arm(v))
        inputs.append((tv, sl, ro, ank, mk.ramp(t, *w_ramp) if w_ramp else 0.0, skull_at(tr, t) if clip in TRUNK_BY_POINTS else None))

    def frame_at(f, shift=None, turn=None):
        _, sl, ro, ank, w_free, skull = inputs[f]
        if w_free >= 1.0:
            return finish(poses[f], ank, sl, ro, True, shift, turn, skull)
        pose, gaps = finish(poses[f], ank, sl, ro, False, shift, turn, skull)
        if w_free > 0.0:
            free_pose, _ = finish(poses[f], ank, sl, ro, True, shift, turn, skull)
            pose = mk.blend_pose(pose, free_pose, w_free, bones=['UpperArm_L', 'LowerArm_L', 'Hand_L'])
            P.apply(pose)
        return pose, gaps

    final, gaps_all, contacts = [], [], []
    for f in range(n):
        pose, gaps = frame_at(f)
        final.append(pose)
        gaps_all.append(gaps)
        contacts.append(axe_contacts())
    # frames between keys where the haft still passes through the trunk or a leg: the right hand carries the axe out by the
    # least shift, eased in and out over EASE frames on each side so the correction never pops
    shifts = [Vector() for _ in range(n)]
    turns = [Vector() for _ in range(n)]     # wrist turns (rotation vectors) where the arm is stretched out

    def spread(delta):
        """The pushes are keys: straight between neighbouring contact frames, eased to nothing over EASE frames
        outside."""
        ks = sorted(delta)
        field = {}
        for j, f in enumerate(ks):
            field[f] = delta[f]
            nxt = ks[j + 1] if j + 1 < len(ks) else None
            if nxt is not None and nxt - f <= 2 * EASE:
                for g in range(f + 1, nxt):
                    field[g] = delta[f].lerp(delta[nxt], (g - f) / (nxt - f))
                continue
            for g in range(f + 1, min(n, f + EASE + 1)):
                field[g] = delta[f] * ease(g - f)
        for j, f in enumerate(ks):
            prv = ks[j - 1] if j > 0 else None
            if prv is not None and f - prv <= 2 * EASE:
                continue
            for g in range(max(0, f - EASE), f):
                v = delta[f] * ease(f - g)
                field[g] = field[g] + v if g in field else v
        return field

    for rnd in range(PUSH_ROUNDS + LOCAL_ROUNDS):
        bad = [f for f in range(n) if contacts[f][0] > 0]
        if not bad:
            break
        d_shift, d_turn = {}, {}
        prev = None
        for f in bad:
            P.apply(final[f])
            pts_b = body_points()
            bt = body_tree(pts_b)
            M = axe_frame()
            pairs = bt.overlap(axe_tree(axe_pts(M)))
            rv = turn_out(bt, pts_b, M, pairs) if reach_r() >= REACH_FULL else None
            if rv is not None:
                d_turn[f] = rv
                continue
            prefer = d_shift[prev] if prev is not None and prev in d_shift and f - prev <= 2 * EASE else shifts[f]
            d, t, part = push_out(bt, pts_b, M, pairs, prefer)
            if d is None:
                log(clip, 'frame %d: no shift clears the axe from %s' % (f, part))
            else:
                d_shift[f] = d * t
                prev = f
        if DEBUG:
            log(clip, 'round: bad %s' % [(f, contacts[f][0], round(d_shift[f].length * 100, 1) if f in d_shift else
                                          ('turn %.1f' % degrees(d_turn[f].length) if f in d_turn else None)) for f in bad])
        if rnd < PUSH_ROUNDS:
            f_shift, f_turn = spread(d_shift), spread(d_turn)
        else:       # the last few millimetres stay on their own frames, so a neighbour that is clear stays clear
            def local(delta, limit):
                small = {f: v for f, v in delta.items() if v.length <= limit}
                field = spread({f: v for f, v in delta.items() if v.length > limit})
                for f, v in small.items():
                    field[f] = field[f] + v if f in field else v
                return field
            f_shift, f_turn = local(d_shift, LOCAL_MAX_M), local(d_turn, radians(LOCAL_MAX_DEG))
        for g in sorted(set(f_shift) | set(f_turn)):
            if g in f_shift:
                shifts[g] = shifts[g] + f_shift[g]
            if g in f_turn:
                turns[g] = turns[g] + f_turn[g]
            final[g], gaps_all[g] = frame_at(g, shifts[g], turns[g])
            contacts[g] = axe_contacts()
    # the pushes, solved frame by frame, can still jump from one side of the body to the other: smooth them (a hand
    # carries the axe round, it never teleports), then clear what the smoothing put back into the body, on the
    # smoothed field's own way round
    kern = (1, 2, 3, 2, 1)
    for rnd in range(SMOOTH_ROUNDS):
        if max((shifts[f + 1] - shifts[f]).length for f in range(n - 1)) <= JUMP_MAX_M:
            break
        sm = []
        for f in range(n):
            acc, wsum = Vector(), 0.0
            for k, w in zip(range(-2, 3), kern):
                g = f + k
                if loop:
                    g %= n
                elif not 0 <= g < n:
                    continue
                acc += shifts[g] * w
                wsum += w
            sm.append(acc / wsum)
        for f in range(n):
            if (sm[f] - shifts[f]).length > 1e-4:
                shifts[f] = sm[f]
                final[f], gaps_all[f] = frame_at(f, shifts[f], turns[f])
                contacts[f] = axe_contacts()
        for _ in range(3):
            bad = [f for f in range(n) if contacts[f][0] > 0]
            if not bad:
                break
            d_shift = {}
            for f in bad:
                P.apply(final[f])
                pts_b = body_points()
                bt = body_tree(pts_b)
                M = axe_frame()
                d, t, part = push_out(bt, pts_b, M, bt.overlap(axe_tree(axe_pts(M))), shifts[f])
                if d is not None:
                    d_shift[f] = d * t
            for g, v in spread(d_shift).items():
                shifts[g] = shifts[g] + v
                final[g], gaps_all[g] = frame_at(g, shifts[g], turns[g])
                contacts[g] = axe_contacts()
        if DEBUG:
            log(clip, 'smooth round %d: largest jump %.1f cm, frames in body %d' % (
                rnd, max((shifts[f + 1] - shifts[f]).length for f in range(n - 1)) * 100,
                sum(1 for c in contacts if c[0] > 0)))
    # where the reference axe lies still (the corpse's hand on the floor), ours lies still too: one shift for the whole
    # rest, the least that clears every frame of it, eased in from the motion before
    t_rest = axe_rest_t(tr)
    span = [f for f in range(n) if t_rest is not None and frame_t[f] >= t_rest]
    if span and not loop:
        S = shifts[span[0]].copy()
        for _ in range(REST_ROUNDS):
            for f in span:
                if (shifts[f] - S).length > 1e-4:
                    shifts[f] = S.copy()
                    final[f], gaps_all[f] = frame_at(f, shifts[f], turns[f])
                    contacts[f] = axe_contacts()
            bad = [f for f in span if contacts[f][0] > 0]
            if not bad:
                break
            worst_f = max(bad, key=lambda f: contacts[f][0])
            P.apply(final[worst_f])
            pts_b = body_points()
            bt = body_tree(pts_b)
            M = axe_frame()
            d, t, part = push_out(bt, pts_b, M, bt.overlap(axe_tree(axe_pts(M))), S)
            if d is None:
                break
            S = S + d * (t + 0.003)
        f0 = span[0]
        base = shifts[max(0, f0 - REST_EASE - 1)].copy()
        for k in range(1, REST_EASE + 1):
            g = f0 - REST_EASE - 1 + k
            if g < 0:
                continue
            w = mk.smooth(k / (REST_EASE + 1))
            shifts[g] = base.lerp(S, w) if (shifts[g] - base.lerp(S, w)).length > 1e-4 else shifts[g]
            final[g], gaps_all[g] = frame_at(g, shifts[g], turns[g])
            contacts[g] = axe_contacts()
        log(clip, 'axe at rest from %.3f s: shift %s cm, %d of %d frames still in the body' % (
            t_rest, tuple(round(c * 100, 1) for c in S), sum(1 for f in span if contacts[f][0] > 0), len(span)))
    for f in range(n):
        if DEBUG and contacts[f][0]:
            P.apply(final[f])
            pts_b = body_points()
            bt = body_tree(pts_b)
            M = axe_frame()
            d, t, part = push_out(bt, pts_b, M, bt.overlap(axe_tree(axe_pts(M))))
            reach = (P.head('Hand_R') - P.head('UpperArm_R')).length / (LEN['UpperArm_R'] + LEN['LowerArm_R'])
            log(clip, 'DEBUG frame %d %.3f s: turn %.1f deg, pairs %d %s, shift %.1f cm, still needs %s cm along %s, right arm at %.3f of reach, key %s' % (
                f, frame_t[f], degrees(turns[f].length), contacts[f][0], contacts[f][2], shifts[f].length * 100, None if d is None else round(t * 100, 1),
                None if d is None else tuple(round(c, 2) for c in d), reach, any(abs(frame_t[f] - kt) < 1e-3 for kt in key_t)))
    if DEBUG:
        for f in range(n):
            log(clip, 'DEBUG f %d %.3f shift %s turn %.1f swing R %.0f L %.0f lift %.1f' % (
                f, frame_t[f], tuple(round(c * 100, 1) for c in shifts[f]), degrees(turns[f].length),
                gaps_all[f].get('elbow_r_swing_deg', 0.0), gaps_all[f].get('elbow_l_swing_deg', 0.0), gaps_all[f].get('ground_lift_cm', 0.0)))
        for f in range(n):
            gl = gaps_all[f].get('ground_lift_cm', 0.0)
            if gl > 3.0:
                P.apply(poses[f])
                P.update()
                log(clip, 'DEBUG lift frame %d %.3f s: lift %.1f cm, shift %s, turn %.1f deg, hips %.2f m, axe low before %.1f cm' % (
                    f, frame_t[f], gl, tuple(round(c * 100, 1) for c in shifts[f]), degrees(turns[f].length),
                    (rig.matrix_world @ hip_mid()).z, lowest_world(axe_pts(axe_frame()))[0] * 100))
    travel, ground_frames, floor_moves, skull_frames = [], [], {}, []
    for f, t in enumerate(frame_t):
        gaps = dict(gaps_all[f])
        if gaps.get('skull_lift_cm', 0.0) > FIX_KEY_CM:
            skull_frames.append(t)
        for g in ('toe_bend_deg', 'body_lift_cm', 'hand_l_lift_cm', 'ankle_lift_cm', 'arm_l_turn_deg', 'foot_turn_deg',
                  'hand_r_lift_cm', 'skull_lift_cm', 'elbow_r_swing_deg', 'elbow_l_swing_deg', 'skull_over_axe_cm'):
            v = gaps.pop(g, 0.0)
            floor_moves[g] = max(floor_moves.get(g, 0.0), v)
        turn = gaps.pop('ground_turn_deg', 0.0)
        lifted = gaps.pop('ground_lift_cm', 0.0)
        if turn or lifted:
            ground_frames.append((round(t, 4), round(turn, 2), round(lifted, 1)))
        for g, v in gaps.items():
            worst_gap[g] = max(worst_gap.get(g, 0.0), v)
        travel.append(round(inputs[f][0], 5))
    if loop:
        final[-1] = final[0]
        contacts[-1] = contacts[0]
        shifts[-1] = shifts[0]
        turns[-1] = turns[0]
    push = [(round(frame_t[f], 4), round(shifts[f].length * 100, 2)) for f in range(n) if shifts[f].length > 0]
    # corrections that change fast between neighbouring frames (the axe carried round, the elbow swung up) pop: the
    # reference frames there become keys on the next round, so the keyed motion itself goes round
    jump_frames = []
    for f in range(1, n):
        sw = abs(gaps_all[f].get('elbow_r_swing_deg', 0.0) - gaps_all[f - 1].get('elbow_r_swing_deg', 0.0))
        sw = max(sw, abs(gaps_all[f].get('elbow_l_swing_deg', 0.0) - gaps_all[f - 1].get('elbow_l_swing_deg', 0.0)))
        if (shifts[f] - shifts[f - 1]).length > JUMP_MAX_M or sw > JUMP_MAX_DEG or                 degrees((turns[f] - turns[f - 1]).length) > JUMP_MAX_DEG:
            jump_frames += [frame_t[f - 1], frame_t[f]]
    return {'keys': keys, 'worst': worst, 'key_t': key_t, 'infos': infos, 'final': final, 'travel': travel,
            'worst_gap': worst_gap, 'frame_t': frame_t, 'contacts': contacts, 'n': n, 'ground_frames': ground_frames,
            'frame_push': push, 'skull_frames': skull_frames, 'jump_frames': jump_frames,
            'frame_turn': [(round(frame_t[f], 4), round(degrees(turns[f].length), 2)) for f in range(n) if turns[f].length > 0],
            'floor_moves': {k: round(v, 2) for k, v in floor_moves.items()}}


def contact_spans(contacts, frame_t):
    """Runs of frames where the axe is in the body or the floor, each with its worst frame's time."""
    spans, cur = [], None
    for f, (pairs, low, _, _, _) in enumerate(contacts):
        bad = pairs > 0 or low < -GROUND_BITE
        score = pairs + max(0.0, -low) * 1000
        if bad:
            if cur is None:
                cur = {'from': frame_t[f], 'to': frame_t[f], 'worst_t': frame_t[f], 'score': score}
            cur['to'] = frame_t[f]
            if score > cur['score']:
                cur['worst_t'], cur['score'] = frame_t[f], score
        elif cur is not None:
            spans.append(cur)
            cur = None
    if cur is not None:
        spans.append(cur)
    return spans


clips_meta = {}
travel_out = {}
for clip, ref_name, kind in CLIPS:
    if ONLY and clip not in ONLY:
        continue
    tr = Track(ref_name)
    loop = kind == 'loop'
    marks = tr.marks()
    must = []
    for mk_ in marks:
        must.append(mk_['t'] * 30)
        if mk_.get('dur'):
            must.append((mk_['t'] + mk_['dur']) * 30)
    contact_keys = []
    best_res = None
    for rnd in range(CONTACT_ROUNDS + 1):
        res = run_clip(tr, clip, loop, must, contact_keys)
        spans = contact_spans(res['contacts'], res['frame_t'])
        # an in-between that had to be carried far off the floor swings between its keys: key the reference frames round it
        spans += [{'from': t, 'to': t} for t, deg, lift in res['ground_frames'] if lift > FIX_KEY_CM or deg > FIX_KEY_DEG]
        spans += [{'from': t, 'to': t} for t in res['skull_frames']]     # a loose skull that dipped into the floor
        new = []
        for sp in spans:
            for k in range(int(np.floor(sp['from'] * 30)), int(np.ceil(sp['to'] * 30)) + 1):
                k = min(len(tr.fr) - 1, max(0, k))
                if k not in res['keys'] and k not in contact_keys and k not in new:
                    new.append(k)
        log(clip, 'round %d: %d keys, %d contact spans, %d new keys' % (rnd, len(res['keys']), len(spans), len(new)))
        score = (sum(1 for c in res['contacts'] if c[0] > 0), len(spans))
        if best_res is None or score < best_res[0]:
            best_res = (score, res, list(contact_keys))
        if rnd == CONTACT_ROUNDS or not new:
            break
        contact_keys += new
    # more keys can make things worse (a key pose that itself needs a push): keep the round with the fewest frames in
    # the body, then the fewest spans to fix
    _, res, contact_keys = best_res
    log(clip, 'kept the round with %d keys' % len(res['keys']))
    keys, worst, key_t, infos = res['keys'], res['worst'], res['key_t'], res['infos']
    final, travel, worst_gap, frame_t, n = res['final'], res['travel'], res['worst_gap'], res['frame_t'], res['n']
    sticks = []
    origin = None
    action = mk.write_action(rig, clip, final)
    # our sticks at the reference's 30 Hz times, travel added back
    mk.set_action(rig, action, 1)
    hw = rig.matrix_world @ hip_mid()
    origin = Vector((hw.x, hw.y, 0))
    for i, t in enumerate(tr.t):
        fpos = 1 + t * FPS
        whole = int(np.floor(fpos))
        scene.frame_set(whole, subframe=float(fpos - whole))
        bpy.context.view_layer.update()
        tv = float(np.interp(t, frame_t, travel))
        sticks.append(stick_frame(float(t), tv, origin))
    rig.animation_data.action = None
    stick_doc = {'source': 'ours: SkeletonAxeman-Animated.blend action %s' % clip, 'clip': ref_name, 'hz': 30,
                 'length': tr.length, 'frame': tr.d['frame'], 'mob': 'SkeletonAxeman (ours)', 'joints': list(UE),
                 'kind': 'melee', 'weapon_lines': tr.d.get('weapon_lines'), 'frames': sticks, 'sections': tr.d.get('sections', []),
                 'marks': tr.d.get('marks', [])}
    (PROOF / 'sticks' / (ref_name + '.json')).write_text(json.dumps(stick_doc, separators=(',', ':')), encoding='utf-8')
    travel_out[clip] = {'travel_m': travel, 'fps': FPS}
    clips_meta[clip] = {'reference': ref_name, 'frames': n, 'seconds': round(tr.length, 4), 'fps': FPS, 'loop': loop,
                        'keys_s': [round(x, 4) for x in key_t], 'key_count': len(keys), 'key_fit_worst_over_tol': round(worst, 3),
                        'marks': marks, 'travel_end_m': travel[-1], 'travel_max_m': max(travel), 'travel_min_m': min(travel),
                        'worst_gap_cm': {k: round(v * 100, 2) for k, v in worst_gap.items()},
                        'key_info': [{k: (round(v, 3) if isinstance(v, float) else v) for k, v in inf.items()} for inf in infos],
                        'contact_keys_s': [round(float(tr.t[k]), 4) for k in sorted(contact_keys)],
                        'axe_contact': {'frames_in_body': sum(1 for c in res['contacts'] if c[0] > 0),
                                        'max_pairs': max(c[0] for c in res['contacts']),
                                        'parts': sorted(set(b for c in res['contacts'] for b in c[2])),
                                        'lowest_cm': round(min(c[1] for c in res['contacts']) * 100, 2),
                                        'frames_in_floor': sum(1 for c in res['contacts'] if c[1] < -GROUND_BITE),
                                        'frames_turned_off_floor': len(res['ground_frames']),
                                        'max_frame_turn_deg': max([x[1] for x in res['ground_frames']] or [0.0]),
                                        'max_frame_lift_cm': max([x[2] for x in res['ground_frames']] or [0.0]),
                                        'ground_frames': res['ground_frames'],
                                        'body_lowest_cm': round(min(c[3] for c in res['contacts']) * 100, 2),
                                        'body_in_floor': [(round(res['frame_t'][f], 3), round(c[3] * 100, 1), c[4])
                                                          for f, c in enumerate(res['contacts']) if c[3] < -GROUND_BITE],
                                        'floor_moves': res['floor_moves'],
                                        'frames_pushed': len(res['frame_push']),
                                        'max_frame_push_cm': max([x[1] for x in res['frame_push']] or [0.0]),
                                        'frames_wrist_turned': len(res['frame_turn']),
                                        'max_wrist_turn_deg': max([x[1] for x in res['frame_turn']] or [0.0]),
                                        'spans': [{k: round(v, 3) for k, v in sp.items()} for sp in spans]}}
    if clip == 'Walk':
        mk.set_action(rig, action, 1)
        speed = mk.planted_speed(P, final)
        clips_meta[clip]['speed_m_per_s'] = round(speed, 3)
        rig.animation_data.action = None
    log(clip, '%d keys (worst %.2f of tol), travel %.2f m, gaps %s, axe %s' % (len(keys), worst, travel[-1], clips_meta[clip]['worst_gap_cm'],
                                                                            {k: v for k, v in clips_meta[clip]['axe_contact'].items() if k != 'spans'}))

P.rest()
P.update()
if rig.animation_data:
    rig.animation_data.action = bpy.data.actions.get('Idle')
    if rig.animation_data.action:
        rig.animation_data.action_slot = rig.animation_data.action.slots[0]
old = json.loads((PROOF / 'clips.json').read_text(encoding='utf-8'))['clips'] if ONLY and (PROOF / 'clips.json').exists() else {}
old.update(clips_meta)
(PROOF / 'clips.json').write_text(json.dumps({'clips': old, 'leg_scale': K, 'ankle_over_sole_m': ANKLE0}, indent=1), encoding='utf-8')
old_t = json.loads((OUT / 'SkeletonAxeman-travel.json').read_text(encoding='utf-8'))['clips'] if ONLY and (OUT / 'SkeletonAxeman-travel.json').exists() else {}
old_t.update(travel_out)
(OUT / 'SkeletonAxeman-travel.json').write_text(json.dumps({'clips': old_t, 'note': 'metres the code carries the body forward, per 60 Hz clip frame (our travel, scaled by our leg length)'}), encoding='utf-8')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'SkeletonAxeman-Animated.blend'))
log('saved')
