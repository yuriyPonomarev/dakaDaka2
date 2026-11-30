"""Build the Ashen Warden source model and baked animation takes in Blender."""
import json
from math import cos, pi, radians, sin, sqrt
from pathlib import Path
import sys

import bpy
from mathutils import Euler, Vector

output, export = map(Path, sys.argv[sys.argv.index("--") + 1:])
output.mkdir(parents=True, exist_ok=True)
export.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = "METRIC"
scene.render.fps = 60

def p(x, forward, z):
    return Vector((x, -forward, z))

def material(name, color, metallic=0.0, roughness=0.72):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1.0)
    mat.use_nodes = True
    node = mat.node_tree.nodes.get("Principled BSDF")
    node.inputs["Base Color"].default_value = mat.diffuse_color
    node.inputs["Metallic"].default_value = metallic
    node.inputs["Roughness"].default_value = roughness
    return mat

bone = material("AgedBone", (0.53, 0.495, 0.415))
edge = material("ForgedIron", (0.22, 0.24, 0.24), 0.64, 0.48)
steel = material("BlackenedSteel", (0.085, 0.10, 0.12), 0.52, 0.66)
brass = material("TarnishedBrass", (0.35, 0.20, 0.085), 0.48, 0.56)
cloth = material("OxideRed", (0.22, 0.032, 0.024))
leather = material("Hide", (0.10, 0.052, 0.029))
void = material("EyeSocket", (0.021, 0.015, 0.012))
materials = (bone, edge, steel, brass, cloth, leather, void)
vertices, faces, assignments, owners = [], [], [], []

def piece(points, polygons, owner, mat):
    start = len(vertices)
    offset = p(0, .080, 0) if owner == "ShieldSocket" else Vector()
    vertices.extend(point + offset for point in points)
    owners.extend([owner] * len(points))
    faces.extend(tuple(start + i for i in face) for face in polygons)
    assignments.extend([materials.index(mat)] * len(polygons))

def loft(start, end, sections, owner, mat, sides=8):
    axis = (end - start).normalized()
    across = axis.cross(Vector((0, 1, 0)))
    if across.length < 0.01:
        across = axis.cross(Vector((1, 0, 0)))
    across.normalize()
    depth = axis.cross(across)
    points = []
    for t, width, thickness in sections:
        center = start.lerp(end, t)
        for side in range(sides):
            angle = 2 * pi * side / sides + pi / sides
            points.append(center + across * (width * cos(angle)) + depth * (thickness * sin(angle)))
    polygons = [tuple(reversed(range(sides)))]
    for level in range(len(sections) - 1):
        base = level * sides
        for side in range(sides):
            nxt = (side + 1) % sides
            polygons.append((base + side, base + nxt, base + sides + nxt, base + sides + side))
    polygons.append(tuple((len(sections) - 1) * sides + i for i in range(sides)))
    piece(points, polygons, owner, mat)

def ellipsoid(center, width, depth, height, owner, mat, sides=8):
    loft(center - p(0, 0, height), center + p(0, 0, height),
         [(0, width * .39, depth * .42), (.25, width * .86, depth * .87),
          (.52, width, depth), (.79, width * .83, depth * .87),
          (1, width * .38, depth * .44)], owner, mat, sides)

def plate(outline, thickness, owner, mat):
    a = [p(*item) for item in outline]
    b = [point - p(0, thickness, 0) for point in a]
    count = len(a)
    center = sum(a, Vector()) / count + p(0, thickness * .24, 0)
    polygons = [(i, (i + 1) % count, 2 * count) for i in range(count)]
    polygons.extend((i, count + i, count + (i + 1) % count, (i + 1) % count) for i in range(count))
    polygons.append(tuple(reversed(range(count, count * 2))))
    piece(a + b + [center], polygons, owner, mat)

rig_data = bpy.data.armatures.new("WardenSkeleton")
rig = bpy.data.objects.new("WardenRig", rig_data)
scene.collection.objects.link(rig)
rig.show_in_front = True
bpy.context.view_layer.objects.active = rig
rig.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
rest = {}

def add_bone(name, head, tail, parent=None, deform=True):
    link = rig_data.edit_bones.new(name)
    link.head, link.tail = head, tail
    if parent:
        link.parent = rig_data.edit_bones[parent]
    link.use_deform = deform
    rest[name] = (head.copy(), tail.copy())

