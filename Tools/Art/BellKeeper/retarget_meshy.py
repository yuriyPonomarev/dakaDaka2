"""Bake the owner's Meshy Mixamo takes onto the original DakaDaka v4 rig.

Run through Invoke-Blender.ps1 with the supplied ZIP path. The original
Blender scene supplies the mesh, material, weights and bind skeleton.
"""
import hashlib
import json
from math import asin, atan2, degrees, radians, sqrt
from pathlib import Path
import sys
from zipfile import ZipFile

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

ROOT = Path.cwd()
BASE = ROOT / 'SourceArt/Original/BellKeeper'
CANONICAL = BASE / 'BellKeeper-anatomy-v4.blend'
STEM = 'Skeleton-v4-Retargeted-Meshy'
PROOF = ROOT / 'Logs/acceptance/skeleton-v4-meshy-retarget'
ARCHIVE = Path(sys.argv[sys.argv.index('--') + 1]).resolve()
PROBE = '--probe' in sys.argv[sys.argv.index('--') + 2:]
SIDES = [('L', 'Left'), ('R', 'Right')]
REVERSED = {
    'Walk_Forward_with_Bow_1': 'Walk_Backward_with_Bow_1',
    'Walk_Forward_with_Sword_Shield': 'Walk_Backward_with_Sword_Shield',
}
FLOOR_FALLS = {'Dead', 'Shot_and_Slow_Fall_Backward'}
ARCHERY = {'Archery_Aim_with_Lateral_Scan', 'Archery_Shot', 'Archery_Shot_1',
           'Archery_Shot_2', 'Draw_and_Shoot_from_Back_1', 'Walk_Forward_with_Bow_Aimed'}
FRONT = Vector((0, -1, 0))
UP = Vector((0, 0, 1))
SHA = lambda path: hashlib.sha256(path.read_bytes()).hexdigest()

PROOF.mkdir(parents=True, exist_ok=True)
with ZipFile(ARCHIVE) as archive:
    take, = [item for item in archive.infolist() if item.filename.endswith('_All_animation.fbx')]
    fbx = PROOF / Path(take.filename).name
    fbx.write_bytes(archive.read(take))

bpy.ops.wm.open_mainfile(filepath=str(CANONICAL), use_scripts=False)
scene = bpy.context.scene
target = next(o for o in scene.objects if o.type == 'ARMATURE')
body = scene.objects['AnatomicalSkeleton']
target.animation_data_clear()
for bone in target.pose.bones:
    bone.matrix_basis = Matrix.Identity(4)
    bone.rotation_mode = 'QUATERNION'
bpy.context.view_layer.update()
original_objects = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=str(fbx), use_image_search=False)
donors = set(bpy.data.objects) - original_objects
source = next(o for o in donors if o.type == 'ARMATURE')
source_body = next(o for o in donors if o.type == 'MESH')
source_actions = list(bpy.data.actions)
assert scene.render.fps == 60 and scene.render.fps_base == 1

source_names = {b.name.rsplit(':', 1)[-1]: b.name for b in source.data.bones}
source_rest = {short: source.matrix_world @ source.data.bones[full].matrix_local
               for short, full in source_names.items()}
rest = {b.name: target.matrix_world @ b.matrix_local for b in target.data.bones}
parents = {b.name: b.parent.name if b.parent else None for b in target.data.bones}
local = {name: rest[parent].inverted() @ rest[name] if parent else rest[name]
         for name, parent in parents.items()}
source_position = {n: m.translation for n, m in source_rest.items()}
rest_position = {n: m.translation for n, m in rest.items()}
rest_rotation = {n: m.to_quaternion() for n, m in rest.items()}
source_inverse = {n: m.to_quaternion().inverted() for n, m in source_rest.items()}
local_inverse = {n: m.to_quaternion().inverted() for n, m in local.items()}

mapping = {'Hips': 'Hips', 'Spine': 'Spine', 'Chest': 'Spine2', 'Neck': 'Neck', 'Head': 'Head'}
limbs = {'Shoulder': 'Shoulder', 'UpperArm': 'Arm', 'LowerArm': 'ForeArm',
         'Hand': 'Hand', 'UpperLeg': 'UpLeg', 'LowerLeg': 'Leg', 'Foot': 'Foot', 'Toes': 'ToeBase'}
for side, source_side in SIDES:
    mapping.update({part + '_' + side: source_side + donor for part, donor in limbs.items()})

def frame(primary, secondary):
    x = primary.normalized()
    z = x.cross(secondary).normalized()
    return Matrix((x, z.cross(x), z)).transposed().to_quaternion()

