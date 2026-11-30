"""Check the entire greatsword against the head in both clips and upper armor during the H-to-V transition."""
from pathlib import Path
import sys
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree
from mathutils import Vector

stem=Path.cwd()/'SourceArt/Original/OathbrokenKnight/OathbrokenKnight-OneHand'
if 'glb' in sys.argv:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(stem.with_suffix('.glb')))
else:
    bpy.ops.wm.open_mainfile(filepath=str(stem.with_suffix('.blend')),use_scripts=False)
scene=bpy.context.scene
rig=next(o for o in scene.objects if o.type=='ARMATURE')
skin=scene.objects['AnatomicalSkeleton']
for track in rig.animation_data.nla_tracks:track.mute=True
def bone(name):return rig.matrix_world@rig.pose.bones[name].matrix
def vertices(ob,space):
    ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    a=np.empty(len(ev.data.vertices)*3,np.float32);ev.data.vertices.foreach_get('co',a)
    m=np.asarray(space@ev.matrix_world)
    return a.reshape(-1,3)@m[:3,:3].T+m[:3,3]
def rigid(prefix,bone_name):
    local=[];faces=[];labels=[]
    space=bone(bone_name).inverted()
    for ob in scene.objects:
        if ob.type!='MESH' or not ob.name.startswith(prefix):continue
        ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
        xyz=vertices(ob,space);start=len(local)
        polys=[tuple(start+i for i in p.vertices) for p in ev.data.polygons]
        local.extend(xyz);faces.extend(polys);labels.extend([ob.name]*len(polys))
    assert faces,prefix
    return np.array(local),faces,labels
scene.frame_set(1)
steel,weapon_faces,weapon_labels=rigid('Greatsword |','SwordSocket')
helm,helm_faces,helm_labels=rigid(('Helm |','Helmet |','Visor |'),'Head')
armor=BVHTree.FromPolygons(helm,helm_faces)
head_groups={g.index for g in skin.vertex_groups if g.name in ('Head','Jaw')}
ids=[v.index for v in skin.data.vertices if any(g.group in head_groups and g.weight>.4 for g in v.groups)]
lookup={v:i for i,v in enumerate(ids)}
skull_faces=[tuple(lookup[i] for i in p.vertices) for p in skin.data.polygons if all(i in lookup for i in p.vertices)]
assert skull_faces and len(bpy.data.actions)==2
# Cover every rigid sword part with a line of overlapping bounding balls.
# Their radii include the sample spacing and the full radial span of the mesh.
ball_centres=[];ball_radii=[]
for label in sorted(set(weapon_labels)):
    verts=sorted({i for f,n in zip(weapon_faces,weapon_labels) if n==label for i in f})
    local=steel[verts];mean=local.mean(axis=0)
    axis=np.linalg.svd(local-mean,full_matrices=False)[2][0]
    dist=(local-mean)@axis
    radius=np.linalg.norm(local-mean-dist[:,None]*axis,axis=1).max()
    span=np.linspace(dist.min(),dist.max(),max(2,int(np.ceil(np.ptp(dist)/.015))+1))
    ball_centres.extend(mean+span[:,None]*axis)
    ball_radii.extend([np.hypot(radius,(span[1]-span[0])*.5)]*len(span))
ball_centres=np.asarray(ball_centres);ball_radii=np.asarray(ball_radii)
blade_ids=sorted({i for face,label in zip(weapon_faces,weapon_labels) if 'ridged double-edged blade' in label for i in face})

