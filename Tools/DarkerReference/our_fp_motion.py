"""Python port (5 Dec 2026) of our first-person swing presentation, for a numeric comparison with the reference:
SwingPatternData.Evaluate/ActivePose, SwingMotion.TrySample (FirstPerson / FirstPersonTwoHanded frames, incl.
SampleBothHands) and FirstPersonArmsDriver.CutBlend.Step. Aim frame, metres: +x right, +y up, +z forward (Unity).
Blade rotations are tracked as directions (slerp), which is what LookRotation(blade, ..) shows of the blade line.
"""
import glob
import math
import os
import re

PROJ = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'Emberdelve'))


def v(x, y, z):
    return (float(x), float(y), float(z))


def add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def mul(a, s): return (a[0] * s, a[1] * s, a[2] * s)
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def length(a): return math.sqrt(dot(a, a))
def norm(a):
    n = length(a)
    return mul(a, 1.0 / n) if n > 1e-9 else (0.0, 0.0, 0.0)
def lerp(a, b, t): return add(a, mul(sub(b, a), t))
def clamp01(t): return 0.0 if t < 0 else 1.0 if t > 1 else t
def lerpf(a, b, t): return a + (b - a) * clamp01(t)
def smooth(a, b, t):
    t = clamp01(t)
    t = t * t * (3 - 2 * t)
    return a + (b - a) * t


def slerp(a, b, t):
    t = clamp01(t)
    a, b = norm(a), norm(b)
    d = max(-1.0, min(1.0, dot(a, b)))
    th = math.acos(d)
    if th < 1e-5:
        return norm(lerp(a, b, t))
    s = math.sin(th)
    return norm(add(mul(a, math.sin((1 - t) * th) / s), mul(b, math.sin(t * th) / s)))


def euler_forward(pitch, yaw):
    p, y = math.radians(pitch), math.radians(yaw)
    return (math.cos(p) * math.sin(y), -math.sin(p), math.cos(p) * math.cos(y))


# ---------------------------------------------------------------- assets

def guid_map():
    out = {}
    for meta in glob.glob(os.path.join(PROJ, '**', '*.asset.meta'), recursive=True):
        m = re.search(r'guid: (\w+)', open(meta, encoding='utf-8').read())
        if m:
            out[m.group(1)] = meta[:-5]
    return out


def num(s, k, default=0.0):
    m = re.search(r'\n  %s: ([-\d.eE]+)' % k, s)
    return float(m.group(1)) if m else default


def vec_of(s, k):
    m = re.search(r'\n  %s: \{x: ([-\d.eE]+), y: ([-\d.eE]+), z: ([-\d.eE]+)\}' % k, s)
    return v(*m.groups()) if m else (0.0, 0.0, 0.0)


class Pattern:
    def __init__(self, path):
        s = open(path, encoding='utf-8').read()
        self.path = path
        self.id = re.search(r'\n  patternId: (\S+)', s).group(1)
        self.windup, self.active, self.recovery = num(s, 'windupTime'), num(s, 'activeTime'), num(s, 'recoveryTime')
        self.off_side_start = num(s, 'offSideStart') > 0.5
        self.cross_body = num(s, 'crossBodyCut') > 0.5
        self.rest = (vec_of(s, 'restBase'), num(s, 'restYaw'), num(s, 'restPitch'))
        self.keys = []
        for m in re.finditer(r'- t: ([-\d.eE]+)\n\s+basePos: \{x: ([-\d.eE]+), y: ([-\d.eE]+), z: ([-\d.eE]+)\}\n'
                             r'\s+bladeYaw: ([-\d.eE]+)\n\s+bladePitch: ([-\d.eE]+)', s):
            t, x, y, z, yaw, pitch = map(float, m.groups())
            self.keys.append((t, (x, y, z), yaw, pitch))

    def active_pose(self, u):
        k = self.keys
        if not k:
            return self.rest
        u = clamp01(u)
        if len(k) == 1 or u <= k[0][0]:
            return k[0][1], k[0][2], k[0][3]
        for i in range(len(k) - 1):
            a, b = k[i], k[i + 1]
            if u > b[0] and i < len(k) - 2:
                continue
            span = b[0] - a[0]
            f = 1.0 if span <= 1e-6 else clamp01((u - a[0]) / span)
            return lerp(a[1], b[1], f), lerpf(a[2], b[2], f), lerpf(a[3], b[3], f)
        return k[-1][1], k[-1][2], k[-1][3]

    def dir_at_active(self, u):
        _, yaw, pitch = self.active_pose(u)
        return euler_forward(pitch, yaw)

    def base_at_active(self, u):
        return self.active_pose(u)[0]


