using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // Atlas coordinates in pixels, top left origin. Insets protect the gutters in the mip chain.
        private static readonly Rect Limestone = new Rect(10, 10, 492, 492);
        private static readonly Rect RoseWindow = new Rect(520, 8, 496, 496);
        private static readonly Rect Flutes = new Rect(1032, 8, 240, 496);
        private static readonly Rect Palmette = new Rect(1544, 8, 240, 496);
        private static readonly Rect LeafCourse = new Rect(4, 520, 504, 240);
        private static readonly Rect Beads = new Rect(4, 776, 632, 112);
        private static readonly Rect Sill = new Rect(8, 904, 1008, 112);
        private static readonly Rect Tablet = new Rect(1032, 520, 496, 496);
        private static readonly Rect VotiveRose = new Rect(1544, 520, 496, 496);

        private static Color32 CutTint(Color32 source, float gain = 1f)
        {
            int value = Mathf.Clamp(Mathf.RoundToInt((135 + source.g * .62f) * gain), 0, 252);
            return C(value, value, value - 2, 10);
        }

        // Separate UVs for the carved front and the bed/joints. No decal geometry.
        private static void StoneQuad(Geo g, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal,
            Rect pattern, Color32 tint)
        {
            int start = g.v.Count;
            g.Quad(a, b, c, d, normal, tint);
            for (int i = start; i < g.v.Count; i++)
            {
                Vector3 p = g.v[i];
                g.uv[i] = FurnishingUV(p.Equals(a) || p.Equals(d) ? pattern.xMin : pattern.xMax,
                    p.Equals(a) || p.Equals(b) ? pattern.yMax : pattern.yMin);
            }
        }

        // Two corners per side give a clipped square or a regular octagon. Profiles share
        // their boundary rings, so no end caps are buried between courses.
        private static void StonePier(Geo g, Vector3 centre, float height, float halfWidth,
            float depth, Color32 block, Color32 trim, bool round, bool pedestal = false)
        {
            if (mDry) return;
            Vector3[] RingAt(float y, float radius, float clip)
            {
                float w = halfWidth * radius, d = depth * radius;
                float u = w * (1 - clip), v = d * (1 - clip);
                Vector3 P(float x, float z) => centre + V3(x, y, z);
                return new[] { P(-u,d), P(u,d), P(w,v), P(w,-v), P(u,-d), P(-u,-d), P(-w,-v), P(-w,v) };
            }
            Vector3[] last = RingAt(0, .978f, .09f);
            void Rise(float y, float r, float cut, Rect map, Color32 color)
            {
                var next = RingAt(y, r, cut);
                for (int i = 0; i < 8; i++)
                {
                    int j = (i + 1) % 8;
                    Vector3 outwards = last[i] + last[j] - 2 * centre;
                    outwards.y = 0;
                    bool bevel = (i & 1) != 0 && cut < .4f;
                    StoneQuad(g, last[i], last[j], next[j], next[i], outwards, bevel ? Limestone : map,
                        bevel ? Shade(color, .89f) : color);
                }
                last = next;
            }
            Color32 face = CutTint(block), lip = CutTint(trim, 1.07f), recess = CutTint(block, .72f);
            Rise(.04f, 1, .09f, Limestone, lip);
            Rise(.162f, 1, .09f, Sill, face);
            Rise(.208f, .92f, .09f, Limestone, lip);
            Rise(.24f, .88f, .09f, Limestone, recess);
            if (pedestal)
            {
                Rise(.302f, .81f, .1f, Sill, lip);
                Rise(1.11f, .81f, .1f, RoseWindow, face);
                Rise(1.15f, .86f, .1f, Limestone, recess);
                Rise(1.27f, .96f, .1f, Beads, face);
                Rise(1.30f, .98f, .1f, Limestone, lip);
            }
            else
            {
                float clip = round ? .5857864f : .133f;
                float r = round ? .69f : .79f;
                Rise(.31f, .88f, .1f, Beads, lip);
                Rise(.365f, r + .042f, clip, Limestone, face);
                Rise(.43f, r + .05f, clip, Sill, lip);
                Rise(.49f, r, clip, Limestone, recess);
                int courses = Mathf.CeilToInt((height - 1.04f) / 1.1f);
                for (int k = 1; k <= courses; k++)
                {
                    float top = Mathf.Lerp(.49f, height - .55f, k / (float)courses);
                    float radius = r - .065f * k / courses;
                    Rise(top - .024f, radius, clip, round ? Limestone : Flutes,
                        Shade(face, k % 2 == 0 ? .94f : 1f));
                    Rise(top - .012f, radius - .015f, clip, Limestone, recess);
                    Rise(top, radius, clip, Limestone, face);
                }
                Rise(height - .51f, r + .036f, clip, Limestone, lip);
                Rise(height - .45f, r + .036f, clip, Sill, face);
                Rise(height - .422f, r, clip, Limestone, recess);
                Rise(height - .211f, .948f, round ? .38f : .11f, Palmette, lip);
                Rise(height - .17f, .976f, .093f, Limestone, face);
                Rise(height - .14f, 1, .08f, Limestone, recess);
            }
            Rise(height - .025f, 1, .08f, pedestal ? Sill : Beads, lip);
            Rise(height, .962f, .08f, Limestone, face);

            Vector3 hub = centre + Vector3.up * height;
            int first = g.v.Count;
            for (int k = 0; k < last.Length; k++)
                g.Tri(hub, last[k], last[(k + 1) % 8], Vector3.up, face);
            StoneGrain(g, first, hub);
        }

        // Project unpatterned cut stone in metres, using a single projection per triangle.
        private static void StoneGrain(Geo g, int first, Vector3 origin)
        {
            for (int i = first; i < g.v.Count; i++)
            {
                Vector3 p = g.v[i] - origin, n = g.n[i];
                bool top = Mathf.Abs(n.y) > Mathf.Max(Mathf.Abs(n.x), Mathf.Abs(n.z));
                float x = !top && Mathf.Abs(n.x) > Mathf.Abs(n.z) ? p.z : p.x;
                float y = top ? p.z : p.y;
                g.uv[i] = FurnishingUV(256 + x * 202, 346 - y * 207);
            }
        }

        // Transfer only the new bed faces to the existing relief material. Leave the narrow
        // carved front and its bevel in the atlas. All three corners have one flat normal.
        private static void PaveBeds(Geo g, int first, Vector3 up, bool sides = false)
        {
            var trim = g.tm[RaidPropSlot];
            var paving = g.tm[RaidFloor];
            int keep = first;
            for (int i = first; i < trim.Count; i += 3)
            {
                float alignment = Mathf.Abs(Vector3.Dot(g.n[trim[i]], up));
                bool paved = alignment > .95f || (sides && alignment < .05f);
                for (int k = 0; k < 3; k++)
                {
                    if (paved) paving.Add(trim[i + k]);
                    else trim[keep++] = trim[i + k];
                }
            }
            trim.RemoveRange(keep, trim.Count - keep);
        }

        // Front of a niche or shelf, in its wall's local frame. The recessed back stays
        // inside the masonry. The leading edge is chamfered on the actual slab.
        private static void CarvedSlab(MiniModule m, Vector3 o, Vector3 axis, Vector3 front,
            float left, float right, float back, float depth, float low, float high, Color32 raw, Rect pattern)
        {
            if (mDry) return;
            var g = m.g;
            float b = Mathf.Min(.016f, (high - low) * .14f, (right - left) * .12f);
            Vector3 P(float x, float y, float d) => m.W(o + axis * x + Vector3.up * y + front * d);
            Vector3[] RectAt(float z, float bevel) => new[] {
                P(left+bevel,low+bevel,z), P(right-bevel,low+bevel,z),
                P(right-bevel,high-bevel,z), P(left+bevel,high-bevel,z) };
            var inner = RectAt(back, 0);
            var border = RectAt(depth - b, 0);
            var edge = RectAt(depth, b);
            var normals = new[] { -Vector3.up, axis, Vector3.up, -axis };
            int beds = g.tm[RaidPropSlot].Count;
            Color32 borderTone = CutTint(raw, .79f);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                StoneQuad(g, inner[i], inner[j], border[j], border[i], normals[i], Limestone, CutTint(raw, .82f));
                StoneQuad(g, border[i], border[j], edge[j], edge[i], normals[i] + front, Limestone, borderTone);
            }
            if (miniRaidLook) PaveBeds(g, beds, Vector3.up, true);
            StoneQuad(g, edge[0], edge[1], edge[2], edge[3], front, pattern,
                CutTint(raw, pattern == Tablet || pattern == VotiveRose ? .65f : .72f));
            if (back > .1f)
                StoneQuad(g, inner[0], inner[1], inner[2], inner[3], -front, Limestone, CutTint(raw, .61f));
        }

        // A freestanding crouching guardian. Local +Z points into the well, Y=0 is the
        // bearing plane. The wall-mounted demo gargoyle retains its separate corbel.
        private static void ArchiveGuardian(Geo g, Vector3 seat, Quaternion turn, Color32 source)
        {
            if (mDry) return;
            Vector3 P(float x, float y, float z) => seat + turn * V3(x,y,z);
            Color32 hide = CutTint(source, 1.01f), crest = C(247,244,218,10);
            Color32 skin = C(156,169,163,10), hollow = C(52,54,49,10);
            int start = g.v.Count;
            void Spur(Vector3 a, Vector3 b, float r, float end, Color32 tint) =>
                Limb(g,a,b,r,end,tint,Mathf.Min(.016f,r*.32f));

            // Oval sections across the spine, ordered from the back to the muzzle.
            void Mass(float x, Color32 tint, params (float z, float y, float w, float h)[] sections)
            {
                const int count = 10;
                Vector3[] prev = null;
                Vector3 axis = turn * Vector3.forward;
                foreach (var t in sections)
                {
                    Vector3 middle = P(x,t.y,t.z);
                    var rim = new Vector3[count];
                    for (int i=0; i<count; i++)
                    {
                        float a = Mathf.PI * 2 * i / count;
                        rim[i] = P(x+t.w*Mathf.Cos(a), t.y+t.h*Mathf.Sin(a), t.z);
                    }
                    for (int i=0; i<count; i++)
                    {
                        int j=(i+1)%count;
                        if (prev == null) g.Tri(middle,rim[i],rim[j],-axis,tint);
                        else g.Quad(prev[i],prev[j],rim[j],rim[i],rim[i]+rim[j]-2*middle,tint);
                    }
                    prev = rim;
                }
                var last = sections[sections.Length-1];
                for (int i=0; i<count; i++)
                    g.Tri(P(x,last.y,last.z),prev[i],prev[(i+1)%count],axis,tint);
            }
            Mass(0,hide,(-.465f,.37f,.14f,.16f),(-.28f,.42f,.29f,.33f),(.05f,.51f,.28f,.31f),
                (.26f,.57f,.345f,.38f),(.4f,.64f,.25f,.31f),(.53f,.73f,.16f,.2f));
            Mass(0,hide,(.24f,.83f,.19f,.18f),(.4f,.845f,.286f,.264f),(.57f,.791f,.257f,.226f),
                (.701f,.73f,.172f,.115f),(.804f,.68f,.137f,.072f));
            Mass(0,skin,(.458f,.574f,.14f,.134f),(.633f,.507f,.186f,.08f),(.763f,.514f,.12f,.064f));
            Mass(0,hollow,(.566f,.614f,.144f,.089f),(.741f,.595f,.112f,.041f));
            // Low ridge down the spine, visible from the gallery.
            Spur(P(0,.433f,-.45f),P(0,.73f,-.265f),.041f,.052f,skin);
            Spur(P(0,.717f,-.277f),P(0,.824f,.054f),.054f,.037f,skin);
            for(int side=-1; side<=1; side+=2)
            {
                Vector3 S(float x,float y,float z) => P(side*x,y,z);
                // Folded haunch, shin and weight-bearing paws.
                Mass(.265f*side,hide,(-.414f,.295f,.085f,.19f),(-.17f,.325f,.166f,.246f),(.03f,.275f,.101f,.135f));
                Spur(S(.314f,.278f,-.085f),S(.32f,.077f,-.216f),.096f,.074f,skin);
                Spur(S(.32f,.063f,-.26f),S(.30f,.065f,-.047f),.068f,.061f,hide);
                Spur(S(.258f,.604f,.226f),S(.35f,.348f,.152f),.137f,.089f,hide);
                Spur(S(.35f,.359f,.162f),S(.255f,.102f,.329f),.088f,.063f,hide);
                Spur(S(.25f,.096f,.289f),S(.247f,.074f,.419f),.079f,.061f,hide);
                for(int k=-1;k<=1;k++)
                {
                    float x=.246f+.056f*k;
                    Spur(S(x,.092f,.38f),S(x,.056f,.489f-.024f*k),.034f,.028f,hide);
                    Spur(S(x,.069f,.46f-.024f*k),S(x,.005f,.517f-.024f*k),.025f,.006f,crest);
                }

                // Recurved horns, brows hooding inset amber eyes and hooked canine teeth.
                Spur(S(.145f,.967f,.387f),S(.318f,1.17f,.315f),.095f,.063f,skin);
                Spur(S(.31f,1.153f,.323f),S(.355f,1.32f,.274f),.066f,.039f,hide);
                Spur(S(.353f,1.306f,.282f),S(.277f,1.502f,.246f),.04f,.004f,crest);
                Spur(S(.199f,.872f,.379f),S(.457f,1.008f,.166f),.078f,.012f,hide);
                // The socket follows the cheek back towards the ear. Its inner rim is
                // shared with the amber facets, with a dark slit along their centre.
                Vector3[] orbit = {
                    S(.056f,.826f,.688f), S(.121f,.881f,.676f), S(.19f,.915f,.616f),
                    S(.265f,.93f,.524f), S(.222f,.829f,.591f), S(.142f,.793f,.666f)
                };
                Vector3 iris = S(.144f,.848f,.674f);
                Vector3 gaze = turn * V3(.58f*side,.06f,1);
                Vector3[] rim = new Vector3[orbit.Length];
                for (int j=0; j<rim.Length; j++)
                    rim[j] = Vector3.Lerp(iris,orbit[j],.64f) + gaze*.008f;
                Vector3 glint = iris + gaze*.022f;
                Vector3 split = turn * V3(.009f * side,0,-.005f);
                for (int j=0; j<rim.Length; j++)
                {
                    int next=(j+1)%rim.Length;
                    g.Quad(orbit[j],orbit[next],rim[next],rim[j],gaze,hollow);
                    g.Tri(rim[j],rim[next],j==0 || j==5 ? glint-split : glint+split,gaze,j<3 ? C(206,116,42,2) : C(255,185,69,2));
                }
                g.Tri(rim[1],glint-split,glint+split,gaze,hollow);
                g.Tri(rim[5],glint+split,glint-split,gaze,hollow);
                Spur(S(.046f,.858f,.668f),S(.197f,.948f,.568f),.039f,.069f,hide);
                Spur(S(.178f,.938f,.58f),S(.358f,1.016f,.392f),.07f,.008f,crest);
                Spur(S(.111f,.764f,.664f),S(.215f,.797f,.543f),.032f,.054f,skin);
                Spur(S(.153f,.723f,.626f),S(.313f,.81f,.418f),.061f,.023f,hide);
                Spur(S(.069f,.714f,.802f),S(.106f,.7f,.804f),.021f,.017f,hollow);
                Spur(S(.119f,.66f,.721f),S(.127f,.532f,.748f),.032f,.005f,crest);
                Spur(S(.08f,.547f,.743f),S(.081f,.605f,.77f),.018f,.004f,crest);

                // Scalloped wing panels fan from a raised wrist. A narrow edge closes
                // the reverse side and gives the leading edge actual thickness.
                Vector3 joint=S(.639f,1.204f,-.144f);
                Vector3[] web={S(.228f,.664f,.184f),S(.382f,.41f,-.082f),S(.557f,.457f,-.108f),
                    S(.62f,.32f,-.214f),S(.703f,.579f,-.222f),S(.879f,.478f,-.33f),
                    S(.89f,.811f,-.322f),S(1.007f,.781f,-.374f),S(.92f,1.176f,-.307f),S(.951f,1.413f,-.308f)};
                Vector3 z=turn*Vector3.forward, offset=z*.027f;
                for(int i=1;i<web.Length;i++)
                {
                    Vector3 a=web[i-1], b=web[i];
                    g.Tri(joint,a,b,z,skin);
                    g.Tri(joint-offset,a-offset,b-offset,-z,skin);
                    g.Quad(a,b,b-offset,a-offset,(a+b)*.5f-joint,hide);
                    if ((i&1)==1) Spur(joint-offset*.5f,b-offset*.5f,.037f,.017f,hide);
                }
                Spur(web[0],joint,.085f,.063f,hide);
                Spur(joint,web[web.Length-1],.066f,.009f,crest);
                Spur(joint,S(.55f,1.37f,-.066f),.038f,.005f,crest);
            }
            StoneGrain(g,start,seat);
        }
    }
}
