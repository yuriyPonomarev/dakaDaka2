"""Sample wrist/knuckle/prop frames on every imported key, in world coordinates."""
import sys,json,bpy,math
from pathlib import Path
from mathutils import Vector
src=Path(__file__).resolve().parent
proof=src.parents[3]/'Logs/acceptance/marrow-motion-1221'/sys.argv[-1]
report={}
for ext in ('fbx','glb'):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    file=str(src/('MarrowGuard_Motion.'+ext))
    sc=bpy.context.scene
    sc.render.fps=60
    if ext=='fbx':bpy.ops.import_scene.fbx(filepath=file,anim_offset=0)
    else:bpy.ops.import_scene.gltf(filepath=file,disable_bone_shape=True)
    arm,=[o for o in sc.objects if o.type=='ARMATURE']
    for t in arm.animation_data.nla_tracks:t.mute=True
    report[ext]={}
    for act in bpy.data.actions:
        arm.animation_data.action=act
        arm.animation_data.action_slot=act.slots[0]
        lo,hi=map(round,act.frame_range)
        peaks={}
        for f in range(lo,hi+1):
            sc.frame_set(f)
            for s,k in [('_R','Sword'),('_L','Shield')]:
                def point(n):return arm.matrix_world@arm.pose.bones[n].head
                wrist=point('Hand'+s)
                fingers=point('Middle1'+s)
                h=arm.pose.bones[k]
                origin=point(k)
                q=arm.matrix_world@h.matrix@h.bone.matrix_local.inverted()@arm.matrix_world.inverted()
                axis=(q.to_3x3()@Vector((0,-1,0))).normalized()
                angle=abs(90-math.degrees(axis.angle(fingers-wrist)))
                distance=(origin-wrist).length
                a,b,c=peaks.get(k,(0,1,0))
                peaks[k]=(max(a,angle),min(b,distance),max(c,distance))
        report[ext][act.name]=peaks
    print(ext,report[ext])
(proof/'grips.json').write_text(json.dumps(report,indent=2))
