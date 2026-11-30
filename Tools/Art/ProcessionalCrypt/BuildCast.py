"""Bake the four original Meshy GLBs as textured static models for the crypt study."""
import json
import re
import struct
import uuid
import zlib
from pathlib import Path

import numpy as np
from PoseHands import ROOT, unit, write_mesh

STUDY = ROOT / 'Assets/DakaDakaCryptStudy'
OUT = STUDY / 'Cast'
SOURCES = ROOT / 'SourceArt/AI/Meshy/ProcessionalCast'
VERTEX = np.dtype([('pos','<f4',3), ('normal','<f4',3), ('color','u1',4), ('uv','<f4',2)])
# Each square is a distinct material, ordered from the bottom left in UV space.
PALETTE = [
    ('steel', (151,165,173)), ('iron', (77,83,88)), ('brass', (178,137,72)), ('mail', (91,96,99)),
    ('leather', (101,65,42)), ('boots', (69,48,39)), ('oxblood', (127,53,54)), ('linen', (148,131,102)),
    ('moss', (99,116,89)), ('hood', (65,79,70)), ('skin', (181,137,104)), ('bone', (193,183,150)),
    ('joint', (143,132,107)), ('wood', (131,94,62)), ('edge', (200,208,209)), ('grip', (106,71,52))]
TILE = {name:i for i,(name,_) in enumerate(PALETTE)}

def save_png(path, rgb):
    def chunk(key, data):
        return struct.pack('>I',len(data)) + key + data + struct.pack('>I',zlib.crc32(key+data))
    h,w,_ = rgb.shape
    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR',struct.pack('>2I5B',w,h,8,2,0,0,0)) +
                     chunk(b'IDAT',zlib.compress(b''.join(b'\0'+row.tobytes() for row in rgb),9)) + chunk(b'IEND',b''))

