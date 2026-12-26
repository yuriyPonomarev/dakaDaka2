"""Studio stills from the baked Actions, without changing the saved scene."""
import bpy,math
from math import sin,cos,pi
from pathlib import Path
from mathutils import Vector as V
out=Path(__file__).resolve().parent
proof=out.parents[3]/'Logs/acceptance/marrow-motion-1221'
bpy.ops.wm.open_mainfile(filepath=str(out/'MarrowGuard_Motion.blend'),load_ui=False)
sc=bpy.context.scene
def material(key):
    m=bpy.data.materials.new(key);m.use_nodes=True
    return m,m.node_tree.nodes.get('Principled BSDF')
arm=bpy.data.objects['MarrowGuardRig']
mode='portrait'
exec((out.parent/'studio.py').read_text())
sc.cycles.samples=6
sc.world.color=(.17,.18,.21)
render('Guard',.65,1200,1312,2.1,.924,.35)
arm.animation_data.action=bpy.data.actions['Slash']
sc.frame_set(38)
render('Strike',.42,1200,1456,2.85,1.255,.29)
arm.animation_data.action=bpy.data.actions['Block']
sc.frame_set(30)
render('Block',.16,1200,1312,2.10,.922,.27)
arm.animation_data.action=bpy.data.actions['Idle']
sc.frame_set(0)
for k,angle in [('Sword',-1.11),('Shield',-1.29)]:
    mid=arm.pose.bones[k].head.copy()
    cam.location=mid+V((sin(angle)*2,-cos(angle)*2,.41))
    cam.data.ortho_scale=.34
    aim(cam,mid)
    sc.render.resolution_x=720;sc.render.resolution_y=720
    sc.render.filepath=str(proof/(k+'Grip.png'))
    bpy.ops.render.render(write_still=True)
