"""Crypt mini-map vignettes: Barricade_A/B/C remodelled as improvised salvaged-furniture barricades.

Run headless:  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/Vignettes/barricade.py
Writes: Assets/DakaDakaCryptDemo/Models/Vignettes/Barricade_{A,B,C}.fbx, SourceArt/Original/Vignettes/Barricade_{A,B,C}.blend,
        Logs/acceptance/crypt-minimap/vignettes/Barricade_*-<view>.png (+ Barricade_row-*.png of A,B,C side by side)
Frame (Blender): origin on the floor at the segment centre, front (attackers) = -Y (Unity +Z), up = +Z, x -0.6..+0.6.
Colour: corner FLOAT_COLOR "Col", linearised palette, alpha = surface kind / 10. Never calls read_factory_settings.

A: heavy table tipped on its side as a shield, stakes driven through it, diagonal planks, sandbags.
B: stacked / broken crates, lying barrel, burlap sacks, cart wheel.
C: cheval-de-frise on trestles, broken door leaf with iron straps, upside-down chair, rope lashings.
"""
import math
import os
import random

import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
FBX_DIR = os.path.join(ROOT, "Assets", "DakaDakaCryptDemo", "Models", "Vignettes")
BLEND_DIR = os.path.join(ROOT, "SourceArt", "Original", "Vignettes")
REVIEW = os.path.join(ROOT, "Logs", "acceptance", "crypt-minimap", "vignettes")

STONE = [(104, 104, 96), (96, 96, 88), (88, 88, 80), (112, 112, 104)]
WOOD = [(96, 78, 60), (84, 70, 56), (110, 92, 70), (72, 60, 48)]
GREYED = (100, 96, 88)
BURNT = (46, 34, 26)
SPLINTER = (140, 118, 88)
IRON = [(72, 66, 58), (54, 50, 46)]
BURLAP = [(124, 108, 82), (112, 98, 76), (132, 116, 88)]
ROPE = (96, 72, 44)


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
    def __init__(self, name, seed, dx=0.0):
        self.name = name
        self.rng = random.Random(seed)
        self.bm = bmesh.new()
        self.col = self.bm.loops.layers.float_color.new("Col")
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.base = Matrix.Translation((dx, 0, 0))
        self.root = Matrix.Translation((dx, 0, 0))
        self.low = (9, '')
        self.parts = []

    def add(self, t, M=None, spec=None):
        rng = self.rng
        M = self.base @ (M if M is not None else Matrix.Identity(4))
        R3 = M.to_3x3()
        t.normal_update()
        vmap = {v: self.bm.verts.new(M @ v.co) for v in t.verts}
        if t.verts:
            ws = [M @ v.co for v in t.verts]
            self.parts.append((Vector((min(w.x for w in ws), min(w.y for w in ws), min(w.z for w in ws))),
                               Vector((max(w.x for w in ws), max(w.y for w in ws), max(w.z for w in ws)))))
        for f in t.faces:
            try:
                nf = self.bm.faces.new([vmap[v] for v in f.verts])
            except ValueError:
                continue
            n = f.normal.copy()
            c = f.calc_center_median()
            rgb, kind = spec(n, c) if callable(spec) else spec
            k = rng.uniform(0.93, 1.06)
            wn = R3 @ n
            wc = M @ c
            self.low = min(self.low, (wc.z, '%s at x=%.2f y=%.2f' % (rgb, wc.x, wc.y)))
            if wn.z < -0.5:
                k *= 0.62
            elif wc.z < 0.035 and abs(wn.z) < 0.6:
                k *= 0.75
            col = (min(1.0, lin(rgb[0] * k)), min(1.0, lin(rgb[1] * k)), min(1.0, lin(rgb[2] * k)), kind / 10.0)
            for loop, v in zip(nf.loops, f.verts):
                loop[self.col] = col
                loop[self.uv].uv = (0.0, 0.0)
        t.free()

    def tilted(self, pivot, rot_deg):
        """Context: everything added inside is rotated about `pivot` (Blender coords, segment frame)."""
        outer = self

        class _Ctx:
            def __enter__(s):
                s.saved = outer.base
                outer.base = outer.root @ T(pivot, rot_deg) @ T((-pivot[0], -pivot[1], -pivot[2]))
                return outer

            def __exit__(s, *a):
                outer.base = s.saved
        return _Ctx()

    def floating(self, tol=0.02):
        out = []
        for i, (lo, hi) in enumerate(self.parts):
            if lo.z <= tol:
                continue
            touched = False
            for j, (l2, h2) in enumerate(self.parts):
                if i == j:
                    continue
                if all(lo[k] - tol <= h2[k] and hi[k] + tol >= l2[k] for k in range(3)):
                    touched = True
                    break
            if not touched:
                out.append((i, lo, hi))
        return out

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
    return Matrix.Translation(Vector(p)) @ Euler([math.radians(a) for a in rot], 'XYZ').to_matrix().to_4x4()


