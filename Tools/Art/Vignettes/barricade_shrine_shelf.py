"""Crypt mini-map vignettes: Barricade_A/B/C, OfferingShrine, CollapsedShelf (low-poly, faceted, vertex colours).

Run headless:  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/Vignettes/barricade_shrine_shelf.py
Writes: Assets/DakaDakaCryptDemo/Models/Vignettes/<Model>.fbx, SourceArt/Original/Vignettes/<Model>.blend,
        Logs/acceptance/crypt-minimap/vignettes/<Model>-<view>.png
Frame (Blender): origin on the floor, front = -Y (Unity +Z), up = +Z. Colour: corner FLOAT_COLOR "Col", palette values are
LINEARISED (the FBX exporter converts linear->sRGB), alpha = surface kind / 10. UV "UVMap": only flames have u != 0.
Never calls read_factory_settings.
"""
import math
import os
import random

import bpy
import bmesh
from mathutils import Vector, Matrix

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
FBX_DIR = os.path.join(ROOT, "Assets", "DakaDakaCryptDemo", "Models", "Vignettes")
BLEND_DIR = os.path.join(ROOT, "SourceArt", "Original", "Vignettes")
REVIEW = os.path.join(ROOT, "Logs", "acceptance", "crypt-minimap", "vignettes")

STONE = [(104, 104, 96), (96, 96, 88), (88, 88, 80), (112, 112, 104)]
TRIM = [(144, 136, 112), (152, 136, 120), (128, 120, 104)]
BONE = [(206, 198, 172), (190, 182, 156), (214, 206, 182)]
CREV = (22, 20, 18)
WOOD = [(104, 64, 30), (92, 58, 28), (116, 74, 36), (84, 52, 26)]
BURNT = (46, 34, 26)
IRON = [(72, 66, 58), (54, 50, 46)]
CLOTH = [(84, 44, 34), (52, 60, 78), (60, 78, 52), (98, 74, 40), (70, 40, 60), (110, 90, 60)]
WAX = [(214, 200, 162), (222, 210, 176)]
CLAY = [(150, 86, 54), (138, 78, 48)]
PARCH = (206, 190, 150)
ROPE = (96, 72, 44)
GOLD = (168, 138, 62)
GLASS = (74, 112, 98)
FLAME_OUT = (255, 100, 20)
FLAME_CORE = (255, 214, 90)


def lin(c):
    c = c / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def clear():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images):
        for block in list(coll):
            if block.users == 0:
                coll.remove(block)


# ---------------------------------------------------------------- builder
class Builder:
    def __init__(self, name, seed):
        self.name = name
        self.rng = random.Random(seed)
        self.bm = bmesh.new()
        self.col = self.bm.loops.layers.float_color.new("Col")
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.base = Matrix.Identity(4)
        self.info = {}

    def add(self, t, M=None, spec=None, uvfn=None, shade=1.0):
        """Copy local bmesh `t` transformed by M into the model, colouring each face from spec."""
        rng = self.rng
        M = self.base @ (M if M is not None else Matrix.Identity(4))
        R3 = M.to_3x3()
        t.normal_update()
        vmap = {v: self.bm.verts.new(M @ v.co) for v in t.verts}
        for f in t.faces:
            try:
                nf = self.bm.faces.new([vmap[v] for v in f.verts])
            except ValueError:
                continue
            n = f.normal.copy()
            c = f.calc_center_median()
            rgb, kind = spec(n, c) if callable(spec) else spec
            k = rng.uniform(0.93, 1.06) * shade
            wn = R3 @ n
            wc = M @ c
            self.low = min(getattr(self, 'low', (9, '')), (wc.z, str(rgb)))
            if wn.z < -0.5:
                k *= 0.62
            elif wc.z < 0.035 and abs(wn.z) < 0.6:
                k *= 0.75
            col = (min(1.0, lin(rgb[0] * k)), min(1.0, lin(rgb[1] * k)), min(1.0, lin(rgb[2] * k)), kind / 10.0)
            for loop, v in zip(nf.loops, f.verts):
                loop[self.col] = col
                loop[self.uv].uv = uvfn(v.co) if uvfn else (0.0, 0.0)
        t.free()

    def finish(self):
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces[:], quad_method='BEAUTY', ngon_method='EAR_CLIP')
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for p in me.polygons:
            p.use_smooth = False
        me.color_attributes.active_color = me.color_attributes["Col"]
        me.color_attributes.render_color_index = me.color_attributes.active_color_index
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob


def T(p, rot=(0, 0, 0)):
    """Translation @ XYZ-euler rotation (degrees)."""
    from mathutils import Euler
    return Matrix.Translation(Vector(p)) @ Euler([math.radians(a) for a in rot], 'XYZ').to_matrix().to_4x4()


def frame(p, axis, wdir):
    ax = Vector(axis).normalized()
    wd = Vector(wdir)
    wd = (wd - ax * wd.dot(ax)).normalized()
    td = ax.cross(wd)
    p = Vector(p)
    return Matrix(((ax.x, wd.x, td.x, p.x), (ax.y, wd.y, td.y, p.y), (ax.z, wd.z, td.z, p.z), (0, 0, 0, 1)))


PLANE_XZ = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))   # local x->X, y->Z, z->-Y
PLANE_DRIP = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))  # local x->X, y->-Z, z->+Y


# ---------------------------------------------------------------- shape makers (local bmeshes)
def _recalc(t):
    bmesh.ops.recalc_face_normals(t, faces=t.faces[:])
    t.normal_update()


def box_t(sx, sy, sz, bevel=0.0):
    t = bmesh.new()
    bmesh.ops.create_cube(t, size=1.0)
    for v in t.verts:
        v.co = Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))
    if bevel > 0:
        bmesh.ops.bevel(t, geom=list(t.edges), offset=min(bevel, min(sx, sy, sz) * 0.3), offset_type='OFFSET',
                        segments=1, profile=0.5, affect='EDGES')
    _recalc(t)
    return t


def flat_t(pts):
    """Single polygon face (CCW in local XY, normal +Z)."""
    t = bmesh.new()
    t.faces.new([t.verts.new((x, y, 0)) for x, y in pts])
    t.normal_update()
    return t


def poly_t(pts, thick, bevel=0.0):
    """Polygon (CCW in local XY) extruded symmetrically along Z."""
    t = bmesh.new()
    h = thick / 2.0
    lo = [t.verts.new((x, y, -h)) for x, y in pts]
    hi = [t.verts.new((x, y, h)) for x, y in pts]
    n = len(pts)
    t.faces.new(list(reversed(lo)))
    t.faces.new(hi)
    for i in range(n):
        j = (i + 1) % n
        try:
            t.faces.new((lo[i], lo[j], hi[j], hi[i]))
        except ValueError:
            pass
    if bevel > 0:
        bmesh.ops.bevel(t, geom=list(t.edges), offset=bevel, offset_type='OFFSET', segments=1, profile=0.5, affect='EDGES')
    _recalc(t)
    return t


def lathe_t(profile, sides=8, skip=None, wob=0.0, rng=None, rot=0.0):
    t = bmesh.new()
    rings = []
    for (r, z) in profile:
        if r < 1e-6:
            v = t.verts.new((0, 0, z))
            rings.append([v] * sides)
        else:
            ring = []
            for i in range(sides):
                a = 2 * math.pi * i / sides + rot
                rr = r * (1 + (rng.uniform(-wob, wob) if (wob and rng) else 0))
                ring.append(t.verts.new((rr * math.cos(a), rr * math.sin(a), z)))
            rings.append(ring)
    for j in range(len(profile) - 1):
        for i in range(sides):
            if skip and skip(i, j):
                continue
            i2 = (i + 1) % sides
            vs = [rings[j][i], rings[j][i2], rings[j + 1][i2], rings[j + 1][i]]
            out = [v for k, v in enumerate(vs) if v is not vs[k - 1]]
            if len(set(out)) < 3:
                continue
            try:
                t.faces.new(out)
            except ValueError:
                pass
    t.normal_update()
    return t


