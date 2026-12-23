"""Rebuild the ten Saltmarsh takes with the fitted v4 body. Blender 5.2, from repo root.
Use --apply after checking the dry run. The untouched bind and take IDs come from fit_marrow.base.
"""
import hashlib
import json
import subprocess
import tempfile
from math import sin, cos, pi, sqrt, radians, degrees
from pathlib import Path
import sys
import math
import bpy
import numpy as np
from mathutils import Matrix as M,Vector as V,Quaternion as Q
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path('Tools/Art/SkeletonMotion').resolve()))
import fit_marrow as fm
from fit_marrow import get,val,title
path=fm.fbx('SaltmarshArcher')
with tempfile.TemporaryDirectory() as work:
    src=Path(work)/'source.fbx'
    src.write_bytes(subprocess.check_output(['git','cat-file','blob',fm.base+':'+path.as_posix()]))
    tree,v,geo,clusters=fm.read(src)
palette=json.loads((Path(fm.__file__).parent/'roster_uv.json').read_text())
fm.update('SaltmarshArcher',geo,clusters,fm.anatomy(),palette['SaltmarshArcher'])
ob={o.props[0]:o for o in get(tree,'Objects').elems}
cn=[c.props for c in get(tree,'Connections').elems]
verts,tri=fm.mesh(geo)
folder=Path('SourceArt/Original/SaltmarshArcher')
bpy.ops.wm.open_mainfile(filepath=str((folder/'SaltmarshArcher-Game.blend').resolve()),load_ui=False)
rig=bpy.data.objects['Saltmarsh Archer']
bones=rig.data.bones
R={b.name:b.matrix_local.copy() for b in bones}
node_layer={a[1]:title(ob[a[2]]).split('|')[-1] for a in cn if a[2] in ob and ob[a[2]].id==b'AnimationLayer'}
node_prop={a[1]:(title(ob[a[2]]),a[3].decode().split(' ')[-1]) for a in cn if a[1] in node_layer and a[0]==b'OP'}
curves={(node_layer[a[2]],*node_prop[a[2]],'XYZ'.index(chr(a[3][-1]))):ob[a[1]] for a in cn if a[2] in node_prop and a[0]==b'OP'}

X,Y,Z=V((1,0,0)),V((0,1,0)),V((0,0,1))
P={k:r.translation for k,r in R.items()}
parent={b.name:b.parent.name for b in bones if b.parent}
def rot(yaw=0,lean=0,roll=0):
    return Q(Z,radians(yaw))@Q(X,radians(lean))@Q(Y,radians(roll))

def plane(up,back):
    z=up.normalized()
    x=back.cross(z).normalized()
    return M((x,z.cross(x),z)).transposed().to_quaternion()

def align(a,b,u,w):
    return plane(u,w)@plane(a,b).inverted()

def ramp(a,b,t):
    f=max(0,min(1,(t-a)/(b-a)))
    return f*f*(3-2*f)

def place(k,q,point):
    D[k]=M.Translation(point)@q.to_matrix().to_4x4()@M.Translation(-P[k])

def pivot(k,q):
    place(k,q,D[parent[k]]@P[k])

def pos(k):
    return D[k]@P[k]

def solve(a,b,c,target,pole,q):
    start=D[parent[a]]@P[a]
    upper,lower=P[b]-P[a],P[c]-P[b]
    x,y=upper.length,lower.length
    axis=(target-start).normalized()
    d=max(abs(x-y)+.003,min(x+y-.001,(target-start).length))
    h=(x*x-y*y+d*d)/(2*d)
    bend=(pole-axis*axis.dot(pole)).normalized()
    mid=start+axis*h+bend*sqrt(max(0,x*x-h*h))
    if a.startswith('UpperArm'):
        # Transport the elbow plane, not a shortest arc through the antipode.
        normal=axis.cross(bend)
        side=X if a.endswith('L') else -X
        pivot(a,align(upper,side,mid-start,normal))
        pivot(b,align(lower,side,start+axis*d-mid,normal))
    else:
        pivot(a,upper.rotation_difference(mid-start))
        pivot(b,lower.rotation_difference(start+axis*d-mid))
    pivot(c,q)

