"""Model and fit the Crypt Warden kit on the original v4 skeleton."""
from collections import Counter, defaultdict
import json
from math import atan2, cos, exp, pi, radians, sin, sqrt, tau
from pathlib import Path
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from bpy_extras.object_utils import world_to_camera_view

ROOT = Path.cwd()
SOURCE = ROOT / 'SourceArt/Original'
OUT = SOURCE / 'CryptWarden'
PROOF = ROOT / 'Logs/acceptance/crypt-warden'
OUT.mkdir(exist_ok=True)
PROOF.mkdir(parents=True, exist_ok=True)
sys.path.insert(0, str(ROOT / 'Tools/Art/BellKeeper'))
from motion import Pose
sys.path.insert(0, str(Path(__file__).resolve().parent))
from armor_steel import apply_cuirass_steel
from armor_chips import apply_armor_chips

# A 1.90 m figure scaled from the full-height concept gives ~0.49 m across
# the upper/lower shield rim and ~0.48 m from pommel to tip in projection.
# The owner asked twice to reduce the shield. Preserve the hand-sized grip.
TRIANGLE_LIMIT = 20_000
SHIELD_DIAMETER = .66
SWORD_LENGTH = 2 * .48
V = Vector
UP = V((0, 0, 1))
FRONT = V((0, -1, 0))
RNG = np.random.default_rng(49)
bpy.ops.wm.open_mainfile(filepath=str(SOURCE/'BellKeeper/Skeleton-v4-Retargeted-Meshy.blend'), use_scripts=False)
scene = bpy.context.scene
bpy.context.view_layer.material_override = None
rig = bpy.data.objects['Skeleton_v4']
body = bpy.data.objects['AnatomicalSkeleton']
rig.animation_data_clear()
for action in list(bpy.data.actions):
    bpy.data.actions.remove(action)
rig.name = 'Crypt_Warden'
pose = Pose(rig)
def joint(name):
    return pose.world(name).translation
def orient(name, desired):
    pose.turn(name, desired @ rig.data.bones[name].matrix_local.to_quaternion().inverted())
    pose.cached.clear()
def aim(name, direction):
    bone = rig.data.bones[name]
    orient(name, (bone.tail_local-bone.head_local).rotation_difference(V(direction)) @ bone.matrix_local.to_quaternion())
def basis(across, along):
    x = across.normalized()
    z = x.cross(along).normalized()
    return Matrix((x, z.cross(x), z)).transposed().to_quaternion()
def hand_basis(side):
    return basis(joint('Index1_'+side)-joint('Little1_'+side), joint('Middle1_'+side)-joint('Hand_'+side))

# Let the right leg take the weight and step back with the left. The pelvis,
# shoulder girdle and head have separate gestures in the reference.
def turn(degrees,axis):
    return Matrix.Rotation(radians(degrees),3,axis).to_quaternion()

pose.bones['Hips'].location = pose.local_rest['Hips'].to_3x3().inverted() @ V((-.066,-.043,-.027))
orient('Hips',turn(11,'Z')@turn(-5,'Y')@rig.data.bones['Hips'].matrix_local.to_quaternion())
for side, ankle, pole, yaw in [('R',(-.197,-.135,.081),(-.22,-.52,.62),4),
                               ('L',(.223,.105,.079),(.41,-.43,.59),43)]:
    pose.joint('UpperLeg_'+side, 'LowerLeg_'+side, V(ankle), V(pole))
    name = 'Foot_'+side
    orient(name,turn(yaw,'Z')@rig.data.bones[name].matrix_local.to_quaternion())
aim('Spine',(-.16,-.035,1))
orient('Chest',turn(12,'Z')@turn(-7,'Y')@turn(-7,'X')@rig.data.bones['Chest'].matrix_local.to_quaternion())
orient('Neck',turn(15,'Z')@turn(8,'Y')@turn(3,'X')@rig.data.bones['Neck'].matrix_local.to_quaternion())
orient('Head',turn(18,'Z')@turn(5,'Y')@turn(-4,'X')@rig.data.bones['Head'].matrix_local.to_quaternion())

aim('UpperArm_R',(-.31,-.12,-1))
aim('LowerArm_R',(-.19,-.62,-1))
aim('UpperArm_L',(.34,.015,-1))
aim('LowerArm_L',(.39,-.31,-1))
sword_wrist_yaw = turn(-21,'Z')
sword_axis = sword_wrist_yaw @ V((.49,-.04,-.871)).normalized()
shield_axis = V((-.098,.035,1)).normalized()
fingers = ('Index','Middle','Ring','Little')
def close_hand(side, axis, hand_direction):
    name = 'Hand_'+side
    q = basis(axis,V(hand_direction)) @ hand_basis(side).inverted()
    orient(name, q @ pose.world(name).to_quaternion())
    finger_forward = joint('Middle1_'+side)-joint(name)
    out = (finger_forward-axis*finger_forward.dot(axis)).normalized()
    inside = (out.cross(axis) if side=='L' else axis.cross(out)).normalized()
    knuckles = [joint(f+'1_'+side) for f in fingers]
    average = sum(knuckles,V())/4
    grip = average + out*.004 + inside*(max((p-average).dot(inside) for p in knuckles)+.024)
    for finger in fingers:
        for segment, clearance in enumerate((.022,.020,.019),1):
            key = f'{finger}{segment}_{side}'
            relative = joint(key)-grip
            radial = relative-axis*relative.dot(axis)
            radius = radial.length
            radial.normalize()
            tangent = radial.cross(axis) * (1 if side=='L' else -1)
            k = min(1,clearance/max(radius,.001))
            aim(key,-radial*sqrt(1-k*k)+tangent*k-axis*.015)
    level = (knuckles[0]-grip).dot(axis)
    thumb = grip+axis*(level+.008)+inside*.017-out*.012
    aim('Thumb1_'+side,thumb-joint('Thumb1_'+side))
    aim('Thumb2_'+side,grip+axis*(level+.002)+inside*.005+out*.016-joint('Thumb2_'+side))
    return grip

def flex_toward(name, direction):
    inherited = pose.base(name).to_quaternion()
    local_forward = inherited @ V((0,1,0))
    orient(name,local_forward.rotation_difference(direction) @ inherited)

def sword_hand(axis):
    hand = 'Hand_R'
    rotation = sword_wrist_yaw @ basis(V((.97,-.44,-.09)),V((-.30,.06,-1)))
    orient(hand,rotation @ hand_basis('R').inverted() @ pose.world(hand).to_quaternion())
    palm = hand_basis('R')
    width = palm @ V((1,0,0))
    along = palm @ V((0,1,0))
    inward = palm @ V((0,0,1))
    knuckles = [joint(f+'1_R') for f in fingers]
    middle = sum(knuckles,V())/4
    candidates = np.array([middle+along*x+inward*y+width*z
                           for x in (.012,.018,.024,.030)
                           for y in (.026,.032,.038)
                           for z in (-.002,.004,.010)])

    # Fit the phalanges tangentially around a shared grip cylinder. Each
    # digit has an independent flexion plane, with small natural splay.
    flexion = np.deg2rad(np.array(np.meshgrid(np.arange(18,79,5),
                         np.arange(48,96,5),np.arange(19,65,5))).reshape(3,-1).T)
    angles = np.cumsum(flexion,axis=1)
    prior = .00017*((flexion-np.deg2rad((40,75,43)))**2).sum(axis=1)
    prior += .00010*((np.maximum(0,flexion[:,1]-radians(85)))**2)
    axis_array = np.array(axis)
    palm_normal = np.array(inward)
    fittings = []
    for digit,start,splay in zip(fingers,knuckles,(-.16,-.065,.025,.075)):
        names = [f'{digit}{i}_R' for i in (1,2,3)]
        lengths = np.array([rig.data.bones[name].length for name in names])
        finger_forward = np.array((along+width*splay).normalized())
        direction = (np.cos(angles)[...,None]*finger_forward +
                     np.sin(angles)[...,None]*palm_normal)
        links = direction*lengths[None,:,None]
        ends = np.cumsum(links,axis=1)
        points = ends[:,:,None,:]-links[:,:,None,:]*np.array((.08,.31,.54,.77,.97))[None,None,:,None]
        relative = points[None,:,:,:,:]+(np.array(start)-candidates)[:,None,None,None,:]
        axial = relative @ axis_array
        radius = np.linalg.norm(relative-axial[...,None]*axis_array,axis=-1)
        target = np.array((.024,.023,.022))
        near = radius.min(axis=3)
        crossing = np.maximum(0,target[None,None,:,None]-.003-radius)
        score = ((near-target)**2).sum(axis=2)+30*(crossing**2).sum(axis=(2,3))
        score += prior[None,:] + 1.8*(radius[:,:,-1,0]-.023)**2
        score += .5*np.maximum(0,.004-relative[:,:,-1,0]@palm_normal)**2
        best = score.argmin(axis=1)
        fittings.append((names,direction[best],score.min(axis=1)))
    fit = np.argmin(sum(fitting[2] for fitting in fittings))
    grip = V(candidates[fit])
    for names,directions,_ in fittings:
        for name,vector in zip(names,directions[fit]):
            flex_toward(name,V(vector))

    # Bring the thumb to the opposite side of the hilt, against the index.
    thumb = joint('Thumb1_R')
    station = (knuckles[0]-grip).dot(axis)+.033
    radial = thumb-grip-axis*(thumb-grip).dot(axis)
    end = grip+axis*station+radial.normalized()*.023
    line = end-thumb
    direction = line.normalized()
    first,second = (rig.data.bones[f'Thumb{i}_R'].length for i in (1,2))
    reach = min(line.length,first+second-.002)
    along_line = (first*first+reach*reach-second*second)/(2*reach)
    pole = width+inward*.32
    pole = (pole-direction*pole.dot(direction)).normalized()
    bent = thumb+direction*along_line+pole*sqrt(max(0,first*first-along_line*along_line))
    flex_toward('Thumb1_R',bent-thumb)
    flex_toward('Thumb2_R',thumb+direction*reach-joint('Thumb2_R'))
    return grip

