"""Fit the rear of the helmet around the occiput in the authored pose."""

from bisect import bisect_right

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree


def fit_helmet_nape(scene, rig):
    if scene.get('helmet_nape_fitted'):
        return None

    stations = (1.64, 1.647, 1.675, 1.738, 1.778, 1.800, 1.817, 1.855, 1.894, 1.918, 1.934)
    reductions = (.055, .055, .034, .010, .012, .020, .024, .035, .028, .014, 0)

    def smoothstep(t):
        t = min(1, max(0, t))
        return t * t * (3 - 2 * t)

    def offset(point):
        weight = smoothstep((point.y - .073) / .091)
        z = min(stations[-1], max(stations[0], point.z))
        i = min(len(stations) - 2, bisect_right(stations, z) - 1)
        t = (z - stations[i]) / (stations[i + 1] - stations[i])
        inset = reductions[i] * (1 - t) + reductions[i + 1] * t
        hem_raise = .036 * (1 - smoothstep((z - 1.645) / .111))
        return Vector((0, -inset * weight, hem_raise * weight))

    head = rig.pose.bones['Head']
    posed_head = (rig.matrix_world @ head.matrix @ head.bone.matrix_local.inverted()
                  @ rig.matrix_world.inverted())
    skull = scene.objects['AnatomicalSkeleton'].evaluated_get(bpy.context.evaluated_depsgraph_get())
    surface = BVHTree.FromPolygons(
        [skull.matrix_world @ v.co for v in skull.data.vertices],
        [tuple(poly.vertices) for poly in skull.data.polygons])
    def radial(point):
        return Vector((point.x - .029, point.y - .042, 0)).normalized()

    def preserve_clearance(mesh, points):
        corrections = [0.0] * len(points)
        mesh.calc_loop_triangles()
        for tri in mesh.loop_triangles:
            indices = tuple(tri.vertices)
            a, b, c = (points[i] for i in indices)
            normal = (b - a).cross(c - a)
            if max(a.y, b.y, c.y) < .053:
                continue
            lift = 0.0
            steps = 12
            for i in range(steps + 1):
                for j in range(steps + 1 - i):
                    p = a + (b - a) * (i / steps) + (c - a) * (j / steps)
                    axis = radial(p)
                    if p.y < .053 or normal.dot(axis) < .18 * normal.length:
                        continue
                    center = Vector((.029, .042, p.z))
                    hit = surface.ray_cast(center + axis * .24, -axis, .24)[0]
                    if hit is not None:
                        lift = max(lift, (hit - p).dot(axis) + .006)
            for index in indices:
                corrections[index] = max(corrections[index], lift)
        return [radial(point) * (.0 if lift <= 0 else 1.15 * lift)
                for point, lift in zip(points, corrections, strict=True)]

    nape_name = 'Helm | one-piece flared nape'
    crown_name = 'Helm | hammered ogival skull'
    prefixes = (nape_name, crown_name,
                'Helm | bevel of nape', 'Helm | nape rivet')
    targets = sorted(
        (obj for obj in scene.objects if obj.type == 'MESH' and obj.name.startswith(prefixes)),
        key=lambda obj: obj.name != nape_name)
    stats = {}
    for obj in targets:
        to_pose = posed_head @ obj.matrix_world
        to_mesh = to_pose.inverted()
        points = [to_pose @ v.co for v in obj.data.vertices]
        rigid = obj.name.startswith('Helm | nape rivet')
        if rigid:
            center = sum(points, Vector()) / len(points)
            shifts = [offset(center)] * len(points)
        else:
            shifts = [offset(point) for point in points]
        if obj.name in (nape_name, crown_name):
            corrections = preserve_clearance(obj.data, [p + shift for p, shift in zip(points, shifts, strict=True)])
            if obj.name == nape_name:
                nape_points, nape_corrections = points, corrections
        else:
            using = [center] * len(points) if rigid else points
            corrections = [nape_corrections[min(range(len(nape_points)),
                                               key=lambda i: (point - nape_points[i]).length_squared)]
                           for point in using]
        shifts = [shift + adjust for shift, adjust in zip(shifts, corrections, strict=True)]
        if max(s.length for s in shifts) < 1e-6:
            continue
        for vertex, point, shift in zip(obj.data.vertices, points, shifts, strict=True):
            vertex.co = to_mesh @ (point + shift)
        obj.data.update()
        stats[obj.name] = {'inset_mm': -1000 * min(s.y for s in shifts),
                           'raised_mm': 1000 * max(s.z for s in shifts)}
    scene['helmet_nape_fitted'] = True
    return stats
