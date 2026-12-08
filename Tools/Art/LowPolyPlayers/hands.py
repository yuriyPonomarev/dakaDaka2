"""The project's first-person hand models (SourceArt/Original/FirstPersonHands) fitted onto the low-poly body rig.

Warrior: Gloves_Metal_R/L (plate gauntlets). Archer: Gloves_Leather_R/L plus the bare fingers of Hands_Bare_R/L.
The body rig is not touched. Every source bone is fitted to the rig's matching joint chain: the palm and its plates
move rigidly onto the rig's wrist and palm plane, scaled by wrist-to-middle-knuckle (as Tools/Art/FirstPersonHands/
fit_crypt_delver.py does); every finger segment goes head-on-the-rig-joint, pointing at the next rig joint, its length
scaled to the rig's segment and its width kept; the forearm goes elbow-to-wrist. A vertex is placed by the source
skin weights over those per-bone transforms (so plates, weighted to one bone, stay rigid; the lames under the joints
blend). Weights are then converted by name to the body bones; what the source ties to the forearm takes the weights
of the body's forearm ring at the same place, so the cuff rides the forearm and its twist like the skin.
"""
import math

import bpy
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

import rig as rigmod
from lpmesh import Mesh, METAL, CLOTH, SKIN, jitter

SRC = rigmod.ROOT / "SourceArt/Original/FirstPersonHands/FirstPersonHands.blend"
DIGITS = ["Thumb", "Index", "Middle", "Ring", "Little"]
SEGS = ["Proximal", "Intermediate", "Distal"]
SIDE_WORD = {".R": "Right", ".L": "Left"}
FINGER_PERP = 1.0          # across the finger: the source's own width (the rig's fingers are short, not thin)
KIND = {"FP_Iron": METAL, "FP_Brass": METAL, "FP_Gold": METAL, "FP_LeatherDark": CLOTH, "FP_Leather": CLOTH, "FP_LeatherPanel": CLOTH,
        "FP_Skin": SKIN, "FP_Nail": SKIN}

_SOURCE = {}


def load_source():
    """Geometry, weights, colours and bones of the hand models, read once; nothing stays in the Blender file."""
    if _SOURCE:
        return _SOURCE
    names = ["FirstPersonArmsRig"] + ["%s_%s" % (k, s) for k in ("Gloves_Metal", "Gloves_Leather", "Hands_Bare") for s in "RL"]
    kinds = ("objects", "meshes", "materials", "armatures", "actions", "images", "textures")
    before = {k: set(getattr(bpy.data, k)) for k in kinds}
    with bpy.data.libraries.load(str(SRC), link=False) as (src, dst):
        dst.objects = [n for n in names if n in src.objects]
    rigob = bpy.data.objects["FirstPersonArmsRig"]
    _SOURCE["bones"] = {b.name: (b.head_local.copy(), b.tail_local.copy()) for b in rigob.data.bones}
    for n in names[1:]:
        ob = bpy.data.objects[n]
        me = ob.data
        gname = {g.index: g.name for g in ob.vertex_groups}
        grit = None
        if "Grit" in me.attributes:
            a = me.attributes["Grit"]
            raw = [d.value if hasattr(d, "value") else 1.0 for d in a.data]
            if a.domain == "FACE":
                grit = raw
            elif a.domain == "CORNER":
                grit = [sum(raw[l] for l in p.loop_indices) / len(p.loop_indices) for p in me.polygons]
        _SOURCE[n] = {
            "v": [v.co.copy() for v in me.vertices],
            "w": [{gname[g.group]: g.weight for g in v.groups if g.weight > 0 and gname[g.group] in _SOURCE["bones"]} for v in me.vertices],
            "f": [tuple(p.vertices) for p in me.polygons],
            "m": [me.materials[p.material_index].name if p.material_index < len(me.materials) else None for p in me.polygons],
            "grit": grit,
        }
    for k in kinds:
        for x in [x for x in getattr(bpy.data, k) if x not in before[k]]:
            getattr(bpy.data, k).remove(x)
    return _SOURCE


