"""Build the posed Oathbroken Knight from family anatomy v4 and the four-view costume plate."""
from pathlib import Path
from math import sin, cos, asin, pi, tau, radians, sqrt
import math
import sys
import bpy
import numpy as np
from mathutils import Vector, Matrix

ROOT=Path.cwd()
OUT=ROOT/'SourceArt/Original/OathbrokenKnight'
REVIEW=ROOT/'Docs/Art/References/OathbrokenKnight'
LOG=ROOT/'Logs/ai-pipeline/oathbroken-knight'
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'SourceArt/Original/BellKeeper/BellKeeper-dressed-v4.blend'), load_ui=False,use_scripts=False)
scene=bpy.context.scene
body=scene.objects['AnatomicalSkeleton']
rig=next(o for o in scene.objects if o.type=='ARMATURE')
for o in list(scene.objects):
    if o.type=='MESH' and o!=body and o.name!='Studio floor':
        bpy.data.objects.remove(o,do_unlink=True)
rig.name='Oathbroken Knight | skeleton'
bpy.context.view_layer.objects.active=rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for n in ('BellClapper','BellGrip'):
    b=rig.data.edit_bones.get(n)
    if b:rig.data.edit_bones.remove(b)
bpy.ops.object.mode_set(mode='OBJECT')
V=Vector
def unit(v): return V(v).normalized()
def update(): bpy.context.view_layer.update()
def head(n):return rig.matrix_world@rig.pose.bones[n].head
def reorient(n,rotation):
    b=rig.pose.bones[n]
    m=rotation.to_4x4()@b.matrix
    m.translation=b.head
    b.matrix=m
    update()
def aim(n,direction):
    b=rig.pose.bones[n]
    reorient(n,(b.tail-b.head).rotation_difference(unit(direction)).to_matrix())
def basis(long,wide):
    x=unit(long)
    z=unit(x.cross(wide))
    return Matrix((x,z.cross(x),z)).transposed()
# Guard centre and actual blade axis, all distances in metres.
guard=V((.091,-.305,1.045))
axis=unit((-.219,.040,1))
wide=unit((1,.04,.217))
normal=unit(wide.cross(axis))
wide=unit(axis.cross(normal))
def sword_pt(x,y,h):return guard+wide*x+normal*y+axis*h
def grip_hand(side,height):
    sign=1 if side=='R' else -1
    hand='Hand_'+side
    knuckle='Middle1_'+side
    middle=sword_pt(0,.022*sign,height)
    # Across the handle: index above little finger, knuckles at the edge of the grip.
    wrist=middle-unit((sign,.07,-.09))*(head(knuckle)-head(hand)).length
    shoulder=head('UpperArm_'+side)
    el=head('LowerArm_'+side)
    l1=(el-shoulder).length;l2=(head(hand)-el).length
    delta=wrist-shoulder;direction=delta.normalized()
    pole=V((-.53 if side=='R' else .53,.005,1.16))-shoulder
    perpendicular=unit(pole-direction*pole.dot(direction))
    along=(l1*l1-l2*l2+delta.length_squared)/(2*delta.length)
    elbow=shoulder+direction*along+perpendicular*sqrt(max(0,l1*l1-along*along))
    aim('UpperArm_'+side,elbow-shoulder)
    aim('LowerArm_'+side,wrist-head('LowerArm_'+side))
    src=basis(head(knuckle)-head(hand),head('Index1_'+side)-head('Little1_'+side))
    dest=basis(middle-wrist,axis)
    reorient(hand,dest@src.transposed())
    for finger in ('Index','Middle','Ring','Little'):
        n=finger+'1_'+side
        h=(head(n)-guard).dot(axis)
        for j,(x,y) in enumerate(((.020,.006),(.010,-.020),(-.011,-.015)),1):
            n=finger+str(j)+'_'+side
            if n in rig.pose.bones:aim(n,sword_pt(sign*x,sign*y,h-.004*j)-head(n))
    for j,(x,y) in enumerate(((-.015,-.010),(.002,-.021)),1):
        n='Thumb'+str(j)+'_'+side
        aim(n,sword_pt(sign*x,sign*y,height+.032)-head(n))
