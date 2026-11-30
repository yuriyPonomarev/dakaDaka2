"""360-degree turntable video of FirstPersonHands.blend: bare hands, then each glove set, one full orbit each.

  blender -b --factory-startup SourceArt/Original/FirstPersonHands/FirstPersonHands.blend --python turntable.py -- <out.mp4> [--seconds 5] [--fps 30]

The file is not saved; the rest pose is shown (the review clip is cleared in memory).
"""
import bpy, sys, math, argparse
from mathutils import Vector as V
from pathlib import Path

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument('out', type=lambda p: Path(p).resolve())
ap.add_argument('--seconds', type=float, default=5.0)
ap.add_argument('--fps', type=int, default=30)
ap.add_argument('--size', type=int, nargs=2, default=[1280, 720])
a = ap.parse_args(argv)
a.out.parent.mkdir(parents=True, exist_ok=True)

SETS = [('Bare', 'Руки без перчаток', ()),
        ('Metal', 'Латные рукавицы', ('Gloves_Metal',)),
        ('Leather', 'Кожаные перчатки без пальцев', ('Gloves_Leather',)),
        ('Velvet', 'Бархатные перчатки мага', ('Gloves_Velvet',))]

sc = bpy.context.scene
rig = bpy.data.objects['FirstPersonArmsRig']
rig.animation_data_clear()
for pb in rig.pose.bones:
    pb.rotation_euler = (0, 0, 0)
    pb.rotation_quaternion = (1, 0, 0, 0)
rig.hide_render = True

for eng in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT'):
    try:
        sc.render.engine = eng
        break
    except TypeError:
        pass
sc.render.resolution_x, sc.render.resolution_y = a.size
sc.render.resolution_percentage = 100
sc.render.fps = a.fps
sc.view_settings.view_transform = 'Standard'
world = sc.world or bpy.data.worlds.new('tt')
sc.world = world
try:
    world.use_nodes = True
except Exception:
    pass
bg = next(n for n in world.node_tree.nodes if n.type == 'BACKGROUND')
bg.inputs['Color'].default_value = (0.045, 0.048, 0.058, 1)
bg.inputs['Strength'].default_value = 1.0


def light(name, rot, energy, color):
    ld = bpy.data.lights.new(name, 'SUN')
    ld.energy = energy
    ld.color = color
    ld.angle = math.radians(4)
    ob = bpy.data.objects.new(name, ld)
    sc.collection.objects.link(ob)
    ob.rotation_euler = [math.radians(r) for r in rot]

# warm key like torchlight, cool fill like the crypt's moonlight, a rim from behind
light('key', (40, -25, 20), 3.0, (1.0, 0.86, 0.70))
light('fill', (-120, 10, -30), 1.0, (0.65, 0.78, 1.0))
light('rim', (75, 0, 180), 1.6, (0.9, 0.9, 1.0))

# camera on an orbiting pivot centred on the hands
centre = V((0.0, -0.035, 0.0))
pivot = bpy.data.objects.new('pivot', None)
sc.collection.objects.link(pivot)
pivot.location = centre
cam_d = bpy.data.cameras.new('cam')
cam_d.lens = 40
cam_d.clip_start = 0.01
cam = bpy.data.objects.new('cam', cam_d)
sc.collection.objects.link(cam)
cam.parent = pivot
dist, elev = 0.78, math.radians(26)
cam.location = V((0, -dist * math.cos(elev), dist * math.sin(elev)))
cam.rotation_euler = (-cam.location).to_track_quat('-Z', 'Y').to_euler()
sc.camera = cam

# caption: text in front of the camera
font = None
for path in (r'C:\Windows\Fonts\segoeui.ttf', r'C:\Windows\Fonts\arial.ttf'):
    try:
        font = bpy.data.fonts.load(path)
        break
    except Exception:
        pass
txt_d = bpy.data.curves.new('caption', 'FONT')
if font:
    txt_d.font = font
txt_d.size = 0.026 / 12
txt_d.align_x = 'LEFT'
txt = bpy.data.objects.new('caption', txt_d)
sc.collection.objects.link(txt)
txt.parent = cam
txt.location = (-0.245 / 12, -0.128 / 12, -0.05)  # just past the near clip, so the arms never cover it
mat = bpy.data.materials.new('caption')
try:
    mat.use_nodes = True
except Exception:
    pass
nt = mat.node_tree
for n in list(nt.nodes):
    nt.nodes.remove(n)
em = nt.nodes.new('ShaderNodeEmission')
em.inputs['Color'].default_value = (0.92, 0.88, 0.80, 1)
em.inputs['Strength'].default_value = 1.0
out = nt.nodes.new('ShaderNodeOutputMaterial')
nt.links.new(em.outputs[0], out.inputs[0])
txt_d.materials.append(mat)

seg = int(round(a.seconds * a.fps))
sc.frame_start, sc.frame_end = 1, seg * len(SETS)
meshes = [o for o in sc.objects if o.type == 'MESH']
for i, (key, label, prefixes) in enumerate(SETS):
    f0 = 1 + i * seg
    for o in meshes:
        show = o.name.startswith('Hands_Bare') or any(o.name.startswith(p) for p in prefixes)
        o.hide_render = not show
        o.keyframe_insert('hide_render', frame=f0)
    pivot.rotation_euler = (0, 0, 0)
    pivot.keyframe_insert('rotation_euler', index=2, frame=f0)
    pivot.rotation_euler = (0, 0, 2 * math.pi * (seg - 1) / seg)
    pivot.keyframe_insert('rotation_euler', index=2, frame=f0 + seg - 1)


def fcurves(ob):
    ad = ob.animation_data
    if ad is None or ad.action is None:
        return []
    act = ad.action
    if hasattr(act, 'fcurves'):
        try:
            return list(act.fcurves)
        except Exception:
            pass
    out = []
    for layer in getattr(act, 'layers', []):
        for strip in layer.strips:
            for cb in strip.channelbags:
                out.extend(cb.fcurves)
    return out

for fc in fcurves(pivot):
    for kp in fc.keyframe_points:
        kp.interpolation = 'LINEAR'
for o in meshes:
    for fc in fcurves(o):
        for kp in fc.keyframe_points:
            kp.interpolation = 'CONSTANT'


def caption(scene, *_):
    i = min((scene.frame_current - 1) // seg, len(SETS) - 1)
    txt_d.body = SETS[i][1]
bpy.app.handlers.frame_change_pre.append(caption)

im = sc.render.image_settings
try:
    im.media_type = 'VIDEO'
except Exception:
    pass
im.file_format = 'FFMPEG'
ff = sc.render.ffmpeg
ff.format = 'MPEG4'
ff.codec = 'H264'
ff.constant_rate_factor = 'HIGH'
ff.ffmpeg_preset = 'GOOD'
ff.audio_codec = 'NONE'
sc.render.filepath = str(a.out)
bpy.ops.render.render(animation=True)
print('VIDEO', a.out, sc.frame_end, 'frames')
