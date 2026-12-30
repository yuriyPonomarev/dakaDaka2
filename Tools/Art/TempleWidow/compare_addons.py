"""Compare optional Blender tools on the native Temple Widow study."""

import json
from pathlib import Path
import sys
import time

import addon_utils
import bpy
import numpy as np
from mathutils import Matrix

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tools/Art/SkeletonMotion"))
import motionkit

PROOF = ROOT / "Logs/acceptance/temple-widow"
SOURCE = ROOT / "SourceArt/Original/TempleWidow"
BASE = (.072, .029, .038)
WEAR = (.20, .095, .102)
SIZE = 256


def finished(value):
    assert value == {"FINISHED"}, value


def enable(name):
    key = f"bl_ext.user_default.{name}"
    module = addon_utils.enable(key, default_set=True)
    assert module is not None, key
    return module


def activate(obj):
    if bpy.context.object and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    for selected in bpy.context.selected_objects:
        selected.select_set(False)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def samples(action, count):
    ad = rig.animation_data
    values, ankle_heights = [], []
    first, last = action.frame_range
    for frame in np.linspace(first, last, count):
        ad.action = action
        ad.action_slot = action.slots[0]
        for bone in rig.pose.bones:
            bone.matrix_basis = Matrix.Identity(4)
        whole = int(frame)
        scene.frame_set(whole, subframe=float(frame - whole))
        values.append({bone.name: bone.matrix_basis.decompose() for bone in rig.pose.bones})
        ankle_heights.append([rig.pose.bones[f"Foot_{side}"].head.z for side in "LR"])
    return values, np.asarray(ankle_heights)


def compare_moveset():
    module = enable("moveset")
    activate(rig)
    rig.animation_data.action = None
    for bone in rig.pose.bones:
        bone.matrix_basis = Matrix.Identity(4)
    start = time.perf_counter()
    detect_before = module.retarget.detect(rig)
    finished(bpy.ops.gait.map_guess())
    bone_map = rig.gait_map
    expected = {"hips": "Hips", "spine1": "Spine", "spine2": "", "chest": "Chest",
                "neck": "Neck", "head": "Head"}
    for side in "LR":
        for key, name in (("thigh", "UpperLeg"), ("shin", "LowerLeg"), ("foot", "Foot"),
                          ("toe", "Toes"), ("upper", "UpperArm"), ("fore", "LowerArm"), ("hand", "Hand")):
            expected[f"{side}_{key}"] = f"{name}_{side}"
    changes = {key: [getattr(bone_map, key), wanted]
               for key, wanted in expected.items() if getattr(bone_map, key) != wanted}
    for key, wanted in expected.items():
        setattr(bone_map, key, wanted)
    bone_map.use_fingers = False
    finished(bpy.ops.gait.map_use(on=True))
    finished(bpy.ops.gait.create())
    settings = scene.gait
    settings.live = settings.root_motion = settings.bake_mirrors = False
    setup = time.perf_counter() - start
    library = module.library()["actions"]
    raw = {}
    timings = {}
    for kind in ("run", "run_jump", "turn_left"):
        key = next((name for name, value in library.items() if value.get("action") == kind), None)
        assert key, kind
        start = time.perf_counter()
        finished(bpy.ops.gait.lib_add(item="act|" + key))
        assert settings.mode == kind, (kind, settings.mode)
        finished(bpy.ops.gait.bake_one())
        action = rig.animation_data.action
        assert action.get("gait_mode") == kind
        action.name = "Moveset raw " + kind
        action.use_fake_user = True
        raw[kind] = action
        timings[kind] = round(time.perf_counter() - start, 3)

    # Keep the fixed weapon grip and deliberate carrying pose from the native pass.
    # Moveset supplies hips and legs for the alternate run.
    start = time.perf_counter()
    native, native_height = samples(bpy.data.actions["Run"], 43)
    addon_pose, addon_height = samples(raw["run"], 43)
    period = len(native) - 1

    def normalized(height):
        height = height[:period]
        return (height - height.min(axis=0)) / np.maximum(np.ptp(height, axis=0), 1e-6)

    a, b = normalized(native_height), normalized(addon_height)
    phase_shift = min(range(period),
                      key=lambda shift: np.square(a - np.roll(b, shift, axis=0)).sum())
    legs = ("Hips",) + tuple(f"{part}_{side}" for side in "LR"
                              for part in ("UpperLeg", "LowerLeg", "Foot", "Toes"))
    adapted = []
    for frame, authored in enumerate(native[:-1]):
        generated = addon_pose[(frame - phase_shift) % period]
        authored.update({name: generated[name] for name in legs})
        adapted.append(authored)
    adapted.append(adapted[0])
    run = motionkit.write_action(rig, "RunMoveset", adapted)
    return {
        "autodetect": detect_before, "revised_bone_map": changes, "setup_seconds": round(setup, 3),
        "raw_seconds": timings, "raw_frames": {key: list(a.frame_range) for key, a in raw.items()},
        "adapt_seconds": round(time.perf_counter() - start, 3),
        "run_phase_shift_frames": phase_shift, "adapted_action": run.name, "adapted_frames": list(run.frame_range),
        "modes": [entry.get("action") for entry in library.values()],
    }


