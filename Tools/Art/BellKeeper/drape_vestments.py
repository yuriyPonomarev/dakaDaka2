"""Tailor cloth panels in the approved pose; retain the figure, belt, brooch and handbell."""
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

ROOT=Path.cwd()
tailored = "--third-fitting" in sys.argv
if tailored:
    sys.path.insert(0,str(Path(__file__).resolve().parent))
    from tailored_details import build_girdle, embroidery
SOURCE=ROOT/"SourceArt/Original/BellKeeper"
bpy.ops.wm.open_mainfile(filepath=str(SOURCE/"BellKeeper-dressed-v4.blend"),load_ui=False,use_scripts=False)
scene=bpy.context.scene
rig=next(o for o in scene.objects if o.type=="ARMATURE")
body=scene.objects["AnatomicalSkeleton"]
hardware=next(o for o in scene.objects if "vestments and bell" in o.name)
for o in list(scene.objects):
    if o.name.startswith(("Split waist cloth","Stole underfold","Stole embroidery")):
        bpy.data.objects.remove(o,do_unlink=True)
bm=bmesh.new()
bm.from_mesh(hardware.data)
weights=bm.verts.layers.deform.active
trim=[]
for face in bm.faces:
    material=hardware.data.materials[face.material_index].name
    if material in {"AshLinen","LinenShadow","MadderStole"}:
        trim.append(face)
    elif tailored and material in {"WornHide", "BellBronze"} and all(
        "Hips" in {hardware.vertex_groups[i].name for i in v[weights].keys()} for v in face.verts
    ):
        trim.append(face)
    elif material=="TarnishedBraid":
        # The old stole's embroidery and binding are replaced by woven artwork.
        owner={hardware.vertex_groups[i].name for v in face.verts for i in v[weights].keys()}
        if "BellGrip" not in owner and sum(v.co.x for v in face.verts)>0:
            trim.append(face)
bmesh.ops.delete(bm,geom=trim,context="FACES")
bm.to_mesh(hardware.data)
bm.free()
hardware.name="Bell Keeper | brooch and bell" if tailored else "Bell Keeper | belt, brooch and bell"

sin,cos,pi,tau=math.sin,math.cos,math.pi,math.tau
def clamp(x): return max(0.,min(1.,x))
def sample(t, rows):
    u=clamp(t)*(len(rows)-1)
    i=min(int(u),len(rows)-2)
    return np.array(rows[i])*(1-u+i)+np.array(rows[i+1])*(u-i)

