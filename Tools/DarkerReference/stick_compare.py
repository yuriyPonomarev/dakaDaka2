"""Compare two stick-skeleton tracks (reference = A, ours = B) and draw them.

usage: python stick_compare.py  (numpy and av live in the user site-packages: no -I)
       <a.json> <b.json> <out dir> [--label-a reference] [--label-b ours]
       [--times ta:tb,ta:tb,...  |  --map linear] [--scale height|none] [--tol-cm 5] [--tol-deg 10] [--snap 0.5,1.2]
       [--no-video]

Track schema (written by player_bones.py; our Unity exporter must write the SAME schema):
  {"source": str, "clip": str, "hz": 30, "length": s, "frame": "body frame: origin on the ground under the pelvis at
   t=0, x right, y up, z ahead; centimetres", "joints": [names],
   "frames": [{"t": s, "p": [[x,y,z] per joint], "axes": {bone: {"fwd": [..], "up": [..]}} (optional),
               "weapon": {"grip": [..], "tip": [..], ...} (optional)}],
   "weapon_lines": [[point, point, ...], ...] (optional; default [["grip","tip"]]), "sections": [...], "marks": [...]}
Joints may be a subset; only joints present in both tracks are compared. --ankle-rest A:B raises B's foot and ball joints
by A-B cm (the two rigs' ankle bones sit at different heights on the same ankle; the shift is recorded in the report). "axes" bones used: pelvis, spine_03, head.

Alignment: frames are matched by time (A's frame times; B sampled by linear interpolation, last frame held). --times gives a
piecewise-linear map from A time to B time ("0:0,1.2:1.0,2:1.8"; beyond the ends B time advances 1:1); --map linear
stretches B's whole length onto A's. The pelvis of both tracks is moved to the same horizontal spot at t=0 (the body-frame
origin already does this); --scale height (default none) scales B about the origin so its standing height (head above the
ground at t=0) equals A's.

Outputs: <out dir>/<a>_vs_<b>.mp4 (30 fps H.264, 1600x900), .json and .md. Per joint: mean and max distance (cm) over the
clip and the time of the max; per angle (elbow, knee, shoulder elevation, hip flexion, trunk / pelvis / head yaw and pitch)
the same in degrees. MATCH = max below tolerance (5 cm; angles 10 deg); the clip verdict MATCH needs every key joint (hands,
elbows, knees, feet, head) to match. Overlay colours: A cyan, B orange (left limbs lighter), red lines = the three worst joints.
In the front view the figure's own right is on the screen's left (we look at its face); the side view looks at the figure's
right side with the figure facing right; the top view has the figure facing up the screen.
"""
import argparse
import json
import math
import os
import struct
import sys
import zlib

import numpy as np

KEY_JOINTS = ['hand_l', 'hand_r', 'lowerarm_l', 'lowerarm_r', 'calf_l', 'calf_r', 'foot_l', 'foot_r', 'head']
BONES = [('pelvis', 'spine_01'), ('spine_01', 'spine_02'), ('spine_02', 'spine_03'), ('spine_03', 'neck_01'),
         ('neck_01', 'head'),
         ('spine_03', 'clavicle_l'), ('clavicle_l', 'upperarm_l'), ('upperarm_l', 'lowerarm_l'), ('lowerarm_l', 'hand_l'),
         ('spine_03', 'clavicle_r'), ('clavicle_r', 'upperarm_r'), ('upperarm_r', 'lowerarm_r'), ('lowerarm_r', 'hand_r'),
         ('pelvis', 'thigh_l'), ('thigh_l', 'calf_l'), ('calf_l', 'foot_l'), ('foot_l', 'ball_l'),
         ('pelvis', 'thigh_r'), ('thigh_r', 'calf_r'), ('calf_r', 'foot_r'), ('foot_r', 'ball_r')]
COL_A = np.array([70, 190, 255], np.float32)
COL_B = np.array([255, 140, 40], np.float32)
BG = np.array([22, 24, 30], np.float32)
W, H = 1600, 900
HEAD_H = 76

