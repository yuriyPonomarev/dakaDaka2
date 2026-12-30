"""Put the owner's eight Mixamo motions on the knight unchanged and give it the sword.

Every body and finger bone takes its rotation from the downloaded FBX. The
only horizontal hip drift is removed, as Mixamo's in-place option would, so
the AI keeps steering the character. The greatsword is held the way the
Mixamo catalogue previews carry it: rigidly in the right fist, guard just
above the index finger, flats of the blade parallel to the palm, the left
hand lower on the same grip. One constant hand-to-sword offset is used for
every frame of every clip, so nothing about the hands is re-posed. The one
exception is the near-horizontal circle of High Spin, where both arms are
lowered together at the shoulders so the sword turns at the knight's eye level.

Run: blender -b SourceArt/Original/OathbrokenKnight/OathbrokenKnight-Motion.blend
     --python Tools/Art/OathbrokenKnight/greatsword_mixamo.py -- <downloads> [<out>] [--probe]
"""
import hashlib
import json
import math
from pathlib import Path
import sys

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree

ROOT = Path.cwd()
arguments = [a for a in sys.argv[sys.argv.index('--') + 1:]]
PROBE = '--probe' in arguments
arguments = [a for a in arguments if a != '--probe']
SOURCE = Path(arguments[0]).resolve()
OUT = Path(arguments[1]).resolve() if len(arguments) > 1 else ROOT / 'SourceArt/LocalOnly/Models/OathbrokenKnight/greatsword'
sys.path.insert(0, str(ROOT / 'Tools/Art/BellKeeper'))
from motion import Pose

MOTIONS = {
    'Idle': 'Idle', 'Retreat': 'Walk', 'Advance': 'Walk (1)',
    'Attack': 'Slash', 'Spin': 'High Spin Attack', 'Hit': 'Impact',
    'Aggro': 'Power Up', 'Heavy': 'Casting',
}
LOOPS = frozenset(('Idle', 'Retreat', 'Advance'))
# Centre of the right fist below the guard: half the knuckle span plus the
# thickness of the index finger against the quillons.
FIST_BELOW_GUARD = .047

scene = bpy.context.scene
rig = next(obj for obj in scene.objects if obj.type == 'ARMATURE')
body = [obj for obj in scene.objects if obj.type == 'MESH'
        and any(mod.type == 'ARMATURE' and mod.object == rig for mod in obj.modifiers)]
if rig.animation_data:
    for track in rig.animation_data.nla_tracks:
        track.mute = True
death_action = bpy.data.actions['Death']
socket_rest = rig.data.bones['SwordSocket'].matrix_local.copy()
to_rig = rig.matrix_world.inverted()


def rest_points(word):
    obj = next(o for o in body if o.name.startswith('Greatsword |') and word in o.name)
    return np.array([(to_rig @ obj.matrix_world @ v.co)[:] for v in obj.data.vertices])


# Sword geometry in the armature rest space, where SwordSocket binds it.
quillons = rest_points('arched quillons')
blade = rest_points('ridged double-edged blade')
grip = rest_points('leather-bound grip')
guard = quillons.mean(axis=0)
distance = np.linalg.norm(blade - guard, axis=1)
tip = blade[np.argsort(-distance)[:4]].mean(axis=0)
shaft0 = (tip - guard) / np.linalg.norm(tip - guard)
across = blade - blade.mean(axis=0)
across -= np.outer(across @ shaft0, shaft0)
edge0 = np.linalg.svd(across, full_matrices=False)[2][0]
flat0 = np.cross(shaft0, edge0)
along = (grip - guard) @ shaft0
grip_top, grip_bottom = float(along.max()), float(along.min())
right_on_sword = guard + shaft0 * (grip_top - FIST_BELOW_GUARD)
sword_frame = np.column_stack((shaft0, np.cross(flat0, shaft0), flat0))

mapping = {'Hips': 'Hips', 'Spine': 'Spine', 'Chest': 'Spine2', 'Neck': 'Neck', 'Head': 'Head'}
limbs = {'Shoulder': 'Shoulder', 'UpperArm': 'Arm', 'LowerArm': 'ForeArm', 'Hand': 'Hand',
         'UpperLeg': 'UpLeg', 'LowerLeg': 'Leg', 'Foot': 'Foot', 'Toes': 'ToeBase'}
fingers = ('Thumb', 'Index', 'Middle', 'Ring', 'Little')
for side, word in (('L', 'Left'), ('R', 'Right')):
    mapping.update({name + '_' + side: word + canonical for name, canonical in limbs.items()})
    for digit in fingers:
        for segment in range(1, 4):
            mapping[f'{digit}{segment}_{side}'] = f'{word}Hand{"Pinky" if digit == "Little" else digit}{segment}'
mapping = {bone.name: mapping[bone.name] for bone in rig.data.bones if bone.name in mapping}
authored_rotation = rig.matrix_world.to_quaternion()
rig.animation_data_clear()
for action in list(bpy.data.actions):
    if action != death_action:
        bpy.data.actions.remove(action)


def read_motion(path):
    existing = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(path), use_image_search=False)
    imported = set(bpy.data.objects) - existing
    source = next(obj for obj in imported if obj.type == 'ARMATURE')
    action = source.animation_data.action
    first, last = map(round, action.frame_range)
    if scene.render.fps != 30 or scene.render.fps_base != 1:
        raise ValueError(f'{path.name} must be a 30 fps Mixamo export')
    bones = {bone.name.rsplit(':', 1)[-1]: bone for bone in source.pose.bones}
    missing = sorted(target for target, name in mapping.items() if name not in bones)
    if missing:
        raise ValueError(f'{path.name} lacks {missing}')
    rest = {target: source.matrix_world @ bones[name].bone.matrix_local for target, name in mapping.items()}
    hip_rest = rest['Hips'].translation.copy()
    frames = []
    for frame in range(first, last + 1):
        scene.frame_set(frame)
        rotations = {}
        for target, name in mapping.items():
            world = source.matrix_world @ bones[name].matrix
            rotations[target] = (authored_rotation.inverted() @ world.to_quaternion()
                                 @ rest[target].to_quaternion().inverted() @ authored_rotation)
        hips = authored_rotation.inverted() @ ((source.matrix_world @ bones['Hips'].matrix).translation - hip_rest)
        frames.append((rotations, hips))
    for obj in imported:
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.actions.remove(action)
    global mixamo_hand_rest
    mixamo_hand_rest = rest['Hand_R'].to_quaternion()
    return frames


