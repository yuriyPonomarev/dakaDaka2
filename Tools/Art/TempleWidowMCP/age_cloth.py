"""Aged, torn cloth for the Temple Widow: procedural wear baked into game textures.

Run in the open Blender after run_live.rebuild_gear() (rest pose):
    exec(open(r"<root>/Tools/Art/TempleWidowMCP/age_cloth.py").read()); age_all()

For each cloth mesh (hood, mantle, trousers):
  1. Smart-UV unwrap and a per-vertex "tw_edge" attribute: distance along the cloth to the
     nearest open edge (Dijkstra over mesh edges).
  2. An aging material per source colour: sun-faded blotches, grime stains, greasy dark
     edges, mud on the lower trouser legs, dust speckle, a fine weave (colour and bump), and
     holes in the alpha: frayed threads along every open edge, large rips near the hems and
     small moth holes everywhere.
  3. Bake (Cycles) to <name>_BaseColor.png (RGB + alpha holes), _Normal.png (tangent space)
     and _Roughness.png in SourceArt/Original/TempleWidowMCP/Textures, then swap in one
     image-textured material per object; alpha goes through a 0.5 threshold so glTF writes
     alphaMode MASK (Unity: URP Lit with Alpha Clipping).
"""
from pathlib import Path
import heapq

import bpy
import numpy as np

ROOT = Path(r"C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff")
TEX = ROOT / 'SourceArt/Original/TempleWidowMCP/Textures'
CLOTH = {   # object -> (texture size, mud on the lower part, how torn 0..1; 0 = no holes at all)
    'TW_Hood': (1024, False, 0.6),
    'TW_Mantle': (1024, False, 1.0),
    'TW_Pants': (1024, True, 0.0),      # owner 30 Nov: worn and dirty, but no holes in the trousers
}


# ------------------------------------------------------------------ prep
def edge_distance(ob):
    me = ob.data
    n = len(me.vertices)
    count = {}
    for p in me.polygons:
        for k in p.edge_keys:
            count[k] = count.get(k, 0) + 1
    adj = [[] for _ in range(n)]
    for e in me.edges:
        a, b = e.vertices
        d = (me.vertices[a].co - me.vertices[b].co).length
        adj[a].append((b, d))
        adj[b].append((a, d))
    dist = [1e9] * n
    heap = []
    for (a, b), c in count.items():
        if c == 1:
            for v in (a, b):
                dist[v] = 0.0
                heap.append((0.0, v))
    heapq.heapify(heap)
    while heap:
        d, v = heapq.heappop(heap)
        if d > dist[v]:
            continue
        for w, l in adj[v]:
            if d + l < dist[w]:
                dist[w] = d + l
                heapq.heappush(heap, (d + l, w))
    attr = me.attributes.get('tw_edge') or me.attributes.new('tw_edge', 'FLOAT', 'POINT')
    attr.data.foreach_set('value', np.minimum(np.array(dist, dtype=np.float32), 1.0))


def unwrap(ob):
    vl = bpy.context.view_layer
    for o in bpy.context.selected_objects:
        o.select_set(False)
    ob.select_set(True)
    vl.objects.active = ob
    for uv in list(ob.data.uv_layers):
        ob.data.uv_layers.remove(uv)
    ob.data.uv_layers.new(name='UVMap')
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.01, area_weight=0.0, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')


