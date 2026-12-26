"""Builds the player doll: a bare man in a torn undershirt and torn trousers, the body worn gear will go over.

Run from the checkout root (headless, about 40 s):
  blender.exe -b --factory-startup --python-exit-code 9 --python Tools/Art/LowPolyPlayers/doll.py [-- nosettle]
Writes SourceArt/Original/LowPolyPlayers/PlayerDoll.blend and PlayerDoll_parts.json.
The cloth is fitted to frames of the game itself, PlayerDoll_poses.npz: after a change of the animations write poses.bin with
Tools/Art/PlayerDollReview.cs (mode poses), choose the frames again with `-- poses <its folder>`, then build.

Parts are named by the slot that replaces them (EquippedArmorView): Body always shows, HoodHair goes under head gear,
CuirassShirt under chest gear, TrouserRags under leg gear. The hands are the project's own Hands_Bare models.
Marker lines in the log start with "LP ".
"""
import math
import random
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import bpy
import bmesh
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

import doll_base as db
import doll_cloth as dc
import hands as handmod
import pose as posemod
import rig as rigmod
import scene as scn
from lpmesh import Mesh, CLOTH, SKIN, jitter, loft, mirrored

NAME = "PlayerDoll"
T0 = time.time()

SKIN_C = (0.44, 0.300, 0.228)
HAIR_C = (0.075, 0.055, 0.042)
LINEN = (0.250, 0.226, 0.186)
WOOL = (0.138, 0.094, 0.061)
BRAIES = (0.150, 0.122, 0.092)
PATCH_S = (0.165, 0.130, 0.090)
PATCH_T = (0.185, 0.165, 0.130)
THREAD = (0.050, 0.040, 0.030)
CORD = (0.235, 0.185, 0.115)
GRIME = (0.115, 0.090, 0.068)
WRIST_CUT = (0.775, 0.835)      # body skin ends / hand model starts, along elbow -> wrist


def log(*a):
    print("LP", *a, "[%.0f s]" % (time.time() - T0), flush=True)


def mix(a, b, t):
    t = min(1.0, max(0.0, t))
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def mul(c, k):
    return tuple(x * k for x in c)


def step(a, b, x):
    t = np.clip((np.asarray(x, dtype=float) - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------------------------------------------------------- skin

def forearm_t(p, R, sfx):
    E, W = np.array(R.pos["lowerarm01" + sfx]), np.array(R.pos["wrist" + sfx])
    a = W - E
    return (np.asarray(p) - E) @ a / (a @ a)


def skin_colour(p, rng):
    """Bare skin at p: darker and greyer with dirt at the feet, knees, elbows and neck, uneven all over."""
    x, y, z = p
    c = SKIN_C
    q = np.array([p])
    blot = float(dc.noise3(q, 0.055, 3)[0]) * 0.6 + float(dc.noise3(q, 0.022, 5)[0]) * 0.4
    dirt = 0.10 + 0.62 * float(1 - step(0.02, 0.34, z)) + 0.20 * float(step(0.42, 0.52, z) * (1 - step(0.55, 0.62, z)))
    if z > 1.45:
        dirt = 0.10 + 0.16 * float(1 - step(1.50, 1.57, z))
    if abs(x) > 0.34:
        dirt = 0.20 + 0.18 * float(step(0.40, 0.52, abs(x)))
    c = mix(c, GRIME, dirt * step(0.25, 0.85, blot))
    if 0.45 < z < 0.56 or abs(x) > 0.53:                    # blood nearer the skin at knees and fingers
        c = (c[0] * 1.03, c[1] * 0.94, c[2] * 0.92)
    return c


def face_colour(p, n, c):
    """Lips, stubble, eye sockets and the hair's shadow on the scalp."""
    x, y, z = abs(p[0]), p[1], p[2]
    if hair_field(np.array([p]))[0] > -0.001:
        return mix(HAIR_C, SKIN_C, 0.10)
    if y > 0.128 and x < 0.0215 * (1 - ((z - 1.600) / 0.0125) ** 2) and 1.590 < z < 1.6085:
        return (0.285, 0.172, 0.140) if z > 1.600 else (0.325, 0.205, 0.165)
    if y > 0.118 and 0.012 < x < 0.050 and 1.652 < z < 1.690:
        return mul(c, 0.70)
    if y > 0.125 and 0.018 < x < 0.036 and 1.606 < z < 1.632 and abs(x - 0.019 - (1.632 - z) * 0.35) < 0.0045:
        return mul(c, 0.72)
    if y > 0.03 and 1.545 < z:
        top = 1.617 if x < 0.030 else 1.606 + 0.55 * (x - 0.030)
        if z < top and (y > 0.075 or z < 1.60):
            grey = 0.040 * float(step(0.0, 0.8, dc.noise3(np.array([p]), 0.012, 6)[0])) + (0.030 if z < 1.585 else 0)      # grey in the stubble, most on the chin
            return (c[0] * 0.46 + 0.056 + grey, c[1] * 0.46 + 0.049 + grey, c[2] * 0.46 + 0.046 + grey)
    return c


def bisect(v, faces, planes):
    """Cut edges into the mesh along the planes (point, normal), keeping both sides."""
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in v]
    for f in faces:
        try:
            bm.faces.new([vs[i] for i in f])
        except ValueError:
            pass
    for co, no in planes:
        bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), dist=0.004, plane_co=co, plane_no=no)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.verts.index_update()
    out = np.array([tuple(x.co) for x in bm.verts]), [tuple(x.index for x in f.verts) for f in bm.faces]
    bm.free()
    return out


def face(D):
    """Ages the smooth source face: heavier brow and jaw, hollow cheeks, a thicker neck. Mirrored; metres."""
    v, n = D.v, D.n
    p = np.column_stack([np.abs(v[:, 0]), v[:, 1], v[:, 2]])
    d = np.zeros(len(v))
    for a, b, r, h in (((0.008, 0.155, 1.697), (0.040, 0.143, 1.703), 0.013, 0.0032), ((0.0, 0.153, 1.570), (0.012, 0.150, 1.566), 0.018, 0.0032), ((0.030, 0.128, 1.566), (0.056, 0.075, 1.592), 0.022, 0.0045),
                       ((0.044, 0.118, 1.618), (0.052, 0.098, 1.598), 0.020, -0.0040), ((0.050, 0.118, 1.652), (0.062, 0.092, 1.655), 0.014, 0.0025), ((0.0, 0.160, 1.672), (0.0, 0.170, 1.645), 0.008, 0.0022),
                       ((0.016, 0.158, 1.622), (0.028, 0.148, 1.600), 0.007, -0.0016), ((0.045, 0.02, 1.52), (0.052, 0.03, 1.575), 0.050, 0.0045), ((0.0, 0.066, 1.512), (0.0, 0.070, 1.528), 0.014, 0.0045),
                       ((0.006, 0.152, 1.700), (0.046, 0.138, 1.704), 0.012, 0.0022), ((0.058, 0.070, 1.590), (0.064, 0.040, 1.618), 0.024, 0.0042), ((0.0, 0.158, 1.566), (0.016, 0.152, 1.564), 0.016, 0.0020),
                       # age: folds beside the mouth, bags under the eyes, sunk cheeks and temples, a furrow between the brows, loose jowls
                       ((0.019, 0.156, 1.632), (0.033, 0.142, 1.592), 0.0075, -0.0034), ((0.020, 0.146, 1.659), (0.040, 0.136, 1.657), 0.008, 0.0022), ((0.046, 0.115, 1.626), (0.056, 0.092, 1.612), 0.022, -0.0042),
                       ((0.062, 0.095, 1.705), (0.066, 0.080, 1.720), 0.020, -0.0032), ((0.0, 0.160, 1.690), (0.0, 0.158, 1.704), 0.006, -0.0024), ((0.036, 0.128, 1.574), (0.046, 0.112, 1.576), 0.016, 0.0028)):
        x = db.seg_dist(p, np.array(a), np.array(b)) / r
        d += np.where(x < 1, h * (1 - np.minimum(x, 1) ** 2) ** 2, 0)
    v = v + n * d[:, None]
    # a nose broken long ago: the bridge pushed to his right and a knuckle on it (the one thing not mirrored)
    nose = np.exp(-((v[:, 2] - 1.658) / 0.016) ** 2) * np.exp(-(v[:, 0] / 0.013) ** 2) * step(0.128, 0.150, v[:, 1])
    v[:, 0] += 0.0042 * nose
    v[:, 1] += 0.0020 * nose
    D.v = v
    D.normals()


