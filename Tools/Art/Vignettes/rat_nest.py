"""Crypt mini-map RAT NEST (second version): low carrier mound buried in thin shredded cloth, straw, parchment,
with a sleeping rat in the hollow, a dead rat on the rim, gnawed bones, candle stubs and droppings.

Run headless:  powershell -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/Vignettes/rat_nest.py
Writes:        Assets/DakaDakaCryptDemo/Models/Vignettes/RatNest.fbx, SourceArt/Original/Vignettes/RatNest.blend,
               Logs/acceptance/crypt-minimap/vignettes/RatNest-*.png
Blender frame: front = -Y, up = +Z, origin on the floor at the nest centre.
Colours: sRGB palette LINEARISED (lin) before storing in the FLOAT_COLOR corner attribute "Col"; alpha = kind / 10.
Helpers are copied from camp_and_nest.py (that file is not imported or edited).
"""
import math
import os
import random

import bpy
import bmesh
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "DakaDakaCryptDemo", "Models", "Vignettes")
SRC = os.path.join(ROOT, "SourceArt", "Original", "Vignettes")
REVIEW = os.path.join(ROOT, "Logs", "acceptance", "crypt-minimap", "vignettes")

BONE = [(206, 198, 172), (190, 182, 156), (214, 206, 182)]
CREV = (22, 20, 18)
PARCH = [(206, 190, 150)]
WAX = [(214, 200, 162), (222, 210, 176)]
STRAW = [(168, 146, 92), (168, 146, 92), (150, 130, 80), (150, 130, 80), (150, 124, 82), (138, 114, 76)]
CLOTH_LIGHT = [(150, 124, 82), (138, 114, 76), (110, 90, 60), (98, 74, 40)]
CLOTH_DARK = [(84, 44, 34), (52, 60, 78), (60, 78, 52), (70, 40, 60)]
FUR = [(82, 72, 64), (70, 62, 56)]
PINK = [(150, 112, 104)]
DROP = [(40, 30, 24)]
MOUND_COL = [(110, 92, 64), (98, 82, 58)]


def lin(c):
    c = c / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


# ---------------------------------------------------------------- geometry primitives (copied from camp_and_nest.py)
def absorb(bm, t, M, closed=True):
    vm = {v: bm.verts.new(M @ v.co) for v in t.verts}
    fs = [bm.faces.new([vm[v] for v in f.verts]) for f in t.faces]
    t.free()
    if closed and fs:
        bmesh.ops.recalc_face_normals(bm, faces=fs)
    return fs


def tmat(c, rot=(0, 0, 0)):
    return Matrix.Translation(Vector(c)) @ Euler([math.radians(a) for a in rot], 'XYZ').to_matrix().to_4x4()


def cbox(bm, c, size, rot=(0, 0, 0), taper=1.0):
    t = bmesh.new()
    bmesh.ops.create_cube(t, size=1.0)
    for v in t.verts:
        p = v.co.copy()
        k = taper if p.z > 0 else 1.0
        v.co = Vector((p.x * size[0] * k, p.y * size[1] * k, p.z * size[2]))
    return absorb(bm, t, tmat(c, rot))


def ball(bm, c, radii, u=5, v=3, rot=(0, 0, 0)):
    t = bmesh.new()
    bmesh.ops.create_uvsphere(t, u_segments=u, v_segments=v, radius=1.0)
    for vt in t.verts:
        p = vt.co
        vt.co = Vector((p.x * radii[0], p.y * radii[1], p.z * radii[2]))
    return absorb(bm, t, tmat(c, rot))


def ring(p, d, r, sides, ph=0.5, sq=1.0):
    d = Vector(d).normalized()
    ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
    u = d.cross(ref).normalized()
    w = d.cross(u)
    return [Vector(p) + u * math.cos(2 * math.pi * (i + ph) / sides) * r + w * math.sin(2 * math.pi * (i + ph) / sides) * r * sq
            for i in range(sides)]


def loft(bm, rings, caps=True, closed=True):
    vs = []
    for r in rings:
        vs.append([bm.verts.new(r)] if isinstance(r, Vector) else [bm.verts.new(p) for p in r])
    fs = []
    for a, b in zip(vs, vs[1:]):
        if len(a) == 1 and len(b) == 1:
            continue
        if len(a) == 1:
            n = len(b)
            fs += [bm.faces.new((a[0], b[(i + 1) % n], b[i])) for i in range(n)]
        elif len(b) == 1:
            n = len(a)
            fs += [bm.faces.new((a[i], a[(i + 1) % n], b[0])) for i in range(n)]
        else:
            n = len(a)
            fs += [bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i])) for i in range(n)]
    if caps:
        for v in (vs[0], vs[-1]):
            if len(v) > 2:
                fs.append(bm.faces.new(v))
    if closed and fs:
        bmesh.ops.recalc_face_normals(bm, faces=fs)
    return fs


def bar(bm, a, b, ra, rb=None, sides=6):
    a, b = Vector(a), Vector(b)
    d = b - a
    rb = ra if rb is None else rb
    return loft(bm, [ring(a, d, ra, sides), ring(b, d, rb, sides)])