sword_grip = sword_hand(sword_axis)
shield_grip = close_hand('L',shield_axis,(.22,-.78,-.38))
bpy.context.view_layer.update()
deps = bpy.context.evaluated_depsgraph_get()
skin = body.evaluated_get(deps)
floor = min((skin.matrix_world@vertex.co).z for vertex in skin.data.vertices)
rw = rig.matrix_world.copy()
rw.translation.z -= floor
rig.matrix_world = rw
sword_grip = rw @ sword_grip
shield_grip = rw @ shield_grip
bpy.context.view_layer.update()
deps = bpy.context.evaluated_depsgraph_get()
def world_joint(name):
    return rig.matrix_world @ rig.pose.bones[name].head
def binding(bind):
    out = {}
    for bone, weight in bind.items():
        bp = rig.pose.bones[bone]
        out[bone] = (weight, rig.matrix_world @ bp.matrix @ bp.bone.matrix_local.inverted() @ rig.matrix_world.inverted())
    return out
bindings = binding({b.name:1 for b in rig.data.bones})

def collection(name):
    result = bpy.data.collections.new(name)
    scene.collection.children.link(result)
    return result

armor = collection('Warden | armor and livery')
arms = collection('Warden | sword and shield')
assets = [body]
categories = defaultdict(list)
def mesh(name, points, faces, mats, group, bone=None, uv=None, face_mats=None, parent=None, weights=None):
    vertices = [V(p) for p in points]
    if weights:
        vertices = [(sum((bindings[k][1]*v for k,v in weights(p).items()),Matrix() * 0).inverted() @ p)
                    for p in vertices]
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices, [], faces)
    data.update()
    for mat in mats:
        data.materials.append(mat)
    layer = data.uv_layers.new(name='Surface')
    for polygon in data.polygons:
        if face_mats:
            polygon.material_index = face_mats[polygon.index]
        use = sorted(sorted(range(3),key=lambda k:abs(polygon.normal[k]))[:2])
        for loop in polygon.loop_indices:
            index = data.loops[loop].vertex_index
            p = points[index]
            layer.uv[loop].vector = uv[index] if uv else (p[use[0]]*3.4, p[use[1]]*3.4)
    repair = bmesh.new()
    repair.from_mesh(data)
    bmesh.ops.recalc_face_normals(repair, faces=list(repair.faces))
    repair.to_mesh(data)
    repair.free()
    if group=='Textiles':
        for face in data.polygons:
            face.use_smooth=True
    obj = bpy.data.objects.new(name,data)
    (arms if group in ('Sword','Shield') else armor).objects.link(obj)
    assets.append(obj)
    categories[group].append(obj)
    if parent:
        obj.parent = parent
    elif weights:
        obj.parent = rig
        bpy.context.view_layer.update()
        obj.matrix_world = Matrix.Identity(4)
        for key in {key for point in points for key in weights(V(point))}:
            vg = obj.vertex_groups.new(name=key)
            for index, point in enumerate(points):
                weight = weights(V(point)).get(key,0)
                if weight > 0:
                    vg.add([index],weight,'REPLACE')
        modifier = obj.modifiers.new('V4 cloth weights','ARMATURE')
        modifier.object = rig
    else:
        obj.parent = rig
        obj.parent_type = 'BONE'
        obj.parent_bone = bone
        bpy.context.view_layer.update()
        obj.matrix_world = Matrix.Identity(4)
    return obj

def grid(rows, wrap=True, cap=False):
    n = len(rows[0])
    faces = [(j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i)
             for j in range(len(rows)-1) for i in range(n if wrap else n-1)]
    if cap:
        faces.extend((tuple(reversed(range(n))),tuple(range((len(rows)-1)*n,len(rows)*n))))
    return faces
def shell(name, rows, mat, group, bone=None, parent=None, cap=False, uv=None, wrap=True, weights=None):
    return mesh(name,[p for row in rows for p in row],grid(rows,wrap,cap),[mat],group,
                bone=bone,parent=parent,uv=uv,weights=weights)
def open_plate(name, rows, offset, mat, group, bone=None, wrap=False, uv=None, weights=None, inside_mat=None):
    back = [[point+offset(point) for point in row] for row in rows]
    vertices = [p for layer in (rows,back) for row in layer for p in row]
    count,n = len(rows)*len(rows[0]),len(rows[0])
    faces = grid(rows, wrap)
    front_count = len(faces)
    faces += [tuple(count+i for i in reversed(face)) for face in faces[:]]
    edges = [(i,(i+1)%n) for i in range(n if wrap else n-1)]
    edges.extend((a+count-n,b+count-n) for a,b in edges[:])
    if not wrap:
        edges += [(i*n,(i+1)*n) for i in range(len(rows)-1)]
        edges += [(i*n+n-1,(i+1)*n+n-1) for i in range(len(rows)-1)]
    faces += [(a,b,b+count,a+count) for a,b in edges]
    materials = [mat] if inside_mat is None else [mat,inside_mat]
    face_mats = None if inside_mat is None else [0]*front_count+[1]*front_count+[0]*len(edges)
    return mesh(name,vertices,faces,materials,group,bone=bone,uv=uv+uv if uv else None,
                weights=weights,face_mats=face_mats)

def material(name,color,roughness,metal=0):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*color,1)
    m.use_nodes = True
    sh = m.node_tree.nodes.get('Principled BSDF')
    sh.inputs['Base Color'].default_value = (*color,1)
    sh.inputs['Roughness'].default_value = roughness
    sh.inputs['Metallic'].default_value = metal
    return m
def texture(m, source, label=None, data=False):
    if isinstance(source,Path):
        im = bpy.data.images.load(str(source),check_existing=True)
        im.colorspace_settings.name = 'Non-Color' if data else 'sRGB'
        if not im.packed_file:
            im.pack()
    else:
        h,w = source.shape[:2]
        im = bpy.data.images.new(label,width=w,height=h,alpha=False,is_data=data)
        pixels = np.dstack((np.clip(source,0,1),np.ones((h,w)))).astype(np.float32)
        im.pixels.foreach_set(pixels.ravel())
        im.pack()
    t = m.node_tree.nodes.new('ShaderNodeTexImage')
    t.image = im
    return t
def metal(label, key, shade):
    m = material(label,shade,.60,.83)
    tree = m.node_tree
    sh = tree.nodes.get('Principled BSDF')
    maps = SOURCE/'OathbrokenKnight/PBR'
    if key == 'cuirass':
        def map_pixels(filename,data=False):
            src = bpy.data.images.load(str(maps/filename),check_existing=True)
            if data:
                src.colorspace_settings.name = 'Non-Color'
            arr = np.empty(len(src.pixels),dtype=np.float32)
            src.pixels.foreach_get(arr)
            return arr.reshape(src.size[1],src.size[0],4)[:,:,:3]
        tint = (.82,.79,.74)
        rgb = map_pixels(f'{key}-basecolor.png')*np.array(tint)
        packed = map_pixels(f'{key}-metalrough.png',True).copy()
        packed[:,:,1] += .13
        packed[:,:,2] *= .88
        albedo = texture(m,rgb,label+' | albedo')
        mr = texture(m,packed,label+' | roughness and metal',data=True)
    else:
        albedo = texture(m,maps/f'{key}-basecolor.png')
        mr = texture(m,maps/f'{key}-metalrough.png',data=True)
    unpack = tree.nodes.new('ShaderNodeSeparateColor')
    tree.links.new(mr.outputs['Color'],unpack.inputs[0])
    normal = tree.nodes.new('ShaderNodeNormalMap')
    normal.inputs['Strength'].default_value = .56
    tree.links.new(texture(m,maps/f'{key}-normal.png',data=True).outputs['Color'],normal.inputs['Color'])
    for node, output, slot in ((albedo,'Color','Base Color'),(unpack,'Green','Roughness'),
                               (unpack,'Blue','Metallic'),(normal,'Normal','Normal')):
        tree.links.new(node.outputs[output],sh.inputs[slot])
    return m

