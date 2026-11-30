"""Dead adventurer vignettes (sitting against the wall, lying face down) for the crypt mini-map.

Run headless:  powershell -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/Vignettes/dead_adventurer.py
Writes:  Assets/DakaDakaCryptDemo/Models/Vignettes/DeadAdventurer_Sitting.fbx / DeadAdventurer_Lying.fbx
         SourceArt/Original/Vignettes/DeadAdventurer_*.blend
         Logs/acceptance/crypt-minimap/vignettes/DeadAdventurer_*-<view>.png

Anatomy: the approved v4 skeleton, rigged copy SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.glb (the
Skeleton-v4-Unarmed.glb file is the same mesh without a rig). It is posed through its armature, the pose is applied, the
armature deleted and each bone class decimated separately. Everything else is built from bmesh primitives.
Vertex colour 'Col' (CORNER, FLOAT_COLOR) stores the LINEARISED palette value (the FBX exporter converts to sRGB),
alpha = surface kind / 10.
"""
import math
import os
import random

import bpy
import bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
SKEL = os.path.join(ROOT, "SourceArt", "Original", "BellKeeper", "Skeleton-v4-Retargeted-Meshy.glb")
OUT = os.path.join(ROOT, "Assets", "DakaDakaCryptDemo", "Models", "Vignettes")
SRC = os.path.join(ROOT, "SourceArt", "Original", "Vignettes")
REVIEW = os.path.join(ROOT, "Logs", "acceptance", "crypt-minimap", "vignettes")

X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))


def lin(c):
    c = c / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def P(r, g, b):
    return (lin(r), lin(g), lin(b))


BONE = [P(206, 198, 172), P(190, 182, 156), P(214, 206, 182)]
CREV = P(22, 20, 18)
TOOTH = P(226, 216, 182)
LEATHER = [P(84, 56, 34), P(74, 48, 30), P(92, 62, 38)]
LEATHER_D = [P(52, 36, 26), P(46, 32, 24)]
WOOD = [P(104, 64, 30), P(92, 58, 28), P(116, 74, 36), P(84, 52, 26)]
PITCH = [P(46, 34, 26)]
COAL = [P(40, 28, 24), P(34, 24, 20)]
IRON = [P(72, 66, 58), P(64, 60, 54)]
IRON_D = [P(54, 50, 46)]
STEEL = [P(150, 152, 154), P(132, 134, 136), P(118, 112, 104)]
RUST = [P(110, 84, 62), P(96, 72, 54)]
TUNIC = [P(52, 60, 78), P(46, 54, 70), P(58, 66, 84)]
RAG_O = [P(98, 74, 40), P(88, 66, 38)]
BURLAP = [P(150, 124, 82), P(138, 114, 76)]
ROPE = [P(96, 72, 44)]
BRASS = [P(176, 142, 60), P(150, 120, 52), P(190, 156, 70)]
CLOTH_B = [P(70, 40, 60), P(60, 36, 52)]


class Ctx:
    pass


C = Ctx()


def clear():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images,
                 bpy.data.armatures):
        for block in list(coll):
            if block.users == 0:
                coll.remove(block)


def mesh_object(name, bm):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def apply_mod(ob, mod):
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=mod.name)


def add_piece(name, bm, pal, kind=0, fn=None, jitter=True):
    ob = mesh_object(name, bm)
    C.meta[ob.name] = dict(pal=pal, kind=kind, fn=fn, jitter=jitter)
    C.pieces.append(ob)
    return ob


def bevel(ob, width, seg=1):
    b = ob.modifiers.new("Bev", 'BEVEL')
    b.width, b.segments = width, seg
    b.limit_method = 'ANGLE'
    apply_mod(ob, b)


def solidify(ob, t, offset=-1.0):
    s = ob.modifiers.new("Sol", 'SOLIDIFY')
    s.thickness, s.offset = t, offset
    apply_mod(ob, s)


# ---------------------------------------------------------------- primitives
def basis(ex, ey, ez):
    m = Matrix.Identity(3)
    m.col[0], m.col[1], m.col[2] = ex, ey, ez
    return m


def box_bm(c, ex, ey, ez, size, top=1.0, top_y=None):
    """Box centred at c, extents size along ex/ey/ez; top (<1) narrows the +ez end (x and y)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    m = basis(Vector(ex).normalized(), Vector(ey).normalized(), Vector(ez).normalized())
    for v in bm.verts:
        k = top if v.co.z > 0 else 1.0
        ky = (top_y if top_y is not None else top) if v.co.z > 0 else 1.0
        p = Vector((v.co.x * size[0] * k, v.co.y * size[1] * ky, v.co.z * size[2]))
        v.co = Vector(c) + m @ p
    return bm


def prism_bm(a, b, ra, rb, sides=6, caps=True, squash=1.0, up=None, phase=0.5):
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    ref = Vector(up) if up is not None else (Z if abs(d.z) < 0.9 else X)
    u = d.cross(ref).normalized()
    w = d.cross(u)
    bm = bmesh.new()
    A, B = [], []
    for i in range(sides):
        t = 2 * math.pi * (i + phase) / sides
        o = u * math.cos(t) + w * math.sin(t) * squash
        A.append(bm.verts.new(a + o * ra))
        B.append(bm.verts.new(b + o * rb))
    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((A[i], A[j], B[j], B[i]))
    if caps:
        bm.faces.new(list(reversed(A)))
        bm.faces.new(B)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def hull_bm(points):
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in points]
    bmesh.ops.convex_hull(bm, input=vs)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def loft_bm(rings, skip=None, cap_first=False, cap_last=False):
    """rings: list of equal-length vertex rings; skip: set of (ring, sector) quads to leave out."""
    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in rings]
    n = len(rings[0])
    for i in range(len(rings) - 1):
        for j in range(n):
            if skip and (i, j) in skip:
                continue
            k = (j + 1) % n
            bm.faces.new((vr[i][j], vr[i][k], vr[i + 1][k], vr[i + 1][j]))
    if cap_first:
        bm.faces.new(list(reversed(vr[0])))
    if cap_last:
        bm.faces.new(vr[-1])
    return bm


def outward(bm, centre):
    s = 0.0
    for f in bm.faces:
        s += f.normal.dot(f.calc_center_median() - Vector(centre))
    if s < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.normal_update()


def ring_pts(c, r, f, rx, rz, cf, sides, phase=0.0):
    pts = []
    for i in range(sides):
        t = 2 * math.pi * (i + phase) / sides
        pts.append(c + r * (rx * math.cos(t)) + f * (cf + rz * math.sin(t)))
    return pts


def tube_pts(c, u, rad, sides, jit=None, phase=0.0):
    r = X - u * X.dot(u)
    if r.length < 0.2:
        r = Y - u * Y.dot(u)
    r.normalize()
    f = u.cross(r)
    return [c + (r * math.cos(2 * math.pi * (i + phase) / sides) + f * math.sin(2 * math.pi * (i + phase) / sides)) *
            (rad if jit is None else rad * jit[i]) for i in range(sides)]


# ---------------------------------------------------------------- skeleton import, pose
def import_skeleton():
    bpy.ops.import_scene.gltf(filepath=SKEL)
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    mesh = next(o for o in bpy.data.objects if o.type == 'MESH' and o.parent == arm)
    for o in list(bpy.data.objects):
        if o not in (arm, mesh, C.skull):
            bpy.data.objects.remove(o, do_unlink=True)
    return arm, mesh


def build_template_skull():
    """The project's low-poly skull (Tools/Art/GiantSkull) at a lower budget: clean orbits, nose, teeth, open jaw."""
    src = open(os.path.join(ROOT, "Tools", "Art", "GiantSkull", "build_giant_skull.py"), encoding="utf-8").read()
    src = src[:src.index("\n\nskull = build()")]
    for a, b in (("organic(skull, 0.11, 0.8, 14, 3200)", "organic(skull, 0.11, 0.8, 14, 430)"),
                 ("organic(jaw, 0.13, 1.0, 30, 1000)", "organic(jaw, 0.13, 1.0, 30, 170)"),
                 ("    b.width, b.segments = width, 2\n    apply_mod(ob, b)", "    ob.modifiers.remove(b)")):
        assert a in src, a
        src = src.replace(a, b)
    key = 'pieces.append(ellipsoid("Ember%s" % s, (s * 0.92, -1.75, 0.0), (0.22, 0.18, 0.22), 6, 4))'
    assert key in src
    src = src.replace(key, "pass")
    ns = {"__file__": os.path.join(ROOT, "Tools", "Art", "GiantSkull", "build_giant_skull.py"), "__name__": "giant_skull"}
    exec(compile(src, "giant_skull_template", "exec"), ns)
    sk = ns["build"]()
    cls = []
    for poly in sk.data.polygons:
        c = sk.data.color_attributes["Col"].data[poly.loop_indices[0]].color
        if c[0] < 0.2:
            cls.append(2)       # orbit / nose recess
        elif c[2] / max(c[0], 1e-6) < 0.78:
            cls.append(1)       # tooth
        else:
            cls.append(0)
    sk["cls"] = cls
    sk.data.color_attributes.remove(sk.data.color_attributes["Col"])
    return sk