add_bone("Root", p(0, 0, 0), p(0, 0, .12), deform=False)
add_bone("Hips", p(0, 0, .96), p(0, 0, 1.12), "Root")
add_bone("Spine", p(0, 0, 1.12), p(0, .012, 1.35), "Hips")
add_bone("Chest", p(0, .012, 1.35), p(0, .022, 1.58), "Spine")
add_bone("Neck", p(0, .022, 1.58), p(0, .025, 1.69), "Chest")
add_bone("Head", p(0, .025, 1.69), p(0, .02, 1.88), "Neck")
for side, sign in (("R", 1), ("L", -1)):
    add_bone("Shoulder" + side, p(sign * .075, .014, 1.54), p(sign * .235, .004, 1.53), "Chest")
    add_bone("UpperArm" + side, p(sign * .235, .004, 1.53), p(sign * .545, .004, 1.53), "Shoulder" + side)
    add_bone("LowerArm" + side, p(sign * .545, .004, 1.53), p(sign * .807, .004, 1.53), "UpperArm" + side)
    add_bone("Hand" + side, p(sign * .807, .004, 1.53), p(sign * .937, .004, 1.53), "LowerArm" + side)
    add_bone("Thigh" + side, p(sign * .108, 0, .965), p(sign * .139, .025, .52), "Hips")
    add_bone("Shin" + side, p(sign * .139, .025, .52), p(sign * .14, -.028, .105), "Thigh" + side)
    add_bone("Foot" + side, p(sign * .14, -.028, .105), p(sign * .14, .158, .044), "Shin" + side)
    add_bone("Toe" + side, p(sign * .14, .158, .044), p(sign * .14, .21, .044), "Foot" + side)
add_bone("MaulGrip", p(.862, .004, 1.53), p(.862, .004, 1.68), "HandR")
add_bone("MaulTip", p(.862, .004, 2.30), p(.862, .004, 2.34), "MaulGrip")
add_bone("ShieldSocket", p(-.807, .004, 1.53), p(-.807, .004, 1.67), "HandL")
bpy.ops.object.mode_set(mode="OBJECT")

def bone_tube(samples, owner, sides=5):
    """Closed faceted shaft with a continuous silhouette through its joints."""
    points = []
    for index, (center, width, thickness) in enumerate(samples):
        tangent = (samples[min(len(samples) - 1, index + 1)][0] - samples[max(0, index - 1)][0]).normalized()
        guide = Vector((0, 0, 1))
        if abs(tangent.dot(guide)) > .85:
            guide = Vector((0, 1, 0))
        across = tangent.cross(guide).normalized()
        up = across.cross(tangent).normalized()
        for side in range(sides):
            angle = 2 * pi * (side + .5) / sides
            points.append(center + across * (width * cos(angle)) + up * (thickness * sin(angle)))
    polygons = [tuple(reversed(range(sides)))]
    for base in range(0, len(points) - sides, sides):
        polygons.extend((base + i, base + (i + 1) % sides, base + sides + (i + 1) % sides, base + sides + i)
                        for i in range(sides))
    polygons.append(tuple(range(len(points) - sides, len(points))))
    piece(points, polygons, owner, bone)

def articulated_bone(start, end, head_width, shaft_width, joint_width, owner, sides=6):
    loft(start, end, [(0, head_width*.75, head_width*.73), (.13, head_width, head_width*.81),
          (.32, shaft_width, shaft_width*.84), (.70, shaft_width*.9, shaft_width*.79),
          (.92, joint_width, joint_width*.77), (1, joint_width*.76, joint_width*.54)], owner, bone, sides)

def small_bone(start, end, width, owner, sides=5):
    loft(start, end, [(0,width,width*.76),(.44,width*.69,width*.61),(1,width*.82,width*.70)], owner, bone, sides)

# Cervical, thoracic and lumbar bodies follow the curves of the standing column.
thoracic = [1.523 - .029*i for i in range(12)]
for region, levels in (("neck", [1.662 - i*.017 for i in range(7)]),
                       ("thorax", thoracic), ("lumbar", [1.175 - i*.035 for i in range(5)])):
    for index, z in enumerate(levels):
        if region == "neck":
            f, w, h, owner = -.018 + .023*cos(index*pi/9), .026 + .0006*index, .008, "Neck"
        elif region == "thorax":
            f, w, h = -.048 - .026*sin(pi*index/12), .030 + .0008*index, .014
            owner = "Chest" if z >= 1.345 else "Spine"
        else:
            f, w, h, owner = -.044 + .014*sin(index*.64), .042 + .0016*index, .016, "Spine"
        loft(p(0,f,z-h),p(0,f,z+h),[(0,w*.86,w*.68),(.46,w,w*.75),(1,w*.87,w*.69)],owner,bone,6)
        spine_end = p(0,f-(.042 if region == "neck" else .057),z-h*.50)
        small_bone(p(0,f-.012,z),spine_end,w*.32,owner,4)

