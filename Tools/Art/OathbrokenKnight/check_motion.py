"""Compare the reopened native actions to the separately re-imported skinned GLB."""
import bpy
import sys
from pathlib import Path
from mathutils import Vector, Matrix
import math
from mathutils.bvhtree import BVHTree
root=Path.cwd()/'SourceArt/Original/OathbrokenKnight'
combo='combos' in sys.argv
stem='OathbrokenKnight-Combos' if combo else 'OathbrokenKnight-Motion'
bpy.ops.wm.open_mainfile(filepath=str(root/(stem+'.blend')),use_scripts=False)
scene=bpy.context.scene
rig=next(o for o in scene.objects if o.type=='ARMATURE')
actions={a.name:a for a in bpy.data.actions}
blade=next(o for o in scene.objects if 'ridged double-edged blade' in o.name)
before=set(scene.objects)
old=set(bpy.data.actions)
# The source uses an older glTF material-output node group. Let the importer
# create the group for its own version in this transient verification scene.
for group in bpy.data.node_groups:
    if 'gltf' in group.name.lower():group.name='Native | '+group.name
bpy.ops.import_scene.gltf(filepath=str(root/(stem+'.glb')))
foreign=next(o for o in scene.objects if o not in before and o.type=='ARMATURE')
clips={a.name.split('.')[0]:a for a in bpy.data.actions if a not in old}
print('IMPORTED', [(k,tuple(v.frame_range)) for k,v in clips.items()],flush=True)
assert set(clips)==set(actions)
pairs={'Combo Horizontal to Vertical':{'H':22,'V':53},'Combo Vertical to Horizontal':{'V':23,'H':55}}
if combo:assert set(actions)==set(pairs)
# glTF may import many actions as NLA strips. Isolate the clip under inspection.
for tr in foreign.animation_data.nla_tracks:tr.mute=True
def select(r,a):
    r.animation_data.action=a
    if a.slots:r.animation_data.action_slot=a.slots[0]
def world_joint(r,n):
    return r.matrix_world@r.pose.bones[n].matrix
def source_vertices(ob):
    ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    return [ev.matrix_world@v.co for v in ev.data.vertices]
anatomy=next(o for o in before if o.name=='AnatomicalSkeleton')
anatomy_faces={}
for side in 'RL':
    group=anatomy.vertex_groups['LowerArm_'+side].index
    ids={v.index for v in anatomy.data.vertices if any(g.group==group and g.weight>=.5 for g in v.groups)}
    anatomy_faces[side]=[tuple(f.vertices) for f in anatomy.data.polygons if all(i in ids for i in f.vertices)]
    assert anatomy_faces[side],side

def bracer_shape(side):
    vertices=[];polygons=[]
    for ob in before:
        if ob.type!='MESH' or not ob.name.startswith('Vambrace'):continue
        groups={g.name for g in ob.vertex_groups}
        if 'LowerArm_'+side not in groups:continue
        ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
        offset=len(vertices)
        vertices.extend(ev.matrix_world@v.co for v in ev.data.vertices)
        polygons.extend(tuple(offset+i for i in face.vertices) for face in ev.data.polygons)
    assert vertices,side
    evaluated=anatomy.evaluated_get(bpy.context.evaluated_depsgraph_get())
    faces=anatomy_faces[side]
    used=sorted({i for face in faces for i in face})
    lut={index:len(vertices)+j for j,index in enumerate(used)}
    vertices.extend(evaluated.matrix_world@evaluated.data.vertices[i].co for i in used)
    polygons.extend(tuple(lut[i] for i in face) for face in faces)
    return vertices,BVHTree.FromPolygons(vertices,polygons)
def surface_gap():
    right,rt=bracer_shape('R');left,lt=bracer_shape('L')
    assert not rt.overlap(lt),(scene.frame_current,scene.frame_subframe,'bracer intersection')
    return min(min(lt.find_nearest(v)[3] for v in right),min(rt.find_nearest(v)[3] for v in left))
def finger_landmarks():
    pts=source_vertices(blade)
    guard=sum(pts[:8],Vector())/8
    z=(sum(pts[-8:],Vector())/8-guard).normalized()
    x=(pts[2]-pts[6]).normalized()
    weapon_space=Matrix((x,z.cross(x),z))
    samples={}
    for side in 'RL':
        for finger in ('Index','Middle','Ring','Little','Thumb'):
            count=2 if finger=='Thumb' else 3
            chain=[rig.pose.bones[f'{finger}{n}_{side}'] for n in range(1,count+1)]
            samples[side,finger]=[weapon_space@(rig.matrix_world@pt-guard) for pt in [b.head for b in chain]+[chain[-1].tail]]
    return samples

