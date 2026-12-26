"""Original poses and FK/IK bake. Run with the project Blender 5.2 wrapper."""
from pathlib import Path
import bpy, math, sys, json, numpy as np
from math import sin,cos,pi,tau,sqrt,radians as rad
from mathutils import Vector as V, Matrix as M, Quaternion as Q
dest=Path(__file__).resolve().parent
cache=dest.parents[3]/'Logs/acceptance/marrow-motion-1221'/sys.argv[-1]
(cache/'sticks').mkdir(exist_ok=True,parents=True)
bpy.ops.wm.open_mainfile(filepath=str(dest/'Armed.blend'),load_ui=False)
scene=bpy.context.scene
scene.render.fps=60
arm=bpy.data.objects['MarrowGuardRig']
ob=bpy.data.objects['MarrowGuard']
assert len(ob.data.vertices)==9456
X,Y,Z=[V(v) for v in [(1,0,0),(0,1,0),(0,0,1)]]
def rx(a):return Q(X,rad(a))
def ry(a):return Q(Y,rad(a))
def rz(a):return Q(Z,rad(a))
def sat(x):return min(1,max(0,x))
def step(x):
    x=sat(x);return x*x*(3-2*x)
def curve(t,keys):
    # Shape-preserving Hermite through authored beats. Zero slope at a reversal.
    if t<=keys[0][0]:return keys[0][1:]
    if t>=keys[-1][0]:return keys[-1][1:]
    j=next(i for i,k in enumerate(keys) if k[0]>t)
    a,b=keys[j-1:j+1]
    span=b[0]-a[0];u=(t-a[0])/span
    def slope(i,k):
        if i<=0 or i>=len(keys)-1:return 0
        l,m,r=keys[i-1:i+2]
        s=(m[k]-l[k])/(m[0]-l[0]);v=(r[k]-m[k])/(r[0]-m[0])
        return 2*s*v/(s+v) if s*v>0 else 0
    return [x+(y-x)*step(u)+span*u*(1-u)*((1-u)*slope(j-1,k)-u*slope(j,k)) for k,(x,y) in enumerate(zip(a,b)) if k]
bpy.context.view_layer.objects.active=arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
ed=arm.data.edit_bones
def new(n,h,t,p=None):
    b=ed.new(n);b.head=h;b.tail=t
    if p:b.parent=ed[p]
new('Root',(0,0,0),(0,0,.12));ed['Hips'].parent=ed['Root']
bpy.ops.object.mode_set(mode='OBJECT')
pb=arm.pose.bones
R={b.name:b.matrix_local.to_quaternion() for b in arm.data.bones}
P={b.name:b.head_local.copy() for b in arm.data.bones}
B={b.name:b.tail_local-b.head_local for b in arm.data.bones}
def pose(k,rot,where=None):
    # rot is a world-space rotation from rest, never a bone scale.
    par=pb[k].parent
    q=rot if not par else worldQ[par.name].inverted()@rot
    local=R[k].inverted()@q@R[k]
    if k in prev:local.make_compatible(prev[k])
    prev[k]=local.copy()
    pb[k].rotation_quaternion=local
    worldQ[k]=rot
    head=P[k] if not par else heads[par.name]+worldQ[par.name]@(P[k]-P[par.name])
    if where is not None:
        d=where-head
        pb[k].location=R[k].inverted()@(worldQ[par.name].inverted()@d if par else d)
        head=where
    heads[k]=head
def frame(axis,pole):
    axis=axis.normalized();normal=axis.cross(pole).normalized()
    return M((axis,normal,axis.cross(normal))).transposed().to_quaternion()
def leg(side,goal,foot,pole):
    a,b,c=[n+side for n in ('UpperLeg','LowerLeg','Foot')]
    top=heads['Hips']+worldQ['Hips']@(P[a]-P['Hips'])
    v=goal-top;u=v.normalized()
    L,T=B[a].length,B[b].length
    d=min(v.length,L+T-.0003)
    front=(pole-u*pole.dot(u)).normalized()
    along=(d*d+L*L-T*T)/(2*d)
    bend=along*u+front*sqrt(max(0,L*L-along*along))
    rest=B[a]+B[b]
    q=frame(u,front)@frame(rest,B[a]).inverted()
    for name,want in [(a,bend),(b,u*d-bend)]:
        pose(name,(q@B[name]).rotation_difference(want)@q)
    pose(c,foot)
    return (heads[c]-goal).length
sides=[(-1,'_R'),(1,'_L')]
feet={}
for s,side in sides:
    for a,b in [('UpperLeg','LowerLeg'),('LowerLeg','Foot'),('UpperArm','LowerArm')]:
        B[a+side]=P[b+side]-P[a+side]
    B['LowerArm'+side]=P['Hand'+side]-P['LowerArm'+side]
    gids={ob.vertex_groups[t+side].index for t in ('Foot','Toes')}
    feet[s]=[v.co-P['Foot'+side] for v in ob.data.vertices if v.groups[0].group in gids]
