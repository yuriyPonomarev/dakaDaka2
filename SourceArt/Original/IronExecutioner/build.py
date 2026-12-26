"""Iron Executioner. Concept 02 in millimetres. Axes +Z up and -Y forward."""
from pathlib import Path
src=Path(__file__).resolve().parent
guard=src.parent/'MarrowGuard'
body=(guard/'build.py').read_text()
exec(body[:body.index("bone(P,")].replace('marrow-1221','iron-executioner-1221'))
mode=sys.argv[-1]
palette.update(iron='56535a',steel='87807b',black='2c292b',soot='3a3538',lip='9f7756',bronze='b17343',
               rust='794633',copper='8a5336',blade='716769',hollow='3e3534',rag='503730',fray='67483e')
X,Y,Z=[V(v) for v in [(1,0,0),(0,1,0),(0,0,1)]]
I='iron';T='steel';D='soot';K='black';L='lip';U='bronze'
bone('Root',(0,0,0),(0,0,180))
bone(P,(0,10,935),(0,15,1115),'Root')
bone(S,(0,15,1115),(0,24,1310),P)
bone(C,(0,24,1310),(0,0,1630),S)
bone(N,(0,0,1630),(10,-52,1795),C)
bone(H,(10,-52,1795),(12,-56,1990),N)
bone(J,(6,-85,1810),(12,-203,1726),H)
# The family skull is reused. Concealed anatomy under opaque plate is omitted.
exec(body[body.index("B='bone'"):body.index('# Vertebral curves')])
Rz=Matrix.Rotation(.09,3,'Z')
for i,p in enumerate(verts):
    verts[i]=world((10,-51,1707))+Rz@((p-world((0,-43,1602)))*1.20)
def cub(u,v,a,b,cut=.23):
    return [u*(i*a)+v*(j*b) for i,j in [(-1+cut,-1),(1-cut,-1),(1,-1+cut),(1,1-cut),(1-cut,1),(-1+cut,1),(-1,1-cut),(-1,-1+cut)]]
def box(p,u,v,a,b,d,c,w,bevel=4,cut=.18):
    p=V(p); n=u.cross(v).normalized()
    shell([[p+n*t+q for q in cub(u,v,a-f,b-f,cut)] for t,f in [(-d,bevel),(-d+bevel,0),(d-bevel,0),(d,bevel)]],c,w)
def stud(p,normal,w,r=15,roll=.1):
    p=V(p);n=V(normal).normalized()
    u=n.cross(Z).normalized()
    if u.length<.6:u=n.cross(X).normalized()
    u=Matrix.Rotation(roll,3,n)@u;v=n.cross(u)
    shell([[p+n*(t*r)+r*f*(u*i+v*j) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]]
           for t,f in [(-.83,1),(.12,1),(.69,.31)]],lambda i,j:['copper',U][i],w)
def rings(rows,w,c=I,n=12):
    a=[tau*j/n for j in range(n)]
    def section(x,y,z,rx,ry,ridge,drop):
        return [V((x+rx*sin(t),y-ry*cos(t)-ridge*max(0,cos(t))**18,z-drop*max(0,cos(t))**6)) for t in a]
    shell([section(*r) for r in rows],(lambda i,j:c[i]) if isinstance(c,list) else c,w)
def axis(a,b,guide=Y):
    k=(b-a).normalized();u=k.cross(guide).normalized()
    return u,k.cross(u),k
def barrel(a,b,rows,w,c=I,n=10):
    u,v,k=axis(a,b)
    shell([[a.lerp(b,t)+u*(r*sin(tau*j/n))+v*(h*cos(tau*j/n)) for j in range(n)] for t,r,h in rows],
          (lambda i,j:c[i]) if isinstance(c,list) else c,w)
# Two-hand stance derived from the grip. Sword origin is the centre of the primary grip.
A=V((.303,.070,1)).normalized();Bv=Y.cross(A).normalized();F=A.cross(Bv)
def sword(x,y,z):return V((-332,-534,0))+A*z+Bv*x+F*y
def hand(s):return sword(0,0,1504 if s<0 else 1683)
def joint(s):
    return V((s*302,6,1550)),V((s*(302 if s<0 else 358),-192 if s<0 else -150,1290 if s<0 else 1312)),hand(s)+Bv*(s*87)+F*40-A*20
