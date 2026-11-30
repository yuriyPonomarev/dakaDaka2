"""Build the two connected, faceted grip studies in camera space. Requires numpy."""
from pathlib import Path
import re

import numpy as np


ROOT = Path(__file__).resolve().parents[3]
GEOMETRY = ROOT / 'Assets/DakaDakaCryptStudy/Geometry'
SKIN = np.array([193, 148, 112])
NAIL = np.array([204, 163, 133])
# Cross section of a phalanx. The broad outer face carries the nail.
OCTAGON = [(-.67,1),(.67,1),(1,.51),(1,-.49),(.64,-1),(-.64,-1),(-1,-.49),(-1,.51)]


def unit(v):
    return v / np.linalg.norm(v)


def mean(points):
    return np.asarray(points).reshape(-1,3).mean(axis=0)



def orient_surface(faces):
    """Use the connected skin topology to give every triangle consistent outward winding."""
    _,indices=np.unique(np.round(faces.reshape(-1,3),5),axis=0,return_inverse=True)
    triangles=indices.reshape(-1,3)
    edges={}
    adjacent=[[] for _ in triangles]
    for face, tri in enumerate(triangles):
        for a,b in zip(tri,np.roll(tri,-1)):
            key=tuple(sorted((a,b)))
            edges.setdefault(key,[]).append((face,a<b))
    for pair in edges.values():
        if len(pair)!=2:
            raise ValueError('Open or nonmanifold skin edge')
        (a,fa),(b,fb)=pair
        adjacent[a].append((b,fa==fb))
        adjacent[b].append((a,fa==fb))
    flip={0:False}
    pending=[0]
    while pending:
        a=pending.pop()
        for b,opposite in adjacent[a]:
            wanted=flip[a]^opposite
            if b not in flip:
                flip[b]=wanted
                pending.append(b)
            elif flip[b]!=wanted:
                raise ValueError('Inconsistent skin surface')
    if len(flip)!=len(faces):
        raise ValueError('Disconnected digits')
    mask=[flip[i] for i in range(len(faces))]
    result=faces.copy()
    result[mask]=result[mask][:,[0,2,1]]
    vol=np.sum(result[:,0]*np.cross(result[:,1],result[:,2]))
    return result if vol>0 else result[:,[0,2,1]]


def contact_shade(faces, shaft):
    """Short-range ambient occlusion from adjacent phalanges and the held shaft."""
    n=np.cross(faces[:,1]-faces[:,0],faces[:,2]-faces[:,0])
    n/=np.linalg.norm(n,axis=1)[:,None]
    pts,ids=np.unique(faces.reshape(-1,3),axis=0,return_inverse=True)
    normals=np.zeros_like(pts)
    np.add.at(normals,ids,np.repeat(n,3,axis=0))
    normals/=np.maximum(1e-9,np.linalg.norm(normals,axis=1)[:,None])
    # Add a closed shaft to the bake, in the same millimetre frame as the hand.
    ring=np.linspace(0,2*np.pi,17)
    low=np.column_stack((shaft*np.cos(ring),np.full(17,-90),shaft*np.sin(ring)))
    high=low+[0,190,0]
    surface=np.concatenate((faces,np.stack((low[:-1],low[1:],high[:-1]),1),
                            np.stack((high[:-1],low[1:],high[1:]),1)))
    a=surface[:,0]
    b=surface[:,1]-a
    c=surface[:,2]-a
    shade=np.zeros(len(pts))
    weights=np.zeros(len(pts))
    for i in range(48):
        h=(i+.5)*2/48-1
        angle=i*2.39996323
        direction=np.array([np.sqrt(1-h*h)*np.cos(angle),h,np.sqrt(1-h*h)*np.sin(angle)])
        cosine=np.maximum(0,normals@direction)
        weights+=cosine
        p=np.cross(direction,c)
        det=np.einsum('ij,ij->i',b,p)
        inv=np.divide(1.,det,out=np.zeros_like(det),where=abs(det)>1e-8)
        for start in range(0,len(pts),64):
            span=slice(start,start+64)
            offset=(pts[span]+.35*normals[span])[:,None,:]-a
            u=np.einsum('kti,ti->kt',offset,p)*inv
            q=np.cross(offset,b)
            v=(q@direction)*inv
            t=np.einsum('kti,ti->kt',q,c)*inv
            hit=(u>=0)&(v>=0)&(u+v<=1)&(t>.6)&(t<33.)
            distance=np.min(np.where(hit,t,33.),axis=1)
            shade[span]+=cosine[span]*(1-distance/33.)
    return (1-.40*shade/np.maximum(weights,1e-9))[ids]

