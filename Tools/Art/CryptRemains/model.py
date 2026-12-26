"""Blender background authoring for static crypt decoration. Run from the Unity checkout.
Local coordinates in this file are lateral, anterior, superior, in metres.
The editor consumes indexed tenths of a millimetre and per-face cavity values only.
"""
import json
import random
import runpy
from pathlib import Path
from math import sin, cos, pi
import bpy
import bmesh
from mathutils import Vector as V, Matrix
from mathutils.bvhtree import BVHTree

OUT = Path('Assets/DakaDakaCryptDemo/Editor/MiniMap/CryptRemains.json')
anatomy = runpy.run_path('Tools/Art/BellKeeper/anatomy.py')
bpy.ops.wm.read_factory_settings(use_empty=True)


class Shell:
    bridge = anatomy['Surface'].bridge
    rings = anatomy['Surface'].rings

    def __init__(self):
        self.verts, self.faces, self.tones = {}, [], []
        self.transform = V
        self.tone = 1

    def face(self, owner, coords, dark=False):
        keys = [tuple(round(c, 6) for c in self.transform(V(p))) for p in coords]
        ids = list(dict.fromkeys(self.verts.setdefault(p, len(self.verts)) for p in keys))
        if len(ids) >= 3:
            self.faces.append(ids)
            self.tones.append(.105 if dark else self.tone)

    def rings(self, owner, rows):
        if owner == 'Head' and len(rows) == 14:
            return  # Replace the two ridges with individual surviving teeth.
        anatomy['Surface'].rings(self, owner, rows)

    def tube(self, path, radii, n=5, tone=1):
        p = list(map(V, path))
        t = (p[1]-p[0]).normalized()
        u = t.orthogonal().normalized()
        rings = []
        for i, center in enumerate(p):
            t = (p[min(i+1,len(p)-1)] - p[max(i-1,0)]).normalized()
            v = t.cross(u).normalized()
            u = v.cross(t)
            r = radii[i] if isinstance(radii, list) else radii
            rings.append([center + r*(cos(j*2*pi/n)*u + sin(j*2*pi/n)*v) for j in range(n)])
        self.tone = tone
        self.rings('Body', rings)
        self.tone = 1

    def long(self, a, b, r, n=5):
        d = V(b) - V(a)
        self.tube([V(a) + d*t for t in (0,.055,.18,.72,.93,1)],
                  [r*j for j in (1,1.22,.72,.63,1.15,.85)], n)

    def head(self, pivot, pitch=0, yaw=0, lean=0, seed=2412):
        rot = Matrix.Rotation(yaw,3,'Z') @ Matrix.Rotation(lean,3,'Y') @ Matrix.Rotation(pitch,3,'X')
        self.transform = lambda p: V(pivot) + rot @ (V((p.x,-p.y,p.z-1.796))*.887)
        anatomy['skull'](self)
        for k in sorted(random.Random(seed).sample(range(24),12)):
            x = ((k%12)-5.5)*.0081
            y = .107 - .020*(x/.046)**2
            z = .004*(x/.046)**2
            lower = k>=12
            a = (x, -y+(.005 if lower else 0), (1.702 if lower else 1.740)+z)
            b = (x*.98,a[1]-.001, (1.718 if lower else 1.720)+z)
            self.tube([a,b],[.0046,.0038],4,1.08)
        self.transform = V

    def finish(self, name, to_unity):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(list(self.verts), [], self.faces)
        mesh.update()
        bm = bmesh.new()
        bm.from_mesh(mesh)
        for f in bm.faces:
            f.material_index = round(self.tones[f.index]*100)
        bmesh.ops.triangulate(bm, faces=list(bm.faces))
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.normal_update()
        bm.verts.index_update()
        tree = BVHTree.FromBMesh(bm)
        rnd = random.Random(632)
        rays = [V([rnd.uniform(-1,1) for _ in range(3)]).normalized() for _ in range(48)]
        data = dict(name=name, mm=[], faces=[])
        for v in bm.verts:
            data['mm'].extend(round(c*10000) for c in to_unity(v.co))
        # Centroid occlusion colours the deep sockets and the spaces between ribs.
        for f in bm.faces:
            origin = f.calc_center_median()+f.normal*.0003
            vis = occ = 0
            for ray in rays:
                w = f.normal.dot(ray)
                if w <= 0: continue
                vis += w
                hit = tree.ray_cast(origin,ray,.065)[3]
                if hit is not None: occ += w*(1-hit/.065)
            tone = f.material_index*.01 * (1-.76*occ/max(vis,.001))
            data['faces'].extend([*(v.index for v in f.verts),round(210*tone)])
        print(name,len(bm.faces),[tuple(round(fn(data['mm'][i::3])*.0001,4) for i in range(3)) for fn in (min,max)])
        bm.to_mesh(mesh)
        bm.free()
        return data