grip_hand('R',.241)
grip_hand('L',.126)
update()
body.name='AnatomicalSkeleton'
# Keep new equipment editable and rigidly attached to its anatomical contact.
collection=bpy.data.collections.new('Oathbroken | harness and equipment')
scene.collection.children.link(collection)
transforms={b.name:(rig.matrix_world@b.matrix@b.bone.matrix_local.inverted()).inverted() for b in rig.pose.bones}
mats={}
def make_mat(name,low,high,metal,rough,scale):
    m=bpy.data.materials.new(name);m.use_nodes=True
    m.diffuse_color=(*high,1)
    nt=m.node_tree;sh=nt.nodes.get('Principled BSDF')
    sh.inputs['Metallic'].default_value=metal;sh.inputs['Roughness'].default_value=rough
    # Packed, tileable pigment / oxide. Also visible through standard glTF PBR nodes.
    size=256
    y,x=np.mgrid[:size,:size]/size
    rng=np.random.default_rng(len(mats)+73)
    field=np.zeros_like(x)
    for f,a in ((2,.29),(4,.18),(9,.12),(18,.09),(39,.07),(73,.045)):
        for _ in range(3):
            k,l=rng.integers(-f,f+1,2)
            field+=a/1.73*np.sin(tau*(k*x+l*y)+rng.uniform(0,tau))
    field=np.clip(.48+field+.075*rng.normal(size=x.shape),0,1)
    if name in ('Madder linen','Harness leather'):
        field=np.clip(field+.06*np.cos(tau*80*x)*np.cos(tau*56*y),0,1)
    colors=np.asarray(low)+(np.asarray(high)-low)*field[:,:,None]
    if metal>.45:
        # Fine oxidation islands, stippling and short rubbing strokes in the finish.
        for _ in range(105):
            cx,cy=rng.random(2);length=rng.uniform(.002,.024);yaw=rng.uniform(0,pi)
            dx=x-cx;dy=y-cy
            line=(abs(dx*cos(yaw)+dy*sin(yaw))<length)&(abs(-dx*sin(yaw)+dy*cos(yaw))<.0015)
            colors[line]=colors[line]*.60+np.array([.46,.29,.16])*.40
        colors+=rng.normal(0,.012,(size,size,1))
    image=bpy.data.images.new(name+' | grain',width=size,height=size)
    rgba=np.ones((size,size,4),dtype=np.float32);rgba[:,:,:3]=colors
    image.pixels.foreach_set(rgba.ravel());image.pack()
    tex=nt.nodes.new('ShaderNodeTexImage');tex.image=image
    nt.links.new(tex.outputs['Color'],sh.inputs['Base Color'])
    bump=nt.nodes.new('ShaderNodeBump');bump.inputs['Distance'].default_value=.0008
    bump.inputs['Strength'].default_value=.19
    nt.links.new(tex.outputs['Color'],bump.inputs['Height']);nt.links.new(bump.outputs[0],sh.inputs['Normal'])
    mats[name]=m
    return m
sys.path.insert(0,str(Path(__file__).resolve().parent))
from forged_metal import build_finish
maps=OUT/'PBR'
iron=build_finish('Blackened iron','iron',maps)
rim=build_finish('Burnished edges','edge',maps)
brass=build_finish('Aged brass','brass',maps)
blade=build_finish('Sword steel','sword',maps)
leather=make_mat('Harness leather',(.227,.158,.113),(.321,.226,.160),.03,.81,1)
linen=make_mat('Madder linen',(.304,.150,.132),(.432,.209,.174),0,.93,1)
lining=make_mat('Dark lining',(.015,.012,.013),(.055,.038,.033),0,.95,1)
objs=[]
def part(name,verts,faces,mat,bone,bevel=0):
    inv=transforms[bone]
    pts=[V(v) for v in verts]
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata([inv@p for p in pts],[],faces);mesh.update();mesh.materials.append(mat)
    obj=bpy.data.objects.new(name,mesh);collection.objects.link(obj);obj.parent=rig
    uv=mesh.uv_layers.new(name='Plate projection')
    for poly in mesh.polygons:
        a,b,c=(pts[i] for i in poly.vertices[:3])
        normal=(b-a).cross(c-a)
        omit=max(range(3),key=lambda j:abs(normal[j]))
        dims=[i for i in range(3) if i!=omit]
        for ix in poly.loop_indices:
            p=pts[mesh.loops[ix].vertex_index]
            uv.data[ix].uv=(p[dims[0]]*3.7,p[dims[1]]*3.7)
    obj.vertex_groups.new(name=bone).add(list(range(len(pts))),1,'REPLACE')
    if bevel:
        mod=obj.modifiers.new('Hammered corner','BEVEL');mod.width=bevel;mod.segments=1
    mod=obj.modifiers.new('Skeleton','ARMATURE');mod.object=rig
    objs.append(obj)
    return obj
def surface(name,rows,mat,bone,closed=True,caps=False,thick=0,bevel=0,skip=None):
    n=len(rows[0]);fs=[]
    for j in range(len(rows)-1):
        for i in range(n if closed else n-1):
            if skip and skip(j,i):continue
            k=(i+1)%n;fs.append((j*n+i,j*n+k,(j+1)*n+k,(j+1)*n+i))
    if caps:fs.extend([tuple(reversed(range(n))),tuple((len(rows)-1)*n+i for i in range(n))])
    o=part(name,[v for row in rows for v in row],fs,mat,bone,bevel)
    if thick:
        m=o.modifiers.new('Forged thickness','SOLIDIFY');m.thickness=thick;m.offset=0
        o.modifiers.move(len(o.modifiers)-1,0)
    return o
