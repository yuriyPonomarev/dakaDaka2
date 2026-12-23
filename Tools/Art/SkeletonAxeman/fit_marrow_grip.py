"""Fit both Marrow hands to the existing Axeman's axe, preserving the world-space blade.
Run via Invoke-Blender.ps1 after fit_marrow. Pass --apply to write a verified result.
"""
import json,sys,math,hashlib,tempfile
from pathlib import Path
import numpy as np
from mathutils import Matrix, Vector, Quaternion, Euler
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path('Tools/Art/SkeletonMotion').resolve()))
import fit_marrow as fm

path=fm.fbx('SkeletonAxeman')
base=Path('SourceArt/Original/SkeletonAxeman')
proof=Path('Logs/acceptance/roster-motion-1222/axe')
grips=json.loads((base/'SkeletonAxeman.json').read_text())['finger_grip']
T,R,S=b'Lcl Translation',b'Lcl Rotation',b'Lcl Scaling'
# Great Axe local-to-bind, fitted by least squares over its 880 vertices.
A=Matrix([[.0913392,.04044223,-.99499819,-.12262872],[-.24747464,-.96690737,-.06201801,-.07245575],[-.96457939,.25190139,-.07830818,1.03804541],[0,0,0,1]])

def read(f):
    global root,version,g,cl,p,t,rest,idx,keys,parent
    root,version,g,cl=fm.read(f)
    p,t=fm.mesh(g)
    rest={n:Matrix(np.array(fm.val(c,'Transform')).reshape(4,4).T).inverted() for n,c in cl.items()}
    idx={n:np.array(fm.val(c,'Indexes')) for n,c in cl.items()}
    obj={o.props[0]:o for o in fm.get(root,'Objects').elems}
    cn=[c.props[1:] for c in fm.get(root,'Connections').elems]
    children={}
    parent={}
    for i,j,*tail in cn:
        children.setdefault(j,[]).append(i)
        if i in obj and j in obj and obj[i].id==obj[j].id==b'Model' and fm.title(obj[i]) in cl and fm.title(obj[j]) in cl:
            parent[fm.title(obj[i])]=fm.title(obj[j])
    links={i:(fm.title(obj[j]),k) for i,j,k in (v for v in cn if len(v)==3) if j in obj and obj[j].id==b'Model'}
    keys={}
    for i,o in obj.items():
        if o.id!=b'AnimationStack':continue
        name=fm.title(o).split('|')[-1]
        keys[name]={}
        for m in children[i]:
            for n in children[m]:
                if n not in links:continue
                bone,prop=links[n]
                if bone not in rest:continue
                keys[name][bone,prop]=[obj[c] for c in children[n]]
    return keys

def values(curves):
    return np.array([fm.val(c,'KeyValueFloat') for c in curves]).T

def poses(clip):
    tracks={k:values(v) for k,v in keys[clip].items()}
    poses=[]
    for i in range(len(tracks['Hips',R])):
        world={}
        for k in rest:
            local=Euler(np.deg2rad(tracks[k,R][i]),'XYZ').to_matrix().to_4x4()
            local.translation=Vector(tracks[k,T][i])
            world[k]=world[parent[k]]@local if k in parent else local
        poses.append(world)
    return poses

def handspace(world,side):
    h=world['Hand_'+side].translation
    f=(world['Middle1_'+side].translation-h).normalized()
    x=(world['Index1_'+side].translation-world['Little1_'+side].translation).normalized()
    x=(x-f*f.dot(x)).normalized()
    n=f.cross(x) if side=='R' else x.cross(f)
    m=Matrix((f,x,n)).transposed().to_4x4()
    m.translation=h.copy()
    return m

def axeframe(world):
    return world['Axe']@rest['Axe'].inverted()@A

read(path)
def centre(s):
    return Vector((.109,0,-.031)) if s=='L' else Vector((.111,0,-.033))

def aim(axes,old,target):
    return (old.rotation_difference(target).to_matrix()@axes.to_3x3()).to_4x4()

def unit(d):
    return d.normalized()

def position(world,s):
    frame=handspace(world,s)
    axe=axeframe(world)
    d=axe.col[2].xyz.normalized()
    f=frame.col[0].xyz.normalized()
    f=unit(f-d*f.dot(d))
    n=f.cross(d) if s=='R' else d.cross(f)
    pos=frame@Vector(grips[s+'_relation']['centre_hf'])
    slide=.335 if s=='R' else (pos-axe.translation).dot(d)
    m=Matrix((f,d,n)).transposed()
    h=axe.translation+d*slide-m@centre(s)
    shoulder=world['UpperArm_'+s].translation
    return h,m,slide,shoulder

