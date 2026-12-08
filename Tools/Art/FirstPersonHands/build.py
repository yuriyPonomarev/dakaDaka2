"""First-person forearms and hands with three glove sets (plate gauntlets, fingerless leather, mage velvet).

Run headless:
  Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/FirstPersonHands/build.py

Writes SourceArt/Original/FirstPersonHands/FirstPersonHands.{blend,fbx,glb,json}.

Layout (Blender, metres): both arms point along +Y, palms down (-Z), backs of the hands up (+Z).
The right wrist joint sits at (+ARM_X, 0, 0), the left at (-ARM_X, 0, 0). Bones use Unity humanoid names.
Anatomy is modelled for the right hand in a wrist-local frame and mirrored for the left hand.
"""
import bpy, bmesh, math, json, os, random, sys
from mathutils import Vector as V, Matrix
from mathutils.bvhtree import BVHTree
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / 'SourceArt' / 'Original' / 'FirstPersonHands'
ARM_X = 0.18
HAND_FACES = 760          # QuadriFlow quads for one forearm + hand
VOXEL = 0.0011

# --------------------------------------------------------------------------- helpers

def clear():
    # Never use read_factory_settings: it wipes the user's extension wheels on this machine.
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    for block in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.actions, bpy.data.collections):
        for item in list(block):
            block.remove(item)


def smoothstep(a, b, x):
    if x <= a: return 0.0
    if x >= b: return 1.0
    t = (x - a) / (b - a)
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


def frame(d, roll=0.0, up=V((0, 0, 1))):
    """Lateral x and dorsal z for a segment direction d (right hand: x points to the little finger)."""
    d = d.normalized()
    x = d.cross(up)
    if x.length < 1e-6:
        x = V((1, 0, 0))
    x.normalize()
    z = x.cross(d).normalized()
    if roll:
        R = Matrix.Rotation(roll, 3, d)
        x, z = R @ x, R @ z
    return x, z


def rot_z(v, deg):
    return Matrix.Rotation(math.radians(deg), 3, 'Z') @ v


def section(c, x, z, rx, rz, n, N, phase=0.0):
    pts = []
    e = 2.0 / n
    for k in range(N):
        a = 2 * math.pi * k / N + phase
        ca, sa = math.cos(a), math.sin(a)
        px = math.copysign(abs(sa) ** e, sa) * rx
        pz = math.copysign(abs(ca) ** e, ca) * rz
        pts.append(c + x * px + z * pz)
    return pts


CURRENT_MATS = []


def slots(ob):
    """Give a part the material list of the set being built, so joins keep per-face materials."""
    if CURRENT_MATS and len(ob.data.materials) == 0:
        for m in CURRENT_MATS:
            ob.data.materials.append(m)


def new_object(name, bm, coll):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    slots(ob)
    return ob


def loft_bm(bm, st, N=12, cap0=0.0, cap1=0.0, n=2.0, phase=0.0):
    """Closed loft through stations (c, x, z, rx, rz); caps are domes of the given length (0 = flat)."""
    rings = [[bm.verts.new(p) for p in section(s[0], s[1], s[2], s[3], s[4], s[5] if len(s) > 5 else n, N, phase)] for s in st]

    def dome(s, d, length, at_start):
        made = []
        for f in (0.45, 0.8):
            k = math.sqrt(1 - f * f)
            made.append([bm.verts.new(p) for p in section(s[0] + d * (f * length), s[1], s[2], s[3] * k, s[4] * k, s[5] if len(s) > 5 else n, N, phase)])
        pole = bm.verts.new(s[0] + d * length)
        return made, pole

    d0 = (st[0][0] - st[1][0]).normalized()
    d1 = (st[-1][0] - st[-2][0]).normalized()
    pre, post = [], []
    p0 = p1 = None
    if cap0 > 0:
        r, p0 = dome(st[0], d0, cap0, True)
        pre = list(reversed(r))
    if cap1 > 0:
        post, p1 = dome(st[-1], d1, cap1, False)
    allr = pre + rings + post
    for a, b in zip(allr, allr[1:]):
        for k in range(N):
            bm.faces.new((a[k], a[(k + 1) % N], b[(k + 1) % N], b[k]))
    for ring, pole in ((allr[0], p0), (allr[-1], p1)):
        if pole is None:
            bm.faces.new(ring)
        else:
            for k in range(N):
                bm.faces.new((ring[k], ring[(k + 1) % N], pole))
    return bm


def loft_object(name, st, coll, **kw):
    bm = bmesh.new()
    loft_bm(bm, st, **kw)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return new_object(name, bm, coll)


def arc_plate_bm(bm, st, a0, a1, segs, thick, keel=0.0, keelw=6):
    """A curved plate around an axis: stations (c, x, z, rx, rz); angle 0 is dorsal (+z), positive toward +x.
    keel raises a ridge along the dorsal line (as on embossed gauntlet plates)."""
    outer, inner = [], []
    for c, x, z, rx, rz in st:
        o, i = [], []
        for j in range(segs + 1):
            a = a0 + (a1 - a0) * j / segs
            sa, ca = math.sin(a), math.cos(a)
            e = keel * max(0.0, ca) ** keelw
            o.append(bm.verts.new(c + x * ((rx + e) * sa) + z * ((rz + e) * ca)))
            i.append(bm.verts.new(c + x * ((rx - thick + e) * sa) + z * ((rz - thick + e) * ca)))
        outer.append(o)
        inner.append(i)
    S = len(st)
    for s in range(S - 1):
        for j in range(segs):
            bm.faces.new((outer[s][j], outer[s + 1][j], outer[s + 1][j + 1], outer[s][j + 1]))
            bm.faces.new((inner[s][j + 1], inner[s + 1][j + 1], inner[s + 1][j], inner[s][j]))
        for j in (0, segs):
            bm.faces.new((outer[s][j], inner[s][j], inner[s + 1][j], outer[s + 1][j]))
    for s in (0, S - 1):
        for j in range(segs):
            bm.faces.new((outer[s][j], outer[s][j + 1], inner[s][j + 1], inner[s][j]))
    return bm


def thick_tube_bm(bm, st, N, thick, n=2.0, phase=0.0):
    """Open-ended tube with wall thickness (a cuff)."""
    outer = [[bm.verts.new(p) for p in section(c, x, z, rx, rz, n, N, phase)] for c, x, z, rx, rz in st]
    inner = [[bm.verts.new(p) for p in section(c, x, z, rx - thick, rz - thick, n, N, phase)] for c, x, z, rx, rz in st]
    for a, b, ia, ib in zip(outer, outer[1:], inner, inner[1:]):
        for k in range(N):
            k1 = (k + 1) % N
            bm.faces.new((a[k], a[k1], b[k1], b[k]))
            bm.faces.new((ib[k], ib[k1], ia[k1], ia[k]))
    for o, i in ((outer[0], inner[0]), (outer[-1], inner[-1])):
        for k in range(N):
            k1 = (k + 1) % N
            bm.faces.new((o[k], i[k], i[k1], o[k1]))
    return bm


def band_bm(bm, c, x, z, rx, rz, width, thick, d, M=14, n=2.0):
    """A strap around an axis d: closed loop of a rectangular section."""
    rows = []
    for (off, dr) in ((-width / 2, 0), (width / 2, 0), (width / 2, thick), (-width / 2, thick)):
        rows.append([bm.verts.new(p) for p in section(c + d * off, x, z, rx + dr, rz + dr, n, M)])
    for r in range(4):
        a, b = rows[r], rows[(r + 1) % 4]
        for k in range(M):
            bm.faces.new((a[k], a[(k + 1) % M], b[(k + 1) % M], b[k]))
    return bm


def box_bm(bm, c, ax, ay, az, sx, sy, sz):
    pts = []
    for i in (-1, 1):
        for j in (-1, 1):
            for k in (-1, 1):
                pts.append(bm.verts.new(c + ax * (i * sx) + ay * (j * sy) + az * (k * sz)))
    idx = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    for f in idx:
        bm.faces.new([pts[i] for i in f])
    return bm


def ring_k(c, x, z, rx, rz, N, keel=0.0, keelw=6, phase=0.0):
    pts = []
    for k in range(N):
        a = 2 * math.pi * k / N + phase
        sa, ca = math.sin(a), math.cos(a)
        e = keel * max(0.0, ca) ** keelw
        pts.append(c + x * ((rx + e) * sa) + z * ((rz + e) * ca))
    return pts


def cuff_bm(bm, st, N, thick, keel=0.0, keelw=6, tabs=0.0, tab_dir=V((0, -1, 0)), outer_mat=0, inner_mat=0, rim_mat=None, phase=0.0):
    """Thick flared cuff; optional dorsal keel and dagged tabs (every other vertex of the last ring pulled out)."""
    outer = [[bm.verts.new(p) for p in ring_k(c, x, z, rx, rz, N, keel, keelw, phase)] for c, x, z, rx, rz in st]
    inner = [[bm.verts.new(p) for p in ring_k(c, x, z, rx - thick, rz - thick, N, keel, keelw, phase)] for c, x, z, rx, rz in st]
    if tabs:
        for k in range(0, N, 2):
            outer[-1][k].co += tab_dir * tabs
            inner[-1][k].co += tab_dir * tabs
    rim_mat = outer_mat if rim_mat is None else rim_mat
    for a, b, ia, ib in zip(outer, outer[1:], inner, inner[1:]):
        for k in range(N):
            k1 = (k + 1) % N
            bm.faces.new((a[k], a[k1], b[k1], b[k])).material_index = outer_mat
            bm.faces.new((ib[k], ib[k1], ia[k1], ia[k])).material_index = inner_mat
    for o, i in ((outer[0], inner[0]), (outer[-1], inner[-1])):
        for k in range(N):
            k1 = (k + 1) % N
            bm.faces.new((o[k], i[k], i[k1], o[k1])).material_index = rim_mat
    return bm, outer


