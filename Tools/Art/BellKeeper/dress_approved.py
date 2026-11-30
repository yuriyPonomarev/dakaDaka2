"""Fit the existing concept-two vestments and cast bell onto the approved v4 posing rig."""
import math
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

root = Path.cwd()
source = root / "SourceArt/Original/BellKeeper"
review = root / "Logs/ai-pipeline/bell-keeper"
bpy.ops.wm.open_mainfile(filepath=str(source/"BellKeeper-anatomy-v4.blend"), load_ui=False, use_scripts=False)
scene = bpy.context.scene
rig = next(obj for obj in scene.objects if obj.type == "ARMATURE")
body = bpy.data.objects["AnatomicalSkeleton"]
scene.view_layers[0].material_override = None
with bpy.data.libraries.load(str(source/"BellKeeper.blend"), link=False) as (_, target):
    target.objects = ["BellKeeperVestments"]
garment = target.objects[0]
scene.collection.objects.link(garment)
garment.name = "Bell Keeper | vestments and bell"
garment.parent = rig
garment.matrix_parent_inverse = Matrix.Identity(4)
garment.matrix_basis = Matrix.Identity(4)
for mod in garment.modifiers:
    if mod.type == "ARMATURE":
        mod.object = rig
# Remove the donor's sculpted sternum and ribs; the anatomy is entirely v4.
bm = bmesh.new()
bm.from_mesh(garment.data)
bone_slots = {i for i,m in enumerate(garment.data.materials) if m.name.startswith("AgedBone")}
bmesh.ops.delete(bm,geom=[v for v in bm.verts if v.link_faces and all(f.material_index in bone_slots for f in v.link_faces)],context="VERTS")
bm.to_mesh(garment.data)
bm.free()
garment.data.update()
bpy.context.view_layer.update()

def point_finger(name, world_direction):
    b = rig.pose.bones[name]
    direction = rig.matrix_world.inverted().to_3x3() @ Vector(world_direction)
    m = (b.tail-b.head).rotation_difference(direction).to_matrix().to_4x4() @ b.matrix
    m.translation = b.head
    b.matrix = m
    bpy.context.view_layer.update()

# Set the lowered forearm on the outward diagonal of the concept.
point_finger("LowerArm_R",(-.55,-.18,-1))
point_finger("Thumb1_L",(-.80,-.02,.25))
point_finger("Thumb2_L",(-.86,.18,.06))
# Roll the palm around the descending handle and flex each digit at its joints.
hand=rig.pose.bones["Hand_R"]
roll=Matrix.Rotation(math.radians(60),4,(hand.tail-hand.head).normalized())
m=roll @ hand.matrix
m.translation=hand.head
hand.matrix=m
bpy.context.view_layer.update()
def tip(name):
    return rig.matrix_world @ rig.pose.bones[name].head
grip = tip("Middle1_R") + Vector((-.008,-.019,-.018))
for j,f in enumerate(("Index","Middle","Ring","Little")):
    knuckle=tip(f+"1_R")
    level=knuckle.z-.023
    # Wrap each fingertip around the far side of the spindle.
    for n,(dx,dy,dz) in enumerate(((.016,-.011,-.006),(-.003,-.020,-.012),(-.017,-.004,-.012)),1):
        name=f+str(n)+"_R"
        if name in rig.pose.bones:
            point_finger(name, Vector((grip.x+dx,grip.y+dy,level+dz))-tip(name))
for n,offset in enumerate(((-.018,.009,.023),(.002,-.014,.025)),1):
    name="Thumb"+str(n)+"_R"
    point_finger(name,grip+Vector(offset)-tip(name))

def deform(name):
    b=rig.pose.bones[name]
    return rig.matrix_world @ b.matrix @ b.bone.matrix_local.inverted()