def in_place(frames):
    """Remove only the straight-line horizontal travel of the hips."""
    first, last = frames[0][1], frames[-1][1]
    result = []
    for index, (rotations, hips) in enumerate(frames):
        trend = first.lerp(last, index / max(1, len(frames) - 1))
        result.append((rotations, Vector((hips.x - trend.x, hips.y - trend.y, hips.z))))
    return result


def pose_frame(rotations, hips):
    pose = Pose(rig)
    pose.bones['Hips'].location = pose.local_rest['Hips'].to_3x3().inverted() @ hips
    for target, rotation in rotations.items():
        pose.turn(target, rotation)
    return pose


def fist(pose, side):
    """Grip centre inside the closed fingers and palm normal, in armature space."""
    point = lambda name: pose.world(f'{name}_{side}').translation
    knuckles = [point(digit + '1') for digit in fingers[1:]]
    centre = sum(knuckles, Vector()) / len(knuckles)
    wrist = pose.world('Hand_' + side).translation
    palm = (knuckles[0] - knuckles[-1]).cross(centre - wrist).normalized()
    return centre.lerp(point('Middle2'), .38), palm


# Measure both fists in the right hand's own space over every downloaded frame.
motions = {}
right_grip, palms, left_offsets, left_turns, left_fists = [], [], [], [], []
for name, title in MOTIONS.items():
    path = SOURCE / f'OathbrokenKnight-Mixamo-Mapped@Great Sword {title}.fbx'
    if not path.is_file():
        raise FileNotFoundError(path)
    rig.animation_data_clear()
    frames = in_place(read_motion(path))
    motions[name] = (path, frames)
    for rotations, hips in frames:
        pose = pose_frame(rotations, hips)
        to_hand = pose.world('Hand_R').inverted()
        rotation = to_hand.to_3x3()
        grip_r, palm_r = fist(pose, 'R')
        grip_l = fist(pose, 'L')[0]
        right_grip.append(to_hand @ grip_r)
        palms.append(rotation @ palm_r)
        left_offsets.append((name, to_hand @ grip_l - to_hand @ grip_r))
        left_turns.append(to_hand.to_quaternion() @ pose.world('Hand_L').to_quaternion())
        left_fists.append(pose.world('Hand_L').inverted() @ grip_l)

grip_point = sum(right_grip, Vector()) / len(right_grip)
palm = sum(palms, Vector()).normalized()
# Blade direction fitted earlier to the visible blade in 84 Mixamo catalogue
# frames, expressed in the Mixamo right-hand bone space.
PREVIEW_AXIS = Vector((.796855, .595907, -.099584))
trace = (rig.data.bones['Hand_R'].matrix_local.to_quaternion().inverted() @ mixamo_hand_rest @ PREVIEW_AXIS).normalized()
# The left hand, wherever it holds the grip below the right one, gives the same
# line from the motion itself. Walk and Impact let go with the left hand.
on_grip = [o for _, o in left_offsets if o.dot(-trace) > .04 and (o - trace * o.dot(trace)).length < .06]
fitted = -sum((o.normalized() for o in on_grip), Vector()).normalized()
angle = lambda a, b: math.degrees(a.angle(b))


def left_hand_report(axis):
    result = {}
    for name in MOTIONS:
        offsets = [o for n, o in left_offsets if n == name]
        lateral = [(o - axis * o.dot(axis)).length for o in offsets]
        result[name] = {'left_from_axis_cm_median': round(100 * float(np.median(lateral)), 1),
                        'left_from_axis_cm_min': round(100 * min(lateral), 1),
                        'left_below_right_cm_median': round(-100 * float(np.median([o.dot(axis) for o in offsets])), 1)}
    return result


# Average of the catalogue trace and the motion's own two-handed grip.
axis = (trace + fitted).normalized()
report = {
    'grip_point_hand': grip_point[:], 'palm_hand': palm[:], 'axis_hand': axis[:],
    'frames_with_left_hand_on_grip': len(on_grip), 'frames': len(left_offsets),
    'angle_trace_to_left_hand_fit': angle(trace, fitted),
    'angle_axis_to_palm_normal': angle(axis, palm),
    'grip_top_m': grip_top, 'grip_bottom_m': grip_bottom,
    'left_hand': left_hand_report(axis),
}
if PROBE:
    for label, candidate in (('trace', trace), ('fitted', fitted), ('average', axis)):
        print('PROBE', label, json.dumps(left_hand_report(candidate)), flush=True)
print('PROBE', json.dumps(report), flush=True)
if PROBE:
    raise SystemExit(0)

# Constant placement of the sword in the right hand's bone space.
flat = (palm - axis * palm.dot(axis)).normalized()
hand_frame = np.column_stack((axis[:], flat.cross(axis)[:], flat[:]))
rotation = Matrix((hand_frame @ sword_frame.T).tolist())
in_hand = rotation.to_4x4()
in_hand.translation = grip_point - rotation @ Vector(right_on_sword)
socket_in_hand = in_hand @ socket_rest

# Owner request, 30 November: in the two-handed clips the left fist stays on
# the grip. Its place and turn on the handle relative to the right hand are the
# medians of the frames where the motion itself holds the grip; frames that drift
# off it are pulled back by arm IK, fully within 20 cm, fading out by 35 cm.
# Walk and Impact let go on purpose and are left as downloaded.
PIN_DEBUG = [] if __import__('os').environ.get('PIN_DEBUG') else None
PIN_CLIPS = ('Idle', 'Advance', 'Attack', 'Spin', 'Aggro', 'Heavy')
holding = [index for index, (_, o) in enumerate(left_offsets)
           if o.dot(-trace) > .04 and (o - trace * o.dot(trace)).length < .06]
left_on_axis = axis * float(np.median([left_offsets[i][1].dot(axis) for i in holding]))
turns = np.array([tuple(left_turns[i]) for i in holding])
turns[turns @ turns[0] < 0] *= -1
left_turn = Quaternion(tuple(turns.sum(axis=0))).normalized()
left_fist = sum((left_fists[i] for i in holding), Vector()) / len(holding)

# Helper bones for the Unity swing bake: guard centre and point of the blade.
helpers = {'BladeBase': Vector(guard), 'BladeTip': Vector(tip)}
bpy.context.view_layer.objects.active = rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for name, position in helpers.items():
    bone = rig.data.edit_bones.get(name) or rig.data.edit_bones.new(name)
    bone.head = position
    bone.tail = position + Vector((0, 0, .025))
    bone.parent = rig.data.edit_bones['SwordSocket']


