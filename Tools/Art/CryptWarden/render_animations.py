"""Render every fitted clip at source speed in one labeled MP4."""
import json
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.path.insert(0,str(Path(__file__).resolve().parent))
from animate import ASSETS, GROUPS, PROOF, set_action

WIDTH, HEIGHT = 960, 640
FPS = 30
bpy.ops.wm.open_mainfile(filepath=str(ASSETS/'CryptWarden-Animated.blend'),use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects['Crypt_Warden']
sword = bpy.data.objects['SwordSocket']
shield = bpy.data.objects['ShieldSocket']
camera = scene.camera
scene.render.resolution_x, scene.render.resolution_y = WIDTH, HEIGHT
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'JPEG'
scene.render.image_settings.quality = 92
scene.eevee.taa_render_samples = 10
scene.render.use_file_extension = True
camera.data.type = 'ORTHO'
scene.view_settings.exposure = -.12

pilot = '--pilot' in sys.argv
refresh = '--refresh-shield' in sys.argv
if refresh:
    inputs = ASSETS.parents[1] / 'LocalOnly/Models/CryptWarden'
    frame_list = (Path(sys.argv[sys.argv.index('--refresh-frames')+1])
                  if '--refresh-frames' in sys.argv else inputs/'corrected-reel-frames.json')
    original = (Path(sys.argv[sys.argv.index('--refresh-from')+1]).resolve()
                if '--refresh-from' in sys.argv else inputs/'before-shield-clearance.blend')
    corrected = {name:set(frames) for name,frames in json.loads(frame_list.read_text()).items()}
else:
    corrected = {}
current={name:bpy.data.actions[name] for _,group in GROUPS for name in group}
prior={}
if refresh:
    names=sorted(corrected)
    with bpy.data.libraries.load(str(original),link=False) as (data,loaded):
        loaded.actions=names
    prior=dict(zip(names,loaded.actions))

pictures = PROOF/('pilot' if pilot else 'frames')
pictures.mkdir(parents=True,exist_ok=True)
ordered, spans = [], []
for category, names in GROUPS:
    for name in names:
        action=current[name]
        set_action(rig,prior.get(name,action))
        last=round(action.frame_range[1])
        steps=range(1,last+1,2)
        if pilot:
            steps=sorted({1,last,1+(last-1)//4,1+(last-1)//2,1+(last-1)*3//4})
        direction=Vector((-.5,-1,.24))
        if name.startswith(('Walk_','Slow_Orc','Run')) or name in ('Dead','Shot_and_Slow_Fall_Backward'):
            direction=Vector((-.83,-1,.30))
        if name.startswith('Weapon_Combo'):
            direction=Vector((-.70,-1,.34))
        direction.normalize()
        basis=(-direction).to_track_quat('-Z','Y').to_matrix()
        right,up = basis.col[0],basis.col[1]
        hips=[]
        frames=list(steps)
        # Keep one camera scale per take. The floor still gives the walk
        # and charge visible relative travel in the tracking shot.
        max_rel=0.
        for f in frames:
            scene.frame_set(f)
            hip=rig.matrix_world@rig.pose.bones['Hips'].head
            hips.append(hip)
            target=Vector((hip.x,hip.y,1.04))
            points=[rig.matrix_world@rig.pose.bones[b].head for b in
                    ('Head','Hand_R','Hand_L','Foot_R','Foot_L','Toes_L','Toes_R')]
            points.extend((sword.matrix_world@Vector((0,0,.864)),
                           shield.matrix_world@Vector((.33,.10,-.04)),
                           shield.matrix_world@Vector((-.33,.10,-.04))))
            for point in points:
                offset=point-target
                max_rel=max(max_rel,abs(offset.dot(right))+.18,(abs(offset.dot(up))+.18)*WIDTH/HEIGHT)
        camera.data.ortho_scale=max(3.68,2*max_rel)
        if name in ('Dead','Shot_and_Slow_Fall_Backward'):
            camera.data.ortho_scale=max(camera.data.ortho_scale,3.96)
        first=len(ordered)+1
        if name in prior:
            set_action(rig,action)
        regenerated=0
        for index,f in enumerate(frames):
            scene.frame_set(f)
            local=hips[max(0,index-3):index+4]
            pivot=sum(local,Vector())/len(local)
            target=Vector((pivot.x,pivot.y,1.04))
            camera.location=target+direction*6
            camera.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler()
            dst=pictures/(f'{name}-{f:04d}.jpg' if pilot else f'{len(ordered)+1:05d}.jpg')
            scene.render.filepath=str(dst)
            if not refresh or not dst.exists() or f in corrected.get(name,()):
                bpy.ops.render.render(write_still=True)
                regenerated+=1
            ordered.append(dst.name)
        if not pilot:
            ordered.extend([ordered[-1]]*8)
        spans.append({'clip':name,'category':category,'first':first,'end':len(ordered)+1})
        print('REEL',name,len(frames),len(ordered),'rendered',regenerated,flush=True)

if not pilot:
    edit=bpy.data.scenes.new('Crypt Warden | all fitted clips')
    edit.render.resolution_x,edit.render.resolution_y=WIDTH,HEIGHT
    edit.render.resolution_percentage=100
    edit.render.fps,edit.render.fps_base=FPS,1
    edit.frame_start,edit.frame_end=1,len(ordered)
    strips=edit.sequence_editor_create().strips
    images=strips.new_image('Warden takes',str(pictures/ordered[0]),channel=1,frame_start=1)
    for file in ordered[1:]:
        images.elements.append(file)
    images.frame_final_duration=len(ordered)

    def text(content,channel,start,end,y,size,color):
        title=strips.new_effect(name=content,type='TEXT',channel=channel,frame_start=start,length=end-start)
        title.text=content
        title.location=(.037,y)
        title.anchor_x='LEFT'
        title.font_size=size
        title.color=color
        title.use_shadow=True

    for i,span in enumerate(spans,1):
        first,end=span['first'],span['end']
        text(f"CRYPT WARDEN   /   {span['category'].upper()}   /   {i:02d} OF {len(spans)}",
             2,first,end,.948,17,(.91,.75,.50,1))
        text(span['clip'].replace('_',' '),3,first,end,.892,28,(1,.978,.922,1))

    edit.render.image_settings.media_type='VIDEO'
    edit.render.image_settings.file_format='FFMPEG'
    edit.render.ffmpeg.format='MPEG4'
    edit.render.ffmpeg.codec='H264'
    edit.render.ffmpeg.constant_rate_factor='HIGH'
    edit.render.filepath=str(PROOF/'CryptWarden-All-Animations.mp4')
    bpy.ops.render.render(animation=True,scene=edit.name)

    if refresh:
        assert sum(len(frames) for frames in corrected.values())>0
    output={'fps':FPS,'frames':len(ordered),'seconds':len(ordered)/FPS,'clips':spans}
    (PROOF/'video-timeline.json').write_text(json.dumps(output,indent=2)+'\n',encoding='utf-8')
