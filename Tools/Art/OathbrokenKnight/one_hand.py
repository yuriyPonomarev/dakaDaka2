"""Full-body landmark tracks in the owner's 30 fps recording frame numbers.
Depth is reconstructed from silhouettes; the shared landing connects the two excerpts.
"""
from math import sin, pi
from mathutils import Vector

NAMES={'HV':'One Hand | Horizontal to Vertical','VH':'One Hand | Vertical to Horizontal'}
# output frame offsets at 24 fps and corresponding source frames at 30 fps
CUTS={'HV':('H',16,51,'V',24,80,10),'VH':('V',16,59,'H',24,81,32)}
def span(a,b):return round((b-a)*24/30)
LENGTH={k:span(a,b)+join+span(c,d) for k,(_,a,b,__,c,d,join) in CUTS.items()}
FILES={'H':'001955','V':'002052'}

# pelvis travel, lateral shift, crouch, pelvis yaw, chest yaw, forward lean,
# side bend, head yaw, head pitch. The horizontal landing turns the back
# towards the camera; the vertical includes the rising stride before the drop.
BODY={
'H':[(16,(0,0,.067,6,8,-5,-3,0,1)),
 (21,(.02,-.02,.105,-10,-18,6,-6,-8,5)),
 (26,(.15,-.09,.22,-22,-47,16,12,-20,12)),
 (30,(.35,-.06,.285,20,12,23,-14,-3,13)),
 (35,(.59,.04,.37,66,100,32,12,53,21)),
 (40,(.65,.075,.348,78,118,37,12,69,23)),
 (49,(.67,.08,.32,72,105,31,6,63,18)),
 (55,(.68,.075,.32,63,95,30,5,52,15)),
 (61,(.73,.02,.30,35,22,26,-8,10,14)),
 (67,(.78,-.01,.24,5,-9,14,-7,2,6)),
 (75,(.80,-.01,.11,3,3,1,-4,0,0)),(81,(.82,0,.067,6,8,-5,-3,0,1))],
'V':[(16,(0,0,.067,6,8,-5,-3,0,1)),(21,(.01,0,.076,4,4,-4,-3,0,1)),
 (26,(.10,-.05,.20,-13,-25,12,10,-12,9)),
 (32,(.26,-.09,.30,-27,-45,17,-12,-19,10)),
 (36,(.35,-.10,.36,-30,-57,19,-15,-22,11)),
 (41,(.49,-.07,.20,-12,-35,-5,-13,-9,0)),
 (45,(.63,-.04,.155,0,-18,-14,-11,-3,-5)),
 (48,(.76,-.01,.235,9,2,16,-9,5,10)),
 (51,(.88,.02,.445,20,24,60,-10,12,39)),
 (55,(.89,.03,.44,22,27,63,-8,14,39)),
 (62,(.91,.03,.41,20,24,53,-7,12,32)),
 (68,(.94,.02,.37,15,17,36,-6,6,21)),
 (74,(.96,0,.25,8,13,18,-6,4,10)),
 (80,(.98,0,.10,6,8,-2,-3,0,1))]}
# From the weapon shoulder: wrist azimuth, vertical tilt and reach fraction.
# The last three channels orient the blade (azimuth, elevation, edge clock).
HAND={
'H':[(16,(-18,20,.52,-166,22,0)),(21,(-48,2,.65,-143,13,0)),
 (26,(-94,-13,.88,-99,4,0)),(29,(-66,-11,.97,-65,2,0)),
 (31,(2,-8,.9996,-9,1,0)),(34,(66,-8,.9996,80,0,0)),
 (37,(127,-14,.992,146,-7,0)),(42,(144,-17,.95,166,-12,0)),
 (53,(142,-18,.90,162,-13,0)),(60,(70,-10,.88,79,-2,0)),
 (66,(6,3,.78,6,13,0)),(74,(-20,15,.6,-104,67,0)),
 (81,(-18,20,.52,-166,22,0))],
'V':[(16,(-18,20,.52,-166,22,0)),(22,(-40,2,.60,-150,16,0)),
 (31,(-100,-17,.86,-112,-7,0)),(37,(-125,-22,.93,-129,-22,0)),
 (41,(-99,6,.78,-162,-23,-20)),(45,(-52,63,.83,-178,5,-83)),
 (47,(-27,71,.88,-158,80,-85)),(49,(-15,6,.997,-5,62,-90)),
 (51,(-11,-47,.9996,-4,-36,-90)),(55,(-11,-47,.9996,-4,-36,-90)),
 (62,(-13,-42,.96,-5,-32,-90)),(68,(-15,-9,.88,-9,5,-90)),
 (74,(-18,8,.73,-15,48,-90)),(80,(-18,20,.52,-166,22,0))]}