def leg(s):
    return V((s*143,0,995)),V((s*246,-62,568)),V((s*306,13,121))
for s,suf in [(-1,'_R'),(1,'_L')]:
    sh,el,wr=joint(s);hp,kn,an=leg(s)
    for k,a,b,parent in [('Shoulder',(s*30,0,1570),sh,C),('UpperArm',sh,el,'Shoulder'+suf),('LowerArm',el,wr,'UpperArm'+suf),
                          ('Hand',wr,hand(s),'LowerArm'+suf),('UpperLeg',hp,kn,P),('LowerLeg',kn,an,'UpperLeg'+suf),('Foot',an,(s*360,-202,40),'LowerLeg'+suf)]:
        bone(k+suf,a,b,parent)
bone('Greatsword',sword(0,0,1504),sword(0,0,1280),'Hand_R')
if mode=='frame':
    for k,(a,b,_) in bones.items():
        if k not in ['Root','Jaw','Head']:
            a*=1000;b*=1000
            rod(a,b,23,'bone',k);ball(a,(42,42,42),'warm',k)
    ball((0,5,1440),(243,176,248),'warm',C)
    ball((0,5,1020),(201,139,112),'warm',P)
    rod(sword(0,0,6),sword(0,0,1860),33,T,'Greatsword')
    exec((src/'finish.py').read_text())
    sys.exit(0)
# Ribbed waist, overlapping plackart, deep breastplate and separate gorget.
stack([(0,8,897,174,128),(0,6,1000,233,165),(0,6,1150,198,150)],K,P)
for j in range(3):
    z=1090+99*j;r=219+13*j
    rings([(0,10,z,r,163,10,47),(0,10,z+9,r+6,172,10,47),(0,10,z+86,r+3,177,10,24),
           (0,10,z+133,r-19,160,10,10)],S,[L,D,K])
rings([(0,9,1290,231,173,16,57),(0,9,1311,253,193,22,57),(0,6,1480,319,206,35,34),
       (0,8,1575,315,198,30,7),(0,4,1661,225,147,8,5),(0,4,1685,138,121,0,0)],C,[L,I,I,I,D],14)
for s in (-1,1):
    stud((s*135,-187,1542),(s*.32,-1,.12),C,17,.6*s)
    stud((s*67,-168,1630),(s*.24,-1,.6),C,13)
stack([(0,-14,1610,105,104),(0,-17,1755,103,103),(0,-18,1790,82,88)],K,N)
rings([(0,-10,1622,154,144,0,38),(0,-10,1670,178,171,8,40),(0,-12,1755,183,173,8,78),
       (0,-12,1763,179,171,8,78),(0,-12,1760,165,155,8,78),(0,-12,1692,152,143,7,67)],C,[D,I,L,T,K],14)
# Bucket helm with a diagonal sheared opening and small notches across the brow.
angles=[0,9,19,29,39,48,57,65,78,97,119,143,165,180,201,223,246,267,284,299,309,318,325,331,337,345,351]
bottom=[1889,1897,1904,1896,1915,1897,1818,1709,1702,1698,1716,1714,1711,1709,1714,1722,1710,1700,1703,1740,1781,1801,1814,1831,1830,1860,1872]
def helmet(t,h,f=1):
    a=math.radians(t)+.05
    return V((12+f*(123+(2020-h)*.09)*sin(a),-40-f*(157+(2020-h)*.132)*cos(a),h))
shell([[helmet(t,h,f) for t,z in zip(angles,bottom) for h in [level(z)]] for level,f in [
     (lambda z:1990,.86),(lambda z:z+15,.906),(lambda z:z,.995),(lambda z:z+9,1.016),(lambda z:1988,1),
     (lambda z:2006,.96),(lambda z:2021,.76),(lambda z:2026,.42)]],
     lambda i,j:[K,K,L,I,T,I,I][i],H)
