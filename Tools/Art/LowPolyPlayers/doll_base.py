"""The player doll's skin: the rig's own surface at full density, sculpted, then cut down to facets.

Source: Assets/Emberdelve/Art/ThirdParty/Innerscene/Human/Source.glb (MakeHuman, CC0), the body every clip of the
project is authored on. Its skin weights come along, so the doll bends where the rig bends.
Blender space as in rig.py: z up, the character faces +Y, its left side is -X.
"""
import math

import bpy
import bmesh
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

import rig as rigmod

GLB = rigmod.ROOT / "Assets/Emberdelve/Art/ThirdParty/Innerscene/Human/Source.glb"


class Dense:
    """v (n,3), faces (lists of vertex ids), w (list of {bone: weight}), n (vertex normals), nb (neighbour arrays)."""

    def finish(self):
        self.tris = [(f[0], f[k], f[k + 1]) for f in self.faces for k in range(1, len(f) - 1)]
        self.tri = np.array(self.tris)
        edges = set()
        for f in self.faces:
            for i in range(len(f)):
                a, b = f[i], f[(i + 1) % len(f)]
                edges.add((a, b) if a < b else (b, a))
        self.edges = np.array(sorted(edges))
        self.deg = np.bincount(self.edges.ravel(), minlength=len(self.v)).astype(float)
        self.normals()
        return self

    def normals(self):
        a, b, c = (self.v[self.tri[:, k]] for k in range(3))
        fn = np.cross(b - a, c - a)
        n = np.zeros_like(self.v)
        for k in range(3):
            np.add.at(n, self.tri[:, k], fn)
        self.n = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
        return self.n

    def smooth(self, x, times=1, k=0.5):
        """Laplacian smoothing of any per-vertex array."""
        e = self.edges
        for _ in range(times):
            s = np.zeros_like(x)
            np.add.at(s, e[:, 0], x[e[:, 1]])
            np.add.at(s, e[:, 1], x[e[:, 0]])
            d = np.maximum(self.deg, 1.0)
            x = x * (1 - k) + k * s / (d[:, None] if x.ndim > 1 else d)
        return x

    def tree(self):
        return BVHTree.FromPolygons([Vector(p) for p in self.v], self.tris)

    def sub(self, keep):
        """The part of the surface whose vertices all pass keep (bool array)."""
        out = Dense()
        idx = -np.ones(len(self.v), dtype=int)
        faces = [f for f in self.faces if all(keep[i] for i in f)]
        used = sorted({i for f in faces for i in f})
        idx[used] = np.arange(len(used))
        out.v = self.v[used].copy()
        out.w = [self.w[i] for i in used]
        out.faces = [tuple(int(idx[i]) for i in f) for f in faces]
        return out.finish()


def load_dense():
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(GLB))
    new = [o for o in bpy.data.objects if o not in before]
    body = next(o for o in new if o.name.startswith("base_male_body") and o.type == "MESH" and len(o.data.vertices) > 20000)
    names = {g.index: g.name for g in body.vertex_groups}
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bm.transform(body.matrix_world)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
    bmesh.ops.join_triangles(bm, faces=list(bm.faces), angle_face_threshold=3.14, angle_shape_threshold=3.14)
    lay = bm.verts.layers.deform.verify()
    bm.verts.ensure_lookup_table()
    D = Dense()
    D.v = np.array([(-v.co.x, -v.co.y, v.co.z) for v in bm.verts])        # the source faces -Y
    D.w = [rigmod.clean_weights({names[g]: w for g, w in v[lay].items()}) for v in bm.verts]
    D.faces = [tuple(v.index for v in f.verts) for f in bm.faces]
    bm.free()
    for o in new:
        bpy.data.objects.remove(o, do_unlink=True)
    return D.finish()


def seg_dist(p, a, b):
    ab = b - a
    t = np.clip(((p - a) @ ab) / max(ab @ ab, 1e-12), 0, 1)
    return np.linalg.norm(p - (a + t[:, None] * ab), axis=1)