def spike_bm(bm, c, nrm, fwd, r, h, tilt=20.0, sides=6):
    """Faceted knuckle spike (gadling): a washer on the plate, a thickened collar and a cone leaning toward fwd."""
    nrm = nrm.normalized()
    t = (fwd - nrm * fwd.dot(nrm)).normalized()
    b = nrm.cross(t)
    ax = (nrm * math.cos(math.radians(tilt)) + t * math.sin(math.radians(tilt))).normalized()
    at = (t - ax * t.dot(ax)).normalized()
    ab = ax.cross(at)

    def ring(centre, u, v, rad, phase=0.0):
        return [bm.verts.new(centre + (u * math.cos(a) + v * math.sin(a)) * rad)
                for a in [phase + 2 * math.pi * k / sides for k in range(sides)]]
    # washer: a flat hexagonal plate seated on the plate surface
    w0 = ring(c - nrm * 0.0006, t, b, r * 1.55, math.pi / sides)
    w1 = ring(c + nrm * 0.0010, t, b, r * 1.55, math.pi / sides)
    # spike: collar, waist, tip
    s0 = ring(c + nrm * 0.0008, at, ab, r)
    s1 = ring(c + nrm * 0.0008 + ax * (h * 0.22), at, ab, r * 0.86)
    tip = bm.verts.new(c + nrm * 0.0008 + ax * h)
    for k in range(sides):
        k1 = (k + 1) % sides
        bm.faces.new((w0[k], w0[k1], w1[k1], w1[k]))
        bm.faces.new((s0[k], s0[k1], s1[k1], s1[k]))
        bm.faces.new((s1[k], s1[k1], tip))
    bm.faces.new(list(reversed(w0)))
    bm.faces.new(w1)
    bm.faces.new(list(reversed(s0)))
    return bm


def knob_bm(bm, c, nrm, fwd, size, height):
    """Four-sided pyramid boss (gadling) standing on a plate."""
    nrm = nrm.normalized()
    t = (fwd - nrm * fwd.dot(nrm)).normalized()
    b = nrm.cross(t)
    base = [bm.verts.new(c + (t * u + b * w) * size - nrm * 0.0008) for u, w in ((1, 0), (0, 1), (-1, 0), (0, -1))]
    top = bm.verts.new(c + nrm * height)
    for k in range(4):
        bm.faces.new((base[k], base[(k + 1) % 4], top))
    bm.faces.new(list(reversed(base)))
    return bm


def gem_bm(bm, c, nrm, fwd, r, h):
    """Faceted cabochon: an octagonal crown on a flat base."""
    nrm = nrm.normalized()
    t = (fwd - nrm * fwd.dot(nrm)).normalized()
    b = nrm.cross(t)
    angs = [k * math.pi / 4 for k in range(8)]
    base = [bm.verts.new(c + (t * math.cos(a) + b * math.sin(a)) * r) for a in angs]
    mid = [bm.verts.new(c + nrm * (h * 0.55) + (t * math.cos(a) + b * math.sin(a)) * (r * 0.72)) for a in angs]
    top = bm.verts.new(c + nrm * h)
    for k in range(8):
        k1 = (k + 1) % 8
        bm.faces.new((base[k], base[k1], mid[k1], mid[k]))
        bm.faces.new((mid[k], mid[k1], top))
    bm.faces.new(list(reversed(base)))
    return bm


def rivet_bm(bm, c, nrm, r):
    t = nrm.orthogonal().normalized()
    b = nrm.cross(t)
    ring = [bm.verts.new(c + (t * math.cos(a) + b * math.sin(a)) * r - nrm * (r * 0.3)) for a in [k * math.pi / 3 for k in range(6)]]
    top = bm.verts.new(c + nrm * (r * 0.55))
    for k in range(6):
        bm.faces.new((ring[k], ring[(k + 1) % 6], top))
    bm.faces.new(list(reversed(ring)))
    return bm


# --------------------------------------------------------------------------- anatomy (right hand, wrist-local)

ELBOW = V((0, -0.27, 0))
WRIST = V((0, 0, 0))

# forearm stations: y, rx, rz, z offset (half sizes; the pronated forearm is wider than thick at the wrist)
FOREARM = [(-0.270, .043, .039, .000), (-0.215, .042, .036, .002), (-0.150, .037, .030, .001),
           (-0.085, .032, .024, .000), (-0.030, .0292, .0192, .000), (0.008, .0282, .0172, .000)]
# palm stations: y, x offset, rx, rz, z offset, yaw (degrees; the knuckle line slopes back to the little finger)
PALM = [(-0.006, .001, .0282, .0160, .000, 0), (0.020, .002, .0350, .0156, .0005, -2), (0.050, .003, .0400, .0150, .0010, -5),
        (0.074, .003, .0415, .0142, .0015, -8), (0.090, .002, .0400, .0128, .0020, -10)]

FINGERS = {
    # base (MCP), phalanx lengths, half sizes (rx, rz) at MCP, PIP, DIP, tip; yaw toward the thumb; flex MCP/PIP/DIP.
    # Girth (owner, 7 Dec 2026: "fingers like straws"): the middle and end phalanges taper little and are nearly as deep as
    # wide, after the reference's player gloves (Tools/DarkerReference/finger_study.py: index middle phalanx 20.9 x 22.2 mm,
    # end 19.1 x 19.8 mm, little 18.3 x 18.2 and 16.7 x 15.5 mm); the knuckle widths stay (their spacing is the finger's).
    # The fused hand's remesh takes about an eighth off a finger's width, so these sit that much above the target.
    'Index':  dict(base=V((-.027, .094, .003)), L=(.040, .024, .020), r=((.0094, .0096), (.0095, .0096), (.0089, .0088), (.0082, .0076)), yaw=6, flex=(6, 12, 7)),
    'Middle': dict(base=V((-.0065, .098, .004)), L=(.045, .028, .021), r=((.0096, .0098), (.0094, .0098), (.0088, .0090), (.0081, .0078)), yaw=0, flex=(8, 15, 8)),
    'Ring':   dict(base=V((.0135, .094, .003)),  L=(.042, .026, .020), r=((.0090, .0094), (.0094, .0094), (.0088, .0085), (.0081, .0073)), yaw=-5, flex=(10, 17, 9)),
    'Little': dict(base=V((.0315, .085, .001)),  L=(.034, .020, .018), r=((.0080, .0084), (.0086, .0084), (.0082, .0077), (.0075, .0067)), yaw=-11, flex=(12, 19, 10)),
}
THUMB = dict(cmc=V((-.018, .018, -.004)),
             dirs=(V((-.60, .76, -.22)), V((-.50, .85, -.16)), V((-.40, .90, -.13))),
             L=(.046, .034, .029), r=((.0128, .0118), (.0116, .0106), (.0114, .0104), (.0114, .0100), (.0106, .0090)), roll=-1.0)
DIGITS = ['Thumb', 'Index', 'Middle', 'Ring', 'Little']


def finger_joints(spec):
    d = rot_z(V((0, 1, 0)), spec['yaw'])
    lat = d.cross(V((0, 0, 1))).normalized()
    pts, dirs = [spec['base'].copy()], []
    for L, f in zip(spec['L'], spec['flex']):
        d = Matrix.Rotation(-math.radians(f), 3, lat) @ d
        dirs.append(d.copy())
        pts.append(pts[-1] + d * L)
    return pts, dirs          # MCP, PIP, DIP, TIP ; segment directions


def thumb_joints():
    pts, dirs = [THUMB['cmc'].copy()], []
    for d, L in zip(THUMB['dirs'], THUMB['L']):
        d = d.normalized()
        dirs.append(d)
        pts.append(pts[-1] + d * L)
    return pts, dirs          # CMC, MCP, IP, TIP


def forearm_at(y):
    ys = [s[0] for s in FOREARM]
    if y <= ys[0]: s = FOREARM[0]; return s[1], s[2], s[3]
    if y >= ys[-1]: s = FOREARM[-1]; return s[1], s[2], s[3]
    for a, b in zip(FOREARM, FOREARM[1:]):
        if a[0] <= y <= b[0]:
            t = (y - a[0]) / (b[0] - a[0])
            return lerp(a[1], b[1], t), lerp(a[2], b[2], t), lerp(a[3], b[3], t)


