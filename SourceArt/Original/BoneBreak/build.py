"""Death for the two original Motion rigs. Run with the project's Blender wrapper."""
import bpy,sys,math,random,json
from pathlib import Path
import numpy as np
from mathutils import Vector as V, Matrix as M, Quaternion as Q

HERE=Path(__file__).resolve().parent
CACHE=HERE.parents[2]/'Logs/acceptance/bone-break-1222'/sys.argv[-1]
CACHE.mkdir(exist_ok=True,parents=True)
FLIGHT,END=10,144
IMPACT={"MarrowGuard":54,"IronExecutioner":58}

def setup(actor,mesh,arm):
    """Split only complete watertight shells. Rivets stay on the corresponding plates."""
    iron=actor=='IronExecutioner'
    slots={}
    def piece(name,parent,lo,hi):
        slots[name]=(parent,[v.index for v in mesh.data.vertices if lo<=v.index<hi
                             and mesh.vertex_groups[v.groups[0].group].name==parent])
        assert slots[name][1],name
    if iron:
        piece('Helm','Head',1168,1504)
        piece('Gorget','Chest',1084,1168)
        piece('Belt','Hips',5546,5714)
        piece('LameLow','Spine',772,820)
        piece('LameHigh','Spine',868,916)
        for side,offset in [('_R',0),('_L',626)]:
            piece('Tasset'+side,'UpperLeg'+side,1554+offset,1746+offset)
            x=3136 if side=='_R' else 4361
            piece('Cap'+side,'Shoulder'+side,x+192,x+368)
    else:
        piece('Collar','Chest',6750,7930)
        piece('Belt','Hips',8176,8808)
        piece('Pauldron','UpperArm_R',7398,7854)
        for side,start in [('_R',1688),('_L',2384)]:
            for j in range(4):
                piece('Ribs'+str(j)+side,'Chest',start+144*j,start+144*(j+1))
            piece('Wrap'+side,'LowerArm'+side,8808,9456)
            piece('Binding'+side,'LowerLeg'+side,9008,9456)
        piece('Lumbar','Spine',888,964)
    # Continuous islands must never be split by the ranges above.
    for name,(parent,ids) in slots.items():
        group=mesh.vertex_groups.new(name=name)
        mesh.vertex_groups[parent].remove(ids)
        group.add(ids,1.,'REPLACE')
    if iron:
        # Use the guard's own bones, set inside the fitted armour. Reuse the knight's
        # weathered skull atlas for the bone surfaces, keeping one draw material.
        with bpy.data.libraries.load(str(HERE.parent/'MarrowGuard/Motion/Armed.blend')) as (src,dst):
            dst.objects=['MarrowGuard']
        donor=dst.objects[0].data
        data=mesh.data
        uv=data.uv_layers.active
        patches=[list(uv.data[j].uv.copy() for j in f.loop_indices) for f in data.polygons if max(f.vertices)<112]
        verts=[]; faces=[]; chunks={}
        def bone(key,parent,ranges,transform):
            ids={k for lo,hi in ranges for k in range(lo,hi)}
            lookup={}
            for k in sorted(ids):
                lookup[k]=len(data.vertices)+len(verts)
                verts.append(transform(donor.vertices[k].co))
            for f in donor.polygons:
                if f.vertices[0] in ids:faces.append([lookup[k] for k in f.vertices])
            chunks[key]=(parent,list(lookup.values()))
        def chest(p):return V((p.x*1.04,p.y*.86,1.45+(p.z-1.36)*.92))
        bone('Pelvis','Hips',[(2306,2384),(3002,3104)],lambda p:V((p.x*.94,p.y*.90,1.022+(p.z-1)*.92)))
        bone('Vertebrae','Spine',[(888,1078)],lambda p:V((p.x,p.y-.03,p.z+.035)))
        bone('Thorax','Chest',[(1078,1458),(1648,1688)],chest)
        for s,side,start in [(-1,'_R',1688),(1,'_L',2384)]:
            for j in range(3):
                bone('Ribs'+str(j)+side,'Chest',[(start+j*216,min(start+558,start+(j+1)*216))],chest)
            for tag,parent,lo,hi in [('Femur','UpperLeg',3104,3160),('Shin','LowerLeg',3160,3246),
                                     ('Humerus','UpperArm',3517,3573),('Radius','LowerArm',3573,3648)]:
                if s==1:lo+=544;hi+=544
                b=arm.data.bones[parent+side]
                cloud=[donor.vertices[k].co for k in range(lo,hi)]
                pts=np.array(cloud)
                _,_,axes=np.linalg.svd(pts-pts.mean(0),full_matrices=False)
                axis=V(axes[0])
                if axis.z>0:axis.negate()
                length=np.ptp(pts@np.array(axis))
                center=V(pts.mean(0))+axis*((np.max(pts@np.array(axis))+np.min(pts@np.array(axis)))/2-V(pts.mean(0)).dot(axis))
                delta=b.tail_local-b.head_local
                rot=axis.rotation_difference(delta.normalized())
                def place(p):
                    u=p-center
                    return b.head_local+delta*(.5+.81*axis.dot(u)/length)+rot@(u-axis*axis.dot(u))*.85
                bone(tag+side,parent+side,[(lo,hi)],place)
        baseUV=[tuple(u.uv) for u in uv.data]
        saved={g.name:[] for g in mesh.vertex_groups}
        for v in data.vertices:saved[mesh.vertex_groups[v.groups[0].group].name].append(v.index)
        new=bpy.data.meshes.new('IronExecutionerSkin')
        new.from_pydata([tuple(v.co) for v in data.vertices]+verts,[],[tuple(f.vertices) for f in data.polygons]+faces)
        new.materials.append(data.materials[0])
        layer=new.uv_layers.new(name=uv.name)
        for j in range(len(faces)):baseUV.extend(patches[j%len(patches)])
        layer.data.foreach_set("uv",np.asarray(baseUV,dtype='f4').ravel())
        new.update()
        mesh.data=new
        for key,ids in saved.items():
            group=mesh.vertex_groups.get(key) or mesh.vertex_groups.new(name=key)
            if ids:group.add(ids,1.,'REPLACE')
        for k,(parent,ids) in chunks.items():
            mesh.vertex_groups.new(name=k).add(ids,1.,'REPLACE')
        slots.update(chunks)
        bpy.data.objects.remove(dst.objects[0],do_unlink=True)
    bpy.context.view_layer.objects.active=arm
    bpy.ops.object.mode_set(mode='EDIT')
    ed=arm.data.edit_bones
    for b in ed:b.use_connect=False
    for k,(parent,ids) in slots.items():
        b=ed.new(k); b.parent=ed[parent]
        b.head=sum((mesh.data.vertices[i].co for i in ids),V())/len(ids)
        b.tail=b.head+V((0,0,.055))
    bpy.ops.object.mode_set(mode='OBJECT')
    groups={}
    owners=[]
    for v in mesh.data.vertices:
        assert len(v.groups)==1
        key=mesh.vertex_groups[v.groups[0].group].name
        if key.startswith(('Index','Little','Middle','Ring','Thumb')):key='Hand'+key[-2:]
        if key.startswith('Toes'):key='Foot'+key[-2:]
        groups.setdefault(key,[]).append(v.index)
        owners.append(key)
    for f in mesh.data.polygons:assert len({owners[j] for j in f.vertices})==1,(f.index,list(f.vertices))
    return groups
