"""Crypt mini-map vignettes: DeadCamp and RatNest (realistic low-poly, faceted, per-face vertex colours).

Run headless:  powershell -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/Vignettes/camp_and_nest.py
Writes:        Assets/DakaDakaCryptDemo/Models/Vignettes/{DeadCamp,RatNest}.fbx
               SourceArt/Original/Vignettes/{DeadCamp,RatNest}.blend
               Logs/acceptance/crypt-minimap/vignettes/*.png   (review renders)
Blender frame: front = -Y, up = +Z, origin on the floor at the fire centre / nest centre.
Colours: palette sRGB 0-255 is LINEARISED before storing (the FBX exporter converts linear->sRGB with colors_type='SRGB');
alpha = surface kind / 10 (0 stone/bone/cloth, 1 wood, 2 metal).
"""
import math
import os
import random

import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "DakaDakaCryptDemo", "Models", "Vignettes")
SRC = os.path.join(ROOT, "SourceArt", "Original", "Vignettes")
REVIEW = os.path.join(ROOT, "Logs", "acceptance", "crypt-minimap", "vignettes")

STONE = [(104, 104, 96), (96, 96, 88), (88, 88, 80), (112, 112, 104)]
BONE = [(206, 198, 172), (190, 182, 156), (214, 206, 182)]
CREV = (22, 20, 18)
WOOD = [(104, 64, 30), (92, 58, 28), (116, 74, 36), (84, 52, 26)]
BURNT = [(46, 34, 26), (40, 30, 24), (52, 38, 28)]
IRON = [(72, 66, 58), (54, 50, 46)]
STEEL = [(150, 152, 154)]
CLOTH = [(84, 44, 34), (52, 60, 78), (60, 78, 52), (98, 74, 40), (70, 40, 60), (110, 90, 60)]
BURLAP = [(150, 124, 82), (138, 114, 76)]
CLAY = [(150, 86, 54), (138, 78, 48)]
PARCH = [(206, 190, 150)]
ROPE = [(96, 72, 44)]
ASH = [(90, 88, 84), (60, 58, 56)]
COAL = [(40, 28, 24)]
WHEAT = [(176, 150, 90), (164, 138, 80)]
STRAW = [(160, 134, 74), (148, 122, 70), (128, 104, 60)]
LEATHER = [(60, 40, 30)]
MOUND = [(58, 46, 34), (50, 40, 30)]


def lin(c):
    c = c / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


# ---------------------------------------------------------------- geometry primitives (all append into a bmesh)
def absorb(bm, t, M, closed=True):
    vm = {v: bm.verts.new(M @ v.co) for v in t.verts}
    fs = [bm.faces.new([vm[v] for v in f.verts]) for f in t.faces]
    t.free()
    if closed and fs:
        bmesh.ops.recalc_face_normals(bm, faces=fs)
    return fs


def tmat(c, rot=(0, 0, 0)):
    return Matrix.Translation(Vector(c)) @ Euler([math.radians(a) for a in rot], 'XYZ').to_matrix().to_4x4()


def cbox(bm, c, size, rot=(0, 0, 0), bevel=0.0, jit=0.0, rng=None, taper=1.0):
    t = bmesh.new()
    bmesh.ops.create_cube(t, size=1.0)
    for v in t.verts:
        p = v.co.copy()
        k = taper if p.z > 0 else 1.0
        q = Vector((p.x * size[0] * k, p.y * size[1] * k, p.z * size[2]))
        if jit:
            q += Vector((rng.uniform(-jit, jit) * size[0], rng.uniform(-jit, jit) * size[1], rng.uniform(-jit, jit) * size[2]))
        v.co = q
    if bevel > 0:
        bmesh.ops.bevel(t, geom=list(t.edges), offset=bevel, offset_type='OFFSET', segments=1, affect='EDGES')
    return absorb(bm, t, tmat(c, rot))


def ball(bm, c, radii, u=5, v=3, rot=(0, 0, 0), jit=0.0, rng=None):
    t = bmesh.new()
    bmesh.ops.create_uvsphere(t, u_segments=u, v_segments=v, radius=1.0)
    for vt in t.verts:
        p = vt.co
        q = Vector((p.x * radii[0], p.y * radii[1], p.z * radii[2]))
        if jit:
            q += Vector((rng.uniform(-jit, jit) * radii[0], rng.uniform(-jit, jit) * radii[1], rng.uniform(-jit, jit) * radii[2]))
        vt.co = q
    return absorb(bm, t, tmat(c, rot))


def ring(p, d, r, sides, ph=0.5, sq=1.0, rng=None, jit=0.0):
    d = Vector(d).normalized()
    ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
    u = d.cross(ref).normalized()
    w = d.cross(u)
    out = []
    for i in range(sides):
        a = 2 * math.pi * (i + ph) / sides
        q = Vector(p) + u * math.cos(a) * r + w * math.sin(a) * r * sq
        if jit:
            q += Vector((rng.uniform(-jit, jit), rng.uniform(-jit, jit), rng.uniform(-jit, jit))) * r
        out.append(q)
    return out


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


def bar(bm, a, b, ra, rb=None, sides=6, rng=None, jit=0.0, mid=None):
    a, b = Vector(a), Vector(b)
    d = b - a
    rb = ra if rb is None else rb
    rings = [ring(a, d, ra, sides, rng=rng, jit=jit)]
    if mid is not None:
        rings.append(ring((a + b) / 2, d, mid, sides, rng=rng, jit=jit))
    rings.append(ring(b, d, rb, sides, rng=rng, jit=jit))
    return loft(bm, rings)


