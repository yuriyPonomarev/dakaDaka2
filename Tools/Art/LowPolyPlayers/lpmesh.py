"""Faceted mesh container for the low-poly players: welded while authoring, split per face on export.

Blender space (z up, +Y ahead). Faces carry a colour, a surface kind (the crypt shader's vertex-alpha code:
2 metal, 5 cloth/leather, 6 skin) and a tag used to pick body faces for garments. Vertices carry skin weights.
"""
import math
import random

from mathutils import Vector
from mathutils.bvhtree import BVHTree

import rig as rigmod

METAL, CLOTH, SKIN = 2, 5, 6


class Mesh:
    def __init__(self, name):
        self.name = name
        self.verts = []
        self.wts = []
        self.vtag = []
        self.faces = []
        self.cols = []
        self.kinds = []
        self.tags = []

    def v(self, p, w, tag=None):
        self.verts.append(Vector(p))
        self.wts.append(w)
        self.vtag.append(tag)
        return len(self.verts) - 1

    def f(self, idx, col, kind=CLOTH, tag=None, flip=False, inside=None):
        """Add a face. `inside` is a point the face must look away from (overrides the given winding)."""
        idx = tuple(idx)
        if len(set(idx)) < 3:
            return
        if inside is not None:
            ps = [self.verts[i] for i in idx]
            n = Vector((0, 0, 0))
            for k in range(1, len(ps) - 1):
                n += (ps[k] - ps[0]).cross(ps[k + 1] - ps[0])
            cen = sum(ps, Vector((0, 0, 0))) / len(ps)
            flip = n.dot(cen - Vector(inside)) < 0
        self.faces.append(tuple(reversed(idx)) if flip else idx)
        self.cols.append(col)
        self.kinds.append(kind)
        self.tags.append(tag)

    def add(self, other):
        base = len(self.verts)
        self.verts += other.verts
        self.wts += other.wts
        self.vtag += other.vtag
        for f, c, k, t in zip(other.faces, other.cols, other.kinds, other.tags):
            self.faces.append(tuple(i + base for i in f))
            self.cols.append(c)
            self.kinds.append(k)
            self.tags.append(t)
        return self

    def triangles(self):
        """(a, b, c, face index) fan triangulation, the same for a body face and the garment face laid over it."""
        out = []
        for fi, f in enumerate(self.faces):
            for k in range(1, len(f) - 1):
                out.append((f[0], f[k], f[k + 1], fi))
        return out

    def tri_count(self):
        return sum(len(f) - 2 for f in self.faces)

    def vertex_normals(self):
        ns = [Vector((0, 0, 0)) for _ in self.verts]
        for a, b, c, _ in self.triangles():
            n = (self.verts[b] - self.verts[a]).cross(self.verts[c] - self.verts[a])
            for i in (a, b, c):
                ns[i] += n
        return [n.normalized() if n.length > 1e-12 else Vector((0, 0, 1)) for n in ns]

    def offset_dirs(self):
        """Per vertex, the step that lifts it one unit clear of every face around it.

        The direction maximises the smallest dot with the adjacent face normals (so a garment vertex leaves a
        crease - armpit, crotch, ankle - without cutting the faces beside it) and its length is 1 / that dot, capped
        at 1.6, so the garment's faces stay the asked distance from the body's planes.
        """
        fn = []
        for f in self.faces:
            ps = [self.verts[i] for i in f]
            n = Vector((0, 0, 0))
            for k in range(1, len(ps) - 1):
                n += (ps[k] - ps[0]).cross(ps[k + 1] - ps[0])
            fn.append(n.normalized() if n.length > 1e-12 else Vector((0, 0, 1)))
        around = [[] for _ in self.verts]
        for fi, f in enumerate(self.faces):
            for i in f:
                around[i].append(fn[fi])
        out = []
        for ns in around:
            if not ns:
                out.append(Vector((0, 0, 1)))
                continue
            n = sum(ns, Vector((0, 0, 0)))
            n = n.normalized() if n.length > 1e-9 else ns[0].copy()
            for _ in range(60):
                worst = min(ns, key=lambda a: a.dot(n))
                n = (n + worst * 0.2).normalized()
            low = min(a.dot(n) for a in ns)
            out.append(n * min(1.6, 1.0 / max(low, 0.4)))
        return out

    def bvh(self, verts=None):
        return BVHTree.FromPolygons(verts or self.verts, [t[:3] for t in self.triangles()])

    def boundary_edges(self):
        count = {}
        for f in self.faces:
            for i in range(len(f)):
                a, b = f[i], f[(i + 1) % len(f)]
                count[(a, b)] = count.get((a, b), 0) + 1
        return [(a, b) for (a, b) in count if (b, a) not in count]


