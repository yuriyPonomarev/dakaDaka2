"""One Unity-ready FBX with one shared skeleton and the entire action library."""
import bpy,sys,math,json,csv,shutil
from pathlib import Path
from mathutils import Vector as V,Matrix
sys.path.insert(0,str(Path(__file__).resolve().parent))
from skeleton import SRC,DST,LOG,basis
bpy.ops.wm.open_mainfile(filepath=str(SRC/'Fighter.blend'))
arm=bpy.data.objects['Armature']
scene=bpy.context.scene
DST.mkdir(exist_ok=True,parents=True)
for k in ('BaseColor','Normal','Mask'):
    shutil.copyfile(SRC/'Textures'/('Fighter_'+k+'.png'),DST/('Fighter_'+k+'.png'))
actions=[a for a in bpy.data.actions if a.name.startswith('A_Fighter_')]
with (SRC/'Events.csv').open('w',newline='') as f:
    w=csv.writer(f);w.writerow(['clip','duration_s','loop','event','s'])
    for a in actions:
        for ev,t in (json.loads(a['events_json']) or {'':''}).items(): w.writerow([a.name,a['duration_s'],int(a.use_cyclic),ev,t])
arm.animation_data.action=None
for b in arm.pose.bones:b.matrix_basis=Matrix.Identity(4)
scene.frame_set(1)
bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True)
totals=[0,0,0];info={}
for ob in list(scene.objects):
    if ob.type!='MESH':continue
    ob.hide_set(False);ob.hide_render=False;ob.select_set(True)
    info[ob.name]=[]
    for i,ratio in enumerate((1,.615,.289)):
        o=ob
        if i:
            o=ob.copy();o.data=ob.data.copy()
            bpy.context.collection.objects.link(o)
            o.name=ob.name+'_L'+str(i)
            o.select_set(True)
            bpy.context.view_layer.objects.active=o
            # Preserve the shape of the open hem; weld portrait split normals before simplifying.
            if ob.name=='Portrait':
                import bmesh
                bm=bmesh.new();bm.from_mesh(o.data)
                bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.00002);bm.to_mesh(o.data);bm.free()
            dec=o.modifiers.new('Reduction','DECIMATE');dec.ratio=ratio;dec.use_collapse_triangulate=True
            bpy.ops.object.modifier_move_to_index(modifier=dec.name,index=0)
            bpy.ops.object.modifier_apply(modifier=dec.name)
        count=len(o.data.loop_triangles)
        totals[i]+=count;info[ob.name].append(count)
        assert count and all(sum(v.weight for v in x.groups)>.98 for x in o.data.vertices)
print('LOD totals',totals,flush=True)
assert totals[0]<=20000 and totals[1]<=10800 and totals[2]<=4870
(LOG/'Geometry.json').write_text(json.dumps(dict(lod=totals,meshes=info,bones=len(arm.data.bones),clips=len(actions)),indent=2))
# Socket transforms are expressed in the parent bone's local frame in Blender.
with (SRC/'Sockets.csv').open('w',newline='') as f:
    w=csv.writer(f);w.writerow(['socket','parent','x_m','y_m','z_m','qx','qy','qz','qw'])
    for name,parent,p,y,z in [('Weapon_R','hand_r',basis(1)[-1],(0,1,0),basis(1)[1]),('Shield_L','hand_l',basis(-1)[-1],(0,1,0),basis(-1)[2]),
                          ('Eyes','head',(0,.094,1.695),(0,0,1),(0,1,0)),('Sheath_L','pelvis',(-.191,.028,1.017),(.082,.514,.691),(1,0,0)),
                          ('Potion_R','pelvis',(.265,.067,.949),(0,0,1),(0,1,0)),('Back_Shield','spine_03',(0,-.243,1.279),(0,0,1),(0,-1,0))]:
        y=V(y).normalized();x=y.cross(V(z)).normalized();z=x.cross(y)
        frame=Matrix((x,y,z)).transposed().to_4x4()
        frame.translation=V(p)
        local=arm.data.bones[parent].matrix_local.inverted()@frame
        q=local.to_quaternion()
        w.writerow([name,parent,*local.translation,q.x,q.y,q.z,q.w])
        marker=bpy.data.objects.new('Socket_'+name,None)
        scene.collection.objects.link(marker)
        marker.parent=arm;marker.parent_type='BONE';marker.parent_bone=parent
        marker.matrix_basis=Matrix.Translation((0,-arm.data.bones[parent].length,0))@local
        marker.select_set(True)
bpy.context.view_layer.objects.active=arm
bpy.ops.export_scene.fbx(filepath=str(DST/'Fighter.fbx'),use_selection=True,object_types={'ARMATURE','MESH','EMPTY'},
    add_leaf_bones=False,axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',
    bake_anim=True,bake_anim_use_all_actions=True,bake_anim_use_nla_strips=False,bake_anim_simplify_factor=.18,
    bake_anim_use_all_bones=True,bake_anim_step=1.0,mesh_smooth_type='FACE',use_triangles=True,path_mode='STRIP')
print('EXPORTED',len(actions),flush=True)
