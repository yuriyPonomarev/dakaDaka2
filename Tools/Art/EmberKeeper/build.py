"""Model the Ember Keeper (crypt roster 01) on the approved v4 skeleton.

Run from the checkout root:
    blender -b --factory-startup --python Tools/Art/EmberKeeper/build.py

The hood, apron, rags and left sleeve are authored around the rest pose; the
shoulder wrap is fitted to the body in the concept pose and bound back. All
cloth is skinned, so the library clips of the v4 rig apply. The mitten, staff
and brazier are authored in the concept pose and bound rigidly to the right
hand through two added bones (Staff, Brazier).
"""
from collections import Counter, defaultdict
import json
from math import cos, degrees, exp, floor, pi, radians, sin, sqrt, tau
from pathlib import Path
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ROOT = Path.cwd()
SOURCE = ROOT / 'SourceArt/Original'
OUT = SOURCE / 'EmberKeeper'
PROOF = ROOT / 'Logs/acceptance/ember-keeper'
OUT.mkdir(exist_ok=True)
PROOF.mkdir(parents=True, exist_ok=True)
sys.path.insert(0, str(ROOT / 'Tools/Art/BellKeeper'))
from motion import Pose
TRIANGLE_LIMIT = 20_000
V = Vector
UP = V((0, 0, 1))
RNG = np.random.default_rng(101)
bpy.ops.wm.open_mainfile(filepath=str(SOURCE / 'BellKeeper/Skeleton-v4-Retargeted-Meshy.blend'), use_scripts=False)
scene = bpy.context.scene
bpy.context.view_layer.material_override = None
rig = bpy.data.objects['Skeleton_v4']
body = bpy.data.objects['AnatomicalSkeleton']
rig.animation_data_clear()
for action in list(bpy.data.actions):
    bpy.data.actions.remove(action)
rig.name = 'Ember_Keeper'
for bone in rig.pose.bones:
    bone.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()
RW = rig.matrix_world.copy()
RWI = RW.inverted()


def smooth(x):
    x = max(0., min(1., x))
    return x * x * (3 - 2 * x)


def lerp(a, b, t):
    return a + (b - a) * t


def angdiff(a, b):
    return (a - b + pi) % tau - pi


def dirv(theta):
    """0 is the front (-Y), a quarter turn is the character's right (-X)."""
    return V((-sin(theta), -cos(theta), 0))


# ---------------------------------------------------------------- skeleton


def collapse_mesh(obj, ratio):
    modifier = obj.modifiers.new('Game mesh reduction', 'DECIMATE')
    modifier.decimate_type = 'COLLAPSE'
    modifier.ratio = ratio
    modifier.use_collapse_triangulate = True
    with bpy.context.temp_override(object=obj, active_object=obj):
        if len(obj.modifiers) > 1:
            bpy.ops.object.modifier_move_to_index(modifier=modifier.name, index=0)
        bpy.ops.object.modifier_apply(modifier=modifier.name)


def reduce_skeleton():
    """The owner-selected 20k-budget reduction of the v4 body (same ratios as the Crypt Warden)."""
    ratios = {
        'Chest': .30, 'Spine': .30, 'Hips': .13, 'Shoulder': .46, 'Neck': .47,
        'UpperArm': .51, 'LowerArm': .43, 'UpperLeg': .51, 'LowerLeg': .17,
        'Foot': .35, 'Toe': .35, 'Toes': .35,
    }
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    before = set(scene.objects)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.separate(type='LOOSE')
    bpy.ops.object.mode_set(mode='OBJECT')
    pieces = [body] + sorted(set(scene.objects) - before, key=lambda obj: obj.name)
    assert len(pieces) > 1
    for piece in pieces:
        if len(piece.data.polygons) < 8:
            continue
        labels = Counter()
        for vertex in piece.data.vertices:
            group = max(vertex.groups, key=lambda g: g.weight, default=None)
            if group is not None:
                labels[piece.vertex_groups[group.group].name.removesuffix('_L').removesuffix('_R')] += 1
        if labels and labels.most_common(1)[0][0] in ratios:
            collapse_mesh(piece, ratios[labels.most_common(1)[0][0]])
    bpy.ops.object.select_all(action='DESELECT')
    for piece in pieces:
        piece.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    assert bpy.context.object == body and body.modifiers[0].type == 'ARMATURE'


reduce_skeleton()
GROUP_NAME = {g.index: g.name for g in body.vertex_groups}
owner = [GROUP_NAME[max(v.groups, key=lambda g: g.weight).group] if v.groups else '' for v in body.data.vertices]

# The scorched mitten encloses the right hand: its bones are left out of this
# derived model. The full hand stays in the v4 source for other characters.
GLOVED = {'Hand_R'} | {f'{f}{i}_R' for f in ('Thumb', 'Index', 'Middle', 'Ring', 'Little') for i in (1, 2, 3)}
forearm_bone = rig.data.bones['LowerArm_R']
forearm_axis = (forearm_bone.tail_local - forearm_bone.head_local).normalized()


def in_mitten(vertex):
    if owner[vertex.index] in GLOVED:
        return True
    return owner[vertex.index] == 'LowerArm_R' and (vertex.co - forearm_bone.tail_local).dot(forearm_axis) > -.050


edit = bmesh.new()
edit.from_mesh(body.data)
edit.verts.ensure_lookup_table()
# Owner request: half of the teeth are gone, picked at random. Every tooth is
# a small shell of its own in the skull; a fixed seed keeps the same gaps.
visited, teeth, scraps = set(), [], []
for vertex in edit.verts:
    if vertex.index in visited or owner[vertex.index] not in ('Head', 'Jaw'):
        continue
    shell, stack = [], [vertex]
    visited.add(vertex.index)
    while stack:
        current = stack.pop()
        shell.append(current)
        for edge in current.link_edges:
            other = edge.other_vert(current)
            if other.index not in visited:
                visited.add(other.index)
                stack.append(other)
    centre = sum((v.co for v in shell), V()) / len(shell)
    size = max(max(v.co[k] for v in shell) - min(v.co[k] for v in shell) for k in range(3))
    if abs(centre.x) < .045 and centre.y < -.058 and 1.640 < centre.z < 1.725:
        if 14 <= len(shell) <= 20 and .018 < size < .040:
            teeth.append((round(centre.z, 3), round(centre.x, 3), shell))
        elif len(shell) <= 5:
            scraps.append(shell)
