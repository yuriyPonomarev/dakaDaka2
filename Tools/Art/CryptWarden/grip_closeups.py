"""Render opposing orthographic views of the animated hand, in its own moving frame."""
import sys
from pathlib import Path
import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from original_motion import OUT, set_action

destination = Path.cwd() / 'Logs/acceptance/crypt-warden-grip90'
destination.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(OUT.with_suffix('.blend')), use_scripts=False)
scene = bpy.context.scene
rig = scene.objects['Crypt_Warden']
body = scene.objects['AnatomicalSkeleton']
camera = scene.camera
socket = scene.objects['SwordSocket']

# Cut away occluders for this review only. The hand uses the production mesh and skin.
keep = ('LowerArm', 'Hand', 'Index', 'Middle', 'Ring', 'Little', 'Thumb')
def visible_vertex(v):
    if not v.groups:
        return False
    group = body.vertex_groups[max(v.groups, key=lambda g: g.weight).group].name
    return group.endswith('_R') and group.startswith(keep)

body.data = body.data.copy()
mesh = bmesh.new()
mesh.from_mesh(body.data)
mesh.verts.ensure_lookup_table()
bmesh.ops.delete(mesh, geom=[mesh.verts[v.index] for v in body.data.vertices if not visible_vertex(v)], context='VERTS')
mesh.to_mesh(body.data)
mesh.free()
for o in scene.objects:
    if o.type in ('MESH', 'LIGHT') and o != body and not o.name.startswith(('Sword |', 'LowerArm R |')):
        o.hide_render = True

scene.render.film_transparent = False
scene.world.use_nodes = True
bg = scene.world.node_tree.nodes.get('Background')
bg.inputs[0].default_value = (.085, .105, .13, 1)
bg.inputs[1].default_value = .7
scene.render.use_sequencer = False
scene.render.use_compositing = False
scene.render.resolution_x, scene.render.resolution_y = 760, 640
scene.render.resolution_percentage = 100
scene.eevee.taa_render_samples = 96 if '--pilot' in sys.argv else 12
scene.render.image_settings.file_format = 'JPEG'
scene.render.image_settings.quality = 94
camera.data.type = 'ORTHO'
camera.data.ortho_scale = .268
camera.data.clip_start = .01

lamps = []
for name, energy, size, offset in [('Softbox', 9, .38, (.20,.30,.23)), ('Fill', 7,.40,(-.10,-.30,.16)), ('Edge', 5,.24,(-.22,.04,-.15))]:
    data = bpy.data.lights.new(name, 'AREA')
    data.energy, data.shape, data.size = energy, 'DISK', size
    lamp = bpy.data.objects.new(name, data)
    scene.collection.objects.link(lamp)
    lamps.append((lamp, offset))

pilot = '--pilot' in sys.argv
samples = [('Ready', 1)] if pilot else [('Walk', n) for n in range(1,66,2)] + [('Attack_Sweep', n) for n in range(1,80,2)]
for i, (name, f) in enumerate(samples):
    set_action(rig, bpy.data.actions[name], f)
    def joint(b):
        return rig.matrix_world @ rig.pose.bones[b+'_R'].head
    palm = (joint('Middle1') - joint('Hand')).normalized()
    shaft = socket.matrix_world.to_quaternion() @ Vector((0,0,1))
    normal = shaft.cross(palm).normalized()
    target = socket.matrix_world.translation - .019*palm - .003*shaft
    for lamp, (x,y,z) in lamps:
        lamp.location = target + x*palm + y*normal + z*shaft
        lamp.rotation_euler = (target - lamp.location).to_track_quat('-Z','Y').to_euler()
    for side in range(2):
        direction = (normal + .24*palm + .07*shaft).normalized() * (1 if side == 0 else -1)
        right = shaft.cross(direction).normalized()
        up = direction.cross(right).normalized()
        camera.matrix_world = Matrix((right, up, direction)).transposed().to_4x4()
        camera.location = target + .55*direction
        prefix = 'pilot' if pilot else 'macro'
        scene.render.filepath = str(destination / f'{prefix}-{side}-{i:03}.jpg')
        bpy.ops.render.render(write_still=True)