def palm_at(y):
    """Centre, lateral, dorsal, rx, rz of the palm section at y."""
    P = PALM
    if y <= P[0][0]: a = b = P[0]; t = 0
    elif y >= P[-1][0]: a = b = P[-1]; t = 0
    else:
        for a, b in zip(P, P[1:]):
            if a[0] <= y <= b[0]:
                t = (y - a[0]) / (b[0] - a[0]); break
    cx, rx, rz, cz, yaw = (lerp(a[i], b[i], t) for i in (1, 2, 3, 4, 5))
    d = rot_z(V((0, 1, 0)), yaw)
    x, z = frame(d)
    return V((cx, y, cz)), x, z, rx, rz, d


def digit_stations(name):
    """Loft stations along a digit, with arc positions, for geometry and plates."""
    if name == 'Thumb':
        pts, dirs = thumb_joints()
        radii = THUMB['r']
        roll = THUMB['roll']
        # CMC, mid metacarpal, MCP, mid proximal, IP, mid distal, near tip
        spec = [(0, 0.0, 0), (0, 0.5, 1), (1, 0.0, 1), (1, 0.5, 2), (2, 0.0, 3), (2, 0.45, 3), (2, 0.86, 4)]
    else:
        pts, dirs = finger_joints(FINGERS[name])
        r = FINGERS[name]['r']
        radii = (r[0], r[0], r[1], r[2], r[3])
        roll = 0.0
        spec = [(0, -0.12, 0), (0, 0.0, 0), (0, 0.5, 1), (1, 0.0, 2), (1, 0.5, 2), (2, 0.0, 3), (2, 0.45, 3), (2, 0.86, 4)]
    st = []
    for seg, f, ri in spec:
        d = dirs[seg]
        if f == 0.0 and seg > 0:
            d = (dirs[seg - 1] + dirs[seg]).normalized()
        c = pts[seg] + dirs[seg] * (dirs[seg].length and f * (pts[seg + 1] - pts[seg]).length)
        x, z = frame(d, roll)
        rx, rz = radii[ri]
        if name != 'Thumb' and seg == 0 and f < 0:
            c = pts[0] - dirs[0] * 0.006
            rx, rz = rx * 0.98, rz * 0.98
        st.append((c, x, z, rx, rz))
    return st, pts, dirs


def build_parts(coll):
    parts = {}
    st = []
    for y, rx, rz, cz in FOREARM:
        x, z = frame(V((0, 1, 0)))
        st.append((V((0, y, cz)), x, z, rx, rz, 2.3))
    parts['Forearm'] = loft_object('p_Forearm', st, coll, N=14, cap0=0.012, cap1=0.006)

    st = []
    for y, cx, rx, rz, cz, yaw in PALM:
        x, z = frame(rot_z(V((0, 1, 0)), yaw))
        st.append((V((cx, y, cz)), x, z, rx, rz, 3.0))
    parts['Palm'] = loft_object('p_Palm', st, coll, N=16, cap0=0.006, cap1=0.008)

    x, z = frame(V((0, 1, 0)))
    st = [(V((.027, .012, -.004)), x, z, .010, .011), (V((.029, .040, -.005)), x, z, .0125, .0128), (V((.028, .068, -.004)), x, z, .010, .010)]
    parts['Hypothenar'] = loft_object('p_Hypothenar', st, coll, N=10, cap0=.008, cap1=.008)

    tp, td = thumb_joints()
    a, b = V((-.010, .008, -.010)), tp[1] + V((.004, -.006, .002))
    d = (b - a).normalized()
    x, z = frame(d, THUMB['roll'] * 0.5)
    st = [(a.lerp(b, f), x, z, rx, rz) for f, rx, rz in ((0.0, .012, .012), (0.45, .0175, .0160), (0.85, .0140, .0130))]
    parts['Thenar'] = loft_object('p_Thenar', st, coll, N=12, cap0=.010, cap1=.010)

    for name in DIGITS:
        st, pts, dirs = digit_stations(name)
        parts[name] = loft_object('p_' + name, st, coll, N=10, cap0=0.0 if name != 'Thumb' else 0.008, cap1=0.0085)
        if name != 'Thumb':
            c = pts[0] + V((0, 0, 0.0085))
            x, z = frame(dirs[0])
            stk = [(c - dirs[0] * .006, x, z, .0045, .0025), (c, x, z, .0068, .0042), (c + dirs[0] * .006, x, z, .0045, .0025)]
            parts['Knuckle' + name] = loft_object('p_Knuckle' + name, stk, coll, N=8, cap0=.003, cap1=.003)

    x, z = frame(V((0, 1, 0)))
    c = V((.024, -.012, .006))
    parts['Styloid'] = loft_object('p_Styloid', [(c - V((0, .005, 0)), x, z, .004, .004), (c, x, z, .0062, .0056), (c + V((0, .005, 0)), x, z, .004, .004)], coll, N=8, cap0=.003, cap1=.003)
    return parts


# --------------------------------------------------------------------------- skin weights (chains)

def bone(side, n):
    return ('Right' if side == 'R' else 'Left') + n


def chains():
    ch = {}
    mid_mcp = FINGERS['Middle']['base']
    ch['arm'] = dict(pts=[ELBOW, WRIST, mid_mcp], bones=['LowerArm', 'Hand'], h=[0.014])
    for name in ('Index', 'Middle', 'Ring', 'Little'):
        pts, _ = finger_joints(FINGERS[name])
        ch[name] = dict(pts=[ELBOW, WRIST] + pts, h=[0.014, 0.0085, 0.0058, 0.0046],
                        bones=['LowerArm', 'Hand', name + 'Proximal', name + 'Intermediate', name + 'Distal'])
    pts, _ = thumb_joints()
    ch['Thumb'] = dict(pts=[ELBOW, WRIST] + pts, h=[0.014, 0.010, 0.0075, 0.0055],
                       bones=['LowerArm', 'Hand', 'ThumbProximal', 'ThumbIntermediate', 'ThumbDistal'])
    for c in ch.values():
        L = [0.0]
        for a, b in zip(c['pts'], c['pts'][1:]):
            L.append(L[-1] + (b - a).length)
        c['L'] = L
    return ch


CH = None
PART_CHAIN = {'Forearm': 'arm', 'Palm': 'arm', 'Hypothenar': 'arm', 'Styloid': 'arm', 'Thenar': 'Thumb', 'Thumb': 'Thumb',
              'Index': 'Index', 'Middle': 'Middle', 'Ring': 'Ring', 'Little': 'Little',
              'KnuckleIndex': 'arm', 'KnuckleMiddle': 'arm', 'KnuckleRing': 'arm', 'KnuckleLittle': 'arm'}


def chain_param(cname, p):
    c = CH[cname]
    best = None
    for i, (a, b) in enumerate(zip(c['pts'], c['pts'][1:])):
        ab = b - a
        t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
        dist = (a + ab * t - p).length
        if best is None or dist < best[0]:
            best = (dist, c['L'][i] + t * ab.length, i, t)
    return best[1], best[2] + best[3]


def chain_weights(cname, p):
    c = CH[cname]
    s, _ = chain_param(cname, p)
    joints = c['L'][1:len(c['bones'])]
    ts = [1.0] + [smoothstep(Lj - h, Lj + h, s) for Lj, h in zip(joints, c['h'])] + [0.0]
    w = {}
    for i, b in enumerate(c['bones']):
        v = ts[i] - ts[i + 1]
        if v > 1e-4:
            w[b] = v
    return w


def assign_parts(ob, parts):
    """Nearest anatomical part for each vertex of a fused mesh."""
    trees = {}
    for name, po in parts.items():
        bm = bmesh.new()
        bm.from_mesh(po.data)
        trees[name] = BVHTree.FromBMesh(bm)
        bm.free()
    out = []
    for v in ob.data.vertices:
        best = None
        for name, tr in trees.items():
            hit = tr.find_nearest(v.co)
            if hit[0] is not None and (best is None or hit[3] < best[1]):
                best = (name, hit[3])
        out.append(best[0])
    return out


def skin(ob, part_of, side='R', smooth=3):
    me = ob.data
    names = list(PART_CHAIN)
    W = [chain_weights(PART_CHAIN[part_of[i]], v.co) for i, v in enumerate(me.vertices)]
    nbr = [[] for _ in me.vertices]
    for e in me.edges:
        a, b = e.vertices
        nbr[a].append(b); nbr[b].append(a)
    for _ in range(smooth):
        NW = []
        for i, w in enumerate(W):
            acc = {k: 0.5 * v for k, v in w.items()}
            if nbr[i]:
                f = 0.5 / len(nbr[i])
                for j in nbr[i]:
                    for k, v in W[j].items():
                        acc[k] = acc.get(k, 0.0) + f * v
            else:
                acc = {k: v for k, v in w.items()}
            NW.append(acc)
        W = NW
    ob.vertex_groups.clear()
    groups = {}
    for i, w in enumerate(W):
        items = sorted(((v, k) for k, v in w.items() if v > 0.02), reverse=True)[:4]
        tot = sum(v for v, _ in items)
        for v, k in items:
            g = groups.get(k)
            if g is None:
                g = groups[k] = ob.vertex_groups.new(name=bone(side, k))
            g.add([i], v / tot, 'REPLACE')
    # store the part id and the chain coordinate for later coverage tests
    for a in ('part_id', 'jc'):
        if a in me.attributes:
            me.attributes.remove(me.attributes[a])
    pid = me.attributes.new('part_id', 'INT', 'POINT')
    jc = me.attributes.new('jc', 'FLOAT', 'POINT')
    for i, v in enumerate(me.vertices):
        pid.data[i].value = names.index(part_of[i])
        jc.data[i].value = chain_param(PART_CHAIN[part_of[i]], v.co)[1]


