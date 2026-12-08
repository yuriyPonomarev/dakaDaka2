"""The player's weapons rebuilt low-poly in the gauntlets' look (faceted faces with jittered vertex colours, surface kind
per face for the shader's grain). Sizes, grip origin and far end follow the models the game holds now
(reference.py / Logs/review/lowpoly-weapons-20261207/reference/measure.json), so grips, hitboxes and poses stay as they are.

Blender space: grip at the origin, tip / head +Z, flat face +Y, edge X. Shield: origin at the centre, face +Y, top +Z.
Crossbow: the crossbow root frame (Blender x across the prod, y = Unity +Z muzzle, z up), prod tips at (+-0.25, -0.025, 0).
"""
import math

from mathutils import Vector, Matrix

from parts import (Builder, V, cen, lerp_table, blade, blade_stations, octa, rect, ngon, place, transport_frames, smooth,
                   WOOD, METAL, CLOTH, STEEL, BLADE, EDGE, FULLER, IRON, BLUED, BRASS, LEATHER, LEATHER_DK, WOOD_C,
                   ASH, WOOD_DK, CORD, PAINT_W, PAINT_R, CHAR, HORN)

ROT_X90 = Matrix.Rotation(math.radians(-90), 4, "X")      # local +Z -> world +Y (a disc facing the flat side)
ROT_Y90 = Matrix.Rotation(math.radians(90), 4, "Y")       # local +Z -> world +X


def T(x, y, z):
    return Matrix.Translation(V(x, y, z))


# ------------------------------------------------------------------ shared hilt pieces

def straight_guard(B, half_len, z, ha, hb, rise=0.0, end_scale=0.7, flare=0.0, col=IRON, n=9, chamfer=0.35):
    """Cross-guard along X at height z; its ends rise by `rise` (towards the blade) and taper to end_scale (flare widens the tip)."""
    path, secs = [], []
    for k in range(n):
        u = -1 + 2 * k / (n - 1)
        a = abs(u)
        path.append(V(u * half_len, 0, z + rise * a ** 2))
        s = 1 - (1 - end_scale) * a ** 1.5 + flare * max(0.0, a - 0.75) / 0.25
        secs.append(octa(ha * s, hb * s, min(ha, hb) * s * chamfer))
    return B.sweep(path, secs, col, METAL, up=V(0, 0, 1))


def grip(B, z0, z1, r, col_core=LEATHER_DK, col_wrap=LEATHER, pitch=0.013, sides=8, rx=1.0, ry=0.86, swell=0.0, wrap=True, kind=CLOTH):
    """An oval grip core (8 facets) and a lapped leather strap wound round it."""
    def rad(z):
        t = (z - z0) / (z1 - z0)
        return r * (1 + swell * math.sin(math.pi * t))
    n = max(3, int((z1 - z0) / 0.02) + 2)
    prof = [(z0 + (z1 - z0) * k / (n - 1), rad(z0 + (z1 - z0) * k / (n - 1))) for k in range(n)]
    B.lathe(prof, sides, col_core, kind, rx=rx, ry=ry, phase=math.pi / sides)
    if wrap:
        B.helix_wrap(z0 + 0.003, z1 - 0.003, lambda z: rad(z) * 0.98, pitch, pitch * 1.2, 0.0024, col_wrap, kind, per_turn=8, rx=rx, ry=ry)


def collar(B, z, h, r, col=IRON, sides=8, rx=1.0, ry=0.86, kind=METAL):
    B.lathe([(z - h / 2, r * 0.92), (z - h / 2 + h * 0.25, r), (z + h / 2 - h * 0.25, r), (z + h / 2, r * 0.92)], sides, col, kind,
            rx=rx, ry=ry, phase=math.pi / sides)


def peen(B, z, r=0.0055, h=0.005, col=IRON):
    """The riveted end of the tang under the pommel."""
    B.lathe([(z, r), (z - h * 0.6, r * 0.9), (z - h, 0.0)], 6, col, METAL, cap0=True)


# ------------------------------------------------------------------ swords

