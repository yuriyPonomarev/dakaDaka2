"""Marrow Guard. Original millimetre cross-sections, shared construction approach with GoblinKeykeeper."""
import bpy, bmesh, sys, random, math
from math import sin,cos,pi,tau
from mathutils import Vector as V, Matrix
from pathlib import Path
out=Path(__file__).resolve().parent
proof=out.parents[2]/'Logs/acceptance/marrow-1221'
proof.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
random.seed(1221)
def world(p): return V(p)*.001
palette={'bone':'d2b88e','warm':'bda37d','ridge':'e0c89d','shade':'917458','cavity':'271b18','pit':'100d0e','tooth':'e8cf9d',
         'scarf':'903626','fold':'68231d','hem':'b65333','cloth':'53201c','patch':'783026','linen':'b59b78','wrap':'938064',
         'hide':'563425','edge':'835138','dark':'35211b','brass':'c08b43','bright':'efc171','stud':'936031','iron':'504c4c','steel':'93877a'}
verts=[]; faces=[]; colors=[]; weights=[]; bones={}
def bone(k,a,b,parent=None): bones[k]=(world(a),world(b),parent)
def mix(a,b,t):return {a:1-t,b:t}
def add(p,w):
    verts.append(world(p)); weights.append({w:1} if type(w)==str else w)
    return len(verts)-1
def face(ix,c):
    faces.append(ix);colors.append(c)
def shell(loops,c,w=None,cyclic=False):
    rings=[[add(p,w[i] if isinstance(w,list) else w) for p in ring] for i,ring in enumerate(loops)]
    for i,(a,b) in enumerate(zip(rings,rings[1:]+rings[:int(cyclic)])):
        for j in range(len(a)):
            face((a[j-1],a[j],b[j],b[j-1]),c(i,j) if callable(c) else c)
    if not cyclic:
        for i in [0,-1]:face(rings[i],c(0 if i==0 else len(loops)-2,0) if callable(c) else c)
def oval(x,y,z,rx,ry,n,off=0):
    return [V((x+rx*sin(a),y-ry*cos(a),z)) for a in [tau*i/n+off for i in range(n)]]
def stack(rows,c,w,n=12,off=0):
    shell([oval(*r,n,off) for r in rows],c,w)
def tube(rows,c,w,n=8,guide=(0,1,0)):
    pts=[V(r[:3]) for r in rows]; loops=[]
    for i,p in enumerate(pts):
        d=(pts[min(i+1,len(pts)-1)]-pts[max(i-1,0)]).normalized()
        u=d.cross(V(guide)).normalized()
        if u.length<.5:u=d.cross(V((1,0,0))).normalized()
        v=d.cross(u)
        loops.append([p+u*(cos(j*tau/n)*rows[i][3])+v*(sin(j*tau/n)*rows[i][-1]) for j in range(n)])
    shell(loops,c,w)
def disc(contour,center,c,w,depth=7,bevel=.68):
    rim=[V(p) for p in contour]; q=V(center)
    shell([[p+V((0,depth,0)) for p in rim],rim,[q.lerp(p,bevel) for p in rim],[q.lerp(p,.12) for p in rim]],c,w)
def ball(p,r,c,w,n=10):
    stack([(p[0],p[1],p[2]+r[2]*sin(a),r[0]*cos(a),r[1]*cos(a)) for a in (-1.35,-.65,0,.65,1.35)],c,w,n)
def hoop(p,r,b,c,w,turn=0,num=16):
    A=V((cos(turn),sin(turn),0)); Z=V((0,0,1)); B=A.cross(Z)
    shell([[V(p)+(cos(a)*A+sin(a)*Z)*(r+b*cos(tau*j/7))+B*(b*sin(tau*j/7)) for j in range(7)] for a in [tau*i/num for i in range(num)]],c,w,True)
def rod(a,b,r,c,w,n=8):
    tube([(*a,r),(*b,r)],c,w,n)
H='Head';C='Chest';N='Neck';P='Hips';S='Spine'
J='Jaw'
bone(P,(0,18,953),(0,22,1080))
bone(S,(0,22,1080),(0,39,1250),P)
bone(C,(0,39,1250),(0,4,1510),S)
bone(N,(0,4,1510),(0,-44,1656),C)
bone(H,(0,-44,1656),(0,-60,1839),N)
bone(J,(0,-64,1693),(0,-158,1620),H)
B='bone';R='ridge';W='warm'
# Vault, face and occiput. Inset orbital wells have steep walls and a dark floor.
stack([(0,-43,1675,38,51),(0,-43,1692,65,77),(0,-33,1729,76,88),(0,-51,1752,82,102),
       (0,-52,1780,82,104),(0,-47,1814,68,85),(0,-43,1836,39,54),(0,-41,1841,19,29)],B,H,14)