def rigid(ob, side, bname):
    """One bone, or a tuple of (bone, weight) pairs for a plate that rides between two bones (bridge lames)."""
    ob.vertex_groups.clear()
    pairs = bname if isinstance(bname, tuple) else ((bname, 1.0),)
    for b, w in pairs:
        g = ob.vertex_groups.new(name=bone(side, b))
        g.add([v.index for v in ob.data.vertices], w, 'REPLACE')


def skin_by_chain(ob, cname, side='R'):
    ob.vertex_groups.clear()
    groups = {}
    for v in ob.data.vertices:
        for k, w in chain_weights(cname, v.co).items():
            if w < 0.02: continue
            g = groups.get(k) or ob.vertex_groups.new(name=bone(side, k))
            groups[k] = g
            g.add([v.index], w, 'REPLACE')


# --------------------------------------------------------------------------- the fused bare hand

def override(ob):
    return bpy.context.temp_override(active_object=ob, object=ob, selected_objects=[ob], selected_editable_objects=[ob])


def remesh_faults(ob):
    """Digits the remesh lost (wrist-local right hand): an end phalanx that does not reach its tip joint, or a middle or end
    phalanx narrower than 0.85 of its modelled width at its middle."""
    faults = []
    for name in DIGITS:
        st, pts, dirs = digit_stations(name)
        a, d, L = pts[2], dirs[2], (pts[3] - pts[2]).length
        reach = 0.0
        for v in ob.data.vertices:
            r = v.co - a
            t = r.dot(d)
            if -0.01 < t < L + 0.02 and (r - d * t).length < 0.011:
                reach = max(reach, t)
        if reach < L:
            faults.append('%s tip %.1f/%.1f mm' % (name, reach * 1000, L * 1000))
        for seg in (1, 2):
            a, d, L = pts[seg], dirs[seg], (pts[seg + 1] - pts[seg]).length
            c = a + d * (0.5 * L)
            near = min(st, key=lambda q: (q[0] - c).length)
            x, rx = near[1], near[3]
            # The section through the middle of the phalanx: where the mesh's edges cross the plane across it there.
            xs = []
            co = ob.data.vertices
            for e in ob.data.edges:
                p0, p1 = co[e.vertices[0]].co, co[e.vertices[1]].co
                s0, s1 = (p0 - c).dot(d), (p1 - c).dot(d)
                if s0 * s1 < 0:
                    q = p0.lerp(p1, s0 / (s0 - s1)) - c
                    if q.length < 1.6 * rx:
                        xs.append(q.dot(x))
            width = max(xs) - min(xs) if xs else 0.0
            if width < 0.85 * 2 * rx:
                faults.append('%s %s %.1f/%.1f mm wide' % (name, ('', 'middle', 'end')[seg], width * 1000, 2000 * rx))
    return faults


def fuse(parts, coll):
    bm = bmesh.new()
    for po in parts.values():
        bm.from_mesh(po.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    tmp = new_object('fused_src', bm, coll)
    mod = tmp.modifiers.new('vox', 'REMESH')
    mod.mode = 'VOXEL'
    mod.voxel_size = VOXEL
    mod.adaptivity = 0.0
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(tmp.evaluated_get(dg))
    bpy.data.objects.remove(tmp, do_unlink=True)
    print('VOXEL', len(me.polygons), 'faces')
    ob = bpy.data.objects.new('Hand_R', me)
    coll.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    if os.environ.get('FPH_DUMP'):
        bpy.ops.wm.save_as_mainfile(filepath=os.environ['FPH_DUMP'])
        raise SystemExit(0)
    # QuadriFlow cancels on the dense voxel surface (113k quads); a collapse pass first lets it run.
    dec = ob.modifiers.new('pre', 'DECIMATE')
    dec.ratio = 0.08
    with override(ob):
        bpy.ops.object.modifier_apply(modifier='pre')
    # QuadriFlow can drop a thin fingertip or flatten a finger (7 Dec 2026: the little finger's end, the ring finger to two
    # thirds of its width): seeds are tried until every digit is whole; if none is, the one with the fewest faults.
    collapsed = ob.data.copy()
    tried = []
    for seed in list(range(3, 15)) + [None]:
        if seed is None:
            seed = min(tried, key=lambda x: x[1])[0]
        if seed != 3:
            old = ob.data
            ob.data = collapsed.copy()
            bpy.data.meshes.remove(old)
        with override(ob):
            res = bpy.ops.object.quadriflow_remesh(target_faces=HAND_FACES * 2, use_mesh_symmetry=False, use_preserve_sharp=False,
                                                   use_preserve_boundary=False, smooth_normals=False, seed=seed, mode='FACES')
        faults = remesh_faults(ob)
        print('QUADRIFLOW', res, len(ob.data.polygons), 'faces, seed', seed, 'faults', faults)
        if len(ob.data.polygons) > HAND_FACES * 3:
            faults = faults + ['not remeshed']
        if not faults or len(tried) == 12:
            break
        tried.append((seed, len(faults)))
    if len(ob.data.polygons) > HAND_FACES * 3:
        raise RuntimeError('QuadriFlow did not remesh the fused hand')
    bpy.data.meshes.remove(collapsed)
    ob.select_set(False)
    return ob


def inset_nails(ob, part_of):
    """Inset the dorsal faces over each distal phalanx into a nail (material slot 1)."""
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    faces = []
    for name in DIGITS:
        st, pts, dirs = digit_stations(name)
        dz = st[-1][2]
        centre = pts[-2] + (pts[-1] - pts[-2]) * 0.60 + dz * st[-2][4]
        cand = sorted(((f.calc_center_median() - centre).length, f) for f in bm.faces if f.normal.dot(dz) > 0.35)
        pick = [f for d, f in cand if d < 0.0068] or [cand[0][1]]
        faces += pick[:3]
    bmesh.ops.inset_region(bm, faces=faces, thickness=0.0010, depth=-0.0005, use_even_offset=True)
    for f in faces:
        f.material_index = 1
    bm.to_mesh(me)
    bm.free()
    return len(faces)


# --------------------------------------------------------------------------- glove shells

def shell(base, name, coll, keep, offset, lip=0.0018, jitter=0.0, seed=1, cuts=()):
    """Offset copy of the skinned base over the faces whose vertices satisfy keep(co, part, jc)."""
    me = base.data.copy()
    me.materials.clear()
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    slots(ob)
    names = list(PART_CHAIN)
    bm = bmesh.new()
    bm.from_mesh(me)
    pl = bm.verts.layers.int['part_id']
    jl = bm.verts.layers.float['jc']
    keepv = {v: keep(v.co, names[v[pl]], v[jl]) for v in bm.verts}
    dead = [f for f in bm.faces if not all(keepv[v] for v in f.verts)]
    bmesh.ops.delete(bm, geom=dead, context='FACES')
    # clean straight cuts across single digits (fingerless gloves); the plane normal points to the removed side
    for part, co, no in cuts:
        pid = names.index(part)
        faces = [f for f in bm.faces if all(v[pl] == pid for v in f.verts)]
        geom = list(set(faces) | {e for f in faces for e in f.edges} | {v for f in faces for v in f.verts})
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=co, plane_no=no, clear_outer=True)
    bm.normal_update()
    rnd = random.Random(seed)
    nrm = {v: v.normal.copy() for v in bm.verts}
    for v in bm.verts:
        v.co += nrm[v] * (offset + (rnd.uniform(-jitter, jitter) if jitter else 0.0))
    # lip: turn the open boundary back toward the skin so the opening has thickness
    bnd = [e for e in bm.edges if e.is_boundary]
    if bnd and lip > 0:
        ret = bmesh.ops.extrude_edge_only(bm, edges=bnd)
        newv = [g for g in ret['geom'] if isinstance(g, bmesh.types.BMVert)]
        # extruded vertices are new; move them back along the normal of the vertex they came from
        for v in newv:
            src = [o for o in (le.other_vert(v) for le in v.link_edges) if o in nrm]
            if src:
                v.co = src[0].co - nrm[src[0]] * lip
    bm.to_mesh(me)
    bm.free()
    return ob


def faces_patch(base, name, coll, pick, offset, lip=0.0012):
    """Offset copy of a selected face region (leather back panel, cloth patch)."""
    me = base.data.copy()
    me.materials.clear()
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    slots(ob)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    dead = [f for f in bm.faces if not pick(f)]
    bmesh.ops.delete(bm, geom=dead, context='FACES')
    bm.normal_update()
    nrm = {v: v.normal.copy() for v in bm.verts}
    for v in bm.verts:
        v.co += nrm[v] * offset
    bnd = [e for e in bm.edges if e.is_boundary]
    if bnd:
        ret = bmesh.ops.extrude_edge_only(bm, edges=bnd)
        for v in [g for g in ret['geom'] if isinstance(g, bmesh.types.BMVert)]:
            src = [o for o in (le.other_vert(v) for le in v.link_edges) if o in nrm]
            if src:
                v.co = src[0].co - nrm[src[0]] * lip
    bm.to_mesh(me)
    bm.free()
    return ob