failed=False
torso,torso_faces,torso_names=rigid(('Gorget |','Breastplate |','Cuirass |'),'Chest')
chest_armor=BVHTree.FromPolygons(torso,torso_faces)
neck_ids=[v.index for v in skin.data.vertices if any(g.group==skin.vertex_groups['Neck'].index and g.weight>.4 for g in v.groups)]
neck_lookup={v:i for i,v in enumerate(neck_ids)}
neck_faces=[tuple(neck_lookup[i] for i in p.vertices) for p in skin.data.polygons if all(i in neck_lookup for i in p.vertices)]
for action in bpy.data.actions:
    rig.animation_data.action=action
    if action.slots:rig.animation_data.action_slot=action.slots[0]
    start,end=action.frame_range
    times=np.arange(0,round(end-start)*8+1)/8+start
    hits={};clearances=[];screen=[]
    for f in times:
        scene.frame_set(int(f),subframe=f%1)
        head=bone('Head').inverted()
        m=np.asarray(head@bone('SwordSocket'))
        xyz=steel@m[:3,:3].T+m[:3,3]
        sword=BVHTree.FromPolygons(xyz,weapon_faces)
        skull_xyz=vertices(skin,head)[ids]
        skull=BVHTree.FromPolygons(skull_xyz,skull_faces)
        frame=f-start+1
        if ('Horizontal to Vertical' in action.name and 15<=frame<=61) or ('Vertical to Horizontal' in action.name and 29<=frame<=111):
            chest=bone('Chest').inverted()
            sm=np.asarray(chest@bone('SwordSocket'))
            sword_chest=BVHTree.FromPolygons(steel@sm[:3,:3].T+sm[:3,3],weapon_faces)
            for k,h in sword_chest.overlap(chest_armor):
                hits.setdefault((weapon_labels[k],torso_names[h]),set()).add(round(frame,3))
            if neck_faces:
                neck=BVHTree.FromPolygons(vertices(skin,head)[neck_ids],neck_faces)
                for k,h in sword.overlap(neck):
                    hits.setdefault((weapon_labels[k],'neck'),set()).add(round(frame,3))
            centres=ball_centres@m[:3,:3].T+m[:3,3]
            distances=[min(armor.find_nearest(v)[3],skull.find_nearest(v)[3]) for v in centres]
            clearance=np.min(np.asarray(distances)-ball_radii)
            clearances.append((clearance,frame))
            blade=xyz[blade_ids]
            long_axis=np.linalg.svd(blade-blade.mean(axis=0),full_matrices=False)[2][0]
            along=blade@long_axis
            line_a=blade[along<along.min()+.002].mean(axis=0)
            line_b=blade[along>along.max()-.002].mean(axis=0)
            eye=(head.to_3x3()@Vector((-1,-.40,.20))).normalized()
            depths=[]
            for u in np.linspace(0,1,65):
                v=Vector(line_a+(line_b-line_a)*u)
                hit=armor.ray_cast(v+eye*4,-eye)[0]
                if hit is not None:depths.append((v-hit).dot(eye))
            if depths:screen.append((len(depths),frame,min(depths),max(depths)))

        for k,h in sword.overlap(armor):
            hits.setdefault((weapon_labels[k],helm_labels[h]),set()).add(round(f-start+1,3))
        for k,h in sword.overlap(skull):
            hits.setdefault((weapon_labels[k],'skull/jaw'),set()).add(round(f-start+1,3))
    print('SWORD',action.name,'samples',len(times),'colliding samples',len(set().union(*hits.values())),flush=True)
    if clearances:
        print('Distance lower bound, m/frame',min(clearances),flush=True)
        for lo,hi in (((15,28),(29,39),(40,51),(52,61)) if 'Horizontal to Vertical' in action.name else ((29,44),(45,56),(57,73),(74,111))):
            print('Interval',lo,hi,'clearance',min((v,f) for v,f in clearances if lo<=f<=hi),
                  'projection',sorted((r for r in screen if lo<=r[1]<=hi),reverse=True)[:2],flush=True)
    for pair,frames in hits.items():
        ranges=np.split(sorted(frames),np.where(np.diff(sorted(frames))>.126)[0]+1)
        print(' ',*pair,[(float(r[0]),float(r[-1])) for r in ranges],flush=True)
    failed|=bool(hits)
if failed:raise RuntimeError('Sword intersects the character')
