"""Review extension and palm placement on the two actual contact frames."""
import bpy
from pathlib import Path
from mathutils import Vector as V
from math import degrees,cos,sin,radians
from mathutils.bvhtree import BVHTree
root=Path.cwd()
bpy.ops.wm.open_mainfile(filepath=str(root/'SourceArt/Original/OathbrokenKnight/OathbrokenKnight-Motion.blend'),use_scripts=False)
s=bpy.context.scene;r=next(o for o in s.objects if o.type=='ARMATURE')
out=root/'Docs/Art/References/OathbrokenKnight';cam=s.camera
s.cycles.samples=12;s.cycles.use_denoising=True;s.render.image_settings.file_format='PNG'
b=r.pose.bones
def head(n):return r.matrix_world@b[n].head
def points(ob):
    ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    return [ev.matrix_world@v.co for v in ev.data.vertices]
for name,f,short in [('Heavy Horizontal',50,'Sweep'),('Overhead Ground Strike',62,'Slam')]:
    r.animation_data.action=bpy.data.actions[name];s.frame_set(f)
    steel=points(next(o for o in s.objects if 'ridged double-edged blade' in o.name))
    tip=sum(steel[-8:],V())/8;guard=sum(steel[:8],V())/8
    hilt=(guard-tip).normalized()
    radial=[]
    for side in 'RL':
        u=head('LowerArm_'+side)-head('UpperArm_'+side);v=head('Hand_'+side)-head('LowerArm_'+side)
        knuckles=sum((head(d+'1_'+side) for d in ('Index','Middle','Ring','Little')),V())/4
        d=knuckles-guard
        heel=head('Hand_'+side)-guard
        heel=heel-hilt*heel.dot(hilt)
        delta=d-hilt*d.dot(hilt)-heel
        radial.append((heel+delta*max(0,min(1,-heel.dot(delta)/delta.length_squared))).normalized())
        print('ATTACK',short,side,'elbow_deg',round(degrees(u.angle(v)),3),'hand_from_guard_m',round(d.dot(hilt),3),'wrist_deg',round(degrees(v.angle(knuckles-head('Hand_'+side))),2))
    print('SIDES',short,'palm_contacts_deg',degrees(radial[0].angle(radial[1])),'tip_z',tip.z)
    for close in (False,True):
        s.objects['Studio floor'].hide_render=close
        if close:
            focus=guard+hilt*.15
            # Choose a side view with both actual fists visible and the grip
            # projected at full length. Ray-test fingers against the fitted kit.
            vs=[];fs=[]
            for ob in s.objects:
                if ob.type!='MESH' or ob.name=='Studio floor':continue
                ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
                off=len(vs)
                vs.extend(ev.matrix_world@v.co for v in ev.data.vertices)
                fs.extend(tuple(off+j for j in face.vertices) for face in ev.data.polygons)
            tree=BVHTree.FromPolygons(vs,fs)
            best=-1e6
            for yaw in range(0,360,12):
                for z in (.18,.42,.70):
                    look=V((cos(radians(yaw)),sin(radians(yaw)),z)).normalized()
                    score=0.
                    for side in 'RL':
                        visible=0.
                        for finger in ('Thumb','Index','Middle','Ring','Little'):
                            for j in (1,2):
                                k=head(finger+str(j)+'_'+side)
                                hit=tree.ray_cast(k+look*3,-look,3)[0]
                                if hit and (hit-k).length<.019:visible+=1
                        score+=visible+min(visible,5)*2
                    score-=11*abs(look.dot(hilt))+2*max(0,look.y)
                    if score>best:best=score;direction=look
            scale=.52
        else:
            direction=V((.94,-.69,.30)).normalized()
            cloud=points(s.objects['AnatomicalSkeleton'])+steel
            quat=(-direction).to_track_quat('-Z','Y')
            right=quat@V((1,0,0));up=quat@V((0,1,0))
            xx=[p.dot(right) for p in cloud];yy=[p.dot(up) for p in cloud]
            focus=right*((min(xx)+max(xx))/2)+up*((min(yy)+max(yy))/2)
            scale=max(max(xx)-min(xx),(max(yy)-min(yy))*1.4)*1.17
        cam.location=focus+direction*(.60 if close else 5);cam.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler();cam.data.ortho_scale=scale
        s.render.resolution_x=700;s.render.resolution_y=500;s.render.resolution_percentage=100
        s.render.filepath=str(out/(short+('-grip' if close else '-reach')+'.png'))
        bpy.ops.render.render(write_still=True)

