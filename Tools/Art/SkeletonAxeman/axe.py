"""Great axe of the skeleton axeman: one faceted low-poly prop with the roster's procedural materials.

Original design. The reference mob's axe was measured only for proportions (haft about 130 cm, head 30 cm
tall and 20 cm deep, right hand a quarter up the haft, left hand sliding over the upper half; see
Tasks/SKELETON_AXEMAN_20261207.md). Ours is larger: a bearded crescent blade with a back spike and a top
spike, iron langets, a long leather wrap for the rear hand and bare ash where the front hand slides.

Frame: the haft runs along +Z from the butt (z = 0); the cutting edge faces +X; the blade is thin along Y.
The grip origin used by the rig (GRIP) is the centre of the rear (right) hand's wrap.

Run from the primary checkout (Bash):
  "/c/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup --python-exit-code 9 \
      --python Tools/Art/SkeletonAxeman/axe.py
Writes SourceArt/Original/SkeletonAxeman/GreatAxe.blend and Docs/Art/References/SkeletonAxeman/GreatAxe-Sheet.png.
"""
import json
import sys
from math import cos, pi, sin, tau
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / 'SourceArt/Original/SkeletonAxeman'
REVIEW = ROOT / 'Docs/Art/References/SkeletonAxeman'
V = Vector
RNG = np.random.default_rng(207)
RENDER = '--no-render' not in sys.argv

# ------------------------------------------------------------------ dimensions (metres)
HAFT = 1.315            # butt to the top of the wood, inside the collar
EYE = (1.175, 1.305)    # collar (eye) span along the haft
GRIP = 0.335            # rear hand: centre of the leather wrap
WRAP = (0.175, 0.495)   # rear-hand wrap
SLIDE = (0.56, 0.98)    # bare ash where the front hand slides
LANGETS = (1.005, EYE[0] + 0.01)
EDGE_TOP = V((0.238, 1.402))     # horn tip (x, z)
EDGE_MID = V((0.336, 1.185))     # quadratic control of the cutting arc
EDGE_LOW = V((0.206, 0.968))     # beard tip
BLADE_IN = 0.024                 # inner end of the blade, inside the collar
SIDES = 8


def log(*a):
    print('AXE', *a, flush=True)


def haft_radius(z):
    """Half widths (along X, along Y) of the oval haft: swelling under the head, slimmer at the grip."""
    t = z / HAFT
    rx = .0178 + .0035 * t ** 2 + .0012 * np.exp(-((z - .06) / .05) ** 2)
    ry = .0157 + .0022 * t ** 2 + .0010 * np.exp(-((z - .06) / .05) ** 2)
    return rx, ry


# ------------------------------------------------------------------ procedural textures (roster style)
SIZE = 256
U, VV = (np.indices((SIZE, SIZE))[::-1] + .5) / SIZE   # U along x (columns), VV along y (rows)


def fbm(seed, scale=4, octaves=4):
    rng = np.random.default_rng(seed)
    out = np.zeros((SIZE, SIZE))
    amplitude, total = 1., 0.
    for octave in range(octaves):
        n = scale * 2 ** octave
        cells = rng.random((n + 1, n + 1))
        x = np.linspace(0, n, SIZE, endpoint=False)
        i = x.astype(int)
        f = x - i
        f = f * f * (3 - 2 * f)
        top = cells[i][:, i] * (1 - f)[None, :] + cells[i][:, i + 1] * f[None, :]
        low = cells[i + 1][:, i] * (1 - f)[None, :] + cells[i + 1][:, i + 1] * f[None, :]
        out += amplitude * (top * (1 - f)[:, None] + low * f[:, None])
        total += amplitude
        amplitude *= .5
    return out / total