def short_sword(rng):
    """Ashen short sword (0.62 m grip-to-tip): wide tapering blade with a fuller, upturned bar guard, leather wrap, wheel pommel."""
    B = Builder("ShortSword", rng)
    hw = [(0.09, 0.0292), (0.13, 0.0288), (0.40, 0.0222), (0.50, 0.0196), (0.55, 0.0165), (0.585, 0.0105), (0.605, 0.0055)]
    th = [(0.09, 0.0048), (0.45, 0.0040), (0.60, 0.0026)]
    blade(B, blade_stations(0.086, 0.603, hw, th, 13, fuller=(0.10, 0.40, 0.0062)), 0.62)
    straight_guard(B, 0.070, 0.085, 0.0085, 0.0105, rise=0.009, end_scale=0.72, flare=0.25)
    B.box(V(0, 0, 0.082), (0.012, 0.0125, 0.012), IRON, METAL, chamfer=0.004)                  # quillon block
    grip(B, -0.021, 0.074, 0.0158, swell=0.06)
    collar(B, 0.071, 0.008, 0.0172)
    # wheel pommel: a disc facing the flats with a raised boss and a bevelled rim
    B.lathe([(-0.0185, 0.0), (-0.0185, 0.010), (-0.0155, 0.0135), (-0.0145, 0.022), (-0.0095, 0.0285),
             (0.0095, 0.0285), (0.0145, 0.022), (0.0155, 0.0135), (0.0185, 0.010), (0.0185, 0.0)], 12, IRON, METAL,
            M=T(0, 0, -0.050) @ ROT_X90, phase=math.pi / 12)
    collar(B, -0.0215, 0.006, 0.0105, ry=1.0)
    peen(B, -0.0785)
    return [B.m]


def arming_sword(rng):
    """Arming sword (0.95 m): long fullered blade, arched quillons, brass-capped grip, brazil-nut pommel."""
    B = Builder("ArmingSword", rng)
    hw = [(0.06, 0.0240), (0.30, 0.0222), (0.76, 0.0176), (0.85, 0.0146), (0.91, 0.0092), (0.935, 0.0050)]
    th = [(0.06, 0.0043), (0.60, 0.0036), (0.93, 0.0024)]
    blade(B, blade_stations(0.064, 0.932, hw, th, 17, fuller=(0.075, 0.62, 0.0058)), 0.95)
    straight_guard(B, 0.0875, 0.059, 0.0058, 0.0074, rise=0.021, end_scale=0.66, flare=0.35)
    B.box(V(0, 0, 0.058), (0.0105, 0.0115, 0.010), IRON, METAL, chamfer=0.0035)
    grip(B, -0.027, 0.049, 0.0150, swell=0.10, pitch=0.011)
    collar(B, 0.047, 0.007, 0.0165, col=BRASS)
    collar(B, -0.0255, 0.007, 0.0160, col=BRASS)
    # brazil-nut pommel, wide across the edges
    B.lathe([(-0.0605, 0.0), (-0.0585, 0.012), (-0.0535, 0.026), (-0.0465, 0.0345), (-0.0395, 0.0335), (-0.0335, 0.024),
             (-0.0290, 0.012), (-0.0285, 0.0)], 10, IRON, METAL, ry=0.47)
    peen(B, -0.0605, r=0.005)
    return [B.m]


