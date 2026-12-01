"""Review renders for skeleton-roster motion: contact sheets and labelled reels.

Run inside Blender. Front is -Y, up is +Z (the v4 rig convention).
"""
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

VIEWS = {
    'front': Vector((0, -1, .12)),
    'three_quarter': Vector((-.75, -1, .22)),
    'side': Vector((-1, 0, .10)),
    'back_three_quarter': Vector((-.8, .9, .25)),
}


def setup_render(scene, width, height, samples=8):
    for engine in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT'):
        try:
            scene.render.engine = engine
            break
        except TypeError:
            continue
    scene.render.resolution_x, scene.render.resolution_y = width, height
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.film_transparent = False
    try:
        scene.eevee.taa_render_samples = samples
    except AttributeError:
        pass


def review_camera(scene, name='Motion review'):
    cam = bpy.data.objects.get(name)
    if cam is None:
        cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
        scene.collection.objects.link(cam)
    cam.data.type = 'ORTHO'
    scene.camera = cam
    return cam


def aim(cam, target, direction, scale, distance=7.0):
    direction = direction.normalized()
    cam.location = target + direction * distance
    cam.rotation_euler = (-direction).to_track_quat('-Z', 'Y').to_euler()
    cam.data.ortho_scale = scale


def render_to_array(scene, path):
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(str(path), check_existing=False)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    return px.reshape(h, w, 4)


def save_array(arr, path):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(Path(path).stem, w, h, alpha=True)
    img.pixels.foreach_set(np.ascontiguousarray(arr, dtype=np.float32).ravel())
    img.filepath_raw = str(path)
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def contact_sheet(cells, columns, path):
    """cells: list of HxWx4 arrays (bottom-up rows as Blender stores them)."""
    h, w = cells[0].shape[:2]
    rows = (len(cells) + columns - 1) // columns
    sheet = np.ones((rows * h, columns * w, 4), dtype=np.float32) * .08
    sheet[..., 3] = 1
    for i, cell in enumerate(cells):
        r, c = divmod(i, columns)
        y0 = (rows - 1 - r) * h
        sheet[y0:y0 + h, c * w:(c + 1) * w] = cell
    save_array(sheet, path)


def label_strip(text_rows, width, height):
    """Plain dark strip; labels are written by the reel's text strips instead."""
    arr = np.zeros((height, width, 4), dtype=np.float32)
    arr[..., 3] = 1
    return arr
