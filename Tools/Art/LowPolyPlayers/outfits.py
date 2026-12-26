"""Warrior and Archer garments over the low-poly body, the contact check, the exchange files and the renders.

Soft garments are shells of the body's own faces (lpmesh.shell): same topology, same triangulation, the weights
of the layer under them, so they stay parallel to it in every pose. Hard pieces are shells or lofts weighted
100 % to one bone (pauldrons: one fixed upper-arm / clavicle mix).
"""
import json
import math
import random

import bpy
from mathutils import Vector

import pose as posemod
import rig as rigmod
import scene as scn
from body import CI, AI, LI, NC, cdir
from lpmesh import Mesh, Stack, shell, loft, box, jitter, dominant, mean_weights, fit_clear, picked_verts, mirrored, METAL, CLOTH, SKIN

STEEL = (0.29, 0.31, 0.33)
MAIL = (0.115, 0.122, 0.132)
LEATHER = (0.24, 0.17, 0.105)
LINEN = (0.16, 0.17, 0.145)
BLACK = (0.045, 0.037, 0.03)
BRASS = (0.30, 0.22, 0.11)
OXBLOOD = (0.16, 0.055, 0.04)
WOOL = (0.15, 0.132, 0.11)
QUILT = (0.105, 0.10, 0.092)
WOOD = (0.27, 0.19, 0.11)
FEATHER = (0.40, 0.38, 0.33)
SLIT = (0.012, 0.012, 0.014)

SIDES = (".L", ".R")
PIECES = False       # debug: report contacts per piece instead of per part
PHYSIQUE = {"Warrior": "muscular", "Archer": "lean"}      # owner, 6 Dec 2026: the Warrior more muscular


def mul(c, k):
    return (c[0] * k, c[1] * k, c[2] * k)


def core(i0, i1, cols=None):
    a, b = CI[i0], (CI[i1] if isinstance(i1, str) else i1)
    return lambda t: bool(t) and t[0] == "core" and a <= t[1] < b and (cols is None or t[2] in cols)


def limb(kind, rows, cols=None, sfx=None):
    rows = set(rows)
    return lambda t: bool(t) and t[0] == kind and t[2] in rows and (cols is None or t[3] in cols) and (sfx is None or t[1] == sfx)


def fingers(sfx=None):
    return lambda t: bool(t) and t[0] == "finger" and (sfx is None or t[1] == sfx)


def foot(sfx=None):
    return lambda t: bool(t) and t[0] == "foot" and (sfx is None or t[1] == sfx)


def either(*picks):
    return lambda t: any(p(t) for p in picks)


def mcols(cols):
    """Left-side columns plus their mirror columns."""
    return set(cols) | {(NC - k - 1) % NC for k in cols}


def underarm(K, vi):
    """Armpit vertices: the underside of the shoulder ring and of the ring below it. Cloth lies thin there."""
    t = K.tag(vi)
    if t[0] == "arm":
        return t[2] == 1 and t[3] in (0, 1, 2)
    return t[0] == "core" and t[1] == CI["armpit"] and t[2] in (2, 3, 4, 8, 9, 10)


def kneeback(K, vi):
    """Back of the knee and the top of the inner thigh: hose lies thin where the leg folds."""
    t = K.tag(vi)
    if t[0] == "crotch":
        return True
    return t[0] == "leg" and ((LI["kneehi"] <= t[2] <= LI["kneelo"] and t[3] in (4, 5, 6)) or (t[2] in (1, 2) and t[3] == 7))


def leg_gap(K, vi):
    """Hose and trousers: 5 mm, more in the crotch, where the offset directions close up."""
    t = K.tag(vi)
    if t[0] == "crotch" or (t[0] == "leg" and t[2] in (0, 1) and t[3] in (6, 7, 0)) or (t[0] == "core" and t[1] == 0):
        return 0.008
    return 0.004 if kneeback(K, vi) else 0.005