# ---------------------------------------------------------------- SwingMotion frames

FIRST = dict(Centre=v(0.14, 0.00, 0.30), HalfLength=0.17, HalfHeight=0.17, Bulge=0.07, CockBeside=True,
             CockPoint=v(0.52, 0.24, 0.20), CockOffSide=v(-0.05, -0.42, 0.20), CockAbove=v(0.34, 0.44, 0.22),
             OffSideHighStart=v(-0.28, 0.10, 0.0), ThrustCock=v(0.36, -0.24, 0.10), ThrustEnd=v(0.10, -0.15, 0.64),
             ThrustCockOffSide=v(-0.26, -0.30, 0.14), ThrustEndOffSide=v(-0.18, -0.15, 0.62), BothHands=False,
             BothHandsOffset=v(0, 0, 0), ThrustDrop=0.0,
             CrossRaised=v(0.25, 0.13, 0.24), CrossRaisedOffSide=v(-0.33, 0.03, 0.18),
             CrossStart=v(0.16, 0.08, 0.40), CrossStartOffSide=v(-0.19, 0.10, 0.32), CrossChord=0.88, CrossDrive=0.24)
FIRST2 = dict(Centre=v(0.10, -0.02, 0.32), HalfLength=0.16, HalfHeight=0.16, Bulge=0.07, CockBeside=True,
              CockPoint=v(0.34, -0.36, 0.24), CockOffSide=v(-0.04, -0.42, 0.22), CockAbove=v(0.26, 0.44, 0.22),
              OffSideHighStart=v(0, 0, 0), ThrustCock=v(0.28, -0.26, 0.14), ThrustEnd=v(0.06, -0.17, 0.60),
              ThrustCockOffSide=v(0, 0, 0), ThrustEndOffSide=v(0, 0, 0), BothHands=True, BothHandsOffset=v(0, 0, 0),
              ThrustDrop=0.0, CrossChord=0.0)
CockBack, FollowThrough, CockAt, ThroughPart, TakeUpMotion, MinSweep, SwingThroughFrom, ThrustStart, ThrustTargetAt = \
    0.75, 0.5, 0.6, 0.4, 0.35, 0.35, 0.5, 0.22, 2.2
BH = dict(ThrustCock=v(0.12, -0.44, 0.16), ThrustEnd=v(0.04, -0.24, 0.52), ThrustBack=v(0.30, -0.42, 0.22),
          Raised=v(0.26, 0.00, 0.34), High=v(0.33, 0.08, 0.29), End=v(-0.24, -0.06, 0.42),
          RaisedOff=v(-0.13, -0.10, 0.46), HighOff=v(-0.19, -0.04, 0.42), AimAt=2.2, DropDrawn=0.60, DropStrike=0.15)


