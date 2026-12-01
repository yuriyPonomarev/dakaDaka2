"""Temple Widow gear on the v4 skeleton, authored live through the Blender MCP.

Run inside the open Blender (MCP execute_blender_code):
    exec(open(r"<root>/Tools/Art/TempleWidowMCP/gear.py").read())
It expects SourceArt/Original/TempleWidowMCP/TempleWidowMCP.blend (v4 archive copy)
to be open. Every object it creates is named "TW_*" and is rebuilt on each run.
Coordinates are world space in the rig's rest pose (rig faces -Y, Z up, metres).
"""
from math import atan2, cos, exp, floor, sin, pi, radians
import random

import bpy
from mathutils import Matrix, Quaternion, Vector

RIG = bpy.data.objects['Skeleton_v4']
BODY = bpy.data.objects['AnatomicalSkeleton']
V = Vector
rnd = random.Random(6)


# ---------------------------------------------------------------- helpers
def clear():
    for o in [o for o in bpy.data.objects if o.name.startswith('TW_')]:
        bpy.data.objects.remove(o, do_unlink=True)
    for m in [m for m in bpy.data.meshes if m.users == 0]:
        bpy.data.meshes.remove(m)


def mat(name, color, rough=0.85, metal=0.0, two_sided=False):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (*color, 1)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs['Base Color'].default_value = (*color, 1)
    bsdf.inputs['Roughness'].default_value = rough
    bsdf.inputs['Metallic'].default_value = metal
    m.use_backface_culling = not two_sided
    return m


MATS = {}


def materials():
    MATS.update(
        plum=mat('TW_Plum', (0.20, 0.075, 0.10), two_sided=True),
        veil=mat('TW_Veil', (0.50, 0.45, 0.37), two_sided=True),
        hood=mat('TW_HoodPurple', (0.075, 0.012, 0.05), two_sided=True),
        cape=mat('TW_Cape', (0.30, 0.27, 0.23), two_sided=True),
        stripe_a=mat('TW_StripePlum', (0.06, 0.016, 0.035), two_sided=True),
        stripe_b=mat('TW_StripeLinen', (0.17, 0.14, 0.11), two_sided=True),
        leather=mat('TW_Leather', (0.20, 0.11, 0.06), 0.7),
        brass=mat('TW_Brass', (0.55, 0.38, 0.15), 0.45, 1.0),
        steel=mat('TW_Steel', (0.42, 0.40, 0.37), 0.42, 1.0),
        grip=mat('TW_Grip', (0.12, 0.07, 0.04), 0.8),
    )


def make(name, verts, faces, mats, slots=None, smooth=False):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.validate()
    for m in mats:
        me.materials.append(MATS[m])
    if slots:
        for p, s in zip(me.polygons, slots):
            p.material_index = s
    for p in me.polygons:
        p.use_smooth = smooth
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = RIG
    ob.matrix_parent_inverse = RIG.matrix_world.inverted()
    ob.modifiers.new('Armature', 'ARMATURE').object = RIG
    # simple box UVs so the meshes can be baked into an atlas later
    uv = me.uv_layers.new(name='UVMap')
    for loop in me.loops:
        co = me.vertices[loop.vertex_index].co
        uv.data[loop.index].uv = (co.x + co.y * 0.7 + 0.5, co.z * 0.5)
    return ob


def weights(ob, fn):
    """fn(world_co) -> {bone: weight}."""
    groups = {}
    mw = ob.matrix_world
    for v in ob.data.vertices:
        for bone, w in fn(mw @ v.co).items():
            if w <= 0:
                continue
            g = groups.get(bone) or ob.vertex_groups.new(name=bone)
            groups[bone] = g
            g.add([v.index], w, 'REPLACE')


def rest_head(name):
    return RIG.matrix_world @ RIG.data.bones[name].head_local


def rest_tail(name):
    return RIG.matrix_world @ RIG.data.bones[name].tail_local


