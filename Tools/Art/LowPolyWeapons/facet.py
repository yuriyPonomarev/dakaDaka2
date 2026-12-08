"""The gauntlets' mosaic for a weapon mesh: small, roughly even triangles, each slightly tilted and slightly re-tinted.

The gauntlet plates are shells over the refined body: about 0.3-0.7 cm triangles of every orientation on curved
surfaces, so under the shader's flat facets every triangle catches the light a little differently (hammered steel).
The weapons were built from long loft strips (2-4 cm slivers on flat planes), which show none of that. mosaic():
  * fan-triangulates every face, then splits each triangle's longest edge (in every triangle sharing that edge, so
    no crack opens) until no edge is longer than the target size of its surface kind;
  * moves every vertex along its normal by a small random amount, relative to its shortest edge, so the facets tilt;
  * gives every triangle its own colour, the original face colour jittered (the gauntlets' per-face tint).
The grain coordinate (m.gr) is interpolated at new vertices and not displaced: the grain stays on the surface.
"""
import random

from mathutils import Vector

from lpmesh import jitter

WOOD, METAL, CLOTH = 1, 2, 5

SIZE = {METAL: 0.011, WOOD: 0.014, CLOTH: 10.0}       # longest edge after splitting, m (leather and cord keep their faces,
                                                     # as the gauntlets' glove; screen size: weapons sit about twice as far
                                                     # from the eye as the gauntlet, so build.py scales these by ~2)
TILT = {METAL: 0.11, WOOD: 0.06, CLOTH: 0.035}       # displacement / shortest edge at a vertex
TINT = {METAL: 0.06, WOOD: 0.05, CLOTH: 0.05}        # per-triangle colour jitter


def mosaic(m, rng=None, size=None, tilt=None, tint=None, scale=1.0):
    rng = rng or random.Random(m.name)
    size = dict(SIZE, **(size or {}))
    tilt = dict(TILT, **(tilt or {}))
    tint = dict(TINT, **(tint or {}))
    gr = getattr(m, "gr", {})
    P = [Vector(v) for v in m.verts]
    G = [Vector(gr.get(i, v)) for i, v in enumerate(m.verts)]
    tris, base, kinds = [], [], []
    for fi, f in enumerate(m.faces):
        for k in range(1, len(f) - 1):
            tris.append((f[0], f[k], f[k + 1]))
            base.append(m.cols[fi])
            kinds.append(m.kinds[fi])

    def key(a, b):
        return (a, b) if a < b else (b, a)

    def length(e):
        return (P[e[0]] - P[e[1]]).length

    for _ in range(12):
        marked = set()
        for t, kd in zip(tris, kinds):
            limit = size.get(kd, 0.013) * scale
            es = [key(t[0], t[1]), key(t[1], t[2]), key(t[2], t[0])]
            e = max(es, key=length)
            if length(e) > limit:
                # a thin strip (a bevel, a band) shows no mosaic: it splits only where a neighbour asks
                a, b, c = (P[i] for i in t)
                width = (b - a).cross(c - a).length / length(e)
                if width > 0.3 * limit:
                    marked.add(e)
        if not marked:
            break
        mid = {}
        for e in marked:
            mid[e] = len(P)
            P.append((P[e[0]] + P[e[1]]) / 2)
            G.append((G[e[0]] + G[e[1]]) / 2)
        out_t, out_b, out_k = [], [], []
        for t, b, kd in zip(tris, base, kinds):
            a, bb, c = t
            ms = [mid.get(key(a, bb)), mid.get(key(bb, c)), mid.get(key(c, a))]
            n = sum(x is not None for x in ms)
            if n == 0:
                kids = [t]
            elif n == 3:
                m0, m1, m2 = ms
                kids = [(a, m0, m2), (m0, bb, m1), (m2, m1, c), (m0, m1, m2)]
            else:
                # rotate so the first split edge comes first: corners (p, q, r), split p-q at x, maybe q-r at y, r-p at z
                for r in range(3):
                    if ms[r] is not None and (n == 1 or ms[(r + 1) % 3] is not None or ms[(r + 2) % 3] is None):
                        break
                p, q, s = (t[r], t[(r + 1) % 3], t[(r + 2) % 3])
                x, y, z = ms[r], ms[(r + 1) % 3], ms[(r + 2) % 3]
                if n == 1:
                    kids = [(p, x, s), (x, q, s)]
                elif y is not None:          # p-q and q-r split: the corner q, then the quad (p, x, y, s)
                    kids = [(x, q, y)] + _quad(P, p, x, y, s)
                else:                        # p-q and r-p split: the corner p, then the quad (x, q, s, z)
                    kids = [(p, x, z)] + _quad(P, x, q, s, z)
            out_t += kids
            out_b += [b] * len(kids)
            out_k += [kd] * len(kids)
        tris, base, kinds = out_t, out_b, out_k

    # tilt: every vertex along its normal, relative to its shortest edge (thin rods and rivets barely move)
    normal = [Vector((0, 0, 0)) for _ in P]
    shortest = [1e9] * len(P)
    factor = [1e9] * len(P)
    for t, kd in zip(tris, kinds):
        a, b, c = (P[i] for i in t)
        n = (b - a).cross(c - a)
        for i in t:
            normal[i] += n
            factor[i] = min(factor[i], tilt.get(kd, 0.04))
        for i, j in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
            d = (P[i] - P[j]).length
            shortest[i] = min(shortest[i], d)
            shortest[j] = min(shortest[j], d)
    moved = []
    for i, p in enumerate(P):
        n = normal[i]
        if n.length < 1e-12 or shortest[i] > 1e8:
            moved.append(p)
            continue
        moved.append(p + n.normalized() * (rng.uniform(-1.0, 1.0) * factor[i] * shortest[i]))

    m.verts = moved
    m.wts = [{} for _ in moved]
    m.vtag = [None] * len(moved)
    m.gr = {i: g for i, g in enumerate(G)}
    m.faces = tris
    m.cols = [jitter(b, rng, tint.get(kd, 0.05), 0.008) for b, kd in zip(base, kinds)]
    m.kinds = kinds
    m.tags = [None] * len(tris)
    return m


def _quad(P, a, b, c, d):
    """The quad a-b-c-d (in winding order) as two triangles over its shorter diagonal."""
    if (P[a] - P[c]).length <= (P[b] - P[d]).length:
        return [(a, b, c), (a, c, d)]
    return [(a, b, d), (b, c, d)]
