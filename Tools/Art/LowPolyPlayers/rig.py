"""Player rig at rest (human_rest.json) for the low-poly class models.

Everything in this folder works in Blender space: metres, z up, the character faces +Y, its LEFT side is -X.
Unity (x, y, z) <-> Blender (x, z, y); the swap flips handedness, so triangle winding is reversed on export.
"""
import json
from pathlib import Path

import numpy as np
from mathutils import Vector, Matrix, Quaternion
from mathutils.bvhtree import BVHTree

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
SRC = ROOT / "SourceArt/Original/LowPolyPlayers"
REST = SRC / "human_rest.json"

ARM_CHAIN = ("upperarm", "lowerarm", "wrist", "finger", "metacarpal")


def u2b(p):
    return Vector((p[0], p[2], p[1]))


class Rig:
    def __init__(self):
        d = json.loads(REST.read_text())
        self.raw_bones = d["bones"]
        self.pos = {b["name"]: u2b(b["p"]) for b in d["bones"]}
        self.parent = {b["name"]: b["parent"] for b in d["bones"]}
        self.human = {b["human"]: b["name"] for b in d["bones"] if b["human"]}
        m = d["meshes"][0]
        self.mesh_bones = m["bones"]
        v = np.array(m["v"], dtype=float).reshape(-1, 3)
        self.v = v[:, [0, 2, 1]].copy()
        n = np.array(m["n"], dtype=float).reshape(-1, 3)
        self.n = n[:, [0, 2, 1]].copy()
        t = np.array(m["submeshes"][0], dtype=int).reshape(-1, 3)
        self.t = t[:, [0, 2, 1]].copy()          # reversed winding: outward normals in right-handed space
        self.w = np.array(m["w"], dtype=float).reshape(-1, 4, 2)
        dom = self.w[:, 0, 0].astype(int)
        self.dom = [self.mesh_bones[i] for i in dom]
        # the eyes are separate balls inside the head: never sample them
        self.tri_dom = [self.dom[a] for a in self.t[:, 0]]
        self.body_tris = [i for i, b in enumerate(self.tri_dom) if not b.startswith("eye.")]
        self._bvh = {}
        self.full = self.bvh("full", lambda b, c: True)

    def bvh(self, key, keep=None):
        """BVH over the reference triangles whose (dominant bone, centroid) pass `keep`."""
        if key in self._bvh:
            return self._bvh[key]
        tris = []
        for i in self.body_tris:
            a, b, c = self.t[i]
            cen = Vector((self.v[a] + self.v[b] + self.v[c]) / 3.0)
            if keep(self.tri_dom[i], cen):
                tris.append(i)
        verts = [Vector(p) for p in self.v]
        tree = BVHTree.FromPolygons(verts, [tuple(int(x) for x in self.t[i]) for i in tris])
        self._bvh[key] = (tree, tris)
        return self._bvh[key]

    def round_trip_check(self):
        """Outward normals after the axis swap + winding flip (the body's own normals agree with the faces)."""
        a, b, c = (self.v[self.t[:, k]] for k in range(3))
        fn = np.cross(b - a, c - a)
        agree = float((np.einsum("ij,ij->i", fn, self.n[self.t[:, 0]]) > 0).mean())
        # and they point away from the body's vertical axis on the torso
        cen = (a + b + c) / 3.0
        sel = (cen[:, 2] > 1.0) & (cen[:, 2] < 1.3) & (np.abs(cen[:, 0]) < 0.2)
        out = float((np.einsum("ij,ij->i", fn[sel, :2], cen[sel, :2] - np.array([0.0, -0.02])) > 0).mean())
        return agree, out

    def weights_at(self, p):
        """Reference skin weights at the reference surface point nearest to p, as {bone name: weight} (max 4)."""
        tree, tris = self.full
        loc, _, idx, _ = tree.find_nearest(Vector(p))
        tri = self.t[tris[idx]]
        a, b, c = (Vector(self.v[i]) for i in tri)
        # barycentric coordinates of loc
        v0, v1, v2 = b - a, c - a, loc - a
        d00, d01, d11, d20, d21 = v0.dot(v0), v0.dot(v1), v1.dot(v1), v2.dot(v0), v2.dot(v1)
        den = d00 * d11 - d01 * d01
        if abs(den) < 1e-18:
            bary = (1.0, 0.0, 0.0)
        else:
            vv = (d11 * d20 - d01 * d21) / den
            ww = (d00 * d21 - d01 * d20) / den
            bary = (max(0.0, 1 - vv - ww), max(0.0, vv), max(0.0, ww))
        out = {}
        for k, vi in enumerate(tri):
            for bi, wt in self.w[vi]:
                if wt > 0:
                    name = self.mesh_bones[int(bi)]
                    out[name] = out.get(name, 0.0) + wt * bary[k]
        return clean_weights(out)

    def ray_in(self, tree, origin, direction, dist=3.0):
        """First front-facing hit travelling along direction, or None."""
        direction = Vector(direction).normalized()
        loc, nor, idx, d = tree.ray_cast(Vector(origin), direction, dist)
        if loc is None or nor.dot(direction) > 0:
            return None
        return loc


def clean_weights(w, limit=4):
    items = sorted(((v, k) for k, v in w.items() if v > 1e-4), reverse=True)[:limit]
    s = sum(v for v, _ in items)
    return {k: v / s for v, k in items}


def blend_weights(pairs):
    out = {}
    for w, f in pairs:
        for k, v in w.items():
            out[k] = out.get(k, 0.0) + v * f
    return clean_weights(out)


def mirror_name(name):
    if name.endswith(".L"):
        return name[:-2] + ".R"
    if name.endswith(".R"):
        return name[:-2] + ".L"
    return name
