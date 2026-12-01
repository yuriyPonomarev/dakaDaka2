"""Temple Widow motion: spec-driven poses on the v4 rig, written as 60 FPS actions.

Run inside the open Blender through the MCP:
    g = {}; exec(open(r"<root>/Tools/Art/TempleWidowMCP/anim.py").read(), g)
    g['pose_at']('Guard', 0.0)          # preview one pose
    g['bake_all']()                     # write every clip
A pose is a "spec": hip position/rotation, spine/chest offsets, head world angles,
ankle targets with knee poles, wrist targets with elbow poles and blade directions.
Specs interpolate field by field, so key poses blend without per-bone keys.
Armature space: -Y forward, Z up; ground under the flat foot puts the ankle at z=0.074.
"""
from math import cos, sin, pi, radians, degrees, atan2, sqrt
from pathlib import Path
import sys

import bpy
from mathutils import Euler, Matrix, Quaternion, Vector

ROOT = Path(r"C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff")
sys.path.insert(0, str(ROOT / "Tools/Art/SkeletonMotion"))
import importlib
import motionkit
importlib.reload(motionkit)

V = Vector
FPS = 60
RIG = bpy.data.objects['Skeleton_v4']
P = motionkit.Poser(RIG)
ANKLE = 0.098      # rest ankle 0.074 + 2.4 cm: knee-bent skinning drags the heel down
REST = {b.name: b.matrix_local.to_quaternion() for b in RIG.data.bones}


def clamp01(x):
    return max(0.0, min(1.0, x))


def smooth(x):
    x = clamp01(x)
    return x * x * (3 - 2 * x)


def rot(pyr):
    """(pitch forward, roll, yaw) degrees -> quaternion  Rz(yaw) Rx(pitch) Ry(roll)."""
    p, r, y = (radians(v) for v in pyr)
    return (Quaternion((0, 0, 1), y) @ Quaternion((1, 0, 0), p) @ Quaternion((0, 1, 0), r))


def body_rotation(s):
    """Pelvis rotation from rest: yaw, pitch, roll, then twist about the body's long axis."""
    return rot(s['hip_rot']) @ Quaternion((0, 0, 1), radians(s['twist']))


def lerp_spec(a, b, t):
    out = {}
    for k, va in a.items():
        vb = b[k]
        out[k] = va.lerp(vb, t) if isinstance(va, Vector) else va + (vb - va) * t
    return out


def copy_spec(s):
    return {k: (v.copy() if isinstance(v, Vector) else v) for k, v in s.items()}


def keyed(t, keys, ease=smooth):
    """keys: [(time, spec)] -> blended spec."""
    if t <= keys[0][0]:
        return copy_spec(keys[0][1])
    for (ta, a), (tb, b) in zip(keys, keys[1:]):
        if t <= tb:
            return lerp_spec(a, b, ease((t - ta) / (tb - ta)))
    return copy_spec(keys[-1][1])


# ------------------------------------------------------------------ weapons
def weapon_frame(side):
    ob = bpy.data.objects['TW_HookDagger' if side == 'R' else 'TW_LeafDagger']
    return V(ob['blade_local']), V(ob['out_local'])


# ------------------------------------------------------------------ solver
def project(v, axis):
    return v - axis * v.dot(axis)


def limb(upper, lower, end, target, pole):
    a = P.head(upper)
    axis = (target - a).normalized()
    P.two_bone_ik(upper, lower, end, target, pole_hint=project(pole.normalized(), axis) * 2.0, keep_hand=False)


def set_rotation(name, q):
    P.set_matrix(name, Matrix.Translation(P.head(name)) @ q.to_matrix().to_4x4())


def orient_hand(side, blade):
    hand, fore = f'Hand_{side}', f'LowerArm_{side}'
    b_l, o_l = weapon_frame(side)
    rest_q = REST[hand]
    # current forearm direction; the blade stays perpendicular to it (fist grip)
    f = (P.head(hand) - P.head(fore)).normalized()
    d = project(blade.normalized(), f)
    if d.length < 1e-4:
        d = project(V((0, -1, 0)), f)
    d.normalize()
    # local frame -> desired frame
    o_l = project(o_l, b_l).normalized()
    src = Matrix((b_l, o_l, b_l.cross(o_l))).transposed()
    dst = Matrix((d, f, d.cross(f))).transposed()
    q_hand = (dst @ src.inverted()).to_quaternion()     # bone-local -> armature
    # share the roll with the forearm (pronation lives in the forearm)
    fq = P.m(fore).to_quaternion()
    rel_rest = REST[fore].inverted() @ rest_q
    delta = fq.inverted() @ q_hand @ rel_rest.inverted()
    twist = 2 * atan2(delta.y, delta.w)
    if twist > pi:
        twist -= 2 * pi
    if twist < -pi:
        twist += 2 * pi
    axis = (P.pb[fore].tail - P.pb[fore].head).normalized()
    P.rotate_about(fore, Quaternion(axis, twist * 0.65))
    set_rotation(hand, q_hand)


