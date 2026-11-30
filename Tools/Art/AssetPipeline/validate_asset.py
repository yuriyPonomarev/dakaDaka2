"""Measure a Blender, FBX or GLB asset and write JSON for review."""
import argparse
from collections import Counter
import itertools
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector


def positive_uv_overlap(first, second):
    for triangle in (first, second):
        for a, b in zip(triangle, triangle[1:] + triangle[:1]):
            axis = (a.y - b.y, b.x - a.x)
            norm = math.hypot(*axis)
            if norm < 1e-12:
                continue
            x = [point.x * axis[0] + point.y * axis[1] for point in first]
            y = [point.x * axis[0] + point.y * axis[1] for point in second]
            if min(max(x), max(y)) - max(min(x), min(y)) <= norm * 1e-7:
                return False
    return True


def uv_report(mesh):
    layer = mesh.uv_layers.active
    if layer is None:
        return {"layer": None}
    triangles = [tuple(layer.uv[index].vector.copy() for index in t.loops)
                 for t in mesh.loop_triangles]
    valid = []
    degenerate = 0
    for uv in triangles:
        if abs((uv[1] - uv[0]).cross(uv[2] - uv[0])) <= 1e-12:
            degenerate += 1
            continue
        xs, ys = zip(*uv)
        valid.append((min(xs), max(xs), min(ys), max(ys), uv))
    active = []
    overlaps = 0
    for low, high, bottom, top, uv in sorted(valid, key=lambda entry: entry[0]):
        active = [entry for entry in active if entry[0] > low + 1e-7]
        for right, other_bottom, other_top, other_uv in active:
            if min(top, other_top) > max(bottom, other_bottom) + 1e-7:
                overlaps += positive_uv_overlap(uv, other_uv)
        active.append((high, bottom, top, uv))
    return {
        "layer": layer.name,
        "degenerate_triangles": degenerate,
        "overlapping_pairs": overlaps,
        "outside_unit_square_corners": sum(
            min(v) < -1e-6 or max(v) > 1 + 1e-6
            for v in itertools.chain.from_iterable(triangles)
        ),
    }


def weights_report(obj):
    armatures = [mod.object for mod in obj.modifiers if mod.type == "ARMATURE" and mod.object]
    if not armatures:
        return None
    bone_names = {bone.name for arm in armatures for bone in arm.data.bones if bone.use_deform}
    groups = {group.index for group in obj.vertex_groups if group.name in bone_names}
    totals = [[g.weight for g in vertex.groups if g.group in groups and g.weight > 0]
              for vertex in obj.data.vertices]
    return {
        "unweighted": sum(not weights for weights in totals),
        "unnormalized": sum(abs(sum(weights) - 1) > 0.001 for weights in totals),
        "max_influences": max(map(len, totals), default=0),
    }


def mesh_report(obj, check_uv):
    mesh = obj.data
    mesh.calc_loop_triangles()
    edge_uses = Counter(key for face in mesh.polygons for key in face.edge_keys)
    shared_directions = Counter(
        key for face in mesh.polygons
        for key in zip(tuple(face.vertices), tuple(face.vertices[1:]) + tuple(face.vertices[:1]))
    )
    incidence = Counter(edge_uses[tuple(sorted(edge.vertices))] for edge in mesh.edges)
    coordinates = {tuple(round(component, 6) for component in v.co) for v in mesh.vertices}
    images = {node.image.name: tuple(node.image.size) for mat in mesh.materials
              if mat and mat.node_tree for node in mat.node_tree.nodes
              if node.type == "TEX_IMAGE" and node.image}
    signed_volume = sum(
        mesh.vertices[t.vertices[0]].co.dot(
            mesh.vertices[t.vertices[1]].co.cross(mesh.vertices[t.vertices[2]].co)
        ) for t in mesh.loop_triangles
    ) / 6
    return {
        "name": obj.name, "vertices": len(mesh.vertices),
        "triangles": len(mesh.loop_triangles),
        "degenerate_triangles": sum(tri.area <= 1e-11 for tri in mesh.loop_triangles),
        "coincident_vertices": len(mesh.vertices) - len(coordinates),
        "loose_edges": incidence[0], "boundary_edges": incidence[1],
        "edges_sharing_more_than_two_faces": sum(n for k, n in incidence.items() if k > 2),
        "inconsistent_winding_edges": sum(
            count == 2 and (shared_directions[key] == 2 or shared_directions[key[::-1]] == 2)
            for key, count in edge_uses.items()
        ),
        "signed_volume_local": signed_volume,
        "zero_normals": sum(v.normal.length_squared < 0.5 for v in mesh.vertices),
        "materials": [mat.name for mat in mesh.materials if mat],
        "textures": images,
        "uv": uv_report(mesh) if check_uv else {"layer": mesh.uv_layers.active.name if mesh.uv_layers.active else None},
        "weights": weights_report(obj), "local_scale": list(obj.scale),
        "origin_world": list(obj.matrix_world.translation),
        "negative_transform": obj.matrix_world.to_3x3().determinant() <= 0,
    }


