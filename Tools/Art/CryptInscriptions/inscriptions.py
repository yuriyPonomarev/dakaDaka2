"""Original crypt inscriptions. Run with Python, Pillow and numpy from the checkout root."""
from math import sin, cos, pi
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

# Each stroke is a path on a 7 by 11 grid. The pen widens at the cut.
SIGNS = [
    "0903274969 2161 2858", "1119 1153634515 4559", "600323395669 2606",
    "03116043495829 3515", "1051331959 0414", "1119 1130653416 3459",
    "0209496735143061", "0119 1154 6169 3557", "010414 113339 6133 1959",
    "0211306459390915 1915", "3013543730 6769 3739", "1119 1161 153354",
    "30151939593430 3137", "1105396561 113061 3739", "10506539071110 3265",
    "190731635518 1169", "011159 1153 6961", "113930 613465 1959",
    "011719 1143634515 4369", "3039 113361 153565 1959", "6203360969 1743",
    "6064251905 5259", "3053463967 30031639 0609", "013461 3469 3419 113061",
]
rng = np.random.default_rng(8631)
atlas = Image.new("RGB",(2048,2048))


def tile(index, left, top, width, height):
    w, h = width-24, height-24
    small = index >= 14
    wide = 12 <= index < 14
    # Draw independently into recess and inlay masks.
    layers = [Image.new('L',(w,h)) for _ in range(2)]
    cut, gold = map(ImageDraw.Draw,layers)
    def line(pen, points, size=3, value=255):
        pen.line(points, fill=value, width=max(1,round(size)), joint='curve')

    def jewel(pen, x, y, r, value=255):
        pen.polygon([(x-r,y),(x,y-r*1.35),(x+r,y),(x,y+r*1.35)],value)

    def circle(pen, x, y, r, weight):
        pen.ellipse((x-r,y-r,x+r,y+r),outline=255,width=weight)

    def symbol(pen, x, y, scale, code):
        stroke = max(3,round(scale*.094))
        for path in SIGNS[code].split():
            pts = [(x+(int(i)-3)*scale*.093,y+(int(j)-4.5)*scale*.108)
                   for i,j in zip(path[::2],path[1::2])]
            line(pen,pts,stroke)
            for u,v in (pts[0],pts[-1]):
                jewel(pen,u,v,stroke*.81)

    def row(y, count, size, offset, pen):
        gap = size*.88
        for i in range(count):
            x = w/2+(i-(count-1)*.5)*gap
            symbol(pen,x,y+rng.normal()*.65,size*rng.uniform(.94,1.04),
                   (index*7+offset+i*5+i*i*3)%len(SIGNS))

    def seal(x,y,r):
        for ratio,thick in [(1,3),(.91,2),(.72,3)]:
            circle(gold,x,y,r*ratio,thick)
        for k in range(32):
            a = k*pi/16
            u,v = cos(a),sin(a)
            if k%4==0:
                jewel(gold,x+.815*r*u,y+.815*r*v,r*.065)
            else:
                line(gold,[(x+.78*r*u,y+.78*r*v),(x+.85*r*u,y+.85*r*v)],2)
        # Heraldic marks, cut by hand on the same radial grid.
        def trace(*pts, weight=4):
            line(gold,[(x+u*r,y+v*r) for u,v in pts],weight)
        mark=index%4
        if mark == 0:  # hanging scales
            trace((0,-.55),(0,.48),weight=7)
            trace((-.45,-.22),(0,-.3),(.45,-.22))
            for side in (-1,1):
                u=side*.37
                trace((u-.17,.13),(u,-.22),(u+.17,.13),(u,.24),(u-.17,.13),(u+.17,.13))
            trace((-.24,.49),(.24,.49))
            jewel(gold,x,y-r*.49,r*.09)
        elif mark == 1:  # eye and sun
            trace((-.58,0),(0,-.3),(.58,0),(0,.3),(-.58,0))
            jewel(gold,x,y,r*.15)
            for i in range(6):
                a=(i+1)*pi/7
                for d in (-1,1):
                    trace((.4*cos(a),d*.39*sin(a)),(.59*cos(a),d*.59*sin(a)),weight=3)
        elif mark == 2:  # spired crown
            trace((-.44,.17),(-.53,-.25),(-.21,-.04),(0,-.47),(.21,-.04),(.53,-.25),(.44,.17),(-.44,.17),weight=6)
            trace((-.36,.32),(.36,.32))
            jewel(gold,x,y,r*.08)
        else:
            for i in range(8):
                a=i*pi/4
                def point(u,v):
                    return u*cos(a)-v*sin(a),v*cos(a)+u*sin(a)
                trace(point(.1,0),point(.36,.105),point(.62,0),point(.36,-.105),point(.1,0))
        for d in (-1,1):
            edge=w/2-44
            if edge<r+25: continue
            for z in (-5,5):
                line(gold,[(x+d*(r+7),y+z),(x+d*(edge-14),y+z)],2)
            jewel(gold,x+d*(edge-10),y,6)

    # Stepped key borders with corner lozenges.
    for d,thick in [(7,3),(13,1),(23,3)]:
        k=17 if small else 24
        x,y=w-d,h-d
        line(gold,[(d+k,d),(x-k,d),(x,d+k),(x,y-k),(x-k,y),(d+k,y),(d,y-k),(d,d+k),(d+k,d)],thick)
    for x in (24,w-24):
        for y in (24,h-24):
            jewel(gold,x,y,6)
    if small:
        row(h*.5,3 if index%2==0 else 4,44,2,gold)
        for y in (h*.5-39,h*.5+39):
            line(gold,[(64,y),(w-64,y)],2)
            jewel(gold,w/2,y,4)
    elif wide:
        row(h*.5,13,72,5,gold)
        for x in (65,w-65):
            jewel(gold,x,h/2,13)
    else:
        big=index<4
        seal(w/2,h*.257,95 if big else 69 if index<8 else 59)
        row(h*.54,7,59,1,gold)
        y=h*.64
        line(gold,[(54,y),(w-54,y)],3)
        jewel(gold,w/2,y,7)
        row(h*.725,10,39,12,cut)
        if big:
            row(h*.816,9,40,4,cut)
            row(h*.9,6,36,19,gold)
        else:
            row(h*.86,7,40,6,cut)

    def noise(a,b):
        values=rng.standard_normal((b,a)).astype('f')
        return np.asarray(Image.fromarray(values).resize((w,h),Image.Resampling.BICUBIC))
    def blur(mask,r):
        return np.asarray(mask.filter(ImageFilter.GaussianBlur(r)),dtype=float)/255
    def rgb(v):
        return v[...,None]
    fine=noise(w,h)
    pores=noise(w//3,h//3)
    clouds=noise(6,7)
    veins=noise(27,30)
    drips=noise(w//7,6)
    y,x=np.mgrid[:h,:w]
    edge=np.clip(np.minimum.reduce((x,y,w-x,h-y))/29,0,1)
    mottling=clouds*11+pores*8+veins*8+fine*8+drips*3
    chips=np.clip((veins+pores*.8+fine*.65-2)*.75,0,1)
    patina=np.clip((clouds+noise(17,17)+drips*.3-.7)*.53,0,1)
    base=[69,62,52] if small else [[83,73,65],[85,87,81],[71,74,71],[100,91,79]][index%4]
    stone=base+rgb(mottling-30*(1-edge)-chips*33)+rgb(patina)*[-24,7,5]
    carving=blur(layers[0],.36)
    leaf=blur(layers[1],.36)
    raised=blur(layers[1],1.3)-blur(layers[0],1.5)
    dy,dx=np.gradient(raised)
    pigment=[221,182,117]+rgb(veins*11+pores*12+fine*9-55*chips)+rgb(patina)*[-68,-24,-4]
    stone+=rgb(carving)*(np.array([191,178,150])-stone)
    stone+=rgb(leaf)*(pigment-stone)
    stone+=rgb((dy+.56*dx)*267-72*blur(layers[1],3)*(1-leaf)-57*blur(layers[0],4)*(1-carving))
    # Duplicate edge pixels around each panel so distant mip levels stay clean.
    panel=np.pad(np.clip(stone,6,250).astype('uint8'),((12,12),(12,12),(0,0)),mode='edge')
    atlas.paste(Image.fromarray(panel),(left,top))


for i in range(4):
    tile(i,i*512,0,512,664)
    tile(i+4,i*512,664,512,512)
    tile(i+8,i*512,1176,512,448)
for i in range(2):
    tile(i+12,i*1024,1624,1024,232)
for i in range(8):
    tile(i+14,i*256,1856,256,192)
atlas.save(Path('Assets/DakaDakaCryptDemo/CryptInscriptions.png'))