def tube(bm, pts, radii, sides=4):
    pts = [Vector(p) for p in pts]
    rings = []
    for i, p in enumerate(pts):
        d = pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]
        rings.append(ring(p, d, radii[i], sides))
    return loft(bm, rings)


def lathe(bm, profile, sides, M=None, rng=None, jit=0.0):
    rings = []
    for (r, z) in profile:
        if r < 1e-6:
            rings.append(Vector((0, 0, z)))
        else:
            rings.append([Vector((r * math.cos(2 * math.pi * (i + 0.5) / sides), r * math.sin(2 * math.pi * (i + 0.5) / sides), z))
                          + (Vector((rng.uniform(-jit, jit),) * 3) if jit else Vector()) for i in range(sides)])
    return loft(bm, rings, caps=False)


def flat_poly(bm, c, r, n, yaw, rng, rot=(0, 0, 0), thick=0.004, jit=0.35, z=0.0):
    """Thin double-sided scrap: random convex-ish polygon, tilted by rot, centre at c."""
    angs = sorted(rng.uniform(0, 2 * math.pi) for _ in range(n))
    for i in range(n):  # keep angular spread
        angs[i] = 2 * math.pi * i / n + rng.uniform(-0.3, 0.3)
    pts = [Vector((math.cos(a) * r * rng.uniform(1 - jit, 1.0), math.sin(a) * r * rng.uniform(1 - jit, 1.0) * 0.8, 0)) for a in angs]
    M = tmat(c, (rot[0], rot[1], rot[2] + yaw))
    top = [bm.verts.new(M @ (p + Vector((0, 0, thick)))) for p in pts]
    bot = [bm.verts.new(M @ p) for p in pts]
    ct, cb = bm.verts.new(M @ Vector((0, 0, thick))), bm.verts.new(M @ Vector((0, 0, 0)))
    fs = []
    for i in range(n):
        j = (i + 1) % n
        fs.append(bm.faces.new((ct, top[i], top[j])))
        fs.append(bm.faces.new((cb, bot[j], bot[i])))
    return fs


def slab(bm, M, w, d, nx, ny, thick, z0, fold, rng, edge_jit=0.0):
    grid = []
    for j in range(ny + 1):
        row = []
        for i in range(nx + 1):
            x, y = (i / nx - 0.5) * w, (j / ny - 0.5) * d
            if edge_jit and (i in (0, nx) or j in (0, ny)):
                x += rng.uniform(-edge_jit, edge_jit)
                y += rng.uniform(-edge_jit, edge_jit)
            row.append((x, y, z0 + thick + max(0.0, fold(x, y))))
        grid.append(row)
    tv = [[bm.verts.new(M @ Vector(p)) for p in row] for row in grid]
    for j in range(ny):
        for i in range(nx):
            bm.faces.new((tv[j][i], tv[j][i + 1], tv[j + 1][i + 1], tv[j + 1][i]))
    chain = [(i, 0) for i in range(nx)] + [(nx, j) for j in range(ny)] + [(i, ny) for i in range(nx, 0, -1)] + [(0, j) for j in range(ny, 0, -1)]
    bots = {}
    for (i, j) in chain:
        x, y, _ = grid[j][i]
        bots[(i, j)] = bm.verts.new(M @ Vector((x, y, z0)))
    for k, a in enumerate(chain):
        b = chain[(k + 1) % len(chain)]
        bm.faces.new((tv[a[1]][a[0]], bots[a], bots[b], tv[b[1]][b[0]]))


def folds(rng, amp, n=5, kx=(0, 6), ky=(6, 18)):
    ws = [(rng.uniform(*kx) * rng.choice((-1, 1)), rng.uniform(*ky) * rng.choice((-1, 1)), rng.uniform(0, 6.28), rng.uniform(0.5, 1.0)) for _ in range(n)]
    return lambda x, y: amp * sum(a * (0.5 + 0.5 * math.sin(kx_ * x + ky_ * y + ph)) for kx_, ky_, ph, a in ws) / n


def dent(bm, centre, radius, depth, axis_xy=(0, 0)):
    c = Vector(centre)
    for v in bm.verts:
        dd = (v.co - c).length
        if dd < radius:
            toward = Vector((axis_xy[0] - v.co.x, axis_xy[1] - v.co.y, 0))
            if toward.length > 1e-6:
                v.co += toward.normalized() * depth * (1 - dd / radius)


# ---------------------------------------------------------------- model container with painting
class Model:
    def __init__(self, name, seed):
        self.name = name
        self.rng = random.Random(seed)
        self.parts = []

    def add(self, bm, pal, kind=0, xf=None, ground=None, fn=None, dark=True, vary=(0.93, 1.06), once=False):
        pick = self.rng.choice(pal) if once else None
        if xf is not None:
            bmesh.ops.transform(bm, matrix=xf, verts=bm.verts)
        if ground is not None:
            mz = min(v.co.z for v in bm.verts)
            for v in bm.verts:
                v.co.z -= mz + ground
        bm.normal_update()
        layer = bm.loops.layers.float_color.get("Col") or bm.loops.layers.float_color.new("Col")
        for f in bm.faces:
            c, n = f.calc_center_median(), f.normal
            base = fn(c, n) if fn else None
            base = base or pick or self.rng.choice(pal)
            k = self.rng.uniform(*vary)
            if dark:
                if n.z < -0.5:
                    k *= 0.6
                elif c.z < 0.035 and n.z < 0.5:
                    k *= 0.8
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