def flat_poly(bm, c, r, n, yaw, rng, rot=(0, 0, 0), thick=0.004, jit=0.35):
    angs = [2 * math.pi * i / n + rng.uniform(-0.3, 0.3) for i in range(n)]
    pts = [Vector((math.cos(a) * r * rng.uniform(1 - jit, 1.0), math.sin(a) * r * rng.uniform(1 - jit, 1.0) * 0.8, 0)) for a in angs]
    M = tmat(c, (rot[0], rot[1], rot[2] + yaw))
    top = [bm.verts.new(M @ (p + Vector((0, 0, thick)))) for p in pts]
    bot = [bm.verts.new(M @ p) for p in pts]
    ct, cb = bm.verts.new(M @ Vector((0, 0, thick))), bm.verts.new(M @ Vector((0, 0, 0)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((ct, top[i], top[j]))
        bm.faces.new((cb, bot[j], bot[i]))


# ---------------------------------------------------------------- nest layout
HC = Vector((0.06, -0.02))          # centre of the hollow (xy)
HOLLOW_R = 0.165
MA, MB, MROT = 0.395, 0.30, math.radians(20)
H_MOUND = 0.112
RMAX = 0.49                         # nothing but droppings beyond this radius


def r_edge(th):
    """Irregular, lopsided mound outline (radius at world angle th)."""
    t = th - MROT
    e = MA * MB / math.hypot(MB * math.cos(t), MA * math.sin(t))
    return e * (1 + 0.06 * math.sin(3 * th + 1.0) + 0.035 * math.sin(5 * th + 2.3)) * (1 + 0.07 * math.cos(th - 0.6))


def h_mound(x, y):
    d = math.hypot(x, y)
    th = math.atan2(y, x) if d > 1e-6 else 0.0
    rho = d / r_edge(th)
    if rho >= 1.0:
        return 0.0
    h = H_MOUND * (1 - rho * rho) ** 1.5
    dc = math.hypot(x - HC.x, y - HC.y)
    if dc < HOLLOW_R:
        h -= 0.062 * (1 - (dc / HOLLOW_R) ** 3)
    h += 0.016 * math.exp(-((dc - 0.19) / 0.04) ** 2)
    return max(h, 0.0)


BVH = None


def hit(x, y):
    """Height and normal of the carrier mound under (x, y); floor (0, +Z) outside it."""
    r = BVH.ray_cast(Vector((x, y, 1.0)), Vector((0, 0, -1)))
    if r[0] is None:
        return 0.0, Vector((0, 0, 1))
    return r[0].z, r[1].normalized()


class Model:
    def __init__(self, name, seed):
        self.name = name
        self.rng = random.Random(seed)
        self.parts = []
        self.maxr = {}

    def add(self, bm, pal, kind=0, xf=None, fn=None, vary=(0.93, 1.06), once=False, hol=False, dark=True, tag="nest", zmin=None):
        pick = self.rng.choice(pal) if once else None
        if xf is not None:
            bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
        if zmin is not None:
            for v in bm.verts:
                v.co.z = max(v.co.z, zmin)
        bm.normal_update()
        layer = bm.loops.layers.float_color.get("Col") or bm.loops.layers.float_color.new("Col")
        for v in bm.verts:
            self.maxr[tag] = max(self.maxr.get(tag, 0.0), math.hypot(v.co.x, v.co.y))
        for f in bm.faces:
            c, n = f.calc_center_median(), f.normal
            base = (fn(c, n) if fn else None) or pick or self.rng.choice(pal)
            k = self.rng.uniform(*vary)
            if dark and n.z < -0.4:
                k *= 0.55
            if hol:
                d = math.hypot(c.x - HC.x, c.y - HC.y)
                if d < 0.17:
                    k *= 0.62 + 0.38 * (d / 0.17)
            rgb = [min(1.0, lin(min(255.0, ch * k))) for ch in base]
            for lp in f.loops:
                lp[layer] = (rgb[0], rgb[1], rgb[2], kind / 10.0)
        self.parts.append(bm)

    def finish(self):
        total = bmesh.new()
        for bm in self.parts:
            me = bpy.data.meshes.new("tmp")
            bm.to_mesh(me)
            total.from_mesh(me)
            bpy.data.meshes.remove(me)
            bm.free()
        me = bpy.data.meshes.new(self.name)
        total.to_mesh(me)
        total.free()
        for p in me.polygons:
            p.use_smooth = False
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        me.color_attributes.active_color = me.color_attributes["Col"]
        me.color_attributes.render_color_index = me.color_attributes.active_color_index
        return ob


def newbm():
    return bmesh.new()


# ---------------------------------------------------------------- carrier mound
def build_mound(m):
    global BVH
    rng = m.rng
    bm = newbm()
    SEG = 16
    RH = [0.2, 0.38, 0.55, 0.7, 0.84, 1.0]
    ths = [2 * math.pi * j / SEG + rng.uniform(-0.1, 0.1) for j in range(SEG)]
    c = bm.verts.new((0, 0, h_mound(0, 0)))
    rows = []
    for rho in RH:
        row = []
        for th in ths:
            e = r_edge(th) * rho
            x, y = e * math.cos(th), e * math.sin(th)
            z = 0.0 if rho >= 1.0 else max(0.0, h_mound(x, y) + rng.uniform(-0.004, 0.004))
            row.append(bm.verts.new((x, y, z)))
        rows.append(row)
    for j in range(SEG):
        bm.faces.new((c, rows[0][j], rows[0][(j + 1) % SEG]))
    for k in range(len(RH) - 1):
        for j in range(SEG):
            j2 = (j + 1) % SEG
            bm.faces.new((rows[k][j], rows[k + 1][j], rows[k + 1][j2], rows[k][j2]))
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bm.normal_update()
    if sum(f.normal.z for f in bm.faces) < 0:
        bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
    BVH = BVHTree.FromBMesh(bm)
    m.add(bm, MOUND_COL, 0, hol=True, tag="nest")


# ---------------------------------------------------------------- thin double-sided strips (cloth, straw)
def strip(bm, pts, widths, nrm, twist=None, thick=0.0016, jag0=(0.0, 0.0), jag1=(0.0, 0.0)):
    """Two-sided ribbon along pts. widths are half widths (0 = pointed tip). nrm: preferred surface normal per point."""
    n = len(pts)
    top, bot = [], []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        nn = Vector(nrm[i])
        if twist:
            nn = Matrix.Rotation(twist[i], 3, t) @ nn
        nn = (nn - t * nn.dot(t)).normalized()
        side = nn.cross(t)
        w = widths[i]
        jl, jr = jag0 if i == 0 else (jag1 if i == n - 1 else (0.0, 0.0))
        h = nn * thick / 2
        if w < 1e-6:
            top.append((bm.verts.new(p + h),))
            bot.append((bm.verts.new(p - h),))
        else:
            lp, rp = p + side * w + t * jl, p - side * w + t * jr
            top.append((bm.verts.new(rp + h), bm.verts.new(lp + h)))
            bot.append((bm.verts.new(rp - h), bm.verts.new(lp - h)))
    for i in range(n - 1):
        a, b, c, d = top[i], top[i + 1], bot[i], bot[i + 1]
        if len(a) == 2 and len(b) == 2:
            bm.faces.new((a[0], b[0], b[1], a[1]))
            bm.faces.new((c[1], d[1], d[0], c[0]))
        elif len(a) == 2 and len(b) == 1:
            bm.faces.new((a[0], b[0], a[1]))
            bm.faces.new((c[1], d[0], c[0]))


def lay(xy, lift, up_mix=0.3):
    """Lift the xy path onto the mound/floor: returns points and preferred normals."""
    pts, nrm = [], []
    for p in xy:
        z, n = hit(p.x, p.y)
        pts.append(Vector((p.x, p.y, z + lift)))
        nrm.append((n * (1 - up_mix) + Vector((0, 0, 1)) * up_mix).normalized())
    return pts, nrm


def prism(bm, pts, widths, nrm, twist=None, ridge=0.0015):
    """Thin folded blade: flat underside, raised centre ridge (triangular prism section), pointed tip when width 0."""
    n = len(pts)
    rows = []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        nn = Vector(nrm[i])
        if twist:
            nn = Matrix.Rotation(twist[i], 3, t) @ nn
        nn = (nn - t * nn.dot(t)).normalized()
        side = nn.cross(t)
        w = widths[i]
        if w < 1e-6:
            rows.append((bm.verts.new(p + nn * 0.0006),))
        else:
            rows.append((bm.verts.new(p - side * w), bm.verts.new(p + nn * min(ridge, w * 0.6)), bm.verts.new(p + side * w)))
    for i in range(n - 1):
        a, b = rows[i], rows[i + 1]
        if len(b) == 1:
            bm.faces.new((a[0], b[0], a[1]))
            bm.faces.new((a[1], b[0], a[2]))
            bm.faces.new((a[0], a[2], b[0]))
        else:
            bm.faces.new((a[0], b[0], b[1], a[1]))
            bm.faces.new((a[1], b[1], b[2], a[2]))
            bm.faces.new((a[2], b[2], b[0], a[0]))


def path_xy(start, ang, length, nseg, rng, meander=0.12, curl=0.0, rmax=RMAX):
    pts = [Vector(start)]
    a = ang
    step = length / nseg
    for _ in range(nseg):
        a += rng.uniform(-meander, meander) + curl
        p = pts[-1] + Vector((math.cos(a) * step, math.sin(a) * step))
        if p.length > rmax:
            break
        pts.append(p)
    return pts


def polar_pt(rng, lo, hi, th=None):
    th = rng.uniform(0, 2 * math.pi) if th is None else th
    rho = rng.uniform(lo, hi)
    e = r_edge(th) * rho
    return th, Vector((e * math.cos(th), e * math.sin(th)))


RAT_YAW = math.radians(-15)
DEAD_C = [Vector((0, 0))]


def rat_zone(pts, r=0.0):
    """True if any point lies inside the sleeping rat's body ring / tail sector or the dead rat's footprint."""
    for p in pts:
        dx, dy = p.x - HC.x, p.y - HC.y
        d = math.hypot(dx, dy)
        if d < 0.092:
            return True
        if d < 0.128:
            ang = math.degrees(math.atan2(dy, dx) - RAT_YAW)
            ang = (ang + 180) % 360 - 180
            if -108 < ang < 8:
                return True
        if math.hypot(p.x - DEAD_C[0].x, p.y - DEAD_C[0].y) < 0.10:
            return True
    return False


def in_cup(p, r=0.12):
    return math.hypot(p.x - HC.x, p.y - HC.y) < r


# ---------------------------------------------------------------- material builders
def cloth_ribbons(m, count):
    rng = m.rng
    for i in range(count):
        for _ in range(8):
            th, p = polar_pt(rng, 0.25, 0.96)
            if not in_cup(p, 0.09) or rng.random() < 0.05:
                break
        ang = th + rng.choice((0.0, 0.0, 1.57, -1.57, 3.14)) + rng.uniform(-0.5, 0.5)
        length = rng.uniform(0.13, 0.30)
        nseg = 3 if length < 0.2 else 4
        xy = path_xy(p, ang, length, nseg, rng, meander=0.22)
        if len(xy) < 3:
            continue
        w = rng.uniform(0.009, 0.017)
        lift = 0.005 + 0.0012 * (i % 9)
        if rat_zone(xy):
            continue
        pts, nrm = lay(xy, lift)
        ws = [w * rng.uniform(0.85, 1.15) for _ in pts]
        ws[-1] *= 0.7
        tw0 = rng.uniform(-0.5, 0.5)
        dtw = rng.uniform(-0.3, 0.3)
        tw = [max(-0.6, min(0.6, tw0 + dtw * k)) for k in range(len(pts))]
        j0 = (rng.uniform(-0.8, 0.8) * w, rng.uniform(-0.8, 0.8) * w)
        j1 = (rng.uniform(-1.6, 1.6) * w, rng.uniform(-1.6, 1.6) * w)
        pal = CLOTH_LIGHT if rng.random() < 0.55 else CLOTH_DARK
        bm = newbm()
        strip(bm, pts, ws, nrm, tw, jag0=j0, jag1=j1)
        m.add(bm, pal, 0, once=True, hol=True, vary=(0.93, 1.06))


def cup_wall(m, count):
    """Short, narrow, bent cloth/straw strips around the hollow rim, overlapping at different heights (no closed ring)."""
    rng = m.rng
    for k in range(count):
        a = rng.uniform(0, 2 * math.pi)
        rr = rng.uniform(0.16, 0.22)
        span = rng.uniform(0.45, 0.9)
        n = rng.choice((3, 4))
        xy = []
        for s_ in range(n + 1):
            rr += rng.uniform(-0.022, 0.022)
            ang = a + span * s_ / n + rng.uniform(-0.08, 0.08)
            xy.append(Vector((HC.x + rr * math.cos(ang), HC.y + rr * math.sin(ang))))
        if rat_zone(xy):
            continue
        pts, nrm = lay(xy, 0.006 + 0.0045 * (k % 4), 0.5)
        w = rng.uniform(0.005, 0.009)
        ws = [w * rng.uniform(0.8, 1.2) for _ in pts]
        ws[-1] *= 0.5
        tw = [rng.uniform(-0.5, 0.5) for _ in pts]
        bm = newbm()
        strip(bm, pts, ws, nrm, tw, jag0=(rng.uniform(-w, w), rng.uniform(-w, w)), jag1=(rng.uniform(-2 * w, 2 * w), rng.uniform(-2 * w, 2 * w)))
        m.add(bm, CLOTH_LIGHT + STRAW[:2], 0, once=True, hol=True)


def tufts(m, count, spacing=0.088):
    """Low flattened fluff clumps (burlap / straw) spread by dart throwing over the whole mound."""
    rng = m.rng
    placed = []
    tries = 0
    while len(placed) < count and tries < 4000:
        tries += 1
        th, p = polar_pt(rng, 0.05, 1.0)
        if rat_zone([p]) or any((p - q).length < spacing for q in placed):
            continue
        placed.append(p)
        z, _ = hit(p.x, p.y)
        rx, ry, rz = rng.uniform(0.022, 0.034), rng.uniform(0.016, 0.026), rng.uniform(0.0085, 0.013)
        bm = newbm()
        ball(bm, (p.x, p.y, z + rz * 0.55), (rx, ry, rz), 4, 2, rot=(rng.uniform(-8, 8), rng.uniform(-8, 8), rng.uniform(0, 180)))
        m.add(bm, STRAW[:4] + CLOTH_LIGHT[:2], 0, once=True, hol=True, vary=(0.93, 1.06))
    return len(placed)


def straw_cover(m, count, rlo, rhi):
    """Short blades laid densely on the cup walls / flanks (annulus around the hollow centre)."""
    rng = m.rng
    done = 0
    tries = 0
    while done < count and tries < 3000:
        tries += 1
        a = rng.uniform(0, 2 * math.pi)
        rr = rng.uniform(rlo, rhi)
        p = Vector((HC.x + rr * math.cos(a), HC.y + rr * math.sin(a)))
        if p.length > 0.46:
            continue
        ang = rng.uniform(0, 2 * math.pi)
        xy = path_xy(p, ang, rng.uniform(0.06, 0.10), 1, rng, meander=0.1)
        if len(xy) < 2 or rat_zone(xy):
            continue
        pts, nrm = lay(xy, 0.006 + rng.uniform(0, 0.008), 0.3)
        w = rng.uniform(0.0035, 0.0055)
        bm = newbm()
        prism(bm, pts, [w, 0.0], nrm, [rng.uniform(-0.6, 0.6)] * 2)
        m.add(bm, STRAW, 0, once=True, hol=True)
        done += 1


def cloth_bits(m, count):
    """Small shredded cloth snippets on the cup walls."""
    rng = m.rng
    done = 0
    tries = 0
    while done < count and tries < 2000:
        tries += 1
        a = rng.uniform(0, 2 * math.pi)
        rr = rng.uniform(0.10, 0.24)
        p = Vector((HC.x + rr * math.cos(a), HC.y + rr * math.sin(a)))
        xy = path_xy(p, rng.uniform(0, 6.28), rng.uniform(0.05, 0.09), 1, rng, meander=0.1)
        if len(xy) < 2 or rat_zone(xy) or xy[-1].length > 0.46:
            continue
        pts, nrm = lay(xy, 0.007 + 0.002 * (done % 3), 0.4)
        w = rng.uniform(0.007, 0.011)
        bm = newbm()
        strip(bm, pts, [w, w * 0.8], nrm, [rng.uniform(-0.4, 0.4)] * 2, jag0=(rng.uniform(-w, w), rng.uniform(-w, w)), jag1=(rng.uniform(-w, w), rng.uniform(-w, w)))
        m.add(bm, CLOTH_LIGHT + CLOTH_DARK[:1], 0, once=True, hol=True)
        done += 1


def rag_tails(m, ang, cloth_pal, nseg=6):
    """One long rag spilling off the rim onto the floor, frayed at the end."""
    rng = m.rng
    th = ang
    start = Vector((r_edge(th) * 0.52 * math.cos(th), r_edge(th) * 0.52 * math.sin(th)))
    xy = path_xy(start, th + 0.25, 0.235, nseg, rng, meander=0.16, curl=-0.07)
    pts, nrm = lay(xy, 0.005, 0.3)
    n = len(pts)
    ws = [0.021 - 0.005 * k / (n - 1) for k in range(n)]
    tw = [0.25 * math.sin(k * 1.3) for k in range(n)]
    bm = newbm()
    strip(bm, pts, ws, nrm, tw, jag0=(0.0, 0.01), jag1=(0.006, -0.012))
    m.add(bm, cloth_pal, 0, once=True)
    # frayed threads at the end
    p_end = xy[-1]
    a_end = math.atan2(xy[-1].y - xy[-2].y, xy[-1].x - xy[-2].x)
    for k, da in enumerate((-0.35, 0.0, 0.3)):
        l = rng.uniform(0.045, 0.08)
        f = path_xy(p_end + Vector((0, 0)), a_end + da, l, 2, rng, meander=0.1, rmax=RMAX + 0.005)
        if len(f) < 2:
            continue
        fp, fn_ = lay(f, 0.0045 + 0.0007 * k, 0.3)
        bm = newbm()
        strip(bm, fp, [0.0045 - 0.0006 * k] * (len(fp) - 1) + [0.0], fn_)
        m.add(bm, cloth_pal, 0, once=True)


def straw_lying(m, count):
    rng = m.rng
    for i in range(count):
        for _ in range(8):
            th, p = polar_pt(rng, 0.05, 1.0)
            if not in_cup(p, 0.09) or rng.random() < 0.04:
                break
        ang = th + rng.uniform(-0.9, 0.9) if rng.random() < 0.55 else rng.uniform(0, 2 * math.pi)
        length = rng.uniform(0.08, 0.14)
        xy = path_xy(p, ang, length, 1, rng, meander=0.1)
        if len(xy) < 2 or rat_zone(xy):
            continue
        pts, nrm = lay(xy, 0.006 + rng.uniform(0, 0.012), 0.3)
        w = rng.uniform(0.0035, 0.0055)
        bm = newbm()
        prism(bm, pts, [w, 0.0], nrm, [rng.uniform(-0.6, 0.6)] * 2)
        m.add(bm, STRAW, 0, once=True, hol=True, vary=(0.93, 1.06))


def straw_sticking(m, count_rim, count_cup):
    """Blades poking up and outward: the ragged, hairy silhouette."""
    rng = m.rng
    jobs = []
    for _ in range(count_rim):
        th, p = polar_pt(rng, 0.62, 1.0)
        jobs.append((p, th, rng.uniform(math.radians(6), math.radians(34)), rng.uniform(0.09, 0.18)))
    for _ in range(count_cup):
        a = rng.uniform(0, 2 * math.pi)
        rr = rng.uniform(0.17, 0.215)
        p = Vector((HC.x + rr * math.cos(a), HC.y + rr * math.sin(a)))
        jobs.append((p, a, rng.uniform(math.radians(18), math.radians(42)), rng.uniform(0.08, 0.14)))
    for p, az, el, L in jobs:
        az += rng.uniform(-0.7, 0.7)
        z0, n0 = hit(p.x, p.y)
        z0 += 0.006
        # shorten so the tip stays inside the footprint
        while True:
            tip = p + Vector((math.cos(az), math.sin(az))) * math.cos(el) * L
            if tip.length <= RMAX or L < 0.04:
                break
            L *= 0.9
        g = L * rng.uniform(0.12, 0.35)
        pts, nrm = [], []
        for s in (0.0, 0.5, 1.0):
            q = p + Vector((math.cos(az), math.sin(az))) * math.cos(el) * L * s
            z = z0 + math.sin(el) * L * s - g * s * s
            zs = hit(q.x, q.y)[0]
            pts.append(Vector((q.x, q.y, max(z, zs + 0.004))))
            nrm.append(Vector((0, 0, 1)))
        w = rng.uniform(0.0034, 0.0052)
        bm = newbm()
        prism(bm, pts, [w, w * 0.7, 0.0], nrm, [rng.uniform(-1.2, 1.2)] * 3)
        m.add(bm, STRAW, 0, once=True, hol=True, vary=(0.93, 1.06))


def parchment(m, count):
    rng = m.rng
    for _ in range(count):
        th, p = polar_pt(rng, 0.45, 0.98)
        z, n = hit(p.x, p.y)
        gx, gy = -n.x / max(n.z, 0.3), -n.y / max(n.z, 0.3)
        bm = newbm()
        flat_poly(bm, (p.x, p.y, z + 0.0085 + rng.uniform(0, 0.006)), rng.uniform(0.03, 0.05), 5, rng.uniform(0, 360), rng,
                  rot=(math.degrees(math.atan(gy)) * 0.9, -math.degrees(math.atan(gx)) * 0.9, 0), thick=0.003, jit=0.4)
        m.add(bm, PARCH, 0, once=True, hol=True)


# ---------------------------------------------------------------- bones, skull, candles, droppings
def surf_min(c, rad, n=6):
    return min(hit(c.x + rad * math.cos(2 * math.pi * k / n), c.y + rad * math.sin(2 * math.pi * k / n))[0] for k in range(n))


def gnawed_bone(m, centre_xy, yaw, length, r=0.0045, knobs=2):
    p = Vector(centre_xy)
    z = hit(p.x, p.y)[0] + r + 0.004
    d = Vector((math.cos(yaw), math.sin(yaw), 0.0))
    a, b = Vector((p.x, p.y, z)) - d * length / 2, Vector((p.x, p.y, z)) + d * length / 2
    bm = newbm()
    bar(bm, a, b, r, r * 0.85, 4)
    side = Vector((-d.y, d.x, 0.0))
    ball(bm, a, (r * 1.7,) * 3, 4, 2)
    if knobs == 2:
        ball(bm, b + side * r * 0.4, (r * 1.6,) * 3, 4, 2)
    m.add(bm, BONE, 0, once=True, hol=True, vary=(0.93, 1.06))


def tiny_skull(m, centre_xy, yaw):
    p = Vector(centre_xy)
    z = surf_min(p, 0.02) + 0.019
    M = tmat((p.x, p.y, z), (8, 12, math.degrees(yaw)))
    bm = newbm()
    ball(bm, (0, 0, 0), (0.019, 0.024, 0.017), 6, 3)
    cbox(bm, (0, -0.026, -0.006), (0.014, 0.022, 0.011), taper=0.85)
    Mi = M.inverted()

    def fn(c, n):
        l = Mi @ c
        if l.y < -0.012 and 0.005 < abs(l.x) < 0.016 and -0.004 < l.z < 0.012:
            return CREV
        return None
    m.add(bm, BONE, 0, xf=M, fn=fn, once=True, hol=False, vary=(0.93, 1.06))


def candle_stub(m, centre_xy, lying, yaw, h=0.042, r=0.0125, chew=0.013):
    rng = m.rng
    p = Vector(centre_xy)
    bm = newbm()
    top = ring((0, 0, h), (0, 0, 1), r, 6)
    top = [Vector((v.x, v.y, v.z - (chew if i in (1, 2) else (chew * 0.4 if i == 3 else 0.0)))) for i, v in enumerate(top)]
    loft(bm, [ring((0, 0, 0), (0, 0, 1), r * 1.04, 6), ring((0, 0, h * 0.5), (0, 0, 1), r * 0.97, 6), top])
    ball(bm, (r * 0.95, 0, h * 0.45), (0.0035, 0.0035, 0.009), 4, 2)    # wax drip
    wick = newbm()
    bar(wick, (0, 0, h - 0.004), (0.002, 0, h + 0.012), 0.0018, 0.0012, 3)
    if lying:
        z = hit(p.x, p.y)[0] + r + 0.002
        M = tmat((p.x, p.y, z), (0, 90, math.degrees(yaw)))
        M = M @ Matrix.Translation((0, 0, -h / 2))
    else:
        z = surf_min(p, r * 1.1) - 0.002
        M = tmat((p.x, p.y, z), (rng.uniform(-3, 3), rng.uniform(-3, 3), math.degrees(yaw)))
    m.add(bm, WAX, 0, xf=M, once=True, hol=False, vary=(0.93, 1.06))
    m.add(wick, [(40, 28, 24)], 0, xf=M, hol=False, dark=False)


def droppings(m, count):
    rng = m.rng
    bm = newbm()
    for _ in range(count):
        th = rng.uniform(0, 2 * math.pi)
        r = min(r_edge(th) + rng.uniform(0.0, 0.09), 0.54)
        x, y = r * math.cos(th), r * math.sin(th)
        ball(bm, (x, y, hit(x, y)[0] + 0.0035), (0.0085, 0.004, 0.0038), 3, 2, rot=(0, 0, rng.uniform(0, 180)))
    m.add(bm, DROP, 0, dark=False, tag="droppings")


# ---------------------------------------------------------------- rats
def rot_yaw(v, yaw):
    c, s = math.cos(yaw), math.sin(yaw)
    return Vector((v.x * c - v.y * s, v.x * s + v.y * c))


def sleeping_rat(m):
    """Adult rat curled on its belly in the hollow; the head leaves the curl and faces the camera side (-Y)."""
    yaw = RAT_YAW
    R, sq = 0.052, 0.92

    def lw(x, y):
        return HC + rot_yaw(Vector((x, y)), yaw)

    def body_pt(a, rr=R):
        return Vector((rr * math.cos(a), rr * math.sin(a)))

    def tang(a):
        return Vector((-math.sin(a), math.cos(a), 0.0))

    zs = []
    for k in range(14):
        a = math.radians(5 + k * 18)
        for rr in (R - 0.03, R, R + 0.03):
            w = lw(rr * math.cos(a), rr * math.sin(a))
            zs.append(hit(w.x, w.y)[0])
    zb = max(zs) - 0.005
    body = [(5, 0.023), (40, 0.031), (75, 0.034), (110, 0.033), (145, 0.030), (180, 0.027), (206, 0.0225), (221, 0.020)]
    a0 = math.radians(body[0][0])
    pole = body_pt(a0) - tang(a0).xy * 0.017
    rings = [Vector((pole.x, pole.y, body[0][1] * sq * 0.9))]
    for adeg, r in body:
        a = math.radians(adeg)
        p = body_pt(a)
        rings.append(ring(Vector((p.x, p.y, r * sq)), tang(a), r, 6, sq=sq))
    a_n = math.radians(221)
    pn = body_pt(a_n)
    t2 = tang(a_n).xy.normalized()
    perp = Vector((-t2.y, t2.x))
    for d, r in ((0.02, 0.025), (0.04, 0.021), (0.055, 0.0125)):
        c = pn + t2 * d
        rings.append(ring(Vector((c.x, c.y, r * sq + 0.011)), Vector((t2.x, t2.y, -0.12)), r, 6, sq=sq))
    tc = pn + t2 * 0.067
    rings.append(Vector((tc.x, tc.y, 0.020)))
    bm = newbm()
    loft(bm, rings)
    M = tmat((HC.x, HC.y, zb), (0, 0, math.degrees(yaw)))
    m.add(bm, FUR, 0, xf=M, hol=False, tag="rat")
    # ears (round, pink-grey, upright)
    for sgn in (-1, 1):
        c = pn + t2 * 0.010 + perp * sgn * 0.019
        ctr = Vector((c.x, c.y, 0.060))
        nrm = (Vector((0, 0, 1)) * 0.85 + Vector((perp.x, perp.y, 0)) * sgn * 0.4).normalized()
        up = (Vector((0, 0, 1)) - nrm * nrm.z).normalized()
        sd = nrm.cross(up)
        B = Matrix((sd, nrm, up)).transposed()
        bm = newbm()
        t = bmesh.new()
        bmesh.ops.create_uvsphere(t, u_segments=6, v_segments=2, radius=1.0)
        for v in t.verts:
            v.co = Vector((v.co.x * 0.0165, v.co.y * 0.0042, v.co.z * 0.0185))
        absorb(bm, t, Matrix.Translation(ctr) @ B.to_4x4())
        m.add(bm, PINK, 6, xf=M, hol=False, tag="rat")
    # small nose, paws
    bm = newbm()
    nc = pn + t2 * 0.0695
    ball(bm, (nc.x, nc.y, 0.0215), (0.0042, 0.0042, 0.0038), 4, 2)
    yawd = math.degrees(math.atan2(t2.y, t2.x))
    for sgn in (-1, 1):
        pp = pn + t2 * 0.022 + perp * sgn * 0.013
        ball(bm, (pp.x, pp.y, 0.007), (0.009, 0.006, 0.0045), 4, 2, rot=(0, 0, yawd))
    ph = body_pt(math.radians(42), R - 0.032)
    ball(bm, (ph.x, ph.y, 0.007), (0.015, 0.0065, 0.005), 4, 2, rot=(0, 0, 42))
    m.add(bm, PINK, 6, xf=M, hol=False, tag="rat")
    # closed eye slit on the camera-facing side of the head
    ec = pn + t2 * 0.032 - perp * 0.0215
    bm = newbm()
    cbox(bm, (ec.x, ec.y, 0.0325), (0.0095, 0.003, 0.0028), rot=(0, 0, yawd))
    m.add(bm, [CREV], 0, xf=M, hol=False, dark=False, tag="rat")
    # tail wraps round the outside from the rump
    pts = []
    for adeg, rr in ((-12, 0.058), (-30, 0.100), (-46, 0.112), (-62, 0.114), (-78, 0.110), (-92, 0.104)):
        a = math.radians(adeg)
        w = lw(rr * math.cos(a), rr * math.sin(a))
        zt = max(hit(w.x, w.y)[0] - zb + 0.0055, 0.0055)
        pts.append(Vector((rr * math.cos(a), rr * math.sin(a), zt)))
    rad = [0.0068, 0.0062, 0.0055, 0.0048, 0.0036, 0.0022]
    bm = newbm()
    loft(bm, [ring(p, (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]), rad[i], 3) for i, p in enumerate(pts)])
    m.add(bm, PINK, 6, xf=M, hol=False, tag="rat")


def limb(bm, pts, radii):
    rings = [ring(p, pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)], radii[i], 3) for i, p in enumerate(pts)]
    loft(bm, rings)


