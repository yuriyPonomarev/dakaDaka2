"""Render the six Blender actions, then encode the actual frames with the VSE."""
import bpy
from mathutils import Vector as V
from pathlib import Path
from math import ceil
import sys
solo='onehand' in sys.argv
combo='combos' in sys.argv or solo
root=Path.cwd()
source=root/'SourceArt/Original/OathbrokenKnight/OathbrokenKnight-Motion.blend'
folder=root/'Logs/ai-pipeline/oathbroken-knight/motion-final'
if combo:
    source=source.with_name('OathbrokenKnight-Combos.blend')
    folder=folder.with_name('mixed-combos')
if solo:
    source=source.with_name('OathbrokenKnight-OneHand.blend')
    folder=folder.with_name('one-hand-guard')
folder.mkdir(exist_ok=True)
dest=root/'Docs/Art/References/OathbrokenKnight'
bpy.ops.wm.open_mainfile(filepath=str(source),use_scripts=False)
s=bpy.context.scene
rig=next(o for o in s.objects if o.type=='ARMATURE')
home=rig.location.copy()
s.render.engine='CYCLES'
s.cycles.samples=5
s.render.use_persistent_data=True
devices=bpy.context.preferences.addons['cycles'].preferences
try:
    devices.compute_device_type='OPTIX';devices.refresh_devices()
    available=[d for d in devices.devices if d.type=='OPTIX']
    if available:
        for d in devices.devices:d.use=d.type=='OPTIX'
        s.cycles.device='GPU'
except (RuntimeError,TypeError):pass
s.cycles.use_denoising=True
s.render.resolution_x=672;s.render.resolution_y=480;s.render.resolution_percentage=100
s.render.image_settings.file_format='JPEG';s.render.image_settings.quality=93
s.objects['Studio floor'].hide_render=True
def matte(name,color):
    m=bpy.data.materials.new(name);m.diffuse_color=(*color,1);return m
bpy.ops.mesh.primitive_plane_add(size=200)
bpy.context.object.data.materials.append(matte('Stone floor',(.16,.145,.129)))
mesh=bpy.data.meshes.new('Floor joints');verts=[];faces=[]
for n in range(-9,10):
    v=n*.65
    for row in [((v,-6),(v+.003,-6),(v+.003,6),(v,6)),((-6,v),(6,v),(6,v+.003),(-6,v+.003))]:
        i=len(verts);verts.extend((x,y,.0008) for x,y in row);faces.append((i,i+1,i+2,i+3))
mesh.from_pydata(verts,[],faces);mesh.update()
lines=bpy.data.objects.new('Floor joints',mesh);s.collection.objects.link(lines)
mesh.materials.append(matte('Stone joints',(.085,.08,.073)))
camera=s.camera
def view(focus,direction,scale):
    focus=V(focus);direction=V(direction).normalized()
    camera.location=focus+direction*7
    camera.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler()
    camera.data.type='ORTHO';camera.data.ortho_scale=scale
fps=16
takes=[
 ('Shambling Sword Drag','РҐРѕРґСЊР±Р° В· РјРµС‡ РІРѕР»РѕС‡РёС‚СЃСЏ Р·Р° СЃРїРёРЅРѕР№',2,(-.05,-.36,1.25),(-.90,-.48,.20),3.95),
 ('Heavy Horizontal','РўСЏР¶С‘Р»С‹Р№ РіРѕСЂРёР·РѕРЅС‚Р°Р»СЊРЅС‹Р№ СѓРґР°СЂ',1,(.015,-.18,1.02),(.32,-1,.35),3.40),
 ('Overhead Ground Strike','Р’РµСЂС‚РёРєР°Р»СЊРЅС‹Р№ СѓРґР°СЂ Рѕ Р·РµРјР»СЋ',1,(0,-.32,1.46),(-.86,-.72,.27),4.65),
 ('Hit Reaction','Р РµР°РєС†РёСЏ РЅР° РїРѕРїР°РґР°РЅРёРµ',1,(0,-.18,1.04),(-.30,-1,.23),3.25),
 ('Death','РЎРјРµСЂС‚СЊ',1,(0,-.02,.88),(-.50,-1,.42),3.30),
 ('Dead State','РњС‘СЂС‚РІС‹Р№ СЃС‚РµР№С‚',1,(0,-.02,.88),(-.50,-1,.42),3.30)]
if combo:
    fps=24
    view_setup=(1,(0,-.45,1.29),(-.94,-.58,.22),4.60)
    takes=[('Combo Horizontal to Vertical','РњРµС‡РЅРёРє В· РіРѕСЂРёР·РѕРЅС‚Р°Р»СЊРЅС‹Р№ в†’ РІРµСЂС‚РёРєР°Р»СЊРЅС‹Р№',*view_setup),
           ('Combo Vertical to Horizontal','РњРµС‡РЅРёРє В· РІРµСЂС‚РёРєР°Р»СЊРЅС‹Р№ в†’ РіРѕСЂРёР·РѕРЅС‚Р°Р»СЊРЅС‹Р№',*view_setup)]