# Colour and wear use the fabric coordinates so they follow the weave at every bend.
def linen(name, dark, light, patterned=False):
    m=bpy.data.materials.new(name)
    m.diffuse_color=(*light,1)
    m.use_nodes=True
    tree=m.node_tree
    n=tree.nodes
    sh=n.get("Principled BSDF")
    sh.inputs["Roughness"].default_value=.93
    sh.inputs["Sheen Weight"].default_value=.095
    uv=n.new("ShaderNodeTexCoord").outputs["UV"]
    def noise(scale, detail):
        q=n.new("ShaderNodeTexNoise")
        tree.links.new(uv,q.inputs["Vector"])
        q.inputs["Scale"].default_value=scale
        q.inputs["Detail"].default_value=detail
        return q.outputs["Fac"]
    dye=noise(12,4)
    color=n.new("ShaderNodeValToRGB")
    for stop,pos,c in zip(color.color_ramp.elements,(.25,.77),(dark,light)):
        stop.position=pos
        stop.color=(*c,1)
    tree.links.new(dye,color.inputs[0])
    base=color.outputs[0]
    if patterned:
        width,height=(384,2048) if tailored else (192,1024)
        y,x=np.mgrid[0:height,0:width]
        u=(x+.5)/width; v=(y+.5)/height
        # Broken braid and small fleuron motifs follow the two warp borders.
        rng=np.random.default_rng(72)
        mask=np.zeros_like(u)
        for edge in (.048,.077,.923,.952):
            mask=np.maximum(mask,np.clip(1-abs(u-edge)/.010,0,1))
        for offset in (.23,.51,.69,.824):
            dx=abs((u-.5)/.22);dy=abs((v-offset)/.021)
            mask=np.maximum(mask,((dx+dy*.38<1)&(dy+dx*.38<1)&((dx<.28)|(dy<.28)|(dx+dy<.90))).astype(float))
        if tailored:
            mask=embroidery(u,v)
        mask*=np.clip(.89+.09*np.sin(v*93+u*4)+rng.normal(0,.12,u.shape),0,1) if tailored else np.clip(.77+.21*np.sin(v*93+u*4)+rng.normal(0,.23,u.shape),0,1)
        img=bpy.data.images.new("Faded woven braid",width=width,height=height,alpha=False)
        rgba=np.ones((height,width,4),dtype=np.float32)
        rgba[:,:,:3]=mask[:,:,None]
        img.pixels.foreach_set(rgba.ravel())
        img.pack()
        tex=n.new("ShaderNodeTexImage");tex.image=img
        tree.links.new(uv,tex.inputs["Vector"])
        mix=n.new("ShaderNodeMixRGB")
        tree.links.new(tex.outputs["Color"],mix.inputs[0])
        tree.links.new(base,mix.inputs[1])
        mix.inputs[2].default_value=(.31,.173,.076,1)
        if tailored:
            mix.inputs[2].default_value=(.49,.279,.107,1)
        base=mix.outputs[0]
    edge=n.new("ShaderNodeVertexColor");edge.layer_name="Abrasion"
    mix=n.new("ShaderNodeMixRGB")
    tree.links.new(edge.outputs["Color"],mix.inputs[0])
    tree.links.new(base,mix.inputs[1]);mix.inputs[2].default_value=(.29,.216,.145,1)
    tree.links.new(mix.outputs[0],sh.inputs["Base Color"])
    # Distinct warp and weft survive the portrait render. Fine threads catch light
    # on the turned fabric while dye variation stays lower in contrast.
    wave_outputs=[]
    for axis,frequency in (("X",270 if patterned else 365),("Y",600 if patterned else 143)):
        wave=n.new("ShaderNodeTexWave");wave.wave_type="BANDS";wave.bands_direction=axis
        wave.inputs["Scale"].default_value=frequency/6
        wave.inputs["Distortion"].default_value=.65
        tree.links.new(uv,wave.inputs["Vector"])
        wave_outputs.append(wave.outputs["Fac"])
    weave=n.new("ShaderNodeMixRGB");weave.blend_type="MULTIPLY"
    weave.inputs[0].default_value=.85
    tree.links.new(wave_outputs[0],weave.inputs[1]);tree.links.new(wave_outputs[1],weave.inputs[2])
    floss=n.new("ShaderNodeMixRGB");floss.blend_type="MULTIPLY";floss.inputs[0].default_value=.16
    tree.links.new(mix.outputs[0],floss.inputs[1]);tree.links.new(weave.outputs[0],floss.inputs[2])
    tree.links.new(floss.outputs[0],sh.inputs["Base Color"])
    bump=n.new("ShaderNodeBump")
    bump.inputs["Distance"].default_value=.0009;bump.inputs["Strength"].default_value=.22
    tree.links.new(weave.outputs[0],bump.inputs["Height"]);tree.links.new(bump.outputs[0],sh.inputs["Normal"])
    return m
ash=linen("Weathered ash linen",(.085,.069,.058),(.179,.144,.118))
shadow=linen("Undyed waist linen",(.040,.030,.025),(.095,.074,.059))
stole=linen("Madder linen with faded braid",(.070,.032,.029),(.146,.075,.055),True)
posed_body=body.evaluated_get(bpy.context.evaluated_depsgraph_get())
world=[posed_body.matrix_world@v.co for v in posed_body.data.vertices]
tri=BVHTree.FromPolygons(world,[f.vertices[:] for f in posed_body.data.polygons])
# Keep the cloth outside bones wherever a local panel crosses the collision surface.
def clearance(p, gap):
    for _ in range(3):
        near,n,_,dist=tri.find_nearest(p)
        if dist>.017 or (p-near).dot(n)>=gap:break
        p=near+n*gap
    return p
def deform(name):
    b=rig.pose.bones[name]
    return rig.matrix_world@b.matrix@b.bone.matrix_local.inverted()
