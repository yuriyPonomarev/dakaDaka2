"""Author six takes on the fitted knight. Coordinates are in metres in armature space."""
import math
import sys
from pathlib import Path
from math import cos, sin, pi, radians, degrees, sqrt
import bpy
import numpy as np
from mathutils import Vector as V, Matrix, Quaternion as Q

ROOT=Path.cwd()
OUT=ROOT/'SourceArt/Original/OathbrokenKnight'
LOG=ROOT/'Logs/ai-pipeline/oathbroken-knight'
sys.path.insert(0,str(ROOT/'Tools/Art/BellKeeper'))
from motion import Pose

bpy.ops.wm.open_mainfile(filepath=str(OUT/'OathbrokenKnight.blend'),use_scripts=False)
scene=bpy.context.scene
rig=next(o for o in scene.objects if o.type=='ARMATURE')
bones=rig.pose.bones
scene.render.fps=24
scene.render.fps_base=1
scene.frame_start=1
bpy.context.preferences.filepaths.save_version=0
home={b.name:b.matrix.copy() for b in bones}
finger_pose={b.name:b.matrix_basis.to_quaternion() for b in bones if any(k in b.name for k in ('Index','Ring','Middle','Little','Thumb'))}
X,Y,Z=V((1,0,0)),V((0,1,0)),V((0,0,1))
ident=Q()
def rot(axis,deg):return Q(axis,radians(deg))
def frame(a,b):
    x=a.normalized(); z=x.cross(b).normalized()
    return Matrix((x,z.cross(x),z)).transposed().to_quaternion()
def clamp(x,a,b):return max(a,min(b,x))
def smooth(x):
    x=clamp(x,0,1)
    return x*x*(3-2*x)
def curve(keys,t):
    # Monotone cubic interpolation. At a change of direction velocity falls to zero.
    for i,((a,v),(b,w)) in enumerate(zip(keys,keys[1:])):
        if t<=b:
            h=b-a;u=clamp((t-a)/h,0,1)
            v=np.array(v);w=np.array(w);d=(w-v)/h
            def slope(j):
                if j==0 or j==len(keys)-1:return 0
                x0,y0=keys[j-1];x1,y1=keys[j];x2,y2=keys[j+1]
                l=(np.array(y1)-y0)/(x1-x0);r=(np.array(y2)-y1)/(x2-x1)
                return np.where(l*r>0,2*l*r/np.where(abs(l+r)>1e-8,l+r,1),0)
            return tuple((2*u**3-3*u*u+1)*v+(u**3-2*u*u+u)*h*slope(i)+(-2*u**3+3*u*u)*w+(u**3-u*u)*h*slope(i+1))
    return keys[-1][1]
def pts(obj):
    ev=obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    m=rig.matrix_world.inverted()@ev.matrix_world
    return [m@v.co for v in ev.data.vertices]
blade=sorted(pts(next(o for o in scene.objects if 'ridged double-edged blade' in o.name)),key=lambda p:p.z)
tip=sum(blade[:8],V())/8
axis=(tip-sum(blade[-8:],V())/8).normalized()
source_to_down=axis.rotation_difference(-Z)
wrist={s:home['Hand_'+s].translation for s in 'RL'}
hand_axis={s:(home['Middle1_'+s].translation-wrist[s]).normalized() for s in 'RL'}
# Seat the dominant hand below the guard and the support hand by the pommel.
# Move the steel, guard, wrapping and pommel together in right-hand bind space.
slide=-axis*.115
right_deform=home['Hand_R']@bones['Hand_R'].bone.matrix_local.inverted()
for ob in scene.objects:
    if not ob.name.startswith('Greatsword |') or ob.type!='MESH':continue
    bind_to_pose=right_deform@(rig.matrix_world.inverted()@ob.matrix_world)
    ob.data.transform(Matrix.Translation(bind_to_pose.to_3x3().inverted()@slide))
tip+=slide
# Roll the left fist end-for-end about its radial line so the thumb faces the guard.
grip_center=sum(blade[-8:],V())/8-axis*.120
rad=wrist['L']-grip_center;rad=(rad-axis*rad.dot(axis)).normalized()
flip=rot(rad,180)
wrist['L']=grip_center+flip@(wrist['L']-grip_center)-axis*.230
hand_axis['L']=flip@hand_axis['L']
left_matrix=(flip@home['Hand_L'].to_quaternion()).to_matrix().to_4x4()
left_matrix.translation=wrist['L']
home['Hand_L']=left_matrix
def palm_radial(side):
    knuckles=sum((home[d+'1_'+side].translation for d in ('Index','Middle','Ring','Little')),V())/4
    if side=='L':knuckles=grip_center+flip@(knuckles-grip_center)-axis*.230
    radial=knuckles-tip
    return (radial-axis*radial.dot(axis)).normalized()
right_side=-palm_radial('R');left_side=palm_radial('L')
opposition=degrees(math.atan2(axis.dot(left_side.cross(right_side)),left_side.dot(right_side)))
source_delta=tip-wrist['R']
floor=-rig.matrix_world.translation.z
# A rigid child of the dominant hand lets each take use its own grip socket.
# Its identity channels reproduce the fitted model in the four non-attack takes.
bpy.context.view_layer.objects.active=rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
control=rig.data.edit_bones.new('SwordSocket')
control.head=(0,0,0);control.tail=(0,.12,0)
control.parent=rig.data.edit_bones['Hand_R']
bpy.ops.object.mode_set(mode='OBJECT')
for ob in scene.objects:
    if ob.name.startswith('Greatsword |') and ob.type=='MESH':
        ob.vertex_groups['Hand_R'].name='SwordSocket'
sys.path.insert(0,str(ROOT/'Tools/Art/OathbrokenKnight'))
from weapon_pose import SwordGrip
steel=next(o for o in scene.objects if 'ridged double-edged blade' in o.name)
ring=pts(steel)[:8]
attack_grip=SwordGrip(rig,ring,sum(ring,V())/8,tip)
def rest(n):return bones[n].bone.head_local
def stance(p,n,pos,q):
    p.turn(n,q)
    if n=='Hips':
        bones[n].location=bones[n].bone.matrix_local.to_3x3().inverted()@(pos-rest(n))
        p.cached.clear()
def limb(p,side,leg,end,pole,palm=None):
    a,b,c=[k+'_'+side for k in (('UpperLeg','LowerLeg','Foot') if leg else ('UpperArm','LowerArm','Hand'))]
    u=rest(b)-rest(a);v=rest(c)-rest(b)
    start=p.base(a).translation;line=end-start;direction=line.normalized()
    l1,l2=u.length,v.length
    # Fixed hinge in the rest lower-bone frame. The two lengths remain rigid.
    hinge=X if leg else u.cross(v).normalized()
    hinge=(hinge-v.normalized()*hinge.dot(v.normalized())).normalized()
    lo,hi=(7,128) if leg else (1.0-degrees(u.angle(v)),133)
    if math.copysign(1,u.cross(v).dot(hinge))<0 and not leg:hinge=-hinge
    if solo_mode and not leg and side=='R' and line.length>(l1+l2)*.9998:
        # Near full extension the cross product of the two arm segments
        # vanishes. Carry the elbow plane forward using the authored pole.
        reach=min(line.length,l1+l2)
        flex=0. if l1+l2-reach<2e-7 else degrees(math.acos(clamp((reach**2-l1**2-l2**2)/(2*l1*l2),-1,1)))
        fold=rot(hinge,flex-degrees(u.angle(v)))
        local=u+fold@v
        normal=pole-start
        normal=(normal-direction*normal.dot(direction)).normalized()
        normal=rot(direction,selected_swivel.get(side,0))@normal
        orient=frame(direction,-normal)@frame(local,hinge.cross(local)).inverted()
        p.turn(a,orient);p.turn(b,orient@fold)
        return flex,(orient@fold@v).normalized()
    low=lo;high=hi
    for _ in range(14):
        angle=(low+high)*.5
        if (u+rot(hinge,angle)@v).length>line.length:low=angle
        else:high=angle
    angle=(low+high)*.5;fold=rot(hinge,angle);v2=fold@v
    length=(u+v2).length
    along=(l1*l1-l2*l2+length*length)/(2*length)
    normal=pole-start;normal=(normal-direction*normal.dot(direction)).normalized()
    lateral=sqrt(max(0,l1*l1-along*along))
    # Find a comfortable elbow swivel within the socket, favouring a neutral wrist.
    if not leg and side in selected_swivel:
        normal=rot(direction,selected_swivel[side])@normal
    up=direction*along+normal*lateral;down=direction*length-up
    orient=frame(up,down)@frame(u,v2).inverted()
    p.turn(a,orient);p.turn(b,orient@fold)
    return degrees(up.angle(down)),down.normalized()

