"""Author the Ember Keeper's game clips: Idle, Walk, Attack and Death.

Run from the checkout root after build.py:
    blender -b --factory-startup --python Tools/Art/EmberKeeper/animate.py

Legs and trunk of the walk and the fall come from the owner's v4 clip archive
(Walking, Dead). The stance, the staff arm, the casting arm and every fire
effect are authored here. Effects are driven by bones, so they travel in the
FBX: the scale of `Flame` is the strength of the brazier fire, `FireStream`
is the fire drawn from the bowl to the palm, `Fireball` is the ball in the
hand. All positions below are in armature space; the floor is at FLOOR.

Owner review of the first clips (30 Nov): the staff stands and travels to the
right of the body beside the right leg, not across the middle; its crook is
turned to point where the skeleton looks; the legs must not jerk in the walk.
The game stance below follows that. The concept pose stays as its own take.
"""
from math import acos, atan2, cos, degrees, pi, radians, sin, sqrt, tau
from pathlib import Path
import json
import sys

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

ROOT = Path.cwd()
SOURCE = ROOT / 'SourceArt/Original'
OUT = SOURCE / 'EmberKeeper'
PROOF = ROOT / 'Logs/acceptance/ember-keeper-animation'
PROOF.mkdir(parents=True, exist_ok=True)
sys.path.insert(0, str(ROOT / 'Tools/Art/BellKeeper'))
from motion import Pose

V = Vector
UP = V((0, 0, 1))
AHEAD = V((0, -1, 0))                           # the figure faces -Y
FPS = 60
bpy.ops.wm.open_mainfile(filepath=str(OUT / 'EmberKeeper.blend'), use_scripts=False)
scene = bpy.context.scene
scene.render.fps = FPS
rig = bpy.data.objects['Ember_Keeper']
FLOOR = -rig.matrix_world.translation.z
with bpy.data.libraries.load(str(SOURCE / 'BellKeeper/Skeleton-v4-Retargeted-Meshy.blend'), link=False) as (found, wanted):
    wanted.actions = [name for name in ('Walking', 'Dead') if name in found.actions]
archive = {action.name.split('.')[0]: action for action in wanted.actions}
state = rig.animation_data_create()
for bone in rig.pose.bones:
    bone.rotation_mode = 'QUATERNION'
BONES = [bone.name for bone in rig.pose.bones]
BODY = [name for name in BONES if name not in ('Staff', 'Brazier', 'Flame', 'Mantle_1', 'Mantle_2', 'Mantle_3', 'FireStream', 'Fireball')]
LEGS = [part + side for side in ('_L', '_R') for part in ('UpperLeg', 'LowerLeg', 'Foot', 'Toes')]


def smooth(x):
    x = max(0., min(1., x))
    return x * x * (3 - 2 * x)


def lerp(a, b, t):
    return a + (b - a) * t


def track(keys, t):
    """Eased interpolation through (time, value) keys; values are numbers or vectors."""
    if t <= keys[0][0]:
        return keys[0][1]
    for (t0, a), (t1, b) in zip(keys, keys[1:]):
        if t <= t1:
            return lerp(a, b, smooth((t - t0) / (t1 - t0)))
    return keys[-1][1]


def turn_q(degrees_, axis):
    return Quaternion(V(axis), radians(degrees_))


# ------------------------------------------------------------ sampled poses
def sample(action, frame):
    """Evaluated local transforms of every bone at a (fractional) frame of an action."""
    state.action = action
    if action.slots:
        state.action_slot = action.slots[0]
    scene.frame_set(int(frame), subframe=frame - int(frame))
    posed = rig.evaluated_get(bpy.context.evaluated_depsgraph_get()).pose.bones
    return {name: (posed[name].location.copy(), posed[name].rotation_quaternion.copy(), posed[name].scale.copy())
            for name in BONES}


for mesh in (o for o in scene.objects if o.type == 'MESH'):
    for modifier in mesh.modifiers:
        modifier.show_viewport = False            # sampling the rig does not need the skin
CONCEPT = sample(bpy.data.actions['EmberKeeper_Concept_Pose'], 1)
for name in ('FireStream', 'Fireball'):
    CONCEPT[name] = (V(), Quaternion(), V((1, 1, 1)))

pose = Pose(rig)


def load(snapshot, names=None):
    for name in (names or BONES):
        location, rotation, scale = snapshot[name]
        bone = pose.bones[name]
        bone.location, bone.rotation_quaternion, bone.scale = location, rotation, scale
    pose.cached.clear()


def keep():
    return {name: (pose.bones[name].location.copy(), pose.bones[name].rotation_quaternion.copy(), pose.bones[name].scale.copy())
            for name in BONES}


def wp(name):
    return pose.world(name).translation.copy()


def wq(name):
    return pose.world(name).to_quaternion()


def set_q(name, world):
    pose.bones[name].rotation_quaternion = pose.base(name).to_quaternion().inverted() @ world
    pose.cached.clear()


def spin(name, rotation):
    """Rotate a bone by a rotation given in armature space."""
    set_q(name, rotation @ wq(name))


def set_matrix(name, matrix):
    basis = pose.base(name).inverted() @ matrix
    bone = pose.bones[name]
    bone.location, bone.rotation_quaternion, bone.scale = basis.decompose()
    pose.cached.clear()


def rest_head(name):
    return rig.data.bones[name].head_local


def solve(upper, lower, end, target, pole):
    """Two-bone reach: the head of `end` goes to target, the middle joint bends toward pole.

    Returns how much of the full length of the limb the reach uses (1 is a locked-straight limb).
    """
    first = (rest_head(lower) - rest_head(upper)).length
    second = (rest_head(end) - rest_head(lower)).length
    start = wp(upper)
    line = V(target) - start
    reach = min(max(line.length, abs(first - second) + 1e-4), first + second - 1e-4)
    unit = line.normalized()
    along = (first * first - second * second + reach * reach) / (2 * reach)
    bend = V(pole) - start
    bend = (bend - unit * bend.dot(unit)).normalized()
    middle = start + unit * along + bend * sqrt(max(0., first * first - along * along))
    spin(upper, (wp(lower) - start).rotation_difference(middle - start))
    spin(lower, (wp(end) - wp(lower)).rotation_difference(start + unit * reach - wp(lower)))
    return line.length / (first + second)


def frame_of(across, along):
    x = V(across).normalized()
    z = x.cross(V(along)).normalized()
    return Matrix((x, z.cross(x), z)).transposed().to_quaternion()


def hand_frame(side):
    return frame_of(wp('Index1_' + side) - wp('Little1_' + side), wp('Middle1_' + side) - wp('Hand_' + side))


def aim(name, direction):
    bone = pose.bones[name]
    child = bone.children[0].name if bone.children else None
    now = (wp(child) - wp(name)) if child else wq(name) @ V((0, 1, 0))
    spin(name, now.rotation_difference(V(direction)))


def left_hand(fingers, palm, curl):
    """Left hand: where the fingers point, where the palm faces, how far the fingers close."""
    fingers = V(fingers).normalized()
    palm = V(palm)
    palm = (palm - fingers * palm.dot(fingers)).normalized()
    across = palm.cross(fingers).normalized()
    spin('Hand_L', frame_of(across, fingers) @ hand_frame('L').inverted())
    for finger, splay, extra in (('Index', .16, 0), ('Middle', .03, 2), ('Ring', -.10, 5), ('Little', -.24, 9)):
        bend = 0
        for joint, step in enumerate((9, 17, 15), 1):
            bend += (step + extra) * (1 + 3.4 * curl)
            a = radians(min(bend, 250))
            aim(f'{finger}{joint}_L', fingers * cos(a) + palm * sin(a) + across * splay * (1 - curl))
    aim('Thumb1_L', across * .80 + fingers * (.50 - .3 * curl) + palm * (.30 + .6 * curl))
    aim('Thumb2_L', across * (.52 - .3 * curl) + fingers * .78 + palm * (.34 + .9 * curl))