# ---------------------------------------------------------------- shared small props
def build_skull(m, c, yaw, tilt=(0, 0, 0), s=1.0):
    bm = newbm()
    t = bmesh.new()
    bmesh.ops.create_uvsphere(t, u_segments=10, v_segments=6, radius=1.0)
    for v in t.verts:
        p = v.co
        q = Vector((p.x * 0.074, p.y * 0.092, p.z * 0.078)) * s
        q.z = max(q.z, -0.048 * s)
        if q.y < -0.05 * s and 0.02 * s < abs(q.x) < 0.05 * s and -0.035 * s < q.z < 0.012 * s:
            q.y += 0.013 * s
        v.co = q
    absorb(bm, t, Matrix.Identity(4))
    cbox(bm, (0, -0.07 * s, -0.045 * s), (0.085 * s, 0.05 * s, 0.045 * s), taper=0.85)
    cbox(bm, (0, -0.058 * s, -0.082 * s), (0.078 * s, 0.07 * s, 0.028 * s), taper=0.8)
    for sx in (-1, 1):
        cbox(bm, (sx * 0.04 * s, -0.01 * s, -0.062 * s), (0.012 * s, 0.03 * s, 0.05 * s))
    M = tmat(c, (tilt[0], tilt[1], tilt[2] + yaw))
    Mi = M.inverted()

    def fn(cc, n):
        l, ln = Mi @ cc, Mi.to_3x3() @ n
        if l.y < -0.06 * s:
            if 0.015 * s < abs(l.x) < 0.048 * s and -0.04 * s < l.z < 0.012 * s:
                return CREV
            if abs(l.x) < 0.011 * s and -0.065 * s < l.z < -0.03 * s:
                return CREV
        return None
    m.add(bm, BONE, 0, xf=M, ground=0.0, fn=fn)


def long_bone(m, a, b, r, knobs=2, pal=BONE):
    bm = newbm()
    a, b = Vector(a), Vector(b)
    bar(bm, a, b, r, r, 6, mid=r * 0.68)
    d = (b - a).normalized()
    side = d.cross(Vector((0, 0, 1))).normalized()
    ball(bm, a - d * r * 0.2, (r * 1.7,) * 3)
    if knobs == 2:
        ball(bm, b + d * r * 0.3 + side * r * 0.8, (r * 1.3,) * 3)
        ball(bm, b + d * r * 0.3 - side * r * 0.8, (r * 1.3,) * 3)
    else:
        ball(bm, b + d * r * 0.2, (r * 1.5,) * 3)
    m.add(bm, pal, 0, ground=None)


def rib(m, base, yaw, R, flip=1):
    bm = newbm()
    pts = []
    for k in range(5):
        t = k / 4 * 1.25
        pts.append(Vector((math.sin(t) * R * 0.9, flip * (1 - math.cos(t)) * R * 0.6, 0.0)))
    rad = [0.0075, 0.0065, 0.006, 0.0055, 0.005]
    tube(bm, pts, rad, 4)
    m.add(bm, BONE, 0, xf=tmat(base, (0, 0, yaw)), ground=None)


def vertebra_row(m, p0, p1, n, r):
    bm = newbm()
    for i in range(n):
        p = Vector(p0).lerp(Vector(p1), i / max(1, n - 1))
        ball(bm, p, (r, r * 1.1, r * 0.9))
    m.add(bm, BONE, 0)


