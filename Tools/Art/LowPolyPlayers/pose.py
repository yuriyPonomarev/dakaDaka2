"""Test poses on the rest rig: forward kinematics in rest space, linear-blend skinning, and the contact check.

A pose is {bone: Quaternion}: each bone turns about its own head, the quaternion written in rest (world) axes
and applied before the parents' turns - the same thing an Animator does to the bone's local rotation.
"""
import math

import numpy as np
from mathutils import Vector, Quaternion, Matrix
from mathutils.bvhtree import BVHTree


class Pose:
    def __init__(self, R, name):
        self.R, self.name, self.q = R, name, {}

    def parent_rot(self, bone):
        chain = []
        b = self.R.parent.get(bone, "")
        while b in self.R.pos:
            chain.append(b)
            b = self.R.parent.get(b, "")
        q = Quaternion()
        for b in reversed(chain):
            if b in self.q:
                q = q @ self.q[b]
        return q

    def turn(self, bone, axis, deg):
        """Turn about a world axis as it lies at rest."""
        self.q[bone] = Quaternion(Vector(axis).normalized(), math.radians(deg)) @ self.q.get(bone, Quaternion())
        return self

    def turn_posed(self, bone, axis, deg):
        """Turn about an axis given in the posed world (after the parents' turns)."""
        pq = self.parent_rot(bone)
        local = pq.inverted() @ Vector(axis).normalized()
        self.q[bone] = Quaternion(local, math.radians(deg)) @ self.q.get(bone, Quaternion())
        return self

    def aim(self, bone, child, target):
        """Swing the bone so that the line to `child` points along the world direction `target`."""
        rest = (self.R.pos[child] - self.R.pos[bone]).normalized()
        pq = self.parent_rot(bone) @ self.q.get(bone, Quaternion())
        want = pq.inverted() @ Vector(target).normalized()
        self.q[bone] = self.q.get(bone, Quaternion()) @ rest.rotation_difference(want)
        return self

    def twist(self, bone, child, deg):
        axis = (self.R.pos[child] - self.R.pos[bone]).normalized()
        self.q[bone] = self.q.get(bone, Quaternion()) @ Quaternion(axis, math.radians(deg))
        return self

    def matrices(self):
        """World delta matrix per bone (rest point -> posed point)."""
        out = {}
        for b in self.R.raw_bones:
            name = b["name"]
            par = out.get(b["parent"], Matrix.Identity(4))
            p = self.R.pos[name]
            q = self.q.get(name)
            out[name] = par @ (Matrix.Translation(p) @ q.to_matrix().to_4x4() @ Matrix.Translation(-p)) if q else par.copy()
        return out


def mirror_q(q):
    return Quaternion((q.w, q.x, -q.y, -q.z))


def mirror_bone(name):
    return name[:-2] + (".R" if name.endswith(".L") else ".L") if name[-2:] in (".L", ".R") else name


def skin(verts, wts, mats):
    """Linear-blend skinning of a list of Vectors with [{bone: weight}] by the pose's delta matrices."""
    names = sorted({k for w in wts for k in w})
    M = np.array([np.array(mats[n]) for n in names])
    idx = {n: i for i, n in enumerate(names)}
    V = np.ones((len(verts), 4))
    V[:, :3] = np.array([tuple(v) for v in verts])
    out = np.zeros((len(verts), 3))
    for slot in range(4):
        bi = np.zeros(len(verts), dtype=int)
        bw = np.zeros(len(verts))
        for i, w in enumerate(wts):
            items = list(w.items())
            if slot < len(items):
                bi[i], bw[i] = idx[items[slot][0]], items[slot][1]
        out += bw[:, None] * np.einsum("nij,nj->ni", M[bi], V)[:, :3]
    return [Vector(p) for p in out]