def palm_point(lift=0.):
    """Middle of the left palm, optionally lifted off it along the palm's facing."""
    wrist = wp('Hand_L')
    fingers = wp('Middle1_L') - wrist
    across = wp('Index1_L') - wp('Little1_L')
    facing = -across.cross(fingers).normalized()
    return wrist + fingers * .8 + facing * lift


# ------------------------------------------------------------------- staff
hand_rest = rig.data.bones['Hand_R'].matrix_local
staff_rest = rig.data.bones['Staff'].matrix_local
STAFF_AXIS_IN_HAND = hand_rest.to_3x3().inverted() @ (staff_rest.to_3x3() @ V((0, 1, 0)))
GRIP_IN_HAND = hand_rest.inverted() @ staff_rest.translation
staff_object = next(o for o in scene.objects if o.name.startswith('Crozier'))
staff_axis_rest = (staff_rest.to_3x3() @ V((0, 1, 0))).normalized()
along_staff = [(v.co - staff_rest.translation).dot(staff_axis_rest) for v in staff_object.data.vertices]
GRIP_TO_TIP = -min(along_staff)
hook_offset = rig.data.bones['Brazier'].head_local - staff_rest.translation
HOOK_REST = (hook_offset - staff_axis_rest * hook_offset.dot(staff_axis_rest)).normalized()
HOOK_IN_STAFF = staff_rest.to_quaternion().inverted() @ HOOK_REST
BOWL_IN_FLAME = V((0, .004, 0))                 # the flame bone starts 4 mm under the rim centre


def staff_line():
    grip = wp('Staff')
    axis = (wq('Staff') @ V((0, 1, 0))).normalized()
    return grip, axis, grip - axis * GRIP_TO_TIP


def plant_staff(tip, grip_wish, pole, hook=AHEAD):
    """Right hand holds the staff on the line from a ground point through a wished grip position.

    The staff is turned in the fist so that its crook points along `hook` (by default where the figure faces).
    """
    staff = pose.bones['Staff']
    staff.location, staff.rotation_quaternion = V(), Quaternion()
    pose.cached.clear()
    axis = (V(grip_wish) - V(tip)).normalized()
    grip = V(tip) + axis * GRIP_TO_TIP
    for _ in range(4):
        now = wq('Hand_R')
        hand = (now @ STAFF_AXIS_IN_HAND).rotation_difference(axis) @ now
        forearm = wp('Hand_R') - wp('LowerArm_R')
        u = hand @ V((0, 1, 0))
        u = u - axis * u.dot(axis)
        f = forearm - axis * forearm.dot(axis)
        hand = Quaternion(axis, atan2(u.cross(f).dot(axis), u.dot(f))) @ hand
        solve('UpperArm_R', 'LowerArm_R', 'Hand_R', grip - hand @ GRIP_IN_HAND, pole)
        set_q('Hand_R', hand)
    now_hook = wq('Staff') @ HOOK_IN_STAFF
    wish = V(hook) - axis * V(hook).dot(axis)
    spin('Staff', Quaternion(axis, atan2(now_hook.cross(wish).dot(axis), now_hook.dot(wish))))
    return (staff_line()[2] - V(tip)).length


def free_staff(tip, axis, hook_wish):
    """The staff on its own (the hand has let go): tip position, direction, and where the crook points."""
    axis = V(axis).normalized()
    rotation = staff_axis_rest.rotation_difference(axis)
    hook = rotation @ HOOK_REST
    wish = V(hook_wish) - axis * V(hook_wish).dot(axis)
    rotation = Quaternion(axis, atan2(hook.cross(wish).dot(axis), hook.dot(wish))) @ rotation
    matrix = (rotation @ staff_rest.to_quaternion()).to_matrix().to_4x4()
    matrix.translation = V(tip) + axis * GRIP_TO_TIP
    set_matrix('Staff', matrix)


def hang_brazier(amount=1., side=0., fore=0.):
    """Let the brazier hang plumb under the hook however the staff leans, with a little swing."""
    bone = pose.bones['Brazier']
    bone.rotation_quaternion = Quaternion()
    pose.cached.clear()
    down = (wq('Brazier') @ V((0, 1, 0))).rotation_difference(V((0, 0, -1)))
    spin('Brazier', Quaternion().slerp(down, amount))
    spin('Brazier', turn_q(side, (0, 1, 0)) @ turn_q(fore, (1, 0, 0)))


def bowl_point():
    return wp('Flame') + wq('Flame') @ BOWL_IN_FLAME


# ------------------------------------------------------------- game stance
# Feet and pelvis of the concept pose; the trunk squared to the front, eyes level
# and ahead; the staff planted beside the right foot with its crook pointing
# ahead; the free left arm hanging easy at the side.
load(CONCEPT)
CONCEPT_JOINTS = {name: (wp(name), wq(name)) for name in BONES}
spin('Spine', turn_q(-6, (0, 0, 1)))
spin('Chest', turn_q(-5, (0, 0, 1)))
spin('Neck', turn_q(-8, (0, 0, 1)))
spin('Head', turn_q(-12, (0, 0, 1)) @ turn_q(7, (1, 0, 0)))
right_foot = CONCEPT_JOINTS['Foot_R'][0]
STANCE_TIP = V((right_foot.x - .105, right_foot.y - .195, FLOOR + .002))
plant_staff(STANCE_TIP, V((STANCE_TIP.x + .020, STANCE_TIP.y + .030, 1.215 + FLOOR)), wp('UpperArm_R') + V((-.30, .40, -.45)))
hang_brazier()
solve('UpperArm_L', 'LowerArm_L', 'Hand_L', wp('UpperArm_L') + V((.130, -.085, -.515)), wp('UpperArm_L') + V((.30, .45, -.20)))
left_hand(V((.04, -.22, -1)), V((-1, -.15, 0)), .30)
STANCE = keep()
S = {name: (wp(name), wq(name)) for name in BONES}           # stance: joint positions and orientations
STANCE_GRIP, STANCE_AXIS, STANCE_TIP = staff_line()
STANCE_HOOK = wq('Staff') @ HOOK_IN_STAFF
STANCE_ELBOW_R = wp('UpperArm_R') + V((-.30, .40, -.45))
STANCE_ELBOW_L = wp('UpperArm_L') + V((.30, .45, -.20))
STANCE_FINGERS, STANCE_PALM = V((.04, -.22, -1)), V((-1, -.15, 0))
STREAM_REST = rig.data.bones['FireStream']
STREAM_LENGTH = STREAM_REST.length
print('STANCE grip %s tip %s crook %s bowl %s right foot %s' % tuple(
    tuple(round(x, 3) for x in v) for v in (STANCE_GRIP, STANCE_TIP, STANCE_HOOK, bowl_point(), right_foot)), flush=True)


def plant_feet(knees_forward=.5):
    for side in ('L', 'R'):
        knee = S['LowerLeg_' + side][0] + V((0, -knees_forward, 0))
        solve('UpperLeg_' + side, 'LowerLeg_' + side, 'Foot_' + side, S['Foot_' + side][0], knee)
        set_q('Foot_' + side, S['Foot_' + side][1])


def shift_hips(offset):
    hips = pose.bones['Hips']
    hips.location = STANCE['Hips'][0] + pose.local_rest['Hips'].to_3x3().inverted() @ V(offset)
    pose.cached.clear()


