"""Fit the belt and tabard anchors to the lower metal shell in the review pose."""

from bisect import bisect_right
from math import atan2, cos, sin, tau

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import convex_hull_2d


STATIONS = 40
ROWS = (-.018, -.014, .022, .026)
CENTER = Vector((.007, 0))


def smoothstep(value):
    value = min(1, max(0, value))
    return value * value * (3 - 2 * value)


def azimuth(point):
    return atan2(point.x - CENTER.x, -(point.y - CENTER.y)) % tau


def radial(angle):
    return Vector((sin(angle), -cos(angle)))


def loop_sampler(points):
    ring = sorted(((azimuth(point), point) for point in points), key=lambda entry: entry[0])
    ring = [(ring[-1][0] - tau, ring[-1][1]), *ring, (ring[0][0] + tau, ring[0][1])]
    angles = [angle for angle, _ in ring]

    def sample(angle):
        i = bisect_right(angles, angle)
        start, a = ring[i - 1]
        end, b = ring[i]
        return a.lerp(b, (angle - start) / (end - start))

    return sample


def fit_belt_and_tabard(scene, rig):
    if scene.get('belt_fitted_to_cuirass'):
        return None
    # These side gores cross the knees and thigh plates. Smaller faces let the
    # cloth follow the outward turn without cutting a straight chord through it.
    for index in (3, 4, 7, 8):
        gore = scene.objects[f'Madder tabard | gore {index}']
        fabric = bmesh.new()
        fabric.from_mesh(gore.data)
        bmesh.ops.subdivide_edges(fabric, edges=list(fabric.edges), cuts=2, use_grid_fill=True)
        fabric.to_mesh(gore.data)
        fabric.free()
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    armor = []
    for obj in scene.objects:
        if not obj.name.startswith(('Breastplate | belly', 'Cuirass | fitted', 'Cuirass | side')):
            continue
        evaluated = obj.evaluated_get(depsgraph)
        armor.append(BVHTree.FromPolygons(
            [evaluated.matrix_world @ vertex.co for vertex in evaluated.data.vertices],
            [tuple(face.vertices) for face in evaluated.data.polygons]))

    def metal_radius(direction, height):
        origin = Vector((*CENTER, height))
        axis = Vector((*direction, 0))
        hits = [point for tree in armor if (point := tree.ray_cast(origin + .42 * axis, -axis, .39)[0]) is not None]
        return max(((point - origin).dot(axis) for point in hits), default=None)

    directions = [radial(i * tau / STATIONS) for i in range(STATIONS)]
    first_hits = []
    for direction in directions:
        found = next((mm for mm in range(1095, 1181) if metal_radius(direction, mm / 1000) is not None), None)
        if found is None:
            raise ValueError('Could not find the lower plate contour')
        first_hits.append(found / 1000)
    hems = [(first_hits[i - 1] + 2 * value + first_hits[(i + 1) % STATIONS]) / 4
            for i, value in enumerate(first_hits)]

    def wrap_radii(heights):
        radii = [metal_radius(direction, max(height, first + .007))
                 for direction, height, first in zip(directions, heights, first_hits, strict=True)]
        if None in radii:
            raise ValueError('Missing metal around the belt')
        section = [r * direction for r, direction in zip(radii, directions, strict=True)]
        hull = [section[i] for i in convex_hull_2d(section)]
        radii_on_wrap = []
        for direction, radius in zip(directions, radii, strict=True):
            distances = []
            for start, end in zip(hull, hull[1:] + hull[:1]):
                edge = end - start
                denominator = direction.cross(edge)
                if abs(denominator) < 1e-8:
                    continue
                along_edge = start.cross(direction) / denominator
                if -.0001 <= along_edge <= 1.0001:
                    distances.append(start.cross(edge) / denominator)
            # An unbroken belt bridges small voids at the plate joints.
            radii_on_wrap.append(min(radius + .011, max(distances, default=radius)))
        return radii_on_wrap

    def ring_points(offset, stand_off):
        heights = [hem + offset for hem in hems]
        radii = wrap_radii(heights)
        return [Vector((*(CENTER + direction * (radius + stand_off)), height))
                for direction, radius, height in zip(directions, radii, heights, strict=True)]

    posed = {}
    for name in ('Hips', 'Chest'):
        bone = rig.pose.bones[name]
        posed[name] = rig.matrix_world @ bone.matrix @ bone.bone.matrix_local.inverted() @ rig.matrix_world.inverted()

    def source_points(obj):
        return [posed['Hips'] @ obj.matrix_world @ vertex.co for vertex in obj.data.vertices]

    def apply_points(obj, positions, chest_weights):
        hips = obj.vertex_groups['Hips']
        chest = obj.vertex_groups.new(name='Chest')
        hips_skin = posed['Hips'] @ obj.matrix_world
        chest_skin = posed['Chest'] @ obj.matrix_world
        for vertex, point, weight in zip(obj.data.vertices, positions, chest_weights, strict=True):
            skin = hips_skin * (1 - weight) + chest_skin * weight
            vertex.co = skin.inverted() @ point
            if weight > 0:
                chest.add([vertex.index], weight, 'REPLACE')
                hips.add([vertex.index], 1 - weight, 'REPLACE')
        obj.data.update()

    belt = scene.objects['Girdle | broad worn leather']
    original = source_points(belt)
    if len(original) != STATIONS * len(ROWS):
        raise ValueError('Unexpected belt topology')
    new_rows = [ring_points(offset, .0052 if i in (0, 3) else .0071)
                for i, offset in enumerate(ROWS)]
    belt_bottom = loop_sampler(new_rows[0])
    original_middle = loop_sampler([(original[STATIONS + i] + original[2 * STATIONS + i]) * .5 for i in range(STATIONS)])
    new_middle = loop_sampler([(a + b) * .5 for a, b in zip(new_rows[1], new_rows[2], strict=True)])
    apply_points(belt, [point for row in new_rows for point in row], [1] * len(original))

    thighs = []
    for obj in scene.objects:
        if obj.name.startswith('Thigh '):
            evaluated = obj.evaluated_get(depsgraph)
            thighs.append(BVHTree.FromPolygons(
                [evaluated.matrix_world @ v.co for v in evaluated.data.vertices],
                [tuple(p.vertices) for p in evaluated.data.polygons]))

    def drape_over_thighs(point, margin):
        # The panels are outside the new breeches, but remain fixed at the
        # waist. Offset their drape in a strip just below the attachment.
        blend = smoothstep((1.099 - point.z) / .046)
        if not blend or not thighs:
            return point
        angle = azimuth(point)
        axis = Vector((*radial(angle), 0))
        # Neighbouring rays catch the ends of lames that sit between fabric
        # vertices. Give the cloth room around the edge as well as the face.
        radius = 0
        for turn, rise in ((0, 0), (-.045, 0), (.045, 0), (0, -.009), (0, .009)):
            direction = Vector((*radial(angle + turn), 0))
            center = Vector((*CENTER, point.z + rise))
            origin = center + .37 * direction
            hits = [hit for tree in thighs if (hit := tree.ray_cast(origin, -direction, .35)[0]) is not None]
            radius = max(radius, max(((hit - center).dot(direction) for hit in hits), default=0))
        offset = radius + margin - (point.xy - CENTER).length
        return point + max(0, offset) * blend * axis

    def clear_contact_faces(obj, positions):
        faces = [tuple(poly.vertices) for poly in obj.data.polygons]
        for _ in range(6):
            fabric = BVHTree.FromPolygons(positions, faces)
            contact = {i for plate in thighs for i, _ in fabric.overlap(plate)}
            if not contact:
                break
            nearby = {v for i in contact for v in faces[i]}
            for index in nearby:
                point = positions[index]
                if point.z < 1.04:
                    positions[index] = point + .006 * Vector((*radial(azimuth(point)), 0))

    for obj in scene.objects:
        if obj.type != 'MESH' or obj == belt:
            continue
        if obj.name.startswith('Madder tabard |'):
            points = source_points(obj)
            top = loop_sampler([p for p in points if p.z >= 1.115])
            positions, weights = [], []
            for p in points:
                angle = azimuth(p)
                anchor = belt_bottom(angle)
                inside = radial(angle) * .0028
                anchor -= Vector((*inside, 0))
                anchor.z += .010
                blend = smoothstep((p.z - .97) / (1.115 - .97))
                positions.append(drape_over_thighs(p + (anchor - top(angle)) * blend, .017))
                weights.append(blend)
            if thighs:
                clear_contact_faces(obj, positions)
            apply_points(obj, positions, weights)
        elif obj.name.startswith(('Girdle |', 'Girdle buckle |', 'Flank | leather tasset', 'Tasset | nail')):
            points = source_points(obj)
            rigid = obj.name.startswith(('Girdle buckle |', 'Girdle | stud', 'Girdle | pendant rivet', 'Tasset | nail'))
            center = sum(points, Vector()) / len(points)
            angles = [azimuth(center) if rigid else azimuth(p) for p in points]
            positions = [point + new_middle(angle) - original_middle(angle)
                         for point, angle in zip(points, angles, strict=True)]
            if obj.name.startswith('Flank | leather tasset'):
                positions = [drape_over_thighs(point, .010) for point in positions]
            if obj.name.startswith('Tasset | nail'):
                center = sum(positions, Vector()) / len(positions)
                delta = drape_over_thighs(center, .012) - center
                positions = [point + delta for point in positions]
            apply_points(obj, positions, [1] * len(positions))

    scene['belt_fitted_to_cuirass'] = True
    bpy.context.view_layer.update()
    checks = []
    for point in new_rows[3]:
        direction = (point.xy - CENTER).normalized()
        expected = metal_radius(direction, point.z)
        if expected is not None:
            checks.append((point.xy - CENTER).length - expected)
    return {'stations': len(checks), 'top_belt_offset_m': [min(checks), max(checks)],
            'hem_heights_m': [min(hems), max(hems)]}
