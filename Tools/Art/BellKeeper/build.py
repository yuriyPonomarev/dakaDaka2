"""Author the Bell Keeper costume and bind it to DakaDaka's original anatomical skeleton.
Run from the development checkout with Invoke-Blender.ps1 Tools/Art/BellKeeper/build.py.
"""
import bpy
import bmesh
import json
import math
import sys
from mathutils import Vector, noise
from pathlib import Path

folder = Path(__file__).resolve().parent
root = folder.parents[2]
source = root / "SourceArt/Original/BellKeeper"
unity = root / "Assets/Emberdelve/Art/Models/Original/BellKeeper"
source.mkdir(parents=True, exist_ok=True)
unity.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(root / "SourceArt/Original/AshenWarden/AshenWarden.blend"), load_ui=False)
rig = bpy.data.objects["WardenRig"]
body = bpy.data.objects["WardenSkin"]
rig.animation_data_clear()
for action in list(bpy.data.actions):
    bpy.data.actions.remove(action)
for b in rig.pose.bones:
    b.matrix_basis.identity()
rig.name, rig.data.name = "BellKeeperRig", "BellKeeperSkeleton"
body.name, body.data.name = "Anatomy", "OssuaryAnatomy"
bm = bmesh.new()
bm.from_mesh(body.data)
discard = [v for v in bm.verts if all(body.data.materials[f.material_index].name not in {"AgedBone","EyeSocket"} for f in v.link_faces)]
bmesh.ops.delete(bm, geom=discard, context="VERTS")
# Remove the original tubular ribs and sternum before rebuilding the thorax in broad planes.
seen=set()
remove=[]
for seed in bm.verts:
    if seed in seen:
        continue
    stack=[seed]
    group=[]
    while stack:
        v=stack.pop()
        if v in seen:
            continue
        seen.add(v)
        group.append(v)
        stack.extend(e.other_vert(v) for e in v.link_edges)
    axes=list(zip(*(v.co for v in group)))
    lo=[min(a) for a in axes]
    hi=[max(a) for a in axes]
    width=hi[0]-lo[0]
    is_rib=lo[2]>1.11 and hi[2]<1.525 and width>.060 and hi[1]-lo[1]>.056 and (lo[0]>0 or hi[0]<0)
    is_sternum=lo[2]>1.25 and hi[2]>1.52 and hi[2]<1.53 and hi[0]<.04 and hi[1]<-.06
    if is_rib or is_sternum:
        remove.extend(group)
        continue
    # Give the iliac wings an outward flare at the crest.
    if .94<lo[2]<1.02 and hi[2]>1.10 and width>.08 and (lo[0]>0 or hi[0]<0):
        for v in group:
            v.co.x *= 1+.28*max(0,(v.co.z-.99)/.13)
    # A narrower frontal profile keeps lumbar vertebrae from reading as stacked blocks.
    if 1.0<lo[2]<1.37 and width<.094 and lo[0]<0<hi[0]:
        for v in group:
            v.co.x*=.80
bmesh.ops.delete(bm,geom=remove,context="VERTS")
bm.to_mesh(body.data)
bm.free()
bpy.ops.object.select_all(action="DESELECT")
body.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.object.material_slot_remove_unused()
rig.select_set(True)
body.select_set(False)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="EDIT")
for name in ("MaulTip","MaulGrip","ShieldSocket"):
    rig.data.edit_bones.remove(rig.data.edit_bones[name])
grip = Vector((-.862,-.005,1.505))
for name, parent, down in (("BellGrip","HandL",0),("BellClapper","BellGrip",.165)):
    b = rig.data.edit_bones.new(name)
    b.head = grip + Vector((0,0,-down))
    b.tail = b.head + Vector((0,0,-.1))
    b.parent = rig.data.edit_bones[parent]
bpy.ops.object.mode_set(mode="OBJECT")