def tube(name,path,radius,mat,bone,closed=False,n=6):
    pts=list(map(V,path));rows=[]
    for i,p in enumerate(pts):
        prev=pts[i-1] if closed or i else p
        nxt=pts[(i+1)%len(pts)] if closed or i+1<len(pts) else p
        d=unit(nxt-prev);ref=V((0,0,1)) if abs(d.z)<.88 else V((1,0,0))
        a=unit(d.cross(ref));b=d.cross(a)
        rows.append([p+radius*(a*cos(j*tau/n)+b*sin(j*tau/n)) for j in range(n)])
    if closed:rows.append(rows[0])
    return surface(name,rows,mat,bone,caps=not closed)
def stud(name,p,rad,mat,bone):
    # A low faceted rivet head rather than a smooth pearl.
    p=V(p);v=[p+V((0,0,k*rad)) for k in (-.82,.82)]
    for j in range(6):v.append(p+rad*V((sin(tau*j/6),cos(tau*j/6),0)))
    f=[(k,2+j,2+(j+1)%6) if k else (k,2+(j+1)%6,2+j) for j in range(6) for k in (0,1)]
    return part(name,v,f,mat,bone)
def ring(rx,ry,z,cx=0,cy=0,count=20,drop=0):
    return [V((cx+rx*sin(a),cy-ry*cos(a),z-drop*max(0,cos(a))**3)) for a in [tau*i/count for i in range(count)]]
def cross_shape():
    return [(-.15,1),(.15,1),(.105,.24),(.24,.105),(.70,.19),(.70,-.19),(.24,-.105),(.105,-.24),(.19,-1),(-.19,-1),(-.105,-.24),(-.24,-.105),(-.70,-.19),(-.70,.19),(-.24,.105),(-.105,.24)]
def emblem(name,form,mat,bone):
    vs=[form(0,0)]+[form(x,z) for x,z in cross_shape()]
    return part(name,vs,[(0,1+i,1+(i+1)%16) for i in range(16)],mat,bone)


# Helmet ordinate at the raised brow, pointed crown and flared occipital edge.
hx,hy=.029,.040
def helm(a,rx,ry,z,keel=0):
    x=rx*sin(a);y=-ry*cos(a)-keel*max(0,cos(a))**9
    twist=.10
    return V((hx+x*cos(twist)-y*sin(twist),hy+x*sin(twist)+y*cos(twist),z))
angles=[tau*i/16 for i in range(16)]
def hrow(rx,ry,z):return [helm(a,rx,ry,z) for a in angles]
crown=[]
for rx,ry,z in ((.099,.151,1.782),(.103,.154,1.812),(.093,.141,1.852),(.066,.110,1.891),(.023,.064,1.915),(.003,.018,1.932)):
    crown.append([helm(a,rx,ry,z+.007*cos(2*a)*(rx/.103)) for a in angles])
surface('Helm | hammered ogival skull',crown,iron,'Head',caps=True,bevel=.0015)
# Nape, cheek guards and flared bottom rim, open beneath the hinged visor.
side_angles=[.85+(tau-1.70)*i/16 for i in range(17)]
nape=[[helm(a,rx,ry,z+.010*cos(2*a)) for a in side_angles] for rx,ry,z in
      ((.112,.157,1.637),(.097,.146,1.666),(.095,.144,1.734),(.103,.154,1.806))]
surface('Helm | one-piece flared nape',nape,iron,'Head',False,thick=.003)
tube('Helm | bevel of nape',nape[0],.0025,rim,'Head')
for a in (-1.17,1.17):
    tube('Helm | cheek ridge',[helm(a,.113,.159,1.642),helm(a,.097,.149,1.693),helm(a,.102,.156,1.758)],.0022,rim,'Head')
# Black inset visible inside the ocular slit and the punched breathing bars.
mask_angles=[-1.34+2.68*i/32 for i in range(33)]
surface('Helm | dark recessed visor lining',[[helm(a,.098,.151,z,.014) for a in mask_angles]
        for z in (1.657,1.806)],lining,'Head',False)
def visor(a,rx,ry,z,drop):return helm(a,rx,ry,z-drop*max(0,cos(a))**3,.024)
vrows=[[visor(a,rx,ry,z,d) for a in mask_angles] for rx,ry,z,d in
       ((.102,.149,1.688,.033),(.106,.155,1.708,.026),(.109,.167,1.759,.007),
        (.109,.168,1.776,.002),(.104,.164,1.782,.001))]
def air(j,i):return j==1 and i in (4,7,10,13,18,21,24,27)
surface('Visor | pierced bevor and central keel',vrows,iron,'Head',False,thick=.0022,skip=air)
tube('Visor | lower turned hem',vrows[0],.0021,rim,'Head')
brows=[[helm(a,rx,ry,z-.009*abs(sin(a)),.025) for a in mask_angles] for rx,ry,z in
       ((.108,.169,1.798),(.104,.166,1.810),(.100,.155,1.825),(.080,.115,1.865))]
surface('Visor | projecting brow',brows,iron,'Head',False,thick=.002)
tube('Visor | light on brow',brows[0],.002,rim,'Head')
for a in (-1.27,1.27):
    p=helm(a,.109,.158,1.788)
    stud('Visor | pivot boss',p,.011,rim,'Head')
    stud('Visor | pivot pin',p+V((.006*sin(a),-.006*cos(a),0)),.0047,brass,'Head')