def both_hands(p, W, A, time, thrust, travel, inside, after):
    winding = time < W
    k = clamp01(time / W) if W > 0 else 1.0
    if thrust:
        line = norm(p.dir_at_active(0.5))
        hand = BH['ThrustCock'] if winding else lerp(BH['ThrustCock'], BH['ThrustEnd'], 1 - (1 - inside) ** 2)
        hand = lerp(hand, BH['ThrustBack'], smooth(0, 1, after))
        drop = BH['DropDrawn'] if winding else lerpf(BH['DropDrawn'], BH['DropStrike'], smooth(0, 1, inside * 2))
        return hand, norm(sub(add(mul(line, BH['AimAt']), (0, -drop, 0)), hand))
    side = -1.0 if travel[0] > 0.3 else 1.0
    falling = clamp01(-travel[1] * 1.4)
    ra, hi = (BH['Raised'], BH['High']) if side > 0 else (BH['RaisedOff'], BH['HighOff'])
    raised = (ra[0], ra[1] + 0.08 * falling, ra[2])
    high = (hi[0], hi[1] + 0.08 * falling, hi[2])
    end = (BH['End'][0] * side, BH['End'][1] - 0.30 * falling, BH['End'][2])
    if winding:
        hand = lerp(raised, high, smooth(0, 1, (k - 0.65) / 0.35))
        yaw, tilt = 115.0, 0.75
    else:
        hand = add(lerp(high, end, inside), (0, 0, 0.18 * math.sin(math.pi * inside)))
        yaw = lerpf(115.0, lerpf(-75.0, 40.0, falling), smooth(0, 1, inside))
        tilt = lerpf(0.75, lerpf(0.12, 0.70, falling), inside)
        hand = add(hand, mul((-0.04 * side, -0.05 - 0.30 * falling, 0.0), after))
        tilt -= 1.1 * falling * after
        yaw = yaw + (-60.0 - yaw) * clamp01(falling * after)
    r = math.radians(yaw)
    return hand, norm((math.sin(r) * side, tilt, math.cos(r)))


