"""Build the Ember Keeper's projectile: the ball of lightning in flight and its burst on contact.

Run from the checkout root after build.py:
    blender -b --factory-startup --python Tools/Art/EmberKeeper/fireball.py

The projectile is its own small asset, because in the game it leaves the hand and
lives on its own. Everything is driven by bones, so both clips travel in the FBX:

    Fireball_Flight   0.5 s loop  the ball tumbles, the burst parts are hidden
    Fireball_Explode  1.8 s       contact with the floor or a player: the ball swells and
                                  goes, a white flash in a pale halo, a round ball of fire
                                  centred on the contact (a hot core in a darker shell),
                                  broad licking flame tongues that leave it in every
                                  direction and curl upward, streaking sparks and tumbling
                                  embers, soot that rolls up after the fire, and on a floor
                                  a wave of fire that leaves small fires burning where it passed

Owner, 30 Nov: more fire in the burst, no lightning in it, and a bigger one; the same
burst for both attacks. The lightning stays on the flying ball only.

Owner again: add detail. Colour now runs along every tongue, and glare, sparks, soot and
the small fires on the floor were added.

Owner, 1 Dec: the burst is a sphere; on a floor its lower half is under the floor. The
fire is see-through, and the tongues are broad curling flames, not needles.

The burst is centred on the contact point and round, so the same clip serves a hit on
the floor (the floor itself hides the lower half) and a hit on a body (the whole ball
shows); what belongs to a floor (the wave and the small fires) is a mesh
of its own, "Fireball | ground", which the game hides for a hit on a body. Everything
else is one skinned mesh, so a burst costs two renderers. Bones: Ball, Flash, Glare,
Blast, Blaze, Ring, Flame_01..20, Ember_01..18, Spark_01..12, Smoke_01..05, Tuft_01..06
(scale 0 = hidden).
"""
from math import cos, pi, radians, sin, sqrt, tau
from pathlib import Path
import json

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

ROOT = Path.cwd()
OUT = ROOT / 'SourceArt/Original/EmberKeeper'
PROOF = ROOT / 'Logs/acceptance/ember-keeper-animation'
PROOF.mkdir(parents=True, exist_ok=True)
V = Vector
UP = V((0, 0, 1))
FPS = 60
EMBERS = 18
FLAMES = 20                                     # tongues spread evenly over the ball of fire
SPARKS, SMOKES, TUFTS = 12, 5, 6
rng = np.random.default_rng(57)

bpy.ops.wm.open_mainfile(filepath=str(OUT / 'EmberKeeper.blend'), use_scripts=False)
scene = bpy.context.scene
scene.render.fps = FPS
keeper = bpy.data.objects['Ember_Keeper']
held = bpy.data.objects['Effect | fireball']
core_mat, arc_mat, ember_mat = (bpy.data.materials[n] for n in (
    'Ember | ball lightning core', 'Ember | ball lightning arcs', 'Ember | live coal'))
centre = V(keeper.data.bones['Fireball'].head_local)
ball_points = [v.co - centre for v in held.data.vertices]
ball_faces = [(tuple(p.vertices), p.material_index) for p in held.data.polygons]
BALL_RADIUS = .085


