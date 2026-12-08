"""Sample original actions, inspect equipped surfaces, and verify an exchange copy."""
import json
from pathlib import Path
import sys
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).resolve().parent))
from original_motion import OUT, PROOF, TAKES, set_action


def geometry(rig, step, imported=False):
    scene=bpy.context.scene
    parts=[o for o in scene.objects if o.type=='MESH' and not o.name.startswith('Studio')]
    body=next(o for o in parts if o.name.startswith('AnatomicalSkeleton'))
    groups={'body':[body], 'blade':[o for o in parts if o.name.startswith('Sword |') and
                                   any(s in o.name for s in ('blade','guard','pommel'))],
            'shield':[o for o in parts if o.name.startswith('Shield |') and any(s in o.name for s in ('body','rim','crossbar','boss','umbo'))],
            'armor':[o for o in parts if o.name.startswith(('Madder','Waist belt','Baldric','Kettle helm','Greave','Right pauldron'))]}
    assert all(groups.values()),groups
    topology={}
    offsets={}
    for group,objects in groups.items():
        polys=[]
        owners=[]
        offset=0
        for o in objects:
            offsets[o]=offset
            polys.extend(tuple(i+offset for i in p.vertices) for p in o.data.polygons)
            owners.extend([o.name]*len(o.data.polygons))
            offset+=len(o.data.vertices)
        topology[group]=polys,owners
    body_regions=[]
    for p in body.data.polygons:
        assigned=[body.vertex_groups[max(body.data.vertices[v].groups,key=lambda g:g.weight).group].name
                  for v in p.vertices if body.data.vertices[v].groups]
        body_regions.append(max(assigned,key=assigned.count) if assigned else '')
    arms={side:[topology['body'][0][i] for i,r in enumerate(body_regions) if r.endswith('_'+side) and
                r.startswith(('LowerArm','UpperArm','Hand','Thumb','Index','Middle','Ring','Little'))] for side in ('L','R')}
    graph=bpy.context.evaluated_depsgraph_get()
    report={}
    for name in TAKES:
        action=next(a for a in bpy.data.actions if a.name.split('|')[-1]==name or a.name==name)
        set_action(rig,action)
        start,end=action.frame_range
        intervals=round((end-start)/step)
        collisions={}
        low=99.
        joint_ranges={}
        feet={}
        samples=[]
        sockets={}
        max_socket_drift=0.
        for f in np.linspace(start,end,max(1,intervals)+1):
            scene.frame_set(int(f),subframe=float(f-int(f)))
            world=rig.matrix_world
            pb=rig.pose.bones
            for side,item in [('R','SwordSocket'),('L','ShieldSocket')]:
                local=(world@pb['Hand_'+side].matrix).inverted() @ scene.objects[item].matrix_world
                if side not in sockets:
                    sockets[side]=local.copy()
                max_socket_drift=max(max_socket_drift,(local.translation-sockets[side].translation).length)
                for label,a,b,c in [('knee','UpperLeg','LowerLeg','Foot'),('elbow','UpperArm','LowerArm','Hand')]:
                    x,y,z=[pb[p+'_'+side].head for p in (a,b,c)]
                    ang=np.degrees((y-x).angle(z-y))
                    rng=joint_ranges.setdefault(label+'_'+side,[180,0])
                    rng[:]=min(rng[0],ang),max(rng[1],ang)
                if name in ('Walk','Run'):
                    p=((f-start)/(end-start)+(.5 if side=='R' else 0))%1
                    if p < (.42 if name=='Run' else .60):
                        stance=.42 if name=='Run' else .60
                        heel=p/stance<(.23 if name=='Run' else .20)
                        foot='Foot_'+side
                        offset=Vector((0,.046,-.086)) if heel else Vector((.051 if side=='L' else -.051,-.183 if name=='Run' else -.130,-.085 if name=='Run' else -.086))
                        local=rig.data.bones[foot].matrix_local.to_quaternion().inverted()@offset
                        toe=world@(pb[foot].matrix@local)
                        toe.y -= (2.55 if name=='Run' else 1.29)*(f-start)/60
                        feet.setdefault((side,heel,int(((f-start)/(end-start)+(.5 if side=='R' else 0))+1e-6)),[]).append(tuple(toe))
            trees={}
            for group,objects in groups.items():
                points=[]
                for o in objects:
                    ev=o.evaluated_get(graph)
                    xyz=np.empty(len(ev.data.vertices)*3,np.float32)
                    ev.data.vertices.foreach_get('co',xyz)
                    mat=np.array(ev.matrix_world)
                    points.append(xyz.reshape(-1,3)@mat[:3,:3].T+mat[:3,3])
                xyz=np.concatenate(points)
                low=min(low,float(xyz[:,2].min()))
                coords=xyz.tolist()
                trees[group]=BVHTree.FromPolygons(coords,topology[group][0])
                if group=='body':
                    for side,polys in arms.items():
                        trees[side]=BVHTree.FromPolygons(coords,polys)
            for a,b in [('blade','shield'),('blade','armor'),('shield','armor'),('blade','body'),('shield','body'),('L','R')]:
                hits=trees[a].overlap(trees[b])
                if hits:
                    regions=set()
                    for i,j in hits:
                        if b=='body':
                            part=body_regions[j]
                            # Pommel touching curled sword fingers belongs to the mounted grip.
                            if 'pommel' in topology[a][1][i] and part.endswith('_R') and part.startswith(('Hand','Thumb','Index','Middle','Ring','Little')):
                                continue
                            regions.add(part)
                        elif b=='armor':
                            regions.add(topology[b][1][j])
                        else:
                            regions.add(b)
                    for region in regions:
                        collisions.setdefault(a+' / '+region,[]).append(round(float(f),2))
            if len(samples)==0 or f==end or abs(f-(start+end)/2)<=.5*step:
                samples.append([round(float(f),2),[list(world@pb[n].head) for n in ('Hips','Head','Hand_R','Hand_L','Foot_R','Foot_L')]])
        drifts=[float(np.ptp(np.array(v),axis=0)[:2].dot(np.ptp(np.array(v),axis=0)[:2])**.5) for v in feet.values() if len(v)>1]
        report[name]=dict(samples=intervals+1, minimum_z_m=round(low,4),stance_drift_m=round(max(drifts,default=0),4),
                          joint_ranges_deg={k:[round(float(a),1) for a in v] for k,v in joint_ranges.items()},
                          sockets_m=max_socket_drift,collisions=collisions,poses=samples)
        print(name,round(low,3),{k:(min(v),max(v)) for k,v in collisions.items()},flush=True)
    (PROOF/('import-geometry.json' if imported else 'geometry.json')).write_text(json.dumps(report,indent=2))