def frame(p, axis, wdir):
    ax = Vector(axis).normalized()
    wd = Vector(wdir)
    wd = (wd - ax * wd.dot(ax)).normalized()
    td = ax.cross(wd)
    p = Vector(p)
    return Matrix(((ax.x, wd.x, td.x, p.x), (ax.y, wd.y, td.y, p.y), (ax.z, wd.z, td.z, p.z), (0, 0, 0, 1)))


# ---------------------------------------------------------------- shape makers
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


def poly_t(pts, thick, bevel=0.0):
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


def lathe_t(profile, sides=8, wob=0.0, rng=None, rot=0.0):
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
            i2 = (i + 1) % sides
            vs = [rings[j][i], rings[j][i2], rings[j + 1][i2], rings[j + 1][i]]
            out = [v for k, v in enumerate(vs) if v is not vs[k - 1]]
            if len(set(out)) < 3:
                continue
            try:
                t.faces.new(out)
            except ValueError:
                pass
    _recalc(t)
    return t


def bar_t(a, b, ra, rb, sides=5, cap_a=True):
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
    t = bmesh.new()
    bmesh.ops.create_uvsphere(t, u_segments=segs, v_segments=rings, radius=1.0)
    for v in t.verts:
        k = 1 + rng.uniform(-jit, jit)
        p = Vector((v.co.x * sx * k, v.co.y * sy * k, v.co.z * sz * k))
        p.z = max(p.z, -flat * sz)
        v.co = p
    _recalc(t)
    return t


def _facing(p, nrm):
    nrm = Vector(nrm).normalized()
    ref = Vector((0, 0, 1)) if abs(nrm.z) < 0.9 else Vector((1, 0, 0))
    u = ref.cross(nrm).normalized()
    v = nrm.cross(u)
    return Matrix(((u.x, v.x, nrm.x, p[0]), (u.y, v.y, nrm.y, p[1]), (u.z, v.z, nrm.z, p[2]), (0, 0, 0, 1)))


# ---------------------------------------------------------------- props
def wood(B, dark=1.0):
    r = B.rng.random()
    base = GREYED if r < 0.14 else B.rng.choice(WOOD)
    return (tuple(c * dark for c in base), 1)


def nail(B, p, nrm):
    t = bmesh.new()
    h = 0.008
    t.faces.new([t.verts.new((-h, -h, 0)), t.verts.new((h, -h, 0)), t.verts.new((h, h, 0)), t.verts.new((-h, h, 0))])
    t.normal_update()
    B.add(t, _facing(Vector(p) + Vector(nrm).normalized() * 0.001, nrm), (IRON[1], 2))


def plank(B, a, b, w, t, wdir, spec=None, jag0=0.0, jag1=0.0, burn0=0.0, burn1=0.0, bevel=0.0, nails=0, strap=False):
    """Board from a to b (width w along wdir, thickness t). jag: splintered end depth. burn: charred end length."""
    a, b = Vector(a), Vector(b)
    L = (b - a).length
    base = spec or wood(B)
    rgb0 = base[0]
    rng = B.rng

    def sp(n, c):
        if abs(n.x) > 0.3:
            return (SPLINTER, 1) if (jag0 or jag1) else (tuple(v * 0.78 for v in rgb0), 1)
        return base
    if jag0 or jag1:
        pts_r = [(L / 2, -w / 2), (L / 2, w / 2)]
        pts_l = [(-L / 2, w / 2), (-L / 2, -w / 2)]
        if jag1:
            pts_r = [(L / 2 - jag1 * rng.uniform(0.1, 0.5), -w / 2), (L / 2 - jag1 * rng.uniform(0.7, 1.0), -w * 0.18),
                     (L / 2 - jag1 * rng.uniform(0.15, 0.5), w * 0.1), (L / 2 - jag1 * rng.uniform(0.6, 1.0), w / 2)]
        if jag0:
            pts_l = [(-L / 2 + jag0 * rng.uniform(0.6, 1.0), w / 2), (-L / 2 + jag0 * rng.uniform(0.1, 0.5), w * 0.18),
                     (-L / 2 + jag0 * rng.uniform(0.7, 1.0), -w * 0.12), (-L / 2 + jag0 * rng.uniform(0.1, 0.5), -w / 2)]
        tm = poly_t(pts_r + pts_l, t, bevel)
    else:
        tm = box_t(L, w, t, bevel)
    mid = (a + b) / 2
    M = frame(mid, b - a, wdir)
    B.add(tm, M, sp)
    ax = (b - a).normalized()
    wd = (Vector(wdir) - ax * Vector(wdir).dot(ax)).normalized()
    td = ax.cross(wd)
    for e, bl in ((a, burn0), (b, burn1)):
        if bl > 0:
            d = 1 if e is b else -1
            c = e - ax * (d * bl / 2)
            B.add(box_t(bl, w + 0.006, t + 0.006, 0), frame(c, ax, wd), (BURNT, 1))
    for k in range(nails):
        s = (k + 0.5) / nails
        p = a + (b - a) * (0.1 + 0.8 * s) + td * (t / 2 + 0.003)
        nail(B, p, td)
    if strap:
        p = mid + td * (t / 2 + 0.004)
        B.add(box_t(0.05, w + 0.012, 0.008, 0.0), frame(p, ax, wd), (B.rng.choice(IRON), 2))
        for s in (-1, 1):
            nail(B, p + wd * (s * w * 0.3) + td * 0.005, td)
    return M