def smoothstep(a, b, x):
    t = min(1, max(0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- cloth bones
# Hanging cloth gets its own bones (child of Hips/Chest). The motion solver points
# them down every frame (gravity), bent by the thighs, so panels neither stick out
# with the tilted pelvis nor flare with the legs. (name, parent, head, tail)
CLOTH = []


def cloth_bones():
    stale = [b.name for b in RIG.data.bones if b.name.startswith(('Cape_', 'Skirt_', 'Veil_'))
             and b.name not in {c[0] for c in CLOTH}]
    if not CLOTH and not stale:
        return
    vl = bpy.context.view_layer
    hidden = RIG.hide_get()
    RIG.hide_set(False)
    prev = vl.objects.active
    vl.objects.active = RIG
    bpy.ops.object.mode_set(mode='EDIT')
    inv = RIG.matrix_world.inverted()
    eb = RIG.data.edit_bones
    for name in stale:
        eb.remove(eb[name])
    for name, parent, head, tail in CLOTH:
        b = eb.get(name) or eb.new(name)
        b.head, b.tail = inv @ head, inv @ tail
        b.roll = 0
        b.parent = eb[parent]
        b.use_connect = False
        b.use_deform = True
    bpy.ops.object.mode_set(mode='OBJECT')
    vl.objects.active = prev
    RIG.hide_set(hidden)
    for name, *_ in CLOTH:
        RIG.pose.bones[name].rotation_mode = 'QUATERNION'


# ---------------------------------------------------------------- mantle
def mantle(hood_ob):
    """Short torn mantle that comes out from under the hood's collar (one garment with
    the hood, after the Ember Keeper's cloak) and covers the ribs front and back.

    Every column starts tucked under the lowest point of the collar in its direction,
    runs taut over whatever stands out furthest below it (ribs, shoulders, upper arms)
    and hangs to a torn hem at the bottom of the ribcage, with pressed pleats."""
    from mathutils.bvhtree import BVHTree
    cols = 28
    axis = V((0.0, 0.005, 0.0))
    up = V((0, 0, 1))
    hood_pts = [hood_ob.matrix_world @ v.co for v in hood_ob.data.vertices]
    collar = [q for q in hood_pts if q.z < 1.62]
    body = BODY
    body_pts = [body.matrix_world @ v.co for v in body.data.vertices]
    body_t = BVHTree.FromPolygons(body_pts, [p.vertices[:] for p in body.data.polygons])
    hood_t = BVHTree.FromPolygons(hood_pts, [p.vertices[:] for p in hood_ob.data.polygons])

    def ring(theta, r, z):            # theta 0 = front (-Y), pi/2 = left (+X)
        return V((axis.x + sin(theta) * r, axis.y - cos(theta) * r, z))

    def support(theta, z):
        """Radius of the outermost body surface in this direction at this height."""
        far = ring(theta, 0.6, z)
        hit = body_t.ray_cast(far, (V((axis.x, axis.y, z)) - far).normalized(), 0.6)
        return 0.6 - hit[3] if hit[0] is not None else 0.0

    def ang(q):
        return atan2(q.x - axis.x, -(q.y - axis.y))

    def fold(x):                      # triangle wave: pressed pleats on faceted cloth
        x -= floor(x + 0.5)
        return 1 - 4 * abs(x)
    thetas = [2 * pi * (i + 0.5) / cols for i in range(cols)]
    edge_z, edge_r = [], []
    for th in thetas:
        sector = [q for q in collar if abs((ang(q) - th + pi) % (2 * pi) - pi) < radians(9)]
        low = min(sector, key=lambda q: q.z)
        edge_z.append(low.z)
        edge_r.append(max((q.xy - axis.xy).length for q in sector if q.z < low.z + 0.03))
    edge_z = [0.25 * edge_z[i - 1] + 0.5 * edge_z[i] + 0.25 * edge_z[(i + 1) % cols] for i in range(cols)]
    edge_r = [0.25 * edge_r[i - 1] + 0.5 * edge_r[i] + 0.25 * edge_r[(i + 1) % cols] for i in range(cols)]

    def under_collar(th, r, fallback, gap):
        hit = hood_t.ray_cast(ring(th, r, fallback - 0.20), up, 0.45)
        z = hit[0].z - gap if hit[0] is not None else fallback
        return ring(th, max(r, support(th, z) + 0.018), z)
    hang = (0.10, 0.22, 0.36, 0.52, 0.70, 0.86, 1.0)
    rows = [[] for _ in range(3 + len(hang))]
    for i, th in enumerate(thetas):
        tucked = [under_collar(th, edge_r[i] - 0.065, edge_z[i] + 0.055, 0.016),
                  under_collar(th, edge_r[i] - 0.038, edge_z[i] + 0.030, 0.013),
                  under_collar(th, edge_r[i] - 0.014, edge_z[i] + 0.008, 0.010)]
        zs = tucked[-1].z
        rs = (tucked[-1].xy - axis.xy).length
        # longer at the back: the forward-bent stance lifts the back hem off the lower ribs
        hem = 1.24 - 0.04 * max(0.0, cos(th)) - 0.12 * max(0.0, -cos(th))             + rnd.uniform(-0.03, 0.02) - (0.055 if i % 2 else 0.0)
        need = [support(th, zs + (hem - zs) * f) + 0.022 for f in hang]
        col, widest = list(tucked), rs
        for k, f in enumerate(hang):
            taut = max([need[k]] + [rs + (need[j] - rs) * f / hang[j] for j in range(k + 1, len(hang))])
            widest = max(taut, widest - 0.004, rs)
            pleat = (0.004 + 0.022 * f) * fold(9 * th / (2 * pi) + 0.1 * f)
            r = widest + 0.012 + 0.05 * f + pleat
            col.append(ring(th, max(r, need[k]), zs + (hem - zs) * f))
        for row, p in zip(rows, col):
            row.append(p)
    holes = {(5, 6), (6, 7), (19, 5), (20, 6), (20, 7), (12, 8), (26, 7)}
    verts = [p for row in rows for p in row]
    faces = [(j * cols + i, j * cols + (i + 1) % cols, (j + 1) * cols + (i + 1) % cols, (j + 1) * cols + i)
             for j in range(len(rows) - 1) for i in range(cols) if (i, j) not in holes]
    ob = make('TW_Mantle', verts, faces, ['hood'])
    sol = ob.modifiers.new('Cloth thickness', 'SOLIDIFY')
    sol.thickness = 0.008
    sol.offset = -1
    ob.modifiers.move(1, 0)

    def fn(p):
        th = ang(p)
        f = smoothstep(1.52, 1.25, p.z)
        # only the cloth right over each shoulder joint rides the arm; chest and back stay on the trunk
        right = 0.5 * exp(-(((th + pi / 2 + pi) % (2 * pi) - pi) / radians(32)) ** 2) * f
        left = 0.5 * exp(-(((th - pi / 2 + pi) % (2 * pi) - pi) / radians(32)) ** 2) * f
        neck = 0.35 * smoothstep(1.53, 1.58, p.z)
        trunk = 1 - right - left
        return {'Chest': trunk * (1 - neck), 'Neck': trunk * neck, 'UpperArm_R': right, 'UpperArm_L': left}
    weights(ob, fn)
    return ob


# ---------------------------------------------------------------- belt and skirt
def ellipse(cx, cy, rx, ry, a):
    return V((cx + sin(a) * rx, cy - cos(a) * ry, 0))


def belt():
    z = rest_head('Hips').z - 0.025
    n = 16
    rx, ry, cy = 0.165, 0.12, 0.012
    verts, faces = [], []
    for i in range(n):
        a = 2 * pi * i / n
        tilt = 0.02 * sin(a + 0.6)   # rides lower on the right hip
        for dz, grow in ((-0.022, 1.0), (0.022, 0.98)):
            verts.append(ellipse(0, cy, rx * grow, ry * grow, a) + V((0, 0, z + dz + tilt)))
    for i in range(n):
        j = (i + 1) % n
        faces.append((2 * i, 2 * j, 2 * j + 1, 2 * i + 1))
    b = make('TW_Belt', verts, faces, ['leather'])
    sol = b.modifiers.new('Thickness', 'SOLIDIFY')
    sol.thickness = 0.008
    b.modifiers.move(1, 0)
    weights(b, lambda p: {'Hips': 1.0})
    # buckle (front, slightly left) and hanging medallion (front right)
    parts = []
    for name, centre, size, drop in (('TW_Buckle', ellipse(0, cy, rx + 0.006, ry + 0.006, radians(12)) + V((0, 0, z + 0.004)), 0.032, 0.0),
                                     ('TW_Medallion', ellipse(0, cy, rx + 0.01, ry + 0.012, radians(-28)) + V((0, 0, z - 0.075)), 0.026, 0.05)):
        vs, fs = [], []
        k = 6
        for i in range(k):
            a = 2 * pi * i / k
            vs.append(centre + V((cos(a) * size * 0.5, -0.006, sin(a) * size * 0.5)))
            vs.append(centre + V((cos(a) * size * 0.5, 0.004, sin(a) * size * 0.5)))
        for i in range(k):
            j = (i + 1) % k
            fs.append((2 * i, 2 * j, 2 * j + 1, 2 * i + 1))
        fs.append(tuple(2 * i for i in range(k))[::-1])
        fs.append(tuple(2 * i + 1 for i in range(k)))
        if drop:   # the cord from the belt
            top = centre + V((0, -0.002, drop + 0.012))
            base = len(vs)
            vs += [top + V((-0.003, 0, 0)), top + V((0.003, 0, 0)), centre + V((0.003, 0, size * 0.5)), centre + V((-0.003, 0, size * 0.5))]
            fs.append((base, base + 1, base + 2, base + 3))
        o = make(name, vs, fs, ['brass'])
        weights(o, lambda p: {'Hips': 1.0})
        parts.append(o)
    return [b] + parts


def pants():
    """Baggy sail-cloth trousers in wide vertical stripes: seat under the belt, gusset,
    full legs gathered into a cuff above the ankle. Stripes are alternating face columns."""
    n = 16                                          # seat columns, 22.5 degrees, 0 = front
    zw, zs, zc = 1.100, 1.030, 0.955

    def ell(z, rx, ry, cy, a):
        return V((sin(a) * rx, cy - cos(a) * ry, z))
    seat_rows = [(zw, 0.158, 0.116, 0.012), (zs, 0.175, 0.136, 0.016), (zc, 0.176, 0.138, 0.018)]
    verts, faces, slots, rings = [], [], [], []
    for z, rx, ry, cy in seat_rows:
        ring = []
        for c in range(n):
            ring.append(len(verts))
            verts.append(ell(z, rx, ry, cy, 2 * pi * c / n))
        rings.append(ring)
    for r in range(len(rings) - 1):
        for c in range(n):
            d = (c + 1) % n
            faces.append((rings[r][c], rings[r][d], rings[r + 1][d], rings[r + 1][c]))
            slots.append(c % 2)
    crotch = rings[-1]
    front_c, back_c = crotch[0], crotch[n // 2]
    yf, yb = verts[front_c].y, verts[back_c].y
    inner = {}
    for side, sx in (('L', 1), ('R', -1)):
        inner[side] = []
        for y, dz in ((yb * 0.55, -0.035), ((yb + yf) * 0.1, -0.06), (yf * 0.55, -0.035)):
            inner[side].append(len(verts))
            verts.append(V((0.022 * sx, y, zc + dz)))
    L, R = inner['L'], inner['R']
    for f in ((back_c, L[0], R[0]), (L[0], L[1], R[1], R[0]), (L[1], L[2], R[2], R[1]), (L[2], front_c, R[2])):
        faces.append(f)
        slots.append(0)                                   # plain plum gusset
    leg_rows = [  # (z, radius, forward bulge)
        (0.880, 0.106, 0.008), (0.770, 0.112, 0.014), (0.640, 0.114, 0.018), (0.500, 0.114, 0.016),
        (0.360, 0.108, 0.012), (0.255, 0.090, 0.006), (0.185, 0.054, 0.0), (0.135, 0.050, 0.0)]
    hip = {s: rest_head(f'UpperLeg_{s}') for s in 'LR'}
    knee = {s: rest_head(f'LowerLeg_{s}') for s in 'LR'}
    ankle = {s: rest_head(f'Foot_{s}') for s in 'LR'}

    def axis(s, z):
        if z >= knee[s].z:
            return hip[s].lerp(knee[s], (hip[s].z - z) / (hip[s].z - knee[s].z))
        return knee[s].lerp(ankle[s], (knee[s].z - z) / (knee[s].z - ankle[s].z))
    for side in 'LR':
        if side == 'L':
            ring0 = [crotch[c] for c in range(0, n // 2 + 1)] + [L[0], L[1], L[2]]
        else:
            ring0 = [crotch[c % n] for c in range(n // 2, n + 1)] + [R[2], R[1], R[0]]
        centre0 = axis(side, zc)
        angles = []
        for i in ring0:
            d = verts[i] - centre0
            angles.append(atan2(d.x, -d.y))
        prev = ring0
        for z, rad, bulge in leg_rows:
            c = axis(side, z)
            cur = []
            for a in angles:
                cur.append(len(verts))
                verts.append(c + V((sin(a) * rad, -cos(a) * rad * 0.95 - bulge, 0)))
            m = len(cur)
            for j in range(m):
                k = (j + 1) % m
                faces.append((prev[j], prev[k], cur[k], cur[j]))
                slots.append(j % 2 if j < n // 2 else 0)  # striped outside, plain plum inseam panel
            prev = cur
    ob = make('TW_Pants', verts, faces, ['stripe_a', 'stripe_b'], slots)
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)     # both legs face outward
    bm.to_mesh(ob.data)
    bm.free()

    def fn(p):
        s = 'L' if p.x > 0 else 'R'
        if abs(p.x) < 0.03 and zc - 0.08 < p.z < zc + 0.01:          # gusset: each side leans on its own thigh
            if abs(p.x) < 0.01:
                return {'Hips': 0.5, 'UpperLeg_L': 0.25, 'UpperLeg_R': 0.25}
            own, other = ('UpperLeg_L', 'UpperLeg_R') if p.x > 0 else ('UpperLeg_R', 'UpperLeg_L')
            return {'Hips': 0.3, own: 0.6, other: 0.1}
        # the seat hands over from the pelvis to the thigh between the belt and mid thigh;
        # the centre seams are shared by both legs so the crotch stretches evenly
        w_leg = smoothstep(zw - 0.02, 0.80, p.z)
        k = knee[s].z
        low = smoothstep(k + 0.07, k - 0.07, p.z)
        share = smoothstep(-0.06, 0.06, p.x) if p.z > zc - 0.01 else (1.0 if s == 'L' else 0.0)
        thigh = w_leg * (1 - low)
        return {'Hips': 1 - w_leg, 'UpperLeg_L': thigh * share, 'UpperLeg_R': thigh * (1 - share),
                f'LowerLeg_{s}': w_leg * low}
    weights(ob, fn)
    return ob


def forearm_wrap(side='R'):
    a, b = rest_head(f'LowerArm_{side}'), rest_tail(f'LowerArm_{side}')
    axis = (b - a).normalized()
    ref = V((0, 1, 0))
    u = axis.cross(ref).normalized()
    w = axis.cross(u).normalized()
    verts, faces = [], []
    n, rings = 7, 4
    for r in range(rings):
        t = 0.45 + 0.5 * r / (rings - 1)
        c = a.lerp(b, t)
        rad = 0.034 - 0.006 * t
        for i in range(n):
            ang = 2 * pi * i / n + r * 0.35
            verts.append(c + (u * cos(ang) + w * sin(ang)) * rad)
    for r in range(rings - 1):
        for i in range(n):
            j = (i + 1) % n
            faces.append((r * n + i, r * n + j, (r + 1) * n + j, (r + 1) * n + i))
    ob = make(f'TW_Wrap_{side}', verts, faces, ['leather'])
    weights(ob, lambda p: {f'LowerArm_{side}': 1.0})
    return ob


# ---------------------------------------------------------------- weapons (built along +Z, grip centre at origin)
def ring(c, rx, ry, n, rot=0.0):
    return [c + V((cos(2 * pi * i / n + rot) * rx, sin(2 * pi * i / n + rot) * ry, 0)) for i in range(n)]


def loft(rings, cap0=True, cap1=True):
    verts, faces = [], []
    n = len(rings[0])
    for r in rings:
        verts += r
    for k in range(len(rings) - 1):
        for i in range(n):
            j = (i + 1) % n
            faces.append((k * n + i, k * n + j, (k + 1) * n + j, (k + 1) * n + i))
    if cap0:
        faces.append(tuple(range(n))[::-1])
    if cap1:
        last = (len(rings) - 1) * n
        faces.append(tuple(range(last, last + n)))
    return verts, faces


def hilt(verts, faces, slots):
    def add(vs, fs, slot):
        base = len(verts)
        verts.extend(vs)
        faces.extend(tuple(i + base for i in f) for f in fs)
        slots.extend([slot] * len(fs))
    # grip, pommel, ring guard
    add(*loft([ring(V((0, 0, z)), r, r, 6) for z, r in ((-0.055, 0.013), (-0.02, 0.015), (0.02, 0.015), (0.05, 0.013))]), 2)
    add(*loft([ring(V((0, 0, z)), r, r, 6) for z, r in ((-0.075, 0.01), (-0.07, 0.02), (-0.058, 0.018))]), 1)
    add(*loft([ring(V((0, 0, z)), r, r, 8) for z, r in ((0.05, 0.02), (0.058, 0.024), (0.066, 0.017))]), 1)
    return add


def leaf_dagger():
    verts, faces, slots = [], [], []
    add = hilt(verts, faces, slots)
    # leaf blade: diamond section, widest at 40 %
    prof = [(0.066, 0.016), (0.10, 0.022), (0.16, 0.026), (0.22, 0.020), (0.27, 0.010)]
    rings = [[V((-w, 0, z)), V((0, -0.005, z)), V((w, 0, z)), V((0, 0.005, z))] for z, w in prof]
    vs, fs = loft(rings, cap1=False)
    tip = len(vs)
    vs.append(V((0, 0, 0.31)))
    k = (len(rings) - 1) * 4
    fs += [(k + i, k + (i + 1) % 4, tip) for i in range(4)]
    add(vs, fs, 0)
    return verts, faces, slots


def hook_dagger():
    verts, faces, slots = [], [], []
    add = hilt(verts, faces, slots)
    # centreline: straight, then a hook curling forward (+Y = edge side) and back down
    pts, tangents = [], []
    for i in range(11):
        t = i / 10
        if t < 0.45:
            p = V((0, 0, 0.066 + 0.30 * t))
            tg = V((0, 0, 1))
        else:
            a = (t - 0.45) / 0.55 * radians(200)
            r = 0.055
            c = V((0, r, 0.066 + 0.30 * 0.45))
            p = c + V((0, -r * cos(a), r * sin(a)))
            tg = V((0, sin(a), cos(a)))
        pts.append(p)
        tangents.append(tg)
    rings = []
    for i, (p, tg) in enumerate(zip(pts, tangents)):
        w = 0.017 * (1 - 0.75 * i / 10) + 0.003
        side = V((1, 0, 0))
        nrm = tg.cross(side).normalized()   # edge direction in the hook plane
        rings.append([p - side * 0.004, p + nrm * w, p + side * 0.004, p - nrm * w * 0.5])
    vs, fs = loft(rings)
    add(vs, fs, 0)
    return verts, faces, slots


def place_weapon(name, data, side, blade_sign=1):
    """Put a weapon in the fist of the CURRENT pose, store it in rest space, skin to Hand."""
    verts, faces, slots = data
    pb = RIG.pose.bones
    mw = RIG.matrix_world
    k1 = [mw @ pb[f'{f}1_{side}'].head for f in ('Index', 'Middle', 'Ring', 'Little')]
    k2 = [mw @ pb[f'{f}2_{side}'].head for f in ('Index', 'Middle', 'Ring', 'Little')]
    wrist = mw @ pb[f'Hand_{side}'].head
    centre = sum(k1 + k2, V()) / 8
    centre = centre.lerp(wrist, 0.05)
    axis = (k1[0] + k2[0] - k1[3] - k2[3]).normalized() * blade_sign   # little -> index side
    out = (centre - wrist)
    out = (out - axis * out.dot(axis)).normalized()    # from palm towards knuckles
    x = axis.cross(out).normalized()
    posed = Matrix.Translation(centre) @ Matrix((x, out, axis)).transposed().to_4x4()
    # rest-space copy: weapon follows Hand rigidly
    hand_pose = mw @ pb[f'Hand_{side}'].matrix
    hand_rest = mw @ RIG.data.bones[f'Hand_{side}'].matrix_local
    m = hand_rest @ hand_pose.inverted() @ posed
    ob = make(name, [m @ v for v in verts], faces, ['steel', 'brass', 'grip'], slots)
    weights(ob, lambda p: {f'Hand_{side}': 1.0})
    # grip frame in the Hand bone's rest space, used by the motion solver
    to_hand = hand_rest.to_3x3().inverted() @ m.to_3x3()
    ob['blade_local'] = list((to_hand @ V((0, 0, 1))).normalized())
    ob['out_local'] = list((to_hand @ V((0, 1, 0))).normalized())
    # blade vertices outside the fist, for the surface intersection check
    grip = mw @ RIG.data.bones[f'Middle1_{side}'].head_local
    steel = {i for p in ob.data.polygons if p.material_index == 0 for i in p.vertices}
    ob['blade_check_ids'] = sorted(i for i in steel if (ob.matrix_world @ ob.data.vertices[i].co - grip).length > 0.09)
    return ob


def build(fist_pose):
    """fist_pose(): sets the hands into a grip on the current rig pose (fingers only)."""
    clear()
    materials()
    CLOTH.clear()
    hood_ob = hood()
    out = [hood_ob, mantle(hood_ob), forearm_wrap('R')] + belt() + [pants()]
    cloth_bones()
    fist_pose()
    bpy.context.view_layer.update()
    out.append(place_weapon('TW_HookDagger', hook_dagger(), 'R'))
    out.append(place_weapon('TW_LeafDagger', leaf_dagger(), 'L'))
    return out


# mage hood (replaces an authored hood) and the body reduction
exec(open(r"C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff/Tools/Art/TempleWidowMCP/body_hood.py",
          encoding='utf-8').read(), globals())