# ---------------------------------------------------------------------------------------------- 5x7 font
_G = {
    '0': '.###./#...#/#..##/#.#.#/##..#/#...#/.###.', '1': '..#../.##../..#../..#../..#../..#../.###.',
    '2': '.###./#...#/....#/...#./..#../.#.../#####', '3': '####./....#/....#/.###./....#/....#/####.',
    '4': '...#./..##./.#.#./#..#./#####/...#./...#.', '5': '#####/#..../####./....#/....#/#...#/.###.',
    '6': '..##./.#.../#..../####./#...#/#...#/.###.', '7': '#####/....#/...#./..#../.#.../.#.../.#...',
    '8': '.###./#...#/#...#/.###./#...#/#...#/.###.', '9': '.###./#...#/#...#/.####/....#/...#./.##..',
    'A': '.###./#...#/#...#/#####/#...#/#...#/#...#', 'B': '####./#...#/#...#/####./#...#/#...#/####.',
    'C': '.###./#...#/#..../#..../#..../#...#/.###.', 'D': '####./#...#/#...#/#...#/#...#/#...#/####.',
    'E': '#####/#..../#..../####./#..../#..../#####', 'F': '#####/#..../#..../####./#..../#..../#....',
    'G': '.###./#...#/#..../#.###/#...#/#...#/.####', 'H': '#...#/#...#/#...#/#####/#...#/#...#/#...#',
    'I': '.###./..#../..#../..#../..#../..#../.###.', 'J': '..###/...#./...#./...#./...#./#..#./.##..',
    'K': '#...#/#..#./#.#../##.../#.#../#..#./#...#', 'L': '#..../#..../#..../#..../#..../#..../#####',
    'M': '#...#/##.##/#.#.#/#.#.#/#...#/#...#/#...#', 'N': '#...#/##..#/#.#.#/#..##/#...#/#...#/#...#',
    'O': '.###./#...#/#...#/#...#/#...#/#...#/.###.', 'P': '####./#...#/#...#/####./#..../#..../#....',
    'Q': '.###./#...#/#...#/#...#/#.#.#/#..#./.##.#', 'R': '####./#...#/#...#/####./#.#../#..#./#...#',
    'S': '.####/#..../#..../.###./....#/....#/####.', 'T': '#####/..#../..#../..#../..#../..#../..#..',
    'U': '#...#/#...#/#...#/#...#/#...#/#...#/.###.', 'V': '#...#/#...#/#...#/#...#/#...#/.#.#./..#..',
    'W': '#...#/#...#/#...#/#.#.#/#.#.#/##.##/#...#', 'X': '#...#/#...#/.#.#./..#../.#.#./#...#/#...#',
    'Y': '#...#/#...#/.#.#./..#../..#../..#../..#..', 'Z': '#####/....#/...#./..#../.#.../#..../#####',
    '.': '...../...../...../...../...../.##../.##..', ',': '...../...../...../...../.##../..#../.#...',
    ':': '...../.##../.##../...../.##../.##../.....', '-': '...../...../...../#####/...../...../.....',
    '_': '...../...../...../...../...../...../#####', '/': '....#/....#/...#./..#../.#.../#..../#....',
    '+': '...../..#../..#../#####/..#../..#../.....', '(': '...#./..#../.#.../.#.../.#.../..#../...#.',
    ')': '.#.../..#../...#./...#./...#./..#../.#...', '=': '...../...../#####/...../#####/...../.....',
    '%': '##..#/##..#/...#./..#../.#.../#..##/#..##', "'": '..#../..#../.#.../...../...../...../.....',
    '>': '#..../.#.../..#../...#./..#../.#.../#....', '<': '....#/...#./..#../.#.../..#../...#./....#',
    '|': '..#../..#../..#../..#../..#../..#../..#..', '?': '.###./#...#/....#/...#./..#../...../..#..',
    ' ': '...../...../...../...../...../...../.....',
}
FONT = {c: np.array([[ch == '#' for ch in row] for row in g.split('/')], bool) for c, g in _G.items()}


def text(img, x, y, s, col, scale=2):
    """Draw s (upper-cased; unknown characters become '?') at pixel x, y (top-left) with the 5x7 font."""
    col = np.asarray(col, np.float32)
    for ch in s.upper():
        g = FONT.get(ch, FONT['?'])
        if 0 <= x and x + 5 * scale <= img.shape[1] and 0 <= y and y + 7 * scale <= img.shape[0]:
            m = np.kron(g, np.ones((scale, scale), bool))
            img[y:y + 7 * scale, x:x + 5 * scale][m] = col
        x += 6 * scale


def text_width(s, scale=2):
    return 6 * scale * len(s)