# ------------------------------------------------------------------ material
def aged_material(name, color, mud, torn):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    N, L = nt.nodes, nt.links

    def node(kind, **props):
        n = N.new(kind)
        for k, v in props.items():
            setattr(n, k, v)
        return n

    def noise(vec, scale, detail=4.0, rough=0.6, distort=0.0):
        n = node('ShaderNodeTexNoise')
        L.new(vec, n.inputs['Vector'])
        n.inputs['Scale'].default_value = scale
        n.inputs['Detail'].default_value = detail
        n.inputs['Roughness'].default_value = rough
        n.inputs['Distortion'].default_value = distort
        return n.outputs['Fac']

    def remap(val, a, b, lo=0.0, hi=1.0):
        n = node('ShaderNodeMapRange', clamp=True)
        L.new(val, n.inputs['Value'])
        n.inputs['From Min'].default_value = a
        n.inputs['From Max'].default_value = b
        n.inputs['To Min'].default_value = lo
        n.inputs['To Max'].default_value = hi
        return n.outputs['Result']

    def math(op, a, b=None, value=None):
        n = node('ShaderNodeMath', operation=op)
        L.new(a, n.inputs[0]) if not isinstance(a, float) else None
        if isinstance(a, float):
            n.inputs[0].default_value = a
        if b is not None:
            L.new(b, n.inputs[1])
        elif value is not None:
            n.inputs[1].default_value = value
        return n.outputs[0]

    def mix(fac, a, b):
        n = node('ShaderNodeMix', data_type='RGBA')
        L.new(fac, n.inputs['Factor'])
        for sock, v in ((n.inputs[6], a), (n.inputs[7], b)):
            if isinstance(v, tuple):
                sock.default_value = (*v, 1)
            else:
                L.new(v, sock)
        return n.outputs[2]

    co = node('ShaderNodeTexCoord').outputs['Object']
    edge = node('ShaderNodeAttribute', attribute_name='tw_edge').outputs['Fac']
    z = node('ShaderNodeSeparateXYZ')
    L.new(co, z.inputs['Vector'])
    base = tuple(color)
    lum = sum(color) / 3
    faded = tuple(min(1.0, (c * 0.55 + lum * 0.45) * 2.0 + 0.03) for c in color)        # sun-faded patches
    bleached = tuple(min(1.0, (c * 0.4 + lum * 0.6) * 2.9 + d) for c, d in zip(color, (0.06, 0.05, 0.035)))
    grime = tuple(c * 0.40 for c in color)
    nrm = node('ShaderNodeNewGeometry').outputs['Normal']
    nz = node('ShaderNodeSeparateXYZ')
    L.new(nrm, nz.inputs['Vector'])
    # mottled fading in two sizes
    blot = math('MAXIMUM', remap(noise(co, 1.8, 5, 0.55), 0.46, 0.66), remap(noise(co, 5.0, 4, 0.6), 0.55, 0.70))
    c = mix(math('MULTIPLY', blot, value=0.75), base, faded)
    # sun-bleached where the cloth faces the sky (shoulders, hood crown, tops of folds)
    sky = math('MULTIPLY', remap(nz.outputs['Z'], 0.15, 0.85), remap(noise(co, 3.0, 4, 0.5), 0.30, 0.60))
    c = mix(math('MULTIPLY', sky, value=0.85), c, bleached)
    # threadbare, rubbed-thin patches: lighter, the weave shows through
    worn = remap(noise(co, 4.0, 6, 0.65, 0.2), 0.58, 0.72)
    c = mix(math('MULTIPLY', worn, value=0.55), c, tuple(min(1.0, v * 1.25) for v in bleached))
    # grime stains with dark tide-mark rims where the water dried
    stain_n = noise(co, 7.0, 10, 0.72, 0.35)
    stain = remap(stain_n, 0.50, 0.68)
    c = mix(math('MULTIPLY', stain, value=0.85), c, (grime[0] + 0.015, grime[1] + 0.010, grime[2] + 0.004))
    tide = remap(math('ABSOLUTE', math('SUBTRACT', stain_n, value=0.50)), 0.012, 0.0)
    c = mix(math('MULTIPLY', tide, value=0.8), c, (0.03, 0.022, 0.015))
    # greasy, blackened band along every open edge and hem
    edge_dark = remap(edge, 0.15, 0.0)
    c = mix(math('MULTIPLY', math('POWER', edge_dark, value=1.4), value=0.85), c, (0.028, 0.020, 0.015))
    # dirt soaked up from the ground: the lowest hems and the trouser legs
    low = remap(z.outputs['Z'], 0.50 if mud else 1.32, 0.10 if mud else 1.10)
    splash = remap(noise(co, 6.0, 6, 0.7), 0.30, 0.60)
    c = mix(math('MULTIPLY', math('MULTIPLY', low, splash), value=0.9 if mud else 0.6), c, (0.11, 0.085, 0.06))
    # dust in the weave
    dust = remap(noise(co, 45.0, 2, 0.5), 0.58, 0.74)
    c = mix(math('MULTIPLY', dust, value=0.35), c, (0.22, 0.20, 0.17))
    # weave: two crossed band textures, stronger where the cloth is worn thin
    weave_h = []
    for direction in ('X', 'Z'):
        w = node('ShaderNodeTexWave', wave_type='BANDS', bands_direction=direction)
        L.new(co, w.inputs['Vector'])
        w.inputs['Scale'].default_value = 95.0
        w.inputs['Distortion'].default_value = 2.0
        weave_h.append(w.outputs['Fac'])
    weave = math('MULTIPLY', weave_h[0], weave_h[1])
    c = mix(math('MULTIPLY', weave, math('ADD', math('MULTIPLY', worn, value=0.25), value=0.22)), c, (0.0, 0.0, 0.0))
    # holes: frayed threads on every open edge, rips near hems, moth holes everywhere
    fray_n = noise(co, 70.0, 2, 0.5)
    fray_cut = math('LESS_THAN', edge, math('ADD', math('MULTIPLY', fray_n, value=0.040 * torn), value=0.003))
    rip_zone = remap(edge, 0.12 * torn + 0.03, 0.0)
    rip = math('GREATER_THAN', math('ADD', noise(co, 5.5, 3, 0.6), math('MULTIPLY', rip_zone, value=0.10)),
               value=0.645)
    worn_through = math('GREATER_THAN', math('MULTIPLY', worn, noise(co, 22.0, 3, 0.6)), value=0.60)
    moth = math('GREATER_THAN', noise(co, 16.0, 2, 0.4), value=0.765 - 0.03 * torn)
    hole = math('MAXIMUM', math('MAXIMUM', fray_cut, rip), math('MAXIMUM', moth, worn_through))
    alpha = math('SUBTRACT', 1.0, hole) if torn > 0 else math('ADD', 1.0, value=0.0)
    rough = remap(math('ADD', stain, math('MULTIPLY', edge_dark, value=-0.4)), 0.0, 1.0, 0.84, 0.97)
    bump = node('ShaderNodeBump')
    bump.inputs['Strength'].default_value = 0.55
    bump.inputs['Distance'].default_value = 0.004
    L.new(math('ADD', weave, math('MULTIPLY', stain, value=0.5)), bump.inputs['Height'])
    bsdf = node('ShaderNodeBsdfPrincipled')
    L.new(c, bsdf.inputs['Base Color'])
    L.new(rough, bsdf.inputs['Roughness'])
    L.new(alpha, bsdf.inputs['Alpha'])
    L.new(bump.outputs['Normal'], bsdf.inputs['Normal'])
    emit = node('ShaderNodeEmission', name='TW_BakeEmit')
    out = node('ShaderNodeOutputMaterial')
    L.new(bsdf.outputs['BSDF'], out.inputs['Surface'])
    # keep handles for the bake passes
    m.node_tree.nodes['TW_BakeEmit'].label = 'bake'
    BAKE_SOURCES[m.name] = dict(color=c, alpha=alpha, rough=rough, bsdf=bsdf, emit=emit, out=out)
    m.use_backface_culling = False
    return m


