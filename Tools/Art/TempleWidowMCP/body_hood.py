"""Temple Widow: reduced v4 body and the mage's hood refitted (no gold, purple, torn edges).

Run in the open Blender (MCP) after gear.py has been exec'd into the same namespace
(it uses make/weights/mat helpers and MATS):
    reduce_body()      # once: v4 body 18,460 -> ~10,700 triangles (Crypt Warden / Ember Keeper ratios)
    hood()             # replaces gear.hood(); returns the TW_Hood object

Hood source: the owner-supplied Meshy hood used on the Ember Keeper
(SourceArt/References/EmberKeeper/Meshy_AI_rogue_hood_20261130_generate.fbx), fitted with the
Ember Keeper's measured values (scale 0.68, origin (0, 0, 1.65), pitch -6 deg, collar flare 0.10,
crown kept at 0.70 of the gap to the skull). Gold parts: the throat clasp (a separate shell) is
deleted; the brow star relief is smoothed into the brim.
"""
from collections import Counter, defaultdict
from math import radians, sin, cos
import random

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

V = Vector
HOOD_SRC = r"C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff/SourceArt/References/EmberKeeper/Meshy_AI_rogue_hood_20261130_generate.fbx"
STAR = ((-.070, .070), (-.345, -.270), (.060, .230))     # brow star zone in the supplied file
NECK_Z, SKULL_MID = 1.600, V((0, -.010, 1.752))
SCALE, ORIGIN, PITCH, FLARE, CROWN = .68, V((0, 0, 1.65)), radians(-6), .10, .70
RATIO = .36                                               # 5,395 -> about 1,950 triangles


def _smooth(x):
    x = max(0., min(1., x))
    return x * x * (3 - 2 * x)


def collapse(obj, ratio):
    mod = obj.modifiers.new('reduce', 'DECIMATE')
    mod.decimate_type = 'COLLAPSE'
    mod.ratio = ratio
    mod.use_collapse_triangulate = True
    with bpy.context.temp_override(object=obj, active_object=obj):
        bpy.ops.object.modifier_move_to_index(modifier=mod.name, index=0)
        bpy.ops.object.modifier_apply(modifier=mod.name)


def reduce_body():
    """Same per-bone ratios as Tools/Art/EmberKeeper/build.py reduce_skeleton()."""
    body = bpy.data.objects['AnatomicalSkeleton']
    tris = sum(len(p.vertices) - 2 for p in body.data.polygons)
    if tris < 12000:
        return tris
    ratios = {'Chest': .30, 'Spine': .30, 'Hips': .13, 'Shoulder': .46, 'Neck': .47,
              'UpperArm': .51, 'LowerArm': .43, 'UpperLeg': .51, 'LowerLeg': .17,
              'Foot': .35, 'Toe': .35, 'Toes': .35}
    scene = bpy.context.scene
    vl = bpy.context.view_layer
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    vl.objects.active = body
    before = set(scene.objects)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.separate(type='LOOSE')
    bpy.ops.object.mode_set(mode='OBJECT')
    pieces = [body] + sorted(set(scene.objects) - before, key=lambda o: o.name)
    for piece in pieces:
        if len(piece.data.polygons) < 8:
            continue
        labels = Counter()
        for v in piece.data.vertices:
            g = max(v.groups, key=lambda g: g.weight, default=None)
            if g is not None:
                labels[piece.vertex_groups[g.group].name.removesuffix('_L').removesuffix('_R')] += 1
        if labels and labels.most_common(1)[0][0] in ratios:
            collapse(piece, ratios[labels.most_common(1)[0][0]])
    bpy.ops.object.select_all(action='DESELECT')
    for piece in pieces:
        piece.select_set(True)
    vl.objects.active = body
    bpy.ops.object.join()
    return sum(len(p.vertices) - 2 for p in body.data.polygons)


def _head_tree():
    body = bpy.data.objects['AnatomicalSkeleton']
    names = {g.index: g.name for g in body.vertex_groups}
    owner = [names[max(v.groups, key=lambda g: g.weight).group] if v.groups else '' for v in body.data.vertices]
    pts = [body.matrix_world @ v.co for v in body.data.vertices]
    keep = ('Head', 'Jaw', 'Neck')
    faces = [p.vertices[:] for p in body.data.polygons if all(owner[i] in keep for i in p.vertices)]
    return BVHTree.FromPolygons(pts, faces), BVHTree.FromPolygons(pts, [p.vertices[:] for p in body.data.polygons])