# Owner request, 30 November: a pale light trail behind the blade in the three
# attacks, after the owner's reference clip: a translucent pale-blue smear across
# the blade's last five frames, widest at the blade, narrowing towards the tip
# along the tail. It is baked into the clips. Each trail bone under SwordSocket
# holds the sword's pose from k/3 frames earlier (a third of a frame, so the arc
# stays round at 28 m/s), and a ribbon rigidly skinned to those bones spans
# their blades. Outside the fast part of a strike every trail bone sits on the
# sword, so the ribbon has no area and draws nothing.
TRAIL_FRAMES = 5
TRAIL_STEPS = 3                # samples per frame
TRAIL_SAMPLES = TRAIL_FRAMES * TRAIL_STEPS + 1
TRAIL_BONES = [f'Trail_{k:02d}' for k in range(TRAIL_SAMPLES)]
TRAIL_INNER = (.18, .92)       # inner edge along the blade (0 guard, 1 tip): newest and oldest sample
TRAIL_ALPHA = .45
TRAIL_INNER_ALPHA = .2         # inner edge opacity relative to the tip edge
TRAIL_COLOUR = (.80, .90, 1.)  # sRGB
TRAIL_TIP_SPEED = 12.          # m/s: around the contact window the trail runs while the tip is this fast (the cut, not the windup)
# The Unity builder's contact windows (EmberdelveOathbrokenKnight.Contact), normalised clip time.
TRAIL_CONTACT = {'Attack': (.430, .560), 'Spin': (.214, .665), 'Heavy': (.465, .500)}
for name in TRAIL_BONES:
    bone = rig.data.edit_bones.get(name) or rig.data.edit_bones.new(name)
    bone.head = Vector(guard)
    bone.tail = Vector(tip)
    bone.roll = 0.
    bone.parent = rig.data.edit_bones['SwordSocket']
bpy.ops.object.mode_set(mode='OBJECT')


def build_trail_mesh():
    length = float(np.linalg.norm(tip - guard))
    verts, alphas = [], []
    for k in range(TRAIL_SAMPLES):
        age = k / (TRAIL_SAMPLES - 1)
        along = TRAIL_INNER[0] + (TRAIL_INNER[1] - TRAIL_INNER[0]) * age
        opacity = TRAIL_ALPHA * (1. - age) ** 1.5
        verts += [Vector(guard) + Vector(shaft0) * (length * along), Vector(tip)]
        alphas += [opacity * TRAIL_INNER_ALPHA, opacity]
    faces = [(2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2) for k in range(TRAIL_SAMPLES - 1)]
    mesh = bpy.data.meshes.new('Blade trail')
    mesh.from_pydata(verts, [], faces)
    mesh.materials.append(bpy.data.materials.get('Blade trail') or bpy.data.materials.new('Blade trail'))
    colours = mesh.color_attributes.new('Col', 'BYTE_COLOR', 'POINT')
    for index, alpha in enumerate(alphas):
        colours.data[index].color_srgb = (*TRAIL_COLOUR, alpha)
    obj = bpy.data.objects.new('Blade trail', mesh)
    scene.collection.objects.link(obj)
    obj.parent = rig
    obj.matrix_parent_inverse = Matrix()
    obj.matrix_basis = Matrix()
    for k, name in enumerate(TRAIL_BONES):
        obj.vertex_groups.new(name=name).add([2 * k, 2 * k + 1], 1., 'REPLACE')
    obj.modifiers.new('Armature', 'ARMATURE').object = rig
    return obj


trail_object = build_trail_mesh()


# Owner request, 30 November: in High Spin the sword and hands circle at the
# knight's eye level instead of above the helmet. Only the near-horizontal part
# of the spin is lowered. Both hands move straight down by the same distance and
# keep their orientation, so the two-handed grip stays rigid; each elbow is
# re-solved from its own downloaded position, keeping the forearm twist.
SPIN_CIRCLE_ELEVATION = 30.
lining = next(o for o in body if o.name.startswith('Helm | dark recessed visor lining'))
eye_rest = Vector(np.mean([(to_rig @ lining.matrix_world @ v.co)[:] for v in lining.data.vertices], axis=0))
eye_in_head = rig.data.bones['Head'].matrix_local.inverted() @ eye_rest
# The helmet's surface in the head bone's space. Blade, fists and forearms are
# sampled every centimetre against it (a vertex test misses a blade crossing a
# large low-poly face); a point behind a face counts as inside the helmet.
head_inverse = rig.data.bones['Head'].matrix_local.inverted()
helmet_points, helmet_faces = [], []
for o in body:
    if o.name.split(' |')[0] not in ('Helm', 'Helmet', 'Visor'):
        continue
    offset = len(helmet_points)
    helmet_points += [head_inverse @ (to_rig @ o.matrix_world @ v.co) for v in o.data.vertices]
    helmet_faces += [[offset + i for i in poly.vertices] for poly in o.data.polygons]
helmet_tree = BVHTree.FromPolygons(helmet_points, helmet_faces)


def swing(pose, name, child, target):
    """Turn a bone by the smallest rotation that points it at the target."""
    world = pose.world(name)
    head = world.translation.copy()
    turn = (pose.world(child).translation - head).rotation_difference(target - head)
    rest = pose.bones[name].bone.matrix_local.to_quaternion()
    pose.turn(name, turn @ world.to_quaternion() @ rest.inverted())
    pose.cached.clear()


def reach_arm(pose, side, target, rotation):
    """Two-bone IK of one arm to a wrist target from the arm's current bend,
    then the hand set to the given world rotation."""
    upper, lower, hand = (f'{part}_{side}' for part in ('UpperArm', 'LowerArm', 'Hand'))
    shoulder = pose.world(upper).translation.copy()
    elbow = pose.world(lower).translation.copy()
    wrist = pose.world(hand).translation.copy()
    first, second = (elbow - shoulder).length, (wrist - elbow).length
    line = target - shoulder
    reach = min(max(line.length, abs(first - second) + 1e-4), first + second - 1e-4)
    unit = line.normalized()
    along = (first ** 2 - second ** 2 + reach ** 2) / (2 * reach)
    bend = elbow + (target - wrist) - shoulder
    bend = (bend - bend.dot(unit) * unit).normalized()
    swing(pose, upper, lower, shoulder + unit * along + bend * math.sqrt(max(0., first ** 2 - along ** 2)))
    swing(pose, lower, hand, shoulder + unit * reach)
    rest = pose.bones[hand].bone.matrix_local.to_quaternion()
    pose.turn(hand, rotation @ rest.inverted())
    pose.cached.clear()


def lower_arms(pose, shift):
    if shift is None or shift.length < 1e-6:
        return
    for side in 'LR':
        hand = pose.world(f'Hand_{side}')
        reach_arm(pose, side, hand.translation + shift, hand.to_quaternion())


