"""Fit Marrow Guard's bare anatomy to the six existing v4 costumes.
Run with Blender 5.2 from the project root. Only rewrite the anatomy streams
of the original FBX, keeping animation curves, bind poses, sockets and cloth.
"""
import bpy
import sys
import json
import tempfile
import subprocess
from pathlib import Path
import numpy as np
from mathutils import Vector
from io_scene_fbx import parse_fbx, encode_bin

src = Path('SourceArt/Original')
assets = Path('Assets/Emberdelve/Art/Models/Original')
counts = dict(SkeletonAxeman=9255, SaltmarshArcher=9570, BellKeeperTailored=9570,
              EmberKeeper=4917, TempleWidow=5729, OathbrokenKnight=9570)
base = '1287cd15e079dafbb16bec83e7159f68d16de809'
def fbx(n):
    return assets/n/(n+('-GreatSword' if n=='OathbrokenKnight' else '')+'.fbx')

def anatomy():
    # Use the same construction as the master, before its costume and studio.
    folder = src/'MarrowGuard'
    build = folder/'build.py'
    scope = {'__file__':str(build.resolve())}
    exec(build.read_text().split('mode=sys.argv')[0], scope)
    exec((folder/'finish.py').read_text().split('mode=sys.argv')[0], scope)
    mesh = scope['mesh']
    points = np.array([v.co[:] for v in mesh.vertices])*1000
    tri = np.array([list(p.vertices) for p in mesh.polygons])
    colors = np.array([mesh.materials[p.material_index].name for p in mesh.polygons])
    keys = np.array([next(iter(w)) for w in scope['weights']])
    assert all(len(w)==1 for w in scope['weights'])
    old = {k:np.array([a[:],b[:]])*1000 for k,(a,b,_) in scope['bones'].items()}
    bpy.ops.wm.open_mainfile(filepath=str((src/'SkeletonAxeman/SkeletonAxeman-Animated.blend').resolve()),load_ui=False)
    rig = bpy.data.objects['Skeleton_v4']
    dest = {b.name:np.array([b.head_local[:],b.tail_local[:]])*1000 for b in rig.data.bones}
    fitted = points.copy()
    def along(p, start, end, radius):
        u,v = start[1]-start[0],end[1]-end[0]
        r = np.array(Vector(u).rotation_difference(Vector(v)).to_matrix())
        w = (p-start[0])@u/(u@u)
        return end[0]+np.outer(w,v)+radius*(p-start[0]-np.outer(w,u))@r.T
    for k in sorted(set(keys)):
        take = np.where(keys==k)[0]
        p = points[take]
        x,y,z = p.T
        side = k[-2:]
        s = 1 if side=='_L' else -1
        if k in ('Head','Jaw'):
            q = (p-[0,-44,1656])*[.94,.965,1.005]+[0,8,1691]
        elif k in ('Hips','Spine','Chest','Neck'):
            # Maintain a continuous vertebral column through the changed waist.
            zz = np.interp(z,[860,976,1085,1170,1260,1490,1538,1690,1750],
                             [989,1070,1166,1242,1320,1558,1614,1712,1752])
            q = np.stack((x*(.96 if k=='Hips' else .827), y*.87+
                np.interp(z,[980,1090,1260,1510,1690],[-4,-17,-15,-9,48]),zz),axis=1)
            if k=='Spine':
                # The v4 waist pivots are above the last lumbar discs. Extend
                # their ends inside the adjacent vertebrae for deep bends.
                q[:,2] += np.interp(z,[1090,1170,1272],[-12,0,38])
        elif k.startswith('Shoulder'):
            q = p*[.86,.87,.96]+[0,-2,128]
        elif k.startswith(('Foot','Toes')):
            advance = np.clip((12-y)/210,0,1)
            q = np.stack(((x*s-157)*.96*s+s*(74+46*advance),y*.9,z*.99),axis=1)
        elif k.startswith('Hand'):
            # On v4 the palms are rotated and the thumb starts further from
            # the wrist. Fit each metacarpal to its own knuckle.
            q = p.copy()
            palm = dest[k][0]+[s*10,-11,-10]
            joint = old[k][0]+[0,-8,-9]
            q[:40] = (p[:40]-joint)*[1.04,1,1]+palm
            assert len(p)==40+4*18, len(p)
            for i,f in enumerate(['Index','Middle','Ring','Little']):
                a = slice(40+18*i,58+18*i)
                tip = f+'1'+side
                q[a] = along(p[a], np.stack([p[a][:6].mean(0),old[tip][0]]),
                             np.stack([palm+[s*(1.5-i)*14,0,-6],dest[tip][0]]),1)
            # Bridge the larger thenar of this rig with the same tapered shaft.
            extra = along(p[40:58], np.stack([p[40:46].mean(0),old['Index1'+side][0]]),
                          np.stack([palm+[s*15,-4,1],dest['Thumb1'+side][0]]),1.2)
            sel = np.isin(tri,take[40:58]).all(1)
            tri = np.vstack([tri,tri[sel]-take[40]+len(fitted)])
            colors = np.r_[colors,colors[sel]]
            fitted = np.vstack([fitted,extra])
            keys = np.r_[keys,np.repeat(k,18)]
        else:
            a,b = old[k].copy(),dest[k].copy()
            if k.startswith('LowerArm'):
                a[1] = old['Hand'+side][0]
            if k.startswith('LowerLeg'):
                b[1] = dest['Foot'+side][0]
            q = along(p,a,b,.89 if k.startswith(('Upper','Lower')) else .96)
        fitted[take] = q
        if k=='Spine':
            # The first three lumbar vertebrae are below the v4 waist pivot.
            # Keep their rigid shells on the pelvic side of the joint.
            assert len(take)==5*38
            keys[take[:114]]='Hips'
            fitted[take[76:114],2]+=np.clip((z[76:114]-1163)*.48,0,17)
            fitted[take[114:152],2]-=np.clip((1235-z[114:152])*.48,0,17)
    return fitted*.001,tri,colors,keys