def dead_rat(m, alpha_deg, rho):
    """Rat lying stiff on its side at the rim, belly outward, legs rigid with knee/hock bends, tail straight."""
    a = math.radians(alpha_deg)
    e = r_edge(a) * rho
    cx, cy = e * math.cos(a), e * math.sin(a)
    psi = a - math.pi / 2
    probes = {}
    for nm, (lx, ly) in {"xp": (0.08, 0), "xm": (-0.08, 0), "yp": (0, 0.05), "ym": (0, -0.05)}.items():
        q = rot_yaw(Vector((lx, ly)), psi)
        z, _ = hit(cx + q.x, cy + q.y)
        probes[nm] = Vector((cx + q.x, cy + q.y, z))
    nrm = ((probes["xp"] - probes["xm"]).cross(probes["yp"] - probes["ym"])).normalized()
    if nrm.z < 0:
        nrm = -nrm
    zc = sum(p.z for p in probes.values()) / 4 - 0.002
    q = Vector((0, 0, 1)).rotation_difference(nrm)
    M = Matrix.Translation((cx, cy, zc)) @ q.to_matrix().to_4x4() @ Euler((0, 0, psi), 'XYZ').to_matrix().to_4x4()
    sq = 0.88
    # (x, radius): haunch, belly bulge, shoulder, narrow neck, head, long pointed snout
    spec = [(-0.078, 0.030), (-0.050, 0.043), (-0.018, 0.040), (0.016, 0.044), (0.046, 0.037), (0.066, 0.025),
            (0.084, 0.0245), (0.104, 0.023), (0.124, 0.016), (0.142, 0.0075)]
    rings = [Vector((-0.097, 0, 0.026 * sq))]
    for x, r in spec:
        rings.append(ring(Vector((x, 0, r * sq)), (1, 0, 0), r, 6, sq=sq))
    rings.append(Vector((0.153, 0.002, 0.0085)))
    bm = newbm()
    loft(bm, rings)
    m.add(bm, FUR, 0, xf=M, hol=False, tag="rat", zmin=0.0)
    legs = [[(0.058, 0.028, 0.034), (0.075, 0.075, 0.056), (0.100, 0.104, 0.060)],
            [(0.050, 0.028, 0.012), (0.066, 0.072, 0.010), (0.092, 0.098, 0.007)],
            [(-0.040, 0.030, 0.038), (-0.058, 0.082, 0.064), (-0.092, 0.108, 0.050)],
            [(-0.046, 0.030, 0.012), (-0.058, 0.078, 0.010), (-0.088, 0.102, 0.007)]]
    bm = newbm()
    for pts_ in legs:
        limb(bm, [Vector(p) for p in pts_], (0.0075, 0.0052, 0.0034))
    m.add(bm, FUR, 0, xf=M, hol=False, tag="rat", zmin=0.0)
    bm = newbm()
    for pts_ in legs:
        e_ = pts_[-1]
        ball(bm, (e_[0], e_[1] + 0.004, e_[2]), (0.0065, 0.0085, 0.0038), 3, 2)
    ball(bm, (0.090, -0.012, 0.0455), (0.0125, 0.0125, 0.0028), 6, 2, rot=(0, 0, 20))
    ball(bm, (0.090, -0.012, 0.0045), (0.0125, 0.0125, 0.0028), 6, 2, rot=(0, 0, -20))
    ball(bm, (0.1545, 0.002, 0.0085), (0.0042, 0.0038, 0.0036), 4, 2)
    tail = [Vector((-0.090, 0.0, 0.024)), Vector((-0.17, 0.004, 0.0062)), Vector((-0.265, 0.01, 0.0045))]
    limb(bm, tail, (0.0068, 0.0052, 0.0026))
    m.add(bm, PINK, 6, xf=M, hol=False, tag="rat", zmin=0.0)
    bm = newbm()
    cbox(bm, (0.108, 0.004, 0.0405), (0.0105, 0.0026, 0.0022))
    m.add(bm, [CREV], 0, xf=M, hol=False, dark=False, tag="rat")


