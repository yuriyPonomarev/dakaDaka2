"""Oathbroken Knight, faceted version: a new skeleton knight built from the
owner's four-view concept (Docs/Art/References/OathbrokenKnight/turnaround-guide.png).

Every mesh here is new faceted low-poly geometry. Only the 50-bone armature
(joint positions and names) is taken from the owner-supplied SkeletonWarrior
benchmark, so proportions follow the approved anatomy and the rig can share
its clips. No BodyParts3D geometry is used.

Run: powershell -File Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/OathbrokenKnightFaceted/build.py
Writes SourceArt/Original/OathbrokenKnightFaceted/OathbrokenKnightFaceted.blend (+ .glb)
"""
import json
import math
import random
import sys
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile

import bpy
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import geo  # noqa: E402
from geo import Vector as V  # noqa: E402,F401

ROOT = HERE.parents[2]
ARCHIVE = ROOT / "SourceArt/References/SkeletonWarrior/SkeletonWarrior_Unity.zip"
OUT = ROOT / "SourceArt/Original/OathbrokenKnightFaceted"
OUT.mkdir(parents=True, exist_ok=True)
rng = random.Random(1303)

# ---------------------------------------------------------------- rig ----
with ZipFile(ARCHIVE) as archive, TemporaryDirectory() as tmp:
    archive.extract("SkeletonWarrior.blend", tmp)
    bpy.ops.wm.open_mainfile(filepath=str(Path(tmp) / "SkeletonWarrior.blend"), load_ui=False, use_scripts=False)
for ob in list(bpy.data.objects):
    if ob.type != "ARMATURE":
        bpy.data.objects.remove(ob, do_unlink=True)
for block in (bpy.data.meshes, bpy.data.materials, bpy.data.images, bpy.data.actions):
    for item in list(block):
        block.remove(item)
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
arm.name = "OathbrokenKnightFaceted_Rig"
arm.data.name = arm.name
for c in list(arm.users_collection):
    c.objects.unlink(arm)
scene = bpy.context.scene
scene.collection.objects.link(arm)
with bpy.context.temp_override(object=arm, active_object=arm, selected_editable_objects=[arm]):
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for coll in list(bpy.data.collections):
    if not coll.objects:
        bpy.data.collections.remove(coll)
arm.data.pose_position = "REST"


def collection(name):
    c = bpy.data.collections.new(name)
    scene.collection.children.link(c)
    return c


C_BODY, C_ARMOR, C_CLOTH, C_SWORD = (collection(n) for n in ("Body", "Armor", "Cloth", "Sword"))
B = arm.data.bones


def H(name):
    return B[name].head_local.copy()


def T(name):
    return B[name].tail_local.copy()


def rigid(ob, bone):
    """Parent ob rigidly to a bone without moving it (rest pose)."""
    b = B[bone]
    ob.parent = arm
    ob.parent_type = "BONE"
    ob.parent_bone = bone
    ob.matrix_parent_inverse = (b.matrix_local @ Matrix.Translation((0, b.length, 0))).inverted()
    return ob


# ----------------------------------------------------------- materials ----
def srgb(h):
    return tuple(((c / 255) / 12.92 if c / 255 <= 0.04045 else (((c / 255) + 0.055) / 1.055) ** 2.4) for c in h) + (1.0,)


def material(name, rgb, metal=0.0, rough=0.8, grit=0.18):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = rough
    col = nt.nodes.new("ShaderNodeVertexColor")
    col.layer_name = "Grit"
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs[0].default_value = 1.0
    mix.inputs[6].default_value = srgb(rgb)
    nt.links.new(col.outputs["Color"], mix.inputs[7])
    nt.links.new(mix.outputs[2], bsdf.inputs["Base Color"])
    m["grit"] = grit
    m["base_srgb"] = list(rgb)
    return m


M_BONE = material("KF_Bone", (196, 170, 132), rough=0.85, grit=0.07)
M_IRON = material("KF_RustIron", (80, 61, 48), metal=0.5, rough=0.7, grit=0.13)
M_BRASS = material("KF_Brass", (168, 126, 56), metal=0.9, rough=0.45, grit=0.08)
M_LEATHER = material("KF_Leather", (94, 60, 37), rough=0.82, grit=0.1)
M_CLOTH = material("KF_Tabard", (108, 38, 31), rough=0.95, grit=0.09)
M_GOLD = material("KF_Emblem", (176, 134, 62), metal=0.6, rough=0.55, grit=0.06)
M_BLADE = material("KF_Blade", (140, 128, 112), metal=0.7, rough=0.52, grit=0.1)
M_DARK = material("KF_Void", (18, 14, 12), rough=1.0, grit=0.0)

# --------------------------------------------------------------- body ----
FRONT = Vector((0, -1, 0))
body_parts = []


def body(ob, bone):
    body_parts.append(ob)
    return rigid(ob, bone)


BONE_K = 1.45


def long_bone(name, a, b, r0, r1, rmid, sides=6, bone_name=None, up=FRONT, flat=1.0):
    r0, r1, rmid = r0 * BONE_K, r1 * BONE_K, rmid * BONE_K
    prof = [(0.0, r0 * 0.6, r0 * 0.6 * flat), (0.04, r0, r0 * flat), (0.16, rmid * 1.25, rmid * 1.25 * flat),
            (0.5, rmid, rmid * flat), (0.84, rmid * 1.2, rmid * 1.2 * flat), (0.96, r1, r1 * flat), (1.0, r1 * 0.6, r1 * 0.6 * flat)]
    return body(geo.bone(name, a, b, prof, sides, up, M_BONE, jitter=0.06, coll=C_BODY), bone_name)


# skull (mostly inside the helmet, glimpsed through the visor)
head = H("Head")
body(geo.ico("Skull_Cranium", head + Vector((0, 0.012, 0.085)), 0.078, M_BONE, (0.92, 1.12, 1.0), 1, C_BODY), "Head")
body(geo.tapered_box("Skull_Face", head + Vector((0, -0.055, 0.045)), (0.10, 0.06, 0.07), M_BONE, (1.1, 1.0), C_BODY), "Head")
for s in (-1, 1):
    body(geo.ico(f"Skull_Orbit_{s}", head + Vector((0.025 * s, -0.088, 0.065)), 0.017, M_DARK, (1, 0.5, 0.8), 0, C_BODY), "Head")