def tuck(body, cloths, depth=0.008):
    """Sink the skin that lies well under cloth, so that it stays under it when the joints bend."""
    trees = []
    for m in cloths:
        tris = [t[:3] for t in m.triangles()]
        rim = {i for e in dc.border(tris) for i in e}
        kd = dc.KDTree(max(1, len(rim)))
        for k, i in enumerate(rim):
            kd.insert(m.verts[i], k)
        kd.balance()
        trees.append((BVHTree.FromPolygons(m.verts, tris), kd))
    vn = body.vertex_normals()
    moved = 0
    for i, (p, n) in enumerate(zip(body.verts, vn)):
        if body.vtag[i] == ("hand",) or n.length < 0.5:
            continue
        k = 0.0
        for tree, kd in trees:
            if tree.ray_cast(p - n * 0.004, n, 0.06)[0] is not None:
                k = max(k, float(step(0.018, 0.055, kd.find(p)[2])))
        if k > 0:
            body.verts[i] = p - n * (depth * k)
            moved += 1
    log("skin under cloth: %d vertices sunk by up to %.0f mm" % (moved, depth * 1000))


def skin(D, R, W, tree):
    f = np.full(len(D.v), 1.0)
    for sfx, sx in ((".L", -1), (".R", 1)):
        t = forearm_t(D.v, R, sfx)
        side = (D.v[:, 0] * sx > 0.25) & (D.v[:, 2] > 0.7)
        f = np.where(side, (WRIST_CUT[0] - t) * 0.3, f)
    v, tris = dc.clip(D.v, D.tris, f)
    v, tris = dc.largest(v, tris)
    # keep more of the face, ears and toes than of the trunk under the shirt
    z, y, x = v[:, 2], v[:, 1], np.abs(v[:, 0])
    w = np.ones(len(v))
    w = np.where((z > 1.57) & (y > 0.085), 0.70, w)
    w = np.where((z < 0.05) & (y > 0.10), 0.85, w)
    v, faces = db.decimate(v, tris, 4300 / len(tris), w)
    knee, elbow = R.pos["lowerleg01.L"].z, R.pos["lowerarm01.L"]

    def limit(p):
        ax = abs(p.x)
        if p.z > 1.54 or p.z < 0.10:
            return 0.040
        if ax > 0.17 and p.z > 1.0:
            if ax > 0.25 and forearm_t(p if p.x < 0 else (-p.x, p.y, p.z), R, ".L") > 0.68:
                return 0.024
            return 0.046 if (Vector((-ax, p.y, p.z)) - elbow).length < 0.075 or p.z > 1.38 else 0.066
        if abs(p.z - knee) < 0.08:
            return 0.050
        return 0.095
    v, faces = db.regulate(v, faces, limit, tree, rounds=2)
    v, faces = bisect(v, faces, [(Vector((0, 0, 0.80)), Vector((0, 0, 1))), (Vector((0, 0, 1.012)), Vector((0, 0, 1)))])
    log("skin: %d triangles without hands" % sum(len(q) - 2 for q in faces))
    m = Mesh("Body")
    rng = random.Random(7)
    for p in v:
        q = Vector(p)
        if q.z < 0.0015:
            q.z = 0.0015
        m.v(q, W.at(p), ("skin",))
    soften(m, faces, R)
    fn = dc.m_normals(v, faces)
    for f, n in zip(faces, fn):
        c = sum((v[i] for i in f)) / len(f)
        if 0.80 < c[2] < 1.012 and abs(c[0]) < 0.24:
            m.f(f, jitter(mul(BRAIES, 0.80 + 0.2 * float(dc.noise3([c], 0.05)[0])), rng, 0.05), CLOTH, ("braies",))
            continue
        col = skin_colour(c, rng)
        if c[2] > 1.53:
            col = face_colour(c, n, col)
        m.f(f, jitter(col, rng, 0.035, 0.008), SKIN, ("skin",))
    return m


def soften(m, faces, R, reach=0.085, times=2):
    """Spread the bend of the armpit over more skin: average the weights with the neighbours' around it."""
    ring = [set() for _ in m.verts]
    for f in faces:
        for a, b in zip(f, list(f[1:]) + [f[0]]):
            ring[a].add(b)
            ring[b].add(a)
    pit = R.pos["upperarm01.L"] + Vector((0.035, 0, -0.075))
    near = {i: 1 - (Vector((-abs(p.x), p.y, p.z)) - pit).length / reach for i, p in enumerate(m.verts)}
    for _ in range(times):
        new = {i: rigmod.blend_weights([(m.wts[i], 1 - 0.6 * min(1, 2 * k))] + [(m.wts[j], 0.6 * min(1, 2 * k) / len(ring[i])) for j in ring[i]]) for i, k in near.items() if k > 0 and ring[i]}
        for i, w in new.items():
            m.wts[i] = w


class ArmStub:
    """What hands.ForearmWeights asks of a body: four forearm rings with the doll's own weights."""

    def __init__(self, R, W, tree):
        self.mesh = Mesh("stub")
        self.arm = {}
        for sfx in (".L", ".R"):
            E, Wr = R.pos["lowerarm01" + sfx], R.pos["wrist" + sfx]
            ax = (Wr - E).normalized()
            u = ax.cross(Vector((0, 0, 1))).normalized()
            q = ax.cross(u)
            rows = [None] * 5
            for t in (0.2, 0.47, 0.76, 1.0):
                c = E.lerp(Wr, t)
                ids = []
                for k in range(8):
                    d = u * math.cos(k * math.pi / 4) + q * math.sin(k * math.pi / 4)
                    p = tree.ray_cast(c + d * 0.12, -d, 0.12)[0] or c + d * 0.025
                    ids.append(self.mesh.v(p, W.at(p)))
                rows.append(ids)
            self.arm[sfx] = rows