BAKE_SOURCES = {}


# ------------------------------------------------------------------ bake
def _image(name, size, data=False):
    img = bpy.data.images.get(name)
    if img and tuple(img.size) != (size, size):
        bpy.data.images.remove(img)
        img = None
    img = img or bpy.data.images.new(name, size, size, alpha=True, float_buffer=False)
    img.colorspace_settings.name = 'Non-Color' if data else 'sRGB'
    return img


def _bake(ob, mats, img, kind, source=None):
    for m in mats:
        nt = m.node_tree
        tex = nt.nodes.get('TW_BakeTarget') or nt.nodes.new('ShaderNodeTexImage')
        tex.name = 'TW_BakeTarget'
        tex.image = img
        nt.nodes.active = tex
        src = BAKE_SOURCES[m.name]
        L = nt.links
        if source:
            L.new(src[source], src['emit'].inputs['Color'])
            L.new(src['emit'].outputs['Emission'], src['out'].inputs['Surface'])
        else:
            L.new(src['bsdf'].outputs['BSDF'], src['out'].inputs['Surface'])
    vl = bpy.context.view_layer
    for o in bpy.context.selected_objects:
        o.select_set(False)
    ob.select_set(True)
    vl.objects.active = ob
    if kind == 'NORMAL':
        bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT', margin=6, use_clear=True)
    else:
        bpy.ops.object.bake(type='EMIT', margin=6, use_clear=True)


