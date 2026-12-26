using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // ROYAL VAULT (boss and exit). Local frame: +X east, +Z north, Y up; interior |x|,|z| < 15.5.
        //   Hall      regular octagon, faces on the axes, apothem 12.8 (face half length 5.30). The four corners are masonry
        //             (colliders from VltMass); the SE and SW corners hold a 3.2 m wide passage from the open socket
        //             (S x+8, W z-8) to the hall (flat roof 3.4). The collapsed sockets (S x-8, W z+8) lie buried in the
        //             NW and SW masses, so nothing stands in front of them.
        //   Floors    upper ring y = 0 (octagon 6.8..12.8 plus the corner passages); three steps down (treads 1.0 m,
        //             risers 0.2 m: y -0.2 at apothem 5.8..6.8, y -0.4 at 4.8..5.8) to the sunken floor y = -0.6 (apothem < 4.8).
        //   Dais      x +-2.2, z -2.1..3.0, top y -0.15; royal sarcophagus (sarcB x1.3) at (0,-0.1) and the king's effigy
        //             on a plinth at (0, 2.1). Boss post (0,-0.6,-3.5) south of it.
        //   Colonnade 8 octagonal columns at radius 8.7, angles 22.5 + 45k, shaft to 5.9; round arches (span 5.2) in the 8 bays
        //             (bay 90 deg, north, is broken: column k = 1 (67.5 deg) is a stump with fallen drums); drum wall to y 10.2.
        //   Dome      faceted, from y 10.4 (apothem 7.65) to the broken oculus rim at y 16.55 (apothem 1.9); cracked sector
        //             over the north bay. Ambulatory flat ceiling at y 7.0 between the colonnade and the hall wall.
        //   Exit      portal frame on the north face: block x +-2.6, z 11.7..12.8, opening 2.2 wide, crown 3.2, recess back
        //             at z 12.2. m.exit = (0,0,11.8) facing south.
        //   Faces     N: portal and two banners. E/W/S: tomb recess with sarcophagus, memorial and banners.
        //             NE/NW/SE/SW: statue aedicule at y 4.5.
        // ===================================================================================================================
        private const float VltA = 12.8f, VltT = 0.41421356f, VltFloorA = 4.8f, VltTr2A = 5.8f, VltTr1A = 6.8f, VltLow = -0.6f;
        private const float VltColR = 8.7f, VltDrumA = 8.0378f, VltOuterA = 8.4878f, VltSpring = 5.9f, VltCeil = 8f, VltDrumTop = 10.2f, VltGal = 5f;
        private static readonly float[] VltDomeA = { 7.65f, 7.1f, 6.0f, 4.4f, 2.9f, 1.9f };
        private static readonly float[] VltDomeY = { 10.4f, 12.2f, 13.9f, 15.2f, 16.1f, 16.55f };
        private static readonly Color32[] VltPortalPal = { C(38, 74, 80), C(34, 66, 72), C(42, 80, 86) };

        private static void MM_Vault(MiniModule m)
        {
            m.wallHeight = 12f;
            m.ruin = 0.35f;
            m.plinth = false;
            m.footRubble = false;

            VltFloors(m);
            for (int f = 0; f < 8; f++) VltFacade(m, f);
            VltCorridor(m, false);
            VltCorridor(m, true);
            VltMass(m);
            VltColonnade(m);
            VltDome(m);
            VltPortal(m);

            VltStatueNiche(m, 1, miniKit.warrior, -0.35f);
            VltStatueNiche(m, 3, miniKit.archer, 0f);
            VltStatueNiche(m, 5, miniKit.warrior, 0f);
            VltStatueNiche(m, 7, miniKit.archer, 0f);
            VltTomb(m, 0, miniKit.sarcA, 0.62f, 0.85f, 0.55f, 1.5f);
            VltTomb(m, 4, miniKit.sarcC, 0.62f, 0.85f, 0.55f, 1.6f);
            VltTomb(m, 6, miniKit.sarcB, 0.75f, 1.1f, 0.7f, 1.55f);
            foreach (int f in new[] { 0, 2, 4, 6 })
            {
                VltBanner(m, f, -4.1f);
                VltBanner(m, f, 4.1f);
            }

            VltCentre(m);
            VltGallery(m);
            VltStairwell(m);
            VltCrypt(m);
            VltFurnishing(m);
            VltRuin(m);
            VltLights(m);
            VltDetails(m);

            m.exit = m.W(0f, 0f, 11.8f);
            m.exitYaw = 0f;
            m.Post(new Vector3(0f, -0.6f, -3.5f), 0f, "Boss", true);
            m.Post(new Vector3(-10.6f, 0f, -2.4f), 77f, "Servitor");
            m.Chest(new Vector3(-7.8f, 0f, 7.8f));
            m.Chest(new Vector3(11.9f, 0f, 3.2f));
        }

        // ------------------------------------------------------------------ small geometry helpers

        private static Vector3 VltN(int f) { float p = f * Mathf.PI / 4f; return new Vector3(Mathf.Cos(p), 0f, Mathf.Sin(p)); }
        private static Vector3 VltU(int f) { float p = f * Mathf.PI / 4f; return new Vector3(-Mathf.Sin(p), 0f, Mathf.Cos(p)); }

        /// <summary>World point on octagon face (normal n, tangent u) at apothem a, fraction q along the face (0..1), height y.</summary>
        private static Vector3 VltPt(MiniModule m, Vector3 n, Vector3 u, float a, float q, float y)
        {
            return m.c + n * a + u * ((2f * q - 1f) * VltT * a) + Vector3.up * y;
        }

        /// <summary>Half width of an octagon (faces on the axes, apothem a) at distance z from the middle.</summary>
        private static float VltOctHalf(float a, float z)
        {
            z = Mathf.Abs(z);
            float ta = VltT * a;
            return z <= ta ? a : Mathf.Max(0f, a + ta - z);
        }

        /// <summary>Flat ring of dressed tiles between two octagon apothems.</summary>
        private static void VltOctRing(MiniModule m, float aIn, float aOut, float y, bool up, Color32[] pal, float piece, System.Func<Vector3, bool> skip = null)
        {
            int rows = Mathf.Max(1, Mathf.RoundToInt((aOut - aIn) / piece));
            Vector3 facing = up ? Vector3.up : Vector3.down;
            for (int f = 0; f < 8; f++)
            {
                Vector3 n = VltN(f), u = VltU(f);
                for (int r = 0; r < rows; r++)
                {
                    float a0 = Mathf.Lerp(aIn, aOut, (float)r / rows), a1 = Mathf.Lerp(aIn, aOut, (float)(r + 1) / rows);
                    int k = Mathf.Max(1, Mathf.RoundToInt(VltT * (a0 + a1) / piece));
                    for (int j = 0; j < k; j++)
                    {
                        float q0 = (float)j / k, q1 = (float)(j + 1) / k;
                        Vector3 pA = VltPt(m, n, u, a0, q0, y), pB = VltPt(m, n, u, a0, q1, y), pC = VltPt(m, n, u, a1, q1, y), pD = VltPt(m, n, u, a1, q0, y);
                        if (skip != null && skip((pA + pB + pC + pD) * 0.25f - m.c)) continue;
                        Tile(m.g, pA, pB, pC, pD, facing, Pick(pal), 0.025f, R(0.008f, 0.025f));
                    }
                }
            }
        }

        /// <summary>
        /// The holes a skipped part of <see cref="VltOctRing"/> leaves on a west or east face, one per row of tiles (x0, x1,
        /// z0, z1), so the collider ends where the drawn floor ends (24 Dec 2026: one stood on air round the fallen bay).
        /// </summary>
        private static float[][] VltMissingTiles(float aIn, float aOut, float piece, int f, System.Func<Vector3, bool> skip)
        {
            Vector3 n = VltN(f), u = VltU(f);
            int rows = Mathf.Max(1, Mathf.RoundToInt((aOut - aIn) / piece));
            var holes = new List<float[]>();
            for (int r = 0; r < rows; r++)
            {
                float a0 = Mathf.Lerp(aIn, aOut, (float)r / rows), a1 = Mathf.Lerp(aIn, aOut, (float)(r + 1) / rows), a = (a0 + a1) * 0.5f;
                int k = Mathf.Max(1, Mathf.RoundToInt(VltT * (a0 + a1) / piece));
                float z0 = float.MaxValue, z1 = float.MinValue;
                for (int j = 0; j < k; j++)
                {
                    if (!skip(n * a + u * ((2f * j + 1f - k) / k * VltT * a))) continue;
                    foreach (int e in new[] { j, j + 1 })
                    {
                        float z = u.z * ((2f * e / k - 1f) * VltT * a);
                        z0 = Mathf.Min(z0, z); z1 = Mathf.Max(z1, z);
                    }
                }
                if (z1 > z0) holes.Add(new[] { Mathf.Min(n.x * a0, n.x * a1) - (r == rows - 1 ? 0.1f : 0f), Mathf.Max(n.x * a0, n.x * a1) + (r == 0 ? 0.1f : 0f), z0, z1 });
            }
            return holes.ToArray();
        }

        /// <summary>Vertical octagonal band (a riser) at apothem a, facing the middle.</summary>
        private static void VltRiser(MiniModule m, float a, float y0, float y1, Color32[] pal)
        {
            for (int f = 0; f < 8; f++)
            {
                Vector3 n = VltN(f), u = VltU(f);
                int k = Mathf.Max(1, Mathf.RoundToInt(2f * VltT * a / 1.2f));
                for (int j = 0; j < k; j++)
                {
                    float q0 = (float)j / k, q1 = (float)(j + 1) / k;
                    Tile(m.g, VltPt(m, n, u, a, q0, y0), VltPt(m, n, u, a, q1, y0), VltPt(m, n, u, a, q1, y1), VltPt(m, n, u, a, q0, y1),
                        -n, Pick(pal), 0.015f, 0.01f);
                }
            }
        }

        private static void VltAddMerged(List<float[]> list, float z0, float z1, float x0, float x1, float y0, float y1)
        {
            foreach (float[] b in list)
                if (Mathf.Abs(b[1] - z0) < 1e-3f && Mathf.Abs(b[2] - x0) < 1e-3f && Mathf.Abs(b[3] - x1) < 1e-3f
                    && Mathf.Abs(b[4] - y0) < 1e-3f && Mathf.Abs(b[5] - y1) < 1e-3f)
                {
                    b[1] = z1;
                    return;
                }
            list.Add(new[] { z0, z1, x0, x1, y0, y1 });
        }

        private static void VltFlush(MiniModule m, string name, List<float[]> list)
        {
            foreach (float[] b in list) m.Solid(name, new Vector3(b[2], b[4], b[0]), new Vector3(b[3], b[5], b[1]));
        }

        /// <summary>
        /// Walkable collider of an octagon annulus (aIn 0 = full disc) at top height yTop, as 0.4 m strips merged where equal.
        /// The outer edge errs outward and the inner edge errs outward too (a sliver of the hole stays uncovered), so a lower
        /// level always underlaps a higher one and no invisible ledge stands in the way.
        /// </summary>
        private static void VltOctSolid(MiniModule m, string name, float aIn, float aOut, float yTop, params float[][] holes)
        {
            var list = new List<float[]>();
            float y0 = yTop - 0.4f, y1 = yTop;
            void Add(float z0, float z1, float xa, float xb, int h = 0)
            {
                if (xb - xa < 1e-4f || z1 - z0 < 1e-4f) return;
                if (h == holes.Length) { VltAddMerged(list, z0, z1, xa, xb, y0, y1); return; }
                float[] hole = holes[h++];
                if (z1 <= hole[2] || z0 >= hole[3] || xb <= hole[0] || xa >= hole[1]) { Add(z0, z1, xa, xb, h); return; }
                float hz0 = Mathf.Max(z0, hole[2]), hz1 = Mathf.Min(z1, hole[3]);
                if (hz0 > z0) Add(z0, hz0, xa, xb, h);
                if (hz1 < z1) Add(hz1, z1, xa, xb, h);
                if (xa < hole[0]) Add(hz0, hz1, xa, Mathf.Min(xb, hole[0]), h);
                if (xb > hole[1]) Add(hz0, hz1, Mathf.Max(xa, hole[1]), xb, h);
            }
            int n = Mathf.CeilToInt(2f * aOut / 0.4f);
            float step = 2f * aOut / n;
            for (int i = 0; i < n; i++)
            {
                float z0 = -aOut + i * step, z1 = z0 + step;
                float zn = (z0 <= 0f && z1 >= 0f) ? 0f : Mathf.Min(Mathf.Abs(z0), Mathf.Abs(z1));
                float wo = VltOctHalf(aOut, zn);
                if (aIn > 0f && zn < aIn)
                {
                    float wi = VltOctHalf(aIn, zn);
                    Add(z0, z1, wi, wo);
                    Add(z0, z1, -wo, -wi);
                }
                else Add(z0, z1, -wo, wo);
            }
            VltFlush(m, name, list);
        }

        // ------------------------------------------------------------------ floors, steps, corner masses

        private static void VltFloors(MiniModule m)
        {
            Geo g = m.g;
            const float H = VltTr1A;
            // upper floor: a square frame around a square hole; the four corners of the hole are filled up to the octagon
            MiniBeddedHall(m, H, longRunsAlongZ: false, crack: 0.2f, tile: 1.2f, collider: false);
            float t = VltT * H;
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    Vector3 a = m.W(sx * H, 0f, sz * t), b = m.W(sx * t, 0f, sz * H), c = m.W(sx * H, 0f, sz * H);
                    g.Tri(a, b, c, Vector3.up, Pick(Floor));
                    Vector3 depth = Vector3.down * 0.1f;
                    if (!mDry) m.pavingBacking.Add((a + depth, b + depth, c + depth, c + depth, Vector3.up));
                }

            // the three steps down and the sunken floor (the middle, apothem < 1.8, lies under the dais)
            VltSunkenFloor(m);
            VltOctRing(m, VltFloorA, VltTr2A, VltLow + 0.2f, true, Trim, 1.0f);
            VltOctRing(m, VltTr2A, VltTr1A, VltLow + 0.4f, true, Trim, 1.0f);
            VltRiser(m, VltFloorA, VltLow, VltLow + 0.2f, Trim);
            VltRiser(m, VltTr2A, VltLow + 0.2f, VltLow + 0.4f, Trim);
            VltRiser(m, VltTr1A, VltLow + 0.4f, 0f, Trim);

            VltOctSolid(m, "Floor", 0f, VltFloorA, VltLow, new[] { 2.4f, 4.0f, -0.875f, 3.125f });
            VltOctSolid(m, "Step", VltFloorA, VltTr2A, VltLow + 0.2f);
            VltOctSolid(m, "Step", VltTr2A, VltTr1A, VltLow + 0.4f);
            VltOctSolid(m, "Floor", VltTr1A, VltA, 0f);
            m.Solid("Landing", new Vector3(6.4f, -0.4f, -15.5f), new Vector3(9.6f, 0f, -8f));
            m.Solid("Landing", new Vector3(-15.5f, -0.4f, -9.6f), new Vector3(-8f, 0f, -6.4f));
        }

        /// <summary>Solid masonry behind the hall faces: everything inside the square but outside the octagon, minus the two passages.</summary>
        private static void VltMass(MiniModule m)
        {
            const float W = 15.5f, H = 12f;
            float[][] cuts = { new[] { 6.4f, 9.6f, -15.5f, -8f, 3.4f }, new[] { -15.5f, -8f, -9.6f, -6.4f, 3.4f }, new[] { 6.0f, 15.5f, 6.4f, 11.2f, 8.0f } };
            var list = new List<float[]>();

            void Interval(float z0, float z1, float x0, float x1)
            {
                var parts = new List<Vector2> { new Vector2(x0, x1) };
                foreach (float[] c in cuts)
                {
                    if (z1 <= c[2] + 1e-4f || z0 >= c[3] - 1e-4f) continue;
                    var next = new List<Vector2>();
                    foreach (Vector2 p in parts)
                    {
                        float lo = Mathf.Max(p.x, c[0]), hi = Mathf.Min(p.y, c[1]);
                        if (hi - lo <= 1e-4f) { next.Add(p); continue; }
                        if (lo > p.x) next.Add(new Vector2(p.x, lo));
                        if (hi < p.y) next.Add(new Vector2(hi, p.y));
                        VltAddMerged(list, z0, z1, lo, hi, c[4], H);
                    }
                    parts = next;
                }
                foreach (Vector2 p in parts) VltAddMerged(list, z0, z1, p.x, p.y, 0f, H);
            }

            Interval(-W, -VltA, -W, W);
            Interval(VltA, W, -W, W);
            int n = 64;
            float step = 2f * VltA / n;
            for (int i = 0; i < n; i++)
            {
                float z0 = -VltA + i * step, z1 = z0 + step;
                float xs = VltOctHalf(VltA, Mathf.Max(Mathf.Abs(z0), Mathf.Abs(z1)));
                Interval(z0, z1, xs, W);
                Interval(z0, z1, -W, -xs);
            }
            // the divider between the two flights of the north-east stair, in 0.4 m slices that stop at the diagonal face
            for (float z0 = 8.0f; z0 < 9.59f; z0 += 0.4f)
                m.Solid("StairDivider", new Vector3(18.1f - z0, 0f, z0), new Vector3(13.875f, 8f, z0 + 0.4f));
            VltFlush(m, "Mass", list);
        }

        // ------------------------------------------------------------------ hall faces

        /// <summary>Openings cut into a hall face: s0, s1 (along the face from its middle), y0 (bottom of the gap), y1 (top).</summary>
        private static float[][] VltOpenings(int f)
        {
            if (f == 5 || f == 7) return new[] { new[] { -3.75f, 0.78f, 0f, 3.4f } };
            if (f == 1) return new[] { new[] { -3.75f, -1.485f, 0f, 4.4f }, new[] { 0.78f, 3.04f, VltGal, VltCeil } };
            return new float[0][];
        }

        private static void VltFacade(MiniModule m, int f)
        {
            Geo g = m.g;
            Vector3 n = VltN(f), u = VltU(f), up = Vector3.up;
            float F = VltT * VltA, h = VltCeil;
            Vector3 o = m.c + n * VltA - u * F;
            void Piece(float sa, float sb, float ya, float yb)
            {
                if (sb - sa < 0.05f || yb - ya < 0.05f) return;
                Skin(g, o + u * (sa + F) + up * ya, u, up, -n, sb - sa, yb - ya, 1.1f, 0.55f, Ashlar);
            }
            float cursor = -F;
            foreach (float[] op in VltOpenings(f))
            {
                Piece(cursor, op[0], 0f, h);
                Piece(op[0], op[1], 0f, op[2]);
                Piece(op[0], op[1], op[3], h);
                cursor = op[1];
            }
            Piece(cursor, F, 0f, h);
            Quaternion q = Quaternion.Euler(0f, Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg, 0f);
            if (f == 5 || f == 7)
                Block(g, m.c + n * (VltA - 0.15f) + u * ((-3.75f + 0.78f) * 0.5f) + up * 3.55f, new Vector3(4.63f, 0.3f, 0.3f), q, Pick(Trim), 0f);
            Block(g, m.c + n * (VltA - 0.2f) + up * (h - 0.15f), new Vector3(2f * F * 0.97f, 0.3f, 0.4f), q, Pick(Trim), 0.02f);
            if (f != 5 && f != 7 && f != 1) Block(g, m.c + n * (VltA - 0.15f) + up * 0.15f, new Vector3(2f * F * 0.97f, 0.3f, 0.3f), q, Pick(Trim), 0f);
        }

        /// <summary>The 3.2 m wide passage from an open socket to the hall (SE: socket S x+8; west = true: the SW one, socket W z-8).</summary>
        private static void VltCorridor(MiniModule m, bool west)
        {
            Geo g = m.g;
            Vector3 up = Vector3.up;
            Vector3 Tr(float x, float y, float z) { return west ? new Vector3(z, y, -x) : new Vector3(x, y, z); }
            Vector3 P(float x, float y, float z) { return m.c + Tr(x, y, z); }
            Skin(g, P(6.4f, 0f, -15.5f), Tr(0, 0, 1), up, Tr(1, 0, 0), 3.8f, 3.4f, 1f, 0.57f, Ashlar);
            Skin(g, P(9.6f, 0f, -15.5f), Tr(0, 0, 1), up, Tr(-1, 0, 0), 7.0f, 3.4f, 1f, 0.57f, Ashlar);
            for (int i = 0; i < 2; i++)
            {
                float x0 = 6.4f + 1.6f * i, x1 = x0 + 1.6f;
                Tile(g, P(x0, 3.4f, -15.5f), P(x1, 3.4f, -15.5f), P(x1, 3.4f, x1 - 18.1f), P(x0, 3.4f, x0 - 18.1f), Vector3.down, Pick(Web), 0.02f, 0.01f);
            }
        }

        private static void VltBanner(MiniModule m, int f, float s)
        {
            Vector3 n = VltN(f), u = VltU(f);
            float yaw = Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg;
            m.Put("Banner", miniKit.standard, n * (VltA - 0.07f) + u * s + new Vector3(0f, 3.4f, 0f), yaw, 1.2f);
        }

        /// <summary>Statue aedicule on a diagonal face, at gallery level (y 5): arch frame, dark panel, plinth, statue, candelabrum.</summary>
        private static void VltStatueNiche(MiniModule m, int f, Mesh statue, float s0)
        {
            Geo g = m.g;
            Vector3 n = VltN(f), u = VltU(f), up = Vector3.up;
            Vector3 b = m.c + n * VltA + u * s0;
            float yaw = Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg;
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 gb = b + up * VltGal;
            Ring(g, gb, u, up, -n, new Arch(0f, 1.1f, 1.4f), Trim, 0.34f, 0.06f, 9);
            Skin(g, gb - u * 1.1f - n * 0.06f, u, up, -n, 2.2f, 1.4f, 0.8f, 0.5f, Niche);
            VltFan(g, gb - n * 0.06f + up * 1.4f, u, up, -n, 1.1f, Niche);
            Block(g, gb - n * 0.55f + up * 0.2f, new Vector3(1.2f, 0.4f, 0.9f), q, Pick(Trim), 0.02f);
            m.Put("Statue", statue, n * (VltA - 0.6f) + u * s0 + new Vector3(0f, VltGal + 0.4f, 0f), yaw, 1.15f, true);
            KitCandelabrum(m, n * (VltA - 1.0f) + u * (s0 - 1.4f) + new Vector3(0f, VltGal, 0f), VltBoxMin, VltBoxMax);
        }

        /// <summary>Tomb recess on an axis face: arch frame, dark panel, wall sarcophagus, memorial above, candles.</summary>
        private static void VltTomb(MiniModule m, int f, Mesh sarc, float dist, float halfAlong, float halfDepth, float height)
        {
            Geo g = m.g;
            Vector3 n = VltN(f), u = VltU(f), up = Vector3.up;
            Vector3 b = m.c + n * VltA;
            float yaw = Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg;
            Ring(g, b, u, up, -n, new Arch(0f, 1.5f, 2.5f), Trim, 0.34f, 0.06f, 9);
            Skin(g, b - u * 1.5f - n * 0.06f, u, up, -n, 3f, 2.5f, 0.9f, 0.5f, Niche);
            VltFan(g, b - n * 0.06f + up * 2.5f, u, up, -n, 1.5f, Niche);
            m.Put("Tomb", sarc, n * (VltA - dist), yaw, 1f);
            Vector3 c = n * (VltA - dist);
            bool ew = Mathf.Abs(n.x) > 0.5f;
            float hx = ew ? halfDepth : halfAlong, hz = ew ? halfAlong : halfDepth;
            m.Solid("Tomb", new Vector3(c.x - hx, 0f, c.z - hz), new Vector3(c.x + hx, height, c.z + hz));
            m.Put("Memorial", miniKit.relief, n * (VltA - 0.06f) + new Vector3(0f, 6.3f, 0f), yaw, 1.1f);
            // dressing: candles at the tomb, urns, a crate and weapon racks beside it (sides chosen to leave the chest and servitor cells free)
            Vector3 L(float depth, float s) { return n * (VltA - depth) + u * s; }
            float rackYaw = Mathf.Atan2(-n.x, -n.z) * Mathf.Rad2Deg;
            KitCandles(m, L(1.3f, 1.15f), 0.2f, 3, VltBoxMin, VltBoxMax);
            KitUrnCluster(m, L(0.9f, -2.4f), 0.45f, 2);
            if (f == 4) { KitCrate(m, L(0.8f, -3.6f), yaw + 90f, 1f); KitWeaponRack(m, L(0.7f, 4.4f), rackYaw); }
            if (f == 6) { KitCrate(m, L(0.8f, 2.4f), yaw, 1f); KitWeaponRack(m, L(0.7f, -4.4f), rackYaw); KitWeaponRack(m, L(0.7f, 4.4f), rackYaw); }
            if (f == 0) KitWeaponRack(m, L(0.7f, -4.4f), rackYaw);
        }

        /// <summary>Half disc fan of triangles facing <paramref name="facing"/>.</summary>
        private static void VltFan(Geo g, Vector3 c, Vector3 u, Vector3 up, Vector3 facing, float radius, Color32[] pal)
        {
            const int n = 9;
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * i / n, a1 = Mathf.PI * (i + 1) / n;
                g.Tri(c, c + u * (radius * Mathf.Cos(a0)) + up * (radius * Mathf.Sin(a0)), c + u * (radius * Mathf.Cos(a1)) + up * (radius * Mathf.Sin(a1)), facing, Pick(pal));
            }
        }

        // ------------------------------------------------------------------ the exit portal

        private static void VltPortal(MiniModule m)
        {
            Geo g = m.g;
            Vector3 right = Vector3.right, up = Vector3.up, back = Vector3.back;
            Vector3 o = m.W(-2.6f, 0f, 11.7f);
            var ar = new Arch(2.6f, 1.1f, 2.1f);
            Skin(g, o, right, up, back, 5.2f, 4.4f, 0.9f, 0.5f, Trim, new[] { ar });
            Ring(g, o, right, up, back, ar, Trim, 0.36f, 0.07f, 9);
            Reveal(g, o, right, up, back, ar, 0.5f, Trim, true, 9);
            Skin(g, m.W(-1.1f, 0f, 12.2f), right, up, back, 2.2f, 2.1f, 0.8f, 0.5f, VltPortalPal);
            VltFan(g, m.W(0f, 2.1f, 12.18f), right, up, back, 1.1f, VltPortalPal);
            Skin(g, m.W(-2.6f, 0f, 11.7f), Vector3.forward, up, Vector3.left, 1.1f, 4.4f, 0.9f, 0.5f, Trim);
            Skin(g, m.W(2.6f, 0f, 12.8f), back, up, right, 1.1f, 4.4f, 0.9f, 0.5f, Trim);
            Box(g, m.W(-2.9f, 4.4f, 11.55f), m.W(2.9f, 4.65f, 12.8f), Pick(Trim), 0.03f);
            Box(g, m.W(-2.85f, 0f, 11.55f), m.W(-1.0f, 0.3f, 12.8f), Pick(Trim), 0.02f);
            Box(g, m.W(1.0f, 0f, 11.55f), m.W(2.85f, 0.3f, 12.8f), Pick(Trim), 0.02f);
            m.Solid("PortalL", new Vector3(-2.6f, 0f, 11.7f), new Vector3(-1.1f, 4.4f, 12.8f));
            m.Solid("PortalR", new Vector3(1.1f, 0f, 11.7f), new Vector3(2.6f, 4.4f, 12.8f));
            m.Solid("PortalBack", new Vector3(-1.1f, 0f, 12.2f), new Vector3(1.1f, 4.4f, 12.8f));
        }

        // ------------------------------------------------------------------ colonnade, arches, ambulatory roof

        private static void VltColonnade(MiniModule m)
        {
            Geo g = m.g;
            Vector3 up = Vector3.up;
            for (int k = 0; k < 8; k++)
            {
                float al = (22.5f + 45f * k) * Mathf.Deg2Rad;
                float x = VltColR * Mathf.Cos(al), z = VltColR * Mathf.Sin(al);
                Vector3 c = m.W(x, 0f, z);
                Drum(g, c, 0f, 0.95f, 0f, 0f, 0.9f, 0.45f, 8, Trim, true, 0f);
                if (k == 1)
                {
                    BrokenShaft(g, c + up * 0.45f, 0.5f, 1.7f, Ashlar);
                    m.Solid("Column", new Vector3(x - 0.55f, 0f, z - 0.55f), new Vector3(x + 0.55f, 2.4f, z + 0.55f));
                    continue;
                }
                Drum(g, c, 0f, 0.66f, 0.45f, 0f, 0.56f, 4.9f, 8, Ashlar, true, 0f);
                Drum(g, c, 0f, 0.66f, 2.6f, 0f, 0.66f, 2.85f, 8, Trim, true, 0f);
                Drum(g, c, 0f, 0.56f, 4.9f, 0f, 0.82f, 5.5f, 8, Trim, true, 0f);
                Drum(g, c, 0f, 0.95f, 5.5f, 0f, 0.95f, 5.9f, 8, Trim, true, 0f);
                m.Solid("Column", new Vector3(x - 0.6f, 0f, z - 0.6f), new Vector3(x + 0.6f, 6f, z + 0.6f));
            }

            float Fd = VltT * VltDrumA, Fo = VltT * VltOuterA;
            for (int f = 0; f < 8; f++)
            {
                Vector3 n = VltN(f), u = VltU(f);
                Vector3 o = m.c + n * VltDrumA - u * Fd + up * VltSpring;
                var ar = new Arch(Fd, 2.6f, 0f);
                Skin(g, o, u, up, -n, 2f * Fd, VltDrumTop - VltSpring, 1.1f, 0.55f, Ashlar, new[] { ar });
                if (f != 2) Ring(g, o, u, up, -n, ar, Trim, 0.4f, 0.07f, 9);
                Reveal(g, o, u, up, -n, ar, 0.45f, Trim, false, 9);
                Vector3 oo = m.c + n * VltOuterA - u * Fo + up * VltSpring;
                Skin(g, m.c + n * VltOuterA - u * Fo + up * (VltGal - 0.3f), u, up, -n, 2f * Fo, 0.3f, 1.1f, 0.3f, Trim);
                Skin(g, oo, u, up, n, 2f * Fo, VltCeil - VltSpring, 1.1f, 0.55f, Ashlar, new[] { new Arch(Fo, 2.4f, 0f) });
                Block(g, m.c + n * (VltDrumA - 0.25f) + up * (VltDrumTop + 0.17f), new Vector3(2f * Fd * 0.97f, 0.35f, 0.5f),
                    Quaternion.Euler(0f, Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg, 0f), Pick(Trim), 0.02f);
            }
        }

        private static void VltDome(MiniModule m)
        {
            Geo g = m.g;
            Vector3 axisPoint = m.c + new Vector3(0f, 7f, 0f);
            for (int b = 0; b < 5; b++)
            {
                float a0 = VltDomeA[b], a1 = VltDomeA[b + 1], y0 = VltDomeY[b], y1 = VltDomeY[b + 1];
                for (int f = 0; f < 8; f++)
                {
                    Vector3 n = VltN(f), u = VltU(f);
                    int k = Mathf.Max(2, Mathf.RoundToInt(VltT * (a0 + a1) / 1.5f));
                    for (int j = 0; j < k; j++)
                    {
                        float q0 = (float)j / k, q1 = (float)(j + 1) / k;
                        bool crack = (f == 2 && b >= 1 && b <= 3 && q1 > 0.2f && q0 < 0.8f)
                                     || (f == 1 && b == 2 && q0 >= 0.7f) || (f == 3 && b == 2 && q1 <= 0.3f);
                        if (crack && R(0f, 1f) < 0.85f) continue;
                        Vector3 A = VltPt(m, n, u, a0, q0, y0), B = VltPt(m, n, u, a0, q1, y0), C = VltPt(m, n, u, a1, q1, y1), D = VltPt(m, n, u, a1, q0, y1);
                        Tile(g, A, B, C, D, (axisPoint - (A + B + C + D) * 0.25f).normalized, Pick(Web), 0.03f, R(0.008f, 0.03f));
                    }
                }
            }
            // radial ribs on the eight vertices
            for (int k = 0; k < 8; k++)
            {
                float al = (22.5f + 45f * k) * Mathf.Deg2Rad;
                for (int b = 0; b < 5; b++)
                {
                    if ((k == 1 || k == 2) && b >= 1 && b <= 3 && b != 1) continue;
                    float r0 = VltDomeA[b] / 0.92388f, r1 = VltDomeA[b + 1] / 0.92388f;
                    Vector3 p0 = m.c + new Vector3(r0 * Mathf.Cos(al), VltDomeY[b] - 0.1f, r0 * Mathf.Sin(al));
                    Vector3 p1 = m.c + new Vector3(r1 * Mathf.Cos(al), VltDomeY[b + 1] - 0.1f, r1 * Mathf.Sin(al));
                    Limb(g, p0, p1, 0.11f, 0.1f, Pick(Trim), 0f);
                }
            }
            // oculus rim, broken on one side
            Vector3 oc = m.W(0f, 16.4f, 0f);
            for (int i = 0; i < 8; i++)
            {
                if (i == 5 || i == 6) continue;
                float a0 = Mathf.PI * 2f * (i + 0.5f) / 8f, a1 = Mathf.PI * 2f * (i + 1.5f) / 8f;
                Vector3 Rp(float r, float a, float y) { return oc + new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a)); }
                Hexa(g, new[]
                {
                    Rp(2.0f, a0, -0.1f), Rp(2.7f, a0, -0.1f), Rp(2.7f, a1, -0.1f), Rp(2.0f, a1, -0.1f),
                    Rp(2.0f, a0, 0.35f), Rp(2.7f, a0, 0.35f), Rp(2.7f, a1, 0.35f), Rp(2.0f, a1, 0.35f)
                }, Pick(Trim), 0.02f);
            }
        }

        // ------------------------------------------------------------------ the sunken centre

        private static void VltCentre(MiniModule m)
        {
            Geo g = m.g;
            Box(g, m.W(-2.2f, VltLow, -2.1f), m.W(2.2f, -0.15f, 3.0f), Pick(Trim), 0.03f);
            Box(g, m.W(-1.9f, -0.15f, -1.75f), m.W(1.9f, -0.05f, 2.75f), Shade(Pick(Trim), 0.92f), 0.02f);
            m.Solid("Dais", new Vector3(-2.2f, VltLow, -2.1f), new Vector3(2.2f, -0.05f, 3.0f));
            m.Put("Royal sarcophagus", miniKit.sarcB, new Vector3(0f, -0.05f, -0.1f), 90f, 1.3f);
            m.Solid("Sarcophagus", new Vector3(-0.9f, -0.05f, -1.5f), new Vector3(0.9f, 1.8f, 1.3f));
            m.Put("Effigy plinth", miniKit.plinth, new Vector3(0f, -0.05f, 2.1f), 0f, 1.3f);
            m.Put("Effigy of the king", miniKit.warrior, new Vector3(0f, 0.21f, 2.1f), 0f, 1.3f, true);
            m.Solid("Effigy", new Vector3(-0.7f, -0.05f, 1.45f), new Vector3(0.7f, 2.5f, 2.75f));
            var purse=new KitXf(m,V3(1.37f,-.05f,.405f),-24f);
            KitTube(purse,V3(0,0,0),V3(0,.1f,0),.115f,.162f,9,C(91,46,26));
            KitTube(purse,V3(0,.1f,0),V3(.031f,.155f,-.043f),.162f,.058f,9,C(108,59,32));
            KitTube(purse,V3(.03f,.142f,-.04f),V3(.035f,.163f,-.052f),.08f,.072f,8,C(178,125,62));
            KitTube(purse,V3(.035f,.163f,-.052f),V3(.05f,.19f,-.101f),.065f,.092f,8,C(95,49,26),true,false);
            // two cold spectral braziers flank the dais (the sarcophagus' cold light), candles on its south corners
            KitBrazier(m, new Vector3(-3.5f, VltLow, 0.4f), VltBoxMin, VltBoxMax, true);
            KitBrazier(m, new Vector3(3.6f, VltLow, -3.0f), VltBoxMin, VltBoxMax, true);
            KitCandles(m, new Vector3(-1.8f, -0.05f, -1.6f), 0.15f, 3, VltBoxMin, VltBoxMax);
            KitCandles(m, new Vector3(1.8f, -0.05f, -1.6f), 0.15f, 3, VltBoxMin, VltBoxMax);
            // royal rug from the south-east passage to the steps, and on to the dais; bones of fallen raiders by the boss
            KitRug(m, new Vector3(6.5f, 0f, -6.5f), -45f, 2.0f, 4.4f);
            KitRug(m, new Vector3(0f, VltLow, -3.4f), 0f, 1.8f, 2.6f);
            KitBonePile(m, new Vector3(-3.5f, VltLow, -2.4f), 0.5f);
            KitBonePile(m, new Vector3(2.0f, VltLow, -3.0f), 0.4f);
            KitSkull(m, new Vector3(-3.3f, VltLow, -1.8f), 30f, 1f);
        }

        /// <summary>Braziers, cages, fallen banner.</summary>
        private static void VltFurnishing(MiniModule m)
        {
            foreach (float deg in VltBrazierAngles)
            {
                float al = deg * Mathf.Deg2Rad;
                float x = 10.3f * Mathf.Cos(al), z = 10.3f * Mathf.Sin(al);
                KitBrazier(m, new Vector3(x, 0f, z), VltBoxMin, VltBoxMax);
            }
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    VltCage(m, sx * 2.97f, sz * 2.97f, 7.6f, 15.2f);
            GameObject fb = m.Put("Fallen banner", miniKit.standard, new Vector3(-6.2f, 0.12f, -10.8f), 20f, 1.1f);
            if (fb != null) fb.transform.rotation = Quaternion.Euler(86f, 20f, 0f);
        }

        private static readonly float[] VltBrazierAngles = { 22.5f, 112.5f, 157.5f, 202.5f, 247.5f, 292.5f, 337.5f };

        private static void VltCage(MiniModule m, float x, float z, float yb, float chainTop)
        {
            Geo g = m.g;
            Color32 fe = Iron, fe2 = Shade(Iron, 0.85f);
            Vector3 Wp(float dx, float y, float dz) { return m.W(x + dx, y, z + dz); }
            Box(g, Wp(-0.45f, yb, -0.45f), Wp(0.45f, yb + 0.07f, 0.45f), fe, 0f);
            Box(g, Wp(-0.45f, yb + 1.25f, -0.45f), Wp(0.45f, yb + 1.32f, 0.45f), fe, 0f);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    Box(g, Wp(sx * 0.42f - 0.025f, yb + 0.07f, sz * 0.42f - 0.025f), Wp(sx * 0.42f + 0.025f, yb + 1.25f, sz * 0.42f + 0.025f), fe2, 0f);
            foreach (float i in new[] { -0.14f, 0.14f })
                foreach (float s in new[] { -0.42f, 0.42f })
                {
                    Box(g, Wp(i - 0.015f, yb + 0.07f, s - 0.015f), Wp(i + 0.015f, yb + 1.25f, s + 0.015f), fe2, 0f);
                    Box(g, Wp(s - 0.015f, yb + 0.07f, i - 0.015f), Wp(s + 0.015f, yb + 1.25f, i + 0.015f), fe2, 0f);
                }
            Vector3 apex = Wp(0f, yb + 1.62f, 0f), mid = Wp(0f, yb + 1.32f, 0f);
            Vector3[] cn = { Wp(-0.45f, yb + 1.32f, -0.45f), Wp(0.45f, yb + 1.32f, -0.45f), Wp(0.45f, yb + 1.32f, 0.45f), Wp(-0.45f, yb + 1.32f, 0.45f) };
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = cn[i], b = cn[(i + 1) % 4];
                g.Tri(apex, a, b, (a + b) * 0.5f - mid + Vector3.up * 0.3f, fe);
            }
            KitChain(m, new Vector3(x, yb + 1.62f, z), new Vector3(x, chainTop, z), 24);
        }

        // ------------------------------------------------------------------ sunken floor with the crypt stair opening

        private static bool VltInOct(Vector2 p, float a)
        {
            for (int k = 0; k < 8; k++)
            {
                float ang = k * Mathf.PI / 4f;
                if (p.x * Mathf.Cos(ang) + p.y * Mathf.Sin(ang) > a + 1e-4f) return false;
            }
            return true;
        }

        private static List<Vector2> VltClip(Vector2[] poly, float a)
        {
            var cur = new List<Vector2>(poly);
            for (int k = 0; k < 8 && cur.Count > 0; k++)
            {
                float ang = k * Mathf.PI / 4f;
                Vector2 nn = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var nxt = new List<Vector2>();
                for (int i = 0; i < cur.Count; i++)
                {
                    Vector2 p = cur[i], q = cur[(i + 1) % cur.Count];
                    float dp = Vector2.Dot(nn, p) - a, dq = Vector2.Dot(nn, q) - a;
                    if (dp <= 0f) nxt.Add(p);
                    if ((dp < 0f && dq > 0f) || (dp > 0f && dq < 0f)) nxt.Add(p + (q - p) * (dp / (dp - dq)));
                }
                cur = nxt;
            }
            return cur;
        }

        /// <summary>Sunken floor as 0.8 m cells (grid lines on z = 3.125 - 0.8k and x = 0.8k), clipped to the octagon, with the stair opening left out.</summary>
        private static void VltSunkenFloor(MiniModule m)
        {
            const float cs = 0.8f, zo = 3.125f;
            Geo g = m.g;
            for (int i = -6; i < 6; i++)
                for (int k = -10; k <= 2; k++)
                {
                    float x0 = i * cs, x1 = x0 + cs, z0 = zo + k * cs, z1 = z0 + cs;
                    if (x0 >= -2.2f && x1 <= 2.2f && z0 >= -2.1f && z1 <= 3.0f) continue;
                    if (x0 >= 2.4f - 1e-3f && x1 <= 4.0f + 1e-3f && z0 >= -0.875f - 1e-3f && z1 <= 3.125f + 1e-3f) continue;
                    Vector2[] c = { new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1) };
                    bool inside = true;
                    foreach (Vector2 p in c) if (!VltInOct(p, VltFloorA)) inside = false;
                    if (inside)
                    {
                        Tile(g, m.W(x0, VltLow, z0), m.W(x1, VltLow, z0), m.W(x1, VltLow, z1), m.W(x0, VltLow, z1), Vector3.up, Pick(Floor), 0.025f, R(0.008f, 0.025f));
                        continue;
                    }
                    List<Vector2> poly = VltClip(c, VltFloorA);
                    if (poly.Count < 3) continue;
                    Color32 col = Pick(Floor);
                    for (int t = 1; t < poly.Count - 1; t++)
                        g.Tri(m.W(poly[0].x, VltLow, poly[0].y), m.W(poly[t].x, VltLow, poly[t].y), m.W(poly[t + 1].x, VltLow, poly[t + 1].y), Vector3.up, col);
                }
            // rails round the opening (open on the north side, where the stair is entered)
            VltRail(m, 2.3f, -0.975f, 2.3f, 3.125f, VltLow);
            VltRail(m, 4.1f, -0.975f, 4.1f, 3.125f, VltLow);
            VltRail(m, 2.3f, -0.975f, 4.1f, -0.975f, VltLow);
        }

        /// <summary>Axis-aligned rail: posts every metre, two bars, collider 1.1 high.</summary>
        private static void VltRail(MiniModule m, float x0, float z0, float x1, float z1, float yFloor)
        {
            Geo g = m.g;
            Color32 fe = Shade(Iron, 1.1f);
            float len = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(z1 - z0));
            int posts = Mathf.Max(2, Mathf.RoundToInt(len) + 1);
            for (int i = 0; i < posts; i++)
            {
                float t = (float)i / (posts - 1), px = Mathf.Lerp(x0, x1, t), pz = Mathf.Lerp(z0, z1, t);
                if (miniRaidLook) PostCollars(g,m.W(px,yFloor,pz),1f,.05f);
                Box(g, m.W(px - 0.05f, yFloor, pz - 0.05f), m.W(px + 0.05f, yFloor + 1.0f, pz + 0.05f), fe, 0f);
            }
            float ax = Mathf.Min(x0, x1), bx = Mathf.Max(x0, x1), az = Mathf.Min(z0, z1), bz = Mathf.Max(z0, z1);
            Box(g, m.W(ax - 0.04f, yFloor + 0.95f, az - 0.04f), m.W(bx + 0.04f, yFloor + 1.05f, bz + 0.04f), fe, 0f);
            Box(g, m.W(ax - 0.03f, yFloor + 0.5f, az - 0.03f), m.W(bx + 0.03f, yFloor + 0.57f, bz + 0.03f), fe, 0f);
            m.Solid("Rail", new Vector3(ax - 0.06f, yFloor, az - 0.06f), new Vector3(bx + 0.06f, yFloor + 1.1f, bz + 0.06f));
        }

        // ------------------------------------------------------------------ upper level: the gallery at y 5

        private static void VltGallery(MiniModule m)
        {
            Geo g = m.g;
            System.Func<Vector3, bool> collapsed = p => p.x > -13.4f && p.x < -8.0f && p.z > -1.7f && p.z < 3.3f;
            VltOctRing(m, VltOuterA, VltA, VltGal - 0.3f, false, Web, 1.3f, collapsed);
            VltOctRing(m, VltOuterA, VltA, VltGal, true, Floor, 1.3f, collapsed);
            VltOctRing(m, VltOuterA, VltA, VltCeil, false, Web, 1.3f);
            VltOctSolid(m, "Gallery", VltOuterA, VltA, VltGal, VltMissingTiles(VltOuterA, VltA, 1.3f, 4, collapsed));

            // balustrade along the colonnade, one run per bay (the west bay is the collapsed one)
            const float ap = 8.9f;
            float L = VltT * ap - 0.75f;
            for (int f = 0; f < 8; f++)
            {
                if (f == 4) continue;
                Vector3 n = VltN(f), u = VltU(f), up = Vector3.up;
                Quaternion q = Quaternion.Euler(0f, Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg, 0f);
                Vector3 c0 = m.c + n * ap;
                Block(g, c0 + up * (VltGal + 0.08f), new Vector3(2f * L, 0.16f, 0.22f), q, Pick(Trim), 0f);
                Color32 cap = Pick(Trim);
                Vector3 crest = c0 + up * (VltGal + 1.03f);
                if (miniRaidLook) Coping(g,crest-u*L,crest+u*L,.26f,.12f,cap);
                else Block(g,crest,new Vector3(2f*L,.12f,.26f),q,cap,0f);
                int cnt = Mathf.RoundToInt(2f * L / 0.45f);
                for (int i = 0; i <= cnt; i++)
                {
                    Vector3 foot = c0 + u * (-L + 2f * L * i / cnt) + up * VltGal;
                    Color32 post = Pick(Trim);
                    if (miniRaidLook)
                    {
                        FacedBlock(g,foot+up*.56f,V3(.11f,.66f,.11f),q,CutTint(post),Flutes,.009f);
                        FacedBlock(g,foot+up*.201f,V3(.17f,.082f,.17f),q,CutTint(post),Beads,.008f);
                        FacedBlock(g,foot+up*.925f,V3(.16f,.09f,.16f),q,CutTint(post),Beads,.008f);
                    }
                    else Block(g,foot+up*.55f,V3(.09f,.86f,.09f),q,post,0f);
                }
                if ((f & 1) == 0)
                {
                    Vector3 c = n * ap;
                    bool ew = Mathf.Abs(n.x) > 0.5f;
                    float hx = ew ? 0.1f : L, hz = ew ? L : 0.1f;
                    m.Solid("Balustrade", new Vector3(c.x - hx, VltGal, c.z - hz), new Vector3(c.x + hx, VltGal + 1.1f, c.z + hz));
                }
                else
                    for (float s = -L; s <= L + 0.01f; s += 0.4f)
                    {
                        Vector3 c = n * ap + u * s;
                        m.Solid("Balustrade", new Vector3(c.x - 0.3f, VltGal, c.z - 0.3f), new Vector3(c.x + 0.3f, VltGal + 1.1f, c.z + 0.3f));
                    }
            }

            // dressing: urns, weapon racks, candles (statues and their candelabra stand in the niches)
            KitUrnCluster(m, new Vector3(2.7f, VltGal, 11.8f), 0.45f, 2);
            KitUrnCluster(m, new Vector3(-2.7f, VltGal, 11.8f), 0.45f, 2);
            KitUrnCluster(m, new Vector3(3.4f, VltGal, -11.8f), 0.45f, 2);
            KitWeaponRack(m, new Vector3(11.9f, VltGal, 1.5f), -90f);
            KitWeaponRack(m, new Vector3(-3.0f, VltGal, -11.9f), 0f);
            KitCandles(m, new Vector3(11.3f, VltGal, -3.5f), 0.2f, 3, VltBoxMin, VltBoxMax);
            KitCandles(m, new Vector3(-11.3f, VltGal, -5.5f), 0.2f, 3, VltBoxMin, VltBoxMax);
            KitCandles(m, new Vector3(0f, VltGal, -11.6f), 0.2f, 3, VltBoxMin, VltBoxMax);
        }

        /// <summary>
        /// The north-east stair: from the hall floor through the north-east diagonal face (opening z 6.4..8.0, 12 steps east),
        /// a landing at y 2.4 (x 13.875..15.45), 13 steps back west (z 9.6..11.2) and a landing at y 5 that opens onto the gallery.
        /// Risers 0.2, treads 0.25, tread edges at x = k*0.25 + 0.125.
        /// </summary>
        private static void VltStairwell(MiniModule m)
        {
            Geo g = m.g;
            Vector3 up = Vector3.up, X = Vector3.right, Z = Vector3.forward;
            Skin(g, m.W(15.45f, 0f, 6.4f), Z, up, -X, 4.8f, 8f, 1.8f, 1.1f, Ashlar);
            Skin(g, m.W(11.7f, 0f, 6.4f), X, up, Z, 3.75f, 8f, 1.8f, 1.1f, Ashlar);
            Skin(g, m.W(6.9f, 0f, 11.2f), X, up, -Z, 8.55f, 8f, 1.8f, 1.1f, Ashlar);
            Skin(g, m.W(10.1f, 0f, 8.0f), X, up, -Z, 3.775f, 8f, 1.8f, 1.1f, Ashlar);
            Skin(g, m.W(8.5f, 0f, 9.6f), X, up, Z, 5.375f, 8f, 1.8f, 1.1f, Ashlar);
            Skin(g, m.W(13.875f, 0f, 8.0f), Z, up, X, 1.6f, 8f, 1.8f, 1.1f, Ashlar);
            Skin(g, m.W(13.875f, 4.4f, 6.4f), Z, up, -X, 1.6f, 3.6f, 1.8f, 1.1f, Ashlar);
            // ceilings: 4.4 over the first flight, 8.0 elsewhere
            Tile(g, m.W(11.7f, 4.4f, 6.4f), m.W(13.875f, 4.4f, 6.4f), m.W(13.875f, 4.4f, 8.0f), m.W(10.1f, 4.4f, 8.0f), Vector3.down, Pick(Web), 0.02f, 0.01f);
            Tile(g, m.W(8.5f, 8f, 9.6f), m.W(11.2f, 8f, 9.6f), m.W(11.2f, 8f, 11.2f), m.W(6.9f, 8f, 11.2f), Vector3.down, Pick(Web), 0.02f, 0.01f);
            Tile(g, m.W(11.2f, 8f, 9.6f), m.W(13.875f, 8f, 9.6f), m.W(13.875f, 8f, 11.2f), m.W(11.2f, 8f, 11.2f), Vector3.down, Pick(Web), 0.02f, 0.01f);
            Tile(g, m.W(13.875f, 8f, 6.4f), m.W(15.45f, 8f, 6.4f), m.W(15.45f, 8f, 11.2f), m.W(13.875f, 8f, 11.2f), Vector3.down, Pick(Web), 0.02f, 0.01f);
            // first flight: 12 steps east from x 10.875 (top y 0.2 .. 2.4)
            for (int j = 1; j <= 12; j++)
            {
                float xa = 10.875f + 0.25f * (j - 1), xb = xa + 0.25f, top = 0.2f * j;
                MasonStep(g, m.W(xa, 0f, 6.4f), m.W(xb, top, 8.0f), Pick(Trim), 0f);
                m.Solid("StairA", new Vector3(xa, -0.4f, 6.4f), new Vector3(xb, top, 8.0f));
            }
            Box(g, m.W(13.875f, 0f, 6.4f), m.W(15.45f, 2.4f, 11.2f), Pick(Trim), 0f);
            m.Solid("StairLanding", new Vector3(13.875f, -0.4f, 6.4f), new Vector3(15.45f, 2.4f, 11.2f));
            m.Solid("StairApproach", new Vector3(10.0f, -0.4f, 6.4f), new Vector3(11.0f, 0f, 8.0f));
            // second flight: 13 steps back west from x 13.875 (top y 2.6 .. 5.0), then the landing up to the diagonal face
            for (int j = 1; j <= 13; j++)
            {
                float xb = 13.875f - 0.25f * (j - 1), xa = xb - 0.25f, top = 2.4f + 0.2f * j;
                MasonStep(g, m.W(xa, 0f, 9.6f), m.W(xb, top, 11.2f), Pick(Trim), 0f);
                m.Solid("StairB", new Vector3(xa, -0.4f, 9.6f), new Vector3(xb, top, 11.2f));
            }
            Tile(g, m.W(10.625f, VltGal, 9.6f), m.W(8.5f, VltGal, 9.6f), m.W(6.9f, VltGal, 11.2f), m.W(10.625f, VltGal, 11.2f), Vector3.up, Pick(Trim), 0.02f, 0.01f);
            m.Solid("StairTop", new Vector3(6.9f, VltGal - 0.4f, 9.6f), new Vector3(10.875f, VltGal, 11.2f));
            // the masonry under that landing: without it one walked through the diagonal face into the bare space below the
            // stair, which has no floor, and fell out of the map (owner, 24 Dec 2026)
            for (float z0 = 9.6f; z0 < 11.19f; z0 += 0.2f)
                m.Solid("StairBase", new Vector3(18.1f - z0 - 0.1f, -0.4f, z0), new Vector3(10.625f, VltGal - 0.4f, z0 + 0.2f));
            KitWallTorch(m, new Vector3(12.8f, 3.0f, 6.4f), 180f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, new Vector3(15.45f, 4.6f, 8.8f), 90f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, new Vector3(12.0f, 5.0f, 11.2f), 0f, VltBoxMin, VltBoxMax);
        }

        // ------------------------------------------------------------------ lower level: the royal ossuary crypt at y -4

        private static readonly Vector3 VltCryMin = new Vector3(-4.0f, -4.5f, -4.7f), VltCryMax = new Vector3(4.0f, -1.0f, 5.1f);

        /// <summary>
        /// Ossuary under the sunken octagon: floor y -4, x -4..4, z -4.6..5.0, barrel vault (spring -2.3, crown -1.1).
        /// Entered by 16 steps (risers 0.2, treads 0.25, edges at z = k*0.25 + 0.125) going south from the sunken floor
        /// through the opening x 2.4..4.0, z -0.875..3.125 (railed on three sides).
        /// </summary>
        private static void VltCrypt(MiniModule m)
        {
            Geo g = m.g;
            Vector3 up = Vector3.up, X = Vector3.right, Z = Vector3.forward;
            MiniFloor(m, -4f, -4.6f, 4f, 5.0f, -4f, Floor, 0.15f, 1.0f, true);
            Skin(g, m.W(-4f, -4f, -4.6f), Z, up, X, 9.6f, 1.7f, 1.6f, 0.57f, Ashlar);
            Skin(g, m.W(4f, -4f, 5.0f), -Z, up, -X, 9.6f, 1.7f, 1.6f, 0.57f, Ashlar);
            Skin(g, m.W(-4f, -4f, -4.6f), X, up, Z, 8f, 1.7f, 1.6f, 0.57f, Ashlar);
            Skin(g, m.W(4f, -4f, 5.0f), -X, up, -Z, 8f, 1.7f, 1.6f, 0.57f, Ashlar);
            Skin(g, m.W(4f, -2.3f, -0.875f), Z, up, -X, 4.0f, 1.7f, 1.6f, 0.57f, Ashlar);   // well wall above the stair
            m.Solid("CryptWall", new Vector3(-4.6f, -4.4f, -5.2f), new Vector3(-4f, -1f, 5.6f));
            m.Solid("CryptWall", new Vector3(4f, -4.4f, -5.2f), new Vector3(4.6f, -1f, 5.6f));
            m.Solid("CryptWall", new Vector3(-4.6f, -4.4f, -5.2f), new Vector3(4.6f, -1f, -4.6f));
            m.Solid("CryptWall", new Vector3(-4.6f, -4.4f, 5.0f), new Vector3(4.6f, -1f, 5.6f));

            // barrel vault, left open over the stair (x > 2.83 for z -0.875..3.125)
            float[] zb = { -4.6f, -0.875f, 3.125f, 5.0f };
            Vector3 P(float th, float z) { return m.W(-4f * Mathf.Cos(th), -2.3f + 1.2f * Mathf.Sin(th), z); }
            for (int zi = 0; zi < 3; zi++)
            {
                int pieces = Mathf.Max(1, Mathf.RoundToInt((zb[zi + 1] - zb[zi]) / 1.3f));
                for (int k = 0; k < 8; k++)
                {
                    if (zi == 1 && k >= 6) continue;
                    float t0 = Mathf.PI * k / 8f, t1 = Mathf.PI * (k + 1) / 8f, tm = (t0 + t1) * 0.5f;
                    Vector3 facing = new Vector3(Mathf.Cos(tm) / 4f, -Mathf.Sin(tm) / 1.2f, 0f).normalized;
                    for (int j = 0; j < pieces; j++)
                    {
                        float za = Mathf.Lerp(zb[zi], zb[zi + 1], (float)j / pieces), zc = Mathf.Lerp(zb[zi], zb[zi + 1], (float)(j + 1) / pieces);
                        Tile(g, P(t0, za), P(t0, zc), P(t1, zc), P(t1, za), facing, Pick(Web), 0.03f, R(0.008f, 0.025f));
                    }
                }
            }
            foreach (float zr in new[] { -2.7f, 1.1f, 4.0f })
                for (int k = 0; k < 8; k++)
                {
                    if (zr > -0.875f && zr < 3.125f && k >= 6) continue;
                    Limb(g, P(Mathf.PI * k / 8f, zr), P(Mathf.PI * (k + 1) / 8f, zr), 0.12f, 0.12f, Pick(Trim), 0f);
                }
            VltFanE(g, m.W(0f, -2.3f, -4.6f), X, up, Z, 4f, 1.2f, Web);
            VltFanE(g, m.W(0f, -2.3f, 5.0f), X, up, -Z, 4f, 1.2f, Web);

            // the stair: 16 steps from y -0.8 to -3.8, edges at z = 3.125 - 0.25k
            for (int i = 1; i <= 16; i++)
            {
                float zt = 3.125f - 0.25f * (i - 1), zbt = zt - 0.25f, top = VltLow - 0.2f * i;
                MasonStep(g, m.W(2.4f, -4f, zbt), m.W(4.0f, top, zt), Pick(Trim), 0f);
                m.Solid("CryptStair", new Vector3(2.4f, -4.4f, zbt), new Vector3(4.0f, top, zt));
            }
            VltCryptWell(m);

            // ossuary niches (skulls on two shelves each)
            foreach (float z in new[] { -3.0f, 0.4f, 3.6f }) VltNiche(m, new Vector3(-4f, -4f, z), new Vector3(1f, 0f, 0f));
            VltNiche(m, new Vector3(4f, -4f, -3.4f), new Vector3(-1f, 0f, 0f));
            foreach (float x in new[] { -2.0f, 1.6f }) VltNiche(m, new Vector3(x, -4f, -4.6f), new Vector3(0f, 0f, 1f));

            // sarcophagi, urns, bones, light
            m.Put("Sarcophagus", miniKit.sarcC, new Vector3(-2.0f, -4f, 4.5f), 0f);
            m.Solid("Sarcophagus", new Vector3(-2.8f, -4f, 4.0f), new Vector3(-1.2f, -2.5f, 5.0f));
            m.Put("Sarcophagus", miniKit.sarcA, new Vector3(0.9f, -4f, 4.5f), 0f);
            m.Solid("Sarcophagus", new Vector3(0.1f, -4f, 4.0f), new Vector3(1.7f, -2.5f, 5.0f));
            m.Put("Sarcophagus", miniKit.sarcB, new Vector3(-1.2f, -4f, 0.6f), 90f);
            m.Solid("Sarcophagus", new Vector3(-1.85f, -4f, -0.45f), new Vector3(-0.55f, -2.5f, 1.65f));
            KitUrnCluster(m, new Vector3(-3.3f, -4f, -1.9f), 0.4f, 2);
            KitBonePile(m, new Vector3(0f, -4f, -2.2f), 0.5f);
            KitBrazier(m, new Vector3(-3.2f, -4f, -3.4f), VltCryMin, VltCryMax, true);
            KitGlowCrystal(m, new Vector3(-3.4f, -4f, 2.2f), 0.9f, VltCryMin, VltCryMax);
            KitGlowCrystal(m, new Vector3(3.3f, -4f, 4.2f), 0.7f, VltCryMin, VltCryMax);
            KitCandles(m, new Vector3(-3.3f, -4f, 4.4f), 0.2f, 3, VltCryMin, VltCryMax);
            KitCandles(m, new Vector3(2.1f, -4f, 4.5f), 0.2f, 3, VltCryMin, VltCryMax);
            KitCandles(m, new Vector3(-1.2f, -4f, 2.1f), 0.2f, 3, VltCryMin, VltCryMax);
        }

        /// <summary>
        /// The faces of the stair well between the sunken floor and the vault below it. The vault stops at x 2.83 beside the
        /// stair, and behind its edge one looked out of the map (24 Dec 2026): the riser of the first step, the south end
        /// of the well and its west side, which leans from the floor's edge to the vault's.
        /// </summary>
        private static void VltCryptWell(MiniModule m)
        {
            Geo g = m.g;
            Vector3 up = Vector3.up, X = Vector3.right, Z = Vector3.forward;
            const float x0 = 2.4f, x1 = 4f, south = -0.875f, north = 3.125f, lip = -1.36f;
            Vector3 V(int k) { float th = Mathf.PI * k / 8f; return new Vector3(-4f * Mathf.Cos(th), -2.3f + 1.2f * Mathf.Sin(th), south); }
            MiniOwnRandom(241224, () =>
            {
                Skin(g, m.W(x0, VltLow - 0.2f, north), X, up, -Z, x1 - x0, 0.2f, 0.8f, 0.2f, Trim);
                Skin(g, m.W(x0, lip, south), X, up, Z, x1 - x0, VltLow - lip, 0.8f, 0.38f, Ashlar);
                Color32 foot = Pick(Ashlar);
                Vector3 a = V(6), b = V(7), c = V(8);
                Vector3 P(float x, float y) { return m.W(x, y, south); }
                g.Tri(P(x0, lip), P(a.x, lip), P(a.x, a.y), Z, foot);
                g.Quad(P(a.x, lip), P(b.x, lip), P(b.x, b.y), P(a.x, a.y), Z, foot);
                g.Quad(P(b.x, lip), P(c.x, lip), P(c.x, c.y), P(b.x, b.y), Z, foot);
                Vector3 down = new Vector3(a.x - x0, a.y - VltLow, 0f);
                Skin(g, m.W(x0, VltLow, south), Z, down.normalized, new Vector3(-down.y, down.x, 0f).normalized, north - south, down.magnitude, 1f, 0.48f, Ashlar);
            });
        }

        /// <summary>Half ellipse fan (lunette) with its base on the spring line.</summary>
        private static void VltFanE(Geo g, Vector3 c, Vector3 u, Vector3 up, Vector3 facing, float rx, float ry, Color32[] pal)
        {
            const int n = 8;
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * i / n, a1 = Mathf.PI * (i + 1) / n;
                g.Tri(c, c + u * (rx * Mathf.Cos(a0)) + up * (ry * Mathf.Sin(a0)), c + u * (rx * Mathf.Cos(a1)) + up * (ry * Mathf.Sin(a1)), facing, Pick(pal));
            }
        }

        /// <summary>Ossuary niche on a crypt wall: frame, dark back, two shelves of skulls. wallPt is on the wall at floor level; nrm points into the room.</summary>
        private static void VltNiche(MiniModule m, Vector3 wallPt, Vector3 nrm)
        {
            Geo g = m.g;
            Vector3 lat = new Vector3(Mathf.Abs(nrm.z), 0f, Mathf.Abs(nrm.x)), na = new Vector3(Mathf.Abs(nrm.x), 0f, Mathf.Abs(nrm.z));
            void B(float along, float depth, float y, float hl, float hd, float hy)
            {
                Vector3 c = m.c + wallPt + lat * along + nrm * depth + Vector3.up * y;
                Vector3 h = lat * hl + na * hd + Vector3.up * hy;
                Box(g, c - h, c + h, Pick(Trim), 0f);
            }
            Skin(g, m.c + wallPt - lat * 0.65f + nrm * 0.04f + Vector3.up * 0.3f, lat, Vector3.up, nrm, 1.3f, 1.3f, 0.7f, 0.5f, Niche);
            B(-0.7f, 0.08f, 0.95f, 0.06f, 0.08f, 0.68f);
            B(0.7f, 0.08f, 0.95f, 0.06f, 0.08f, 0.68f);
            B(0f, 0.08f, 1.66f, 0.76f, 0.08f, 0.06f);
            B(0f, 0.17f, 0.55f, 0.65f, 0.17f, 0.03f);
            B(0f, 0.17f, 1.15f, 0.65f, 0.17f, 0.03f);
            float yaw = Mathf.Atan2(nrm.x, nrm.z) * Mathf.Rad2Deg;
            for (int i = 0; i < 3; i++)
            {
                float along = -0.4f + 0.4f * i;
                KitSkull(m, wallPt + lat * along + nrm * 0.17f + Vector3.up * 0.58f, yaw + R(-15f, 15f), 0.9f);
                KitSkull(m, wallPt + lat * along + nrm * 0.17f + Vector3.up * 1.18f, yaw + R(-15f, 15f), 0.9f);
            }
        }


        // ------------------------------------------------------------------ detail pass

        private static Vector3 VltWp(int f, float s, float y) { return VltN(f) * VltA + VltU(f) * s + new Vector3(0f, y, 0f); }

        private static void VltDetails(MiniModule m)
        {
            // ---- light first: torches where the braziers do not reach (north wall, north-east face, gallery)
            KitWallTorch(m, new Vector3(5.0f, 2.6f, VltA), 0f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, new Vector3(-5.0f, 2.6f, VltA), 0f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, VltWp(1, -0.35f, 2.4f), 45f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, new Vector3(0f, VltGal + 1.3f, VltA), 0f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, new Vector3(-VltA, VltGal + 1.3f, -3.5f), 270f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, new Vector3(-VltA, VltGal + 1.3f, 4.6f), 270f, VltBoxMin, VltBoxMax);

            // ---- hall walls (ground level, under the gallery slab at 4.7)
            foreach (int f in new[] { 0, 3, 4, 6 })
            {
                Vector3 ni = -VltN(f);
                DetWallCracks(m, VltWp(f, -3.7f, 0f), ni, 2.6f, 4.2f, 3);
                DetMossWall(m, VltWp(f, -3.7f, 0f), ni, 2.6f, 1.3f);
                DetSaltStain(m, VltWp(f, -3.7f, 0f), ni, 1.6f, 3.0f);
                DetWallCracks(m, VltWp(f, 3.7f, 0f), ni, 2.6f, 4.2f, 2);
                DetMissingBricks(m, VltWp(f, 3.7f, 0f), ni, 2.6f, 3.5f, 2);
                DetWallBaseDebris(m, VltWp(f, -3.4f, 0f), ni, 2.0f);
                DetWallBaseDebris(m, VltWp(f, 3.4f, 0f), ni, 2.0f);
            }
            foreach (int f in new[] { 1, 5, 7 })
            {
                Vector3 ni = -VltN(f);
                float s = f == 1 ? 3.4f : 3.0f;
                DetWallCracks(m, VltWp(f, s, 0f), ni, 2.2f, 4.2f, 3);
                DetMissingBricks(m, VltWp(f, s, 0f), ni, 2.2f, 3.5f, 1);
                DetMossWall(m, VltWp(f, s, 0f), ni, 2.2f, 1.2f);
                DetWallBaseDebris(m, VltWp(f, s, 0f), ni, 2.0f);
            }
            foreach (float sx in new[] { -1f, 1f })
            {
                DetWallCracks(m, VltWp(2, sx * 4.6f, 0f), Vector3.back, 1.2f, 2.2f, 2);
                DetWallBaseDebris(m, VltWp(2, sx * 4.6f, 0f), Vector3.back, 1.4f);
            }
            // runes on the portal (pilasters and the field above the arch)
            DetCarvedRunes(m, new Vector3(-1.85f, 0.5f, 11.7f), Vector3.back, 1.0f, 1.5f);
            DetCarvedRunes(m, new Vector3(1.85f, 0.5f, 11.7f), Vector3.back, 1.0f, 1.5f);
            DetCarvedRunes(m, new Vector3(0f, 3.72f, 11.7f), Vector3.back, 2.0f, 0.6f);
            // royal frieze round the drum (axis faces)
            foreach (int f in new[] { 0, 2, 4, 6 })
                DetFrieze(m, VltN(f) * (VltDrumA - 0.02f), -VltN(f), 5.2f, 9.3f, false);
            // empty sconces between the lit ones
            DetEmptySconce(m, new Vector3(VltA, 2.6f, -2.9f), Vector3.left);
            DetEmptySconce(m, new Vector3(-VltA, 2.6f, 2.9f), Vector3.right);
            DetEmptySconce(m, new Vector3(2.5f, VltGal + 1.3f, VltA), Vector3.back);
            DetEmptySconce(m, new Vector3(-2.5f, VltGal + 1.3f, VltA), Vector3.back);

            // ---- hall floors and ceilings
            DetPuddle(m, new Vector3(1.8f, VltLow, 4.0f), 1.0f, 0.8f);
            DetPuddle(m, new Vector3(-9.0f, 0f, -0.3f), 1.2f, 1.0f);
            DetIronGrate(m, new Vector3(-6.8f, 0f, -8.8f), 0.8f, 0.8f);
            DetMossFloor(m, new Vector3(-12.0f, 0f, -6.5f), 1.0f);
            DetMossFloor(m, new Vector3(6.0f, 0f, -12.0f), 1.0f);
            DetFloorDebris(m, new Vector3(-9f, 0f, -11.8f), new Vector3(-7f, 0f, -10.6f), 2f);
            DetFloorDebris(m, new Vector3(-11.5f, 0f, 6.0f), new Vector3(-9.5f, 0f, 9.5f), 2f);
            DetFloorDebris(m, new Vector3(-4f, VltLow, -3.2f), new Vector3(-2.6f, VltLow, -1.4f), 2f);
            DetStalactites(m, new Vector3(-11.0f, VltGal - 0.35f, 3.9f), 0.9f, 4);
            DetStalactites(m, new Vector3(-1.6f, 14.5f, 5.2f), 0.8f, 4);
            DetRoots(m, new Vector3(-10.5f, VltCeil - 0.05f, 0.5f), 3.0f, 3);

            // ---- gallery
            foreach (float sx in new[] { -1f, 1f })
                DetWallCracks(m, VltWp(2, sx * 4.3f, VltGal), Vector3.back, 1.8f, 2.8f, 2);
            DetMissingBricks(m, VltWp(2, -4.3f, VltGal), Vector3.back, 1.8f, 2.4f, 1);
            DetSaltStain(m, VltWp(2, 4.3f, VltGal), Vector3.back, 1.4f, 2.6f);
            DetWallCracks(m, VltWp(0, -3.2f, VltGal), Vector3.left, 2.2f, 2.8f, 3);
            DetMossWall(m, VltWp(0, -3.2f, VltGal), Vector3.left, 2.2f, 1.0f);
            DetWallCracks(m, VltWp(6, 3.9f, VltGal), Vector3.forward, 2.2f, 2.8f, 2);
            DetWallBaseDebris(m, VltWp(6, 3.9f, VltGal), Vector3.forward, 2.0f);
            DetFloorDebris(m, new Vector3(-9f, VltGal, -11.8f), new Vector3(-6.6f, VltGal, -10.6f), 2f);
            DetWebStrands(m, new Vector3(-VltA, VltCeil - 0.05f, 5.0f), Vector3.right, Vector3.down, 0.9f);
            DetDeadAdventurer(m, new Vector3(6.0f, VltGal, -12.4f), 0f, false);
            DetRatNest(m, new Vector3(-5.5f, VltGal, -12.2f));

            // ---- sunken ring: the raiders who failed the boss; offering shrine at the east tomb
            DetDeadAdventurer(m, new Vector3(-1.9f, VltLow, -2.5f), 180f, false);
            DetDeadAdventurer(m, new Vector3(-1.0f, VltLow, 3.4f), 0f, false);
            DetOfferingShrine(m, new Vector3(VltA, 0f, 1.9f), -90f, VltBoxMin, VltBoxMax);

            // ---- stair well
            DetWallCracks(m, new Vector3(15.45f, 0f, 9.0f), Vector3.left, 1.8f, 3.0f, 2);
            DetWebStrands(m, new Vector3(15.45f, 7.95f, 11.2f), Vector3.left, Vector3.down, 0.8f);

            // ---- ossuary
            DetWallCracks(m, new Vector3(-4f, -4f, -1.3f), Vector3.right, 1.5f, 1.5f, 2);
            DetWallCracks(m, new Vector3(-4f, -4f, 2.0f), Vector3.right, 1.3f, 1.5f, 2);
            DetMossWall(m, new Vector3(-4f, -4f, -1.3f), Vector3.right, 1.5f, 0.8f);
            DetWallCracks(m, new Vector3(-0.2f, -4f, -4.6f), Vector3.forward, 1.6f, 1.5f, 2);
            DetWallCracks(m, new Vector3(4f, -4f, -1.8f), Vector3.left, 0.9f, 1.4f, 1);
            DetWallBaseDebris(m, new Vector3(-4f, -4f, -1.3f), Vector3.right, 1.6f);
            DetPuddle(m, new Vector3(1.0f, -4f, -3.5f), 1.2f, 0.9f);
            DetIronGrate(m, new Vector3(-0.7f, -4f, -3.5f), 0.8f, 0.8f);
            DetFloorDebris(m, new Vector3(-2.6f, -4f, -3.9f), new Vector3(-1.2f, -4f, -2.6f), 2f);
            DetRoots(m, new Vector3(-1.0f, -1.15f, -2.4f), 2.0f, 3);
            DetWebStrands(m, new Vector3(-4f, -2.4f, -4.6f), Vector3.right, Vector3.forward, 0.9f);
            DetWebStrands(m, new Vector3(4f, -2.4f, -4.6f), Vector3.left, Vector3.forward, 0.9f);
            DetWebStrands(m, new Vector3(-4f, -2.4f, 5.0f), Vector3.right, Vector3.back, 0.9f);
            DetDeadAdventurer(m, new Vector3(2.95f, -4f, -4.2f), 0f, false);
            DetRatNest(m, new Vector3(-2.9f, -4f, -0.5f));
        }

        // ------------------------------------------------------------------ ruin

        private static void VltRuin(MiniModule m)
        {
            Geo g = m.g;
            FallenDrums(g, m.W(4.4f, 0f, 8.6f), new Vector3(1f, 0f, 0.2f), 0.5f, 1.2f, 2, Ashlar);
            Rubble(g, m.W(-2.6f, 0f, 9.2f), 1.3f, 0.7f, 18, Ashlar);
            Rubble(g, m.W(-3.0f, VltLow, 2.6f), 0.8f, 0.6f, 12, Ashlar);
            Rubble(g, m.W(-10.2f, 0f, 1.0f), 1.3f, 0.7f, 16, Ashlar);
            Chips(g, m.W(-12f, 0f, -1f), m.W(-8.5f, 0f, 3f), 5, Ashlar);
            Rubble(g, m.W(-11.6f, 0f, 6.2f), 0.9f, 0.4f, 10, Ashlar);
            Rubble(g, m.W(5.6f, 0f, -11.6f), 0.8f, 0.35f, 8, Ashlar);
            Chips(g, m.W(-9f, 0f, -9f), m.W(-5f, 0f, -5f), 6, Ashlar);
            Chips(g, m.W(-1f, 0f, 8f), m.W(5f, 0f, 11f), 6, Ashlar);
            Chips(g, m.W(-3f, VltLow, -4.5f), m.W(3f, VltLow, -2.5f), 4, Ashlar);
            Chips(g, m.W(8f, 0f, -2f), m.W(11f, 0f, 2f), 4, Ashlar);
        }

        // ------------------------------------------------------------------ light

        private static readonly Vector3 VltBoxMin = new Vector3(-15.4f, -1f, -15.4f), VltBoxMax = new Vector3(15.4f, 17.6f, 15.4f);

        private static void VltLights(MiniModule m)
        {
            // braziers, candles and candelabra register their own lamps (see the Kit calls); here: oculus light and the portal
            Vector3 moon = new Vector3(0.24f, 1.29f, 1.61f), teal = new Vector3(0.12f, 0.73f, 0.87f);
            m.Lamp(new Vector3(0f, 13.5f, 0f), moon, 0.12f, 0f, VltBoxMin, VltBoxMax);
            m.Shaft(new Vector3(0f, 9f, 0f), new Vector3(1.9f, 8.2f, 1.9f), new Vector2(0f, 0f), 0.22f);
            m.Lamp(new Vector3(0f, 2.0f, 11.1f), teal * 2f, 0.45f, 0f, VltBoxMin, VltBoxMax);
            m.Pool(new Vector3(0f, 1.2f, 11.6f), new Vector3(1.8f, 1.6f, 1.4f), 0.25f, 0f);
            // wall torches in both passages (SE: walls x 9.6 and x 6.4; SW: walls z -9.6 and z -6.4)
            KitWallTorch(m, new Vector3(9.6f, 2.2f, -13.0f), 90f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, new Vector3(6.4f, 2.2f, -12.6f), 270f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, new Vector3(-13.0f, 2.2f, -9.6f), 180f, VltBoxMin, VltBoxMax);
            KitWallTorch(m, new Vector3(-12.6f, 2.2f, -6.4f), 0f, VltBoxMin, VltBoxMax);
        }
    }
}
