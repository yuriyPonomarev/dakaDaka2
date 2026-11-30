"""Crypt mini-map live RAT: three low-poly meshes (Idle, RunA, RunB), one joined mesh each.

Run headless:  powershell -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/Vignettes/rat.py
Writes:        Assets/DakaDakaCryptDemo/Models/Vignettes/Rat_Idle.fbx, Rat_RunA.fbx, Rat_RunB.fbx,
               SourceArt/Original/Vignettes/Rat.blend, Logs/acceptance/crypt-minimap/vignettes/Rat_*.png
Blender frame: origin on the floor under the body centre; the NOSE points to Blender -Y (= Unity +Z after export), up = +Z.
Built in a local frame with the nose on +X, then rotated -90 deg about Z.
Colours: sRGB palette LINEARISED (lin) in the FLOAT_COLOR corner attribute "Col"; alpha = kind / 10 (fur 0, pink skin 6).
Run A = extended gallop phase, Run B = gathered phase; head and tail root are identical in all three poses.
"""
import math
import os
import random

import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "DakaDakaCryptDemo", "Models", "Vignettes")
SRC = os.path.join(ROOT, "SourceArt", "Original", "Vignettes")
REVIEW = os.path.join(ROOT, "Logs", "acceptance", "crypt-minimap", "vignettes")

FUR = [(82, 72, 64), (70, 62, 56)]
BELLY = [(110, 98, 86)]
PINK = [(150, 112, 104)]
EYE = [(22, 20, 18)]


def lin(c):
    c = c / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


# ---------------------------------------------------------------- primitives
def absorb(bm, t, M):
    vm = {v: bm.verts.new(M @ v.co) for v in t.verts}
    fs = [bm.faces.new([vm[v] for v in f.verts]) for f in t.faces]
    t.free()
    bmesh.ops.recalc_face_normals(bm, faces=fs)


def ball(bm, c, radii, u=5, v=3, rot=(0, 0, 0)):
    t = bmesh.new()
    bmesh.ops.create_uvsphere(t, u_segments=u, v_segments=v, radius=1.0)
    for vt in t.verts:
        p = vt.co
        vt.co = Vector((p.x * radii[0], p.y * radii[1], p.z * radii[2]))
    M = Matrix.Translation(Vector(c)) @ Euler([math.radians(a) for a in rot], 'XYZ').to_matrix().to_4x4()
    absorb(bm, t, M)


def ring_dir(p, d, r, sides, ph=0.5):
    d = Vector(d).normalized()
    ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
    u = d.cross(ref).normalized()
    w = d.cross(u)
    return [Vector(p) + u * math.cos(2 * math.pi * (i + ph) / sides) * r + w * math.sin(2 * math.pi * (i + ph) / sides) * r
            for i in range(sides)]


def ring_x(x, zc, ry, rz, sides=6):
    """Cross-section perpendicular to the spine (+X): vertices at +-Y, flat top and bottom faces."""
    return [Vector((x, ry * math.cos(2 * math.pi * i / sides), zc + rz * math.sin(2 * math.pi * i / sides))) for i in range(sides)]


def loft(bm, rings):
    vs = [[bm.verts.new(r)] if isinstance(r, Vector) else [bm.verts.new(p) for p in r] for r in rings]
    fs = []
    for a, b in zip(vs, vs[1:]):
        if len(a) == 1:
            n = len(b)
            fs += [bm.faces.new((a[0], b[(i + 1) % n], b[i])) for i in range(n)]
        elif len(b) == 1:
            n = len(a)
            fs += [bm.faces.new((a[i], a[(i + 1) % n], b[0])) for i in range(n)]
        else:
            n = len(a)
            fs += [bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i])) for i in range(n)]
    for v in (vs[0], vs[-1]):
        if len(v) > 2:
            fs.append(bm.faces.new(v))
    bmesh.ops.recalc_face_normals(bm, faces=fs)


def limb(bm, pts, radii, sides=4, tip=False):
    pts = [Vector(p) for p in pts]
    rings = [ring_dir(p, pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)], radii[i], sides) for i, p in enumerate(pts)]
    if tip:
        rings.append(pts[-1] + (pts[-1] - pts[-2]).normalized() * radii[-1] * 0.8)
    loft(bm, rings)


# ---------------------------------------------------------------- pose data (local frame: nose +X, left/right = Y, up = Z)
HEAD = [(0.066, 0.038, 0.0170, 0.0175), (0.082, 0.036, 0.0155, 0.0160), (0.098, 0.031, 0.0090, 0.0100), (0.108, 0.027, 0.0035, 0.0040)]
HEAD_I = [(0.066, 0.031, 0.0170, 0.0175), (0.082, 0.026, 0.0155, 0.0160), (0.098, 0.0185, 0.0090, 0.0100), (0.108, 0.0150, 0.0035, 0.0040)]
POLE_RUMP = (-0.100, 0.034)


