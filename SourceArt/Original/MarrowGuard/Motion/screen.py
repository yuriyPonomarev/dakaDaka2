"""Two matching cameras on the baked mesh samples. Render without opening a window."""
from pathlib import Path
import sys,math,numpy as np
from math import sin,cos
from PIL import Image,ImageDraw,ImageFont
import imageio_ffmpeg as ff
src=Path(__file__).resolve().parent
cache=src.parents[3]/'Logs/acceptance/marrow-motion-1221'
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
 vec3 v=world-anchor; vec2 st=vec2(dot(v,lx),dot(v,ly))/3.+.5;
 float z=.5-.075*dot(v,lit)-.00038;
 float s=0.;
 for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)
  s+=texture(depthmap,vec3(st+vec2(i,j)/650.,z))/9.;
 if(floorMode==1){
   float dist=length(world.xy-origin.xy);
   vec2 xy=(world.xy-vec2(0,travel))/.5;
   vec2 grid=abs(fract(xy-.5)-.5)/max(fwidth(xy),vec2(.0001));
   float line=1.-clamp(min(grid.x,grid.y),0.,1.);
   vec3 base=mix(vec3(.128,.148,.166),vec3(.39,.363,.334),exp(-dist*dist*.5));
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
    im=Image.open(src/file).convert('RGB').transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    t=ctx.texture(im.size,3,im.tobytes());t.build_mipmaps();t.use(unit);prog[name]=unit
    return t
a=tex('colormap',0,'MarrowGuard_BaseColor.png');b=tex('mr',1,'MarrowGuard_MetalRough.png')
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
buf=ctx.buffer(reserve=17724*3*20);mesh=vao(buf)
def draw_frame(name,f,track=0):
    verts,tri,uv=all_data[name]
    buf.write(np.column_stack((verts[f][tri.ravel()],uv)).astype('f4').tobytes())
    center={'Slash':(0,-.39,1.14),'Leap':(0,-1.4,1.24),'Death':(0,.37,.878),'Run':(0,-.12,.969),'Idle':(0,-.12,.98),'Block':(0,-.19,.964)}[name]
    scale={'Slash':3.14,'Leap':4.37,'Death':3.04,'Run':2.67,'Idle':2.28,'Block':2.36}[name]
    anchor=(0,float(np.median(verts[f,:,1])),.59)
    sf.use();sf.clear(depth=1)
    prog['floorMode']=0;prog['travel']=track;prog['anchor'].value=anchor
    cam(key,anchor,3);mesh.render()
    shadow.use(2)
    ims=[]
    for j,t in enumerate((.29 if name!='Death' else -.63,-1.42)):
        aa.use();aa.clear(.12,.14,.16,depth=1)
        cam(camera(t,.20 if name!='Death' else .32),center,scale if j or name!='Leap' else 3.52,w/h)
        prog['floorMode']=1;floor.render()
        prog['floorMode']=0;mesh.render()
        ctx.copy_framebuffer(result,aa)
        ims.append(Image.frombytes('RGB',(w,h),result.read(components=3,alignment=1)).transpose(Image.Transpose.FLIP_TOP_BOTTOM))
    return ims
names=['Idle','Run','Slash','Block','Leap','Death']
all_data={}
for n in names:
    d=np.load(p/(n+'.npz'));all_data[n]=(d['v'],d['tri'],d['uv'])
def font(sz,b=False):
    return ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib' if b else 'segoeui')+'.ttf',sz)
if not movie:
    for n,frames in zip(names,[(0,10,20,30,40,50),(0,5,9,14,18,24),(0,20,25,27,32,55),(0,5,12,28,33,45),(4,10,14,18,23,28),(5,15,21,25,30,45)]):
        sheet=Image.new('RGB',(6*260,560))
        for i,k in enumerate(frames):
            for j,im in enumerate(draw_frame(n,k)):
                sheet.paste(im.resize((260,280)),(i*260,j*280))
                ImageDraw.Draw(sheet).text((i*260+8,j*280+4),str(k),font=font(15),fill='white')
        sheet.save(p/(n+'.jpg'),quality=92)
    sys.exit(0)
W,H=1600,984
writer=ff.write_frames(str(p/'MarrowGuard.mp4'),(W,H),fps=30,codec='libx264',macro_block_size=1,output_params=['-crf','16','-movflags','+faststart'],ffmpeg_log_level='error')
writer.send(None)
for i,(n,title,caption) in enumerate(zip(names,['Стойка','Бег','Удар мечом','Блок щитом','Удар в прыжке','Смерть'],['Дозор','3 м/с    •    4 цикла','Замах и рубящий удар','Подъём, приём удара и возврат','Прыжок на 1,65 м','Падение на спину'])):
    seq=list(range(len(all_data[n][0])))
    if n=='Run':seq=seq[:-1]*4+[0]
    else:seq=[0]*8+seq+[seq[-1]]*12
    shots={}
    print(n,len(seq),flush=True)
    for k,f in enumerate(seq):
        if n=='Run' or f not in shots:
            imgs=draw_frame(n,f,k/10 if n=='Run' else 0)
            shots[f]=imgs
        canvas=Image.new('RGB',(W,H),'#13191f')
        for j,im in enumerate(shots[f]):canvas.paste(im,(j*w,78))
        g=ImageDraw.Draw(canvas)
        g.line((w,78,w,938),fill='#192129',width=2)
        g.text((35,16),str(i+1).zfill(2),font=font(32,True),fill='#e8ac63')
        g.text((107,13),title,font=font(36,True),fill='#fff5e3')
        g.text((1564,21),'СТРАЖ КОСТНИЦЫ    /    АВТОРСКОЕ ПРЕВЬЮ',font=font(22,True),fill='#d4c6b3',anchor='ra')
        g.text((32,945),caption,font=font(21),fill='#edd5b3')
        g.text((1564,945),f'{f:02d}   /   {len(all_data[n][0])-1:02d}       30 FPS',font=font(20),fill='#d6cdbd',anchor='ra')
        g.rectangle((0,936,int(W*(k+1)/len(seq)),939),fill='#d5a25e')
        writer.send(canvas.tobytes())
writer.close()


