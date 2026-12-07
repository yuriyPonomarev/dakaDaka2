"""The low-poly body, rebuilt in planes over the rig body's surface (human_rest.json).

One 12-column grid runs from the crotch to the crown (torso, neck, head). The arms leave it through a hole of
eight vertices under the acromion, the legs through the split of the lowest ring, so the skin is one welded
surface down to the wrists and ankles. Palms continue the forearm tube; fingers and thumb are separate
three-segment pieces, each rigid on its own finger bone; the feet are lofts the shins run into.
Every vertex takes the reference skin weights of the nearest reference surface point.
"""
import math
import random

from mathutils import Vector, Quaternion

import rig as rigmod
from lpmesh import Mesh, SKIN, CLOTH, jitter, loft

NC = 12
CORE = [("split", 0.905), ("hip", 0.945), ("beltlo", 0.99), ("belthi", 1.035), ("waist", 1.085), ("ribs", 1.15),
        ("chestlo", 1.22), ("chest", 1.285), ("armpit", 1.345), ("shoulder", 1.405), ("acromion", 1.455),
        ("trap", 1.495), ("neck0", 1.528), ("neck1", 1.552), ("jaw", 1.568), ("mouth", 1.598), ("nose", 1.630),
        ("cheek", 1.658), ("brow", 1.693), ("forehead", 1.728), ("skull", 1.758), ("crown", 1.777)]
CI = {n: i for i, (n, _) in enumerate(CORE)}
ARM = ["ring0", "deltoid", "bicep", "aboveelbow", "elbow", "belowelbow", "fore1", "fore2", "wrist", "palm1", "knuckle", "palmend"]
AI = {n: i for i, n in enumerate(ARM)}
ARM_ALPHA = [math.radians(a) for a in (-45, -90, -135, 180, 135, 90, 45, 0)]
LEG = [("top", 0.905), ("thigh0", 0.81), ("thigh1", 0.72), ("thigh2", 0.62), ("kneehi", 0.56), ("knee", 0.515),
       ("kneelo", 0.47), ("calf", 0.40), ("shin", 0.31), ("shinlo", 0.21), ("anklehi", 0.14), ("ankle", 0.098)]
LI = {n: i for i, (n, _) in enumerate(LEG)}

SKIN_C = (0.47, 0.335, 0.26)
HAIR_C = (0.075, 0.055, 0.042)
LINEN_C = (0.335, 0.305, 0.245)     # undyed undershirt
BRAIES_C = (0.30, 0.275, 0.225)
HOSE_C = (0.16, 0.17, 0.145)
DARK_C = (0.035, 0.028, 0.024)
SOLE = 0.008            # the bare sole stands this far above the rig's ground: a boot sole fits under it
INNER_GAP = 0.016      # each inner thigh stays this far from the mid-plane: room for two layers of clothing


def cdir(k):
    th = 2 * math.pi * k / NC
    return Vector((-math.sin(th), math.cos(th), 0.0))


class Body:
    """mesh plus the lookups garments use: core[(i, k)], arm[sfx][i][j], leg[sfx][i][j], finger/foot face tags."""

    def __init__(self):
        self.mesh = Mesh("Body")
        self.core = {}
        self.arm = {".L": [], ".R": []}
        self.leg = {".L": [], ".R": []}
        self.info = {}


