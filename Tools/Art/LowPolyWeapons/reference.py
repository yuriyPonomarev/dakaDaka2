"""The weapons the game holds now, put in the view-model frame the way EmberdelveWeaponModels measures them, then measured
and rendered. The low-poly remodels (build.py) take their sizes from this.

Unity view-model frame: grip at the origin, tip / head along +Y, flat face along +Z, edge along X; shields: origin at the
centre, top +Y, face +Z. Here everything is in Blender space, Unity (x, y, z) <-> Blender (x, z, y), so the tip is +Z and
the flat face looks along +Y.

Run: blender -b --factory-startup --python-exit-code 9 --python Tools/Art/LowPolyWeapons/reference.py
"""
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector, Matrix

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import common as cm  # noqa: E402

ROOT = cm.ROOT
A = ROOT / "Assets/Emberdelve/Art"
MESHY = A / "Models/AI/Meshy/PlayerWeapons"
PH = A / "ThirdParty/PolyHaven"

SOURCES = [
    # id, file, shape, length, grip fraction (heads), base colour textures by material-name substring
    ("short_sword", MESHY / "ShortSword/ShortSword.fbx", "blade", 0.62, 0, {"": MESHY / "ShortSword/Textures/base_color.png"}),
    ("arming_sword", A / "ThirdParty/OpenGameArt/knights_sword/knights_sword.obj", "blade", 0.95, 0,
     {"": A / "ThirdParty/OpenGameArt/knights_sword/knightSword.png"}),
    ("rapier", MESHY / "Rapier/Rapier.fbx", "blade", 1.0, 0, {"": MESHY / "Rapier/Textures/base_color.png"}),
    ("two_handed_sword", MESHY / "TwoHandedSword/TwoHandedSword.fbx", "blade", 1.25, 0, {"": MESHY / "TwoHandedSword/Textures/base_color.png"}),
    ("warden_maul", PH / "sledgehammer_01/sledgehammer_01_1k.fbx", "head", 1.0, 0.12, {"": PH / "sledgehammer_01/textures/sledgehammer_01_diff_1k.jpg"}),
    ("kite_shield", PH / "kite_shield/kite_shield_1k.fbx", "shield", 0.8, 0,
     {"clamp": PH / "kite_shield/textures/kite_shield_clamps_trim_diff_1k.png", "": PH / "kite_shield/textures/kite_shield_body_diff_1k.png"}),
    ("crossbow", MESHY / "Crossbow/Crossbow.fbx", "crossbow", 0.7, 0, {"": MESHY / "Crossbow/Textures/base_color.png"}),
]

OUT = ROOT / "Logs/review/lowpoly-weapons-20261207/reference"


def import_model(path):
    before = set(bpy.data.objects)
    if path.suffix.lower() == ".obj":
        bpy.ops.wm.obj_import(filepath=str(path))
    else:
        bpy.ops.import_scene.fbx(filepath=str(path))
    obs = [o for o in bpy.data.objects if o not in before and o.type == "MESH"]
    for o in [o for o in bpy.data.objects if o not in before and o.type != "MESH"]:
        bpy.data.objects.remove(o, do_unlink=True)
    bpy.context.view_layer.update()
    for o in obs:
        o.data.transform(o.matrix_world)
        o.matrix_world = Matrix.Identity(4)
        o.parent = None
    return obs


def unity_points(obs):
    pts = []
    for o in obs:
        for v in o.data.vertices:
            pts.append((-v.co.x, v.co.z, -v.co.y))        # Blender import -> Unity mesh space (x mirrored, y up)
    return np.array(pts)


