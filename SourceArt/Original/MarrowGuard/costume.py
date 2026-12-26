"""Marrow Guard — separate garment construction, fixed rest pose."""
# Folded scarf. Hem sweeps low on the character's right.
def collar(z,rx,ry,slope,drop,c):
    loops=[]
    for h,dr in [(-29,-18),(-21,0),(3,10),(24,3),(30,-10),(10,-31),(-12,-34)]:
        row=[]
        for i in range(18):
            t=tau*i/18
            f=sin(5*t+.002*z)*5
            row.append(((rx+dr+f)*sin(t),-27-(ry+dr+f)*cos(t),
                        z+h+slope*sin(t)+7*cos(3*t)+6*sin(4*t)-drop*max(0,cos(t+.43))**5))
        loops.append(row)
    shell(loops,lambda i,j:'fold' if i in (0,5,6) else c,C,True)
collar(1511,148,118,20,78,'patch')
collar(1537,141,117,-2,61,'scarf')
collar(1568,120,105,19,32,'patch')
collar(1588,103,92,9,20,'scarf')
bone('Mantle',(-74,64,1561),(-151,209,877),C)
bone('Tabard',(0,-80,1040),(-12,-148,570),P)
bone('RearTabard',(0,90,1040),(6,139,698),P)
# Thin, folded, torn banner in closed sections. Warp and weft follow the suspension.
def flag(rows,depth,ends,key,main,back=False):
    rings=[]
    for level,(x,y,z,half) in enumerate(rows):
        section=[]
        for i,h in enumerate(ends):
            t=i/(len(ends)-1)
            u=2*t-1
            q=-1 if back else 1
            section.append(V((x+half*u,y+q*(depth*u*u+sin(5*pi*t+level*.38)*10+cos(9*pi*t)*4),z+(h if level==len(rows)-1 else 0))))
        rings.append(section+[p+V((0,6*q,1)) for p in section[::-1]])
    shell(rings,lambda i,j:main if j<len(ends) else 'fold',key)
flag([(-74,64,1561,43),(-97,113,1450,61),(-99,134,1311,68),(-132,163,1162,71),(-161,192,991,60),
      (-151,209,877,68)],30,[49,26,74,5,-12,6,43,9,34,81,61,83],'Mantle','patch',True)
# Forged steel mantle with a rolled rim. Two articulated plates on right.
k='UpperArm_R'
for j in range(2):
    x=-211-j*22;z=1562-j*79
    layers=[(0,38,43),(-18,77,78),(-69,98,98),(-81,103,103),(-91,103,104),(-94,92,96),(-58,83,84),(-26,65,66),(-10,36,36)]
    rings=[]
    for h,rx,ry in layers:
        rings.append([(x+rx*sin(a),3-ry*cos(a),z+h+sin(a)*27+8*cos(4*a)) for a in [tau*i/12 for i in range(12)]])
    shell(rings,lambda i,l:['steel','iron','iron','brass','stud','dark','iron','iron','iron'][i],k)
    for i in [-2,-1,0,1]:
        a=tau*i/12
        ball((x+94*sin(a),3-94*cos(a),z-61+sin(a)*27+8*cos(4*a)),(7,7,7),'brass',k,6)
# Circular cloak clasp and inset lozenge.
def button(x,y,z,r,c,k):
    tube([(x,y+10,z,r*.84),(x,y,z,r),(x,y-6,z,r*.87)],c,k,10,(0,0,1))
button(-104,-124,1499,36,'brass',C)
button(-104,-132,1499,27,'dark',C)
disc([(-104,-144,1523),(-90,-144,1499),(-104,-144,1475),(-118,-144,1499)],(-104,-151,1499),'bright',C,9)
# Belt and lower drapery
flag([(0,-69,1094,106),(0,-119,966,112),(8,-135,827,126),(-16,-139,689,117),(-12,-148,570,121)],46,
     [72,45,91,16,-14,8,39,-40,-27,34,2,35,86,56,94],'Tabard','scarf')
flag([(0,90,1090,116),(5,141,959,156),(8,141,838,159),(6,139,698,150)],27,
     [66,15,51,9,-14,21,68,34,-8,34,67,26],'RearTabard','fold',True)
for i in range(3):
    stack([(0,16,1015+i*30,152,112),(0,16,1043+i*30,165,121),(0,16,1067+i*30,142,101)],'patch' if i!=1 else 'fold',P,16)
stack([(0,15,1024,176,132),(0,15,1031,180,136),(0,15,1091,179,133),(0,15,1098,174,128)],lambda i,j:'hide' if i==1 else 'edge',P,16)
for a in [-1.12,-.72,-.44,.44,.72,1.12]:
    button(175*sin(a),15-134*cos(a),1062,6,'stud',P)
disc([(-48,-127,1091),(42,-126,1091),(42,-126,1031),(-48,-127,1031)],(0,-129,1061),'dark',P,24,.82)
for x in [-42,42]:rod((x,-130,1025),(x,-130,1097),7,'brass',P,6)
for z in [1027,1095]:rod((-44,-130,z),(44,-130,z),7,'brass',P,6)
rod((-6,-137,1061),(46,-137,1061),5,'bright',P)
# Belt drop, punched tip and suspension ring
disc([(53,-122,1060),(91,-111,1060),(117,-122,886),(102,-129,855),(77,-133,882)],(88,-144,946),'hide',P,17,.88)
button(99,-136,889,8,'brass',P)
hoop(-V((129,102,-988)),39,6,'brass',P,-.42,14)
disc([(-151,-93,1098),(-122,-116,1099),(-106,-117,1013),(-132,-101,1006)],(-129,-115,1040),'edge',P,49,.82)
# Cross-wrapped boots and leather vambraces
for s in [-1,1]:
    side='_L' if s>0 else '_R'
    k='LowerArm'+side
    def bracer(t,r):return (s*(314-26*t),-83+82*t,933+230*t,r,r*.79)
    tube([bracer(.03,38),bracer(.26,41),bracer(.57,49),bracer(.64,45)],'dark',k,10)
    for j in range(4):
        t=.04+j*.15
        c='hide' if s<0 else ('linen' if j%2 else 'wrap')
        tube([bracer(t,41+t*15),bracer(t+.035,44+t*15),bracer(t+.17,43+t*15)],c,k,10)
    if s<0:
        for t in [.07,.57]:tube([bracer(t,47+t*15),bracer(t+.034,47+t*15)],'stud',k,10)
    k='LowerLeg'+side
    for j in range(4):
        z=119+j*28+(21 if s<0 else 0)
        rings=[]
        for h,r in [(-25,29),(-16,37),(14,39),(22,32)]:
            rings.append([(s*166+r*sin(a),7-(r-5)*cos(a),z+h+(-1)**j*18*sin(a)) for a in [tau*i/9 for i in range(9)]])
        shell(rings,'hide' if j%2==0 else 'edge',k)
