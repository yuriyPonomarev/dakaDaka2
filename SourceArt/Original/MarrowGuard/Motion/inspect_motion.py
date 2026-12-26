# Cache evaluated triangles and signed ground distance, with independent stick checks.
import json
from mathutils.bvhtree import BVHTree
def vertex_set(prefix):
    ix={g.index for g in ob.vertex_groups if g.name.startswith(prefix)}
    return [v.index for v in ob.data.vertices if any(g.group in ix and g.weight>=.4 for g in v.groups)]
tri=np.array([p.vertices[:] for p in ob.data.polygons])
uv=np.array([p.vector[:] for p in ob.data.uv_layers.active.uv],np.float32)
regions={k:vertex_set(k) for k in ['Sword','Shield','Head','Chest','Hips','Tabard','RearTabard','Mantle','Spine','Jaw','Neck']}
for side in ('_L','_R'):
    for k in ('UpperArm','LowerArm','Hand','UpperLeg','LowerLeg','Foot'):
        regions[k+side]=vertex_set(k+side)
    regions['Hand'+side]+=[v.index for v in ob.data.vertices if any(ob.vertex_groups[g.group].name.endswith(side) and ob.vertex_groups[g.group].name.startswith(('Thumb','Little','Index','Middle','Ring')) for g in v.groups)]
    regions['Arm'+side]=regions['LowerArm'+side]+regions['Hand'+side]
    regions['Leg'+side]=regions['UpperLeg'+side]+regions['LowerLeg'+side]+regions['Foot'+side]+vertex_set('Toes'+side)
regions['Trunk']=sum([regions[n] for n in ('Head','Chest','Spine','Jaw','Neck','Hips','Mantle','Tabard','RearTabard')],[])
pairs=[('Arm_R','Arm_L'),('Arm_R','Trunk'),('Arm_L','Trunk'),('Sword','Shield')]
for side,item in [('_L','Shield'),('_R','Sword')]:
    pairs.extend((item,n) for n in ['Trunk','Leg_L','Leg_R','UpperArm_R','UpperArm_L','LowerArm'+side,'Arm_'+('R' if side=='_L' else 'L')])
    pairs.append(('Hand'+side,'Leg'+side))
sub={k:tri[np.all(np.isin(tri,v),axis=1)].tolist() for k,v in regions.items()}
summary={}
def sample(name,act,end):
    arm.animation_data.action=act
    coords=[];frames=[];minima=[];hits={};spans=[]
    joints=[k+x for x in ['r','l'] for k in ['upperarm_','lowerarm_','hand_']]
    for tick in range(2*end+1):
        f=tick//2
        scene.frame_set(tick)
        deps=bpy.context.evaluated_depsgraph_get()
        obj=ob.evaluated_get(deps)
        v=np.empty(len(obj.data.vertices)*3,np.float32)
        obj.data.vertices.foreach_get('co',v)
        v=v.reshape(-1,3)
        coords.append(v)
        minima.append({k:round(float(v[r,2].min()),5) for k,r in regions.items() if r})
        minima[-1]['all']=round(float(v[:,2].min()),5)
        frame={'t':f/30,'p':[],'axes':{}}
        for side in ['_R','_L']:
            for n in ['UpperArm','LowerArm','Hand']:
                b=arm.pose.bones[n+side]
                frame['p'].append(list(b.head*100))
            q=b.matrix.to_quaternion()@R[b.name].inverted()
            frame['axes']['hand_'+side[-1].lower()]={'up':list(q@X)}
        sword=arm.pose.bones['Sword']
        frame['weapon']=dict(guard=list(sword.head*100),tip=list((sword.head+6.93*(sword.tail-sword.head))*100))
        frame['pelvis']=list(pb['Hips'].head);frame['skull']=list(pb['Head'].head)
        frames.append(frame)
        xyz=v.tolist()
        trees={k:BVHTree.FromPolygons(xyz,sub[k],all_triangles=True) for k in set(sum([list(p) for p in pairs],[]))}
        for l,r in pairs:
            if trees[l].overlap(trees[r]):hits.setdefault(l+'/'+r,[]).append(tick/2)
    coords=coords[::2];frames=frames[::2]
    np.savez(cache/(name+'.npz'),v=np.asarray(coords),tri=tri,uv=uv)
    (cache/'sticks'/(name+'.json')).write_text(json.dumps(dict(weapon_lines=[["guard","tip"]],joints=joints,frames=frames,hz=30,clip=name,source='Blender')))
    summary[name]=dict(ground=minima,collisions=hits,first_last=float(abs(coords[0]-coords[-1]).max()),minimum=min(row['all'] for row in minima))
    print(name,summary[name]['minimum'],{k:len(v) for k,v in hits.items()},flush=True)
for name,end in dur.items():sample(name,acts[name],end)
(cache/'measurements.json').write_text(json.dumps(summary,indent=1))