# Free left hand in ribcage space, relative to its shoulder (lateral, forward,
# height). It opens away from the hilt and trails the rapid torso rotation.
FREE={
'H':[(16,(.10,.11,-.45)),(26,(.35,.13,-.33)),(31,(.46,-.03,-.23)),
 (37,(.26,-.20,-.27)),(49,(.16,-.19,-.33)),(61,(.31,-.16,-.27)),(81,(.10,.11,-.45))],
'V':[(16,(.10,.11,-.45)),(31,(.42,.15,-.24)),(37,(.44,.12,-.23)),
 (45,(.32,.24,-.13)),(51,(.25,-.35,-.24)),(60,(.25,-.31,-.25)),
 (69,(.23,-.11,-.26)),(80,(.10,.11,-.45))]}
# Absolute sole targets / travel in the take. Each swing is followed by a plant.
STEPS={'H':{'L':[(23,35,.83,.14),(60,71,.10,.055)],
            'R':[(51,65,.43,.095),(66,81,.35,.075)]},
       'V':{'L':[(22,34,.37,.065),(37,50,.67,.24)],
            'R':[(31,44,.12,.065),(64,79,.78,.12)]}}

def gait(kind,f,side):
    travel=lift=0.
    for start,end,distance,height in STEPS[kind][side]:
        u=max(0,min(1,(f-start)/(end-start)))
        travel+=distance*(u*u*(3-2*u))
        lift+=height*sin(pi*u)**2
    return travel,lift

# Continuous 025412 take. Keys are source movie frames at 30 fps.
# Pelvis drop, pelvis/chest yaw, lean, bank, head yaw/pitch. World zero faces the review camera.
TURN_BODY=[
 (116,(.44,20,25,61,-8,16,38)),(126,(.405,18,20,46,0,12,32)),
 (133,(.235,5,6,24,9,4,17)),(137,(.19,77,110,-7,-5,82,0)),
 (141,(.25,139,163,8,-9,145,8)),(146,(.32,152,189,24,-14,164,17)),
 (154,(.355,144,180,38,-17,158,23)),(158,(.35,137,168,33,-16,141,18)),
 (162,(.32,120,146,23,-12,119,11)),(165,(.27,80,111,11,-10,81,7)),
 (169,(.25,38,53,8,-8,35,6)),(173,(.33,-9,-31,30,-10,-21,15)),
 (177,(.36,-48,-91,37,-8,-64,22)),(184,(.32,-46,-85,33,-3,-62,17)),
 (196,(.24,-32,-48,19,-2,-30,10)),(206,(.12,-8,-9,5,-3,-3,4)),
 (218,(.067,6,8,-5,-3,0,1))]
# Arm in chest-relative azimuth, followed by blade direction in world space.
TURN_HAND=[
 (116,(-35,-46,.995,-4,-36,-90)),(126,(-32,-53,.985,1,-32,-83)),
 (133,(-6,-67,.989,13,-25,-80)),(137,(-40,-44,.83,88,1,-60)),
 (141,(-51,-46,.77,180,-7,-46)),(145,(-38,-43,.82,244,-10,-32)),
 (152,(-20,-44,.86,256,-16,-24)),(157,(4,-48,.92,250,-21,-20)),
 (161.75,(20,-63,.99,235,-22.55,-12)),(164,(-18,-33,.97,205,-16,-7)),
 (166,(-22,5,1,143,4,0)),(168,(-4,11,1,91,6,0)),
 (170,(-10,8,1,48,3,0)),(173,(-28,1,1,-34,-2,0)),
 (176,(-32,-12,.998,-112,-9,0)),(182,(-46,-22,.92,-148,-14,0)),
 (193,(-41,-22,.84,-133,-18,0)),(202,(-38,-14,.77,-99,-15,0)),
 (210,(-24,13,.62,-124,34,0)),(218,(-18,20,.52,-166,22,0))]
TURN_FREE=[(116,(.25,-.35,-.24)),(133,(.39,.10,-.34)),(141,(.26,-.17,-.32)),
           (151,(.35,-.20,-.21)),(159,(.415,-.23,-.145)),(166,(.40,0,-.26)),(172,(.44,-.11,-.18)),(180,(.28,-.21,-.30)),
           (196,(.25,-.10,-.31)),(211,(.10,.11,-.45))]
# Ankle targets in armature space. Hold both planar coordinates AND the foot
# rotation during each plant, so turning the hips does not drag the toes.
# Channels: x, y, sole height, yaw, pitch. Source time is at 30 fps.
TURN_FEET = {
    'R': [
        (116, (-0.165, 0, 0, 9, 0)), (121, (-0.165, -0.48, 0.115, 7, 6)),
        (128, (-0.16, -1.24, 0, 8, 3)), (143, (-0.16, -1.24, 0, 8, 3)),
        (150, (0.09, -0.91, 0.085, 75, 15)), (155, (0.1, -0.82, 0.12, 90, 23)),
        (159, (0.115, -1.13, 0.19, 77, 28)), (162, (-0.2, -1.43, 0.14, 27, 31)),
        (164, (-0.43, -1.45, 0, -14, 48)), (193, (-0.43, -1.45, 0, -14, 48)),
        (198, (-0.33, -1.55, 0.065, -12, 14)), (205, (-0.165, -1.698, 0, -7.5, 0)),
        (218, (-0.165, -1.698, 0, -7.5, 0)),
    ],

}