def fist(amount):
    for side in 'LR':
        for f in ('Index', 'Middle', 'Ring', 'Little'):
            for i, a in ((1, 70), (2, 80), (3, 55)):
                P.pb[f'{f}{i}_{side}'].rotation_quaternion = Quaternion((1, 0, 0), radians(a * amount))
        P.pb[f'Thumb1_{side}'].rotation_quaternion = Quaternion((0, 0, 1), radians((-25 if side == 'L' else 25) * amount))
        P.pb[f'Thumb2_{side}'].rotation_quaternion = Quaternion((1, 0, 0), radians(35 * amount))


def apply(s):
    P.rest()
    P.update()
    # pelvis
    hq = body_rotation(s)
    head = P.head('Hips')
    P.set_matrix('Hips', Matrix.Translation(s['hips']) @ hq.to_matrix().to_4x4()
                 @ Matrix.Translation(-head) @ P.m('Hips'))
    yaw = Quaternion((0, 0, 1), radians(s['hip_rot'].z))
    for bone, key in (('Spine', 'spine'), ('Chest', 'chest')):
        P.rotate_about(bone, yaw @ rot(s[key]) @ yaw.inverted())
    # neck and head: absolute world facing, neck takes half the correction
    cq = P.m('Chest').to_quaternion() @ REST['Chest'].inverted()
    hq = rot(s['head'])
    if s['follow'] > 0:                       # in a dive the head lines up with the body
        hq = hq.slerp(cq, s['follow'])
    if s['head_twist']:                       # turn the head about its own long axis
        hq = hq @ Quaternion((0, 0, 1), radians(s['head_twist']))
    set_rotation('Neck', cq.slerp(hq, 0.5) @ REST['Neck'])
    set_rotation('Head', hq @ REST['Head'])
    # legs
    for side in 'LR':
        foot = s[f'foot{side}'].copy()
        pitch = s[f'foot{side}_rot'].x
        # heel up: the ankle rides on the ball of the foot; toe up: on the heel
        lift = 0.135 * sin(radians(pitch)) if pitch > 0 else 0.06 * sin(radians(-pitch))
        if s['free_feet'] < 0.5:              # standing feet: the ankle rides on the ball / heel
            foot.z = max(foot.z, ANKLE + lift)
        limb(f'UpperLeg_{side}', f'LowerLeg_{side}', f'Foot_{side}', foot, s[f'knee{side}'])
        pitch, _, fyaw = s[f'foot{side}_rot']
        fq = rot((pitch, 0, fyaw))
        if s['follow'] > 0:                   # toes pointed along the body in flight
            fq = fq.slerp(body_rotation(s) @ Quaternion((1, 0, 0), radians(65)), s['follow'])
        set_rotation(f'Foot_{side}', fq @ REST[f'Foot_{side}'])
        side_axis = Quaternion((0, 0, 1), radians(fyaw)) @ V((1, 0, 0))
        if s['free_feet'] < 0.5:              # toes stay flat on the floor as the heel lifts
            P.rotate_about(f'Toes_{side}', Quaternion(side_axis, radians(-pitch * 0.75)))
    hang_cloth()
    # arms
    for side in 'LR':
        target = s[f'hand{side}']
        w = s[f'reach{side}']
        if w > 0:   # fully straight arm: aim past the reach from the shoulder joint
            far = P.head(f'UpperArm_{side}') + s[f'reachdir{side}'].normalized() * 0.75
            target = target.lerp(far, w)
        target = target.copy()
        target.z = max(target.z, 0.075)       # a hand meeting the floor stops there; the elbow bends
        limb(f'UpperArm_{side}', f'LowerArm_{side}', f'Hand_{side}', target, s[f'elbow{side}'])
        orient_hand(side, s[f'blade{side}'])
    fist(s['fist'])
    P.update()


def hang_cloth():
    """Cape falls hang with gravity but never into the trunk: each fall aims between
    straight down and the trunk line (chest to hips), pushed a little off the body."""
    down = V((0, 0, -1))
    trunk = (P.head('Hips') - P.head('Neck')).normalized()          # points down the body
    fwd = P.m('Chest').to_quaternion() @ REST['Chest'].inverted() @ V((0, -1, 0))
    fwd.z = 0                                                         # horizontal only
    if fwd.length > 1e-4:
        fwd.normalize()
    for bone, sign in (('Cape_F', 1), ('Cape_B', -1)):
        if bone not in P.pb:
            continue
        # gravity hangs the front fall clear of a forward-bent body; the back fall
        # lies along the back, so it follows the trunk line
        d = (down * 0.8 + trunk * 0.2 + fwd * 0.08) if sign > 0 else (trunk + down * 0.15 - fwd * 0.05)
        P.aim_bone(bone, d)


