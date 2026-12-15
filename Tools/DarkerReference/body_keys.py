"""Sparse key poses of the reference player body for our body tables (BodySwordMotion and the ranged tables), written as a
C# partial class: where the hands, the elbows and the weapon are (from the standing eye, in the aim frame) and the whole
stance (hip joints, knees, ankles from the root on the ground; pelvis, chest, head and feet turns from rest).

usage: python -I body_keys.py <export Content/DungeonCrawler root> <study dir> <out .cs> [--tol 2.0] [--set sword|rapier|ranged]

Input: the per-frame stick skeletons written by player_bones.py (<study dir>/Player/<weapon>/bones/<clip>.json) and the
phase marks of player_tp_study.py (<study dir>/Player/<weapon>/tp_study.json). The root of each clip is measured here
(the reference root never moves within a montage; where the pelvis stands from it differs per montage) and every point is
moved from the bone files' frame (origin under the pelvis at t=0) to the root's frame.

Keys: each phase's ends are keys; more keys are added, one at a time at the frame worst reproduced by the runtime's
interpolation (cubic Hermite through the keys for positions, a straight blend for the turns), until every joint of every
30 Hz frame is within --tol centimetres (a turn counts as the arc a 30 cm lever sweeps). Reference only: the numbers are
measurements of sparse poses, not the reference's curves; the motion between the keys and the timing are ours.
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # -I leaves the script's folder off the path
import mob_study as ms  # noqa: E402
import player_bones as pb  # noqa: E402
import player_fp_study as fp  # noqa: E402

LEVER = 30.0           # cm: a turn's error counts as the arc of this lever
MAX_KEYS = 60          # the runtime's key buffer holds 64
J = {n: i for i, n in enumerate(pb.JOINTS)}


def sub(a, b):
    return [a[0] - b[0], a[1] - b[1], a[2] - b[2]]


def add(a, b):
    return [a[0] + b[0], a[1] + b[1], a[2] + b[2]]


def mul(a, k):
    return [a[0] * k, a[1] * k, a[2] * k]


def dist(a, b):
    return math.sqrt(sum((x - y) ** 2 for x, y in zip(a, b)))


def unit(v):
    n = math.sqrt(sum(c * c for c in v)) or 1.0
    return [c / n for c in v]


def cross(a, b):
    """Unity's Vector3.Cross (the frames here are left-handed like Unity's: x right, y up, z ahead)."""
    return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]


def palm_normal(fingers, across, side):
    """The palm's normal from the fingers' direction and the knuckle line (pinky to index); the same rule as the runtime's."""
    return cross(fingers, across) if side == 'l' else cross(across, fingers)


def turn_apply(fwd, up, v):
    """A turn given as the turned body forward and up (Unity LookRotation(fwd, up)) applied to v."""
    f, u = unit(fwd), unit(up)
    r = cross(u, f)
    u = cross(f, r)
    return [v[0] * r[k] + v[1] * u[k] + v[2] * f[k] for k in range(3)]


def yaw_pitch(d):
    return math.degrees(math.atan2(d[0], d[2])), math.degrees(math.atan2(d[1], math.hypot(d[0], d[2])))


class Reference:
    def __init__(self, root, study, weapon):
        self.setup = pb.Setup(root, weapon)
        s = self.setup
        self.study = study
        self.weapon = weapon
        self.rest_frame = pb.Frame((0.0, 0.0, s.ground), s.fwd, s.right)   # the root on the ground
        rest = lambda b: self.rest_frame.local(s.rest[s.ix[b]][0])
        self.eye = rest('camera')                    # the standing eye (camera bone at rest) from the root
        self.hips = mul(add(rest('thigh_l'), rest('thigh_r')), .5)
        self.ankle = rest('foot_l')[1]
        self.tp = {}
        self.hands = None                            # each hand's fingers and palm at rest (hand_rest), when a key needs them
        # each shoulder line's (collar bone to shoulder joint) height and bearing at rest, the chest at rest on the body frame
        self.shoulders = {sd: shoulder_angles(rest('clavicle_' + sd), rest('upperarm_' + sd), (0.0, 0.0, 1.0), (0.0, 1.0, 0.0), sd)
                          for sd in ('l', 'r')}
        p = os.path.join(study, 'Player', weapon, 'tp_study.json')
        if os.path.isfile(p):
            with open(p, encoding='utf-8') as f:
                self.tp = {m['name']: m for m in json.load(f)['montages']}

    def clip(self, name):
        """Frames of one clip in the root frame: positions (cm), axes (unit vectors), weapon points."""
        with open(os.path.join(self.study, 'Player', self.weapon, 'bones', name + '.json'), encoding='utf-8') as f:
            d = json.load(f)
        s = self.setup
        m = s.clip_info(name)
        pose0, err = ms.pose_at(s.ctx, m, 0.0)
        if pose0 is None:
            raise RuntimeError('%s: %s' % (name, err))
        pelvis0 = pose0[s.ix['pelvis']][0]
        frame0 = pb.Frame((pelvis0[0], pelvis0[1], s.ground), s.fwd, s.right)
        rootp = pose0[s.ix['Root']][0] if 'Root' in s.ix else (0.0, 0.0, 0.0)
        root = frame0.local((rootp[0], rootp[1], s.ground))
        root[1] = 0.0
        frames = []
        for fr in d['frames']:
            pts = [sub(p, root) for p in fr['p']]
            w = {k: (sub(v, root) if k != 'blade_dir' else v) for k, v in fr['weapon'].items()}
            frames.append({'t': fr['t'], 'p': pts, 'axes': fr['axes'], 'weapon': w})
        return {'name': name, 'length': d['length'], 'frames': frames, 'root': root, 'sections': d['sections'],
                'marks': d['marks'], 'kind': d['kind']}

    def hand_rest(self):
        """Each hand's fingers (wrist to the middle finger's base) and palm normal at rest, in the body frame."""
        s = self.setup
        rest = lambda b: self.rest_frame.local(s.rest[s.ix[b]][0])
        out = {}
        for side in ('l', 'r'):
            hand, mid, ix, pk = (rest(b + '_' + side) for b in ('hand', 'middle_01', 'index_01', 'pinky_01'))
            fingers = unit(sub(mid, hand))
            across = sub(ix, pk)
            out[side] = (fingers, unit(palm_normal(fingers, across, side)))
        return out

    def phases(self, name):
        m = self.tp.get(name)
        return [(p[0], p[1], p[2]) for p in m['phases']] if m and m.get('phases') else None