class Kit:
    def __init__(self, R, B, name):
        self.R, self.B, self.body = R, B, B.mesh
        self.N = self.body.offset_dirs()
        self.stack = Stack(self.body)
        self.rng = random.Random(sum(ord(c) for c in name))
        self.parts = []

    def shell(self, name, pick, gap, col, kind=CLOTH, weight=None, **kw):
        return shell(self.body, name, pick, gap, col, kind, weight, self.stack, normals=self.N, rng=self.rng, **kw)

    def rigid(self, pick):
        return {dominant(self.body, picked_verts(self.body, pick)): 1.0}

    def piece(self, pick):
        return mean_weights(self.body, picked_verts(self.body, pick))

    def dressed_tree(self, extra=()):
        m = Mesh("dressed").add(self.body)
        for x in list(self.parts) + list(extra):
            m.add(x)
        return m.bvh()

    def tag(self, vi):
        return self.body.vtag[vi]

    def part(self, name, *meshes):
        m = Mesh(name)
        for x in meshes:
            m.add(x)
            x.name = name + "/" + x.name
        self.parts.append(m)
        self.pieces = getattr(self, "pieces", []) + list(meshes)
        return m


def glove_shells(K, sfx, col, cuff_rows, cuff_gap):
    pick = either(limb("arm", list(cuff_rows) + [AI["wrist"], AI["palm1"], AI["knuckle"], AI["palmend"]], sfx=sfx), fingers(sfx))

    def gap(vi):
        t = K.tag(vi)
        if t[0] == "finger":
            return 0.003
        return cuff_gap if t[2] <= AI["fore2"] else 0.0032

    return K.shell("glove" + sfx, pick, gap, col, CLOTH, amount=0.10)


def boot_shell(K, sfx, col, top_row, top_gap, gap_bare=0.008):
    rows = list(range(LI[top_row], len(LI)))

    def gap(vi):
        t = K.tag(vi)
        if t[0] == "leg" and t[2] == LI[top_row]:
            return top_gap
        return 0.004 if K.stack.height(vi) > 0 else gap_bare

    m = K.shell("boot" + sfx, either(foot(sfx), limb("leg", rows, sfx=sfx)), gap, lambda t: mul(col, 0.7) if t[0] == "foot" and t[3] == 0 else col, CLOTH, amount=0.10)
    for v in m.verts:
        v.z = max(v.z, -0.002)        # the sole stays on the ground the rig stands on
    return m


def belt_parts(K, col, buckle=True):
    pick = core("beltlo", "belthi")
    band = K.shell("belt", pick, 0.004, col, CLOTH, amount=0.10)
    bone = None
    out = [band]
    # the buckle sits on the front column
    ids = [i for i, t in enumerate(band.vtag) if t and t[0] == "core" and t[2] == 0]
    c = sum((band.verts[i] for i in ids[:2]), Vector((0, 0, 0))) / 2
    w = band.wts[ids[0]]
    b = Mesh("buckle")
    box(b, c + Vector((0, 0.005, 0)), ((1, 0, 0), (0, 0, 1), (0, 1, 0)), (0.023, 0.019, 0.005), BRASS, METAL, w, K.rng, tag=("buckle",))
    out.append(b)
    return out, band


# ---------------------------------------------------------------------------------------------------- checks and output

def weights_summary(m):
    bones = sorted({k for w in m.wts for k in w})
    mx = max(len(w) for w in m.wts)
    bad = sum(1 for w in m.wts if abs(sum(w.values()) - 1) > 1e-4)
    one = sum(1 for w in m.wts if len(w) == 1)
    return "%d bones, max %d influences, %d%% single-bone vertices, %d not normalised" % (len(bones), mx, round(100 * one / len(m.wts)), bad)


def ring_area(pts):
    n = Vector((0, 0, 0))
    for i in range(len(pts)):
        n += pts[i].cross(pts[(i + 1) % len(pts)])
    c = sum(pts, Vector((0, 0, 0))) / len(pts)
    a = Vector((0, 0, 0))
    for i in range(len(pts)):
        a += (pts[i] - c).cross(pts[(i + 1) % len(pts)] - c)
    return a.length / 2


