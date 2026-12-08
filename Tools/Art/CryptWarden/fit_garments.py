"""Bake fitted pauldron and cloth adjustments without changing the mesh topology."""
from collections import defaultdict
import json
from pathlib import Path
import sys

import bpy
import numpy as np
from mathutils import Quaternion, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0,str(Path(__file__).resolve().parent))
from animate import ASSETS, NAMES, PROOF, set_action

V=Vector
IDENTITY=Quaternion()
UP=V((0,0,1))
LEFT=V((1,0,0))
FRONT=V((0,-1,0))
STEP=4

def sections(scene):
    result=defaultdict(list)
    for obj in scene.objects:
        name=obj.name
        if obj.type!='MESH':
            continue
        if name.startswith('Right pauldron |'):
            result['Pauldron'].append(obj)
        elif name.startswith('Madder tabard |'):
            for marker,label in (('torn front','Front'),('torn right','Right'),('split back','Back')):
                if marker in name:
                    result[label].append(obj)
        elif name.startswith('Madder surcoat | tucked'):
            result['Surcoat'].append(obj)
        elif name.startswith('Baldric | continuous'):
            result['Baldric'].append(obj)
        elif name.startswith('Waist belt | punched and pointed'):
            result['BeltEnd'].append(obj)
        elif name.startswith('Greave L'):
            result['GreaveL'].append(obj)
        elif name.startswith('Greave R'):
            result['GreaveR'].append(obj)
        elif name.startswith('Kettle helm |'):
            result['Helmet'].append(obj)
    return result

def attach_helpers(rig, parts):
    parent_list=defaultdict(set)
    for key,meshes in parts.items():
        for obj in meshes:
            if obj.parent_type=='BONE':
                parent_list[key].add(obj.parent_bone)
            else:
                parent_list[key].update(group.name for group in obj.vertex_groups)
    helpers={key:{parent:'Fit_'+key+'_'+parent for parent in sorted(parents)}
             for key,parents in parent_list.items()}
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active=rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    for key,items in helpers.items():
        for parent,name in items.items():
            base=rig.data.edit_bones[parent]
            bone=rig.data.edit_bones.new(name)
            bone.head=base.head
            bone.tail=base.tail
            bone.roll=base.roll
            bone.parent=base
            bone.use_deform=any(obj.parent_type!='BONE' for obj in parts[key])
    bpy.ops.object.mode_set(mode='OBJECT')
    for key,meshes in parts.items():
        for obj in meshes:
            if obj.parent_type=='BONE':
                obj.parent_bone=helpers[key][obj.parent_bone]
            else:
                for group in obj.vertex_groups:
                    group.name=helpers[key][group.name]
    for items in helpers.values():
        for name in items.values():
            rig.pose.bones[name].rotation_mode='QUATERNION'
    bpy.context.view_layer.update()
    return helpers

def geometry(objects, graph):
    vertices,faces=[],[]
    offset=0
    for obj in objects:
        evaluated=obj.evaluated_get(graph)
        data=evaluated.data
        v=np.empty(len(data.vertices)*3,np.float32)
        data.vertices.foreach_get('co',v)
        m=np.array(evaluated.matrix_world)
        vertices.append(v.reshape(-1,3)@m[:3,:3].T+m[:3,3])
        faces.extend(tuple(offset+i for i in p.vertices) for p in data.polygons)
        offset+=len(data.vertices)
    return np.concatenate(vertices),faces

def tree(points,faces):
    return BVHTree.FromPolygons(points.tolist(),faces)

def count(coords,faces,body,shield):
    surface=tree(coords,faces)
    return len(surface.overlap(body)) + (len(surface.overlap(shield)) if shield is not None else 0)

