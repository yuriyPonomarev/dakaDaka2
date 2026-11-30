"""Author Bell Keeper motions on the shared DakaDaka skeleton in armature space."""
from math import cos, pi, radians, sin, sqrt

import bpy
from mathutils import Matrix, Quaternion, Vector


def point(x, forward, height):
    return Vector((x, -forward, height))


def rotation(axis, degrees):
    return Quaternion(axis, radians(degrees))


def sample_curve(points, time):
    """Interpolate deliberate anticipation, release, recoil and rest landmarks."""
    for (start, value), (end, following) in zip(points, points[1:]):
        if time <= end:
            t = (time - start) / (end - start)
            t = t * t * (3 - 2 * t)
            return value + (following - value) * t
    return points[-1][1]


class Pose:
    """Solve a rigid bone hierarchy without updating the skinned mesh after every joint."""

    def __init__(self, rig):
        self.rig = rig
        self.bones = rig.pose.bones
        self.local_rest = {
            bone.name: bone.parent.matrix_local.inverted() @ bone.matrix_local
            if bone.parent else bone.matrix_local.copy()
            for bone in rig.data.bones
        }
        self.cached = {}
        for bone in self.bones:
            bone.rotation_mode = 'QUATERNION'
            bone.location = (0, 0, 0)
            bone.rotation_quaternion = (1, 0, 0, 0)
            bone.scale = (1, 1, 1)

    def base(self, name):
        parent = self.bones[name].parent
        local = self.local_rest[name]
        return self.world(parent.name) @ local if parent else local

    def world(self, name):
        if name not in self.cached:
            self.cached[name] = self.base(name) @ self.bones[name].matrix_basis
        return self.cached[name]

    def turn(self, name, rotation_from_rest):
        bone = self.bones[name]
        desired = rotation_from_rest @ bone.bone.matrix_local.to_quaternion()
        bone.rotation_quaternion = self.base(name).to_quaternion().inverted() @ desired
        self.cached.pop(name, None)

    def aim(self, name, target):
        rest = self.bones[name].bone
        direction = target - self.base(name).translation
        self.turn(name, (rest.tail_local - rest.head_local).rotation_difference(direction))

    def joint(self, upper, lower, target, pole):
        start = self.base(upper).translation
        line = target - start
        unit = line.normalized()
        first = self.bones[upper].bone.length
        second = self.bones[lower].bone.length
        reach = min(max(line.length, abs(first - second) + .0001), first + second - .0001)
        along = (first**2 - second**2 + reach**2) / (2 * reach)
        bend = pole - start
        bend = (bend - bend.dot(unit) * unit).normalized()
        elbow = start + unit * along + bend * sqrt(max(0, first**2 - along**2))
        self.aim(upper, elbow)
        self.aim(lower, start + unit * reach)


def footstep(phase):
    phase %= 1.0
    support = .62
    travel = .36
    if phase < support:
        return travel * (.5 - phase / support), 0.
    t = (phase - support) / (1 - support)
    return travel * (-.5 + t), .078 * sin(pi * t)**2