# Leather rings, string tips and arrow are separate rigid parts of one skin.
def center(a,n=5):
    return V(verts[a:a+n].mean(0))

def skin(k):
    return np.array(val(clusters[k],"Indexes"),int)

def palm(s):
    row=[P[n+'1_'+s] for n in ('Index','Middle','Ring','Little')]
    middle=sum(row,V())/4
    d=(middle-P['Hand_'+s]).normalized()
    u=row[0]-row[3]
    u=(u-d*u.dot(d)).normalized()
    return middle,d,u

mid,d,u=palm('L')
grip=mid-d*.007+d.cross(u)*.035
back=(-d+d.cross(u)*.16).normalized()
old=center(6530,144)
axis=center(6656,18)-center(6530,18)
low,high=center(6738),center(6748)
rest=low.lerp(high,(old-low).dot(axis)/(high-low).dot(axis))
correction=align(axis,rest-old,u,back)
ids=np.r_[skin('Hand_L'),skin('BowString')]
ids=ids[ids>=4956]
assert len(ids)==545 and max(ids)==6752
change=np.array(correction.to_matrix()).T
verts[ids]=(verts[ids]-old)@change+grip
fm.replace(geo,'Vertices',verts)
layer=get(geo,'LayerElementNormal')
normals=np.array(val(layer,'Normals')).reshape(-1,3)[np.array(val(layer,'NormalsIndex'))]
mask=np.isin(tri.ravel(),ids)
normals[mask]=normals[mask]@change
direct,idx=np.unique(normals,axis=0,return_inverse=True)
fm.replace(layer,'Normals',direct)
fm.replace(layer,'NormalsIndex',idx)
brace=(rest-old).length
tipoffset=center(6743)-P['BowString']
right,rd,ru=palm('R')
pinch=right+.026*rd-.034*rd.cross(ru)
print('Grip angle',degrees(axis.angle(d)),'->',degrees(u.angle(d)),'brace',brace)

# Curl each digit around the leather using its own segment lengths.
finger={}
for digit in ('Index','Middle','Ring','Little','Thumb'):
    origin=P[digit+'1_L'].copy()
    for i in range(1,3 if digit=='Thumb' else 4):
        k=digit+str(i)+'_L'
        seg=bones[k].tail_local-P[k]
        radial=origin-grip
        radial-=u*radial.dot(u)
        tangent=radial.cross(u).normalized()
        if digit=='Thumb':
            target=((d*.22+d.cross(u)-u*.15) if i==1 else (d-u*.36)).normalized()
        else:
            # Land on a 34.5 mm radius. The chord of each phalanx clears the wrap.
            inward=(radial.length_squared+seg.length_squared-.0345**2)/(2*radial.length*seg.length)
            target=tangent*sqrt(1-inward**2)-radial.normalized()*inward
        finger[k]=seg.rotation_difference(target)
        origin+=target*seg.length

# Curl over the string with the first two phalanges. At release the
# flexors relax while the wrist continues behind the cheek.
hook={}
rn=ru.cross(rd)
for name in finger:
    k=name[:-1]+'R'
    seg=bones[k].tail_local-P[k]
    if k.startswith('Thumb'):
        target=rd+.18*rn-.63*ru
    elif k[-3]=='1':
        rel=pinch-P[k]
        target=rel-ru*rel.dot(ru)+rd*.013-rn*.011
    elif k[-3]=='2':
        target=rn-(.88 if k.startswith('Middle') else .55)*rd
    else:
        target=-rd-.05*rn
    hook[k]=seg.rotation_difference(target.normalized())

from mathutils import Euler
from functools import lru_cache