# shoulder advance, flare, forearm advance above vertical, horizontal swing, wrist drop, blade cant
right=(-8,27,64,-9,24,7)
left=(22,27,90,-34,0,0)
# Pelvis x, y, height, yaw, chest yaw, lean, tilt, gaze, loose fabric
ready=(0,.009,.909,-7,-11,5,0,0,6)
def arrange(name,f):
    root=air=jaw=look=0
    data,r,l=ready,right,left
    if name=='Idle':
        t=tau*f/60
        u=.5-.5*cos(t)
        data=(.016*u,.009+.011*u,.909-.016*u,-7-3*u,-11-5*u,5+2*u,2*u,2*u,6+3*u)
        r=(-8-4*u,27+2*u,64-6*u,-9+3*u,24-3*u,7+2*u)
        l=(22-4*u,27+3*u,90+5*u,-34-4*u,0,0)
        look=curve(f,[(0,0),(11,4),(25,12),(37,10),(53,-2),(60,0)])[0]
        jaw=4*u
    elif name=='Run':
        t=tau*f/28
        a=cos(t-.28);u=t-tau*4.5/28
        data=(-.032*cos(u),.025,.85-.052*cos(2*u),-10*a,12*a-5,13+2*cos(2*u),-4*cos(u),1+2*sin(2*u),28+9*cos(2*u-.8))
        r=(-8-31*a,31+3*a,63-19*a,-7+10*a,22+8*a,13+4*a)
        l=(14+23*a,30,87+14*a,-20-14*a,0,0)
        jaw=6-3*cos(2*u)
    elif name in ('Slash','Leap'):
        leap=name=='Leap'
        t=f if not leap else f+10
        if leap:
            u=sat((f-8)/15)
            root=-1.65*u
            air=4.905*.25*u*(1-u)
            data=curve(f,[(0,*ready),(4,-.014,.1,.646,-15,-31,30,3,7,10),(8,-.028,-.081,.932,-19,-44,8,6,-6,32),
               (13,-.02,-.087,.903,-8,-21,9,2,2,51),(19,.022,-.13,.83,18,28,30,-9,10,46),(23,.036,-.104,.84,21,34,32,-11,14,39),
               (28,.028,-.046,.586,16,29,39,-6,21,11),(36,.03,-.034,.69,9,14,23,1,7,4),(57,-.017,.02,.92,-11,-19,4,0,-3,9),(76,*ready)])
        else:
            data=curve(f,[(0,*ready),(10,-.04,.057,.873,-14,-30,10,6,-4,8),(20,-.062,.065,.818,-26,-51,2,9,-6,6),
                 (23,-.028,.01,.861,-16,-35,7,5,-2,13),(27,.016,-.11,.819,12,16,18,-6,3,25),
                 (32,.038,-.18,.765,21,36,29,-10,11,34),(40,.025,-.155,.773,20,33,26,-9,9,15),
                 (61,-.028,.035,.865,-3,-9,11,3,0,4),(72,-.011,.023,.916,-10,-15,4,0,-2,9),(85,*ready)])
        t0=10 if leap else 0
        r=curve(t+(0 if leap else 3.2*step(t/20)*step((59-t)/18)),[(t0,*right),(15,12,56,112,-33,17,28),(20,66,59,157,-23,10,21),
             (23,93,42,147,-11,21,14),(26,88,22,95,11,33,5),(29,64,10,62,18,41,0),
             (33,32,14,41,14,42,-5),(40,25,19,43,9,37,-7),(53,-9,39,66,-16,38,5),(69,-15,31,74,-12,21,11),(85,*right)])
        l=curve(t,[(t0,*left),(18,43,38,101,-48,0,0),(23,34,44,92,-34,0,0),(31,-18,51,58,8,0,0),
             (41,-16,46,61,6,0,0),(60,17,32,83,-19,0,0),(85,*left)])
        jaw=curve(t,[(t0,0),(20,12),(26,22),(35,15),(60,0)])[0]
    elif name=='Block':
        data=curve(f,[(0,*ready),(6,.045,-.04,.838,-16,-31,12,-5,-4,10),(12,.059,-.075,.819,-22,-36,14,-3,-2,14),
           (28,.058,-.068,.829,-19,-32,12,-3,-2,7),(35,.022,-.006,.797,-14,-24,7,2,-6,11),(44,.042,-.052,.827,-19,-32,14,-2,0,7),
           (51,.058,-.069,.825,-20,-34,13,-3,-2,10),(60,.058,-.069,.825,-20,-34,13,-3,-2,10),(75,*ready)])
        l=curve(f,[(0,*left),(7,69,34,109,-71,0,0),(11,61,32,105,-69,0,0),(28,64,32,105,-69,0,0),
            (35,44,42,113,-64,0,0),(44,68,31,101,-74,0,0),(48,62,32,106,-70,0,0),(60,62,32,106,-70,0,0),(75,*left)])
        r=curve(f,[(0,*right),(9,-23,34,50,-28,28,1),(29,-26,34,54,-29,26,2),(35,-30,40,67,-22,30,5),(52,-24,35,49,-25,27,1),(63,-19,33,55,-23,29,2),(75,*right)])
    else:
        data=curve(f,[(0,*ready),(5,-.025,.09,.925,4,15,-18,-9,-26,12),(10,-.045,.14,.759,11,22,-5,-13,-8,18),
            (16,-.036,.32,.418,7,14,-15,-11,2,9),(21,-.019,.48,.177,0,4,-42,-5,-21,1),
            (25,-.01,.549,.157,0,0,-85,0,-73,-5),(27,0,.57,.136,0,0,-96,0,-108,-7),
            (30,0,.577,.139,0,0,-93.8,0,-100,-7),(35,0,.58,.136,0,0,-96,0,-108,-7),(45,0,.58,.136,0,0,-96,0,-108,-7)])
        r=curve(f,[(0,*right),(6,26,52,92,-23,26,19),(14,1,64,76,-47,34,17),(22,7,69,59,-67,30,12),(45,0,70,53,-76,27,14)])
        l=curve(f,[(0,*left),(5,47,51,115,-16,0,0),(16,12,64,82,3,0,0),(26,5,69,71,32,0,0),(45,5,70,64,36,0,0)])
        jaw=curve(f,[(0,0),(6,21),(18,10),(27,16),(34,9),(45,9)])[0]
    return root,air,data,[r,l],jaw,look