# ---------------------------------------------------------------- build
def build_nest():
    m = Model("RatNest", 20261201)
    build_mound(m)
    _a = math.radians(-22)
    DEAD_C[0] = Vector((r_edge(_a) * 0.8 * math.cos(_a), r_edge(_a) * 0.8 * math.sin(_a)))
    cloth_ribbons(m, 24)
    cup_wall(m, 9)
    rag_tails(m, math.radians(-100), CLOTH_DARK[1:2] + [(84, 44, 34)])
    straw_lying(m, 52)
    parchment(m, 5)
    straw_sticking(m, 24, 8)
    sleeping_rat(m)
    dead_rat(m, -22, 0.8)
    straw_cover(m, 70, 0.09, 0.24)
    cloth_bits(m, 12)
    n_t = tufts(m, 44, 0.08)
    n_t += tufts(m, 10, 0.05)
    print('tufts', n_t)
    gnawed_bone(m, (-0.12, -0.34), 2.1, 0.06)
    gnawed_bone(m, (0.34, 0.22), 0.4, 0.05, knobs=1)
    gnawed_bone(m, (-0.3, 0.12), 5.0, 0.045)
    tiny_skull(m, (-0.17, -0.20), math.radians(120))
    candle_stub(m, (-0.18, 0.2), False, 0.4)
    candle_stub(m, (0.2, -0.3), True, 1.1, h=0.038)
    droppings(m, 14)
    return m