# ------------------------------------------------------------------- fire
def burn(time, strength=1., lean=V((0, 0, 0)), loop=None):
    """Brazier fire: flicker, height and lean of the flame tongues. Strength 0 puts it out."""
    phase = tau * time / loop if loop else time * 5.1
    k = (7, 13, 5) if loop else (1.9, 3.1, 1.3)
    flick = 1 + .13 * sin(k[0] * phase) + .07 * sin(k[1] * phase + 1.1)
    bone = pose.bones['Flame']
    bone.location = V()
    s = max(.001, strength)
    bone.scale = (s * (1 + .05 * sin(k[2] * phase + .5)), s * flick, s * (1 + .05 * cos(k[2] * phase)))
    bone.rotation_quaternion = Quaternion()
    pose.cached.clear()
    sway = V((.10 * sin(k[2] * phase), .08 * cos(k[0] * phase + .4), 1)) + V(lean)
    spin('Flame', (wq('Flame') @ V((0, 1, 0))).rotation_difference(sway))


def hide(name):
    bone = pose.bones[name]
    bone.location, bone.rotation_quaternion, bone.scale = V(), Quaternion(), V((.001, .001, .001))
    pose.cached.clear()


def stream(start, end, thickness, roll):
    """Fire drawn from the bowl to the ball; hidden when thickness is 0."""
    if thickness <= .002 or (end - start).length < .02:
        hide('FireStream')
        return
    rest = STREAM_REST.matrix_local
    axis = (end - start).normalized()
    rotation = (rest.to_quaternion() @ V((0, 1, 0))).rotation_difference(axis) @ rest.to_quaternion()
    rotation = Quaternion(axis, roll) @ rotation
    matrix = Matrix.Translation(start) @ rotation.to_matrix().to_4x4() @ Matrix.Diagonal(
        (thickness, (end - start).length / STREAM_LENGTH, thickness, 1))
    set_matrix('FireStream', matrix)


BALL_RADIUS = .085                              # core of the ball in build.py; arcs and sparks reach further


def ball(position, size, time=0.):
    """The ball of lightning: it tumbles on two axes so its arcs crawl."""
    if size <= .002:
        hide('Fireball')
        return
    rest = rig.data.bones['Fireball'].matrix_local
    tumble = Quaternion(UP, 7.5 * time) @ Quaternion(V((1, 0, 0)), 5.0 * time)
    matrix = Matrix.Translation(position) @ (tumble @ rest.to_quaternion()).to_matrix().to_4x4() @ Matrix.Diagonal((size, size, size, 1))
    set_matrix('Fireball', matrix)


def drape(back=0., side=0.):
    """Sway of the mantle chain, in degrees, growing toward the hem."""
    for index in (1, 2, 3):
        pose.bones['Mantle_%d' % index].rotation_quaternion = Quaternion()
    pose.cached.clear()
    for index, share in ((1, .35), (2, .35), (3, .30)):
        spin('Mantle_%d' % index, turn_q(back * share, (1, 0, 0)) @ turn_q(side * share, (0, 1, 0)))


def easy_left_arm(offset=V((0, 0, 0)), curl=.30):
    solve('UpperArm_L', 'LowerArm_L', 'Hand_L', S['Hand_L'][0] + V(offset), STANCE_ELBOW_L)
    left_hand(STANCE_FINGERS, STANCE_PALM, curl)


# ------------------------------------------------------------------- clips
events = {}


def idle(t):
    """Three-second loop: breathing, weight easing onto the staff, the brazier swinging a little."""
    phase = tau * t
    load(STANCE)
    shift_hips((.006 * sin(phase), .004 * sin(phase + 1.2), -.004 * (1 - cos(phase))))
    plant_feet()
    spin('Chest', turn_q(1.3 * sin(phase), (1, 0, 0)))
    spin('Head', turn_q(2.6 * sin(phase + .9), (0, 0, 1)) @ turn_q(1.0 * sin(2 * phase), (1, 0, 0)))
    plant_staff(STANCE_TIP, STANCE_GRIP + V((.004 * sin(phase), .003 * sin(phase + 1.2), -.003 * (1 - cos(phase)))), STANCE_ELBOW_R)
    hang_brazier(1, 2.2 * sin(phase + .6), 1.4 * sin(2 * phase))
    easy_left_arm((.006 * sin(phase + 2), .010 * sin(phase + .4), .006 * sin(2 * phase)), .30 + .05 * sin(phase + 1))
    drape(.8 * sin(phase + 2.2), .6 * sin(phase + .7))
    burn(t * 3.0, 1., loop=3.0)
    hide('FireStream')
    hide('Fireball')


# -- walk: legs and pelvis of the archive walk, slowed and shortened into a shuffle
WALK_SECONDS = 2.2
WALK_SPEED = .26                                # metres a second: slow, leaning on the staff
walk_source = archive['Walking']
walk_first, walk_last = walk_source.frame_range
WALK_STEPS = 132
walk_raw = [sample(walk_source, walk_first + (walk_last - walk_first) * i / WALK_STEPS) for i in range(WALK_STEPS)]
walk_feet = []
for snapshot in walk_raw:
    load(STANCE)
    load(snapshot, ['Hips'] + LEGS)
    walk_feet.append({side: (wp('Foot_' + side), wq('Foot_' + side), wp('LowerLeg_' + side)) for side in ('L', 'R')}
                     | {'hips': (snapshot['Hips'][0].copy(), wq('Hips'))})
# The archive walk was captured at 30 frames a second and carries noise: its knees change speed
# in steps. Slowed more than twice, those steps show as jerking legs (owner review). Every
# channel the walk takes from it is therefore low-passed over the whole cycle: only the first
# harmonics of the stride are kept, which is smooth at any tempo and still loops exactly.
WALK_HARMONICS = 6


def low_pass(rows):
    spectrum = np.fft.rfft(np.array(rows, dtype=float), axis=0)
    spectrum[WALK_HARMONICS + 1:] = 0
    return np.fft.irfft(spectrum, n=len(rows), axis=0)


def low_pass_turns(turns):
    rows = []
    for turn in turns:
        row = np.array(turn)
        if rows and float(np.dot(row, rows[-1])) < 0:
            row = -row
        rows.append(row)
    return [Quaternion(row).normalized() for row in low_pass(rows)]


walk_noisy = walk_feet
walk_feet = [dict() for _ in range(WALK_STEPS)]
for side in ('L', 'R'):
    ankles = low_pass([f[side][0] for f in walk_noisy])
    turns = low_pass_turns([f[side][1] for f in walk_noisy])
    knees_ = low_pass([f[side][2] for f in walk_noisy])
    for i in range(WALK_STEPS):
        walk_feet[i][side] = (V(ankles[i]), turns[i], V(knees_[i]))
pelvis = low_pass([f['hips'][0] for f in walk_noisy])
pelvis_turns = low_pass_turns([f['hips'][1] for f in walk_noisy])
for i in range(WALK_STEPS):
    walk_feet[i]['hips'] = (V(pelvis[i]), pelvis_turns[i])
ankle_floor = min(f[side][0].z for f in walk_feet for side in ('L', 'R'))
planted = [(i, side) for i, f in enumerate(walk_feet) for side in ('L', 'R') if f[side][0].z < ankle_floor + .012]
source_speed = sum(walk_feet[(i + 1) % WALK_STEPS][side][0].y - walk_feet[i][side][0].y for i, side in planted
                   if walk_feet[(i + 1) % WALK_STEPS][side][0].z < ankle_floor + .012) / max(1, len(planted)) * WALK_STEPS / WALK_SECONDS