def bar_t(a, b, ra, rb, sides=5, cap_a=True):
    """World-space tapered prism a->b (rb == 0: pointed)."""
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    u = d.cross(Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))).normalized()
    w = d.cross(u)
    t = bmesh.new()
    ra_ring, rb_ring = [], []
    for i in range(sides):
        ang = 2 * math.pi * (i + 0.5) / sides
        o = u * math.cos(ang) + w * math.sin(ang)
        ra_ring.append(t.verts.new(a + o * ra))
        if rb > 1e-6:
            rb_ring.append(t.verts.new(b + o * rb))
    tip = t.verts.new(b) if rb <= 1e-6 else None
    for i in range(sides):
        j = (i + 1) % sides
        if tip:
            t.faces.new((ra_ring[i], ra_ring[j], tip))
        else:
            t.faces.new((ra_ring[i], ra_ring[j], rb_ring[j], rb_ring[i]))
    if cap_a:
        t.faces.new(list(reversed(ra_ring)))
    if rb > 1e-6:
        t.faces.new(rb_ring)
    _recalc(t)
    return t


def blob_t(sx, sy, sz, rng, segs=5, rings=3, jit=0.18, flat=0.55):
    """Faceted stone/knob, origin at its centre; bottom flattened at -flat*sz."""
    t = bmesh.new()
    bmesh.ops.create_uvsphere(t, u_segments=segs, v_segments=rings, radius=1.0)
    for v in t.verts:
        k = 1 + rng.uniform(-jit, jit)
        p = Vector((v.co.x * sx * k, v.co.y * sy * k, v.co.z * sz * k))
        p.z = max(p.z, -flat * sz)
        v.co = p
    _recalc(t)
    return t


def quad_t(w, h):
    """Single quad in local XZ facing -Y."""
    t = bmesh.new()
    a, b, c, d = (t.verts.new(p) for p in ((-w / 2, 0, -h / 2), (w / 2, 0, -h / 2), (w / 2, 0, h / 2), (-w / 2, 0, h / 2)))
    t.faces.new((a, d, c, b))
    t.normal_update()
    return t


def flame_t(h, r):
    t = bmesh.new()
    base = [t.verts.new((r * 0.7 * math.cos(a), r * 0.7 * math.sin(a), 0)) for a in (0, math.pi / 2, math.pi, 1.5 * math.pi)]
    mid = [t.verts.new((r * math.cos(a), r * math.sin(a), h * 0.32)) for a in (0, math.pi / 2, math.pi, 1.5 * math.pi)]
    tip = t.verts.new((r * 0.15, 0, h))
    for i in range(4):
        j = (i + 1) % 4
        t.faces.new((base[i], base[j], mid[j], mid[i]))
        t.faces.new((mid[i], mid[j], tip))
    _recalc(t)
    return t


# ---------------------------------------------------------------- shared props
def wood(B, dark=1.0):
    return (tuple(c * dark for c in B.rng.choice(WOOD)), 1)


def stone(B):
    return (B.rng.choice(STONE), 0)


def plank(B, a, b, w, t, wdir, spec=None, jag0=0.0, jag1=0.0, bevel=0.005, nails=0, strap=False, burnt=False):
    """Board from a to b: width w along wdir, thickness t. jag: splintered end depth (m)."""
    a, b = Vector(a), Vector(b)
    L = (b - a).length
    base = spec or ((BURNT, 1) if burnt else wood(B))
    rgb0 = base[0]

    def sp(n, c):
        if abs(n.x) > 0.3:
            if jag0 or jag1:
                return ((150, 112, 66), 1)
            return (tuple(v * 0.78 for v in rgb0), 1)
        return base
    if jag0 or jag1:
        n = 4
        r = B.rng
        left = [(-L / 2 + jag0 * (r.uniform(0.15, 1.0) if k % 2 == 0 else r.uniform(0.0, 0.5)) if jag0 else -L / 2,
                 w / 2 - w * k / n) for k in range(n + 1)]
        right = [(L / 2 - jag1 * (r.uniform(0.15, 1.0) if k % 2 == 0 else r.uniform(0.0, 0.5)) if jag1 else L / 2,
                  -w / 2 + w * k / n) for k in range(n + 1)]
        tm = poly_t(right + left, t)
    else:
        tm = box_t(L, w, t, bevel)
    mid = (a + b) / 2
    M = frame(mid, b - a, wdir)
    B.add(tm, M, sp)
    ax = (b - a).normalized()
    wd = (Vector(wdir) - ax * Vector(wdir).dot(ax)).normalized()
    td = ax.cross(wd)
    for k in range(nails):
        s = (k + 0.5) / nails
        p = a + (b - a) * (0.08 + 0.84 * s) + td * (t / 2 + 0.002)
        nail(B, p, td)
    if strap:
        p = mid + td * (t / 2 + 0.004)
        B.add(box_t(0.045, w + 0.012, 0.007, 0.0), frame(p, ax, wd), (B.rng.choice(IRON), 2))
        for s in (-1, 1):
            nail(B, p + wd * (s * w * 0.3) + td * 0.004, td)
    return M


def nail(B, p, nrm):
    t = bmesh.new()
    h = 0.008
    t.faces.new([t.verts.new((-h, -h, 0)), t.verts.new((h, -h, 0)), t.verts.new((h, h, 0)), t.verts.new((-h, h, 0))])
    t.normal_update()
    B.add(t, _facing(Vector(p) + Vector(nrm).normalized() * 0.001, nrm), (IRON[1], 2))


def _facing(p, nrm):
    nrm = Vector(nrm).normalized()
    ref = Vector((0, 0, 1)) if abs(nrm.z) < 0.9 else Vector((1, 0, 0))
    u = ref.cross(nrm).normalized()
    v = nrm.cross(u)
    return Matrix(((u.x, v.x, nrm.x, p[0]), (u.y, v.y, nrm.y, p[1]), (u.z, v.z, nrm.z, p[2]), (0, 0, 0, 1)))


def stone_rubble(B, p, size, flat=0.5):
    rng = B.rng
    sx, sy, sz = size * rng.uniform(0.8, 1.3), size * rng.uniform(0.8, 1.2), size * rng.uniform(0.5, 0.8)
    tm = blob_t(sx, sy, sz, rng, 5, 3, 0.2, flat)
    B.add(tm, T((p[0], p[1], sz * flat + 0.004), (rng.uniform(-4, 4), rng.uniform(-4, 4), rng.uniform(0, 360))),
          lambda n, c: (rng.choice(STONE), 0))


def stake(B, base, direction, length, r=0.032):
    d = Vector(direction).normalized()
    base = Vector(base)
    tip = base + d * length
    shaft_end = base + d * (length * 0.72)
    spec = (B.rng.choice(WOOD), 1)
    B.add(bar_t(base, shaft_end, r, r * 0.8, 4), None, spec)
    B.add(bar_t(shaft_end, tip, r * 0.8, 0.0, 4, cap_a=False), None, lambda n, c: ((150, 112, 66), 1))


def crate(B, c, size, yaw, tilt=(0, 0), damaged=False):
    rng = B.rng
    base = rng.choice(WOOD)
    base = tuple(v * 0.9 for v in base)
    M0 = T((c[0], c[1], size / 2 + 0.002 + c[2]), (tilt[0], tilt[1], yaw))
    B.add(box_t(size, size, size, 0.0), M0, (base, 1))
    # slats
    for side in (-1, 1):
        for k in range(3):
            z = (k - 1) * size * 0.31
            if damaged and side == -1 and k == 2:
                continue
            col = (tuple(v * rng.uniform(0.85, 1.1) for v in rng.choice(WOOD)), 1)
            B.add(box_t(size * 1.0, 0.012, size * 0.2, 0.0), M0 @ T((0, side * (size / 2 + 0.004), z)), col)
            B.add(box_t(0.012, size * 1.0, size * 0.2, 0.0), M0 @ T((side * (size / 2 + 0.004), 0, z)), col)
    for dx in (-1, 1):
        B.add(box_t(0.055, 0.055, size * 1.02, 0.0), M0 @ T((dx * size * 0.43, -size * 0.43, 0)), (BURNT, 1))