# ---- What a key holds --------------------------------------------------------------------------------------------------

def features(ref, fr):
    """Everything a key stores for one frame, as named vectors (positions in cm; turns as unit vectors)."""
    p, ax, w = fr['p'], fr['axes'], fr['weapon']
    f = {
        'hips': mul(add(p[J['thigh_l']], p[J['thigh_r']]), .5),
        'knee_l': p[J['calf_l']], 'knee_r': p[J['calf_r']], 'ankle_l': p[J['foot_l']], 'ankle_r': p[J['foot_r']],
        'elbow_r': p[J['lowerarm_r']], 'hand_l': p[J['hand_l']], 'elbow_l': p[J['lowerarm_l']],
        # the sword-side shoulder joint: the runtime reads the elbow's swing on the reference's own arm (shoulder, elbow, grip)
        'shoulder_joint_r': p[J['upperarm_r']],
    }
    # each shoulder's rise and bearing from rest on the chest (as a ranged key's): the reference lifts its sword shoulder 12 cm
    # over its collar bone in the second cut's wind-up, and an arm hung from a shoulder left low folded and threw its elbow about
    for side in ('l', 'r'):
        rise, bearing = shoulder_angles(p[J['clavicle_' + side]], p[J['upperarm_' + side]], ax['spine_03']['fwd'], ax['spine_03']['up'], side)
        rise0, bearing0 = ref.shoulders[side]
        f['shoulder_' + side] = [(rise - rise0) * CLAVICLE_LEVER, (bearing - bearing0) * CLAVICLE_LEVER, 0.0]
    # the turns a key stores; the sword hand's own turn (its fingers and palm, as a ranged key's) sets how far its forearm
    # turns where the blade alone cannot tell (the blade along the forearm in a thrust or at the end of a cut)
    if ref.hands is None:
        ref.hands = ref.hand_rest()
    fingers, palm = ref.hands['r']
    f['fingers_r.d'] = unit(turn_apply(ax['hand_r']['fwd'], ax['hand_r']['up'], fingers))
    f['palm_r.d'] = unit(turn_apply(ax['hand_r']['fwd'], ax['hand_r']['up'], palm))
    for b in ('pelvis', 'spine_03', 'head', 'foot_l', 'foot_r'):
        f[b + '.f'] = ax[b]['fwd']
        f[b + '.u'] = ax[b]['up']
    if 'grip' in w:
        f['grip'] = w['grip']
    if 'tip' in w and 'grip' in w:
        f['tip'] = w['tip']                      # kept for the key; its error counts as the blade's turn (below)
        f['blade.f'] = unit(sub(w['tip'], w['grip']))
    for k in ('limb_a', 'limb_b', 'nock', 'arrow_tail', 'arrow_tip', 'front', 'stock_end'):
        if k in w:
            f['w.' + k] = w[k]
    return f


def hermite(ts, vals, t):
    """The runtime's Sample(): cubic Hermite with tangents from the neighbouring keys (non-uniform spacing)."""
    n = len(ts)
    if t <= ts[0]:
        return vals[0]
    if t >= ts[-1]:
        return vals[-1]
    i = 0
    while i < n - 2 and t > ts[i + 1]:
        i += 1
    t0, t1 = ts[i], ts[i + 1]
    h = max(1e-5, t1 - t0)
    u = min(1.0, max(0.0, (t - t0) / h))
    u2, u3 = u * u, u * u * u
    h00, h10, h01, h11 = 2 * u3 - 3 * u2 + 1, u3 - 2 * u2 + u, -2 * u3 + 3 * u2, u3 - u2
    ip, inx = max(0, i - 1), min(n - 1, i + 2)
    da, db = max(1e-5, ts[i + 1] - ts[ip]), max(1e-5, ts[inx] - ts[i])
    a, b, pa, pb_ = vals[i], vals[i + 1], vals[ip], vals[inx]
    return [h00 * a[k] + h10 * h * ((b[k] - pa[k]) / da) + h01 * b[k] + h11 * h * ((pb_[k] - a[k]) / db) for k in range(len(a))]