jaw = H("Jaw")
body(geo.tapered_box("Skull_Jaw", jaw + Vector((0, -0.04, -0.012)), (0.075, 0.06, 0.026), M_BONE, (1.15, 1.2), C_BODY), "Jaw")

# spine
for i, (bn, n, r) in enumerate((("Neck", 4, 0.019), ("Chest", 7, 0.021), ("Spine", 4, 0.024))):
    a, b = H(bn), T(bn)
    for k in range(n):
        c = a.lerp(b, (k + 0.5) / n) + Vector((0, 0.03 if bn != "Neck" else 0.0, 0))
        body(geo.tapered_box(f"Vert_{bn}_{k}", c, (r * 2.0, r * 1.8, (b - a).length / n * 0.62), M_BONE, (0.9, 0.9), C_BODY), bn)
        body(geo.tapered_box(f"VertSpine_{bn}_{k}", c + Vector((0, r * 1.5, -0.004)), (0.012, r * 1.6, 0.012), M_BONE, (0.6, 0.6), C_BODY), bn)

# rib cage: six pairs, compact, gaps between rows
chest = H("Chest")
for i in range(6):
    z = 1.47 - i * 0.034
    w = (0.078, 0.095, 0.106, 0.11, 0.107, 0.098)[i]
    d = (0.062, 0.075, 0.083, 0.086, 0.084, 0.079)[i]
    for s in (-1, 1):
        pts = []
        for k in range(9):
            t = 0.08 + 0.8 * k / 8
            pts.append(Vector((s * w * math.sin(t * math.pi), -0.02 + d * math.cos(t * math.pi) * -1 * -1, z - 0.045 * t)))
        # cos runs back (+Y) -> front (-Y)
        pts = [Vector((p.x, -0.02 + d * math.cos((0.08 + 0.8 * k / 8) * math.pi), p.z)) for k, p in enumerate(pts)]
        body(geo.sweep(f"Rib_{i}_{s}", pts, 0.0065, 4, M_BONE, C_BODY), "Chest")
body(geo.tapered_box("Sternum", Vector((0, -0.096, 1.38)), (0.035, 0.016, 0.14), M_BONE, (0.7, 1.0), C_BODY), "Chest")

# pelvis
hips = H("Hips")
for s in (-1, 1):
    body(geo.tapered_box(f"Ilium_{s}", Vector((0.075 * s, 0.01, 1.035)), (0.075, 0.025, 0.09), M_BONE, (1.3, 1.0), C_BODY,
                         Matrix.Rotation(0.35 * s, 3, "Y") @ Matrix.Rotation(-0.25 * s, 3, "Z")), "Hips")
    body(geo.tapered_box(f"Pubis_{s}", Vector((0.05 * s, -0.05, 0.94)), (0.06, 0.03, 0.045), M_BONE, (0.8, 1.0), C_BODY), "Hips")
body(geo.tapered_box("Sacrum", Vector((0, 0.045, 1.0)), (0.07, 0.03, 0.10), M_BONE, (1.3, 1.0), C_BODY), "Hips")

