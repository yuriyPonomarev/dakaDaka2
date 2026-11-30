"""Phase timing and foot placement for the two mixed two-hit takes (24 fps)."""
from math import sin, pi
from mathutils import Vector

LENGTH={'HV':72,'VH':76}
NAMES={'HV':'Combo Horizontal to Vertical','VH':'Combo Vertical to Horizontal'}
# First take finishes with a low hold. The second releases the planted sword
# into the wide preparation for the return sweep. Times are shared by both hands.
SCHEDULE={
    'HV':('Sweep','Slam',[(0,0),(8,.32),(15,.49),(21,.65),(26,.76)],
          [(39,.42),(44,.52),(52,.69),(56,.77),(72,1)]),
    'VH':('Slam','Sweep',[(0,0),(8,.32),(14,.51),(22,.69),(27,.78)],
          [(42,.43),(47,.50),(54,.65),(59,.74),(76,1)])}

def smooth(x):
    x=max(0,min(1,x))
    return x*x*(3-2*x)

class Phase:
    def __init__(self,kind,t,curve):
        self.frame=t*LENGTH[kind]
        a,b,first,second=SCHEDULE[kind]
        self.a,self.b=a,b
        def remap(points):
            keys=[(f,(v,)) for f,v in points]
            return curve(keys,max(points[0][0],min(points[-1][0],self.frame)))[0]
        self.ta,self.tb=remap(first),remap(second)
        self.w=smooth((self.frame-first[-1][0])/(second[0][0]-first[-1][0]))
        # The leading foot takes the first lunge, the trailing foot follows under
        # the second blow. The hips continue forward through the handover.
        def progress(begin,end):return smooth((self.frame-begin)/(end-begin))
        follow=second[2][0]
        self.left=progress(7,20 if kind=='HV' else 21)
        self.gather=progress(first[-1][0]+2,second[0][0])
        self.finish=progress(second[1][0]-3,follow)
        self.close=progress(follow+6,LENGTH[kind])
        self.advance=.19*progress(7,24)+.24*progress(second[0][0],follow+2)
        def load(style,time):
            peak=smooth((time-.40)/.20)*(1-smooth((time-.76)/.18))
            return peak*(.088 if style=='Sweep' else .056),peak*(8 if style=='Sweep' else 4)
        da,la=load(a,self.ta);db,lb=load(b,self.tb)
        self.lower=da+(db-da)*self.w
        self.lean=la+(lb-la)*self.w
    def values(self,library,curve):
        a=curve(library[self.a],self.ta);b=curve(library[self.b],self.tb)
        return tuple(x+(y-x)*self.w for x,y in zip(a,b))
    def foot(self,side):
        if side=='L':
            travel=.31*self.left+.15*self.finish
            lift=.060*sin(pi*self.left)+.043*sin(pi*self.finish)
        else:
            travel=.22*self.gather+.24*self.close
            lift=.050*sin(pi*self.gather)+.045*sin(pi*self.close)
        return Vector((0,-travel,lift))