def shape(rig, clip, t):
    pose = Pose(rig)
    phase = 2 * pi * t
    height = .955
    sway = .022
    twist = 0.
    lean = 1.
    head_nod = 0.
    bell_lift = 0.
    bell_reach = 0.
    bell_tilt = 0.
    tongue = 0.
    scatter = 0.
    foot_targets = {'L': (-.221, .129, .105), 'R': (.156, -.115, .105)}
    if clip == 'Idle':
        swell = .5 - .5 * cos(phase)
        lean += 1.8 * swell
        head_nod = -3 * swell
        bell_reach = .012 * sin(phase)
        bell_tilt = 2.8 * sin(phase)
        tongue = -1.6 * sin(phase)
    elif clip == 'Walk':
        height = .925 - .009 * cos(2 * phase)
        sway = .021 * sin(phase)
        twist = 4 * cos(phase)
        lean = 4.
        head_nod = -1.5 * sin(2 * phase)
        for side, sign, offset in (('L', -1, 0.), ('R', 1, .5)):
            fore, rise = footstep(t + offset)
            foot_targets[side] = (sign * .14, fore, .105 + rise)
        bell_reach = -.060 * cos(phase)
        bell_tilt = -8.5 * cos(phase)
        tongue = 4 * sin(phase)
    elif clip == 'RingBell':
        bell_lift = sample_curve([(0, 0), (.16, .06), (.30, .30), (.62, .28),
                                  (.81, .17), (1, 0)], t)
        bell_reach = bell_lift * .65
        bell_tilt = sample_curve([(0, 0), (.15, -12), (.31, 38), (.42, -16),
                                  (.55, 43), (.67, -10), (.84, 9), (1, 0)], t)
        tongue = sample_curve([(0, 0), (.20, 5), (.33, -24), (.46, 23),
                               (.58, -24), (.72, 14), (.88, -4), (1, 0)], t)
        twist = -bell_lift * 18
        head_nod = -bell_lift * 21
    elif clip == 'Hit':
        scatter = sample_curve([(0, 0), (.16, 1), (.37, .65), (.64, .25), (1, 0)], t)
        height -= .065 * scatter
        twist = 12 * scatter
        lean -= 10 * scatter
        head_nod = -11 * scatter
        bell_tilt = 19 * scatter
        bell_reach = -.08 * scatter
        tongue = -9 * scatter
    else:
        raise ValueError(clip)

    hip = pose.bones['Hips']
    hip.location = hip.bone.matrix_local.to_3x3().inverted() @ point(sway, 0, height - .96)
    pose.turn('Hips', rotation((0, 0, 1), -twist * .4))
    body_turn = rotation((0, 1, 0), -2.8) @ rotation((0, 0, 1), 10 + twist) @ rotation((1, 0, 0), lean)
    pose.turn('Chest', body_turn)
    pose.turn('Head', rotation((0, 0, 1), 12 + twist * .4) @ rotation((1, 0, 0), -7 + head_nod))
    for side, sign in (('L', -1), ('R', 1)):
        target = point(*foot_targets[side])
        pose.joint('Thigh' + side, 'Shin' + side, target, point(sign * .20, .48, .50))
        pose.turn('Foot' + side, rotation((0, 0, 1), 12*sign))

    # HandR is the positive-X hand in the inherited rest rig. Place it on the chest.
    chest_delta = pose.world('Chest') @ pose.bones['Chest'].bone.matrix_local.inverted()
    chest_hand = chest_delta @ point(.100 + scatter * .06, .151, 1.425)
    pose.joint('UpperArmR', 'LowerArmR', chest_hand, point(.39, .12, .81))
    # Fingers point diagonally up across the sternum. Dorsum turns towards the camera.
    finger_axis = Vector((-.968, 0, .25)).normalized()
    dorsum = Vector((0, -1, 0))
    wrist_basis = Matrix((finger_axis, dorsum.cross(finger_axis), dorsum)).transposed()
    pose.turn('HandR', body_turn @ wrist_basis.to_quaternion())

    cuff = point(-.355 + sway, .161 + bell_reach, .919 + bell_lift)
    pose.joint('UpperArmL', 'LowerArmL', cuff, point(-.58, -.24, 1.28))
    # Keep the handle rigid within the hand, including at both reversals of the peal.
    wrist_turn = rotation((1, 0, 0), -bell_tilt) @ rotation((0, 0, 1), 82)
    pose.turn('HandL', wrist_turn)
    tongue_bone = pose.bones['BellClapper']
    axis = pose.base('BellClapper').to_quaternion().inverted() @ Vector((1, 0, 0))
    tongue_bone.rotation_quaternion = rotation(axis, tongue)


def make_actions(rig):
    """Create in-place takes at the scene frame rate and leave the rig in idle."""
    required = {'BellGrip', 'BellClapper', 'HandL', 'HandR', 'Hips'}
    missing = required.difference(rig.pose.bones.keys())
    if missing:
        raise ValueError(f'Missing Bell Keeper bones: {sorted(missing)}')
    scene = bpy.context.scene
    fps = scene.render.fps / scene.render.fps_base
    animation = rig.animation_data_create()
    result = []
    for clip, duration, samples in [('Idle', 2.4, 24), ('Walk', 1.4, 40),
                                    ('RingBell', 1.8, 36), ('Hit', .65, 17)]:
        action = bpy.data.actions.new(clip)
        action.use_fake_user = True
        animation.action = action
        previous = {}
        for i in range(samples + 1):
            t = i / samples
            frame = 1 + round(duration * fps) * t
            shape(rig, clip, t)
            for bone in rig.pose.bones:
                q = bone.rotation_quaternion
                if bone.name in previous:
                    q.make_compatible(previous[bone.name])
                previous[bone.name] = q.copy()
                bone.keyframe_insert('rotation_quaternion', frame=frame, group=bone.name)
            rig.pose.bones['Hips'].keyframe_insert('location', frame=frame, group='Hips')
        for layer in action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    for curve in bag.fcurves:
                        for key in curve.keyframe_points:
                            key.interpolation = 'LINEAR'
        result.append(action)
    animation.action = result[0]
    scene.frame_set(1)
    return result
