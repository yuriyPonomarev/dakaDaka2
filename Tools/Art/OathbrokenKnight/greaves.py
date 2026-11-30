"""Fit the asymmetric leg armor to the original posed knight."""

import json
from math import cos, pi, sin, tau
from pathlib import Path
import sys

import bmesh
import bpy
from mathutils import Vector


arguments = sys.argv[sys.argv.index('--') + 1:]
OUTPUT = Path(arguments[0]).resolve()
scene = bpy.context.scene
rig = next(obj for obj in scene.objects if obj.type == 'ARMATURE')
armor = bpy.data.collections.get('Greaves | fitted forged plate')
if armor is None:
    armor = bpy.data.collections.new('Greaves | fitted forged plate')
    scene.collection.children.link(armor)
finish = bpy.data.materials['Cuirass | rubbed gunmetal']
edge = bpy.data.materials['Burnished edges']
leather = bpy.data.materials['Harness leather']
brass = bpy.data.materials['Aged brass']
lining = bpy.data.materials['Dark lining']


def make_mesh(name, vertices, faces, uvs, materials, slots, bone):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    for material in materials:
        mesh.materials.append(material)
    uv = mesh.uv_layers.new(name='UVMap')
    for face, slot in zip(mesh.polygons, slots):
        face.material_index = slot
        for loop in face.loop_indices:
            uv.data[loop].uv = uvs[mesh.loops[loop].vertex_index]
    normals = bmesh.new()
    normals.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(normals, faces=list(normals.faces))
    if any(not segment.is_manifold for segment in normals.edges):
        raise ValueError(f'{name} must be a closed shell')
    normals.to_mesh(mesh)
    normals.free()
    obj = bpy.data.objects.new(name, mesh)
    armor.objects.link(obj)
    obj.parent = rig
    group = obj.vertex_groups.new(name=bone)
    group.add(list(range(len(vertices))), 1, 'REPLACE')
    skin = obj.modifiers.new('Skeleton', 'ARMATURE')
    skin.object = rig
    return obj


def shell(name, point, rows, arc, thickness, materials, bone, uv_band):
    """Solid formed sheet with beveled edges represented by the outer return."""
    width, height = len(arc), len(rows)
    layer = width * height
    vertices = [point(t, angle, offset) for offset in (0, -thickness)
                for t in rows for angle in arc]
    uvs = [(.30 + col / (width - 1) * .32, uv_band + .028 + t * .19)
           for _ in (0, 1) for t in rows for col in range(width)]
    faces, slots = [], []
    for inside in (0, layer):
        for row in range(height - 1):
            for col in range(width - 1):
                a = inside + row * width + col
                b, c, d = a + 1, a + width + 1, a + width
                faces.extend(((a, b, c), (a, c, d)))
                slots.extend((0, 0))
    boundary = (list(range(width))
                + [row * width + width - 1 for row in range(1, height)]
                + list(range(layer - 2, layer - width - 1, -1))
                + [row * width for row in range(height - 2, 0, -1)])
    for a, b in zip(boundary, boundary[1:] + boundary[:1]):
        faces.append((a, b, b + layer, a + layer))
        slots.append(len(materials) - 1)
    return make_mesh(name, vertices, faces, uvs, materials, slots, bone)


def rivet(name, center, normal, tangent, bone):
    side = normal.cross(tangent).normalized()
    radius = .0044
    vertices = [center + radius * (cos(a * pi / 4) * tangent + sin(a * pi / 4) * side)
                for a in range(8)]
    vertices += [center + normal * .0033]
    faces = [(i, (i + 1) % 8, 8) for i in range(8)] + [tuple(range(7, -1, -1))]
    uvs = [(.23 + .012 * cos(a * pi / 4), .51 + .012 * sin(a * pi / 4)) for a in range(8)]
    return make_mesh(name, vertices, faces, uvs + [(.23, .51)], (brass,), [0] * 9, bone)


