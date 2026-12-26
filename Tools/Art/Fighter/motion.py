"""Fighter's in-place animation library. Blender +Y forward, metres. No external motions.

The same joints drive both cameras. The belt and equipment follow their wearer.
Timing is in seconds, from the project data cited by Docs/Art/Fighter_Spec.md.
"""
import json
from math import acos, atan2, sin, cos, sqrt, pi, radians
import bpy
from mathutils import Vector as V, Quaternion as Q, Matrix

FPS = 60
SIDES = ((1, 'r'), (-1, 'l'))
DIRS = ('F', 'FR', 'R', 'BR', 'B', 'BL', 'L', 'FL')
UP = V((0, 0, 1))
TAU = 2*pi


def rot(d, axis='Z'):
    return Q({'Z': UP, 'X': V((1, 0, 0)), 'Y': V((0, 1, 0))}[axis], radians(d))


def smooth(t):
    t = min(1., max(0., t))
    return t*t*(3 - 2*t)


def frame(finger, thumb):
    """Right handed frame, fingers down the metacarpals and thumb along the hilt."""
    a = V(finger).normalized()
    c = a.cross(V(thumb)).normalized()
    return Matrix((a, c.cross(a), c)).transposed().to_quaternion()


def sword(yaw, pitch, roll):
    q = rot(-yaw) @ rot(pitch, 'X')
    return q @ rot(roll, 'Y') @ frame((0, 0, -1), (0, 1, 0))


def shield(yaw, pitch=0):
    return rot(-yaw) @ rot(pitch, 'X') @ frame((1, 0, 0), (0, 0, 1))


def lerp(a, b, t):
    return tuple(x+(y-x)*t for x, y in zip(a, b))


def sample(keys, time):
    """Monotonic cubic, zero derivative at planted endpoints, C1 through the swing."""
    if time <= keys[0][0]:
        return keys[0][1]
    if time >= keys[-1][0]:
        return keys[-1][1]
    i = next(i for i in range(len(keys)-1) if time <= keys[i+1][0])
    x, a = keys[i]
    y, b = keys[i+1]
    d = y-x
    t = (time-x)/d

    def tangent(j, n):
        if j == 0 or j == len(keys)-1:
            return 0.
        l, m, r = keys[j-1:j+2]
        u = (m[1][n]-l[1][n])/(m[0]-l[0])
        v = (r[1][n]-m[1][n])/(r[0]-m[0])
        return (2*u*v)/(u+v) if u*v > 0 else 0.

    return tuple(v+smooth(t)*(w-v)+d*t*(1-t)*((1-t)*tangent(i, j)-t*tangent(i+1, j))
                 for j, (v, w) in enumerate(zip(a, b)))


# Coordinates in the player's aim frame. Torso yaw, lean, hip displacement.
# Right wrist XYZ, blade yaw/elevation, roll about the grip. Left wrist XYZ, shield yaw.
READY = (-9, 4, 0, 0, -.048,   .281,.246,1.207, 14,67, 16,   -.29,.298,1.218,-38)
GUARD = (-19, 9, -.018,.037,-.095,  .371,.182,1.253, 22,74,24,  -.137,.504,1.425,-9)
TUCK  = (-3, 5, 0, 0,-.045,   .279,.095,.977,  1,25, 1,   -.28,.095,.977,-59)