@lru_cache(None)
def read_motion(name):
    # Snapshot all motion from the pre-rework FBX before baking any channels.
    keys={(b,p):np.array([val(curves[name,b,p,i],"KeyValueFloat") for i in range(3)]).T for b in R for p in ['Translation','Rotation']}
    n=len(keys["Hips","Translation"])
    rotkeys={k:np.radians(keys[k,"Rotation"]) for k in R}
    offset=val(curves[name,'Saltmarsh Archer','Translation',1],'KeyValueFloat')
    result=[]
    for f in range(n):
        matrices={}
        for k in R:
            local=M.Translation(V(keys[k,"Translation"][f]))@Euler(rotkeys[k][f],'XYZ').to_matrix().to_4x4()
            if k in parent:
                matrices[k]=matrices[parent[k]]@local
            else:
                matrices[k]=local
                local.translation.z+=offset[f]
        result.append({k:m@R[k].inverted() for k,m in matrices.items()})
    # Compute in armature space so rapid counter-rotation in a parent
    # never gets reintroduced as a pop in a child. Unwrap quaternion signs.
    qs=np.array([[m.to_quaternion() for m in row.values()] for row in result])
    for i in range(1,len(qs)):
        qs[i,(qs[i-1]*qs[i]).sum(1)<0]*=-1
    return qs,np.array([row['Hips']@P['Hips'] for row in result])

@lru_cache(None)
def source_frame(name,f):
    qs,roots=read_motion(name)
    end=len(qs)-1
    cyclic=name in ('Idle','Walk','Run','AimHold')
    sigma={'Attack':4.4,'Idle':6,'Aim':5,'DrawArrow':5,'AimHold':3,
           'Shoot':4,'Death':3.4,'Hit':2.8,'Run':1.1,'Walk':1.6}[name]
    offsets=np.arange(-15,16)
    indices=(f+offsets)%end if cyclic else np.clip(f+offsets,0,end)
    def weights(s):
        w=np.exp(-.5*(offsets/s)**2)
        return w/w.sum()
    # Less smoothing on the extremities to retain the planted intervals.
    w=weights(sigma)
    core=np.einsum('i,ijk->jk',w,qs[indices])
    limb=np.einsum('i,ijk->jk',weights(min(1.25,sigma)),qs[indices])
    orient={k:Q(core[i] if k in ('Hips','Spine','Chest','Neck','Head','Jaw') else limb[i]).normalized()
            for i,k in enumerate(R)}
    return orient,V(weights(min(1.5,sigma))@roots[indices])

def source_pose(name,f,last):
    q,p=source_frame(name,f)
    # Share exact poses at the boundaries of the four individual bow actions.
    start={'DrawArrow':('Idle',0),'Aim':('DrawArrow',164),'Shoot':('AimHold',0),
           'Attack':('Idle',0),'Hit':('Idle',0),'Death':('Idle',0)}
    end={'Aim':('AimHold',0),'Shoot':('Idle',0),'Attack':('Idle',0),'Hit':('Idle',0)}
    for boundary,dist in [(start,f),(end,last-f)]:
        if name not in boundary:continue
        interval=8 if name=='Hit' else 16
        if dist>=interval:continue
        b,base=source_frame(*boundary[name])
        a=ramp(0,interval,dist)
        q={k:b[k].slerp(v,a) for k,v in q.items()}
        p=base.lerp(p,a)
    return q,p