for side, s in (("L", 1), ("R", -1)):
    # shoulder girdle
    sh0, sh1 = H(f"Shoulder_{side}"), T(f"Shoulder_{side}")
    long_bone(f"Clavicle_{side}", sh0 + Vector((0, -0.02, 0.0)), sh1 + Vector((0, -0.01, 0.01)), 0.011, 0.012, 0.009, 5, f"Shoulder_{side}")
    body(geo.tapered_box(f"Scapula_{side}", Vector((0.1 * s, 0.075, 1.40)), (0.085, 0.012, 0.13), M_BONE, (1.3, 1.0), C_BODY,
                         Matrix.Rotation(-0.3 * s, 3, "Z")), f"Shoulder_{side}")
    # arm
    shoulder, elbow, wrist = H(f"UpperArm_{side}"), H(f"LowerArm_{side}"), H(f"Hand_{side}")
    body(geo.ico(f"HumerusHead_{side}", shoulder + Vector((-0.008 * s, 0, -0.012)), 0.03, M_BONE, (1, 1, 1), 1, C_BODY), f"UpperArm_{side}")
    long_bone(f"Humerus_{side}", shoulder + Vector((0, 0, -0.02)), elbow, 0.026, 0.034, 0.016, 6, f"UpperArm_{side}", flat=0.8)
    u, v, w = geo.frame(wrist - elbow, FRONT)
    long_bone(f"Ulna_{side}", elbow + v * 0.011 * s + u * 0.012, wrist + v * 0.012 * s + u * 0.006, 0.02, 0.012, 0.009, 5, f"LowerArm_{side}")
    long_bone(f"Radius_{side}", elbow - v * 0.006 * s, wrist - v * 0.012 * s - u * 0.006, 0.013, 0.02, 0.010, 5, f"LowerArm_{side}")
    # hand
    hand_tail = T(f"Hand_{side}")
    body(geo.tapered_box(f"Carpals_{side}", wrist.lerp(hand_tail, 0.22), (0.05, 0.03, 0.03), M_BONE, (1.0, 1.0), C_BODY,
                         (hand_tail - wrist).to_track_quat("Y", "Z").to_matrix()), f"Hand_{side}")
    for f, n, rr in (("Thumb", 2, 0.0115), ("Index", 3, 0.0102), ("Middle", 3, 0.0108), ("Ring", 3, 0.0098), ("Little", 3, 0.0086)):
        base = H(f"{f}1_{side}")
        start = wrist.lerp(hand_tail, 0.3) + (base - hand_tail) * 0.35
        long_bone(f"Metacarpal_{f}_{side}", start, base, rr * 1.15, rr * 1.25, rr * 0.75, 5, f"Hand_{side}")
        for k in range(1, n + 1):
            bn = f"{f}{k}_{side}"
            a, b = H(bn), T(bn)
            if k == n:
                b = a + (b - a) * 1.25
            long_bone(f"Phalanx_{bn}", a, b, rr * (1.05 - 0.12 * k), rr * (1.0 - 0.15 * k), rr * (0.75 - 0.08 * k), 5, bn)
    # leg
    hip, knee, ankle = H(f"UpperLeg_{side}"), H(f"LowerLeg_{side}"), H(f"Foot_{side}")
    troch = hip + Vector((0.045 * s, 0.0, -0.03))
    body(geo.ico(f"FemurHead_{side}", hip, 0.03, M_BONE, (1, 1, 1), 1, C_BODY), f"UpperLeg_{side}")
    long_bone(f"FemurNeck_{side}", hip, troch, 0.018, 0.026, 0.016, 5, f"UpperLeg_{side}")
    long_bone(f"Femur_{side}", troch + Vector((-0.008 * s, 0, 0.012)), knee + Vector((0, 0, 0.005)), 0.03, 0.046, 0.021, 6, f"UpperLeg_{side}", flat=0.85)
    body(geo.ico(f"Patella_{side}", knee + Vector((0, -0.045, 0.01)), 0.022, M_BONE, (1.0, 0.55, 1.25), 1, C_BODY), f"LowerLeg_{side}")
    long_bone(f"Tibia_{side}", knee + Vector((-0.006 * s, -0.004, -0.01)), ankle + Vector((-0.012 * s, 0, 0.01)), 0.042, 0.026, 0.018, 6, f"LowerLeg_{side}", flat=0.9)
    long_bone(f"Fibula_{side}", knee + Vector((0.03 * s, 0.012, -0.03)), ankle + Vector((0.03 * s, 0.01, 0.0)), 0.014, 0.016, 0.0075, 5, f"LowerLeg_{side}")
    # foot: heel, talus, tarsals, five metatarsals and toes in one connected arch
    foot_tail, toes_tail = T(f"Foot_{side}"), T(f"Toes_{side}")
    fdir = foot_tail - ankle
    fdir.z = 0
    fdir.normalize()
    lat = Vector((-fdir.y, fdir.x, 0))
    if lat.x * s < 0:
        lat = -lat  # lat points to the outside of this foot
    frot = fdir.to_track_quat("Y", "Z").to_matrix()

    def at(dist, z, side_off=0.0):
        p = ankle + fdir * dist + lat * side_off
        p.z = z
        return p

    body(geo.ico(f"Talus_{side}", ankle + Vector((0, 0, -0.012)), 0.028, M_BONE, (1.0, 1.25, 0.8), 1, C_BODY), f"Foot_{side}")
    body(geo.tapered_box(f"Calcaneus_{side}", at(-0.035, 0.034, 0.004), (0.05, 0.085, 0.058), M_BONE, (0.85, 0.75), C_BODY, frot), f"Foot_{side}")
    body(geo.tapered_box(f"Tarsals_{side}", at(0.045, 0.04, 0.004), (0.072, 0.062, 0.042), M_BONE, (0.85, 0.85), C_BODY, frot), f"Foot_{side}")
    tdir = toes_tail - foot_tail
    tdir.z = min(tdir.z, 0.0) * 0.3
    tdir.normalize()
    ball = foot_tail.dot(fdir) - ankle.dot(fdir) + 0.012
    for k, off in enumerate((-0.03, -0.014, 0.0, 0.014, 0.027)):
        r = (0.0125, 0.0095, 0.009, 0.0085, 0.008)[k]
        mt0 = at(0.07, 0.04, off * 0.55)
        mt1 = at(ball - abs(off) * 0.25, 0.019, off)
        long_bone(f"Metatarsal_{k}_{side}", mt0, mt1, r * 1.05, r * 1.2, r * 0.75, 5, f"Foot_{side}")
        length = (0.055, 0.046, 0.041, 0.036, 0.03)[k]
        p = mt1.copy()
        segs = 2 if k == 0 else 3
        for j in range(segs):
            q = p + tdir * (length / segs)
            q.z = max(p.z - 0.004, 0.011)
            long_bone(f"Toe_{k}_{j}_{side}", p, q, r * (0.95 - 0.15 * j), r * (0.85 - 0.15 * j), r * (0.7 - 0.12 * j), 5, f"Toes_{side}")
            p = q

# ---------------------------------------------------------------- armor ----
armor_parts = []


def armor(ob, bone, mat=None):
    armor_parts.append(ob)
    return rigid(ob, bone)


def torso_ring(z, w, f, b, ridge, sides=16, flare=1.0):
    """Cuirass cross-section: x half-width w, front depth f with a keel ridge, back depth b."""
    pts = []
    for i in range(sides):
        t = 2 * math.pi * i / sides  # 0 = +X side, pi/2 = back, 3pi/2 = front
        x = math.cos(t) * w * flare
        sn = math.sin(t)
        if sn >= 0:
            y = sn * b * flare
        else:
            k = -sn
            y = -(k * f + ridge * k ** 6) * flare
        pts.append(Vector((x, 0.012 + y, z)))
    return pts


#  z,    w,     f,     b,    ridge   -- barrel chest, narrow waist
CUIRASS = [(1.190, 0.138, 0.118, 0.095, 0.010), (1.250, 0.152, 0.136, 0.100, 0.016), (1.310, 0.162, 0.148, 0.104, 0.020),
           (1.370, 0.166, 0.150, 0.106, 0.022), (1.430, 0.163, 0.138, 0.104, 0.018), (1.475, 0.148, 0.115, 0.098, 0.010),
           (1.505, 0.118, 0.086, 0.086, 0.0)]
cuirass = geo.loft("Cuirass", [torso_ring(*r, sides=18) for r in CUIRASS], M_IRON, cap_start=False, cap_end=False, coll=C_ARMOR)
geo.solidify_apply(cuirass, 0.006)
armor(cuirass, "Chest")


def front_arc(z, w, f, ridge, span=1.25, n=13, lift=0.0, scale=1.0):
    """Front part of a cuirass ring; lift raises the centre (chevron top edge)."""
    pts = []
    for i in range(n):
        t = 1.5 * math.pi - span + 2 * span * i / (n - 1)
        k = -math.sin(t)
        x = math.cos(t) * w * scale
        y = 0.012 - (k * f + ridge * k ** 6) * scale
        pts.append(Vector((x, y, z + lift * k ** 3)))
    return pts


# plackart: lower front plate with a chevron top edge over the breastplate
plackart = geo.loft("Plackart", [front_arc(1.19, 0.138, 0.118, 0.010, scale=1.045), front_arc(1.255, 0.152, 0.136, 0.016, scale=1.04, lift=0.05)],
                    M_IRON, closed=False, coll=C_ARMOR)