def _import_source():
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=HOOD_SRC, use_image_search=False)
    new = [o for o in bpy.data.objects if o not in before]
    src = next(o for o in new if o.type == 'MESH')
    for o in new:
        if o is not src:
            bpy.data.objects.remove(o, do_unlink=True)
    collapse(src, RATIO)
    raw = [src.matrix_world @ v.co for v in src.data.vertices]
    faces = [p.vertices[:] for p in src.data.polygons]
    me = src.data
    bpy.data.objects.remove(src, do_unlink=True)
    bpy.data.meshes.remove(me)
    return raw, faces


def _shells(n, faces):
    parent = list(range(n))

    def root(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for f in faces:
        for i in f[1:]:
            parent[root(i)] = root(f[0])
    return [root(i) for i in range(n)]


def hood(rnd=None):
    rnd = rnd or random.Random(11)
    raw, faces = _import_source()
    # --- gold off: drop the clasp shell, smooth the brow star into the brim
    shell = _shells(len(raw), faces)
    main = Counter(shell).most_common(1)[0][0]
    faces = [f for f in faces if shell[f[0]] == main]
    near = defaultdict(set)
    for f in faces:
        for i in f:
            near[i].update(f)
    star = {i for i, q in enumerate(raw) if all(lo <= q[k] <= hi for k, (lo, hi) in enumerate(STAR))}
    ring = {j for i in star for j in near[i]} - star
    for _ in range(12):
        new = {i: sum((raw[j] for j in near[i]), V()) / len(near[i]) for i in star}
        for i, q in new.items():
            raw[i] = q
    # --- seat on the skull (Ember Keeper values)
    head_t, _ = _head_tree()
    pivot = V((0, 0, 1.700))
    tip = Matrix.Rotation(PITCH, 3, 'X')
    placed = []
    for q in raw:
        p = ORIGIN + q * SCALE
        low = _smooth((NECK_Z - p.z) / .14)
        p.x = ORIGIN.x + (p.x - ORIGIN.x) * (1 + FLARE * low)
        p.y = ORIGIN.y + (p.y - ORIGIN.y) * (1 + FLARE * low)
        p = p.lerp(pivot + tip @ (p - pivot), _smooth((p.z - 1.615) / .09))
        around = _smooth((p.z - 1.655) / .09)
        reach = (p - SKULL_MID).length
        out = (p - SKULL_MID).normalized()
        hit = head_t.ray_cast(SKULL_MID + out * .6, -out, .6)
        if around > 0 and hit[0] is not None and reach > .6 - hit[3]:
            skull = .6 - hit[3]
            p = p.lerp(SKULL_MID + out * max(skull + .016, skull + (reach - skull) * CROWN), around)
        placed.append(p)
    # --- torn edges: eat faces along the open borders in noisy bites
    def borders(fs):
        count = Counter()
        for f in fs:
            for a, b in zip(f, f[1:] + f[:1]):
                count[frozenset((a, b))] += 1
        return {i for e, c in count.items() if c == 1 for i in e}
    for depth in range(3):
        edge = borders(faces)
        keep = []
        for f in faces:
            on_edge = [i for i in f if i in edge]
            if on_edge:
                c = sum((placed[i] for i in f), V()) / len(f)
                hem = c.z < 1.60                     # collar/capelet hem tears; the face opening only nicks
                bite = (sin(c.x * 41 + c.y * 23) + sin(c.z * 57 + c.x * 13)) * 0.5 + rnd.uniform(-.35, .35)
                limit = (.15 + .35 * depth) if hem else (.85 + .1 * depth)
                if bite > limit:
                    continue
            keep.append(f)
        faces = keep
    # drop now-unused vertices
    used = sorted({i for f in faces for i in f})
    remap = {o: n for n, o in enumerate(used)}
    verts = [placed[i] for i in used]
    faces = [tuple(remap[i] for i in f) for f in faces]
    old = bpy.data.objects.get('TW_Hood')
    if old:
        bpy.data.objects.remove(old, do_unlink=True)
    G = globals()
    ob = G['make']('TW_Hood', verts, faces, ['hood'], smooth=False)
    G['weights'](ob, lambda p: {'Head': _smooth((p.z - 1.640) / .05),
                                'Neck': min(_smooth((p.z - 1.565) / .04), 1 - _smooth((p.z - 1.640) / .05)),
                                'Chest': 1 - _smooth((p.z - 1.565) / .04)})
    return ob