def restore(clip,f,last,shot):
    source,root=source_pose(clip,f,last)
    # Keep the whole bow solution in one chest-local frame (including nock
    # and string). Leave room for the original wind-up and follow-through.
    fixed=D['Chest'].copy()
    locked=ramp(37,76,shot)-ramp(84,150,shot)
    stationary=clip not in ('Death','Run','Walk','Hit')
    # Feet stay in the original broad stance while the torso unwinds.
    # Split the twist between the pelvis and spine, keep both ankles pinned.
    idle,base=source_frame('Idle',0)
    if stationary:
        sway=.016*sin(f*pi/120) if clip=='Idle' else 0
        breath=sin(2*pi*f/last) if clip=='AimHold' else 0
        weight=ramp(5,35,shot)-ramp(52,82,shot)
        shift=V((sway-.028*weight+.025*locked,-.035*weight+.005*breath,.005*locked+.006*breath))
        root=base+shift
    place('Hips',source['Hips'],root)
    for k in ('Spine','Chest','Neck','Head','Jaw'):
        q=source[k]
        if k=='Chest':
            q=q.slerp(fixed.to_quaternion(),locked*.94)
            if clip=='AimHold':
                q=rot(.85*breath,.35*breath)@q
        elif k in ('Neck','Head','Jaw'):
            q=q.slerp(D[k].to_quaternion(),.52*locked)
        pivot(k,q)
    for s in ('L','R'):
        for bone in ('UpperLeg','LowerLeg','Foot','Toes'):
            k=bone+'_'+s
            pivot(k,source[k])
        if stationary:
            upper,lower,foot='UpperLeg_'+s,'LowerLeg_'+s,'Foot_'+s
            target=base+idle['Hips']@(P[upper]-P['Hips'])+idle[upper]@(P[lower]-P[upper])+idle[lower]@(P[foot]-P[lower])
            pole=pos(lower)-pos(upper)
            solve(upper,lower,foot,target,pole,idle[foot])
            pivot('Toes_'+s,idle['Toes_'+s])
    change=D['Chest']@fixed.inverted()
    engage=ramp(0,14,shot)-ramp(105,166,shot)
    hand=D['Hand_R'].to_quaternion()
    for s in ('L','R'):
        for bone in ('Shoulder','UpperArm','LowerArm','Hand'):
            k=bone+'_'+s
            q=source[k]
            if k=='Hand_L':
                q=q@correction.inverted()
            if s=='R' and clip not in ('Walk','Run'):
                relax=ramp(0,22,f) if clip=='Death' else 0
                pivot(k,(change@D[k]).to_quaternion().slerp(q,relax))
            else:
                pivot(k,q.slerp((change@D[k]).to_quaternion(),engage))
    if clip=='Death':
        # Keep the lower limb of the bow outside the ribcage.
        # Guide the bow to the outside of the falling body and let it settle flat.
        a=ramp(0,22,f)
        drop=ramp(120,186,f)
        start=source_frame('Idle',0)[0]['Hand_L']@correction.inverted()
        final=plane(Y,Z)@plane(u,back).inverted()
        q=start.slerp(final,a)
        shoulder=D['Shoulder_L']@P['UpperArm_L']
        reach=shoulder+V((.28,-.26,-.36))
        reach.z+=.04*sin(f*.1)
        reach=reach.lerp(V((.25,1.22,.13)),drop)
        # Clear the moving hem before putting the bow down. Move the entire
        # two-bone chain in chest space so the hand still carries the bow.
        outside=D['Chest']@(P['Chest']+V((.55,.026,-.145)))
        reach=reach.lerp(outside,ramp(119,144,f)-ramp(171,193,f))
        ref={k:D[k].to_quaternion() for k in ('UpperArm_L','LowerArm_L','Hand_L')}
        solve('UpperArm_L','LowerArm_L','Hand_L',reach,V((.75,.65,-.45)),q)
        for k,r in ref.items():
            pivot(k,r.slerp(D[k].to_quaternion(),ramp(0,13,f)))
        pivot('Hand_L',q)
    for k,q in finger.items():
        pivot(k,D['Hand_L'].to_quaternion()@q)
    for k in hook:
        oldLocal=hand.inverted()@D[k].to_quaternion()
        pivot(k,D['Hand_R'].to_quaternion()@oldLocal)
    if engage==1:
        for k in ('BowString','Arrow'):
            D[k]=change@D[k]
    else:
        left=D['Hand_L'].to_quaternion()
        relaxed=D['Hand_L']@grip+(left@plane(u,back))@V((0,brace,.071))
        place('BowString',left,relaxed-left@tipoffset)
        D['Arrow']=change@D['Arrow']

