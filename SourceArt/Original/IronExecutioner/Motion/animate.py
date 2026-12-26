"""Original poses and FK/IK bake. Run with the project Blender 5.2 wrapper."""
from pathlib import Path
import bpy, math, sys, json, numpy as np
from math import sin,cos,pi,tau,sqrt,radians as rad
from mathutils import Vector as V, Matrix as M, Quaternion as Q
dest=Path(__file__).resolve().parent
cache=dest.parents[3]/'Logs/acceptance/executioner-motion-1222'/sys.argv[-1]
(cache/'sticks').mkdir(exist_ok=True,parents=True)
bpy.ops.wm.open_mainfile(filepath=str(dest.parent/'IronExecutioner.blend'),load_ui=False)
scene=bpy.context.scene
scene.render.fps=60
arm=bpy.data.objects['IronExecutionerRig']
ob=bpy.data.objects['IronExecutioner']
assert len(ob.data.vertices)==7452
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
# The two crests were generated under the same vertex group. Separate them by side.
left,right=(ob.vertex_groups['LowerLeg'+s] for s in ('_L','_R'))
wrong=[v.index for v in ob.data.vertices if v.co.x<0 and v.groups[0].group==left.index]
if wrong:
    assert len(wrong)==36
    left.remove(wrong)
    right.add(wrong,1,'REPLACE')
assert len([v for v in ob.data.vertices if v.groups[0].group==right.index])==218
# Give the rigid knee cup and its lateral pin their own hinge at the joint.
for side in ('_R','_L'):
    shin=ob.vertex_groups['LowerLeg'+side]
    cup=ob.vertex_groups.new(name='Poleyn'+side)
    ids=[v.index for v in ob.data.vertices if v.groups[0].group==shin.index]
    # The base mesh stores the 50 cup and 12 rivet vertices after the two bands.
    assert all(ob.data.vertices[i].co.x * (1 if side=='_L' else -1)>.1 for i in ids)
    shell=ids[120:182]
    assert len(ids)==218 and all(.43 < ob.data.vertices[i].co.z < .75 for i in shell)
    # Let the rolled rims overlap the next lamella during deep flexion.
    for i in shell[:50]:
        point=ob.data.vertices[i].co
        dz=point.z-.568
        point.z+=.021*step((dz-.038)/.051)-.016*step((-dz-.025)/.037)
    thigh=ob.vertex_groups['UpperLeg'+side]
    ids=[v.index for v in ob.data.vertices if v.groups[0].group==thigh.index]
    assert len(ids)==242
    for i in ids[-64:]:
        point=ob.data.vertices[i].co
        point.z-=.039*step((.793-point.z)/.078)
    shin.remove(shell)
    cup.add(shell,1.0,'REPLACE')
bpy.ops.object.mode_set(mode='EDIT')
ed=arm.data.edit_bones
for side in ('_R','_L'):
    cap=ed.new('Poleyn'+side)
    cap.head=ed['LowerLeg'+side].head
    cap.tail=cap.head+V((0,-.106,0))
    cap.parent=ed['UpperLeg'+side]
bpy.ops.object.mode_set(mode='OBJECT')
# Shift the wrist pivot to the outer articulated collar, retaining the original gauntlet.
bpy.ops.object.mode_set(mode='EDIT')
ed=arm.data.edit_bones
for s,side in [(-1,'_R'),(1,'_L')]:
    offset=V((s*.040,.0,-s*.012))
    wrist=ed['Hand'+side].head.copy()
    elbow=ed['LowerArm'+side].head.copy()
    # Set wrist and middle knuckle on the same axial section.
    axis=V((.303,.07,1)).normalized()
    offset+=axis*(ed['Middle1'+side].head-wrist-offset).dot(axis)
    for v in ob.data.vertices:
        if v.groups[0].group==ob.vertex_groups['LowerArm'+side].index:
            t=(v.co-elbow).dot(wrist-elbow)/(wrist-elbow).length_squared
            v.co+=offset*step((t-.53)/.41)
    ed['Hand'+side].head+=offset
    ed['LowerArm'+side].tail+=offset
bpy.ops.object.mode_set(mode='OBJECT')
# Correct the handedness of the finger curls, holding wrist and hilt still.
# The gesture is defined by the direction of the blade, NOT by the viewer.
group_names={g.index:g.name for g in ob.vertex_groups}
index_sets={}
for side in ('_R','_L'):
    index_sets[side]=[v.index for v in ob.data.vertices if
        group_names[v.groups[0].group].endswith(side) and
        group_names[v.groups[0].group].startswith(('Hand','Index','Middle','Ring','Little','Thumb'))]