for a in (-.80,.80,-1.9,1.9,pi):
    stud('Helm | nape rivet',helm(a,.105,.158,1.663),.0038,brass,'Head')

# Whole backplate; the front is three overlapping metal lames over an arming doublet.
def torso(a,rx,ry,z,peak=0):
    x=.007+rx*sin(a); y=-.031-ry*cos(a)-.016*max(cos(a),0)**8
    return V((x,y,z+peak*max(0,cos(a))**3))
ts=[tau*i/24 for i in range(24)]
liner_rows=[[torso(a,rx,ry,z) for a in ts] for rx,ry,z in
            ((.146,.106,1.055),(.135,.105,1.19),(.161,.126,1.34),(.196,.137,1.45),(.168,.119,1.545),(.082,.070,1.595))]
surface('Culet | dark arming doublet',liner_rows,lining,'Chest',caps=True)
from cuirass import build_shell
front_panels=build_shell(part,stud,iron,rim,brass)
# Narrow underlaps close the side seam between the returned front and back.
for side in (-1,1):
    pts=[V((.007+side*(x-.011+(.035*max(0,min(1,(z-1.42)/.05)) if side>0 else 0)),y,z)) for x,y,z in
         ((.187,-.042,1.132),(.180,.020,1.136),(.168,.031,1.291),
          (.183,.045,1.420),(.148,.050,1.473),(.150,-.047,1.477),
          (.195,-.055,1.420),(.172,-.048,1.286))]
    faces=[(0,1,2,7),(7,2,3,6),(6,3,4,5)]
    if side<0:faces=[tuple(reversed(f)) for f in faces]
    gusset=part('Cuirass | side underlap',pts,faces,iron,'Chest')
    mod=gusset.modifiers.new('Side flange','SOLIDIFY');mod.thickness=.002
    gusset.modifiers.move(len(gusset.modifiers)-1,0)
gorget=[ring(rx,ry,z,.016,-.005,20,d) for rx,ry,z,d in
        ((.158,.128,1.568,.023),(.114,.111,1.581,.020),(.089,.091,1.612,.014),(.090,.091,1.626,.014))]
surface('Gorget | turned standing collar',gorget,iron,'Chest',thick=.003)
tube('Gorget | lip',gorget[-1],.0022,rim,'Chest',True)
for i in (1,4,8,12,16,19):stud('Gorget | rivet',gorget[1][i],.004,brass,'Chest')

# The asymmetric shoulder defence consists of three overlapping lames and a domed cop.
shoulder=head('UpperArm_R')
arm_dir=unit(head('LowerArm_R')-shoulder)
arm_side=unit(V((-1,0,0))-arm_dir*arm_dir.dot(V((-1,0,0))))
arm_front=unit(arm_side.cross(arm_dir))
if arm_front.y>0:arm_front.negate()
# An asymmetrical shield-shaped shoulder cop. The front face spans two wide
# corners; the tips stop at different heights above the elbow. Underlapping
# leaves taper toward the arm instead of wrapping it in parallel hoops.
outline=[(-.38,-.61,-.036),(.15,-.95,-.010),(.64,-.92,.003),
         (.97,-.52,.020),(1.08,-.03,.051),(.98,.37,.068),
         (.69,.85,.048),(.22,1.04,-.005),(-.28,.68,-.038)]
def shoulder_course(h,rx,ry,shape,flare=1):
    row=[]
    for outward,front,level in outline:
        row.append(shoulder+arm_dir*(h+level*shape)+
                   arm_side*(outward*rx)+arm_front*(front*ry*flare))
    return row
for label,profile in (
    ('lower lame',((.116,.066,.079,.20),(.164,.070,.078,.72))),
    ('second lame',((.056,.082,.095,.16),(.125,.099,.105,.70))),
    ('first lame',((.019,.092,.105,.28),(.091,.107,.119,.69))),
    ('ridged cop',((-.089,.014,.033,.03),(-.072,.072,.089,.14),
                   (-.041,.115,.131,.23),(.032,.150,.147,.80)))):
    rows=[shoulder_course(h,rx,ry,sag) for h,rx,ry,sag in profile]
    surface('Right pauldron | '+label,rows,iron,'UpperArm_R',False,thick=.0038,bevel=.0014)
    if label=='ridged cop':
        apex=shoulder-arm_dir*.079-arm_side*.033
        fan=[apex]+rows[0]
        part('Right pauldron | crown closure',fan,[(0,i,i+1) for i in range(1,len(fan)-1)],iron,'UpperArm_R')
        tube('Right pauldron | hammered ridge',[row[5]+arm_side*.0008 for row in rows],.0016,rim,'UpperArm_R')
        for i in (2,6,7):
            stud('Right pauldron | brass border pin',rows[-1][i]-arm_dir*.009,.0048,brass,'UpperArm_R')
    tube('Right pauldron | rolled edge',rows[-1],.0023,rim,'UpperArm_R')
    for i in (1,7):
        stud('Right pauldron | articulation',rows[-1][i]-arm_dir*.008,.005,brass,'UpperArm_R')