def digitposes(side):
    # Local finger rotations are constant through a secure grip, even as the leading fist slides.
    axes=handspace(rest,side)
    off=centre(side)
    out={}
    for finger in ('Index','Middle','Ring','Little','Thumb'):
        thumb=finger=='Thumb'
        num=2 if thumb else 3
        name=finger+'1_'+side
        pos=axes.inverted()@rest[name].translation
        for i in range(1,num+1):
            k=finger+str(i)+'_'+side
            rm=axes.inverted()@rest[k]
            # Each phalanx runs tangent to the handle padded by the finger radius.
            delta=pos-off
            r=math.hypot(delta.x,delta.z)
            radius=(.0205 if side=='R' else .018)+([.009,.008,.007] if not thumb else [.011,.01])[i-1]
            x,y=delta.x/r,delta.z/r
            sign=1 if not thumb else -1
            cosa=min(.997,radius/r)
            sina=math.sqrt(max(0,1-cosa*cosa))
            v=unit(Vector((-sina*x+sign*cosa*y, -.24 if thumb else 0, -sina*y-sign*cosa*x)))
            rot=aim(rm,rm.col[1].xyz,v)
            rot.translation=pos
            out[k]=rot
            if i<num:
                nxt=finger+str(i+1)+'_'+side
                pos=rot@rest[k].inverted()@rest[nxt].translation
    return out

fingers={s:digitposes(s) for s in 'LR'}

def solve(world,side,twist,offset=0):
    clav,a,b,h=(k+'_'+side for k in ('Shoulder','UpperArm','LowerArm','Hand'))
    wrist,basis,slide,shoulder=position(world,side)
    wrist+=basis.col[1].xyz*offset
    elbow,orig=world[b].translation,world[h].translation
    l1,l2=(elbow-shoulder).length,(orig-elbow).length
    solved={}

    # Ease the clavicle forward just before full extension to keep some elbow bend.
    length=(wrist-shoulder).length
    over=length-(l1+l2-.024)
    if over>0 and side=='L':
        # The lead fist already travels along the handle. Start this slide a little
        # earlier in the rising cut instead of pulling the arm out of the socket.
        reach=length-over*over/(over+.014)
        d=basis.col[1].xyz
        u=shoulder-wrist
        parallel=u.dot(d)
        available=math.sqrt(reach**2-(u-d*parallel).length_squared)
        wrist+=d*(parallel-math.copysign(available,parallel))
    elif over>0:
        reach=length-over*over/(over+.014)
        pivot=world[clav].translation
        v,goal=shoulder-pivot,wrist-pivot
        cosine=(v.length_squared+goal.length_squared-reach**2)/(2*v.length*goal.length)
        if cosine>1:
            raise ValueError((side,cosine,over,length))
        rotation=Quaternion(unit(v.cross(goal)),v.angle(goal)-math.acos(cosine))
        solved[clav]=aim(world[clav],v,rotation@v)
        solved[clav].translation=pivot
        shoulder=pivot+rotation@v

    # Transport the original elbow plane to the corrected upper arm and wrist line.
    old=world[a].translation
    oldaxis,axis=unit(orig-old),unit(wrist-shoulder)
    pole=unit(elbow-old-oldaxis*oldaxis.dot(elbow-old))
    pole=oldaxis.rotation_difference(axis)@pole
    length=(wrist-shoulder).length
    along=(length**2+l1*l1-l2*l2)/(2*length)

    f=basis.col[0].xyz
    radius=math.sqrt(l1*l1-along*along)
    if twist is None:
        return ((length-along)*axis.dot(f)/l2, -radius*pole.dot(f)/l2, -radius*axis.cross(pole).dot(f)/l2)
    pole=Quaternion(axis,twist)@pole
    bend=shoulder+axis*along+pole*math.sqrt(l1*l1-along*along)
    solved[a]=aim(world[a],elbow-old,bend-shoulder)
    solved[a].translation=shoulder
    solved[b]=aim(world[b],orig-elbow,wrist-bend)
    solved[b].translation=bend
    palm=basis.to_4x4()
    palm.translation=wrist
    solved[h]=palm@handspace(rest,side).inverted()@rest[h]
    for k,m in fingers[side].items():
        solved[k]=palm@m
    return solved


def elbow_curves(clip,frames):
    # Choose the least elbow movement that relieves over-flexion. Penalize sudden
    # changes along the whole arc to avoid flipping between equivalent solutions.
    out={}
    angles=np.deg2rad(np.arange(-100,101,2))
    velocity=2.3*(angles[:,None]-angles[None,:])**2
    for side in 'LR':
        count=8 if side=='L' and clip=='Death' else len(frames)
        coeff=np.array([solve(w,side,None) for w in frames[:count]])
        cosbend=coeff@np.array([np.ones_like(angles),np.cos(angles),np.sin(angles)])
        cost=np.maximum(0,.37-cosbend)**2+.032*angles**2
        score=cost[0]
        prev=[]
        for row in cost[1:]:
            m=score[:,None]+velocity
            prev.append(m.argmin(axis=0))
            score=row+m.min(axis=0)
        index=[score.argmin()]
        for step in reversed(prev):
            index.append(step[index[-1]])
        out[side]=np.convolve(np.pad(angles[index[::-1]],2,mode='edge'),np.array([1,4,6,4,1])/16,'valid')
    return out