def get(node, key):
    return next((e for e in node.elems if e.id == key.encode()), None)

def val(node,key):
    return get(node,key).props[0]

def title(node):
    return node.props[1].split(b'\0')[0].decode()

def read(path):
    root,version = parse_fbx.parse(str(path))
    objects = get(root,'Objects').elems
    by_id = {node.props[0]:node for node in objects}
    body, = [node for node in objects if node.id == b'Geometry'
             and title(node).startswith('AnatomicalSkeleton')]
    links = [node.props[1:3] for node in get(root,'Connections').elems
             if node.props[0] == b'OO']
    def children(node):
        return [by_id[a] for a,b in links if b == node.props[0]]
    skin, = [k for k in children(body) if k.id == b'Deformer']
    clusters = {title(children(k)[0]):k for k in children(skin)}
    return root,version,body,clusters

def encode(node):
    out = encode_bin.FBXElem(node.id)
    kinds = dict(B="bool",C="char",Z="int8",Y="int16",I="int32",L="int64",
                 F="float32",D="float64",R="bytes",S="string",i="int32_array",
                 l="int64_array",f="float32_array",d="float64_array",b="bool_array",c="byte_array")
    for kind, data in zip(node.props_type,node.props):
        getattr(out,'add_'+kinds[chr(kind)])(data)
    out.elems = [encode(c) for c in node.elems]
    return out

def replace(node,key,x):
    import array
    data = get(node,key).props
    data[0] = array.array(data[0].typecode,np.asarray(x).reshape(-1).tolist())

def mesh(g):
    v = np.array(val(g,'Vertices')).reshape(-1,3)
    t = np.array(val(g,'PolygonVertexIndex')).reshape(-1,3)
    assert (t[:,2]<0).all() and (t[:,:2]>=0).all()
    t[:,2] = ~t[:,2]
    return v,t

