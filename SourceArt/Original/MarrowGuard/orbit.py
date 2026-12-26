"""Orbit the unmodified GLB import, checking source geometry and its UV/normal splits."""
from pathlib import Path
import bpy,bmesh,json,struct,math
from math import sin,cos,tau,pi
from mathutils import Vector as V
out=Path(__file__).resolve().parent
proof=out.parents[2]/'Logs/acceptance/marrow-1221'
bpy.ops.wm.read_factory_settings(use_empty=True)
with (out/'MarrowGuard.glb').open('rb') as f:
    f.seek(12)
    length,kind=struct.unpack('<II',f.read(8))
    gltf=json.loads(f.read(length))
    assert len(gltf['meshes'])==1 and len(gltf['images'])==2
bpy.ops.import_scene.gltf(filepath=str(out/'MarrowGuard.glb'),disable_bone_shape=True)
sc=bpy.context.scene
ob,=[o for o in sc.objects if o.type=='MESH']
bm=bmesh.new();bm.from_mesh(ob.data)
bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.000001)
report=dict(triangles=len(bm.faces),vertices_after_weld=len(bm.verts),open_after_weld=sum(not e.is_manifold for e in bm.edges),size=list(ob.dimensions))
print(report,flush=True)
(proof/'import.json').write_text(json.dumps(report,indent=2))
assert report['open_after_weld']==0 and abs(ob.dimensions.z-1.841)<.0001
bm.free()
def material(key):
    mat=bpy.data.materials.new(key);mat.use_nodes=True
    return mat,mat.node_tree.nodes.get('Principled BSDF')
mode='orbit'
exec((out/'studio.py').read_text().split("if mode in ('bare','draft'):")[0])
sc.cycles.samples=4
sc.render.resolution_percentage=100
for i in range(120):
    render('orbit/%03d'%i,-.64+tau*i/120,720,960,2.06,.92,.41)
