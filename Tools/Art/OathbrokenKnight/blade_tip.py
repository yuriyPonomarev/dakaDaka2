"""Extend the greatsword tip while keeping the presentation grip above the floor."""

from math import isclose, sqrt

import bpy
from mathutils import Vector


def ring_center(mesh, first):
    return sum((mesh.vertices[i].co for i in range(first, first + 8)), Vector()) / 8


def ground_height(obj):
    evaluated = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    return min((evaluated.matrix_world @ vertex.co).z for vertex in evaluated.data.vertices)


def raise_wrist(rig, side, translation):
    arm, forearm, hand = (rig.pose.bones[name + '_' + side] for name in ('UpperArm', 'LowerArm', 'Hand'))
    arm_pose, forearm_pose, hand_pose = (bone.matrix.copy() for bone in (arm, forearm, hand))
    shoulder, elbow, wrist = (m.translation for m in (arm_pose, forearm_pose, hand_pose))
    goal = wrist + translation
    ray = goal - shoulder
    first, second = (elbow - shoulder).length, (wrist - elbow).length
    reach = ray.length
    if not abs(first - second) < reach < first + second:
        raise ValueError(f'The {side} arm cannot reach the raised grip')
    axis = ray.normalized()
    bend = elbow - shoulder
    pole = (bend - axis * bend.dot(axis)).normalized()
    along = (first * first - second * second + reach * reach) / (2 * reach)
    hinge = shoulder + axis * along + pole * sqrt(first * first - along * along)
    for bone, pose, start, before, after in (
            (arm, arm_pose, shoulder, elbow - shoulder, hinge - shoulder),
            (forearm, forearm_pose, hinge, wrist - elbow, goal - hinge)):
        matrix = before.rotation_difference(after).to_matrix().to_4x4() @ pose
        matrix.translation = start
        bone.matrix = matrix
        bpy.context.view_layer.update()
    hand_pose.translation = goal
    hand.matrix = hand_pose
    bpy.context.view_layer.update()
    if (hand.head - goal).length > .0001:
        raise ValueError(f'The {side} wrist missed its grip target')


def extend_blade_tip(rig):
    obj = bpy.data.objects['Greatsword | ridged double-edged blade']
    mesh = obj.data
    if len(mesh.vertices) != 48:
        raise ValueError('The original six eight-vertex blade rings are required')
    root, taper, tip = (ring_center(mesh, index) for index in (0, 32, 40))
    segment = tip - taper
    old_length = segment.length
    if isclose(old_length, .2625, abs_tol=.0001):
        return None
    if not isclose(old_length, .175, abs_tol=.0001):
        raise ValueError(f'Unexpected point length: {old_length:.6f} m')
    old_height = ground_height(obj)
    for i in range(40, 48):
        mesh.vertices[i].co += segment * .5
    mesh.update()
    bpy.context.view_layer.update()

    # Translate both fists by the same amount and keep their original
    # rotations. The sword is already skinned rigidly to the right fist.
    lift = old_height - ground_height(obj)
    displacement = rig.matrix_world.to_3x3().inverted() @ Vector((0, 0, lift))
    for side in 'RL':
        raise_wrist(rig, side, displacement)
    apex = ring_center(mesh, 40)
    return {
        'tip_before_m': old_length, 'tip_after_m': (apex - taper).length,
        'blade_before_m': (tip - root).length, 'blade_after_m': (apex - root).length,
        'grip_lift_m': lift, 'ground_clearance_m': ground_height(obj),
    }
