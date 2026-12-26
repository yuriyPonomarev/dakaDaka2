"""Fighter mesh builder. Sections in metres, closed solids and layered hems."""
from math import sin,cos,pi
from mathutils import Vector as V
import bpy
import json
from skeleton import SRC,basis
X,Y,Z=V((1,0,0)),V((0,1,0)),V((0,0,1))
steel,trim,iron,brass,belt,hide,wool,pad,mail,green,oak,edge,red,linen,skin=range(15)
def material():
    m=bpy.data.materials.new('Fighter')
    m.use_nodes=True
    nodes=m.node_tree.nodes
    link=m.node_tree.links.new
    shader=nodes.get('Principled BSDF')
    shader.location=(120,200)
    for i,k in enumerate(['BaseColor','Normal','ORM']):
        t=nodes.new('ShaderNodeTexImage')
        t.location=(-740,400-325*i)
        t.image=bpy.data.images.load(str(SRC/'Textures'/('Fighter_'+k+'.png')))
        if i:t.image.colorspace_settings.name='Non-Color'
        t.image.pack()
        if not i:link(t.outputs[0],shader.inputs['Base Color'])
        elif i==1:
            n=nodes.new('ShaderNodeNormalMap')
            n.location=(-285,40)
            link(t.outputs[0],n.inputs['Color']);link(n.outputs[0],shader.inputs['Normal'])
        else:
            n=nodes.new('ShaderNodeSeparateColor')
            n.location=(-285,-190)
            link(t.outputs[0],n.inputs[0]);link(n.outputs[1],shader.inputs['Roughness']);link(n.outputs[2],shader.inputs['Metallic'])
    return m