def direction(positions, start, end):
    return positions[end] - positions[start]

reference = dict(rest_rotation)
for side, donor in SIDES:
    # Reconcile the approved A-pose with the wider source arm spread. Directions
    # use connected joint centres because several FBX display tails are offset.
    for start, end in [('UpperArm', 'LowerArm'), ('LowerArm', 'Hand'),
                       ('UpperLeg', 'LowerLeg'), ('LowerLeg', 'Foot'), ('Foot', 'Toes')]:
        a, b = start + '_' + side, end + '_' + side
        neutral = UP if start == 'Foot' else FRONT
        own_axis = frame(direction(rest_position, a, b), neutral)
        mesh_axis = frame(direction(source_position, mapping[a], mapping[b]), neutral)
        reference[a] = mesh_axis @ own_axis.inverted() @ rest_rotation[a]
    hand = 'Hand_' + side
    source_hand = donor + 'Hand'
    # The right hand and two left fingers have source helper chains instead of
    # Mixamo names. Their bind knuckles establish palm roll, independent of
    # the source skin or whether those helpers have animation curves.
    index, little, middle = ('Bone_048', 'Bone_044', 'Bone_056') if side == 'L' else (
        'Bone_076', 'Bone_072', 'Bone_084')
    own_palm = frame(direction(rest_position, hand, 'Middle1_' + side),
                     direction(rest_position, 'Little1_' + side, 'Index1_' + side))
    donor_palm = frame(direction(source_position, source_hand, middle),
                       direction(source_position, little, index))
    reference[hand] = donor_palm @ own_palm.inverted() @ rest_rotation[hand]

finger_axes = {}
for finger, donor, count in [('Thumb', 'Thumb', 2), ('Middle', 'Middle', 3), ('Little', 'Pinky', 3)]:
    for segment in range(1, count + 1):
        dst = f'{finger}{segment}_L'
        src = f'LeftHand{donor}{segment}'
        finger_reference = reference['Hand_L'] @ rest_rotation['Hand_L'].inverted() @ rest_rotation[dst]
        finger_axes[dst] = (src, finger_reference.inverted() @ source_rest[src].to_quaternion())

class ContactSkin:
    """Evaluate the actual weighted vertices used for floor contact."""
    def __init__(self, mesh, rest_matrices, arms, parts):
        groups = {group.index: group.name.rsplit(':', 1)[-1] for group in mesh.vertex_groups}
        self.vertices = []
        index_by_bone = {}
        for vertex in mesh.data.vertices:
            weights = [(groups[group.group], group.weight) for group in vertex.groups
                       if groups[group.group] in arms and group.weight > 0]
            if not weights or (parts and max(weights, key=lambda w: w[1])[0] not in parts):
                continue
            world = mesh.matrix_world @ vertex.co
            index = len(self.vertices)
            self.vertices.append(world.z)
            total = sum(weight for _, weight in weights)
            for bone, weight in weights:
                samples, values = index_by_bone.setdefault(bone, ([], []))
                samples.append(index)
                local_point = rest_matrices[bone].inverted() @ world
                values.append((*local_point, 1.0))
                values[-1] = tuple(x * weight / total for x in values[-1])
        if not self.vertices:
            raise ValueError(f'No contact vertices in {mesh.name} for {parts}')
        self.samples = {bone: (indices, np.asarray(values))
                        for bone, (indices, values) in index_by_bone.items()}

    def minimum(self, animated):
        displacement = np.zeros(len(self.vertices))
        for bone, (indices, coordinates) in self.samples.items():
            displacement[indices] += np.einsum('ij,j->i', coordinates, animated[bone][2][:])
        return float(displacement.min())

feet_source = [ContactSkin(source_body, source_rest, source_names, {side + 'Foot', side + 'ToeBase', side + 'Toe_End'})
               for _, side in SIDES]
feet_target = [ContactSkin(body, rest, rest, {'Foot_' + side, 'Toes_' + side}) for side, _ in SIDES]
body_source = ContactSkin(source_body, source_rest, source_names, None)
body_target = ContactSkin(body, rest, rest, None)
floor_source = min(s.minimum(source_rest) for s in feet_source)
bind_floor = min(s.minimum(rest) for s in feet_target)
floor_target = 0.0

def transform(rotation, position):
    result = rotation.to_matrix().to_4x4()
    result.translation = position
    return result