iron = metal('Warden | oxidised forged iron','iron',(.23,.21,.18))
dark_iron = metal('Warden | dark shield iron','cuirass',(.16,.16,.15))
edge = metal('Warden | worn folded edge','edge',(.39,.31,.23))
blade_mat = metal('Warden | blade flats','sword',(.40,.40,.39))
rivet_mat = metal('Warden | tarnished bronze','brass',(.30,.19,.085))
liner = material('Warden | soot inside the helmet',(.028,.021,.017),.93)
def patterned(label, base, mode):
    m = material(label,tuple(np.array(base)**2.2),.87)
    v,u = (np.indices((512,512))+.5)/512
    grit = RNG.normal(0,.018,u.shape)
    warp = np.sin(tau*(u*89+.36*np.sin(v*8)))
    mottling = .032*np.sin(tau*(3*u-2*v))+.037*np.cos(tau*(4*v+u))*np.sin(tau*3*u)
    tone = 1 + mottling + 1.8*grit
    rgb = np.array(base)*tone[:,:,None]
    if mode == 'cloth':
        weave = warp*np.sin(v*tau*107)*.023
        dye_random = np.random.default_rng(117)
        dye = np.ones_like(u)
        for scale,amount in ((5,.13),(22,.081),(81,.050)):
            patches = dye_random.uniform(-1,1,(scale+1,scale+1))
            x,y = u*scale,v*scale
            ix,iy = x.astype(int),y.astype(int)
            a,b = x-ix,y-iy
            a,b = a*a*(3-2*a),b*b*(3-2*b)
            lower = patches[iy,ix]*(1-a)+patches[iy,ix+1]*a
            upper = patches[iy+1,ix]*(1-a)+patches[iy+1,ix+1]*a
            dye += amount*(lower*(1-b)+upper*b)
        rgb = np.array(base)*(dye+2.8*grit)[:,:,None]
        rgb += .45*weave[:,:,None]
        trim = (((u>.047)&(u<.057))|((u>.942)&(u<.951))|((v>.906)&(v<.915)))
        trim = trim*(.41+.25*RNG.random(u.shape))
        rgb = rgb*(1-trim[:,:,None])+np.array((.48,.33,.187))*trim[:,:,None]
    elif mode in ('wood','shield wood'):
        grain = .065*np.cos(tau*(u*28 + .52*np.sin(v*4+u*5))) + warp*.023
        rgb += grain[:,:,None]
        if mode == 'shield wood':
            for shift in (-.285,-.143,0,.143,.285):
                seam = abs(u-(.5+shift*.91)+.0008*np.sin(v*17))<.0026
                rgb *= np.where(seam,.47,1)[:,:,None]
    else:
        scuff = np.maximum(0,np.cos(tau*(4*u+v))+.6*np.cos(tau*(u-v*3))-.95)*.074
        rgb += scuff[:,:,None]
    m.node_tree.links.new(texture(m,rgb,label+' | surface').outputs['Color'],
                         m.node_tree.nodes.get('Principled BSDF').inputs['Base Color'])
    return m
cloth = patterned('Warden | faded madder linen',(.319,.113,.098),'cloth')
# Keep the v4 UVs and texture details, aged to sit beside the warmer cloth.
bone_finish = body.data.materials[0].copy()
bone_finish.name='Warden | aged warm ivory'
bone_image = next(node for node in bone_finish.node_tree.nodes if node.type=='TEX_IMAGE' and node.image)
bone_pixels = np.empty(len(bone_image.image.pixels),dtype=np.float32)
bone_image.image.pixels.foreach_get(bone_pixels)
bone_colors = bone_pixels.reshape(bone_image.image.size[1],bone_image.image.size[0],4)[:,:,:3]
tone = texture(bone_finish,bone_colors*np.array((.91,.82,.72)),'Warden | aged ivory')
bone_shader = next(node for node in bone_finish.node_tree.nodes if node.type=='BSDF_PRINCIPLED')
bone_finish.node_tree.links.new(tone.outputs['Color'],bone_shader.inputs['Base Color'])
bone_shader.inputs['Roughness'].default_value=.87
body.data.materials[0]=bone_finish
leather = patterned('Warden | brown harness leather',(.29,.188,.118),'leather')
wood = patterned('Warden | dark oak grain',(.251,.159,.101),'wood')
shield_wood = patterned('Warden | oak with scored board seams',(.251,.159,.101),'shield wood')

def axial_rows(origin, axis, u, v, stations, n):
    return [[origin+axis*h+u*(a*cos(tau*k/n))+v*(b*sin(tau*k/n)) for k in range(n)]
            for h,a,b in stations]
def tube(name, points, radius, mat, group, bone=None, parent=None, sides=8):
    axis_list = []
    for j,p in enumerate(points):
        axis = (points[min(j+1,len(points)-1)]-points[max(j-1,0)]).normalized()
        helper = V((0,1,0)) if abs(axis.y)<.85 else V((1,0,0))
        n = axis.cross(helper).normalized()
        width = radius[j] if isinstance(radius,list) else radius
        axis_list.append([p+width*(n*cos(tau*i/sides)+axis.cross(n)*sin(tau*i/sides)) for i in range(sides)])
    return shell(name,axis_list,mat,group,bone,parent,cap=True)
def rivet(name, p, normal, radius, mat, group, bone=None, parent=None):
    side = normal.cross(V((0,1,0)) if abs(normal.y)<.8 else UP).normalized()
    rows = axial_rows(p,normal,side,normal.cross(side),
                      [(-.003,radius,radius),(.004,radius*.64,radius*.64)],6)
    shell(name,rows,mat,group,bone,parent,cap=True)

# Shell formed over the neutral skull and attached after the presentation pose.
head_rest = rig.data.bones['Head'].matrix_local
head_pose = rig.matrix_world @ rig.pose.bones['Head'].matrix
head_transform = head_pose @ head_rest.inverted()
skull_group = body.vertex_groups['Head'].index
skull = [v.co.copy() for v in body.data.vertices if any(g.group == skull_group and g.weight>.8 for g in v.groups)]
top = max(p.z for p in skull)
center = V(((max(p.x for p in skull)+min(p.x for p in skull))*.5,
            (max(p.y for p in skull)+min(p.y for p in skull))*.5,top))
# A pinched crown above a continuous, round rolled brim. The brim remains
# elliptical in plan while falling lower at the ears and nape.
helm_profile = [
    (.066,.017,.019,.033,0),(.039,.048,.055,.028,0),(.012,.078,.086,.020,0),
    (-.025,.101,.113,.010,.08),(-.050,.108,.126,.009,.28),
    (-.065,.134,.146,.008,.64),(-.073,.158,.155,.008,.97),
    (-.077,.165,.162,.008,1),
    (-.083,.161,.158,.008,1),
]
spokes = 32
helmet = []
helmet_uv = []
for row,(height,width,depth,shift,flare) in enumerate(helm_profile):
    ring = []
    for i in range(spokes):
        angle = tau*i/spokes
        x,y = cos(angle),sin(angle)
        downturn = .096*max(0,-x)**1.45 + .067*max(0,x)**1.60 + .058*max(0,y)**1.40
        brow = .015*max(0,-y)**3
        ding = (.0018*sin(5*angle+.4)+.0012*sin(8*angle))*flare
        ridge = .006*(1-abs(x))**3 * max(0,1-row/4)
        ring.append(head_transform @ (center+V(((width+ding)*x,(depth+ding)*y+shift,
                        height+flare*(brow-downturn+.0035*sin(3*angle))+ridge))))
        helmet_uv.append((.12+.73*(i/spokes),.15+.66*row/(len(helm_profile)-1)))
    helmet.append(ring)
def helmet_thickness(point):
    local = head_transform.inverted() @ point - center
    radial = V((local.x,local.y,0)).normalized()
    return head_transform.to_quaternion() @ (-radial*.002+V((0,0,-.004)))
open_plate('Kettle helm | pinched crown and round rolled brim',helmet,helmet_thickness,
           iron,'Helmet','Head',wrap=True,uv=helmet_uv,inside_mat=liner)
crest = head_transform @ (center+V((-.006,.037,.091)))
mesh('Kettle helm | forged pointed crown',helmet[0]+[crest],
     [(i,(i+1)%spokes,spokes) for i in range(spokes)],[iron],'Helmet',bone='Head')
for i in (3,9,15,20,27):
    point = helmet[4][i]
    radial = (point-sum(helmet[4],V())/spokes).normalized()
    rivet('Kettle helm | flush brow rivet',point,radial,.0055,iron,'Helmet','Head')

