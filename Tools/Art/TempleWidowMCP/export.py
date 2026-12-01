"""Export the Temple Widow MCP study to FBX and GLB and check both by re-import.

    blender -b --python-exit-code 9 --python Tools/Art/TempleWidowMCP/export.py

Opens the saved .blend (never writes it back). Writes next to it:
TempleWidowMCP.fbx, TempleWidowMCP.glb and TempleWidowMCP.json (counts and clip ranges).
"""
from pathlib import Path
import json

import bpy

ROOT = Path(__file__).resolve().parents[3]
SRC = ROOT / 'SourceArt/Original/TempleWidowMCP/TempleWidowMCP.blend'
FBX, GLB = SRC.with_suffix('.fbx'), SRC.with_suffix('.glb')
CLIPS = ('Guard', 'Run', 'LeapStrike', 'SpinSlash', 'HookUppercut', 'Hit', 'Death')

bpy.ops.wm.open_mainfile(filepath=str(SRC), use_scripts=False)
scene = bpy.context.scene
scene.render.fps = 60
rig = bpy.data.objects['Skeleton_v4']

# Owner, 1 Dec 2026: the trousers move as cloth. The game's mob cloth hangs a grid from one bone, so the wide legs below the
# knee are cut off here (in the export only, the .blend keeps one TW_Pants) as TW_PantsLeg_L / TW_PantsLeg_R, each to be hung
# on its shin; above the cut the trousers stay on the skeleton. Left is +X (the model faces -Y).
PANTS_CUT = 0.58                         # metres: just below the knee joint (0.64)


def split_trouser_legs():
    import bmesh
    pants = bpy.data.objects['TW_Pants']
    parts = {}
    for name, keep in (('TW_Pants', lambda c: c.z >= PANTS_CUT),
                       ('TW_PantsLeg_L', lambda c: c.z < PANTS_CUT and c.x >= 0),
                       ('TW_PantsLeg_R', lambda c: c.z < PANTS_CUT and c.x < 0)):
        obj = pants if name == 'TW_Pants' else pants.copy()
        if obj is not pants:
            obj.data = pants.data.copy()
            obj.name = obj.data.name = name
            for collection in pants.users_collection:
                collection.objects.link(obj)
        parts[name] = (obj, keep)
    for name, (obj, keep) in parts.items():
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        world = obj.matrix_world
        drop = [f for f in bm.faces if not keep(world @ f.calc_center_median())]
        bmesh.ops.delete(bm, geom=drop, context='FACES')
        bm.to_mesh(obj.data)
        bm.free()
        obj.data.update()
    return {n: len(o.data.polygons) for n, (o, _) in parts.items()}


print('PANTS_SPLIT', split_trouser_legs(), flush=True)
meshes = [o for o in scene.objects if o.type == 'MESH' and o.find_armature() is rig]
for o in scene.objects:
    o.select_set(o is rig or o in meshes)
bpy.context.view_layer.objects.active = rig

# one NLA track per clip so both exporters write every action
ad = rig.animation_data
ad.action = None
for t in list(ad.nla_tracks):
    ad.nla_tracks.remove(t)
for name in CLIPS:
    act = bpy.data.actions[name]
    tr = ad.nla_tracks.new()
    tr.name = name
    strip = tr.strips.new(name, int(act.frame_range[0]), act)
    tr.mute = False


def tris(objs):
    graph = bpy.context.evaluated_depsgraph_get()
    total = 0
    for o in objs:
        me = o.evaluated_get(graph).to_mesh()
        total += sum(len(p.vertices) - 2 for p in me.polygons)
        o.evaluated_get(graph).to_mesh_clear()
    return total


source = {'bones': len(rig.data.bones), 'meshes': len(meshes), 'triangles': tris(meshes),
          'clips': {n: list(bpy.data.actions[n].frame_range) for n in CLIPS}}

bpy.ops.export_scene.fbx(filepath=str(FBX), use_selection=True, object_types={'ARMATURE', 'MESH'},
                         use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=True,
                         apply_scale_options='FBX_SCALE_ALL',     # metres in Unity at scale 1 (the mob cloth measures in metres)
                         path_mode='COPY', embed_textures=True,
                         bake_anim_use_all_actions=False, bake_anim_use_nla_strips=True,
                         bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
                         armature_nodetype='NULL', primary_bone_axis='Y', secondary_bone_axis='X')
bpy.ops.export_scene.gltf(filepath=str(GLB), export_format='GLB', use_selection=True,
                          export_animations=True, export_animation_mode='NLA_TRACKS',
                          export_apply=True, export_skins=True)


def reimport(op, path):
    before = set(bpy.data.objects)
    acts_before = set(bpy.data.actions)
    op(filepath=str(path))
    new = [o for o in bpy.data.objects if o not in before]
    arm = next(o for o in new if o.type == 'ARMATURE')
    ms = [o for o in new if o.type == 'MESH' and o.find_armature() is arm]
    acts = [a for a in bpy.data.actions if a not in acts_before]
    return {'bones': len(arm.data.bones), 'meshes': len(ms), 'triangles': tris(ms),
            'clips': sorted(a.name for a in acts)}


report = {'source': source,
          'fbx': reimport(bpy.ops.import_scene.fbx, FBX),
          'glb': reimport(bpy.ops.import_scene.gltf, GLB)}
(SRC.with_suffix('.json')).write_text(json.dumps(report, indent=2), encoding='utf-8')
print('EXPORT', json.dumps(report))
