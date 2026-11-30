"""Compare two saved cuirass revisions with fixed cameras, clay and real mesh edges."""
import sys
from pathlib import Path
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

file, dest, *options = sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.open_mainfile(filepath=str(Path(file).resolve()),use_scripts=False,load_ui=False)
scene=bpy.context.scene
deps=bpy.context.evaluated_depsgraph_get()
clay=bpy.data.materials.new('Armor review clay')
clay.use_nodes=True
sh=clay.node_tree.nodes.get('Principled BSDF')
sh.inputs['Base Color'].default_value=(.47,.50,.52,1)
sh.inputs['Roughness'].default_value=.72
parts=[];front_vertices=[];front_faces=[]
for obj in list(scene.objects):
    if obj.type!='MESH':continue
    if obj.name.startswith(('Breastplate |','Cuirass |')):
        ev=obj.evaluated_get(deps)
        m=bpy.data.meshes.new_from_object(ev,depsgraph=deps)
        pts=[ev.matrix_world@v.co for v in m.vertices]
        parts.append((m,ev.matrix_world.copy(),pts))
        if obj.name.startswith('Breastplate |') and 'pin' not in obj.name:
            start=len(front_vertices)
            front_vertices.extend(pts)
            front_faces.extend(tuple(start+i for i in f.vertices) for f in m.polygons)
    obj.hide_render=True
for mesh,matrix,pts in parts:
    dup=bpy.data.objects.new('Clay shell',mesh);scene.collection.objects.link(dup);dup.matrix_world=matrix
    mesh.materials.clear();mesh.materials.append(clay)
    for f in mesh.polygons:f.material_index=0
tree=BVHTree.FromPolygons(front_vertices,front_faces)
for z in (1.20,1.32,1.4,1.47,1.50,1.54):
    hit=tree.ray_cast(Vector((.007,-.65,z)),Vector((0,1,0)),1)[0]
    print('STERNUM',z,round(-hit.y*1000,1) if hit else None)
cam=scene.camera;target=Vector((.007,-.066,1.357))
cam.data.ortho_scale=.58
scene.render.resolution_x=650;scene.render.resolution_y=700;scene.cycles.samples=12
def set_camera(direction):
    d=Vector(direction).normalized()
    cam.location=target+d*5
    cam.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler()
    return d
set_camera((-1,-.012,.03))
scene.render.filepath=dest+'-profile.png'
bpy.ops.render.render(write_still=True)
direction=set_camera((0,-1,.03) if '--front' in options else (-.61,-1,.14))
scene.render.filepath=dest+'-clay.png'
bpy.ops.render.render(write_still=True)
verts=[];faces=[]
for mesh,_,pts in parts:
    for edge in mesh.edges:
        a,b=(pts[i] for i in edge.vertices)
        tangent=(b-a).cross(direction)
        if tangent.length_squared<1e-13:continue
        delta=tangent.normalized()*.00042;lift=direction*.00053;i=len(verts)
        verts.extend((a-delta+lift,b-delta+lift,b+delta+lift,a+delta+lift))
        faces.append((i,i+1,i+2,i+3))
wire=bpy.data.meshes.new('Visible plate edges');wire.from_pydata(verts,[],faces);wire.update()
ob=bpy.data.objects.new('Cage overlay',wire);scene.collection.objects.link(ob)
ink=bpy.data.materials.new('Graphite');ink.use_nodes=True
nt=ink.node_tree;em=nt.nodes.new('ShaderNodeEmission');em.inputs[0].default_value=(.017,.026,.03,1)
nt.links.new(em.outputs[0],nt.nodes.get('Material Output').inputs[0]);wire.materials.append(ink)
ob.visible_shadow=False
scene.render.filepath=dest+'-wire.png'
bpy.ops.render.render(write_still=True)

