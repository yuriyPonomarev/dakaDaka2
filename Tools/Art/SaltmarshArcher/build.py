"""Author the Saltmarsh Archer in the approved family rig and the roster pose."""
from math import sin, cos, pi, tau, sqrt, radians
from pathlib import Path
import math
import bpy
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

root=Path.cwd()
source=root/'SourceArt/Original/SaltmarshArcher'
review=root/'Docs/Art/References/SaltmarshArcher'
bpy.ops.wm.open_mainfile(filepath=str(root/'SourceArt/Original/OathbrokenKnight/OathbrokenKnight.blend'),use_scripts=False)
scene=bpy.context.scene
body=scene.objects['AnatomicalSkeleton']
rig=next(o for o in scene.objects if o.type=='ARMATURE')
for ob in list(scene.objects):
    if ob.type=='MESH' and ob!=body and ob.name!='Studio floor':
        bpy.data.objects.remove(ob,do_unlink=True)
rig.name='Saltmarsh Archer'
V=Vector
def update():bpy.context.view_layer.update()
def unit(v):return V(v).normalized()
def joint(n):return rig.matrix_world@rig.pose.bones[n].head
def rotate(n,rotation):
    b=rig.pose.bones[n]
    m=rotation.to_4x4()@b.matrix
    m.translation=b.head
    b.matrix=m
    update()
def aim(n,direction):
    b=rig.pose.bones[n]
    rotate(n,(b.tail-b.head).rotation_difference(unit(direction)).to_matrix())
def basis(long,wide):
    x=unit(long);z=unit(x.cross(wide))
    return Matrix((x,z.cross(x),z)).transposed()
def reach(first,second,end,target,pole):
    shoulder=joint(first);elbow=joint(second)
    l1=(elbow-shoulder).length;l2=(joint(end)-elbow).length
    d=V(target)-shoulder
    axis=d.normalized();side=V(pole)-shoulder
    side=unit(side-axis*side.dot(axis))
    h=min(l1,(l1*l1-l2*l2+d.length_squared)/(2*d.length))
    pivot=shoulder+axis*h+side*sqrt(max(0,l1*l1-h*h))
    aim(first,pivot-shoulder)
    aim(second,V(target)-joint(second))

# Begin from the source anatomy, not the swordsman's hand pose.
for b in rig.pose.bones:
    b.matrix_basis=Matrix.Identity(4)
update()
aim('Spine',(.19,.03,1));aim('Chest',(.09,.015,1))
aim('Neck',(.11,.12,1));aim('Head',(.09,.24,1))
rotate('Head',Matrix.Rotation(radians(26),3,'Z'))
for side,target,pole,yaw in [('R',(-.565,-.015,.228),(-.48,-.59,.64),23),
                              ('L',(.339,.065,.228),(.52,-.54,.64),52)]:
    reach('UpperLeg_'+side,'LowerLeg_'+side,'Foot_'+side,target,pole)
    b=rig.pose.bones['Foot_'+side]
    m=Matrix.Rotation(radians(yaw),4,'Z')@b.bone.matrix_local
    m.translation=b.head;b.matrix=m;update()
aim('UpperArm_R',(-.59,-.09,-1));aim('LowerArm_R',(-.31,-.30,-1))
aim('Hand_R',(-.05,-.04,-1))
for finger in ['Index','Middle','Ring','Little']:
    for j,d in enumerate(((-.1,-.1,-1),(.25,-.05,-1),(.54,.15,-1)),1):
        if (n:=finger+str(j)+'_R') in rig.pose.bones:aim(n,d)