# ================================================================ DEAD CAMP
def build_camp():
    m = Model("DeadCamp", 20261130)
    rng = m.rng

    # --- ring of 12 irregular chamfered stones around the pit (one knocked outward)
    for i in range(12):
        a = i * 30 + rng.uniform(-6, 6)
        rad = 0.58 + rng.uniform(-0.03, 0.05)
        if i == 7:
            rad, a = 0.86, a + 8
        bm = newbm()
        sz = (rng.uniform(0.2, 0.3), rng.uniform(0.17, 0.24), rng.uniform(0.12, 0.21))
        cbox(bm, (0, 0, 0), sz, rot=(rng.uniform(-9, 9), rng.uniform(-9, 9), 0), bevel=rng.uniform(0.022, 0.035), jit=0.13, rng=rng, taper=rng.uniform(0.8, 0.95))
        ar = math.radians(a)
        m.add(bm, STONE, 0, xf=tmat((math.cos(ar) * rad, math.sin(ar) * rad, 0), (0, 0, a + 90 + rng.uniform(-12, 12))), ground=0.004)

    # --- grey ash bed (three rings, domed) with a few dark coals and scattered ash
    bm = newbm()
    n = 14
    outer = [bm.verts.new((math.cos(2 * math.pi * i / n) * (0.47 + rng.uniform(-0.03, 0.02)), math.sin(2 * math.pi * i / n) * (0.47 + rng.uniform(-0.03, 0.02)), 0.006)) for i in range(n)]
    mid = [bm.verts.new((math.cos(2 * math.pi * i / n) * (0.30 + rng.uniform(-0.03, 0.03)), math.sin(2 * math.pi * i / n) * (0.30 + rng.uniform(-0.03, 0.03)), 0.032 + rng.uniform(0, 0.01))) for i in range(n)]
    cen = bm.verts.new((0.02, 0.0, 0.058))
    fs = []
    for i in range(n):
        j = (i + 1) % n
        fs.append(bm.faces.new((mid[i], mid[j], outer[j], outer[i])))
        fs.append(bm.faces.new((cen, mid[i], mid[j])))
    bm.normal_update()
    for f in fs:
        if f.normal.z < 0:
            f.normal_flip()
    m.add(bm, ASH, 0, dark=False)
    bm = newbm()
    for _ in range(5):
        a = rng.uniform(0, 6.28)
        r = rng.uniform(0.55, 0.95)
        flat_poly(bm, (math.cos(a) * r, math.sin(a) * r, 0.002), rng.uniform(0.06, 0.12), 5, rng.uniform(0, 6.28), rng, thick=0.004)
    m.add(bm, ASH, 0, dark=False, vary=(0.8, 1.0))
    for i in range(3):
        a = rng.uniform(0, 6.28)
        r = rng.uniform(0.04, 0.26)
        bm = newbm()
        s = rng.uniform(0.05, 0.08)
        cbox(bm, (0, 0, 0), (s, s * 0.8, s * 0.7), rot=(rng.uniform(-20, 20), rng.uniform(-20, 20), 0), bevel=0.01, jit=0.2, rng=rng)
        m.add(bm, COAL, 0, xf=tmat((math.cos(a) * r, math.sin(a) * r, 0.04), (0, 0, rng.uniform(0, 360))), ground=-0.04, dark=False)

    # --- charred logs radiating from the centre, resting on stones
    for i, (ang, ln, zo) in enumerate(((20, 0.52, 0.2), (112, 0.5, 0.19), (205, 0.36, 0.17), (293, 0.5, 0.2))):
        ar = math.radians(ang + rng.uniform(-8, 8))
        d = Vector((math.cos(ar), math.sin(ar), 0))
        rr = rng.uniform(0.045, 0.058)
        a = d * 0.52 + Vector((0, 0, zo))
        b = d * (0.52 - ln) + Vector((0, 0, 0.1 + 0.012 * i))
        bm = newbm()
        bar(bm, a, b, rr, rr * 0.9, 6, rng=rng, jit=0.1, mid=rr * 1.05)
        axis = (b - a).normalized()
        m.add(bm, BURNT, 1, fn=lambda c, n, axis=axis: (60, 58, 56) if abs(n.dot(axis)) > 0.85 else None, dark=False)
    # a charred stick across the top
    bm = newbm()
    bar(bm, (-0.22, 0.12, 0.17), (0.18, -0.2, 0.15), 0.022, 0.016, 5, rng=rng, jit=0.1)
    m.add(bm, BURNT, 1, dark=False)

    # --- iron tripod, chain, cooking pot
    apex = Vector((0, 0, 1.40))
    bm = newbm()
    for ang in (30, 150, 270):
        ar = math.radians(ang)
        foot = Vector((math.cos(ar) * 0.82, math.sin(ar) * 0.82, 0.0))
        top = Vector((math.cos(ar) * 0.035, math.sin(ar) * 0.035, 1.40))
        bar(bm, foot, top, 0.024, 0.016, 6, rng=rng, jit=0.05, mid=0.02)
        cbox(bm, foot + Vector((0, 0, 0.01)), (0.07, 0.07, 0.025), rot=(0, 0, ang), bevel=0.008)  # foot plate
    bar(bm, (0, 0, 1.36), (0, 0, 1.45), 0.04, 0.04, 8)  # lashing ring
    ball(bm, (0, 0, 1.455), (0.02, 0.02, 0.016), 6, 3)
    m.add(bm, IRON, 2, dark=False)
    # chain: alternating links from the ring down to the pot's bail
    bm = newbm()
    z = 1.34
    k = 0
    while z > 0.86:
        rot = (0, 0, 0) if k % 2 == 0 else (0, 0, 90)
        cbox(bm, (0, 0, z), (0.026, 0.014, 0.066) if k % 2 == 0 else (0.014, 0.026, 0.066), bevel=0.003)
        z -= 0.052
        k += 1
    m.add(bm, IRON, 2, dark=False)
    # pot (dented), bail
    z0 = 0.42
    prof = [(0, 0.0), (0.075, 0.008), (0.125, 0.045), (0.165, 0.11), (0.17, 0.185), (0.15, 0.245), (0.162, 0.252), (0.162, 0.262), (0.14, 0.262),
            (0.135, 0.235), (0.15, 0.18), (0.14, 0.1), (0.07, 0.03), (0, 0.025)]
    bm = newbm()
    lathe(bm, prof, 10, rng=rng, jit=0.002)
    dent(bm, (0.15, 0.04, 0.09), 0.09, 0.03)
    dent(bm, (-0.1, -0.12, 0.17), 0.06, 0.02)
    zr = 0.262

    def potfn(c, n):
        if (n.x * c.x + n.y * c.y) < -0.002 or (n.z > 0.3 and c.z < z0 + zr - 0.03):
            return (30, 26, 22)
        return None
    m.add(bm, IRON, 2, xf=Matrix.Translation((0, 0, z0)), fn=potfn, dark=False)
    bm = newbm()
    pts = [Vector((math.cos(t) * 0.16, 0, z0 + 0.255 + math.sin(t) * 0.16)) for t in [math.pi * k / 6 for k in range(7)]]
    tube(bm, pts, [0.008] * 7, 4)
    ball(bm, (0, 0, z0 + 0.255 + 0.17), (0.02, 0.012, 0.014), 6, 3)
    m.add(bm, IRON, 2, dark=False)

    # --- crate seat (with lid), burlap sack, spilled grain
    cx, cy, cyaw = 0.25, 1.25, -8
    bm = newbm()
    L, W = 0.56, 0.40
    for zc in (0.085, 0.265):
        for sy in (-1, 1):
            cbox(bm, (0, sy * (W / 2 - 0.011), zc), (L, 0.022, 0.17), bevel=0.004, jit=0.012, rng=rng)
        for sx in (-1, 1):
            cbox(bm, (sx * (L / 2 - 0.011), 0, zc), (0.022, W - 0.046, 0.17), bevel=0.004, jit=0.012, rng=rng)
    for k, yc in enumerate((-0.134, 0.0, 0.134)):
        cbox(bm, (0.012 * k - 0.012 + (0.035 if k == 2 else 0), yc, 0.363), (L + 0.03, 0.128, 0.026), rot=(0, 0, 1.5 if k == 2 else 0), bevel=0.005, jit=0.02, rng=rng)
    m.add(bm, WOOD, 1, xf=tmat((cx, cy, 0), (0, 0, cyaw)), ground=0.0)
    bm = newbm()
    for sx in (-1, 1):
        for sy in (-1, 1):
            cbox(bm, (sx * 0.235, sy * 0.17, 0.378), (0.075, 0.075, 0.006))
    m.add(bm, IRON, 2, xf=tmat((cx, cy, 0), (0, 0, cyaw)), dark=False)

    # sack slumped against the crate's -x face, leaning toward it, mouth sagging to the front
    sx0, sy0 = -0.28, 1.34
    bm = newbm()
    t = bmesh.new()
    bmesh.ops.create_uvsphere(t, u_segments=10, v_segments=7, radius=1.0)
    for v in t.verts:
        p = v.co
        q = Vector((p.x * 0.24, p.y * 0.21, p.z * 0.28))
        q.z = max(q.z, -0.25)
        if q.z > 0.1:
            f = 1.0 - 0.6 * min(1.0, (q.z - 0.1) / 0.18)
            q.x *= f
            q.y *= f
        q.x += (q.z + 0.25) * 0.4
        q.y += -(max(0, q.z - 0.1)) * 0.5
        q += Vector((rng.uniform(-0.012, 0.012), rng.uniform(-0.012, 0.012), rng.uniform(-0.01, 0.01)))
        v.co = q
    absorb(bm, t, Matrix.Identity(4))
    m.add(bm, BURLAP, 0, xf=tmat((sx0, sy0, 0), (0, 0, 12)), ground=0.0, once=True)
    # neck of the sack: pole of the sphere maps to (x+(0.58*0.4), y-(0.21*0.5)) before the 12 degree yaw
    syaw = math.radians(12)
    nl = Vector((0.53 * 0.4, -0.18 * 0.5, 0.0))
    nl.rotate(Euler((0, 0, syaw)))
    neck = Vector((sx0 + nl.x, sy0 + nl.y, 0.0))
    bm = newbm()
    zt = 0.31 * 0.0 + 0.31
    bar(bm, neck + Vector((0, 0, 0.47)), neck + Vector((0, 0, 0.545)), 0.075, 0.105, 8, rng=rng, jit=0.05)
    m.add(bm, BURLAP, 0, dark=False)
    bm = newbm()
    bar(bm, neck + Vector((0, 0, 0.455)), neck + Vector((0, 0, 0.472)), 0.082, 0.082, 8)
    m.add(bm, ROPE, 0, dark=False)
    # spilled grain: low heap in front of the sack plus scattered kernels
    bm = newbm()
    ball(bm, (sx0 - 0.02, sy0 - 0.3, 0.0), (0.13, 0.1, 0.03), 7, 3, jit=0.1, rng=rng)
    m.add(bm, WHEAT, 0, ground=0.0)
    bm = newbm()
    for _ in range(14):
        a, r = rng.uniform(0, 6.28), rng.uniform(0.12, 0.42)
        ball(bm, (sx0 - 0.05 + math.cos(a) * r, sy0 - 0.38 + math.sin(a) * r * 0.8, 0.006), (0.008, 0.005, 0.004), 3, 2)
    m.add(bm, WHEAT, 0, dark=False)

    # --- knocked-over clay jug
    bm = newbm()
    prof = [(0, 0.0), (0.05, 0.0), (0.075, 0.03), (0.088, 0.09), (0.078, 0.16), (0.042, 0.205), (0.036, 0.25), (0.05, 0.268), (0.03, 0.264), (0.028, 0.21), (0, 0.2)]
    lathe(bm, prof, 8, rng=rng, jit=0.002)
    for p0, p1 in (((0.04, 0, 0.24), (0.097, 0, 0.23)), ((0.097, 0, 0.23), (0.118, 0, 0.17)), ((0.118, 0, 0.17), (0.095, 0, 0.115))):
        bar(bm, p0, p1, 0.011, 0.011, 4)
    m.add(bm, CLAY, 0, xf=tmat((0.14, 0.86, 0.0), (0, 90, -125)), ground=0.0, fn=lambda c, n: (30, 26, 22) if False else None)

    # --- wooden bowl and spoon
    bm = newbm()
    prof = [(0, 0.0), (0.04, 0.0), (0.07, 0.022), (0.1, 0.058), (0.104, 0.066), (0.094, 0.064), (0.064, 0.03), (0.04, 0.014), (0, 0.014)]
    lathe(bm, prof, 9, rng=rng, jit=0.002)
    m.add(bm, WOOD, 1, xf=tmat((-0.66, -0.62, 0.0), (0, 0, 0)), ground=0.0,
          fn=lambda c, n: (46, 34, 26) if (n.z > 0.3 and c.z > 0.01 and math.hypot(c.x + 0.66, c.y + 0.62) < 0.07) else None)
    bm = newbm()
    ball(bm, (0, 0, 0.0), (0.03, 0.021, 0.008), 6, 3)
    bar(bm, (0.02, 0, 0.002), (0.17, 0, 0.012), 0.007, 0.0055, 4)
    m.add(bm, WOOD, 1, xf=tmat((-0.52, -0.84, 0.0), (0, 0, 70)), ground=0.0)

    # --- leather book and a curled parchment map scrap
    bm = newbm()
    cbox(bm, (0, 0, 0.0125), (0.17, 0.12, 0.025), bevel=0.005, jit=0.01, rng=rng)
    m.add(bm, [(84, 44, 34), (70, 38, 30)], 0, xf=tmat((0.86, -0.92, 0.0), (0, 0, 24)), ground=0.0,
          fn=None)
    bm = newbm()
    M = tmat((0.50, -1.12, 0.0), (0, 0, -18))
    slab(bm, M, 0.24, 0.17, 5, 4, 0.004, 0.0, folds(rng, 0.012, 4, (5, 14), (5, 14)), rng, edge_jit=0.008)
    m.add(bm, PARCH, 0, dark=False)

    # --- meal bones near the bowl
    long_bone(m, (-0.88, -0.42, 0.012), (-0.74, -0.34, 0.012), 0.009, 1)
    long_bone(m, (-0.42, -0.98, 0.012), (-0.33, -0.86, 0.012), 0.008, 1)
    long_bone(m, (-0.95, -0.82, 0.012), (-0.84, -0.9, 0.012), 0.009, 1)
    rib(m, (-0.5, -0.45, 0.004), 150, 0.09)
    rib(m, (-0.78, -0.2, 0.004), 40, 0.08, -1)

    # --- the campers who died here: skull, jaw lying by it, femurs, tibia, rib fragment, vertebrae, hand bones
    build_skull(m, (-1.38, 0.32, 0), 25, (-12, 0, 0), 1.0)
    long_bone(m, (-1.05, 0.92, 0.018), (-1.30, 0.62, 0.018), 0.017, 2)
    long_bone(m, (-1.48, 0.95, 0.018), (-1.55, 0.58, 0.018), 0.016, 2)
    long_bone(m, (-1.72, 0.10, 0.015), (-1.66, -0.22, 0.015), 0.013, 2)
    spine = (-1.32, -0.22, 0.012)
    vertebra_row(m, spine, (-1.14, -0.30, 0.012), 4, 0.016)
    for k, s in enumerate((-1, 1, -1)):
        rib(m, (-1.30 + 0.045 * k * 1.0, -0.22 - 0.02 * k, 0.005), 100 if s > 0 else 80, 0.11, s)
    for _ in range(3):
        a = rng.uniform(0, 6.28)
        c = Vector((-1.25 + rng.uniform(-0.25, 0.2), 0.0 + rng.uniform(-0.1, 0.15), 0.008))
        long_bone(m, c, c + Vector((math.cos(a) * 0.045, math.sin(a) * 0.045, 0)), 0.005, 1)

    # --- short iron sword leaning on the crate edge, tip on the floor, crossguard over the lid edge
    edge_x = cx + 0.277 - 0.007
    tip = Vector((edge_x + 0.28, cy - 0.03, 0.0))
    SM = tmat(tip, (0, -37, 4))
    bm = newbm()
    loft(bm, [Vector((0, 0, 0)),
              [Vector((-0.004, 0, 0.09)), Vector((0, -0.018, 0.09)), Vector((0.004, 0, 0.09)), Vector((0, 0.018, 0.09))],
              [Vector((-0.005, 0, 0.5)), Vector((0, -0.025, 0.5)), Vector((0.005, 0, 0.5)), Vector((0, 0.025, 0.5))]])
    m.add(bm, STEEL, 2, xf=SM, dark=False)
    bm = newbm()
    cbox(bm, (0, 0, 0.512), (0.02, 0.13, 0.022), bevel=0.004)
    ball(bm, (0, 0, 0.652), (0.021, 0.021, 0.018), 6, 3)
    m.add(bm, IRON, 2, xf=SM, dark=False)
    bm = newbm()
    bar(bm, (0, 0, 0.523), (0, 0, 0.64), 0.014, 0.014, 6)
    m.add(bm, LEATHER, 0, xf=SM, dark=False)

    # --- bedroll: mat with folds, blanket, rolled head end with rope straps
    M = tmat((1.40, -0.12, 0), (0, 0, 8))
    bm = newbm()
    slab(bm, M, 0.68, 1.75, 6, 14, 0.022, 0.0, folds(rng, 0.016, 6, (0, 5), (6, 16)), rng, edge_jit=0.012)
    m.add(bm, [CLOTH[1]], 0, once=True)
    bm = newbm()
    M2 = tmat((1.38, -0.35, 0.026), (0, 0, 14))
    slab(bm, M2, 0.6, 0.95, 5, 8, 0.02, 0.0, folds(rng, 0.022, 6, (0, 8), (5, 14)), rng, edge_jit=0.02)
    m.add(bm, [CLOTH[3]], 0, once=True)
    bm = newbm()
    a0 = Vector((1.40 - 0.31, 0.62, 0.0))
    ra, rz = 0.078, 0.088
    ax = Vector((1.0, 0.0, 0.0))
    p0, p1 = Vector((1.14, 0.64, rz)), Vector((1.68, 0.60, rz))
    bar(bm, p0, p1, ra, ra, 8, rng=rng, jit=0.03)
    m.add(bm, [CLOTH[5]], 0, once=True, fn=lambda c, n: (62, 46, 28) if abs(n.x) > 0.8 else None, dark=False)
    bm = newbm()
    for xs in (1.26, 1.56):
        bar(bm, (xs, 0.62, rz), (xs + 0.022, 0.615, rz), ra + 0.007, ra + 0.007, 8)
    m.add(bm, ROPE, 0, dark=False)
    # second, tightly rolled bedroll lying near the back-left of the camp
    bm = newbm()
    p0, p1 = Vector((-0.2, 0, 0)), Vector((0.36, 0, 0))
    bar(bm, p0, p1, 0.105, 0.105, 8, rng=rng, jit=0.03)
    m.add(bm, [CLOTH[0]], 0, once=True, xf=tmat((-1.15, -1.0, 0.107), (0, 0, 32)), fn=lambda c, n: (46, 28, 22) if abs(n.normalized().dot(Vector((math.cos(math.radians(32)), math.sin(math.radians(32)), 0)))) > 0.85 else None, dark=False)
    bm = newbm()
    for xs in (-0.1, 0.26):
        bar(bm, (xs, 0, 0), (xs + 0.025, 0, 0), 0.112, 0.112, 8)
    bar(bm, (0.26, 0.108, 0.0), (0.3, 0.25, -0.1), 0.007, 0.007, 4)
    m.add(bm, ROPE, 0, xf=tmat((-1.15, -1.0, 0.107), (0, 0, 32)), dark=False)

    return m, dict(crate=(cx, cy), sack=(sx0, sy0), bedroll=(1.40, -0.12), roll=(-1.15, -1.0))