def build(R, log=print, physique="lean"):
    rng = random.Random(11)
    B = Body()
    m = B.mesh
    wcache = {}

    def W(p, left=True):
        key = (round(p.x, 5), round(p.y, 5), round(p.z, 5))
        if key not in wcache:
            wcache[key] = R.weights_at(p)
        w = wcache[key]
        return w if left else {rigmod.mirror_name(k): v for k, v in w.items()}

    def mir(p):
        return Vector((-p.x, p.y, p.z))

    no_arm = ("upperarm02", "lowerarm", "wrist", "finger", "metacarpal")
    torso = R.bvh("torso", lambda b, c: not b.startswith(no_arm))[0]
    armsh = R.bvh("armsh", lambda b, c: c.x < 0 and b.startswith(("upperarm", "shoulder", "clavicle", "lowerarm")))[0]
    armt = R.bvh("arm", lambda b, c: c.x < 0 and b.startswith(("upperarm", "lowerarm", "wrist", "metacarpal")))[0]
    palmt = R.bvh("palm", lambda b, c: c.x < 0 and b.startswith(("wrist", "metacarpal", "lowerarm", "finger1-1")))[0]
    legt = R.bvh("leg", lambda b, c: -0.4 < c.x < 0.0 and c.z < 1.0)[0]
    foott = R.bvh("foot", lambda b, c: -0.4 < c.x < 0.0 and c.z < 0.17)[0]

    def ring(tree, c, u, v, alphas, far=0.25, fallback=None, lo=None, hi=None, ell=(1.0, 1.0)):
        ds, rs = [], []
        for a in alphas:
            d = (u * (math.cos(a) * ell[0]) + v * (math.sin(a) * ell[1])).normalized()
            hit = R.ray_in(tree, c + d * far, -d, far)
            ds.append(d)
            rs.append((hit - c).length if hit else None)
        good = [r for r in rs if r is not None]
        fb = fallback if fallback is not None else (sum(good) / len(good) if good else 0.05)
        out = []
        for d, r in zip(ds, rs):
            r = fb if r is None else r
            if lo is not None:
                r = max(lo, r)
            if hi is not None:
                r = min(hi, r)
            out.append(c + d * r)
        return out

    # ------------------------------------------------------------------ arm rings (left), ring 0 = the shoulder hole
    S, E, Wr = R.pos["upperarm01.L"], R.pos["lowerarm01.L"], R.pos["wrist.L"]
    K = [R.pos["finger%d-1.L" % f] for f in (2, 3, 4, 5)]
    a1, a2 = (E - S).normalized(), (Wr - E).normalized()
    ap = ((K[1] + K[2]) / 2 - Wr).normalized()

    def fr(w, hint):
        u = (hint - w * hint.dot(w)).normalized()
        return u, u.cross(w)

    u1, v1 = fr(a1, Vector((0, 1, 0)))
    n0 = (a1 + Vector((-1.0, 0, 0))).normalized()
    u0, v0 = fr(n0, Vector((0, 1, 0)))
    q12 = a1.rotation_difference(a2)
    qh = Quaternion().slerp(q12, 0.5)
    ue, ve = qh @ u1, qh @ v1
    u2, v2 = q12 @ u1, q12 @ v1
    q2p = a2.rotation_difference(ap)
    up_, vp_ = q2p @ u2, q2p @ v2
    across = (K[0] - K[3])
    across = (across - ap * across.dot(ap)).normalized()
    dorsal = across.cross(ap)
    delta = math.atan2(across.dot(vp_), across.dot(up_))        # twist carried by the forearm, elbow -> wrist
    B.info.update(palm_axis=ap, across=across, dorsal=dorsal, forearm_twist=math.degrees(delta))

    def tw(u, v, w, ang):
        q = Quaternion(w, ang)
        return q @ u, q @ v

    arm_rings = [ring(armsh, S + a1 * 0.004, u0, v0, ARM_ALPHA, fallback=0.056, lo=0.048, hi=0.074)]
    for t in (0.30, 0.54, 0.82):
        arm_rings.append(ring(armt, S.lerp(E, t), u1, v1, ARM_ALPHA, lo=0.03, hi=0.07))
    ue_, ve_ = tw(ue, ve, (a1 + a2).normalized(), delta * 0.0)
    arm_rings.append(ring(armt, E, ue_, ve_, ARM_ALPHA, lo=0.03, hi=0.06))
    for t in (0.2, 0.47, 0.76, 1.0):
        uu, vv = tw(u2, v2, a2, delta * t)
        arm_rings.append(ring(armt if t < 1 else palmt, E.lerp(Wr, t), uu, vv, ARM_ALPHA, lo=0.018, hi=0.06))
    kn = (K[0] + K[3]) / 2
    plen = (kn - Wr).dot(ap)
    for t, sc in ((0.48, 1.0), (0.93, 1.0)):
        c = Wr + ap * (plen * t) + across * ((kn - Wr).dot(across) * t)
        arm_rings.append(ring(palmt, c, across, dorsal, ARM_ALPHA, far=0.12, lo=0.008, hi=0.055, ell=(2.6, 1.0)))
    endc = sum(arm_rings[-1], Vector((0, 0, 0))) / 8 + ap * 0.008
    arm_rings.append([endc + (p - endc + ap * 0.008) * 0.72 for p in arm_rings[-1]])

    # ------------------------------------------------------------------ core grid
    hole = {(CI["armpit"], 2): 0, (CI["armpit"], 3): 1, (CI["armpit"], 4): 2, (CI["shoulder"], 4): 3,
            (CI["acromion"], 4): 4, (CI["acromion"], 3): 5, (CI["acromion"], 2): 6, (CI["shoulder"], 2): 7}
    centres = []
    for i, (name, z) in enumerate(CORE):
        f = R.ray_in(torso, (0, 0.6, z), (0, -1, 0), 1.2)
        b = R.ray_in(torso, (0, -0.6, z), (0, 1, 0), 1.2)
        c = Vector((0, (f.y + b.y) / 2, z))
        centres.append(c)
        left = {}
        for k in range(0, 7):
            if (i, k) == (CI["shoulder"], 3):
                continue
            if (i, k) in hole:
                left[k] = arm_rings[0][hole[(i, k)]]
                continue
            d = cdir(k)
            hit = R.ray_in(torso, c + d * 0.6, -d, 0.6)
            if k == 0 and name in ("nose", "cheek"):
                d2 = Vector((-math.sin(math.radians(11)), math.cos(math.radians(11)), 0))
                h2 = R.ray_in(torso, c + d2 * 0.6, -d2, 0.6)
                hit = Vector((0, h2.y, z))
            if hit is None:
                raise RuntimeError("core sample missed at %s column %d" % (name, k))
            if k in (0, 6):
                hit.x = 0.0
            left[k] = hit
        for k in range(NC):
            src = k if k <= 6 else NC - k
            if src not in left:
                continue
            p = left[src] if k <= 6 else mir(left[src])
            w = W(left[src], k <= 6)
            if k in (0, 6):
                w = rigmod.blend_weights([(w, 0.5), ({rigmod.mirror_name(a): b for a, b in w.items()}, 0.5)])
            B.core[(i, k)] = m.v(p, w, ("core", i, k))
    top = R.full[0].ray_cast(Vector((0, centres[-1].y, 2.2)), Vector((0, 0, -1)), 1.0)[0]
    pole = m.v(top, W(top), ("core", len(CORE), 0))
    cz = R.full[0].ray_cast(Vector((0, centres[0].y, 0.3)), Vector((0, 0, 1)), 2.0)[0]
    crotch = m.v(cz, rigmod.blend_weights([(W(cz), 0.5), ({rigmod.mirror_name(a): b for a, b in W(cz).items()}, 0.5)]), ("crotch", 0, 0))
    B.info["crotch"] = crotch
    B.info["pole"] = pole

    def core_col(i, k):
        name = CORE[i][0]
        if i >= CI["trap"]:
            hairline = i >= CI["forehead"] or (i >= CI["nose"] and 3 <= k <= 8) or (i >= CI["brow"] and k in (2, 9))
            return (HAIR_C, SKIN) if hairline else (SKIN_C, SKIN)
        if i < CI["beltlo"]:
            return BRAIES_C, CLOTH
        return LINEN_C, CLOTH

    for i in range(len(CORE) - 1):
        for k in range(NC):
            k2 = (k + 1) % NC
            if i in (CI["armpit"], CI["shoulder"]) and k in (2, 3, 8, 9):
                continue
            col, kind = core_col(i, k)
            m.f((B.core[(i, k)], B.core[(i, k2)], B.core[(i + 1, k2)], B.core[(i + 1, k)]), jitter(col, rng, 0.06), kind,
                ("core", i, k), inside=(centres[i] + centres[i + 1]) / 2)
    last = len(CORE) - 1
    for k in range(NC):
        m.f((B.core[(last, k)], B.core[(last, (k + 1) % NC)], pole), jitter(HAIR_C, rng, 0.06), SKIN, ("core", last, k), inside=centres[last])

    # ------------------------------------------------------------------ limbs, both sides
    HL, KL, AL = R.pos["upperleg01.L"], R.pos["lowerleg01.L"], R.pos["foot.L"]

    def leg_axis(z):
        if z >= KL.z:
            return HL.lerp(KL, (HL.z - z) / (HL.z - KL.z))
        return KL.lerp(AL, (KL.z - z) / (KL.z - AL.z))

    leg_alpha = [math.radians((j - 1) * 45) for j in range(8)]
    ex, ey = Vector((-1, 0, 0)), Vector((0, 1, 0))
    leg_rings = [None]
    for name, z in LEG[1:]:
        c = leg_axis(z)
        c.z = z
        for _ in range(2):      # centre the ring in the limb
            pts = ring(legt, c, ey, ex, [0, math.pi / 2, math.pi, -math.pi / 2], far=0.2)
            c = Vector(((pts[1].x + pts[3].x) / 2, (pts[0].y + pts[2].y) / 2, z))
        r = ring(legt, c, ey, ex, leg_alpha, far=0.2, lo=0.025)
        for p in r:
            p.x = min(p.x, -INNER_GAP)
        leg_rings.append(r)

    # foot: cross-sections along +Y
    heel = R.ray_in(foott, (AL.x, -0.5, 0.035), (0, 1, 0), 1.0).y
    toe = max(R.ray_in(foott, (x, 0.7, 0.012), (0, -1, 0), 1.0).y for x in (-0.18, -0.2, -0.22))
    B.info.update(heel=heel, toe=toe)
    foot_rings = []
    ys = [heel + 0.004, heel + 0.02, -0.004, 0.026, 0.056, 0.10, 0.15, toe - 0.03, toe - 0.006]
    collar = {1: (0.020, 0.066), 2: (0.031, 0.074), 3: (0.031, 0.074), 4: (0.021, 0.066)}   # ankle hole: half width, height
    for n, y in enumerate(ys):
        xin = R.ray_in(foott, (0.0, y, 0.022), (-1, 0, 0), 0.5)
        xout = R.ray_in(foott, (-0.45, y, 0.022), (1, 0, 0), 0.5)
        xin, xout = (xin.x if xin else AL.x + 0.035), (xout.x if xout else AL.x - 0.04)
        xc, hw = (xin + xout) / 2, (xin - xout) / 2
        tops = []
        for q, x in enumerate((xc - hw * 0.5, xc + hw * 0.5)):
            h = R.ray_in(foott, (x, y, 0.3), (0, 0, -1), 0.3)
            miss = foot_rings[-1][3 + q].z * 0.85 if n > 4 else 0.10      # past the toes: carry the last height on
            tops.append(min(0.10, h.z) if h else miss)
        if n > 4:
            tops = [min(t, foot_rings[-1][3 + q].z) for q, t in enumerate(tops)]
        tx = hw * 0.5
        if n in collar:
            tx, tz = collar[n]
            tops = [tz, tz]
            xc = AL.x + (xc - AL.x) * 0.5
        side = min(tops) * 0.45
        r = [Vector((xin - hw * 0.12, y, SOLE)), Vector((xout + hw * 0.12, y, SOLE)), Vector((xout, y, max(side, SOLE + 0.012))),
             Vector((xc - tx, y, tops[0])), Vector((xc + tx, y, tops[1])), Vector((xin, y, max(side, SOLE + 0.012)))]
        foot_rings.append(r)
    for idx, sc in ((0, 0.66), (-1, 0.7)):
        r = foot_rings[idx]
        cen = sum(r, Vector((0, 0, 0))) / 6
        cen.z = 0.022
        foot_rings[idx] = [Vector((cen.x + (p.x - cen.x) * sc, p.y, SOLE + 0.002 if p.z <= SOLE + 1e-6 else SOLE + (p.z - SOLE) * 0.72)) for p in r]
    B.info["foot_rings"] = len(foot_rings)

    # fingers: measure each segment on the reference
    fingers = []
    for f in range(1, 6):
        heads = [R.pos["finger%d-%d.L" % (f, s)] for s in (1, 2, 3)]
        name3 = "finger%d-3.L" % f
        d3 = (heads[2] - heads[1]).normalized()
        vs = sorted((Vector(R.v[i]) for i in range(len(R.v)) if R.dom[i] == name3), key=lambda p: (p - heads[2]).dot(d3))
        tip = sum(vs[-12:], Vector((0, 0, 0))) / 12
        pts = heads + [tip]
        segs = []
        for s in range(3):
            a, b = pts[s], pts[s + 1]
            ax = (b - a).normalized()
            dn = (dorsal - ax * dorsal.dot(ax)).normalized()
            sd = dn.cross(ax)
            name = "finger%d-%d.L" % (f, s + 1)
            L = (b - a).length
            sel = [Vector(R.v[i]) - a for i in range(len(R.v)) if R.dom[i] == name]
            sel = [p for p in sel if 0.2 * L < p.dot(ax) < 0.8 * L] or [Vector((0, 0, 0))]
            dmin, dmax = min(p.dot(dn) for p in sel), max(p.dot(dn) for p in sel)
            smin, smax = min(p.dot(sd) for p in sel), max(p.dot(sd) for p in sel)
            ht, hw = max(0.0045, (dmax - dmin) / 2 * 0.94), max(0.0045, (smax - smin) / 2 * 0.9)
            off = dn * ((dmax + dmin) / 2) + sd * ((smax + smin) / 2)
            if s == 0 and f == 1:
                ht, hw = min(ht, 0.014), min(hw, 0.014)
            if s == 0 and f > 1:
                ht, hw = min(ht, 0.0105), min(hw, 0.011)      # the knuckle pad belongs to the palm
            segs.append((name, a + off, b + off, ax, dn, sd, ht, hw))
        fingers.append(segs)
    B.info["fingers"] = [[(s[0], round(s[6], 4), round(s[7], 4), round((s[2] - s[1]).length, 4)) for s in f] for f in fingers]

    def pent(c, dn, sd, ht, hw, sc=1.0):
        return [c + (sd * (x * hw) + dn * (y * ht)) * sc for x, y in ((-0.62, 1.0), (0.62, 1.0), (1.0, -0.3), (0.0, -1.0), (-1.0, -0.3))]

    # the palm alone, to start each finger 3 mm clear of it (a glove's palm passes through that gap)
    palm = Mesh("palm")
    prow = [[palm.v(p, {}) for p in r] for r in arm_rings[AI["wrist"]:]]
    for i in range(len(prow) - 1):
        cen = (sum(arm_rings[AI["wrist"] + i], Vector((0, 0, 0))) + sum(arm_rings[AI["wrist"] + i + 1], Vector((0, 0, 0)))) / 16
        for j in range(8):
            palm.f((prow[i][j], prow[i][(j + 1) % 8], prow[i + 1][(j + 1) % 8], prow[i + 1][j]), SKIN_C, inside=cen)
    palm.f(prow[-1], SKIN_C, inside=sum(arm_rings[-2], Vector((0, 0, 0))) / 8)
    palm_tree = palm.bvh()

    def clear_of_palm(pts, gap=0.0045):
        for p in pts:
            loc, nor, idx, dist = palm_tree.find_nearest(p)
            if dist < gap or (p - loc).dot(nor) < 0:
                return False
        return True

    finger_rings = []       # per finger: [(ring points, bone name)]
    for fi, segs in enumerate(fingers):
        first = 0
        start = None
        while first < 2 and start is None:
            name, a, b, ax, dn, sd, ht, hw = segs[first]
            L = (b - a).length
            s0 = -0.35 * L
            while s0 < 0.6 * L:
                if clear_of_palm(pent(a + ax * s0, dn, sd, ht, hw, 0.8)) and clear_of_palm(pent(a + ax * (s0 + 0.004), dn, sd, ht, hw, 1.0)):
                    start = s0
                    break
                s0 += 0.001
            if start is None:
                first += 1
        if start is None:
            raise RuntimeError("finger %d never leaves the palm" % (fi + 1))
        rings = []
        name, a, b, ax, dn, sd, ht, hw = segs[first]
        rings.append((pent(a + ax * start, dn, sd, ht, hw, 0.8), name))
        rings.append((pent(a + ax * (start + 0.004), dn, sd, ht, hw, 1.0), name))
        for s in range(first, 3):
            name, a, b, ax, dn, sd, ht, hw = segs[s]
            if s > first:
                rings.append((pent(a + ax * (ht * 0.45), dn, sd, ht, hw, 1.05), name))
            if s < 2:
                rings.append((pent(b - ax * (ht * 0.45), dn, sd, ht, hw, 1.05), name))
            else:
                rings.append((pent(b - ax * (ht * 0.7), dn, sd, ht, hw, 0.86), name))
                rings.append((pent(b, dn, sd, ht, hw, 0.5), name))
        finger_rings.append(rings)
    B.info["finger_start"] = [r[0][1] for r in finger_rings]

    for sfx in (".L", ".R"):
        left = sfx == ".L"
        P = (lambda p: p) if left else mir
        ck = (lambda k: k) if left else (lambda k: (NC - k) % NC)
        # arm
        rows = [[B.core[(i, ck(k))] for (i, k), j in sorted(hole.items(), key=lambda kv: kv[1])]]
        for i, r in enumerate(arm_rings[1:], 1):
            rows.append([m.v(P(p), W(p, left), ("arm", sfx, i, j)) for j, p in enumerate(r)])
        B.arm[sfx] = rows
        for i in range(len(rows) - 1):
            cen = (sum(arm_rings[i], Vector((0, 0, 0))) + sum(arm_rings[i + 1], Vector((0, 0, 0)))) / 16
            for j in range(8):
                j2 = (j + 1) % 8
                skin = i >= AI["wrist"]
                m.f((rows[i][j], rows[i][j2], rows[i + 1][j2], rows[i + 1][j]), jitter(SKIN_C if skin else LINEN_C, rng, 0.06),
                    SKIN if skin else CLOTH, ("arm", sfx, i, j), inside=P(cen))
        m.f(rows[-1], jitter(SKIN_C, rng, 0.05), SKIN, ("arm", sfx, len(rows) - 1, 0), inside=P(sum(arm_rings[-2], Vector((0, 0, 0))) / 8))
        # fingers and thumb: one tube each, every ring rigid on its own finger bone
        for fi, rings in enumerate(finger_rings):
            sub = Mesh("f")
            ws = [{(n if left else rigmod.mirror_name(n)): 1.0} for _, n in rings]
            loft(sub, [[P(p) for p in r] for r, _ in rings], SKIN_C, SKIN, ws, rng, tag=("finger", sfx, fi + 1, 0), amount=0.05)
            if fi == 0:
                # thenar web: a skirt of skin from the thumb's root ring down onto the palm, so the thumb is joined to the hand
                root = rings[0][0]
                rc = sum(root, Vector((0, 0, 0))) / len(root)
                foot_c = palm_tree.find_nearest(rc)[0]
                base = []
                for p in root:
                    q = palm_tree.find_nearest(p)[0]
                    loc, nor, _, _ = palm_tree.find_nearest(foot_c + (q - foot_c) * 1.7)
                    base.append(loc + nor * 0.0004)
                bi = [sub.v(P(q), W(q, left), ("finger", sfx, 1, 0)) for q in base]
                for j in range(len(root)):
                    j2 = (j + 1) % len(root)
                    sub.f((j, j2, bi[j2], bi[j]), jitter(SKIN_C, rng, 0.05), SKIN, ("finger", sfx, 1, 0), inside=P((rc + foot_c) / 2))
            for vi in range(len(sub.verts)):
                sub.vtag[vi] = ("finger", sfx, fi + 1, 0)
            m.add(sub)
        # leg
        top = [B.core[(0, 0)]] + [B.core[(0, ck(k))] for k in range(1, 6)] + [B.core[(0, 6)], crotch]
        rows = [top]
        for i, r in enumerate(leg_rings[1:], 1):
            rows.append([m.v(P(p), W(p, left), ("leg", sfx, i, j)) for j, p in enumerate(r)])
        B.leg[sfx] = rows
        for i in range(len(rows) - 1):
            c0 = leg_axis(LEG[i][1])
            c1 = leg_axis(LEG[i + 1][1])
            for j in range(8):
                j2 = (j + 1) % 8
                col = BRAIES_C if i < 1 else HOSE_C
                m.f((rows[i][j], rows[i][j2], rows[i + 1][j2], rows[i + 1][j]), jitter(col, rng, 0.06), CLOTH,
                    ("leg", sfx, i, j), inside=P((c0 + c1) / 2))
        # foot, welded to the ankle ring through the hole in its top
        frows = [[m.v(P(p), W(p, left), ("foot", sfx, i, j)) for j, p in enumerate(r)] for i, r in enumerate(foot_rings)]
        B.info.setdefault("foot", {})[sfx] = frows
        for i in range(len(frows) - 1):
            cen = (sum(foot_rings[i], Vector((0, 0, 0))) + sum(foot_rings[i + 1], Vector((0, 0, 0)))) / 12
            for j in range(6):
                if j == 3 and 1 <= i <= 3:
                    continue
                j2 = (j + 1) % 6
                m.f((frows[i][j], frows[i][j2], frows[i + 1][j2], frows[i + 1][j]), jitter(HOSE_C, rng, 0.06), CLOTH, ("foot", sfx, i, j), inside=P(cen))
        mid = sum(foot_rings[4], Vector((0, 0, 0))) / 6
        m.f(frows[0], jitter(HOSE_C, rng, 0.05), CLOTH, ("foot", sfx, -1, 0), inside=P(mid))
        m.f(frows[-1], jitter(HOSE_C, rng, 0.05), CLOTH, ("foot", sfx, len(frows) - 1, 0), inside=P(mid))
        # ankle ring j: 0 front-inner, 1 front, 2 front-outer, 3 outer, 4 back-outer, 5 back, 6 back-inner, 7 inner
        holev = {2: frows[4][3], 3: frows[3][3], 4: frows[2][3], 5: frows[1][3], 6: frows[1][4], 7: frows[2][4], 0: frows[3][4], 1: frows[4][4]}
        last = len(rows) - 1
        for j in range(8):
            j2 = (j + 1) % 8
            m.f((rows[last][j], rows[last][j2], holev[j2], holev[j]), jitter(HOSE_C, rng, 0.06), CLOTH, ("leg", sfx, last, j), inside=P(leg_axis(0.08)))
    refine_detail(R, B, rng, log)
    muscles(R, B, log, PHYSIQUES[physique])
    B.info["physique"] = physique
    face_details(R, B, rng, W)
    log("LP body: %d verts, %d tris, forearm twist carried %.1f deg, heel %.3f toe %.3f" % (len(m.verts), m.tri_count(), B.info["forearm_twist"], heel, toe))
    return B


