"""Author flat-shaded funerary stonework, leaded lights and a suspended nave corona."""
from pathlib import Path
import math
import numpy as np
from BuildCast import VERTEX, STUDY, copy_meta
from PoseHands import write_mesh, unit

STONE=(141,133,116)
PALE=(179,165,136)
SLATE=(68,76,75)
BRONZE=(144,103,59)
IRON=(74,72,66)
WAX=(205,171,113)
EMBER=(255,162,64)
GLASS=(97,179,196)
vertices=[]

def face(points, colour, kind=0):
    points=np.asarray(points,dtype=float)
    for i in range(1,len(points)-1):
        a,b,c=points[[0,i,i+1]]
        cross=np.cross(b-a,c-a)
        if np.linalg.norm(cross)<1e-9:
            continue
        normal=unit(cross)
        for point in (a,c,b):
            vertices.append((point,normal,(*colour,round(kind*25.5)),(0,0)))

def shell(rings, colour, kind=0):
    rings=np.asarray(rings)
    # All rings run counterclockwise as seen from the far end of their axis.
    face(rings[0][::-1],colour,kind)
    for lo,hi in zip(rings,rings[1:]):
        for i in range(len(lo)):
            j=(i+1)%len(lo)
            face([lo[i],lo[j],hi[j],hi[i]],colour,kind)
    face(rings[-1],colour,kind)

def spindle(a,b,profile,col,kind=2,sides=8):
    a,b=np.array(a),np.array(b)
    d=unit(b-a)
    right=unit(np.cross(d,[0,0,1] if abs(d[2])<.9 else [0,1,0]))
    up=np.cross(d,right)
    ring=[right*math.cos(i*math.tau/sides)+up*math.sin(i*math.tau/sides) for i in range(sides)]
    shell([[a+t*(b-a)+r*v for v in ring] for t,r in profile],col,kind)

def rod(a,b,r,col=IRON,kind=2,sides=6):
    spindle(a,b,[(0,r),(1,r)],col,kind,sides)

class Wall:
    """Coordinates across, above and out from a wall."""
    def __init__(self,origin,normal):
        self.o=np.array(origin)
        self.n=np.array(normal)
        self.u=np.cross([0,1,0],self.n)
    def p(self,x,y,z):
        return self.o+x*self.u+np.array([0,y,0])+z*self.n
    def relief(self,polygon,back,front,col,kind=0):
        shell([[self.p(x,y,z) for x,y in polygon] for z in (back,front)],col,kind)
    def slab(self,x,y,w,h,back,front,col,kind=0):
        a,b=w/2,h/2
        self.relief([(x-a,y-b),(x+a,y-b),(x+a,y+b),(x-a,y+b)],back,front,col,kind)
    def bar(self,p,q,d,r,colour=IRON):
        rod(self.p(*p,d),self.p(*q,d),r,colour)
    def disk(self,x,y,r,z0,z1,col,kind=2,sides=12):
        spindle(self.p(x,y,z0),self.p(x,y,z1),[(0,r*.93),(.28,r),(1,r*.91)],col,kind,sides)

def lancet(w,rise):
    return [(-w,0),(w,0),(w,rise*.62),(.74*w,rise*.83),(0,rise),(-.74*w,rise*.83),(-w,rise*.62)]

def window(w):
    # A recessed panel with solid cut-stone voussoirs and a leaded, self-lit inset.
    outer=np.array(lancet(.64,1.68)); inner=np.array(lancet(.48,1.46))+[0,.09]
    w.relief(outer,-.065,.045,SLATE)
    w.relief(inner,.045,.062,GLASS,7)
    for i in range(len(outer)):
        j=(i+1)%len(outer)
        w.relief([outer[i],outer[j],inner[j],inner[i]],.045,.17,PALE if i%2 else STONE)
    for x,top in [(-.23,1.35),(0,1.52),(.23,1.35)]:
        w.bar((x,.1),(x,top),.093,.022)
    for y,x in [(.48,.47),(.98,.47),(1.23,.32)]:
        w.bar((-x,y),(x,y),.094,.018)
    for x in [-.23,.23]:
        w.bar((0,.48),(x,.76),.09,.012,BRONZE)
        w.bar((x,.76),(0,.98),.09,.012,BRONZE)
    w.slab(0,-.055,1.48,.105,-.065,.25,PALE)

def memorial(w):
    # Three successively recessed faces, a compass rose and a band of incised marks.
    outline=[(-.58,-.84),(.58,-.84),(.68,-.69),(.68,.46),(.50,.72),(0,1.02),(-.50,.72),(-.68,.46),(-.68,-.69)]
    for scale,b,f,col in [(1,-.075,.105,STONE),(.88,.105,.142,PALE),(.79,.142,.17,SLATE)]:
        w.relief(np.array(outline)*scale,b,f,col)
    w.disk(0,.23,.355,.17,.204,BRONZE)
    w.disk(0,.23,.302,.204,.223,SLATE,0)
    for i in range(8):
        ang=math.pi*i/4
        d=np.array([math.cos(ang),math.sin(ang)]);cross=np.array([-d[1],d[0]])
        o=np.array([0,.23])
        tip=o+d*(.38 if i%2==0 else .265)
        l=o+d*.09+cross*.049; r=o+d*.09-cross*.049
        face([w.p(*tip,.245),w.p(*l,.236),w.p(*o,.284)],PALE,2)
        face([w.p(*tip,.245),w.p(*o,.284),w.p(*r,.236)],BRONZE,2)
    w.disk(0,.23,.07,.222,.291,BRONZE)
    for j in range(3):
        for i in range(7-j):
            x=(i-(6-j)/2)*.086;y=-.265-.084*j
            w.slab(x,y,.050 if i%3 else .031,.016,.169,.182,PALE)
    w.slab(0,-.86,1.46,.115,-.07,.22,PALE)

