# One UV set and a single lit material. Use spatial noise across UV boundaries.
import itertools
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(61),island_margin=.0019,margin_method='FRACTION',scale_to_bounds=False)
bpy.ops.object.mode_set(mode='OBJECT')
print('unwrapped',flush=True)
uv=mesh.uv_layers.active
size=2048
# Find faces folded back into their own projected island. Reserve a padded strip
# for a planar unwrap of those faces, leaving the rest of the charts intact.
def split_foldovers():
    chart=[]
    for p in mesh.polygons:
        pts=[uv.uv[k].vector.copy() for k in p.loop_indices]
        xs,ys=zip(*pts)
        chart.append((min(xs),max(xs),min(ys),max(ys),p.index,pts))
    def overlap(a,b):
        for tri in (a,b):
            for x,y in zip(tri,tri[1:]+tri[:1]):
                axis=V((y.y-x.y,x.x-y.x)).normalized()
                l=[t.dot(axis) for t in a];r=[t.dot(axis) for t in b]
                if min(max(l),max(r))-max(min(l),min(r))<6e-8:return False
        return True
    redo=set();sweep=[]
    for low,high,bottom,top,k,points in sorted(chart):
        sweep=[r for r in sweep if r[0]>low+5e-8]
        if any(min(top,y2)>max(bottom,y1)+5e-8 and overlap(points,tri) for _,y1,y2,tri in sweep):
            redo.add(k)
        else:sweep.append((high,bottom,top,points))
    if not redo:return
    print('repair',len(redo),'island folds')
    cols=16;stride=size//cols;rows=math.ceil(len(redo)/cols)
    for t in uv.uv:t.vector.y*=1-stride*rows/size
    for j,k in enumerate(sorted(redo)):
        p=mesh.polygons[k]
        pts=[mesh.vertices[i].co for i in p.vertices]
        u=max([a-b for a,b in itertools.combinations(pts,2)],key=lambda d:d.length).normalized()
        v=p.normal.cross(u)
        planar=np.array([(a.dot(u),a.dot(v)) for a in pts])
        planar-=planar.min(axis=0)
        planar*=(stride-10)/np.maximum(planar.max(axis=0),1e-8)
        planar+=[5+(j%cols)*stride,5+size-stride*(1+j//cols)]
        for t,pt in zip(p.loop_indices,planar):uv.uv[t].vector=pt/size
split_foldovers()
def raster():
    # Project actual surface points to the texels they cover.
    xyz=np.zeros((size,size,3),np.float32)
    ids=np.full((size,size),-1,np.int32)
    jitter=np.zeros((size,size),np.float32)
    edgefield=np.full((size,size),.25,np.float32)
    sides={}
    for p in mesh.polygons:
        for edge in p.edge_keys:sides.setdefault(edge,[]).append(p)
    corners=set()
    for edge,ps in sides.items():
        if len(ps)!=2 or ps[0].normal.dot(ps[1].normal)<.795 or ps[0].material_index!=ps[1].material_index:corners.add(edge)
    coords=np.array([v.co[:] for v in mesh.vertices])
    tex=np.array([t.vector[:] for t in uv.uv])*size-.5
    for p in mesh.polygons:
        bound=tex[p.loop_start:p.loop_start+3]
        a,b,c=bound
        x0,y0=np.maximum(0,np.ceil(bound.min(axis=0)).astype(int))
        x1,y1=np.minimum(size-1,np.floor(bound.max(axis=0)).astype(int))
        dx,dy=b-a;ex,ey=c-a;det=dx*ey-dy*ex
        if abs(det)<1e-8:continue
        X=np.arange(x0,x1+1)-a[0];Y=np.arange(y0,y1+1)[:,None]-a[1]
        q=(X*ey-Y*ex)/det;t=(Y*dx-X*dy)/det
        j,i=np.nonzero((q>=0)&(t>=0)&(q+t<=1))
        if not len(j):continue
        u,v=q[j,i,None],t[j,i,None]
        A,B,E=coords[list(p.vertices)]
        loc=(j+y0,i+x0)
        xyz[loc]=A+u*(B-A)+v*(E-A)
        ids[loc]=p.material_index
        jitter[loc]=random.uniform(-1,1)
        for edge,l,bary in zip(p.edge_keys,[(A,B),(B,E),(E,A)],[v[:,0],1-u[:,0]-v[:,0],u[:,0]]):
            if edge in corners:
                dist=2*p.area/math.dist(*l)
                edgefield[loc]=np.minimum(edgefield[loc],bary*dist)
    return ids,xyz,jitter,edgefield
ids,xyz,jitter,edgefield=raster()
active=ids>=0
xyz=xyz[active]
idx=ids[active]
jitter=jitter[active]
print('texels',len(idx),flush=True)
rng=np.random.default_rng(16)
field=rng.uniform(-1,1,128**3).astype(np.float32)
def noise(freq):
    g=xyz*freq
    ip=np.floor(g).astype(np.int32);fp=g-ip
    fp=fp*fp*(3-2*fp)
    x,y,z=fp.T
    i=ip[:,0]+ip[:,1]*128+ip[:,2]*16384
    def line(o):return field[(i+o)%len(field)]*(1-x)+field[(i+o+1)%len(field)]*x
    def plane(o):return (1-y)*line(o)+y*line(o+128)
    return ((1-z)*plane(0)+z*plane(16384)).astype(np.float32)
def region(*keys):return np.isin(idx,[list(palette).index(k) for k in keys])
base=np.array([rgb(c) for c in palette.values()])[idx]
coarse=noise(12);grain=noise(105);fibre=noise(360)
fine=rng.normal(0,1,len(idx))
cloth=region('scarf','fold','wrap','linen','cloth','patch')
skin=region('bone','warm','ridge','shade')
leather=region('hide','edge','dark')
ed=edgefield[active]
iron=region('steel','iron','soot','blade','lip','hollow')
alloy=region('bronze','copper','brass','stud')
fabric=region('rag','fray')
middle=noise(34); pits=noise(178)
tone=.055*coarse+.048*grain+.03*fibre+.035*jitter+.021*fine
tone+=skin*(.036*middle+.048*grain)+fabric*(.09*fine+.095*middle+.12*fibre)
tone+=leather*(.09*grain+.1*middle)
tone+=iron*(.07*coarse+.045*middle+.03*fine)
base*=1+tone[:,None]
# Rust accumulates in protected patches, leaving bare polished corners.
pitting=middle*.38+grain*.32+coarse*.33+fibre*.25+pits*.22+.071*fine
seam=np.maximum(0,1-ed/.008)
oxidation=np.clip((pitting+.147*seam-.409)*11,0,1)*iron
oxide=np.stack([.451+.119*coarse+.12*grain,.239+.066*coarse+.087*grain,.117+.043*coarse+.032*grain],axis=1)
base+=oxidation[:,None]*(oxide-base)
edge=np.clip((.003+.005*grain+.004*pits+.002*fine-ed)*460,0,1)*iron
edge*=.66
edgecol=np.stack([.78+.12*grain,.595+.11*grain,.434+.08*grain],axis=1)
base+=edge[:,None]*(edgecol-base)
rough=np.clip(.71+.15*fabric-.12*leather-.21*iron-.28*alloy+.11*grain+.074*coarse+.33*oxidation-.19*edge,.21,.97)
metallic=np.clip(iron*(.755+.08*middle-.73*oxidation)+alloy*.83+edge*.42,0,1)
maps=np.zeros((size,size,6),np.float32)
maps[active]=np.column_stack((base,np.ones_like(rough),rough,metallic))
for iteration in range(6):
    was=active.copy()
    for axis,step in ((0,1),(0,-1),(1,1),(1,-1)):
        mask=np.roll(was,step,axis)&~active
        yy,xx=np.where(mask)
        maps[mask]=maps[(yy-(step if axis==0 else 0))%size,(xx-(step if axis==1 else 0))%size]
        active|=mask
def texfile(name,data,linear):
    img=bpy.data.images.new(name,size,size,alpha=False)
    img.colorspace_settings.name='Non-Color' if linear else 'sRGB'
    pix=np.ones((size,size,4),np.float32)
    pix[:,:,:3]=np.clip(data,0,1)
    img.pixels.foreach_set(pix.ravel())
    img.file_format='PNG';img.filepath_raw=str(out/(name+'.png'));img.save()
    return img
color=texfile('IronExecutioner_BaseColor',maps[:,:,:3],False)
mr=texfile('IronExecutioner_MetalRough',maps[:,:,3:],True)
mat,bs=material('IronExecutioner')
tree=mat.node_tree
def texnode(img,loc):
    nd=tree.nodes.new('ShaderNodeTexImage');nd.image=img;nd.location=loc
    return nd.outputs[0]
tree.links.new(texnode(color,(-670,310)),bs.inputs['Base Color'])
sep=tree.nodes.new('ShaderNodeSeparateColor');sep.location=(-355,-70)
tree.links.new(texnode(mr,(-670,-45)),sep.inputs[0])
tree.links.new(sep.outputs[1],bs.inputs['Roughness'])
tree.links.new(sep.outputs[2],bs.inputs['Metallic'])
mesh.materials.clear();mesh.materials.append(mat)
for p in mesh.polygons:p.material_index=0
# Generic bone hierarchy. Keep a single deformable mesh, named vertex groups.
ad=bpy.data.armatures.new('IronExecutioner Skeleton')
arm=bpy.data.objects.new('IronExecutionerRig',ad)
sc.collection.objects.link(arm)
bpy.context.view_layer.objects.active=arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for k,(a,b,parent) in bones.items():
    bn=ad.edit_bones.new(k);bn.head=a;bn.tail=b
    if parent:bn.parent=ad.edit_bones[parent]
bpy.ops.object.mode_set(mode='OBJECT')
for k in bones:obj.vertex_groups.new(name=k)
for i,parts in enumerate(weights):
    for k,value in parts.items():obj.vertex_groups[k].add([i],value,'REPLACE')
obj.parent=arm
mod=obj.modifiers.new('Skin','ARMATURE');mod.object=arm
ad.display_type='STICK'
sc.unit_settings.system='METRIC'
bpy.context.view_layer.update()
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        sp=area.spaces.active;sp.overlay.show_overlays=False;sp.shading.color_type='TEXTURE'
        sp.region_3d.view_location=(0,-.12,1.015);sp.region_3d.view_distance=3.48
        sp.region_3d.view_rotation=V((.25,1,-.07)).to_track_quat('-Z','Y')
bpy.ops.object.select_all(action='DESELECT')
bpy.context.view_layer.objects.active=obj
bpy.context.preferences.filepaths.save_version=0
bpy.ops.file.pack_all()
bpy.ops.wm.save_as_mainfile(filepath=str(out/'IronExecutioner.blend'))
bpy.ops.export_scene.gltf(filepath=str(out/'IronExecutioner.glb'),export_format='GLB',export_animations=False,export_yup=True)
bpy.ops.export_scene.fbx(filepath=str(out/'IronExecutioner.fbx'),object_types={'ARMATURE','MESH'},apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,path_mode='RELATIVE')