def barrel(B, c, yaw, length=0.7, radius=0.28, lying=True, sides=8):
    rng = B.rng
    zs = [-length / 2, -length * 0.28, 0, length * 0.28, length / 2]
    f = lambda z: radius - 0.04 * (z / (length / 2)) ** 2 * 1.0
    prof = [(0, zs[0]), (f(zs[0]) * 0.93, zs[0]), (f(zs[1]), zs[1]), (f(zs[2]), zs[2]), (f(zs[3]), zs[3]),
            (f(zs[4]) * 0.93, zs[4]), (0, zs[4])]
    col = rng.choice(WOOD)

    def sp(n, cc):
        if abs(n.z) > 0.9:
            return ((66, 42, 24), 1)
        return (col, 1)
    tm = lathe_t(prof, sides, wob=0.012, rng=rng)
    # outward orientation: our profile starts at the bottom apex heading outwards
    rotm = T((0, 0, 0), (0, 90, 0)) if lying else Matrix.Identity(4)
    zc = radius + 0.012 if lying else length / 2
    M = T((c[0], c[1], zc + c[2])) @ T((0, 0, 0), (0, 0, yaw)) @ rotm
    B.add(tm, M, sp)
    for z in (-length * 0.3, length * 0.3):
        r0 = f(z) - 0.004
        hoop = lathe_t([(r0 + 0.012, z - 0.03), (r0 + 0.012, z + 0.03)], sides)
        B.add(hoop, M, (rng.choice(IRON), 2))


def chair_leg(B, p, dirv, length=0.4, w=0.042, jag=0.04):
    a = Vector(p)
    b = a + Vector(dirv).normalized() * length
    plank(B, a, b, w, w, (0, 0, 1) if abs(Vector(dirv).normalized().z) < 0.8 else (1, 0, 0), jag0=0.0, jag1=jag, bevel=0.004)


def skull(B, p, yaw=0.0, pitch=0.0, roll=0.0, scale=1.0):
    rng = B.rng
    base = rng.choice(BONE)
    M0 = T(p, (pitch, roll, yaw)) @ Matrix.Scale(scale, 4)
    bone = (base, 0)
    cr = bmesh.new()
    bmesh.ops.create_uvsphere(cr, u_segments=7, v_segments=4, radius=1.0)
    for v in cr.verts:
        v.co = Vector((v.co.x * 0.072, v.co.y * 0.086, max(v.co.z, -0.8) * 0.074 + 0.088))
    _recalc(cr)
    B.add(cr, M0, bone)
    B.add(box_t(0.1, 0.07, 0.056, 0.0), M0 @ T((0, -0.048, 0.052)), bone)
    B.add(box_t(0.082, 0.07, 0.028, 0.0), M0 @ T((0, -0.04, 0.014)), (tuple(v * 0.93 for v in base), 0))
    for s in (-1, 1):
        B.add(quad_t(0.03, 0.026), M0 @ T((s * 0.028, -0.0835, 0.072)), (CREV, 0))
    B.add(quad_t(0.014, 0.022), M0 @ T((0, -0.0835, 0.046)), (CREV, 0))
    B.add(quad_t(0.066, 0.011), M0 @ T((0, -0.0835, 0.027)), (BONE[2], 0))


def bone(B, a, b, r=0.011):
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    B.add(bar_t(a, b, r, r * 0.85, 4), None, (B.rng.choice(BONE), 0))
    for e, s in ((a, -1), (b, 1)):
        B.add(blob_t(0.02, 0.02, 0.016, B.rng, 5, 3, 0.1, 1.0), T(e + d * (s * 0.004)), (B.rng.choice(BONE), 0))


def book(B, c, yaw, w=0.15, th=0.035, h=0.22, tilt=(0, 0), cover=None, lying=True):
    rng = B.rng
    cov = cover or rng.choice(CLOTH)

    def sp(n, cc):
        if n.x > 0.7 or abs(n.z) > 0.7:
            return (PARCH, 0)
        return (cov, 0)
    # local: x width (spine at -x), y thickness, z height; lying flat: thickness vertical
    pitch = 90 if lying else 0
    M = T(c) @ T((0, 0, 0), (tilt[0], tilt[1], yaw)) @ T((0, 0, 0), (pitch, 0, 0))
    B.add(box_t(w, th, h, 0.0), M, sp)


def page(B, c, yaw, size=0.16):
    rng = B.rng
    s = size * rng.uniform(0.7, 1.0)
    pts = [(-s / 2, -s * 0.6 / 2), (s / 2, -s * 0.6 / 2 + rng.uniform(-0.01, 0.01)), (s / 2, s * 0.35),
           (s * 0.1, s * 0.6 / 2 + rng.uniform(0, 0.02)), (-s / 2, s * 0.6 / 2)]
    tm = poly_t(pts, 0.002)
    B.add(tm, T(c, (rng.uniform(-6, 6), rng.uniform(-6, 6), yaw)), (PARCH, 0))


def scroll(B, c, yaw, length=0.3):
    rng = B.rng
    M = T(c, (0, 0, yaw))
    tm = lathe_t([(0, -length / 2), (0.022, -length / 2), (0.024, 0), (0.022, length / 2), (0, length / 2)], 6)
    B.add(tm, M @ T((0, 0, 0.024), (0, 90, 0)), (PARCH, 0))
    for s in (-1, 1):
        B.add(lathe_t([(0.026, 0.0), (0.027, 0.012)], 6), M @ T((s * length * 0.2, 0, 0.024), (0, 90, 0)), (ROPE, 0))


def jar(B, c, yaw, tip=(0, 0), broken=False, scale=1.0):
    rng = B.rng
    prof = [(0, 0), (0.08, 0), (0.15, 0.12), (0.16, 0.20), (0.07, 0.31), (0.085, 0.335), (0.055, 0.335), (0.05, 0.28), (0, 0.27)]
    prof = [(r * scale * 0.75, z * scale * 0.75) for r, z in prof]
    clay = rng.choice(CLAY)
    skip = (lambda i, j: j >= 2 and i in (0, 1, 2) and (j >= 4 or i == 1)) if broken else None
    sp = lambda n, cc: ((60, 40, 30), 0) if n.z > 0.5 and cc.z > 0.19 else (clay, 0)
    B.add(lathe_t(prof, 7, skip=skip, wob=0.03, rng=rng), T(c, (tip[0], tip[1], yaw)), sp)


def bottle(B, c, yaw):
    prof = [(0, 0), (0.04, 0), (0.045, 0.02), (0.045, 0.1), (0.02, 0.16), (0.016, 0.24), (0.02, 0.25), (0.012, 0.25), (0.012, 0.2), (0, 0.19)]
    B.add(lathe_t(prof, 6), T(c, (0, 0, yaw)) @ T((0, 0, 0)), (GLASS, 7))


# ---------------------------------------------------------------- barricades
def post(B, x, y, h, jag=0.0, w=0.095):
    return plank(B, (x, y, 0.0), (x, y, h), w, w * 0.9, (1, 0, 0), jag0=0.0, jag1=jag, bevel=0.006)


def barricade_common(B, rubble_n=7, legs=2):
    rng = B.rng
    for _ in range(rubble_n):
        side = rng.choice((-1, 1))
        stone_rubble(B, (rng.uniform(-0.48, 0.48), -rng.uniform(0.1, 0.5) if side < 0 else rng.uniform(0.1, 0.38)),
                     rng.uniform(0.05, 0.1))