# The first seven pairs reach the sternum, pairs 8–10 turn up into the costal arch, and 11–12 float.
rib_widths = (.111,.139,.157,.174,.184,.190,.192,.189,.181,.166,.125,.091)
rib_front = (.088,.096,.107,.118,.125,.127,.126,.118,.106,.092,.019,-.018)
sternal_levels = (1.496,1.456,1.421,1.381,1.343,1.305,1.273)
for i, (z,w,f) in enumerate(zip(thoracic,rib_widths,rib_front)):
    owner = "Chest" if i < 7 else "Spine"
    for sign in (-1,1):
        def xy(x, fwd, height):
            return p(x*sign,fwd,height)
        end_z = sternal_levels[i] if i < 7 else 1.279 + (i-7)*.009
        if i < 10:
            end_x = .023 if i < 7 else .038 + (i-7)*.021
            curve = [xy(.022,-.066,z),xy(w*.59,-.097,z-.020),xy(w*.95,-.060,z-.043),
                     xy(w,.006,z-.062),xy(w*.77,f*.79,z-.079),xy(w*.45,f,z-.069),xy(end_x,.114-.022*(end_z-1.264)/.261 if i < 7 else f,end_z)]
        else:
            curve = [xy(.024,-.052,z),xy(w*.60,-.087,z-.019),xy(w,-.045,z-.039),xy(w*.88,f,z-.052)]
        widths = [.010,.011,.009,.008,.007,.006,.005] if i < 10 else [.009,.008,.006,.004]
        bone_tube([(point,width,width*.67) for point,width in zip(curve,widths)],owner,5)
loft(p(0,.114,1.264),p(0,.092,1.525),
     [(0,.009,.010),(.14,.019,.012),(.72,.022,.014),(.86,.032,.017),(1,.028,.014)],"Chest",bone,7)

# Pelvic ring. The ischiopubic rami leave two real obturator windows.
loft(p(0,-.073,.928),p(0,-.051,1.114),
     [(0,.014,.016),(.19,.030,.025),(.59,.059,.029),(1,.047,.030)],"Hips",bone,8)
for sign in (-1,1):
    def pelvic(x,f,z):
        return p(sign*x,f,z)
    loft(pelvic(.109,-.019,.963),pelvic(.129,-.035,1.111),
         [(0,.029,.034),(.32,.044,.043),(.64,.058,.058),(.86,.055,.049),(1,.040,.042)],"Hips",bone,8)
    bone_tube([(pelvic(x,f,z),w,t) for x,f,z,w,t in
               ((.12,.017,1.015,.024,.026),(.095,.063,1.006,.018,.018),(.051,.084,.986,.018,.018),(.013,.080,.973,.014,.017))],"Hips",6)
    bone_tube([(pelvic(x,f,z),w,t) for x,f,z,w,t in
               ((.118,.013,.975,.025,.021),(.109,.021,.909,.021,.020),(.065,.058,.905,.016,.016),(.017,.077,.948,.014,.017))],"Hips",6)
    bone_tube([(pelvic(x,f,z),w,t) for x,f,z,w,t in
               ((.025,.073,1.52,.013,.011),(.083,.069,1.54,.016,.012),(.154,.036,1.547,.014,.012),(.225,.004,1.538,.012,.010))],"Chest",6)
    plate([(sign*.055,-.079,1.488),(sign*.133,-.100,1.531),(sign*.211,-.060,1.527),
           (sign*.173,-.101,1.449),(sign*.090,-.102,1.359)],.012,"Chest",bone)
    bone_tube([(pelvic(x,f,z),w,t) for x,f,z,w,t in
               ((.069,-.095,1.474,.013,.008),(.132,-.111,1.480,.014,.010),(.206,-.048,1.531,.014,.011))],"Chest")

# Keep cloth and fittings close to the pelvic girdle and leave the rib silhouettes exposed.
loft(p(0,-.006,.996),p(0,-.006,1.032),[(0,.163,.094),(.2,.175,.109),(.82,.175,.109),(1,.166,.101)],"Hips",leather,10)
plate([(-.035,.107,1.030),(.033,.109,1.030),(.031,.114,.999),(-.031,.113,.999)],.010,"Hips",brass)
plate([(-.095,.106,1.004),(.072,.110,1.005),(.058,.128,.833),(.019,.134,.861),
       (-.016,.132,.813),(-.048,.132,.858),(-.085,.120,.846)],.014,"Hips",cloth)
plate([(-.067,-.112,1.005),(.071,-.110,1.006),(.083,-.117,.917),(.030,-.121,.884),(-.071,-.116,.908)],.011,"Hips",cloth)
plate([(-.162,.071,1.548),(-.133,.086,1.550),(.066,.125,1.31),(.039,.130,1.316)],.013,"Chest",leather)
plate([(-.064,.123,1.48),(.043,.131,1.46),(.068,.142,1.407),(.019,.150,1.375),(-.069,.143,1.399)],.014,"Chest",steel)
for x in (-.052,.042):
    ellipsoid(p(x,.149,1.426),.008,.007,.008,"Chest",brass,5)

# The occipital base rests on the atlas below the cranial vault.
loft(p(0,-.017,1.663),p(0,-.043,1.799),
     [(0,.022,.021),(.15,.032,.031),(.44,.042,.043),(.73,.061,.063),(1,.067,.074)],"Head",bone,10)