def frame(axis, hint):
    """Columns (x, y, z): y along the axis, z the hint's part across it."""
    y = Vector(axis).normalized()
    z = (Vector(hint) - y * Vector(hint).dot(y)).normalized()
    x = y.cross(z)
    return Matrix((x, y, z)).transposed()


def dorsal_of(pos, sgn):
    """The hand's back, from three joints (as fit_crypt_delver does): little - index across the palm, times wrist to middle knuckle."""
    return (sgn * (pos("LittleProximal") - pos("IndexProximal")).cross(pos("MiddleProximal") - pos("Hand"))).normalized()


class Fit:
    """Per-bone matrices source -> rig for one hand side."""

    def __init__(self, R, sfx, log=None, perp=None):
        S = load_source()
        self.sfx = sfx
        word = SIDE_WORD[sfx]
        sgn = 1.0 if sfx == ".R" else -1.0
        bones = S["bones"]
        so = lambda n: bones[word + n][0]
        bn = {"Hand": "wrist" + sfx}
        for d, i in zip(DIGITS, range(1, 6)):
            for s, sg in enumerate(SEGS):
                bn[d + sg] = "finger%d-%d%s" % (i, s + 1, sfx)
        tg = lambda n: R.pos[bn[n]]
        do = dorsal_of(so, sgn)
        dt = dorsal_of(tg, sgn)
        self.dorsal_t = dt
        self.M = {}
        # palm: rigid, scaled by wrist to middle knuckle
        W_o, W_t = so("Hand"), tg("Hand")
        Mo, Mt = so("MiddleProximal"), tg("MiddleProximal")
        Rh = frame(Mt - W_t, dt) @ frame(Mo - W_o, do).transposed()
        self.hand_scale = (Mt - W_t).length / (Mo - W_o).length
        self.M[word + "Hand"] = Matrix.Translation(W_t) @ (Rh.to_4x4() @ Matrix.Scale(self.hand_scale, 4)) @ Matrix.Translation(-W_o)
        # forearm: elbow to wrist, stretched along its axis
        E_o, E_t = so("LowerArm"), R.pos["lowerarm01" + sfx]
        u = (W_o - E_o).normalized()
        k = (W_t - E_t).length / (W_o - E_o).length
        Ra = frame(W_t - E_t, dt) @ frame(W_o - E_o, do).transposed()
        Sx = Matrix.Identity(3) + (k - 1.0) * Matrix(((u.x * u.x, u.x * u.y, u.x * u.z), (u.y * u.x, u.y * u.y, u.y * u.z), (u.z * u.x, u.z * u.y, u.z * u.z)))
        self.M[word + "LowerArm"] = Matrix.Translation(E_t) @ (Ra @ Sx).to_4x4() @ Matrix.Translation(-E_o)
        self.forearm_stretch = k
        self.elbow, self.wrist = E_t, W_t
        # fingers: head on the rig joint, towards the next one; across: FINGER_PERP, or with perp="hand" the palm's own scale
        # (the archer's bare fingers, owner 7 Dec 2026: kept at the source's width they looked like straws beside the palm)
        across = self.hand_scale if perp == "hand" else (FINGER_PERP if perp is None else perp)
        self.seg = {}
        for d in DIGITS:
            ratios = []
            Rprev = None
            for s, sg in enumerate(SEGS):
                h_o, t_o = bones[word + d + sg]
                a_o = (t_o - h_o).normalized()
                L_o = (t_o - h_o).length
                h_t = tg(d + sg)
                if s < 2:
                    t_t = tg(d + SEGS[s + 1])
                    a_t = (t_t - h_t).normalized()
                    L_t = (t_t - h_t).length
                    ratios.append(L_t / L_o)
                else:
                    a_t = (Rprev @ a_o).normalized()          # the source's bend of the last joint, carried over
                    L_t = L_o * sum(ratios) / len(ratios)
                Rb = frame(a_t, dt) @ frame(a_o, do).transposed()
                Rprev = Rb
                ka = L_t / L_o
                Sm = Matrix.Identity(3) * across + (ka - across) * Matrix(((a_o.x * a_o.x, a_o.x * a_o.y, a_o.x * a_o.z), (a_o.y * a_o.x, a_o.y * a_o.y, a_o.y * a_o.z), (a_o.z * a_o.x, a_o.z * a_o.y, a_o.z * a_o.z)))
                self.M[word + d + sg] = Matrix.Translation(h_t) @ (Rb @ Sm).to_4x4() @ Matrix.Translation(-h_o)
                self.seg[bn[d + sg]] = (h_t, h_t + a_t * L_t)
        if log:
            log("hands %s: palm scale %.3f, forearm stretch %.3f, finger length ratios %s" % (
                sfx, self.hand_scale, k, " ".join("%s %.2f" % (d[:2], 0) for d in ())))

    def place(self, p, w):
        acc, tot = Vector((0, 0, 0)), 0.0
        for g, wt in w.items():
            acc += (self.M[g] @ p) * wt
            tot += wt
        return acc / tot