def pin_left(pose, strength=1.):
    """Pull the left fist onto its place on the grip; returns how far it was."""
    right = pose.world('Hand_R')
    target_fist = right @ (grip_point + left_on_axis)
    now = fist(pose, 'L')[0]
    off = (now - target_fist).length
    weight = 1. if off <= .20 else 0. if off >= .35 else .5 + .5 * math.cos(math.pi * (off - .20) / .15)
    weight *= strength
    if weight <= 0:
        return off
    rotation = right.to_quaternion() @ left_turn
    wrist = target_fist - rotation @ left_fist
    current = pose.world('Hand_L')
    if PIN_DEBUG is not None and len(PIN_DEBUG) < 3:
        PIN_DEBUG.append({'turn_norm': left_turn.magnitude, 'now': now[:], 'target_fist': target_fist[:], 'wrist_target': wrist[:],
                          'wrist': current.translation[:], 'left_fist': left_fist[:], 'left_on_axis': left_on_axis[:],
                          'shoulder': pose.world('UpperArm_L').translation[:]})
    reach_arm(pose, 'L', current.translation.lerp(wrist, weight), current.to_quaternion().slerp(rotation, weight))
    if PIN_DEBUG is not None and len(PIN_DEBUG) <= 3:
        PIN_DEBUG[-1]['wrist_after'] = pose.world('Hand_L').translation[:]
    return off


# Owner request, 30 November: the knight walks hunched (trunk 18-19 degrees
# forward against -3 at rest). In both walks the pelvis tilts back about the
# line through the two hip joints, so the legs and feet keep their exact motion;
# the head keeps its world orientation so the gaze does not rise. The idle
# stance (29 degrees) follows at the owner's request; there both hands also keep
# their world place, so the guarded sword does not swing back with the chest.
WALK_STRAIGHTEN = {'Advance': (12., False), 'Retreat': (12., False), 'Idle': (20., True)}
# The attacks, the hit reaction and the rise begin and end in the downloaded
# guard (the Idle pose). The same straightening is applied at their first and
# last frames and fades out over GUARD_FADE frames, so idle and those ends match
# exactly while the blows themselves stay as downloaded.
GUARD_CLIPS = ('Attack', 'Spin', 'Heavy', 'Hit', 'Aggro')
GUARD_REACH = .53
# The pull of the grip towards the chest (owner, 30 Nov: "do not press the sword to the body") is off.
GUARD_ARM_REACH = None
GUARD_FADE = 10


def guard_weight(index, count):
    edge = min(index, count - 1 - index)
    return 0. if edge >= GUARD_FADE else .5 + .5 * math.cos(math.pi * edge / GUARD_FADE)


def trunk_lean(pose):
    v = pose.world('Neck').translation - pose.world('Spine').translation
    return math.degrees(math.atan2(-v.y, v.z))


def straighten(pose, degrees, keep_hands=False):
    hands = {side: pose.world(f'Hand_{side}').copy() for side in 'RL'}
    bends = {side: (hands[side].translation - pose.world(f'UpperArm_{side}').translation).length for side in 'RL'}
    left = pose.world('UpperLeg_L').translation.copy()
    right = pose.world('UpperLeg_R').translation.copy()
    pivot = (left + right) / 2
    axis = (left - right).normalized()
    keep = {name: pose.world(name).to_quaternion() for name in ('UpperLeg_L', 'UpperLeg_R', 'Head')}
    hips = pose.world('Hips').copy()
    before = trunk_lean(pose)
    for sign in (1., -1.):
        turn = Matrix.Rotation(math.radians(sign * degrees), 4, axis)
        moved = Matrix.Translation(pivot) @ turn @ Matrix.Translation(-pivot) @ hips
        pose.bones['Hips'].matrix_basis = pose.base('Hips').inverted() @ moved
        pose.cached.clear()
        if trunk_lean(pose) < before:
            break
    for name, rotation in keep.items():
        rest = pose.bones[name].bone.matrix_local.to_quaternion()
        pose.turn(name, rotation @ rest.inverted())
        pose.cached.clear()
    miss = 0.
    if keep_hands:
        # Owner request, 30 November: the guard sword as low as downloaded. The grip takes back its downloaded
        # turn exactly, so the sword has its original angle; the two fists, as one rigid grip, return towards
        # their downloaded place as far as the arms reach while keeping a slight bend (GUARD_REACH, against
        # 0.545 m arm length): straight, locked arms could not keep both fists on the handle.
        carried = {side: pose.world(f'Hand_{side}').copy() for side in 'RL'}
        shoulders = {side: pose.world(f'UpperArm_{side}').translation.copy() for side in 'RL'}
        limits = {side: max(bends[side], GUARD_REACH) for side in 'RL'}

        def placed(k):
            right = hands['R'].to_quaternion()
            at = carried['R'].translation.lerp(hands['R'].translation, k)
            move = Matrix.Translation(at) @ right.to_matrix().to_4x4() @ carried['R'].inverted()
            return {side: move @ carried[side] for side in 'RL'}

        low, high = 0., 1.
        if any((placed(1.)[side].translation - shoulders[side]).length > limits[side] + 1e-3 for side in 'RL'):
            for _ in range(14):
                k = (low + high) / 2
                fits = all((placed(k)[side].translation - shoulders[side]).length <= limits[side] + 1e-3 for side in 'RL')
                low, high = (k, high) if fits else (low, k)
            high = low
        target = placed(high)
        # Then the whole grip comes horizontally closer to the chest until both elbows bend to about 110 degrees
        # (GUARD_ARM_REACH): nearly straight arms hanging along the upright body looked cramped (owner, 30 Nov).
        chest = (shoulders['L'] + shoulders['R']) / 2
        inward = chest - (target['L'].translation + target['R'].translation) / 2
        inward.z = 0
        if GUARD_ARM_REACH is not None and inward.length > 1e-4:
            inward.normalize()
            too_far = lambda t: any((target[side].translation + inward * t - shoulders[side]).length > GUARD_ARM_REACH
                                    for side in 'RL')
            low, high = 0., .3
            if too_far(0.):
                if too_far(high):
                    low = high
                else:
                    for _ in range(14):
                        middle = (low + high) / 2
                        low, high = (middle, high) if too_far(middle) else (low, middle)
                    low = high
                for side in 'RL':
                    target[side] = Matrix.Translation(inward * low) @ target[side]
        for side in 'RL':
            reach_arm(pose, side, target[side].translation, target[side].to_quaternion())
        miss = max((pose.world(f'Hand_{side}').translation - hands[side].translation).length for side in 'RL')
    return before, trunk_lean(pose), miss