def panel(name, nu, nv, form, material, bind, pins, *, holes=(), closed=False, clearance_mm=3):
    coords=[];skin=[];pin=[];fade=[];faces=[];uvs=[]
    cols=nu if closed else nu+1
    for j in range(nv+1):
        t=j/nv
        for i in range(cols):
            u=i/nu
            p=clearance(Vector(form(u,t)),clearance_mm*.001)
            group=bind(u,t)
            matrix=sum_matrix(group)
            coords.append(matrix.inverted()@p)
            skin.append(group);pin.append(pins(u,t))
            # A scraped band on the outermost hem and intermittent worn edge.
            edge=clamp((t-.88)/.12)*(.18+.27*(.5+.5*sin(63*u+1.6*sin(17*u))))
            if not closed:edge+=.19*clamp(1-min(u,1-u)*38)
            if name.startswith("Shoulder"):
                # Scuff the forward shoulder crests, where a strap rubs the linen.
                for center in (.815,.133):
                    edge+=.26*math.exp(-((u-center)/.073)**2-((t-.43)/.14)**2)*(.6+.4*sin(84*u+14*t))
            fade.append(min(.67,edge))
    for j in range(nv):
        for i in range(nu):
            u,t=(i+.5)/nu,(j+.5)/nv
            if any(abs(u-(cx+skew*(t-cy)))/a+abs(t-cy)/b<1 for cx,cy,a,b,skew in holes):
                continue
            i2=(i+1)%cols
            face=(j*cols+i,j*cols+i2,(j+1)*cols+i2,(j+1)*cols+i)
            faces.append(face);uvs.append(((i/nu,j/nv),((i+1)/nu,j/nv),((i+1)/nu,(j+1)/nv),(i/nu,(j+1)/nv)))
    # A few unravelling yarns remain attached to intact boundary edges. They
    # share the panel's skin and participate in the same cloth solve.
    fray={"Shoulder":(.196,.282,.701,.726,.768,.792,.838,.855,.905),
          "Stole":(.10,.19,.27,.65,.73,.87,.94),"Belt":(.20,.41,.67)}
    for pos in fray.get(name.split()[0],()):
        i=min(nu-1,round(pos*nu))
        root=nv*cols+i
        neighbour=nv*cols+(i+1)%cols
        if not any(root in f and neighbour in f for f in faces[-nu:]):continue
        u=i/nu; ws=bind(u,1)
        a,b=Vector(form(u,1)),Vector(form((i+1)/nu,1))
        mid=(a+b)*.5
        inv=sum_matrix(ws).inverted()
        length=.009+.010*(.5+.5*sin(38*i))
        direction=Vector((.003*sin(12*i),.002*cos(5*i),-length))
        indices=[]
        for c in (mid+direction*.23+(a-b)*.13,mid+direction*.25-(a-b)*.13,mid+direction):
            indices.append(len(coords));coords.append(inv@c);skin.append(ws)
            pin.append(pins(u,1));fade.append(.67)
        left,right,end=indices
        faces.extend(((root,neighbour,right,left),(left,right,end)))
        uvs.extend((((u,1),((i+1)/nu,1),((i+.6)/nu,1.003),((i+.4)/nu,1.003)),
                    (((i+.4)/nu,1.003),((i+.6)/nu,1.003),((i+.5)/nu,1.015))))
    data=bpy.data.meshes.new(name);data.from_pydata(coords,[],faces);data.update()
    data.materials.append(material)
    uv=data.uv_layers.new(name="Warp and weft")
    wear=data.color_attributes.new(name="Abrasion",type="FLOAT_COLOR",domain="POINT")
    for i,a in enumerate(fade):wear.data[i].color=(a,a,a,1)
    for f,quad in zip(data.polygons,uvs):
        f.use_smooth=True
        for idx,p in zip(f.loop_indices,quad):uv.data[idx].uv=p
    # Bleached fibres immediately adjacent to cuts; no uniform outline on intact cloth.
    if holes:
        for v in data.vertices:
            u=(v.index%cols)/nu;t=(v.index//cols)/nv
            for cx,cy,a,b,skew in holes:
                d=abs(u-(cx+skew*(t-cy)))/a+abs(t-cy)/b
                if .65<d<1.38:
                    n=.40+.13*sin(7*v.index)
                    wear.data[v.index].color=(n,n,n,1)
    obj=bpy.data.objects.new(name,data);scene.collection.objects.link(obj)
    obj.parent=rig
    groups={n:obj.vertex_groups.new(name=n) for n in sorted(set(k for row in skin for k in row))}
    fixed=obj.vertex_groups.new(name="Fabric supports")
    for i,(row,weight) in enumerate(zip(skin,pin)):
        for key,value in row.items():
            if value>0: groups[key].add([i],value,"REPLACE")
        fixed.add([i],clamp(weight),"REPLACE")
    # Strip disconnected grid vertices in distressed hems before cloth simulation.
    bm=bmesh.new();bm.from_mesh(data)
    bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context="VERTS")
    bm.to_mesh(data);bm.free()
    arm=obj.modifiers.new("Follow skeleton","ARMATURE");arm.object=rig
    cloth=obj.modifiers.new("Pinned linen","CLOTH")
    sett=cloth.settings;sett.vertex_group_mass=fixed.name;sett.mass=.18
    sett.quality=6;sett.tension_stiffness=24;sett.compression_stiffness=22
    sett.shear_stiffness=12;sett.bending_stiffness=.75;sett.air_damping=3
    cloth.collision_settings.distance_min=.0035
    # Re-evaluate the rig-driven rest shape as the character moves.
    sett.use_dynamic_mesh=True
    solid=obj.modifiers.new("Woven edge","SOLIDIFY");solid.thickness=.0017;solid.offset=0
    return obj