def rapier(rng):
    """Ember rapier (1.0 m): slim diamond blade with a ricasso, blued swept hilt (quillons, knuckle bow, side rings, pas d'ane),
    wire grip between brass collars, pear pommel."""
    B = Builder("Rapier", rng)
    hw = [(0.16, 0.0098), (0.20, 0.0098), (0.21, 0.0122), (0.45, 0.0112), (0.75, 0.0088), (0.92, 0.0058), (0.975, 0.0028)]
    th = [(0.16, 0.0050), (0.21, 0.0046), (0.60, 0.0034), (0.97, 0.0018)]
    st = blade_stations(0.158, 0.975, hw, th, 18, e_frac=0.55, ridge=1.12)
    st = [(z, w, t, e if z > 0.205 else 0.0025, fw, tm if z > 0.205 else t) for z, w, t, e, fw, tm in st]  # blunt ricasso
    blade(B, st, 1.0, edge_col=BLADE, flat_col=STEEL, ridge_col=EDGE)
    rod = lambda r: ngon(6, r, r, math.pi / 6)
    # quillons: an S along X, the end on the knuckle-bow side dips towards the hand
    q = smooth([V(-0.128, 0, 0.098), V(-0.10, 0, 0.108), V(-0.06, 0, 0.118), V(-0.02, 0, 0.122), V(0.02, 0, 0.122), V(0.06, 0, 0.125),
                V(0.10, 0, 0.134), V(0.128, 0, 0.146)], 2)
    B.sweep(q, [rod(0.0042 + 0.0012 * (1 - abs(p.x) / 0.128)) for p in q], BLUED, METAL)
    for p in (q[0], q[-1]):
        B.lathe([(-0.0075, 0.0), (-0.005, 0.0055), (0.0, 0.0068), (0.005, 0.0055), (0.0075, 0.0)], 6, BLUED, METAL, M=T(p.x, p.y, p.z))
    # knuckle bow from the quillon block round the hand to the pommel
    k = [V(-0.012, 0, 0.116), V(-0.040, 0, 0.104), V(-0.060, 0, 0.074), V(-0.068, 0, 0.030), V(-0.064, 0, -0.016),
         V(-0.050, 0, -0.056), V(-0.030, 0, -0.082), V(-0.011, 0, -0.092)]
    B.sweep(smooth(k, 3), rod(0.0038), BLUED, METAL)
    # side rings on both flats and the pas d'ane loops over the ricasso
    for s in (1, -1):
        ring = [V(0.030 * math.cos(a), s * (0.030 + 0.028 * math.sin(a)), 0.112 - 0.012 * math.sin(a))
                for a in [2 * math.pi * i / 16 for i in range(16)]]
        B.sweep(ring, rod(0.0030), BLUED, METAL, up=V(0, 0, 1), closed=True)
    for s in (1, -1):
        loop = [V(s * 0.006, 0, 0.124), V(s * 0.018, 0, 0.134), V(s * 0.022, 0, 0.148), V(s * 0.016, 0, 0.160), V(s * 0.0085, 0, 0.165)]
        B.sweep(loop, rod(0.0030), BLUED, METAL, up=V(0, 1, 0))
    B.box(V(0, 0, 0.117), (0.0105, 0.0095, 0.009), BLUED, METAL, chamfer=0.003)
    # grip: twisted wire between Turk's-head collars
    grip_r = [(-0.058, 0.0128), (-0.04, 0.0142), (0.03, 0.0150), (0.10, 0.0128)]
    B.lathe(grip_r, 8, BLUED, METAL, ry=0.85, phase=math.pi / 8)
    B.helix_wrap(-0.055, 0.099, lambda z: lerp_table(grip_r, z) * 0.99, 0.0052, 0.0058, 0.0016, STEEL, METAL, per_turn=8, ry=0.85)
    collar(B, 0.1035, 0.008, 0.0145, col=BRASS)
    collar(B, -0.0605, 0.007, 0.0140, col=BRASS)
    # pear pommel with a brass button
    B.lathe([(-0.1185, 0.0), (-0.1170, 0.0070), (-0.1100, 0.0145), (-0.0980, 0.0190), (-0.0840, 0.0182), (-0.0720, 0.0130),
             (-0.0650, 0.0085), (-0.0640, 0.0)], 8, BLUED, METAL, phase=math.pi / 8)
    B.lathe([(-0.1225, 0.0), (-0.1215, 0.0035), (-0.1180, 0.0045), (-0.1170, 0.0)], 6, BRASS, METAL)
    return [B.m]