class ForearmWeights:
    """The body's forearm weights at an axial position: ring means from below the elbow to the wrist, interpolated."""

    def __init__(self, B, sfx):
        from body import AI
        rows = [B.arm[sfx][i] for i in range(AI["belowelbow"], AI["wrist"] + 1)]
        self.cen = [sum((B.mesh.verts[v] for v in r), Vector((0, 0, 0))) / len(r) for r in rows]
        self.w = []
        for r in rows:
            tot = {}
            for v in r:
                for k, x in B.mesh.wts[v].items():
                    tot[k] = tot.get(k, 0.0) + x / len(r)
            self.w.append(tot)

    def at(self, p):
        c = self.cen
        best = None
        for i in range(len(c) - 1):
            a, b = c[i], c[i + 1]
            t = (p - a).dot(b - a) / (b - a).length_squared
            if best is None or (0.0 <= t <= 1.0):
                best = (i, max(0.0, min(1.0, t)))
                if 0.0 <= t <= 1.0:
                    break
        i, t = best
        if (p - c[-1]).dot(c[-1] - c[-2]) > 0:
            return dict(self.w[-1])
        out = {}
        for k in set(self.w[i]) | set(self.w[i + 1]):
            out[k] = self.w[i].get(k, 0.0) * (1 - t) + self.w[i + 1].get(k, 0.0) * t
        return out


def convert_weights(w, p, sfx, fw):
    """Source group weights -> body bones. The forearm share takes the body forearm's weights at p."""
    word = SIDE_WORD[sfx]
    out = {}
    for g, wt in w.items():
        base = g[len(word):]
        if base == "LowerArm":
            for k, x in fw.at(p).items():
                out[k] = out.get(k, 0.0) + wt * x
        elif base == "Hand":
            out["wrist" + sfx] = out.get("wrist" + sfx, 0.0) + wt
        else:
            d = next(x for x in DIGITS if base.startswith(x))
            seg = SEGS.index(base[len(d):]) + 1
            name = "finger%d-%d%s" % (DIGITS.index(d) + 1, seg, sfx)
            out[name] = out.get(name, 0.0) + wt
    return rigmod.clean_weights(out)


def fitted_part(R, B, sfx, objname, palette, rng, keep=None, log=None, tag=None, perp=None):
    """One source object fitted onto the body at `sfx`: a Mesh with weights, per-face colour and kind.

    keep(face_index, fitted verts of the face) -> bool lets the caller leave faces out (skin hidden inside a glove).
    """
    S = load_source()
    src = S[objname]
    fit = Fit(R, sfx, perp=perp)
    fw = ForearmWeights(B, sfx)
    pts = [fit.place(p, w) for p, w in zip(src["v"], src["w"])]
    m = Mesh(objname)
    m.fit = fit
    used = {}
    for fi, f in enumerate(src["f"]):
        if keep is not None and not keep(fi, [pts[i] for i in f]):
            continue
        ids = []
        for i in f:
            if i not in used:
                used[i] = m.v(pts[i], convert_weights(src["w"][i], pts[i], sfx, fw), tag)
            ids.append(used[i])
        mat = src["m"][fi]
        col = palette[mat]
        g = src["grit"][fi] if src["grit"] else 1.0
        m.f(ids, jitter(col, rng, 0.07), KIND.get(mat, CLOTH), tag)
    m.src_index = {v: k for k, v in used.items()}
    return m