def sum_matrix(weights):
    return Matrix([[sum(w*transforms[n][a][b] for n,w in weights.items()) for b in range(4)] for a in range(4)])
transforms={n:deform(n) for n in ("Head","Chest","Neck","Spine","Hips","UpperLeg_L","UpperLeg_R")}
def torn(u,cuts):
    return sum(depth*max(0,1-abs(u-pos)/width) for pos,width,depth in cuts)

# Front arch is cut on the bias. Its rim runs from the clasp past the cheek,
# peaks just above the brow, and folds back over the rear vault.
arch=[(-.055,-.092,1.579),(-.084,-.055,1.616),(-.097,-.016,1.658),
      (-.088,-.025,1.700),(-.077,-.034,1.747),(-.058,-.038,1.791),
      (-.037,-.043,1.832),(-.006,-.052,1.857),(.027,-.059,1.876),
      (.056,-.050,1.882),(.080,-.040,1.858),(.102,-.030,1.828),
      (.115,-.028,1.790),(.123,-.026,1.741),(.126,-.018,1.692),
      (.124,-.024,1.654),(.106,-.057,1.617),(.072,-.097,1.579)]
def hood(u,t):
    x,y,z=sample(u,arch)
    high=clamp((z-1.59)/.28)
    # Each cross-section is a dressed arch; the back seam closes vertically.
    # The peak continues over the crown, with ease at the nape.
    width,depth,drop=sample(t,[(1,0,0),(1.04,.035,-.008),(1.07,.068,-.015),
                              (1.075,.111,-.013),(1.01,.151,.002),(.89,.181,.025),
                              (.64,.204,.064),(.30,.218,.103),(.009,.222,.124)])
    half=x-.018
    flank=clamp(abs(half)/.095)
    diagonal=sin(17*u+8*t+.8*sin(6*t))
    ridge=(.0085*diagonal+.0035*cos(34*u-6*t))*flank*(.30+.7*sin(pi*t))
    # Turn back a narrow edge at the opening, removing the straight cut-strip look.
    roll=.0055*math.exp(-((t-.048)/.032)**2)
    x=.018+half*width+math.copysign((ridge+roll)*width,half)
    y+=depth
    z-=drop*(.39+.61*high)
    z+=.0065*sin(15*u+5*t)*flank*sin(pi*t)
    if tailored:
        ease=.34+.66*clamp((z-1.59)/.105)
        x+=(x-.022)*.123*ease
        y+=(y-.050)*.093*ease
        z+=.005*high
    return x,y,z
def hood_weights(u,t):
    low=clamp((1.68-hood(u,t)[2])/.12)*.70
    return {"Head":1-low,"Chest":low}
panel("Hood | bias cut and crown seam",54,36,hood,ash,hood_weights,
      lambda u,t:.96-.18*sin(pi*u)**2*sin(pi*t),clearance_mm=4)

# Cape shoulder line and clasp carry the cloth; the flanks and back hang under gravity.
cape_rows=[(.071,.090,1.619),(.114,.111,1.599),(.164,.139,1.580),(.201,.154,1.565),
           (.218,.159,1.543),(.231,.164,1.495),(.246,.168,1.434),(.265,.166,1.363)]