DETAIL_LEVEL = 1        # subdivision levels over trunk, head, arms (to the wrist) and legs; 0 = the 6k-triangle classes

# Physique per class (owner, 6 Dec 2026: "для воина более мускулистой"). The value scales the muscle field; the
# skeleton, joints and weights stay those of the rig, so every clip still applies.
PHYSIQUES = {"lean": 0.0, "muscular": 1.7}


def muscles(R, B, log, scale):
    """Muscle volume over the rig's own proportions: capsules (segment a-b, reach r, height h) under the main muscle
    groups of the left side, mirrored. Each body vertex of the trunk, neck, arms and legs moves out along its normal
    by the sum of h * (1 - (d / r)^2)^2 over the capsules, d its distance to the capsule's segment, at most 42 mm.
    Hands, feet and the face (above the jaw) keep their shape."""
    if scale <= 0:
        return
    m = B.mesh
    full = R.full[0]
    X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
    S, E, Wr = R.pos["upperarm01.L"], R.pos["lowerarm01.L"], R.pos["wrist.L"]
    H, Kn, A = R.pos["upperleg01.L"], R.pos["lowerleg01.L"], R.pos["foot.L"]

    def front(x, z):
        return R.ray_in(full, Vector((x, 0.6, z)), (0, -1, 0), 1.2).y

    def back(x, z):
        return R.ray_in(full, Vector((x, -0.6, z)), (0, 1, 0), 1.2).y

    def mid(x, z):
        return (front(x, z) + back(x, z)) / 2

    caps = [
        ("deltoid", S + Z * 0.015 - X * 0.004, S.lerp(E, 0.38), 0.085, 0.020),
        ("biceps", S.lerp(E, 0.30) + Y * 0.022, S.lerp(E, 0.80) + Y * 0.020, 0.055, 0.014),
        ("triceps", S.lerp(E, 0.22) - Y * 0.024, S.lerp(E, 0.75) - Y * 0.022, 0.055, 0.012),
        ("forearm", E.lerp(Wr, 0.06), E.lerp(Wr, 0.50), 0.055, 0.010),
        ("pectoral", Vector((-0.03, front(-0.03, 1.30) - 0.018, 1.30)), Vector((-0.13, front(-0.13, 1.335) - 0.02, 1.335)), 0.075, 0.018),
        ("serratus", Vector((-0.125, front(-0.125, 1.20) - 0.03, 1.20)), Vector((-0.14, front(-0.14, 1.25) - 0.035, 1.25)), 0.05, 0.005),
        ("trapezius", Vector((-0.035, back(-0.035, 1.50) + 0.025, 1.505)), Vector((-0.15, back(-0.15, 1.455) + 0.03, 1.465)), 0.065, 0.018),
        ("latissimus", Vector((-0.145, back(-0.145, 1.31) + 0.035, 1.31)), Vector((-0.125, back(-0.125, 1.15) + 0.03, 1.15)), 0.07, 0.016),
        ("infraspinatus", Vector((-0.09, back(-0.09, 1.37) + 0.025, 1.37)), None, 0.07, 0.008),
        ("neck", Vector((-0.03, mid(-0.03, 1.49) + 0.01, 1.49)), Vector((-0.03, mid(-0.03, 1.525) + 0.01, 1.525)), 0.045, 0.009),
        ("gluteus", Vector((-0.085, back(-0.085, 0.95) + 0.035, 0.95)), None, 0.08, 0.010),
        ("quadriceps", H.lerp(Kn, 0.20) + Y * 0.03 - X * 0.008, H.lerp(Kn, 0.80) + Y * 0.03, 0.09, 0.018),
        ("hamstrings", H.lerp(Kn, 0.25) - Y * 0.03, H.lerp(Kn, 0.75) - Y * 0.03, 0.08, 0.012),
        ("calf", Kn.lerp(A, 0.12) - Y * 0.035, Kn.lerp(A, 0.45) - Y * 0.035, 0.065, 0.013),
    ]

    def dist(p, a, b):
        if b is None:
            return (p - a).length
        ab = b - a
        t = max(0.0, min(1.0, (p - a).dot(ab) / ab.dot(ab)))
        return (p - (a + ab * t)).length

    def field(p):
        h = 0.0
        for _, a, b, r, amp in caps:
            for q in (p, Vector((-p.x, p.y, p.z))):        # the left capsules and their mirror images
                x = dist(q, a, b) / r
                if x < 1.0:
                    h += amp * (1 - x * x) ** 2
        return min(0.042, h * scale)

    normals = m.vertex_normals()
    moved, most = 0, 0.0
    for vi, t in enumerate(m.vtag):
        if not t or t[0] not in ("core", "arm", "leg", "crotch"):
            continue
        p = m.verts[vi]
        if t[0] == "core" and p.z > 1.56:
            continue
        h = field(p)
        if h > 1e-5:
            m.verts[vi] = p + normals[vi] * h
            moved += 1
            most = max(most, h)
    log("body physique: muscle field x%.2f, %d vertices moved, at most %.1f mm" % (scale, moved, most * 1000))