def forged(base, seed, rust=.0):
    tone = .74 + .52 * (fbm(seed, 8) - .5)
    pits = np.clip((fbm(seed + 1, 24, 2) - .68) * 5, 0, 1)
    rgb = np.array(base)[None, None, :] * (tone * (1 - .5 * pits))[:, :, None]
    if rust:
        patch = np.clip((fbm(seed + 4, 4, 3) - (1 - rust)) * 4, 0, 1)[:, :, None]
        rgb = rgb * (1 - patch) + np.array((.155, .068, .030)) * (.8 + .4 * fbm(seed + 5, 16, 2))[:, :, None] * patch
    return rgb


def blade_iron(seed):
    """Blade cheeks in (u along the edge, v from the eye to the bevel). An etched line runs parallel to the
    bevel, the iron brightens towards the edge where it was ground, rust gathers near the eye."""
    rgb = forged((.112, .107, .104), seed, rust=.30)
    ground = np.clip((VV - .55) / .45, 0, 1) ** 1.6 * (.75 + .5 * fbm(seed + 7, 10, 2))
    rgb = rgb * (1 - ground[:, :, None] * .55) + np.array((.30, .30, .30)) * (ground[:, :, None] * .55)
    etch = (np.abs(VV - .86 - .008 * np.sin(U * tau * 2)) < .006) & (U > .06) & (U < .94)
    mark = etch[:, :, None]
    rgb = rgb * (1 - mark) + np.array((.035, .031, .030)) * mark
    return rgb


def honed(seed):
    tone = .85 + .3 * (fbm(seed, 12, 3) - .5)
    scratch = .5 + .5 * np.sin((U * 3 + VV * 40 + 2 * fbm(seed + 1, 4, 2)) * tau)
    rgb = np.array((.43, .44, .45))[None, None, :] * (tone * (.92 + .10 * scratch))[:, :, None]
    chips = np.clip((fbm(seed + 2, 20, 2) - .70) * 6, 0, 1)[:, :, None]
    return rgb * (1 - chips) + np.array((.10, .095, .09)) * chips


def ash(seed):
    """Aged ash: grain along the haft (texture v), darker and greasy where hands slide."""
    wave = 3 * fbm(seed, 3, 2)
    grain = .5 + .5 * np.sin((U * 26 + wave) * tau)
    tone = (.70 + .35 * grain) * (.82 + .36 * fbm(seed + 1, 6, 3))
    rgb = np.array((.200, .108, .050))[None, None, :] * tone[:, :, None]
    lo, hi = SLIDE[0] / HAFT, SLIDE[1] / HAFT
    grime = np.clip(np.minimum((VV - lo + .03) / .06, (hi + .03 - VV) / .06), 0, 1) * (.55 + .5 * fbm(seed + 2, 5, 3))
    rgb = rgb * (1 - .45 * grime[:, :, None])
    cracks = np.clip((fbm(seed + 3, 18, 2) - .70) * 5, 0, 1)[:, :, None]
    return rgb * (1 - .6 * cracks)


def wrap_leather(seed):
    bands = .5 + .5 * np.sin((VV * 15 + U) * tau)
    edge = np.clip(1 - np.abs(bands - .5) * 5, 0, 1)
    tone = (.72 + .4 * bands) * (.82 + .36 * fbm(seed, 6, 3))
    rgb = np.array((.115, .062, .036))[None, None, :] * tone[:, :, None]
    return rgb * (1 - .5 * edge[:, :, None])


def rawhide(seed):
    turns = .5 + .5 * np.sin((VV * 6 + U * .5) * tau)
    tone = (.78 + .3 * turns) * (.85 + .3 * fbm(seed, 8, 2))
    return np.array((.235, .165, .098))[None, None, :] * tone[:, :, None]


def image(name, rgb):
    picture = bpy.data.images.new(name, width=SIZE, height=SIZE, alpha=False)
    picture.pixels.foreach_set(np.dstack((np.clip(rgb, 0, 1), np.ones((SIZE, SIZE)))).astype(np.float32).ravel())
    picture.pack()
    return picture