def cls_of(g):
    if g in ('Head', 'Jaw'):
        return 'head'
    if g in ('Neck', 'Chest', 'Spine', 'Hips'):
        return g.lower()
    side = g[-1]
    base = g[:-2]
    if base == 'Shoulder':
        return 'sh_' + side
    if base == 'UpperArm':
        return 'uarm_' + side
    if base == 'LowerArm':
        return 'larm_' + side
    if base == 'UpperLeg':
        return 'uleg_' + side
    if base == 'LowerLeg':
        return 'lleg_' + side
    if base in ('Foot', 'Toes'):
        return 'foot_' + side
    return 'hand_' + side


TARGET = {'head': 720, 'neck': 50, 'chest': 560, 'spine': 130, 'hips': 300, 'sh_L': 40, 'sh_R': 40,
          'uarm_L': 70, 'uarm_R': 70, 'larm_L': 90, 'larm_R': 90, 'hand_L': 90, 'hand_R': 90,
          'uleg_L': 90, 'uleg_R': 90, 'lleg_L': 120, 'lleg_R': 120, 'foot_L': 40, 'foot_R': 40}


VOXEL = {'head': 0.0045, 'chest': 0.004, 'hips': 0.005, 'spine': 0.004, 'neck': 0.004, 'hand_L': 0.0035, 'hand_R': 0.0035,
         'foot_L': 0.005, 'foot_R': 0.005}


class Pose:
    def __init__(self, arm, mesh):
        self.arm, self.mesh = arm, mesh
        for b in arm.pose.bones:   # the glTF arrives in a non-rest pose: go back to the bind pose
            b.rotation_mode = 'QUATERNION'
            b.rotation_quaternion = (1, 0, 0, 0)
            b.location = (0, 0, 0)
            b.scale = (1, 1, 1)
        bpy.context.view_layer.update()
        self.mw = arm.matrix_world.copy()
        self.mwi = self.mw.inverted()
        self.vcls = []
        names = [g.name for g in mesh.vertex_groups]
        for v in mesh.data.vertices:
            g = max(v.groups, key=lambda e: e.weight).group
            self.vcls.append(cls_of(names[g]))

    def pb(self, n):
        return self.arm.pose.bones[n]

    def head(self, n):
        return self.mw @ self.pb(n).head

    def tail(self, n):
        return self.mw @ self.pb(n).tail

    def xf(self, n, m):
        pb = self.pb(n)
        pb.matrix = self.mwi @ m @ self.mw @ pb.matrix
        bpy.context.view_layer.update()

    def aim(self, n, d):
        h = self.head(n)
        cur = (self.tail(n) - h).normalized()
        q = cur.rotation_difference(Vector(d).normalized())
        self.xf(n, Matrix.Translation(h) @ q.to_matrix().to_4x4() @ Matrix.Translation(-h))

    def rot(self, n, axis, deg, pivot=None):
        h = self.head(n) if pivot is None else Vector(pivot)
        r = Matrix.Rotation(math.radians(deg), 4, Vector(axis).normalized())
        self.xf(n, Matrix.Translation(h) @ r @ Matrix.Translation(-h))

    def move(self, n, d):
        self.xf(n, Matrix.Translation(Vector(d)))

    def ik2(self, up, lo, target, pole):
        s = self.head(up)
        l1 = (self.tail(up) - s).length
        l2 = (self.tail(lo) - self.head(lo)).length
        t = Vector(target) - s
        d = min(max(t.length, abs(l1 - l2) + 0.01), l1 + l2 - 0.002)
        dr = t.normalized()
        pn = Vector(pole) - dr * Vector(pole).dot(dr)
        pn.normalize()
        a = (l1 * l1 - l2 * l2 + d * d) / (2 * d)
        h = math.sqrt(max(l1 * l1 - a * a, 0.0))
        e = s + dr * a + pn * h
        self.aim(up, e - s)
        self.aim(lo, Vector(target) - self.head(lo))

    def verts(self):
        dg = bpy.context.evaluated_depsgraph_get()
        ev = self.mesh.evaluated_get(dg)
        me = ev.to_mesh()
        mw = self.mesh.matrix_world
        pts = [mw @ v.co for v in me.vertices]
        ev.to_mesh_clear()
        return pts

    def extent(self, classes, axis):
        pts = self.verts()
        vals = [p[axis] for p, c in zip(pts, self.vcls) if c in classes]
        return min(vals), max(vals)

    def class_pts(self, classes):
        pts = self.verts()
        return [p for p, c in zip(pts, self.vcls) if c in classes]


