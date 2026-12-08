"""Geometry helpers for the low-poly weapons, on lpmesh.Mesh (faces carry a colour and the shader's surface kind).

Blender space, metres. The view-model frame of the game in Blender terms: grip at the origin, the blade / head along
+Z, the flat face looking along +Y, the edge along X (Unity: +Y, +Z, X). Rigid models: no bone weights.
"""
import math

from mathutils import Vector, Matrix

from lpmesh import Mesh, jitter

WOOD, METAL, CLOTH = 1, 2, 5          # LowPolyCharacter / CryptDemoSurface surface kinds (vertex alpha * 10)

# Palette, sRGB-encoded as the shader reads it (the gauntlets' STEEL, BRASS, LEATHER, WOOD are outfits.py's)
STEEL = (0.29, 0.31, 0.33)
BLADE = (0.32, 0.34, 0.36)
EDGE = (0.39, 0.41, 0.43)
FULLER = (0.28, 0.295, 0.31)
IRON = (0.25, 0.25, 0.26)
BLUED = (0.18, 0.19, 0.21)
BRASS = (0.36, 0.27, 0.13)
LEATHER = (0.24, 0.17, 0.105)
LEATHER_DK = (0.14, 0.095, 0.06)
WOOD_C = (0.27, 0.19, 0.11)
ASH = (0.36, 0.27, 0.16)
WOOD_DK = (0.15, 0.10, 0.065)
CORD = (0.40, 0.36, 0.27)
PAINT_W = (0.56, 0.53, 0.46)
PAINT_R = (0.40, 0.075, 0.05)
CHAR = (0.065, 0.048, 0.033)
HORN = (0.50, 0.45, 0.36)


def V(x, y, z):
    return Vector((x, y, z))


def cen(ps):
    return sum(ps, Vector((0, 0, 0))) / len(ps)


def lerp_table(table, x):
    if x <= table[0][0]:
        return table[0][1]
    for (x0, y0), (x1, y1) in zip(table, table[1:]):
        if x <= x1:
            t = (x - x0) / (x1 - x0) if x1 > x0 else 0.0
            return y0 + (y1 - y0) * t
    return table[-1][1]