def join(objs, name):
    objs = [o for o in objs if o is not None]
    main = objs[0]
    with bpy.context.temp_override(active_object=main, object=main, selected_objects=objs, selected_editable_objects=objs):
        bpy.ops.object.join()
    main.name = name
    main.data.name = name
    return main


def piece(name, coll, builder, side='R', weight=None, mat=0):
    bm = bmesh.new()
    builder(bm)
    if mat is not None:
        for f in bm.faces:
            f.material_index = mat
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    ob = new_object(name, bm, coll)
    if isinstance(weight, dict):
        # bending lame: weight slides from bone a to bone b across the joint, like the skin under it
        ob.vertex_groups.clear()
        ga = ob.vertex_groups.new(name=bone(side, weight['a']))
        gb = ob.vertex_groups.new(name=bone(side, weight['b']))
        for v in ob.data.vertices:
            t = smoothstep(-weight['h'], weight['h'], (v.co - weight['joint']).dot(weight['dir']))
            if t < 0.999:
                ga.add([v.index], 1.0 - t, 'REPLACE')
            if t > 0.001:
                gb.add([v.index], t, 'REPLACE')
    elif isinstance(weight, str) and weight in CH:
        skin_by_chain(ob, weight, side)
    elif weight is not None:
        rigid(ob, side, weight)
    return ob


def cuff_stations(y0, y1, grow0, grow1, steps):
    st = []
    for k in range(steps + 1):
        y = lerp(y0, y1, k / steps)
        if y > 0.008:
            c, x, z, rx, rz, d = palm_at(max(y, PALM[0][0]))
        else:
            rx, rz, cz = forearm_at(y)
            x, z = frame(V((0, 1, 0)))
            c = V((0, y, cz))
        g = lerp(grow0, grow1, (k / steps) ** 1.4)
        st.append((c, x, z, rx + g, rz + g))
    return st


def digit_plate_stations(name, seg, f0, f1, grow, steps=2, tip=False):
    st, pts, dirs = digit_stations(name)
    a, b = pts[seg], pts[seg + 1]
    d = dirs[seg]
    roll = THUMB['roll'] if name == 'Thumb' else 0.0
    x, z = frame(d, roll)
    out = []
    # interpolate radii from the digit loft stations by nearest station along the digit
    for k in range(steps + 1):
        f = lerp(f0, f1, k / steps)
        c = a + (b - a) * f
        best = min(st, key=lambda s: (s[0] - c).length)
        rx, rz = best[3] + grow, best[4] + grow
        if tip and k == steps:
            rx, rz = rx * 0.55, rz * 0.45
            c = c - z * (best[4] * 0.35)
        out.append((c, x, z, rx, rz))
    return out


def digit_cut(name, f):
    """Plane across a digit at fraction f of its first free phalanx (thumb: proximal phalanx)."""
    if name == 'Thumb':
        pts, dirs = thumb_joints()
        return name, pts[1] + dirs[1] * ((pts[2] - pts[1]).length * f), dirs[1]
    pts, dirs = finger_joints(FINGERS[name])
    return name, pts[0] + dirs[0] * ((pts[1] - pts[0]).length * f), dirs[0]


def build_leather(base, coll, under=False, name='Gloves_Leather_R'):
    """Fingerless leather glove; with under=True the full-finger dark under-glove of the gauntlet."""
    if under:
        g = shell(base, name, coll, lambda co, p, jc: co.y > -0.032, offset=0.0021)
        for f in g.data.polygons:
            f.material_index = 1
        return g
    cuts = [digit_cut(n, 0.50) for n in ('Index', 'Middle', 'Ring', 'Little')] + [digit_cut('Thumb', 0.55)]
    g = shell(base, name, coll, lambda co, p, jc: co.y > -0.042, offset=0.0022, lip=0.0024, cuts=cuts)
    for f in g.data.polygons:
        f.material_index = 0
    parts = [g]
    pal = faces_patch(base, name + '_panel', coll,
                      lambda f: f.normal.z > 0.55 and 0.010 < f.calc_center_median().y < 0.078 and abs(f.calc_center_median().x) < 0.033, offset=0.0032)
    for f in pal.data.polygons:
        f.material_index = 1
    parts.append(pal)
    # knuckle guard: a thick strip of the darker leather across the knuckles
    kn = faces_patch(base, name + '_knuckle', coll,
                     lambda f: f.normal.z > 0.35 and 0.084 < f.calc_center_median().y < 0.104 and -0.036 < f.calc_center_median().x < 0.038,
                     offset=0.0040, lip=0.0016)
    for f in kn.data.polygons:
        f.material_index = 1
    parts.append(kn)
    st = cuff_stations(0.004, -0.078, 0.0040, 0.0150, 4)
    parts.append(piece(name + '_cuff', coll, lambda bm: thick_tube_bm(bm, st, 14, 0.0016, n=2.2), weight='arm', mat=0))
    ys = -0.020
    rx, rz, cz = forearm_at(ys)
    gx = 0.0040 + (0.0150 - 0.0040) * ((0.004 - ys) / 0.082) ** 1.4 + 0.0002
    x, z = frame(V((0, 1, 0)))
    c = V((0, ys, cz))
    parts.append(piece(name + '_strap', coll, lambda bm: band_bm(bm, c, x, z, rx + gx, rz + gx, 0.011, 0.0020, V((0, 1, 0)), M=16), weight='arm', mat=1))
    top = c + z * (rz + gx + 0.0021)

    def buckle(bm):
        ax, ay, az = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))
        w, h, t = .0085, .0075, .0013
        for dx, dy, sx, sy in ((-w, 0, t, h), (w, 0, t, h), (0, -h, w + t, t), (0, h, w + t, t)):
            box_bm(bm, top + V((dx, dy, t)), ax, ay, az, sx, sy, t)
        box_bm(bm, top + V((0, 0, t * 2.2)), ax, ay, az, t * 0.8, h, t * 0.7)
    parts.append(piece(name + '_buckle', coll, buckle, weight='arm', mat=2))
    return join(parts, name)


def surface_ribbon(target, pts2d, width, height, seg=6):
    """Raised strip laid on the upper surface of target along an (x, y) polyline (embroidery, piping)."""
    bm0 = bmesh.new()
    bm0.from_mesh(target.data)
    tree = BVHTree.FromBMesh(bm0)
    bm0.free()
    samples = []
    for (x0, y0), (x1, y1) in zip(pts2d, pts2d[1:]):
        for k in range(seg):
            t = k / seg
            samples.append((lerp(x0, x1, t), lerp(y0, y1, t)))
    samples.append(pts2d[-1])
    hits = []
    for x, y in samples:
        loc, nrm, _, _ = tree.ray_cast(V((x, y, 0.09)), V((0, 0, -1)))
        if loc is not None:
            hits.append((loc, nrm))

    def build(bm):
        rows = []
        for i, (loc, nrm) in enumerate(hits):
            a = hits[max(i - 1, 0)][0]
            b = hits[min(i + 1, len(hits) - 1)][0]
            tan = (b - a).normalized()
            side = nrm.cross(tan).normalized() * (width / 2)
            lo, hi = loc - nrm * 0.0004, loc + nrm * height
            rows.append([bm.verts.new(p) for p in (lo - side, hi - side, hi + side, lo + side)])
        for r0, r1 in zip(rows, rows[1:]):
            for k in range(3):
                bm.faces.new((r0[k], r1[k], r1[k + 1], r0[k + 1]))
        bm.faces.new(rows[0])
        bm.faces.new(list(reversed(rows[-1])))
    return build


def cuff_at(y, y0, y1, g0, g1, p=1.4):
    """Cuff section at y for a cuff grown from g0 at y0 to g1 at y1 (same law as cuff_stations)."""
    k = (y - y0) / (y1 - y0)
    return cuff_stations(y, y, g0 + (g1 - g0) * (max(0.0, k) ** p), 0, 1)[0]


