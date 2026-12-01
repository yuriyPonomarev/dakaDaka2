"""Export an animated roster character to FBX and GLB and verify both round trips.

blender -b --factory-startup <Animated.blend> --python export_clips.py -- <rig> <out_stem_path> <clips.json>
Writes <stem>.fbx, <stem>.glb and <clips dir>/export.json.
"""
import json
import sys
from pathlib import Path

import bpy

argv = sys.argv[sys.argv.index('--') + 1:]
rig_name, stem, clips_path = argv[0], Path(argv[1]), Path(argv[2])
clips = json.loads(clips_path.read_text(encoding='utf-8'))['clips']
scene = bpy.context.scene
scene.render.fps = 60
rig = bpy.data.objects[rig_name]
bone_count = len(rig.data.bones)
parts = [o for o in scene.objects if o.type == 'MESH' and not o.name.startswith('Studio')
         and (o.parent == rig or any(m.type == 'ARMATURE' for m in o.modifiers))]
for a in list(bpy.data.actions):
    if a.name not in clips:
        bpy.data.actions.remove(a)
assert set(bpy.data.actions.keys()) == set(clips), (sorted(bpy.data.actions.keys()), sorted(clips))
rig.animation_data.action = bpy.data.actions['Idle']
rig.animation_data.action_slot = bpy.data.actions['Idle'].slots[0]
scene.frame_set(1)
graph = bpy.context.evaluated_depsgraph_get()
triangles = 0
for o in parts:
    m = o.evaluated_get(graph).data
    m.calc_loop_triangles()
    triangles += len(m.loop_triangles)
bpy.ops.object.select_all(action='DESELECT')
for o in (*parts, rig):
    o.hide_set(False)
    o.select_set(True)
bpy.context.view_layer.objects.active = rig
stem.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(stem.with_suffix('.fbx')), use_selection=True,
                         object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                         axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                         bake_anim=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
                         bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0,
                         use_triangles=True, path_mode='COPY', embed_textures=True)
bpy.ops.export_scene.gltf(filepath=str(stem.with_suffix('.glb')), export_format='GLB', use_selection=True,
                          export_animations=True, export_animation_mode='ACTIONS', export_force_sampling=True,
                          export_frame_range=False, export_optimize_animation_size=False)
results = {}
for ext in ('fbx', 'glb'):
    bpy.ops.wm.read_homefile(use_empty=True)
    bpy.context.scene.render.fps = 60
    path = str(stem.with_suffix('.' + ext))
    if ext == 'glb':
        bpy.ops.import_scene.gltf(filepath=path)
    else:
        bpy.ops.import_scene.fbx(filepath=path, use_image_search=False)
    arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
    assert len(arm.data.bones) == bone_count, (ext, len(arm.data.bones), bone_count)
    found = {}
    for a in bpy.data.actions:
        key = next((c for c in clips if a.name == c or a.name.endswith('|' + c) or a.name.startswith(c + '_')
                    or a.name.split('|')[-1] == c), None)
        if key:
            found[key] = round(a.frame_range[1] - a.frame_range[0] + 1)
    missing = set(clips) - set(found)
    assert not missing, (ext, missing, [a.name for a in bpy.data.actions])
    for c, n in found.items():
        assert abs(n - clips[c]['frames']) <= 1, (ext, c, n, clips[c]['frames'])
    tris = 0
    for o in bpy.context.scene.objects:
        if o.type == 'MESH':
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
    results[ext] = {'bones': len(arm.data.bones), 'clips': found, 'triangles': tris}
    print('ROUNDTRIP', ext, results[ext], flush=True)
report = {'source_triangles': triangles, 'exports': results}
(clips_path.parent / 'export.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
print('EXPORTED', stem, triangles, flush=True)
