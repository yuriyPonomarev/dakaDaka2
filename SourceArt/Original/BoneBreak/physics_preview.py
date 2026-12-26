"""Review geometry and real Unity physics samples on the recorded test course."""
from trajectory import Take
from pathlib import Path
import sys,math,numpy as np
from math import sin,cos
from PIL import Image,ImageDraw,ImageFont
import imageio_ffmpeg as ff
src=Path(__file__).resolve().parent
cache=src.parents[2]/'Logs/acceptance/bone-break-1222'
sys.path.insert(0,str(cache.parent/'goblin-motion-1214/deps'))
import moderngl as gl
p=cache/'Live'/sys.argv[1]
movie='mp4' in sys.argv
ctx=gl.create_standalone_context()
w,h=(1600,900) if movie else (800,450)
prog=ctx.program(vertex_shader="""#version 330
in vec3 pos; in vec2 coord;
uniform vec3 right, up, eye, origin;
uniform vec2 size;
out vec3 world; out vec2 uv;
void main(){
 vec3 d=pos-origin;
 gl_Position=vec4(dot(d,right)*2./size.x,dot(d,up)*2./size.y,-dot(d,eye)*.15,1);
 world=pos;uv=coord;
}""",fragment_shader="""#version 330
in vec3 world; in vec2 uv;
uniform vec3 eye,origin; 
uniform sampler2D colormap; uniform sampler2D mr;
uniform sampler2DShadow depthmap;
uniform vec3 lit,lx,ly,anchor;
uniform int floorMode;
out vec4 color;
void main(){
 vec3 v=world-anchor; vec2 st=vec2(dot(v,lx),dot(v,ly))/10.+.5;
 float z=.5-.075*dot(v,lit)-.00020;
 float s=0.;
 for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)
  s+=texture(depthmap,vec3(st+vec2(i,j)/1600.,z))/9.;
 if(floorMode==1){
   vec3 N=normalize(cross(dFdx(world),dFdy(world)));
   bool isTop=abs(N.z)>.95;
   bool wall=abs(N.x)>.95;
   vec2 xy=isTop?world.xy/(world.z<-.01 && world.z> -1.255?vec2(.82,.31):vec2(.82,.62)):
              wall?world.yz/vec2(.84,.375):world.xz/vec2(.82,.18);
   if(isTop)xy.y-=1.15/(world.z<-.01 && world.z> -1.255?.31:.62);
   if(!isTop && !wall)xy.y+=.001;
   xy.x+=.43*mod(floor(xy.y),2.);
   vec2 cell=floor(xy);
   float tone=fract(sin(dot(cell,vec2(13.45,39.12)))*1248.15);
   vec2 edge=min(fract(xy),1.-fract(xy))*(isTop?vec2(.82,.43):vec2(.82,.27));
   float seam=smoothstep(.001,.007,min(edge.x,edge.y));
   float grain=fract(sin(dot(floor(world*115.),vec3(3.42,19.582,26.779)))*147.16);
   vec3 c=mix(vec3(.175,.198,.226),vec3(.31,.329,.338),tone*.48+.35);
   c+=.018*grain;
   c*=isTop?1.12:wall?.81:.72;
   c*=.64+.36*seam;
   if(isTop&&world.z> -1.255 && world.z<.01)c+=.075*(1.-smoothstep(.0,.045,abs(world.y-(1.15+(-world.z/.18)*.31))));
   if(wall)c*=.68+.32*smoothstep(-.1,.95,world.z);
   if(isTop)c*=.64+.36*smoothstep(-1.18,-.86,world.x);
   c*=.68+.32*s;
   c*=.63+.37*exp(-.045*dot(v,v));
   color=vec4(c,1);return;
 }
 vec3 n=normalize(cross(dFdx(world),dFdy(world)));
 vec3 albedo=pow(texture(colormap,uv).rgb,vec3(2.2));
 float metal=texture(mr,uv).b;
 float rim=pow(1.-max(0.,dot(n,eye)),3.);
 vec3 fill=vec3(.41,.47,.56)*(.85+.32*n.z);
 vec3 c=albedo*(fill+vec3(1.34,1.14,.91)*max(0.,dot(n,lit))*(.2+.8*s));
 c+=vec3(.98,.65,.31)*(.04+metal)*pow(max(0.,dot(n,normalize(lit+eye))),24.)*s;
 c+=vec3(.59,.76,1.)*(.06*rim+.42*pow(max(0.,dot(n,normalize(vec3(.4,.8,.55)))),4.)*rim);
 color=vec4(pow(c,vec3(.4545)),1);
}""")
ctx.enable(gl.DEPTH_TEST)
def tex(name,unit,file):
    im=Image.open(file).convert('RGB').transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    t=ctx.texture(im.size,3,im.tobytes());t.build_mipmaps();t.use(unit);prog[name]=unit
    return t
shadow=ctx.depth_texture((2048,2048));shadow.compare_func='<=';shadow.repeat_x=shadow.repeat_y=False
sf=ctx.framebuffer(depth_attachment=shadow)
result=ctx.simple_framebuffer((w,h),components=3)
aa=ctx.simple_framebuffer((w,h),components=3,samples=4)
def camera(t,el):
    return ((cos(t),sin(t),0),(-sin(t)*sin(el),cos(t)*sin(el),cos(el)),(sin(t)*cos(el),-cos(t)*cos(el),sin(el)))
key=camera(1.11,.92)
for n,x in zip(['lx','ly','lit'],key):prog[n].value=x
prog['depthmap']=2
def cam(basis,c,scale,ratio=1):
    for k,x in zip(('right','up','eye'),basis):prog[k].value=x
    prog['origin'].value=c;prog['size'].value=(scale*ratio,scale)
