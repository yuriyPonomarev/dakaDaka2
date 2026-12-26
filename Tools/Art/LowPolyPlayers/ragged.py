"""Blender 5.2, from the checkout root: Tools/Art/AssetPipeline/Invoke-Blender.ps1 Tools/Art/LowPolyPlayers/ragged.py
Pass 'warrior' to write RaggedWarrior instead of Ragged. Pass 'review' for studio views and joint checks.
"""
import math
import random
import sys
import tempfile
from pathlib import Path
from math import sin, cos, pi, exp

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import body
import outfits
import pose
import rig
import scene
from lpmesh import Mesh, CLOTH, SKIN, refine, jitter, loft

SKIN_TONE = (.435, .255, .17)
FLAX = (.515, .435, .305)
TWILL = (.096, .084, .073)
HAIR = (.043, .025, .018)
rng = random.Random(217)


def scale(c, k):
    return tuple(x * k for x in c)


def clamp(t):
    return max(0., min(1., t))


def mean(points):
    return sum(points, Vector()) / len(points)


def rip(u, z, width, height, slope):
    # Positive outside the slit. Pinch its ends and offset the two torn lips.
    return abs(z - slope*u + .006*sin(135*u)) + height * (abs(u)/width - 1)


def cut(p, region):
    """Signed distance to the garment edge. The two sides of each rip
    share edge intersections and interpolated weights, including on the knees."""
    x, y, z = p
    if region == 'leg':
        u = abs(x) - (.165 - .075*z)
        a = math.atan2(y, u)
        hem = (.266 if x < 0 else .338) + .028*sin(3*a+.4) + .011*sin(7*a) + .015*cos(11*a+1)
        d = z - hem
        if y > .013:
            if x < 0:
                d = min(d, rip(u, z-.528, .083, .055, .24),
                        rip(u+.005, z-.594, .052, .017, .32),
                        rip(u-.048, z-.778, .044, .014, -.33))
            else:
                d = min(d, rip(u-.018, z-.666, .076, .031, -.52),
                        rip(u-.028, z-.611, .04, .013, -.49),
                        rip(u+.008, z-.47, .049, .021, .1))
        if y < -.025:
            d = min(d, rip(u-.04, z-(.38 if x < 0 else .71), .05, .025, -.37))
        return d
    if region == 'arm':
        return min(.155-abs(x),z-1.382)
    a = math.atan2(x, y)
    hem = .99 + .034*sin(3*a+.45) + .02*sin(8*a) + .012*cos(15*a) + .011*sin(21*a)
    neck = (1.342 if y > -.002 else 1.396) + 22.8*x*x + .009*sin(55*x)
    armhole = .146 + .16*abs(z-1.393) + 2.4*max(0.,1.38-z)**2
    d = min(z-max(hem,.931), neck-z, max(armhole-abs(x), 1.29-z), 1.523-z)
    if y > .01:
        d = min(d, rip(x+.055, z-1.194, .087, .038, .56),
                rip(x+.064, z-1.145, .053, .012, .58),
                rip(x-.091, z-1.291, .044, .02, -.68),
                rip(x-.064, z-1.016, .038, .067, -.9))
    if y < -.025:
        d = min(d, rip(x-.01, z-1.216, .097, .034, -.67),
                rip(x-.049, z-1.23, .046, .016, -.56),
                rip(x+.075, z-1.023, .039, .05, .3))
    return d


def cloth(p, normal, part, distance):
    x, y, z = p
    edge = clamp(1-abs(distance)/.018)
    if part == 'shirt':
        # Tension at chest and straps, diagonal compression above the hip.
        a = math.atan2(x, y)
        loose = clamp((1.36-z)*5)
        wave = sin(74*z + 3*sin(2*a) + 9*x) + .48*cos(121*z-27*x)
        fold = loose * (.0048*wave + .0034*sin(11*a+12*z))
        lift = .005 + loose*.012 + fold
        k = 1 + .064*wave*loose - .28*clamp((1.11-z)*5) + .08*edge
        color = FLAX
    else:
        a = math.atan2(y, abs(x)-(.165-.075*z))
        knee = exp(-((z-.53)/.12)**2)
        wave = sin(65*z+2.6*sin(a+4*z)) + .45*sin(124*z-4*a)
        lift = .018+.0045*wave+.004*sin(7*a+6*z)+.007*knee
        lift *= .39+.61*clamp((abs(x)-.025)*22 + max(0,abs(y)-.03)*15)
        if z > .89:
            lift *= 1-.34*clamp((z-.89)*9)
        k = 1+.115*wave+.17*knee+.22*edge-.27*clamp((.41-z)*7)
        color = TWILL
    return p + normal * (lift + .002*edge), scale(color, k)