for t in range(0,360,36):
    a=math.radians(t)+.05
    stud(helmet(t,1959),V((sin(a),-cos(a),.105)),H,16,.21)


# Flared laminar hip defences, independent cuisses and ridged poleyns.
for s,suf in [(-1,'_R'),(1,'_L')]:
    hp,kn,an=leg(s)
    thigh='UpperLeg'+suf;shin='LowerLeg'+suf;foot='Foot'+suf
    barrel(hp,kn,[(-.13,124,111),(.12,128,124),(.58,110,110),(.91,91,92),(1,78,78)],thigh,[D,K,I,D])
    for j in range(3):
        z=952-126*j
        x=s*(196+j*37)
        r=154-j*10
        rings([(x,2,z-9,r+8,182-j*10,8,36),(x,2,z,r+5,186-j*10,8,36),
               (x-s*14,8,z+74,r-11,173-j*11,7,23),(x-s*49,8,z+184,r-35,135-j*9,6,13)],
               thigh,[L,I,I],10)
        stud((x,-182+j*10,z+16),(0,-1,.21),thigh,16,.22*s)
        stud((x+s*(r*.87),-68,z+23),(s*.9,-.4,.15),thigh,13,.44)
    barrel(kn,an,[(-.06,78,81),(.17,92,89),(.31,108,98),(.6,84,86),(.86,68,76),(1.05,70,72)],shin,[K,I,I,I,D])
    for j in [.224,.84]:
        barrel(kn,an,[(j-.027,99 if j<.3 else 82,101 if j<.3 else 85),
                      (j+.002,109 if j<.3 else 87,109 if j<.3 else 92),
                      (j+.054,111 if j<.3 else 84,108 if j<.3 else 89)],shin,[L,D])
    rings([(kn.x+s*9,-59,495,87,98,17,54),(kn.x+s*6,-60,509,100,100,21,62),
           (kn.x,-68,580,119,108,37,8),(kn.x-s*8,-55,667,99,94,15,-59),
           (kn.x-s*10,-54,675,89,85,11,-57)],shin,[L,I,I,T],10)
    stud((kn.x+s*106,-99,581),(s,-.45,.09),shin,16,.61)
    # Sabatons with an upturned pointed toe and four stepped lames.
    v=V((s*.39,-.92,0)).normalized();u=Z.cross(v)
    def sole(y,z,w,h,top):
        return an.x*X+an.y*Y+y*v+u*w+Z*(z+h*top)
    outline=[(-95,-66),(-56,-87),(103,-91),(197,-83),(259,-41),(259,41),(197,83),(103,91),(-56,87),(-95,66)]
    shell([[sole(y,z,x*sz,h,1 if y<0 else max(0,1-y/215)) for y,x in outline]
           for z,h,sz in [(0,0,.98),(12,0,1.04),(33,0,1.04),(68,95,.94),(72,117,.75)]],lambda i,j:[K,'copper',D,K][i],foot)
    for j in range(4):
        t=39+53*j
        def arch(y,h,r):
            return [sole(y,39+max(0,1-y/240)*10,r*x,h,f) for x,f in
                    [(-1,0),(-.98,.65),(-.73,.92),(-.42,1),(.42,1),(.73,.92),(.98,.65),(1,0)]]
        a=168-29*j
        shell([arch(t-65,a,78),arch(t,a-17,97-j*1.6),arch(t+45,a-31,99-j*4),
               arch(t+51,a-43,94-j*4)],lambda i,j:[I,I,L][i],foot)
    # toe cap
    shell([[sole(y,z,x*scale,0,0) for y,x in [(192,-80),(225,-81),(278,-46),(278,46),(225,81),(192,80)]]
           for scale,z in [(1,13),(1.03,23),(.98,62),(.72,80)]],lambda i,j:[L,I,T][i],foot)
