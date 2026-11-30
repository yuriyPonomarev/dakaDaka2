"""Author an original game-asset smoke fixture. Run from Blender."""
import argparse
import math
from pathlib import Path
import sys

import bpy


def material(name, rgba, metallic, roughness):
    result = bpy.data.materials.new(name)
    result.diffuse_color = rgba
    result.use_nodes = True
    shader = result.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = rgba
    shader.inputs["Metallic"].default_value = metallic
    shader.inputs["Roughness"].default_value = roughness
    return result


def rings(name, sections, sides, surface):
    vertices = [
        (width * math.cos(i * math.tau / sides), depth * math.sin(i * math.tau / sides), z)
        for z, width, depth in sections
        for i in range(sides)
    ]
    faces = [tuple(reversed(range(sides)))]
    for level in range(len(sections) - 1):
        for i in range(sides):
            j = (i + 1) % sides
            a = level * sides
            faces.append((a + i, a + j, a + j + sides, a + i + sides))
    start = (len(sections) - 1) * sides
    faces.append(tuple(range(start, start + sides)))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(surface)
    return obj


def unwrap(parts):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in parts:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.mode_set(mode="EDIT")
    try:
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(island_margin=0.017)
    finally:
        bpy.ops.object.mode_set(mode="OBJECT")


def bind_and_animate(parts):
    rig_data = bpy.data.armatures.new("FixtureRig")
    rig = bpy.data.objects.new("FixtureRig", rig_data)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    grip = rig_data.edit_bones.new("Grip")
    grip.head = (0, 0, 0)
    grip.tail = (0, 0, 0.18)
    pivot = rig_data.edit_bones.new("DisplayPivot")
    pivot.head = grip.tail
    pivot.tail = (0, 0, 0.65)
    pivot.parent = grip
    bpy.ops.object.mode_set(mode="OBJECT")
    for obj in parts:
        obj.parent = rig
        weights = obj.vertex_groups.new(name="DisplayPivot" if obj.name == "Blade" else "Grip")
        weights.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
        skin = obj.modifiers.new("Fixture skin", "ARMATURE")
        skin.object = rig

    control = rig.pose.bones["Grip"]
    control.rotation_mode = "XYZ"
    for frame, degrees in ((1, 0), (9, -32), (16, 30), (24, 14), (36, 0)):
        control.rotation_euler.z = math.radians(degrees)
        control.keyframe_insert(data_path="rotation_euler", frame=frame)
    rig.animation_data.action.name = "FixtureSweep"
    return rig


def build(output):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene.frame_start, scene.frame_end = 1, 36
    scene.render.fps = 24
    steel = material("Steel", (0.24, 0.30, 0.35, 1.0), 0.65, 0.34)
    bronze = material("Dark bronze", (0.26, 0.13, 0.055, 1.0), 0.58, 0.43)
    leather = material("Oxide leather", (0.14, 0.033, 0.026, 1.0), 0.03, 0.69)
    parts = [
        rings("Blade", [(0.045, 0.051, 0.012), (0.17, 0.044, 0.008),
                        (0.65, 0.033, 0.006), (0.83, 0.022, 0.004),
                        (0.92, 0.002, 0.0014)], 8, steel),
        rings("Crossguard", [(0.035, 0.124, 0.022), (0.046, 0.139, 0.030),
                             (0.066, 0.126, 0.024)], 8, bronze),
        rings("Grip", [(-0.147, 0.018, 0.015), (-0.126, 0.024, 0.018),
                        (-0.012, 0.023, 0.018), (0.042, 0.018, 0.015)], 8, leather),
        rings("Pommel", [(-0.195, 0.014, 0.013), (-0.180, 0.034, 0.021),
                          (-0.156, 0.033, 0.021), (-0.133, 0.021, 0.015)], 8, bronze),
    ]
    unwrap(parts)
    rig = bind_and_animate(parts)
    scene.frame_set(1)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in [rig, *parts]:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.wm.save_as_mainfile(filepath=str(output / "FixtureSword.blend"))
    bpy.ops.export_scene.fbx(
        filepath=str(output / "FixtureSword.fbx"), use_selection=True,
        axis_forward="-Z", axis_up="Y", add_leaf_bones=False,
        bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
    )
    bpy.ops.export_scene.gltf(
        filepath=str(output / "FixtureSword.glb"), export_format="GLB", use_selection=True,
    )


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path)
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
args.output.resolve().mkdir(parents=True, exist_ok=True)
build(args.output.resolve())