# Pelvis sway / forward / drop, pelvis yaw, ribcage yaw, trunk flexion, head delay.
basebody=(0,0,.085,0,0,7,0)
bodykeys={
'Sweep':[(0,basebody),(.31,(-.105,-.065,.16,-25,-50,12,11)),(.48,(-.11,-.05,.18,-28,-56,14,15)),(.60,(.045,.095,.19,17,14,19,-18)),(.72,(.11,.115,.15,31,57,20,-17)),(.83,(.085,.082,.15,25,44,17,-3)),(1,basebody)],
'Slam':[(0,basebody),(.31,(-.045,-.06,.09,-8,-16,-7,9)),(.49,(-.07,-.085,.08,-10,-21,-12,12)),(.62,(-.015,.095,.22,4,3,38,-13)),(.68,(.016,.14,.28,9,14,46,-9)),(.76,(.023,.13,.26,8,12,40,8)),(.84,(.018,.095,.22,5,7,32,4)),(1,basebody)],
'Hit':[(0,basebody),(.16,(.065,-.078,.115,10,21,-12,-15)),(.32,(.085,-.107,.16,13,31,-18,-9)),(.53,(.015,-.02,.20,-3,-7,13,17)),(.77,(-.018,.018,.13,-5,-9,9,4)),(1,basebody)],
'Death':[(0,basebody),(.15,(.06,-.06,.15,8,17,-10,-10)),(.37,(.10,-.07,.34,14,23,10,-11)),(.58,(.12,-.10,.49,17,32,20,-2)),(.80,(.12,-.10,.50,14,23,8,4)),(1,(.12,-.10,.49,15,25,9,3))]}
# Dominant wrist from pelvis, weapon azimuth and elevation in the character frame.
guard=(-.105,-.31,.205,-24,30)
weapons={
'Sweep':[(0,guard),(.32,(-.29,-.22,.23,-102,17)),(.49,(-.30,-.22,.24,-114,12)),(.57,(-.20,-.36,.285,-61,3)),(.64,(.025,-.39,.265,4,1)),(.72,(.19,-.23,.255,81,3)),(.81,(.19,-.18,.22,97,9)),(1,guard)],
'Slam':[(0,guard),(.30,(-.18,-.26,.65,-8,90)),(.48,(-.16,-.22,.75,-7,131)),(.54,(-.15,-.24,.73,-8,119)),(.61,(-.15,-.34,.38,-9,57)),(.68,(-.09,-.43,.22,-7,-58)),(.77,(-.085,-.42,.21,-7,-59)),(.84,(-.09,-.32,.08,-8,-31)),(1,guard)],
'Hit':[(0,guard),(.18,(-.17,-.24,.21,-44,48)),(.37,(-.24,-.15,.18,-62,41)),(.62,(-.11,-.35,.12,-27,13)),(1,guard)],
'Death':[(0,guard),(.22,(-.20,-.25,.19,-53,30)),(.48,(-.34,-.24,.11,-83,5)),(.74,(-.39,.10,.01,-100,-14)),(1,(-.40,.19,-.06,-117,-10))]}
def step(t,support,travel,rise):
    t%=1
    if t<support:return travel*(.5-t/support),0
    u=(t-support)/(1-support)
    return travel*(-.5+smooth(u)),rise*sin(pi*u)**2

# Convex envelopes of the actual fitted meshes used to ground the falling pose.
import bmesh
cloud={}
for o in scene.objects:
    if o.type!='MESH' or o.name=='Studio floor':continue
    if not o.vertex_groups:continue
    # All armor and blade vertices are rigid, anatomy is predominantly rigid.
    m=rig.matrix_world.inverted()@o.matrix_world
    for vert in o.data.vertices:
        if not vert.groups:continue
        g=o.vertex_groups[max(vert.groups,key=lambda g:g.weight).group].name
        if g in bones:cloud.setdefault(g,[]).append(tuple(m@vert.co))
for n,data in cloud.items():
    bm=bmesh.new()
    for pos in data:bm.verts.new(pos)
    hull=bmesh.ops.convex_hull(bm,input=list(bm.verts),use_existing_faces=False)
    rim={v for f in hull['geom'] if isinstance(f,bmesh.types.BMFace) for v in f.verts}
    cloud[n]=np.array([tuple(v.co) for v in rim] or data)
    bm.free()
# Support planes of the fitted torso, expressed in chest bind coordinates.
# Sample the arm segments against the envelope while choosing the elbow plane.
shell=bmesh.new()
chest_bind=bones['Chest'].bone.matrix_local
for obj in scene.objects:
    if obj.type=='MESH' and obj.name.startswith(('Breastplate |','Cuirass |','Culet | dark','Gorget | turned')):
        for point in pts(obj):shell.verts.new(chest_bind@home['Chest'].inverted()@point)
hull=bmesh.ops.convex_hull(shell,input=list(shell.verts),use_existing_faces=False)
shell.normal_update()
planes=[(*f.normal,-f.normal.dot(f.verts[0].co)) for f in hull['geom'] if isinstance(f,bmesh.types.BMFace)]
shell.free()
planes=np.unique(np.round(planes,5),axis=0)
def arm_clearance(p,side,elbow,wrist):
    shoulder=p.base('UpperArm_'+side).translation
    pts=[shoulder.lerp(elbow,t) for t in (.0,.13,.3,.5,.75,1.)]+[elbow.lerp(wrist,t) for t in (.25,.5,.75,1.)]
    coords=np.asarray([tuple(p.chest_inv@v) for v in pts])
    outside=np.max(coords@planes[:,:3].T+planes[:,3],axis=1)
    radii=np.array((.039,.043,.037,.034,.038,.045,.051,.051,.048,.042))
    return float(np.max(np.maximum(0,radii-outside)))
elbow_history={}
def clear_elbow(p,side,target,pole):
    previous=selected_swivel.get(side,0)
    best=float('inf')
    for swivel in range(-180,180,6):
        selected_swivel[side]=swivel
        limb(p,side,False,target,pole)
        depth=arm_clearance(p,side,p.world('LowerArm_'+side).translation,target)
        deviation=(swivel-previous+180)%360-180
        current=(p.chest_inv@p.world('LowerArm_'+side).translation-p.chest_inv@p.base('UpperArm_'+side).translation).normalized()
        change=degrees(current.angle(elbow_history.get(side,current)))
        cost=(depth*19000)**2+(.20*deviation**2+4*change**2+80*max(0,change-18)**2 if p.falling else deviation**2)
        if cost<best:best=cost;choice=swivel
    selected_swivel[side]=choice
    limb(p,side,False,target,pole)
    elbow_history[side]=(p.chest_inv@p.world('LowerArm_'+side).translation-p.chest_inv@p.base('UpperArm_'+side).translation).normalized()
def ground(p,n):
    m=p.world(n)@bones[n].bone.matrix_local.inverted()
    return float(np.min(cloud[n]@np.array(m[2][:3])+m[2][3]))
def reach_clip(p,n,target):
    a=p.base('UpperArm_'+n).translation
    u=rest('LowerArm_'+n)-rest('UpperArm_'+n);v=rest('Hand_'+n)-rest('LowerArm_'+n)
    limit=(u.length+v.length)*.979
    d=target-a
    return target if d.length<=limit else a+d.normalized()*limit