# Set the brain case back from the facial plane. Each orbit is a concave mesh with a recessed floor.
loft(p(0,-.030,1.778),p(0,-.020,1.915),
     [(0,.053,.068),(.16,.069,.085),(.36,.080,.096),(.57,.083,.098),(.80,.071,.078),(1,.035,.043)],
     "Head",bone,14)
for sign in (-1,1):
    orbital_outline = [( .014,.089,1.796),(.027,.099,1.821),(.053,.095,1.824),(.075,.074,1.806),
                       (.078,.080,1.781),(.061,.089,1.765),(.037,.103,1.766),(.019,.101,1.774)]
    outer = [p(sign*x,f,z) for x,f,z in orbital_outline]
    center_x, center_z = sign*.044, 1.795
    rim = [p(center_x+(sign*x-center_x)*.72,f+.005,center_z+(z-center_z)*.67) for x,f,z in orbital_outline]
    depth = [p(center_x+(sign*x-center_x)*.44,f-.042,center_z+(z-center_z)*.39) for x,f,z in orbital_outline]
    back = [point + p(0,-.049,0) for point in outer]
    points = outer+rim+depth+back
    size = len(outer)
    polygons = []
    for front, rear in ((0,1),(1,2),(3,0)):
        for index in range(size):
            n = (index+1)%size
            polygons.append((front*size+index,front*size+n,rear*size+n,rear*size+index))
    polygons.extend((tuple(range(3*size,4*size)),tuple(reversed(range(2*size,3*size)))))
    piece(points,polygons,"Head",bone)
    assignments[-1] = materials.index(void)
    bone_tube([(p(sign*x,f,z),w,t) for x,f,z,w,t in
               ((.071,.074,1.782,.014,.014),(.078,.042,1.768,.011,.010),(.072,.004,1.763,.009,.009))],"Head",6)
    bone_tube([(p(sign*x,f,z),w,t) for x,f,z,w,t in
               ((.064,.007,1.767,.015,.012),(.059,.025,1.721,.014,.013),(.047,.061,1.682,.015,.012),
                (.026,.092,1.675,.018,.012),(.010,.101,1.677,.015,.012))],"Head",7)
    bone_tube([(p(sign*x,f,z),w,t) for x,f,z,w,t in
               ((.060,.083,1.767,.015,.014),(.042,.093,1.743,.018,.016),(.023,.103,1.724,.018,.012),
                (.007,.114,1.716,.013,.012))],"Head",6)
    small_bone(p(sign*.019,.094,1.794),p(sign*.014,.117,1.763),.010,"Head",5)
plate([(0,.106,1.778),(.016,.101,1.738),(.001,.104,1.732),(-.016,.101,1.738)],.006,"Head",void)
for lower in (False,True):
    for index in range(-4,5):
        x = index*.0094
        f = (.121 if not lower else .107) - .0013*abs(index)**1.5
        z = (1.711 if not lower else 1.693) + abs(index)*.0007
        loft(p(x,f,z-.006),p(x,f,z+.006),
             [(0,.0041,.0053),(.3,.0051,.0064),(1,.0048,.0056)],"Head",bone,5)

# Low steel cap with a narrow rolled rim and exposed facial landmarks.
loft(p(0,-.020,1.822),p(0,-.025,1.948),
     [(0,.088,.111),(.18,.093,.115),(.46,.085,.103),(.76,.059,.074),(1,.024,.028)],
     "Head",steel,14)
loft(p(0,-.014,1.823),p(0,-.014,1.840),
     [(0,.092,.115),(.31,.097,.119),(1,.091,.116)],"Head",edge,14)
plate([(-.013,.097,1.882),(.013,.097,1.882),(.013,.109,1.832),(.011,.119,1.801),
       (.005,.119,1.786),(-.005,.119,1.786),(-.012,.113,1.819)],.012,"Head",edge)
for sign in (-1,1):
    ellipsoid(p(sign*.059,.079,1.839),.006,.006,.006,"Head",brass,5)