# ---------------------------------------------------------------- review + export (copied from camp_and_nest.py, extended)
def review(ob, tag, views, floor_r):
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = next((e for e in engines if "EEVEE" in e), engines[0])
    mat = bpy.data.materials.new("Review")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    attr = nodes.new("ShaderNodeVertexColor")
    attr.layer_name = "Col"
    mat.node_tree.links.new(attr.outputs[0], bsdf.inputs[0])
    bsdf.inputs["Roughness"].default_value = 0.85
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    fm = bpy.data.materials.new("Floor")
    fm.use_nodes = True
    fb = next(n for n in fm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    fb.inputs[0].default_value = (0.08, 0.075, 0.07, 1)
    fb.inputs["Roughness"].default_value = 1.0
    bpy.ops.mesh.primitive_plane_add(size=floor_r * 2, location=(0, 0, 0))
    floor = bpy.context.active_object
    floor.data.materials.append(fm)
    for name, rot, energy in (("Key", (math.radians(55), 0, math.radians(-35)), 4.0), ("Fill", (math.radians(70), 0, math.radians(140)), 1.2)):
        light = bpy.data.objects.new(name, bpy.data.lights.new(name, 'SUN'))
        light.data.energy = energy
        light.rotation_euler = rot
        scene.collection.objects.link(light)
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    world = bpy.data.worlds.new("w") if not bpy.data.worlds else bpy.data.worlds[0]
    world.color = (0.22, 0.22, 0.24)
    scene.world = world
    scene.view_settings.view_transform = 'Standard'
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.lens = 50
    os.makedirs(REVIEW, exist_ok=True)
    for name, direction, target, dist in views:
        d = Vector(direction).normalized()
        cam.location = Vector(target) + d * dist
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(REVIEW, "%s-%s.png" % (tag, name))
        bpy.ops.render.render(write_still=True)
    for o in (cam, floor, bpy.data.objects["Key"], bpy.data.objects["Fill"]):
        bpy.data.objects.remove(o, do_unlink=True)
    ob.data.materials.clear()


def export(ob, name):
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(SRC, exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, object_types={'MESH'}, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             colors_type='SRGB', use_mesh_modifiers=True, bake_space_transform=True, add_leaf_bones=False)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SRC, name + ".blend"))


