"""Audit the animated four-finger wrap against the evaluated production meshes."""
from math import asin, degrees
from pathlib import Path
import sys
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from original_motion import OUT, TAKES, set_action
import json

fbx = '--fbx' in sys.argv
if fbx:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 60
    bpy.ops.import_scene.fbx(filepath=str(OUT.with_suffix('.fbx')), use_image_search=False)
else:
    bpy.ops.wm.open_mainfile(filepath=str(OUT.with_suffix('.blend')), use_scripts=False)
sc = bpy.context.scene
rig = next(o for o in sc.objects if o.type == 'ARMATURE')
leather = sc.objects['Sword | tapered leather grip']
socket = sc.objects['SwordSocket']
body = sc.objects['AnatomicalSkeleton']
digits = ('Index', 'Middle', 'Ring', 'Little')
def group(v):
    return body.vertex_groups[max(v.groups, key=lambda g: g.weight).group].name if v.groups else ''
regions = [group(v) for v in body.data.vertices]
ids = {d: [i for i,n in enumerate(regions) if n.startswith(d) and n.endswith('_R')] for d in digits}
skin_faces = {}
for d, indices in ids.items():
    remap = {v:i for i,v in enumerate(indices)}
    skin_faces[d] = [[remap[v] for v in p.vertices] for p in body.data.polygons if all(v in remap for v in p.vertices)]
grip_faces = [p.vertices[:] for p in leather.data.polygons]
graph = bpy.context.evaluated_depsgraph_get()
raw = np.empty(3*len(body.data.vertices), np.float32)
report = {}
for name in TAKES:
    action = next(a for a in bpy.data.actions if a.name.split('|')[-1] == name)
    set_action(rig, action)
    start, end = action.frame_range
    max_error = 0.
    min_wrap = {d:360. for d in digits}
    gaps, drift, reference = {}, {}, {}
    samples = np.linspace(start, end, round(2*(end-start))+1)
    for k, f in enumerate(samples):
        sc.frame_set(int(f), subframe=float(f-int(f)))
        inverse = socket.matrix_world.inverted()
        grip = np.array([inverse @ leather.matrix_world @ v.co for v in leather.data.vertices])
        # Average unique vertices from the two actual leather end rings, including after FBX triangulation.
        z = grip[:,2]
        ends = [np.unique(np.round(grip[np.abs(z-h)<.00001], 6), axis=0).mean(axis=0) for h in (min(z), max(z))]
        shaft = ends[1] - ends[0]
        shaft /= np.linalg.norm(shaft)
        mat = inverse @ rig.matrix_world
        def joint(n):
            return np.array(mat @ rig.pose.bones[n+'_R'].head)
        palm = joint('Middle1') - joint('Hand')
        max_error = max(max_error, degrees(asin(abs(float(shaft @ palm))/np.linalg.norm(palm))))
        ev = body.evaluated_get(graph)
        ev.data.vertices.foreach_get('co', raw)
        m = np.array(inverse @ ev.matrix_world)
        xyz = raw.reshape(-1,3) @ m[:3,:3].T + m[:3,3]
        if k == 0:
            grip_tree = BVHTree.FromPolygons(grip.tolist(), grip_faces)
        prior_z = max(z)
        for d in digits:
            points = np.array([joint(d+str(i)) for i in (1,2,3)]+[mat @ rig.pose.bones[d+'3_R'].tail])
            theta = np.unwrap(np.arctan2(points[:,1], points[:,0]))
            wrap = degrees(theta[-1]-theta[0])
            assert wrap > 90 and points[0,:2] @ points[-1,:2] < 0, (name,f,d,wrap)
            assert min(z) < points[-1,2] < prior_z, (name,f,d,points[-1,2])
            prior_z = points[-1,2]
            min_wrap[d] = min(min_wrap[d], wrap)
            skin = xyz[ids[d]]
            if k == 0:
                reference[d] = skin.copy()
                tree = BVHTree.FromPolygons(skin.tolist(), skin_faces[d])
                assert not tree.overlap(grip_tree), (name,d,'intersections')
                gaps[d] = 1000*min(min(tree.find_nearest(v)[3] for v in grip), min(grip_tree.find_nearest(v)[3] for v in skin))
                drift[d] = 0.
            drift[d] = max(drift[d], float(1000*np.linalg.norm(skin-reference[d], axis=1).max()))
    report[name] = dict(samples=len(samples), maximum_angle_error_degrees=max_error, minimum_wrap_degrees=min_wrap,
                        baseline_surface_gap_mm=gaps, max_digit_drift_in_grip_mm=drift)
    print(name, max_error, gaps, drift, flush=True)
    assert max_error < .01 and max(gaps.values()) < 1 and max(drift.values()) < .02, name
dest = Path.cwd()/'Logs/acceptance/crypt-warden-grip90'
(dest/('grip-fbx.json' if fbx else 'grip-blend.json')).write_text(json.dumps(report,indent=2))