def fire_material(name, colour, glow, strength, alpha=1.):
    """A flat glowing colour, set up like the ball's own materials; below alpha 1 it is see-through."""
    result = core_mat.copy()
    result.name = name
    shader = next(n for n in result.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = (*colour, 1)
    shader.inputs['Emission Color'].default_value = (*glow, 1)
    shader.inputs['Emission Strength'].default_value = strength
    shader.inputs['Alpha'].default_value = alpha
    if alpha < 1:
        result.surface_render_method = 'DITHERED'      # resolved per pixel: the core shows through the shell without sorting faults
        result.use_backface_culling = False
    result.diffuse_color = (*colour, alpha)
    return result


# The glow stays near 1: stronger, and the orange burns out to yellow-white wherever nothing tone-maps it.
# Colours are linear light: an orange that shows as (1, .55, .10) on screen is (1, .26, .01) here.
# Alpha: the hot core is the densest, the dark outer fire the thinnest, so the core glows through the shell.
ALPHA = {'hot': .72, 'fire': .52, 'deep': .40, 'flash': .78, 'halo': .26, 'soot': .58}
fire_mat = fire_material('Ember | burst fire', (.50, .13, .006), (1., .26, .012), 1.10, ALPHA['fire'])
deep_mat = fire_material('Ember | burst fire deep', (.42, .028, .003), (.90, .055, .005), 1.05, ALPHA['deep'])
hot_mat = fire_material('Ember | burst fire hot', (.50, .34, .05), (1., .68, .10), 1.10, ALPHA['hot'])
flash_mat = fire_material('Ember | burst flash', (.50, .46, .32), (1., .90, .62), 1.20, ALPHA['flash'])
halo_mat = fire_material('Ember | burst halo', (.50, .30, .10), (1., .62, .24), 1.05, ALPHA['halo'])
smoke_mat = fire_material('Ember | burst soot', (.040, .034, .031), (0., 0., 0.), 0., ALPHA['soot'])
next(n for n in smoke_mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Roughness'].default_value = 1.
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
for store in (bpy.data.meshes, bpy.data.armatures, bpy.data.actions, bpy.data.lights, bpy.data.cameras):
    for block in list(store):
        store.remove(block)

# ------------------------------------------------------------------ bones
armature = bpy.data.armatures.new('Ember_Fireball')
rig = bpy.data.objects.new('Ember_Fireball', armature)
scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
NAMES = ['Ball', 'Flash', 'Glare', 'Blast', 'Blaze', 'Ring'] + ['Flame_%02d' % (i + 1) for i in range(FLAMES)] \
    + ['Ember_%02d' % (i + 1) for i in range(EMBERS)] + ['Spark_%02d' % (i + 1) for i in range(SPARKS)] \
    + ['Smoke_%02d' % (i + 1) for i in range(SMOKES)] + ['Tuft_%02d' % (i + 1) for i in range(TUFTS)]
for name in NAMES:
    bone = armature.edit_bones.new(name)
    bone.head, bone.tail = (0, 0, 0), (0, 0, .1)
bpy.ops.object.mode_set(mode='OBJECT')
for bone in rig.pose.bones:
    bone.rotation_mode = 'QUATERNION'
REST = armature.bones['Ball'].matrix_local.to_3x3()            # every bone has the same rest frame: its Y is up
TO_BONE = REST.inverted()


def tube(path, radii, sides=3):
    points, faces = [], []
    path = [V(p) for p in path]
    hint = V((0, 0, 1))
    for i, p in enumerate(path):
        tangent = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        u = tangent.cross(hint if abs(tangent.dot(hint)) < .9 else V((1, 0, 0))).normalized()
        v = tangent.cross(u)
        for k in range(sides):
            a = tau * k / sides + .5 * i
            points.append(p + (u * cos(a) + v * sin(a)) * radii[i])
    for j in range(len(path) - 1):
        for k in range(sides):
            faces.append((j * sides + k, j * sides + (k + 1) % sides, (j + 1) * sides + (k + 1) % sides, (j + 1) * sides + k))
    faces += [tuple(reversed(range(sides))), tuple(range((len(path) - 1) * sides, len(path) * sides))]
    return points, faces


MESHES = {'Fireball | air': {'points': [], 'faces': [], 'cloth': [], 'bones': []},
          'Fireball | ground': {'points': [], 'faces': [], 'cloth': [], 'bones': []}}


def piece(bone, points, faces, materials, slots=None, ground=False):
    """Add a part skinned whole to one bone. Parts are gathered into two meshes: the burst is two renderers, not fifty."""
    store = MESHES['Fireball | ground' if ground else 'Fireball | air']
    offset = len(store['points'])
    store['points'] += [V(q) for q in points]
    store['faces'] += [tuple(offset + i for i in face) for face in faces]
    store['cloth'] += [materials[slots[k]] if slots else materials[0] for k in range(len(faces))]
    store['bones'] += [bone] * len(points)


def finish():
    built = []
    for name, store in MESHES.items():
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(store['points'], [], store['faces'])
        mesh.update()
        used = []
        for material in store['cloth']:
            if material not in used:
                used.append(material)
                mesh.materials.append(material)
        for polygon, material in zip(mesh.polygons, store['cloth']):
            polygon.material_index = used.index(material)
        layer = mesh.uv_layers.new(name='Surface')
        for loop in mesh.loops:
            co = mesh.vertices[loop.vertex_index].co
            layer.uv[loop.index].vector = (co.x * 3.4, co.z * 3.4)
        obj = bpy.data.objects.new(name, mesh)
        scene.collection.objects.link(obj)
        obj.parent = rig
        groups = {}
        for index, bone in enumerate(store['bones']):
            groups.setdefault(bone, []).append(index)
        for bone, indices in groups.items():
            obj.vertex_groups.new(name=bone).add(indices, 1., 'REPLACE')
        obj.modifiers.new('Skin', 'ARMATURE').object = rig
        built.append(obj)
    return built


def round_shell(radius, levels=1):
    golden = (1 + sqrt(5)) / 2
    points = [V(c).normalized() for c in ((-1, golden, 0), (1, golden, 0), (-1, -golden, 0), (1, -golden, 0),
                                          (0, -1, golden), (0, 1, golden), (0, -1, -golden), (0, 1, -golden),
                                          (golden, 0, -1), (golden, 0, 1), (-golden, 0, -1), (-golden, 0, 1))]
    faces = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6),
             (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7),
             (9, 8, 1)]
    middle = {}

    def between(i, j):
        key = (min(i, j), max(i, j))
        if key not in middle:
            middle[key] = len(points)
            points.append((points[i] + points[j]).normalized())
        return middle[key]

    for _ in range(levels):
        finer = []
        for i, j, k in faces:
            ij, jk, ki = between(i, j), between(j, k), between(k, i)
            finer += [(i, ij, ki), (ij, j, jk), (ki, jk, k), (ij, jk, ki)]
        faces = finer
    return [p * radius for p in points], faces