def decimated_skeleton(pose):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = pose.mesh.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ev)
    me.transform(pose.mesh.matrix_world)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    groups = {}
    for f in bm.faces:
        groups.setdefault(pose.vcls[f.verts[0].index], []).append(f)
    out = {}
    for cls, faces in groups.items():
        if cls == 'head':
            continue
        nb = bmesh.new()
        vmap = {}
        for f in faces:
            vs = []
            for v in f.verts:
                if v.index not in vmap:
                    vmap[v.index] = nb.verts.new(v.co)
                vs.append(vmap[v.index])
            nb.faces.new(vs)
        nb.faces.ensure_lookup_table()
        tris = len(nb.faces)
        ob = mesh_object("Bone_" + cls, nb)
        C.pieces.append(ob)
        ratio = min(1.0, TARGET[cls] * C.skel_scale / max(1, tris))
        if ratio < 1.0:
            d = ob.modifiers.new("Dec", 'DECIMATE')
            d.ratio = ratio
            apply_mod(ob, d)
        for p in ob.data.polygons:
            p.use_smooth = False
        C.meta[ob.name] = dict(pal=BONE, kind=0, fn=None, jitter=True, bone=cls)
        out[cls] = ob
    bm.free()
    bpy.data.meshes.remove(me)
    # head: the template skull scaled to the v4 head's rest extent and carried by the Head bone
    sk = C.skull
    pts = [v.co.copy() for v in sk.data.vertices]
    smin = Vector([min(p[i] for p in pts) for i in range(3)])
    smax = Vector([max(p[i] for p in pts) for i in range(3)])
    rmin, rmax = C.head_rest
    kv = Vector((0.0285, 0.0335, 0.0325))   # human skull: ~0.14 wide, ~0.20 long, ~0.21 high with the jaw
    pb = pose.pb('Head')
    delta = (pose.mw @ pb.matrix) @ (pose.mw @ pb.bone.matrix_local).inverted()
    rc, sc = (rmin + rmax) / 2, (smin + smax) / 2
    for v in sk.data.vertices:
        v.co = delta @ (rc + Vector([(v.co - sc)[i] * kv[i] for i in range(3)]) - Vector((0, 0, 0.03)))
    sk.name = "Bone_head"
    C.pieces.append(sk)
    skc = list(sk["cls"])
    C.meta[sk.name] = dict(pal=BONE, kind=0, jitter=True, bone='head',
                           fn=lambda poly, ob: (CREV if skc[poly.index] == 2 else (TOOTH if skc[poly.index] == 1 else None)))
    print("SKULL front", tuple(round(x, 2) for x in delta.to_3x3() @ Vector((0, -1, 0))), "up", tuple(round(x, 2) for x in delta.to_3x3() @ Vector((0, 0, 1))))
    cen = sum((v.co for v in sk.data.vertices), Vector()) / len(sk.data.vertices)
    dk = [pl.center for pl in sk.data.polygons if sk["cls"][pl.index] == 2]
    dc = sum(dk, Vector()) / max(1, len(dk))
    print("SKULL face dir", tuple(round(x, 2) for x in (dc - cen).normalized()), "size", [round(max(v.co[i] for v in sk.data.vertices) - min(v.co[i] for v in sk.data.vertices), 3) for i in range(3)])
    return out


# ---------------------------------------------------------------- fit helpers
def fit(P0, u, classes, slab=0.04, reach=0.32):
    """Scan class vertices within a slab around P0 (normal u): returns r, f, rx, cf, rz."""
    r = X - u * X.dot(u)
    r.normalize()
    f = r.cross(u)
    pts = [p for p in C.cp(classes) if abs((p - P0).dot(u)) < slab and (p - P0).length < reach]
    if not pts:
        return r, f, 0.1, 0.0, 0.08
    rx = max(abs((p - P0).dot(r)) for p in pts)
    fs = [(p - P0).dot(f) for p in pts]
    return r, f, rx, (max(fs) + min(fs)) / 2, (max(fs) - min(fs)) / 2


def limb_radius(a, b, classes, t0=0.0, t1=1.0):
    d = (b - a)
    L = d.length
    u = d / L
    best = 0.02
    for p in C.cp(classes):
        s = (p - a).dot(u) / L
        if t0 <= s <= t1:
            best = max(best, (p - a - u * (p - a).dot(u)).length)
    return best


# ---------------------------------------------------------------- dressing
def tunic(pose, rng):
    """Closed 10-sided shell following the spine curve from pelvis to shoulders, larger than the ribcage."""
    h = pose.head
    hips_d = (pose.tail('Hips') - h('Hips')).normalized()
    base = [h('Hips') + hips_d * 0.01, h('Hips') + hips_d * 0.05, h('Spine'), (h('Spine') + h('Chest')) / 2, h('Chest'),
            (h('Chest') + pose.tail('Chest')) / 2, pose.tail('Chest')]
    pts = []
    for i, q in enumerate(base):
        pts.append(q)
        if i + 1 < len(base):
            pts.append((q + base[i + 1]) / 2)
    sides = 10
    rings = []
    classes = ('hips', 'spine', 'chest', 'sh_L', 'sh_R')
    n = len(pts)
    holes = range(4, 11)
    for i, p in enumerate(pts):
        u = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        r, f, rx, cf, rz = fit(p, u, classes if i >= 6 else classes[:3], slab=0.03)
        m = 0.02
        ring = []
        for j in range(sides):
            t = 2 * math.pi * j / sides
            fo = (rz + m) * math.sin(t)
            if i in holes and j in (1, 2, 3, 4):
                fo *= 0.82   # fabric sagging in between the ribs at the front opening
            ring.append(p + r * ((rx + m) * math.cos(t)) + f * (cf + fo))
        if i == 0:   # torn hem: sawtooth of irregular points
            ring = [q - u * (rng.uniform(0.04, 0.1) if j % 2 == 0 else rng.uniform(0.0, 0.03)) for j, q in enumerate(ring)]
        rings.append(ring)
    p = pose.tail('Chest') + (h('Neck') - pose.tail('Chest')) * 0.7
    u = (h('Neck') - h('Chest')).normalized()
    r, f, rx, cf, rz = fit(h('Neck'), u, ('neck', 'chest'), slab=0.05)
    rings.append(ring_pts(p, r, f, 0.075, 0.07, 0.0, sides, 0.0))
    skip = set()
    last = len(rings) - 2
    for j in range(sides):   # collar and shoulders torn away, a couple of straps remain
        if j not in (0, 5, 6):
            skip.add((last, j))
            skip.add((last + 1, j))
    for i in range(5, 10):   # the rib hole, ragged
        for j in (1, 2, 3):
            if j == 2 or (rng.random() < 0.45 and 6 <= i <= 8):
                skip.add((i, j))
    for j in range(sides):   # notches in the hem
        if rng.random() < 0.3:
            skip.add((0, j))
    bm = loft_bm(rings, skip)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    outward(bm, pts[4])
    ob = add_piece("Tunic", bm, TUNIC, 0, fn=cloth_fn)
    solidify(ob, 0.008, -1.0)
    return rings


