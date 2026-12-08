"""Fit the 60 FPS Meshy motions to the approved Crypt Warden equipment."""
import json
from math import sqrt
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = Path.cwd()
ASSETS = ROOT/'SourceArt/Original/CryptWarden'
PROOF = ROOT/'Logs/acceptance/crypt-warden-animation'
SOURCE = ROOT/'SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.blend'
GROUPS = (
    ('Stance and movement', ('Idle','Combat_Stance','Walk_Forward_with_Sword_Shield','Walk_Backward_with_Sword_Shield',
                             'Walking','Running','Slow_Orc_Walk')),
    ('Sword and shield', ('Shield_Push_Left','Right_Hand_Sword_Slash','Charged_Slash','Weapon_Combo','Weapon_Combo_2')),
    ('Hit and death', ('Shot_and_Slow_Fall_Backward','Dead')),
)
NAMES = [name for _,group in GROUPS for name in group]
ATTACKS = set(GROUPS[1][1])-{'Shield_Push_Left'}
FALLS = set(GROUPS[2][1])
V = Vector
UP = V((0,0,1))
FRONT = V((0,-1,0))
LEFT = V((1,0,0))
EPS = 1e-7

def array(v):
    return np.array(v,dtype=np.float64)

def set_action(rig, action, frame=1):
    rig.animation_data.action=action
    rig.animation_data.action_slot=action.slots[0]
    bpy.context.scene.frame_set(frame)
    bpy.context.view_layer.update()

def frame_rotation(normal, axis):
    axis = axis.normalized()
    normal = (normal-axis*normal.dot(axis)).normalized()
    return Matrix((normal.cross(axis),normal,axis)).transposed().to_quaternion()

def unit(v):
    return v.normalized()

def sampled_distances(points, starts, ends):
    move = ends-starts
    delta = points[...,None,:]-starts
    t = np.clip(np.sum(delta*move,axis=-1)/np.maximum(EPS,np.sum(move*move,axis=-1)),0,1)
    return np.linalg.norm(delta-t[...,None]*move,axis=-1)

def overlap_penalty(distance, radii):
    return (np.maximum(0,radii-distance)**2).sum(axis=(-2,-1))

def shield_distance(points, origins, matrices):
    local = np.einsum('n...i,nij->n...j',points-origins[:,None,:],matrices)
    radial = np.maximum(0,np.hypot(local[...,0],local[...,2]+.037)-.331)
    depth = np.maximum(0,abs(local[...,1]-.106)-.044)
    return np.hypot(radial,depth)

def extremal_points(body, graph):
    geo=body.evaluated_get(graph)
    values=np.empty(len(geo.data.vertices)*3,dtype=np.float32)
    geo.data.vertices.foreach_get('co',values)
    matrix=array(geo.matrix_world)
    return values.reshape(-1,3)@matrix[:3,:3].T+matrix[:3,3]

def dedup(points):
    return list({tuple(round(x,5) for x in p):p for p in points}.values())

def elbow_ik(root, old_elbow, old_wrist, wrist, first, second, pole):
    line=wrist-root
    dist=min(first+second-.006,max(abs(first-second)+.013,line.length))
    aim=unit(line) if line.length>.001 else unit(old_wrist-root)
    side=old_elbow-root
    side=side-aim*side.dot(aim)
    preferred=pole-aim*pole.dot(aim)
    bend=unit(side+unit(preferred)*.053)
    leg=(first*first-second*second+dist*dist)/(2*dist)
    return root+aim*leg+bend*sqrt(max(0,first*first-leg*leg)),root+aim*dist

def arm_frames(rig, joints, side, wrist_options, pole):
    a,b,c=(joints[key+'_'+side] for key in ('UpperArm','LowerArm','Hand'))
    first,second=(rig.data.bones[key+'_'+side].length for key in ('UpperArm','LowerArm'))
    pairs=[elbow_ik(a,b,c,p,first,second,pole) for p in dedup(wrist_options)]
    return pairs, array(a), array(b), array(c)

def basis_from_wrist(raw_axis, blade_axis, raw_rotation):
    return raw_axis.rotation_difference(unit(blade_axis))@raw_rotation

def blade_curve():
    return np.array([(0,0,z) for z in np.linspace(-.083,.862,26) if not -.065<z<.07] +
                    [(-.078,0,.061),(.078,0,.061),(-.039,0,.060),(.039,0,.060)])

