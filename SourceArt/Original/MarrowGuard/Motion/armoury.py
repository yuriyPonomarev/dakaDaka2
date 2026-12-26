"""Rebuild from the undecorated sections of MarrowGuard and bake a shared atlas."""
from pathlib import Path
src=Path(__file__).resolve().parent
parent=src.parent
body=(parent/'build.py').read_text()
exec(body[:body.index("    hand='Hand'")].replace('Path(__file__).resolve().parent','parent'))
# Rebuild the fists around the grip. The knuckle row and haft share a transverse axis.
palette.update(oak='673625',grain='824936',silver='bcc9ca',blade='75868e',groove='404751',paint='9c3723')
for s,side in [(-1,'_R'),(1,'_L')]:
    hand='Hand'+side
    w=V((s*315,-84,933))
    def palm(x,y,z):return w+V((s*x,y,-z))
    bone(hand,w,palm(0,0,85),'LowerArm'+side)
    ball(palm(0,0,12),(21,33,19),B,hand,8)
    for j,key in enumerate(['Index','Middle','Ring','Little']):
        y=(j-1)*21
        p=palm(0,y,85-3*(j-1)**2)
        a=palm(0,y*.69,16)
        tube([(*a,10),(*a.lerp(p,.58),7),(*p,11)],B,hand,7)
        prev=hand
        for n,(x,z) in enumerate([(-27,99),(-49,81),(-44,58)]):
            q=palm(x,y,z-1.1*(j-1)**2)
            label=key+str(n+1)+side
            bone(label,p,q,prev)
            r=9-n*.83
            tube([(*p,r),(*p.lerp(q,.5),r*.78),(*q,r)],B,label,6)
            prev=label;p=q
    p=palm(-8,-16,11);prev=hand
    for i,q in enumerate([palm(-42,-34,32),palm(-56,-10,61)]):
        k='Thumb'+str(i+1)+side;bone(k,p,q,prev)
        tube([(*p,12),(*p.lerp(q,.58),9),(*q,10)],B,k,7)
        prev=k;p=q
    center=palm(-24,10,70)
    weapon='Sword' if s<0 else 'Shield'
    bone(weapon,center,center-120*V((0,1,0)),hand)
    def at(x,y,z):return center+V((x,-y,z))
    def lathe(rows,c,n=10):
        shell([[at(rx*cos(a),y,rz*sin(a)) for a in [tau*i/n for i in range(n)]] for y,rx,rz in rows],c,weapon)
    lathe([(-91,17,17),(-62,15,16),(62,15,16),(89,17,18)],'dark')
    for j in range(7):
        t=-60+j*18
        lathe([(t,16,16),(t+2,17,17),(t+17,16,17)],'hide' if j%2 else 'edge',8)
    for t in [-82,70]:lathe([(t,20,20),(t+10,20,20)],'brass')
    if s<0:
        lathe([(-146,8,8),(-130,26,30),(-111,29,33),(-98,21,24),(-90,16,18)],lambda i,j:'brass' if i in (0,2) else 'stud',8)
        # Quillons, ricasso, two bevels and recessed fuller.
        tube([(*at(0,y,z),r,r*.83) for z,y,r in [(-136,126,9),(-120,128,16),(-94,107,12),(-40,95,16),(0,95,25),(40,95,16),(94,107,12),(120,128,16),(136,126,9)]],'brass',weapon,8,(1,0,0))
        lathe([(99,18,42),(134,16,42),(154,11,38)],lambda i,j:'iron' if i==0 else 'brass',8)
        profile=[(0,-1),(7,-.71),(9,-.26),(6,-.18),(6,.18),(9,.26),(7,.71),(0,1),(-7,.71),(-9,.26),(-6,.18),(-6,-.18),(-9,-.26),(-7,-.71)]
        shell([[at(x*thick,t,z*wide) for x,z in profile] for t,wide,thick in [(143,38,1),(190,38,1),(571,28,.84),(721,23,.71),(832,1,.1)]],
            lambda i,j:'silver' if j in (0,1,7,8) else 'groove' if j in (3,4,5,10,11,12) and i<3 else 'blade',weapon)
    else:
        def wheel(rows,c,n=20):
            shell([[at(x,r*sin(tau*i/n),r*cos(tau*i/n)) for i in range(n)] for x,r in rows],c,weapon)
        for t in [-84,84]:
            rod(at(-4,t,0),at(120,t,0),16,'iron',weapon)
            rod(at(76,t,0),at(102,t,0),24,'brass',weapon)
        wheel([(89,290),(111,290)],'dark')
        # Individual oak staves with black seams and canted iron binding.
        for j in range(-3,4):
            a=max(-278,j*82-40);b=min(278,j*82+40)
            zs=[a+(b-a)*t/4 for t in range(5)]
            xy=[(s1*math.sqrt(282**2-z*z),z) for s1 in [1,-1] for z in (zs if s1>0 else zs[::-1])]
            shell([[at(x,y,z) for y,z in xy] for x in [107,120]],'oak' if j%2 else 'grain',weapon)
        wheel([(83,260),(83,301),(90,311),(122,311),(132,300),(132,267),(125,260),(109,260)],
              lambda i,j:['iron','steel','iron','steel','iron','brass','iron','iron'][i])
        wheel([(119,106),(132,110),(139,100),(139,87),(167,73),(191,42),(196,21)],lambda i,j:'brass' if i in [1,2,5] else 'iron',16)
        # Brass lozenge is repeated in four directions around the boss.
        for j in range(4):
            for d,c,x in [(1,'paint',124),(.77,'brass',127),(.57,'iron',130)]:
                ring=[]
                for u,v in [(0,72),(55,0),(0,-72),(-55,0)]:
                    a=j*pi/2
                    ring.append((cos(a)*(190+u*d)-sin(a)*v*d,sin(a)*(190+u*d)+cos(a)*v*d))
                shell([[at(l,y,z) for y,z in ring] for l in [x-6,x]],c,weapon)
        for i in range(16):
            a=tau*i/16
            ball(at(133,282*sin(a),282*cos(a)),(8,10,10),'brass',weapon,6)
exec((parent/'costume.py').read_text())
out=src
mode='final'
exec((parent/'finish.py').read_text().split('mode=sys.argv')[0])
surface=(parent/'surface.py').read_text().split("bpy.ops.export_scene.gltf")[0]
surface=surface.replace("cols=min(32,len(redo))","cols=32")
surface=surface.replace("'iron','steel'","'iron','steel','blade','silver','groove'").replace("region('hide','edge','dark')","region('hide','edge','dark','oak','grain')").replace("mask=gold","mask=(abs(x)<.16)&gold")
surface=surface.replace('base[rust]',"rust &= region('iron','steel')\nbase[rust]").replace('base*=1+tone',"""tone+=region('oak','grain')*(.09*np.sin(z*865+noise(17)*3)+.09*noise(31))
base*=1+tone""")
exec(surface.replace("out/'MarrowGuard.blend'","out/'Armed.blend'"))
print('Armed',len(bones),len(verts),len(mesh.polygons))