# ---------------------------------------------------------------------------------------------- raster
def line(img, clip, p0, p1, w, col, alpha=1.0):
    """Anti-aliased thick line (or dot when p0 == p1) clipped to clip=(x0, y0, x1, y1)."""
    x0, y0, x1, y1 = clip
    r = w / 2 + 1.5
    minx = max(x0, int(math.floor(min(p0[0], p1[0]) - r)))
    maxx = min(x1, int(math.ceil(max(p0[0], p1[0]) + r)))
    miny = max(y0, int(math.floor(min(p0[1], p1[1]) - r)))
    maxy = min(y1, int(math.ceil(max(p0[1], p1[1]) + r)))
    if minx >= maxx or miny >= maxy:
        return
    xs = np.arange(minx, maxx, dtype=np.float32)[None, :] + 0.5
    ys = np.arange(miny, maxy, dtype=np.float32)[:, None] + 0.5
    dx, dy = p1[0] - p0[0], p1[1] - p0[1]
    l2 = dx * dx + dy * dy
    if l2 < 1e-6:
        dist = np.hypot(xs - p0[0], ys - p0[1])
    else:
        t = np.clip(((xs - p0[0]) * dx + (ys - p0[1]) * dy) / l2, 0.0, 1.0)
        dist = np.hypot(xs - (p0[0] + t * dx), ys - (p0[1] + t * dy))
    cov = (np.clip(w / 2 + 0.5 - dist, 0.0, 1.0) * alpha)[..., None]
    reg = img[miny:maxy, minx:maxx]
    reg[:] = reg * (1.0 - cov) + np.asarray(col, np.float32) * cov


def rect_line(img, x0, y0, x1, y1, col):
    img[y0:y1, x0:x1] = col


def write_png(path, arr):
    arr = np.ascontiguousarray(arr.astype(np.uint8))
    h, w, _ = arr.shape
    raw = b''.join(b'\x00' + arr[y].tobytes() for y in range(h))

    def chunk(tag, data):
        c = struct.pack('>I', len(data)) + tag + data
        return c + struct.pack('>I', zlib.crc32(tag + data) & 0xffffffff)

    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0)) +
                chunk(b'IDAT', zlib.compress(raw, 6)) + chunk(b'IEND', b''))


# ---------------------------------------------------------------------------------------------- tracks
class Track:
    def __init__(self, path, label):
        with open(path, encoding='utf-8') as f:
            d = json.load(f)
        self.path, self.label, self.d = path, label, d
        self.clip = d.get('clip') or os.path.splitext(os.path.basename(path))[0]
        self.joints = d['joints']
        fr = d['frames']
        self.t = np.array([f['t'] for f in fr], np.float64)
        self.P = np.array([f['p'] for f in fr], np.float64)  # (N, J, 3)
        self.length = float(d.get('length') or self.t[-1])
        self.axes = {}
        names = set(fr[0].get('axes', {}))
        for n in names:
            if all(n in f.get('axes', {}) for f in fr):
                self.axes[n] = np.array([[f['axes'][n]['fwd'], f['axes'][n]['up']] for f in fr], np.float64)
        self.weapon = {}
        for k in (fr[0].get('weapon') or {}):
            if k == 'blade_dir':
                continue
            if all(k in (f.get('weapon') or {}) for f in fr):
                self.weapon[k] = np.array([f['weapon'][k] for f in fr], np.float64)
        self.lines = d.get('weapon_lines') or ([['grip', 'tip']] if 'tip' in self.weapon else [])
        self.ix = {n: i for i, n in enumerate(self.joints)}

    def height(self):
        return float(self.P[0, self.ix['head'], 1])


class Sampled:
    """A track sampled at given times, aligned and scaled."""

    def __init__(self, tr, tb, origin_xz, scale):
        tb = np.clip(tb, tr.t[0], tr.t[-1])
        f = np.interp(tb, tr.t, np.arange(len(tr.t)))
        i0 = np.minimum(np.floor(f).astype(int), len(tr.t) - 2) if len(tr.t) > 1 else np.zeros(len(tb), int)
        a = (f - i0)[:, None] if len(tr.t) > 1 else np.zeros((len(tb), 1))
        i1 = np.minimum(i0 + 1, len(tr.t) - 1)
        lerp = lambda arr: arr[i0] * (1 - a.reshape((-1,) + (1,) * (arr.ndim - 1))) + arr[i1] * a.reshape((-1,) + (1,) * (arr.ndim - 1))
        off = np.array([origin_xz[0], 0.0, origin_xz[1]])
        self.joints, self.ix = tr.joints, tr.ix
        self.P = (lerp(tr.P) - off) * scale
        self.weapon = {k: (lerp(v) - off) * scale for k, v in tr.weapon.items()}
        self.axes = {}
        for k, v in tr.axes.items():
            x = lerp(v)
            self.axes[k] = x / np.maximum(np.linalg.norm(x, axis=2, keepdims=True), 1e-9)
        self.lines = tr.lines
        self.tb = tb