def refine(m, pick, place=None, rng=None, amount=0.03):
    """One level of subdivision of the faces whose tag passes `pick`, in place.

    A triangle becomes four triangles, any other face one quad per corner around a new centre vertex. A face that is
    not refined takes the new mid-edge vertices of its refined neighbours into its outline (starting there, so its fan
    has no sliver), so no crack opens. A new vertex starts at the mean of its parents; place(p, normal, parents) may
    move it (onto a reference surface). It gets the parents' blended weights and the first parent's tag, and
    m.parents[new] lists its parents, so per-vertex rules (garment gaps) can average over them. Children keep the
    face's tag and kind; their colour is the face's, jittered by `amount`. Returns the number of faces refined.
    """
    if not hasattr(m, "parents"):
        m.parents = {}
    sel = {fi for fi, t in enumerate(m.tags) if pick(t)}
    if not sel:
        return 0
    rng = rng or random.Random(len(m.verts))
    vn = m.vertex_normals()
    mids = {}

    def newv(ids):
        p = sum((m.verts[i] for i in ids), Vector((0, 0, 0))) / len(ids)
        n = sum((vn[i] for i in ids), Vector((0, 0, 0)))
        n = n.normalized() if n.length > 1e-9 else Vector((0, 0, 1))
        if place is not None:
            p = place(p, n, ids)
        w = rigmod.blend_weights([(m.wts[i], 1.0 / len(ids)) for i in ids])
        vi = m.v(p, w, m.vtag[ids[0]])
        m.parents[vi] = tuple(ids)
        return vi

    def key(a, b):
        return (a, b) if a < b else (b, a)

    for fi in sorted(sel):
        f = m.faces[fi]
        for k in range(len(f)):
            e = key(f[k], f[(k + 1) % len(f)])
            if e not in mids:
                mids[e] = newv(list(e))
    faces, cols, kinds, tags = [], [], [], []
    for fi, f in enumerate(m.faces):
        col, kind, tag = m.cols[fi], m.kinds[fi], m.tags[fi]
        n = len(f)
        if fi in sel:
            e = [mids[key(f[k], f[(k + 1) % n])] for k in range(n)]
            if n == 3:
                kids = [(f[0], e[0], e[2]), (e[0], f[1], e[1]), (e[1], f[2], e[2]), (e[0], e[1], e[2])]
            else:
                c = newv(list(f))
                kids = [(f[k], e[k], c, e[k - 1]) for k in range(n)]
            for kid in kids:
                faces.append(kid)
                cols.append(jitter(col, rng, amount, 0.005))
                kinds.append(kind)
                tags.append(tag)
        else:
            out, first = [], None
            for k in range(n):
                out.append(f[k])
                e = key(f[k], f[(k + 1) % n])
                if e in mids:
                    if first is None:
                        first = len(out)
                    out.append(mids[e])
            if first is not None:
                out = out[first:] + out[:first]
            faces.append(tuple(out))
            cols.append(col)
            kinds.append(kind)
            tags.append(tag)
    m.faces, m.cols, m.kinds, m.tags = faces, cols, kinds, tags
    return len(sel)


