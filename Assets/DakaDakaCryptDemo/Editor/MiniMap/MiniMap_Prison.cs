using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // PRISON TOWER. Local frame: +X east, +Z north, Y up; interior |x|,|z| < 15.5. Angles are measured from +X towards +Z.
        //   Hall      round tower hall, radius 11, wall to y 11.2 (34 flat chord panels, all floors/roof/pit use the same panel
        //             breakpoints so nothing cracks), faceted conical roof to y 13. The corner masses are solid (grid colliders,
        //             PriMass); the two open sockets are 3.2 m wide tunnels (ceiling 3.4) into the hall: S x-8 (mouth at 209..234 deg)
        //             and E z-8 (mouth at 299..324 deg). The collapsed S x+8 door lies buried in the SE mass.
        //   Ground    y 0. Ring zone R 8.5..11 under the gallery: 11 slots of 22.25 deg from 324.4 deg (E mouth) round the north
        //             and west to 209.2 deg (S mouth): 8 jail cells (barred fronts at R 8.5, doors open / torn / shut, one collapsed)
        //             and 3 open alcoves (collapse rubble, guard alcove, forge alcove). Centre: guard post, brazier, crane over the
        //             pit. Chest in the open cell at 357.8 deg (10.1 m out).
        //   Stair     straight flight of 22 treads (0.25 m, edges x = -3.375 + 0.25 k, risers 0.1957) along the south wall,
        //             x -3.375..2.125, z hugging the wall..-8.1, to the gallery landing (y 4.5).
        //   Gallery   y 4.5 (slab 4.1..4.5), ring R 8.5..11 with railing at R 8.62; collapsed sector 53.5..72.2 deg. Upper cells
        //             behind arches at 0 (open, enterable), 45 (broken bars), 90 (shut), 135 (shut), 180 (torn door, enterable).
        //   Oubliette round shaft R 3.4 in the centre floor (railed), dungeon floor y -5, one straight stair of 24 treads
        //             (x -3.375..2.625, z +-0.65, risers 0.2), crane + hanging lantern, skeleton prisoner, bones, chains.
        //   Posts     Warden (4.6, 0, 3.9), Turnkey (-2.0, 0, -5.5). Chest (10.09, 0, -0.39).
        // ===================================================================================================================
        private const float PriR = 11f, PriRi = 8.5f, PriGal = 4.5f, PriSlab = 0.4f, PriTop = 11.2f, PriTunH = 3.4f;
        private const float PriPitR = 3.4f, PriPitY = -5f, PriStX0 = -3.375f, PriStZ = -8.1f;
        private const int PriStN = 22;
        private static readonly float[] PriUpAng = { 0f, 45f, 90f, 135f, 180f };
        private static readonly Vector3 PriLoMin = new Vector3(-15.5f, -0.5f, -15.5f), PriLoMax = new Vector3(15.5f, 4.25f, 15.5f);
        private static readonly Vector3 PriHiMin = new Vector3(-15.5f, 4.3f, -15.5f), PriHiMax = new Vector3(15.5f, 13f, 15.5f);
        private static readonly Vector3 PriPitMin = new Vector3(-3.7f, -5.5f, -3.7f), PriPitMax = new Vector3(3.7f, 0.2f, 3.7f);
        private static readonly Color32[] PriStrawPal = { C(176, 148, 76), C(160, 134, 66), C(190, 162, 88), C(150, 126, 64) };

        private sealed class PriPanel
        {
            public float a0, a1;
            public int kind;    // 0 plain, 1 upper cell (arch), 2 tunnel mouth (lintel only)
            public int id;      // kind 1: index in PriUpAng; kind 2: 0 south tunnel, 1 east tunnel
            public bool broken; // wall breached above y 7
            public Vector3 v0, v1, u, n;
            public float len;
        }

        private static readonly List<PriPanel> PriPanels = new List<PriPanel>();
        private static float PriS0, PriS1, PriE0, PriE1;

        private static void MM_Prison(MiniModule m)
        {
            m.wallHeight = 13f;
            MiniOwnRandom(3317,()=>PriSkeleton(m,V3(10.58f,0,-.27f),-90f));
            m.ruin = 0.4f;
            m.plinth = false;
            m.footRubble = false;
            m.wallCap = false;

            PriBuildPanels();
            PriFloor(m);
            PriWalls(m);
            PriRoof(m);
            PriPassage(m, false);
            PriPassage(m, true);
            PriMass(m);
            PriGroundSolid(m);
            PriGallery(m);
            PriStair(m);
            PriPit(m);
            PriCells(m);
            PriGuard(m);
            PriLights(m);
            PriDetails(m);

            m.Post(PriP(6.0f, 40f), PriYawFacing(-PriRad(40f)), "Warden");
            m.Post(PriP(5.8f, 250f), PriYawFacing(-PriRad(250f)), "Turnkey");
            m.Chest(PriP(10.1f, 357.8f));
        }

        // ------------------------------------------------------------------ small helpers

        private static Vector3 PriP(float r, float deg, float y = 0f)
        {
            float a = deg * Mathf.Deg2Rad;
            return new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a));
        }

        private static Vector3 PriRad(float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }

        /// <summary>Yaw (degrees) that turns an object's +Z (its front) along d.</summary>
        private static float PriYawFacing(Vector3 d) { return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

        private static float PriNorm(float a)
        {
            a %= 360f;
            if (a < 0f) a += 360f;
            return a;
        }

        /// <summary>Radius of the hall wall at an angle (the wall is a polygon of chords).</summary>
        private static float PriWallR(float deg)
        {
            foreach (PriPanel p in PriPanels)
            {
                float d = PriNorm(deg - p.a0), span = p.a1 - p.a0;
                if (d <= span)
                {
                    float half = span * 0.5f * Mathf.Deg2Rad, off = (d - span * 0.5f) * Mathf.Deg2Rad;
                    return PriR * Mathf.Cos(half) / Mathf.Cos(off);
                }
            }
            return PriR;
        }

        private static void PriBar(MiniModule m, Vector3 a, Vector3 b, float r, Color32 col)
        {
            Limb(m.g, m.W(a), m.W(b), r, r, col, 0f);
        }

        private static void PriBlk(MiniModule m, Vector3 local, Vector3 size, float yaw, Color32 col, float bevel = 0f)
        {
            Block(m.g, m.W(local), size, Quaternion.Euler(0f, yaw, 0f), col, bevel);
        }

        /// <summary>Colliders along a straight run (local points, XZ used): one axis-aligned box per piece of at most step metres.</summary>
        private static void PriSeg(MiniModule m, string name, Vector3 a, Vector3 b, float y0, float y1, float half, float step)
        {
            float len = Mathf.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z));
            int n = Mathf.Max(1, Mathf.CeilToInt(len / step));
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, (float)i / n), q = Vector3.Lerp(a, b, (float)(i + 1) / n);
                m.Solid(name, new Vector3(Mathf.Min(p.x, q.x) - half, y0, Mathf.Min(p.z, q.z) - half),
                    new Vector3(Mathf.Max(p.x, q.x) + half, y1, Mathf.Max(p.z, q.z) + half));
            }
        }

        private static void PriFan(Geo g, Vector3 c, Vector3 u, Vector3 up, Vector3 facing, float radius, Color32[] pal)
        {
            const int n = 9;
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * i / n, a1 = Mathf.PI * (i + 1) / n;
                g.Tri(c, c + u * (radius * Mathf.Cos(a0)) + up * (radius * Mathf.Sin(a0)), c + u * (radius * Mathf.Cos(a1)) + up * (radius * Mathf.Sin(a1)), facing, Pick(pal));
            }
        }

        // ------------------------------------------------------------------ the panel ring of the hall wall

        private static void PriAdd(float a0, float a1, int kind, int id)
        {
            var p = new PriPanel { a0 = a0, a1 = a1, kind = kind, id = id };
            p.v0 = PriP(PriR, a0);
            Vector3 v1 = PriP(PriR, a1);
            p.v1 = v1;
            Vector3 d = v1 - p.v0;
            p.len = d.magnitude;
            p.u = d / p.len;
            p.n = -(p.v0 + v1).normalized;
            float mid = (a0 + a1) * 0.5f;
            p.broken = kind == 0 && mid > 53.5f && mid < 81.5f;
            PriPanels.Add(p);
        }

        private static void PriGap(float a, float b)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt((b - a) / 11.5f));
            for (int i = 0; i < n; i++) PriAdd(Mathf.Lerp(a, b, (float)i / n), Mathf.Lerp(a, b, (float)(i + 1) / n), 0, 0);
        }

        private static void PriBuildPanels()
        {
            PriPanels.Clear();
            float sa = Mathf.Sqrt(PriR * PriR - 9.6f * 9.6f), sb = Mathf.Sqrt(PriR * PriR - 6.4f * 6.4f);
            PriS0 = Mathf.Atan2(-sa, -9.6f) * Mathf.Rad2Deg + 360f;   // south tunnel mouth 209.2 .. 234.4 deg
            PriS1 = Mathf.Atan2(-sb, -6.4f) * Mathf.Rad2Deg + 360f;
            PriE0 = PriS0 + 90f;                                      // east tunnel mouth 299.2 .. 324.4 deg
            PriE1 = PriS1 + 90f;
            var fixedI = new List<Vector4>();
            for (int i = 0; i < PriUpAng.Length; i++) fixedI.Add(new Vector4(PriUpAng[i] - 8.5f, PriUpAng[i] + 8.5f, 1f, i));
            fixedI.Add(new Vector4(PriS0, PriS1, 2f, 0f));
            fixedI.Add(new Vector4(PriE0, PriE1, 2f, 1f));
            fixedI.Sort((p, q) => p.x.CompareTo(q.x));
            float cur = -8.5f;
            foreach (Vector4 f in fixedI)
            {
                if (f.x > cur + 0.01f) PriGap(cur, f.x);
                if (f.z > 1.5f)
                {
                    for (int k = 0; k < 3; k++) PriAdd(Mathf.Lerp(f.x, f.y, k / 3f), Mathf.Lerp(f.x, f.y, (k + 1) / 3f), 2, (int)f.w);
                }
                else PriAdd(f.x, f.y, 1, (int)f.w);
                cur = f.y;
            }
            PriGap(cur, 351.5f);
        }

        // ------------------------------------------------------------------ floor, walls, roof

        private static void PriFloor(MiniModule m)
        {
            float[] rr = { PriPitR, 4.5f, 5.6f, 6.7f, 7.8f, 8.9f, 10f, PriR };
            foreach (PriPanel p in PriPanels)
                for (int i = 0; i < rr.Length - 1; i++)
                    Tile(m.g, m.W(PriP(rr[i], p.a0)), m.W(PriP(rr[i], p.a1)), m.W(PriP(rr[i + 1], p.a1)), m.W(PriP(rr[i + 1], p.a0)),
                        Vector3.up, Pick(Floor), 0.02f, R(0.008f, 0.03f));
        }

        private static void PriWalls(MiniModule m)
        {
            Geo g = m.g;
            Vector3 up = Vector3.up;
            foreach (PriPanel p in PriPanels)
            {
                Vector3 o = m.W(p.v0);
                if (p.kind == 0)
                {
                    float h = p.broken ? 7.0f + R(-0.3f, 0.5f) : PriTop;
                    Skin(g, o, p.u, up, p.n, p.len, h, 1.1f, 0.7f, Ashlar);
                    if (p.broken) PriBreach(m, p, h);
                }
                else if (p.kind == 2)
                {
                    Skin(g, o + up * PriTunH, p.u, up, p.n, p.len, PriTop - PriTunH, 1.1f, 0.7f, Ashlar);
                }
                else PriUpperCell(m, p);
                if (!p.broken)
                    Block(g, m.W(p.v0 + p.u * (p.len * 0.5f) + p.n * 0.12f + up * (PriTop - 0.15f)), new Vector3(p.len * 1.02f, 0.3f, 0.36f),
                        Quaternion.LookRotation(p.n, up), Pick(Trim), 0.02f);
            }
        }

        private static void PriBreach(MiniModule m, PriPanel p, float h)
        {
            for (int i = 0; i < 3; i++)
            {
                float s = p.len * (0.2f + 0.3f * i);
                Block(m.g, m.W(p.v0 + p.u * s + p.n * 0.05f + Vector3.up * (h + 0.08f)), new Vector3(R(0.5f, 0.9f), R(0.25f, 0.5f), R(0.4f, 0.6f)),
                    Tumble(25f), Shade(Pick(Ashlar), 0.9f), 0.03f);
            }
        }

        private static void PriRoof(MiniModule m)
        {
            float[] rr = { PriR, 8f, 5.2f, 2.8f };
            float[] yy = { PriTop, 11.9f, 12.4f, 12.8f };
            foreach (PriPanel p in PriPanels)
            {
                for (int i = 0; i < rr.Length - 1; i++)
                    Tile(m.g, m.W(PriP(rr[i], p.a0, yy[i])), m.W(PriP(rr[i], p.a1, yy[i])), m.W(PriP(rr[i + 1], p.a1, yy[i + 1])), m.W(PriP(rr[i + 1], p.a0, yy[i + 1])),
                        Vector3.down, Pick(Web), 0.02f, 0.012f);
                m.g.Tri(m.W(PriP(2.8f, p.a0, 12.8f)), m.W(PriP(2.8f, p.a1, 12.8f)), m.W(0f, 13f, 0f), Vector3.down, Pick(Web));
            }
        }

        // ------------------------------------------------------------------ upper cells (arches in the wall at gallery level)

        private static void PriUpperCell(MiniModule m, PriPanel p)
        {
            Geo g = m.g;
            Vector3 up = Vector3.up;
            bool enter = p.id == 0 || p.id == 4;
            float depth = enter ? 2.6f : 1.1f;
            var arch = new Arch(p.len * 0.5f, 1.1f, 2.4f);
            Vector3 o0 = m.W(p.v0), o2 = o0 + up * PriGal;
            Skin(g, o0, p.u, up, p.n, p.len, PriGal, 1.1f, 0.7f, Ashlar);
            Skin(g, o2, p.u, up, p.n, p.len, PriTop - PriGal, 1.1f, 0.7f, Ashlar, new[] { arch });
            Ring(g, o2, p.u, up, p.n, arch, Trim, 0.34f, 0.06f, 9);
            Reveal(g, o2, p.u, up, p.n, arch, depth, Trim, true, 9);

            Vector3 Lp(float u, float v, float d) { return p.v0 + p.u * u + up * v - p.n * d; }
            float uc = arch.uc, hw = arch.hw;
            Skin(g, m.W(Lp(uc - hw, PriGal, depth)), p.u, up, p.n, hw * 2f, arch.spring, 0.8f, 0.5f, Niche);
            PriFan(g, m.W(Lp(uc, PriGal + arch.spring, depth - 0.01f)), p.u, up, p.n, hw, Niche);
            Tile(g, m.W(Lp(uc - hw, PriGal, 0f)), m.W(Lp(uc + hw, PriGal, 0f)), m.W(Lp(uc + hw, PriGal, depth)), m.W(Lp(uc - hw, PriGal, depth)),
                up, Pick(Floor), 0.02f, 0.045f);
            if (enter)
                Block(g, m.W(Lp(uc, PriGal + 0.02f, 0.05f)), new Vector3(hw * 2f + 0.2f, 0.08f, 0.45f), Quaternion.LookRotation(p.n, up), Pick(Trim), 0.01f);

            int[] doors = { 2, 4, 1, 1, 3 };
            PriArchBars(m, p, arch, doors[p.id], enter);

            float fy = PriGal;
            switch (p.id)
            {
                case 0:
                    PriStraw(m, Lp(uc - 0.5f, fy, 1.8f), 0.7f);
                    KitBonePile(m, Lp(uc + 0.5f, fy, 1.5f), 0.4f);
                    PriSkeleton(m, Lp(uc, fy, 2.3f), PriYawFacing(p.n));
                    KitCandles(m, Lp(uc + 0.6f, fy, 2.2f), 0.15f, 3, PriHiMin, PriHiMax);
                    KitChain(m, Lp(uc - 0.6f, fy + 1.9f, 2.58f), Lp(uc - 0.18f, fy + 0.5f, 2.3f), 10);
                    break;
                case 1:
                    KitBonePile(m, Lp(uc - 0.2f, fy, 0.6f), 0.35f);
                    KitSkull(m, Lp(uc + 0.3f, fy, 0.5f), R(0f, 360f), 1f);
                    break;
                case 2:
                    PriSkeleton(m, Lp(uc, fy, 0.7f), PriYawFacing(p.n));
                    break;
                case 3:
                    KitBonePile(m, Lp(uc, fy, 0.5f), 0.45f);
                    break;
                default:
                    PriStraw(m, Lp(uc + 0.4f, fy, 1.6f), 0.7f);
                    KitBarrel(m, Lp(uc - 0.6f, fy, 2.2f), R(0f, 360f), false, true);
                    KitCrate(m, Lp(uc + 0.55f, fy, 2.2f), PriYawFacing(p.n) + 20f, 1f, true);
                    KitBonePile(m, Lp(uc + 0.1f, fy, 1.0f), 0.3f);
                    break;
            }
        }

        /// <summary>Iron bars across the arch of an upper cell; door 1 shut, 2 open, 3 torn off, 4 broken bars.</summary>
        private static void PriArchBars(MiniModule m, PriPanel p, Arch arch, int door, bool collide)
        {
            Vector3 up = Vector3.up;
            Vector3 Lp(float u, float v, float d) { return p.v0 + p.u * u + up * v - p.n * d; }
            Color32 iron = Shade(Iron, 1f);
            float uc = arch.uc, hw = arch.hw, gh = 0.55f;
            bool gap = door == 2 || door == 3;
            for (float s = -hw + 0.14f; s <= hw - 0.1f; s += 0.26f)
            {
                if (door == 4 && R(0f, 1f) < 0.5f) continue;
                bool inGap = gap && Mathf.Abs(s) < gh + 0.04f;
                float top = PriGal + arch.spring + Mathf.Sqrt(Mathf.Max(0.01f, hw * hw - s * s)) - 0.08f;
                float bottom = inGap ? PriGal + 2.3f : PriGal + 0.05f;
                if (top - bottom > 0.2f) PriBar(m, Lp(uc + s, bottom, -0.2f), Lp(uc + s, top, -0.2f), 0.02f, iron);
            }
            foreach (float hh in new[] { 0.15f, 1.2f })
            {
                float y = PriGal + hh;
                if (gap)
                {
                    PriBar(m, Lp(uc - hw + 0.05f, y, -0.2f), Lp(uc - gh, y, -0.2f), 0.025f, iron);
                    PriBar(m, Lp(uc + gh, y, -0.2f), Lp(uc + hw - 0.05f, y, -0.2f), 0.025f, iron);
                }
                else PriBar(m, Lp(uc - hw + 0.05f, y, -0.2f), Lp(uc + hw - 0.05f, y, -0.2f), 0.025f, iron);
            }
            PriBar(m, Lp(uc - hw + 0.05f, PriGal + 2.3f, -0.2f), Lp(uc + hw - 0.05f, PriGal + 2.3f, -0.2f), 0.03f, iron);
            Vector3 hinge = Lp(uc - gh, PriGal + 0.05f, -0.2f);
            if (door == 1) PriDoorLeaf(m, Lp(uc - gh, PriGal + 0.05f, -0.25f), p.u, up, gh * 2f, 2.2f);
            else if (door == 2) PriDoorLeaf(m, hinge, (p.n * 0.97f + p.u * 0.2f).normalized, up, gh * 2f, 2.2f);
            else if (door == 3) PriDoorLeaf(m, hinge + p.n * 0.1f, p.u, (up * 0.45f + p.n * 0.9f).normalized, gh * 2f, 2.2f);
            if (!collide) return;
            Vector3 bA = Lp(uc - hw, PriGal, -0.3f), bB = Lp(uc - gh, PriGal + 2.4f, 0.0f), bC = Lp(uc + gh, PriGal, -0.3f), bD = Lp(uc + hw, PriGal + 2.4f, 0.0f);
            m.Solid("UpperBars", Vector3.Min(bA, bB), Vector3.Max(bA, bB));
            m.Solid("UpperBars", Vector3.Min(bC, bD), Vector3.Max(bC, bD));
        }

        /// <summary>A barred door leaf standing at origin: width along dir, height along upv (both unit).</summary>
        private static void PriDoorLeaf(MiniModule m, Vector3 origin, Vector3 dir, Vector3 upv, float w, float h)
        {
            Color32 col = Shade(Iron, R(0.95f, 1.1f));
            Vector3 P(float s, float v) { return origin + dir * s + upv * v; }
            PriBar(m, P(0f, 0f), P(0f, h), 0.03f, col);
            PriBar(m, P(w, 0f), P(w, h), 0.03f, col);
            for (float s = 0.17f; s < w - 0.05f; s += 0.17f) PriBar(m, P(s, 0.1f), P(s, h - 0.05f), 0.016f, col);
            foreach (float v in new[] { 0.2f, h * 0.5f, h - 0.1f }) PriBar(m, P(0f, v), P(w, v), 0.025f, col);
            if (miniRaidLook)
            {
                Vector3 normal = Vector3.Cross(dir,upv).normalized;
                Quaternion turn = Quaternion.LookRotation(normal,upv);
                void Plate(float x,float y,float width,float height)
                {
                    Vector3 c = m.W(P(x,y));
                    FacedBlock(m.g,c,V3(width,height,.077f),turn,Wrought,Forging,.007f);
                    foreach (float side in new[]{-1f,1f})
                    foreach (float dx in new[]{-.33f,.33f})
                    {
                        Vector3 pin = c + dir*(width*dx) + normal*(side*.038f);
                        KitTubeW(m.g,pin,pin+normal*(side*.012f),.016f,.01f,6,Rivet,false,true,upv);
                    }
                }
                Plate(.113f,.2f,.29f,.103f);
                Plate(.113f,h-.1f,.29f,.103f);
                Plate(w-.104f,h*.5f,.217f,.185f);
            }
            else PriBlk(m, P(w - .12f, h * .5f), new Vector3(.1f, .14f, .08f), 0f, Shade(Iron, .8f), 0f);
        }

        // ------------------------------------------------------------------ the two tunnels

        private static void PriPassage(MiniModule m, bool east)
        {
            Vector3 up = Vector3.up;
            var V = new List<Vector3>();
            int want = east ? 1 : 0, cnt = 0;
            foreach (PriPanel p in PriPanels)
                if (p.kind == 2 && p.id == want)
                {
                    if (cnt == 0) V.Add(p.v0);
                    V.Add(p.v1);
                    cnt++;
                }
            Vector3 Near(Vector3 v) { return east ? new Vector3(15.5f, 0f, v.z) : new Vector3(v.x, 0f, -15.5f); }
            for (int i = 0; i < 3; i++)
            {
                Vector3 n0 = Near(V[i]), n1 = Near(V[i + 1]), f0 = V[i], f1 = V[i + 1];
                int rows = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max((f0 - n0).magnitude, (f1 - n1).magnitude) / 1.3f));
                for (int r = 0; r < rows; r++)
                {
                    float t0 = (float)r / rows, t1 = (float)(r + 1) / rows;
                    Vector3 a = Vector3.Lerp(n0, f0, t0), b = Vector3.Lerp(n1, f1, t0), c = Vector3.Lerp(n1, f1, t1), d = Vector3.Lerp(n0, f0, t1);
                    Tile(m.g, m.W(a), m.W(b), m.W(c), m.W(d), up, Pick(Floor), 0.02f, R(0.008f, 0.03f));
                    Vector3 hh = up * PriTunH;
                    Tile(m.g, m.W(a + hh), m.W(b + hh), m.W(c + hh), m.W(d + hh), Vector3.down, Pick(Web), 0.02f, 0.012f);
                }
            }
            Vector3 across = (Near(V[3]) - Near(V[0])).normalized;
            Vector3 u0 = V[0] - Near(V[0]), u3 = V[3] - Near(V[3]);
            float l0 = u0.magnitude, l3 = u3.magnitude;
            u0 /= l0;
            u3 /= l3;
            Skin(m.g, m.W(Near(V[0])), u0, up, across, l0, PriTunH, 1.1f, 0.6f, Ashlar);
            Skin(m.g, m.W(Near(V[3])), u3, up, -across, l3, PriTunH, 1.1f, 0.6f, Ashlar);
            Vector3 tp = Near(V[0]) + u0 * 4.5f + up * 2.1f;
            KitWallTorch(m, tp, PriYawFacing(-across), PriLoMin, PriLoMax);
        }

        // ------------------------------------------------------------------ solid masses (colliders only)

        /// <summary>0 free, 1 solid, 2 solid above the tunnel ceiling, 3 solid with an upper cell cut out.</summary>
        private static int PriMassCode(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            if (r < PriR - 0.35f) return 0;
            if (z < 0f && x > -9.6f && x < -6.4f) return 2;
            if (x > 0f && z > -9.6f && z < -6.4f) return 2;
            if (Mathf.Abs(z) < 1.1f && Mathf.Abs(x) > 10.8f && Mathf.Abs(x) < 13.55f) return 3;
            return 1;
        }

        private static void PriMass(MiniModule m)
        {
            const int N = 78;
            float st = 31f / N;
            for (int j = 0; j < N; j++)
            {
                float z = -15.5f + (j + 0.5f) * st, z0 = z - st * 0.5f, z1 = z + st * 0.5f;
                int start = 0, cur = PriMassCode(-15.5f + 0.5f * st, z);
                for (int i = 1; i <= N; i++)
                {
                    int code = i < N ? PriMassCode(-15.5f + (i + 0.5f) * st, z) : -1;
                    if (code == cur) continue;
                    if (cur > 0)
                    {
                        float x0 = -15.5f + start * st, x1 = -15.5f + i * st;
                        if (cur == 1) m.Solid("Mass", new Vector3(x0, 0f, z0), new Vector3(x1, 13f, z1));
                        else if (cur == 2) m.Solid("Mass", new Vector3(x0, PriTunH, z0), new Vector3(x1, 13f, z1));
                        else
                        {
                            m.Solid("Mass", new Vector3(x0, 0f, z0), new Vector3(x1, PriGal, z1));
                            m.Solid("Mass", new Vector3(x0, 8.0f, z0), new Vector3(x1, 13f, z1));
                        }
                    }
                    start = i;
                    cur = code;
                }
            }
        }

        private static bool PriGroundCell(float x, float z)
        {
            if (Mathf.Sqrt(x * x + z * z) < PriPitR - 0.28f) return false;
            if (x > -3.3f && x < 3.0f && Mathf.Abs(z) < 0.75f) return false;
            return true;
        }

        /// <summary>The ground below y 0 (solid down to -5.4) with the round shaft left open, and the dungeon floor.</summary>
        private static void PriGroundSolid(MiniModule m)
        {
            const float lo = -5.4f;
            m.Solid("Ground", new Vector3(-15.5f, lo, 3.6f), new Vector3(15.5f, 0f, 15.5f));
            m.Solid("Ground", new Vector3(-15.5f, lo, -15.5f), new Vector3(15.5f, 0f, -3.6f));
            m.Solid("Ground", new Vector3(-15.5f, lo, -3.6f), new Vector3(-3.6f, 0f, 3.6f));
            m.Solid("Ground", new Vector3(3.6f, lo, -3.6f), new Vector3(15.5f, 0f, 3.6f));
            const int n = 18;
            float st = 7.2f / n;
            for (int j = 0; j < n; j++)
            {
                float z = -3.6f + (j + 0.5f) * st;
                int run = -1;
                for (int i = 0; i <= n; i++)
                {
                    bool on = i < n && PriGroundCell(-3.6f + (i + 0.5f) * st, z);
                    if (on && run < 0) run = i;
                    else if (!on && run >= 0)
                    {
                        m.Solid("Ground", new Vector3(-3.6f + run * st, lo, z - st * 0.5f), new Vector3(-3.6f + i * st, 0f, z + st * 0.5f));
                        run = -1;
                    }
                }
            }
            m.Solid("PitFloor", new Vector3(-3.6f, lo, -3.6f), new Vector3(3.6f, PriPitY, 3.6f));
        }

        // ------------------------------------------------------------------ the gallery (y 4.5)

        private static bool PriGalleryGap(PriPanel p)
        {
            if (p.a0 > 255.5f && p.a1 < 289f) return true;     // the stair well
            if (p.a0 > 53.3f && p.a1 < 72.5f) return true;     // the collapsed sector
            return false;
        }

        private static bool PriGalCell(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            if (r < 8.2f || r > 11.3f) return false;
            float a = PriNorm(Mathf.Atan2(z, x) * Mathf.Rad2Deg);
            if (a > 257.8f && a < 286.6f) return false;
            if (a > 55.3f && a < 70.4f) return false;
            return true;
        }

        private static void PriGalCap(MiniModule m, float deg, float sign)
        {
            Vector3 t = new Vector3(-Mathf.Sin(deg * Mathf.Deg2Rad), 0f, Mathf.Cos(deg * Mathf.Deg2Rad)) * sign;
            Tile(m.g, m.W(PriP(PriRi, deg, PriGal - PriSlab)), m.W(PriP(PriR, deg, PriGal - PriSlab)), m.W(PriP(PriR, deg, PriGal)), m.W(PriP(PriRi, deg, PriGal)),
                t, Pick(Trim), 0.01f, 0.012f);
        }

        private static void PriRailPath(MiniModule m, List<Vector3> pts, float y, bool collide, bool skipFirstPost)
        {
            Color32 iron = Shade(Iron, 1.05f);
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 p = pts[i];
                if (!(i == 0 && skipFirstPost))
                {
                    PriBar(m, new Vector3(p.x, y, p.z), new Vector3(p.x, y + 1.08f, p.z), .035f, iron);
                    if (miniRaidLook) PostCollars(m.g,m.W(p.x,y,p.z),1.08f,.035f);
                }
                if (i == 0) continue;
                Vector3 q = pts[i - 1];
                PriBar(m, new Vector3(q.x, y + 0.55f, q.z), new Vector3(p.x, y + 0.55f, p.z), 0.018f, iron);
                PriBar(m, new Vector3(q.x, y + 1.05f, q.z), new Vector3(p.x, y + 1.05f, p.z), 0.024f, iron);
                if (miniRaidLook && Vector3.Distance(q,p) > .53f)
                {
                    Vector3 mid = (p+q)*.5f;
                    mid.y = y+.8f;
                    Vector3 span = (p-q).normalized*.117f;
                    foreach (float side in new[]{-1f,1f})
                    {
                        PriBar(m,mid+Vector3.up*.25f,mid+side*span,.012f,iron);
                        PriBar(m,mid-Vector3.up*.25f,mid+side*span,.012f,iron);
                    }
                }
                if (collide) PriSeg(m, "Rail", q, p, y, y + 1.1f, 0.08f, 1.4f);
            }
        }

        private static List<Vector3> PriArc(float r, float a0, float a1, float stepDeg)
        {
            var l = new List<Vector3>();
            int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(a1 - a0) / stepDeg));
            for (int i = 0; i <= n; i++) l.Add(PriP(r, a0 + (a1 - a0) * i / n));
            return l;
        }

        private static void PriGallery(MiniModule m)
        {
            Geo g = m.g;
            Vector3 up = Vector3.up;
            float[] rr = { PriRi, 9.75f, PriR };
            float stA0 = 999f, stA1 = -1f, cA0 = 999f, cA1 = -1f;
            foreach (PriPanel p in PriPanels)
            {
                if (p.a0 > 255.5f && p.a1 < 289f) { stA0 = Mathf.Min(stA0, p.a0); stA1 = Mathf.Max(stA1, p.a1); }
                if (p.a0 > 53.3f && p.a1 < 72.5f) { cA0 = Mathf.Min(cA0, p.a0); cA1 = Mathf.Max(cA1, p.a1); }
            }
            int count = PriPanels.Count;
            for (int k = 0; k < count; k++)
            {
                PriPanel p = PriPanels[k];
                if (PriGalleryGap(p)) continue;
                for (int i = 0; i < 2; i++)
                {
                    Vector3 a = PriP(rr[i], p.a0, PriGal), b = PriP(rr[i], p.a1, PriGal), c = PriP(rr[i + 1], p.a1, PriGal), d = PriP(rr[i + 1], p.a0, PriGal);
                    Tile(g, m.W(a), m.W(b), m.W(c), m.W(d), up, Pick(Floor), 0.02f, R(0.008f, 0.03f));
                    Vector3 hh = up * -PriSlab;
                    Tile(g, m.W(a + hh), m.W(b + hh), m.W(c + hh), m.W(d + hh), Vector3.down, Pick(Web), 0.02f, 0.012f);
                }
                Vector3 q0 = PriP(PriRi, p.a0, PriGal - PriSlab), q1 = PriP(PriRi, p.a1, PriGal - PriSlab);
                Tile(g, m.W(q0), m.W(q1), m.W(q1 + up * PriSlab), m.W(q0 + up * PriSlab), -PriRad((p.a0 + p.a1) * 0.5f), Pick(Trim), 0.01f, 0.012f);
                PriPanel next = PriPanels[(k + 1) % count], prev = PriPanels[(k + count - 1) % count];
                if (PriGalleryGap(next)) PriGalCap(m, p.a1, 1f);
                if (PriGalleryGap(prev) && Mathf.Abs(p.a0 - stA1) > 0.3f) PriGalCap(m, p.a0, -1f);
            }

            // landing at the head of the stair
            float xe = PriStX0 + 0.25f * PriStN, zw = -Mathf.Sqrt(PriR * PriR - xe * xe);
            Vector3 lA = new Vector3(xe, PriGal, PriStZ), lB = new Vector3(xe, PriGal, zw), lC = PriP(PriR, stA1, PriGal), lD = PriP(PriRi, stA1, PriGal);
            Tile(g, m.W(lA), m.W(lB), m.W(lC), m.W(lD), up, Pick(Floor), 0.02f, R(0.008f, 0.03f));
            Vector3 dn = up * -PriSlab;
            Tile(g, m.W(lA + dn), m.W(lB + dn), m.W(lC + dn), m.W(lD + dn), Vector3.down, Pick(Web), 0.02f, 0.012f);
            Tile(g, m.W(lA + dn), m.W(lD + dn), m.W(lD), m.W(lA), Vector3.forward, Pick(Trim), 0.01f, 0.012f);
            float tt = PriGal * PriStN / 23f;
            Tile(g, m.W(xe, tt, PriStZ), m.W(xe, tt, zw), m.W(xe, PriGal, zw), m.W(xe, PriGal, PriStZ), Vector3.left, Pick(Trim), 0.01f, 0.012f);
            m.Solid("Landing", new Vector3(xe - 0.05f, PriGal - PriSlab, -10.8f), new Vector3(3.5f, PriGal, -8.0f));

            // floor collider: 0.5 m cells inside the ring, the stair well and the collapsed sector left out
            const int n = 44;
            float st = 22f / n;
            for (int j = 0; j < n; j++)
            {
                float z = -11f + (j + 0.5f) * st;
                int run = -1;
                for (int i = 0; i <= n; i++)
                {
                    bool on = i < n && PriGalCell(-11f + (i + 0.5f) * st, z);
                    if (on && run < 0) run = i;
                    else if (!on && run >= 0)
                    {
                        m.Solid("Gallery", new Vector3(-11f + run * st, PriGal - PriSlab, z - st * 0.5f), new Vector3(-11f + i * st, PriGal, z + st * 0.5f));
                        run = -1;
                    }
                }
            }

            // railing: from the stair head round the inner edge, with end rails at the collapse and at the dead end
            var path = new List<Vector3> { new Vector3(xe, 0f, PriStZ - 0.08f) };
            path.AddRange(PriArc(8.62f, stA1, cA0 + 360f, 8f));
            PriRailPath(m, path, PriGal, true, false);
            PriRailPath(m, PriArc(8.62f, cA1 + 360f, stA0 + 360f, 8f), PriGal, true, false);
            PriRailPath(m, new List<Vector3> { PriP(8.62f, cA0), PriP(10.9f, cA0) }, PriGal, true, true);
            PriRailPath(m, new List<Vector3> { PriP(8.62f, cA1), PriP(10.9f, cA1) }, PriGal, true, true);
            PriRailPath(m, new List<Vector3> { PriP(8.62f, stA0), PriP(10.9f, stA0) }, PriGal, true, true);
            // broken bars hanging at the collapse
            Color32 iron = Shade(Iron, 0.95f);
            PriBar(m, PriP(8.62f, cA0, PriGal + 1.05f), PriP(9.1f, cA0 + 3f, PriGal - 0.6f), 0.02f, iron);
            PriBar(m, PriP(8.62f, cA1, PriGal + 1.05f), PriP(8.9f, cA1 - 2f, PriGal + 0.1f), 0.02f, iron);

            // gallery dressing
            KitBonePile(m, PriP(9.7f, 200f, PriGal), 0.5f);
            KitBonePile(m, PriP(9.9f, 332f, PriGal), 0.45f);
            KitBarrel(m, PriP(10.2f, 225f, PriGal), R(0f, 360f), false, true);
            KitCrate(m, PriP(10.1f, 214f, PriGal), 20f, 1f, false);
            KitSkull(m, PriP(9.6f, 105f, PriGal), R(0f, 360f), 1f);
            PriSkeleton(m, PriP(9.3f, 145f, PriGal), PriYawFacing(-PriRad(145f)));

            // the collapse: slabs and rubble down on the ground floor
            float cm = (cA0 + cA1) * 0.5f;
            Rubble(g, m.W(PriP(9.7f, cm)), 2.1f, 1.5f, 42, Ashlar);
            for (int i = 0; i < 4; i++)
                Block(g, m.W(PriP(R(8.9f, 10.3f), R(cA0, cA1), R(0.5f, 1.1f))), new Vector3(R(1.4f, 2.1f), 0.4f, R(0.8f, 1.2f)), Tumble(24f), Shade(Pick(Floor), 0.9f), 0.03f);
            PriSeg(m, "Heap", PriP(9.3f, cm - 6f), PriP(9.3f, cm + 6f), 0f, 1.2f, 0.7f, 0.8f);
        }

        // ------------------------------------------------------------------ the stair to the gallery

        private static void PriStair(MiniModule m)
        {
            Geo g = m.g;
            Color32 iron = Shade(Iron, 1.05f);
            for (int j = 1; j <= PriStN; j++)
            {
                float x0 = PriStX0 + 0.25f * (j - 1), x1 = x0 + 0.25f;
                float top = PriGal * j / 23f;
                float xm = Mathf.Max(Mathf.Abs(x0), Mathf.Abs(x1));
                float zo = -Mathf.Sqrt(PriR * PriR - xm * xm) + 0.06f;
                MasonStep(g, m.W(x0, 0f, zo), m.W(x1, top, PriStZ), Pick(Trim), 0f);
                m.Solid("Stair", new Vector3(x0, 0f, zo), new Vector3(x1, top, PriStZ));
                m.Solid("StairRail", new Vector3(x0, top, PriStZ - 0.16f), new Vector3(x1, top + 1.1f, PriStZ - 0.02f));
            }
            // handrail on the open side
            float rz = PriStZ - 0.09f;
            int[] posts = { 1, 4, 7, 10, 13, 16, 19, 22 };
            float px = 0f, py = 0f;
            for (int i = 0; i < posts.Length; i++)
            {
                int j = posts[i];
                float x = PriStX0 + 0.25f * (j - 1) + 0.125f, y = PriGal * j / 23f;
                PriBar(m, new Vector3(x, y, rz), new Vector3(x, y + 1.08f, rz), 0.035f, iron);
                if (i > 0)
                {
                    PriBar(m, new Vector3(px, py + 0.55f, rz), new Vector3(x, y + 0.55f, rz), 0.018f, iron);
                    PriBar(m, new Vector3(px, py + 1.05f, rz), new Vector3(x, y + 1.05f, rz), 0.024f, iron);
                }
                px = x;
                py = y;
            }
            float xe = PriStX0 + 0.25f * PriStN;
            PriBar(m, new Vector3(px, py + 0.55f, rz), new Vector3(xe, PriGal + 0.55f, PriStZ - 0.08f), 0.018f, iron);
            PriBar(m, new Vector3(px, py + 1.05f, rz), new Vector3(xe, PriGal + 1.05f, PriStZ - 0.08f), 0.024f, iron);
            PriBar(m, new Vector3(xe, PriGal, PriStZ - 0.08f), new Vector3(xe, PriGal + 1.08f, PriStZ - 0.08f), 0.035f, iron);
        }

        // ------------------------------------------------------------------ the oubliette

        private static void PriPit(MiniModule m)
        {
            Geo g = m.g;
            Vector3 up = Vector3.up;
            Color32 iron = Shade(Iron, 1.05f);
            // lining
            foreach (PriPanel p in PriPanels)
            {
                Vector3 w0 = PriP(PriPitR, p.a0), w1 = PriP(PriPitR, p.a1);
                Vector3 u = w1 - w0;
                float len = u.magnitude;
                u /= len;
                Skin(g, m.W(w0 + up * PriPitY), u, up, -(w0 + w1).normalized, len, -PriPitY, 1.1f, 0.55f, Niche);
            }
            // dungeon floor
            float[] pr = { 1.1f, 2.25f, PriPitR };
            foreach (PriPanel p in PriPanels)
            {
                g.Tri(m.W(0f, PriPitY, 0f), m.W(PriP(pr[0], p.a0, PriPitY)), m.W(PriP(pr[0], p.a1, PriPitY)), up, Pick(Floor));
                for (int i = 0; i < pr.Length - 1; i++)
                    Tile(g, m.W(PriP(pr[i], p.a0, PriPitY)), m.W(PriP(pr[i], p.a1, PriPitY)), m.W(PriP(pr[i + 1], p.a1, PriPitY)), m.W(PriP(pr[i + 1], p.a0, PriPitY)),
                        up, Pick(Floor), 0.02f, R(0.008f, 0.03f));
            }
            // the stair down: 24 treads of 0.25 m, risers 0.2, along x, edges at x = -3.375 + 0.25 k
            for (int j = 1; j <= 24; j++)
            {
                float x0 = PriStX0 + 0.25f * (j - 1), x1 = x0 + 0.25f, top = -0.2f * j;
                MasonStep(g, m.W(x0, PriPitY, -0.65f), m.W(x1, top, 0.65f), Pick(Trim), 0f);
                m.Solid("PitStair", new Vector3(x0, -5.4f, -0.65f), new Vector3(x1, top, 0.65f));
                if (j % 2 == 1)
                {
                    float x2 = x1 + 0.25f, top2 = -0.2f * (j + 1);
                    m.Solid("PitStairRail", new Vector3(x0, top2, 0.6f), new Vector3(x2, top + 1.1f, 0.72f));
                    m.Solid("PitStairRail", new Vector3(x0, top2, -0.72f), new Vector3(x2, top + 1.1f, -0.6f));
                }
            }
            foreach (float zs in new[] { -0.67f, 0.67f })
            {
                float px = 0f, py = 0f;
                int idx = 0;
                for (int j = 1; j <= 24; j += 3)
                {
                    float x = PriStX0 + 0.25f * (j - 1) + 0.125f, y = -0.2f * j;
                    PriBar(m, new Vector3(x, y, zs), new Vector3(x, y + 1.08f, zs), 0.03f, iron);
                    if (idx > 0)
                    {
                        PriBar(m, new Vector3(px, py + 0.55f, zs), new Vector3(x, y + 0.55f, zs), 0.016f, iron);
                        PriBar(m, new Vector3(px, py + 1.05f, zs), new Vector3(x, y + 1.05f, zs), 0.022f, iron);
                    }
                    px = x;
                    py = y;
                    idx++;
                }
            }
            // railing round the opening, open at the head of the stair (165..195 deg)
            var rail = PriArc(3.62f, 195f, 525f, 10f);
            PriRailPath(m, rail, 0f, true, false);
            // crane over the opening with the hanging lantern
            Color32 wood = Pick(KitPlank);
            Box(g, m.W(-0.12f, 0f, 4.18f), m.W(0.12f, 3.7f, 4.42f), wood, 0.01f);
            Limb(g, m.W(0f, 3.5f, 4.3f), m.W(0f, 3.62f, 0.9f), 0.07f, 0.06f, wood, 0.01f);
            Limb(g, m.W(0f, 2.5f, 4.3f), m.W(0f, 3.5f, 2.7f), 0.045f, 0.045f, wood, 0.01f);
            m.Solid("Crane", new Vector3(-0.15f, 0f, 4.15f), new Vector3(0.15f, 3.7f, 4.45f));
            KitHangingLantern(m, new Vector3(0f, -1.3f, 0.9f), new Vector3(0f, 3.55f, 0.9f), PriPitMin, PriPitMax);
            // prisoner, bones, chains
            Vector3 sp = PriP(3.05f, 100f, PriPitY);
            PriSkeleton(m, sp, PriYawFacing(-PriRad(100f)));
            Vector3 wr = PriP(3.36f, 100f, PriPitY + 2.2f);
            KitChain(m, wr + new Vector3(-0.45f, 0f, 0f), sp + new Vector3(-0.3f, 0.45f, 0.1f), 12);
            KitChain(m, wr + new Vector3(0.45f, 0f, 0f), sp + new Vector3(0.3f, 0.45f, 0.1f), 12);
            PriBlk(m, wr + new Vector3(-0.45f, 0f, 0f), new Vector3(0.14f, 0.14f, 0.14f), 0f, iron, 0f);
            PriBlk(m, wr + new Vector3(0.45f, 0f, 0f), new Vector3(0.14f, 0.14f, 0.14f), 0f, iron, 0f);
            KitBonePile(m, PriP(2.6f, 258f, PriPitY), 0.5f);
            KitBonePile(m, PriP(2.7f, 330f, PriPitY), 0.4f);
            KitBonePile(m, PriP(2.9f, 40f, PriPitY), 0.35f);
            PriBucket(m, PriP(2.9f, 140f, PriPitY));
            Vector3 lg = PriP(3.1f, 305f, PriPitY);
            Box(g, m.W(lg.x - 0.25f, PriPitY, lg.z - 0.25f), m.W(lg.x + 0.25f, PriPitY + 0.4f, lg.z + 0.25f), Pick(Trim), 0.01f);
            KitOilLamp(m, lg + new Vector3(0f, 0.4f, 0f), PriPitMin, PriPitMax);
        }

        // ------------------------------------------------------------------ the ground ring: partitions, cells, alcoves

        private static void PriPartition(MiniModule m, float ang, float h)
        {
            Vector3 rad = PriRad(ang);
            Block(m.g, m.W(PriP(9.75f, ang, h * 0.5f)), new Vector3(0.26f, h, 2.5f), Quaternion.LookRotation(rad, Vector3.up), Pick(Ashlar), 0.025f);
            PriSeg(m, "CellWall", PriP(PriRi, ang), PriP(PriR, ang), 0f, h, 0.13f, 0.8f);
        }

        private static void PriCells(MiniModule m)
        {
            float w = (PriS0 + 360f - PriE1) / 11f;
            for (int k = 0; k <= 11; k++)
            {
                float h = PriGalleryGapAngle(PriE1 + w * k) ? (k == 4 ? 2.4f : 3.3f) : 4.1f;
                PriPartition(m, PriE1 + w * k, h);
            }
            PriPartition(m, PriS1, 4.1f);
            PriPartition(m, PriE0, 4.1f);

            int[] doors = { 2, 2, 1, 4, 0, 3, 1, 0, 2, 1, 0 };
            for (int k = 0; k < 11; k++)
            {
                float a0 = PriE1 + w * k, a1 = a0 + w, c = (a0 + a1) * 0.5f;
                if (doors[k] > 0) PriCellFront(m, a0, a1, doors[k]);
                PriCellInside(m, k, c, doors[k]);
            }
            // storage under the stair gallery
            KitBarrel(m, PriP(10.2f, 241f), 0f, false, false);
            KitCrate(m, PriP(10.1f, 245f), 10f, 1f, false);
            KitSack(m, PriP(10.3f, 238f), 0f);
            KitCrate(m, PriP(10.1f, 289f), -15f, 1f, false);
            KitBarrel(m, PriP(10.3f, 294f), 0f, true, false);
        }

        private static bool PriGalleryGapAngle(float a)
        {
            a = PriNorm(a);
            return a > 53.0f && a < 76.0f;
        }

        private static void PriCellFront(MiniModule m, float a0, float a1, int door)
        {
            Vector3 up = Vector3.up;
            Vector3 b0 = PriP(PriRi, a0), b1 = PriP(PriRi, a1);
            float len = (b1 - b0).magnitude;
            Vector3 d = (b1 - b0) / len, inn = -((b0 + b1) * 0.5f).normalized;
            float c = len * 0.5f, gw = 0.6f, top = 4.0f;
            bool gap = door >= 1 && door <= 3;
            Color32 iron = Shade(Iron, 1f);
            Vector3 At(float s, float yy) { return b0 + d * s + up * yy; }
            PriBar(m, At(0f, top), At(len, top), 0.04f, iron);
            foreach (float hy in new[] { 0.1f, 1.5f })
            {
                if (gap)
                {
                    PriBar(m, At(0f, hy), At(c - gw, hy), 0.03f, iron);
                    PriBar(m, At(c + gw, hy), At(len, hy), 0.03f, iron);
                }
                else PriBar(m, At(0f, hy), At(len, hy), 0.03f, iron);
            }
            if (gap) PriBar(m, At(c - gw, 2.4f), At(c + gw, 2.4f), 0.035f, iron);
            for (float s = 0.14f; s < len - 0.1f; s += 0.27f)
            {
                if (door == 4 && R(0f, 1f) < 0.45f) continue;
                bool inGap = gap && Mathf.Abs(s - c) < gw + 0.03f;
                PriBar(m, At(s, inGap ? 2.4f : 0.1f), At(s, top), 0.02f, iron);
            }
            Vector3 hinge = At(c - gw, 0f);
            if (door == 1) PriDoorLeaf(m, hinge, d, up, gw * 2f, 2.3f);
            else if (door == 2) PriDoorLeaf(m, hinge, (inn * 0.97f + d * 0.2f).normalized, up, gw * 2f, 2.3f);
            else if (door == 3) PriDoorLeaf(m, hinge + inn * 0.15f, d, (up * 0.45f + inn * 0.9f).normalized, gw * 2f, 2.3f);
            if (door == 1 || door == 4) PriSeg(m, "CellBars", b0, b1, 0f, 4.1f, 0.1f, 0.8f);
            else
            {
                PriSeg(m, "CellBars", b0, b0 + d * (c - gw), 0f, 4.1f, 0.1f, 0.8f);
                PriSeg(m, "CellBars", b0 + d * (c + gw), b1, 0f, 4.1f, 0.1f, 0.8f);
            }
        }

        private static void PriCellInside(MiniModule m, int k, float c, int door)
        {
            Geo g = m.g;
            Color32 iron = Shade(Iron, 1f);
            Vector3 inn = -PriRad(c);
            float inY = PriYawFacing(inn);
            switch (k)
            {
                case 0:
                    PriStraw(m, PriP(10.0f, c + 5f), 0.9f);
                    KitBonePile(m, PriP(10.3f, c - 4f), 0.4f);
                    KitChain(m, PriP(10.9f, c + 8f, 1.9f), PriP(10.5f, c + 8f, 0.15f), 10);
                    PriBucket(m, PriP(10.5f, c - 9f));
                    break;
                case 1:
                    PriStraw(m, PriP(10.0f, c - 8f), 0.7f);
                    KitChain(m, PriP(10.9f, c + 9f, 1.9f), PriP(10.5f, c + 9f, 0.15f), 10);
                    PriBlk(m, PriP(10.5f, c + 9f, 0.07f), new Vector3(0.22f, 0.06f, 0.22f), 0f, iron, 0f);
                    break;
                case 2:
                    PriStraw(m, PriP(10.2f, c + 4f), 0.8f);
                    PriSkeleton(m, PriP(10.4f, c - 3f), inY);
                    KitChain(m, PriP(10.9f, c - 6f, 2.0f), PriP(10.4f, c - 4f, 0.5f), 10);
                    PriBucket(m, PriP(10.5f, c + 9f));
                    break;
                case 3:
                    Rubble(g, m.W(PriP(9.6f, c)), 2.0f, 1.5f, 40, Ashlar);
                    for (int i = 0; i < 3; i++)
                        Block(g, m.W(PriP(R(9.0f, 10.2f), c + R(-8f, 8f), R(0.4f, 1.0f))), new Vector3(R(1.2f, 1.9f), 0.4f, R(0.7f, 1.1f)), Tumble(24f), Shade(Pick(Floor), 0.9f), 0.03f);
                    PriSeg(m, "Heap", PriP(8.9f, c - 8f), PriP(8.9f, c + 8f), 0f, 1.4f, 0.9f, 0.8f);
                    PriSeg(m, "Heap", PriP(10.2f, c - 8f), PriP(10.2f, c + 8f), 0f, 1.4f, 0.9f, 0.8f);
                    break;
                case 4:
                    Rubble(g, m.W(PriP(9.9f, c)), 1.8f, 1.2f, 30, Ashlar);
                    Chips(g, m.W(PriP(8.8f, c - 8f)), m.W(PriP(10.8f, c + 8f)), 8, Ashlar);
                    PriSeg(m, "Heap", PriP(9.8f, c - 5f), PriP(9.8f, c + 5f), 0f, 1.1f, 0.7f, 0.8f);
                    break;
                case 5:
                    PriStraw(m, PriP(10.1f, c - 4f), 0.8f);
                    KitBonePile(m, PriP(10.4f, c + 5f), 0.35f);
                    KitSkull(m, PriP(9.6f, c - 7f), R(0f, 360f), 1f);
                    PriBucket(m, PriP(10.6f, c + 10f));
                    break;
                case 6:
                    PriStraw(m, PriP(10.1f, c + 3f), 0.9f);
                    KitBonePile(m, PriP(10.3f, c - 4f), 0.5f);
                    KitChain(m, PriP(10.9f, c - 6f, 1.9f), PriP(10.5f, c - 6f, 0.15f), 10);
                    break;
                case 7:
                    KitWeaponRack(m, PriP(10.35f, c), inY);
                    KitCrate(m, PriP(10.1f, c + 8f), inY + 15f, 1f, false);
                    KitSack(m, PriP(10.3f, c - 8f), 0f);
                    break;
                case 8:
                    PriStraw(m, PriP(10.0f, c + 5f), 0.8f);
                    KitBarrel(m, PriP(10.3f, c - 7f), 0f, false, true);
                    KitCrate(m, PriP(10.2f, c + 8f), inY, 1f, true);
                    break;
                case 9:
                    PriStraw(m, PriP(10.2f, c - 4f), 0.8f);
                    KitBonePile(m, PriP(10.4f, c + 4f), 0.4f);
                    PriBucket(m, PriP(10.5f, c + 9f));
                    break;
                default:
                    PriAnvil(m, PriP(9.7f, c - 2f), inY + 90f);
                    KitBarrel(m, PriP(10.3f, c + 8f), 0f, false, false);
                    KitCrate(m, PriP(10.2f, c - 9f), inY, 1f, false);
                    KitSack(m, PriP(9.9f, c + 5f), 0f);
                    break;
            }
        }

        // ------------------------------------------------------------------ centre: guard post

        private static void PriGuard(MiniModule m)
        {
            float tc = 131.3f;
            float ty = PriYawFacing(-PriRad(tc));
            KitTable(m, PriP(6.0f, tc), ty, 1.9f, 0.9f);
            KitBench(m, PriP(5.0f, tc), ty, 1.7f);
            KitStool(m, PriP(7.0f, tc), R(0f, 360f));
            Vector3 top = PriP(6.0f, tc);
            KitCandles(m, new Vector3(top.x, 0.82f, top.z), 0.15f, 4, PriLoMin, PriLoMax);
            KitScroll(m, new Vector3(top.x + 0.3f, 0.82f, top.z - 0.1f), R(0f, 360f));
            KitBrazier(m, PriP(7.6f, 142.4f), PriLoMin, PriLoMax, false);
            KitBrazier(m, PriP(6.8f, 20f), PriLoMin, PriLoMax, false);
        }

        private static void PriAnvil(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank), steel = Shade(KitIronDark, 1.1f);
            KitTube(x, new Vector3(0f, 0f, 0f), new Vector3(0f, 0.4f, 0f), 0.26f, 0.24f, 8, wood, true, true);
            KitBox(x, new Vector3(-0.17f, 0.4f, -0.11f), new Vector3(0.17f, 0.52f, 0.11f), steel);
            KitBox(x, new Vector3(-0.1f, 0.52f, -0.08f), new Vector3(0.1f, 0.62f, 0.08f), steel);
            KitBox(x, new Vector3(-0.3f, 0.62f, -0.13f), new Vector3(0.3f, 0.72f, 0.13f), Shade(steel, 1.15f));
            KitLimb(x, new Vector3(0.3f, 0.67f, 0f), new Vector3(0.58f, 0.67f, 0f), 0.06f, 0.015f, Shade(steel, 1.15f));
            KitBox(x, new Vector3(0.38f, 0.4f, 0.28f), new Vector3(0.52f, 0.5f, 0.42f), Shade(wood, 0.8f));
            KitSolid(x, "Anvil", new Vector3(-0.32f, 0f, -0.28f), new Vector3(0.6f, 0.75f, 0.28f));
        }

        private static void PriSkeleton(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 bone = Pick(KitBonePal);
            void Bone(Vector3 a,Vector3 b,float r) => KitTube(x,a,b,r,r*.86f,6,bone);
            var spine=V3(-.055f,.57f,-.076f);
            Bone(V3(0,.1f,0),spine,.025f);
            Bone(spine,V3(-.09f,.64f,.02f),.022f);
            KitSkull(m,x.L(-.09f,.61f,.052f),yaw+R(-20f,20f),1.25f);
            Bone(V3(-.045f,.35f,.109f),V3(-.055f,.545f,.078f),.018f);
            foreach(float side in new[]{-1f,1f})
            {
                var hip=V3(side*.096f,.1f,.01f);
                Bone(V3(0,.093f,-.024f),hip,.045f);
                Bone(hip,V3(side*.119f,.183f,-.045f),.04f);
                for(int i=0;i<8;i++)
                {
                    float y=.29f+i*.034f;
                    float r=.128f-.0025f*(i-3)*(i-3);
                    Vector3 p=V3(-.055f*y/.57f,y,-.076f*y/.57f);
                    for(int j=1;j<=6;j++)
                    {
                        float a=j*Mathf.PI/6;
                        var next=V3(-.055f*y/.57f+side*r*Mathf.Sin(a),y-.024f*Mathf.Sin(a),
                            -.076f*y/.57f+.166f*(1-Mathf.Cos(a))*.5f);
                        Bone(p,next,.009f);
                        p=next;
                    }
                }
                bool raised=side>0;
                var knee=raised ? V3(.155f,.385f,.337f) : V3(-.226f,.133f,.417f);
                var heel=raised ? V3(.2f,.052f,.589f) : V3(-.24f,.048f,.83f);
                Bone(hip,knee,.025f);
                Bone(knee,heel,.02f);
                Bone(knee+Vector3.right*.029f*side,heel+Vector3.right*.029f*side,.009f);
                var shoulder=spine+V3(side*.175f,-.038f,.032f);
                var elbow=raised ? V3(.236f,.318f,.106f) : V3(-.305f,.255f,.044f);
                var wrist=raised ? V3(.086f,.414f,.319f) : V3(-.308f,.062f,.221f);
                Bone(spine,shoulder,.019f);
                Bone(shoulder,elbow,.018f);
                Bone(elbow,wrist,.013f);
                Bone(elbow+Vector3.right*.025f,wrist+Vector3.right*.024f,.01f);
                for(int j=-2;j<=2;j++)
                {
                    Bone(heel,heel+V3(side*.057f+j*.018f,-.018f,.135f),.012f);
                    Bone(wrist,wrist+V3(j*.016f,-(raised ? .074f : .023f),.104f),.008f);
                }
            }
        }

        private static void PriStraw(MiniModule m, Vector3 centre, float radius)
        {
            for (int i = 0; i < 9; i++)
            {
                float a = R(0f, Mathf.PI * 2f), r = radius * Mathf.Sqrt(R(0f, 1f));
                PriBlk(m, centre + new Vector3(Mathf.Cos(a) * r, 0.06f, Mathf.Sin(a) * r), new Vector3(R(0.45f, 0.9f), 0.05f, R(0.08f, 0.14f)), R(0f, 180f), Pick(PriStrawPal), 0f);
            }
        }

        private static void PriBucket(MiniModule m, Vector3 pos)
        {
            var x = new KitXf(m, pos, R(0f, 360f));
            Color32 wood = Pick(KitPlank);
            KitTube(x, new Vector3(0f, 0f, 0f), new Vector3(0f, 0.28f, 0f), 0.12f, 0.16f, 8, wood, true, false);
            KitTube(x, new Vector3(0f, 0.07f, 0f), new Vector3(0f, 0.09f, 0f), 0.13f, 0.13f, 8, KitIronDark, false, false);
            KitTube(x, new Vector3(0f, 0.2f, 0f), new Vector3(0f, 0.22f, 0f), 0.15f, 0.15f, 8, KitIronDark, false, false);
        }

        // ------------------------------------------------------------------ detail pass

        private static PriPanel PriPanelAt(float deg)
        {
            foreach (PriPanel p in PriPanels)
                if (PriNorm(deg - p.a0) <= p.a1 - p.a0) return p;
            return PriPanels[0];
        }

        private static void PriDetails(MiniModule m)
        {
            Vector3 up = Vector3.up;
            // light first: more torches so no walkable spot is far from a flame
            foreach (float a in new[] { 86.8f, 175.8f, 20f, 153.5f }) PriTorch(m, a, 2.6f, false);
            foreach (float a in new[] { 202.5f, 337.5f }) PriTorch(m, a, PriGal + 2f, true);

            int idx = 0;
            foreach (PriPanel p in PriPanels)
            {
                idx++;
                Vector3 pm = (p.v0 + p.v1) * 0.5f;
                float mid = (p.a0 + p.a1) * 0.5f, w = p.len * 0.85f;
                if (p.kind == 2)
                {
                    DetWallCracks(m, pm + up * 4.6f, p.n, w, 3.5f, 2);
                    if (Mathf.Abs(mid - (PriS0 + PriS1) * 0.5f) < 1f || Mathf.Abs(mid - (PriE0 + PriE1) * 0.5f) < 1f)
                        DetCarvedRunes(m, pm + up * 4.7f, p.n, 1.8f, 1.6f);
                    continue;
                }
                if (p.kind != 0 || p.broken) continue;
                bool stairZone = mid > 250f && mid < 292f;
                bool openCell = mid > 324f || mid < 9f || (mid > 76f && mid < 98f) || (mid > 142f && mid < 165f);
                DetWallCracks(m, pm, p.n, w, 4.2f, 1 + idx % 3);
                if (!stairZone) DetWallCracks(m, pm + up * PriGal, p.n, w, 5.0f, 1 + (idx + 1) % 2);
                if (!openCell && !stairZone && idx % 2 == 0) DetMissingBricks(m, pm, p.n, w, 3.5f, 1 + idx % 2);
                if (!stairZone && idx % 3 == 0) DetMissingBricks(m, pm + up * PriGal, p.n, w, 4f, 1);
                if (idx % 2 == 0) DetFrieze(m, pm, p.n, p.len * 0.95f, 9.6f, idx % 4 == 0);
                if (!stairZone && !openCell) DetWallBaseDebris(m, pm, p.n, p.len * 0.8f);
                if (!stairZone && idx % 3 == 1) DetWallBaseDebris(m, pm + up * PriGal, p.n, p.len * 0.8f);
                if (idx % 5 == 1) DetMossWall(m, pm, p.n, w, 1.6f);
                if (idx % 7 == 3) DetSaltStain(m, pm, p.n, w, 3.5f);
            }

            // shackles on the walls of the shut cells, sconces between the lit ones
            foreach (float a in new[] { 14f, 104f, 170f, 80f })
                DetWallShackles(m, PriP(PriWallR(a), a, 1.9f), PriPanelAt(a).n);
            Vector3 sp1 = PriP(PriWallR(112.5f), 112.5f, 2.4f);
            DetEmptySconce(m, sp1, PriPanelAt(112.5f).n);
            Vector3 sp2 = PriP(PriWallR(261f), 261f, PriGal + 2.0f);
            DetEmptySconce(m, sp2, PriPanelAt(261f).n);

            // floors
            DetFloorDebris(m, new Vector3(-6.5f, 0f, -4.5f), new Vector3(-4.0f, 0f, -2.5f), 2f);
            DetFloorDebris(m, new Vector3(4f, 0f, -3f), new Vector3(6f, 0f, -1f), 1.5f);
            DetFloorDebris(m, new Vector3(1.5f, 0f, 5.5f), new Vector3(3.5f, 0f, 7.5f), 1.5f);
            DetFloorDebris(m, new Vector3(-2.5f, PriGal, 8.8f), new Vector3(-0.5f, PriGal, 9.8f), 2f);
            DetPuddle(m, new Vector3(-4.5f, 0f, -1.5f), 1.5f, 1.1f);
            DetPuddle(m, new Vector3(5.0f, 0f, -5.5f), 1.2f, 0.9f);
            DetIronGrate(m, new Vector3(1.5f, 0f, -6.8f), 0.8f, 0.5f);
            DetMossFloor(m, PriP(10.2f, 120f), 0.9f);
            DetMossFloor(m, PriP(10.2f, 62f), 1.0f);
            // pit: damp
            DetPuddle(m, new Vector3(2.2f, PriPitY, -1.9f), 1.4f, 1.0f);
            DetPuddle(m, new Vector3(-1.8f, PriPitY, 2.3f), 1.2f, 0.9f);
            DetMossFloor(m, PriP(2.6f, 150f, PriPitY), 1.0f);
            DetMossWall(m, PriP(3.4f, 20f, PriPitY), -PriRad(20f), 1.2f, 1.5f);
            DetWallCracks(m, PriP(3.4f, 60f, PriPitY + 0.5f), -PriRad(60f), 1.0f, 3f, 2);
            DetWallCracks(m, PriP(3.4f, 280f, PriPitY + 0.5f), -PriRad(280f), 1.0f, 3f, 2);
            DetSaltStain(m, PriP(3.4f, 140f, PriPitY + 0.5f), -PriRad(140f), 1.0f, 3f);
            DetWallShackles(m, PriP(3.4f, 330f, PriPitY + 1.9f), -PriRad(330f));
            DetIronGrate(m, new Vector3(0.2f, PriPitY, -2.6f), 0.7f, 0.5f);

            // ceilings
            DetRoots(m, PriP(10.4f, 67.5f, 11.33f), 6f, 4);
            DetStalactites(m, new Vector3(-8f, PriTunH, -12.5f), 1.2f, 3);
            DetStalactites(m, new Vector3(12.5f, PriTunH, -8f), 1.2f, 3);

            // webs in the upper cells
            DetWebStrands(m, new Vector3(13.44f, PriGal + 2.35f, 1.06f), new Vector3(-1f, 0f, 0f), new Vector3(0f, 0f, -1f), 0.8f);
            DetWebStrands(m, new Vector3(-13.44f, PriGal + 2.35f, -1.06f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f), 0.8f);

            // story: a barricade in the south tunnel (gap at the east end), a dead adventurer in the pit,
            // a shrine and rat nests
            DetBarricade(m, new Vector3(-8f, 0f, -12.4f), 0f, 3.0f);
            DetDeadAdventurer(m, PriP(3.0f, 225f, PriPitY), PriYawFacing(-PriRad(225f)), true);
            PriPanel sh = PriPanelAt(122f);
            DetOfferingShrine(m, PriP(PriWallR(122f), 122f, PriGal), PriYawFacing(sh.n), PriHiMin, PriHiMax);
            DetRatNest(m, PriP(10.7f, 90.8f));
            DetRatNest(m, PriP(10.7f, 192f, PriGal));
        }

        // ------------------------------------------------------------------ lights (every lamp has a visible source)

        private static void PriTorch(MiniModule m, float deg, float y, bool hi)
        {
            KitWallTorch(m, PriP(PriWallR(deg), deg, y), PriYawFacing(PriRad(deg)), hi ? PriHiMin : PriLoMin, hi ? PriHiMax : PriLoMax);
        }

        private static void PriLights(MiniModule m)
        {
            // ground: chest cell, guard alcove, forge alcove, stair
            PriTorch(m, 357.8f, 2.5f, false);
            PriTorch(m, 131.3f, 2.6f, false);
            PriTorch(m, 198f, 2.6f, false);
            PriTorch(m, 268f, 3.2f, false);
            // gallery
            foreach (float a in new[] { 22.5f, 112.5f, 157.5f, 240f, 292f }) PriTorch(m, a, PriGal + 2.0f, true);
            KitBrazier(m, PriP(9.8f, 303f, PriGal), PriHiMin, PriHiMax, false);
            KitChandelier(m, new Vector3(0f, 8.0f, 0f), 1.4f, 8, new Vector3(0f, 12.95f, 0f), PriHiMin, PriHiMax);
        }
    }
}