def pose(clip,f,last):
    t=f/last
    phase=t*2*pi
    shot={'DrawArrow':36*t,'Aim':36+40*t,'AimHold':76,'Shoot':76+104*t,'Attack':180*t}.get(clip,0)
    breath=sin(phase) if clip=='Idle' else 0
    hold=sin(phase) if clip=='AimHold' else 0
    flinch=(ramp(0,6,f)-ramp(6,23,f)) if clip=='Hit' else 0
    braceHit=(ramp(5,18,f)-ramp(18,38,f)) if clip=='Hit' else 0
    grab=ramp(0,15,shot)-ramp(17,36,shot)
    ready=ramp(6,34,shot)-ramp(105,166,shot)
    aim=ramp(36,74,shot)-ramp(92,151,shot)
    draw=ramp(44,76,shot)-ramp(81,84,shot)
    recoil=ramp(81,87,shot)-ramp(87,110,shot)
    bob=.008*breath+.002*hold
    root=V((.018+.012*breath-.048*grab-.031*aim,
            .005+.064*flinch-.049*braceHit,1.103+bob+.019*aim-.028*grab-.055*braceHit))
    yaw=-17-13*aim+10*flinch
    chest=-24+20*grab-31*aim+16*flinch+2*recoil
    lean=7+6*grab-6*aim-19*flinch+14*braceHit+breath
    roll=2-6*grab-2*aim-10*flinch
    gaze=-4-17*grab+4*aim+6*breath
    nod=5-11*grab+12*(ready-aim)-4*aim-20*flinch+13*braceHit+breath*2
    place('Hips',rot(yaw,3,roll*.45),root)
    pivot('Spine',rot((yaw+chest)*.5,lean*.7,roll*.65))
    pivot('Chest',rot(chest,lean,roll))
    pivot('Neck',rot((chest+gaze)*.5,(lean+nod)*.5,roll*.52))
    pivot('Head',rot(gaze,nod,roll*.4))
    pivot('Jaw',D['Head'].to_quaternion()@rot(0,-11*flinch))
    for sign,s in [(1,'L'),(-1,'R')]:
        pivot('Shoulder_'+s,rot(chest+(-13 if sign>0 else 24)*aim,lean,roll))

    # A single grip space drives the bow, wrist socket and finger chains.
    g=V((.377+.02*breath,-.435-.016*breath,1.05+bob))
    g+=V((.075*flinch,-.04*braceHit,.15*flinch-.08*braceHit))
    cant,tilt,turn=15+3*breath,-6+4*breath,59
    free=V((-.347-.025*breath,-.219,1.03+bob+.026*breath))
    free+=V((-.15*flinch,.19*flinch,.2*flinch+.16*braceHit))
    g=g.lerp(V((-.052,-.589,1.14)),ready)
    g=g.lerp(V((-.119,-.756,1.508+.003*hold)),aim)
    cant=cant*(1-ready)+26*ready-20*aim+3*recoil
    tilt=tilt*(1-ready)-12*ready+12*aim-5*recoil
    turn=turn*(1-ready)-12*ready+12*aim+34*ready*(1-ready)+3*flinch
    bow=rot(turn,tilt,cant)
    left=bow@plane(u,back).inverted()
    solve('UpperArm_L','LowerArm_L','Hand_L',g+left@(P['Hand_L']-grip),
          V((.94,.37,-1+.65*aim)),left)
    g=D['Hand_L']@grip
    # Nock is on the string, arrow passes just outside the riser.
    restPoint=g+bow@V((-.024,0,.071))
    slack=g+bow@V((0,brace,.071))
    anchor=V((-.169,.017,1.579+.003*hold))
    nock=slack.lerp(anchor,draw)
    if 84<shot<104:
        nock+=bow@Y*(.022*sin((shot-84)*1.8)*math.exp(-.32*(shot-84)))
    place('BowString',left,nock-left@tipoffset)
    # Pick up at the quiver, clear the right shoulder and nock at low guard.
    reach=D['Chest']@V((-.346,.137,1.85))
    highHand=V((-.518,-.125,2.067))
    pickup=ramp(0,15,shot)
    lift=ramp(15,22,shot)
    thread=ramp(22,36,shot)
    leave=ramp(81,88,shot)
    lower=ramp(92,151,shot)
    pin=reach.lerp(highHand,lift).lerp(nock,thread)
    # Shoulder abduction while passing the cheek. Rotate the hooking hand
    # about the nock, without pulling the shaft out of the bow plane.
    if shot>81:
        pin=anchor+V((-.056,.075,.016))*leave
    pinchPose=align(ru,rd,Z,-Y)
    neutral=align(ru,rd,-Y,-Z)
    fetchPose=align(ru,rd,X,Z)
    sweep=ramp(38,60,shot)-ramp(64,76,shot)
    pull=fetchPose.slerp(rot(42*sweep)@pinchPose,thread)
    rightQ=neutral.slerp(pull,pickup*(1-lower))
    wrist=free.lerp(pin+rightQ@(P['Hand_R']-pinch),pickup*(1-lower))
    pole=V((-.72,1,-.13)).lerp(V((-.77,1,-.38)),grab)
    pole=pole.lerp(V((-1,-.18,.21)),ready)
    drawn=ramp(54,73,shot)-ramp(96,130,shot)
    pole=pole.lerp(V((.025-.44*leave,1,.01)),drawn)
    solve('UpperArm_R','LowerArm_R','Hand_R',wrist,pole,rightQ)
    curl=.44+.56*ramp(11,15,shot)-.96*ramp(81,85,shot)+.4*ramp(96,148,shot)
    for k,q in hook.items():
        pivot(k,rightQ@Q().slerp(q,curl))
    tail=D['Hand_R']@pinch
    visible=15<=shot<=83
    direction=(restPoint-nock).normalized()
    arrow=align(Z,-Y,bow@Z,direction)
    pickupQ=align(Z,-Y,Y,V((.22,.14,-.96)))
    arrow=pickupQ.slerp(arrow,ramp(20,35,shot))
    place('Arrow',arrow,nock if shot>=36 else tail)
    restore(clip,f,last,shot)
    return visible

