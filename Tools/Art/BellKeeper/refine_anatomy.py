"""Shape the bare review mesh in rest space before the Bell Keeper is posed."""
import math
from collections import Counter

import bmesh
import numpy as np
from mathutils import Vector


def islands(bm):
    unseen = set(bm.verts)
    while unseen:
        pending = [unseen.pop()]
        component = []
        while pending:
            vertex = pending.pop()
            component.append(vertex)
            for edge in vertex.link_edges:
                other = edge.other_vert(vertex)
                if other in unseen:
                    unseen.remove(other)
                    pending.append(other)
        yield component


def extremity(point, group, rig, revision=2):
    """Shared transform for a hand or foot and its articulation points."""
    original = point.copy()
    side = group[-1]
    if group.startswith(("Foot", "Toes")):
        ankle = rig.data.bones["Foot_" + side].head_local
        forward = Vector((.38 if side == "L" else -.38, -.925, 0)).normalized()
        across = Vector((-forward.y, forward.x, 0))
        offset = point - ankle
        point += forward * (.10 * offset.dot(forward)) + across * (.27 * offset.dot(across))
        point.z += .30 * max(0, min(point.z, .085) - .005)
    elif group.startswith(("Hand", "Thumb", "Index", "Middle", "Ring", "Little")):
        wrist = rig.data.bones["Hand_" + side].head_local
        direction = (rig.data.bones["Hand_" + side].tail_local - wrist).normalized()
        offset = point - wrist
        along = direction * offset.dot(direction)
        point += .08 * along + .20 * (offset - along)
    elif group in ("Head", "Jaw"):
        point.z -= .18 * max(0, 1.80 - point.z)
        if group == "Jaw":
            chin = max(0, min(1, (-point.y - .022) / .07))
            depth = max(0, min(1, (1.746 - point.z) / .078))
            point.z -= .018 * chin * depth
            point.y -= .014 * chin
            point.x *= 1 + .17 * depth
    if revision == 3:
        if group == "Jaw":
            point[:] = original.lerp(point, .5)
        elif group == "Head":
            # Blend the upper bite into the shorter jaw while retaining the vault.
            bite = max(0, min(1, (1.78-original.z)/.065))
            point[:] = point.lerp(original, .5*bite)
        if group in ("Jaw", "Head"):
            point.z -= .012
        elif group == "Neck":
            point.z -= .012*max(0,min(1,(original.z-1.60)/.11))
    return point


def thicken(verts, amount):
    # Expand the cross-section of the individual bone around its own long axis.
    coords = np.array([v.co[:] for v in verts])
    center = coords.mean(axis=0)
    rel = coords - center
    _, axes = np.linalg.eigh(rel.T @ rel)
    axis = axes[:, -1]
    perp = rel - np.outer(rel @ axis, axis)
    for v, delta in zip(verts, perp * amount):
        v.co += Vector(delta)