def parse_times(spec):
    pairs = [tuple(float(x) for x in p.split(':')) for p in spec.split(',') if p.strip()]
    pairs.sort()
    return np.array([p[0] for p in pairs]), np.array([p[1] for p in pairs])


def map_times(ta, spec, a, b, mode):
    if spec:
        xa, xb = parse_times(spec)
        tb = np.interp(ta, xa, xb)
        tb = np.where(ta < xa[0], xb[0] + (ta - xa[0]), tb)
        return np.where(ta > xa[-1], xb[-1] + (ta - xa[-1]), tb)
    if mode == 'linear':
        return ta * (b.length / max(a.length, 1e-9))
    return ta.copy()


# ---------------------------------------------------------------------------------------------- angles
def ang(u, v):
    """Angle in degrees between vectors (N,3)."""
    c = np.sum(u * v, axis=1) / np.maximum(np.linalg.norm(u, axis=1) * np.linalg.norm(v, axis=1), 1e-9)
    return np.degrees(np.arccos(np.clip(c, -1, 1)))


def angles(s):
    out = {}
    P, ix = s.P, s.ix
    have = lambda *n: all(x in ix for x in n)
    down = np.tile(np.array([0.0, -1.0, 0.0]), (len(P), 1))
    for side in ('l', 'r'):
        n = lambda b: '%s_%s' % (b, side)
        if have(n('upperarm'), n('lowerarm'), n('hand')):
            u, e, h = P[:, ix[n('upperarm')]], P[:, ix[n('lowerarm')]], P[:, ix[n('hand')]]
            out['elbow_' + side] = ang(u - e, h - e)
            out['shoulder_elev_' + side] = ang(e - u, down)
        if have(n('thigh'), n('calf'), n('foot')):
            t, c, f = P[:, ix[n('thigh')]], P[:, ix[n('calf')]], P[:, ix[n('foot')]]
            out['knee_' + side] = ang(t - c, f - c)
            d = c - t
            out['hip_flex_' + side] = np.degrees(np.arctan2(d[:, 2], -d[:, 1]))
    for bone, name in (('spine_03', 'trunk'), ('pelvis', 'pelvis'), ('head', 'head')):
        if bone in s.axes:
            f = s.axes[bone][:, 0]
            out[name + '_yaw'] = np.degrees(np.arctan2(f[:, 0], f[:, 2]))
            out[name + '_pitch'] = np.degrees(np.arctan2(f[:, 1], np.hypot(f[:, 0], f[:, 2])))
    return out


def wrap(d):
    return (d + 180.0) % 360.0 - 180.0


# ---------------------------------------------------------------------------------------------- drawing
class Panel:
    def __init__(self, view, rect, title, tracks, ox_frac, oy_frac, scale):
        self.view, self.rect, self.title, self.tracks = view, rect, title, tracks
        x0, y0, x1, y1 = rect
        self.ox = x0 + (x1 - x0) * ox_frac
        self.oy = y0 + (y1 - y0) * oy_frac
        self.scale = scale

    def to_screen(self, p):
        """p: (..., 3) body-frame -> (..., 2) pixels."""
        x, y, z = p[..., 0], p[..., 1], p[..., 2]
        if self.view == 'front':
            return np.stack([self.ox - x * self.scale, self.oy - y * self.scale], -1)
        if self.view == 'side':
            return np.stack([self.ox + z * self.scale, self.oy - y * self.scale], -1)
        return np.stack([self.ox + x * self.scale, self.oy - z * self.scale], -1)


