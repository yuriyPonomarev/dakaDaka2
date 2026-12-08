"""Fit the plate gauntlet arms onto the in-game first-person skeleton (CryptWarriorHero, Unity humanoid names).

  Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/FirstPersonHands/fit_crypt_delver.py [Metal|Leather|Velvet]

The hand (with fingers and thumb) is placed as one rigid piece on the target wrist and palm plane and scaled by the
wrist-to-middle-knuckle ratio; the forearm is stretched along its axis to the target forearm length. The target
finger joints are moved to our joints (the Unity build moves the prefab's finger bones the same way), so fingers keep
their anatomy and bend at their own knuckles. Writes SourceArt/Original/FirstPersonHands/<Stem>.{fbx,blend,json}; the stem is given per glove set in SETS below.
"""
import bpy, bmesh, json, sys
from mathutils import Vector as V, Matrix
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
SRC = ROOT / 'SourceArt' / 'Original' / 'FirstPersonHands' / 'FirstPersonHands.blend'
TARGET = ROOT / 'Assets' / 'Emberdelve' / 'Art' / 'Models' / 'Meshy' / 'CryptDelver' / 'CryptWarriorHero.fbx'
OUT = ROOT / 'SourceArt' / 'Original' / 'FirstPersonHands'
# glove set -> (output stem, bare-skin faces wholly beyond this y are inside the glove and removed; None keeps all skin)
SETS = {'Metal': ('PlateGauntletArms', -0.025),       # full under-glove from the wrist
        'Leather': ('LeatherGloveArms', None),        # fingerless: the fingers stay bare
        'Velvet': ('VelvetGloveArms', -0.008)}        # fitted full-finger glove from the wrist
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
SET = args[0] if args else 'Metal'
STEM, HIDDEN_SKIN_Y = SETS[SET]
MESHES = ['Hands_Bare_R', 'Hands_Bare_L', f'Gloves_{SET}_R', f'Gloves_{SET}_L']
DIGITS = ['Thumb', 'Index', 'Middle', 'Ring', 'Little']
SEGS = ['Proximal', 'Intermediate', 'Distal']

bpy.ops.wm.open_mainfile(filepath=str(SRC))
rig = bpy.data.objects['FirstPersonArmsRig']
ours = {b.name: (b.head_local.copy(), b.tail_local.copy()) for b in rig.data.bones}

before = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=str(TARGET), use_anim=False)
imported = [o for o in bpy.data.objects if o not in before]
tgt = next(o for o in imported if o.type == 'ARMATURE')
for o in [o for o in imported if o.type == 'MESH']:
    bpy.data.objects.remove(o, do_unlink=True)
tw = tgt.matrix_world
theirs = {b.name: (tw @ b.head_local, tw @ b.tail_local) for b in tgt.data.bones}


def frame(d, dorsal):
    y = d.normalized()
    z = (dorsal - y * dorsal.dot(y)).normalized()
    x = y.cross(z)
    return Matrix((x, y, z)).transposed()   # columns x, y, z


def hand_dorsal(sk, side, sgn):
    h = lambda n: sk[side + n][0]
    return (sgn * (h('LittleProximal') - h('IndexProximal')).cross(h('MiddleProximal') - h('Hand'))).normalized()


report = {'sides': {}}
mats = {}
new_heads = {}
for side, sgn in (('Right', 1.0), ('Left', -1.0)):
    W_o, W_t = ours[side + 'Hand'][0], theirs[side + 'Hand'][0]
    M_o, M_t = ours[side + 'MiddleProximal'][0], theirs[side + 'MiddleProximal'][0]
    E_o, E_t = ours[side + 'LowerArm'][0], theirs[side + 'LowerArm'][0]
    do, dt = hand_dorsal(ours, side, sgn), hand_dorsal(theirs, side, sgn)
    R_h = frame(M_t - W_t, dt) @ frame(M_o - W_o, do).transposed()
    s = (M_t - W_t).length / (M_o - W_o).length
    H = Matrix.Translation(W_t) @ (R_h.to_4x4() @ Matrix.Scale(s, 4)) @ Matrix.Translation(-W_o)
    u = (W_o - E_o).normalized()
    k = (W_t - E_t).length / (W_o - E_o).length
    R_a = frame(W_t - E_t, dt) @ frame(W_o - E_o, do).transposed()
    S = Matrix.Identity(3) + (k - 1.0) * Matrix(((u.x * u.x, u.x * u.y, u.x * u.z), (u.y * u.x, u.y * u.y, u.y * u.z), (u.z * u.x, u.z * u.y, u.z * u.z)))
    LA = Matrix.Translation(E_t) @ (R_a @ S).to_4x4() @ Matrix.Translation(-E_o)
    mats[side + 'LowerArm'] = LA
    for n in ours:
        if n.startswith(side) and n != side + 'LowerArm':
            mats[n] = H
    for d in DIGITS:
        for sgm in SEGS:
            n = side + d + sgm
            new_heads[n] = H @ ours[n][0]
    report['sides'][side] = dict(hand_scale=round(s, 4), forearm_stretch=round(k, 4),
                                 wrist_gap_mm=round(((LA @ W_o) - (H @ W_o)).length * 1000, 3))

