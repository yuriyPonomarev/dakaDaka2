"""Fighter's reusable trim atlas. Run with Python + Pillow + numpy."""
from pathlib import Path
import numpy as np
from PIL import Image,ImageDraw
import json
root=Path(__file__).resolve().parents[3]
src=root/'SourceArt/Original/Fighter'
maps=src/'Textures'
maps.mkdir(exist_ok=True,parents=True)
rng=np.random.default_rng(413)
size=512
y,x=np.mgrid[0:size,0:size]
def cloud(n):
    v=rng.normal(size=(n,n)).astype('f')
    return np.array(Image.fromarray(v).resize((size,size),Image.Resampling.BICUBIC))
def as8(a):return np.clip(a*255+.5,0,255).astype('uint8')
# steel, burnished edge, blackened steel, bronze, harness, oxhide,
# tunic, brigandine lining, linked mail, cape, wood, blade, heraldry, linen, skin, portrait.
swatches=[('959fa6',.46,1),('c6c7bf',.32,1),('46545d',.5,1),('c79953',.42,1),
          ('663925',.59,0),('342423',.68,0),('4c4540',.87,0),('6b4134',.84,0),
          ('666e72',.57,1),('29453f',.82,0),('614633',.67,0),('d1d6d3',.24,1),
          ('9f492f',.72,0),('c8ab76',.8,0),('bc8664',.63,0),('ffffff',.72,0)]
out={n:Image.new('RGBA' if n=='Mask' else 'RGB',(2048,2048)) for n in ('BaseColor','Normal','ORM','Mask')}
# Extract and crop only the project's own original portrait. Quantize face colours into palette patches.
p=src/'Portrait.json'
if not p.exists():
    source=json.loads((root/'SourceArt/Original/LowPolyPlayers/RaggedWarrior_parts.json').read_text())['parts'][0]
    v=np.array(source['v']).reshape(-1,3)[:,[0,2,1]]
    t=np.array(source['t']).reshape(-1,3)[:,[0,2,1]]
    t=t[(v[t,2].min(axis=1)>1.545)&(abs(v[t,0]).max(axis=1)<.118)]
    col=np.array(source['c']).reshape(-1,3)[t[:,0]]
    keys,indices=np.unique((np.clip(col,0,1)**(1/2.2)*47).round().astype(int),axis=0,return_inverse=True)
    vv,tt=np.unique(v[t].reshape(-1,3),axis=0,return_inverse=True)
    assert len(keys)<1024
    p.write_text(json.dumps(dict(v=vv.tolist(),t=tt.reshape(-1,3).tolist(),k=indices.ravel().tolist(),palette=(keys*255/47).round().astype(int).tolist()),separators=(',',':')))
portrait=json.loads(p.read_text())
for i,(color,r,m) in enumerate(swatches):
    a,b,c,g=cloud(5),cloud(23),cloud(120),cloud(size)
    tint=1+.046*a+.048*b+.049*c+.025*g
    ao=np.ones_like(a)
    rough=r+.044*b+.021*g
    metal=np.full_like(a,m)
    h=.045*g+.19*c
    if i in (0,1,2,3,11):
        mask=Image.new('L',(512,512));brush=ImageDraw.Draw(mask)
        for j in range(155):
            u,v=rng.integers(512,size=2);l=rng.uniform(3,76);theta=rng.normal(-.55,.65)
            brush.line([(u,v),(u+l*np.cos(theta),v+l*np.sin(theta))],fill=int(rng.uniform(35,180)),width=1)
        scar=np.asarray(mask)/255
        stain=np.clip((a*.45+b*.47+c*.21-1.08)*2,0,1)
        tint+=.26*scar-.34*stain
        rough+=.18*stain-.18*scar
        metal-=.6*stain
        h-=.55*scar
    if i in (4,5):h+=.28*np.abs(cloud(94));tint+=.08*a
    if i in (6,7,9,12,13):
        h+=.10*np.sin(x*2.15)*np.sin(y*2.15)
        if i==7:
            ridge=np.abs(np.sin((x+y)*np.pi/48)*np.sin((x-y)*np.pi/48))**.35
            tint*=.61+.47*ridge;h+=4*ridge
    if i==8:
        h*=.06; z=np.zeros_like(h)
        for row in (0,1):
            u=(x+row*12)%24-12
            v=(y+row*10)%20-10
            d=np.hypot((u+v*(.34 if row else -.34))*.86,v)
            ring=np.clip(1-((d-7.5)/2.25)**2,0,1)**.5
            z=np.maximum(z,ring*(1+u*.026))
        h+=z*2.8;ao*=.47+.53*np.minimum(1,z);tint*=.45+.84*z
    if i==10:
        wav=np.sin(x*.72+cloud(7)*1.6+np.sin(.02*y))
        tint+=.094*wav;h+=.21*wav
    rgb=np.array(list(bytes.fromhex(color)))[None,None,:]*tint[:,:,None]
    if i==15:
        for j,col in enumerate(portrait['palette']):
            u=j%32*16;v=496-j//32*16
            rgb[v:v+16,u:u+16]=col
        h*=0
    dy,dx=np.gradient(h)
    normal=np.stack([-dx,dy,np.ones_like(h)],axis=2)
    normal=normal/np.linalg.norm(normal,axis=2,keepdims=True)
    for name,pixels in [('BaseColor',np.clip(rgb,0,255).astype('uint8')),('Normal',as8(normal*.5+.5)),('ORM',as8(np.stack([ao,rough,metal],2))),('Mask',as8(np.stack([metal,ao,ao*0,1-rough],2)))]:
        out[name].paste(Image.fromarray(pixels),(i%4*512,(3-i//4)*512))
for name,img in out.items(): img.save(maps/('Fighter_'+name+'.png'))
print('Portrait',len(portrait['t']),'faces',len(portrait['palette']),'colours')