def simulate(actor,clouds):
    # The back impact splits the overlapping armour shells before Bullet takes over.
    impact=IMPACT[actor]
    iron=actor=='IronExecutioner'
    r=random.Random(236 if iron else 439)
    original=bpy.context.scene
    sim=bpy.data.scenes.new('Fracture')
    bpy.context.window.scene=sim
    sim.render.fps=60; sim.frame_start=1;sim.frame_end=200
    bpy.ops.rigidbody.world_add()
    world=sim.rigidbody_world
    world.substeps_per_frame=8;world.solver_iterations=25
    world.point_cache.frame_start=1;world.point_cache.frame_end=200
    bpy.ops.mesh.primitive_cube_add(size=1,location=(0,0,-.25))
    floor=bpy.context.object;floor.dimensions=(40,40,.5)
    bpy.ops.rigidbody.object_add(type='PASSIVE')
    floor.rigid_body.collision_shape='BOX';floor.rigid_body.friction=.81;floor.rigid_body.restitution=.69
    bodies={}; paths={}; offsets={}
    for k,pts in clouds.items():
        center=V((pts.max(0)+pts.min(0))*.5)
        local=pts-np.array(center)
        geo=bpy.data.meshes.new(k);geo.from_pydata(local.tolist(),[],[]);geo.update()
        obj=bpy.data.objects.new(k,geo);sim.collection.objects.link(obj)
        bpy.context.view_layer.objects.active=obj
        obj.select_set(True);obj.rotation_mode='QUATERNION'
        bpy.ops.rigidbody.object_add()
        rb=obj.rigid_body
        rb.collision_shape='CONVEX_HULL';rb.use_margin=True;rb.collision_margin=.0007
        rb.friction=.72;rb.restitution=.31 if iron else .39
        rb.linear_damping=.69;rb.angular_damping=.90
        rb.mass=max(.15,min(6.,np.prod(np.ptp(pts,axis=0))*(62 if iron else 47)))
        rb.use_deactivation=False
        rb.deactivate_linear_velocity=.1;rb.deactivate_angular_velocity=.22
        side=-1 if k.endswith('_R') else 1
        tag=k.split('_')[0]
        yaw=r.uniform(-math.pi,math.pi)
        dx,dy=math.cos(yaw),math.sin(yaw)
        vel=V((dx*.96,dy*.96,r.uniform(.36,1.30)))
        if k.endswith(('_L','_R')):vel.x=side*r.uniform(.48,1.3)
        if k.startswith('Ribs'):
            j=int(k[4]);vel=V((side*(1.56-.17*j),.49-.39*j+side*.13,1.34-.21*j))
        special={
            'Head':(.94,1.23,1.59),'Jaw':(-.58,.74,1.04),'Helm':(-1.22,1.33,1.02),
            'Neck':(.49,.65,.64),'Gorget':(-.66,.62,1.14),'Chest':(-.18,.25,.19),
            'Spine':(.1,.04,.49),'Hips':(.11,-.23,.25),'Belt':(-.98,.11,.44),
            'LameLow':(.90,-.46,.62),'LameHigh':(-1.07,.26,.88),
            'Skirt':(.12,-1.03,.22),'Train':(.15,-.72,.26),
            'Mantle':(-.91,.37,.31),'RearTabard':(.75,-.53,.39),'Tabard':(-.10,-1.13,.14),
            'Greatsword':(0,0,0),'Sword':(-1.15,-.94,.72),'Shield':(1.34,.42,.76),
            'Pauldron':(-1.1,.94,1.23),'Collar':(-.73,.63,.94),
            'Foot':(side*.69,-1.14,.33),'Shin':(side*.19,-.86,.23),
            'LowerLeg':(side*1.12,-.63,.43),'Poleyn':(side*1.45,-.54,.99),
            'UpperLeg':(side*.42,-.34,.23),'Tasset':(side*1.59,-.41,.63),
            'UpperArm':(side*.52,.24,.21),'Cap':(side*1.32,1.16,.83),
            'Shoulder':(side*1.27,.25,.52),'LowerArm':(side*.84,-.63,.45),
            'Hand':(side*1.33,-.74,.61),'Humerus':(side*.32,1.26,.94),
            'Femur':(side*.25,-.94,.65),'Radius':(side*.65,.75,.99)}
        if tag in special:vel=V(special[tag])
        if iron and k=='Foot_R':vel=V((-.24,-.27,.17))
        if not iron:
            away={'LowerArm_L':(.14,-.83,.41),'Wrap_L':(.14,-1.,.51),
                  'Hand_L':(-.11,.34,.34),'Hand_R':(-.23,.68,.81),
                  'LowerArm_R':(-.38,.67,.55),'Wrap_R':(-.48,.99,.67)}
            if k in away:vel=V(away[k])
        axis=V([r.uniform(-1,1) for _ in range(3)]).normalized()
        spin=r.uniform(3.2,8.2)
        if tag in ('Sword','Shield','Chest','LowerLeg','UpperLeg','Mantle','Tabard','Train','Skirt'):spin=3.05
        if tag=='Greatsword':spin=0
        if tag=='Foot':spin=1.6
        if tag=='Head':axis=V((.15,1,.05)).normalized();spin=5.45
        bodies[k]=obj;paths[k]=[];offsets[k]=M.Translation(-center)
        for f in range(FLIGHT+1):
            t=f/60
            q=Q(axis,spin*t)
            p=center+vel*t+V((0,0,-4.905*t*t))
            if f:p.z=max(p.z,-float(np.min(local@np.array(q.to_matrix()[2])))+.0008)
            paths[k].append(M.Translation(p)@q.to_matrix().to_4x4())
            if f>=FLIGHT-3:
                obj.location=p;obj.rotation_quaternion=q
                for field in ('location','rotation_quaternion'):obj.keyframe_insert(field,frame=f-FLIGHT+4)
        rb.kinematic=True;rb.keyframe_insert('kinematic',frame=4)
        rb.kinematic=False;rb.keyframe_insert('kinematic',frame=5)
    # Resolve intersecting convex proxies before handing them over to Bullet.
    # Projection axes include vertical and horizontal directions. A separating
    # plane on any one of these axes guarantees disjoint convex hulls.
    angles=np.arange(32)*math.pi/16
    dirs=np.vstack(([0.,0.,1.],[[math.cos(a)*math.cos(b),math.sin(a)*math.cos(b),math.sin(b)]
                      for a in angles for b in np.arange(8)*math.pi/16]))
    keys=list(clouds)
    projections=[]
    for k in keys:
        m=np.array(paths[k][-1]@offsets[k])
        projections.append((clouds[k]@m[:3,:3].T+m[:3,3])@dirs.T)
    lo=np.stack([x.min(0) for x in projections]);hi=np.stack([x.max(0) for x in projections])
    shift=np.zeros((len(keys),3));i,j=np.triu_indices(len(keys),1)
    for it in range(120):
        delta=shift@dirs.T
        gap=np.maximum((lo+delta)[i]-(hi+delta)[j],(lo+delta)[j]-(hi+delta)[i])
        near=np.where(gap.max(1)<.003)[0]
        if not len(near):break
        for pair in near:
            a,b=i[pair],j[pair]
            d=dirs@(shift[a]-shift[b])
            ab=lo[a]-hi[b]+d;ba=lo[b]-hi[a]-d
            ix=np.argmax(np.maximum(ab,ba))
            move=.005-max(ab[ix],ba[ix])
            if move<0:continue
            u=dirs[ix]*move*(1 if ab[ix]>ba[ix] else -1)
            shift[a]+=u*.5;shift[b]-=u*.5
            for index in (a,b):shift[index,2]=max(shift[index,2],.002-lo[index,0])
    assert not len(near), 'Initial hull separation failed'
    print('separation',it,len(near),np.round(np.max(np.linalg.norm(shift,axis=1)),4))
    for k,delta in zip(keys,shift):
        for j,m in enumerate(paths[k]):
            t=j/FLIGHT
            m.translation+=V(delta)*(t*(2-t))
            if j>=FLIGHT-3:
                bodies[k].location=m.translation
                bodies[k].keyframe_insert('location',frame=j-FLIGHT+4)
    sim.frame_set(1)
    bpy.context.view_layer.update()
    for f in range(1,END-impact-FLIGHT+5):
        sim.frame_set(f)
        if f<=4:continue
        for k,obj in bodies.items():paths[k].append(obj.matrix_world.copy())
    bpy.context.window.scene=original
    objects=list(sim.objects)
    actions=[x.animation_data.action for x in objects if x.animation_data]
    bpy.data.scenes.remove(sim)
    for x in objects:bpy.data.objects.remove(x,do_unlink=True)
    for a in actions:bpy.data.actions.remove(a)
    for k,path in paths.items():
        pts=clouds[k]
        # Correct the sub-millimetre margin and sample the tail at rest.
        for j,m in enumerate(path):
            q=m@offsets[k]
            z=float(np.min(pts@np.array(q[2][:3])))+q[2][3]
            q[2][3]+=max(0.,.0004-z)
            path[j]=q if j else M.Identity(4)
        if k=='Greatsword':
            # Already at rest before the other parts reach the floor.
            for j in range(len(path)):path[j]=M.Identity(4)
        # Ease out the last rolling pieces, then hold twelve ticks at rest.
        stop=END-impact-12
        raw=path.copy()
        for j in range(stop-28,len(path)):
            u=min(1.,(j-stop+28)/28)
            t=stop-28+28*(u-.5*u*u)
            i=int(t)
            origin=offsets[k].inverted()
            a,b=raw[i]@origin,raw[i+1]@origin
            q=a.to_quaternion().slerp(b.to_quaternion(),t-i)
            path[j]=M.Translation(a.translation.lerp(b.translation,t-i))@q.to_matrix().to_4x4()@offsets[k]
        final=path[-1]
        peak=max((m@V(pts.mean(0))).length for m in path)
        drift=(path[-1]@V(pts.mean(0))-path[-8]@V(pts.mean(0))).length
        print('part',k,'peak',round(peak,3),'drift',round(drift,4),'end',np.round(np.array(final@V(pts.mean(0))),3),flush=True)
    return paths