def dress(B):
    src = B.mesh
    # Extra resolution locally for folds. Keep the rigged palms and head intact.
    refine(src, lambda t: t and ((t[0]=='core' and 2<=t[1]<11) or (t[0]=='leg' and 2<=t[2]<9 and (t[3] in (0,1,2) or t[2] in (6,7,8)))))
    normals = src.vertex_normals()
    m = Mesh("Body")
    points, weights = list(src.verts), list(src.wts)
    layers, cuts, values = {}, {}, {}

    def vertex(i, part):
        if (i, part) not in layers:
            p = points[i]
            if part != 'skin':
                p = cloth(p, normals[i], part, values[i])[0]
            layers[i, part] = m.v(p, weights[i], part)
        return layers[i, part]

    def at_edge(i, j):
        key = tuple(sorted((i, j)))
        if key not in cuts:
            f = max(.035, min(.965, values[i]/(values[i]-values[j])))
            k = len(points)
            cuts[key] = k
            points.append(points[i].lerp(points[j], f))
            normals.append(normals[i].lerp(normals[j], f).normalized())
            weights.append(rig.blend_weights([(weights[i],1-f),(weights[j],f)]))
            values[k] = 0.
        return cuts[key]

    def surface(ids, part):
        p = mean([points[i] for i in ids])
        if part == 'skin':
            color = scale(SKIN_TONE, .78 if p.z < .09 else 1.)
        else:
            d = sum(abs(values[i]) for i in ids)/len(ids)
            color = cloth(p, normals[ids[0]], part, d)[1]
        m.f([vertex(i, part) for i in ids], jitter(color, rng, .046, .006),
            SKIN if part=='skin' else CLOTH, part)

    for fi, face in enumerate(src.faces):
        t = src.tags[fi]
        region = t[0]
        if region == 'core' and t[1] >= 12 or region not in ('core','arm','leg','foot','finger'):
            m.f([vertex(i,'skin') for i in face], src.cols[fi], SKIN, 'head')
            continue
        if (region == 'arm' and t[2] > 0) or region in ('finger','foot'):
            if region=='foot' and t[2]>=6:
                continue
            surface(face,'skin')
            continue
        for i in face:
            if i not in values or region=='leg' and points[i].z>.84:
                values[i] = cut(points[i],region)
        z = mean([points[i] for i in face]).z
        top = 'shirt' if region!='leg' else 'pants'
        under = 'pants' if region=='core' and z<1.10 else 'skin'
        if all(values[i]>0 for i in face):
            surface(face,top)
        elif all(values[i]<=0 for i in face):
            surface(face,under)
        else:
            for j in range(1,len(face)-1):
                tri = [face[0],face[j],face[j+1]]
                upper, lower = [], []
                for i, b in zip(tri,tri[1:]+tri[:1]):
                    (upper if values[i]>0 else lower).append(i)
                    if (values[i]>0) != (values[b]>0):
                        k = at_edge(i,b)
                        upper.append(k)
                        lower.append(k)
                if upper:
                    surface(upper,top)
                if lower:
                    surface(lower,under)
                if upper and lower:
                    a, b = next((a,b) for a,b in zip(upper,upper[1:]+upper[:1]) if values[a]==values[b]==0.)
                    color = scale(FLAX if top=='shirt' else TWILL, rng.uniform(.44,.8))
                    m.f([vertex(b,top), vertex(a,top), vertex(a,under), vertex(b,under)],color,CLOTH,'edge')
    # Each raised boundary has a side wall. No open edges on the clothing.
    gaps = [(i,j) for i,j in m.boundary_edges() if 'skin' not in (m.vtag[i],m.vtag[j])]
    if gaps:
        raise ValueError(f"{len(gaps)} open garment edges")
    return m, layers