durations={'Sweep':76,'Slam':88,'Hit':30,'Death':62,'Dead':24,'Walk':60}
names={'Sweep':'Heavy Horizontal','Slam':'Overhead Ground Strike','Hit':'Hit Reaction','Death':'Death','Dead':'Dead State','Walk':'Shambling Sword Drag'}
solo_mode='onehand' in sys.argv
combo_mode='combos' in sys.argv or solo_mode
if combo_mode:
    from combo_layout import Phase, LENGTH, NAMES
    if solo_mode:
        from one_hand import Sample as SoloSample, LENGTH, NAMES, TURN_KNEES, turn_foot
        import json
        leg_track=json.loads((ROOT/'Tools/Art/OathbrokenKnight/reference_legs.json').read_text())
    durations=dict(LENGTH);names=dict(NAMES)
asset_stem='OathbrokenKnight-Combos' if combo_mode else 'OathbrokenKnight-Motion'
if solo_mode:asset_stem='OathbrokenKnight-OneHand'
stats={}
def one_hand_pose(kind,t):
    key=SoloSample(kind,t,curve)
    travel,sway,drop,hip_yaw,chest_yaw,lean,bank,head_yaw,nod=key.body
    p=Pose(rig)
    p.falling=False
    hips=rest('Hips')+V((sway,-travel,-drop))
    pelvis=rot(Z,hip_yaw)@rot(Y,bank*.30)
    chest=rot(Z,chest_yaw)@rot(Y,bank)@rot(X,lean)
    # Distribute the turn between the pelvis and torso. Keep the right hip
    # on its reference side while the chest continues the approved rotation.
    hip_pose=pelvis
    if kind=='VH' and 129<key.movie_frame<170 and hip_yaw>52:
        hip_pose=rot(Z,52)@rot(Y,bank*.30)
    stance(p,'Hips',hips,hip_pose)
    chest=rot(X,max(0,chest_yaw-42)*.26*(1-key.turn_weight))@chest
    p.turn('Spine',pelvis.slerp(chest,.47));p.turn('Chest',chest)
    p.chest_inv=chest_bind@p.world('Chest').inverted()
    head=rot(Z,head_yaw)@rot(Y,bank*.32)@rot(X,nod)
    p.turn('Neck',chest.slerp(head,.65));p.turn('Head',head)
    movie=key.movie_frame
    track_weight=smooth((movie-120)/9)*smooth((209-movie)/12) if kind=='VH' else 0.
    for side,sign in [('R',-1),('L',1)]:
        travel_foot,lift=key.foot(side)
        foot=V((sign*(.16 if side=='L' else .165),(.12 if side=='R' else -.13)-travel_foot,.101+lift))
        foot_weight=1. if kind=='VH' and key.movie_frame>=200 else key.turn_weight
        if foot_weight:
            fx,fy,fl,foot_yaw,foot_pitch=turn_foot(side,key.movie_frame,curve)
            foot=foot.lerp(V((fx,fy,.101+fl)),foot_weight)
            lift+=(fl-lift)*foot_weight
        # Follow the planted ankle with the knee as the hips turn over it.
        knee=foot+rot(Z,hip_yaw*key.turn_weight)@V((sign*.10,-.64,.35))
        stance_weight=(smooth((key.movie_frame-141)/10)*smooth((176-key.movie_frame)/9)
                       if kind=='VH' else 0.)
        if stance_weight:
            # Screen-left planted ankle trails a bent knee; the far knee stays lifted.
            pole=foot+V((.39 if side=='L' else .25,-.39,.43))
            knee=knee.lerp(pole,stance_weight)
        if kind=='VH':
            # The facing reverses on the pivot. Give the passing shin room on
            # each side of that turn while the planted ankle stays locked.
            movie=key.movie_frame
            if side=='R':knee.x+=.22*smooth((movie-141)/3)*smooth((154-movie)/6)
            pivot=smooth((movie-162)/5)*smooth((174-movie)/5)
            landing=smooth((movie-169)/8)*smooth((186-movie)/6)
            knee.x+=sign*(.40*landing-.22*pivot)
        heading_start = 126 if side=='L' else 142
        if kind=='VH' and heading_start<key.movie_frame<210:
            movie=key.movie_frame
            hip=p.base('UpperLeg_L').translation
            ray=(foot-hip).normalized()
            old=knee-hip
            heading=(old-ray*(old.z/ray.z)).normalized()
            angle=radians(curve(TURN_KNEES[side],movie)[0])
            weight=smooth((movie-heading_start)/6)*smooth((210-movie)/12)
            knee=hip+heading.lerp(V((cos(angle),sin(angle),0)),weight)
        _,shin=limb(p,side,True,foot,knee)
        foot_turn=rot(Z,sign*9+hip_yaw*key.turn_weight+(1-key.turn_weight)*clamp(hip_yaw*.25,-16,20))@rot(X,max(0,degrees(math.atan2(shin.y,-shin.z))-27))
        if foot_weight:
            foot_turn=foot_turn.slerp(rot(Z,foot_yaw)@rot(X,foot_pitch),foot_weight)
        p.turn('Foot_'+side,foot_turn)
        for _ in range(4):
            p.cached.pop('Toes_'+side,None)
            low=min(ground(p,n) for n in ('Foot_'+side,'Toes_'+side) if n in cloud)
            if abs(floor+lift-low)<.0005:break
            foot.z+=floor+lift-low
            limb(p,side,True,foot,knee);p.turn('Foot_'+side,foot_turn)
        if track_weight:
            # The trace is in the front review camera. R follows A for the
            # entire insert, including the pivot where the camera sees the back.
            cursor=clamp(movie-leg_track['first'],0,leg_track['last']-leg_track['first'])
            left=int(cursor)
            rows=leg_track[side]
            # Cubic tangents keep velocity continuous across source frames.
            i0=max(0,left-1);i1=min(len(rows)-1,left+1);i2=min(len(rows)-1,left+2)
            before,start,end,after=(np.asarray(rows[i]) for i in (i0,left,i1,i2))
            u=cursor-left
            row=(1-u)*start+u*end+u*(1-u)*((1-u)*((end-before)*.5-(end-start))
                                           +u*((end-start)-(after-start)*.5))
            a,b,c=[name+'_'+side for name in ('UpperLeg','LowerLeg','Foot')]
            baseline=[bones[n].rotation_quaternion.copy() for n in (a,b,c)]
            hip=p.base(a).translation
            thigh=V(row[:3]).normalized()*(rest(b)-rest(a)).length
            shin=V(row[3:6]).normalized()*(rest(c)-rest(b)).length
            limb(p,side,True,hip+thigh+shin,hip+thigh)
            p.turn(c,Q(Z,row[6])@Q(X,row[7])@Q(Z,row[8]))
            for n,old in zip((a,b,c),baseline):
                if track_weight<1:
                    bones[n].rotation_quaternion=old.slerp(bones[n].rotation_quaternion,track_weight)
                p.cached.pop(n,None)
            p.cached.pop('Toes_'+side,None)
        shoulder='Shoulder_'+side
        p.turn(shoulder,chest@rot(Y,-sign*(5 if side=='R' else 1)))
        bones[shoulder].location=p.base(shoulder).to_quaternion().inverted()@chest@V((sign*.057,-.014,.012))
        p.cached.pop(shoulder,None)
    # The direction tracks pivot at the moving shoulder. Only the dominant
    # hand owns the sword. The free hand has an independent elbow and fingers.
    g=attack_grip
    def aimed(track):
        yaw,pitch,reach,az,elev,clock=track
        direction=rot(Z,yaw)@rot(X,-pitch)@(-Y)
        return direction*reach, g.basis('Sweep',az,elev,clock)
    r0,q0=aimed(key.weapon[0]);r1,q1=aimed(key.weapon[1])
    # Interpolate the shoulder-relative reach in polar coordinates. A chord
    # through opposite wrist directions would retract the fist into the torso.
    angles=tuple(a+(b-a)*key.mix for a,b in zip(*key.weapon))
    direction,_=aimed(angles)
    q=q0.slerp(q1,key.mix)
    shoulder=p.base('UpperArm_R').translation
    length=sum((rest(a+'_R')-rest(b+'_R')).length for a,b in [('LowerArm','UpperArm'),('Hand','LowerArm')])
    target=shoulder+direction*length
    elapsed=t*durations[kind]
    guard_weight=max(1-smooth((elapsed-(2 if kind=='HV' else 4))/8),
                     smooth((elapsed-durations[kind]+9)/9))
    # Axes of the side-three-quarter reference. Reconstruct the unseen depth
    # from the rig's bone lengths. The elbow is low and on the camera side.
    eye=V((-1,-.40,.20)).normalized();screen_right=Z.cross(eye).normalized()
    screen_up=eye.cross(screen_right)
    def projected_segment(right,up,bone_length,near):
        depth=sqrt(max(0,bone_length**2-right**2-up**2))
        return screen_right*right+screen_up*up+eye*(near*depth)
    upper_length=(rest('LowerArm_R')-rest('UpperArm_R')).length
    fore_length=(rest('Hand_R')-rest('LowerArm_R')).length
    low_elbow=shoulder+projected_segment(.074,-.277,upper_length,1)
    guard_wrist=low_elbow+projected_segment(.163,.181,fore_length,-1)
    target=target.lerp(guard_wrist,guard_weight)
    # The second annotated pose is in the early preparation, around source
    # frame 26. Place both arm segments in the same review camera as the film.
    def marked_phase(frame):
        return smooth((frame-20)/5)*(1-smooth((frame-27)/3))
    reach_weight=(1-key.mix)*marked_phase(key.frames[0])+smooth((key.mix-.67)/.33)*marked_phase(key.frames[1])
    if kind=='VH':
        # The continuous take supplies its own second windup.
        reach_weight=(1-key.mix)*marked_phase(key.frames[0])
    side_elbow=shoulder+projected_segment(-.153,-.206,upper_length,1)
    side_wrist=side_elbow+projected_segment(-.216,.075,fore_length,1)
    start_ray=target-shoulder;end_ray=side_wrist-shoulder
    reach=start_ray.length+(end_ray.length-start_ray.length)*reach_weight
    hframe=key.frames[0] if key.first=='H' else key.frames[1]
    horizontal_weight=(1-key.mix) if key.first=='H' else key.mix
    impact=horizontal_weight*smooth((hframe-27)/2)*(1-smooth((hframe-35)/3))
    if kind=='VH':
        impact=max(impact,smooth((key.movie_frame-163)/2)*smooth((178-key.movie_frame)/3))
    reach+=(length-reach)*impact
    target=shoulder+start_ray.normalized().slerp(end_ray.normalized(),reach_weight)*reach
    # The point trails the travelling hips before the forward release.
    q=q.slerp(g.basis('Sweep',-168,10,0),reach_weight)
    if kind=='HV':
        # During the carry across the chest, arc the blade above the collar.
        # Rotate about the wrist so the socket and closed fingers travel together.
        lift=smooth((key.time-28)/5)*(1-smooth((key.time-34)/5))
        if lift:
            blade_axis=q@Z
            guide=V((0,-.2,1)).normalized()
            q=ident.slerp(blade_axis.rotation_difference(guide),lift)@q
    if key.turn_weight:
        local,pitch,extent,az,elev,clock=key.turn_hand
        ray,turn_q=aimed((local+chest_yaw,pitch,extent,az,elev,clock))
        target=target.lerp(shoulder+ray*length,key.turn_weight)
        arm_ray=target-shoulder
        target=shoulder+arm_ray.normalized()*(arm_ray.length+(length-arm_ray.length)*impact)
        q=q.slerp(turn_q,key.turn_weight)
        reach_weight*=1-key.turn_weight
    # Rotate the whole sword with its closed fist during the guard. The
    # fingers keep their shaft coordinates as the blade rolls into the sweep.
    # Turn the double-edged blade and fist together. The opposite bevel leads
    # the sweep while the palm supports the shaft from below.
    roll=-140*guard_weight-180*horizontal_weight*(1-guard_weight)
    q=q@rot(Z,roll)
    seat=rot(Z,55)
    offset=seat@g.offset['R']
    tip_offset=Z*g.length-offset
    # Clamp the point at the floor by pitching the blade about the wrist.
    line=q@tip_offset
    if target.z+line.z <floor+.003:
        horizontal=V((line.x,line.y,0)).normalized()
        pitch=math.asin(clamp((floor+.003-target.z)/line.length,-1,1))
        ray=horizontal*cos(pitch)+Z*sin(pitch)
        q=line.rotation_difference(ray)@q
    guard=target-q@offset
    right_hand=q@seat@g.hand['R']
    for side in ('R','L'):
        hand='Hand_'+side;fore='LowerArm_'+side
        if side=='R':
            dest=target;orient=right_hand
            # Keep the elbow on the underside of the shoulder-to-wrist
            # axis as the torso turns. The forearm still rolls about its own axis.
            ray=(dest-shoulder).normalized()
            down=-Z+ray*ray.z
            pole=(shoulder+.30*down.normalized()).lerp(low_elbow,guard_weight).lerp(side_elbow,reach_weight)
        else:
            dx,forward,dz=key.free
            counter=rot(Z,chest_yaw)@rot(Y,bank*.5)@rot(X,lean*.3)
            dest=p.base('UpperArm_L').translation+counter@V((dx,-forward,dz))
            pole=p.base('UpperArm_L').translation+chest@V((.41,.22,-.24))
        last=swivels.get(side,0);best=float('inf')
        axis=bones[fore].bone.matrix_local.to_quaternion().inverted()@(rest(hand)-rest(fore)).normalized()
        candidates=range(-168,169,6) if side not in swivels else range(last-9,last+10,3)
        if side=='R':
            candidates=[a for a in candidates if abs(a)<=30]
        for ang in candidates:
            selected_swivel[side]=ang
            limb(p,side,False,dest,pole)
            gap=arm_clearance(p,side,p.world(fore).translation,dest)
            score=(gap*20000)**2+.18*(ang-last)**2+.02*((ang+180)%360-180)**2
            roll=0.
            if side=='R':
                score+=max(guard_weight,reach_weight)**3*230*((ang+180)%360-180)**2
                parent=p.local_rest[hand].to_quaternion()
                diff=parent@p.base(hand).to_quaternion().inverted()@orient@parent.inverted()
                roll=clamp((degrees(2*math.atan2(V(diff[1:]).dot(axis),diff.w))+180)%360-180,-76,76)
                remaining=rot(axis,-roll)@diff
                score+=degrees(2*math.acos(clamp(abs(remaining.w),0,1)))**2*.45
            if score<best:best=score;choice=ang;twist=roll
        swivels[side]=selected_swivel[side]=choice
        limb(p,side,False,dest,pole)
        if side=='R':
            bones[fore].rotation_quaternion=bones[fore].rotation_quaternion@rot(axis,twist)
            p.cached.pop(fore,None)
            bones[hand].rotation_quaternion=p.base(hand).to_quaternion().inverted()@orient
        else:
            bones[hand].rotation_quaternion=rot(X,-8)
        p.cached.pop(hand,None)
    for name,rotation in g.fingers.items():
        bones[name].rotation_quaternion=rotation if name.endswith('_R') else ident.slerp(finger_pose[name],.24)
    weapon=q.to_matrix().to_4x4();weapon.translation=guard
    basis=p.base('SwordSocket').inverted()@weapon@g.source.inverted()@right_deform
    bones['SwordSocket'].location=basis.translation
    bones['SwordSocket'].rotation_quaternion=basis.to_quaternion()
    if track_weight:
        sole=min(ground(p,n+'_'+side) for side in 'RL' for n in ('Foot','Toes'))
        shift=Z*(floor-sole)
        # Hold the same toe tip in world space during the two visible plants.
        # Enter and leave the lock over the rolling portion of each step.
        for side,start,stop,anchor in [('R',143,159,(-.51866,-1.05221)),
                                      ('L',185,197,(.25379,-1.49064))]:
            hold=smooth((movie-start+6)/6)*smooth((stop+6-movie)/6)
            if hold:
                toe=p.world('Toes_'+side)@V((0,bones['Toes_'+side].bone.length,0))
                shift+=V((anchor[0]-toe.x,anchor[1]-toe.y,0))*hold
        stance(p,'Hips',hips+shift,hip_pose)
        guard+=shift
        target+=shift
    stats.setdefault(kind,[]).append((t,(guard+q@Z*g.length).z-floor,(p.world('Hand_R').translation-target).length))
    return p