aim('Thumb1_R',(.82,-.3,-.65));aim('Thumb2_R',(.55,.05,-.8))
aim('UpperArm_L',(.47,.07,-1));aim('LowerArm_L',(1.06,-.68,-.83))
h='Hand_L'
bow_tilt=Matrix.Rotation(radians(-34),3,'Y')
original_axis=unit((.73,.02,1))
grip_axis=bow_tilt@original_axis
hand_dir=unit((.89,-.40,-.22))
palm_frame=basis(joint('Index1_L')-joint('Little1_L'),joint('Middle1_L')-joint(h))
rotate(h,basis(grip_axis,hand_dir)@palm_frame.transposed())
out=unit(hand_dir-grip_axis*hand_dir.dot(grip_axis))
inside=unit(out.cross(grip_axis))
fingers=('Index','Middle','Ring','Little')
knuckles=[joint(f+'1_L') for f in fingers]
center=sum(knuckles,V())/4
# The handle rests behind the finger pads. Chords of each phalanx run tangent
# to the wrap so long proximal bones do not take a shortcut through the wood.
grip=center+out*.003+inside*(max((q-center).dot(inside) for q in knuckles)+.033)
for f in fingers:
    for j,clearance in enumerate((.026,.024,.023),1):
        n=f+str(j)+'_L'
        d=joint(n)-grip
        radial=d-grip_axis*d.dot(grip_axis)
        radius=radial.length
        radial.normalize()
        tangent=unit(radial.cross(grip_axis))
        if tangent.dot(out)<0 and j==1:
            raise ValueError('Unexpected curling direction')
        k=min(1,clearance/radius)
        aim(n,-radial*sqrt(1-k*k)+tangent*k-grip_axis*.025)
# Establish the thumb roll against the wrap before folding it over the index.
index_level=(knuckles[0]-grip).dot(grip_axis)
for j,(level,x,y) in enumerate(((.018,-.024,-.014),(.013,-.018,.018)),1):
    n='Thumb'+str(j)+'_L'
    target=grip+grip_axis*(index_level+level)+out*x+inside*y
    aim(n,target-joint(n))
# Flex the index upward and close the thumb across the outer face of its tip.
for name,direction in (
    ('Index1_L',(.481656,-.859759,.169769)),
    ('Index2_L',(-.792036,-.609975,.024693)),
    ('Index3_L',(-.991566,-.085660,-.097253)),
    ('Thumb1_L',(.373447,-.915322,-.150740)),
    ('Thumb2_L',(.831785,-.464377,-.304117)),
):
    aim(name,direction)
update()
kit=bpy.data.collections.new('Saltmarsh | costume and props')
scene.collection.children.link(kit)
assets=[body]
def part(name,pts,faces,mat,bone,coords=None):
    pts=list(map(V,pts))
    mesh=bpy.data.meshes.new(name);mesh.from_pydata(pts,[],faces);mesh.update()
    mesh.materials.append(mat)
    uv=mesh.uv_layers.new(name='Surface')
    for face in mesh.polygons:
        axes=sorted(sorted(range(3),key=lambda k:abs(face.normal[k]))[:2])
        for i in face.loop_indices:
            v=mesh.loops[i].vertex_index
            uv.data[i].uv=coords[v] if coords is not None else (pts[v][axes[0]]*4,pts[v][axes[1]]*4)
    obj=bpy.data.objects.new(name,mesh);kit.objects.link(obj)
    obj.parent=rig;obj.parent_type='BONE';obj.parent_bone=bone
    update();obj.matrix_world=Matrix.Identity(4);update()
    assets.append(obj)
    return obj

def grid(rows,wrap=True,caps=False):
    n=len(rows[0])
    fs=[(j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i)
        for j in range(len(rows)-1) for i in range(n if wrap else n-1)]
    if caps:fs+= [tuple(reversed(range(n))),tuple(range((len(rows)-1)*n,len(rows)*n))]
    return fs
def shell(name,rows,mat,bone,closed=True,caps=False):
    return part(name,sum(rows,[]),grid(rows,closed,caps),mat,bone)
def tube(name,path,radius,mat,bone,sides=7):
    path=list(map(V,path));rows=[]
    for i,p in enumerate(path):
        tangent=unit(path[min(i+1,len(path)-1)]-path[max(i-1,0)])
        hint=V((0,1,0)) if abs(tangent.y)<.85 else V((1,0,0))
        u=unit(tangent.cross(hint));v=tangent.cross(u)
        rad=radius if isinstance(radius,(int,float)) else radius[i]
        rows.append([p+rad*(u*cos(tau*k/sides)+v*sin(tau*k/sides)) for k in range(sides)])
    return shell(name,rows,mat,bone,True,True)