cape_cuts=((.708,.021,.058),(.786,.012,.032),(.862,.016,.060),(.204,.013,.048),(.333,.014,.066),(.52,.015,.038),(.942,.008,.019))
def cape(u,t):
    a=tau*u
    rx,ry,z=sample(t,cape_rows)
    front=max(0,cos(a)); back=max(0,-cos(a))
    skirt=clamp((t-.39)/.61)
    pinch=math.exp(-((sin(a)+.30)/.39)**2)*front
    fold=(.015*sin(9*a+2.5*t+.8*sin(3*a))+.009*sin(14*a-1.7*t))*(.18+.82*t)
    # Folds fan outward from the throat fastening then straighten toward the hem.
    z+=.173*front**2.2*skirt-.17*back**1.3*skirt
    z+=.022*sin(6*a+1.4*t)*t + .012*math.sin(3*t*pi+4*a)*pinch*sin(pi*t)
    z+=skirt**4*(.012*sin(19*a)+.005*sin(49*a)+torn(u,cape_cuts))
    x=.012+(rx+fold)*sin(a)
    y=.006-(ry+fold)*cos(a)-.035*front**3*t
    if tailored and back>0:
        fall=skirt**1.25
        # Long rear gores hang from the shoulder blades. Broad tongues and
        # displaced V-shaped cuts determine the silhouette in the rear view.
        z-=fall*.615*back**1.12
        notches=((.313,.012,.072),(.369,.016,.145),(.417,.012,.084),
                 (.456,.019,.172),(.514,.010,.119),(.554,.021,.198),
                 (.601,.011,.097),(.645,.017,.151),(.692,.009,.061))
        z+=fall**3*(torn(u,notches)+.050*sin(6*a+.8)+.030*sin(11*a+1.1))
        # Asymmetric missing bites beside long intact spans; widen at the edge.
        bites=((.352,.011,.040),(.382,.010,.063),(.487,.016,.053),
               (.535,.008,.052),(.628,.018,.063),(.666,.008,.035))
        z+=fall**6*(torn(u,bites)+.014*sin(39*a+.8)+.006*sin(71*a))
        # Wind and wear turn the loose corners. The lower edge can break to
        # either side of its warp line instead of lying on a single cone.
        x+=fall**3*back*(.014*sin(17*a+1.2)+.009*sin(31*a))
        y+=fall**3*back*.020*sin(15*a-.4)
        x+=fall*back*(-.028-.036*sin(a))
        y-=.034*back*math.exp(-((t-.73)/.17)**2)
        y+=fall*back*(.047+.028*sin(11*a+1.1*t)+.012*cos(19*a))
    if front>.7:
        # The brooch pins the mantle flat at its centre.
        q=math.exp(-((x+.042)/.043)**2-((z-1.567)/.040)**2)
        y+=.034*q
    p=Vector((x,y,z))
    # Let the cloth span the shoulder girdle, settling toward the nearby bony
    # supports while retaining ease at the neck and the free, torn hem.
    side=clamp((abs(x)-.055)/.060)
    band=clamp((z-1.42)/.066)*clamp((1.624-z)/.027)
    if side*band>0:
        hit,_,_,distance=tri.find_nearest(p)
        if distance>.010:
            amount=min(.018,(distance-.01)*.355) if tailored else min(.029,(distance-.01)*.60)
            p+=(hit-p).normalized()*side*band*amount
    return p
cape_holes=((.743,.80,.009,.12,.041),(.861,.90,.011,.112,-.039),(.802,.92,.008,.12,.025),(.265,.83,.012,.074,-.035))
def cape_bind(u,t):
    weight=.83*max(0,-cos(tau*u))*clamp((t-.48)/.43) if tailored else 0
    return {"Chest":1-weight,"Hips":weight} if weight else {"Chest":1}
if tailored:
    cape_holes+=((.423,.913,.011,.070,.041),(.583,.893,.010,.057,-.044),
                 (.478,.991,.019,.087,.094),(.537,.997,.017,.069,-.081),
                 (.615,.983,.012,.047,.036),(.371,.960,.010,.062,-.055),
                 (.492,.882,.009,.040,-.046))
panel("Shoulder cape | torn linen",160 if tailored else 112,34 if tailored else 26,cape,ash,cape_bind,
      lambda u,t:1-.38*clamp((t-.34)/.66)**1.5,closed=True,holes=cape_holes,clearance_mm=6)

# A bias-folded collar crosses the throat and converges on the existing bronze clasp.
for sign in (-1,1):
    def collar(u,t):
        a=(.32+2.38*u)*sign
        r=.077+.042*t
        x=.008+r*sin(a)-.042*(1-u)**4
        y=-.010-(r+.010)*cos(a)-.060*(1-u)**4
        z=1.603+.016*u-.028*t-.042*(1-u)**3+.006*sin(2*pi*t+.7*u)
        return x,y,z
    panel("Gathered lapel "+str(sign),24,8,collar,ash,lambda u,t:{"Chest":1},lambda u,t:.98)