def bare_hand(R, W, tree, target=1150):
    """The project's bare left hand on the doll's joints, cut at the wrist, its cut ring brought to the forearm's girth."""
    rng = random.Random(21)
    pal = {k: SKIN_C for k in handmod.KIND}
    pal["FP_Nail"] = mul(SKIN_C, 1.16)
    h = handmod.fitted_part(R, ArmStub(R, W, tree), ".L", "Hands_Bare_L", pal, rng, perp="hand")
    E, Wr = R.pos["lowerarm01.L"], R.pos["wrist.L"]
    ax = (Wr - E).normalized()
    L = (Wr - E).length
    v = []
    for p in h.verts:
        t = (p - E).dot(ax) / L
        c = E + ax * (t * L)
        d = p - c
        if t < 1.0 and d.length > 1e-6:
            hit = tree.ray_cast(c + d.normalized() * 0.09, -d.normalized(), 0.09)[0]
            if hit is not None:
                k = 1 - float(step(0.84, 1.0, t))
                p = c + d.normalized() * (d.length * (1 - k) + (hit - c).length * k)
        v.append(np.array(p))
    nails = [f for f, t, c in zip(h.faces, h.tags, h.cols) if c[0] > SKIN_C[0] * 1.08]
    nail_c = [sum((v[i] for i in f)) / len(f) for f in nails]
    tris = [t[:3] for t in h.triangles()]
    f = np.array([((Vector(p) - E).dot(ax) / L - WRIST_CUT[1]) * L for p in v])
    cv, ct = dc.clip(np.array(v), tris, f)
    cv, ct = dc.largest(cv, ct)
    dv, df = db.decimate(cv, ct, target / len(ct), None, symmetry=False)
    src = BVHTree.FromPolygons([Vector(p) for p in v], tris)
    m = Mesh("hand")
    for p in dv:
        loc, _, idx, _ = src.find_nearest(Vector(p))
        tri = tris[idx]
        ws = [1.0 / ((h.verts[i] * 0 + Vector(v[i]) - loc).length + 0.0015) for i in tri]
        m.v(Vector(p), rigmod.blend_weights([(h.wts[i], w / sum(ws)) for i, w in zip(tri, ws)]), ("hand",))
    for f in df:
        c = sum((dv[i] for i in f)) / len(f)
        n = min((np.linalg.norm(c - q) for q in nail_c), default=1)
        col = skin_colour(c, rng)
        m.f(f, jitter(mul(SKIN_C, 1.1) if n < 0.0035 else col, rng, 0.04, 0.008), SKIN, ("hand",))
    return m


def stitch(m, R, sfx):
    """Join the open forearm ring of the skin to the open ring of the hand (both cut square to the forearm)."""
    E, Wr = R.pos["lowerarm01" + sfx], R.pos["wrist" + sfx]
    ax = (Wr - E).normalized()
    L = (Wr - E).length
    u = ax.cross(Vector((0, 0, 1))).normalized()
    q = ax.cross(u)
    rings = [set(), set()]
    for a, b in m.boundary_edges():
        for i in (a, b):
            t = (m.verts[i] - E).dot(ax) / L
            if (m.verts[i] - (E + ax * (t * L))).length < 0.06:
                if abs(t - WRIST_CUT[0]) < 0.03:
                    rings[0].add(i)
                elif abs(t - WRIST_CUT[1]) < 0.03:
                    rings[1].add(i)
    ang = lambda i: math.atan2((m.verts[i] - E).dot(q), (m.verts[i] - E).dot(u)) % (2 * math.pi)
    A, B = (sorted(r, key=ang) for r in rings)
    if len(A) < 5 or len(B) < 5:
        raise RuntimeError("wrist %s: rings of %d and %d points" % (sfx, len(A), len(B)))
    k0 = min(range(len(B)), key=lambda k: abs((ang(B[k]) - ang(A[0]) + math.pi) % (2 * math.pi) - math.pi))
    B = B[k0:] + B[:k0]
    base = ang(A[0])
    rel = lambda i: (ang(i) - base + 0.6) % (2 * math.pi) - 0.6
    rng = random.Random(5)
    i = j = 0
    axis = E + ax * (L * sum(WRIST_CUT) / 2)
    while i < len(A) or j < len(B):
        a, b = A[i % len(A)], B[j % len(B)]
        na = rel(A[i + 1]) if i + 1 < len(A) else 2 * math.pi + (rel(A[0]) if i + 1 == len(A) else 99)
        nb = rel(B[j + 1]) if j + 1 < len(B) else 2 * math.pi + (rel(B[0]) if j + 1 == len(B) else 99)
        if j >= len(B) or (i < len(A) and na <= nb):
            t = (a, A[(i + 1) % len(A)], b)
            i += 1
        else:
            t = (a, B[(j + 1) % len(B)], b)
            j += 1
        c = sum((m.verts[x] for x in t), Vector((0, 0, 0))) / 3
        m.f(t, jitter(skin_colour(np.array(c), rng), rng, 0.035, 0.008), SKIN, ("skin",), inside=axis)
    log("wrist%s: rings of %d and %d joined" % (sfx, len(A), len(B)))


def eyes_and_brows(m, tree):
    """Low-poly eyeballs in the source's own sockets and the brows laid on the ridge; all on the head bone."""
    w = {"head": 1.0}
    rng = random.Random(9)
    white, iris, pupil = (0.36, 0.335, 0.295), (0.085, 0.075, 0.055), (0.010, 0.009, 0.009)
    for sx in (-1, 1):
        c = Vector((sx * 0.0301, 0.1318, 1.6757))
        r = 0.0149
        look = Vector((sx * 0.02, 1, -0.02)).normalized()
        a = look.cross(Vector((0, 0, 1))).normalized()
        b = a.cross(look)
        rings = []
        for deg, n in ((9, 6), (24, 6), (52, 8), (84, 8)):
            t = math.radians(deg)
            rings.append([m.v(c + (look * math.cos(t) + (a * math.cos(k * 2 * math.pi / n) + b * math.sin(k * 2 * math.pi / n)) * math.sin(t)) * r, w, ("eye",)) for k in range(n)])
        m.f(rings[0], pupil, SKIN, ("eye",), inside=c)
        for k in range(6):
            m.f((rings[0][k], rings[0][(k + 1) % 6], rings[1][(k + 1) % 6], rings[1][k]), jitter(iris, rng, 0.15), SKIN, ("eye",), inside=c)
        i = j = 0
        while i < 6 or j < 8:
            if j >= 8 or (i < 6 and (i + 1) / 6 <= (j + 1) / 8):
                t = (rings[1][i % 6], rings[1][(i + 1) % 6], rings[2][j % 8])
                i += 1
            else:
                t = (rings[1][i % 6], rings[2][(j + 1) % 8], rings[2][j % 8])
                j += 1
            m.f(t, jitter(white, rng, 0.04), SKIN, ("eye",), inside=c)
        for k in range(8):
            m.f((rings[2][k], rings[2][(k + 1) % 8], rings[3][(k + 1) % 8], rings[3][k]), jitter(white, rng, 0.04), SKIN, ("eye",), inside=c)

        def on(x, z, lift):
            h = tree.ray_cast(Vector((sx * x, 0.6, z)), Vector((0, -1, 0)), 1.0)[0]
            return h + Vector((sx * 0.25, 1, 0.1)).normalized() * lift
        rows = []
        for x, z, h, l in ((0.0090, 1.6900, 0.0036, 0.0030), (0.0230, 1.6930, 0.0048, 0.0042), (0.0390, 1.6950, 0.0042, 0.0040), (0.0540, 1.6900, 0.0018, 0.0024)):
            rows.append([m.v(on(x, z - h, 0.0004), w, ("brow",)), m.v(on(x, z, l), w, ("brow",)), m.v(on(x, z + h, 0.0004), w, ("brow",))])
        head = Vector((0, 0.05, 1.68))
        for p, q in zip(rows, rows[1:]):
            m.f((p[0], q[0], q[1], p[1]), jitter(mul(HAIR_C, 0.8), rng, 0.1), SKIN, ("brow",), inside=head)
            m.f((p[1], q[1], q[2], p[2]), jitter(HAIR_C, rng, 0.1), SKIN, ("brow",), inside=head)


