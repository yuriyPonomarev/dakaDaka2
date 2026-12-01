"""Low-poly loot chests for the crypt maps: Supply, Ember, Sealed and the Jeweler cache (owner, 30 Nov 2026).

Run headless from the checkout root (never with read_factory_settings inside the script):
    "/c/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup --python-exit-code 9 \
        --python Tools/Art/LootChests/build.py > "$TEMP/chests.log" 2>&1
Writes:
    SourceArt/Original/LootChests/LootChests.blend          all four, closed, each a Body + Lid pair
    Assets/DakaDakaCryptDemo/Models/Chests/<Name>.fbx        one per chest, Body with the Lid as its child
    Assets/DakaDakaCryptDemo/Models/Chests/<Name>_Albedo.png  baked albedo per chest, 1024 px (texture_chest)
    Logs/acceptance/loot-chests/<Name>-*.png and sheets      review renders

Construction (realistic low-poly, built like the crypt mini-map props): flat-shaded facets, vertex colours whose alpha is
the crypt shader's surface kind (0 stone, 1 wood, 2 metal, 3 plain: wax, gems, velvet). After the bake the faces are
white with the textured kinds 5 (atlas) and 8 (textured metal), and the chest's texture carries the colour. Each chest is two objects: the
Body (hollow, so the open lid shows an inside) and the Lid, whose origin is the hinge line on the back top edge, so the
game opens it by turning the Lid about its local X. Front faces -Y in Blender (+Z in Unity after export).
Sizes are the game's chest boxes (ChestSpawner.SizeFor): Supply 1.05 x 0.70 x 0.70 m, Ember 1.25 x 0.85 x 0.85 m,
Sealed 1.35 x 0.95 x 1.05 m (W x D x H); the Jeweler cache is a 0.60 x 0.40 x 0.40 m casket. Budget: at most 15,000
triangles per chest (owner).
Reference: the reference game's chest families by name only (WoodChest / SimpleChest, OrnateChest, CursedSealedChest,
GoldChest; no geometry was decoded). The shapes are original.
"""
import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
SOURCE = os.path.join(ROOT, "SourceArt", "Original", "LootChests")
MODELS = os.path.join(ROOT, "Assets", "DakaDakaCryptDemo", "Models", "Chests")   # FBX for Unity (prefabs: Build Low-Poly Chests)
REVIEW = os.path.join(ROOT, "Logs", "acceptance", "loot-chests")
BUDGET = 15000
rng = random.Random(20261130)


def lin(c):
    """Store linear values: FBX export (colors_type SRGB) converts back, so Unity receives the palette value."""
    return ((c + 0.055) / 1.055) ** 2.4 if c > 0.04045 else c / 12.92


# palette: name -> (sRGB, shader kind)
PALETTE = {
    "pine": ((0.42, 0.36, 0.28), 1), "pine_dk": ((0.34, 0.29, 0.22), 1), "pine_lt": ((0.48, 0.42, 0.33), 1),
    "batten": ((0.27, 0.22, 0.17), 1), "rope": ((0.36, 0.31, 0.23), 1),
    "oak": ((0.29, 0.21, 0.15), 1), "oak_dk": ((0.23, 0.16, 0.11), 1), "oak_lt": ((0.34, 0.25, 0.18), 1),
    "ebony": ((0.16, 0.14, 0.14), 1), "ebony_lt": ((0.20, 0.17, 0.16), 1),
    "walnut": ((0.26, 0.18, 0.13), 1), "walnut_dk": ((0.20, 0.14, 0.10), 1),
    "inside": ((0.10, 0.08, 0.06), 1),
    "iron": ((0.19, 0.18, 0.17), 2), "iron_dk": ((0.12, 0.115, 0.11), 2), "iron_edge": ((0.36, 0.35, 0.33), 2),
    "rust": ((0.33, 0.20, 0.12), 2),
    "brass": ((0.55, 0.44, 0.24), 2), "brass_dk": ((0.40, 0.31, 0.17), 2),
    "stone": ((0.36, 0.355, 0.34), 0), "stone_dk": ((0.29, 0.285, 0.27), 0),
    "wax": ((0.46, 0.07, 0.05), 3), "ember": ((1.00, 0.46, 0.14), 3),
    "ruby": ((0.62, 0.05, 0.07), 3), "emerald": ((0.06, 0.42, 0.20), 3), "velvet": ((0.30, 0.04, 0.07), 3),
    "keyhole": ((0.02, 0.02, 0.02), 3),
    "straw": ((0.60, 0.52, 0.30), 1), "brand": ((0.09, 0.07, 0.05), 1), "candle": ((0.78, 0.74, 0.62), 3),
}
PAL_INDEX = {name: i for i, name in enumerate(PALETTE)}
PAL_LIST = list(PALETTE.values())


# ------------------------------------------------------------------------------------------------ primitives (bmesh)

def part_box(size, bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=size, verts=bm.verts)
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(bevel, min(size) * 0.45), segments=1, profile=0.5,
                        affect='EDGES', clamp_overlap=True)
    return bm


def part_cyl(radius, depth, sides=8, radius_top=None, cap=True):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=cap, cap_tris=False, segments=sides, radius1=radius,
                          radius2=radius if radius_top is None else radius_top, depth=depth)
    return bm


def part_torus(major, minor, seg=10, sides=5, stretch=1.0):
    bm = bmesh.new()
    rings = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        ring = []
        for j in range(sides):
            b = 2 * math.pi * j / sides
            r = major + minor * math.cos(b)
            ring.append(bm.verts.new((r * math.cos(a) * stretch, r * math.sin(a), minor * math.sin(b))))
        rings.append(ring)
    for i in range(seg):
        for j in range(sides):
            a, b = rings[i][j], rings[(i + 1) % seg][j]
            c, d = rings[(i + 1) % seg][(j + 1) % sides], rings[i][(j + 1) % sides]
            bm.faces.new((a, b, c, d))
    return bm


def part_ico(radius, subdiv=1):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=radius)
    return bm


def part_profile(points_yz, x0, x1):
    """A convex or concave YZ polygon (counter-clockwise seen from +X) extruded from x0 to x1."""
    bm = bmesh.new()
    a = [bm.verts.new((x0, y, z)) for y, z in points_yz]
    b = [bm.verts.new((x1, y, z)) for y, z in points_yz]
    n = len(points_yz)
    bm.faces.new(list(reversed(a)))
    bm.faces.new(b)
    for i in range(n):
        bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    return bm


def part_frustum(bottom_wh, top_wh, height, bevel=0.0):
    """A truncated pyramid: bottom rectangle (w, d) at z = 0, top rectangle at z = height."""
    bm = bmesh.new()
    (bw, bd), (tw, td) = bottom_wh, top_wh
    lo = [bm.verts.new(v) for v in ((-bw / 2, -bd / 2, 0), (bw / 2, -bd / 2, 0), (bw / 2, bd / 2, 0), (-bw / 2, bd / 2, 0))]
    hi = [bm.verts.new(v) for v in ((-tw / 2, -td / 2, height), (tw / 2, -td / 2, height), (tw / 2, td / 2, height), (-tw / 2, td / 2, height))]
    bm.faces.new(list(reversed(lo)))
    bm.faces.new(hi)
    for i in range(4):
        bm.faces.new((lo[i], lo[(i + 1) % 4], hi[(i + 1) % 4], hi[i]))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, profile=0.5, affect='EDGES', clamp_overlap=True)
    return bm