def refine_detail(R, B, rng, log):
    """The 20k-triangle classes (owner, 6 Dec 2026): subdivide the trunk, head, arms down to the wrist and the legs
    down to the ankle. Hands, fingers and feet keep their own pieces. Every new vertex moves along the surface normal
    onto the reference body (at most 6 mm in, 12 mm out); the mid-plane stays on it and the inner thighs keep
    INNER_GAP. Garments laid over these faces come out as fine as the skin under them."""
    from lpmesh import refine
    m = B.mesh
    full = R.full[0]

    def detail(t):
        if not t:
            return False
        if t[0] in ("core", "leg"):
            return True
        return t[0] == "arm" and t[2] < AI["wrist"]

    def onto_reference(p, n, ids):
        q = p.copy()
        hit = R.ray_in(full, p + n * 0.03, -n, 0.06)
        if hit is not None:
            d = (hit - p).dot(n)
            if -0.006 <= d <= 0.012:
                q = p + n * d
        if all(abs(m.verts[i].x) < 1e-7 for i in ids):
            q.x = 0.0
        if all(m.vtag[i] and m.vtag[i][0] == "leg" for i in ids):
            q.x = min(q.x, -INNER_GAP) if p.x < 0 else max(q.x, INNER_GAP)
        return q

    before = m.tri_count()
    for _ in range(DETAIL_LEVEL):
        refine(m, detail, onto_reference, rng)
    log("body detail: %d levels, %d -> %d triangles" % (DETAIL_LEVEL, before, m.tri_count()))


