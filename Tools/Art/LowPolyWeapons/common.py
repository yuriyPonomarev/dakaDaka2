"""Shared Blender side of the low-poly weapons: scene clearing, the review studio and shots, contact sheets, and a preview
material that imitates DakaDaka/Low Poly Character (vertex colour stored sRGB-encoded, surface kind in alpha, flat
facets, the shader's grain cells on metal, wood and leather).

Never calls read_factory_settings (it wipes the user's Blender extensions).
"""
import math
import os
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
sys.path.insert(0, str(ROOT / "Tools/Art/LowPolyPlayers"))

COLOR = "Col"


def clear_objects():
    for o in list(bpy.data.objects):
        if o.type in ("MESH", "EMPTY") and o.name not in ("LightPivot",):
            bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for d in list(coll):
            if d.users == 0:
                try:
                    coll.remove(d)
                except Exception:
                    pass


def clear():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images):
        for d in list(coll):
            try:
                coll.remove(d)
            except Exception:
                pass
    for c in list(bpy.data.collections):
        bpy.data.collections.remove(c)


def studio(scene, background=(0.16, 0.16, 0.17)):
    try:
        scene.render.engine = "BLENDER_EEVEE"
    except TypeError:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("Grey")
    scene.world = world
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (*background, 1)
    bg.inputs["Strength"].default_value = 1.3
    rigs = []
    for name, rot, energy, color in (("Key", (50, 0, 35), 4.6, (1.0, 0.95, 0.88)), ("Fill", (65, 0, -70), 1.4, (0.85, 0.92, 1.0)),
                                     ("Rim", (60, 0, 170), 2.0, (1.0, 0.97, 0.92))):
        d = bpy.data.lights.new(name, "SUN")
        d.energy = energy
        d.color = color
        d.angle = math.radians(8)
        o = bpy.data.objects.new(name, d)
        o.rotation_euler = tuple(math.radians(a) for a in rot)
        scene.collection.objects.link(o)
        rigs.append(o)
    piv = bpy.data.objects.new("LightPivot", None)
    scene.collection.objects.link(piv)
    for o in rigs:
        o.parent = piv
    cd = bpy.data.cameras.new("ReviewCam")
    cd.type = "ORTHO"
    cam = bpy.data.objects.new("ReviewCam", cd)
    scene.collection.objects.link(cam)
    scene.camera = cam
    return cam, piv


def shot(scene, cam, piv, path, azimuth, target, scale, size, elev=6.0):
    """Orthographic view from `azimuth` degrees (0 = from -Y looking at +Y... the flat face side), lights turning with it."""
    a, e = math.radians(azimuth), math.radians(elev)
    t = Vector(target)
    cam.location = t + Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))) * 6.0
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.ortho_scale = scale
    cam.data.clip_end = 20
    piv.rotation_euler = (0, 0, a)
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


def load_px(path):
    img = bpy.data.images.load(str(path))
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    return px.reshape(h, w, 4)