# Add independent grip and clapper pivots in the approved hand's rest space.
bell_tilt = Matrix.Rotation(math.radians(-15),3,Vector((.94,-.34,0))) @ Matrix.Rotation(math.radians(4),3,"Y")
hand_inverse=deform("Hand_R").inverted()
bpy.context.view_layer.objects.active=rig
rig.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
for name,parent,offset,length in (("BellGrip","Hand_R",0,.06),("BellClapper","BellGrip",-.22,.18)):
    b=rig.data.edit_bones.new(name)
    b.parent=rig.data.edit_bones[parent]
    b.head=hand_inverse @ (grip+bell_tilt @ Vector((0,0,offset)))
    b.tail=hand_inverse @ (grip+bell_tilt @ Vector((0,0,offset-length)))
bpy.ops.object.mode_set(mode="OBJECT")
garment.vertex_groups["ThighR"].name="UpperLeg_L"
bpy.context.view_layer.update()
poses={g.name:deform(g.name) for g in garment.vertex_groups}
# Fit in the review pose, then invert linear blend skinning to store rest coordinates.
for v in garment.data.vertices:
    weights=[(garment.vertex_groups[g.group].name,g.weight) for g in v.groups]
    owner=max(weights,key=lambda item:item[1])[0]
    x,y,z=v.co
    if owner in ("BellGrip","BellClapper"):
        delta=Vector((x+.945,y+.005,(z-1.517)*1.07))
        if z>1.517:
            delta.z+=(z-1.517)*.55
        delta.z-=.025*min(1,max(0,(1.42-z)/.25))
        fitted=grip+bell_tilt @ delta
    elif owner=="Head":
        front=max(0,min(1,(-y+.02)/.15))
        taper=max(0,min(1,(1.76-z)/.16))
        fold=front*(.007*math.sin(30*z+11*y)+.005*math.sin(46*y+12*z))
        fitted=Vector((x*(.96-.14*taper)+.024+math.copysign(fold,x),
                       y*.90+.013+fold*.55,1.575+(z-1.58)*.95))
    else:
        # Narrow the mantle across the shoulders. Let the stole fall toward the outside knee.
        is_stole=(x>.07 and y<-.045 and z<1.38)
        spread=.95 if z>1.38 else 1.0
        fitted=Vector((x*spread+.008,y,z+.006))
        if is_stole:
            fitted.z-=.028*max(0,min(1,(1.20-z)/.78))
            fitted.x += .012*max(0,min(1,(1.42-z)/.8))
        if owner=="Hips" and abs(x)<.17:
            if .925<z<1.16 and y<.09:
                fitted.y-=.011
                fitted.x*=1.04
            fitted.z += .012*max(0,min(1,(1.20-z)/.1))
        if owner=="Chest" and z<1.49 and abs(x)>.17:
            # Break only the lower mantle into shallow fabric lobes.
            fade=max(0,min(1,(1.49-z)/.11))
            fitted.z+=fade*(.012*math.sin(37*x+11*y)+.009*math.sin(43*y-14*x))
    transform=Matrix([[sum(w*poses[n][a][b] for n,w in weights) for b in range(4)] for a in range(4)])
    v.co=transform.inverted() @ fitted
garment.data.update()
# Small visible pigment changes across planes of the original skeleton.
bone_mat=garment.data.materials[next(i for i,m in enumerate(garment.data.materials) if m.name.startswith("AgedBone"))]
body.data.materials.clear()
body.data.materials.append(bone_mat)
for face in body.data.polygons:
    face.material_index=0