# In Cleave the shaft rotates 35 degrees in a single frame. A small roll and
# slide of the lead fist keep the FK interpolation close to the right-hand arc.
# First sample is frame 62. Values are pole angle, slide in mm, upper and lower
# arm rolls in degrees. The surrounding frames hold zero offsets.
CLEAVE_ARC=[
    (-2.3,-14.8,-5.1,-1.5),
    (-6.1,-25.8,-.5,-7),
    (-10.1,-36.4,9.1,-13.1),
    (-10.1,-45.4,21,-10.8),
    (-.3,-51.8,19.5,10.8),
    (13.2,-45.6,16.4,32.8),
    (11.5,-34.4,21.2,27.7),
    (8,-21.8,14.7,18.3),
    (4.1,-10,6.8,8.7),
]

def bake(clip,frames):
    twists=elbow_curves(clip,frames)
    changes={}
    previous={}
    for i,w in enumerate(frames):
        # Left hand is released in the first 8 frames of the original death take.
        t=min(1,i/8) if clip=='Death' else 0
        release=t*t*(3-2*t)
        new=w.copy()
        for side in 'LR':
            if clip=='Cleave' and side=='L' and 62<=i<=70:
                pole,slide,upper,lower=CLEAVE_ARC[i-62]
                new.update(solve(w,side,twists[side][i]+math.radians(pole),slide/1000))
                for k,angle in [('UpperArm_L',upper),('LowerArm_L',lower)]:
                    new[k]=new[k]@Matrix.Rotation(math.radians(angle),4,'Y')
            elif release<1 or side=='R':
                new.update(solve(w,side,twists[side][i]))
        # Axe is a child of the lower fist. Recompute its local pose to keep the blade fixed.
        for k in ['Axe']+[n+'_'+s for n in ('Shoulder','UpperArm','LowerArm','Hand') for s in 'LR']+list(fingers['L'])+list(fingers['R']):
            local=new[parent[k]].inverted()@new[k]
            if release and k.endswith('_L'):
                old=w[parent[k]].inverted()@w[k]
                local=local.to_quaternion().slerp(old.to_quaternion(),release).to_matrix()
            eu=local.to_euler('XYZ',previous[k]) if k in previous else local.to_euler('XYZ')
            previous[k]=eu
            changes.setdefault((k,R),[]).append(np.rad2deg(eu))
            if k=='Axe':
                changes.setdefault((k,T),[]).append(tuple(local.translation))
    for kp,arr in changes.items():
        for curve,axis in zip(keys[clip][kp],np.array(arr).T):
            fm.replace(curve,'KeyValueFloat',axis)


from mathutils.bvhtree import BVHTree
def probes():
    out={}
    for k,j in idx.items():
        remap=np.full(len(p),-1)
        remap[j]=np.arange(len(j))
        tri=remap[t]
        poly=tri[(tri>=0).all(axis=1)]
        out[k]=(np.c_[p[j],np.ones(len(j))]@np.array(rest[k].inverted()).T,poly.tolist())
    return out

def overlaps(w,probes):
    data={}
    def geom(k):
        if k not in data:
            pos,tri=probes[k]
            verts=(pos@np.array(w[k]).T)[:,:3]
            data[k]=(verts.min(0),verts.max(0),verts,tri)
        return data[k]
    trees={}
    def tree(k):
        if k not in trees:
            v,t=geom(k)[2:]
            trees[k]=BVHTree.FromPolygons(v.tolist(),t,all_triangles=True)
        return trees[k]
    arms={s:[k+'_'+s for k in ('UpperArm','LowerArm','Hand')]+list(fingers[s]) for s in 'LR'}
    for first,second in [(['Axe'],[k for k in probes if k!='Axe' and not k[-3].isdigit()]),(arms['L'],arms['R'])]:
        b=tuple(np.array([geom(k)[i] for k in second]) for i in [0,1])
        for a in first:
            low,high=geom(a)[:2]
            for j in np.flatnonzero(((b[0]<high)&(b[1]>low)).all(1)):
                k=second[j]
                if tree(a).overlap(tree(k)):
                    yield a+'/'+k

def half_pose(a,b):
    # Approximate Unity's rigid interpolation in parent space between the 60 Hz samples.
    w={}
    for k in rest:
        ma,mb=a[k],b[k]
        if k in parent:
            ma=a[parent[k]].inverted()@ma
            mb=b[parent[k]].inverted()@mb
        local=ma.lerp(mb,.5)
        w[k]=w[parent[k]]@local if k in parent else local
    return w

