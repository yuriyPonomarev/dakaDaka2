"""Builds the low-poly Warrior and Archer over the player rig at rest.

Run from the checkout root (headless):
  blender.exe -b --factory-startup --python-exit-code 9 --python Tools/Art/LowPolyPlayers/build.py [-- body|norender|nocheck]
Writes SourceArt/Original/LowPolyPlayers/{Warrior,Archer}.blend, {Warrior,Archer}_parts.json and review/*.png.
Marker lines in the log start with "LP ".
"""
import json
import math
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import bpy
from mathutils import Vector

import rig as rigmod
import body as bodymod
import pose as posemod
import scene as scn

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = rigmod.SRC
REVIEW = OUT / "review"
REVIEW.mkdir(parents=True, exist_ok=True)
TMP = Path(tempfile.gettempdir()) / "lowpoly_players"
TMP.mkdir(exist_ok=True)


def log(*a):
    print("LP", *a, flush=True)


def stage(R, parts, name):
    scn.clear()
    scene = bpy.context.scene
    coll = bpy.data.collections.new(name)
    scene.collection.children.link(coll)
    arm = scn.make_armature(R, coll)
    objs = {p.name: scn.to_object(p, coll, arm) for p in parts}
    return scene, arm, objs


def render_set(R, B, scene, arm, prefix, poses, fists=True, size=(560, 900)):
    cam, piv = scn.studio(scene)
    mid = Vector((0, 0.03, 0.92))
    views = (("front", 0), ("side", 90), ("back", 180), ("threequarter", -35))
    scn.apply_pose(arm, R, None)
    tiles = []
    for vn, az in views:
        p = TMP / ("%s_rest_%s.png" % (prefix, vn))
        scn.shot(scene, cam, piv, p, az, mid, 1.95, size)
        tiles.append(p)
    scn.sheet(tiles, REVIEW / ("%s_rest.png" % prefix))
    for P in poses:
        scn.apply_pose(arm, R, P)
        tiles = []
        for vn, az in (("front", 0), ("side", 90), ("threequarter", -35), ("back", 180)):
            p = TMP / ("%s_%s_%s.png" % (prefix, P.name, vn))
            wide = P.name == "lunge"
            scn.shot(scene, cam, piv, p, az, mid + Vector((0, -0.12 if wide else 0.1, 0.05)), 2.5 if wide else 2.15, (760, 780) if wide else size)
            tiles.append(p)
        scn.sheet(tiles, REVIEW / ("%s_pose_%s.png" % (prefix, P.name)))
    if fists:
        P = posemod.fist(posemod.Pose(R, "fist"), B)
        scn.apply_pose(arm, R, P)
        tiles = []
        for sfx, sx in ((".L", -1), (".R", 1)):
            hand = R.pos["wrist" + sfx] + Vector((sx * 0.035, 0.06, -0.045))
            for vn, az, el in (("out", -sx * 100, 10), ("in", sx * 60, -5), ("top", -sx * 20, 55)):
                p = TMP / ("%s_fist%s_%s.png" % (prefix, sfx, vn))
                scn.shot(scene, cam, piv, p, az, hand, 0.30, (520, 520), elev=el)
                tiles.append(p)
        scn.sheet(tiles, REVIEW / ("%s_fists.png" % prefix), rows=2)
        P0 = posemod.Pose(R, "open")
        scn.apply_pose(arm, R, P0)
        tiles = []
        for sfx, sx in ((".L", -1), (".R", 1)):
            hand = R.pos["wrist" + sfx] + Vector((sx * 0.04, 0.08, -0.05))
            for vn, az, el in (("out", -sx * 100, 10), ("in", sx * 60, -5)):
                p = TMP / ("%s_open%s_%s.png" % (prefix, sfx, vn))
                scn.shot(scene, cam, piv, p, az, hand, 0.34, (520, 520), elev=el)
                tiles.append(p)
        scn.sheet(tiles, REVIEW / ("%s_hands_open.png" % prefix), rows=1)
    scn.apply_pose(arm, R, None)


def main():
    R = rigmod.Rig()
    agree, out = R.round_trip_check()
    log("round trip: reference normals agree with swapped winding %.4f, torso faces outward %.4f" % (agree, out))
    if agree < 0.99 or out < 0.99:
        raise RuntimeError("axis swap / winding round trip failed")
    B = bodymod.build(R, log)
    poses = [posemod.guard(R, B), posemod.lunge(R, B), posemod.cross(R, B), posemod.bowdraw(R, B), posemod.reload(R, B)]
    log("pose angles: bow draw elbow R %.0f, elbow L %.0f" % (posemod.angle_between(poses[3], "upperarm01.R", "lowerarm01.R", "wrist.R"),
        posemod.angle_between(poses[3], "upperarm01.L", "lowerarm01.L", "wrist.L")))
    log("pose angles: guard elbow L %.0f, lunge knee L %.0f / R %.0f, cross elbow R %.0f / L %.0f" % (
        posemod.angle_between(poses[0], "upperarm01.L", "lowerarm01.L", "wrist.L"),
        posemod.angle_between(poses[1], "upperleg01.L", "lowerleg01.L", "foot.L"),
        posemod.angle_between(poses[1], "upperleg01.R", "lowerleg01.R", "foot.R"),
        posemod.angle_between(poses[2], "upperarm01.R", "lowerarm01.R", "wrist.R"),
        posemod.angle_between(poses[2], "upperarm01.L", "lowerarm01.L", "wrist.L")))
    if "body" in ARGS:
        phys = "muscular" if "muscular" in ARGS else "lean"
        if phys != "lean":
            B = bodymod.build(R, log, phys)
        scene, arm, objs = stage(R, [B.mesh], "Body")
        render_set(R, B, scene, arm, "Body" if phys == "lean" else "Body_" + phys, poses)
        return
    import outfits
    outfits.build_all(R, B, poses, ARGS, log, stage, render_set, OUT, REVIEW)


main()