def fist(P, B, sides=(".L", ".R"), curl=80.0):
    R = P.R
    dorsal, across = B.info["dorsal"], B.info["across"]
    for f in range(1, 6):
        heads = [R.pos["finger%d-%d.L" % (f, s)] for s in (1, 2, 3)]
        for s in range(3):
            ax = ((heads[s + 1] - heads[s]) if s < 2 else (heads[2] - heads[1])).normalized()
            if f == 1:
                toward, deg = ((-dorsal - across * 0.3), 22.0) if s == 0 else ((-across * 0.6 - dorsal), 22.0 if s == 1 else 40.0)
            else:
                toward, deg = -dorsal, curl
            toward = (toward - ax * toward.dot(ax)).normalized()
            q = Quaternion(ax.cross(toward).normalized(), math.radians(deg))
            name = "finger%d-%d.L" % (f, s + 1)
            if ".L" in sides:
                P.q[name] = q
            if ".R" in sides:
                P.q[mirror_bone(name)] = mirror_q(q)
    # thumb: wrapped across the middle phalanges of the index and middle fingers (solved on the left hand, mirrored)
    T = Pose(R, "thumb")
    T.q = {k: v for k, v in P.q.items() if k.endswith(".L")} if ".L" in sides else {mirror_bone(k): mirror_q(v) for k, v in P.q.items() if k.endswith(".R")}
    for k in ("finger1-1.L", "finger1-2.L", "finger1-3.L"):
        T.q.pop(k, None)
    mats = T.matrices()
    mid = lambda f: mats["finger%d-2.L" % f] @ ((R.pos["finger%d-2.L" % f] + R.pos["finger%d-3.L" % f]) / 2)
    palm_c = (R.pos["wrist.L"] + R.pos["finger3-1.L"]) / 2
    target = mid(2) * 0.6 + mid(3) * 0.4
    target = target + (target - palm_c).normalized() * 0.021
    h1, h2, h3 = R.pos["finger1-1.L"], R.pos["finger1-2.L"], R.pos["finger1-3.L"]
    tip = h3 + (h3 - h2).normalized() * B.info["fingers"][0][2][3]
    T.aim("finger1-1.L", "finger1-2.L", (h2 - h1).normalized().lerp((target - h1).normalized(), 0.55))
    m1 = T.matrices()
    T.aim("finger1-2.L", "finger1-3.L", target - m1["finger1-2.L"] @ h2)
    m2 = T.matrices()
    d3 = (target - m2["finger1-3.L"] @ h3)
    rest3 = (tip - h3).normalized()
    pq = T.parent_rot("finger1-3.L")
    T.q["finger1-3.L"] = rest3.rotation_difference(pq.inverted() @ d3.normalized())
    for k in ("finger1-1.L", "finger1-2.L", "finger1-3.L"):
        if ".L" in sides:
            P.q[k] = T.q[k]
        if ".R" in sides:
            P.q[mirror_bone(k)] = mirror_q(T.q[k])
    return P


def guard(R, B):
    """Both arms raised forward to head height, elbows bent about 90 degrees."""
    P = Pose(R, "guard")
    for sfx, sx in ((".L", -1), (".R", 1)):
        P.aim("upperarm01" + sfx, "lowerarm01" + sfx, (sx * 0.14, 0.99, 0.02))
        P.aim("lowerarm01" + sfx, "wrist" + sfx, (-sx * 0.16, 0.02, 0.985))
    return P


def lunge(R, B):
    """Deep lunge: left knee bent about 100 degrees, right leg straight behind, trunk turned 45 degrees."""
    P = Pose(R, "lunge")
    P.turn("spine05", (0, 0, 1), -22.5).turn("spine03", (0, 0, 1), -22.5)
    s = math.radians(30)
    e = math.radians(20)
    P.aim("upperleg01.L", "lowerleg01.L", (-0.03, math.cos(e), -math.sin(e)))
    P.aim("lowerleg01.L", "foot.L", (-0.03, -math.sin(s), -math.cos(s)))
    P.aim("foot.L", "toe1-1.L", (0.1, 0.96, -0.26))
    for sfx, sx in ((".L", -1), (".R", 1)):      # arms held clear of the legs
        P.aim("upperarm01" + sfx, "lowerarm01" + sfx, (sx * 0.86, 0.1, -0.5))
    P.aim("upperleg01.R", "lowerleg01.R", (0.06, -0.80, -0.60))
    P.aim("lowerleg01.R", "foot.R", (0.06, -0.80, -0.60))
    return P