# Each step starts at the preceding step's exit. No intermediate neutral pose.
OUT1 = (30,10,-.04,.063,-.102, -.040,.475,1.115, -61,-23,-61,  -.503,-.080,1.144,-82)
OUT2 = (-19,6,.01,-.018,-.064, .467,.142,1.220, 79,22,73,    -.31,.265,1.174,-45)
CUTS = (
    [(0., READY),
     (.265,(-28,3,.046,-.036,-.079, .482,.012,1.512, 97,65, 73, -.211,.338,1.30,-29)),
     (.399,(-14,6,.023,.009,-.071, .488,.261,1.602, 72,38, 71, -.30,.310,1.31,-43)),
     (.50, (13,8,-.012,.051,-.079, .188,.592,1.434, 10,12,17, -.405,.198,1.242,-63)),
     (.603,(33,11,-.045,.076,-.104, -.027,.547,1.185, -47,3,-49, -.489,-.034,1.17,-84)),
     (.738,(35,10,-.047,.074,-.112, -.040,.428,1.082, -73,-30,-78, -.493,-.071,1.115,-84)),
     (.837, OUT1)],
    [(0., OUT1),
     (.270,(35,6,-.032,.024,-.085, -.097,.462,1.346, -69,20,-69, -.492,-.056,1.061,-81)),
     (.4,  (26,7,-.018,.059,-.089, -.104,.507,1.407, -47,19,-52, -.435,.050,1.064,-81)),
     (.478,(12,10,.002,.078,-.084, .188,.588,1.319, 3, 9,  0, -.412,.125,1.133,-67)),
     (.557,(-7,9,.028,.040,-.083, .465,.383,1.244, 56, 7,56, -.364,.218,1.196,-52)),
     (.715,(-25,7,.046,-.017,-.09,.527,.095,1.162, 89,12,79, -.254,.27,1.253,-37)),
     (.933,OUT2)],
    [(0., OUT2),
     (.394,(-24,5,.048,-.045,-.076, .31,.122,1.251, 8,25, 9,  -.26,.298,1.26,-37)),
     (.600,(-4,8,.014,.026,-.074, .251,.216,1.29,-3,20,1,  -.312,.287,1.257,-41)),
     (.754,(26,12,-.043,.125,-.115,.067,.686,1.254,-6,9,-3, -.47,.121,1.198,-78)),
     (.854,(25,12,-.045,.121,-.117,.067,.683,1.251,-6,9,-3, -.47,.124,1.196,-78)),
     (1.24,(3,6,-.013,.028,-.081,.213,.371,1.248,1,42,6, -.33,.24,1.194,-47)),
     (1.667,READY)]
)


