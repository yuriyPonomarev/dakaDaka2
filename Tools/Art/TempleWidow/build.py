"""Build the Temple Widow study on the existing v4 skeleton in Blender 5.2."""

from math import cos, pi, radians, sin, tau
from pathlib import Path
import json
import sys
import time

import bpy
from mathutils import Matrix, Quaternion, Vector

ROOT = Path(__file__).resolve().parents[3]
sys.path[:0] = [str(ROOT / "Tools/Art/SkeletonMotion"), str(ROOT / "Tools/Art/BellKeeper")]
import motionkit
from motion import Pose

PROOF = ROOT / "Logs/acceptance/temple-widow"
SOURCE = ROOT / "SourceArt/Original/TempleWidow"
V = Vector
X, Y, Z = (V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1)))
SIDES = (("L", 1), ("R", -1))
FINGERS = ("Index", "Middle", "Ring", "Little")


def ease(t):
    return motionkit.smooth(t)


def track(t, *keys):
    for (a, v), (b, w) in zip(keys, keys[1:]):
        if t <= b:
            return v + (w - v) * ease((t - a) / (b - a))
    return keys[-1][1]


def material(name, color, roughness, metallic=0.0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = mat.diffuse_color
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = metallic
    return mat


def cloth_graph(mat, base, wear):
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    uv = nodes.new("ShaderNodeTexCoord")
    noise = nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 8.0
    ramp = nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = .30
    ramp.color_ramp.elements[0].color = (*base, 1)
    ramp.color_ramp.elements[1].position = .78
    ramp.color_ramp.elements[1].color = (*wear, 1)
    surface = nodes.get("Principled BSDF")
    bump = nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = .18
    bump.inputs["Distance"].default_value = .014
    links.new(uv.outputs["UV"], noise.inputs["Vector"])
    links.new(noise.outputs["Fac"], ramp.inputs[0])
    links.new(noise.outputs["Fac"], bump.inputs["Height"])
    links.new(ramp.outputs[0], surface.inputs["Base Color"])
    links.new(bump.outputs[0], surface.inputs["Normal"])


def mesh(name, verts, faces, materials, bone, slots=None, uv=None, thickness=0):
    data = bpy.data.meshes.new(name)
    data.from_pydata(verts, [], faces)
    data.update()
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    for mat in materials:
        data.materials.append(mat)
    if slots:
        for poly, index in zip(data.polygons, slots):
            poly.material_index = index
    if uv:
        layer = data.uv_layers.new(name="ClothUV")
        for loop in data.loops:
            layer.data[loop.index].uv = uv[loop.vertex_index]
    obj.parent = rig
    if thickness:
        solid = obj.modifiers.new("Fabric thickness", "SOLIDIFY")
        solid.thickness = thickness
        solid.offset = 0
    obj.vertex_groups.new(name=bone).add(range(len(verts)), 1.0, "REPLACE")
    obj.modifiers.new("v4 skin", "ARMATURE").object = rig
    return obj


def grid(rows, cols):
    faces = []
    for row in range(rows - 1):
        for col in range(cols - 1):
            a = row * cols + col
            b = a + cols
            if (row + col) % 2:
                faces.extend(((a, a + 1, b), (a + 1, b + 1, b)))
            else:
                faces.extend(((a, a + 1, b + 1), (a, b + 1, b)))
    uv = [(i / (cols - 1), j / (rows - 1)) for j in range(rows) for i in range(cols)]
    return faces, uv


def hood():
    # The opening is cut around the skull and drawn forward at the brow.
    rows = [(1.57, .105, .135, .023, 44), (1.66, .136, .164, .008, 64),
            (1.75, .151, .174, -.002, 58), (1.826, .147, .186, -.016, 38),
            (1.875, .118, .163, -.013, 22), (1.915, .073, .122, .007, 10),
            (1.950, .024, .053, .008, 0)]
    count = 15
    verts = []
    for idx, (z, rx, ry, ymid, gap) in enumerate(rows):
        for i in range(count):
            angle = radians(gap + (360 - 2 * gap) * i / (count - 1))
            ripple = sin(i * 2.2 + idx * .8) * (.004 if idx < 6 else .001)
            verts.append((sin(angle) * (rx + ripple),
                          ymid - cos(angle) * (ry + ripple),
                          z + .009 * sin(angle * 2 + idx) + (.006 if i in (0, count - 1) else 0)))
    # Close the small crown and its seam.
    faces, uvs = grid(len(rows), count)
    faces = [tuple(reversed(face)) for face in faces]
    last = (len(rows) - 1) * count
    ring = list(range(last, last + count - 1))
    faces.append(tuple(ring[::-1]))
    slots = [1 if all(i % count < 2 for i in f) or all(i % count > count - 3 for i in f)
             else 0 for f in faces]
    return mesh("Burgundy linen hood", verts, faces, (linen, seam), "Head", slots, uvs, .007)


def mantle():
    rows = [(1.594, .085, .267), (1.54, .086, .291), (1.414, .099, .241),
            (1.24, .099, .214), (1.10, .088, .212), (.933, .106, .219)]
    cols = 8
    verts = []
    for row, (z, left, right) in enumerate(rows):
        for i in range(cols):
            u = i / (cols - 1)
            tip = [0, -.07, .018, -.11, -.025, -.075, .021, -.048][i] if row == 5 else 0
            x = left * (1 - u) + right * u
            y = -.133 - .043 * sin(pi * u) - .009 * cos(u * 15 + row * .54)
            if row == 0:
                y += .138 * sin(pi * u * .85)
            verts.append((x, y, z + tip))
    faces, uv = grid(len(rows), cols)
    slots = [int(all(i % cols <= 1 for i in f) or all(i % cols >= cols - 2 for i in f))
             for f in faces]
    return mesh("Embroidered relic stole", verts, faces, (stole, seam), "Chest", slots, uv, .006)


def waist():
    for label, angle, lowest, width in (
        ("Front split", -.20, .87, .60), ("Left hip", 1.22, .90, .77),
        ("Back panel", pi, .82, 1.00), ("Right hip", -1.65, .94, .72),
    ):
        verts = []
        cols = 9
        for row, (z, rx, ry) in enumerate(((1.16, .168, .122), (1.091, .193, .134),
                                            (1.008, .228, .153), (lowest, .24, .163))):
            for i in range(cols):
                u = i / (cols - 1)
                a = angle + (2 * u - 1) * width
                fold = 1 + .11 * sin(i * 1.82 + row * .27)
                tear = [0, -.038, .034, -.067, .015, -.087, -.023, .048, -.02][i] if row == 3 else 0
                verts.append((rx * sin(a) * fold, -ry * cos(a) * fold, z + tear))
        faces, uv = grid(4, cols)
        mesh(label, verts, faces, (linen,), "Hips", uv=uv, thickness=.006)
    verts = [(r * .183 * sin(i * tau / 18), -r * .136 * cos(i * tau / 18), z)
             for r, z in ((1.00, 1.128), (1.00, 1.175)) for i in range(18)]
    faces = [(i, (i + 1) % 18, (i + 1) % 18 + 18, i + 18) for i in range(18)]
    mesh("Leather belt", verts, faces, (leather,), "Hips", thickness=.012)
    x, y, z = -.033, -.148, 1.149
    buckle = [(x + rx * cos(i * tau / 12), y, z + rz * sin(i * tau / 12))
              for rx, rz in ((.035, .022), (.026, .014)) for i in range(12)]
    mesh("Bronze buckle", buckle, [(i, (i + 1) % 12, (i + 1) % 12 + 12, i + 12)
                                   for i in range(12)], (bronze,), "Hips", thickness=.008)


def hand_axes(side):
    bones = rig.data.bones
    points = [bones[f"{digit}1_{side}"].head_local for digit in FINGERS]
    wrist = bones[f"Hand_{side}"].head_local
    along = (bones[f"Middle1_{side}"].head_local - wrist).normalized()
    span = points[0] - points[-1]
    across = (span - along * span.dot(along)).normalized()
    inward = across.cross(along).normalized()
    if inward.dot(-Y) < 0:
        inward.negate()
    center = sum(points, V()) / len(points)
    return across, along, inward, center + .030 * along + .019 * inward


def dagger(side, hooked):
    across, along, inward, center = hand_axes(side)
    verts, faces, slots = [], [], []

    def add_ring(u, rv, rw):
        start = len(verts)
        for k in range(10):
            a = k * tau / 10
            verts.append(center + across * u + along * (rv * cos(a)) + inward * (rw * sin(a)))
        return start

    rings = [(-.081, .012, .012, 2), (-.069, .017, .014, 2), (-.052, .012, .011, 1),
             (-.008, .013, .011, 1), (.040, .013, .011, 1), (.056, .031, .015, 2),
             (.067, .027, .014, 2)]
    for i, (u, a, b, slot) in enumerate(rings):
        start = add_ring(u, a, b)
        if i:
            for j in range(10):
                k = (j + 1) % 10
                faces.append((start - 10 + j, start - 10 + k, start + k, start + j))
                slots.append(slot)
    faces.extend((tuple(range(9, -1, -1)), tuple(range(60, 70))))
    slots.extend((2, 2))
    stations = ([(.063, 0, .027), (.135, .006, .030), (.213, .042, .027),
                 (.250, .094, .023), (.231, .149, .017), (.177, .177, .001)]
                if hooked else
                [(.063, 0, .028), (.151, .001, .037), (.228, .002, .025), (.336, .012, .001)])
    start = len(verts)
    for u, c, w in stations:
        for v, d in ((-w, 0), (0, .006), (w, 0), (0, -.006)):
            verts.append(center + across * u + along * (c + v) + inward * d)
    for i in range(len(stations) - 1):
        a = start + 4 * i
        for j in range(4):
            k = (j + 1) % 4
            faces.append((a + j, a + k, a + k + 4, a + j + 4))
            slots.append(0 if j in (0, 2) else 3)
    faces.extend((tuple(start + i for i in (3, 2, 1, 0)),
                  tuple(len(verts) - 4 + i for i in range(4))))
    slots.extend((0, 0))
    name = "Hook dagger" if hooked else "Straight dagger"
    obj = mesh(name, verts, faces, (steel, leather, bronze, edge), f"Hand_{side}", slots)
    for key, pt in (("handle_center", center), ("handle_axis", across),
                    ("blade_start", center + across * stations[0][0]),
                    ("blade_tip", center + across * stations[-1][0] + along * stations[-1][1])):
        obj[key] = list(pt)
    return obj


def rotation(axis, angle):
    return Quaternion(axis, radians(angle))


def set_world_rotation(pose, name, orientation):
    pose.bones[name].rotation_quaternion = pose.base(name).to_quaternion().inverted() @ orientation
    pose.cached.clear()


def relative_aim(pose, name, target):
    base = pose.base(name)
    direction = target - base.translation
    if direction.length > 1e-6:
        orient = base.to_quaternion()
        set_world_rotation(pose, name, (orient @ Y).rotation_difference(direction.normalized()) @ orient)


def limb(pose, upper, lower, end, target, pole):
    start = pose.base(upper).translation
    offset = target - start
    direction = offset.normalized()
    # Joint centers follow child heads, which differ slightly from the lower bone's tail on v4.
    b = rig.data.bones
    l1 = (b[lower].head_local - b[upper].head_local).length
    l2 = (b[end].head_local - b[lower].head_local).length
    reach = min(l1 + l2 - .0003, max(abs(l1 - l2) + .0003, offset.length))
    along = (l1 * l1 - l2 * l2 + reach * reach) / (2 * reach)
    bend = pole - start
    bend = (bend - direction * direction.dot(bend)).normalized()
    middle = start + direction * along + bend * max(0, l1 * l1 - along * along) ** .5
    relative_aim(pose, upper, middle)
    relative_aim(pose, lower, start + direction * reach)


def orient_wrist(pose, side, desired_blade):
    name = f"Hand_{side}"
    across, along, _, _ = hand_axes(side)
    base = pose.base(name)
    fore = (base.translation - pose.world(f"LowerArm_{side}").translation).normalized()
    axis = desired_blade - fore * fore.dot(desired_blade)
    if axis.length < .02:
        axis = Z.cross(fore)
    axis.normalize()
    old = Matrix((across, along, across.cross(along))).transposed().to_quaternion()
    new = Matrix((axis, fore, axis.cross(fore))).transposed().to_quaternion()
    set_world_rotation(pose, name, new @ old.inverted() @ rig.data.bones[name].matrix_local.to_quaternion())


def curl_fingers(pose, side):
    across, along, inward, _ = hand_axes(side)
    deform = (pose.world(f"Hand_{side}") @ rig.data.bones[f"Hand_{side}"].matrix_local.inverted()).to_3x3()
    bend_axis = deform @ along.cross(inward)
    for digit in FINGERS:
        for joint, degrees in enumerate((31, 56, 49), 1):
            name = f"{digit}{joint}_{side}"
            base = pose.base(name).to_quaternion()
            set_world_rotation(pose, name, rotation(bend_axis, degrees) @ base)
    for joint, degrees in ((1, 17), (2, 22)):
        name = f"Thumb{joint}_{side}"
        bend = deform @ across.cross(inward)
        set_world_rotation(pose, name, rotation(bend, degrees) @ pose.base(name).to_quaternion())


def foot_path(t):
    p = t % 1.0
    support = .40
    if p <= support:
        return -.27 + .48 * p / support, 0.0
    s = (p - support) / (1 - support)
    return .21 - .48 * ease(s), .26 * sin(pi * s) ** 1.25


def body_pose(clip, t):
    turn, forward, dz, lean, twist = 0., 0., 0., 8., 0.
    foot = {"L": V((.156, -.17, .086)), "R": V((-.162, .115, .086))}
    hands = {"L": V((.36, -.23, 1.19)), "R": V((-.36, -.29, 1.25))}
    blades = {"L": V((.32, -.48, .82)), "R": V((-.28, -.44, .85))}
    if clip == "Guard":
        dz = .008 * (cos(t * tau) - 1)
    elif clip == "Run":
        p = t * tau
        dz = .018 + .027 * (1 - cos(2 * p))
        lean = 18.
        twist = 11 * sin(p)
        for side, sign in SIDES:
            y, lift = foot_path(t + (.5 if side == "R" else 0.))
            foot[side] = V((sign * .12, y, .087 + lift))
            hands[side] = V((sign * .32, -.19 + sign * .15 * sin(p), 1.19 - sign * .09 * cos(p)))
            blades[side] = V((sign * .38, -.67, .46))
    elif clip == "LeapTwinDaggers":
        a, b = .28, .70
        airtime = min(1., max(0., (t-a)/(b-a)))
        arc = 4 * .54 * airtime * (1 - airtime)
        forward = 1.38 * airtime
        land = track(t, (0, 0.), (.70, 0.), (.78, 1.), (1, 0.))
        load = track(t, (0, 0.), (.19, 1.), (.28, 0.), (1, 0.))
        dz = arc - .165 * load - .16 * land
        lean = 8 + 14 * load + 15 * land
        tuck = sin(pi * airtime)
        foot["L"] += V((.045 * tuck, .31 * tuck, arc + .18 * tuck))
        foot["R"] += V((-.022 * tuck, .19 * tuck, arc + .10 * tuck))
        for side, sign in SIDES:
            phase = t - (.025 if side == "L" else 0.)
            raise_arm = track(phase, (0, 0.), (.19, -.19), (.50, .42), (.63, .05), (1, 0.))
            thrust = track(phase, (0, 0.), (.28, -.07), (.50, -.04), (.63, .27), (.79, .05), (1, 0.))
            hands[side] += V((sign * .09 * tuck, -thrust, dz + raise_arm))
            down = track(phase, (0, .82), (.48, .94), (.64, -.71), (1, .82))
            blades[side] = V((sign * .38, -.60, down))
    elif clip == "CircleSlash":
        turn = track(t, (0, 0.), (.22, -42.), (.32, 0.), (.48, 127.),
                     (.66, 308.), (.81, 360.), (1, 360.))
        spread = track(t, (0, 0.), (.23, -.05), (.41, 1.), (.65, .95), (1, 0.))
        step = track(t, (0, 0.), (.30, 0.), (.50, 1.), (.74, 0.), (1, 0.))
        twist = -19 * track(t, (0, 0.), (.24, 1.), (.44, -.65), (.79, .25), (1, 0.))
        dz = -.09 * max(0., spread)
        foot["L"].z += .105 * step
        for side, sign in SIDES:
            hands[side] += V((sign * .235 * spread, .06 * sign * spread, dz + .10 * spread))
            blades[side] = V((sign * (.32 + .65 * spread), -.48, .79 - .96 * spread))

    pose = Pose(rig)
    yaw = rotation(Z, turn)
    offset = V((0, -forward, 0))
    if clip == "CircleSlash":
        planted = foot["R"].copy()
        planted.z = 0
        offset += planted - yaw @ planted

    hip = rig.data.bones["Hips"]
    home = V((0, 0, 1.035 + dz))
    pose.bones["Hips"].location = hip.matrix_local.to_3x3().inverted() @ (yaw @ home + offset - hip.head_local)
    pose.turn("Hips", yaw)
    pose.turn("Chest", yaw @ rotation(Z, twist) @ rotation(X, lean))
    pose.turn("Head", yaw @ rotation(Z, twist * .38) @ rotation(X, lean * .35))
    for side, sign in SIDES:
        su = "_" + side
        limb(pose, "UpperLeg" + su, "LowerLeg" + su, "Foot" + su, yaw @ foot[side] + offset,
             yaw @ V((sign * .18, -.56, .54 + dz)) + offset)
        foot_pitch = -17 * (foot[side].z - .086 - max(0, dz)) if clip == "Run" else 0
        pose.turn("Foot" + su, yaw @ rotation(Z, -sign * 6) @ rotation(X, foot_pitch))
        limb(pose, "UpperArm" + su, "LowerArm" + su, "Hand" + su, yaw @ hands[side] + offset,
             yaw @ V((sign * .54, .04, 1.06 + dz)) + offset)
        orient_wrist(pose, side, yaw @ blades[side])
        curl_fingers(pose, side)
    return {bone.name: (bone.location.copy(), bone.rotation_quaternion.copy(), bone.scale.copy())
            for bone in pose.bones}


scene = bpy.context.scene
bpy.ops.wm.open_mainfile(filepath=str(motionkit.ARCHIVE), use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects["Skeleton_v4"]
body = bpy.data.objects["AnatomicalSkeleton"]
rig.name = "TempleWidow"
rig.animation_data_clear()
for action in list(bpy.data.actions):
    bpy.data.actions.remove(action)
rig.location = (0, 0, 0)
for bone in rig.pose.bones:
    bone.matrix_basis = Matrix.Identity(4)
scene.render.fps = motionkit.FPS
scene.view_settings.view_transform = "AgX"
bpy.context.view_layer.material_override = None
bpy.context.view_layer.update()
for obj in list(scene.objects):
    if obj not in (rig, body):
        bpy.data.objects.remove(obj, do_unlink=True)

with bpy.context.temp_override(object=body, active_object=body):
    reduction = body.modifiers.new("Fit the roster budget", "DECIMATE")
    reduction.ratio = .94
    reduction.use_collapse_triangulate = True
    bpy.ops.object.modifier_move_to_index(modifier=reduction.name, index=0)
    bpy.ops.object.modifier_apply(modifier=reduction.name)

base = (.072, .029, .038)
wear = (.20, .095, .102)
linen = material("Faded wine linen", base, .90)
cloth_graph(linen, base, wear)
stole = material("Ash grey altar linen", (.22, .187, .154), .90)
cloth_graph(stole, (.100, .079, .062), (.29, .241, .191))
seam = material("Threadbare ochre embroidery", (.31, .178, .080), .82)
leather = material("Dark leather wrapping", (.072, .037, .021), .92)
bronze = material("Dull bronze", (.23, .125, .045), .47, .77)
steel = material("Forged grey steel", (.21, .22, .233), .42, .78)
edge = material("Honed silver edge", (.45, .47, .50), .32, .86)
hood()
mantle()
waist()
dagger("L", False)
dagger("R", True)
bpy.context.view_layer.update()
mesh_counts = {}
for obj in scene.objects:
    if obj.type == "MESH":
        evaluated = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
        evaluated.data.calc_loop_triangles()
        mesh_counts[obj.name] = len(evaluated.data.loop_triangles)
print("TRIANGLES", sum(mesh_counts.values()), mesh_counts, flush=True)

actions = {}
native_timings = {}
for clip, frames in (("Guard", 61), ("Run", 43), ("LeapTwinDaggers", 62), ("CircleSlash", 68)):
    started = time.perf_counter()
    poses = [body_pose(clip, i / (frames - 1)) for i in range(frames)]
    actions[clip] = motionkit.write_action(rig, clip, poses)
    native_timings[clip] = round(time.perf_counter() - started, 3)
animation = rig.animation_data_create()
motionkit.set_action(rig, actions["Guard"])
scene.frame_start, scene.frame_end = 1, 61
bpy.context.view_layer.objects.active = rig
for obj in bpy.context.selected_objects:
    obj.select_set(False)
rig.select_set(True)
bpy.ops.file.pack_all()
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / "TempleWidow.blend"))
(PROOF / "native.json").write_text(json.dumps({
    "blender": bpy.app.version_string, "bones": len(rig.data.bones), "mesh_triangles": mesh_counts,
    "frames": {name: list(action.frame_range) for name, action in actions.items()},
    "runtime_seconds_excludes_script_authoring": native_timings,
}, indent=2) + "\n", encoding="utf-8")