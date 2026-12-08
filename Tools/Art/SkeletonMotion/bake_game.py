"""Game version of an animated roster character: one skinned mesh, one UV atlas,
Blender materials (procedural and image) baked to URP-ready textures.

blender -b --factory-startup <Animated.blend> --python bake_game.py -- <rig> <out Game.blend> <texture dir> <prefix> [size] [cloth=<spec.json>]

Writes <prefix>_BaseColor.png (sRGB), <prefix>_MetallicSmoothness.png (R metal, A smoothness)
and <prefix>_Normal.png (tangent space, OpenGL), then saves the joined, re-materialled file.
Animation actions are untouched.

cloth=<spec.json> keeps hanging cloth that Unity simulates (MobClothSimulation) out of the body mesh:
{"Cloth_Skirt": ["Skirt | split linen", ...], ...} maps each output object to the name prefixes of its
parts. Those parts are baked into the same atlas and material, then split off as skinned objects named
by the keys, so the Unity cloth bake can find them by renderer name.
"""
import json
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import motionkit as mk  # noqa: E402

argv = sys.argv[sys.argv.index('--') + 1:]
options = {a.split('=', 1)[0]: a.split('=', 1)[1] for a in argv if '=' in a}
argv = [a for a in argv if '=' not in a]
rig_name, out_blend, tex_dir, prefix = argv[:4]
size = int(argv[4]) if len(argv) > 4 else 2048
cloth_spec = json.loads(Path(options['cloth']).read_text(encoding='utf-8')) if 'cloth' in options else {}
cloth_names = list(cloth_spec)
tex_dir = Path(tex_dir)
tex_dir.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
rig = bpy.data.objects[rig_name]


def log(*a):
    print('BAKE', *a, flush=True)


def deformed_by_rig(o):
    return o.type == 'MESH' and not o.name.startswith('Studio') and (
        o.parent == rig or any(m.type == 'ARMATURE' and m.object == rig for m in o.modifiers))


parts = [o for o in scene.objects if deformed_by_rig(o)]
# a review file may carry the clay material override of its contact sheets: it would bake every channel to nothing
for vl in scene.view_layers:
    vl.material_override = None
rig.animation_data.action = None
for pb in rig.pose.bones:
    pb.location = (0, 0, 0)
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.rotation_euler = (0, 0, 0)
    pb.scale = (1, 1, 1)
bpy.context.view_layer.update()

# 1. rigid bone children become skinned (weight 1 to their bone); other modifiers applied
for o in parts:
    o.hide_set(False)
    o.hide_viewport = False
    if o.parent == rig and o.parent_type == 'BONE':
        mk.rigid_to_skinned(o, rig, lambda p: {})
    else:
        o.data = o.data.copy()
    if not o.data.uv_layers:
        o.data.uv_layers.new(name='UVMap')
    o.data.uv_layers[0].name = 'UVMap'
    while len(o.data.uv_layers) > 1:
        o.data.uv_layers.remove(o.data.uv_layers[1])
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    for m in list(o.modifiers):
        if m.type in ('COLLISION', 'CLOTH'):
            o.modifiers.remove(m)
        elif m.type != 'ARMATURE':
            bpy.ops.object.modifier_apply(modifier=m.name)
    arm = [m for m in o.modifiers if m.type == 'ARMATURE']
    for m in arm[1:]:
        o.modifiers.remove(m)
    o.data.update()


def cloth_group(o):
    """1-based index of the cloth object this part goes to, 0 for the body."""
    for k, name in enumerate(cloth_names, 1):
        if any(o.name.startswith(p) for p in cloth_spec[name]):
            return k
    return 0


# Every face remembers its cloth object, so the joined mesh can be split again after the atlas bake.
if cloth_names:
    for o in parts:
        group = cloth_group(o)
        attr = o.data.attributes.get('sim_cloth') or o.data.attributes.new('sim_cloth', 'INT', 'FACE')
        attr.data.foreach_set('value', [group] * len(o.data.polygons))
    for k, name in enumerate(cloth_names, 1):
        members = [o.name for o in parts if cloth_group(o) == k]
        assert members, ('no part matches', name, cloth_spec[name])
        log('cloth', name, len(members), 'parts:', ', '.join(members))