class Pose:
    """World-space posing converted to local quaternion curves, no stretch or world root motion."""
    def __init__(self, arm):
        self.arm = arm
        self.rest = {b.name:b.head_local.copy() for b in arm.data.bones}
        self.base = {b.name:b.matrix_local.to_quaternion() for b in arm.data.bones}
        self.parent = {b.name:b.parent.name if b.parent else None for b in arm.data.bones}

    def delta(self, b):
        if not b:
            return Q()
        if b in self.r:
            return self.r[b]
        return self.delta(self.parent[b])

    def point(self, b):
        if b == 'pelvis':
            return self.rest[b]+self.hip
        p = self.parent[b]
        return self.point(p)+self.delta(p) @ (self.rest[b]-self.rest[p])

    def limb(self, name, side, goal, pole, hand):
        names = ('upperarm','lowerarm','hand') if name=='arm' else ('thigh','calf','foot')
        a,b,c = (n+'_'+side for n in names)
        u,v = self.rest[b]-self.rest[a], self.rest[c]-self.rest[b]
        l, m = u.length,v.length
        axis = goal-self.point(a)
        d = min(max(axis.length, abs(l-m)+.01), l+m-.006)
        axis.normalize()
        bend = (pole-axis*axis.dot(pole)).normalized()
        k = (l*l-m*m+d*d)/(2*d)
        upper = axis*k + bend*sqrt(max(l*l-k*k,0))
        lower = axis*d-upper
        qa, qb = u.rotation_difference(upper), v.rotation_difference(lower)
        if name == 'arm':
            # Keep the knuckle line inside the bend cone when cutting past centre.
            if side=='r':
                d = hand @ V((.6,0,-.8))
                angle = acos(min(1.,max(-1.,d.dot(lower.normalized()))))
                excess = max(0.,angle-radians(47))
                if excess > 0:
                    hand = Q(d.cross(lower).normalized(),excess) @ hand
            # Spread the axial hand turn along the lower arm.
            local = hand @ qb.inverted()
            axis = lower.normalized()
            twist = 2*atan2(V(tuple(local)[1:]).dot(axis), local.w)
            twist = (twist+pi)%TAU - pi
            qb = Q(axis, .45*sin(twist)) @ qb
        self.r.update({a:qa, b:qb, c:hand})

    def setup(self, values, steps, breath=0, crouch=0, bank=0, fall=0):
        yaw, lean, x,y,z, rx,ry,rz, az,el,roll, lx,ly,lz, angle = values
        self.hip = V((x,y,z))
        # Cap altitude by both legs so that each planted point remains reachable.
        for sign, side in SIDES:
            target = steps[side][0]
            o = self.rest['thigh_'+side]+self.hip
            ll = sum((self.rest[a+'_'+side]-self.rest[b+'_'+side]).length
                     for a,b in (('thigh','calf'), ('calf','foot'))) - .007
            cap = sqrt(max(.01, ll*ll-(o.x-target.x)**2-(o.y-target.y)**2))
            self.hip.z -= max(0, o.z-target.z-cap)
        self.r = {'pelvis':rot(.35*yaw) @ rot(-fall,'X')}
        for j, k in enumerate((.52,.68,.88,.95,1.), 1):
            self.r['spine_%02i'%j] = rot(yaw*k) @ rot(-lean*k-fall+breath*k, 'X') @ rot(bank*k,'Y')
        self.r['neck_01'] = rot(.53*yaw) @ rot(-lean*.4-fall, 'X')
        self.r['head'] = rot(yaw*.16) @ rot(-lean*.16-fall,'X') @ rot(bank*.24,'Y')
        for s, side in SIDES:
            self.r['clavicle_'+side] = self.r['spine_05'] @ rot(-s*max(0,(rz if s==1 else lz)-1.31)*36, 'Y')
            foot, ori = steps[side]
            self.limb('leg',side,foot,V((s*(.25+.42*crouch),1,0)),ori)
            wrist = V((rx,ry,rz) if s==1 else (lx,ly,lz))
            wrist.z += .007*breath + self.hip.z-z
            hand = sword(az,el,roll) if s==1 else shield(angle)
            hand = hand @ frame((s*.6,0,-.8),(0,1,0)).inverted()
            self.limb('arm',side,wrist,V((s*.75,-.81-1.6*smooth((.065-ly)/.13),-1)) if s<0 else V((1,-.36,-1.+1.10*smooth((62-el)/45))),hand)

    def neutral(self):
        return {side:(self.rest['foot_'+side]+V((s*.015,-s*.098,0)),rot(-12*s)) for s,side in SIDES}

    def keys(self, f, prev):
        for name, q in self.r.items():
            b = self.arm.pose.bones[name]
            b.rotation_mode = 'QUATERNION'
            base = self.base[name]
            rel = base.inverted() @ self.delta(self.parent[name]).inverted() @ q @ base
            if name in prev and prev[name].dot(rel)<0:
                rel.negate()
            prev[name] = rel
            b.rotation_quaternion = rel
            b.keyframe_insert('rotation_quaternion', frame=f, group=name)
        b = self.arm.pose.bones['pelvis']
        b.location = self.base['pelvis'].inverted() @ self.hip
        b.keyframe_insert('location',frame=f,group='pelvis')