if solo:
    sys.path.insert(0,str(root/'Tools/Art/OathbrokenKnight'))
    from one_hand import NAMES
    takes=[(NAMES[k],row[1],1,(0,-.77,1.10),(-1,-.40,.20),4.55) for k,row in zip(NAMES,takes)]
encode_only='encode' in sys.argv
selected={value[5:] for value in sys.argv if value.startswith('take=')}
labels=[];index=1
for name,label,repeats,focus,direction,scale in takes:
    action=bpy.data.actions[name]
    rig.animation_data.action=action
    if solo and name==NAMES['VH']:
        direction=(0,-1,.13)
        scale=3.95
    view(focus,direction,scale)
    span=int(action.frame_range[1])-1
    count=round(span*repeats*fps/24)+(1 if combo else 0)
    labels.append((index,index+count,label))
    for i in range(count):
        elapsed=i*24/fps
        time=(elapsed%span if repeats>1 else elapsed)+1
        rig.location=home.copy()
        if repeats>1:rig.location.y-=elapsed/24*.245/(.65*2.5)
        s.frame_set(int(time),subframe=time%1)
        if solo:
            # Follow the travelling subject like the reference camera. Keep the
            # entire blade and both foot plants visible through the low finish.
            hips=rig.matrix_world@rig.pose.bones['Hips'].head
            if name==takes[0][0] and i==0 and not encode_only and (not selected or name in selected):
                # Match the annotated shoulder's image-space height, keeping
                # sufficient space to the left for this character's longer blade.
                s.render.resolution_x=600;s.render.resolution_y=540
                shoulder=rig.matrix_world@rig.pose.bones['UpperArm_R'].head
                eye=V(direction).normalized();right=V((0,0,1)).cross(eye).normalized()
                up=eye.cross(right);width=2.85;height=width*540/600
                focus_guard=shoulder-right*.07*width-up*.15*height
                view(focus_guard,direction,width)
                s.render.filepath=str(folder/'guard-close.jpg')
                bpy.ops.render.render(write_still=True)
                s.render.resolution_x=672;s.render.resolution_y=480
            view((0,hips.y*.76-.35,1.14),direction,scale)
        s.render.filepath=str(folder/f'{index:04}.jpg')
        if not encode_only and (not selected or name in selected or not Path(s.render.filepath).is_file()) and ('attacks' not in sys.argv or name in ('Heavy Horizontal','Overhead Ground Strike') or not Path(s.render.filepath).is_file()):
            if name=='Dead State' and i>0:
                import shutil
                shutil.copyfile(folder/f'{index-1:04}.jpg',s.render.filepath)
            else:bpy.ops.render.render(write_still=True)
        index+=1
    print('REVIEW',name,count,flush=True)
if combo:
    sys.path.insert(0,str(root/'Tools/Art/OathbrokenKnight'))
    from combo_review import encode
    encode(folder,dest,labels,one_hand=solo,selected={key for key,name in NAMES.items() if name in selected} if solo else None)
    raise SystemExit(0)
s=bpy.data.scenes.new('Motion montage')
bpy.context.window.scene=s
s.render.resolution_x=672;s.render.resolution_y=480;s.render.resolution_percentage=100
s.render.fps=fps;s.frame_start=1;s.frame_end=index-1
s.view_settings.view_transform='Standard'
ed=s.sequence_editor_create()
seq=ed.strips.new_image('Motion review',str(folder/'0001.jpg'),channel=1,frame_start=1)
for i in range(2,index):seq.elements.append(f'{i:04}.jpg')
for start,end,label in labels:
    strip=ed.strips.new_effect(name=label,type='TEXT',channel=2,frame_start=start,length=end-start)
    strip.text=label
    strip.font_size=21
    strip.location=(.5,.045)
    strip.use_shadow=True
    strip.color=(.98,.97,.94,1)
s.render.image_settings.media_type='VIDEO'
s.render.image_settings.file_format='FFMPEG'
s.render.ffmpeg.format='MPEG4';s.render.ffmpeg.codec='H264'
s.render.ffmpeg.constant_rate_factor='HIGH'
s.render.filepath=str(dest/'OathbrokenKnight-Motion.mp4')
if 'excerpt' not in sys.argv:
    bpy.ops.render.render(animation=True)
s.frame_start=labels[1][0]
s.frame_end=labels[2][1]-1
s.render.filepath=str(dest/'OathbrokenKnight-Attacks.mp4')
bpy.ops.render.render(animation=True)

