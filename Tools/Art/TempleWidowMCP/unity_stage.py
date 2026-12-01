"""Stage the Temple Widow (MCP study) for Unity.

    blender -b --factory-startup --python-exit-code 9 --python Tools/Art/TempleWidowMCP/unity_stage.py

Copies the verified FBX (export.py) into Assets/Emberdelve/Art/Models/Original/TempleWidow and writes
materials.json next to the source with what import_unity.csx needs to rebuild each Blender material as
URP Lit: colour, metal, roughness, the base colour, normal and roughness maps, and whether the alpha of
the base colour cuts holes (the aged hood and mantle).
"""
import json
import re
import shutil
from pathlib import Path

import bpy

ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT / 'SourceArt/Original/TempleWidowMCP'
UNITY = ROOT / 'Assets/Emberdelve/Art/Models/Original/TempleWidow'
(UNITY / 'Textures').mkdir(parents=True, exist_ok=True)


def asset_name(name):
    """'TW_Hood_Aged' -> 'TempleWidowHoodAged', 'DungeonSkeleton_Albedo' -> 'TempleWidowDungeonSkeletonAlbedo'."""
    words = [w for w in re.split(r'[^A-Za-z0-9]+', name) if w and w != 'TW']
    return 'TempleWidow' + ''.join(w[:1].upper() + w[1:] for w in words)


def image_behind(socket):
    """The image feeding a socket directly or through a normal map / separate / math node, if any."""
    if not socket.is_linked:
        return None
    node = socket.links[0].from_node
    for _ in range(4):
        if node.type == 'TEX_IMAGE':
            return node.image
        nxt = next((i for i in node.inputs if i.is_linked), None)
        if nxt is None:
            return None
        node = nxt.links[0].from_node
    return None


def save_png(picture, file):
    on_disk = Path(bpy.path.abspath(picture.filepath)) if picture.filepath else None
    if picture.packed_file is None and on_disk and on_disk.suffix.lower() == '.png' and on_disk.exists():
        shutil.copyfile(on_disk, UNITY / 'Textures' / file)     # the aged cloth maps are PNG files beside the source
        return file
    copy = picture.copy()                                  # a packed image: leave the source image untouched
    copy.file_format = 'PNG'
    copy.filepath_raw = str(UNITY / 'Textures' / file)
    copy.save()
    bpy.data.images.remove(copy)
    return file


bpy.ops.wm.open_mainfile(filepath=str(SOURCE / 'TempleWidowMCP.blend'), use_scripts=False)
rig = bpy.data.objects['Skeleton_v4']
used = []
for obj in bpy.data.objects:
    if obj.type == 'MESH' and obj.find_armature() is rig:
        for slot in obj.material_slots:
            if slot.material and slot.material not in used:
                used.append(slot.material)
rows = []
for mat in used:
    shader = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    asset = asset_name(mat.name)
    row = {'name': mat.name, 'asset': asset, 'metallic': round(shader.inputs['Metallic'].default_value, 3),
           'roughness': round(shader.inputs['Roughness'].default_value, 3), 'color': None, 'base_map': None,
           'normal_map': None, 'roughness_map': None, 'cutout': shader.inputs['Alpha'].is_linked,
           'double_sided': not mat.use_backface_culling}
    colour = shader.inputs['Base Color']
    base = image_behind(colour)
    if base is not None:
        row['base_map'] = save_png(base, asset + '_BaseColor.png')
        row['texture_size'] = list(base.size)
    else:
        row['color'] = [round(x, 4) for x in colour.default_value[:3]]
    normal = image_behind(shader.inputs['Normal'])
    if normal is not None:
        row['normal_map'] = save_png(normal, asset + '_Normal.png')
    rough = image_behind(shader.inputs['Roughness'])
    if rough is not None:
        row['roughness_map'] = save_png(rough, asset + '_Roughness.png')
    rows.append(row)
    print('MATERIAL', json.dumps(row), flush=True)

shutil.copyfile(SOURCE / 'TempleWidowMCP.fbx', UNITY / 'TempleWidow.fbx')
(SOURCE / 'materials.json').write_text(json.dumps(rows, indent=1), encoding='utf-8')
print('STAGED', (UNITY / 'TempleWidow.fbx').stat().st_size, 'bytes,', len(rows), 'materials', flush=True)