def update(n,g,cl,bare,pal):
    p,t,c,keys = bare
    if n=='EmberKeeper':
        # No underlying hand protruding through the staff mitten.
        keep = np.array([not(k.endswith('_R') and (k.startswith('Hand') or k[-3].isdigit())) for k in keys])
        face = keep[t].all(1)
        p,t,c,keys = p[keep],(keep.cumsum()-1)[t[face]],c[face],keys[keep]
    assert set(keys)<=set(cl)
    old,tri = mesh(g)
    cut = counts[n]
    assert title(g).startswith('AnatomicalSkeleton')
    assert np.allclose(old[:cut].max(0)[2],1.877,atol=.002)
    gear = (tri>=cut).all(1)
    assert ((tri>=cut).any(1)==gear).all()
    assert (len(old)==cut)==(not gear.any())
    full = np.vstack([p,old[cut:]])
    indices = np.vstack([t,tri[gear]-cut+len(p)])
    replace(g,'Vertices',full)
    loops = indices.copy()
    loops[:,2] = ~loops[:,2]
    replace(g,'PolygonVertexIndex',loops)
    edges = np.sort(np.stack([indices.ravel(),np.roll(indices,-1,axis=1).ravel()],1),axis=1)
    replace(g,'Edges',np.sort(np.unique(edges,axis=0,return_index=True)[1]))
    a,b,d = p[t].transpose(1,0,2)
    normals = np.cross(b-a,d-a)
    normals /= np.linalg.norm(normals,axis=1)[:,None]
    assert np.isfinite(normals).all()
    def layer(kind,prop,new,width):
        el = get(g,'LayerElement'+kind)
        if el is None:return
        assert val(el,'MappingInformationType')==b'ByPolygonVertex'
        key = 'ColorIndex' if kind=='Color' else prop+'Index'
        existing = np.array(val(el,prop)).reshape(-1,width)
        corners = np.array(val(el,key)).reshape(-1,3)[gear]
        allvalues = np.vstack([new,existing[corners.ravel()]])
        direct,ix = np.unique(allvalues,axis=0,return_inverse=True)
        replace(el,prop,direct)
        replace(el,key,ix)
    layer('Normal','Normals',normals.repeat(3,axis=0),3)
    uv = np.array([pal[k] for k in c])
    uv = uv[:,None,:2]+uv[:,None,2:]*np.array([[-1,-1],[1,-1],[0,1]])
    layer('UV','UV',uv.reshape(-1,2),2)
    layer('Color','Colors',np.ones((len(t)*3,4)),4)
    if (smooth:=get(g,'LayerElementSmoothing')):
        replace(smooth,'Smoothing',np.zeros(len(indices),np.int32))
    for k,node in cl.items():
        new = np.where(keys==k)[0]
        if not get(node,'Indexes'):
            assert not len(new),k
            continue
        idx = np.array(val(node,'Indexes'))
        wt = np.array(val(node,'Weights'))
        ix = np.r_[new,idx[idx>=cut]-cut+len(p)]
        if len(ix):
            replace(node,'Indexes',ix)
            replace(node,'Weights',np.r_[np.ones(len(new)),wt[idx>=cut]])
        else:
            node.elems[:] = [e for e in node.elems if e.id not in (b'Indexes',b'Weights')]
    return len(p),len(t),len(tri),len(indices)

def convert(n,bare,pal,folder,apply):
    path = fbx(n)
    original = folder/'base.fbx'
    original.write_bytes(subprocess.check_output(['git','cat-file','blob',base+':'+path.as_posix()]))
    root,v,g,cl = read(original)
    sizes = update(n,g,cl,bare,pal)
    result = folder/'output.fbx'
    with encode_bin.FBXElem.enable_multithreading_cm():
        tree = encode(root)
    encode_bin.write(str(result),tree,v)
    del tree
    check,_,g2,cl2 = read(result)
    # Round-trip all objects, including all keyframes and other equipment meshes.
    assert get(root,'Objects')==get(check,'Objects') and get(root,'Connections')==get(check,'Connections')
    vertices, triangles = mesh(g2)
    weights = np.zeros(len(vertices))
    for node in cl2.values():
        if get(node,'Indexes'):
            np.add.at(weights,val(node,'Indexes'),val(node,'Weights'))
    assert np.allclose(weights[:sizes[0]],1)
    print(n, sizes, 'full weight range',weights.min(),weights.max(),flush=True)
    if path.read_bytes() == result.read_bytes():
        print('Verified',path)
    elif path.read_bytes() != original.read_bytes():
        raise ValueError(f'{path} differs from both the base and the generated result')
    elif apply:
        path.write_bytes(result.read_bytes())
    return sizes

if __name__=='__main__':
    bare = anatomy()
    palette = json.loads((Path(__file__).parent/'roster_uv.json').read_text())
    with tempfile.TemporaryDirectory() as work:
        for name in counts:
            convert(name,bare,palette[name],Path(work),'--apply' in sys.argv)