def averaged(m, rule):
    """A per-vertex rule (vi -> number) that a refined vertex takes as the mean over its parents."""
    parents = getattr(m, "parents", {})

    def f(vi):
        ps = parents.get(vi)
        if not ps:
            return rule(vi)
        return sum(f(p) for p in ps) / len(ps)

    return f


def jitter(col, rng, amount=0.08, warm=0.02):
    k = 1.0 + rng.uniform(-amount, amount)
    t = rng.uniform(-warm, warm)
    return (max(0.0, col[0] * (k + t)), max(0.0, col[1] * k), max(0.0, col[2] * (k - t)))


class Stack:
    """What already lies over each body vertex: the outermost garment's offset and the weights it moves with."""

    def __init__(self, body):
        self.body = body
        self.off = {}
        self.wts = {}

    def height(self, vi):
        return self.off.get(vi, 0.0)

    def weights(self, vi):
        return self.wts.get(vi, self.body.wts[vi])

    def put(self, garment):
        for vi, d in garment.offs.items():
            if d > self.off.get(vi, 0.0):
                self.off[vi] = d
                self.wts[vi] = garment.wsrc[vi]


def shell(body, name, pick, gap, col, kind=CLOTH, weight=None, stack=None, lip=True, rng=None, amount=0.08, normals=None, put=True, absolute=False):
    """A garment laid over the picked body faces: every body vertex moves out along its normal.

    gap (number or function of the body vertex index) is the clearance over whatever the stack already holds at
    that vertex (with absolute=True: the height above the body itself). The garment keeps the body's topology and triangulation; unless `weight` makes it rigid it moves
    with the layer under it (the body's own weights on bare skin), so it stays parallel to that layer in every
    pose. The open border folds in (`lip`) to 2 mm above the layer below, never less than 3 mm above the body.
    col may be a colour or a function of the body face tag.
    """
    rng = rng or random.Random(sum(ord(c) for c in name))
    normals = normals or body.offset_dirs()
    if callable(gap):
        gap = averaged(body, gap)       # a refined body vertex takes the mean gap of the vertices it was made from
    m = Mesh(name)
    m.offs, m.wsrc = {}, {}
    remap = {}

    def under(vi):
        return stack.height(vi) if stack else 0.0

    def vert(vi, d):
        key = (vi, round(d, 5))
        if key not in remap:
            remap[key] = m.v(body.verts[vi] + normals[vi] * d, m.wsrc[vi], body.vtag[vi])
        return remap[key]

    for fi, f in enumerate(body.faces):
        if not pick(body.tags[fi]):
            continue
        for vi in f:
            if vi not in m.offs:
                g = gap(vi) if callable(gap) else gap
                m.offs[vi] = g if absolute else under(vi) + g
                m.wsrc[vi] = weight if weight is not None else (stack.weights(vi) if stack else body.wts[vi])
        c = col(body.tags[fi]) if callable(col) else col
        m.f([vert(vi, m.offs[vi]) for vi in f], jitter(c, rng, amount), kind, body.tags[fi])
    if lip and m.faces:
        back = {v: k for k, v in remap.items()}
        c = m.cols[0]
        for a, b in m.boundary_edges():
            va, vb = back[a][0], back[b][0]
            la = vert(va, min(m.offs[va], max(0.003, under(va) + 0.002)))
            lb = vert(vb, min(m.offs[vb], max(0.003, under(vb) + 0.002)))
            m.f((b, a, la, lb), jitter(c, rng, amount * 0.5), kind, ("lip",))
    if stack is not None and put:
        stack.put(m)
    return m


def dominant(body, vis):
    """The bone carrying most of the skin weight over these body vertices (for a rigid plate laid on them)."""
    tot = {}
    for vi in vis:
        for k, v in body.wts[vi].items():
            tot[k] = tot.get(k, 0.0) + v
    return max(tot.items(), key=lambda kv: kv[1])[0]