def solid(name,color,rough=.72,metal=0):
    mat=bpy.data.materials.new(name);mat.diffuse_color=(*color,1);mat.use_nodes=True
    sh=mat.node_tree.nodes.get('Principled BSDF')
    sh.inputs['Base Color'].default_value=(*color,1)
    sh.inputs['Metallic'].default_value=metal;sh.inputs['Roughness'].default_value=rough
    return mat
def inherited(name):
    mat=bpy.data.materials[name].copy()
    mat.name='Marsh | '+name
    for n in list(mat.node_tree.nodes):
        if n.type in ('GROUP','UVMAP') or (n.type=='TEX_IMAGE' and n.image and n.image.name.startswith('knight-')):
            mat.node_tree.nodes.remove(n)
    return mat
bronze=inherited('Aged brass');steel=inherited('Burnished edges')
leather=inherited('Harness leather')
def pigment(name,base,seed,reed=False):
    mat=solid(name,base,.92)
    size=512;v,u=(np.indices((size,size))+.5)/size
    rng=np.random.default_rng(seed)
    tone=.90+.085*np.sin(u*tau*103)*np.cos(v*tau*93)+.038*rng.normal(size=(size,size))
    tone+=.05*np.cos(tau*(2*u+v))+.035*np.sin(tau*(5*v+u))
    rgb=np.array(base)*tone[:,:,None]
    if reed:
        mask=np.zeros_like(u)
        for cx in (.09,.19,.32,.54,.78):
            for k in range(3):
                height=rng.uniform(.21,.49);lean=rng.uniform(-.14,.16)
                t=(v-.02)/height
                curve=cx+lean*t+.025*np.sin(t*2)
                thick=.005+.009*np.sin(np.pi*np.clip(t,0,1))**2
                mask=np.maximum(mask,((t>0)&(t<1))*np.clip(1-np.abs(u-curve)/thick,0,1))
                for level in (.32,.58,.78):
                    blade=(t-level)/.28
                    side=1 if (k+int(10*level))%2 else -1
                    mid=curve+side*.027*blade
                    width=.007*np.sin(np.pi*np.clip(blade,0,1))
                    mask=np.maximum(mask,((blade>0)&(blade<1))*np.clip((width-abs(u-mid))*300,0,1))
        mask=np.clip(mask+.40*(np.abs(v-.096)<.004)+.45*(np.abs(v-.08)<.003),0,1)*(.68+.22*rng.random(u.shape))
        rgb=rgb*(1-mask[:,:,None])+np.array((.64,.51,.29))*mask[:,:,None]
    im=bpy.data.images.new(name+' | woven pigment',width=size,height=size)
    im.pixels.foreach_set(np.dstack((np.clip(rgb,0,1),np.ones_like(u))).astype(np.float32).ravel())
    im.pack();nt=mat.node_tree;t=nt.nodes.new('ShaderNodeTexImage');t.image=im
    nt.links.new(t.outputs['Color'],nt.nodes.get('Principled BSDF').inputs['Base Color'])
    return mat
linen=pigment('Marsh | ochre reed mantle',(.39,.33,.205),1,True)
collar=pigment('Marsh | worn flax edging',(.45,.38,.24),9)
skirt=pigment('Marsh | peat linen',(.31,.255,.187),3)
flap=pigment('Marsh | painted hide',(.345,.22,.143),4,True)
wood=solid('Marsh | oiled dark wood',(.098,.044,.017),.50)
horn=solid('Marsh | horn belly',(.058,.072,.048),.47)
cord=solid('Marsh | waxed cord',(.27,.178,.088),.79)
shaft=solid('Marsh | cane',(.26,.155,.067),.70)
feather=solid('Marsh | barred feathers',(.47,.33,.184),.92)
bar=solid('Marsh | feather barring',(.127,.077,.038),.91)
def rag(u,phase):
    return .028*abs(sin(13*u+phase))+.033*abs(sin(27*u+phase*2))+.018*abs(cos(44*u+phase))