def step(a, b, x):
    t = np.clip((np.asarray(x, dtype=float) - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# How much heavier than the lean source the fighter is: metres outwards along the normal, by height on the trunk and by
# the share of the bone on the limbs. Our own numbers; the forearm ends at nothing before the project's hand begins.
BUILD = {"trunk": ((0.84, 0.014), (0.95, 0.019), (1.04, 0.018), (1.14, 0.015), (1.24, 0.011), (1.34, 0.011), (1.43, 0.011), (1.49, 0.009), (1.54, 0.005), (1.60, 0.003), (1.66, 0.0)),
         "upperarm": ((0.0, 0.010), (0.3, 0.013), (0.7, 0.012), (1.0, 0.006)), "lowerarm": ((0.0, 0.006), (0.25, 0.010), (0.5, 0.006), (0.70, 0.0)),
         "upperleg": ((0.0, 0.017), (0.4, 0.016), (0.8, 0.009), (1.0, 0.006)), "lowerleg": ((0.0, 0.005), (0.28, 0.009), (0.6, 0.004), (0.85, 0.0))}


def heavier(D, R, log=print):
    """The fighter's build: a thick neck and waist, broad hips, heavy limbs. The joints stay where the rig has them."""
    p, n = D.v, D.smooth(D.n, 4)
    n = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    share = lambda *keys: np.array([sum(x for k, x in w.items() if k.startswith(keys)) for w in D.w])
    d = np.interp(p[:, 2], *zip(*BUILD["trunk"])) * np.clip(share("root", "pelvis", "spine", "neck", "clavicle", "shoulder", "breast"), 0, 1)
    for name, end in (("upperarm", "lowerarm01"), ("lowerarm", "wrist"), ("upperleg", "lowerleg01"), ("lowerleg", "foot")):
        w = share(name)
        for sfx, sx in ((".L", -1), (".R", 1)):
            a, b = np.array(R.pos[name + "01" + sfx]), np.array(R.pos[end + sfx])
            t = (p - a) @ (b - a) / ((b - a) @ (b - a))
            d += np.where(p[:, 0] * sx > 0, w * np.interp(t, *zip(*BUILD[name])), 0)
    inner = np.clip(-n[:, 0] * np.sign(p[:, 0]), 0, 1) * (p[:, 2] < 1.0)            # the thighs keep their gap
    face = step(1.545, 1.575, p[:, 2]) * step(0.045, 0.085, p[:, 1])               # chin and mouth belong to doll.face
    d = D.smooth(d * (1 - 0.6 * inner) * (1 - face), 6) * (1 - face)
    D.v = p + n * d[:, None]
    D.normals()
    log("doll build: up to +%.1f mm" % (d.max() * 1000))


def sculpt(D, R, log=print):
    """Muscle and bone landmarks over the smooth source: capsules (a, b, reach, height), mirrored. Negative heights
    are furrows. A lean, hard-worked man; nothing moves more than 9 mm, so garments made for the rig still fit."""
    P = lambda n: np.array(R.pos[n])
    S, E, W = P("upperarm01.L"), P("lowerarm01.L"), P("wrist.L")
    H, K, A = P("upperleg01.L"), P("lowerleg01.L"), P("foot.L")
    L = lambda a, b, t: a + (b - a) * t
    X, Y, Z = np.eye(3)
    tree = D.tree()

    def at(x, z, side=1):
        """A point on the skin: front (side 1) or back (-1) of the trunk at x, z."""
        h = tree.ray_cast(Vector((x, 0.7 * side, z)), Vector((0, -side, 0)), 1.5)[0]
        return np.array(h)

    C = [
        # shoulder girdle
        (at(-0.025, 1.462), at(-0.155, 1.482), 0.016, 0.0050), (at(-0.05, 1.487), at(-0.12, 1.497), 0.016, -0.0040),
        (S + 0.045 * Y - 0.012 * X, L(S, E, 0.42) + 0.028 * Y - 0.02 * X, 0.045, 0.0065),
        (S - 0.045 * Y - 0.012 * X, L(S, E, 0.42) - 0.028 * Y - 0.02 * X, 0.045, 0.0060),
        (S - 0.05 * X + 0.02 * Z, L(S, E, 0.40) - 0.036 * X + 0.012 * Z, 0.045, 0.0060),
        # arm: biceps, triceps, the groove between them, brachioradialis, flexors
        (L(S, E, 0.42) + 0.035 * Y, L(S, E, 0.82) + 0.032 * Y, 0.036, 0.0080), (L(S, E, 0.35) - 0.036 * Y, L(S, E, 0.72) - 0.034 * Y, 0.036, 0.0070),
        (L(S, E, 0.40) - 0.03 * X + 0.03 * Z, L(S, E, 0.75) - 0.028 * X + 0.028 * Z, 0.015, -0.0035),
        (L(S, E, 0.88) + 0.02 * Y - 0.024 * X, L(E, W, 0.38) - 0.03 * X + 0.012 * Z, 0.034, 0.0065),
        (L(E, W, 0.08) + 0.03 * X - 0.02 * Z, L(E, W, 0.42) + 0.022 * X - 0.02 * Z, 0.034, 0.0055),
        (E - 0.036 * Y, E - 0.036 * Y, 0.018, 0.0040),
        # chest and belly
        (at(-0.030, 1.385), at(-0.110, 1.395), 0.055, 0.0040), (at(-0.050, 1.330), at(-0.130, 1.335), 0.040, -0.0055), (at(0, 1.40), at(0, 1.27), 0.014, -0.0045),
        (at(-0.045, 1.268), at(-0.125, 1.275), 0.018, -0.0020), (at(0, 1.22), at(0, 1.05), 0.011, -0.0035),
        (at(-0.036, 1.215), at(-0.036, 1.195), 0.026, 0.0035), (at(-0.036, 1.155), at(-0.036, 1.13), 0.026, 0.0035),
        (at(-0.036, 1.09), at(-0.034, 1.06), 0.026, 0.0030), (at(-0.075, 1.20), at(-0.075, 1.05), 0.014, -0.0030),
        (at(-0.06, 1.235), at(-0.11, 1.17), 0.012, -0.0030), (at(-0.115, 1.0), at(-0.05, 0.93), 0.016, -0.0035),
        # back: spine furrow, erectors, scapula edge, trapezius
        (at(0, 1.42, -1), at(0, 1.03, -1), 0.016, -0.0055), (at(-0.035, 1.20, -1), at(-0.035, 1.03, -1), 0.028, 0.0045),
        (at(-0.065, 1.43, -1), at(-0.085, 1.29, -1), 0.018, 0.0045), (at(-0.075, 1.425, -1), at(-0.15, 1.43, -1), 0.018, 0.0040),
        (at(-0.14, 1.28, -1), at(-0.12, 1.16, -1), 0.045, 0.0050), (at(-0.03, 1.50, -1), at(-0.11, 1.48, -1), 0.035, 0.0045),
        # leg: quads, adductor side, hamstrings, kneecap, tibia edge, calf heads, ankle bones, Achilles
        (L(H, K, 0.25) + 0.075 * Y - 0.02 * X, L(H, K, 0.82) + 0.058 * Y - 0.02 * X, 0.050, 0.0060),
        (L(H, K, 0.62) + 0.05 * Y + 0.035 * X, L(H, K, 0.86) + 0.045 * Y + 0.035 * X, 0.034, 0.0070),
        (L(H, K, 0.35) - 0.07 * Y, L(H, K, 0.8) - 0.055 * Y, 0.045, 0.0045),
        (K + 0.052 * Y + 0.004 * Z, K + 0.052 * Y + 0.016 * Z, 0.024, 0.0050), (K + 0.045 * Y - 0.045 * Z, K + 0.045 * Y - 0.045 * Z, 0.016, 0.0040),
        (K + 0.045 * Y + 0.032 * X, K + 0.045 * Y + 0.032 * X, 0.016, -0.0035), (K + 0.045 * Y - 0.034 * X, K + 0.045 * Y - 0.034 * X, 0.016, -0.0035),
        (L(K, A, 0.15) + 0.046 * Y + 0.008 * X, L(K, A, 0.75) + 0.036 * Y + 0.006 * X, 0.014, 0.0030),
        (L(K, A, 0.18) - 0.05 * Y + 0.026 * X, L(K, A, 0.46) - 0.048 * Y + 0.022 * X, 0.038, 0.0075),
        (L(K, A, 0.16) - 0.05 * Y - 0.028 * X, L(K, A, 0.38) - 0.048 * Y - 0.024 * X, 0.038, 0.0065),
        # neck: the two sternomastoids and the notch between the collarbones
        (at(-0.012, 1.475), np.array([-0.055, 0.035, 1.60]), 0.013, 0.0035), (at(0, 1.478), at(0, 1.478), 0.014, -0.0050),
    ]
    p = D.v
    d = np.zeros(len(p))
    for a, b, r, h in C:
        a, b = np.array(a), np.array(b)
        for sx in (1, -1):
            m = np.array([sx, 1, 1])
            x = seg_dist(p, a * m, b * m) / r
            if sx == -1 and abs(a[0]) < 1e-6 and abs(b[0]) < 1e-6:
                continue
            d += np.where(x < 1, h * (1 - np.minimum(x, 1) ** 2) ** 2, 0)
    d = np.clip(d, -0.007, 0.009)
    D.v = p + D.n * d[:, None]
    D.normals()
    log("doll sculpt: %d vertices moved, -%.1f..+%.1f mm" % (int((np.abs(d) > 1e-5).sum()), -d.min() * 1000, d.max() * 1000))


def decimate(v, faces, ratio, weight=None, symmetry=True):
    """Collapse decimation; weight (0 keep .. 1 reduce freely) per vertex. Returns (verts, faces)."""
    me = bpy.data.meshes.new("dec")
    me.from_pydata([tuple(p) for p in v], [], [tuple(f) for f in faces])
    ob = bpy.data.objects.new("dec", me)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    mod = ob.modifiers.new("d", "DECIMATE")
    mod.ratio = ratio
    if symmetry:
        mod.use_symmetry = True
        mod.symmetry_axis = "X"
    if weight is not None:
        g = ob.vertex_groups.new(name="w")
        for q in range(0, 21):
            ids = np.nonzero(np.round(np.asarray(weight) * 20) == q)[0].tolist()
            if ids:
                g.add(ids, q / 20.0, "REPLACE")
        mod.vertex_group = "w"
        mod.vertex_group_factor = 1.0
    dg = bpy.context.evaluated_depsgraph_get()
    em = ob.evaluated_get(dg).to_mesh()
    out = np.array([tuple(x.co) for x in em.vertices]), [tuple(p.vertices) for p in em.polygons]
    ob.evaluated_get(dg).to_mesh_clear()
    bpy.data.objects.remove(ob, do_unlink=True)
    bpy.data.meshes.remove(me)
    return out


def regulate(v, faces, limit, tree, rounds=3, crease=math.radians(32)):
    """Split edges longer than limit(p) onto the dense surface, then flip edges that make a better pair of triangles.
    Keeps limbs free of the long slivers collapse leaves along them, which fold badly at the joints."""
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in v]
    for f in faces:
        for k in range(1, len(f) - 1):
            try:
                bm.faces.new((vs[f[0]], vs[f[k]], vs[f[k + 1]]))
            except ValueError:
                pass
    bm.normal_update()

    def quality(a, b, c):
        la, lb, lc = (b - c).length, (a - c).length, (a - b).length
        area = (b - a).cross(c - a).length
        return area / max(la * la + lb * lb + lc * lc, 1e-12)

    for _ in range(rounds):
        long = sorted((e for e in bm.edges if e.calc_length() > limit((e.verts[0].co + e.verts[1].co) / 2)), key=lambda e: -e.calc_length())
        for e in long:
            if not e.is_valid:
                continue
            mid = (e.verts[0].co + e.verts[1].co) / 2
            onplane = abs(e.verts[0].co.x) < 1e-5 and abs(e.verts[1].co.x) < 1e-5
            linked = list(e.link_faces)
            _, nv = bmesh.utils.edge_split(e, e.verts[0], 0.5)
            loc = tree.find_nearest(mid)[0]
            nv.co = loc if loc is not None and (loc - mid).length < 0.012 else mid
            if onplane:
                nv.co.x = 0
            for f in linked:
                if len(f.verts) > 3:
                    opp = max((x for x in f.verts if x is not nv and not any(ed.other_vert(x) is nv for ed in x.link_edges)), key=lambda x: 1, default=None)
                    if opp is not None:
                        bmesh.utils.face_split(f, nv, opp)
        bm.normal_update()
        for e in list(bm.edges):
            if not e.is_valid or len(e.link_faces) != 2 or any(len(f.verts) != 3 for f in e.link_faces):
                continue
            if e.calc_face_angle(9) > crease:
                continue
            a, b = e.verts
            c = next(x for x in e.link_faces[0].verts if x not in (a, b))
            d = next(x for x in e.link_faces[1].verts if x not in (a, b))
            if any(ed.other_vert(c) is d for ed in c.link_edges):
                continue
            now = min(quality(a.co, b.co, c.co), quality(a.co, b.co, d.co))
            new = min(quality(c.co, d.co, a.co), quality(c.co, d.co, b.co))
            n1, n2 = (d.co - c.co).cross(a.co - c.co), (b.co - c.co).cross(d.co - c.co)
            if new > now * 1.15 and n1.length > 1e-10 and n2.length > 1e-10 and n1.normalized().dot(n2.normalized()) > 0.85:
                r = bmesh.utils.edge_rotate(e, True)
                if r is not None:
                    for f in r.link_faces:
                        f.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.verts.index_update()
    out = np.array([tuple(x.co) for x in bm.verts]), [tuple(x.index for x in f.verts) for f in bm.faces]
    bm.free()
    return out


class Weights:
    """Skin weights at a point: the source's own, averaged over the nearest dense vertices."""

    def __init__(self, D, rest_v):
        self.D = D
        self.kd = KDTree(len(rest_v))
        for i, p in enumerate(rest_v):
            self.kd.insert(Vector(p), i)
        self.kd.balance()

    def at(self, p, n=4, only=None):
        near = self.kd.find_n(Vector(p), n)
        tot = {}
        for _, i, d in near:
            f = 1.0 / (d + 0.002)
            for k, x in self.D.w[i].items():
                if only is None or only(k):
                    tot[k] = tot.get(k, 0.0) + x * f
        return rigmod.clean_weights(tot) if tot else None