def solve_leg(poses, orientations, side, goal):
    upper, lower, foot, toe = (part + '_' + side for part in ('UpperLeg', 'LowerLeg', 'Foot', 'Toes'))
    start = poses[upper].translation
    own_knee = poses[lower].translation
    line = goal - start
    axis = line.normalized()
    length1, length2 = local[lower].translation.length, local[foot].translation.length
    reach = max(abs(length1 - length2) + .0001, min(line.length, length1 + length2 - .0001))
    length_along = (length1**2 - length2**2 + reach**2) / (2 * reach)
    radial = own_knee - start
    radial -= axis * radial.dot(axis)
    if radial.length_squared < 1e-8:
        radial = FRONT - axis * FRONT.dot(axis)
    knee = start + axis * length_along + radial.normalized() * sqrt(max(0, length1**2 - length_along**2))
    ankle = start + axis * reach
    for name, next_name, first, last in ((upper, lower, start, knee), (lower, foot, knee, ankle)):
        natural = orientations[name] @ local[next_name].translation
        orientations[name] = natural.rotation_difference(last - first) @ orientations[name]
        poses[name] = transform(orientations[name], first)
    poses[foot] = transform(orientations[foot], ankle)
    poses[toe] = transform(orientations[toe], poses[foot] @ local[toe].translation)
    return (goal - ankle).length

def retarget_frame(donor_pose, anchor, falling):
    hips = donor_pose['Hips'].translation - anchor
    hips.z = rest_position['Hips'].z + donor_pose['Hips'].translation.z - source_position['Hips'].z
    hips.x += rest_position['Hips'].x
    hips.y += rest_position['Hips'].y
    orientations = {dst: donor_pose[src].to_quaternion() @ source_inverse[src] @ reference[dst]
                    for dst, src in mapping.items()}
    for dst, (src, axis) in finger_axes.items():
        # The other FBX finger helpers are static. The canonical fingers keep
        # their bind curl wherever the archive contains no matching take data.
        source_delta = source.pose.bones[source_names[src]].matrix_basis.to_quaternion()
        parent = parents[dst]
        orientations[dst] = orientations[parent] @ local[dst].to_quaternion() @ axis @ source_delta @ axis.inverted()

    poses = {}
    for name, parent in parents.items():
        basis = poses[parent] @ local[name] if parent else rest[name]
        poses[name] = transform(orientations.get(name, basis.to_quaternion()), hips if not parent else basis.translation)

    if falling:
        # Preserve the donor's drop while keeping the original skull, ribcage,
        # pelvis and feet above the same floor when the body lands.
        relative_low = max(0, body_source.minimum(donor_pose) - floor_source)
        lift = floor_target + relative_low - body_target.minimum(poses)
        for matrix in poses.values():
            matrix.translation += Vector((0, 0, lift))
        hips.z += lift
        return poses, hips, 0.0

    source_heights = [max(0, skin.minimum(donor_pose) - floor_source) for skin in feet_source]
    goals, offsets, ceilings = [], [], []
    for i, (side, donor) in enumerate(SIDES):
        ankle = poses['Foot_' + side].translation
        goal = donor_pose[donor + 'Foot'].translation - anchor
        goal.x += rest_position['Hips'].x
        goal.y += rest_position['Hips'].y
        goal.z = floor_target + source_heights[i] + ankle.z - feet_target[i].minimum(poses)
        joint = poses['UpperLeg_' + side].translation
        reach = local['LowerLeg_' + side].translation.length + local['Foot_' + side].translation.length - .001
        dx, dy = goal.x - joint.x, goal.y - joint.y
        ceilings.append(goal.z + sqrt(max(0, reach**2 - dx**2 - dy**2)) - joint.z)
        offsets.append(goal.z - ankle.z)
        goals.append(goal)

    # Blend between the two support feet over two centimetres. Keep the high
    # foot's arc and prevent ankle goals beyond the original leg lengths.
    weight = min(1, max(0, .5 + (source_heights[1] - source_heights[0]) / .04))
    lift = min(offsets[0] * weight + offsets[1] * (1 - weight), *ceilings)
    for matrix in poses.values():
        matrix.translation += Vector((0, 0, lift))
    hips.z += lift
    miss = max(solve_leg(poses, orientations, side, goal) for (side, _), goal in zip(SIDES, goals))
    return poses, hips, miss