# Owner request, 30 November: the shoulder blades are spread in every clip. The
# downloaded clavicles swing the shoulder joints together (down to 0.08 m apart
# in the vertical strike against 0.35 at rest), so the arms look narrow at the
# base. The clavicles now set the shoulders SHOULDER_SPREAD wider than
# downloaded and never nearer than SHOULDER_MIN; the hands keep their place on
# the sword, so the blows and their damage paths are unchanged.
SHOULDER_CLIPS = ('Idle', 'Advance', 'Retreat', 'Attack', 'Spin', 'Heavy', 'Hit', 'Aggro')
SHOULDER_SPREAD = .06
SHOULDER_MIN = .32


def widen_shoulders(pose):
    left = pose.world('UpperArm_L').translation.copy()
    right = pose.world('UpperArm_R').translation.copy()
    width = (left - right).length
    wanted = max(width + SHOULDER_SPREAD, SHOULDER_MIN)
    hands = {side: pose.world(f'Hand_{side}').copy() for side in 'RL'}
    across = (left - right).normalized()
    joints = {'L': left, 'R': right}
    bases = {side: pose.world(f'Shoulder_{side}').translation.copy() for side in 'RL'}
    arms = {side: (pose.world(f'LowerArm_{side}').translation - joints[side]).length
            + (hands[side].translation - pose.world(f'LowerArm_{side}').translation).length for side in 'RL'}
    gap = wanted - width
    # Less spread where it would straighten an arm to its full length: a locked arm cannot keep the fist on the grip.
    for _ in range(8):
        for side, sign in (('L', 1.), ('R', -1.)):
            reach = (joints[side] - bases[side]).length
            target = bases[side] + ((joints[side] + across * sign * gap / 2) - bases[side]).normalized() * reach
            swing(pose, f'Shoulder_{side}', f'UpperArm_{side}', target)
        if all((hands[side].translation - pose.world(f'UpperArm_{side}').translation).length <= arms[side] - .012
               for side in 'RL') or gap < .002:
            break
        gap *= .7
    for side, hand in hands.items():
        reach_arm(pose, side, hand.translation, hand.to_quaternion())
    return width, (pose.world('UpperArm_L').translation - pose.world('UpperArm_R').translation).length


# Owner request, 30 November: the arms looked cramped, with elbows pressed to
# the ribs in the guard and squeezing the helmet in the vertical strike. Each
# arm turns about its own shoulder-to-wrist line until the elbow is at least
# ELBOW_OUTSIDE beyond its shoulder joint, by at most ELBOW_FLARE_MAX degrees.
# The wrists, the hands and the sword do not move.
ELBOW_CLIPS = ('Idle', 'Advance', 'Retreat', 'Attack', 'Spin', 'Heavy', 'Hit', 'Aggro')
ELBOW_OUTSIDE = .05
ELBOW_FLARE_MAX = 45.


def flare_elbows(pose):
    left = pose.world('UpperArm_L').translation.copy()
    right = pose.world('UpperArm_R').translation.copy()
    middle = (left + right) / 2
    across = (left - right).normalized()
    turned = {}
    for side, sign in (('L', 1.), ('R', -1.)):
        upper, lower, hand = (f'{part}_{side}' for part in ('UpperArm', 'LowerArm', 'Hand'))
        shoulder = pose.world(upper).translation.copy()
        elbow = pose.world(lower).translation.copy()
        wrist = pose.world(hand).translation.copy()
        rotation = pose.world(hand).to_quaternion()
        line = wrist - shoulder
        if line.length < 1e-4:
            continue
        wanted = (shoulder - middle).dot(across) * sign + ELBOW_OUTSIDE
        outside = lambda point: (point - middle).dot(across) * sign
        if outside(elbow) >= wanted:
            turned[side] = 0.
            continue
        best = None
        for direction in (1., -1.):
            for step in range(1, int(ELBOW_FLARE_MAX) + 1):
                angle = math.radians(step) * direction
                moved = shoulder + Quaternion(line.normalized(), angle) @ (elbow - shoulder)
                if outside(moved) >= wanted or step == int(ELBOW_FLARE_MAX):
                    gain = outside(moved) - outside(elbow)
                    if gain > 0 and (best is None or (outside(moved) >= wanted, -step) > (best[2], -best[1])):
                        best = (moved, step, outside(moved) >= wanted)
                    break
        if best is None:
            turned[side] = 0.
            continue
        swing(pose, upper, lower, best[0])
        swing(pose, lower, hand, wrist)
        rest = pose.bones[hand].bone.matrix_local.to_quaternion()
        pose.turn(hand, rotation @ rest.inverted())
        pose.cached.clear()
        turned[side] = float(best[1])
    return turned


# Owner report, 30 November: in the vertical strike the hands squeeze the
# helmet as the sword goes behind the head. The grip moves away from the head
# until fists and forearms clear the helmet surface by HEAD_CLEARANCE; the
# shifts are worked out first and smoothed over the clip.
HEAD_CLEAR_CLIPS = ('Heavy',)
HEAD_CLEARANCE = .10


def arm_state(pose):
    hand = pose.world('Hand_R') @ in_hand
    hands = [pose.world(f'Hand_{side}').translation.copy() for side in 'RL']
    elbows = [pose.world(f'LowerArm_{side}').translation.copy() for side in 'RL']
    return (hand @ Vector(guard), hand @ Vector(tip), None, hands, elbows, pose.world('Head').inverted())


def head_clear_shifts(name, frames):
    raw = []
    for index, (rotations, hips) in enumerate(frames):
        pose = pose_frame(rotations, hips)
        if guard_weight(index, len(frames)) > 0:
            straighten(pose, WALK_STRAIGHTEN['Idle'][0] * guard_weight(index, len(frames)), True)
        level_gaze(pose)
        pin_left(pose)
        widen_shoulders(pose)
        pin_left(pose)
        shift = Vector()
        for _ in range(4):
            probe = pose_frame(rotations, hips)
            if guard_weight(index, len(frames)) > 0:
                straighten(probe, WALK_STRAIGHTEN['Idle'][0] * guard_weight(index, len(frames)), True)
            level_gaze(probe)
            pin_left(probe)
            widen_shoulders(probe)
            pin_left(probe)
            lower_arms(probe, shift)
            gaps = helmet_gaps(arm_state(probe))
            gap = min(gaps['fists'], gaps['forearms'])
            if gap >= HEAD_CLEARANCE:
                break
            head = probe.world('Head').translation
            middle = sum((probe.world(f'Hand_{side}').translation for side in 'RL'), Vector()) / 2
            away = middle - head
            away.z = max(away.z, 0.)
            if away.length < 1e-4:
                away = Vector((0, -1, 0))
            shift += away.normalized() * (HEAD_CLEARANCE - gap)
        raw.append(shift)
    held = [max(raw[max(0, i - 3):i + 4], key=lambda v: v.length) for i in range(len(raw))]
    smooth = [sum(held[max(0, i - 3):i + 4], Vector()) / len(held[max(0, i - 3):i + 4]) for i in range(len(held))]
    # Never so far that an arm locks straight: a locked arm cannot keep its fist on the grip.
    for index, (rotations, hips) in enumerate(frames):
        while smooth[index].length > .005 and not arms_bent(rotations, hips, index, len(frames), smooth[index]):
            smooth[index] = smooth[index] * .85
    return smooth


