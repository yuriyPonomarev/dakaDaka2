"""Torn cloth for the player doll: loose surfaces grown off the dense body, cut along jagged curves, then faceted.

A garment starts as the dense body patch under it. It moves out to a gap, is smoothed so it spans hollows (spine,
between the pectorals, behind the knee), gets folds, and is cut by scalar fields (positive = cloth): hems, armholes,
neckline, holes and slits. It keeps the skin weights of the body point it grew from, so it moves with that skin.
"""
import math
import random

import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

import doll_base as db
import rig as rigmod
from lpmesh import Mesh, CLOTH, jitter


def noise3(p, scale, seed=0):
    """Smooth value noise in 0..1 at points p (n,3); scale in metres."""
    q = np.asarray(p, dtype=float) / scale + seed * 17.31
    i = np.floor(q).astype(np.int64)
    f = q - i
    f = f * f * (3 - 2 * f)

    def h(a, b, c):
        x = np.sin(a * 127.1 + b * 311.7 + c * 74.7) * 43758.5453
        return x - np.floor(x)

    out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out = out + w * h(i[:, 0] + dx, i[:, 1] + dy, i[:, 2] + dz)
    return out


def zigzag(n, amp, seed, sharp=0.35):
    """A periodic torn edge: n uneven teeth, heights in -amp..amp; call with angles in radians."""
    rng = random.Random(seed)
    xs = np.sort(np.array([(k + rng.uniform(-sharp, sharp)) / n for k in range(n)])) * 2 * math.pi
    ys = np.array([(1 if k % 2 else -1) * rng.uniform(0.25, 1.0) * amp for k in range(n)])
    xs = np.concatenate([xs, xs[:1] + 2 * math.pi])
    ys = np.concatenate([ys, ys[:1]])

    def f(t):
        t = np.mod(np.asarray(t) - xs[0], 2 * math.pi) + xs[0]
        return np.interp(t, xs, ys)

    return f


def drape(D, tree, gap, least, rounds=14):
    """Positions of the cloth over body patch D: at `gap` over the skin, smoothed, never closer than `least`."""
    x = D.v + D.n * gap[:, None]
    for r in range(rounds):
        x = D.smooth(x, 2, 0.6)
        for i, p in enumerate(x):
            q = Vector(p)
            loc, nor, _, dist = tree.find_nearest(q)
            s = (q - loc).dot(nor)
            sd = dist if s >= 0 else -dist
            if sd < least[i]:
                x[i] = np.array(loc + nor * least[i]) if sd < 0 or dist < 1e-6 else np.array(loc + (q - loc) * (least[i] / dist))
    return x


def ridge(x, a, b, r, h):
    """Fold with a sharp crest from a to b: height per point."""
    d = db.seg_dist(x, np.array(a, float), np.array(b, float)) / r
    return np.where(d < 1, h * (1 - np.minimum(d, 1)) ** 1.4, 0)


def clip(v, tris, f):
    """The part of a triangle mesh where f > 0, cut exactly along f = 0."""
    v = [np.asarray(p) for p in v]
    f = list(np.where(np.abs(f) < 1e-7, 1e-7, f))
    cut = {}

    def mid(a, b):
        k = (a, b) if a < b else (b, a)
        if k not in cut:
            t = f[k[0]] / (f[k[0]] - f[k[1]])
            t = min(0.97, max(0.03, t))
            v.append(v[k[0]] + (v[k[1]] - v[k[0]]) * t)
            cut[k] = len(v) - 1
        return cut[k]

    out = []
    for t in tris:
        s = [f[i] > 0 for i in t]
        n = sum(s)
        if n == 3:
            out.append(tuple(t))
        elif n:
            poly = []
            for k in range(3):
                a, b = t[k], t[(k + 1) % 3]
                if s[k]:
                    poly.append(a)
                if s[k] != s[(k + 1) % 3]:
                    poly.append(mid(a, b))
            out += [(poly[0], poly[k], poly[k + 1]) for k in range(1, len(poly) - 1)]
    used = sorted({i for t in out for i in t})
    m = {i: k for k, i in enumerate(used)}
    return np.array([v[i] for i in used]), [tuple(m[i] for i in t) for t in out]


