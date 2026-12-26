from pathlib import Path
import numpy as np,sys,json
src=Path(__file__).resolve().parent
__file__=str(src/'screen.py')
code=(src/'screen.py').read_text(encoding='utf-8-sig')
exec(code[:code.index('def draw_frame')].replace('w,h=(800,860) if movie else (400,430)','w,h=744,632'))

def loadclip(r,n):
 d=np.load(cache/r/(n+'.npz'))
 return d['v'],d['tri'],d['uv']
def draw(data,f,view,span,c):
 verts,tri,uv=data
 buf.write(np.column_stack((verts[f][tri.ravel()],uv)).astype('f4').tobytes())
 sf.use();sf.clear(depth=1)
 prog['floorMode']=0;prog['travel']=0.;prog['anchor'].value=c
 cam(key,c,5.6);mesh.render()
 shadow.use(2)
 aa.use();aa.clear(.139,.15,.17,depth=1)
 cam(view,tuple(c),span,w/h)
 mesh.render()
 ctx.copy_framebuffer(result,aa)
 return Image.frombytes('RGB',(w,h),result.read(components=3,alignment=1)).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
def unit(a):return a/np.linalg.norm(a,axis=-1,keepdims=True)
def sword(version):
    frames=json.loads((cache/version/'sticks/Diagonal.json').read_text())['frames']
    base=np.array([f['weapon']['guard'] for f in frames])/100
    d=unit(np.array([f['weapon']['tip'] for f in frames])/100-base)
    c=base+1.1605*d
    vel=np.gradient(c,axis=0)
    eye=unit(vel-d*(vel*d).sum(axis=1,keepdims=True))
    return d,c,eye
def font(sz):return ImageFont.truetype('C:/Windows/Fonts/segoeuib.ttf',sz)
def length(a):return np.linalg.norm(a)
def panel(kind,f):
    out=Image.new('RGB',(w*2,756),'#13191f')
    dr=ImageDraw.Draw(out)
    for j,(d,version) in enumerate(zip(clips,versions)):
        caption=['Бег   /   правая голень','Бег   /   сгиб колена','Диагональная   /   ¼ скорости','Вид навстречу удару   /   ⅛ скорости'][kind]
        if kind==0:view,scale,c=camera(-.52,.08),1.29,(0,0,.54)
        if kind==1:view,scale,c=camera(-1.30,.09),1.22,(0,.02,.53)
        if kind==2:view,scale,c=camera(-.37,.25),3.37,(0,-.8,1.52)
        if kind==3:
            axes,centers,eyes=sword(version)
            axis,eye=axes[f],eyes[f]
            view,scale,c=(axis,np.cross(eye,axis),eye),.86,centers[f]-.20*axis
            edge=unit(d[0][f,7219]-d[0][f,7211])
            assert abs(edge@axis)<.001
            angle=np.degrees(np.arccos(np.clip(abs(edge@eye),0,1)))
            caption='Отклонение кромки   /   '+('%.1f°'%angle).replace('.',',')
        im=draw(d,f,view,scale,c)
        out.paste(im,(j*w,62))
        dr.text((j*w+22,11),('До   ·   ' if not j else 'После   ·   ')+'E'+version[1:],font=font(27),fill='#edb36f' if j else '#c1c6cb')
        dr.text((j*w+22,705),caption,font=font(24),fill='#f1d8b8')
        dr.text(((j+1)*w-22,15),'Кадр  '+str(f).zfill(2),anchor='ra',font=font(21),fill='#dce2e7')
    dr.line((w,0,w,756),fill='#11161a',width=4)
    return out
if movie:
    writer=ff.write_frames(str(p/'LegAndEdge.mp4'),(2*w,756),fps=30,codec='libx264',macro_block_size=1,output_params=['-crf','15','-movflags','+faststart'],ffmpeg_log_level='error')
    writer.send(None)
for kind,(name,old,frames,repeat,pick) in enumerate([
    ('Run','r01',list(range(32))*2,1,19),('Run','r03',range(32),2,18),
    ('Diagonal','r03',range(21,42),4,30),('Diagonal','r03',range(28,36),8,32)]):
    versions=(old,sys.argv[1])
    clips=[loadclip(r,name) for r in versions]
    for f in frames if movie else [pick]:
        im=panel(kind,f)
        if f==pick:im.save(p/('Fix%d.jpg'%kind),quality=96,subsampling=0)
        if movie:
            for _ in range(repeat):writer.send(im.tobytes())
if movie:writer.close()

