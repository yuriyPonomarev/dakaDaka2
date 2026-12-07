"""Blender scene side: objects from Mesh, the armature built from the rest bones, posing, review renders."""
import math
import os
import tempfile
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector, Matrix

COLOR = "Col"


def clear():
    """Empty the file without read_factory_settings (which would wipe the user's extensions)."""
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images):
        for d in list(coll):
            if d.users == 0 or coll is not bpy.data.images:
                try:
                    coll.remove(d)
                except Exception:
                    pass
    for c in list(bpy.data.collections):
        bpy.data.collections.remove(c)


def material():
    mat = bpy.data.materials.get("LowPolyPlayer")
    if mat:
        return mat
    mat = bpy.data.materials.new("LowPolyPlayer")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    attr = nt.nodes.new("ShaderNodeVertexColor")
    attr.layer_name = COLOR
    nt.links.new(attr.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.78
    # alpha carries the surface kind / 10: metal (0.2) gets a little sheen
    less = nt.nodes.new("ShaderNodeMath")
    less.operation = "LESS_THAN"
    less.inputs[1].default_value = 0.3
    nt.links.new(attr.outputs["Alpha"], less.inputs[0])
    mul = nt.nodes.new("ShaderNodeMath")
    mul.operation = "MULTIPLY"
    mul.inputs[1].default_value = 0.55
    nt.links.new(less.outputs[0], mul.inputs[0])
    nt.links.new(mul.outputs[0], bsdf.inputs["Metallic"])
    return mat


def to_object(m, coll, arm=None):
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
    for p in me.polygons:
        p.use_smooth = False
    me.materials.append(material())
    ob = bpy.data.objects.new(m.name, me)
    coll.objects.link(ob)
    groups = {}
    for i, w in enumerate(m.wts):
        for bone, wt in w.items():
            if bone not in groups:
                groups[bone] = ob.vertex_groups.new(name=bone)
            groups[bone].add([i], wt, "REPLACE")
    if arm:
        ob.parent = arm
        mod = ob.modifiers.new("Armature", "ARMATURE")
        mod.object = arm
    return ob


def make_armature(R, coll):
    data = bpy.data.armatures.new("PlayerRig")
    arm = bpy.data.objects.new("PlayerRig", data)
    coll.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    made = {}
    for b in R.raw_bones:
        name = b["name"]
        if name not in R.pos or not _under_root(R, name):
            continue
        eb = data.edit_bones.new(name)
        eb.head = R.pos[name]
        kids = [c["name"] for c in R.raw_bones if c["parent"] == name]
        tail = None
        if len(kids) == 1 and (R.pos[kids[0]] - R.pos[name]).length > 0.004:
            tail = R.pos[kids[0]]
        eb.tail = tail if tail is not None else R.pos[name] + Vector((0, 0, 0.025))
        if b["parent"] in made:
            eb.parent = made[b["parent"]]
        made[name] = eb
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def _under_root(R, name):
    while name:
        if name == "root":
            return True
        name = R.parent.get(name, "")
    return False


def apply_pose(arm, R, pose):
    """pose = Pose or None (rest). Pose bones take matrix_basis = rest^-1 * parentDelta^-1 * delta * rest."""
    mats = pose.matrices() if pose else None
    for pb in arm.pose.bones:
        if not mats:
            pb.matrix_basis = Matrix.Identity(4)
            continue
        rest = pb.bone.matrix_local
        dp = mats[pb.parent.name] if pb.parent else Matrix.Identity(4)
        pb.matrix_basis = rest.inverted() @ dp.inverted() @ mats[pb.name] @ rest
    bpy.context.view_layer.update()


def studio(scene):
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("Grey")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.16, 0.16, 0.17, 1)
    bg.inputs["Strength"].default_value = 1.0
    rigs = []
    for name, rot, energy, color in (("Key", (50, 0, 35), 2.3, (1.0, 0.95, 0.88)), ("Fill", (65, 0, -70), 0.7, (0.85, 0.92, 1.0)),
                                     ("Rim", (60, 0, 170), 1.1, (1.0, 0.97, 0.92))):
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
    """Orthographic view from `azimuth` degrees (0 = the character's front, +Y side), lights turning with the camera."""
    a, e = math.radians(azimuth), math.radians(elev)
    t = Vector(target)
    cam.location = t + Vector((math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), math.sin(e))) * 6.0
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.ortho_scale = scale
    piv.rotation_euler = (0, 0, -a + math.pi)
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


def sheet(paths, out, rows=1):
    tiles = [load_px(p) for p in paths]
    per = int(math.ceil(len(tiles) / rows))
    lines = [np.concatenate(tiles[r * per:(r + 1) * per], axis=1) for r in range(rows)]
    width = max(l.shape[1] for l in lines)
    lines = [np.pad(l, ((0, 0), (0, width - l.shape[1]), (0, 0)), constant_values=0.2) for l in lines]
    save_px(np.concatenate(list(reversed(lines)), axis=0), out)     # image rows run bottom-up
    for p in paths:
        try:
            os.remove(p)
        except OSError:
            pass