STRIDE = min(1., WALK_SPEED / max(source_speed, 1e-3))
mean_y = {side: sum(f[side][0].y for f in walk_feet) / WALK_STEPS for side in ('L', 'R')}
mean_hips = sum((f['hips'][0] for f in walk_feet), V()) / WALK_STEPS
flat_foot = {side: min(walk_feet, key=lambda f: (f[side][0].z, abs(f[side][0].y - mean_y[side])))[side][1] for side in ('L', 'R')}
# The staff strikes the ground as the left foot lands and stays down for 0.58 of the cycle.
airborne = [f['L'][0].z > ankle_floor + .03 for f in walk_feet]
left_lands = next(i for i in range(WALK_STEPS) if airborne[i - 1] and not airborne[i]) / WALK_STEPS
PLANT = .58
WALK_LIFT = .017                                # the flattened feet sat this far under the floor
WALK_HALF_WIDTH = .135                          # each ankle this far from the midline: a steady, smooth track
WALK_TIP_X = -(WALK_HALF_WIDTH + .135)          # the staff travels beside the right leg
WALK_TIP_Y = STANCE_TIP.y - .085                # planted a little ahead, so the elbow stays in front of the cloak
walk_drop = .045                                # how far the pelvis sits down; set below so no leg locks straight


def walk_legs(i, drop, data=None):
    """Pelvis and both legs of walk frame i. Returns the fullest reach of a leg (1 is locked straight)."""
    source = (data or walk_feet)[i]
    hips = pose.bones['Hips']
    raw = source['hips'][0]
    lowered = mean_hips + V(((raw.x - mean_hips.x) * .6, (raw.y - mean_hips.y) * .5, (raw.z - mean_hips.z) * .5))
    hips.location = lowered + pose.local_rest['Hips'].to_3x3().inverted() @ V((0, -.015, WALK_LIFT - drop))
    pose.cached.clear()
    set_q('Hips', source['hips'][1].slerp(S['Hips'][1], .35))
    fullest = 0.
    for side, sign in (('L', 1), ('R', -1)):
        ankle, turn, knee = source[side]
        target = V((sign * WALK_HALF_WIDTH, mean_y[side] + (ankle.y - mean_y[side]) * STRIDE - .01,
                    ankle_floor + WALK_LIFT + (ankle.z - ankle_floor) * min(1., STRIDE * 1.6)))
        fullest = max(fullest, solve('UpperLeg_' + side, 'LowerLeg_' + side, 'Foot_' + side, target,
                                     wp('UpperLeg_' + side) + V((sign * .04, -.60, -.35))))
        set_q('Foot_' + side, flat_foot[side].slerp(turn, min(1., STRIDE * 1.3)))
    return fullest


def knee_angles(drop, data=None):
    result = []
    for i in range(WALK_STEPS):
        load(STANCE)
        walk_legs(i, drop, data)
        result.append([degrees(acos(max(-1, min(1, (wp('UpperLeg_' + s) - wp('LowerLeg_' + s)).normalized().dot(
            (wp('Foot_' + s) - wp('LowerLeg_' + s)).normalized()))))) for s in ('L', 'R')])
    return result


def roughness(angles):
    """Largest change of the knee's frame-to-frame change, in degrees: a jerk shows up as a spike here."""
    return max(abs(angles[i][k] - 2 * angles[i - 1][k] + angles[i - 2][k]) for i in range(WALK_STEPS) for k in (0, 1))


# A leg that reaches its full length snaps straight and bends again a frame later: that is
# a jerk. Sit the pelvis down until the fullest reach leaves a bent knee.
for walk_drop in (.045, .055, .065, .075, .085, .095, .105, .115):
    load(STANCE)
    fullest = max(walk_legs(i, walk_drop) for i in range(WALK_STEPS))
    if fullest <= .972:
        break
knees = knee_angles(walk_drop)
knee_step = max(abs(knees[i][k] - knees[i - 1][k]) for i in range(WALK_STEPS) for k in (0, 1))
rough_before = roughness(knee_angles(walk_drop, walk_noisy))
# How far a planted foot strays from a steady glide over the floor (it should move at the walking speed).
slips = []
for side in ('L', 'R'):
    steps_ = [mean_y[side] + (walk_feet[i][side][0].y - mean_y[side]) * STRIDE for i in range(WALK_STEPS)]
    down_ = [walk_feet[i][side][0].z < ankle_floor + .010 for i in range(WALK_STEPS)]
    per_frame = WALK_SPEED * WALK_SECONDS / WALK_STEPS
    slips += [abs(steps_[i] - steps_[i - 1] - per_frame) for i in range(WALK_STEPS) if down_[i] and down_[i - 1]]
foot_slip = max(slips) * FPS if slips else 0.
print('WALK source speed %.2f m/s, stride kept %.2f, left foot lands at %.2f; pelvis down %.3f m, fullest leg reach %.3f; '
      'knee change per frame at most %.2f deg; knee roughness %.2f deg, before smoothing %.2f; planted foot slips at most %.3f m/s'
      % (source_speed, STRIDE, left_lands, walk_drop, fullest, knee_step, roughness(knees), rough_before, foot_slip), flush=True)
events['Walk'] = {'speed_m_per_s': WALK_SPEED, 'staff_down_at': round(left_lands * WALK_SECONDS, 3),
                  'staff_up_at': round(((left_lands + PLANT) % 1) * WALK_SECONDS, 3),
                  'fullest_leg_reach': round(fullest, 3), 'knee_roughness_deg': round(roughness(knees), 3),
                  'knee_roughness_before_smoothing_deg': round(rough_before, 3), 'planted_foot_slip_m_per_s': round(foot_slip, 4)}


def walk(t):
    i = int(round(t * WALK_STEPS)) % WALK_STEPS
    load(STANCE)
    walk_legs(i, walk_drop)
    u = ((t - left_lands) % 1) / PLANT                   # 0..1 while the staff is down
    down = u < 1
    lean = sin(pi * u) if down else 0.
    # Weight goes onto the staff while it is down: the trunk leans to it, the head stays level.
    spin('Spine', turn_q(7 + 4 * lean, (1, 0, 0)) @ turn_q(-2.5 * lean, (0, 1, 0)))
    spin('Chest', turn_q(2.5 * sin(tau * t + 1.0), (0, 0, 1)))
    spin('Head', turn_q(-(7 + 4 * lean), (1, 0, 0)))
    travel = WALK_SPEED * WALK_SECONDS * PLANT
    if down:
        tip = V((WALK_TIP_X, WALK_TIP_Y - travel / 2 + travel * u, FLOOR + .002))
    else:
        w = (u - 1) / (1 / PLANT - 1)                    # 0..1 while it is carried forward
        tip = V((WALK_TIP_X - .020 * sin(pi * w), WALK_TIP_Y + travel / 2 - travel * smooth(w), FLOOR + .002 + .085 * sin(pi * w)))
    grip = V((WALK_TIP_X + .020, WALK_TIP_Y + .030 + (tip.y - WALK_TIP_Y) * .62, STANCE_GRIP.z - .030 - .022 * lean + (tip.z - FLOOR) * .8))
    plant_staff(tip, grip, wp('UpperArm_R') + V((-.42, .06, -.55)))
    hang_brazier(1, 3.0 * sin(tau * t + .4), 4.5 * sin(tau * t * 2 + 1.3))
    # The free arm swings a little against the legs: forward as the right foot lands.
    swing = cos(tau * (t - left_lands - .5))
    solve('UpperArm_L', 'LowerArm_L', 'Hand_L', wp('UpperArm_L') + V((.125, -.075 - .060 * swing, -.515 + .012 * swing)),
          wp('UpperArm_L') + V((.30, .45, -.20)))
    left_hand(STANCE_FINGERS, STANCE_PALM, .30)
    drape(5 + 2.0 * sin(tau * t * 2 + .8), 1.6 * sin(tau * t + 2.0))
    burn(t * WALK_SECONDS, 1., lean=V((0, .18, 0)), loop=WALK_SECONDS)
    hide('FireStream')
    hide('Fireball')


