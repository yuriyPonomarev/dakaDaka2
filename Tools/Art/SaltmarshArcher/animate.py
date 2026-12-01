"""Game clips for the Saltmarsh Archer on the approved v4 rig.

Body motion comes from the retargeted 60 FPS archive
(SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.blend). The approved
static pose of the archer supplies the idle stance, the low bow carry and the
bow-hand grip. Added here: a nockable arrow, a deforming bow string, the quiver
grab, the release and the hit reaction.

Run from the primary checkout:
  & ./Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/SaltmarshArcher/animate.py
"""
import json
import sys
from math import cos, exp, pi, radians
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'SkeletonMotion'))
import motionkit as mk  # noqa: E402

ROOT = mk.ROOT
SRC = ROOT / 'SourceArt/Original/SaltmarshArcher/SaltmarshArcher.blend'
OUT = ROOT / 'SourceArt/Original/SaltmarshArcher/SaltmarshArcher-Animated.blend'
PROOF = ROOT / 'Logs/acceptance/saltmarsh-archer-animation'
RIG = 'Saltmarsh Archer'
UP = Vector((0, 0, 1))
ARM_L = ('Shoulder_L', 'UpperArm_L', 'LowerArm_L', 'Hand_L')
LOWER = ('Hips', 'UpperLeg_L', 'LowerLeg_L', 'Foot_L', 'Toes_L', 'UpperLeg_R', 'LowerLeg_R', 'Foot_R', 'Toes_R')
BREATH = ('Spine', 'Chest', 'Neck', 'Head', 'Shoulder_L', 'Shoulder_R')
DNS = 'Draw_and_Shoot_from_Back_1'

# Phase frames in the archive take Draw_and_Shoot_from_Back_1 (60 FPS),
# measured from the right-hand path against this archer's quiver and bow.
GRAB = (24, 38, 50, 60)          # IK window that brings the pinch to the nocks
PULL_END = 84                    # arrow tip clears the quiver mouth
NOCK = (112, 132, 160, 186)      # IK window onto the string
DRAW_SEGMENT = (1, 165)          # DrawArrow clip
AIM_SEGMENT = (165, 301)         # raise and draw
HOLD_SEGMENT = (301, 349)        # full-draw loop
SHOOT_SEGMENT = (398, 471)       # release (follow-through starts at 405)
RELEASE_AT = 405
BOW_TWIST_DEG = 30               # owner: turn the bow so the string sits nearer the bow hand
TURN = (170, 236)                # Aim frames over which the archer turns square to the target


def log(*a):
    print('ARCHER', *a, flush=True)


def pts_world(o):
    """Vertex positions in armature space (the rig object sits 15 cm below the origin)."""
    to_arm = bpy.data.objects[RIG].matrix_world.inverted() @ o.matrix_world
    return [to_arm @ v.co for v in o.data.vertices]