def walking(p, t, i, speed, duration, run, crouch):
    theta = pi*i/4
    axis = V((sin(theta),cos(theta),0))
    contact = .29 if run else .56
    ang = TAU*t
    steps = {}
    for s, side in SIDES:
        f = (t + (.5 if s==1 else 0))%1.
        swing = max(0, (f-contact)/(1-contact))
        lift = sin(pi*swing)**2
        dist = speed*duration*(.5*contact - f + smooth(swing))
        v = axis*dist
        # Outside foot tracks slightly wider on the swing. Reserve a fore/aft
        # lane for the crossing foot during side steps.
        v.x += s*(.015+.05*lift + .018*crouch)
        v.y += s*(.101*abs(sin(theta)))
        v.z = lift*(.207 if run else .092 if not crouch else .079)
        v.z += (.041 if run else .014) * sin(pi*swing)**2 * cos(pi*swing)
        pitch = (-31 if run else -19)*sin(TAU*swing)*lift
        steps[side] = (p.rest['foot_'+side]+v, rot(-6*s) @ rot(pitch,'X'))
    a = sin(ang-.2)
    b = cos(ang-.2)
    v = list(READY)
    v[0] += (10 if run else 6)*b*cos(theta)
    v[1] += 5*run+22*crouch
    v[2] = -.035*a
    v[3] = -.065*crouch
    v[4] -= (.048 if run else .038)+.255*crouch+(.034 if run else .017)*cos(2*ang+.75)
    v[6] += (.092 if run else .067)*b
    v[7] += .029*b-.26*crouch
    v[9] += 5*a
    v[12] -= .063*b
    v[13] -= .018*a+.26*crouch
    p.setup(v, steps, crouch=crouch, bank=-2*a)