class Builder:
    """Accumulates parts into one bmesh with a per-face palette index."""

    def __init__(self):
        self.bm = bmesh.new()
        self.pal = self.bm.faces.layers.int.new("pal")

    def add(self, part, colour, loc=(0, 0, 0), rot=(0, 0, 0), scale=None):
        if scale is not None:
            bmesh.ops.scale(part, vec=scale, verts=part.verts)
        m = Matrix.Translation(Vector(loc)) @ (Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y') @ Matrix.Rotation(rot[0], 4, 'X'))
        bmesh.ops.transform(part, matrix=m, verts=part.verts)
        bmesh.ops.recalc_face_normals(part, faces=part.faces)
        vmap = {v: self.bm.verts.new(v.co) for v in part.verts}
        idx = PAL_INDEX[colour]
        for f in part.faces:
            nf = self.bm.faces.new([vmap[v] for v in f.verts])
            nf[self.pal] = idx
            nf.smooth = False
        part.free()

    def box(self, colour, loc, size, bevel=0.0, rot=(0, 0, 0), jitter=0.0):
        if jitter:
            rot = (rot[0] + rng.uniform(-jitter, jitter), rot[1] + rng.uniform(-jitter, jitter), rot[2] + rng.uniform(-jitter, jitter))
        self.add(part_box(size, bevel), colour, loc, rot)

    def rivet(self, colour, loc, normal, r=0.010, h=0.008, sides=6):
        n = Vector(normal).normalized()
        q = Vector((0, 0, 1)).rotation_difference(n)
        part = part_cyl(r, h, sides, radius_top=r * 0.55)
        bmesh.ops.transform(part, matrix=q.to_matrix().to_4x4(), verts=part.verts)
        self.add(part, colour, Vector(loc) + n * (h * 0.5))

    def object(self, name):
        me = bpy.data.meshes.new(name)
        self.bm.to_mesh(me)
        attr = me.color_attributes.new("Col", 'FLOAT_COLOR', 'CORNER')
        layer = me.attributes["pal"].data
        for poly in me.polygons:
            (r, g, b), kind = PAL_LIST[layer[poly.index].value]
            shade = 1.0
            c = (lin(r * shade), lin(g * shade), lin(b * shade), kind / 10.0)
            for li in poly.loop_indices:
                attr.data[li].color = c
            poly.use_smooth = False
        # "pal" stays on the faces: texture_chest() bakes a texture per palette entry and then rewrites the colours
        me.color_attributes.active_color = me.color_attributes["Col"]
        self.bm.free()
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob


def wood(variants):
    return rng.choice(variants)


# ------------------------------------------------------------------------------------------------ shared pieces

def plank_walls(b, w, d, h, z0, t, rows, variants, inside="inside", jitter=0.004):
    """Four hollow walls of horizontal planks (front/back span the width, sides fit between) and a floor."""
    ph = h / rows
    for i in range(rows):
        z = z0 + ph * (i + 0.5)
        for sign in (-1, 1):
            out = rng.uniform(-0.002, 0.003)
            b.box(wood(variants), (0, sign * (d / 2 - t / 2) + sign * out, z), (w, t, ph * 0.985), bevel=0.006, jitter=jitter)
            b.box(wood(variants), (sign * (w / 2 - t / 2) + sign * out, 0, z), (t, d - 2 * t, ph * 0.985), bevel=0.006, jitter=jitter)
    b.box(inside, (0, 0, z0 + t * 0.5), (w - 2 * t, d - 2 * t, t))


def corner_bracket(b, colour, x, y, z, h, arm, thick=0.006, rivets=2, sx=1, sy=1):
    """An L-shaped iron plate on a vertical corner (sx, sy = which way the corner faces)."""
    b.box(colour, (x - sx * arm / 2, y + sy * thick / 2, z), (arm, thick, h), bevel=0.0015)
    b.box(colour, (x + sx * thick / 2, y - sy * arm / 2, z), (thick, arm, h), bevel=0.0015)
    for k in range(rivets):
        zz = z - h / 2 + h * (k + 0.5) / rivets
        b.rivet("iron_edge", (x - sx * arm * 0.55, y + sy * thick, zz), (0, sy, 0), r=0.008)
        b.rivet("iron_edge", (x + sx * thick, y - sy * arm * 0.55, zz), (sx, 0, 0), r=0.008)


def hinge_pair(body, lid, w, d, hz, xs, colour="iron", body_out=0.0, lid_out=0.0):
    """Strap hinges on the back: a plate on the body, a strap on the lid and a knuckle on the hinge line."""
    for x in xs:
        body.box(colour, (x, d / 2 + body_out + 0.004, hz - 0.07), (0.07, 0.006, 0.14), bevel=0.002)
        body.add(part_cyl(0.012, 0.08, 8), colour, (x, d / 2 + max(body_out, lid_out) + 0.012, hz), (0, math.pi / 2, 0))
        lid.box(colour, (x, lid_out + 0.004, 0.04), (0.06, 0.006, 0.08), bevel=0.002)


# ------------------------------------------------------------------------------------------------ the four chests

def build_supply():
    w, d = 1.05, 0.70
    hb, hl = 0.54, 0.16
    body, lid = Builder(), Builder()
    woods = ["pine", "pine_dk", "pine_lt"]
    t = 0.032
    plank_walls(body, w, d, hb - 0.03, 0.03, t, 4, woods)
    # skids under the floor
    for x in (-w / 2 + 0.09, w / 2 - 0.09):
        body.box("batten", (x, 0, 0.015), (0.07, d - 0.02, 0.03), bevel=0.006)
    # side battens and rope handles
    for sx in (-1, 1):
        for y in (-d / 2 + 0.11, d / 2 - 0.11):
            body.box("batten", (sx * (w / 2 + 0.012), y, hb / 2 + 0.01), (0.024, 0.06, hb - 0.06), bevel=0.005)
        body.box("batten", (sx * (w / 2 + 0.012), 0, hb - 0.08), (0.024, d - 0.16, 0.05), bevel=0.005)
        rope = part_torus(0.075, 0.013, 12, 5)
        body.add(rope, "rope", (sx * (w / 2 + 0.035), 0, hb - 0.17), (0, math.pi / 2, 0))
    # iron corner brackets top and bottom
    for sx in (-1, 1):
        for sy in (-1, 1):
            for z in (0.1, hb - 0.08):
                corner_bracket(body, "iron", sx * (w / 2 + 0.003), sy * (d / 2 + 0.003), z, 0.12, 0.09, sx=sx, sy=sy, rivets=1)
    # hasp catch on the front
    body.box("iron", (0, -d / 2 - 0.006, hb - 0.06), (0.07, 0.01, 0.09), bevel=0.002)
    body.add(part_torus(0.018, 0.005, 8, 4), "iron_dk", (0, -d / 2 - 0.016, hb - 0.075), (math.pi / 2, 0, 0))
    # lid: planks along X on top, a frame below
    lt = 0.03
    n = 5
    for i in range(n):
        y = -d + d * (i + 0.5) / n
        lid.box(wood(woods), (0, y, hl - lt / 2), (w + 0.02, d / n * 0.985, lt), bevel=0.006, jitter=0.003)
    for sy in (-1, 1):
        lid.box(wood(woods), (0, -d / 2 + sy * (d / 2 - t / 2), (hl - lt) / 2), (w, t, hl - lt), bevel=0.005)
    for sx in (-1, 1):
        lid.box(wood(woods), (sx * (w / 2 - t / 2), -d / 2, (hl - lt) / 2), (t, d - 2 * t, hl - lt), bevel=0.005)
    lid.box("inside", (0, -d / 2, hl - lt - 0.004), (w - 2 * t, d - 2 * t, 0.008))
    for x in (-0.3, 0.3):
        lid.box("batten", (x, -d / 2, hl + 0.012), (0.08, d + 0.01, 0.024), bevel=0.005)
    # hasp hanging from the lid front
    lid.box("iron", (0, -d - 0.008, 0.0), (0.05, 0.008, 0.13), bevel=0.002)
    for x in (-0.3, 0.3):
        for y in (-d + 0.05, -0.05):
            lid.rivet("iron_edge", (x, y, hl + 0.024), (0, 0, 1))
    hinge_pair(body, lid, w, d, hb, (-0.3, 0.3))
    # details (1 Dec): nailed cleats front and back, a burnt brand, straw under the lid, iron caps on the lid corners
    rows = 4
    ph = (hb - 0.03) / rows
    for sy in (-1, 1):
        for x in (-0.40, 0.40):
            body.box("batten", (x, sy * (d / 2 + 0.013), 0.03 + (hb - 0.03) / 2), (0.065, 0.02, hb - 0.075), bevel=0.005, jitter=0.004)
            for r in range(rows):
                z = 0.03 + ph * (r + 0.5)
                for dx in (-0.018, 0.018):
                    body.rivet("iron_dk", (x + dx, sy * (d / 2 + 0.023), z + (0.012 if dx > 0 else -0.012)), (0, sy, 0), r=0.0055, h=0.005)
    bx, bz, by = -0.1, 0.03 + ph * 1.5, -(d / 2 + 0.004)
    for k in range(4):                                      # a burnt diamond and a cross bar: a supplier's brand
        a = math.pi / 4 + k * math.pi / 2
        body.box("brand", (bx + 0.045 * math.cos(a), by, bz + 0.045 * math.sin(a)), (0.065, 0.003, 0.012), rot=(0, -a + math.pi / 2, 0))
    body.box("brand", (bx, by, bz), (0.012, 0.003, 0.11))
    body.box("brand", (bx + 0.16, by, bz), (0.09, 0.003, 0.012))
    for k in range(9):                                      # straw sticking out of the gap under the lid
        x = -0.44 + k * 0.11 + rng.uniform(-0.03, 0.03)
        if abs(x) < 0.07:
            continue
        body.box("straw", (x, -(d / 2 + 0.012), hb - 0.012), (0.006, 0.05, 0.004),
                 rot=(rng.uniform(-0.6, -0.2), 0, rng.uniform(-0.5, 0.5)))
        body.box("straw", (x + 0.012, -(d / 2 + 0.01), hb - 0.016), (0.005, 0.04, 0.004),
                 rot=(rng.uniform(-0.8, -0.3), 0, rng.uniform(-0.6, 0.6)))
    for sx in (-1, 1):
        for sy in (-1, 1):
            cx, cy = sx * (w / 2 - 0.035), -d / 2 + sy * (d / 2 - 0.035)
            lid.box("iron", (cx, cy, hl + 0.003), (0.08, 0.08, 0.006), bevel=0.0015)
            lid.rivet("iron_edge", (cx, cy, hl + 0.006), (0, 0, 1), r=0.007)
    return body, lid, hb, d / 2


def ellipse_lid(d, rise, a):
    """Point on the barrel-lid arc in lid space (origin on the hinge line, front at y = -d)."""
    return (-d / 2 + d / 2 * math.cos(a), rise * math.sin(a))


def arc_normal(d, rise, a):
    nx, nz = math.cos(a) / (d / 2), math.sin(a) / rise
    n = Vector((0, nx, nz)).normalized()
    return n


def barrel_lid(lid, w, d, rise, t, woods, segs=9, cap=0.035):
    angles = [math.pi * i / segs for i in range(segs + 1)]
    for i in range(segs):
        a0, a1 = angles[i], angles[i + 1]
        o0, o1 = ellipse_lid(d, rise, a0), ellipse_lid(d, rise, a1)
        n0, n1 = arc_normal(d, rise, a0), arc_normal(d, rise, a1)
        i0 = (o0[0] - n0.y * t, o0[1] - n0.z * t)
        i1 = (o1[0] - n1.y * t, o1[1] - n1.z * t)
        lid.add(part_profile([i0, i1, o1, o0], -w / 2 + cap, w / 2 - cap), wood(woods))
    # gable ends: the full arc and its chord
    end = [ellipse_lid(d, rise, a) for a in angles]
    for sx in (-1, 1):
        x0 = sx * (w / 2 - cap) if sx < 0 else w / 2 - cap
        lid.add(part_profile(list(reversed(end)), min(sx * w / 2, sx * (w / 2 - cap)), max(sx * w / 2, sx * (w / 2 - cap))), wood(woods))
    lid.box("inside", (0, -d / 2, 0.004), (w - 2 * cap, d - 0.06, 0.008))
    return angles


def strap_over_arc(lid, x, width, d, rise, t, angles, colour, rivet_colour):
    lift = 0.006
    for i in range(len(angles) - 1):
        a0, a1 = angles[i], angles[i + 1]
        n0, n1 = arc_normal(d, rise, a0), arc_normal(d, rise, a1)
        o0, o1 = ellipse_lid(d, rise, a0), ellipse_lid(d, rise, a1)
        p0 = (o0[0] + n0.y * lift, o0[1] + n0.z * lift)
        p1 = (o1[0] + n1.y * lift, o1[1] + n1.z * lift)
        lid.add(part_profile([o0, o1, p1, p0], x - width / 2, x + width / 2), colour)
        if i % 2 == 1:
            lid.rivet(rivet_colour, (x, p0[0], p0[1]), (0, n0.y, n0.z), r=0.009)


def build_ember():
    w, d = 1.25, 0.85
    hb, rise = 0.55, 0.30
    body, lid = Builder(), Builder()
    woods = ["oak", "oak_dk", "oak_lt"]
    t = 0.04
    post = 0.075
    ww, wd = w - 0.02, d - 0.02          # plank walls sit 1 cm inside the corner posts
    plank_walls(body, ww, wd, hb - 0.05, 0.05, t, 5, woods)
    fy, fx = wd / 2, ww / 2              # wall outer planes
    for sx in (-1, 1):
        for sy in (-1, 1):
            body.box("oak_dk", (sx * (w / 2 - post / 2), sy * (d / 2 - post / 2), hb / 2), (post, post, hb), bevel=0.008)
            for z in (0.06, hb - 0.06):
                corner_bracket(body, "brass", sx * w / 2, sy * d / 2, z, 0.11, 0.10, sx=sx, sy=sy, rivets=1)
    # iron bands round the body (on the planks), vertical straps 2 mm proud of the bands
    for z in (0.11, hb - 0.11):
        for sy in (-1, 1):
            body.box("iron", (0, sy * (fy + 0.004), z), (ww - 2 * post + 0.02, 0.008, 0.045), bevel=0.002)
        for sx in (-1, 1):
            body.box("iron", (sx * (fx + 0.004), 0, z), (0.008, wd - 2 * post + 0.02, 0.045), bevel=0.002)
    for x in (-0.38, 0.38):
        for sy in (-1, 1):
            body.box("iron", (x, sy * (fy + 0.005), (hb + 0.05) / 2), (0.06, 0.010, hb - 0.05), bevel=0.002)
            for k in range(4):
                body.rivet("iron_edge", (x, sy * (fy + 0.010), 0.09 + k * (hb - 0.14) / 3), (0, sy, 0), r=0.008)
    # lock plate (from the planks out), recessed panel, keyhole
    body.box("brass", (0, -fy - 0.010, hb - 0.10), (0.16, 0.020, 0.15), bevel=0.004)
    body.box("brass_dk", (0, -fy - 0.022, hb - 0.10), (0.11, 0.006, 0.10), bevel=0.003)
    body.box("keyhole", (0, -fy - 0.026, hb - 0.11), (0.014, 0.004, 0.034))
    body.add(part_cyl(0.012, 0.004, 8), "keyhole", (0, -fy - 0.026, hb - 0.088), (math.pi / 2, 0, 0))
    for x in (-0.06, 0.06):
        for z in (hb - 0.035, hb - 0.165):
            body.rivet("brass_dk", (x, -fy - 0.020, z), (0, -1, 0), r=0.007)
    # side ring handles on mounts
    for sx in (-1, 1):
        body.box("iron", (sx * (fx + 0.006), 0, hb - 0.16), (0.012, 0.12, 0.08), bevel=0.003)
        body.add(part_torus(0.065, 0.011, 10, 5), "iron_dk", (sx * (fx + 0.022), 0, hb - 0.22), (0, math.pi / 2, 0))
    # lid
    angles = barrel_lid(lid, w, d, rise, 0.035, woods)
    for x in (-0.38, 0.0, 0.38):
        strap_over_arc(lid, x, 0.06 if x else 0.05, d, rise, 0.035, angles, "iron", "iron_edge")
    for y in (-d + 0.012, -0.012):
        lid.box("brass", (0, y, 0.02), (w + 0.012, 0.03, 0.04), bevel=0.004)
    end = [ellipse_lid(d, rise, a) for a in angles]
    inner = [(-d / 2 + (y + d / 2) * 0.86, z * 0.86) for y, z in end]
    for sx in (-1, 1):
        x0, x1 = (w / 2 - 0.002, w / 2 + 0.008) if sx > 0 else (-w / 2 - 0.008, -w / 2 + 0.002)
        for i in range(len(end) - 1):
            lid.add(part_profile([inner[i], inner[i + 1], end[i + 1], end[i]], x0, x1), "brass")
    lid.box("brass", (0, -d - 0.012, 0.0), (0.07, 0.008, 0.12), bevel=0.002)
    hinge_pair(body, lid, w, d, hb, (-0.38, 0.38))
    # details (1 Dec): a moulded base, brass bosses where straps cross bands, studs along the lid rims, a sigil on top,
    # a ring pull under the lock
    for sy in (-1, 1):
        body.box("oak_dk", (0, sy * (fy + 0.011), 0.035), (ww - 2 * post + 0.02, 0.022, 0.05), bevel=0.006)
    for sx in (-1, 1):
        body.box("oak_dk", (sx * (fx + 0.011), 0, 0.035), (0.022, wd - 2 * post + 0.02, 0.05), bevel=0.006)
    for x in (-0.38, 0.38):
        for sy in (-1, 1):
            for z in (0.11, hb - 0.11):
                body.box("brass", (x, sy * (fy + 0.014), z), (0.07, 0.008, 0.06), bevel=0.003)
                body.rivet("brass_dk", (x, sy * (fy + 0.018), z), (0, sy, 0), r=0.011, h=0.008)
    for y, sy in ((-d + 0.012, -1), (-0.012, 1)):
        for k in range(11):
            x = -w / 2 + 0.06 + k * (w - 0.12) / 10
            if min(abs(x - xs) for xs in (-0.38, 0.0, 0.38)) < 0.05:
                continue
            lid.rivet("brass_dk", (x, y + sy * 0.015, 0.02), (0, sy, 0), r=0.008)
    apex = rise + 0.006
    lid.add(part_cyl(0.075, 0.014, 12), "brass", (0, -d / 2, apex + 0.007))
    lid.add(part_cyl(0.058, 0.006, 12), "brass_dk", (0, -d / 2, apex + 0.016))
    for k, (dx, hgt) in enumerate(((-0.022, 0.05), (0.0, 0.075), (0.022, 0.05))):   # three flame tongues
        flame = part_cyl(0.016, 0.008, 3)
        bmesh.ops.scale(flame, vec=(1.0, hgt / 0.032, 1.0), verts=flame.verts)
        lid.add(flame, "ember", (dx, -d / 2 - 0.005, apex + 0.022), (0, 0, 0))
    body.add(part_torus(0.024, 0.006, 10, 4), "brass_dk", (0, -fy - 0.026, hb - 0.205), (math.pi / 2, 0, 0))
    body.add(part_cyl(0.008, 0.012, 6), "brass_dk", (0, -fy - 0.026, hb - 0.178))
    return body, lid, hb, d / 2


def chain(builder, points, colour, link=0.06, minor=0.009):
    """Links along a polyline, alternating 90 degrees about the chain direction."""
    pts = [Vector(p) for p in points]
    total = sum((pts[i + 1] - pts[i]).length for i in range(len(pts) - 1))
    count = max(2, int(total / (link * 0.78)))
    seglen = [(pts[i + 1] - pts[i]).length for i in range(len(pts) - 1)]
    for k in range(count):
        s = (k + 0.5) / count * total
        i = 0
        while i < len(seglen) - 1 and s > seglen[i]:
            s -= seglen[i]
            i += 1
        direction = (pts[i + 1] - pts[i]).normalized()
        pos = pts[i] + direction * s
        part = part_torus(link * 0.32, minor, 8, 4, stretch=1.55)
        twist = Matrix.Rotation(math.pi / 2 if k % 2 else 0.0, 4, 'X')
        bmesh.ops.transform(part, matrix=twist, verts=part.verts)
        q = Vector((1, 0, 0)).rotation_difference(direction).to_matrix().to_4x4()
        bmesh.ops.transform(part, matrix=q, verts=part.verts)
        builder.add(part, colour, pos)


def build_sealed():
    w, d = 1.35, 0.95
    plinth, hb, hl = 0.14, 0.55, 0.36
    body, lid = Builder(), Builder()
    body.box("stone", (0, 0, 0.05), (w, d, 0.10), bevel=0.018)
    body.box("stone_dk", (0, 0, 0.12), (w - 0.06, d - 0.06, 0.04), bevel=0.01)
    for i in range(6):   # chipped blocks along the plinth face
        x = -w / 2 + 0.1 + i * (w - 0.2) / 5
        body.box("stone_dk", (x, -d / 2 + 0.006, 0.03), (0.09, 0.03, 0.045), bevel=0.008, jitter=0.08)
    bw, bd = w - 0.10, d - 0.10
    top = plinth + hb
    plank_walls(body, bw, bd, hb, plinth, 0.05, 4, ["ebony", "ebony_lt"], jitter=0.002)
    for sx in (-1, 1):
        for sy in (-1, 1):
            corner_bracket(body, "iron", sx * (bw / 2 + 0.003), sy * (bd / 2 + 0.003), plinth + hb / 2, hb, 0.11, thick=0.01, rivets=4, sx=sx, sy=sy)
    for z in (plinth + 0.035, top - 0.035):
        for sy in (-1, 1):
            body.box("iron_dk", (0, sy * (bd / 2 + 0.006), z), (bw - 0.2, 0.012, 0.06), bevel=0.003)
        for sx in (-1, 1):
            body.box("iron_dk", (sx * (bw / 2 + 0.006), 0, z), (0.012, bd - 0.2, 0.06), bevel=0.003)
    # padlock on the body front
    body.box("iron_dk", (0, -bd / 2 - 0.035, top - 0.17), (0.13, 0.05, 0.12), bevel=0.01)
    body.box("keyhole", (0, -bd / 2 - 0.061, top - 0.18), (0.016, 0.004, 0.04))
    body.add(part_torus(0.045, 0.012, 10, 5), "iron", (0, -bd / 2 - 0.035, top - 0.10), (math.pi / 2, 0, 0))
    hinge_pair(body, lid, bw, bd, top, (-0.4, 0.4), colour="iron_dk", body_out=0.012, lid_out=0.015)
    # lid in lid space: hinge line at y = 0, front at y = -bd
    lid_h, rim = hl - 0.06, 0.06
    lid.box("iron_dk", (0, -bd / 2, rim / 2), (bw + 0.03, bd + 0.03, rim), bevel=0.006)
    inset = 0.17
    tw, td = bw - 2 * inset, bd - 2 * inset
    lid.add(part_frustum((bw, bd), (tw, td), lid_h, bevel=0.01), "ebony", (0, -bd / 2, rim))
    for sx in (-1, 1):
        for sy in (-1, 1):
            a = Vector((sx * bw / 2, -bd / 2 + sy * bd / 2, rim))
            c = Vector((sx * tw / 2, -bd / 2 + sy * td / 2, rim + lid_h))
            v = c - a
            bar = part_box((0.045, 0.045, v.length), bevel=0.006)
            q = Vector((0, 0, 1)).rotation_difference(v.normalized()).to_matrix().to_4x4()
            bmesh.ops.transform(bar, matrix=q, verts=bar.verts)
            lid.add(bar, "iron", (a + c) / 2)
    for sy in (-1, 1):
        lid.box("iron", (0, -bd / 2 + sy * td / 2, rim + lid_h), (tw + 0.04, 0.04, 0.03), bevel=0.005)
    for sx in (-1, 1):
        lid.box("iron", (sx * tw / 2, -bd / 2, rim + lid_h), (0.04, td, 0.03), bevel=0.005)
    # two chains from the front rim over the flat top to the back rim, each end in a ring
    path = [(-bd - 0.025, rim * 0.6), (-bd + inset - 0.01, rim + lid_h + 0.035), (-inset + 0.01, rim + lid_h + 0.035), (0.025, rim * 0.6)]
    for x in (-0.36, 0.36):
        chain(lid, [(x, y, z) for y, z in path], "iron_dk")
        for y, z in (path[0], path[-1]):
            lid.add(part_torus(0.03, 0.01, 8, 4), "iron", (x, y, z), (0, math.pi / 2, 0))
    # the seal on the front slope: iron medallion, red wax, an ember sun of eight rays
    tangent = Vector((0, inset, lid_h)).normalized()
    n = Vector((0, -tangent.z, tangent.y))                # outward normal of the front slope
    theta = math.atan2(-n.y, n.z)
    p = Vector((0, -bd, rim)) + Vector((0, inset, lid_h)) * 0.48
    lid.add(part_cyl(0.12, 0.03, 12), "iron", p + n * 0.015, (theta, 0, 0))
    lid.add(part_cyl(0.085, 0.014, 12), "wax", p + n * 0.036, (theta, 0, 0))
    for k in range(8):
        ray = part_box((0.014, 0.05 if k % 2 == 0 else 0.032, 0.008))
        bmesh.ops.translate(ray, vec=(0, 0.04, 0), verts=ray.verts)
        bmesh.ops.transform(ray, matrix=Matrix.Rotation(2 * math.pi * k / 8, 4, 'Z'), verts=ray.verts)
        lid.add(ray, "ember", p + n * 0.046, (theta, 0, 0))
    lid.add(part_cyl(0.024, 0.016, 8), "ember", p + n * 0.048, (theta, 0, 0))
    # details (1 Dec): chains from the front corners down to the padlock, runes cut in the plinth, spikes on the lid ridge,
    # two red ribbons hanging from the seal
    lock = (0, -bd / 2 - 0.045, top - 0.10)
    for sx in (-1, 1):
        start = (sx * (bw / 2 - 0.06), -bd / 2 - 0.045, top - 0.05)
        chain(body, [start, (sx * 0.07, -bd / 2 - 0.045, top - 0.11), lock], "iron_dk", link=0.05, minor=0.008)
        body.add(part_torus(0.026, 0.009, 8, 4), "iron", start, (math.pi / 2, 0, 0))
    runes = [(0.0, 0.5), (0.6, 0.35), (-0.6, 0.35), (0.0, 0.5), (0.9, 0.3), (0.0, 0.45), (-0.5, 0.4), (0.5, 0.4)]
    for i, (tilt, ln) in enumerate(runes):
        x = -0.5 + i * (1.0 / (len(runes) - 1))
        body.box("brand", (x, -d / 2 - 0.0015, 0.072), (0.008, 0.004, 0.04 * ln + 0.015), rot=(0, tilt, 0))
        body.box("brand", (x + 0.012, -d / 2 - 0.0015, 0.072), (0.008, 0.004, 0.03), rot=(0, -tilt * 0.6, 0))
    for sy in (-1, 1):
        for x in (-0.27, -0.135, 0.0, 0.135, 0.27):
            spike = part_cyl(0.016, 0.05, 4, radius_top=0.0)
            lid.add(spike, "iron_edge", (x, -bd / 2 + sy * td / 2, rim + lid_h + 0.04))
    for sx in (-1, 1):
        ribbon = part_box((0.028, 0.13, 0.004))           # long along the slope, thin along its normal
        bmesh.ops.transform(ribbon, matrix=Matrix.Rotation(sx * 0.18, 4, 'Z'), verts=ribbon.verts)
        lid.add(ribbon, "wax", p + n * 0.018 + Vector((sx * 0.04, 0, 0)) - tangent * 0.1, (theta, 0, 0))
    return body, lid, top, bd / 2


def build_jeweler():
    w, d = 0.60, 0.40
    hb, hl = 0.24, 0.15
    body, lid = Builder(), Builder()
    woods = ["walnut", "walnut_dk"]
    feet = 0.035
    plank_walls(body, w, d, hb - feet, feet, 0.022, 2, woods, jitter=0.0015)
    body.box("velvet", (0, 0, feet + 0.024), (w - 0.05, d - 0.05, 0.006))
    for sx in (-1, 1):
        for sy in (-1, 1):
            body.add(part_ico(0.024, 1), "brass", (sx * (w / 2 - 0.035), sy * (d / 2 - 0.035), feet * 0.6))
            corner_bracket(body, "brass", sx * w / 2, sy * d / 2, feet + (hb - feet) / 2, hb - feet, 0.06, thick=0.004, rivets=2, sx=sx, sy=sy)
    # brass band and escutcheon with a green stone
    for sy in (-1, 1):
        body.box("brass_dk", (0, sy * (d / 2 + 0.003), hb - 0.02), (w - 0.13, 0.005, 0.016), bevel=0.0015)
    body.box("brass", (0, -d / 2 - 0.006, hb - 0.07), (0.09, 0.006, 0.08), bevel=0.003)
    body.box("keyhole", (0, -d / 2 - 0.01, hb - 0.08), (0.008, 0.003, 0.022))
    body.add(part_cyl(0.007, 0.003, 8), "keyhole", (0, -d / 2 - 0.01, hb - 0.066), (math.pi / 2, 0, 0))
    for x in (-0.15, 0.15):
        body.add(part_cyl(0.022, 0.006, 8), "brass", (x, -d / 2 - 0.004, (hb + feet) / 2), (math.pi / 2, 0, 0))
        body.add(part_ico(0.014, 1), "emerald", (x, -d / 2 - 0.009, (hb + feet) / 2), scale=(1, 0.55, 1))
    # lid: a two-step hipped dome with brass ribs and a ruby
    lid.box("brass_dk", (0, -d / 2, 0.012), (w + 0.012, d + 0.012, 0.024), bevel=0.003)
    lid.add(part_frustum((w, d), (w - 0.14, d - 0.12), 0.085, bevel=0.005), "walnut", (0, -d / 2, 0.024))
    lid.add(part_frustum((w - 0.14, d - 0.12), (w - 0.26, d - 0.2), 0.035, bevel=0.004), "walnut_dk", (0, -d / 2, 0.109))
    for sx in (-1, 1):
        for sy in (-1, 1):
            a = Vector((sx * w / 2, -d / 2 + sy * d / 2, 0.024))
            c = Vector((sx * (w - 0.14) / 2, -d / 2 + sy * (d - 0.12) / 2, 0.109))
            v = c - a
            rib = part_box((0.018, 0.018, v.length), bevel=0.003)
            q = Vector((0, 0, 1)).rotation_difference(v.normalized()).to_matrix().to_4x4()
            bmesh.ops.transform(rib, matrix=q, verts=rib.verts)
            lid.add(rib, "brass", (a + c) / 2)
    gem_base = part_cyl(0.034, 0.012, 10)
    lid.add(gem_base, "brass", (0, -d / 2, 0.15))
    ruby = part_cyl(0.026, 0.024, 8, radius_top=0.004)
    lid.add(ruby, "ruby", (0, -d / 2, 0.168))
    lid.box("brass", (0, -d - 0.006, 0.0), (0.04, 0.006, 0.05), bevel=0.0015)
    for x in (-0.18, 0.18):
        body.box("brass", (x, d / 2 + 0.003, hb - 0.03), (0.04, 0.005, 0.06), bevel=0.0015)
        body.add(part_cyl(0.007, 0.05, 8), "brass_dk", (x, d / 2 + 0.006, hb), (0, math.pi / 2, 0))
        lid.box("brass", (x, 0.003, 0.03), (0.04, 0.005, 0.06), bevel=0.0015)
    # details (1 Dec): compartments inside, a velvet panel under the lid, a row of pearls along the lid, side ring handles
    inner_w, inner_d = w - 0.044, d - 0.044
    body.box("walnut_dk", (0, 0.04, feet + 0.06), (inner_w - 0.004, 0.008, 0.07))
    for x in (-0.09, 0.09):
        body.box("walnut_dk", (x, (-inner_d / 2 + 0.036) / 2, feet + 0.06), (0.008, inner_d / 2 + 0.036, 0.07))
    lid.box("velvet", (0, -d / 2, -0.0015), (w - 0.075, d - 0.075, 0.003))
    for k in range(13):
        x = -w / 2 + 0.06 + k * (w - 0.12) / 12
        if abs(x) < 0.03:
            continue
        lid.add(part_cyl(0.007, 0.01, 6), "candle", (x, -d - 0.008, 0.012), (math.pi / 2, 0, 0))
    for sx in (-1, 1):
        body.box("brass", (sx * (w / 2 + 0.003), 0, hb - 0.06), (0.005, 0.05, 0.03), bevel=0.0012)
        body.add(part_torus(0.025, 0.005, 10, 4), "brass_dk", (sx * (w / 2 + 0.008), 0, hb - 0.09), (0, math.pi / 2, 0))
    return body, lid, hb, d / 2


# ------------------------------------------------------------------------------------------------ scene, review, export

# ------------------------------------------------------------------------------------------------ baked textures
# Owner, 1 Dec 2026: the flat colours looked like a draft. Each chest gets its own albedo texture baked in Cycles from
# procedural materials (one per palette entry): wood grain along the planks, rust and pitting on iron, tarnish on brass,
# dirt in the corners (ambient occlusion) and worn bright edges (pointiness). The faces then carry white vertex colour
# and the crypt shader's textured kinds: 5 (atlas) for wood, stone, wax, gems and velvet, 8 (textured metal) for metal.
TEXTURE = 1024
TEXTURED_KIND = {0: 5, 1: 5, 2: 8, 3: 5}


class Nodes:
    """Small helper for building shader node graphs by code."""

    def __init__(self, mat):
        self.nt = mat.node_tree
        self.n, self.l = self.nt.nodes, self.nt.links

    def set(self, socket, value):
        if isinstance(value, bpy.types.NodeSocket):
            self.l.new(value, socket)
        else:
            socket.default_value = value

    def new(self, kind, **props):
        node = self.n.new(kind)
        for key, value in props.items():
            setattr(node, key, value)
        return node

    def math(self, op, a, b=0.0):
        node = self.new("ShaderNodeMath", operation=op)
        self.set(node.inputs[0], a)
        self.set(node.inputs[1], b)
        return node.outputs[0]

    def vmath(self, op, a, b):
        node = self.new("ShaderNodeVectorMath", operation=op)
        self.set(node.inputs[0], a)
        self.set(node.inputs[1], b)
        return node.outputs[0]

    def scale(self, v, f):
        node = self.new("ShaderNodeVectorMath", operation='SCALE')
        self.set(node.inputs[0], v)
        self.set(node.inputs["Scale"], f)
        return node.outputs[0]

    def remap(self, value, a, b, c, d):
        node = self.new("ShaderNodeMapRange", clamp=True)
        self.set(node.inputs["Value"], value)
        node.inputs["From Min"].default_value = a
        node.inputs["From Max"].default_value = b
        node.inputs["To Min"].default_value = c
        node.inputs["To Max"].default_value = d
        return node.outputs["Result"]

    def noise(self, vector, scale, detail=4.0, roughness=0.55, distortion=0.0):
        node = self.new("ShaderNodeTexNoise")
        self.set(node.inputs["Vector"], vector)
        node.inputs["Scale"].default_value = scale
        node.inputs["Detail"].default_value = detail
        node.inputs["Roughness"].default_value = roughness
        node.inputs["Distortion"].default_value = distortion
        return node.outputs["Fac"]

    def mix_vector(self, fac, a, b):
        node = self.new("ShaderNodeMix", data_type='VECTOR')
        self.set(node.inputs["Factor"], fac)
        self.set(node.inputs[4], a)
        self.set(node.inputs[5], b)
        return node.outputs[1]

    def mix_colour(self, fac, a, b):
        node = self.new("ShaderNodeMix", data_type='RGBA', blend_type='MIX')
        self.set(node.inputs["Factor"], fac)
        self.set(node.inputs[6], a)
        self.set(node.inputs[7], b)
        return node.outputs[2]


def surface_material(chest, pal, image):
    """Albedo of one palette entry; the image node is active so the bake writes the chest's texture."""
    (r, g, b), kind = PALETTE[pal]
    base = (lin(r), lin(g), lin(b))
    mat = bpy.data.materials.new("%s_%s" % (chest, pal))
    mat.use_nodes = True
    k = Nodes(mat)
    bsdf = next(n for n in k.n if n.type == "BSDF_PRINCIPLED")
    img = k.new("ShaderNodeTexImage")
    img.image = image
    k.n.active = img
    rnd = rng.random() * 50.0                          # each entry gets its own noise field
    coord = k.vmath('ADD', k.new("ShaderNodeTexCoord").outputs["Object"], (rnd, rnd * 0.7, rnd * 0.3))
    geo = k.new("ShaderNodeNewGeometry")
    ao = k.new("ShaderNodeAmbientOcclusion", only_local=False, samples=16)
    ao.inputs["Distance"].default_value = 0.05
    dirt = k.remap(ao.outputs["AO"], 0.0, 1.0, 0.42, 1.0)
    edge = k.remap(geo.outputs["Pointiness"], 0.50, 0.58, 0.0, 1.0)

    if kind == 1:            # wood: fine grain along the plank (X, or Y on faces looking along X), dark grain lines, plank tone
        nx = k.new("ShaderNodeSeparateXYZ")
        k.set(nx.inputs[0], geo.outputs["Normal"])
        side = k.math('GREATER_THAN', k.math('ABSOLUTE', nx.outputs[0]), 0.7)
        grain_coord = k.mix_vector(side, k.vmath('MULTIPLY', coord, (2.2, 42.0, 42.0)), k.vmath('MULTIPLY', coord, (42.0, 2.2, 42.0)))
        grain = k.remap(k.noise(grain_coord, 1.0, detail=7.0, roughness=0.62, distortion=0.4), 0.25, 0.75, 0.80, 1.16)
        lines = k.new("ShaderNodeValToRGB")
        k.set(lines.inputs[0], k.noise(grain_coord, 2.6, detail=3.0, distortion=1.2))
        ramp = lines.color_ramp.elements
        ramp[0].position, ramp[0].color = 0.47, (1, 1, 1, 1)
        ramp[1].position, ramp[1].color = 0.50, (0.70, 0.70, 0.70, 1)
        ramp.new(0.535).color = (1, 1, 1, 1)
        tone = k.remap(k.noise(coord, 3.5, detail=2.0), 0.3, 0.7, 0.86, 1.10)
        wear = k.math('ADD', k.math('MULTIPLY', edge, 0.30), 1.0)
        f = k.math('MULTIPLY', k.math('MULTIPLY', grain, tone), k.math('MULTIPLY', dirt, wear))
        col = k.scale(k.vmath('MULTIPLY', base, lines.outputs[0]), f)
    elif kind == 2:          # metal: pitting, rust (iron) or dark tarnish (brass) in blotches and corners, bright worn edges
        brass = pal.startswith("brass")
        pits = k.remap(k.noise(coord, 90.0, detail=2.0), 0.3, 0.7, 0.78, 1.10)
        blotch = k.noise(coord, 7.0, detail=5.0, roughness=0.6)
        crevice = k.math('SUBTRACT', 1.0, ao.outputs["AO"])
        amount = 0.45 if brass else (0.95 if pal == "rust" else 0.75)
        mask = k.remap(k.math('ADD', blotch, k.math('MULTIPLY', crevice, 0.9)), 0.62 - amount * 0.18, 0.80, 0.0, amount)
        stain = (lin(0.20), lin(0.19), lin(0.11), 1.0) if brass else (lin(0.37), lin(0.19), lin(0.09), 1.0)
        stained = k.mix_colour(mask, base + (1.0,), stain)
        shine = k.math('ADD', k.math('MULTIPLY', edge, 0.85 if brass else 0.65), 1.0)
        col = k.scale(stained, k.math('MULTIPLY', k.math('MULTIPLY', pits, dirt), shine))
    elif kind == 0:          # stone: mottling and grit
        mottle = k.remap(k.noise(coord, 9.0, detail=6.0), 0.3, 0.7, 0.74, 1.10)
        grit = k.remap(k.noise(coord, 120.0, detail=1.0), 0.3, 0.7, 0.90, 1.06)
        col = k.scale(base, k.math('MULTIPLY', k.math('MULTIPLY', mottle, grit), dirt))
    else:                    # plain: wax, gems, velvet, candle; a soft nap and the corner dirt
        nap = k.remap(k.noise(coord, 160.0 if pal == "velvet" else 40.0, detail=2.0), 0.3, 0.7, 0.88, 1.06)
        soft = k.remap(ao.outputs["AO"], 0.0, 1.0, 0.65, 1.0)
        col = k.scale(base, k.math('MULTIPLY', nap, soft))
    k.set(bsdf.inputs["Base Color"], col)
    return mat


def texture_chest(name, body, lid, review):
    """UV both parts into one square, bake the chest's albedo, save it beside the FBX, switch faces to textured kinds."""
    scene = bpy.context.scene
    for ob in (body, lid):
        ob.data.uv_layers.new(name="UVMap")
        ob.data.materials.clear()
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    lid.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(rotate=True, margin=0.004)
    bpy.ops.object.mode_set(mode='OBJECT')

    image = bpy.data.images.new(name + "_Albedo", TEXTURE, TEXTURE, alpha=False)
    used = sorted({v.value for ob in (body, lid) for v in ob.data.attributes["pal"].data})
    slot = {pal_index: i for i, pal_index in enumerate(used)}
    names = list(PALETTE)
    mats = [surface_material(name, names[i], image) for i in used]
    for ob in (body, lid):
        for m in mats:
            ob.data.materials.append(m)
        pal = ob.data.attributes["pal"].data
        for poly in ob.data.polygons:
            poly.material_index = slot[pal[poly.index].value]

    engine = scene.render.engine
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 48
    bpy.ops.object.bake(type='DIFFUSE', pass_filter={'COLOR'}, use_clear=True, margin=6)
    scene.render.engine = engine
    image.filepath_raw = os.path.join(MODELS, name + "_Albedo.png")
    image.file_format = 'PNG'
    image.save()

    # white colour and the textured kind; one review material that shows the texture (metal where alpha is 0.8)
    for ob in (body, lid):
        attr = ob.data.color_attributes["Col"]
        pal = ob.data.attributes["pal"].data
        for poly in ob.data.polygons:
            kind = TEXTURED_KIND[PAL_LIST[pal[poly.index].value][1]]
            for li in poly.loop_indices:
                attr.data[li].color = (1.0, 1.0, 1.0, kind / 10.0)
            poly.material_index = 0
        ob.data.materials.clear()
        ob.data.materials.append(review)
    for m in mats:
        bpy.data.materials.remove(m)
    print("CHESTS %s textured: %d surfaces, %dpx" % (name, len(used), TEXTURE), flush=True)
    return image


def textured_review_material(name, image):
    mat = bpy.data.materials.new(name + "_Review")
    mat.use_nodes = True
    k = Nodes(mat)
    bsdf = next(n for n in k.n if n.type == "BSDF_PRINCIPLED")
    img = k.new("ShaderNodeTexImage")
    img.image = image
    k.set(bsdf.inputs["Base Color"], img.outputs["Color"])
    col = k.new("ShaderNodeVertexColor", layer_name="Col")
    metal = k.math('GREATER_THAN', col.outputs["Alpha"], 0.65)
    k.set(bsdf.inputs["Metallic"], k.math('MULTIPLY', metal, 0.75))
    k.set(bsdf.inputs["Roughness"], k.remap(metal, 0.0, 1.0, 0.86, 0.48))
    return mat


def clear():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images):
        for block in list(coll):
            if block.users == 0:
                coll.remove(block)