def cloth_fn(poly, ob):
    return 1.0


def sleeve(pose, name, upper, lower, rng, pal, frac=(0.04, 0.58)):
    a, b = pose.head(upper), pose.tail(upper)
    rad = limb_radius(a, b, (C.cls_of_bone[upper],)) + 0.014
    u = (b - a).normalized()
    rings = []
    for k, t in enumerate((frac[0], 0.2, 0.38, frac[1])):
        c = a + (b - a) * t
        jit = [rng.uniform(0.9, 1.0) for _ in range(6)]
        ring = tube_pts(c, u, rad * (1.12 - 0.12 * t), 6, jit)
        if k == 3:
            ring = [q - u * (rng.uniform(0.05, 0.09) if j % 2 == 0 else rng.uniform(0.0, 0.025)) for j, q in enumerate(ring)]
        rings.append(ring)
    bm = loft_bm(rings)
    outward(bm, a)
    ob = add_piece(name, bm, pal, 0, fn=cloth_fn)
    solidify(ob, 0.008, -1.0)


def thigh_rag(pose, name, upper, lower, rng, pal):
    a, b = pose.head(upper), pose.tail(upper)
    rad = limb_radius(a, b, (C.cls_of_bone[upper],)) + 0.012
    u = (b - a).normalized()
    rings = []
    for k, t in enumerate((0.0, 0.3, 0.6, 0.92)):
        c = a + (b - a) * t
        ring = tube_pts(c, u, rad * (1.1 - 0.15 * t), 6, [rng.uniform(0.9, 1.0) for _ in range(6)])
        if k == 3:
            ring = [q - u * rng.uniform(0.0, 0.09) for q in ring]
        rings.append(ring)
    bm = loft_bm(rings)
    outward(bm, a)
    ob = add_piece(name, bm, pal, 0, fn=cloth_fn)
    solidify(ob, 0.01, -1.0)


def belt(pose, rng):
    h = pose.head
    p = h('Spine') + (h('Hips') - h('Spine')) * 0.1
    u = (pose.tail('Chest') - h('Hips')).normalized()
    u = (h('Chest') - h('Hips')).normalized()
    r, f, rx, cf, rz = fit(p, u, ('hips', 'spine'), slab=0.03)
    rx += 0.045
    rz += 0.045
    sides = 12
    rings = [ring_pts(p - u * 0.03, r, f, rx, rz, cf, sides), ring_pts(p + u * 0.03, r, f, rx, rz, cf, sides)]
    bm = loft_bm(rings)
    outward(bm, p + f * cf)
    ob = add_piece("Belt", bm, LEATHER_D, 0, jitter=True)
    solidify(ob, 0.012, 1.0)
    front = p + f * (cf + rz + 0.006)
    bm = box_bm(front, r, f, u, (0.05, 0.016, 0.05))
    add_piece("Buckle", bm, STEEL, 2)
    # belt tail
    bm = box_bm(front + r * 0.07 - u * 0.09, r, f, u, (0.03, 0.01, 0.2))
    add_piece("BeltTail", bm, LEATHER_D, 0)
    # pouch on the character's left hip (+X)
    pc = p + r * (rx + 0.005) + f * (cf * 0.5) - u * 0.07
    bm = box_bm(pc, r, f, u, (0.06, 0.09, 0.1), top=0.9)
    ob = add_piece("Pouch", bm, LEATHER, 0)
    bevel(ob, 0.01)
    bm = box_bm(pc + u * 0.055 + r * 0.004, r, f, u, (0.068, 0.098, 0.03))
    ob = add_piece("PouchFlap", bm, LEATHER_D, 0)
    bevel(ob, 0.008)
    C.pouch_pos = pc
    return pc


def boot(pose, side, rng):
    """Boot built on the posed foot: frame from the leg and toe directions, extents from the foot mesh."""
    s = 'L' if side > 0 else 'R'
    O = pose.head('Foot_' + s)
    toe = pose.tail('Toes_' + s)
    knee = pose.head('LowerLeg_' + s)
    a = (knee - O).normalized()
    f = (toe - O).normalized()
    u = a - f * a.dot(f)
    u.normalize()
    r = u.cross(f)
    pts = C.cp(('foot_' + s,))
    fs = [(q - O).dot(f) for q in pts]
    rs = [(q - O).dot(r) for q in pts]
    us = [(q - O).dot(u) for q in pts]
    f0, f1 = min(fs), max(fs)
    L = f1 - f0
    rmid = (min(rs) + max(rs)) / 2
    w = min(0.11, max(0.09, max(rs) - min(rs) + 0.03))
    ub = min(us) - 0.03
    stations = [(f0 - 0.02, 0.8, 0.12), (f0 + 0.4 * L, 0.95, 0.1), (f0 + 0.7 * L, 1.0, 0.075), (f0 + 0.9 * L, 0.85, 0.058),
                (f1 + 0.03, 0.45, 0.045)]
    rings = []
    for fp, ws, h in stations:
        uc = ub + h / 2
        ring = []
        for i in range(6):
            t = 2 * math.pi * i / 6
            ring.append(O + f * fp + r * (rmid + math.cos(t) * w / 2 * ws) + u * (uc + math.sin(t) * h / 2))
        rings.append(ring)
    bm = loft_bm(rings, None, True, True)
    outward(bm, O + f * (f0 + L / 2) + u * (ub + 0.04))

    def leather_fn(poly, ob, u=u):
        if poly.normal.dot(u) < -0.55:
            return LEATHER_D[0]
        return None
    add_piece("BootFoot_" + s, bm, LEATHER, 0, fn=leather_fn)
    bm = box_bm(O + f * (f0 + 0.035) + r * rmid + u * (ub + 0.005), r, f, u, (w * 0.8, 0.085, 0.03))
    add_piece("BootHeel_" + s, bm, LEATHER_D, 0)
    rad = limb_radius(O, knee, ('lleg_' + s,), 0.0, 0.5) + 0.016
    bm = prism_bm(O - a * 0.04, O + a * 0.22, rad, rad * 1.02, 8, True, 1.0, up=r)
    add_piece("BootShaft_" + s, bm, LEATHER, 0)
    bm = prism_bm(O + a * 0.215, O + a * 0.255, rad + 0.014, rad + 0.012, 8, True, 1.0, up=r)
    add_piece("BootCuff_" + s, bm, LEATHER_D, 0)
    bm = prism_bm(O + a * 0.13, O + a * 0.16, rad + 0.006, rad + 0.006, 8, True, 1.0, up=r)
    add_piece("BootStrap_" + s, bm, LEATHER_D, 0)
    ff = (f - a * f.dot(a)).normalized()
    bm = box_bm(O + a * 0.145 + ff * (rad + 0.01), r, ff, a, (0.03, 0.012, 0.03))
    add_piece("BootBuckle_" + s, bm, STEEL, 2)