# A shaped mantle runs from the fastening at the sternum over the left shoulder
# and around the back. Angular station changes form the diagonal hanging folds.
upper=joint('UpperArm_L');chest=joint('Chest')
cx=chest.x
controls=[
    ((cx-.005,-.155,1.545),(cx+.028,-.187,1.26)),
    ((cx+.035,-.163,1.548),(cx+.119,-.182,1.12)),
    ((upper.x-.058,-.127,1.573),(upper.x+.068,-.145,1.090)),
    ((upper.x+.022,-.044,1.575),(upper.x+.126,-.050,1.092)),
    ((upper.x+.034,.044,1.569),(upper.x+.135,.041,1.086)),
    ((upper.x-.02,.107,1.563),(upper.x+.057,.137,1.014)),
    ((cx+.039,.145,1.55),(cx+.088,.161,.976)),
    ((cx-.079,.117,1.533),(cx-.084,.156,1.06)),
    ((cx-.137,.059,1.535),(cx-.114,.105,1.28))]
# Each cut has a separate opening, displaced tip and depth in metres.
tears = [
    (.065,.013,.007,.045), (.158,.020,.012,.088), (.213,.008,.005,.033),
    (.326,.026,.012,.066), (.439,.013,.009,.097), (.511,.009,.014,.039),
    (.645,.025,.012,.083), (.724,.010,.007,.044), (.835,.023,.014,.103),
    (.947,.016,.012,.056),
]

# Fit only the draped arm. Limiting the collider to this limb keeps the open chest free.
arm_groups={g.index for g in body.vertex_groups if g.name in ('UpperArm_L','LowerArm_L')}
arm_verts={v.index for v in body.data.vertices if any(g.group in arm_groups and g.weight>.35 for g in v.groups)}
arm_pose=body.evaluated_get(bpy.context.evaluated_depsgraph_get())
arm_hull=BVHTree.FromPolygons([arm_pose.matrix_world@v.co for v in arm_pose.data.vertices],
                             [tuple(f.vertices) for f in body.data.polygons if all(i in arm_verts for i in f.vertices)])

def mantle_pt(u,t):
    q=min(u*(len(controls)-1),len(controls)-1-.000001);i=int(q);f=q-i
    top=V(controls[i][0]).lerp(V(controls[i+1][0]),f)
    low=V(controls[i][1]).lerp(V(controls[i+1][1]),f)
    rear=max(0,min(1,(u-.33)/.36))
    rear=rear*rear*(3-2*rear)
    low.z-=.178*rear
    low.y+=.070*rear
    p=top.lerp(low,t)
    normal=unit((p.x-cx,p.y,0))
    # Broad pleats open below the fastening and hang almost vertically at the hem.
    phase=tau*(5.4*u+.23*t+.13*sin(pi*u)*sin(pi*t))
    pleat=(.004+.021*sin(.68*pi*t))*(.72*cos(phase)+.28*cos(2*phase-.35))
    p+=normal*(.005+.017*sin(pi*t)+pleat)
    # Two lines radiate from the pin, following the weight of the unsupported panel.
    spread=min(1,u/.34)
    fall=.04+.34*spread
    envelope=min(1,u/.10)*max(0,1-max(0,u-.30)/.32)
    diagonal=.028*math.exp(-((t-fall)/.077)**2)+.016*math.exp(-((t-fall*.48)/.055)**2)
    p+=normal*(envelope*diagonal)
    if .20<u<.72:
        hit=arm_hull.ray_cast(p+normal*.14,-normal,.16)[0]
        if hit is not None:
            p+=normal*max(0,(hit-p).dot(normal)+.012)
    # Allow ease around the back of the moving elbow, including between fit stations.
    elbow_ease=math.exp(-((u-.54)/.13)**2)*sin(pi*t*.86)**1.4
    p.x+=.036*elbow_ease
    p.y+=.081*elbow_ease
    cut_height=0
    for tip,left,right,depth in tears:
        width=left if u<tip else right
        cut_height+=depth*max(0,1-abs(u-tip)/width)
    p.z+=t**6*(.014*sin(17*u)+.010*cos(39*u)+cut_height)
    return p

