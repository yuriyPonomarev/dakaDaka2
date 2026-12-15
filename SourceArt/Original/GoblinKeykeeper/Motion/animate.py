"""Original poses and FK/IK bake. Run with the project Blender 5.2 wrapper."""
from pathlib import Path
import bpy, math, sys, json, numpy as np
from math import sin,cos,pi,tau,sqrt,radians as rad
from mathutils import Vector as V, Matrix as M, Quaternion as Q
dest=Path(__file__).resolve().parent
cache=dest.parents[3]/'Logs/acceptance/goblin-motion-1214'/sys.argv[-1]
(cache/'sticks').mkdir(exist_ok=True,parents=True)
bpy.ops.wm.open_mainfile(filepath=str(dest.parent/'Keykeeper.blend'),load_ui=False)
scene=bpy.context.scene
scene.render.fps=30
arm=bpy.data.objects['KeykeeperRig']
ob=bpy.data.objects['Goblin']
assert len(ob.data.vertices)==7148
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
# The original mesh contains several separate, closed volumes.
adj=[[] for v in ob.data.vertices]
for e in ob.data.edges:
    a,b=e.vertices;adj[a].append(b);adj[b].append(a)
groups=[];seen=set()
for v in ob.data.vertices:
    if v.index in seen:continue
    part=[v.index];seen.add(v.index)
    for i in part:
        for j in adj[i]:
            if j not in seen:seen.add(j);part.append(j)
    groups.append(part)
bind=np.array([v.co[:] for v in ob.data.vertices])
# Move the complete suspension, including the leather loop, closer to the buckle.
hook=V((.042,-.028,0))
for i in range(len(bind)-(112+7*6+5*7+2*(12*7+8*9+3*8)),len(bind)):
    ob.data.vertices[i].co+=hook
    bind[i]+=np.array(hook)
bpy.context.view_layer.objects.active=arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
ed=arm.data.edit_bones
def new(n,h,t,p=None):
    b=ed.new(n);b.head=h;b.tail=t
    if p:b.parent=ed[p]
new('Root',(0,0,0),(0,0,.12));ed['Hips'].parent=ed['Root']
new('Scarf.01',(.018,.122,.999),(.02,.15,.82),'Chest')
new('Scarf.02',(.02,.15,.82),(.02,.17,.59),'Scarf.01')
new('Keyring',V((-.116,-.132,.69))+hook,V((-.116,-.132,.466))+hook,'Hips')
new('EarRing',(-.116,-.11,1.144),(-.116,-.11,1.091),'Head')
bpy.ops.object.mode_set(mode='OBJECT')
for n in ['Scarf.01','Scarf.02','Keyring','EarRing']:ob.vertex_groups.new(name=n)
def skin(i,weights):
    for g in list(ob.data.vertices[i].groups):ob.vertex_groups[g.group].remove([i])
    for n,v in weights.items():
        if v>1e-6:ob.vertex_groups[n].add([i],v,'REPLACE')
for part in groups:
    p=bind[part].mean(axis=0)
    if len(part)==240 and p[1]>.08:
        for i in part:
            z=bind[i,2];a=step((1.06-z)/.1);b=step((.89-z)/.14)
            skin(i,{'Chest':1-a,'Scarf.01':a-b,'Scarf.02':b})
    if len(part)==112 and p[2]>1.05:
        for i in part:skin(i,{'EarRing':1})
    if (len(part)==112 and .63<p[2]<.67 and p[0]<-.08) or min(part)>=7148-2*(12*7+8*9+3*8):
        for i in part:skin(i,{'Keyring':1})
# Use a gradual bend on the continuous forearm/upper-arm volume, trouser leg
# and upper calf. Preserve the solid folds and the toe claws.
for v in ob.data.vertices:
    x,y,z=v.co;suf='.R' if x<0 else '.L'
    names={ob.vertex_groups[g.group].name.rstrip('.RL') for g in v.groups}
    if names<= {'Thigh','Shin'} and .28<z<.445:
        a=step((.426-z)/.123);skin(v.index,{'Thigh'+suf:1-a,'Shin'+suf:a})
    if names<= {'UpperArm','Forearm'} and .75<z<.859:
        a=step((.859-z)/.109);skin(v.index,{'UpperArm'+suf:1-a,'Forearm'+suf:a})
    if names<= {'Chest','Spine','Hips'} and .66<z<.937:
        a=step((.934-z)/.136);b=step((.782-z)/.105)
        skin(v.index,{'Chest':1-a,'Spine':a-b,'Hips':b})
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
    a,b,c=[n+side for n in ('Thigh','Shin','Foot')]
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
def arm_pose(s,side,vals,chest):
    swing,open_,bend,across,tilt,curl=vals
    ca='Clavicle'+side;ua='UpperArm'+side;fa='Forearm'+side;ha='Hand'+side
    lift=max(0,(swing-45)*.19)
    pose(ca,chest@ry(-s*lift)@rz(-s*(swing-5)*.09))
    # Neutral long axis points down, palm faces medially.
    upper=chest@rz(-s*across)@rx(-swing)@ry(-s*open_)
    low=upper@rx(-bend)
    hand=low@rx(-tilt)@rz(-s*(10+curl*.25))
    for k,q in [(ua,upper),(fa,low),(ha,hand)]:
        pose(k,q@B[k].rotation_difference(-Z))
    for i,f in enumerate(['Thumb','Index','Middle','Ring','Little']):
        n=f+side;w=worldQ[ha]@ry(s*curl*(.26 if not i else .57))@rx((i-2)*curl*.08)
        pose(n,w);pose('Tip'+n,w@ry(s*curl*(.38 if not i else .82)))
