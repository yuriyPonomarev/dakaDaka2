import numpy as np
mesh=bpy.data.meshes.new('IronExecutioner')
mesh.from_pydata(verts,[],faces)
obj=bpy.data.objects.new('IronExecutioner',mesh)
sc.collection.objects.link(obj)
bpy.context.view_layer.objects.active=obj
obj.select_set(True)
def material(key):
    mat=bpy.data.materials.new(key)
    mat.use_nodes=True
    return mat,mat.node_tree.nodes.get('Principled BSDF')
def rgb(c):return [int(c[i:i+2],16)/255 for i in [0,2,4]]
for key,color in palette.items():
    mat,bs=material(key)
    mat.diffuse_color=bs.inputs['Base Color'].default_value=(*(v**2.2 for v in rgb(color)),1)
    bs.inputs['Metallic'].default_value=.73 if key in ['brass','bright','stud'] else 0
    bs.inputs['Roughness'].default_value=.35 if key in ['brass','bright','stud'] else .74
    mesh.materials.append(mat)
for p,k in zip(mesh.polygons,colors):p.material_index=list(palette).index(k)
bm=bmesh.new();bm.from_mesh(mesh)
bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
bmesh.ops.triangulate(bm,faces=bm.faces[:],quad_method='BEAUTY')
bm.to_mesh(mesh);bm.free();mesh.update()
print(len(mesh.polygons),'triangles',len(verts),'vertices',flush=True)
mode=sys.argv[-1]
exec((out/'inspect.py').read_text())
if mode=='final':
    exec((out/'surface.py').read_text())
exec((out/'studio.py').read_text())