def shape(kind,t):
    if solo_mode:return one_hand_pose(kind,t)
    if kind=='Dead':kind='Death';t=1.
    p=Pose(rig)
    p.combo=Phase(kind,t,curve) if combo_mode else None
    p.falling=kind=='Death'
    ph=2*pi*t
    death=kind=='Death';walking=kind=='Walk'
    if p.combo:
        sway,forward,drop,hy,cy,lean,head=p.combo.values(bodykeys,curve)
        wx,wy,wz,yaw,elev=p.combo.values(weapons,curve)
        forward+=p.combo.advance;drop+=p.combo.lower;lean+=p.combo.lean
    elif walking:
        sway,forward,drop=.033*sin(ph+.5),.012*cos(ph),.010+.006*cos(2*ph)+.004*sin(ph)
        hy,cy,lean,head=6*cos(ph),-7*cos(ph-.3),15+4*sin(ph),6*sin(ph-.7)
        wx,wy,wz,yaw,elev=-.305,.10+.035*sin(ph),-.018+.03*sin(ph+.5),-154+4*sin(ph),-38
    else:
        sway,forward,drop,hy,cy,lean,head=curve(bodykeys[kind],t)
        wx,wy,wz,yaw,elev=curve(weapons[kind],t)
    hips=rest('Hips')+V((sway,-forward,-drop))
    tilt=curve([(0,(0,0)),(.38,(-4,5)),(.56,(-29,12)),(.73,(-80,16)),(.80,(-104,13)),(.88,(-92,10)),(1,(-96,12))],t) if death else (0,0)
    fallen=rot(Y,tilt[1])@rot(X,tilt[0])
    def space(v):return hips+fallen@(v-hips)
    stance(p,'Hips',hips,fallen@rot(Z,hy))
    p.turn('Spine',fallen@rot(Z,(hy+cy)*.5)@rot(X,lean*.48))
    chest=fallen@rot(Z,cy)@rot(X,lean)
    p.turn('Chest',chest)
    p.chest_inv=chest_bind@p.world('Chest').inverted()
    p.turn('Neck',fallen@rot(Z,cy*.78)@rot(X,.55*lean+.45*head))
    p.turn('Head',fallen@rot(Z,cy*.68)@rot(X,.39*lean+head))
    for side,sign in [('R',-1),('L',1)]:
        # Shoulder girdle follows elevation, keeping overhead reach in the shoulder.
        shrug=clamp((wz-.25)*42,0,14)
        shoulder='Shoulder_'+side
        p.turn(shoulder,chest@rot(Y,-sign*shrug))
        bones[shoulder].location=p.base(shoulder).to_quaternion().inverted()@chest@V((sign*.052,-.012,.012))
        p.cached.pop(shoulder,None)
        if walking:
            fore,lift=step(t+(0 if side=='R' else .54),.65 if side=='R' else .71,.245 if side=='R' else .245*.71/.65,.037 if side=='R' else .016)
            target=V((sign*.148,.030-fore,(.103 if side=='R' else .101)+lift))
        else:target=V((sign*(.218 if side=='R' else .19),.13 if side=='R' else -.17,.101))
        if p.combo:
            offset=p.combo.foot(side);target+=offset;lift=offset.z
        if death:
            k=smooth((t-.37)/.40)
            target=target.lerp(hips+V((sign*(.21+.12*k),.26 if side=='R' else -.13,-.61 if side=='R' else -.74)),k)
        pole=space(hips+V((sign*.28,-.59,-.42) if walking else (sign*.22,-.73,-.36)))
        _,shin=limb(p,side,True,space(target),pole)
        local_shin=fallen.inverted()@shin
        ankle_slope=degrees(math.atan2(local_shin.y,-local_shin.z))
        foot_pitch=max(0,ankle_slope-25)
        foot_turn=fallen@rot(Z,sign*(-4 if walking else 11))@rot(X,foot_pitch)
        p.turn('Foot_'+side,foot_turn)
        if not death or t==0:
            sole=min(ground(p,n) for n in ('Foot_'+side,'Toes_'+side) if n in cloud)
            target.z+=floor+(lift if walking or p.combo else 0)-sole
            limb(p,side,True,target,pole)
            p.turn('Foot_'+side,foot_turn)
    if p.combo or kind in ('Sweep','Slam'):
        return strike_pose(p,kind,t,hips)
    contact=1 if walking else 0
    right=space(hips+V((wx,wy,wz)))
    two=not walking and not death
    release=(smooth((t-.14)/.32) if death else 1 if walking else 0)
    def weapon_rotation(e):
        return fallen@rot(Z,yaw)@rot(X,-(90+e))@source_to_down
    for _ in range(5):
        pitch=elev
        if contact:
            lo,hi=-89,8
            for j in range(17):
                q=(lo+hi)*.5
                if (right+weapon_rotation(q)@source_delta).z<floor+.002:lo=q
                else:hi=q
            pitch=max(hi,elev*(1-contact)+hi*contact)
        delta=weapon_rotation(pitch)
        right=reach_clip(p,'R',right)
        if two or (death and release<1):
            left=right+delta@(wrist['L']-wrist['R'])
            right+=(reach_clip(p,'L',left)-left)*(1-release)
    # Each palm may roll independently around the cylindrical handle. The two
    # sockets stay on the same blade axis and retain their authored axial spacing.
    aim_axis=delta@axis
    neutral_right=right.copy()
    sockets={}
    turns={}
    for side,sign in [('R',-1),('L',1)]:
        n='Hand_'+side
        pivot=tip+axis*(wrist[side]-tip).dot(axis)
        center=neutral_right+delta@(pivot-wrist['R'])
        shoulder=p.base('UpperArm_'+side).translation
        u=(rest('LowerArm_'+side)-rest('UpperArm_'+side)).length
        v=(rest(n)-rest('LowerArm_'+side)).length
        last=rolls.get(side,0);prev_swivel=swivels.get(side,0)
        prev_twist=fore_rolls.get(side,0)
        best=float('inf')
        upper='UpperArm_'+side;fore='LowerArm_'+side
        ru=rest(fore)-rest(upper);rv=rest(n)-rest(fore)
        hinge=ru.cross(rv).normalized()
        bind=degrees(ru.angle(rv))
        ref_hand=bones[n].bone.matrix_local.to_quaternion()
        for ang in range(-180,180,9):
            if side=='L' and release<.01 and abs((ang-rolls['R']-opposition+180)%360-180)>20:continue
            q=rot(aim_axis,ang)@delta
            dest=center+q@(wrist[side]-pivot)
            line=dest-shoulder;direction=line.normalized()
            length=clamp(line.length,abs(u-v)+.001,u+v-.001)
            along=(u*u-v*v+length*length)/(2*length)
            lateral=sqrt(max(0,u*u-along*along))
            flex=degrees(math.acos(clamp((length*length-u*u-v*v)/(2*u*v),-1,1)))
            fold=rot(hinge,clamp(flex-bind,1-bind,133))
            ir=frame(ru,fold@rv).inverted()
            pole=space(hips+V((sign*.62,.045,.19)))-shoulder
            normal=(pole-direction*pole.dot(direction)).normalized()
            authored=q@home[n].to_quaternion()
            change=(ang-last+180)%360-180
            common=(max(0,line.length-u-v+.006)*1700)**2+.001*ang**2+.13*change**2
            if common>best:continue
            for sw in range(-150,151,12):
                up=direction*along+(rot(direction,sw)@normal)*lateral
                down=direction*length-up
                upper_turn=frame(up,down)@ir
                lower_turn=upper_turn@fold
                rel=lower_turn.inverted()@authored@ref_hand.inverted()
                # Measure twist about the anatomical forearm axis before assigning
                # the remaining swing to the wrist.
                deg=(degrees(2*math.atan2(V(rel[1:]).dot(rv.normalized()),rel.w))+180)%360-180
                twist=clamp(deg,-78,78)
                residual=rot(rv.normalized(),-twist)@rel
                total=degrees(2*math.acos(clamp(abs(residual.w),0,1)))
                bend=degrees(down.angle(q@hand_axis[side]))
                score=common+max(0,total-47)**2*2.2+max(0,bend-50)**2+.035*sw**2+.5*(sw-prev_swivel)**2+.10*(twist-prev_twist)**2
                if score<best:
                    best=score;choice=ang;sv=sw;tw=twist;selected=(dest,q)
        if side in rolls:
            change=(choice-last+180)%360-180
            choice=last+clamp(change,-9,9)
            sv=prev_swivel+clamp(sv-prev_swivel,-9,9)
            tw=prev_twist+clamp(tw-prev_twist,-10,10)
        if kind in ('Sweep','Slam','Hit') and t>.78 and side in guard_controls:
            ease=smooth((t-.78)/.22)
            first_roll,first_swivel,first_twist=guard_controls[side]
            choice+=((first_roll-choice+180)%360-180)*ease
            sv+=(first_swivel-sv)*ease
            tw+=(first_twist-tw)*ease
        if side=='L':
            clock=rolls['R']+opposition
            deviation=(choice-clock+180)%360-180
            choice=clock+clamp(deviation,-18,18)*(1-release)+deviation*release
            sv*=1-release
        q=rot(aim_axis,choice)@delta
        selected=(center+q@(wrist[side]-pivot),q)
        rolls[side]=choice;swivels[side]=sv;fore_rolls[side]=tw
        selected_swivel[side]=sv
        sockets[side],turns[side]=selected
    if kind=='Hit' or death:
        weight=1-release
        centers=[p.chest_inv@sockets[k] for k in 'RL']
        x=sum(v.x for v in centers)/2
        move=V((-x,-max(0,max(v.y for v in centers)+.42),0))
        for k in sockets:sockets[k]+=chest@move*weight
    for k in range(8):
        for side in ('R','L') if two else ('R',):
            correction=reach_clip(p,side,sockets[side])-sockets[side]
            for key in sockets:sockets[key]+=correction
    if contact>.95:
        # Correct only residual height from the reach projection.
        shift=(neutral_right+delta@source_delta).z+(sockets['R']-(neutral_right+delta@(tip-wrist['R'])-turns['R']@source_delta)).z-floor-.002
        for key in sockets:sockets[key]-=Z*shift
    for side,sign in [('R',-1),('L',1)]:
        n='Hand_'+side
        target=sockets[side]
        if death and side=='R':
            target+=chest@V((-.17,-.09,0))*sin(pi*release)
        if side=='L' and release:
            hanging=space(hips+V((.28+.04*sin(ph) if walking else .43, -.18+.065*cos(ph) if walking else .13,-.02 if walking else -.12)))
            target=target.lerp(hanging,release)
            if death:
                bypass=sin(pi*release)
                target+=chest@V((.23*bypass,-.20*bypass,0))
        orient=turns[side]@home[n].to_quaternion()
        pole=space(hips+V((sign*.62,.045,.19)))
        clear_elbow(p,side,target,pole)
        if side=='L' and release:
            hang=p.world('LowerArm_L').to_quaternion()@p.local_rest[n].to_quaternion()
            orient=orient.slerp(hang,release)
        # Share axial rotation with the forearm. Its roll is about the elbow-to-
        # wrist line and does not shift the wrist position or the bending plane.
        fore='LowerArm_'+side
        rel=p.base(n).to_quaternion().inverted()@orient
        parent_space=p.local_rest[n].to_quaternion()
        difference=parent_space@rel@parent_space.inverted()
        swing,twist=difference.to_swing_twist('Y')
        fore_axis=bones[fore].bone.matrix_local.to_quaternion().inverted()@(rest(n)-rest(fore)).normalized()
        desired_roll=clamp(degrees(twist),-76,76)
        previous_roll=fore_rolls.get(side,desired_roll)
        roll=clamp(desired_roll,previous_roll-8,previous_roll+8)
        fore_rolls[side]=roll
        bones[fore].rotation_quaternion=bones[fore].rotation_quaternion@rot(fore_axis,roll)
        p.cached.pop(fore,None)
        result=p.base(n).to_quaternion().inverted()@orient
        if side=='L' and release>0:
            # Release to a relaxed wrist in local space; avoid the ambiguous
            # half-turn between the weapon and the hanging-arm frame.
            initial=last_palms.get(side,result)
            result=initial.slerp(ident,min(1,release*.45))
        last_palms[side]=result.copy()
        bones[n].rotation_quaternion=result
        p.cached.pop(n,None)
    for n,q in finger_pose.items():
        bones[n].rotation_quaternion=q.slerp(ident,.78*release) if n.endswith('_L') else q
    if death:
        floor_now=min(ground(p,n) for n in cloud)
        settle=smooth((t-.29)/.30)
        stance(p,'Hips',hips+Z*((floor-floor_now)*settle),fallen@rot(Z,hy))
        # Once the trunk lands, let the legs settle independently onto the floor.
        settle_legs=smooth((t-.64)/.32)
        if settle_legs:
            for side,sign in [('L',1),('R',-1)]:
                key='Foot_'+side
                planted=p.world(key).translation.copy()
                foot_rotation=p.world(key).to_quaternion()@bones[key].bone.matrix_local.to_quaternion().inverted()
                low=min(ground(p,n) for n in (key,'Toes_'+side) if n in cloud)
                planted.z+=(floor+.002-low)*settle_legs
                pole=p.world('LowerLeg_'+side).translation+V((sign*.13,-.10,.09))
                limb(p,side,True,planted,pole)
                p.cached.pop(key,None)
                p.cached.pop('Toes_'+side,None)
                p.turn(key,foot_rotation)
    hand=p.world('Hand_R')@home['Hand_R'].inverted()
    actual=hand@tip
    stats.setdefault(kind,[]).append((t,actual.z-floor,(p.world('Hand_L').translation-sockets['L']).length if two else 0))
    return p