def stake(B, base, tip, r=0.03, burnt_tip=False):
    base, tip = Vector(base), Vector(tip)
    d = tip - base
    shaft_end = base + d * 0.7
    spec = wood(B)
    B.add(bar_t(base, shaft_end, r, r * 0.78, 5), None, spec)
    B.add(bar_t(shaft_end, tip, r * 0.78, 0.0, 5, cap_a=False), None, (BURNT, 1) if burnt_tip else (SPLINTER, 1))


def stone_rubble(B, p, size, flat=0.5):
    rng = B.rng
    sx, sy, sz = size * rng.uniform(0.8, 1.3), size * rng.uniform(0.8, 1.2), size * rng.uniform(0.5, 0.8)
    tm = blob_t(sx, sy, sz, rng, 5, 3, 0.2, flat)
    B.add(tm, T((p[0], p[1], sz * flat + 0.004), (rng.uniform(-4, 4), rng.uniform(-4, 4), rng.uniform(0, 360))),
          lambda n, c: (rng.choice(STONE), 0))


def sack(B, c, yaw, size=0.105, tilt=(0, 0), length=1.0, slump=1.0):
    """Burlap sack lying along x: lumpy lathe body, flat bottom, tied neck with rope and a frayed tuft."""
    rng = B.rng
    r = size
    L = 0.2 * length
    col = rng.choice(BURLAP)
    prof = [(0, -L), (0.82 * r, -L * 0.93), (1.0 * r, -L * 0.45), (1.0 * r, L * 0.2), (0.8 * r, L * 0.62), (0.28 * r, L * 0.93),
            (0.4 * r, L * 1.12), (0, L * 1.25)]
    tm = lathe_t(prof, 6, wob=0.08, rng=rng, rot=rng.uniform(0, 1))
    if slump == 1.0 and rng.random() < 0.45:
        slump = 0.62            # slumped, flatter sack
    for v in tm.verts:
        if slump < 1.0:
            v.co.y *= 1.15
        v.co.x *= 0.66 * slump
        v.co.x = min(v.co.x, 0.5 * r)
    M = T((c[0], c[1], c[2] + 0.5 * r + 0.002), (tilt[0], tilt[1], yaw)) @ T((0, 0, 0), (0, 90, 0))
    def sp(n, cc):
        dirt = 0.75 if cc.x > 0.12 * r else 1.0          # local +x is the bottom after rotation
        return (tuple(v * dirt for v in col), 0)
    B.add(tm, M, sp)
    B.add(lathe_t([(0.34 * r, L * 0.9), (0.34 * r, L * 1.0)], 6), M, (ROPE, 0))


def lash(B, c, axis, w, h, wide=0.04):
    """Rope sleeve around a bar of cross-section w x h at c running along `axis` (x or y or z unit)."""
    ax = Vector(axis).normalized()
    wd = Vector((0, 0, 1)) if abs(ax.z) < 0.9 else Vector((1, 0, 0))
    B.add(box_t(wide, w + 0.016, h + 0.016, 0), frame(c, ax, wd), (ROPE, 0))


def crate(B, c, s, yaw, tilt=(0, 0), zmin=0.0, damaged=()):
    """Slatted crate. Rotated about its centre, lowered/raised so its lowest corner is at zmin."""
    rng = B.rng
    R = Euler([math.radians(a) for a in (tilt[0], tilt[1], yaw)], 'XYZ').to_matrix()
    h = s / 2 + 0.02
    low = min((R @ Vector((sx * h, sy * h, sz * h))).z for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1))
    M0 = T((c[0], c[1], zmin - low + 0.002), (tilt[0], tilt[1], yaw))
    cen = M0.translation
    B.add(box_t(s * 0.96, s * 0.96, s, 0), M0, ((38, 30, 24), 1))
    rot3 = M0.to_3x3()
    for face in ((0, -1), (0, 1), (1, -1), (1, 1)):
        ax_i, sgn = face
        for k in range(3):
            if (ax_i, sgn, k) in damaged:
                continue
            z = (k - 1) * s * 0.32
            col = (tuple(v * rng.uniform(0.88, 1.06) for v in wood(B)[0]), 1)
            off = s / 2 + 0.008
            if ax_i == 0:        # front/back faces, slats along x, overhang the corners
                B.add(box_t(s + 0.026, 0.02, s * 0.27), M0 @ T((0, sgn * off, z)), col)
            else:
                B.add(box_t(0.02, s, s * 0.27), M0 @ T((sgn * off, 0, z)), col)
    for sy in (-1, 1):
        col = (tuple(v * rng.uniform(0.88, 1.06) for v in wood(B)[0]), 1)
        B.add(box_t(s + 0.026, s * 0.46, 0.02), M0 @ T((0, sy * s * 0.25, s / 2 + 0.008)), col)
    return M0