def build(actor):
    impact=IMPACT[actor]
    dest=HERE.parent/actor/'Motion'
    # Build from the original rig and authored actions, never from a previous bake.
    src=dest/'animate.py'
    import runpy
    env=runpy.run_path(str(src))
    arm,mesh,scene=env['arm'],env['ob'],env['scene']
    groups=setup(actor,mesh,arm)
    print(actor,len(groups),len(mesh.data.vertices),len(mesh.data.polygons),flush=True)
    act=bpy.data.actions['Death']
    arm.animation_data.action=act
    scene.frame_set(impact)
    def coords():
        obj=mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
        pts=np.empty(len(obj.data.vertices)*3,np.float32)
        obj.data.vertices.foreach_get('co',pts)
        return pts.reshape((-1,3))
    # Pull the pommel clear of the left glove before the blade slides forward.
    if actor=='IronExecutioner':
        sword=arm.pose.bones['Greatsword']
        for tick in range(19,43):
            scene.frame_set(tick)
            m=sword.matrix.copy()
            m[1][3]+=.118*min(1.,(tick-18)/4)*min(1.,(43-tick)/14)
            sword.matrix=m
            sword.keyframe_insert('location',frame=tick,group='Greatsword')
    # Close the original few millimetres of clearance at back impact.
    scene.frame_set(impact)
    support='Belt' if actor=='MarrowGuard' else 'Shoulder_L'
    drop=float(coords()[groups[support],2].min())-.00045
    assert 0<drop<.005
    hips=arm.pose.bones['Hips']
    for tick in range(impact-4,impact+1):
        scene.frame_set(tick)
        u=(tick-impact+4)/4
        m=hips.matrix.copy()
        m[2][3]-=drop*u*u
        hips.matrix=m
        hips.keyframe_insert('location',frame=tick,group='Hips')
        if actor=='IronExecutioner':
            blade=arm.pose.bones['Greatsword']
            bpy.context.view_layer.update()
            m=blade.matrix.copy()
            m[2][3]+=drop*u*u
            blade.matrix=m
            blade.keyframe_insert('location',frame=tick,group='Greatsword')
    scene.frame_set(impact)
    start=coords()
    assert abs(start[groups[support],2].min()-.00045)<.00005
    print(actor,'contact',support,impact,drop,flush=True)
    clouds={key:start[ids] for key,ids in groups.items()}

    paths=simulate(actor,clouds)
    # Reconstruct each rigid transform in its parent space. Keep the existing
    # finger curls and the foot/toe shapes at release.
    pb=arm.pose.bones
    rest={b.name:b.matrix_local.copy() for b in arm.data.bones}
    at={b.name:b.matrix.copy() for b in pb}
    bag=act.layers[0].strips[0].channelbag(act.slots[0])
    for fc in list(bag.fcurves):
        for j in reversed(range(len(fc.keyframe_points))):
            if fc.keyframe_points[j].co.x>impact:fc.keyframe_points.remove(fc.keyframe_points[j],fast=True)
        fc.update()
    prev={b.name:b.rotation_quaternion.copy() for b in pb}
    for t in range(END-impact+1):
        for k in groups:
            bone=pb[k];p=bone.parent.name
            goal=paths[k][t]@at[k]
            base=(paths[p][t]@at[p] if p in paths else at[p])
            local=rest[k].inverted()@rest[p]@base.inverted()@goal
            q=local.to_quaternion()
            if prev[k].dot(q)<0:q.negate()
            bone.rotation_quaternion=q;prev[k]=q
            bone.location=local.translation
            for prop in ['location','rotation_quaternion']:
                bone.keyframe_insert(prop,frame=impact+t,group=k)
    # Other clips must restore every newly animated translation on state change.
    for a in list(bpy.data.actions):
        if a==act:continue
        arm.animation_data.action=a
        curves=a.layers[0].strips[0].channelbag(a.slots[0]).fcurves
        existing={fc.data_path for fc in curves}
        for k in groups:
            bone=pb[k]
            if bone.path_from_id('location') not in existing:
                bone.location=V();bone.keyframe_insert('location',frame=0,group=k)
            if bone.path_from_id('rotation_quaternion') not in existing:
                bone.rotation_quaternion=Q();bone.keyframe_insert('rotation_quaternion',frame=0,group=k)
    arm.animation_data.action=act
    for fc in bag.fcurves:
        for pt in fc.keyframe_points:pt.interpolation='LINEAR'
    for m in list(act.pose_markers):act.pose_markers.remove(m)
    for label,f in [('GroundImpact',impact),('Rest',END-12)]:act.pose_markers.new(label).frame=f
    if actor=='IronExecutioner':act.pose_markers.new('SwordRelease').frame=18
    verts=[];worst=0
    for f in range(END+1):
        scene.frame_set(f);v=coords()
        verts.append(v)
        if f>=impact:
            error=0.
            for k,ids in groups.items():
                m=np.array(paths[k][f-impact])
                error=max(error,np.max(np.abs(v[ids]-(clouds[k]@m[:3,:3].T+m[:3,3]))))
            worst=max(worst,error)
    print('max deviation from simulation',worst)
    vs=np.array(verts)
    print(actor,'range',vs.min((0,1)),vs.max((0,1)),'last speed',np.linalg.norm(vs[-1]-vs[-2],axis=1).max()*60)
    np.savez(CACHE/(actor+'.npz'),v=vs,tri=np.array([p.vertices[:] for p in mesh.data.polygons]),uv=np.array([p.vector[:] for p in mesh.data.uv_layers.active.uv],np.float32))
    (CACHE/(actor+'.json')).write_text(json.dumps(groups))
    if 'export' in sys.argv:
        assert worst<.0002 and np.max(np.abs(vs[-1]-vs[-10]))<.00001
        assert vs[:,:,2].min()>-.001
        print('rig',actor,len(arm.data.bones),flush=True)
        tri=np.array([p.vertices[:] for p in mesh.data.polygons])
        for a in list(bpy.data.actions):
            if a==act:continue
            arm.animation_data.action=a
            samples=[]
            for f in range(int(a.frame_range[1])+1):
                scene.frame_set(f);samples.append(coords())
            np.savez(CACHE/(actor+'-'+a.name+'.npz'),v=np.asarray(samples),tri=tri)
        arm.animation_data.action=bpy.data.actions['Idle']
        scene.frame_set(0)
        scene.frame_end=120
        bpy.context.preferences.filepaths.save_version=0
        bpy.ops.wm.save_as_mainfile(filepath=str(dest/(actor+'_Motion.blend')))
        bpy.ops.export_scene.fbx(filepath=str(dest/(actor+'_Motion.fbx')),object_types={'ARMATURE','MESH'},apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=True,bake_anim_use_all_actions=True,bake_anim_use_nla_strips=False,bake_anim_simplify_factor=0,path_mode='COPY',embed_textures=True)
        bpy.ops.export_scene.gltf(filepath=str(dest/(actor+'_Motion.glb')),export_format='GLB',export_animations=True,export_animation_mode='ACTIONS',export_yup=True,export_force_sampling=True,export_frame_range=False,export_optimize_animation_size=False)
for actor in ['MarrowGuard','IronExecutioner']:build(actor)

