using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // URN CHAMBER (module centre world (96,0,32)). Local frame: +X east, +Z north. Open sockets: W z=-8 (landing x -15.5..-13,
        // z -9.5..-6.5), S x=+8 (landing x 6.5..9.5, z -15.5..-13), E z-+8 and N x-+8 (the north pair owner, 2 Dec 2026: no dead-end rooms:
        // under the gallery deck, the niche wall broken for them, its piers clear of the doorways).
        //
        // Plan: brick barrel vault (axis Z, springs at y 6.5, apex 9). Ground floor y=0 with a floor opening (the burial well
        // x 3..9, z 1.875..7.875) railed on W, S, E and part of N; stair down on its west side (17 treads, 0.25 deep, edges at
        // z .875/.625/.375/.125, risers 0.1944) to the well floor y=-3.5 with the sarcophagus. Shelf gallery at y=+3.6 along the
        // north wall (west stub x -12..-5 and x -0.5..15.5; x -5..-0.5 has collapsed) and the east wall (x 13.3..15.5, z -8.875..13.3),
        // reached by a stone stair at the east wall (x 13.3..15.5, 18 risers of 0.2, treads 0.25, z edges -13.375 .. -8.875).
        // Niche walls with wrapped dead along W, S and N; plinth rows with pots; central dais with the embalming table.
        // ===================================================================================================================

        private static readonly Color32[] UrnBrick = { C(118, 82, 66), C(128, 90, 70), C(106, 74, 60), C(122, 86, 68), C(98, 70, 58) };
        private static readonly Color32[] UrnWrap = { C(176, 164, 134), C(160, 148, 120), C(190, 178, 148), C(144, 134, 108), C(168, 150, 118) };
        private static readonly Color32[] UrnAsh = { C(70, 66, 60), C(58, 56, 52), C(84, 78, 70), C(64, 60, 56) };
        private static readonly Color32[] UrnGlaze = { C(62, 50, 46), C(84, 96, 100), C(176, 152, 112), C(98, 62, 46), C(70, 84, 70) };

        private static void MM_Urns(MiniModule m)
        {
            m.wallHeight = 9f;
            m.ruin = 0.35f;
            m.plinth = false;       // the niche bases stand there
            m.footRubble = false;   // the module places its own ruin
            m.wallCap = false;      // the vault closes the room; nothing is seen above the wall

            // lamp boxes: floor level, wall-torch height on the ground side, gallery level, well
            Vector3 l0Min = V3(-15.5f, -0.5f, -15.5f), l0Max = V3(15.5f, 3.3f, 15.5f);
            Vector3 tMin = V3(-15.5f, -0.5f, -15.5f), tMax = V3(15.5f, 5.4f, 15.5f);
            Vector3 l1Min = V3(-15.5f, 3.3f, -15.5f), l1Max = V3(15.5f, 9f, 15.5f);
            Vector3 pMin = V3(3.05f, -4f, 1.95f), pMax = V3(8.95f, -0.2f, 7.85f);

            // ---- ground floor around the well opening, and the brick vault
            MiniBeddedFloor(m, -15.5f, -15.5f, 15.5f, 1.875f, 0f, Floor, 0.22f);
            MiniBeddedFloor(m, -15.5f, 7.875f, 15.5f, 15.5f, 0f, Floor, 0.22f);
            MiniBeddedFloor(m, -15.5f, 1.875f, 3f, 7.875f, 0f, Floor, 0.22f);
            MiniBeddedFloor(m, 9f, 1.875f, 15.5f, 7.875f, 0f, Floor, 0.22f);
            Vault(m.g, m.W(-15.5f, 6.5f, -15.5f), Vector3.forward, 31f, Vector3.right, 31f, 2.5f, 12, UrnBrick, Trim, new[] { 6.2f, 12.4f, 18.6f, 24.8f });

            UrnGallery(m, l1Min, l1Max);
            UrnNicheWalls(m);
            UrnWell(m, pMin, pMax);
            UrnDais(m, l0Min, l0Max);
            UrnPlinths(m, l0Min, l0Max);
            UrnRuin(m);

            // floor clusters in the open east part and at the south-east wall
            KitUrnCluster(m, V3(11.0f, 0f, -5.5f), 0.8f, 4);
            KitUrnCluster(m, V3(11.3f, 0f, -1.6f), 0.7f, 3);
            KitUrnCluster(m, V3(11.8f, 0f, 9.6f), 0.8f, 4);
            KitUrnCluster(m, V3(11.6f, 0f, -10.6f), 0.7f, 3);
            KitBonePile(m, V3(10.2f, 0f, 6.3f), 0.35f);
            UrnSpill(m, V3(11.3f, 0f, -0.2f), 0.5f, 6, 0f);

            // ---- light: wall torches, hanging lanterns (the dais, plinth and shelf lamps are placed with their props)
            foreach (float tz in new[] { -1.2f, 5.0f, 11.5f })
                KitWallTorch(m, V3(-15.5f, 3.4f, tz), 270f, tMin, tMax);
            foreach (float tx in new[] { -9.5f, -3.0f, 2.5f })
                KitWallTorch(m, V3(tx, 3.4f, -15.5f), 180f, tMin, tMax);
            foreach (float tx in new[] { -8.5f, 3.5f, 11.0f })
                KitWallTorch(m, V3(tx, 7.0f, 15.5f), 0f, l1Min, l1Max);
            KitHangingLantern(m, V3(-6.0f, 5.6f, -7.0f), V3(-6.0f, UrnVaultY(-6.0f) - 0.05f, -7.0f), l1Min, l1Max);
            KitHangingLantern(m, V3(6.5f, 5.6f, -2.5f), V3(6.5f, UrnVaultY(6.5f) - 0.05f, -2.5f), l1Min, l1Max);
            KitHangingLantern(m, V3(-5.0f, 5.6f, 8.0f), V3(-5.0f, UrnVaultY(-5.0f) - 0.05f, 8.0f), l1Min, l1Max);

            // ---- monsters and the chest (y = 0 floor, clear of the well, the plinth rows and the dais)
            m.Post(V3(-10.3f, 0f, 4.95f), 90f, "Warden");
            m.Post(V3(5.8f, 0f, -5.6f), 200f, "Keeper");
            m.Chest(V3(11.2f, 0f, 3.8f));

            UrnDetails(m);
        }

        // ------------------------------------------------------------------ box helpers (local coordinates)

        private static void UrnAA(MiniModule m, float x0, float y0, float z0, float x1, float y1, float z1, Color32 col, float bevel = 0f)
        {
            Vector3 a = m.c + V3(x0, y0, z0), b = m.c + V3(x1, y1, z1);
            if (miniRaidLook && col.a == Oak.a) RailTimber(m.g,a,b,col,collars:false);
            else Box(m.g, Vector3.Min(a, b), Vector3.Max(a, b), col, bevel);
        }

        /// <summary>Box in a wall frame: O on the wall foot, a along the wall, n into the room; s along, d depth from the wall, y absolute.</summary>
        private static void UrnWB(MiniModule m, Vector3 O, Vector3 a, Vector3 n, float s0, float s1, float d0, float d1, float y0, float y1, Color32 col, float bevel = 0f)
        {
            Vector3 p = m.c + O + a * s0 + n * d0 + Vector3.up * y0, q = m.c + O + a * s1 + n * d1 + Vector3.up * y1;
            Box(m.g, Vector3.Min(p, q), Vector3.Max(p, q), col, bevel);
        }

        private static float UrnVaultY(float x)
        {
            float t = x / 15.5f;
            return 6.5f + 2.5f * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t));
        }

        /// <summary>Straight wooden rail (axis aligned), base at p0.y, with posts, top and mid rails and a collider.</summary>
        private static void UrnRail(MiniModule m, Vector3 p0, Vector3 p1, bool startPost = true, bool endPost = true)
        {
            Color32 wood = Shade(Oak, 0.95f);
            const float h = 1.0f;
            bool alongX = Mathf.Abs(p1.x - p0.x) >= Mathf.Abs(p1.z - p0.z);
            float len = alongX ? Mathf.Abs(p1.x - p0.x) : Mathf.Abs(p1.z - p0.z);
            int segs = Mathf.Max(1, Mathf.CeilToInt(len / 1.2f));
            for (int i = 0; i <= segs; i++)
            {
                if ((i == 0 && !startPost) || (i == segs && !endPost)) continue;
                Vector3 p = Vector3.Lerp(p0, p1, (float)i / segs);
                // Bronze shoes, cinch bands and clay finials on the burial-well rail.
                UrnAA(m,p.x-.069f,p.y,p.z-.069f,p.x+.069f,p.y+.13f,p.z+.069f,C(119,80,40));
                UrnAA(m,p.x-.061f,p.y+.78f,p.z-.061f,p.x+.061f,p.y+.866f,p.z+.061f,C(130,87,52));
                if (p.y==0 && i%2==0)
                {
                    var finial=new KitXf(m,p+Vector3.up,0f);
                    KitTube(finial,Vector3.zero,Vector3.up*.12f,.064f,.101f,8,UrnGlaze[3]);
                    KitTube(finial,Vector3.up*.12f,Vector3.up*.203f,.101f,.045f,8,UrnGlaze[3]);
                }
                UrnAA(m, p.x - 0.05f, p0.y, p.z - 0.05f, p.x + 0.05f, p0.y + h - 0.09f, p.z + 0.05f, wood);
            }
            Vector3 lo = Vector3.Min(p0, p1), hi = Vector3.Max(p0, p1);
            UrnAA(m, lo.x - 0.06f, p0.y + h - 0.09f, lo.z - 0.06f, hi.x + 0.06f, p0.y + h, hi.z + 0.06f, wood);
            UrnAA(m, lo.x - 0.04f, p0.y + 0.45f, lo.z - 0.04f, hi.x + 0.04f, p0.y + 0.52f, hi.z + 0.04f, Shade(wood, 0.9f));
            m.Solid("Rail", V3(lo.x - 0.07f, p0.y, lo.z - 0.07f), V3(hi.x + 0.07f, p0.y + 1.1f, hi.z + 0.07f));
        }

        private static void UrnSpill(MiniModule m, Vector3 c, float radius, int count, float y)
        {
            for (int i = 0; i < count; i++)
            {
                float ang = R(0f, Mathf.PI * 2f), r = radius * Mathf.Sqrt(R(0f, 1f));
                float s = R(0.12f, 0.34f);
                Block(m.g, m.W(c.x + Mathf.Cos(ang) * r, y + 0.03f, c.z + Mathf.Sin(ang) * r), new Vector3(s * R(0.9f, 1.6f), 0.07f, s),
                    Quaternion.Euler(R(-3f, 3f), R(0f, 360f), R(-3f, 3f)), Shade(Pick(UrnAsh), R(0.85f, 1.1f)), 0f);
            }
        }

        // ------------------------------------------------------------------ vessels and the dead

        /// <summary>Clay vessel. Intact vessels in the raid receive a hitbox when baked. kind 0 tall vase (1.12 m), 1 squat jar (0.52 m), 2 amphora (0.85 m).</summary>
        private static void UrnVessel(MiniModule m, Vector3 pos, float yaw, float scale, int kind, bool broken, int n)
        {
            float[] ys, rs;
            if (kind == 0)
            {
                ys = new[] { 0f, 0.08f, 0.35f, 0.62f, 0.82f, 0.95f, 1.05f, 1.12f };
                rs = new[] { 0.09f, 0.14f, 0.21f, 0.16f, 0.09f, 0.075f, 0.1f, 0.115f };
            }
            else if (kind == 1)
            {
                ys = new[] { 0f, 0.06f, 0.2f, 0.34f, 0.46f, 0.52f };
                rs = new[] { 0.12f, 0.2f, 0.27f, 0.22f, 0.15f, 0.17f };
            }
            else
            {
                ys = new[] { 0f, 0.1f, 0.35f, 0.55f, 0.68f, 0.78f, 0.85f };
                rs = new[] { 0.06f, 0.14f, 0.2f, 0.15f, 0.07f, 0.075f, 0.1f };
            }
            Color32 clay = R(0f, 1f) < 0.22f ? Pick(UrnGlaze) : Pick(KitClayPal);
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            int rc = ys.Length;
            int cut = rng.Next(0, n);
            var ring = new Vector3[rc][];
            for (int k = 0; k < rc; k++)
            {
                ring[k] = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    float ang = (i + 0.5f) * Mathf.PI * 2f / n;
                    float y = ys[k];
                    if (broken && k >= rc - 3 && ((i - cut + n) % n) < n / 2) y = Mathf.Lerp(ys[rc - 4], ys[k], R(0.05f, 0.7f));
                    ring[k][i] = m.W(pos + (q * new Vector3(Mathf.Cos(ang) * rs[k], y, Mathf.Sin(ang) * rs[k])) * scale);
                }
            }
            int first = m.g.v.Count;
            KitGlaze(m.g, ring, ys, m.W(pos), clay, broken);
            if (!broken) m.vessels.Take(m.g, first, -1, n, ys.Length - 1);
            if (broken)
                for (int i = 0; i < 3; i++)
                    Block(m.g, m.W(pos) + new Vector3(R(-0.3f, 0.3f), 0.025f, R(-0.3f, 0.3f)) * scale, new Vector3(R(0.06f, 0.12f), 0.02f, R(0.06f, 0.1f)) * scale,
                        Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f)), Shade(clay, R(0.8f, 1f)), 0f);
        }

        /// <summary>A wrapped body lying on its back along local +X (head at -X), 1.83 m long, pos = centre on the surface.</summary>
        private static void UrnMummy(MiniModule m, Vector3 pos, float yaw, float scale)
        {
            var x = new KitXf(m, pos + Vector3.up * 0.005f, yaw, scale);
            Color32 cloth = Pick(UrnWrap);
            // Keep the six original binding tints and random draws, including the dry socket probe.
            var straps = new Color32[6];
            for (int k = 0; k < straps.Length; k++)
                straps[k] = Shade(Pick(UrnWrap), R(k < 3 ? .8f : .75f, 1f));
            if (mDry) return;

            // Continuous linen over head, neck, folded arms and bound feet. Alternate close
            // sections mark the bindings, so there is no second shell on top of the cloth.
            float[] along = { -.93f, -.88f, -.76f, -.684f, -.62f, -.53f, -.47f, -.33f, -.27f, -.13f, -.07f,
                .09f, .15f, .29f, .42f, .48f, .59f, .72f, .78f, .85f, .90f };
            float[] half = { .053f, .103f, .105f, .079f, .174f, .199f, .201f, .203f, .203f, .19f, .19f,
                .172f, .172f, .15f, .141f, .141f, .113f, .092f, .092f, .113f, .093f };
            float[] height = { .152f, .224f, .231f, .159f, .201f, .243f, .246f, .273f, .273f, .253f, .252f,
                .203f, .2f, .18f, .158f, .15f, .122f, .095f, .095f, .155f, .132f };
            const int sides = 8;
            Vector3 Point(int k, int i)
            {
                float a = ((i % sides) + .5f) * Mathf.PI * 2f / sides;
                float yy = Mathf.Cos(a) / .9238795f;
                return x.P(along[k], height[k] * (.5f - .5f * yy), half[k] * Mathf.Sin(a) / .9238795f);
            }
            int strap = 0, last = along.Length - 1;
            for (int k = 0; k < last; k++)
            {
                bool bound = k == 5 || k == 7 || k == 9 || k == 11 || k == 14 || k == 17;
                Color32 dye = bound ? Shade(straps[strap++], .7f) : Shade(cloth, 1.07f);
                float y = 521 + (along[k] + .93f) * 268;
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = Point(k, i), b = Point(k, i + 1);
                    Vector3 facing = (a + b) * .5f - x.P(along[k], height[k] * .5f, 0);
                    var cut = new Rect(776 + i * 14, y, 14, (along[k + 1] - along[k]) * 268);
                    RelicQuad(m.g, Point(k + 1, i), Point(k + 1, i + 1), b, a, facing, dye, cut, dye);
                    if (k == 0 || k == last - 1)
                    {
                        int cap = k == 0 ? 0 : last;
                        m.g.Tri(Point(cap, i), Point(cap, i + 1), x.P(along[cap], height[cap] * .5f, 0),
                            x.q * (k == 0 ? Vector3.left : Vector3.right), KitKind(Shade(cloth, .6f), 1));
                    }
                }
            }
        }

        // ------------------------------------------------------------------ niche walls with the dead

        private static void UrnNiches(MiniModule m, Vector3 O, Vector3 a, Vector3 n, float s0, float s1)
        {
            float len = s1 - s0;
            int nb = Mathf.Max(1, Mathf.RoundToInt((len - 0.4f) / 2.45f));
            float pitch = (len - 0.4f) / nb, cell = pitch - 0.4f;
            Vector3 up = Vector3.up;
            float yaw0 = Mathf.Atan2(-a.z, a.x) * Mathf.Rad2Deg;
            float mScale = Mathf.Min(1f, (cell - 0.1f) / 1.86f);
            UrnWB(m, O, a, n, s0, s1, 0.04f, 0.52f, 0f, 0.35f, Shade(Pick(Ashlar), 0.9f), 0.015f);
            for (int k = 0; k <= nb; k++)
            {
                float x = s0 + k*pitch;
                var pier = Shade(Pick(Ashlar), .95f);
                if (!miniRaidLook) UrnWB(m,O,a,n,x,x+.4f,.04f,.5f,.35f,2.9f,pier);
                else for (int t = 0; t < 3; t++)
                {
                    float y = .35f + .85f*t;
                    CarvedSlab(m,O,a,n,x,x+.4f,.04f,.55f,y,y+.15f,pier,LeafCourse);
                    CarvedSlab(m,O,a,n,x,x+.4f,.04f,.473f,y+.15f,y+.85f,pier,Flutes);
                }
            }
            Color32 crown = Pick(Trim);
            if (miniRaidLook)
            {
                for (int j=0; j<nb; j++)
                    CarvedSlab(m,O,a,n,s0+j*pitch,j==nb-1?s1:s0+(j+1)*pitch,.04f,.55f,2.9f,3.05f,crown,Lozenge);
            }
            else UrnWB(m,O,a,n,s0,s1,.04f,.5f,2.9f,3.05f,crown,.012f);
            Vector3 ca = O + a * s0, cb = O + a * s1 + n * 0.55f + up * 3.05f;
            if (!miniRaidLook) m.Solid("Niches", Vector3.Min(ca, cb), Vector3.Max(ca, cb));
            else
            {
                // A solid across the entire front would stop the sword before the pottery.
                void Rack(float left, float right, float bottom, float top, float depth = .55f)
                {
                    Vector3 lo = O + a * left + up * bottom;
                    Vector3 hi = O + a * right + up * top + n * depth;
                    m.Solid("Niches", Vector3.Min(lo, hi), Vector3.Max(lo, hi));
                }
                Rack(s0, s1, .5f, 2.9f, .07f);
                Rack(s0, s1, 0, .5f);
                for (int j = 1; j <= 3; j++) Rack(s0, s1, .35f + .85f * j, .5f + .85f * j);
                for (int j = 0; j <= nb; j++) Rack(s0 + j * pitch, s0 + j * pitch + .4f, .5f, 2.9f);
            }
            for (int j = 0; j < nb; j++)
            {
                float c0 = s0 + j * pitch + 0.4f, c1 = c0 + cell, cm = (c0 + c1) * 0.5f;
                for (int t = 0; t < 3; t++)
                {
                    float yb = 0.35f + 0.85f * t, fy = yb + 0.15f;
                    var slab = Shade(Pick(Ashlar), .92f);
                    if (miniRaidLook)
                    {
                        CarvedSlab(m,O,a,n,c0,c1,.04f,.46f,yb,fy-.09f,slab,Sill);
                        for (int k=0; k<2; k++)
                            CarvedSlab(m,O,a,n,k==0?c0:cm,k==0?cm:c1,.04f,.55f,fy-.09f,fy,slab,Beads);
                    }
                    else UrnWB(m,O,a,n,c0,c1,.04f,.5f,yb,fy,slab);
                    m.g.Quad(m.W(O + a * c0 + n * 0.07f + up * fy), m.W(O + a * c1 + n * 0.07f + up * fy),
                        m.W(O + a * c1 + n * 0.07f + up * (fy + 0.7f)), m.W(O + a * c0 + n * 0.07f + up * (fy + 0.7f)), n, Shade(Pick(Niche), 0.45f));
                    float r = R(0f, 1f);
                    Vector3 bp = O + a * cm + n * 0.27f + up * fy;
                    if (r < 0.42f)
                        UrnMummy(m, bp, yaw0 + (R(0f, 1f) < 0.5f ? 0f : 180f), mScale);
                    else if (r < 0.54f)
                        UrnVessel(m, O + a * (cm + R(-0.5f, 0.5f)) + n * 0.26f + up * fy, R(0f, 360f), R(0.6f, 0.8f), 2, R(0f, 1f) < 0.3f, 6);
                    else if (r < 0.64f)
                        KitSkull(m, O + a * (cm + R(-0.3f, 0.3f)) + n * 0.28f + up * fy, Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg + R(-25f, 25f), 0.9f);
                    else if (r < 0.7f)
                        KitBonePile(m, O + a * cm + n * 0.27f + up * fy, 0.3f);
                }
            }
        }

        private static void UrnNicheWalls(MiniModule m)
        {
            Vector3 X = Vector3.right, Z = Vector3.forward;
            UrnNiches(m, V3(-15.5f, 0f, 0f), Z, X, -14.9f, -9.9f);
            UrnNiches(m, V3(-15.5f, 0f, 0f), Z, X, -5.0f, 14.9f);
            UrnNiches(m, V3(0f, 0f, -15.5f), X, Z, -14.9f, 5.0f);
            UrnNiches(m, V3(0f, 0f, -15.5f), X, Z, 10.2f, 13.0f);
            UrnNiches(m, V3(0f, 0f, 15.5f), X, -Z, -14.9f, -9.8f);
            UrnNiches(m, V3(0f, 0f, 15.5f), X, -Z, 0.4f, 5.8f);
            UrnNiches(m, V3(0f, 0f, 15.5f), X, -Z, 10.2f, 13.0f);
        }

        // ------------------------------------------------------------------ gallery level (y = +3.6)

        private static void UrnPier(MiniModule m, float x, float z)
        {
            UrnAA(m, x - 0.36f, 0f, z - 0.36f, x + 0.36f, 0.3f, z + 0.36f, Pick(Trim), 0.015f);
            UrnAA(m, x - 0.28f, 0.3f, z - 0.28f, x + 0.28f, 2.9f, z + 0.28f, Pick(Ashlar));
            UrnAA(m, x - 0.36f, 2.9f, z - 0.36f, x + 0.36f, 3.15f, z + 0.36f, Pick(Trim), 0.015f);
            m.Solid("Pier", V3(x - 0.36f, 0f, z - 0.36f), V3(x + 0.36f, 3.15f, z + 0.36f));
        }

        private static void UrnFasciaX(MiniModule m, float x0, float x1, float z0, float z1)
        {
            float len = x1 - x0;
            int k = Mathf.Max(1, Mathf.RoundToInt(len / 2.3f));
            for (int i = 0; i < k; i++)
                Box(m.g, m.W(x0 + len * i / k, 3.15f, z0), m.W(x0 + len * (i + 1) / k - 0.02f, 3.6f, z1), Pick(Trim), 0.02f);
        }

        private static void UrnFasciaZ(MiniModule m, float x0, float x1, float z0, float z1)
        {
            float len = z1 - z0;
            int k = Mathf.Max(1, Mathf.RoundToInt(len / 2.3f));
            for (int i = 0; i < k; i++)
                Box(m.g, m.W(x0, 3.15f, z0 + len * i / k), m.W(x1, 3.6f, z0 + len * (i + 1) / k - 0.02f), Pick(Trim), 0.02f);
        }

        private static void UrnGallery(MiniModule m, Vector3 l1Min, Vector3 l1Max)
        {
            // decks (slab 0.4: collider 3.2..3.6) and their undersides
            float[][] decks =
            {
                new[] { -12f, 13.3f, -5f, 15.5f },
                new[] { -0.5f, 13.3f, 15.5f, 15.5f },
                new[] { 13.3f, -8.875f, 15.5f, 13.3f }
            };
            foreach (float[] d in decks)
            {
                MiniFloor(m, d[0], d[1], d[2], d[3], 3.6f, Floor, 0.12f, 1.2f);
                Skin(m.g, m.W(d[0], 3.2f, d[3]), Vector3.right, Vector3.back, Vector3.down, d[2] - d[0], d[3] - d[1], 1.8f, 1.4f, Web);
            }
            UrnFasciaX(m, -12f, -5f, 13.2f, 13.3f);
            UrnFasciaX(m, -0.5f, 13.2f, 13.2f, 13.3f);
            UrnFasciaZ(m, 13.2f, 13.3f, -8.875f, 13.3f);

            foreach (float px in new[] { -11.5f, -10.0f, -5.5f, 0.2f, 3.2f, 6.2f, 10.2f }) UrnPier(m, px, 12.9f);
            foreach (float pz in new[] { -8.4f, -5.0f, -1.6f, 1.8f, 5.2f, 8.6f, 12.9f }) UrnPier(m, 12.9f, pz);

            // railings on the room side of the decks (the collapse at x -5..-0.5 is left open)
            UrnRail(m, V3(-11.9f, 3.6f, 13.45f), V3(-5.4f, 3.6f, 13.45f));
            UrnRail(m, V3(-11.9f, 3.6f, 13.45f), V3(-11.9f, 3.6f, 15.4f), false, true);
            UrnRail(m, V3(-0.1f, 3.6f, 13.45f), V3(13.45f, 3.6f, 13.45f), true, false);
            UrnRail(m, V3(13.45f, 3.6f, 13.45f), V3(13.45f, 3.6f, -8.9f));

            // stair at the east wall: 18 steps, risers 0.2, treads 0.25 (z edges -13.375, -13.125 ... -8.875)
            for (int i = 0; i < 18; i++)
            {
                float z0 = -13.375f + 0.25f * i, z1 = z0 + 0.25f, top = 0.2f * (i + 1);
                Vector3 a = V3(13.3f, 0f, z0), b = V3(15.5f, top, z1);
                MasonStep(m.g, m.c + a, m.c + b, Pick(i % 3 == 0 ? Trim : Ashlar), 0.012f);
                m.Solid("GalleryStair", a, b);
            }
            Color32 wood = Shade(Oak, 0.95f);
            for (int i = 1; i < 18; i += 3)
            {
                float zc = -13.375f + 0.25f * i + 0.125f, top = 0.2f * (i + 1);
                float railY = 1.1f + (zc + 13.3f) * 0.7816f;
                UrnAA(m, 13.35f, top, zc - 0.04f, 13.45f, railY - 0.04f, zc + 0.04f, wood);
            }
            Handrail(m.g, m.W(13.4f, 1.1f, -13.3f), m.W(13.4f, 4.5f, -8.95f), .045f, wood);
            for (int g = 0; g < 3; g++)
            {
                float z0 = -13.375f + 1.5f * g;
                m.Solid("StairRail", V3(13.3f, 0.2f * (6 * g + 1), z0), V3(13.5f, 0.2f * (6 * g + 6) + 1.0f, z0 + 1.5f));
            }

            // shelves with urns along the north and east walls
            Vector3 X = Vector3.right, Z = Vector3.forward;
            UrnShelfRun(m, V3(0f, 0f, 15.5f), X, -Z, -11.8f, -5.3f, new[] { V3(1f, -9.0f, 0f), V3(2f, -7.0f, 1f) }, l1Min, l1Max);
            UrnShelfRun(m, V3(0f, 0f, 15.5f), X, -Z, 0.2f, 14.9f, new[] { V3(1f, 4.5f, 0f), V3(2f, 9.0f, 1f) }, l1Min, l1Max);
            UrnShelfRun(m, V3(15.5f, 0f, 0f), Z, -X, -8.5f, 14.9f, new[] { V3(1f, -2.0f, 0f), V3(2f, 5.0f, 1f), V3(1f, 10.0f, 0f) }, l1Min, l1Max);
        }

        /// <summary>Two stone shelves (tops y 4.8 and 5.9) and a row of urns on the deck (y 3.6) along a wall run; spots = (level, s, 0 oil lamp | 1 candles).</summary>
        private static void UrnShelfRun(MiniModule m, Vector3 O, Vector3 a, Vector3 n, float s0, float s1, Vector3[] spots, Vector3 bMin, Vector3 bMax)
        {
            float[] lv = { 3.6f, 4.8f, 5.9f };
            for (int L = 1; L < 3; L++)
            {
                float y = lv[L];
                Color32 shelf = Pick(Trim);
                if (miniRaidLook)
                {
                    int count = Mathf.CeilToInt((s1 - s0) / 1.15f);
                    for (int j = 0; j < count; j++)
                        CarvedSlab(m, O, a, n, Mathf.Lerp(s0, s1, j / (float)count),
                            Mathf.Lerp(s0, s1, (j + 1) / (float)count), -.028f, .5f, y - .1f, y, shelf, Beads);
                }
                else UrnWB(m, O, a, n, s0, s1, .04f, .5f, y - .1f, y, shelf);
                if (miniRaidLook)
                {
                    Vector3 lo = O + a * s0 + Vector3.up * (y - .1f);
                    Vector3 hi = O + a * s1 + n * .5f + Vector3.up * y;
                    m.Solid("UrnShelf", Vector3.Min(lo, hi), Vector3.Max(lo, hi));
                }
                int cb = Mathf.Max(2, Mathf.RoundToInt((s1 - s0) / 2.2f) + 1);
                for (int k = 0; k < cb; k++)
                {
                    float c = s0 + 0.15f + (s1 - s0 - 0.3f) * k / (cb - 1);
                    Color32 bracket = Pick(Ashlar);
                    if (miniRaidLook)
                    {
                        CarvedSlab(m, O, a, n, c - .1f, c + .1f, -.028f, .334f, y - .5f, y - .26f, bracket, Palmette);
                        CarvedSlab(m, O, a, n, c - .125f, c + .125f, -.028f, .397f, y - .26f, y - .19f, bracket, Beads);
                        CarvedSlab(m, O, a, n, c - .14f, c + .14f, -.028f, .476f, y - .19f, y - .1f, shelf, Sill);
                    }
                    else UrnWB(m, O, a, n, c - .1f, c + .1f, .04f, .3f, y - .5f, y - .1f, bracket);
                }
            }
            foreach (Vector3 sp in spots)
            {
                if (sp.y < s0 || sp.y > s1) continue;
                Vector3 p = O + a * sp.y + n * 0.28f + Vector3.up * lv[(int)sp.x];
                if (sp.z < 0.5f) KitOilLamp(m, p, bMin, bMax);
                else KitCandles(m, p, 0.22f, 4, bMin, bMax);
            }
            for (int L = 0; L < 3; L++)
            {
                float s = s0 + R(0.25f, 0.5f);
                while (s < s1 - 0.25f)
                {
                    bool blocked = false;
                    foreach (Vector3 sp in spots)
                        if ((int)sp.x == L && Mathf.Abs(sp.y - s) < 0.42f) blocked = true;
                    if (!blocked)
                    {
                        int kind;
                        float sc;
                        float rr = R(0f, 1f);
                        if (L == 0)
                        {
                            kind = rr < 0.55f ? 1 : 2;
                            sc = kind == 1 ? R(0.8f, 1.15f) : R(0.65f, 0.8f);
                        }
                        else if (L == 1)
                        {
                            kind = rr < 0.3f ? 0 : (rr < 0.65f ? 1 : 2);
                            sc = kind == 0 ? R(0.38f, 0.48f) : (kind == 1 ? R(0.6f, 0.85f) : R(0.45f, 0.62f));
                        }
                        else
                        {
                            kind = rr < 0.3f ? 0 : (rr < 0.65f ? 1 : 2);
                            sc = kind == 0 ? R(0.45f, 0.62f) : (kind == 1 ? R(0.7f, 1.0f) : R(0.55f, 0.75f));
                        }
                        Vector3 pos = O + a * s + n * R(0.2f, 0.3f) + Vector3.up * lv[L];
                        UrnVessel(m, pos, R(0f, 360f), sc, kind, R(0f, 1f) < 0.12f, 6);
                    }
                    s += R(0.62f, 0.95f);
                }
            }
        }

        // ------------------------------------------------------------------ plinths, dais

        private static void UrnPlinth(MiniModule m, float x, float z, float h)
        {
            UrnAA(m, x - 0.6f, 0f, z - 0.6f, x + 0.6f, 0.18f, z + 0.6f, Pick(Trim), 0.012f);
            UrnAA(m, x - 0.48f, 0.18f, z - 0.48f, x + 0.48f, h - 0.12f, z + 0.48f, Pick(Ashlar));
            UrnAA(m, x - 0.56f, h - 0.12f, z - 0.56f, x + 0.56f, h, z + 0.56f, Pick(Trim), 0.012f);
            m.Solid("Plinth", V3(x - 0.6f, 0f, z - 0.6f), V3(x + 0.6f, h, z + 0.6f));
        }

        /// <summary>Goods on a plinth top at (x, y, z). extra: 0 none, 1 oil lamp in a corner, 2 candle cluster in a corner.</summary>
        private static void UrnPlinthTop(MiniModule m, float x, float y, float z, int extra, Vector3 lMin, Vector3 lMax)
        {
            Vector3 c = V3(x, y, z);
            Vector3 shift = extra != 0 ? V3(-0.12f, 0f, 0.12f) : Vector3.zero;
            if (extra == 1) KitOilLamp(m, c + V3(0.34f, 0f, -0.34f), lMin, lMax);
            if (extra == 2) KitCandles(m, c + V3(0.34f, 0f, -0.34f), 0.2f, 4, lMin, lMax);
            float r = R(0f, 1f);
            if (r < 0.28f) KitUrn(m, c + shift, R(0f, 360f), R(0.95f, 1.25f), R(0f, 1f) < 0.2f);
            else if (r < 0.5f) UrnVessel(m, c + shift, R(0f, 360f), R(0.9f, 1.15f), 0, R(0f, 1f) < 0.15f, 8);
            else if (r < 0.74f) KitUrnCluster(m, c + shift, 0.3f, 3);
            else if (r < 0.9f)
            {
                KitUrn(m, c + V3(-0.24f, 0f, 0f) + shift, R(0f, 360f), 0.7f, false);
                UrnVessel(m, c + V3(0.22f, 0f, 0.05f) + shift, R(0f, 360f), 0.6f, 1, R(0f, 1f) < 0.3f, 8);
            }
            else
            {
                KitSkull(m, c + V3(-0.1f, 0f, 0.05f) + shift, R(0f, 360f), 1.2f);
                UrnVessel(m, c + V3(0.2f, 0f, -0.05f) + shift, R(0f, 360f), 0.75f, 2, false, 8);
            }
        }

        private static void UrnPlinths(MiniModule m, Vector3 l0Min, Vector3 l0Max)
        {
            float[] hs = { 0.55f, 0.8f, 1.05f };
            // west rows
            float[] zw1 = { -3.8f, -1.3f, 1.2f, 3.7f, 6.2f, 8.7f };
            int[] ex1 = { 0, 1, 0, 2, 0, 1 };
            for (int i = 0; i < zw1.Length; i++)
            {
                float h = hs[rng.Next(0, 3)];
                UrnPlinth(m, -12.4f, zw1[i], h);
                UrnPlinthTop(m, -12.4f, h, zw1[i], ex1[i], l0Min, l0Max);
            }
            float[] zw2 = { -3.8f, -1.3f, 1.2f, 3.7f, 6.2f };
            int[] ex2 = { 0, 0, 1, 0, 2 };
            for (int i = 0; i < zw2.Length; i++)
            {
                float h = hs[rng.Next(0, 3)];
                UrnPlinth(m, -8.2f, zw2[i], h);
                UrnPlinthTop(m, -8.2f, h, zw2[i], ex2[i], l0Min, l0Max);
            }
            // south row
            float[] xs = { -10.2f, -7.7f, -5.2f, -2.7f, -0.2f, 2.3f };
            int[] ex3 = { 0, 1, 0, 2, 1, 0 };
            for (int i = 0; i < xs.Length; i++)
            {
                float h = hs[rng.Next(0, 3)];
                UrnPlinth(m, xs[i], -11.7f, h);
                UrnPlinthTop(m, xs[i], h, -11.7f, ex3[i], l0Min, l0Max);
            }
            // the toppled end of the west inner row
            UrnToppled(m);
        }

        private static void UrnToppled(MiniModule m)
        {
            // first plinth: foot stub, shaft and cap thrown aside
            Block(m.g, m.W(-8.2f, 0.09f, 8.7f), V3(1.2f, 0.18f, 1.2f), Quaternion.Euler(0f, 8f, 3f), Pick(Trim), 0.012f);
            Block(m.g, m.W(-7.3f, 0.48f, 9.3f), V3(0.96f, 0.9f, 0.96f), Quaternion.Euler(0f, 25f, 90f), Pick(Ashlar), 0.02f);
            Block(m.g, m.W(-9.0f, 0.1f, 7.7f), V3(1.12f, 0.12f, 1.12f), Quaternion.Euler(8f, 40f, -12f), Pick(Trim), 0.012f);
            m.Solid("ToppledPlinth", V3(-9.5f, 0f, 7.2f), V3(-6.7f, 0.95f, 9.8f));
            // second: only the shaft lies across the aisle edge, the foot is gone
            Block(m.g, m.W(-8.6f, 0.45f, 11.2f), V3(0.96f, 0.9f, 0.96f), Quaternion.Euler(0f, -18f, 90f), Pick(Ashlar), 0.02f);
            Block(m.g, m.W(-7.5f, 0.07f, 12.0f), V3(1.1f, 0.12f, 1.1f), Quaternion.Euler(-6f, 12f, 10f), Pick(Trim), 0.012f);
            m.Solid("ToppledPlinth", V3(-9.2f, 0f, 10.6f), V3(-7.0f, 0.9f, 12.4f));
            // smashed pots and spilled ash
            KitUrn(m, V3(-6.9f, 0f, 10.0f), R(0f, 360f), 1.0f, true);
            KitUrn(m, V3(-8.8f, 0f, 9.6f), R(0f, 360f), 0.9f, true);
            UrnVessel(m, V3(-7.6f, 0f, 8.2f), R(0f, 360f), 1.0f, 0, true, 8);
            UrnVessel(m, V3(-9.3f, 0f, 12.2f), R(0f, 360f), 0.9f, 2, true, 8);
            UrnSpill(m, V3(-7.8f, 0f, 9.6f), 0.9f, 10, 0f);
            UrnSpill(m, V3(-8.4f, 0f, 11.6f), 0.7f, 7, 0f);
            KitBonePile(m, V3(-7.0f, 0f, 8.9f), 0.35f);
        }

        private static void UrnDais(MiniModule m, Vector3 l0Min, Vector3 l0Max)
        {
            UrnAA(m, -4.4f, 0f, -1.9f, 0.4f, 0.15f, 1.9f, Pick(Trim), 0.02f);
            UrnAA(m, -4.0f, 0.15f, -1.5f, 0f, 0.3f, 1.5f, Pick(Ashlar), 0.02f);
            m.Solid("DaisFoot", V3(-4.4f, 0f, -1.9f), V3(0.4f, 0.15f, 1.9f));
            m.Solid("DaisTop", V3(-4.0f, 0.15f, -1.5f), V3(0f, 0.3f, 1.5f));
            // embalming table: two stone trestles under a slab, the body half bound
            UrnAA(m, -3.1f, 0.3f, -0.4f, -2.7f, 1.08f, 0.4f, Pick(Ashlar));
            UrnAA(m, -1.3f, 0.3f, -0.4f, -0.9f, 1.08f, 0.4f, Pick(Ashlar));
            UrnAA(m, -3.3f, 1.08f, -0.5f, -0.7f, 1.2f, 0.5f, Pick(Trim), 0.015f);
            m.Solid("EmbalmingTable", V3(-3.3f, 0.3f, -0.5f), V3(-0.7f, 1.2f, 0.5f));
            UrnMummy(m, V3(-2.0f, 1.2f, 0f), 0f, 1f);
            // tools and bowls on the slab
            Limb(m.g, m.W(-1.5f, 1.215f, 0.38f), m.W(-1.25f, 1.215f, 0.4f), 0.012f, 0.01f, KitSteel, 0f);
            Limb(m.g, m.W(-1.2f, 1.215f, -0.36f), m.W(-0.95f, 1.215f, -0.4f), 0.012f, 0.01f, KitSteel, 0f);
            Limb(m.g, m.W(-2.6f, 1.215f, 0.42f), m.W(-2.35f, 1.215f, 0.36f), 0.012f, 0.01f, KitSteel, 0f);
            UrnAA(m, -2.9f, 1.2f, -0.44f, -2.75f, 1.26f, -0.3f, Pick(KitClayPal));
            UrnAA(m, -1.95f, 1.2f, 0.3f, -1.8f, 1.25f, 0.44f, Pick(KitClayPal));
            // canopic jars and spare linen on the dais
            for (int i = 0; i < 4; i++)
                KitUrn(m, V3(-2.3f + 0.45f * i, 0.3f, 1.2f), R(0f, 360f), 0.4f, false);
            for (int i = 0; i < 6; i++)
                Block(m.g, m.W(R(-3.8f, -0.3f), 0.31f, R(-1.4f, 1.4f)), V3(R(0.25f, 0.5f), 0.02f, R(0.08f, 0.14f)), Quaternion.Euler(0f, R(0f, 360f), 0f), Shade(Pick(UrnWrap), R(0.8f, 1f)), 0f);
            // light: two candelabra on the dais, two oil lamps on the slab
            KitCandelabrum(m, V3(-3.7f, 0.3f, -1.2f), l0Min, l0Max);
            KitCandelabrum(m, V3(-3.7f, 0.3f, 1.2f), l0Min, l0Max);
            KitOilLamp(m, V3(-3.15f, 1.2f, 0.35f), l0Min, l0Max);
            KitOilLamp(m, V3(-0.85f, 1.2f, -0.35f), l0Min, l0Max);
            // the other bodies of the household: bundles beside the dais
            UrnSpill(m, V3(-2.0f, 0f, -2.8f), 0.6f, 6, 0f);
        }

        // ------------------------------------------------------------------ lower level: the burial well (y = -3.5)

        private static void UrnWell(MiniModule m, Vector3 pMin, Vector3 pMax)
        {
            const float y0 = -3.5f;
            MiniFloor(m, 3f, 1.875f, 9f, 7.875f, y0, Floor, 0.1f, 1.0f);
            Skin(m.g, m.W(3f, y0, 1.875f), Vector3.forward, Vector3.up, Vector3.right, 6f, 3.5f, 1.1f, 0.55f, Ashlar);
            Skin(m.g, m.W(3f, y0, 1.875f), Vector3.right, Vector3.up, Vector3.forward, 6f, 3.5f, 1.1f, 0.55f, Ashlar);
            Skin(m.g, m.W(9f, y0, 1.875f), Vector3.forward, Vector3.up, Vector3.left, 6f, 3.5f, 1.1f, 0.55f, Ashlar);
            Skin(m.g, m.W(3f, y0, 7.875f), Vector3.right, Vector3.up, Vector3.back, 6f, 3.5f, 1.1f, 0.55f, Ashlar);
            m.Solid("WellWallW", V3(2.5f, y0, 1.375f), V3(3f, -0.4f, 8.375f));
            m.Solid("WellWallS", V3(3f, y0, 1.375f), V3(9f, -0.4f, 1.875f));
            m.Solid("WellWallE", V3(9f, y0, 1.375f), V3(9.5f, -0.4f, 8.375f));
            m.Solid("WellWallN", V3(3f, y0, 7.875f), V3(9f, -0.4f, 8.375f));

            // coping round the opening and the rails
            Color32 cope = Pick(Trim);
            UrnAA(m, 2.85f, -0.02f, 1.725f, 3.0f, 0.1f, 7.875f, cope, 0.012f);
            UrnAA(m, 3.0f, -0.02f, 1.725f, 9.0f, 0.1f, 1.875f, Pick(Trim), 0.012f);
            UrnAA(m, 9.0f, -0.02f, 1.725f, 9.15f, 0.1f, 7.875f, Pick(Trim), 0.012f);
            UrnAA(m, 5.0f, -0.02f, 7.875f, 9.0f, 0.1f, 8.025f, Pick(Trim), 0.012f);
            UrnRail(m, V3(2.75f, 0f, 1.6f), V3(2.75f, 0f, 7.875f));
            UrnRail(m, V3(2.75f, 0f, 1.6f), V3(9.3f, 0f, 1.6f), false, true);
            UrnRail(m, V3(9.3f, 0f, 1.6f), V3(9.3f, 0f, 8.15f), false, true);
            UrnRail(m, V3(9.3f, 0f, 8.15f), V3(5.0f, 0f, 8.15f), false, true);

            // stair down along the west wall: 17 treads of 0.25 (z edges 7.875, 7.625 ... 3.625), risers 3.5 / 18
            float rise = 3.5f / 18f;
            for (int j = 1; j <= 17; j++)
            {
                float zt = 7.875f - 0.25f * (j - 1), zb = zt - 0.25f, top = -rise * j;
                Vector3 a = V3(3.03f, y0, zb), b = V3(4.8f, top, zt);
                MasonStep(m.g, m.c + a, m.c + b, Pick(j % 3 == 0 ? Trim : Ashlar), 0.012f);
                m.Solid("WellStair", a, b);
                Box(m.g, m.c + V3(4.8f, y0, zb), m.c + V3(5.0f, top + 0.9f, zt), Shade(Pick(Ashlar), 0.92f), 0f);
                m.Solid("WellStairCheek", V3(4.8f, y0, zb), V3(5.0f, top + 1.0f, zt));
            }

            // stone sarcophagus (hollow, lid slid aside), the dead inside, offering block
            UrnAA(m, 6.4f, y0, 3.3f, 7.6f, -3.35f, 5.9f, Pick(Trim), 0.02f);
            Color32 sar = Shade(Pick(Ashlar), 1.05f);
            UrnAA(m, 6.5f, -3.35f, 3.4f, 6.62f, -2.65f, 5.8f, sar);
            UrnAA(m, 7.38f, -3.35f, 3.4f, 7.5f, -2.65f, 5.8f, sar);
            UrnAA(m, 6.62f, -3.35f, 3.4f, 7.38f, -2.65f, 3.52f, sar);
            UrnAA(m, 6.62f, -3.35f, 5.68f, 7.38f, -2.65f, 5.8f, sar);
            UrnAA(m, 6.62f, -3.35f, 3.52f, 7.38f, -3.2f, 5.68f, Shade(sar, 0.7f));
            UrnMummy(m, V3(7.0f, -3.2f, 4.6f), 90f, 1f);
            Block(m.g, m.W(7.0f, -2.56f, 4.1f), V3(1.1f, 0.18f, 1.9f), Quaternion.Euler(0f, 8f, 0f), Pick(Trim), 0.02f);
            m.Solid("Sarcophagus", V3(6.4f, y0, 3.3f), V3(7.6f, -2.45f, 5.9f));
            UrnAA(m, 6.6f, y0, 6.4f, 7.4f, -2.6f, 7.2f, Pick(Ashlar), 0.015f);
            m.Solid("OfferingBlock", V3(6.6f, y0, 6.4f), V3(7.4f, -2.6f, 7.2f));
            UrnVessel(m, V3(6.8f, -2.6f, 6.65f), R(0f, 360f), 0.7f, 2, false, 8);
            UrnVessel(m, V3(7.2f, -2.6f, 7.0f), R(0f, 360f), 0.6f, 1, false, 8);

            // broken pots, ash and bones
            KitUrnCluster(m, V3(8.2f, y0, 2.7f), 0.8f, 5);
            KitUrnCluster(m, V3(5.7f, y0, 2.6f), 0.7f, 4);
            KitUrnCluster(m, V3(8.4f, y0, 4.8f), 0.5f, 3);
            for (int i = 0; i < 9; i++)
                UrnVessel(m, V3(R(5.3f, 8.8f), y0, R(2.2f, 7.5f)), R(0f, 360f), R(0.7f, 1.1f), rng.Next(0, 3), true, 8);
            for (int i = 0; i < 4; i++)
                KitUrn(m, V3(R(5.4f, 8.6f), y0, R(2.2f, 3.1f)), R(0f, 360f), R(0.7f, 1.0f), true);
            UrnSpill(m, V3(5.8f, y0, 4.2f), 0.7f, 8, y0);
            UrnSpill(m, V3(8.2f, y0, 6.3f), 0.8f, 10, y0);
            UrnSpill(m, V3(8.0f, y0, 3.6f), 0.7f, 8, y0);
            KitBonePile(m, V3(5.6f, y0, 5.8f), 0.4f);
            KitBonePile(m, V3(8.5f, y0, 7.2f), 0.35f);
            KitSkull(m, V3(6.0f, y0, 3.5f), R(0f, 360f), 1.0f);

            // light: two candelabra, the offering lamp and candles, a torch on the east wall
            KitCandelabrum(m, V3(5.8f, y0, 7.0f), pMin, pMax);
            KitCandelabrum(m, V3(8.3f, y0, 7.0f), pMin, pMax);
            KitOilLamp(m, V3(7.0f, -2.6f, 6.85f), pMin, pMax);
            KitCandles(m, V3(7.0f, -2.47f, 3.9f), 0.22f, 4, pMin, pMax);
            KitCandles(m, V3(5.9f, y0, 4.6f), 0.25f, 5, pMin, pMax);
            KitWallTorch(m, V3(9.0f, -1.9f, 5.0f), 90f, pMin, pMax);
        }

        // ------------------------------------------------------------------ ruin: the fallen gallery

        private static void UrnRuin(MiniModule m)
        {
            Rubble(m.g, m.W(-2.8f, 0f, 13.0f), 2.0f, 1.2f, 26, Ashlar);
            Rubble(m.g, m.W(-4.7f, 0f, 11.8f), 1.0f, 0.5f, 10, Ashlar);
            Rubble(m.g, m.W(-0.9f, 0f, 12.0f), 0.9f, 0.4f, 8, Ashlar);
            Block(m.g, m.W(-3.4f, 0.5f, 14.2f), V3(2.4f, 0.4f, 1.6f), Quaternion.Euler(9f, 25f, -14f), Pick(Floor), 0.03f);
            Block(m.g, m.W(-1.5f, 0.45f, 14.4f), V3(2.0f, 0.4f, 1.4f), Quaternion.Euler(-12f, 70f, 10f), Pick(Trim), 0.03f);
            // the stumps of the deck hanging at both breaks
            Block(m.g, m.W(-4.9f, 3.15f, 14.4f), V3(1.5f, 0.4f, 2.0f), Quaternion.Euler(0f, 0f, 32f), Pick(Floor), 0.03f);
            Block(m.g, m.W(-0.6f, 3.1f, 14.4f), V3(1.3f, 0.4f, 2.0f), Quaternion.Euler(0f, 0f, -28f), Pick(Floor), 0.03f);
            m.Solid("CollapsedHeap", V3(-4.8f, 0f, 11.8f), V3(-1.0f, 0.9f, 15.0f));
            // smashed urns fallen with the shelves, spilled ash and bones
            for (int i = 0; i < 9; i++)
                UrnVessel(m, V3(R(-5.0f, -0.6f), R(0f, 0.5f), R(10.8f, 14.6f)), R(0f, 360f), R(0.55f, 1.0f), rng.Next(0, 3), true, 6);
            for (int i = 0; i < 4; i++)
                KitUrn(m, V3(R(-5.2f, -0.4f), 0f, R(10.4f, 11.8f)), R(0f, 360f), R(0.7f, 1.0f), true);
            UrnSpill(m, V3(-3.0f, 0f, 11.0f), 1.4f, 14, 0f);
            UrnSpill(m, V3(-1.2f, 0f, 10.4f), 0.8f, 8, 0f);
            KitBonePile(m, V3(-4.0f, 0f, 10.5f), 0.4f);
            KitBonePile(m, V3(-1.8f, 0f, 11.4f), 0.35f);
            KitSkull(m, V3(-2.4f, 0f, 10.2f), R(0f, 360f), 1.0f);
            // cracked floor round the fall
            Chips(m.g, m.W(-6f, 0f, 9f), m.W(1f, 0f, 14f), 14, Floor);
            // a little more fallen stone at the foot of the east wall
            Rubble(m.g, m.W(12.2f, 0f, -7.0f), 0.8f, 0.3f, 8, Ashlar);
            Chips(m.g, m.W(9f, 0f, -9f), m.W(12f, 0f, -4f), 8, Floor);
        }

        // ------------------------------------------------------------------ detail pass

        private static void UrnDetails(MiniModule m)
        {
            Vector3 l0Min = V3(-15.5f, -0.5f, -15.5f), l0Max = V3(15.5f, 3.3f, 15.5f);
            Vector3 nW = V3(1f, 0f, 0f), nE = V3(-1f, 0f, 0f), nS = V3(0f, 0f, 1f), nN = V3(0f, 0f, -1f);

            // ---- light along the plinth rows, the route and the east side
            KitCandelabrum(m, V3(-10.3f, 0f, -0.5f), l0Min, l0Max);
            KitCandelabrum(m, V3(-10.3f, 0f, 10.2f), l0Min, l0Max);
            KitCandelabrum(m, V3(-6.4f, 0f, -9.4f), l0Min, l0Max);
            KitCandelabrum(m, V3(9.6f, 0f, -1.2f), l0Min, l0Max);
            KitCandelabrum(m, V3(4.0f, 0f, 11.2f), l0Min, l0Max);
            KitBrazier(m, V3(-0.5f, 0f, -8.6f), l0Min, l0Max);
            KitBrazier(m, V3(4.2f, 0f, -9.6f), l0Min, l0Max);

            // ---- frieze along the vault spring, carved runes over the niches (W and S walls)
            DetFrieze(m, V3(-15.5f, 0f, 0f), nW, 29f, 6.3f, false);
            DetFrieze(m, V3(0f, 0f, -15.5f), nS, 29f, 6.3f, true);
            foreach (float z in new[] { -3f, 2f, 8.5f }) DetCarvedRunes(m, V3(-15.5f, 4.0f, z), nW, 2.0f, 1.4f);
            foreach (float x in new[] { -12f, -6.5f, 0f }) DetCarvedRunes(m, V3(x, 4.0f, -15.5f), nS, 2.0f, 1.4f);

            // ---- wall wear above the niches (W, S) and on the east wall under the gallery
            DetWallCracks(m, V3(-15.5f, 3.3f, -12f), nW, 3.5f, 2.8f, 2);
            DetWallCracks(m, V3(-15.5f, 3.3f, -6f), nW, 3.5f, 2.8f, 2);
            DetWallCracks(m, V3(-15.5f, 3.3f, 5.5f), nW, 3.5f, 2.8f, 2);
            DetWallCracks(m, V3(-15.5f, 3.3f, 12.5f), nW, 3.5f, 2.8f, 2);
            DetSaltStain(m, V3(-15.5f, 3.2f, 11f), nW, 2.5f, 3f);
            DetWallCracks(m, V3(-9.3f, 3.3f, -15.5f), nS, 2f, 2.8f, 2);
            DetWallCracks(m, V3(-3.3f, 3.3f, -15.5f), nS, 3f, 2.8f, 2);
            DetWallCracks(m, V3(4f, 3.3f, -15.5f), nS, 3f, 2.8f, 2);
            DetWallCracks(m, V3(8f, 3.3f, -15.5f), nS, 3f, 2.8f, 2);
            DetSaltStain(m, V3(-12f, 3.2f, -15.5f), nS, 2.5f, 3f);
            foreach (float z in new[] { -4.5f, 4f, 10.5f, 13f })
                DetWallCracks(m, V3(15.5f, 0f, z), nE, 3f, 3f, 3);
            DetMissingBricks(m, V3(15.5f, 0f, -4f), nE, 3f, 2.5f, 2);
            DetMissingBricks(m, V3(15.5f, 0f, 10.5f), nE, 3f, 2.5f, 2);
            DetSaltStain(m, V3(15.5f, 0f, -6.5f), nE, 2.5f, 2.8f);
            DetMossWall(m, V3(15.5f, 0f, 3.8f), nE, 3f, 1.2f);
            DetWallBaseDebris(m, V3(15.5f, 0f, -2.5f), nE, 8f);
            DetWallBaseDebris(m, V3(15.5f, 0f, 11.5f), nE, 4f);

            // ---- floors: debris, moss, puddles, drains
            DetFloorDebris(m, V3(-14.4f, 0f, -14.5f), V3(-11f, 0f, -12.8f), 2f);
            DetFloorDebris(m, V3(9.5f, 0f, 9f), V3(12f, 0f, 13f), 2f);
            DetFloorDebris(m, V3(9.5f, 0f, -12.5f), V3(12.5f, 0f, -9f), 1.5f);
            DetFloorDebris(m, V3(4f, 0f, 13.4f), V3(12f, 0f, 14.8f), 2f);
            DetMossFloor(m, V3(14.3f, 0f, -2.0f), 1.0f);
            DetMossFloor(m, V3(11.5f, 0f, -8.5f), 1.0f);
            DetPuddle(m, V3(9.8f, 0f, -3.0f), 1.6f, 1.1f);
            DetPuddle(m, V3(1.8f, 0f, 5.0f), 1.2f, 1.0f);
            DetPuddle(m, V3(-2.2f, 0f, 9.3f), 1.6f, 1.2f);
            DetIronGrate(m, V3(0.5f, 0f, -8.0f), 1.0f, 0.8f);
            DetIronGrate(m, V3(11.5f, 0f, -8.0f), 1.0f, 0.8f);

            // ---- vault: webs, roots over the fall, dripstone
            DetWebStrands(m, V3(-15.5f, 6.4f, 15.5f), nW, nN, 1.3f);
            DetWebStrands(m, V3(-15.5f, 6.4f, -15.5f), nW, nS, 1.3f);
            DetRoots(m, V3(-2.8f, UrnVaultY(-2.8f) - 0.02f, 13.0f), 3.0f, 3);
            DetRoots(m, V3(-4.8f, UrnVaultY(-4.8f) - 0.02f, 10.5f), 2.5f, 2);
            DetStalactites(m, V3(6.0f, UrnVaultY(6f) - 0.02f, 4.5f), 1.5f, 4);
            DetStalactites(m, V3(-9.0f, UrnVaultY(-9f) - 0.02f, -4.0f), 1.8f, 3);

            // ---- the burial well: moss, salt, cracks, puddles, a rat nest
            DetMossWall(m, V3(3f, -3.5f, 2.7f), nW, 1.5f, 1.2f);
            DetMossWall(m, V3(6f, -3.5f, 1.875f), nS, 5f, 1.4f);
            DetSaltStain(m, V3(9f, -3.5f, 6.2f), nE, 2.4f, 1.8f);
            DetWallCracks(m, V3(9f, -3.5f, 3.2f), nE, 3f, 2.8f, 2);
            DetWallCracks(m, V3(6.5f, -3.5f, 7.875f), nN, 3f, 2.8f, 2);
            DetMossFloor(m, V3(5.5f, -3.5f, 6.0f), 1.0f);
            DetPuddle(m, V3(8.15f, -3.5f, 5.7f), 1.4f, 1.0f);
            DetPuddle(m, V3(6.0f, -3.5f, 2.9f), 1.0f, 0.8f);
            DetRatNest(m, V3(3.9f, -3.5f, 2.7f));

            // ---- vignettes: shrine and the dead robber at the east wall, a collapsed shelf, rat nests
            DetOfferingShrine(m, V3(15.5f, 0f, 0.5f), 270f, l0Min, l0Max);
            DetDeadAdventurer(m, V3(15.1f, 0f, 7.0f), 270f, false);
            DetCollapsedShelf(m, V3(5.5f, 0f, 14.6f), 180f);
            DetRatNest(m, V3(12.0f, 0f, -12.8f));
            DetRatNest(m, V3(-11.3f, 3.6f, 14.0f));
        }
    }
}
