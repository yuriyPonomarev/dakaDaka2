"""Review a saved static pose: metal response and the visible edges of the evaluated model."""
import bpy
from pathlib import Path
from mathutils import Matrix,Vector
from math import radians
root=Path.cwd()
out=root/'Docs/Art/References/SaltmarshArcher'
bpy.ops.wm.open_mainfile(filepath=str(root/'SourceArt/Original/SaltmarshArcher/SaltmarshArcher.blend'),use_scripts=False)
scene=bpy.context.scene
camera=scene.camera
dg=bpy.context.evaluated_depsgraph_get()
geometry=[o for o in scene.objects if o.type=='MESH' and o.name!='Studio floor']
def coords(ob):
    ev=ob.evaluated_get(dg)
    return [ev.matrix_world@v.co for v in ev.data.vertices]
# Retain the camera, exposure and pose during the change in key direction.
home=camera.matrix_world.copy();scale=camera.data.ortho_scale
# Orbit the whole studio to keep the long back hem lit and the floor behind it.
orbit=Matrix.Rotation(radians(151),4,'Z')
studio=[camera,scene.objects['Studio floor']]+[ob for ob in scene.objects if ob.type=='LIGHT']
poses=[ob.matrix_world.copy() for ob in studio]
for ob,pose in zip(studio,poses):
    ob.matrix_world=orbit@pose
bpy.context.view_layer.update()
horizontal=camera.matrix_world.to_quaternion()@Vector((1,0,0))
limits=[p.dot(horizontal) for ob in geometry for p in coords(ob)]
camera.location+=horizontal*((min(limits)+max(limits))*.5-camera.location.dot(horizontal))
camera.data.ortho_scale=max(scale,(max(limits)-min(limits))/.75*1.06)
scene.render.filepath=str(out/'Archer-back.png')
bpy.ops.render.render(write_still=True)
for ob,pose in zip(studio,poses):
    ob.matrix_world=pose
bpy.context.view_layer.update()
# Pose proof: side silhouette and close view of finger opposition around the handle.
side_orbit=Matrix.Rotation(radians(78),4,'Z')
for ob,pose in zip(studio,poses):
    ob.matrix_world=side_orbit@pose
bpy.context.view_layer.update()
horizontal=camera.matrix_world.to_quaternion()@Vector((1,0,0))
limits=[p.dot(horizontal) for ob in geometry for p in coords(ob)]
camera.location+=horizontal*((min(limits)+max(limits))*.5-camera.location.dot(horizontal))
scene.render.filepath=str(out/'Archer-side.png')
bpy.ops.render.render(write_still=True)
for ob,pose in zip(studio,poses):
    ob.matrix_world=pose
bpy.context.view_layer.update()
grip_points=[p for ob in geometry if 'leather lapping' in ob.name for p in coords(ob)]
grip=sum(grip_points,Vector())/len(grip_points)
look=Vector((-.48,-1,.40)).normalized()
camera.rotation_euler=(-look).to_track_quat('-Z','Y').to_euler()
camera.location=grip+look*4
camera.data.ortho_scale=.235
scene.render.resolution_x=640
scene.render.resolution_y=560
scene.render.filepath=str(out/'Archer-grip.png')
bpy.ops.render.render(write_still=True)
camera.matrix_world=home
camera.data.ortho_scale=scale
bpy.context.view_layer.update()
clasp=scene.objects['Harness | shoulder clasp']
target=sum(coords(clasp),Vector())/len(clasp.data.vertices)
direction=camera.matrix_world.to_quaternion()@Vector((0,0,1))
camera.location=target+direction*5
camera.data.ortho_scale=.25
scene.render.resolution_x=512;scene.render.resolution_y=512
scene.cycles.samples=16
key=scene.objects['Key'];light_home=key.matrix_world.copy()
for theta,name in ((0,'Clasp-studio'),(59,'Clasp-raking')):
    key.matrix_world=Matrix.Translation(target)@Matrix.Rotation(radians(theta),4,'Z')@Matrix.Translation(-target)@light_home
    scene.render.filepath=str(out/(name+'.png'));bpy.ops.render.render(write_still=True)
camera.matrix_world=home;camera.data.ortho_scale=scale;key.matrix_world=light_home
scene.render.resolution_x=900;scene.render.resolution_y=1200
clay=bpy.data.materials.new('Review clay');clay.use_nodes=True
clay.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value=(.57,.54,.48,1)
frozen=[]
for ob in geometry:
    ev=ob.evaluated_get(dg)
    frozen.append((ob,bpy.data.meshes.new_from_object(ev,depsgraph=dg),ev.matrix_world.copy()))
vs=[];fs=[]
for ob,mesh,matrix in frozen:
    ob.hide_render=True
    dup=bpy.data.objects.new('Review | '+ob.name,mesh);scene.collection.objects.link(dup);dup.matrix_world=matrix
    mesh.materials.clear();mesh.materials.append(clay)
    for f in mesh.polygons:f.material_index=0
    pts=[matrix@v.co for v in mesh.vertices]
    for edge in mesh.edges:
        a,b=(pts[i] for i in edge.vertices)
        tangent=(b-a).cross(direction)
        if tangent.length_squared<1e-15:continue
        width=.00035 if ob.name=='AnatomicalSkeleton' else .00055
        delta=tangent.normalized()*width
        lift=direction*.00055;i=len(vs)
        vs.extend((a+lift-delta,b+lift-delta,b+lift+delta,a+lift+delta));fs.append((i,i+1,i+2,i+3))
wire=bpy.data.meshes.new('Visible authored edges');wire.from_pydata(vs,[],fs);wire.update()
overlay=bpy.data.objects.new('Graphite edges',wire);scene.collection.objects.link(overlay)
ink=bpy.data.materials.new('Graphite');ink.use_nodes=True
nt=ink.node_tree;em=nt.nodes.new('ShaderNodeEmission');em.inputs[0].default_value=(.018,.021,.020,1)
nt.links.new(em.outputs[0],nt.nodes.get('Material Output').inputs[0]);wire.materials.append(ink);overlay.visible_shadow=False
scene.render.filepath=str(out/'Wire.png');bpy.ops.render.render(write_still=True)

