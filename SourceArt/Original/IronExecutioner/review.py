"""One-to-one comparison of the two exports and posing checks on a fresh GLB import."""
from pathlib import Path
import bpy,math,sys,json
from math import sin,cos,pi
from mathutils import Vector as V, Matrix
src=Path(__file__).resolve().parent
proof=src.parents[2]/'Logs/acceptance/iron-executioner-1221'
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
def material(key):
    m=bpy.data.materials.new(key);m.use_nodes=True
    return m,m.node_tree.nodes.get('Principled BSDF')
def load(model):
    before=set(sc.objects)
    bpy.ops.import_scene.gltf(filepath=str(model),disable_bone_shape=True)
    objs=set(sc.objects)-before
    return next(x for x in objs if x.type=='ARMATURE'),next(x for x in objs if x.type=='MESH')
mode='pair'
boss,obj=load(src/'IronExecutioner.glb')
guard,other=load(src.parent/'MarrowGuard'/'Motion'/'MarrowGuard_Motion.glb')
for t in guard.animation_data.nla_tracks:t.mute=True
act=next(a for a in bpy.data.actions if 'Idle' in a.name)
guard.animation_data.action=act
guard.animation_data.action_slot=act.slots[0]
print('idle timing',act.name,act.frame_range[:],flush=True)
sc.frame_set(round(act.frame_range[0]+5))
boss.location.x=.54
guard.location.x=-.67
guard.rotation_euler.z=.20
boss.rotation_euler.z=-.22
exec((src/'studio.py').read_text())
sc.cycles.samples=5
render('Company',0,1460,1280,2.60,.993,.38)
if 'duo' in sys.argv:sys.exit(0)
other.hide_render=True
boss.location.x=0;boss.rotation_euler.z=0
bpy.context.view_layer.update()
for k,x in [('Head',-12),('Jaw',9),('LowerLeg_L',31)]:
    bone=boss.pose.bones[k]
    pos=bone.head.copy()
    bone.matrix=Matrix.Translation(pos)@Matrix.Rotation(math.radians(x),4,'Z' if k=='Head' else 'X')@Matrix.Translation(-pos)@bone.matrix
    bpy.context.view_layer.update()
render('Bend',.58,610,870,2.22,1.016,.26)
for bone in boss.pose.bones:bone.matrix_basis.identity()
bpy.context.view_layer.update()
m,b=material('Wireframe')
obj.data.materials[0]=m
b.inputs['Base Color'].default_value=(.37,.37,.37,1)
render('Neutral',-.29,620,945,2.21,1.012,.25)
w=m.node_tree.nodes.new('ShaderNodeWireframe');w.inputs[0].default_value=.0009
iv=m.node_tree.nodes.new('ShaderNodeInvert')
m.node_tree.links.new(w.outputs[0],iv.inputs['Color'])
m.node_tree.links.new(iv.outputs[0],b.inputs['Base Color'])
render('Wireframe',-.29,820,1240,2.21,1.012,.25)