def sheet(name,fn,nu,nv,mat,bone,holes=()):
    pts=[];uv=[];fs=[]
    for j in range(nv+1):
        for i in range(nu+1):
            u=i/nu;t=j/nv;pts.append(fn(u,t));uv.append((u,1-t))
    for j in range(nv):
        for i in range(nu):
            if (i,j) in holes:continue
            k=j*(nu+1)+i;fs.append((k,k+nu+1,k+nu+2,k+1))
    return part(name,pts,fs,mat,bone,uv)
# Concentrate extra vertices at broken edges. The upper fabric stays sparse.
stations=sorted({i/32 for i in range(33)}|{x for tip,l,r,_ in tears for x in (tip-l,tip,tip+r)})
rows=[];pts=[];uv=[];faces=[]
for t in (0,.08,.15,.23,.32,.42,.57,.75,.92,1):
    samples=stations if t>=.92 else [i/32 for i in range(33)]
    row=[]
    for u in samples:
        row.append((u,len(pts)));pts.append(mantle_pt(u,t));uv.append((u,1-t))
    rows.append(row)
for top,lower in zip(rows,rows[1:]):
    j=0
    for (u,a),(v,b) in zip(top,top[1:]):
        start=j
        while j+1<len(lower) and lower[j+1][0]<=v:
            j+=1
        for k in range(start+1,j):
            faces.append((a,lower[k-1][1],lower[k][1]))
        faces.append((a,lower[j-1][1],lower[j][1],b))
cape=part('Mantle | torn one-shoulder cape',pts,faces,linen,'Chest',uv)

def folded(u,t):
    drop=(mantle_pt(u,1)-mantle_pt(u,0)).length
    width=.015+.051*min(1,u*5)*(.81+.19*sin(tau*(u-.10)))
    # The folded edge slopes from the pin and rolls back into the shoulder.
    sag=.054*sin(pi*min(1,u/.62))**1.4
    p=mantle_pt(u,.010+t*(width+sag)/drop)
    n=unit((p.x-cx,p.y,0))
    return p+n*(.003+.007*sin(pi*t))
fold=sheet('Mantle | turned shoulder fold',folded,32,4,collar,'Chest')
for ob in (cape,fold):
    for face in ob.data.polygons:
        face.use_smooth=True

def hip(u,t,index,left,right):
    a=left+(right-left)*u
    h=(.80,.83,.85,.79,.77,.81,.84,.76)[index]+.045*abs(2*u-1)
    z=1.082*(1-t)+(h+rag(u,index)*.75)*t
    radius=.175+.085*t+.014*sin(8*a+1.2*t)*t
    return V((radius*sin(a),-.012-(.142+.069*t)*cos(a),z+.028*sin(a)))
for i in range(8):
    l=-.42+i*tau/8
    sheet('Skirt | split linen %02d'%i,lambda u,t,i=i,l=l:hip(u,t,i,l,l+tau/8-.022),10,4,skirt,'Hips',{(3,3)} if i%3==0 else ())
# Split, tapering lengths below the waist follow the belt rather than a straight hem.
for index,(angle,length,halfwidth) in enumerate(((-.38,.395,.20),(.015,.444,.23),(.45,.325,.16),(2.91,.34,.22))):
    def pendant(u,t,angle=angle,length=length,halfwidth=halfwidth):
        a=angle+(u-.5)*2*halfwidth*(1-.35*t)+.09*t
        radius=.171+.094*t+.010*sin(pi*t)*cos(tau*u)
        end=length-.042*abs(2*u-1)-.030*abs(sin(12*u+angle))
        return V((radius*sin(a),-.021-(.161+.071*t)*cos(a),
                  1.111+.04*sin(a)-t*end-.063*(1-t)))
    sheet('Skirt | hanging tongue %02d'%index,pendant,7,5,skirt,'Hips',{(1,4),(4,3)} if index==1 else ())
