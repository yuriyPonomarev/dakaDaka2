"""Warrior garments over the low-poly body (split from outfits.py, 6 Dec 2026, so each class has one owner).

Shared helpers, colours and the build driver stay in outfits.py.
"""
import math
import random

from mathutils import Vector
from mathutils.bvhtree import BVHTree

import pose as posemod
import rig as rigmod
import hands
import outfits
from body import CI, AI, LI, NC, cdir
from lpmesh import Mesh, Stack, shell, loft, box, jitter, dominant, mean_weights, fit_clear, picked_verts, mirrored, METAL, CLOTH, SKIN
from outfits import (STEEL, MAIL, LEATHER, LINEN, BLACK, BRASS, OXBLOOD, WOOL, QUILT, WOOD, FEATHER, SLIT, SIDES, mul, core, limb,
                     fingers, foot, either, mcols, underarm, kneeback, leg_gap, Kit, glove_shells, boot_shell, belt_parts)

# ---------------------------------------------------------------------------------------------------- detail helpers

RIVET = mul(STEEL, 0.6)          # dark iron rivet heads on bright plate
EDGE = mul(STEEL, 1.1)           # rolled / turned plate edges catch the light
BONE = (0.25, 0.235, 0.20)       # dull undyed cloth of the tabard's charge
STRAP = mul(LEATHER, 0.42)


class Surf:
    """Rest-pose surface of some meshes: a ray hit gives the point, the outward normal and the skin weights there
    (barycentric blend of the hit triangle's vertices), so a small piece laid on it moves with it."""

    def __init__(self, *meshes):
        self.m = Mesh("surf")
        for x in meshes:
            self.m.add(x)
        self.tris = [t[:3] for t in self.m.triangles()]
        self.tree = BVHTree.FromPolygons(self.m.verts, self.tris)

    def weights(self, idx, loc):
        tri = self.tris[idx]
        a, b, c = (self.m.verts[i] for i in tri)
        v0, v1, v2 = b - a, c - a, loc - a
        d00, d01, d11, d20, d21 = v0.dot(v0), v0.dot(v1), v1.dot(v1), v2.dot(v0), v2.dot(v1)
        den = d00 * d11 - d01 * d01
        if abs(den) < 1e-18:
            return self.m.wts[tri[0]]
        vv = (d11 * d20 - d01 * d21) / den
        ww = (d00 * d21 - d01 * d20) / den
        bary = (max(0.0, 1 - vv - ww), max(0.0, vv), max(0.0, ww))
        return rigmod.blend_weights([(self.m.wts[i], f) for i, f in zip(tri, bary) if f > 1e-5])

    def ray(self, origin, direction, dist=0.6):
        d = Vector(direction).normalized()
        loc, nor, idx, _ = self.tree.ray_cast(Vector(origin), d, dist)
        if loc is None:
            return None
        if nor.dot(d) > 0:
            nor = -nor
        return loc, nor, self.weights(idx, loc)


def rivet(out, p, n, w, col=RIVET, r=0.0045, h=0.003, sides=5, kind=METAL):
    """A small faceted boss: `sides` triangles from a ring sunk into the plate to an apex h above it."""
    n = Vector(n).normalized()
    t = n.orthogonal().normalized()
    b = n.cross(t)
    apex = out.v(p + n * h, w)
    ring = [out.v(p + (t * math.cos(2 * math.pi * i / sides) + b * math.sin(2 * math.pi * i / sides)) * r - n * 0.0005, w) for i in range(sides)]
    for i in range(sides):
        out.f((ring[i], ring[(i + 1) % sides], apex), mul(col, 1.0 + 0.12 * ((i % 2) - 0.5)), kind, ("rivet",), inside=p - n * 0.02)


def ribbon(out, sections, w, col, kind, rng, inside, closed=False, amount=0.06, tag=("trim",)):
    """Quads between consecutive cross-sections (lists of points of one length). `inside`: a point or one per section."""
    ids = [[out.v(p, w[i] if isinstance(w, list) else w) for p in sec] for i, sec in enumerate(sections)]
    n = len(ids)
    for i in range(n if closed else n - 1):
        a, b = ids[i], ids[(i + 1) % n]
        ins = (inside[i] + inside[(i + 1) % n]) / 2 if isinstance(inside, list) else inside
        for k in range(len(a) - 1):
            out.f((a[k], b[k], b[k + 1], a[k + 1]), jitter(col, rng, amount), kind, tag, inside=ins)
    return ids