geo.solidify_apply(plackart, 0.005, 0.0)
armor(plackart, "Chest")
# three faulds from the belt up under the breastplate
for i, z0 in enumerate((1.0, 1.065, 1.13)):
    z1 = z0 + 0.078
    a = (0.13 + 0.004 * i, 0.108 + 0.006 * i, 0.09 + 0.002 * i, 0.006)
    lame = geo.loft(f"Lame_{i}", [torso_ring(z0, *a, flare=1.06), torso_ring(z1, a[0] + 0.004, a[1] + 0.006, a[2], a[3] + 0.002)],
                    M_IRON, cap_start=False, cap_end=False, coll=C_ARMOR)
    geo.solidify_apply(lame, 0.005)
    armor(lame, "Spine" if i < 2 else "Chest")
# gorget collar
gor = [geo.ring(Vector((0, 0.01, z)), Vector((1, 0, 0)), Vector((0, 1, 0)), rx, ry, 10, math.pi / 10)
       for z, rx, ry in ((1.48, 0.1, 0.092), (1.515, 0.088, 0.082), (1.56, 0.072, 0.07))]
gorget = geo.loft("Gorget", gor, M_IRON, cap_start=False, cap_end=False, coll=C_ARMOR)
geo.solidify_apply(gorget, 0.006)
armor(gorget, "Chest")

# armet: round skull with a low medial ridge, eye slit, projecting visor below it
hc = H("Head") + Vector((0, 0.008, 0))
HELM = [(-0.07, 0.104, 0.118), (-0.045, 0.1, 0.112), (-0.015, 0.108, 0.122), (0.015, 0.112, 0.128), (0.045, 0.113, 0.13),
        (0.075, 0.112, 0.128), (0.105, 0.106, 0.121), (0.135, 0.094, 0.107), (0.162, 0.074, 0.084), (0.183, 0.046, 0.052),
        (0.196, 0.018, 0.02), (0.2, 0.004, 0.004)]
SIDES = 16


def helm_shape(t):
    return 1.0 + 0.035 * abs(math.sin(t)) ** 12


rings = [geo.ring(hc + Vector((0, 0, dz)), Vector((1, 0, 0)), Vector((0, 1, 0)), rx, ry, SIDES, -math.pi / 2, helm_shape) for dz, rx, ry in HELM]
helm = geo.loft("Helmet", rings, M_IRON, cap_start=False, cap_end=True, coll=C_ARMOR)
import bmesh  # noqa: E402
bm = bmesh.new()
bm.from_mesh(helm.data)
kill = []
for f in bm.faces:
    rel = f.calc_center_median() - hc
    if 0.02 < rel.z < 0.04 and rel.y < -0.06 and abs(rel.x) < 0.08:
        kill.append(f)
bmesh.ops.delete(bm, geom=kill, context="FACES")
bm.to_mesh(helm.data)
bm.free()
geo.solidify_apply(helm, 0.005)
armor(helm, "Head")


def visor_arc(dz, grow, prow, span=1.35, n=13):
    pts = []
    for i in range(n):
        off = -span + 2 * span * i / (n - 1)
        t = -math.pi / 2 + off
        k = max(0.0, math.cos(off)) ** 4
        pts.append(hc + Vector((math.cos(t) * (0.112 + grow), math.sin(t) * (0.128 + grow) - prow * k, dz)))
    return pts


visor = geo.loft("Visor", [visor_arc(-0.075, 0.004, 0.006), visor_arc(-0.05, 0.012, 0.03), visor_arc(-0.015, 0.014, 0.05),
                           visor_arc(0.012, 0.012, 0.022)], M_IRON, closed=False, coll=C_ARMOR)
geo.solidify_apply(visor, 0.005, 0.0)
armor(visor, "Head")
armor(geo.sweep("BrowBand", visor_arc(0.05, 0.012, 0.004, span=1.2, n=11), 0.006, 4, M_IRON, C_ARMOR, Vector((0, 0, 1))), "Head")
eye_z = hc.z + 0.03
for k in range(4):
    x = -0.045 + k * 0.03
    armor(geo.tapered_box(f"VisorBar_{k}", Vector((x, hc.y - 0.135, eye_z)), (0.007, 0.012, 0.026), M_IRON, coll=C_ARMOR), "Head")
armor(geo.tapered_box("VisorShade", Vector((0, hc.y - 0.108, eye_z)), (0.19, 0.012, 0.05), M_DARK, coll=C_ARMOR), "Head")
for s in (-1, 1):
    armor(geo.ico(f"VisorPivot_{s}", hc + Vector((0.124 * s, 0.0, -0.01)), 0.012, M_BRASS, (0.5, 1, 1), 0, C_ARMOR), "Head")
    for j, (dz, dy) in enumerate(((-0.055, -0.07), (-0.03, -0.095))):
        armor(geo.oct_stud(f"VisorRivet_{s}_{j}", hc + Vector((0.112 * s, dy, dz)), Vector((s, -0.6, 0)), 0.005, 0.004, M_BRASS, C_ARMOR), "Head")
armor(geo.sweep("HelmComb", [hc + Vector((0, -0.125, 0.09)), hc + Vector((0, -0.1, 0.15)), hc + Vector((0, -0.05, 0.19)), hc + Vector((0, 0.0, 0.203)),
                             hc + Vector((0, 0.06, 0.19)), hc + Vector((0, 0.11, 0.13))], 0.006, 4, M_IRON, C_ARMOR), "Head")

# right pauldron: rounded dome and three bell-flared lames wrapping the shoulder, gold cross
pc = H("UpperArm_R") + Vector((-0.005, 0.0, -0.03))


def arc(center, r, z, a0, a1, n=13, droop=0.0, ys=0.86):
    out = []
    for i in range(n):
        a = a0 + (a1 - a0) * i / (n - 1)
        out.append(Vector((center.x + math.cos(a) * r, center.y + math.sin(a) * r * ys, z - droop * (1 - abs(math.cos(a))) ** 1.5)))
    return out


A0, A1 = math.pi - 1.75, math.pi + 1.75
cap_rings = [arc(pc, r, pc.z + dz, A0, A1, droop=dr) for dz, r, dr in
             ((0.08, 0.01, 0.0), (0.074, 0.045, 0.0), (0.06, 0.078, 0.004), (0.04, 0.102, 0.01), (0.015, 0.117, 0.018), (-0.012, 0.124, 0.026))]