def cross(R, B):
    """Right elbow bent to 145 degrees with the forearm twisted 70 degrees; left arm reaching across the chest."""
    P = Pose(R, "cross")
    u = (R.pos["lowerarm01.R"] - R.pos["upperarm01.R"]).normalized()       # the upper arm stays where it rests
    # forearm 145 degrees away from the upper arm's line, folding forward-up
    side = Vector((0.75, 0.65, 0.1))
    side = (side - u * side.dot(u)).normalized()
    f = u * math.cos(math.radians(145)) + side * math.sin(math.radians(145))
    P.aim("lowerarm01.R", "wrist.R", f)
    # Unity's humanoid shares a forearm twist between the lower arm and the hand: 35 + 35 degrees
    P.twist("lowerarm01.R", "wrist.R", 35.0)
    P.turn_posed("wrist.R", f, 35.0)
    P.aim("upperarm01.L", "lowerarm01.L", (0.20, 0.90, -0.38))
    P.aim("lowerarm01.L", "wrist.L", (0.93, 0.25, 0.25))
    return P


def bowdraw(R, B):
    """Bow at full draw. The arrow line is straight ahead of the pelvis (+y); the chest is turned 70 degrees on the
    pelvis so that the arrow line lies 70 degrees to its left; left arm straight along the arrow line at shoulder
    height; right elbow folded about 150 degrees with the hand beside the jaw; the head looks down the arrow."""
    P = Pose(R, "bowdraw")
    for b in ("spine05", "spine04", "spine03", "spine02", "spine01"):
        P.turn(b, (0, 0, 1), -14.0)
    for b, deg in (("neck01", 15.0), ("neck02", 15.0), ("neck03", 15.0), ("head", 20.0)):
        P.turn(b, (0, 0, 1), deg)
    P.aim("upperarm01.L", "lowerarm01.L", (0.0, 1.0, 0.0))
    P.aim("lowerarm01.L", "wrist.L", (0.0, 1.0, 0.0))
    # folded to 150 degrees the hand is only ~14 cm from the shoulder joint, nearly square to the upper arm:
    # the hand goes towards the jaw, the elbow up, back and out
    side = Vector((0.40, 0.62, 0.68)).normalized()
    u = Vector((0.45, -0.75, 0.35))
    u = (u - side * u.dot(side)).normalized()
    P.aim("upperarm01.R", "lowerarm01.R", u)
    side = (side - u * side.dot(u)).normalized()
    P.aim("lowerarm01.R", "wrist.R", u * math.cos(math.radians(150)) + side * math.sin(math.radians(150)))
    return P


def reload(R, B):
    """Crossbow reload: trunk bent 30 degrees forward, both hands low in front of the belly."""
    P = Pose(R, "reload")
    for b in ("spine05", "spine04", "spine03", "spine02", "spine01"):
        P.turn(b, (1, 0, 0), -6.0)
    for sfx, sx in ((".L", -1), (".R", 1)):
        P.aim("upperarm01" + sfx, "lowerarm01" + sfx, (sx * 0.18, 0.42, -0.89))
        P.aim("lowerarm01" + sfx, "wrist" + sfx, (-sx * 0.22, 0.86, -0.46))
    return P


def headturn(R, yaw, pitch):
    """Neck and head together: yaw about the vertical (+ = to the character's left), pitch about the side axis (+ = chin down)."""
    P = Pose(R, "head yaw %+d pitch %+d" % (yaw, pitch))
    for b in ("neck01", "neck02", "neck03", "head"):
        P.turn(b, (1, 0, 0), -pitch / 4.0)
    for b in ("neck01", "neck02", "neck03", "head"):
        P.turn(b, (0, 0, 1), yaw / 4.0)
    return P