bpy.ops.object.mode_set(mode='EDIT')
ed=arm.data.edit_bones
axis=(ed['Greatsword'].head-ed['Greatsword'].tail).normalized()
palm_basis={}
for side in ('_R','_L'):
    origin=ed['Greatsword'].head.copy()
    radial=(ed['Hand'+side].head-origin)
    radial=(radial-axis*radial.dot(axis)).normalized()
    normal=axis.cross(radial).normalized()
    palm_basis[side]=(origin,normal)
    for bone in ed:
        if bone.name.endswith(side) and bone.name.startswith(('Hand','Index','Middle','Ring','Little','Thumb')):
            for attr in ('head','tail'):
                pt=getattr(bone,attr).copy()
                setattr(bone,attr,pt-2*normal*(pt-origin).dot(normal))
bpy.ops.object.mode_set(mode='OBJECT')
for side,indices in index_sets.items():
    origin,normal=palm_basis[side]
    for i in indices:
        v=ob.data.vertices[i]
        v.co-=normal*(2*(v.co-origin).dot(normal))
    indices=set(indices)
    for poly in ob.data.polygons:
        if poly.vertices[0] in indices:
            assert all(i in indices for i in poly.vertices)
            poly.flip()
ob.data.update()
bpy.context.view_layer.update()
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
    pose('Poleyn'+side,worldQ[a].slerp(worldQ[b],.5))
    pose(c,foot)
    return (heads[c]-goal).length
sides=[(-1,'_R'),(1,'_L')]
feet={}
for s,side in sides:
    for a,b in [('UpperLeg','LowerLeg'),('LowerLeg','Foot'),('UpperArm','LowerArm')]:
        B[a+side]=P[b+side]-P[a+side]
    B['LowerArm'+side]=P['Hand'+side]-P['LowerArm'+side]
    gids={ob.vertex_groups[t+side].index for t in ('Foot',)}
    feet[s]=[v.co-P['Foot'+side] for v in ob.data.vertices if v.groups[0].group in gids]

# Beats in thirtieths. Pelvis, torso, then grip relative to the moving shoulder girdle.
dur={'Idle':60,'Run':32,'Spin':82,'Diagonal':70,'Overhead':101,'DashThrust':50,'Death':45}
events={'Idle':[],'Run':[(0,'Right'),(16,'Left')],'Spin':[(24,'CutIn'),(47,'CutOut')],
        'Diagonal':[(28,'CutIn'),(35,'CutOut')],'Overhead':[(25,'Lock'),(29,'CutIn'),(40,'Impact'),(51,'CutOut')],
        'DashThrust':[(12,'DashStart'),(15,'PierceIn'),(24,'PierceOut'),(32,'Recover')],
        'Death':[(20,'Hips'),(28,'Back')]}
