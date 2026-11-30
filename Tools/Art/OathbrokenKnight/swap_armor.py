"""Put the current armor from OathbrokenKnight.blend on the motion rig.

Run before greatsword_mixamo.py in the same Blender session:
  blender -b SourceArt/Original/OathbrokenKnight/OathbrokenKnight-Motion.blend
      --python Tools/Art/OathbrokenKnight/swap_armor.py
      --python Tools/Art/OathbrokenKnight/greatsword_mixamo.py -- <downloads> <out>

Both rigs share the same rest pose for every common bone; the motion rig only
adds SwordSocket. Each skinned mesh of the motion file is replaced by the
armor file's mesh at the same place relative to the rig. The greatsword in the
armor file is skinned to Hand_R; it is moved to SwordSocket, as before.
"""
from pathlib import Path

import bpy

ROOT = Path.cwd()
ARMOR = ROOT / 'SourceArt/Original/OathbrokenKnight/OathbrokenKnight.blend'

scene = bpy.context.scene
rig = next(obj for obj in scene.objects if obj.type == 'ARMATURE')


def skinned(objects, armature):
    return [obj for obj in objects if obj and obj.type == 'MESH'
            and any(mod.type == 'ARMATURE' and mod.object == armature for mod in obj.modifiers)]


old = skinned(scene.objects, rig)
old_meshes = {obj.data for obj in old}
old_materials = {slot.material for obj in old for slot in obj.material_slots if slot.material}
for obj in old:
    bpy.data.objects.remove(obj)
for mesh in old_meshes:
    if mesh.users == 0:
        bpy.data.meshes.remove(mesh)
for material in old_materials:
    if material.users == 0:
        bpy.data.materials.remove(material)

with bpy.data.libraries.load(str(ARMOR), link=False) as (source, loaded):
    loaded.objects = list(source.objects)
loaded = [obj for obj in loaded.objects if obj]
armor_rig = next(obj for obj in loaded if obj.type == 'ARMATURE')
new = skinned(loaded, armor_rig)
to_motion = rig.matrix_world @ armor_rig.matrix_world.inverted()
for obj in new:
    world = to_motion @ obj.matrix_world
    scene.collection.objects.link(obj)
    for mod in obj.modifiers:
        if mod.type == 'ARMATURE':
            mod.object = rig
    obj.parent = rig
    obj.matrix_world = world
    if obj.name.startswith('Greatsword |'):
        if [group.name for group in obj.vertex_groups] != ['Hand_R']:
            raise ValueError(f'{obj.name} is expected to be skinned to Hand_R only')
        obj.vertex_groups['Hand_R'].name = 'SwordSocket'
for obj in loaded:
    if obj not in new:
        bpy.data.objects.remove(obj)

stale = sorted({slot.material.name for obj in new for slot in obj.material_slots
                if slot.material and slot.material.name[-4:-3] == '.' and slot.material.name[-3:].isdigit()})
print(f'swap_armor: {len(old)} meshes replaced by {len(new)}; suffixed materials {stale}', flush=True)
if stale:
    raise ValueError(f'Materials were renamed on load: {stale}')