# FK controls: advance, abduction, elbow flex, horizontal adduction, wrist, curl.
readyR=(-9,27,51,16,1,11);readyL=(9,29,48,13,-8,6)
# Pelvis x, y, height, yaw, torso yaw, pitch, side lean, gaze pitch, scarf lift, key swing
base=(0,0,.556,0,1,7,0,-6,9,-14)
def arrange(clip,f):
    root=0;air=0
    if clip=='Run':
        t=tau*f/22;u=t-tau*3.5/22
        body=(-.025*cos(u),.012,.527-.039*cos(2*u),-10*sin(t+1.94),13*sin(t+1.94),15+2*cos(2*u),-4*cos(u),-7+2*sin(2*u),35+13*cos(2*u-.8),-35-20*cos(t+.45))
        arms=[]
        for s in [-1,1]:
            a=s*cos(t-.26);arms.append((1+42*a,29+5*(1-a),73+16*a,13+7*a,-6+7*a,15+4*a))
    elif clip=='Claw':
        body=curve(f,[(0,*base),(6,.02,.025,.519,-8,-14,10,3,-4,12,-16),(12,.048,.045,.477,-18,-41,4,8,-2,7,-24),(15,.008,.001,.49,-6,-26,10,4,-3,14,-38),(20,-.041,-.09,.482,18,38,22,-9,4,37,-9),(24,-.045,-.111,.452,22,51,26,-12,7,41,-16),(31,-.024,-.07,.489,11,26,19,-7,1,14,-32),(41,.004,.002,.564,-2,-4,6,2,-7,5,-11),(46,*base)])
        arms=[curve(f,[(0,*readyR),(7,-33,55,67,-12,-11,-4),(13,8,79,71,-20,-8,-14),(16,44,62,47,1,4,-16),(19,76,23,18,11,8,-13),(22,49,11,23,25,-2,3),(26,24,29,47,13,-17,18),(33,-10,42,64,7,-9,22),(46,*readyR)]),
              curve(f,[(0,*readyL),(10,41,20,48,12,-8,6),(15,22,28,59,9,0,10),(22,-47,42,38,-27,-7,-9),(29,-26,30,44,-5,0,3),(41,13,22,53,18,0,9),(46,*readyL)])]
    elif clip=='Leap':
        root=-1.42*sat((f-8)/15)
        u=sat((f-8)/15)
        air=4.905*.25*u*(1-u)
        body=curve(f,[(0,*base),(4,.01,.071,.365,-4,-9,32,1,0,17,-37),(6,.006,.02,.407,-3,-5,27,1,-2,26,-36),(8,0,-.077,.579,0,1,15,0,-9,44,-28),(15,0,-.064,.574,4,8,10,2,-3,54,-38),(20,0,-.042,.565,6,13,26,-4,8,62,-30),(23,0,-.01,.549,4,9,36,-4,17,60,-27),(27,-.02,-.058,.351,3,7,45,-8,25,42,-41),(34,-.03,-.06,.387,1,-7,31,-6,11,5,-36),(44,-.016,-.023,.438,-6,-19,21,-4,-4,10,-32),(59,.009,.025,.573,-2,-3,4,2,-9,11,-10),(68,0,.007,.545,0,3,9,-1,-4,8,-17),(76,*base)])
        arms=[curve(f,[(0,*r),(5,-54,49,36,-12,4,9),(8,-17,66,34,-23,-10,0),(12,90,54,60,1,-15,-12),(14,113,36,42,3,-12,-14),(17,95,21,21,7,0,-14),(21,54,17,22,17,3,-8),(25,26,47,35,10,-9,5),(29,8,46,42,8,-9,12),(37,-13,36,49,5,-7,9),(49,-21,28,47,5,-8,5),(60,*r),(76,*r)]) for r in [readyR,readyL]]
        delta=sin(pi*sat((f-6)/22))
        arms[1]=list(arms[1]);arms[1][0]-=14*delta;arms[1][1]+=8*delta
    else:
        body=curve(f,[(0,*base),(4,-.01,.052,.579,3,12,-14,-7,-28,4,-21),(9,.026,.072,.497,5,21,-2,-8,5,19,-32),(15,.04,.145,.358,4,12,-14,-10,3,8,-25),(20,.03,.271,.155,-1,0,-38,-5,-16,0,-14),(23,.02,.325,.122,0,-4,-65,0,-42,-5,-9),(26,.017,.37,.135,0,-1,-91,0,-79,-9,-5),(29,.016,.385,.127,0,1,-83,0,-91,-7,-12),(34,.01,.394,.129,0,0,-90,0,-98,-9,-4),(40,.01,.397,.1268,0,0,-89,0,-95,-9,-3),(47,.01,.397,.1268,0,0,-90,0,-96,-9,-4),(50,.01,.397,.1268,0,0,-90,0,-96,-9,-4)])
        arms=[curve(f,[(0,*r),(5,28,42,61,6,3,-10),(12,-4,54,48,-4,-12,12),(19,7,64,40,0,-12,0),(24,16,69,34,4,-8,-9),(28,0,52+i*12,19,2,-19,3),(32,9,49+i*11,24,2,-12,8),(38,-1,47+i*12,14,2,-14,4),(45,0,45+i*12,12,1,-13,6),(50,0,45+i*12,12,1,-13,6)]) for i,r in enumerate([readyR,readyL])]
    return root,air,body,arms