def straight(ts, vals, t):
    if t <= ts[0]:
        return vals[0]
    if t >= ts[-1]:
        return vals[-1]
    i = 0
    while i < len(ts) - 2 and t > ts[i + 1]:
        i += 1
    u = (t - ts[i]) / max(1e-5, ts[i + 1] - ts[i])
    return unit([a + (b - a) * u for a, b in zip(vals[i], vals[i + 1])])


def frame_error(keys_t, feats, t, truth):
    """Worst joint error (cm) at time t when the keys are interpolated as the runtime does."""
    worst, what = 0.0, ''
    for name, v in truth.items():
        if name == 'tip' or name.startswith('x.'):
            continue                             # stored with the key, not measured (the blade's turn / a flag)
        vals = [feats[k][name] for k in keys_t]
        times = [feats[k]['_t'] for k in keys_t]
        if name.endswith(('.f', '.u', '.d')):
            got = straight(times, vals, t)
            dot = max(-1.0, min(1.0, sum(a * b for a, b in zip(got, v))))
            e = math.acos(dot) * LEVER
        else:
            got = hermite(times, vals, t)
            e = dist(got, v)
        if e > worst:
            worst, what = e, name
    return worst, what


def choose_keys(feats, must, tol):
    """Frame indices of the keys: the phase ends, then the worst-reproduced frame until all are within tol."""
    keys = sorted(set(must))
    worst = (0.0, '', 0)
    while True:
        worst = (0.0, '', 0)
        for i, f in enumerate(feats):
            if i in keys:
                continue
            e, what = frame_error(keys, feats, f['_t'], {k: v for k, v in f.items() if k != '_t'})
            if e > worst[0]:
                worst = (e, what, i)
        if worst[0] <= tol or len(keys) >= MAX_KEYS:
            return keys, worst
        keys = sorted(keys + [worst[2]])


# ---- C# ------------------------------------------------------------------------------------------------------------------

def num(v, d=3):
    s = ('%.' + str(d) + 'f') % v
    if s.startswith('-') and float(s) == 0.0:
        s = s[1:]
    return s + 'f'


def turn_terms(f, b):
    return [*f[b + '.f'], *f[b + '.u']]


def stance_text(ref, f):
    m = lambda v: [c / 100.0 for c in v]
    v = (m(f['hips']) + m(f['knee_l']) + m(f['knee_r']) + m(f['ankle_l']) + m(f['ankle_r'])
         + turn_terms(f, 'pelvis') + turn_terms(f, 'spine_03') + turn_terms(f, 'head') + turn_terms(f, 'foot_l')
         + turn_terms(f, 'foot_r'))
    return 'S(' + ', '.join(num(x) for x in v) + ')'


def sword_key(ref, f, phase):
    eye = ref.eye
    rel = lambda p: [c / 100.0 for c in sub(p, eye)]
    g = rel(f['grip'])
    blade = f['blade.f']
    by, bp = yaw_pitch(blade)
    e, lh, le = rel(f['elbow_r']), rel(f['hand_l']), rel(f['elbow_l'])
    cy, cp = yaw_pitch(f['spine_03.f'])
    py, _ = yaw_pitch(f['pelvis.f'])
    hy, hp = yaw_pitch(f['head.f'])
    vals = [*g, by, bp, *e, *lh, *le, cy, cp, py, hy, hp, *f['fingers_r.d'], *f['palm_r.d'], *rel(f['shoulder_joint_r']),
            *(x / CLAVICLE_LEVER for x in f['shoulder_r'][:2]), *(x / CLAVICLE_LEVER for x in f['shoulder_l'][:2])]
    nums = [num(phase, 4)] + [num(x, 3) if i not in (3, 4, 14, 15, 16, 17, 18, 28, 29, 30, 31) else num(x, 1) for i, x in enumerate(vals)]
    return 'K(' + ', '.join(nums) + ',\n                    ' + stance_text(ref, f) + ')'


def phase_of(t, marks):
    """Phase (0..n) of a reference time t: marks are the phase ends [0, m1, m2, ...] in seconds."""
    for i in range(len(marks) - 1):
        if t <= marks[i + 1] + 1e-6:
            return i + (t - marks[i]) / max(1e-6, marks[i + 1] - marks[i])
    return float(len(marks) - 1)


def table(ref, clip, t0, t1, marks, tol, keyer, report):
    """Keys for clip frames in [t0, t1]; marks (seconds) are the phase ends; phase from phase_of."""
    frames = [fr for fr in clip['frames'] if t0 - 1e-4 <= fr['t'] <= t1 + 1e-4]
    feats = []
    for fr in frames:
        f = features(ref, fr)
        f['_t'] = fr['t']
        feats.append(f)
    must = [i for i, f in enumerate(feats) if any(abs(f['_t'] - m) < 0.5 / 30 for m in marks)] + [0, len(feats) - 1]
    # each mark's nearest frame
    must = sorted(set(min(range(len(feats)), key=lambda i: abs(feats[i]['_t'] - m)) for m in marks) | {0, len(feats) - 1})
    keys, worst = choose_keys(feats, must, tol)
    report.append('%-40s %5.2f-%5.2f s  %2d keys  worst %.1f cm (%s)' % (clip['name'], t0, t1, len(keys), worst[0], worst[1]))
    out = []
    for k in keys:
        f = feats[k]
        out.append(keyer(ref, f, phase_of(f['_t'], marks)))
    return out, [feats[k] for k in keys]