def hipflap(u,t):
    a=-1.73+1.24*u+.09*t
    return V(((.180+.081*t)*sin(a),-.020-(.154+.074*t)*cos(a),
              1.137-.063*(1-t)-.026*cos(a)+t*(-.23-.075*u)+.008*sin(9*u)*t))
sheet('Skirt | reed-stamped hip guard',hipflap,9,4,flap,'Hips')
def belt(a,dz=0,lift=0):
    return V(((.187+lift)*sin(a),-.012-(.164+lift)*cos(a),1.080+.044*sin(a)+dz))
angles=[tau*i/28 for i in range(28)]
shell('Belt | canted leather',[[belt(a,h,e) for a in angles] for h,e in ((-.025,0),(-.022,.003),(.022,.003),(.025,0))],leather,'Hips')
def buckle(name,p,u,v,w,h,bone):
    u=unit(u);v=unit(v);normal=unit(u.cross(v))
    if normal.y>0:normal=-normal
    outline=[(-.48,-.46),(-.38,-.52),(.45,-.52),(.5,-.42),(.5,.44),(.42,.52),(-.44,.52),(-.5,.41)]
    rows=[[p+u*(x*w*k)+v*(y*h*k)+normal*z for x,y in outline] for k,z in ((1,0),(1,.003),(.73,.003),(.73,0))]
    shell(name,rows,bronze,bone)
    tube(name+' | pin',[p+normal*.005-u*w*.35,p+normal*.005+u*w*.18],.0025,bronze,bone)
buckle('Belt | buckle',belt(-.06,.0,.009),(1,0,.22),(-.22,0,1),.074,.063,'Hips')
def tree(objects):
    pts=[];fs=[];dg=bpy.context.evaluated_depsgraph_get()
    for obj in objects:
        ev=obj.evaluated_get(dg);offset=len(pts)
        pts.extend(ev.matrix_world@v.co for v in ev.data.vertices)
        fs.extend(tuple(offset+i for i in f.vertices) for f in ev.data.polygons)
    return BVHTree.FromPolygons(pts,fs)
surface=tree([body]+[o for o in assets if o.name.startswith('Mantle')])
path=[(-.132,.045,1.568),(-.141,-.040,1.583),(-.104,-.108,1.564),
      (.008,-.157,1.494),(.071,-.163,1.402),(.133,-.117,1.30),
      (.151,-.046,1.249),(.151,.043,1.255),(.124,.112,1.318),(.041,.14,1.404),(-.076,.132,1.514),(-.132,.045,1.568)]
path=[V(a).lerp(V(b),t/4) for a,b in zip(path,path[1:]) for t in range(4)]+[V(path[-1])]
rows=[]
for i,p in enumerate(path):
    tang=unit(path[min(i+1,len(path)-1)]-path[max(0,i-1)])
    outward=unit((p.x,p.y, max(0,p.z-1.51)*2))
    side=unit(tang.cross(outward))
    points=[p+side*k*.052 for k in (-.5,0,.5)]
    hits=[surface.ray_cast(q+outward*.15,-outward,.20)[0] for q in points]
    lift=max([.002]+[(h-q).dot(outward)+.004 for h,q in zip(hits,points) if h])
    # The long return of the sling passes behind the draped mantle.
    under=max(0,min(1,(i-13)/4))*max(0,min(1,(35-i)/4))*.056
    rows.append([q+outward*(lift-under) for q in points])
shell('Harness | diagonal quiver sling',rows,leather,'Chest',False)
along=unit(rows[13][1]-rows[11][1])
width=unit(rows[12][2]-rows[12][0])
outward=unit(along.cross(width))
if outward.y>0:outward.negate()
nearby=[point for row in rows[10:15] for point in row]
p=rows[12][1]+outward*(max((q-rows[12][1]).dot(outward) for q in nearby)+.003)
buckle('Harness | shoulder clasp',p,along,width,.061,.055,'Chest')