class Builder:
    """One weapon mesh plus the rng that jitters every face's colour (the gauntlets' mosaic)."""

    def __init__(self, name, rng, amount=0.03):
        self.m = Mesh(name)
        self.m.gr = {}
        self.rng = rng
        self.amount = amount
        self.grain = None     # a Matrix: the wood grain's frame for the vertices added while it is set (long cells along its z)

    def face(self, ids, col, kind, inside, amount=None):
        ids = [x for k, x in enumerate(ids) if x != ids[k - 1]]      # a corner shared with the next (cone tips, the shield point)
        if len(ids) < 3:
            return
        self.m.f(ids, jitter(col, self.rng, self.amount if amount is None else amount, 0.012), kind, None, inside=inside)

    def ring(self, pts):
        ids = [self.m.v(p, {}) for p in pts]
        if self.grain is not None:
            for i in ids:
                self.m.gr[i] = self.grain @ self.m.verts[i]
        return ids

    # ------------------------------------------------------------ lofts

    def loft(self, rings, col, kind, cap0=True, cap1=True, colfn=None, amount=None):
        """Rings of the same length joined in order; a ring of one point is a cone tip. colfn(k, i) -> (col, kind) or None;
        k = -1 / len-1 for the start / end caps."""
        ids = [self.ring(r) for r in rings]
        cens = [cen(r) for r in rings]
        n = max(len(r) for r in rings)

        def pick(k, i):
            if colfn:
                c = colfn(k, i)
                if c is not None:
                    return c
            return col, kind

        for k in range(len(rings) - 1):
            a, b = ids[k], ids[k + 1]
            inside = (cens[k] + cens[k + 1]) / 2
            for i in range(n):
                j = (i + 1) % n
                if len(a) == 1:
                    f = (a[0], b[j], b[i])
                elif len(b) == 1:
                    f = (a[i], a[j], b[0])
                else:
                    f = (a[i], a[j], b[j], b[i])
                c, kd = pick(k, i)
                self.face(f, c, kd, inside, amount)
        for which, k, nb in ((cap0, 0, 1), (cap1, len(rings) - 1, len(rings) - 2)):
            if not which or len(ids[k]) < 3 or len(rings) < 2:
                continue
            c, kd = pick(-1 if k == 0 else k, 0)
            mid = self.m.v(cens[k], {})
            r = ids[k]
            for i in range(len(r)):
                self.face((r[i], r[(i + 1) % len(r)], mid), c, kd, cens[nb], amount)
        return ids

    def lathe(self, profile, sides, col, kind, M=None, phase=0.0, rx=1.0, ry=1.0, colfn=None, cap0=True, cap1=True, amount=None):
        """profile: (h, r) along local +Z; r == 0 gives a point. M: 4x4 placing local space."""
        M = M or Matrix.Identity(4)
        rings = []
        for h, r in profile:
            if r <= 1e-7:
                rings.append([M @ V(0, 0, h)])
            else:
                rings.append([M @ V(r * rx * math.cos(phase + 2 * math.pi * i / sides), r * ry * math.sin(phase + 2 * math.pi * i / sides), h)
                              for i in range(sides)])
        return self.loft(rings, col, kind, cap0=cap0, cap1=cap1, colfn=colfn, amount=amount)

    def sweep(self, path, sections, col, kind, up=V(0, 0, 1), frames=None, cap0=True, cap1=True, colfn=None, closed=False, amount=None):
        """sections[k]: 2D points (a, b) on the frame (N, B) at path[k] (or one section for all)."""
        if frames is None:
            frames = transport_frames(path, up, closed)
        if sections and isinstance(sections[0], tuple):
            sections = [sections] * len(path)
        rings = []
        for p, (T, N, B), sec in zip(path, frames, sections):
            rings.append([p + N * a + B * b for a, b in sec])
        if closed:
            rings.append(rings[0])
            cap0 = cap1 = False
        return self.loft(rings, col, kind, cap0=cap0, cap1=cap1, colfn=colfn, amount=amount)

    def box(self, c, half, col, kind, axes=None, chamfer=0.0, amount=None):
        """A box (with chamfered long edges when chamfer > 0) centred at c; axes (x, y, z) unit vectors, the sweep along z."""
        x, y, z = axes or (V(1, 0, 0), V(0, 1, 0), V(0, 0, 1))
        c = Vector(c)
        sec = octa(half[0], half[1], chamfer) if chamfer > 0 else rect(half[0], half[1])
        path = [c - z * half[2], c + z * half[2]]
        frames = [(z, x, y)] * 2
        return self.sweep(path, sec, col, kind, frames=frames, amount=amount)

    def helix_wrap(self, z0, z1, radius, pitch, height, thick, col, kind, per_turn=8, phase=0.0, rx=1.0, ry=1.0, colfn=None, amount=None):
        """A lapped strap wound round the Z axis (grip leather, cord, wire): a ribbon whose lower edge rides outward."""
        z0, z1 = z0 + height / 2, z1 - height / 2          # the strap's edges stay inside [z0, z1]
        turns = (z1 - z0) / pitch
        n = max(2, int(math.ceil(turns * per_turn)) + 1)
        path, frames = [], []
        for k in range(n):
            t = k / (n - 1)
            a = phase + 2 * math.pi * turns * t
            z = z0 + (z1 - z0) * t
            r = radius(z) if callable(radius) else radius
            radial = V(math.cos(a) * rx, math.sin(a) * ry, 0).normalized()
            p = V(r * rx * math.cos(a), r * ry * math.sin(a), z)
            T = V(-r * rx * math.sin(a) * 2 * math.pi * turns, r * ry * math.cos(a) * 2 * math.pi * turns, (z1 - z0)).normalized()
            N = (radial - T * radial.dot(T)).normalized()
            path.append(p)
            frames.append((T, N, T.cross(N)))
        h = height / 2
        ramp = max(1.0, per_turn * 0.5)
        secs = []
        for k in range(n):
            s = min(1.0, k / ramp, (n - 1 - k) / ramp)          # the strap's ends lie flush (tucked under)
            tk = max(0.0003, thick * s)
            secs.append([(tk, -h), (tk * 0.55, h), (-0.0006, h), (-0.0006, -h)])
        return self.sweep(path, secs, col, kind, frames=frames, colfn=colfn, amount=amount)

    def stud(self, p, normal, radius, height, col, kind=METAL, sides=4, phase=0.785):
        """A rivet or nail head: a low pyramid on the surface."""
        n = Vector(normal).normalized()
        u = n.orthogonal().normalized()
        w = n.cross(u)
        ring = [p + (u * math.cos(phase + 2 * math.pi * i / sides) + w * math.sin(phase + 2 * math.pi * i / sides)) * radius - n * 0.0008
                for i in range(sides)]
        return self.loft([ring, [p + n * height]], col, kind, cap0=True, cap1=False)