def motions_for_part(key,right,front,up,direction):
    if key=='Surcoat':
        return (front,(front+right*.35).normalized(),(front-right*.45).normalized(),
                (front-up*.52).normalized(),-right)
    if key=='Baldric':
        return ((front+up*.63).normalized(),(front+up+right*.22).normalized(),up,front,
                (up-front*.28).normalized())
    if key in ('Front','Back','Right'):
        return (direction,(direction+right*.53).normalized(),(direction-right*.53).normalized(),
                (direction-up*.55).normalized())
    if key=='BeltEnd':
        return (front,(front-right*.24).normalized(),right,-right)
    if key=='Helmet':
        return (up,(up+front*.30).normalized(),(up-front*.30).normalized())
    return (front,-front,right,-right,(direction+up*.45).normalized())

def fit_part(key,points,faces,body,shield,right,front,up,hip,shoulder,armor_rot,prior):
    original=count(points,faces,body,shield)
    if original==0 and key!='Pauldron':
        return V(),IDENTITY,original,original
    location=V(points.mean(axis=0))-hip
    direction=location-up*location.dot(up)
    direction=direction.normalized() if direction.length>.018 else front
    if key=='Pauldron':
        candidates=(IDENTITY,IDENTITY.slerp(armor_rot,.48),IDENTITY.slerp(armor_rot,.78),armor_rot)
        axes=(right,(right+up*.48).normalized(),(right+front*.38).normalized(),
              (right-front*.38).normalized(),up)
        distances=(.018,.037,.058,.084,.113)
        angles=[(q,np.asarray(q.to_matrix())) for q in candidates]
        pivot=np.array(shoulder)
        best=None
        for q,rotation in angles:
            geometry=(points-pivot)@rotation.T+pivot
            displacements=[V(),prior]
            displacements.extend(axis*d for d in distances for axis in axes)
            for offset in displacements:
                style=offset.length*340+.19*abs(q.angle)*18+(offset-prior).length*36
                if best is not None and style>=best[0]:
                    continue
                hits=count(geometry+np.array(offset),faces,body,shield)
                score=hits+style
                if best is None or score<best[0]:
                    best=(score,offset.copy(),q.copy(),hits)
        return best[1],best[2],original,best[3]
    axes=motions_for_part(key,right,front,up,direction)
    maximum=.125 if key in ('Front','Back','Right') else .078
    distances=np.linspace(.014,maximum,6)
    best=(float(original),(V()),original)
    for move in [prior]+[axis*distance for distance in distances for axis in axes]:
        style=move.length*220+(move-prior).length*32
        if style>=best[0]:
            continue
        hits=count(points+np.array(move),faces,body,shield)
        score=hits+style
        if score<best[0]:
            best=(score,move.copy(),hits)
    return best[1],IDENTITY,original,best[2]

def bake(action,rig,controls,frames):
    slot=action.slots[0]
    bag=action.layers[0].strips[0].channelbag(slot)
    for (bone,kind),series in controls.items():
        path=rig.pose.bones[bone].path_from_id(kind)
        if kind=='rotation_quaternion':
            for i in range(1,len(series)):
                series[i].make_compatible(series[i-1])
        for i,data in enumerate(zip(*series)):
            curve=bag.fcurves.new(path,index=i,group_name=bone)
            curve.keyframe_points.add(len(frames))
            values=np.column_stack((frames,data)).astype(np.float32)
            curve.keyframe_points.foreach_set('co',values.ravel())
            for key in curve.keyframe_points:
                key.interpolation='LINEAR'
            curve.update()

