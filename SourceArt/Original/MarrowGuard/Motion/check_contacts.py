"""Repeat weapon/body overlap tests after round trip, including the extra 60 Hz samples."""
from pathlib import Path
import bpy,sys,json,numpy as np
from mathutils.bvhtree import BVHTree
root=Path(__file__).resolve().parent
cache=root.parents[3]/'Logs/acceptance/marrow-motion-1221'/sys.argv[-1]
source=(root/'inspect_motion.py').read_text()
for ext in ('fbx','glb'):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    file=str(root/('MarrowGuard_Motion.'+ext))
    sc=bpy.context.scene
    sc.render.fps=60
    if ext=='fbx':bpy.ops.import_scene.fbx(filepath=file,anim_offset=0)
    else:bpy.ops.import_scene.gltf(filepath=file,disable_bone_shape=True)
    ob,=[o for o in sc.objects if o.type=='MESH']
    arm,=[o for o in sc.objects if o.type=='ARMATURE']
    for t in arm.animation_data.nla_tracks:t.mute=True
    exec(source[:source.index('summary={}')])
    assert all(len(sub[k])>0 for k in set(sum([list(p) for p in pairs],[])))
    report={}
    for act in bpy.data.actions:
        arm.animation_data.action=act
        arm.animation_data.action_slot=act.slots[0]
        lo,hi=map(round,act.frame_range)
        minimum=10
        hits={}
        for f in range(lo,hi+1):
            sc.frame_set(f)
            obj=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
            pts=np.empty(len(obj.data.vertices)*3,np.float32)
            obj.data.vertices.foreach_get('co',pts)
            mat=np.array(obj.matrix_world)
            v=pts.reshape(-1,3)@mat[:3,:3].T+mat[:3,3]
            minimum=min(minimum,float(v[:,2].min()))
            trees={}
            for k in set(sum([list(p) for p in pairs],[])):
                if f==lo:
                    ids,inv=np.unique(sub[k],return_inverse=True)
                    sub['local'+k]=(ids,inv.reshape(-1,3).tolist())
                ids,tris=sub['local'+k]
                trees[k]=BVHTree.FromPolygons(v[ids].tolist(),tris,all_triangles=True)
            for l,r in pairs:
                if trees[l].overlap(trees[r]):hits.setdefault(l+'/'+r,[]).append(f)
        report[act.name]=dict(minimum=minimum,frames=hi-lo+1,hits=hits)
        print(ext,act.name,minimum,{k:len(v) for k,v in hits.items()},flush=True)
    (cache/(ext+'-contacts.json')).write_text(json.dumps(report,indent=2))