# Articulated shafts and condensed carpals/tarsals. The fingers and toes retain their own silhouettes.
for side, sign in (("R",1),("L",-1)):
    upper, lower, hand, thigh, shin, foot, toe = [prefix+side for prefix in ("UpperArm","LowerArm","Hand","Thigh","Shin","Foot","Toe")]
    shoulder, elbow = rest[upper]
    articulated_bone(shoulder,elbow,.045,.018,.029,upper,7)
    _, wrist = rest[lower]
    articulated_bone(elbow+p(0,.013,.008),wrist+p(0,.014,-.007),.018,.010,.023,lower)
    articulated_bone(elbow+p(0,-.014,-.011),wrist+p(0,-.018,-.004),.024,.011,.014,lower)
    a, _ = rest[hand]
    loft(a,a+p(sign*.042,.001,-.003),[(0,.023,.017),(.5,.027,.020),(1,.026,.018)],hand,bone,6)
    for index in range(4):
        f = .029 - index*.019
        length = (.033,.038,.035,.028)[index]
        curl = (.041,.048,.044,.034)[index]
        base = a+p(sign*.023,f*.65,-.002)
        knuckle = a+p(sign*(.026+length),f,-.003)
        mid = a+p(sign*(.030+length+curl*.32),f+.002,-.023)
        last = a+p(sign*(.017+length+curl*.30),f+.003,-.036)
        small_bone(base,knuckle,.0090-index*.0006,hand)
        small_bone(knuckle,mid,.0078-index*.00055,hand)
        small_bone(mid,last,.0066-index*.0005,hand)
        small_bone(last,last+p(-sign*curl*.21,.002,-.007),.0057-index*.0004,hand)
    thumb0=a+p(sign*.029,.030,-.003)
    thumb1=a+p(sign*.051,.047,-.014)
    thumb2=a+p(sign*.071,.043,-.031)
    small_bone(thumb0,thumb1,.011,hand)
    small_bone(thumb1,thumb2,.009,hand)
    small_bone(thumb2,a+p(sign*.081,.033,-.037),.008,hand)

    hip, knee = rest[thigh]
    articulated_bone(hip+p(sign*.021,-.004,.012),knee,.048,.024,.040,thigh,7)
    ellipsoid(hip+p(-sign*.018,.004,.018),.027,.026,.026,thigh,bone,7)
    _, ankle = rest[shin]
    articulated_bone(knee+p(0,.002,-.014),ankle+p(-sign*.005,.002,0),.035,.022,.026,shin,7)
    articulated_bone(knee+p(sign*.039,-.013,-.027),ankle+p(sign*.026,-.012,-.007),.017,.010,.016,shin,6)
    ellipsoid(knee+p(0,.045,-.016),.029,.018,.031,shin,bone,7)

    footx=ankle.x
    loft(p(footx,-.027,.064),p(footx,-.027,.118),
         [(0,.025,.025),(.27,.031,.032),(.66,.032,.029),(1,.024,.022)],foot,bone,7)
    loft(p(footx,-.065,.045),p(footx,.052,.047),
         [(0,.024,.020),(.28,.040,.039),(.65,.037,.033),(1,.036,.023)],foot,bone,7)
    for digit in range(5):
        x=footx+sign*(digit-2)*.0156
        long = (.215,.218,.204,.191,.176)[digit]
        base = p(footx+sign*(digit-2)*.010,.024,.049)
        ball = p(x,.133-.004*digit,.034)
        width = .0095 - digit*.00065
        small_bone(base,ball,width,foot)
        small_bone(ball,p(x,.163-.004*digit,.028),width*.84,foot)
        small_bone(p(x,.159-.004*digit,.027),p(x+sign*.002,long,.023),width*.78,toe)
    loft(p(footx,-.066,.014),p(footx,.187,.014),
         [(0,.009,.029),(.21,.012,.042),(.72,.011,.047),(1,.008,.033)],foot,leather,8)
    loft(p(footx,.043,.038),p(footx,.071,.038),
         [(0,.021,.044),(.22,.026,.048),(.80,.027,.048),(1,.022,.041)],foot,leather,8)
    loa,lob = rest[lower]
    loft(loa.lerp(lob,.63),loa.lerp(lob,.91),[(0,.031,.032),(.14,.036,.036),(.87,.032,.034),(1,.027,.031)],lower,leather,7)
    if side=="R":
        loft(shoulder-p(sign*.030,0,0),shoulder.lerp(elbow,.42),
             [(0,.046,.048),(.24,.077,.063),(.59,.071,.060),(1,.043,.043)],upper,steel,8)
        loft(shoulder.lerp(elbow,.27),shoulder.lerp(elbow,.45),
             [(0,.059,.046),(.28,.067,.053),(1,.048,.041)],upper,edge,8)
        ellipsoid(shoulder.lerp(elbow,.36)+p(0,.046,.027),.008,.009,.008,upper,brass,5)
    else:
        loft(shoulder,shoulder.lerp(elbow,.245),[(0,.041,.047),(.42,.049,.055),(1,.040,.045)],upper,edge,8)


# Shield and the maul are bound to their own sockets so the in-engine sweep can sample grip and tip.
shield_x = -.807
def shield_plate(rim, f, owner, mat):
    plate([(shield_x+x, f,z) for x,z in rim], .032, owner, mat)
rim=[(-.221,1.724),(-.132,1.805),(.14,1.807),(.216,1.717),(.195,1.424),
     (.121,1.280),(0,1.198),(-.124,1.294),(-.195,1.425)]