def arms_bent(rotations, hips, index, count, shift):
    probe = pose_frame(rotations, hips)
    if guard_weight(index, count) > 0:
        straighten(probe, WALK_STRAIGHTEN['Idle'][0] * guard_weight(index, count), True)
    level_gaze(probe)
    pin_left(probe)
    widen_shoulders(probe)
    lower_arms(probe, shift)
    pin_left(probe)
    return all((probe.world(f'Hand_{side}').translation - probe.world(f'UpperArm_{side}').translation).length
               <= probe.bones[f'UpperArm_{side}'].bone.length + probe.bones[f'LowerArm_{side}'].bone.length - .012
               for side in 'RL')


# Owner request, 30 November: the head no longer looks down. In every clip the
# neck takes GAZE_NECK_SHARE of the nod and the head the rest, so the face
# looks level, at the eyes of a player standing in front; the turn of the head
# to the sides is kept. At most GAZE_MAX degrees per frame.
GAZE_NECK_SHARE = .4
GAZE_MAX = 50.
head_forward = rig.data.bones['Head'].matrix_local.to_quaternion().inverted() @ Vector((0, -1, 0))


def level_gaze(pose):
    """Raise (or lower) the face to level; returns the pitch before and after, degrees, + = up."""
    def pitch():
        look = pose.world('Head').to_quaternion() @ head_forward
        return math.degrees(math.asin(max(-1., min(1., look.z / look.length)))), look

    def raise_by(name, degrees):
        look = pitch()[1]
        axis = look.cross(Vector((0, 0, 1)))
        if axis.length < 1e-6 or abs(degrees) < 1e-3:
            return
        # A turn about forward x up by a positive angle lifts the forward direction.
        turn = Quaternion(axis.normalized(), math.radians(degrees))
        world = pose.world(name).to_quaternion()
        rest = pose.bones[name].bone.matrix_local.to_quaternion()
        pose.turn(name, turn @ world @ rest.inverted())
        pose.cached.clear()

    before = pitch()[0]
    correction = max(-GAZE_MAX, min(GAZE_MAX, -before))
    raise_by('Neck', correction * GAZE_NECK_SHARE)
    raise_by('Head', before + correction - pitch()[0])
    return before, pitch()[0]


def spin_state(rotations, hips, shift):
    pose = pose_frame(rotations, hips)
    level_gaze(pose)
    pin_left(pose)
    widen_shoulders(pose)
    flare_elbows(pose)
    pin_left(pose)
    lower_arms(pose, shift)
    hand = pose.world('Hand_R') @ in_hand
    base, point = hand @ Vector(guard), hand @ Vector(tip)
    head = pose.world('Head')
    eye = head @ eye_in_head
    hands = [pose.world(f'Hand_{side}').translation.copy() for side in 'RL']
    elbows = [pose.world(f'LowerArm_{side}').translation.copy() for side in 'RL']
    return base, point, eye, hands, elbows, head.inverted()


def to_helmet(into_head, a, b):
    """Smallest signed distance from the segment to the helmet surface (negative inside)."""
    a, b = into_head @ a, into_head @ b
    steps = max(2, int((b - a).length / .01) + 1)
    best = float('inf')
    for i in range(steps):
        p = a.lerp(b, i / (steps - 1))
        found, normal, _, distance = helmet_tree.find_nearest(p)
        if found is None:
            continue
        # The helmet is open below, so only a point close behind a face is inside.
        signed = -distance if distance < .16 and (p - found).dot(normal) < 0 else distance
        best = min(best, signed)
    return best


def helmet_gaps(state):
    base, point, _, hands, elbows, helmet = state
    return {'blade': to_helmet(helmet, base, point), 'fists': to_helmet(helmet, *hands),
            'forearms': min(to_helmet(helmet, e, h) for e, h in zip(elbows, hands))}


def segment_distance(p, a, b):
    ab = b - a
    t = min(1., max(0., (p - a).dot(ab) / ab.length_squared))
    return (a + ab * t - p).length, a + ab * t


SPIN_EASE_FRAMES = 3
# Hands stay above the chin, the blade and fists clear the helmet.
HANDS_BELOW_EYE = .12
# Half the blade's width or a fist's or forearm's thickness, plus 3 cm.
HELMET_CLEARANCE = {'blade': .06, 'fists': .08, 'forearms': .08}


def grip_change(rotations, hips, shift):
    before = spin_state(rotations, hips, None)[3]
    after = spin_state(rotations, hips, shift)[3]
    return ((after[1] - after[0]) - (before[1] - before[0])).length


SPIN_DEBUG = None


def feasible(rotations, hips, shift):
    state = spin_state(rotations, hips, shift)
    base, point, eye, hands = state[:4]
    gaps = helmet_gaps(state)
    reasons = [part for part in gaps if gaps[part] < HELMET_CLEARANCE[part]]
    if shift.z < 0 and min(h.z for h in hands) < eye.z - HANDS_BELOW_EYE:
        reasons.append('chin')
    if not reasons and grip_change(rotations, hips, shift) > .001:
        reasons.append('grip')
    if SPIN_DEBUG:
        print('SPINDBG', [round(v, 2) for v in shift], round((base.z + point.z) / 2 - eye.z, 3), reasons,
              {k: round(v, 3) for k, v in gaps.items()}, flush=True)
    if reasons:
        return None
    return (base.z + point.z) / 2 - eye.z


# Weight against a jump of the hands between neighbouring frames.
SPIN_STEADY = 1.
SIDEWAYS = [Vector()] + [Vector((math.cos(a), math.sin(a), 0)) * r
                         for r in (.05, .1, .15, .2, .25, .3, .35, .4, .45) for a in np.arange(0, math.tau, math.tau / 8)]


def candidates(rotations, hips):
    """Every hand shift on the grid that keeps the helmet clear and the grip
    intact, with its cost: blade height off the eyes, plus a little for moving
    the hands sideways."""
    found = []
    for down in np.arange(0., .73, .03):
        for side in SIDEWAYS:
            shift = Vector((0, 0, -down)) + side
            height = feasible(rotations, hips, shift)
            if height is not None:
                found.append((shift, height ** 2 + .3 * side.length_squared))
    return found or [(Vector(), 0.)]


