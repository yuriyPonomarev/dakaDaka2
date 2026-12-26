"""Orbit on the reimported GLB triangle corners from verify.py with the project's turntable lights."""
from pathlib import Path
src=Path(__file__).resolve().parent
proof=src.parents[2]/'Logs/acceptance/iron-executioner-1221'
shared=(src.parent/'MarrowGuard'/'Motion'/'screen.py').read_text(encoding='utf-8-sig')
shared=shared[:shared.index("buf=ctx.buffer(reserve=")]
exec(shared.replace("src.parents[3]/'Logs/acceptance/marrow-motion-1221'","proof")
    .replace("p=cache/sys.argv[1]","p=cache").replace("MarrowGuard_","IronExecutioner_")
    .replace("w,h=(800,860) if movie else (400,430)","w,h=960,1200")
    .replace(".052*line",".015*line").replace("1.34,1.14,.91","1.45,1.26,1.05"))
d=np.load(proof/'orbit.npz')
data=np.column_stack((d['xyz'][d['tri'].ravel()],d['uv'])).astype('f4')
mesh=vao(ctx.buffer(data.tobytes()))
center=(0,-.106,1.01)
anchor=(0,-.136,1.01)
prog['floorMode']=0;prog['travel']=0.;prog['anchor'].value=anchor
sf.use();sf.clear(depth=1);cam(key,anchor,3);mesh.render()
shadow.use(2)
writer=ff.write_frames(str(src/'IronExecutioner.mp4'),(w,h),fps=30,codec='libx264',macro_block_size=1,output_params=['-crf','16','-movflags','+faststart'],ffmpeg_log_level='error')
writer.send(None)
for i in range(180):
    aa.use();aa.clear(.12,.14,.16,depth=1)
    cam(camera(-.42+math.tau*i/180,.154),center,2.29,w/h)
    prog['floorMode']=1;floor.render()
    prog['floorMode']=0;mesh.render()
    ctx.copy_framebuffer(result,aa)
    img=Image.frombytes('RGB',(w,h),result.read(components=3,alignment=1)).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    writer.send(img.tobytes())
writer.close()
print(ff.count_frames_and_secs(str(src/'IronExecutioner.mp4')))

