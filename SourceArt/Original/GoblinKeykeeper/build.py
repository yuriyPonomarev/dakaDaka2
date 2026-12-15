"""Goblin Keykeeper. Coordinates are landmarks in the front and profile panels."""
import bpy, bmesh, sys, random, math
from math import sin,cos,pi,tau
from mathutils import Vector as V, Matrix
from pathlib import Path
out=Path(__file__).resolve().parent
proof=out.parents[2]/'Logs/acceptance/goblin-keykeeper-1214'
proof.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
random.seed(207)
unit=1.28/728
def world(p): return V((p[0],p[1]-1260,755-p[2]))*unit
palette={'skin':'807e49','shadow':'655931','cheek':'95874d','crest':'a29957','rose':'945f43','ear':'81523a','pit':'372220','lip':'4a301d','ivory':'f6dfac','claw':'53432a','eye':'ffac23','black':'1b110d','spark':'fff0ae','scarf':'803527','fold':'66281f','hem':'b35234','cloth':'483329','patch':'5a4133','linen':'b59b78','wrap':'938064','hide':'583729','edge':'81543b','dark':'35221a','brass':'dba654','bright':'ecb963','stud':'a56628'}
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
bone(P,(0,1263,418),(0,1264,344))
bone(S,(0,1264,344),(0,1260,270),P)
bone(C,(0,1260,270),(0,1255,174),S)
bone(N,(0,1255,174),(0,1218,115),C)
bone(H,(0,1218,115),(0,1203,36),N)
# Cranium, temples, zygomatic arch and jaw. Half profiles from midline to nape.
sections=[
(27,[(0,1207),(5,1208),(8,1211),(9,1215),(7,1218),(4,1220),(0,1221)]),
(34,[(0,1185),(13,1187),(22,1196),(25,1210),(21,1226),(12,1233),(0,1235)]),
(49,[(0,1170),(22,1174),(35,1187),(43,1209),(38,1234),(23,1249),(0,1253)]),
(66,[(0,1162),(25,1165),(41,1174),(49,1202),(45,1230),(30,1248),(0,1255)]),
(81,[(0,1157),(17,1161),(39,1169),(48,1195),(48,1224),(31,1241),(0,1248)]),
(93,[(0,1159),(18,1168),(36,1175),(45,1190),(44,1213),(31,1234),(0,1241)]),
(103,[(0,1157),(17,1165),(37,1172),(43,1182),(39,1208),(26,1224),(0,1231)]),
(115,[(0,1152),(18,1157),(28,1167),(37,1183),(34,1203),(21,1217),(0,1225)]),
(127,[(0,1150),(16,1152),(27,1163),(34,1178),(31,1197),(21,1210),(0,1215)]),
(138,[(0,1156),(15,1157),(24,1165),(30,1179),(24,1196),(15,1201),(0,1204)]),
(149,[(0,1149),(12,1152),(19,1161),(22,1171),(18,1181),(12,1188),(0,1192)]),
(155,[(0,1153),(9,1155),(12,1160),(14,1165),(11,1172),(7,1176),(0,1177)])]
shell([[(x,y,z) for x,y in a]+[(-x,y,z) for x,y in a[-2:0:-1]] for z,a in sections],'skin',H)
stack([(0,1210,94,26,28),(0,1220,125,32,31),(0,1230,155,37,42),(0,1256,194,61,49)],'shadow',[H,N,N,C])
for f in (-1,1):
    def mask(path,q,c,depth=9,k=.65):
        disc([(f*x,y,z) for x,y,z in path],(q[0]*f,*q[1:]),c,H,depth,k)
    mask([(5,1160,87),(20,1160,77),(39,1170,81),(36,1170,96),(25,1165,103),(13,1160,101)],(23,1157,92),'shadow')
    mask([(10,1156,90),(34,1166,83),(31,1163,94),(22,1157,98),(14,1155,96)],(22,1150,91),'pit')
    mask([(13,1152,92),(30,1159,86),(27,1155,93),(21,1152,95),(16,1151,94)],(21,1149,91),'eye',5)
    ball((21*f,1150,91),(1.7,1.7,3.25),'black',H,7)
    ball((20*f,1148.5,89.7),(.85,.65,1),'spark',H,6)
    mask([(1,1156,79),(19,1160,72),(38,1168,63),(47,1175,77),(34,1163,84),(10,1149,94),(2,1150,91)],(13,1137,86),'skin',12,.62)
    mask([(13,1163,100),(30,1166,98),(43,1176,90),(43,1177,105),(34,1170,111),(26,1162,119)],(36,1159,103),'cheek')
    tube([(f*10,1155,105,1.8),(f*23,1157,115,2),(f*27,1161,124,.6)],'shadow',H,5)
    tube([(f*9,1154,104,2),(f*18,1152,109,3),(f*24,1157,115,1)],'cheek',H,6)
    # Concealed ear root, thin rolled rim, deep concha.
    rim=[(34,1192,80),(53,1197,67),(80,1211,57),(124,1239,36),(145,1250,31),(122,1244,48),(107,1234,70),(101,1229,83),(79,1210,104),(54,1196,117),(40,1195,112)]
    mid=V((66,1212,87))
    def earloop(t,d):
        return [(f*x,y+d,z) for x,y,z in [mid.lerp(V(p),t) for p in rim]]
    shell([earloop(.28,24),earloop(.74,16),earloop(1,0),earloop(.86,-6),earloop(.72,-3),earloop(.43,1),earloop(.23,6)],lambda i,j:['skin','skin','crest','skin','rose','ear'][i],H)
    tube([(43*f,1189,103,5),(54*f,1194,95,5),(62*f,1202,83,4),(86*f,1217,70,1)],'shadow',H,6)
    ball((f*8,1148,110),(6,7,5),'rose',H,8)
    ball((f*9,1142,112),(3.3,2,1.9),'pit',H,7)
    tube([(f*1,1149,130,1.7),(f*12,1151,130,2.1),(f*21,1156,128,1.8),(f*26,1161,124,.55)],'pit',H,6)
    tube([(f*17,1161,134,2.1),(f*17,1153,130,2.4),(f*18,1150,120,.35)],'ivory',H,6)
