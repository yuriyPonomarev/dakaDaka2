"""Render the production character on a simple studio floor without changing the saved scene."""
import bpy,sys,math,tempfile
from pathlib import Path
from mathutils import Vector
here=Path(__file__).resolve().parent
sys.path[:0]=[str(here),str(here.parent/'LowPolyPlayers')]
from skeleton import SRC,LOG
import scene
bpy.ops.wm.open_mainfile(filepath=str(SRC/'Fighter.blend'))
sc=bpy.context.scene
arm=bpy.data.objects['Armature']
cam=sc.camera
piv=bpy.data.objects['LightPivot']
sc.cycles.samples=10
sc.cycles.use_denoising=True
sc.view_settings.look='AgX - Medium High Contrast'
sc.world.node_tree.nodes['Background'].inputs['Strength'].default_value=.82
def lamp(name,point,focus,tint,energy,w,h):
    light=bpy.data.lights.new(name,'AREA');light.energy=energy
    light.color=tint;light.shape='RECTANGLE';light.size=w;light.size_y=h
    obj=bpy.data.objects.new(name,light);sc.collection.objects.link(obj)
    obj.location=point;obj.rotation_euler=(Vector(focus)-obj.location).to_track_quat('-Z','Y').to_euler()
for o in bpy.data.objects:
    if o.type=='LIGHT':o.hide_render=True
lamp('High window',(2.4,2.1,3.8),(0,0,1.26),(1,.81,.65),325,1.45,3)
lamp('Skylight',(-1.9,1.5,2.4),(0,0,1.36),(.68,.8,1),155,.65,2.7)
lamp('Cold rim',(-.4,-1.7,3.05),(0,0,1.2),(.55,.81,1),320,1.35,.8)
lamp('Brazier',(1.2,-1,.6),(0,0,.7),(1,.39,.14),46,.42,.95)
def floor(name,color,r,h,z):
    bpy.ops.mesh.primitive_cylinder_add(vertices=96, radius=r, depth=h,location=(0,0,z-h/2))
    o=bpy.context.object;o.name=name
    mat=bpy.data.materials.new(name);mat.use_nodes=True
    nd=mat.node_tree.nodes;links=mat.node_tree.links
    bs=nd.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=(*color,1)
    bs.inputs['Roughness'].default_value=.79
    noise=nd.new('ShaderNodeTexNoise');noise.inputs['Scale'].default_value=28*r
    bump=nd.new('ShaderNodeBump');bump.inputs['Strength'].default_value=.36;bump.inputs['Distance'].default_value=.005
    links.new(noise.outputs['Fac'],bump.inputs['Height']);links.new(bump.outputs['Normal'],bs.inputs['Normal'])
    o.data.materials.append(mat)
    bevel=o.modifiers.new('Rounded edge','BEVEL');bevel.width=.006;bevel.segments=2
    return o
stage=[floor('Stone',(.055,.067,.08),.67,.054,-.002),floor('Trim',(.27,.128,.045),.657,.008,-.055),floor('Foot',(.032,.038,.045),.674,.021,-.063),floor('Floor',(.02,.027,.039),60,.025,-.085)]
arm.animation_data.action=bpy.data.actions['A_Fighter_Idle_SwordShield']
sc.frame_set(1)
scene.shot(sc,cam,piv,LOG/'Fighter.png',-14,(0,.02,1.02),2.44,(992,1336),elev=7)
for obj in stage:obj.hide_render=True
with tempfile.TemporaryDirectory() as work:
    paths=[]
    for i,angle in enumerate([-14,0,90,180]):
        if i==1:
            arm.data.pose_position='REST'
            for name in ['Sword','Shield']:bpy.data.objects[name].hide_render=True
        p=Path(work)/('view'+str(i)+'.png');paths.append(p)
        scene.shot(sc,cam,piv,p,angle,(0,0,.94 if i else 1.05),2.03 if i else 2.26,(696,920),elev=0)
    scene.sheet(paths,LOG/'Sheet.png')