class Grip:
    # Sculpt in millimetres relative to the shaft: outboard, toward guard, toward eyes.
    def __init__(self, side):
        self.side = side
        self.triangles = []

    def face(self, points, inside, tone=1., color=SKIN):
        for i in range(1, len(points)-1):
            a,b,c = points[0],points[i],points[i+1]
            cross = np.cross(b-a,c-a)
            if np.linalg.norm(cross) < 1e-7:
                raise ValueError('Collapsed grip face')
            if np.dot(cross, (a+b+c)/3-inside) < 0:
                b,c = c,b
            self.triangles.append(([a,b,c],np.uint8(np.clip(color*tone,0,255))))

    def band(self, first, second, tone=1., nail=False):
        inside = (mean(first)+mean(second))/2
        for j in range(len(first)):
            k = (j+1)%len(first)
            a,b,c,d = first[j],first[k],second[k],second[j]
            if j == 0 and nail:
                # Inset into the distal skin surface. Share the outline with the surrounding skin.
                quad = np.array([a,b,c,d])
                inset = quad*.77 + mean(quad)*.23
                for e in range(4):
                    f=(e+1)%4
                    self.face([quad[e],quad[f],inset[f],inset[e]],inside,tone)
                self.face(inset,inside,1.,NAIL)
            else:
                self.face([a,b,c,d],inside,tone)

    @staticmethod
    def fit_corners(root,ring):
        candidates = [np.roll(q,i,axis=0) for q in (root,root[::-1]) for i in range(4)]
        return min(candidates,key=lambda q:sum(np.linalg.norm(q[i]-(ring[(2*i-1)%8]+ring[2*i])*.5) for i in range(4)))

    def bridge(self, root, ring):
        """Round the four corners of an opening into an eight-sided finger root."""
        inside = (mean(root)+mean(ring))/2
        q = self.fit_corners(root,ring)
        for i in range(4):
            j = 2*i
            self.face([q[i],ring[(j-1)%8],ring[j]],inside)
            self.face([q[i],ring[j],ring[j+1],q[(i+1)%4]],inside)

    def finger(self, root, finger):
        # Differences in length, thickness and opposition are easiest to see on the pinky.
        height = (-31.4,-11.,10.5,32.4)[finger]
        girth = (.85,.99,1.015,.95)[finger]
        finish = (.63,.16,-.045,.18)[finger]
        shaft = 19.8 if self.side < 0 else 17.4
        points=[]
        for angle, radius, h, width, depth, tone in [
                (-60,12,0,10.1,9.8,1.),(-77,12.5,.2,10.,9.4,.99),
                (-119,12.,.9,10.0,10.4,1.025),(-132,10.6,-.2,9.0,9.0,.94),
                (-142,9.6,-.7,8.7,8.7,1.),(-175,10.6,-1.5,9.2,9.6,1.015),
                (-190,9.2,-2.,8.6,8.4,.95),(-202,8.1,-2.5,8.9,7.5,1.),
                (-238,7.5,-3.3,8.8,7.4,1.),(-256,5.8,-3.4,6.5,4.8,.99)]:
            angle=np.radians(angle)+finish*max(0,(-angle-75)/140)
            radial=np.array([np.cos(angle),0,np.sin(angle)])
            center=radial*(shaft+radius*girth)+[0,height+h+(finger-1.5)*.7*np.sin(angle+1),0]
            axial=np.array([0,1.,0])
            points.append((np.array([center+axial*(u*width*girth*1.015)+radial*(v*depth*girth)
                                     for u,v in OCTAGON]),tone))
        self.bridge(root,points[0][0])
        for i,((a,_),(b,tone)) in enumerate(zip(points,points[1:])):
            self.band(a,b,tone,nail=(i==7))
        self.face(points[-1][0],mean(points[-2][0]),.99)

    def thumb(self, root):
        # The metacarpal emerges from an open face in the palm. Its pad crosses the index.
        centers=np.array([[36,26,40],[29,32,37],[20,38,35],[12,41,35],
                          [5,40,33],[-7,34,24],[-18,29,17],[-23,26,12]],float)
        centers[:,2]+=2.5
        centers[:,1]+=[0,2,4,6,9,14,19,21]
        centers[:,2]+=[0,1,1,2,2,2,2,2]
        rings=[]
        for i,(w,d) in enumerate([(15.6,12.5),(15,13),(14,13.6),(13.8,12.8),(12.5,11.8),
                                   (11,9.2),(10.2,8.6),(7.4,5.3)]):
            prev=mean(root) if i==0 else centers[i-1]
            nxt=centers[min(i+1,len(centers)-1)]
            axis=unit(nxt-prev)
            dorsal=np.array([-.16,.55,.82])
            normal=unit(dorsal-axis*np.dot(dorsal,axis))
            width=unit(np.cross(axis,normal))
            ring=np.array([centers[i]+width*(u*w)+normal*(v*d) for u,v in OCTAGON])
            rings.append(ring)
        roots=[np.roll(q,i,axis=0) for q in (root,root[::-1]) for i in range(8)]
        base=min(roots,key=lambda q:np.linalg.norm(q-rings[2],axis=1).sum())
        # The muscular root spreads across the palm and tapers into the thumb.
        rings[0]=.62*base+.38*rings[1]+[-1.,0,7]
        rings[1]=.27*base+.73*rings[2]+[-1.5,0,6]
        self.band(base,rings[0])
        for i,(a,b) in enumerate(zip(rings,rings[1:])):
            self.band(a,b,.96 if i==3 else 1.,nail=(i==5))
        self.face(rings[-1],centers[-2])

    def build(self):
        # Paired rails follow the back and palm from forearm to the four MCP joints.
        # The thumb opens into the radial side of the thenar pad, between sections 4 and 5.
        sections=[
            (199,-184,157,48,38),(153,-129,117,43,31),
            (108,-76,77,33,24),(84,-43,47,27,17),
            (69,-28,34,35,18),(48,-6,15,45,20),
            (36,-1,-6,46,17),(23,0,-20,43,12)]
        rails=[]
        if self.side>0:
            sections=[(x+dx,y+dy,z,w,d) for (x,y,z,w,d),dx,dy in
                      zip(sections,[64,42,18,3,0,0,0,0],[25,13,6,0,0,0,0,0])]
        for i,(x,y,z,width,depth) in enumerate(sections):
            center = np.array([x,y,z])
            next_center = np.array(sections[min(i+1,len(sections)-1)][:3])
            prev_center = np.array(sections[max(i-1,0)][:3])
            sweep = unit(next_center-prev_center)
            roll = .36*max(0.,1-i/5)
            axial = np.array([0.,1.,roll])
            across = unit(axial-sweep*np.dot(axial,sweep))
            normal = unit(np.cross(sweep,across))
            pair=[]
            for sign in (1,-1):
                row=[]
                for j,t in enumerate([-1.,-.5,0,.5,1.]):
                    relief=(1-.43*abs(t)**1.5)
                    if i==6 and sign==1: relief+=.10*(j in (1,3))
                    if i==4 and sign==-1:
                        relief += (0,.06,.28,.54,.19)[j]
                    taper=-6*abs(t)**2 if i>=6 else 0.
                    row.append(center+across*(width*t)+normal*(sign*depth*relief)+[0,0,taper])
                pair.append(row)
            rails.append(pair)
        first=rails[0]
        self.face(first[0]+first[1][::-1],mean(rails[1]))
        for i,(a,b) in enumerate(zip(rails,rails[1:])):
            inside=(mean(a)+mean(b))/2
            for side in range(2):
                for j in range(4):
                    tone=(1.,1.018,1.004,.988)[j] if side==0 else .96
                    quad=np.array([a[side][j],a[side][j+1],b[side][j+1],b[side][j]])
                    if i==4 and side==1 and j>=1:
                        if j==3:
                            self.thumb(np.array(a[1][1:]+b[1][1:][::-1]))
                    else:
                        self.face(quad,inside,tone)
            self.face([a[0][0],b[0][0],b[1][0],a[1][0]],inside,.98)
            socket=np.array([a[0][-1],a[1][-1],b[1][-1],b[0][-1]])
            self.face(socket,inside)
        last=rails[-1]
        for j in range(4):
            socket=np.array([last[0][j],last[0][j+1],last[1][j+1],last[1][j]])
            self.finger(socket,j)

    def vertices(self):
        a,b = (([.183,-.22,.432],[.318,.080,.54]) if self.side<0 else
               ([.198,-.234,.403],[.245,-.070,.467]))
        a,b=np.array(a),np.array(b)
        up=unit(b-a)
        near=unit(np.array([0.,0.,-1.])+up*up[2])
        outer=unit(np.cross(near,up))
        roll=np.radians(-29 if self.side<0 else -23)
        basis=np.array([np.cos(roll)*outer+np.sin(roll)*near,up,
                        -np.sin(roll)*outer+np.cos(roll)*near])
        origin=a+up*(.103 if self.side<0 else .093)
        local=orient_surface(np.array([points for points,_ in self.triangles]))
        occlusion=contact_shade(local,19.8 if self.side<0 else 17.4)
        # Keep the elbows in the lower corners while the palms turn around the two grips.
        forearm=np.clip((-local[:,:,1]-53.)/107.,0.,1.)[:,:,None]
        oriented=local@basis
        neutral=local@np.array([outer,up,near])
        oriented=oriented*(1-forearm)+neutral*forearm
        faces=(origin+oriented*.001)*[self.side,1,1]+[self.side*.108,-.052,.014]
        # Unity front faces are clockwise. Keep the emitted normals outward after reflection.
        if np.linalg.det(basis)*self.side>0:
            faces=faces[:,[0,2,1]]
            occlusion=occlusion.reshape(-1,3)[:,[0,2,1]].reshape(-1)
        normal=np.cross(faces[:,2]-faces[:,0],faces[:,1]-faces[:,0])
        normal/=np.linalg.norm(normal,axis=1)[:,None]
        colors=np.array([color for _,color in self.triangles])
        data=np.zeros(3*len(faces),dtype=[('pos','<f4',3),('normal','<f4',3),
                                          ('color','u1',4),('uv','<f4',2)])
        data['pos']=faces.reshape(-1,3)
        # A small normal blend at the thumb web joins its planes into the heel of the palm.
        source=local[:,[0,2,1]] if np.linalg.det(basis)*self.side>0 else local
        flat=np.repeat(normal,3,axis=0)
        points=source.reshape(-1,3)
        unique,ids=np.unique(points,axis=0,return_inverse=True)
        joined=np.zeros_like(unique)
        np.add.at(joined,ids,flat)
        joined/=np.maximum(1e-8,np.linalg.norm(joined,axis=1)[:,None])
        distance=np.linalg.norm((points-[36,28,24])/[28,29,26],axis=1)
        blend=(.68*np.clip(1-distance/1.5,0,1))[:,None]
        data['normal']=flat*(1-blend)+joined[ids]*blend
        data['color'][:,:3]=np.round(np.repeat(colors,3,axis=0)*occlusion[:,None])
        data['color'][:,3]=153
        return data