def material(name, colour, rough, metal=0., rgb=None):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*colour, 1)
    m.use_nodes = True
    shader = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = (*colour, 1)
    shader.inputs['Roughness'].default_value = rough
    shader.inputs['Metallic'].default_value = metal
    if metal == 0 and 'Specular IOR Level' in shader.inputs:
        shader.inputs['Specular IOR Level'].default_value = .22   # dry wood and leather: little sheen
    if rgb is not None:
        node = m.node_tree.nodes.new('ShaderNodeTexImage')
        node.image = image(name + ' | colour', rgb)
        node.interpolation = 'Linear'
        m.node_tree.links.new(node.outputs['Color'], shader.inputs['Base Color'])
    return m


# ------------------------------------------------------------------ geometry
class Geo:
    def __init__(self):
        self.points, self.faces, self.slots, self.uvs = [], [], [], []

    def add(self, pts):
        i = len(self.points)
        self.points.extend(V(p) for p in pts)
        return i

    def face(self, idx, slot, uv):
        assert len(idx) == len(uv)
        self.faces.append(tuple(idx))
        self.slots.append(slot)
        self.uvs.append([tuple(c) for c in uv])


G = Geo()
SLOT = {'iron': 0, 'blade': 1, 'edge': 2, 'ash': 3, 'wrap': 4, 'rawhide': 5}


def ring(z, rx, ry, phase=0., cx=0., sides=SIDES, helix=0.):
    """Points of an octagonal section; helix lifts each corner by helix * angle / tau (spiral wrap)."""
    out = []
    for k in range(sides):
        a = tau * (k + .5) / sides + phase
        out.append((cx + rx * cos(a), ry * sin(a), z + helix * (k / sides)))
    return out


def tube(sections, slot, v_of, cap_low=False, cap_high=False, sides=SIDES):
    """Loft closed rings (each a list of `sides` points); uv u = angle, v = v_of(section index)."""
    starts = [G.add(s) for s in sections]
    for r in range(len(sections) - 1):
        a, b = starts[r], starts[r + 1]
        for k in range(sides):
            k2 = (k + 1) % sides
            u0, u1 = k / sides, (k + 1) / sides
            G.face((a + k, a + k2, b + k2, b + k), slot,
                   ((u0, v_of(r)), (u1, v_of(r)), (u1, v_of(r + 1)), (u0, v_of(r + 1))))
    for cap, s, flip in ((cap_low, starts[0], True), (cap_high, starts[-1], False)):
        if cap:
            idx = [s + k for k in range(sides)]
            pts = [G.points[i] for i in idx]
            uv = [(.5 + .5 * cos(tau * k / sides), .5 + .5 * sin(tau * k / sides)) for k in range(sides)]
            if flip:
                idx, uv = idx[::-1], uv[::-1]
            G.face(idx, slot, uv)
    return starts


def spike(base_pts, tip, slot, uv_scale=1.):
    """Pyramid from a closed base loop to a tip point."""
    i = G.add(base_pts)
    t = G.add([tip])
    n = len(base_pts)
    for k in range(n):
        k2 = (k + 1) % n
        G.face((i + k, i + k2, t), slot, ((k / n, 0), ((k + 1) / n, 0), ((k + .5) / n, uv_scale)))
    return i


# Haft: oval octagon, wood from just above the ferrule to the top of the eye.
haft_z = [.045, .10, WRAP[0] - .01, .30, WRAP[1] + .01, SLIDE[0], .70, .84, SLIDE[1], LANGETS[0], EYE[0], HAFT]
tube([ring(z, *haft_radius(z)) for z in haft_z], SLOT['ash'], lambda r: haft_z[r] / HAFT, cap_high=True)

# Ferrule and butt knob.
fer_z = [0., .012, .050, .060]
fer = [ring(z, rx * (1.18 if .005 < z < .055 else 1.10), ry * (1.18 if .005 < z < .055 else 1.10))
       for z in fer_z for rx, ry in [haft_radius(z)]]