def smooth(points, per=3, closed=False):
    """Catmull-Rom through the points, `per` segments between each pair (smoother rods and loops)."""
    P = [Vector(p) for p in points]
    n = len(P)
    out = []
    last = n if closed else n - 1
    for i in range(last):
        p0 = P[(i - 1) % n] if closed or i > 0 else P[0] * 2 - P[1]
        p1, p2 = P[i], P[(i + 1) % n]
        p3 = P[(i + 2) % n] if closed or i + 2 < n else P[-1] * 2 - P[-2]
        for k in range(per):
            t = k / per
            out.append(0.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    if not closed:
        out.append(P[-1])
    return out


def transport_frames(path, up, closed=False):
    n = len(path)
    T = []
    for k in range(n):
        if closed:
            a, b = path[k - 1], path[(k + 1) % n]
            t = (b - path[k]).normalized() + (path[k] - a).normalized()
        elif k == 0:
            t = path[1] - path[0]
        elif k == n - 1:
            t = path[-1] - path[-2]
        else:
            t = (path[k + 1] - path[k]).normalized() + (path[k] - path[k - 1]).normalized()
        T.append(t.normalized())
    up = Vector(up)
    N = (up - T[0] * up.dot(T[0])).normalized()
    out = [(T[0], N, T[0].cross(N))]
    for k in range(1, n):
        N = (out[-1][1] - T[k] * out[-1][1].dot(T[k])).normalized()
        out.append((T[k], N, T[k].cross(N)))
    return out


def rect(a, b):
    return [(a, -b), (a, b), (-a, b), (-a, -b)]


def octa(a, b, c):
    c = min(c, a * 0.95, b * 0.95)
    return [(a, -b + c), (a, b - c), (a - c, b), (-a + c, b), (-a, b - c), (-a, -b + c), (-a + c, -b), (a - c, -b)]


def ngon(n, ra, rb, phase=0.0):
    return [(ra * math.cos(phase + 2 * math.pi * i / n), rb * math.sin(phase + 2 * math.pi * i / n)) for i in range(n)]


# ------------------------------------------------------------ blades

def blade_section(w, t, e, fw, tm):
    """Twelve points round a blade section, (x, y): edge, edge bevel, flat, fuller (tm < t) or ridge (tm > t)."""
    fw = min(fw, (w - e) * 0.7)
    top = [(w, 0.0), (w - e, t), (fw, t), (0.0, tm), (-fw, t), (-(w - e), t)]
    bot = [(-w, 0.0), (-(w - e), -t), (-fw, -t), (0.0, -tm), (fw, -t), (w - e, -t)]
    return top + bot


SIDE_ROLE = ["edge", "flat", "groove", "groove", "flat", "edge", "edge", "flat", "groove", "groove", "flat", "edge"]


def blade(B, stations, tip, fuller_col=FULLER, flat_col=BLADE, edge_col=EDGE, ridge_col=None):
    """stations: (z, half width, half thickness, bevel width, fuller half width, middle height); tip: z of the point."""
    rings, grooved = [], []
    for z, w, t, e, fw, tm in stations:
        rings.append([V(x, y, z) for x, y in blade_section(w, t, e, fw, tm)])
        grooved.append(tm < t)
    rings.append([V(0, 0, tip)])
    ridge_col = ridge_col or flat_col

    def colfn(k, i):
        if k < 0:
            return flat_col, METAL
        role = SIDE_ROLE[i]
        if role == "edge":
            return edge_col, METAL
        if role == "groove":
            g = grooved[min(k, len(grooved) - 1)] and (k + 1 >= len(grooved) or grooved[k + 1])
            return (fuller_col if g else ridge_col), METAL
        return flat_col, METAL

    return B.loft(rings, flat_col, METAL, cap0=True, cap1=False, colfn=colfn)


def blade_stations(z0, z1, hw_table, t_table, n, e_frac=0.28, fuller=None, ridge=1.18, fuller_depth=0.6):
    """Stations spread from z0 to z1 (the last before the tip). fuller = (z_from, z_to, half width) or None."""
    out = []
    for k in range(n):
        z = z0 + (z1 - z0) * (k / (n - 1)) ** 1.0
        w = lerp_table(hw_table, z)
        t = lerp_table(t_table, z)
        e = max(0.0025, w * e_frac)
        if fuller and fuller[0] <= z <= fuller[1]:
            fw, tm = fuller[2], t * fuller_depth
        elif fuller and z > fuller[1]:
            blend = min(1.0, (z - fuller[1]) / 0.05)
            fw, tm = fuller[2] * (1 - 0.3 * blend), t * (fuller_depth + (ridge - fuller_depth) * blend)
        else:
            fw, tm = w * 0.3, t * ridge
        out.append((z, w, t, e, fw, tm))
    return out


def place(m, start, M):
    """Transform the vertices added to mesh m since index `start`."""
    for i in range(start, len(m.verts)):
        m.verts[i] = M @ m.verts[i]