def audit(clip,source,frames,geometry):
    measures={'keys':[],'between':[]}
    collisions={}
    old=[]
    for i,w in enumerate(frames):
        axe0=axeframe(source[i])
        for k in 'LR':
            if clip=='Death' and i>0 and k=='L':continue
            palm=handspace(source[i],k)
            pos=palm@Vector(grips[k+'_relation']['centre_hf'])
            old.append((k,1000*(pos-axe0.translation).cross(axe0.col[2].xyz).length))
        samples=[('keys',w,i,axe0)]
        if i:
            samples.append(('between',half_pose(frames[i-1],w),i-.5,axeframe(half_pose(source[i-1],source[i]))))
        for mode,pose,j,orig in samples:
            axe=axeframe(pose)
            delta=max(((axe@v)-(orig@v)).length for v in blade)
            for s in 'LR':
                if clip=='Death' and s=='L' and j>0:continue
                palm=handspace(pose,s)
                offset=palm@centre(s)-axe.translation
                axis=unit(axe.col[2].xyz)
                deg=abs(math.degrees(axis.angle(palm.col[0].xyz))-90)
                measures[mode].append((s,j,1000*offset.cross(axis).length,deg,1000*offset.dot(axis),1000*delta))
            for pair in overlaps(pose,geometry):
                collisions.setdefault(pair,[]).append(j)
    result={'samples60Hz':len(frames),'contactFrames120Hz':collisions}
    for mode,d in measures.items():
        stats={}
        for side in 'LR':
            rows=np.array([r[1:] for r in d if r[0]==side])
            if not len(rows):continue
            stats[side]={
                'originalOffsetMm':max(y for x,y in old if x==side),
                'offsetMm':rows[:,1].max(),'offsetFrame':rows[rows[:,1].argmax(),0],
                'angleErrorDeg':rows[:,2].max(),'angleFrame':rows[rows[:,2].argmax(),0],
                'axialMm':[rows[:,3].min(),rows[:,3].max()],
                'bladeDeltaMm':rows[:,4].max()}
            if mode=='keys':
                assert rows[:,1].max()<.01 and rows[:,2].max()<.01 and rows[:,4].max()<.01
        result[mode]=stats
    print(clip,'offset/angle/blade (mm/deg/mm)',
          [np.round(np.max([r[2:] for r in v],axis=0)[[0,1,3]],4) for v in measures.values()],
          list(collisions),flush=True)
    return result

def original_poses(folder):
    # Read motion from the same version as fit_marrow. Always retain current Marrow
    # mesh, bind transforms, links, weights and all animation outside the arm chains.
    import subprocess
    tmp=folder/'source.fbx'
    tmp.write_bytes(subprocess.check_output(['git','cat-file','blob',fm.base+':'+path.as_posix()]))
    read(tmp)
    original={clip:poses(clip) for clip in keys}
    read(path)
    assert set(keys)==set(original)
    return original

with tempfile.TemporaryDirectory() as work:
    folder=Path(work)
    source=original_poses(folder)
    blade=[Vector(x) for x in np.c_[p[idx['Axe']],np.ones(len(idx['Axe']))]@np.array(A.inverted()).T]
    blade=[x.xyz for x in blade]
    for clip in keys:
        bake(clip,source[clip])
    saved=root
    with fm.encode_bin.FBXElem.enable_multithreading_cm():
        tree=fm.encode(root)
    result=folder/'result.fbx'
    fm.encode_bin.write(str(result),tree,version)
    read(result)
    for block in ('Objects','Connections'):
        assert fm.get(saved,block)==fm.get(root,block)
    geometry=probes()
    report={clip:audit(clip,source[clip],poses(clip),geometry) for clip in keys}
    proof.mkdir(exist_ok=True,parents=True)
    digest=hashlib.sha256(result.read_bytes()).hexdigest()
    (proof/'grip.json').write_text(json.dumps({'sha256':digest,'clips':report},indent=2))
    if path.read_bytes()==result.read_bytes():
        print('Verified',path)
    elif '--apply' in sys.argv:
        assert hashlib.sha256(path.read_bytes()).hexdigest() in {
            'a9bbc8bd197b2ed7924c454dad5abe42788b49c4f40fe45636f1849e42cc9f38',
            'b9bad19d1c24fb04008092bc28a6017dc005e97d1a843889d12207e0a245b664'}
        cleave=report['Cleave']
        assert cleave['between']['L']['offsetMm']<7.8
        assert set(cleave['contactFrames120Hz'])=={'Axe/Hips'}
        path.write_bytes(result.read_bytes())
        print('Updated',path)
