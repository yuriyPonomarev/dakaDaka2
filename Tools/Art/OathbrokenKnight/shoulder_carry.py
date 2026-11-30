"""Carry the weapon and both arms in the opening local pose of the one-handed combo."""
import bpy


def apply_shoulder_carry(rig, walk, attack_library):
    with bpy.data.libraries.load(str(attack_library), link=False) as (_, loaded):
        loaded.actions = ['One Hand | Vertical to Horizontal']
    attack = loaded.actions[0]
    try:
        branches = [rig.pose.bones['Shoulder_' + side] for side in 'RL']
        arm_bones = [bone for shoulder in branches for bone in [shoulder, *shoulder.children_recursive]]
        assert 'SwordSocket' in {bone.name for bone in arm_bones}
        paths = tuple(bone.path_from_id() for bone in arm_bones)
        source = attack.layers[0].strips[0].channelbag(attack.slots[0])
        target = walk.layers[0].strips[0].channelbag(walk.slots[0])
        for channel in source.fcurves:
            if not channel.data_path.startswith(paths):
                continue
            curve = target.fcurves.find(channel.data_path, index=channel.array_index)
            assert curve is not None, channel.data_path
            value = channel.evaluate(attack.frame_range.x)
            for point in curve.keyframe_points:
                point.co.y = value
                point.interpolation = 'LINEAR'
            curve.update()
    finally:
        bpy.data.actions.remove(attack)