for side in [-1,1]:
    def eye(pts):return [V((side*x,y,z)) for x,y,z in pts]
    rim=eye([(8,-162,1734),(24,-162,1743),(52,-149,1753),(65,-132,1745),(68,-128,1722),
             (53,-139,1705),(34,-157,1700),(16,-161,1709)])
    outer=eye([(1,-157,1730),(5,-158,1757),(54,-137,1770),(75,-103,1751),(78,-110,1711),
               (65,-131,1684),(34,-151,1682),(6,-154,1698)])
    ctr=V((side*37,-149,1726))
    loops=[[p+V((0,47,0)) for p in outer],outer,rim,[ctr.lerp(p,.89)+V((0,7,0)) for p in rim],
           [ctr.lerp(p,.64)+V((0,26,0)) for p in rim]]
    shell(loops,lambda i,j:[W,B,'shade','pit'][i],H)
    tube([(side*44,-137,1693,14),(side*70,-114,1697,14),(side*73,-75,1700,8),(side*59,-52,1706,10)],B,H,7,(0,0,1))
    tube([(side*56,-67,1695,12,10),(side*57,-76,1655,18,9),(side*52,-90,1630,19,10),
          (side*38,-129,1621,12,13),(side*21,-151,1616,13,12)],W,J,7,(1,0,0))
stack([(0,-137,1664,42,33),(0,-128,1683,52,39),(0,-117,1700,43,35),(0,-114,1711,25,26)],B,H,10)
stack([(0,-149,1690,15,20),(0,-155,1708,11,20),(0,-151,1742,9,13),(0,-140,1756,10,14)],B,H,7)
disc([(-5,-174,1708),(5,-174,1708),(15,-167,1682),(6,-170,1678),(0,-171,1682),(-9,-169,1679),(-15,-167,1684)],(0,-176,1691),'pit',H,12)
stack([(0,-138,1602,19,25),(0,-138,1608,33,33),(0,-133,1622,43,37),(0,-132,1634,41,31)],B,J,10)
stack([(0,-127,1625,35,27),(0,-125,1650,40,31),(0,-130,1672,39,29)],'pit',H,10)
rng=random.Random(49221)
for lower in [False,True]:
    lost=rng.sample(range(14),7)
    for i in range(14):
        if i in lost:continue
        a=(i-6.5)*.212
        x=36*sin(a);y=-130-34*cos(a)
        z=1631 if lower else 1667
        dz=(1 if lower else -1)*rng.uniform(14,19)
        stack([(x,y,z,4.6,5),(x,y,z+dz*.73,4,4.5),(x+sin(i),y-1,z+dz,3.2,3.9)],'tooth',J if lower else H,6)
# Vertebral curves, sternum and ribs.
for a,b,n,r,k in [((0,30,980),(0,14,1103),4,32,P),((0,14,1090),(0,58,1272),5,27,S),
                  ((0,58,1260),(0,74,1410),5,25,C),((0,74,1399),(0,22,1538),5,22,C),
                  ((0,22,1520),(0,-44,1690),5,21,N)]:
    for i in range(n):
        p=V(a).lerp(V(b),i/n);q=V(a).lerp(V(b),(i+1)/n)
        tube([(*p,r*.83),(*p.lerp(q,.25),r*1.1),(*p.lerp(q,.84),r),(*q,r*1.04)],W,k,7)
        tube([(*p.lerp(q,.48),r*.86),(*(p+V((0,r*1.9,-3))),r*.31)],W,k,5,(1,0,0))
stack([(0,-117,1250,11,11),(0,-129,1309,22,14),(0,-130,1370,17,13),(0,-117,1443,31,15),(0,-92,1495,25,12)],B,C,8)
for s in [-1,1]:
    for i,(z,width,depth,drop,h,cut) in enumerate([(1510,107,99,42,10,0),(1480,136,119,56,11,0),(1449,156,132,65,12,0),
            (1419,169,136,78,13,0),(1386,177,135,86,13,0),(1350,175,126,97,12,0),(1314,163,114,106,10,0),(1273,145,91,100,8,3)]):
        rows=[]
        for j in range(12-cut):
            t=j/11;a=pi*t
            x=s*(9+(width-9)*sin(a))
            y=(65+21*sin(a)-depth)*.5+(65+21*sin(a)+depth)*cos(a)*.5
            zz=z-drop*(.79*t+.58*sin(a*.91))+max(0,i-2)*18*max(0,3.8*t-2.8)**1.35
            rows.append((x,y,zz,h*(.96+.23*sin(a)),h*.79))
        if i in (0,5,6):rows[-1]=(s*8,-114 if i==0 else -125,rows[-1][2],h,h*.85)
        tube(rows,B,C,6,(0,0,1))
    side='_L' if s>0 else '_R'
    k='Shoulder'+side
    bone(k,(s*16,-88,1483),(s*198,0,1490),C)
    tube([(s*9,-96,1471,16),(s*58,-104,1488,12),(s*132,-53,1500,10),(s*179,-28,1517,16),(s*202,3,1502,18)],R,k)
    disc([(s*62,71,1487),(s*170,21,1512),(s*193,3,1481),(s*134,57,1385),(s*101,81,1351)],(s*127,48,1451),W,k,18)
    # Ilium and obturator foramen.
    stack([(s*92,3,934,30,40),(s*77,6,986,46,54),(s*81,18,1049,78,86),(s*97,25,1082,52,64)],B,P,9)
    tube([(s*96,13,978,27),(s*72,21,912,21),(s*47,8,895,15),(s*8,-62,929,15),(s*20,-69,951,15),(s*89,-27,971,24)],W,P,7,(0,1,0))