# ------------------------------------------------------------------ poses
def guard_spec():
    return dict(
        # bent at the pelvis (rogue's hidden stance, owner 30 Nov): the trunk tips
        # forward from the hips with a straight spine, the hips sit back over the feet
        hips=V((0.0, 0.10, 0.895)), hip_rot=V((32, 0, 18)),
        spine=V((0, 0, -5)), chest=V((-2, 0, -6)), head=V((0, 0, 4)),
        footR=V((-0.17, -0.21, ANKLE)), footR_rot=V((0, 0, 2)), kneeR=V((-0.35, -1, 0)),
        footL=V((0.21, 0.23, ANKLE)), footL_rot=V((0, 0, 28)), kneeL=V((0.45, -1, 0)),
        handR=V((-0.31, -0.44, 0.92)), bladeR=V((-0.2, -1, 0.55)), elbowR=V((-1, 0.4, -0.5)),
        handL=V((0.43, -0.10, 0.84)), bladeL=V((0.15, -1, -0.45)), elbowL=V((1, 0.5, -0.4)),
        reachR=0.0, reachdirR=V((-1, 0, 0)), reachL=0.0, reachdirL=V((1, 0, 0)),
        twist=0.0, follow=0.0, head_twist=0.0, free_feet=0.0,
        fist=1.0,
    )


def guard(t):
    """Loop 1.5 s: breathing and a slow weight sway in the low stalking stance."""
    s = guard_spec()
    w = 2 * pi * t / 1.5
    s['hips'] += V((0.006 * sin(w), 0, -0.010 * (0.5 - 0.5 * cos(w))))
    s['chest'] += V((1.5 * sin(w + 0.6), 0, 0))
    s['head'] += V((-1.0 * sin(w + 0.6), 0, 2.0 * sin(w * 0.5)))
    s['handR'] += V((0, 0.008 * sin(w + 1.0), 0.012 * sin(w + 0.8)))
    s['handL'] += V((0, -0.006 * sin(w + 1.3), 0.010 * sin(w + 1.1)))
    return s


RUN_T = 0.56


def run(t):
    """Loop RUN_T: fast in-place sprint (about 4 m/s ground speed), daggers forward."""
    p = (t / RUN_T) % 1.0
    c = 0.36
    y_front, y_back = -0.37, 0.41
    s = guard_spec()

    def foot(pp, x):
        pp %= 1.0
        if pp < c:
            u = pp / c
            y = y_front + (y_back - y_front) * u
            z = ANKLE
            pitch = -6 * (1 - smooth(u * 4)) + 38 * smooth((u - 0.65) / 0.35)
        else:
            u = (pp - c) / (1 - c)
            y = y_back + (y_front - y_back) * smooth(u)
            z = ANKLE + 0.30 * sin(pi * min(1, u ** 0.75)) ** 1.3
            pitch = 38 * (1 - smooth(u * 2.2)) - 8 * smooth((u - 0.7) / 0.3)
        return V((x, y, z)), pitch

    fl, pl = foot(p, 0.11)
    fr, pr = foot(p + 0.5, -0.11)
    phase = 2 * pi * p
    s['footL'], s['footL_rot'] = fl, V((pl, 0, 6))
    s['footR'], s['footR_rot'] = fr, V((pr, 0, -6))
    s['kneeL'], s['kneeR'] = V((0.1, -1, 0)), V((-0.1, -1, 0))
    s['hips'] = V((0.018 * cos(phase), 0.03, 1.0 - 0.035 * cos(2 * phase - 2 * pi * c)))
    s['hip_rot'] = V((27, 3 * cos(phase), -9 * cos(phase)))   # bent at the pelvis like the guard
    s['spine'] = V((0, 0, 4 * cos(phase)))
    s['chest'] = V((7, -2 * cos(phase), 6 * cos(phase)))      # trunk leans into the sprint
    s['head'] = V((2, 0, 0))
    swing = cos(phase)          # +1: right arm forward (left leg forward)
    # arms held back beside the hips, blades trailing; small swing
    s['handR'] = V((-0.30, 0.12 - 0.035 * swing, 0.97 + 0.01 * swing))
    s['handL'] = V((0.30, 0.12 + 0.035 * swing, 0.97 - 0.01 * swing))
    s['bladeR'] = V((-0.15, 1, -0.35))
    s['bladeL'] = V((0.15, 1, -0.35))
    s['elbowR'] = V((-0.8, 0.3, 0.5))
    s['elbowL'] = V((0.8, 0.3, 0.5))
    return s


LEAP_DY = -2.8          # root travel (forward)
LEAP_T = 1.6


