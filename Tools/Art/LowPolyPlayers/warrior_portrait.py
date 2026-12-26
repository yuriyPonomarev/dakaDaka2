"""An original warrior face for the Ragged fit. Blender Z up, +Y forward."""
import math
from math import cos, sin, exp, pi
from random import Random

from mathutils import Vector
from lpmesh import SKIN, jitter

BROWN = (.041, .023, .014)
ASH = (.086, .066, .052)


def sculpt(base):
    # Shape the underlying skin and its feature planes together. The eyes, ears
    # and attachment skeleton keep their landmarks.
    for p in base.verts:
        x, y, z = p
        if z < 1.55:
            continue
        jaw = exp(-((z-1.602)/.044)**2)
        p.x *= 1 + .19*jaw + .035*exp(-((z-1.656)/.024)**2)
        if y > .095:
            p.y += .005*jaw + .005*exp(-((z-1.692)/.011)**2)
            p.z -= .0035*exp(-((z-1.691)/.009)**2) * max(0, 1-abs(x)/.044)
        if z > 1.728:
            p.z += .007*min(1., (z-1.728)/.04)


def finish(m):
    rng = Random(933)
    tree = m.bvh()
    head = {'head': 1.}
    center = Vector((0, .057, 1.671))

    def face(ids, color, inner=center):
        m.f(ids, jitter(color, rng, .13, .003), SKIN, 'head', inside=inner)

    def front(x, z, lift=0):
        p = tree.ray_cast(Vector((x, .35, z)), Vector((0,-1,0)), .38)[0]
        if p is None:
            raise ValueError((x,z))
        return p + Vector((0,lift,0))

    def strip(rows, tint):
        prev = None
        for line in rows:
            row = [m.v(p, head) for p in line]
            if prev:
                for j in range(len(row)-1):
                    face([prev[j],prev[j+1],row[j+1],row[j]], tint)
            prev = row

    # A short box beard. The upper, middle and lower contours run from
    # under the lower lip, round the jaw, to just below each ear.
    for sign in (-1, 1):
        beard = []
        outline = [(0,1.589,1.541),(.012,1.588,1.542),(.023,1.592,1.546),
                   (.031,1.607,1.552),(.044,1.614,1.562),(.053,1.620,1.578),
                   (.058,1.627,1.594),(.062,1.637,1.610)]
        for w,top,bot in outline:
            x = sign*w
            a = front(x,top,.001)
            b = front(x,(top+max(1.578,bot))/2,.007)
            c = front(x,max(1.586,bot),.011)
            c.z = bot+.009
            c.y -= max(0,1.585-bot)*.22
            d = c+Vector((0,-.013,-.009))
            e = d+Vector((-x*.27,-.034,.009))
            beard.append([a,b,c,d,e])
        # Bring the cheek around to the temple. Follow the lateral surface
        # rather than extending the front-facing beard planes into space.
        for y, top, bot in [(.102,1.645,1.609),(.088,1.677,1.625),(.078,1.692,1.639)]:
            sideburn = []
            for t,offset in [(0,.001),(.34,.0035),(.74,.005),(1,.003),(1.1,-.005)]:
                z=top+(bot-top)*t
                hit=tree.ray_cast(Vector((sign*.22,y,z)), Vector((-sign,0,0)),.22)[0]
                sideburn.append(hit+Vector((sign*offset,0,0)))
            beard.append(sideburn)
        strip(beard, BROWN)
        # Thicker moustache with a shallow central notch and pointed ends.
        lip = []
        for u, top, bot in [(0,1.614,1.607),(.009,1.617,1.606),(.018,1.614,1.604),
                            (.026,1.610,1.597),(.032,1.604,1.585)]:
            x = sign*u
            lip.append([front(x,top,.001),front(x,(top+bot)/2,.009),
                        front(x,bot,.006),front(x,bot,-.001)])
        strip(lip,BROWN)
        # Heavy angular eyebrows.
        brow = []
        for u,z,r in [(.009,1.685,.003),(.019,1.687,.005),(.038,1.692,.004),
                      (.048,1.692,.003),(.057,1.688,.0008)]:
            x = sign*u
            brow.append([front(x,z+r,.001),front(x,z,.003),front(x,z-r,.001)])
        strip(brow, (.029,.016,.009))

    # A faceted cap built over the skull. The swept ridge is higher on the
    # left. The hairline drops towards the nape, exposing the temples.
    def scalp(a, t, lift=0):
        angle = math.radians(a)
        start = .205+.355*cos(angle) - .08*sin(2*angle)**2
        elev = start+(pi/2-start)*t
        d = Vector((sin(angle)*cos(elev), cos(angle)*cos(elev), sin(elev)))
        hit = tree.ray_cast(center+d*.3, -d, .33)[0]
        if hit is None:
            raise ValueError((a,t))
        h = (.005+.005*t+.009*max(0,cos(angle))*sin(pi*t))*(1-.17*(1-t)*(1-cos(angle)))
        return hit+d*(h+lift)+Vector((.012*t,-.012*t,0))

    rings = []
    for t in (0,.16,.37,.65,.85):
        rings.append([m.v(scalp(a,t),head) for a in range(0,360,15)])
    pole = m.v(scalp(0,1),head)
    for i in range(24):
        j = (i+1)%24
        for a,b in zip(rings,rings[1:]):
            face([a[i],a[j],b[j],b[i]],BROWN)
        face([rings[-1][i],rings[-1][j],pole],BROWN)
        a,b = rings[0][i],rings[0][j]
        face([a,b,m.v(m.verts[b].lerp(center,.14),head),m.v(m.verts[a].lerp(center,.14),head)],BROWN)
    # Fold broad locks back across the crown, with greying sideburns.
    for a in range(-165,181,15):
        side = 60 <= abs(a) <= 120
        tone = ASH if side and a%30==0 else BROWN
        line = []
        t0 = rng.uniform(-.09,-.02) if not side else rng.uniform(-.16,-.055)
        for t,shift,width,rise in [(t0,0,.7,-.002),(.06,5,8,.004),
                                   (.23,18,11,.009),(.5,33,13,.008),(.83,46,8,-.003)]:
            line.append([scalp(a+shift-width,t,-.003),scalp(a+shift,t,rise),scalp(a+shift+width,t,-.003)])
        strip(line,tone)