def build_velvet(base, coll, name='Gloves_Velvet_R'):
    """Fitted velvet gloves for spellcasters: gold-trimmed dagged cuff, silk lining, embroidered points, signet ring."""
    g = shell(base, name, coll, lambda co, p, jc: co.y > -0.014, offset=0.0019, lip=0.0012)
    for f in g.data.polygons:
        f.material_index = 0
    parts = [g]
    # embroidered "points": three gold lines from the knuckles converging toward the wrist, ending in a lozenge
    conv = (-0.004, 0.024)
    for x0, y0 in ((-0.021, 0.073), (-0.004, 0.077), (0.013, 0.071)):
        mid = (lerp(x0, conv[0], 0.5), lerp(y0, conv[1], 0.5) + 0.003)
        parts.append(piece(name + '_point', coll, surface_ribbon(g, [(x0, y0), mid, conv], 0.0016, 0.0009), weight='arm', mat=1))
    cx, cy, d = conv[0], conv[1] - 0.009, 0.0062
    loz = [(cx, cy + d), (cx + d * 0.75, cy), (cx, cy - d), (cx - d * 0.75, cy), (cx, cy + d)]
    parts.append(piece(name + '_lozenge', coll, surface_ribbon(g, loz, 0.0015, 0.0009, seg=3), weight='arm', mat=1))
    # long flared cuff with a dagged edge: velvet outside, silk inside, gold along the cut edge
    Y0, Y1, G0, G1, TAB = 0.006, -0.104, 0.0045, 0.0420, 0.018
    st = cuff_stations(Y0, Y1, G0, G1, 5)
    parts.append(piece(name + '_cuff', coll, lambda bm: cuff_bm(bm, st, 16, 0.0016, tabs=TAB, outer_mat=0, inner_mat=2, rim_mat=1)[0],
                       weight='arm', mat=None))
    for yy, w in ((0.0050, 0.0048), (-0.050, 0.0030), (-0.097, 0.0060)):
        c, x, z, rx, rz = cuff_at(yy, Y0, Y1, G0, G1)
        parts.append(piece(name + '_trim', coll, lambda bm, c=c, x=x, z=z, rx=rx, rz=rz, w=w: band_bm(bm, c, x, z, rx + 0.0001, rz + 0.0001, w, 0.0013, V((0, 1, 0)), M=16),
                           weight='arm', mat=1))
    cE, xE, zE, rxE, rzE = st[-1]

    def studs(bm):
        for k in range(0, 16, 2):
            a = 2 * math.pi * k / 16
            n = (xE * math.sin(a) + zE * math.cos(a)).normalized()
            p = cE + V((0, -TAB * 0.80, 0)) + xE * (rxE * math.sin(a)) + zE * (rzE * math.cos(a))
            rivet_bm(bm, p, n, 0.0019)
    parts.append(piece(name + '_studs', coll, studs, weight='arm', mat=1))
    # gold medallion with a sapphire on the back of the cuff
    cM, xM, zM, rxM, rzM = cuff_at(-0.074, Y0, Y1, G0, G1)
    pM = cM + zM * (rzM + 0.0002)
    yax = V((0, 1, 0))

    def medallion(bm):
        r = 0.0080
        ring = [bm.verts.new(pM + (xM * math.cos(a) + yax * math.sin(a)) * (r if j % 2 == 0 else r * 0.62))
                for j, a in enumerate([q * math.pi / 4 for q in range(8)])]
        top = [bm.verts.new(v.co + zM * 0.0012) for v in ring]
        for q in range(8):
            q1 = (q + 1) % 8
            bm.faces.new((ring[q], ring[q1], top[q1], top[q]))
        bm.faces.new(top)
        bm.faces.new(list(reversed(ring)))
    parts.append(piece(name + '_medallion', coll, medallion, weight='arm', mat=1))
    parts.append(piece(name + '_gem', coll, lambda bm: gem_bm(bm, pM + zM * 0.0011, zM, yax, 0.0034, 0.0030), weight='arm', mat=3))
    # signet ring with a stone on the index finger, worn over the glove
    stp = digit_plate_stations('Index', 0, 0.55, 0.72, 0.0016 + 0.0004, steps=1)
    c0, xR, zR, rxR, rzR = stp[0]
    dR = (stp[1][0] - c0).normalized()
    cR = (c0 + stp[1][0]) * 0.5
    bez = cR + zR * (rzR + 0.0015)

    def ring(bm):
        band_bm(bm, cR, xR, zR, rxR, rzR, 0.0042, 0.0015, dR, M=10)
        box_bm(bm, bez + zR * 0.0009, xR, dR, zR, 0.0036, 0.0034, 0.0010)
    parts.append(piece(name + '_ring', coll, ring, weight='IndexProximal', mat=1))
    parts.append(piece(name + '_stone', coll, lambda bm: gem_bm(bm, bez + zR * 0.0018, zR, dR, 0.0029, 0.0026), weight='IndexProximal', mat=3))
    return join(parts, name)


