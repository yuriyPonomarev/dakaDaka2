"""RaggedWarrior tailoring in metres. Only the original DakaDaka mesh and rig are inputs.
A-pose rotations are for binding. Animation uses the original axes and the fitted lengths.
"""
from math import sqrt
from mathutils import Vector, Quaternion
import numpy as np

HEIGHT, SPAN, DEPTH = 1.85227, 1.36547, .30090
UPPER, FOREARM, THIGH, SHIN = .276, .268, .426, .401


def curve(x, keys):
    return float(np.interp(x, *zip(*keys)))


def smooth(t):
    t = max(0., min(1., t))
    return t*t*(3-2*t)


def fit(rig, mesh):
    rest = rig.pos.copy()
    floor = min(v.z for v in mesh.verts)
    crown = max(v.z for v in mesh.verts)
    q = {b: Quaternion() for b in rest}
    # Use our own sagittal origin. Leave the eye/hand tracking conventions intact.
    def trunk(p):
        x,y,z = p
        height = curve(z, [(floor,0),(.1,.1),(.52,.534),(.958,.958),
                           (1.43,1.466),(1.54,1.574),(1.6343,1.66),(crown,HEIGHT)])
        width = curve(z, [(.81,.928),(.91,.995),(1.06,1.),(1.14,.874),(1.25,.875),
                          (1.336,.932),(1.435,.99),(1.53,1.),(1.62,1.078)])
        depth = curve(z, [(.5,.79),(.89,.97),(1.06,.87),(1.14,.89),
                          (1.29,.94),(1.43,1.075),(1.53,1.04),(1.63,1.073)])
        shift = curve(z, [(.075,-.03226),(.155,-.015),(.27,-.015),(.35,-.019),(.44,-.009),(.52,.014),(.85,.03),(1.12,.025),
                          (1.33,-.011),(1.44,-.018),(1.54,-.003),(1.635,-.021)])
        if z < .94:
            # Narrow stance independently from leg thickness. Keep both soles flat.
            side = 1 if x >= 0 else -1
            inset = curve(z, [(.08,.029),(.36,.028),(.53,.016),(.8,.011),(.94,0)])
            centre = curve(z, [(.1,.206),(.36,.18),(.53,.15),(.8,.116),(.94,.1)])
            girth = curve(z, [(.19,1.015),(.36,.875),(.53,.94),(.8,.96),(.94,1)])
            x += side*smooth(abs(x)/.086)*((abs(x)-centre)*(girth-1)-inset)
            width = 1.
            depth = curve(z, [(.105,1.04),(.2,.94),(.36,.708),(.53,.755),(.8,.88),(.94,.97)])
        return Vector((x*width,(y-.04)*depth+.04+shift,height))

    pos = {k:trunk(p) for k,p in rest.items()}
    for k in ('Human(Clone)','HumanBody','HumanRig'):
        pos[k] = rest[k]
    pos['root'] = rest['root'].copy()
    pos['head'].z = 1.66
    # Match the neutral hip/knee heights and segment lengths. The foot remains level.
    for sign,side in ((1,'.R'),(-1,'.L')):
        hip,knee,ankle = [b+side for b in ('upperleg01','lowerleg01','foot')]
        pos[hip] = Vector((sign*.091,.052,.958))
        pos[knee] = pos[hip]+Vector((sign*.045,-.015,-sqrt(THIGH**2-.045**2-.015**2)))
        pos[ankle] = pos[knee]+Vector((sign*.036,-.060,-sqrt(SHIN**2-.036**2-.060**2)))
        for joint,child in ((hip,knee),(knee,ankle)):
            q[joint] = (rest[child]-rest[joint]).rotation_difference(pos[child]-pos[joint])
        for b,c,t in [(hip,knee,'upperleg02'),(knee,ankle,'lowerleg02')]:
            factor = (rest[t+side]-rest[b]).length/(rest[c]-rest[b]).length
            pos[t+side] = pos[b].lerp(pos[c],factor)
            q[t+side] = q[b]

    # Move the elbows out of the forward-flexed pose. The palm rotates as one
    # piece with the fingers. Solve its yaw from the measured hand span.
    arms = {}
    for sign,side in ((1,'.R'),(-1,'.L')):
        upper,lower,wrist = [b+side for b in ('upperarm01','lowerarm01','wrist')]
        pos[upper] = Vector((sign*.1835,-.014,1.465))
        pos[lower] = pos[upper]+Vector((sign*.191,-.025,-.198)).normalized()*UPPER
        pos[wrist] = pos[lower]+Vector((sign*.198,.098,-.152)).normalized()*FOREARM
        for start,end,twist in [(upper,lower,'upperarm02'),(lower,wrist,'lowerarm02')]:
            old,new = rest[end]-rest[start],pos[end]-pos[start]
            turn = old.rotation_difference(new)
            axis = old.normalized()
            def along(p,origin=rest[start],dest=pos[start],axis=axis,rot=turn,ratio=new.length/old.length):
                d = p-origin
                return dest + rot @ (d+axis*(d.dot(axis)*(ratio-1)))
            pos[twist+side] = along(rest[twist+side])
            for b in (start,twist+side):
                q[b],arms[b] = turn,along
        fingers = [p-rest[wrist] for p in mesh.verts if p.x*sign>.46 and p.z<1.135]
        lo,hi = -.55,.55
        for _ in range(22):
            angle = (lo+hi)*.5
            hand = Quaternion((0,sign,0),angle) @ q[lower]
            reach = max(sign*(hand @ p).x for p in fingers) + abs(pos[wrist].x)
            if reach < SPAN*.5:
                hi = angle
            else:
                lo = angle
        def palm(p,r=hand,a=rest[wrist],b=pos[wrist]):
            return b+r@(p-a)
        for k in rest:
            if k.endswith(side) and k.startswith(('wrist','finger','metacarpal')):
                pos[k],q[k],arms[k] = palm(rest[k]),hand,palm

    for i,(p,w) in enumerate(zip(mesh.verts,mesh.wts)):
        if any(b in arms for b in w):
            mesh.verts[i] = sum((arms.get(b,trunk)(p)*a for b,a in w.items()),Vector())
        else:
            mesh.verts[i] = trunk(p)
    # Catch upstream body/garment edits before overwriting either source file.
    xyz = np.asarray([tuple(v) for v in mesh.verts])
    dimensions = np.ptp(xyz, axis=0)
    if not np.allclose(dimensions, (SPAN, DEPTH, HEIGHT), rtol=0, atol=.0001):
        raise ValueError(f"Warrior A-pose outside 0.1 mm tolerance: {dimensions}")
    rig.pos.update(pos)

    def unity(b):
        x,y,z = pos[b]
        rot = q[b]
        return dict(name=b, point=[x,z,y], turn=[-rot.x,-rot.z,-rot.y,rot.w])
    return [unity(b['name']) for b in rig.raw_bones if b['name'] not in ('Human(Clone)','HumanBody','HumanRig')]