piece('Ball', ball_points, [f for f, _ in ball_faces], [core_mat, arc_mat, ember_mat], [slot for _, slot in ball_faces])
piece('Flash', *round_shell(.12), [flash_mat])


def lumpy(radius, rough, squash=1., levels=1):
    """A faceted ball: an icosphere with its corners pushed in and out."""
    points, faces = round_shell(radius, levels)
    return [V((q.x, q.y, q.z * squash)) * (1 + rng.uniform(-rough, rough)) for q in points], faces


def tongue(length, width, sides=7, profile=((0., .50), (.12, .92), (.30, 1.), (.50, .90), (.68, .70), (.82, .48), (.92, .28)),
           branch=True):
    """A flame tongue standing on the origin: a broad body that narrows in a wavering S to a soft curled point,
    with a smaller lick breaking off one flank. Also returns each face's height, 0..1."""
    side = V((rng.uniform(-1, 1), rng.uniform(-1, 1), 0)).normalized()
    across = side.cross(UP)
    wave, phase = rng.uniform(.35, .55), rng.uniform(0, tau)

    def spine(h):
        # the body sways one way low down and back the other way near the tip, and the tip curls
        return UP * h * length + side * width * (wave * sin(phase + 2.4 * h) - wave * sin(phase) + 1.1 * h**3) \
            + across * width * .35 * sin(3.1 * h + phase)

    def body(length_, width_, base, lean, offset=0):
        points_, faces_ = [], []
        for j, (height, girth) in enumerate(profile):
            centre_ = base + lean @ (spine(height) * (length_ / length))
            for k in range(sides):
                a = tau * k / sides + .35 * j
                flat = 1 + .18 * cos(2 * a)                      # flames are a little flatter than round
                points_.append(centre_ + lean @ V((cos(a) * flat, sin(a) / flat, 0)) * width_ * girth * (1 + rng.uniform(-.10, .10)))
        tip_ = len(points_)
        points_.append(base + lean @ (spine(1.) * (length_ / length)))
        for j in range(len(profile) - 1):
            for k in range(sides):
                faces_.append((j * sides + k, j * sides + (k + 1) % sides, (j + 1) * sides + (k + 1) % sides, (j + 1) * sides + k))
        top_ = (len(profile) - 1) * sides
        faces_ += [(top_ + k, top_ + (k + 1) % sides, tip_) for k in range(sides)] + [tuple(reversed(range(sides)))]
        return points_, [tuple(offset + i for i in f) for f in faces_]

    points, faces = body(length, width, V(), Matrix.Identity(3))
    if branch:
        # the smaller lick leaves the flank opposite the curl, a third of the way up, and leans out 30 degrees
        at = spine(.32) - side * width * .55
        lean = Matrix.Rotation(radians(-30), 3, across)
        more, more_faces = body(length * rng.uniform(.38, .52), width * .50, at, lean, len(points))
        points += more
        faces += more_faces
    heights = [max(0., min(1., sum(points[i].z for i in face) / len(face) / length)) for face in faces]
    return points, faces, heights


def banded(heights, low, high):
    """Material slot of every face by its height: 0 at the root, 1 in the middle, 2 at the tip, with a ragged border."""
    return [0 if h + rng.uniform(-.05, .05) < low else 1 if h + rng.uniform(-.05, .05) < high else 2 for h in heights]


def spike(aim_, length, width, sides=3):
    """A thin needle from the origin along a direction."""
    aim_ = V(aim_).normalized()
    u = aim_.cross(UP if abs(aim_.z) < .9 else V((1, 0, 0))).normalized()
    v = aim_.cross(u)
    points = [aim_ * length * .12 + (u * cos(tau * k / sides) + v * sin(tau * k / sides)) * width for k in range(sides)]
    points += [V(), aim_ * length]
    faces = [(k, (k + 1) % sides, sides + 1) for k in range(sides)] + [((k + 1) % sides, k, sides) for k in range(sides)]
    return points, faces