def two_handed_sword(rng):
    """Two-handed sword (1.25 m): long grip with a centre ring, wide guard with flared ends, ricasso with lugs, fullered blade,
    faceted scent-stopper pommel."""
    B = Builder("TwoHandedSword", rng)
    hw = [(0.335, 0.0292), (0.70, 0.0285), (1.00, 0.0252), (1.12, 0.0220), (1.19, 0.0160), (1.225, 0.0085), (1.235, 0.0060)]
    th = [(0.335, 0.0056), (0.80, 0.0047), (1.23, 0.0030)]
    blade(B, blade_stations(0.336, 1.234, hw, th, 20, fuller=(0.35, 0.95, 0.0068)), 1.25)
    # ricasso (blunt, narrow), its lugs, and the leather on it
    B.loft([[V(x, y, z) for x, y in octa(0.0145, 0.0052, 0.0026)] for z in (0.236, 0.27, 0.30, 0.338)], STEEL, METAL)
    for s in (1, -1):
        lug = [V(s * 0.012, 0, 0.312), V(s * 0.024, 0, 0.319), V(s * 0.034, 0, 0.332)]
        B.sweep(lug, [octa(0.0042, 0.0034, 0.0012), octa(0.0036, 0.0030, 0.001), octa(0.0016, 0.0014, 0.0005)], IRON, METAL, up=V(0, 1, 0))
    straight_guard(B, 0.155, 0.226, 0.0085, 0.0098, rise=0.012, end_scale=0.78, flare=0.55)
    B.box(V(0, 0, 0.226), (0.016, 0.0135, 0.016), IRON, METAL, chamfer=0.005)
    grip(B, 0.030, 0.208, 0.0170, swell=0.05, pitch=0.014)
    grip(B, -0.140, 0.020, 0.0160, swell=0.05, pitch=0.014)
    collar(B, 0.025, 0.012, 0.0215, col=IRON)
    collar(B, 0.204, 0.008, 0.0190)
    collar(B, -0.139, 0.007, 0.0180)
    # scent-stopper pommel (octagonal, facets alternate light and dark)
    B.lathe([(-0.2105, 0.0), (-0.2085, 0.0105), (-0.1960, 0.0225), (-0.1810, 0.0305), (-0.1690, 0.0285), (-0.1560, 0.0185),
             (-0.1470, 0.0125), (-0.1430, 0.0125), (-0.1425, 0.0)], 8, IRON, METAL, phase=math.pi / 8,
            colfn=lambda k, i: ((STEEL if i % 2 else IRON), METAL) if k >= 0 else None)
    peen(B, -0.2105, r=0.0055)
    return [B.m]


# ------------------------------------------------------------------ maul

def warden_maul(rng):
    """Warden maul (1.0 m grip-to-head end): ash haft with a leather grip and iron butt cap, iron langets, an octagonal
    forged head whose striking faces are bevelled and worn bright."""
    B = Builder("WardenMaul", rng, amount=0.08)
    # haft: eight facets, slightly thicker under the head
    prof = [(z, 0.0170 + 0.0025 * max(0.0, (z - 0.55) / 0.33)) for z in [-0.128 + 0.055 * k for k in range(19)] if z < 0.90] + [(0.905, 0.0195)]
    B.lathe(prof, 8, ASH, WOOD, ry=0.88, phase=math.pi / 8)
    B.helix_wrap(-0.115, 0.135, lambda z: 0.0170, 0.016, 0.019, 0.0026, LEATHER, CLOTH, per_turn=8, ry=0.88)
    collar(B, 0.140, 0.010, 0.0198, col=LEATHER_DK, kind=CLOTH)
    collar(B, -0.116, 0.008, 0.0198, col=LEATHER_DK, kind=CLOTH)
    # butt cap
    B.lathe([(-0.1395, 0.0), (-0.1395, 0.0175), (-0.1365, 0.0215), (-0.1280, 0.0215), (-0.1210, 0.0185), (-0.1200, 0.0)], 8, IRON, METAL,
            ry=0.88, phase=math.pi / 8)
    # langets: iron straps down both edges of the haft from the head, with rivets
    for s in (1, -1):
        B.box(V(s * 0.0185, 0, 0.815), (0.0022, 0.0085, 0.075), IRON, METAL, chamfer=0.0)
        for z in (0.765, 0.815, 0.865):
            B.stud(V(s * 0.0207, 0, z), V(s, 0, 0), 0.0045, 0.0028, STEEL)
    # head: octagon swept along X, striking faces bevelled
    path = [V(x, 0, 0.9435) for x in (-0.118, -0.109, -0.085, -0.050, -0.022, 0.022, 0.050, 0.085, 0.109, 0.118)]
    scale = [0.80, 1.0, 1.0, 0.97, 0.94, 0.94, 0.97, 1.0, 1.0, 0.80]
    secs = [octa(0.0565 * s, 0.051 * s, 0.017 * s) for s in scale]
    frames = [(V(1, 0, 0), V(0, 0, 1), V(0, -1, 0))] * len(path)

    def head_col(k, i):
        if k < 0 or k == len(path) - 1 or k in (0, len(path) - 2):
            return EDGE if k < 0 or k == len(path) - 1 else STEEL, METAL
        return None
    B.sweep(path, secs, IRON, METAL, frames=frames, colfn=head_col)
    # cheek bands where the haft passes the eye, and the wedge on top
    for x in (-0.034, 0.034):
        B.box(V(x, 0, 0.9435), (0.0545, 0.0595, 0.0045), STEEL, METAL, axes=(V(0, 1, 0), V(0, 0, 1), V(1, 0, 0)), chamfer=0.016)
    B.box(V(0, 0, 1.0005), (0.0170, 0.0060, 0.0012), WOOD_DK, WOOD)
    return [B.m]