def plane(name, material):
    bpy.ops.mesh.primitive_plane_add(size=1)
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(material)
    return obj


def compare_ucupaint():
    module = enable("ucupaint")
    material = bpy.data.materials.new("Faded wine linen · Ucupaint")
    material.diffuse_color = (*BASE, 1)
    material.use_nodes = True
    material.node_tree.nodes.get("Principled BSDF").inputs["Roughness"].default_value = .90
    swatch = plane("Cloth mask fixture", material)
    start = time.perf_counter()
    finished(bpy.ops.wm.y_quick_ypaint_node_setup(tree_name="Temple Widow cloth",
                                                 switch_to_material_view=False))
    finished(bpy.ops.wm.y_new_layer(name="Wine linen", type="COLOR",
                                    solid_color=BASE, channel_idx="0"))
    finished(bpy.ops.wm.y_new_layer(name="Worn dye", type="COLOR", solid_color=WEAR,
                                    channel_idx="0", add_mask=True, mask_type="IMAGE",
                                    mask_width=128, mask_height=128))
    paint_node = module.common.get_active_ypaint_node(obj=swatch, mat=material)
    paint = paint_node.node_tree.yp
    top = paint.layers[0]
    mask = top.masks[0]
    mask_node = top.id_data.nodes.get(mask.source)
    if mask_node is None:
        mask_node = module.common.get_mask_source(mask)
    assert mask_node is not None and mask_node.image, (mask.name, mask.source)
    image = mask_node.image
    w, h = image.size
    x, y = np.meshgrid(np.linspace(0, 1, w), np.linspace(0, 1, h))
    field = np.clip(.40 + np.sin(x * 29 + y * 18) * .22 + np.cos(x * 55 - y * 34) * .18, 0, 1)
    px = np.ones((h, w, 4), dtype=np.float32)
    px[:, :, :3] = field[:, :, None]
    image.pixels.foreach_set(px.ravel())
    image.update()
    image.pack()
    seconds = time.perf_counter() - start
    for obj in bpy.context.scene.objects:
        if obj != swatch and obj.type == "MESH":
            for slot in obj.material_slots:
                if slot.material and slot.material.name == "Faded wine linen":
                    slot.material = material
    bpy.data.objects.remove(swatch, do_unlink=True)
    return {"layer_names": [layer.name for layer in paint.layers],
            "mask": image.name, "mask_size": list(image.size),
            "seconds": round(seconds, 3), "native_material_nodes": 6}


