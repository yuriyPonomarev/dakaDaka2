"""Lay out actual render passes and package FBX with its material maps."""
from PIL import Image
from pathlib import Path
import numpy as np
import zipfile, imageio_ffmpeg as ff
src=Path(__file__).resolve().parent
proof=src.parents[2]/'Logs/acceptance/iron-executioner-1221'
def strip(target,names,h,width=None):
    panels=[]
    for f in names:
        a=Image.open(proof/(f+'.png')).convert('RGB')
        a=a.resize((round(a.width*h/a.height),h),Image.Resampling.LANCZOS)
        if width:
            left=(a.width-width)//2
            a=a.crop((left,0,left+width,h))
        panels.append(a)
    out=Image.new('RGB',(sum(p.width for p in panels)+4*(len(panels)-1),h),'#3b312a')
    x=0
    for p in panels:out.paste(p,(x,0));x+=p.width+4
    out.save(src/target,quality=95,subsampling=0)
strip('Model.jpg',['PlateHero','PlateFront','PlateSide','PlateBack'],1580,932)
strip('Detail.jpg',['Visor','Hilt'],1030)
strip('Comparison.jpg',['Company'],1280)
strip('Poster.jpg',['PlateHero'],1580)
strip(proof/'Construction.jpg',['frameFront','Neutral','Wireframe','PlateHero'],980)
mr=np.asarray(Image.open(src/'IronExecutioner_MetalRough.png').convert('RGB'))
converted=np.zeros((*mr.shape[:2],4),np.uint8)
converted[:,:,0]=mr[:,:,2];converted[:,:,3]=255-mr[:,:,1]
p=src/'IronExecutioner_MetallicSmoothness.png'
Image.fromarray(converted).save(p)
assert np.array_equal(converted,np.asarray(Image.open(p)))
with zipfile.ZipFile(src/'IronExecutioner-FBX.zip','w',zipfile.ZIP_DEFLATED) as z:
    for suffix in ['.fbx','_BaseColor.png','_MetalRough.png','_MetallicSmoothness.png']:
        f=src/('IronExecutioner'+suffix)
        z.write(f,f.name)
    z.writestr('Materials.txt','BaseColor = sRGB. MetalRough is linear G roughness, B metallic. For Unity URP Lit assign BaseColor to Base Map and MetallicSmoothness (linear, R metallic, A smoothness) to Metallic Map. Generic rig. Greatsword follows Hand_R. Left hand has no IK constraint.')
with zipfile.ZipFile(src/'IronExecutioner-FBX.zip') as z:assert z.testzip() is None
frames=ff.read_frames(str(src/'IronExecutioner.mp4'))
meta=next(frames)
assert meta['fps']==30 and meta['size']==(960,1200)
page=Image.new('RGB',(1152,720))
for i,buf in enumerate(frames):
    if i%23==0:
        n=i//23
        page.paste(Image.frombytes('RGB',meta['size'],buf).resize((288,360)),((n%4)*288,(n//4)*360))
assert i==179
page.save(proof/'Turntable.jpg',quality=92)
print('zip/materials/180 decoded frames OK')