shield_plate(rim, .020, "ShieldSocket", edge)
shield_plate([(x*.84,1.535+(z-1.535)*.88) for x,z in rim], .045, "ShieldSocket", steel)
plate([(shield_x+x,.075,z) for x,z in ((-.022,1.718),(.020,1.718),(.020,1.538),
     (.112,1.538),(.112,1.504),(.020,1.504),(.020,1.340),(-.019,1.340),(-.019,1.504),
     (-.105,1.504),(-.105,1.538),(-.022,1.538))], .007, "ShieldSocket", brass)
ellipsoid(p(shield_x,.108,1.522),.055,.043,.054,"ShieldSocket",edge,8)
for x,z in rim[:-1]:
    ellipsoid(p(shield_x+x*.91,.056,1.535+(z-1.535)*.93),.011,.011,.011,"ShieldSocket",brass,6)
maul_x = .862
loft(p(maul_x,.004,1.408),p(maul_x,.004,2.256),
     [(0,.027,.025),(.05,.031,.029),(.13,.021,.022),(.87,.019,.021),(1,.025,.026)],"MaulGrip",leather,8)
for z in (1.421,1.545,1.589,2.173):
    loft(p(maul_x,.004,z-.018),p(maul_x,.004,z+.018),[(0,.028,.027),(.3,.032,.031),(1,.028,.027)],"MaulGrip",brass,8)
loft(p(maul_x-.137,.004,2.173),p(maul_x+.139,.004,2.173),
     [(0,.056,.058),(.09,.076,.071),(.24,.068,.063),(.50,.058,.054),
      (.72,.070,.062),(.91,.083,.077),(1,.068,.065)],"MaulGrip",steel,8)
for x in (maul_x-.132,maul_x+.131):
    loft(p(x-.014,.004,2.173),p(x+.014,.004,2.173),
         [(0,.063,.063),(.3,.076,.074),(.7,.076,.074),(1,.063,.061)],"MaulGrip",edge,8)
ellipsoid(p(maul_x,.004,2.247),.046,.047,.052,"MaulGrip",edge,7)

mesh = bpy.data.meshes.new("WardenFacetedSkin")
mesh.from_pydata(vertices, [], faces)
mesh.update()
skin = bpy.data.objects.new("WardenSkin", mesh)
scene.collection.objects.link(skin)
skin.parent = rig
for mat in materials:
    mesh.materials.append(mat)
for poly, index in zip(mesh.polygons, assignments):
    poly.material_index = index
    poly.use_smooth = False
for name in sorted(set(owners)):
    skin.vertex_groups.new(name=name).add([i for i, value in enumerate(owners) if value == name], 1.0, "REPLACE")
modifier = skin.modifiers.new("WardenSkinning", "ARMATURE")
modifier.object = rig
bpy.ops.object.select_all(action="DESELECT")
skin.select_set(True)
bpy.context.view_layer.objects.active = skin
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.mesh.normals_make_consistent(inside=False)
bpy.ops.mesh.quads_convert_to_tris(quad_method='BEAUTY', ngon_method='BEAUTY')
bpy.ops.uv.smart_project(angle_limit=radians(32), island_margin=.004)
bpy.ops.object.mode_set(mode="OBJECT")

def update():
    bpy.context.view_layer.update()

def aim(name, direction):
    pb = rig.pose.bones[name]
    reference = pb.bone.matrix_local.to_quaternion()
    rotation = (rest[name][1] - rest[name][0]).normalized().rotation_difference(direction.normalized()) @ reference
    if pb.parent:
        local_rest = pb.parent.bone.matrix_local.inverted() @ pb.bone.matrix_local
        base = (pb.parent.matrix @ local_rest).to_quaternion()
    else:
        base = reference
    previous = pb.rotation_quaternion.copy()
    pb.rotation_mode = "QUATERNION"
    q = base.inverted() @ rotation
    if previous.dot(q) < 0:
        q.negate()
    pb.rotation_quaternion = q
    update()

def solve(first, second, target, pole):
    start = rig.pose.bones[first].head.copy()
    line = target - start
    u = line.normalized()
    a = (rest[first][1] - rest[first][0]).length
    b = (rest[second][1] - rest[second][0]).length
    reach = min(max(line.length, abs(a-b)+.003), a+b-.002)
    axis = (a*a + reach*reach - b*b)/(2*reach)
    h = sqrt(max(.0, a*a-axis*axis))
    lateral = pole - start
    lateral = (lateral - u * lateral.dot(u)).normalized()
    joint = start + u * axis + lateral * h
    aim(first, joint - start)
    aim(second, start + u * reach - joint)

def direction(yaw, pitch):
    y, a = radians(yaw), radians(pitch)
    return p(sin(y)*cos(a), cos(y)*cos(a), sin(a))

