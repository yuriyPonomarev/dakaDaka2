"""Anatomical grip fit and authored walk landmarks for the Crypt Warden."""
from math import atan2, cos, radians, sin
import numpy as np
from mathutils import Matrix, Quaternion, Vector

def cyclic(values,t):
    """Periodic cubic interpolation through equally spaced gait landmarks."""
    n=len(values)
    u=(t%1)*n
    k=int(u)
    x=u-k
    a,b,c,d=(values[i%n] for i in range(k-1,k+3))
    return b+.5*x*(c-a+x*(2*a-5*b+4*c-d+x*(3*(b-c)+d-a)))


GUARD_ROLL = Matrix.Rotation(radians(45),4,'Z')


def place_transverse_grip(rig, socket):
    """Align the actual leather handle across the knuckles in the posed hand."""
    import bpy
    def head(name):
        return rig.matrix_world @ rig.pose.bones[name+'_R'].head
    knuckles=[head(n+'1') for n in ('Index','Middle','Ring','Little')]
    palm=(knuckles[1]-head('Hand')).normalized()
    width=knuckles[0]-knuckles[-1]
    across=(width-palm*width.dot(palm)).normalized()
    inward=across.cross(palm)
    frame=Matrix((palm,inward,across)).transposed().to_4x4()
    frame.translation=sum(knuckles,Vector())/4 + .006*palm + .029*inward + .016*across
    socket.matrix_world=frame @ GUARD_ROLL
    bpy.context.view_layer.update()


def finger_grip(rig,socket):
    """Fit the four curled digits around the grip, with a separate opposing thumb."""
    pb=rig.pose.bones
    inv=GUARD_ROLL @ socket.matrix_world.inverted() @ rig.matrix_world
    to_arm=inv.inverted().to_quaternion()
    basis={}
    for digit,station in [('Index',.021),('Middle',-.004),('Ring',-.028),('Little',-.050),('Thumb',.005)]:
        chain=[pb[digit+str(i)+'_R'] for i in range(1,3 if digit=='Thumb' else 4)]
        pts=np.array([inv@b.head for b in chain]+[inv@chain[-1].tail])
        lengths=np.linalg.norm(np.diff(pts,axis=0),axis=1)
        if digit=='Thumb':
            target=np.array([[-.030,.018,.021],[-.016,.014,station]])
        else:
            angle=atan2(pts[0,1],pts[0,0])
            target=np.array([[radius*cos(angle+theta),radius*sin(angle+theta),z]
                        for radius,theta,z in [(.034,1.16,station),(.026,2.17,station),(.022,3.00,station-.001)]])
        def residual(flat):
            xyz=np.vstack((pts[0],flat.reshape(-1,3)))
            links=np.diff(xyz,axis=0)
            interior=xyz[:-1,None,:]+links[:,None,:]*np.linspace(.08,.98,9)[None,:,None]
            radii=np.linalg.norm(interior[:,:,:2],axis=2)
            return np.concatenate(((xyz[1:]-target).ravel(),28*(np.linalg.norm(links,axis=1)-lengths),
                    (7*np.minimum(0,radii-.021)).ravel()))
        sol=target.flatten().copy()
        for _ in range(40):
            err=residual(sol)
            jac=np.column_stack([(residual(sol+step)-err)/.00001 for step in np.eye(len(sol))*.00001])
            adj=np.linalg.lstsq(jac,-err,rcond=None)[0]
            improved=False
            for scale in (1,.5,.25,.125,.0625):
                candidate=sol+scale*adj
                if np.linalg.norm(residual(candidate))<np.linalg.norm(err):
                    sol=candidate
                    improved=True
                    break
            if not improved or np.linalg.norm(adj)<.00001:break
        links=np.diff(np.vstack((pts[0],sol.reshape(-1,3))),axis=0)
        parent=chain[0].parent.matrix.to_quaternion()
        for b,link in zip(chain,links):
            initial=b.matrix.to_quaternion()
            desired=(initial@Vector((0,1,0))).rotation_difference(to_arm@Vector(link))@initial
            rel=b.parent.bone.matrix_local.to_quaternion().inverted()@b.bone.matrix_local.to_quaternion()
            basis[b.name]=(parent@rel).inverted()@desired
            parent=desired
    return basis



def surface_fit(rig,initial):
    """Refine the wrap against the evaluated leather and the actual low-poly digit surfaces."""
    import bpy
    from math import radians
    from mathutils.bvhtree import BVHTree
    pb=rig.pose.bones
    body=bpy.data.objects['AnatomicalSkeleton']
    handle=bpy.data.objects['Sword | tapered leather grip']
    for n,q in initial.items():
        pb[n].rotation_quaternion=q
    bpy.context.view_layer.update()
    socket=bpy.data.objects['SwordSocket'].matrix_world.inverted()
    handle_points=[socket@handle.matrix_world@v.co for v in handle.data.vertices]
    handle_faces=[p.vertices[:] for p in handle.data.polygons]
    tree=BVHTree.FromPolygons(handle_points,handle_faces)
    regions=[body.vertex_groups[max(v.groups,key=lambda g:g.weight).group].name if v.groups else '' for v in body.data.vertices]
    graph=bpy.context.evaluated_depsgraph_get()
    for digit in ('Index','Middle','Ring','Little','Thumb'):
        ids=[i for i,n in enumerate(regions) if n.startswith(digit) and n.endswith('_R')]
        lookup={v:i for i,v in enumerate(ids)}
        faces=[tuple(lookup[v] for v in f.vertices) for f in body.data.polygons if all(v in lookup for v in f.vertices)]
        def score():
            bpy.context.view_layer.update()
            ev=body.evaluated_get(graph)
            m=socket@ev.matrix_world
            pts=[m@ev.data.vertices[i].co for i in ids]
            skin=BVHTree.FromPolygons(pts,faces)
            overlaps=len(skin.overlap(tree))
            gap=min(min(tree.find_nearest(v)[3] for v in pts),min(skin.find_nearest(v)[3] for v in handle_points))
            return overlaps*.008 + abs(gap-.0004)
        best=score()
        for step in (8,5,3,2,1,.5,.25):
            for segment in range(1,3 if digit=='Thumb' else 4):
                name=f'{digit}{segment}_R'
                bone=pb[name]
                old=bone.rotation_quaternion.copy()
                choice=old
                for axis in ((1,0,0),(0,0,1)):
                    for sign in (-1,1):
                        trial=old@Quaternion(axis,radians(step*sign))
                        bone.rotation_quaternion=trial
                        value=score()
                        if value < best-.000002:
                            choice,best=trial,value
                bone.rotation_quaternion=choice
                initial[name]=choice
