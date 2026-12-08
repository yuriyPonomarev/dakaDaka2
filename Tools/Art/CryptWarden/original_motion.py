"""Original Crypt Warden actions. Run with Blender --background --factory-startup --python."""
import json
from math import atan2, cos, sin, pi, radians, sqrt
from pathlib import Path
import sys

import bpy
from mathutils import Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from walk_revision import cyclic, finger_grip, place_transverse_grip, surface_fit
from animate import ASSETS, curves, frame_rotation, set_action

OUT = ASSETS / 'CryptWarden-Original'
PROOF = Path.cwd() / 'Logs/acceptance/crypt-warden-original'
FPS = 60
V = Vector
X, Y, Z = (V(a) for a in ((1, 0, 0), (0, 1, 0), (0, 0, 1)))
LOOPS = {'Idle', 'Ready', 'Walk', 'Run', 'BlockHold', 'Dead'}
# Intervals in seconds. Endpoints of the actions are included in the exported curves.
TAKES = {
    'Idle': 2.8, 'Alert': .75, 'Ready': 2.0, 'Walk': 1.10, 'Run': .78,
    'Attack_Sweep': 1.32, 'Attack_Overhead': 1.58,
    'BlockRaise': .42, 'BlockHold': 1.6, 'BlockImpact': .67, 'BlockLower': .52,
    'Hit': .88, 'Death': 1.78, 'Dead': 1.0,
}


def turn(axis, degrees):
    return Quaternion(axis, radians(degrees))


def ease(x):
    x = max(0., min(1., x))
    return x * x * (3 - 2 * x)


def curve(t, keys):
    for (a, v), (b, w) in zip(keys, keys[1:]):
        if t <= b:
            return v + (w - v) * ease((t - a) / (b - a))
    return keys[-1][1]


def path(t, points):
    return curve(t, [(time, V(values)) for time, values in points])


