"""Generate the seamless sRGB dry bone material, one 36 cm repeat."""
import numpy as np
from PIL import Image

rng = np.random.default_rng(7053)
n = 512
y,x = np.mgrid[:n,:n]/n


def noise(u,v):
    a = rng.standard_normal((v,u))
    i,j = np.floor(u*x).astype(int),np.floor(v*y).astype(int)
    t,s = u*x-i,v*y-j
    t,s = t*t*(3-2*t),s*s*(3-2*s)
    def row(k):
        return a[k,i]*(1-t)+a[k,(i+1)%u]*t
    return row(j)*(1-s)+row((j+1)%v)*s


bloom = noise(6,7)*.6 + noise(19,23)*.38 + noise(49,43)*.27
grain = noise(185,42)*.34 + noise(83,23)*.28 + noise(330,274)*.33
stain = np.clip((bloom+.15)*.85,0,1)
pits = np.maximum(0,noise(164,159)-1.12)**1.4
# Broken, tapering hairlines. Keep all noise fields periodic across the seam.
seam = abs(noise(7,9)+.13*noise(31,35)+.052*noise(66,72)+.031*grain)
cracks = np.maximum(0,1-seam*34)*np.clip(noise(9,8)*1.5,0,1)
albedo = np.array([233.,220.,194.]) - stain[...,None]*[41,57,66]
albedo += (grain*17-pits*32-cracks*94+noise(39,44)*5)[...,None]
Image.fromarray(np.clip(albedo,0,255).astype('uint8')).save('Assets/DakaDakaCryptDemo/CryptBone.png')