# x, y, z, pelvis yaw, chest yaw, lean, bank, grip x, reach, height, pitch, azimuth, edge roll
guard=(0,0,.857,-6,-10,7,0,-.045,.512,-.24,29,-17,-32)
spun=(*guard[:3],354,350,*guard[5:])
keys={
'Spin':[(0,*guard),
(11,-.045,.035,.802,-20,-42,10,-6,-.035,.488,-.31,16,-35,-59),
(21,-.055,.024,.771,-23,-72,14,-9,-.04,.498,-.24,8,-53,-89),
(25,-.029,-.014,.80,6,-45,10,-4,-.01,.54,-.205,3,-48,-90),
(32,.024,-.032,.841,112,101,6,2,.021,.598,-.162,1,-17,-90),
(40,-.023,.024,.83,235,238,7,4,.02,.597,-.19,-1,-6,-90),
(47,.027,-.03,.797,333,343,11,6,.009,.578,-.251,-4,9,-90),
(53,.054,-.057,.763,377,406,14,9,.022,.491,-.299,-7,44,-87),
(59,.058,-.042,.785,383,419,13,7,.045,.477,-.29,-6,51,-74),
(71,.017,.007,.842,361,371,9,3,.001,.506,-.256,12,17,-49),
(82,*spun)],
'Diagonal':[(0,*guard),
(10,-.038,.052,.832,-17,-32,4,-5,-.06,.479,-.13,39,-24,-39),
(20,-.075,.083,.845,-26,-55,-3,-9,-.109,.456,.15,58,-43,-52),
(25,-.068,.064,.816,-20,-51,-6,-12,-.121,.444,.222,62,-53,-49),
(28,-.04,.016,.793,-7,-37,0,-9,-.083,.511,.172,52,-45,-46),
(31,.006,-.075,.794,7,-4,9,-2,-.038,.565,-.009,17,-21,-44),
(34,.042,-.153,.772,17,28,21,6,.016,.534,-.293,-22,14,-47),
(37,.063,-.174,.738,24,49,26,10,.072,.497,-.373,-29,46,-46),
(42,.081,-.166,.746,27,53,24,9,.085,.485,-.36,-28,57,-50),
(52,.058,-.119,.815,16,30,16,5,.057,.494,-.284,-12,28,-52),
(62,.009,-.028,.846,-1,-1,9,2,-.029,.512,-.258,15,-9,-41),
(70,*guard)],
'Overhead':[(0,*guard),
(9,-.019,.06,.795,-11,-19,16,3,-.069,.518,-.349,9,-21,-24),
(18,-.042,.084,.832,-14,-13,-3,-2,-.064,.482,.069,59,-10,-14),
(25,-.036,.073,.867,-8,-4,-14,-3,-.032,.387,.362,105,0,-4),
(30,-.024,.062,.859,-4,-1,-16,-2,-.012,.351,.405,118,0,0),
(34,-.009,-.032,.826,0,0,1,0,0,.501,.284,86,0,0),
(38,.019,-.148,.739,4,0,28,0,0,.586,-.159,4,0,0),
(40,.032,-.197,.688,6,0,38,0,0,.505,-.365,-28,0,0),
(43,.033,-.213,.68,6,0,40,0,0,.497,-.348,-24,0,0),
(48,.03,-.211,.687,5,0,38,0,0,.503,-.354,-28,0,0),
(56,.026,-.197,.706,4,-2,36,-1,-.008,.51,-.369,-28,-1,0),
(69,-.023,-.113,.758,-5,-12,27,-4,-.044,.541,-.315,-19,-10,-16),
(84,-.03,.016,.833,-12,-20,11,-4,-.057,.514,-.205,11,-26,-33),
(101,*guard)],
'DashThrust':[(0,*guard),
(5,-.036,.051,.814,-11,-12,9,-3,-.086,.468,-.206,14,6,-32),
(10,-.086,.137,.742,-17,-6,15,-5,-.123,.429,-.204,3,13,-32),
(12,-.092,.147,.708,-18,-3,19,-6,-.132,.427,-.189,2,15,-32),
(15,-.063,.058,.715,-11,0,24,-3,-.092,.508,-.152,1,9,-32),
(18,.008,-.02,.786,0,1,26,0,-.029,.602,-.152,-1,2,-32),
(21,.041,-.133,.73,10,1,30,3,-.01,.621,-.139,1,-5,-32),
(24,.048,-.211,.686,14,0,34,4,-.01,.626,-.129,4,0,-32),
(27,.044,-.193,.697,13,-1,31,3,-.019,.6,-.142,3,0,-32),
(32,.045,-.112,.747,6,-5,20,1,-.068,.474,-.2,0,5,-32),
(38,-.027,.007,.806,-5,-16,12,-2,-.088,.453,-.245,9,13,-32),
(45,-.008,.01,.867,-7,-12,6,0,-.048,.507,-.227,31,-12,-32),
(50,*guard)],
'Death':[(0,*guard),
(6,-.03,.101,.833,-14,-22,-9,-8,-.091,.506,-.167,38,-19,-43),
(12,.001,.146,.76,-10,-16,-14,-6,-.057,.484,-.249,51,-23,-54),
(17,.022,.269,.53,-4,-9,-24,0,-.026,.472,-.277,64,-15,-69),
(21,.03,.365,.202,-2,-4,-43,3,-.02,.475,-.21,73,-7,-78),
(26,.03,.423,.204,0,0,-81,1,-.02,.484,-.119,58,-6,-84),
(29,.03,.438,.191,0,0,-91,0,-.016,.459,-.047,34,-6,-90),
(33,.03,.44,.199,0,0,-85,0,-.017,.412,-.048,29,-8,-90),
(39,.03,.442,.194,0,0,-90,0,-.017,.394,-.05,26,-9,-90),
(45,.03,.442,.194,0,0,-90,0,-.017,.394,-.05,26,-9,-90)]}
def data(name,f):
    if name=='Idle':
        a=.5-.5*cos(tau*f/60)
        return tuple(v+a*b for v,b in zip(guard,(.023,.009,-.022,-3,-5,2,-2,.013,-.012,-.025,-5,6,3)))
    if name=='Run':
        t=tau*f/32;u=t-.88
        return (-.045*cos(u),.022,.795-.049*cos(2*u),-10*cos(t),-6+11*cos(t),16+3*cos(2*u),-3*cos(u),-.059+.032*cos(t),.518,-.218-.038*sin(2*u),34+4*cos(2*u),-16+5*cos(t),-38)
    return curve(f,keys[name])