def volume_report(B, P, log):
    """Cross-section area of the body's limb rings, posed / rest: pinching and candy-wrapper show as a low ratio."""
    body = B.mesh
    posed = posemod.skin(body.verts, body.wts, P.matrices())
    names = {"arm": ["shoulder", "deltoid", "bicep", "aboveelbow", "elbow", "belowelbow", "fore1", "fore2", "wrist"],
             "leg": ["top", "thigh0", "thigh1", "thigh2", "kneehi", "knee", "kneelo", "calf", "shin", "shinlo", "anklehi", "ankle"]}
    worst = []
    for kind, table in (("arm", B.arm), ("leg", B.leg)):
        for sfx, rows in table.items():
            for i, row in enumerate(rows[:len(names[kind])]):
                r0 = ring_area([body.verts[v] for v in row])
                r1 = ring_area([posed[v] for v in row])
                worst.append((r1 / r0, "%s%s %s" % (kind, sfx, names[kind][i])))
    worst.sort()
    log("volume %-6s lowest ring area ratios: %s" % (P.name, ", ".join("%s %.2f" % (n, r) for r, n in worst[:5])))


def body_baseline(B, poses, log):
    """The bare body against itself, split at the big joints: what the rig's own skin already folds into in each pose."""
    body = B.mesh

    def region(t):
        if not t:
            return "torso"
        if t[0] == "arm":
            return ("upperarm" if t[2] < AI["elbow"] else "forearm") + t[1]
        if t[0] == "finger":
            return "forearm" + t[1]
        if t[0] == "leg":
            return ("thigh" if t[2] < LI["knee"] else "shin") + t[1]
        if t[0] == "foot":
            return "shin" + t[1]
        return "torso"

    regs = {}
    for f, c, k, t in zip(body.faces, body.cols, body.kinds, body.tags):
        r = regs.setdefault(region(t), Mesh(region(t)))
        if not r.verts:
            r.verts, r.wts, r.vtag = body.verts, body.wts, body.vtag
        r.f(f, c, k, t)
    for P in poses:
        mats = P.matrices()
        posed = [posemod.Posed(m, mats) for m in regs.values()]
        rows = []
        for i in range(len(posed)):
            for j in range(i + 1, len(posed)):
                d = posemod.penetration(posed[i], posed[j])
                if d > 0.0003:
                    rows.append((d, posed[i].name, posed[j].name))
        rows.sort(reverse=True)
        log("contact bare-body %-6s: %s" % (P.name, "; ".join("%s x %s %.1f mm" % (a, b, d * 1000) for d, a, b in rows) or "no fold"))