cap = geo.loft("Pauldron_Cap", cap_rings, M_IRON, closed=False, coll=C_ARMOR)
geo.solidify_apply(cap, 0.006, 1.0)
armor(cap, "Shoulder_R")
for i in range(3):
    z0 = pc.z - 0.03 - i * 0.05
    r0 = 0.12 + i * 0.008
    ctr = pc + Vector((-0.006 * i, 0, 0))
    lame = geo.loft(f"Pauldron_Lame_{i}", [arc(ctr, r0, z0 + 0.018, A0 + 0.08, A1 - 0.08, droop=0.024),
                                           arc(ctr + Vector((-0.004, 0, 0)), r0 + 0.03, z0 - 0.05, A0 + 0.08, A1 - 0.08, droop=0.03)],
                    M_IRON, closed=False, coll=C_ARMOR)
    geo.solidify_apply(lame, 0.005, 1.0)
    armor(lame, "Shoulder_R")
    for a in (A0 + 0.35, math.pi, A1 - 0.35):
        p = Vector((ctr.x + math.cos(a) * (r0 + 0.014), ctr.y + math.sin(a) * (r0 + 0.014) * 0.86, z0 - 0.018))
        armor(geo.oct_stud(f"PauldronRivet_{i}_{a:.2f}", p, Vector((math.cos(a), math.sin(a), 0.3)), 0.005, 0.004, M_BRASS, C_ARMOR), "Shoulder_R")
cap_tree = BVHTree.FromPolygons([v.co.copy() for v in cap.data.vertices], [list(p.vertices) for p in cap.data.polygons])
c_loc, c_nrm, _, _ = cap_tree.ray_cast(pc + Vector((-0.38, -0.3, 0.06)), (Vector((0.38, 0.3, -0.06))).normalized())
c_rot = c_nrm.to_track_quat("X", "Z").to_matrix()
for nm, size in (("V", (0.008, 0.016, 0.07)), ("H", (0.008, 0.052, 0.016))):
    armor(geo.tapered_box(f"Pauldron_Cross_{nm}", c_loc + c_nrm * 0.003, size, M_GOLD, coll=C_ARMOR, rot=c_rot), "Shoulder_R")

# vambraces on both forearms
for side, s in (("L", 1), ("R", -1)):
    e, wv = H(f"LowerArm_{side}"), H(f"Hand_{side}")
    prof = [(0.12, 0.05, 0.05), (0.2, 0.045, 0.043), (0.55, 0.042, 0.038), (0.86, 0.036, 0.033), (0.93, 0.039, 0.036)]
    vb = geo.bone(f"Vambrace_{side}", e, wv, prof, 8, FRONT, M_IRON, coll=C_ARMOR)
    armor(vb, f"LowerArm_{side}")
    u, v, w = geo.frame(wv - e, FRONT)
    for t in (0.22, 0.88):
        for a in range(0, 8, 2):
            ang = a * math.pi / 4 + math.pi / 8
            n = u * math.cos(ang) + v * math.sin(ang)
            r = 0.043 if t < 0.5 else 0.037
            armor(geo.oct_stud(f"VambraceRivet_{side}_{t}_{a}", e.lerp(wv, t) + n * r, n, 0.005, 0.004, M_BRASS, C_ARMOR), f"LowerArm_{side}")

# rivet rows on the cuirass and lames (on the shell surface via ray casts)
dg = bpy.context.evaluated_depsgraph_get()


def bvh_of(*obs):
    verts, polys = [], []
    for ob in obs:
        base = len(verts)
        verts += [ob.matrix_world @ v.co for v in ob.data.vertices]
        polys += [[base + i for i in p.vertices] for p in ob.data.polygons]
    return BVHTree.FromPolygons(verts, polys)


def surface_hit(tree, p, toward):
    hit = tree.ray_cast(p, (toward - p).normalized())
    return hit


cuirass_tree = bvh_of(cuirass)
for z in (1.27, 1.47):
    for i in range(14):
        a = 2 * math.pi * i / 14
        origin = Vector((math.cos(a) * 0.5, 0.012 + math.sin(a) * 0.5, z))
        loc, nrm, _, _ = surface_hit(cuirass_tree, origin, Vector((0, 0.012, z)))
        if loc:
            armor(geo.oct_stud(f"CuirassRivet_{z}_{i}", loc, nrm, 0.005, 0.004, M_BRASS, C_ARMOR), "Chest")

# --------------------------------------------------------- leather straps ----
leather = []


def strap_on(tree, path_pts, axis_pts, width, name, bone, thick=0.006, lift=0.005):
    """Flat strap: path points are pushed onto the surface hit from outside toward axis_pts."""
    left, right = [], []
    hits = []
    for p, a in zip(path_pts, axis_pts):
        loc, nrm, _, _ = tree.ray_cast(p, (a - p).normalized())
        if loc is None:
            continue
        hits.append((loc + nrm * lift, nrm))
    for i, (p, n) in enumerate(hits):
        q0 = hits[max(i - 1, 0)][0]
        q1 = hits[min(i + 1, len(hits) - 1)][0]
        side = n.cross(q1 - q0).normalized() * (width / 2)
        left.append(p + side)
        right.append(p - side)
    ob = geo.loft(name, [[l, r] for l, r in zip(left, right)], M_LEATHER, closed=False, coll=C_ARMOR)
    geo.solidify_apply(ob, thick, 0.0)
    leather.append(ob)
    armor(ob, bone)
    return hits


def line(a, b, n):
    return [a.lerp(b, i / (n - 1)) for i in range(n)]