def barricade_a():
    B = Builder("Barricade_A", 101)
    rng = B.rng
    post(B, -0.54, 0, 1.28, 0.08)
    post(B, 0.54, 0, 1.08, 0.07)
    post(B, 0.02, 0, 0.9, 0.05)
    yf = -0.045 - 0.0175
    for z, x0, x1, ja, jb, tilt in ((0.17, -0.585, 0.585, 0, 0, 0.01), (0.40, -0.585, 0.585, 0, 0.0, -0.012),
                                    (0.63, -0.585, 0.585, 0.0, 0.05, 0.015), (0.86, -0.585, 0.06, 0, 0.06, -0.01),
                                    (1.09, -0.585, -0.1, 0, 0.07, 0.02)):
        plank(B, (x0, yf, z), (x1, yf, z + (x1 - x0) * tilt), 0.17, 0.035, (0, 0, 1), jag0=ja, jag1=jb, nails=3,
              strap=(z == 0.40))
    # diagonal brace on the back
    plank(B, (-0.5, 0.075, 0.08), (0.5, 0.075, 1.0), 0.1, 0.03, (1, 0, 0), jag1=0.0, bevel=0.005, nails=0)
    crate(B, (-0.3, -0.3, 0), 0.4, 14)
    barrel(B, (0.2, -0.36, 0), -12)
    # stakes pointing to the front (-Y), raised
    for x, z, dz in ((-0.46, 0.78, 0.45), (-0.16, 0.7, 0.4), (0.12, 0.98, 0.35), (0.36, 0.86, 0.5), (0.5, 0.64, 0.4)):
        d = Vector((rng.uniform(-0.12, 0.12), -1.0, dz)).normalized()
        stake(B, (x, yf - 0.02, z), d, 0.6)
    chair_leg(B, (-0.4, 0.2, 0.021), (1, 0.25, 0), 0.42, 0.042, 0.05)
    chair_leg(B, (0.12, 0.17, 0.021), (-0.3, 1, 0), 0.28, 0.036, 0.04)
    chair_leg(B, (0.28, 0.12, 0.021), (0.6, 1, 0), 0.26, 0.04, 0.05)
    barricade_common(B, 8)
    return B


def barricade_b():
    B = Builder("Barricade_B", 202)
    rng = B.rng
    post(B, -0.54, 0, 1.18, 0.05)
    post(B, 0.54, 0, 1.30, 0.09)
    # table on its side: top vertical in the line, legs pointing to the attackers
    tf = -0.07
    B.add(box_t(1.0, 0.045, 0.76, 0.008), T((0, tf, 0.40)), (rng.choice(WOOD), 1))
    for gx in (-0.25, 0.22):
        B.add(box_t(0.012, 0.01, 0.74), T((gx, tf - 0.025, 0.40)), (BURNT, 1))
    for lx in (-0.4, 0.4):
        for lz, ln, jg in ((0.1, 0.62, 0.0), (0.68, 0.62, 0.0)):
            if lx == 0.4 and lz == 0.68:
                ln, jg = 0.34, 0.05
            plank(B, (lx, tf - 0.02, lz), (lx, tf - 0.02 - ln + 0.03, lz), 0.052, 0.052, (0, 0, 1), jag1=jg, bevel=0.004)
    plank(B, (-0.4, -0.2, 0.1), (0.4, -0.2, 0.1), 0.07, 0.025, (0, 0, 1), bevel=0.004, nails=2)
    plank(B, (-0.4, -0.2, 0.68), (0.4, -0.2, 0.68), 0.07, 0.025, (0, 0, 1), bevel=0.004, nails=2)
    # planks above the table
    for z, x0, x1, ja, jb in ((0.92, -0.585, 0.585, 0, 0.0), (1.12, -0.585, 0.3, 0.04, 0.07), (1.0, 0.1, 0.585, 0.06, 0)):
        yf = -0.045 - 0.0175
        plank(B, (x0, yf, z), (x1, yf, z + 0.01), 0.17, 0.035, (0, 0, 1), jag0=ja, jag1=jb, nails=3, strap=(z == 0.92))
    # back planks and a prop
    plank(B, (-0.5, 0.075, 0.1), (-0.5, 0.075, 1.0), 0.12, 0.03, (1, 0, 0), jag1=0.05, nails=2)
    plank(B, (0.0, 0.09, 0.1), (0.5, 0.09, 0.95), 0.1, 0.03, (1, 0, 0), nails=2)
    crate(B, (-0.18, 0.24, 0), 0.34, -8, damaged=True)
    crate(B, (-0.12, 0.25, 0.34), 0.26, 20, damaged=False)
    for x, z, dz in ((-0.48, 0.96, 0.4), (-0.1, 1.04, 0.45), (0.28, 1.22, 0.3), (0.5, 0.95, 0.35)):
        d = Vector((rng.uniform(-0.15, 0.15), -1.0, dz)).normalized()
        stake(B, (x, -0.09, z), d, 0.56, 0.03)
    # a stake fallen on the floor
    stake(B, (0.1, -0.45, 0.03), (1.0, -0.15, 0.0), 0.4)
    chair_leg(B, (0.1, 0.25, 0.021), (0.9, 0.2, 0), 0.38, 0.04, 0.05)
    chair_leg(B, (0.42, 0.12, 0.021), (0.1, 1.0, 0), 0.3, 0.036, 0.05)
    chair_leg(B, (-0.46, -0.3, 0.021), (-0.1, -1.0, 0), 0.3, 0.04, 0.05)
    barricade_common(B, 9)
    return B


def barricade_c():
    B = Builder("Barricade_C", 303)
    rng = B.rng
    post(B, -0.54, 0, 1.12, 0.07)
    post(B, 0.54, 0, 1.38, 0.08)
    post(B, -0.18, 0, 1.46, 0.09)
    yf = -0.045 - 0.0175
    # low planks complete, upper planks smashed: a gap with hanging stubs
    plank(B, (-0.585, yf, 0.14), (0.585, yf, 0.15), 0.19, 0.035, (0, 0, 1), nails=3, strap=True)
    plank(B, (-0.585, yf, 0.38), (0.585, yf, 0.36), 0.17, 0.035, (0, 0, 1), jag1=0.04, nails=3)
    plank(B, (-0.585, yf, 0.60), (-0.2, yf, 0.62), 0.17, 0.035, (0, 0, 1), jag1=0.08, nails=2)
    plank(B, (0.585, yf, 0.62), (0.04, yf, 0.60), 0.17, 0.035, (0, 0, 1), jag1=0.08, nails=2)
    plank(B, (-0.585, yf, 1.0), (-0.12, yf, 1.04), 0.17, 0.035, (0, 0, 1), jag1=0.07, nails=2)
    # smashed gap: hanging plank end, a splintered plank leaning
    plank(B, (0.585, yf, 1.12), (0.18, yf - 0.03, 0.9), 0.15, 0.035, (0, 0, 1), jag1=0.09, nails=2)
    plank(B, (0.32, -0.3, 0.13), (-0.12, -0.5, 0.62), 0.16, 0.034, (0, 1, 0), jag0=0.07, jag1=0.07)
    plank(B, (-0.1, 0.075, 0.1), (0.35, 0.075, 1.18), 0.1, 0.03, (1, 0, 0), jag1=0.0)
    plank(B, (-0.5, 0.075, 0.12), (-0.2, 0.075, 1.2), 0.1, 0.03, (1, 0, 0), jag1=0.0)
    barrel(B, (-0.27, -0.36, 0), 6, 0.58, 0.26)
    barrel(B, (0.2, -0.33, 0), -18, 0.58, 0.27)
    crate(B, (-0.05, 0.24, 0), 0.34, 22, damaged=True)
    crate(B, (0.34, 0.26, 0), 0.26, -12)
    for x, z, dz in ((-0.46, 0.8, 0.5), (-0.28, 0.72, 0.35), (0.38, 0.54, 0.4), (0.12, 0.34, 0.3)):
        d = Vector((rng.uniform(-0.12, 0.12), -1.0, dz)).normalized()
        stake(B, (x, yf - 0.02, z), d, 0.58 if x != 0.12 else 0.3)
    # broken chair: seat pieces and legs
    chair_leg(B, (-0.5, 0.15, 0.021), (1, 0.3, 0), 0.36, 0.042, 0.05)
    chair_leg(B, (-0.1, 0.2, 0.021), (-0.4, 1, 0), 0.26, 0.036, 0.04)
    plank(B, (0.5, -0.5, 0.0135), (0.2, -0.6, 0.0135), 0.2, 0.025, (0.1, -0.3, 0), jag1=0.06, bevel=0.004)
    barricade_common(B, 8)
    return B


