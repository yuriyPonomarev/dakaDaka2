"""Warm side light and cool fill, plus a player-height scale study."""
import bpy,math
from math import sin,cos
from mathutils import Vector as V
from pathlib import Path
out=Path(__file__).resolve().parent
proof=out.parents[2]/'Logs/acceptance/marrow-1221'
bpy.ops.wm.open_mainfile(filepath=str(out/'MarrowGuard.blend'),load_ui=False)
sc=bpy.context.scene
def material(key):
    m=bpy.data.materials.new(key);m.use_nodes=True
    return m,m.node_tree.nodes.get('Principled BSDF')
mode='study'
exec((out/'studio.py').read_text().split("if mode in ('bare','draft'):")[0])
sc.world.color=(.027,.035,.065)
sc.cycles.samples=12
for lamp,(pos,power,radius,hue) in zip([o for o in sc.objects if o.type=='LIGHT'],[
    ((-1.6,-1.3,1.76),118,.72,(1,.56,.27)),
    ((1,-2,1.7),54,1.2,(.46,.65,1)),
    ((.5,1.25,2.1),242,1.35,(.36,.63,1))]):
    lamp.location=pos;lamp.data.energy=power;lamp.data.size=radius;lamp.data.color=hue
    aim(lamp,(0,0,.91))
bs.inputs['Base Color'].default_value=(.042,.045,.06,1)
render('Torchlight',-.56,920,1120,2.05,.92,.4)
cam.data.type='PERSP';cam.data.sensor_fit='VERTICAL';cam.data.angle=math.radians(68)
for dist in (2,6):
    cam.location=(-.19,-dist,1.62);aim(cam,(0,0,.72))
    sc.render.resolution_x=1024;sc.render.resolution_y=576
    sc.render.filepath=str(proof/('Distance-%dm.png'%dist))
    bpy.ops.render.render(write_still=True)