# ================================================================ RAT NEST
def build_nest():
    m = Model("RatNest", 20261201)
    rng = m.rng
    # bowl: ring of overlapping squashed clumps of shredded cloth/straw around a hollow, darker centre
    clumps = []
    N = 12
    for i in range(N):
        a = 2 * math.pi * i / N + rng.uniform(-0.2, 0.2)
        r = rng.uniform(0.2, 0.29)
        rx, ry, rz = rng.uniform(0.09, 0.14), rng.uniform(0.07, 0.11), rng.uniform(0.035, 0.055)
        clumps.append((a, r, rx, ry, rz))
    pals = [([(84, 56, 44), (92, 66, 52)], ), ([(98, 82, 52), (110, 94, 64)], ), ([(62, 66, 74), (72, 72, 70)], ), ([(60, 48, 34), (52, 42, 30)], )]
    for k, (a, r, rx, ry, rz) in enumerate(clumps):
        bm = newbm()
        ball(bm, (0, 0, 0), (rx, ry, rz), 6, 3, rot=(rng.uniform(-10, 10), rng.uniform(-10, 10), 0), jit=0.22, rng=rng)
        m.add(bm, pals[k % 4][0], 0, xf=tmat((math.cos(a) * r, math.sin(a) * r, 0), (0, 0, math.degrees(a) + 90 + rng.uniform(-25, 25))),
              ground=0.0, vary=(0.85, 1.08))
    # a few clumps stacked on the rim, and a few low outer lumps for an irregular outline
    for (a, r, rx, ry, rz, zz) in ((0.4, 0.23, 0.09, 0.07, 0.05, 0.06), (2.1, 0.25, 0.1, 0.07, 0.05, 0.05), (3.9, 0.22, 0.09, 0.08, 0.05, 0.06), (5.4, 0.26, 0.08, 0.06, 0.045, 0.05)):
        bm = newbm()
        ball(bm, (0, 0, 0), (rx, ry, rz), 6, 3, jit=0.2, rng=rng)
        m.add(bm, [(98, 82, 52), (84, 56, 44), (62, 66, 74)], 0, once=True,
              xf=tmat((math.cos(a) * r, math.sin(a) * r, 0), (0, 0, rng.uniform(0, 180))), ground=-zz, vary=(0.85, 1.08))
    # dark floor of the bowl (rough trampled bedding) - small jagged disc
    bm = newbm()
    flat_poly(bm, (0, 0, 0.004), 0.17, 7, 0.3, rng, thick=0.008, jit=0.4)
    m.add(bm, [(34, 28, 22)], 0, dark=False)

    def rim_pt(rmin, rmax):
        a = rng.uniform(0, 6.28)
        r = rng.uniform(rmin, rmax)
        return a, r

    # straw strands poking out of the clumps at angles
    bm = newbm()
    for _ in range(28):
        a, r = rim_pt(0.14, 0.3)
        out = Vector((math.cos(a), math.sin(a), 0))
        d = (out * rng.uniform(-0.6, 1.0) + Vector((-out.y, out.x, 0)) * rng.uniform(-0.6, 0.6) + Vector((0, 0, rng.uniform(0.0, 0.7)))).normalized()
        ln = rng.uniform(0.07, 0.14)
        c = Vector((math.cos(a) * r, math.sin(a) * r, rng.uniform(0.08, 0.13)))
        if (c + d * ln / 2).xy.length > 0.4:
            d = -d
        bar(bm, c - d * ln / 2, c + d * ln / 2, 0.0042, 0.003, 3)
    for v in bm.verts:
        v.co.z = max(v.co.z, 0.01)
    m.add(bm, [(120, 98, 58), (100, 80, 48), (140, 114, 66)], 0, dark=False, vary=(0.8, 1.05))
    # cloth and paper scraps tucked into the rim
    bm = newbm()
    for _ in range(7):
        a, r = rim_pt(0.15, 0.3)
        flat_poly(bm, (math.cos(a) * r, math.sin(a) * r, rng.uniform(0.07, 0.12)), rng.uniform(0.035, 0.065), 5, rng.uniform(0, 6.28), rng,
                  rot=(rng.uniform(-35, 35), rng.uniform(-35, 35), 0), thick=0.004)
    m.add(bm, [(92, 66, 52), (98, 82, 52), (72, 72, 70)], 0, dark=False, once=True, vary=(0.85, 1.05))
    bm = newbm()
    for _ in range(5):
        a, r = rim_pt(0.12, 0.3)
        flat_poly(bm, (math.cos(a) * r, math.sin(a) * r, rng.uniform(0.08, 0.13)), rng.uniform(0.02, 0.035), 4, rng.uniform(0, 6.28), rng,
                  rot=(rng.uniform(-40, 40), rng.uniform(-40, 40), 0), thick=0.002, jit=0.2)
    m.add(bm, PARCH, 0, dark=False)
    # tiny bones in and around the bowl
    for _ in range(6):
        a, r = rim_pt(0.05, 0.3)
        ya = rng.uniform(0, 6.28)
        ln = rng.uniform(0.03, 0.055)
        d = Vector((math.cos(ya), math.sin(ya), rng.uniform(-0.1, 0.3)))
        z = 0.02 if r < 0.15 else rng.uniform(0.06, 0.1)
        c = Vector((math.cos(a) * r, math.sin(a) * r, z))
        bm = newbm()
        bar(bm, c - d * ln / 2, c + d * ln / 2, 0.0038, 0.0038, 4)
        ball(bm, c - d * ln / 2, (0.006,) * 3, 4, 2)
        ball(bm, c + d * ln / 2, (0.006,) * 3, 4, 2)
        m.add(bm, BONE, 0, dark=False)
    # gnawed skull fragment resting in the bowl
    bm = newbm()
    t = bmesh.new()
    bmesh.ops.create_uvsphere(t, u_segments=8, v_segments=5, radius=1.0)
    gn = random.Random(5)
    cut = {v.index: gn.uniform(-0.1, 0.35) for v in t.verts}
    kill = [f for f in t.faces if f.calc_center_median().z < sum(cut[v.index] for v in f.verts) / len(f.verts)]
    bmesh.ops.delete(t, geom=kill, context='FACES')
    for v in t.verts:
        v.co = Vector((v.co.x * 0.06, v.co.y * 0.075, v.co.z * 0.06))
    absorb(bm, t, Matrix.Identity(4), closed=False)
    M = tmat((-0.03, 0.04, 0.072), (-120, 0, 200))
    Mi = M.inverted()
    m.add(bm, BONE, 0, xf=M, fn=lambda c, nn: CREV if (Mi.to_3x3() @ nn).z < -0.1 else None, dark=False)
    # droppings: tiny dark lumps around the nest
    bm = newbm()
    for _ in range(7):
        a = rng.uniform(0, 6.28)
        r = rng.uniform(0.31, 0.4)
        ball(bm, (math.cos(a) * r, math.sin(a) * r, 0.004), (0.009, 0.004, 0.004), 4, 2, rot=(0, 0, rng.uniform(0, 180)))
    m.add(bm, [(30, 24, 20)], 0, dark=False)
    return m


