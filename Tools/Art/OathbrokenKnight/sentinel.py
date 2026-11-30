"""Build the 1500-triangle cuirass fitting from the posed Oathbroken Knight."""
import math
from collections import Counter
from pathlib import Path
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

root = Path.cwd()
source = root / 'SourceArt/Original/OathbrokenKnight'
review = root / 'Docs/Art/References/OathbrokenKnight/Sentinel'
review.mkdir(exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(source/'OathbrokenKnight.blend'),load_ui=False,use_scripts=False)
scene = bpy.context.scene
rig = next(o for o in scene.objects if o.type == 'ARMATURE')
for obj in list(scene.objects):
    if obj.name.startswith(('Culet |','Cuirass |','Breastplate |','Gorget |','Right pauldron |','Girdle','Baldric','Flank |','Tasset |')):
        bpy.data.objects.remove(obj,do_unlink=True)

kit = bpy.data.collections.new('Sentinel | torso equipment')
scene.collection.children.link(kit)
def finish(name):
    mat = bpy.data.materials[name].copy()
    mat.name = 'Sentinel | '+name
    # UV1 on the old armor baked its old overlaps; keep the reusable PBR layers.
    for node in list(mat.node_tree.nodes):
        if node.type in ('GROUP','UVMAP') or (node.type=='TEX_IMAGE' and node.image and node.image.name.startswith('knight-')):
            mat.node_tree.nodes.remove(node)
    return mat
iron, rim, brass, hide = map(finish,('Blackened iron','Burnished edges','Aged brass','Harness leather'))
parts=[]
def part(name, pts, faces, material, bone='Chest', borders=()):
    pts=list(map(Vector,pts))
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(pts,[],faces)
    mesh.update()
    mesh.materials.append(material)
    if borders:
        mesh.materials.append(rim)
        for i in borders:mesh.polygons[i].material_index=1
    uv=mesh.uv_layers.new(name='Metal grain')
    for face in mesh.polygons:
        axes=sorted(range(3),key=lambda i:abs(face.normal[i]))[:2]
        axes.sort()
        for li in face.loop_indices:
            p=pts[mesh.loops[li].vertex_index]
            uv.data[li].uv=(p[axes[0]]*3.15,p[axes[1]]*3.15)
    obj=bpy.data.objects.new(name,mesh)
    kit.objects.link(obj)
    obj.parent=rig
    obj.parent_type='BONE'
    obj.parent_bone=bone
    bpy.context.view_layer.update()
    obj.matrix_world=Matrix.Identity(4)
    bpy.context.view_layer.update()
    parts.append(obj)
    return obj

def row_faces(rows, closed):
    width=len(rows[0])
    return [(j*width+i,j*width+(i+1)%width,(j+1)*width+(i+1)%width,(j+1)*width+i)
            for j in range(len(rows)-1) for i in range(width if closed else width-1)]

def turn_edges(pts, faces, scale=.96):
    # A short return closes every exposed cut edge without duplicating the whole shell.
    count=Counter(tuple(sorted(e)) for face in faces for e in zip(face,face[1:]+face[:1]))
    boundary=[(a,b) for face in faces for a,b in zip(face,face[1:]+face[:1]) if count[tuple(sorted((a,b)))]==1]
    inside={}
    for i in {j for edge in boundary for j in edge}:
        x,y,z=pts[i]
        inside[i]=len(pts)
        pts.append((.007+(x-.007)*scale,-.014+(y+.014)*scale,z+.001))
    start=len(faces)
    faces.extend((b,a,inside[a],inside[b]) for a,b in boundary)
    return list(range(start,len(faces)))

# Each half runs from sternum/spine to the flank. The lower rim rises centrally;
# diagonal fans connect the clavicle to a sternum junction and ribcage turn.
front=[
 [(0,230,1360),(58,215,1346),(113,178,1314),(166,111,1289),(177,38,1307)],
 [(0,240,1370),(58,225,1356),(120,183,1324),(171,113,1299),(183,40,1314)],
 [(0,264,1411),(52,252,1400),(113,226,1416),(164,166,1378),(198,69,1401)],
 [(0,287,1495),(64,268,1483),(119,239,1464),(162,178,1470),(190,84,1451)],
 [(0,248,1546),(56,241,1534),(103,204,1524),(147,146,1521),(175,78,1492)],
 [(0,150,1573),(55,146,1577),(104,105,1596),(148,60,1582),(157,39,1527)],
 [(0,142,1582),(54,137,1587),(104,98,1604),(146,55,1588),(155,35,1530)]]
rear=[
 [(0,-111,1304),(55,-110,1301),(113,-88,1300),(156,-47,1302),(177,-4,1307)],
 [(0,-117,1314),(57,-116,1311),(115,-92,1310),(159,-50,1312),(183,-5,1314)],
 [(0,-134,1374),(66,-141,1390),(123,-118,1384),(170,-73,1384),(193,-8,1401)],
 [(0,-143,1460),(71,-154,1476),(122,-136,1471),(166,-95,1459),(190,-18,1451)],
 [(0,-123,1533),(60,-136,1527),(111,-130,1526),(145,-102,1511),(166,-64,1492)],
 [(0,-95,1587),(51,-100,1587),(104,-94,1595),(144,-66,1580),(152,-42,1530)],
 [(0,-89,1595),(50,-94,1595),(104,-88,1603),(143,-63,1588),(150,-39,1534)]]