# Back quiver, rolled mouth, separate feathers with diagonal field markings.
bottom=V((.018,.243,1.026));mouth=V((-.227,.177,1.627))
qa=unit(mouth-bottom);qx=unit(qa.cross(V((0,1,0))));qy=qa.cross(qx)
def qloop(t,rx,ry):
    p=bottom.lerp(mouth,t)
    return [p+qx*rx*cos(tau*i/14)+qy*ry*sin(tau*i/14) for i in range(14)]
shell('Quiver | hollow hide case',[qloop(0,.043,.044),qloop(.15,.058,.05),qloop(.93,.076,.065),qloop(1,.078,.068),qloop(1,.072,.062),qloop(.79,.065,.056)],leather,'Chest')
for t in (.045,.81,1.0):
    rr=.045+.034*t;ry=.045+.023*t
    shell('Quiver | brass ferrule',[qloop(t-.022,rr+.002,ry+.002),qloop(t-.018,rr+.004,ry+.004),qloop(t,rr+.004,ry+.004)],bronze,'Chest')
for i in range(8):
    a=tau*i/8+.3
    p=mouth+qx*(cos(a)*.045)+qy*(sin(a)*.037)
    axis=unit(qa+qx*.17*cos(a)+qy*.13*sin(a))
    top=p+axis*(.205+.058*sin(i*2.6))
    tube('Quiver | visible shaft %02d'%i,[p-axis*.15,top],.004,shaft,'Chest',6)
    for j in range(3):
        q=unit(qx*cos(j*tau/3+a)+qy*sin(j*tau/3+a))
        pts=[];fs=[]
        for k in range(7):
            t=k/6;h=.13*t-.143
            span=(.004+.016*sin(t*pi*.78)+.005*t)*(1-.21*(k%2))
            c=top+axis*h
            pts.extend((c+q*.003,c+q*span+axis*.026))
            if k:fs.append((2*k-2,2*k-1,2*k+1,2*k))
        vane=part('Quiver | barred fletching',pts,fs,feather,'Chest')
        vane.data.materials.append(bar)
        for f in vane.data.polygons:f.material_index=int(f.index in (1,4))
# The rest-pose prop is swept through an S curve on each side of the grip.
# The string occupies the free gap on the inner side.
stations=[(-.523,-.455),(-.534,-.430),(-.514,-.400),(-.447,-.374),(-.342,-.348),
          (-.238,-.318),(-.160,-.269),(-.117,-.204),(-.101,-.143),(-.058,-.078),
          (0,0),(.056,.078),(.118,.139),(.178,.185),(.210,.231),
          (.214,.286),(.192,.346),(.170,.410),(.159,.470),(.167,.513),(.192,.538),(.216,.539)]
bowrows=[]
bowpoints=[]
for i,(x,z) in enumerate(stations):
    p=grip+V((x,-.012*(abs(z)/.54)**2,z));bowpoints.append(p)
    a=V((stations[min(len(stations)-1,i+1)][0]-stations[max(0,i-1)][0],0,
         stations[min(len(stations)-1,i+1)][1]-stations[max(0,i-1)][1]))
    side=unit(a.cross(V((0,1,0))))
    k=abs(z)/.54
    width=.008+.012*(1-k);thick=.006+.010*(1-k)
    bowrows.append([p+side*(width*cos(tau*j/8))+V((0,thick*sin(tau*j/8),0)) for j in range(8)])
bow=shell('Bow | reflex limbs',bowrows,wood,'Hand_L',True,True)
bow.data.materials.append(horn)
for poly in bow.data.polygons:
    if poly.index%8 in (1,2,3,4):poly.material_index=1
for idx in (1,4,8,12,16,19):
    for start,end in ((.10,.17),(.72,.78)):
        rows=[]
        for t in (start,end):
            row=[a.lerp(b,t) for a,b in zip(bowrows[idx],bowrows[idx+1])]
            mid=sum(row,V())/8;rows.append([mid+(q-mid)*1.10 for q in row])
        shell('Bow | brass binding',rows,bronze,'Hand_L')