def barrel(B, c, yaw, length=0.62, radius=0.25, sides=8):
    rng = B.rng
    zs = [-length / 2, -length * 0.28, 0, length * 0.28, length / 2]
    f = lambda z: radius - 0.045 * (z / (length / 2)) ** 2
    prof = [(0, zs[0]), (f(zs[0]) * 0.93, zs[0]), (f(zs[1]), zs[1]), (f(zs[2]), zs[2]), (f(zs[3]), zs[3]),
            (f(zs[4]) * 0.93, zs[4]), (0, zs[4])]
    col = rng.choice(WOOD)

    def sp(n, cc):
        return ((62, 50, 40), 1) if abs(n.z) > 0.9 else (col, 1)
    tm = lathe_t(prof, sides, wob=0.012, rng=rng)
    M = T((c[0], c[1], radius + 0.004)) @ T((0, 0, 0), (0, 0, yaw)) @ T((0, 0, 0), (0, 90, 0))
    B.add(tm, M, sp)
    for z in (-length * 0.3, length * 0.3):
        r0 = f(z) - 0.004
        B.add(lathe_t([(r0 + 0.012, z - 0.03), (r0 + 0.012, z + 0.03)], sides), M, (rng.choice(IRON), 2))
    return M


def wheel(B, P, R, lean_deg, yaw=0.0, width=0.05):
    """Cart wheel: axis normal n = (0,-cos a, sin a) rotated by yaw about z; P is the centre."""
    a = math.radians(lean_deg)
    n = Vector((0, -math.cos(a), math.sin(a)))
    x = Vector((1, 0, 0))
    y = n.cross(x)
    M = Matrix(((x.x, y.x, n.x, P[0]), (x.y, y.y, n.y, P[1]), (x.z, y.z, n.z, P[2]), (0, 0, 0, 1)))
    M = T((0, 0, 0), (0, 0, yaw)) @ M if yaw else M
    rng = B.rng
    wd = (rng.choice(WOOD), 1)
    B.add(lathe_t([(R, -width / 2), (R, width / 2), (R - 0.035, width / 2), (R - 0.035, -width / 2), (R, -width / 2)], 10), M, (IRON[0], 2))
    B.add(lathe_t([(R - 0.034, -width * 0.4), (R - 0.034, width * 0.4), (R - 0.075, width * 0.4), (R - 0.075, -width * 0.4),
                   (R - 0.034, -width * 0.4)], 10), M, wd)
    for k in range(4):
        if k == 2:
            continue                  # one broken spoke pair is just shorter
        B.add(box_t(2 * R - 0.12, 0.034, 0.03), M @ T((0, 0, 0), (0, 0, k * 45 + 3)), (rng.choice(WOOD), 1))
    B.add(box_t(0.034, R - 0.16, 0.03), M @ T((0, (R - 0.16) / 2, 0)), wd)
    B.add(lathe_t([(0.06, -0.05), (0.06, 0.05)], 6), M, (IRON[1], 2))
    B.add(lathe_t([(0.07, -0.02), (0.07, 0.02)], 6), M @ T((0, 0, 0.05)), (IRON[0], 2))
    return M


def chair(B, M0):
    """Four-legged chair in local frame (legs up from z=0 to 0.4, seat, back posts). M0 places it."""
    rng = B.rng
    seat = (wood(B)[0], 1)
    B.add(box_t(0.36, 0.36, 0.035, 0.003), M0 @ T((0, 0, 0.36)), seat)
    for sx in (-1, 1):
        for sy in (-1, 1):
            h = 0.36 if sy == -1 else 0.35
            B.add(bar_t((sx * 0.155, sy * 0.155, 0), (sx * 0.155, sy * 0.155, h), 0.022, 0.019, 4), M0, (wood(B)[0], 1))
    for sx in (-1, 1):
        top = 0.80 if sx == -1 else 0.60       # one back post snapped
        B.add(bar_t((sx * 0.155, 0.165, 0.36), (sx * 0.155, 0.17, top), 0.022, 0.018, 4), M0, (wood(B)[0], 1))
    B.add(box_t(0.33, 0.02, 0.07), M0 @ T((0, 0.17, 0.7), (0, 0, 0)), seat)