def leap(t):
    """Gap-closing leap ending in a double downward stab, root motion forward LEAP_DY."""
    g = guard_spec()
    fwd = V((0, LEAP_DY, 0))

    crouch = copy_spec(g)
    crouch.update(hips=V((0, 0.10, 0.80)), hip_rot=V((30, 0, 6)), chest=V((-4, 0, -4)), head=V((2, 0, 0)),
                  handR=V((-0.42, 0.26, 0.90)), handL=V((0.42, 0.26, 0.90)),
                  bladeR=V((-0.3, 1, -0.2)), bladeL=V((0.3, 1, -0.2)),
                  elbowR=V((-1, 0.3, 0)), elbowL=V((1, 0.3, 0)))
    crouch['footR_rot'] = V((0, 0, 2))
    crouch['footL_rot'] = V((10, 0, 20))
    takeoff = copy_spec(crouch)
    takeoff.update(hips=V((0, -0.32, 1.08)), hip_rot=V((30, 0, 0)), chest=V((-6, 0, 0)), head=V((-4, 0, 0)),
                   handR=V((-0.26, -0.48, 1.50)), handL=V((0.26, -0.48, 1.50)),
                   bladeR=V((0, -1, 0.2)), bladeL=V((0, -1, 0.2)),
                   elbowR=V((-1, 0.3, -0.6)), elbowL=V((1, 0.3, -0.6)))
    takeoff['footR_rot'] = V((40, 0, 2))
    takeoff['footL_rot'] = V((45, 0, 20))
    # air poses are hips-relative for hands; feet handled below
    raised = dict(hip_rot=V((4, 0, 0)), chest=V((-14, 0, 0)), head=V((-4, 0, 0)),
                  handR=V((-0.25, 0.02, 0.82)), handL=V((0.25, 0.02, 0.82)),
                  bladeR=V((0, -1, 0.2)), bladeL=V((0, -1, 0.2)))
    strike = dict(hip_rot=V((30, 0, 0)), chest=V((16, 0, 0)), head=V((8, 0, 0)),
                  handR=V((-0.21, -0.70, 0.20)), handL=V((0.21, -0.70, 0.20)),   # further out at the hit
                  bladeR=V((0, -0.35, -1)), bladeL=V((0, -0.35, -1)))
    land = copy_spec(g)
    land.update(hips=V((0, 0.0, 0.78)) + fwd, hip_rot=V((32, 0, 4)), chest=V((12, 0, -3)), head=V((8, 0, 0)),
                handR=V((-0.22, -0.70, 0.86)) + fwd, handL=V((0.22, -0.70, 0.86)) + fwd,
                bladeR=V((0, -0.2, -1)), bladeL=V((0, -0.2, -1)),
                elbowR=V((-1, 0.5, 0)), elbowL=V((1, 0.5, 0)))
    land['footR'] = V((-0.18, -0.12, ANKLE)) + fwd
    land['footL'] = V((0.20, 0.18, ANKLE)) + fwd
    end = copy_spec(g)
    for k in ('hips', 'footR', 'footL', 'handR', 'handL'):
        end[k] = end[k] + fwd

    t_crouch, t_off, t_land, t_absorb = 0.30, 0.40, 1.00, 1.12
    if t <= t_off:
        return keyed(t, [(0.0, g), (t_crouch, crouch), (t_off, takeoff)])
    if t >= t_land:
        s = keyed(t, [(t_land, land), (t_absorb, land), (LEAP_T, end)])
        if t < t_absorb:   # landing impact: dip below the land pose then rise
            k = (t - t_land) / (t_absorb - t_land)
            s['hips'] += V((0, 0, 0.03 * sin(pi * k)))
        return s
    # flight: ballistic hips, everything else hips-relative
    T = t_land - t_off
    u = (t - t_off) / T
    z0, z1 = takeoff['hips'].z, land['hips'].z + 0.24
    vz = (z1 - z0) / T + 9.81 * T / 2
    tt = t - t_off
    hips = V((0, takeoff['hips'].y + (land['hips'].y - takeoff['hips'].y) * u,
              z0 + vz * tt - 9.81 * tt * tt / 2))
    s = copy_spec(takeoff)
    a = smooth(u / 0.40)                       # into the raised pose
    b = smooth((u - 0.58) / 0.34)              # strike lands just before the feet
    for k in ('hip_rot', 'chest', 'head', 'bladeR', 'bladeL'):
        s[k] = takeoff[k].lerp(raised[k], a).lerp(strike[k], b)
    for side in 'RL':
        rel = (takeoff[f'hand{side}'] - takeoff['hips']).lerp(raised[f'hand{side}'], a).lerp(strike[f'hand{side}'], b)
        s[f'hand{side}'] = hips + rel
        # feet tuck under the hips, then reach for the landing spots
        start = takeoff[f'foot{side}']
        tuck = hips + V((0.13 if side == 'L' else -0.13, 0.05, -0.62))
        dest = land[f'foot{side}'] + V((0, 0, 0.0))
        tuck_w = sin(pi * clamp01(u * 1.15)) if u < 0.87 else 0.0
        base = start.lerp(dest, smooth(u))
        base.z = max(base.z, ANKLE)
        s[f'foot{side}'] = base.lerp(tuck, tuck_w)
        s[f'foot{side}'].z = max(s[f'foot{side}'].z, ANKLE)
        s[f'foot{side}_rot'] = takeoff[f'foot{side}_rot'].lerp(V((25, 0, land[f'foot{side}_rot'].z)), smooth(u * 2)).lerp(
            land[f'foot{side}_rot'], smooth((u - 0.8) / 0.2))
    s['hips'] = hips
    s['kneeR'], s['kneeL'] = V((-0.2, -1, 0.2)), V((0.2, -1, 0.2))
    return s