def material(name, rgb, roughness, metallic=0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (*rgb,1)
    m.use_nodes = True
    shader = m.node_tree.nodes.get("Principled BSDF")
    for key,val in (("Base Color",(*rgb,1)),("Metallic",metallic),("Roughness",roughness)):
        shader.inputs[key].default_value = val
    return m

ivory = material("AgedBone",(.48,.346,.209),.84)
linen = material("AshLinen",(.141,.122,.103),.96)
lining = material("LinenShadow",(.099,.083,.069),.96)
stole = material("MadderStole",(.088,.038,.035),.95)
gold = material("TarnishedBraid",(.38,.236,.090),.68,.30)
bronze = material("BellBronze",(.205,.115,.047),.56,.70)
patina = material("RecessPatina",(.084,.127,.084),.76,.32)
hide = material("WornHide",(.081,.040,.020),.84)
wood = material("BellHandle",(.14,.068,.032),.74)

# One original seamless linen tile, shared across the cloth family in Blender and URP.
# Warm age patches and broken warp threads stay subordinate to the large folds.
def linen_tile(size=256):
    pixels=[]
    for j in range(size):
        v=tau*j/size
        for i in range(size):
            u=tau*i/size
            torus=Vector(((2+.48*math.cos(v))*math.cos(u),(2+.48*math.cos(v))*math.sin(u),.48*math.sin(v)))
            age=noise.noise_vector(torus*1.7)[0]
            fiber=noise.noise_vector(torus*10)[1]
            warp=math.cos(40*u+.5*math.sin(v*3))**10
            weft=math.cos(51*v+.5*math.sin(u*4))**12
            shade=min(.99,max(.52,.83+.12*age+.075*fiber-.075*warp-.045*weft))
            pixels.extend((shade,shade,shade,1))
    image=bpy.data.images.new("FuneraryLinen",width=size,height=size,alpha=False)
    image.pixels.foreach_set(pixels)
    image.filepath_raw=str(unity/"FuneraryLinen.png")
    image.file_format="PNG"
    image.save()
    image.pack()
    return image

tau=2*math.pi
image=linen_tile()
for m in (linen,lining,stole):
    tree=m.node_tree
    tex=tree.nodes.new("ShaderNodeTexImage")
    tex.image=image
    mix=tree.nodes.new("ShaderNodeMixRGB")
    mix.blend_type="MULTIPLY"
    mix.inputs[0].default_value=1
    mix.inputs[1].default_value=m.diffuse_color
    tree.links.new(tex.outputs["Color"],mix.inputs[2])
    tree.links.new(mix.outputs["Color"],tree.nodes.get("Principled BSDF").inputs["Base Color"])

verts, faces, slots, weights, palette = [], [], [], [], []
def point(co, owner):
    verts.append(tuple(co))
    weights.append({owner:1.0} if isinstance(owner,str) else owner)
    return len(verts)-1

def face(indices, mat):
    if mat not in palette:
        palette.append(mat)
    faces.append(tuple(indices))
    slots.append(palette.index(mat))

def join(rows, mat, wrap=False):
    for a,b in zip(rows,rows[1:]):
        for i in range(len(a) if wrap else len(a)-1):
            j=(i+1)%len(a)
            face((a[i],a[j],b[j],b[i]),mat)

def thick_panel(coords, owner, mat, depth=.004):
    # Closed panel with a narrow shaded hem; preserve the authored fold planes.
    front = [[point(c,owner(c)) for c in row] for row in coords]
    rear = [[point((x,y+depth,z),owner((x,y,z))) for x,y,z in row] for row in coords]
    join(front,mat)
    join(rear,mat)
    for a,b in ((front[0],rear[0]),(front[-1],rear[-1]),
                ([r[0] for r in front],[r[0] for r in rear]),
                ([r[-1] for r in front],[r[-1] for r in rear])):
        join([a,b],mat)

tau=2*math.pi
def lathe(center, profile, mat, owner, sides=24, cap=True):
    x,y,z=center
    rows=[[point((x+rx*math.cos(tau*i/sides),y+ry*math.sin(tau*i/sides),z+h),owner)
           for i in range(sides)] for h,rx,ry in profile]
    join(rows,mat,True)
    if cap:
        face(rows[0],mat)
        face(rows[-1],mat)
    return rows

# Read the thorax as a single taper at raid distance. The high ribs are covered by the cape.
# The anterior bands grow, sweep downward across the side, then converge in a costal V.
for level,(z,width,band,reach) in enumerate([
        (1.575,.125,.009,.96),(1.555,.149,.012,1.),(1.530,.173,.015,1.),
        (1.498,.190,.016,1.),(1.463,.193,.015,1.),(1.425,.184,.014,.96),
        (1.389,.163,.013,.88),(1.357,.137,.011,.74),(1.324,.100,.008,.46)]):
    for sign in (-1,1):
        path=[(.025,.081,.010),(.55*width,.092,-.007),(.94*width,.051,-.049),
              (width,-.015,-.079),(.78*width,-.094,-.089),(.47*width,-.124,-.066),
              (.014+(1-reach)*width,-.126*reach,-.033+(1-reach)*.10)]
        if level==8:
            path=path[:5]
        rows=[]
        for k,(x,y,h) in enumerate(path):
            side=Vector((sign*x,y,0)).normalized()
            center=Vector((.90*x*sign,y,z+h))
            thick=band*(.52 if k in (0,len(path)-1) else 1)
            rows.append([point(center+side*d+Vector((0,0,v)),"Chest" if level<6 else "Spine")
                         for d,v in ((.005,thick*.9),(.007,thick*.15),(.002,-thick),(-.006,-thick*.67),(-.006,thick*.6))])
        join(rows,ivory,True)
        face(rows[0],ivory)
        face(rows[-1],ivory)
sternum=[((-.034,-.116,1.51),(0,-.134,1.514),(.031,-.117,1.505)),
         ((-.020,-.121,1.468),(0,-.138,1.466),(.020,-.124,1.47)),
         ((-.021,-.131,1.405),(0,-.143,1.401),(.019,-.13,1.405)),
         ((-.010,-.129,1.370),(0,-.133,1.35),(.009,-.128,1.369))]
thick_panel(sternum,lambda c:"Chest",ivory,.012)

# Hood. Each section is an arch from collar to crown and back down.
arch=[(-.074,1.552),(-.161,1.650),(-.137,1.758),(-.117,1.851),(-.073,1.908),
      (-.030,1.945),(.015,1.957),(.077,1.923),(.118,1.866),(.140,1.757),(.145,1.655),(.089,1.567)]
hood=[]
for depth,width,drop in ((0,1,0),(.037,1.035,.002),(.099,1.07,.008),(.169,1.02,.025),(.223,.85,.061),(.256,.38,.115)):
    row=[]
    for i,(x,z) in enumerate(arch):
        crown=max(0,min(1,(z-1.57)/.37))
        y=-.080-.088*crown+depth-.047*(1-crown)**3 + (.008 if i%3==0 else 0)
        row.append((x*width*(1-.19*crown*(1-depth/.26)),y,z-drop*crown-.022*crown*(1-depth/.26)))
    hood.append(row)
thick_panel(hood,lambda c:"Head",linen,.006)
face([point(c,"Head") for c in hood[-1]],lining)

# Shoulder cape worn over exposed ribs. Circumferential folds and an uneven stepped hem.
rows=[]
for level,(rx,ry,z) in enumerate(((.093,.087,1.604),(.158,.129,1.555),(.255,.155,1.530),(.296,.168,1.452),(.320,.182,1.348))):
    row=[]
    for i in range(72):
        t=tau*i/72
        xdir,ydir=math.cos(t),math.sin(t)
        fold=(.017*math.cos(8*t+.35*level)+.013*math.cos(5*t-.3))*level/4
        front=max(0,-ydir)
        h=z+front**3*.192*(level/4) - (max(0,ydir)*.073+(.030 if i in (7,21,48,53,66) else .014*math.sin(7*t)))*(level/4)**2
        h+=.059*xdir*xdir*min(level/2,1)
        h-=.093*max(0,ydir)**.8*(level/4)**1.6 + .055*(1-front)*(level/4)**2
        h+=.039*math.cos(t+.7)*math.sin(2*t-.28)*(level/4)
        x=(rx+fold)*xdir
        y=(ry+fold)*ydir
        row.append(point((x,y,h),"Chest"))
    rows.append(row)
join(rows,linen,True)
# Turned hem thickness
edge=[point((verts[v][0]*.975,verts[v][1]*.976,verts[v][2]+.004),"Chest") for v in rows[-1]]
join([rows[-1],edge],lining,True)
# Folded collar, diagonal across throat and meeting at the brooch.
for slope in (-.14,.18):
    coords=[]
    for z,rx,ry in ((1.551,.134,.112),(1.57,.133,.123),(1.603,.11,.103)):
        coords.append([(rx*math.cos(tau*i/24),ry*math.sin(tau*i/24),z+slope*rx*math.cos(tau*i/24)) for i in range(25)])
    thick_panel(coords,lambda c:"Chest",linen)

# The hood gathers diagonally into the fastening; coarse folds radiate away from the pin.
lapel=[[(.125,-.104,1.603),(.117,-.134,1.594),(.108,-.145,1.568)],
       [(.067,-.143,1.591),(.061,-.171,1.577),(.061,-.165,1.557)],
       [(.017,-.161,1.577),(.022,-.184,1.567),(.021,-.179,1.546)],
       [(-.051,-.171,1.561),(-.052,-.184,1.553),(-.050,-.178,1.544)]]
thick_panel(lapel,lambda c:"Chest",linen,.004)
# Back tails hang below the rib cage and leave an open split over the hips.
for sign in (-1,1):
    tail=[]
    for k,(z,outer,inner,y) in enumerate(((1.52,.236,.008,.101),(1.38,.250,.010,.145),
                                            (1.21,.206,.022,.138),(1.035,.156,.031,.159))):
        tail.append([(sign*(inner+(outer-inner)*u),y+.025*math.sin(3*math.pi*u)-.020*u,
                      z+(.073*abs(u-.67)-.037*math.sin(4*math.pi*u) if k==3 else 0))
                      for u in (0,.21,.41,.67,.80,1)])
    thick_panel(tail,lambda c:"Chest" if c[2]>1.32 else "Spine",lining,.005)

# Long liturgical stole following the wearer's left side. Blend the pendulous end to the ipsilateral thigh.
stations=[(1.581,.154,-.073,.063),(1.521,.160,-.138,.064),(1.385,.158,-.139,.064),
          (1.192,.173,-.112,.062),(.986,.174,-.107,.061),(.80,.184,-.121,.060),
          (.60,.175,-.117,.061),(.405,.204,-.112,.070)]
def stole_owner(c):
    z=c[2]
    if z>=1.38: return "Chest"
    if z>1.19:
        f=(z-1.19)/.19
        return {"Chest":f,"Spine":1-f}
    if z>1.0:
        f=(z-1)/.19
        return {"Spine":f,"Hips":1-f}
    f=min(.72,max(0,(1-z)*1.4))
    return {"ThighR":f,"Hips":1-f}

def ribbon_coords(a,b,forward=0):
    return [[(x+w*k,y-.013*(1-k*k)-.009*k*math.sin(i*.82)-forward,z+(.071*abs(k) if i==len(stations)-1 else 0))
             for k in (a,(a+b)/2,b)] for i,(z,x,y,w) in enumerate(stations)]
thick_panel(ribbon_coords(-1,1),stole_owner,stole)
for a,b in ((-.93,-.85),(.85,.93)):
    thick_panel(ribbon_coords(a,b,.003),stole_owner,gold,.001)

def star(x,y,z,r,mat,owner):
    coords=[(x+math.cos(i*math.pi/4)*r*(1 if i%2==0 else .27),y,z+math.sin(i*math.pi/4)*r*(1 if i%2==0 else .27)) for i in range(8)]
    center=point((x,y-.002,z),owner)
    ix=[point(c,owner) for c in coords]
    for i in range(8):
        face((ix[i],ix[(i+1)%8],center),mat)
for x,y,z in ((.158,-.155,1.408),(.174,-.134,.851),(.187,-.133,.663),(.197,-.136,.512)):
    star(x,y,z,.028,gold,stole_owner((x,y,z)))

# Belt, hanging end and circular pierced brooch.
lathe((0,0,1.019),[(-.021,.156,.111),(-.017,.160,.114),(.018,.16,.115),(.022,.156,.109)],hide,"Hips",20)
thick_panel([[(-.045,-.117,1.024),(-.012,-.119,1.026)],[(-.040,-.122,.90),(-.008,-.125,.91)],[(-.048,-.138,.82),(-.023,-.137,.808)]],lambda c:"Hips",hide)
def wire(points,rad,mat,owner,closed=False):
    rows=[]
    for i,c in enumerate(points):
        a=Vector(points[(i-1)%len(points)] if closed or i else c)
        b=Vector(points[(i+1)%len(points)] if closed or i<len(points)-1 else c)
        axis=(b-a).normalized()
        u=axis.cross(Vector((0,1,0)))
        if u.length<.05: u=axis.cross(Vector((1,0,0)))
        u.normalize()
        v=axis.cross(u)
        rows.append([point(Vector(c)+rad*(u*math.cos(tau*k/5)+v*math.sin(tau*k/5)),owner) for k in range(5)])
    join(rows+([rows[0]] if closed else []),mat,True)
    if not closed:
        face(rows[0],mat); face(rows[-1],mat)
wire([(-.052+.030*math.cos(tau*i/16),-.183+.009*math.sin(tau*i/16),1.55+.030*math.sin(tau*i/16)) for i in range(16)],.0045,bronze,"Chest",True)
star(-.052,-.189,1.55,.026,gold,"Chest")
wire([(-.052,-.188,1.55),(-.052,-.150,1.55)],.006,bronze,"Chest")
wire([(-.041,-.122,1.037),(.008,-.122,1.037),(.008,-.122,1.000),(-.041,-.122,1.000)],.0035,bronze,"Hips",True)

# Bell shell follows the foundry profile through the rolled lip and back up the hollow inside.
def circular(profile,mat,owner="BellGrip",sides=24):
    return lathe(grip,[(h,r,r) for h,r in profile],mat,owner,sides)
circular([(.038,.018),(.029,.023),(.017,.017),(-.048,.014),(-.085,.024),(-.104,.020),(-.122,.029)],wood,sides=12)
circular([(-.106,.028),(-.115,.034),(-.126,.032),(-.131,.026)],bronze)
circular([(-.123,.020),(-.131,.044),(-.147,.066),(-.179,.074),(-.242,.084),
          (-.299,.099),(-.346,.118),(-.359,.128),(-.375,.131),(-.381,.125),
          (-.377,.117),(-.354,.111),(-.293,.091),(-.234,.076),(-.175,.065),(-.151,.053),(-.147,.021)],bronze)
for z,r in ((-.157,.071),(-.174,.076),(-.329,.113),(-.350,.124)):
    circular([(z+.003,r-.001),(z,r+.002),(z-.004,r)],gold)
# Gothic pointed arches on the skirt. Oxide recessed under a narrow raised bronze bead.
for i in range(10):
    t=tau*i/10
    pts=[]
    for da,z,r in ((-.27,-.321,.110),(-.23,-.261,.091),(-.15,-.235,.087),(0,-.221,.084),(.15,-.235,.087),(.23,-.261,.091),(.27,-.321,.110)):
        pts.append(tuple(grip+Vector((r*math.cos(t+da),r*math.sin(t+da),z))))
    wire(pts,.0038,patina,"BellGrip")
    wire([(x,y,z+.003) for x,y,z in pts],.0021,gold,"BellGrip")
circular([(-.165,.008),(-.365,.009),(-.379,.018),(-.396,.023),(-.410,.013)],bronze,"BellClapper",10)

mesh=bpy.data.meshes.new("VestmentsAndBell")
mesh.from_pydata(verts,[],faces)
mesh.update()
costume=bpy.data.objects.new("BellKeeperVestments",mesh)
bpy.context.collection.objects.link(costume)
costume.parent=rig
for mat in palette: mesh.materials.append(mat)
for poly,idx in zip(mesh.polygons,slots): poly.material_index=idx
groups={n:costume.vertex_groups.new(name=n) for n in sorted(set().union(*weights))}
for i,ws in enumerate(weights):
    for n,f in ws.items():
        if f>0: groups[n].add([i],f,"REPLACE")
mod=costume.modifiers.new("Vestment skin","ARMATURE")
mod.object=rig
bpy.ops.object.select_all(action="DESELECT")
costume.select_set(True)
bpy.context.view_layer.objects.active=costume
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.mesh.normals_make_consistent(inside=False)
bpy.ops.mesh.quads_convert_to_tris()
bpy.ops.uv.smart_project(angle_limit=.43,island_margin=.005)
bpy.ops.object.mode_set(mode="OBJECT")
sys.path.insert(0,str(folder))
from anatomy import sculpt
sculpt(body,rig,ivory)

def joint_height(z):
    landmarks=[(0,0),(.105,.105),(.52,.676),(.965,1.072),(1.135,1.219),
               (1.32,1.373),(1.52,1.533),(1.69,1.69),(2.,2.)]
    for (a,b),(c,d) in zip(landmarks,landmarks[1:]):
        if z<=c: return b+(z-a)*(d-b)/(c-a)
    return z

def reshape(co,owner,is_stole=False):
    x,y,z=co
    if owner.startswith(("Bell","UpperArm","LowerArm","Hand")) or abs(x)>.47:
        sign=1 if x>0 else -1
        x+=sign*min(.083,max(0,abs(x)-.235)*.145)
        if owner.startswith("Bell"):
            below=1.505-z
            extra=max(0,min(below,.12))*.48+max(0,below-.12)*.17
            return Vector((x,y,z-extra+.012))
        return Vector((x,y,z+.012))
    return Vector((x,y,z if is_stole and z<1.12 else joint_height(z)))

sole_offset=min(v.co.z for v in body.data.vertices)
for obj in (body,costume):
    drape=set()
    if obj==costume:
        for poly in obj.data.polygons:
            if obj.data.materials[poly.material_index] in (stole,gold) and all(obj.data.vertices[v].co.x>0 for v in poly.vertices):
                drape.update(poly.vertices)
    for v in obj.data.vertices:
        owner=obj.vertex_groups[max(v.groups,key=lambda g:g.weight).group].name
        if obj==body and owner=="Head":
            # Compact facial block under the hood with room for the visible cervical column.
            v.co.x*=.90
            v.co.z=1.915+(v.co.z-1.915)*.76
        if obj==body and owner=="Neck":
            v.co.z+=.051*max(0,min(1,(v.co.z-1.578)/.10))
        if obj==body and owner in ("HandL","HandR"):
            anchor=rig.data.bones[owner].head_local
            hand=v.co-anchor
            if owner=="HandL":
                v.co.z-=abs(hand.x)*.49
                v.co.y=anchor.y+hand.y*1.16
            else:
                v.co=anchor+Vector((hand.x*1.30,hand.y*1.21,hand.z*1.13))
        if owner.startswith(("Toe","Foot")):
            footx=.14 if owner.endswith("R") else -.14
            v.co.x=footx+(v.co.x-footx)*1.22
            v.co.y=-.028+(v.co.y+.028)*1.22
            # The shared anatomy originally stood on leather soles; place bare toe pads on ground.
            v.co.z-=sole_offset*max(0,min(1,(.105-v.co.z)/(.105-sole_offset)))
        v.co=reshape(v.co,owner,v.index in drape)
bpy.context.view_layer.objects.active=rig
bpy.ops.object.mode_set(mode="EDIT")
positions={b.name:(reshape(b.head,b.name),reshape(b.tail,b.name)) for b in rig.data.edit_bones}
for b in rig.data.edit_bones:
    b.head,b.tail=positions[b.name]
bpy.ops.object.mode_set(mode="OBJECT")
from motion import make_actions
actions=make_actions(rig)
for action in actions: action.use_fake_user=True
rig.animation_data_create().action=next(a for a in actions if a.name=="Idle")
scene=bpy.context.scene
scene.frame_start=1
scene.frame_end=round(rig.animation_data.action.frame_range[1])
scene.frame_set(1)
bpy.ops.object.select_all(action="DESELECT")
for obj in (rig,body,costume): obj.select_set(True)
bpy.context.view_layer.objects.active=rig
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(source/"BellKeeper.blend"))
bpy.ops.export_scene.fbx(filepath=str(unity/"BellKeeper.fbx"),use_selection=True,object_types={"ARMATURE","MESH"},apply_unit_scale=True,apply_scale_options="FBX_SCALE_UNITS",axis_forward="-Z",axis_up="Y",add_leaf_bones=False,bake_anim_use_all_actions=True,bake_anim_use_nla_strips=False,bake_anim_simplify_factor=0,mesh_smooth_type="OFF")
manifest=[]
for mat in dict.fromkeys(list(body.data.materials)+list(mesh.materials)):
    sh=mat.node_tree.nodes.get("Principled BSDF").inputs
    manifest.append(dict(name=mat.name,color=list(sh["Base Color"].default_value)[:3],roughness=sh["Roughness"].default_value,metallic=sh["Metallic"].default_value))
(source/"materials.json").write_text(json.dumps(manifest,indent=2),encoding="utf-8")