def steady_path(frames, first, last):
    """The cheapest sequence of shifts over the circle, jumps included, from and
    back to the downloaded pose (dynamic programming over the grid)."""
    global SPIN_DEBUG
    if __import__('os').environ.get('SPIN_DEBUG'):
        SPIN_DEBUG = True
        rotations, hips = frames[int(__import__('os').environ['SPIN_DEBUG']) - 1]
        base, point, eye, hands = spin_state(rotations, hips, None)[:4]
        print('SPINDBG eye', eye[:], 'hands', hands[0][:], hands[1][:], 'base', base[:], 'tip', point[:], flush=True)
        candidates(rotations, hips)
        raise SystemExit(0)
    options = [candidates(*frames[i]) for i in range(first, last)]
    points = [np.array([s[:] for s, _ in o]) for o in options]
    costs = [np.array([c for _, c in o]) for o in options]
    total = costs[0] + SPIN_STEADY * np.sum(points[0] ** 2, axis=1)
    back = []
    for k in range(1, len(options)):
        jump = np.sum((points[k][:, None, :] - points[k - 1][None, :, :]) ** 2, axis=2)
        step = total[None, :] + SPIN_STEADY * jump
        back.append(np.argmin(step, axis=1))
        total = costs[k] + np.min(step, axis=1)
    total = total + SPIN_STEADY * np.sum(points[-1] ** 2, axis=1)
    pick = [int(np.argmin(total))]
    for k in range(len(options) - 1, 0, -1):
        pick.append(int(back[k - 1][pick[-1]]))
    pick.reverse()
    return [options[k][i][0] for k, i in enumerate(pick)]


def eye_level_drops(frames):
    excess = lambda r, h: (lambda s: (s[0].z + s[1].z) / 2 - s[2].z)(spin_state(r, h, None))
    above = []
    for rotations, hips in frames:
        base, point, eye = spin_state(rotations, hips, None)[:3]
        along = point - base
        elevation = math.degrees(math.asin(along.z / along.length))
        above.append(abs(elevation) <= SPIN_CIRCLE_ELEVATION and excess(rotations, hips) > 0)
    # The circle is the longest run of near-horizontal frames above the eyes.
    runs, start = [], None
    for index, flag in enumerate(above + [False]):
        if flag and start is None:
            start = index
        elif not flag and start is not None:
            runs.append((start, index))
            start = None
    first, last = max(runs, key=lambda run: run[1] - run[0])
    drops = [Vector() for _ in frames]
    drops[first:last] = steady_path(frames, first, last)
    # Ease the arms down into the circle and back up out of it, never so far
    # that an arm cannot keep both fists on the grip.
    for step in range(1, SPIN_EASE_FRAMES + 1):
        weight = .5 - .5 * math.cos(math.pi * (1 - step / (SPIN_EASE_FRAMES + 1)))
        for index, edge in ((first - step, first), (last - 1 + step, last - 1)):
            if not 0 <= index < len(frames):
                continue
            shift = drops[edge] * weight
            while shift.length > .005 and grip_change(*frames[index], shift) > .001:
                shift *= .85
            drops[index] = shift
    table = []
    for index, ((rotations, hips), drop) in enumerate(zip(frames, drops)):
        before = spin_state(rotations, hips, None)
        state = spin_state(rotations, hips, drop)
        base, point, eye, hands = state[:4]
        gaps = helmet_gaps(state)
        table.append({
            'frame': index + 1, 'shift_m': [round(v, 3) for v in drop],
            'grip_change_mm': round(1000 * ((hands[1] - hands[0]) - (before[3][1] - before[3][0])).length, 2),
            'blade_mid_above_eye_m': round((base.z + point.z) / 2 - eye.z, 3),
            'before_m': round((before[0].z + before[1].z) / 2 - before[2].z, 3),
            'helmet_gap_m': {part: round(gap, 3) for part, gap in gaps.items()},
        })
    return drops, table


def set_linear(action):
    for layer in action.layers:
        for strip in layer.strips:
            for curve in strip.channelbag(action.slots[0]).fcurves:
                for key in curve.keyframe_points:
                    key.interpolation = 'LINEAR'


def bake(name, frames, drops=None):
    global slips, leans, widths, flares, clear_shifts, gazes
    slips, leans, widths, flares, gazes = [], [], [], [], []
    clear_shifts = head_clear_shifts(name, frames) if name in HEAD_CLEAR_CLIPS else None
    if clear_shifts:
        evidence.setdefault('head_clear_shift_m', {})[name] = round(max(v.length for v in clear_shifts), 3)
    take = bpy.data.actions.new(name)
    take.use_fake_user = True
    rig.animation_data_create().action = take
    previous = {}
    for index, (rotations, hips) in enumerate(frames):
        frame = index + 1
        scene.frame_set(frame)
        pose = pose_frame(rotations, hips)
        if name in WALK_STRAIGHTEN:
            leans.append(straighten(pose, *WALK_STRAIGHTEN[name]))
        elif name in GUARD_CLIPS and guard_weight(index, len(frames)) > 0:
            straighten(pose, WALK_STRAIGHTEN['Idle'][0] * guard_weight(index, len(frames)), True)
        gazes.append(level_gaze(pose))
        if name in PIN_CLIPS:
            # The left fist goes to its place on the grip first, so the shoulder spread is measured against it.
            pin_left(pose)
        if name in SHOULDER_CLIPS:
            widths.append(widen_shoulders(pose))
        if name in HEAD_CLEAR_CLIPS and clear_shifts and clear_shifts[index].length > 1e-4:
            lower_arms(pose, clear_shifts[index])
        if name in ELBOW_CLIPS:
            flares.append(flare_elbows(pose))
        if name in PIN_CLIPS:
            slips.append(pin_left(pose))
        elif name == 'Hit' and guard_weight(index, len(frames)) > 0:
            # The hit reaction lets go of the grip, but starts and ends in the guard with both fists on it.
            pin_left(pose, guard_weight(index, len(frames)))
        if drops:
            lower_arms(pose, drops[index])
        pose.bones['SwordSocket'].matrix_basis = pose.base('SwordSocket').inverted() @ pose.world('Hand_R') @ socket_in_hand
        for bone in rig.pose.bones:
            current = bone.rotation_quaternion.copy()
            prior = previous.get(bone.name)
            if prior is not None and current.dot(prior) < 0:
                current.negate()
                bone.rotation_quaternion = current
            previous[bone.name] = current
            if bone.name in helpers:
                continue
            if bone.name in TRAIL_BONES:
                # On the sword (no area); bake_trail keys the strikes afterwards.
                bone.matrix_basis = Matrix()
            bone.keyframe_insert(data_path='rotation_quaternion', frame=frame, group=bone.name)
            if bone.name in ('Hips', 'SwordSocket') or bone.name in TRAIL_BONES:
                bone.keyframe_insert(data_path='location', frame=frame, group=bone.name)
    set_linear(take)
    if name in TRAIL_CONTACT:
        evidence.setdefault('blade_trail', {})[name] = bake_trail(name, len(frames))
        set_linear(take)
    return take