def face_details(R, B, rng, W):
    """The face, laid on the head in small faceted pieces, all on the head bone: a nose with bridge, tip, wings and
    nostrils, eyes (white, iris, upper lid with its shadow, lower lid), brow ridges, upper and lower lip with the
    dark line between them, ears, and a stubble tone on the jaw. Sizes are a grown man's (mm): eye 29 wide, 63 between
    the pupils, nose 33 across the wings, mouth 47 wide, ear 65 tall. Nothing stands more than 10 mm off the skull
    (lips under 2 mm), so helms and coifs laid over the head keep their clearance."""
    m = B.mesh
    tree = m.bvh()
    full = R.full[0]
    wh = {"head": 1.0}
    Y = Vector((0, 1, 0))

    def on_ref(x, z):
        return full.ray_cast(Vector((x, 0.6, z)), Vector((0, -1, 0)), 1.0)[0]

    def on_me(x, z, lift=0.0012):
        p = tree.ray_cast(Vector((x, 0.6, z)), Vector((0, -1, 0)), 1.0)[0]
        return Vector((p.x, p.y + lift, p.z))

    def mid_ref(z, lo, hi):
        """A point of the reference's own profile on the mid-line, kept lo..hi proud of this head."""
        me, ref = on_me(0, z, 0.0), on_ref(0, z)
        y = ref.y if ref is not None else me.y + lo
        return Vector((0, min(max(y, me.y + lo), me.y + hi), z))

    hc = Vector((0, on_me(0, 1.66, 0.0).y - 0.09, 1.66))        # inside the head: every piece faces away from it
    skin = lambda k=1.0, a=0.04: jitter((SKIN_C[0] * k, SKIN_C[1] * k, SKIN_C[2] * k), rng, a)

    def V(p, tag):
        return m.v(p, wh, (tag, 0, 0))

    def F(ids, col, tag, inside=None):
        m.f(ids, col, SKIN, (tag, 0, 0), inside=inside or hc)

    # stubble: a darker, greyer tone on the chin, jaw and upper lip
    for fi, t in enumerate(m.tags):
        if not t or t[0] != "core" or m.kinds[fi] != SKIN or m.cols[fi][0] < 0.2:
            continue
        cen = sum((m.verts[i] for i in m.faces[fi]), Vector((0, 0, 0))) / len(m.faces[fi])
        if cen.y < hc.y + 0.035 or cen.z < 1.548:
            continue
        top = 1.613 if abs(cen.x) < 0.028 else 1.596 + 0.45 * (abs(cen.x) - 0.028)
        if cen.z < top:
            c = m.cols[fi]
            m.cols[fi] = (c[0] * 0.58 + 0.085, c[1] * 0.58 + 0.07, c[2] * 0.58 + 0.062)

    # nose: bridge, tip, wings, dark nostrils under the tip
    tip = on_ref(0, 1.637)
    tip.x = 0.0
    root = V(on_me(0, 1.687, 0.0006), "nose")
    bridge = V(mid_ref(1.662, 0.003, 0.011), "nose")
    t = V(tip, "nose")
    under = V(mid_ref(1.6265, 0.003, 0.008), "nose")
    col_base = V(on_me(0, 1.6205, 0.0006), "nose")
    for sx in (-1, 1):
        r1 = V(on_me(sx * 0.0085, 1.685, 0.0003), "nose")
        m1 = V(on_me(sx * 0.0115, 1.660, 0.0004), "nose")
        alar = V(on_me(sx * 0.0175, 1.6305, 0.0004), "nose")
        wing = V(on_me(sx * 0.0122, 1.6345, 0.0058), "nose")
        nb = V(on_me(sx * 0.0118, 1.6212, 0.0005), "nose")
        F((root, r1, m1, bridge), skin(1.0), "nose")
        F((bridge, m1, wing, t), skin(1.03), "nose")
        F((m1, alar, wing), skin(0.95), "nose")
        F((wing, alar, nb), skin(0.9), "nose")
        F((t, wing, under), skin(0.86), "nose")
        F((under, wing, nb), skin(0.74), "nose")
        hole = [m.verts[under].lerp(m.verts[wing], 0.30), m.verts[wing].lerp(m.verts[nb], 0.45), m.verts[under].lerp(m.verts[nb], 0.62)]
        F([V(q + Vector((0, 0.0002, -0.0004)), "nose") for q in hole], (0.07, 0.04, 0.035), "nose")
        F((under, nb, col_base), skin(0.8), "nose")

    white, iris = (0.285, 0.272, 0.243), (0.07, 0.048, 0.034)
    for sx in (-1, 1):
        E = lambda x, z, lift: V(on_me(sx * x, z, lift), "eye")
        # the eye: almond opening, iris, upper lid standing proud with a shadow under it, lower lid
        ci, co = E(0.0175, 1.6722, 0.0009), E(0.0470, 1.6738, 0.0009)
        l1, l2 = E(0.0262, 1.6692, 0.0008), E(0.0392, 1.6695, 0.0008)
        u1, u2 = E(0.0270, 1.6780, 0.0008), E(0.0400, 1.6774, 0.0008)
        F((ci, l1, l2, co, u2, u1), white, "eye")
        # the iris: a hexagon, its top under the lid
        F([E(0.0326 + 0.0042 * math.cos(math.radians(a)), min(1.6774, 1.6742 + 0.0042 * math.sin(math.radians(a))), 0.0013) for a in range(0, 360, 60)][::sx], iris, "eye")
        lu1, lu2 = E(0.0270, 1.6778, 0.0027), E(0.0400, 1.6772, 0.0027)
        t0, t1, t2, t3 = E(0.0158, 1.6768, 0.0004), E(0.0268, 1.6848, 0.0007), E(0.0412, 1.6840, 0.0007), E(0.0498, 1.6772, 0.0004)
        F((ci, lu1, t1, t0), skin(0.84), "eye")
        F((lu1, lu2, t2, t1), skin(0.88), "eye")
        F((lu2, co, t3, t2), skin(0.84), "eye")
        F((ci, u1, lu1), DARK_C, "eye")
        F((u1, u2, lu2, lu1), DARK_C, "eye")
        F((u2, co, lu2), DARK_C, "eye")
        ll1, ll2 = E(0.0262, 1.6688, 0.0019), E(0.0392, 1.6691, 0.0019)
        b1, b2 = E(0.0255, 1.6655, 0.0004), E(0.0395, 1.6658, 0.0004)
        F((ci, b1, ll1), skin(0.9), "eye")
        F((ll1, b1, b2, ll2), skin(0.93), "eye")
        F((ll2, b2, co), skin(0.9), "eye")
        F((ci, ll1, l1), skin(0.7), "eye")
        F((l1, ll1, ll2, l2), skin(0.7), "eye")
        F((l2, ll2, co), skin(0.7), "eye")
        # brow ridge: hair on top, shaded skin under it
        rows = []
        for x, z, h in ((0.0100, 1.6868, 0.0028), (0.0320, 1.6912, 0.0038), (0.0550, 1.6896, 0.0024)):
            rows.append((E(x, z - 0.0036, 0.0005), E(x, z, h), E(x, z + 0.0042, 0.0004)))
        for a, b in zip(rows, rows[1:]):
            F((a[0], b[0], b[1], a[1]), skin(0.72), "eye")
            F((a[1], b[1], b[2], a[2]), jitter(HAIR_C, rng, 0.08), "eye")
        F(rows[0], jitter(HAIR_C, rng, 0.08), "eye")
        F(rows[-1], jitter(HAIR_C, rng, 0.08), "eye")

    # mouth: upper lip with its two peaks, the dark line, the fuller lower lip
    lip_u, lip_l, line = (0.305, 0.17, 0.142), (0.345, 0.195, 0.16), (0.085, 0.04, 0.035)
    M = lambda x, z, lift: V(on_me(x, z, lift), "mouth")
    uc_top, uc_low = M(0, 1.6062, 0.0011), M(0, 1.6012, 0.0019)
    lc_top, lc_low = M(0, 1.5990, 0.0015), M(0, 1.5918, 0.0010)
    for sx in (-1, 1):
        pk, us = M(sx * 0.0065, 1.6078, 0.0011), M(sx * 0.0160, 1.6045, 0.0007)
        um, lm = M(sx * 0.0130, 1.6012, 0.0015), M(sx * 0.0130, 1.5988, 0.0012)
        k, ll = M(sx * 0.0235, 1.5998, 0.0004), M(sx * 0.0125, 1.5925, 0.0009)
        F((uc_top, pk, um, uc_low), jitter(lip_u, rng, 0.05), "mouth")
        F((pk, us, k, um), jitter(lip_u, rng, 0.05), "mouth")
        F((uc_low, um, lm, lc_top), line, "mouth")
        F((um, k, lm), line, "mouth")
        F((lc_top, lm, ll, lc_low), jitter(lip_l, rng, 0.05), "mouth")
        F((lm, k, ll), jitter(lip_l, rng, 0.05), "mouth")

    # ears: a shallow shell, joined to the head at the front, standing off it at the back
    ey = (m.verts[B.core[(CI["nose"], 0)]].y + m.verts[B.core[(CI["nose"], 6)]].y) / 2 - 0.008
    for sx in (-1, 1):
        def S(dy, z, out):
            p = tree.ray_cast(Vector((sx * 0.4, ey + dy, z)), Vector((-sx, 0, 0)), 1.0)[0]
            return Vector((p.x + sx * out, p.y, p.z))

        outline = ((0.010, 1.686, 0.0018), (-0.004, 1.693, 0.0065), (-0.018, 1.684, 0.0095), (-0.022, 1.662, 0.0095),
                   (-0.012, 1.638, 0.0065), (0.000, 1.628, 0.003), (0.008, 1.642, 0.0015), (0.011, 1.664, 0.003))
        ring = [V(S(*o), "ear") for o in outline]
        cen = V(S(-0.004, 1.662, 0.0032), "ear")
        mid = S(-0.004, 1.662, 0.0) - Vector((sx * 0.02, 0, 0))
        for i in range(len(ring)):
            F((cen, ring[i], ring[(i + 1) % len(ring)]), skin(0.8 if i in (2, 3, 7) else 0.92), "ear", inside=mid)
        feet = {i: V(S(outline[i][0] * 0.5 - 0.002, 1.662 + (outline[i][1] - 1.662) * 0.7, 0.0003), "ear") for i in (1, 2, 3, 4, 5)}
        for i in (1, 2, 3, 4):
            F((ring[i], ring[i + 1], feet[i + 1], feet[i]), skin(0.74), "ear", inside=mid + Vector((0, 0.004, 0)))
