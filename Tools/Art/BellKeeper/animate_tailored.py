"""Game clips for the tailored Bell Keeper (v4 rig, 52 bones).

Clips: Idle, SlowWalk, LookAround, Alarm (bell raised overhead), RingOverhead
(standing loop) and FleeRing (running away while ringing overhead).
Body motion for walking and running comes from the retargeted 60 FPS archive;
the bell arm, the look-around and the ringing are authored here. The clapper
is a simulated pendulum inside the bell; its strikes are written to clips.json.

The game model is the skinned one: Blender Cloth is disabled in the animated
copy, and the hanging linen gets thigh weights so the legs do not pass through.

  & ./Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/BellKeeper/animate_tailored.py
"""
import json
import sys
from math import cos, pi, radians, sin
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'SkeletonMotion'))
import motionkit as mk  # noqa: E402

ROOT = mk.ROOT
SRC = ROOT / 'SourceArt/Original/BellKeeper/BellKeeper-tailored-v4.blend'
OUT = ROOT / 'SourceArt/Original/BellKeeper/BellKeeper-tailored-v4-Animated.blend'
PROOF = ROOT / 'Logs/acceptance/bell-keeper-animation'
RIG = 'BellKeeper_AnatomicalRig'
UP = Vector((0, 0, 1))
X = Vector((1, 0, 0))
Y = Vector((0, 1, 0))
ARM_R = ('Shoulder_R', 'UpperArm_R', 'LowerArm_R', 'Hand_R')
ARM_L = ('Shoulder_L', 'UpperArm_L', 'LowerArm_L', 'Hand_L')
LEGS = ('Hips', 'UpperLeg_L', 'LowerLeg_L', 'Foot_L', 'Toes_L', 'UpperLeg_R', 'LowerLeg_R', 'Foot_R', 'Toes_R')
BREATH = ('Spine', 'Chest', 'Neck', 'Head', 'Shoulder_L', 'Shoulder_R')
RUN_SOURCE = 38             # archive Running loop, frames at 60 FPS
RUN_RATE = .72              # owner: slower flight than the archive sprint
RUN_CYCLE = round(RUN_SOURCE / RUN_RATE)
RING_PERIOD = RUN_CYCLE / 2  # one bell swing per step
WALK_STRETCH = 1.6
WALK_STRIDE = .9
CLAPPER_MAX = radians(22)
# Power grip (owner reference, 30 Nov): the handle crosses the palm diagonally from
# the index knuckle to the heel of the hand, four fingers wrap it, the thumb closes
# over the index finger. Owner, 30 Nov: the bell turned 180 deg in the fist, so it
# leaves on the thumb side and looks up.
HANDLE_AXIS_HAND = Vector((-1.0, -.36, 0.0)).normalized()   # index side -> little side, in Hand_R space
HANDLE_CENTER_HAND = Vector((-.008, .095, .036))            # in front of the palm
HANDLE_RADIUS = .020
HANDLE_HOLD = .075                                          # grip-local Y of the fist on the handle
PHALANX = .0085                                             # finger bone half thickness
LOW_TILT = 45                                               # calm carry: bell axis below horizontal, deg
R_FINGERS = [f + str(k) + '_R' for f in ('Index', 'Middle', 'Ring', 'Little') for k in (1, 2, 3)]


def log(*a):
    print('BELL', *a, flush=True)


