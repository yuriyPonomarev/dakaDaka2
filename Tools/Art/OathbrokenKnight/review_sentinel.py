"""Colored clay turnarounds overlaid with the edited cage or export triangulation."""
from pathlib import Path
import bpy
from mathutils import Vector

root=Path.cwd()
review=root/'Docs/Art/References/OathbrokenKnight/Sentinel'
bpy.ops.wm.open_mainfile(filepath=str(root/'SourceArt/Original/OathbrokenKnight/OathbrokenKnight-Sentinel.blend'),use_scripts=False)
scene=bpy.context.scene
kit=list(bpy.data.collections['Sentinel | torso equipment'].objects)
for obj in scene.objects:
    if obj.type=='MESH' and obj not in kit:obj.hide_render=True
def swatch(name,rgb):
    m=bpy.data.materials.new(name)
    m.use_nodes=True
    s=m.node_tree.nodes.get('Principled BSDF')
    s.inputs['Base Color'].default_value=(*rgb,1)
    s.inputs['Roughness'].default_value=.74
    return m
clay=swatch('Warm clay',(.31,.15,.078))
ink=swatch('Graphite',(.018,.010,.005))
edge_list=[];tri_edges=[]
for obj in kit:
    mesh=obj.data
    for i in range(len(mesh.materials)):mesh.materials[i]=clay
    pts=[obj.matrix_world@v.co for v in mesh.vertices]
    edge_list.extend((pts[e.vertices[0]],pts[e.vertices[1]]) for e in mesh.edges)
    mesh.calc_loop_triangles()
    keys={tuple(sorted(pair)) for t in mesh.loop_triangles for pair in t.edge_keys}
    tri_edges.extend((pts[a],pts[b]) for a,b in keys)
scene.render.resolution_x=600;scene.render.resolution_y=700
scene.cycles.samples=12;scene.camera.data.ortho_scale=.79
center=Vector((-.066,-.035,1.357))
for name,axis,edges in [('Front',(0,-1,.055),edge_list),('Side',(-1,-.04,.045),edge_list),('Back',(0,1,.055),edge_list),('Triangles',(0,-1,.055),tri_edges)]:
    direction=Vector(axis).normalized()
    scene.camera.location=center+direction*4
    scene.camera.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler()
    vs=[];fs=[]
    for a,b in edges:
        delta=(b-a).cross(direction)
        if delta.length<.000001:continue
        delta=delta.normalized()*.00046
        lift=direction*.00065
        i=len(vs);vs.extend((a+lift-delta,b+lift-delta,b+lift+delta,a+lift+delta))
        fs.append((i,i+1,i+2,i+3))
    mesh=bpy.data.meshes.new('Wire');mesh.from_pydata(vs,[],fs);mesh.materials.append(ink)
    wire=bpy.data.objects.new('Wire',mesh);scene.collection.objects.link(wire)
    wire.visible_shadow=False
    scene.render.filepath=str(review/(name+'.png'))
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(wire,do_unlink=True)