# ================================================================ review + export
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


def stats(ob, label):
    me = ob.data
    me.calc_loop_triangles()
    xs = [v.co for v in me.vertices]
    lo = Vector((min(v.x for v in xs), min(v.y for v in xs), min(v.z for v in xs)))
    hi = Vector((max(v.x for v in xs), max(v.y for v in xs), max(v.z for v in xs)))
    maxr = max(math.hypot(v.x, v.y) for v in xs)
    print("%s tris=%d bbox min=(%.3f %.3f %.3f) max=(%.3f %.3f %.3f) maxradius=%.3f" % (label, len(me.loop_triangles), *lo, *hi, maxr))


if __name__ == "__main__":
    clear()
    camp, info = build_camp()
    ob = camp.finish()
    stats(ob, "DEADCAMP")
    print("DEADCAMP positions (Blender):", info)
    review(ob, "DeadCamp", [
        ("three_quarter", (0.75, -0.8, 0.55), (0, 0.1, 0.3), 6.0),
        ("side", (1, 0, 0.12), (0, 0, 0.4), 6.0),
        ("top", (0.001, -0.05, 1), (0, 0, 0), 6.5),
        ("close_fire", (0.5, -0.8, 0.6), (0, 0, 0.45), 2.4),
        ("close_crate", (0.4, -0.8, 0.45), (0.0, 1.2, 0.2), 1.9),
        ("close_bones", (0.6, -0.5, 0.6), (-1.2, 0.0, 0.0), 1.8),
        ("close_bedroll", (-0.6, -0.5, 0.6), (1.3, -0.1, 0.0), 2.4)], 2.6)
    export(ob, "DeadCamp")
    clear()
    nest = build_nest()
    ob = nest.finish()
    stats(ob, "RATNEST")
    review(ob, "RatNest", [
        ("three_quarter", (0.75, -0.8, 0.55), (0, 0, 0.1), 1.5),
        ("side", (1, 0, 0.1), (0, 0, 0.1), 1.5),
        ("top", (0.001, -0.05, 1), (0, 0, 0), 1.5),
        ("close", (0.5, -0.7, 0.5), (0, 0, 0.1), 0.8)], 0.8)
    export(ob, "RatNest")