# The first instant: a pale halo round the white flash.
piece('Glare', *round_shell(.30), [halo_mat])
# The fire itself: a round ball centred on the contact, a hot core inside a darker, thinner shell.
ball_fire_points, ball_fire_faces = lumpy(.30, .10, levels=2)
piece('Blast', ball_fire_points, ball_fire_faces, [hot_mat, fire_mat], [0 if rng.uniform() < .62 else 1 for _ in ball_fire_faces])
blaze_points, blaze_faces = lumpy(.34, .12, levels=2)
piece('Blaze', blaze_points, blaze_faces, [fire_mat, deep_mat], [0 if rng.uniform() < .55 else 1 for _ in blaze_faces])
# A wave of fire one metre in radius, a jagged crest; the clip drives it out along the floor.
ring_path = []
for k in range(25):
    a = tau * k / 24
    ring_path.append(V((cos(a), sin(a), 0)) * (1 + (.05 if k % 2 else -.05)) + UP * (.10 if k % 2 else .02))
ring_path[-1] = ring_path[0].copy()
wave_points, wave_faces = tube(ring_path, [.075 if k % 2 else .050 for k in range(25)])
piece('Ring', wave_points, wave_faces, [hot_mat, fire_mat], [k % 2 for k in range(len(wave_faces))], ground=True)
# Flame tongues leave the ball evenly in every direction (a Fibonacci sphere) and curl upward as they burn;
# on a floor the ones aimed down stay under it with the lower half of the ball.
flame_plan = []
GOLDEN_TURN = pi * (3 - sqrt(5))
for i in range(FLAMES):
    z = 1 - 2 * (i + .5) / FLAMES
    ring_r = sqrt(1 - z * z)
    out = V((cos(GOLDEN_TURN * i) * ring_r, sin(GOLDEN_TURN * i) * ring_r, z))
    out = (out + V(rng.normal(size=3)) * .10).normalized()
    length = rng.uniform(.95, 1.35)
    flame_plan.append({'out': out, 'length': length, 'start': rng.uniform(.03, .12), 'life': rng.uniform(.80, 1.05),
                       'rise': rng.uniform(.45, .70), 'phase': rng.uniform(0, tau), 'spin': rng.uniform(0, tau)})
    points, faces, heights = tongue(length, rng.uniform(.30, .38))
    piece('Flame_%02d' % (i + 1), points, faces, [hot_mat, fire_mat, deep_mat], banded(heights, .30, .70))
ember_aims = []
for i in range(EMBERS):
    a = tau * i / EMBERS + rng.uniform(-.2, .2)
    aim_ = V((cos(a), sin(a), rng.uniform(.30, 1.5))).normalized()
    ember_aims.append((aim_, rng.uniform(2.6, 4.8), rng.uniform(.60, 1.10), V(rng.normal(size=3)).normalized()))
    shard = [V(c) * .045 * rng.uniform(.7, 1.3) for c in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]
    faces = [(0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4), (2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5)]
    piece('Ember_%02d' % (i + 1), shard, faces, [ember_mat if i % 2 else hot_mat])
# Sparks: thin streaks that fly fast and far and point the way they travel.
spark_aims = []
for i in range(SPARKS):
    a = tau * i / SPARKS + rng.uniform(-.25, .25)
    aim_ = V((cos(a), sin(a), rng.uniform(.25, 1.6))).normalized()
    spark_aims.append((aim_, rng.uniform(5.5, 8.5), rng.uniform(.34, .62), rng.uniform(0, .07)))
    points, faces = spike((0, 0, 1), rng.uniform(.26, .40), .013)
    piece('Spark_%02d' % (i + 1), [q - UP * .15 for q in points], faces, [hot_mat if i % 3 else core_mat])
# Soot that rolls up after the fire.
smoke_plan = []
for i in range(SMOKES):
    a = tau * i / SMOKES + rng.uniform(-.4, .4)
    smoke_plan.append({'out': V((cos(a), sin(a), 0)) * rng.uniform(.10, .45), 'start': .30 + .07 * i + rng.uniform(0, .05),
                       'rise': rng.uniform(.85, 1.25), 'size': rng.uniform(1.25, 1.85), 'spin': rng.uniform(-1.5, 1.5)})
    piece('Smoke_%02d' % (i + 1), *lumpy(.24, .22), [smoke_mat])