# baldric over the left shoulder: across the chest and the back to the right hip
shoulder_top = Vector((0.11, 0.01, 1.62))
front_end = Vector((-0.17, -0.5, 1.09))
back_end = Vector((-0.2, 0.5, 1.09))
fp = line(Vector((0.11, -0.5, 1.50)), front_end, 12)
fa = [Vector((0, 0.012, p.z)) for p in fp]
shell_tree = bvh_of(cuirass, plackart, *[o for o in C_ARMOR.objects if o.name.startswith("Lame_")])
hits_f = strap_on(shell_tree, fp, fa, 0.045, "Baldric_Front", "Chest")
bp = line(Vector((0.13, 0.5, 1.50)), back_end, 12)
ba = [Vector((0, 0.012, p.z)) for p in bp]
hits_b = strap_on(shell_tree, bp, ba, 0.045, "Baldric_Back", "Chest")
# over the shoulder: short arc between the two strap tops
top = [hits_f[0][0], Vector((0.125, -0.07, 1.54)), Vector((0.13, 0.0, 1.555)), Vector((0.125, 0.07, 1.54)), hits_b[0][0]]
armor(geo.sweep("Baldric_Shoulder", top, 0.012, 4, M_LEATHER, C_ARMOR, Vector((1, 0, 0))), "Chest")
for nm, (p, n) in (("Front", hits_f[3]), ("Back", hits_b[5])):
    rot = n.to_track_quat("Z", "Y").to_matrix()
    armor(geo.tapered_box(f"BaldricBuckle_{nm}", p + n * 0.004, (0.05, 0.04, 0.008), M_BRASS, coll=C_ARMOR, rot=rot), "Chest")
    armor(geo.tapered_box(f"BaldricBuckleHole_{nm}", p + n * 0.0085, (0.03, 0.022, 0.002), M_LEATHER, coll=C_ARMOR, rot=rot), "Chest")


def hip_ring(z, w=0.176, f=0.142, b=0.136, sides=20, tilt=0.0):
    pts = []
    for i in range(sides):
        t = 2 * math.pi * i / sides
        x = math.cos(t) * w
        y = math.sin(t) * (b if math.sin(t) > 0 else f)
        pts.append(Vector((x, 0.0 + y, z + tilt * x)))
    return pts


# two belts: a level one and a canted sword belt
for name, z, tilt, wd in (("Belt_Upper", 1.005, 0.0, 0.048), ("Belt_Lower", 0.955, -0.25, 0.042)):
    bl = geo.loft(name, [hip_ring(z - wd / 2, tilt=tilt), hip_ring(z + wd / 2, tilt=tilt)], M_LEATHER, cap_start=False, cap_end=False, coll=C_ARMOR)
    geo.solidify_apply(bl, 0.009, 0.0)
    armor(bl, "Hips")
    for i in range(20):
        t = 2 * math.pi * (i + 0.5) / 20
        x = math.cos(t) * 0.1805
        y = math.sin(t) * (0.1405 if math.sin(t) > 0 else 0.1465)
        n = Vector((math.cos(t) / 0.176, math.sin(t) / 0.142, 0)).normalized()
        if i % 2 == 0:
            armor(geo.oct_stud(f"{name}_Rivet_{i}", Vector((x, y, z + tilt * x)), n, 0.0055, 0.004, M_BRASS, C_ARMOR), "Hips")
for name, x, z, size in (("Buckle_Upper", -0.045, 1.005, (0.075, 0.06)), ("Buckle_Lower", 0.07, 0.955 - 0.25 * 0.07, (0.06, 0.05))):
    y = -0.1515
    frame_parts = []
    sx, sz = size
    for nm, c, s3 in (("T", (x, y, z + sz / 2 - 0.006), (sx, 0.012, 0.012)), ("B", (x, y, z - sz / 2 + 0.006), (sx, 0.012, 0.012)),
                      ("L", (x - sx / 2 + 0.006, y, z), (0.012, 0.012, sz)), ("R", (x + sx / 2 - 0.006, y, z), (0.012, 0.012, sz)),
                      ("Pin", (x, y - 0.002, z), (0.006, 0.01, sz * 0.9))):
        frame_parts.append(geo.tapered_box(f"{name}_{nm}", c, s3, M_BRASS, coll=C_ARMOR))
    armor(geo.join(name, frame_parts), "Hips")
# frog: hanging strap at the left hip
frog = geo.tapered_box("SwordFrog", Vector((0.155, -0.075, 0.87)), (0.012, 0.05, 0.16), M_LEATHER, (1.0, 1.0), C_ARMOR,
                       Matrix.Rotation(0.5, 3, "Z"))
armor(frog, "Hips")
for k in range(3):
    armor(geo.oct_stud(f"FrogRivet_{k}", Vector((0.163, -0.082, 0.92 - k * 0.045)), Vector((0.9, -0.45, 0)), 0.005, 0.004, M_BRASS, C_ARMOR), "Hips")

# ---------------------------------------------------------------- tabard ----
cloth_parts = []


def skirt_panel(name, a0, a1, cols, rows, z_top, z_bot, emblem=False, holes=()):
    """Grid patch on the hip ellipse between angles a0..a1, flaring and jagged at the hem."""
    bm = bmesh.new()
    grid = []
    for r in range(rows + 1):
        row = []
        h = r / rows  # 0 top, 1 hem
        for c in range(cols + 1):
            a = a0 + (a1 - a0) * c / cols
            z = z_top - (z_top - z_bot) * h
            flare = 1.0 + 0.32 * h ** 1.3
            fold = 0.012 * math.sin(c * 1.7 + r * 0.4) * h
            w, f, b = 0.166, 0.134, 0.128
            x = math.cos(a) * (w * flare + fold)
            y = math.sin(a) * ((b if math.sin(a) > 0 else f) * flare + fold)
            if r == rows:
                tooth = (0.085 if c % 2 else -0.01) + rng.uniform(-0.035, 0.03)
                z -= tooth
                x += rng.uniform(-0.006, 0.006)
            elif r == rows - 1:
                z += rng.uniform(-0.012, 0.012)
            row.append(bm.verts.new(Vector((x, y, z))))
        grid.append(row)
    faces = {}
    for r in range(rows):
        for c in range(cols):
            if (r, c) in holes:
                continue
            faces[(r, c)] = bm.faces.new((grid[r][c], grid[r][c + 1], grid[r + 1][c + 1], grid[r + 1][c]))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    ob = bpy.data.objects.new(name, me)
    C_CLOTH.objects.link(ob)
    me.materials.append(M_CLOTH)
    me.materials.append(M_GOLD)
    if emblem:
        cc, rr = emblem
        cells = {(rr + k, cc) for k in range(-1, 3)} | {(rr, cc + k) for k in (-2, -1, 1, 2)}
        order = sorted(faces)
        for idx, key in enumerate(order):
            if key in cells:
                me.polygons[idx].material_index = 1
    bm.free()
    geo.solidify_apply(ob, 0.004, 0.0)
    cloth_parts.append(ob)
    return rigid(ob, "Hips")