def bake_object(ob, size, mud, torn):
    scene = bpy.context.scene
    try:
        scene.render.engine = 'CYCLES'
    except TypeError:
        pass
    scene.cycles.samples = 4
    scene.cycles.use_denoising = False
    src_mats = [s.material for s in ob.material_slots]
    aged = [aged_material(f'{ob.name}_Aging_{i}', tuple(m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value)[:3]
                          if m.use_nodes and m.node_tree.nodes.get('Principled BSDF') else tuple(m.diffuse_color)[:3], mud, torn)
            for i, m in enumerate(src_mats)]
    for slot, m in zip(ob.material_slots, aged):
        slot.material = m
    TEX.mkdir(parents=True, exist_ok=True)
    stem = ob.name.removeprefix('TW_')
    col = _image(f'{stem}_BaseColor', size)
    _bake(ob, aged, col, 'EMIT', 'color')
    a_img = _image(f'{stem}_AlphaTmp', size, data=True)
    _bake(ob, aged, a_img, 'EMIT', 'alpha')
    px = np.array(col.pixels[:], dtype=np.float32).reshape(-1, 4)
    pa = np.array(a_img.pixels[:], dtype=np.float32).reshape(-1, 4)
    px[:, 3] = pa[:, 0]
    col.pixels = px.ravel()
    rough = _image(f'{stem}_Roughness', size, data=True)
    _bake(ob, aged, rough, 'EMIT', 'rough')
    nrm = _image(f'{stem}_Normal', size, data=True)
    _bake(ob, aged, nrm, 'NORMAL')
    bpy.data.images.remove(a_img)
    for img in (col, rough, nrm):
        img.filepath_raw = str(TEX / f'{img.name}.png')
        img.file_format = 'PNG'
        img.save()
    final_material(ob, col, rough, nrm, holes=torn > 0)
    return col, rough, nrm


def final_material(ob, col, rough, nrm, holes=True):
    name = f'{ob.name}_Aged'
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    N, L = nt.nodes, nt.links
    bsdf = N.new('ShaderNodeBsdfPrincipled')
    out = N.new('ShaderNodeOutputMaterial')
    L.new(bsdf.outputs['BSDF'], out.inputs['Surface'])
    tc = N.new('ShaderNodeTexImage')
    tc.image = col
    L.new(tc.outputs['Color'], bsdf.inputs['Base Color'])
    cut = N.new('ShaderNodeMath')
    cut.operation = 'GREATER_THAN'
    cut.inputs[1].default_value = 0.5
    L.new(tc.outputs['Alpha'], cut.inputs[0])
    if holes:
        L.new(cut.outputs[0], bsdf.inputs['Alpha'])
    tr = N.new('ShaderNodeTexImage')
    tr.image = rough
    L.new(tr.outputs['Color'], bsdf.inputs['Roughness'])
    tn = N.new('ShaderNodeTexImage')
    tn.image = nrm
    nm = N.new('ShaderNodeNormalMap')
    L.new(tn.outputs['Color'], nm.inputs['Color'])
    L.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
    m.use_backface_culling = False
    if holes:
        try:
            m.surface_render_method = 'DITHERED'
        except AttributeError:
            m.blend_method = 'CLIP'
    ob.data.materials.clear()
    ob.data.materials.append(m)
    return m


def age_all():
    rig = bpy.data.objects['Skeleton_v4']
    if rig.animation_data:
        rig.animation_data.action = None
    for pb in rig.pose.bones:
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)
    bpy.context.view_layer.update()
    report = {}
    for name, (size, mud, torn) in CLOTH.items():
        ob = bpy.data.objects[name]
        unwrap(ob)
        edge_distance(ob)
        bake_object(ob, size, mud, torn)
        report[name] = size
    return report