shoulder = world_joint('UpperArm_R')
arm_axis = (world_joint('LowerArm_R')-shoulder).normalized()
outer = V((-1,0,0))
outer = (outer-arm_axis*outer.dot(arm_axis)).normalized()
forward = outer.cross(arm_axis).normalized()
def shoulder_radius(point):
    offset = point-shoulder
    return (offset-arm_axis*offset.dot(arm_axis)).normalized()
def pauldron_rows(profile, angles, front_sweep):
    rows = []
    for height,width,depth,sweep,offset in profile:
        row = []
        for angle in angles:
            front = max(0,angle/angles[-1])
            u = angle*sweep + front_sweep*front
            cut = max(0,min(1,(height+.033)/.154))
            # The outside corner is low and flat, with a distinct break at
            # the front where the lower bevel climbs toward the collar.
            turn_up = max(0,(front-.42)/.58)
            rise = -.111*cut*turn_up + .016*cut*exp(-((angle-.57)/.29)**2)
            rise -= .014*max(0,-sin(u))**2
            row.append(shoulder+arm_axis*(height+rise)+outer*(width*cos(u)+offset)
                       +forward*(depth*sin(u)+front*.015*cut))
        rows.append(row)
    return rows

angles = np.array((-1.75,-1.25,-.80,-.42,-.10,.23,.55,.83,1.09,1.36,1.69))
cap = pauldron_rows([
    (-.128,.040,.060,.68,-.037),(-.100,.069,.087,.85,-.010),
    (-.056,.096,.111,.93,.010),(-.033,.106,.124,1,.013),
    (.023,.110,.131,1,.011),(.083,.099,.127,1.01,.008),
    (.097,.101,.126,1.01,.007),(.109,.092,.119,1.01,.007)],angles,.41)
# Two broad bends make the top plane legible in three-quarter view.
# Fold the inner edge up into a short flange that runs front to back.
crest = [p-arm_axis*(.013+.010*sin(pi*i/(len(angles)-1)))-outer*.011
         for i,p in enumerate(cap[0])]
turnover = [p-outer*.008+arm_axis*.007 for p in crest]
cap = [turnover,crest]+cap
lame = pauldron_rows([
    (.069,.079,.098,.87,.002),(.098,.085,.109,.89,.004),
    (.144,.082,.103,.9,.004),(.163,.074,.093,.9,.003)],angles,.24)
for name,rows in (('faceted cap and turned top flange',cap),('single articulated lame',lame)):
    uv = [(i/(len(angles)-1),j/(len(rows)-1)) for j in range(len(rows)) for i in range(len(angles))]
    open_plate(f'Right pauldron | {name}',rows,lambda p: -.0045*shoulder_radius(p),
               iron,'Shoulder','UpperArm_R',uv=uv,inside_mat=liner)
# A broad bevel follows the two distinct edges of the outer lip.
lip = [[p+shoulder_radius(p)*lift for p in cap[j]] for j,lift in ((-3,.003),(-2,.0035),(-1,.002))]
open_plate('Right pauldron | chamfered lower lip',lip,lambda p: -.002*shoulder_radius(p),
           iron,'Shoulder','UpperArm_R')
for row,i in ((cap[5],1),(cap[5],9),(cap[-3],6),(cap[5],8),(lame[2],3),(lame[2],8)):
    point = row[i]
    rivet('Right pauldron | peened iron rivet',point,shoulder_radius(point),.0065,iron,
          'Shoulder','UpperArm_R')

# The opening of the madder surcoat follows the right side of the ribcage.
skin = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
body_world = [skin.matrix_world @ v.co for v in skin.data.vertices]
torso_groups = {body.vertex_groups[name].index for name in ('Hips','Spine','Chest','Shoulder_R','Shoulder_L')}
torso_points = {v.index for v in body.data.vertices if any(
    g.weight>.5 and g.group in torso_groups for g in v.groups)}
# Fit to the envelope between ribs rather than allowing cloth edges to
# fall through the gaps between consecutive bones.
hull = bmesh.new()
hull_verts = [hull.verts.new(body_world[i]) for i in sorted(torso_points)]
bmesh.ops.convex_hull(hull,input=hull_verts,use_existing_faces=False)
hull.normal_update()
torso = BVHTree.FromBMesh(hull)
hull.free()
hips = world_joint('Hips')
chest = world_joint('Chest')
arm = world_joint('UpperArm_R')
waist = hips.z+.026
upper = arm.z+.014
def ellipse(cx,cy,z,angle,rx,ry):
    return V((cx+rx*sin(angle),cy-ry*cos(angle),z))
def above_cloth(point, center, allowance):
    ray = (point-center).normalized()
    hit = torso.ray_cast(center+ray*.46,-ray,.455)[0]
    if hit is not None:
        point += ray*max(0,(hit-point).dot(ray)+allowance)
    return point
def chest_weights(point):
    t = min(1,max(0,(point.z-waist)/max(.01,upper-waist)))
    if t < .34:
        value = t/.34
        return {'Hips':1-value,'Spine':value}
    value = (t-.34)/.66
    return {'Spine':1-value,'Chest':value}
def beltz(angle):
    # Slight roll across the front, with more slope over the right hip.
    return waist-.007*sin(angle+.29)-.011*cos(angle)

def beltpoint(angle, level=0, ease=0):
    around = atan2(sin(angle),cos(angle))
    right_hip = .014*exp(-((around+.87)/.50)**2)
    left_hip = .010*exp(-((around-.95)/.62)**2)
    return ellipse(hips.x,hips.y+.005,beltz(angle)+level,angle,
                   .174+ease+right_hip-left_hip,.133+ease+right_hip-left_hip*.75)

def belt_outward(point):
    return (point-V((hips.x,hips.y+.005,point.z))).normalized()

rows,uv = [],[]
for j,t in enumerate(np.linspace(0,1,23)):
    row = []
    z = upper*(1-t)+(waist-.010)*t
    for i,u in enumerate(np.linspace(0,1,29)):
        a = (-2.42-.42*t)*(1-u)+(-.41+.83*t)*u
        cx = chest.x*(1-t)+hips.x*t
        cy = chest.y*(1-t)+hips.y*t
        rx = .165-.013*t+.014*sin(pi*t)
        ry = .104-.006*t+.006*sin(pi*t)
        armhole = .238*exp(-((u-.38)/.241)**2)*(1-t)
        raised_edge = .045*u**6*(1-t)
        p = ellipse(cx,cy,z-.043*(1-t)*abs(cos(a))-armhole+raised_edge,a,rx,ry)
        center = V((cx,cy,p.z))
        normal = (p-center).normalized()
        p = above_cloth(p,center,.017+.004*sin(pi*t))
        # The reference has diagonal tension folds feeding into the belt.
        # Two recessed folds between the ridges give the waist a pinched profile.
        drape = .022*exp(-((u-(.52+.26*t))/.067)**2)*sin(pi*t)
        fold = sin(pi*u)**.85 * (.042*exp(-((t-(.84-.33*u))/.045)**2)
               -.018*exp(-((t-(.88-.33*u))/.033)**2)
               +.031*exp(-((t-(.99-.18*u))/.036)**2))
        p += normal*(drape+fold)
        p.z -= .027*sin(pi*t)*exp(-((u-.72)/.27)**2)
        # The same panel is drawn inside the leather rather than meeting a
        # second ring of fabric above it. Leave a gathered fold at either end.
        squeeze = min(1,max(0,(t-.71)/.29))**2
        p = p.lerp(beltpoint(a,.003,-.001),squeeze)
        bunch = (.030*exp(-((u-.14)/.15)**2)+.026*exp(-((u-.94)/.12)**2))
        p += normal*bunch*exp(-((t-.89)/.051)**2)
        p.z += bunch*.6*exp(-((t-.89)/.049)**2)
        row.append(p)
        uv.append((u,t))
    rows.append(row)
surcoat = open_plate('Madder surcoat | tucked diagonal drape',rows,lambda p:-belt_outward(p)*.0045,
                     cloth,'Textiles',uv=uv,weights=chest_weights)

# The loose cloth bridges the upper edge of the belt on the left flank.
# A short tuck returns to the pelvis underneath the outer fold.
hip_fold = []
hip_uv = []
for j,(rise,ease) in enumerate(((-.015,-.006),(.013,.003),(.032,.013),
                               (.050,.011),(.061,-.016),(.055,-.048),(.044,-.092))):
    row = []
    for i,u in enumerate(np.linspace(0,1,22)):
        angle = .24+2.81*u
        fullness = .56+.44*sin(pi*u)**.75
        wave = .011*sin(tau*(1.4*u+.06*j))*sin(pi*u)
        p = beltpoint(angle,rise*fullness+wave,ease*fullness)
        p = above_cloth(p,V((hips.x,hips.y,p.z)),.008)
        row.append(p)
        hip_uv.append((u,.16+.51*j/6))
    hip_fold.append(row)
open_plate('Madder surcoat | turned left hip fold',hip_fold,lambda p:-belt_outward(p)*.004,
           cloth,'Textiles','Hips',uv=hip_uv)