FR = 1.5 * math.pi
skirt_panel("Tabard_Front", FR - 0.66, FR + 0.66, 12, 14, 1.0, 0.43, emblem=(4, 6), holes={(10, 8), (10, 9), (11, 8), (11, 9), (8, 2), (9, 2)})
skirt_panel("Tabard_Back", 0.5 * math.pi - 0.72, 0.5 * math.pi + 0.72, 12, 14, 1.0, 0.45, holes={(9, 3), (10, 3), (9, 4), (10, 4), (11, 9), (12, 9)})
skirt_panel("Tabard_SideL", -0.5, 0.46, 6, 9, 0.98, 0.66, holes={(5, 3)})
skirt_panel("Tabard_SideR", math.pi - 0.46, math.pi + 0.5, 6, 9, 0.98, 0.64, holes={(6, 2)})

# ----------------------------------------------------------------- sword ----
sword_parts = []


def sword_piece(ob):
    sword_parts.append(ob)
    return ob


L_BLADE, L_GRIP = 1.05, 0.21
blade_rings = []
BLADE = ((0.0, 0.038, 0.0075, 0, 0), (0.08, 0.037, 0.0072, 0, 0), (0.3, 0.035, 0.0068, 0, 0), (0.33, 0.035, 0.0068, 0.008, 0),
         (0.36, 0.035, 0.0068, 0, 0), (0.55, 0.032, 0.0062, 0, 0), (0.58, 0.032, 0.0062, 0, 0.007), (0.61, 0.031, 0.006, 0, 0),
         (0.8, 0.026, 0.0052, 0, 0), (0.83, 0.025, 0.005, 0.005, 0), (0.86, 0.024, 0.005, 0, 0), (0.94, 0.013, 0.004, 0, 0), (1.0, 0.0015, 0.001, 0, 0))
for t, hw, ht, nick_a, nick_b in BLADE:
    z = -t * L_BLADE
    blade_rings.append([Vector((hw - nick_a, 0, z)), Vector((0, -ht, z)), Vector((-hw + nick_b, 0, z)), Vector((0, ht, z))])
sword_piece(geo.loft("Sword_Blade", blade_rings, M_BLADE, coll=C_SWORD))
sword_piece(geo.tapered_box("Sword_Ricasso", Vector((0, 0, -0.02)), (0.05, 0.012, 0.04), M_BLADE, (1.1, 1.0), C_SWORD))
sword_piece(geo.tapered_box("Sword_Guard", Vector((0, 0, 0.008)), (0.24, 0.024, 0.022), M_BRASS, (1.0, 1.0), C_SWORD))
for s in (-1, 1):
    sword_piece(geo.tapered_box(f"Sword_GuardTip_{s}", Vector((0.128 * s, 0, 0.01)), (0.022, 0.03, 0.04), M_BRASS, (0.6, 0.7), C_SWORD,
                                Matrix.Rotation(-0.3 * s, 3, "Y")))
grip_rings = []
for i in range(9):
    z = 0.02 + L_GRIP * i / 8
    r = 0.016 + (0.002 if i % 2 else 0.0)
    grip_rings.append(geo.ring(Vector((0, 0, z)), Vector((1, 0, 0)), Vector((0, 1, 0)), r, r * 0.85, 8, math.pi / 8))
sword_piece(geo.loft("Sword_Grip", grip_rings, M_LEATHER, coll=C_SWORD))
sword_piece(geo.tapered_box("Sword_Collar", Vector((0, 0, 0.02 + L_GRIP + 0.006)), (0.03, 0.026, 0.014), M_BRASS, coll=C_SWORD))
sword_piece(geo.ico("Sword_Pommel", Vector((0, 0, 0.02 + L_GRIP + 0.04)), 0.03, M_BRASS, (0.85, 0.85, 1.35), 0, C_SWORD))
sword_piece(geo.tapered_box("Sword_PommelCap", Vector((0, 0, 0.02 + L_GRIP + 0.082)), (0.014, 0.014, 0.016), M_BRASS, (0.4, 0.4), C_SWORD))
sword = geo.join("OathSword", sword_parts)
# place: point on the ground at the knight's left, cross at the belly
CROSS = Vector((0.06, -0.205, 0.99))
TIP = CROSS + Vector((0.34, -0.125, -0.99)).normalized() * L_BLADE
axis = (CROSS - TIP).normalized()
gx = Vector((1, 0, 0))
gx = (gx - axis * gx.dot(axis)).normalized()
sword.matrix_world = Matrix.Translation(CROSS) @ Matrix((gx, axis.cross(gx), axis)).transposed().to_4x4()
GRIP_LO = CROSS + axis * 0.07
GRIP_HI = CROSS + axis * 0.17

# --------------------------------------------------------------- grit ----
for ob in list(C_BODY.objects) + list(C_ARMOR.objects) + list(C_CLOTH.objects) + list(C_SWORD.objects):
    me = ob.data
    attr = me.color_attributes.new("Grit", "FLOAT_COLOR", "CORNER")
    for poly in me.polygons:
        m = me.materials[poly.material_index] if me.materials else None
        g = m.get("grit", 0.15) if m else 0.15
        k = 1.0 + rng.uniform(-g, g * 0.6)
        col = (k, k, k, 1.0)
        for li in poly.loop_indices:
            attr.data[li].color = col

# ---------------------------------------------------------------- pose ----
arm.data.pose_position = "POSE"
bpy.context.view_layer.objects.active = arm
pose = arm.pose.bones
bpy.context.view_layer.update()


def empty(name, loc):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    scene.collection.objects.link(e)
    return e


def ik(bone, target, pole, chain=2, pole_angle=0.0):
    c = pose[bone].constraints.new("IK")
    c.target = empty(f"IK_{bone}", target)
    c.pole_target = empty(f"Pole_{bone}", pole)
    c.pole_angle = pole_angle
    c.chain_count = chain
    return c


# legs apart, right foot a little forward, toes out
ik("LowerLeg_L", Vector((0.225, 0.02, 0.068)), Vector((0.30, -1.0, 0.5)))
ik("LowerLeg_R", Vector((-0.205, -0.07, 0.068)), Vector((-0.30, -1.0, 0.5)))
# both hands on the grip: right below, left above; wrists sit in front and to the side
grip_dir = (GRIP_HI - GRIP_LO).normalized()
bpy.context.view_layer.update()
IK_BONES = ("UpperLeg_L", "LowerLeg_L", "UpperLeg_R", "LowerLeg_R")
baked = {b: pose[b].matrix.copy() for b in IK_BONES}
for b in IK_BONES:
    for c in list(pose[b].constraints):
        pose[b].constraints.remove(c)