def stone_foot(B, n, xr, yr):
    rng = B.rng
    for _ in range(n):
        stone_rubble(B, (rng.uniform(*xr), rng.uniform(*yr)), rng.uniform(0.04, 0.085))


# ---------------------------------------------------------------- A: table shield
def barricade_a(dx=0.0):
    B = Builder("Barricade_A", 101, dx)
    rng = B.rng
    th = -6.0
    pivot = (0, -0.10, 0)
    with B.tilted(pivot, (th, 0, 0)):
        # table top (rows of boards lying along x, face to the attackers)
        dk = lambda f: (tuple(v * f for v in WOOD[0]), 1)
        plank(B, (-0.55, -0.10, 0.108), (0.55, -0.10, 0.108), 0.21, 0.05, (0, 0, 1), spec=dk(0.85), burn0=0.12, bevel=0.004, nails=4)
        plank(B, (-0.55, -0.10, 0.33), (-0.38, -0.10, 0.33), 0.22, 0.05, (0, 0, 1), spec=(GREYED, 1), jag1=0.07, nails=1)
        plank(B, (-0.42, -0.10, 0.252), (0.02, -0.10, 0.252), 0.068, 0.05, (0, 0, 1), jag0=0.03, jag1=0.05)
        plank(B, (0.02, -0.10, 0.33), (0.55, -0.10, 0.33), 0.22, 0.05, (0, 0, 1), spec=dk(1.1), jag0=0.05, nails=2)
        plank(B, (-0.55, -0.10, 0.538), (0.52, -0.10, 0.538), 0.19, 0.05, (0, 0, 1), spec=dk(0.95), jag1=0.05, bevel=0.004, nails=4)
        plank(B, (-0.55, -0.10, 0.743), (0.40, -0.10, 0.743), 0.21, 0.05, (0, 0, 1), spec=(GREYED, 1), jag1=0.07, nails=3)
        # breadboard end caps frame the top (left whole, right snapped off)
        plank(B, (-0.575, -0.10, 0.0), (-0.575, -0.10, 0.88), 0.09, 0.075, (1, 0, 0), spec=dk(0.7), jag1=0.0, bevel=0.005, nails=3)
        plank(B, (0.575, -0.10, 0.0), (0.575, -0.10, 0.60), 0.09, 0.075, (1, 0, 0), spec=dk(0.7), jag1=0.09, bevel=0.005, nails=2)
        # legs sticking back (rest on the floor at their ends)
        for lx in (-0.47, 0.47):
            plank(B, (lx, -0.075, 0.118), (lx, 0.43, 0.118), 0.07, 0.07, (1, 0, 0), bevel=0.004)
            if lx < 0:      # the right upper leg is snapped off (its stub would hang free)
                plank(B, (lx, -0.075, 0.76), (lx, 0.42, 0.76), 0.07, 0.07, (1, 0, 0), bevel=0.004)
        plank(B, (-0.47, 0.40, 0.118), (-0.47, 0.40, 0.76), 0.05, 0.04, (1, 0, 0), nails=2)
        plank(B, (-0.47, 0.40, 0.118), (0.47, 0.40, 0.118), 0.05, 0.04, (0, 0, 1))
        plank(B, (-0.5, -0.06, 0.37), (0.5, -0.06, 0.37), 0.2, 0.03, (0, 0, 1), spec=(tuple(v * 0.6 for v in WOOD[0]), 1))
        plank(B, (-0.5, -0.06, 0.18), (0.5, -0.06, 0.18), 0.12, 0.03, (0, 0, 1))
        # diagonal planks nailed across the front, crossing the top edge
        plank(B, (-0.50, -0.172, 0.28), (0.20, -0.172, 1.30), 0.15, 0.032, (0, 0, 1), jag1=0.12, burn0=0.1, nails=4, strap=True)
        plank(B, (0.10, -0.205, 0.95), (0.57, -0.205, 0.26), 0.12, 0.03, (0, 0, 1), jag0=0.08, nails=3)
    # stakes: butts on the floor behind, through the split in the table top, tips out to the attackers
    for x, sx in ((-0.30, -0.06), (-0.10, 0.07)):
        stake(B, (x, 0.40, 0.034), (x + sx * 1.0, -0.70, 0.80), 0.032)
    stake(B, (0.585, 0.38, 0.034), (0.62, -0.70, 0.72), 0.03, burnt_tip=True)
    # sandbag pile at the foot
    for x, y, yaw, z in ((-0.42, -0.31, 6, 0.0), (-0.04, -0.33, -8, 0.0), (0.33, -0.30, 5, 0.0), (0.48, -0.40, 70, 0.0),
                         (-0.24, -0.27, -10, 0.125), (0.14, -0.26, 8, 0.125), (-0.04, -0.24, -4, 0.245)):
        sack(B, (x, y, z), yaw, 0.105, (rng.uniform(-3, 3), rng.uniform(-3, 3)), rng.uniform(0.9, 1.1))
    # debris behind
    plank(B, (0.15, 0.45, 0.02), (0.05, 0.0, 0.84), 0.15, 0.03, (1, 0, 0), jag1=0.06, nails=2)
    plank(B, (0.36, 0.44, 0.02), (0.33, 0.02, 0.5), 0.12, 0.03, (1, 0, 0), jag1=0.05)
    plank(B, (-0.55, 0.40, 0.02), (-0.50, 0.04, 0.70), 0.11, 0.03, (1, 0, 0), jag1=0.0, burn1=0.12)
    plank(B, (-0.25, 0.30, 0.03), (-0.05, 0.45, 0.03), 0.09, 0.05, (0, 1, 0), jag1=0.04)
    stone_foot(B, 5, (-0.5, 0.5), (-0.55, -0.4))
    stone_foot(B, 3, (-0.5, 0.5), (0.1, 0.45))
    return B