def body_capsules(joints,up):
    specs = []
    def add(a,b,r):
        specs.append((a,b,r))
    joint = joints.__getitem__
    add(joint('Hips')+up*.025,joint('Spine'),.180)
    add(joint('Spine'),joint('Chest'),.155)
    add(joint('Chest'),joint('Neck')-up*.035,.139)
    add(joint('Head')+up*.035,joint('Head')+up*.16,.135)
    for side in ('R','L'):
        add(joint('UpperLeg_'+side),joint('LowerLeg_'+side),.077)
        add(joint('LowerLeg_'+side),joint('Foot_'+side),.086)
        add(joint('Foot_'+side),joint('Toes_'+side),.047)
        add(joint('Chest')+up*.05,joint('UpperArm_'+side),.059)
    return specs

def pack_capsules(specs):
    return array([a for a,_,_ in specs]),array([b for _,b,_ in specs]),array([r for _,_,r in specs])

def shield_fit(rig,joints,transforms,front,up,left,center,specs,previous,name):
    side='L'
    wrist=joints['Hand_L']
    delta=wrist-center
    clearance=.30 if name not in FALLS else .26
    # Keep the board ahead of the ribs. Let the donor push, rise and
    # recover within that clearance, including the wide shield bash.
    anchor=center+left*max(.13,delta.dot(left))+front*max(clearance,delta.dot(front))+up*delta.dot(up)
    options=[wrist,anchor]
    options.extend(anchor+left*x+front*y+up*z for x in (0,.09,.20) for y in (0,.09)
                   for z in (-.04,.06,.17))
    elbows,root,old_elbow,old_wrist=arm_frames(rig,joints,side,options,left-up*.36)
    if name in FALLS:
        options.extend(anchor+UP*y+left*.12 for y in (.10,.21,.31))
        elbows,root,old_elbow,old_wrist=arm_frames(rig,joints,side,options,left-up*.36)
    rotations=[]
    normals=[front,unit(front+left*.39),unit(front+left*.76),unit(front+left*.58+up*.31),
             unit(front+left*.26-up*.44)]
    if name in FALLS:
        normals.extend((unit(front*.4+UP*.9),unit(left*.35+UP*.94)))
    for direction in normals:
        for roll in (-.48,-.12,.29):
            axis=unit(up+left*roll+front*.06)
            rotations.append(frame_rotation(direction,axis))
    local, palm_dir = transforms[side]
    frames=[]
    for elbow,tip in elbows:
        for rotation in rotations:
            hand=rotation@local.to_quaternion().inverted()
            frames.append((elbow,tip,hand,rotation,tip+hand@local.translation))
    e,w,h,q,org=zip(*frames)
    e,w,org=array(e),array(w),array(org)
    qm = array([p.to_matrix() for p in q])
    palm=array([p@palm_dir for p in h])
    a,b,radius=pack_capsules(specs+[(joints['UpperArm_R'],joints['LowerArm_R'],.048),
                                   (joints['LowerArm_R'],joints['Hand_R'],.063)])
    # A thin disk has peripheral points outside torso even when its middle
    # is near a shoulder; test the finite disk, not an infinite plane.
    probes=(a[:,None,:]+(b-a)[:,None,:]*np.linspace(0,1,6)[None,:,None]).reshape(-1,3)
    points=np.broadcast_to(probes,(len(frames),len(probes),3))
    dist=shield_distance(points,org,qm)
    cost=135*(np.maximum(0,np.repeat(radius,6)[None,:]-dist)**2).sum(axis=1)
    cost+=.84*np.linalg.norm(w-old_wrist,axis=-1)**2+.44*np.linalg.norm(e-old_elbow,axis=-1)**2
    forward=(w-e)/np.maximum(.001,np.linalg.norm(w-e,axis=1)[:,None])
    cost+=.64*np.maximum(0,.38-np.sum(forward*palm,axis=1))**2
    cost+=.24*(1-qm[:,:,1]@array(front))
    # The blade/disc may be at floor level in the last fall frames.
    floor=org[:,2]+.08*qm[:,2,1]-.037*qm[:,2,2]-.333*np.hypot(qm[:,2,0],qm[:,2,2])
    cost+=160*np.maximum(0,.012-floor)**2
    if previous is not None:
        cost+=.46*(1-qm[:,:,1]@array(previous@V((0,1,0))))
    index=int(cost.argmin())
    return frames[index]