# Tattered saddlecloth. Real holes in the hem and valleys between pleats.
for sign in [-1,1]:
    edges=[-171,-153,-127,-108,-84,-66,-35,-18,6,24,46,74,95,115,130,148,174]
    hem=[609,522,577,485,532,479,437,574,527,645,542,398,474,532,471,569,638]
    loops=[]
    for t,b in [(0,0),(.35,0),(.64,0),(.83,0),(1,0),(1,11),(.83,11),(.64,11),(.35,11),(0,11)]:
        row=[]
        for i,x in enumerate(edges):
            h=hem[i if sign<0 else -i-1]-(55 if sign>0 else 0)
            z=1131+(h-1131)*t
            dep=160+61*min(1,t*1.8)-b+11*cos(i*2.7)+18*sin(i*1.76+t*1.6)-.0018*x*x
            row.append(V((x*(.79+.29*t)+t*19,sign*dep,z)))
        loops.append(row)
    shell([[row[i] for row in loops] for i in range(len(edges))],lambda i,j:'fray' if j==5 else 'rag','Skirt' if sign<0 else 'Train')
    bone('Skirt' if sign<0 else 'Train',(0,sign*143,1108),(0,sign*197,482),P)


# Three overlapping defences on each shoulder. The inner edge rises toward the neck.
for s,suf in [(-1,'_R'),(1,'_L')]:
    sh,el,wr=joint(s)
    shoulder='Shoulder'+suf;up='UpperArm'+suf;fore='LowerArm'+suf;handbone='Hand'+suf
    barrel(sh,el,[(-.1,97,96),(.27,122,118),(.71,99,104),(.96,80,85)],up,[K,D,I])
    for j in range(3):
        z=1352+112*j+(11 if s==-1 else 0)
        x=356-28*j
        def dome(t,r,d,h,slant):
            return [V((s*(x+t+r*sin(a)), -18+d*(-cos(a))-19*(2-j),
                       z+h-slant*sin(a)+14*cos(3*a))) for a in [tau*i/12 for i in range(12)]]
        shell([dome(0,125,158,2,51),dome(0,146,178,11,44),dome(0,146,179,23,44),
               dome(-8,132,167,96,39),dome(-30,107,129,149,25),dome(-57,44,74,161,13)],
               lambda i,j:[K,L,I,I,I][i],shoulder)
        stud((s*(x-13),-183-19*(2-j),z+61),(s*.14,-1,.19),shoulder,17,.21*s)
        stud((s*(x+143),-45-19*(2-j),z+4),(s*.95,-.23,.27),shoulder,15,.47)
    # Reinforcement straps folded over the shoulder crowns, with deep anchors.
    def strap(track,wid,thick,c,weight):
        path=[V(r) for r in track];loops=[]
        for i,p in enumerate(path):
            tangent=(path[min(len(path)-1,i+1)]-path[max(0,i-1)]).normalized()
            n=tangent.cross(X).normalized()
            u=n.cross(tangent)
            loops.append([p+dv for dv in cub(u,n,wid,thick,.22)])
        shell(loops,c,weight)
    strap([(s*235,-181,1571),(s*229,-168,1668),(s*236,-101,1735),(s*259,-18,1757),
           (s*239,93,1728),(s*212,151,1644),(s*190,175,1559)],36,12,D,shoulder)
    stud((s*233,-181,1640),(s*.08,-1,.17),shoulder,18,-.2*s)
    stud((s*215,151,1644),(s*.07,1,.36),shoulder,16,.47)
    # Couters, tapering vambraces and overlapping cuff.
    ball(el,(114,102,109),D,fore,9)
    u=V((s*.78,-.63,0)).normalized();v=Z.cross(u)
    box(el+u*77,v,Z,93,86,38,lambda i,j:[D,I,I][i],fore,13,.52)
    stud(el+u*115,u,fore,17,.68)
    barrel(el,wr,[(.045,77,76),(.16,123,113),(.22,125,118),(.68,94,91),(.86,66,74),(1,58,65)],fore,[K,T,I,I,D],10)
    for i in [0,1]:
        t=.69+.17*i
        barrel(el,wr,[(t,102-i*8,105-i*8),(t+.033,99-i*8,104-i*8),(t+.17,78-i*8,86-i*8)],fore,[L,I])
    ball(wr,(72,70,72),K,handbone,8)
    # Gauntlets wrap around the actual sword axis. Knuckle row tilted with the hilt.
    origin=hand(s)
    def glove(x,y,z):return origin+s*x*Bv+y*F+z*A
    box(glove(60,4,0),Bv,F,39,68,70,D,handbone,11,.33)
    box(glove(73,-11,0),Bv,F,40,59,80,lambda i,j:[T,I,T][i],handbone,8,.35)
    stud(glove(81,-69,0),-F,handbone,14,.62)
    for j,finger in enumerate(['Index','Middle','Ring','Little']):
        t=(j-1.5)*35
        start=glove(72,-43,t);b=glove(25,-70,t);c=glove(-27,-58,t);d=glove(-57,-6,t)
        prev=handbone
        for num,(p,q) in enumerate([(start,b),(b,c),(c,d)]):
            name=finger+str(num+1)+suf
            bone(name,p,q,prev)
            u=(q-p).normalized()
            box((p+q)*.5,u,A,(q-p).length*.5+7,17,20-num,lambda i,j:[D,I,T][i],name,4,.16)
            prev=name
    for j,(a,b) in enumerate([((63,45,-36),(16,61,-42)),((16,61,-42),(-43,30,-32))]):
        name='Thumb'+str(j+1)+suf
        bone(name,glove(*a),glove(*b),handbone if j==0 else 'Thumb1'+suf)
        barrel(glove(*a),glove(*b),[(-.13,22,25),(.44,26,29),(1.24,21,24)],name,I,7)
    # Keep both the ridge and pin on the shin of the current side.
    shin='LowerLeg'+suf
    rim=[(s*x,y,z) for x,y,z in [(266,-151,476),(320,-121,416),(328,-78,212),(301,-86,165),(259,-75,213),(213,-119,413)]]
    disc(rim,(s*272,-174,394),I,shin,40,.78)
    stud((s*290,-90,201),(0,-1,-.12),shin,12,.64)
    # Articulated steel band below the elbow and a riveted leather belt on the upper arm.
    barrel(el,wr,[(.24,124,118),(.26,126,122),(.305,121,117)],fore,[L,D])
