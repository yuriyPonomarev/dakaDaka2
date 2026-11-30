"""Two hand sockets sampled from the owner's sword-and-shield animation."""
import json
from math import radians, degrees, cos, sin, sqrt, atan2
from pathlib import Path
from mathutils import Matrix, Quaternion, Vector

V=Vector
Z=V((0,0,1))

class SwordGrip:
    def __init__(self,rig,source_blade,source_guard,source_tip,slope=-.25,lateral=-.030,height=.034):
        self.rig=rig
        self.guard=source_guard
        self.length=(source_tip-source_guard).length
        blade_axis=(source_tip-source_guard).normalized()
        across=(source_blade[2]-source_blade[6]).normalized()
        self.source=Matrix((across,blade_axis.cross(across).normalized(),blade_axis)).transposed().to_4x4()
        self.source.translation=source_guard
        ref=json.loads(Path(__file__).with_name('reference_grip.json').read_text())
        # Mirror about a plane through the shaft and the longitudinal palm axis.
        # Finger bases sit on opposing sides while the thumbs both face the guard.
        reflection=Matrix.Diagonal(V((1,-1,1)))
        mirror_rest=Matrix.Diagonal(V((-1,1,1)))
        self.hand={};self.fingers={};self.offset={}
        for side,along,sign in [('R',.086,1),('L',.215,-1)]:
            angles={}
            for name,data in ref.items():
                if not isinstance(data,dict):continue
                q=Quaternion(data['q']).to_matrix()
                if side=='L':
                    rr=rig.data.bones[name+'_R'].matrix_local.to_3x3()
                    ll=rig.data.bones[name+'_L'].matrix_local.to_3x3()
                    q=reflection@q@rr.inverted()@mirror_rest@ll
                angles[name]=q.to_quaternion()
            # The knuckle row follows the shaft. This preserves a distinct
            # axial band for each digit even while the forearm changes direction.
            rest=rig.data.bones['Hand_'+side].matrix_local
            digits=('Index','Middle','Ring','Little')
            base={d:rest.inverted()@rig.data.bones[d+'1_'+side].head_local for d in (*digits,'Thumb')}
            center=sum((base[d] for d in digits),V())/4
            row=(base['Index']-base['Little']).normalized()
            reach=(center-row*center.dot(row)).normalized()
            local=Matrix((row,reach,row.cross(reach))).transposed()
            shaft=Quaternion(V((0,1,0)),radians(8))@Z
            palm=V((-sqrt(1-slope*slope),sign*slope,0));palm=(palm-shaft*palm.dot(shaft)).normalized()
            world=Matrix((shaft,palm,shaft.cross(palm))).transposed()
            hand=(world@local.transposed()).to_quaternion()
            adjustment=hand@angles['Hand'].inverted()
            for name in angles:angles[name]=adjustment@angles[name]
            self.hand[side]=hand
            wrist=V((lateral,sign*height,-along))-hand@center
            def knuckle(d):return wrist+hand@base[d]
            self.offset[side]=wrist
            def finger_segment(name,head,target):
                b=rig.data.bones[name+'_'+side];parent=b.parent
                neutral=angles[name]
                direction=(target-head).normalized()
                angles[name]=(neutral@V((0,1,0))).rotation_difference(direction)@neutral
                relative=parent.matrix_local.inverted()@b.matrix_local
                self.fingers[b.name]=relative.to_quaternion().inverted()@angles[parent.name[:-2]].inverted()@angles[name]
                return head+direction*b.length
            for digit in digits:
                head=knuckle(digit)
                for j,clearance in enumerate((.030,.029,.0285),1):
                    radial=V((head.x,head.y,0))
                    k=min(1,clearance/radial.length)
                    radial.normalize()
                    tangent=Z.cross(radial)*sign
                    direction=-radial*sqrt(max(0,1-k*k))+tangent*k-Z*.018
                    head=finger_segment(digit+str(j),head,head+direction)
                if digit=='Index':index_tip=head
            thumb=knuckle('Thumb')
            # The thumb returns on the opposite side and closes onto the index.
            l1=rig.data.bones['Thumb1_'+side].length;l2=rig.data.bones['Thumb2_'+side].length
            target=index_tip+Z*.006
            ray=(target-thumb).normalized()
            reach=min((target-thumb).length,l1+l2-.0001)
            h=(l1*l1-l2*l2+reach*reach)/(2*reach)
            pole=(Z-ray*Z.dot(ray)).normalized()
            radius=sqrt(max(0,l1*l1-h*h))
            def clearance(a,b):
                d=b-a
                t=max(0,min(1,-(a.x*d.x+a.y*d.y)/max(1e-10,d.x*d.x+d.y*d.y)))
                v=a+d*t
                return sqrt(v.x*v.x+v.y*v.y)
            best=float('inf')
            for i in range(0,360,3):
                elbow=thumb+ray*h+(Quaternion(ray,radians(i))@pole)*radius
                end=thumb+ray*reach
                gap=min(clearance(thumb,elbow),clearance(elbow,end))
                # Carry the thumb around the outside of the binding to the index.
                cost=(max(0,.029-gap)*1000)**2+abs(elbow.z-target.z)*5
                if cost<best:best=cost;hinge=elbow
            thumb=finger_segment('Thumb1',thumb,hinge)
            finger_segment('Thumb2',thumb,target)

    def basis(self,kind,yaw,elevation,clock):
        y,e=map(radians,(yaw,elevation))
        forward=V((sin(y),-cos(y),0));side=V((cos(y),sin(y),0))
        blade=forward*cos(e)+Z*sin(e)
        # The width of the actual blade lies in the animated cutting plane.
        edge=side if kind=='Sweep' else forward*sin(e)-Z*cos(e)
        edge=Quaternion(blade,radians(clock))@edge
        return Matrix((edge,blade.cross(edge),blade)).transposed().to_quaternion()

    def position(self,p,kind,yaw,elev,clock,preferred,stretch,height=None,seat=0,basis=None):
        q=basis if basis is not None else self.basis(kind,yaw,elev,clock)
        off={k:q@Quaternion(Z,radians(seat[k]))@self.offset[k] for k in 'RL'}
        shoulder={k:p.base('UpperArm_'+k).translation for k in 'RL'}
        radii={};inner={}
        for k in 'RL':
            b=self.rig.data.bones
            u=(b['LowerArm_'+k].head_local-b['UpperArm_'+k].head_local).length
            v=(b['Hand_'+k].head_local-b['LowerArm_'+k].head_local).length
            # Keep wrist targets away from the folded elbow's reach limit.
            inner[k]=sqrt(u*u+v*v+2*u*v*cos(radians(125)))
            radii[k]=sqrt(u*u+v*v+2*u*v*cos(radians(1.8)))
        # Work in guard coordinates. The wrist offsets remain rigid throughout.
        c={k:shoulder[k]-off[k] for k in 'RL'}
        forward=p.chest_inv.inverted().to_quaternion()@Vector((0,-1,0))
        kit=[*off.values(),q@Vector((0,0,-.29)),Vector((0,0,0))]
        def push_distance(pos):
            amount=0.
            for offset in kit:
                pt=p.chest_inv@(pos+offset)
                high=min(1,max(0,(pt.z-1.64)/.16))
                amount=max(amount,pt.y+.365-.30*high)
            return amount
        # A transfer begins at the exact preceding wrist pair, including
        # extended contacts. Do not collapse that pose to the folded-arm cap.
        reach_scale=1. if basis is not None else .976
        guard=preferred.copy()
        for _ in range(20):
            guard+=forward*push_distance(guard)
            for k in 'RL':
                d=guard-c[k]
                if d.length<inner[k]:guard=c[k]+d.normalized()*inner[k]
                elif d.length>radii[k]*reach_scale:guard=c[k]+d.normalized()*radii[k]*reach_scale
        between=c['L']-c['R'];u=between.normalized()
        a=(radii['R']**2-radii['L']**2+between.length_squared)/(2*between.length)
        center=c['R']+a*u
        radius=sqrt(max(0,radii['R']**2-a*a))
        ray=guard-center;ray=(ray-u*ray.dot(u)).normalized()
        # Select the reachable branch that keeps the forearms behind their
        # palms. A lateral reach alone can put a straight arm across the chest.
        long={}
        for side in 'RL':
            rest=self.rig.data.bones['Hand_'+side].matrix_local.inverted()
            knuckle=rest@self.rig.data.bones['Middle1_'+side].head_local
            long[side]=q@Quaternion(Z,radians(seat[side]))@self.hand[side]@knuckle.normalized()
        def cost_at(i):
            trial=Quaternion(u,radians(i))@ray
            pos=center+radius*trial
            cost=.035*i*i+(push_distance(pos)*1800)**2
            for k in 'RL':
                v=pos+off[k]-shoulder[k]
                cost+=max(0,degrees(v.angle(long[k]))-40)**2
            if height is not None:cost+=30000*(pos.z-height)**2
            return cost
        angle=min(range(-84,85,4),key=cost_at)
        left,right=angle-4,angle+4
        for _ in range(12):
            a=left+(right-left)/3;b=right-(right-left)/3
            if cost_at(a)<cost_at(b):right=b
            else:left=a
        ray=Quaternion(u,radians((left+right)/2))@ray
        guard=guard.lerp(center+radius*ray,stretch)
        return q,guard,{k:guard+off[k] for k in 'RL'}

