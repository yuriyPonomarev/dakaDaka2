"""Verify the actions after importing each exchange file in an empty Blender session."""
from pathlib import Path
import bpy,sys,json,numpy as np
root=Path(__file__).resolve().parent
cache=root.parents[3]/'Logs/acceptance/bone-break-1222'/sys.argv[-1]
dur={'Idle':60,'Run':32,'Spin':82,'Diagonal':70,'Overhead':101,'DashThrust':50,'Death':72}
for ext in ['fbx','glb']:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    file=str(root/('IronExecutioner_Motion.'+ext))
    sc=bpy.context.scene
    sc.render.fps=60
    if ext=='fbx':bpy.ops.import_scene.fbx(filepath=file,anim_offset=0)
    else:bpy.ops.import_scene.gltf(filepath=file,disable_bone_shape=True)
    mesh,=[o for o in sc.objects if o.type=='MESH']
    arm,=[o for o in sc.objects if o.type=='ARMATURE']
    assert len(arm.data.bones)==80
    for t in arm.animation_data.nla_tracks:t.mute=True
    report={}
    for act in bpy.data.actions:
        n=next(n for n in dur if n in act.name)
        arm.animation_data.action=act
        arm.animation_data.action_slot=act.slots[0]
        lo,hi=act.frame_range
        source=np.load(cache/('IronExecutioner'+('' if n=='Death' else '-'+n)+'.npz'))
        expected=source['v']
        assert abs(hi-lo-2*dur[n])<.01,(act.name,lo,hi)
        residual=0;worst=0;diff=0
        for f,ref in enumerate(expected):
            sc.frame_set(round(lo)+f)
            obj=mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
            pts=np.empty(len(obj.data.vertices)*3,np.float32)
            obj.data.vertices.foreach_get('co',pts)
            mat=np.array(obj.matrix_world)
            v=pts.reshape(-1,3)@mat[:3,:3].T+mat[:3,3]
            # GLB splits face normals. Compare sorted triangle corners, identical multiplicity.
            if not f:
                obj.data.calc_loop_triangles()
                idx=np.array([t.vertices[:] for t in obj.data.loop_triangles]).ravel()
                orig=source['tri'].ravel()
                assert len(idx)==len(orig)
            e=abs(np.sort(v[idx],axis=0)-np.sort(ref[orig],axis=0)).max()
            diff=max(diff,float(e))
            if e>residual:residual=float(e);worst=f
        report[n]=dict(length=hi-lo,worst=worst,maxCoordinateDistributionError=diff)
    assert set(report)==set(dur)
    assert all(r['maxCoordinateDistributionError']<.001 for r in report.values()),report
    print(ext,report)
    (cache/('IronExecutioner-'+ext+'-roundtrip.json')).write_text(json.dumps(report,indent=2))