def fit_greave(side):
    bone = 'LowerLeg_' + side
    knee = rig.data.bones[bone].head_local
    ankle = rig.data.bones['Foot_' + side].head_local
    shin = (knee - ankle).normalized()
    forward = Vector((0, -1, 0))
    forward = (forward - shin * shin.dot(forward)).normalized()
    across = shin.cross(forward).normalized()
    outside = -1 if side == 'R' else 1

    def skin_radius(t):
        width = .041 + .012 * t
        depth = .039 + .014 * t
        return width, depth

    def surface(t, angle, layering=0, ridge=0):
        radius, depth = skin_radius(t)
        center = ankle.lerp(knee, t) + across * (.009 * outside)
        return (center + across * (sin(angle) * (radius + layering))
                + forward * (cos(angle) * (depth + layering) + ridge * max(0, 1 - abs(angle) / .72)))

    arc = tuple(angle * pi / 180 for angle in (-108, -86, -62, -38, -17, 0, 17, 38, 62, 86, 108))
    # The face narrows toward the ankle. Each forward ridge turns into the
    # upper chevron, following the seam vocabulary of the existing cuirass.
    plates = (
        ('ankle lame', .128, .305, 0, .0050, -.015, .022),
        ('lower chevron', .245, .474, .0070, .0065, .039, .042),
        ('ridged shin plate', .405, .878, .0140, .0095, .044, .057),
    )
    for row, (label, lo, hi, layer, ridge, toe, crown) in enumerate(plates):
        def point(t, angle, depth):
            crest = max(0, 1 - abs(angle) / 1.30)
            station = lo + (hi - lo) * t + crest * (toe * (1 - t) + crown * t)
            # Bevel the turned lips in the modeled profile.
            inset = -.0023 if t in (0, 1) or abs(angle) >= abs(arc[0]) else 0
            return surface(station, angle, layer + depth + inset, ridge)

        shell(f'Greave {side} | {label}', point, (0, .036, .48, .955, 1), arc,
              .0036, (finish, edge), bone, row * .25)

    back = tuple(angle * pi / 180 for angle in (86, 109, 131, 155, 179, 203, 227, 251, 274))
    for index, station in enumerate((.375, .754), 1):
        taper = .015 if index == 1 else .023

        def strap(t, angle, depth):
            rear_taper = taper * max(0, -cos(angle)) ** 1.6
            return surface(station + (t - .5) * .048, angle, .010 + depth - rear_taper)

        shell(f'Greave {side} | leather strap {index}', strap, (0, 1), back, .0035, (leather,), bone, 0)
        for detail, angle in enumerate((-1.22, 1.22), 1):
            layer = .008 if index == 1 else .015
            direction = (across * sin(angle) + forward * cos(angle)).normalized()
            rivet(f'Greave {side} | brass rivet {index}.{detail}',
                  surface(station, angle, layer - .0009), direction, shin, bone)