sides=[(-1,'.R'),(1,'.L')]
feet={}
for s,side in sides:
    gid=ob.vertex_groups['Foot'+side].index
    feet[s]=[v.co-P['Foot'+side] for v in ob.data.vertices if any(g.group==gid and g.weight>.99 for g in v.groups)]
def foot_path(clip,f,s,air):
    x=.17;y=.02+s*.057;lift=pitch=0
    if clip=='Run':
        k=(f-(0 if s==-1 else 11))%22
        x=.109
        if k<=7:y=(k-3.5)/15+.028
        else:
            y,lift,pitch=curve(k,[(6,.195,0,0),(7,.26133,0,0),(9,.358,.053,26),(11,.373,.108,55),(13,.274,.125,63),(15,.061,.116,41),(17,-.159,.088,7),(19,-.263,.059,-16),(20,-.266,.034,-12),(22,-.20533,0,0),(23,-.13866,0,0)])
    if clip=='Claw':
        if s<0:
            y,lift=curve(f,[(0,y,0),(9,y,0),(14,-.111,.048),(18,-.204,0),(31,-.204,0),(36,-.113,.041),(41,y,0),(46,y,0)])
    if clip=='Leap':
        if 8<f<23:
            a=(f-8)/15
            x,y,lift,pitch=curve(f,[(8,x,y,0,0),(12,.144,.139+s*.18,.115,33+s*13),(16,.131,.013+s*.235,.18,25+s*20),(20,.163,-.043+s*.128,.084,6+s*10),(23,x,y,0,0)])
            lift+=air
    if clip=='Death':
        x,y,lift,pitch=curve(f,[(0,x,y,0,0),(13,x,y,0,0),(20,.17,y+.008,0,-13),(25,.165,-.024+s*.055,.034,-42),(29,.182,-.056+s*.036,.061,-61),(35,.205,-.074+s*.017,0,-63+s*8),(38,.212,-.077+s*.016,.008,-67+s*10),(43,.218,-.078+s*.016,0,-69+s*9),(50,.218,-.078+s*.016,0,-69+s*9)])
    rot=rz(s*(2 if clip!='Death' else 2+step((f-22)/20)*13))@rx(pitch)
    z=-min((rot@p).z for p in feet[s])
    return V((s*x,y,z+lift)),rot