def contact_report(parts, R, B, poses, log, name, focus=None):
    results = {}
    for P in ([None] if focus is None else []) + list(poses):
        pname = P.name if P else "rest"
        mats = P.matrices() if P else None
        posed = [posemod.Posed(m, mats) for m in parts]
        bodyposed = posemod.Posed(B.mesh, mats)
        rows = []
        for i in range(len(posed)):
            for j in range(i + 1, len(posed)):
                if focus is not None and not (posed[i].name.startswith(focus) or posed[j].name.startswith(focus)):
                    continue
                d = posemod.penetration(posed[i], posed[j])
                if d > 0.0003:
                    w = posemod.penetration.where
                    # where it happens, in rest space: the nearest body vertex's tag
                    k = min(range(len(bodyposed.verts)), key=lambda q: (bodyposed.verts[q] - w).length_squared)
                    rows.append((d, posed[i].name, posed[j].name, "%s %s" % (B.mesh.vtag[k][0], ",".join(str(x) for x in B.mesh.vtag[k][1:]))))
        rows.sort(reverse=True)
        results[pname] = rows
        log("contact %s %-6s: %s" % (name, pname, "; ".join("%s x %s %.1f mm (at %s)" % (a, b, d * 1000, at) for d, a, b, at in rows) or "no part passes through another"))
    if focus is not None:
        return results
    # rest clearance of every garment over the body
    bodyp = posemod.Posed(parts[0])
    for m in parts[1:]:
        ds = []
        for p in posemod.surface_samples(m.verts, [t[:3] for t in m.triangles()], 0.012):
            loc, nor, idx, dist = bodyp.tree.find_nearest(p, 0.3)
            if loc is not None:
                ds.append(dist)
        worst = min(range(len(m.verts)), key=lambda i: bodyp.tree.find_nearest(m.verts[i], 0.3)[3] or 1.0)
        ds.sort()
        log("clearance-min %s %s at %s %s" % (name, m.name, m.vtag[worst], tuple(round(x, 3) for x in m.verts[worst])))
        log("clearance %s %-18s over the body at rest: min %.1f mm, median %.1f mm, max %.1f mm" % (name, m.name, ds[0] * 1000, ds[len(ds) // 2] * 1000, ds[-1] * 1000))
    return results


FORMAT = ("Low-poly player parts for EmberdelveLowPolyClassVisuals. Space: Unity world at the rig's rest pose, metres, x right, y up, z ahead, "
          "left-handed, model root at the origin. Per part: v = x,y,z per vertex (vertices are split per face: flat shading); n = the face "
          "normal per vertex; t = triangle indices, clockwise front faces (Unity); c = r,g,b per vertex, linear 0-1; a = surface kind / 10 per "
          "vertex for the vertex-colour alpha (0.2 metal, 0.5 cloth and leather, 0.6 skin); bones = names of the rig transforms this part uses; "
          "wi = four indices into bones per vertex; ww = the four matching weights (sum 1, unused slots 0).")


def fit_warrior_shoulder(parts):
    # The first refined corner of the right trapezius folds across the original
    # fan during a downward gaze. Use its other diagonal on both fitted layers.
    tag = ("core", CI["trap"], 9)
    original_loops = {}
    for part in parts:
        if part.name not in ("Body", "CuirassMailPlate", "CuirassMailPlate/mail"):
            continue
        fi, = (i for i, face in enumerate(part.faces)
               if part.tags[i] == tag and all(part.vtag[v] == tag for v in face))
        # These fitted shoulder cells fold back over the neck ring at the end of
        # a parry or riposte. Preserve the split vertex order when exporting.
        for cell, ring, sector in ((fi, "trap", 9),
                                   (453, "acromion", 1), (459, "acromion", 2),
                                   (505, "trap", 2), (486, "acromion", 9),
                                   (488, "acromion", 10)):
            face = part.faces[cell]
            if len(face) != 4 or part.tags[cell] != ("core", CI[ring], sector):
                raise ValueError(f"{part.name}: shoulder cell {cell} changed")
            original_loops[part.name, cell] = face
            part.faces[cell] = face[1:] + face[:1]
        if part.name != "Body":
            # The right collar vertex meets the neck across the adjacent cell on riposte.
            # Ease only that point of mail towards the outside surface of the folded neck.
            corner = original_loops[part.name, fi][1]
            if corner not in part.faces[486] or part.vtag[corner] != tag:
                raise ValueError(f"{part.name}: right mail collar corner changed")
            part.verts[corner] += Vector((0.00078, 0.00024, -0.00016))
    return original_loops


def export(parts, name, path, original_loops=None, *, fitting=None):
    original_loops = original_loops or {}
    out = {"format": FORMAT, "character": name, "parts": []}
    if fitting:
        out["fitting"] = fitting
    for m in parts:
        bones = sorted({k for w in m.wts for k in w})
        bi = {b: i for i, b in enumerate(bones)}
        v, n, t, c, a, wi, ww = [], [], [], [], [], [], []
        count = 0
        for fi, face in enumerate(m.faces):
            # Keep stable split vertex IDs and flat normals when a quad fan rotates.
            f = original_loops.get((m.name, fi), face)
            ps = [m.verts[i] for i in f]
            nor = Vector((0, 0, 0))
            for k in range(1, len(ps) - 1):
                nor += (ps[k] - ps[0]).cross(ps[k + 1] - ps[0])
            nor.normalize()
            for i in f:
                p = m.verts[i]
                v += [round(p.x, 5), round(p.z, 5), round(p.y, 5)]
                n += [round(nor.x, 4), round(nor.z, 4), round(nor.y, 4)]
                c += [round(x, 4) for x in m.cols[fi]]
                a.append(m.kinds[fi] / 10.0)
                items = sorted(m.wts[i].items(), key=lambda kv: -kv[1])[:4]
                s = sum(x for _, x in items)
                items = [(bi[b], x / s) for b, x in items] + [(0, 0.0)] * (4 - len(items))
                wi += [b for b, _ in items]
                ww += [round(x, 5) for _, x in items]
            corners = range(len(f)) if f is face else [f.index(v) for v in face]
            for k in range(1, len(f) - 1):
                # The axis swap flips handedness.
                t += [count + corners[0], count + corners[k + 1], count + corners[k]]
            count += len(f)
        out["parts"].append({"name": m.name, "bones": bones, "v": v, "n": n, "t": t, "c": c, "a": a, "wi": wi, "ww": ww})
    path.write_text(json.dumps(out, separators=(",", ":")))


def build_all(R, B, poses, args, log, stage, render_set, OUT, REVIEW):
    global PIECES
    PIECES = "pieces" in args
    import body as bodymod
    from warrior import warrior
    from archer import archer
    lean = B
    for name, make in (("Warrior", warrior), ("Archer", archer)):
        if any(a in ("Warrior", "Archer") for a in args) and name not in args:
            continue
        physique = PHYSIQUE[name]
        B = lean if physique == lean.info.get("physique", "lean") else bodymod.build(R, log, physique)
        log("%s body: %s, %d triangles" % (name, physique, B.mesh.tri_count()))
        fistpose = posemod.fist(posemod.Pose(R, "fist"), B)
        for P in poses:
            volume_report(B, P, log)
        if "nocheck" not in args:
            body_baseline(B, list(poses) + [fistpose], log)
        garments = make(R, B)
        import hands
        bodym = hands.body_without_hands(name, B, Mesh("Body").add(B.mesh))
        parts = [bodym] + garments
        original_loops = fit_warrior_shoulder(parts) if name == "Warrior" else {}
        total = sum(p.tri_count() for p in parts)
        log("fingers (bone, half thickness, half width, length): %s; tubes start on %s" % (B.info["fingers"], B.info["finger_start"]))
        log("%s triangles: %s; total %d" % (name, ", ".join("%s %d" % (p.name, p.tri_count()) for p in parts), total))
        for p in parts:
            log("weights %s %-18s %s" % (name, p.name, weights_summary(p)))
        if "nocheck" not in args:
            contact_report(parts, R, B, list(poses) + [fistpose], log, name)
            if name == "Warrior":
                heads = [posemod.headturn(R, y, p) for y, p in ((70, 0), (-70, 0), (0, 40), (0, -40), (70, 40), (-70, 40), (70, -40), (-70, -40))]
                contact_report(parts, R, B, heads, log, name, focus="GreatHelm")
                contact_report(parts, R, B, [posemod.armraise(R, True), posemod.armraise(R, False)], log, name, focus="ShoulderPauldrons")
            else:
                log("quiver: leather %.1f mm off the clothes at rest" % (B.info["quiver_gap"] * 1000))
        export(parts, name, OUT / ("%s_parts.json" % name), original_loops)
        scene, arm, objs = stage(R, parts, name)
        bpy.ops.wm.save_as_mainfile(filepath=str(OUT / ("%s.blend" % name)), compress=True)
        log("wrote %s.blend and %s_parts.json" % (name, name))
        if "norender" not in args:
            render_set(R, B, scene, arm, name, poses)
