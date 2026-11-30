"""Measure the two standalone clips on the native and round-tripped armatures."""
import bpy
import sys
from pathlib import Path
from mathutils import Vector
from math import degrees,atan2
root=Path.cwd()/'SourceArt/Original/OathbrokenKnight/OathbrokenKnight-OneHand'
sys.path.insert(0,str(Path.cwd()/'Tools/Art/OathbrokenKnight'))
from one_hand import NAMES,LENGTH,CUTS,span
glb='glb' in sys.argv
if glb:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(root.with_suffix('.glb')))
else:bpy.ops.wm.open_mainfile(filepath=str(root.with_suffix('.blend')),use_scripts=False)
s=bpy.context.scene
rig=next(o for o in s.objects if o.type=='ARMATURE')
for tr in rig.animation_data.nla_tracks:tr.mute=True
bones=rig.pose.bones
assert set(a.name for a in bpy.data.actions)==set(NAMES.values())
def pos(n):return rig.matrix_world@bones[n].head
def skin_points(ob,ids):
    ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    return [ev.matrix_world@ev.data.vertices[i].co for i in ids]
blade=next(o for o in s.objects if 'ridged double-edged blade' in o.name)
skin=next(o for o in s.objects if o.name=='AnatomicalSkeleton')
soles={}
for side in 'RL':
    groups={g.index for g in skin.vertex_groups if g.name in ('Foot_'+side,'Toes_'+side)}
    soles[side]=[v.index for v in skin.data.vertices if any(g.group in groups and g.weight>.6 for g in v.groups)]