# ---------------------------------------------------------------- B: crates, barrel, sacks, wheel
def barricade_b(dx=0.0):
    B = Builder("Barricade_B", 202, dx)
    rng = B.rng
    crate(B, (-0.31, 0.15, 0), 0.55, 5)
    crate(B, (0.31, 0.15, 0), 0.52, -6, damaged={(0, -1, 1), (0, -1, 2), (1, 1, 0), (1, 1, 2)})
    c3 = crate(B, (-0.27, 0.15, 0), 0.46, 14, tilt=(4, 13), zmin=0.572, damaged={(0, -1, 0), (1, -1, 1)})
    # split boards of the broken crate: hanging / fallen
    plank(B, (0.10, -0.125, 0.12), (0.42, -0.125, 0.36), 0.14, 0.022, (0, 0, 1), jag0=0.06, jag1=0.07, nails=1)
    plank(B, (0.56, -0.12, 0.42), (0.58, -0.12, 0.14), 0.1, 0.02, (1, 0, 0), jag1=0.08)
    # small crate on the broken one: the wheel leans on it
    crate(B, (0.27, 0.05, 0), 0.42, -8, zmin=0.545, damaged={(1, -1, 0)})
    # barrel lying wedged at the base
    bar = barrel(B, (0.34, -0.32, 0), 12, 0.52, 0.24)
    stone_rubble(B, (0.04, -0.34), 0.075)
    stone_rubble(B, (0.60, -0.36), 0.065)
    # cart wheel leaning on the crate and resting on the barrel
    R, a = 0.36, 17.0
    Pz = 0.50 + R * math.cos(math.radians(a))
    wheel(B, (0.24, -0.32 + R * math.sin(math.radians(a)), Pz), R, a)
    # burlap sacks along the front
    for x, y, yaw, z in ((-0.42, -0.30, 6, 0.0), (-0.08, -0.31, -8, 0.0), (-0.36, -0.22, 10, 0.125), (-0.13, -0.22, -6, 0.125),
                         (-0.27, -0.27, 2, 0.245), (-0.50, -0.43, 70, 0.0)):
        sack(B, (x, y, z), yaw, 0.105, (rng.uniform(-3, 3), rng.uniform(-3, 3)), rng.uniform(0.9, 1.1))
    # planks on and behind the crates, jagged skyline
    plank(B, (0.10, 0.10, 0.50), (0.56, 0.10, 0.98), 0.14, 0.03, (0, 0, 1), jag1=0.10, nails=2)
    plank(B, (0.30, 0.38, 0.0), (0.34, 0.30, 0.9), 0.12, 0.03, (1, 0, 0), jag1=0.07, burn1=0.1)
    plank(B, (-0.55, 0.45, 0.02), (-0.50, 0.38, 0.75), 0.12, 0.03, (1, 0, 0), jag1=0.0, nails=2)
    plank(B, (-0.05, 0.3, 0.52), (0.18, 0.2, 0.56), 0.1, 0.04, (0, 0, 1), jag1=0.05)
    # stake wedged in the broken crate pointing out
    stake(B, (0.50, 0.10, 0.28), (0.52, -0.72, 0.80), 0.03)
    stone_foot(B, 3, (-0.5, 0.5), (0.33, 0.43))
    stone_foot(B, 2, (-0.55, 0.0), (-0.52, -0.45))
    return B