# ------------------------------------------------------------------ shield

SH_HW = [(-0.400, 0.0), (-0.37, 0.040), (-0.33, 0.066), (-0.26, 0.097), (-0.18, 0.118), (-0.10, 0.135), (0.0, 0.147),
         (0.10, 0.154), (0.20, 0.157), (0.335, 0.157)]
SH_T = 0.012


def _sh_mid(x, z):
    return 0.040 * (1 - (x / 0.165) ** 2) - 0.006 + 0.006 * (1 - ((z - 0.02) / 0.42) ** 2)


def _sh_point(u, v):
    ztop = 0.335 + 0.065 * math.sqrt(max(0.0, 1 - u * u))
    z = -0.400 + (ztop + 0.400) * v
    x = u * lerp_table(SH_HW, min(z, 0.335))
    return x, z


def kite_shield(rng):
    """Emberbulwark kite shield (0.8 m): curved board painted bone-white with an oxblood cross, iron rim with nails,
    plank back with two leather straps and a guige."""
    B = Builder("KiteShield", rng)
    m = B.m
    nu, nv = 12, 20
    grid_f, grid_b = {}, {}
    tip_f = m.v(V(0, _sh_mid(0, -0.4) + SH_T / 2, -0.400), {})
    tip_b = m.v(V(0, _sh_mid(0, -0.4) - SH_T / 2, -0.400), {})
    for j in range(nv + 1):
        for i in range(nu + 1):
            if j == 0:
                grid_f[i, j], grid_b[i, j] = tip_f, tip_b
                continue
            u = -1 + 2 * i / nu
            x, z = _sh_point(u, (j / nv) ** 0.92)
            y = _sh_mid(x, z)
            grid_f[i, j] = m.v(V(x, y + SH_T / 2, z), {})
            grid_b[i, j] = m.v(V(x, y - SH_T / 2, z), {})

    def is_cross(i, j):
        uc = -1 + 2 * (i + 0.5) / nu
        x, z = _sh_point(uc, ((j + 0.5) / nv) ** 0.92)
        return abs(uc) < 0.17 or 0.125 <= z <= 0.20

    for j in range(nv):
        for i in range(nu):
            f = (grid_f[i, j], grid_f[i + 1, j], grid_f[i + 1, j + 1], grid_f[i, j + 1])
            b = (grid_b[i, j], grid_b[i + 1, j], grid_b[i + 1, j + 1], grid_b[i, j + 1])
            cf = cen([m.verts[k] for k in f])
            B.face(f, PAINT_R if is_cross(i, j) else PAINT_W, CLOTH, cf - V(0, 0.05, 0), amount=0.05)
            plank = (i // 2) % 2
            B.face(b, WOOD_C if plank else WOOD_DK, WOOD, cf + V(0, 0.05, 0), amount=0.09)
    # the outline: left edge up, top arc, right edge down; rim channel swept round it
    outline = [(0, j) for j in range(1, nv + 1)] + [(i, nv) for i in range(1, nu)] + [(nu, j) for j in range(nv, 0, -1)]
    pts = [(m.verts[grid_f[i, j]] + m.verts[grid_b[i, j]]) / 2 for i, j in outline]
    pts = [V(0, _sh_mid(0, -0.4), -0.400)] + pts
    # edge faces between front and back along the outline (under the rim)
    ring_f = [tip_f] + [grid_f[i, j] for i, j in outline]
    ring_b = [tip_b] + [grid_b[i, j] for i, j in outline]
    for k in range(len(ring_f)):
        a, b = k, (k + 1) % len(ring_f)
        f = (ring_f[a], ring_f[b], ring_b[b], ring_b[a])
        B.face(f, WOOD_DK, WOOD, V(0, 0.02, 0.0))
    frames = []
    n = len(pts)
    for k in range(n):
        t = (pts[(k + 1) % n] - pts[k - 1]).normalized()
        out = V(pts[k].x, 0, pts[k].z - 0.02)
        nrm = V(-2 * 0.040 * pts[k].x / 0.165 ** 2, 1, 0).normalized()      # board normal at the edge
        N = (out - t * out.dot(t) - nrm * out.dot(nrm)).normalized()
        frames.append((t, N, t.cross(N) if t.cross(N).dot(nrm) > 0 else -t.cross(N)))
    h = SH_T / 2 + 0.0022
    sec = [(0.0035, -h + 0.002), (0.0035, h - 0.002), (0.001, h), (-0.013, h), (-0.013, -h), (0.001, -h)]
    B.sweep(pts, sec, IRON, METAL, frames=frames, closed=True)
    # nails on the rim front
    for k in range(1, n, 3):
        T_, N_, B_ = frames[k]
        B.stud(pts[k] - N_ * 0.0065 + B_ * (h - 0.0002), B_, 0.0032, 0.0026, STEEL)
    # back: two vertical leather straps (enarmes) with rivets, a padded arm cushion and a guige strap
    for x in (-0.062, 0.062):
        yb = _sh_mid(x, 0.15) - SH_T / 2
        path = [V(x, yb - 0.002, 0.07), V(x, yb - 0.016, 0.10), V(x, yb - 0.020, 0.15), V(x, yb - 0.016, 0.20), V(x, yb - 0.002, 0.23)]
        B.sweep(path, rect(0.0035, 0.011), LEATHER, CLOTH, up=V(0, -1, 0))
        for z in (0.07, 0.23):
            B.stud(V(x, yb - 0.004, z), V(0, -1, 0), 0.0045, 0.003, IRON)
    guige = [V(x, _sh_mid(x, 0.30) - SH_T / 2 - 0.002 - 0.004 * (1 - (x / 0.13) ** 2), 0.29 + 0.03 * (1 - (x / 0.13) ** 2))
             for x in [-0.13 + 0.26 * k / 8 for k in range(9)]]
    B.sweep(guige, rect(0.003, 0.009), LEATHER, CLOTH, up=V(0, -1, 0))
    return [B.m]


# ------------------------------------------------------------------ torch

def pitch_torch(rng):
    """Pitch torch: crooked ash shaft, leather spiral grip, iron ferrule, cup and bands, charred pitch-soaked cloth head
    (the flame stays the game's own effect at 0.55 m)."""
    B = Builder("PitchTorch", rng, amount=0.08)

    def wood_r(z):
        t = min(1.0, max(0.0, (z + 0.085) / 0.385))
        s = min(1.0, max(0.0, (z - 0.32) / 0.15))
        return 0.0195 + (0.0165 - 0.0195) * t + 0.0065 * s * s * (3 - 2 * s)
    zs = [-0.085 + 0.555 * k / 12 for k in range(13)]
    rings = []
    for z in zs:
        r = wood_r(z)
        off = V(0.0015 * math.sin(z * 11), 0.001 * math.sin(z * 17), 0)
        rings.append([off + V(r * math.cos(a), r * math.sin(a), z) for a in [2 * math.pi * (i + 0.5) / 7 for i in range(7)]])
    B.loft(rings, ASH, WOOD)
    B.helix_wrap(-0.050, 0.207, lambda z: wood_r(z) + 0.0012, 0.0496, 0.052, 0.0026, LEATHER_DK, CLOTH, per_turn=10)
    collar(B, -0.055, 0.011, 0.0228, col=LEATHER, kind=CLOTH, ry=1.0)
    collar(B, 0.207, 0.013, 0.0219, col=LEATHER, kind=CLOTH, ry=1.0)
    collar(B, -0.077, 0.016, 0.0222, ry=1.0, sides=7)
    B.lathe([(-0.0865, 0.0), (-0.0865, 0.017), (-0.0845, 0.0215), (-0.080, 0.0215)], 7, IRON, METAL, cap1=False, phase=math.pi / 7)
    # forged cup and bands round the head
    B.lathe([(0.402, 0.0235), (0.416, 0.032), (0.424, 0.0375), (0.434, 0.0420), (0.437, 0.0390)], 9, IRON, METAL, cap1=False)
    # the cloth head: lumpy, wider in the middle, charred top
    rings = []
    hz = [0.430 + 0.135 * k / 6 for k in range(7)]
    for k, z in enumerate(hz):
        base = 0.034 + 0.0065 * math.sin(min(1.0, max(0.0, (z - 0.427) / 0.145)) * math.pi)
        rings.append([V((base + 0.0028 * math.sin(a * 3 + z * 73) + 0.0018 * math.sin(a * 7 - z * 41)) * math.cos(a),
                        (base + 0.0028 * math.sin(a * 3 + z * 73) + 0.0018 * math.sin(a * 7 - z * 41)) * math.sin(a), z)
                      for a in [2 * math.pi * i / 10 for i in range(10)]])
    rings.append([V(0, 0, 0.552)])           # a sunken, burnt crown
    B.loft(rings, CHAR, CLOTH, colfn=lambda k, i: ((WOOD_DK if (i + k) % 3 == 0 else CHAR), CLOTH) if k < 4 else (CHAR, CLOTH),
           amount=0.18)
    for z, r in ((0.445, 0.0437), (0.521, 0.0430)):
        collar(B, z, 0.007, r, ry=1.0, sides=10)
    return [B.m]


# ------------------------------------------------------------------ crossbow

def crossbow(rng):
    """Ember crossbow: walnut tiller with a deeper butt, horn nut, iron side plates and long trigger lever, a dark recurved
    prod lashed with cord and an iron bridle, stirrup in front. The string is the game's own (preview part only)."""
    B = Builder("Crossbow", rng, amount=0.08)
    top = -0.0045                         # the bolt rides on the tiller top, the string line is z = 0

    # tiller: sections along Y from the butt (y -0.45) to the nose (y 0.105)
    ty = [-0.452, -0.40, -0.33, -0.26, -0.20, -0.15, -0.10, -0.02, 0.05, 0.105]
    t_h = [0.056, 0.048, 0.040, 0.040, 0.046, 0.050, 0.048, 0.044, 0.042, 0.040]
    t_w = [0.030, 0.030, 0.031, 0.033, 0.038, 0.040, 0.038, 0.036, 0.036, 0.034]
    t_z = [top - 0.017, top - 0.010, top - 0.003, top, top, top, top, top, top, top]

    def tiller(y):
        hx = lerp_table(list(zip(ty, t_w)), y) / 2
        h = lerp_table(list(zip(ty, t_h)), y) / 2
        return hx, h, lerp_table(list(zip(ty, t_z)), y)
    ys = [-0.452, -0.44, -0.40, -0.36, -0.33, -0.29, -0.26, -0.23, -0.20, -0.175, -0.15, -0.12, -0.10, -0.06, -0.02, 0.02, 0.05, 0.08, 0.098, 0.105]
    rings = []
    for y in ys:
        hx, h, zt = tiller(y)
        c = 0.0065
        sec = [(hx, zt - c), (hx - c, zt), (-hx + c, zt), (-hx, zt - c), (-hx, zt - 2 * h + c), (-hx + c, zt - 2 * h),
               (hx - c, zt - 2 * h), (hx, zt - 2 * h + c)]
        if y <= -0.452 or y >= 0.105:
            sec = [(a * 0.86, zt - h + (b - (zt - h)) * 0.86) for a, b in sec]
        rings.append([V(a, y, b) for a, b in sec])

    def tiller_col(k, i):
        if k < 0 or k == len(ys) - 1:
            return WOOD_DK, WOOD
        if i == 1 and ys[k] > -0.16:
            return WOOD_DK, WOOD          # the bolt groove: a dark strip on top from the nut forward
        return None
    B.grain = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0)))      # grain along the tiller (Y)
    B.loft(rings, WOOD_C, WOOD, colfn=tiller_col)
    B.grain = None
    # butt plate and the cheek rest
    hx, h, zt = tiller(-0.4515)
    B.box(V(0, -0.4515, zt - h), (hx * 0.86 + 0.001, 0.0020, h * 0.86 + 0.001), IRON, METAL, chamfer=0.004)
    # nut (horn roller) and its iron side plates with pins
    B.lathe([(-0.017, 0.0), (-0.017, 0.0105), (0.017, 0.0105), (0.017, 0.0)], 8, HORN, METAL, M=T(0, -0.154, top - 0.003) @ ROT_Y90)
    for s in (1, -1):
        B.box(V(s * 0.0212, -0.155, -0.020), (0.0012, 0.014, 0.045), IRON, METAL, axes=(V(1, 0, 0), V(0, 0, 1), V(0, 1, 0)))
        for y in (-0.19, -0.154, -0.12):
            B.stud(V(s * 0.0225, y, -0.020), V(s, 0, 0), 0.0032, 0.0022, STEEL)
    # trigger lever under the tiller, hinged behind the nut, and its pivot block
    lever = [V(0, -0.135, -0.050), V(0, -0.18, -0.058), V(0, -0.25, -0.060), V(0, -0.32, -0.056), V(0, -0.355, -0.052)]
    B.sweep(lever, [octa(0.0045, 0.0055, 0.0015)] * 4 + [octa(0.0035, 0.0045, 0.0012)], IRON, METAL, up=V(1, 0, 0))
    B.box(V(0, -0.135, -0.046), (0.0075, 0.010, 0.008), IRON, METAL, chamfer=0.002)
    # bands round the tiller
    for y in (-0.255, 0.000, 0.065):
        hx, h, zt = tiller(y)
        B.box(V(0, y, zt - h), (hx + 0.0018, h + 0.0016, 0.0055), IRON, METAL, axes=(V(1, 0, 0), V(0, 0, 1), V(0, 1, 0)), chamfer=0.004)

    # prod: recurved, thick at the centre, tips on (+-0.25, -0.025, 0)
    def prod_c(x):
        a = abs(x) / 0.25
        return V(x, 0.052 - 0.066 * a ** 1.7 - 0.011 * max(0.0, a - 0.85) / 0.15, 0.0)
    xs = [-0.25 + 0.5 * k / 16 for k in range(17)]
    path = [prod_c(x) for x in xs]
    secs = []
    for x in xs:
        a = abs(x) / 0.25
        secs.append(octa(0.0140 - 0.0065 * a, 0.0160 - 0.0085 * a, 0.0045 - 0.002 * a))   # (height along z, depth along the bow)
    frames = []
    for k, p in enumerate(path):
        t = (path[min(k + 1, len(path) - 1)] - path[max(k - 1, 0)]).normalized()
        frames.append((t, V(0, 0, 1), t.cross(V(0, 0, 1))))
    B.grain = Matrix(((0, 0, 1), (0, 1, 0), (1, 0, 0)))      # grain along the prod (X)
    B.sweep(path, secs, WOOD_DK, WOOD, frames=frames, colfn=lambda k, i: ((HORN if i in (1, 2) else None), WOOD) if 0 <= k < len(path) - 1 and i in (1, 2) else None)
    B.grain = None
    for s in (1, -1):
        tip = prod_c(s * 0.25)
        B.lathe([(-0.012, 0.0), (-0.011, 0.0068), (0.011, 0.0068), (0.012, 0.0)], 6, IRON, METAL, M=T(tip.x, tip.y, tip.z))
        # cord lashing binding the prod to the nose
        for x0 in (0.026, 0.036, 0.046):
            c = prod_c(s * x0)
            B.lathe([(-0.0035, 0.0165), (0.0035, 0.0165)], 8, CORD, CLOTH, M=T(c.x, c.y, c.z) @ ROT_Y90, ry=0.92)
    # iron bridle over the prod and nose
    B.box(V(0, 0.050, 0.0172), (0.024, 0.016, 0.0022), IRON, METAL, chamfer=0.003)
    for s in (1, -1):
        B.box(V(s * 0.0225, 0.050, -0.0075), (0.0018, 0.016, 0.0245), IRON, METAL)
    # stirrup
    stir = [V(-0.022, 0.096, -0.010), V(-0.040, 0.140, -0.010), V(-0.046, 0.185, -0.012), V(-0.030, 0.207, -0.012), V(0, 0.211, -0.012),
            V(0.030, 0.207, -0.012), V(0.046, 0.185, -0.012), V(0.040, 0.140, -0.010), V(0.022, 0.096, -0.010)]
    B.sweep(smooth(stir, 2), ngon(6, 0.0052, 0.0052, math.pi / 6), IRON, METAL, up=V(0, 0, 1))
    # preview-only string (the game draws its own)
    S = Builder("Crossbow_PreviewString", rng, amount=0.0)
    for s in (1, -1):
        S.sweep([V(s * 0.248, -0.025, 0), V(0, -0.025, 0)], ngon(4, 0.0016, 0.0016), CORD, CLOTH, up=V(0, 0, 1))
    return [B.m, S.m]


WEAPONS = [
    ("short_sword", short_sword, 0.62),
    ("arming_sword", arming_sword, 0.95),
    ("rapier", rapier, 1.0),
    ("two_handed_sword", two_handed_sword, 1.25),
    ("warden_maul", warden_maul, 1.0),
    ("kite_shield", kite_shield, 0.8),
    ("pitch_torch", pitch_torch, 0.7),
    ("crossbow", crossbow, 0.7),
]