# ---------------------------------------------------------------------------------------------------------------- hair

HAIRLINE = [(0, 1.737), (28, 1.738), (46, 1.722), (60, 1.708), (70, 1.690), (78, 1.664), (84, 1.664), (89, 1.697), (104, 1.699), (116, 1.660),
            (130, 1.612), (150, 1.592), (180, 1.588)]


def head_angle(p):
    return np.degrees(np.arctan2(np.abs(p[:, 0]), p[:, 1] - 0.045))


def hair_field(p, teeth=None):
    a = head_angle(p)
    line = np.interp(a, [x for x, _ in HAIRLINE], [z for _, z in HAIRLINE])
    if teeth is not None:
        line = line + teeth(np.arctan2(p[:, 0], p[:, 1] - 0.045))
    return p[:, 2] - line


def greying(p, k):
    """The hair colour at p, going grey from the temples and the nape up."""
    side = float(step(35, 75, head_angle(np.array([p]))[0]) * (1 - step(1.70, 1.765, p[2])))
    return mix(mul(HAIR_C, k), mul((0.215, 0.200, 0.185), k), 0.12 + 0.62 * side)


def hair(D, R):
    """Cropped, unwashed hair: a clumped cap cut to a ragged hairline, with loose locks over the brow, ears and nape."""
    rng = random.Random(31)
    ear = (np.abs(D.v[:, 0]) > 0.0735) & (D.v[:, 2] < 1.70)
    P = D.sub((D.v[:, 2] > 1.575) & (hair_field(D.v) > -0.03) & ~ear)
    q = P.v
    ang = np.arctan2(q[:, 0], q[:, 1] - 0.03)
    down = step(1.79, 1.66, q[:, 2])
    warp = dc.noise3(q, 0.035, 2) * 1.6
    clump = np.abs(np.mod(ang * 11 / (2 * math.pi) + warp, 1.0) * 2 - 1)
    small = np.abs(np.mod(ang * 25 / (2 * math.pi) + warp * 1.7 + 0.3, 1.0) * 2 - 1)
    thick = 0.0085 + 0.0075 * step(1.70, 1.77, q[:, 2]) + clump * (0.004 + 0.007 * down) + small * 0.0028 * down + dc.noise3(q, 0.03, 8) * 0.005
    thick = np.minimum(thick, 0.004 + np.maximum(0, hair_field(q) + 0.010) * 0.8)
    x = q + P.n * np.maximum(thick, 0.0025)[:, None]
    v, t = dc.clip(x, P.tris, hair_field(x, dc.zigzag(34, 0.0085, 12)))
    v, t = dc.largest(v, t)
    v, f = dc.facet(v, t, 620, 0.6)
    g = dc.Garment(P, x)
    g.weights = lambda p: {"head": 1.0}
    m = g.mesh("HoodHair", v, f, lambda c, n: greying(c, 0.72 + 0.62 * float(dc.noise3([c * np.array([1, 1, 0.3])], 0.012, 4)[0])), rng, ("hair",), 0.10, 0.003, 0.6)
    tree = BVHTree.FromPolygons([Vector(p) for p in v], [tuple(q) for q in f])
    w = {"head": 1.0}
    # loose locks: angle (0 brow, + the right side), height of the root, length, width, sideways drift
    for a, z, ln, wd, dr in ((-34, 1.752, 0.040, 0.019, -0.35), (-14, 1.757, 0.050, 0.022, -0.50), (6, 1.757, 0.042, 0.020, -0.30), (24, 1.753, 0.047, 0.020, 0.25), (43, 1.742, 0.038, 0.018, 0.3),
                             (-62, 1.722, 0.040, 0.018, -0.2), (64, 1.720, 0.044, 0.018, 0.15), (-98, 1.712, 0.026, 0.017, 0.5), (100, 1.713, 0.028, 0.017, -0.5),
                             (-140, 1.622, 0.040, 0.021, 0.2), (-163, 1.612, 0.042, 0.023, -0.2), (172, 1.612, 0.045, 0.022, 0.25), (146, 1.620, 0.040, 0.021, -0.25), (120, 1.655, 0.034, 0.018, 0.3), (-119, 1.652, 0.036, 0.018, -0.3)):
        t = math.radians(a)
        out = Vector((math.sin(t), math.cos(t), 0))
        side = Vector((out.y, -out.x, 0))
        hit = tree.ray_cast(Vector((0, 0.045, z)) + out * 0.2, -out, 0.2)
        if hit[0] is None:
            continue
        p = hit[0] - out * 0.004
        rows = []
        for k, (s, wk) in enumerate(((0, 0.9), (0.45, 1.0), (0.8, 0.55))):
            c = p + Vector((0, 0, -1)) * (ln * s) + side * (ln * dr * s * s) + out * (0.006 * math.sin(math.pi * min(1, s * 1.1)) + 0.001)
            near = D.tree_cached.find_nearest(c)
            depth = (c - near[0]).dot(near[1])
            if depth < 0.0045:
                c = c + near[1] * (0.0045 - depth)
            h = wd * wk / 2
            rows.append([c - side * h - out * 0.002, c + out * 0.0045, c + side * h - out * 0.002])
        tip = p + Vector((0, 0, -1)) * ln + side * (ln * dr)
        near = D.tree_cached.find_nearest(tip)
        depth = (tip - near[0]).dot(near[1])
        if depth < 0.004:
            tip = tip + near[1] * (0.004 - depth)
        col = greying(p, rng.uniform(0.85, 1.35))
        ids = loft(m, rows, col, CLOTH, w, rng, cap_start=False, cap_end=False, tag=("hair",), amount=0.12)
        tv = m.v(tip, w, ("hair",))
        mid = sum(rows[-1], Vector((0, 0, 0))) / 3
        for k in range(3):
            m.f((ids[-1][k], ids[-1][(k + 1) % 3], tv), jitter(col, rng, 0.12), CLOTH, ("hair",), inside=mid)
    m.kinds = [CLOTH] * len(m.kinds)
    return m