def try_sample(p, timing, time, F, chained=False):
    W, A, R = timing
    frm = p.dir_at_active(0.0)
    to = p.dir_at_active(1.0)
    across = (to[0] - frm[0], to[1] - frm[1])
    mag = math.hypot(*across)
    thrust = mag < MinSweep
    travel = (0.0, 0.0, 0.0) if thrust else (across[0] / mag, across[1] / mag, 0.0)
    if time < W:
        k = clamp01(time / W) if W > 0 else 1.0
        thrown = (k - CockAt) / (1 - CockAt)
        u = -CockBack * smooth(0, 1, k / CockAt) if k < CockAt else lerpf(-CockBack, 0.0, thrown * thrown)
    elif time <= W + A:
        u = clamp01((time - W) / A) if A > 0 else 1.0
    else:
        r = clamp01((time - W - A) / R) if R > 0 else 1.0
        through = clamp01(r / ThroughPart)
        u = 1 + FollowThrough * (1 - (1 - through) ** 2)
    inside = clamp01(u)
    before = max(0.0, -u) / CockBack
    after = max(0.0, u - 1) / FollowThrough
    if F['BothHands']:
        hand, blade = both_hands(p, W, A, time, thrust, travel, inside, after)
        return add(hand, F['BothHandsOffset']), blade, travel, 'both-hands'
    if thrust:
        k = clamp01(time / W) if W > 0 else 1.0
        thrown = clamp01((k - CockAt) / (1 - CockAt))
        if time < W:
            before = 1 - thrown * thrown
        mid_base = p.base_at_active(0.5)
        line = norm(p.dir_at_active(0.5))
        off = mid_base[0] < 0 and F['ThrustEndOffSide'] != (0, 0, 0)
        cock = F['ThrustCockOffSide'] if off else F['ThrustCock']
        end = add(F['ThrustEndOffSide'] if off else F['ThrustEnd'], mul((line[0], line[1], 0), 0.30))
        start = lerp(cock, end, ThrustStart)
        hand = lerp(start, cock, smooth(0, 1, before)) if u < 0 else lerp(start, end, 1 - (1 - inside) ** 2)
        hand = lerp(hand, start, after * 0.7)
        target = add(mul(line, ThrustTargetAt), (0, -F['ThrustDrop'], 0))
        blade = norm(add(sub(target, hand), (0, 0.25 * before, 0)))
        return hand, blade, travel, 'thrust'
    if p.cross_body and F.get('CrossChord', 0) > 0:
        hand, blade = cross_body(F, W, time, travel, p.off_side_start and travel[0] > 0.3, inside, after)
        return hand, blade, travel, 'cross'
    off_flat = max(0.0, travel[0]) * (1 - abs(travel[1]))
    downward = travel[1] < -0.5
    from_off = p.off_side_start and downward and travel[0] > 0.3 and F['OffSideHighStart'] != (0, 0, 0)
    centre = add(F['Centre'], mul((-0.10, -0.15, 0), off_flat))
    start = add(centre, F['OffSideHighStart']) if from_off else \
        add(sub(centre, mul(travel, F['HalfLength'])), (0, 0.09 * (1 - off_flat), 0))
    if downward and not from_off:
        start = (max(start[0], centre[0] - 0.03), start[1], start[2])
    start = (start[0], min(start[1], centre[1] + 0.12), start[2])
    end = add(add(centre, mul((travel[0] * 1.6, travel[1] * 0.8, 0), F['HalfLength'])), (0, -(0.30 - 0.18 * off_flat), 0))
    wait = F['CockOffSide'] if (travel[0] > 0.3 and not downward) else F['CockPoint']
    laid = norm((-0.6, 0.5, -0.3) if downward else (travel[0] * 0.9, 0.35, -0.2))
    back = norm(add(add(mul(travel, -1), (0, 0.45, 0)), (0, 0, 0.15)))
    thr = norm(add(add(mul(travel, 0.6), (0, -0.5, 0)), (0, 0, 0.6)))
    if chained or from_off:
        laid = back
    if time < W:
        k = clamp01(time / W) if W > 0 else 1.0
        thrown = clamp01((k - CockAt) / (1 - CockAt))
        hand = lerp(wait, start, thrown * thrown)
        blade = slerp(laid, back, smooth(0, 1, thrown * 1.6))
    else:
        hand = add(lerp(start, end, inside), (0, 0, F['Bulge'] * math.sin(math.pi * inside)))
        hand = (hand[0], lerpf(start[1], end[1], inside ** 1.6), hand[2])
        hand = add(hand, mul(add(mul(travel, 0.10), (0, -0.20, 0)), after))
        blade = slerp(back, thr, smooth(0, 1, (inside - SwingThroughFrom) / (1 - SwingThroughFrom)))
    return hand, blade, travel, 'cut'


CROSS_OVER_AT = 0.33


def cross_body(F, W, time, travel, off, inside, after):
    """SwingMotion.SampleCrossBody."""
    side = -1.0 if off else 1.0
    raised = F['CrossRaisedOffSide'] if off else F['CrossRaised']
    start = F['CrossStartOffSide'] if off else F['CrossStart']
    end = add(add(start, mul((travel[0], travel[1], 0), F['CrossChord'])), (0, 0, -0.06))
    rising = norm((0.20, 0.55, -0.80) if off else (-0.25, 0.95, -0.20))
    laid = norm((0.50, -0.08, -0.86) if off else (-0.88, 0.05, -0.47))
    back = norm((-0.06 * side, 0.20, -0.98))
    over = norm((0.60 * side, 0.78, 0.0))
    through = norm((travel[0] * 0.55, -0.55, 0.75))
    if time < W:
        k = clamp01(time / W) if W > 0 else 1.0
        thrown = clamp01((k - CockAt) / (1 - CockAt))
        blade = slerp(rising, laid, smooth(0, 1, k / CockAt)) if k < CockAt else slerp(laid, back, smooth(0, 1, thrown))
        return lerp(raised, start, thrown * thrown), blade
    hand = lerp(start, end, inside)
    hand = (hand[0], lerpf(start[1], end[1], inside ** 1.3), hand[2] + F['CrossDrive'] * math.sin(math.pi * inside))
    hand = add(hand, mul(add(add(mul(travel, 0.08), (0, -0.12, 0)), (0, 0, -0.15)), after))
    if inside < CROSS_OVER_AT:
        blade = slerp(back, over, smooth(0, 1, inside / CROSS_OVER_AT))
    else:
        q = (inside - CROSS_OVER_AT) / (1 - CROSS_OVER_AT)
        blade = slerp(over, through, 1 - (1 - q) ** 2)
    blade = slerp(blade, norm((travel[0] * 0.4, -0.8, 0.3)), 0.6 * after)
    return hand, blade


