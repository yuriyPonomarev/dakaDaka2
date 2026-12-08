"""Correct visible shield contacts while preserving the left hand's grip."""
import json
from pathlib import Path
import sys

import bpy
import numpy as np
from mathutils import Quaternion, Vector

sys.path.insert(0,str(Path(__file__).resolve().parent))
from animate import ASSETS, NAMES, PROOF, apply_arm, elbow_ik, set_action
from fit_garments import geometry, tree

V=Vector
UP=V((0,0,1))
LEFT=V((1,0,0))
FRONT=V((0,-1,0))

def subsets(body):
    masks=[]
    for polygon in body.data.polygons:
        regions=[]
        for v in polygon.vertices:
            groups=body.data.vertices[v].groups
            if groups:
                regions.append(body.vertex_groups[max(groups,key=lambda g:g.weight).group].name)
        label=max(regions,key=regions.count,default='')
        palm=label.endswith('_L') and label.startswith(('Hand','Index','Middle','Ring','Little','Thumb'))
        arm=palm or label in ('LowerArm_L','UpperArm_L')
        masks.append((not arm,palm))
    return [[tuple(p.vertices) for p,flags in zip(body.data.polygons,masks) if flags[i]] for i in (0,1)]

def fit_left(axes, torso, sword, shield_points, shield_faces, hand_points, hand_faces, raw, lengths):
    def hits(delta):
        shield=tree(shield_points+delta,shield_faces)
        score=len(shield.overlap(torso))+len(shield.overlap(sword))
        hand=tree(hand_points+delta,hand_faces)
        return score+3*len(hand.overlap(sword))

    origin,old_elbow,old_wrist=raw
    deepest=max(0,-float(shield_points[:,2].min())-.006)
    start_hits=hits(np.zeros(3))
    if not start_hits and deepest==0:
        return V(),0,0
    best=(float(start_hits)+deepest*500,V(),start_hits)
    for size in (.018,.033,.052,.078,.113,.154,.206):
        for axis in axes:
            option=old_wrist+axis*size
            _,wrist=elbow_ik(origin,old_elbow,old_wrist,option,*lengths,old_elbow-origin)
            delta=wrist-old_wrist
            moved=np.array(delta)
            floor=max(0,-float(shield_points[:,2].min()+moved[2])-.006)
            style=delta.length*64+floor*500
            if style>=best[0]:
                continue
            collides=hits(moved)
            score=collides+style
            if score<best[0]:
                best=(score,delta,collides)
    return best[1],start_hits,best[2]

def replace_quaternions(action,rig,poses):
    bag=action.layers[0].strips[0].channelbag(action.slots[0])
    for bone,series in poses.items():
        path=rig.pose.bones[bone].path_from_id('rotation_quaternion')
        for before,after in zip(series,series[1:]):
            after.make_compatible(before)
        for i,values in enumerate(zip(*series)):
            curve=bag.fcurves.find(path,index=i)
            assert curve and len(curve.keyframe_points)==len(values)
            keys=np.column_stack((np.arange(1,len(values)+1),values)).astype(np.float32)
            curve.keyframe_points.foreach_set('co',keys.ravel())
            curve.update()


def stabilize_arm(rig, action, scene, sigma=3.6):
    """Filter the fitted wrist, elbow and palm in chest space, then solve the arm chain."""
    names = ('UpperArm_L', 'LowerArm_L', 'Hand_L')
    lengths = [rig.data.bones[name].length for name in names[:2]]
    count = round(action.frame_range[1])
    set_action(rig, action)
    samples = []
    for frame in range(1, count+1):
        scene.frame_set(frame)
        chest = rig.matrix_world @ rig.pose.bones['Chest'].matrix
        arm = {name: rig.matrix_world @ rig.pose.bones[name].matrix for name in names}
        local = chest.inverted()
        samples.append((arm, chest, local @ arm[names[1]].translation,
                        local @ arm[names[2]].translation, (local @ arm[names[2]]).to_quaternion()))

    # A fixed center-weighted window removes candidate switches without
    # lagging the strike. Use a periodic window for closely matched cycle ends.
    cycles = {'Idle', 'Combat_Stance', 'Walk_Forward_with_Sword_Shield',
              'Walk_Backward_with_Sword_Shield', 'Walking', 'Running', 'Slow_Orc_Walk'}
    period = count-1
    wrap = action.name in cycles and (samples[0][3]-samples[-1][3]).length < .035
    radius = round(2.8*sigma)
    offsets = np.arange(-radius, radius+1)
    weights = np.exp(-.5*(offsets/sigma)**2)
    weights /= weights.sum()
    poses = {name: [] for name in names}
    for i, (arm, chest, _, _, palm) in enumerate(samples):
        indices = (i+offsets) % period if wrap else (i+offsets).clip(0, count-1)
        matched = [samples[j] for j in indices]
        elbow_target = chest @ V(np.average([row[2] for row in matched], axis=0, weights=weights))
        wrist_target = chest @ V(np.average([row[3] for row in matched], axis=0, weights=weights))
        orientations = [row[4] if row[4].dot(palm) >= 0 else -row[4] for row in matched]
        hand = chest.to_quaternion() @ Quaternion(np.average(orientations, axis=0, weights=weights)).normalized()
        joints = {name: matrix.translation for name, matrix in arm.items()}
        shoulder = joints[names[0]]
        elbow, wrist = elbow_ik(shoulder, elbow_target, joints[names[2]], wrist_target,
                                *lengths, elbow_target-shoulder)
        scene.frame_set(i+1)
        apply_arm(rig, joints, arm, 'L', (elbow, wrist, hand, None, None))
        for name in names:
            poses[name].append(rig.pose.bones[name].rotation_quaternion.copy())
    replace_quaternions(action, rig, poses)