# ------------------------------------------------------------------------------------------------------------- clothes

def round_body(p, cy=0.0):
    return np.arctan2(-p[:, 0], p[:, 1] - cy)          # 0 front, + towards the character's left


def shirt(D, R, tree):
    """A sleeveless linen undershirt: stretched neck torn open on the left breast, one side ripped up to the ribs."""
    rng = random.Random(41)
    x0 = np.abs(D.v[:, 0])
    P = D.sub((D.v[:, 2] > 0.845) & (D.v[:, 2] < 1.545) & (x0 < np.where(D.v[:, 2] > 1.30, 0.225, 0.215)))
    q = P.v
    z = q[:, 2]
    a = round_body(q)
    gap = 0.0085 + 0.019 * step(1.24, 1.10, z) + 0.004 * step(1.02, 0.90, z)
    gap = gap + 0.019 * step(math.radians(80), math.radians(45), np.abs(a)) * step(1.33, 1.20, z)          # hangs from the chest, off the belly
    least = 0.0065 + 0.0075 * step(1.09, 1.03, z)
    strap = step(1.31, 1.36, z) * step(1.47, 1.43, z) * step(0.05, 0.09, np.abs(q[:, 0])) * step(0.02, 0.07, q[:, 1])      # the breast rolls forward under it
    least = np.where((z > 1.30) & (np.abs(q[:, 0]) > 0.13), 0.0055, least) + 0.0015 * strap
    gap = gap + 0.0015 * strap
    x = dc.drape(P, tree, gap, least, 12)
    ang, r = np.arctan2(-x[:, 0], x[:, 1] - 0.012), np.hypot(x[:, 0], x[:, 1] - 0.012)
    ring = np.abs(x[:, 2] - 1.0) < 0.012
    bins = np.linspace(-math.pi, math.pi, 37)
    prof = np.array([r[ring & (np.abs(np.mod(ang - b + math.pi, 2 * math.pi) - math.pi) < 0.12)].max() for b in bins])
    hang = np.maximum(r, np.interp(ang, bins, prof) * 0.985)
    k = np.where(x[:, 2] < 1.0, hang / np.maximum(r, 1e-6), 1.0)          # below the hips the cloth hangs, it does not follow the crotch
    x = np.column_stack([x[:, 0] * k, (x[:, 1] - 0.012) * k + 0.012, x[:, 2]])
    c = lambda deg, zz, r: (-math.sin(math.radians(deg)) * r * 1.15, math.cos(math.radians(deg)) * r * 0.80, zz)
    f = np.zeros(len(x))
    for deg, z0, z1, h, drift in ((14, 1.20, 0.89, 0.010, -10), (38, 1.16, 0.88, 0.012, 8), (-20, 1.18, 0.89, 0.011, 9), (-46, 1.19, 0.88, 0.011, -7), (72, 1.17, 0.87, 0.012, 6), (-78, 1.15, 0.87, 0.012, 5),
                                  (108, 1.18, 0.87, 0.010, -9), (-112, 1.17, 0.87, 0.011, 9), (142, 1.20, 0.88, 0.011, 8), (-146, 1.19, 0.88, 0.010, -8), (176, 1.17, 0.88, 0.010, 6)):
        f += dc.ridge(x, c(deg, z0, 0.150), c(deg + drift, z1, 0.180), 0.034, h)
    for p0, p1, h in (((-0.150, 0.075, 1.325), (-0.030, 0.150, 1.205), 0.008), ((0.150, 0.075, 1.325), (0.040, 0.150, 1.185), 0.008), ((-0.110, 0.100, 1.44), (-0.085, 0.145, 1.30), 0.005),
                      ((0.110, 0.100, 1.44), (0.080, 0.145, 1.31), 0.005), ((-0.150, -0.06, 1.33), (-0.03, -0.09, 1.16), 0.008), ((0.150, -0.06, 1.33), (0.05, -0.09, 1.14), 0.008),
                      ((-0.08, 0.115, 1.105), (0.09, 0.125, 1.065), 0.006), ((0.08, -0.07, 1.09), (-0.08, -0.07, 1.055), 0.006)):
        f += dc.ridge(x, p0, p1, 0.030, h)
    x = x + P.smooth(P.n, 6) * f[:, None]
    # --- the cut
    z, a = x[:, 2], round_body(x)
    deg = np.degrees(a)
    front = step(-0.01, 0.07, x[:, 1])
    hem_line = np.interp(deg, [-180, -140, -100, -75, -50, -20, 0, 12, 22, 33, 44, 60, 80, 100, 130, 160, 180], [0.925, 0.900, 0.885, 0.870, 0.900, 0.915, 0.945, 0.985, 1.025, 0.990, 0.955, 0.940, 0.900, 0.880, 0.945, 0.905, 0.925])
    hem = z - hem_line - (dc.zigzag(17, 0.022, 51, 0.47)(a) + dc.zigzag(7, 0.018, 50, 0.45)(a) + dc.zigzag(47, 0.006, 49, 0.45)(a))
    drop = 0.045 + front * 0.092
    neck = np.where(z < 1.522, np.hypot(x[:, 0] / 0.083, (z - 1.522) / drop) - 1, np.abs(x[:, 0]) / 0.083 - 1) * 0.07 + dc.zigzag(23, 0.004, 52)(np.arctan2(x[:, 0], x[:, 1]))
    neck = np.where(z > 1.40, neck, np.where(front > 0.5, neck, 1))
    arm = 0.146 + 0.125 * np.clip(1.49 - z, 0, 1) - np.abs(x[:, 0]) + dc.zigzag(19, 0.0045, 53)(np.arctan2(x[:, 1], z - 1.40)) * np.sign(x[:, 0])
    arm = np.where(z > 1.285, arm, np.where(np.abs(x[:, 0]) > 0.21, -1, 1))
    cut = np.minimum(np.minimum(hem, neck), arm)
    cut = np.minimum(cut, dc.slit(x, (-0.022, 0.135, 1.400), (-0.058, 0.165, 1.255), 0.030, 54))           # neck torn down the left breast
    cut = np.minimum(cut, dc.slit(x, c(-62, 0.86, 0.19), c(-72, 1.115, 0.165), 0.042, 55))                  # right side ripped up to the ribs
    cut = np.minimum(cut, dc.slit(x, c(17, 0.90, 0.17), c(23, 1.075, 0.165), 0.052, 57))
    cut = np.minimum(cut, dc.slit(x, c(118, 0.86, 0.18), c(112, 1.03, 0.165), 0.024, 56))
    cut = np.minimum(cut, dc.slit(x, c(-165, 0.87, 0.18), c(-158, 0.99, 0.165), 0.022, 58))
    body_tree = BVHTree.FromPolygons([Vector(p) for p in x], P.tris)
    for cen, nor, *hole in ((c(44, 1.150, 0.155), c(44, 0, 1), 0.062, 0.030, 28, 11, 61), (c(-22, 1.060, 0.165), c(-22, 0, 1), 0.030, 0.018, -30, 7, 62), (c(-28, 1.235, 0.165), c(-28, 0, 1), 0.046, 0.013, -48, 9, 65),
                            (c(-150, 1.30, 0.13), c(-150, 0, 1), 0.078, 0.028, 58, 11, 63), (c(152, 1.12, 0.13), c(152, 0, 1), 0.032, 0.020, 10, 8, 64), (c(170, 1.36, 0.13), c(170, 0, 1), 0.020, 0.012, -25, 7, 66)):
        loc = body_tree.find_nearest(Vector(cen))[0]
        cut = np.minimum(cut, dc.star(x, np.array(loc), np.array(nor), *hole))
    v, t = dc.clip(x, P.tris, cut)
    v, t = dc.largest(v, t)
    v, f = dc.facet(v, t, 1650, 0.5)
    g = dc.Garment(P, x)

    def col(p, n):
        s = float(dc.noise3([p], 0.075, 6)[0]) * 0.65 + float(dc.noise3([p], 0.03, 7)[0]) * 0.35
        k = 0.16 + 0.42 * float(step(1.08, 0.90, p[2])) + (0.18 if abs(p[0]) > 0.14 and p[2] > 1.2 else 0)
        return mix(LINEN, GRIME, k * float(step(0.28, 0.80, s)) + 0.05)
    m = g.mesh("shirt", v, f, col, rng, ("shirt",), 0.06)
    return m, lambda: [patch_on(m, c(-118, 1.17, 0.14), 0.043, 0.036, 14, PATCH_S, rng, 71)]