def footgoal(n,f,s):
    x=.278;y=.025-s*.104;heading=0;lift=0;pitch=0
    if n=='Spin':
        # freeze the planted foot during alternate steps
        heading=lift=0
        for start in [22,28,34,40]:
            u=sat((f-start-(3 if s>0 else 0)-.25)/4.0)
            heading+=90*step(u)
            lift+=.086*sin(pi*u)**3
        y=.025-s*.104
    if n=='Run':
        k=(f-(0 if s<0 else 16))%32
        x=.174
        if k<=11:
            y=-.35+k*.079
            pitch=curve(k,[(0,0),(6,0),(9,9),(11,27)])[0]
            prevrot=Q()
            off=V()
            for a in range(1,round(k*2)+1):
                q=rx(curve(a/2,[(0,0),(6,0),(9,9),(11,27)])[0])
                pivot=min(feet[s],key=lambda v:(q@v).z)
                off+=prevrot@pivot-q@pivot
                prevrot=q
            y+=off.y
        else:
            y,lift,pitch=curve(k,[(10,.385,0,17),(11,.428,0,27),(14,.553,.126,62),(17,.534,.233,72),(21,.34,.264,59),(26,-.227,.151,9),(29,-.438,.092,-14),(32,-.35,0,0),(33,-.271,0,0)])
    if n=='DashThrust':
        # World-space footfalls. Hold each support while the root accelerates.
        if s>0:
            y,lift,pitch=curve(f,[(0,y,0,0),(10,y,0,0),(14,-.38,.139,3),
                (17,-1.165,.165,-10),(21,-1.978,0,0),(32,-1.978,0,0),
                (36,-1.938,.071,7),(41,-1.8+y,0,0),(50,-1.8+y,0,0)])
        else:
            y,lift,pitch=curve(f,[(0,y,0,0),(14,y,0,0),(16,.047,.067,39),
                (19,-.884,.201,46),(22,-1.492,.094,22),(25,-1.643,0,0),
                (41,-1.643,0,0),(44,-1.657,.019,2),(47,-1.8+y,0,0),(50,-1.8+y,0,0)])
    if n in ('Overhead','Diagonal') and s>0:
        t=[0,21,28,35,64,78,91,101] if n=='Overhead' else [0,16,22,29,47,54,62,70]
        y,lift=curve(f,list(zip(t,[y,y,-.248,-.399,-.399,-.26,y,y],[0,0,.135,0,0,.086,0,0])))
    if n=='Death':
        x,y,lift,pitch=curve(f,[(0,x,y,0,0),(16,x,y,0,0),(21,.33,-.065-s*.07,0,-37),(27,.365,-.31-s*.029,.129,-71),(35,.367,-.318-s*.013,0,-79),(45,.367,-.318-s*.013,0,-79)])
    rot=rz(heading)@rx(pitch)
    return rz(heading)@V((s*x,y,lift-min((rot@v).z for v in feet[s]))),rot


# Form a common two-hand frame from the actual weapon in the mesh.
shaft=-B['Greatsword'].normalized()
breadth=Y.cross(shaft).normalized()
neutral=M((breadth,shaft.cross(breadth),shaft)).transposed().to_quaternion()
toGrip=rx(-90)@neutral.inverted()
mid=P['Greatsword']+.0895*shaft
def points(group):
    ix=ob.vertex_groups[group].index
    return [v.co for v in ob.data.vertices if v.groups[0].group==ix]