# trim hidden skin, then deform every vertex by its bones (linear blend skinning of the rest-to-target matrices)
objs = []
for name in MESHES:
    ob = bpy.data.objects[name]
    me = ob.data
    if name.startswith('Hands_Bare') and HIDDEN_SKIN_Y is not None:
        bm = bmesh.new()
        bm.from_mesh(me)
        dead = [f for f in bm.faces if all(v.co.y > HIDDEN_SKIN_Y for v in f.verts)]
        bmesh.ops.delete(bm, geom=dead, context='FACES')
        bm.to_mesh(me)
        bm.free()
    gname = {g.index: g.name for g in ob.vertex_groups}
    for v in me.vertices:
        acc, tot = V((0, 0, 0)), 0.0
        for ge in v.groups:
            m = mats.get(gname[ge.group])
            if m is None or ge.weight <= 0:
                continue
            acc += (m @ v.co) * ge.weight
            tot += ge.weight
        v.co = acc / tot
    me.update()
    for mod in list(ob.modifiers):
        ob.modifiers.remove(mod)
    objs.append(ob)

with bpy.context.temp_override(active_object=objs[0], object=objs[0], selected_objects=objs, selected_editable_objects=objs):
    bpy.ops.object.join()
arms = objs[0]
arms.name = arms.data.name = STEM
arms.parent = None
arms.matrix_world = Matrix.Identity(4)

# move the target finger joints to ours (tails keep their offsets), then bind
bpy.context.view_layer.objects.active = tgt
with bpy.context.temp_override(active_object=tgt, object=tgt):
    bpy.ops.object.mode_set(mode='EDIT')
    inv = tw.inverted()
    eb = tgt.data.edit_bones
    order = sorted(new_heads, key=lambda n: SEGS.index(next(s for s in SEGS if n.endswith(s))))
    for n in order:
        b = eb.get(n)
        if b is None:
            raise RuntimeError('target bone missing: ' + n)
        off = b.tail - b.head
        b.use_connect = False
        b.head = inv @ new_heads[n]
        b.tail = b.head + off
    bpy.ops.object.mode_set(mode='OBJECT')
arms.parent = tgt
arms.matrix_parent_inverse = tw.inverted()
mod = arms.modifiers.new('Armature', 'ARMATURE')
mod.object = tgt
missing = [g.name for g in arms.vertex_groups if g.name not in tgt.data.bones]
if missing:
    raise RuntimeError('groups without target bones: ' + ', '.join(missing))
for o in list(bpy.data.objects):
    if o not in (tgt, arms):
        bpy.data.objects.remove(o, do_unlink=True)

report['triangles'] = sum(len(p.vertices) - 2 for p in arms.data.polygons)
report['materials'] = [m.name for m in arms.data.materials]
report['moved_finger_joints'] = len(new_heads)
report['joint_shift_mm'] = {n: round((new_heads[n] - theirs[n][0]).length * 1000, 1) for n in sorted(new_heads)}
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / (STEM + '.blend')))
bpy.ops.object.select_all(action='DESELECT')
tgt.select_set(True)
arms.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(OUT / (STEM + '.fbx')), use_selection=True, object_types={'ARMATURE', 'MESH'},
                         add_leaf_bones=False, axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                         bake_anim=False, use_triangles=True, mesh_smooth_type='FACE')
(OUT / (STEM + '.json')).write_text(json.dumps(report, indent=2))
print('FIT', json.dumps({k: v for k, v in report.items() if k != 'joint_shift_mm'}))