for t in range(9):
    h=-.064+t*.015
    tube('Bow | leather lapping',[grip+grip_axis*h,grip+grip_axis*(h+.014)],.021-.002*abs(t-4)/4,leather,'Hand_L',9)
tube('Bow | string',[bowpoints[1],bowpoints[-3]],.0018,cord,'Hand_L',5)
# Cant the held prop about the grip so its string clears the forearm.
cant=bow_tilt@Matrix.Rotation(radians(25),3,original_axis)
for ob in kit.objects:
    if ob.name.startswith('Bow |') and 'leather lapping' not in ob.name:
        for v in ob.data.vertices:v.co=grip+cant@(v.co-grip)
        ob.data.update()
# Simple edge fittings on the leather hip guard, following its corners.
for u,t in ((.12,.12),(.87,.12),(.86,.91),(.12,.90)):
    p=hipflap(u,t);n=unit((p.x,p.y,0))
    tube('Hip guard | aged brass stud',[p+n*.001,p+n*.005],.008,bronze,'Hips',7)

# Place both feet against the same ground plane and frame actual bounds.
dg=bpy.context.evaluated_depsgraph_get()
def vertices(obj):
    ev=obj.evaluated_get(dg)
    return [ev.matrix_world@v.co for v in ev.data.vertices]
floor_z=min(p.z for p in vertices(body))
rig.location.z-=floor_z;update()
points=[p for obj in assets for p in vertices(obj)]
cam=scene.camera
direction=unit((0,-1,0))
cam.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler()
cam.data.type='ORTHO'
right=unit(direction.cross(V((0,0,1))))*-1
up=direction.cross(right).normalized()
xx=[p.dot(right) for p in points];yy=[p.dot(up) for p in points]
center=right*((min(xx)+max(xx))/2)+up*((min(yy)+max(yy))/2)
cam.location=center+direction*5
cam.data.ortho_scale=max((max(xx)-min(xx))/.75,max(yy)-min(yy))*1.075
scene.render.resolution_x=768;scene.render.resolution_y=1024;scene.render.resolution_percentage=100
scene.objects['Key'].data.color=(1,.873,.73)
scene.objects['Cool studio strip'].data.energy=40
scene.render.engine='CYCLES';scene.cycles.samples=32;scene.cycles.use_denoising=True
scene.render.filepath='//Archer.png'
scene.render.image_settings.file_format='PNG'
bpy.context.preferences.filepaths.save_version=0
credit=bpy.data.texts.new('Saltmarsh Archer | source')
credit.write('Concept 10: Saltmarsh Archer. Family body adapted from owner-provided SkeletonWarrior; BodyParts3D, The Database Center for Life Science, CC BY 4.0. New posed costume and equipment.')
bpy.ops.object.select_all(action='DESELECT');rig.select_set(True);bpy.context.view_layer.objects.active=rig
bpy.ops.outliner.orphans_purge(do_recursive=True)
bpy.ops.wm.save_as_mainfile(filepath=str(source/'SaltmarshArcher.blend'))
scene.render.filepath=str(review/'Archer.png');bpy.ops.render.render(write_still=True)
# Static review export with exactly the evaluated costume and body.
bpy.ops.object.select_all(action='DESELECT')
for obj in assets:
    ev=obj.evaluated_get(dg)
    mesh=bpy.data.meshes.new_from_object(ev,preserve_all_data_layers=True,depsgraph=dg)
    dup=bpy.data.objects.new(obj.name+' | posed',mesh)
    scene.collection.objects.link(dup);dup.matrix_world=ev.matrix_world.copy();dup.select_set(True)
bpy.ops.export_scene.gltf(filepath=str(source/'SaltmarshArcher.glb'),export_format='GLB',use_selection=True,export_animations=False)
print('ARCHER',len(assets),'meshes', 'ground offset',floor_z)

