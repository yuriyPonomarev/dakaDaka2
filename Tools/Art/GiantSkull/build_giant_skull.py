"""Giant hanging skull for the crypt mini-map's stepped-altar module (low-poly, faceted, vertex colours).

Run headless:  powershell -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/GiantSkull/build_giant_skull.py
Writes:        Assets/DakaDakaCryptDemo/Models/GiantSkull.fbx  (mesh, metres, flat normals, vertex colours)
               SourceArt/Original/GiantSkull/GiantSkull.blend
               Logs/acceptance/crypt-minimap/skull/*.png        (review renders)

Reference: SM_GiantSkull01 in the decoded LowPyramid module hangs ~12 m up from 12 hooks (collision ~12.7 x 5 x 5.9 m,
see Docs/Tasks/CRYPT_MINIMAP_REFERENCE_20261130.md). Ours is an original model with human skull proportions scaled
~33x: ~5 m wide, ~6 m long, ~6.3 m tall with the jaw hanging open. Front faces -Y in Blender (+Z in Unity after export).
Vertex colour alpha 0 = the demo shader's stone kind; ember pupils use kind 4 (alpha 0.4).
Never calls read_factory_settings (it wipes the user's extension wheels); the scene is cleared by hand.
"""
import math
import os
import random
import sys

import bpy
import bmesh
from mathutils import Vector, Matrix

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
FBX = os.path.join(ROOT, "Assets", "DakaDakaCryptDemo", "Models", "GiantSkull.fbx")
BLEND = os.path.join(ROOT, "SourceArt", "Original", "GiantSkull", "GiantSkull.blend")
REVIEW = os.path.join(ROOT, "Logs", "acceptance", "crypt-minimap", "skull")
rng = random.Random(20261130)

BONE = [(0.60, 0.58, 0.50), (0.56, 0.55, 0.48), (0.63, 0.61, 0.53), (0.53, 0.52, 0.46), (0.58, 0.56, 0.47)]
CREVICE = (0.16, 0.14, 0.12)
TOOTH = (0.70, 0.66, 0.52)
EMBER = (1.0, 0.55, 0.18)


def lin(c):
    """FBX export (colors_type SRGB) converts linear -> sRGB: store linear so Unity receives the palette value."""
    return ((c + 0.055) / 1.055) ** 2.4 if c > 0.04045 else c / 12.92


def clear():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images):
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


def ellipsoid(name, centre, radii, segments=16, rings=10, shape=None):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=rings, radius=1.0)
    for v in bm.verts:
        p = Vector((v.co.x * radii[0], v.co.y * radii[1], v.co.z * radii[2]))
        if shape:
            p = shape(p)
        v.co = p + Vector(centre)
    return mesh_object(name, bm)