def closest_surface(point,direction,targets):
    from mathutils.bvhtree import BVHTree
    dg=bpy.context.evaluated_depsgraph_get()
    if isinstance(targets,list):
        verts=[];faces=[]
        for ob in targets:
            ev=ob.evaluated_get(dg);offset=len(verts)
            verts.extend(ev.matrix_world@v.co for v in ev.data.vertices)
            faces.extend(tuple(offset+i for i in f.vertices) for f in ev.data.polygons)
        return BVHTree.FromPolygons(verts,faces)
    p=V(point);d=unit(direction)
    hit,n,_,dist=targets.ray_cast(p+d*.30,-d,.60)
    return hit+d*.0019 if hit is not None else p
update()
shoulder_tree=closest_surface(None,None,[o for o in objs if 'ridged cop' in o.name])
def shoulder_badge(x,z):
    # Parameterize the visible crown of the cop directly so the emblem
    # follows its sloped facets above the first articulation seam.
    u=5.84+.74*x
    i=int(u);f=u-i
    top=rows[2][i].lerp(rows[2][i+1],f)
    low=rows[3][i].lerp(rows[3][i+1],f)
    mid=top.lerp(low,.53-.42*z)
    return mid+unit(arm_side*.68+arm_front*.74)*.003
def draped_cross(name,fn,mat,bone):
    # Subdivide the applique so every arm follows the actual compound surface.
    vs=[];fs=[];corners=cross_shape();n=5
    for k,a in enumerate(corners):
        b=corners[(k+1)%len(corners)];ids={}
        for i in range(n+1):
            for j in range(n-i+1):
                ids[i,j]=len(vs);vs.append(fn((i*a[0]+j*b[0])/n,(i*a[1]+j*b[1])/n))
        for i in range(n):
            for j in range(n-i):
                fs.append((ids[i,j],ids[i+1,j],ids[i,j+1]))
                if i+j<n-1:fs.append((ids[i+1,j],ids[i+1,j+1],ids[i,j+1]))
    return part(name,vs,fs,mat,bone)
draped_cross('Right pauldron | oath cross',shoulder_badge,brass,'UpperArm_R')
# Bracers taper to the wrist and have distinct cuff bands.
for side in ('R','L'):
    bone='LowerArm_'+side;el=head(bone);wrist=head('Hand_'+side)
    d=unit(wrist-el);e=unit(d.cross(V((0,0,1))));f=d.cross(e)
    def bracer_row(t,r):
        return [el+(wrist-el)*t+r*(e*cos(tau*i/10)+.88*f*sin(tau*i/10)) for i in range(10)]
    rows=[bracer_row(t,r) for t,r in ((.14,.052),(.27,.051),(.77,.039),(.91,.040))]
    surface('Vambrace '+side,rows,iron,bone,thick=.003,bevel=.001)
    for t,r in ((.18,.054),(.84,.042)):
        surface('Vambrace | binding '+side,[bracer_row(t-.028,r),bracer_row(t+.028,r)],leather,bone,thick=.002)
        stud('Vambrace | binding pin',bracer_row(t,r+.002)[0],.004,brass,bone)


# Tabard is cut in unequally long panels; holes open in the cloth surface.
def tab(a,t,idx,u):
    bottom=(.406,.842,.818,.478,.473,.824,.795,.668)[idx]
    torn=.060*sin(14*u+2*idx)+.028*cos(31*u+idx)+.022*sin(56*u+.6*idx)
    bottom+=.085*abs(2*u-1)+.42*torn
    bottom+=.13*abs(sin(a))**3
    z=1.123+(bottom-1.123)*t+t**7*.58*torn
    basin=.014*sin(13*a+2*t)+.009*sin(22*a-1.3*t)
    radius=(.154+.053*t+basin*(.30+.70*t))
    depth=(.116+.079*t+basin*(.22+.78*t))
    return V((.003+radius*sin(a)-.016*t, .01-depth*cos(a)+.025*t*sin(3*a+.6),z))
starts=[-.49,.43,1.20,2.04,3.09,3.91,4.57,5.17,5.79]
def fabric_pt(idx,u,t):
    a=starts[idx]+.009+(starts[idx+1]-starts[idx]-.018)*u+.027*t*sin(5*u+idx)
    return tab(a,t,idx,u)
