"""Two matching cameras on the baked mesh samples. Render without opening a window."""
from pathlib import Path
import sys,math,numpy as np
from math import sin,cos
from PIL import Image,ImageDraw,ImageFont
import imageio_ffmpeg as ff
src=Path(__file__).resolve().parent
cache=src.parents[2]/'Logs/acceptance/bone-break-1222'
sys.path.insert(0,str(cache.parent/'goblin-motion-1214/deps'))
import moderngl as gl
p=cache/sys.argv[1]
movie='mp4' in sys.argv
ctx=gl.create_standalone_context()
w,h=(800,860) if movie else (400,430)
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
uniform vec3 eye,origin; uniform float travel;
uniform sampler2D colormap; uniform sampler2D mr;
uniform sampler2DShadow depthmap;
uniform vec3 lit,lx,ly,anchor;
uniform int floorMode;
out vec4 color;
void main(){
 vec3 v=world-anchor; vec2 st=vec2(dot(v,lx),dot(v,ly))/5.6+.5;
 float z=.5-.075*dot(v,lit)-.00038;
 float s=0.;
 for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)
  s+=texture(depthmap,vec3(st+vec2(i,j)/950.,z))/9.;
 if(floorMode==1){
   float dist=length(world.xy-origin.xy);
   vec2 xy=(world.xy-vec2(0,travel))/.5;
   vec2 grid=abs(fract(xy-.5)-.5)/max(fwidth(xy),vec2(.0001));
   float line=1.-clamp(min(grid.x,grid.y),0.,1.);
   vec3 base=mix(vec3(.138,.151,.171),vec3(.334,.322,.314),exp(-dist*dist*.28));
   base+=.052*line*exp(-dist*.7);
   base*=1.-.45*exp(-7.*length(v.xy));
   color=vec4(base*(.55+.45*s),1);return;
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
shadow=ctx.depth_texture((1536,1536));shadow.compare_func='<=';shadow.repeat_x=shadow.repeat_y=False
sf=ctx.framebuffer(depth_attachment=shadow)
result=ctx.simple_framebuffer((w,h),components=3)
aa=ctx.simple_framebuffer((w,h),components=3,samples=4)
def camera(t,el):
    return ((cos(t),sin(t),0),(-sin(t)*sin(el),cos(t)*sin(el),cos(el)),(sin(t)*cos(el),-cos(t)*cos(el),sin(el)))
key=camera(-.8,1.03)
for n,x in zip(['lx','ly','lit'],key):prog[n].value=x
prog['depthmap']=2
def cam(basis,c,scale,ratio=1):
    for k,x in zip(('right','up','eye'),basis):prog[k].value=x
    prog['origin'].value=c;prog['size'].value=(scale*ratio,scale)
def vao(buffer):return ctx.vertex_array(prog,[(buffer,'3f 2f','pos','coord')])
floor=vao(ctx.buffer(np.array([(x*40,y*40,-.0005,0,0) for x,y in [(-1,-1),(1,-1),(1,1),(-1,-1),(1,1),(-1,1)]],np.float32)))

def font(size,bold=False):
    return ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib' if bold else 'segoeui')+'.ttf',size)
def film(filename):
    out=ff.write_frames(str(p/(filename+'.mp4')),(w*2,h+124),fps=30,codec='libx264',macro_block_size=1,output_params=['-crf','15','-movflags','+faststart'],ffmpeg_log_level='error')
    out.send(None)
    return out
if movie:both=film('BoneBreak')
for n,title in [('MarrowGuard','Страж костницы'),('IronExecutioner','Железный палач')]:
    impact=54 if n=='MarrowGuard' else 58
    folder=src.parent/n/'Motion'
    a=tex('colormap',0,folder/(n+'_BaseColor.png'));b=tex('mr',1,folder/(n+'_MetalRough.png'))
    file=np.load(p/(n+'.npz'))
    verts,tri,uv=[file[x] for x in ('v','tri','uv')]
    buf=ctx.buffer(reserve=tri.size*20);mesh=vao(buf)
    views=[camera(-.60,.31),camera(.26,1.29)]
    boxes=[]
    for view in views:
        axes=np.asarray(view[:2],dtype='f4')
        proj=verts.reshape(-1,3)@axes.T
        lo,hi=proj.min(0),proj.max(0)
        boxes.append((tuple((lo+hi)*.5@axes),1.096*max((hi[0]-lo[0])*h/w,hi[1]-lo[1])))
    def draw_frame(f):
        buf.write(np.column_stack((verts[f][tri.ravel()],uv)).astype('f4').tobytes())
        anchor=(0,.32,.54)
        sf.use();sf.clear(depth=1)
        prog['floorMode']=0;prog['travel']=0.;prog['anchor'].value=anchor
        cam(key,anchor,5.6);mesh.render()
        shadow.use(2)
        ims=[]
        for j,view in enumerate(views):
            aa.use();aa.clear(.12,.14,.16,depth=1)
            cam(view,*boxes[j],w/h)
            prog['floorMode']=1;floor.render()
            prog['floorMode']=0;mesh.render()
            ctx.copy_framebuffer(result,aa)
            ims.append(Image.frombytes('RGB',(w,h),result.read(components=3,alignment=1)).transpose(Image.Transpose.FLIP_TOP_BOTTOM))
        return ims
    if not movie:
        sheet=Image.new('RGB',(w*4,h*2))
        for j,t in enumerate((40,impact,impact+13,144)):
            for idx,frame in enumerate(draw_frame(t)):sheet.paste(frame,(w*j,idx*h))
        sheet.save(p/(n+'.jpg'),quality=94)
        continue
    writer=film(n)
    seq=[0]*8+list(range(0,len(verts),2))+[len(verts)-1]*12
    last=-1
    for j,f in enumerate(seq):
        if last!=f:imgs=draw_frame(f);last=f
        canvas=Image.new('RGB',(w*2,h+124),'#13191f')
        for side,shot in enumerate(imgs):canvas.paste(shot,(side*w,78))
        g=ImageDraw.Draw(canvas)
        g.line((w,78,w,938),fill='#192129',width=2)
        g.text((35,16),'06' if n=='MarrowGuard' else '07',font=font(32,True),fill='#e8ac63')
        g.text((107,13),title,font=font(36,True),fill='#fff5e3')
        g.text((1564,21),'СМЕРТЬ    /    АВТОРСКОЕ ПРЕВЬЮ',font=font(22,True),fill='#d4c6b3',anchor='ra')
        g.text((32,945),'Падение' if f<impact else ('Удар о землю' if f<impact+8 else 'Распад и отскок' if f<132 else 'Остановка'),font=font(21),fill='#edd5b3')
        g.text((1564,945),f'{f//2:02d}   /   72       30 FPS',font=font(20),fill='#d6cdbd',anchor='ra')
        g.rectangle((0,936,int(w*2*(j+1)/len(seq)),939),fill='#d5a25e')
        frame=canvas.tobytes()
        both.send(frame);writer.send(frame)
    writer.close()
if movie:both.close()