class Surface:
    """The finished cloth as a surface to sew on: its outer triangles, without the turned-in border."""

    def __init__(self, m):
        self.m = m
        self.tris = [f for f in m.faces if len(f) == 3]
        self.tree = BVHTree.FromPolygons(m.verts, self.tris)

    def weights(self, p):
        loc, _, idx, _ = self.tree.find_nearest(Vector(p))
        t = self.tris[idx]
        a, b, c = (self.m.verts[i] for i in t)
        n = (b - a).cross(c - a)
        w = [max(0.0, n.dot((v - u).cross(loc - u))) for u, v in ((b, c), (c, a), (a, b))]
        return rigmod.blend_weights([(self.m.wts[i], x / sum(w)) for i, x in zip(t, w)])


def patch_on(garment, near, hw, hh, turn, colour, rng, seed, lift=0.0030):
    """A mended spot: an uneven square of other cloth lying facet on facet on the garment, whip-stitched with dark thread."""
    g = Surface(garment)
    tree = g.tree
    x = np.array([tuple(p) for p in garment.verts])
    loc, nor, _, _ = tree.find_nearest(Vector(near))
    n = np.array(nor)
    u = np.cross((0, 0, 1.0), n)
    u /= np.linalg.norm(u)
    w = np.cross(n, u)
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    u, w = u * c + w * s, w * c - u * s
    vn = np.zeros_like(x)
    for t, q in zip(g.tris, dc.m_normals(x, g.tris)):
        for i in t:
            vn[i] += q
    vn /= np.maximum(np.linalg.norm(vn, axis=1, keepdims=True), 1e-9)
    v, t = x + vn * lift, g.tris
    for ax, half, tilt in ((u, hw, 0.10), (-u, hw, -0.06), (w, hh, 0.08), (-w, hh, 0.05)):       # one straight cut a side
        d = v - np.array(loc)
        across = d @ (w if abs(ax @ u) > 0.5 else u)
        f = half + tilt * across - d @ ax
        f = np.where(np.abs(d @ n) < 0.045, f, -1)
        v, t = dc.clip(v, t, f)
    v, t = dc.largest(v, t, 0.2)
    m = Mesh("patch")
    for p in v:
        m.v(Vector(p), g.weights(p), ("patch",))
    for f in t:
        m.f(f, jitter(colour, rng, 0.08), CLOTH, ("patch",))
    for a, b in dc.border(t):
        ia, ib = (m.v(tree.find_nearest(Vector(v[i]))[0], m.wts[i], ("patch",)) for i in (a, b))
        m.f((b, a, ia, ib), jitter(mul(colour, 0.6), rng, 0.08), CLOTH, ("patch",))
    top = BVHTree.FromPolygons([Vector(p) for p in v], t)
    for (ax, ay, sx, sy) in ((1, 0, 1, 0), (-1, 0, -1, 0), (0, 1, 0, 1), (0, -1, 0, -1)):
        along, half = (w, hh) if ax else (u, hw)
        outw, reach = (u * ax, hw) if ax else (w * ay, hh)
        k = max(2, int(half * 2 / 0.019))
        for i in range(k):
            r = (i + 0.5) / k * 2 - 1
            at = np.array(loc) + along * (r * half * 0.88) + outw * (reach * 0.97)
            hit = top.find_nearest(Vector(at))
            p, pn = hit[0], hit[1]
            o = Vector(outw + along * rng.uniform(-0.35, 0.35)).normalized()
            o = (o - pn * o.dot(pn)).normalized()
            q = pn.cross(o)
            ln, wd = 0.0062, 0.0012
            lo = tree.find_nearest(p + o * ln)
            ids = [m.v(z, g.weights(z), ("thread",)) for z in (p - o * ln - q * wd + pn * 0.0012, p - o * ln + q * wd + pn * 0.0012, lo[0] + lo[1] * 0.0016 + q * wd, lo[0] + lo[1] * 0.0016 - q * wd)]
            m.f(ids, THREAD, CLOTH, ("thread",), inside=p - pn * 0.05)
    return m