# The dye is part of the cloth texture. Bake the front cross in warp/weft UVs
# so it follows folds without an overlapping applique mesh.
def tabard_print():
    source=next(n.image for n in linen.node_tree.nodes if n.type=='TEX_IMAGE')
    sw,sh=source.size
    pixels=np.empty(sw*sh*4,np.float32)
    source.pixels.foreach_get(pixels)
    grain=pixels.reshape(sh,sw,4)
    w,h=256,768
    v,u=np.mgrid[0:h,0:w]
    v=(v+.5)/h;u=(u+.5)/w
    rgba=grain[(v*sh*2.4).astype(int)%sh,(u*sw*.62).astype(int)%sw].copy()
    x=(u-.51)/.335;y=(.44-v)/.115
    mask=np.zeros(x.shape,dtype=bool)
    corners=cross_shape()
    for (x1,y1),(x2,y2) in zip(corners,corners[1:]+corners[:1]):
        if y1!=y2:
            mask^=((y1>y)!=(y2>y)) & (x < (x2-x1)*(y-y1)/(y2-y1)+x1)
    tone=rgba[:,:,0]
    ink=np.stack((.390+.23*tone,.247+.17*tone,.146+.15*tone),axis=-1)
    wear=np.random.default_rng(38).uniform(size=(h,w))>.08
    rgba[:,:,:3]=np.where((mask&wear)[:,:,None],ink,rgba[:,:,:3])
    image=bpy.data.images.new('Madder linen | printed cross',width=w,height=h)
    image.pixels.foreach_set(rgba.reshape(-1));image.pack()
    m=linen.copy();m.name='Madder linen | heraldic front'
    next(n for n in m.node_tree.nodes if n.type=='TEX_IMAGE').image=image
    return m
printed_linen=tabard_print()

for idx in range(8):
    nu,nv=25,26
    rows=[[fabric_pt(idx,i/nu,j/nv) for i in range(nu+1)] for j in range(nv+1)]
    def tears(j,i):
        u,t=(i+.5)/nu,(j+.5)/nv
        for cx,cy,w,h,slant in ((.68,.78,.058,.071,.19),(.22,.988,.067,.13,-.21),(.51,.98,.037,.065,.16)):
            if abs(u-cx-slant*(t-cy))/w+abs(t-cy)/h<1:return True
        return False
    # Sample the torn boundary and folds at full resolution, then collapse the
    # interior before binding. The editable mesh and the export both use this
    # sparse result. Thin cloth renders on both sides from the same surface.
    panel=surface('Madder tabard | gore '+str(idx+1),rows,printed_linen if idx==0 else linen,
                  'Hips',False,skip=tears)
    if idx==0:
        uv=panel.data.uv_layers.active
        for loop in panel.data.loops:
            j,i=divmod(loop.vertex_index,nu+1)
            uv.data[loop.index].uv=(i/nu,j/nv)
    reduction=panel.modifiers.new('Conserve folds and torn edges','DECIMATE')
    reduction.ratio=.085
    reduction.use_collapse_triangulate=True
    panel.modifiers.move(len(panel.modifiers)-1,0)
    bpy.context.view_layer.objects.active=panel
    bpy.ops.object.modifier_apply(modifier=reduction.name)
# Canted girdle floats just above the actual pelvis crests and captures the cloth.
def belt(a,h=0,extra=0):
    x=(.166+extra)*sin(a);y=-.017-(.159+extra)*cos(a)
    return V((x,y,1.112+.245*x+.050*y+h))
ba=[tau*i/40 for i in range(40)]
surface('Girdle | broad worn leather',[[belt(a,h,d) for a in ba] for h,d in
        ((-.027,0),(-.023,.004),(.020,.004),(.025,0))],leather,'Hips',thick=.0035)
def buckle(name,p,dx,dz,w,h,bone):
    dx=unit(dx);dz=unit(dz)
    path=[p+dx*(a*w)+dz*(b*h) for a,b in ((-.44,-.5),(.44,-.5),(.5,-.39),(.5,.39),(.43,.5),(-.43,.5),(-.5,.39),(-.5,-.39))]
    tube(name+' | frame',path,.004,brass,bone,True)
    tube(name+' | pin',[p-dx*w*.41,p+dx*w*.12+V((0,-.004,0)),p+dx*w*.45],.002,brass,bone)
buckle('Girdle buckle',belt(-.12,0,.010),V((1,0,.17)),V((-.17,0,1)),.073,.056,'Hips')
# Tassets widen just below the belt, exposing linen between overlapping hip leaves.
for side in (-1,1):
    for k in range(2):
        aa=[side*(.36+.9*i/8) for i in range(9)]
        rows=[]
        for h,r in ((.023,0),(-.03,.008),(-.085,.017)):
            rows.append([belt(a,h-.050*k-.032*(1-abs(2*i/8-1))+.021*cos(a),r+.013) for i,a in enumerate(aa)])
        surface('Flank | leather tasset',rows,leather,'Hips',False,thick=.004)
        for i in (1,7):stud('Tasset | nail',rows[1][i],.004,brass,'Hips')