def build_background(panels):
    img = np.empty((H, W, 3), np.float32)
    img[:] = BG
    g1, g2, g3 = np.array([32, 35, 43], np.float32), np.array([46, 50, 62], np.float32), np.array([70, 76, 92], np.float32)
    for p in panels:
        x0, y0, x1, y1 = p.rect
        lo = [(-(p.ox - x0) / p.scale), ((x1 - p.ox) / p.scale)]
        if p.view == 'front':
            ax = (-(x1 - p.ox) / p.scale, (p.ox - x0) / p.scale)  # body x range (mirrored)
        else:
            ax = ((x0 - p.ox) / p.scale, (x1 - p.ox) / p.scale)
        vy = (-(y1 - p.oy) / p.scale, (p.oy - y0) / p.scale)  # body y range (vertical) for front/side
        for v in range(int(math.floor(ax[0] / 10)) * 10, int(math.ceil(ax[1] / 10)) * 10 + 1, 10):
            if p.view == 'front':
                sx = int(round(p.ox - v * p.scale))
            else:
                sx = int(round(p.ox + v * p.scale))
            if x0 <= sx < x1:
                rect_line(img, sx, y0, sx + 1, y1, g3 if v == 0 else g2 if v % 50 == 0 else g1)
        if p.view == 'top':
            for v in range(int(math.floor(-(y1 - p.oy) / p.scale / 10)) * 10, int(math.ceil((p.oy - y0) / p.scale / 10)) * 10 + 1, 10):
                sy = int(round(p.oy - v * p.scale))
                if y0 <= sy < y1:
                    rect_line(img, x0, sy, x1, sy + 1, g3 if v == 0 else g2 if v % 50 == 0 else g1)
        else:
            for v in range(int(math.floor(vy[0] / 10)) * 10, int(math.ceil(vy[1] / 10)) * 10 + 1, 10):
                sy = int(round(p.oy - v * p.scale))
                if y0 <= sy < y1:
                    rect_line(img, x0, sy, x1, sy + 1, g2 if v % 50 == 0 else g1)
            gy = int(round(p.oy))
            if y0 <= gy < y1:
                rect_line(img, x0, gy - 1, x1, gy + 2, np.array([150, 150, 165], np.float32))
            for v in (100, 200):
                sy = int(round(p.oy - v * p.scale))
                if y0 + 24 <= sy - 8 < y1:
                    text(img, x0 + 4, sy - 9, '%d' % v, (120, 126, 145), 1)
        rect_line(img, x0, y0, x1, y0 + 1, g3)
        rect_line(img, x0, y1 - 1, x1, y1, g3)
        rect_line(img, x0, y0, x0 + 1, y1, g3)
        rect_line(img, x1 - 1, y0, x1, y1, g3)
        text(img, x0 + 6, y0 + 5, p.title, (225, 228, 235), 2)
        note = {'front': 'R<  >L', 'side': 'FWD >', 'top': 'FWD UP'}[p.view]
        text(img, x1 - text_width(note, 1) - 6, y0 + 8, note, (150, 156, 175), 1)
    return img


def tint(col, left):
    return col + (255 - col) * 0.45 if left else col


def draw_track(img, panel, s, k, col, alpha=0.95):
    clip = panel.rect
    P = panel.to_screen(s.P[k])
    for a, b in BONES:
        if a in s.ix and b in s.ix:
            left = a.endswith('_l') or b.endswith('_l')
            line(img, clip, P[s.ix[a]], P[s.ix[b]], 3.0, tint(col, left), alpha)
    for n, i in s.ix.items():
        line(img, clip, P[i], P[i], 6.5 if n == 'head' else 3.2 if n == 'eye' else 5.0,
             np.array([255, 255, 255], np.float32) * 0.85 + col * 0.15 if n == 'eye' else col, alpha)
    W_ = {n: panel.to_screen(v[k]) for n, v in s.weapon.items()}
    for ln in s.lines:
        pts = [W_[n] for n in ln if n in W_]
        for a, b in zip(pts[:-1], pts[1:]):
            line(img, clip, a, b, 5.0 if ('tip' in ln or 'front' in ln) else 3.0, col * 0.7 + 255 * 0.3, alpha)


def draw_worst(img, panel, sa, sb, k, worst):
    for j in worst:
        a = panel.to_screen(sa.P[k, sa.ix[j]])
        b = panel.to_screen(sb.P[k, sb.ix[j]])
        line(img, panel.rect, a, b, 1.6, np.array([255, 60, 70], np.float32), 0.95)


