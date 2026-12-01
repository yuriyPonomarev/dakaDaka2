"""Check and show the Ember Keeper clips: contact sheets, measurements and a video.

Run from the checkout root after animate.py:
    blender -b --factory-startup --python Tools/Art/EmberKeeper/render_animations.py -- [--video]

Without --video it renders one contact sheet per clip (three-quarter view on top,
side view below) and measures floor contact and crossings of the staff, the
brazier and the mantle with the body. With --video it also renders all clips
in one MP4 at 30 frames a second.
"""
from math import atan2, cos, degrees, pi, radians, sin, sqrt
from pathlib import Path
import json
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ROOT = Path.cwd()
OUT = ROOT / 'SourceArt/Original/EmberKeeper'
PROOF = ROOT / 'Logs/acceptance/ember-keeper-animation'
VIDEO = '--video' in sys.argv
RESUME = '--resume' in sys.argv              # only the video frames that are still missing
ONLY = sys.argv[sys.argv.index('--only') + 1] if '--only' in sys.argv else None     # one clip's sheet and checks, while it is being posed
V = Vector
bpy.ops.wm.open_mainfile(filepath=str(OUT / 'EmberKeeper-Animated.blend'), use_scripts=False)
scene = bpy.context.scene
rig = bpy.data.objects['Ember_Keeper']
clips = json.loads((PROOF / 'clips.json').read_text(encoding='utf-8'))
state = rig.animation_data
parts = [o for o in scene.objects if o.type == 'MESH' and not o.name.startswith(('Studio ', 'Preview ', 'Fireball ', 'Burst '))]
body = bpy.data.objects['AnatomicalSkeleton']
names = {g.index: g.name for g in body.vertex_groups}
owner = [names[max(v.groups, key=lambda g: g.weight).group] if v.groups else '' for v in body.data.vertices]
camera = scene.camera
camera.data.type = 'ORTHO'
scene.render.engine = 'BLENDER_EEVEE'
if hasattr(scene, 'eevee') and hasattr(scene.eevee, 'taa_render_samples'):
    scene.eevee.taa_render_samples = 12
glow = bpy.data.objects.get('Studio brazier glow')
backdrop = bpy.data.objects['Studio backdrop']
studio = [bpy.data.objects[n] for n in ('Key', 'Fill', 'Rim')] + [backdrop]
home = [o.matrix_world.copy() for o in studio]
backdrop.hide_render = True                    # clips need a floor all round, not a curved wall
scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (.34, .27, .22, 1) \
    if 'Background' in scene.world.node_tree.nodes else (.34, .27, .22, 1)
ball_light = bpy.data.objects.new('Preview | ball light', bpy.data.lights.new('Preview | ball light', 'POINT'))
ball_light.data.color = (1, .62, .28)
ball_light.data.shadow_soft_size = .08
scene.collection.objects.link(ball_light)
flame_material = bpy.data.materials['Ember | brazier flame']
ember_material = bpy.data.materials['Ember | live coal']


def use(name):
    action = bpy.data.actions[name]
    state.action = action
    state.action_slot = action.slots[0]
    return action


def at(frame):
    """Go to a frame and make the preview light and glow follow the fire bone."""
    scene.frame_set(int(frame), subframe=frame - int(frame))
    graph = bpy.context.evaluated_depsgraph_get()
    flame = rig.evaluated_get(graph).pose.bones['Flame']
    strength = max(0., min(1.3, flame.scale.y))
    if glow is not None:
        glow.location = rig.matrix_world @ flame.head + V((0, 0, .05))
        glow.data.energy = 11 * strength
    for material, full in ((flame_material, 2.3), (ember_material, 2.6)):
        shader = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        shader.inputs['Emission Strength'].default_value = full * max(.03, strength)
    held = rig.evaluated_get(graph).pose.bones['Fireball']
    ball_light.location = rig.matrix_world @ held.head
    ball_light.data.energy = 38 * max(0., min(1.2, max(held.matrix.to_scale()))) if max(held.matrix.to_scale()) > .05 else 0
    return bpy.context.evaluated_depsgraph_get()


