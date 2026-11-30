"""Faceted low-poly mesh helpers for the Oathbroken Knight (faceted version).

All functions build flat-shaded meshes in world space (metres, Z up, front = -Y)
and return the new object. Nothing here touches files.
"""
import math
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

RNG = random.Random(303)


def frame(axis, up=Vector((0, -1, 0))):
    """Orthonormal (u, v, w) with w along axis; u roughly follows `up`."""
    w = axis.normalized()
    if abs(w.dot(up.normalized())) > 0.95:
        up = Vector((1, 0, 0)) if abs(w.x) < 0.9 else Vector((0, 0, 1))
    u = (up - w * up.dot(w)).normalized()
    v = w.cross(u)
    return u, v, w


def _finish(name, bm, mat=None, coll=None):
    me = bpy.data.meshes.new(name)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = False
    ob = bpy.data.objects.new(name, me)
    (coll or bpy.context.scene.collection).objects.link(ob)
    if mat:
        me.materials.append(mat)
    return ob


def loft(name, rings, mat=None, cap_start=True, cap_end=True, closed=True, coll=None):
    """Connect rings (lists of Vector, equal length) into a faceted surface."""
    bm = bmesh.new()
    vrings = [[bm.verts.new(p) for p in r] for r in rings]
    n = len(rings[0])
    seg = n if closed else n - 1
    for a, b in zip(vrings, vrings[1:]):
        for i in range(seg):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if closed:
        if cap_start:
            bm.faces.new(list(reversed(vrings[0])))
        if cap_end:
            bm.faces.new(vrings[-1])
    return _finish(name, bm, mat, coll)


def ring(center, u, v, rx, ry, sides, phase=0.0, shape=None):
    pts = []
    for i in range(sides):
        t = phase + 2 * math.pi * i / sides
        k = shape(t) if shape else 1.0
        pts.append(center + u * (math.cos(t) * rx * k) + v * (math.sin(t) * ry * k))
    return pts


def bone(name, a, b, profile, sides=6, up=Vector((0, -1, 0)), mat=None, jitter=0.0, coll=None, phase=0.0):
    """Faceted long bone from a to b. profile: [(t, rx, ry), ...], t in 0..1 along a->b.

    rx is the radius along `up` (front/back), ry the side radius.
    jitter randomises ring radii slightly for a hand-cut look.
    """
    a, b = Vector(a), Vector(b)
    u, v, w = frame(b - a, up)
    rings = []
    for t, rx, ry in profile:
        c = a.lerp(b, t)
        j = 1.0 + (RNG.uniform(-jitter, jitter) if jitter else 0.0)
        rings.append(ring(c, u, v, rx * j, ry * j, sides, phase))
    # pinch the end caps to a point-ish facet so ends read as knuckles
    return loft(name, rings, mat, coll=coll)


def sweep(name, points, radius, sides=4, mat=None, coll=None, up=Vector((0, 0, 1)), radii=None):
    """Tube along a polyline. radii optionally gives a radius per point."""
    pts = [Vector(p) for p in points]
    rings = []
    for i, p in enumerate(pts):
        a = pts[max(i - 1, 0)]
        b = pts[min(i + 1, len(pts) - 1)]
        u, v, _ = frame(b - a, up)
        r = radii[i] if radii else radius
        rings.append(ring(p, u, v, r, r, sides, math.pi / sides))
    return loft(name, rings, mat, coll=coll)


def tapered_box(name, center, size, mat=None, taper=(1.0, 1.0), coll=None, rot=None):
    """Box with top face scaled by taper (x, y). size = (sx, sy, sz)."""
    sx, sy, sz = (s / 2 for s in size)
    tx, ty = taper
    bm = bmesh.new()
    vs = [bm.verts.new(Vector((x, y, -sz))) for x, y in ((-sx, -sy), (sx, -sy), (sx, sy), (-sx, sy))]
    vt = [bm.verts.new(Vector((x * tx, y * ty, sz))) for x, y in ((-sx, -sy), (sx, -sy), (sx, sy), (-sx, sy))]
    bm.faces.new(list(reversed(vs)))
    bm.faces.new(vt)
    for i in range(4):
        j = (i + 1) % 4
        bm.faces.new((vs[i], vs[j], vt[j], vt[i]))
    m = Matrix.Translation(Vector(center)) @ (rot.to_4x4() if rot else Matrix.Identity(4))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    return _finish(name, bm, mat, coll)


def ico(name, center, radius, mat=None, scale=(1, 1, 1), subdiv=1, coll=None):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=radius)
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return _finish(name, bm, mat, coll)


def oct_stud(name, center, normal, r=0.006, h=0.004, mat=None, coll=None):
    """Small 4-sided pyramid rivet sitting on a surface with given normal."""
    n = Vector(normal).normalized()
    u, v, _ = frame(n, Vector((0, 0, 1)))
    c = Vector(center)
    bm = bmesh.new()
    base = [bm.verts.new(c + (u * math.cos(k) + v * math.sin(k)) * r) for k in (0, math.pi / 2, math.pi, 1.5 * math.pi)]
    tip = bm.verts.new(c + n * h)
    bm.faces.new(list(reversed(base)))
    for i in range(4):
        bm.faces.new((base[i], base[(i + 1) % 4], tip))
    return _finish(name, bm, mat, coll)


def solidify_apply(ob, thickness, offset=-1.0):
    mod = ob.modifiers.new("solid", "SOLIDIFY")
    mod.thickness = thickness
    mod.offset = offset
    mod.use_even_offset = True
    with bpy.context.temp_override(object=ob, active_object=ob):
        bpy.ops.object.modifier_apply(modifier=mod.name)
    for p in ob.data.polygons:
        p.use_smooth = False
    return ob


def join(name, objs):
    objs = [o for o in objs if o]
    if not objs:
        return None
    ctx = {"active_object": objs[0], "selected_editable_objects": objs, "object": objs[0]}
    with bpy.context.temp_override(**ctx):
        bpy.ops.object.join()
    objs[0].name = name
    objs[0].data.name = name
    return objs[0]