def build_metal(base, coll, name='Gloves_Metal_R'):
    """Plate gauntlets: long flared ridged cuff with a rolled rim, stacked hand lames with an embossed back plate,
    knuckle plate with bosses, overlapping finger scales and a thumb wing."""
    parts = [build_leather(base, coll, under=True, name=name)]
    Y0, Y1, G0, G1 = 0.006, -0.140, 0.0100, 0.0340
    st = cuff_stations(Y0, Y1, G0, G1, 5)
    parts.append(piece(name + '_cuff', coll, lambda bm: cuff_bm(bm, st, 12, 0.0020, keel=0.0050, keelw=8)[0], weight='LowerArm', mat=0))
    cE, xE, zE, rxE, rzE = st[-1]
    parts.append(piece(name + '_rim', coll, lambda bm: band_bm(bm, cE + V((0, 0.0030, 0)), xE, zE, rxE + 0.0002, rzE + 0.0002, 0.0075, 0.0040, V((0, 1, 0)), M=12),
                       weight='LowerArm', mat=0))
    cW, xW, zW, rxW, rzW = cuff_at(-0.024, Y0, Y1, G0, G1)
    parts.append(piece(name + '_cuffline', coll, lambda bm: band_bm(bm, cW, xW, zW, rxW, rzW, 0.0040, 0.0018, V((0, 1, 0)), M=12),
                       weight='LowerArm', mat=0))

    def rivets(bm):
        for k in range(10):
            a = 2 * math.pi * k / 10 + math.pi / 10
            n = (xE * math.sin(a) + zE * math.cos(a)).normalized()
            p = cE + V((0, 0.016, 0)) + xE * ((rxE - 0.0040) * math.sin(a)) + zE * ((rzE - 0.0040) * math.cos(a))
            rivet_bm(bm, p, n, 0.0022)
    parts.append(piece(name + '_rivets', coll, rivets, weight='LowerArm', mat=0))

    def hand_plate(y0, y1, grow, a, steps=3, ridge=0.0, keel=0.0, thick=0.0018):
        stp = []
        for k in range(steps + 1):
            y = lerp(y0, y1, k / steps)
            cc, xx, zz, rrx, rrz, dd = palm_at(y)
            g = grow + (ridge if 0 < k < steps else 0.0)
            stp.append((cc, xx, zz, rrx + side_grow(g), rrz + g))
        return lambda bm: arc_plate_bm(bm, stp, -a, a, 10, thick, keel=keel, keelw=10)

    def side_grow(g):
        # owner review: the lames stood out sideways like a skirt; at the sides they follow the hand closely
        return 0.0030 + 0.35 * g
    # stacked lames, each a little proud of the previous one so their edges overlap like real articulation
    KN_G, KN_RIDGE = 0.0108, 0.0030
    stack = [('_wrist1', 0.0068, 0.020, 0.0060, 100, 2, 0.0, 0.0015),
             ('_wrist2', 0.017, 0.032, 0.0072, 98, 2, 0.0, 0.0020),
             ('_backplate', 0.029, 0.070, 0.0084, 94, 4, 0.0010, 0.0040),
             ('_meta1', 0.067, 0.080, 0.0096, 88, 2, 0.0, 0.0025),
             ('_knuckles', 0.077, 0.100, KN_G, 80, 3, KN_RIDGE, 0.0)]
    for nm, y0, y1, gr, ang, steps, ridge, keel in stack:
        parts.append(piece(name + nm, coll, hand_plate(y0, y1, gr, math.radians(ang), steps, ridge, keel), weight='Hand', mat=0))

    def bosses(bm):
        for fn in ('Index', 'Middle', 'Ring', 'Little'):
            bp = FINGERS[fn]['base']
            cc, xx, zz, rrx, rrz, dd = palm_at(bp.y - 0.0045)
            R, Rz = rrx + side_grow(KN_G + KN_RIDGE), rrz + KN_G + KN_RIDGE
            a = math.asin(max(-0.95, min(0.95, (bp.x - cc.x) / R)))
            p = cc + xx * (R * math.sin(a)) + zz * (Rz * math.cos(a))
            n = (xx * (math.sin(a) / R) + zz * (math.cos(a) / Rz)).normalized()
            small = fn == 'Little'
            spike_bm(bm, p, n, dd, 0.0036 if small else 0.0043, 0.0120 if small else 0.0150, tilt=22.0)
    parts.append(piece(name + '_spikes', coll, bosses, weight='Hand', mat=0))

    # Finger plates after the owner's hourglass-gauntlet reference: flat, slightly arched plates lying on the back of each finger
    # (not rings), one per phalanx, overlapping like roof tiles, a pyramid boss on the first plate, rivets on the centre line and a
    # spatulate tip. Under each joint a flat lame bends with the joint (weights slide from bone to bone like the skin) so no gap
    # opens in a grip; the rigid main plates lie over it.
    def digit_axis(fn):
        if fn == 'Thumb':
            pts, dirs = thumb_joints()
            return pts, dirs, THUMB['roll']
        pts, dirs = finger_joints(FINGERS[fn])
        return pts, dirs, 0.0

    def radii_at(fn, c):
        st, _, _ = digit_stations(fn)
        best = min(st, key=lambda q: (q[0] - c).length)
        return best[3], best[4]

    def stations(fn, seg, s0, s1, steps, d=None, origin=None):
        """(centre, lateral, dorsal, rx, rz) of the bare digit from s0 to s1 metres along segment seg (or along d from origin)."""
        pts, dirs, roll = digit_axis(fn)
        d = dirs[seg] if d is None else d
        o = pts[seg] if origin is None else origin
        x, z = frame(d, roll)
        out = []
        for k in range(steps + 1):
            c = o + d * lerp(s0, s1, k / steps)
            rx, rz = radii_at(fn, c)
            out.append((c, x, z, rx, rz))
        return out

    def strip_bm(bm, st, lift, width, thick, drop=0.32, segs=6, tip=False, taper0=1.0):
        """A plate: cross-section a shallow arch across the finger, edges turned down by drop * rz; lift = top above the skin."""
        rows_o, rows_i = [], []
        n = len(st)
        for k, (c, x, z, rx, rz) in enumerate(st):
            f = 1.0
            if k == 0:
                f = taper0
            if tip and k >= n - 2:
                f = 0.78 if k == n - 2 else 0.42
            hw = rx * width * f
            top = rz + lift
            o, i = [], []
            for j in range(segs + 1):
                u = -1.0 + 2.0 * j / segs
                dz = drop * rz * (u * u) * (1.0 + (0.6 if tip and k == n - 1 else 0.0))
                p = c + x * (u * hw) + z * (top - dz)
                o.append(bm.verts.new(p))
                i.append(bm.verts.new(p - z * thick))
            rows_o.append(o)
            rows_i.append(i)
        for a in range(n - 1):
            for j in range(segs):
                bm.faces.new((rows_o[a][j], rows_o[a + 1][j], rows_o[a + 1][j + 1], rows_o[a][j + 1]))
                bm.faces.new((rows_i[a][j + 1], rows_i[a + 1][j + 1], rows_i[a + 1][j], rows_i[a][j]))
            for j in (0, segs):
                bm.faces.new((rows_o[a][j], rows_i[a][j], rows_i[a + 1][j], rows_o[a + 1][j]))
        for a in (0, n - 1):
            for j in range(segs):
                bm.faces.new((rows_o[a][j], rows_o[a][j + 1], rows_i[a][j + 1], rows_i[a][j]))
        return bm

    MAIN, BRIDGE = 0.0060, 0.0038          # plate top above the dorsal skin
    THICK_M, THICK_B = 0.0015, 0.0012

    def plate(nm, st, w, lift=MAIN, width=0.98, thick=THICK_M, tip=False, taper0=1.0, boss=None, rivets=()):
        def build(bm):
            strip_bm(bm, st, lift, width, thick, tip=tip, taper0=taper0)
            c0, x0, z0, _, rz0 = st[0]
            c1 = st[-1][0]
            for f in rivets:
                c = c0.lerp(c1, f)
                rz = radii_at_cache(c)
                rivet_bm(bm, c + z0 * (rz + lift + 0.0001), z0, 0.0010)
            if boss is not None:
                c = c0.lerp(c1, boss)
                rz = radii_at_cache(c)
                knob_bm(bm, c + z0 * (rz + lift - 0.0002), z0, (c1 - c0).normalized(), 0.0042, 0.0034)
        parts.append(piece(nm, coll, build, weight=w, mat=0))

    def bend(fn, j, a, b, h):
        pts, dirs, _ = digit_axis(fn)
        return dict(a=a, b=b, joint=pts[j].copy(), dir=(dirs[j - 1] + dirs[j]).normalized(), h=h)

    for fn in ('Index', 'Middle', 'Ring', 'Little'):
        pts, dirs, _ = digit_axis(fn)
        L = [(pts[i + 1] - pts[i]).length for i in range(3)]
        radii_at_cache = lambda c, fn=fn: radii_at(fn, c)[1]
        # knuckle lame under the knuckle plate and the first finger plate
        plate(f'{name}_{fn}MCP', stations(fn, 0, -0.003, 0.0090, 3), dict(a='Hand', b=fn + 'Proximal', joint=pts[0].copy(), dir=dirs[0].copy(), h=0.0060),
              lift=BRIDGE, width=0.86, thick=THICK_B)
        plate(f'{name}_{fn}Proximal', stations(fn, 0, 0.0035, L[0] - 0.0010, 2), fn + 'Proximal', boss=0.34, rivets=(0.78,))
        for j, half, h in ((1, 0.0085, 0.0060), (2, 0.0070, 0.0048)):
            dj = (dirs[j - 1] + dirs[j]).normalized()
            seg_b = fn + ('Intermediate' if j == 1 else 'Distal')
            seg_a = fn + ('Proximal' if j == 1 else 'Intermediate')
            plate(f'{name}_{fn}J{j}', stations(fn, 0, -half, half, 4, d=dj, origin=pts[j]), bend(fn, j, seg_a, seg_b, h),
                  lift=BRIDGE, width=0.86, thick=THICK_B)
        plate(f'{name}_{fn}Intermediate', stations(fn, 1, 0.0010, L[1] - 0.0010, 1), fn + 'Intermediate', rivets=(0.5,))
        plate(f'{name}_{fn}Tip', stations(fn, 2, 0.0010, L[2] + 0.0030, 3), fn + 'Distal', tip=True, rivets=(0.30,))

    # thumb: wing plate over the metacarpal, then plates and bending joint lames as on the fingers
    tp, tdirs, _ = digit_axis('Thumb')
    TL = [(tp[i + 1] - tp[i]).length for i in range(3)]
    radii_at_cache = lambda c: radii_at('Thumb', c)[1]
    wing = [(c, x, z, rx + 0.0060, rz) for c, x, z, rx, rz in stations('Thumb', 0, 0.008, TL[0] - 0.0010, 2)]
    plate(f'{name}_ThumbWing', wing, 'ThumbProximal', lift=0.0075, width=1.0, thick=0.0017, rivets=(0.25, 0.75))
    for j, half, h in ((1, 0.0080, 0.0060), (2, 0.0075, 0.0052)):
        dj = (tdirs[j - 1] + tdirs[j]).normalized()
        a = 'ThumbProximal' if j == 1 else 'ThumbIntermediate'
        b = 'ThumbIntermediate' if j == 1 else 'ThumbDistal'
        plate(f'{name}_ThumbJ{j}', stations('Thumb', 0, -half, half, 4, d=dj, origin=tp[j]), bend('Thumb', j, a, b, h),
              lift=BRIDGE, width=0.86, thick=THICK_B)
    plate(f'{name}_ThumbIntermediate', stations('Thumb', 1, 0.0012, TL[1] - 0.0010, 2), 'ThumbIntermediate', boss=0.40, rivets=(0.82,))
    plate(f'{name}_ThumbDistal', stations('Thumb', 2, 0.0010, TL[2] + 0.0030, 3), 'ThumbDistal', tip=True, rivets=(0.30,))
    return join(parts, name)


# --------------------------------------------------------------------------- materials, armature, mirroring

def material(name, rgb, rough, metal=0.0):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs['Base Color'].default_value = (*rgb, 1)
    bsdf.inputs['Roughness'].default_value = rough
    bsdf.inputs['Metallic'].default_value = metal
    attr = m.node_tree.nodes.new('ShaderNodeAttribute')
    attr.attribute_name = 'Grit'
    mix = m.node_tree.nodes.new('ShaderNodeMix')
    mix.data_type = 'RGBA'
    mix.blend_type = 'MULTIPLY'
    mix.inputs['Factor'].default_value = 1.0
    mix.inputs[6].default_value = (*rgb, 1)
    m.node_tree.links.new(attr.outputs['Color'], mix.inputs[7])
    m.node_tree.links.new(mix.outputs[2], bsdf.inputs['Base Color'])
    m.diffuse_color = (*rgb, 1)
    return m


def grit(ob, seed, amp=0.10):
    """Per-face value variation, as on the faceted study assets."""
    me = ob.data
    if 'Grit' in me.color_attributes:
        me.color_attributes.remove(me.color_attributes['Grit'])
    ca = me.color_attributes.new('Grit', 'BYTE_COLOR', 'CORNER')
    rnd = random.Random(seed)
    for p in me.polygons:
        k = 1.0 - amp + rnd.random() * amp * 1.3
        for li in p.loop_indices:
            ca.data[li].color = (k, k, k, 1)


def finish(ob, mats, seed, amp=0.10):
    me = ob.data
    me.name = ob.name
    if [m.name for m in me.materials] != [m.name for m in mats]:
        me.materials.clear()
        for m in mats:
            me.materials.append(m)
    for p in me.polygons:
        p.use_smooth = False
    grit(ob, seed, amp)
    for a in ('part_id', 'jc'):
        if a in me.attributes:
            me.attributes.remove(me.attributes[a])
    bpy.context.view_layer.objects.active = ob
    try:
        with override(ob):
            bpy.ops.object.mode_set(mode='EDIT')
            bpy.ops.mesh.select_all(action='SELECT')
            bpy.ops.uv.smart_project(angle_limit=math.radians(55), island_margin=0.004)
            bpy.ops.object.mode_set(mode='OBJECT')
    except Exception as ex:
        print('uv skipped', ob.name, ex)