def adjust_archery(poses):
    bow = poses['Hand_L'].translation
    draw = poses['Hand_R'].translation
    shoulder = poses['UpperArm_L'].translation
    hand = poses['Hand_L']
    palm_delta = hand.to_quaternion() @ rest_rotation['Hand_L'].inverted()
    palm_length = palm_delta @ direction(rest_position, 'Hand_L', 'Middle1_L').normalized()
    palm_width = palm_delta @ direction(rest_position, 'Little1_L', 'Index1_L')
    palm_width = (palm_width - palm_length * palm_width.dot(palm_length)).normalized()
    thumb_up = UP - palm_length * palm_length.z
    if thumb_up.length_squared > 1e-8:
        thumb_up.normalize()
        twist = atan2(palm_length.dot(palm_width.cross(thumb_up)), palm_width.dot(thumb_up))
        turned = transform(Quaternion(palm_length, twist) @ hand.to_quaternion(), bow)
        change = turned @ hand.inverted()
        forearm = poses['LowerArm_L']
        axis = (bow - forearm.translation).normalized()
        roll = max(-radians(28), min(radians(28), twist * .35))
        poses['LowerArm_L'] = transform(Quaternion(axis, roll) @ forearm.to_quaternion(), forearm.translation)
        poses['Hand_L'] = turned
        for name in left_fingers:
            poses[name] = change @ poses[name]
        palm_width = thumb_up

    direction_to_target = bow - draw
    horizontal = Vector((direction_to_target.x, direction_to_target.y, 0))
    # Resolve the sight line as the bow comes up. In the low draw phase the two
    # wrists do not define a shooting direction, so keep the source head pose.
    factor = max(0, min(1, (bow.z - shoulder.z + .31) / .23))
    factor = factor * factor * (3 - 2 * factor)
    head = poses['Head']
    sight = head.to_quaternion() @ rest_rotation['Head'].inverted() @ FRONT
    if horizontal.length > .1 and factor > 0:
        rise = max(-.36 * horizontal.length, min(.36 * horizontal.length, direction_to_target.z))
        aim = Vector((horizontal.x, horizontal.y, rise)).normalized()
        yaw_error = atan2(sight.cross(aim).z, sight.x * aim.x + sight.y * aim.y)
        neck = poses['Neck']
        neck_turn = max(-radians(36), min(radians(36), yaw_error * .38 * factor))
        poses['Neck'] = transform(Quaternion(UP, neck_turn) @ neck.to_quaternion(), neck.translation)
        eye_turn = Quaternion().slerp(sight.rotation_difference(aim), factor)
        poses['Head'] = transform(eye_turn @ head.to_quaternion(), poses['Neck'] @ local['Head'].translation)
        new_sight = eye_turn @ sight
        sight_error = degrees(new_sight.angle(aim))
    else:
        sight_error = None
    palm_angle = 90 - degrees(asin(min(1, abs(palm_length.cross(palm_width).normalized().z))))
    return palm_angle, sight_error, factor


left_fingers = [name for name, parent in parents.items()
                if name.endswith('_L') and name.startswith(('Thumb', 'Index', 'Middle', 'Ring', 'Little'))]


def sample(action, name):
    source.animation_data.action = action
    source.animation_data.action_slot = action.slots[0]
    start, end = map(round, action.frame_range)
    frames = []
    low, high, misses = float('inf'), float('-inf'), []
    anchor = None
    aiming = []
    for frame_number in range(start, end + 1):
        scene.frame_set(frame_number)
        current = {n: source.matrix_world @ source.pose.bones[full].matrix for n, full in source_names.items()}
        if anchor is None:
            anchor = current['Hips'].translation.copy()
        matrices, hips, miss = retarget_frame(current, anchor, name in FLOOR_FALLS)
        if name in ARCHERY:
            aiming.append(adjust_archery(matrices))
        contact = body_target.minimum(matrices)
        low = min(low, contact)
        high = max(high, contact)
        misses.append(miss)
        channels = {}
        for bone in (*mapping, *finger_axes):
            parent = parents[bone]
            parent_rotation = matrices[parent].to_quaternion() if parent else None
            absolute = matrices[bone].to_quaternion()
            relative = parent_rotation.inverted() @ absolute if parent else absolute
            channels[bone] = local_inverse[bone] @ relative
        frames.append((channels, hips))
    info = {'source_take': name, 'source_range': [start, end], 'frames': len(frames),
            'duration_seconds': round((end - start) / 60, 6),
            'travel_m': [round(value, 5) for value in frames[-1][1] - frames[0][1]],
            'mesh_min_z_m': round(low, 6), 'mesh_lowest_point_peak_m': round(high, 6),
            'max_ankle_goal_error_m': round(max(misses), 6)}
    if aiming:
        sight = [value for _, value, factor in aiming if factor >= .9999 and value is not None]
        info['archery'] = {
            'min_palm_angle_from_floor_deg': round(min(angle for angle, _, _ in aiming), 4),
            'full_aim_frames': len(sight),
            'max_full_aim_sight_error_deg': round(max(sight), 4) if sight else None,
        }
    print(name, info, flush=True)
    return frames, info