def pose(name):
    """Returns dict: spine rings, head rings, snout pole z, legs (fore, hind chains), tail points."""
    P = {}
    rump = [(-0.088, 0.036, 0.0145, 0.0185)]
    if name == "Idle":
        P["spine"] = rump + [(-0.060, 0.038, 0.0270, 0.0270), (-0.020, 0.037, 0.0260, 0.0260), (0.020, 0.037, 0.0260, 0.0260),
                             (0.046, 0.036, 0.0205, 0.0225)]
        P["head"] = HEAD_I
        P["fore"] = [((0.034, 0.021, 0.038), (0.026, 0.024, 0.021), (0.038, 0.022, 0.0075), (0.044, 0.022, 0.0035))]
        P["hind"] = [((-0.058, 0.026, 0.040), (-0.040, 0.031, 0.021), (-0.064, 0.027, 0.0085), (-0.050, 0.026, 0.0035))]
        P["foot_x"] = (0.049, -0.052)
        P["tail"] = [(-0.097, 0.0, 0.034), (-0.124, 0.004, 0.014), (-0.153, 0.016, 0.006), (-0.180, 0.035, 0.0038),
                     (-0.199, 0.060, 0.0032), (-0.200, 0.088, 0.0028), (-0.191, 0.112, 0.0026)]
    elif name == "RunA":
        P["spine"] = rump + [(-0.060, 0.033, 0.0240, 0.0225), (-0.020, 0.030, 0.0215, 0.0200), (0.020, 0.032, 0.0215, 0.0210),
                             (0.046, 0.036, 0.0185, 0.0200)]
        P["head"] = HEAD
        P["fore"] = [((0.032, 0.019, 0.031), (0.052, 0.022, 0.019), (0.070, 0.021, 0.008), (0.082, 0.021, 0.0035))]
        P["hind"] = [((-0.056, 0.025, 0.030), (-0.078, 0.029, 0.019), (-0.105, 0.026, 0.009), (-0.116, 0.025, 0.0035))]
        P["foot_x"] = (0.087, -0.110)
        P["tail"] = [(-0.097, 0.0, 0.034), (-0.126, 0.0, 0.038), (-0.156, 0.004, 0.042), (-0.186, 0.002, 0.045),
                     (-0.216, -0.003, 0.048), (-0.246, -0.004, 0.050), (-0.274, 0.0, 0.052)]
    else:  # RunB
        P["spine"] = rump + [(-0.060, 0.050, 0.0265, 0.0245), (-0.020, 0.056, 0.0260, 0.0240), (0.020, 0.051, 0.0250, 0.0235),
                             (0.046, 0.043, 0.0200, 0.0215)]
        P["head"] = HEAD
        P["fore"] = [((0.026, 0.021, 0.040), (0.012, 0.024, 0.023), (0.020, 0.022, 0.009), (0.026, 0.022, 0.0035))]
        P["hind"] = [((-0.046, 0.026, 0.047), (-0.016, 0.031, 0.031), (-0.040, 0.028, 0.012), (-0.026, 0.027, 0.0035))]
        P["foot_x"] = (0.031, -0.022)
        P["tail"] = [(-0.097, 0.0, 0.034), (-0.124, 0.001, 0.041), (-0.152, -0.003, 0.043), (-0.180, -0.004, 0.040),
                     (-0.208, 0.0, 0.035), (-0.235, 0.005, 0.030), (-0.260, 0.010, 0.028)]
    return P


class Model:
    def __init__(self, name, seed):
        self.name = name
        self.rng = random.Random(seed)
        self.parts = []

    def add(self, bm, pal, kind=0, fn=None, vary=(0.93, 1.06), dark=True):
        bm.normal_update()
        layer = bm.loops.layers.float_color.get("Col") or bm.loops.layers.float_color.new("Col")
        for f in bm.faces:
            n = f.normal
            base = (fn(f.calc_center_median(), n) if fn else None) or self.rng.choice(pal)
            k = self.rng.uniform(*vary)
            if dark and n.z < -0.4:
                k *= 0.7
            rgb = [min(1.0, lin(min(255.0, ch * k))) for ch in base]
            for lp in f.loops:
                lp[layer] = (rgb[0], rgb[1], rgb[2], kind / 10.0)
        self.parts.append(bm)

    def finish(self):
        total = bmesh.new()
        for bm in self.parts:
            me = bpy.data.meshes.new("tmp")
            bm.to_mesh(me)
            total.from_mesh(me)
            bpy.data.meshes.remove(me)
            bm.free()
        me = bpy.data.meshes.new(self.name)
        total.to_mesh(me)
        total.free()
        # nose +X -> Blender -Y; then rest the lowest vertex on z = 0
        me.transform(Matrix.Rotation(-math.pi / 2, 4, 'Z'))
        zmin = min(v.co.z for v in me.vertices)
        me.transform(Matrix.Translation((0, 0, -zmin)))
        for p in me.polygons:
            p.use_smooth = False
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        me.color_attributes.active_color = me.color_attributes["Col"]
        me.color_attributes.render_color_index = me.color_attributes.active_color_index
        return ob