def mirror_copy(ob, name, coll):
    me = ob.data.copy()
    me.name = name
    me.transform(Matrix.Scale(-1, 4, V((1, 0, 0))))
    me.flip_normals()
    nob = bpy.data.objects.new(name, me)
    coll.objects.link(nob)
    # vertex group names live on the mesh: rename, never add a second set
    for g in nob.vertex_groups:
        g.name = g.name.replace('Right', 'Left', 1)
    return nob


def build_armature(coll):
    arm = bpy.data.armatures.new('FirstPersonArmsRig')
    ob = bpy.data.objects.new('FirstPersonArmsRig', arm)
    coll.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    with override(ob):
        bpy.ops.object.mode_set(mode='EDIT')
    eb = arm.edit_bones
    root = eb.new('Root'); root.head = V((0, -0.27, 0)); root.tail = V((0, -0.22, 0))
    for side, sx in (('R', 1), ('L', -1)):
        off = V((sx * ARM_X, 0, 0))

        def P(p):
            return V((sx * p.x, p.y, p.z)) + off

        def mk(n, h, t, parent, dorsal):
            b = eb.new(bone(side, n))
            b.head, b.tail = P(h), P(t)
            b.parent = parent
            b.use_connect = False
            b.align_roll(V((sx * dorsal.x, dorsal.y, dorsal.z)))
            return b
        fa = mk('LowerArm', ELBOW, WRIST, root, V((0, 0, 1)))
        hd = mk('Hand', WRIST, FINGERS['Middle']['base'], fa, V((0, 0, 1)))
        for fn in ('Index', 'Middle', 'Ring', 'Little'):
            pts, dirs = finger_joints(FINGERS[fn])
            par = hd
            for i, seg in enumerate(('Proximal', 'Intermediate', 'Distal')):
                _, z = frame(dirs[i])
                par = mk(fn + seg, pts[i], pts[i + 1], par, z)
        pts, dirs = thumb_joints()
        par = hd
        for i, seg in enumerate(('ThumbProximal', 'ThumbIntermediate', 'ThumbDistal')):
            _, z = frame(dirs[i], THUMB['roll'])
            par = mk(seg, pts[i], pts[i + 1], par, z)
    with override(ob):
        bpy.ops.object.mode_set(mode='OBJECT')
    ob.show_in_front = True
    return ob


def bind(ob, rig):
    ob.parent = rig
    m = ob.modifiers.new('Armature', 'ARMATURE')
    m.object = rig


def review_action(rig):
    """Rest, grip, fist with flexed wrist, open spread: for deformation and clipping review."""
    poses = {
        1: {},
        12: dict(curl=(62, 82, 45), thumb=(10, 35, 40), wrist=0),
        24: dict(curl=(85, 100, 60), thumb=(18, 50, 55), wrist=35),
        36: dict(curl=(-8, -4, 0), thumb=(-12, -8, -5), wrist=-30, spread=10),
    }
    for fr, ps in poses.items():
        for side in ('R', 'L'):
            for fn, spread in (('Index', 1), ('Middle', 0), ('Ring', -1), ('Little', -2)):
                for i, seg in enumerate(('Proximal', 'Intermediate', 'Distal')):
                    pb = rig.pose.bones[bone(side, fn + seg)]
                    pb.rotation_mode = 'XYZ'
                    c = ps.get('curl', (0, 0, 0))[i]
                    s = ps.get('spread', 0) * spread * (1 if i == 0 else 0)
                    pb.rotation_euler = (-math.radians(c), 0, math.radians(s) * (1 if side == 'R' else -1))
                    pb.keyframe_insert('rotation_euler', frame=fr)
            for i, seg in enumerate(('ThumbProximal', 'ThumbIntermediate', 'ThumbDistal')):
                pb = rig.pose.bones[bone(side, seg)]
                pb.rotation_mode = 'XYZ'
                pb.rotation_euler = (-math.radians(ps.get('thumb', (0, 0, 0))[i]), 0, 0)
                pb.keyframe_insert('rotation_euler', frame=fr)
            pb = rig.pose.bones[bone(side, 'Hand')]
            pb.rotation_mode = 'XYZ'
            pb.rotation_euler = (-math.radians(ps.get('wrist', 0)), 0, 0)
            pb.keyframe_insert('rotation_euler', frame=fr)
    rig.animation_data.action.name = 'Review'
    bpy.context.scene.frame_start, bpy.context.scene.frame_end = 1, 36


def tris(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


# --------------------------------------------------------------------------- main

def main():
    global CH, CURRENT_MATS
    clear()
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    CH = chains()
    cols = {}
    for n in ('Rig', 'Bare', 'Metal', 'Leather', 'Velvet', 'Work'):
        c = bpy.data.collections.new(n)
        scene.collection.children.link(c)
        cols[n] = c

    M = dict(skin=material('FP_Skin', (0.70, 0.50, 0.40), 0.62), nail=material('FP_Nail', (0.80, 0.63, 0.56), 0.40),
             iron=material('FP_Iron', (0.46, 0.46, 0.47), 0.42, 0.92), darkleather=material('FP_LeatherDark', (0.10, 0.07, 0.05), 0.72),
             leather=material('FP_Leather', (0.33, 0.19, 0.10), 0.62), leather2=material('FP_LeatherPanel', (0.22, 0.12, 0.06), 0.55),
             brass=material('FP_Brass', (0.66, 0.48, 0.20), 0.38, 1.0), velvet=material('FP_Velvet', (0.15, 0.018, 0.045), 0.90),
             gold=material('FP_Gold', (1.0, 0.77, 0.34), 0.36, 1.0), silk=material('FP_SilkLining', (0.62, 0.50, 0.28), 0.42),
             gem=material('FP_Sapphire', (0.10, 0.26, 0.78), 0.08))
    parts = build_parts(cols['Work'])
    base = fuse(parts, cols['Work'])
    base.name = 'GloveBase_R'
    part_of = assign_parts(base, parts)
    skin(base, part_of)

    bare = base.copy()
    bare.data = base.data.copy()
    bare.name = 'Hands_Bare_R'
    cols['Bare'].objects.link(bare)
    bare.data.materials.clear()
    for m in (M['skin'], M['nail']):
        bare.data.materials.append(m)
    bp = assign_parts(bare, parts)
    nails = inset_nails(bare, bp)
    bp = assign_parts(bare, parts)
    skin(bare, bp)

    SET = dict(metal=[M['iron'], M['darkleather']], leather=[M['leather'], M['leather2'], M['brass']],
               velvet=[M['velvet'], M['gold'], M['silk'], M['gem']])
    CURRENT_MATS = SET['metal']
    metal = build_metal(base, cols['Metal'])
    CURRENT_MATS = SET['leather']
    leather = build_leather(base, cols['Leather'])
    CURRENT_MATS = SET['velvet']
    velvet = build_velvet(base, cols['Velvet'])
    CURRENT_MATS = []
    finish(bare, [M['skin'], M['nail']], 1)
    finish(metal, SET['metal'], 2)
    finish(leather, SET['leather'], 3)
    finish(velvet, SET['velvet'], 4, amp=0.035)

    rig = build_armature(cols['Rig'])
    result = dict(nails=nails, objects={})
    for ob, col in ((bare, 'Bare'), (metal, 'Metal'), (leather, 'Leather'), (velvet, 'Velvet')):
        ob.data.transform(Matrix.Translation(V((ARM_X, 0, 0))))
        left = mirror_copy(ob, ob.name[:-2] + '_L', cols[col])
        for o in (ob, left):
            bind(o, rig)
            result['objects'][o.name] = dict(triangles=tris(o), materials=[m.name for m in o.data.materials],
                                             groups=len(o.vertex_groups))
    review_action(rig)

    for n in ('Work',):
        for o in list(cols[n].objects):
            bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.collections.remove(cols[n])
    for me in [m for m in bpy.data.meshes if m.users == 0]:
        bpy.data.meshes.remove(me)

    sets = {'Bare': ['Hands_Bare_R', 'Hands_Bare_L'], 'Metal': ['Gloves_Metal_R', 'Gloves_Metal_L'],
            'Leather': ['Gloves_Leather_R', 'Gloves_Leather_L'], 'Velvet': ['Gloves_Velvet_R', 'Gloves_Velvet_L']}
    result['sets'] = {k: sum(result['objects'][o]['triangles'] for o in v) for k, v in sets.items()}
    result['bones'] = len(rig.data.bones)
    OUT.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'FirstPersonHands.blend'))
    bpy.ops.object.select_all(action='DESELECT')
    for o in scene.objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(OUT / 'FirstPersonHands.fbx'), use_selection=True,
                             object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False, axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL', bake_anim=True, bake_anim_use_all_actions=True,
                             bake_anim_use_nla_strips=False, bake_anim_simplify_factor=0, use_triangles=True,
                             mesh_smooth_type='FACE')
    bpy.ops.export_scene.gltf(filepath=str(OUT / 'FirstPersonHands.glb'), export_format='GLB', use_selection=True,
                              export_animations=True, export_skins=True)
    (OUT / 'FirstPersonHands.json').write_text(json.dumps(result, indent=2))
    print('RESULT', json.dumps(result))


main()