# Guard paths follow the reference's held preparation, quick release and settle.
strike_tracks={
    'Sweep':[(0,(-.055,-.36,.27,-18,55)),(.18,(-.11,-.32,.31,-28,52)),
             (.36,(-.31,-.19,.40,-122,23)),(.46,(-.36,-.17,.41,-133,10)),
             (.55,(-.27,-.42,.34,-86,2)),(.65,(.02,-.57,.30,-14,0)),
             (.73,(.15,-.43,.29,34,1)),(.83,(.17,-.34,.27,45,9)),(1,(-.055,-.36,.27,-18,55))],
    'Slam':[(0,(-.055,-.36,.27,-18,55)),(.27,(-.16,-.27,.60,-13,89)),
            (.43,(-.20,-.13,.78,-8,133)),(.51,(-.20,-.14,.78,-8,134)),
            (.59,(-.15,-.41,.61,-8,64)),(.65,(-.08,-.56,.33,-8,-20)),
            (.69,(-.07,-.49,.12,-8,-78)),(.77,(-.07,-.49,.12,-8,-78)),
            (.87,(-.07,-.40,.26,-10,-18)),(1,(-.055,-.36,.27,-18,55))]}
seats={'Sweep':{'R':119,'L':121},'Slam':{'R':-129.5,'L':-127.5}}
def strike_pose(p,kind,t,hips):
    g=attack_grip
    phase=p.combo
    grip_seat={'R':49,'L':51} if phase else seats[kind]
    def weapon_sample(style,part):
        x,y,z,yaw,pitch=curve(strike_tracks[style],part)
        if style=='Slam':yaw-=32
        elif phase:yaw+=15
        preferred=hips+V((x,y,z))
        stretch=(smooth((part-.43)/.15)*(1-smooth((part-.74)/.13)) if style=='Sweep'
                 else smooth((part-.52)/.14)*(1-smooth((part-.78)/.11)))
        clock=(8.5+(180 if phase else 0)) if style=='Slam' else 0.
        height=floor+1.23 if style=='Sweep' else None
        def place(e):
            return g.position(p,style,yaw,e,clock,preferred,stretch,height,grip_seat)
        if style=='Slam' and .55<part<.94:
            lo,hi=-89,5
            for _ in range(20):
                mid=(lo+hi)*.5;q,guard,_=place(mid)
                if (guard+q@Z*g.length).z<floor+.002:lo=mid
                else:hi=mid
            pitch=max(pitch,hi)
        return place(pitch)
    if not phase:q,guard,targets=weapon_sample(kind,t)
    elif phase.w<=0:q,guard,targets=weapon_sample(phase.a,phase.ta)
    elif phase.w>=1:q,guard,targets=weapon_sample(phase.b,phase.tb)
    else:
        qa,ga,_=weapon_sample(phase.a,phase.ta)
        qb,gb,_=weapon_sample(phase.b,phase.tb)
        w=phase.w
        basis=qa.slerp(qb,w)
        # Carry the complete hilt around the near shoulder during the handover.
        across=(p.base('UpperArm_L').translation-p.base('UpperArm_R').translation).normalized()
        span=basis@(rot(Z,grip_seat['L'])@g.offset['L']-rot(Z,grip_seat['R'])@g.offset['R'])
        clearance=.034*sin(pi*w)**2
        if span.dot(across)<clearance:
            tilt=span.angle(across)-math.acos(clearance/span.length)
            basis=Q(span.cross(across).normalized(),tilt)@basis
        dest=ga.lerp(gb,w)+p.chest_inv.inverted().to_quaternion()@V((0,-.055,.09))*sin(pi*w)
        for _ in range(5):
            q,guard,targets=g.position(p,'Sweep',0,0,0,dest,0,None,grip_seat,basis=basis)
            correction=floor+.002-(guard+q@Z*g.length).z
            if correction<.00001:break
            dest+=Z*correction
    candidates={}
    for side,sign in [('R',-1),('L',1)]:
        # Pick the elbow plane which keeps the wrist neutral without swivelling
        # the grip around the steel. Distribute longitudinal roll into the forearm.
        fore='LowerArm_'+side;hand='Hand_'+side
        target=targets[side];orient=q@rot(Z,grip_seat[side])@g.hand[side]
        pole=hips+V((sign*.63,.10,.17))
        last=swivels.get(side,0);previous=fore_rolls.get(side,0)
        candidates[side]=[]
        choices=range(-150,151,6) if side not in swivels else range(max(-150,last-12),min(150,last+12)+1,6)
        for angle in choices:
            selected_swivel[side]=angle
            limb(p,side,False,target,pole)
            rel=p.base(hand).to_quaternion().inverted()@orient
            parent=p.local_rest[hand].to_quaternion()
            diff=parent@rel@parent.inverted()
            fore_axis=bones[fore].bone.matrix_local.to_quaternion().inverted()@(rest(hand)-rest(fore)).normalized()
            twist=clamp((degrees(2*math.atan2(V(diff[1:]).dot(fore_axis),diff.w))+180)%360-180,-76,76)
            residual=rot(fore_axis,-twist)@diff
            bend=degrees(2*math.acos(clamp(abs(residual.w),0,1)))
            bone_dir=p.world(fore).to_quaternion()@bones[fore].bone.matrix_local.to_quaternion().inverted()@(rest(hand)-rest(fore)).normalized()
            hand_dir=orient@(bones[hand].bone.matrix_local.inverted()@rest('Middle1_'+side)).normalized()
            wrist_angle=degrees(bone_dir.angle(hand_dir))
            score=.25*bend*bend+max(0,wrist_angle-36)**2+.08*(angle-last)**2+.04*(twist-previous)**2+.007*angle**2
            if side in guard_controls:
                home_swivel,home_roll=guard_controls[side]
                recovery=smooth((t-.77)/.17)
                score+=recovery**2*(12*(angle-home_swivel)**2+1.5*(twist-home_roll)**2)
            gap=arm_clearance(p,side,p.world(fore).translation,target)
            score+=(gap*19000)**2
            candidates[side].append((score,angle,twist,tuple(p.world(fore).translation)))
    # Evaluate the swept volumes of both forearms together. Closest points
    # include the endpoints, so a wrist cannot pass through the opposite cuff.
    def endpoints(side):
        elbows=np.array([row[3] for row in candidates[side]])
        return elbows,np.asarray(targets[side])-elbows
    er,vr=endpoints('R');el,vl=endpoints('L')
    z=er[:,None,:]-el[None,:,:];v=vr[:,None,:];w=vl[None,:,:]
    def dot(a,b):return np.sum(a*b,axis=-1)
    vv=dot(v,v);ww=dot(w,w);vw=dot(v,w);vz=dot(v,z);wz=dot(w,z)
    t1=np.clip((vw*wz-ww*vz)/np.maximum(vv*ww-vw*vw,1e-12),0,1)
    t2=np.clip((wz+vw*t1)/ww,0,1);t1=np.clip((vw*t2-vz)/vv,0,1)
    distance=np.linalg.norm(z+v*t1[...,None]-w*t2[...,None],axis=-1)
    right=np.array([c[0] for c in candidates['R']]);left=np.array([c[0] for c in candidates['L']])
    penalty=(np.maximum(0,.115-distance)*7000)**2
    pair=np.unravel_index(np.argmin(right[:,None]+left[None,:]+penalty),distance.shape)
    for side,sign,index in [('R',-1,pair[0]),('L',1,pair[1])]:
        _,choice,roll,_=candidates[side][index]
        fore='LowerArm_'+side;hand='Hand_'+side;target=targets[side]
        orient=q@rot(Z,grip_seat[side])@g.hand[side]
        pole=hips+V((sign*.63,.10,.17))
        fore_axis=bones[fore].bone.matrix_local.to_quaternion().inverted()@(rest(hand)-rest(fore)).normalized()
        if side in fore_rolls:roll=fore_rolls[side]+clamp(roll-fore_rolls[side],-12,12)
        swivels[side]=selected_swivel[side]=choice;fore_rolls[side]=roll
        limb(p,side,False,target,pole)
        bones[fore].rotation_quaternion=bones[fore].rotation_quaternion@rot(fore_axis,roll)
        p.cached.pop(fore,None)
        bones[hand].rotation_quaternion=p.base(hand).to_quaternion().inverted()@orient
        p.cached.pop(hand,None)
    for name,rotation in g.fingers.items():bones[name].rotation_quaternion=rotation
    weapon=q.to_matrix().to_4x4();weapon.translation=guard
    basis=p.base('SwordSocket').inverted()@weapon@g.source.inverted()@right_deform
    bones['SwordSocket'].location=basis.translation
    bones['SwordSocket'].rotation_quaternion=basis.to_quaternion()
    tip_world=guard+q@Z*g.length
    stats.setdefault(kind,[]).append((t,tip_world.z-floor,max((p.world('Hand_'+k).translation-targets[k]).length for k in 'RL')))
    return p

