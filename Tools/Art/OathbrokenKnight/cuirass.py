"""Hammered shell cages in the posed body frame.

Control points are (half-width, forward depth, height) in millimetres. The
left and right fields meet at the actual ridge. Faces connect construction
landmarks; the neck, sternum, armhole and rolled lip use different edge flows.
"""
from mathutils import Vector

# Broad outer planes meet at the sternum. The lower edge turns under
# the dome and the lateral plates sweep back towards the armhole.
PECTORAL = (
    [(0,279,1466),(43,265,1451),(101,231,1424),(155,168,1396),(197,100,1382),(210,29,1405),
     (0,290,1497),(33,283,1492),(96,255,1478),(161,193,1456),(201,102,1451),
     (0,246,1546),(73,238,1532),(135,177,1521),(181,103,1510),(179,48,1494),
     (0,136,1592),(44,134,1587),(101,105,1577),(143,71,1557),(148,46,1537)],
    [(0,1,7,6),(1,2,8,7),(2,3,9,8),(3,4,10,9),(4,5,10),
     (6,7,12,11),(7,8,12),(8,9,13,12),(9,10,14,13),(10,5,15,14),
     (11,12,17,16),(12,18,17),(12,13,19,18),(13,14,19),(14,15,20,19)], 6)
MIDDLE = (
    [(0,248,1371),(37,241,1360),(112,207,1338),(164,143,1319),(194,63,1330),(193,22,1355),
     (0,272,1431),(70,250,1421),(139,191,1390),(179,111,1386),(195,26,1414),
     (0,264,1480),(48,250,1477),(119,216,1462),(177,138,1450),(191,47,1457)],
    [(0,1,6),(1,7,6),(1,2,7),(2,3,8,7),(3,4,9,8),(4,5,10,9),
     (6,7,12,11),(7,8,13,12),(8,9,14,13),(9,10,15,14)],6)
LOWER = (
    [(0,206,1296),(64,199,1285),(128,163,1260),(169,94,1247),(178,25,1264),
     (0,229,1341),(89,194,1329),(156,134,1301),(177,46,1314),
     (0,240,1399),(44,235,1394),(124,189,1373),(176,104,1378),(184,25,1390)],
    [(0,1,6,5),(1,2,6),(2,3,7,6),(3,4,8,7),(5,6,10,9),
     (6,11,10),(6,7,12,11),(7,8,13,12),(4,13,8)],5)
BELLY = (
    [(0,157,1112),(82,136,1109),(148,91,1121),(174,32,1131),
     (0,176,1220),(83,159,1204),(147,94,1190),(161,26,1211),
     (0,207,1331),(68,197,1323),(131,153,1313),(166,76,1305),(173,25,1324)],
    [(0,1,5,4),(1,2,6,5),(2,3,7,6),(4,5,9,8),(5,10,9),
     (5,6,11,10),(6,7,12,11)],4)
BACK = (
    [(0,-103,1112),(64,-95,1116),(116,-61,1130),(151,-5,1140),
     (0,-119,1320),(65,-129,1391),(143,-95,1364),(174,-21,1299),
     (0,-125,1490),(89,-140,1478),(152,-108,1471),(196,-18,1435),
     (0,-87,1594),(74,-88,1573),(121,-105,1550),(138,-81,1519)],
    [(0,1,5,4),(1,2,6,5),(2,3,7,6),(4,5,8),(5,9,8),(5,6,10,9),
     (6,7,11,10),(8,9,13,12),(9,10,14,13),(10,11,15,14)],4)