starts = tube(fer, SLOT['iron'], lambda r: fer_z[r] / .06)
knob = [(p[0] * .55, p[1] * .55, -.012) for p in ring(0, *haft_radius(0))]
kstart = G.add(knob)
for k in range(SIDES):
    k2 = (k + 1) % SIDES
    G.face((starts[0] + k2, starts[0] + k, kstart + k, kstart + k2), SLOT['iron'],
           ((k / SIDES + 1 / SIDES, 1), (k / SIDES, 1), (k / SIDES, .5), (k / SIDES + 1 / SIDES, .5)))
spike(list(reversed(knob)), (0, 0, -.032), SLOT['iron'])

# Rear-hand leather wrap: a lapped spiral, each turn a ridge slightly proud of the wood.
turns = 13
pitch = (WRAP[1] - WRAP[0]) / turns
wrap_rings = []
for j in range(turns * 2 + 1):
    z = WRAP[0] + j * pitch / 2
    rx, ry = haft_radius(z)
    lift = .0042 if j % 2 else .0026
    wrap_rings.append(ring(z, rx + lift, ry + lift, helix=pitch * .9))
tube(wrap_rings, SLOT['wrap'], lambda r: r / (len(wrap_rings) - 1), cap_low=True, cap_high=True)


def lashing(z0, count, slot='rawhide'):
    """A few turns of rawhide cord around the haft (each turn its own low octagon band)."""
    for j in range(count):
        z = z0 + j * .0085
        rx, ry = haft_radius(z)
        tube([ring(z, rx + .0028, ry + .0028), ring(z + .0045, rx + .0040, ry + .0040),
              ring(z + .009, rx + .0028, ry + .0028)], SLOT[slot], lambda r: r / 2,
             cap_low=True, cap_high=True)


lashing(WRAP[0] - .028, 3)
lashing(WRAP[1] + .004, 3)
lashing(SLIDE[1] + .004, 2)

# Langets: two iron straps down the haft from the eye, pointed at their lower end, three rivets each.
for side in (1, -1):
    z0, z1 = LANGETS
    w, th = .0085, .0032
    stations = [z0 - .022, z0, z0 + .06, z0 + .12, z1]
    pts_out, pts_in = [], []
    for j, z in enumerate(stations):
        rx, ry = haft_radius(z)
        half = 0. if j == 0 else w
        y_in = side * (ry - .0006)
        pts_in.append([(-half, y_in, z), (half, y_in, z)])
        pts_out.append([(-half, side * (ry + th), z), (half, side * (ry + th), z)])
    base = G.add([p for pair in pts_out for p in pair] + [p for pair in pts_in for p in pair])
    n = len(stations)
    out_ix = lambda j, s: base + 2 * j + s
    in_ix = lambda j, s: base + 2 * n + 2 * j + s
    for j in range(n - 1):
        v0, v1 = (stations[j] - z0) / (z1 - z0 + .03), (stations[j + 1] - z0) / (z1 - z0 + .03)
        quad = (out_ix(j, 0), out_ix(j, 1), out_ix(j + 1, 1), out_ix(j + 1, 0))
        G.face(quad if side < 0 else quad[::-1], SLOT['iron'], ((0, v0), (1, v0), (1, v1), (0, v1))[::(-1 if side > 0 else 1)])
        for s, sign in ((0, -1), (1, 1)):
            q = (out_ix(j, s), out_ix(j + 1, s), in_ix(j + 1, s), in_ix(j, s))
            G.face(q if (sign * side) > 0 else q[::-1], SLOT['iron'], ((0, v0), (0, v1), (.1, v1), (.1, v0)))
    for j, z in enumerate((z0 + .035, z0 + .085, z0 + .135)):
        rx, ry = haft_radius(z)
        y = side * (ry + th)
        r = .0042
        base_pts = [(r * cos(a), y, z + r * sin(a)) for a in (0, pi / 2, pi, 3 * pi / 2)]
        spike(base_pts if side < 0 else base_pts[::-1], (0, y + side * .0028, z), SLOT['iron'])

