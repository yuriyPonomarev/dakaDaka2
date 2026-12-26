"""Read the Unity mesh stream, in metres. No resimulation or pose interpolation."""
from pathlib import Path
import numpy as np
import struct
class Take:
    def __init__(self,path):
        with open(path,'rb') as stream:
            def i():return struct.unpack('<i',stream.read(4))[0]
            def array(dims,t='<f4'):
                return np.fromfile(stream,dtype=t,count=int(np.prod(dims))).reshape(dims)
            def geometry():
                nv,nt=i(),i()
                v=array((nv,3));uv=array((nv,2));tri=array((nt,),'<i4')
                return v,uv,tri
            self.tick=i()
            self.boxes=array((i(),2,3))
            orig,self.beforeUV,self.tri=geometry()
            self.frames=array((self.tick+1,len(orig),3))
            self.names=[];self.pieces=[]
            for j in range(i()):
                n=stream.read(1)[0]
                self.names.append(stream.read(n).decode())
                self.pieces.append(geometry())
            self.length=i();self.dt=array((1,))[0]
            self.rigid=array((self.length,len(self.names),7))
            assert not stream.read(1)
        self.mesh=np.concatenate([v for v,uv,t in self.pieces])
        self.uv=np.concatenate([uv for v,uv,t in self.pieces])
        self.part=np.repeat(np.arange(len(self.names)),[len(v) for v,uv,t in self.pieces])
        self.indices=np.concatenate([np.where(self.part==j)[0][t] for j,(_,_,t) in enumerate(self.pieces)])
        self.postUV=self.uv[self.indices]
        self.preUV=self.beforeUV[self.tri]
        x,y,z,w=self.rigid[:,:,3:].transpose(2,0,1)
        self.rotation=np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],
             [2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],
             [2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]]).transpose(2,3,0,1)
    def pose(self,frame):
        return np.einsum('ijk,ik->ij',self.rotation[frame,self.part],self.mesh)+self.rigid[frame,self.part,:3]
    def points(self,k):
        if k<0:
            f=max(0,self.tick+round(k*60/50))
            return self.frames[f][self.tri],self.preUV
        return self.pose(min(self.length-1,k))[self.indices],self.postUV
    def audit(self):
        before=self.frames[-1][self.tri]
        after=self.pose(0)[self.indices]
        diff=np.abs(np.sort(before,0)-np.sort(after,0)).max()
        print('frame seam',diff,'parts',len(self.names),'ticks',self.tick,'side',self.boxes[-1,0])
        assert diff<.0002
        for j,k in enumerate(self.names):
            p=self.rigid[:,j,:3]
            if k in ['Head','Helm','Shield','Chest','Greatsword'] or p[-1,1]<-.28:
                print(k, np.round(p[0],2),np.round(p[-1],2),round(float(p[:,1].min()),2))
        if self.boxes.shape[0]>9:
            side=np.sign(self.boxes[-1,0,0]); plane=abs(self.boxes[-1,0,0])-self.boxes[-1,1,0]/2
            world=np.stack([self.pose(f) for f in range(self.length)])
            print('furthest across wall',np.max(side*world[:,:,0])-plane)
            for k,name in enumerate(self.names):
                edge=(world[:,self.part==k,0]*side).max(1)
                contact=np.where(edge>plane-.013)[0]
                if len(contact):
                    f=int(contact[0])
                    print('wall',name,f,round(float(edge.max()),3),np.round(self.rigid[max(0,f-5):f+7,k,0]*side,3))
if __name__=='__main__':
    import sys
    for p in sys.argv[1:]:Take(p).audit()