def main():
    path=ASSETS/'CryptWarden-Animated.blend'
    bpy.ops.wm.open_mainfile(filepath=str(path),use_scripts=False)
    scene=bpy.context.scene
    rig=bpy.data.objects['Crypt_Warden']
    body=bpy.data.objects['AnatomicalSkeleton']
    assert len(rig.data.bones)==50
    set_action(rig,bpy.data.actions['Warden_Reference_Pose'])
    # Pose in which the equipment was authored against the body.
    joint=lambda k: rig.matrix_world@rig.pose.bones[k].matrix
    shoulder_reference=joint('Chest').to_quaternion().inverted()@joint('UpperArm_R').to_quaternion()
    groups=sections(scene)
    helpers=attach_helpers(rig,groups)
    chest_rest=rig.data.bones['Chest'].matrix_local.to_quaternion().inverted()
    shield_parts=[obj for obj in scene.objects if obj.type=='MESH' and obj.name.startswith('Shield |')
                  and any(k in obj.name for k in ('body','rim','crossbar','boss','umbo'))]
    controls_flat=[bone for items in helpers.values() for bone in items.values()]
    for name in ('Warden_Reference_Pose','Warden_Guard_Pose'):
        action=bpy.data.actions[name]
        neutral={(bone,'location'):[V(),V()] for bone in controls_flat}
        for bone in helpers['Pauldron'].values():
            neutral[(bone,'rotation_quaternion')]=[IDENTITY.copy(),IDENTITY.copy()]
        bake(action,rig,neutral,[1,2])
    stats={}
    for name in NAMES:
        action=bpy.data.actions[name]
        set_action(rig,action)
        for bone in controls_flat:
            rig.pose.bones[bone].location=V()
            rig.pose.bones[bone].rotation_quaternion=IDENTITY
        bpy.context.view_layer.update()
        last=round(action.frame_range[1])
        frames=sorted(set(range(1,last+1,STEP))|{last})
        offsets=defaultdict(list)
        samples=defaultdict(list)
        raw_parents=[]
        for frame in frames:
            scene.frame_set(frame)
            graph=bpy.context.evaluated_depsgraph_get()
            body_bvh=tree(*geometry([body],graph))
            shield_bvh=tree(*geometry(shield_parts,graph))
            chest=joint('Chest').to_quaternion()
            shoulder_pose=joint('UpperArm_R')
            shoulder=shoulder_pose.translation
            roll=chest@chest_rest
            right,front,up=(roll@p for p in (-LEFT,FRONT,UP))
            hip=joint('Hips').translation
            armor=chest@shoulder_reference@shoulder_pose.to_quaternion().inverted()
            parents={parent:joint(parent) for items in helpers.values() for parent in items}
            for key,meshes in groups.items():
                points,faces=geometry(meshes,graph)
                previous=offsets[key][-1][0] if offsets[key] else V()
                shift,rotation,initial,residual=fit_part(key,points,faces,body_bvh,
                    shield_bvh if key not in ('Baldric','Helmet') else None,
                    right,front,up,hip,shoulder,armor,previous)
                offsets[key].append((shift,rotation))
                samples[key].append((initial,residual))
            raw_parents.append(parents)
        controls=defaultdict(list)
        for i,parents in enumerate(raw_parents):
            for key,items in helpers.items():
                shift,rotation=offsets[key][i]
                for parent,bone in items.items():
                    matrix=parents[parent]
                    controls[(bone,'location')].append(matrix.to_3x3().inverted()@shift)
                    if key=='Pauldron':
                        q=matrix.to_quaternion()
                        controls[(bone,'rotation_quaternion')].append(q.inverted()@rotation@q)
        bake(action,rig,controls,frames)
        stats[name]={key:{'samples':len(items),'before':sum(a>0 for a,b in items),
                         'after':sum(b>0 for a,b in items),
                         'max_offset_m':round(max(p.length for p,q in offsets[key]),4)}
                     for key,items in samples.items()}
        residual={key:item['after'] for key,item in stats[name].items() if item['after']}
        print('ARMOR',name,'remaining sampled contacts',residual,flush=True)
    set_action(rig,bpy.data.actions['Combat_Stance'])
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(path))
    (PROOF/'armor-fitting.json').write_text(json.dumps({'fitting_stride':STEP,'bones':len(rig.data.bones),
                              'helper_bones':sum(map(len,helpers.values())),'clips':stats},indent=2)+'\n',encoding='utf-8')

if __name__=='__main__':
    main()