def make_panels(a_name, b_name, la, lb):
    half = W // 3
    row1_y0, row1_y1 = HEAD_H, HEAD_H + 410
    row2_y0, row2_y1 = row1_y1, H
    sc = 1.65
    p = [Panel('front', (0, row1_y0, half, row1_y1), 'OVERLAY FRONT', 'AB', 0.5, 0.93, sc),
         Panel('side', (half, row1_y0, 2 * half, row1_y1), 'OVERLAY SIDE', 'AB', 0.36, 0.93, sc),
         Panel('top', (2 * half, row1_y0, W, row1_y1), 'OVERLAY TOP', 'AB', 0.5, 0.62, 1.55)]
    q = W // 4
    p += [Panel('front', (0, row2_y0, q, row2_y1), '%s FRONT' % la.upper(), 'A', 0.5, 0.925, sc * 0.92),
          Panel('side', (q, row2_y0, 2 * q, row2_y1), '%s SIDE' % la.upper(), 'A', 0.32, 0.925, sc * 0.92),
          Panel('front', (2 * q, row2_y0, 3 * q, row2_y1), '%s FRONT' % lb.upper(), 'B', 0.5, 0.925, sc * 0.92),
          Panel('side', (3 * q, row2_y0, W, row2_y1), '%s SIDE' % lb.upper(), 'B', 0.32, 0.925, sc * 0.92)]
    return p


def render(sa, sb, ta, tb, a, b, la, lb, worst_per_frame, out_mp4, snaps, snap_dir, base, video=True):
    panels = make_panels(a.clip, b.clip, la, lb)
    bg = build_background(panels)
    container = stream = None
    if video:
        import av
        container = av.open(out_mp4, 'w')
        stream = container.add_stream('libx264', rate=30)
        stream.width, stream.height, stream.pix_fmt = W, H, 'yuv420p'
        stream.options = {'crf': '18', 'preset': 'veryfast'}
    snap_idx = {}
    for t in snaps:
        snap_idx[int(np.argmin(np.abs(ta - t)))] = t
    n = len(ta)
    for k in range(n):
        img = bg.copy()
        for p in panels:
            if 'A' in p.tracks:
                draw_track(img, p, sa, k, COL_A)
            if 'B' in p.tracks:
                draw_track(img, p, sb, k, COL_B)
            if p.tracks == 'AB':
                draw_worst(img, p, sa, sb, k, [w[0] for w in worst_per_frame[k]])
        text(img, 8, 6, '%s: %s' % (la, a.clip), tuple(COL_A), 2)
        text(img, 8 + text_width('%s: %s' % (la, a.clip), 2) + 24, 6, '%s: %s' % (lb, b.clip), tuple(COL_B), 2)
        text(img, 8, 26, 'T %.2f S (A) / %.2f S (B)   FRAME %d/%d' % (ta[k], tb[k], k + 1, n), (225, 228, 235), 2)
        w = '   '.join('%s %.1f' % (j.upper(), d) for j, d in worst_per_frame[k])
        text(img, 8, 48, 'WORST 3 (CM): ' + w, (255, 110, 120), 2)
        arr = np.clip(img, 0, 255).astype(np.uint8)
        if k in snap_idx:
            write_png(os.path.join(snap_dir, '%s_t%.2f.png' % (base, ta[k])), arr)
        if video:
            frame = av.VideoFrame.from_ndarray(arr, format='rgb24')
            for pkt in stream.encode(frame):
                container.mux(pkt)
    if video:
        for pkt in stream.encode():
            container.mux(pkt)
        container.close()