# ---------------------------------------------------------------- C: cheval-de-frise
def barricade_c(dx=0.0):
    B = Builder("Barricade_C", 303, dx)
    rng = B.rng
    BZ = 0.545
    # trestles (A-frames), beam on top
    for tx in (-0.5, 0.5):
        plank(B, (tx, -0.30, 0.014), (tx, -0.02, 0.50), 0.09, 0.06, (1, 0, 0), bevel=0.004)
        plank(B, (tx, 0.30, 0.014), (tx, 0.02, 0.50), 0.09, 0.06, (1, 0, 0), bevel=0.004)
        plank(B, (tx, -0.17, 0.2), (tx, 0.17, 0.2), 0.07, 0.04, (1, 0, 0), nails=1)
        B.add(box_t(0.09, 0.14, 0.04), T((tx, 0.0, 0.485)), (rng.choice(WOOD), 1))
    plank(B, (-0.6, -0.02, BZ), (0.6, -0.02, BZ), 0.13, 0.13, (0, 0, 1), bevel=0.012, burn1=0.14)
    # stake pairs crossing through the beam in an X
    for xc in (-0.33, 0.0, 0.33):
        P = Vector((xc, -0.02, BZ))
        for sx in (-1, 1):
            tip = P + Vector((sx * 0.19, -0.70, 0.45))
            tail = P - Vector((sx * 0.05, -0.12, 0.08))
            stake(B, tail, tip, 0.03, burnt_tip=(xc == 0.0 and sx == 1))
        lash(B, (xc, -0.02, BZ), (1, 0, 0), 0.13, 0.13, 0.05)
        for s in (-1, 1):
            B.add(box_t(0.17, 0.012, 0.014), T((xc, -0.02 - 0.072, BZ), (0, s * 38, 0)), (ROPE, 0))
    for tx in (-0.5, 0.5):
        lash(B, (tx, -0.02, BZ), (1, 0, 0), 0.13, 0.13, 0.04)
    # broken door leaf leaning behind the beam (top tilted back), props behind
    tilt = math.radians(10)
    heights = ((0.99, 0.0), (1.05, 0.08), (0.78, 0.09), (1.08, 0.06), (0.9, 0.07))
    widths = (0.21, 0.23, 0.2, 0.24, 0.27)
    x = -0.575
    D = Matrix.Translation((0, 0.08, 0)) @ T((0, 0, 0), (-10, 0, 0))   # lean back about the foot
    B_saved = B.base
    B.base = B.root @ D
    for w, (h, jg) in zip(widths, heights):
        plank(B, (x + w / 2, 0, 0.0), (x + w / 2, 0, h), w - 0.012, 0.035, (1, 0, 0), jag1=jg, nails=0)
        x += w
    for z in (0.28, 0.72):
        plank(B, (-0.57, -0.0325, z), (0.55, -0.0325, z), 0.1, 0.028, (0, 0, 1), jag1=0.0 if z < 0.5 else 0.0, nails=5, strap=False)
        B.add(box_t(0.62, 0.008, 0.045), T((-0.05 if z < 0.5 else 0.1, -0.0505, z)), (IRON[0], 2))
        for k in range(5):
            nail(B, Vector((-0.3 + 0.14 * k if z < 0.5 else -0.17 + 0.14 * k, -0.0555, z)), (0, -1, 0))
    B.base = B_saved
    # props behind the door and the chair jammed on its top
    plank(B, (-0.3, 0.45, 0.0), (-0.3, 0.30, 1.0), 0.11, 0.04, (1, 0, 0), jag1=0.05, nails=2)
    plank(B, (0.28, 0.45, 0.0), (0.25, 0.30, 1.04), 0.11, 0.04, (1, 0, 0), burn1=0.08, nails=2)
    M0 = T((0.19, 0.29, 1.06 + 0.36 + 0.0175), (0, 180, 8))   # upside down: legs up, seat resting on the door top
    chair(B, M0)
    # planks leaning on the beam front, broken planks and rubble at the foot
    plank(B, (-0.24, -0.50, 0.03), (-0.17, -0.10, 0.47), 0.13, 0.03, (1, 0, 0), jag1=0.07, nails=2)
    plank(B, (0.14, -0.52, 0.03), (0.05, -0.10, 0.45), 0.15, 0.03, (1, 0, 0), burn0=0.1, jag1=0.05)
    plank(B, (0.40, -0.44, 0.03), (0.36, -0.10, 0.40), 0.11, 0.03, (1, 0, 0), jag1=0.06, nails=1)
    plank(B, (-0.55, -0.30, 0.02), (-0.15, -0.46, 0.02), 0.16, 0.03, (0, 1, 0), jag1=0.08, nails=2)
    plank(B, (0.1, -0.34, 0.02), (0.5, -0.30, 0.1), 0.14, 0.03, (0, 1, 0), jag0=0.08, burn1=0.1)
    plank(B, (0.4, -0.44, 0.02), (0.2, -0.50, 0.02), 0.1, 0.03, (0, 1, 0), jag1=0.06)
    stone_foot(B, 6, (-0.55, 0.55), (-0.5, -0.1))
    stone_foot(B, 2, (-0.5, 0.5), (0.3, 0.42))
    return B


