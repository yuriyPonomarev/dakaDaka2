"""Stage the Ember Keeper and its fireball for Unity.

    blender -b --factory-startup --python Tools/Art/EmberKeeper/unity_stage.py

Copies the verified animated FBX files into the Unity art folder and writes what the
Unity import (import_unity.csx) needs to rebuild the Blender materials as URP Lit:
one PNG per painted material and materials.json with colour, metal, roughness,
emission and alpha (below 1 the material is see-through). Run export.py -- --animated
and fireball.py first.
"""
import json
import re
import shutil
from pathlib import Path

import bpy

ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT / 'SourceArt/Original/EmberKeeper'
UNITY = ROOT / 'Assets/Emberdelve/Art/Models/Original/EmberKeeper'
FILES = {'EmberKeeper-Animated': 'EmberKeeper', 'EmberKeeper-Fireball': 'EmberKeeperFireball'}


def asset_name(name):
    """'Ember | soot-black hood wool' -> 'SootBlackHoodWool': a file name Unity and Windows accept."""
    words = re.split(r'[^A-Za-z0-9]+', name.split('|')[-1])
    return ''.join(w[:1].upper() + w[1:] for w in words if w)


(UNITY / 'Textures').mkdir(parents=True, exist_ok=True)
rows = {}
for stem, target in FILES.items():
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE / (stem + '.blend')))
    used = []
    for obj in bpy.data.objects:
        if obj.type == 'MESH' and obj.find_armature() is not None:
            for slot in obj.material_slots:
                if slot.material and slot.material not in used:
                    used.append(slot.material)
    for mat in used:
        shader = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        colour = shader.inputs['Base Color']
        row = {'name': mat.name, 'asset': asset_name(mat.name), 'color': [round(x, 4) for x in colour.default_value[:3]],
               'metallic': round(shader.inputs['Metallic'].default_value, 3),
               'roughness': round(shader.inputs['Roughness'].default_value, 3),
               'emission': [round(x, 4) for x in shader.inputs['Emission Color'].default_value[:3]],
               'emission_strength': round(shader.inputs['Emission Strength'].default_value, 3),
               'alpha': round(shader.inputs['Alpha'].default_value, 3), 'texture': None,
               'used_by': [target]}
        if colour.is_linked and colour.links[0].from_node.type == 'TEX_IMAGE' and colour.links[0].from_node.image:
            picture = colour.links[0].from_node.image
            row['texture'] = row['asset'] + '.png'
            copy = picture.copy()                      # leave the source file's image untouched
            copy.file_format = 'PNG'
            copy.filepath_raw = str(UNITY / 'Textures' / row['texture'])
            copy.save()
            row['texture_size'] = list(picture.size)
        known = rows.get(mat.name)
        if known:
            same = {k: v for k, v in known.items() if k != 'used_by'} == {k: v for k, v in row.items() if k != 'used_by'}
            assert same, 'material %s differs between the files' % mat.name
            known['used_by'].append(target)
        else:
            rows[mat.name] = row
    shutil.copyfile(SOURCE / (stem + '.fbx'), UNITY / (target + '.fbx'))
    print('STAGED', target + '.fbx', (UNITY / (target + '.fbx')).stat().st_size, 'bytes,', len(used), 'materials', flush=True)

assert len({r['asset'] for r in rows.values()}) == len(rows), 'two materials share a Unity name'
(SOURCE / 'materials.json').write_text(json.dumps(list(rows.values()), indent=1, ensure_ascii=False), encoding='utf-8')
for row in rows.values():
    print('MATERIAL %-34s %-26s tex=%s emit=%s' % (row['name'], row['asset'], row['texture'], row['emission_strength']), flush=True)
print('MATERIALS', len(rows), flush=True)