def punch_holes(strip, holes, diameter):
    cutter_mesh = bpy.data.meshes.new('Temporary leather punches')
    punches = bmesh.new()
    for point,axis in holes:
        transform = Matrix.Translation(point) @ axis.to_track_quat('Z','Y').to_matrix().to_4x4()
        bmesh.ops.create_cone(punches,cap_ends=True,cap_tris=False,segments=10,
                              radius1=diameter/2,radius2=diameter/2,depth=.038,matrix=transform)
    punches.to_mesh(cutter_mesh)
    punches.free()
    cutter = bpy.data.objects.new('Temporary leather punches',cutter_mesh)
    armor.objects.link(cutter)
    modifier = strip.modifiers.new('Punched leather holes','BOOLEAN')
    modifier.object = cutter
    modifier.operation = 'DIFFERENCE'
    modifier.solver = 'EXACT'
    bpy.context.view_layer.update()
    with bpy.context.temp_override(object=strip,active_object=strip):
        bpy.ops.object.modifier_apply(modifier=modifier.name)
    bpy.data.objects.remove(cutter,do_unlink=True)
    bpy.data.meshes.remove(cutter_mesh)

brows = [[beltpoint(tau*i/48,h,ease) for i in range(48)]
         for h,ease in ((-.031,.011),(-.026,.015),(.024,.015),(.030,.011))]
belt = open_plate('Waist belt | pierced folded leather',brows,lambda p:-belt_outward(p)*.009,
                  leather,'Harness','Hips',wrap=True,
                  uv=[(i/48,j/3) for j in range(4) for i in range(48)])
holes = [beltpoint(a,.001,.013) for a in (-.93,-.76,-.60,-.43,-.24)]
punch_holes(belt,[(p,belt_outward(p)) for p in holes],.009)
def skirt(name, start,end, heights, depth, slant):
    rows,uv = [],[]
    for j,t in enumerate(np.linspace(0,1,21)):
        row=[]
        for i,u in enumerate(np.linspace(0,1,len(heights))):
            start_angle = start+(end-start)*u
            angle = start_angle+slant*t*sin(u*pi)
            if 'front' in name:
                angle += .38*t*exp(-(u/.255)**2)
            if 'right tail' in name:
                angle -= .18*sin(pi*t)**.75*u**5
            fall = u+.11*t*sin(pi*u)
            pleat = (.031*exp(-((fall-.18)/.098)**2)-.019*exp(-((fall-.35)/.070)**2)
                     +.037*exp(-((fall-.49)/.092)**2)-.015*exp(-((fall-.65)/.065)**2)
                     +.028*exp(-((fall-.82)/.081)**2))
            gather = .017*exp(-((t-.16)/.125)**2)*sin(tau*(3.8*u+.32*t))
            ruffle = sin(1.55*t)*pleat+gather
            z = beltz(start_angle)-.010+(heights[i]-beltz(start_angle))*t
            p = ellipse(hips.x+.025*t,hips.y+.006,z,angle,
                        .172+.025*t+ruffle*.70,depth+.028*t+ruffle)
            if t<.24:
                tucked = beltpoint(start_angle,.013-t*.42,-.002)
                p = tucked.lerp(p,min(1,t/.24)**.9)
            if 'right tail' in name and t<.32:
                p = above_cloth(p,V((hips.x,hips.y,p.z)),.011)
            for side in ('L','R'):
                hip = world_joint('UpperLeg_'+side)
                knee = world_joint('LowerLeg_'+side)
                phase = (hip.z-p.z)/(hip.z-knee.z)
                if not -.11<phase<1.15:
                    continue
                leg = hip.lerp(knee,min(1,max(0,phase)))
                if 'front' in name and abs(p.x-leg.x)<.090:
                    radius = .088 if phase>.81 else .073
                    exterior = sqrt(max(0,radius**2-(p.x-leg.x)**2))
                    p.y = min(p.y,leg.y-exterior-.010)
                if 'right tail' in name and side=='R' and abs(p.y-leg.y)<.081:
                    exterior=sqrt(max(0,.074**2-(p.y-leg.y)**2))
                    p.x=min(p.x,leg.x-exterior-.009)
            row.append(p)
            uv.append((u,t))
        rows.append(row)
    def weights(p):
        bias = min(.53,max(0,(waist-p.z-.074)/.75))
        toward = min(1,max(0,.5+(p.x-hips.x)/.34))
        return {'Hips':1-bias,'UpperLeg_L':bias*toward,'UpperLeg_R':bias*(1-toward)}
    open_plate(name,rows,lambda p:-belt_outward(p)*.0045,
               cloth,'Textiles',uv=uv,weights=weights)
z = waist
skirt('Madder tabard | torn front and right slit',-.73,1.56,
      [z-.30,z-.403,z-.425,z-.474,z-.448,z-.492,z-.470,z-.517,z-.504,z-.472,z-.465,z-.457,z-.421,z-.436,z-.394,z-.374,z-.253],
      .143,.03)
skirt('Madder tabard | split back',1.59,3.24,
      [z-.27,z-.318,z-.362,z-.350,z-.403,z-.376,z-.454,z-.461,z-.408,z-.451,z-.372,z-.313,z-.233],
      .144,-.04)
skirt('Madder tabard | torn right tail',3.24,5.50,
      [z-.235,z-.333,z-.376,z-.342,z-.411,z-.403,z-.437,z-.379,z-.401,z-.319,z-.361,z-.316,z-.205],
      .137,.046)

# One raised rectangular frame with faceted bevels and a tongue that feeds
# through it, turns downward and ends in a punched leather point.
cf = beltpoint(.075,-.001,.021)
normal = belt_outward(cf)
bar = UP.cross(normal).normalized()
frame_z = turn(-6,'Y') @ UP
def buckle_ring(width,height,corner,relief):
    return [cf+bar*x+frame_z*y+normal*relief for x,y in
            ((-width+corner,-height),(width-corner,-height),(width,-height+corner),(width,height-corner),
             (width-corner,height),(-width+corner,height),(-width,height-corner),(-width,-height+corner))]
rings = [buckle_ring(*p) for p in (
    (.050,.040,.008,.002),(.050,.040,.008,.010),(.045,.035,.006,.016),
    (.035,.026,.004,.016),(.032,.024,.004,.010),(.032,.024,.004,.002))]
shell('Waist belt | bevelled rectangular iron buckle',rings+rings[:1],edge,'Harness','Hips')
tube('Waist belt | buckle pin',[cf+bar*x+normal*y+UP*z for x,y,z in
                               ((-.045,.019,.001),(-.012,.016,-.002),(.009,.013,-.003))],
     [.0044,.004,.0025],iron,'Harness','Hips',sides=7)
tongue_points = [cf+bar*x+normal*y+UP*z for x,y,z in
                 ((.004,.006,-.005),(.030,.015,-.010),(.061,.025,-.022),(.069,.035,-.052),
                  (.078,.049,-.095),(.084,.059,-.143),(.086,.064,-.185),(.088,.057,-.219),(.092,.056,-.236))]
tongue = [[p+bar*w for w in (-width,width)] for p,width in
          zip(tongue_points,(.023,.027,.029,.026,.025,.024,.024,.021,.005))]
tail = open_plate('Waist belt | punched and pointed hanging end',tongue,lambda p:-normal*.006,
                  leather,'Harness','Hips',
                  uv=[(i,j/(len(tongue)-1)) for j in range(len(tongue)) for i in (0,1)])
punch_holes(tail,[(p,normal) for p in [tongue_points[i].lerp(tongue_points[i+1],.48) for i in (3,4,5)]],.009)
rivet('Waist belt | hanging end rivet',tongue_points[-2],normal,.007,iron,'Harness','Hips')

front_points = []
for t in np.linspace(0,1,13):
    z = upper-.058+(waist-upper+.058)*t
    angle = .07-1.07*t
    p = ellipse(chest.x*(1-t)+hips.x*t,hips.y,z,angle,.176,.141)
    front_points.append(above_cloth(p,V((hips.x,hips.y,z)),.036+.008*sin(pi*t)))

clavicle = world_joint('Shoulder_L').lerp(world_joint('UpperArm_L'),.78)
over_shoulder = [
    (clavicle+V((-.04,.074,-.096)),V((0,1,.1))),
    (clavicle+V((-.018,.048,-.024)),V((0,1,.6))),
    (clavicle+V((-.003,.021,.024)),V((0,.68,.74))),
    (clavicle+V((.002,-.012,.025)),UP),
    (clavicle+V((-.009,-.048,.017)),V((0,-.65,.75))),
    (clavicle+V((-.026,-.086,-.011)),V((0,-1,.55))),
    (front_points[0].lerp(clavicle,.38)+V((.004,-.012,.012)),FRONT),
]
rear = []
for t in np.linspace(0,1,10,endpoint=False):
    left = over_shoulder[0][0]
    right = beltpoint(-2.18,.019,.029)
    p = right.lerp(left,t)
    p.y += .032*sin(pi*t)
    rear.append((p,V((0,1,.1))))