# ---------------------------------------------------------------- offering shrine
def candle(B, p, h, r=0.016, lit=False, drips=True, wick=True):
    rng = B.rng
    sides = 5
    t = bmesh.new()
    rb = [t.verts.new((r * math.cos(2 * math.pi * i / sides), r * math.sin(2 * math.pi * i / sides), 0)) for i in range(sides)]
    rt = [t.verts.new((r * 0.9 * math.cos(2 * math.pi * i / sides), r * 0.9 * math.sin(2 * math.pi * i / sides),
                       h + rng.uniform(-0.007, 0.004))) for i in range(sides)]
    ctr = t.verts.new((0, 0, h - 0.008))
    for i in range(sides):
        j = (i + 1) % sides
        t.faces.new((rb[i], rb[j], rt[j], rt[i]))
        t.faces.new((rt[i], rt[j], ctr))
    _recalc(t)
    wax = rng.choice(WAX)
    B.add(t, T(p), (wax, 0))
    if drips:
        for _ in range(1):
            a = rng.uniform(0, 2 * math.pi)
            q = Vector(p) + Vector((math.cos(a) * r * 1.02, math.sin(a) * r * 1.02, 0))
            B.add(bar_t(q + Vector((0, 0, h - 0.002)), q + Vector((0, 0, h - rng.uniform(0.03, 0.07))), 0.0055, 0.0035, 4),
                  None, (rng.choice(WAX), 0))
    if wick and lit:
        B.add(box_t(0.004, 0.004, 0.012), T((p[0], p[1], p[2] + h)), (CREV, 0))
    if lit:
        seed = rng.random()
        fh = rng.uniform(0.04, 0.055)
        uvf = lambda co, fh=fh, seed=seed: (max(0.0, min(1.0, co.z / fh)), seed)
        B.add(flame_t(fh, 0.011), T((p[0], p[1], p[2] + h + 0.006)), (FLAME_OUT, 4), uvf)
        B.add(flame_t(fh * 0.7, 0.0055), T((p[0], p[1], p[2] + h + 0.006)), (FLAME_CORE, 4), uvf)
        return Vector((p[0], p[1], p[2] + h + 0.006 + fh * 0.4))
    return None


def wax_pool(B, c, r):
    rng = B.rng
    pts = []
    n = 7
    for i in range(n):
        a = 2 * math.pi * i / n
        rr = r * rng.uniform(0.7, 1.15)
        pts.append((math.cos(a) * rr, math.sin(a) * rr))
    B.add(flat_t(pts), T((c[0], c[1], c[2] + 0.004)), (rng.choice(WAX), 0))


def wax_drip(B, x, ztop, yfront, length):
    rng = B.rng
    w = rng.uniform(0.012, 0.018)
    bw = w * 1.7
    L = length
    pts = [(-w / 2, 0), (-w / 2 * 0.8, L * 0.6), (-bw / 2, L * 0.86), (0, L), (bw / 2, L * 0.86), (w / 2 * 0.8, L * 0.6), (w / 2, 0)]
    pts = [(px, -py) for px, py in pts]
    pts.reverse()
    # in PLANE_DRIP local y -> -Z: run goes down for positive y; so use positive y directly
    pts = [(px, py) for px, py in [(-w / 2, 0), (-w / 2 * 0.8, L * 0.6), (-bw / 2, L * 0.86), (0, L), (bw / 2, L * 0.86), (w / 2 * 0.8, L * 0.6), (w / 2, 0)]]
    pts.reverse()
    B.add(flat_t(pts), Matrix.Translation(Vector((x, yfront - 0.0015, ztop))) @ PLANE_DRIP, (rng.choice(WAX), 0))


def crack(B, c, length, plane=PLANE_XZ, horizontal=False):
    rng = B.rng
    n = 6
    left, right = [], []
    for k in range(n + 1):
        s = length * k / n
        off = rng.uniform(-0.012, 0.012)
        left.append((off - 0.002, s))
        right.append((off + 0.002 + 0.001 * rng.random(), s))
    pts = left + list(reversed(right))
    if horizontal:
        pts = [(py, px) for px, py in pts]
    B.add(flat_t(pts), Matrix.Translation(Vector(c)) @ plane, (CREV, 0))


