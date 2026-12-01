"""Surface checks for the Temple Widow clips (run in the open Blender after bake_all).

Blade points beyond the grip vs the body BVH, every frame; lowest body vertex per clip.
Returns a dict per clip. Thresholds: blade-to-bone surface < 1.0 cm counts as a hit.
"""
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree


def check(actions, step=1):
    import motionkit
    rig = bpy.data.objects['Skeleton_v4']
    body = bpy.data.objects['AnatomicalSkeleton']
    weapons = ('TW_HookDagger', 'TW_LeafDagger')
    out = {}
    for clip, act in actions.items():
        motionkit.set_action(rig, act, 1)
        low, low_f, hits, cloth_hits = 9.0, 0, [], []
        for f in range(1, int(act.frame_range[1]) + 1, step):
            bpy.context.scene.frame_set(f)
            dg = bpy.context.evaluated_depsgraph_get()
            ev = body.evaluated_get(dg)
            me = ev.to_mesh()
            co = np.empty(len(me.vertices) * 3, dtype=np.float32)
            me.vertices.foreach_get('co', co)
            z = (co.reshape(-1, 3) @ np.array(body.matrix_world)[:3, :3].T)[:, 2] + body.matrix_world.translation.z
            if z.min() < low:
                low, low_f = float(z.min()), f
            ev.to_mesh_clear()
            bvh = BVHTree.FromObject(body, dg)
            cloth = [BVHTree.FromObject(bpy.data.objects[n], dg) for n in ('TW_Hood', 'TW_Cape', 'TW_Pants')
                     if n in bpy.data.objects]
            for name in weapons:
                ob = bpy.data.objects[name]
                wev = ob.evaluated_get(dg)
                wme = wev.to_mesh()
                ids = list(ob['blade_check_ids'])
                pts = [ob.matrix_world @ wme.vertices[i].co for i in ids]
                # also 1 cm steps along consecutive blade vertices
                dense = []
                for a, b in zip(pts, pts[1:]):
                    n = max(1, int((b - a).length / 0.01))
                    dense += [a.lerp(b, k / n) for k in range(n)]
                d = min(bvh.find_nearest(p)[3] for p in dense + pts)
                if d < 0.010:
                    hits.append((f, name[3:7], round(d, 4)))
                for tree, cname in zip(cloth, ('hood', 'cape', 'pants')):
                    dc = min(tree.find_nearest(p)[3] for p in dense + pts)
                    if dc < 0.005:
                        cloth_hits.append((f, name[3:7], cname))
                wev.to_mesh_clear()
        out[clip] = dict(frames=int(act.frame_range[1]), lowest=round(low, 3), lowest_frame=low_f,
                         n_hits=len(hits), hits=hits[:10], n_cloth=len(cloth_hits), cloth=cloth_hits[:12])
    return out