# -- attack: draw fire out of the bowl with the free hand, wind up, lob it like a grenade
# Owner review of the second clips: the throw must feel heavy, so the whole body throws.
# The weight goes back and down onto the rear leg while the arm swings low and round
# behind; then the hips drive forward, the right foot steps into the throw beside the
# planted staff, the trunk whips over and the weight is caught on that foot. The arc of
# the ball is flatter than before.
ATTACK_SECONDS = 3.1
REACH, GRASP, DRAWN, LOW, WOUND, RELEASE, FOLLOW, SETTLE = .34, .54, 1.06, 1.32, 1.62, 1.80, 2.10, 2.60
THROW_ANGLE_DEG = 24
THROW_RANGE = 8.0                               # metres to where the preview ball comes down (owner: a longer throw; was 5)
STEP = .21                                      # the right foot steps this far forward
STEP_UP, STEP_DOWN = WOUND - .04, RELEASE + .02
STEP_BACK_UP, STEP_BACK_DOWN = SETTLE + .02, ATTACK_SECONDS - .06
HELD = BALL_RADIUS * 1.45                       # the ball floats this far off the palm
events['Attack'] = {'charge_from_s': GRASP, 'charge_to_s': DRAWN, 'release_s': RELEASE,
                    'stream_visible_s': [round(GRASP - .06, 3), round(DRAWN + .08, 3)], 'ball_core_radius_m': BALL_RADIUS,
                    'step_foot_down_s': STEP_DOWN, 'throw_angle_deg': THROW_ANGLE_DEG}
attack_reach = [0.]


def attack(t):
    s = t * ATTACK_SECONDS
    load(STANCE)
    back = track([(0, 0.), (DRAWN, .015), (LOW, .050), (WOUND, .085), (RELEASE, -.090), (FOLLOW, -.135), (SETTLE, -.075),
                  (ATTACK_SECONDS, 0.)], s)
    sink = track([(0, 0.), (DRAWN, -.010), (WOUND, -.055), (RELEASE, -.018), (FOLLOW, -.065), (SETTLE, -.030), (ATTACK_SECONDS, 0.)], s)
    aside = track([(0, 0.), (WOUND, .030), (RELEASE, -.020), (FOLLOW, -.035), (ATTACK_SECONDS, 0.)], s)
    shift_hips((aside, back, sink))
    spin('Hips', turn_q(track([(0, 0.), (DRAWN, -3.), (WOUND, 14.), (RELEASE, -9.), (FOLLOW, -14.), (SETTLE, -6.), (ATTACK_SECONDS, 0.)], s), (0, 0, 1)))
    # The right foot steps into the throw and comes home in the recovery; the left stays planted.
    stride = track([(0, 0.), (STEP_UP, 0.), (STEP_DOWN, 1.), (STEP_BACK_UP, 1.), (STEP_BACK_DOWN, 0.), (ATTACK_SECONDS, 0.)], s)
    lift = .075 * sin(pi * max(0., min(1., (s - STEP_UP) / (STEP_DOWN - STEP_UP)))) \
        + .050 * sin(pi * max(0., min(1., (s - STEP_BACK_UP) / (STEP_BACK_DOWN - STEP_BACK_UP))))
    # The step lands a little inside its line, clear of the foot of the staff.
    inside = .060 * smooth(stride / .25)                # held until the toes are back behind the staff
    for side, offset in (('L', V()), ('R', V((inside, -STEP * stride, lift)))):
        target = S['Foot_' + side][0] + offset
        attack_reach[0] = max(attack_reach[0], solve('UpperLeg_' + side, 'LowerLeg_' + side, 'Foot_' + side, target,
                                                     target + V((0, -.5, .55))))
        set_q('Foot_' + side, S['Foot_' + side][1])
    # Turn to the bowl on the right while the fire is drawn, coil to the left and back, whip over through the throw.
    twist = track([(0, 0.), (GRASP, -9.), (DRAWN, -4.), (LOW, 10.), (WOUND, 25.), (RELEASE, -11.), (FOLLOW, -18.), (SETTLE, -8.),
                   (ATTACK_SECONDS, 0.)], s)
    pitch = track([(0, 0.), (GRASP, 3.), (DRAWN, -3.), (LOW, -8.), (WOUND, -15.), (RELEASE, 13.), (FOLLOW, 25.), (SETTLE, 12.),
                   (ATTACK_SECONDS, 0.)], s)
    for name in ('Spine', 'Chest'):
        spin(name, turn_q(twist / 2, (0, 0, 1)) @ turn_q(pitch / 2, (1, 0, 0)))
    # Eyes on the fire while it is drawn, then level on the target whatever the trunk does.
    on_fire = track([(0, 0.), (REACH, 1.), (DRAWN - .08, 1.), (LOW, 0.), (ATTACK_SECONDS, 0.)], s)
    set_q('Head', S['Head'][1].slerp(turn_q(-27, (0, 0, 1)) @ turn_q(5, (1, 0, 0)) @ S['Head'][1], on_fire))
    # The staff tips the bowl toward the free hand for the draw, then braces the lunge.
    offer = track([(0, 0.), (GRASP, 1.), (DRAWN, 1.), (LOW, 0.), (ATTACK_SECONDS, 0.)], s)
    plant_staff(STANCE_TIP, STANCE_GRIP + V((.035 * offer + aside * .4, back * .62, sink * .5)), STANCE_ELBOW_R,
                hook=V((.45 * offer, -1, 0)))
    throw_swing = track([(0, 0.), (WOUND, -3.), (RELEASE, 9.), (FOLLOW + .12, -8.), (SETTLE, 4.), (ATTACK_SECONDS - .2, -1.5),
                         (ATTACK_SECONDS, 0.)], s)
    hang_brazier(1, 1.5 * sin(tau * s / 1.3), throw_swing)
    bowl = bowl_point()
    shoulder = wp('UpperArm_L')
    home = S['Hand_L'][0]
    # The arm swings like a loaded sling: down past the hip, round behind, over the top.
    wrist = track([(0, home), (REACH, bowl + V((.235, .050, -.030))), (GRASP, bowl + V((.220, .045, -.035))),
                   (DRAWN, bowl + V((.370, .085, -.150))), (LOW, shoulder + V((.230, .060, -.400))),
                   (WOUND, shoulder + V((.260, .330, .060))), (RELEASE, shoulder + V((.100, -.455, .330))),
                   (FOLLOW, shoulder + V((-.070, -.380, -.250))), (SETTLE, shoulder + V((.110, -.240, -.430))),
                   (ATTACK_SECONDS, home)], s)
    elbow = track([(0, STANCE_ELBOW_L), (REACH, shoulder + V((.38, .05, -.42))), (DRAWN, shoulder + V((.40, .08, -.42))),
                   (LOW, shoulder + V((.45, .35, -.20))), (WOUND, shoulder + V((.60, .15, -.15))),
                   (RELEASE, shoulder + V((.60, -.05, .00))), (FOLLOW, shoulder + V((.50, .10, -.30))),
                   (ATTACK_SECONDS, STANCE_ELBOW_L)], s)
    solve('UpperArm_L', 'LowerArm_L', 'Hand_L', wrist, elbow)
    to_bowl = (bowl - palm_point()).normalized()
    fingers = track([(0, STANCE_FINGERS), (REACH, V((-.25, -.35, .90))), (GRASP, V((-.30, -.35, .88))),
                     (DRAWN, V((-.30, -.92, .12))), (LOW, V((.10, -.55, -.80))), (WOUND, V((.25, .85, .30))),
                     (RELEASE, V((0, -.70, .70))), (FOLLOW, V((-.20, -.60, -.75))), (SETTLE, V((.0, -.45, -.90))),
                     (ATTACK_SECONDS, STANCE_FINGERS)], s)
    facing = track([(0, STANCE_PALM), (REACH, to_bowl), (GRASP, to_bowl), (DRAWN, V((-.30, .10, 1))),
                    (LOW, V((-.30, -.80, .50))), (WOUND, V((-.20, -.30, .90))), (RELEASE, V((0, -.75, -.65))),
                    (FOLLOW, V((0, -.50, -.85))), (SETTLE, V((-.8, -.3, -.3))), (ATTACK_SECONDS, STANCE_PALM)], s)
    curl = track([(0, .30), (REACH, .22), (GRASP, .40), (DRAWN, .34), (WOUND, .38), (RELEASE - .03, .36), (RELEASE + .04, .02),
                  (FOLLOW, .14), (ATTACK_SECONDS, .30)], s)
    left_hand(fingers, facing, curl)
    held = palm_point(HELD)
    grown = track([(0, 0.), (GRASP - .04, 0.), (DRAWN, 1.), (ATTACK_SECONDS, 1.)], s)
    if s < RELEASE:
        ball(lerp(bowl + UP * .05, held, smooth((s - GRASP + .04) / .26)), grown * (1 + .05 * sin(40 * s)), s)
    else:
        hide('Fireball')                               # the game spawns the real projectile here
    thick = track([(0, 0.), (GRASP - .06, 0.), (GRASP + .08, 1.), (DRAWN - .04, 1.), (DRAWN + .08, 0.), (ATTACK_SECONDS, 0.)], s)
    stream(bowl + UP * .03, held, thick * (1 + .12 * sin(31 * s)), roll=11 * s)
    # The bowl gives its fire up while it is drawn, then catches again.
    drawn = track([(0, 1.), (GRASP, 1.), (DRAWN, .42), (WOUND + .1, .55), (FOLLOW + .3, 1.12), (ATTACK_SECONDS, 1.)], s)
    burn(s, drawn, lean=(held - bowl).normalized() * 1.1 * thick)
    drape(track([(0, 0.), (WOUND, -7.), (RELEASE, 6.), (FOLLOW + .1, 13.), (SETTLE + .1, 4.), (ATTACK_SECONDS, 0.)], s),
          track([(0, 0.), (WOUND, 5.), (RELEASE, -4.), (FOLLOW, -5.), (ATTACK_SECONDS, 0.)], s))
    if abs(s - RELEASE) < .5 / FPS:
        events['Attack']['release_position_m'] = [round(x, 3) for x in (held - V((0, 0, FLOOR)))]
        events['Attack']['fullest_leg_reach'] = round(attack_reach[0], 3)