def review_material():
    mat = bpy.data.materials.new("ChestReview")
    mat.use_nodes = True
    nt = mat.node_tree
    nodes, links = nt.nodes, nt.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    col = nodes.new("ShaderNodeVertexColor")
    col.layer_name = "Col"
    # crypt-like grain: a blocky white noise over object space (the game shader adds its own pixel grain)
    tex = nodes.new("ShaderNodeTexCoord")
    snap = nodes.new("ShaderNodeVectorMath")
    snap.operation = 'SNAP'
    snap.inputs[1].default_value = (0.012, 0.012, 0.012)
    noise = nodes.new("ShaderNodeTexWhiteNoise")
    grain = nodes.new("ShaderNodeMapRange")
    grain.inputs["To Min"].default_value = 0.86
    grain.inputs["To Max"].default_value = 1.06
    mix = nodes.new("ShaderNodeVectorMath")
    mix.operation = 'MULTIPLY'
    links.new(tex.outputs["Object"], snap.inputs[0])
    links.new(snap.outputs[0], noise.inputs[0])
    links.new(noise.outputs[0], grain.inputs[0])
    links.new(col.outputs["Color"], mix.inputs[0])
    links.new(grain.outputs[0], mix.inputs[1])
    links.new(mix.outputs[0], bsdf.inputs["Base Color"])
    # metal where alpha = 0.2, plain gems/wax a little glossier
    is_metal = nodes.new("ShaderNodeMath")
    is_metal.operation = 'COMPARE'
    is_metal.inputs[1].default_value = 0.2
    is_metal.inputs[2].default_value = 0.04
    links.new(col.outputs["Alpha"], is_metal.inputs[0])
    metal = nodes.new("ShaderNodeMath")
    metal.operation = 'MULTIPLY'
    metal.inputs[1].default_value = 0.75
    links.new(is_metal.outputs[0], metal.inputs[0])
    links.new(metal.outputs[0], bsdf.inputs["Metallic"])
    rough = nodes.new("ShaderNodeMapRange")
    rough.inputs["To Min"].default_value = 0.88
    rough.inputs["To Max"].default_value = 0.5
    links.new(is_metal.outputs[0], rough.inputs[0])
    links.new(rough.outputs[0], bsdf.inputs["Roughness"])
    return mat


