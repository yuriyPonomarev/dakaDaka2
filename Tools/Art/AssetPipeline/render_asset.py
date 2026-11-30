"""Render a .blend asset from several views, with optional video and Cycles GPU."""
import argparse
from pathlib import Path
import sys

import bpy
from mathutils import Vector


VIEWS = {
    "front": (0, -1, 0), "back": (0, 1, 0), "left": (-1, 0, 0),
    "right": (1, 0, 0), "top": (0, 0, 1), "bottom": (0, 0, -1),
    "three-quarter": (0.5, -1, 0.25), "rear-three-quarter": (-0.5, 1, 0.25),
}


def aim(obj, point):
    obj.rotation_euler = (point - obj.location).to_track_quat("-Z", "Y").to_euler()


def add_light(name, scene, origin, offset, distance, power, color):
    data = bpy.data.lights.new(name, "AREA")
    data.energy = power * distance ** 2
    data.color = color
    data.shape = "DISK"
    data.size = distance
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    obj.location = origin + Vector(offset) * distance
    aim(obj, origin)


def bounds(scene):
    graph = bpy.context.evaluated_depsgraph_get()
    points = [
        obj.matrix_world @ Vector(corner)
        for source in scene.objects if source.type == "MESH" and not source.hide_render
        for obj in [source.evaluated_get(graph)] for corner in obj.bound_box
    ]
    if not points:
        raise ValueError("The source scene has no renderable mesh")
    low = Vector(map(min, zip(*points)))
    high = Vector(map(max, zip(*points)))
    return (low + high) / 2, max(high - low)


def configure_gpu(scene, backend):
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 8
    scene.cycles.use_denoising = True
    scene.cycles.device = "GPU"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = backend
    prefs.refresh_devices()
    devices = [device for device in prefs.devices if device.type == backend]
    if not devices:
        raise RuntimeError(f"No {backend} device was detected")
    for device in prefs.devices:
        device.use = device.type == backend
    print(backend, [device.name for device in devices])



def review_material(scene, mode, size):
    if mode == "material":
        return
    neutral = bpy.data.materials.new("Review clay" if mode == "clay" else "Review wire")
    neutral.diffuse_color = (0.48, 0.45, 0.42, 1) if mode == "clay" else (0.30, 0.70, 0.80, 1)
    bpy.context.view_layer.material_override = neutral
    if mode == "wireframe":
        for obj in scene.objects:
            if obj.type == "MESH" and not obj.hide_render:
                wire = obj.modifiers.new("Review wireframe", "WIREFRAME")
                wire.thickness = size / 650
                wire.use_replace = True
                wire.use_boundary = True

def run(args):
    bpy.ops.wm.open_mainfile(filepath=str(args.source.resolve()), load_ui=False, use_scripts=False)
    scene = bpy.context.scene
    scene.frame_set(args.frame if args.frame is not None else scene.frame_start)
    center, size = bounds(scene)
    if size <= 0:
        raise ValueError("The source bounds are empty")
    for obj in scene.objects:
        if obj.type == "LIGHT":
            obj.hide_render = True
    review_material(scene, args.mode, size)
    scene.world = bpy.data.worlds.new("Review background")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.065, 0.085, 0.11, 1)
    background.inputs["Strength"].default_value = 0.4
    add_light("Key", scene, center, (-0.9, -1.5, 1.3), size, 170, (1, 0.82, 0.65))
    add_light("Fill", scene, center, (1.2, -0.5, 0.3), size, 75, (0.58, 0.75, 1))
    add_light("Rim", scene, center, (0.8, 1, 1), size, 200, (0.80, 0.88, 1))
    camera = bpy.data.objects.new("Asset review", bpy.data.cameras.new("Asset review"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = size * 1.38
    if args.perspective:
        camera.data.type = "PERSP"
        camera.data.lens = 78
    camera.data.clip_start = size / 1500
    camera.data.clip_end = size * 20
    scene.render.engine = "BLENDER_EEVEE"
    if args.gpu:
        configure_gpu(scene, args.gpu)
    scene.render.resolution_x = scene.render.resolution_y = args.size
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    if hasattr(scene.render.image_settings, "media_type"):
        scene.render.image_settings.media_type = "IMAGE"
    scene.render.image_settings.file_format = "PNG"
    scene.render.use_file_extension = True
    args.output.mkdir(parents=True, exist_ok=True)
    frames = args.frames or [scene.frame_current]
    for frame in frames:
        scene.frame_set(frame)
        for view in args.views:
            camera.location = center + Vector(VIEWS[view]).normalized() * size * 3.4
            aim(camera, center)
            suffix = f"-{frame:04d}" if args.frames else ""
            scene.render.filepath = str(args.output / (view + suffix + ".png"))
            bpy.ops.render.render(write_still=True)
    if args.video:
        if scene.frame_end <= scene.frame_start:
            raise ValueError("Video requires a range of at least two frames")
        camera.location = center + Vector(VIEWS["three-quarter"]).normalized() * size * 3.4
        aim(camera, center)
        if hasattr(scene.render.image_settings, "media_type"):
            scene.render.image_settings.media_type = "VIDEO"
        scene.render.image_settings.file_format = "FFMPEG"
        scene.render.ffmpeg.format = "MPEG4"
        scene.render.ffmpeg.codec = "H264"
        scene.render.filepath = str(args.output / "animation-")
        bpy.ops.render.render(animation=True)


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("source", type=Path)
parser.add_argument("output", type=lambda p: Path(p).resolve())
parser.add_argument("--views", choices=VIEWS, nargs="+", default=[view for view in VIEWS if view != "bottom"])
parser.add_argument("--size", type=int, default=512)
pose = parser.add_mutually_exclusive_group()
pose.add_argument("--frame", type=int)
pose.add_argument("--frames", type=int, nargs="+")
parser.add_argument("--mode", choices=["material", "clay", "wireframe"], default="material")
parser.add_argument("--perspective", action="store_true")
parser.add_argument("--video", action="store_true")
parser.add_argument("--gpu", choices=["CUDA", "OPTIX"])
run(parser.parse_args(sys.argv[sys.argv.index("--") + 1:]))