teeth.sort(key=lambda tooth: tooth[:2])
lost = set(int(i) for i in np.random.default_rng(13).choice(len(teeth), size=len(teeth) // 2, replace=False))
print('TEETH', len(teeth), 'found,', len(lost), 'removed', sorted((teeth[i][1], teeth[i][0]) for i in lost), flush=True)
doomed = {f for i in lost for v in teeth[i][2] for f in v.link_faces} | {f for shell in scraps for v in shell for f in v.link_faces}
doomed |= {f for f in edit.faces if all(in_mitten(v) for v in f.verts)}
bmesh.ops.delete(edit, geom=list(doomed), context='FACES')
edit.to_mesh(body.data)
edit.free()
body.data.update()
owner = [GROUP_NAME[max(v.groups, key=lambda g: g.weight).group] if v.groups else '' for v in body.data.vertices]
rest_points = [RW @ v.co for v in body.data.vertices]
ARM = ('LowerArm', 'Hand', 'Thumb', 'Index', 'Middle', 'Ring', 'Little')


def rest_tree(skip):
    faces = [p.vertices[:] for p in body.data.polygons
             if not any(owner[i].startswith(skip) for i in p.vertices)]
    return BVHTree.FromPolygons(rest_points, faces)


FULL = rest_tree(('~',))
UPPER = rest_tree(ARM)                      # without forearms and hands
TORSO = rest_tree(ARM + ('UpperArm',))
AXIS = V((0, .004, 0))


def probe(tree, theta, z, dz=.02, dth=.09, far=.8, axis=None):
    """Largest radius at which the body is met around a station."""
    axis = AXIS if axis is None else axis
    best = 0.
    for a in (-dth, 0, dth):
        d = dirv(theta + a)
        for h in (-dz, 0, dz):
            origin = V((axis.x, axis.y, z + h)) + d * far
            hit = tree.ray_cast(origin, -d, far)
            if hit[0] is not None:
                best = max(best, far - hit[3])
    return best


def ring_point(theta, radius, z, axis=None):
    axis = AXIS if axis is None else axis
    d = dirv(theta)
    return V((axis.x + d.x * radius, axis.y + d.y * radius, z))


def ellipse(theta, a, b):
    return a * b / sqrt((b * sin(theta))**2 + (a * cos(theta))**2)


# -------------------------------------------------------------------- pose
pose = None


def jp(name):
    return pose.world(name).translation


def rest_q(name):
    return rig.data.bones[name].matrix_local.to_quaternion()


def turn(name, *steps):
    q = Matrix.Identity(3).to_quaternion()
    for degrees_, axis in steps:
        q = q @ Matrix.Rotation(radians(degrees_), 3, axis).to_quaternion()
    pose.turn(name, q)
    pose.cached.clear()


def aim(name, direction):
    pose.aim(name, pose.base(name).translation + V(direction))
    pose.cached.clear()


def basis(across, along):
    x = V(across).normalized()
    z = x.cross(V(along)).normalized()
    return Matrix((x, z.cross(x), z)).transposed().to_quaternion()


def hand_basis(side):
    return basis(jp('Index1_' + side) - jp('Little1_' + side), jp('Middle1_' + side) - jp('Hand_' + side))


def set_hand(side, across, along):
    name = 'Hand_' + side
    desired = basis(across, along) @ hand_basis(side).inverted() @ pose.world(name).to_quaternion()
    pose.turn(name, desired @ rest_q(name).inverted())
    pose.cached.clear()


STAFF_AXIS = V((.015, .075, 1)).normalized()     # the head of the staff leans back to the shoulder
HOOK_SIDE = V((1, -.34, 0))                       # the crook opens to the character's left
STAFF_TOP_Z = 1.845
HOOK_RADIUS = .095


def staff_frame():
    """Grip point, staff axis and the two cross directions from the posed right hand (armature space)."""
    wrist = jp('Hand_R')
    knuckles = [jp(f + '1_R') for f in ('Index', 'Middle', 'Ring', 'Little')]
    middle = sum(knuckles, V()) / 4
    axis = (jp('Index1_R') - jp('Little1_R')).normalized()
    along = middle - wrist
    along = (along - axis * along.dot(axis)).normalized()
    palm = axis.cross(along).normalized()
    grip = middle - along * .012 + palm * .038
    return wrist, middle, grip, axis, along, palm


def brazier_centre(grip, axis):
    hook = (HOOK_SIDE - axis * HOOK_SIDE.dot(axis)).normalized()
    top = grip + axis * ((STAFF_TOP_Z - grip.z) / axis.z)
    centre = top + hook * HOOK_RADIUS
    a = radians(218)
    tip = centre - hook * HOOK_RADIUS * cos(a) + axis * HOOK_RADIUS * 1.12 * sin(a)
    return hook, top, centre, tip


def apply_pose(lift):
    global pose
    pose = Pose(rig)
    hips = pose.bones['Hips']
    hips.location = pose.local_rest['Hips'].to_3x3().inverted() @ V((.010, -.012, -.034 + lift))
    turn('Hips', (6, 'Z'), (-3, 'Y'))
    for side, ankle, knee, yaw in (('R', (-.190, -.072, .0682 + lift), (-.26, -.62, .62), -11),
                                   ('L', (.205, .078, .0682 + lift), (.56, -.48, .62), 38)):
        pose.joint('UpperLeg_' + side, 'LowerLeg_' + side, V(ankle), V(knee))
        pose.cached.clear()
        turn('Foot_' + side, (yaw, 'Z'))
    turn('Spine', (9, 'Z'), (-2, 'X'))
    turn('Chest', (13, 'Z'), (-3, 'X'), (-2, 'Y'))
    turn('Neck', (20, 'Z'), (-3, 'X'))
    turn('Head', (31, 'Z'), (-8, 'X'), (3, 'Y'))
    # Gloved right arm crosses the body and plants the crozier ahead of the left foot.
    pose.joint('UpperArm_R', 'LowerArm_R', V((.024, -.250, 1.205 + lift)), V((-.44, .02, 1.12)))
    pose.cached.clear()
    forearm = (jp('Hand_R') - jp('LowerArm_R')).normalized()
    set_hand('R', STAFF_AXIS, forearm - STAFF_AXIS * forearm.dot(STAFF_AXIS))
    wrist, middle, grip, axis, along, palm = staff_frame()
    hook, top, centre, tip = brazier_centre(grip, axis)
    bowl = tip - UP * .135
    # The bare left hand is held open beside the brazier, palm to the coals.
    fingers_up = V((.20, -.04, 1)).normalized()
    wrist_target = bowl + V((.158, .030, -.085))
    pose.joint('UpperArm_L', 'LowerArm_L', wrist_target, V((.62, .10, 1.08)))
    pose.cached.clear()
    palm_centre = jp('Hand_L') + fingers_up * .075
    to_fire = bowl + UP * .01 - palm_centre
    to_fire = (to_fire - fingers_up * to_fire.dot(fingers_up)).normalized()
    across = to_fire.cross(fingers_up).normalized()
    set_hand('L', across, fingers_up)
    for finger, splay, extra in (('Index', .16, 0), ('Middle', .03, 2), ('Ring', -.10, 5), ('Little', -.24, 9)):
        bend = 0
        for joint, step in enumerate((9, 17, 15), 1):
            bend += step + extra
            a = radians(bend)
            aim(f'{finger}{joint}_L', fingers_up * cos(a) + to_fire * sin(a) + across * splay)
    aim('Thumb1_L', across * .80 + fingers_up * .50 + to_fire * .30)
    aim('Thumb2_L', across * .52 + fingers_up * .78 + to_fire * .34)
    bpy.context.view_layer.update()


def posed_floor():
    graph = bpy.context.evaluated_depsgraph_get()
    shape = body.evaluated_get(graph)
    return min((shape.matrix_world @ v.co).z for v in shape.data.vertices)


apply_pose(0)
lift = -posed_floor()
apply_pose(lift)
assert abs(posed_floor()) < .004, posed_floor()
wrist_a, middle_a, grip_a, axis_a, along_a, palm_a = staff_frame()
hook_a, top_a, centre_a, tip_a = brazier_centre(grip_a, axis_a)
GRIP, WRIST, KNUCKLE = RW @ grip_a, RW @ wrist_a, RW @ middle_a
A, YH, PALM, HOOK = axis_a.copy(), along_a.copy(), palm_a.copy(), hook_a.copy()
SIDE = A.cross(HOOK).normalized()
TOP, ARC, TIP = RW @ top_a, RW @ centre_a, RW @ tip_a
ELBOW = RW @ jp('LowerArm_R')
RING = TIP - UP * .020
BOWL = TIP - UP * .135                      # centre of the bowl rim
PALM_L = RW @ (jp('Hand_L') + (jp('Middle1_L') - jp('Hand_L')) * .8)


def delta(name):
    bone = rig.pose.bones[name]
    return RW @ bone.matrix @ bone.bone.matrix_local.inverted() @ RWI


hand_delta = delta('Hand_R')
chest_delta = delta('Chest')
back_line = (RW @ jp('UpperArm_L') + RW @ jp('UpperArm_R')) / 2
bpy.ops.object.select_all(action='DESELECT')
rig.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode='EDIT')
bones = rig.data.edit_bones
staff_bone = bones.new('Staff')
staff_bone.parent = bones['Hand_R']
staff_bone.use_connect = False
staff_bone.head = RWI @ (hand_delta.inverted() @ GRIP)
staff_bone.tail = RWI @ (hand_delta.inverted() @ (GRIP + A * .25))
brazier_bone = bones.new('Brazier')
brazier_bone.parent = staff_bone
brazier_bone.use_connect = False
brazier_bone.head = RWI @ (hand_delta.inverted() @ RING)
brazier_bone.tail = RWI @ (hand_delta.inverted() @ (RING - UP * .12))
# Flame: its scale is the strength of the brazier fire (1 burning, 0 out).
flame_bone = bones.new('Flame')
flame_bone.parent = brazier_bone
flame_bone.use_connect = False
flame_bone.head = RWI @ (hand_delta.inverted() @ (BOWL - UP * .004))
flame_bone.tail = RWI @ (hand_delta.inverted() @ (BOWL + UP * .10))
# A chain down the back of the mantle, so the long cloth can sway and fold.
MANTLE_CHAIN = [(.140, 1.300), (.200, .980), (.260, .550), (.320, .150)]      # behind the shoulder line, height
previous = bones['Chest']
for index, ((back0, z0), (back1, z1)) in enumerate(zip(MANTLE_CHAIN, MANTLE_CHAIN[1:]), 1):
    link = bones.new('Mantle_%d' % index)
    link.parent = previous
    link.use_connect = False
    link.head = RWI @ (chest_delta.inverted() @ V((back_line.x, back_line.y + back0, z0)))
    link.tail = RWI @ (chest_delta.inverted() @ V((back_line.x, back_line.y + back1, z1)))
    previous = link
# Attack effects live in the space of the whole figure: a stream of fire from
# the bowl to the casting palm and the ball it feeds. Scale hides them.
for name, start, end in (('FireStream', BOWL + UP * .03, PALM_L), ('Fireball', PALM_L, PALM_L + UP * .08)):
    effect = bones.new(name)
    effect.head = RWI @ start
    effect.tail = RWI @ end
bpy.ops.object.mode_set(mode='OBJECT')
ADDED_BONES = ['Staff', 'Brazier', 'Flame', 'Mantle_1', 'Mantle_2', 'Mantle_3', 'FireStream', 'Fireball']
EFFECT_BONES = ('FireStream', 'Fireball')
for name in ADDED_BONES:
    rig.pose.bones[name].rotation_mode = 'QUATERNION'
bpy.context.view_layer.update()
BIND = {bone.name: delta(bone.name) for bone in rig.data.bones}
shape = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
posed_points = [shape.matrix_world @ v.co for v in shape.data.vertices]


def posed_tree(skip):
    faces = [p.vertices[:] for p in body.data.polygons
             if not any(owner[i].startswith(skip) for i in p.vertices)]
    return BVHTree.FromPolygons(posed_points, faces)


FULL_P = posed_tree(('~',))
UPPER_P = posed_tree(ARM)
CAPE_P = posed_tree(ARM + ('UpperArm_L',))
LEFT_ARM_P = BVHTree.FromPolygons(posed_points, [p.vertices[:] for p in body.data.polygons
                                                   if all(owner[i] in ('UpperArm_L', 'Shoulder_L') for i in p.vertices)])


def jw(name):
    return RW @ rig.pose.bones[name].head


SHOULDERS = (jw('UpperArm_L') + jw('UpperArm_R')) / 2
span = jw('UpperArm_L') - jw('UpperArm_R')
HEADING = np.arctan2(span.y, span.x)          # turn of the shoulder girdle in the concept pose


# --------------------------------------------------------------- materials


def uv_grid(size):
    v, u = (np.indices((size, size)) + .5) / size
    return u, v


def fbm(seed, size, scale=4, octaves=4):
    rng = np.random.default_rng(seed)
    out = np.zeros((size, size))
    amplitude = total = 0.
    amplitude = 1.
    for octave in range(octaves):
        n = scale * 2**octave
        cells = rng.random((n + 1, n + 1))
        x = np.linspace(0, n, size, endpoint=False)
        i = x.astype(int)
        f = x - i
        f = f * f * (3 - 2 * f)
        top = cells[i][:, i] * (1 - f)[None, :] + cells[i][:, i + 1] * f[None, :]
        low = cells[i + 1][:, i] * (1 - f)[None, :] + cells[i + 1][:, i + 1] * f[None, :]
        out += amplitude * (top * (1 - f)[:, None] + low * f[:, None])
        total += amplitude
        amplitude *= .5
    return out / total


def image(name, rgb):
    size = rgb.shape[0]
    picture = bpy.data.images.new(name, width=size, height=size, alpha=False)
    picture.pixels.foreach_set(np.dstack((np.clip(rgb, 0, 1), np.ones((size, size)))).astype(np.float32).ravel())
    picture.pack()
    return picture


def material(name, colour, rough, metal=0, rgb=None, emit=None, strength=0):
    result = bpy.data.materials.new(name)
    result.diffuse_color = (*colour, 1)
    result.use_nodes = True
    result.use_backface_culling = False
    shader = next(n for n in result.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = (*colour, 1)
    shader.inputs['Roughness'].default_value = rough
    shader.inputs['Metallic'].default_value = metal
    if emit:
        shader.inputs['Emission Color'].default_value = (*emit, 1)
        shader.inputs['Emission Strength'].default_value = strength
    if rgb is not None:
        node = result.node_tree.nodes.new('ShaderNodeTexImage')
        node.image = image(name + ' | colour', rgb)
        result.node_tree.links.new(node.outputs['Color'], shader.inputs['Base Color'])
    return result


SIZE = 256
U, VV = uv_grid(SIZE)


def cloth(base, seed, soot=0., emblem=None, burns=.0, ash=0.):
    tone = .84 + .34 * (fbm(seed, SIZE, 5) - .5) + .05 * np.sin(U * tau * 58) * np.sin(VV * tau * 58)
    rgb = np.array(base)[None, None, :] * tone[:, :, None]
    if soot:
        dark = np.clip((.62 - VV) / .62, 0, 1)**1.3 * (.75 + .5 * fbm(seed + 3, SIZE, 6))
        rgb *= (1 - soot * np.clip(dark, 0, 1))[:, :, None]
    if burns:
        spots = np.clip((fbm(seed + 7, SIZE, 7, 3) - (1 - burns)) * 9, 0, 1)
        rgb = rgb * (1 - spots[:, :, None]) + np.array((.035, .026, .02)) * spots[:, :, None]
    if ash:
        # Hems burnt pale: the dark cloth keeps a readable edge against the rags.
        pale = np.clip((.34 - VV) / .34, 0, 1)**1.2 * (.45 + 1.2 * fbm(seed + 9, SIZE, 8, 3))
        dust = np.clip((fbm(seed + 13, SIZE, 5, 3) - .58) * 2.2, 0, 1) * .35
        pale = np.clip(pale * ash + dust * ash, 0, 1)[:, :, None]
        rgb = rgb * (1 - pale) + np.array((.290, .262, .232)) * pale
    if emblem is not None:
        y = (VV - .34) / .42
        x = (U - .5) / .27
        def tongue(cx, height, width, lean):
            t = y / height
            centre = cx + lean * np.sin(t * 2.6)
            return (t > 0) & (t < 1) & (np.abs(x - centre) < width * np.sin(np.pi * np.clip(t, 0, 1)**.62) * (1 - .5 * t))
        mark = tongue(0, 1, .46, .06) | tongue(-.56, .60, .30, -.12) | tongue(.56, .60, .30, .12)
        mark &= ~tongue(0, .48, .17, 0)
        mark = mark * (.72 + .5 * (fbm(seed + 11, SIZE, 9, 3) - .35))
        mark = np.clip(mark, 0, 1)
        rgb = rgb * (1 - mark[:, :, None]) + np.array(emblem) * (mark * tone)[:, :, None]
    return rgb


def hide(base, seed, scorch=0., stitch=None):
    tone = .78 + .50 * (fbm(seed, SIZE, 6) - .5)
    creases = np.clip((fbm(seed + 2, SIZE, 14, 2) - .62) * 6, 0, 1)
    rgb = np.array(base)[None, None, :] * (tone * (1 - .45 * creases))[:, :, None]
    if scorch:
        burnt = np.clip((fbm(seed + 5, SIZE, 3, 3) - (1 - scorch)) * 5, 0, 1)
        rgb = rgb * (1 - burnt[:, :, None]) + np.array((.030, .022, .018)) * burnt[:, :, None]
    if stitch is not None:
        rows = (np.abs(VV - .86) < .016) | (np.abs(VV - .14) < .014)
        dashes = rows & (np.sin(U * tau * 15) > .1)
        zig = (np.abs((VV - .50) - .07 * np.sign(np.sin(U * tau * 3)) * 0) < .0) | \
              ((np.abs(U - .5) < .012) & (np.sin(VV * tau * 13) > 0) & (VV > .18) & (VV < .82))
        thread = (dashes | zig)[:, :, None]
        rgb = rgb * (1 - thread) + np.array(stitch) * thread
    return rgb


def forged(base, seed, patina=None, amount=.0, pierced=False):
    tone = .74 + .52 * (fbm(seed, SIZE, 8) - .5)
    pits = np.clip((fbm(seed + 1, SIZE, 24, 2) - .68) * 5, 0, 1)
    rgb = np.array(base)[None, None, :] * (tone * (1 - .5 * pits))[:, :, None]
    if patina is not None:
        green = np.clip((fbm(seed + 4, SIZE, 4, 3) - (1 - amount)) * 5, 0, 1)[:, :, None]
        rgb = rgb * (1 - green) + np.array(patina) * green
    if pierced:
        du = (U * 8) % 1 - .5
        dv = (VV * 3) % 1 - .5
        holes = ((np.abs(du) + np.abs(dv)) < .27)[:, :, None]
        rgb = rgb * (1 - holes) + np.array((.020, .014, .010)) * holes
    return rgb


def charred(seed, warm=0.):
    grain = .5 + .5 * np.sin(U * tau * 11 + 5 * fbm(seed, SIZE, 2, 2))
    tone = .55 + .6 * grain * fbm(seed + 1, SIZE, 7)
    rgb = np.array((.060, .046, .038))[None, None, :] * tone[:, :, None]
    cracks = np.clip((fbm(seed + 2, SIZE, 10, 2) - .66) * 7, 0, 1)[:, :, None]
    rgb = rgb * (1 - cracks) + np.array((.012, .010, .009)) * cracks
    if warm:
        worn = np.clip((fbm(seed + 3, SIZE, 5, 3) - .55) * 4, 0, 1)[:, :, None] * warm
        rgb = rgb * (1 - worn) + np.array((.17, .095, .050)) * worn
    return rgb


def binding(seed):
    bands = .5 + .5 * np.sin((VV * 22 + U) * tau)
    tone = (.62 + .5 * bands) * (.8 + .4 * fbm(seed, SIZE, 6))
    rgb = np.array((.30, .105, .055))[None, None, :] * tone[:, :, None]
    soot = np.clip((fbm(seed + 2, SIZE, 4, 3) - .56) * 5, 0, 1)[:, :, None]
    return rgb * (1 - soot) + np.array((.045, .030, .024)) * soot


M = {
    'hoodcloth': material('Ember | soot-black hood wool', (.046, .043, .044), .95,
                          rgb=cloth((.046, .043, .044), 2, burns=.06)),
    'mantle': material('Ember | soot-black mantle wool', (.046, .043, .044), .95,
                       rgb=cloth((.046, .043, .044), 2, burns=.10, ash=.85)),
    'apron': material('Ember | soot apron', (.20, .108, .072), .90,
                      rgb=cloth((.20, .108, .072), 3, soot=.45, emblem=(.62, .40, .13))),
    'rags': material('Ember | charred under-rags', (.082, .070, .064), .95, rgb=cloth((.082, .070, .064), 4, soot=.5)),
    'glove': material('Ember | scorched mitten hide', (.235, .118, .062), .74,
                      rgb=hide((.235, .118, .062), 5, scorch=.42, stitch=(.52, .40, .24))),
    'belt': material('Ember | belt leather', (.118, .068, .040), .68, rgb=hide((.118, .068, .040), 6)),
    'iron': material('Ember | forged dark iron', (.105, .100, .098), .58, .88, rgb=forged((.105, .100, .098), 7)),
    'brass': material('Ember | soot-stained brass', (.56, .40, .165), .42, .92,
                      rgb=forged((.56, .40, .165), 8, (.12, .15, .11), .26)),
    'censer': material('Ember | pierced brass censer', (.47, .33, .135), .46, .92,
                       rgb=forged((.47, .33, .135), 9, (.10, .13, .10), .30, pierced=True)),
    'wood': material('Ember | charred shaft', (.060, .046, .038), .86, rgb=charred(10, .55)),
    'wrap': material('Ember | madder shaft binding', (.30, .105, .055), .88, rgb=binding(11)),
    'lash': material('Ember | rawhide lashing', (.20, .125, .070), .80, rgb=hide((.20, .125, .070), 12)),
    'coal': material('Ember | dead coal', (.020, .016, .014), .96),
    'ember': material('Ember | live coal', (.85, .22, .035), .7, emit=(1., .27, .04), strength=2.6),
    'ballcore': material('Ember | ball lightning core', (1., .90, .66), .4, emit=(1., .80, .46), strength=5.5),
    'ballarc': material('Ember | ball lightning arcs', (1., .62, .20), .4, emit=(1., .50, .12), strength=7.),
    'flame': material('Ember | brazier flame', (1., .50, .10), .5, emit=(1., .36, .05), strength=2.3),
}


# ---------------------------------------------------------------- geometry


class Geo:
    """Vertices, faces, material slots, optional UVs and weights of one mesh."""
    def __init__(self):
        self.points, self.faces, self.slots, self.uv, self.weights = [], [], [], [], []
    def add(self, points, faces, slot=0, uv=None, weights=None):
        offset = len(self.points)
        self.points += [V(p) for p in points]
        self.faces += [tuple(offset + i for i in face) for face in faces]
        self.slots += [slot] * len(faces)
        self.uv += list(uv) if uv is not None else [None] * len(points)
        if isinstance(weights, list):
            self.weights += weights
        else:
            self.weights += [weights] * len(points)
        return self


def frames(path):
    """Rotation-minimising frames along a polyline."""
    path = [V(p) for p in path]
    tangents = [(path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized() for i in range(len(path))]
    hint = V((0, 1, 0)) if abs(tangents[0].y) < .8 else V((1, 0, 0))
    u = tangents[0].cross(hint).normalized()
    result = []
    for tangent in tangents:
        u = (u - tangent * u.dot(tangent)).normalized()
        result.append((u, tangent.cross(u)))
    return path, result


def tube(path, radii, sides, cap=True, squash=1., twist=0., first=None):
    path, fr = frames(path)
    if first is not None:
        # Carry a requested cross direction along the whole sweep.
        fr = []
        u = V(first)
        for i, p in enumerate(path):
            tangent = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
            u = (u - tangent * u.dot(tangent)).normalized()
            fr.append((u, tangent.cross(u)))
    points, uv = [], []
    length = 0.
    for i, (p, (u, v)) in enumerate(zip(path, fr)):
        radius = radii if isinstance(radii, (int, float)) else radii[i]
        if i:
            length += (p - path[i - 1]).length
        for k in range(sides):
            a = tau * k / sides + twist * i
            points.append(p + u * radius * cos(a) + v * radius * squash * sin(a))
            uv.append((k / sides, length * 3.4))
    faces = [(j * sides + k, j * sides + (k + 1) % sides, (j + 1) * sides + (k + 1) % sides, (j + 1) * sides + k)
             for j in range(len(path) - 1) for k in range(sides)]
    if cap:
        faces += [tuple(reversed(range(sides))), tuple(range((len(path) - 1) * sides, len(path) * sides))]
    return points, faces, uv


def section_tube(stations, cap=True):
    """Sweep explicit cross-sections: each station is a list of points."""
    n = len(stations[0])
    points = [p for row in stations for p in row]
    faces = [(j * n + k, j * n + (k + 1) % n, (j + 1) * n + (k + 1) % n, (j + 1) * n + k)
             for j in range(len(stations) - 1) for k in range(n)]
    if cap:
        faces += [tuple(reversed(range(n))), tuple(range((len(stations) - 1) * n, len(stations) * n))]
    uv = [(k / n, j / max(1, len(stations) - 1)) for j in range(len(stations)) for k in range(n)]
    return points, faces, uv


def lathe(centre, axis, cross, profile, sides, phase=0.):
    """Rings of (radius, height) around an axis; a zero radius closes with a point."""
    axis = V(axis).normalized()
    x = (V(cross) - axis * V(cross).dot(axis)).normalized()
    y = axis.cross(x)
    points, rows, uv = [], [], []
    for j, (radius, height) in enumerate(profile):
        if radius < 1e-6:
            rows.append([len(points)])
            points.append(centre + axis * height)
            uv.append((.5, j / (len(profile) - 1)))
        else:
            rows.append(list(range(len(points), len(points) + sides)))
            for k in range(sides):
                a = tau * k / sides + phase
                points.append(centre + axis * height + (x * cos(a) + y * sin(a)) * radius)
                uv.append((k / sides, j / (len(profile) - 1)))
    faces = []
    for a, b in zip(rows, rows[1:]):
        for k in range(sides):
            n = (k + 1) % sides
            if len(a) == 1 and len(b) == 1:
                continue
            if len(a) == 1:
                faces.append((a[0], b[k], b[n]))
            elif len(b) == 1:
                faces.append((a[k], b[0], a[n]))
            else:
                faces.append((a[k], b[k], b[n], a[n]))
    return points, faces, uv


def box(centre, x, y, z):
    points = [centre + x * a + y * b + z * c for c in (-1, 1) for b in (-1, 1) for a in (-1, 1)]
    faces = [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)]
    return points, faces, None


def frame(centre, x, y, z, width, height, bar, depth):
    """A rectangular buckle frame: x across, y up, z out of the strap."""
    def loop(w, h, d):
        return [centre + x * a * w + y * b * h + z * d for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    points = loop(width, height, depth) + loop(width - bar, height - bar, depth) + \
        loop(width, height, 0) + loop(width - bar, height - bar, 0)
    faces = []
    for k in range(4):
        n = (k + 1) % 4
        faces += [(k, n, 4 + n, 4 + k), (8 + n, 8 + k, 12 + k, 12 + n), (n, k, 8 + k, 8 + n), (4 + k, 4 + n, 12 + n, 12 + k)]
    return points, faces, None


def rock(centre, radius):
    points = [centre + V(d) * radius * RNG.uniform(.7, 1.25)
              for d in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]
    faces = [(0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4), (2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5)]
    return points, faces, None


def face_normal(points, face):
    origin = points[face[0]]
    normal = V()
    for a, b in zip(face[1:], face[2:]):
        normal += (points[a] - origin).cross(points[b] - origin)
    return normal


def thicken(geo, thickness, centre):
    """Give a sheet a second layer on its inner side and close the open edges."""
    points, faces = geo.points, geo.faces
    facing = sum(face_normal(points, f).dot(sum((points[i] for i in f), V()) / len(f) - centre(sum((points[i] for i in f), V()) / len(f)))
                 for f in faces)
    if facing < 0:
        faces = [tuple(reversed(f)) for f in faces]
    normals = [V() for _ in points]
    for face in faces:
        normal = face_normal(points, face)
        for i in face:
            normals[i] += normal
    count = len(points)
    back = [p - (n.normalized() * thickness if n.length_squared else V()) for p, n in zip(points, normals)]
    directed = Counter()
    for face in faces:
        for a, b in zip(face, face[1:] + face[:1]):
            directed[(a, b)] += 1
    rim = [(a, a + count, b + count, b) for (a, b) in directed if (b, a) not in directed]
    slots = geo.slots
    result = Geo()
    result.points = points + back
    result.faces = faces + [tuple(count + i for i in reversed(f)) for f in faces] + rim
    result.slots = slots + slots + [slots[0]] * len(rim)
    result.uv = geo.uv + geo.uv
    result.weights = geo.weights + geo.weights
    return result


kit = bpy.data.collections.new('Ember Keeper | costume and crozier')
scene.collection.children.link(kit)
assets = [body]
categories = defaultdict(list)


def part(name, geo, mats, group, posed=False):
    # Weld coincident vertices so every solid has one consistent outside.
    slot_of, points, weights, remap = {}, [], [], []
    for p, w in zip(geo.points, geo.weights):
        key = (round(p.x, 5), round(p.y, 5), round(p.z, 5))
        if key not in slot_of:
            slot_of[key] = len(points)
            points.append(p)
            weights.append(w)
        remap.append(slot_of[key])
    faces, slots, sources = [], [], []
    for face, slot in zip(geo.faces, geo.slots):
        pairs = [(remap[i], i) for i in face]
        pairs = [pair for k, pair in enumerate(pairs) if pair[0] != pairs[k - 1][0]]
        if len({a for a, _ in pairs}) < 3:
            continue
        faces.append(tuple(a for a, _ in pairs))
        sources.append([b for _, b in pairs])
        slots.append(slot)
    kept = sorted({i for face in faces for i in face})
    place = {old: new for new, old in enumerate(kept)}
    points = [points[i] for i in kept]
    weights = [weights[i] for i in kept]
    faces = [tuple(place[i] for i in face) for face in faces]
    authored = geo.points
    if posed:
        solved = []
        for p, w in zip(points, weights):
            blend = Matrix.Identity(4) * 0
            for key, value in w.items():
                blend = blend + BIND[key] * value
            solved.append(blend.inverted() @ p)
    else:
        solved = points
    data = bpy.data.meshes.new(name)
    data.from_pydata(solved, [], faces)
    data.update()
    for mat in mats:
        data.materials.append(mat)
    layer = data.uv_layers.new(name='Surface')
    for polygon in data.polygons:
        polygon.material_index = slots[polygon.index]
        axes = sorted(sorted(range(3), key=lambda k: abs(polygon.normal[k]))[:2])
        for loop, index in zip(polygon.loop_indices, sources[polygon.index]):
            if geo.uv[index] is not None:
                layer.uv[loop].vector = geo.uv[index]
            else:
                layer.uv[loop].vector = (authored[index][axes[0]] * 3.4, authored[index][axes[1]] * 3.4)
    repair = bmesh.new()
    repair.from_mesh(data)
    bmesh.ops.recalc_face_normals(repair, faces=list(repair.faces))
    repair.to_mesh(data)
    repair.free()
    obj = bpy.data.objects.new(name, data)
    kit.objects.link(obj)
    obj.parent = rig
    bpy.context.view_layer.update()
    obj.matrix_world = Matrix.Identity(4)
    for key in sorted({key for w in weights for key in w}):
        group_ = obj.vertex_groups.new(name=key)
        for index, w in enumerate(weights):
            if w.get(key, 0) > 0:
                group_.add([index], w[key], 'REPLACE')
    modifier = obj.modifiers.new('V4 skin', 'ARMATURE')
    modifier.object = rig
    assets.append(obj)
    categories[group].append(obj)
    return obj


def normalised(weights):
    total = sum(weights.values())
    return {k: v / total for k, v in weights.items() if v / total > .01}


# ---------------------------------------------------------- belt and apron
BELT_STEPS = 28


def belt_height(theta):
    return 1.100 - .022 * cos(theta - radians(60))


belt_r = []
for k in range(BELT_STEPS):
    theta = tau * k / BELT_STEPS
    belt_r.append(max(ellipse(theta, .152, .090), probe(TORSO, theta, belt_height(theta), .034, .12) + .014))
for _ in range(2):
    belt_r = [max(belt_r[k], .25 * belt_r[k - 1] + .5 * belt_r[k] + .25 * belt_r[(k + 1) % BELT_STEPS])
              for k in range(BELT_STEPS)]


def belt_radius(theta):
    x = (theta % tau) / tau * BELT_STEPS
    k = int(x) % BELT_STEPS
    return lerp(belt_r[k], belt_r[(k + 1) % BELT_STEPS], x - int(x))


def belt_point(theta, dz=0., lift=0.):
    return ring_point(theta, belt_radius(theta) + lift, belt_height(theta) + dz)


HIPS = {'Hips': 1}
belt = Geo()
loops = [[belt_point(tau * k / BELT_STEPS, dz, lift) for k in range(BELT_STEPS)]
         for dz, lift in ((-.023, 0), (-.021, .009), (.021, .009), (.023, 0))]
points = [p for loop in loops for p in loop]
faces = [(j * BELT_STEPS + k, j * BELT_STEPS + (k + 1) % BELT_STEPS,
          ((j + 1) % 4) * BELT_STEPS + (k + 1) % BELT_STEPS, ((j + 1) % 4) * BELT_STEPS + k)
         for j in range(4) for k in range(BELT_STEPS)]
uv = [(k / BELT_STEPS * 6, j / 3) for j in range(4) for k in range(BELT_STEPS)]
belt.add(points, faces, 0, uv, HIPS)

# The strap end leaves the buckle and hangs with a curl.
buckle_theta = radians(-17)
tangent = (belt_point(buckle_theta - .05) - belt_point(buckle_theta + .05)).normalized()   # toward the character's left
outward = dirv(buckle_theta)
start = belt_point(buckle_theta - .19, 0, .012)
strap = [start, start + tangent * .028 + outward * .010 - UP * .012, start + tangent * .040 + outward * .012 - UP * .060,
         start + tangent * .034 + outward * .016 - UP * .115, start + tangent * .046 + outward * .028 - UP * .158]
stations = []
for i, p in enumerate(strap):
    along = (strap[min(i + 1, len(strap) - 1)] - strap[max(i - 1, 0)]).normalized()
    wide = along.cross(outward).normalized()
    thick = wide.cross(along).normalized()
    half = .019 * (1 - .55 * (i == len(strap) - 1))
    stations.append([p + wide * a * half + thick * b * .0035 for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
belt.add(*section_tube(stations)[:2], 0, None, HIPS)
part('Belt | canted strap', belt, [M['belt']], 'Belt')
fittings = Geo()
centre = belt_point(buckle_theta, 0, .010)
side = tangent
rise = outward.cross(side).normalized()
if rise.z < 0:
    rise = -rise
fittings.add(*frame(centre, side, rise, outward, .040, .034, .009, .008)[:2], 0, None, HIPS)
fittings.add(*box(centre + outward * .008 + side * .006, side * .036, rise * .0035, outward * .003)[:2], 0, None, HIPS)
part('Belt | square iron buckle', fittings, [M['iron']], 'Fittings')


def leg_weight(p, t, share=.78):
    left = smooth((p.x + .075) / .15)
    return normalised({'Hips': 1 - share * t, 'UpperLeg_L': share * t * left, 'UpperLeg_R': share * t * (1 - left)})


def hanging(theta0, theta1, length, columns, rows, lift, taper, hem, flare=.030):
    """A panel that leaves the belt and hangs with a ragged, narrowing end."""
    geo = Geo()
    points, uv, weights = [], [], []
    for j in range(rows + 1):
        t = j / rows
        for i in range(columns + 1):
            u = i / columns
            narrow = .5 + (u - .5) * (1 - taper * t * t)
            theta = lerp(theta0, theta1, narrow)
            drop = length * (1 + hem(u)) if j == rows else length * (1 + hem(u) * t**3)
            z = belt_height(theta) + .010 - t * drop
            radius = belt_radius(theta) + lift + flare * t + .006 * sin(5 * u + 7 * t) * t
            if j:
                radius = max(radius, probe(TORSO, theta, z, .03, .12) + .030)
            p = ring_point(theta, radius, z)
            points.append(p)
            uv.append((u, 1 - t))
            weights.append(leg_weight(p, smooth(t)))
    faces = [(j * (columns + 1) + i, j * (columns + 1) + i + 1, (j + 1) * (columns + 1) + i + 1, (j + 1) * (columns + 1) + i)
             for j in range(rows) for i in range(columns)]
    return geo.add(points, faces, 0, uv, weights)


def ragged(seed, depth):
    def hem(u):
        return depth * (.5 * sin(seed + 9 * u) + .35 * sin(seed * 2 + 23 * u) - .4 * abs(2 * u - 1))
    return hem


body_axis = lambda p: V((AXIS.x, AXIS.y, p.z))
apron = hanging(radians(-33), radians(31), .355, 8, 6, .003, .10, ragged(1, .09))
part('Apron | flame-marked front panel', thicken(apron, .004, body_axis), [M['apron']], 'Apron')
RAGS = [  # centre, half width, length, extra radius
    (-3, 19, .565, -.004), (-58, 21, .400, .001), (-102, 22, .300, -.003), (-150, 25, .430, .001),
    (178, 23, .345, -.003), (133, 24, .470, .001), (92, 20, .285, -.003), (52, 19, .440, .001),
]
for index, (middle, half, length, extra) in enumerate(RAGS):
    sheet = hanging(radians(middle - half), radians(middle + half), length, 3, 5, extra, .62, ragged(index * 1.7, .12))
    part('Under-rags | charred strip %02d' % index, thicken(sheet, .003, body_axis), [M['rags']], 'Rags')

# A pierced brass censer rides the low side of the belt on a short chain.
censer_theta = radians(47)
hang_from = belt_point(censer_theta, -.024, .012)
censer = Geo()
censer.add(*tube([hang_from + UP * .02, hang_from - UP * .046], .0032, 4)[:2], 0, None, HIPS)
profile = [(0, 0), (.012, -.004), (.034, -.030), (.037, -.036), (.037, -.112), (.031, -.120), (.021, -.134), (.008, -.142), (0, -.152)]
lantern = lathe(hang_from - UP * .046, UP, V((1, 0, 0)), [(r, h) for r, h in profile], 8)
censer.add(lantern[0], lantern[1], 1, lantern[2], HIPS)
part('Belt | pierced censer', censer, [M['iron'], M['censer']], 'Fittings')


# -------------------------------------------------------------------- hood
# Owner reviews 1-3: three authored hoods were turned down (open arch; closed
# hood with a hanging peak; the same without the peak). The owner then supplied
# a Meshy hood as the one to use: pointed crown, deep opening, rolled scarf with
# a diamond clasp, kerchief on the chest. It is fitted to the rest skull here,
# reduced for the triangle budget and skinned to the head and chest.
HOOD_SOURCE = ROOT / 'SourceArt/References/EmberKeeper/Meshy_AI_rogue_hood_20261130_generate.fbx'
HOOD_RATIO = .60
existing = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=str(HOOD_SOURCE), use_image_search=False)
arrived = [o for o in bpy.data.objects if o not in existing]
supplied = next(o for o in arrived if o.type == 'MESH')
collapse_mesh(supplied, HOOD_RATIO)
raw = [supplied.matrix_world @ v.co for v in supplied.data.vertices]
raw_faces = [polygon.vertices[:] for polygon in supplied.data.polygons]
for obj in arrived:
    data = obj.data
    bpy.data.objects.remove(obj, do_unlink=True)
    if data is not None and data.users == 0:
        bpy.data.meshes.remove(data)


def bone_tree(names):
    return BVHTree.FromPolygons(rest_points, [f.vertices[:] for f in body.data.polygons
                                              if all(owner[i] in names for i in f.vertices)])


HEAD_T = bone_tree(('Head', 'Jaw', 'Neck'))
GIRDLE_T = bone_tree(('Shoulder_L', 'Shoulder_R', 'Chest', 'UpperArm_L', 'UpperArm_R', 'Spine'))
NECK_Z = 1.600                                  # below this the scarf and collar lie on the shoulders
SKULL_MID = V((0, -.010, 1.752))
HOOD_PITCH = radians(-6)                        # brim lifted a little; owner review 5 asked for it lower
HOOD_FLARE = .10                                # a little more room in the collar for the wide girdle
BRIM_Z = 1.770                                  # tip of the brow star: over the upper part of the eye sockets
STAR = ((-.070, .070), (-.345, -.270), (.060, .230))         # x, y, z ranges in the supplied file


def in_zone(q, zone):
    return all(lo <= q[k] <= hi for k, (lo, hi) in enumerate(zone))


def seated(scale, x, y, z, shrink=1., crown=1.):
    """The supplied hood scaled, tipped back above the neck and moved onto the rest skeleton.

    crown < 1 draws the part round the head in toward the skull and leaves the collar as it is.
    """
    origin = V((x, y, z))
    pivot = V((x, y, 1.700))
    tip = Matrix.Rotation(HOOD_PITCH, 3, 'X')
    points = []
    for q in raw:
        point = origin + q * scale * shrink
        low = smooth((NECK_Z - point.z) / .14)
        point.x = origin.x + (point.x - origin.x) * (1 + HOOD_FLARE * low)
        point.y = origin.y + (point.y - origin.y) * (1 + HOOD_FLARE * low)
        raised = smooth((point.z - 1.615) / .09)
        point = point.lerp(pivot + tip @ (point - pivot), raised)
        around = smooth((point.z - 1.655) / .09)
        points.append(point.lerp(SKULL_MID + (point - SKULL_MID) * crown, around))
    return points


def crossings(points, tree):
    return len(BVHTree.FromPolygons(points, raw_faces).overlap(tree))


# Smallest hood that holds the skull with room to spare, seated so the brim
# ends just above the eye sockets.
star = [i for i, q in enumerate(raw) if in_zone(q, STAR)]
best = None
for scale in (.56, .58, .60, .62, .64, .66, .68, .70, .72):
    for z in (1.575, 1.590, 1.605, 1.620, 1.635, 1.650, 1.665, 1.680):
        for y in (-.030, -.015, 0, .015, .030, .045):
            placed = seated(scale, 0, y, z)
            if crossings(placed, HEAD_T) or crossings(seated(scale, 0, y, z, shrink=.93), HEAD_T):
                continue
            score = abs(min(placed[i].z for i in star) - BRIM_Z) + .5 * abs(y)
            if best is None or score < best[0]:
                best = (score, scale, y, z)
    if best is not None:
        break
assert best is not None, 'the supplied hood does not fit the skull at any tried size'
_, HOOD_SCALE, hood_y, hood_z = best
hood_x = 0.
# Owner review 6: the top looked inflated. A plain scale-down is stopped at once
# by the brow and cheeks, where the cloth already sits close, so the air between
# skull and cloth is reduced instead: the loose crown and back come in, the
# close-fitting edge stays.
HOOD_CROWN = .70                                # share of the gap to the skull that is kept
placed = []
for q in seated(HOOD_SCALE, hood_x, hood_y, hood_z):
    around = smooth((q.z - 1.655) / .09)
    reach = (q - SKULL_MID).length
    out = (q - SKULL_MID).normalized()
    hit = HEAD_T.ray_cast(SKULL_MID + out * .6, -out, .6)
    if around > 0 and hit[0] is not None and reach > .6 - hit[3]:
        skull = .6 - hit[3]
        q = q.lerp(SKULL_MID + out * max(skull + .016, skull + (reach - skull) * HOOD_CROWN), around)
    placed.append(q)
assert not crossings(placed, HEAD_T)
hood_weights = [normalised({'Head': smooth((q.z - 1.585) / .065), 'Chest': 1 - smooth((q.z - 1.585) / .065)}) for q in placed]


def skinned(point, weights):
    blend = Matrix.Identity(4) * 0
    for key, value in weights.items():
        blend = blend + BIND[key] * value
    return blend @ point


# Lay the scarf and collar over the shoulders and arms as they stand in the
# concept pose, with room for the mantle and sleeve that come out from under
# them: whole folds are lifted together, so they keep their thickness.
UNDER_HOOD = BVHTree.FromPolygons(posed_points, [f.vertices[:] for f in body.data.polygons
                                                 if all(owner[i] in ('Shoulder_L', 'Shoulder_R', 'Chest', 'UpperArm_L',
                                                                     'UpperArm_R', 'Spine') for i in f.vertices)])
draped = [skinned(q, w) for q, w in zip(placed, hood_weights)]
hood_tree = BVHTree.FromPolygons(draped, raw_faces)
neck_line = (BIND['Chest'] @ V((0, 0, NECK_Z))).z + .02
neck_axis = jw('Neck')
lift = [0.] * len(draped)
for i, q in enumerate(draped):
    if q.z > neck_line:
        continue
    under = UNDER_HOOD.ray_cast(V((q.x, q.y, q.z + .25)), -UP, .6)
    if under[0] is None:
        continue
    lowest = hood_tree.ray_cast(V((q.x, q.y, q.z - .45)), UP, .9)
    floor_z = lowest[0].z if lowest[0] is not None else q.z
    # Close to the neck the scarf stays where it was modelled, under the jaw.
    away = smooth(((q.xy - neck_axis.xy).length - .095) / .05)
    lift[i] = min(.12, max(0, under[0].z + .034 - floor_z)) * smooth((neck_line - q.z) / .05) * away
near = defaultdict(set)
for face in raw_faces:
    for i in face:
        near[i].update(face)
for _ in range(4):
    lift = [max(lift[i], .85 * sum(lift[j] for j in near[i]) / len(near[i])) if near[i] else lift[i] for i in range(len(lift))]
for q, rise in zip(draped, lift):
    q.z += rise
print('HOOD_FIT scale %.2f crown %.2f at (%.3f, %.3f, %.3f), brim %.3f, lifted vertices %d, largest lift %.3f'
      % (HOOD_SCALE, HOOD_CROWN, hood_x, hood_y, hood_z, min(placed[i].z for i in star), sum(1 for x in lift if x > .001), max(lift)), flush=True)

# The two cast ornaments take the brass: the throat clasp is a separate small
# shell in the supplied mesh, the brow star is found by its place on the brim.
group_of = list(range(len(raw)))


def root(i):
    while group_of[i] != i:
        group_of[i] = group_of[group_of[i]]
        i = group_of[i]
    return i


for face in raw_faces:
    for i in face[1:]:
        group_of[root(i)] = root(face[0])
shell_size = Counter(root(i) for i in range(len(raw)))
main_shell = shell_size.most_common(1)[0][0]
metal = [root(face[0]) != main_shell or in_zone(sum((raw[i] for i in face), V()) / len(face), STAR) for face in raw_faces]
fitted = Geo()
fitted.points = draped
fitted.faces = list(raw_faces)
fitted.slots = [1 if m else 0 for m in metal]
fitted.uv = [None] * len(draped)
fitted.weights = hood_weights
part('Hood | supplied pointed hood with scarf', fitted, [M['hoodcloth'], M['brass']], 'Hood', posed=True)


HOOD_P = BVHTree.FromPolygons(draped, raw_faces)


# ------------------------------------------------------------------ mantle
COLUMNS = 36
# Owner review 1: a black mantle, long at the back, torn away at the front.
# Height of the hem around the turned shoulders: 0 is the sternum, 90 the right
# side, 180 the back. A torn strip is left hanging down the left of the chest.
# The staff arm works on the right in the game stance, so the cloak is open on that side
# as it is on the left: it hangs down the back and behind both arms.
HEM = [(15, 1.470), (40, 1.400), (62, 1.352), (78, 1.318), (100, 1.310), (128, 1.280), (141, .560), (153, .200),
       (165, .110), (180, .075), (205, .100), (225, .200), (240, .540), (252, 1.200), (262, 1.480), (300, 1.495), (330, 1.470),
       (342, 1.240), (352, 1.080), (363, 1.180), (370, 1.440), (375, 1.470)]
TEARS = {14: .140, 15: .040, 16: .110, 17: .210, 18: .030, 19: .090,
         20: .240, 21: .050, 22: .140, 23: .040, 34: .030, 35: .060, 6: .025}
# Burn holes, short slits that part the hem into tongues, and two long rents.
HOLES = {(15, 8), (17, 6), (20, 9), (19, 7), (16, 11)}
HOLES |= {(c, j) for c in (16, 19, 21) for j in (12, 13)}
HOLES |= {(c, 13) for c in (15, 17, 20, 22)}
HOLES |= {(c, j) for c in (18,) for j in (9, 10, 11, 12, 13)}
HANG = (.07, .14, .22, .30, .39, .48, .57, .66, .75, .84, .92, 1.0)
EASE = .018                                     # the cloth stands off whatever carries it
FLARE = .11                                     # and widens as it falls
CLOTH = .012                                    # same weight of cloth as the hood
CAPE_AXIS = V((SHOULDERS.x, SHOULDERS.y + .004, 0))
RISE = SHOULDERS.z - 1.545


def hem_height(theta):
    angle = degrees(theta) % 360
    if angle < HEM[0][0]:
        angle += 360
    for (a0, z0), (a1, z1) in zip(HEM, HEM[1:]):
        if angle <= a1:
            return lerp(z0, z1, smooth((angle - a0) / (a1 - a0)))
    return HEM[-1][1]


def fold(x):
    """Triangle wave: sharp ridges read as pressed pleats on a faceted cloth."""
    x -= floor(x + .5)
    return 1 - 4 * abs(x)


# The mantle is fitted to the body, belt and rags as they stand in the concept
# pose, then bound back to the rest pose.
bpy.context.view_layer.update()
dressed = bpy.context.evaluated_depsgraph_get()
worn_points, worn_faces = [], []
for obj in categories['Belt'] + categories['Apron'] + categories['Rags'] + categories['Fittings']:
    worn = obj.evaluated_get(dressed)
    offset = len(worn_points)
    worn_points += [worn.matrix_world @ v.co for v in worn.data.vertices]
    worn_faces += [tuple(offset + i for i in polygon.vertices) for polygon in worn.data.polygons]
COSTUME_P = BVHTree.FromPolygons(worn_points, worn_faces)


def support_radius(world, z):
    return max(probe(CAPE_P, world, z, .03, axis=CAPE_AXIS), probe(COSTUME_P, world, z, .03, axis=CAPE_AXIS))


thetas = [tau * (i + .5) / COLUMNS for i in range(COLUMNS)]
# Owner review 5: hood and cloak are one mantle. The cloak is as wide as the
# hood's collar and comes out from under its edge, so each column starts at the
# lowest point of the collar in its direction.
collar = [q for q in draped if q.z < neck_line]
edge_z, edge_r = [], []
for theta in thetas:
    world = theta - HEADING
    sector = [q for q in collar if abs(angdiff(np.arctan2(-(q.x - CAPE_AXIS.x), -(q.y - CAPE_AXIS.y)), world)) < radians(7.5)]
    lowest = min(sector, key=lambda q: q.z)
    edge_z.append(lowest.z)
    edge_r.append(max((q.xy - CAPE_AXIS.xy).length for q in sector if q.z < lowest.z + .03))
edge_z = [.25 * edge_z[i - 1] + .5 * edge_z[i] + .25 * edge_z[(i + 1) % COLUMNS] for i in range(COLUMNS)]
edge_r = [.25 * edge_r[i - 1] + .5 * edge_r[i] + .25 * edge_r[(i + 1) % COLUMNS] for i in range(COLUMNS)]


def under_collar(world, radius, fallback, gap):
    """A point tucked against the underside of the hood's collar."""
    hit = HOOD_P.ray_cast(ring_point(world, radius, fallback - .20, CAPE_AXIS), UP, .45)
    z = hit[0].z - gap if hit[0] is not None else fallback
    clear = probe(CAPE_P, world, z, .02, axis=CAPE_AXIS) + CLOTH + .010
    return ring_point(world, max(radius, clear), z, CAPE_AXIS)


hems, shoulders, radii, needed, tucked = [], [], [], [], []
for i, theta in enumerate(thetas):
    world = theta - HEADING
    rim = under_collar(world, edge_r[i] - .016, edge_z[i] + .010, .010)
    tucked.append([under_collar(world, edge_r[i] - .070, edge_z[i] + .060, .016),
                   under_collar(world, edge_r[i] - .042, edge_z[i] + .035, .013), rim])
    zs = rim.z
    rs = (rim.xy - CAPE_AXIS.xy).length
    hem = RISE + hem_height(theta) + TEARS.get(i, 0) + .022 * (i % 2) + .014 * sin(i * 2.3)
    hem = min(hem, zs - .03)
    if 200 < degrees(theta) < 345:
        # Where the left arm leaves the shoulder the cap ends on top of it.
        z = zs - .015
        while z > hem and probe(LEFT_ARM_P, world, z, .008, .05, axis=CAPE_AXIS) <= rs + .004:
            z -= .008
        hem = min(max(hem, z + .014), zs - .002)
    need = [support_radius(world, lerp(zs, hem, f)) + CLOTH + .010 for f in HANG]
    # The cloth runs taut from the shoulder to whatever stands out furthest
    # below it, and hangs from there.
    column, widest = [], rs
    for k, f in enumerate(HANG):
        taut = max([need[k] + .008] + [rs + (need[j] + .008 - rs) * f / HANG[j] for j in range(k + 1, len(HANG))])
        widest = max(taut, widest - .005, rs)
        column.append(widest + EASE + FLARE * ((zs - hem) * f)**1.1)
    hems.append(hem)
    shoulders.append((zs, rs))
    radii.append(column)
    needed.append(need)
for _ in range(2):
    radii = [[max(radii[i][k], .25 * radii[i - 1][k] + .5 * radii[i][k] + .25 * radii[(i + 1) % COLUMNS][k])
              for k in range(len(HANG))] for i in range(COLUMNS)]
cape = Geo()
cape_rows = [[] for _ in range(3 + len(HANG))]
cape_weights = [[] for _ in range(3 + len(HANG))]
for i, theta in enumerate(thetas):
    world = theta - HEADING
    zs, rs = shoulders[i]
    column = [q.copy() for q in tucked[i]]
    hang = [0, 0, 0]
    length = min(1, (zs - hems[i]) / .30)
    for f, radius, need in zip(HANG, radii[i], needed[i]):
        pleat = (.008 + .052 * f) * length * fold(8 * theta / tau + .10 * f * sin(3 * theta))
        column.append(ring_point(world, max(radius + pleat, need), lerp(zs, hems[i], f), CAPE_AXIS))
        hang.append(f)
    if 200 < degrees(theta) < 345:
        for p in column[3:]:
            # Lay the cloth over whatever part of the raised arm is under it.
            hit = LEFT_ARM_P.ray_cast(p + UP * .12, -UP, .14)
            if hit[0] is not None:
                p.z = max(p.z, hit[0].z + .018)
    for row, (p, f) in enumerate(zip(column, hang)):
        right = .80 * exp(-(angdiff(theta, radians(95)) / radians(52))**2) * smooth(f * 1.7 + (.25 if row == 2 else 0))
        left = .50 * exp(-(angdiff(theta, radians(270)) / radians(45))**2) * smooth(f * 1.7 + (.2 if row == 2 else 0))
        # Below the ribs the mantle rides its own chain of three bones.
        first = smooth((1.34 - p.z) / .20)
        second = smooth((1.02 - p.z) / .20)
        third = smooth((.60 - p.z) / .20)
        right *= 1 - first
        left *= 1 - first
        trunk = 1 - right - left
        cape_rows[row].append(p)
        cape_weights[row].append(normalised({
            'Chest': trunk * (1 - first), 'Mantle_1': trunk * first * (1 - second),
            'Mantle_2': trunk * first * second * (1 - third), 'Mantle_3': trunk * first * second * third,
            'UpperArm_R': right, 'UpperArm_L': left}))
ROWS = len(cape_rows)
points = [p for row in cape_rows for p in row]
faces = [(j * COLUMNS + i, j * COLUMNS + (i + 1) % COLUMNS, (j + 1) * COLUMNS + (i + 1) % COLUMNS, (j + 1) * COLUMNS + i)
         for j in range(ROWS - 1) for i in range(COLUMNS) if (i, j) not in HOLES]
uv = [((i + .5) / COLUMNS, 1 - j / (ROWS - 1)) for j in range(ROWS) for i in range(COLUMNS)]
cape.add(points, faces, 0, uv, [w for row in cape_weights for w in row])
part('Mantle | torn soot-black robe', thicken(cape, CLOTH, lambda p: V((CAPE_AXIS.x, CAPE_AXIS.y, p.z))),
     [M['mantle']], 'Mantle', posed=True)

# Short ragged sleeve of the same cloth over the bare left arm. It is authored
# on the rest arm and follows it; the armpit side stays open.
arm = rig.data.bones['UpperArm_L']
arm_head, arm_tail = RW @ arm.head_local, RW @ arm.tail_local
along_arm = (arm_tail - arm_head).normalized()
over = (UP - along_arm * UP.dot(along_arm)).normalized()
across_arm = along_arm.cross(over)
sleeve = Geo()
SPAN = 9
points, uv, weights = [], [], []
for j, (reach, radius, hold) in enumerate(((.018, .052, .70), (.060, .058, .92), (.105, .062, 1), (.150, .066, 1), (.190, .070, 1))):
    for k in range(SPAN):
        angle = radians(-132 + 264 * k / (SPAN - 1))
        ragged_end = (.030 * abs(sin(k * 1.9)) - .022 * (k % 2)) if j == 4 else 0
        fold_ = .006 * (1 if k % 2 else -1) * j / 4
        points.append(arm_head + along_arm * (reach + ragged_end) + (over * cos(angle) + across_arm * sin(angle)) * (radius + fold_))
        uv.append((.55 + .4 * k / (SPAN - 1), .78 - .12 * j))
        weights.append(normalised({'UpperArm_L': hold, 'Chest': 1 - hold}))
faces = [(j * SPAN + k, j * SPAN + k + 1, (j + 1) * SPAN + k + 1, (j + 1) * SPAN + k) for j in range(4) for k in range(SPAN - 1)]
sleeve.add(points, faces, 0, uv, weights)
part('Mantle | ragged left sleeve', thicken(sleeve, .004, lambda p: arm_head + along_arm * (p - arm_head).dot(along_arm)),
     [M['mantle']], 'Sleeve')

# ------------------------------------------------------------------ mitten
GLOVE = Geo()
HAND = {'Hand_R': 1}


def polar(radius, angle):
    """Around the grip in the plane of the fingers: 0 is the palm side, 90 beyond the shaft."""
    a = radians(angle)
    return -PALM * radius * cos(a) + YH * radius * sin(a)


def slab(centre, outer, width, height):
    """Rounded cross-section of the mitten: width along the shaft axis."""
    return [centre + A * a * width + outer * b * height
            for a, b in ((-1, -.45), (-.72, -1), (.72, -1), (1, -.45), (1, .45), (.72, 1), (-.72, 1), (-1, .45))]


forearm_dir = (WRIST - ELBOW).normalized()
back = -PALM
stations = [
    slab(WRIST - forearm_dir * .018, back, .043, .031),
    slab(WRIST + YH * .020 + back * .002, back, .047, .031),
    slab(WRIST.lerp(KNUCKLE, .58) + back * .004, back, .054, .029),
    slab(KNUCKLE + YH * .004 + back * .009, (back * .92 + YH * .39).normalized(), .056, .021),
]
for angle, radius, height in ((66, .041, .016), (110, .0385, .0155), (154, .0375, .015),
                              (198, .0375, .0145), (242, .037, .014), (284, .0365, .0125)):
    offset = polar(radius, angle)
    stations.append(slab(GRIP + offset, offset.normalized(), .052 - .00002 * angle, height))
mitt = section_tube(stations)
GLOVE.add(mitt[0], mitt[1], 0, [(u, .2 + .5 * v) for u, v in mitt[2]], HAND)
thumb_path = [GRIP + A * .044 + polar(.044, 338), GRIP + A * .064 + polar(.041, 292), GRIP + A * .071 + polar(.0395, 244),
              GRIP + A * .070 + polar(.0385, 198), GRIP + A * .064 + polar(.0375, 150)]
thumb = tube(thumb_path, [.0215, .0195, .0175, .015, .0105], 6, first=A)
GLOVE.add(thumb[0], thumb[1], 0, [(u, .2 + v) for u, v in thumb[2]], HAND)

# Wide stitched cuff over the forearm with a turned lip.
cuff_u = forearm_dir.cross(PALM).normalized()
cuff_v = forearm_dir.cross(cuff_u)
cuff = []
for along, radius, squash, blend in ((-.132, .047, .86, 0), (-.150, .050, .86, 0), (-.150, .058, .88, 0),
                                     (-.128, .0575, .88, 0), (-.070, .052, .86, 0), (-.022, .048, .86, .5),
                                     (.004, .046, .82, 1)):
    centre = WRIST + forearm_dir * along
    cuff.append(([centre + (cuff_u * cos(tau * k / 9) + cuff_v * squash * sin(tau * k / 9)) * radius for k in range(9)], blend))
points = [p for row, _ in cuff for p in row]
weights = [normalised({'LowerArm_R': 1 - blend, 'Hand_R': blend}) for row, blend in cuff for _ in row]
faces = [(j * 9 + k, j * 9 + (k + 1) % 9, (j + 1) * 9 + (k + 1) % 9, (j + 1) * 9 + k) for j in range(len(cuff) - 1) for k in range(9)]
faces.append(tuple(range(9)))             # dark floor inside the cuff mouth
uv = [(k / 9, (.99, .97, .92, .86, .55, .30, .2)[j]) for j in range(len(cuff)) for k in range(9)]
GLOVE.add(points, faces, 0, uv, weights)
part('Mitten | scorched hide gauntlet', GLOVE, [M['glove']], 'Glove', posed=True)


# ----------------------------------------------------------------- crozier
STAFF = {'Staff': 1}
HANG_W = {'Brazier': 1}
s_ground = -(GRIP.z - .002) / A.z
s_top = (STAFF_TOP_Z - GRIP.z) / A.z


def shaft_point(s):
    wobble = HOOK * .0045 * sin(5.1 * s) + SIDE * .0040 * sin(7.3 * s + .4 * s * s)
    held = smooth(abs(s) / .12) * smooth((s_top - s) / .15) * smooth((s - s_ground - .15) / .15)
    return GRIP + A * s + wobble * held


staff = Geo()
low = [s_ground + .20 + (-.150 - s_ground - .20) * i / 6 for i in range(7)]
staff.add(*tube([shaft_point(s) for s in low], [.0195, .0200, .0190, .0195, .0185, .0190, .0185], 8, twist=.21, first=HOOK)[:2],
          0, None, STAFF)
high = [-.150 + (s_top + .012 + .150) * i / 6 for i in range(7)]
bound = tube([shaft_point(s) for s in high], [.0205, .0200, .0200, .0195, .0190, .0185, .0175], 8, twist=.17, first=HOOK)
staff.add(bound[0], bound[1], 1, [(u, v * 1.6) for u, v in bound[2]], STAFF)

# Forged crook: angular stations, tapering toward the hanging eye.
angles = [0, 26, 52, 78, 104, 130, 156, 180, 200, 218]
crook = [ARC - HOOK * HOOK_RADIUS * cos(radians(a)) + A * HOOK_RADIUS * 1.12 * sin(radians(a)) for a in angles]
crook_r = [.0215, .0212, .0206, .0198, .0188, .0177, .0165, .0152, .0138, .0120]
staff.add(*tube(crook, crook_r, 6, squash=.82, first=SIDE)[:2], 2, None, STAFF)

# Iron shoe and spike, collars above the shoe and at both ends of the binding.
shoe = [(0, 0), (.021, .090), (.028, .104), (.028, .136), (.0215, .150), (.0195, .205)]
staff.add(*lathe(GRIP + A * s_ground, A, HOOK, shoe, 8)[:2], 2, None, STAFF)
for s, radius in ((s_ground + .43, .0265), (-.165, .0270), (.150, .0265), (s_top - .020, .0255)):
    collar = [(0, -.016), (radius - .006, -.016), (radius, -.011), (radius, .011), (radius - .006, .016), (0, .016)]
    staff.add(*lathe(shaft_point(s), A, HOOK, collar, 8, phase=tau / 16)[:2], 2, None, STAFF)

# Crossed rawhide lashing on the lower shaft.
lash_low, lash_high = s_ground + .47, -.205
for hand in (1, -1):
    path = []
    for i in range(15):
        f = i / 14
        s = lerp(lash_low, lash_high, f)
        a = hand * tau * 1.5 * f + (0 if hand > 0 else pi)
        path.append(shaft_point(s) + (HOOK * cos(a) + SIDE * sin(a)) * .0215)
    staff.add(*tube(path, .0048, 4)[:2], 3, None, STAFF)

# Eye on the hook for the chains.
eye = []
for k in range(8):
    a = tau * k / 8
    eye.append(TIP - UP * .010 + (HOOK * cos(a) + UP * sin(a)) * .011)
eye.append(eye[0])
staff.add(*tube(eye, .0032, 4, cap=False)[:2], 2, None, STAFF)
part('Crozier | charred shaft and forged crook', staff, [M['wood'], M['wrap'], M['iron'], M['lash']], 'Staff', posed=True)
brazier = Geo()
SIDES = 8
bx, by = HOOK.copy(), UP.cross(HOOK).normalized()
bx = (bx - UP * bx.dot(UP)).normalized()
by = UP.cross(bx)

# Three chains spread from the eye to the rim.
for k in range(3):
    a = tau * (k / 3 + .08)
    rim = BOWL + (bx * cos(a) + by * sin(a)) * .071
    brazier.add(*tube([RING - UP * .004, rim], .0027, 3)[:2], 0, None, HANG_W)
outer = [(.068, .000), (.075, .000), (.080, -.009), (.077, -.047), (.051, -.073), (.022, -.089),
         (.012, -.098), (.018, -.108), (.010, -.121), (0, -.138)]
shell = lathe(BOWL, UP, bx, outer, SIDES)

# Glowing diamond piercings in the tall band of the bowl.
band = [f for f in shell[1] if len(f) == 4 and all(abs((shell[0][i] - BOWL).z + .028) < .022 for i in f)]
keep = [f for f in shell[1] if f not in band]
brazier.add(shell[0], keep, 0, shell[2], HANG_W)
for face in band:
    c = [shell[0][i] for i in face]
    middle = sum(c, V()) / 4
    t, r, b, l = (c[0] + c[3]) / 2, (c[3] + c[2]) / 2, (c[2] + c[1]) / 2, (c[1] + c[0]) / 2
    diamond = [middle + (p - middle) * .62 for p in (t, r, b, l)]
    points = c + diamond          # 0-3 corners, 4 top, 5 right, 6 bottom, 7 left
    web = [(0, 3, 4), (3, 5, 4), (3, 2, 5), (2, 6, 5), (2, 1, 6), (1, 7, 6), (1, 0, 7), (0, 4, 7)]
    brazier.add(points, web, 0, None, HANG_W)
    brazier.add(points, [(4, 5, 6, 7)], 2, None, HANG_W)
inner = [(.068, 0), (.061, -.012), (.040, -.044), (0, -.054)]
brazier.add(*lathe(BOWL, UP, bx, inner, SIDES)[:2], 1, None, HANG_W)
for k in range(8):
    a = tau * k / 8 + RNG.uniform(-.3, .3)
    radius = RNG.uniform(.012, .042) if k else 0
    centre = BOWL + (bx * cos(a) + by * sin(a)) * radius + UP * RNG.uniform(-.030, -.004)
    stone = rock(centre, RNG.uniform(.017, .024))
    brazier.add(stone[0], stone[1][:4], 3 if k % 3 else 1, None, HANG_W)      # upper faces
    brazier.add(stone[0], stone[1][4:], 1, None, HANG_W)
part('Brazier | hanging pierced bowl and coals', brazier, [M['brass'], M['coal'], M['ember'], M['ember']], 'Brazier', posed=True)
flame = Geo()
for k, (reach, height, lean) in enumerate(((.000, .100, .018), (.026, .066, -.014), (.024, .058, .020))):
    a = tau * k / 3 + .6
    root = BOWL + (bx * cos(a) + by * sin(a)) * reach - UP * .004
    bend = (bx * cos(a + 1.3) + by * sin(a + 1.3)) * lean
    tongue = [root, root + UP * height * .22, root + UP * height * .62 + bend * .45, root + UP * height + bend]
    flame.add(*tube(tongue, [.019, .023, .013, .0012], 4, twist=.5)[:2], 0, None, {'Flame': 1})
part('Brazier | flame tongues', flame, [M['flame']], 'Flame', posed=True)

# Fire drawn from the bowl to the palm: two faceted strands twisting round the line.
stream = Geo()
stream_start, stream_end = BOWL + UP * .03, PALM_L
stream_axis = (stream_end - stream_start).normalized()
stream_u = stream_axis.cross(UP).normalized()
stream_v = stream_axis.cross(stream_u)
for strand, phase in enumerate((0., pi)):
    path, radii_ = [], []
    for k in range(8):
        f = k / 7
        swirl = phase + 5.2 * f
        wide = .016 * sin(pi * f)
        path.append(stream_start.lerp(stream_end, f) + (stream_u * cos(swirl) + stream_v * sin(swirl)) * wide)
        radii_.append((.020, .026, .024, .021, .018, .015, .011, .004)[k] * (1 if strand == 0 else .7))
    stream.add(*tube(path, radii_, 4, twist=.4)[:2], strand, None, {'FireStream': 1})
part('Effect | fire stream', stream, [M['flame'], M['ember']], 'Effects', posed=True)

# The ball itself. Owner review of the clips: bigger, rounder and busier, a ball
# of lightning rather than a small flame. A round faceted core, six crooked arcs
# crawling over it and short sparks standing off it; the clips spin it.
ball = Geo()
BALL_RADIUS = .085
golden = (1 + sqrt(5)) / 2
round_points = [V(c).normalized() for c in ((-1, golden, 0), (1, golden, 0), (-1, -golden, 0), (1, -golden, 0),
                                            (0, -1, golden), (0, 1, golden), (0, -1, -golden), (0, 1, -golden),
                                            (golden, 0, -1), (golden, 0, 1), (-golden, 0, -1), (-golden, 0, 1))]
round_faces = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6),
               (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7),
               (9, 8, 1)]
halfway = {}


def between(i, j):
    key = (min(i, j), max(i, j))
    if key not in halfway:
        halfway[key] = len(round_points)
        round_points.append((round_points[i] + round_points[j]).normalized())
    return halfway[key]


finer = []
for i, j, k in round_faces:
    ij, jk, ki = between(i, j), between(j, k), between(k, i)
    finer += [(i, ij, ki), (ij, j, jk), (ki, jk, k), (ij, jk, ki)]
ball.add([PALM_L + c * BALL_RADIUS for c in round_points], finer, 0, None, {'Fireball': 1})
crackle = np.random.default_rng(31)
for k in range(6):
    normal = V(crackle.normal(size=3)).normalized()
    side_a = normal.cross(V((0, 0, 1)) if abs(normal.z) < .9 else V((1, 0, 0))).normalized()
    side_b = normal.cross(side_a)
    start, sweep = crackle.uniform(0, tau), crackle.uniform(.55, .80) * tau
    path = []
    for i in range(11):
        angle = start + sweep * i / 10
        reach_ = BALL_RADIUS * 1.20 + crackle.uniform(-.012, .024)
        path.append(PALM_L + (side_a * cos(angle) + side_b * sin(angle)) * reach_ + normal * crackle.uniform(-.014, .014))
    ball.add(*tube(path, [.0025, .0055, .0070, .0070, .0065, .0070, .0070, .0065, .0055, .0040, .0015], 3)[:2], 1, None, {'Fireball': 1})
for k in range(9):
    out_ = V(crackle.normal(size=3)).normalized()
    bend_ = V(crackle.normal(size=3)) * .012
    spark = [PALM_L + out_ * BALL_RADIUS * .92, PALM_L + out_ * BALL_RADIUS * 1.35 + bend_,
             PALM_L + out_ * (BALL_RADIUS * 1.62 + crackle.uniform(0, .035)) - bend_ * .6]
    ball.add(*tube(spark, [.0085, .0050, .0010], 3)[:2], 2, None, {'Fireball': 1})
part('Effect | fireball', ball, [M['ballcore'], M['ballarc'], M['ember']], 'Effects', posed=True)

# Mount points for the gameplay effects: the fire source and the throwing palm.
mounts = {}
for name, bone, position in (('Mount_BrazierFire', 'Brazier', BOWL + UP * .02), ('Mount_CastHand_L', 'Hand_L', PALM_L)):
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_size = .05
    kit.objects.link(empty)
    empty.parent = rig
    empty.parent_type = 'BONE'
    empty.parent_bone = bone
    bpy.context.view_layer.update()
    empty.matrix_world = Matrix.Translation(position)
    mounts[name] = empty


# ---------------------------------------------------------- pose as a take


def pose_action(name):
    snapshot = {bone.name: (bone.location.copy(), bone.rotation_quaternion.copy()) for bone in rig.pose.bones}
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    rig.animation_data_create().action = action
    for key, (location, rotation) in snapshot.items():
        bone = rig.pose.bones[key]
        bone.location = location
        bone.rotation_quaternion = rotation
        for frame_ in (1, 2):
            bone.keyframe_insert('rotation_quaternion', frame=frame_, group=key)
            if key == 'Hips':
                bone.keyframe_insert('location', frame=frame_, group=key)
    for key in EFFECT_BONES:
        bone = rig.pose.bones[key]
        bone.scale = (.001, .001, .001)
        for frame_ in (1, 2):
            bone.keyframe_insert('scale', frame=frame_, group=key)
    scene.frame_set(1)
    bpy.context.view_layer.update()
    return action


concept_pose = pose_action('EmberKeeper_Concept_Pose')
scene.frame_start, scene.frame_end = 1, 2
bpy.context.view_layer.update()


# ----------------------------------------------------------------- numbers
for obj in assets:
    obj.data.calc_loop_triangles()
numbers = {group: sum(len(o.data.loop_triangles) for o in objects) for group, objects in categories.items()}
numbers['Skeleton'] = len(body.data.loop_triangles)
total = sum(numbers.values())
print('TRIANGLE_BUDGET', total, numbers, flush=True)
assert total <= TRIANGLE_LIMIT, numbers
graph = bpy.context.evaluated_depsgraph_get()


def posed(obj):
    shape = obj.evaluated_get(graph)
    return shape.data, [shape.matrix_world @ v.co for v in shape.data.vertices]


def tree_of(obj):
    data, points = posed(obj)
    return BVHTree.FromPolygons(points, [p.vertices[:] for p in data.polygons])


anatomy = tree_of(body)
for group_name, objects in categories.items():
    where = Counter()
    for obj in objects:
        for body_face, _ in anatomy.overlap(tree_of(obj)):
            where[owner[body.data.polygons[body_face].vertices[0]]] += 1
    if where:
        print('CONTACT_AT', group_name, dict(where.most_common(6)), flush=True)
contacts = {group: sum(len(anatomy.overlap(tree_of(o))) for o in objects) for group, objects in categories.items()}
staff_tree = tree_of(categories['Staff'][0])
contacts['staff_to_cloth'] = sum(len(staff_tree.overlap(tree_of(o))) for g in ('Apron', 'Rags', 'Mantle', 'Hood') for o in categories[g])
contacts['staff_to_glove'] = len(staff_tree.overlap(tree_of(categories['Glove'][0])))
brazier_tree = tree_of(categories['Brazier'][0])
contacts['brazier_to_body_and_hood'] = len(brazier_tree.overlap(anatomy)) + len(brazier_tree.overlap(tree_of(categories['Hood'][0])))
print('CONTACT_TRIANGLE_PAIRS', contacts, flush=True)
everything = [p for obj in assets for p in posed(obj)[1]]
bounds = {axis: (min(p[i] for p in everything), max(p[i] for p in everything)) for i, axis in enumerate('xyz')}
staff_points = posed(categories['Staff'][0])[1]
measure = {
    'figure_height_m': max(p.z for p in posed(body)[1]),
    'with_hood_m': max(p.z for o in categories['Hood'] for p in posed(o)[1]),
    'hood_rest_width_m': max(v.co.x for v in categories['Hood'][0].data.vertices if v.co.z > 1.68) - min(v.co.x for v in categories['Hood'][0].data.vertices if v.co.z > 1.68),
    'hood_scale': HOOD_SCALE, 'hood_crown_scale': HOOD_CROWN, 'hood_origin_m': (hood_x, hood_y, hood_z), 'hood_collar_flare': HOOD_FLARE,
    'hood_pitch_deg': degrees(HOOD_PITCH), 'hood_reduction_ratio': HOOD_RATIO,
    'hood_rest_top_m': max(v.co.z for v in categories['Hood'][0].data.vertices),
    'hood_rest_back_m': max(v.co.y for v in categories['Hood'][0].data.vertices if v.co.z > 1.68),
    'staff_length_m': max((p - GRIP).dot(A) for p in staff_points) - min((p - GRIP).dot(A) for p in staff_points),
    'staff_top_m': max(p.z for p in staff_points),
    'staff_foot_m': min(p.z for p in staff_points),
    'floor_m': min(p.z for p in posed(body)[1]),
    'grip_height_m': GRIP.z,
    'brazier_rim_m': tuple(BOWL),
    'cast_palm_m': tuple(PALM_L),
    'bounds_m': bounds,
}
print('MEASURE', json.dumps(measure, default=lambda v: [round(x, 4) for x in v]), flush=True)


# ----------------------------------------------------------------- renders
camera = scene.camera
camera.data.type = 'ORTHO'
camera.data.clip_end = 40
scene.render.engine = 'BLENDER_EEVEE'
if hasattr(scene, 'eevee') and hasattr(scene.eevee, 'taa_render_samples'):
    scene.eevee.taa_render_samples = 32
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.view_settings.view_transform = 'AgX'
scene.view_settings.look = 'AgX - Medium High Contrast'
scene.view_settings.exposure = -.18
world = bpy.data.worlds.new('Warm crypt studio')
world.use_nodes = True
background = next(n for n in world.node_tree.nodes if n.type == 'BACKGROUND')
background.inputs['Color'].default_value = (.150, .109, .083, 1)
background.inputs['Strength'].default_value = .55
scene.world = world
floor_mat = material('Warm stone studio', (.115, .086, .066), .94)
floor = bpy.data.meshes.new('Studio floor')
floor.from_pydata([(-100, -100, -.003), (100, -100, -.003), (100, 100, -.003), (-100, 100, -.003)], [], [(0, 1, 2, 3)])
floor.materials.append(floor_mat)
ground = bpy.data.objects.new('Studio floor', floor)
scene.collection.objects.link(ground)
sweep = [[V((x, 1.3 + 1.42 * sin(t), -.003 + 1.42 * (1 - cos(t)))) for x in (-8, 8)] for t in np.linspace(.002, pi / 2, 20)]
sweep.append([V((x, 2.72, 6)) for x in (-8, 8)])
curve = bpy.data.meshes.new('Studio backdrop')
curve.from_pydata([p for row in sweep for p in row], [], [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(len(sweep) - 1)])
for face in curve.polygons:
    face.use_smooth = True
curve.materials.append(floor_mat)
backdrop = bpy.data.objects.new('Studio backdrop', curve)
scene.collection.objects.link(backdrop)
for name, location, power, size, colour in (('Key', (-2.6, -3.2, 4.45), 760, 2.45, (1, .79, .59)),
                                            ('Fill', (2.6, -1.5, 2.4), 170, 3.5, (.83, .87, 1)),
                                            ('Rim', (1.1, 2.1, 3.6), 395, 2.7, (1, .72, .49))):
    light = scene.objects[name]
    light.location = location
    light.data.energy = power
    light.data.size = size
    light.data.color = colour
    light.rotation_euler = (V((0, 0, 1)) - light.location).to_track_quat('-Z', 'Y').to_euler()
glow_data = bpy.data.lights.new('Studio brazier glow', 'POINT')
glow_data.energy = 11
glow_data.color = (1, .46, .16)
glow_data.shadow_soft_size = .05
glow = bpy.data.objects.new('Studio brazier glow', glow_data)
scene.collection.objects.link(glow)
glow.location = BOWL + UP * .05
studio = [scene.objects[n] for n in ('Key', 'Fill', 'Rim')] + [backdrop]
studio_home = [o.matrix_world.copy() for o in studio]


def view(filename, offset, look, scale, size=(720, 1000)):
    orbit = Matrix.Rotation(float(np.arctan2(offset[0], -offset[1])), 4, 'Z')
    for obj, home in zip(studio, studio_home):
        obj.matrix_world = orbit @ home
    scene.render.resolution_x, scene.render.resolution_y = size
    camera.location = V(look) + V(offset).normalized() * 6
    camera.rotation_euler = (V(look) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.ortho_scale = scale
    scene.render.filepath = str(PROOF / filename)
    bpy.ops.render.render(write_still=True)


CONCEPT = (-.17, -1, .075)
centre_x = (bounds['x'][0] + bounds['x'][1]) / 2
shots = [
    ('EmberKeeper.png', CONCEPT, (centre_x * .6, 0, .985), 2.16, (720, 1000)),
    ('EmberKeeper-Front.png', (0, -1, .03), (centre_x, 0, .985), 2.16, (720, 1000)),
    ('EmberKeeper-Left.png', (1, -.12, .03), (0, -.08, .985), 2.16, (720, 1000)),
    ('EmberKeeper-Right.png', (-1, -.12, .03), (0, -.08, .985), 2.16, (720, 1000)),
    ('EmberKeeper-Back.png', (.22, 1, .10), (centre_x * .6, 0, .985), 2.16, (720, 1000)),
    ('Detail-Hood-Brazier.png', (-.30, -1, .06), (.14, 0, 1.68), .78, (900, 760)),
    ('Detail-Teeth.png', (-.22, -1, -.12), tuple(RW @ rig.pose.bones['Jaw'].head + V((0, -.07, .0))), .26, (760, 620)),
    ('Detail-Hood-Side.png', (-1, -.10, .04), (0, -.02, 1.66), .78, (760, 760)),
    ('Detail-Mitten-Grip.png', (-.50, -1, .16), tuple(GRIP), .50, (760, 760)),
    ('Detail-Belt-Apron.png', (-.30, -1, .05), (.0, 0, .98), .86, (760, 900)),
    ('Detail-Left-Shoulder.png', (.62, -1, .30), tuple(jw('UpperArm_L')), .62, (760, 760)),
]
for shot in shots:
    view(*shot)

# The same cameras on a single neutral material: masses before surface.
clay = material('Review clay', (.56, .53, .47), .82)
bpy.context.view_layer.material_override = clay
glow.hide_render = True
for name, offset, look, scale, size in shots[:5]:
    view(name.replace('EmberKeeper', 'Clay'), offset, look, scale, size)
bpy.context.view_layer.material_override = None
glow.hide_render = False

# Authored edges over the clay.
ink = bpy.data.materials.new('Review graphite')
ink.use_nodes = True
ink_out = next(n for n in ink.node_tree.nodes if n.type == 'OUTPUT_MATERIAL')
ink_emit = ink.node_tree.nodes.new('ShaderNodeEmission')
ink_emit.inputs['Color'].default_value = (.020, .022, .022, 1)
ink.node_tree.links.new(ink_emit.outputs['Emission'], ink_out.inputs['Surface'])
graph = bpy.context.evaluated_depsgraph_get()
frozen = []
for obj in assets:
    shape = obj.evaluated_get(graph)
    for label, mat in (('clay', clay), ('wire', ink)):
        copy = bpy.data.objects.new('Review %s | %s' % (label, obj.name), bpy.data.meshes.new_from_object(shape, depsgraph=graph))
        copy.matrix_world = shape.matrix_world.copy()
        copy.data.materials.clear()
        copy.data.materials.append(mat)
        for polygon in copy.data.polygons:
            polygon.material_index = 0
        scene.collection.objects.link(copy)
        if label == 'wire':
            lines = copy.modifiers.new('Edges', 'WIREFRAME')
            lines.thickness = .0026 if obj is not body else .0016
            lines.use_replace = True
            lines.use_even_offset = False
            copy.visible_shadow = False
        frozen.append(copy)
    obj.hide_render = True
glow.hide_render = True
view('Wire.png', *shots[0][1:])
view('Wire-Back.png', *shots[4][1:])
glow.hide_render = False
for copy in frozen:
    data = copy.data
    bpy.data.objects.remove(copy, do_unlink=True)
    bpy.data.meshes.remove(data)
for obj in assets:
    obj.hide_render = False

# Bare anatomy in the same pose and camera, for the body-versus-costume pair.
for obj in assets[1:]:
    obj.hide_render = True
view('Bare-Skeleton.png', *shots[0][1:])
for obj in assets[1:]:
    obj.hide_render = False

# Rest pose: the cloth as authored around the A-pose.
rig.animation_data.action = None
for bone in rig.pose.bones:
    bone.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()
glow.hide_render = True
view('Rest-Front.png', (0, -1, .03), (0, 0, .985), 2.16)
view('Rest-Back.png', (0, 1, .03), (0, 0, .985), 2.16)
glow.hide_render = False
rig.animation_data.action = concept_pose
rig.animation_data.action_slot = concept_pose.slots[0]
scene.frame_set(1)
bpy.context.view_layer.update()
view('EmberKeeper.png', *shots[0][1:])
credit = bpy.data.texts.new('Ember Keeper | source')
credit.write('Concept 01: Ember Keeper (Docs/Art/Concepts/Skeletons/Crypt-Roster-v1/01-ember-keeper.png). '
             'Family body: owner-approved skeleton v4, adapted from the owner-provided SkeletonWarrior; '
             'BodyParts3D, (c) The Database Center for Life Science, licensed under CC Attribution 4.0 International. '
             'Costume, mitten, crozier and brazier are original, authored in Tools/Art/EmberKeeper/build.py.')
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'EmberKeeper.blend'))
(PROOF / 'measurements.json').write_text(json.dumps({
    'triangles': numbers, 'triangle_total': total, 'triangle_limit': TRIANGLE_LIMIT,
    'bone_count': len(rig.data.bones), 'added_bones': ADDED_BONES,
    'mounts': sorted(mounts), 'takes': sorted(a.name for a in bpy.data.actions),
    'contact_triangle_pairs_concept_pose': contacts, 'measurements': measure,
    'materials': sorted(m.name for m in M.values()),
}, indent=2, default=lambda v: [round(x, 4) for x in v]) + '\n', encoding='utf-8')
print('SAVED', OUT / 'EmberKeeper.blend', flush=True)