# ---------------------------------------------------------------------------------------------- main
def stat(err, ta):
    k = int(np.argmax(err))
    return {'mean': round(float(err.mean()), 2), 'max': round(float(err.max()), 2), 'max_t': round(float(ta[k]), 3),
            'max_frame': k}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('a')
    ap.add_argument('b')
    ap.add_argument('out')
    ap.add_argument('--label-a', default='reference')
    ap.add_argument('--label-b', default='ours')
    ap.add_argument('--times', default=None)
    ap.add_argument('--map', default=None, help='"linear" stretches B onto A; or a --times style list')
    ap.add_argument('--scale', default='none', choices=['height', 'none'])
    ap.add_argument('--align', default='pelvis', choices=['pelvis', 'root'],
                    help="root: put both tracks' roots (the body's place on the ground) on the same spot instead of the t=0 pelvis")
    ap.add_argument('--ankle-rest', default='',
                    help="A:B rest heights (cm) of the two rigs' ankle (foot) bones above the ground; B's foot and ball joints "
                         "are raised by A-B, so a rig whose foot bone sits lower on the same ankle is not counted as a motion "
                         "difference (ours: 14.0:7.4)")
    ap.add_argument('--tol-cm', type=float, default=5.0)
    ap.add_argument('--tol-deg', type=float, default=10.0)
    ap.add_argument('--snap', default='', help='comma separated A times to also save as PNG stills')
    ap.add_argument('--no-video', action='store_true')
    args = ap.parse_args()

    a, b = Track(args.a, args.label_a), Track(args.b, args.label_b)
    spec = args.times or (args.map if args.map and args.map != 'linear' else None)
    mode = 'linear' if args.map == 'linear' else 'same'
    ta = a.t.copy()
    tb = map_times(ta, spec, a, b, mode)
    scale = 1.0
    if args.scale == 'height':
        scale = a.height() / b.height()
    ia, ib = a.ix['pelvis'], b.ix['pelvis']
    if args.align == 'root':
        if 'root' not in a.d or 'root' not in b.d:
            sys.exit('--align root needs a "root" in both tracks')
        sa = Sampled(a, ta, (a.d['root'][0], a.d['root'][2]), 1.0)
        sb = Sampled(b, tb, (b.d['root'][0], b.d['root'][2]), scale)
    else:
        sa = Sampled(a, ta, (a.P[0, ia, 0], a.P[0, ia, 2]), 1.0)
        sb = Sampled(b, tb, (b.P[0, ib, 0], b.P[0, ib, 2]), scale)

    ankle_shift = 0.0
    if args.ankle_rest:
        ra, rb = (float(x) for x in args.ankle_rest.split(':'))
        ankle_shift = ra - rb
        for j in ('foot_l', 'foot_r', 'ball_l', 'ball_r'):
            if j in b.ix:
                sb.P[:, b.ix[j], 1] += ankle_shift

    common = [j for j in a.joints if j in b.ix]
    jerr = {j: np.linalg.norm(sa.P[:, a.ix[j]] - sb.P[:, b.ix[j]], axis=1) for j in common}
    joints = {}
    for j in common:
        st = stat(jerr[j], ta)
        st['status'] = 'MATCH' if st['max'] <= args.tol_cm else 'DIFF'
        st['key'] = j in KEY_JOINTS
        joints[j] = st
    wkeys = [k for k in sa.weapon if k in sb.weapon]
    weapon = {}
    for k in wkeys:
        e = np.linalg.norm(sa.weapon[k] - sb.weapon[k], axis=1)
        st = stat(e, ta)
        st['status'] = 'MATCH' if st['max'] <= args.tol_cm else 'DIFF'
        weapon[k] = st
    aa, ab = angles(sa), angles(sb)
    angs = {}
    for k in aa:
        if k in ab:
            d = aa[k] - ab[k]
            e = np.abs(wrap(d)) if k.endswith('yaw') else np.abs(d)
            st = stat(e, ta)
            st['signed_mean'] = round(float(np.mean(wrap(d) if k.endswith('yaw') else d)), 2)
            st['status'] = 'MATCH' if st['max'] <= args.tol_deg else 'DIFF'
            angs[k] = st
    key_bad = [j for j in KEY_JOINTS if j in joints and joints[j]['status'] == 'DIFF']
    verdict = 'MATCH' if not key_bad else 'DIFF'
    held = int(np.sum(tb > b.t[-1] + 1e-6))

    base = '%s_vs_%s' % (os.path.splitext(os.path.basename(args.a))[0], os.path.splitext(os.path.basename(args.b))[0])
    if os.path.splitext(os.path.basename(args.a))[0] == os.path.splitext(os.path.basename(args.b))[0]:
        base = '%s_%s_vs_%s' % (os.path.splitext(os.path.basename(args.a))[0], args.label_a, args.label_b)
    os.makedirs(args.out, exist_ok=True)
    report = {'a': {'path': args.a, 'clip': a.clip, 'label': args.label_a, 'length': a.length, 'frames': len(a.t)},
              'b': {'path': args.b, 'clip': b.clip, 'label': args.label_b, 'length': b.length, 'frames': len(b.t)},
              'options': {'align': args.align, 'scale': args.scale, 'ankle_shift_cm': ankle_shift, 'scale_factor': round(scale, 4), 'times': spec, 'map': args.map,
                          'tol_cm': args.tol_cm, 'tol_deg': args.tol_deg},
              'compared_frames': int(len(ta)), 'b_held_frames': held, 'verdict': verdict, 'key_joints_diff': key_bad,
              'joints': joints, 'weapon': weapon, 'angles': angs}
    with open(os.path.join(args.out, base + '.json'), 'w', encoding='utf-8') as f:
        json.dump(report, f, indent=1)
    with open(os.path.join(args.out, base + '.md'), 'w', encoding='utf-8') as f:
        f.write(markdown(report))
    print('%s vs %s: %s (%d frames%s)' % (a.clip, b.clip, verdict, len(ta), ', B held %d' % held if held else ''))
    for j in common:
        st = joints[j]
        print('  %-11s %-5s mean %6.2f max %6.2f cm at %.2f s%s' % (j, st['status'], st['mean'], st['max'], st['max_t'],
                                                                   '  [key]' if st['key'] else ''))
    for k, st in weapon.items():
        print('  weapon %-9s %-5s mean %6.2f max %6.2f cm at %.2f s' % (k, st['status'], st['mean'], st['max'], st['max_t']))
    for k, st in angs.items():
        print('  angle %-16s %-5s mean %6.2f max %6.2f deg at %.2f s' % (k, st['status'], st['mean'], st['max'], st['max_t']))

    # worst 3 joints per frame, then the picture
    allj = [j for j in common]
    E = np.stack([jerr[j] for j in allj], axis=1)
    worst = []
    for k in range(len(ta)):
        o = np.argsort(-E[k])[:3]
        worst.append([(allj[i], float(E[k, i])) for i in o])
    snaps = [float(x) for x in args.snap.split(',') if x.strip()]
    render(sa, sb, ta, tb, a, b, args.label_a, args.label_b, worst, os.path.join(args.out, base + '.mp4'), snaps, args.out,
           base, video=not args.no_video)
    print('wrote %s.{mp4,json,md} in %s' % (base, args.out))