SPIN_T = 2.0
SPIN_DY = -3.4          # root travel (forward)


def spin(t):
    """Spinning bullet (owner 30 Nov): crouch with straight arms swept back, launch forward,
    stretch out head first with the arms straight ahead in a narrow V and the legs together,
    roll twice about the flight line with both blades turned out so they cut circles round
    the path, then swing the feet under, land crouched SPIN_DY ahead and settle into the guard."""
    g = guard_spec()
    fwd = V((0, SPIN_DY, 0))
    crouch = copy_spec(g)
    crouch.update(hips=V((0, 0.12, 0.79)), hip_rot=V((36, 0, 0)), chest=V((-4, 0, 0)), head=V((2, 0, 0)),
                  reachR=1.0, reachL=1.0, reachdirR=V((-0.55, 0.75, -0.45)), reachdirL=V((0.55, 0.75, -0.45)),
                  bladeR=V((-1, 0.2, 0)), bladeL=V((1, 0.2, 0)), elbowR=V((-1, 0, 0)), elbowL=V((1, 0, 0)))
    crouch['footR_rot'] = V((0, 0, 2))
    crouch['footL_rot'] = V((8, 0, 18))
    takeoff = copy_spec(crouch)
    takeoff.update(hips=V((0, -0.34, 1.02)), hip_rot=V((58, 0, 0)), chest=V((-2, 0, 0)), head=V((-20, 0, 0)),
                   reachdirR=V((-0.35, -0.9, 0.4)), reachdirL=V((0.35, -0.9, 0.4)))
    takeoff['footR_rot'] = V((45, 0, 2))
    takeoff['footL_rot'] = V((50, 0, 18))
    land = copy_spec(g)
    land.update(hips=V((0, 0.06, 0.80)) + fwd, hip_rot=V((34, 0, 0)), chest=V((6, 0, 0)), head=V((4, 0, 0)),
                reachR=1.0, reachL=1.0, reachdirR=V((-1, -0.35, -0.05)), reachdirL=V((1, -0.35, -0.05)),
                bladeR=V((0, -1, 0)), bladeL=V((0, -1, 0)), elbowR=V((-1, 0, 0)), elbowL=V((1, 0, 0)))
    land['footR'] = V((-0.18, -0.16, ANKLE)) + fwd
    land['footL'] = V((0.19, 0.20, ANKLE)) + fwd
    end = copy_spec(g)
    for k in ('hips', 'footR', 'footL', 'handR', 'handL'):
        end[k] = end[k] + fwd
    t_crouch, t_off, t_land = 0.40, 0.52, 1.22     # longer wind-up (owner 30 Nov)
    if t <= t_off:
        return keyed(t, [(0.0, g), (t_crouch, crouch), (t_off, takeoff)])
    if t >= t_land:
        # touchdown: sink deeper to soak up the fall, hold, then rise into the guard
        deep = copy_spec(land)
        deep.update(hips=land['hips'] + V((0, 0.02, -0.07)), hip_rot=V((40, 0, 0)), chest=V((8, 0, 0)),
                    head=V((6, 0, 0)))
        return keyed(t, [(t_land, land), (t_land + 0.18, deep), (t_land + 0.30, deep), (SPIN_T, end)])
    T = t_land - t_off
    u = (t - t_off) / T
    tt = t - t_off
    z0, z1 = takeoff['hips'].z, land['hips'].z + 0.16
    vz = (z1 - z0) / T + 9.81 * T / 2
    hips = takeoff['hips'].lerp(land['hips'], u)
    hips.z = z0 + vz * tt - 9.81 * tt * tt / 2
    stretch = smooth(u / 0.22) * (1 - smooth((u - 0.62) / 0.28))      # 1 = straight bullet; flat feet by touchdown
    s = copy_spec(takeoff)
    s['hips'] = hips
    # the body lines up with its velocity: nose up while rising, nose down while falling
    vy = abs(land['hips'].y - takeoff['hips'].y) / T
    climb = degrees(atan2(vz - 9.81 * tt, vy))
    flight = V((90 - 0.8 * climb, 0, 0))
    s['hip_rot'] = takeoff['hip_rot'].lerp(flight, smooth(u / 0.18)).lerp(land['hip_rot'], smooth((u - 0.62) / 0.38))
    s['chest'] = V((0, 0, 0)).lerp(land['chest'], smooth((u - 0.62) / 0.38))
    s['spine'] = V((0, 0, 0))
    s['twist'] = 720 * smooth((u - 0.08) / 0.64)
    s['follow'] = stretch
    s['head'] = takeoff['head'].lerp(land['head'], smooth((u - 0.62) / 0.38))
    B = body_rotation(s)
    for side, sx in (('R', -1), ('L', 1)):
        s[f'reach{side}'] = 1.0
        bullet_arm = B @ V((sx * 0.66, -0.05, 1.0))    # ~33 deg off the flight line (owner: 30 deg more forward)
        s[f'reachdir{side}'] = takeoff[f'reachdir{side}'].lerp(bullet_arm, smooth(u / 0.2)).lerp(
            land[f'reachdir{side}'], smooth((u - 0.78) / 0.22))
        s[f'blade{side}'] = (B @ V((sx, 0, 0.2))).lerp(land[f'blade{side}'], smooth((u - 0.8) / 0.2))
        s[f'elbow{side}'] = B @ V((sx, 0, 0))
        # legs: pushed-off feet -> stretched together behind -> swung under for the landing
        trail = hips + B @ V((sx * 0.07, 0.02, -1.045))   # from the pelvis centre: legs nearly straight, together
        ground = takeoff[f'foot{side}'].lerp(land[f'foot{side}'], smooth(u))
        foot = ground.lerp(trail, stretch)
        if u > 0.62:
            # swing the straight legs down like a pendulum through a point under the
            # pelvis instead of folding them past it
            k = smooth((u - 0.62) / 0.33)
            d0, d1 = trail - hips, land[f'foot{side}'] - hips
            below = V((sx * 0.10, 0.10, -1.0)).normalized()
            way = d0.normalized().slerp(below, min(1.0, 2 * k)) if k < 0.5 else below.slerp(d1.normalized(), 2 * k - 1)
            foot = hips + way * (d0.length + (d1.length - d0.length) * k)
        foot.z = max(foot.z, ANKLE)
        s[f'foot{side}'] = foot
        s[f'foot{side}_rot'] = takeoff[f'foot{side}_rot'].lerp(land[f'foot{side}_rot'], smooth((u - 0.62) / 0.38))
        s[f'knee{side}'] = (B @ V((0, -1, 0))).lerp(V((sx * 0.3, -1, 0)), smooth((u - 0.62) / 0.38))
    return s