strap_path = rear+over_shoulder+[(p,FRONT) for p in front_points]

bpy.context.view_layer.update()
surface = surcoat.evaluated_get(bpy.context.evaluated_depsgraph_get())
garment = BVHTree.FromPolygons([surface.matrix_world@vertex.co for vertex in surface.data.vertices],
                                [polygon.vertices[:] for polygon in surface.data.polygons])
anatomy = BVHTree.FromPolygons(body_world,[polygon.vertices[:] for polygon in skin.data.polygons])
# Subdivide the bend around the clavicle and seat the full strap width on
# the outer envelope of the bones and cloth rather than on just the edges.
strap_stations = []
for j,(p,normal) in enumerate(strap_path[:-1]):
    earlier = strap_path[max(j-1,0)][0]
    following,following_normal = strap_path[j+1]
    later = strap_path[min(j+2,len(strap_path)-1)][0]
    for t in (0,.25,.5,.75):
        point = .5*(2*p+(-earlier+following)*t+
                    (2*earlier-5*p+4*following-later)*t*t+
                    (-earlier+3*p-3*following+later)*t*t*t)
        strap_stations.append((point,normal.lerp(following_normal,t).normalized()))
strap_stations.append(strap_path[-1])
strap = []
strap_normals = {}
strap_clearance = []
strap_width = .022
for j,(p,normal) in enumerate(strap_stations):
    direction = strap_stations[min(j+1,len(strap_stations)-1)][0]-strap_stations[max(j-1,0)][0]
    across = direction.cross(normal).normalized()
    clearance = 0
    for factor in (-1,-.5,0,.5,1):
        probe = p+across*(factor*strap_width)
        for support in (anatomy,garment):
            hit = support.ray_cast(probe+normal*.28,-normal,.53)[0]
            if hit is not None:
                clearance = max(clearance,(hit-probe).dot(normal)+.014)
    strap_clearance.append((p,normal,across,clearance))
for j,(p,normal,across,clearance) in enumerate(strap_clearance):
    for step in (-4,-3,-2,-1,1,2,3,4):
        sample = strap_clearance[max(0,min(j+step,len(strap_clearance)-1))][3]
        clearance = max(clearance,sample*(1-abs(step)*.13))
    row = [p+normal*clearance+across*(side_sign*strap_width) for side_sign in (-1,1)]
    strap.append(row)
    strap_normals.update((tuple(border),normal) for border in row)
open_plate('Baldric | continuous shoulder loop',strap,lambda p:-strap_normals[tuple(p)]*.0045,
           leather,'Harness',uv=[(i,j/(len(strap)-1)) for j in range(len(strap)) for i in (0,1)],
           weights=chest_weights)
for index in (4*(len(rear)+len(over_shoulder)+1),len(strap)-9):
    rivet('Baldric | tack',sum(strap[index],V())*.5,FRONT,.006,rivet_mat,'Harness',
          'Chest' if index<len(strap)-12 else 'Hips')

def wraps(side, lower, end, start, finish, width, radius, turns):
    base, tip = world_joint(lower+'_'+side), world_joint(end+'_'+side)
    axis = (tip-base).normalized()
    u = axis.cross(FRONT).normalized()
    v = axis.cross(u)
    for k in range(turns):
        run = start+(finish-start)*k/(turns-1)
        rows, uv = [], []
        for i,t in enumerate(np.linspace(0,1,10)):
            wave = tau*(t+.34*k)
            radial = u*cos(wave)+v*sin(wave)
            r = radius*(1+.09*cos(wave))+.0015*(k%2)
            # Offset neighboring overlaps and alternate the band angle.
            weave = (.89 if k%2 else -.75)*(t-.5)+.17*sin(wave)
            p = base+axis*(run+width*weave)+radial*r
            rows.append([p-axis*width*.52,p+axis*width*.52])
            uv.extend(((t,0),(t,1)))
        open_plate(f'{lower} {side} | leather winding {k+1}',rows,
                   lambda p:-(p-base-axis*(p-base).dot(axis)).normalized()*.004,
                   leather,'Wraps',lower+'_'+side,uv=uv)
for side in ('L','R'):
    wraps(side,'LowerArm','Hand',.132,.217,.039,.039,4)
    shin = world_joint('LowerLeg_'+side)
    ankle = world_joint('Foot_'+side)
    down = (ankle-shin).normalized()
    forward = (FRONT-down*FRONT.dot(down)).normalized()
    side_axis = down.cross(forward).normalized()
    profiles = [(.068,.059,.054),(.095,.072,.064),(.151,.068,.061),
                (.249,.057,.050),(.361,.048,.042),(.440,.051,.046),(.504,.062,.056)]
    rows = []
    uv = []
    for j,(height,depth,width) in enumerate(profiles):
        row=[]
        for i,a in enumerate(np.linspace(-1.93,1.93,9)):
            ridge = .011*max(0,1-abs(a)*1.75)
            tip = (.031 if j==0 else -.020 if j==6 else .003)*abs(sin(a))
            row.append(shin+down*(height+tip)+forward*((depth+ridge+.007)*cos(a))+side_axis*((width+.007)*sin(a)))
            uv.append((i/8,j/6))
        rows.append(row)
    radial = lambda p:(p-shin-down*(p-shin).dot(down)).normalized()
    bone = 'LowerLeg_'+side
    open_plate(f'Greave {side} | raised ridge and fitted iron shell',rows,lambda p:radial(p)*-.0045,
               iron,'Greaves',bone,uv=uv)
    for name,row in (('upper',rows[0]),('ankle',rows[-1])):
        lip = .010 if name=='upper' else -.010
        rolled = [[p+radial(p)*.004+down*step for p in row] for step in (0,lip)]
        open_plate(f'Greave {side} | {name} rolled border',rolled,lambda p:radial(p)*-.003,
                   edge,'Greaves',bone)
    for h,depth,width in ((.165,.060,.058),(.403,.047,.045)):
        band = [[shin+down*(h+shift)+forward*((depth+.012)*cos(a))+side_axis*((width+.008)*sin(a))
                 for a in np.linspace(1.52,4.76,9)] for shift in (-.012,.012)]
        open_plate(f'Greave {side} | fitted rear strap',band,lambda p:radial(p)*-.0035,
                   leather,'Greaves',bone)
        for a in (-1.26,1.26):
            p=shin+down*h+forward*((depth+.007)*cos(a))+side_axis*((width+.009)*sin(a))
            rivet(f'Greave {side} | strap rivet',p,radial(p),.006,rivet_mat,'Greaves',bone)

# Separate props with pivots at the hand grip. The sword uses local +Z to its
# tip. The shield uses local +Y for its strike face and +Z for its grip.
def mount(name,bone,origin,x,y,z):
    ob = bpy.data.objects.new(name,None)
    arms.objects.link(ob)
    ob.empty_display_size = .06
    ob.parent=rig; ob.parent_type='BONE'; ob.parent_bone=bone
    bpy.context.view_layer.update()
    ob.matrix_world = Matrix((x,y,z)).transposed().to_4x4()
    ob.matrix_world.translation = origin
    # Assignment to the matrix's translation copy is not an object setter.
    matrix = ob.matrix_world.copy()
    matrix.translation = origin
    ob.matrix_world = matrix
    bpy.context.view_layer.update()
    return ob

flat = V((.43,-1,0))
flat = (flat-sword_axis*flat.dot(sword_axis)).normalized()
sword = mount('SwordSocket','Hand_R',sword_grip,flat.cross(sword_axis),flat,sword_axis)
section = [
    (.063,.032,.011),(.095,.042,.012),(.218,.044,.012),(.241,.044,.0115),
    (.248,.043,.0115),(.260,.043,.0115),(.390,.042,.0108),(.462,.040,.0103),
    (.473,.040,.0103),(.484,.040,.0103),(.595,.036,.009),(.654,.033,.0082),
    (.663,.033,.0082),(.673,.032,.008),(.746,.024,.0069),(.810,.0125,.0039),(.864,.0006,.0005),
]
blade_rows = []
blade_uv = []
for i,(z,w,d) in enumerate(section):
    # The ridge stays continuous through the nicks filed out of the edges.
    left = w
    right = {4:.031,8:.028,12:.022}.get(i,w)
    profile = [(-left,0),(-left*.61,d*.78),(0,d),(right*.63,d*.78),(right,0),
               (right*.61,-d*.80),(0,-d),(-left*.63,-d*.78)]
    blade_rows.append([V((x,y,z)) for x,y in profile])
    blade_uv.extend((.13+(k%4)*.20,z*1.95) for k in range(8))
blade_faces = grid(blade_rows,True,True)
indices = [int(i%8 in (0,3,4,7)) for i in range(len(blade_faces))]
mesh('Sword | chipped diamond-section blade',[x for r in blade_rows for x in r],blade_faces,
     [blade_mat,edge],'Sword',parent=sword,uv=blade_uv,face_mats=indices)
