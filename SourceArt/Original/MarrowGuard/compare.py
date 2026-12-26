"""Compare both exported models in one studio. No changes to the goblin or saved poses."""
from pathlib import Path
import bpy,math
from math import sin,cos,pi
from mathutils import Vector as V,Matrix
out=Path(__file__).resolve().parent
proof=out.parents[2]/'Logs/acceptance/marrow-1221'
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
def material(key):
    m=bpy.data.materials.new(key);m.use_nodes=True
    return m,m.node_tree.nodes.get('Principled BSDF')
def load(path):
    before=set(sc.objects)
    bpy.ops.import_scene.gltf(filepath=str(path),disable_bone_shape=True)
    objs=set(sc.objects)-before
    return next(x for x in objs if x.type=='ARMATURE'),next(x for x in objs if x.type=='MESH')
mode='pair'
guard,mesh=load(out/'MarrowGuard.glb')
goblin,other=load(out.parent/'GoblinKeykeeper/Keykeeper.glb')
guard.location.x=-.431
goblin.location.x=.431
guard.rotation_euler.z+=.44
goblin.rotation_euler.z-=.36
exec((out/'studio.py').read_text())
sc.cycles.samples=6
render('Company',0,1536,1600,2.07,.919,.39)
other.hide_render=True
guard.location.x=0;guard.rotation_euler.z-=.44
bpy.context.view_layer.update()
for k,x in [('LowerArm_R',-52),('LowerLeg_L',36),('Jaw',12)]:
    p=guard.pose.bones[k]
    pos=p.head.copy()
    p.matrix=Matrix.Translation(pos)@Matrix.Rotation(math.radians(x),4,'X')@Matrix.Translation(-pos)@p.matrix
    bpy.context.view_layer.update()
render('Bend',-.96,700,1100,2.05,.92,.3)
for p in guard.pose.bones:p.matrix_basis.identity()
bpy.context.view_layer.update()
m,b=material('Wireframe')
mesh.data.materials[0]=m
w=m.node_tree.nodes.new('ShaderNodeWireframe');w.inputs[0].default_value=.0009
iv=m.node_tree.nodes.new('ShaderNodeInvert')
m.node_tree.links.new(w.outputs[0],iv.inputs['Color'])
m.node_tree.links.new(iv.outputs[0],b.inputs['Base Color'])
sc.cycles.samples=4
render('Wireframe',-.62,760,1380,2.05,.92,.3)