# Small fires the wave leaves on the floor: three little tongues each.
tuft_plan = []
for i in range(TUFTS):
    a = tau * i / TUFTS + rng.uniform(-.35, .35)
    radius = rng.uniform(.95, 2.30)
    tuft_plan.append({'at': V((cos(a), sin(a), 0)) * radius, 'radius': radius, 'out_by': rng.uniform(1.45, 1.72), 'phase': rng.uniform(0, tau)})
    tuft_points, tuft_faces, tuft_slots = [], [], []
    for _ in range(3):
        points, faces, heights = tongue(rng.uniform(.30, .52), rng.uniform(.075, .10), sides=5,
                                        profile=((0., .6), (.20, 1.), (.50, .75), (.78, .36)), branch=False)
        shift = V((rng.uniform(-.13, .13), rng.uniform(-.13, .13), 0))
        offset = len(tuft_points)
        tuft_points += [q + shift for q in points]
        tuft_faces += [tuple(offset + j for j in face) for face in faces]
        tuft_slots += banded(heights, .30, .70)
    piece('Tuft_%02d' % (i + 1), tuft_points, tuft_faces, [hot_mat, fire_mat, deep_mat], tuft_slots, ground=True)
parts = finish()
triangles = 0
for obj in parts:
    obj.data.calc_loop_triangles()
    triangles += len(obj.data.loop_triangles)


# ------------------------------------------------------------------ clips
def smooth(x):
    x = max(0., min(1., x))
    return x * x * (3 - 2 * x)


def track(keys, t):
    if t <= keys[0][0]:
        return keys[0][1]
    for (t0, a), (t1, b) in zip(keys, keys[1:]):
        if t <= t1:
            return a + (b - a) * smooth((t - t0) / (t1 - t0))
    return keys[-1][1]


def put(name, location=V(), rotation=None, scale=1.):
    """Place a bone: location and rotation given in the asset's own space."""
    bone = rig.pose.bones[name]
    bone.location = TO_BONE @ V(location)
    world = rotation if rotation is not None else Quaternion()
    bone.rotation_quaternion = (TO_BONE @ world.to_matrix() @ REST).to_quaternion()
    size = scale if isinstance(scale, (tuple, list)) else (scale, scale, scale)
    # scale is given as (across, across, up) in the asset's space; the bone's own Y is up
    bone.scale = (max(.001, size[0]), max(.001, size[2]), max(.001, size[1]))


def flight(t):
    put('Ball', rotation=Quaternion(UP, tau * t) @ Quaternion(V((1, 0, 0)), tau * t), scale=1 + .05 * sin(2 * tau * t))
    for name in NAMES[1:]:
        put(name, scale=0)


EXPLODE_SECONDS = 1.8
RING_REACH = 2.6                                # metres the wave of fire runs out to
measure = {'height': 0., 'width': 0.}


def wave_reach(s):
    return track([(0, .15), (.12, 1.20), (.52, RING_REACH)], s)