class Det:
    """Detail laid on garments in body-vertex coordinates: a point is a body vertex pushed out along its offset
    direction to a garment's height there, so it sits on that garment and moves with it."""

    def __init__(self, K):
        self.K, self.body, self.B = K, K.body, K.B
        self.mid, self.cen = {}, {}
        for vi, ps in getattr(self.body, "parents", {}).items():
            (self.mid if len(ps) == 2 else self.cen)[frozenset(ps)] = vi
        self.un = [n.normalized() for n in K.N]
        self._lvl = {}

    # ---- vertex paths over the refined body
    def path(self, vis, closed=False):
        """Original vertices in order, with the refined vertex between each pair."""
        out, n = [], len(vis)
        for i in range(n if closed else n - 1):
            a, b = vis[i], vis[(i + 1) % n]
            out.append(a)
            m = self.mid.get(frozenset((a, b)))
            if m is not None:
                out.append(m)
        if not closed:
            out.append(vis[-1])
        return out

    def between(self, A, Bv, closed=False):
        """The refined vertices half way between two rows of original vertices (aligned with path())."""
        out, n = [], len(A)
        for i in range(n):
            out.append(self.mid[frozenset((A[i], Bv[i]))])
            if closed or i + 1 < n:
                j = (i + 1) % n
                out.append(self.cen[frozenset((A[i], A[j], Bv[j], Bv[i]))])
        return out

    def cring(self, i, ks):
        return self.path([self.B.core[(CI[i] if isinstance(i, str) else i, k % NC)] for k in ks])

    def chalf(self, i0, i1, ks):
        return self.between([self.B.core[(CI[i0], k % NC)] for k in ks], [self.B.core[(CI[i1], k % NC)] for k in ks])

    def ring(self, kind, s, level, js, closed=False):
        """Limb ring at a half-row level (2 * row: an original ring, odd: the refined ring between two)."""
        rows = (self.B.arm if kind == "arm" else self.B.leg)[s]
        if level % 2 == 0:
            return self.path([rows[level // 2][j % 8] for j in js], closed)
        return self.between([rows[level // 2][j % 8] for j in js], [rows[level // 2 + 1][j % 8] for j in js], closed)

    def level(self, vi):
        """Half-row index of an arm or leg vertex along its limb (ring 0 = 0)."""
        if vi not in self._lvl:
            ps = getattr(self.body, "parents", {}).get(vi)
            if ps:
                self._lvl[vi] = sum(self.level(p) for p in ps) / len(ps)
            else:
                t = self.body.vtag[vi]
                self._lvl[vi] = 2.0 * t[2] if t and t[0] in ("arm", "leg") else 0.0
        return self._lvl[vi]

    # ---- points on a garment
    def G(self, g, vi, extra=0.0):
        return self.body.verts[vi] + self.K.N[vi] * (g.offs[vi] + extra)

    def GW(self, g, items, extra=0.0):
        """Blend of garment points [(body vertex, factor)]: position, outward normal, weights."""
        p, n = Vector((0, 0, 0)), Vector((0, 0, 0))
        for vi, f in items:
            p += self.G(g, vi, extra) * f
            n += self.un[vi] * f
        return p, n.normalized(), rigmod.blend_weights([(g.wsrc[vi], f) for vi, f in items if f > 1e-6])

    def edge(self, g, a, b, t, extra=0.0):
        """Point at t along the body edge a-b, through the refined vertex between them."""
        m = self.mid.get(frozenset((a, b)))
        if m is None:
            return self.GW(g, [(a, 1 - t), (b, t)], extra)
        return self.GW(g, [(a, 1 - 2 * t), (m, 2 * t)], extra) if t < 0.5 else self.GW(g, [(m, 2 - 2 * t), (b, 2 * t - 1)], extra)

    def quad(self, g, a, b, c, d, u, v, extra=0.0):
        """Point of the body quad a-b-c-d (a-b along u at v = 0, d-c at v = 1), through its refined vertices."""
        ms = [self.mid.get(frozenset(e)) for e in ((a, b), (b, c), (c, d), (d, a))]
        cen = self.cen.get(frozenset((a, b, c, d)))
        if cen is None or None in ms:
            return self.GW(g, [(a, (1 - u) * (1 - v)), (b, u * (1 - v)), (c, u * v), (d, (1 - u) * v)], extra)
        grid = [[a, ms[0], b], [ms[3], cen, ms[1]], [d, ms[2], c]]
        i, j = (0 if u < 0.5 else 1), (0 if v < 0.5 else 1)
        uu, vv = u * 2 - i, v * 2 - j
        return self.GW(g, [(grid[j][i], (1 - uu) * (1 - vv)), (grid[j][i + 1], uu * (1 - vv)), (grid[j + 1][i + 1], uu * vv), (grid[j + 1][i], (1 - uu) * vv)], extra)

    # ---- pieces
    def plate(self, name, faces, off, col, kind=METAL, weight=None, amount=0.08, lipdepth=None):
        """Like lpmesh.shell, over chosen body faces (indices), at absolute heights off(vertex). lipdepth: the border
        folds in no deeper than this (for a lame whose edge lies on the next plate)."""
        K, body = self.K, self.body
        m = Mesh(name)
        m.offs, m.wsrc = {}, {}
        remap = {}

        def vert(vi, d):
            key = (vi, round(d, 5))
            if key not in remap:
                remap[key] = m.v(body.verts[vi] + K.N[vi] * d, m.wsrc[vi], body.vtag[vi])
            return remap[key]

        for fi in faces:
            f = body.faces[fi]
            for vi in f:
                if vi not in m.offs:
                    m.offs[vi] = off(vi)
                    m.wsrc[vi] = weight if weight is not None else K.stack.weights(vi)
            m.f([vert(vi, m.offs[vi]) for vi in f], jitter(col, K.rng, amount), kind, body.tags[fi])
        back = {v: k for k, v in remap.items()}
        c = m.cols[0]
        for a, b in m.boundary_edges():
            va, vb = back[a][0], back[b][0]
            ha, hb = (max(0.003, K.stack.height(x) + 0.002) for x in (va, vb))
            if lipdepth is not None:
                ha, hb = max(ha, m.offs[va] - lipdepth), max(hb, m.offs[vb] - lipdepth)
            la, lb = vert(va, min(m.offs[va], ha)), vert(vb, min(m.offs[vb], hb))
            m.f((b, a, la, lb), jitter(c, K.rng, amount * 0.5), kind, ("lip",))
        return m

    def bead(self, out, g, edge, inner, col=EDGE, kind=METAL, h=0.004, back=0.007, crest=-0.002, fwd=0.002, closed=False, extra=0.0):
        """Rolled edge: a raised bead along a garment's border. `edge` are the border's body vertices, `inner` the
        next vertices inwards (same order). Two quads per segment: up from the plate to the crest, down over the edge."""
        rows = []
        for e, q in zip(edge, inner):
            p, pq = self.G(g, e, extra), self.G(g, q, extra)
            d = (p - pq).normalized()
            n = self.un[e]
            n = (n - d * n.dot(d)).normalized()
            w = g.wsrc[e]
            rows.append((out.v(p - d * back + n * 0.0006, w), out.v(p + d * crest + n * h, w), out.v(p + d * fwd - n * 0.0006, w), p - n * 0.03))
        n = len(rows)
        for i in range(n if closed else n - 1):
            r0, r1 = rows[i], rows[(i + 1) % n]
            ins = (r0[3] + r1[3]) / 2
            out.f((r0[0], r1[0], r1[1], r0[1]), jitter(col, self.K.rng, 0.05), kind, ("bead",), inside=ins)
            out.f((r0[1], r1[1], r1[2], r0[2]), jitter(mul(col, 0.9), self.K.rng, 0.05), kind, ("bead",), inside=ins)

    def strap(self, out, g, ring, above, below, hw, col, kind=CLOTH, lift=0.0022, closed=True):
        """A band lying round a garment along a ring of its vertices, hw wide to each side."""
        secs, ws, ins = [], [], []
        for r, a, b in zip(ring, above, below):
            p, n = self.G(g, r), self.un[r]
            secs.append([p + (self.G(g, a) - p).normalized() * hw + n * lift, p + (self.G(g, b) - p).normalized() * hw + n * lift])
            ws.append(g.wsrc[r])
            ins.append(p - n * 0.03)
        return ribbon(out, secs, ws, col, kind, self.K.rng, ins, closed, tag=("strap",))


def fan(out, surf, origin, n, u, ra, rb, w, col, rng, lobes=6, lift=(0.0045, 0.0075, 0.0105), sink=0.003):
    """Fluted wing of a couter or poleyn: a scalloped shell centred on the joint's axis, fitted to the surface
    under it (rays along -n from the plane through `origin`), rigid on one bone."""
    n, u = Vector(n).normalized(), Vector(u)
    u = (u - n * u.dot(n)).normalized()
    v = n.cross(u)
    ring_pts = [(0.0, 0.0)] + [(ra * math.cos(math.pi * i / lobes), rb * math.sin(math.pi * i / lobes)) for i in range(2 * lobes)]
    hs = []
    for du, dv in ring_pts:
        hit = surf.ray(origin + u * du + v * dv, -n)
        if hit:
            hs.append((hit[0] - origin).dot(n))
    h0 = max(hs)        # the wing turns about the joint's axis with the forearm / shin: it must clear everything it can sweep over

    def pt(du, dv, l):
        return origin + u * du + v * dv + n * (h0 + l)

    c = out.v(pt(0, 0, lift[2]), w)
    r1 = [out.v(pt(ra * 0.55 * math.cos(2 * math.pi * i / lobes), rb * 0.55 * math.sin(2 * math.pi * i / lobes), lift[1]), w) for i in range(lobes)]
    r2 = []
    for i in range(2 * lobes):
        a = math.pi * i / lobes
        k = 1.0 if i % 2 == 0 else 0.92
        r2.append(out.v(pt(ra * k * math.cos(a), rb * k * math.sin(a), lift[0] + (0.002 if i % 2 == 0 else 0.0)), w))
    ins = origin + n * (h0 - 0.05)
    for i in range(lobes):
        j = (i + 1) % lobes
        out.f((c, r1[i], r1[j]), jitter(col, rng, 0.07), METAL, ("fan",), inside=ins)
        out.f((r1[i], r2[2 * i], r2[2 * i + 1]), jitter(col, rng, 0.05), METAL, ("fan",), inside=ins)
        out.f((r1[i], r2[2 * i + 1], r1[j]), jitter(mul(col, 0.95), rng, 0.05), METAL, ("fan",), inside=ins)
        out.f((r1[j], r2[2 * i + 1], r2[(2 * i + 2) % (2 * lobes)]), jitter(col, rng, 0.05), METAL, ("fan",), inside=ins)
    lipv = [out.v(out.verts[i] - n * sink, w) for i in r2]
    for i in range(2 * lobes):
        j = (i + 1) % (2 * lobes)
        out.f((r2[i], lipv[i], lipv[j], r2[j]), jitter(mul(col, 0.8), rng, 0.05), METAL, ("fan",), inside=ins)
    rivet(out, out.verts[c], n, w, BRASS, 0.005, 0.0035)
    return out


# ---------------------------------------------------------------------------------------------------- Warrior

def warrior(R, B):
    K = Kit(R, B, "Warrior")
    body = K.body
    D = Det(K)
    rng = K.rng
    X, Z = Vector((1, 0, 0)), Vector((0, 0, 1))

    def C(i, k):
        return B.core[(CI[i], k % NC)]

    # padded leg armour: quilted hose from the waist to the ankles
    legs = K.shell("LegArmorPadded", either(core("split", "belthi"), limb("leg", range(0, LI["anklehi"]))), lambda vi: leg_gap(K, vi),
                   lambda t: mul(QUILT, 1.0 if t[1 if t[0] == "core" else 2] % 2 else 0.86), CLOTH, amount=0.07)
    boots = [boot_shell(K, s, BLACK, "anklehi", 0.004) for s in SIDES]

    # sabatons: three lames over the instep and a toe cap, each lying over the one in front; they follow the boot
    for s in SIDES:
        for i in (4, 5, 6):
            boots.append(K.shell("sabaton%d%s" % (i, s), limb("foot", (i,), {2, 3, 4}, s), lambda vi, i=i: 0.0035 if K.tag(vi)[2] == i else 0.0068,
                                 mul(STEEL, 0.88 + 0.05 * (i % 2)), METAL, None, put=False))
        boots.append(K.shell("toecap" + s, either(limb("foot", (7,), {1, 2, 3, 4, 5}, s), lambda t, s=s: t == ("foot", s, 8, 0)),
                             lambda vi: 0.003 if K.tag(vi)[2] == 7 else 0.005, mul(STEEL, 0.95), METAL, None, put=False))
    for m in boots:
        for v in m.verts:
            v.z = max(v.z, -0.002)

    # mail hauberk: torso, collar, sleeves to below the elbow, a skirt to mid-thigh with a dagged hem
    mail = K.shell("mail", either(core("split", "neck1"), limb("leg", (0,), {0, 1, 2, 3, 4, 5}), limb("arm", range(0, AI["belowelbow"]))),
                   lambda vi: 0.004 if K.stack.height(vi) > 0 else (0.005 if underarm(K, vi) else 0.006), MAIL, METAL, amount=0.17)
    cuirass = [mail]
    dags = Mesh("mailhem")
    for s in SIDES:
        top, low = D.ring("leg", s, 2, range(0, 7)), D.ring("leg", s, 3, range(0, 7))
        for i in range(len(top) - 1):
            a, b, qa, qb = top[i], top[i + 1], low[i], low[i + 1]
            pa, pb = D.G(mail, a), D.G(mail, b)
            q = [body.verts[x] + K.N[x] * (K.stack.height(x) + 0.004) for x in (qa, qb)]
            tip = ((pa + pb) / 2).lerp((q[0] + q[1]) / 2, 0.72)
            wt = rigmod.blend_weights([(mail.wsrc[a], 0.14), (mail.wsrc[b], 0.14), (K.stack.weights(qa), 0.36), (K.stack.weights(qb), 0.36)])
            ids = (dags.v(pa, mail.wsrc[a]), dags.v(pb, mail.wsrc[b]), dags.v(tip, wt))
            dags.f(ids, jitter(mul(MAIL, 1.3), rng, 0.15), METAL, ("dag",), inside=(body.verts[a] + body.verts[qb]) / 2 - K.N[a] * 0.02)
    cuirass.append(dags)

    side_cols = {1, 2, 3, 4, 7, 8, 9, 10}
    breast_pick = either(core("ribs", "acromion", {11, 0, 5, 6}), core("ribs", "chest", side_cols))

    def breast_gap(vi):
        t = K.tag(vi)
        if t[1] == CI["ribs"]:
            return 0.018
        return 0.022 if (t[2] == 0 and CI["ribs"] < t[1] < CI["acromion"]) else 0.014

    breast = K.shell("breast", breast_pick, breast_gap, STEEL, METAL, K.piece(breast_pick), absolute=True)
    plack_pick = core("waist", "ribs")
    plack = K.shell("plackart", plack_pick, lambda vi: 0.011 if K.tag(vi)[1] == CI["ribs"] else 0.017, mul(STEEL, 0.93), METAL, K.piece(plack_pick), absolute=True, put=False)
    f1_pick = core("belthi", "waist")
    f1 = K.shell("fauld1", f1_pick, lambda vi: 0.012 if K.tag(vi)[1] == CI["waist"] else 0.019, STEEL, METAL, None, absolute=True, put=False)
    f2_pick = core("beltlo", "belthi")
    f2 = K.shell("fauld2", f2_pick, lambda vi: 0.014 if K.tag(vi)[1] == CI["belthi"] else 0.022, mul(STEEL, 0.93), METAL, None, absolute=True, put=False)
    # third fauld lame: over the hips at the sides, below the belt
    def f3_gap(vi):       # its side edges go under the edges of the tabard
        t = K.tag(vi)
        if t[1] == CI["beltlo"]:
            return 0.0145
        return 0.021 if t[2] in (3, 9) else 0.0095

    f3 = K.shell("fauld3", core("hip", "beltlo", {2, 3, 8, 9}), f3_gap, mul(STEEL, 0.98), METAL, None, absolute=True, put=False)
    for piece in (plack, f1, f2):
        K.stack.put(piece)
    cuirass += [breast, plack, f1, f2, f3]

    trim = Mesh("cuirasstrim")
    for sgn in (1, -1):
        ks = [2 * sgn, 3 * sgn, 4 * sgn]
        # turned edges where the plates show at the flanks: arm-hole edge of the breastplate, plackart, lowest fauld lame
        D.bead(trim, breast, D.cring("chest", ks), D.chalf("chestlo", "chest", ks), h=0.0045)
        D.bead(trim, plack, D.cring("waist", ks), D.chalf("waist", "ribs", ks))
        D.bead(trim, f3, D.cring("hip", ks), D.chalf("hip", "beltlo", ks))
        # arm-hole edges of the breast and back straps, beside the tabard
        rows4 = ("chest", "armpit", "shoulder", "acromion")
        for k, kin in ((1 * sgn, 0), (5 * sgn, 6)):
            edge = D.path([C(i, k) for i in rows4])
            inner = D.between([C(i, k) for i in rows4], [C(i, kin) for i in rows4])
            D.bead(trim, breast, edge, inner, h=0.005, back=-0.0006, crest=0.0035, fwd=0.008)
        for g, i0, i1, tv in ((breast, "chest", "chestlo", 0.3), (plack, "ribs", "waist", 0.3), (f1, "waist", "belthi", 0.5), (f3, "beltlo", "hip", 0.55)):
            for k0, tu in ((2, 0.55), (3, 0.0), (3, 0.45)):
                p, n, w = D.quad(g, C(i0, k0 * sgn), C(i0, (k0 + 1) * sgn), C(i1, (k0 + 1) * sgn), C(i1, k0 * sgn), tu, tv)
                rivet(trim, p, n, w)
    cuirass.append(trim)

    # spaulders: a cap that moves with the shoulder under it and three overlapping lames down the upper arm, each
    # with a turned lower edge and a rivet at each end
    pauldrons = []
    for s in SIDES:
        cols = {3, 4, 5, 6}
        js = range(3, 8)
        cap_pick = limb("arm", (0,), cols, s)

        def cap_gap(vi):
            t = K.tag(vi)
            return 0.022 if t[0] == "core" else 0.030

        cap = K.shell("spaulder" + s, cap_pick, cap_gap, STEEL, METAL, None, absolute=True, put=False)
        pauldrons.append(cap)
        K.stack.put(cap)
        det = Mesh("spauldertrim" + s)
        D.bead(det, cap, D.ring("arm", s, 2, js), D.ring("arm", s, 1, js), h=0.0045)
        mid_ring = D.ring("arm", s, 1, js)
        low_ring = D.ring("arm", s, 2, js)
        for i in (1, 4, 7):
            p, n, w = D.GW(cap, [(mid_ring[i], 0.6), (low_ring[i], 0.4)])
            rivet(det, p, n, w)
        arm_faces = [fi for fi, t in enumerate(body.tags) if t and t[0] == "arm" and t[1] == s and t[3] in cols]
        lame_w = K.piece(limb("arm", (1,), cols, s))
        # the two upper lames are one rigid piece's worth of weights (as the single lame before them); the third,
        # narrower one follows the sleeve under it
        for n_, (l0, g0, g1, tone, lc, lj) in enumerate(((2, 0.022, 0.0242, 0.90, cols, js), (3, 0.019, 0.0258, 0.96, cols, js),
                                                          (4, 0.019, 0.0245, 0.88, {3, 4, 5}, range(3, 7)))):
            faces = [fi for fi in arm_faces if body.tags[fi][3] in lc and all(l0 - 1e-6 <= D.level(v) <= l0 + 1 + 1e-6 for v in body.faces[fi])]
            lame = D.plate("lame%d%s" % (n_, s), faces, lambda vi, l0=l0, g0=g0, g1=g1: g0 + (g1 - g0) * (D.level(vi) - l0), mul(STEEL, tone), METAL,
                           lame_w if l0 < 4 else None, lipdepth=0.007)
            pauldrons.append(lame)
            K.stack.put(lame)
            e, q = D.ring("arm", s, l0 + 1, lj), D.ring("arm", s, l0, lj)
            D.bead(det, lame, e, q, h=0.004)
            for i in (1, len(e) - 2):
                p, n, w2 = D.GW(lame, [(e[i], 0.45), (q[i], 0.55)])
                rivet(det, p, n, w2)
        pauldrons.append(det)

    # tabard: front and back panels over the plates, with a ragged hem and a bone-coloured cross on chest and back
    tab_pick = either(core("hip", "chest", {10, 11, 0, 1, 4, 5, 6, 7}), core("chest", "acromion", {11, 0, 5, 6}))
    tabard = K.shell("TabardOxblood", tab_pick, 0.005, lambda t: mul(OXBLOOD, 0.78) if t[1] < CI["beltlo"] else OXBLOOD, CLOTH, amount=0.12)
    zhem = body.verts[C("hip", 0)].z
    for v in tabard.verts:
        if v.z < zhem + 0.012:
            a = math.atan2(v.x, v.y)
            v.z += max(0.0, 0.005 + 0.0055 * math.sin(7 * a + 1.3) + 0.0035 * math.sin(17 * a + 0.4))       # frayed: never longer than cut
    tsurf = Surf(tabard)
    charge = Mesh("charge")
    zc = (body.verts[C("waist", 0)].z + body.verts[C("chest", 0)].z) / 2 + 0.005
    for ydir in (1, -1):
        ids = {}

        def cv(x, z):
            key = (round(x, 4), round(z, 4))
            if key not in ids:
                hit = tsurf.ray((x, 0.6 * ydir, z), (0, -ydir, 0))
                ids[key] = charge.v(hit[0] + hit[1] * 0.0028, hit[2]) if hit else None
            return ids[key]

        def cq(pts):
            vs = [cv(x, zc + z) for x, z in pts]
            if all(v is not None for v in vs):
                charge.f(vs, jitter(BONE, rng, 0.07), CLOTH, ("charge",), inside=Vector((0, 0.03, zc)))

        st = ((0.013, 0.013), (0.036, 0.016), (0.060, 0.022), (0.082, 0.034))       # distance along the arm, half width
        cq([(-0.013, -0.013), (0.013, -0.013), (0.013, 0.013), (-0.013, 0.013)])
        for ax, az in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            for (r0, h0), (r1, h1) in zip(st, st[1:]):
                for sd in (-1, 1):       # two quads across each step, so the cross follows the belly
                    lo0, hi0, lo1, hi1 = min(0, sd * h0), max(0, sd * h0), min(0, sd * h1), max(0, sd * h1)
                    cq([(ax * r0 - az * lo0, az * r0 + ax * lo0), (ax * r1 - az * lo1, az * r1 + ax * lo1),
                        (ax * r1 - az * hi1, az * r1 + ax * hi1), (ax * r0 - az * hi0, az * r0 + ax * hi0)])

    # belt: buckle frame and tongue, studs, and the free end hanging beside the buckle
    belt, band = belt_parts(K, BLACK)
    belt = [band]
    bd, studs, bend = Mesh("buckle"), Mesh("studs"), Mesh("beltend")
    pc, nc, wc = D.edge(band, C("beltlo", 0), C("belthi", 0), 0.5)
    ax = (X, Z, nc)
    c0 = pc + nc * 0.0045
    for cen, half in ((c0 + Z * 0.0165, (0.024, 0.0032, 0.0035)), (c0 - Z * 0.0165, (0.024, 0.0032, 0.0035)),
                      (c0 + X * 0.0208, (0.0032, 0.0197, 0.0035)), (c0 - X * 0.0208, (0.0032, 0.0197, 0.0035))):
        box(bd, cen, ax, half, BRASS, METAL, wc, rng, tag=("buckle",))
    box(bd, c0 + nc * 0.0035 - X * 0.001, ax, (0.0215, 0.0022, 0.0018), mul(BRASS, 1.15), METAL, wc, rng, tag=("buckle",))
    for k in range(1, NC):
        spots = [D.edge(band, C("beltlo", k), C("belthi", k), 0.5)]
        if k < NC - 1:
            spots.append(D.quad(band, C("beltlo", k), C("beltlo", k + 1), C("belthi", k + 1), C("belthi", k), 0.5, 0.5))
        for p, n, w in spots:
            rivet(studs, p, n, w, BRASS, 0.0055, 0.004)
    belt += [bd, studs, bend]

    # vambraces, cuffs, leather gloves and hand plates
    gaunt = []
    for s in SIDES:
        vp = limb("arm", (AI["belowelbow"], AI["fore1"]), sfx=s)
        vam = K.shell("vambrace" + s, vp, lambda vi: 0.013 if K.tag(vi)[2] == AI["belowelbow"] else 0.011, STEEL, METAL, K.rigid(vp), absolute=True)
        gaunt.append(vam)
        # couter: a cop over the point of the elbow that follows the sleeve under it
        def cop_gap(vi):
            t = K.tag(vi)
            if t[2] == AI["elbow"]:
                return 0.014 if t[3] == 3 else 0.009
            return 0.005

        cop = K.shell("couter" + s, limb("arm", (AI["aboveelbow"], AI["elbow"]), {1, 2, 3, 4}, s), cop_gap, mul(STEEL, 0.97), METAL, None, put=False)
        gaunt.append(cop)
        det = Mesh("gauntlettrim" + s)
        cj = range(2, 8)
        # a leather strap round the vambrace, and the rivets of its hinge along the outside
        lv = 2 * AI["fore1"]
        D.strap(det, vam, D.ring("arm", s, lv, range(8), True), D.ring("arm", s, lv - 1, range(8), True), D.ring("arm", s, lv + 1, range(8), True), 0.008, STRAP)
        r5, r6, r7 = B.arm[s][AI["belowelbow"]], B.arm[s][AI["fore1"]], B.arm[s][AI["fore2"]]
        for a, b, f in ((r5, r6, 0.35), (r6, r7, 0.3), (r6, r7, 0.8)):
            p, n, w = D.edge(vam, a[5], b[5], f)
            rivet(det, p, n, w)
        lv = 2 * AI["belowelbow"] + 1
        D.strap(det, vam, D.ring("arm", s, lv, range(8), True), D.ring("arm", s, lv - 1, range(8), True), D.ring("arm", s, lv + 1, range(8), True), 0.007, STRAP)
        p, n, w = D.edge(vam, r6[4], r6[5], 0.5, 0.0025)
        rivet(det, p, n, w, BRASS, 0.006, 0.0035, 4)
        # the couter's wing: a fluted shell over the outside of the joint, rigid with the vambrace
        S, E, Wr = (R.pos[b + ".L"] for b in ("upperarm01", "lowerarm01", "wrist"))
        a1, a2 = (E - S).normalized(), (Wr - E).normalized()
        u1 = (Vector((0, 1, 0)) - a1 * a1.y).normalized()
        v1 = u1.cross(a1)
        along = (a1 + a2).normalized()
        if s == ".R":
            E, v1, along = (Vector((-q.x, q.y, q.z)) for q in (E, v1, along))
        fan(det, Surf(body, mail, vam, cop), E + v1 * 0.15, v1, along, 0.044, 0.036, K.rigid(vp), mul(STEEL, 0.9), rng)
        gaunt.append(det)
    gaunt += hands.warrior_gauntlets(K, [body, mail] + [g for g in gaunt if g.name.startswith("vambrace")], rng)

    # greaves with a knee guard, rigid on the shin: a keel down the front, two straps and their buckles
    greaves = []
    greave_of = {}
    for s in SIDES:
        gp = either(limb("leg", (LI["kneelo"],), {0, 1, 2}, s), limb("leg", range(LI["calf"], LI["anklehi"]), sfx=s))

        def greave_gap(vi):
            t = K.tag(vi)
            if t[2] == LI["kneelo"]:
                return 0.009
            return 0.0095 if (t[3] == 1 and LI["calf"] <= t[2] < LI["anklehi"]) else 0.006

        gr = K.shell("greave" + s, gp, greave_gap, STEEL, METAL, {"lowerleg01" + s: 1.0})
        greaves.append(gr)
        greave_of[s] = gr
        det = Mesh("greavetrim" + s)
        for row in (LI["shin"], LI["shinlo"]):
            lv = 2 * row
            D.strap(det, gr, D.ring("leg", s, lv, range(8), True), D.ring("leg", s, lv - 1, range(8), True), D.ring("leg", s, lv + 1, range(8), True), 0.008, STRAP)
            ring = B.leg[s][row]
            p, n, w = D.GW(gr, [(ring[3], 1.0)], 0.0025)
            rivet(det, p, n, w, BRASS, 0.006, 0.0035, 4)
        ra, rb = B.leg[s][LI["calf"]], B.leg[s][LI["shin"]]
        for j in (0, 2):
            p, n, w = D.edge(gr, ra[j], rb[j], 0.3)
            rivet(det, p, n, w)
        rc, rd = B.leg[s][LI["shinlo"]], B.leg[s][LI["anklehi"]]
        for a, b in ((ra, rb), (rb, rc), (rc, rd)):      # the hinge down the inside
            p, n, w = D.edge(gr, a[7], b[7], 0.5)
            rivet(det, p, n, w)
        # turned edges: round the calf at the top, right round above the ankle
        D.bead(det, gr, D.ring("leg", s, 2 * LI["calf"], range(3, 9)), D.ring("leg", s, 2 * LI["calf"] + 1, range(3, 9)), h=0.004)
        D.bead(det, gr, D.ring("leg", s, 2 * LI["anklehi"], range(8), True), D.ring("leg", s, 2 * LI["anklehi"] - 1, range(8), True), h=0.004, closed=True)
        greaves.append(det)
    # cuisses on the front and outside of the thigh, one piece on the thigh bone; poleyns that follow the knee
    cuisses = []
    for s in SIDES:
        cp = limb("leg", (LI["thigh1"], LI["thigh2"]), {0, 1, 2}, s)

        def cuisse_gap(vi):
            t = K.tag(vi)
            if t[2] == LI["kneehi"]:
                return 0.009
            return 0.009 if t[3] == 1 else 0.006

        cu = K.shell("cuisse" + s, cp, cuisse_gap, mul(STEEL, 0.92), METAL, K.piece(cp))
        cuisses.append(cu)
        pp = limb("leg", (LI["kneehi"], LI["knee"]), {7, 0, 1, 2}, s)
        pol = K.shell("poleyn" + s, pp, lambda vi: 0.012 if K.tag(vi)[2] == LI["knee"] else 0.005, STEEL, METAL, None)
        cuisses.append(pol)
        det = Mesh("legtrim" + s)
        D.bead(det, cu, D.ring("leg", s, 2 * LI["thigh1"], range(0, 4)), D.ring("leg", s, 2 * LI["thigh1"] + 1, range(0, 4)), h=0.0045)
        pj = (7, 8, 9, 10, 11)
        D.bead(det, pol, D.ring("leg", s, 2 * LI["kneehi"], pj), D.ring("leg", s, 2 * LI["kneehi"] + 1, pj), h=0.0035)
        D.bead(det, pol, D.ring("leg", s, 2 * LI["kneelo"], pj), D.ring("leg", s, 2 * LI["kneelo"] - 1, pj), h=0.0035)
        t1, t2 = B.leg[s][LI["thigh1"]], B.leg[s][LI["thigh2"]]
        for j in (0, 1, 2, 3):
            p, n, w = D.edge(cu, t1[j], t2[j], 0.3)
            rivet(det, p, n, w)
        # the poleyn's wing over the outside of the knee, rigid with the greave
        sx = -1 if s == ".L" else 1
        fan(det, Surf(body, legs, cu, pol, greave_of[s]), R.pos["lowerleg01" + s] + X * (sx * 0.15), X * sx, Z, 0.056, 0.044,
            {"lowerleg01" + s: 1.0}, mul(STEEL, 0.9), rng)
        cuisses.append(det)

    # the belt's free end: through the buckle and down over the tabard, on the wearer's left
    hang = Surf(body, legs, mail, plack, f1, f2, f3, tabard, band)
    secs, ws, ins = [], [], []
    prev = None
    for dz, hw, lift in ((0.014, 0.0125, 0.0050), (-0.004, 0.0125, 0.0050), (-0.019, 0.0125, 0.0050), (-0.029, 0.0125, 0.0045), (-0.046, 0.0125, 0.0045), (-0.060, 0.005, 0.0045)):
        row = []
        for q, dx in enumerate((-hw, hw)):
            hit = hang.ray((-0.036 + dx, 0.6, pc.z + dz), (0, -1, 0))
            p = hit[0] + hit[1] * lift
            if prev is not None:      # below the belt the strap hangs from its edge: it does not fall back on to the cloth at once
                p.y = max(p.y, prev[q][0].y - 0.45 * (prev[q][0].z - p.z))
            row.append((p, hit[2], hit[0] - hit[1] * 0.02))
        prev = row
        secs.append([row[0][0].lerp(row[0][2], 0.15), row[0][0], row[1][0], row[1][0].lerp(row[1][2], 0.15)])
        ws.append([row[0][1], row[0][1], row[1][1], row[1][1]])
        ins.append((row[0][2] + row[1][2]) / 2)
    for i in range(len(secs) - 1):
        ids = [[bend.v(p, w) for p, w in zip(secs[k], ws[k])] for k in (i, i + 1)]
        last = i == len(secs) - 2
        for k in range(3):
            bend.f((ids[0][k], ids[1][k], ids[1][k + 1], ids[0][k + 1]), jitter(mul(BRASS, 0.9) if last else mul(BLACK, 1.5), rng, 0.08),
                 METAL if last else CLOTH, ("beltend",), inside=(ins[i] + ins[i + 1]) / 2)

    # mail aventail under the helm: closes the neck, lies over the hauberk's collar and follows the neck
    aventail = K.shell("aventail", core("neck0", "mouth"), lambda vi: 0.004 if K.tag(vi)[1] >= CI["jaw"] else 0.005, mul(MAIL, 1.15), METAL, None, amount=0.17)
    helm = great_helm(K)

    K.part("LegArmorPadded", legs, *cuisses)
    K.part("BootsLeather", *boots)
    K.part("CuirassMailPlate", *cuirass)
    K.part("ShoulderPauldrons", *pauldrons)
    K.part("TabardOxblood", tabard, charge)
    K.part("BeltLeather", *belt)
    K.part("GauntletPlates", *gaunt)
    K.part("GreavePlates", *greaves)
    K.part("GreatHelm", helm, aventail)
    return K.parts if not outfits.PIECES else K.pieces


def great_helm(K):
    """Barrel helm of 24 sides: straight walls 12 mm clear of the widest head ring, a prow that runs on over the
    crown as a low ridge, a rolled brass rim, a brass brow band and face strap (riveted), flanged eye slits and
    breaths pierced on the wearer's right cheek."""
    body, B, rng = K.body, K.B, K.rng
    NH = 24
    rows = range(CI["jaw"], CI["crown"] + 1)
    cy = sum((body.verts[B.core[(i, 0)]].y + body.verts[B.core[(i, 6)]].y) / 2 for i in (CI["cheek"], CI["brow"], CI["forehead"])) / 3
    nose = max(v.y for v, t in zip(body.verts, body.vtag) if t and t[0] == "nose")
    rad12 = []
    for k in range(NC):
        r = max(math.hypot(body.verts[B.core[(i, k)]].x, body.verts[B.core[(i, k)]].y - cy) for i in rows)
        if k == 0:
            r = max(r, nose - cy)
        rad12.append(max(r + 0.012, 0.089))
    lift12 = [0.0, 0.0, 0.004, 0.011, 0.018, 0.018, 0.018, 0.018, 0.018, 0.011, 0.004, 0.0]      # the rim is cut higher round the back
    half = lambda a, k: a[k // 2] if k % 2 == 0 else (a[k // 2] + a[(k // 2 + 1) % NC]) / 2
    rad = [half(rad12, k) for k in range(NH)]
    lift = [half(lift12, k) for k in range(NH)]
    prow = {0: 1.0, 1: 0.5, NH - 1: 0.5}

    def hdir(k):
        th = 2 * math.pi * k / NH
        return Vector((-math.sin(th), math.cos(th), 0.0))

    # z, radius scale, prow, rim (takes the back's lift), roll
    levels = [(1.566, 0.992, 0, 1, 0.0), (1.5725, 0.997, 0, 1, 0.0032), (1.580, 1.005, 0, 1, 0.0), (1.622, 1.0, 1, 0, 0.0), (1.668, 0.975, 1, 0, 0.0),
              (1.686, 0.965, 1, 0, 0.0), (1.716, 0.943, 0.78, 0, 0.0), (1.745, 0.915, 0.5, 0, 0.0), (1.770, 0.895, 0.32, 0, 0.0), (1.790, 0.86, 0.14, 0, 0.0),
              (1.798, 0.75, 0.06, 0, 0.0), (1.801, 0.60, 0.0, 0, 0.0)]
    zs = [l[0] for l in levels]
    V = [[Vector((0, cy, z + (lift[k] if rim else 0.0))) + hdir(k) * (rad[k] * sc + roll + 0.011 * pr * prow.get(k, 0.0)) for k in range(NH)]
         for z, sc, pr, rim, roll in levels]
    m = Mesh("GreatHelm")
    w = {"head": 1.0}
    ids = [[m.v(p, w, ("helm", i, k)) for k, p in enumerate(r)] for i, r in enumerate(V)]
    slit = (NH - 2, NH - 1, 0, 1)
    for i in range(len(ids) - 1):
        cen = Vector((0, cy, (zs[i] + zs[i + 1]) / 2))
        for k in range(NH):
            k2 = (k + 1) % NH
            col, kind = STEEL, METAL
            if i < 2:
                col = BRASS
            elif zs[i] >= 1.745:
                col = mul(STEEL, 0.94)           # the crown plate
            elif 6 <= k < 18:
                col = mul(STEEL, 0.97)           # the back plate
            if zs[i] == 1.668 and k in slit:
                col, kind = SLIT, CLOTH
            if zs[i] == 1.668 and k in (NH - 3, 2):
                col = mul(STEEL, 0.8)
            m.f((ids[i][k], ids[i][k2], ids[i + 1][k2], ids[i + 1][k]), jitter(col, rng, 0.07 if kind == METAL else 0.0), kind, ("helm", i, k), inside=cen)
    apex = m.v(Vector((0, cy + 0.004, 1.8065)), w, ("helm", 99, 0))
    for k in range(NH):
        m.f((ids[-1][k], ids[-1][(k + 1) % NH], apex), jitter(mul(STEEL, 0.94), rng, 0.06), METAL, ("helm", 99, 0), inside=Vector((0, cy, 1.7)))
    # inner lip of the lower rim
    lip = [m.v(Vector((0, cy, 1.571 + lift[k])) + hdir(k) * (rad[k] * 0.992 - 0.006), w, ("helm", -1, k)) for k in range(NH)]
    for k in range(NH):
        k2 = (k + 1) % NH
        m.f((ids[0][k2], ids[0][k], lip[k], lip[k2]), jitter(mul(BRASS, 0.7), rng, 0.05), METAL, ("helm", -1, k))

    def hp(u, z, l=0.0):
        """Point on the helm's wall at column u (may be fractional) and height z, lifted l off it; and the normal."""
        j = max(i for i in range(len(zs) - 1) if zs[i] <= z + 1e-9)
        t = (z - zs[j]) / (zs[j + 1] - zs[j])
        k0 = math.floor(u)
        f = u - k0
        a, b, c, d = V[j][k0 % NH], V[j][(k0 + 1) % NH], V[j + 1][(k0 + 1) % NH], V[j + 1][k0 % NH]
        p = a.lerp(b, f).lerp(d.lerp(c, f), t)
        n = (b - a).lerp(c - d, t).cross((d - a).lerp(c - b, f)).normalized()
        if n.dot(p - Vector((0, cy, p.z))) < 0:
            n = -n
        return p + n * l, n

    axis = lambda z: Vector((0, cy, z))
    # brass brow band right round, above the eye slits
    zb0, zb1 = 1.6905, 1.7045
    ribbon(m, [[hp(u, z, l)[0] for z, l in ((zb0, 0.0004), (zb0 + 0.002, 0.0026), (zb1 - 0.002, 0.0026), (zb1, 0.0004))] for u in range(NH)],
           w, BRASS, METAL, rng, axis(1.697), closed=True)
    # brass strap down the face, over the prow and on to the crown; it divides the eye slit
    strap_z = (1.5815, 1.622, 1.668, 1.686, 1.716, 1.745, 1.770, 1.790, 1.7975)
    ribbon(m, [[hp(u, z, l)[0] for u, l in ((-0.44, 0.0004), (-0.30, 0.0032), (0.0, 0.0040), (0.30, 0.0032), (0.44, 0.0004))] for z in strap_z],
           w, mul(BRASS, 1.08), METAL, rng, [axis(min(z, 1.775)) for z in strap_z])
    # raised flanges round the eye slits
    flange = mul(STEEL, 1.12)
    for sg in (1, -1):
        us = [0.44 * sg, 1.0 * sg, 2.0 * sg]
        for ze, dz in ((1.686, 1), (1.668, -1)):
            ribbon(m, [[hp(u, ze - dz * 0.0005, 0.0005)[0], hp(u, ze + dz * 0.003, 0.004)[0], hp(u, ze + dz * 0.0065, 0.0004)[0]] for u in us],
                   w, flange, METAL, rng, axis(ze))
        ribbon(m, [[hp((2.0 - 0.02) * sg, z, 0.0005)[0], hp((2.0 + 0.12) * sg, z, 0.004)[0], hp((2.0 + 0.27) * sg, z, 0.0004)[0]] for z in (1.6645, 1.6895)],
               w, flange, METAL, rng, axis(1.677))
    # breaths: three rows of holes pierced in the wearer's right cheek
    for row, z in enumerate((1.598, 1.6165, 1.635)):
        for cidx in range(5):
            u = -3.3 + 0.6 * cidx + (0.3 if row == 1 else 0.0)
            q = [hp(u - 0.14, z, 0.0012)[0], hp(u, z - 0.0045, 0.0012)[0], hp(u + 0.14, z, 0.0012)[0], hp(u, z + 0.0045, 0.0012)[0]]
            m.f([m.v(p, w, ("helm", "breath")) for p in q], SLIT, CLOTH, ("helm", "breath"), inside=axis(z))
    # rivets: brow band, face strap, crown plate, rim, and the seams of the side and back plates
    spots = [(u, 1.6975, 0.0024, RIVET) for u in range(-11, 12, 2)]
    spots += [(0.0, z, 0.0038, RIVET) for z in (1.602, 1.645, 1.735, 1.780)]
    spots += [(1.5 + 3 * i, 1.757, 0.0, RIVET) for i in range(8)]
    spots += [(1.5 + 3 * i, 1.592, 0.0, mul(BRASS, 1.3)) for i in range(8)]
    spots += [(u, z, 0.0, RIVET) for u in (6.0, 18.0) for z in (1.612, 1.640, 1.668)]
    spots += [(12.0, z, 0.0, RIVET) for z in (1.636, 1.662, 1.730)]
    for u, z, l, col in spots:
        p, n = hp(u, z, l)
        rivet(m, p, n, w, col, 0.0042, 0.003)
    return m