def inside_shell(tree, p, axis_pt, reach=0.2):
    """True when a ray from the axis point through p meets the shell beyond p (p is inside it)."""
    d = p - axis_pt
    if d.length < 1e-6:
        return False
    d.normalize()
    loc, nor, idx, dist = tree.ray_cast(p + d * 0.0005, d, reach)
    return loc is not None


def cut_body(bodym, hand_meshes_by_sfx, AI, hidden_rows=None):
    """The body without its own hands (and, where `hidden` says so, the forearm skin inside a cuff). Returns a compacted Mesh."""
    out = Mesh(bodym.name)
    remap = {}
    dead = 0
    for fi, f in enumerate(bodym.faces):
        t = bodym.tags[fi]
        if t and (t[0] == "finger" or (t[0] == "arm" and t[2] >= AI["wrist"])):
            dead += 1
            continue
        if hidden_rows is not None and hidden_rows(fi, f):
            dead += 1
            continue
        ids = []
        for i in f:
            if i not in remap:
                remap[i] = out.v(bodym.verts[i], bodym.wts[i], bodym.vtag[i])
            ids.append(remap[i])
        out.f(ids, bodym.cols[fi], bodym.kinds[fi], t)
    return out, dead


# ---------------------------------------------------------------------------------------------------- the two characters

SKIN_C = (0.47, 0.335, 0.26)
PLACED = {}        # character -> {sfx: Mesh} (for the body cut)
SHELLS = {}


def _tag_clear(m, tree_parts):
    return m


def _push_clear(m, sfx, fit, tree, forearm_len, log, name, clear=0.003):
    """Move the forearm part of a glove radially out (the same amount over a whole ring) where it would sit inside what is already worn."""
    axis_o, axis_d = fit.elbow, (fit.wrist - fit.elbow).normalized()
    L = (fit.wrist - fit.elbow).length
    nb = 40
    need = [0.0] * nb
    info = []
    for i, p in enumerate(m.verts):
        t = (p - axis_o).dot(axis_d) / L
        if t > 1.04:
            continue
        ax = axis_o + axis_d * (p - axis_o).dot(axis_d)
        rad = p - ax
        if rad.length < 1e-6:
            continue
        rad.normalize()
        # march in until the clearance is met: how far must this vertex move out to be `clear` over the worn surface
        loc, nor, idx, dist = tree.find_nearest(p, 0.08)
        if loc is None:
            continue
        inside = (p - loc).dot(nor) < 0
        d = (clear + dist) if inside else max(0.0, clear - dist)
        if d > 0:
            b = max(0, min(nb - 1, int(max(t, 0) * nb)))
            need[b] = max(need[b], d)
    # a smooth envelope over the axis: running max over 3 bins, then two box blurs
    env = [max(need[max(0, i - 2):i + 3]) for i in range(nb)]
    for _ in range(3):
        env = [sum(env[max(0, i - 1):i + 2]) / len(env[max(0, i - 1):i + 2]) for i in range(nb)]
        env = [max(a, b) for a, b in zip(env, [max(need[max(0, i - 1):i + 2]) for i in range(nb)])]
    worst = max(env)
    for i, p in enumerate(m.verts):
        t = (p - axis_o).dot(axis_d) / L
        if t > 1.14:
            continue
        ax = axis_o + axis_d * (p - axis_o).dot(axis_d)
        rad = p - ax
        if rad.length < 1e-6:
            continue
        b = max(0, min(nb - 1, int(max(t, 0) * nb)))
        fade = 1.0 if t <= 1.0 else max(0.0, (1.14 - t) / 0.14)
        m.verts[i] = p + rad.normalized() * env[b] * fade
    ts = [(p - axis_o).dot(axis_d) / L for p in m.verts]
    log("hands %s %s: glove spans %.2f..%.2f of the forearm (elbow 0, wrist 1); forearm cuff pushed out by up to %.1f mm to clear what is worn" % (name, sfx, min(ts), max(ts), worst * 1000))