stack([(0,1155,87,4,4),(0,1153,95,6,9),(0,1147,104,9,13),(0,1143,112,10,12),(0,1139,120,6,8),(0,1135,130,1.5,2)],lambda i,j:'cheek' if i<2 else 'rose',H,8)
hoop((-66,1195,119),14,3.6,'brass',H,-.91)
# Torso and pelvis
stack([(0,1255,143,41,38),(0,1256,170,82,57),(0,1253,198,98,68),(0,1253,227,87,66),(0,1257,250,79,61),(0,1260,277,68,51),(0,1265,301,59,46),(0,1264,327,60,48),(0,1263,370,66,51)],'skin',[C]*5+[mix(C,S,.6),S,S,P],16)
stack([(0,1263,342,63,51),(0,1265,390,84,66),(0,1267,419,81,66),(0,1267,439,64,56),(0,1267,451,29,30)],'cloth',P,14)
for f,side in [(-1,'.R'),(1,'.L')]:
    def m(x,y,z,*r):return (x*f,y,z,*r)
    def flesh(points,ctr,col,b):
        disc([m(*t) for t in points],m(*ctr),col,b,14)
    flesh([(1,1190,205),(50,1205,191),(84,1225,213),(71,1214,235),(53,1204,245),(14,1189,244),(4,1188,236)],(39,1189,224),'skin',C)
    for i in range(3):
        z=252+28*i; y=[1197,1209,1216][i]
        flesh([(2,y+5,z),(25,y+9,z-4),(34,y+15,z+9),(23,y+11,z+21),(3,y+8,z+22)],(14,y+4,z+12),'skin',[C,S,S][i])
        flesh([(30,y+6,z+12),(68-i*6,y+27,z-15),(60-i*5,y+29,z+4),(34,y+9,z+25)],(45,y+15,z+7),'skin',[C,S,S][i])
    U='UpperArm'+side;L='Forearm'+side;D='Hand'+side;A='Clavicle'+side
    bone(A,m(17,1252,180),m(90,1255,198),C)
    bone(U,m(90,1255,198),m(139,1281,299),A)
    bone(L,m(139,1281,299),m(186,1247,401),U)
    bone(D,m(186,1247,401),m(196,1234,458),L)
    tube([m(72,1250,180,21,24),m(89,1254,194,31,34),m(100,1258,218,25,30),m(110,1263,241,20,25),m(121,1268,263,22,25),m(132,1278,287,17,18),m(139,1281,299,18,19),m(146,1276,315,24,24),m(155,1268,332,23,24),m(169,1258,355,17,20),m(186,1247,403,13,16)],'skin',[A,mix(A,U,.66),U,U,U,mix(U,L,.23),mix(U,L,.5),L,L,L,mix(L,D,.2)],10)
    tube([m(74,1256,174,12,17),m(91,1250,188,28,30),m(101,1250,204,30,31),m(109,1252,227,20,20),m(111,1254,238,8,11)],'skin',[A,mix(U,A,.4),U,U,U],9)
    tube([m(138,1262,293,8),m(148,1255,314,13),m(154,1254,328,9),m(166,1253,350,4)],'skin',[mix(U,L,.4),L,L,L],7)
    tube([m(155,1268,332,24.5,26),m(170,1256,363,21,22),m(186,1247,405,16.5,18)],'wrap',L,10)
    for i in range(7):
        a=i/6; x=157+29*a; y=1267-20*a; z=336+64*a; r=26-a*8+sin(i*4)*1.3
        axis=V(m(.46+.24*cos(i*2),-.28+.23*sin(i*3),1)).normalized()
        tube([(*(V(m(x,y,z))+axis*d),r+k) for d,k in ((-9,-1),(-7,1),(6,.3),(9,-1.7))],'linen' if i%3!=1 else 'wrap',L,10)
    # Metacarpals and splayed opposed thumb. Four flexed fingers with separate claws.
    stack([m(185,1247,391,13,14),m(187,1245,411,15,19),m(190,1239,433,16,27),m(195,1234,453,12,31),m(194,1234,461,9,24)],'skin',[L,D,D,D,D],10)
    for i in range(5):
        if i==4:
            path=[(181,1230,420,12),(165,1218,432,11),(153,1211,449,8),(153,1208,461,6),(156,1206,475,1)]
        else:
            y=1213+i*14; l=[0,7,2,-9][i]; x=[190,196,199,196][i]
            path=[(x,y,446,7),(x+3,y,460,8),(x+2,y-2,481+l*.5,6.8),(x-7,y-1,497+l,5.6),(x-15,y,502+l,5),(x-26,y+1,510+l,.7)]
        F=['Index','Middle','Ring','Little','Thumb'][i]+side;T='Tip'+F
        bone(F,m(*path[0][:3]),m(*path[2][:3]),D)
        bone(T,m(*path[2][:3]),m(*path[-1][:3]),F)
        tube([m(*r) for r in path[:-1]],'skin',[D,F,mix(F,T,.5)]+[T]*(len(path)-4),7)
        a,b=V(path[-2][:3]),V(path[-1][:3])
        tube([m(*a.lerp(b,k),r) for k,r in [(-.32,4),(.05,5),(.62,2.4),(1,.45)]],'claw',T,6)
    B='Thigh'+side;K='Shin'+side;F='Foot'+side
    bone(B,m(43,1265,407),m(88,1231,548),P)
    bone(K,m(88,1231,548),m(104,1291,697),B)
    bone(F,m(104,1291,697),m(122,1201,734),K)
    rows=[m(39,1263,385,38,48),m(47,1268,418,47,63),m(60,1265,449,49,60),m(69,1254,477,47,56),m(75,1247,500,49,56),m(79,1241,515,43,50),m(83,1238,524,49,56),m(86,1238,540,41,47),m(87,1239,550,42,45),m(89,1242,566,46,50)]
    loops=[oval(*r,14,.08*sin(i*2)) for i,r in enumerate(rows)]
    for i,ring in enumerate(loops):
        for j,p in enumerate(ring):
            p.z+=random.uniform(-7,7) if i<9 else (random.uniform(16,39) if j%2 else random.uniform(-6,13))
            if i>=4:p.x+=random.uniform(-3,3)
    loops.append([p.lerp(V(m(90,1243,535)),.09) for p in loops[-1]])
    loops.append(oval(*m(89,1240,521,36,39),14))
    shell(loops,lambda i,j:'dark' if i==10 else ('patch' if i==9 else 'cloth'),[mix(P,B,.25),mix(P,B,.68),B,B,B,B,B]+[mix(B,K,.5)]*5)
    stack([m(87,1238,532,29,33),m(89,1245,561,28,34),m(93,1262,591,29,37),m(98,1277,612,24,32),m(101,1287,642,17,22),m(105,1292,682,17,18),m(105,1291,713,23,25)],'skin',[mix(B,K,.4),mix(B,K,.7),K,K,K,K,F],10)
    for i in range(5):
        p=V(m(102+i*.7,1288+i,655+i*11))
        r=20+i*.9;axis=V((.28*f*cos(3*i),sin(2*i)*.31,1))
        tube([(*(p+axis*d),r+k,r+k+2) for d,k in [(-10,-2),(-8,1),(6,1),(9,-1)]],'wrap' if i%2 else 'linen',K,10)
    stack([m(105,1291,688,19,22),m(106,1286,708,23,32),m(113,1267,725,33,56),m(119,1259,737,40,65),m(119,1259,750,41,65),m(119,1259,755,38,62)],'skin',[mix(F,K,.45),F,F,F,F,F],12)
    for i in range(5):
        x=92+16.5*i; y=1190+2.35*i*i;r=11-i*1.05
        stack([m(x,y+21,729+1.6*i,r*.72,12),m(x,y+14,737+i,r,20),m(x,y+11,747,r,20),m(x,y+12,755,r*.88,16)],'skin',F,8)
        tube([m(x,y+6,740+i,6.4-i*.5),m(x,y-6,742+i,7-i*.5),m(x+1,y-12,747,5-i*.45),m(x+2,y-17,754,.9)],'claw',F,7,(1,0,0))

exec((out/'costume.py').read_text())
exec((out/'finish.py').read_text())
