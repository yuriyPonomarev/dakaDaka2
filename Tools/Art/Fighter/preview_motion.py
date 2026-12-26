"""Bake measured 30 Hz poses from Fighter.blend and make a silent dual-view authoring preview.

Launch via Invoke-Blender.ps1 Tools/Art/Fighter/preview_motion.py R01
Rendering child needs Python with moderngl, Pillow, numpy, imageio-ffmpeg.
"""
import json
import sys
import tempfile
import subprocess
from pathlib import Path
import numpy as np

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
SRC = ROOT / 'SourceArt/Original/Fighter'
LOG = ROOT / 'Logs/acceptance/fighter-2412'
FPS = 30
SHOW = [('Idle_SwordShield', .8), ('Guard_Raise', 0), ('Guard_Hold', .5),
        ('Block_Mid', 0), ('Guard_Lower', 0), ('Idle_SwordShield', .4),
        ('Attack_01', 0), ('Attack_02', 0), ('Attack_03', 0),
        ('Idle_SwordShield', .5), ('Walk_F',0), ('Walk_F',0), ('Run_F',0), ('Run_F',0),
        ('Crouch_In',0), ('Crouch_Idle',.7), ('Crouch_Out',0),
        ('Idle_SwordShield',.5), ('Attack_01',0), ('Recover_01',0), ('Idle_SwordShield',.5)]
COMPARE = {**{f'Attack_0{i}': f'AM_ArmingSword_Stand_Attack_0{i}' for i in [1,2,3]},
           **{'Block_'+k:'AM_ArmingSword_Block_'+k for k in ('Weak','Mid','Heavy')},
           'Idle_SwordShield':'AS_ArmingSword_Stand_Idle'}


def sample_sticks(arm,folder):
    import bpy
    from mathutils import Vector as V
    from skeleton import basis
    from motion import SIDES
    folder.mkdir(exist_ok=True,parents=True)
    js = ['pelvis','spine_03','head']+[n+'_'+s for _,s in SIDES for n in
                        ('upperarm','lowerarm','hand','thigh','calf','foot')]
    bones = arm.pose.bones
    inv = {n:arm.data.bones[n].matrix_local.inverted() for n in js}
    for action in bpy.data.actions:
        name = action.name.removeprefix('A_Fighter_')
        if not action.name.startswith('A_Fighter_'):
            continue
        arm.animation_data.action = action
        frames = []
        for f in range(1, int(action.frame_range[1])+1, 2):
            bpy.context.scene.frame_set(f)
            axes = {}
            for s,k in SIDES:
                h = 'hand_'+k
                m = bones[h].matrix @ inv[h]
                up = m.to_quaternion() @ V((0,1,0))
                axes[h] = {'up':list(up)}
                if s==1:
                    start = m @ basis(s)[4]
                    weapon = {'grip':list(start*100), 'tip':list((start+up*.95)*100)}
            frames.append(dict(t=(f-1)/60,p=[list(bones[n].head*100) for n in js],
                               weapon=weapon, axes=axes))
        label = COMPARE.get(name,name)
        (folder/(label+'.json')).write_text(json.dumps(dict(clip=label,joints=js,frames=frames,
                     source='Blender/Fighter: '+name,hz=FPS,weapon_lines=[['grip','tip']])))