# Belt and two keepers across the lumbar plates.
stack([(0,14,1073,222,178),(0,14,1085,234,189),(0,14,1150,230,187),(0,14,1158,214,178)],lambda i,j:['edge','dark','edge'][i],P,14)
for s in (-1,1):
    box(V((s*93,189,1114)),V((.92,-.39*s,0)),Z,23,48,15,'hide',P,6)
    stud((s*98,200,1120),(s*.41,1,0),P,13,.06)
    stud((s*194,177,1462),(s*.61,1,.21),C,17,.5*s)
# A torn length of heavy forged chain with alternating open links.
def link(p,dir,width,turn,w=C):
    k=V(dir).normalized();u=k.cross(Y).normalized()
    u=Matrix.Rotation(turn,3,k)@u;v=k.cross(u)
    def path(t,r,h):
        return [V(p)+u*x*r+k*y*h+v*t for x,y in [(-.59,1),(.59,1),(1,.72),(1,-.72),(.59,-1),(-.59,-1),(-1,-.72),(-1,.72)]]
    shell([path(-12,width-4,51),path(-8,width,55),path(9,width,55),path(12,width-4,51),
           path(12,width-17,37),path(7,width-21,33),path(-8,width-21,33),path(-12,width-17,37)],
          lambda i,j:[L,'copper',U,'copper',L,D,L,'copper'][i],w,True)
box(V((-125,-176,1630)),X,Z,40,40,31,D,C,6)
stud((-125,-205,1630),-Y,C,23,.72)
for j in range(5):
    link((-123-28*j,-212-10*sin(j),1605-j*64),(-.45,-.03,-1),34,.2 if not j%2 else 1.66)
# Hilt. Single weapon pivot, raised binding, matching pyramidal rivets.
g='Greatsword'
def lathe(rows,c,n=10):
    shell([[sword(r*cos(a*tau/n),r*sin(a*tau/n),t) for a in range(n)] for t,r in rows],
          (lambda i,j:c[i]) if isinstance(c,list) else c,g)
