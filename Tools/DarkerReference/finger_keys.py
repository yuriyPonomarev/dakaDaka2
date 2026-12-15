"""The bow's string hand: how far each finger joint of the reference's right hand is bent, per bow table, as sparse keys for
BodyRangedMotion (owner, 8 Dec 2026: "what is happening with the finger when shooting the bow?").

usage: python -I finger_keys.py <export Content/DungeonCrawler root> <out .cs> [--json out.json] [--tol 3.0]

For the index, middle, ring and little finger: the bend of the knuckle (the line from the wrist to the knuckle against the
first segment), the middle joint (first against second segment) and the end joint (second segment against the end bone,
turned as it is turned from the second), each in the plane across the knuckle line (index minus little knuckle), so a
finger's spread does not count; degrees, positive towards the palm. Measured on the reference body's own skeleton
(SK_DC_PC_Male_Body.psk) posed by the montage's own animation (player_bones.Setup, mob_study.pose_at), 30 Hz.

Tables and phases are the body tables' (body_keys.py --set ranged): ready = Stand_Idle frame 0; draw = Attack 0-2.0 s;
release = Attack End section 3.467 s to the end; reload = Reload 0-2.5-end (phases 0-1-2); guard raise = Guard 0-0.4 s;
guard lower = Guard End section 1.567 s to the end; blocks from their second frame. Keys: each table's ends, then the frame
the runtime's straight interpolation misses most until every joint is within --tol degrees. The thumb is measured and
reported but not keyed (our hands keep their own thumb). Reference only: measurements to author our motion against.
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # -I leaves the script's folder off the path
import mob_study as ms  # noqa: E402
import player_bones as pb  # noqa: E402
import player_fp_study as fp  # noqa: E402

HZ = 30.0
FINGERS = ['index', 'middle', 'ring', 'pinky']
TABLES = [
    # field, clip, start (s) or None for the clip's first frame only, end (s) or None for the clip's end, phase marks
    ('StringReady', 'AS_Longbow_Stand_Idle', 0.0, 0.0, None,
     'The string hand at rest by the hip (reference Stand_Idle, its first frame).'),
    ('StringDraw', 'AM_Longbow_Stand_Attack', 0.0, 2.0, [0.0, 2.0],
     'Attack 0-2.0 s (phase = share of the draw): an arrow from the quiver, on the string, the string hooked and drawn.'),
    ('StringRelease', 'AM_Longbow_Stand_Attack', 3.4673, None, [3.4673, None],
     'End section 3.467 s to the end (phase = share of BowReleaseSeconds): the fingers open off the string, then close again.'),
    ('StringReload', 'AM_Longbow_Reload', 0.0, None, [0.0, 2.5, None],
     'Reload 0-2.5 s (phase 0-1), then back to ready (phase 1-2): a handful of arrows taken and held.'),
    ('StringGuardRaise', 'AM_Longbow_Guard', 0.0, 0.4, [0.0, 0.4], 'Guard 0-0.4 s.'),
    ('StringGuardLower', 'AM_Longbow_Guard', 1.5667, None, [1.5667, None], 'Guard End section 1.567 s to the end.'),
    ('StringBlockWeak', 'AM_Longbow_Block_Weak', 'block', None, ['block', None], 'Block_Weak from its hit pose.'),
    ('StringBlockMid', 'AM_Longbow_Block_Mid', 'block', None, ['block', None], 'Block_Mid from its hit pose.'),
    ('StringBlockHeavy', 'AM_Longbow_Block_Heavy', 'block', None, ['block', None], 'Block_Heavy from its hit pose.'),
]


def sub(a, b): return [a[i] - b[i] for i in range(3)]
def dot(a, b): return sum(a[i] * b[i] for i in range(3))
def cross(a, b): return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]
def scale(a, s): return [x * s for x in a]


def unit(a):
    n = math.sqrt(dot(a, a))
    return [x / n for x in a] if n > 1e-12 else [0.0, 0.0, 0.0]


def flat(v, k):
    """v without its part along the unit axis k."""
    return sub(v, scale(k, dot(v, k)))


def signed(a, b, k):
    """Angle from a to b about the unit axis k (degrees), both taken in the plane across k."""
    a, b = flat(a, k), flat(b, k)
    return math.degrees(math.atan2(dot(cross(a, b), k), dot(a, b)))


class Hand:
    def __init__(self, setup):
        self.s = setup
        self.chain = {f: ['%s_0%d_r' % (f, j) for j in (1, 2, 3)] for f in FINGERS + ['thumb']}
        missing = [b for c in self.chain.values() for b in c if b not in setup.ix] + [b for b in ('hand_r',) if b not in setup.ix]
        if missing:
            raise SystemExit('reference skeleton lacks ' + ', '.join(missing))
        self.sign = 1.0
        # Bends towards the palm are positive: the sign that makes the reference's idle little finger (curled) bend forward.
        self.sign = 1.0 if self.bends(setup.rest)['pinky'][0] + self.bends(setup.rest)['pinky'][1] >= 0 else -1.0

    def bends(self, pose):
        s = self.s
        P = lambda n: pose[s.ix[n]][0]
        Q = lambda n: pose[s.ix[n]][1]
        wrist = P('hand_r')
        k = unit(sub(P('index_01_r'), P('pinky_01_r')))
        out = {}
        for f, (b1, b2, b3) in self.chain.items():
            p1, p2, p3 = P(b1), P(b2), P(b3)
            end = ms.qrot(ms.qmul(Q(b3), ms.qconj(Q(b2))), sub(p3, p2))   # the end bone turned on from the second segment
            out[f] = [self.sign * signed(sub(p1, wrist), sub(p2, p1), k), self.sign * signed(sub(p2, p1), sub(p3, p2), k),
                      self.sign * signed(sub(p3, p2), end, k)]
        return out


def row(b):
    return [round(v, 1) for f in FINGERS for v in b[f]]


def keys_for(samples, tol):
    """Indices of the sparse keys: the ends, then the worst-missed sample until every joint is within tol (degrees)."""
    n = len(samples)
    if n <= 2:
        return list(range(n))
    keys = [0, n - 1]
    while True:
        keys.sort()
        worst, at = 0.0, -1
        for a, b in zip(keys, keys[1:]):
            pa, pb_ = samples[a][0], samples[b][0]
            for i in range(a + 1, b):
                u = (samples[i][0] - pa) / max(1e-9, pb_ - pa)
                for j in range(len(samples[i][1])):
                    e = abs(samples[a][1][j] + (samples[b][1][j] - samples[a][1][j]) * u - samples[i][1][j])
                    if e > worst:
                        worst, at = e, i
        if worst <= tol or at < 0:
            return keys
        keys.append(at)


def phase_of(t, marks):
    for i in range(len(marks) - 1):
        if t <= marks[i + 1] + 1e-6:
            return i + (t - marks[i]) / max(1e-6, marks[i + 1] - marks[i])
    return float(len(marks) - 1)


def main():
    root, out = sys.argv[1], sys.argv[2]
    tol = float(fp.arg('--tol', '3.0'))
    report_path = fp.arg('--json', None)
    setup = pb.Setup(root, 'Longbow')
    hand = Hand(setup)
    parts, report, fastest = [], {'tol': tol, 'hz': HZ, 'fingers': FINGERS, 'tables': {}}, (0.0, '')
    for field, clip, t0, t1, marks, doc in TABLES:
        m = setup.clip_info(clip)
        if not m:
            raise SystemExit('no json for ' + clip)
        length = m['length'] or 0.0
        if t0 == 'block':
            t0 = 1.0 / HZ   # body_keys.reaction_start: the block tables start at the hit pose, the montage's second frame
        t1 = length if t1 is None else t1
        marks = [t0 if x == 'block' else (length if x is None else x) for x in marks] if marks else None
        n = max(1, int(round((t1 - t0) * HZ)) + 1)
        samples, frames, thumb = [], [], []
        for i in range(n):
            t = t1 if i == n - 1 else min(t1, t0 + i / HZ)
            pose, err = ms.pose_at(setup.ctx, m, t)
            if pose is None:
                raise SystemExit('%s at %.3f: %s' % (clip, t, err))
            b = hand.bends(pose)
            phase = phase_of(t, marks) if marks else 0.0
            samples.append((phase, row(b)))
            frames.append({'t': round(t, 4), 'phase': round(phase, 4), 'bends': {f: [round(v, 1) for v in b[f]] for f in FINGERS},
                           'thumb': [round(v, 1) for v in b['thumb']]})
        own = 0.0
        for a, b in zip(frames, frames[1:]):
            dt = max(1e-6, b['t'] - a['t'])
            own = max(own, max(abs(x - y) for f in FINGERS for x, y in zip(a['bends'][f], b['bends'][f])) / dt)
        if own > fastest[0]:
            fastest = (own, field)
        keys = keys_for(samples, tol)
        report['tables'][field] = {'clip': clip, 'from': t0, 'to': t1, 'marks': marks, 'keys': len(keys),
                                   'fastest_deg_per_s': round(own, 1), 'frames': frames}
        lines = ['            F(%sf, %s),' % (fmt(samples[i][0]), ', '.join(fmt(v) + 'f' for v in samples[i][1])) for i in keys]
        if field == 'StringReady':
            parts.append('        /// <summary>%s</summary>\n        private static readonly FingerKey %s =\n%s;\n'
                         % (doc, field, lines[0].strip().rstrip(',').join(['            ', ''])))
        else:
            parts.append('        /// <summary>%s</summary>\n        private static readonly FingerKey[] %s =\n        {\n%s\n        };\n'
                         % (doc, field, '\n'.join(lines)))
        print('%-17s %-26s %.3f-%.3f s, %3d frames, %2d keys, fastest joint %4.0f deg/s' % (field, clip, t0, t1, n, len(keys), own))
    print('fastest joint: %.0f deg/s (%s)' % (fastest[0], fastest[1]))
    report['fastest_deg_per_s'] = round(fastest[0], 1)
    report['fastest_in'] = fastest[1]
    text = HEADER + '\n'.join(parts) + FOOTER
    with open(out, 'w', newline='\n') as f:
        f.write(text)
    if report_path:
        os.makedirs(os.path.dirname(os.path.abspath(report_path)), exist_ok=True)
        with open(report_path, 'w') as f:
            json.dump(report, f, indent=1)
    print('wrote', out)


def fmt(v):
    s = ('%.3f' % v).rstrip('0').rstrip('.')
    return '0' if s in ('-0', '') else s


HEADER = """// <auto-generated> by Tools/DarkerReference/finger_keys.py from the reference's own bow montages (measured string-hand finger bends).
// Regenerate instead of editing: python -I Tools/DarkerReference/finger_keys.py <export root> <this file> [--json <report>]
// Key: F(phase, index knuckle, middle, end joint, middle finger x3, ring finger x3, little finger x3): degrees each joint is bent
// towards the palm, in the plane across the knuckle line (the knuckle's bend from the line wrist to knuckle).
// Keys: each table's ends, then wherever straight interpolation missed most until every joint is within the tolerance.
namespace Emberdelve.Player
{
    public static partial class BodyRangedMotion
    {
"""
FOOTER = """    }
}
"""

if __name__ == '__main__':
    main()
