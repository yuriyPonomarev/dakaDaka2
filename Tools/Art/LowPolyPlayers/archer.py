"""Archer garments over the low-poly body (split from outfits.py, 6 Dec 2026, so each class has one owner).

Shared helpers, colours and the build driver stay in outfits.py.

Detail pass (6 Dec 2026, owner: "more detailed models, 20k polygons each"): construction detail in real sizes.
Three ways a detail is put on, all keeping the skinning of what it lies on:
  layer()  - a patch of the body's own faces lifted over the garment already there (same topology and weights as
             that garment: knee patches, cuffs, collar, shooting tab);
  ribbon() - a narrow raised band laid along a path on the dressed surface, each vertex taking the weights of the
             point under it (seams, laces, straps, hems);
  rigid pieces (lofts and boxes) on one bone or on the weights of the spot they sit on (buckles, pouches, knife,
             quiver and arrows).

The hood (6 Dec 2026, owner: "take the hood we had from Meshy, only style it to the Archer") is not built from
the body: hood() reads the supplied model from SourceArt/References/EmberKeeper, fits it to the head and shoulders,
collapses it to the budget and gives it the Archer's flat vertex colours. It needs bpy for the FBX import.
"""
import math
import random
from pathlib import Path

import bpy

from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

import pose as posemod
import rig as rigmod
import hands
import outfits
from body import CI, AI, LI, NC, cdir, CORE, LEG
from lpmesh import Mesh, Stack, shell, loft, box, jitter, dominant, mean_weights, fit_clear, picked_verts, mirrored, averaged, METAL, CLOTH, SKIN
from outfits import (STEEL, MAIL, LEATHER, LINEN, BLACK, BRASS, OXBLOOD, WOOL, QUILT, WOOD, FEATHER, SLIT, SIDES, mul, core, limb,
                     fingers, foot, either, mcols, underarm, kneeback, leg_gap, Kit, glove_shells, boot_shell, belt_parts)

SEAM = mul(LEATHER, 0.5)
CORD = (0.275, 0.245, 0.195)        # waxed linen cord
SHIRT = (0.27, 0.245, 0.20)       # the undershirt seen through the lacing
SOLE_C = (0.075, 0.06, 0.048)
IRON = (0.20, 0.205, 0.21)
Z = Vector((0, 0, 1))


# ---------------------------------------------------------------------------------------------------- helpers

def vmean(ps):
    ps = list(ps)
    return sum(ps, Vector((0, 0, 0))) / len(ps)


def lerp_table(table, z):
    """table = [(z, value)] sorted either way; linear in between, clamped at the ends."""
    t = sorted(table, key=lambda r: r[0])
    if z <= t[0][0]:
        return t[0][1]
    for (z0, a), (z1, b) in zip(t, t[1:]):
        if z <= z1:
            k = (z - z0) / (z1 - z0)
            return a + (b - a) * k
    return t[-1][1]


class Geo:
    """Axes of the body the details are placed around."""

    def __init__(self, K):
        body, B = K.body, K.B
        self.K = K
        self.cy = [(z, (body.verts[B.core[(i, 0)]].y + body.verts[B.core[(i, 6)]].y) / 2) for i, (n, z) in enumerate(CORE)]
        self.leg = {s: [(LEG[i][1], vmean(body.verts[v] for v in row)) for i, row in enumerate(B.leg[s])] for s in SIDES}
        self.arm = {s: [vmean(body.verts[v] for v in row) for row in B.arm[s]] for s in SIDES}
        self.cen = [vmean(body.verts[i] for i in f) for f in body.faces]
        self.fn = []
        for f in body.faces:
            ps = [body.verts[i] for i in f]
            n = Vector((0, 0, 0))
            for k in range(1, len(ps) - 1):
                n += (ps[k] - ps[0]).cross(ps[k + 1] - ps[0])
            self.fn.append(n.normalized() if n.length > 1e-12 else Z.copy())

    def trunk_y(self, z):
        return lerp_table(self.cy, z)

    def trunk(self, z, deg):
        """Centre and outward direction on the trunk at height z, deg degrees round from the front (+ = left)."""
        th = math.radians(deg)
        return Vector((0, self.trunk_y(z), z)), Vector((-math.sin(th), math.cos(th), 0))

    def theta(self, p):
        return math.degrees(math.atan2(-p.x, p.y - self.trunk_y(p.z)))

    def front(self, x, z):
        return Vector((x, self.trunk_y(z), z)), Vector((0, 1, 0))

    def legc(self, sfx, z):
        return lerp_table(self.leg[sfx], z)

    def legdir(self, sfx, z, deg):
        """Round the leg: 0 = front, 90 = the outer side, 180 = back."""
        th = math.radians(deg)
        sx = -1 if sfx == ".L" else 1
        c = self.legc(sfx, z).copy()
        c.z = z
        return c, Vector((sx * math.sin(th), math.cos(th), 0))


class Lay:
    """The outer surface of what is built so far: where a ray lands on it and the skin weights there."""

    def __init__(self, meshes):
        self.verts, self.wts, self.tris = [], [], []
        for x in meshes:
            base = len(self.verts)
            self.verts += x.verts
            self.wts += x.wts
            self.tris += [(a + base, b + base, c + base) for a, b, c, _ in x.triangles()]
        self.tree = BVHTree.FromPolygons(self.verts, self.tris)

    def weights(self, idx, loc):
        ia, ib, ic = self.tris[idx]
        a, b, c = self.verts[ia], self.verts[ib], self.verts[ic]
        v0, v1, v2 = b - a, c - a, loc - a
        d00, d01, d11, d20, d21 = v0.dot(v0), v0.dot(v1), v1.dot(v1), v2.dot(v0), v2.dot(v1)
        den = d00 * d11 - d01 * d01
        if abs(den) < 1e-18:
            bary = (1.0, 0.0, 0.0)
        else:
            vv = (d11 * d20 - d01 * d21) / den
            ww = (d00 * d21 - d01 * d20) / den
            bary = (max(0.0, 1 - vv - ww), max(0.0, vv), max(0.0, ww))
        return rigmod.blend_weights([(self.wts[i], k) for i, k in zip((ia, ib, ic), bary) if k > 1e-6])

    def at(self, c, d, lift=0.0, far=0.2):
        """The surface point seen from outside along -d towards c, lifted `lift` clear of the face it lies on."""
        d = Vector(d).normalized()
        loc, nor, idx, dist = self.tree.ray_cast(Vector(c) + d * far, -d, far + 0.03)
        if loc is None:
            loc, nor, idx, dist = self.tree.find_nearest(Vector(c) + d * (far * 0.5))
            return loc + d * lift, self.weights(idx, loc)
        return loc + d * (lift / max(0.6, abs(nor.dot(d)))), self.weights(idx, loc)

    def near(self, p):
        loc, nor, idx, dist = self.tree.find_nearest(Vector(p))
        return loc, nor, self.weights(idx, loc), dist


def layer(K, G, name, sel, gap, col, kind=CLOTH, amount=0.10, put=False, lip=True, lipdepth=None, shift=None, floor=None, settle=None):
    """A patch of the body's faces lifted over what the stack holds there (lpmesh.shell with a per-face choice).

    sel(tag, centroid, face index); gap(body vertex) is the clearance over the stack; floor(vertex) an absolute
    minimum offset; shift {vertex: Vector} moves a body vertex first (dag points) and settle (a Lay of what lies
    under the patch) puts the moved vertex back at its height over that surface. The patch moves with the layer
    under it. Open borders fold in to lipdepth(vertex) (default 0.6 mm over the layer below)."""
    body = K.body
    m = Mesh(name)
    m.offs, m.wsrc, m.main, m.under = {}, {}, {}, {}
    remap = {}
    shift = shift or {}

    def vert(vi, d):
        key = (vi, round(d, 5))
        if key not in remap:
            p = body.verts[vi] + K.N[vi] * d
            if vi in shift:
                p = p + shift[vi]
                if settle is not None:
                    loc, nor, w, dist = settle.near(p)
                    p = loc + nor * max(0.0012, d - m.under[vi])
            remap[key] = m.v(p, m.wsrc[vi], body.vtag[vi])
        return remap[key]

    m.vert = vert
    for fi, f in enumerate(body.faces):
        t = body.tags[fi]
        if not t or not sel(t, G.cen[fi], fi):
            continue
        for vi in f:
            if vi not in m.offs:
                m.under[vi] = K.stack.height(vi)
                d = m.under[vi] + gap(vi)
                if floor is not None:
                    d = max(d, floor(vi))
                m.offs[vi] = d
                m.wsrc[vi] = K.stack.weights(vi)
        c = col(t, G.cen[fi]) if callable(col) else col
        m.f([vert(vi, m.offs[vi]) for vi in f], jitter(c, K.rng, amount), kind, t)
    m.main = {vi: remap[(vi, round(d, 5))] for vi, d in m.offs.items()}
    if lip:
        lips(K, m, lipdepth)
    if put:
        K.stack.put(m)
    return m


def lips(K, m, depth=None, skip=None, col=None):
    back = {i: vi for vi, i in m.main.items()}
    col = col or (m.cols[0] if m.cols else LEATHER)
    for a, b in m.boundary_edges():
        if a not in back or b not in back:
            continue
        va, vb = back[a], back[b]
        if skip is not None and (va in skip and vb in skip):
            continue
        da, db = ((depth(va), depth(vb)) if depth else (m.under[va] + 0.0006, m.under[vb] + 0.0006))
        la, lb = m.vert(va, min(m.offs[va], da)), m.vert(vb, min(m.offs[vb], db))
        m.f((b, a, la, lb), jitter(mul(col, 0.85), K.rng, 0.05), m.kinds[0], ("lip",))


def ribbon(m, lay, path, profile, col, rng, kind=CLOTH, tag=("trim",), closed=False, far=0.2, amount=0.08):
    """A raised band along path = [(centre, outward direction)]; profile = [(across, lift)] from one edge to the
    other; col one colour or one per profile span. Every vertex lies on the surface under it and takes its weights."""
    n = len(path)
    P = [lay.at(c, d, 0.0, far) for c, d in path]
    rings = []
    for i, (c, d) in enumerate(path):
        d = Vector(d).normalized()
        a = P[(i - 1) % n if closed else max(i - 1, 0)][0]
        b = P[(i + 1) % n if closed else min(i + 1, n - 1)][0]
        s = (b - a).cross(d)
        s.normalize()
        ring = []
        for x, h in profile:
            pos, w = lay.at(Vector(c) + s * x, d, h, far)
            exp = P[i][0] + s * x
            if (pos - exp).length > 0.012 + h * 1.7:        # the ray fell off the edge of what the band lies on
                pos, w = exp + d * h, P[i][1]
            ring.append(m.v(pos, w, tag))
        rings.append(ring)
    for i in range(n if closed else n - 1):
        a, b = rings[i], rings[(i + 1) % n]
        inside = P[i][0] - Vector(path[i][1]).normalized() * 0.04
        for j in range(len(profile) - 1):
            cj = col[j] if isinstance(col, list) else col
            m.f((a[j], a[j + 1], b[j + 1], b[j]), jitter(cj, rng, amount), kind, tag, inside=inside)
    return rings


