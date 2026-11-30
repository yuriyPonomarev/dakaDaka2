"""Export the original packed finishes and repack the metal maps for URP Lit."""

from pathlib import Path
import sys

import bpy
import numpy as np


output = Path(sys.argv[sys.argv.index('--') + 1]).resolve()
output.mkdir(parents=True, exist_ok=True)
materials = {
    'Cuirass | rubbed gunmetal': 'cuirass',
    'Blackened iron': 'iron',
    'Burnished edges': 'edge',
    'Aged brass': 'brass',
    'Sword steel': 'sword',
    'Harness leather': 'leather',
    'Dark lining': 'lining',
    'Madder linen': 'cloth',
    'Madder linen | heraldic front': 'heraldry',
}


def packed_copy(image, name):
    if image.packed_file is None:
        raise ValueError(f'{image.name} has no packed texture')
    (output / (name + '.png')).write_bytes(image.packed_file.data)


for name, key in materials.items():
    surface = bpy.data.materials[name]
    shader = next(node for node in surface.node_tree.nodes if node.type == 'BSDF_PRINCIPLED')
    base = shader.inputs['Base Color'].links[0].from_node.image
    packed_copy(base, key + '-basecolor')
    if not shader.inputs['Metallic'].is_linked:
        continue
    packed_copy(bpy.data.images[key + '-normal'], key + '-normal')
    source = bpy.data.images[key + '-metalrough']
    width, height = source.size
    rows = np.empty(width * height * 4, dtype=np.float32)
    source.pixels.foreach_get(rows)
    pixels = rows.reshape((-1, 4))
    converted = np.ones_like(pixels)
    converted[:, 0] = pixels[:, 2]
    converted[:, 3] = 1 - pixels[:, 1]
    image = bpy.data.images.new(key + '-metallic-smoothness', width=width, height=height, alpha=True, is_data=True)
    image.pixels.foreach_set(converted.ravel())
    image.filepath_raw = str(output / (image.name + '.png'))
    image.file_format = 'PNG'
    image.save()