def largest(v, faces, keep=0.03):
    """Drop the scraps a cut leaves: islands with under `keep` of the faces."""
    parent = list(range(len(v)))

    def root(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for f in faces:
        for i in f[1:]:
            parent[root(i)] = root(f[0])
    count = {}
    for f in faces:
        count[root(f[0])] = count.get(root(f[0]), 0) + 1
    ok = {r for r, n in count.items() if n >= keep * len(faces)}
    faces = [f for f in faces if root(f[0]) in ok]
    used = sorted({i for f in faces for i in f})
    m = {i: k for k, i in enumerate(used)}
    return np.array([v[i] for i in used]), [tuple(m[i] for i in f) for f in faces]


def border(faces):
    count = {}
    for f in faces:
        for i in range(len(f)):
            count[(f[i], f[(i + 1) % len(f)])] = 1
    return [(a, b) for (a, b) in count if (b, a) not in count]


def facet(v, faces, target, edge_keep=0.35):
    """Collapse to about `target` triangles; torn borders keep their teeth."""
    rim = {i for e in border(faces) for i in e}
    kd = KDTree(max(1, len(rim)))
    for k, i in enumerate(sorted(rim)):
        kd.insert(Vector(v[i]), k)
    kd.balance()
    w = [1.0 if not rim else (edge_keep if kd.find(Vector(p))[2] < 0.012 else 1.0) for p in v]
    total = sum(len(f) - 2 for f in faces)
    return db.decimate(v, faces, min(1.0, target / total), w, symmetry=False)


class Garment:
    """Turns cut cloth into a skinned Mesh; `under` maps a cloth point to the dense body vertex it grew from."""

    def __init__(self, D, x):
        self.D, self.x = D, x
        self.kd = KDTree(len(x))
        for i, p in enumerate(x):
            self.kd.insert(Vector(p), i)
        self.kd.balance()

    def weights(self, p):
        tot = {}
        for _, i, d in self.kd.find_n(Vector(p), 5):
            for k, w in self.D.w[i].items():
                tot[k] = tot.get(k, 0.0) + w / (d + 0.003)
        return rigmod.clean_weights(tot)

    def mesh(self, name, v, faces, col, rng, tag, amount=0.07, lip=0.0035, lip_col=0.72):
        """col(centroid, normal) -> colour. The torn border turns in by `lip`, which gives the cloth its thickness."""
        m = Mesh(name)
        for p in v:
            m.v(Vector(p), self.weights(p), tag)
        fn = m_normals(v, faces)
        vn = np.zeros((len(v), 3))
        for f, n in zip(faces, fn):
            for i in f:
                vn[i] += n
        vn /= np.maximum(np.linalg.norm(vn, axis=1, keepdims=True), 1e-9)
        for f, n in zip(faces, fn):
            cen = sum((np.asarray(v[i]) for i in f)) / len(f)
            nn = n / max(np.linalg.norm(n), 1e-12)
            m.f(f, jitter(col(cen, nn), rng, amount), CLOTH, tag)
        if lip:
            inner = {}
            for a, b in border(faces):
                for i in (a, b):
                    if i not in inner:
                        inner[i] = m.v(Vector(np.asarray(v[i]) - vn[i] * lip), m.wts[i], tag)
                c = col((np.asarray(v[a]) + np.asarray(v[b])) / 2, vn[a])
                m.f((b, a, inner[a], inner[b]), jitter(tuple(x * lip_col for x in c), rng, amount), CLOTH, tag)
        return m


def m_normals(v, faces):
    v = np.asarray(v)
    out = []
    for f in faces:
        n = np.zeros(3)
        for k in range(1, len(f) - 1):
            n += np.cross(v[f[k]] - v[f[0]], v[f[k + 1]] - v[f[0]])
        out.append(n)
    return out


def star(p, centre, normal, ru, rv, turn, teeth, seed, jag=0.35):
    """Field of a torn hole: negative inside. An ellipse (ru, rv) in the plane of `normal`, turned, with uneven teeth."""
    n = np.array(normal, float)
    n /= np.linalg.norm(n)
    u = np.cross((0, 0, 1.0), n)
    u /= max(np.linalg.norm(u), 1e-9)
    w = np.cross(n, u)
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    u, w = u * c + w * s, w * c - u * s
    d = p - np.array(centre, float)
    a, b, h = d @ u / ru, d @ w / rv, d @ n
    t = np.arctan2(b, a)
    r = np.hypot(a, b) / (1 + zigzag(teeth, jag, seed)(t))
    f = (r - 1) * min(ru, rv)
    return np.where(np.abs(h) < 0.05, f, 1.0)


def slit(p, a, b, width, seed):
    """Field of a tear from a (open, `width` wide) to b (closed): negative inside."""
    a, b = np.array(a, float), np.array(b, float)
    ab = b - a
    t = (p - a) @ ab / (ab @ ab)
    d = np.linalg.norm(p - (a + np.clip(t, 0, 1)[:, None] * ab), axis=1)
    rng = random.Random(seed)
    ks = np.linspace(0, 1, 7)
    ws = np.array([width * (1 - k) * rng.uniform(0.65, 1.2) for k in ks])
    return d - np.interp(np.clip(t, 0, 1), ks, ws)


def settle(garment, body, poses, skin, log, clear=0.002, rounds=5, most=0.010, over=None):
    """Lift the cloth where the skin is seen coming through it in any of the poses.

    body: list of (verts, wts, tris) that must stay under the cloth; over: another garment that may hide it as well.
    A sample of skin that lies under cloth at rest is at fault when, posed, no cloth lies within 60 mm over it and this
    garment lies within 25 mm behind it. The cloth triangle behind it moves out at rest, by no more than `most` in all."""
    gm = garment
    start = [v.copy() for v in gm.verts]
    gt = [t[:3] for t in gm.triangles()]
    ot = [t[:3] for t in over.triangles()] if over else None
    mats = [P.matrices() if P else None for P in poses]
    pose = lambda v, w, m: skin(v, w, m) if m else v
    samples, posed = [], []
    rest = BVHTree.FromPolygons(gm.verts, gt)
    for k, (v, w, tris) in enumerate(body):
        vn = [Vector((0, 0, 0)) for _ in v]
        for a, b, c in tris:
            n = (v[b] - v[a]).cross(v[c] - v[a])
            for i in (a, b, c):
                vn[i] += n
        for t in tris:
            a, b, c = t
            for q in ((1 / 3, 1 / 3, 1 / 3), (0.8, 0.1, 0.1), (0.1, 0.8, 0.1), (0.1, 0.1, 0.8)):
                p = v[a] * q[0] + v[b] * q[1] + v[c] * q[2]
                n = (vn[a] * q[0] + vn[b] * q[1] + vn[c] * q[2]).normalized()
                if rest.ray_cast(p - n * 0.004, n, 0.07)[0] is not None:
                    samples.append((k, t, q))
        posed.append([pose(v, w, m) for m in mats])
    hides = [BVHTree.FromPolygons(pose(over.verts, over.wts, m), ot) for m in mats] if over else None
    best = None
    for r in range(rounds + 1):
        move, worst, count = {}, 0.0, 0
        for j, m in enumerate(mats):
            tree = BVHTree.FromPolygons(pose(gm.verts, gm.wts, m), gt)
            for k, (a, b, c), q in samples:
                v = posed[k][j]
                n = (v[b] - v[a]).cross(v[c] - v[a])
                if n.length < 1e-10:
                    continue
                n.normalize()
                p = v[a] * q[0] + v[b] * q[1] + v[c] * q[2]
                hit = tree.ray_cast(p + n * clear, n, 0.06)
                if hit[0] is not None or (hides and hides[j].ray_cast(p - n * 0.0005, n, 0.06)[0] is not None):
                    continue
                loc, nor, idx, d = tree.ray_cast(p + n * clear, -n, 0.025 + clear)
                if loc is None or nor.dot(n) < 0.2:
                    continue
                if d > clear:
                    count += 1
                    worst = max(worst, d - clear)
                for i in gt[idx]:
                    move[i] = max(move.get(i, 0.0), min(d, 0.010))
        log("cloth %s round %d: skin seen through at %d samples of %d, deepest %.1f mm; %d vertices to lift" % (gm.name, r, count, len(samples) * len(poses), worst * 1000, len(move)))
        if best is None or count < best[0]:
            best = (count, [v.copy() for v in gm.verts], r)
        if not move or r == rounds:
            break
        vn = gm.vertex_normals()
        ring = {}
        for t in gt:
            for i in t:
                ring.setdefault(i, set()).update(t)
        soft = {i: max(move.get(i, 0.0), 0.5 * max((move.get(j, 0.0) for j in js), default=0.0)) for i, js in ring.items()}
        for i, d in soft.items():
            if d > 0:
                q = gm.verts[i] + vn[i] * (d * 0.8 + 0.0003) - start[i]
                gm.verts[i] = start[i] + (q if q.length < most else q * (most / q.length))
    gm.verts = best[1]
    log("cloth %s keeps round %d" % (gm.name, best[2]))
    return gm