def shrine():
    B = Builder("OfferingShrine", 404)
    rng = B.rng
    trimc = lambda: (rng.choice(TRIM), 0)
    gap = 0.006
    # stepped base
    def course(x0, x1, ytop_front, z0, z1, splits, spec):
        edges = [x0] + splits + [x1]
        for i in range(len(edges) - 1):
            xa, xb = edges[i] + (gap if i else 0), edges[i + 1] - (gap if i < len(edges) - 2 else 0)
            B.add(box_t(xb - xa, -ytop_front, z1 - z0, 0.007), T(((xa + xb) / 2, ytop_front / 2, (z0 + z1) / 2)), spec())
    course(-0.62, 0.62, -0.42, 0.0, 0.14, [-0.22, 0.2], lambda: stone(B))
    course(-0.5, 0.5, -0.32, 0.14, 0.27, [0.03], lambda: stone(B))
    course(-0.46, 0.46, -0.22, 0.27, 0.40, [-0.1, 0.17], trimc)
    z0, zt, r_in, r_out = 1.04, 1.5, 0.34, 0.44
    # dark recess back
    pts = [(-0.34, 0.40), (0.34, 0.40), (0.34, z0)] + [(0.34 * math.cos(math.radians(a)), z0 + 0.34 * math.sin(math.radians(a))) for a in range(15, 180, 15)] + [(-0.34, z0)]
    B.add(poly_t(pts, 0.03), Matrix.Translation(Vector((0, -0.0, 0))) @ PLANE_XZ, ((46, 44, 40), 0))
    # filler halves around the arch, voussoirs
    right = [(0.44, z0), (0.52, z0), (0.52, zt), (0, zt)] + [(0.44 * math.cos(math.radians(a)), z0 + 0.44 * math.sin(math.radians(a))) for a in (90, 75, 60, 45, 30, 15)]
    left = [(-px, py) for px, py in reversed(right)]
    for half in (right, left):
        B.add(poly_t(half, 0.10), Matrix.Translation(Vector((0, -0.05, 0))) @ PLANE_XZ, trimc())
    for side in (1, -1):
        angs = [0, 15, 30, 45, 60, 75, 90]
        for k in range(6):
            a0, a1 = math.radians(angs[k]), math.radians(angs[k + 1])
            q = [(r_in * math.cos(a0) * side, z0 + r_in * math.sin(a0)), (r_out * math.cos(a0) * side, z0 + r_out * math.sin(a0)),
                 (r_out * math.cos(a1) * side, z0 + r_out * math.sin(a1)), (r_in * math.cos(a1) * side, z0 + r_in * math.sin(a1))]
            if side < 0:
                q.reverse()
            B.add(poly_t(q, 0.14), Matrix.Translation(Vector((0, -0.07, 0))) @ PLANE_XZ, trimc())
    # stiles
    for s in (1, -1):
        B.add(box_t(0.08, 0.10, z0 - 0.40, 0.0), T((s * 0.48, -0.05, (z0 + 0.40) / 2)), trimc())
    # pilasters: left intact, right broken
    for s in (1, -1):
        top = 0.98 if s < 0 else 0.76
        B.add(box_t(0.17, 0.17, 0.06, 0.0), T((s * 0.39, -0.085, 0.43)), trimc())
        if s < 0:
            B.add(box_t(0.1, 0.12, 0.52, 0.0), T((s * 0.39, -0.075, 0.46 + 0.26)), trimc())
            B.add(box_t(0.17, 0.17, 0.06, 0.0), T((s * 0.39, -0.085, 1.01)), trimc())
        else:
            jag = [(0.34, 0.46), (0.44, 0.46), (0.44, 0.73), (0.425, 0.8), (0.40, 0.7), (0.385, 0.84), (0.36, 0.76), (0.34, 0.82)]
            B.add(poly_t(jag, 0.12), Matrix.Translation(Vector((0, -0.075, 0))) @ PLANE_XZ, trimc())
    crack(B, (-0.395, -0.141, 0.62), 0.28)
    crack(B, (0.39, -0.141, 0.5), 0.2)
    crack(B, (0.28, -0.1425, 1.08), 0.34, horizontal=False)
    # cornice
    B.add(box_t(1.16, 0.21, 0.08, 0.008), T((0, -0.105, 1.54)), trimc())
    B.add(box_t(1.08, 0.16, 0.06, 0.008), T((0, -0.08, 1.60)), trimc())
    B.add(box_t(0.09, 0.15, 0.1, 0.006), T((0, -0.075, 1.46)), trimc())  # keystone-ish
    # fallen capital and chips at the foot
    B.add(box_t(0.17, 0.15, 0.06, 0.0), T((0.42, -0.5, 0.032), (0, 0, 15)), trimc())
    B.add(box_t(0.07, 0.07, 0.09, 0.0), T((0.2, -0.5, 0.047), (0, 0, 65)), trimc())
    for _ in range(5):
        stone_rubble(B, (rng.uniform(0.0, 0.58), rng.uniform(-0.55, -0.48)), rng.uniform(0.02, 0.035))
    # --- offerings. surfaces: t1 z .14 (y -.42..-.32 strip), t2 .27 (y -.32..-.22 strip), niche floor .40
    # skulls
    skull(B, (-0.4, -0.38, 0.14), 20, 0, 0)
    skull(B, (0.34, -0.37, 0.14), -30, 0, 0)
    skull(B, (-0.2, -0.16, 0.40), 12, 0, 0)
    skull(B, (-0.06, -0.28, 0.27), -14, 0, 0)
    skull(B, (-0.42, -0.5, 0.0), 90, 0, 0)
    # candles
    lit_pos = []
    lit = [((0.18, -0.2, 0.40), 0.16, True), ((0.24, -0.17, 0.40), 0.1, True), ((0.12, -0.17, 0.40), 0.07, True), ((0.2, -0.26 + 0.04, 0.40), 0.05, False)]
    for p, h, l in lit:
        r = candle(B, p, h, 0.016, l)
        if r is not None:
            lit_pos.append(r)
    wax_pool(B, (0.18, -0.19, 0.40), 0.075)
    others = [((-0.2, -0.1, 0.40), 0.12), ((-0.3, -0.2, 0.40), 0.05), ((-0.02, -0.08, 0.40), 0.18), ((0.02, -0.16, 0.40), 0.04),
              ((-0.44, -0.3, 0.14), 0.08), ((-0.28, -0.37, 0.14), 0.05), ((0.18, -0.36, 0.14), 0.12), ((0.52, -0.36, 0.14), 0.07),
              ((0.45, -0.26, 0.27), 0.1), ((-0.34, -0.26, 0.27), 0.06), ((0.12, -0.27, 0.27), 0.09), ((0.5, -0.4, 0.14), 0.04)]
    for p, h in others:
        candle(B, p, h, rng.uniform(0.013, 0.02), False)
        wax_pool(B, p, rng.uniform(0.035, 0.06))
    # wax running down the steps
    for x, zt, y, ln in ((0.2, 0.40, -0.22, 0.12), (0.27, 0.40, -0.22, 0.2), (0.1, 0.40, -0.22, 0.09), (-0.02, 0.40, -0.22, 0.13),
                         (0.45, 0.27, -0.32, 0.12), (-0.34, 0.27, -0.32, 0.1), (0.12, 0.27, -0.32, 0.13), (0.18, 0.14, -0.42, 0.1),
                         (0.5, 0.14, -0.42, 0.1), (-0.28, 0.14, -0.42, 0.06), (-0.44, 0.14, -0.42, 0.08)):
        wax_drip(B, x, zt, y, ln)
    wax_pool(B, (0.2, -0.3, 0.27), 0.04)
    wax_pool(B, (0.19, -0.4, 0.14), 0.045)
    # coins
    for i in range(10):
        if i < 4:
            q = (rng.uniform(-0.3, 0.3), rng.uniform(-0.21, -0.1), 0.40)
        elif i < 8:
            q = (rng.uniform(-0.5, 0.5), rng.uniform(-0.4, -0.33), 0.14)
        else:
            q = (rng.uniform(-0.3, 0.3), rng.uniform(-0.31, -0.24), 0.27)
        B.add(flat_t([(0.02 * math.cos(k * math.pi / 3), 0.02 * math.sin(k * math.pi / 3)) for k in range(6)]), T((q[0], q[1], q[2] + 0.002), (rng.uniform(-4, 4), rng.uniform(-4, 4), rng.uniform(0, 360))), (GOLD, 2))
    # cracked bowl on the middle step
    bc = rng.choice(CLAY)
    prof = [(0, 0), (0.035, 0), (0.07, 0.025), (0.09, 0.055), (0.08, 0.055), (0.058, 0.03), (0, 0.016)]
    B.add(lathe_t(prof, 7, skip=lambda i, j: i in (2, 3) and j >= 2, wob=0.03, rng=rng), T((-0.22, -0.27, 0.27), (0, 0, 15)), (bc, 0))
    B.add(box_t(0.05, 0.03, 0.01, 0.002), T((-0.12, -0.27, 0.278), (0, 8, 33)), (tuple(v * 0.9 for v in bc), 0))
    # bones
    bone(B, (0.3, -0.34, 0.153), (0.46, -0.31, 0.153))
    bone(B, (0.05, -0.15, 0.412), (0.12, -0.08, 0.412), 0.009)
    bone(B, (-0.58, -0.52, 0.011), (-0.48, -0.4, 0.011), 0.011)
    # dried flowers
    for k, (fx, fy, fz, ang) in enumerate(((0.0, -0.3, 0.27, 30), (-0.3, -0.34, 0.14, 200), (0.3, -0.24, 0.40, 100))):
        for s in range(2):
            a = math.radians(ang + s * 20)
            d = Vector((math.cos(a), math.sin(a), 0.12))
            st = Vector((fx, fy, fz + 0.004))
            en = st + d * 0.14
            B.add(bar_t(st, en, 0.0035, 0.003, 3, cap_a=False), None, ((84, 70, 40), 0))
            B.add(blob_t(0.015, 0.015, 0.012, rng, 5, 3, 0.2, 1.0), T(en), (rng.choice(((110, 90, 60), (98, 74, 40), (70, 40, 60))), 0))
    B.info["lit"] = sum(lit_pos, Vector()) / len(lit_pos)
    B.info["lit_top"] = max(lit_pos, key=lambda v: v.z)
    return B