UPPERCUT_T = 1.15


def uppercut(t):
    """Close-range sickle uppercut (owner 30 Nov): a slow coil with the sickle drawn wide
    behind the right hip, then a sharp, wide diagonal sweep: the legs and trunk straighten,
    the right shoulder drives through, the hook passes under the target's chin in front of
    the chest and finishes high above the head on the left; then back to the guard."""
    g = guard_spec()
    coil = copy_spec(g)
    coil.update(hips=V((0.0, 0.12, 0.82)), hip_rot=V((38, 0, -6)), chest=V((-2, 0, -18)), head=V((4, 0, 10)),
                handR=V((-0.52, 0.16, 0.66)), bladeR=V((-0.3, -1, -0.2)), elbowR=V((-0.6, 1, 0.3)),
                handL=V((0.22, -0.46, 1.10)), bladeL=V((0.2, -1, 0.35)), elbowL=V((1, 0.2, -0.6)))
    coil['footR_rot'] = V((0, 0, 2))
    coil['footL_rot'] = V((6, 0, 24))
    hit = copy_spec(g)
    hit.update(hips=V((0.0, -0.04, 0.99)), hip_rot=V((12, 0, 34)), chest=V((-8, 0, 12)), head=V((-8, 0, 6)),
               handR=V((-0.06, -0.56, 1.38)), bladeR=V((0.1, -1, 0.35)), elbowR=V((-1, -0.2, -0.8)),
               handL=V((0.32, -0.06, 0.96)), bladeL=V((0.2, -1, -0.2)), elbowL=V((1, 0.6, -0.2)))
    hit['footR_rot'] = V((14, 0, 2))
    hit['footL_rot'] = V((32, 0, 26))                   # rear heel up: push from the back foot
    follow = copy_spec(hit)                              # finish high above the head, to the left
    follow.update(hips=V((0.0, -0.06, 1.02)), hip_rot=V((6, 0, 46)), chest=V((-12, 0, 20)), head=V((-14, 0, 10)),
                  handR=V((0.14, -0.22, 1.98)), bladeR=V((0.3, -1, 0.1)), elbowR=V((-1, 0.3, 0.2)))
    end = copy_spec(g)                                   # feet stay planted: the clip ends on the guard
    t_coil, t_hit, t_follow = 0.36, 0.49, 0.63

    def sweep(s, k, a, b, bulge):
        # the hand travels on a wide arc, bowed out to the right and forward, not a straight line
        s['handR'] = a['handR'].lerp(b['handR'], k) + V((-0.16, -0.10, 0)) * (bulge * sin(pi * k))
        return s
    if t <= t_coil:
        return keyed(t, [(0.0, g), (t_coil, coil)])
    if t <= t_hit:          # accelerate into the hit: slow start, fastest at contact
        k = (t - t_coil) / (t_hit - t_coil)
        k = k * k * (3 - 2 * k) * 0.35 + k ** 2.2 * 0.65
        return sweep(lerp_spec(coil, hit, k), k, coil, hit, 1.0)
    if t <= t_follow:       # carry through, decelerating
        k = 1 - (1 - (t - t_hit) / (t_follow - t_hit)) ** 2
        return sweep(lerp_spec(hit, follow, k), k, hit, follow, 0.5)
    return keyed(t, [(t_follow, follow), (t_follow + 0.07, follow), (UPPERCUT_T, end)])