def sword_fit(rig,joints,transforms,front,up,left,center,specs,shield,raw,previous,name):
    side='R'
    wrist=joints['Hand_R']
    right=-left
    local,palm_dir=transforms[side]
    raw_blade=raw@V((0,0,1))
    swings=name in ATTACKS
    if swings:
        desired=raw_blade
    else:
        carry=unit(right*.28+front*.48+up*(.86 if 'Sword_Shield' in name or name in ('Combat_Stance','Shield_Push_Left') else -.75))
        if name in FALLS:
            carry=unit(right*.85+front*.26-up*.25)
        desired=unit(raw_blade*.20+carry*.80)
    options=[wrist]
    options.extend(wrist+right*x+front*y+up*z for x,y,z in
                   ((.06,0,0),(.12,0,0),(.21,0,0),(0,.10,0),(.05,.15,0),(.11,.19,0),
                    (0,.24,0),(.17,.23,.05),(.13,.08,.12),(.24,.12,.04),(-.07,.16,.04)))
    relaxed=center+right*.35+front*.27+up*(wrist-center).dot(up)
    options.extend((relaxed,relaxed+front*.13,relaxed+right*.12,relaxed+right*.15+up*.20))
    arms,root,old_elbow,old_wrist=arm_frames(rig,joints,side,options,right-up*.39)
    alternatives=(right,front,up,-up,unit(right+front),unit(right-front),unit(right+front+up),
                  unit(right+front-up),unit(front+up),unit(front-up),-front)
    directions=dedup([desired]+[unit(desired.lerp(d,t)) for d in alternatives for t in (.29,.59,.95)])
    rotations=[basis_from_wrist(raw_blade,d,raw) for d in directions]
    frames=[]
    for elbow,tip in arms:
        for rotation in rotations:
            hand=rotation@local.to_quaternion().inverted()
            frames.append((elbow,tip,hand,rotation,tip+hand@local.translation))
    e,w,h,q,org=zip(*frames)
    e,w,org=array(e),array(w),array(org)
    qm=array([p.to_matrix() for p in q])
    palm=array([p@palm_dir for p in h])
    blade=np.einsum('nki,pi->npk',qm,blade_curve())+org[:,None,:]
    left_e,left_w,_,shield_rotation,shield_origin=shield
    a,b,radius=pack_capsules(specs+[(joints['UpperArm_L'],left_e,.050),(left_e,left_w,.066)])
    distance=sampled_distances(blade,a,b)
    cost=100*overlap_penalty(distance,radius+.023)
    distance_to_shield=shield_distance(blade,np.broadcast_to(array(shield_origin),(len(frames),3)),
                                       np.broadcast_to(array(shield_rotation.to_matrix()),(len(frames),3,3)))
    cost+=115*(np.maximum(0,.024-distance_to_shield)**2).sum(axis=1)
    cost+=120*(np.maximum(0,.009-blade[:,:,2])**2).sum(axis=1)
    # Reject an interpenetrating blade in the owner's forearm while allowing
    # the fingers to remain in contact with the leather handle.
    line=w-e
    delta=blade[:,2:,:]-e[:,None,:]
    t=np.clip(np.einsum('nki,ni->nk',delta,line)/np.maximum(EPS,np.sum(line*line,axis=1)[:,None]),0,.87)
    cost+=100*(np.maximum(0,.075-np.linalg.norm(delta-t[...,None]*line[:,None,:],axis=-1))**2).sum(axis=1)
    forward=line/np.maximum(.001,np.linalg.norm(line,axis=1)[:,None])
    cost+=1.9*np.maximum(0,.48-np.sum(forward*palm,axis=1))**2
    cost+=1.7*np.linalg.norm(w-old_wrist,axis=-1)**2+.65*np.linalg.norm(e-old_elbow,axis=-1)**2
    cost+=(.72 if swings else .51)*(1-qm[:,:,2]@array(desired))
    if previous is not None:
        cost+=.55*(1-qm[:,:,2]@array(previous@UP))
    return frames[int(cost.argmin())]

def apply_arm(rig,joints,raw_matrices,side,choice):
    e,w,hand,_,_=choice
    a=joints['UpperArm_'+side]
    parent=rig.pose.bones['UpperArm_'+side].parent
    world_parent=rig.matrix_world@parent.matrix
    upper,lower,hand_bone=(rig.pose.bones[name+'_'+side] for name in ('UpperArm','LowerArm','Hand'))
    desired={}
    for bone,direction in ((upper,e-a),(lower,w-e)):
        original=raw_matrices[bone.name].to_quaternion()
        desired[bone.name]=(original@V((0,1,0))).rotation_difference(unit(direction))@original
    desired[hand_bone.name]=hand
    parent_q=world_parent.to_quaternion()
    for bone in (upper,lower,hand_bone):
        rest=(bone.parent.bone.matrix_local.inverted()@bone.bone.matrix_local).to_quaternion()
        bone.rotation_quaternion=(parent_q@rest).inverted()@desired[bone.name]
        parent_q=desired[bone.name]