def backpack(origin, ex, ey, ez, rng, H=0.42):
    """ex width, ey toward the wall/back, ez up; origin = centre of the bottom of the pack body."""
    W, D = 0.32, 0.2
    c = origin + ez * H / 2
    bm = box_bm(c, ex, ey, ez, (W, D, H), top=0.88, top_y=0.92)
    ob = add_piece("PackBody", bm, LEATHER, 0)
    bevel(ob, 0.025, 2)
    # lid flap
    bm = box_bm(origin + ez * (H - 0.05) - ey * 0.012, ex, ey, ez, (W * 0.9, D + 0.03, 0.14), top=0.95)
    ob = add_piece("PackFlap", bm, LEATHER_D, 0)
    bevel(ob, 0.012)
    # front pocket
    bm = box_bm(origin + ez * 0.13 - ey * (D / 2 + 0.03), ex, ey, ez, (W * 0.7, 0.07, 0.2), top=0.9)
    ob = add_piece("PackPocket", bm, LEATHER, 0)
    bevel(ob, 0.01)
    # straps and buckles over the front
    for s in (-1, 1):
        bm = box_bm(origin + ex * s * 0.09 + ez * 0.22 - ey * (D / 2 + 0.012), ex, ey, ez, (0.028, 0.012, 0.36))
        add_piece("PackStrap", bm, LEATHER_D, 0)
        bm = box_bm(origin + ex * s * 0.09 + ez * 0.3 - ey * (D / 2 + 0.024), ex, ey, ez, (0.034, 0.012, 0.034))
        add_piece("PackBuckle", bm, STEEL, 2)
    # bedroll on top
    a = origin + ez * (H + 0.075) - ey * 0.01 - ex * 0.19
    b = origin + ez * (H + 0.075) - ey * 0.01 + ex * 0.19
    bm = prism_bm(a, b, 0.078, 0.078, 8, True, 1.0, up=ey)
    ob = add_piece("Bedroll", bm, BURLAP, 0)
    bevel(ob, 0.008)
    for s in (-1, 1):
        bm = prism_bm(a + (b - a) * (0.5 + s * 0.3), a + (b - a) * (0.5 + s * 0.3) + ex * 0.03 * s, 0.085, 0.085, 8, True, 1.0, up=ey)
        add_piece("BedrollBand", bm, ROPE, 0)
    # frayed rolled end
    bm = prism_bm(b, b + ex * 0.02, 0.07, 0.05, 6, True, 1.0, up=ey)
    add_piece("BedrollEnd", bm, [P(98, 74, 40)], 0)
    # shoulder straps hanging at the side
    for s in (-1, 1):
        bm = box_bm(origin + ex * s * 0.12 + ey * (-0.0) + ez * 0.2 + ey * (D / 2 - 0.0) * 0 - ez * 0, ex, ey, ez, (0.04, 0.02, 0.0001))
        bm.free()


