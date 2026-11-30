"""Re-import FirstPersonHands FBX and GLB and report meshes, triangles, bones, skins and clips."""
import bpy, json
from pathlib import Path
base = Path(__file__).resolve().parents[3] / 'SourceArt' / 'Original' / 'FirstPersonHands'

def clear():
    # no read_factory_settings (it wipes extension wheels on this machine)
    for ob in list(bpy.data.objects): bpy.data.objects.remove(ob, do_unlink=True)
    for blk in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.actions, bpy.data.images):
        for it in list(blk): blk.remove(it)

out = {}
for ext in ('fbx', 'glb'):
    clear()
    p = str(base / f'FirstPersonHands.{ext}')
    (bpy.ops.import_scene.fbx if ext == 'fbx' else bpy.ops.import_scene.gltf)(filepath=p)
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    arms = [o for o in bpy.context.scene.objects if o.type == 'ARMATURE']
    r = {}
    for o in meshes:
        me = o.data
        lo = [min(v.co[i] for v in me.vertices) for i in range(3)]
        hi = [max(v.co[i] for v in me.vertices) for i in range(3)]
        unweighted = sum(1 for v in me.vertices if not any(g.weight > 0 for g in v.groups))
        r[o.name] = dict(tris=sum(len(p.vertices) - 2 for p in me.polygons), mats=len(me.materials),
                         skinned=any(m.type == 'ARMATURE' for m in o.modifiers), unweighted=unweighted,
                         size_cm=[round((h - l) * 100 * (o.matrix_world.to_scale()[0]), 1) for l, h in zip(lo, hi)])
    out[ext] = dict(meshes=r, bones=[len(a.data.bones) for a in arms], actions=[a.name for a in bpy.data.actions])
print('CHECK', json.dumps(out))
(base / 'FirstPersonHands.reimport.json').write_text(json.dumps(out, indent=2))
