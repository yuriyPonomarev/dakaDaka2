"""Review renders of FirstPersonHands.blend: every set from the first-person camera, the back, the palm and the side.

  blender -b --factory-startup <blend> --python render.py -- <out_dir> [--frames 1 12 24 36] [--sets Bare Metal ...] [--mode material|wire]
"""
import bpy, sys, math, argparse
from mathutils import Vector as V
from pathlib import Path

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument('out', type=lambda p: Path(p).resolve())
ap.add_argument('--frames', type=int, nargs='+', default=[1])
ap.add_argument('--sets', nargs='+', default=['Bare', 'Metal', 'Leather', 'Velvet'])
ap.add_argument('--views', nargs='+', default=['fp', 'back', 'palm', 'side'])
ap.add_argument('--size', type=int, nargs=2, default=[720, 540])
ap.add_argument('--mode', default='material')
ap.add_argument('--right-only', action='store_true')
a = ap.parse_args(argv)
a.out.mkdir(parents=True, exist_ok=True)

sc = bpy.context.scene
for eng in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT'):
    try:
        sc.render.engine = eng
        break
    except TypeError:
        pass
sc.render.resolution_x, sc.render.resolution_y = a.size
sc.render.film_transparent = False
sc.view_settings.view_transform = 'Standard'
world = bpy.data.worlds.new('rev') if not sc.world else sc.world
sc.world = world
try:
    world.use_nodes = True
except Exception:
    pass
bg = next(n for n in world.node_tree.nodes if n.type == 'BACKGROUND')
bg.inputs['Color'].default_value = (0.055, 0.06, 0.07, 1)
bg.inputs['Strength'].default_value = 1.0

def light(name, kind, loc, rot, energy, color=(1, 1, 1), size=0.3):
    ld = bpy.data.lights.new(name, kind)
    ld.energy = energy
    ld.color = color
    if kind == 'SUN':
        ld.angle = math.radians(4)
    if kind == 'AREA':
        ld.size = size
    ob = bpy.data.objects.new(name, ld)
    sc.collection.objects.link(ob)
    ob.location = loc
    ob.rotation_euler = [math.radians(r) for r in rot]
light('key', 'SUN', (0, 0, 1), (40, -25, 20), 3.2, (1.0, 0.92, 0.82))
light('fill', 'SUN', (0, 0, 1), (-120, 10, -30), 0.9, (0.70, 0.80, 1.0))
light('rim', 'SUN', (0, 0, 1), (75, 0, 180), 1.4, (0.9, 0.9, 1.0))

if a.mode == 'wire':
    wm = bpy.data.materials.new('clay')
    wm.diffuse_color = (0.6, 0.6, 0.6, 1)
    for ob in sc.objects:
        if ob.type == 'MESH':
            w = ob.modifiers.new('wf', 'WIREFRAME'); w.thickness = 0.0003; w.use_replace = False; w.material_offset = 99

cam_d = bpy.data.cameras.new('cam')
cam = bpy.data.objects.new('cam', cam_d)
sc.collection.objects.link(cam)
sc.camera = cam

def aim(loc, target, lens=35, ortho=None):
    cam.location = loc
    d = (V(target) - V(loc))
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    if ortho:
        cam_d.type = 'ORTHO'; cam_d.ortho_scale = ortho
    else:
        cam_d.type = 'PERSP'; cam_d.lens = lens
    cam_d.clip_start = 0.01

ARM = 0.18
VIEWS = {
    'fp':   lambda: aim((0, -0.30, 0.14), (0, 0.06, -0.02), lens=24),
    'back': lambda: aim((ARM if a.right_only else 0, 0.07, 0.6), (ARM if a.right_only else 0, 0.07, 0), ortho=0.36 if a.right_only else 0.62),
    'palm': lambda: aim((ARM if a.right_only else 0, 0.07, -0.6), (ARM if a.right_only else 0, 0.07, 0), ortho=0.36 if a.right_only else 0.62),
    'side': lambda: aim((ARM + 0.55, 0.07, 0.0), (ARM, 0.07, 0.0), ortho=0.36),
    'arm': lambda: aim((ARM + 0.5, -0.06, 0.25), (ARM, -0.06, 0.0), ortho=0.50),
    'thumb': lambda: aim((ARM - 0.40, 0.10, 0.06), (ARM, 0.05, -0.01), lens=50),
    'fingers': lambda: aim((ARM + 0.005, 0.13, 0.30), (ARM + 0.005, 0.13, 0.0), ortho=0.11),
    'fingerpalm': lambda: aim((ARM + 0.005, 0.13, -0.30), (ARM + 0.005, 0.13, 0.0), ortho=0.11),
    'fingerside': lambda: aim((ARM + 0.30, 0.13, 0.0), (ARM, 0.13, -0.005), ortho=0.11),
    'front': lambda: aim((ARM, 0.50, 0.02), (ARM, 0.05, -0.005), lens=50),
    'close': lambda: aim((ARM + 0.16, -0.10, 0.17), (ARM, 0.07, 0.0), lens=45),
    'closein': lambda: aim((ARM - 0.20, -0.06, 0.14), (ARM, 0.07, -0.01), lens=45),
}
meshes = [o for o in sc.objects if o.type == 'MESH']
for s in a.sets:
    for o in meshes:
        side_ok = (not a.right_only) or o.name.endswith('_R')
        show = side_ok and (o.name.startswith('Hands_Bare') or (s != 'Bare' and o.name.startswith('Gloves_' + s)))
        o.hide_render = not show
    for fr in a.frames:
        sc.frame_set(fr)
        for v in a.views:
            VIEWS[v]()
            sc.render.filepath = str(a.out / f'{s}_{v}_f{fr:02d}.png')
            bpy.ops.render.render(write_still=True)
print('RENDERED', a.out)