def pose(height=.96, shift=0, lean=0, twist=0, feet=None, hands=None,
         maul=(23,29), shield_roll=0, fall=0, neck=0):
    for pb in rig.pose.bones:
        pb.location = (0,0,0)
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (1,0,0,0)
    hip=rig.pose.bones["Hips"]
    hip.location=hip.bone.matrix_local.to_3x3().inverted() @ p(0,shift,height-.96)
    hip.rotation_quaternion=Euler((radians(fall),0,radians(twist*.28)), "XYZ").to_quaternion()
    chest=rig.pose.bones["Chest"]
    chest.rotation_quaternion=Euler((radians(lean),radians(twist),0),"XYZ").to_quaternion()
    rig.pose.bones["Head"].rotation_quaternion=Euler((radians(neck),radians(-twist*.35),0),"XYZ").to_quaternion()
    update()
    feet=feet or ((.14,.03,.105),(-.14,-.035,.105))
    hands=hands or ((.407,.185,1.115),(-.397,.236,1.245))
    for i,(side,sign) in enumerate((("R",1),("L",-1))):
        x,y,z=feet[i]
        solve("Thigh"+side,"Shin"+side,p(x,y,z),p(sign*.20,y+.25,.5))
        aim("Foot"+side,p(0,.186,-.061 if z>.16 else -.060))
        x,y,z=hands[i]
        solve("UpperArm"+side,"LowerArm"+side,p(x,y,z),p(sign*.76,-.10,1.31 if fall==0 else .35))
        aim("Hand"+side,p(sign*.12,.095,-.025))
    aim("MaulGrip",direction(*maul))
    aim("ShieldSocket",p(shield_roll*.005,0,1))

# Contact endpoints are authored in world reference space. Runtime locomotion still supplies translation.
def gait(fraction, jog=False):
    cycle=.80 if jog else 1.20
    travel=.79 if jog else .66
    support=.58 if jog else .64
    def step(phase):
        phase=phase % 1.
        if phase<=support:
            return travel*(.5-phase/support),.105
        swing=(phase-support)/(1-support)
        return travel*(-.5+swing), .105+(.17 if jog else .100)*sin(pi*swing)
    right,left=step(fraction),step(fraction+.5)
    sway=sin(2*pi*fraction)
    pose(height=(.923 if jog else .916)+(.025 if jog else .014)*cos(4*pi*fraction),
         lean=11 if jog else 4,twist=sway*(10 if jog else 6),
         feet=((.145,right[0],right[1]),(-.145,left[0],left[1])),
         hands=((.425,.18-.112*sway,1.118+.047*sway),(-.4,.24+.052*sway,1.24)),
         maul=(23+9*sway,29-8*sway),shield_roll=-8)
    return cycle

def keep(**kwargs):
    return lambda: pose(**kwargs)

def build_action(name, length, frames):
    action=bpy.data.actions.new(name)
    action.use_fake_user=True
    rig.animation_data_create().action=action
    previous={}
    for normalized, shape in frames:
        frame=1+normalized*length
        shape()
        for pb in rig.pose.bones:
            q=pb.rotation_quaternion
            if pb.name in previous and q.dot(previous[pb.name])<0:
                q.negate()
            previous[pb.name]=q.copy()
            pb.keyframe_insert("rotation_quaternion", frame=frame,group=pb.name)
        rig.pose.bones["Hips"].keyframe_insert("location",frame=frame,group="Hips")
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                for curve in bag.fcurves:
                    for key in curve.keyframe_points:
                        key.interpolation="LINEAR"
    rig.animation_data.action=None
    return action

idle=build_action("WardenIdle",104,[(0,keep()),(.25,keep(height=.968,lean=2,twist=2)),(.50,keep()),
                                     (.75,keep(height=.955, lean=-1,twist=-2)),(1,keep())])
for name,length,jog in (("WardenWalk",72,False),("WardenRun",48,True)):
    build_action(name,length,[(i/24,lambda fraction=i/24, fast=jog:gait(fraction,fast)) for i in range(25)])