class BellKeeper:
    def __init__(self):
        bpy.ops.wm.open_mainfile(filepath=str(SRC), use_scripts=False)
        self.scene = bpy.context.scene
        self.scene.render.fps = mk.FPS
        self.rig = bpy.data.objects[RIG]
        for o in bpy.data.objects:
            for m in getattr(o, 'modifiers', []):
                if m.type == 'CLOTH':
                    o.modifiers.remove(m)
        self.P = mk.Poser(self.rig)
        self.P.update()
        self.static = self.P.capture()
        self.weight_linen()
        self.fit_grip()
        rig = self.rig.data
        self.arm_len = rig.bones['UpperArm_R'].length + rig.bones['LowerArm_R'].length
        P = self.P
        g = P.m('BellGrip')
        self.clap_rest = (g.inverted().to_3x3() @ (P.pb['BellClapper'].tail - P.head('BellClapper'))).normalized()
        self.clap_pivot = g.inverted() @ P.head('BellClapper')
        self.clap_len = rig.bones['BellClapper'].length
        self.strikes = {}

    def weight_linen(self):
        """Give the hanging linen thigh influence below the hips (rest space)."""
        bones = self.rig.data.bones
        legs = {s: (bones['UpperLeg_' + s].head_local, bones['LowerLeg_' + s].head_local,
                    bones['Foot_' + s].head_local) for s in 'LR'}
        hip_z = bones['Hips'].head_local.z
        count = 0
        for name in ('Stole | folded and frayed', 'Shoulder cape | torn linen', 'Belt linen -1', 'Belt linen 1'):
            o = bpy.data.objects[name]
            names = {g.index: g.name for g in o.vertex_groups}
            groups = {g.name: g for g in o.vertex_groups}
            for s in 'LR':
                for part in ('UpperLeg_', 'LowerLeg_'):
                    if part + s not in groups:
                        groups[part + s] = o.vertex_groups.new(name=part + s)
            for v in o.data.vertices:
                p = v.co
                drop = mk.smooth((hip_z - .06 - p.z) / .30)
                if drop <= 0:
                    continue
                add = {}
                for s, (a, k, f) in legs.items():
                    du, _ = mk.segment_distance(p, a, k)
                    dl, _ = mk.segment_distance(p, k, f)
                    near_u = 1 - mk.smooth((du - .08) / .18)
                    near_l = 1 - mk.smooth((dl - .07) / .14)
                    low = mk.smooth((k.z + .10 - p.z) / .25)
                    add['UpperLeg_' + s] = .7 * drop * near_u * (1 - .6 * low)
                    add['LowerLeg_' + s] = .45 * near_l * low
                total = min(.85, sum(add.values()))
                if total < 1e-3:
                    continue
                scale = total / max(1e-6, sum(add.values()))
                old = {names[g.group]: g.weight for g in v.groups if names[g.group] in bones}
                for bone, w in old.items():
                    groups[bone].add([v.index], w * (1 - total), 'REPLACE')
                for bone, w in add.items():
                    if w * scale > 1e-3:
                        prev = old.get(bone, 0) * (1 - total)
                        groups[bone].add([v.index], prev + w * scale, 'REPLACE')
                count += 1
        log('linen vertices with leg weights', count)

    # ---------------------------------------------------------------- helpers
    def snapshot(self):
        return self.P.capture()

    def chest_frame(self):
        m = self.P.m('Chest').to_3x3()
        rest = self.rig.data.bones['Chest'].matrix_local.to_3x3()
        r = m @ rest.inverted()
        return r @ (-X), r @ (-Y), r @ UP  # out (character right), forward, up

    def fit_grip(self):
        """Close the right hand around the handle (power grip) and seat the bell in it."""
        P = self.P
        P.apply(self.static)
        for n in R_FINGERS + ['Thumb1_R', 'Thumb2_R']:
            P.pb[n].rotation_quaternion = (1, 0, 0, 0)
        P.update()
        H = P.m('Hand_R')
        Hr = H.to_3x3()
        a = (Hr @ HANDLE_AXIS_HAND).normalized()
        c = H @ HANDLE_CENTER_HAND
        front = (Hr @ Vector((0, 0, 1))).normalized()
        y = -a                                  # bell axis: out of the thumb side
        x = Hr @ Vector((0, 1, 0))
        x = (x - y * x.dot(y)).normalized()
        z = x.cross(y)
        P.set_matrix('BellGrip', Matrix.Translation(c - y * HANDLE_HOLD) @ Matrix((x, y, z)).transposed().to_4x4())

        def axis_dist(p):
            v = p - c
            return (v - a * v.dot(a)).length

        def clearance(bone):
            h, t = P.head(bone), P.pb[bone].tail
            return min(axis_dist(h.lerp(t, k / 6)) for k in range(1, 7))
        report = {}
        for finger in ('Index', 'Middle', 'Ring', 'Little'):
            total = 0
            for k, limit in ((1, 95), (2, 105), (3, 80)):
                bone = f'{finger}{k}_R'
                base = P.pb[bone].rotation_quaternion.copy()
                tip0 = (P.pb[bone].tail - c).dot(front)
                P.rotate_about(bone, Quaternion(a, radians(3)))
                sign = 1 if (P.pb[bone].tail - c).dot(front) > tip0 else -1
                best = 0
                for deg in range(0, limit + 1):
                    P.pb[bone].rotation_quaternion = base
                    P.update()
                    P.rotate_about(bone, Quaternion(a, radians(sign * deg)))
                    if clearance(bone) < HANDLE_RADIUS + PHALANX:
                        break
                    best = deg
                P.pb[bone].rotation_quaternion = base
                P.update()
                P.rotate_about(bone, Quaternion(a, radians(sign * best)))
                total += best
            report[finger] = total
        # thumb over the front of the handle, tip resting on the index finger
        A = P.head('Thumb1_R')
        T = c - a * .022 + front * (HANDLE_RADIUS + PHALANX + .004)
        l1, l2 = self.rig.data.bones['Thumb1_R'].length, self.rig.data.bones['Thumb2_R'].length
        line = T - A
        dist = min(l1 + l2 - 1e-4, line.length)
        ax = line.normalized()
        bend = (A - c) - a * (A - c).dot(a)
        bend = (bend - ax * bend.dot(ax)).normalized()
        along = (l1 * l1 - l2 * l2 + dist * dist) / (2 * dist)
        elbow = A + ax * along + bend * max(0.0, l1 * l1 - along * along) ** .5
        P.aim_bone('Thumb1_R', elbow - A)
        P.aim_bone('Thumb2_R', (A + ax * dist) - P.head('Thumb2_R'))
        self.grip_pose = {n: (P.pb[n].location.copy(), P.pb[n].rotation_quaternion.copy(), P.pb[n].scale.copy())
                          for n in R_FINGERS + ['Thumb1_R', 'Thumb2_R', 'BellGrip']}
        thumb_gap = axis_dist(P.pb['Thumb2_R'].tail) - HANDLE_RADIUS
        log('grip curl deg', report, 'thumb tip to handle surface m', round(thumb_gap, 4))
        P.apply(self.static)

    def set_hand(self, d, u):
        """Turn the fist so the bell axis is d, with the hand as straight as possible on forearm u."""
        P = self.P
        g = (P.m('BellGrip').to_3x3() @ Vector((0, 1, 0))).normalized()
        P.rotate_about('Hand_R', g.rotation_difference(d))
        hy = (P.m('Hand_R').to_3x3() @ Vector((0, 1, 0))).normalized()
        a = hy - d * hy.dot(d)
        b = u - d * u.dot(d)
        if a.length > 1e-5 and b.length > 1e-5:
            ang = a.normalized().angle(b.normalized())
            if a.cross(b).dot(d) < 0:
                ang = -ang
            P.rotate_about('Hand_R', Quaternion(d, ang))
        hy = (P.m('Hand_R').to_3x3() @ Vector((0, 1, 0))).normalized()
        self.max_wrist = max(getattr(self, 'max_wrist', 0.0), float(np.degrees(hy.angle(u))))
        g = (P.m('BellGrip').to_3x3() @ Vector((0, 1, 0))).normalized()
        self.last_tilt = float(np.degrees(np.arcsin(max(-1.0, min(1.0, -g.z)))))

    def low_targets(self, swing=0.0):
        """Calm carry (owner, 30 Nov): arm nearly relaxed, wrist turned down, the bell
        leaves the thumb side looking forward and down at LOW_TILT below horizontal."""
        out, fwd, up = self.chest_frame()
        S = self.P.head('UpperArm_R')
        W = S - up * .47 + fwd * (.13 + swing) + out * .17
        flat = fwd + out * .18
        flat = Vector((flat.x, flat.y, 0)).normalized()          # tilt measured from the world horizontal
        d = (flat * cos(radians(LOW_TILT)) - UP * sin(radians(LOW_TILT))).normalized()
        return W, d, (-fwd * .6 + out * .4) * .2

    def high_targets(self, t, shake=1.0):
        """Arm raised up and out; the bell stands up and out from the fist and is shaken."""
        out, fwd, up = self.chest_frame()
        S = self.P.head('UpperArm_R')
        phase = 2 * pi * t / RING_PERIOD
        wag = sin(phase) * shake
        direction = (out * .70 + fwd * .22 + up * 1.0).normalized()
        direction = Quaternion(fwd, radians(-6 * wag)) @ direction
        W = S + direction * self.arm_len * (.90 + .025 * cos(2 * phase) * shake)
        d = (out * .55 + up * 1.0 + fwd * .15).normalized()
        d = Quaternion(fwd, radians(-24 * wag)) @ d
        d = Quaternion(out, radians(9 * cos(phase) * shake)) @ d
        return W, d, (out * .5 + fwd * .3 - up * .2) * .2

    def pose_arm(self, low=None, high=None, w=0.0):
        """Place the bell arm; w blends from the low carry to the overhead pose along an arc."""
        P = self.P
        out, fwd, up = self.chest_frame()
        if w > 0:
            P.rotate_about('Shoulder_R', Quaternion(fwd, radians(-14 * w)))
        S = P.head('UpperArm_R')
        Wl, dl, pl = low
        if high is not None and w > 0:
            Wh, dh, ph = high
            vl, vh = Wl - S, Wh - S
            v = (Quaternion().slerp(vl.rotation_difference(vh), w) @ vl).normalized() * (vl.length + (vh.length - vl.length) * w)
            W = S + v
            d = (Quaternion().slerp(dl.rotation_difference(dh), w) @ dl).normalized()
            pole = pl.lerp(ph, w)
        else:
            W, d, pole = Wl, dl, pl
        P.two_bone_ik('UpperArm_R', 'LowerArm_R', 'Hand_R', W, pole_hint=pole, keep_hand=False)
        u = (P.head('Hand_R') - P.head('LowerArm_R')).normalized()
        self.set_hand(d, u)

    def look(self, yaw_deg, pitch_deg=0.0, roll_deg=0.0):
        P = self.P
        for bone, share in (('Spine', .12), ('Chest', .18), ('Neck', .32), ('Head', .38)):
            P.rotate_about(bone, Quaternion(UP, radians(yaw_deg * share)))
        for bone, share in (('Neck', .4), ('Head', .6)):
            P.rotate_about(bone, Quaternion(X, radians(-pitch_deg * share)))
        P.rotate_about('Head', Quaternion(Y, radians(roll_deg)))

    def keep_hands(self, pose):
        """The power grip on the bell, the approved left hand and jaw in every clip."""
        pose = dict(pose)
        for n in self.static:
            if n == 'Jaw' or (mk.is_finger(n) and n.endswith('_L')):
                pose[n] = self.static[n]
        pose.update(self.grip_pose)
        return pose

    def stand(self, pose):
        P = self.P
        P.apply(pose)

    def ground(self, body):
        low = mk.lowest_point([body])
        P = self.P
        m = P.m('Hips')
        m.translation.z -= low
        P.set_matrix('Hips', m)

    # ----------------------------------------------------------- clapper sim
    def simulate_clapper(self, name, poses, loop):
        """Spherical pendulum in grip space, driven by the baked grip motion."""
        P = self.P
        grips = []
        for p in poses:
            P.apply(p)
            grips.append(P.m('BellGrip'))
        n = len(grips)
        dt = 1 / mk.FPS
        g = Vector((0, 0, -9.81))
        L = self.clap_len
        down = (grips[0].to_3x3().inverted() @ g).normalized()
        if down.angle(self.clap_rest) > CLAPPER_MAX:
            axis = self.clap_rest.cross(down).normalized()
            down = Quaternion(axis, CLAPPER_MAX * .95) @ self.clap_rest
        d = down
        vel = Vector()
        cycles = 3 if loop else 1
        result, strikes = [], []
        prev_pivot = None
        prev_vel = Vector()
        for c in range(cycles):
            out = []
            for i in range(n):
                G = grips[i]
                R = G.to_3x3()
                pivot = G @ self.clap_pivot
                j = (n - 2 if i == 0 else i - 1) if loop else max(0, i - 1)
                pv = grips[j] @ self.clap_pivot
                pivot_vel = (pivot - pv) / dt if (loop or i > 0) else Vector()
                acc = (pivot_vel - prev_vel) / dt if prev_pivot is not None else Vector()
                prev_vel = pivot_vel
                prev_pivot = pivot
                # effective acceleration in grip space
                a_local = R.inverted() @ (g - acc)
                # angular dynamics of the unit direction d (local)
                a_t = a_local - d * a_local.dot(d)
                vel += a_t / L * dt
                vel -= d * vel.dot(d)
                vel *= .985
                d = (d + vel * dt).normalized()
                ang = d.angle(self.clap_rest)
                if ang > CLAPPER_MAX:
                    axis = self.clap_rest.cross(d)
                    if axis.length < 1e-6:
                        axis = Vector((1, 0, 0))
                    d = Quaternion(axis.normalized(), CLAPPER_MAX) @ self.clap_rest
                    normal = (d - self.clap_rest * d.dot(self.clap_rest)).normalized()
                    vn = vel.dot(normal)
                    if vn > 0:
                        if c == cycles - 1 and vn * L > .4:
                            strikes.append(i)
                        vel -= normal * vn * 1.45
                out.append(d.copy())
            result = out
        if loop:
            for k in range(8):
                w = (k + 1) / 9
                result[n - 8 + k] = result[n - 8 + k].lerp(result[0], w).normalized()
        clean = []
        for s in strikes:
            if not clean or s - clean[-1] > 6:
                clean.append(s)
        self.strikes[name] = clean
        baked = []
        for p, dlocal in zip(poses, result):
            P.apply(p)
            G = P.m('BellGrip').to_3x3()
            q_local = self.clap_rest.rotation_difference(dlocal)
            q_world = G.to_quaternion() @ q_local @ G.to_quaternion().inverted()
            P.pb['BellClapper'].rotation_quaternion = (1, 0, 0, 0)
            P.update()
            P.rotate_about('BellClapper', q_world)
            baked.append(self.snapshot())
        return baked

    # ------------------------------------------------------------------ clips
    def build(self):
        PROOF.mkdir(parents=True, exist_ok=True)
        P = self.P
        body = bpy.data.objects['AnatomicalSkeleton']
        acts = mk.load_actions(['Idle', 'Walking', 'Running', 'Shot_and_Slow_Fall_Backward'])
        info = {}
        idle_src = P.sample(acts['Idle'], range(1, 242))
        breath = [mk.additive(self.static, idle_src[0], p, .6, BREATH) for p in idle_src]
        breath[-1] = breath[0]

        # Idle
        idle = []
        for p in breath:
            P.apply(self.keep_hands(p))
            self.pose_arm(self.low_targets())
            idle.append(self.snapshot())
        self.idle0 = idle[0]
        info['Idle'] = self.store('Idle', idle, True, 'archive Idle breathing on the approved stance')

        # SlowWalk: archive Walking slowed, slightly shorter stride, bell carried low
        n_walk = round(62 * WALK_STRETCH)
        walk_src = mk.smooth_cycle(P.sample(acts['Walking'], [1 + i * 62 / n_walk for i in range(n_walk + 1)]))
        legs_mean = {}
        for n in LEGS[1:]:
            qs = [p[n][1] for p in walk_src[:-1]]
            acc = qs[0].copy()
            for k, q in enumerate(qs[1:], 2):
                q = q.copy()
                q.make_compatible(acc)
                acc = acc.slerp(q, 1 / k)
            legs_mean[n] = (walk_src[0][n][0], acc, walk_src[0][n][2])
        walk = []
        for i, p in enumerate(walk_src):
            pose = dict(p)
            for n in LEGS[1:]:
                pose[n] = mk.blend_pose({n: legs_mean[n]}, {n: p[n]}, WALK_STRIDE)[n]
            for n in ARM_L:
                pose[n] = self.static[n]
            for n in ARM_R:
                pose[n] = mk.blend_pose({n: self.static[n]}, {n: p[n]}, .25)[n]
            for n in ('Neck', 'Head'):
                pose[n] = mk.blend_pose({n: self.static[n]}, {n: p[n]}, .5)[n]
            P.apply(self.keep_hands(pose))
            P.rotate_about('Spine', Quaternion(X, radians(5)))
            P.rotate_about('Neck', Quaternion(X, radians(-4)))
            self.pose_arm(self.low_targets(.035 * sin(2 * pi * i / n_walk)))
            walk.append(self.snapshot())
        walk[-1] = walk[0]
        walk, lo, hi = mk.ground_clip(P, walk, [body], mode='smooth', sigma=3)
        log('walk ground offset range', round(lo, 3), round(hi, 3))
        speed = mk.planted_speed(P, walk)
        walk = self.simulate_clapper('SlowWalk', walk, True)
        info['SlowWalk'] = self.store('SlowWalk', walk, True,
                                      f'archive Walking slowed {WALK_STRETCH}x, stride {round(WALK_STRIDE * 100)} %, bell carried low',
                                      ground_speed_mps=round(speed, 3))

        # LookAround: approved stance, peering left and right (loop 6 s)
        keys = [(0, 0, 0, 0), (40, 0, 0, 0), (85, 62, 6, 4), (150, 66, 4, 5), (205, -58, 8, -4),
                (265, -60, 10, -5), (310, -8, -2, 0), (360, 0, 0, 0)]
        look = []
        for i in range(361):
            P.apply(self.keep_hands(breath[i % 240]))
            for (f0, y0, p0, r0), (f1, y1, p1, r1) in zip(keys, keys[1:]):
                if f0 <= i <= f1:
                    w = mk.smooth((i - f0) / (f1 - f0))
                    self.look(y0 + (y1 - y0) * w, p0 + (p1 - p0) * w, r0 + (r1 - r0) * w)
                    break
            self.pose_arm(self.low_targets())
            look.append(self.snapshot())
        look[-1] = look[0]
        look = self.simulate_clapper('LookAround', look, True)
        info['LookAround'] = self.store('LookAround', look, True, 'authored head and chest turns on the idle stance')

        # RingOverhead: standing loop, bell shaken above the head
        ring = []
        for i in range(int(RING_PERIOD * 4) + 1):
            P.apply(self.keep_hands(breath[i % 240]))
            P.rotate_about('Chest', Quaternion(X, radians(-4)))
            self.pose_arm(self.low_targets(), self.high_targets(i), 1.0)
            ring.append(self.snapshot())
        ring[-1] = ring[0]
        self.ring0 = ring[0]
        ring = self.simulate_clapper('RingOverhead', ring, True)
        info['RingOverhead'] = self.store('RingOverhead', ring, True, 'authored overhead ringing, standing')

        # Alarm: from idle, lift the bell overhead and start ringing (ends on RingOverhead frame 1)
        alarm = []
        nA = 72
        for i in range(nA + 1):
            P.apply(self.keep_hands(breath[i % 240]))
            lift = mk.ramp(i, 4, 30)
            shake = mk.ramp(i, 26, 44)
            t = (i - nA) % (RING_PERIOD * 4)
            P.rotate_about('Chest', Quaternion(X, radians(-4 * lift)))
            self.pose_arm(self.low_targets(), self.high_targets(t, shake), lift)
            alarm.append(self.snapshot())
        alarm[-1] = self.ring0
        alarm = self.simulate_clapper('Alarm', alarm, False)
        info['Alarm'] = self.store('Alarm', alarm, False, 'authored lift from the idle stance into RingOverhead')

        # FleeRing: archive Running legs and trunk, bell overhead, glance back
        run_src = mk.smooth_cycle(P.sample(acts['Running'], [1 + i * RUN_SOURCE / RUN_CYCLE for i in range(RUN_CYCLE + 1)]))
        flee = []
        cycles = 4
        n = RUN_CYCLE * cycles
        for i in range(n + 1):
            p = run_src[i % RUN_CYCLE]
            pose = dict(p)
            for k in ARM_L:
                pose[k] = mk.blend_pose({k: self.static[k]}, {k: p[k]}, .55)[k]
            P.apply(self.keep_hands(pose))
            P.rotate_about('Chest', Quaternion(X, radians(-3)))
            self.pose_arm(self.low_targets(), self.high_targets(i), 1.0)
            glance = mk.window(i, 1.2 * RUN_CYCLE, 1.65 * RUN_CYCLE, 2.4 * RUN_CYCLE, 2.95 * RUN_CYCLE)
            self.look(-95 * glance, 0, 0)
            flee.append(self.snapshot())
        flee[-1] = flee[0]
        flee, lift, _ = mk.ground_clip(P, flee, [body])
        speed = mk.planted_speed(P, flee)
        flee = self.simulate_clapper('FleeRing', flee, True)
        info['FleeRing'] = self.store('FleeRing', flee, True, f'archive Running at {RUN_RATE}x, authored overhead ringing and backward glance',
                                      ground_speed_mps=round(speed, 3))

        # Hit: a flinch of the trunk and head on the calm stance (the bell arm keeps its carry).
        hit = []
        for i in range(39):
            P.apply(self.idle0)
            t = i / mk.FPS
            k = mk.smooth(t / .07) if t < .07 else 1 - mk.smooth((t - .07) / .43)
            for bone, deg in (('Spine', -5), ('Chest', -8), ('Neck', -7), ('Head', -12)):
                P.rotate_about(bone, Quaternion(X, radians(deg * k)))
            P.rotate_about('Head', Quaternion(UP, radians(-9 * k)))
            P.rotate_about('Jaw', Quaternion(X, radians(12 * k)))
            hit.append(self.snapshot())
        hit[-1] = self.idle0
        info['Hit'] = self.store('Hit', hit, False, 'authored flinch on the calm stance')

        # Death: archive fall entered from the calm stance; the fist stays closed on the bell.
        fall = P.sample(acts['Shot_and_Slow_Fall_Backward'], range(1, 266))
        death = []
        for i, p in enumerate(fall):
            P.apply(self.keep_hands(p))
            death.append(mk.blend_pose(self.idle0, self.snapshot(), mk.ramp(i, 0, 18)))
        death, lift, _ = mk.ground_clip(P, death, [body])
        info['Death'] = self.store('Death', death, False, 'Shot_and_Slow_Fall_Backward, bell kept in the fist')

        log('max wrist bend deg', round(self.max_wrist, 1))
        for clip in ('Idle', 'SlowWalk', 'LookAround'):
            act = bpy.data.actions[clip]
            tilts = []
            for f in range(1, int(act.frame_range[1]) + 1, 5):
                mk.set_action(self.rig, act, f)
                g = (self.P.m('BellGrip').to_3x3() @ Vector((0, 1, 0))).normalized()
                tilts.append(float(np.degrees(np.arcsin(-g.z))))
            info[clip]['bell_tilt_below_horizontal_deg'] = [round(min(tilts), 1), round(max(tilts), 1)]
            log('bell tilt', clip, round(min(tilts), 1), round(max(tilts), 1))
        self.rig.animation_data.action = None
        for name, frames in self.strikes.items():
            info[name]['bell_strikes'] = {'frames': frames, 'seconds': [round(f / mk.FPS, 3) for f in frames]}
        for a in acts.values():
            bpy.data.actions.remove(a)
        mk.set_action(self.rig, bpy.data.actions['Idle'])
        self.scene.frame_start, self.scene.frame_end = 1, 241
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=str(OUT))
        meta = {'fps': mk.FPS, 'rig': RIG, 'bones': len(self.rig.data.bones), 'clips': info}
        (PROOF / 'clips.json').write_text(json.dumps(meta, indent=2) + '\n', encoding='utf-8')
        log('saved', OUT)

    def store(self, name, poses, loop, source, **extra):
        mk.write_action(self.rig, name, poses)
        entry = {'frames': len(poses), 'seconds': round((len(poses) - 1) / mk.FPS, 3), 'loop': loop, 'source': source}
        entry.update(extra)
        log('clip', name, entry)
        return entry


if __name__ == '__main__':
    BellKeeper().build()