# ---------------------------------------------------------------- collapsed shelf
def shelf():
    """Tall bookcase toppled forward: top edge on the floor, foot propped on rubble, back boards face up."""
    B = Builder("CollapsedShelf", 505)
    rng = B.rng
    H, D, HW = 1.85, 0.34, 0.46
    a = math.radians(114)
    R = Matrix.Rotation(a, 4, 'X')
    corners = [Vector((x, y, z)) for x in (-HW, HW) for y in (-D - 0.02, 0) for z in (0, H + 0.01)]
    pts = [R @ c for c in corners]
    dz = -min(p.z for p in pts)
    dy = 0.02 - max(p.y for p in pts)
    fall = Matrix.Rotation(math.radians(-3), 4, 'Z') @ Matrix.Translation(Vector((0, dy, dz))) @ R
    B.base = fall
    wd = lambda: (rng.choice(WOOD), 1)
    # stiles: left whole, right snapped with a jagged stub
    B.add(box_t(0.045, D, H, 0.005), T((-HW + 0.0225, -D / 2, H / 2)), wd())
    B.add(box_t(0.045, D, 1.35, 0.005), T((HW - 0.0225, -D / 2, 0.675)), wd())
    jag = [(0.0, 0.0), (0.045, 0.0), (0.045, 0.16), (0.03, 0.26), (0.015, 0.12), (0.0, 0.22)]
    B.add(poly_t(jag, D), frame((HW - 0.045, -D / 2, 1.35), (1, 0, 0), (0, 0, 1)), lambda n, c: ((150, 112, 66), 1))
    zs = [0.09, 0.5, 0.91, 1.32, 1.73]
    for z in zs:
        if abs(z - 0.91) < 1e-6:
            plank(B, (-HW + 0.045, -D / 2, z), (0.02, -D / 2, z), D - 0.03, 0.03, (0, 1, 0), jag1=0.08, bevel=0.005)
        else:
            B.add(box_t(2 * HW - 0.09, D - 0.03, 0.03, 0.004), T((0, -D / 2, z)), wd())
    B.add(box_t(2 * HW + 0.06, D + 0.04, 0.05, 0.006), T((0, -D / 2, 1.835)), wd())     # top cornice
    B.add(box_t(2 * HW - 0.04, D - 0.02, 0.07, 0.005), T((0, -D / 2, 0.035)), wd())    # plinth
    # back boards: one missing, one snapped, one split
    bw = (2 * HW - 0.09) / 4
    for i in range(4):
        x = -HW + 0.045 + bw / 2 + i * bw
        if i == 1:
            continue
        top = {2: 0.95}.get(i, 1.8)
        spec = (tuple(v * 0.93 for v in rng.choice(WOOD)), 1)
        plank(B, (x, -0.009, 0.07), (x, -0.009, top), bw - 0.004, 0.018, (1, 0, 0), jag1=(0.1 if top < 1.8 else 0.0),
              bevel=0.003, spec=spec, nails=0)
    # books jammed in the openings, a few hanging out of the front
    for zc, x0, n in ((zs[0], -0.4, 7), (zs[1], 0.0, 5), (zs[2], -0.35, 3), (zs[3], 0.05, 6)):
        x = x0
        for k in range(n):
            h = rng.uniform(0.24, 0.34)
            w = rng.uniform(0.03, 0.055)
            out = rng.uniform(0.05, 0.14) if k % 3 == 1 else 0.0
            cv = rng.choice(CLOTH)
            B.add(box_t(w, 0.2, h, 0.0), T((x + w / 2, -D / 2 - out * 0.6, zc + 0.015 + h / 2), (0, rng.uniform(-9, 9), 0)),
                  lambda n_, c_, cv=cv: ((PARCH, 0) if n_.y > 0.7 or abs(n_.z) > 0.7 else (cv, 0)))
            x += w + 0.004
    foot_l = fall @ Vector((-0.3, -D, 0.0))
    foot_r = fall @ Vector((0.3, -D, 0.0))
    B.base = Matrix.Identity(4)
    # supports under the raised foot: snapped stile props, rubble blocks, a toppled stool
    plank(B, (0.3, -0.62, 0.05), (0.3, foot_r.y - 0.02, foot_r.z - 0.03), 0.06, 0.05, (1, 0, 0), jag0=0.05, bevel=0.004)
    plank(B, (-0.3, -0.5, 0.05), (-0.3, foot_l.y - 0.02, foot_l.z - 0.03), 0.06, 0.05, (1, 0, 0), bevel=0.004)
    for (bx, by, bz, sz, ry) in ((0.1, -0.32, 0.1, 0.2, 10), (-0.12, -0.4, 0.09, 0.18, -20), (0.0, -0.36, 0.28, 0.16, 30)):
        B.add(box_t(sz * 1.4, sz * 1.2, sz, 0.01), T((bx, by, bz), (0, 0, ry)), (rng.choice(STONE), 0))
    B.add(box_t(0.34, 0.34, 0.035, 0.004), T((-0.6, -1.1, 0.19), (90, 0, 15)), wd())     # stool seat on edge
    for lx, lz, ln, jg in ((-0.7, 0.1, 0.36, 0.0), (-0.5, 0.1, 0.36, 0.0), (-0.7, 0.28, 0.2, 0.04)):
        plank(B, (lx, -1.12, lz), (lx, -1.12 - ln, lz), 0.04, 0.04, (1, 0, 0), jag1=jg, bevel=0.003)
    # spill: heaps and a fan at the top end, books beside the shelf and under the foot
    def heap(cx, cy, n, spread):
        for k in range(n):
            layer = k // 4
            ang = rng.uniform(0, 2 * math.pi)
            rr = rng.uniform(0, spread) * (1 - layer * 0.18)
            w, th, h = rng.uniform(0.12, 0.17), rng.uniform(0.025, 0.05), rng.uniform(0.18, 0.26)
            z = 0.02 + layer * 0.042 + th / 2 + rng.uniform(0, 0.012)
            book(B, (cx + math.cos(ang) * rr, cy + math.sin(ang) * rr, z), rng.uniform(0, 360), w, th, h,
                 tilt=(rng.uniform(-8, 8), rng.uniform(-8, 8)))
    heap(-0.3, -2.12, 10, 0.2)
    heap(0.3, -2.05, 8, 0.17)
    for k in range(16):
        ang = math.radians(rng.uniform(-70, 70))
        rr = rng.uniform(0.2, 0.55)
        cx, cy = math.sin(ang) * rr * 1.0, -1.95 - math.cos(ang) * rr * 0.9
        book(B, (cx, cy, 0.02 + (k % 3) * 0.035 + rng.uniform(0, 0.01)), math.degrees(ang) + rng.uniform(-25, 25), rng.uniform(0.12, 0.16),
             rng.uniform(0.025, 0.045), rng.uniform(0.18, 0.25), tilt=(rng.uniform(-8, 8), rng.uniform(-8, 8)))
    for sx_ in (-1, 1):
        for _ in range(5):
            book(B, (sx_ * rng.uniform(0.58, 0.68), rng.uniform(-1.5, -0.25), 0.02 + rng.uniform(0, 0.02)), rng.uniform(0, 360), rng.uniform(0.12, 0.17),
                 rng.uniform(0.025, 0.04), rng.uniform(0.18, 0.25), tilt=(rng.uniform(-6, 6), rng.uniform(-6, 6)))
    for _ in range(6):
        book(B, (rng.uniform(-0.4, 0.4), rng.uniform(-0.9, -0.15), 0.02 + rng.uniform(0, 0.02)), rng.uniform(0, 360), rng.uniform(0.12, 0.17),
             rng.uniform(0.025, 0.04), rng.uniform(0.18, 0.25), tilt=(rng.uniform(-6, 6), rng.uniform(-6, 6)))
    ob = T((0.05, -1.75, 0.0), (0, 0, 20))
    cov = rng.choice(CLOTH)
    for s in (-1, 1):
        B.add(box_t(0.15, 0.2, 0.008), ob @ T((s * 0.078, 0, 0.007), (0, s * -4, 0)), (cov, 0))
        B.add(box_t(0.14, 0.19, 0.022), ob @ T((s * 0.074, 0, 0.022), (0, s * -4, 0)), lambda n, c: (PARCH, 0))
    for _ in range(12):
        page(B, (rng.uniform(-0.75, 0.72), rng.uniform(-2.42, -1.2), 0.002 + rng.uniform(0, 0.04)), rng.uniform(0, 360))
    plank(B, (0.68, -0.4, 0.012), (0.64, -1.2, 0.012), 0.22, 0.018, (1, 0, 0), jag0=0.08, jag1=0.06, bevel=0.003)
    plank(B, (-0.74, -0.4, 0.015), (-0.72, -1.0, 0.015), 0.2, 0.03, (1, 0, 0), jag0=0.07, bevel=0.004)
    jar(B, (-0.55, -2.3, 0.0), 40, (0, 0), broken=True)
    jar(B, (0.62, -1.75, 0.14), 100, (90, 0))
    for _ in range(6):
        B.add(blob_t(0.035, 0.03, 0.01, rng, 4, 2, 0.3, 0.9), T((rng.uniform(-0.75, -0.35), rng.uniform(-2.35, -2.0), 0.012), (0, 0, rng.uniform(0, 360))), (rng.choice(CLAY), 0))
    bottle(B, (0.62, -2.15, 0.0), 0)
    B.add(lathe_t([(0, 0), (0.04, 0), (0.045, 0.02), (0.045, 0.1), (0.02, 0.16), (0.016, 0.24), (0.012, 0.25), (0, 0.25)], 6), T((0.35, -1.45, 0.047), (0, 90, 30)), (GLASS, 7))
    for _ in range(4):
        B.add(poly_t([(0, 0), (0.025, 0.005), (0.01, 0.03)], 0.002), T((0.4 + rng.uniform(-0.1, 0.1), -1.45 + rng.uniform(-0.1, 0.1), 0.003), (0, 0, rng.uniform(0, 360))), (GLASS, 7))
    scroll(B, (0.15, -2.4, 0.01), 20)
    scroll(B, (0.62, -2.35, 0.01), -40, 0.26)
    scroll(B, (-0.3, -1.25, 0.01), 75, 0.28)
    bone(B, (-0.12, -2.4, 0.011), (0.02, -2.34, 0.011))
    bone(B, (0.45, -2.45, 0.011), (0.53, -2.3, 0.011), 0.009)
    bone(B, (-0.65, -1.9, 0.011), (-0.7, -2.05, 0.011), 0.009)
    return B


