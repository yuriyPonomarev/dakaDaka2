"""Two fixed review cameras show the actual bracers during both attack actions."""
import bpy
import math
import sys
import struct
import zlib
import numpy as np
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree

root = Path.cwd()
bpy.ops.wm.open_mainfile(filepath=str(root/'SourceArt/Original/OathbrokenKnight/OathbrokenKnight-Motion.blend'),use_scripts=False)
scene = bpy.context.scene
rig = next(o for o in scene.objects if o.type=='ARMATURE')
cache = root/'Logs/ai-pipeline/oathbroken-knight'
scene.cycles.samples = 8
scene.cycles.use_denoising = True
scene.render.resolution_x, scene.render.resolution_y = 480, 390
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
camera = scene.camera
def joint(name, side):
    return rig.matrix_world @ rig.pose.bones[name+'_'+side].head

def snapshot(frame):
    scene.frame_set(frame)
    geometry = bpy.context.evaluated_depsgraph_get()
    vs, faces = [], []
    for obj in scene.objects:
        if obj.type!='MESH' or obj.name=='Studio floor':continue
        mesh=obj.evaluated_get(geometry)
        base=len(vs)
        vs.extend(mesh.matrix_world@v.co for v in mesh.data.vertices)
        faces.extend(tuple(base+i for i in poly.vertices) for poly in mesh.data.polygons)
    arms=[[joint('LowerArm',s).lerp(joint('Hand',s),i/10) for i in range(11)] for s in 'RL']
    return arms,BVHTree.FromPolygons(vs,faces)

def view_score(direction, snapshots):
    scores=[]
    for arms,tree in snapshots:
        blocked=0
        for arm in arms:
            for pt in arm[::2]:
                hit=tree.ray_cast(pt+direction*4,-direction,4)[0]
                if hit and (hit-pt).length>.08:blocked+=1
        gap=min((delta-direction*delta.dot(direction)).length for r in arms[0] for l in arms[1] for delta in (r-l,))
        scores.append(10*min(gap,.18)-.18*blocked)
    return min(scores)+.25*sum(scores)

rows=[('Heavy Horizontal',(33,43,50)),('Overhead Ground Strike',(38,51,62))]
sheet = np.ones((780,1440,4),dtype=np.float32)
for row,(name,frames) in enumerate(rows):
    rig.animation_data.action=bpy.data.actions[name]
    poses=[snapshot(f) for f in frames]
    directions=[Vector((math.sin(math.radians(yaw)),-math.cos(math.radians(yaw)),z)).normalized()
                for yaw in range(-105,106,15) for z in (.1,.35,.7,1.)]
    direction=max(directions,key=lambda d:view_score(d,poses))
    rotation=(-direction).to_track_quat('-Z','Y')
    right=rotation@Vector((1,0,0));up=rotation@Vector((0,1,0))
    boxes=[]
    for f,(arms,_) in zip(frames,poses):
        scene.frame_set(f)
        pts=[p for arm in arms for p in arm]+[joint('Middle2',s) for s in 'RL']+[joint('UpperArm',s) for s in 'RL']
        xs=[p.dot(right) for p in pts];ys=[p.dot(up) for p in pts]
        boxes.append((right*((min(xs)+max(xs))/2)+up*((min(ys)+max(ys))/2),max(max(xs)-min(xs),(max(ys)-min(ys))*480/390)))
    scale=max(size for _,size in boxes)*1.28
    for col,(f,(center,_)) in enumerate(zip(frames,boxes)):
        scene.frame_set(f)
        camera.location=center+direction*5
        camera.rotation_euler=rotation.to_euler();camera.data.ortho_scale=scale
        scene.render.filepath=str(cache/f'forearms-{row}-{col}.png')
        if "sheet" not in sys.argv:bpy.ops.render.render(write_still=True)
        image=bpy.data.images.load(scene.render.filepath)
        image.colorspace_settings.name="Non-Color"
        pixels=np.empty(480*390*4,dtype=np.float32);image.pixels.foreach_get(pixels)
        y=(1-row)*390
        sheet[y:y+390,col*480:(col+1)*480]=pixels.reshape(390,480,4)
        bpy.data.images.remove(image)
# Preserve the display-referred bytes of the individual studio renders.
pixels=np.round(np.clip(sheet[::-1,:,:3],0,1)*255).astype(np.uint8)
def chunk(tag,data):
    return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data))
raw=b''.join(bytes(1)+row.tobytes() for row in pixels)
png=bytes.fromhex('89504e470d0a1a0a')+chunk(b'IHDR',struct.pack('>IIBBBBB',1440,780,8,2,0,0,0))
out=root/'Docs/Art/References/OathbrokenKnight/Forearms.png'
out.write_bytes(png+chunk(b'IDAT',zlib.compress(raw))+chunk(b'IEND',b''))
