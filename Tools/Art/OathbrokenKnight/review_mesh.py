"""Render the actual evaluated mesh edges visible to the camera; leave the source file untouched."""
import json
from pathlib import Path
import bpy
from mathutils import Vector
root=Path.cwd()
out=root/'Docs/Art/References/OathbrokenKnight'
bpy.ops.wm.open_mainfile(filepath=str(root/'SourceArt/Original/OathbrokenKnight/OathbrokenKnight.blend'),use_scripts=False,load_ui=False)
sc=bpy.context.scene
deps=bpy.context.evaluated_depsgraph_get()
objects=[o for o in sc.objects if o.type=='MESH' and o.name!='Studio floor']
clay=bpy.data.materials.new('Topology | ivory clay')
clay.use_nodes=True
sh=clay.node_tree.nodes.get('Principled BSDF')
sh.inputs['Base Color'].default_value=(.61,.63,.61,1)
sh.inputs['Roughness'].default_value=.86
totals=dict(objects=len(objects),vertices=0,edges=0,faces=0,triangles=0)
originals=[]
frozen=[]
for ob in objects:
    ev=ob.evaluated_get(deps)
    m=bpy.data.meshes.new_from_object(ev,depsgraph=deps)
    dup=bpy.data.objects.new('Review '+ob.name,m)
    matrix=ev.matrix_world.copy()
    frozen.append((dup,matrix))
    originals.append(ob)
    counts=(len(m.vertices),len(m.edges),len(m.polygons),sum(len(f.vertices)-2 for f in m.polygons))
    for key,val in zip(('vertices','edges','faces','triangles'),counts):totals[key]+=val
for (dup,matrix),ob in zip(frozen,originals):
    sc.collection.objects.link(dup);dup.matrix_world=matrix
    ob.hide_render=True
    m=dup.data;m.materials.clear();m.materials.append(clay)
    for f in m.polygons:f.material_index=0
# Camera-facing ribbons follow the actual edge endpoints. Solid clay surfaces
# depth-test the back edges. No tessellation diagonals are added in this view.
direction=sc.camera.matrix_world.to_quaternion()@Vector((0,0,1))
wire_verts=[];wire_faces=[]
for dup,matrix in frozen:
    points=[matrix@v.co for v in dup.data.vertices]
    for edge in dup.data.edges:
        a,b=(points[i] for i in edge.vertices)
        tangent=(b-a).cross(direction)
        if tangent.length_squared<1e-15:continue
        delta=tangent.normalized()*.00049
        lift=direction*.00059
        i=len(wire_verts)
        wire_verts.extend((a-delta+lift,b-delta+lift,b+delta+lift,a+delta+lift))
        wire_faces.append((i,i+1,i+2,i+3))
wire=bpy.data.meshes.new('Visible mesh edges')
wire.from_pydata(wire_verts,[],wire_faces);wire.update()
obj=bpy.data.objects.new('Topology overlay',wire);sc.collection.objects.link(obj)
mat=bpy.data.materials.new('Graphite edges');mat.use_nodes=True
nt=mat.node_tree;em=nt.nodes.new('ShaderNodeEmission');em.inputs[0].default_value=(.017,.026,.03,1)
nt.links.new(em.outputs[0],nt.nodes.get('Material Output').inputs[0]);wire.materials.append(mat)
obj.visible_shadow=False
sc.cycles.samples=8
sc.render.resolution_x=920;sc.render.resolution_y=1260
sc.render.filepath=str(out/'Wire-full.png')
bpy.ops.render.render(write_still=True)
cam=sc.camera
direction=(cam.location-Vector((.021,0,.958))).normalized()
target=Vector((0,-.024,1.489))
cam.location=target+direction*6
cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.ortho_scale=1.002
sc.render.resolution_x=940;sc.render.resolution_y=1110

sc.render.filepath=str(out/'Wire-detail.png')
bpy.ops.render.render(write_still=True)
print(json.dumps(totals))
(out/'mesh-counts.json').write_text(json.dumps(totals,indent=2)+'\n',encoding='utf8')

