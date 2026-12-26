"""Side-on study from the baked geometry. The time and result of the hit come from Unity."""
import re
from pathlib import Path
src=Path(__file__).resolve().parent
code=(src/'screen.py').read_text(encoding='utf-8-sig')
code=code[:code.index('def draw_frame')].replace('w,h=(800,860) if movie else (400,430)','w,h=1536,728')
code=code.replace(' vec3 albedo=pow',' if(floorMode==2){vec3 tint=vec3(uv.x,uv.y,uv.y*.64);color=vec4(tint*(.61+.56*max(dot(n,lit),0.)*s)+vec3(.11)*pow(1.-abs(dot(n,eye)),3.),1);return;}\n vec3 albedo=pow')
exec(code)
line=next(x for x in (cache/'unity.txt').read_text(encoding='utf-8-sig').splitlines() if x.startswith('Dash authority hit '))
health,frame=re.search(r'hp=(\d+).* first=(\d+)',line).groups()
health=int(health);frame=int(frame)//2
clip=np.load(p/'DashThrust.npz')
verts,tri,uv=clip['v'],clip['tri'],clip['uv']
# A faceted 23 cm radius practice sphere on a wooden stand. The base is decorative.
base=np.array([0,-3.55,0])
parts=[]
def solid(rows,colors,axis=2,N=16):
    for (z,r),(q,t),color in zip(rows,rows[1:],colors):
        def loc(i,height,radius):
            a=i*math.tau/N
            x,y=radius*cos(a),radius*sin(a)
            point=[x,y,height] if axis==2 else [x,height,1.18+y]
            return (*list(base+point),*color)
        for i in range(N):
            a,b,c,d=loc(i,z,r),loc(i+1,z,r),loc(i+1,q,t),loc(i,q,t)
            parts.extend((a,b,c,a,c,d))
iron=(.3,.32);dark=(.15,.16);wood=(.42,.255);brass=(.88,.59);red=(.72,.16);hide=(.41,.11)
solid([(0,.34),(.045,.34),(.064,.31),(.144,.23),(.16,.19),(.17,.089),(.86,.074),(.91,.10),(.94,.10),(.97,.063),(1.2,.063)],
      [iron,brass,dark,iron,brass,wood,iron,brass,iron,wood],N=10)
angles=np.linspace(-math.pi/2,math.pi/2,17)
solid([(.23*sin(a),.23*cos(a)) for a in angles],[red,red,hide,red,red,red,hide,brass,brass,hide,red,red,red,hide,brass,red],1,20)
target=vao(ctx.buffer(np.array(parts,dtype='f4').tobytes()))
def font(n,b=True):
    return ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib' if b else 'segoeui')+'.ttf',n)
def render(f,slow):
    buf.write(np.column_stack((verts[f][tri.ravel()],uv)).astype('f4').tobytes())
    sf.use();sf.clear(depth=1)
    prog['floorMode']=0;prog['travel']=0.;prog['anchor'].value=(0,-1.8,.87)
    cam(key,(0,-1.8,.87),5.6);mesh.render();target.render()
    shadow.use(2)
    aa.use();aa.clear(.119,.132,.153,depth=1)
    if slow:cam(camera(-1.81,.13),(0,-2.14,1.10),2.52,w/h)
    else:cam(camera(-1.81,.13),(0,-1.88,1.08),2.87,w/h)
    prog['floorMode']=1;floor.render()
    prog['floorMode']=2;target.render()
    prog['floorMode']=0;mesh.render()
    ctx.copy_framebuffer(result,aa)
    panel=Image.frombytes('RGB',(w,h),result.read(components=3,alignment=1)).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    canvas=Image.new('RGB',(w,864),'#141a21')
    canvas.paste(panel,(0,74))
    dr=ImageDraw.Draw(canvas)
    dr.text((36,11),'Колющий выпад',font=font(35),fill='#fff2dd')
    dr.text((386,21),'ЖЕЛЕЗНЫЙ ПАЛАЧ   /   '+('× 0,25' if slow else '× 1'),font=font(21),fill='#d9ae75')
    dr.text((941,18),'Мишень   3,55 м',font=font(24,False),fill='#d1d6dc')
    dr.rectangle((1162,32,1370,43),fill='#452e28')
    hp=100 if f<frame else health
    dr.rectangle((1162,32,1162+round(208*hp/100),43),fill='#d85d45')
    dr.text((1502,18),str(hp)+' / 100',anchor='ra',font=font(24),fill='#fee9da')
    phases=['Подготовка','Толчок','Укол','Возврат в стойку']
    phase=0 if f<12 else 1 if f<15 else 2 if f<=24 else 3
    dr.text((38,811),phases[phase],font=font(26),fill='#f0cc95')
    dr.text((w//2,815),'Рывок 1,80 м    /    Попадание по замерам Unity',font=font(21,False),anchor='ma',fill='#acb9c9')
    dr.text((1500,811),('−'+str(100-hp)+' HP' if hp<100 else '100 HP'),font=font(26),anchor='ra',fill='#ffb18a' if hp<100 else '#bec8cf')
    dr.rectangle((0,799,w*f/50,802),fill='#d4a266')
    return canvas
proof=p/'R09'
proof.mkdir(exist_ok=True)
writer=ff.write_frames(str(proof/'DashHit.mp4'),(w,864),fps=30,codec='libx264',macro_block_size=1,output_params=['-crf','15','-movflags','+faststart'],ffmpeg_log_level='error')
writer.send(None)
for slow in (False,True):
    for i in (range(8,33) if slow else range(51)):
        im=render(i,slow)
        if i in (12,17,18,24):im.save(proof/('Hit%d_%d.jpg'%(int(slow),i)),quality=96)
        for _ in range(4 if slow else 9 if i==0 else 13 if i==50 else 1):writer.send(im.tobytes())
writer.close()