def setup_scene():
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    eevee = next((e for e in engines if "EEVEE" in e), engines[0])
    try:
        scene.render.engine = eevee
    except TypeError as err:
        print("CHESTS engine", err)
    scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x, scene.render.resolution_y = 1000, 1000
    world = bpy.data.worlds[0] if bpy.data.worlds else bpy.data.worlds.new("w")
    world.color = (0.035, 0.038, 0.045)
    scene.world = world
    floor_me = bpy.data.meshes.new("Floor")
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=6)
    bm.to_mesh(floor_me)
    bm.free()
    floor = bpy.data.objects.new("Floor", floor_me)
    fm = bpy.data.materials.new("FloorMat")
    fm.use_nodes = True
    fb = next(n for n in fm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    fb.inputs["Base Color"].default_value = (0.09, 0.085, 0.08, 1)
    fb.inputs["Roughness"].default_value = 0.95
    floor_me.materials.append(fm)
    scene.collection.objects.link(floor)
    # warm torch key from the front left, cool fill from behind right, a dim top bounce
    for name, kind, loc, energy, colour, size in (
            ("Key", 'AREA', (-1.6, -2.0, 1.9), 230.0, (1.0, 0.80, 0.60), 1.2),
            ("Fill", 'AREA', (2.2, 1.6, 1.4), 90.0, (0.55, 0.68, 1.0), 2.0),
            ("Top", 'AREA', (0.0, 0.0, 3.2), 60.0, (0.9, 0.9, 1.0), 3.0)):
        data = bpy.data.lights.new(name, kind)
        data.energy = energy
        data.color = colour
        data.size = size
        ob = bpy.data.objects.new(name, data)
        ob.location = loc
        ob.rotation_euler = (-(Vector((0, 0, 0.4)) - Vector(loc))).to_track_quat('Z', 'Y').to_euler()
        scene.collection.objects.link(ob)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    return scene, cam


def shoot(scene, cam, path, target, direction, distance, ortho=None, lens=55):
    d = Vector(direction).normalized()
    cam.data.type = 'ORTHO' if ortho else 'PERSP'
    if ortho:
        cam.data.ortho_scale = ortho
    cam.data.lens = lens
    cam.location = Vector(target) + d * distance
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def tris(ob):
    ob.data.calc_loop_triangles()
    return len(ob.data.loop_triangles)


def main():
    clear()
    os.makedirs(SOURCE, exist_ok=True)
    os.makedirs(REVIEW, exist_ok=True)
    os.makedirs(MODELS, exist_ok=True)
    scene, cam = setup_scene()
    mat = review_material()
    chests = []
    for name, maker in (("SupplyChest", build_supply), ("EmberChest", build_ember),
                        ("SealedChest", build_sealed), ("JewelerCache", build_jeweler)):
        body_b, lid_b, hinge_z, hinge_y = maker()
        body = body_b.object(name + "_Body")
        lid = lid_b.object(name + "_Lid")
        lid.location = (0, hinge_y, hinge_z)
        lid.parent = body
        body.hide_render = lid.hide_render = False
        placeholder = bpy.data.images.new(name + "_Placeholder", 4, 4)   # the bake replaces it
        review = textured_review_material(name, placeholder)
        image = texture_chest(name, body, lid, review)
        next(n for n in review.node_tree.nodes if n.type == "TEX_IMAGE").image = image
        bpy.data.images.remove(placeholder)
        chests.append((name, body, lid))
        bpy.context.view_layer.update()
        count = tris(body) + tris(lid)
        size = [max(v[i] for v in bounds(body, lid)) - min(v[i] for v in bounds(body, lid)) for i in range(3)]
        print("CHESTS %s tris=%d (body %d, lid %d) size=%.3f x %.3f x %.3f budget_ok=%s" % (
            name, count, tris(body), tris(lid), size[0], size[1], size[2], count <= BUDGET), flush=True)
        body.hide_render = True
        lid.hide_render = True

    for name, body, lid in chests:
        body.hide_render = lid.hide_render = False
        top = max(v[2] for v in bounds(body, lid))
        target = (0, 0, top * 0.48)
        span = max(max(v[0] for v in bounds(body, lid)) - min(v[0] for v in bounds(body, lid)), top) * 1.35
        shoot(scene, cam, os.path.join(REVIEW, name + "-1-ThreeQuarter.png"), target, (-0.85, -1.0, 0.55), span * 2.3)
        shoot(scene, cam, os.path.join(REVIEW, name + "-2-Front.png"), target, (0, -1, 0.0), 6, ortho=span)
        shoot(scene, cam, os.path.join(REVIEW, name + "-3-Side.png"), target, (1, 0, 0.0), 6, ortho=span)
        shoot(scene, cam, os.path.join(REVIEW, name + "-4-Back.png"), target, (0.0, 1, 0.0), 6, ortho=span)
        lid.rotation_euler.x = -math.radians(60)   # the game's open angle (owner, 1 Dec)
        bpy.context.view_layer.update()
        shoot(scene, cam, os.path.join(REVIEW, name + "-5-Open.png"), (0, 0, top * 0.55), (-0.7, -1.0, 0.95), span * 2.4)
        lid.rotation_euler.x = 0
        body.hide_render = lid.hide_render = True

    # all four side by side, closed, with a 1.8 m figure for scale
    offsets = {"SupplyChest": -2.05, "EmberChest": -0.75, "SealedChest": 0.75, "JewelerCache": 1.95}
    for name, body, lid in chests:
        body.location.x = offsets[name]
        body.hide_render = lid.hide_render = False
    bpy.context.view_layer.update()
    figure = Builder()
    figure.add(part_cyl(0.18, 1.55, 8), "iron_dk", (3.0, 0.1, 0.775))
    figure.add(part_ico(0.13, 1), "iron_dk", (3.0, 0.1, 1.67))
    fig = figure.object("ScaleFigure")
    fig.data.materials.append(mat)
    scene.render.resolution_x, scene.render.resolution_y = 1800, 900
    shoot(scene, cam, os.path.join(REVIEW, "Lineup.png"), (0.35, 0, 0.62), (-0.12, -1.0, 0.30), 9.8, lens=50)
    scene.render.resolution_x, scene.render.resolution_y = 1000, 1000
    bpy.data.objects.remove(fig, do_unlink=True)
    for name, body, lid in chests:
        body.location.x = 0
        body.hide_render = lid.hide_render = False

    # exports: one FBX per chest, Body with the Lid as its child
    for name, body, lid in chests:
        bpy.ops.object.select_all(action='DESELECT')
        body.select_set(True)
        lid.select_set(True)
        bpy.context.view_layer.objects.active = body
        bpy.ops.export_scene.fbx(filepath=os.path.join(MODELS, name + ".fbx"), use_selection=True, object_types={'MESH'},
                                 apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                                 mesh_smooth_type='FACE', colors_type='SRGB', use_mesh_modifiers=True,
                                 bake_space_transform=True, add_leaf_bones=False)
    for i, (name, body, lid) in enumerate(chests):
        body.location.x = (i - 1.5) * 1.8
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SOURCE, "LootChests.blend"))
    print("CHESTS done", SOURCE, flush=True)


def bounds(body, lid):
    pts = [body.matrix_world @ v.co for v in body.data.vertices]
    pts += [lid.matrix_world @ v.co for v in lid.data.vertices]
    return pts


main()