def capture():
    return {b.name:b.rotation_quaternion.copy() for b in bones},bones['Hips'].location.copy()
def match(snapshot,weight):
    rotations,origin=snapshot
    for b in bones:b.rotation_quaternion=b.rotation_quaternion.slerp(rotations[b.name],weight)
    bones['Hips'].location=bones['Hips'].location.lerp(origin,weight)

actions={}
for kind,length in durations.items():
    action=bpy.data.actions.new(names[kind])
    action.use_fake_user=True
    rig.animation_data_create().action=action
    prior={}
    elbow_history.clear()
    rolls={};swivels={};fore_rolls={};selected_swivel={};last_palms={};guard_controls={}
    for warm in range(12):shape(kind,0)
    if kind=='Walk':
        for warm in range(1,length+1):shape(kind,warm/length)
    subs=10 if solo_mode and kind=='VH' else 8 if combo_mode else (4 if kind in ('Sweep','Slam') else 1)
    for sample in range(length*subs+1):
        i=sample/subs
        pose=shape(kind,i/length)
        if kind=='Dead':match(corpse,1)
        elif kind=='Death' and i==length:corpse=capture()
        elif kind in ('Walk','Sweep','Slam','Hit'):
            if i==0:
                loop_pose=capture()
                guard_controls=({s:(swivels[s],fore_rolls[s]) for s in 'RL'} if subs>1 else {s:(rolls[s],swivels[s],fore_rolls[s]) for s in rolls if s in ('R','L')})
            if kind=="Walk" and i==length:match(loop_pose,1)
            elif kind=="Hit" and i==length:match(loop_pose,1)
        for bone in bones:
            q=bone.rotation_quaternion
            if bone.name in prior:q.make_compatible(prior[bone.name])
            prior[bone.name]=q.copy()
            bone.keyframe_insert('rotation_quaternion',frame=i+1,group=bone.name)
        bones['Hips'].keyframe_insert('location',frame=i+1,group='Hips')
        bones['SwordSocket'].keyframe_insert('location',frame=i+1,group='SwordSocket')
        for side in 'RL':bones['Shoulder_'+side].keyframe_insert('location',frame=i+1,group='Shoulder_'+side)
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                for fc in bag.fcurves:
                    for k in fc.keyframe_points:k.interpolation='LINEAR'
    actions[kind]=action
    print('CLIP',kind,length, 'tip range', min(x[1] for x in stats.get(kind,[(0,0,0)])),max(x[1] for x in stats.get(kind,[(0,0,0)])), 'grip error',max(x[2] for x in stats.get(kind,[(0,0,0)])),flush=True)