HIT_T = 0.6


def hit(t):
    """Hit reaction: the trunk is thrown back and twisted by the blow, head snaps, arms fly out;
    feet stay planted (the enemy does not back away), then back to the guard."""
    g = guard_spec()
    snap = copy_spec(g)
    snap.update(hips=g['hips'] + V((0.0, 0.035, -0.02)), hip_rot=V((20, -4, 26)), chest=V((-18, 6, 10)),
                head=V((-20, 6, 14)),
                handR=V((-0.44, -0.22, 1.06)), bladeR=V((-0.6, -1, 0.5)), elbowR=V((-1, 0.4, -0.3)),
                handL=V((0.52, 0.10, 1.00)), bladeL=V((0.6, -0.6, -0.2)), elbowL=V((1, 0.5, -0.2)))
    snap['footR_rot'] = V((10, 0, 2))
    sag = copy_spec(g)
    sag.update(hips=g['hips'] + V((0.0, 0.015, -0.035)), hip_rot=V((36, 2, 14)), chest=V((4, -2, -4)),
               head=V((6, -2, 0)))
    if t <= 0.07:                                   # the blow lands: very fast
        k = t / 0.07
        return lerp_spec(g, snap, 1 - (1 - k) ** 3)
    return keyed(t, [(0.07, snap), (0.16, snap), (0.32, sag), (HIT_T, g)])


DEATH_T = 2.0
KNEE_Z = 0.12            # knee centre above the floor when kneeling (bone + trouser cloth)
THIGH = 0.418            # hip joint to knee, v4 rig
PELVIS_UP = 0.077        # hip joints to the Hips bone head, along the body


def death(t):
    """Death: thrown back by the last blow, the knees give way, she drops onto her knees and
    pivots forward over them onto the floor (shins stay down, so the legs end straight); the
    chest lands on the mantle and the bent arms, head turned aside, blades flat on the floor."""
    g = guard_spec()
    recoil = copy_spec(g)
    recoil.update(hips=g['hips'] + V((0, 0.04, -0.01)), hip_rot=V((16, -4, 24)), chest=V((-20, 6, 8)),
                  head=V((-24, 8, 12)),
                  handR=V((-0.46, -0.18, 1.04)), bladeR=V((-0.6, -1, 0.5)), elbowR=V((-1, 0.4, -0.3)),
                  handL=V((0.52, 0.12, 0.98)), bladeL=V((0.6, -0.6, -0.2)), elbowL=V((1, 0.5, -0.2)))
    knee_y = 0.16
    kneel = copy_spec(g)
    kneel.update(hips=V((0.0, knee_y + 0.03, KNEE_Z + THIGH + PELVIS_UP)), hip_rot=V((30, 8, 4)),
                 chest=V((18, 6, 0)), head=V((26, 12, 0)), free_feet=1.0,
                 handR=V((-0.34, -0.20, 0.36)), bladeR=V((-0.3, -0.6, -1)), elbowR=V((-1, 0.4, 0)),
                 handL=V((0.36, -0.14, 0.32)), bladeL=V((0.3, -0.6, -1)), elbowL=V((1, 0.4, 0)))
    kneel['footR'], kneel['footL'] = V((-0.14, knee_y + 0.55, 0.09)), V((0.15, knee_y + 0.57, 0.09))
    kneel['footR_rot'], kneel['footL_rot'] = V((160, 0, -4)), V((160, 0, 8))   # soles up, toes back
    kneel['kneeR'], kneel['kneeL'] = V((-0.1, -1, -0.4)), V((0.1, -1, -0.4))
    buckle = lerp_spec(recoil, kneel, 0.55)
    buckle.update(hips=V((0.0, 0.12, 0.70)), hip_rot=V((24, 6, 10)), free_feet=0.0,
                  footR=g['footR'].copy(), footL=g['footL'].copy(),
                  footR_rot=V((25, 0, 2)), footL_rot=V((35, 0, 20)))
    down = copy_spec(kneel)                      # thighs flat: the final lying pose
    down.update(hip_rot=V((72, 8, 4)), chest=V((6, 0, 0)), spine=V((4, 0, 0)),
                head=V((0, 0, 0)), follow=1.0, head_twist=-75.0, twist=-10.0,
                reachR=1.0, reachL=1.0, reachdirR=V((-0.8, -0.6, -0.3)), reachdirL=V((0.6, -0.8, -0.3)),
                bladeR=V((-1, 0.2, 0.05)), bladeL=V((1, 0.2, 0.05)), elbowR=V((-1, 0, 1)), elbowL=V((1, 0, 1)))
    down['kneeR'], down['kneeL'] = V((-0.2, -0.3, -1)), V((0.2, -0.3, -1))

    def pivot(s, phi_deg, pitch_deg):
        """Hips placed by the thighs turning forward over the planted knees."""
        phi, pitch = radians(phi_deg), radians(pitch_deg)
        joint = V((0, knee_y, KNEE_Z)) + V((0, -sin(phi), cos(phi))) * THIGH
        s['hips'] = joint + V((0, -sin(pitch), cos(pitch))) * PELVIS_UP + V((0, 0.03 * cos(phi), 0))
        s['hip_rot'] = V((pitch_deg, s['hip_rot'].y, s['hip_rot'].z))
        return s
    if t <= 0.10:
        k = t / 0.10
        return lerp_spec(g, recoil, 1 - (1 - k) ** 3)
    if t <= 0.86:
        s = keyed(t, [(0.10, recoil), (0.30, recoil), (0.62, buckle), (0.86, kneel)])
        if t > 0.62:   # the feet are drawn up off the floor while they turn over onto their tops
            k = (t - 0.62) / 0.24
            for side in 'RL':
                s[f'foot{side}'] = s[f'foot{side}'] + V((0, 0, 0.16 * sin(pi * k)))
        return s
    t_down = 1.20
    if t <= t_down:            # the fall over the knees accelerates
        k = (t - 0.86) / (t_down - 0.86)
        k = k * k
        s = lerp_spec(kneel, down, k)
        return pivot(s, 90.0 * k, 30.0 + (72.0 - 30.0) * k)
    rest = pivot(copy_spec(down), 90.0, 72.0)
    bounce = copy_spec(rest)
    bounce['hips'] = rest['hips'] + V((0, 0, 0.03))
    return keyed(t, [(t_down, rest), (t_down + 0.09, bounce), (t_down + 0.22, rest), (DEATH_T, rest)])


