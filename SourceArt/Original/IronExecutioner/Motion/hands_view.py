"""Close-up of the actual baked meshes, with identical cameras across revisions."""
import sys,json
from pathlib import Path
src=Path(__file__).resolve().parent
code=(src/'screen.py').read_text(encoding='utf-8-sig')
exec(code[:code.index('def draw_frame')].replace('w,h=(800,860) if movie else (400,430)','w,h=744,650'))
def open_clip(version,name):
    folder=cache/version
    joints=json.loads((folder/'sticks'/(name+'.json')).read_text())['frames']
    data=np.load(folder/(name+'.npz'))
    return data['v'],data['tri'],data['uv'],joints
def draw(data,f,t,el,span,offset=.018):
    verts,tri,uv,joints=data
    buf.write(np.column_stack((verts[f][tri.ravel()],uv)).astype('f4').tobytes())
    frame=joints[f]
    c=np.array(frame['weapon']['guard'])/100
    d=c-np.array(frame['weapon']['tip'])/100
    c+=offset*d/np.linalg.norm(d)
    sf.use();sf.clear(depth=1)
    prog['floorMode']=0;prog['travel']=0.;prog['anchor'].value=c
    cam(key,c,5.6);mesh.render()
    shadow.use(2)
    aa.use();aa.clear(.139,.15,.17,depth=1)
    cam(camera(t,el),tuple(c),span,w/h)
    mesh.render()
    ctx.copy_framebuffer(result,aa)
    return Image.frombytes('RGB',(w,h),result.read(components=3,alignment=1)).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
def font(size):return ImageFont.truetype('C:/Windows/Fonts/segoeuib.ttf',size)
def showpair(both,f,t,el,span,offset):
    out=Image.new('RGB',(2*w,720),'#14191e')
    dr=ImageDraw.Draw(out)
    for i,(label,data) in enumerate(zip(['До   ·   E04','После   ·   E'+sys.argv[1][1:]],both)):
        out.paste(draw(data,f,t,el,span,offset),(i*w,70))
        dr.text((i*w+22,13),label,font=font(29),fill='#f2bd78' if i else '#c1c6cb')
    dr.line((w,0,w,720),fill='#13171b',width=3)
    return out
def loadpair(name):return [open_clip(v,name) for v in ['r04',sys.argv[1]]]
both=loadpair('Idle')
for i,(t,el) in enumerate([(-1.23,.23),(-.49,.89),(-1.83,-.47),(.54,.56),(.95,-.10),(-.24,-.31),(-.85,.58),(1.72,.05)]):
    showpair(both,0,t,el,.58,.033).save(p/('Hand%d.jpg'%i),quality=96)
if movie:
    writer=ff.write_frames(str(p/'Grip.mp4'),(2*w,720),fps=30,codec='libx264',macro_block_size=1,output_params=['-crf','15','-movflags','+faststart'],ffmpeg_log_level='error')
    writer.send(None)
    for n,start,end,t,el,scale in [('Idle',0,60,.95,-.10,.64),('Spin',0,82,1.22,.37,.77),('Diagonal',0,70,.79,.34,.74),('Overhead',0,101,-1.18,.32,.72)]:
        both=loadpair(n)
        for f in range(start,end+1):
            angle=t
            if n=='Spin':
                k=both[1][3][f]
                d=np.subtract(k['weapon']['tip'],k['weapon']['guard'])
                angle+=math.atan2(d[0],-d[1])
            panel=showpair(both,f,angle,el,scale,.025)
            ImageDraw.Draw(panel).text((w*2-18,18),n+'   /   '+str(f).zfill(3),anchor='ra',font=font(21),fill='#f5e7d6')
            writer.send(panel.tobytes())
    writer.close()

