using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        private static readonly Rect WornTread = new Rect(10,1035,1004,232);
        private static readonly Rect Lozenge = new Rect(5,1286,759,116);
        private static readonly Rect Forging = new Rect(8,1416,1008,112);
        private static readonly Rect GateRose = new Rect(7,1544,498,496);
        private static readonly Rect GateLeaf = new Rect(520,1544,496,496);
        private static readonly Color32 Wrought = C(220,215,203,10);
        private static readonly Color32 Rivet = C(158,123,73,2);

        private static Rect GateOak(int cut) => new Rect(1032 + 256 * (cut & 3),1036,240,1000);

        // Project the finish on the actual chamfered solid, including posts on sloping stairs.
        // The narrow edges use a crop from the board rather than another copy of the whole motif.
        private static void FacedBlock(Geo g, Vector3 centre, Vector3 size, Quaternion turn,
            Color32 tint, Rect face, float bevel, Rect? bed = null, bool grainAlongY = false)
        {
            if (mDry || size.x <= 0 || size.y <= 0 || size.z <= 0) return;
            int first = g.v.Count;
            Block(g,centre,size,turn,tint,bevel);
            Quaternion inv = Quaternion.Inverse(turn);
            for (int i=first;i<g.v.Count;i++)
            {
                Vector3 p = inv * (g.v[i] - centre), normal = inv * g.n[i];
                bool top = Mathf.Abs(normal.y) > .9f;
                bool side = Mathf.Abs(normal.x) > .9f;
                Rect patch = top ? bed ?? face : face;
                float u = p.x / size.x, v = p.y / size.y;
                if (top) v = p.z / size.z;
                else if (side) u = p.z / size.z;
                if (grainAlongY && !top && size.y < (side ? size.z : size.x)) (u,v) = (v,u);
                if (side && size.z < .45f*size.x) u *= size.z/size.x;
                if (top && grainAlongY)
                {
                    if (size.x > size.z) (u,v) = (v,u);
                }
                else if (top && !bed.HasValue) v *= Mathf.Min(1, size.z/size.y);
                g.uv[i] = FurnishingUV(patch.center.x + patch.width * Mathf.Clamp(u,-.5f,.5f),
                    patch.center.y - patch.height * Mathf.Clamp(v,-.5f,.5f));
            }
        }

        private static void MasonStep(Geo g, Vector3 lo, Vector3 hi, Color32 raw, float oldBevel)
        {
            if (!miniRaidLook) { Box(g,lo,hi,raw,oldBevel); return; }
            Vector3 size = hi-lo;
            bool alongX = size.x > size.z;
            float w = alongX ? size.x : size.z;
            float run = alongX ? size.z : size.x;
            Quaternion turn = alongX ? Quaternion.identity : Quaternion.Euler(0,90,0);
            float cap = Mathf.Min(.074f,size.y*.42f);
            // Keep the walk plane and the original stair nose exactly on the collider.
            Vector3 centre = (hi+lo)*.5f;
            // The riser is masonry even when a shaded trim colour no longer matches the last pick.
            MNotePick(Ashlar, raw);
            Box(g, lo, hi - Vector3.up*cap, raw, 0);
            int caps = g.tm[RaidPropSlot].Count;
            int count = Mathf.Max(1, Mathf.RoundToInt(w / .87f));
            float joint = w/count;
            for (int k=0;k<count;k++)
            {
                Vector3 c = centre + Vector3.up*((size.y-cap)*.5f) + turn * V3((k+.5f)*joint-w*.5f,0,0);
                FacedBlock(g,c,V3(joint,cap,run),turn,CutTint(raw,k%2==0?.79f:.73f),Sill,.009f,WornTread);
            }
            PaveBeds(g, caps, Vector3.up);
        }

        // Use the same joint spacing on inclined copings and gallery parapets.
        private static void Coping(Geo g, Vector3 a, Vector3 b, float width, float height, Color32 raw)
        {
            Vector3 delta = b-a;
            float length = delta.magnitude;
            if (length < .001f) return;
            Quaternion turn = Quaternion.LookRotation(delta)*Quaternion.Euler(0,90,0);
            int count = Mathf.Max(1, Mathf.RoundToInt(length/.95f));
            int caps = g.tm[RaidPropSlot].Count;
            for (int j=0; j<count; j++)
                FacedBlock(g,a+delta*((j+.5f)/count),V3(length/count,height,width),turn,
                    CutTint(raw,.75f),Lozenge,Mathf.Min(.015f,height*.15f),WornTread);
            PaveBeds(g, caps, turn * Vector3.up);
        }

        private static void Parapet(Geo g, Vector3 lo, Vector3 hi, Color32 raw)
        {
            Vector3 size=hi-lo;
            bool alongX=size.x>size.z;
            float cap=Mathf.Min(.103f,size.y*.32f);
            Vector3 inset=alongX ? Vector3.forward*.018f : Vector3.right*.018f;
            Box(g,lo+inset,hi-inset-Vector3.up*cap,raw,.012f);
            Vector3 c=(lo+hi)*.5f + Vector3.up*((size.y-cap)*.5f);
            Vector3 half=alongX ? Vector3.right*(size.x*.5f) : Vector3.forward*(size.z*.5f);
            Coping(g,c-half,c+half,Mathf.Min(size.x,size.z),cap,raw);
        }

        private static void RailTimber(Geo g, Vector3 a, Vector3 b, Color32 wood, bool collars = true)
        {
            Vector3 c=(a+b)*.5f, size=Vector3.Max(a,b)-Vector3.Min(a,b);
            int cut=Mathf.RoundToInt(11*c.x+17*c.y+31*c.z);
            bool post=size.y>size.x && size.y>size.z;
            int tone=Mathf.Clamp(wood.r*2+9,120,255);
            // Break long gallery beams at board joints so the grain keeps its scale.
            int axis = size.x > size.z ? 0 : 2;
            int boards = post ? 1 : Mathf.Max(1, Mathf.RoundToInt(size[axis]/2.45f));
            Vector3 section = size;
            section[axis] /= boards;
            for (int i=0; i<boards; i++)
            {
                Vector3 p = c;
                p[axis] += section[axis]*(i+.5f)-size[axis]*.5f;
                FacedBlock(g,p,section,Quaternion.identity,C(tone,tone-9,tone-12,10),GateOak(cut+i),
                    post ? .006f : .004f,null,true);
            }
            if (post && collars && size.y>.58f)
                PostCollars(g,c-Vector3.up*(size.y*.5f), size.y, Mathf.Max(size.x,size.z)*.54f);
        }

        private static void PostCollars(Geo g, Vector3 foot, float height, float half)
        {
            foreach (float y in new[]{.078f,height-.117f})
            {
                FacedBlock(g,foot+Vector3.up*y,V3(half*2.35f,.078f,half*2.35f),
                    Quaternion.identity,Wrought,Forging,.005f);
                Block(g,foot+Vector3.up*(y+.032f),V3(half*2.46f,.013f,half*2.46f),
                    Quaternion.identity,Rivet,0);
            }
        }

        private static void Handrail(Geo g, Vector3 a, Vector3 b, float half, Color32 raw, float? tip = null)
        {
            if (!miniRaidLook) { Limb(g,a,b,half,tip ?? half,raw,0); return; }
            Vector3 along=b-a;
            if (along.sqrMagnitude < .00001f) return;
            bool vertical = along.x*along.x+along.z*along.z < .000001f;
            if (vertical)
            {
                RailTimber(g,Vector3.Min(a,b)-V3(half,0,half),Vector3.Max(a,b)+V3(half,0,half),raw);
                return;
            }
            Quaternion turn=Quaternion.LookRotation(along)*Quaternion.Euler(0,90,0);
            FacedBlock(g,(a+b)*.5f,V3(along.magnitude,2*half,2*half),turn,
                C(216,207,198,10),GateOak(Mathf.RoundToInt(a.x+a.z)),.007f,null,true);
        }

        // The original socket has one metre of clearance on either side at the seam.
        // Splay the reveal towards each room so a 95 degree swing clears the return.
        private const float GateSpring = 2.32f, GateRise = .38f, GateMouth = 1.085f;
        private const int GateStones = 11;

        private static Vector2 GateCurve(int i,float radius,float extra = 0)
        {
            float t = Mathf.PI*i/GateStones;
            return new Vector2((radius+extra)*Mathf.Cos(t),GateSpring+(GateRise+extra)*Mathf.Sin(t));
        }

        // World-mapped masonry only needs the outline here. The original course builder
        // still runs dry to preserve every subsequent seeded pick and collision decision.
        private static void GateWall(MiniModule m, int side, Vector3 o, Vector3 u, Vector3 n)
        {
            Geo g=m.g;
            Vector3 At(float x,float y) => o + u*x + Vector3.up*y;
            float start=0;
            void Panel(float x0,float x1,float y)
            {
                if (x1>x0 && m.wallHeight>y)
                    g.Quad(At(x0,y),At(x1,y),At(x1,m.wallHeight),At(x0,m.wallHeight),n,Ashlar[0]);
            }
            for (int k=0;k<2;k++)
            {
                var socket=m.At(side,k);
                if (socket==Socket.Wall) continue;
                float centre=WallInner + (k==0 ? -SocketOffset : SocketOffset);
                bool open=socket==Socket.Open;
                float r=open ? GateMouth : DoorHalf;
                Panel(start,centre-r,0);
                start=centre+r;
                int count=open ? GateStones : 9;
                Vector3 Edge(int index)
                {
                    float t = Mathf.PI*index/count;
                    Vector2 v = open ? GateCurve(index,r) :
                        new Vector2(r*Mathf.Cos(t),DoorSpring+r*Mathf.Sin(t));
                    return At(centre+v.x,v.y);
                }
                for(int i=0;i<count;i++)
                {
                    Vector3 a=Edge(i), b=Edge(i+1);
                    Vector3 top=o+Vector3.up*m.wallHeight;
                    g.Quad(a,b,b+Vector3.up*(top.y-b.y),a+Vector3.up*(top.y-a.y),n,Ashlar[0]);
                }
            }
            Panel(start,WallInner*2,0);
        }

        private static void GateSurround(MiniModule m, Vector3 origin, Vector3 axis, Vector3 front)
        {
            Geo g=m.g;
            Vector3 P(Vector2 p,float d) => origin+axis*p.x+Vector3.up*p.y+front*d;
            for (int i=0;i<GateStones;i++)
            {
                bool key=i==GateStones/2;
                float depth=key?.146f:(i%2==0?.104f:.092f);
                var finish=CutTint(Trim[i%Trim.Length],i%2==0?1f:.93f);
                Vector2 a=GateCurve(i,GateMouth), b=GateCurve(i+1,GateMouth);
                Vector2 c=GateCurve(i+1,GateMouth,key?.423f:.349f), d=GateCurve(i,GateMouth,key?.423f:.349f);
                Vector3 inward=-(axis*(a.x+b.x)+Vector3.up*(a.y+b.y-2*GateSpring));
                StoneQuad(g,P(GateCurve(i,1.022f),-.5f),P(GateCurve(i+1,1.022f),-.5f),P(b,0),P(a,0),inward,Limestone,finish);
                CarvedWedge(g,P(a,-.012f),P(b,-.012f),P(c,-.012f),P(d,-.012f),front,depth+.012f,finish,
                    key ? GateRose : i%2==0 ? GateLeaf : Limestone);
            }
            foreach (int side in new[]{-1,1})
            {
                Vector3 outwards=side*axis;
                for (int k=0;k<5;k++)
                {
                    float lo=k*GateSpring/5, hi=(k+1)*GateSpring/5;
                    Vector3 a=origin+outwards*1.022f-front*.5f, b=origin+outwards*GateMouth;
                    StoneQuad(g,a+Vector3.up*lo,b+Vector3.up*lo,b+Vector3.up*hi,a+Vector3.up*hi,
                        -outwards,Limestone,CutTint(Ashlar[k]));
                }
                void Course(float bottom,float top,float width,float depth,Rect motif) =>
                    CarvedSlab(m,origin-m.c,outwards,front,GateMouth,GateMouth+width,-.023f,depth,bottom,top,Trim[1],motif);
                Course(0,.29f,.42f,.183f,Beads);
                Course(.29f,.39f,.376f,.16f,Sill);
                for (int k=0;k<3;k++) Course(.39f+.574f*k,.39f+.574f*(k+1),.341f,.109f,
                    k==1?GateLeaf:Flutes);
                Course(2.112f,2.188f,.38f,.134f,Sill);
                Course(2.188f,GateSpring,.41f,.169f,Lozenge);
            }
        }

        private static void CarvedWedge(Geo g,Vector3 a,Vector3 b,Vector3 c,Vector3 d,
            Vector3 front,float depth,Color32 tint,Rect pattern)
        {
            Vector3 centre=(a+b+c+d)*.25f;
            var corners=new[]{a,b,c,d};
            Vector3 Face(Vector3 p) => Vector3.MoveTowards(p,centre,.018f)+front*depth;
            for(int j=0;j<4;j++)
            {
                Vector3 p=corners[j], q=corners[(j+1)%4];
                Vector3 e=p+front*(depth-.016f), f=q+front*(depth-.016f);
                Vector3 normal=(p+q)*.5f-centre;
                StoneQuad(g,p,q,f,e,normal,Limestone,Shade(tint,.81f));
                StoneQuad(g,e,f,Face(q),Face(p),front+normal,Limestone,Shade(tint,1.08f));
            }
            StoneQuad(g,Face(a),Face(b),Face(c),Face(d),front,pattern,tint);
        }

        // The socket filler can also be used on a single outside wall. Close both
        // sides of the raised shoulders, behind the original rubble, within this half.
        private static void RubbleShoulders(Geo g)
        {
            void Back(float z, Vector3 normal) =>
                StoneQuad(g,V3(-1.04f,1.98f,z),V3(1.04f,1.98f,z),V3(1.04f,2.73f,z),
                    V3(-1.04f,2.73f,z),normal,Limestone,C(104,100,92,10));
            Back(.087f,Vector3.forward);
            Back(.044f,Vector3.back);
        }

        // Sealed entrances have a continuous locking bar and no usable pull ring.
        // The origin sits on the floor at the rear centre of the planking.
        private static void BarredEntrance(Geo g, Vector3 origin, Quaternion turn, bool chapel)
        {
            float height = chapel ? 3.2f : 1.7f, width = chapel ? 2.92f : 1.70f;
            int boards = chapel ? 12 : 8;
            float pitch = width/boards;
            Vector3 P(float x,float y,float z) => origin+turn*V3(x,y,z);
            FacedBlock(g,P(0,height*.5f,.031f),V3(width,height,.062f),turn,
                C(75,70,62,10),GateOak(0),.005f,null,true);
            for (int i=0; i<boards; i++)
            {
                float x = (i+.5f)*pitch-width*.5f;
                int t = (chapel ? 217 : 160)-i*13%32;
                FacedBlock(g,P(x,height*.5f,.101f),V3(pitch-.003f,height,.09f),turn,
                    C(t,t-9,t-11,10),GateOak(i),.01f,null,true);
            }
            foreach (float y in chapel ? new[]{.38f,1.08f,2.27f,2.86f} : new[]{.47f,1.125f})
            {
                FacedBlock(g,P(0,y,.169f),V3(width+.048f,.128f,.055f),turn,Wrought,Forging,.007f);
                for (int i=0; i<boards; i++)
                {
                    float x=(i+.5f)*pitch-width*.5f;
                    KitTubeW(g,P(x,y,.194f),P(x,y,.213f),.024f,.015f,6,Rivet,false,true,Vector3.up);
                }
            }
            float cy = chapel ? 1.682f : .805f, radius = chapel ? .282f : .129f;
            FacedBlock(g,P(0,cy,.179f),V3(radius*2,radius*2,.087f),turn*Quaternion.Euler(0,0,45),
                C(191,160,119,10),GateRose,.01f);
            if (!chapel)
            {
                // barred like the chapel's door, so it does not pass for one that opens (owner, 24 Dec 2026)
                foreach (float side in new[]{-1f,1f})
                    Limb(g,P(side*.77f,.3f,.238f),P(-side*.77f,1.4f,.238f),.032f,.032f,Iron,0);
                return;
            }
            foreach (float side in new[]{-1f,1f})
                Limb(g,P(side*1.35f,1.08f,.208f),P(-side*1.35f,2.27f,.208f),.045f,.045f,Iron,0);
            KitTubeW(g,P(0,cy,.218f),P(0,cy,.272f),.157f,.128f,10,Rivet,false,true,Vector3.up);
        }

        // Fixed fan above the door. Its lower edge stays above the moving leaf at every angle.
        private static void GateFrame(Geo g)
        {
            var wood=C(204,186,172,10);
            foreach (float side in new[]{-1f,1f})
                FacedBlock(g,V3(side*1.025f,1.158f,0),V3(.032f,2.316f,.134f),
                    Quaternion.identity,wood,GateOak(1),.006f,null,true);
            FacedBlock(g,V3(0,2.353f,0),V3(2.025f,.099f,.15f),Quaternion.identity,wood,GateOak(0),.007f,null,true);
            for (int i=0;i<GateStones;i++)
            {
                Vector2 a=GateCurve(i,1.014f,.014f), b=GateCurve(i+1,1.014f,.014f);
                foreach(int side in new[]{-1,1})
                {
                    Vector3 P(Vector2 p) => V3(p.x,p.y,side*.039f);
                    StoneQuad(g,V3(a.x,2.31f,side*.039f),V3(b.x,2.31f,side*.039f),P(b),P(a),
                        Vector3.forward*side,GateOak(i),wood);
                    if (i>=2 && i<=9)
                        Limb(g,V3(0,2.388f,side*.046f),P(a),.019f,.012f,Iron,0);
                }
            }
            foreach (int side in new[]{-1,1})
            {
                Vector3 p=V3(0,2.422f,side*.046f);
                KitTubeW(g,p,p+Vector3.forward*(side*.043f),.103f,.072f,10,Rivet,true,true,Vector3.up);
            }
            for(int j=0;j<3;j++)
            {
                float y=.325f+.81f*j;
                KitTubeW(g,V3(-.93f,y-.099f,0),V3(-.93f,y+.099f,0),.048f,.048f,10,Iron,true,true,Vector3.forward);
                Block(g,V3(-.971f,y,0),V3(.076f,.101f,.081f),Quaternion.identity,Iron,0);
            }
        }

        private static void GateLeafMesh(Geo g)
        {
            const float edge=-.057f, width=1.974f, centre=.93f;
            // Rebated joints have a dark core, so no light leaks through the board seams.
            Box(g,V3(edge,.034f,-.017f),V3(edge+width,2.28f,.017f),C(47,30,18,1),0);
            for(int i=0;i<8;i++)
            {
                int t=220-(i*17%35);
                FacedBlock(g,V3(edge+width*(i+.5f)/8,1.16f,0),V3(width/8-.002f,2.268f,.063f),
                    Quaternion.identity,C(t,t-6,t-5,10),GateOak(i),.006f,null,true);
            }
            foreach(int side in new[]{-1,1})
            {
                Vector3 P(float x,float y,float z) => V3(x,y,z*side);
                void Band(float x,float y,float w,float h,float z,float thickness) =>
                    FacedBlock(g,P(x,y,z),V3(w,h,thickness),Quaternion.identity,Wrought,Forging,.005f);
                void Stud(float x,float y,float z) =>
                    KitTubeW(g,P(x,y,z),P(x,y,z+.011f),.022f,.012f,7,Rivet,false,true,Vector3.up);
                foreach(float x in new[]{.114f,1.749f})
                    FacedBlock(g,P(x,1.158f,.043f),V3(.127f,2.247f,.027f),
                        Quaternion.identity,C(168,155,148,10),GateOak(1),.006f,null,true);
                foreach(float y in new[]{.325f,1.135f,1.945f})
                {
                    Band(.92f,y,1.787f,.091f,.059f,.027f);
                    foreach(float x in new[]{.198f,.365f,.693f,1.17f,1.485f,1.752f}) Stud(x,y,.072f);
                    foreach(float sign in new[]{-1f,1f})
                    {
                        Vector3 elbow=P(.38f,y+sign*.116f,.046f);
                        Limb(g,P(.261f,y,.046f),elbow,.025f,.018f,Iron,0);
                        Limb(g,elbow,P(.529f,y+sign*.107f,.046f),.018f,.006f,Iron,0);
                    }
                }
                foreach(float y in new[]{.105f,2.213f})
                    Band(centre,y,1.806f,.086f,.057f,.022f);

                // Cast escutcheon, pivot and a closed ring on each side.
                Vector3 pivot=P(1.539f,1.064f,.102f);
                KitTubeW(g,P(1.539f,1.064f,.034f),P(1.539f,1.064f,.079f),.125f,.111f,8,Iron,true,true,Vector3.up);
                KitTubeW(g,P(1.539f,1.064f,.073f),pivot,.05f,.035f,8,Rivet,false,true,Vector3.up);
                Vector3 RingPoint(int j)
                {
                    float t=j*Mathf.PI/7;
                    return pivot + V3(.082f*Mathf.Sin(t),.082f*(Mathf.Cos(t)-1),0);
                }
                for(int i=0;i<14;i++)
                    Limb(g,RingPoint(i),RingPoint(i+1),.013f,.013f,Rivet,0);
                foreach(float y in new[]{.725f,1.54f})
                {
                    FacedBlock(g,P(centre,y,.04f),V3(.22f,.22f,.026f),Quaternion.Euler(0,0,45),
                        C(177,145,98,10),GateRose,.007f);
                    Stud(centre,y,.052f);
                }
            }
        }
    }
}