def fit_thigh(side):
    bone = 'UpperLeg_' + side
    knee_bone = 'LowerLeg_' + side
    knee = rig.data.bones[knee_bone].head_local
    hip = rig.data.bones[bone].head_local
    direction = (hip - knee).normalized()
    forward = Vector((0, -1, 0))
    forward = (forward - direction * direction.dot(forward)).normalized()
    outside = direction.cross(forward).normalized() * (-1 if side == 'R' else 1)
    arc = tuple(angle * pi / 180 for angle in (29, 43, 57, 73, 90, 106, 122, 137, 147))

    def surface(t, angle, layer, ridge=0, folds=False):
        fullness = max(0, sin(pi * (t + .01))) ** .75
        center = knee.lerp(hip, t) + outside * (.004 + .015 * fullness)
        cuff_ease = .030 * max(0, 1 - t / .27) ** 1.3
        inner_ease = .037 * max(0, (t - .60) / .27) * max(0, -sin(angle)) ** .85
        width = .044 + .022 * t + .021 * fullness + cuff_ease + inner_ease
        depth = .046 + .009 * t + .034 * fullness + .55 * cuff_ease
        fold = .0052 * sin(5 * angle + 1.1 * t) + .0030 * cos(8 * angle - 5 * t) if folds else 0
        ridge_raise = ridge * max(0, 1 - abs(angle - 1.15) / .69)
        layer += fold * sin(pi * t) if folds else 0
        return (center + outside * (sin(angle) * (width + layer))
                + forward * (cos(angle) * (depth + layer) + ridge_raise))

    # Continuous fabric with turned hems. The fullest section sits below the hip
    # tassets and gathers above the knee like the leg of a pair of breeches.
    stations = 32
    cloth_rows = ((.023, .001), (.043, .002), (.080, 0), (.155, .002),
                  (.255, 0), (.365, .003), (.50, 0), (.63, -.002),
                  (.74, -.003), (.81, -.004), (.86, -.003))
    vertices = []
    uvs = []
    for thickness in (0, -.0026):
        for station, ease in cloth_rows:
            for i in range(stations):
                vertices.append(surface(station, i * tau / stations, ease + thickness, folds=True))
                uvs.append((i / stations, station))
    layer = stations * len(cloth_rows)
    faces = []
    for start in (0, layer):
        for row in range(len(cloth_rows) - 1):
            for i in range(stations):
                a = start + row * stations + i
                b = start + row * stations + (i + 1) % stations
                faces.append((a, b, b + stations, a + stations))
    for start in (0, layer - stations):
        for i in range(stations):
            a = start + i
            b = start + (i + 1) % stations
            faces.append((a, b, b + layer, a + layer))
    breeches = make_mesh(f'Thigh {side} | gathered breeches', vertices, faces, uvs,
                         (lining, leather), [0] * (len(faces) - 2 * stations)
                         + [1] * stations + [0] * stations, bone)
    uv = breeches.data.uv_layers.active
    for polygon in breeches.data.polygons:
        polygon.use_smooth = True
        if any(uv.data[i].uv.x > .94 for i in polygon.loop_indices):
            for i in polygon.loop_indices:
                if uv.data[i].uv.x < .001:
                    uv.data[i].uv.x = 1

    for row, (name, lo, hi, layer) in enumerate((
            ('lower lame', .18, .455, .010), ('ridged thigh plate', .405, .708, .018))):
        def point(u, angle, thickness):
            crest = max(0, 1 - abs(angle - 1.15) / .86)
            station = lo + (hi - lo) * u + crest * (.044 * (1 - u) + .053 * u)
            lip = -.0020 if u in (0, 1) or angle in (arc[0], arc[-1]) else 0
            return surface(station, angle, layer + thickness + lip, .0074)

        shell(f'Thigh {side} | {name}', point, (0, .054, .55, .939, 1), arc,
              .0034, (finish, edge), bone, .25 + row * .25)

    strap_arc = tuple(angle * pi / 180 for angle in (109, 130, 154, 179, 201, 225, 251, 278, 304, 330, 355, 386))

    def strap(u, angle, thickness):
        return surface(.519 + (u - .5) * .058, angle,
                       .009 + thickness)

    shell(f'Thigh {side} | leather strap', strap, (0, 1), strap_arc, .0031, (leather,), bone, 0)
    for number, angle in enumerate((.55, 1.72), 1):
        normal = (outside * sin(angle) + forward * cos(angle)).normalized()
        rivet(f'Thigh {side} | brass rivet {number}', surface(.519, angle, .017, .0074),
              normal, direction, bone)

    # Low-profile steel poleyn. Its convex center clears the kneecap and the
    # outer wing overlaps the gathered cuff without joining the two bone rigs.
    ankle = rig.data.bones['Foot_' + side].head_local
    shin = (knee - ankle).normalized()
    up = (direction + shin).normalized()
    knee_front = Vector((0, -1, 0))
    knee_front = (knee_front - up * knee_front.dot(up)).normalized()
    wing = up.cross(knee_front).normalized() * (-1 if side == 'R' else 1)
    origin = knee + knee_front * (.085 if side == 'L' else .081) + up * .004
    outline = ((0, .079), (.035, .064), (.065, .033), (.072, -.002),
               (.055, -.036), (.026, -.060), (-.007, -.068), (-.037, -.043),
               (-.053, -.010), (-.050, .028), (-.031, .057))
    layers = ((1, 0), (.89, .009), (.51, .026), (.51, .014), (.89, -.002), (1, -.004))
    ring_size = len(outline)
    vertices = [origin + wing * (x * radius) + up * (z * radius * (.76 if side == 'L' and z < 0 else 1))
                + knee_front * (depth - .017 * abs(x) / .072)
                for radius, depth in layers for x, z in outline]
    vertices.extend((origin + knee_front * .036, origin + knee_front * .024))
    front_center, back_center = len(vertices) - 2, len(vertices) - 1
    faces, slots = [], []
    for first, second, slot in ((0, 1, 1), (1, 2, 0), (3, 4, 0), (4, 5, 0), (5, 0, 1)):
        for i in range(ring_size):
            j = (i + 1) % ring_size
            a, b = first * ring_size + i, first * ring_size + j
            c, d = second * ring_size + j, second * ring_size + i
            faces.extend(((a, b, c), (a, c, d)))
            slots.extend((slot, slot))
    for i in range(ring_size):
        j = (i + 1) % ring_size
        faces.extend(((2 * ring_size + i, 2 * ring_size + j, front_center),
                      (3 * ring_size + i, 3 * ring_size + j, back_center)))
        slots.extend((0, 0))
    uvs = [(.47 + 2.8 * (point - origin).dot(wing), .52 + 2.8 * (point - origin).dot(up))
           for point in vertices]
    make_mesh(f'Thigh {side} | steel knee cup', vertices, faces, uvs,
              (finish, edge), slots, knee_bone)


OUTPUT.mkdir(parents=True, exist_ok=True)
if '--extend-tip' in arguments[1:]:
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    from blade_tip import extend_blade_tip

    result = extend_blade_tip(rig)
    if result is not None:
        (OUTPUT / 'blade-tip.json').write_text(json.dumps(result, indent=2), encoding='utf8')
