# Cache evaluated triangles and signed ground distance, with independent stick checks.
import json
from mathutils.bvhtree import BVHTree
def vertex_set(prefix):
    ix={g.index for g in ob.vertex_groups if g.name.startswith(prefix)}
    return [v.index for v in ob.data.vertices if any(g.group in ix and g.weight>=.4 for g in v.groups)]
tri=np.array([p.vertices[:] for p in ob.data.polygons])
uv=np.array([p.vector[:] for p in ob.data.uv_layers.active.uv],np.float32)
regions={}
for side in ['.R','.L']:
    for n in ('Hand','Foot','Thigh','Forearm','UpperArm'):
        regions[n+side]=vertex_set(n+side)
for n in ('Head','Chest','Scarf','Keyring','Hips','Spine'):regions[n]=vertex_set(n)
for side in ['.R','.L']:
    regions['Hand'+side]+=[v.index for v in ob.data.vertices if any(ob.vertex_groups[g.group].name.endswith(side) and ob.vertex_groups[g.group].name.startswith(('Thumb','Little','Index','Middle','Ring','Tip')) for g in v.groups)]
regions['Trunk']=regions['Head']+regions['Chest']+regions['Spine']+regions['Hips']
for side in ['.R','.L']:regions['Arm'+side]=regions['Forearm'+side]+regions['Hand'+side]
sub={k:tri[np.all(np.isin(tri,v),axis=1)].tolist() for k,v in regions.items()}
summary={}
def sample(name,act,end):
    arm.animation_data.action=act
    coords=[];frames=[];minima=[];hits={};spans=[]
    joints=[k+x for x in ['r','l'] for k in ['upperarm_','lowerarm_','hand_']]
    for f in range(end+1):
        scene.frame_set(f)
        deps=bpy.context.evaluated_depsgraph_get()
        obj=ob.evaluated_get(deps)
        v=np.empty(len(obj.data.vertices)*3,np.float32)
        obj.data.vertices.foreach_get('co',v)
        v=v.reshape(-1,3)
        coords.append(v)
        minima.append({k:round(float(v[r,2].min()),5) for k,r in regions.items() if r})
        minima[-1]['all']=round(float(v[:,2].min()),5)
        frame={'t':f/30,'p':[],'axes':{}}
        for side in ['.R','.L']:
            for n in ['UpperArm','Forearm','Hand']:
                b=arm.pose.bones[n+side]
                frame['p'].append(list(b.head*100))
            q=b.matrix.to_quaternion()@R[b.name].inverted()
            frame['axes']['hand_'+side[-1].lower()]={'up':list(q@X)}
        frames.append(frame)
        xyz=v.tolist()
        trees={k:BVHTree.FromPolygons(xyz,sub[k],all_triangles=True) for k in ('Arm.R','Arm.L','Trunk','Thigh.R','Thigh.L','Hand.R','Hand.L','Keyring')}
        for l,r in [('Arm.R','Arm.L'),('Arm.R','Trunk'),('Arm.L','Trunk'),('Hand.R','Thigh.R'),('Hand.L','Thigh.L'),('Keyring','Thigh.R'),('Keyring','Arm.R'),('Keyring','Arm.L')]:
            cross=trees[l].overlap(trees[r])
            if cross:hits.setdefault(l+'/'+r,[]).append(f)
        if name=='Death' and minima[-1]['all']<0:print('low',f,min(minima[-1],key=minima[-1].get),minima[-1]['all'])
        if 'test' in cache.name:
            base=pb['Keyring'].head
            q=pb['Hips'].matrix.to_quaternion()@R['Hips'].inverted()
            ids=regions['Keyring']
            tris=[[ids.index(i) for i in t] for t in sub['Keyring']] if not f else tris
            vals=(bind[ids]-np.array(P['Keyring']))
            checks=[]
            for deg in range(0,136,4):
                mat=q@rx(-deg)@ry(-10)
                pts=vals@np.array(mat.to_matrix()).T+np.array(base)
                tree=BVHTree.FromPolygons(pts.tolist(),tris,all_triangles=True)
                if not any(tree.overlap(trees[h]) for h in ('Arm.L','Arm.R','Thigh.L','Thigh.R')):checks.append(deg)
            print('angle',name,f,checks[:1],checks[-1:])
    np.savez(cache/(name+'.npz'),v=np.asarray(coords),tri=tri,uv=uv)
    (cache/'sticks'/(name+'.json')).write_text(json.dumps(dict(joints=joints,frames=frames,hz=30,clip=name,source='Blender')))
    summary[name]=dict(ground=minima,collisions=hits,first_last=float(abs(coords[0]-coords[-1]).max()),minimum=min(row['all'] for row in minima))
    print(name,summary[name]['minimum'],{k:len(v) for k,v in hits.items()},flush=True)
for name,end in dur.items():sample(name,acts[name],end)
(cache/'measurements.json').write_text(json.dumps(summary,indent=1))