def save_px(px, path):
    h, w, _ = px.shape
    img = bpy.data.images.new("sheet", w, h, alpha=False)
    img.pixels.foreach_set(px.astype(np.float32).ravel())
    img.filepath_raw = str(path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def _pad(px, rows, cols, colour):
    h, w, c = px.shape
    out = np.empty((h + rows, w + cols, c), dtype=np.float32)
    out[:] = colour
    out[rows:, :w] = px
    return out


def sheet(paths, out, rows=1, keep=False, pad=None):
    tiles = [load_px(p) for p in paths]
    if pad is None:
        pad = tiles[0][-1, 0]
    pad = np.asarray(pad, dtype=np.float32)
    hmax = max(t.shape[0] for t in tiles)
    tiles = [_pad(t, hmax - t.shape[0], 0, pad) for t in tiles]
    per = int(math.ceil(len(tiles) / rows))
    lines = [np.concatenate(tiles[r * per:(r + 1) * per], axis=1) for r in range(rows)]
    width = max(l.shape[1] for l in lines)
    lines = [_pad(l, 0, width - l.shape[1], pad) for l in lines]
    save_px(np.concatenate(list(reversed(lines)), axis=0), out)     # image rows run bottom-up
    if not keep:
        for p in paths:
            try:
                os.remove(p)
            except OSError:
                pass


# ------------------------------------------------------------------ the shader imitation

def _cells(nt, coord, scale):
    """hash(floor(coord * scale)) in 0..1, as lpHash in the shader (a white noise of the cell index)."""
    mul = nt.nodes.new("ShaderNodeVectorMath")
    mul.operation = "MULTIPLY"
    mul.inputs[1].default_value = (scale, scale, scale) if isinstance(scale, (int, float)) else scale
    nt.links.new(coord, mul.inputs[0])
    fl = nt.nodes.new("ShaderNodeVectorMath")
    fl.operation = "FLOOR"
    nt.links.new(mul.outputs[0], fl.inputs[0])
    wn = nt.nodes.new("ShaderNodeTexWhiteNoise")
    wn.noise_dimensions = "3D"
    nt.links.new(fl.outputs[0], wn.inputs["Vector"])
    return wn.outputs["Value"]


def _math(nt, op, a, b=None, value=None):
    n = nt.nodes.new("ShaderNodeMath")
    n.operation = op
    for i, x in enumerate((a, b)):
        if x is None:
            continue
        if isinstance(x, (int, float)):
            n.inputs[i].default_value = x
        else:
            nt.links.new(x, n.inputs[i])
    return n.outputs[0]


def _grain(nt, coord, base, c1, s1, c2, s2):
    """base + c1*hash(floor(coord*s1)) + c2*hash(floor(coord*s2))"""
    a = _math(nt, "MULTIPLY", _cells(nt, coord, s1), c1)
    b = _math(nt, "MULTIPLY", _cells(nt, coord, s2), c2)
    return _math(nt, "ADD", _math(nt, "ADD", a, b), base)


def _is_kind(nt, alpha, k):
    """1 where round(alpha*10) == k"""
    r = _math(nt, "ROUND", _math(nt, "MULTIPLY", alpha, 10.0))
    return _math(nt, "COMPARE", r, float(k)) if False else _cmp(nt, r, k)


def _cmp(nt, value, k):
    n = nt.nodes.new("ShaderNodeMath")
    n.operation = "COMPARE"
    nt.links.new(value, n.inputs[0])
    n.inputs[1].default_value = float(k)
    n.inputs[2].default_value = 0.1
    return n.outputs[0]


def material(name="LowPolyWeapon"):
    mat = bpy.data.materials.get(name)
    if mat:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    attr = nt.nodes.new("ShaderNodeVertexColor")
    attr.layer_name = COLOR
    ga = nt.nodes.new("ShaderNodeAttribute")
    ga.attribute_type = "GEOMETRY"
    ga.attribute_name = "Grain"
    coord = ga.outputs["Vector"]           # rigid weapons: the mesh position, turned per part so wood grain runs along it
    alpha = attr.outputs["Alpha"]
    metal = _is_kind(nt, alpha, 2)
    wood = _is_kind(nt, alpha, 1)
    cloth = _is_kind(nt, alpha, 5)
    # grain per kind (LowPolyCharacter.shader; wood from CryptDemoSurface.shader, cells long along the weapon's axis = Blender z)
    g_metal = _grain(nt, coord, 0.83, 0.19, 100.0, 0.08, 28.0)
    g_cloth = _grain(nt, coord, 0.93, 0.10, 140.0, 0.05, 23.0)
    wmul = nt.nodes.new("ShaderNodeVectorMath")
    wmul.operation = "MULTIPLY"
    wmul.inputs[1].default_value = (22.0, 32.0, 7.0)      # Unity (22, 7, 32) in Blender order (x, z->y, y->z)
    nt.links.new(coord, wmul.inputs[0])
    g_wood = _math(nt, "ADD", _math(nt, "MULTIPLY", _cells(nt, wmul.outputs[0], 1.0), 0.22), 0.80)
    # g = 1 + metal*(g_metal-1) + wood*(g_wood-1) + cloth*(g_cloth-1)
    g = 1.0
    acc = None
    for mask, gr in ((metal, g_metal), (wood, g_wood), (cloth, g_cloth)):
        term = _math(nt, "MULTIPLY", mask, _math(nt, "SUBTRACT", gr, 1.0))
        acc = term if acc is None else _math(nt, "ADD", acc, term)
    gain = _math(nt, "ADD", acc, 1.0)
    # sRGB-encoded vertex colour * grain -> linear (the shader's SRGBToLinear)
    mix = nt.nodes.new("ShaderNodeVectorMath")
    mix.operation = "SCALE"
    nt.links.new(attr.outputs["Color"], mix.inputs[0])
    nt.links.new(gain, mix.inputs["Scale"])
    gam = nt.nodes.new("ShaderNodeGamma")
    gam.inputs["Gamma"].default_value = 2.2
    nt.links.new(mix.outputs[0], gam.inputs["Color"])
    nt.links.new(gam.outputs[0], bsdf.inputs["Base Color"])
    # metal: sheen and a tight highlight; everything else matte
    nt.links.new(_math(nt, "MULTIPLY", metal, 0.75), bsdf.inputs["Metallic"])
    nt.links.new(_math(nt, "SUBTRACT", 0.85, _math(nt, "MULTIPLY", metal, 0.47)), bsdf.inputs["Roughness"])
    return mat


def to_object(m, coll=None, mat=None):
    me = bpy.data.meshes.new(m.name)
    me.from_pydata([tuple(v) for v in m.verts], [], [tuple(f) for f in m.faces])
    me.update()
    layer = me.color_attributes.new(COLOR, "FLOAT_COLOR", "CORNER")
    data = []
    for poly in me.polygons:
        c = m.cols[poly.index]
        a = m.kinds[poly.index] / 10.0
        for _ in poly.loop_indices:
            data.extend((c[0], c[1], c[2], a))
    layer.data.foreach_set("color", data)
    gr = getattr(m, "gr", {})
    g = me.attributes.new("Grain", "FLOAT_VECTOR", "POINT")
    flat = []
    for i, v in enumerate(m.verts):
        flat.extend(tuple(gr.get(i, v)))
    g.data.foreach_set("vector", flat)
    for p in me.polygons:
        p.use_smooth = False
    me.materials.append(mat or material())
    ob = bpy.data.objects.new(m.name, me)
    (coll or bpy.context.scene.collection).objects.link(ob)
    return ob