# ---------------------------------------------------------------- review + export
def review(ob, name, views):
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    eevee = next((e for e in engines if "EEVEE" in e), engines[0])
    try:
        scene.render.engine = eevee
    except TypeError as err:
        print("engine", err)
    mat = bpy.data.materials.new("Rev_" + name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    attr = nodes.new("ShaderNodeVertexColor")
    attr.layer_name = "Col"
    mat.node_tree.links.new(attr.outputs[0], bsdf.inputs[0])
    bsdf.inputs["Roughness"].default_value = 0.85
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    extras = []
    gm = bpy.data.materials.new("floor")
    gm.diffuse_color = (0.12, 0.11, 0.10, 1)
    gm.use_nodes = True
    next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs[0].default_value = (0.08, 0.075, 0.07, 1)
    for nm, loc, rot, scale in (("Floor", (0, -1.5, -0.002), (0, 0, 0), 6), ("Wall", (0, 0.02, 1.5), (math.radians(90), 0, 0), 6)):
        bpy.ops.mesh.primitive_plane_add(size=scale, location=loc, rotation=rot)
        pl = bpy.context.active_object
        pl.name = nm
        pl.data.materials.append(gm)
        extras.append(pl)
    if name.startswith("Barricade"):
        extras[1].location = (0, 3.0, 1.5)
    for nm, rot, en in (("Key", (math.radians(55), 0, math.radians(-35)), 4.0), ("Fill", (math.radians(70), 0, math.radians(140)), 1.4)):
        light = bpy.data.objects.new(nm, bpy.data.lights.new(nm, 'SUN'))
        light.data.energy = en
        light.rotation_euler = rot
        scene.collection.objects.link(light)
        extras.append(light)
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    world = bpy.data.worlds.new("w") if not bpy.data.worlds else bpy.data.worlds[0]
    world.color = (0.2, 0.2, 0.22)
    scene.world = world
    scene.view_settings.view_transform = 'Standard'
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.lens = 50
    os.makedirs(REVIEW, exist_ok=True)
    for vname, target, direction, dist in views:
        d = Vector(direction).normalized()
        cam.location = Vector(target) + d * dist
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(REVIEW, "%s-%s.png" % (name, vname))
        bpy.ops.render.render(write_still=True)
    for o in extras + [cam]:
        bpy.data.objects.remove(o, do_unlink=True)
    ob.data.materials.clear()


def export(ob, name):
    os.makedirs(FBX_DIR, exist_ok=True)
    os.makedirs(BLEND_DIR, exist_ok=True)
    for o in bpy.context.scene.objects:
        o.select_set(o is ob)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(FBX_DIR, name + ".fbx"), use_selection=True, object_types={'MESH'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                             mesh_smooth_type='FACE', colors_type='SRGB', use_mesh_modifiers=True, bake_space_transform=True,
                             add_leaf_bones=False)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(BLEND_DIR, name + ".blend"))


def run(builder, views_fn):
    clear()
    B = builder()
    ob = B.finish()
    me = ob.data
    me.calc_loop_triangles()
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    mn = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
    mx = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
    print("VIGNETTE %s tris=%d bbox min=(%.3f, %.3f, %.3f) max=(%.3f, %.3f, %.3f)" % (B.name, len(me.loop_triangles), *mn, *mx))
    print('VIGNETTE %s lowest face centre z=%.3f %s' % (B.name, *getattr(B, 'low', (0, ''))))
    for k, v in B.info.items():
        print("VIGNETTE %s %s = (%.3f, %.3f, %.3f) [Blender]" % (B.name, k, v.x, v.y, v.z))
    review(ob, B.name, views_fn(mn, mx, B))
    export(ob, B.name)


def std_views(mn, mx, B):
    c = (mn + mx) / 2
    diag = (mx - mn).length
    dist = diag * 1.25
    close = Vector((c.x, c.y, c.z))
    return [("front3q", c, (0.7, -0.85, 0.5), dist), ("side", c, (1.0, -0.05, 0.12), dist), ("top", c, (0.0, -0.08, 1.0), dist * 1.05),
            ("close", close, (0.35, -0.9, 0.35), dist * 0.55)]


def shrine_views(mn, mx, B):
    c = Vector((0, -0.2, 0.8))
    lit = B.info["lit"]
    return [("front3q", c, (0.6, -0.9, 0.35), 3.0), ("side", c, (1.0, -0.1, 0.1), 3.0), ("top", Vector((0, -0.25, 0.4)), (0, -0.1, 1), 2.4),
            ("close", lit, (0.2, -1.0, 0.3), 0.6), ("closeL", Vector((-0.2, -0.3, 0.3)), (-0.3, -1.0, 0.35), 0.9)]


def shelf_views(mn, mx, B):
    c = Vector((0, -1.0, 0.4))
    return [("front3q", c, (0.6, -0.85, 0.5), 5.4), ("side", c, (1.0, -0.1, 0.2), 5.4), ("top", c, (0, -0.1, 1), 5.0),
            ("close", Vector((0, -2.0, 0.1)), (0.3, -0.9, 0.5), 2.4), ("front", c, (0, -1, 0.3), 5.4)]


run(barricade_a, std_views)
run(barricade_b, std_views)
run(barricade_c, std_views)
run(shrine, shrine_views)
run(shelf, shelf_views)
