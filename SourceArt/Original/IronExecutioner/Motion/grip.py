"""Grip centres in hand space, equivalent imported grip frames, and ground support."""
import sys,json,bpy,math
from pathlib import Path
from mathutils import Vector as V
src=Path(__file__).resolve().parent
proof=src.parents[3]/'Logs/acceptance/executioner-motion-1222'/sys.argv[-1]
report={}
edges={}
rolls={}
breadth=V((0,1,0)).cross(V((.303,.07,1))).normalized()
mins={'_R':[1,1,1],'_L':[1,1,1]}
axis=V((.303,.07,1)).normalized()
for ext in ('fbx','glb'):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    file=str(src/('IronExecutioner_Motion.'+ext))
    sc=bpy.context.scene
    sc.render.fps=60
    if ext=='fbx':bpy.ops.import_scene.fbx(filepath=file,anim_offset=0)
    else:bpy.ops.import_scene.gltf(filepath=file,disable_bone_shape=True)
    arm,=[o for o in sc.objects if o.type=='ARMATURE']
    for t in arm.animation_data.nla_tracks:t.mute=True
    report[ext]={}
    rolls[ext]={}
    for act in bpy.data.actions:
        arm.animation_data.action=act
        arm.animation_data.action_slot=act.slots[0]
        lo,hi=map(round,act.frame_range)
        peaks={};cut=[];start={};roll={'_R':0,'_L':0}
        def pos(n):return arm.matrix_world@arm.pose.bones[n].head
        def rot(n):
            h=arm.pose.bones[n]
            return (arm.matrix_world@h.matrix@h.bone.matrix_local.inverted()@arm.matrix_world.inverted()).to_quaternion()
        for f in range(lo,hi+1):
            sc.frame_set(f)
            if 'Death' in act.name and f-lo>18:break
            direction=rot('Greatsword')@axis
            if 'Diagonal' in act.name:
                edge=rot('Greatsword')@breadth
                cut.append((pos('Greatsword')-direction*1.1605,edge,direction.cross(edge)))
            for side,distance in [('_R',0),('_L',.179)]:
                wrist=pos('Hand'+side);knuckle=pos('Middle1'+side)
                deviation=abs(90-math.degrees(direction.angle(knuckle-wrist)))
                origin=pos('Greatsword')+direction*distance
                edge=rot('Greatsword')@breadth
                radial=wrist-origin
                angle=math.degrees(math.atan2(radial.dot(direction.cross(edge)),radial.dot(edge)))
                start.setdefault(side,angle)
                roll[side]=max(roll[side],abs((angle-start[side]+180)%360-180))
                curl=(-direction).cross((knuckle-wrist).normalized()).dot((origin-wrist).normalized())
                little=pos('Little1'+side)
                checks=[curl if side=='_R' else -curl,
                        direction.dot(little-pos('Index1'+side)),
                        direction.dot(little-pos('Thumb1'+side))]
                assert checks[0]>.2 and min(checks[1:])>0,(act.name,f,side,checks)
                mins[side]=list(map(min,mins[side],checks))
                delta=rot('Hand'+side).inverted()@(origin-wrist)
                bone=arm.data.bones['Hand'+side]
                zero=arm.matrix_world@arm.data.bones['Greatsword'].head_local+axis*distance-arm.matrix_world@bone.head_local
                drift=(delta-zero).length*1000
                a,b,c=peaks.get(side,(0,0,0))
                peaks[side]=(max(a,deviation),max(b,drift),f-lo if deviation>a else c)
        if cut:
            # Remove travel along the long axis. Signed angle between transverse
            # velocity and the edge, evaluated on the distal third at 60 Hz.
            angles={}
            for i in range(56,71):
                velocity=cut[i+1][0]-cut[i-1][0]
                angles[i]=math.degrees(math.atan2(velocity.dot(cut[i][2]),velocity.dot(cut[i][1])))
            assert max(map(abs,angles.values()))<6.0,(ext,angles)
            edges[ext]=angles
            print('Edge at 60 Hz',ext,angles)
        rolls[ext][act.name]=roll
        assert max(roll.values())<.01,(act.name,roll)
        report[ext][act.name]=peaks
    print(ext,report[ext])
print('Minimum handedness, index and thumb offsets (m)', mins)
(proof/'handedness.json').write_text(json.dumps(mins,indent=2))
(proof/'roll.json').write_text(json.dumps(rolls,indent=2))
(proof/'edge.json').write_text(json.dumps(edges,indent=2))
(proof/'grips.json').write_text(json.dumps(report,indent=2))