def target(name,f,s,air):
    x=.193;y=.02-s*.097;lift=pitch=0
    if name=='Run':
        k=(f-(0 if s<0 else 14))%28;x=.124
        if k<=9:
            # Roll on successive support vertices. The contact is stationary in world space.
            prevRot=rz(s*2)
            sole=feet[s]
            xy=V((s*x,-.331,.082))
            angles=[0,0,0,0,0,0,2,7,16,29]
            turns=angles[:int(k)+1]
            if k%1:turns.append((turns[-1]+angles[int(k)+1])*.5)
            for degrees in turns:
                rot=rz(s*2)@rx(degrees)
                pivot=min(sole,key=lambda v:(rot@v).z)
                xy+=prevRot@pivot-rot@pivot
                prevRot=rot
            xy.y+=k*.1
            xy.z=-min((rot@v).z for v in sole)
            return xy,rot
        y,lift,pitch=curve(k,[(8,.435,0,16),(9,.503,0,29),(11,.617,.096,50),(14,.671,.203,67),
              (17,.536,.278,76),(20,.205,.226,49),(23,-.202,.146,4),(25,-.375,.118,-16),(27,-.409,.049,-9),(28,-.331,0,0),(29,-.231,0,0)])
    if name=='Slash' and s<0:
        y,lift=curve(f,[(0,y,0),(16,y,0),(22,-.127,.074),(27,-.412,0),(47,-.412,0),(55,-.126,.067),(65,y,0),(85,y,0)])
    if name=='Leap' and 8<f<23:
        y,lift,pitch=curve(f,[(8,y,0,0),(13,.18+s*.238,.153,44+s*22),(17,.075+s*.31,.206,30+s*26),(21,y+.06,.049,9),(23,y,0,0)])
        lift+=air
    if name=='Death':
        x,y,lift,pitch=curve(f,[(0,x,y,0,0),(16,x,y,0,0),(21,.211,y,0,-12),(26,.246,-.18-s*.047,.06,-46),
           (32,.28,-.234-s*.024,.088,-80),(38,.315,-.245-s*.015,0,-76),(45,.315,-.245-s*.015,0,-76)])
    q=rz(s*(2+16*(step((f-21)/16) if name=='Death' else 0)))@rx(pitch)
    return V((s*x,y,lift-min((q@v).z for v in feet[s]))),q