def explode(t):
    s = t * EXPLODE_SECONDS
    put('Ball', rotation=Quaternion(UP, 9 * s), scale=track([(0, 1.), (.04, 1.6), (.085, 0.)], s))
    put('Flash', scale=track([(0, 0.), (.02, 1.5), (.07, 4.2), (.14, 3.0), (.26, 0.)], s))
    put('Glare', scale=track([(0, 0.), (.02, 1.4), (.07, 2.9), (.16, 2.4), (.24, 0.)], s))
    # The ball of fire swells round the contact point; only late in its life does the heat lift it a little.
    ball = track([(0, 0.), (.05, 1.0), (.16, 2.1), (.38, 2.3), (.62, 1.7), (.90, 0.)], s) * (1 + .04 * sin(38 * s))
    put('Blast', location=UP * track([(0, 0.), (.40, .04), (.90, .26)], s),
        rotation=Quaternion(UP, 2.6 * s) @ Quaternion(V((1, 0, 0)), 1.4 * s), scale=ball)
    low = track([(0, 0.), (.06, 1.1), (.20, 2.5), (.42, 2.9), (.80, 2.4), (1.18, 0.)], s) * (1 + .05 * sin(29 * s + 1))
    lifted = track([(0, 0.), (.50, .08), (1.10, .36)], s)
    put('Blaze', location=UP * lifted, rotation=Quaternion(UP, -1.7 * s) @ Quaternion(V((0, 1, 0)), .9 * s), scale=low)
    spread = wave_reach(s)
    crest = track([(0, 1.), (.28, 1.), (.50, .30), (.58, 0.)], s)
    put('Ring', rotation=Quaternion(UP, 1.4 * s), scale=(spread, spread, crest * 1.6) if crest > .002 else 0)
    shell = .34 * max(low, .5)                         # the tongues root inside the outer shell
    for i, flame in enumerate(flame_plan):
        u = s - flame['start']
        life = flame['life']
        if u <= 0 or u >= life:
            put('Flame_%02d' % (i + 1), scale=0)
            continue
        flicker = 1 + .12 * sin(31 * u + flame['phase']) + .06 * sin(53 * u + 2 * flame['phase'])
        tall = track([(0, 0.), (.08, 1.15), (.24, 1.0), (life * .65, .85), (life, 0.)], u) * flicker
        wide = track([(0, .5), (.10, 1.10), (life * .6, .90), (life, .25)], u) * (1 + .07 * sin(23 * u + flame['phase']))
        # buoyancy: each tongue turns from where it left the ball toward straight up as it burns
        aim = flame['out'].slerp(UP, min(.92, flame['rise'] * smooth(u / (.7 * life)))) if flame['out'].dot(UP) > -.98 \
            else (flame['out'] + V((.2, 0, 0))).normalized().slerp(UP, min(.92, flame['rise'] * smooth(u / (.7 * life))))
        bend_axis = aim.cross(UP).normalized() if abs(aim.z) < .999 else V((1, 0, 0))
        sway = Quaternion(bend_axis, radians(8) * sin(17 * u + flame['phase']))
        turn = sway @ UP.rotation_difference(aim) @ Quaternion(UP, flame['spin'] + .9 * u)
        foot = flame['out'] * shell * .55 + UP * lifted
        put('Flame_%02d' % (i + 1), location=foot, rotation=turn, scale=(wide, wide, tall))
        tip = foot + aim * flame['length'] * 1.1 * tall
        measure['height'] = max(measure['height'], tip.z)
        measure['width'] = max(measure['width'], 2 * tip.to_2d().length)
    for i, (aim_, speed, life, axis) in enumerate(ember_aims):
        # An ember is spent by the time it is back down at the height it was thrown from: none sinks into a floor.
        life = min(life, .92 * aim_.z * speed * .80 / 2.4)
        if s <= .01 or s >= life:
            put('Ember_%02d' % (i + 1), scale=0)
            continue
        travelled = aim_ * speed * s * (1 - .22 * min(1., s / 1.25)) + UP * (-2.4 * s * s)
        put('Ember_%02d' % (i + 1), location=travelled, rotation=Quaternion(axis, 14 * s), scale=1.6 * (1 - s / life)**.6)
    for i, (aim_, speed, life, wait) in enumerate(spark_aims):
        u = s - wait
        if u <= 0 or u >= life:
            put('Spark_%02d' % (i + 1), scale=0)
            continue
        velocity = aim_ * speed * (1 - .8 * u / life) + UP * (-9.8 * u * .5)
        travelled = aim_ * speed * u * (1 - .4 * u / life) + UP * (-2.45 * u * u)
        travelled.z = max(travelled.z, .02)
        put('Spark_%02d' % (i + 1), location=travelled, rotation=UP.rotation_difference(velocity.normalized()),
            scale=(1, 1, track([(0, .4), (.06, 1.6), (life, .3)], u)))
    for i, smoke in enumerate(smoke_plan):
        u = s - smoke['start']
        gone = EXPLODE_SECONDS - .04 - smoke['start']
        if u <= 0 or u >= gone:
            put('Smoke_%02d' % (i + 1), scale=0)
            continue
        size = smoke['size'] * track([(0, 0.), (.25, .75), (gone * .6, 1.), (gone, 0.)], u)
        place = smoke['out'] * (1 + 1.3 * u) + UP * (.80 + smoke['rise'] * u)
        put('Smoke_%02d' % (i + 1), location=place, rotation=Quaternion(UP, smoke['spin'] * u) @ Quaternion(V((1, 0, 0)), .7 * u),
            scale=size)
    for i, tuft in enumerate(tuft_plan):
        lit = next((k / 120 for k in range(120) if wave_reach(k / 120) >= tuft['radius']), .5)
        u = s - lit
        if u <= 0 or s >= tuft['out_by']:
            put('Tuft_%02d' % (i + 1), scale=0)
            continue
        burn = track([(0, 0.), (.08, 1.25), (.25, 1.), (tuft['out_by'] - lit - .3, .85), (tuft['out_by'] - lit, 0.)], u)
        flicker = 1 + .18 * sin(27 * u + tuft['phase']) + .08 * sin(47 * u)
        put('Tuft_%02d' % (i + 1), location=tuft['at'], rotation=Quaternion(UP, .5 * sin(9 * u + tuft['phase'])),
            scale=(burn, burn, burn * flicker))
    measure['ball_diameter'] = max(measure.get('ball_diameter', 0.), 2 * .34 * 1.12 * low)