def block(name, centre, size, rot=(0, 0, 0), taper=1.0):
    """Box; taper < 1 narrows its +Y end in X and Z."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        k = taper if v.co.y > 0 else 1.0
        v.co = Vector((v.co.x * size[0] * k, v.co.y * size[1], v.co.z * size[2] * (0.5 + 0.5 * k)))
    m = Matrix.Translation(Vector(centre)) @ (Matrix.Rotation(math.radians(rot[2]), 4, 'Z') @
                                              Matrix.Rotation(math.radians(rot[1]), 4, 'Y') @
                                              Matrix.Rotation(math.radians(rot[0]), 4, 'X'))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    return mesh_object(name, bm)


def frustum(name, y_front_top, y_front_bottom, y_back, z_top, z_bottom, half_w_top, half_w_bottom, back_scale=0.9):
    """Face mass: a solid whose front leans (top/bottom front y) and narrows from the top width to the bottom width."""
    bm = bmesh.new()
    v = []
    for (y_f, z, hw) in ((y_front_top, z_top, half_w_top), (y_front_bottom, z_bottom, half_w_bottom)):
        v.append([bm.verts.new((-hw, y_f, z)), bm.verts.new((hw, y_f, z)),
                  bm.verts.new((hw * back_scale, y_back, z)), bm.verts.new((-hw * back_scale, y_back, z))])
    top, bot = v
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    for i in range(4):
        j = (i + 1) % 4
        bm.faces.new((top[i], bot[i], bot[j], top[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return mesh_object(name, bm)


def bar(name, a, b, ra, rb, sides=6):
    """Faceted tapered prism from a to b."""
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    u = d.cross(Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))).normalized()
    w = d.cross(u)
    bm = bmesh.new()
    ring_a, ring_b = [], []
    for i in range(sides):
        t = 2 * math.pi * (i + 0.5) / sides
        o = u * math.cos(t) + w * math.sin(t)
        ring_a.append(bm.verts.new(a + o * ra))
        ring_b.append(bm.verts.new(b + o * rb))
    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((ring_a[i], ring_a[j], ring_b[j], ring_b[i]))
    bm.faces.new(list(reversed(ring_a)))
    bm.faces.new(ring_b)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return mesh_object(name, bm)


def prism_y(name, centre, half_w, half_h, depth, sides=8, squash=1.0, pointed=False):
    """Prism along +Y starting at centre.y (the cutter for an orbit or the nasal opening)."""
    bm = bmesh.new()
    front, back = [], []
    for i in range(sides):
        t = 2 * math.pi * i / sides + math.pi / 2
        x, z = math.cos(t) * half_w, math.sin(t) * half_h * squash
        if pointed and z > 0:
            x *= 0.35  # pear shape: narrow at the top
        front.append(bm.verts.new((centre[0] + x, centre[1], centre[2] + z)))
        back.append(bm.verts.new((centre[0] + x * 0.75, centre[1] + depth, centre[2] + z * 0.75)))
    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((front[i], front[j], back[j], back[i]))
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return mesh_object(name, bm)


def boolean(target, cutter, op):
    mod = target.modifiers.new("b", 'BOOLEAN')
    mod.operation = op
    mod.solver = 'EXACT'
    mod.object = cutter
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(cutter, do_unlink=True)


def apply_mod(ob, mod):
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=mod.name)


def organic(ob, voxel, smooth_factor, smooth_iterations, target_tris):
    """Round a boolean blockout: voxel remesh, smooth, then decimate to a low-poly budget (faces stay flat)."""
    r = ob.modifiers.new("Remesh", 'REMESH')
    r.mode, r.voxel_size = 'VOXEL', voxel
    apply_mod(ob, r)
    s = ob.modifiers.new("Smooth", 'SMOOTH')
    s.factor, s.iterations = smooth_factor, smooth_iterations
    apply_mod(ob, s)
    ob.data.calc_loop_triangles()
    d = ob.modifiers.new("Decimate", 'DECIMATE')
    d.ratio = min(1.0, target_tris / max(1, len(ob.data.loop_triangles)))
    apply_mod(ob, d)


def rounded(ob, width):
    """Two-segment bevel on all edges: a rounded little block (teeth)."""
    b = ob.modifiers.new("Round", 'BEVEL')
    b.width, b.segments = width, 2
    apply_mod(ob, b)


def cranium_shape(p):
    # flatten the temples, push the occiput back and down, slope the forehead
    if abs(p.x) > 1.9 and p.z < 0.6:
        p.x = math.copysign(1.9 + (abs(p.x) - 1.9) * 0.45, p.x)
    if p.y > 1.2:
        p.z -= (p.y - 1.2) * 0.25
    if p.y < -1.6 and p.z > 0.4:
        p.y += (p.z - 0.4) * 0.35
    return p


def build():
    clear()
    # the forehead comes down to the brow ridge instead of sitting on the face like a cap
    skull = ellipsoid("Cranium", (0, 0.3, 0.72), (2.5, 2.95, 2.45), 20, 12, cranium_shape)
    parts = [
        # face: broad at the orbits, narrowing to the upper jaw, its front leaning back toward the mouth
        frustum("FaceMass", -2.45, -2.2, -0.6, 0.7, -1.45, 1.95, 1.2),
        # brow ridge: a low bar that the forehead runs into, not a cap brim (rot z 180: the taper narrows its front)
        block("Brow", (0, -2.3, 0.8), (3.6, 0.5, 0.36), (8, 0, 180), 0.8),
        bar("ZygomaL", (1.6, -1.95, -0.5), (2.12, -0.35, -0.45), 0.22, 0.17),
        bar("ZygomaR", (-1.6, -1.95, -0.5), (-2.12, -0.35, -0.45), 0.22, 0.17),
        block("CheekL", (1.42, -2.05, -0.55), (0.8, 0.7, 0.75), (0, 0, 160), 0.8),
        block("CheekR", (-1.42, -2.05, -0.55), (0.8, 0.7, 0.75), (0, 0, -160), 0.8),
        # temporal bone low on each side, where the jaw hinges
        block("TemporalL", (1.95, -0.45, -0.85), (0.6, 1.0, 0.9), (0, 0, 0), 0.85),
        block("TemporalR", (-1.95, -0.45, -0.85), (0.6, 1.0, 0.9), (0, 0, 0), 0.85),
        block("Maxilla", (0, -1.9, -1.72), (1.95, 1.4, 0.68), (-12, 0, 180), 0.72),
    ]
    for p in parts:
        boolean(skull, p, 'UNION')
    # orbits (rounded squares, tilted out), nasal opening (pear)
    for s in (1, -1):
        orbit = prism_y("Orbit", (s * 0.98, -3.3, 0.08), 0.8, 0.74, 2.0, 8)
        orbit.data.transform(Matrix.Translation(Vector((s * 0.98, -3.3, 0.08))) @ Matrix.Rotation(math.radians(-s * 10), 4, 'Z')
                             @ Matrix.Translation(Vector((-s * 0.98, 3.3, -0.08))))
        boolean(skull, orbit, 'DIFFERENCE')
    boolean(skull, prism_y("Nasal", (0, -3.3, -0.92), 0.38, 0.58, 1.8, 7, 1.0, True), 'DIFFERENCE')
    # Owner (30 Nov): "too angular - round its forms". The boolean blockout is re-skinned: voxel remesh, smoothing,
    # then decimation back to a low-poly budget, so the silhouette is round while the faces stay flat-shaded facets.
    organic(skull, 0.11, 0.8, 14, 3200)
    # hewn, slightly irregular facets
    for v in skull.data.vertices:
        v.co += Vector((rng.uniform(-0.01, 0.01), rng.uniform(-0.01, 0.01), rng.uniform(-0.01, 0.01)))
    skull.name = "GiantSkull"

    pieces = [skull]
    # Owner (30 Nov): half the teeth are gone, in a random (seeded, so repeatable) order.
    teeth_rng = random.Random(7331)
    upper_kept = set(teeth_rng.sample(range(8), 4))
    lower_kept = set(teeth_rng.sample(range(7), 4))
    # upper teeth along the front arc of the maxilla (rounded crowns)
    for i in range(8):
        if i not in upper_kept:
            continue
        a = math.radians(-52 + i * 104 / 7)
        x, y = math.sin(a) * 1.0, -2.5 + (1 - math.cos(a)) * 0.9
        # sockets sit 0.15 m into the maxilla, which the smoothing pulled up
        t = block("ToothU%d" % i, (x, y + 0.05, -2.1), (0.22, 0.24, 0.5), (0, 0, math.degrees(a)), 0.8)
        rounded(t, 0.06)
        pieces.append(t)
    # lower jaw: one bone (chin, bodies, rami, coronoids) re-skinned like the skull, hanging open ~14 degrees
    jaw = block("Chin", (0, -2.0, -3.1), (1.5, 0.7, 0.8), (6, 0, 180), 0.75)
    for s in (1, -1):
        boolean(jaw, bar("Body%s" % s, (s * 0.7, -2.05, -3.0), (s * 1.6, -0.6, -2.85), 0.32, 0.27, 8), 'UNION')
        boolean(jaw, bar("Ramus%s" % s, (s * 1.62, -0.6, -2.95), (s * 1.8, -0.4, -1.25), 0.3, 0.22, 8), 'UNION')
        boolean(jaw, block("Coronoid%s" % s, (s * 1.6, -0.95, -1.75), (0.2, 0.42, 0.75), (-20, 0, 0), 0.6), 'UNION')
    organic(jaw, 0.13, 1.0, 30, 1000)
    jaw.name = "Mandible"
    lower = [jaw]
    for i in range(7):
        if i not in lower_kept:
            continue
        a = math.radians(-45 + i * 90 / 6)
        x, y = math.sin(a) * 0.85, -2.25 + (1 - math.cos(a)) * 0.85
        t = block("ToothL%d" % i, (x, y, -2.6), (0.2, 0.22, 0.4), (0, 0, math.degrees(a)), 0.8)
        rounded(t, 0.05)
        lower.append(t)
    hinge = Matrix.Translation(Vector((0, -0.4, -1.5))) @ Matrix.Rotation(math.radians(14), 4, 'X') @ Matrix.Translation(Vector((0, 0.4, 1.5)))
    for ob in lower:
        ob.data.transform(hinge)
    pieces += lower
    # ember pupils deep in the sockets
    for s in (1, -1):
        pieces.append(ellipsoid("Ember%s" % s, (s * 0.92, -1.75, 0.0), (0.22, 0.18, 0.22), 6, 4))

    # colours per face, then join
    for ob in pieces:
        me = ob.data
        if "Col" not in me.color_attributes:
            me.color_attributes.new("Col", 'FLOAT_COLOR', 'CORNER')
        col = me.color_attributes["Col"]
        for poly in me.polygons:
            c = poly.center
            if ob.name.startswith("Ember"):
                rgb, kind = EMBER, 4
            elif ob.name.startswith("Tooth"):
                k = rng.uniform(0.9, 1.05)
                rgb, kind = tuple(v * k for v in TOOTH), 0
            else:
                rgb, kind = rng.choice(BONE), 0
                k = rng.uniform(0.93, 1.06)
                rgb = tuple(v * k for v in rgb)
                # recessed faces (inside the orbits and nose, facing away from the viewer) go dark
                inner = (poly.normal.y > 0.25 and c.y < -1.2) or (c.y > -2.6 and c.y < -1.0 and (
                    (abs(abs(c.x) - 0.95) < 0.7 and abs(c.z - 0.05) < 0.65) or (abs(c.x) < 0.4 and abs(c.z + 0.95) < 0.6)))
                if inner:
                    rgb = CREVICE
                elif poly.normal.z < -0.6:
                    rgb = tuple(v * 0.72 for v in rgb)  # undersides read as old, dirty bone
            for li in poly.loop_indices:
                col.data[li].color = (lin(rgb[0]), lin(rgb[1]), lin(rgb[2]), kind / 10.0)
        for poly in me.polygons:
            poly.use_smooth = False

    bpy.ops.object.select_all(action='DESELECT')
    for ob in pieces:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = skull
    bpy.ops.object.join()
    skull.data.color_attributes.active_color = skull.data.color_attributes["Col"]
    skull.data.color_attributes.render_color_index = skull.data.color_attributes.active_color_index
    # a few cracks across the crown
    bm = bmesh.new()
    bm.from_mesh(skull.data)
    bmesh.ops.dissolve_degenerate(bm, dist=0.002, edges=bm.edges)
    bm.to_mesh(skull.data)
    bm.free()
    return skull


def review(skull):
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    eevee = next((e for e in engines if "EEVEE" in e), engines[0])
    try:
        scene.render.engine = eevee
    except TypeError as err:
        print("engine", err)
    # review material: the vertex colours as base colour (Unity uses its own demo material)
    mat = bpy.data.materials.new("SkullReview")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    attr = nodes.new("ShaderNodeVertexColor")
    attr.layer_name = "Col"
    mat.node_tree.links.new(attr.outputs[0], bsdf.inputs[0])
    bsdf.inputs["Roughness"].default_value = 0.85
    skull.data.materials.clear()
    skull.data.materials.append(mat)
    for name, rot, energy in (("Key", (math.radians(55), 0, math.radians(-35)), 4.0), ("Fill", (math.radians(70), 0, math.radians(140)), 1.2)):
        light = bpy.data.objects.new(name, bpy.data.lights.new(name, 'SUN'))
        light.data.energy = energy
        light.rotation_euler = rot
        scene.collection.objects.link(light)
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("w") if not bpy.data.worlds else bpy.data.worlds[0]
    world.color = (0.22, 0.22, 0.24)
    scene.world = world
    scene.view_settings.view_transform = 'Standard'
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.lens = 50
    os.makedirs(REVIEW, exist_ok=True)
    for name, direction in (("front", (0, -1, 0.05)), ("three_quarter", (0.75, -0.8, 0.25)), ("side", (1, 0, 0.05)),
                            ("below", (0.35, -0.6, -0.7)), ("top", (0.05, 0.2, 1))):
        d = Vector(direction).normalized()
        cam.location = d * 18.0 + Vector((0, -0.2, -0.5))
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(REVIEW, "skull-%s.png" % name)
        bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)
    for name in ("Key", "Fill"):
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    skull.data.materials.clear()


def export(skull):
    os.makedirs(os.path.dirname(FBX), exist_ok=True)
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    skull.select_set(True)
    bpy.context.view_layer.objects.active = skull
    bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, object_types={'MESH'}, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                             mesh_smooth_type='FACE', colors_type='SRGB', use_mesh_modifiers=True,
                             bake_space_transform=True, add_leaf_bones=False)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)


skull = build()
me = skull.data
me.calc_loop_triangles()
dims = skull.dimensions
print("GIANT_SKULL tris=%d verts=%d size=%.2f x %.2f x %.2f" % (len(me.loop_triangles), len(me.vertices), dims.x, dims.y, dims.z))
review(skull)
export(skull)
print("GIANT_SKULL wrote", FBX)