class Archer:
    def __init__(self):
        bpy.ops.wm.open_mainfile(filepath=str(SRC), use_scripts=False)
        self.scene = bpy.context.scene
        self.scene.render.fps = mk.FPS
        self.rig = bpy.data.objects[RIG]
        self.P = mk.Poser(self.rig)
        self.P.update()
        self.static_world = {n: self.P.m(n) for n in self.P.order}
        self.twist_bow()
        self.seat_bow_in_palm()
        self.measure_props()
        self.skin_cloth()
        self.add_bones_and_meshes()
        self.P = mk.Poser(self.rig)
        self.static = self.P.capture()
        self.static['Arrow'] = (Vector(), Quaternion(), Vector((.001, .001, .001)))
        self.P.apply(self.static)
        self.tighten_bow_grip()
        grip = {n: self.static[n] for n in self.P.order if mk.is_finger(n) and n.endswith('_L')}
        self.grip_L = grip
        self.relax_R = {n: self.static[n] for n in self.P.order if mk.is_finger(n) and n.endswith('_R')}
        self.hook_R = {}
        for n, (loc, q, s) in grip.items():
            r = n[:-2] + '_R'
            curl = Quaternion().slerp(mk.mirror_quat(q), .85)
            self.hook_R[r] = (self.relax_R[r][0], curl, self.relax_R[r][2])

    # ------------------------------------------------------------------ setup
    def tighten_bow_grip(self):
        """Owner, 30 Nov: close the bow fist harder. Curl each finger joint further
        around the leather grip until it touches; the thumb closes onto the grip."""
        P = self.P
        P.apply(self.static)
        gc, a, r = self.grip_axis()
        for f in ('Index', 'Middle', 'Ring', 'Little'):
            for k in (1, 2, 3):
                P.pb[f'{f}{k}_L'].rotation_quaternion = (1, 0, 0, 0)
        P.update()

        def axis_dist(p):
            v = p - gc
            return (v - a * v.dot(a)).length

        def clearance(bone):
            h, t = P.head(bone), P.pb[bone].tail
            return min(axis_dist(h.lerp(t, k / 6)) for k in range(1, 7))
        gap = .0085
        report = {}
        chains = [(f, ((1, 95), (2, 105), (3, 80))) for f in ('Index', 'Middle', 'Ring', 'Little')]
        chains.append(('Thumb', ((1, 20), (2, 40))))
        for finger, joints in chains:
            added = 0
            for k, limit in joints:
                bone = f'{finger}{k}_L'
                base = P.pb[bone].rotation_quaternion.copy()
                d0 = axis_dist(P.pb[bone].tail)
                P.rotate_about(bone, Quaternion(a, radians(3)))
                sign = 1 if axis_dist(P.pb[bone].tail) < d0 else -1
                best = 0
                for deg in range(0, limit + 1):
                    P.pb[bone].rotation_quaternion = base
                    P.update()
                    P.rotate_about(bone, Quaternion(a, radians(sign * deg)))
                    if clearance(bone) < r + gap:
                        break
                    best = deg
                P.pb[bone].rotation_quaternion = base
                P.update()
                P.rotate_about(bone, Quaternion(a, radians(sign * best)))
                added += best
            report[finger] = added
        for n in self.static:
            if mk.is_finger(n) and n.endswith('_L'):
                self.static[n] = (P.pb[n].location.copy(), P.pb[n].rotation_quaternion.copy(), P.pb[n].scale.copy())
        tips = {f: round(axis_dist(P.pb[f + '3_L'].tail) - r, 4) for f in ('Index', 'Middle', 'Ring', 'Little')}
        log('bow grip radius', round(r, 4), 'extra curl deg', report, 'fingertip gap to grip m', tips)

    def grip_axis(self):
        lap = np.vstack([np.array(pts_world(o)) for o in bpy.data.objects if o.name.startswith('Bow | leather lapping')])
        gc = lap.mean(0)
        a = Vector(np.linalg.svd(lap - gc)[2][0]).normalized()
        gc = Vector(gc)
        r = float(np.median([((Vector(p) - gc) - a * (Vector(p) - gc).dot(a)).length for p in lap]))
        return gc, a, r

    def seat_bow_in_palm(self):
        """Owner, 30 Nov: the grip lies in the corner between the palm and the
        proximal phalanges; the middle and distal phalanges wrap its far side.
        Move the bow so the grip touches the palm just proximal to the knuckles."""
        P = self.P
        gc, a, r = self.grip_axis()
        fingers = ('Index', 'Middle', 'Ring', 'Little')
        mcp = sum((P.head(f + '1_L') for f in fingers), Vector()) / 4
        hand_dir = (P.head('Middle1_L') - P.head('Hand_L')).normalized()
        tips = sum((P.pb[f + '3_L'].tail for f in fingers), Vector()) / 4
        n = (tips - mcp) - hand_dir * (tips - mcp).dot(hand_dir)
        n.normalize()                                   # palmar side
        reach = r + .011                                # grip radius + bone half thickness
        target = mcp + (n - hand_dir).normalized() * (reach * 2 ** .5)
        v = target - gc
        v -= a * v.dot(a)
        arm = self.rig.matrix_world
        m = arm @ Matrix.Translation(v) @ arm.inverted()
        for o in bpy.data.objects:
            if o.name.startswith('Bow |'):
                o.matrix_world = m @ o.matrix_world
        P.update()
        log('bow seated against the palm: grip moved', round(v.length, 3), 'm')

    def twist_bow(self):
        """Rotate the bow about its own long axis so the string comes nearer the bow hand."""
        P = self.P
        parts = [o for o in bpy.data.objects if o.name.startswith('Bow |')]
        limbs = np.array(pts_world(bpy.data.objects['Bow | reflex limbs']))
        c = limbs.mean(0)
        u = Vector(np.linalg.svd(limbs - c)[2][0]).normalized()
        palm = P.head('Middle1_L')
        pivot = Vector(c) + u * (palm - Vector(c)).dot(u)
        string = np.array(pts_world(bpy.data.objects['Bow | string']))
        s_mid = Vector(string.mean(0))
        s_at = s_mid
        wrist = P.head('Hand_L').lerp(P.head('LowerArm_L'), .3)

        def dist(angle):
            q = Quaternion(u, radians(angle))
            p = pivot + q @ (s_at - pivot)
            return (p - wrist).length
        sign = 1 if dist(BOW_TWIST_DEG) < dist(-BOW_TWIST_DEG) else -1
        before = dist(0)
        q = Quaternion(u, radians(sign * BOW_TWIST_DEG)).to_matrix().to_4x4()
        arm = self.rig.matrix_world
        m = arm @ Matrix.Translation(pivot) @ q @ Matrix.Translation(-pivot) @ arm.inverted()
        for o in parts:
            o.matrix_world = m @ o.matrix_world
        P.update()
        log('bow twisted', sign * BOW_TWIST_DEG, 'deg; string to wrist', round(before, 3), '->', round(dist(sign * BOW_TWIST_DEG), 3))

    def measure_props(self):
        P = self.P
        hand = P.m('Hand_L')
        inv = hand.inverted()
        limbs = np.array([inv @ v for v in pts_world(bpy.data.objects['Bow | reflex limbs'])])
        c = limbs.mean(0)
        u = np.linalg.svd(limbs - c)[2][0]
        top_world = hand.to_3x3() @ Vector(u)
        if top_world.z < 0:
            u = -u
        self.bow_c, self.bow_u = Vector(c), Vector(u).normalized()
        string = [inv @ v for v in pts_world(bpy.data.objects['Bow | string'])]
        s_bot = sum(string[:5], Vector()) / 5
        s_top = sum(string[5:], Vector()) / 5
        if (s_top - s_bot).dot(self.bow_u) < 0:
            s_top, s_bot = s_bot, s_top
        self.s_top, self.s_bot = s_top, s_bot
        fist = inv @ P.head('Index1_L')
        t = (fist - self.bow_c).dot(self.bow_u) + .035
        self.rest_local = self.bow_c + self.bow_u * t
        sd = (s_top - s_bot).normalized()
        self.nock_local = s_bot + sd * (self.rest_local - s_bot).dot(sd)
        self.brace = (self.nock_local - self.rest_local).length
        # quiver in chest space
        case = np.array([v for v in pts_world(bpy.data.objects['Quiver | hollow hide case'])])
        cc = case.mean(0)
        qa = np.linalg.svd(case - cc)[2][0]
        if qa[2] < 0:
            qa = -qa
        proj = (case - cc) @ qa
        fl = np.vstack([np.array(pts_world(o)) for o in bpy.data.objects if 'fletching' in o.name])
        chest_inv = P.m('Chest').inverted()
        top = Vector(cc + qa * proj.max())
        bottom = Vector(cc + qa * proj.min())
        nocks = Vector(cc + qa * ((fl - cc) @ qa).max())
        self.q_mouth, self.q_bottom, self.q_nock = (chest_inv @ top, chest_inv @ bottom, chest_inv @ nocks)
        self.arrow_len = round((nocks - bottom).length - .03, 3)
        log('bow brace', round(self.brace, 3), 'arrow length', self.arrow_len)

    def skin_cloth(self):
        """Let the shoulder mantle follow the bow arm and the skirt follow the thighs."""
        P = self.P
        sh, el, wr = P.head('UpperArm_L'), P.head('LowerArm_L'), P.head('Hand_L')
        clav = P.head('Shoulder_L')

        def mantle(p):
            du, tu = mk.segment_distance(p, sh, el)
            dl, _ = mk.segment_distance(p, el, wr)
            dc, _ = mk.segment_distance(p, clav, sh)
            wu = 1 - mk.smooth((du - .05) / .17)
            wl = .6 * (1 - mk.smooth((dl - .05) / .12))
            ws = .5 * (1 - mk.smooth((dc - .04) / .12))
            return {'UpperArm_L': wu * (.35 + .55 * tu), 'LowerArm_L': wl, 'Shoulder_L': ws}

        hips = P.head('Hips')
        legs = {s: (P.head('UpperLeg_' + s), P.head('LowerLeg_' + s)) for s in 'LR'}

        def skirt_for(obj):
            top = max(p.z for p in pts_world(obj))

            def fn(p):
                drop = mk.smooth((top - .03 - p.z) / .32)
                out = {}
                for side, (a, b) in legs.items():
                    d, t = mk.segment_distance(p, a, b)
                    near = 1 - mk.smooth((d - .07) / .16)
                    out['UpperLeg_' + side] = .75 * drop * near
                return out
            return fn

        n = 0
        for o in list(bpy.data.objects):
            if o.type != 'MESH' or o.parent != self.rig or o.parent_type != 'BONE':
                continue
            if o.name.startswith('Mantle |'):
                mk.rigid_to_skinned(o, self.rig, mantle)
                n += 1
            elif o.name.startswith('Skirt |'):
                mk.rigid_to_skinned(o, self.rig, skirt_for(o))
                n += 1
        log('skinned cloth parts', n)

    def add_bones_and_meshes(self):
        rig = self.rig
        P = self.P
        bow_rest = rig.data.bones['Hand_L'].matrix_local @ P.m('Hand_L').inverted()
        hand_r_rest = rig.data.bones['Hand_R'].matrix_local @ P.m('Hand_R').inverted()
        nock_world = P.m('Hand_L') @ self.nock_local
        pinch_world = (P.head('Index2_R') + P.head('Middle2_R')) / 2
        nock_rest = bow_rest @ nock_world
        pinch_rest = hand_r_rest @ pinch_world
        bpy.context.view_layer.objects.active = rig
        rig.select_set(True)
        bpy.ops.object.mode_set(mode='EDIT')
        eb = rig.data.edit_bones
        s = eb.new('BowString')
        s.head = nock_rest
        s.tail = nock_rest + Vector((0, -.06, 0))
        s.parent = eb['Hand_L']
        a = eb.new('Arrow')
        a.head = pinch_rest
        a.tail = pinch_rest + Vector((0, -.1, 0))
        a.parent = eb['Hand_R']
        for b in (s, a):
            b.use_deform = True
        bpy.ops.object.mode_set(mode='OBJECT')
        rest = {n: rig.data.bones[n].matrix_local for n in ('Hand_L', 'BowString', 'Arrow')}
        old = bpy.data.objects['Bow | string']
        string_mat = old.data.materials[0] if old.data.materials else None
        top = bow_rest @ (P.m('Hand_L') @ self.s_top)
        bot = bow_rest @ (P.m('Hand_L') @ self.s_bot)
        self.make_string(top, bot, nock_rest, string_mat)
        bpy.data.objects.remove(old)
        shaft = bpy.data.objects['Quiver | visible shaft 00'].data.materials[0]
        fletch = bpy.data.objects['Quiver | barred fletching'].data.materials[0]
        head = bpy.data.objects['Quiver | brass ferrule'].data.materials[0]
        self.make_arrow(rest['Arrow'], shaft, fletch, head)

    def skinned(self, name, verts, faces, groups, materials, mat_index=None):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([tuple(v) for v in verts], [], faces)
        for m in materials:
            mesh.materials.append(m)
        if mat_index:
            for poly, idx in zip(mesh.polygons, mat_index):
                poly.material_index = idx
        mesh.shade_flat()
        obj = bpy.data.objects.new(name, mesh)
        self.scene.collection.objects.link(obj)
        obj.parent = self.rig
        for bone, weights in groups.items():
            g = obj.vertex_groups.new(name=bone)
            for i, w in weights:
                g.add([i], w, 'REPLACE')
        mod = obj.modifiers.new('Armature', 'ARMATURE')
        mod.object = self.rig
        return obj

    def make_string(self, top, bot, nock, mat):
        r, sides = .0022, 5
        axis = (top - bot).normalized()
        side = axis.cross(Vector((1, 0, 0)))
        if side.length < .1:
            side = axis.cross(Vector((0, 1, 0)))
        side.normalize()
        other = axis.cross(side)
        verts, faces = [], []
        for center in (bot, nock, top):
            for k in range(sides):
                ang = 2 * pi * k / sides
                verts.append(center + (side * cos(ang) + other * np.sin(ang)) * r)
        for ring in range(2):
            for k in range(sides):
                a0, a1 = ring * sides + k, ring * sides + (k + 1) % sides
                faces.append((a0, a1, a1 + sides, a0 + sides))
        groups = {'Hand_L': [(i, 1.0) for i in list(range(sides)) + list(range(2 * sides, 3 * sides))],
                  'BowString': [(i, 1.0) for i in range(sides, 2 * sides)]}
        self.skinned('Bow | string', verts, faces, groups, [mat] if mat else [])

    def make_arrow(self, rest, shaft, fletch, head):
        L = self.arrow_len
        verts, faces, mats = [], [], []

        def ring(y, r, n=6):
            base = len(verts)
            for k in range(n):
                ang = 2 * pi * k / n
                verts.append(Vector((r * cos(ang), y, r * np.sin(ang))))
            return base
        a = ring(0.0, .0042)
        b = ring(L - .055, .0042)
        for k in range(6):
            faces.append((a + k, a + (k + 1) % 6, b + (k + 1) % 6, b + k))
            mats.append(0)
        faces.append(tuple(range(a + 5, a - 1, -1)))
        mats.append(0)
        # iron head
        h0 = ring(L - .06, .0105, 3)
        tip = len(verts)
        verts.append(Vector((0, L, 0)))
        for k in range(3):
            faces.append((h0 + k, h0 + (k + 1) % 3, tip))
            mats.append(2)
        faces.append((h0 + 2, h0 + 1, h0))
        mats.append(2)
        # three barred vanes
        for k in range(3):
            ang = 2 * pi * k / 3 + pi / 2
            d = Vector((cos(ang), 0, np.sin(ang)))
            i = len(verts)
            verts += [d * .004 + Vector((0, .025, 0)), d * .004 + Vector((0, .145, 0)),
                      d * .019 + Vector((0, .13, 0)), d * .02 + Vector((0, .04, 0))]
            faces.append((i, i + 1, i + 2, i + 3))
            mats.append(1)
            faces.append((i + 3, i + 2, i + 1, i))
            mats.append(1)
        verts = [rest @ v for v in verts]
        obj = self.skinned('Arrow | nocked shaft', verts, faces, {'Arrow': [(i, 1.0) for i in range(len(verts))]},
                           [shaft, fletch, head], mats)
        obj.data.shade_flat()

    # --------------------------------------------------------------- helpers
    def pinch(self):
        return (self.P.head('Index2_R') + self.P.head('Middle2_R')) / 2

    def set_fingers(self, hook):
        P = self.P
        for n, v in self.grip_L.items():
            P.pb[n].rotation_quaternion = v[1]
        for n in self.relax_R:
            q0 = self.relax_R[n][1]
            q1 = self.hook_R[n][1].copy()
            q1.make_compatible(q0)
            P.pb[n].rotation_quaternion = q0.slerp(q1, hook)
        P.update()

    def correct_bow(self, keep=.4, max_twist=80, max_swing=35):
        """Turn the forearm, then the wrist, so the bow stands closer to vertical."""
        P = self.P
        u = P.m('Hand_L').to_3x3() @ self.bow_u
        d = (u * keep + UP * (1 - keep)).normalized()
        f = (P.head('Hand_L') - P.head('LowerArm_L')).normalized()
        up_ = (u - f * u.dot(f))
        dp = (d - f * d.dot(f))
        if up_.length > 1e-4 and dp.length > 1e-4:
            ang = up_.normalized().angle(dp.normalized())
            if up_.cross(dp).dot(f) < 0:
                ang = -ang
            ang = max(-radians(max_twist), min(radians(max_twist), ang))
            P.rotate_about('LowerArm_L', Quaternion(f, ang))
        u = P.m('Hand_L').to_3x3() @ self.bow_u
        q = u.rotation_difference(d)
        if q.angle > radians(max_swing):
            q = Quaternion(q.axis, radians(max_swing))
        P.rotate_about('Hand_L', q)

    def reach(self, goal, w):
        """Move the right hand so the pinch moves toward goal by weight w."""
        if w <= 1e-4:
            return
        P = self.P
        cur = self.pinch()
        target = cur.lerp(goal, w)
        P.two_bone_ik('UpperArm_R', 'LowerArm_R', 'Hand_R', P.head('Hand_R') + (target - cur))

    def turn(self, gamma):
        """Turn the archer square to the target: hips with planted feet, then the spine."""
        if abs(gamma) < 1e-5:
            return
        P = self.P
        P.rotate_about('Hips', Quaternion(UP, gamma * .5))
        for side in 'LR':
            foot = self.static_world['Foot_' + side]
            P.two_bone_ik('UpperLeg_' + side, 'LowerLeg_' + side, 'Foot_' + side, foot.translation, keep_hand=False)
            P.set_matrix('Foot_' + side, foot)
        P.rotate_about('Spine', Quaternion(UP, gamma * .25))
        P.rotate_about('Chest', Quaternion(UP, gamma * .25))

    def body_from_clip(self, clip_pose, arm_clip_w, breath=None):
        """Static legs and hips; clip spine orientation, head and arms."""
        P = self.P
        P.apply(clip_pose)
        spine_rot = P.m('Spine').to_3x3()
        pose = dict(clip_pose)
        for n in LOWER:
            pose[n] = self.static[n]
        P.apply(pose)
        P.set_matrix('Spine', Matrix.Translation(P.head('Spine')) @ spine_rot.to_4x4())
        if arm_clip_w < 1:
            self.correct_bow()
            clip_arm = {n: (P.pb[n].location.copy(), P.pb[n].rotation_quaternion.copy(), P.pb[n].scale.copy())
                        for n in ARM_L}
            mixed = mk.blend_pose({n: self.static[n] for n in ARM_L}, clip_arm, arm_clip_w)
            P.apply(mixed)
        else:
            self.correct_bow()

    def string_and_arrow(self, drawn, held, nocked_dir_w, carry_dir=None, release_t=None):
        """Key BowString and Arrow bones for the current body pose."""
        P = self.P
        hand = P.m('Hand_L')
        nock_rest = hand @ self.nock_local
        arrow_rest = hand @ self.rest_local
        pinch = self.pinch()
        offset = Vector()
        if drawn:
            offset = pinch - nock_rest
        if release_t is not None and release_t >= 0:
            t = release_t / mk.FPS
            offset = self.release_offset * exp(-t / .025) * cos(2 * pi * t / .045)
        P.set_matrix('BowString', Matrix.Translation(nock_rest + offset) @ P.m('BowString').to_3x3().to_4x4())
        if not held:
            P.pb['Arrow'].scale = (.001, .001, .001)
            P.pb['Arrow'].location = (0, 0, 0)
            P.pb['Arrow'].rotation_quaternion = (1, 0, 0, 0)
            P.update()
            return None
        aim = (arrow_rest - pinch).normalized()
        if carry_dir is not None:
            q = carry_dir.rotation_difference(aim)
            d = Quaternion().slerp(q, nocked_dir_w) @ carry_dir
        else:
            d = aim
        prev = self.arrow_rot
        if prev is None:
            ref = self.rig.data.bones['Arrow'].matrix_local.to_3x3()
            prev = ref
        cur_y = prev.col[1].normalized()
        rot = (cur_y.rotation_difference(d).to_matrix() @ prev)
        self.arrow_rot = rot
        m = Matrix.Translation(pinch) @ rot.to_4x4()
        P.set_matrix('Arrow', m)
        P.pb['Arrow'].scale = (1, 1, 1)
        P.update()
        return d

    def snapshot(self):
        return self.P.capture()

    # ------------------------------------------------------------------ clips
    def build(self):
        PROOF.mkdir(parents=True, exist_ok=True)
        acts = mk.load_actions([DNS, 'Idle', 'Walking', 'Running', 'Shot_and_Slow_Fall_Backward'])
        P = self.P
        info = {}
        self.arrow_rot = None
        self.release_offset = Vector()

        # Idle: approved stance with breathing taken from the archive idle.
        idle_src = P.sample(acts['Idle'], range(1, 242))
        idle = []
        for p in idle_src:
            pose = mk.additive(self.static, idle_src[0], p, .7, BREATH)
            P.apply(pose)
            self.set_fingers(0)
            self.string_and_arrow(False, False, 0)
            idle.append(self.snapshot())
        idle[-1] = idle[0]
        self.idle0 = idle[0]
        info['Idle'] = self.store('Idle', idle, loop=True, source='archive Idle (breathing) on the approved static stance')

        # Walk: archive bow walk, in place, bow arm in the approved low carry.
        walk_src = mk.smooth_cycle(P.sample(acts['Walking'], range(1, 64)))
        body = bpy.data.objects['AnatomicalSkeleton']
        speed = mk.planted_speed(P, walk_src)
        walk = []
        for p in walk_src:
            pose = dict(p)
            for n in ARM_L:
                pose[n] = self.static[n]
            P.apply(pose)
            self.set_fingers(0)
            self.string_and_arrow(False, False, 0)
            walk.append(self.snapshot())
        walk[-1] = walk[0]
        walk, lift, _ = mk.ground_clip(P, walk, [body])
        log('walk grounded by', round(lift, 3))
        info['Walk'] = self.store('Walk', walk, loop=True, source='archive Walking (in place), bow arm in the approved low carry',
                                  ground_speed_mps=round(speed, 3))

        # Draw-and-shoot cycle from the archive take.
        dns = P.sample(acts[DNS], range(1, 472))
        aim = Vector()
        for f in range(HOLD_SEGMENT[0], HOLD_SEGMENT[1] + 1):
            self.body_from_clip(dns[f - 1], 1)
            d = (P.m('Hand_L') @ self.rest_local - self.pinch())
            d.z = 0
            aim += d.normalized()
        phi = np.arctan2(aim.y, aim.x)
        self.gamma = float(-np.pi / 2 - phi)
        self.gamma = (self.gamma + np.pi) % (2 * np.pi) - np.pi
        log('aim yaw correction deg', round(np.degrees(self.gamma), 1))
        frames = {}
        carry = None
        aim_dirs = []
        for f in range(1, 472):
            clip = dns[f - 1]
            arm_w = mk.ramp(f, 60, 110) * (1 - mk.ramp(f, 440, 471))
            self.body_from_clip(clip, arm_w)
            self.turn(self.gamma * mk.ramp(f, *TURN))
            # pinch to the quiver nocks during the grab
            chest = P.m('Chest')
            self.reach(chest @ self.q_nock, mk.window(f, *GRAB))
            held = GRAB[1] <= f < RELEASE_AT
            hook = mk.ramp(f, GRAB[0], GRAB[1]) * (1 - mk.ramp(f, RELEASE_AT, RELEASE_AT + 5))
            self.set_fingers(hook)
            # pinch onto the string while nocking
            nock_goal = P.m('Hand_L') @ self.nock_local
            self.reach(nock_goal, mk.window(f, *NOCK))
            drawn = f >= NOCK[1] and f < RELEASE_AT
            if held and f <= PULL_END:
                chest = P.m('Chest')
                carry = ((chest @ self.q_bottom) - self.pinch()).normalized()
                w_dir = 0.0
            elif held:
                w_dir = mk.ramp(f, PULL_END, NOCK[1])
            else:
                w_dir = 1.0
            if f == RELEASE_AT:
                self.release_offset = self.pinch() - P.m('Hand_L') @ self.nock_local
            rel = f - RELEASE_AT if f >= RELEASE_AT else None
            d = self.string_and_arrow(drawn, held, w_dir, carry if held and f < NOCK[1] + 20 else None, rel)
            if HOLD_SEGMENT[0] <= f <= HOLD_SEGMENT[1] and d is not None:
                aim_dirs.append(d.copy())
            frames[f] = self.snapshot()

        def seg(a, b):
            return [frames[f] for f in range(a, b + 1)]

        draw = seg(*DRAW_SEGMENT)
        for i in range(len(draw)):
            w = mk.ramp(i, 0, 22)
            draw[i] = mk.blend_pose(self.idle0, draw[i], w)
        info['DrawArrow'] = self.store('DrawArrow', draw, source=f'{DNS} {DRAW_SEGMENT}',
                                       events={'ArrowInHand': GRAB[1] - DRAW_SEGMENT[0], 'Nocked': NOCK[1] - DRAW_SEGMENT[0]})
        aim = seg(*AIM_SEGMENT)
        info['Aim'] = self.store('Aim', aim, source=f'{DNS} {AIM_SEGMENT}')
        hold = seg(*HOLD_SEGMENT)
        n = len(hold)
        for i in range(n - 14, n):
            hold[i] = mk.blend_pose(hold[i], hold[0], mk.ramp(i, n - 14, n - 1))
        info['AimHold'] = self.store('AimHold', hold, loop=True, source=f'{DNS} {HOLD_SEGMENT} looped')
        shoot = [hold[0]] + seg(*SHOOT_SEGMENT)
        for i in range(1, 8):
            shoot[i] = mk.blend_pose(hold[0], shoot[i], mk.ramp(i, 0, 7))
        m = len(shoot)
        for i in range(m - 26, m):
            shoot[i] = mk.blend_pose(shoot[i], self.idle0, mk.ramp(i, m - 26, m - 1))
        info['Shoot'] = self.store('Shoot', shoot, source=f'{DNS} {SHOOT_SEGMENT} with authored release',
                                   events={'Release': RELEASE_AT - SHOOT_SEGMENT[0] + 1})
        yaw = [np.degrees(np.arctan2(-d.x, -d.y)) for d in aim_dirs]
        pitch = [np.degrees(np.arcsin(d.z)) for d in aim_dirs]
        info['AimHold']['arrow_yaw_from_forward_deg'] = [round(min(yaw), 1), round(max(yaw), 1)]
        info['AimHold']['arrow_pitch_deg'] = [round(min(pitch), 1), round(max(pitch), 1)]

        # Hit: authored flinch on the idle stance.
        hit = []
        nf = 39
        for i in range(nf):
            P.apply(self.idle0)
            t = i / mk.FPS
            k = (smooth_pulse(t, .07, .5))
            X = Vector((1, 0, 0))
            for bone, deg in (('Spine', -5), ('Chest', -9), ('Neck', -7), ('Head', -12)):
                P.rotate_about(bone, Quaternion(X, radians(deg * k)))
            P.rotate_about('Head', Quaternion(UP, radians(9 * k)))
            P.rotate_about('Shoulder_R', Quaternion(Vector((0, 1, 0)), radians(8 * k)))
            P.rotate_about('UpperArm_R', Quaternion(Vector((0, 1, 0)), radians(14 * k)))
            P.rotate_about('Shoulder_L', Quaternion(Vector((0, 1, 0)), radians(-6 * k)))
            P.rotate_about('Jaw', Quaternion(X, radians(14 * k)))
            self.set_fingers(0)
            self.string_and_arrow(False, False, 0)
            hit.append(self.snapshot())
        hit[-1] = self.idle0
        info['Hit'] = self.store('Hit', hit, source='authored flinch on the idle stance')

        # Death: archive fall, entered from the idle stance.
        fall = P.sample(acts['Shot_and_Slow_Fall_Backward'], range(1, 266))
        death = []
        for i, p in enumerate(fall):
            pose = dict(p)
            P.apply(pose)
            self.set_fingers(0)
            self.string_and_arrow(False, False, 0)
            snap = self.snapshot()
            death.append(mk.blend_pose(self.idle0, snap, mk.ramp(i, 0, 18)))
        death_tail, lift, _ = mk.ground_clip(P, death[18:], [body])
        # keep the entry blend continuous: ramp the same lift in over the first 18 frames
        for i in range(18):
            P.apply(death[i])
            m = P.m('Hips')
            m.translation.z += lift * mk.ramp(i, 0, 18)
            P.set_matrix('Hips', m)
            death[i] = dict(death[i])
            death[i]['Hips'] = (P.pb['Hips'].location.copy(), death[i]['Hips'][1], death[i]['Hips'][2])
        death = death[:18] + death_tail
        log('death grounded by', round(lift, 3))
        info['Death'] = self.store('Death', death, source='Shot_and_Slow_Fall_Backward')

        # Run: archive Running in place, bow arm in the approved low carry (game chase/retreat speed).
        run_src = mk.smooth_cycle(P.sample(acts['Running'], range(1, 40)))
        run = []
        for p in run_src:
            pose = dict(p)
            for n in ARM_L:
                pose[n] = self.static[n]
            P.apply(pose)
            self.set_fingers(0)
            self.string_and_arrow(False, False, 0)
            run.append(self.snapshot())
        run[-1] = run[0]
        run, _, _ = mk.ground_clip(P, run, [bpy.data.objects['AnatomicalSkeleton']])
        info['Run'] = self.store('Run', run, loop=True, source='archive Running (in place), bow arm in the low carry',
                                 ground_speed_mps=round(mk.planted_speed(P, run), 3))

        # Attack: the one bow clip the game scrubs by normalized time (EnemyAttackPhase archer timeline):
        # 0-0.20 arrow from the quiver and nocked, 0.20-0.45 raise and draw (held there through the rest of
        # the windup), 0.45-0.50 release, 0.50-0.92 follow-through and lower, 0.92-1 idle stance.
        total = 180
        cut = [round(total * x) for x in (0.20, 0.45, 0.50, 0.92)]
        attack = (mk.resample(draw, 0, len(draw) - 1, cut[0] + 1)[:-1]
                  + mk.resample(aim, 0, len(aim) - 1, cut[1] - cut[0] + 1)[:-1]
                  + mk.resample(shoot, 8, 20, cut[2] - cut[1] + 1)[:-1]
                  + mk.resample(shoot, 20, len(shoot) - 1, cut[3] - cut[2] + 1)[:-1]
                  + [self.idle0] * (total - cut[3] + 1))
        info['Attack'] = self.store('Attack', attack, source='DrawArrow + Aim + Shoot on the game bow timeline',
                                    events={'Release': cut[1]})

        for a in acts.values():
            bpy.data.actions.remove(a)
        mk.set_action(self.rig, bpy.data.actions['Idle'])
        self.scene.frame_start, self.scene.frame_end = 1, 241
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=str(OUT))
        meta = {'fps': mk.FPS, 'rig': RIG, 'bones': len(self.rig.data.bones),
                'arrow_length_m': self.arrow_len, 'bow_brace_m': round(self.brace, 3), 'clips': info}
        (PROOF / 'clips.json').write_text(json.dumps(meta, indent=2) + '\n', encoding='utf-8')
        log('saved', OUT)

    def store(self, name, poses, loop=False, source='', events=None, **extra):
        mk.write_action(self.rig, name, poses, scale_bones=('Arrow',), always_loc=('BowString', 'Arrow'))
        entry = {'frames': len(poses), 'seconds': round((len(poses) - 1) / mk.FPS, 3), 'loop': loop,
                 'source': source}
        if events:
            entry['events'] = {k: {'frame': v, 'seconds': round(v / mk.FPS, 3)} for k, v in events.items()}
        entry.update(extra)
        log('clip', name, entry)
        return entry


def smooth_pulse(t, peak, end):
    if t <= 0 or t >= end:
        return 0.0
    if t < peak:
        return mk.smooth(t / peak)
    return 1 - mk.smooth((t - peak) / (end - peak))


if __name__ == '__main__':
    Archer().build()
