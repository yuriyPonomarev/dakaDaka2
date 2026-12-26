"""Frame each actual pose with its full sword silhouette intact."""
import bpy,math,sys
from math import sin,cos,pi
from pathlib import Path
from mathutils import Vector as V
out=Path(__file__).resolve().parent
proof=out.parents[3]/'Logs/acceptance/executioner-motion-1222'/sys.argv[-1]
bpy.ops.wm.open_mainfile(filepath=str(out/'IronExecutioner_Motion.blend'),load_ui=False)
sc=bpy.context.scene
def material(key):
    m=bpy.data.materials.new(key);m.use_nodes=True
    return m,m.node_tree.nodes.get('Principled BSDF')
arm=bpy.data.objects['IronExecutionerRig']
obj=bpy.data.objects['IronExecutioner']
mode='portrait'
exec((out.parent/'studio.py').read_text())
sc.cycles.samples=6
sc.world.color=(.29,.275,.267)
for n,f,az,el in [('Spin',31,.31,.325),('Diagonal',27,-.23,.147),('Overhead',40,.857,.125),('DashThrust',21,.94,.13),('Idle',0,.49,.155)]:
    arm.animation_data.action=bpy.data.actions[n]
    sc.frame_set(2*f)
    ob=obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    X=V((cos(az),sin(az),0));Z=V((sin(az)*cos(el),-cos(az)*cos(el),sin(el)));Y=Z.cross(X)
    x,y=[[v.co.dot(w) for v in ob.data.vertices] for w in [X,Y]]
    span=max(max(x)-min(x),max(y)-min(y))
    focal=X*((max(x)+min(x))/2)+Y*(min(y)+span*.5)
    cam.location=focal+Z*5
    cam.data.ortho_scale=span*1.103
    aim(cam,focal)
    sc.render.resolution_x=sc.render.resolution_y=1180
    sc.render.filepath=str(proof/(n+'.png'))
    bpy.ops.render.render(write_still=True)