def sword(base, d, rng):
    """Blade pointing along d (horizontal), flat on the floor, grip end at base."""
    d = Vector((d.x, d.y, 0)).normalized()
    w = Z.cross(d).normalized()
    z0 = 0.0
    g0 = base + Z * 0.012
    # grip
    bm = prism_bm(g0, g0 + d * 0.12, 0.014, 0.016, 8, True, 1.0, up=Z)
    add_piece("SwordGrip", bm, WOOD, 1)
    bm = prism_bm(g0 - d * 0.03, g0 + d * 0.0, 0.026, 0.02, 6, True, 1.0, up=Z)
    ob = add_piece("SwordPommel", bm, IRON, 2)
    # guard
    bm = box_bm(g0 + d * 0.13, d, w, Z, (0.02, 0.19, 0.02))
    ob = add_piece("SwordGuard", bm, IRON, 2)
    bevel(ob, 0.004)
    # blade: diamond section tapering to a point, slightly bent
    pts = []
    L = 0.72
    sections = [(0.0, 0.026, 0.007), (0.25, 0.024, 0.0065), (0.5, 0.019, 0.005), (0.66, 0.011, 0.003)]
    bm = bmesh.new()
    rings = []
    for (s, hw, th) in sections:
        c = g0 + d * (0.14 + s) + w * (0.0006 * s * s * 10)
        rings.append([bm.verts.new(c + w * hw), bm.verts.new(c + Z * th), bm.verts.new(c - w * hw), bm.verts.new(c - Z * th)])
    tip = bm.verts.new(g0 + d * (0.14 + L) + w * 0.0)
    for i in range(len(rings) - 1):
        for j in range(4):
            k = (j + 1) % 4
            bm.faces.new((rings[i][j], rings[i][k], rings[i + 1][k], rings[i + 1][j]))
    for j in range(4):
        k = (j + 1) % 4
        bm.faces.new((rings[-1][j], rings[-1][k], tip))
    bm.faces.new(list(reversed(rings[0])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    def blade_fn(poly, ob):
        return None
    add_piece("SwordBlade", bm, STEEL, 2, fn=lambda poly, ob: (rng.choice(RUST) if rng.random() < 0.22 else None))


def hand_axe(base, d, rng):
    d = Vector((d.x, d.y, 0)).normalized()
    w = Z.cross(d).normalized()
    g0 = base + Z * 0.016
    bm = prism_bm(g0, g0 + d * 0.5, 0.017, 0.014, 8, True, 1.0, up=Z)
    add_piece("AxeHaft", bm, WOOD, 1)
    he = g0 + d * 0.45
    pts = []
    for sa in (-1, 1):
        for sb in (-1, 1):
            for st in (-1, 1):
                pts.append(he + d * (sa * 0.03) + w * (sb * 0.03) + Z * (st * 0.018))
    for sa in (-1, 1):
        for st in (-1, 1):
            pts.append(he + d * (sa * 0.075) + w * 0.125 + Z * (st * 0.003))
    bm = hull_bm(pts)
    add_piece("AxeHead", bm, IRON, 2, fn=lambda poly, ob: (rng.choice(STEEL) if poly.center.dot(Vector((0, 0, 0))) == 0 and False else None))
    bm = box_bm(he - w * 0.04, d, w, Z, (0.05, 0.02, 0.036))
    add_piece("AxePoll", bm, IRON_D, 2)


def torch_stub(base, d, rng):
    d = Vector((d.x, d.y, 0)).normalized()
    a = base + Z * 0.022
    bm = prism_bm(a, a + d * 0.3, 0.019, 0.022, 7, True, 1.0, up=Z)
    add_piece("TorchShaft", bm, PITCH, 1)
    e = a + d * 0.3
    rings = []
    bm = bmesh.new()
    rr = []
    for k, (t, rad) in enumerate(((0.0, 0.024), (0.05, 0.037), (0.1, 0.04), (0.14, 0.03))):
        c = e + d * t
        ring = tube_pts(c, d, rad, 7, [rng.uniform(0.85, 1.0) for _ in range(7)])
        if k == 3:
            ring = [q + d * rng.uniform(-0.03, 0.01) for q in ring]
        rr.append([bm.verts.new(q) for q in ring])
    for i in range(3):
        for j in range(7):
            k2 = (j + 1) % 7
            bm.faces.new((rr[i][j], rr[i][k2], rr[i + 1][k2], rr[i + 1][j]))
    bm.faces.new(list(reversed(rr[0])))
    bm.faces.new(rr[3])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    add_piece("TorchHead", bm, COAL, 0)
    bm = prism_bm(e - d * 0.005, e + d * 0.025, 0.027, 0.027, 7, True, 1.0, up=Z)
    add_piece("TorchBand", bm, ROPE, 0)


def coins(centre, rng, n=7, spread=0.12):
    for i in range(n):
        for _ in range(20):
            p = Vector((centre.x + rng.uniform(-spread, spread), centre.y + rng.uniform(-spread, spread), 0))
            if all((p - q).length > 0.03 for q in C.coin_pos):
                break
        C.coin_pos.append(p)
        rad = 0.013
        if rng.random() < 0.3:   # leaning on another coin
            tilt = rng.uniform(0.2, 0.5)
            ax = Vector((math.cos(rng.uniform(0, 6.28)), math.sin(rng.uniform(0, 6.28)), 0)).normalized()
            n_ = Vector((ax.y * math.sin(tilt), -ax.x * math.sin(tilt), math.cos(tilt)))
            c = p + Vector((0, 0, 0.007))
        else:
            n_ = Z.copy()
            c = p + Vector((0, 0, 0.002))
        bm = prism_bm(c - n_ * 0.0015, c + n_ * 0.0015, rad, rad, 6, True, 1.0, up=Z)
        add_piece("Coin%d" % i, bm, BRASS, 2)


# ---------------------------------------------------------------- colouring and finishing
def colour_all(rng):
    for ob in C.pieces:
        meta = C.meta[ob.name]
        me = ob.data
        if "Col" not in me.color_attributes:
            me.color_attributes.new("Col", 'FLOAT_COLOR', 'CORNER')
        col = me.color_attributes["Col"]
        pal, kind = meta['pal'], meta['kind']
        for poly in me.polygons:
            ctr = poly.center
            rgb = rng.choice(pal)
            k = rng.uniform(0.93, 1.06)
            if meta['fn'] is not None and meta.get('bone'):
                alt = meta['fn'](poly, ob)
                if alt is not None:
                    rgb = alt
            if meta.get('bone') and meta['bone'] != 'head':
                for j in C.joints:
                    if (ctr - j).length < 0.032:
                        k *= 0.6
                        break
                if poly.normal.z < -0.5:
                    k *= 0.82
            elif meta['fn'] is not None:
                alt = meta['fn'](poly, ob)
                if alt is not None and alt != 1.0:
                    rgb = alt
            if ob.name.startswith("Tunic") or ob.name.startswith("Sleeve") or ob.name.startswith("Rag"):
                if poly.normal.z < -0.5:
                    k *= 0.8
            rgb = tuple(min(1.0, v * k) for v in rgb)
            for li in poly.loop_indices:
                col.data[li].color = (rgb[0], rgb[1], rgb[2], kind / 10.0)
        for poly in me.polygons:
            poly.use_smooth = False


def finish(name, extra_bvh=None):
    rows = []
    for o in C.pieces:
        o.data.calc_loop_triangles()
        zs = [(o.matrix_world @ v.co).z for v in o.data.vertices]
        rows.append((len(o.data.loop_triangles), o.name, min(zs)))
    for sfx in ('_L', '_R'):
        grp = [o for o in C.pieces if o.name.startswith('Boot') and o.name.endswith(sfx)]
        lo = min(min((o.matrix_world @ v.co).z for v in o.data.vertices) for o in grp)
        if lo < -0.004:
            for o in grp:
                o.data.transform(Matrix.Translation((0, 0, -lo - 0.003)))
    print("PIECES", name, " ".join("%s:%d(z%.3f)" % (n, t, z) for t, n, z in sorted(rows, reverse=True)))
    bpy.ops.object.select_all(action='DESELECT')
    for ob in C.pieces:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = C.pieces[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    me = ob.data
    me.update()
    # ambient occlusion by ray casting (crevices, floor contact) multiplies the colours
    me.calc_loop_triangles()
    verts = [v.co.copy() for v in me.vertices]
    tris = [tuple(t.vertices) for t in me.loop_triangles]
    base = len(verts)
    for quad in C.helper_quads:
        q = [Vector(p) for p in quad]
        verts += q
        tris += [(base, base + 1, base + 2), (base, base + 2, base + 3)]
        base += 4
    bvh = BVHTree.FromPolygons(verts, tris)
    dirs = []
    n = 14
    for i in range(n):
        zz = (i + 0.5) / n
        rad = math.sqrt(1 - zz * zz)
        a = i * 2.399963
        dirs.append((rad * math.cos(a), rad * math.sin(a), zz))
    col = me.color_attributes["Col"]
    for poly in me.polygons:
        nrm = poly.normal
        t = nrm.cross(Z if abs(nrm.z) < 0.9 else X).normalized()
        b = nrm.cross(t)
        o = poly.center + nrm * 0.003
        hit = 0
        for (dx, dy, dz) in dirs:
            d = t * dx + b * dy + nrm * dz
            if bvh.ray_cast(o, d, 0.08)[0] is not None:
                hit += 1
        k = 1.0 - 0.5 * (hit / n)
        for li in poly.loop_indices:
            c = col.data[li].color
            col.data[li].color = (c[0] * k, c[1] * k, c[2] * k, c[3])
    me.color_attributes.active_color = me.color_attributes["Col"]
    me.color_attributes.render_color_index = me.color_attributes.active_color_index
    while len(me.uv_layers):
        me.uv_layers.remove(me.uv_layers[0])
    uv = me.uv_layers.new(name="UVMap")
    uv.data.foreach_set("uv", [0.0] * (2 * len(me.loops)))
    me.materials.clear()
    for p in me.polygons:
        p.use_smooth = False
    return ob


def review(ob, tag, centre, size, views):
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = next((e for e in engines if "EEVEE" in e), engines[0])
    mat = bpy.data.materials.new("Rev")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    attr = nodes.new("ShaderNodeVertexColor")
    attr.layer_name = "Col"
    mat.node_tree.links.new(attr.outputs[0], bsdf.inputs[0])
    bsdf.inputs["Roughness"].default_value = 0.9
    ob.data.materials.append(mat)
    helpers = []
    fm = bpy.data.materials.new("Floor")
    fm.use_nodes = True
    next(n for n in fm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs[0].default_value = (0.09, 0.09, 0.085, 1)
    for quad in C.helper_quads:
        bm = bmesh.new()
        bm.faces.new([bm.verts.new(p) for p in quad])
        h = mesh_object("Helper", bm)
        h.data.materials.append(fm)
        helpers.append(h)
    for name, rot, energy in (("Key", (math.radians(55), 0, math.radians(-35)), 4.0),
                              ("Fill", (math.radians(70), 0, math.radians(140)), 1.4)):
        light = bpy.data.objects.new(name, bpy.data.lights.new(name, 'SUN'))
        light.data.energy = energy
        light.rotation_euler = rot
        scene.collection.objects.link(light)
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
    for name, direction, dist, tgt in views:
        d = Vector(direction).normalized()
        cam.location = Vector(tgt if tgt else centre) + d * dist
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(REVIEW, "DeadAdventurer_%s-%s.png" % (tag, name))
        bpy.ops.render.render(write_still=True)
    for o in helpers + [cam, bpy.data.objects["Key"], bpy.data.objects["Fill"]]:
        bpy.data.objects.remove(o, do_unlink=True)
    ob.data.materials.clear()


def export(ob, tag):
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(SRC, exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "DeadAdventurer_%s.fbx" % tag), use_selection=True,
                             object_types={'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                             axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE', colors_type='SRGB',
                             use_mesh_modifiers=True, bake_space_transform=True, add_leaf_bones=False)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SRC, "DeadAdventurer_%s.blend" % tag))


def report(ob, tag):
    me = ob.data
    me.calc_loop_triangles()
    pts = [ob.matrix_world @ v.co for v in me.vertices]
    mn = [min(p[i] for p in pts) for i in range(3)]
    mx = [max(p[i] for p in pts) for i in range(3)]
    print("DEADADV %s tris=%d bbox x[%.3f,%.3f] y[%.3f,%.3f] z[%.3f,%.3f]" % (
        tag, len(me.loop_triangles), mn[0], mx[0], mn[1], mx[1], mn[2], mx[2]))


# ---------------------------------------------------------------- the two poses
BONE_OF_CLASS = {'hips': 'Hips', 'spine': 'Spine', 'chest': 'Chest', 'neck': 'Neck', 'head': 'Head',
                 'uarm_L': 'UpperArm_L', 'uarm_R': 'UpperArm_R', 'uleg_L': 'UpperLeg_L', 'uleg_R': 'UpperLeg_R'}


def setup(tag, seed):
    C.meta, C.pieces, C.coin_pos, C.helper_quads, C.joints = {}, [], [], [], []
    C.rng = random.Random(seed)
    clear()
    C.skull = build_template_skull()
    arm, mesh = import_skeleton()
    pose = Pose(arm, mesh)
    hp = pose.class_pts(('head',))
    C.head_rest = (Vector([min(p[i] for p in hp) for i in range(3)]), Vector([max(p[i] for p in hp) for i in range(3)]))
    C.pose = pose
    C.cp = pose.class_pts
    C.cls_of_bone = {'UpperArm_L': 'uarm_L', 'UpperArm_R': 'uarm_R', 'UpperLeg_L': 'uleg_L', 'UpperLeg_R': 'uleg_R'}
    return pose


def joints(pose):
    names = ['UpperArm_L', 'LowerArm_L', 'Hand_L', 'UpperArm_R', 'LowerArm_R', 'Hand_R', 'UpperLeg_L', 'LowerLeg_L',
             'Foot_L', 'UpperLeg_R', 'LowerLeg_R', 'Foot_R', 'Neck', 'Head', 'Spine', 'Chest']
    C.joints = [pose.head(n) for n in names]


def build_sitting():
    pose = setup("Sitting", 3011)
    C.skel_scale = 1.0
    rng = C.rng
    # torso: pelvis tilted back, spine curving forward, head drooping
    pose.aim('Hips', (0, 0.22, 1))
    pose.aim('Spine', (0, -0.10, 1))
    pose.aim('Chest', (0, -0.30, 1))
    pose.aim('Neck', (0, -0.35, 1))
    pose.aim('Head', (0.1, -0.5, 1))
    pose.rot('Head', (0, -1, 0), 0)
    pose.aim('Shoulder_L', (1, -0.25, -0.35))
    pose.aim('Shoulder_R', (-1, -0.25, -0.35))
    # place: pelvis centre x = 0, floor under the pelvis, back on the wall (tunic adds ~0.04)
    z0 = pose.extent(('hips',), 2)[0]
    ymax = pose.extent(('hips', 'spine', 'chest'), 1)[1]
    pose.move('Hips', (-pose.head('Hips').x, 0.355 - ymax, -z0 - 0.003))
    # head tilted to the character's left, face down
    pose.rot('Head', (0, -1, 0.35), 24)
    # legs
    hl, hr = pose.head('UpperLeg_L'), pose.head('UpperLeg_R')
    pose.ik2('UpperLeg_L', 'LowerLeg_L', (hl.x + 0.05, hl.y - 0.93, 0.085), (0.1, 0, 1))
    pose.aim('Foot_L', (0.3, -0.25, 1))
    pose.ik2('UpperLeg_R', 'LowerLeg_R', (hr.x + 0.1, hr.y - 0.43, 0.075), (-1, -0.25, 0.1))
    pose.aim('Foot_R', (-1, -0.45, 0.15))
    # arms: left hand in the lap, right arm hanging to the floor
    sl, sr = pose.head('UpperArm_L'), pose.head('UpperArm_R')
    pose.ik2('UpperArm_L', 'LowerArm_L', (0.12, hl.y - 0.3, 0.2), (0.7, 0.3, -0.2))
    pose.aim('Hand_L', (-0.25, -1, -0.15))
    pose.ik2('UpperArm_R', 'LowerArm_R', (sr.x - 0.15, sr.y - 0.0, 0.06), (-0.4, 0.8, 0.0))
    pose.aim('Hand_R', (-0.15, -1, -0.1))
    joints(pose)
    dress_common(pose, rng, sitting=True)
    # props
    wall = 0.40
    pack_o = Vector((0.5, wall - 0.105, 0.0))
    backpack(pack_o, Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)), rng)
    hr_hand = pose.head('Hand_R')
    sword(Vector((hr_hand.x - 0.15, hr_hand.y - 0.12, 0)), Vector((-0.28, -1, 0)), rng)
    torch_stub(Vector((-0.42, -0.62, 0)), Vector((0.9, -0.35, 0)), rng)
    pp = C.pouch_pos
    coins(Vector((pp.x + 0.12, pp.y - 0.1, 0)), rng)
    C.helper_quads = [((-3, -3, 0), (3, -3, 0), (3, 3, 0), (-3, 3, 0)), ((-3, wall, 0), (3, wall, 0), (3, wall, 2), (-3, wall, 2))]
    drop_rig()
    colour_all(C.rng)
    ob = finish("DeadAdventurer_Sitting")
    return ob