RIDGE = [(-0.0032, 0.0003), (0.0, 0.0015), (0.0032, 0.0003)]            # a welted seam, 6.4 mm wide, lower than a hem's fold
LACE = [(-0.0014, 0.0014), (0.0, 0.0034), (0.0014, 0.0014)]             # a cord over the placket


def strap_profile(half, thick, low=0.0005):
    return [(-half - 0.0009, low), (-half, thick), (half, thick), (half + 0.0009, low)]


def tube(m, pts, radii, sides, col, weights, rng, tag, kind=CLOTH, hint=(1, 0, 0), cap_start=True, cap_end=True, flat=1.0, amount=0.08):
    """A tube along pts with one radius and one weight set per point; flat scales the section along the second axis."""
    n = len(pts)
    rings = []
    u = None
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        h = Vector(hint) if u is None else u
        u = h - t * h.dot(t)
        u = u.normalized() if u.length > 1e-6 else t.orthogonal().normalized()
        v = t.cross(u)
        rings.append([p + (u * math.cos(2 * math.pi * k / sides) + v * (math.sin(2 * math.pi * k / sides) * flat)) * radii[i] for k in range(sides)])
    return loft(m, rings, col, kind, weights, rng, cap_start=cap_start, cap_end=cap_end, tag=tag, amount=amount)


def buckle(m, c, x, y, z, hx, hy, bar, hz, col, w, rng, tag=("buckle",)):
    """A rectangular frame (2hx by 2hy, bars 2*bar wide, 2hz deep) in the x-y plane with a tongue along x."""
    x, y, z = Vector(x).normalized(), Vector(y).normalized(), Vector(z).normalized()
    for s in (-1, 1):
        box(m, c + y * (s * (hy - bar)), (x, y, z), (hx, bar, hz), col, METAL, w, rng, tag=tag)
        box(m, c + x * (s * (hx - bar)), (x, y, z), (bar, hy - 2 * bar, hz), col, METAL, w, rng, tag=tag)
    box(m, c + z * (hz * 0.5) + x * (bar * 0.5), (x, y, z), (hx - bar * 0.5, bar * 0.6, hz * 0.7), mul(col, 1.15), METAL, w, rng, tag=tag)


# ---------------------------------------------------------------------------------------------------- Archer

def archer(R, B):
    K = Kit(R, B, "Archer")
    body = K.body
    G = Geo(K)
    rng = K.rng

    # ------------------------------------------------------------------ legs
    trousers = K.shell("TrouserWool", either(core("split", "belthi"), limb("leg", range(0, LI["shinlo"]))), lambda vi: leg_gap(K, vi), WOOL, CLOTH, amount=0.09)

    def leg_front(t, cen, spread):
        c, d = G.legdir(t[1], cen.z, 0)
        r = cen - c
        r.z = 0
        return r.length > 1e-6 and r.normalized().dot(d) > math.cos(math.radians(spread))

    knee = layer(K, G, "kneepatch", lambda t, cen, fi: t[0] == "leg" and t[2] in (LI["kneehi"], LI["knee"]) and leg_front(t, cen, 50),
                 lambda vi: 0.0024, mul(LEATHER, 0.72), amount=0.10)
    garter = layer(K, G, "garter", lambda t, cen, fi: t[0] == "leg" and t[2] == LI["kneelo"] and cen.z > 0.435,
                   lambda vi: 0.0022, mul(LEATHER, 0.55), amount=0.08)
    legtrim = Mesh("legtrim")
    lay_legs = Lay([body, trousers, knee, garter])
    for sfx in SIDES:
        # a row of stitches round the knee patch and the garter's buckle on the outer side of the leg
        for z in (0.549, 0.481):
            ribbon(legtrim, lay_legs, [G.legdir(sfx, z, a) for a in (-40, -20, 0, 20, 40)], [(-0.0022, 0.0006), (0, 0.0024), (0.0022, 0.0006)],
                   mul(CORD, 0.8), rng, tag=("stitch",), far=0.10)
        c, d = G.legdir(sfx, 0.452, 62)
        pos, w = lay_legs.at(c, d, 0.0028, 0.10)
        buckle(legtrim, pos, d.cross(Z), Z, d, 0.0105, 0.0125, 0.0022, 0.0018, IRON, w, rng)
        # the outer side seam of the trouser leg, from under the jerkin's hem to the garter
        ribbon(legtrim, lay_legs, [G.legdir(sfx, z, 90) for z in (0.80, 0.76, 0.71, 0.66, 0.61, 0.575)], RIDGE, mul(WOOL, 0.62), rng, tag=("seam",), far=0.11)

    boots = [boot_shell(K, s, mul(LEATHER, 0.78), "calf", 0.009) for s in SIDES]
    boot_extra = boot_details(K, G, boots)

    # ------------------------------------------------------------------ jerkin
    def jerkin_gap(vi):
        t = K.tag(vi)
        g = 0.004 if K.stack.height(vi) > 0 else (0.005 if underarm(K, vi) else 0.007)
        if t[0] == "leg" and t[2] == 1:
            g += 0.004        # hem stands off the thigh
        if t[0] == "arm" and t[2] == 1:
            g += 0.003
        return g

    def jerkin_col(t):
        if t[0] == "core" and t[1] >= CI["armpit"]:
            return mul(LEATHER, 0.78)      # yoke
        if t[0] == "arm":
            return mul(LEATHER, 0.78)
        if t[0] == "leg" or (t[0] == "core" and t[1] < CI["hip"]):
            return mul(LEATHER, 0.9)
        return LEATHER

    jerkin = K.shell("CuirassJerkin", either(core("split", "trap"), limb("leg", (0,), {0, 1, 2, 3, 4, 5}), limb("arm", (0,))), jerkin_gap, jerkin_col, CLOTH, amount=0.10)
    jerkin_extra = jerkin_details(K, G, trousers, jerkin)

    # ------------------------------------------------------------------ belt
    belt, band = belt_parts(K, BLACK)
    belt = [band] + belt_details(K, G, band, [trousers, jerkin] + jerkin_extra)

    # ------------------------------------------------------------------ arms
    bracer = K.shell("BracerLeft", limb("arm", (AI["belowelbow"], AI["fore1"]), sfx=".L"), lambda vi: 0.008 if K.tag(vi)[2] == AI["fore2"] else 0.006,
                     lambda t: mul(LEATHER, 0.7) if t[2] == AI["belowelbow"] else mul(LEATHER, 0.9), CLOTH, amount=0.10)
    bracer_extra = bracer_details(K, G, bracer)       # before the gloves: the plate ends under the glove's cuff
    gloves = hands.archer_gloves(K, [body, bracer] + bracer_extra + [jerkin] + jerkin_extra, K.rng)
    glove_extra = []

    # ------------------------------------------------------------------ the quiver's strap, then the hood over it
    under = [body, trousers, jerkin, band, bracer] + jerkin_extra + gloves
    strap = Mesh("strap")
    rows = baldric(K, strap, Lay(under))
    strap_details(K, strap, rows)
    HOOD_HANDS[:] = gloves
    hood_parts = hood(K, G, strap, [body, jerkin] + jerkin_extra)

    K.part("TrouserWool", trousers, knee, garter, legtrim)
    K.part("BootsSoft", *(boots + boot_extra))
    K.part("CuirassJerkin", jerkin, *jerkin_extra)
    K.part("BeltPouches", *belt)
    K.part("BracerLeft", bracer, *bracer_extra)
    K.part("GlovesLeather", *(gloves + glove_extra))
    K.part("HoodCowl", *hood_parts)
    K.part("QuiverBack", quiver(K), strap)
    return K.parts if not outfits.PIECES else K.pieces


# ---------------------------------------------------------------------------------------------------- boots

def boot_details(K, G, boots):
    """Turned-down cuff, front lacing over a tongue, a welted sole edge and a stacked heel."""
    body, rng = K.body, K.rng
    out = []
    cuff = layer(K, G, "bootcuff", lambda t, cen, fi: t[0] == "leg" and t[2] == LI["calf"] and cen.z > 0.352,
                 lambda vi: 0.0035 + 0.0055 * max(0.0, min(1.0, (0.402 - body.verts[vi].z) / 0.045)), mul(LEATHER, 0.98), amount=0.09,
                 lipdepth=lambda vi: K.stack.height(vi) + 0.0008)
    out.append(cuff)
    trim = Mesh("boottrim")
    lay = Lay([body] + boots)
    for bi, sfx in enumerate(SIDES):
        boot = boots[bi]
        zs = [0.338, 0.305, 0.272, 0.239, 0.206, 0.173]

        def fr(x, z, sfx=sfx):
            c, d = G.legdir(sfx, z, 0)
            return c + Vector((x, 0, 0)), d

        ribbon(trim, lay, [fr(0, z) for z in [0.345] + zs[1:] + [0.160]],
               [(-0.0135, 0.0004), (-0.0115, 0.0018), (-0.0095, 0.0007), (0.0095, 0.0007), (0.0115, 0.0018), (0.0135, 0.0004)],
               [mul(LEATHER, 0.6), mul(LEATHER, 0.6), mul(LEATHER, 0.42), mul(LEATHER, 0.6), mul(LEATHER, 0.6)], rng, tag=("tongue",), far=0.09)
        for z0, z1 in zip(zs, zs[1:]):
            for s in (-1, 1):
                ribbon(trim, lay, [fr(s * 0.0105 * (1 - 2 * k), z0 + (z1 - z0) * k) for k in (0.0, 0.5, 1.0)], LACE, CORD, rng, tag=("lace",), far=0.09)
        # the knot: two loops and two ends under the cuff
        for s in (-1, 1):
            ribbon(trim, lay, [fr(s * x, z) for x, z in ((0.001, 0.340), (0.011, 0.347), (0.017, 0.339), (0.006, 0.336))], LACE, CORD, rng, tag=("lace",), far=0.09)
            ribbon(trim, lay, [fr(s * x, z) for x, z in ((0.002, 0.337), (0.008, 0.322), (0.010, 0.310))], LACE, CORD, rng, tag=("lace",), far=0.09)
        # ankle strap with its buckle on the outer side
        ribbon(trim, lay, [G.legdir(sfx, 0.119, a) for a in range(0, 360, 30)], strap_profile(0.006, 0.0022), mul(BLACK, 1.8), rng, tag=("strap",), closed=True, far=0.075)
        c, d = G.legdir(sfx, 0.119, 78)
        pos, w = lay.at(c, d, 0.0036, 0.075)
        buckle(trim, pos, d.cross(Z), Z, d, 0.0098, 0.0092, 0.0018, 0.0016, IRON, w, rng)
        # sole edge and heel, on the weights of the boot's own foot vertices
        at = {}
        for i, t in enumerate(boot.vtag):
            if t and t[0] == "foot" and (t[2], t[3]) not in at:
                at[(t[2], t[3])] = i
        nr = K.B.info["foot_rings"]
        stations = []
        for i in range(nr):
            b0, b1, s2, s5 = (boot.verts[at[(i, j)]] for j in (0, 1, 2, 5))
            stations.append((i, b0, b1, s2, s5, 0.022 if i <= 2 else 0.010))
            if i == 2:
                n0, n1, n2, n5 = (boot.verts[at[(3, j)]] for j in (0, 1, 2, 5))
                stations.append((3, b0.lerp(n0, 0.22), b1.lerp(n1, 0.22), s2.lerp(n2, 0.22), s5.lerp(n5, 0.22), 0.010))
        rings = []
        for i, b0, b1, s2, s5, h in stations:
            cen = (b0 + b1) / 2
            ring = []
            for b, s, j in ((b1, s2, 1), (b0, s5, 0)):
                o = b - cen
                o.z = 0
                o.normalize()
                if i == 0:
                    o = (o + Vector((0, -1.0, 0))).normalized()
                if i == nr - 1:
                    o = (o + Vector((0, 1.0, 0))).normalized()
                k = max(0.0, min(1.0, (h - b.z) / max(1e-6, s.z - b.z)))
                on = b + (s - b) * k
                w = boot.wts[at[(i, j)]]
                tout = on + o * 0.0048
                ring.append([trim.v(p, w, ("sole",)) for p in (Vector((tout.x, tout.y, -0.002)), tout, on + o * 0.0006)])
            rings.append((ring, cen))
        for (a, ca), (b, cb) in zip(rings, rings[1:]):
            inside = (ca + cb) / 2 + Vector((0, 0, 0.012))
            for side in (0, 1):
                for q in (0, 1):
                    trim.f((a[side][q], a[side][q + 1], b[side][q + 1], b[side][q]), jitter(SOLE_C, rng, 0.10), CLOTH, ("sole",), inside=inside)
        for ring, cen in (rings[0], rings[-1]):
            for q in (0, 1):
                trim.f((ring[0][q], ring[0][q + 1], ring[1][q + 1], ring[1][q]), jitter(SOLE_C, rng, 0.10), CLOTH, ("sole",), inside=cen + Vector((0, 0, 0.012)))
    out.append(trim)
    return out