def look(offset, target, scale, size):
    orbit = Matrix.Rotation(atan2(offset[0], -offset[1]), 4, 'Z')
    for obj, start in zip(studio, home):
        obj.matrix_world = orbit @ start
    scene.render.resolution_x, scene.render.resolution_y = size
    camera.location = V(target) + V(offset).normalized() * 30    # far enough that a wide view does not cut the floor
    camera.data.clip_end = 150
    camera.rotation_euler = (V(target) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.ortho_scale = scale


def pixels(path):
    picture = bpy.data.images.load(str(path))
    data = np.empty(picture.size[0] * picture.size[1] * 4, dtype=np.float32)
    picture.pixels.foreach_get(data)
    result = data.reshape(picture.size[1], picture.size[0], 4).copy()
    bpy.data.images.remove(picture)
    return result


def save(array, path):
    picture = bpy.data.images.new('sheet', width=array.shape[1], height=array.shape[0])
    picture.pixels.foreach_set(array.ravel())
    scene.view_settings.view_transform = 'Standard'
    picture.save_render(str(path), scene=scene)
    scene.view_settings.view_transform = 'AgX'
    bpy.data.images.remove(picture)


# The thrown ball and its burst: the projectile asset built by fireball.py. In the game the
# projectile is spawned at the release and bursts where it meets the floor or a player; here
# it is flown along one fixed arc so the clip can be judged with its result.
reach = clips['throw_preview']['range_m']
gravity = 9.81
BALL = .085
STAND_IN_AHEAD = 6.0                            # the player stand-in, metres ahead of the release
with bpy.data.libraries.load(str(OUT / 'EmberKeeper-Fireball.blend'), link=False) as (found, wanted):
    wanted.objects = list(found.objects)
    wanted.actions = [n for n in found.actions if n.startswith('Fireball_')]
shot_parts = [o for o in wanted.objects if o is not None]
for obj in shot_parts:
    scene.collection.objects.link(obj)
shot = next(o for o in shot_parts if o.type == 'ARMATURE')
shot_state = shot.animation_data_create()
shot_clips = {}
for action in wanted.actions:
    shot_state.action = action
    shot_state.action_slot = action.slots[0]
    first, last = (int(x) for x in action.frame_range)
    rows = []
    for frame in range(first, last + 1):
        scene.frame_set(frame)
        posed = shot.evaluated_get(bpy.context.evaluated_depsgraph_get()).pose.bones
        rows.append({b.name: (b.location.copy(), b.rotation_quaternion.copy(), b.scale.copy()) for b in posed})
    shot_clips[action.name.split('.')[0]] = rows
shot_state.action = None                        # from here the pose is set by hand, frame by frame
burst_light = bpy.data.objects.new('Preview | burst light', bpy.data.lights.new('Preview | burst light', 'POINT'))
burst_light.data.color = (1, .58, .24)
burst_light.data.shadow_soft_size = .15
scene.collection.objects.link(burst_light)
# A plain stand-in for a player, 6 m ahead, for the hit on a body.
stand_in = bpy.data.meshes.new('Preview | player stand-in')
rings = [(.0, .16), (.10, .19), (.95, .21), (1.42, .24), (1.50, .10), (1.58, .11), (1.74, .12), (1.82, .0)]
points, faces = [], []
for height, radius in rings:
    points += [(radius * cos(6.2832 * k / 8), radius * sin(6.2832 * k / 8), height) for k in range(8)]
for j in range(len(rings) - 1):
    faces += [(j * 8 + k, j * 8 + (k + 1) % 8, (j + 1) * 8 + (k + 1) % 8, (j + 1) * 8 + k) for k in range(8)]
stand_in.from_pydata(points, [], faces)
grey = bpy.data.materials.new('Preview | stand-in grey')
grey.use_nodes = True
next(n for n in grey.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Base Color'].default_value = (.20, .22, .26, 1)
stand_in.materials.append(grey)
player = bpy.data.objects.new('Preview | player stand-in', stand_in)
scene.collection.objects.link(player)
player.hide_render = True


class Throw:
    """The preview flight of one attack clip: every attack has its own release point and launch angle, one range."""

    def __init__(self, clip):
        self.release_frame = 1 + round(clip['release_s'] * 60)
        self.release = V(clip['release_position_m'])
        self.angle = radians(clip['throw_angle_deg'])
        self.speed = sqrt(gravity * reach * reach / (2 * cos(self.angle)**2 * (reach * np.tan(self.angle) + self.release.z)))
        self.stand_in = V((self.release.x, self.release.y - STAND_IN_AHEAD, 0))
        self.contact = {target: self.meet(target) for target in ('floor', 'player')}
        self.apex = self.release.z + (self.speed * sin(self.angle))**2 / (2 * gravity)

    def arc(self, seconds):
        return self.release + V((0, -self.speed * cos(self.angle) * seconds,
                                 self.speed * sin(self.angle) * seconds - gravity * seconds**2 / 2))

    def meet(self, target):
        """Time and place of the first contact along the arc: the floor, or the stand-in's body."""
        seconds = 0.
        while seconds < 4:
            point = self.arc(seconds)
            if target == 'player' and point.y <= self.stand_in.y + .21 + BALL and point.z < 1.8:
                return seconds, point
            if point.z <= BALL:
                return seconds, V((point.x, point.y, BALL))
            seconds += 1 / 240
        return seconds, self.arc(seconds)


BURST_FRAMES = len(shot_clips['Fireball_Explode'])
THROWS = {name: Throw(clip) for name, clip in clips['clips'].items() if 'release_position_m' in clip}
for name, flight in THROWS.items():
    print('THROW %s: %.2f m/s at %.0f deg, top of the arc %.2f m; floor contact after %.2f s at %s; player contact after %.2f s at %s' % (
        name, flight.speed, degrees(flight.angle), flight.apex, flight.contact['floor'][0],
        tuple(round(x, 2) for x in flight.contact['floor'][1]), flight.contact['player'][0],
        tuple(round(x, 2) for x in flight.contact['player'][1])), flush=True)


def tail(name):
    """Frames to run on after an attack clip so its ball lands and bursts."""
    if name not in THROWS:
        return 0
    flight = THROWS[name]
    last = flight.release_frame + (max(c[0] for c in flight.contact.values()) * 60) + BURST_FRAMES + 6
    return max(0, int(last) - clips['clips'][name]['frames'])


def throw(frame, name, target='floor'):
    """Fly the projectile for an attack frame: hidden before the release, in flight, bursting, gone."""
    flight = THROWS.get(name)
    burst_light.data.energy = 0
    player.hide_render = not (flight and target == 'player')
    if not flight:
        for obj in shot_parts:
            obj.hide_render = True
        return
    player.location = flight.stand_in
    seconds = (frame - flight.release_frame) / 60
    hit_after, hit_at = flight.contact[target]
    visible = 0 <= seconds < hit_after + BURST_FRAMES / 60
    for obj in shot_parts:
        # the wave and the small fires belong to a floor: a hit on a body does not show them
        obj.hide_render = not visible or (target == 'player' and 'ground' in obj.name)
    if not visible:
        return
    if seconds < hit_after:
        pose_ = shot_clips['Fireball_Flight'][int(round(seconds * 60)) % (len(shot_clips['Fireball_Flight']) - 1)]
        shot.location = flight.arc(seconds)
        ball_light.location = shot.location
        ball_light.data.energy = 38
    else:
        index = min(BURST_FRAMES - 1, int(round((seconds - hit_after) * 60)))
        pose_ = shot_clips['Fireball_Explode'][index]
        shot.location = hit_at
        flash = max(pose_['Flash'][2])
        burst_light.location = hit_at + V((0, 0, .25))
        burst_light.data.energy = 520 * flash + 170 * max(pose_['Blaze'][2])     # the flash, then the fire burning on
    for name_, (location, rotation, scale) in pose_.items():
        bone = shot.pose.bones[name_]
        bone.location, bone.rotation_quaternion, bone.scale = location, rotation, scale
    bpy.context.view_layer.update()


def tree(objects, graph, keep=None):
    points, faces = [], []
    for obj in objects:
        shape = obj.evaluated_get(graph)
        offset = len(points)
        points += [shape.matrix_world @ v.co for v in shape.data.vertices]
        faces += [tuple(offset + i for i in f.vertices) for f in shape.data.polygons
                  if keep is None or all(owner[i].startswith(keep) for i in f.vertices)]
    return BVHTree.FromPolygons(points, faces), points


group = lambda prefix: [o for o in parts if o.name.startswith(prefix)]
measured = {}
for name, clip in ({} if RESUME else clips['clips']).items():
    if ONLY and not name.endswith(ONLY):
        continue
    action = use(name)
    frames = clip['frames']
    wide = name.endswith('Death')
    focus = (-.45, -.65, .95) if wide else ((-.05, -.35, 1.0) if name in THROWS else (-.05, -.10, 1.0))
    scale = 4.3 if wide else 2.7
    tiles = {}
    # The underhand swing happens on the free-hand side and behind the back: it is shown from there.
    views = (('three', (-.55, -1, .13)), ('side', (-1, -.02, .04)))
    if name.endswith('Underhand'):
        views = (('three', (.80, 1, .30)), ('side', (1, -.02, .04)), ('front', (-.60, -1, .20)))
    moments = clip.get('sheet_moments_s')
    for view, offset in views:
        tiles[view] = []
        look(offset, focus, scale, (330, 460))
        for k in range(8):
            frame = 1 + moments[k] * 60 if moments else 1 + (frames - 1 + min(tail(name), 60)) * k / 7
            at(min(frame, frames))
            throw(frame, name)
            scene.render.filepath = str(PROOF / 'tile.png')
            bpy.ops.render.render(write_still=True)
            tiles[view].append(pixels(PROOF / 'tile.png'))
    save(np.vstack([np.hstack(tiles[view]) for view in reversed([v for v, _ in views])]), PROOF / (name + '-Sheet.png'))
    # Floor and crossings, sampled every second frame (30 Hz).
    lowest, staff_low, counts = 9., 9., {'staff_or_brazier_in_body': 0, 'mantle_in_legs': 0, 'left_arm_in_brazier': 0,
                                         'mantle_in_staff_arm': 0, 'left_arm_in_body_or_cloth': 0}
    worst, where = {}, {}
    for frame in range(1, frames + 1, 2):
        graph = at(frame)
        skeleton, body_points = tree([body], graph)
        lowest = min(lowest, min(p.z for p in body_points))
        staff, staff_points = tree(group('Crozier') + group('Brazier | hanging'), graph)
        staff_low = min(staff_low, min(p.z for p in staff_points))
        legs, _ = tree([body], graph, ('UpperLeg', 'LowerLeg', 'Foot'))
        arm, _ = tree([body], graph, ('LowerArm_L', 'Hand_L', 'Index', 'Middle', 'Ring', 'Little', 'Thumb'))
        mantle, _ = tree(group('Mantle | torn'), graph)
        for face, _ in skeleton.overlap(staff):
            bone = owner[body.data.polygons[face].vertices[0]]
            where[bone] = where.get(bone, 0) + 1
        staff_arm, _ = tree([body], graph, ('LowerArm_R',))
        mitten, _ = tree(group('Mitten'), graph)
        trunk, _ = tree([body], graph, ('Chest', 'Spine', 'Hips', 'Head', 'Jaw', 'Neck', 'UpperLeg'))
        worn, _ = tree(group('Hood') + group('Apron') + group('Belt'), graph)
        hit = {'staff_or_brazier_in_body': len(staff.overlap(skeleton)), 'mantle_in_legs': len(mantle.overlap(legs)),
               'left_arm_in_brazier': len(staff.overlap(arm)),
               'mantle_in_staff_arm': len(mantle.overlap(staff_arm)) + len(mantle.overlap(mitten)),
               'left_arm_in_body_or_cloth': len(arm.overlap(trunk)) + len(arm.overlap(worn))}
        for key, value in hit.items():
            if value:
                counts[key] += 1
                if value > worst.get(key, (0, 0))[0]:
                    worst[key] = (value, frame)
    measured[name] = {'lowest_body_point_m': round(lowest, 4), 'lowest_staff_point_m': round(staff_low, 4),
                      'frames_checked': len(range(1, frames + 1, 2)), 'frames_with_crossings': counts, 'worst': worst, 'staff_meets_bones': where}
    print('CHECK', name, measured[name], flush=True)
if not RESUME and not ONLY:
    (PROOF / 'checks.json').write_text(json.dumps(measured, indent=2) + '\n', encoding='utf-8')
(PROOF / 'tile.png').unlink(missing_ok=True)

if VIDEO:
    # Seen from the side of the free hand; the attack is framed wide and side-on so the arc reads.
    cameras = {'EmberKeeper_Idle': ((-.70, -1, .13), (-.10, -.20, 1.00), 3.7),
               'EmberKeeper_Walk': ((-.70, -1, .13), (-.10, -.20, 1.00), 3.7),
               'EmberKeeper_Attack': ((1, -.50, .16), (0, -4.80, 1.45), 12.8),  # the 8 m throw, its burst on the floor and the wave of fire stay in frame
               'EmberKeeper_Death': ((-.70, -1, .20), (-.55, -.70, .90), 4.8)}
    cameras['EmberKeeper_AttackUnderhand'] = cameras['EmberKeeper_Attack']
    order = [('EmberKeeper_Idle', 1), ('EmberKeeper_Walk', 3), ('EmberKeeper_Attack', 2), ('EmberKeeper_AttackUnderhand', 2), ('EmberKeeper_Idle', 1),
             ('EmberKeeper_Death', 1)]
    shot_index = 0
    stills = PROOF / 'video-frames'
    stills.mkdir(exist_ok=True)
    for name, repeats in order:
        action = use(name)
        frames = clips['clips'][name]['frames']
        look(*cameras[name], (1280, 720))
        for turn in range(repeats):
            # 30 frames a second; the attack runs on until the ball has burst. The first throw meets the floor, the second a player.
            target = 'player' if turn else 'floor'
            for frame in range(1, frames + tail(name), 2):
                if not (RESUME and (stills / ('%05d.png' % shot_index)).exists()):
                    at(min(frame, frames))
                    throw(frame, name, target)
                    scene.render.filepath = str(stills / ('%05d.png' % shot_index))
                    bpy.ops.render.render(write_still=True)
                shot_index += 1
        if name.endswith('Death'):
            for _ in range(20):                               # hold the last pose
                scene.render.filepath = str(stills / ('%05d.png' % shot_index))
                bpy.ops.render.render(write_still=True)
                shot_index += 1
    print('VIDEO_FRAMES', shot_index, flush=True)
