"""Independently load each export, preserve original split normals, compare world geometry."""
import sys,json,bpy,bmesh,numpy as np
from pathlib import Path
src=Path(__file__).resolve().parent
proof=src.parents[2]/'Logs/acceptance/iron-executioner-1221'
summary={}
for ext in ['blend','fbx','glb']:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    file=str(src/('IronExecutioner.'+ext))
    if ext=='blend':bpy.ops.wm.open_mainfile(filepath=file)
    elif ext=='fbx':bpy.ops.import_scene.fbx(filepath=file)
    else:bpy.ops.import_scene.gltf(filepath=file,disable_bone_shape=True)
    mesh,=[o for o in bpy.context.scene.objects if o.type=='MESH']
    arm,=[o for o in bpy.context.scene.objects if o.type=='ARMATURE']
    assert len(arm.data.bones)==52
    for s,side in [(-1,'_R'),(1,'_L')]:
        group=mesh.vertex_groups['LowerLeg'+side].index
        pts=[mesh.matrix_world@v.co for v in mesh.data.vertices if any(g.group==group and g.weight>.5 for g in v.groups)]
        assert pts and min(s*v.x for v in pts)>.1,(ext,side)
        assert any(abs(v.x-s*.272)<.042 and v.y<-.137 and .335<v.z<.475 for v in pts)
    obj=mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
    m=obj.data
    xyz=np.array([obj.matrix_world@v.co for v in m.vertices])
    faces=np.array([p.vertices[:] for p in m.polygons])
    uv=np.array([t.vector[:] for t in m.uv_layers.active.uv])
    if ext=='glb':np.savez(proof/'orbit.npz',xyz=xyz,tri=faces,uv=uv)
    corners=np.sort(xyz[faces.flatten()],axis=0)
    if ext=='blend':base=corners
    err=abs(base-corners).max()
    bm=bmesh.new();bm.from_mesh(m)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.000001)
    edges=sum(not e.is_manifold for e in bm.edges)
    bm.free()
    names=[n.image.name for n in m.materials[0].node_tree.nodes if n.type=='TEX_IMAGE' and n.image]
    summary[ext]=dict(tris=len(faces),bounds=np.ptp(xyz,axis=0).tolist(),lowest=xyz.min(axis=0)[2],highest=xyz.max(axis=0)[2],error_m=err,open_after_weld=edges,images=names)
    print(summary[ext],flush=True)
    assert err<.000005 and not edges and len(faces)==14084 and (ext=='fbx' or len(names)>=2)
(proof/'exports.json').write_text(json.dumps(summary,indent=2,default=float))