def export():
    scene=bpy.context.scene
    rig=scene.objects['Crypt_Warden']
    bpy.ops.object.select_all(action='DESELECT')
    for o in scene.objects:
        if o==rig or o.parent:
            o.select_set(True)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.export_scene.fbx(filepath=str(OUT.with_suffix('.fbx')),use_selection=True,
                             object_types={'ARMATURE','MESH','EMPTY'},add_leaf_bones=False,axis_forward='-Z',axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL',bake_anim=True,bake_anim_use_nla_strips=False,
                             bake_anim_use_all_actions=True,bake_anim_simplify_factor=0,use_triangles=True,path_mode='COPY',embed_textures=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps=60
    bpy.ops.import_scene.fbx(filepath=str(OUT.with_suffix('.fbx')),use_image_search=False)
    arm=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE')
    actions={a.name.split('|')[-1]:list(a.frame_range) for a in bpy.data.actions}
    assert set(actions)==set(TAKES),list(actions)
    for name,(start,end) in actions.items():
        assert abs(end-start-round(60*TAKES[name]))<.01,(name,start,end)
    assert len(arm.data.bones)==50
    print('FBX: 50 bones;',len(actions),'original actions',flush=True)
    return arm


bpy.ops.wm.open_mainfile(filepath=str(OUT.with_suffix('.blend')),use_scripts=False)
rig=bpy.context.scene.objects['Crypt_Warden']
if '--export' in sys.argv:
    rig=export()
geometry(rig,float(sys.argv[-1]),'--export' in sys.argv)