def paint_atlas():
    rng = np.random.default_rng(2711)
    rgb = np.empty((256,256,3),dtype=np.uint8)
    y,x = np.indices((64,64))
    for i,(name,base) in enumerate(PALETTE):
        flecks = rng.integers(0,100,(64,64))
        islands = rng.integers(-3,4,(16,16)).repeat(4,0).repeat(4,1)*2
        shade = islands + np.where(flecks>95,7,0)
        if name in ('steel','iron','brass','edge'):
            shade += 13*((x+2*y)%47==3)*(x%23<8) - 6*((x+2*y)%47==4)*(x%23<8)
        elif name == 'mail':
            shade += 16*((x+(y//3%2)*2)%5==0)*(y%3<2) - 12*(y%3==2)
        elif name in ('oxblood','linen','moss','hood'):
            shade += 4*(x%3==0) - 5*(y%3==0) + 7*((x+2*y)%17==0)
        elif name in ('leather','boots','wood','grip'):
            shade += 6*((x+y//5)%8<2) - 7*((x+y//4)%13==1)
            if name=='grip':
                shade += 12*((y+x//4)%9==1) - 17*((y+x//4)%9==2)
        elif name in ('bone','joint'):
            shade += 6*((x+y//9)%11==0) - 9*(flecks<4)
        row,col = 3-i//4,i%4
        rgb[row*64:row*64+64,col*64:col*64+64] = np.clip(np.array(base)+shade[:,:,None],0,255)
    return rgb

def read_glb(path):
    raw = path.read_bytes()
    size = struct.unpack_from('<I',raw,12)[0]
    doc = json.loads(raw[20:20+size])
    primitive = doc['meshes'][0]['primitives'][0]
    assert len(doc['nodes'])==1 and set(doc['nodes'][0]) <= {'mesh','name'} and primitive['mode']==4
    def values(index, columns):
        a = doc['accessors'][index]
        view = doc['bufferViews'][a['bufferView']]
        dtype = {5123:'<u2',5125:'<u4',5126:'<f4'}[a['componentType']]
        start = 28+size+view.get('byteOffset',0)+a.get('byteOffset',0)
        return np.frombuffer(raw,dtype,count=a['count']*columns,offset=start).reshape(-1,columns)
    pos = values(primitive['attributes']['POSITION'],3).astype(float)
    return pos,values(primitive['indices'],1).reshape(-1,3)

def classify(name, centers):
    x,y,z = centers.T
    ax = abs(x)
    bands = np.zeros(len(x),int)
    def paint(mask, tile):
        bands[mask] = TILE[tile]
    if name=='Sword':
        paint(y<.245,'steel')
        paint((y<.225)&(ax>.021),'edge')
        paint(y>=.245,'iron')
        paint((y>.282)&(y<.410),'grip')
        paint((y>.41)|(abs(y-.27)<.006),'brass')
    elif name=='Skeleton':
        bands.fill(TILE['bone'])
        paint((abs(y+.235)<.017)|(abs(y-.025)<.012)|(y<-.43),'joint')
    else:
        warrior = name=='Warrior'
        bands.fill(TILE['oxblood' if warrior else 'moss'])
        paint(y<-.22,'boots')
        paint((y>=-.22)&(y<-.13),'leather')
        paint(abs(y-.073)<.015,'leather')
        paint((y>.083)&(y<.215)&(ax<.098),'steel' if warrior else 'moss')
        paint((y>.193)&(y<.294),'iron' if warrior else 'hood')
        paint((ax>.20)&(y>.145)&(y<.305),'mail' if warrior else 'moss')
        paint((ax>.278)&(y>.145)&(y<.31),'leather')
        paint((ax>.365)&(y>.14)&(y<.315),'skin')
        paint(y>.293,'steel' if warrior else 'hood')
        paint((y>.30)&(y<.405)&(ax<.052)&(z>.033),'skin')
        if not warrior:
            paint((y>.27)&(ax>.105),'wood')
            paint((z<-.035)&(abs(x+.12*y)<.042),'leather')
        paint((abs(y-.073)<.012)&(ax<.02)&(z>.035),'brass')
    return bands

def face_uv(tri, normals, tiles):
    projection = np.argmax(abs(normals),axis=1)
    uv = tri[:,:,[0,1]].copy()
    uv[projection==0] = tri[projection==0][:,:,[2,1]]
    uv[projection==1] = tri[projection==1][:,:,[0,2]]
    # Project in rest space; keep both texel gutters even at extremities.
    uv = np.clip(uv+.5,.013,.987)
    uv = (np.stack((tiles%4,tiles//4),axis=1)[:,None,:] + (2+uv*60)/64)/4
    return uv

def pose_character(pos, name):
    p = pos.copy()
    x,y,z = pos.T
    sign = np.sign(x)
    shoulder = .109 if name!='Skeleton' else .091
    # Lower the outstretched arms into a relaxed guard pose, preserving the upper arms.
    angle = np.clip((abs(x)-shoulder)/.066,0,1)*np.clip((y-.10)/.06,0,1)*np.clip((.37-y)/.06,0,1)
    angle *= np.radians(58 if name=='Warrior' else 64)
    shoulder_y = .27
    dx,dy = abs(x)-shoulder,y-shoulder_y
    p[:,0] = sign*(shoulder+dx*np.cos(angle)+dy*np.sin(angle))
    p[:,1] = shoulder_y-dx*np.sin(angle)+dy*np.cos(angle)
    p[:,2] += .045*np.sin(angle)
    p[:,1] -= p[:,1].min()
    height = {'Warrior':1.84,'Archer':1.72,'Skeleton':1.79}[name]
    return p * [1,1,-1] * (height/np.ptp(p[:,1]))

def fit_sword(pos):
    base = np.array([.198,-.234,.403])+[.108,-.052,.014]
    axis = unit(np.array([.047,.164,.064]))
    wide = unit(np.cross(axis,[0.,0.,1.]))
    depth = np.cross(axis,wide)
    x,y,z = pos.T
    # Anchor the handle centre in the existing palm. Scale width separately from length.
    distance = np.interp(y,[-.476,.265,.35,.476],[.665,.181,.093,-.029])
    width = np.interp(y,[.245,.287,.303,.39,.425],[1.05,1.1,1.46,1.46,1.04])
    return base + distance[:,None]*axis + (x*width)[:,None]*wide + (z*width)[:,None]*depth

def build_mesh(name, source):
    pos,indices = read_glb(source)
    faces = pos[indices]
    normals = np.cross(faces[:,1]-faces[:,0],faces[:,2]-faces[:,0])
    valid = np.linalg.norm(normals,axis=1)>1.e-9
    faces,indices,normals = faces[valid],indices[valid],normals[valid]
    tiles = classify(name,faces.mean(1))
    uv = face_uv(faces,normals,tiles)
    posed = fit_sword(pos) if name=='Sword' else pose_character(pos,name)
    new_faces = posed[indices]
    # Both mappings reflect one coordinate relative to glTF; retain its index order for Unity.
    if name=='Sword':
        # [wide, -axis, depth] preserves handedness for this basis.
        new_faces = new_faces[:,[0,2,1]]
        uv = uv[:,[0,2,1]]
    flat = np.cross(new_faces[:,2]-new_faces[:,0],new_faces[:,1]-new_faces[:,0])
    flat /= np.maximum(1e-12,np.linalg.norm(flat,axis=1)[:,None])
    data = np.zeros(len(faces)*3,VERTEX)
    data['pos'] = new_faces.reshape(-1,3)
    data['normal'] = np.repeat(flat,3,axis=0)
    data['uv'] = uv.reshape(-1,2)
    data['color'] = [255,255,255,128]
    assert len(data)<65536 and np.isfinite(data['pos']).all()
    return data

def copy_meta(template, target, replacements=()):
    source = template.read_text(encoding='utf-8-sig')
    guid = uuid.uuid5(uuid.NAMESPACE_URL,'DakaDaka/ProcessionalCast/'+target.name).hex
    source = re.sub(r'(?m)^guid: \w+', 'guid: '+guid, source)
    for a,b in replacements:
        source = source.replace(a,b)
    target.write_text(source,encoding='utf8')
    return guid

def build():
    OUT.mkdir(exist_ok=True)
    copy_meta(STUDY/'Geometry.meta', STUDY/'Cast.meta')
    atlas = OUT/'CastPalette.png'
    save_png(atlas,paint_atlas())
    tex = copy_meta(STUDY/'ProcessionalStandard.png.meta',OUT/'CastPalette.png.meta',
                    [('enableMipMap: 1','enableMipMap: 0'),('textureCompression: 1','textureCompression: 0')])
    mat = (STUDY/'CryptPalette.mat').read_text().replace('m_Name: CryptPalette','m_Name: CastPalette')
    mat = re.sub(r'(fileID: 2800000, guid: )\w+',r'\g<1>'+tex,mat)
    (OUT/'CastPalette.mat').write_text(mat,encoding='utf8')
    copy_meta(STUDY/'CryptPalette.mat.meta',OUT/'CastPalette.mat.meta')
    template = STUDY/'Geometry/14_Iron_arming_sword.asset'
    for name in ('Warrior','Archer','Sword','Skeleton'):
        source, = SOURCES.glob('*/'+name+'.glb')
        asset = OUT/(name+'.asset')
        asset.write_text(template.read_text().replace('m_Name: '+template.stem,'m_Name: '+name),encoding='utf8')
        write_mesh(asset,build_mesh(name,source))
        copy_meta(Path(str(template)+'.meta'),Path(str(asset)+'.meta'))

if __name__=='__main__':
    build()