scene.frame_end=max(durations.values())+1 if combo_mode else durations['Sweep']+1
rig.animation_data.action=actions[next(iter(durations))]
scene.frame_set(1)

# Keep the interchange file baked. The editable scene exposes a hinge and an
# optional forearm roll instead of three unrelated Euler rotations at each joint.
def flex_floor(name,leg):
    if leg:return 7
    return 0 if solo_mode and name=='LowerArm_R' else 1

hinges={}
for side in ('R','L'):
    for leg in (False,True):
        a,b,c=[n+'_'+side for n in (('UpperLeg','LowerLeg','Foot') if leg else ('UpperArm','LowerArm','Hand'))]
        u=rest(b)-rest(a);v=(rest(c)-rest(b)).normalized()
        axis=X if leg else u.cross(v).normalized()
        axis=(axis-v*axis.dot(v)).normalized()
        inv=bones[b].bone.matrix_local.to_quaternion().inverted()
        hinges[b]=(inv@axis,inv@v,leg,0 if leg else degrees(u.angle(v)))
for action in actions.values():
    rig.animation_data.action=action
    bag=action.layers[0].strips[0].channelbag(rig.animation_data.action_slot)
    for name,(axis,roll_axis,leg,bind_angle) in hinges.items():
        b=bones[name]
        prop=b.path_from_id('rotation_quaternion')
        channels=sorted([fc for fc in bag.fcurves if fc.data_path==prop],key=lambda fc:fc.array_index)
        times=[pt.co.x for pt in channels[0].keyframe_points]
        def scalar(label,values,lo,hi):
            b[label]=values[0]
            b.id_properties_ui(label).update(min=lo,max=hi,description='Anatomical control in degrees relative to the bind pose')
            fc=bag.fcurves.new(b.path_from_id()+'["'+label+'"]',index=0)
            fc.keyframe_points.add(len(values))
            for i,val in enumerate(values):
                key=fc.keyframe_points[i];key.co=(times[i],val);key.interpolation='LINEAR'
        quats=[Q([fc.evaluate(f) for fc in channels]) for f in times]
        def angle(q,vec):
            return (degrees(2*math.atan2(V(q[1:]).dot(vec),q.w))+180)%360-180
        scalar('Flexion',[angle(q,axis)+bind_angle for q in quats],flex_floor(name,leg),128 if leg else 133+bind_angle)
        if not leg:scalar('Forearm roll',[angle(q,roll_axis) for q in quats],-76,76)
        for fc in channels:bag.fcurves.remove(fc)