stack([(0,62,933,15,16),(0,46,1023,64,39),(0,36,1054,49,32)],W,P,8)

# Limb axes and flared epiphyses. Individual phalanges stay rigid.
for s in [-1,1]:
    def m(x,y,z):return V((s*x,y,z))
    side='_L' if s>0 else '_R'
    def limb(key,parent,pts,n=8):
        k=key+side
        rows=[(*m(*p[:3]),*p[3:]) for p in pts]
        if k not in bones:bone(k,rows[0][:3],rows[-1][:3],parent)
        tube(rows,B,k,n)
        return k
    thigh=limb('UpperLeg',P,[(98,2,968,27),(139,0,939,35),(147,-6,893,26),(145,-11,752,19),(143,-26,599,23),(144,-30,556,45,33),(143,-30,518,33,26)])
    shin=limb('LowerLeg',thigh,[(143,-29,537,34,28),(146,-31,511,40,33),(148,-31,473,26),(149,-18,358,20,23),(155,6,171,15,18),(157,7,111,21),(157,10,82,30,26)])
    limb('LowerLeg',thigh,[(176,-11,507,16),(181,-6,475,10),(190,11,308,8),(181,18,151,9),(181,12,75,15)],6)
    ball(m(143,-61,537),(27,19,33),R,shin,7)
    foot='Foot'+side;toes='Toes'+side
    bone(foot,m(157,10,82),m(177,-131,34),shin)
    bone(toes,m(177,-131,34),m(190,-195,10),foot)
    stack([(s*156,24,0,28,30),(s*156,21,24,36,49),(s*160,-6,52,40,54),(s*157,8,86,28,33)],B,foot,8)
    tube([(*m(157,3,53),31,31),(*m(167,-49,48),40,23),(*m(172,-77,38),36,21)],B,foot,8,(0,0,1))
    for j in range(5):
        d=j-2;v=m(188+22*d,-138+6*d,21);r=12-j*.98
        a=m(167+13*d,-61,39);b=m(201+23*d,-203+9*d+2*d*d,r*1.04)
        tube([(*a,12),(*a.lerp(v,.6),r*.78),(*v,r*1.13)],B,foot,6,(0,0,1))
        mid=v.lerp(b,.51)
        tube([(*v,r),(*mid,r*.82),(*b,r)],B,toes,6,(0,0,1))
    arm=limb('UpperArm','Shoulder'+side,[(198,0,1490,30),(205,0,1470,38),(217,6,1436,26),(246,11,1341,19),(270,20,1223,14),(278,22,1189,30,25),(276,16,1164,25,20)])
    fore=limb('LowerArm',arm,[(276,16,1174,22),(275,11,1141,15),(278,-9,1091,11),(299,-67,962,9),(304,-84,933,14)])
    limb('LowerArm',arm,[(290,9,1191,17),(298,-2,1136,10),(316,-29,1079,13),(326,-63,980,13),(327,-85,936,23,14)],7)
    hand='Hand'+side
    bone(hand,m(315,-84,933),m(330,-136,861),fore)
    ball(m(315,-92,924),(31,20,21),B,hand,8)
    for j,name in enumerate(['Index','Middle','Ring','Little']):
        d=j-1.5
        a=m(313+d*14,-100+d*4,919)
        p=m(328+d*20,-131+9*d,850+4*d*d)
        tube([(*a,10),(*a.lerp(p,.5),6.5),(*p,10)],B,hand,6)
        parent=hand
        for t,(x,y,z) in enumerate([(0,-24,-36),(-10,-24,-15),(-13,-16,-3)]):
            q=p+m(x+2*d,y,z)*(1-.075*d*d)
            k=name+str(t+1)+side;bone(k,p,q,parent)
            r=9-t*1.25
            tube([(*p,r),(*p.lerp(q,.55),r*.73),(*q,r*.92)],B,k,6)
            p=q;parent=k
    thumb=limb('Thumb1',hand,[(296,-104,921,12),(280,-131,899,9),(276,-151,885,11)],6)
    limb('Thumb2',thumb,[(276,-151,885,10),(281,-173,869,9),(290,-182,864,7)],6)
# Slight asymmetry in the patellae, heel and toe fans. Keep the sole on grade.
for v in verts:
    if v.z<0:v.z=0
mode=sys.argv[-1]
if mode!='bare':exec((out/'costume.py').read_text())
exec((out/'finish.py').read_text())