# Trace the stole along shoulder, chest, belt and thigh with a freely twisting lower third.
stoles=[(.153,.035,1.567,.045,.20),(.151,-.062,1.588,.051,.15),(.143,-.139,1.480,.053,.12),
        (.138,-.154,1.344,.055,.22),(.121,-.145,1.210,.055,.33),(.124,-.132,1.115,.059,.20),
        (.138,-.099,.982,.057,.10),(.151,-.057,.854,.058,.13),(.145,-.043,.706,.060,.27),
        (.134,-.044,.572,.061,.39),(.146,-.050,.467,.064,.42),(.153,-.064,.401,.067,.55)]
def stole_form(u,t):
    x,y,z,w,twist=sample(t,stoles);k=2*u-1
    ridge=.011*sin(2.3*pi*u+.8*sin(6*t))+.004*sin(4.5*pi*u-3*t)
    z+=clamp((t-.88)/.12)**2*(.047*abs(k+.20)+.011*sin(14*u)+torn(u,((.70,.13,.096),(.24,.075,.039))))
    return (x+k*w*cos(twist),y+k*w*sin(twist)+ridge,z)
def stole_bind(u,t):
    if t<.36:
        w=clamp((t-.21)/.15);return {"Chest":1-w,"Spine":w}
    if t<.55:
        w=(t-.36)/.19;return {"Spine":1-w,"Hips":w}
    w=.68*clamp((t-.55)/.40);return {"Hips":1-w,"UpperLeg_L":w}
stole_cuts=((.82,.882,.047,.044,.18),(.20,.702,.034,.033,-.22),(.79,.969,.069,.064,.21))
if tailored:
    stole_cuts+=((.536,1.013,.072,.145,.22),)
panel("Stole | folded and frayed",40 if tailored else 30,80 if tailored else 72,stole_form,stole,stole_bind,
      lambda u,t:1-.46*clamp((t-.40)/.60)**1.5,holes=stole_cuts)
lining=build_girdle(rig,body,world,deform) if tailored else None
for sign in (-1,1):
    def waist(u,t):
        x=sign*(.007+(.131-.048*t)*u)+.011*sin(2.1*t)
        y=-.117+.092*u*u-.014*sin(10*u+.9*t+sign)-.012*t
        z=1.142-.309*t+t**4*(.078*u+.023*sin(10*u+sign)+torn(u,((.42,.06,.041),(.73,.04,.023))))
        if tailored:
            root_y,root_z=lining(x)
            blend=clamp(t/.37)
            y=root_y*(1-blend)+y*blend
            z+=(root_z-1.142)*(1-t)
        return x,y,z
    panel("Belt linen "+str(sign),22,18,waist,shadow,lambda u,t:{"Hips":1},
          lambda u,t:.98-.33*t*t,holes=((.77,.87,.053,.11,.1),))
body.modifiers.new("Linen contact","COLLISION")
body.collision.thickness_outer=.003
scene.frame_start=1
scene.frame_set(1)
bpy.context.view_layer.update()
bpy.data.texts["Source and modifications"].write("Tailored hood, cape, lapels, stole and belt panels; weight-painted cloth supports, cut hems and worn woven dye.\n")
bpy.context.preferences.filepaths.save_version=0
version="tailored" if tailored else "draped"
if tailored:
    scene.cycles.samples=36
    bpy.data.texts["Source and modifications"].write("Third fitting: contoured pelvic girdle, woven stole, long torn rear gores and intermediate hood and shoulder ease.\n")
scene.render.filepath=f"//BellKeeper-{version}.png"
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/f"BellKeeper-{version}-v4.blend"))
scene.render.filepath=str(ROOT/f"Logs/ai-pipeline/bell-keeper/BellKeeper-{version}-v4.png")
bpy.ops.render.render(write_still=True)


if tailored:
    # Turn the photographic setup around the actual model for the reverse plate.
    rotation=Matrix.Rotation(pi,4,"Z")
    for obj in (scene.camera,scene.objects["Studio floor"],*(o for o in scene.objects if o.type=="LIGHT")):
        obj.matrix_world=rotation@obj.matrix_world
    scene.render.filepath=str(ROOT/"Logs/ai-pipeline/bell-keeper/BellKeeper-tailored-back.png")
    bpy.ops.render.render(write_still=True)