def vao(buffer):return ctx.vertex_array(prog,[(buffer,'3f 2f','pos','coord')])

def font(size,bold=False):
    return ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib' if bold else 'segoeui')+'.ttf',size)
def write(filename):
    out=ff.write_frames(str(p/(filename+'.mp4')),(w,h),fps=50,codec='libx264',macro_block_size=1,output_params=['-crf','16','-movflags','+faststart'],ffmpeg_log_level='error')
    out.send(None)
    return out
def smooth(t):
    t=min(1.,max(0.,t))
    return t*t*(3-2*t)
if movie:both=write('Physics')
for n,sub,title in [('MarrowGuard','marrow-guard-export','Страж костницы'), ('IronExecutioner','iron-executioner-export','Железный палач')]:
    folder=src.parent/n/'Motion'
    a=tex('colormap',0,folder/(n+'_BaseColor.png'));b=tex('mr',1,folder/(n+'_MetalRough.png'))
    file=p/sub/'Wall.bin'
    if not file.exists():continue
    sim=Take(file)
    sign=-np.sign(sim.boxes[-1,0,0])
    def orient(arr):
        return arr[:,[0,2,1]]*np.array([sign,-1,1],np.float32)
    cubes=[]
    for c,size in sim.boxes:
        cube=np.array([(i,j,k) for k in (-1,1) for j in (-1,1) for i in (-1,1)])*.5
        pts=orient(c+cube*size)
        for corners in [(0,1,3,2),(4,5,7,6),(0,1,5,4),(2,3,7,6),(0,2,6,4),(1,3,7,5)]:
            cubes.extend(pts[list(corners)][[0,1,2,2,3,0]])
    blocks=vao(ctx.buffer(np.column_stack((cubes,np.zeros((len(cubes),2)))).astype('f4').tobytes()))
    buf=ctx.buffer(reserve=sim.indices.size*20);mesh=vao(buf)
    first=-round(sim.tick*50/60)-10
    seq=list(range(first,sim.length))
    samples=[]
    for k in seq:
        v=sim.pose(k) if k>=0 else sim.frames[max(0,sim.tick+round(k*60/50))]
        u=smooth((k+48)/112)
        eye=camera(1.38+.53*u,.38+.25*u)
        xy=orient(v)@np.asarray(eye[:2],dtype='f4').T
        samples.append([*xy.min(0),*xy.max(0)])
    samples=np.asarray(samples)
    def smooth_curve(a):
        filt=np.hanning(55);filt/=filt.sum()
        return np.convolve(np.pad(a,27,mode='edge'),filt,mode='valid')
    def cover(a,high=True):
        return smooth_curve([(max if high else min)(a[max(0,i-29):i+30]) for i in range(len(a))])
    left,low,right,high=[cover(x,j>=2) for j,x in enumerate(samples.T)]
    span=np.maximum(3.,np.maximum((right-left)*h/w*1.11,(high-low)*1.31))
    def draw(k):
        xyz,uv=sim.points(k)
        buf.write(np.column_stack((orient(xyz),uv)).astype('f4').tobytes())
        anchor=(0,1.54,.18)
        sf.use();sf.clear(depth=1)
        prog['floorMode']=0;prog['anchor'].value=anchor
        cam(key,anchor,10.)
        mesh.render();blocks.render()
        shadow.use(2)
        aa.use();aa.clear(.12,.14,.16,depth=1)
        j=k-first
        u=smooth((k+48)/112)
        eye=camera(1.38+.53*u,.38+.25*u)
        focus=np.array([(left[j]+right[j])*.5,(low[j]+high[j])*.5+span[j]*.016])@np.array(eye[:2])
        cam(eye,tuple(focus),span[j],w/h)
        prog['floorMode']=1;blocks.render()
        prog['floorMode']=0;mesh.render()
        ctx.copy_framebuffer(result,aa)
        img=Image.frombytes('RGB',(w,h),result.read(components=3,alignment=1)).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
        return img.transpose(Image.Transpose.FLIP_LEFT_RIGHT) if sign>0 else img
    if not movie:
        sheet=Image.new('RGB',(2*w,2*h))
        for j,k in enumerate((-43,0,35,147)):sheet.paste(draw(k),((j%2)*w,(j//2)*h))
        sheet.save(p/(n+'.jpg'),quality=92)
        continue
    writer=write(n)

    print(n,len(seq),flush=True)
    for j,k in enumerate(seq):
        img=draw(k)
        g=ImageDraw.Draw(img,'RGBA')
        g.rectangle((0,0,w,66),fill=(14,19,24,228))
        g.text((33,11),title,font=font(31,True),fill='#fff2db')
        g.text((w-32,19),'UNITY  /  PHYSX     •     1×     /     50 Гц',font=font(21,True),fill='#f3c586',anchor='ra')
        g.rectangle((0,h-45,w,h),fill=(14,19,24,222))
        g.text((32,h-38),'Падение' if k<0 else ('Удар о землю' if k<15 else 'Столкновения со стеной и ступенями'),font=font(21),fill='#f3d9b8')
        g.text((w-32,h-38),'Визуализация замеров Unity',font=font(20),fill='#d5d9de',anchor='ra')
        g.rectangle((0,h-47,int(w*(j+1)/len(seq)),h-44),fill='#dca258')
        data=img.tobytes()
        writer.send(data);both.send(data)
    writer.close()
if movie:both.close()