def carapace(name,stations,back):
    pts=[];faces=[];seam={};edges=[];halves=[]
    for sign in (-1,1):
        rows=[]
        for j,row in enumerate(stations):
            ids=[]
            for i,(x,d,z) in enumerate(row):
                if i==0 and j in seam:
                    ids.append(seam[j]);continue
                if i==0:seam[j]=len(pts)
                if back and x>85 and j>=4:
                    d-=min(1,(x-85)/48)*30
                if sign<0 and j>=3 and i>=3 and not back:
                    x-=.55*max(x-144,0)
                    d+=.45*max(x-144,0)
                ids.append(len(pts));pts.append((.007+sign*x*.001,-d*.001,z*.001))
            rows.append(ids)
        halves.append(rows)
        for j in range(len(rows)-1):
            for i in range(4):
                a,b,c,d=rows[j][i],rows[j][i+1],rows[j+1][i+1],rows[j+1][i]
                if (j,i) in ((2,0),(2,2),(3,1),(4,2)):
                    polys=[(a,b,d),(b,c,d)] if (j+i)%2 else [(a,b,c),(a,c,d)]
                else:polys=[(a,b,c,d)]
                for f in polys:
                    if j in (0,5):edges.append(len(faces))
                    faces.append(f if (sign>0)!=back else tuple(reversed(f)))
    edges+=turn_edges(pts,faces)
    obj=part(name,pts,faces,iron,borders=edges)
    return [[Vector(pts[row[-1]]) for row in half] for half in halves]
front_side=carapace('Sentinel | breastplate',front,False)
back_side=carapace('Sentinel | backplate',rear,True)
for side in range(2):
    # Bridge the flank below the arm opening. Attach the neck-side shoulder tabs.
    spans=list(zip(front_side[side][:4],back_side[side][:4]))
    pts=[p for span in spans for p in span]
    fs=row_faces(spans,False)
    if side==0:fs=[f[::-1] for f in fs]
    part('Sentinel | flank hinge',pts,fs,iron)
    sign=(-1,1)[side]
    shoulder=[(.007+sign*x*.001,y*.001,z*.001) for x,y,z in
              ((103,-100,1603),(145,-55,1587),(144,62,1587),(105,88,1602))]
    part('Sentinel | shoulder bridge',shoulder,[(0,1,2,3) if sign>0 else (3,2,1,0)],iron)

SECTORS=14

def wrap(rx,fd,bd,z,tip=0,tilt=0):
    ring=[]
    for i in range(SECTORS):
        a=2*math.pi*i/SECTORS
        c=math.cos(a);x=rx*math.sin(a)
        ring.append((.007+x,-.015-(fd if c>=0 else bd)*c,z-tip*max(0,1-min(a,2*math.pi-a)/1.5)+tilt*x))
    return ring