elif '--fit-waist' in arguments[1:]:
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    from cuirass import fit_lower_cuirass

    result = fit_lower_cuirass(scene, rig)
    if result is not None:
        (OUTPUT / 'waist-fit.json').write_text(json.dumps(result, indent=2), encoding='utf8')
elif any(option in arguments[1:] for option in ('--fit-chest', '--pierce-chest', '--fit-helmet')):
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    from cuirass import fit_upper_cuirass, pierce_pectoral

    if '--fit-chest' in arguments[1:]:
        result = fit_upper_cuirass(scene, rig)
        if result is not None:
            (OUTPUT / 'chest-fit.json').write_text(json.dumps(result, indent=2), encoding='utf8')
    if '--pierce-chest' in arguments[1:]:
        bpy.context.view_layer.update()
        result = pierce_pectoral(scene, rig)
        if result is not None:
            (OUTPUT / 'pectoral-breach.json').write_text(json.dumps(result, indent=2), encoding='utf8')
    if '--fit-helmet' in arguments[1:]:
        from helmet_fit import fit_helmet_nape

        result = fit_helmet_nape(scene, rig)
        if result is not None:
            (OUTPUT / 'helmet-fit.json').write_text(json.dumps(result, indent=2), encoding='utf8')
elif '--fit-belt' in arguments[1:] or '--fit-breeches' in arguments[1:]:
    if '--fit-breeches' in arguments[1:]:
        for obj in list(armor.objects):
            if obj.name.startswith('Thigh '):
                bpy.data.objects.remove(obj, do_unlink=True)
        for side in 'RL':
            fit_thigh(side)
    if '--fit-belt' in arguments[1:]:
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        from cuirass_belt import fit_belt_and_tabard

        bpy.context.view_layer.update()
        result = fit_belt_and_tabard(scene, rig)
        if result is not None:
            (OUTPUT / 'belt-fit.json').write_text(json.dumps(result, indent=2), encoding='utf8')
else:
    # Keep the fitted left greave. The right side stays open under the pauldron.
    for obj in list(armor.objects):
        if obj.name.startswith(('Greave R |', 'Thigh ')):
            bpy.data.objects.remove(obj, do_unlink=True)
    if not any(obj.name.startswith('Greave L |') for obj in armor.objects):
        fit_greave('L')
    for side in 'RL':
        fit_thigh(side)

bpy.context.preferences.filepaths.save_version = 0
bpy.context.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT / 'OathbrokenKnight.blend'))

# The dedicated preview FBX uses the visible authored stance as its bind pose,
# with editable skin weights and bones and no animation takes. The authoring
# Blend above keeps the original skeleton rest pose.
body = [obj for obj in scene.objects if obj.type == 'MESH'
        and any(mod.type == 'ARMATURE' and mod.object == rig for mod in obj.modifiers)]
other_modifiers = [(mod, mod.show_viewport) for obj in body for mod in obj.modifiers if mod.type != 'ARMATURE']
for mod, _ in other_modifiers:
    mod.show_viewport = False
bpy.context.view_layer.update()
depsgraph = bpy.context.evaluated_depsgraph_get()
positions = {obj.name: [vert.co.copy() for vert in obj.evaluated_get(depsgraph).data.vertices] for obj in body}
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode='POSE')
bpy.ops.pose.armature_apply(selected=False)
bpy.ops.object.mode_set(mode='OBJECT')
for obj in body:
    for vertex, position in zip(obj.data.vertices, positions[obj.name], strict=True):
        vertex.co = position
    obj.data.update()
    obj.data.calc_loop_triangles()
for mod, visibility in other_modifiers:
    mod.show_viewport = visibility
bpy.ops.object.select_all(action='DESELECT')
for obj in (*body, rig):
    obj.hide_set(False)
    obj.select_set(True)
bpy.context.view_layer.objects.active = rig
rig.name = 'OathbrokenKnight'
bpy.ops.export_scene.fbx(filepath=str(OUTPUT / 'OathbrokenKnight-Armor.fbx'), use_selection=True,
                         object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False, bake_anim=False,
                         axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                         mesh_smooth_type='FACE', use_triangles=True, path_mode='COPY', embed_textures=True)
bpy.ops.export_scene.gltf(filepath=str(OUTPUT / 'OathbrokenKnight.glb'), use_selection=True,
                         export_animations=False, export_yup=True, export_skins=True)
stats = {obj.name: len(obj.data.loop_triangles) for obj in armor.objects}
(OUTPUT / 'greave-triangles.json').write_text(json.dumps(stats, indent=2), encoding='utf8')
