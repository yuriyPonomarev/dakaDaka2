"""Blender review of the original set. --pilot renders silhouettes before recording."""
import json
from pathlib import Path
import sys
import bpy
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
from original_motion import OUT, PROOF, TAKES, set_action

bpy.ops.wm.open_mainfile(filepath=str(OUT.with_suffix('.blend')),use_scripts=False)
scene = bpy.context.scene
rig = scene.objects['Crypt_Warden']
camera = scene.camera
scene.render.fps = 30
scene.render.resolution_x,scene.render.resolution_y = 960,640
scene.render.resolution_percentage = 100
scene.eevee.taa_render_samples = 8
scene.render.use_sequencer = False
scene.render.use_compositing = False
scene.render.film_transparent = False
scene.view_settings.exposure = .14

def camera_pose(clip, travel=0., profile=False):
    fall = clip in ('Death','Dead')
    target = Vector((0,travel+(.17 if fall else -.13),(.59 if clip=='Dead' else .94) if fall else (1.24 if clip=='Attack_Overhead' else 1.04)))
    direction = Vector((-.90,-1,.27)) if clip in ('Walk','Run','Death','Dead') else Vector((-.49,-1,.22))
    if profile:
        direction = Vector((-1,-.12,.19))
    camera.location = target + direction.normalized()*6
    camera.rotation_euler = (-direction).to_track_quat('-Z','Y').to_euler()
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = 4.25 if clip=='Attack_Overhead' else 3.92 if clip.startswith('Attack') else 3.57

def render_pilot():
    scene.render.resolution_percentage = 65
    scene.render.image_settings.file_format = 'JPEG'
    shots = [('Ready',0),('Walk',.20),('Run',.72),('Attack_Sweep',.38),('Attack_Sweep',.73),
             ('Attack_Overhead',.46),('Attack_Overhead',.65),('BlockHold',.5),('Hit',.15),('Dead',0)]
    for i,(name,t) in enumerate(shots):
        action=bpy.data.actions[name]
        set_action(rig,action,1+round((action.frame_range[1]-1)*t))
        camera_pose(name,profile=i in (2,6))
        scene.render.filepath=str(PROOF/f'pilot-{i:02}.jpg')
        bpy.ops.render.render(write_still=True)

# These repeats are for readability in the reel. Action durations in the source stay unchanged.
REPEATS = {'Walk':3,'Run':4,'Ready':1,'BlockImpact':2,'Hit':2,'Attack_Sweep':2,'Attack_Overhead':2}
LABELS = ['Ожидание','Обнаружение','Боевая стойка','Ходьба','Бег','Боковая атака','Атака сверху',
          'Подъём щита','Удержание щита','Удар в щит','Возврат в стойку','Реакция на ранение','Падение','После падения']

def movie_settings(sc,path):
    sc.render.image_settings.media_type='VIDEO'
    sc.render.image_settings.file_format='FFMPEG'
    sc.render.ffmpeg.format='MPEG4'
    sc.render.ffmpeg.codec='H264'
    sc.render.ffmpeg.constant_rate_factor='HIGH'
    sc.render.filepath=str(path)
    sc.render.use_file_extension=True

def record():
    rig.animation_data.action=None
    track=rig.animation_data.nla_tracks.new()
    # Add a common travel parent so the stride can be viewed against the stationary floor.
    root=bpy.data.objects.new('Review travel',None)
    scene.collection.objects.link(root)
    rig.parent=root
    camera.data.animation_data_clear()
    # Tile seams provide a visible ground reference in the tracking shot.
    floor=scene.objects['Studio floor']
    material=bpy.data.materials.new('Review paving')
    material.use_nodes=True
    nodes=material.node_tree.nodes
    links=material.node_tree.links
    brick=nodes.new('ShaderNodeTexBrick')
    brick.inputs['Scale'].default_value=1
    brick.inputs['Brick Width'].default_value=.85
    brick.inputs['Row Height'].default_value=.65
    brick.inputs['Mortar Size'].default_value=.006
    for socket,color in [('Color1',(.080,.070,.062,1)),('Color2',(.098,.086,.076,1)),('Mortar',(.072,.065,.060,1))]:
        brick.inputs[socket].default_value=color
    geo=nodes.new('ShaderNodeNewGeometry')
    links.new(geo.outputs['Position'],brick.inputs['Vector'])
    links.new(brick.outputs['Color'],nodes['Principled BSDF'].inputs['Base Color'])
    floor.data.materials.clear()
    floor.data.materials.append(material)
    scene.objects['Studio backdrop'].hide_render=True
    for lamp in [o for o in scene.objects if o.type=='LIGHT']:
        lamp.parent=root
    bpy.context.preferences.edit.keyframe_new_interpolation_type='LINEAR'
    cursor=1
    spans=[]
    for name in TAKES:
        action=bpy.data.actions[name]
        repeat=REPEATS.get(name,1)
        n=max(1,round((action.frame_range[1]-1)/2))
        strip=track.strips.new(name,cursor,action)
        strip.extrapolation='NOTHING'
        strip.scale=n/(action.frame_range[1]-1)
        strip.repeat=repeat
        strip.blend_type='REPLACE'
        end=cursor+n*repeat
        for frame,travel in ((cursor,0.),(end-1,-action.get('meters_per_second',0)*(end-1-cursor)/30)):
            root.location.y=travel
            root.keyframe_insert('location',frame=frame)
            camera_pose(name,travel)
            camera.keyframe_insert('location',frame=frame)
            camera.keyframe_insert('rotation_euler',frame=frame)
            camera.data.keyframe_insert('ortho_scale',frame=frame)
        spans.append(dict(name=name,first=cursor,last=end-1))
        cursor=end
    scene.frame_start,scene.frame_end=1,cursor-1
    scene.frame_set(1)
    # The review source stays editable and the title pass does not alter the actions.
    movie_settings(scene,PROOF/'review-picture.mp4')
    bpy.ops.render.render(animation=True)
    edit=bpy.data.scenes.new('Review edit')
    edit.render.resolution_x,edit.render.resolution_y=960,640
    edit.render.resolution_percentage=100
    edit.render.fps=30
    edit.view_settings.view_transform='Standard'
    edit.frame_start,edit.frame_end=1,cursor-1
    strips=edit.sequence_editor_create().strips
    strips.new_movie('Picture',str(PROOF/'review-picture.mp4'),1,1)
    font=bpy.data.fonts.load('C:/Windows/Fonts/segoeui.ttf')
    for index,(span,label) in enumerate(zip(spans,LABELS)):
        for ch,txt,y,size in ((2,'CRYPT WARDEN    /    '+f'{index+1:02} · {len(spans):02}',.94,15),
                              (3,label,.885,27)):
            title=strips.new_effect(name=txt,type='TEXT',channel=ch,frame_start=span['first'],length=span['last']-span['first']+1)
            title.text=txt
            title.font=font
            title.font_size=size
            title.anchor_x='LEFT'
            title.location=(.038,y)
            title.use_shadow=True
    movie_settings(edit,PROOF/'CryptWarden-Original-Motions.mp4')
    bpy.ops.render.render(animation=True,scene=edit.name)
    (PROOF/'timeline.json').write_text(json.dumps(spans,indent=2),encoding='utf-8')

if '--pilot' in sys.argv:
    render_pilot()
else:
    record()