def pattern_end(pattern_id):
    """Our swing pattern's own end (s): windupTime + activeTime + recoveryTime of the Pattern_*.asset with this patternId."""
    data = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'Emberdelve', 'Data')
    for name in sorted(os.listdir(data)):
        if not (name.startswith('Pattern_') and name.endswith('.asset')):
            continue
        with open(os.path.join(data, name), encoding='utf-8') as f:
            text = f.read()
        if ('patternId: %s' % pattern_id) not in text.splitlines() and ('  patternId: %s' % pattern_id) not in text.splitlines():
            continue
        v = {}
        for line in text.splitlines():
            line = line.strip()
            for k in ('windupTime', 'activeTime', 'recoveryTime'):
                if line.startswith(k + ':'):
                    v[k] = float(line.split(':', 1)[1])
        return sum(v.values()) if len(v) == 3 else None
    return None


# What a sword set is made of: its weapon folder, the prefix of its fields (the arming sword's have none), its ready stance, its
# strikes (our pattern, the reference montage, a comment, and whether the hand keeps our own path) and its reactions.
ARMING = {
    'weapon': 'ArmingSword', 'prefix': '',
    'ready': 'Upright blade at the right of the chest, the left side leading (reference ready stance).',
    'guard': 'The held guard: the blade flat across the face, its tip to the left (reference Guard loop).',
    'moves': (('arming_cut_1', 'Stand_Attack_01', 'Cut 1: from the ready stance up over the right shoulder, down across to the left hip.', False),
              ('arming_cut_2', 'Stand_Attack_02', 'Cut 2: from where cut 1 ended (low left) up across the face, down across to the right hip.', False),
              ('arming_thrust', 'Stand_Attack_03', 'Thrust: from where cut 2 ended (low right, the body wound up to the right) straight ahead.', False),
              ('arming_riposte', 'Guard_Attack_01', 'Riposte: out of the guard up across the face, down to the right.', False)),
    'reactions': (('Deflected', 'Deflected', 'Deflected: knocked down and away, back to ready (phase = share of the reaction).'),
                  ('BlockWeak', 'Block_Weak', 'Block_Weak: the guard barely gives.'),
                  ('BlockMid', 'Block_Mid', 'Block_Mid: the guard is pushed down and in, held there, then raised again.'),
                  ('BlockHeavy', 'Block_Heavy', 'Block_Heavy: the guard is beaten down to the right hip, the body turned away, then comes back up.')),
}

# The rapier keeps our own chain (owner, 26 Nov 2026, kept 8 Dec 2026: "the rapier as it is now, only a proper animation for
# it"): a thrust from the right, a thrust from the left, a diagonal down to the left, a diagonal down to the right; each on the
# reference timing of its place in the reference chain. Each strike takes the body of the reference montage nearest its shape;
# the reference has no thrust from the left, so that one is the reference thrust carried over to the left by our own path
# (SwingMotion.Body, BodySwordMotion.SampleStrike). The three reference cuts outside the chain and the riposte are the reference's own.
RAPIER = {
    'weapon': 'Rapier', 'prefix': 'Rapier',
    'ready': 'The rapier upright at the right of the chest, the left side leading (reference ready stance).',
    'guard': 'The held guard: the blade across the face, its point ahead to the left (reference Guard loop).',
    'moves': (('rapier_thrust', 'Stand_Attack_01', 'Thrust from the right into the centre: the body turns left and drives the point out (reference thrust).', False),
              ('rapier_thrust_left', 'Stand_Attack_01', 'Thrust from the left into the centre (ours; the reference has none): the reference thrust\'s body and hand, carried over to the left by our own path.', True),
              ('rapier_diagonal_rl', 'Guard_Attack_01', 'Diagonal down to the left (ours, -45): the reference\'s nearest cut, its riposte (-65), over the right shoulder down across to the left.', False),
              ('rapier_diagonal_lr', 'Stand_Attack_02', 'Diagonal down to the right (ours, -135): the reference\'s nearest cut, its second attack (-125), high from the left down to the right.', False),
              ('rapier_riposte', 'Guard_Attack_01', 'Riposte: out of the guard over the right shoulder, down across to the left (-65).', False),
              ('rapier_cut_2', 'Stand_Attack_02', 'Reference second attack (-125, outside our chain): high from the left down to the right.', False),
              ('rapier_cut_3', 'Stand_Attack_03', 'Reference third attack (-90, outside our chain): raised overhead, the point driven down ahead.', False),
              ('rapier_cut_4', 'Stand_Attack_4', 'Reference fourth attack (180, outside our chain): flat from the left across to the right.', False)),
    'reactions': (('Deflected', 'Deflected', 'Deflected: knocked down and away, back to ready (phase = share of the reaction).'),
                  ('BlockWeak', 'Block_Weak', 'Block_Weak: the guard barely gives.'),
                  ('BlockMid', 'Block_Mid', 'Block_Mid: the guard is pushed down, held there, then raised again.'),
                  ('BlockHeavy', 'Block_Heavy', 'Block_Heavy: the guard is beaten down to the right hip, then comes back up.')),
}