def band(name,rows,mat,bone,highlight=()):
    pts=sum(rows,[]);fs=row_faces(rows,True)
    edges=[i for i in range(len(fs)) if i//SECTORS in highlight]
    if name.endswith('fauld'):
        shaped=[]
        for index, face in enumerate(fs):
            j,i=divmod(index,SECTORS)
            if j in (1,3,4) and i in (0,1,SECTORS-1,SECTORS-2,6,7):
                a,b,c,d=face
                shaped.extend(((a,b,d),(b,c,d)) if (i+j)%2 else ((a,b,c),(a,c,d)))
            else:shaped.append(face)
        fs=shaped
    edges+=turn_edges(pts,fs,.993 if mat==hide else .975)
    return part(name,pts,fs,mat,bone,borders=edges)
waist_rows=[
    wrap(.191,.163,.142,1.104,.074),wrap(.190,.164,.143,1.111,.074),
    wrap(.160,.154,.122,1.170),wrap(.164,.178,.124,1.236),
    wrap(.167,.186,.118,1.290),wrap(.169,.183,.116,1.395)]
for i,(x,y,z) in enumerate(waist_rows[3]):
    a=2*math.pi*i/SECTORS
    waist_rows[3][i]=(x,y,z+.032*abs(math.cos(2*a)))
band('Sentinel | fauld',waist_rows,iron,'Chest',(0,))
belt_rows=[]
for offset,lift in ((-.017,.0035),(-.012,.005),(.021,.005)):
    line=[]
    for i in range(SECTORS):
        angle=2*math.pi*i/SECTORS
        height=1.150+.018*math.sin(angle)+offset
        rail=[Vector(row[i]) for row in waist_rows]
        low,high=next((a,b) for a,b in zip(rail,rail[1:]) if a.z<=height<=b.z)
        p=low.lerp(high,(height-low.z)/(high.z-low.z))
        p+=Vector((math.sin(angle),-math.cos(angle),0))*lift
        line.append(tuple(p))
    belt_rows.append(line)
girdle=band('Sentinel | girdle',belt_rows,hide,'Chest')

# One shoulder retains the silhouette of the original knight. The shield top is
# a small fan around a raised boss; a narrow course follows its polygonal rim.
def joint(name):
    return rig.matrix_world @ rig.pose.bones[name].head
origin=joint('UpperArm_R')
down=(joint('LowerArm_R')-origin).normalized()
out=(Vector((-1,0,0))-down*down.dot(Vector((-1,0,0)))).normalized()
ahead=out.cross(down).normalized()
if ahead.y>0:ahead=-ahead
outline=[(-.45,-.6,-.034),(.15,-.99,-.015),(.68,-.89,.006),(.96,-.46,.033),
 (1.07,.03,.066),(.94,.49,.063),(.62,.89,.050),(.14,1.02,.012),(-.30,.70,-.030)]
for index,(start,end,width,length) in enumerate(((.081,.156,.094,.10),(.030,.102,.112,.121),(-.050,.052,.146,.15))):
    rows=[]
    for t,k in ((0,.70),(.87,1),(.95,1.01),(1,.985)):
        rows.append([origin+down*(start+(end-start)*t+h*(.30+.70*t))+
                     out*(u*width*k+.017)+ahead*(v*length*k) for u,v,h in outline])
    fs=row_faces(rows,False);pts=sum(rows,[])
    rimfaces=list(range(16,24))
    if index==2:
        # Anchor the outer plane on one shallow boss, as on the Vanguard cap.
        patch=fs[5]
        boss=len(pts)
        pts.append(sum((pts[v] for v in patch),Vector())/4+(out+ahead).normalized()*.004)
        fs[5]=(patch[0],patch[1],boss)
        fs.extend((patch[i],patch[(i+1)%4],boss) for i in (1,2,3))
        apex=len(pts);pts.append(origin-down*.089+out*.048)
        fs.extend((apex,i+1,i) for i in range(8))
    obj=part('Sentinel | pauldron '+str(index+1),pts,fs,iron,'UpperArm_R',rimfaces)
    if index==2:cop=obj

def tree(objects):
    pts=[];fs=[]
    for obj in objects:
        offset=len(pts)
        pts.extend(obj.matrix_world@v.co for v in obj.data.vertices)
        fs.extend(tuple(offset+i for i in p.vertices) for p in obj.data.polygons)
    return BVHTree.FromPolygons(pts,fs)
def buckle_point(x,z,lift):
    x+=.007
    hit=belt_surface.ray_cast(Vector((x,-.40,z)),Vector((0,1,0)),.35)[0]
    if hit is None:
        hit=Vector((x,-.177,z))
    return hit+Vector((0,-lift-.0045,0))
belt_surface=tree([girdle])
outline=[(-1,-.80),(-.82,-1),(.82,-1),(1,-.80),(1,.80),(.82,1),(-.82,1),(-1,.80)]
frame=[]
for scale,depth in ((1,.0035),(1,.007),(.72,.007),(.72,.0035)):
    frame.append([buckle_point(x*.032*scale,1.151+z*.012*scale+x*.002,depth) for x,z in outline])
part('Sentinel | girdle clasp',sum(frame,[]),row_faces(frame,True),brass)
pinrows=[[buckle_point(x,z,.008) for x in (-.022,.019)] for z in (1.148,1.152)]
part('Sentinel | buckle tongue',sum(pinrows,[]),[(0,1,3,2)],brass)

# The shield cross follows the outer cop, projected from its front.
cast=tree([cop])
crest_dir=(out*.7+ahead).normalized()
crest_u=down.cross(crest_dir).normalized()
center=origin+out*.097+ahead*.095
marker=[]
for x,y in [(0,0),(-.17,1),(.17,1),(.13,.24),(.77,.25),(.71,-.15),(.15,-.12),
            (.18,-.92),(-.17,-.92),(-.14,-.12),(-.72,-.18),(-.76,.22),(-.13,.22)]:
    p=center+crest_u*x*.034-down*y*.034
    hit=cast.ray_cast(p+crest_dir*.20,-crest_dir,.42)[0]
    marker.append((hit if hit is not None else p)+crest_dir*.0016)
part('Sentinel | oath cross',marker,[(0,i,1+i%12) for i in range(1,13)],brass,'UpperArm_R')

bpy.context.view_layer.update()
total=0
for ob in parts:
    ob.data.calc_loop_triangles()
    total+=len(ob.data.loop_triangles)
print('ARMOR TRIANGLES',total,flush=True)
assert total<=1500
scene.render.filepath='//Sentinel-fit.png'
bpy.context.preferences.filepaths.save_version=0
bpy.ops.outliner.orphans_purge(do_recursive=True)
bpy.ops.wm.save_as_mainfile(filepath=str(source/'OathbrokenKnight-Sentinel.blend'))
bpy.ops.object.select_all(action='DESELECT')
for obj in parts:obj.select_set(True)
bpy.ops.export_scene.gltf(filepath=str(source/'Sentinel-armor.glb'),export_format='GLB',use_selection=True,export_animations=False,export_skins=False)
scene.render.filepath=str(review/'Fitted.png')
bpy.ops.render.render(write_still=True)

