"""Check the posed skeleton's ground contacts and leg clearance during the pivot."""
from pathlib import Path
import sys

import bpy
import numpy as np
from mathutils.bvhtree import BVHTree


asset = Path.cwd() / 'SourceArt/Original/OathbrokenKnight/OathbrokenKnight-OneHand'
if 'glb' in sys.argv:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(asset.with_suffix('.glb')))
else:
    bpy.ops.wm.open_mainfile(filepath=str(asset.with_suffix('.blend')), use_scripts=False)

scene = bpy.context.scene
rig = next(obj for obj in scene.objects if obj.type == 'ARMATURE')
for track in rig.animation_data.nla_tracks:
    track.mute = True
action = bpy.data.actions['One Hand | Vertical to Horizontal']
rig.animation_data.action = action
if action.slots:
    rig.animation_data.action_slot = action.slots[0]

skin = scene.objects['AnatomicalSkeleton']
groups = [
    skin.vertex_groups[max(vertex.groups, key=lambda group: group.weight).group].name
    if vertex.groups else ''
    for vertex in skin.data.vertices
]
soles = {}
shells = {}
for side in 'LR':
    soles[side] = [i for i, name in enumerate(groups) if name in ('Foot_' + side, 'Toes_' + side)]
    leg_names = {part + '_' + side for part in ('UpperLeg', 'LowerLeg', 'Foot', 'Toes')}
    indices = [i for i, name in enumerate(groups) if name in leg_names]
    local_index = {vertex: i for i, vertex in enumerate(indices)}
    faces = [tuple(local_index[v] for v in face.vertices) for face in skin.data.polygons
             if all(v in local_index for v in face.vertices)]
    assert len(faces) > 0 and len(soles[side]) > 0
    shells[side] = indices, faces

# 025412, filmed at 30 Hz. During the pivot the contact point is the toe.
# The rest of the sole can roll around this point. Later both feet settle.
import json
from mathutils import Vector
guide=json.loads(Path(__file__).with_name('reference_legs.json').read_text())
toe_len={'R':.0651843,'L':.0649792}
def toe_tip(side):
    bone=rig.pose.bones['Toes_'+side]
    return rig.matrix_world @ (bone.matrix @ Vector((0,toe_len[side],0)))

plants=[('R',143,159),('L',185,197),('L',210,216),('R',210,216)]
anchors={}
max_drift=0.
max_height=0.
min_height=0.
intersections=[]
for subframe in range(41*8,112*8+1):
    frame=subframe/8
    scene_frame=action.frame_range.x+frame-1
    scene.frame_set(int(scene_frame),subframe=scene_frame%1)
    movie=78+(frame-1)*1.25
    posed=skin.evaluated_get(bpy.context.evaluated_depsgraph_get())
    coordinates=np.empty(len(posed.data.vertices)*3,dtype=np.float32)
    posed.data.vertices.foreach_get('co',coordinates)
    matrix=np.asarray(posed.matrix_world)
    xyz=coordinates.reshape(-1,3)@matrix[:3,:3].T+matrix[:3,3]
    contact=min(xyz[soles[side],2].min() for side in 'RL')
    min_height=min(min_height,contact);max_height=max(max_height,contact)
    for plant in plants:
        side,first,last=plant
        if first<=movie<=last:
            xy=np.array(toe_tip(side))[:2]
            anchor=anchors.setdefault(plant,xy.copy())
            max_drift=max(max_drift,np.linalg.norm(xy-anchor))
    if movie>=209:
        assert xyz[soles['L'],0].mean()-xyz[soles['R'],0].mean()>.22
    trees=[BVHTree.FromPolygons(xyz[index],faces) for index,faces in shells.values()]
    if trees[0].overlap(trees[1]):intersections.append(frame)
print('Support range, toe drift, leg overlaps',min_height,max_height,max_drift,intersections,flush=True)
assert len(anchors)==len(plants)
assert max(abs(min_height),max_height)<.004 and max_drift<.008 and not intersections

up=np.array([0.,.13,1.])/np.hypot(1.,.13)
errors=[]
for f in range(guide['first'],guide['last']+1):
    time=action.frame_range.x+(f-78)*.8
    scene.frame_set(int(time),subframe=time%1)
    for side,track in [('R','A'),('L','B')]:
        joints=[rig.matrix_world@rig.pose.bones[n+'_'+side].head for n in ('UpperLeg','LowerLeg','Foot')]
        joints.append(toe_tip(side))
        marks=guide['landmarks'][track][f-guide['first']]
        for j,(a,b) in enumerate(zip(marks,marks[1:])):
            if not a or not b:continue
            delta=joints[j+1]-joints[j]
            actual=np.arctan2(delta.x,-np.dot(delta,up))
            desired=np.arctan2(b[0]-a[0],b[1]-a[1])
            errors.append((abs((np.degrees(actual-desired)+180)%360-180),f,side,j))
print('Projected bone segments, mean and worst error in degrees',len(errors),np.mean([e[0] for e in errors]),max(errors),flush=True)
assert max(errors)[0]<.3