def figure(pose):
    seat, bound = pose=='Prisoner', pose=='Rack'
    s = Shell()
    # Sacrum and vertebrae, with a shallower lumbar and cervical curve.
    def back(z):
        return V((-.092*z if seat else 0, .034+.010*cos((z-.125)*16), z))
    s.tube([back(i*.05) for i in range(13)],.014,5,.79)
    for i in range(20):
        z = i*.028+.022
        r = .024-.010*z
        s.tube([back(z-.011),back(z+.011)],[r,r*.81],5)
    s.tube([(0,.046,-.057),(0,.049,.016),(0,.06,.073)],[.032,.048,.025],6,.86)
    s.tube([back(.257)+V((0,.157,0)),back(.392)+V((0,.172,0)),back(.475)+V((0,.125,0))],
           [.012,.017,.024],5)
    for side in (-1,1):
        hip = V((side*.093,.092,0))
        # Folded iliac plates and the pubic arch.
        rim = [(.027,.043,.066),(.088,.023,.134),(.147,.045,.112),(.152,.078,.073),
               (.118,.115,.013),(.085,.123,-.008),(.054,.066,.007)]
        wing = [V((side*x,y,z)) for x,y,z in rim]
        inner = [v+V((-side*.008,.013,0)) for v in wing]
        s.bridge('Body',wing,inner,True)
        for i in range(len(rim)):
            s.face('Body',[wing[i-1],wing[i],(.085*side,.039,.047)])
            s.face('Body',[inner[i-1],inner[i],(.082*side,.059,.044)])
        s.tube([hip,(side*.063,.154,-.018),(0,.162,-.022),(side*.037,.095,-.074),
                (side*.069,.056,-.055),hip],[.022,.015,.013,.012,.02,.023],5)
        for i in range(10):
            z = .486-i*.025
            r = [.074,.105,.119,.13,.138,.141,.142,.139,.132,.122][i]
            end = 3.14 if i < 7 else 3.14-(i-6)*.43
            path = []
            for j in range(8):
                a = end*j/7
                dy = (.078+.011*sin(i*.36))*(1-cos(a))
                dz = -.043*sin(a)-.019*(1-cos(a)) + max(0,i-6)*.006*a
                path.append(back(z)+V((side*r*sin(a),dy,dz)))
            s.tube(path,[.010,.009,.008,.007,.007,.007,.0065,.007],4)
        shoulder = V((side*.17,.096,.464))+V((back(.464).x,0,0))
        s.tube([back(.46)+V((0,.14,0)),shoulder+V((-side*.065,.059,.023)),shoulder],
               [.013,.009,.016])
        s.tube([shoulder,back(.453)+V((side*.093,.016,0)),back(.369)+V((side*.071,.011,0))],
               [.019,.029,.012],4,.89)
        if bound:
            # Bend outwards around the head. Forearms meet the wrist cuffs.
            elbow = V((side*.343,.055,.67))
            wrist = V((side*.16,.056,.77))
        elif seat:
            elbow = V((side*.253,.136,.204))
            wrist = V((.133,.363,.346) if side>0 else (-.313,.304,-.048))
        else:
            elbow = V((side*.285,.036,.225))
            wrist = V((side*.218,.034,-.012) if side>0 else (-.077,.129,.100))
        s.long(shoulder,elbow,.021)
        offset = V((side*.026,.002,0))
        s.long(elbow,wrist,.014,4)
        s.long(elbow+offset,wrist+offset*.77,.011,4)
        axis = V((-side*.24,0,.96) if bound else ((side*.14,.96,-.24) if seat else
                 ((-.4,0,-.916) if side>0 else (.96,.296,-.32))))
        spread = V((axis.z,0,-axis.x)).normalized() if not seat else V((1,0,0))
        for j in range(-2,3):
            start = wrist+offset*.37+spread*j*.006
            mid = start+axis*.063+spread*j*.011
            tip = mid+axis*(.073-.007*j*j)+spread*j*.006
            s.tube([start,mid,tip,tip+V((.003,.009,-.008))],[.008,.007,.005,.0035],4)
        if seat:
            knee = V((.16,.386,.30) if side>0 else (-.215,.495,.04))
            ankle = V((.195,.634,-.032) if side>0 else (-.244,.884,-.031))
        else:
            knee = V((side*(.107 if bound else .151),.056 if bound or side>0 else .172,-.388))
            ankle = V((side*(.128 if bound else .17),.06,-.754 if bound else -.777))
        s.long(hip,knee,.032,6)
        s.long(knee,ankle,.026)
        s.long(knee+offset*1.35,ankle+offset,.01,4)
        s.tube([knee+V((0,.027,.02)),knee+V((0,.035,-.02))],[.019,.011])
        foot = V((side*.075,.96,.25)) if not seat else V((side*.16,.79,.55))
        heel = ankle + (V((0,-.04,-.026)) if not seat else V((0,-.022,-.041)))
        s.tube([heel,ankle,ankle+foot*.065],[.019,.032,.018])
        for j in range(-2,3):
            base = ankle+V((j*.012,-.003,0))
            ball = base+foot*.117+V((j*.006,0,-.025))
            s.tube([base,ball,ball+foot*(.055-side*j*.006)],[.009,.008,.005],4)
    center = V((-.076,.116,.651) if seat else (0,.104,.654))
    s.tube([back(.548),center],[.018,.024])
    s.head(center,-.36 if seat else -.06,.19 if bound else -.32,
           -.19 if seat else .055,{'Prisoner':579,'Rack':132,'Fallen':241}[pose])
    if seat:
        return s.finish(pose,lambda p:(p.x,p.z+.085,p.y-.123))
    return s.finish(pose,lambda p:(-p.z,p.y,p.x))


def build():
    skull = Shell()
    skull.head((0,0,.102))
    pieces = [skull.finish('Skull',lambda p:(p.x,p.z,p.y))]
    for pose in ('Rack','Fallen','Prisoner'):
        pieces.append(figure(pose))
    bone = Shell()
    bone.long((0,0,0),(0,0,.36),.019,6)
    for side in (-1,1):
        bone.tube([(side*.011,0,.33),(side*.014,0,.358)],[.012,.013],5)
    pieces.append(bone.finish('LongBone',tuple))
    OUT.write_text(json.dumps(dict(parts=pieces),separators=(',',':'))+'\n')


build()