class Skeleton:
    """Absolute delta rotations in rest-space; derive parent-local curves once per sample."""
    def __init__(self, rig):
        self.rig = rig
        self.bones = {b.name: b for b in rig.data.bones}
        self.heads = {n: b.head_local.copy() for n, b in self.bones.items()}
        self.rest = {n: b.matrix_local.to_quaternion() for n, b in self.bones.items()}
        self.grip = {b.name: b.rotation_quaternion.copy() for b in rig.pose.bones
                     if b.name.startswith(('Thumb', 'Index', 'Middle', 'Ring', 'Little'))}
        self.grip.update(finger_grip(rig,bpy.data.objects['SwordSocket']))
        self.mount = {}
        self.grip_offset = {}
        for side, name in [('R', 'SwordSocket'), ('L', 'ShieldSocket')]:
            hand = rig.matrix_world @ rig.pose.bones['Hand_' + side].matrix
            relative = hand.inverted() @ bpy.data.objects[name].matrix_world
            self.mount[side] = relative.to_quaternion()
            self.grip_offset[side] = relative.translation.copy()

    def parent_delta(self, n):
        p = self.bones[n].parent
        return self.delta.get(p.name, Quaternion()) if p else Quaternion()

    def head(self, n):
        p = self.bones[n].parent
        if not p:
            return self.hip
        return self.head(p.name) + self.parent_delta(n) @ (self.heads[n] - self.heads[p.name])

    def chain(self, names, goal, pole):
        a, b, c = names
        start = self.head(a)
        upper, lower = self.heads[b] - self.heads[a], self.heads[c] - self.heads[b]
        u, l = upper.length, lower.length
        line = goal - start
        axis = line.normalized()
        d = max(abs(u-l)+.003, min(u+l-.003, line.length))
        along = (u*u - l*l + d*d) / (2*d)
        bend = (pole - axis * pole.dot(axis)).normalized()
        elbow = start + axis * along + bend * sqrt(max(0., u*u-along*along))
        target = start + axis * d
        # Rotate both segments with their shared bend plane; this keeps the elbow hinge stable.
        src_normal = upper.cross(lower).normalized()
        dst_normal = (elbow-start).cross(target-elbow).normalized()
        for n, source, direction in ((a, upper, elbow-start), (b, lower, target-elbow)):
            q = source.rotation_difference(direction)
            normal = q @ src_normal
            twist = normal.rotation_difference(dst_normal)
            self.delta[n] = twist @ q

    def hand(self, side, goal, pole, item_rotation):
        self.chain([s+'_'+side for s in ('UpperArm','LowerArm','Hand')], goal, pole)
        n = 'Hand_' + side
        desired = item_rotation @ self.mount[side].inverted() @ self.rest[n].inverted()
        if side=='R':
            lower='LowerArm_R'
            fore=(self.head(n)-self.head(lower)).normalized()
            palm=(self.heads['Middle1_R']-self.heads[n]).normalized()
            intended=desired@palm
            # Bend within the carry envelope while allowing axial roll along the forearm.
            correction=intended.rotation_difference(fore)
            if correction.angle>self.wrist_limit:
                desired=Quaternion(correction.axis,correction.angle-self.wrist_limit)@desired
            rest_fore=(self.heads[n]-self.heads[lower]).normalized()
            parallel=self.delta[lower]@rest_fore
            rel=self.delta[lower].inverted()@desired
            roll=2*atan2(Vector((rel.x,rel.y,rel.z)).dot(rest_fore),rel.w)
            self.delta[lower]=Quaternion(parallel,roll)@self.delta[lower]
            local=self.rest[lower].inverted()@self.parent_delta(lower).inverted()@self.delta[lower]@self.rest[lower]
            actual=local.to_swing_twist('Y')[1]
            adjusted=radians(58)*sin(actual)
            untwist=Quaternion(parallel,adjusted-actual)
            self.delta[lower]=untwist@self.delta[lower]
            desired=untwist@desired
        self.delta[n] = desired

    def walking_feet(self,t):
        """Keep the contact point fixed; choose hip height from the loaded knee."""
        targets={}
        heights=[]
        reach_limits=[]
        for side,sign in [('L',1),('R',-1)]:
            p=(t+(.5 if side=='R' else 0))%1
            pitch=cyclic((-17,-2,0,0,1,3,5,10,20,39,49,42,29,17,2,-14),p)
            stance=.60
            stride=1.29*TAKES['Walk']
            y=.091+stride*(p-stance/2)
            if p>stance:
                u=(p-stance)/(1-stance)
                y-=stride*(u-sin(2*pi*u)/(2*pi)+.105*sin(pi*u)**2)
            pivot=V((.051*sign,-.130,-.086)) if pitch>0 else V((0,.046,-.086))
            foot=V((.098*sign,y,.093))+pivot-turn(X,pitch)@pivot
            hip=self.head('UpperLeg_'+side)
            l1=(self.heads['UpperLeg_'+side]-self.heads['LowerLeg_'+side]).length
            l2=(self.heads['LowerLeg_'+side]-self.heads['Foot_'+side]).length
            knee=cyclic((17,25,28,29,30,27,22,17,20,34,54,67,69,62,44,21),p)
            dy=hip-foot
            vertical=sqrt(max(.01,l1*l1+l2*l2+2*l1*l2*cos(radians(knee))-dy.x*dy.x-dy.y*dy.y))
            base=hip.z-self.hip.z
            if p<=stance:
                weight=ease(p/.09)*ease((stance-p)/.09)
                heights.append((weight,foot.z+vertical-base))
                span=l1+l2-.004
                reach_limits.append(foot.z+sqrt(max(.01,span*span-dy.x*dy.x-dy.y*dy.y))-base)
            targets[side]=(p,pitch,foot,vertical,base)
        self.hip.z=sum(w*z for w,z in heights)/sum(w for w,_ in heights)
        self.hip.z=min(self.hip.z,min(reach_limits))
        result={}
        for side,(p,pitch,foot,vertical,base) in targets.items():
            if p>stance:
                w=ease((p-stance)/.06)*ease((1-p)/.07)
                foot.z+=w*max(0,self.hip.z+base-vertical-foot.z)
            result[side]=foot,pitch,p
        return result

    def pose(self, name, t):
        self.delta = {}
        phase = 2*pi*t
        self.wrist_limit=radians(11+3*cos(phase-.4) if name=='Walk' else 14)
        breath = sin(phase)
        idle = 1. if name == 'Idle' else 1-ease(t) if name == 'Alert' else 0.
        block = {'BlockRaise': ease(t), 'BlockHold': 1., 'BlockImpact': 1.,
                 'BlockLower': 1-ease(t)}.get(name, 0.)
        jolt = curve(t, [(0,0),(.16,1),(.48,.35),(1,0)]) if name == 'BlockImpact' else 0.
        hit = curve(t, [(0,0),(.13,1),(.36,.78),(.70,-.12),(1,0)]) if name == 'Hit' else 0.
        sway = breath if name in ('Idle','Ready','BlockHold') else 0.
        gait = name in ('Walk','Run')
        run = name == 'Run'
        self.hip = V((.016*idle, .035 + .040*idle, 1.08 + .018*idle + .007*sway - .038*block - .043*jolt - .05*hit))
        yaw, pitch, roll = -7+4*idle, 4-2*idle, 0
        chest_yaw = -6
        sword = V((-.35, -.28, .14))
        shield = V((.286, -.335, .195))
        blade = V((-.37,-.52,.88))
        face = V((.49,-1,.1))
        shield_normal = V((.28,-1,.05))
        shield_up = V((-.10,0,1))
        sword += V((-.037,.05,-.10))*idle
        blade = blade.lerp(V((-.63,-.69,-.39)),idle)
        shield += V((.04,.037,-.075))*idle
        sword += V((.014,.003,.014))*sway
        shield.z += .009*sway
        shield += V((-.125,-.083,.165))*block + V((.027,.073,.035))*jolt
        shield_normal += V((-.23,0,.22))*block
        sword += V((-.025,.025,.048))*block
        chest_yaw += 7*block - 12*jolt
        pitch += 5*block - 13*jolt - 21*hit
        roll += 9*hit
        chest_yaw += 17*hit
        sword += V((-.08,.09,.04))*hit
        shield += V((.07,.06,-.045))*hit
        if gait:
            yaw += 7*sin(phase)
            chest_yaw -= 15*sin(phase)
            pitch += 8 if run else 3
            self.hip.x += (.036 if run else .050)*cos(phase-pi*.42)
            self.hip.z += (.045 if run else .027)*(-cos(2*phase)) - (.084 if run else .050)
            sword += V((0,.086 if run else .048,.043))*sin(phase)
            shield += V((0,-.071 if run else -.043,-.021))*sin(phase)
            if run:
                shield += V((.024,-.020,.092))
        if name=='Walk':
            # CMU 35_01 shows a small double rise, rotation between pelvis and shoulders,
            # and unequal timing of load acceptance and swing. Author the equipped walk at 60 FPS.
            self.hip.x=cyclic((0,.020,.032,.031,.023,.013,0,-.020,-.032,-.031,-.023,-.013),t)
            self.hip.z=1.101+cyclic((-.015,-.008,.007,.013,.008,-.004)*2,t)
            yaw=-3+cyclic((-3,-2,-1,0,1,2.5,3,2,1,0,-1,-2.5),t)
            chest_yaw=-5-yaw+cyclic((4,4,3,1,-1,-3,-4,-4,-3,-1,1,3),t)
            roll=cyclic((2.8,1.8,.1,-1,-2,-2.3,-2.8,-1.8,-.1,1,2,2.3),t)
            pitch=3+cyclic((-.6,.4,1.1,.3,-.4,-.7)*2,t)
            sword=V((-.34,-.24,.105+cyclic((.008,0,-.008,-.013,-.012,-.005,0,.008,.015,.017,.013,.011),t)))
            sword.y+=cyclic((-.052,-.049,-.030,0,.022,.042,.052,.049,.03,0,-.022,-.042),t)
            shield.y+=.028*cos(phase-.22)
        if name.startswith('Attack'):
            overhead = name.endswith('Overhead')
            prep, cross, settle = (.46,.65,.79) if overhead else (.38,.58,.73)
            recoil = curve(t, [(0,0),(prep,1),(cross,-.85),(settle,-.65),(1,0)])
            yaw += (10 if overhead else -17)*recoil
            chest_yaw += (6 if overhead else -22)*recoil
            pitch += (-6 if overhead else -4)*recoil
            self.hip += V((-.049,.047,-.033))*recoil
            if overhead:
                wrists = [(-.36,-.14,.55),(-.28,-.45,.29),(-.33,-.40,.17)]
                axes = [(-.36,.40,.89),(.12,-.97,.24),(.08,-.95,-.31)]
            else:
                wrists = [(-.48,-.10,.33),(-.25,-.53,.32),(-.14,-.50,.30)]
                axes = [(-.92,-.10,.43),(.34,-.94,.04),(.78,-.60,.14)]
            times = [0,prep,cross,settle,1]
            sword = path(t, list(zip(times,[sword,*wrists,sword])))
            blade = path(t, list(zip(times,[blade,*axes,blade])))
            shield += V((.135,.015,-.115))*curve(t,[(0,0),(prep,1),(settle,1),(.87,.86),(1,0)])
            if not overhead:
                sword += V((-.095,-.070,.11))*curve(t,[(0,0),(settle,0),(.85,1),(1,0)])
        death = name in ('Death','Dead')
        if death:
            d = t if name == 'Death' else 1.
            self.hip = path(d,[(0,self.hip),(.15,(.035,.10,1.005)),(.38,(.105,.255,.79)),
                              (.62,(.16,.45,.32)),(.77,(.19,.46,.165)),(.88,(.18,.47,.19)),(1,(.18,.48,.165))])
            pitch += curve(d,[(0,0),(.18,-9),(.4,-26),(.64,-56),(.78,-95),(.88,-85),(1,-92)])
            roll += curve(d,[(0,0),(.55,10),(1,4)])
            sword += V((-.19,.005,-.12))*ease(d)
            shield += V((.25,-.035,.10))*ease(d) + V((.09,.29,-.16))*ease((d-.73)/.27)
            self.hip.z += .011*ease(d) - .006*ease((d-.85)/.15)
            self.hip.z += .008*curve(d,[(0,0),(.65,0),(.72,1),(.78,1),(.85,0),(1,0)])
            blade = blade.lerp(V((-.9,-.08,.32)),ease(d))
        pelvis = turn(Z,yaw) @ turn(Y,roll*.70) @ turn(X,pitch*(.48+.52*ease(d) if death else .48))
        torso = turn(Z,yaw+chest_yaw) @ turn(Y,roll) @ turn(X,pitch)
        self.delta.update(Hips=pelvis, Spine=pelvis.slerp(torso,.48), Chest=torso,
                          Neck=torso.slerp(pelvis,.40), Head=torso.slerp(pelvis,.70), Jaw=torso.slerp(pelvis,.70))
        walking=self.walking_feet(t) if name=='Walk' else {}
        for side, sign in [('L',1),('R',-1)]:
            foot = V((.156*sign,-.093*sign,.093))
            foot_pitch = 0.
            if run:
                p = (t + (.5 if side=='R' else 0.)) % 1.
                stance = .42 if run else .60
                speed = 2.55 if run else 1.29
                travel = speed * TAKES[name] * stance
                toe_angle, heel_angle = (22,-12) if run else (17,-9)
                if p < stance:
                    foot_pitch = curve(p/stance,[(0,heel_angle),(.23,0),(.62,0),(1,toe_angle)])
                    foot.y += travel*(p/stance-.5)
                else:
                    u = (p-stance)/(1-stance)
                    # Preserve the incoming/outgoing ground velocity across toe-off and landing.
                    f = u - sin(2*pi*u)/(2*pi)
                    foot.y += travel*.5 + speed*TAKES[name]*(1-stance)*u - speed*TAKES[name]*f
                    foot.z += (.21 if run else .105)*sin(pi*u)**2
                    foot_pitch = toe_angle*(1-ease(u)) + heel_angle*ease(u) + 10*sin(2*pi*u)
                pivot = V((.051*sign,-.183,-.085)) if foot_pitch>0 else V((0,.046,-.086))
                foot += pivot - turn(X,foot_pitch) @ pivot
            if walking:
                foot,foot_pitch,p=walking[side]
            if death:
                foot += V((.115*sign,-.47 if sign<0 else -.34,.026))*ease(d)
                foot_pitch += -19*ease(d)
                foot.z -= .006*ease((d-.85)/.15)
            self.chain(['UpperLeg_'+side,'LowerLeg_'+side,'Foot_'+side],foot,V((.09*sign,-1,.02)))
            self.delta['Foot_'+side] = turn(X,foot_pitch)
            self.delta['Toes_'+side] = turn(X, min(foot_pitch,0) if p<.62 else foot_pitch*ease((p-.62)/.12)) if name=='Walk' else self.delta['Foot_'+side]
            reach = (sword if side=='R' else shield)
            shoulder = 'Shoulder_'+side
            uplift = max(0, reach.z-.19)
            self.delta[shoulder] = torso @ turn(Y,-sign*uplift*47) @ turn(Z,-sign*(4 + max(0,-reach.y-.28)*35))
            # Wrists and gear travel with the rib cage; clavicles participate in high reaches.
            if side=='R':
                neutral = V((-.37,-.52,.88)).normalized()
                rotation = neutral.rotation_difference(blade.normalized()) @ frame_rotation(face,neutral)
            else:
                rotation = frame_rotation(shield_normal,shield_up)
            goal, facing = self.hip+torso@reach, torso@rotation
            pole = torso@V((sign*.76,.50,-.83))
            if death:
                # Settle the weapon and shield onto the ground after the body's impact.
                weight = ease((d-.69)/.29)
                if side=='R':
                    axis=V((-1,-2,0)).normalized()
                    resting = turn(axis,-70)@frame_rotation(Z,axis)
                    origin = V((-.30,.65,.11))
                else:
                    resting = frame_rotation(V((.67,0,.74)),Y)
                    origin = V((.81,.61,.177))
                palm = resting @ self.mount[side].inverted()
                goal = goal.lerp(origin-palm@self.grip_offset[side],weight)
                facing = facing.slerp(resting,weight)
                pole = pole.lerp(V((sign*.30,.80,.15)),weight)
                if side=='R' and weight:
                    # Rest the hand and sword as a unit. Find an elbow on the upper-arm sphere
                    # at the height required to lay the grip down with a straight wrist.
                    fore=palm @ self.rest['Hand_R'].inverted() @ (self.heads['Middle1_R']-self.heads['Hand_R']).normalized()
                    start=self.head('UpperArm_R')
                    upper=(self.heads['UpperArm_R']-self.heads['LowerArm_R']).length
                    lower=(self.heads['Hand_R']-self.heads['LowerArm_R']).length
                    elbow=origin-palm@self.grip_offset[side]-fore*lower
                    dz=max(-upper+.002,min(upper-.002,elbow.z-start.z))
                    lateral=elbow-start
                    lateral.z=0
                    elbow=start+lateral.normalized()*sqrt(upper*upper-dz*dz)+Z*dz
                    goal=goal.lerp(elbow+fore*lower,weight)
                    pole=pole.lerp((elbow-start).normalized(),weight)
            self.hand(side,goal,pole,facing)
        basis = {}
        for n in self.bones:
            if n in self.grip:
                basis[n] = self.grip[n]
            elif n in self.delta:
                basis[n] = self.rest[n].inverted() @ self.parent_delta(n).inverted() @ self.delta[n] @ self.rest[n]
            else:
                basis[n] = Quaternion()
        root_offset = self.rest['Hips'].inverted() @ (self.hip-self.heads['Hips'])
        return basis, root_offset