def sword(ref, tol, kit=ARMING):
    report, parts = [], []
    pre = kit['prefix']
    def clip(n):
        return ref.clip('AM_%s_%s' % (kit['weapon'], n))

    idle = clip('Stand_Attack_01')
    first = features(ref, idle['frames'][0])
    parts.append('        /// <summary>%s</summary>\n'
                 '        public static readonly Pose %sReady =\n            ' % (kit['ready'], pre) + sword_key(ref, first, 0).replace('\n                    ', '\n                ') + '.Pose;\n')
    guard = clip('Guard')
    loop = features(ref, min(guard['frames'], key=lambda fr: abs(fr['t'] - 0.4)))
    parts.append('        /// <summary>%s</summary>\n'
                 '        public static readonly Pose %sGuardLoop =\n            ' % (kit['guard'], pre) + sword_key(ref, loop, 0).replace('\n                    ', '\n                ') + '.Pose;\n')
    keys, _ = table(ref, guard, 0.0, 0.4, [0.0, 0.4], tol, sword_key, report)
    parts.append(array(pre + 'GuardRaise', 'Guard 0-0.4 s (phase = share of GuardRaiseSeconds).', keys))
    keys, _ = table(ref, guard, 2.0, 2.4, [2.0, 2.4], tol, sword_key, report)
    parts.append(array(pre + 'GuardLower', 'Guard End section 2.0-2.4 s (share of GuardLowerSeconds).', keys))

    moves = []
    for pattern, name, text, own in kit['moves']:
        c = clip(name)
        ph = ref.phases(c['name'])
        ends = [0.0] + [p[2] for p in ph if p[0] in ('wind-up', 'active', 'recovery')]
        if len(ends) != 4:
            raise RuntimeError('%s: phases %s' % (name, ph))
        ends.append(c['length'])
        # A montage without a transition mark (the riposte) has its recovery run to its end in the study. The game frees
        # the body at the pattern's own end (Pattern_*.asset: wind-up + active + recovery); the montage after that is the
        # way back to ready, as for the strikes, or the runtime would squeeze the whole follow-through into our recovery.
        game_end = pattern_end(pattern)
        if game_end is not None and ends[2] < game_end < ends[3] - 0.5 / 30:
            report.append('%-40s recovery ends at the game end %.3f s (study: %.3f s)' % (c['name'], game_end, ends[3]))
            ends[3] = game_end
        keys, _ = table(ref, c, 0.0, c['length'], ends, tol, sword_key, report)
        tail = c['length'] - ends[3]
        moves.append('            // %s (%s)\n            // Reference marks: wind-up 0-%.3f s, active -%.3f, recovery -%.3f, back to ready -%.3f.\n'
                     '            new Move("%s", %sf, %snew[]\n            {\n%s\n            }),'
                     % (text, name, ends[1], ends[2], ends[3], ends[4], pattern, ('%.2f' % tail), 'true, ' if own else '',
                        ',\n'.join('                ' + k for k in keys)))
    parts.append('        private static readonly Move[] %sMoves =\n        {\n' % pre + '\n'.join(moves) + '\n        };\n')
    for field, name, text in kit['reactions']:
        c = clip(name)
        keys, _ = table(ref, c, reaction_start(c), c['length'], [reaction_start(c), c['length']], tol, sword_key, report)
        parts.append(array(pre + field, text + ' %.2f s in the reference.' % c['length'], keys))
    return parts, report


def reaction_start(clip):
    """
    Where a block table starts (s). The reference's block montages open on the guard pose and are at the hit pose one frame
    later (the head 9.7 cm in that frame against 0.8 cm in the next, Block_Heavy); its montage blend hides that. Our tables start
    at the hit pose, at phase 0 (the reaction 1/30 s shorter than the reference's), and the hand-over takes the body there from
    what it showed (owner, 7 Dec 2026: no jerk anywhere). Holding that pose until its own time instead left the hand-over a
    target standing still in its first step and running at full pace in its second, and the hand jumped to that pace.
    """
    if 'Block' not in clip['name'] or len(clip['frames']) < 3:
        return 0.0
    return clip['frames'][1]['t']


def array(field, text, keys):
    return ('        // %s\n        private static readonly Key[] %s =\n        {\n%s\n        };\n'
            % (text, field, ',\n'.join('            ' + k for k in keys)))


# ---- Bows and crossbows ----------------------------------------------------------------------------------------------------

class RangedSpec:
    """What the weapon's points mean: the bow's limb axis, brace and full draw; the crossbow's axis and prod."""

    def __init__(self, ref, kind):
        self.kind = kind
        self.hands = ref.hand_rest()
        self.limb_sign = 1.0
        self.brace = self.full = 0.0
        if kind == 'bow':
            idle = ref.clip('AS_Longbow_Stand_Idle')['frames'][0]['weapon']
            attack = ref.clip('AM_Longbow_Stand_Attack')
            self.brace = dist(idle['nock'], idle['grip'])
            self.full = max(dist(fr['weapon']['nock'], fr['weapon']['grip']) for fr in attack['frames'])
            hold = min(attack['frames'], key=lambda fr: abs(fr['t'] - 2.5))['weapon']
            self.limb_sign = 1.0 if hold['limb_a'][1] > hold['limb_b'][1] else -1.0