def curves(action,rig,poses,hips):
    slot=action.slots.new('OBJECT',rig.name)
    bag=action.layers.new('Fitted Motion').strips.new(type='KEYFRAME').channelbag(slot,ensure=True)
    def channels(bone,kind,samples):
        path=rig.pose.bones[bone].path_from_id(kind)
        for component,values in enumerate(zip(*samples)):
            curve=bag.fcurves.new(path,index=component,group_name=bone)
            curve.keyframe_points.add(len(values))
            keys=np.column_stack((np.arange(1,len(values)+1),values)).astype(np.float32)
            curve.keyframe_points.foreach_set('co',keys.ravel())
            for key in curve.keyframe_points:
                key.interpolation='LINEAR'
            curve.update()
    for bone in poses[0]:
        compatible=[]
        for pose in poses:
            q=pose[bone].normalized()
            if compatible:
                q.make_compatible(compatible[-1])
            compatible.append(q)
        channels(bone,'rotation_quaternion',compatible)
    channels('Hips','location',hips)

def main():
    PROOF.mkdir(parents=True,exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=str(ASSETS/'CryptWarden.blend'),use_scripts=False)
    scene=bpy.context.scene
    rig=bpy.data.objects['Crypt_Warden']
    body=bpy.data.objects['AnatomicalSkeleton']
    ref=bpy.data.actions['Warden_Reference_Pose']
    set_action(rig,ref)
    transforms={}
    grip={bone.name:bone.rotation_quaternion.copy() for bone in rig.pose.bones
          if bone.name.startswith(('Index','Middle','Ring','Little','Thumb'))}
    for side,label in (('R','SwordSocket'),('L','ShieldSocket')):
        hand=rig.pose.bones['Hand_'+side]
        socket=bpy.data.objects[label]
        palm=rig.data.bones['Middle1_'+side].head_local-hand.bone.head_local
        transforms[side]=((rig.matrix_world@hand.matrix).inverted()@socket.matrix_world,
                          hand.bone.matrix_local.to_quaternion().inverted()@unit(palm))
    with bpy.data.libraries.load(str(SOURCE),link=False) as (data,imported):
        assert set(NAMES)<=set(data.actions)
        imported.actions=NAMES[:]
    rest_chest=rig.data.bones['Chest'].matrix_local.to_quaternion().inverted()
    info={}
    for donor in imported.actions:
        name=donor.name
        scene.render.fps=60
        set_action(rig,donor)
        poses,hips=[],[]
        previous={'L':None,'R':None}
        end=round(donor.frame_range[1])
        for f in range(1,end+1):
            scene.frame_set(f)
            raw={bone.name:rig.matrix_world@bone.matrix for bone in rig.pose.bones}
            joints={k:v.translation for k,v in raw.items()}
            turn=raw['Chest'].to_quaternion()@rest_chest
            front,up,left=(unit(turn@p) for p in (FRONT,UP,LEFT))
            center=joints['Hips'].lerp(joints['Chest'],.52)
            specs=body_capsules(joints,up)
            shield=shield_fit(rig,joints,transforms,front,up,left,center,specs,previous['L'],name)
            sword_raw=raw['Hand_R'].to_quaternion()@transforms['R'][0].to_quaternion()
            sword=sword_fit(rig,joints,transforms,front,up,left,center,specs,shield,sword_raw,previous['R'],name)
            for side,choice in (('R',sword),('L',shield)):
                apply_arm(rig,joints,raw,side,choice)
                previous[side]=choice[3]
            for bone,q in grip.items():
                rig.pose.bones[bone].rotation_quaternion=q
            bpy.context.view_layer.update()
            values=extremal_points(body,bpy.context.evaluated_depsgraph_get())
            # The approved armored source had its own studio floor offset.
            # Re-ground the inherited donor trajectory before exporting it.
            lowest=float(values[:,2].min())
            dx=rig.pose.bones['Hips'].location.copy()
            hips_world=(rig.matrix_world@rig.pose.bones['Hips'].bone.matrix_local).to_3x3()
            dx+=hips_world.inverted()@V((0,0,max(-.045,min(.060,-lowest))))
            poses.append({bone.name:bone.rotation_quaternion.copy() for bone in rig.pose.bones})
            hips.append(dx)
        action=bpy.data.actions.new(name+' | Warden fitted')
        action.use_fake_user=True
        curves(action,rig,poses,hips)
        set_action(rig,ref)
        bpy.data.actions.remove(donor)
        action.name=name
        info[name]={'frames':end,'seconds':(end-1)/60,'body_source':name}
        print('FITTED',name,end,flush=True)

    set_action(rig,bpy.data.actions['Combat_Stance'])
    scene.frame_start=1
    scene.frame_end=int(rig.animation_data.action.frame_range[1])
    bpy.context.view_layer.objects.active=rig
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(ASSETS/'CryptWarden-Animated.blend'))
    (PROOF/'clips.json').write_text(json.dumps({'fps':60,'groups':GROUPS,'clips':info},indent=2)+'\n',encoding='utf-8')

if __name__=='__main__':
    main()
