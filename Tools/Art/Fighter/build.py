"""Invoke via Tools/Art/AssetPipeline/Invoke-Blender.ps1."""
import sys,math,json
from pathlib import Path
here=Path(__file__).resolve().parent
sys.path[:0]=[str(here),str(here.parent/'LowPolyPlayers')]
from skeleton import *
from forge import *
import motion
import scene as scn
arm=create()
mat=material()
parts={s:Mesh(s) for s in 'Portrait Body_Chest Body_Legs Body_Feet Body_Hands Head Chest Legs Hands Feet Back Sword Shield Belt'.split()}
portrait(parts['Portrait']);sallet(parts['Head']);cloak(parts['Back'])
loadout(parts['Sword'],parts['Shield'],parts['Belt'])
for prefix in ('Body_',''):
    armor=not prefix
    chest=parts[prefix+'Chest']
    trunk(chest,armor)
    for s,k in ((1,'_r'),(-1,'_l')):
        sleeves(chest,s,k,armor)
        pants(parts[prefix+'Legs'],s,k,armor)
        shoe(parts[prefix+'Feet'],s,k,armor)
        fist(parts[prefix+'Hands'],arm,s,k,armor)
objs={s:m.emit(arm,mat) for s,m in parts.items()}
counts={s:len(o.data.loop_triangles) for s,o in objs.items()}
print(counts,'Total',sum(counts.values()),flush=True)
actions=motion.build(arm)
print('ACTIONS',len(actions),flush=True)
sc=bpy.context.scene
cam,piv=scn.studio(sc)
sc.render.engine='CYCLES';sc.cycles.samples=4;sc.cycles.use_denoising=True
sc.view_settings.view_transform='AgX'
sc.world.node_tree.nodes['Background'].inputs['Color'].default_value=(.105,.125,.148,1)
sc.world.node_tree.nodes['Background'].inputs['Strength'].default_value=1.5
sc.render.resolution_percentage=100
sc.render.image_settings.file_format='PNG'
cam.location=(3,5,1.42)
cam.rotation_euler=(V((0,.06,1.05))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.ortho_scale=2.4
piv.rotation_euler=(0,0,2.77)
sc.render.resolution_x=1000;sc.render.resolution_y=1000
bpy.context.preferences.filepaths.save_version=0
bpy.context.preferences.filepaths.file_preview_type='NONE'
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        v=area.spaces.active;v.region_3d.view_location=(0,0,.98);v.region_3d.view_distance=3
        v.region_3d.view_rotation=cam.rotation_euler.to_quaternion()
        v.shading.color_type='TEXTURE';v.overlay.show_overlays=False
        v.region_3d.view_perspective='ORTHO'
arm.show_in_front=False
arm.select_set(False)
sc.frame_set(1)
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'Fighter.blend'),compress=True)
if 'review' in sys.argv:
    for label,az in [('Ready',32),('Front',0),('Side',90),('Rear',180),('Body',10)]:
        if label=='Front':
            arm.data.pose_position='REST'
            for name in ['Sword','Shield']:objs[name].hide_render=True
        if label=='Body':
            for n,o in objs.items():o.hide_render=not(n.startswith('Body_') or n in ('Portrait','Belt'))
        scn.shot(sc,cam,piv,LOG/(label+'.png'),az,(0,.02,1.055 if label=="Ready" else .94),2.32 if label=="Ready" else 2.08,(760,800),elev=0)