# -- alternative attack: a low sidearm lob
# Owner, 30 Nov: a second attack thrown from below at the side, on a higher arc than the
# overhand one, again with the whole body. The fire is drawn the same way; then the arm
# drops past the hip and swings back until the hand is behind the trunk, and the upper
# body turns after it. The knees bend, the weight sits back. Then one unbroken swing:
# the trunk unwinds, the arm comes through low beside the leg, the legs straighten and
# the right foot steps in, and the ball leaves the rising hand in front, half way up.
UNDER_SECONDS = 3.4
U_BACK, U_RELEASE, U_SETTLE = 1.66, 2.10, 2.88
UNDER_ANGLE_DEG = 50
U_SWING_FROM, U_SWING_TO = -66., 125.           # the arm, in degrees from straight down: behind the back .. up in front
# One eased swing from back to front; it ends so that the arm passes the launch angle exactly at the release.
U_FOLLOW = U_BACK + (U_RELEASE - U_BACK) / .5721    # the eased fraction at which -66..125 degrees passes 50
U_STEP = .17
U_STEP_UP, U_STEP_DOWN = U_BACK + .10, U_RELEASE - .03
U_STEP_BACK_UP, U_STEP_BACK_DOWN = U_SETTLE + .02, UNDER_SECONDS - .06
events['AttackUnderhand'] = {'charge_from_s': GRASP, 'charge_to_s': DRAWN, 'arm_behind_trunk_s': U_BACK, 'release_s': U_RELEASE,
                             'stream_visible_s': [round(GRASP - .06, 3), round(DRAWN + .08, 3)], 'ball_core_radius_m': BALL_RADIUS,
                             'step_foot_down_s': round(U_STEP_DOWN, 3), 'throw_angle_deg': UNDER_ANGLE_DEG,
                             'sheet_moments_s': [GRASP, DRAWN, 1.38, U_BACK, 1.90, U_RELEASE, 2.26, 2.62]}
under_reach = [0., 0.]


def swing_arm(phi):
    """Wrist from the shoulder on the underhand arc: behind the trunk at the back, out beside the leg at the bottom."""
    x = track([(U_SWING_FROM, -.11), (0., .17), (float(UNDER_ANGLE_DEG), .11), (U_SWING_TO, -.02)], phi)
    # Bent at the back, long through the bottom of the swing, easing again as it rises.
    arm = track([(U_SWING_FROM, .470), (0., .525), (float(UNDER_ANGLE_DEG), .510), (U_SWING_TO, .490)], phi)
    r = sqrt(arm**2 - x * x)
    return V((x, -sin(radians(phi)) * r, -cos(radians(phi)) * r))