def solve(name,f):
    root,air,data,arms,jaw,look=arrange(name,f)
    x,y,z,yaw,twist,lean,roll,gaze,flap=data
    dead=name=='Death'
    fall=step((f-12)/15) if dead else 0
    origin=root*Y
    pose('Root',Q(),origin)
    p=lean*(.23+.77*fall)+6*fall
    pel=rz(yaw)@rx(p)@ry(.33*roll)
    loc=V((x,y,z+air))
    goals=[target(name,f,s,air) for s,side in sides]
    for (s,side),(goal,rot) in zip(sides,goals):
        hip=pel@(P['UpperLeg'+side]-P['Hips'])
        d=loc+hip-goal
        reach=B['UpperLeg'+side].length+B['LowerLeg'+side].length-.005
        if d.z>.26 and d.length>reach:
            loc.z=goal.z-hip.z+sqrt(max(.02,reach**2-d.x**2-d.y**2))

    pose('Hips',pel,origin+loc)
    spine=rz((twist+yaw)*.5)@rx((lean+p)*.5)@ry(.6*roll)
    chest=rz(twist)@rx(lean)@ry(roll)
    pose('Spine',spine);pose('Chest',chest)
    pose('Neck',rz(twist*.52+look*.45)@rx(.58*lean+.42*gaze)@ry(roll*.45))
    head=rz(.14*twist+look)@rx(gaze)@ry(.18*roll+fall*19)
    pose('Head',head);pose('Jaw',head@rx(jaw))
    if dead:flap-=curve(f,[(0,0),(17,0),(21,10),(24,9),(26,0),(45,0)])[0]
    pin=heads['Chest']+chest@(P['Mantle']-P['Chest']-.034*fall*Y)
    pose('Mantle',chest@rx(flap-lean*.55*(1-fall)),pin)
    drape=curve(f,[(0,-8),(15,-12),(22,-36),(27,-29),(43,-23),(56,-12),(70,-6),(85,-8)])[0] if name=='Slash' else -8
    if name=='Run':drape=-42+7*cos(tau*f/14)
    if name=='Leap':drape=curve(f,[(0,-8),(4,-56),(8,-19),(14,-51),(19,-47),(23,-22),(28,-68),(41,-38),(58,-10),(76,-8)])[0]
    if dead:drape=curve(f,[(0,-8),(10,-36),(17,-68),(24,-94),(45,-88)])[0]
    pose('Tabard',rz(yaw*.44)@rx(drape))
    pose('RearTabard',rz(yaw*.52)@rx((flap*.7+6)*(1-fall)-92*(step((f-9)/15) if dead else 0)))
    err=[]
    for (s,side),vals,(goal,rot) in zip(sides,arms,goals):
        swing,flare,a,across,drop,cant=vals
        lift=max(0,(swing-23)*.28)
        pose('Shoulder'+side,chest@ry(-s*lift)@rz(-s*(swing-5)*.16))
        upper=rz(twist*.43)@rx(-swing)@ry(-s*flare)
        low=rz(across)@rx(-a)
        hand=low@rx(drop)@rz(cant)
        if dead:
            upEnd=rz(-s*18)@ry(-s*85.05)
            lowEnd=rz(-s*31)@ry(-s*86)
            upper=upper.slerp(upEnd,fall)
            low=low.slerp(lowEnd,fall)
            hand=hand.slerp(lowEnd,fall)
        for k,q in [('UpperArm'+side,upper),('LowerArm'+side,low)]:
            pose(k,q@B[k].rotation_difference(-Z))
        pose('Hand'+side,hand)
        pole=V((s*(.22+.33*step((.84-loc.z)/.2)),-1+fall*.97,fall))
        err.append(leg(side,goal+origin,rot,pole))
    return err
dur={'Idle':60,'Run':28,'Slash':85,'Block':75,'Leap':76,'Death':45}
events={'Idle':[],'Run':[(0,'Right'),(14,'Left')],'Slash':[(25,'CutIn'),(27,'CutOut')],
        'Block':[(5,'Ready'),(12,'Hold'),(28,'Impact'),(60,'Lower')],
        'Leap':[(4,'Lock'),(8,'Launch'),(13,'CutIn'),(20,'CutOut'),(23,'Land')],
        'Death':[(21,'Hips'),(27,'Back'),(38,'Still')]}
arm.animation_data_create()
acts={}
for name,end in dur.items():
    action=bpy.data.actions.new(name)
    action.use_fake_user=True
    arm.animation_data.action=action
    acts[name]=action
    prev={};worldQ={};heads={};errors=[]
    for f in range(end*2+1):
        errors.append(solve(name,f*.5))
        for b in pb:
            b.keyframe_insert('rotation_quaternion',frame=f,group=b.name)
            if b.name in ['Root','Hips','Mantle']:b.keyframe_insert('location',frame=f,group=b.name)
    for fc in action.layers[0].strips[0].channelbag(action.slots[0]).fcurves:
        for pt in fc.keyframe_points:pt.interpolation='LINEAR'
    for k,m in events[name]:action.pose_markers.new(m).frame=2*k
    print(name,'peak foot correction',np.round(np.max(errors,axis=0),4),flush=True)
arm.animation_data.action=acts['Idle']
scene.frame_start=0;scene.frame_end=120;scene.frame_set(0)
# The shared BoneBreak builder loads these actions before finalising Death.
# Running this file alone only samples the earlier, intact fall for comparison.
if __name__=='__main__':
    exec((dest/'inspect_motion.py').read_text())