blade=[v-mid for v in points('Greatsword')]
def ikarm(s,side,wr,hq,body):
    a,b,c=[n+side for n in ('UpperArm','LowerArm','Hand')]
    top=heads['Shoulder'+side]+worldQ['Shoulder'+side]@(P[a]-P['Shoulder'+side])
    v=wr-top;u=v.normalized()
    L,T=B[a].length,B[b].length
    d=min(v.length,L+T-.00055)
    pole=body@V((s*1.35,.17,-.74))
    front=(pole-u*pole.dot(u)).normalized()
    along=(d*d+L*L-T*T)/(2*d)
    bend=along*u+front*sqrt(max(0,L*L-along*along))
    # Transport the rest normals with each segment. Keep the elbow pointing outwards.
    for name,want in [(a,bend),(b,v-bend)]:
        q=(body@B[name]).rotation_difference(want)@body
        pose(name,q)
    err=(heads[b]+worldQ[b]@B[b]-wr).length
    pose(c,hq,wr)
    return err
def solve(name,f):
    x,y,z,yaw,twist,lean,roll,dx,reach,h,pitch,az,tilt=data(name,f)
    if name in ('Spin','Diagonal'):
        # Keep the counterweight clear of the plackart while unloading the cut.
        reach+=.076*step((.591-reach)/.12)*step((25-pitch)/21)
        dx-=.072*step((az-5)/25)
        h+=.08*step((az-5)/25)
        az=min(az,23)
        twist+=.28*(az+17)
    if name=='Overhead':
        pitch-=curve(f,[(0,0),(39,0),(40,1.24),(43,0),(48,1.55),(56,1.88),(66,0),(101,0)])[0]
    if name=='DashThrust':
        reach=max(reach,.51+.066*step((25-pitch)/18))
        dx*=1-.56*step(f/7)*step((50-f)/10)
        az-=7*step((f-13)/5)*step((32-f)/9)
    az*=.24
    dead=name=='Death'
    fallen=step((f-12)/16) if dead else 0
    travel=1.8*step((f-12)/12) if name=='DashThrust' else 0
    pose('Root',Q(),V((0,-travel,0)))
    pel=rz(yaw)@rx(lean*(.22+.78*fallen))@ry(.22*roll)
    loc=V((x,y-travel,z))
    goals=[footgoal(name,f,s) for s,side in sides]
    for (s,side),(goal,rot) in zip(sides,goals):
        hip=pel@(P['UpperLeg'+side]-P['Hips'])
        d=loc+hip-goal
        reachleg=B['UpperLeg'+side].length+B['LowerLeg'+side].length-.005
        if d.z>.25 and d.length>reachleg:loc.z=goal.z-hip.z+sqrt(max(.02,reachleg**2-d.x**2-d.y**2))
    if dead:
        loc.z+=.039*step((f-13)/8)+.047*step((f-24)/4)-.013*step((f-30)/7)
    pose('Hips',pel,loc)
    spine=rz((twist+yaw)*.5)@rx(lean*(.53+.47*fallen))@ry(.6*roll)
    chest=rz(twist)@rx(lean)@ry(roll)
    pose('Spine',spine);pose('Chest',chest)
    look=.24*twist
    if name=='Idle':look+=11*sin(tau*f/60)**3
    if name=='Spin':look=twist+curve(f,[(0,7.6),(21,42),(36,24),(47,11),(57,-40),(82,7.6)])[0]
    gaze=lean*(.46+.54*fallen)
    if name=='Overhead':gaze+=10*step((f-32)/10)*(1-step((f-57)/15))
    pose('Neck',rz(.58*twist+.42*look)@rx(.58*lean+.42*gaze)@ry(roll*.36))
    head=rz(look)@rx(gaze)@ry(.12*roll+fallen*14)
    pose('Head',head);pose('Jaw',head@rx(fallen*11))
    flap=7 if name!='Run' else 32+10*sin(tau*f/16)
    if name=='DashThrust':flap+=28*step((f-8)/9)*step((37-f)/12)
    pose('Skirt',rz(yaw)@rx(-flap-lean*.2-102*fallen))
    pose('Train',rz(yaw)@rx(flap-lean*.26-125*step((f-9)/11) if dead else flap-lean*.26))
    shoulder=heads['Chest']+chest@(V((0,.006,1.55))-P['Chest'])
    yawQ=rz(twist)@rx(-90*fallen)
    center=shoulder+yawQ@V((dx,-reach,h))
    if dead:
        pitch,az,dx,reach,h=curve(f,[(0,29,-4.76,-.045,.512,-.24),(8,15,-8,-.063,.623,-.155),(15,-16,-7,-.047,.62,-.227),(23,-29,-3,-.033,.538,-.248),(30,-25,0,-.02,.531,-.278),(45,-23,0,-.015,.53,-.312)])
        center=shoulder+yawQ@V((dx,-reach,h))
    # Lead the turn with the shoulders so the rear hand clears the right vambrace.
    if name=='Spin':
        az-=14.5*step((f-24)/15)*step((70-f)/14)
    aim=yawQ@rz(az)@rx(-pitch)
    # A single grip orientation drives blade, both hands and arm IK.
    offset=40
    if name=='Diagonal':
        edge_roll=curve(f,[(0,offset),(12,offset),(25,32),(28,34),(31,36),
                           (32,38),(33,33),(34,20),(35,12),(37,10),(43,16),(62,offset),(70,offset)])[0]
    elif name=='Spin':
        edge_roll=offset*(90+tilt)/58
    elif name=='Overhead':
        edge_roll=offset+(90-offset)*(32+tilt)/32
    else:
        edge_roll=offset
    sword=aim@ry(edge_roll)@toGrip
    hq=aim@ry(edge_roll-offset)@toGrip
    lower=min((sword@v).z for v in blade)
    center.z=max(center.z,-lower+.001)
    err=[]
    global launch,free
    if dead and f==9:
        launch=center.copy(),sword.copy()
        free={}
    if dead and f>9:
        # Free fall followed by a roll onto the broad face and a short rebound.
        t=(f-9)/30
        slide=min(t,14/30)
        stop=sat((f-23)/5)
        slide+=5/30*(stop-.5*stop*stop)
        center=launch[0]+V((-.84*slide,-1.58*slide,.18*t-4.905*t*t))
        target=rz(-46)@ry(-90)@toGrip
        sword=launch[1].slerp(target,step((f-9)/17))
        bank,drop=curve(f,[(9,0,0),(15,0,0),(23,34,0),(26,60,1.3),(29,90,1.699),(31,86,1.63),(34,90,1.699),(45,90,1.699)])
        sword=rz(-46)@rx(drop)@ry(bank)@rz(46)@sword
        bottom=-min((sword@v).z for v in blade)
        center.z=max(center.z,bottom+.00017)+.031*sin(pi*sat((f-24)/5))
    for (s,side),(goal,rot) in zip(sides,goals):
        wr=center+hq@(P['Hand'+side]-mid)
        t=chest.inverted()@(wr-shoulder)
        move=-s*(13+min(15,max(0,(-t.y-.38)*63)))
        if dead and f>9:
            ease=step((f-9)/21)
            for tag in ('Shoulder','UpperArm','LowerArm','Hand'):
                k=tag+side
                fall=V((s*(1.22 if tag=='UpperArm' else 1.46),-.78,.038 if tag=='UpperArm' else -.15)).normalized()
                q=Q() if tag=='Shoulder' else B[k].rotation_difference(fall)
                if tag=='Hand':q=free[k].slerp(Q(),.75)
                q0=free[k].slerp(q,ease)
                if tag in ("UpperArm","LowerArm"):q0=rz(s*27*sin(pi*step((f-9)/20))**.45)@q0
                pose(k,q0,None if tag!='Hand' else heads['LowerArm'+side]+worldQ['LowerArm'+side]@B['LowerArm'+side])
            err.append(0)
        else:
            pose('Shoulder'+side,chest@rz(move)@ry(-s*max(0,t.z)*36))
            err.append(ikarm(s,side,wr,hq,chest))
            if dead and f==9:
                for tag in ('Shoulder','UpperArm','LowerArm','Hand'):free[tag+side]=worldQ[tag+side].copy()
        pole=rz(yaw)@V((s*(.22+.39*step((.84-loc.z)/.2)),-1+fallen*.97,fallen))
        err.append(leg(side,goal,rot,pole))
    pose('Greatsword',sword,center+sword@(P['Greatsword']-mid))
    return err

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
            if b.name in ['Root','Hips','Hand_R','Hand_L','Greatsword']:b.keyframe_insert('location',frame=f,group=b.name)
    for fc in action.layers[0].strips[0].channelbag(action.slots[0]).fcurves:
        for pt in fc.keyframe_points:pt.interpolation='LINEAR'
    for k,m in events[name]:action.pose_markers.new(m).frame=2*k
    print(name,'max IK error arms and legs',np.round(np.max(errors,axis=0),4),flush=True)
arm.animation_data.action=acts['Idle']
scene.frame_start=0;scene.frame_end=120;scene.frame_set(0)
# The shared BoneBreak builder loads these actions before finalising Death.
# Running this file alone only samples the earlier, intact fall for comparison.
if __name__=='__main__':
    exec((dest/'inspect_motion.py').read_text())