tube('Sword | forged flared guard',
     [V((x,0,z)) for x,z in [(-.100,.057),(-.089,.059),(-.052,.062),(0,.063),(.053,.061),(.085,.060),(.097,.057)]],
     [.013,.011,.0095,.012,.010,.012,.013],iron,'Sword',parent=sword,sides=6)
tube('Sword | tapered leather grip',[V((0,0,z)) for z in (-.068,-.047,.018,.057)],
     [.016,.016,.018,.016],leather,'Sword',parent=sword,sides=10)
grip_bound = [V((.0168*cos(tau*t),.0168*sin(tau*t),-.063+.11*t/6)) for t in np.linspace(0,6,30)]
tube('Sword | visible binding overlap',grip_bound,.0017,liner,'Sword',parent=sword,sides=3)
pommel_rows = axial_rows(V((0,0,0)),UP,V((1,0,0)),V((0,1,0)),
                        [(-.096,.017,.014),(-.089,.027,.020),(-.074,.028,.023),(-.060,.018,.015)],9)
shell('Sword | peened wheel pommel',pommel_rows,iron,'Sword',parent=sword,cap=True)
rivet('Sword | peen',V((0,-.019,-.079)),FRONT,.007,rivet_mat,'Sword',parent=sword)

normal = V((.69,-.712,.105))
normal = (normal-shield_axis*normal.dot(shield_axis)).normalized()
shield = mount('ShieldSocket','Hand_L',shield_grip,normal.cross(shield_axis),normal,shield_axis)
offset = V((0,.106,-.048))
R = .49
rim_sides = 28
angles = [tau*k/rim_sides for k in range(rim_sides)]
boss_angles = [tau*k/16 for k in range(16)]
damage = {2:.015,3:.018,12:.009,18:.018,19:.031,20:.009,26:.014}
def shield_row(r, depth, damaged=False, stations=angles):
    return [offset+V(((r-(damage.get(i,0) if damaged else 0))*cos(t),
                      depth+.004*cos(3*t)*r/R,
                      (r-(damage.get(i,0) if damaged else 0))*sin(t))) for i,t in enumerate(stations)]
def shield_uv(rows):
    return [(.50+(p.x-offset.x)*.91,.50+(p.z-offset.z)*.91) for row in rows for p in row]
disk = [shield_row(r,d,r>.46) for r,d in [(.045,.071),(.176,.065),(.325,.036),(.474,.004),(.475,-.037),(.049,.014)]]
shield_faces = grid(disk,True,True)
disk_material = [0 if i<rim_sides*3 or i==len(shield_faces)-2 else 1 for i in range(len(shield_faces))]
mesh('Shield | convex iron-faced oak body',[p for row in disk for p in row],shield_faces,
     [dark_iron,shield_wood],'Shield',parent=shield,uv=shield_uv(disk),face_mats=disk_material)
rim_profile = [(.452,.009),(.466,.023),(.490,.008),(.488,-.029),(.475,-.044),(.454,-.033)]
rim = [shield_row(r,d,True) for r,d in rim_profile]
rim_faces = grid(rim,True)
last = (len(rim)-1)*rim_sides
rim_faces.extend((last+i,last+(i+1)%rim_sides,(i+1)%rim_sides,i) for i in range(rim_sides))
mesh('Shield | dented wraparound rim',[p for row in rim for p in row],rim_faces,
     [edge,iron],'Shield',parent=shield,uv=shield_uv(rim),
     face_mats=[int(i%rim_sides in (1,2,4,5,6,8,9,11,14,15,17,19,20,22,25,27)) for i in range(len(rim_faces))])
boss = [shield_row(r,d,stations=boss_angles) for r,d in [(.137,.073),(.151,.078),(.151,.089),(.112,.102),
                                   (.095,.128),(.063,.166),(.025,.179),(.009,.184)]]
shell('Shield | raised faceted umbo',boss[0:3],edge,'Shield',parent=shield,cap=False,uv=shield_uv(boss[:3]))
shell('Shield | raised forged boss',boss[2:],iron,'Shield',parent=shield,cap=True,uv=shield_uv(boss[2:]))
for i in range(12):
    theta = tau*(i+.35)/12
    p = offset+V((.434*cos(theta),.034,.434*sin(theta)))
    rivet('Shield | rim nail',p,V((.12*cos(theta),.98,.12*sin(theta))).normalized(),.010,rivet_mat,'Shield',parent=shield)
for theta in np.linspace(0,tau,8,endpoint=False):
    p = offset+V((.120*cos(theta),.092,.120*sin(theta)))
    rivet('Shield | boss nail',p,V((0,1,0)),.009,rivet_mat,'Shield',parent=shield)
def rear_depth(x,z):
    radial = sqrt(x*x+z*z)
    return .014-.051*max(0,radial-.049)/.426

for z in (-.27,.27):
    half = sqrt(.427**2-z*z)
    tube('Shield | back crossbar',[offset+V((x,rear_depth(x,z)-.009,z))
                                   for x in np.linspace(-half,half,5)],.017,wood,'Shield',parent=shield,sides=5)
for sign in (-1,1):
    tube('Shield | forged handle bracket',
         [V((0,.112,sign*.124)), V((0,.045,sign*.109)), V((0,.014,sign*.085)),V((0,0,sign*.058))],
         [.020,.015,.009,.009],iron,'Shield',parent=shield,sides=7)
tube('Shield | leather covered center grip',[V((0,0,-.071)),V((0,-.004,-.048)),
     V((0,-.005,.046)),V((0,0,.071))],[.015,.017,.017,.015],leather,'Shield',parent=shield)
# Scale the disk, rim and boss about their common centre. Keep hand fittings
# at their authored size, since the grip still has to fit the same fingers.
shield_ratio = SHIELD_DIAMETER/(2*R)
for part in categories['Shield']:
    if 'handle' in part.name or 'grip' in part.name:
        continue
    for vertex in part.data.vertices:
        vertex.co.x *= shield_ratio
        vertex.co.y = offset.y+(vertex.co.y-offset.y)*.84
        vertex.co.z = offset.z+(vertex.co.z-offset.z)*shield_ratio
    part.data.update()

def pose_action(name):
    snapshot = {bone.name:(bone.location.copy(),bone.rotation_quaternion.copy()) for bone in rig.pose.bones}
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    rig.animation_data_create().action = action
    for key,(location,rotation) in snapshot.items():
        bone = rig.pose.bones[key]
        bone.location = location
        bone.rotation_quaternion = rotation
        for frame in (1,2):
            bone.keyframe_insert('rotation_quaternion',frame=frame,group=key)
            if key == 'Hips':
                bone.keyframe_insert('location',frame=frame,group=key)
    scene.frame_set(1)
    bpy.context.view_layer.update()
    return action

def mount_rotation(y,z):
    direction = (y-z*y.dot(z)).normalized()
    return Matrix((direction.cross(z),direction,z)).transposed().to_quaternion()

reference_pose = pose_action('Warden_Reference_Pose')
def relative_mount(socket,bone):
    return (rig.matrix_world@rig.pose.bones[bone].matrix).to_quaternion().inverted() @ socket.matrix_world.to_quaternion()
shield_in_hand = relative_mount(shield,'Hand_L')
sword_in_hand = relative_mount(sword,'Hand_R')
# Raise the shield ahead of the body while the sword sits outside the right
# shoulder. Turn the forearms; keep the authored closure around both grips.
aim('LowerArm_L',(.08,-.98,.22))
aim('LowerArm_R',(-.39,-.82,.41))
orient('Hand_L',mount_rotation(FRONT,V((-.095,0,1)).normalized()) @ shield_in_hand.inverted())
orient('Hand_R',mount_rotation(V((.60,-1,.05)),V((-.53,-.27,.804)).normalized()) @ sword_in_hand.inverted())
orient('Head',Matrix.Rotation(radians(-7),3,'Z').to_quaternion() @ rig.data.bones['Head'].matrix_local.to_quaternion())
guard_pose = pose_action('Warden_Guard_Pose')
scene.frame_start,scene.frame_end=1,2
rig.animation_data.action=reference_pose
rig.animation_data.action_slot=reference_pose.slots[0]
scene.frame_set(1)
bpy.context.view_layer.update()
def collapse_mesh(obj, ratio):
    modifier = obj.modifiers.new('Game mesh reduction','DECIMATE')
    modifier.decimate_type = 'COLLAPSE'
    modifier.ratio = ratio
    modifier.use_collapse_triangulate = True
    # Reduce the bind mesh before the armature so both exported poses use
    # the same topology and interpolated skin weights.
    with bpy.context.temp_override(object=obj,active_object=obj):
        if len(obj.modifiers)>1:
            bpy.ops.object.modifier_move_to_index(modifier=modifier.name,index=0)
        bpy.ops.object.modifier_apply(modifier=modifier.name)

