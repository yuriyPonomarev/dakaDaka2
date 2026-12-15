# Wrapped cowl: lower edges dip to one side over the sternum.
for i in range(3):
    folds=[]
    for dx,dz in [(-17,-9),(-7,-17),(3,-12),(6,-3),(4,7),(-1,15),(-13,12),(-20,4)]:
        row=[]
        for j in range(20):
            a=tau*j/20; k=cos(a);h=sin(a)
            ripple=sin(5*a+i*1.1)*3+sin(7*a+.075*dz)*2
            x=(84-10*i+dx+ripple)*h
            y=1249-(79-6*i+dx+ripple)*k
            z=160-14*i+dz+22*k+26*max(0,k)**7+8*h*(-1)**i+4*sin(4*a+i)+3*sin(7*a)
            row.append((x,y,z))
        folds.append(row)
    shell(folds,lambda k,j:'fold' if k in [0,6,7] else 'scarf',C,True)
# Folded scarf end draped down the back, torn lower edge.
hem=[283,264,312,301,346,322,386,425,379,365,301,323,285,250,265]
loops=[]
for t in [0,.16,.28,.45,.6,.77,.94,1]:
    row=[]
    for j,end in enumerate(hem):
        x=(j-7)*(5.6-2*t)+13+6*sin(5*t)
        z=141+t*(end-141)
        y=1315+30*sin(t*2.7)+sin(1.7*j+t*4)*6+14*t
        row.append(V((x,y,z)))
    loops.append(row+[p-V((0,5,0)) for p in row[::-1]])
shell(loops,lambda i,j:'fold' if j in [0,15] else 'scarf',C)
# Reinforced cross-body strap and belt
def strap(rows,w,width,depth):
    rings=[]
    for x,y,z,t in rows:
        rings.append([(x+a*width*cos(t),y+b*depth,z+a*width*sin(t)) for a,b in [(-1,-.55),(-.86,-1),(.86,-1),(1,-.55),(1,1),(-1,1)]])
    shell(rings,lambda i,j:'edge' if j in [1,3] else 'hide',w)
strap([(52,1204,186,.67),(34,1187,224,.66),(16,1192,247,.66),(-5,1203,273,.66),(-29,1219,301,.66),(-51,1231,329,.66),(-55,1238,351,.66)],[C,C,C,mix(S,C,.35),S,S,P],14,5)
strap([(50,1304,175,.69),(25,1316,223,.68),(-10,1315,264,.7),(-33,1304,297,.68),(-55,1290,345,.65)],[C,C,C,S,P],14,5)
def buckle(p,w,h,r,t,b):
    def point(dx,dz,dy=0):
        return (p[0]+dx*cos(t)-dz*sin(t),p[1]+dy,p[2]+dx*sin(t)+dz*cos(t))
    corners=[point(dx,dz) for dx,dz in [(-w,-h),(w,-h),(w,h),(-w,h)]]
    for i,pt in enumerate(corners):
        a,b1=V(pt),V(corners[i-1])
        rod(a.lerp(b1,-.06),a.lerp(b1,1.06),r,'brass',b)
    rod(point(-w,0,-r*.7),point(-2,0,-r*.7),r*.69,'bright',b)
buckle((33,1181,226),16,13,2.4,.65,C)
for i in range(4):
    ball((12-11*i,[1187,1193,1200,1208][i],251+14*i),(1.7,1.9,1.9),'dark',C if i<2 else S,6)
def belt():
    rings=[]
    for r,z in [(-5,339),(0,338),(3,341),(5,367),(3,371),(-6,370)]:
        row=oval(0,1263,z,73+r,58+r,20)
        for q in row:q.z+=.045*q.x+2*sin(q.x*.05)
        rings.append(row)
    shell(rings,lambda i,j:'edge' if i in (1,3) else 'hide',P,True)
belt()
buckle((4,1196,356),19,17,3.2,0,P)
for x in [-37,-24,-10,32,41]:
    y=1263-64*math.sqrt(1-(x/78)**2)
    ball((x,y,355),(2.6,2,2.7),'dark',P,7)
# Flap pouch with gusset and button, turned around the left hip.
def bag(x,y,z):
    return (77+.856*x-.517*y,1211+.517*x+.856*y,399+z-.14*x)
def box(origin,rx,ry,h,c,func=bag,w=P):
    shell([[func(origin[0]+a*(rx-d),origin[1]+b*(ry-d),origin[2]+z) for a,b in [(-.82,-1),(.82,-1),(1,-.7),(1,.7),(.82,1),(-.82,1),(-1,.7),(-1,-.7)]] for d,z in [(1.5,-h),(0,-h+3),(0,h-3),(2,h)]],c,w)
box((-4,19,-34),19,11,20,'dark')
box((0,0,0),31,17,39,'hide')
box((0,-7,-24),33,16,19,lambda i,j:['hide','edge','hide'][i] if j==2 else 'hide')
box((0,-22,-9),8,4,15,'edge')
ball(bag(0,-27,-9),(5,4,5),'brass',P,8)
for x in [-25,25]:
    for j in range(4):rod(bag(x,-17,j*8),bag(x,-17,j*8+4),.84,'edge',P,5)
# Ring through a leather loop; key bows set at alternating angles.
hoop((-66,1186,387),22,3.7,'brass',P,-.17)
strap([(-57,1232,341,0),(-60,1206,338,0),(-65,1183,347,0),(-66,1179,363,0),(-66,1187,374,0),(-66,1196,370,0),(-61,1207,356,0)],P,9,3.2)
ball((-65,1176,355),(3,1.8,3),'stud',P,7)
for i in range(2):
    x,y,z=(-76,1189,418) if not i else (-57,1185,419)
    t=.23 if not i else -.07
    hoop((x,y,z),13,3.6,'brass',P,1.08 if not i else -.72,12)
    def key(a,b,c):
        return (x+cos(t)*a-sin(t)*(c+12),y+b,z+sin(t)*a+cos(t)*(c+12))
    h=59 if not i else 70
    tube([(*key(0,0,c),r) for c,r in [(0,4),(5,5),(7,6),(10,6),(12,4.4),(h-5,4.4),(h-2,5.1),(h,4.2)]],lambda k,j:'bright' if k in [1,3,6] else 'brass',P,9)
    for start,length,r in [(8,6,9),(13,14,4),(12,7,5)]:
        dz=h-12 if length==6 else h-18 if length==14 else h-6
        shell([[key(a,b,dz+c) for a,b in [(start-length/2,-3),(start+length/2,-3),(start+length/2,3),(start-length/2,3)]] for c in (-r/2,r/2)],'brass',P)