def verify_wrap(pose):
    for side in 'RL':
        bands=[]
        for finger in ('Index','Middle','Ring','Little','Thumb'):
            chain=pose[side,finger]
            for a,b in zip(chain,chain[1:]):
                d=b-a
                t=max(0,min(1,-(a.x*d.x+a.y*d.y)/max(1e-12,d.x*d.x+d.y*d.y)))
                contact=(a+t*d).xy.length
                assert .025<contact<.045,(side,finger,'shaft distance',contact)
            if finger!='Thumb':
                bands.append(chain[0].z)
                sweep=sum(math.atan2(a.x*b.y-a.y*b.x,a.x*b.x+a.y*b.y) for a,b in zip(chain,chain[1:]))
                assert abs(math.degrees(sweep))>95,(side,finger,'curl',math.degrees(sweep))
                assert max(pt.z for pt in chain)-min(pt.z for pt in chain)<.012
        assert all(a-b>.012 for a,b in zip(bands,bands[1:])),(side,bands)
        gap=(pose[side,'Thumb'][-1]-pose[side,'Index'][-1]).length
        assert gap<.012,(side,'thumb to index',gap)
checked=[b.name for b in rig.pose.bones]
def sample(r):
    return {n:world_joint(r,n) for n in checked}
def compare(a,b):
    return max((a[n].translation-b[n].translation).length for n in a)
def angle(a,b):
    return max(math.degrees(2*math.acos(min(1,abs(a[n].to_quaternion().dot(b[n].to_quaternion()))))) for n in a)
# Select the eight original blade-tip vertices by their ring in mesh construction.
tip_ids=range(len(blade.data.vertices)-8,len(blade.data.vertices))
if not combo:
    with bpy.data.libraries.load(str(root/'OathbrokenKnight-OneHand.blend'),link=False) as (_,loaded):
        loaded.actions=['One Hand | Vertical to Horizontal']
    guard_action=loaded.actions[0]
    select(rig,guard_action)
    scene.frame_set(1)
    chest_inv=world_joint(rig,'Chest').inverted()
    carry_joints=[b.name for side in 'RL' for b in
                  [rig.pose.bones['Shoulder_'+side],*rig.pose.bones['Shoulder_'+side].children_recursive]]
    guard_joints={n:chest_inv@world_joint(rig,n) for n in carry_joints}
    guard_pts=source_vertices(blade)
    guard_tip=chest_inv@(sum((guard_pts[j] for j in tip_ids),Vector())/8)
    bpy.data.actions.remove(guard_action)