def build_shell(part, stud, iron, hem_material, brass):
    pieces=(('Cuirass | fitted backplate',BACK),('Breastplate | belly',BELLY),
            ('Breastplate | lower chevron',LOWER),('Breastplate | middle chevron',MIDDLE),
            ('Breastplate | pectoral',PECTORAL))
    front_panels=[]
    for name,(stations,patches,bottom_count) in pieces:
        back=name.startswith('Cuirass')
        points=[];faces=[];shared={};hem_faces=[];rim=[]
        for sign in (-1,1):
            indices=[]
            for i,(x,depth,height) in enumerate(stations):
                if x==0 and i in shared:
                    indices.append(shared[i])
                    continue
                # The upper lip of an articulated lower plate slides underneath
                # its neighbour. Draw in the hidden stations while leaving the exposed hem full.
                if name.endswith("middle chevron") and i>=6:
                    x*=.955;depth*=.925
                    if sign<0 and i in (9,10,14,15):
                        x-=17
                elif name.endswith("lower chevron") and i>=5:
                    x*=.954;depth*=.935
                    if sign<0 and i in (12,13):
                        x-=18
                elif name.endswith("belly") and i>=8:
                    x*=.90;depth*=.885
                # A little extra armhole relief on the side under the pauldron.
                trim=max(0,(x-120)/85)*max(0,min(1,(height-1360)/160)) if sign<0 else 0
                if name.endswith("pectoral") and sign<0 and x>145:
                    armhole=min(1,(x-145)/45)
                    x-=22*armhole
                    depth+=24*armhole
                location=Vector(((7+sign*(x-4*trim))*.001,(-depth+2*trim)*.001,(height+6*trim)*.001))
                indices.append(len(points))
                if x==0:shared[i]=len(points)
                points.append(location)
            def add_face(ids):
                faces.append(tuple(ids if (sign>0)!=back else reversed(ids)))
            for patch in patches:add_face([indices[i] for i in patch])
            # The face of the roll first turns out to catch light, then folds
            # back under the sheet. Both strips meet at the centre seam.
            lip=indices[:bottom_count]
            rim.extend(points[i] for i in lip)
            previous=lip
            for course,(stand,drop) in enumerate(((1.3,2.4),(-5.8,5.0))):
                folded=[]
                for j,idx in enumerate(lip):
                    key=('hem',course)
                    if j==0 and key in shared:
                        folded.append(shared[key]);continue
                    p=points[idx];out=Vector((p.x-.007,p.y+.016,0)).normalized()
                    folded.append(len(points))
                    if j==0:shared[key]=len(points)
                    points.append(p+out*(stand*.001)+Vector((0,0,-drop*.001)))
                for j in range(bottom_count-1):
                    if course==0:hem_faces.append(len(faces))
                    add_face([folded[j],folded[j+1],previous[j+1],previous[j]])
                previous=folded
            # Locate rivets on the actual metal just inside the articulated hem.
            if not back:
                for j in ([2,4] if bottom_count==6 else [bottom_count-2]):
                    lower=points[lip[j]]
                    face=next(f for f in patches if j in f and any(i>=bottom_count for i in f))
                    centre=sum((points[indices[i]] for i in face),Vector())/len(face)
                    anchor=lower.lerp(centre,.35)
                    out=Vector((anchor.x-.007,anchor.y+.016,0)).normalized()
                    stud('Cuirass | hammered hem rivet',anchor+out*.002,.0041,brass,'Chest')
        obj=part(name,points,faces,iron,'Chest')
        obj.data.materials.append(hem_material)
        for f in hem_faces:obj.data.polygons[f].material_index=1
        if not back:
            front_panels.append((obj,points,rim))
        wall=obj.modifiers.new('Sheet and inward returns','SOLIDIFY')
        wall.thickness=.0028;wall.offset=-1
        obj.modifiers.move(len(obj.modifiers)-1,0)
    return front_panels