def build():
    PROOF.mkdir(parents=True,exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=str(ASSETS/'CryptWarden.blend'),use_scripts=False)
    sc = bpy.context.scene
    rig = sc.objects['Crypt_Warden']
    socket=bpy.data.objects['SwordSocket']
    place_transverse_grip(rig,socket)
    sk = Skeleton(rig)
    rig.location.z += .005
    rig.animation_data_clear()
    surface_fit(rig,sk.grip)
    for action in list(bpy.data.actions):
        bpy.data.actions.remove(action)
    rig.animation_data_create()
    sc.render.fps = FPS
    for name, seconds in TAKES.items():
        count = round(seconds*FPS)
        samples = [sk.pose(name,i/count) for i in range(count+1)]
        action = bpy.data.actions.new(name)
        action.use_fake_user = True
        rotations, hips = zip(*samples)
        curves(action,rig,rotations,hips)
        action['cyclic'] = name in LOOPS
        if name in ('Walk','Run'):
            action['meters_per_second'] = 1.29 if name=='Walk' else 2.55
    set_action(rig,bpy.data.actions['Ready'])
    sc.frame_start, sc.frame_end = 1,121
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT.with_suffix('.blend')))
    print('ORIGINAL ACTIONS',sorted(bpy.data.actions.keys()),flush=True)


if __name__ == '__main__':
    build()