report = {}
state = rig.animation_data_create()
for name, shape, seconds, loop in (('Fireball_Flight', flight, .5, True), ('Fireball_Explode', explode, EXPLODE_SECONDS, False)):
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    state.action = action
    steps = int(round(seconds * FPS))
    previous = {}
    for i in range(steps + 1):
        shape(i / steps)
        for bone in rig.pose.bones:
            q = bone.rotation_quaternion
            if bone.name in previous and q.dot(previous[bone.name]) < 0:
                q.negate()
            previous[bone.name] = q.copy()
            for channel in ('location', 'rotation_quaternion', 'scale'):
                bone.keyframe_insert(channel, frame=1 + i, group=bone.name)
    report[name] = {'frames': steps + 1, 'seconds': seconds, 'fps': FPS, 'loop': loop}
report['Fireball_Explode'].update({'flash_peak_s': .07, 'ring_radius_m': RING_REACH, 'fire_top_m': round(measure['height'], 2),
                                   'fire_width_m': round(measure['width'], 2), 'fire_ball_diameter_m': round(measure['ball_diameter'], 2),
                                   'shape': 'sphere centred on the contact', 'alpha': ALPHA, 'flames': FLAMES, 'embers': EMBERS, 'sparks': SPARKS,
                                   'soot_puffs': SMOKES, 'floor_fires': TUFTS, 'fire_out_by_s': 1.2, 'over_by_s': 1.76,
                                   'floor_only_mesh': 'Fireball | ground'})
flight_action = bpy.data.actions['Fireball_Flight']
state.action = flight_action
state.action_slot = flight_action.slots[0]
scene.frame_start, scene.frame_end = 1, 31
scene.frame_set(1)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'EmberKeeper-Fireball.blend'))