# Continuous diagonal harness contour traced above the shell at the front and back.
update()
chest_tree=closest_surface(None,None,[o for o in objs if o.name.startswith(('Culet |','Breastplate |','Cuirass | fitted','Gorget | turned'))])
strap_centres=[]
def strap(name,path,width,bone):
    path=list(map(V,path))
    path=[a.lerp(b,t/5) for a,b in zip(path,path[1:]) for t in range(5)]+[path[-1]]
    rows=[]
    for i,p in enumerate(path):
        t=unit(path[min(i+1,len(path)-1)]-path[max(i-1,0)])
        out=unit((p.x,p.y+.02,0)) if abs(p.x)+abs(p.y)>.001 else V((0,-1,0))
        tangent=unit(t.cross(out))
        rest=[p+tangent*k*width for k in (-.5,0,.5)]
        lift=max((closest_surface(q,out,chest_tree)-q).dot(out) for q in rest)
        rows.append([q+out*(lift+.005) for q in rest])
    if name=="Baldric | chest":
        strap_centres.extend(row[1] for row in rows)
    return surface(name,rows,leather,bone,False,thick=.004)
strap('Baldric | chest',[(.140,.008,1.57),(.135,-.073,1.564),(.087,-.140,1.531),(.030,-.176,1.485),
        (-.042,-.177,1.423),(-.107,-.161,1.363),(-.160,-.114,1.309),(-.170,-.035,1.287)],.035,'Chest')
strap('Baldric | back',[(.140,.008,1.57),(.125,.062,1.555),(.084,.100,1.519),(.030,.108,1.469),
       (-.041,.111,1.41),(-.105,.088,1.356),(-.154,.051,1.313),(-.170,-.035,1.287)],.035,'Chest')
for p in ((.03,-.180,1.484),(-.006,.110,1.437)):
    buckle('Baldric buckle',closest_surface(p,unit((p[0],p[1]+.02,0)),chest_tree)+unit((p[0],p[1]+.02,0))*.012,V((.72,0,-.69)),V((.69,0,.72)),.045,.048,'Chest')
for a in (-.50,-.71,.41,.63,1.67,2.04):
    stud('Girdle | stud',belt(a,0,.006),.0035,brass,'Hips')
# Small, legible construction details from the four-view plate.
for idx in (-1,1):
    a=idx*.69
    path=[helm(a,.097,.150,1.814),helm(a,.091,.139,1.848),helm(a*.74,.067,.111,1.884),helm(0,.022,.067,1.917)]
    tube('Helmet | crown panel seam',path,.0013,rim,'Head')
    for a in (idx*.64,idx*.94):
        stud('Helmet | visor pin',visor(a,.105,.155,1.704,.031),.0033,brass,'Head')
# Hanging keeper has a skived end with a single hammered brass stud.
strap_rows=[]
for t,w in ((0,.019),(.30,.020),(.77,.018),(1,.006)):
    c=belt(-.68,-.006,.012)+V((-.026*t,-.026*sin(pi*t)-.012*t,-.208*t))
    strap_rows.append([c+V((w*k,.001*k,0)) for k in (-1,1)])
surface('Girdle | pendant leather end',strap_rows,leather,'Hips',False,thick=.004)
stud('Girdle | pendant rivet',sum(strap_rows[-2],V())/2+V((0,-.003,0)),.005,brass,'Hips')
# Narrow borders around bracers leave the iron body readable at thumbnail size.
for side in ('R','L'):
    ob=next(o for o in objs if o.name=='Vambrace '+side)
    for row in (0,3):
        pts=[transforms['LowerArm_'+side].inverted()@ob.data.vertices[row*10+i].co for i in range(10)]
        tube('Vambrace | hem',pts,.0018,rim,'LowerArm_'+side,True)

# Long straight diamond-ground greatsword, with tapered cutting bevels and brass throat.
swordbone='Hand_R'
def sword_loop(h,w,d):
    return [sword_pt(x,y,h) for x,y in ((0,d),(.75*w,.48*d),(w,0),(.76*w,-.52*d),(0,-d),(-.76*w,-.52*d),(-w,0),(-.75*w,.48*d))]
rows=[sword_loop(h,w,d) for h,w,d in ((-.006,.049,.010),(-.075,.053,.011),(-.25,.048,.009),(-.76,.032,.006),(-.89,.024,.005),(-1.065,.0008,.0006))]
surface('Greatsword | ridged double-edged blade',rows,blade,swordbone,caps=True)
outline=[(-.133,-.022),(-.127,.007),(-.107,.003),(-.049,.015),(0,.019),(.072,.010),(.116,.004),(.128,.011),(.138,-.019),(.115,-.014),(.052,-.008),(0,-.006),(-.069,-.011)]
gu=[[sword_pt(x,y,z) for x,z in outline] for y in (-.013,.013)]
surface('Greatsword | arched quillons',gu,rim,swordbone,caps=True,bevel=.0028)
for ends in ((-.128,-.019),(.130,-.013)):
    x,z=ends;tube('Greatsword | gilt guard end',[sword_pt(x-.004,.013,z),sword_pt(x+.003,.013,z+.019)],.0025,brass,swordbone)
def spindle(name,hrows,material):
    return surface(name,[[sword_pt(rad*sin(a),rad*cos(a),h) for a in [tau*i/10 for i in range(10)]] for h,rad in hrows],material,swordbone,caps=True)