# 2. join into the skeleton body
body = bpy.data.objects['AnatomicalSkeleton']
bpy.ops.object.select_all(action='DESELECT')
for o in parts:
    o.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.object.join()
body.name = prefix
mesh = body.data
mesh.calc_loop_triangles()
log('joined', len(parts), 'parts;', len(mesh.loop_triangles), 'triangles;', len(mesh.materials), 'materials')

# 3. atlas UV
mesh.uv_layers.active = mesh.uv_layers['UVMap']
bake_uv = mesh.uv_layers.new(name='BakeUV')   # copy of the authored islands
mesh.uv_layers.active = bake_uv
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.context.scene.tool_settings.use_uv_select_sync = True
bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.average_islands_scale()
bpy.ops.uv.pack_islands(rotate=True, margin=.003)
bpy.ops.object.mode_set(mode='OBJECT')
mesh = body.data
mesh.uv_layers.active = mesh.uv_layers['BakeUV']
for layer in mesh.uv_layers:
    layer.active_render = layer.name == 'UVMap'

# 4. bake
for engine in ('CYCLES',):
    scene.render.engine = engine
scene.cycles.device = 'CPU'
scene.cycles.samples = 1
scene.render.bake.margin = 6
scene.render.bake.use_clear = True


def image(name, non_color):
    img = bpy.data.images.new(name, size, size, alpha=True, float_buffer=False)
    img.colorspace_settings.name = 'Non-Color' if non_color else 'sRGB'
    return img


def principled(mat):
    nodes = mat.node_tree.nodes
    out = next((n for n in nodes if n.type == 'OUTPUT_MATERIAL' and n.is_active_output), None) or \
        next((n for n in nodes if n.type == 'OUTPUT_MATERIAL'), None)
    bsdf = None
    if out and out.inputs['Surface'].links:
        src = out.inputs['Surface'].links[0].from_node
        stack = [src]
        while stack and bsdf is None:
            n = stack.pop()
            if n.type == 'BSDF_PRINCIPLED':
                bsdf = n
            else:
                stack.extend(l.from_node for i in n.inputs for l in i.links)
    return out, bsdf or next((n for n in nodes if n.type == 'BSDF_PRINCIPLED'), None)


materials = [m for m in mesh.materials if m]
for m in materials:
    m.use_nodes = True


def bake_emit(img, socket_name, fallback):
    saved = []
    for m in materials:
        nt = m.node_tree
        out, bsdf = principled(m)
        tex = nt.nodes.new('ShaderNodeTexImage')
        tex.image = img
        nt.nodes.active = tex
        em = nt.nodes.new('ShaderNodeEmission')
        em.inputs['Strength'].default_value = 1.0
        value = fallback
        if bsdf is not None:
            sock = bsdf.inputs[socket_name]
            if sock.links:
                nt.links.new(sock.links[0].from_socket, em.inputs['Color'])
            else:
                value = sock.default_value
        if not em.inputs['Color'].links:
            if hasattr(value, '__len__'):
                em.inputs['Color'].default_value = tuple(value)[:3] + (1,)
            else:
                em.inputs['Color'].default_value = (value, value, value, 1)
        old = out.inputs['Surface'].links[0].from_socket if out.inputs['Surface'].links else None
        nt.links.new(em.outputs['Emission'], out.inputs['Surface'])
        saved.append((m, tex, em, out, old))
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.bake(type='EMIT')
    for m, tex, em, out, old in saved:
        nt = m.node_tree
        if old is not None:
            nt.links.new(old, out.inputs['Surface'])
        nt.nodes.remove(em)
        nt.nodes.remove(tex)


def bake_normal(img):
    added = []
    for m in materials:
        nt = m.node_tree
        tex = nt.nodes.new('ShaderNodeTexImage')
        tex.image = img
        nt.nodes.active = tex
        added.append((m, tex))
    scene.cycles.samples = 4
    scene.render.bake.normal_space = 'TANGENT'
    bpy.ops.object.bake(type='NORMAL')
    for m, tex in added:
        m.node_tree.nodes.remove(tex)


