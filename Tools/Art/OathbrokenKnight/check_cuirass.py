"""Audit actual arm skin against the fitted torso plates, in chest-local space."""
import sys
from pathlib import Path
from collections import Counter
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree
from mathutils import Vector

root=Path.cwd()
asset=root/'SourceArt/Original/OathbrokenKnight/OathbrokenKnight-Motion'
if 'combos' in sys.argv:asset=asset.with_name('OathbrokenKnight-Combos')
if 'onehand' in sys.argv:asset=asset.with_name('OathbrokenKnight-OneHand')
if 'glb' in sys.argv:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(asset.with_suffix('.glb')))
else:
    bpy.ops.wm.open_mainfile(filepath=str(asset.with_suffix('.blend')),use_scripts=False)
scene=bpy.context.scene
rig=next(o for o in scene.objects if o.type=='ARMATURE')
skin=scene.objects['AnatomicalSkeleton']
for track in rig.animation_data.nla_tracks:track.mute=True
actions=list(bpy.data.actions)
assert len(actions)==(2 if ('combos' in sys.argv or 'onehand' in sys.argv) else 6)
rig.animation_data.action=actions[0]
scene.frame_set(1)
bpy.context.view_layer.update()
def coordinates(obj,world):
    ev=obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    verts=np.empty(len(ev.data.vertices)*3,np.float32);ev.data.vertices.foreach_get('co',verts)
    matrix=np.asarray(world@ev.matrix_world)
    return verts.reshape(-1,3)@matrix[:3,:3].T+matrix[:3,3]
def chest_inverse():
    return (rig.matrix_world@rig.pose.bones['Chest'].matrix).inverted()
base=chest_inverse()
plates=[o for o in scene.objects if o.type=='MESH' and o.name.startswith(('Breastplate |','Cuirass |','Culet | dark','Gorget | turned'))]
vertices=[];polygons=[]
for ob in plates:
    ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get());offset=len(vertices)
    vertices.extend(coordinates(ob,base))
    polygons.extend(tuple(offset+i for i in f.vertices) for f in ev.data.polygons)
assert len(plates)>=8 and polygons
armor=BVHTree.FromPolygons(vertices,polygons)
lining=next(o for o in plates if o.name.startswith('Culet | dark'))
evaluated=lining.evaluated_get(bpy.context.evaluated_depsgraph_get())
interior=BVHTree.FromPolygons(coordinates(lining,base),[tuple(f.vertices) for f in evaluated.data.polygons])
ray=Vector((.97,.19,.11)).normalized()
def inside_torso(point):
    count=0
    while count<10:
        hit=interior.ray_cast(point,ray)[0]
        if hit is None:break
        count+=1;point=hit+ray*.00001
    return count%2==1

part={}
for v in skin.data.vertices:
    if not v.groups:continue
    g=max(v.groups,key=lambda a:a.weight)
    name=skin.vertex_groups[g.group].name
    if name.startswith(('UpperArm','LowerArm','Hand','Index','Middle','Ring','Little','Thumb')):part[v.index]=name
included=sorted(part)
lookup={n:j for j,n in enumerate(included)}
faces=[];labels=[]
for f in skin.data.polygons:
    ids=list(f.vertices)
    if all(i in part for i in ids):
        faces.append(tuple(lookup[i] for i in ids));labels.append(part[ids[0]])
assert set(('Hand_L','Hand_R','UpperArm_L','UpperArm_R','LowerArm_L','LowerArm_R')).issubset(labels)
sampled_bones=sorted(set(labels))
step=1 if 'quick' in sys.argv else .25
failed=False
for action in actions:
    rig.animation_data.action=action
    if action.slots:rig.animation_data.action_slot=action.slots[0]
    hits=Counter();by_part={}
    for time in np.arange(action.frame_range[0],action.frame_range[1]+.001,step):
        scene.frame_set(int(time),subframe=float(time%1))
        xyz=coordinates(skin,chest_inverse())[included]
        arms=BVHTree.FromPolygons(xyz,faces)
        overlap=arms.overlap(armor)
        touched={labels[i] for i,j in overlap}
        to_chest=chest_inverse()@rig.matrix_world
        for name in sampled_bones:
            bone=rig.pose.bones[name]
            if inside_torso(to_chest@((bone.head+bone.tail)*.5)):touched.add(name)
        for label in touched:
            hits[label]+=1;by_part.setdefault(label,[]).append(time)
    print('ARMOR',action.name,'poses',round((action.frame_range[1]-action.frame_range[0])/step)+1,dict(hits),flush=True)
    for label,t in by_part.items():
        ranges=np.split(t,np.nonzero(np.diff(t)>step+.001)[0]+1)
        print(' RANGE',label,[(float(a[0]),float(a[-1])) for a in ranges],flush=True)
    failed|=bool(hits)
if failed and 'quick' not in sys.argv:raise RuntimeError('Arm skin crosses the cuirass')