def add_ribs(bm, chest_group, bone_uv, revision):
    weights = bm.verts.layers.deform.active
    uv = bm.loops.layers.uv.active
    widths = (.098,.128,.147,.143,.125)
    depths = (0,.016,.027,.034,.037)
    if revision == 3:
        widths = (.095,.120,.139,.151,.150,.139,.117)
        depths = (0,.013,.024,.033,.037,.035,.028)
    for index, width in enumerate(widths):
        row = index*.94 if revision == 3 else index
        # Trace from vertebral joint around the flank, then up to the sternum.
        depth = depths[index]
        path = [
            (.022, .050, 1.598-.032*row), (.55*width, .065, 1.594-.035*row),
            (.90*width, .037, 1.576-.039*row), (width, -.011, 1.558-.043*row),
            (.94*width, -.052-depth*.45, 1.547-.046*row),
            (.66*width, -.079-depth, 1.546-.045*row),
            (.34*width, -.087-depth, 1.551-.035*row),
            (.010, -.091-depth, 1.552-.026*row),
        ]
        if revision == 3 and index >= 5:
            # Bring the lower costal tips onto the preceding arch, below the sternum.
            tip_x = .026 if index == 5 else .043
            path[-1] = (tip_x, -.12, 1.415 if index == 5 else 1.379)
        thickness = .010 + row*.00045 if revision == 3 else .013 + row*.0011
        for side in (-1,1):
            drop = (0,.33,.62,.93,1,1,.70,.45)
            pts = [Vector((side*x,y,z-.009*row*d)) for (x,y,z),d in zip(path,drop)]
            # Round the turns around the flank while retaining planar low-poly facets.
            refined = [pts[0]]
            for a,b in zip(pts,pts[1:]):
                refined.extend((a.lerp(b,.28),a.lerp(b,.72)))
            pts = refined + [pts[-1]]
            rings = []
            for i, point in enumerate(pts):
                tangent = (pts[min(i+1,len(pts)-1)] - pts[max(i-1,0)]).normalized()
                radial = tangent.cross(Vector((0,0,1))).normalized()
                up = radial.cross(tangent).normalized()
                taper = .59 + .45 * math.sin(math.pi*i/(len(pts)-1))**.7
                ring = []
                for j in range(6):
                    angle = j * math.tau/6 + math.pi/6
                    v = bm.verts.new(point + taper * (
                        radial * (.0085*math.cos(angle)) +
                        up * (thickness*math.sin(angle))))
                    v[weights][chest_group] = 1
                    ring.append(v)
                rings.append(ring)
            faces = [bm.faces.new(rings[0][::-1]), bm.faces.new(rings[-1])]
            for a,b in zip(rings,rings[1:]):
                for j in range(6):
                    faces.append(bm.faces.new((a[j],a[(j+1)%6],b[(j+1)%6],b[j])))
            bmesh.ops.recalc_face_normals(bm,faces=faces)
            # Use the original bone region of the atlas; keep an unfolded strip per arc.
            if uv:
                for j, face in enumerate(faces):
                    u=(max(0,j-2)//6)/(len(pts)-1)
                    v=(max(0,j-2)%6)/6
                    for loop,(du,dv) in zip(face.loops,((0,0),(0,1),(1,1),(1,0),(0,.5),(1,.5))):
                        loop[uv].uv=(bone_uv.x+.012*(u+du/(len(pts)-1)),bone_uv.y+.012*(v+dv/6))


def apply(body, rig, revision=2):
    bm = bmesh.new()
    bm.from_mesh(body.data)
    source_uv = body.data.uv_layers.active
    chest = body.vertex_groups["Chest"].index
    groups = [body.vertex_groups[max(v.groups,key=lambda g:g.weight).group].name for v in body.data.vertices]
    patellae = set()
    remove = []
    bone_uv = None
    for verts in islands(bm):
        group = Counter(groups[v.index] for v in verts).most_common(1)[0][0]
        lo = tuple(min(v.co[i] for v in verts) for i in range(3))
        hi = tuple(max(v.co[i] for v in verts) for i in range(3))
        lateral = lo[0] > .002 or hi[0] < -.002
        outer = max(hi[0],-lo[0])
        if group == "Chest" and lateral and (outer > .046 or (hi[1] < -.045 and outer > .026)):
            if bone_uv is None and len(verts)>85:
                loop=verts[0].link_loops[0]
                bone_uv=loop[bm.loops.layers.uv.active].uv.copy()
            remove.extend(verts)
            continue
        if revision == 3 and group.startswith("LowerLeg"):
            # The patella is the separate, anterior island at the knee pivot.
            knee_z = rig.data.bones[group].head_local.z
            if lo[2] > knee_z-.04 and hi[2] < knee_z+.04 and hi[1] < -.012:
                center = (Vector(lo)+Vector(hi))*.5
                for v in verts:
                    d = v.co-center
                    v.co = center+Vector((1.72*d.x, 1.48*d.y-.004, 1.62*d.z))
                patellae.add(group)
        if group.startswith(("UpperArm","LowerArm")):
            thicken(verts, .46 if group.startswith("LowerArm") else .35)
        if group.startswith(("Hand","Thumb","Index","Middle","Ring","Little","Foot","Toes")):
            thicken(verts, .28 if "Foot" not in group else .16)
        for v in verts:
            if group == "Neck":
                extremity(v.co, group, rig, revision)
                v.co.x *= .84
                v.co.y = .015 + (v.co.y - .015)*.89
            elif group == "Chest" and hi[1] < -.045:
                v.co.z = 1.56 + .84*(v.co.z-1.56)
            else:
                extremity(v.co, group, rig, revision)
    assert remove and source_uv and bone_uv is not None
    bmesh.ops.delete(bm,geom=remove,context="VERTS")
    assert revision != 3 or patellae == {"LowerLeg_L", "LowerLeg_R"}
    add_ribs(bm,chest,bone_uv,revision)
    bm.to_mesh(body.data)
    bm.free()
    body.data.update()