def load(source):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if source.suffix.lower() == ".blend":
        bpy.ops.wm.open_mainfile(filepath=str(source), load_ui=False, use_scripts=False)
    elif source.suffix.lower() == ".fbx":
        bpy.ops.import_scene.fbx(filepath=str(source))
    elif source.suffix.lower() == ".glb":
        bpy.ops.import_scene.gltf(filepath=str(source))
    else:
        raise ValueError("Expected a .blend, .fbx or .glb")


def run(args):
    load(args.source.resolve())
    scene = bpy.context.scene
    rigs = [obj for obj in scene.objects if obj.type == "ARMATURE"]
    if rigs:
        bpy.context.view_layer.update()
    rest_locations = [rig.data.pose_position for rig in rigs]
    for rig in rigs:
        rig.data.pose_position = "REST"
    bpy.context.view_layer.update()
    meshes = [obj for obj in scene.objects if obj.type == "MESH"]
    reports = [mesh_report(obj, not args.skip_uv_overlap) for obj in meshes]
    points = [obj.matrix_world @ v.co for obj in meshes for v in obj.data.vertices]
    dimensions = list(Vector(map(max, zip(*points))) - Vector(map(min, zip(*points)))) if points else []
    for rig, position in zip(rigs, rest_locations):
        rig.data.pose_position = position
    unit_scale = scene.unit_settings.scale_length
    total = sum(m["triangles"] for m in reports)
    issues = []
    if not total:
        issues.append("No renderable triangles")
    if args.max_triangles is not None and total > args.max_triangles:
        issues.append(f"Triangle count {total} exceeds {args.max_triangles}")
    if args.fixture and (not rigs or not bpy.data.actions):
        issues.append("Fixture must have a rig and an animation")
    if args.fixture and (len(dimensions) != 3 or not 1.11 <= max(dimensions) * unit_scale <= 1.12):
        issues.append("Fixture length outside 1.11–1.12 m")
    for mesh in reports:
        checks = ["degenerate_triangles", "loose_edges", "inconsistent_winding_edges", "zero_normals", "negative_transform"]
        if args.closed:
            checks.extend(["boundary_edges", "edges_sharing_more_than_two_faces"])
            if mesh["signed_volume_local"] <= 0:
                issues.append(f'{mesh["name"]}: closed mesh has nonpositive volume')
        issues.extend(f'{mesh["name"]}: {key}={mesh[key]}' for key in checks if mesh[key])
        uv = mesh["uv"]
        if args.fixture and (not uv["layer"] or mesh["coincident_vertices"] or not mesh["weights"]):
            issues.append(f'{mesh["name"]}: fixture needs UV, distinct vertices and skinning')
        if not args.allow_uv_overlap and uv.get("overlapping_pairs"):
            issues.append(f'{mesh["name"]}: UV overlaps={uv["overlapping_pairs"]}')
        if mesh["weights"] and any(mesh["weights"][key] for key in ("unweighted", "unnormalized")):
            issues.append(f'{mesh["name"]}: unweighted vertices or unnormalized weights')
    report = {
        "schema": 1, "source": str(args.source.resolve()), "blender": bpy.app.version_string,
        "bounds_m_rest": [value * unit_scale for value in dimensions], "triangles": total,
        "material_count": len({name for m in reports for name in m["materials"]}),
        "meshes": reports,
        "rigs": [{"name": rig.name, "bones": len(rig.data.bones)} for rig in rigs],
        "clips": [{"name": action.name, "frame_range": list(action.frame_range)} for action in bpy.data.actions],
        "issues": issues,
    }
    args.report.parent.mkdir(parents=True, exist_ok=True)
    args.report.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(f"{total} triangles; bounds {report['bounds_m_rest']}; {len(issues)} issues")
    if issues:
        raise ValueError("Asset validation failed. See " + str(args.report))


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("source", type=Path)
parser.add_argument("report", type=Path)
parser.add_argument("--max-triangles", type=int)
parser.add_argument("--closed", action="store_true")
parser.add_argument("--fixture", action="store_true")
parser.add_argument("--allow-uv-overlap", action="store_true")
parser.add_argument("--skip-uv-overlap", action="store_true")
run(parser.parse_args(sys.argv[sys.argv.index("--") + 1:]))