def corona():
    x,y,z=-1.20,2.96,5.72
    center=np.array([x,y,z])
    anchor=np.array([x,4.57,z])
    spindle(anchor-[0,.21,0],anchor+[0,.035,0],[(0,.07),(.18,.10),(.4,.055),(.76,.055),(1,.16)],BRONZE)
    hub=anchor-[0,.25,0]
    for j in range(12):
        a,b=j*math.tau/12,(j+1)*math.tau/12
        d=np.array([math.cos(a),0,math.sin(a)])
        p=center+.77*d
        q=center+.77*np.array([math.cos(b),0,math.sin(b)])
        # Ring bands, narrow gilded rims and raised bosses.
        for dy,r,col in [(0,.049,IRON),(-.053,.024,BRONZE),(.052,.023,BRONZE)]:
            rod(p+[0,dy,0],q+[0,dy,0],r,col)
        if j%2==0:
            candle=p+[0,.15,0]
            spindle(p,candle,[(0,.043),(.62,.052),(.85,.096),(1,.102)],BRONZE)
            h=.16+.037*(j%3)
            spindle(candle,candle+[0,h,0],[(0,.054),(.83,.049),(1,.045)],WAX,3)
            spindle(candle+[0,h,0],candle+[.012,h+.105,0],[(0,.023),(.34,.038),(1,.002)],EMBER,4,5)
        if j%4==0:
            # The chains terminate in the bosses and share a ceiling hook.
            rod(p,hub,.016)
            for k in range(1,8):
                mid=p+(hub-p)*k/8
                spindle(mid-[0,.027,0],mid+[0,.027,0],[(0,.014),(.5,.03),(1,.014)],BRONZE)
        spindle(p-.045*d,p+.055*d,[(0,.057),(.65,.057),(1,.028)],BRONZE)
    spindle(hub,hub+[0,.081,0],[(0,.06),(.5,.085),(1,.048)],BRONZE)

def floor_seal(x,z,r):
    # Lie flat on uneven flagstones. The shallow stone bed masks underlying seams.
    def plate(points,lo,hi,colour,kind):
        rings=[[np.array([x+u,h,z-v]) for u,v in points] for h in (lo,hi)]
        shell(rings,colour,kind)
    circle=[np.array([math.cos(i*math.tau/16),math.sin(i*math.tau/16)]) for i in range(16)]
    plate([v*r for v in circle],-.011,.019,SLATE,0)
    for i,a in enumerate(circle):
        b=circle[(i+1)%16]
        plate([a*r,b*r,b*r*.89,a*r*.89],.019,.026,STONE if i%2 else PALE,0)
    for i in range(8):
        d=circle[i*2]; perp=np.array([-d[1],d[0]])
        length=r*(.78 if i%2==0 else .52)
        plate([d*length,d*.12*r+perp*.052*r,d*.12*r-perp*.052*r],.019,.0235,BRONZE,2)
    plate([v*r*.12 for v in circle],.019,.03,PALE,0)

def urn_shelf(w):
    # Engaged corbels support a shelf of three small faceted ossuary vessels.
    for x in [-.61,.61]:
        w.slab(x,-.14,.16,.26,-.07,.16,STONE)
        w.slab(x,-.045,.23,.10,-.07,.32,PALE)
    w.slab(0,.036,1.72,.074,-.075,.36,STONE)
    for i,(x,r,h) in enumerate([(-.49,.15,.42),(.02,.20,.56),(.52,.13,.34)]):
        base=w.p(x,.073,.14)
        spindle(base,base+[0,h,0],[(0,r*.52),(.10,r*.62),(.16,r*.52),
                (.48,r),(.66,r*.93),(.81,r*.55),(.90,r*.60),(1,r*.25)],
                [(132,93,65),(130,122,102),(104,110,92)][i],0,8)
        spindle(base+[0,.83*h,0],base+[0,.91*h,0],[(0,r*.58),(.46,r*.65),(1,r*.60)],BRONZE)
        spindle(base+[0,h,0],base+[0,h+.068,0],[(0,.019),(.6,.034),(1,.010)],BRONZE)

def build():
    vertices.clear()
    # Study wall coordinates account for the authored roughness of the ashlar.
    memorial(Wall((-.53,2.0,10.12),(0,0,-1)))
    for x,z,n in [(5.05,3.02,(-1,0,0)),(-5.05,6.45,(1,0,0))]:
        memorial(Wall((x,1.66,z),n))
    window(Wall((5.045,1.94,6.60),(-1,0,0)))
    window(Wall((2.20,2.02,16.44),(0,0,-1)))
    floor_seal(-.99,2.78,.84)
    floor_seal(-.99,6.62,.63)
    urn_shelf(Wall((4.99,1.18,7.87),(-1,0,0)))
    corona()
    mesh=STUDY/'Geometry/16_Nave_reliefs_and_corona.asset'
    template=STUDY/'Geometry/14_Iron_arming_sword.asset'
    mesh.write_text(template.read_text().replace('m_Name: '+template.stem,'m_Name: '+mesh.stem),encoding='utf8')
    write_mesh(mesh,np.array(vertices,dtype=VERTEX))
    if not Path(str(mesh)+'.meta').exists():
        copy_meta(Path(str(template)+'.meta'),Path(str(mesh)+'.meta'))

if __name__=='__main__':
    build()