CLAVICLE_LEVER = 15.0 * math.pi / 180.0   # cm per degree: a shoulder line's turn counts as the arc its 15 cm sweeps


def shoulder_angles(clavicle, upper, fwd, up, side):
    """The shoulder line's (collar bone to shoulder joint) height and bearing in degrees on a chest (fwd, up): height above
    the chest's level, bearing from straight ahead towards this shoulder's side (as SwingMotion.SwingClavicle reads them)."""
    c = sub(upper, clavicle)
    right = cross(up, fwd)
    x, y, z = (sum(a * b for a, b in zip(c, axis)) for axis in (right, up, fwd))
    sgn = 1.0 if side == 'r' else -1.0
    return math.degrees(math.atan2(y, math.hypot(x, z))), math.degrees(math.atan2(sgn * x, z))


def ranged_features(ref, spec, fr, arrow=0):
    p, ax, w = fr['p'], fr['axes'], fr['weapon']
    f = {
        'hips': mul(add(p[J['thigh_l']], p[J['thigh_r']]), .5),
        'knee_l': p[J['calf_l']], 'knee_r': p[J['calf_r']], 'ankle_l': p[J['foot_l']], 'ankle_r': p[J['foot_r']],
        'hand_r': p[J['hand_r']], 'elbow_r': p[J['lowerarm_r']], 'hand_l': p[J['hand_l']], 'elbow_l': p[J['lowerarm_l']],
        'weapon': w['grip'],
    }
    for b in ('pelvis', 'spine_03', 'head', 'foot_l', 'foot_r'):
        f[b + '.f'] = ax[b]['fwd']
        f[b + '.u'] = ax[b]['up']
    for side in ('l', 'r'):
        # the shoulder's rise and bearing from rest on the chest: the reference lifts its shoulder 10 cm into the bow's guard
        rise, bearing = shoulder_angles(p[J['clavicle_' + side]], p[J['upperarm_' + side]], ax['spine_03']['fwd'], ax['spine_03']['up'], side)
        rise0, bearing0 = ref.shoulders[side]
        f['shoulder_' + side] = [(rise - rise0) * CLAVICLE_LEVER, (bearing - bearing0) * CLAVICLE_LEVER, 0.0]
        fingers, palm = spec.hands[side]
        a = ax['hand_' + side]
        f['fingers_' + side + '.d'] = unit(turn_apply(a['fwd'], a['up'], fingers))
        f['palm_' + side + '.d'] = unit(turn_apply(a['fwd'], a['up'], palm))
    if spec.kind == 'bow':
        up = unit(mul(sub(w['limb_a'], w['limb_b']), spec.limb_sign))
        ahead = sub(w['grip'], w['nock'])
        ahead = unit(sub(ahead, mul(up, sum(a * b for a, b in zip(ahead, up)))))
        draw = (dist(w['nock'], w['grip']) - spec.brace) / max(1e-3, spec.full - spec.brace)
        f['draw'] = [min(1.0, max(0.0, draw)) * 40.0, 0.0, 0.0]     # 40 cm of string per unit of draw, for the error
        if arrow:
            f['x.tail'], f['x.tip'] = w['arrow_tail'], w['arrow_tip']
    else:
        ahead = unit(sub(w['front'], w['stock_end']))
        side = sub(w['prod_r'], w['prod_l'])
        side = unit(sub(side, mul(ahead, sum(a * b for a, b in zip(side, ahead)))))
        up = cross(ahead, side)
    f['ahead.d'], f['up.d'] = ahead, up
    f['x.arrow'] = [float(arrow), 0.0, 0.0]
    return f


def ranged_key(ref, f, phase):
    eye = ref.eye
    rel = lambda q: [c / 100.0 for c in sub(q, eye)]
    v = [*rel(f['weapon']), *f['ahead.d'], *f['up.d'], f.get('draw', [0.0])[0] / 40.0,
         *rel(f['hand_r']), *rel(f['elbow_r']), *rel(f['hand_l']), *rel(f['elbow_l']),
         *f['fingers_r.d'], *f['palm_r.d'], *f['fingers_l.d'], *f['palm_l.d'],
         *(x / CLAVICLE_LEVER for x in f['shoulder_r'][:2]), *(x / CLAVICLE_LEVER for x in f['shoulder_l'][:2]), f['x.arrow'][0]]
    if 'x.tail' in f:
        v += [*rel(f['x.tail']), *rel(f['x.tip'])]
    return ('R(' + num(phase, 4) + ', ' + stance_text(ref, f) + ',\n                    '
            + ', '.join(num(x) for x in v) + ')')


