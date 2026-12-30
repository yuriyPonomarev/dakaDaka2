"""Compose the review sheets of the Ember Keeper from the rendered views.

Run from the checkout root after build.py:
    blender -b --factory-startup --python Tools/Art/EmberKeeper/review.py
"""
from pathlib import Path
import shutil

import bpy
import numpy as np

ROOT = Path.cwd()
PROOF = ROOT / 'Logs/acceptance/ember-keeper'
DOCS = ROOT / 'Docs/Art/References/EmberKeeper'
CONCEPT = ROOT / 'Docs/Art/Concepts/Skeletons/Crypt-Roster-v1/01-ember-keeper.png'
DOCS.mkdir(parents=True, exist_ok=True)


def load(path):
    picture = bpy.data.images.load(str(path))
    width, height = picture.size
    pixels = np.empty(width * height * 4, dtype=np.float32)
    picture.pixels.foreach_get(pixels)
    bpy.data.images.remove(picture)
    return pixels.reshape(height, width, 4)[::-1, :, :3]       # top row first


def fit(picture, height):
    """Resample to a given height by averaging source pixels."""
    source_h, source_w = picture.shape[:2]
    width = round(source_w * height / source_h)
    rows = np.linspace(0, source_h, height + 1)
    cols = np.linspace(0, source_w, width + 1)
    out = np.empty((height, width, 3), dtype=np.float32)
    for j in range(height):
        a, b = int(rows[j]), max(int(rows[j]) + 1, int(np.ceil(rows[j + 1])))
        band = picture[a:b].mean(axis=0)
        for i in range(width):
            c, d = int(cols[i]), max(int(cols[i]) + 1, int(np.ceil(cols[i + 1])))
            out[j, i] = band[c:d].mean(axis=0)
    return out


def sheet(name, sources, height=1000, gap=12, paper=(.93, .91, .87)):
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
    result.filepath_raw = str(DOCS / name)
    result.file_format = 'PNG'
    scene = bpy.context.scene
    scene.view_settings.view_transform = 'Standard'
    result.save_render(str(DOCS / name), scene=scene)
    bpy.data.images.remove(result)
    print('SHEET', DOCS / name, width, canvas.shape[0], flush=True)


sheet('Comparison.png', [CONCEPT, PROOF / 'EmberKeeper.png', PROOF / 'Clay.png', PROOF / 'Bare-Skeleton.png'])
sheet('Views.png', [PROOF / 'EmberKeeper-Front.png', PROOF / 'EmberKeeper-Right.png',
                    PROOF / 'EmberKeeper-Back.png', PROOF / 'EmberKeeper-Left.png'])
sheet('Details.png', [PROOF / 'Detail-Hood-Brazier.png', PROOF / 'Detail-Mitten-Grip.png',
                      PROOF / 'Detail-Belt-Apron.png'], height=760)
sheet('Wire.png', [PROOF / 'Wire.png', PROOF / 'Wire-Back.png'])
# Owner reviews: the first model on the left of each pair, the current one on the right;
# the three hoods in the order they were made, front and profile.
FIRST = PROOF / 'v1-ochre-wrap'
SECOND = PROOF / 'v2-tailed-hood'
if FIRST.exists():
    sheet('Before-After.png', [FIRST / 'EmberKeeper.png', PROOF / 'EmberKeeper.png',
                               FIRST / 'EmberKeeper-Back.png', PROOF / 'EmberKeeper-Back.png'])
THIRD = PROOF / 'v3-round-hood'
SUPPLIED = ROOT / 'SourceArt/LocalOnly/References/EmberKeeper/hood-reference'
if FIRST.exists() and SECOND.exists() and THIRD.exists():
    sheet('Hood-Versions.png', [FIRST / 'Detail-Hood-Brazier.png', SECOND / 'Detail-Hood-Brazier.png',
                                THIRD / 'Detail-Hood-Brazier.png', PROOF / 'Detail-Hood-Brazier.png'], height=760)
    sheet('Hood-Versions-Profile.png', [FIRST / 'EmberKeeper-Right.png', SECOND / 'EmberKeeper-Right.png',
                                        THIRD / 'EmberKeeper-Right.png', PROOF / 'EmberKeeper-Right.png'])
FOURTH = PROOF / 'v4-supplied-hood-first-fit'
if FOURTH.exists():
    # Owner review 5: hood lower over the eyes; cloak longer, wider, fuller and one garment with the hood.
    sheet('Mantle-Before-After.png', [FOURTH / 'EmberKeeper.png', PROOF / 'EmberKeeper.png',
                                      FOURTH / 'EmberKeeper-Back.png', PROOF / 'EmberKeeper-Back.png'])
    sheet('Hood-Seat-Before-After.png', [FOURTH / 'Detail-Hood-Brazier.png', PROOF / 'Detail-Hood-Brazier.png'], height=760)
FIFTH = PROOF / 'v5-one-mantle'
if FIFTH.exists():
    # Owner review 6: the crown of the hood taken in.
    sheet('Hood-Crown-Before-After.png', [FIFTH / 'Detail-Hood-Brazier.png', PROOF / 'Detail-Hood-Brazier.png',
                                          FIFTH / 'Detail-Hood-Side.png', PROOF / 'Detail-Hood-Side.png'], height=760)
if all((SUPPLIED / name).is_file() for name in ('wire-three-quarter.png', 'wire-side.png')):
    # The owner's supplied hood as it arrived, beside the same hood on the skeleton.
    sheet('Hood-Reference.png', [SUPPLIED / 'wire-three-quarter.png', SUPPLIED / 'wire-side.png',
                                 PROOF / 'Detail-Hood-Brazier.png', PROOF / 'Detail-Hood-Side.png'], height=760)
for name in ('EmberKeeper.png',):
    shutil.copyfile(PROOF / name, DOCS / name)