for k,name in NAMES.items():
    a=bpy.data.actions[name];rig.animation_data.action=a
    if a.slots:rig.animation_data.action_slot=a.slots[0]
    start,end=a.frame_range
    assert abs(end-start-LENGTH[k])<.02
    grip0=None;drift=0.;left_gap=10.;hips=[];feet={side:[] for side in 'RL'}
    free=[];tips=[];pitch=[]
    s.frame_set(int(start),subframe=start%1)
    eye=Vector((-1,-.4,.2)).normalized()
    right=Vector((0,0,1)).cross(eye).normalized();up=eye.cross(right)
    def projected(n0,n1):
        d=pos(n1+'_R')-pos(n0+'_R')
        return (d.dot(right),d.dot(up))
    arm=projected('UpperArm','LowerArm');forearm=projected('LowerArm','Hand')
    print('First-frame projection, metres (right/up)',k,arm,forearm,flush=True)
    for measured,expected in zip((*arm,*forearm),(.074,-.277,.163,.181)):
        assert abs(measured-expected)<.012,(name,measured,expected)
    bend_depth=[];contact_bends=[]
    first,a0,b0,second,c,d,join=CUTS[k]
    first_mark=round((26-a0)*span(a0,b0)/(b0-a0))
    second_mark=span(a0,b0)+join+round((26-c)*span(c,d)/(d-c))
    marked_samples={4*first_mark,4*second_mark} if k=="HV" else {4*first_mark}
    grip_mesh=next(o for o in s.objects if 'leather-bound grip' in o.name)
    def center(mesh):
        pts=skin_points(mesh,range(len(mesh.data.vertices)))
        return sum(pts,Vector())/len(pts)
    socket0=(rig.matrix_world@bones['SwordSocket'].matrix).inverted()
    grip_center=socket0@center(grip_mesh)
    shaft=(socket0@center(blade)-grip_center).normalized()
    heights=[]
    for i in range(LENGTH[k]*4+1):
        f=start+i/4;s.frame_set(int(f),subframe=f%1)
        if k=='VH' and i==44*4:
            front=Vector((0,-1,.13)).normalized()
            horizontal=Vector((0,0,1)).cross(front).normalized()
            vertical=front.cross(horizontal)
            upper=pos('LowerArm_R')-pos('UpperArm_R')
            fore=pos('Hand_R')-pos('LowerArm_R')
            mesh=skin_points(blade,range(len(blade.data.vertices)))
            tip=max(mesh,key=lambda v:(v-pos('Hand_R')).length)
            axis=tip-center(grip_mesh)
            print('025412 f133 projected arm, forearm, blade',[(v.dot(horizontal),v.dot(vertical)) for v in (upper,fore,axis)],flush=True)
            assert upper.dot(vertical)<-.17 and fore.dot(vertical)<-.14
            assert abs((upper+fore).dot(horizontal))<.09 and axis.dot(horizontal)>.07 and axis.dot(vertical)<-.22
        if k=='VH' and i==67*4:
            # Frame 68 in the review matches the owner's marked frame 162.
            # Measure the actual blade after floor constraints and export sampling.
            pts=skin_points(blade,range(len(blade.data.vertices)))
            tip=max(pts,key=lambda v:(v-pos('Hand_R')).length)
            direction=tip-center(grip_mesh)
            up=Vector((0,.13,1)).normalized()
            observed=degrees(atan2(-direction.dot(up),-direction.x))
            print('025412 f162, degrees down from screen left',observed,flush=True)
            assert abs(observed-22.4)<2,(name,observed)
            knee=pos('LowerLeg_R')
            ankle=pos('Foot_R')
            toe_z=min(pt.z for pt in skin_points(skin,soles['R']))
            lifted_z=min(pt.z for pt in skin_points(skin,soles['L']))
            shin=knee-ankle
            print('025412 f162 support foot, raised foot, shin screen vector',
                  toe_z,lifted_z,(shin.x,shin.dot(up)),flush=True)
            assert abs(toe_z)<.015 and lifted_z>.10 and shin.x>.15 and shin.dot(up)>.12
        if i in marked_samples:
            on_screen=(*projected('UpperArm','LowerArm'),*projected('LowerArm','Hand'))
            print('Marked windup',k,on_screen,flush=True)
            assert max(abs(v-goal) for v,goal in zip(on_screen,(-.153,-.206,-.216,.075)))<.012,on_screen
        shoulder,elbow,wrist=[pos(n+'_R') for n in ('UpperArm','LowerArm','Hand')]
        line=(wrist-shoulder).normalized()
        offset=elbow-shoulder-line*(elbow-shoulder).dot(line)
        bend_depth.append(-offset.z)
        inv=(rig.matrix_world@bones['SwordSocket'].matrix).inverted()
        phase_frame=(a0+(b0-a0)*(i/4)/span(a0,b0) if first=='H'
                     else c+(d-c)*(i/4-span(a0,b0)-join)/span(c,d))
        if 24<=phase_frame<=51:
            knuckles=sum((pos(n+'1_R') for n in ('Index','Middle','Ring','Little')),Vector())*.25
            palm=wrist.lerp(knuckles,.5)
            socket=inv.inverted()
            def above_shaft(point):
                rel=inv@point-grip_center
                radial=rel-shaft*rel.dot(shaft)
                return (socket.to_3x3()@radial).z
            heights.append((above_shaft(wrist),above_shaft(palm)))
        fingers=[inv@pt for bone in bones if bone.name.endswith('_R') and bone.name.startswith(('Hand','Thumb','Index','Middle','Ring','Little')) for pt in (rig.matrix_world@bone.head,rig.matrix_world@bone.tail)]
        if grip0 is None:grip0=fingers
        drift=max(drift,max((x-y).length for x,y in zip(fingers,grip0)))
        gap=(pos('Hand_L')-pos('Hand_R')).length
        left_gap=min(left_gap,gap)
        if 29<=phase_frame<=35:
            upper=elbow-shoulder;fore=wrist-elbow
            contact_bends.append(degrees(atan2(upper.cross(fore).length,upper.dot(fore))))
        if i%4==0:
            verts=skin_points(blade,range(len(blade.data.vertices)))
            # Identify the physical tip once. Imported meshes may split vertices.
            if i==0:tip_id=max(range(len(verts)),key=lambda j:(verts[j]-pos('Hand_R')).length)
            tip=verts[tip_id]
            near=min(verts,key=lambda pt:(pt-pos('Hand_R')).length)
            ray=tip-near;pitch.append(degrees(atan2(ray.z,ray.xy.length)))
            if i in marked_samples:
                rear=ray.normalized().y
                print('Blade alignment with rear axis',k,rear,flush=True)
                assert rear>.93,(name,'point should trail the hips at the marked windup',rear)
            tips.append(tip);hips.append(pos('Hips'));free.append(pos('Hand_L')-pos('Chest'))
            for side in 'RL':feet[side].append(min(x.z for x in skin_points(skin,soles[side])))
    wrist_max=max(x[0] for x in heights);palm_max=max(x[1] for x in heights)
    print('Horizontal underside',k,'samples',len(heights),'highest wrist and palm m',wrist_max,palm_max,flush=True)
    assert wrist_max<-.025 and palm_max<-.012,(name,wrist_max,palm_max)
    print('Elbow below shoulder-wrist axis',k,'min_m',min(bend_depth),'above_samples',sum(v<0 for v in bend_depth),flush=True)
    print('Contact elbow flexion',k,len(contact_bends),max(contact_bends),flush=True)
    assert max(contact_bends)<.05,(name,max(contact_bends))
    assert min(bend_depth)>-.00005,(name,'right elbow flipped above the arm axis',min(bend_depth))
    # Tip coordinates in the socket are inherited from the bind rig, not
    # necessarily +Z. Use the mesh point farthest from the hand for the floor.
    iV=round((51-CUTS[k][1])/(CUTS[k][2]-CUTS[k][1])*span(CUTS[k][1],CUTS[k][2])) if k=='VH' else span(CUTS[k][1],CUTS[k][2])+CUTS[k][-1]+round((51-CUTS[k][4])*24/30)
    f=start+iV;s.frame_set(int(f),subframe=f%1)
    verts=skin_points(blade,range(len(blade.data.vertices)))
    actual_tip=max(verts,key=lambda v:(v-pos('Hand_R')).length)
    print(name,'frames',end-start+1,'drift_mm',drift*1000,'min_wrist_gap',left_gap,'hip_advance',hips[0].y-hips[-1].y,'hip_drop',max(v.z for v in hips)-min(v.z for v in hips),'V_contact',iV+1,'V_tip',actual_tip[:],'foot_z_ranges',[(round(min(v),3),round(max(v),3)) for v in feet.values()],'free_hand_excursion',max((v-free[0]).length for v in free),flush=True)
    assert drift<.005 and left_gap>.24 and abs(actual_tip.z)<.033
    assert max(v.z for v in hips)-min(v.z for v in hips)>.33
    # At source frames 30-34 the horizontal blade traverses the body line.
    first,a,b,second,c,d,join=CUTS[k]
    def output_frame(phase,frame):
        if phase==first:return round((frame-a)*span(a,b)/(b-a))
        return span(a,b)+join+round((frame-c)*span(c,d)/(d-c))
    lo,hi=output_frame('H',30),output_frame('H',34)
    if k=='VH':
        # The owner's arrow describes travel across the frontal camera, not tip orientation.
        # These frames start at source frame 169 and follow the visible horizontal release.
        lo,hi=73,77
        moving_points=tips[lo:hi+1]
        xs=[v.x for v in moving_points]
        print('Right-to-left tip x by frame',list(zip(range(lo+1,hi+2),xs)),flush=True)
        assert all(a>b for a,b in zip(xs,xs[1:])) and xs[0]-xs[-1]>1.0
    horizontal=(tips[hi]-tips[lo]).xy.length
    vert=tips[output_frame('V',47)].z-tips[iV].z
    print('Planes',k,'horizontal travel',horizontal,'blade pitch',pitch[lo:hi+1],'vertical drop',vert,flush=True)
    assert horizontal>1 and max(abs(x) for x in pitch[lo:hi+1])<10 and vert>1