def trousers(D, R, tree):
    """Wool breeches: the left leg frayed at mid-calf with a hole at the knee, the right one torn off under the knee."""
    rng = random.Random(43)
    P = D.sub((D.v[:, 2] > 0.20) & (D.v[:, 2] < 1.062) & (np.abs(D.v[:, 0]) < 0.30))
    q = P.v
    z = q[:, 2]
    gap = 0.0065 + 0.0045 * step(0.95, 0.80, z) + 0.006 * step(0.80, 0.60, z) + 0.009 * step(0.50, 0.34, z)
    inner = (np.abs(q[:, 0]) < 0.06) & (z < 0.90)
    gap = np.where(inner, np.minimum(gap, 0.0085), gap)
    least = np.minimum(gap * 0.8, 0.0135)
    x = dc.drape(P, tree, gap, least, 10)
    H, K, A = R.pos["upperleg01.L"], R.pos["lowerleg01.L"], R.pos["foot.L"]

    def leg(sx, deg, zz, r):
        c = H.lerp(K, (H.z - zz) / (H.z - K.z)) if zz > K.z else K.lerp(A, (K.z - zz) / (K.z - A.z))
        t = math.radians(deg)
        return (sx * -c.x + sx * math.sin(t) * r, c.y + math.cos(t) * r, zz)       # 0 front, 90 outside
    f = np.zeros(len(x))
    for sx, folds in ((-1, ((10, 0.84, 60, 0.70, .009), (75, 0.86, 30, 0.72, .008), (-35, 0.80, 15, 0.66, .007), (120, 0.80, 95, 0.60, .009), (165, 0.84, 200, 0.70, .009), (40, 0.60, 110, 0.555, .009), (-20, 0.585, 60, 0.60, .006),
                            (150, 0.545, 215, 0.53, .010), (140, 0.495, 205, 0.485, .010), (90, 0.47, 20, 0.44, .009), (60, 0.42, 75, 0.29, .010), (0, 0.40, -15, 0.29, .009), (180, 0.43, 165, 0.29, .011), (-70, 0.42, -60, 0.30, .008), (125, 0.40, 120, 0.28, .009))),
                      (1, ((5, 0.85, 50, 0.72, .009), (70, 0.84, 35, 0.68, .009), (-30, 0.79, 10, 0.68, .007), (115, 0.81, 100, 0.63, .009), (170, 0.83, 195, 0.68, .009), (30, 0.63, 100, 0.575, .009), (155, 0.55, 210, 0.54, .010),
                           (145, 0.50, 205, 0.49, .010), (80, 0.52, 95, 0.42, .009), (10, 0.47, -5, 0.41, .008), (-60, 0.50, -55, 0.42, .007)))):
        for d0, z0, d1, z1, h in folds:
            f += dc.ridge(x, leg(sx, d0, z0, 0.085 if z0 > 0.6 else 0.068), leg(sx, d1, z1, 0.085 if z1 > 0.6 else 0.066), 0.030, h)
    for p0, p1, h in (((-0.01, 0.10, 0.905), (-0.13, 0.10, 0.955), 0.006), ((0.01, 0.10, 0.905), (0.13, 0.10, 0.955), 0.006), ((-0.02, -0.10, 0.88), (-0.12, -0.11, 0.86), 0.007), ((0.02, -0.10, 0.88), (0.12, -0.11, 0.86), 0.007)):
        f += dc.ridge(x, p0, p1, 0.028, h)
    f = np.where((np.abs(x[:, 0]) < 0.05) & (x[:, 2] < 0.90), f * 0.3, f)
    x = x + P.smooth(P.n, 6) * f[:, None]
    low = x[:, 2] < 0.875
    x[:, 0] = np.where(low & (np.abs(x[:, 0]) < 0.006), np.sign(q[:, 0]) * 0.006, x[:, 0])
    # --- the cut
    left = q[:, 0] < 0
    t = np.clip((K.z - x[:, 2]) / (K.z - A.z), 0, 1)
    cx = np.where(left, K.x + (A.x - K.x) * t, -(K.x + (A.x - K.x) * t))
    cy = K.y + (A.y - K.y) * t
    ang = np.arctan2(np.where(left, -1, 1) * (x[:, 0] - cx), x[:, 1] - cy)
    d = np.degrees(ang)
    hemL = np.interp(d, [-180, -120, -60, -10, 30, 70, 110, 150, 180], [0.285, 0.300, 0.315, 0.300, 0.330, 0.300, 0.270, 0.280, 0.285]) + dc.zigzag(17, 0.024, 81)(ang)
    hemR = np.interp(d, [-180, -120, -60, -10, 30, 70, 110, 150, 180], [0.425, 0.415, 0.405, 0.430, 0.455, 0.440, 0.410, 0.395, 0.425]) + dc.zigzag(15, 0.027, 82)(ang)
    cut = x[:, 2] - np.where(left, hemL, hemR)
    cut = np.minimum(cut, (1.036 + 0.004 * np.sin(round_body(x) * 3)) - x[:, 2])
    tr = BVHTree.FromPolygons([Vector(p) for p in x], P.tris)
    on = lambda sx, deg, zz: np.array(tr.find_nearest(Vector(leg(sx, deg, zz, 0.09)))[0])
    nor = lambda sx, deg: (sx * math.sin(math.radians(deg)), math.cos(math.radians(deg)), 0)
    cut = np.minimum(cut, dc.star(x, on(-1, 6, 0.522), nor(-1, 6), 0.044, 0.030, 12, 11, 83))                # left knee worn through
    cut = np.minimum(cut, dc.star(x, on(1, 48, 0.715), nor(1, 48), 0.058, 0.018, 62, 9, 84))                 # slash on the right thigh
    cut = np.minimum(cut, dc.star(x, on(1, 165, 0.77), nor(1, 165), 0.034, 0.020, -20, 8, 85))
    cut = np.minimum(cut, np.where(~left, dc.slit(x, on(1, 78, 0.39), on(1, 84, 0.565), 0.021, 86), 1))       # and its outer seam open to the knee
    cut = np.minimum(cut, np.where(left, dc.slit(x, on(-1, 150, 0.26), on(-1, 145, 0.375), 0.017, 87), 1))
    v, tt = dc.clip(x, P.tris, cut)
    v, tt = dc.largest(v, tt, 0.02)
    v, f = dc.facet(v, tt, 2100, 0.5)
    g = dc.Garment(P, x)

    def col(p, n):
        s = float(dc.noise3([p], 0.08, 16)[0]) * 0.6 + float(dc.noise3([p], 0.028, 17)[0]) * 0.4
        c = mix(WOOL, mul(GRIME, 0.62), (0.25 + 0.55 * float(step(0.62, 0.32, p[2]))) * float(step(0.25, 0.8, s)))
        worn = float(step(0.60, 0.54, p[2]) * step(0.44, 0.50, p[2])) * (0.7 if p[1] > 0.05 else 0.2)        # knees rubbed pale
        return mix(c, (0.190, 0.155, 0.115), worn * 0.6)
    m = g.mesh("trousers", v, f, col, rng, ("trousers",), 0.07)
    return m, lambda: [patch_on(m, leg(-1, 38, 0.735, 0.10), 0.040, 0.047, -9, PATCH_T, rng, 91), cord(m)]


