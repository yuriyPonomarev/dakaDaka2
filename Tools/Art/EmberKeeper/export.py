"""Export the Ember Keeper and validate both files by importing them again.

Run from the checkout root after build.py (and animate.py for the clips):
    blender -b --factory-startup --python Tools/Art/EmberKeeper/export.py -- [--animated]

Without --animated it exports the posed model (EmberKeeper.fbx / .glb). With it,
it exports the model with its game clips (EmberKeeper-Animated.fbx / .glb) and
also compares joints and fire strength of every clip before and after export.
"""
from pathlib import Path
import json
import sys

import bpy
from mathutils import Vector

ROOT = Path.cwd()
OUT = ROOT / 'SourceArt/Original/EmberKeeper'
ANIMATED = '--animated' in sys.argv
STEM = 'EmberKeeper-Animated' if ANIMATED else 'EmberKeeper'
PROOF = ROOT / 'Logs/acceptance/ember-keeper'
MOTION = ROOT / 'Logs/acceptance/ember-keeper-animation'
measurements = json.loads((PROOF / 'measurements.json').read_text(encoding='utf-8'))
clips = json.loads((MOTION / 'clips.json').read_text(encoding='utf-8'))['clips'] if ANIMATED else {}
TAKE = 'EmberKeeper_Concept_Pose'
MOUNTS = ('Mount_BrazierFire', 'Mount_CastHand_L')
ADDED = {'Staff', 'Brazier', 'Flame', 'Mantle_1', 'Mantle_2', 'Mantle_3', 'FireStream', 'Fireball'}
PROBES = ('Head', 'Hand_L', 'Hand_R', 'Foot_L', 'Foot_R', 'Brazier', 'Mantle_3')