def toes(m, B, layers):
    # Rebuild the end of the forefoot in five articulated rays.
    for side, sign in (('.L',-1),('.R',1)):
        row = B.info['foot'][side][6]
        vs = [layers[i,'skin'] for i in row]
        pts = [m.verts[i] for i in vs]
        lo, hi = sorted((pts[2].x,pts[5].x))
        front = mean(pts)
        met = [m.v(p.lerp(front,.12) + Vector((0,.012,0)),m.wts[i],'skin') for p,i in zip(pts,vs)]
        for j in range(6):
            n=(j+1)%6
            m.f([vs[j],vs[n],met[n],met[j]],scale(SKIN_TONE,.82),SKIN,inside=front)
        m.f(met, scale(SKIN_TONE,.8), SKIN, inside=front)
        x = hi if sign<0 else lo
        for j, width in enumerate((.272,.213,.19,.175,.15)):
            w=(hi-lo)*width
            x+=sign*w/2
            start=front.y+.006
            rings=[]
            end=B.info['toe']-(0,.003,.009,.017,.027)[j]
            for t, r in ((0,.91),(.45,1.),(.84,.9),(1,.58)):
                rings.append([Vector((x+.004*sign*t+w*.50*r*cos(a*pi/3), start+(end-start)*t,
                                      .012+(4-j)*.00072 + w*.51*r*sin(a*pi/3))) for a in range(6)])
            loft(m,rings,scale(SKIN_TONE,.89),SKIN, m.wts[vs[4 if j<2 else 3]],rng,tag='toes')
            v=[m.v(rings[k][i]+Vector((0,.0001,.00045)),m.wts[vs[4 if j<2 else 3]]) for k,i in [(1,1),(1,2),(2,2),(2,1)]]
            m.f(v,(.52,.343,.245),SKIN,inside=front-Vector((0,0,.03)))
            x+=sign*w/2



def finish(m,B,layers,warrior=False):
    # Extend each bare finger's root into the knuckle, with a second ring
    # sharing the palm skin weights. Leave the thumb's existing web in place.
    base = B.mesh
    for side in ['.L','.R']:
        palm = B.arm[side][-1]
        for finger in range(2,6):
            vs = [i for i,t in enumerate(base.vtag) if t==('finger',side,finger,0)][:5]
            ring = [layers[i,'skin'] for i in vs]
            center = mean([m.verts[i] for i in ring])
            axis = (center-mean([base.verts[i] for i in B.arm[side][-3]])).normalized()
            near = min(palm,key=lambda i:(base.verts[i]-center).length)
            reach = max(.009,(center-base.verts[near]).dot(axis)+.01)
            dest = center-axis*reach
            joint = [m.v(dest+(m.verts[i]-center)*1.12, base.wts[near]) for i in ring]
            for k in range(5):
                l=(k+1)%5
                m.f([ring[k],ring[l],joint[l],joint[k]],scale(SKIN_TONE,.94),SKIN,inside=(center+dest)/2)

    if warrior:
        import warrior_portrait
        warrior_portrait.finish(m)
        return

    # Cropped temples and a broken, side-swept hairline.
    tree = base.bvh()
    head = {'head':1.}
    def scalp(x,z):
        p = tree.ray_cast(Vector((x,.36,z)),Vector((0,-1,0)),.7)[0]
        return p
    for i,tag in enumerate(m.tags):
        if tag != 'head':
            continue
        p = mean([m.verts[v] for v in m.faces[i]])
        if m.cols[i][0]>.24 and 1.559<p.z<1.619 and p.y>.057:
            h = 1.587 + .48*abs(p.x)
            if p.z<h:
                m.cols[i] = scale(m.cols[i],.53 + clamp((p.z-h+.018)/.018)*.32)
    for j in range(10):
        x = -.054+j*.012
        p = scalp(x,1.732-.009*abs(x)/.054)
        if p is None:
            continue
        length=rng.uniform(.009,.021) + (.012 if j in (2,3) else 0.)
        q = scalp(x-.016,p.z-length)
        if q is None:
            continue
        root = p + Vector((.003,-.012,.013))
        a,b,c,d,e = [m.v(v,head) for v in [
            root,p+Vector((-.013,.002,0)),p+Vector((.002,.011,.001)),
            p+Vector((.015,.002,.002)),q+Vector((0,.001,0))]]
        for f in [(a,b,c),(a,c,d),(b,e,c),(d,c,e),(a,d,e),(a,e,b)]:
            m.f(f,jitter(HAIR,rng,.24,.003),SKIN,inside=mean([m.verts[v] for v in (a,b,c,d,e)]))