def cord(trousers_mesh):
    """The rope that holds the trousers up, tied left of the middle, both ends hanging."""
    rng = random.Random(47)
    g = Surface(trousers_mesh)
    tree = g.tree
    m = Mesh("cord")
    n = 22
    rings = []
    zc = 1.021
    for k in range(n):
        t = 2 * math.pi * k / n
        d = Vector((-math.sin(t), math.cos(t), 0))
        o = Vector((0, 0.02, zc + 0.003 * math.sin(2 * t + 1)))
        h = tree.ray_cast(o + d * 0.35, -d, 0.35)[0]
        rings.append((h, d))
    ids = []
    for h, d in rings:
        up = Vector((0, 0, 1))
        w = g.weights(h)
        ids.append([m.v(h + d * a + up * b, w, ("cord",)) for a, b in ((0.0008, 0.0065), (0.0062, 0.0035), (0.0062, -0.0035), (0.0008, -0.0065))])
    for k in range(n):
        A, B = ids[k], ids[(k + 1) % n]
        for j in range(3):
            m.f((A[j], A[j + 1], B[j + 1], B[j]), jitter(mul(CORD, 0.86 if k % 2 else 1.05), rng, 0.07), CLOTH, ("cord",), inside=(rings[k][0] + rings[(k + 1) % n][0]) / 2 - (rings[k][1] * 0.02))
    a = math.radians(17)
    d = Vector((-math.sin(a), math.cos(a), 0))
    side = Vector((d.y, -d.x, 0))
    h = tree.ray_cast(Vector((0, 0.02, zc)) + d * 0.35, -d, 0.35)[0] + d * 0.007
    w = g.weights(h)
    ball = lambda c, r, zz: [c + side * (r * math.cos(t)) + d * (r * 0.8 * math.sin(t)) + Vector((0, 0, zz)) for t in (0.5, 1.76, 3.0, 4.2, 5.5)]
    loft(m, [ball(h, 0.006, -0.011), ball(h, 0.012, -0.002), ball(h, 0.007, 0.011)], CORD, CLOTH, w, rng, tag=("cord",))
    for sx, ln, bend in ((-1, 0.105, -0.016), (1, 0.082, 0.020)):
        rows = []
        for s in (0.0, 0.35, 0.7, 1.0):
            c = h + Vector((0, 0, -0.008 - ln * s)) + side * (sx * 0.005 + bend * s * s)
            loc, nn, _, _ = tree.find_nearest(c)
            c = c + d * max(0.0, 0.007 - (c - loc).dot(nn))
            r = 0.0044 if s < 1 else 0.0062
            rows.append([c + side * (r * math.cos(t)) + d * (r * math.sin(t)) for t in (0.5, 2.6, 4.7)])
        loft(m, rows, mul(CORD, 0.95), CLOTH, w, rng, tag=("cord",))
    return m


# --------------------------------------------------------------------------------------------------------------- build

def joined(name, *meshes):
    m = Mesh(name)
    for x in meshes:
        m.add(x)
    return m


POSES = rigmod.SRC / (NAME + "_poses.npz")          # bone deform matrices out of the game (PlayerDollReview, mode poses)


class GamePose:
    """One frame of the game's own body: {bone: 4 x 4 deform matrix} in Blender's axes."""

    def __init__(self, names, m):
        self.m = dict(zip(names, m))

    def matrices(self):
        return self.m


def pick_poses(folder, count=44):
    """Choose the frames that differ most (joint by joint) out of a poses.bin dump and keep them beside the model."""
    names = (Path(folder) / "poses.txt").read_text().split()
    raw = np.fromfile(str(Path(folder) / "poses.bin"), "<f4").reshape(-1, len(names), 3, 4)
    main = [i for i, n in enumerate(names) if n.split(".")[0] in ("upperarm01", "shoulder01", "clavicle", "upperleg01", "lowerleg01", "spine01", "spine03", "spine05", "root", "lowerarm01")]
    local = raw[:, main, :, :3].reshape(len(raw), len(main), 3, 3)
    ref = raw[:, names.index("spine05"), :, :3]
    x = np.einsum("fji,fbjk->fbik", ref, local).reshape(len(raw), -1)
    chosen = [0]
    dist = np.linalg.norm(x - x[0], axis=1)
    while len(chosen) < count:
        chosen.append(int(dist.argmax()))
        dist = np.minimum(dist, np.linalg.norm(x - x[chosen[-1]], axis=1))
    np.savez_compressed(str(POSES), names=np.array(names), m=raw[sorted(chosen)])
    log("poses: %d of %d frames kept, the farthest left out is %.2f away" % (count, len(raw), dist.max()))


def game_poses():
    if not POSES.exists():
        return []
    d = np.load(str(POSES))
    m = np.zeros(d["m"].shape[:2] + (4, 4))
    m[:, :, :3] = d["m"]
    m[:, :, 3, 3] = 1
    swap = np.eye(4)[[0, 2, 1, 3]]                    # Unity's axes are Blender's with y and z exchanged
    return [GamePose([str(n) for n in d["names"]], swap @ f @ swap) for f in m]


def poses_for_cloth(R, B=None):
    P = [None, posemod.guard(R, B), posemod.lunge(R, B), posemod.cross(R, B), posemod.bowdraw(R, B), posemod.reload(R, B), posemod.armraise(R, True), posemod.armraise(R, False)]
    return P + game_poses()


def build(args=()):
    scn.clear()
    R = rigmod.Rig()
    D = db.load_dense()
    rest = D.v.copy()
    W = db.Weights(D, rest)
    db.heavier(D, R, log)
    W = db.Weights(D, D.v)
    db.sculpt(D, R, log)
    face(D)
    W = db.Weights(D, D.v)
    tree = D.tree()
    D.tree_cached = tree
    body = skin(D, R, W, tree)
    left = bare_hand(R, W, tree)
    log("hand: %d triangles" % left.tri_count())
    body.add(left).add(mirrored(left))
    for sfx in (".L", ".R"):
        stitch(body, R, sfx)
    eyes_and_brows(body, tree)
    log("body: %d triangles, %d open edges outside the eyes and brows" % (body.tri_count(), sum(body.vtag[a] not in (("eye",), ("brow",)) for a, b in body.boundary_edges())))
    trs, trs_sewn = trousers(D, R, tree)
    log("trousers cut: %d triangles" % trs.tri_count())
    shr, shr_sewn = shirt(D, R, tree)
    log("shirt cut: %d triangles" % shr.tri_count())
    if "nosettle" not in args:
        poses = poses_for_cloth(R)
        sk = lambda m, keep: (m.verts, m.wts, [t[:3] for t in m.triangles() if keep(m, t)])
        low = lambda m, t: max(m.verts[i].z for i in t[:3]) < 1.10 and abs(m.verts[t[0]].x) < 0.30
        high = lambda m, t: 0.84 < m.verts[t[0]].z < 1.56 and abs(m.verts[t[0]].x) < 0.24
        tuck(body, [trs, shr])
        dc.settle(trs, [sk(body, low)], poses, posemod.skin, log, over=shr)
    trs = joined("TrouserRags", trs, *trs_sewn())
    if "nosettle" not in args:
        dc.settle(shr, [sk(body, high), sk(trs, high)], poses, posemod.skin, log, most=0.012)
    shr = joined("CuirassShirt", shr, *shr_sewn())
    parts = [body, hair(D, R), shr, trs]
    log("%s triangles: %s; total %d" % (NAME, ", ".join("%s %d" % (p.name, p.tri_count()) for p in parts), sum(p.tri_count() for p in parts)))
    return R, D, parts


if __name__ == "__main__":
    ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if ARGS[:1] == ["poses"]:
        pick_poses(ARGS[1])
        sys.exit(0)
    R, D, parts = build(ARGS)
    import outfits
    for p in parts:
        log("weights %-13s %s" % (p.name, outfits.weights_summary(p)))
    OUT = rigmod.SRC
    outfits.export(parts, NAME, OUT / (NAME + "_parts.json"))
    scn.clear()
    coll = bpy.data.collections.new(NAME)
    bpy.context.scene.collection.children.link(coll)
    arm = scn.make_armature(R, coll)
    for p in parts:
        scn.to_object(p, coll, arm)
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT / (NAME + ".blend")), compress=True)
    log("wrote %s.blend and %s_parts.json" % (NAME, NAME))