def bake_trail(name, count):
    """Keys the trail bones of one attack. Bone k holds the sword's pose k/3 frames
    earlier, never before the trail starts. When the strike ends the tail shortens
    back onto the blade over TRAIL_FRAMES frames instead of hanging in the air."""
    socket = rig.pose.bones['SwordSocket']
    unbind = socket_rest.inverted()
    poses = {}

    def pose_at(step):  # step = 3 * (frame - 1) + sub-step: socket pose at frame 1 + step/3
        if step not in poses:
            whole, part = divmod(step, TRAIL_STEPS)
            scene.frame_set(1 + whole, subframe=part / TRAIL_STEPS)
            poses[step] = socket.matrix.copy()
        return poses[step]

    tips = [pose_at(TRAIL_STEPS * i) @ unbind @ Vector(tip) for i in range(count)]
    speed = [0.] + [(tips[i] - tips[i - 1]).length * 30. for i in range(1, count)]
    lo, hi = TRAIL_CONTACT[name]
    start = max(1, round(1 + lo * (count - 1)))
    end = min(count, round(1 + hi * (count - 1)))
    contact = (start, end)
    while start > 2 and speed[start - 2] >= TRAIL_TIP_SPEED:
        start -= 1
    while end < count and speed[end] >= TRAIL_TIP_SPEED:
        end += 1
    previous = {}
    for frame in range(1, count + 1):
        now = TRAIL_STEPS * (frame - 1)
        first = TRAIL_STEPS * (start - 1)
        # Tail length in steps: grows from the start, full during the cut, shrinks after the end.
        reach = max(0, min(now - first, TRAIL_SAMPLES - 1 - TRAIL_STEPS * max(0, frame - end)))
        live = start <= frame <= end + TRAIL_FRAMES
        scene.frame_set(frame)
        for k, bone_name in enumerate(TRAIL_BONES):
            bone = rig.pose.bones[bone_name]
            if live:
                bone.matrix = pose_at(now - min(k, reach)) @ unbind @ rig.data.bones[bone_name].matrix_local
            else:
                bone.matrix_basis = Matrix()
            current = bone.rotation_quaternion.copy()
            prior = previous.get(bone_name)
            if prior is not None and current.dot(prior) < 0:
                current.negate()
                bone.rotation_quaternion = current
            previous[bone_name] = current
            bone.keyframe_insert(data_path='rotation_quaternion', frame=frame, group=bone_name)
            bone.keyframe_insert(data_path='location', frame=frame, group=bone_name)
    return {'frames': [start, end], 'contact_frames': list(contact), 'clip_frames': count,
            'seconds': round((end - start + TRAIL_FRAMES) / 30., 3),
            'peak_tip_speed_mps': round(max(speed[start - 1:end]), 1)}


evidence = {
    'method': 'body and fingers copied from the FBX; horizontal hip trend removed; '
              'sword fixed in the right hand with one constant offset',
    'blade_metres': float(np.linalg.norm(tip - guard)), 'grip': report,
    'sword_in_right_hand': [list(row) for row in socket_in_hand], 'sources': {},
}
if PIN_DEBUG is not None:
    rotations, hips = motions['Attack'][1][0]
    pin_left(pose_frame(rotations, hips))
    print('PINDEBUG', json.dumps(PIN_DEBUG), flush=True)
    raise SystemExit(0)
spin_drops, evidence['spin_eye_level'] = eye_level_drops(motions['Spin'][1])
built = []
for name, (path, frames) in motions.items():
    rig.animation_data_clear()
    built.append(bake(name, frames, spin_drops if name == 'Spin' else None))
    if gazes:
        evidence.setdefault('gaze_pitch_deg', {})[name] = {
            'before_min': round(min(a for a, _ in gazes), 1), 'before_mean': round(float(np.mean([a for a, _ in gazes])), 1),
            'after_min': round(min(b for _, b in gazes), 1), 'after_max': round(max(b for _, b in gazes), 1)}
    if flares:
        evidence.setdefault('elbow_flare_deg', {})[name] = {
            side: {'max': max(f.get(side, 0.) for f in flares),
                   'frames_turned': sum(1 for f in flares if f.get(side, 0.) > 0)} for side in 'LR'}
    if widths:
        evidence.setdefault('shoulder_width_m', {})[name] = {
            'before_min': round(min(a for a, _ in widths), 3), 'after_min': round(min(b for _, b in widths), 3)}
    if leans:
        evidence.setdefault('walk_trunk_lean_deg', {})[name] = {
            'before_mean': round(float(np.mean([a for a, _, _ in leans])), 1),
            'after_mean': round(float(np.mean([b for _, b, _ in leans])), 1),
            'after_max': round(max(b for _, b, _ in leans), 1),
            'hand_miss_max_cm': round(100 * max(m for _, _, m in leans), 2)}
    if slips:
        evidence.setdefault('left_fist_pinned', {})[name] = {
            'max_off_grip_cm': round(100 * max(slips), 1), 'median_off_grip_cm': round(100 * float(np.median(slips)), 1),
            'frames_beyond_20cm': sum(1 for off in slips if off > .20)}
    evidence['sources'][name] = {
        'file': path.name, 'sha256': hashlib.sha256(path.read_bytes()).hexdigest(), 'frames': len(frames),
    }
    print(name, len(frames), flush=True)

rig.animation_data.action = built[0]
rig.animation_data.action_slot = built[0].slots[0]
scene.frame_set(1)
scene.frame_start = 1
scene.frame_end = max(round(action.frame_range[1]) for action in built)
bpy.ops.object.select_all(action='DESELECT')
for obj in (rig, *body, trail_object):
    obj.hide_set(False)
    obj.select_set(True)
bpy.context.view_layer.objects.active = rig
rig.name = 'OathbrokenKnight'
OUT.mkdir(parents=True, exist_ok=True)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'OathbrokenKnight-GreatSword.blend'))
bpy.ops.export_scene.fbx(
    filepath=str(OUT / 'OathbrokenKnight-GreatSword.fbx'),
    use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
    axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
    bake_anim=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
    bake_anim_simplify_factor=0.0, mesh_smooth_type='FACE', use_triangles=True, path_mode='COPY', embed_textures=True,
)
(OUT / 'motion-sources.json').write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')