spindle('Greatsword | leather-bound grip',((.013,.025),(.047,.025),(.155,.021),(.272,.024),(.292,.022)),leather)
helix=[sword_pt(.024*cos(a),.024*sin(a),.032+.24*i/160) for i in range(161) for a in [tau*11*i/160]]
tube('Greatsword | spiral binding',helix,.0019,leather,swordbone,n=4)
for h in (.022,.286):
    spindle('Greatsword | ferrule',((h-.005,.025),(h+.005,.025)),rim)
spindle('Greatsword | brass wheel pommel',((.291,.014),(.302,.027),(.328,.040),(.349,.025),(.357,.004)),brass)

# Select model only for portable export. Save the editable file in the hero camera.
scene.camera.data.ortho_scale=2.11
scene.render.engine='CYCLES'
scene.cycles.samples=24
scene.cycles.use_denoising=True
scene.render.resolution_x=640;scene.render.resolution_y=900;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.render.image_settings.color_mode='RGB'
scene.render.film_transparent=False
floor=scene.objects['Studio floor']
# Tall neutral reflection card: a continuous moving highlight describes the
# bulge of the cuirass and breaks at the creases of the shoulder shield.
card_data=bpy.data.lights.new('Cool studio strip','AREA')
card_data.shape='RECTANGLE';card_data.size=1.05;card_data.size_y=2.35
card_data.energy=66;card_data.color=(.78,.86,1.0)
card=bpy.data.objects.new('Cool studio strip',card_data)
scene.collection.objects.link(card)
card.location=(-1.45,-1.25,2.15)
card.rotation_euler=(V((0,0,1.42))-card.location).to_track_quat('-Z','Y').to_euler()
update()
lights=[o for o in scene.objects if o.type=='LIGHT']
home={o:o.matrix_world.copy() for o in lights+[floor]}
focus=V((.021,0,.958))
def camera(theta):
    a=radians(theta)
    scene.camera.location=focus+V((sin(a)*6,-cos(a)*6,.25))
    scene.camera.rotation_euler=(focus-scene.camera.location).to_track_quat('-Z','Y').to_euler()
    for o,m in home.items():
        o.matrix_world=Matrix.Rotation(a+radians(17),4,'Z')@m
    update()
views=((-17,'01-three-quarter'),(0,'02-front'),(-90,'03-right'),(180,'04-back'))
camera(views[0][0])
from bake_lighting import bake_metal_light
from cuirass_finish import coat_front_plates
cuirass_metal=coat_front_plates(front_panels,strap_centres,maps)
bake_metal_light(scene,objs,(iron,rim,brass,blade,cuirass_metal),maps)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.object.select_all(action='DESELECT')
for o in objs+[rig,body]:o.select_set(True)
bpy.context.view_layer.objects.active=rig
source=bpy.data.texts.get('Source and modifications')
if source:source.write('\nOathbroken Knight. BodyParts3D / The Database Center for Life Science, CC BY 4.0. Owner-approved v4 anatomy; new two-hand pose, harness, armor, sword and cloth.\n')
# The export is a static prop in the authored pose. Export evaluated meshes and
# retain the original editable, weighted rig in the .blend file.
scene.render.filepath='//OathbrokenKnight.png'
bpy.ops.outliner.orphans_purge(do_recursive=True)
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.region_3d.view_perspective='CAMERA'
            area.spaces.active.shading.color_type='MATERIAL'
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'OathbrokenKnight.blend'))
for theta,view in views:
    camera(theta)
    scene.render.filepath=str(REVIEW/(view+'.png'))
    bpy.ops.render.render(write_still=True)
# Matched camera, alternate strip reflection for material inspection.
camera(views[0][0])
target=V((-.04,-.01,1.49))
offset=(scene.camera.location-focus).normalized()
scene.camera.location=target+offset*6
scene.camera.rotation_euler=(target-scene.camera.location).to_track_quat('-Z','Y').to_euler()
scene.camera.data.ortho_scale=1.0
for angle,name in ((0,'Metal-studio'),(58,'Metal-raking')):
    camera_light=Matrix.Translation(target)@Matrix.Rotation(radians(angle),4,'Z')@Matrix.Translation(-target)
    for o in lights:o.matrix_world=camera_light@home[o]
    scene.render.filepath=str(REVIEW/(name+'.png'))
    bpy.ops.render.render(write_still=True)
# Flatten evaluated meshes in posed space for maximum compatibility.
bpy.ops.object.select_all(action='DESELECT')
deps=bpy.context.evaluated_depsgraph_get()
static=[]
for o in objs+[body]:
    ev=o.evaluated_get(deps)
    mesh=bpy.data.meshes.new_from_object(ev,preserve_all_data_layers=True,depsgraph=deps)
    dup=bpy.data.objects.new(o.name+' | posed',mesh)
    scene.collection.objects.link(dup);dup.matrix_world=ev.matrix_world.copy();dup.select_set(True)
    static.append(dup)
bpy.ops.export_scene.gltf(filepath=str(OUT/'OathbrokenKnight.glb'),export_format='GLB',use_selection=True,export_animations=False,export_extras=False)
print('STATIC MESHES',len(static),'BODY VERTICES',len(body.data.vertices))