base = image(prefix + '_BaseColor', False)
metal = image(prefix + '_Metal', True)
rough = image(prefix + '_Rough', True)
normal = image(prefix + '_Normal', True)
bake_emit(base, 'Base Color', (.5, .5, .5, 1))
log('baked base color')
bake_emit(metal, 'Metallic', 0.0)
bake_emit(rough, 'Roughness', 0.6)
log('baked metallic and roughness')
bake_normal(normal)
log('baked normal')


def pixels(img):
    a = np.empty(size * size * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(size, size, 4)


ms = image(prefix + '_MetallicSmoothness', True)
pm, pr = pixels(metal), pixels(rough)
packed = np.zeros_like(pm)
packed[..., 0] = pm[..., 0]
packed[..., 3] = 1 - pr[..., 0]
ms.pixels.foreach_set(packed.ravel())
for img in (base, ms, normal):
    img.filepath_raw = str(tex_dir / (img.name + '.png'))
    img.file_format = 'PNG'
    img.save()
    log('saved', img.filepath_raw)

# 5. one game material on the atlas
game = bpy.data.materials.new(prefix + '_Game')
game.use_nodes = True
nt = game.node_tree
bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
t_base = nt.nodes.new('ShaderNodeTexImage')
t_base.image = base
nt.links.new(t_base.outputs['Color'], bsdf.inputs['Base Color'])
t_ms = nt.nodes.new('ShaderNodeTexImage')
t_ms.image = ms
sep = nt.nodes.new('ShaderNodeSeparateColor')
nt.links.new(t_ms.outputs['Color'], sep.inputs['Color'])
nt.links.new(sep.outputs['Red'], bsdf.inputs['Metallic'])
inv = nt.nodes.new('ShaderNodeMath')
inv.operation = 'SUBTRACT'
inv.inputs[0].default_value = 1.0
nt.links.new(t_ms.outputs['Alpha'], inv.inputs[1])
nt.links.new(inv.outputs['Value'], bsdf.inputs['Roughness'])
t_n = nt.nodes.new('ShaderNodeTexImage')
t_n.image = normal
nmap = nt.nodes.new('ShaderNodeNormalMap')
nt.links.new(t_n.outputs['Color'], nmap.inputs['Color'])
nt.links.new(nmap.outputs['Normal'], bsdf.inputs['Normal'])
mesh.materials.clear()
mesh.materials.append(game)
for poly in mesh.polygons:
    poly.material_index = 0
mesh.uv_layers.remove(mesh.uv_layers['UVMap'])
mesh.uv_layers['BakeUV'].active_render = True
mesh.uv_layers['BakeUV'].name = 'UVMap'

# 6. simulated cloth leaves the body as its own skinned objects (same atlas, material, weights and armature)
for k, name in enumerate(cloth_names, 1):
    mesh = body.data
    values = np.zeros(len(mesh.polygons), dtype=np.int32)
    mesh.attributes['sim_cloth'].data.foreach_get('value', values)
    faces = values == k
    verts = np.zeros(len(mesh.vertices), dtype=bool)
    for poly in mesh.polygons:
        if faces[poly.index]:
            verts[list(poly.vertices)] = True
    mesh.polygons.foreach_set('select', faces.tolist())
    mesh.vertices.foreach_set('select', verts.tolist())
    mesh.edges.foreach_set('select', [bool(verts[a] and verts[b]) for a, b in (e.vertices for e in mesh.edges)])
    before = set(bpy.data.objects)
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.context.tool_settings.mesh_select_mode = (False, False, True)
    bpy.ops.mesh.separate(type='SELECTED')
    bpy.ops.object.mode_set(mode='OBJECT')
    split = [o for o in bpy.data.objects if o not in before]
    assert len(split) == 1, (name, [o.name for o in split])
    cloth = split[0]
    cloth.name = name
    cloth.data.name = name
    cloth.data.calc_loop_triangles()
    log('split', name, len(cloth.data.vertices), 'vertices,', len(cloth.data.loop_triangles), 'triangles')
for o in [body] + [bpy.data.objects[n] for n in cloth_names]:
    if 'sim_cloth' in o.data.attributes:
        o.data.attributes.remove(o.data.attributes['sim_cloth'])
mesh = body.data
scene.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else scene.render.engine
mk.set_action(rig, bpy.data.actions['Idle'])
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=out_blend)
log('saved game blend', out_blend)