bpy.ops.wm.open_mainfile(filepath=str(OUT / (STEM + '.blend')), use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects['Ember_Keeper']
parts = [o for o in scene.objects if o.type == 'MESH' and not o.name.startswith(('Studio ', 'Preview '))]


def take(name):
    return next(a for a in bpy.data.actions if a.name.split('|')[-1] == name)


def activate(armature, name=TAKE, frame=None):
    action = take(name)
    state = armature.animation_data_create()
    for track in state.nla_tracks:
        track.mute = True
    state.action = action
    state.action_slot = action.slots[0]
    bpy.context.scene.frame_set(int(round(action.frame_range[0] if frame is None else frame)))
    bpy.context.view_layer.update()
    return bpy.context.evaluated_depsgraph_get()


def survey(armature, meshes):
    """Posed bounds, triangles and mount positions of what is in the scene."""
    graph = activate(armature)
    points, triangles = [], 0
    for obj in meshes:
        shape = obj.evaluated_get(graph)
        points += [shape.matrix_world @ v.co for v in shape.data.vertices]
        obj.data.calc_loop_triangles()
        triangles += len(obj.data.loop_triangles)
    return {
        'triangles': triangles,
        'bounds': [[min(p[i] for p in points), max(p[i] for p in points)] for i in range(3)],
        'mounts': {name: list(bpy.data.objects[name].matrix_world.translation) for name in MOUNTS},
    }


def motion(armature):
    """Six moments of every clip: where the probe joints are and how strong each fire effect is."""
    result = {}
    for name in clips:
        action = take(name)
        first, last = action.frame_range
        moments = []
        for k in range(6):
            graph = activate(armature, name, first + (last - first) * k / 5)
            posed = armature.evaluated_get(graph)
            bones = posed.pose.bones
            moments.append(([posed.matrix_world @ bones[b].head for b in PROBES],
                            [max(bones[b].matrix.to_scale()) for b in ('Flame', 'FireStream', 'Fireball')]))
        result[name] = (last - first + 1, moments)
    return result


original = survey(rig, parts)
original_motion = motion(rig)
bone_count = len(rig.data.bones)
part_count = len(parts)
skin_groups = {o.name: len(o.vertex_groups) for o in parts}
max_influences = max(sum(1 for g in v.groups if g.weight > 0) for o in parts for v in o.data.vertices)
activate(rig)

bpy.ops.object.select_all(action='DESELECT')
for obj in (*parts, rig, *(bpy.data.objects[name] for name in MOUNTS)):
    obj.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.gltf(filepath=str(OUT / (STEM + '.glb')), export_format='GLB', use_selection=True,
                          export_animations=True, export_animation_mode='ACTIONS', export_force_sampling=True,
                          export_frame_range=False, export_optimize_animation_size=True)
bpy.ops.export_scene.fbx(filepath=str(OUT / (STEM + '.fbx')), use_selection=True,
                         object_types={'ARMATURE', 'MESH', 'EMPTY'}, add_leaf_bones=False,
                         axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                         bake_anim=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
                         bake_anim_simplify_factor=0, use_triangles=True, path_mode='COPY', embed_textures=True)


def clear():
    """Empty the file by hand: a factory reset would wipe the user's Blender extensions."""
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for store in (bpy.data.meshes, bpy.data.armatures, bpy.data.actions, bpy.data.materials,
                  bpy.data.images, bpy.data.lights, bpy.data.cameras):
        for block in list(store):
            store.remove(block)


results = {}
for ext in ('glb', 'fbx'):
    clear()
    path = str(OUT / (STEM + '.' + ext))
    if ext == 'glb':
        bpy.ops.import_scene.gltf(filepath=path)
    else:
        bpy.ops.import_scene.fbx(filepath=path, use_image_search=False)
    armature = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
    # The glTF importer adds a helper mesh for bone display; count only skinned meshes.
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH' and o.find_armature() is armature]
    assert len(armature.data.bones) == bone_count, (ext, len(armature.data.bones), bone_count)
    assert ADDED <= set(armature.data.bones.keys()), ext
    assert all(name in bpy.data.objects for name in MOUNTS), ext
    loaded = survey(armature, meshes)
    drift = max(abs(a - b) for saved, new in zip(original['bounds'], loaded['bounds']) for a, b in zip(saved, new))
    mount_drift = max((bpy.data.objects[name].matrix_world.translation - Vector(original['mounts'][name])).length
                      for name in MOUNTS)
    assert loaded['triangles'] <= measurements['triangle_limit'], (ext, loaded['triangles'])
    assert drift < .004, (ext, drift, loaded['bounds'])
    assert mount_drift < .004, (ext, mount_drift)
    clip_report = {}
    for name, (length, moments) in original_motion.items():
        got_length, got = motion(armature)[name]
        joint = max((a - b).length for (saved, _), (new, _) in zip(moments, got) for a, b in zip(saved, new))
        fire = max(abs(a - b) for (_, saved), (_, new) in zip(moments, got) for a, b in zip(saved, new))
        assert abs(got_length - length) <= 1.01, (ext, name, got_length, length)
        assert joint < .006, (ext, name, joint)
        assert fire < .06, (ext, name, fire)
        clip_report[name] = {'frames': round(got_length), 'joint_drift_m': round(joint, 5), 'fire_scale_drift': round(fire, 4)}
    textured = sum(1 for m in bpy.data.materials if m.node_tree and any(n.type == 'TEX_IMAGE' and n.image for n in m.node_tree.nodes))
    results[ext] = {'bones': len(armature.data.bones), 'meshes': len(meshes), 'triangles': loaded['triangles'],
                    'materials': len(bpy.data.materials), 'textured_materials': textured,
                    'takes': sorted(a.name.split('|')[-1] for a in bpy.data.actions),
                    'pose_bounds_drift_m': drift, 'mount_drift_m': mount_drift,
                    'height_m': loaded['bounds'][2][1], 'clips': clip_report}
    print('ROUNDTRIP', ext, results[ext], flush=True)

((MOTION if ANIMATED else PROOF) / 'verification.json').write_text(json.dumps({
    'source': {'bones': bone_count, 'meshes': part_count, 'triangles': original['triangles'],
               'max_bone_influences': max_influences, 'skin_groups': skin_groups},
    'exports': results,
}, indent=2) + '\n', encoding='utf-8')
print('VERIFIED', flush=True)