def clear():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)


def stats(ob, label, m):
    me = ob.data
    me.calc_loop_triangles()
    xs = [v.co for v in me.vertices]
    lo = Vector((min(v.x for v in xs), min(v.y for v in xs), min(v.z for v in xs)))
    hi = Vector((max(v.x for v in xs), max(v.y for v in xs), max(v.z for v in xs)))
    print("%s tris=%d bbox min=(%.3f %.3f %.3f) max=(%.3f %.3f %.3f)" % (label, len(me.loop_triangles), *lo, *hi))
    lv = min(me.vertices, key=lambda v: v.co.z)
    print("lowest vertex", tuple(round(c, 3) for c in lv.co))
    print("%s max radius per group:" % label, {k: round(v, 3) for k, v in m.maxr.items()})


if __name__ == "__main__":
    clear()
    nest = build_nest()
    ob = nest.finish()
    stats(ob, "RATNEST", nest)
    review(ob, "RatNest", [
        ("three_quarter", (0.75, -0.8, 0.55), (0, 0, 0.05), 1.5),
        ("side", (1, 0, 0.1), (0, 0, 0.08), 1.5),
        ("top", (0.001, -0.05, 1), (0, 0, 0), 1.5),
        ("close", (0.5, -0.7, 0.5), (0.05, 0, 0.05), 0.75),
        ("close_dead", (0.1, -0.9, 0.45), (0.38, -0.15, 0.03), 0.55),
        ("distance", (2.0, -3.46, 1.55), (0, 0, 0.05), 4.29),
        ("distance_6m", (3.0, -5.2, 1.55), (0, 0, 0.05), 6.2)], 8.0)
    export(ob, "RatNest")