for name,(axis,roll_axis,leg,bind_angle) in hinges.items():
    b=bones[name]
    for i in range(4):
        driver=b.driver_add('rotation_quaternion',i).driver
        def control(symbol,label):
            variable=driver.variables.new();variable.name=symbol;variable.type='SINGLE_PROP'
            variable.targets[0].id=rig;variable.targets[0].data_path=b.path_from_id()+'["'+label+'"]'
        control('f','Flexion')
        h='radians(min(128,max(7,f)))/2' if leg else f'radians(min({133+bind_angle:.4f},max({flex_floor(name,leg)},f))-{bind_angle:.4f})/2'
        if leg:
            driver.expression='cos('+h+')' if i==0 else f'{axis[i-1]:.8f}*sin('+h+')'
        else:
            control('r','Forearm roll')
            j='radians(min(76,max(-76,r)))/2'
            if i==0:driver.expression='cos('+h+')*cos('+j+')'
            else:
                k=i-1
                terms=[(axis[k],f'sin({h})*cos({j})'),(roll_axis[k],f'cos({h})*sin({j})'),(axis.cross(roll_axis)[k],f'sin({h})*sin({j})')]
                driver.expression='+'.join(f'{c:.7f}*{term}' for c,term in terms if abs(c)>1e-6) or '0'
if 'Walk' in actions:
    from shoulder_carry import apply_shoulder_carry
    apply_shoulder_carry(rig,actions['Walk'],OUT/'OathbrokenKnight-OneHand.blend')
rig.animation_data.action=actions[next(iter(durations))]
scene.frame_set(1)
bpy.context.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/(asset_stem+'.blend')))

# Bake the evaluated joint controls into ordinary quaternion channels for glTF.
# The file saved above keeps the controls and drivers for further editing.
for name in hinges:
    for i in range(4):bones[name].driver_remove('rotation_quaternion',i)
for action in actions.values():
    rig.animation_data.action=action
    bag=action.layers[0].strips[0].channelbag(rig.animation_data.action_slot)
    for name,(axis,roll_axis,leg,bind_angle) in hinges.items():
        b=bones[name]
        path=b.path_from_id()
        flex=bag.fcurves.find(path+'["Flexion"]',index=0)
        roll=bag.fcurves.find(path+'["Forearm roll"]',index=0) if not leg else None
        samples=[]
        times=[pt.co.x for pt in flex.keyframe_points]
        for f in times:
            q=rot(axis,clamp(flex.evaluate(f),flex_floor(name,leg),128 if leg else 133+bind_angle)-bind_angle)
            if roll:q=q@rot(roll_axis,clamp(roll.evaluate(f),-76,76))
            if samples:q.make_compatible(samples[-1])
            samples.append(q)
        for i in range(4):
            fc=bag.fcurves.new(b.path_from_id('rotation_quaternion'),index=i)
            fc.keyframe_points.add(len(samples))
            for k,q in enumerate(samples):
                point=fc.keyframe_points[k];point.co=(times[k],q[i]);point.interpolation='LINEAR'
        bag.fcurves.remove(flex)
        if roll:bag.fcurves.remove(roll)
rig.animation_data.action=actions[next(iter(durations))]
scene.frame_set(1)
bpy.ops.object.select_all(action='DESELECT')
rig.select_set(True)
for ob in scene.objects:
    if ob.type=='MESH' and ob.name!='Studio floor':ob.select_set(True)
bpy.context.view_layer.objects.active=rig
# Sample the interchange at 96 Hz as well. Scale around frame one so the
# clip durations in seconds match the editable 24 fps scene.
export_steps=10 if solo_mode else 8 if combo_mode else 4
scene.render.fps=24*export_steps
for action in actions.values():
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                for fc in bag.fcurves:
                    for point in fc.keyframe_points:point.co.x=1+(point.co.x-1)*export_steps
                    fc.update()
scene.frame_end=1+(scene.frame_end-1)*export_steps
bpy.ops.export_scene.gltf(filepath=str(OUT/(asset_stem+'.glb')),export_format='GLB',use_selection=True,export_animations=True,export_animation_mode='ACTIONS',export_force_sampling=True,export_apply=True,export_optimize_animation_size=True)