def bake(name):
    global D
    last=len(val(curves[name,'Hips','Rotation',0],'KeyTime'))-1
    prev={}
    rows={k:[] for k in R}
    steps=[]
    low=[]
    detached=[]
    for f in range(last+1):
        D={}
        visible=pose(name,f,last)
        assert set(D)==set(R)
        world={k:D[k]@R[k] for k in R}
        if visible and (name not in ('Attack','Shoot') or f<=(81 if name=='Attack' else 3)):
            detached.append((f,(pos('Arrow')-D['Hand_R']@pinch).length))
        if name=='Attack' and f in (81,):
            line=pos('Hand_R')-pos('LowerArm_R')
            print(f,{k:tuple(round(x,3) for x in pos(k)) for k in ['Head','UpperArm_R','LowerArm_R','Hand_R','Arrow','Hand_L']},
                  'elbow vs arrow',round(degrees(line.angle(D['Arrow'].to_quaternion()@(-Y))),2))
        heights={}
        for k,points in bodies.items():
            if k=='Arrow' and not visible:continue
            heights[k]=min(points@np.array(D[k])[2])
        lowest=min(heights,key=heights.get)
        low.append((heights[lowest],lowest,f))
        for k,W in world.items():
            if k=='Hips':
                loc=W.copy()
                loc.translation.z-=val(curves[name,'Saltmarsh Archer','Translation',1],'KeyValueFloat')[f]
                if name!='Run':
                    loc.translation.z-=heights[lowest]
                else:
                    loc.translation.z+=.002
            else:
                loc=world[parent[k]].inverted()@W
            if k in parent and k not in ('BowString','Arrow'):
                bind=(R[parent[k]].inverted()@R[k]).translation
                assert (bind-loc.translation).length<.00001,(name,f,k)
            if k in prev:
                e=loc.to_euler('XYZ',prev[k])
                diff=prev[k].to_quaternion().rotation_difference(e.to_quaternion()).angle
                steps.append((round(degrees(min(diff,2*pi-diff)),2),k,f))
            else:
                e=loc.to_euler('XYZ')
            prev[k]=e
            scale=.001 if k=='Arrow' and not visible else 1.
            rows[k].append([list(loc.translation),list(map(degrees,e)),[scale]*3])
    assert max(steps)[0]<45, max(steps)
    assert all(err<.001 for _,err in detached), name
    print(name,last,'floor',tuple(round(float(h[0]),3) for h in (min(low),max(low))),'turn',max(steps),'pin worst',max(detached,key=lambda v:v[1],default=None),flush=True)
    # A change in the lowest supporting point should not kick the head.
    # Smooth the correction over a few keys, keeping clearance at every sample.
    if name in ('Walk','Death'):
        floor=np.array([-z for z,_,_ in low])
        pad=3
        kernel=np.array([1,6,15,20,15,6,1])/64
        if name=='Walk':
            smoothed=np.convolve(np.pad(floor[:-1],pad,mode='wrap'),kernel,'valid')
            smoothed=np.r_[smoothed,smoothed[0]]
        else:
            smoothed=np.convolve(np.pad(floor,pad,mode='edge'),kernel,'valid')
        for i,extra in enumerate(np.maximum(0,smoothed-floor)):
            rows['Hips'][i][0][2]+=extra
    for k,r in rows.items():
        data=np.array(r)
        assert np.isfinite(data).all()
        if name in ('Walk','Idle','Run','AimHold'):
            assert np.allclose(data[0,0],data[-1,0],atol=.00001)
            assert np.allclose((data[0,1]-data[-1,1]+180)%360,180,atol=.01)
        for i,p in enumerate(('Translation','Rotation','Scaling')):
            for j in range(3):
                c=curves[name,k,p,j]
                assert len(val(c,'KeyTime'))==last+1
                fm.replace(c,'KeyValueFloat',data[:,i,j])