def write_mesh(path, data):
    mesh=path.read_text(encoding='utf-8-sig')
    n=len(data)
    def update(pattern, value):
        nonlocal mesh
        mesh=re.sub(pattern,lambda m:m[1]+str(value),mesh,flags=re.M)
    update(r'^(\s*(?:indexCount|vertexCount|m_VertexCount): )\d+',n)
    update(r'^(  m_IndexFormat: )\d+',0)
    update(r'^(  m_IndexBuffer: ).*',np.arange(n,dtype='<u2').tobytes().hex())
    update(r'^(    m_DataSize: )\d+',data.nbytes)
    update(r'^(    _typelessdata: ).*',data.tobytes().hex())
    lo,hi=data['pos'].min(0),data['pos'].max(0)
    for label,vec in [('m_Center',(hi+lo)/2),('m_Extent',(hi-lo)/2)]:
        update(r'^(\s*'+label+r': ).*','{x: %.7g, y: %.7g, z: %.7g}' % tuple(vec))
    path.write_text(mesh,encoding='utf8')
    print(path.name,n//3,'triangles')


if __name__=='__main__':
    for side,pattern in [(-1,'11_*.asset'),(1,'12_*.asset')]:
        grip=Grip(side)
        grip.build()
        write_mesh(next(GEOMETRY.glob(pattern)),grip.vertices())