# Eye (collar) round the haft, with rolled lips.
eye_z = [EYE[0] - .006, EYE[0], EYE[0] + .012, EYE[1] - .012, EYE[1], EYE[1] + .006]
eye_r = [(.0205, .0175), (.0300, .0255), (.0285, .0242), (.0285, .0242), (.0300, .0255), (.0200, .0170)]
tube([ring(z, rx, ry) for z, (rx, ry) in zip(eye_z, eye_r)], SLOT['iron'],
     lambda r: (eye_z[r] - eye_z[0]) / (eye_z[-1] - eye_z[0]), cap_low=True, cap_high=True)

# Top spike on a short socket.
top0 = EYE[1] + .006
sock = [ring(top0, .0150, .0128), ring(top0 + .022, .0125, .0108)]
s0 = tube(sock, SLOT['iron'], lambda r: r)
spike([(p[0], p[1], p[2]) for p in sock[1]], (0, 0, top0 + .118), SLOT['iron'])

# Back spike: four-sided, drooping slightly, from the back of the eye.
bz = (EYE[0] + EYE[1]) / 2 + .004
root_pts = [(-.026, -.0095, bz - .021), (-.026, .0095, bz - .021), (-.026, .0095, bz + .021), (-.026, -.0095, bz + .021)]
mid_pts = [(-.075, -.0065, bz - .022), (-.075, .0065, bz - .022), (-.075, .0065, bz + .008), (-.075, -.0065, bz + .008)]
a = G.add(root_pts)
b = G.add(mid_pts)
for k in range(4):
    k2 = (k + 1) % 4
    G.face((a + k2, a + k, b + k, b + k2), SLOT['iron'], ((0, 0), (1, 0), (1, 1), (0, 1)))
G.face((a + 3, a + 2, a + 1, a), SLOT['iron'], ((0, 0), (1, 0), (1, 1), (0, 1)))
spike([G.points[b + k] for k in range(4)], (-.162, 0, bz - .046), SLOT['iron'])

# Blade: rays from the eye to the cutting arc; side grids in (u, v); the edge is a single sharp line.
NU = 14
VS = [0., .16, .40, .62, .80, .91, 1.]
HALF = [.0105, .0090, .0068, .0049, .0036, .0024, .0004]
nicks = {4: .011, 9: .007, 12: .005}


def edge_point(u):
    p = (1 - u) ** 2 * EDGE_TOP + 2 * u * (1 - u) * EDGE_MID + u ** 2 * EDGE_LOW
    return p


def blade_point(u, v):
    inner = V((BLADE_IN, EYE[1] - .012 + (EYE[0] + .010 - (EYE[1] - .012)) * u))
    outer = edge_point(u)
    p = inner.lerp(outer, v)
    bend = -.040 * (1 - u) ** 3 + .060 * u ** 3
    p.y += bend * sin(pi * min(v, 1.)) * (1 - .15 * v)
    if v > .75:
        k = int(round(u * NU))
        if abs(u * NU - k) < 1e-6 and k in nicks:
            d = (outer - inner).normalized()
            p -= d * nicks[k] * ((v - .75) / .25) ** 1.5
    return p


uv_rows = []
idx = {}
for s, sign in ((0, 1), (1, -1)):
    for i in range(NU + 1):
        u = i / NU
        for j, v in enumerate(VS):
            p = blade_point(u, v)
            if j == len(VS) - 1 and s == 1:
                idx[(s, i, j)] = idx[(0, i, j)]
                continue
            y = sign * HALF[j] * (1 - .25 * abs(2 * u - 1) ** 2)
            idx[(s, i, j)] = G.add([(p.x, y, p.y)])
for s in (0, 1):
    for i in range(NU):
        for j in range(len(VS) - 1):
            q = (idx[(s, i, j)], idx[(s, i + 1, j)], idx[(s, i + 1, j + 1)], idx[(s, i, j + 1)])
            slot = SLOT['edge'] if VS[j] >= .91 else SLOT['blade']
            vv0 = VS[j] / .91 if slot == SLOT['blade'] else (VS[j] - .91) / .09
            vv1 = min(1, VS[j + 1] / .91) if slot == SLOT['blade'] else (VS[j + 1] - .91) / .09
            uv = ((i / NU, vv0), ((i + 1) / NU, vv0), ((i + 1) / NU, vv1), (i / NU, vv1))
            if s == 1:
                q, uv = q[::-1], uv[::-1]
            G.face(q, slot, uv)