bodies={k:np.column_stack((verts[skin(k)],np.ones(len(skin(k))))) for k in clusters if get(clusters[k],'Indexes')}
clips=sorted(set(k[0] for k in curves))
for name in clips:
    read_motion(name)
for name in clips:
    bake(name)
with tempfile.TemporaryDirectory() as work:
    target=Path(work)/'Archer.fbx'
    with fm.encode_bin.FBXElem.enable_multithreading_cm():
        out=fm.encode(tree)
    fm.encode_bin.write(str(target),out,v)
    check,*_=fm.read(target)
    assert get(tree,'Objects')==get(check,'Objects') and get(tree,'Connections')==get(check,'Connections')
    data=target.read_bytes()
    print('Output',hashlib.sha256(data).hexdigest())
    if '--apply' in sys.argv and data!=path.read_bytes():
        assert hashlib.sha256(path.read_bytes()).hexdigest() in {
            'a61f487cd63a21d90df498bb160e41635abd56f60fd3a080d6ec9158585a8ecb',
            '5529346cb67f639924cf5595e5737ce4065bdd1c8606f442f47d25aa26c2c798',
            'b4b47cf7586dbbb8d21aa2ba858216eb6693b741181b352cf18b890b50c48eaa',
            'cbf4fff92bb6027406a5bbcfaa51fb19a319d4e5515fab96045efae0287077a8'}
        path.write_bytes(data)