states={};max_err=0
for name,action in actions.items():
    select(rig,action);select(foreign,clips[name])
    span=round(action.frame_range[1]-action.frame_range[0])
    assert abs(span-(clips[name].frame_range[1]-clips[name].frame_range[0]))<.05,(name,span,clips[name].frame_range[:])
    heights=[];positions=[];native=[]
    for i in range(span+1):
        scene.frame_set(int(action.frame_range[0])+i)
        native.append(sample(rig))
        pts=source_vertices(blade)
        tip=sum((pts[j] for j in tip_ids),Vector())/8
        contact={'Heavy Horizontal':50,'Overhead Ground Strike':62}.get(name)
        if contact==i+1 or (combo and i+1 in pairs[name].values()):
            guard=sum(pts[:8],Vector())/8
            handle=(guard-tip).normalized()
            knuckles=[];levels=[]
            for side in 'RL':
                def joint(n):return native[-1][n+'_'+side].translation
                upper=joint('LowerArm')-joint('UpperArm')
                lower=joint('Hand')-joint('LowerArm')
                flex=math.degrees(upper.angle(lower))
                assert .5<flex<2.5,(name,side,flex)
                palm=sum((joint(d+'1') for d in ('Index','Middle','Ring','Little')),Vector())/4-guard
                levels.append(palm.dot(handle))
                # Use the palm surface facing the shaft. The row of first
                # knuckles advances tangentially past that contact on a closed fist.
                heel=joint('Hand')-guard
                heel=heel-handle*heel.dot(handle)
                delta=palm-handle*levels[-1]-heel
                knuckles.append(heel+delta*max(0,min(1,-heel.dot(delta)/delta.length_squared)))
            opposition=math.degrees(knuckles[0].angle(knuckles[1]))
            assert opposition>150 and levels[1]-levels[0]>.09,(name,opposition,levels)
            if name=='Overhead Ground Strike' or (combo and pairs[name]['V']==i+1):assert abs(tip.z)<.004
        positions.append(tip);heights.append(tip.z)
    if combo or name in ('Heavy Horizontal','Overhead Ground Strike'):
        gaps=[];errors=[];axes=[];edges=[];wrist_order=[];initial_grip=None;max_slide=0.
        sample_rate=16 if combo else 8
        for i in range(sample_rate*span+1):
            scene.frame_set(int(action.frame_range[0])+i//sample_rate,subframe=(i%sample_rate)/sample_rate)
            if i%(sample_rate//2)==0:gaps.append(surface_gap())
            grip=finger_landmarks()
            if initial_grip is None:initial_grip=grip
            verify_wrap(grip)
            max_slide=max(max_slide,max((a-b).length for k in grip for a,b in zip(initial_grip[k],grip[k])))
            across=(world_joint(rig,'UpperArm_L').translation-world_joint(rig,'UpperArm_R').translation).normalized()
            wrist_order.append(across.dot(world_joint(rig,'Hand_L').translation-world_joint(rig,'Hand_R').translation))
            if i%sample_rate==0:
                vs=source_vertices(blade)
                axes.append((sum(vs[-8:],Vector())-sum(vs[:8],Vector())).normalized())
                edges.append((vs[2]-vs[6]).normalized())
        if combo:
            h=pairs[name]['H']-1;v=pairs[name]['V']-1
            hits=list(range(h-3,h+1))+list(range(v-6,v-1))
            sweep=positions[h-3:h+1];descent=positions[v-7:v+1]
            span_xy=(sweep[-1]-sweep[0]).xy.length
            rise=max(pt.z for pt in sweep)-min(pt.z for pt in sweep)
            drop=descent[0].z-descent[-1].z
            print('STRIKES',name,'horizontal_travel_m',span_xy,'horizontal_height_span_m',rise,'vertical_drop_m',drop,flush=True)
            assert span_xy>1 and rise<.28 and drop>.8
        else:
            hits=range(42,51) if name=='Heavy Horizontal' else range(48,61)
        for i in hits:
            travel=positions[i+1]-positions[i-1]
            cross=travel-axes[i]*travel.dot(axes[i])
            if (combo or name=='Overhead Ground Strike') and positions[i].z<.012 and abs(travel.z)<.03:continue
            if cross.length>.02:
                errors.append(math.degrees(math.acos(min(1,abs(cross.normalized().dot(edges[i]))))))
        print('CLEARANCE',name,'samples',len(gaps),'minimum_m',min(gaps),'finger_samples',sample_rate*span+1,'maximum_finger_drift_m',max_slide,'minimum_wrist_order_m',min(wrist_order),'blade_angle_errors',errors,flush=True)
        assert min(gaps)>.004,(name,min(gaps))
        assert min(wrist_order)>0,(name,min(wrist_order))
        assert max_slide<.005,(name,max_slide)
        assert errors and max(errors)<12,(name,errors)
    error=0.
    for i in range(0,span+1,2):
        start=clips[name].frame_range[0]
        scene.frame_set(int(start)+i,subframe=start%1)
        imported=sample(foreign)
        error=max(error,compare(native[i],imported))
    if combo or name in ('Heavy Horizontal','Overhead Ground Strike'):
        # Re-imported glTF may have a fractional first frame at the scene fps.
        # Measure the fingers directly in its own rigid sword socket.
        relevant=[n for n in checked if n.startswith(('Thumb','Index','Middle','Ring','Little'))]
        initial=None;worst=0.
        for i in range(sample_rate*span+1):
            f=clips[name].frame_range[0]+i/sample_rate
            scene.frame_set(int(f),subframe=f%1)
            socket=foreign.pose.bones['SwordSocket'].matrix.inverted()
            marks=[socket@point for n in relevant for point in
                   (foreign.pose.bones[n].head,foreign.pose.bones[n].tail)]
            if initial is None:initial=marks
            worst=max(worst,max((a-b).length for a,b in zip(marks,initial)))
        print('GLB finger drift',name,worst,flush=True)
        assert worst<.005,(name,worst)
    states[name]=(native[0],native[-1])
    max_err=max(max_err,error)
    print('CHECK',name,'frames',span+1,'tip_z',round(min(heights),4),round(max(heights),4),'roundtrip_m',round(error,5),'loop_m',round(compare(*states[name]),5),flush=True)
    if name=='Shambling Sword Drag':
        for pose,tip in zip(native,positions):
            inv_chest=pose['Chest'].inverted()
            observed={n:inv_chest@pose[n] for n in carry_joints}
            assert compare(guard_joints,observed)<.0001
            assert angle(guard_joints,observed)<.12
            assert (inv_chest@tip-guard_tip).length<.0001
        assert compare(*states[name])<.0001
    if name=='Overhead Ground Strike':
        assert max(heights)>2.4 and abs(min(heights))<.009
    if name=='Heavy Horizontal':
        path=positions[round(span*.55):round(span*.72)+1]
        print('SWEEP',round((path[-1]-path[0]).length,3),'m, z span',round(max(p.z for p in path)-min(p.z for p in path),3),flush=True)
    if name=='Dead State':
        assert max(compare(native[0],v) for v in native)<.0001
        assert max(angle(native[0],v) for v in native)<.1
if not combo:print('DEATH JOIN m/deg',compare(states['Death'][1],states['Dead State'][0]),angle(states['Death'][1],states['Dead State'][0]),flush=True)
if not combo:assert compare(states['Death'][1],states['Dead State'][0])<.0001
if not combo:assert angle(states['Death'][1],states['Dead State'][0])<.1
assert max_err<.008,max_err