def native_bake(obj, directory):
    activate(obj)
    directory.mkdir(exist_ok=True)
    start = time.perf_counter()
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 4
    mat = obj.active_material
    nodes = mat.node_tree.nodes
    shader = nodes.get("Principled BSDF")
    surface = nodes.get("Material Output").inputs["Surface"]
    emission = nodes.new("ShaderNodeEmission")
    old_wire = shader.inputs["Base Color"].links[0].from_socket
    mat.node_tree.links.new(old_wire, emission.inputs["Color"])
    for kind in ("Albedo", "Normal"):
        image = bpy.data.images.new("Native " + kind, width=SIZE, height=SIZE, alpha=False)
        image.colorspace_settings.name = "sRGB" if kind == "Albedo" else "Non-Color"
        node = nodes.new("ShaderNodeTexImage")
        node.image = image
        nodes.active = node
        mat.node_tree.links.new(emission.outputs[0] if kind == "Albedo" else shader.outputs[0], surface)
        finished(bpy.ops.object.bake(type="EMIT" if kind == "Albedo" else "NORMAL", margin=6))
        image.filepath_raw = str(directory / (kind + ".png"))
        image.file_format = "PNG"
        image.save()
        nodes.remove(node)
    nodes.remove(emission)
    return round(time.perf_counter() - start, 3)


def compare_bake():
    enable("mat_baker")
    # Same native material graph, 256 px and four samples in each route.
    # Bake on a swatch so the asset's shared-atlas and solidify UVs are outside the comparison.
    original = bpy.data.materials["Faded wine linen"]
    obj = plane("TempleWardLinen", original.copy())
    settings = scene.mat_baker
    settings.ui_mode = "ADVANCED"
    settings.preset = "UNITY_URP"
    settings.resolution = str(SIZE)
    settings.samples = 4
    settings.ao_samples = 4
    settings.bake_mode = "OBJECT"
    settings.output_dir = str(PROOF / "Bake-MatBaker")
    start = time.perf_counter()
    finished(bpy.ops.mat_baker.export_pack())
    elapsed = time.perf_counter() - start
    native_seconds = native_bake(obj, PROOF / "Bake-Native")
    bpy.data.objects.remove(obj, do_unlink=True)
    products = {
        key: sorted(str(path.relative_to(PROOF)) for path in (PROOF / folder).rglob("*.png"))
        for key, folder in (("mat_baker", "Bake-MatBaker"), ("native", "Bake-Native"))
    }
    for files in products.values():
        assert any("Albedo" in name or "BaseColor" in name for name in files), files
        assert any("Normal" in name for name in files), files
        for filename in files:
            decoded = bpy.data.images.load(str(PROOF / filename), check_existing=False)
            assert tuple(decoded.size) == (SIZE, SIZE), filename
            bpy.data.images.remove(decoded)
    return {"seconds": {"mat_baker": round(elapsed, 3), "native": native_seconds},
            "files": products, "pixels": SIZE}


def write(value):
    (PROOF / "addons.json").write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


bpy.ops.wm.open_mainfile(filepath=str(SOURCE / "TempleWidow.blend"), use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects["TempleWidow"]
report = {}
report["moveset"] = compare_moveset()
write(report)
print("MOVESET", json.dumps({k: v for k, v in report["moveset"].items() if k != "modes"}), flush=True)
report["ucupaint"] = compare_ucupaint()
write(report)
print("UCUPAINT", json.dumps(report["ucupaint"]), flush=True)
report["bake"] = compare_bake()
write(report)
print("BAKE", json.dumps(report["bake"]), flush=True)
activate(rig)
motionkit.set_action(rig, bpy.data.actions["RunMoveset"])
scene.frame_start, scene.frame_end = 1, 43
bpy.ops.file.pack_all()
bpy.context.preferences.filepaths.save_version = 0
variants = ROOT / "SourceArt/LocalOnly/Models/TempleWidow"
variants.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=str(variants / "TempleWidow-Addons.blend"))