def ranged_table(ref, spec, clip, t0, t1, marks, tol, report, arrow=lambda t, fr: 0):
    frames = [fr for fr in clip['frames'] if t0 - 1e-4 <= fr['t'] <= t1 + 1e-4]
    feats = []
    for fr in frames:
        f = ranged_features(ref, spec, fr, arrow(fr['t'], fr))
        f['_t'] = fr['t']
        feats.append(f)
    # a change of what the hand holds is a key on both sides of it
    flips = [i for i in range(1, len(feats)) if feats[i]['x.arrow'][0] != feats[i - 1]['x.arrow'][0]]
    must = sorted(set(min(range(len(feats)), key=lambda i: abs(feats[i]['_t'] - m)) for m in marks)
                  | {0, len(feats) - 1} | set(flips) | {i - 1 for i in flips})
    # the arrow's points exist only while it is shown: measure them then
    keys, worst = choose_keys(feats, must, tol)
    report.append('%-40s %5.2f-%5.2f s  %2d keys  worst %.1f cm (%s)' % (clip['name'], t0, t1, len(keys), worst[0], worst[1]))
    return [ranged_key(ref, feats[k], phase_of(feats[k]['_t'], marks)) for k in keys]


def ranged(root, study, tol):
    report, bow_parts, xbow_parts = [], [], []
    ref = Reference(root, study, 'Longbow')
    spec = RangedSpec(ref, 'bow')
    report.append('bow: brace %.1f cm, full draw %.1f cm, limb sign %+d' % (spec.brace, spec.full, spec.limb_sign))
    c = lambda n: ref.clip(n)
    idle, attack, reload, guard = c('AS_Longbow_Stand_Idle'), c('AM_Longbow_Stand_Attack'), c('AM_Longbow_Reload'), c('AM_Longbow_Guard')
    on_string = lambda t, fr: 1 if 0.0793 <= t < 3.4673 else 0
    # the reload's arrows: shown while the reference's arrow bone rides in the string hand (inference: no notify hides it)
    in_hand = lambda t, fr: 2 if dist(fr['weapon']['arrow_tail'], fr['p'][J['hand_r']]) < 12.0 else 0
    first = ranged_features(ref, spec, idle['frames'][0])
    bow_parts.append(single('BowReady', 'Bow at rest in the left hand, the string hand by the hip (reference Stand_Idle).', ranged_key(ref, first, 0)))
    bow_parts.append(array('BowDraw', 'Attack 0-2.0 s (phase = share of the draw: Charge): an arrow from the quiver, on the string, drawn.',
                           ranged_table(ref, spec, attack, 0.0, 2.0, [0.0, 2.0], tol, report, on_string)))
    hold = ranged_features(ref, spec, min(attack['frames'], key=lambda fr: abs(fr['t'] - 2.5)), 1)
    bow_parts.append(single('BowHold', 'At full draw, aimed (the AimHold loop, under 1 cm of motion).', ranged_key(ref, hold, 0)))
    bow_parts.append(array('BowRelease', 'End section 3.467-4.393 s (phase = share of BowReleaseSeconds): the string snaps, the hand flies back, the bow comes down.',
                           ranged_table(ref, spec, attack, 3.4673, attack['length'], [3.4673, attack['length']], tol, report, on_string)))
    bow_parts.append(array('BowReload', 'Reload 0-2.5 s (phase 0-1 = ReloadProgress; the reference reloads at 2.50) and 2.5-2.967 s back to ready (phase 1-2).',
                           ranged_table(ref, spec, reload, 0.0, reload['length'], [0.0, 2.5, reload['length']], tol, report, in_hand)))
    bow_parts.append(array('BowGuardRaise', 'Guard 0-0.4 s.', ranged_table(ref, spec, guard, 0.0, 0.4, [0.0, 0.4], tol, report)))
    bow_parts.append(array('BowGuardLower', 'Guard End section 1.567-1.977 s.', ranged_table(ref, spec, guard, 1.5667, guard['length'], [1.5667, guard['length']], tol, report)))
    for field, name in (('BowBlockWeak', 'AM_Longbow_Block_Weak'), ('BowBlockMid', 'AM_Longbow_Block_Mid'), ('BowBlockHeavy', 'AM_Longbow_Block_Heavy')):
        b = c(name)
        bow_parts.append(array(field, '%s, %.2f s (phase = share of the reaction).' % (name, b['length']),
                               ranged_table(ref, spec, b, reaction_start(b), b['length'], [reaction_start(b), b['length']], tol, report)))

    ref = Reference(root, study, 'Crossbow')
    spec = RangedSpec(ref, 'crossbow')
    c = lambda n: ref.clip(n)
    idle, attack, reload, guard = c('AS_Crossbow_Stand_Idle'), c('AM_Crossbow_Stand_Attack'), c('AM_Crossbow_Stand_Reload'), c('AM_Crossbow_Guard')
    first = ranged_features(ref, spec, idle['frames'][0])
    xbow_parts.append(single('CrossbowReady', 'Crossbow at the shoulder, aimed (reference Stand_Idle).', ranged_key(ref, first, 0)))
    xbow_parts.append(array('CrossbowFire', 'Attack 0-0.8 s (phase = share of CrossbowFireSeconds; the bolt leaves at 0.067 s): the kick and back.',
                            ranged_table(ref, spec, attack, 0.0, attack['length'], [0.0, attack['length']], tol, report)))
    xbow_parts.append(array('CrossbowReload', 'Stand_Reload 0-2.673 s (phase 0-1 = ReloadProgress; the reference reloads at 2.673) and 2.673-3.46 s back to the shoulder (phase 1-2).',
                            ranged_table(ref, spec, reload, 0.0, reload['length'], [0.0, 2.673, reload['length']], tol, report)))
    xbow_parts.append(array('CrossbowGuardRaise', 'Guard 0-0.4 s.', ranged_table(ref, spec, guard, 0.0, 0.4, [0.0, 0.4], tol, report)))
    xbow_parts.append(array('CrossbowGuardLower', 'Guard End section 2.0-2.46 s.', ranged_table(ref, spec, guard, 2.0, guard['length'], [2.0, guard['length']], tol, report)))
    for field, name in (('CrossbowBlockWeak', 'AM_Crossbow_Block_Weak'), ('CrossbowBlockMid', 'AM_Crossbow_Block_Mid'), ('CrossbowBlockHeavy', 'AM_Crossbow_Block_Heavy')):
        b = c(name)
        xbow_parts.append(array(field, '%s, %.2f s (phase = share of the reaction).' % (name, b['length']),
                                ranged_table(ref, spec, b, reaction_start(b), b['length'], [reaction_start(b), b['length']], tol, report)))
    return bow_parts + xbow_parts, report


