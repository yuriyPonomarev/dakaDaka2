"""Live-session entry point (MCP execute_blender_code): rebuild gear, load the motion module.

    exec(open(r"<root>/Tools/Art/TempleWidowMCP/run_live.py").read()); G['anim']['pose_at']('Guard', 0)
"""
import math
import bpy
from mathutils import Quaternion

TW_ROOT = r"C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff/Tools/Art/TempleWidowMCP/"
G = {'gear': {}, 'anim': {}}


def _fist():
    rig = bpy.data.objects['Skeleton_v4']
    for side in 'LR':
        for f in ('Index', 'Middle', 'Ring', 'Little'):
            for i, a in ((1, 70), (2, 80), (3, 55)):
                rig.pose.bones[f'{f}{i}_{side}'].rotation_quaternion = Quaternion((1, 0, 0), math.radians(a))
        rig.pose.bones[f'Thumb1_{side}'].rotation_quaternion = Quaternion((0, 0, 1), math.radians(-25 if side == 'L' else 25))
        rig.pose.bones[f'Thumb2_{side}'].rotation_quaternion = Quaternion((1, 0, 0), math.radians(35))


def rebuild_gear():
    rig = bpy.data.objects['Skeleton_v4']
    if rig.animation_data:
        rig.animation_data.action = None
    for pb in rig.pose.bones:
        pb.rotation_mode = 'QUATERNION'
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)
    exec(open(TW_ROOT + "gear.py", encoding='utf-8').read(), G['gear'])
    return G['gear']['build'](_fist)


def load_anim():
    exec(open(TW_ROOT + "anim.py", encoding='utf-8').read(), G['anim'])
    return G['anim']