def main():
    R = rig.Rig()
    body.PHYSIQUES['athletic']=.85
    body.SKIN_C,body.HAIR_C,body.SOLE=SKIN_TONE,HAIR,.002
    warrior = 'warrior' in sys.argv
    name = 'RaggedWarrior' if warrior else 'Ragged'
    B = body.build(R,print,'muscular' if warrior else 'athletic')
    if warrior:
        import warrior_portrait
        warrior_portrait.sculpt(B.mesh)
    m,layers=dress(B)
    toes(m,B,layers)
    finish(m,B,layers,warrior)
    fitting = None
    if warrior:
        import warrior_size
        fitting = warrior_size.fit(R,m)
    print(name,m.tri_count(),"triangles",len(m.verts),"vertices")
    assert all(0 < len(w) <= 4 and abs(sum(w.values())-1)<1e-5 for w in m.wts)
    assert m.tri_count() <= 20000
    scene.clear()
    s=bpy.context.scene
    arm=scene.make_armature(R,s.collection)
    ob=scene.to_object(m,s.collection,arm)
    print('Size',tuple(ob.dimensions),'bones',len(arm.data.bones))
    assert all(v.name in arm.data.bones for v in ob.vertex_groups)
    bpy.context.preferences.filepaths.save_version=0
    bpy.context.preferences.filepaths.file_preview_type="NONE"
    arm.hide_set(True)
    bpy.context.view_layer.objects.active=ob
    for area in bpy.context.screen.areas:
        if area.type == 'VIEW_3D':
            view = area.spaces.active
            view.shading.color_type='VERTEX'
            view.overlay.show_floor=False
            view.region_3d.view_location=(0,0,.91)
            view.region_3d.view_distance=3.
            view.region_3d.view_rotation=Vector((.35,-1,-.11)).to_track_quat('-Z','Y')
    bpy.ops.wm.save_as_mainfile(filepath=str(rig.SRC/(name+'.blend')),compress=True)
    outfits.export([m],name,rig.SRC/(name+'_parts.json'),fitting=fitting)
    if 'review' in sys.argv or 'draft' in sys.argv:
        cam,piv=scene.studio(s)
        s.render.engine='CYCLES'
        s.cycles.samples=4
        s.cycles.use_denoising=True
        out=rig.ROOT/'Logs/acceptance'/('ragged-warrior-2412' if warrior else 'ragged-player-2412')
        out.mkdir(parents=True,exist_ok=True)
        with tempfile.TemporaryDirectory(dir=out) as td:
            paths=[]
            for n,az in enumerate([0,90,180,-35]):
                paths.append(Path(td)/f'rest{n}.png')
                scene.shot(s,cam,piv,paths[-1],az,(0,.03,.91),2.02,(560,900))
            scene.sheet(paths,out/'Rest.png')
            if 'review' in sys.argv:
                arm.hide_set(False)
                paths=[]
                for name,az in [('guard',-31),('cross',20),('lunge',68),('bowdraw',34),('reload',-20),('armraise',-12)]:
                    P = pose.armraise(R,True) if name=='armraise' else getattr(pose,name)(R,B)
                    scene.apply_pose(arm,R,P)
                    paths.append(Path(td)/(name+'.png'))
                    scene.shot(s,cam,piv,paths[-1],az,(0,.03,.92),2.36,(900,950))
                scene.sheet(paths,out/'Poses.png',rows=2)


if __name__ == '__main__':
    main()