def normalise(P, shape, length, grip_fraction):
    """EmberdelveWeaponModels.Normalise: returns a 4x4 (numpy) taking Unity mesh space to the view-model frame, and notes."""
    lo, hi = P.min(0), P.max(0)
    size = hi - lo
    la = int(np.argmax(size))
    others = [a for a in range(3) if a != la]
    slices = 40
    span = size[la]
    s = np.clip(((P[:, la] - lo[la]) / span * slices).astype(int), 0, slices - 1)
    width = np.zeros(slices)
    area = np.zeros(slices)
    for k in range(slices):
        q = P[s == k]
        if len(q):
            ea, eb = np.ptp(q[:, others[0]]), np.ptp(q[:, others[1]])
            width[k], area[k] = max(ea, eb), ea * eb
    sl = span / slices
    if shape == "blade":
        g = int(np.argmax(width))
        guard = lo[la] + (g + 0.5) * sl
        d = 1.0 if (hi[la] - guard) > (guard - lo[la]) else -1.0
        butt = lo[la] if d > 0 else hi[la]
        grip = (butt + guard) * 0.5
        natural = abs((hi[la] if d > 0 else lo[la]) - grip)
    else:
        outer = max(2, slices // 4)
        d = 1.0 if area[-outer:].sum() >= area[:outer].sum() else -1.0
        butt, far = (lo[la], hi[la]) if d > 0 else (hi[la], lo[la])
        grip = (lo[la] + hi[la]) * 0.5 if shape == "shield" else butt + (far - butt) * grip_fraction
        natural = span if shape == "shield" else abs(far - grip)
    window = span if shape == "shield" else max(0.02, sl * 2)
    near = P[np.abs(P[:, la] - grip) <= window * 0.5]
    centre = near.mean(0) if len(near) else (lo + hi) * 0.5
    centre[la] = grip
    fa = others[0] if size[others[0]] <= size[others[1]] else others[1]
    ea = [a for a in others if a != fa][0]
    face_sign = 1.0
    if shape == "shield":
        mid = (lo[fa] + hi[fa]) * 0.5
        face_sign = -1.0 if (P[:, fa] - mid).sum() > 0 else 1.0
    up = np.eye(3)[la] * d
    face = np.eye(3)[fa] * face_sign
    edge = np.cross(up, face)
    R = np.stack([edge, up, face])          # rows: new x, y, z
    k = length / natural
    M = np.eye(4)
    M[:3, :3] = R * k
    M[:3, 3] = -(R @ centre) * k
    return M, {"scale": k, "natural": natural}


def crossbow_frame(P):
    """EmberdelveMeshyWeapons.BuildCrossbow: model +X (front) -> +Z, scale 0.70, the prod tips onto (+-x, 0, -0.025)."""
    tip = np.array([.139, .010, .357])
    pivot = np.array([tip[0], tip[1], 0.0])
    turn = np.array([[0, 0, -1], [0, 1, 0], [1, 0, 0]], float)     # Quaternion.Euler(0,-90,0): x->+z? (checked below)
    th = math.radians(-90)
    turn = np.array([[math.cos(th), 0, math.sin(th)], [0, 1, 0], [-math.sin(th), 0, math.cos(th)]])
    M = np.eye(4)
    M[:3, :3] = turn * 0.70
    M[:3, 3] = -(turn @ pivot) * 0.70 + np.array([0, 0, -.025])
    return M, {"scale": 0.70}


def apply(obs, M):
    """Unity mesh space -> view-model frame (Unity) -> Blender (x, z, y)."""
    U2B = np.array([[1, 0, 0, 0], [0, 0, 1, 0], [0, 1, 0, 0], [0, 0, 0, 1]], float)
    B2Uimp = np.array([[-1, 0, 0, 0], [0, 0, 1, 0], [0, -1, 0, 0], [0, 0, 0, 1]], float)   # import -> Unity mesh
    T = U2B @ M @ B2Uimp
    for o in obs:
        o.data.transform(Matrix(T.tolist()))
        o.data.flip_normals()          # two mirrors (import->Unity x flip, Unity->Blender swap) ... keep shading sane
        o.data.update()


def texture_materials(obs, textures):
    for o in obs:
        for i, slot in enumerate(o.material_slots):
            name = (slot.material.name if slot.material else "").lower()
            path = next(p for key, p in textures.items() if key in name)
            mat = bpy.data.materials.new("ref_" + o.name + str(i))
            mat.use_nodes = True
            nt = mat.node_tree
            bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
            tex = nt.nodes.new("ShaderNodeTexImage")
            tex.image = bpy.data.images.load(str(path), check_existing=True)
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
            bsdf.inputs["Roughness"].default_value = 0.55
            slot.material = mat
        if not o.material_slots:
            pass


def measure(obs):
    pts = np.array([tuple(v.co) for o in obs for v in o.data.vertices])
    lo, hi = pts.min(0), pts.max(0)
    rows = []
    zs = np.linspace(lo[2], hi[2], 41)
    for a, b in zip(zs, zs[1:]):
        q = pts[(pts[:, 2] >= a) & (pts[:, 2] < b)]
        if len(q):
            rows.append([round((a + b) / 2, 3), round(float(np.ptp(q[:, 0])), 3), round(float(np.ptp(q[:, 1])), 3),
                         round(float(q[:, 0].mean()), 3), round(float(q[:, 1].mean()), 3)])
    return {"min": [round(float(x), 3) for x in lo], "max": [round(float(x), 3) for x in hi], "tris": sum(len(p.vertices) - 2 for o in obs for p in o.data.polygons),
            "slices_z_width_x_depth_y_cx_cy": rows}


def main():
    cm.clear()
    OUT.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    cam, piv = cm.studio(scene)
    report = {}
    for wid, path, shape, length, gf, tex in SOURCES:
        cm.clear_objects()
        obs = import_model(path)
        P = unity_points(obs)
        if shape == "crossbow":
            M, note = crossbow_frame(P)
        else:
            M, note = normalise(P, shape, length, gf)
        apply(obs, M)
        texture_materials(obs, tex)
        info = measure(obs)
        info.update(note)
        report[wid] = info
        lo, hi = Vector(info["min"]), Vector(info["max"])
        centre = (lo + hi) / 2
        extent = max((hi - lo).x, (hi - lo).y, (hi - lo).z)
        files = []
        for az in (0, 90):
            f = OUT / ("%s_%d.png" % (wid, az))
            cm.shot(scene, cam, piv, f, az, centre, extent * 1.12, (520, 900) if shape != "crossbow" else (900, 700), elev=0 if shape != "crossbow" else 25)
            files.append(f)
        cm.sheet(files, OUT / ("%s.png" % wid), keep=True)
        print("REF", wid, json.dumps({k: v for k, v in info.items() if k != "slices_z_width_x_depth_y_cx_cy"}), flush=True)
    (OUT / "measure.json").write_text(json.dumps(report, indent=1))
    print("REF done", flush=True)


main()