def fit_lower_cuirass(scene, rig):
    """Draw the waist in toward the lumbar axis in the fitted pose."""
    if scene.get('lower_cuirass_waist_fitted'):
        return None

    def smoothstep(t):
        t = min(1, max(0, t))
        return t * t * (3 - 2 * t)

    hips, spine, chest = (rig.matrix_world @ rig.pose.bones[n].head for n in ('Hips', 'Spine', 'Chest'))

    def depth_shift(point):
        lower, upper = (hips, spine) if point.z <= spine.z else (spine, chest)
        fraction = min(1, max(0, (point.z - lower.z) / (upper.z - lower.z)))
        lumbar_axis = lower.y + fraction * (upper.y - lower.y)
        above_belt = smoothstep((1.375 - point.z) / (1.375 - 1.14))
        below_belt = smoothstep((point.z - .94) / (1.07 - .94))
        depth = point.y - lumbar_axis
        compression = .18 if depth < 0 else .085
        return -depth * compression * above_belt * below_belt

    fitted = {}
    prefixes = ('Breastplate |', 'Cuirass |', 'Culet |', 'Girdle |', 'Girdle buckle |',
                'Baldric |', 'Baldric buckle |', 'Madder tabard |', 'Flank |', 'Tasset |')
    rigid_fittings = ('Cuirass | hammered hem rivet', 'Girdle buckle |', 'Baldric buckle |',
                      'Girdle | stud', 'Girdle | pendant rivet', 'Tasset | nail')
    for obj in scene.objects:
        if obj.type != 'MESH' or not obj.name.startswith(prefixes):
            continue
        groups = {tuple(group.group for group in vertex.groups if group.weight > .001)
                  for vertex in obj.data.vertices}
        if len(groups) != 1 or len(next(iter(groups))) != 1:
            raise ValueError(f'{obj.name} must have a single attachment bone')
        (index,), = groups
        bone = rig.pose.bones[obj.vertex_groups[index].name]
        skin = rig.matrix_world @ bone.matrix @ bone.bone.matrix_local.inverted()
        to_pose = skin @ rig.matrix_world.inverted() @ obj.matrix_world
        points = [to_pose @ vertex.co for vertex in obj.data.vertices]
        if obj.name.startswith(rigid_fittings):
            center = sum(points, Vector()) / len(points)
            shifts = [depth_shift(center)] * len(points)
        else:
            shifts = [depth_shift(point) for point in points]
        if not any(abs(shift) > 1e-6 for shift in shifts):
            continue
        from_pose = to_pose.inverted()
        for vertex, point, shift in zip(obj.data.vertices, points, shifts, strict=True):
            point.y += shift
            vertex.co = from_pose @ point
        obj.data.update()
        fitted[obj.name] = max(map(abs, shifts))
    scene['lower_cuirass_waist_fitted'] = True
    return fitted


def fit_upper_cuirass(scene, rig):
    """Flatten the chest dome while retaining the overlapping plate construction."""
    if scene.get('upper_cuirass_profile_fitted'):
        return None

    def smoothstep(t):
        t = min(1, max(0, t))
        return t * t * (3 - 2 * t)

    def depth_shift(point):
        # Ease in from the armholes so the arm clearance, side edges, and
        # neckline retain their position. The common compression curve keeps
        # the nearer face of each overlapping plate outside the one below it.
        forward = max(0, -point.y - .170)
        blend_width = .040
        blended = (forward ** 2 / (2 * blend_width) if forward < blend_width
                   else forward - blend_width / 2)
        lower = smoothstep((point.z - 1.285) / .105)
        upper = smoothstep((1.595 - point.z) / .068)
        return .54 * blended * lower * upper

    def harness_shift(point):
        inset = depth_shift(point)
        # Retain the strap thickness over the flatter facets at the buckle.
        lower = smoothstep((point.z - 1.428) / .042)
        upper = smoothstep((1.552 - point.z) / .042)
        return inset - .006 * lower * upper * smoothstep(inset / .027)

    chest = rig.pose.bones['Chest']
    chest_to_pose = rig.matrix_world @ chest.matrix @ chest.bone.matrix_local.inverted() @ rig.matrix_world.inverted()
    fitted = {}
    for obj in scene.objects:
        if obj.type != 'MESH' or not obj.name.startswith((
                'Breastplate |', 'Cuirass | side', 'Cuirass | hammered hem rivet',
                'Baldric | chest', 'Baldric buckle |')):
            continue
        to_pose = chest_to_pose @ obj.matrix_world
        points = [to_pose @ v.co for v in obj.data.vertices]
        offset = harness_shift if obj.name.startswith('Baldric') else depth_shift
        if obj.name.startswith(('Cuirass | hammered hem rivet', 'Baldric buckle |')):
            inset = offset(sum(points, Vector()) / len(points))
            shifts = [inset] * len(points)
        else:
            shifts = [offset(point) for point in points]
        if max(shifts, default=0) <= 1e-6:
            continue
        from_pose = to_pose.inverted()
        for vertex, point, shift in zip(obj.data.vertices, points, shifts, strict=True):
            point.y += shift
            vertex.co = from_pose @ point
        obj.data.update()
        fitted[obj.name] = max(shifts)
    scene['upper_cuirass_profile_fitted'] = True
    return fitted