# Layered waist cloth fills the interval behind the belt and leaves the thigh contours open.
panels=[]
def panel(name, rows, material, bone):
    coords=[co for row in rows for co in row]
    n=len(rows[0])
    faces=[(i*n+j,i*n+j+1,(i+1)*n+j+1,(i+1)*n+j)
           for i in range(len(rows)-1) for j in range(n-1)]
    inv=deform(bone).inverted()
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata([inv @ Vector(co) for co in coords],[],faces)
    mesh.materials.append(bpy.data.materials[material])
    uv=mesh.uv_layers.new(name="Linen")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            k=mesh.loops[li].vertex_index
            uv.data[li].uv=(k%n/(n-1),k//n/(len(rows)-1))
    ob=bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(ob)
    ob.parent=rig
    group=ob.vertex_groups.new(name=bone)
    group.add(list(range(len(coords))),1.,"REPLACE")
    bind=ob.modifiers.new("Wardrobe binding","ARMATURE")
    bind.object=rig
    hem=ob.modifiers.new("Cloth thickness","SOLIDIFY")
    hem.thickness=.003
    panels.append(ob)
for sign in (-1,1):
    rows=[]
    for z,sag in ((1.135,0),(1.045,.003),(.93,.008),(.84,.01)):
        row=[]
        for j in range(7):
            t=j/6
            x=sign*(.006+(.122-.045*(1.14-z)/.3)*t)+(1.14-z)*.008
            y=-.115+.103*t*t-.015*math.cos(11*t+sign)-sag
            hem=(.075*t+.047*math.cos(14*t+sign)+(.047 if sign>0 else 0)) if z<.9 else 0
            row.append((x,y,z+hem))
        rows.append(row)
    panel("Split waist cloth "+str(sign),rows,"LinenShadow","Hips")
# Show the stole folded over the shoulder, with a second, shaded ply at the forked tip.
panel("Stole underfold",[
    [(.151,-.095,.86),(.183,-.093,.86),(.211,-.093,.86)],
    [(.162,-.103,.61),(.192,-.10,.62),(.226,-.102,.64)],
    [(.155,-.133,.383),(.193,-.122,.472),(.233,-.125,.450)]
],"MadderStole","Hips")
# A small stitched quatrefoil below the hand sits on the face of the stole.
for x,z,r in ((.172,1.16,.026),(.180,1.01,.018)):
    for k in range(4):
        angle=k*math.pi/2
        def stitch(t,width):
            return (x+r*t*math.cos(angle)-width*math.sin(angle),-.149,
                    z+r*t*math.sin(angle)+width*math.cos(angle))
        panel("Stole embroidery",[[stitch(.12,-.002),stitch(.12,.002)],
                                   [stitch(.65,-.007),stitch(.65,.007)],
                                   [stitch(1,-.0008),stitch(1,.0008)]],"TarnishedBraid","Spine")
# Muted oxide on the casting, with bronze catching light on the lip and raised ornament.
def mottled(material, low, high, scale, strength):
    mat=bpy.data.materials[material]
    nodes=mat.node_tree.nodes
    links=mat.node_tree.links
    shader=nodes.get("Principled BSDF")
    noise=nodes.new("ShaderNodeTexNoise")
    tex=nodes.new("ShaderNodeTexCoord")
    links.new(tex.outputs["Object"],noise.inputs["Vector"])
    noise.inputs["Scale"].default_value=scale
    noise.inputs["Detail"].default_value=3
    ramp=nodes.new("ShaderNodeValToRGB")
    for elem,pos,c in zip(ramp.color_ramp.elements,(.23,.72),(low,high)):
        elem.position=pos
        elem.color=(*c,1)
    links.new(noise.outputs["Fac"],ramp.inputs[0])
    links.new(ramp.outputs[0],shader.inputs["Base Color"])
    bump=nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value=strength
    bump.inputs["Distance"].default_value=.0018
    links.new(noise.outputs["Fac"],bump.inputs["Height"])
    links.new(bump.outputs["Normal"],shader.inputs["Normal"])
mottled("BellBronze",(.042,.076,.063),(.24,.135,.052),25,.14)
mottled("AgedBone",(.30,.206,.12),(.59,.47,.32),18,.06)
# Add uneven dye over the existing packed woven texture.
for name in ("AshLinen","LinenShadow","MadderStole"):
    mat=bpy.data.materials[name]
    tree=mat.node_tree
    shader=tree.nodes.get("Principled BSDF")
    if name=="AshLinen":
        mix_node=next(n for n in tree.nodes if n.type=="MIX_RGB")
        mix_node.inputs[1].default_value=(.212,.167,.133,1)
        mat.diffuse_color=(.212,.167,.133,1)
    old_color=shader.inputs["Base Color"].links[0].from_socket
    noise=tree.nodes.new("ShaderNodeTexNoise")
    coord=tree.nodes.new("ShaderNodeTexCoord")
    tree.links.new(coord.outputs["Object"],noise.inputs["Vector"])
    noise.inputs["Scale"].default_value=32
    noise.inputs["Detail"].default_value=4.5
    mix=tree.nodes.new("ShaderNodeMixRGB")
    mix.blend_type="MULTIPLY"
    mix.inputs[0].default_value=.48
    tree.links.new(old_color,mix.inputs[1])
    tree.links.new(noise.outputs["Fac"],mix.inputs[2])
    tree.links.new(mix.outputs[0],shader.inputs["Base Color"])
    bump=tree.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value=.13
    bump.inputs["Distance"].default_value=.0015
    tree.links.new(noise.outputs["Fac"],bump.inputs["Height"])
    tree.links.new(bump.outputs["Normal"],shader.inputs["Normal"])

# A matte seamless studio ground matches the neutral brown reference background.
stage=bpy.data.collections.new("Portrait studio")
scene.collection.children.link(stage)
ground_mesh=bpy.data.meshes.new("Studio floor")
profile=[(-15,0),(1.15,0)]
for i in range(1,21):
    t=math.pi*i/40
    profile.append((1.15+1.5*math.sin(t),1.5*(1-math.cos(t))))
profile.append((2.65,12))
ground_mesh.from_pydata([(x,y,z) for y,z in profile for x in (-20,20)],[],
                        [(2*i,2*i+1,2*i+3,2*i+2) for i in range(len(profile)-1)])
for face in ground_mesh.polygons:
    face.use_smooth=True
ground=bpy.data.objects.new("Studio floor",ground_mesh)
stage.objects.link(ground)
ground.location.z=-.003
ground_mat=bpy.data.materials.new("Umber studio")
ground_mat.use_nodes=True
ground_mat.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value=(.145,.115,.105,1)
ground_mat.node_tree.nodes.get("Principled BSDF").inputs["Roughness"].default_value=.98
ground.data.materials.append(ground_mat)
scene.world.node_tree.nodes["Background"].inputs[0].default_value=(.36,.30,.26,1)
scene.world.node_tree.nodes["Background"].inputs[1].default_value=.42
for name,energy,color in (("Key",320,(1,.85,.70)),("Fill",78,(.79,.84,1)),("Rim",230,(1,.88,.75))):
    data=bpy.data.objects[name].data
    data.energy,data.color=energy,color
scene.render.film_transparent=False
camera=scene.camera
focus=Vector((-.075,0,.945))
camera.location=focus+Vector((-2.35,-5.8,.46))
camera.rotation_euler=(focus-camera.location).to_track_quat("-Z","Y").to_euler()
camera.data.ortho_scale=2.05
scene.render.resolution_x,scene.render.resolution_y=800,1200
scene.render.resolution_percentage=100
scene.cycles.samples=20
scene.render.image_settings.color_mode="RGB"
scene.render.image_settings.file_format="PNG"
bpy.data.texts["Source and modifications"].write("Approved anatomy v4; concept-two vestments, brooch, stole and handbell fitted to this rig.\n")
bpy.context.preferences.filepaths.save_version=0
bpy.ops.object.select_all(action="DESELECT")
body.select_set(True)
bpy.context.view_layer.objects.active=body
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=="VIEW_3D":
            area.spaces.active.shading.color_type="MATERIAL"
scene.render.filepath="//BellKeeper-dressed.png"
bpy.ops.wm.save_as_mainfile(filepath=str(source/"BellKeeper-dressed-v4.blend"))
scene.render.filepath=str(review/"BellKeeper-dressed-v4.png")
bpy.ops.render.render(write_still=True)