# ---------------------------------------------------------------- CutBlend over a chain

READY_HAND = v(0.25, -0.36, 0.52)
READY_BLADE = euler_forward(-28.0, -8.0)
STOWED = norm((0.3, -0.5, -0.8))
TAKE_UP, RETURN_DELAY, RETURN = 0.20, 0.06, 0.30
CHAIN_DETOUR, BOTH_DETOUR = v(0.30, -0.42, -0.04), v(0.04, -0.14, 0.0)


def chain(patterns, two_handed, hz=30.0, tail=0.6):
    """Play the patterns back to back (each starts when the previous one ends) and return to ready."""
    F = FIRST2 if two_handed else FIRST
    rows, t0, prev = [], 0.0, None
    hand_now, blade_now = READY_HAND, READY_BLADE
    for step, p in enumerate(patterns):
        timing = (p.windup, p.active, p.recovery)
        total = sum(timing)
        chained = prev is not None
        from_hand, from_blade = hand_now, blade_now
        n = int(round(total * hz))
        for i in range(n):
            tt = i / hz
            h, b, travel, kind = try_sample(p, timing, tt, F, chained)
            w = smooth(0, 1, (tt + 1 / hz) / TAKE_UP)
            hand = lerp(from_hand, h, w)
            if chained:
                hand = add(hand, mul(BOTH_DETOUR if two_handed else CHAIN_DETOUR, math.sin(math.pi * w)))
            if not chained or two_handed:
                blade = slerp(from_blade, b, w)
            else:
                blade = slerp(from_blade, STOWED, smooth(0, 1, w * 2)) if w < 0.5 else slerp(STOWED, b, smooth(0, 1, w * 2 - 1))
            phase = 'wind-up' if tt < p.windup else 'active' if tt <= p.windup + p.active else 'recovery'
            rows.append({'t': round(t0 + tt, 4), 'step': step, 'pattern': p.id, 'phase': phase, 'kind': kind,
                         'hand': hand, 'blade': blade})
            hand_now, blade_now = hand, blade
        t0 += n / hz
        prev = p
    last_h, last_b = hand_now, blade_now
    for i in range(int(round(tail * hz))):
        o = (i + 1) / hz
        back = smooth(0, 1, (o - RETURN_DELAY) / RETURN)
        rows.append({'t': round(t0 + i / hz, 4), 'step': len(patterns), 'pattern': 'return', 'phase': 'return',
                     'kind': '', 'hand': lerp(last_h, READY_HAND, back), 'blade': slerp(last_b, READY_BLADE, back)})
    return rows


def weapon_chain(weapon_asset):
    gm = guid_map()
    s = open(os.path.join(PROJ, 'Data', weapon_asset), encoding='utf-8').read()
    sp = re.search(r'\n  swingPatterns:\n((?:  - \{[^\n]*\n)+)', s).group(1)
    pats = [Pattern(gm[g]) for g in re.findall(r'guid: (\w+)', sp)]
    steps = [int(x) for x in re.findall(r'\n  - patternIndex: (\d+)', s)]
    two = re.search(r'\n  twoHanded: (\d)', s).group(1) == '1'
    rip = re.search(r'\n  riposteSwingPatterns: ([0-9a-f]*)', s)
    ripo = [int(rip.group(1)[i:i + 8][:2], 16) for i in range(0, len(rip.group(1)), 8)] if rip and rip.group(1) else []
    return pats, steps, two, ripo