class Mesh:
    def __init__(self,name):
        self.name=name;self.v=[];self.f=[];self.uv=[];self.w=[];self.sm=[]
    def vert(self,p,w):
        self.v.append(tuple(p));self.w.append({w:1} if isinstance(w,str) else w);return len(self.v)-1
    def face(self,ids,kind,coords=None,smooth=False):
        self.f.append(tuple(ids));self.sm.append(smooth)
        if coords is None: coords=[(.5+.48*cos(2*pi*j/len(ids)),.5+.48*sin(2*pi*j/len(ids))) for j in range(len(ids))]
        self.uv.extend([((kind%4+.03+.94*u)/4,(kind//4+.03+.94*v)/4) for u,v in coords])
    def rings(self,rows,k,n=12,soft=False,cap=True):
        # rows are (centre, axisU, axisV, weights, optional shape function)
        # basis must form a right handed frame along the chain
        loops=[]
        for row in rows:
            c,u,v,w=row[:4]
            pts=[]
            for j in range(n):
                t=2*pi*j/n
                p=c+u*cos(t)+v*sin(t)
                if len(row)>4:p=row[4](p,t)
                pts.append(self.vert(p,w))
            loops.append(pts)
        for i,(l,r) in enumerate(zip(loops,loops[1:])):
            for j in range(n):
                q=(j+1)%n
                a,b=j/n,(j+1)/n
                e,f=i/(len(rows)-1),(i+1)/(len(rows)-1)
                self.face([l[j],l[q],r[q],r[j]],k[i] if isinstance(k,list) else k,[(a,e),(b,e),(b,f),(a,f)],soft)
        if cap:
            self.face(loops[0][::-1],k[0] if isinstance(k,list) else k)
            self.face(loops[-1],k[-1] if isinstance(k,list) else k)
    def lathe(self,rows,k,w,n=12,soft=False,shape=None):
        def row(r):
            z,a,b=r[:3]
            c=V((r[4] if len(r)>4 else 0,r[3] if len(r)>3 else 0,z))
            return (c,X*a,Y*b,r[5] if len(r)>5 else w)+((shape,) if shape else ())
        self.rings([row(r) for r in rows],k,n,soft)
    def tube(self,a,b,r,k,w,n=8,ref=Y,profile=None,soft=False):
        a,b=V(a),V(b);d=(b-a).normalized()
        if abs(ref.dot(d))>.985:ref=X if abs(d.x)<.8 else Z
        u=ref.cross(d).normalized();v=d.cross(u)
        rows=[]
        for row in (profile or [(0,r,r),(1,r,r)]):
            t,ra,rb=row[:3]
            rows.append((a.lerp(b,t),u*ra,v*rb,row[3] if len(row)>3 else w))
        self.rings(rows,k,n,soft)
    def box(self,c,u,v,h,k,w):
        if u.cross(v).dot(h)<0:u=-u
        pts=[self.vert(c+u*i+v*j+h*l,w) for l in (-1,1) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]]
        for face in [(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)]:
            self.face([pts[j] for j in face],k,[(0,0),(1,0),(1,1),(0,1)])
    def stud(self,p,d,r,w,k=brass):
        self.tube(p-d*.003,p+d*.005,r,k,w,6,profile=[(0,r,r),(1,r*.69,r*.69)])
    def emit(self,arm,mat):
        me=bpy.data.meshes.new(self.name)
        me.from_pydata(self.v,[],self.f)
        me.update()
        assert len(me.loops)==len(self.uv)
        uv=me.uv_layers.new(name='UVMap')
        uv.data.foreach_set('uv',[x for p in self.uv for x in p])
        me.polygons.foreach_set('use_smooth',self.sm)
        obj=bpy.data.objects.new(self.name,me)
        bpy.context.collection.objects.link(obj)
        me.materials.append(mat);obj.parent=arm
        obj.modifiers.new('Skin','ARMATURE').object=arm
        for i,weights in enumerate(self.w):
            for name,value in weights.items():
                assert name in arm.data.bones,name
                vg=obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)
                vg.add([i],value,'REPLACE')
        if self.name=='Portrait':
            import bmesh
            bm=bmesh.new();bm.from_mesh(me)
            bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
            bm.to_mesh(me);bm.free();me.update()
        if self.name.startswith('Body_'):
            obj.hide_render=True;obj.hide_set(True)
        return obj

def portrait(m):
    p=json.loads((SRC/'Portrait.json').read_text())
    for x,y,z in p['v']:
        fade=max(0,min(1,(1.59-z)/.036))
        m.vert((x*(1-.5*fade),(y-.021)*(1-.55*fade),z-.012),'head' if z>1.61 else 'neck_02')
    for t,k in zip(p['t'],p['k']):
        m.f.append(t);m.sm.append(False)
        m.uv.extend([(.75+((k%32)*16+u)/2048,.75+((k//32)*16+v)/2048) for u,v in ((4,4),(12,4),(8,12))])
    m.lathe([(1.473,.081,.072),(1.54,.072,.076,.002,0,'neck_01'),(1.605,.073,.077,.008,0,'neck_02'),(1.635,.075,.076,.01,0,'head')],skin,'spine_05',14,True)

def sallet(m):
    # The lower rim rises above the eyes and breaks into a long rear flange.
    w='head'
    def sweep(p,a):
        f=max(0,min(1,(1.86-p.z)/.123))
        p.z+=f*(.041*sin(a)-.018*cos(a)**2)
        p.y-=max(0,-sin(a))**4*f*.034
        return p
    m.lathe([(1.711,.115,.160,-.002),(1.718,.122,.167,-.002),(1.726,.120,.164,-.002),(1.739,.115,.151),(1.763,.111,.14),(1.789,.107,.13),(1.824,.092,.116),(1.856,.063,.078),(1.869,.023,.04)],
            [iron,trim,iron,steel,steel,steel,steel,steel],w,24,True,sweep)
    for j in range(16):
        a=j*pi/8
        m.stud(sweep(V((.118*cos(a),.156*sin(a),1.734)),a),V((cos(a),sin(a),0)),.005,w)
    # median raised comb
    spine=[(.148,1.77),(.121,1.818),(.074,1.86),(.01,1.873),(-.066,1.863),(-.12,1.816),(-.161,1.735),(-.195,1.689)]
    for (a,b),(c,d) in zip(spine,spine[1:]):
        m.tube((0,a,b),(0,c,d),.006,trim,w,6)
    for s in (-1,1):
        m.tube((s*.062,.052,1.552),(s*.108,.004,1.726),.008,belt,w,6,profile=[(0,.006,.012),(1,.007,.015)])
        m.tube((s*.097,.012,1.661),(s*.107,.003,1.725),.02,iron,w,8,profile=[(0,.007,.021),(1,.01,.036)])
        m.stud(V((s*.116,.009,1.713)),X*s,.012,w)

def trunk(m,armor):
    a='spine_03';b='spine_05';p='pelvis'
    m.lathe([(.905,.194,.132,.0,0,p),(.957,.178,.129,0,0,p),(1.05,.155,.115,0,0,'spine_01'),(1.13,.15,.113,0,0,'spine_02'),(1.235,.163,.117),(1.36,.196,.134,.01),(1.424,.206,.124,0,0,b),(1.478,.194,.102,0,0,b),(1.518,.109,.084,0,0,b)],pad if armor else wool,a,16,True)
    if not armor:
        m.lathe([(1.486,.122,.103),(1.528,.093,.092),(1.552,.083,.086)], [wool,belt],b,16)
        m.lathe([(.958,.195,.149),(.994,.188,.144),(1.043,.164,.126)],wool,p,16)
        return
    m.lathe([(1.423,.187,.134),(1.475,.164,.125),(1.512,.125,.11),(1.544,.097,.097),(1.555,.094,.093)],mail,b,18)
    m.lathe([(1.541,.099,.098),(1.554,.1,.097),(1.562,.09,.087)], [belt,brass],b,16)
    def keel(q,t):
        q.y+=.023*max(0,sin(t))**10
        q.z-=.036*max(0,sin(t))**4*max(0,(q.z-1.36)/.12)
        return q
    m.lathe([(1.13,.154,.122),(1.149,.162,.13),(1.196,.168,.135),(1.264,.185,.146),(1.336,.204,.161),(1.396,.207,.158),(1.442,.184,.146),(1.485,.147,.122),(1.493,.142,.118)], [trim,iron,steel,steel,steel,steel,steel,trim],a,20,True,keel)
    # Sliding fauld, stepped above skirt
    for z,rx,ry in [(1.037,.19,.15),(1.081,.176,.143),(1.125,.168,.139)]:
        m.lathe([(z,rx,ry),(z+.007,rx+.002,ry+.002),(z+.054,rx-.011,ry-.008)], [trim,iron],'spine_01',16)
    def hem(q,t):
        q.z+=max(0,(1.025-q.z)/.19)*(.095*abs(sin(t))**16+.016*cos(t*6))
        return q
    skirt=len(m.v)
    m.lathe([(.807,.225,.182),(.829,.221,.178),(.906,.219,.165),(1.025,.18,.137)], [iron,mail,mail],p,24,False,hem)
    m.lathe([(.86,.228,.186),(.871,.226,.183),(1.023,.18,.14)], [belt,pad],p,24,False,hem)
    # Let the hem rise with the near thigh, fading back to the pelvis at the waistband.
    for i in range(skirt,len(m.v)):
        x,y,z=m.v[i]
        follow=max(0,min(.91,(1.014-z)*5.7))*min(1,abs(x)/.07)
        if follow>.001:m.w[i]={'pelvis':1-follow,'thigh_r' if x>0 else 'thigh_l':follow}
    # Diagonal leather baldric shaped to the convex breast.
    strap=[(-.132,1.486,.078),(-.112,1.447,.122),(-.076,1.405,.167),(-.036,1.36,.186),(.006,1.315,.191),(.055,1.263,.162),(.112,1.204,.114),(.147,1.156,.069),(.169,1.104,.012)]
    for (x,z,y),(u,h,v) in zip(strap,strap[1:]):
        d=V((u-x,v-y,h-z))
        m.box(V((x,y,z))+d/2,X*.013+Z*.012,Y*.006,d*.56,belt,a)
    for j in (2,4,6):
        x,z,y=strap[j];m.stud(V((x,y+.008,z)),Y,.005,a)
    for s in (-1,1):
        m.box(V((-.048,.188,1.376))+s*(X+Z)*.016,(X-Z)*.021,Y*.005,(X+Z)*.003,brass,a)
        m.box(V((-.048,.188,1.376))+s*(X-Z)*.02,(X+Z)*.016,Y*.005,(X-Z)*.003,brass,a)
        for z,y in [(1.235,.101),(1.337,.126),(1.403,.12)]:
            m.stud(V((s*.134,y,z)),Y,.006,a)
        # small overlapping spaulders
        sh=V((s*.184,0,1.465));el=V((s*.35,0,1.244))
        w='upperarm'+('_r' if s>0 else '_l')
        for h in (.28,.15):
            m.tube(sh,el,0,[iron,steel,trim],w,12,profile=[(h,.094,.099),(h+.07,.096,.102),(h+.156,.095,.102),(h+.179,.097,.105)])
        m.lathe([(1.436,.106,.133,0,s*.207),(1.445,.113,.138,0,s*.207),(1.476,.112,.138,0,s*.205),(1.526,.09,.103,0,s*.195),(1.558,.051,.069,0,s*.177),(1.565,.021,.036,0,s*.159)], [trim,iron,steel,steel,iron], 'clavicle'+w[-2:],16,True)
        for j in (-1,0,1):m.stud(V((s*(.207+j*.052),.137-.015*abs(j),1.458)),Y,.006,'clavicle'+w[-2:])
        if s<0:
            for j in range(5):m.tube((-.238-.01*j,.127-.005*j,1.479),(-.244-.01*j,.124-.005*j,1.49),.0025,linen,'clavicle_l',4)

def sleeves(m,s,k,armor):
    sh=V((s*.184,0,1.465));el=V((s*.35,0,1.244));w,d,n,y,h=basis(s)
    u,f='upperarm'+k,'lowerarm'+k
    half={u:.52,f:.48}
    m.tube(sh,el,0,pad if armor else wool,u,12,profile=[(-.1,.059,.069),(0,.08,.08),(.24,.082,.084),(.59,.066,.071),(.87,.057,.063),(.99,.058,.06,half),(1.09,.052,.054,half)],soft=True)
    m.tube(el,w,0,mail if armor else skin,f,12,profile=[(-.1,.053,.052,half),(0,.058,.062,half),(.16,.061,.061),(.39,.057,.055),(.68,.045,.045),(.91,.033,.036),(1.085,.032,.03)],soft=True)
    if armor:
        m.tube(sh,el,0,[belt,mail,trim],u,12,profile=[(.48,.077,.081),(.52,.079,.081),(.77,.068,.071),(.8,.068,.071)])
        m.tube(el,w,0,[trim,iron,belt,steel,belt,trim],f,12,profile=[(.08,.069,.069),(.12,.071,.071),(.2,.07,.07),(.26,.069,.069),(.64,.054,.054),(.7,.053,.053),(.74,.052,.052)])

def fist(m,arm,s,k,armor):
    w,d,n,y,h=basis(s);bone='hand'+k
    c=hide if armor else skin
    m.tube(w-d*.018,w+d*.094,0,c,bone,10,profile=[(0,.028,.034),(.42,.03,.044),(1,.024,.044)],soft=True)
    for j,f in enumerate(['thumb','index','middle','ring','pinky']):
        for i in range(1,4):
            t=f+'_0'+str(i)+k;b=arm.data.bones[t]
            a,z=b.head_local,b.tail_local
            r=(.013 if j==0 else .011)*(.89 if j==4 else 1)
            m.tube(a.lerp(z,-.1),a.lerp(z,1.1),r,iron if armor and i==1 else c,t,6)
    if armor:
        m.tube(w-d*.085,w+d*.033,0,[trim,iron,steel,trim],'lowerarm'+k,10,profile=[(0,.061,.061),(.07,.063,.063),(.58,.048,.045),(.91,.042,.044),(1,.042,.044)])
        m.box(w+d*.06+n*.025-y*.006,n*.006,d*.043,y*.048,steel,bone)
        for j in range(4):m.stud(w+d*.092+n*.03+y*(j*.022-.044),n,.005,bone)

def pants(m,s,k,armor):
    a=V((s*.091,0,.948));b=V((s*.118,.022,.523));c=V((s*.145,0,.123))
    u,f='thigh'+k,'calf'+k
    mix={u:.52,f:.48}
    m.tube(a,b,0,wool if armor else pad,u,12,profile=[(-.11,.092,.102,{u:.6,'pelvis':.4}),(.17,.101,.112),(.52,.087,.093),(.82,.064,.071),(.95,.063,.067),(1.05,.062,.063,mix)],soft=True)
    m.tube(b,c,0,wool if armor else skin,f,12,profile=[(-.09,.058,.067,mix),(.01,.062,.069,mix),(.16,.06,.066),(.36,.059,.067),(.69,.045,.047),(1.14,.033,.039)],soft=True)
    if armor:
        m.tube(a,b,0,[belt,iron,steel,trim],u,12,profile=[(.345,.101,.111),(.4,.1,.108),(.45,.095,.105),(.76,.077,.081),(.79,.079,.084)])
        m.tube(b,c,0,[trim,iron,steel,belt,steel,iron],f,12,profile=[(.094,.074,.08),(.127,.075,.08),(.19,.071,.078),(.432,.068,.076),(.49,.068,.076),(.767,.059,.067),(.803,.06,.069)])
        m.tube(b+Y*.036,b+Y*.105,0,[iron,steel,steel],f,10,ref=Z,profile=[(0,.074,.091),(.48,.079,.089),(.84,.052,.059),(1,.019,.016)])
        m.stud(b+X*(s*.074)+Y*.065,X*s,.009,f)
        for side in (-1,1):
            m.tube(a.lerp(b,.43)+Y*.095+X*(side*.036),a.lerp(b,.78)+Y*.074+X*(side*.026),.003,trim,u,5)
        for t in [.18,.47,.74]:
            m.stud(b.lerp(c,t)+X*(s*(.074-.02*t)),X*s,.006,f)
        m.tube(b.lerp(c,.22)+Y*.08,b.lerp(c,.77)+Y*.067,.005,trim,f,6)
def shoe(m,s,k,armor):
    b='foot'+k;t='ball'+k;x=.145*s
    c=belt if armor else skin
    m.lathe([(0,.055,.137,.057,x),(.016,.061,.143,.057,x),(.031,.062,.142,.057,x),(.054,.06,.139,.054,x),(.076,.056,.117,.037,x),(.101,.052,.087,.014,x),(.146,.047,.061,0,x),(.176,.046 if armor else .035,.054 if armor else .042,0,x)], [iron,hide,c,c,c,c,c] if armor else skin,b,14,True)
    for i,(a,y,z) in enumerate(m.v):
        if a*s>.05 and y>.117 and z<.096:m.w[i]={t:1}
    if armor:
        m.lathe([(.125,.053,.064,0,x),(.164,.052,.059,0,x),(.211,.055,.057,0,x),(.232,.058,.059,0,x)], [hide,belt,hide],'calf'+k,12)
        m.tube((x,.128,.045),(x,.206,.038),0,[trim,iron],t,10,ref=Z,profile=[(0,.054,.04),(.16,.055,.04),(1,.035,.021)])
        for i in (0,1,2):m.box(V((x,.087-.017*i,.093+.008*i)),X*.029,Y*.005,Z*.005,hide,b)

def loadout(sword,shield,kit):
    _,d,n,y,h=basis(1)
    w='hand_r'
    sword.tube(h-y*.082,h+y*.075,.016,belt,w,10)
    for j in range(6):
        p=h-y*.072+y*.024*j
        sword.tube(p,p+y*.005,.0166,hide,w,8)
    sword.tube(h-y*.113,h-y*.073,0,[brass,iron,brass],w,8,profile=[(0,.016,.018),(.32,.027,.026),(.72,.027,.026),(1,.016,.015)])
    sword.tube(h-n*.122+y*.073,h+n*.122+y*.073,0,[brass,iron,trim,iron,brass],w,8,profile=[(0,.014,.014),(.08,.013,.012),(.38,.01,.01),(.62,.016,.016),(.92,.013,.012),(1,.014,.014)])
    sword.rings([(h+y*t,n*r,d*b,w) for t,r,b in [(.082,.029,.008),(.125,.029,.008),(.63,.021,.005),(.826,.016,.004),(.95,.001,.00055)]],[iron,edge,edge,edge],4)
    _,d,n,y,h=basis(-1);w='hand_l'
    shield.tube(h-y*.108,h+y*.108,.015,hide,w,10)
    for s in (-1,1):
        p=h+y*.088*s
        shield.box(p+n*.057,n*.057,d*.013,y*.013,iron,w)
    o=h+n*.118
    shield.tube(o-n*.013,o+n*.014,.272,oak,w,32)
    # Outer bands have open centres.
    def ring(r,z,b,k):
        shield.rings([(o+n*t,y*u,n.cross(y)*u,w) for u,t in [(r-b,z-.003),(r,z-.003),(r,z),(r-b,z),(r-b,z-.003)]],k,32,False,False)
    shield.tube(o-n*.014,o+n*.018,0,[trim,iron,trim],w,32,profile=[(0,.277,.277),(.1,.28,.28),(.84,.28,.28),(1,.276,.276)])
    shield.tube(o+n*.017,o+n*.02,.256,green,w,32)
    ring(.266,.023,.013,brass)
    ring(.222,.024,.004,linen)
    # Split sun heraldry in painted wood
    for j in range(8):
        t=pi*j/4;a=y*cos(t)+d*sin(t);b=n.cross(a)
        q=o+n*.024
        ids=[shield.vert(v,w) for v in (q+a*.04,q+a*.105-b*.036,q+a*(.212 if j%2==0 else .157),q+a*.105+b*.036)]
        shield.face(ids,linen if j%2==0 else red)
    shield.tube(o+n*.021,o+n*.099,0,[brass,iron,steel,steel,brass],w,16,profile=[(0,.111,.111),(.08,.109,.109),(.14,.086,.086),(.59,.072,.072),(.92,.044,.044),(1,.017,.017)],soft=True)
    for j in range(16):
        t=j*pi/8;a=y*cos(t)+d*sin(t)
        shield.stud(o+n*.023+a*.242,n,.006,w)
        if j in [3,5]:shield.box(o+n*.02+a*.252,n*.008,a*.03,n.cross(a)*.016,iron,w)
    kit.lathe([(.976,.2,.153),(.985,.203,.156),(1.025,.195,.152),(1.033,.191,.15)], [hide,belt,hide],'pelvis',18)
    kit.box(V((0,.157,1.006)),X*.043,Y*.011,Z*.029,brass,'pelvis')
    kit.box(V((0,.165,1.006)),X*.033,Y*.006,Z*.021,hide,'pelvis')
    kit.box(V((.014,.172,1.006)),X*.024,Y*.004,Z*.004,brass,'pelvis')
    kit.lathe([(.834,.024,.024,.067,.265),(.853,.042,.042,.067,.265),(.912,.039,.039,.067,.265),(.932,.02,.02,.067,.265),(.953,.02,.02,.067,.265),(.964,.016,.016,.067,.265)], [brass,green,green,brass,oak],'pelvis',10)
    kit.tube((.265,.067,.949),(.159,.066,1.02),.013,belt,'pelvis')
    kit.box(V((-.125,.137,.955)),X*.047,Y*.024,Z*.048,belt,'pelvis')
    kit.box(V((-.125,.159,.976)),X*.049,Y*.007,Z*.022,hide,'pelvis')
    kit.box(V((-.125,.166,.956)),X*.01,Y*.004,Z*.029,belt,'pelvis')
    kit.stud(V((-.125,.172,.95)),Y,.007,'pelvis')
    kit.tube((-.191,.028,1.017),(-.273,-.486,.326),0,[brass,hide,belt,brass],'pelvis',8,profile=[(0,.03,.04),(.04,.029,.041),(.12,.025,.038),(.95,.017,.024),(1,.013,.018)])

def cloak(m):
    # Bronze clasps and woven tapes on the shoulders.
    for s,k in ((1,'_r'),(-1,'_l')):
        p=V((s*.139,.112,1.485))
        bone='clavicle'+k
        m.tube(p-Y*.014,p+Y*.018,.021,brass,bone,10)
        m.stud(p+Y*.019,Y,.012,bone,green)
        for t in (0,1,2):
            a,b=[(.113,1.5),(.048,1.542),(-.052,1.543),(-.15,1.478)][t:t+2]
            m.tube((s*.135,*a),(s*.135,*b),.017,green,bone,8)
    # Pleated panel with a stepped hand-cut hem
    for i,(z,r,y) in enumerate([(1.522,.125,-.118),(1.476,.216,-.172),(1.365,.218,-.207),(1.191,.206,-.198),(1.04,.208,-.201),(.87,.244,-.231),(.696,.265,-.292),(.677,.266,-.295)]):
        for j in range(19):
            u=(j-9)/9
            p=V((r*u,y+.054*u*u+(.008 if i<2 else .017)*sin(j*2.15+i*.1),z+(.013*cos(j*1.52)+u*.046 if i>=6 else 0)))
            index=m.vert(p,['spine_05','spine_05','spine_03','spine_02','pelvis','pelvis','pelvis','pelvis'][i])
            if i and j:
                face=[index-20,index-19,index,index-1]
                m.face(face[::-1],belt if i==7 else green,[((j-1)/18,i/7),(j/18,i/7),(j/18,(i-1)/7),((j-1)/18,(i-1)/7)])