def reduce_skeleton():
    # Allocate a separate budget to each connected anatomical piece. On
    # the joined mesh an aggressive reduction can spend the entire budget
    # on a few ribs while flattening the other bones.
    ratios = {
        'Chest':.30,'Spine':.30,'Hips':.13,'Shoulder':.46,'Neck':.47,
        'UpperArm':.51,'LowerArm':.43,'UpperLeg':.51,'LowerLeg':.17,
        'Foot':.35,'Toe':.35,'Toes':.35,
    }
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    bpy.context.view_layer.objects.active=body
    source_objects=set(bpy.context.scene.objects)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.separate(type='LOOSE')
    bpy.ops.object.mode_set(mode='OBJECT')
    pieces=[body]+sorted(set(bpy.context.scene.objects)-source_objects,key=lambda obj:obj.name)
    assert len(pieces)>1
    for part in pieces:
        if len(part.data.polygons)<8:
            continue
        parts=Counter()
        for vertex in part.data.vertices:
            group=max(vertex.groups,key=lambda group:group.weight,default=None)
            if group is not None:
                label=part.vertex_groups[group.group].name.removesuffix('_L').removesuffix('_R')
                parts[label]+=1
        if parts:
            label=parts.most_common(1)[0][0]
            if label in ratios:
                collapse_mesh(part,ratios[label])
    bpy.ops.object.select_all(action='DESELECT')
    for part in pieces:
        part.select_set(True)
    bpy.context.view_layer.objects.active=body
    bpy.ops.object.join()
    assert bpy.context.object==body and body.modifiers[0].type=='ARMATURE'

reduce_skeleton()

for obj in categories['Textiles']:
    collapse_mesh(obj,.386)
for obj in categories['Harness']:
    if obj.name.startswith('Waist belt | pierced'):
        collapse_mesh(obj,.44)
    if obj.name.startswith('Baldric | continuous'):
        collapse_mesh(obj,.38)
for obj in categories['Greaves']:
    if 'rivet' not in obj.name:
        collapse_mesh(obj,.60)
for obj in categories['Shoulder']:
    if 'rivet' not in obj.name:
        collapse_mesh(obj,.77)
for obj in categories['Helmet']:
    if 'rolled brim' in obj.name:
        collapse_mesh(obj,.76)

bpy.context.view_layer.update()
apply_cuirass_steel(assets)
apply_armor_chips(assets)

for ob in (*assets,body):
    ob.data.calc_loop_triangles()


numbers = {group:sum(len(ob.data.loop_triangles) for ob in objects) for group,objects in categories.items()}
def points_in_socket(group, socket):
    return [socket.matrix_world.inverted() @ obj.matrix_world @ vertex.co
            for obj in categories[group] for vertex in obj.data.vertices]
shield_points = points_in_socket('Shield',shield)
sword_points = points_in_socket('Sword',sword)
numbers['Skeleton'] = len(body.data.loop_triangles)
print('TRIANGLE_BUDGET',sum(numbers.values()),numbers,flush=True)
assert sum(numbers.values()) <= TRIANGLE_LIMIT, numbers
helmet_points = [head_transform.inverted() @ ob.matrix_world @ vertex.co
                 for ob in categories['Helmet'] for vertex in ob.data.vertices]
def extent(points,axis):
    return max(p[axis] for p in points)-min(p[axis] for p in points)
dimensions = {'shield_diameter_m':extent(shield_points,0),'sword_length_m':extent(sword_points,2),
              'helmet_width_m':extent(helmet_points,0),'helmet_depth_m':extent(helmet_points,1),
              'helmet_height_m':extent(helmet_points,2)}
assert abs(dimensions['shield_diameter_m']-SHIELD_DIAMETER)<.002
assert abs(dimensions['sword_length_m']-SWORD_LENGTH)<.002

# Render from the right-front like the art, then expose the full shield face
# and the functional back mount in the alternate views.
camera = scene.camera
camera.data.type='ORTHO'
camera.data.clip_end=40
scene.render.engine='BLENDER_EEVEE'
if hasattr(scene,'eevee') and hasattr(scene.eevee,'taa_render_samples'):
    scene.eevee.taa_render_samples=28
scene.render.resolution_x,scene.render.resolution_y=720,1000
scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.view_settings.view_transform='AgX'
scene.view_settings.look='AgX - Medium High Contrast'
scene.view_settings.exposure=-.18
world=bpy.data.worlds.new('Warm crypt studio')
world.use_nodes=True
world.node_tree.nodes.get('Background').inputs['Color'].default_value=(.150,.109,.083,1)
world.node_tree.nodes.get('Background').inputs['Strength'].default_value=.55
scene.world=world
floor_mat=material('Warm stone studio',(.115,.086,.066),.94)
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.003))
ground=bpy.context.object
ground.name='Studio floor'
ground.data.materials.append(floor_mat)
# Put the curve at a low enough angle to fill the background without a
# hard floor-to-wall seam in either of the two front views.
cyclorama_rows = [[V((x,1.18+1.42*sin(t),-.003+1.42*(1-cos(t)))) for x in (-8,8)]
                  for t in np.linspace(.002,pi/2,20)]
cyclorama_rows.append([V((x,2.60,6)) for x in (-8,8)])
cyclorama = bpy.data.meshes.new('Studio backdrop')
cyclorama.from_pydata([p for row in cyclorama_rows for p in row],[],grid(cyclorama_rows,wrap=False))
for face in cyclorama.polygons:
    face.use_smooth=True
cyclorama.materials.append(floor_mat)
backdrop=bpy.data.objects.new('Studio backdrop',cyclorama)
scene.collection.objects.link(backdrop)
for name,location,power,size,color in [
    ('Key',(-2.6,-3.2,4.45),760,2.45,(1,.79,.59)),
    ('Fill',(2.6,-1.5,2.4),170,3.5,(.83,.87,1)),
    ('Rim',(1.1,2.1,3.6),395,2.7,(1,.72,.49)),
]:
    light=scene.objects[name]
    light.location=location
    light.data.energy=power
    light.data.size=size
    light.data.color=color
    light.rotation_euler=(V((0,0,1))-light.location).to_track_quat('-Z','Y').to_euler()
def view(filename, offset, look, scale):
    backdrop.hide_render = offset[1] > 0
    camera.location=V(look)+V(offset).normalized()*6
    camera.rotation_euler=(V(look)-camera.location).to_track_quat('-Z','Y').to_euler()
    camera.data.ortho_scale=scale
    if filename:
        scene.render.filepath=str(PROOF/filename)
        bpy.ops.render.render(write_still=True)
view('CryptWarden.png',(-.37,-1,.077),(.025,0,.965),2.14)
view('Warden-Waist.png',(-.37,-1,.077),(-.082,0,1.027),.91)
view('Warden-Helmet-Shoulder.png',(-.37,-1,.077),(-.12,0,1.63),.75)
view('Warden-Baldric-Rear.png',(-.24,1,.17),(-.035,0,1.36),.83)
view('Sword-Grip.png',(-.37,-1,.10),sword.matrix_world.translation,.34)
view('Shield-Face.png',(.47,-1,.11),(.02,0,1.01),2.35)
view('Shield-Back.png',(-.20,1,.11),(.056,0,1.01),2.43)
rig.animation_data.action=guard_pose
rig.animation_data.action_slot=guard_pose.slots[0]
scene.frame_set(1)
view('Warden-Guard.png',(-.36,-1,.12),(-.045,-.04,1.07),2.44)
view('Sword-Grip-Guard.png',(-.54,-1,.13),sword.matrix_world.translation,.35)
rig.animation_data.action=reference_pose
rig.animation_data.action_slot=reference_pose.slots[0]
scene.frame_set(1)
view(None,(-.37,-1,.077),(.025,0,.965),2.14)
bpy.context.view_layer.update()
graph=bpy.context.evaluated_depsgraph_get()
def project(objects):
    pixels=[]
    for obj in objects:
        ev=obj.evaluated_get(graph)
        for vertex in ev.data.vertices:
            uv=world_to_camera_view(scene,camera,ev.matrix_world@vertex.co)
            pixels.append((uv.x*scene.render.resolution_x,(1-uv.y)*scene.render.resolution_y))
    return pixels
figure = project([body])
entire = project(assets)
projection = {'top_y':min(p[1] for p in project(categories['Helmet'])),
              'sole_y':max(p[1] for p in figure),
              'left_x':min(p[0] for p in entire),'right_x':max(p[0] for p in entire)}

bpy.ops.object.select_all(action='DESELECT')
for ob in (*assets,rig,sword,shield):
    ob.select_set(True)
bpy.context.view_layer.objects.active=rig
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'CryptWarden.blend'))
(PROOF/'measurements.json').write_text(json.dumps({'gear_dimensions':dimensions,'triangles':numbers,
                                                'triangle_limit':TRIANGLE_LIMIT,
                                                'bone_count':len(rig.data.bones),'takes':sorted(a.name for a in bpy.data.actions),
                                                'presentation_projection_pixels':projection},
                                               indent=2)+'\n', encoding='utf-8')