def _worn_tree(parts):
    m = Mesh("worn")
    for x in parts:
        m.add(x)
    return m.bvh()


def warrior_gauntlets(K, worn, rng):
    from outfits import STEEL, BLACK, BRASS, SIDES
    R, B = K.R, K.B
    pal = {"FP_Iron": STEEL, "FP_LeatherDark": BLACK, "FP_Brass": BRASS}
    tree = _worn_tree(worn)
    out = []
    PLACED["Warrior"] = {}
    for sfx in SIDES:
        m = fitted_part(R, B, sfx, "Gloves_Metal_" + sfx[1], pal, rng)
        m.name = "gauntlet" + sfx
        _push_clear(m, sfx, m.fit, tree, 0, print_log, "Warrior", clear=0.0015)
        PLACED["Warrior"][sfx] = m
        out.append(m)
    return out


def archer_gloves(K, worn, rng):
    from outfits import LEATHER, BRASS, SIDES, mul
    R, B = K.R, K.B
    pal = {"FP_Leather": mul(LEATHER, 0.62), "FP_LeatherPanel": mul(LEATHER, 0.46), "FP_Brass": BRASS,
           "FP_Skin": SKIN_C, "FP_Nail": mul(SKIN_C, 1.18)}
    tree = _worn_tree(worn)
    out = []
    PLACED["Archer"] = {}
    for sfx in SIDES:
        g = fitted_part(R, B, sfx, "Gloves_Leather_" + sfx[1], pal, rng, perp="hand")
        g.name = "glove" + sfx
        _push_clear(g, sfx, g.fit, tree, 0, print_log, "Archer", clear=0.004)
        # the bare fingers: the skin of the hand model that the glove does not cover
        gt = g.bvh()
        word_fit = g.fit

        def bare(fi, ps):
            for p in ps:
                loc, nor, idx, dist = gt.find_nearest(p, 0.02)
                if loc is None or (p - loc).dot(nor) > -0.0002 and dist > 0.0015:
                    return True        # at least one corner out in the air: the face shows
            return False

        s = fitted_part(R, B, sfx, "Hands_Bare_" + sfx[1], pal, rng, keep=bare, perp="hand")
        s.name = "fingers" + sfx
        PLACED["Archer"][sfx] = (g, s)
        out += [g, s]
    return out


def print_log(*a):
    print("LP", *a, flush=True)


def body_without_hands(name, B, bodym_src):
    """The body minus the skin its own hands had, and (Warrior) minus the forearm skin lying wholly inside a gauntlet cuff."""
    from body import AI
    hidden = None
    if name == "Warrior":
        trees = {sfx: m.bvh() for sfx, m in PLACED["Warrior"].items()}
        ends = {sfx: (B.mesh.verts[B.arm[sfx][AI["belowelbow"]][0]], None) for sfx in trees}
        fits = {sfx: m.fit for sfx, m in PLACED["Warrior"].items()}
        cache = {}

        def vert_in(vi, sfx):
            if (vi, sfx) not in cache:
                f = fits[sfx]
                ax = (f.wrist - f.elbow).normalized()
                p = bodym_src.verts[vi]
                c = f.elbow + ax * (p - f.elbow).dot(ax)
                cache[(vi, sfx)] = inside_shell(trees[sfx], p, c, 0.25)
            return cache[(vi, sfx)]

        def hidden(fi, f):
            t = bodym_src.tags[fi]
            return bool(t) and t[0] == "arm" and t[2] < AI["wrist"] and all(vert_in(vi, t[1]) for vi in f)
    out, dead = cut_body(bodym_src, None, AI, hidden)
    print_log("%s body: %d faces removed (its own hands%s), %d triangles left" % (name, dead, " and forearm skin inside the cuffs" if hidden else "", out.tri_count()))
    return out