bpy.context.view_layer.update()
for b in IK_BONES:
    pose[b].matrix = baked[b]
    bpy.context.view_layer.update()
for e in [o for o in scene.objects if o.type == "EMPTY"]:
    bpy.data.objects.remove(e, do_unlink=True)


def set_world_rot(bone, rot3, keep_head=True):
    pb = pose[bone]
    m = pb.matrix.copy()
    new = rot3.to_4x4()
    new.translation = m.translation
    pb.matrix = new
    bpy.context.view_layer.update()


def aim(bone, point):
    pb = pose[bone]
    cur = (pb.tail - pb.head).normalized()
    q = cur.rotation_difference((point - pb.head).normalized())
    set_world_rot(bone, q.to_matrix() @ pb.matrix.to_3x3())


def two_bone(upper, lower, target, hint):
    S = pose[upper].head.copy()
    l1, l2 = B[upper].length, B[lower].length
    d = target - S
    dist = min(d.length, l1 + l2 - 1e-4)
    dn = d.normalized()
    a = (l1 * l1 + dist * dist - l2 * l2) / (2 * dist)
    h = math.sqrt(max(l1 * l1 - a * a, 0.0))
    perp = hint - S
    perp = (perp - dn * perp.dot(dn)).normalized()
    E = S + dn * a + perp * h
    aim(upper, E)
    aim(lower, target)


two_bone("UpperArm_R", "LowerArm_R", GRIP_LO + Vector((-0.06, -0.035, 0.012)), Vector((-0.34, 0.22, 1.2)))
two_bone("UpperArm_L", "LowerArm_L", GRIP_HI + Vector((0.055, -0.035, 0.012)), Vector((0.34, 0.22, 1.2)))

# feet flat and turned out
for side, ang in (("L", 0.0), ("R", -0.06)):
    rest = B[f"Foot_{side}"].matrix_local.to_3x3()
    set_world_rot(f"Foot_{side}", Matrix.Rotation(ang, 3, "Z") @ rest)
    rest_t = B[f"Toes_{side}"].matrix_local.to_3x3()
    set_world_rot(f"Toes_{side}", Matrix.Rotation(ang, 3, "Z") @ rest_t)

# hands: back of the hand forward, fingers wrapping the grip
for side, gp, across in (("R", GRIP_LO, Vector((1, 0, 0))), ("L", GRIP_HI, Vector((-1, 0, 0)))):
    pb = pose[f"Hand_{side}"]
    wrist = pb.head.copy()
    knuckle = gp + Vector((0, -0.035, 0)) + across * 0.01
    s_ = 1 if side == "L" else -1
    rest = B[f"Hand_{side}"].matrix_local.to_3x3()
    d_rest = (B[f"Hand_{side}"].tail_local - B[f"Hand_{side}"].head_local).normalized()
    n_rest = Vector((-s_, 0, 0))
    n_rest = (n_rest - d_rest * n_rest.dot(d_rest)).normalized()
    d_new = (knuckle - wrist).normalized()
    q1 = d_rest.rotation_difference(d_new)
    n1 = q1 @ n_rest
    n_t = Vector((0, 1, 0))
    n_t = (n_t - d_new * n_t.dot(d_new)).normalized()
    ang = math.atan2(d_new.dot(n1.cross(n_t)), n1.dot(n_t))
    q2 = Quaternion(d_new, ang)
    set_world_rot(f"Hand_{side}", (q2 @ q1).to_matrix() @ rest)
    for f, angles in (("Index", (70, 80, 45)), ("Middle", (70, 85, 45)), ("Ring", (72, 85, 45)), ("Little", (75, 85, 45)), ("Thumb", (35, 40))):
        for k, deg in enumerate(angles, 1):
            bn = f"{f}{k}_{side}"
            p = pose[bn]
            d = (p.tail - p.head).normalized()
            # closest point on the grip axis
            rel = p.head - gp
            on_axis = gp + grip_dir * rel.dot(grip_dir)
            to = (on_axis - p.head)
            axis_w = d.cross(to).normalized()
            m = p.matrix.copy()
            r = Matrix.Rotation(math.radians(deg), 3, axis_w) @ m.to_3x3()
            set_world_rot(bn, r)

# head: slight bow and turn toward the sword side
hm = pose["Head"].matrix.to_3x3()
set_world_rot("Head", Matrix.Rotation(math.radians(10), 3, "X") @ hm)

# put the lowest bone on the ground
bpy.context.view_layer.update()
low = min((ob.matrix_world @ Vector(c)).z for ob in C_BODY.objects for c in ob.bound_box)
arm.location.z -= low
bpy.context.view_layer.update()

# sword follows the right hand in the rig
sword.parent = arm
sword.parent_type = "BONE"
sword.parent_bone = "Hand_R"
pb = pose["Hand_R"]
sword.matrix_parent_inverse = (arm.matrix_world @ pb.matrix @ Matrix.Translation((0, pb.length, 0))).inverted()

# ------------------------------------------------------------- report ----
bpy.context.view_layer.update()
counts = {}
dg = bpy.context.evaluated_depsgraph_get()
for coll in (C_BODY, C_ARMOR, C_CLOTH, C_SWORD):
    tris = 0
    for ob in coll.objects:
        me = ob.evaluated_get(dg).to_mesh()
        tris += sum(len(p.vertices) - 2 for p in me.polygons)
        ob.evaluated_get(dg).to_mesh_clear()
    counts[coll.name] = tris
counts["total"] = sum(counts.values())
low = min((ob.matrix_world @ Vector(c)).z for ob in C_BODY.objects for c in ob.bound_box)
high = max((ob.matrix_world @ Vector(c)).z for ob in C_ARMOR.objects for c in ob.bound_box)
counts["height_m"] = round(high - low, 3)
counts["lowest_z"] = round(low, 4)
(OUT / "mesh-counts.json").write_text(json.dumps(counts, indent=1), encoding="utf-8")
print("COUNTS", counts)
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / "OathbrokenKnightFaceted.blend"), compress=True)
print("saved")