def armraise(R, forward):
    """Both arms straight, raised 90 degrees forward or sideways."""
    P = Pose(R, "arms forward" if forward else "arms sideways")
    for sfx, sx in ((".L", -1), (".R", 1)):
        d = (sx * 0.05, 1.0, 0.0) if forward else (sx, 0.0, 0.0)
        P.aim("upperarm01" + sfx, "lowerarm01" + sfx, d)
        P.aim("lowerarm01" + sfx, "wrist" + sfx, d)
    return P


def angle_between(P, a, b, c):
    """Angle at b between the posed directions b->a and b->c is 180 - bend; returns the bend in degrees."""
    M = P.matrices()
    pa, pb, pc = (M[n] @ P.R.pos[n] for n in (a, b, c))
    return math.degrees((pb - pa).angle(pc - pb))


# ---------------------------------------------------------------------- contact check

def surface_samples(verts, tris, spacing=0.01):
    """Points on the triangles at about `spacing` apart (vertices, edges and interior)."""
    pts = []
    for a, b, c in tris:
        A, Bv, C = verts[a], verts[b], verts[c]
        n = max(1, int(math.ceil(max((Bv - A).length, (C - A).length, (C - Bv).length) / spacing)))
        for i in range(n + 1):
            for j in range(n + 1 - i):
                pts.append(A + (Bv - A) * (i / n) + (C - A) * (j / n))
    return pts


class Posed:
    """One part in one pose: skinned vertices, triangles, BVH, face normals and surface samples."""

    def __init__(self, mesh, mats=None):
        self.name = mesh.name
        self.verts = skin(mesh.verts, mesh.wts, mats) if mats else list(mesh.verts)
        self.tris = [t[:3] for t in mesh.triangles()]
        self.tree = BVHTree.FromPolygons(self.verts, self.tris)
        self._samples = None

    @property
    def samples(self):
        if self._samples is None:
            self._samples = surface_samples(self.verts, self.tris)
        return self._samples


def _extent(T, U, step=0.006):
    """How far triangle T reaches through triangle U: the smaller of its two excursions from U's plane, counting only
    the points of T that project inside U."""
    u0, u1, u2 = U
    n = (u1 - u0).cross(u2 - u0)
    if n.length < 1e-12:
        return 0.0
    n.normalize()
    e0, e1 = u1 - u0, u2 - u0
    d00, d01, d11 = e0.dot(e0), e0.dot(e1), e1.dot(e1)
    den = d00 * d11 - d01 * d01
    if abs(den) < 1e-18:
        return 0.0
    a, b, c = T
    k = max(1, min(10, int(math.ceil(max((b - a).length, (c - a).length, (c - b).length) / step))))
    pos = neg = 0.0
    for i in range(k + 1):
        for j in range(k + 1 - i):
            p = a + (b - a) * (i / k) + (c - a) * (j / k)
            s = (p - u0).dot(n)
            q = p - n * s - u0
            v = (d11 * q.dot(e0) - d01 * q.dot(e1)) / den
            w = (d00 * q.dot(e1) - d01 * q.dot(e0)) / den
            if v < -0.02 or w < -0.02 or v + w > 1.02:
                continue
            if s > pos:
                pos = s
            if -s > neg:
                neg = -s
    return min(pos, neg)


def penetration(a, b):
    """Deepest pass of one part's surface through the other's, in metres (0 when the surfaces do not cross).

    BVH overlap gives the crossing triangle pairs. For each pair, each triangle is sampled at 6 mm and measured
    against the other's plane (only points projecting inside the other triangle count): the smaller of its two
    excursions is how far it went through. The pair's depth is the smaller of the two non-zero readings, the
    result the largest over all pairs. A deep pass of a whole limb reads no more than the size of the triangles
    there (a few cm): treat such values as "at least".
    """
    best, where = 0.0, None
    for ia, ib in a.tree.overlap(b.tree):
        T = [a.verts[i] for i in a.tris[ia]]
        U = [b.verts[i] for i in b.tris[ib]]
        d = [x for x in (_extent(T, U), _extent(U, T)) if x > 1e-5]
        if d and min(d) > best:
            best, where = min(d), (T[0] + T[1] + T[2]) / 3
    penetration.where = where
    return best