def pierce_pectoral(scene, rig):
    """Open the breastplate and its lining to expose the original ribcage."""
    import bmesh
    import bpy

    if scene.get('pectoral_breach'):
        return None
    chest = rig.pose.bones['Chest']
    chest_to_pose = (rig.matrix_world @ chest.matrix @ chest.bone.matrix_local.inverted()
                     @ rig.matrix_world.inverted())
    center = Vector((.125, 0, 1.499))
    outline = ((-.94, .10), (-.63, .39), (-.76, .66), (-.23, .91), (.04, .62),
               (.32, 1), (.71, .64), (.62, .29), (1, .04), (.76, -.40),
               (.41, -.34), (.29, -.85), (-.14, -1), (-.33, -.60),
               (-.72, -.66), (-.62, -.23), (-1, -.09))
    width, height = .041, .043

    def cut_shell(shell, location, half_width, half_height, edge_material, expected_euler):
        to_pose = chest_to_pose @ shell.matrix_world
        to_mesh = to_pose.inverted()
        cutter_mesh = bpy.data.meshes.new('Tear profile')
        vertices = [to_mesh @ (location + Vector((half_width * x * scale, depth, half_height * z * scale)))
                    for depth, scale in ((-.34, 1.035), (-.07, .945)) for x, z in outline]
        count = len(outline)
        faces = [tuple(range(count)), tuple(range(2 * count - 1, count - 1, -1))]
        faces.extend((i, (i + 1) % count, (i + 1) % count + count, i + count) for i in range(count))
        cutter_mesh.from_pydata(vertices, [], faces)
        volume = bmesh.new()
        volume.from_mesh(cutter_mesh)
        bmesh.ops.recalc_face_normals(volume, faces=list(volume.faces))
        volume.to_mesh(cutter_mesh)
        volume.free()
        cutter_mesh.materials.append(edge_material)
        uv = cutter_mesh.uv_layers.new(name=shell.data.uv_layers.active.name)
        for loop in cutter_mesh.loops:
            position = to_pose @ cutter_mesh.vertices[loop.vertex_index].co
            uv.data[loop.index].uv = (position.x * 3.7, position.z * 3.7)

        cutter = bpy.data.objects.new('Tear profile', cutter_mesh)
        scene.collection.objects.link(cutter)
        cutter.matrix_world = shell.matrix_world.copy()
        cut = shell.modifiers.new('Torn edge', 'BOOLEAN')
        cut.operation = 'DIFFERENCE'
        cut.solver = 'EXACT'
        cut.material_mode = 'TRANSFER'
        cut.object = cutter
        shell.modifiers.move(len(shell.modifiers) - 1, 0)
        bpy.ops.object.modifier_apply(modifier=cut.name)
        bpy.data.objects.remove(cutter, do_unlink=True)
        bpy.data.meshes.remove(cutter_mesh)

        surface = bmesh.new()
        surface.from_mesh(shell.data)
        euler = len(surface.verts) - len(surface.edges) + len(surface.faces)
        is_closed = all(edge.is_manifold for edge in surface.edges)
        surface.free()
        if not is_closed or euler != expected_euler:
            raise ValueError(f'{shell.name} has an invalid tear: Euler characteristic {euler}')
        shell.vertex_groups['Chest'].add(list(range(len(shell.data.vertices))), 1, 'REPLACE')
        return euler

    plate = scene.objects['Breastplate | pectoral']
    bpy.context.view_layer.objects.active = plate
    bpy.ops.object.modifier_apply(modifier='Sheet and inward returns')
    plate_euler = cut_shell(plate, center, width, height, bpy.data.materials['Blackened iron'], 0)

    liner = scene.objects['Culet | dark arming doublet']
    bpy.context.view_layer.objects.active = liner
    thickness = liner.modifiers.new('Arming cloth thickness', 'SOLIDIFY')
    thickness.thickness = .0026
    thickness.offset = -1
    liner.modifiers.move(len(liner.modifiers) - 1, 0)
    bpy.ops.object.modifier_apply(modifier=thickness.name)
    # The cloth follows the tear with room to see into the chest at an angle.
    liner_center = center + Vector((-.013, 0, -.003))
    liner_euler = cut_shell(liner, liner_center, width + .015, height + .010, liner.data.materials[0], 2)

    scene['pectoral_breach'] = True
    return {'center_m': tuple(center), 'nominal_width_mm': 2 * width * 1000,
            'nominal_height_mm': 2 * height * 1000, 'plate_euler': plate_euler,
            'liner_euler': liner_euler}