# ---------------------------------------------------------------- review + export
def setup_review(objs, name, floor=6.0, wall_y=3.0):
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
    for ob in objs:
        ob.data.materials.clear()
        ob.data.materials.append(mat)
    extras = []
    gm = bpy.data.materials.new("floor")
    gm.use_nodes = True
    next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs[0].default_value = (0.08, 0.075, 0.07, 1)
    bpy.ops.mesh.primitive_plane_add(size=floor, location=(0, -1.5, -0.002))
    pl = bpy.context.active_object
    pl.data.materials.append(gm)
    extras.append(pl)
    bpy.ops.mesh.primitive_plane_add(size=floor, location=(0, wall_y, 1.5), rotation=(math.radians(90), 0, 0))
    pl = bpy.context.active_object
    pl.data.materials.append(gm)
    extras.append(pl)
    for nm, rot, en in (("Key", (math.radians(55), 0, math.radians(-35)), 4.0), ("Fill", (math.radians(70), 0, math.radians(140)), 2.4)):
        light = bpy.data.objects.new(nm, bpy.data.lights.new(nm, 'SUN'))
        light.data.energy = en
        light.rotation_euler = rot
        scene.collection.objects.link(light)
        extras.append(light)
    world = bpy.data.worlds.new("w") if not bpy.data.worlds else bpy.data.worlds[0]
    world.color = (0.32, 0.32, 0.35)
    scene.world = world
    scene.view_settings.view_transform = 'Standard'
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    os.makedirs(REVIEW, exist_ok=True)
    return scene, cam, extras


def shoot(scene, cam, name, vname, target, direction, dist, lens=50, res=(900, 900), pos=None):
    cam.data.lens = lens
    scene.render.resolution_x, scene.render.resolution_y = res
    if pos is not None:
        cam.location = Vector(pos)
        d = (cam.location - Vector(target)).normalized()
    else:
        d = Vector(direction).normalized()
        cam.location = Vector(target) + d * dist
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(REVIEW, "%s-%s.png" % (name, vname))
    bpy.ops.render.render(write_still=True)


def teardown(extras, cam, objs):
    for o in extras + [cam]:
        bpy.data.objects.remove(o, do_unlink=True)
    for ob in objs:
        ob.data.materials.clear()


def review(ob, name):
    scene, cam, extras = setup_review([ob], name)
    c = Vector((0, -0.05, 0.62))
    for vname, direction, dist, tgt, lens in (("front3q", (0.7, -0.85, 0.5), 3.4, c, 50), ("side", (1.0, -0.05, 0.12), 3.4, c, 50), ("front", (0.0, -1.0, 0.12), 3.4, c, 50),
                                              ("top", (0.0, -0.08, 1.0), 3.2, Vector((0, -0.05, 0.3)), 50),
                                              ("close", (0.35, -0.9, 0.35), 1.9, Vector((0, -0.1, 0.65)), 50)):
        shoot(scene, cam, name, vname, tgt, direction, dist, lens)
    teardown(extras, cam, [ob])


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


def run(builder):
    clear()
    B = builder()
    ob = B.finish()
    me = ob.data
    me.calc_loop_triangles()
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    mn = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
    mx = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
    print("VIGNETTE %s tris=%d bbox min=(%.3f, %.3f, %.3f) max=(%.3f, %.3f, %.3f) [Blender]" % (B.name, len(me.loop_triangles), *mn, *mx))
    print("VIGNETTE %s lowest face centre z=%.3f %s" % (B.name, *B.low))
    fl = B.floating()
    print("VIGNETTE %s floating parts: %d" % (B.name, len(fl)))
    for i, lo, hi in fl:
        print("VIGNETTE %s FLOATING part #%d bbox (%.3f,%.3f,%.3f)-(%.3f,%.3f,%.3f)" % (B.name, i, *lo, *hi))
    review(ob, B.name)
    export(ob, B.name)


def row_review():
    clear()
    objs = [b().finish() for b in (lambda: barricade_a(-1.2), lambda: barricade_b(0.0), lambda: barricade_c(1.2))]
    scene, cam, extras = setup_review(objs, "row", floor=12.0, wall_y=2.5)
    t = (0, 0, 0.65)
    shoot(scene, cam, "Barricade_row", "4m", t, None, 0, 35, (1600, 800), pos=(0, -4.0, 1.6))
    shoot(scene, cam, "Barricade_row", "1.6m", (0, 0, 0.6), None, 0, 35, (1600, 800), pos=(0, -1.6, 1.6))
    shoot(scene, cam, "Barricade_row", "3q", (0, 0, 0.55), None, 0, 35, (1600, 800), pos=(3.4, -3.8, 1.9))
    teardown(extras, cam, objs)


run(barricade_a)
run(barricade_b)
run(barricade_c)
row_review()