def solve(clip,f):
    root,air,data,arms=arrange(clip,f)
    x,y,z,yaw,twist,lean,roll,gaze,flap,swing=data
    p=lean*.23 if clip!='Death' else min(lean*.53,lean*step((f-11)/13))
    origin=V((0,root,0))
    pose('Root',Q(),origin)
    pel=rz(yaw)@rx(p)@ry(.35*roll)
    loc=V((x,y,z+air))
    targets=[foot_path(clip,f,s,air) for s,_ in sides]
    # Keep both targets reachable on planted frames.
    for (s,side),(goal,rot) in zip(sides,targets):
        hip=pel@(P['Thigh'+side]-P['Hips'])
        delta=loc+hip-goal
        reach=B['Thigh'+side].length+B['Shin'+side].length-.004
        if goal.z<.11 and delta.z>.26 and delta.length>reach:
            loc.z=goal.z-hip.z+sqrt(max(.02,reach**2-delta.x**2-delta.y**2))
    pose('Hips',pel,origin+loc)
    spine=rz((twist+yaw)*.5)@rx((lean+p)*.5)@ry(.64*roll)
    chest=rz(twist)@rx(lean)@ry(roll)
    pose('Spine',spine);pose('Chest',chest)
    fall=step((f-21)/13) if clip=='Death' else 0
    pose('Neck',rz(twist*.55)@rx(.58*lean+.42*gaze-25*fall)@ry(roll*.45))
    pose('Head',rz(.19*twist)@rx(gaze-16*fall)@ry(.18*roll+fall*26))
    compress=step((f-19)/7) if clip=='Death' else 0
    pin=heads['Chest']+chest@(P['Scarf.01']-P['Chest']-.036*compress*Y)
    pose('Scarf.01',chest@rx(flap*.66)@ry(-roll*.9),pin)
    pose('Scarf.02',chest@rx(flap*1.25)@ry(-roll*1.6))
    swing-=18*(1-compress)
    if clip=='Run':swing=-curve(f,[(0,42),(2,49),(7,22),(10,32),(12,30),(16.5,65),(21,42),(22,42)])[0]
    if clip=='Claw':swing=-curve(f,[(0,32),(7,38),(11,56),(13,67),(15,63),(20,13),(27,12),(37,33),(42,20),(46,32)])[0]
    if clip=='Leap':swing=-curve(f,[(0,32),(4,50),(6,51),(9,14),(16,76),(22,21),(27,27),(34,31),(42,49),(57,18),(66,28),(76,32)])[0]
    if clip=='Death':swing=-curve(f,[(0,32),(5,9),(12,33),(18,29),(21,33),(25,20),(30,14),(37,2),(50,1)])[0]
    pose('Keyring',pel@rx(swing)@ry(-10))
    pose('EarRing',worldQ['Head']@rx(-gaze*.45*(1-fall))@ry(-roll*.9))
    err=[]
    for (s,side),vals,(goal,rot) in zip(sides,arms,targets):
        if clip=='Death':
            vals=list(vals);vals[0]-=(15.4 if s<0 else 20.0)*fall
        arm_pose(s,side,vals,chest)
        pole=V((s*((.35*step(f/3)*step((7-f)/3) if clip=="Leap" else 0)+.22+.12*abs(lean)/40+(.27*step((cos(tau*(f-16+(0 if s<0 else 11))/22)-.18)/.77) if clip=="Run" else 0)+(.48*step((f-9)/7)*(1-fall) if clip=='Death' else 0)),-1+fall*.97,fall+step((f-12)/9)*.95 if clip=="Death" else 0))
        err.append(leg(side,goal+origin,rot,pole))
    return err
dur={'Run':22,'Claw':46,'Leap':76,'Death':50}
events={'Run':[(0,'R'),(11,'L')],'Claw':[(10,'Lock'),(16,'ClawIn'),(22,'ClawOut')],'Leap':[(4,'Lock'),(8,'Launch'),(13,'ClawIn'),(20,'ClawOut'),(23,'Land')],'Death':[(23,'Hips'),(26,'Back'),(47,'Still')]}
arm.animation_data_create()
acts={}
for name,end in dur.items():
    action=bpy.data.actions.new(name)
    action.use_fake_user=True
    arm.animation_data.action=action
    acts[name]=action
    prev={};worldQ={};heads={};errors=[]
    for f in range(end+1):
        errors.append(solve(name,f))
        for b in pb:
            b.keyframe_insert('rotation_quaternion',frame=f,group=b.name)
            if b.name in ['Root','Hips','Scarf.01']:b.keyframe_insert('location',frame=f,group=b.name)
    for fc in action.layers[0].strips[0].channelbag(action.slots[0]).fcurves:
        for pt in fc.keyframe_points:pt.interpolation='LINEAR'
    for k,m in events[name]:action.pose_markers.new(m).frame=k
    print(name,'peak foot correction',np.round(np.max(errors,axis=0),4),flush=True)
arm.animation_data.action=acts['Run']
scene.frame_start=0;scene.frame_end=22;scene.frame_set(0)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(dest/'Keykeeper_Motion.blend'))
bpy.ops.export_scene.fbx(filepath=str(dest/'Keykeeper_Motion.fbx'),object_types={'ARMATURE','MESH'},apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=True,bake_anim_use_all_actions=True,bake_anim_use_nla_strips=False,bake_anim_simplify_factor=0,path_mode='COPY',embed_textures=True)
bpy.ops.export_scene.gltf(filepath=str(dest/'Keykeeper_Motion.glb'),export_format='GLB',export_animations=True,export_animation_mode='ACTIONS',export_yup=True,export_force_sampling=True,export_frame_range=False,export_optimize_animation_size=False)
exec((dest/'inspect_motion.py').read_text())