def contact_pass(arm,folder):
    """Check all four combinations of blade, disc, sleeve/cuirass and visible kit at 120 Hz."""
    import bpy
    from mathutils.bvhtree import BVHTree
    from skeleton import basis
    results = {}
    objects = ['Sword','Shield','Chest','Legs','Belt','Head','Back','Portrait','Feet']
    for clip in ['Attack_01','Attack_02','Attack_03','Recover_01','Recover_02']:
        arm.animation_data.action = bpy.data.actions['A_Fighter_'+clip]
        graph = bpy.context.evaluated_depsgraph_get()
        hits = {}
        near = (10.,0.)
        n = 2*int(arm.animation_data.action.frame_range[1])-1
        for k in range(n):
            bpy.context.scene.frame_set(1+k//2, subframe=(k%2)/2)
            trees = {name:BVHTree.FromObject(bpy.data.objects[name],graph) for name in objects}
            for i,a in enumerate(objects[:2]):
                for b in objects[i+1:]:
                    if trees[a].overlap(trees[b]):
                        hits.setdefault(a+'_'+b,[]).append(k/120)
            b = arm.pose.bones['hand_r']
            m = b.matrix @ b.bone.matrix_local.inverted()
            _,_,_,axis,h = basis(1)
            start = m @ h
            d = m.to_quaternion() @ axis
            # Sampling along the blade axis supplements the full triangle overlap check.
            dist = min(trees['Shield'].find_nearest(start+d*(j/100))[3] for j in range(-10,96))
            near = min(near, (dist,k/120))
        results[clip] = dict(samples=n, collisions=hits, axis_to_shield_mm=1000*near[0],local_sec=near[1])
    (folder/'combat120.json').write_text(json.dumps(results,indent=2))
    print('Combat 120Hz:',[(name,entry['collisions'].keys()) for name,entry in results.items()],flush=True)


def capture(ver, rig=False):
    import bpy
    from mathutils.bvhtree import BVHTree
    sys.path.insert(0,str(HERE))
    import motion
    import skeleton
    if rig:
        arm = skeleton.create()
        motion.build(arm)
    else:
        bpy.ops.wm.open_mainfile(filepath=str(SRC/'Fighter.blend'))
        arm = bpy.data.objects['Armature']
        if '--rebuild' in sys.argv:
            for a in list(bpy.data.actions):
                bpy.data.actions.remove(a,do_unlink=True)
            motion.build(arm)
    folder = LOG/ver
    folder.mkdir(exist_ok=True,parents=True)
    sample_sticks(arm,folder/'sticks')
    if rig:return
    contact_pass(arm,folder)
    objs = [o for o in bpy.context.scene.objects if o.type=='MESH' and not o.hide_render and not o.hide_get()]
    print('SHOWING', [o.name for o in objs],flush=True)
    edges = {}
    uvs,positions,labels,stamps,eyes = [],[],[],[],[]
    support = {}
    angle_err, drift = 0.,0.
    clips = []
    collision = ['sec\tclip\tobject1\tobject2\ttriangles']
    for name,dur in SHOW:
        action = bpy.data.actions['A_Fighter_'+name]
        arm.animation_data.action = action
        count = round(dur*FPS) if dur else round((action.frame_range[1]-1)/2)
        clips.append([name,len(labels)/FPS,(len(labels)+count)/FPS])
        for k in range(count):
            bpy.context.scene.frame_set(1+2*k)
            graph = bpy.context.evaluated_depsgraph_get()
            meshpos=[]
            trees={}
            for obj in objs:
                ob = obj.evaluated_get(graph)
                me = ob.data
                if obj.name not in edges:
                    me.calc_loop_triangles()
                    i = np.empty(3*len(me.loop_triangles),np.int32)
                    me.loop_triangles.foreach_get('vertices',i)
                    idx = np.empty_like(i)
                    me.loop_triangles.foreach_get('loops',idx)
                    uv = np.empty(2*len(me.loops),np.float32)
                    me.uv_layers.active.data.foreach_get('uv',uv)
                    uvs.append(uv.reshape(-1,2)[idx])
                    edges[obj.name] = i
                vec = np.empty(3*len(me.vertices),np.float32)
                me.vertices.foreach_get('co',vec)
                mat = np.array(ob.matrix_world, np.float32)
                pts = vec.reshape(-1,3) @ mat[:3,:3].T + mat[:3,3]
                meshpos.append(pts[edges[obj.name]])
                trees[obj.name] = BVHTree.FromObject(obj,graph)
            for prop in ['Sword','Shield']:
                if prop in trees:
                    for part,tree in trees.items():
                        if part==prop or part=='Hands':continue
                        hit = trees[prop].overlap(tree)
                        if hit:collision.append(f'{len(labels)/FPS:.3f}\t{name}\t{prop}\t{part}\t{len(hit)}')
            from mathutils import Vector
            from math import radians, pi, degrees
            for sign, side in motion.SIDES:
                b = arm.pose.bones['hand_'+side]
                m = b.matrix @ b.bone.matrix_local.inverted()
                knuckle = arm.pose.bones['middle_01_'+side].head
                axis = m.to_quaternion() @ Vector((0,1,0))
                angle_err = max(angle_err,abs(90-degrees(axis.angle(knuckle-b.head))))
                drift = max(drift,(m.inverted() @ knuckle - arm.data.bones['middle_01_'+side].head_local).length)
                if name in ('Walk_F', 'Run_F'):
                    n = 1.5 if name=='Walk_F' else 4.3
                    phase = (k/count+(.5 if sign==1 else 0))%1.
                    if phase<=(.56 if name=='Walk_F' else .29):
                        foot = arm.pose.bones['foot_'+side]
                        point = (foot.matrix @ foot.bone.matrix_local.inverted()) @ Vector((.145*sign,.057,0))
                        point.y += n*phase*count/FPS
                        support.setdefault(name+'_'+side,[]).append(list(point))
            eyes.append(tuple(arm.pose.bones['head'].head))
            positions.append(np.concatenate(meshpos))
            labels.append(name)
            stamps.append(k/FPS)
    metrics = dict(grip_max_mm=drift*1000,middle_vs_shaft_error_deg=angle_err,
        stance={k:dict(n=len(p),drift_mm=float(np.linalg.norm(np.ptp(p,axis=0))*1000),
                       floor_mm=float(np.abs(np.array(p)[:,2]).max()*1000)) for k,p in support.items()})
    (folder/'contacts.json').write_text(json.dumps(metrics,indent=2))
    (folder/'timeline.json').write_text(json.dumps(clips,indent=2))
    (folder/'overlap.tsv').write_text('\n'.join(collision))
    print('Contact lines:',len(collision)-1,*collision[1:5],flush=True)
    with tempfile.TemporaryDirectory() as td:
        file = Path(td)/'frames.npz'
        np.savez(file,xyz=np.array(positions),uv=np.concatenate(uvs),
                 labels=np.array(labels),stamps=np.array(stamps),eyes=np.array(eyes))
        subprocess.run(['python',str(Path(__file__)),str(file),ver],check=True)


def render(file,ver):
    import imageio_ffmpeg as ff
    from PIL import Image,ImageDraw,ImageFont
    import moderngl as gl
    W,H=1600,856
    data=np.load(file)
    ctx=gl.create_standalone_context()
    frame=ctx.simple_framebuffer((W,H),components=3,samples=4)
    flat=ctx.simple_framebuffer((W,H),components=3)
    program=ctx.program(vertex_shader="""#version 330
        uniform mat3 view;
        uniform vec3 aim;
        uniform vec2 scale;
        in vec3 position;
        in vec2 uv;
        out vec2 tex;
        out vec3 pos;
        void main(){
            pos=position;
            tex=uv;
            vec3 p=view*(position-aim);
            gl_Position=vec4(p.xy*scale,-p.z*.06,1);
        }""",fragment_shader="""#version 330
        uniform sampler2D col;
        uniform sampler2D props;
        uniform vec3 eye;
        uniform int shadow;
        uniform float track;
        in vec2 tex;
        in vec3 pos;
        out vec4 pixel;
        void main(){
            if(tex.x<0.){
                vec2 p=pos.xy+vec2(0.,track);
                vec2 grid=abs(fract(p*4.-.5)-.5)/fwidth(p*4.);
                float line=1.-min(min(grid.x,grid.y),1.);
                float dist=length(pos.xy*vec2(.65,.48));
                pixel=vec4(mix(vec3(.26,.29,.315)+.045*line,vec3(.113,.145,.173),smoothstep(.2,2.4,dist))*(.72+.28*smoothstep(.03,.46,dist)),1.);
                return;
            }
            if(shadow==1){
                pixel=vec4(.103,.134,.15,1.);
                return;
            }
            vec3 N=normalize(cross(dFdx(pos),dFdy(pos)));
            vec3 albedo=pow(texture(col,tex).rgb,vec3(2.2));
            vec3 m=texture(props,tex).rgb;
            vec3 key=normalize(vec3(.75,.7,1.3));
            vec3 rim=normalize(vec3(-.75,-.53,.39));
            vec3 H=normalize(eye+key);
            float diff=max(0.,dot(N,key));
            float spec=pow(max(0.,dot(N,H)),mix(78.,4.,m.g));
            vec3 supply=mix(vec3(.08),albedo*1.35,m.b);
            vec3 light=albedo*(.48+.92*diff+max(0.,N.z)*.22)+supply*spec*2.15;
            light+=vec3(.28,.39,.45)*pow(max(0.,dot(N,rim)),3.);
            light+=vec3(.13,.11,.08)*pow(1.-clamp(dot(N,eye),0.,1.),4.);
            pixel=vec4(pow(light*m.r,vec3(.4545)),1.);
        }""")
    for slot,(name,attr) in enumerate([('BaseColor','col'),('ORM','props')]):
        img=Image.open(SRC/'Textures'/('Fighter_'+name+'.png')).convert('RGB').transpose(Image.Transpose.FLIP_TOP_BOTTOM)
        texture=ctx.texture(img.size,3,img.tobytes())
        texture.build_mipmaps()
        texture.use(slot)
        program[attr].value=slot
        # The context needs both textures to stay live.
        if slot==0:
            diffuse=texture
    uv=data['uv'].astype('f4')
    uvbuf=ctx.buffer(uv.tobytes())
    xyzbuf=ctx.buffer(reserve=len(uv)*12)
    model=ctx.vertex_array(program,[(xyzbuf,'3f','position'),(uvbuf,'2f','uv')])
    plane=np.array([[x,y,-.007,-1,-1] for x,y in [(-20,-20),(20,-20),(20,20),(20,20),(-20,20),(-20,-20)]],dtype='f4')
    floor=ctx.simple_vertex_array(program,ctx.buffer(plane.tobytes()),'position','uv')
    out=LOG/(ver+'.mp4')
    writer=ff.write_frames(str(out),(W,H),fps=FPS,macro_block_size=1,codec='libx264',quality=8,output_params=['-movflags','+faststart'])
    if not ver.startswith("Probe"):writer.send(None)
    fonts=[ImageFont.truetype('C:/Windows/Fonts/'+name+'.ttf',sz) for name,sz in [('segoeuib',22),('consola',19),('segoeui',18)]]
    ctx.enable(gl.DEPTH_TEST)
    walk=0.
    positions=data['xyz']
    for i,(p,label,t) in enumerate(zip(positions,data['labels'],data['stamps'])):
        if label in ['Walk_F','Run_F']:walk+=(1.5 if label=='Walk_F' else 4.3)/FPS
        program['track'].value=walk
        frame.use()
        frame.clear(.113,.145,.173,1.)
        for j,yaw in enumerate([24,89]):
            a,b=np.radians(yaw),np.radians(7)
            eye=np.array([np.sin(a)*np.cos(b),np.cos(a)*np.cos(b),np.sin(b)])
            right=np.array([-np.cos(a),np.sin(a),0])
            up=np.cross(eye,right)
            view=np.array([right,up,eye],dtype='f4')
            program['eye'].value=tuple(eye)
            program['view'].write(view.T.copy().tobytes())
            program['aim'].value=(0.,.28 if j else .142,1.17)
            program['scale'].value=(2/2.63,2/2.71)
            ctx.viewport=(j*W//2,32,W//2,H-62)
            program['shadow'].value=0
            floor.render()
            shadow=p.copy()
            shadow[:,:2]-=shadow[:,2:]*.36
            shadow[:,2]=-.003
            xyzbuf.write(shadow.tobytes())
            program['shadow'].value=1
            model.render()
            xyzbuf.write(p.tobytes())
            program['shadow'].value=0
            model.render()
        ctx.copy_framebuffer(flat,frame)
        im=Image.frombytes('RGB',(W,H),flat.read(components=3)).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
        d=ImageDraw.Draw(im)
        d.rectangle((0,0,W,43),fill='#132127')
        d.rectangle((0,H-40,W,H),fill='#132127')
        d.line((800,44,800,H-40),fill='#475864',width=1)
        d.text((22,6),'FIGHTER   /   '+ver,fill='#D8AF76',font=fonts[0])
        d.text((226,7),'BLENDER    •    АВТОРСКОЕ ПРЕВЬЮ',fill='#DEE3DE',font=fonts[2])
        d.text((823,6),label,fill='white',font=fonts[0])
        d.text((1340,9),f'{t:.3f} с    {i/FPS:06.3f} с',font=fonts[1],fill='#D8AF76')
        d.text((22,H-33),'Три четверти   /   правая рука',fill='#DFE4E2',font=fonts[2])
        d.text((822,H-33),'Профиль   /   опора и досягаемость',fill='#DFE4E2',font=fonts[2])
        if i in (0,35,59,110,115,117,131,144,167,264,410):
            im.resize((1000,535)).save(LOG/ver/(str(i)+'.jpg'),quality=92)
        if not ver.startswith("Probe"):writer.send(im.tobytes())
    writer.close()
    print(out,len(positions)/FPS)


if __name__=='__main__':
    if '--' in sys.argv:
        args=sys.argv[sys.argv.index('--')+1:]
        capture(args[0],'rig' in args)
    else:
        render(*sys.argv[1:])