def build_rat(name):
    P = pose(name)
    m = Model("Rat_" + name, 20261202)
    spine = P["spine"]
    head = P["head"]
    snout_z = head[-1][1]
    rings = [Vector((POLE_RUMP[0], 0, POLE_RUMP[1]))]
    for x, zc, ry, rz in spine + head:
        rings.append(ring_x(x, zc, ry, rz))
    rings.append(Vector((0.1125, 0, snout_z - 0.0004)))
    bm = bmesh.new()
    loft(bm, rings)
    m.add(bm, FUR, 0, fn=lambda c, n: BELLY[0] if n.z < -0.35 and -0.085 < c.x < 0.05 else None, dark=False)

    fur = bmesh.new()
    pink = bmesh.new()
    for sgn in (-1, 1):
        for chain in P["fore"]:
            pts = [(x, sgn * y, z) for x, y, z in chain]
            limb(fur, pts, (0.0085, 0.0058, 0.0036, 0.0030))
            ball(pink, (pts[-1][0] + 0.003, pts[-1][1], 0.0035), (0.0085, 0.0058, 0.0035), 4, 2)
        for chain in P["hind"]:
            pts = [(x, sgn * y, z) for x, y, z in chain]
            limb(fur, pts, (0.0120, 0.0075, 0.0045, 0.0034))
            ball(pink, (pts[-1][0] - 0.0035, pts[-1][1], 0.0035), (0.0135, 0.0052, 0.0035), 4, 2)
        hx, hy, hz = P["hind"][0][0]
        ball(fur, (hx + 0.001, sgn * (hy - 0.001), hz - 0.002), (0.021, 0.0105, 0.016), 6, 3)
    m.add(fur, FUR, 0, dark=False)

    # ears: thin round discs on the back of the skull; nose; tail
    hx, hz, hry, hrz = head[0]
    for sgn in (-1, 1):
        ball(pink, (hx - 0.004, sgn * (hry * 0.78), hz + hrz * 0.75 + 0.006), (0.0105, 0.0022, 0.0125), 6, 2, rot=(-sgn * 50, 0, 0))
    ball(pink, (0.1115, 0, snout_z), (0.0042, 0.0040, 0.0036), 4, 2)
    tail = [Vector(p) for p in P["tail"]]
    rad = (0.0058, 0.0048, 0.0040, 0.0032, 0.0024, 0.0018, 0.0012)
    tail_ring = [ring_dir(p, tail[min(i + 1, len(tail) - 1)] - tail[max(i - 1, 0)], rad[i], 4) for i, p in enumerate(tail)]
    # keep the tail on the floor in the idle pose (centre z = radius)
    loft(pink, tail_ring)
    m.add(pink, PINK, 6, dark=False)

    eyes = bmesh.new()
    ex, ez, ery, erz = head[1]
    for sgn in (-1, 1):
        ball(eyes, (ex + 0.002, sgn * (ery * 0.93), ez + erz * 0.35), (0.0042, 0.0022, 0.0040), 4, 2)
    m.add(eyes, EYE, 0, dark=False)
    return m.finish()


# ---------------------------------------------------------------- review + export
def mk_material(name, layer="Col"):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    attr = nodes.new("ShaderNodeVertexColor")
    attr.layer_name = layer
    mat.node_tree.links.new(attr.outputs[0], bsdf.inputs[0])
    bsdf.inputs["Roughness"].default_value = 0.85
    return mat