# top, bottom and inner closing strips (the sharp edge needs none)
for i, flip in ((0, False), (NU, True)):
    for j in range(len(VS) - 1):
        q = (idx[(0, i, j)], idx[(0, i, j + 1)], idx[(1, i, j + 1)], idx[(1, i, j)])
        if j + 1 == len(VS) - 1:
            q = (idx[(0, i, j)], idx[(0, i, j + 1)], idx[(1, i, j)])
        if flip:
            q = q[::-1]
        G.face(q, SLOT['blade'], [(.5 + .02 * k, VS[j] / .91 * .5) for k in range(len(q))])
for i in range(NU):
    q = (idx[(0, i + 1, 0)], idx[(0, i, 0)], idx[(1, i, 0)], idx[(1, i + 1, 0)])
    G.face(q, SLOT['blade'], ((0, 0), (1, 0), (1, .05), (0, .05)))

# ------------------------------------------------------------------ mesh object
M = [
    material('Axe | blackened forged iron', (.105, .100, .098), .56, .88, forged((.105, .100, .098), 31, rust=.22)),
    material('Axe | etched blade iron', (.112, .107, .104), .50, .90, blade_iron(32)),
    material('Axe | honed edge', (.43, .44, .45), .30, .95, honed(33)),
    material('Axe | aged ash haft', (.200, .108, .050), .74, 0., ash(34)),
    material('Axe | dark leather wrap', (.115, .062, .036), .80, 0., wrap_leather(35)),
    material('Axe | rawhide lashing', (.235, .165, .098), .72, 0., rawhide(36)),
]

for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)
mesh = bpy.data.meshes.new('Great Axe')
mesh.from_pydata([tuple(p) for p in G.points], [], G.faces)
for m in M:
    mesh.materials.append(m)
mesh.polygons.foreach_set('material_index', G.slots)
uv = mesh.uv_layers.new(name='UVMap')
loop = 0
for poly, coords in zip(mesh.polygons, G.uvs):
    for k in range(poly.loop_total):
        uv.data[poly.loop_start + k].uv = coords[k]
mesh.polygons.foreach_set('use_smooth', [False] * len(mesh.polygons))
mesh.update(calc_edges=True)
problems = mesh.validate(verbose=False)
bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.to_mesh(mesh)
bm.free()
mesh.update()
axe = bpy.data.objects.new('Great Axe', mesh)
bpy.context.scene.collection.objects.link(axe)
# Grip empty: where the rig's axe bone will hold it (rear hand).
grip = bpy.data.objects.new('Grip_R', None)
grip.empty_display_type = 'ARROWS'
grip.empty_display_size = .08
grip.location = (0, 0, GRIP)
grip.parent = axe
bpy.context.scene.collection.objects.link(grip)

mesh.calc_loop_triangles()
tris = len(mesh.loop_triangles)
xs = [p.x for p in G.points]
zs = [p.z for p in G.points]
ys = [p.y for p in G.points]


def outward_ratio():
    """Share of faces whose normal points away from the part's local centre (a cheap winding check)."""
    good = 0
    for poly in mesh.polygons:
        c = poly.center
        if c.z < EYE[0] - .02 or c.z > EYE[1] + .14:
            ref = V((0, 0, c.z))
        elif c.x > .03:
            ref = V((c.x, 0, c.z))
        else:
            ref = V((0, 0, c.z))
        good += poly.normal.dot(c - ref) >= -1e-6
    return good / len(mesh.polygons)