build_action("WardenAttack",92,[
    (0,keep()),(.12,keep(height=.95,twist=-20,hands=((.59,-.12,1.49),(-.40,.27,1.23)),maul=(145,47))),
    (.20,keep(height=.94,twist=-29,hands=((.53,-.08,1.66),(-.38,.26,1.26)),maul=(133,49))),
    (.246,keep(height=.948,twist=-24,hands=((.58,.075,1.59),(-.41,.27,1.27)),maul=(102,23))),
    (.2625,keep(height=.948,shift=.035,twist=-19,hands=((.55,.16,1.52),(-.42,.29,1.27)),maul=(69,10))),
    (.281,keep(height=.93,shift=.071,lean=19,twist=5,hands=((.29,.64,1.37),(-.43,.30,1.26)),maul=(8,-4))),
    (.30,keep(height=.93,shift=.065,lean=16,twist=21,hands=((-0.003,.61,1.22),(-.44,.22,1.26)),maul=(-48,-21))),
    (.38,keep(height=.91,lean=13,twist=32,hands=((-0.145,.31,1.01),(-.44,.20,1.25)),maul=(-94,-27))),
    (.64,keep(height=.945,twist=11,hands=((.31,.21,1.04),(-.41,.23,1.22)),maul=(-11,10))),
    (.89,keep()),(1,keep())
])
build_action("WardenOverhead",60,[
    (0,keep()),(.16,keep(height=.95,twist=-12,hands=((.47,.09,1.55),(-.42,.32,1.29)),maul=(37,53))),
    (.32,keep(height=.966,twist=-9,hands=((.31,.015,1.92),(-.44,.21,1.38)),maul=(158,56))),
    (.38,keep(height=.966,twist=-9,hands=((.30,.012,1.95),(-.43,.22,1.39)),maul=(169,50))),
    (.42,keep(height=.955,twist=-4,hands=((.31,.20,1.89),(-.44,.23,1.37)),maul=(14,70))),
    (.48,keep(height=.917,shift=.05,lean=14,hands=((.27,.47,1.55),(-.43,.27,1.26)),maul=(3,23))),
    (.56,keep(height=.884,shift=.057,lean=23,hands=((.24,.49,1.18),(-.42,.28,1.19)),maul=(-5,-30))),
    (.67,keep(height=.89,lean=21,hands=((.31,.37,1.04),(-.4,.23,1.24)),maul=(-10,-42))),
    (.92,keep()),(1,keep())
])
build_action("WardenHit",29,[(0,keep()),(.18,keep(height=.925,shift=-.055,lean=-15,twist=19,neck=-14,
        hands=((.45,.10,1.12),(-.43,.22,1.19)),maul=(57,35))),
        (.39,keep(height=.91,shift=-.038,lean=-7,twist=10,neck=4,
        hands=((.45,.16,1.07),(-.42,.22,1.23)),maul=(43,25))),(.86,keep()),(1,keep())])
build_action("WardenDeath",84,[(0,keep()),(.16,keep(height=.88,shift=-.06,lean=-7,twist=11,fall=-14,neck=-17,
       hands=((.49,.11,1.22),(-.55,.10,1.18)),maul=(48,41))),
       (.36,keep(height=.64,shift=-.19,lean=2,twist=12,fall=-40,
       feet=((.20,.21,.105),(-.16,-.24,.106)),hands=((.50,-.10,.96),(-.54,-.18,.89)),maul=(71,26))),
       (.62,keep(height=.205,shift=-.29,fall=-82,twist=13,
       feet=((.22,.47,.095),(-.25,.41,.105)),hands=((.64,-.76,.22),(-.59,-.63,.25)),maul=(88,8))),
       (.85,keep(height=.158,shift=-.30,fall=-86,twist=14,
       feet=((.23,.49,.079),(-.28,.43,.091)),hands=((.66,-.68,.14),(-.61,-.57,.18)),maul=(94,1))),
       (1,keep(height=.158,shift=-.30,fall=-86,twist=14,
       feet=((.23,.49,.079),(-.28,.43,.091)),hands=((.66,-.68,.14),(-.61,-.57,.18)),maul=(94,1)))])

bpy.ops.object.select_all(action="DESELECT")
rig.select_set(True)
skin.select_set(True)
bpy.context.view_layer.objects.active=rig
# Humanoid mapping uses the rest pose. All authored actions are exported from this same armature.
rest_action=bpy.data.actions.new("WardenBind")
rest_action.use_fake_user=True
rig.animation_data.action=rest_action
for pb in rig.pose.bones:
    pb.location=(0,0,0)
    pb.rotation_quaternion=(1,0,0,0)
    pb.scale=(1,1,1)
    pb.keyframe_insert("rotation_quaternion",frame=1,group=pb.name)
rig.pose.bones["Hips"].keyframe_insert("location",frame=1,group="Hips")
scene.frame_set(1)
bpy.ops.export_scene.fbx(filepath=str(export),use_selection=True,object_types={"ARMATURE","MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z",axis_up="Y",
    add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
    bake_anim_simplify_factor=0, mesh_smooth_type="OFF", path_mode="STRIP")
rig.animation_data.action=idle
scene.frame_start=1
scene.frame_end=105
scene.frame_set(1)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(output/"AshenWarden.blend"))
mesh.calc_loop_triangles()
report={
    "triangles":len(mesh.loop_triangles),"vertices":len(mesh.vertices),"bones":len(rig_data.bones),
    "materials":[m.name for m in materials],"takes":[a.name for a in bpy.data.actions if a!=rest_action],
    "walk_speed_mps":.66/(.64*1.20),"run_speed_mps":.79/(.58*.80),
    "maul_length_m":(rest["MaulTip"][0]-rest["MaulGrip"][0]).length,
    "uv_layers":len(mesh.uv_layers),
    "rib_pairs": len(rib_widths),
    "unweighted_vertices":sum(not v.groups for v in mesh.vertices),
}
(output/"warden-model.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
print(json.dumps(report))