def markdown(r):
    L = ['# %s (%s) vs %s (%s): %s' % (r['a']['clip'], r['a']['label'], r['b']['clip'], r['b']['label'], r['verdict']), '',
         'A: %s (%.2f s, %d frames). B: %s (%.2f s, %d frames). Compared %d frames at A times; B held for %d. Scale: %s (x%s); '
         'time map: %s. Tolerance %g cm / %g deg; MATCH needs every key joint (hands, elbows = lowerarm, knees = calf, feet, '
         'head) within tolerance.' % (r['a']['path'], r['a']['length'], r['a']['frames'], r['b']['path'], r['b']['length'],
                                      r['b']['frames'], r['compared_frames'], r['b_held_frames'], r['options']['scale'],
                                      r['options']['scale_factor'], r['options']['times'] or r['options']['map'] or 'same t',
                                      r['options']['tol_cm'], r['options']['tol_deg']), '']
    if r['key_joints_diff']:
        L += ['Key joints that DIFF: ' + ', '.join(r['key_joints_diff']), '']
    L += ['## Joints (cm)', '', '| joint | key | status | mean | max | max at t (s) |', '|---|---|---|---|---|---|']
    for j, s in r['joints'].items():
        L.append('| %s | %s | %s | %.2f | %.2f | %.2f |' % (j, 'yes' if s['key'] else '', s['status'], s['mean'], s['max'], s['max_t']))
    if r['weapon']:
        L += ['', '## Weapon points (cm)', '', '| point | status | mean | max | max at t (s) |', '|---|---|---|---|---|']
        for j, s in r['weapon'].items():
            L.append('| %s | %s | %.2f | %.2f | %.2f |' % (j, s['status'], s['mean'], s['max'], s['max_t']))
    if r['angles']:
        L += ['', '## Angles (deg)', '', '| angle | status | mean | max | max at t (s) | mean signed A-B |', '|---|---|---|---|---|---|']
        for j, s in r['angles'].items():
            L.append('| %s | %s | %.2f | %.2f | %.2f | %.2f |' % (j, s['status'], s['mean'], s['max'], s['max_t'], s['signed_mean']))
    return '\n'.join(L) + '\n'


if __name__ == '__main__':
    main()