stats = {
    'triangles': tris, 'vertices': len(mesh.vertices), 'faces': len(mesh.polygons),
    'length_m': round(max(zs) - min(zs), 4), 'blade_depth_from_haft_m': round(max(xs), 4),
    'back_spike_m': round(-min(xs), 4), 'head_height_m': round(EDGE_TOP.y - EDGE_LOW.y, 4),
    'thickness_max_m': round(max(ys) - min(ys), 4), 'grip_z_m': GRIP, 'wrap_m': WRAP, 'slide_m': SLIDE,
    'materials': [m.name for m in M], 'validate_fixed_problems': bool(problems),
    'outward_normals_share': round(outward_ratio(), 3),
}
log('STATS', json.dumps(stats))

OUT.mkdir(parents=True, exist_ok=True)
REVIEW.mkdir(parents=True, exist_ok=True)
(OUT / 'GreatAxe.json').write_text(json.dumps(stats, indent=1), encoding='utf-8')


# ------------------------------------------------------------------ studio and sheet
def studio():
    scene = bpy.context.scene
    try:
        scene.render.engine = 'CYCLES'
    except TypeError:
        pass
    scene.cycles.samples = 48
    scene.cycles.device = 'CPU'
    scene.view_settings.view_transform = 'AgX'
    scene.render.film_transparent = False
    world = bpy.data.worlds.new('Studio') if not scene.world else scene.world
    scene.world = world
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == 'BACKGROUND')
    bg.inputs[0].default_value = (.30, .27, .25, 1)
    bg.inputs[1].default_value = .32
    for name, loc, energy, size in (('Key', (-1.6, -2.2, 2.6), 300, 1.2), ('Fill', (2.2, -1.4, 1.2), 90, 2.0),
                                    ('Rim', (.6, 2.4, 2.2), 240, .9)):
        light = bpy.data.lights.new(name, 'AREA')
        light.energy, light.size = energy, size
        ob = bpy.data.objects.new(name, light)
        ob.location = loc
        ob.rotation_euler = (V((0, 0, .75)) - V(loc)).to_track_quat('-Z', 'Y').to_euler()
        scene.collection.objects.link(ob)
    cam = bpy.data.objects.new('Sheet camera', bpy.data.cameras.new('Sheet camera'))
    cam.data.type = 'ORTHO'
    scene.collection.objects.link(cam)
    scene.camera = cam
    return scene, cam


def shot(scene, cam, direction, centre, scale, w, h, path):
    d = V(direction).normalized()
    cam.location = centre + d * 4
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    cam.data.ortho_scale = scale
    scene.render.resolution_x, scene.render.resolution_y = w, h
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(str(path), check_existing=False)
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    return px.reshape(h, w, 4)


def save(arr, path):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(Path(path).stem, w, h, alpha=True)
    img.pixels.foreach_set(np.ascontiguousarray(arr, dtype=np.float32).ravel())
    img.filepath_raw = str(path)
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'GreatAxe.blend'))
log('SAVED', OUT / 'GreatAxe.blend')

if RENDER:
    scene, cam = studio()
    tmp = REVIEW / '_cells'
    tmp.mkdir(exist_ok=True)
    # Orthographic views share one scale and baseline: the butt sits on the same row in every cell.
    H = 1.62
    centre = V((.05, 0, .70))
    cells = []
    for name, d in (('profile', (0, -1, 0)), ('edge', (1, 0, 0)), ('back', (0, 1, 0))):
        cells.append(shot(scene, cam, d, centre, H, 420, 1000, tmp / f'{name}.png'))
    hero = shot(scene, cam, (-.55, -1, .30), V((.05, 0, .72)), 1.50, 760, 1000, tmp / 'hero.png')
    head = shot(scene, cam, (.35, -1, .18), V((.06, 0, 1.19)), .52, 760, 1000, tmp / 'head.png')
    sheet = np.concatenate([hero] + cells + [head], axis=1)
    save(sheet, REVIEW / 'GreatAxe-Sheet.png')
    log('SHEET', REVIEW / 'GreatAxe-Sheet.png')
log('DONE')