def add_curves(bag, path, sequences, group):
    for component, values in enumerate(zip(*sequences)):
        curve = bag.fcurves.new(path, index=component, group_name=group)
        curve.keyframe_points.add(len(values))
        flat = np.empty((len(values), 2), dtype=np.float32)
        flat[:, 0] = np.arange(1, len(values) + 1)
        flat[:, 1] = values
        curve.keyframe_points.foreach_set('co', flat.ravel())
        for key in curve.keyframe_points:
            key.interpolation = 'LINEAR'
        curve.update()

def bake(name, frames):
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    slot = action.slots.new('OBJECT', target.name)
    bag = action.layers.new('Motion').strips.new(type='KEYFRAME').channelbag(slot, ensure=True)
    rotations, hips = zip(*frames)
    for bone in rotations[0]:
        prior = None
        values = []
        for pose in rotations:
            current = pose[bone].normalized()
            if prior is not None:
                current.make_compatible(prior)
            values.append(tuple(current))
            prior = current
        add_curves(bag, target.pose.bones[bone].path_from_id('rotation_quaternion'), values, bone)
    offsets = [tuple(local_inverse['Hips'] @ (position - rest_position['Hips'])) for position in hips]
    add_curves(bag, target.pose.bones['Hips'].path_from_id('location'), offsets, 'Hips')
    return action

motions, report = {}, {}
for action in source_actions:
    name = action.name.split('|')[1]
    if not PROBE or name in {'Walking', 'Archery_Shot_1', 'Dead', 'Walk_Backward_with_Sword_Shield'}:
        motions[name], report[name] = sample(action, name)
for name, base in REVERSED.items():
    if base not in motions:
        continue
    reverse = motions[base][::-1]
    delta = reverse[-1][1] - reverse[0][1]
    delta.z = 0
    motions[name] = [(rotations, hips + delta) for rotations, hips in reverse]
    report[name] = {**report[base], 'reversed_from': base,
                    'travel_m': [-value for value in report[base]['travel_m']]}

for obj in donors:
    bpy.data.objects.remove(obj, do_unlink=True)
for action in source_actions:
    bpy.data.actions.remove(action)
target.name = 'Skeleton_v4'
body.data.calc_loop_triangles()
model = {'vertices': len(body.data.vertices), 'triangles': len(body.data.loop_triangles),
         'bones': len(target.data.bones), 'bind_floor_m': bind_floor, 'animation_floor_m': floor_target,
         'max_influences': max(len([group for group in v.groups if group.weight > 0]) for v in body.data.vertices)}
body_images = {node.image for material in body.data.materials for node in material.node_tree.nodes
               if node.type == 'TEX_IMAGE' and node.image}
assert body_images and all(image.packed_file for image in body_images), 'Canonical texture must travel with scene'
baked = {name: bake(name, frames) for name, frames in motions.items()}
first = baked.get('Idle', baked['Walking'])
target.animation_data_create().action = first
target.animation_data.action_slot = first.slots[0]
scene.frame_start, scene.frame_end = map(round, first.frame_range)
scene.frame_set(1)
bpy.ops.object.select_all(action='DESELECT')
body.select_set(True)
target.select_set(True)
bpy.context.view_layer.objects.active = target
bpy.context.preferences.filepaths.save_version = 0

out = PROOF if PROBE else BASE
stem = STEM + '-Probe' if PROBE else STEM
bpy.ops.wm.save_as_mainfile(filepath=str(out / (stem + '.blend')))
if not PROBE:
    bpy.ops.export_scene.gltf(filepath=str(out / (stem + '.glb')), export_format='GLB',
                             use_selection=True, export_animations=True, export_animation_mode='ACTIONS',
                             export_force_sampling=True, export_frame_range=False,
                             export_optimize_animation_size=True)
    bpy.ops.export_scene.fbx(filepath=str(out / (stem + '.fbx')), use_selection=True,
                             object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                             bake_anim=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
                             bake_anim_simplify_factor=0, path_mode='COPY', embed_textures=True)
(out / (stem + '.json')).write_text(json.dumps({
    'archive': ARCHIVE.name, 'archive_sha256': SHA(ARCHIVE), 'source_fbx_sha256': SHA(fbx),
    'original_blend': CANONICAL.relative_to(ROOT).as_posix(), 'original_blend_sha256': SHA(CANONICAL),
    'fps': 60, 'model': model, 'donor_floor_m': floor_source,
    'bindings': mapping, 'left_fingers': list(finger_axes), 'clips': report,
}, indent=2) + '\n', encoding='utf-8')

