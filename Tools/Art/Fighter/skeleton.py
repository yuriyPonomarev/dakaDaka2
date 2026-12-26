"""Fighter, metres in Blender, +Y forward. Humanoid deformation skeleton."""
from pathlib import Path
import bpy
from mathutils import Vector as V

ROOT = Path(__file__).resolve().parents[3]
SRC = ROOT / 'SourceArt/Original/Fighter'
LOG = ROOT / 'Logs/acceptance/fighter-2412'
DST = ROOT / 'Assets/Emberdelve/Art/Models/Fighter'
for directory in (SRC, LOG):
    directory.mkdir(exist_ok=True, parents=True)

def basis(s):
    d=V((.6*s,0,-.8))
    out=V((.8*s,0,.6))
    wrist=V((s*.510,.036,1.032))
    return wrist,d,out,V((0,1,0)),wrist+d*.092-out*.029

def create():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps=60
    data=bpy.data.armatures.new('FighterRig')
    arm=bpy.data.objects.new('Armature',data)
    bpy.context.collection.objects.link(arm)
    bpy.context.view_layer.objects.active=arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    def bone(name,par,a,b):
        e=data.edit_bones.new(name)
        e.head=a
        e.tail=b
        if par: e.parent=data.edit_bones[par]
        return name
    prev=bone('root',None,(0,0,0),(0,0,.13))
    z=.948
    for name,e in zip(['pelvis']+['spine_%02d'%j for j in range(1,6)]+['neck_01','neck_02','head'],[1.048,1.14,1.225,1.315,1.405,1.532,1.58,1.652,1.824]):
        prev=bone(name,prev,(0,0,z),(0,0,e));z=e
    for s,k in ((1,'_r'),(-1,'_l')):
        hip=(s*.091,0,.948); knee=(s*.118,.022,.523); ank=(s*.145,0,.123)
        toe=(s*.145,.126,.041)
        bone('thigh'+k,'pelvis',hip,knee)
        bone('calf'+k,'thigh'+k,knee,ank)
        bone('foot'+k,'calf'+k,ank,toe)
        bone('ball'+k,'foot'+k,toe,(s*.145,.197,.032))
        sh=(s*.184,0,1.465); elbow=(s*.35,0,1.244)
        w,d,n,y,h=basis(s)
        bone('clavicle'+k,'spine_05',(s*.025,0,1.453),sh)
        bone('upperarm'+k,'clavicle'+k,sh,elbow)
        bone('lowerarm'+k,'upperarm'+k,elbow,w)
        hand=bone('hand'+k,'lowerarm'+k,w,w+d*.082)
        for j,f in enumerate(['index','middle','ring','pinky','thumb']):
            if j<4:
                p=h+(.022-.022*j)*y
                a=[p+n*.032-d*.003,p+n*.019+d*.032,p-n*.012+d*.03,p-n*.027+d*.006]
            else:
                a=[w+d*.03+y*.031-n*.006,h+y*.049-n*.019-d*.019,h+y*.036-n*.033,h+y*.013-n*.032+d*.012]
            parent=hand
            for i in range(3): parent=bone(f+'_0'+str(i+1)+k,parent,a[i],a[i+1])
    bpy.ops.object.mode_set(mode='OBJECT')
    arm.data.display_type='STICK'
    return arm

if __name__=='__main__':
    create()
    bpy.ops.wm.save_as_mainfile(filepath=str(LOG/'Rig.blend'))