def contact_offsets(rig, action, scene, body, armor, shields, swords, body_polys):
    rest=rig.data.bones['Chest'].matrix_local.to_quaternion().inverted()
    names=('UpperArm_L','LowerArm_L','Hand_L')
    lengths=[rig.data.bones[name].length for name in names[:2]]
    torso_polys, hand_polys = body_polys
    set_action(rig, action)
    last=round(action.frame_range[1])
    offsets=[]
    before_count=0
    unresolved=0
    for frame in range(1,last+1):
        scene.frame_set(frame)
        graph=bpy.context.evaluated_depsgraph_get()
        body_points,_=geometry([body],graph)
        armor_points,armor_faces=geometry(armor,graph)
        offset=len(body_points)
        torso=tree(np.concatenate((body_points,armor_points)),torso_polys+
                   [tuple(offset+i for i in p) for p in armor_faces])
        sword=tree(*geometry(swords,graph))
        shield_points,shield_faces=geometry(shields,graph)
        bones=tuple((rig.matrix_world@rig.pose.bones[bone].matrix).translation for bone in names)
        turn=(rig.matrix_world@rig.pose.bones['Chest'].matrix).to_quaternion()@rest
        left,front=(turn@direction for direction in (LEFT,FRONT))
        axes=(front,left,UP,(front+left).normalized(),(front+UP*.77).normalized(),
              (left+UP).normalized(),(front-left*.55).normalized(),-front)
        delta,before,after=fit_left(axes,torso,sword,shield_points,shield_faces,body_points,hand_polys,bones,lengths)
        offsets.append(turn.inverted()@delta)
        before_count+=before>0
        unresolved+=after>0

    # Spread a contact correction into its approach and recovery. Using the
    # envelope keeps a one-frame clearance target from being averaged away.
    shifts = np.asarray(offsets)
    lengths_m = np.linalg.norm(shifts,axis=1)
    if lengths_m.max() < .0005:
        return before_count, unresolved, 0.
    samples = np.arange(last)
    points = samples[lengths_m>.0005]
    kernel = np.exp(-.5*((samples[:,None]-points)/3.8)**2)
    strength = kernel*lengths_m[points]
    direction = (kernel*strength) @ shifts[points]
    norm = np.linalg.norm(direction,axis=1)
    changes = direction * (strength.max(axis=1)/np.maximum(norm,1e-10))[:,None]
    poses={bone:[] for bone in names}
    for f,local in enumerate(changes,1):
        scene.frame_set(f)
        raw={bone:rig.matrix_world@rig.pose.bones[bone].matrix for bone in names}
        joints={k:matrix.translation for k,matrix in raw.items()}
        original=[joints[k] for k in names]
        turn=(rig.matrix_world@rig.pose.bones['Chest'].matrix).to_quaternion()@rest
        delta=turn@V(local)
        if delta.length>.0001:
            elbow,wrist=elbow_ik(*original,original[-1]+delta,*lengths,original[1]-original[0])
            apply_arm(rig,joints,raw,'L',(elbow,wrist,raw['Hand_L'].to_quaternion(),None,None))
        for bone in names:
            poses[bone].append(rig.pose.bones[bone].rotation_quaternion.copy())
    replace_quaternions(action,rig,poses)
    return before_count, unresolved, round(float(lengths_m.max()),5)


def main():
    model=ASSETS/'CryptWarden-Animated.blend'
    args = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else ()
    input_model = Path(args[args.index('--source')+1]).resolve() if '--source' in args else model
    bpy.ops.wm.open_mainfile(filepath=str(input_model),use_scripts=False)
    rig=bpy.data.objects['Crypt_Warden']
    body=bpy.data.objects['AnatomicalSkeleton']
    scene=bpy.context.scene
    armor=[o for o in scene.objects if o.type=='MESH' and o.name.startswith(
           ('Kettle helm','Right pauldron','Madder','Waist belt','Greave'))]
    shields=[o for o in scene.objects if o.type=='MESH' and o.name.startswith('Shield |')
             and any(s in o.name for s in ('body','rim','crossbar','boss','umbo'))]
    swords=[o for o in scene.objects if o.type=='MESH' and o.name.startswith('Sword |')
            and any(s in o.name for s in ('blade','guard','pommel'))]
    body_polys=subsets(body)
    reports={}
    clips = args[args.index('--clips')+1].split(',') if '--clips' in args else NAMES
    assert all(name in NAMES for name in clips)
    for name in clips:
        action=bpy.data.actions[name]
        if '--repair-only' not in args:
            stabilize_arm(rig, action, scene)
        print('STABILIZED', name, flush=True)
        if '--smooth-only' not in args:
            before, residual, maximum = contact_offsets(rig, action, scene, body, armor, shields, swords, body_polys)
            if maximum and '--repair-only' not in args:
                _, residual, extra = contact_offsets(rig, action, scene, body, armor, shields, swords, body_polys)
                maximum += extra
            reports[name]={'frames':round(action.frame_range[1]),'before':before,
                           'after_before_smoothing':residual,'max_shield_hand_offset_m':maximum}
            print('SHIELD',name,reports[name],flush=True)
    set_action(rig,bpy.data.actions['Combat_Stance'])
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(model))
    if reports:
        record = PROOF/('shield-clearance-refinement.json' if '--repair-only' in args else 'shield-clearance.json')
        record.write_text(json.dumps(reports,indent=2)+'\n',encoding='utf-8')


if __name__=='__main__':
    main()