def dress_common(pose, rng, sitting):
    C.skel = decimated_skeleton(pose)
    tunic(pose, rng)
    belt(pose, rng)
    sleeve(pose, "Sleeve_R", 'UpperArm_R', 'LowerArm_R', rng, TUNIC)
    sleeve(pose, "Sleeve_L", 'UpperArm_L', 'LowerArm_L', rng, TUNIC)
    thigh_rag(pose, "Rag_L", 'UpperLeg_L', 'LowerLeg_L', rng, RAG_O)
    boot(pose, 1, rng)
    boot(pose, -1, rng)


def build_lying():
    pose = setup("Lying", 4021)
    C.skel_scale = 1.0
    rng = C.rng
    pose.aim('Hips', (0, -1, 0.0))
    pose.aim('Spine', (0.05, -1, 0.05))
    pose.aim('Chest', (0.0, -1, 0.04))
    pose.aim('Neck', (0.1, -1, 0.25))
    pose.aim('Head', (0.2, -1, 0.1))
    pose.aim('Shoulder_L', (1, -0.15, 0.1))
    pose.aim('Shoulder_R', (-1, -0.15, 0.1))
    z0 = pose.extent(('hips', 'chest', 'head'), 2)[0]
    pose.move('Hips', (-pose.head('Hips').x, 0, -z0 - 0.003))
    h = pose.head
    hl, hr = h('UpperLeg_L'), h('UpperLeg_R')
    sl, sr = h('UpperArm_L'), h('UpperArm_R')
    pose.ik2('UpperLeg_L', 'LowerLeg_L', (hl.x + 0.1, hl.y + 0.5, 0.06), (1, 0, 0.05))
    pose.aim('Foot_L', (0.2, 1, 0.0))
    pose.ik2('UpperLeg_R', 'LowerLeg_R', (hr.x - 0.05, hr.y + 0.58, 0.06), (-1, 0, 0.05))
    pose.aim('Foot_R', (-0.15, 1, 0.0))
    pose.ik2('UpperArm_L', 'LowerArm_L', (sl.x + 0.3, sl.y - 0.34, 0.05), (0.5, 0, 1))
    pose.aim('Hand_L', (0.1, -1, 0))
    pose.ik2('UpperArm_R', 'LowerArm_R', (sr.x - 0.1, sr.y + 0.4, 0.06), (-1, 0, 0.3))
    pose.aim('Hand_R', (0, 1, 0))
    pose.rot('Head', (0, -1, 0), 40)
    # centre along y
    lo, hi = -0.0, 0.0
    joints(pose)
    dress_common(pose, rng, sitting=False)
    # pack on his back (back faces +Z)
    ch = (pose.head('Chest') + pose.tail('Chest')) / 2
    ez = Vector((0, -1, 0))
    ey = Vector((0, 0, -1))
    ex = ey.cross(ez)
    zb = max(p.z for p in C.cp(('chest', 'spine'))) + 0.035
    backpack(Vector((ch.x, pose.head('Spine').y + 0.17, zb + 0.105)), ex, ey, ez, rng, 0.33)
    hl_hand = pose.head('Hand_L')
    hand_axe(Vector((hl_hand.x + 0.12, hl_hand.y + 0.62, 0)), Vector((-0.1, -1, 0)), rng)
    torch_stub(Vector((-0.5, -0.3, 0)), Vector((0.2, 1, 0)), rng)
    pp = C.pouch_pos
    coins(Vector((pp.x + 0.14, pp.y + 0.05, 0)), rng)
    C.helper_quads = [((-3, -3, 0), (3, -3, 0), (3, 3, 0), (-3, 3, 0))]
    drop_rig()
    colour_all(C.rng)
    ob = finish("DeadAdventurer_Lying")
    return ob


