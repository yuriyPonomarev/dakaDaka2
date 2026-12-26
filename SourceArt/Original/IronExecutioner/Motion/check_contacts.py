"""Repeat weapon/body overlap tests after round trip, including the extra 60 Hz samples."""
from pathlib import Path
import bpy,sys,json,numpy as np
from mathutils.bvhtree import BVHTree
root=Path(__file__).resolve().parent
cache=root.parents[3]/'Logs/acceptance/executioner-motion-1222'/sys.argv[-1]
source=(root/'inspect_motion.py').read_text()
for ext in ('fbx','glb'):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    file=str(root/('IronExecutioner_Motion.'+ext))
    sc=bpy.context.scene
    sc.render.fps=60
    if ext=='fbx':bpy.ops.import_scene.fbx(filepath=file,anim_offset=0)
    else:bpy.ops.import_scene.gltf(filepath=file,disable_bone_shape=True)
    ob,=[o for o in sc.objects if o.type=='MESH']
    arm,=[o for o in sc.objects if o.type=='ARMATURE']
    for t in arm.animation_data.nla_tracks:t.mute=True
    exec(source[:source.index('summary={}')])
    # Each knee cup should stay seated on both neighbouring pieces as the leg flexes.
    links=[]
    for side in ('_R','_L'):
        key='Poleyn'+side
        sub[key]=tri[np.all(np.isin(tri,vertex_set(key)),axis=1)].tolist()
        links.extend((key,segment+side) for segment in ('UpperLeg','LowerLeg'))
    assert all(len(sub[k])>0 for k in set(sum([list(p) for p in pairs],[])))
    report={}
    for act in bpy.data.actions:
        arm.animation_data.action=act
        arm.animation_data.action_slot=act.slots[0]
        lo,hi=map(round,act.frame_range)
        minimum=10
        hits={};open_seams={};drift=0;support=[]
        for f in range(lo,hi+1):
            sc.frame_set(f)
            obj=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
            pts=np.empty(len(obj.data.vertices)*3,np.float32)
            obj.data.vertices.foreach_get('co',pts)
            mat=np.array(obj.matrix_world)
            v=pts.reshape(-1,3)@mat[:3,:3].T+mat[:3,3]
            minimum=min(minimum,float(v[:,2].min()))
            if 'DashThrust' in act.name:
                support.append([float(v[regions['Foot'+s],2].min()) for s in ('_R','_L')])
            trees={}
            check_links=links if 'Run' in act.name else []
            for k in set(sum([list(p) for p in pairs+check_links],[])):
                if f==lo:
                    ids,inv=np.unique(sub[k],return_inverse=True)
                    sub['local'+k]=(ids,inv.reshape(-1,3).tolist())
                ids,tris=sub['local'+k]
                trees[k]=BVHTree.FromPolygons(v[ids].tolist(),tris,all_triangles=True)
            for l,r in pairs:
                if trees[l].overlap(trees[r]):hits.setdefault(l+'/'+r,[]).append(f)
            for l,r in check_links:
                if not trees[l].overlap(trees[r]):open_seams.setdefault(l+'/'+r,[]).append(f)
            if check_links:
                pts=v[regions['LowerLeg_R']]
                if f==lo: rest=pts-pts.mean(0)
                now=pts-pts.mean(0)
                u,_,vt=np.linalg.svd(rest.T@now)
                drift=max(drift,float(np.linalg.norm(rest@(u@vt)-now,axis=1).max()*1000))
        if support:
            gap=max(min(z) for z in support[42:])
            (cache/(ext+'-dash-feet.json')).write_text(json.dumps(support))
            print('Maximum recovery clearance',gap)
            assert gap<.0005
        report[act.name]=dict(minimum=minimum,frames=hi-lo+1,hits=hits,open_seams=open_seams,shin_error_mm=drift)
        if 'Run' in act.name:
            print('Greaves',ext,drift,open_seams)
            assert not open_seams and drift<.005,(ext,open_seams,drift)
        print(ext,act.name,minimum,{k:len(v) for k,v in hits.items()},flush=True)
    (cache/(ext+'-contacts.json')).write_text(json.dumps(report,indent=2))
