"""Export the fitted model and validate both poses after round-trip import."""
from pathlib import Path
import json
import sys
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

root = Path.cwd()
base = root/'SourceArt/Original/CryptWarden'
review = root/'Logs/acceptance/crypt-warden'
animated = '--animated' in sys.argv
stem = 'CryptWarden-Animated' if animated else 'CryptWarden'
motion_dir = root/'Logs/acceptance/crypt-warden-animation'
motions = json.loads((motion_dir/'clips.json').read_text(encoding='utf-8'))['clips'] if animated else {}
measurements = json.loads((review/'measurements.json').read_text())
nominal = measurements['gear_dimensions']
POSES = ('Warden_Reference_Pose','Warden_Guard_Pose')
bpy.ops.wm.open_mainfile(filepath=str(base/(stem+'.blend')),use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects['Crypt_Warden']
body = bpy.data.objects['AnatomicalSkeleton']
bone_count = len(rig.data.bones)
parts = [o for o in scene.objects if o.type=='MESH' and not o.name.startswith('Studio ')]
gear = {name:[o for o in parts if o.name.startswith(p)] for name,p in (
    ('helmet','Kettle helm'),('pauldron','Right pauldron'),('cloth','Madder'),('greaves','Greave'),
    ('baldric','Baldric | continuous'),('belt','Waist belt |'),
    ('shield_face','Shield | convex'),('shield_rim','Shield | dented'),
    ('sword_blade','Sword | chipped'),('sword_guard','Sword | forged flared'))}

def action_for(name):
    return next(a for a in bpy.data.actions if a.name.split('|')[-1]==name)
def activate(arm,name):
    action = action_for(name)
    state = arm.animation_data_create()
    for track in state.nla_tracks:
        track.mute = True
    state.action = action
    state.action_slot = action.slots[0]
    bpy.context.scene.frame_set(round(action.frame_range[0]))
    bpy.context.view_layer.update()
    return bpy.context.evaluated_depsgraph_get()

def evaluated_mesh(obj,graph):
    ev = obj.evaluated_get(graph)
    return ev.data, [ev.matrix_world@v.co for v in ev.data.vertices]
def bvh(obj,graph):
    mesh,vertices=evaluated_mesh(obj,graph)
    return BVHTree.FromPolygons(vertices,[p.vertices[:] for p in mesh.polygons])

def socket_points(arm):
    result={}
    for name in POSES:
        activate(arm,name)
        result[name] = {key:[bpy.data.objects[key].matrix_world@delta for delta in
                              (Vector(),Vector((.2,0,0)),Vector((0,.2,0)),Vector((0,0,.2)))]
                        for key in ('SwordSocket','ShieldSocket')}
    return result

contacts={}
for name in POSES:
    graph=activate(rig,name)
    anatomy=bvh(body,graph)
    counts={group:sum(len(anatomy.overlap(bvh(o,graph))) for o in objects) for group,objects in gear.items()}
    blade=bvh(gear['sword_blade'][0],graph)
    guard=bvh(gear['sword_guard'][0],graph)
    counts['blade_to_shield']=sum(len(blade.overlap(bvh(o,graph))) for o in gear['shield_face']+gear['shield_rim'])
    counts['sword_to_armor']=sum(len(prop.overlap(bvh(o,graph))) for prop in (blade,guard)
                                 for group in ('pauldron','greaves','baldric','cloth')
                                 for o in gear[group])
    contacts[name]=counts
    print('CONTACT',name,counts,flush=True)

original = socket_points(rig)
activate(rig,POSES[0])
bpy.ops.object.select_all(action='DESELECT')
for ob in (*parts,rig,bpy.data.objects['SwordSocket'],bpy.data.objects['ShieldSocket']):
    ob.select_set(True)
bpy.context.view_layer.objects.active=rig
bpy.ops.export_scene.gltf(filepath=str(base/(stem+'.glb')), export_format='GLB',
                         use_selection=True, export_animations=True, export_animation_mode='ACTIONS',
                         export_force_sampling=True, export_frame_range=False,
                         export_optimize_animation_size=True)
bpy.ops.export_scene.fbx(filepath=str(base/(stem+'.fbx')),use_selection=True,
                         object_types={'ARMATURE','MESH','EMPTY'},add_leaf_bones=False,
                         axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',
                         bake_anim=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=True,
                         bake_anim_simplify_factor=0,use_triangles=True,path_mode='COPY',embed_textures=True)
results={}
for ext in ('glb','fbx'):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps=60
    path=str(base/(stem+'.'+ext))
    if ext=='glb':
        bpy.ops.import_scene.gltf(filepath=path)
    else:
        bpy.ops.import_scene.fbx(filepath=path,use_image_search=False)
    arm=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE')
    assert len(arm.data.bones)==bone_count,(ext,len(arm.data.bones),bone_count)
    skin=bpy.data.objects.get('AnatomicalSkeleton')
    assert skin is not None and len(skin.vertex_groups)>=48
    for name,clip in motions.items():
        action = action_for(name)
        assert abs(action.frame_range[1]-action.frame_range[0]+1-clip['frames'])<=1.1, (ext,name,action.frame_range)
    assert len(bpy.data.actions)==len(POSES)+len(motions), (ext,list(bpy.data.actions))
    loaded=socket_points(arm)
    error=max((saved-imported).length for name in POSES for slot in original[name]
              for saved,imported in zip(original[name][slot],loaded[name][slot]))
    assert error < .003, (ext,error,loaded)
    mesh_set=[o for o in bpy.context.scene.objects if o.type=='MESH']
    buckets={}
    for name,object,prefix,take in [('shield','ShieldSocket','Shield |','x'),('sword','SwordSocket','Sword |','z')]:
        socket=bpy.data.objects[object]
        pieces=[o for o in mesh_set if o.name.startswith(prefix)]
        local=[socket.matrix_world.inverted()@o.matrix_world@v.co for o in pieces for v in o.data.vertices]
        buckets[name]=max(getattr(v,take) for v in local)-min(getattr(v,take) for v in local)
    assert abs(buckets['shield']-nominal['shield_diameter_m'])<.003 and abs(buckets['sword']-nominal['sword_length_m'])<.003, buckets
    count=0
    for obj in mesh_set:
        obj.data.calc_loop_triangles()
        count+=len(obj.data.loop_triangles)
    assert count <= measurements['triangle_limit'], (ext,count)
    results[ext]={'bones':len(arm.data.bones),'triangles':count,'pose_socket_error_m':error,'dimensions_m':buckets}
    print('ROUNDTRIP',ext,results[ext],flush=True)
((motion_dir if animated else review)/'verification.json').write_text(json.dumps({'contacts':contacts,'exports':results,'motion_clips':len(motions)},indent=2)+'\n')