def single(field, text, key):
    return ('        /// <summary>%s</summary>\n        internal static readonly Key %s =\n            %s;\n'
            % (text, field, key.replace('\n                    ', '\n                ')))


RANGED_HEADER = """// <auto-generated> by Tools/DarkerReference/body_keys.py --set ranged from the reference's own montages (measured sparse key poses).
// Regenerate instead of editing: python -I Tools/DarkerReference/body_keys.py <export root> D:/DarkAndDarker-study <this file> --set ranged
// Key: R(phase, S(stance as in BodySwordMotion), weapon origin xyz, weapon ahead xyz, weapon up xyz, bow draw (0-1), right wrist xyz,
// right elbow xyz, left wrist xyz, left elbow xyz (metres from the standing eye, aim frame), right fingers xyz, right palm xyz,
// left fingers xyz, left palm xyz (directions), right and left shoulder rise and bearing from rest on the chest (degrees),
// arrow (0 none, 1 one arrow in the hand or on the string, 2 a handful in the hand)
// [, arrow nock end xyz, arrow head xyz while one is shown]).
// Keys: the phase ends, then wherever the runtime's interpolation was worst until every joint is within %(tol).1f cm.
namespace Emberdelve.Player
{
    public static partial class BodyRangedMotion
    {
"""

HEADER = '''// <auto-generated> by Tools/DarkerReference/body_keys.py from the reference's own montages (measured sparse key poses).
// Regenerate instead of editing: python -I Tools/DarkerReference/body_keys.py <export root> D:/DarkAndDarker-study <this file>
// Key: K(phase; grip xyz; blade yaw, pitch; right elbow xyz; left hand xyz; left elbow xyz (metres from the standing eye,
// aim frame); chest yaw, pitch; pelvis yaw; head yaw, pitch (degrees); right fingers xyz, right palm xyz (directions, aim frame);
// right shoulder joint xyz (metres from the standing eye, aim frame); right and left shoulder rise and bearing from rest on the
// chest (degrees); S(stance: hip joints, knees, ankles in metres from the root on the ground; pelvis, chest, head, left foot, right foot turns
// as forward xyz, up xyz)).
// Keys: the phase ends, then wherever the runtime's interpolation was worst until every joint is within %(tol).1f cm.
namespace Emberdelve.Player
{
    public static partial class BodySwordMotion
    {
'''


def main():
    root, study, out = sys.argv[1], sys.argv[2], sys.argv[3]
    tol = float(fp.arg('--tol', '2.0'))
    if fp.arg('--set', 'sword') == 'ranged':
        parts, report = ranged(root, study, tol)
        text = RANGED_HEADER % {'tol': tol} + '\n'.join(parts) + '    }\n}\n'
        with open(out, 'w', encoding='utf-8', newline='\n') as f:
            f.write(text)
        print('\n'.join(report))
        print('wrote %s (%d lines)' % (out, text.count('\n')))
        return
    kit = RAPIER if fp.arg('--set', 'sword') == 'rapier' else ARMING
    ref = Reference(root, study, kit['weapon'])
    print('standing eye %s, hip joints %s, rest ankle %.1f cm (from the root on the ground)'
          % ([round(c, 1) for c in ref.eye], [round(c, 1) for c in ref.hips], ref.ankle))
    parts, report = sword(ref, tol, kit)
    head = HEADER % {'tol': tol}
    if kit is RAPIER:
        head = head.replace('body_keys.py <export root> D:/DarkAndDarker-study <this file>',
                            'body_keys.py <export root> D:/DarkAndDarker-study <this file> --set rapier').replace(
            'from the reference\'s own montages (measured sparse key poses).',
            'from the reference\'s own rapier montages (measured sparse key poses).')
    text = head + '\n'.join(parts) + '    }\n}\n'
    with open(out, 'w', encoding='utf-8', newline='\n') as f:
        f.write(text)
    print('\n'.join(report))
    print('wrote %s (%d lines)' % (out, text.count('\n')))


if __name__ == '__main__':
    main()