def attack_underhand(t):
    s = t * UNDER_SECONDS
    load(STANCE)
    back = track([(0, 0.), (DRAWN, .015), (U_BACK, .075), (U_FOLLOW, -.120), (U_SETTLE, -.060), (UNDER_SECONDS, 0.)], s)
    sink = track([(0, 0.), (DRAWN, -.010), (U_BACK, -.085), (U_BACK + .25, -.105), (U_FOLLOW, -.012), (U_SETTLE, -.025),
                  (UNDER_SECONDS, 0.)], s)
    aside = track([(0, 0.), (U_BACK, .035), (U_FOLLOW, -.030), (UNDER_SECONDS, 0.)], s)
    shift_hips((aside, back, sink))
    spin('Hips', turn_q(track([(0, 0.), (DRAWN, -3.), (U_BACK, 12.), (U_FOLLOW, -12.), (U_SETTLE, -5.), (UNDER_SECONDS, 0.)], s), (0, 0, 1)))
    stride = track([(0, 0.), (U_STEP_UP, 0.), (U_STEP_DOWN, 1.), (U_STEP_BACK_UP, 1.), (U_STEP_BACK_DOWN, 0.), (UNDER_SECONDS, 0.)], s)
    lift = .065 * sin(pi * max(0., min(1., (s - U_STEP_UP) / (U_STEP_DOWN - U_STEP_UP)))) \
        + .050 * sin(pi * max(0., min(1., (s - U_STEP_BACK_UP) / (U_STEP_BACK_DOWN - U_STEP_BACK_UP))))
    inside = .060 * smooth(stride / .25)                # clear of the foot of the staff, as in the overhand throw
    for side, offset in (('L', V()), ('R', V((inside, -U_STEP * stride, lift)))):
        target = S['Foot_' + side][0] + offset
        under_reach[0] = max(under_reach[0], solve('UpperLeg_' + side, 'LowerLeg_' + side, 'Foot_' + side, target,
                                                   target + V((0, -.5, .55))))
        set_q('Foot_' + side, S['Foot_' + side][1])
    # The upper body follows the arm: round to the left and a little down over it at the back, unwound past square in front.
    twist = track([(0, 0.), (GRASP, -9.), (DRAWN, -4.), (U_BACK, 34.), (U_FOLLOW, -20.), (U_SETTLE, -8.), (UNDER_SECONDS, 0.)], s)
    pitch = track([(0, 0.), (GRASP, 3.), (DRAWN, -3.), (U_BACK, 16.), (U_FOLLOW, -9.), (U_SETTLE, -2.), (UNDER_SECONDS, 0.)], s)
    for name in ('Spine', 'Chest'):
        spin(name, turn_q(twist / 2, (0, 0, 1)) @ turn_q(pitch / 2, (1, 0, 0)))
    # Eyes on the fire while it is drawn; a glance after the hand at the back; then up after the ball.
    on_fire = track([(0, 0.), (REACH, 1.), (DRAWN - .08, 1.), (DRAWN + .26, 0.), (UNDER_SECONDS, 0.)], s)
    set_q('Head', S['Head'][1].slerp(turn_q(-27, (0, 0, 1)) @ turn_q(5, (1, 0, 0)) @ S['Head'][1], on_fire))
    glance = track([(0, 0.), (DRAWN + .1, 0.), (U_BACK, 15.), (U_RELEASE, 0.), (UNDER_SECONDS, 0.)], s)
    chin = track([(0, 0.), (U_RELEASE - .1, 0.), (U_FOLLOW + .15, -9.), (U_SETTLE + .2, 0.), (UNDER_SECONDS, 0.)], s)
    spin('Head', turn_q(glance, (0, 0, 1)) @ turn_q(chin, (1, 0, 0)))
    offer = track([(0, 0.), (GRASP, 1.), (DRAWN, 1.), (DRAWN + .26, 0.), (UNDER_SECONDS, 0.)], s)
    # As the trunk turns away the staff shoulder comes forward: the staff leans ahead and out with it, clear of the mantle.
    brace = track([(0, 0.), (DRAWN + .1, 0.), (U_BACK, 1.), (U_RELEASE, 0.), (UNDER_SECONDS, 0.)], s)
    plant_staff(STANCE_TIP, STANCE_GRIP + V((.035 * offer + aside * .4 - .055 * brace, back * .62 - .120 * brace, sink * .5)), STANCE_ELBOW_R,
                hook=V((.45 * offer, -1, 0)))
    throw_swing = track([(0, 0.), (U_BACK, -4.), (U_RELEASE, 8.), (U_FOLLOW + .12, -7.), (U_SETTLE, 3.5), (UNDER_SECONDS - .2, -1.5),
                         (UNDER_SECONDS, 0.)], s)
    hang_brazier(1, 1.5 * sin(tau * s / 1.3), throw_swing)
    bowl = bowl_point()
    shoulder = wp('UpperArm_L')
    home = S['Hand_L'][0]
    drawn_at = bowl + V((.370, .085, -.150))
    phi = U_SWING_FROM + (U_SWING_TO - U_SWING_FROM) * smooth((s - U_BACK) / (U_FOLLOW - U_BACK))
    arc = shoulder + swing_arm(phi)
    tangent = V((0, -cos(radians(phi)), sin(radians(phi))))       # the way the hand travels on the forward swing
    lower = smooth((s - DRAWN) / (U_BACK - DRAWN))                  # the arm drops past the hip and goes back
    if s <= DRAWN:
        wrist = track([(0, home), (REACH, bowl + V((.235, .050, -.030))), (GRASP, bowl + V((.220, .045, -.035))), (DRAWN, drawn_at)], s)
        fingers = track([(0, STANCE_FINGERS), (REACH, V((-.25, -.35, .90))), (GRASP, V((-.30, -.35, .88))), (DRAWN, V((-.30, -.92, .12)))], s)
        facing = track([(0, STANCE_PALM), (REACH, (bowl - palm_point()).normalized()), (GRASP, (bowl - palm_point()).normalized()),
                        (DRAWN, V((-.30, .10, 1)))], s)
    elif s <= U_BACK:
        past_hip = shoulder + V((.30, -.06, -.74))
        wrist = drawn_at * (1 - lower)**2 + past_hip * 2 * lower * (1 - lower) + arc * lower**2
        fingers = track([(0, V((-.30, -.92, .12))), (.5, V((.05, -.30, -.95))), (1, swing_arm(U_SWING_FROM).normalized())], lower)
        facing = track([(0, V((-.30, .10, 1))), (.5, V((-.45, -.85, .25))), (1, tangent)], lower)
    elif s <= U_FOLLOW:
        wrist = arc
        fingers = (wrist - shoulder).normalized()
        facing = tangent
    else:
        wrist = track([(U_FOLLOW, arc), (U_SETTLE, shoulder + V((.11, -.24, -.43))), (UNDER_SECONDS, home)], s)
        fingers = track([(U_FOLLOW, swing_arm(U_SWING_TO).normalized()), (U_SETTLE, V((0, -.45, -.90))), (UNDER_SECONDS, STANCE_FINGERS)], s)
        facing = track([(U_FOLLOW, tangent), (U_SETTLE, V((-.8, -.3, -.3))), (UNDER_SECONDS, STANCE_PALM)], s)
    elbow = track([(0, STANCE_ELBOW_L), (REACH, shoulder + V((.38, .05, -.42))), (DRAWN, shoulder + V((.40, .08, -.42))),
                   (U_BACK, shoulder + V((.55, .40, .05))), (U_RELEASE, shoulder + V((.55, .10, -.40))),
                   (U_FOLLOW, shoulder + V((.55, -.05, -.10))), (UNDER_SECONDS, STANCE_ELBOW_L)], s)
    under_reach[1] = max(under_reach[1], solve('UpperArm_L', 'LowerArm_L', 'Hand_L', wrist, elbow))
    curl = track([(0, .30), (REACH, .22), (GRASP, .40), (DRAWN, .34), (U_BACK, .38), (U_RELEASE - .03, .36), (U_RELEASE + .04, .02),
                  (U_FOLLOW, .14), (UNDER_SECONDS, .30)], s)
    left_hand(fingers, facing, curl)
    held = palm_point(HELD)
    grown = track([(0, 0.), (GRASP - .04, 0.), (DRAWN, 1.), (UNDER_SECONDS, 1.)], s)
    if s < U_RELEASE:
        ball(lerp(bowl + UP * .05, held, smooth((s - GRASP + .04) / .26)), grown * (1 + .05 * sin(40 * s)), s)
    else:
        hide('Fireball')                               # the game spawns the real projectile here
    thick = track([(0, 0.), (GRASP - .06, 0.), (GRASP + .08, 1.), (DRAWN - .04, 1.), (DRAWN + .08, 0.), (UNDER_SECONDS, 0.)], s)
    stream(bowl + UP * .03, held, thick * (1 + .12 * sin(31 * s)), roll=11 * s)
    drawn = track([(0, 1.), (GRASP, 1.), (DRAWN, .42), (U_BACK + .1, .55), (U_FOLLOW + .3, 1.12), (UNDER_SECONDS, 1.)], s)
    burn(s, drawn, lean=(held - bowl).normalized() * 1.1 * thick)
    drape(track([(0, 0.), (U_BACK, -9.), (U_RELEASE, 6.), (U_FOLLOW + .1, 15.), (U_SETTLE + .1, 5.), (UNDER_SECONDS, 0.)], s),
          track([(0, 0.), (U_BACK, -10.), (U_RELEASE, 0.), (UNDER_SECONDS, 0.)], s))     # the hem swings away from the staff arm
    if abs(s - U_RELEASE) < .5 / FPS:
        events['AttackUnderhand']['release_position_m'] = [round(x, 3) for x in (held - V((0, 0, FLOOR)))]
        events['AttackUnderhand']['arm_angle_at_release_deg'] = round(phi, 1)
    if abs(s - U_BACK) < .5 / FPS:
        chest = wq('Chest') @ V((1, 0, 0))            # the chest's left side, to read how far the upper body has turned
        events['AttackUnderhand']['upper_body_turn_deg'] = round(degrees(atan2(chest.y, chest.x)), 1)
        events['AttackUnderhand']['hand_behind_spine_m'] = [round(x, 3) for x in (wp('Hand_L') - wp('Chest'))]
    events['AttackUnderhand']['fullest_leg_reach'] = round(under_reach[0], 3)
    events['AttackUnderhand']['fullest_arm_reach'] = round(under_reach[1], 3)