def mean_weights(body, vis):
    """One weight set for a whole plate: the mean of the body's weights under it (4 largest, normalised).

    Uniform weights move the plate as one piece (a linear map), and that piece follows the trunk under it as
    closely as one transform can - a single bone leaves the twisting trunk free to come through the plate.
    """
    tot = {}
    for vi in vis:
        for k, v in body.wts[vi].items():
            tot[k] = tot.get(k, 0.0) + v
    return rigmod.clean_weights(tot)


def fit_clear(build, tree, direction, clearance=0.006, step=0.002, limit=0.12):
    """Slide a rigid piece (build(offset vector) -> Mesh) along direction until it is `clearance` off the tree."""
    from pose import surface_samples
    d = Vector(direction).normalized()
    t = 0.0
    while t < limit:
        m = build(d * t)
        ok = True
        for p in surface_samples(m.verts, [x[:3] for x in m.triangles()], 0.012):
            loc, nor, idx, dist = tree.find_nearest(p, 0.25)
            if loc is None:
                continue
            if dist < clearance or ((p - loc).dot(nor) < 0 and abs((p - loc).normalized().dot(nor)) > 0.5):
                ok = False
                break
        if ok:
            return m, t
        t += step
    return build(d * t), t


def picked_verts(body, pick):
    return sorted({vi for fi, f in enumerate(body.faces) if pick(body.tags[fi]) for vi in f})


def loft(m, rings, col, kind, weight, rng, cap_start=True, cap_end=True, tag=None, amount=0.08):
    """Closed rings (lists of Vector) joined into a tube inside mesh m; weight is one dict or one per ring."""
    ids = []
    for i, r in enumerate(rings):
        w = weight[i] if isinstance(weight, list) else weight
        ids.append([m.v(p, w, tag) for p in r])
    n = len(rings[0])
    cens = [sum(r, Vector((0, 0, 0))) / n for r in rings]
    mid = sum(cens, Vector((0, 0, 0))) / len(cens)
    for k, (a, b) in enumerate(zip(ids, ids[1:])):
        for i in range(n):
            j = (i + 1) % n
            m.f((a[i], a[j], b[j], b[i]), jitter(col, rng, amount), kind, tag, inside=(cens[k] + cens[k + 1]) / 2)
    if cap_start:
        m.f(tuple(ids[0]), jitter(col, rng, amount), kind, tag, inside=mid)
    if cap_end:
        m.f(tuple(ids[-1]), jitter(col, rng, amount), kind, tag, inside=mid)
    return ids


def box(m, center, axes, half, col, kind, weight, rng, tag=None, taper=1.0):
    """Box with axes (x, y, z unit vectors) and half sizes; the +z end is scaled by taper."""
    x, y, z = (Vector(a) for a in axes)
    c = Vector(center)
    lo = [c - z * half[2] + x * (sx * half[0]) + y * (sy * half[1]) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    hi = [c + z * half[2] + x * (sx * half[0] * taper) + y * (sy * half[1] * taper) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    return loft(m, [lo, hi], col, kind, weight, rng, tag=tag)


def frame(axis, hint):
    w = Vector(axis).normalized()
    u = Vector(hint) - w * Vector(hint).dot(w)
    u.normalize()
    return u, w.cross(u), w


def mirrored(m, name=None):
    """The same mesh on the other side: x flipped, winding reversed, .L <-> .R bones and tags."""
    out = Mesh(name or m.name)
    for p, w, t in zip(m.verts, m.wts, m.vtag):
        out.v(Vector((-p.x, p.y, p.z)), {rigmod.mirror_name(k): v for k, v in w.items()}, t)
    for f, c, k, t in zip(m.faces, m.cols, m.kinds, m.tags):
        out.f(tuple(reversed(f)), c, k, t)
    return out