# ------------------------------------------------------- a sheet of the burst
def burst_sheet():
    """Eight moments of the burst, from the side and a little above, for review."""
    explode_action = bpy.data.actions['Fireball_Explode']
    state.action = explode_action
    state.action_slot = explode_action.slots[0]
    lens = bpy.data.cameras.new('Sheet camera')
    lens.type = 'ORTHO'
    lens.ortho_scale = 6.6
    lens.clip_end = 100
    eye = bpy.data.objects.new('Sheet camera', lens)
    scene.collection.objects.link(eye)
    target = V((0, 0, 1.0))
    eye.location = target + V((1, -.25, .22)).normalized() * 20
    eye.rotation_euler = (target - eye.location).to_track_quat('-Z', 'Y').to_euler()
    ground = bpy.data.meshes.new('Sheet floor')
    ground.from_pydata([(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [], [(0, 1, 2, 3)])
    floor = bpy.data.objects.new('Sheet floor', ground)
    scene.collection.objects.link(floor)
    lamp = bpy.data.objects.new('Sheet light', bpy.data.lights.new('Sheet light', 'POINT'))
    lamp.data.color = (1, .55, .22)
    lamp.location = (0, 0, .6)
    scene.collection.objects.link(lamp)
    # a man-high post beside the burst, for scale
    post = bpy.data.meshes.new('Sheet post')
    post.from_pydata([(-.12, 1.7, 0), (.12, 1.7, 0), (.12, 1.7, 1.8), (-.12, 1.7, 1.8)], [], [(0, 1, 2, 3)])
    marker = bpy.data.objects.new('Sheet post', post)
    scene.collection.objects.link(marker)
    scene.camera = eye
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage = 330, 330, 100
    scene.render.film_transparent = False
    look_before = scene.view_settings.view_transform
    scene.view_settings.view_transform = 'Standard'      # as plain as an engine without tone mapping shows it
    floor_mesh = next(o for o in parts if o.name == 'Fireball | ground')
    rows = []
    # top row: a hit on the floor, the burst centred on the floor; bottom row: a hit on a body 1.2 m up, no floor fire
    for height in (1.2, 0.):
        rig.location = (0, 0, height)
        floor_mesh.hide_render = height > 0
        lamp.location = (0, 0, height + .6)
        tiles = []
        for seconds in (.03, .08, .16, .30, .46, .70, 1.00, 1.40):
            scene.frame_set(1 + int(round(seconds * FPS)))
            fire = max(rig.pose.bones['Flash'].scale) / 4.2 + max(rig.pose.bones['Blaze'].scale) / 3.0
            lamp.data.energy = 160 * fire + 25
            scene.render.filepath = str(PROOF / 'burst-tile.png')
            bpy.ops.render.render(write_still=True)
            picture = bpy.data.images.load(str(PROOF / 'burst-tile.png'))
            data = np.empty(picture.size[0] * picture.size[1] * 4, dtype=np.float32)
            picture.pixels.foreach_get(data)
            tiles.append(data.reshape(picture.size[1], picture.size[0], 4).copy())
            bpy.data.images.remove(picture)
        rows.append(np.hstack(tiles))
    rig.location = (0, 0, 0)
    floor_mesh.hide_render = False
    sheet = np.vstack(rows)                              # pixel rows run bottom-up: the floor hit ends on top
    picture = bpy.data.images.new('sheet', width=sheet.shape[1], height=sheet.shape[0])
    picture.pixels.foreach_set(sheet.ravel())
    picture.save_render(str(PROOF / 'Fireball_Explode-Sheet.png'), scene=scene)
    scene.view_settings.view_transform = look_before
    bpy.data.images.remove(picture)
    (PROOF / 'burst-tile.png').unlink(missing_ok=True)
    for obj in (eye, floor, lamp, marker):
        bpy.data.objects.remove(obj, do_unlink=True)
    state.action = flight_action
    state.action_slot = flight_action.slots[0]
    scene.frame_set(1)


burst_sheet()


# ------------------------------------------------------- export and check
def probes(armature):
    result = {}
    for name in report:
        action = next(a for a in bpy.data.actions if a.name.split('|')[-1] == name)
        link = armature.animation_data_create()
        link.action = action
        link.action_slot = action.slots[0]
        first, last = action.frame_range
        moments = []
        for k in range(8):
            scene.frame_set(int(round(first + (last - first) * k / 7)))
            posed = armature.evaluated_get(bpy.context.evaluated_depsgraph_get())
            moments.append([(posed.matrix_world @ posed.pose.bones[b].head, max(posed.pose.bones[b].matrix.to_scale())) for b in NAMES])
        result[name] = (last - first + 1, moments)
    return result


before = probes(rig)
bpy.ops.object.select_all(action='DESELECT')
for obj in (*parts, rig):
    obj.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.gltf(filepath=str(OUT / 'EmberKeeper-Fireball.glb'), export_format='GLB', use_selection=True,
                          export_animations=True, export_animation_mode='ACTIONS', export_force_sampling=True,
                          export_frame_range=False, export_optimize_animation_size=True)
bpy.ops.export_scene.fbx(filepath=str(OUT / 'EmberKeeper-Fireball.fbx'), use_selection=True,
                         object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False, axis_forward='-Z', axis_up='Y',
                         apply_scale_options='FBX_SCALE_ALL', bake_anim=True, bake_anim_use_nla_strips=False,
                         bake_anim_use_all_actions=True, bake_anim_simplify_factor=0, use_triangles=True,
                         path_mode='COPY', embed_textures=True)
checked = {}
for ext in ('glb', 'fbx'):
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for store in (bpy.data.meshes, bpy.data.armatures, bpy.data.actions):
        for block in list(store):
            store.remove(block)
    if ext == 'glb':
        bpy.ops.import_scene.gltf(filepath=str(OUT / 'EmberKeeper-Fireball.glb'))
    else:
        bpy.ops.import_scene.fbx(filepath=str(OUT / 'EmberKeeper-Fireball.fbx'), use_image_search=False)
    loaded = next(o for o in scene.objects if o.type == 'ARMATURE')
    assert set(NAMES) <= set(loaded.data.bones.keys()), ext
    after = probes(loaded)
    drift = max((a[0] - b[0]).length for name in report for m0, m1 in zip(before[name][1], after[name][1]) for a, b in zip(m0, m1))
    scale_drift = max(abs(a[1] - b[1]) for name in report for m0, m1 in zip(before[name][1], after[name][1]) for a, b in zip(m0, m1))
    lengths = {name: round(after[name][0]) for name in report}
    assert all(abs(after[name][0] - before[name][0]) <= 1.01 for name in report), (ext, lengths)
    assert drift < .006 and scale_drift < .08, (ext, drift, scale_drift)
    meshes = [o for o in scene.objects if o.type == 'MESH' and o.find_armature() is loaded]
    count = 0
    for obj in meshes:
        obj.data.calc_loop_triangles()
        count += len(obj.data.loop_triangles)
    checked[ext] = {'bones': len(loaded.data.bones), 'meshes': len(meshes), 'triangles': count, 'clip_frames': lengths,
                    'joint_drift_m': round(drift, 5), 'scale_drift': round(scale_drift, 4)}
    print('ROUNDTRIP', ext, checked[ext], flush=True)
(PROOF / 'fireball.json').write_text(json.dumps({'clips': report, 'triangles': triangles, 'bones': NAMES,
                                                  'ball_core_radius_m': BALL_RADIUS, 'exports': checked}, indent=2) + '\n',
                                     encoding='utf-8')
print('FIREBALL', triangles, 'triangles', report, flush=True)