# World-space knee headings fitted to the 025412 leg guides, in degrees.
TURN_KNEES = {
    'R': [
        (143, (66,)), (148, (62,)),
        (153, (8,)), (157, (-26,)),
        (162, (-65,)), (166, (-60,)),
        (170, (-36,)), (173, (-108,)),
        (176, (-152,)), (180, (-140,)),
        (185, (-144,)), (192, (-154,)),
        (197, (-134,)),
    ],
    'L': [
        (126, (-67,)), (132, (-65,)),
        (138, (-65,)), (143, (-64,)),
        (148, (-52,)), (153, (-38,)),
        (157, (-30,)), (162, (-52,)),
        (166, (-64,)), (170, (-64,)), (172.5, (-82,)),
        (176, (-100,)), (180, (-104,)),
        (185, (-116,)), (192, (-136,)),
        (197, (-146,)), (205, (-99,)),
    ],
}

def swing_progress(movie, first, last):
    t = max(0., min(1., (movie - first) / (last - first)))
    return t**3 * (10 - 15*t + 6*t*t)


def turn_foot(side, movie, curve):
    if side == 'R':
        return curve(TURN_FEET[side], movie)
    initial = (.16, -1.17, 0, 18, 4)
    pivot = (-.34, -1.12, 0, 88, 20)
    if movie <= 143:
        t = max(0., min(1., (movie - 128) / 15))
        progress = swing_progress(movie, 128, 143)
        arch = (4*t*(1-t))**3
        x, y, z, yaw, pitch = (a + (b-a)*progress for a, b in zip(initial, pivot))
        return x, y + .35*arch, z + .14*arch, yaw, pitch

    # The toe releases with zero speed. Travel to screen right leads the
    # forward step in depth, so the shin unfolds after passing the knee.
    x = -.34 + .66*swing_progress(movie, 164, 175.3) + .07*swing_progress(movie, 176, 192)
    y = -1.12 - .51*swing_progress(movie, 168.3, 179.5) + .09*swing_progress(movie, 180, 192)
    height = (.35*swing_progress(movie, 164, 170.5)
              - .29*swing_progress(movie, 170.5, 177.5) - .06*swing_progress(movie, 177.5, 192))
    yaw = 88 - 71*swing_progress(movie, 164, 180) - 5*swing_progress(movie, 180, 192)
    pitch = 20 + 12*swing_progress(movie, 164, 170) + 2*swing_progress(movie, 180, 192)
    return x, y, height, yaw, pitch


def eased(x):
    x=max(0,min(1,x))
    return x*x*(3-2*x)

class Sample:
    def __init__(self,key,t,curve):
        first,a,b,second,c,d,join=CUTS[key]
        self.time=t*LENGTH[key]
        end=span(a,b)
        f=a+(b-a)*min(1,self.time/end)
        g=c+(d-c)*max(0,(self.time-end-join)/span(c,d))
        alpha=max(0,min(1,(self.time-end)/join))
        self.mix=alpha*alpha*(3-2*alpha)
        self.first,self.second=first,second
        self.frames=f,g
        self.curve=curve
        self.advance=curve(BODY[first],b)[0]+.22-curve(BODY[second],c)[0]
        self.body=list(self.values(BODY))
        self.body[0]+=self.advance*self.mix
        self.free=Vector(self.values(FREE))
        self.weapon=[curve(HAND[k],v) for k,v in zip((first,second),(f,g))]
        self.movie_frame=78+1.25*self.time
        self.turn_weight=(eased((self.movie_frame-116)/8)*eased((214-self.movie_frame)/12)
                          if key=='VH' else 0.)
        if self.turn_weight:
            turn=list(curve(TURN_BODY,self.movie_frame))

            self.body[2:]=[v+(w-v)*self.turn_weight for v,w in zip(self.body[2:],turn)]
            self.free=self.free.lerp(Vector(curve(TURN_FREE,self.movie_frame)),self.turn_weight)
            self.turn_hand=curve(TURN_HAND,self.movie_frame)
    def values(self,table):
        a,b=[self.curve(table[k],v) for k,v in zip((self.first,self.second),self.frames)]
        return tuple(x+(y-x)*self.mix for x,y in zip(a,b))
    def foot(self,side):
        a,la=gait(self.first,self.frames[0],side)
        b,lb=gait(self.second,self.frames[1],side)
        # The trailing foot gathers in the join. The lead stays near the plant.
        w=self.mix
        return a+(b+self.advance-a)*w,la+(lb-la)*w+(.14 if side=='R' else .026)*sin(pi*w)**2

def source_cuts(key):
    if key=="VH":return [("025412",[(0,78),(44,133),(LENGTH[key],218)])]
    first,a,b,second,c,d,join=CUTS[key]
    end=span(a,b)
    # Display additional real frames through the authored change of direction.
    split=end+join//2
    return [(FILES[first],[(0,a),(end,b),(split,b+round(join*.625))]),
            (FILES[second],[(split+1,c-round((join-join//2-1)*1.25)),(end+join,c),(LENGTH[key],d)])]