def review_setup(floor_r=4.0):
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = next((e for e in engines if "EEVEE" in e), engines[0])
    fm = bpy.data.materials.new("Floor")
    fm.use_nodes = True
    fb = next(n for n in fm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    fb.inputs[0].default_value = (0.08, 0.075, 0.07, 1)
    fb.inputs["Roughness"].default_value = 1.0
    bpy.ops.mesh.primitive_plane_add(size=floor_r * 2, location=(0, 0, 0))
    floor = bpy.context.active_object
    floor.data.materials.append(fm)
    for name, rot, energy in (("Key", (math.radians(55), 0, math.radians(-35)), 4.0), ("Fill", (math.radians(70), 0, math.radians(140)), 1.2)):
        light = bpy.data.objects.new(name, bpy.data.lights.new(name, 'SUN'))
        light.data.energy = energy
        light.rotation_euler = rot
        scene.collection.objects.link(light)
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    world = bpy.data.worlds.new("w") if not bpy.data.worlds else bpy.data.worlds[0]
    world.color = (0.22, 0.22, 0.24)
    scene.world = world
    scene.view_settings.view_transform = 'Standard'
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.lens = 50
    os.makedirs(REVIEW, exist_ok=True)
    return cam, floor


def shoot(cam, name, direction, target, dist, ortho=None, res=None, lens=50):
    scene = bpy.context.scene
    d = Vector(direction).normalized()
    cam.data.lens = lens
    if ortho:
        cam.data.type = 'ORTHO'
        cam.data.ortho_scale = ortho
    else:
        cam.data.type = 'PERSP'
    if res:
        scene.render.resolution_x, scene.render.resolution_y = res
    else:
        scene.render.resolution_x, scene.render.resolution_y = 900, 900
    cam.location = Vector(target) + d * dist
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(REVIEW, name + ".png")
    bpy.ops.render.render(write_still=True)


def stats(ob):
    me = ob.data
    me.calc_loop_triangles()
    xs = [v.co for v in me.vertices]
    lo = Vector((min(v.x for v in xs), min(v.y for v in xs), min(v.z for v in xs)))
    hi = Vector((max(v.x for v in xs), max(v.y for v in xs), max(v.z for v in xs)))
    print("%s tris=%d bbox(Blender, nose=-Y) min=(%.4f %.4f %.4f) max=(%.4f %.4f %.4f) size=(%.3f %.3f %.3f)" % (
        ob.name, len(me.loop_triangles), *lo, *hi, *(hi - lo)))
    return len(me.loop_triangles)


def export(ob):
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, ob.name + ".fbx"), use_selection=True, object_types={'MESH'}, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             colors_type='SRGB', use_mesh_modifiers=True, bake_space_transform=True, add_leaf_bones=False)


def clear():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)


if __name__ == "__main__":
    clear()
    rats = {n: build_rat(n) for n in ("Idle", "RunA", "RunB")}
    for ob in rats.values():
        assert stats(ob) <= 450
        export(ob)
    os.makedirs(SRC, exist_ok=True)
    mat = mk_material("Review")
    for ob in rats.values():
        ob.data.materials.append(mat)
    cam, floor = review_setup()
    for n, ob in rats.items():
        ob.location = (0, 0, 0)
        for o in rats.values():
            o.hide_render = o is not ob
        shoot(cam, "Rat_%s-side" % n, (1, 0, 0.04), (0, 0, 0.04), 0.7, lens=70)
        shoot(cam, "Rat_%s-three_quarter" % n, (0.7, -0.8, 0.45), (0, 0, 0.03), 0.65, lens=70)
        shoot(cam, "Rat_%s-top" % n, (0.001, -0.02, 1), (-0.02, 0, 0), 0.7, lens=70)
        shoot(cam, "Rat_%s-distance_4m" % n, (3.0, -2.6, 1.0), (0, 0, 0.03), 4.0, lens=120, res=(700, 450))
    # rows: Idle / RunA / RunB at the same scale, exact side view (orthographic), spaced along the facing axis
    for o in rats.values():
        o.hide_render = False
    for i, (n, o) in enumerate(rats.items()):
        o.location = (0, (i - 1) * 0.40, 0)
    shoot(cam, "Rat_row_side", (1, 0, 0), (0, 0, 0.05), 3.0, ortho=1.35, res=(1400, 360))
    shoot(cam, "Rat_row_three_quarter", (0.9, -0.8, 0.55), (0, 0, 0.03), 1.6, res=(1400, 600), lens=60)
    for i, o in enumerate(rats.values()):
        o.location = ((i - 1) * 0.12, 0, 0)
    shoot(cam, "Rat_row_top", (0.001, -0.02, 1), (0, 0.03, 0), 3.0, ortho=0.5, res=(900, 700))
    for i, o in enumerate(rats.values()):
        o.location = (0, (i - 1) * 0.40, 0)
    # run phases only, bigger
    rats["Idle"].hide_render = True
    rats["RunA"].location = (0, -0.17, 0)
    rats["RunB"].location = (0, 0.17, 0)
    shoot(cam, "Rat_runAB_side", (1, 0, 0), (0, 0, 0.05), 3.0, ortho=0.8, res=(1400, 640))
    rats["Idle"].hide_render = False
    for o in rats.values():
        o.data.materials.clear()
        o.location = (0, 0, 0)
    for i, o in enumerate(rats.values()):
        o.location = (i * 0.5, 0, 0)
    for obj in (cam, floor, bpy.data.objects["Key"], bpy.data.objects["Fill"]):
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SRC, "Rat.blend"))