lathe([(1200,37),(1290,39),(1320,34),(1813,34),(1840,41)],['copper',L,'hide','copper'])
for i in range(14):
    p=1330+i*35
    shell([[sword(r*cos(t),r*sin(t),p+z+16*cos(t+.43)) for t in (tau*j/10 for j in range(10))]
           for z,r in [(-17,32),(-11,37),(13,36),(17,32)]],lambda i,j:['dark','hide','edge'][i],g)
for z in [1316,1806]:
    lathe([(z-15,37),(z-11,43),(z+10,43),(z+14,38)],[L,'copper',U])
box(sword(0,0,1860),Bv,F,61,59,58,lambda i,j:[L,I,T][i],g,13,.32)
stud(sword(0,-58,1860),-F,g,20,.78)
box(sword(0,0,1247),Bv,A,174,49,46,lambda i,j:[L,'blade',L][i],g,8,.15)
for side in [-1,1]:
    for x in [-122,0,122]:
        stud(sword(x,side*46,1247),side*F,g,19,.07)


# Blade. Shared perimeter between the faces, bevels, hollow, chips and bores.
sections=[(0,89,44),(85,94,98),(164,96,98),(243,97,99),(322,98,100),(401,99,102),
          (471,99,102),(502,99,86),(518,100,103),(685,102,105),(703,95,105),
          (735,103,105),(1091,108,109),(1102,109,91),(1146,109,109),(1225,111,111)]
cache={}
def bv(side,j,i):
    key=side,j,i
    if key not in cache:
        h,l,r=sections[j]
        x=[-l,-l+23,-42,-23,-14,14,23,42,r-23,r][i]
        y=[3,18,22,22,13,13,22,22,18,3][i] if j>5 else [3,18,22,22,22,22,22,22,18,3][i]
        if not j:
            h= (A.x*x + abs(F.z*y)+.12)/A.z
        cache[key]=add(sword(x,side*y,h),g)
    return cache[key]
def closedstrip(a,b,c):
    for j in range(len(a)):face((a[j-1],a[j],b[j],b[j-1]),c)
for side in [-1,1]:
    for j in range(len(sections)-1):
        for i in range(9):
            if 1<=j<=3 and 2<=i<=6:continue
            co=T if i in (0,8) else 'hollow' if j>=5 and i==4 else D if j>=5 and i in (3,5) else 'blade'
            face((bv(side,j,i),bv(side,j,i+1),bv(side,j+1,i+1),bv(side,j+1,i)),co)
for i in [0,9]:
    for j in range(len(sections)-1):face((bv(-1,j,i),bv(-1,j+1,i),bv(1,j+1,i),bv(1,j,i)),L)
for j in [0,len(sections)-1]:
    for i in range(9):face((bv(-1,j,i),bv(1,j,i),bv(1,j,i+1),bv(-1,j,i+1)),T)
for j in range(1,4):
    z=(sections[j][0]+sections[j+1][0])*.5
    inner=[]
    for side in [-1,1]:
        outer=[bv(side,j,k) for k in range(2,8)]+[bv(side,j+1,k) for k in reversed(range(2,8))]
        rim=[math.radians(a) for a in [-136,-117,-99,-81,-63,-44,-22,0,22,44,63,81,99,117,136,158,180,202]]
        def circle(r,d):return [add(sword(r*cos(a),side*d,z+r*sin(a)),g) for a in rim]
        lip=circle(29,22);hole=circle(25,18)
        oi=[0,1,2,3,4,5,9,10,11,12,13,14]
        for k,r in enumerate(oi):
            t=oi[k+1] if k<11 else 18
            a,b=outer[k],outer[(k+1)%12]
            if t==r+1:face((a,b,lip[t],lip[r]),'blade')
            else:
                face((a,b,lip[r+2]),'blade')
                for i in range(r,r+4):face((a if i<r+2 else b,lip[i],lip[(i+1)%18]),'blade')
        closedstrip(lip,hole,L)
        inner.append(hole)
    closedstrip(*inner,'hollow')
exec((src/'finish.py').read_text())

