"""Compose the loot chest review sheets from the renders written by build.py.

Run from the checkout root after build.py:
    "/c/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup --python Tools/Art/LootChests/review.py
Writes Logs/acceptance/loot-chests/Sheet-<Name>.png: three-quarter, front, side, back and open views in one row.
"""
from pathlib import Path

import bpy
import numpy as np

ROOT = Path.cwd()
PROOF = ROOT / 'Logs/acceptance/loot-chests'


def load(path):
    picture = bpy.data.images.load(str(path))
    width, height = picture.size
    pixels = np.empty(width * height * 4, dtype=np.float32)
    picture.pixels.foreach_get(pixels)
    bpy.data.images.remove(picture)
    return pixels.reshape(height, width, 4)[::-1, :, :3]


def fit(picture, height):
    source_h, source_w = picture.shape[:2]
    width = round(source_w * height / source_h)
    rows = np.linspace(0, source_h, height + 1).astype(int)
    cols = np.linspace(0, source_w, width + 1).astype(int)
    out = np.empty((height, width, 3), dtype=np.float32)
    for j in range(height):
        band = picture[rows[j]:max(rows[j] + 1, rows[j + 1])].mean(axis=0)
        for i in range(width):
            out[j, i] = band[cols[i]:max(cols[i] + 1, cols[i + 1])].mean(axis=0)
    return out


def sheet(name, sources, height=560, gap=10, paper=(.93, .91, .87)):
    tiles = [fit(load(path), height) for path in sources]
    width = sum(t.shape[1] for t in tiles) + gap * (len(tiles) + 1)
    canvas = np.empty((height + 2 * gap, width, 3), dtype=np.float32)
    canvas[:] = paper
    x = gap
    for tile in tiles:
        canvas[gap:gap + height, x:x + tile.shape[1]] = tile
        x += tile.shape[1] + gap
    rgba = np.dstack((canvas[::-1], np.ones(canvas.shape[:2], dtype=np.float32)))
    result = bpy.data.images.new(name, width=width, height=canvas.shape[0], alpha=False)
    result.pixels.foreach_set(rgba.ravel())
    scene = bpy.context.scene
    scene.view_settings.view_transform = 'Standard'
    result.save_render(str(PROOF / name), scene=scene)
    bpy.data.images.remove(result)
    print('SHEET', PROOF / name, width, canvas.shape[0], flush=True)


for chest in ('SupplyChest', 'EmberChest', 'SealedChest', 'JewelerCache'):
    sheet('Sheet-%s.png' % chest, [PROOF / ('%s-%s.png' % (chest, view)) for view in
                                   ('1-ThreeQuarter', '2-Front', '3-Side', '4-Back', '5-Open')])