def build(arm):
    scene = bpy.context.scene
    scene.render.fps = FPS
    arm.animation_data_create()
    ctrl = arm.animation_data
    ctrl.action = None
    for b in arm.pose.bones:
        b.matrix_basis = Matrix.Identity(4)
    p = Pose(arm)
    actions = []
    def clip(name, sec, fn, loop=False, events=()):
        count = round(FPS*sec)
        act = bpy.data.actions.new('A_Fighter_'+name)
        ctrl.action = act
        act.use_fake_user = True
        act.use_cyclic = loop
        act['duration_s'] = sec
        act['events_json'] = json.dumps(dict(events))
        for marker, time in events:
            act.pose_markers.new(marker).frame = 1+round(FPS*time)
        prev = {}
        for k in range(count+1):
            fn(k/count)
            p.keys(k+1,prev)
        actions.append(act)
        return act

    def static(t, vals, c=0.):
        p.setup(vals, p.neutral(), breath=.8*sin(TAU*t), crouch=c)

    def gesture(name, sec, keys, events=(), c=0.):
        clip(name,sec,lambda t:p.setup(sample(keys,sec*t), p.neutral(),crouch=c),False,events)

    def adjust(vals, **d):
        v = list(vals)
        for k,x in d.items():
            v['turn lean x y z rx ry rz az el roll lx ly lz angle'.split().index(k)] = x
        return tuple(v)

    clip('Idle_SwordShield', 4., lambda t:static(t, READY), True)
    clip('Idle_Free', 4., lambda t:static(t, TUCK), True)
    crouch = adjust(READY, lean=30, y=-.086,z=-.35,ry=.325,rz=.913,lz=.975,ly=.335)
    clip('Crouch_Idle', 3.6, lambda t:static(t,crouch,1.), True)
    for name in ('Crouch_In','Crouch_Out'):
        def lower(t):
            c = smooth(t if name.endswith('_In') else 1-t)
            p.setup(lerp(READY,crouch,c),p.neutral(),crouch=c)
        clip(name,.6,lower)
    for name, duration, speed, run, low in (
            ('Walk',.9,1.5,False,False), ('Run',.6,4.3,True,False),
            ('Crouch_Walk',.8,1.7,False,True), ('Sprint',.55,5.2,True,False)):
        for i, d in enumerate(DIRS[:1] if name=='Sprint' else DIRS):
            events = [('L_Plant',0),('R_Plant',duration*.5),('L_ToeOff',duration*(.29 if run else .56)),
                      ('R_ToeOff',duration*(.79 if run else .06))]
            clip(name+'_'+d, duration, lambda t:walking(p,t,i,speed,duration,run,low),True,events)
    for sign, side in SIDES:
        def turn(t):
            steps = p.neutral()
            for s,k in SIDES:
                f = 2*t-(0 if sign==s else 1)
                a = 90*sign*(smooth(t)-smooth(f))
                u,r = steps[k]
                steps[k] = (rot(a) @ u + UP*(.09*sin(pi*max(0,min(f,1)))**2),rot(a) @ r)
            p.setup(adjust(READY,turn=-9-14*sign*sin(TAU*t),z=-.048-.035*sin(TAU*t)**2),steps)
        clip('Turn_'+side.upper()+'90', .8, turn, events=(('Pivot',.4),))
    for name, reverse in (('Start',False),('Stop',True)):
        def edge(t):
            f = 1-t if reverse else t
            s = p.neutral()
            u,q = s['l']
            s['l'] = (u+V((0,.18*smooth(f),.095*sin(pi*f)**2)), q)
            p.setup(adjust(READY,y=.06*smooth(f),lean=4+6*sin(pi*f),z=-.048-.039*f),s)
        clip(name,.4,edge)

    for i, (keys,window) in enumerate(zip(CUTS,((.399,.603),(.4,.557),(.6,.754)))):
        duration = keys[-1][0]
        events = [('ActiveBegin',window[0]),('ActiveEnd',window[1]),('RecoveryEnd',duration)]
        if i<2:
            events.append(('Transition',duration))
        gesture('Attack_%02i'%(i+1),duration,keys,events)
        if i<2:
            middle = adjust(READY, rx=.132,ry=.404,rz=1.245,az=-55,el=33,roll=-46,lx=-.416,ly=.039,lz=1.12,angle=-75)
            via = [(.204,middle)] if i==0 else []
            gesture('Recover_%02i'%(i+1),.43,[(0,keys[-1][1]),*via,(.43,READY)])
    gesture('Guard_Raise',.4,[(0,READY),(.15,lerp(READY,GUARD,.82)),(.4,GUARD)],[('GuardReady',.15)])
    clip('Guard_Hold',1.6,lambda t:static(t,GUARD),True)
    gesture('Guard_Lower',.4,[(0,GUARD),(.4,READY)])
    for name,d,k in (('Weak',.45,.36),('Mid',.90,.69),('Heavy',1.30,1.)):
        shove = adjust(GUARD,turn=-8,lean=-7,y=-.094,z=-.175,ry=.068,rz=1.169,
                       lx=-.19,ly=.287,lz=1.371,angle=-17)
        gesture('Block_'+name,d,[(0,GUARD),(.115,lerp(GUARD,shove,k)),(.46*d,lerp(GUARD,shove,.73*k)),(d,GUARD)])
    open_arm = adjust(READY,rx=.485,ry=.111,rz=1.30,az=49,el=61,roll=51,lx=-.506,
                      ly=.108,lz=1.21,angle=-69,lean=-14,y=-.094,z=-.154)
    gesture('GuardBreak',.74,[(0,GUARD),(.255,open_arm),(.74,TUCK)])
    gesture('Stagger',.95,[(0,TUCK),(.21,adjust(TUCK,lean=26,y=-.04,z=-.17,ry=.304,ly=.281)),(.95,READY)])
    gesture('WallRecoil',.7,[(0,CUTS[0][3][1]),(.107,adjust(READY,ry=.461,rz=1.44,el=48,lx=-.452,ly=.104,lz=1.25,angle=-72)),(.253,adjust(open_arm,el=95,az=15,roll=18)),(.7,READY)])
    for name,s,f in (('Front',0,-1), ('Back',0,1), ('L',1,0), ('R',-1,0)):
        v = adjust(READY,x=s*.094,lean=5+16*f,turn=-9-24*s, y=.083*f,z=-.102,
                   rx=.325+s*.07,lx=-.325+s*.07,ry=.263+f*.102,ly=.308+f*.102)
        gesture('Hit_'+name,.6,[(0,READY),(.135,v),(.6,READY)])

    launch = adjust(READY,z=-.02,lean=6,rz=1.326,lz=1.29)
    brace = adjust(READY,z=-.245,lean=22,y=-.048,rz=.96,lz=1.023)
    gesture('Jump_Start',.35,[(0,READY),(.204,brace),(.35,launch)],[('LiftOff',.35)])
    for name,is_fall in [('Jump_Loop',False),('Fall_Loop',True)]:
        def air(t):
            s = p.neutral()
            for n,k in SIDES:
                h,q = s[k]
                amount = (.075 if is_fall else .163)+.017*sin(TAU*t)
                s[k] = (h + V((n*.016, -.048*n, amount*(1-.46*n))), q @ rot(-16-8*n,'X'))
            p.setup(launch,s,breath=sin(TAU*t))
        clip(name,.65,air,True)
    for k,d,w in [('Soft',.45,.49),('Heavy',.72,1.)]:
        gesture('Land_'+k,d,[(0,launch),(.147,lerp(launch,brace,w)),(d,READY)],[('Ground',0)])

    # Prop passes define body poses & transfer events. Attachment is owned by runtime.
    sheath = adjust(READY,turn=27,lean=12,rx=-.072,ry=.167,rz=1.063,az=11,el=46,
                    lx=-.417,ly=.105,angle=-77)
    draw = adjust(READY,turn=13,rx=.109,ry=.452,rz=1.347,az=-24,el=33,roll=-23)
    gesture('Equip',1.1,[(0,TUCK),(.27,sheath),(.77,draw),(1.1,READY)],[('ToHand',.27)])
    gesture('Unequip',1.,[(0,READY),(.32,draw),(.73,sheath),(1.,TUCK)],[('ToSheath',.73)])
    hold = adjust(READY,rx=.16,ry=.222,rz=1.24,lx=-.04,ly=.426,lz=1.233,angle=-28)
    pull = adjust(hold,turn=-22,rx=.228,ry=.132,rz=1.205,lz=1.11,lean=16)
    belt = adjust(TUCK,rx=.21,ry=.147,rz=1.04,lean=11)
    gesture('Reload_Crossbow',2.673,[(0,hold),(.52,adjust(hold,rx=.104,ry=.412,rz=1.202)),
            (1.297,pull),(1.65,belt),(2.21,adjust(hold,rx=.045,ry=.325,rz=1.315)),(2.673,hold)],
            [('StringCatch',1.297),('SeatBolt',2.21),('Ready',2.673)])
    drink = adjust(TUCK,rx=.079,ry=.229,rz=1.555,el=122,lean=-3,az=12,roll=35)
    gesture('Potion',2.,[(0,TUCK),(.29,belt),(.94,drink),(1.36,adjust(drink,el=143,rz=1.594)),(1.82,belt),(2.,TUCK)],
            [('Grab',.29),('Drink',1.36),('Release',1.82)])
    torch = adjust(TUCK,rx=.361,ry=.278,rz=1.314,az=24,el=69,roll=19)
    clip('Torch_Hold',3.6,lambda t:static(t,torch),True)
    for n,k in enumerate((1,-1),1):
        prep = adjust(torch,rx=.28+k*.18,rz=1.44,az=47*k,turn=-21*k)
        hit = adjust(torch,rx=.25-.14*k,ry=.51,rz=1.172,az=-24*k,el=22,turn=13*k)
        gesture('Torch_Swing_0'+str(n),1.,[(0,torch),(.36,prep),(.64,hit),(1.,torch)])
    def die(t):
        a,b = smooth(t/.62),smooth((t-.31)/.53)
        v = adjust(TUCK,lean=-6*a,turn=-8*(1-b),y=-.365*a,z=-.786*b-.045,ry=.05-.56*b,
                   rz=1.-.91*b,rx=.28+.175*b,lx=-.28-.184*b,ly=.055-.593*b,lz=1.-.911*b)
        p.setup(v,p.neutral(),fall=-82*b)
    clip('Death',1.5,die)
    ctrl.action = actions[0]
    scene.frame_start = 1
    scene.frame_end = round(actions[0].frame_range[1])
    scene.frame_set(1)
    return actions