CLIPS = {
    'Guard': (guard, 1.5),
    'Run': (run, RUN_T),
    'LeapStrike': (leap, LEAP_T),
    'SpinSlash': (spin, SPIN_T),
    'HookUppercut': (uppercut, UPPERCUT_T),
    'Hit': (hit, HIT_T),
    'Death': (death, DEATH_T),
}


def pose_at(clip, t):
    fn, _ = CLIPS[clip]
    RIG.animation_data.action = None
    apply(fn(t))


GROUNDED = {'Death'}       # clips whose body lies on the floor: lift the pelvis off it
GROUND_PARTS = ('AnatomicalSkeleton', 'TW_Hood', 'TW_Mantle', 'TW_Pants', 'TW_HookDagger', 'TW_LeafDagger')


def lowest_now():
    import numpy as np
    graph = bpy.context.evaluated_depsgraph_get()
    low = 9.0
    for name in GROUND_PARTS:
        ob = bpy.data.objects.get(name)
        if ob is None:
            continue
        ev = ob.evaluated_get(graph)
        me = ev.to_mesh()
        co = np.empty(len(me.vertices) * 3, dtype=np.float32)
        me.vertices.foreach_get('co', co)
        z = (co.reshape(-1, 3) @ np.array(ob.matrix_world)[:3, :3].T)[:, 2] + ob.matrix_world.translation.z
        low = min(low, float(z.min()))
        ev.to_mesh_clear()
    return low


def bake(clip):
    fn, length = CLIPS[clip]
    RIG.animation_data.action = None
    n = int(round(length * FPS)) + 1
    lift = [0.0] * n
    if clip in GROUNDED:    # measure how far each frame sinks, then lift the pelvis (smoothed)
        raw = []
        for i in range(n):
            apply(fn(i / FPS))
            raw.append(max(0.0, 0.004 - lowest_now()))
        for _ in range(6):     # repeat: lifting bends the legs, which moves things again
            worst = 0.0
            for i in range(n):
                s = fn(i / FPS)
                s['hips'] = s['hips'] + V((0, 0, raw[i]))
                apply(s)
                sink = max(0.0, 0.004 - lowest_now())
                raw[i] += sink * 1.2
                worst = max(worst, sink)
            if worst < 0.002:
                break
        lift = [max(raw[max(0, i - 4):i + 5]) for i in range(n)]                  # hold peaks
        lift = [sum(lift[max(0, i - 3):i + 4]) / len(lift[max(0, i - 3):i + 4]) for i in range(n)]
    poses = []
    for i in range(n):
        s = fn(i / FPS)
        s['hips'] = s['hips'] + V((0, 0, lift[i]))
        apply(s)
        poses.append(P.capture())
    return motionkit.write_action(RIG, clip, poses)


def bake_all():
    out = {c: bake(c) for c in CLIPS}
    motionkit.set_action(RIG, out['Guard'])
    return out