# ---------------------------------------------------------------------------------------------------- jerkin

def jerkin_details(K, G, trousers, jerkin):
    """Panel seams, the laced front, a standing collar, bound armholes, the skirt's side slits and its hem."""
    body, rng, R = K.body, K.rng, K.R
    out = []
    # a low collar: a bound band round the neckline, open at the throat. (A collar standing on the bare neck was
    # tried: the neck folds through it when the shoulders rise - guard, lunge, cross, bow draw - so it stays on the jerkin.)
    collar = layer(K, G, "collar", lambda t, cen, fi: t[0] == "core" and t[1] == CI["acromion"] and cen.z > 1.475 and (15 < abs(G.theta(cen)) < 52 or abs(G.theta(cen)) > 128),
                   lambda vi: 0.0026, mul(LEATHER, 0.6), amount=0.09)
    out.append(collar)
    # bound armholes: a darker band round the end of each cap sleeve
    arm_s = {}
    for sfx in SIDES:
        c1, c2 = G.arm[sfx][1], G.arm[sfx][2]
        a = (c2 - c1).normalized()
        vals = sorted((G.cen[fi] - c1).dot(a) for fi, t in enumerate(body.tags) if t and t[0] == "arm" and t[1] == sfx and t[2] == 0)
        arm_s[sfx] = (c1, a, vals[len(vals) // 2])
    binding = layer(K, G, "armbinding", lambda t, cen, fi: t[0] == "arm" and t[2] == 0 and t[3] in (2, 3, 4, 5, 6, 7) and (cen - arm_s[t[1]][0]).dot(arm_s[t[1]][1]) > arm_s[t[1]][2],
                    lambda vi: 0.0022, mul(LEATHER, 0.55), amount=0.08)
    out.append(binding)

    trim = Mesh("jerkintrim")
    lay = Lay([body, trousers, jerkin])
    far = 0.21
    steps = lambda z0, z1, n: [z0 + (z1 - z0) * i / n for i in range(n + 1)]
    # princess seams front and back, side seams, the yoke seam
    # (every seam stops at the belt and starts again under it: nothing runs through the belt's folded edges)
    for s in (-1, 1):
        for z0, z1, n in ((1.337, 1.046, 10), (0.979, 0.925, 2)):      # from the yoke seam down
            ribbon(trim, lay, [G.trunk(z, s * lerp_table([(0.925, 30), (1.085, 23), (1.25, 30), (1.395, 37)], z)) for z in steps(z0, z1, n)], RIDGE, SEAM, rng, tag=("seam",), far=far)
            ribbon(trim, lay, [G.trunk(z, 180 + s * lerp_table([(0.925, 33), (1.085, 25), (1.25, 31), (1.40, 35)], z)) for z in steps(z0, z1, n)], RIDGE, SEAM, rng, tag=("seam",), far=far)
        for z0, z1, n in ((1.285, 1.046, 8), (0.979, 0.93, 2)):
            ribbon(trim, lay, [G.trunk(z, s * 90) for z in steps(z0, z1, n)], RIDGE, SEAM, rng, tag=("seam",), far=far)
    ribbon(trim, lay, [G.trunk(1.337, a) for a in steps(-56, 56, 12)], RIDGE, SEAM, rng, tag=("seam",), far=far)
    ribbon(trim, lay, [G.trunk(1.337, a) for a in steps(124, 236, 12)], RIDGE, SEAM, rng, tag=("seam",), far=far)
    # the laced front: a placket showing the shirt between two welted edges, six crossings of cord, a bow at the top
    edge = mul(LEATHER, 0.6)
    ribbon(trim, lay, [G.front(0, z) for z in steps(1.392, 1.062, 12)],
           [(-0.0125, 0.0004), (-0.0105, 0.0020), (-0.0080, 0.0008), (0.0080, 0.0008), (0.0105, 0.0020), (0.0125, 0.0004)],
           [edge, edge, mul(SHIRT, 0.42), edge, edge], rng, tag=("placket",), far=0.25)
    zs = steps(1.380, 1.080, 10)
    for z0, z1 in zip(zs, zs[1:]):
        for s in (-1, 1):
            ribbon(trim, lay, [G.front(s * 0.0098 * (1 - 2 * k), z0 + (z1 - z0) * k) for k in (0.0, 0.5, 1.0)], LACE, CORD, rng, tag=("lace",), far=0.25)
    for s in (-1, 1):
        ribbon(trim, lay, [G.front(s * x, z) for x, z in ((0.001, 1.381), (0.013, 1.391), (0.021, 1.381), (0.007, 1.377))], LACE, CORD, rng, tag=("lace",), far=0.25)
        ribbon(trim, lay, [G.front(s * x, z) for x, z in ((0.002, 1.378), (0.010, 1.360), (0.012, 1.345))], LACE, CORD, rng, tag=("lace",), far=0.25)
    # eyelets: brass rings beside the placket
    for z in zs:
        for s in (-1, 1):
            c, d = G.front(s * 0.0145, z)
            pos, w = lay.at(c, d, 0.0012, 0.25)
            box(trim, pos, (Vector((1, 0, 0)), Z, d), (0.0022, 0.0022, 0.0008), mul(BRASS, 0.9), METAL, w, rng, tag=("eyelet",))
    # the skirt: a slit on each hip (with the split at the fork and the back, four flaps) and a bound hem
    for sfx in SIDES:
        lev = [(0.818, 0.0085), (0.845, 0.0062), (0.872, 0.0036), (0.898, 0.0006)]
        pts = []
        for z, hw in lev:
            c, d = G.legdir(sfx, z, 90)
            pts.append([trim.v(*lay.at(c + Vector((0, y, 0)), d, 0.0009, 0.19), ("slit",)) for y in (-hw, hw)])
        for a, b in zip(pts, pts[1:]):
            c, d = G.legdir(sfx, 0.85, 90)
            trim.f((a[0], a[1], b[1], b[0]), SLIT, CLOTH, ("slit",), inside=c)
        for s in (-1, 1):
            ribbon(trim, lay, [(G.legdir(sfx, z, 90)[0] + Vector((0, s * (hw + 0.003), 0)), G.legdir(sfx, z, 90)[1]) for z, hw in lev + [(0.915, 0.0)]],
                   RIDGE, SEAM, rng, tag=("seam",), far=0.19)
        # (in three runs, each cast from as far out as the other leg allows: the hip is wider than the thigh)
        for a0, a1, n, hfar in ((-37, 20, 5, 0.115), (20, 160, 12, 0.19), (160, 217, 5, 0.115)):
            ribbon(trim, lay, [G.legdir(sfx, 0.8235, a) for a in steps(a0, a1, n)], [(-0.0055, 0.0004), (-0.004, 0.0022), (0.004, 0.0022), (0.0055, 0.0004)],
                   mul(LEATHER, 0.58), rng, tag=("hem",), far=hfar)
    out.append(trim)
    return out


# ---------------------------------------------------------------------------------------------------- belt

def belt_details(K, G, band, clothes):
    """Buckle with frame and tongue, the strap's tail through a keeper, two flapped pouches with toggles, a knife."""
    body, rng = K.body, K.rng
    out = []
    ids = [i for i, t in enumerate(band.vtag) if t and t[0] == "core" and t[2] == 0]
    c = sum((band.verts[i] for i in ids[:2]), Vector((0, 0, 0))) / 2
    w = band.wts[ids[0]]
    hard = Mesh("buckle")
    X, Y = Vector((1, 0, 0)), Vector((0, 1, 0))
    buckle(hard, c + Y * 0.0045, X, Z, Y, 0.024, 0.0205, 0.0032, 0.003, BRASS, w, rng)
    out.append(hard)
    tail = Mesh("belttail")
    lay = Lay([band])
    zb = c.z
    ribbon(tail, lay, [G.trunk(zb, a) for a in (-9, -15, -22, -29, -35)], strap_profile(0.0095, 0.0030), mul(BLACK, 2.3), rng, tag=("belt",), far=0.22)
    ribbon(tail, lay, [G.trunk(zb, a) for a in (-35, -39)], [(-0.0105, 0.0006), (-0.006, 0.0030), (0.006, 0.0030), (0.0105, 0.0006)], mul(BLACK, 2.3), rng, tag=("belt",), far=0.22)
    ribbon(tail, lay, [G.trunk(z, -25) for z in (zb - 0.0125, zb, zb + 0.0125)], [(-0.0042, 0.0034), (-0.0034, 0.0052), (0.0034, 0.0052), (0.0042, 0.0034)],
           mul(LEATHER, 0.5), rng, tag=("belt",), far=0.22)
    # punched holes along the tail
    for a in (-17, -21, -29):
        pos, wt = lay.at(*G.trunk(zb, a), 0.0036, 0.22)
        d = G.trunk(zb, a)[1]
        box(tail, pos, (d.cross(Z), Z, d), (0.0016, 0.0016, 0.0004), SLIT, CLOTH, wt, rng, tag=("belt",))
    out.append(tail)

    bone = dominant(body, picked_verts(body, core("beltlo", "belthi")))
    wb = {bone: 1.0}
    tree = K.dressed_tree(list(clothes) + [band])

    def spot(deg):
        c0, d0 = G.trunk(zb, deg)
        p = lay.at(c0, d0, 0.0, 0.25)[0]
        n = Vector((p.x, p.y - 0.02, 0)).normalized()
        return p, n, Z.cross(n)

    for deg in (148, 244):
        p, n, tan = spot(deg)
        hw, hd, hz = 0.036, 0.020, 0.032

        def make(shift, p=p, n=n, tan=tan):
            m = Mesh("pouch")
            cc = p + n * hd + Vector((0, 0, 0.004)) + shift
            col = mul(LEATHER, 0.85)

            def ring(z, sw, sd, bev=0.007):
                a, b = hw * sw, hd * sd
                return [cc + tan * x + n * y + Z * z for x, y in ((-a + bev, -b), (a - bev, -b), (a, -b + bev), (a, b - bev), (a - bev, b), (-a + bev, b), (-a, b - bev), (-a, -b + bev))]

            loft(m, [ring(-hz, 0.78, 0.70), ring(-hz * 0.62, 0.98, 0.96), ring(hz * 0.55, 1.0, 1.0), ring(hz * 0.92, 0.93, 0.9)], col, CLOTH, wb, rng, tag=("pouch",))
            # the flap: over the top and down the front to a tongue
            fc = mul(LEATHER, 0.62)

            def slab(cen, nor, half, th=0.0016):
                nor = nor.normalized()
                return [cen + tan * (sx * half) + nor * (sy * th) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]

            loft(m, [slab(cc + Z * (hz * 0.92 + 0.002) - n * (hd * 0.86), Z, hw * 0.97), slab(cc + Z * (hz * 0.92 + 0.0035) + n * (hd * 0.72), Z + n * 0.4, hw * 0.99),
                     slab(cc + Z * (hz * 0.62) + n * (hd + 0.0028), n + Z * 0.3, hw * 1.02), slab(cc + Z * (hz * 0.05) + n * (hd + 0.0034), n, hw * 0.96),
                     slab(cc - Z * (hz * 0.30) + n * (hd + 0.0034), n, hw * 0.50)], fc, CLOTH, wb, rng, tag=("pouch",))
            # toggle and its loop
            box(m, cc - Z * (hz * 0.12) + n * (hd + 0.0075), (tan, n, Z), (0.0085, 0.0028, 0.0028), mul(WOOD, 0.8), CLOTH, wb, rng, tag=("pouch",))
            box(m, cc - Z * (hz * 0.50) + n * (hd * 0.99 + 0.0012), (tan, n, Z), (0.0028, 0.0014, hz * 0.36), mul(LEATHER, 0.5), CLOTH, wb, rng, tag=("pouch",), taper=0.8)
            return m

        pouch, moved = fit_clear(make, tree, n, clearance=0.004)
        out.append(pouch)

    # the knife: carried across the small of the back on the belt, grip to the right hand, between the pouches
    p, n, tan = spot(197)
    up = (tan * -1.0 + Z * 0.27).normalized()        # along the knife, tip to pommel: towards the right hip, a little up
    out_n = n
    side = up.cross(out_n).normalized()
    out_n = side.cross(up).normalized()
    base = p + up * 0.022 + Z * 0.002

    def make_knife(shift):
        m = Mesh("knife")
        o = base + out_n * 0.007 + shift

        def flat(s, hw, ht):
            cen = o + up * s
            return [cen + side * (x * hw) + out_n * (y * ht) for x, y in ((-1, 0), (-0.55, -1), (0.55, -1), (1, 0), (0.55, 1), (-0.55, 1))]

        loft(m, [flat(-0.096, 0.0045, 0.0028), flat(-0.074, 0.0118, 0.0052), flat(-0.022, 0.0155, 0.0066), flat(0.0, 0.0165, 0.0070)],
             mul(LEATHER, 0.48), CLOTH, wb, rng, tag=("knife",))
        loft(m, [flat(-0.102, 0.0058, 0.0040), flat(-0.084, 0.0105, 0.0052)], mul(BRASS, 0.85), METAL, wb, rng, tag=("knife",))          # chape
        loft(m, [flat(-0.014, 0.0168, 0.0078), flat(0.003, 0.0178, 0.0082)], mul(BRASS, 0.85), METAL, wb, rng, tag=("knife",))            # locket
        loft(m, [flat(-0.050, 0.0162, 0.0080), flat(-0.034, 0.0172, 0.0084)], BLACK, CLOTH, wb, rng, tag=("knife",))                      # the belt frog
        box(m, o + up * 0.0075, (side, out_n, up), (0.0165, 0.0058, 0.0032), IRON, METAL, wb, rng, tag=("knife",))                      # guard
        loft(m, [flat(0.0105, 0.0088, 0.0070), flat(0.036, 0.0108, 0.0082), flat(0.064, 0.0090, 0.0072)], mul(WOOD, 0.62), CLOTH, wb, rng, tag=("knife",),
             cap_start=False, cap_end=False)
        loft(m, [flat(0.064, 0.0108, 0.0086), flat(0.072, 0.0114, 0.0090), flat(0.078, 0.0072, 0.0060)], IRON, METAL, wb, rng, tag=("knife",))    # pommel
        return m

    knife, moved = fit_clear(make_knife, tree, out_n, clearance=0.004)
    out.append(knife)
    return out


# ---------------------------------------------------------------------------------------------------- bracer and gloves

def bracer_details(K, G, bracer):
    """The arm guard: a stiff plate on the inside of the bow arm, three straps round the forearm, each with a buckle."""
    body, rng, R = K.body, K.rng, K.R
    palmar = -K.B.info["dorsal"]
    E, Wr = R.pos["lowerarm01.L"], R.pos["wrist.L"]
    ax = (Wr - E).normalized()
    e1 = (K.B.info["dorsal"] - ax * K.B.info["dorsal"].dot(ax)).normalized()
    e2 = ax.cross(e1)
    plate = layer(K, G, "armguard", lambda t, cen, fi: t[0] == "arm" and t[1] == ".L" and t[2] in (AI["belowelbow"], AI["fore1"]) and G.fn[fi].dot(palmar) > 0.25
                  and 0.245 < (cen - E).dot(ax) / (Wr - E).length < 0.66,
                  lambda vi: 0.0028, mul(LEATHER, 0.55), amount=0.08)
    trim = Mesh("bracerstraps")
    lay = Lay([body, bracer, plate])
    for t in (0.285, 0.45, 0.615):
        c = E.lerp(Wr, t)
        ribbon(trim, lay, [(c, e1 * math.cos(2 * math.pi * i / 20) + e2 * math.sin(2 * math.pi * i / 20)) for i in range(20)], strap_profile(0.0052, 0.0024),
               mul(BLACK, 1.6), rng, tag=("strap",), closed=True, far=0.075)
        pos, w = lay.at(c, e1, 0.0042, 0.075)
        buckle(trim, pos, e2, ax, e1, 0.0088, 0.0082, 0.0017, 0.0016, IRON, w, rng)
    return [plate, trim]


def glove_details(K, G, gloves):
    """Flared gauntlet cuffs on both gloves and the three-finger shooting tab on the drawing (right) hand."""
    body, rng, R = K.body, K.rng, K.R
    out = []
    span = {}
    for sfx in SIDES:
        E, Wr = R.pos["lowerarm01" + sfx], R.pos["wrist" + sfx]
        span[sfx] = (Wr, (E - Wr).normalized(), (E - Wr).length * 0.24)

    def flare(vi):
        t = K.tag(vi)
        Wr, a, L = span[t[1]]
        u = max(0.0, min(1.0, (body.verts[vi] - Wr).dot(a) / L))
        return 0.0016 + 0.0085 * u ** 1.4

    cuff = layer(K, G, "glovecuff", lambda t, cen, fi: t[0] == "arm" and t[2] == AI["fore2"], flare, mul(LEATHER, 0.74), amount=0.09)
    out.append(cuff)
    trim = Mesh("glovetrim")
    lay = Lay([body] + gloves + [cuff])
    for sfx in SIDES:
        E, Wr = R.pos["lowerarm01" + sfx], R.pos["wrist" + sfx]
        ax = (Wr - E).normalized()
        e1 = ax.orthogonal().normalized()
        e2 = ax.cross(e1)
        c = E.lerp(Wr, 0.80)
        ribbon(trim, lay, [(c, e1 * math.cos(2 * math.pi * i / 12) + e2 * math.sin(2 * math.pi * i / 12)) for i in range(12)],
               [(-0.002, 0.0005), (0, 0.0017), (0.002, 0.0005)], mul(CORD, 0.72), rng, tag=("stitch",), closed=True, far=0.07)
    # the three stitched points on the back of each hand
    lay2 = Lay([body] + gloves)
    for sfx in SIDES:
        dl = K.B.info["dorsal"]
        dd = dl if sfx == ".L" else Vector((-dl.x, dl.y, dl.z))
        Wr = R.pos["wrist" + sfx]
        for f in (2, 3, 4):
            kn = R.pos["finger%d-1%s" % (f, sfx)]
            ribbon(trim, lay2, [(Wr.lerp(kn, k), dd) for k in (0.36, 0.60, 0.84)], [(-0.0017, 0.0004), (0, 0.0016), (0.0017, 0.0004)], mul(LEATHER, 0.42), rng,
                   tag=("point",), far=0.05)
    out.append(trim)
    dorsal = K.B.info["dorsal"]
    palmar_r = Vector((dorsal.x, -dorsal.y, -dorsal.z))       # the right hand's palm side: the left's dorsal mirrored, reversed
    last = lambda fi: any(k.endswith("-3.R") for vi in body.faces[fi] for k in body.wts[vi])
    tab = layer(K, G, "shootingtab", lambda t, cen, fi: t[0] == "finger" and t[1] == ".R" and t[2] in (2, 3, 4) and G.fn[fi].dot(palmar_r) > 0.45 and not last(fi),
                lambda vi: 0.0003 + 0.0015 * max(0.0, K.N[vi].normalized().dot(palmar_r)) ** 2, mul(LEATHER, 1.12), amount=0.08,
                lipdepth=lambda vi: K.stack.height(vi) + 0.0002)
    out.append(tab)
    return out


# ---------------------------------------------------------------------------------------------------- hood

HOOD_SRC = Path(__file__).resolve().parents[3] / "SourceArt/References/EmberKeeper/Meshy_AI_rogue_hood_20261130_generate.fbx"
HOOD_STAR = ((-0.070, 0.070), (-0.345, -0.270), (0.060, 0.230))      # the brow star's zone in the supplied file (its front is -y)
HOOD_TRIS = 2240                 # the Archer's budget leaves 2,318 for the hood
HOOD_SCALE = (0.60, 0.52, 0.54)  # the supplied hood was made for a far larger head: width, depth, height
HOOD_BRIM_Z = 1.694              # the lowest point of the brim's front edge: at the brows, the eyes stay open
HOOD_BRIM_Y = 0.185              # how far the brim stands ahead (the forehead is at 0.155)
HOOD_CROWN = 0.32                # share of the air over the skull that is kept (the owner: it must not look inflated)
HOOD_DRAPE = 0.42                # share of the air under the collar that is kept: it rests on the shoulders and chest
HOOD_FIT_ROUNDS = 7
HOOD_CLEAR = 0.0055               # the cloth's clearance over the head, the jerkin and (more) the strap at rest
HOOD_WPICK_SWEEPS = 2
HOOD_WPICK = 0.03                 # how far round a collar vertex its weights may be taken from
HOOD_FIT_STEP = 0.012             # the most one pose may move a vertex in one round
HOOD_FIT_MOST = 0.030             # and all poses together
HOOD_HANDS = []                   # the gloves, set by archer() before the hood is built
HOOD_CAPE = 0.18                  # and over the shoulders, where the arms move under it: it lies close there
HOOD_CLASP = 0.78                 # the brass clasp's size against the supplied one
HOOD_LINING = 0.52               # the inside of the hood, as a shade of its wool


def smooth01(x):
    x = max(0.0, min(1.0, x))
    return x * x * (3 - 2 * x)


def supplied_hood():
    """The owner's hood (a Meshy generation he supplied, 30 Nov 2026) read from its FBX: (vertices, triangles) in the
    file's own space. Everything the import adds to the Blender file is removed again."""
    kinds = ("objects", "meshes", "materials", "images", "textures", "collections", "armatures", "actions", "cameras", "lights")
    before = {k: set(getattr(bpy.data, k)) for k in kinds}
    bpy.ops.import_scene.fbx(filepath=str(HOOD_SRC), use_image_search=False)
    src = next(o for o in bpy.data.objects if o not in before["objects"] and o.type == "MESH")
    verts = [src.matrix_world @ v.co for v in src.data.vertices]
    faces = []
    for p in src.data.polygons:
        f = tuple(p.vertices)
        faces += [(f[0], f[k], f[k + 1]) for k in range(1, len(f) - 1)]
    for k in kinds:
        for x in [x for x in getattr(bpy.data, k) if x not in before[k]]:
            getattr(bpy.data, k).remove(x)
    return verts, faces


def collapsed(verts, faces, target):
    """Blender's collapse decimation of a triangle mesh down to about `target` triangles (no operators: the modifier
    is evaluated on a temporary object, which is removed)."""
    if len(faces) <= target:
        return list(verts), list(faces)
    me = bpy.data.meshes.new("lp_hood_tmp")
    me.from_pydata([tuple(p) for p in verts], [], [tuple(f) for f in faces])
    me.update()
    ob = bpy.data.objects.new("lp_hood_tmp", me)
    bpy.context.scene.collection.objects.link(ob)
    mod = ob.modifiers.new("reduce", "DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.ratio = target / len(faces)
    mod.use_collapse_triangulate = True
    ev = ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    em = ev.to_mesh()
    out_v = [v.co.copy() for v in em.vertices]
    out_f = []
    for p in em.polygons:
        f = tuple(p.vertices)
        out_f += [(f[0], f[k], f[k + 1]) for k in range(1, len(f) - 1)]
    ev.to_mesh_clear()
    bpy.data.objects.remove(ob, do_unlink=True)
    bpy.data.meshes.remove(me)
    return out_v, out_f


def tri_normal(vs, f):
    n = (vs[f[1]] - vs[f[0]]).cross(vs[f[2]] - vs[f[0]])
    return n.normalized() if n.length > 1e-14 else Z.copy()


def shells_of(n, faces):
    parent = list(range(n))

    def root(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for f in faces:
        for i in f[1:]:
            parent[root(i)] = root(f[0])
    return [root(i) for i in range(n)]


def compact(verts, faces):
    used = sorted({i for f in faces for i in f})
    re = {o: n for n, o in enumerate(used)}
    return [verts[i] for i in used], [tuple(re[i] for i in f) for f in faces]


def open_edges(faces):
    count = {}
    for f in faces:
        for k in range(3):
            e = (min(f[k], f[(k + 1) % 3]), max(f[k], f[(k + 1) % 3]))
            count[e] = count.get(e, 0) + 1
    return [e for e, c in count.items() if c == 1]


def hood(K, G, strap, clothes):
    """The owner's pointed hood (supplied Meshy model, also worn by the Ember Keeper and the Temple Widow), restyled
    to the Archer: brought to a human head, its crown drawn in to the skull, the collar laid on the shoulders and
    chest over the jerkin and the quiver's strap, the brow star smoothed into the brim, the faces nobody can see
    (the inner wall against the head and body) removed, the rest collapsed to the triangle budget, flat-shaded in
    the Archer's hood wool with a darker lining. The throat clasp stays, in the Archer's brass.
    Skinning: the head for the crown and the opening, then the neck, then the weights of the body under the collar."""
    body, rng = K.body, K.rng
    log = lambda *a: print("LP hood:", *a, flush=True)
    raw, faces = supplied_hood()
    n_src = len(faces)
    # ---- the clasp is its own small shell; the star's relief is relaxed into the brim
    sh = shells_of(len(raw), faces)
    sizes = {}
    for r in sh:
        sizes[r] = sizes.get(r, 0) + 1
    main_root = max(sizes, key=sizes.get)
    near = {}
    for f in faces:
        for i in f:
            near.setdefault(i, set()).update(f)
    star = [i for i, q in enumerate(raw) if sh[i] == main_root and all(lo <= q[k] <= hi for k, (lo, hi) in enumerate(HOOD_STAR))]
    for _ in range(12):
        new = {i: vmean(raw[j] for j in near[i]) for i in star}
        for i, q in new.items():
            raw[i] = q
    # ---- into the Archer's space: front to +y (mirrored, so the long tail hangs behind the LEFT shoulder, clear of
    # the quiver's mouth over the right one), sized to the head, the brim's front edge at brow height
    src = [Vector((q.x, -q.y, q.z)) for q in raw]
    faces = [(f[0], f[2], f[1]) for f in faces]
    head_band = [q for i, q in enumerate(src) if sh[i] == main_root and 0.10 < q.z < 0.30 and abs(q.y) < 0.12]
    cx = (min(q.x for q in head_band) + max(q.x for q in head_band)) / 2
    brim = [src[i] for i in star]
    brim_z = min(q.z for q in brim)
    brim_y = max(q.y for q in brim)
    sx, sy, sz = HOOD_SCALE
    seat = lambda q: Vector(((q.x - cx) * sx, HOOD_BRIM_Y + (q.y - brim_y) * sy, HOOD_BRIM_Z + (q.z - brim_z) * sz))
    pts = [seat(q) for q in src]
    log("supplied %d triangles; cavity centre x %.3f, brim at z %.3f y %.3f in the file; seated top %.3f, lowest %.3f, width %.3f" % (
        n_src, cx, brim_z, brim_y, max(p.z for p in pts), min(p.z for p in pts), max(p.x for p in pts) - min(p.x for p in pts)))
    under = Lay(clothes + [strap])
    skin = Lay([body])
    main_f = [f for f in faces if sh[f[0]] == main_root]
    clasp_f = [f for f in faces if sh[f[0]] != main_root]
    cv, cf = compact(pts, clasp_f)
    cv, cf = collapsed(cv, cf, 44)
    mv, mf = compact(pts, main_f)
    ref = BVHTree.FromPolygons(mv, mf)
    ref_n = [tri_normal(mv, f) for f in mf]

    # ---- collapsed whole (both walls, closed), then only what can be seen is kept: a face stays when some point
    # of it has a free line of sight outwards past the hood, the body, the jerkin and the strap
    dirs = []
    for i in range(220):
        z = 1 - 2 * (i + 0.5) / 220
        if z < -0.62:
            continue
        r = math.sqrt(1 - z * z)
        a = i * math.pi * (3 - math.sqrt(5))
        dirs.append(Vector((r * math.cos(a), r * math.sin(a), z)))

    def visible(vs, fs):
        base = len(vs)
        tree = BVHTree.FromPolygons(vs + under.verts, list(fs) + [(a + base, b + base, c + base) for a, b, c in under.tris])
        seen = set()
        for fi, f in enumerate(fs):
            a, b, c = (vs[i] for i in f)
            n = tri_normal(vs, f)
            cen = (a + b + c) / 3
            for s in (cen, a.lerp(cen, 0.3), b.lerp(cen, 0.3), c.lerp(cen, 0.3)):
                o = s + n * 0.0008
                if any(n.dot(d) > 0.08 and tree.ray_cast(o, d, 3.0)[0] is None for d in dirs):
                    seen.add(fi)
                    break
            else:
                # the outer wall stays whole even in the bottom of a crease no line of sight reaches (a hole there
                # would show the lining): a face that looks away from the body under it is never dropped
                loc, nor, idx, dist = skin.tree.find_nearest(cen)
                if dist > 0.012 and n.dot((cen - loc) / dist) > 0.25 and (cen - loc).dot(nor) > 0:
                    seen.add(fi)
        edge_faces = {}
        for fi, f in enumerate(fs):
            for k in range(3):
                edge_faces.setdefault((min(f[k], f[(k + 1) % 3]), max(f[k], f[(k + 1) % 3])), []).append(fi)
        for _ in range(2):        # an unseen face between seen ones stays: no pinhole opens at a grazing angle
            add = set()
            for fi, f in enumerate(fs):
                if fi not in seen:
                    nb = [x for k in range(3) for x in edge_faces[(min(f[k], f[(k + 1) % 3]), max(f[k], f[(k + 1) % 3]))] if x != fi]
                    if sum(1 for x in nb if x in seen) >= 2:
                        add.add(fi)
            seen |= add
        # a small unseen patch walled in by seen faces is the bottom of a crease: it stays, or the far side of
        # the hollow shows through it
        left = set(range(len(fs))) - seen
        while left:
            grp, stack = [], [left.pop()]
            while stack:
                fi = stack.pop()
                grp.append(fi)
                f = fs[fi]
                for k in range(3):
                    for x in edge_faces[(min(f[k], f[(k + 1) % 3]), max(f[k], f[(k + 1) % 3]))]:
                        if x in left:
                            left.remove(x)
                            stack.append(x)
            if len(grp) <= 40:
                seen.update(grp)
        for _ in range(2):        # two more rings inside the opening: the lining does not end where a turned head shows it
            add = set()
            for fi, f in enumerate(fs):
                if fi not in seen and (vs[f[0]].z + vs[f[1]].z + vs[f[2]].z) / 3 > 1.57:
                    if any(x in seen for k in range(3) for x in edge_faces[(min(f[k], f[(k + 1) % 3]), max(f[k], f[(k + 1) % 3]))]):
                        add.add(fi)
            seen |= add
        keep = [f for fi, f in enumerate(fs) if fi in seen]
        ks = shells_of(len(vs), keep)
        size = {}
        for f in keep:
            size[ks[f[0]]] = size.get(ks[f[0]], 0) + 1
        return [f for f in keep if size[ks[f[0]]] >= 12]        # specks of a few faces go

    want = HOOD_TRIS - len(cf)
    whole = int(want / 0.76)
    for attempt in range(6):
        dv, df = collapsed(mv, mf, whole)
        df = [f for f in df if len(set(f)) == 3 and (dv[f[1]] - dv[f[0]]).cross(dv[f[2]] - dv[f[0]]).length > 1e-10]
        keep = visible(dv, df)
        log("collapsed whole to %d, seen from outside %d (budget %d)" % (len(df), len(keep), want))
        if want - 70 <= len(keep) <= want:
            break
        whole = int(whole * (want - 30) / len(keep))
    assert len(keep) <= want, "the hood is over its triangle budget"
    flipped = 0
    for f in keep:
        cen = (dv[f[0]] + dv[f[1]] + dv[f[2]]) / 3
        loc, nor, idx, dist = ref.find_nearest(cen)
        if idx is not None and tri_normal(dv, f).dot(ref_n[idx]) < -0.2:
            flipped += 1
    hv, hf = compact(dv, keep)
    log("hood %d + clasp %d triangles; open edges %d; faces turned over by the collapse %d" % (len(hf), len(cf), len(open_edges(hf)), flipped))
    around = {}
    for f in hf:
        for i in f:
            around.setdefault(i, set()).update(f)

    # ---- which faces are the lining: those of the hood proper that look in at the head's own axis across the
    # hollow (a face of a crease in the outside looks at the crease's other wall, a few centimetres off)
    tree0 = BVHTree.FromPolygons(hv, hf)
    is_lining = []
    for f in hf:
        n = tri_normal(hv, f)
        cen = (hv[f[0]] + hv[f[1]] + hv[f[2]]) / 3
        axis = Vector((0, 0.045, max(1.60, min(1.72, cen.z))))
        own = tree0.ray_cast(cen + n * 0.001, n, 0.045)
        is_lining.append(cen.z > 1.565 and n.dot((axis - cen).normalized()) > 0.15 and own[0] is None)
    # the lining is one sheet: a few faces of an overhanging fold that pass the test are wool all the same
    by_edge = {}
    for fi, f in enumerate(hf):
        for k in range(3):
            by_edge.setdefault((min(f[k], f[(k + 1) % 3]), max(f[k], f[(k + 1) % 3])), []).append(fi)
    for want_side in (True, False):
        left = {fi for fi in range(len(hf)) if is_lining[fi] == want_side}
        groups = []
        while left:
            grp, stack = [], [left.pop()]
            while stack:
                fi = stack.pop()
                grp.append(fi)
                f = hf[fi]
                for k in range(3):
                    for x in by_edge[(min(f[k], f[(k + 1) % 3]), max(f[k], f[(k + 1) % 3]))]:
                        if x in left:
                            left.remove(x)
                            stack.append(x)
            groups.append(grp)
        for grp in groups:
            if len(grp) < 60:
                for fi in grp:
                    is_lining[fi] = not want_side
    outer_f = [f for f, l in zip(hf, is_lining) if not l]
    outer_v = {i for f in outer_f for i in f}
    lining_only = [i for i in range(len(hv)) if i not in outer_v]

    def part_lining(verts, gap=0.003):
        """The lining kept `gap` inside the outer wall, measured out from the head's axis (drawing the air out
        brings the two walls together, and the lining must not come out through the wool)."""
        tree = BVHTree.FromPolygons(verts, outer_f)
        moved = 0
        for i in lining_only:
            v = verts[i]
            axis = Vector((0, 0.045, max(1.60, min(1.72, v.z))))
            d = v - axis
            r = d.length
            d = d / r
            loc, nor, idx, dist = tree.ray_cast(axis, d, r + 0.05)
            if loc is not None and r > dist - gap:
                verts[i] = axis + d * max(0.0, dist - gap)
                moved += 1
        return moved

    # ---- the air drawn out: over the skull (not the brim), and under the collar
    def settle(p):
        loc, nor, idx, dist = under.tree.find_nearest(p)
        out = p - loc
        if dist < 1e-6 or out.dot(nor) < 0:
            return Vector((0, 0, 0))
        crown = smooth01((p.z - 1.640) / 0.06) * (1 - smooth01((p.y - 0.105) / 0.05))
        collar = smooth01((1.585 - p.z) / 0.05)
        cape = collar * smooth01((math.hypot(p.x, p.y - G.trunk_y(1.52)) - 0.075) / 0.04)        # past the roll round the neck
        keep = 1 - (1 - HOOD_CROWN) * crown - (1 - HOOD_DRAPE) * collar - (HOOD_DRAPE - HOOD_CAPE) * cape
        least = 0.016 * crown + 0.007 * collar - 0.001 * cape
        if dist <= least or keep >= 0.999:
            return Vector((0, 0, 0))
        return out * ((least + (dist - least) * keep) / dist - 1)

    move = [settle(p) for p in hv]
    for _ in range(3):        # a smooth field: the folds keep their shape
        move = [(move[i] + vmean(move[j] for j in around[i])) / 2 for i in range(len(hv))]
    knot, at_knot = None, None
    if cf:                    # the clasp rides rigidly with the knot it is pinned to
        cc = vmean(cv)
        knot = min(range(len(hv)), key=lambda i: (hv[i] - cc).length_squared)
        at_knot = hv[knot].copy()
    hv = [p + d for p, d in zip(hv, move)]
    part_lining(hv)

    # ---- clear of the head, the jerkin and the strap
    solids = [Lay([body]), Lay([clothes[1]])] + ([Lay(clothes[2:])] if len(clothes) > 2 else [])
    DEEP = (0.030, 0.012, 0.0)        # the jerkin's trim is open ribbons: only a distance is kept from those
    stree = strap.bvh()

    AXES = [Vector(a) for a in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]

    def wrapped(tree, p):
        """In how many of six directions the first surface met is seen from its back: 6 inside a closed body, most
        under an open shell, few outside (a posed skin folds at the joints: one face's back proves nothing)."""
        n = 0
        for d in AXES:
            loc, nor, idx, dist = tree.ray_cast(p, d, 0.6)
            if loc is not None and nor.dot(d) > 0:
                n += 1
        return n

    def short(p, least, trees, strap_tree=None):
        """The step that takes p `least` clear of the body and the jerkin (more where the strap passes under it).
        A point counts as under a surface only close behind it (30 mm for the body, 12 mm for the open jerkin)."""
        if strap_tree is not None and strap_tree.find_nearest(p, 0.016)[0] is not None:
            least += 0.0055
        best = Vector((0, 0, 0))
        for tree, deep in zip(trees, DEEP):
            loc, nor, idx, dist = tree.find_nearest(p)
            out = p - loc
            if dist < deep and out.dot(nor) < -0.7 * dist - 1e-9 and wrapped(tree, p) >= (5 if tree is trees[0] else 4):
                step = loc + nor * least - p
            elif dist < least:
                step = (out.normalized() if dist > 1e-6 else nor) * (least - dist)
            else:
                continue
            if step.length > best.length:
                best = step
        return best

    # points on the faces about 7 mm apart, as (face, barycentric share of each corner): a seam ridge or a fold of
    # the jerkin must not come up through a face between its corners
    spots = []
    for fi, f in enumerate(hf):
        a, b, c = (hv[i] for i in f)
        n = max(1, min(5, int(math.ceil(max((b - a).length, (c - a).length, (c - b).length) / 0.007))))
        for i in range(n + 1):
            for j in range(n + 1 - i):
                spots.append((fi, (1 - (i + j) / n, i / n, j / n)))

    def clear_spots(verts, least, trees, strap_tree=None):
        """Each spot of each face taken `least` clear, its corners sharing the step; returns the number moved."""
        moved = 0
        for fi, bary in spots:
            f = hf[fi]
            p = verts[f[0]] * bary[0] + verts[f[1]] * bary[1] + verts[f[2]] * bary[2]
            step = short(p, least, trees, strap_tree)
            if step.length > 1e-5:
                k = 1.0 / (bary[0] ** 2 + bary[1] ** 2 + bary[2] ** 2)
                for i, x in zip(f, bary):
                    if x > 0:
                        verts[i] = verts[i] + step * (x * k)
                moved += 1
        return moved

    def lift(verts, least, rounds=12, most=0.035):
        start = [p.copy() for p in verts]
        trees = [l.tree for l in solids]
        for _ in range(rounds):
            moved = clear_spots(verts, least, trees, stree)
            for i, p in enumerate(verts):
                d = p - start[i]
                if d.length > most:
                    verts[i] = start[i] + d * (most / d.length)
            if not moved:
                break
        return sum(1 for a, b in zip(start, verts) if (a - b).length > 1e-5), max((a - b).length for a, b in zip(start, verts)) * 1000
    log("rest clearance: %d vertices moved, at most %.1f mm" % lift(hv, HOOD_CLEAR))

    # ---- skinning
    def weight(p):
        # the collar takes the weights of the body it rests on; the hood proper rides on the head
        loc, nor, w, dist = skin.near(p)
        hw = smooth01((p.z - 1.575) / 0.05)
        return rigmod.blend_weights([(w, 1 - hw), ({"head": 1.0}, hw)]) if hw > 0 else w

    wts = [weight(p) for p in hv]

    # ---- fitted in the poses. Weights first: where the body or the jerkin comes up through the cloth in a pose
    # (a raised shoulder under the collar, the chin on the knot), the cloth there takes a share of the weights of
    # what pushes it, so it is carried along. Then the shape: what still passes through is moved clear in the pose
    # and the step carried back to the rest shape; the drawing hand presses its place into the collar.
    R, B = K.R, K.B
    fit_poses = [posemod.headturn(R, y, p) for y, p in ((70, 0), (-70, 0), (0, 40), (0, -40), (70, 40), (-70, 40), (70, -40), (-70, -40))]
    fit_poses += [posemod.armraise(R, True), posemod.armraise(R, False), posemod.bowdraw(R, B), posemod.reload(R, B), posemod.cross(R, B),
                  posemod.lunge(R, B), posemod.guard(R, B)]
    hands = Lay(HOOD_HANDS)
    # in the poses the cloth is kept clear of the trunk and the upper arms; the forearms and hands press it instead
    trunk = Mesh("trunk")
    trunk.verts, trunk.wts, trunk.vtag = body.verts, body.wts, body.vtag
    for f, t in zip(body.faces, body.tags):
        if not (t and (t[0] == "finger" or (t[0] == "arm" and t[2] >= AI["elbow"]))):
            trunk.f(f, (0.5, 0.4, 0.3), SKIN, t)
    fit_solids = [Lay([trunk])] + solids[1:]

    # the collar's weights chosen among those of the body a little way round the spot it rests on: for each vertex
    # the choice that leaves it least under the trunk and the jerkin over the arm poses (the skin folds at the
    # shoulder, and cloth standing over the fold is otherwise run through by the part that swings up beside it)
    if HOOD_WPICK:
        arm_poses = fit_poses[8:]
        posed_trees = []
        for P in arm_poses:
            mats = P.matrices()
            posed_trees.append((mats, [BVHTree.FromPolygons(posemod.skin(l.verts, l.wts, mats), l.tris) for l in fit_solids]))
        shifts = [Vector(v) * HOOD_WPICK for v in ((0, 0, 0), (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, -1), (0, 0, 1))]
        changed = 0
        gain = 0.0
        faces_of = {}
        for f in hf:
            for i in f:
                faces_of.setdefault(i, []).append(f)

        def place(mats, i, w=None):
            q = Vector((0, 0, 0))
            for b, x in (w or wts[i]).items():
                q += (mats[b] @ hv[i]) * x
            return q
        for sweep in range(HOOD_WPICK_SWEEPS):
            for i, p in enumerate(hv):
                if p.z > 1.56:
                    continue
                others = [[place(mats, j) for f in faces_of[i] for j in f if j != i] for mats, trees in posed_trees]
                best = None
                for k, d in enumerate(shifts):
                    w = wts[i] if k == 0 else weight(p + d)
                    cost = 0.0
                    for (mats, trees), oth in zip(posed_trees, others):
                        q = place(mats, i, w)
                        cost += short(q, 0.006, trees).length
                        for n in range(0, len(oth), 2):        # the middle of each face round it and of its two edges there
                            a, b = oth[n], oth[n + 1]
                            for s in ((q + a + b) / 3, (q + a) / 2):
                                cost += short(s, 0.004, trees).length
                    if k == 0:
                        first = cost
                    if best is None or cost < best[0] - 0.0005:
                        best = (cost, k, w)
                if best[1] != 0:
                    wts[i] = best[2]
                    changed += 1
                    gain += first - best[0]
        log("weights picked afresh for %d collar vertices; their summed depth under the body over the arm poses fell by %.0f mm" % (changed, gain * 1000))

    rest0 = [p.copy() for p in hv]
    for rnd in range(HOOD_FIT_ROUNDS):
        worst = []
        for P in fit_poses:
            mats = P.matrices()
            inv = []
            for w in wts:
                m3 = Matrix(((0, 0, 0), (0, 0, 0), (0, 0, 0)))
                for b, x in w.items():
                    m3 = m3 + mats[b].to_3x3() * x
                inv.append(m3.inverted_safe())
            pv = posemod.skin(hv, wts, mats)
            trees = [BVHTree.FromPolygons(posemod.skin(l.verts, l.wts, mats), l.tris) for l in fit_solids]
            htree = BVHTree.FromPolygons(posemod.skin(hands.verts, hands.wts, mats), hands.tris)
            start = [p.copy() for p in pv]
            # the hand presses the cloth flat: each spot inside the hand goes down onto what lies under it
            for fi, bary in spots:
                f = hf[fi]
                p = pv[f[0]] * bary[0] + pv[f[1]] * bary[1] + pv[f[2]] * bary[2]
                loc, nor, idx, dist = htree.find_nearest(p, 0.03)
                if loc is None or not (dist < 0.004 or ((p - loc).dot(nor) < 0 and wrapped(htree, p) >= 4)):
                    continue
                best = None        # the jerkin or the neck under it (the trunk here is the body without its forearms and hands)
                for tree in trees[:2]:
                    loc, nor, idx, dist = tree.find_nearest(p, 0.05)
                    if loc is not None and (p - loc).dot(nor) > 0 and (best is None or dist < best[1]):
                        best = (loc + nor * 0.0042, dist)
                if best is None or best[1] <= 0.0045:
                    continue
                k = 1.0 / (bary[0] ** 2 + bary[1] ** 2 + bary[2] ** 2)
                for i, x in zip(f, bary):
                    if x > 0:
                        pv[i] = pv[i] + (best[0] - p) * (x * k)
            for _ in range(3):
                if not clear_spots(pv, 0.0035, trees):
                    break
            acc = [a - b for a, b in zip(pv, start)]
            big = max(a.length for a in acc)
            worst.append("%s %.0f" % (P.name.replace("head ", "").replace(" pitch ", "/"), big * 1000))
            for i, a in enumerate(acc):
                if a.length > 1e-5:
                    if a.length > HOOD_FIT_STEP:
                        a = a * (HOOD_FIT_STEP / a.length)
                    d = hv[i] + inv[i] @ a - rest0[i]
                    if d.length > HOOD_FIT_MOST:
                        d = d * (HOOD_FIT_MOST / d.length)
                    hv[i] = rest0[i] + d
        log("pose fit round %d, largest step per pose in mm: %s" % (rnd + 1, ", ".join(worst)))
    # the dents eased into the cloth round them
    d = [a - b for a, b in zip(hv, rest0)]
    for _ in range(2 if HOOD_FIT_ROUNDS else 0):
        d = [d[i] if d[i].length > 1e-5 else vmean(d[j] for j in around[i]) * 0.6 for i in range(len(hv))]
    hv = [b + x for b, x in zip(rest0, d)]
    log("pose fit moved %d vertices, at most %.1f mm" % (sum(1 for x in d if x.length > 1e-5), max(x.length for x in d) * 1000))
    part_lining(hv, 0.001)
    log("rest clearance after the fit: %d vertices moved, at most %.1f mm" % lift(hv, HOOD_CLEAR))

    # ---- the mesh: wool outside, the darker lining, folds a little shaded
    m = Mesh("HoodCowl")
    hood_tree = BVHTree.FromPolygons(hv, hf)
    ids = [m.v(p, w, ("hood",)) for p, w in zip(hv, wts)]
    lining = mul(LINEN, HOOD_LINING)
    for f, inner in zip(hf, is_lining):
        n = tri_normal(hv, f)
        cen = (hv[f[0]] + hv[f[1]] + hv[f[2]]) / 3
        own = hood_tree.ray_cast(cen + n * 0.001, n, 0.05)
        if inner:
            col = lining
        elif own[0] is not None:
            col = mul(LINEN, 0.84)
        else:
            col = LINEN if cen.z > 1.50 else mul(LINEN, 0.93)
        m.f(tuple(ids[i] for i in f), jitter(col, rng, 0.10), CLOTH, ("hood", "lining" if inner else "wool"))
    # where the collapse left the lining alone in a crease of the crown, its back is given a wool face: the
    # outside never shows the lining, nor a hole
    back, patch = {}, []
    for f, inner in zip(hf, is_lining):
        if not inner:
            continue
        n = tri_normal(hv, f)
        cen = (hv[f[0]] + hv[f[1]] + hv[f[2]]) / 3
        spots = [cen] + [hv[i].lerp(cen, 0.25) for i in f]
        if any(hood_tree.ray_cast(q - n * 0.0008, -n, 0.06)[0] is None and skin.tree.ray_cast(q - n * 0.0008, -n, 0.06)[0] is None for q in spots):
            patch.append(f)
            for i in f:
                back.setdefault(i, []).append(n)
    # welded to the wool round the patch; only the vertices the lining has to itself get a wool twin
    bid = {i: ids[i] if i in outer_v else m.v(hv[i] - vmean(ns).normalized() * 0.0025, wts[i], ("hood",)) for i, ns in back.items()}
    patch = [f for f in patch if not all(i in outer_v for i in f)]
    for f in patch:
        m.f((bid[f[0]], bid[f[2]], bid[f[1]]), jitter(LINEN, rng, 0.10), CLOTH, ("hood", "wool"))
    log("lining faces backed with wool: %d" % len(patch))
    pin = Mesh("clasp")
    if cf:
        cv = [p + (hv[knot] - at_knot) for p in cv]
        cc = vmean(cv)
        # smaller than supplied and a little lower: the chin comes down to here when the head is bowed
        cv = [cc + (p - cc) * HOOD_CLASP + Vector((0, 0, -0.008)) for p in cv]
        cc = vmean(cv)
        loc, nor, idx, dist = hood_tree.find_nearest(cc)
        n = tri_normal(hv, hf[idx])
        w = wts[min(range(len(hv)), key=lambda i: (hv[i] - cc).length_squared)]
        deep = min((p - loc).dot(n) for p in cv)
        rise = n * max(0.0, 0.001 - deep) if deep > -0.02 else Vector((0, 0, 0))        # the clasp stands on the knot, not in it
        cid = [pin.v(p + rise, w, ("clasp",)) for p in cv]
        for f in cf:
            pin.f(tuple(cid[i] for i in f), jitter(BRASS, rng, 0.10), METAL, ("clasp",), inside=cc)
    top = [p for p in hv if p.z > 1.70 and p.y < 0.10]
    air = sorted(skin.tree.find_nearest(p)[3] for p in top)
    log("lining faces %d of %d; lowest %.3f, top %.3f, width %.3f, depth %.3f..%.3f; air over the skull median %.0f mm, most %.0f mm" % (
        sum(is_lining), len(hf), min(p.z for p in hv), max(p.z for p in hv), max(p.x for p in hv) - min(p.x for p in hv),
        min(p.y for p in hv), max(p.y for p in hv), air[len(air) // 2] * 1000, air[-1] * 1000))
    return [m, pin]


# ---------------------------------------------------------------------------------------------------- quiver

def quiver(K):
    """Back quiver, rigid on the upper-back bone, mouth over the right shoulder; brought up to 5 mm from the clothes.
    Stitched down its length, banded at the mouth, the middle and the foot; sixteen arrows with three vanes each."""
    body, rng = K.body, K.rng
    bone = dominant(body, picked_verts(body, core("chest", "acromion", {4, 5, 6, 7})))
    w = {bone: 1.0}
    tree = K.dressed_tree()

    def build(yt, yb, full=True):
        m = Mesh("QuiverBack")
        top, bot = Vector((0.165, yt, 1.495)), Vector((-0.075, yb, 1.085))
        ax = (top - bot).normalized()
        u = Vector((0, 1, 0)) - ax * ax.y
        u.normalize()
        v = ax.cross(u)
        NS = 10

        def ring(c, r, n=NS, ph=0.0):
            return [c + (u * math.cos(ph + 2 * math.pi * i / n) + v * math.sin(ph + 2 * math.pi * i / n)) * r for i in range(n)]

        L = (top - bot).length
        dark = mul(LEATHER, 0.6)
        loft(m, [ring(bot - ax * 0.004, 0.022), ring(bot + ax * 0.02, 0.033), ring(bot + ax * (L * 0.25), 0.0362), ring(bot + ax * (L * 0.5), 0.038),
                 ring(bot + ax * (L * 0.76), 0.0408), ring(top - ax * 0.03, 0.043)],
             LEATHER, CLOTH, w, rng, cap_end=False, tag=("quiver",), amount=0.10)
        loft(m, [ring(top - ax * 0.032, 0.0455), ring(top - ax * 0.016, 0.0478), ring(top, 0.0462)], dark, CLOTH, w, rng, cap_start=False, cap_end=False, tag=("quiver", "rim"))
        loft(m, [ring(top, 0.0462), ring(top - ax * 0.004, 0.0425), ring(top - ax * 0.016, 0.004)], BLACK, CLOTH, w, rng, cap_start=False, cap_end=False, tag=("quiver", "mouth"))
        loft(m, [ring(bot + ax * (L * 0.56), 0.0405), ring(bot + ax * (L * 0.62), 0.0415)], dark, CLOTH, w, rng, cap_start=False, cap_end=False, tag=("quiver", "band"))
        loft(m, [ring(bot + ax * 0.012, 0.0318), ring(bot + ax * 0.048, 0.0362)], dark, CLOTH, w, rng, cap_start=False, cap_end=False, tag=("quiver", "band"))
        if not full:
            return m
        # the seam down the outer side, with its stitches
        rad = lambda s: lerp_table([(0.02, 0.033), (L * 0.25, 0.0362), (L * 0.5, 0.038), (L * 0.76, 0.0408), (L - 0.03, 0.043)], s)
        out_d = (-u + v * 0.35).normalized()
        side = ax.cross(out_d)
        ss = [0.055 + (L - 0.095) * i / 9 for i in range(10)]
        prev = None
        for s in ss:
            if L * 0.55 < s < L * 0.63:
                s = L * 0.55 if s < L * 0.59 else L * 0.63
            c = bot + ax * s + out_d * rad(s)
            cur = [m.v(c + side * a + out_d * b, w, ("quiver", "seam")) for a, b in ((-0.0045, 0.0002), (0, 0.0028), (0.0045, 0.0002))]
            if prev:
                for j in (0, 1):
                    m.f((prev[j], prev[j + 1], cur[j + 1], cur[j]), jitter(dark, rng, 0.08), CLOTH, ("quiver", "seam"), inside=bot + ax * s)
            prev = cur
        for i in range(13):
            s = 0.07 + (L - 0.13) * i / 12
            if L * 0.54 < s < L * 0.64:
                continue
            c = bot + ax * s + out_d * (rad(s) + 0.0031)
            box(m, c, (side, ax, out_d), (0.0062, 0.0011, 0.0006), CORD, CLOTH, w, rng, tag=("quiver", "seam"))
        # arrows: shaft, thread bindings, three vanes, a horn nock
        spots = [(0.0, 0.0)] + [(0.013 * math.cos(a), 0.013 * math.sin(a)) for a in (0.4, 2.0, 3.6, 5.2)] + \
                [(0.0275 * math.cos(a), 0.0275 * math.sin(a)) for a in (i * 2 * math.pi / 11 + 0.2 for i in range(11))]
        arng = random.Random(41)
        for n, (du, dv) in enumerate(spots):
            base = top - ax * 0.10 + u * du * 0.55 + v * dv * 0.55
            lu, lv = du * 1.5, dv * 1.5
            if lu > 0:
                lu *= 0.3        # hardly towards the back of the head
            if lv > 0:
                lv *= 0.45
            d = (ax + u * lu + v * lv).normalized()
            tip = base + d * (0.236 + arng.uniform(0.0, 0.034))
            a_u = (u - d * u.dot(d)).normalized()
            a_v = d.cross(a_u)
            ph = arng.uniform(0, 2.0)
            tri = lambda c, r: [c + (a_u * math.cos(ph + 2 * math.pi * i / 3) + a_v * math.sin(ph + 2 * math.pi * i / 3)) * r for i in range(3)]
            f0, f1 = tip - d * 0.098, tip - d * 0.020
            thread = mul(OXBLOOD, 1.5) if n % 3 else mul(LINEN, 1.3)
            for (p0, p1, c) in ((base, f0 - d * 0.012, WOOD), (f0 - d * 0.012, f0, thread), (f0, f1, mul(WOOD, 0.9)), (f1, f1 + d * 0.006, thread),
                                (f1 + d * 0.006, tip, mul(FEATHER, 0.55))):
                loft(m, [tri(p0, 0.0042), tri(p1, 0.0042)], c, CLOTH, w, rng, cap_start=False, cap_end=p1 is tip, tag=("arrow",))
            vane = jitter(FEATHER if n % 2 else mul(OXBLOOD, 1.6), rng, 0.10)
            for i in range(3):
                r = a_u * math.cos(ph + 2 * math.pi * (i + 0.5) / 3) + a_v * math.sin(ph + 2 * math.pi * (i + 0.5) / 3)
                q = [m.v(p, w, ("arrow",)) for p in (f0 + r * 0.003, f1 + r * 0.003, f1 + r * 0.0125, f0.lerp(f1, 0.72) + r * 0.0165, f0.lerp(f1, 0.22) + r * 0.014)]
                m.f(q, vane, CLOTH, ("arrow", "fletch"))
                m.f(tuple(reversed(q)), jitter(vane, rng, 0.06), CLOTH, ("arrow", "fletch"))
        return m

    def near(m):
        tris = [t[:3] for t in m.triangles() if m.tags[t[3]] and m.tags[t[3]][0] == "quiver"]        # the leather, not the arrows
        return min((tree.find_nearest(p, 0.3)[3] or 0.3) for p in posemod.surface_samples(m.verts, tris, 0.015))

    yt = yb = -0.30
    while near(build(yt + 0.002, yb + 0.002, False)) >= 0.005:      # both ends up to the clothes
        yt += 0.002
        yb += 0.002
    while yb < yt + 0.09 and near(build(yt, yb + 0.002, False)) >= 0.005:      # then the foot of the quiver in to the back
        yb += 0.002
    while yt < yb + 0.09 and near(build(yt + 0.002, yb, False)) >= 0.005:      # and the mouth
        yt += 0.002
    m = build(yt, yb)
    K.B.info["quiver_gap"] = near(build(yt, yb, False))
    return m


def baldric(K, m, lay):
    """The quiver's strap: a band round the trunk from the top of the right shoulder across the chest to the left hip
    and up the back, laid 3 mm over the jerkin, under the hood's cowl, and skinned like the clothes under it (the
    weights of the garment face each vertex lies on, so it stays on that face in every pose)."""
    tree = lay.tree
    hi, lo = Vector((0.190, 0, 1.44)), Vector((-0.165, 0, 1.085))
    d = (lo - hi).normalized()
    nrm = Vector((-d.z, 0, d.x))
    c = (hi + lo) / 2
    rows = []
    N = 128
    for i in range(N):
        a = 2 * math.pi * i / N
        r = d * math.cos(a) + Vector((0, 1, 0)) * math.sin(a)
        pair = []
        for side in (-1, 0, 1):
            o = c + nrm * (0.014 * side)
            hit = tree.ray_cast(o + r * 0.7, -r, 0.7)
            if hit[0] is None:
                pair = None
                break
            p = hit[0] + r * 0.004
            for _ in range(12):       # out until the strap lies 5 mm clear of everything under it
                loc, nor, _i, dist = tree.find_nearest(p)
                # higher over the front of the right shoulder, where the arm folds the jerkin when it is raised
                if dist >= 0.0036 + 0.0024 * max(0.0, min(1.0, (p.z - 1.385) / 0.04)) * max(0.0, min(1.0, (p.y + 0.01) / 0.04)):
                    break
                p = p + r * 0.001
            pair.append((p, lay.weights(hit[2], hit[0])))
        if pair:
            rows.append((a, r, pair))
    col = mul(LEATHER, 0.55)
    ids = [[m.v(p, w, ("quiver", "strap")) for p, w in pair] for a, r, pair in rows]
    for i in range(len(ids)):
        a, b = ids[i], ids[(i + 1) % len(ids)]
        for q in (0, 1):
            m.f((a[q], a[q + 1], b[q + 1], b[q]), jitter(col, K.rng, 0.10), CLOTH, ("quiver", "strap"), inside=c)
    return [(a, r, [p for p, on in pair], m.wts[ids[i][1]]) for i, (a, r, pair) in enumerate(rows)]


def strap_details(K, m, rows):
    """The strap's buckle and keeper on the front of the chest, below the lacing."""
    rng = K.rng

    def at(deg):
        i = min(range(len(rows)), key=lambda k: abs(math.degrees(rows[k][0]) - deg))
        a, r, ps, w = rows[i]
        tan = (rows[(i + 1) % len(rows)][2][1] - rows[i - 1][2][1]).normalized()
        across = (ps[2] - ps[0]).normalized()
        out = tan.cross(across).normalized()
        if out.dot(r) < 0:
            out = -out
        return ps[1], tan, across, out, w

    p, tan, across, out, w = at(52)
    buckle(m, p + out * 0.0032, tan, across, out, 0.0150, 0.0185, 0.0027, 0.0024, BRASS, w, rng, tag=("quiver", "buckle"))
    p, tan, across, out, w = at(40)
    box(m, p + out * 0.0022, (tan, across, out), (0.0038, 0.0162, 0.0022), mul(LEATHER, 0.42), CLOTH, w, rng, tag=("quiver", "keeper"))
    for deg in (63, 68, 73):
        p, tan, across, out, w = at(deg)
        box(m, p + out * 0.0004, (tan, across, out), (0.0018, 0.0018, 0.0004), SLIT, CLOTH, w, rng, tag=("quiver", "hole"))