def drop_rig():
    for o in (C.pose.mesh, C.pose.arm):
        bpy.data.objects.remove(o, do_unlink=True)
    for arm in list(bpy.data.armatures):
        if arm.users == 0:
            bpy.data.armatures.remove(arm)


def bbox(ob):
    pts = [ob.matrix_world @ v.co for v in ob.data.vertices]
    mn = Vector([min(p[i] for p in pts) for i in range(3)])
    mx = Vector([max(p[i] for p in pts) for i in range(3)])
    return mn, mx


def main():
    ob = build_sitting()
    mn, mx = bbox(ob)
    review(ob, "Sitting", (mn + mx) / 2, 1.0, [
        ("3q", (-0.7, -0.8, 0.45), 3.0, (0, 0, 0.4)),
        ("side", (-1, -0.05, 0.12), 3.0, (0, 0, 0.4)),
        ("top", (0, -0.12, 1), 3.4, (0, -0.1, 0.0)),
        ("front", (0.1, -1, 0.2), 3.0, (0, 0, 0.4)),
        ("close", (0.5, -0.8, 0.4), 1.5, (0, 0.1, 0.4))])
    report(ob, "Sitting")
    export(ob, "Sitting")
    ob = build_lying()
    mn, mx = bbox(ob)
    review(ob, "Lying", (mn + mx) / 2, 1.0, [
        ("3q", (-0.7, -0.8, 0.9), 3.6, (0, 0, 0.1)),
        ("side", (-1, 0, 0.12), 3.6, (0, 0, 0.1)),
        ("top", (0, -0.02, 1), 3.6, (0, 0, 0.0)),
        ("front", (0.3, -1, 0.35), 3.4, (0, 0, 0.1)),
        ("close", (0.5, -0.5, 0.7), 1.6, (0, 0, 0.1))])
    report(ob, "Lying")
    export(ob, "Lying")


main()