# -- death: the archive fall to the knees and forward; the staff drops, the fire goes out
DEATH_SECONDS = 2.8
dead_source = archive['Dead']
DEAD_FROM, DEAD_TO = 68, dead_source.frame_range[1]
DEATH_STEPS = int(DEATH_SECONDS * FPS)
FALL_STEPS = DEATH_STEPS - 18                   # the last 0.3 s lie still
dead_raw = [sample(dead_source, DEAD_FROM + (DEAD_TO - DEAD_FROM) * min(1., i / FALL_STEPS)) for i in range(DEATH_STEPS + 1)]
dead_start = dead_raw[0]['Hips'][0].copy()
LET_GO, STAFF_DOWN = .04, .90
STAFF_FALLS = V((-.93, -.37, 0)).normalized()   # away to the right, clear of the buckling right leg
events['Death'] = {'staff_let_go_s': LET_GO, 'staff_on_ground_s': STAFF_DOWN, 'fire_out_s': 1.5}


def death(t):
    s = t * DEATH_SECONDS
    i = min(DEATH_STEPS, int(round(t * DEATH_STEPS)))
    blend = smooth(s / .35)
    source = dead_raw[i]
    load(STANCE)
    for name in BODY:
        pose.bones[name].rotation_quaternion = STANCE[name][1].slerp(source[name][1], blend)
    hips = pose.bones['Hips']
    hips.location = STANCE['Hips'][0].lerp(STANCE['Hips'][0] + (source['Hips'][0] - dead_start), blend)
    pose.cached.clear()
    # The staff stands a moment by its own weight, then topples and lies still.
    fall = smooth((s - LET_GO) / (STAFF_DOWN - LET_GO))**1.7
    lying = V((STAFF_FALLS.x, STAFF_FALLS.y, .004))
    axis = STANCE_AXIS.lerp(lying, fall).normalized() if fall < 1 else lying.normalized()
    bounce = .03 * sin(pi * min(1., max(0., (s - STAFF_DOWN) / .25))) * (1 if s > STAFF_DOWN else 0)
    aside = STAFF_FALLS.cross(UP).normalized()
    knocked = smooth(s / .26)
    free_staff(STANCE_TIP + V((-.26 * knocked, -.05 * knocked, bounce * .2 + .029 * fall)), (axis + V((0, 0, bounce))).normalized(),
               STANCE_HOOK.lerp(aside * .6 + UP * .8, fall))
    hang_brazier(1 - smooth((fall - .55) / .4), 6 * sin(9 * s) * (1 - fall), 0)
    out = 1 - smooth((s - .25) / 1.25)
    burn(s, out * (1 - .35 * abs(sin(17 * s)) * (1 - out)))
    hide('FireStream')
    hide('Fireball')
    # The mantle settles along the body instead of standing stiff behind it.
    chest, hip = wp('Chest'), wp('Hips')
    toward_feet = (hip - chest).normalized()
    for index in (1, 2, 3):
        pose.bones['Mantle_%d' % index].rotation_quaternion = Quaternion()
    pose.cached.clear()
    lying_flat = 1 - abs(toward_feet.z)
    # On the knees the shins fold back under the cloth: the hem swings back over them.
    kneeling = smooth((1.02 - (hip.z - FLOOR)) / .45) * (1 - lying_flat)
    for index, lift_, back_ in ((1, .06, .10), (2, .16, .65), (3, .24, 1.10)):
        name = 'Mantle_%d' % index
        want = (toward_feet + UP * lift_ * lying_flat + V((0, back_ * kneeling, 0))).normalized()
        now = wq(name) @ V((0, 1, 0))
        spin(name, Quaternion().slerp(now.rotation_difference(want), blend))


CLIPS = [('EmberKeeper_Idle', idle, 3.0, True), ('EmberKeeper_Walk', walk, WALK_SECONDS, True),
         ('EmberKeeper_Attack', attack, ATTACK_SECONDS, False),
         ('EmberKeeper_AttackUnderhand', attack_underhand, UNDER_SECONDS, False), ('EmberKeeper_Death', death, DEATH_SECONDS, False)]
LOCATED = ('Hips', 'Staff', 'Flame', 'FireStream', 'Fireball')
SCALED = ('Flame', 'FireStream', 'Fireball')
report = {}
for name, shape, seconds, loop in CLIPS:
    if name in bpy.data.actions:
        bpy.data.actions.remove(bpy.data.actions[name])
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    state.action = action
    steps = int(round(seconds * FPS))
    previous = {}
    worst_plant = 0.
    for i in range(steps + 1):
        shape(i / steps)
        frame = 1 + i
        for bone in rig.pose.bones:
            q = bone.rotation_quaternion
            if bone.name in previous and q.dot(previous[bone.name]) < 0:
                q.negate()
            previous[bone.name] = q.copy()
            bone.keyframe_insert('rotation_quaternion', frame=frame, group=bone.name)
            if bone.name in LOCATED:
                bone.keyframe_insert('location', frame=frame, group=bone.name)
            if bone.name in SCALED:
                bone.keyframe_insert('scale', frame=frame, group=bone.name)
        if name != 'EmberKeeper_Death':
            grip, axis, tip = staff_line()
            wrist_to_grip = (wp('Hand_R') + wq('Hand_R') @ GRIP_IN_HAND - grip).length
            worst_plant = max(worst_plant, wrist_to_grip, tip.z - FLOOR - .09 if name == 'EmberKeeper_Walk' else abs(tip.z - FLOOR - .002))
    report[name] = {'frames': steps + 1, 'seconds': seconds, 'fps': FPS, 'loop': loop,
                    'staff_error_m': round(worst_plant, 4), **events.get(name.split('_')[1], {})}
    print('CLIP', name, report[name], flush=True)

for mesh in (o for o in scene.objects if o.type == 'MESH'):
    for modifier in mesh.modifiers:
        modifier.show_viewport = True
idle_action = bpy.data.actions['EmberKeeper_Idle']
state.action = idle_action
state.action_slot = idle_action.slots[0]
scene.frame_start, scene.frame_end = 1, 181
scene.frame_set(1)
for action in archive.values():
    bpy.data.actions.remove(action)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'EmberKeeper-Animated.blend'))
(PROOF / 'clips.json').write_text(json.dumps({'clips': report, 'walk_stride_kept': round(STRIDE, 3),
                                               'throw_preview': {'angle_deg': THROW_ANGLE_DEG, 'range_m': THROW_RANGE}}, indent=2) + '\n',
                                  encoding='utf-8')
print('SAVED', OUT / 'EmberKeeper-Animated.blend', flush=True)
