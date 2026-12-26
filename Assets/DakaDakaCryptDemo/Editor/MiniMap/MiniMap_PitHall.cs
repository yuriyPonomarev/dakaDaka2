using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // PitHall module: great hall with a deep pit and wooden scaffolding (reference LargeRoomPit kit: huge pillars,
        // brick arcade walls, wooden scaffolding / stairs / ramps / floors, chains, candles, ground lamps; arrangement is ours).
        //
        // Plan (local metres, centre 0,0; walls 12 m; flat ceiling at 12 with a collapsed hole x,z -3..3):
        //  - Hall floor y = 0 all round the pit. Six huge pillars 2.4 m at x = +-10.5, z = -10.5 / 0 / 10.5 carry two arcades
        //    (round arches springing at y 6.5, spans 8.1 m, wall 1.2 m thick above y = 6).
        //  - LOWER level: pit x,z -6..6, floor y = -6, masonry walls. Wooden stair of 29 steps (rise 0.2, tread 0.25): 20 steps west
        //    along the north wall from x 1.625 (z 4.375..6), a landing x -6..-3.375 z 4.375..6 at y -4.2, then 8 steps south along
        //    the west wall (x -6..-4.375) down to z 2.375 and the floor. Kerb round the rim (0.45..0.58 m), gap only at x 0.65..1.625
        //    on the north rim where the stair starts. Heap, bones, broken crate/barrel, lantern on the bridge trestle.
        //  - UPPER level: wooden scaffold ring at y = +4 (deck top), 2 m wide: x,z 6.625..8.625 round the pit. South-east
        //    corner collapsed (south row ends x = 5, east row starts z = -3.5). Stair from the hall floor: x 2..4, z -13.625..-8.625,
        //    20 steps (rise 0.2 tread 0.25). Plank bridge z -1..1: west half x -6.625..-0.9, east half x 2.6..6.625, gap between,
        //    end rails on both halves. Winch/hoist frame on the north row (posts x -0.35 and 2.05, z 7.6), boom over the pit to
        //    z = 0, chains, hanging cage (x 0.85, z -0.4, y 1.0..3.2) inside the bridge gap.
        //  - Landings at y = 0: W (-15.5..-13, z -9.5..-6.5), N (x -9.5..-6.5, z 13..15.5), E (13..15.5, z 6.5..9.5) are free hall floor;
        //    so are both south landings (x -+9.5..-+6.5, z -15.5..-13: owner, 2 Dec 2026: no dead-end rooms).
        //  - Posts (y = 0): (-12.8,3.6) (11.8,-3.7) (2.5,12.6). Chest (14.3, 0, 0).
        // ===================================================================================================================
        private const float PitR = 6f, PitY = -6f, PitDeck = 4f, PitDo = 8.625f, PitDi = 6.625f;
        private static readonly Vector3 PitHallMin = new Vector3(-15.5f, -0.5f, -15.5f), PitHallMax = new Vector3(15.5f, 12.2f, 15.5f);
        private static readonly Vector3 PitUpMin = new Vector3(-10f, 3.4f, -10f), PitUpMax = new Vector3(10f, 12.2f, 10f);
        private static readonly Vector3 PitLowMin = new Vector3(-6f, -6.6f, -6f), PitLowMax = new Vector3(6f, 0.3f, 6f);

        private static readonly Color32[] PitWood = { C(104, 64, 30, 1), C(92, 58, 28, 1), C(116, 74, 36, 1), C(84, 52, 26, 1) };
        private static readonly Color32[] PitWoodOld = { C(70, 46, 28, 1), C(78, 52, 32, 1), C(62, 42, 26, 1), C(86, 60, 38, 1) };

        /// <summary>PitHall module: pillared hall, deep pit with wooden stair, scaffold ring, bridge and hoist.</summary>
        private static void MM_PitHall(MiniModule m)
        {
            m.wallHeight = 12f;
            m.ruin = 0.55f;

            PitFloors(m);
            PitMasonry(m);
            PitPitWalls(m);
            PitKerb(m);
            PitPitStairs(m);
            PitPitFloorDressing(m);
            PitDeckAndPosts(m);
            PitBridge(m);
            PitHallStair(m);
            PitHoist(m);
            PitCollapse(m);
            PitFurnish(m);
            PitLanterns(m);
            PitLightAndPosts(m);
            PitDetails(m);
        }

        // ------------------------------------------------------------------ small helpers

        private static void PitBox(MiniModule m, float x0, float y0, float z0, float x1, float y1, float z1, Color32 col, float bevel = 0f)
        {
            if (miniRaidLook && col.a == Oak.a)
                RailTimber(m.g, m.W(x0,y0,z0), m.W(x1,y1,z1), col);
            else Box(m.g, m.W(Mathf.Min(x0, x1), Mathf.Min(y0, y1), Mathf.Min(z0, z1)), m.W(Mathf.Max(x0, x1), Mathf.Max(y0, y1), Mathf.Max(z0, z1)), col, bevel);
        }

        private static void PitSolid(MiniModule m, string name, float x0, float y0, float z0, float x1, float y1, float z1)
        {
            m.Solid(name, new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));
        }

        /// <summary>Square-section timber between two LOCAL points (half = half the side).</summary>
        private static void PitBeam(MiniModule m, Vector3 a, Vector3 b, float half, Color32 col)
        {
            if (miniRaidLook && col.a == Oak.a) Handrail(m.g, m.W(a), m.W(b), half, col);
            else Limb(m.g, m.W(a), m.W(b), half, half, col, 0f);
        }

        // ------------------------------------------------------------------ floors, pillars, arcades, walls, ceiling

        private static void PitFloors(MiniModule m)
        {
            MiniFloor(m, -15.5f, -15.5f, -PitR, 15.5f, 0f, Floor, 0.3f);
            MiniBeddedFloor(m, PitR, -15.5f, 15.5f, 15.5f, 0f, Floor, 0.3f, includeFooting: false);
            MiniFloor(m, -PitR, -15.5f, PitR, -PitR, 0f, Floor, 0.3f);
            MiniFloor(m, -PitR, PitR, PitR, 15.5f, 0f, Floor, 0.3f);
            MiniFloor(m, -PitR, -PitR, PitR, PitR, PitY, Floor, 0.4f);
        }

        private static void PitMasonry(MiniModule m)
        {
            foreach (float x in new[] { -10.5f, 10.5f })
            {
                foreach (float z in new[] { -10.5f, 0f, 10.5f }) PitPillar(m, x, z);
                PitArcade(m, x, -9.3f, -1.2f);
                PitArcade(m, x, 1.2f, 9.3f);
            }

            // wall pilasters (skip the neighbourhood of every doorway)
            float[] us = { -12f, -4f, 4f, 12f };
            for (int side = 0; side < 4; side++)
                foreach (float u in us)
                {
                    bool near = false;
                    for (int k = 0; k < 2; k++)
                        if (m.At(side, k) != Socket.Wall && Mathf.Abs(u - (k == 0 ? -SocketOffset : SocketOffset)) < 2.8f) near = true;
                    if (near) continue;
                    PitPilaster(m, side, u, R(0f, 1f) < 0.35f ? R(5.5f, 10f) : 11.6f);
                }

            // flat ceiling at 12 with a collapsed hole over the pit centre
            float wh = m.wallHeight;
            MiniCeiling(m, -15.5f, -15.5f, 15.5f, -3f, wh);
            MiniCeiling(m, -15.5f, 3f, 15.5f, 15.5f, wh);
            MiniCeiling(m, -15.5f, -3f, -3f, 3f, wh);
            MiniCeiling(m, 3f, -3f, 15.5f, 3f, wh);
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 3; j++)
                {
                    if (R(0f, 1f) < 0.22f) continue;
                    float t0 = -3f + 2f * j, t1 = t0 + 1.96f;
                    Color32 col = Pick(Trim);
                    switch (i)
                    {
                        case 0: PitBox(m, t0 - (j == 0 ? 0.4f : 0f), wh - 0.5f, 3f, t1 + (j == 2 ? 0.4f : 0f), wh - 0.04f, 3.4f, col, 0.03f); break;
                        case 1: PitBox(m, t0 - (j == 0 ? 0.4f : 0f), wh - 0.5f, -3.4f, t1 + (j == 2 ? 0.4f : 0f), wh - 0.04f, -3f, col, 0.03f); break;
                        case 2: PitBox(m, -3.4f, wh - 0.5f, t0, -3f, wh - 0.04f, t1, col, 0.03f); break;
                        default: PitBox(m, 3f, wh - 0.5f, t0, 3.4f, wh - 0.04f, t1, col, 0.03f); break;
                    }
                }
        }

        /// <summary>Huge square pillar 2.4 m: stepped base, four ashlar faces, two-stage capital under the ceiling.</summary>
        private static void PitPillar(MiniModule m, float x, float z)
        {
            Vector3 up = Vector3.up;
            const float hw = 1.2f;
            PitBox(m, x - 1.4f, 0f, z - 1.4f, x + 1.4f, 0.6f, z + 1.4f, Pick(Trim), 0.03f);
            PitBox(m, x - 1.3f, 0.6f, z - 1.3f, x + 1.3f, 0.85f, z + 1.3f, Pick(Trim), 0.03f);
            float h = 11.1f - 0.85f;
            Skin(m.g, m.W(x - hw, 0.85f, z - hw), Vector3.right, up, Vector3.back, 2f * hw, h, 1.2f, 1.0f, Ashlar);
            Skin(m.g, m.W(x - hw, 0.85f, z + hw), Vector3.right, up, Vector3.forward, 2f * hw, h, 1.2f, 1.0f, Ashlar);
            Skin(m.g, m.W(x + hw, 0.85f, z - hw), Vector3.forward, up, Vector3.right, 2f * hw, h, 1.2f, 1.0f, Ashlar);
            Skin(m.g, m.W(x - hw, 0.85f, z - hw), Vector3.forward, up, Vector3.left, 2f * hw, h, 1.2f, 1.0f, Ashlar);
            PitBox(m, x - 1.35f, 11.1f, z - 1.35f, x + 1.35f, 11.5f, z + 1.35f, Pick(Trim), 0.03f);
            PitBox(m, x - 1.5f, 11.5f, z - 1.5f, x + 1.5f, 11.97f, z + 1.5f, Pick(Trim), 0.03f);
            PitSolid(m, "Pillar", x - hw, 0f, z - hw, x + hw, 12f, z + hw);
        }

        /// <summary>Arcade wall between two pillars: 1.2 m thick masonry above y = 6 with one round arch, voussoirs on both faces.</summary>
        private static void PitArcade(MiniModule m, float x, float z0, float z1)
        {
            Vector3 up = Vector3.up;
            const float yb = 6f;
            float w = z1 - z0;
            var arch = new Arch(w * 0.5f, w * 0.5f, 0.5f);
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector3 n = new Vector3(sg, 0f, 0f);
                Vector3 o = m.W(x + sg * 0.6f, yb, z0);
                Skin(m.g, o, Vector3.forward, up, n, w, 5.96f, 1.3f, 0.7f, Ashlar, new[] { arch });
                Ring(m.g, o, Vector3.forward, up, n, arch, Trim, 0.4f, 0.06f, 9);
            }
            Reveal(m.g, m.W(x + 0.6f, yb, z0), Vector3.forward, up, Vector3.right, arch, 1.2f, Trim, false, 9);
        }

        /// <summary>Engaged pilaster on a perimeter wall (side 0 S, 1 E, 2 N, 3 W; u along the wall), base, shaft, capital.</summary>
        private static void PitPilaster(MiniModule m, int side, float u, float top)
        {
            Vector3 n = SideOut(side), a = SideAlong(side);
            void Seg(float y0, float y1, float grow, Color32 col)
            {
                Vector3 p0 = n * WallInner + a * (u - 0.45f - grow), p1 = n * (WallInner - 0.55f - grow) + a * (u + 0.45f + grow);
                Vector3 lo = Vector3.Min(p0, p1), hi = Vector3.Max(p0, p1);
                PitBox(m, lo.x, y0, lo.z, hi.x, y1, hi.z, col, 0.02f);
            }
            Seg(0f, 0.45f, 0.06f, Pick(Trim));
            Seg(0.45f, top - 0.35f, 0f, Pick(Ashlar));
            Seg(top - 0.35f, top, 0.06f, Pick(Trim));
            Vector3 q0 = n * WallInner + a * (u - 0.5f), q1 = n * (WallInner - 0.62f) + a * (u + 0.5f);
            Vector3 mn = Vector3.Min(q0, q1), mx = Vector3.Max(q0, q1);
            PitSolid(m, "Pilaster", mn.x, 0f, mn.z, mx.x, top, mx.z);
            if (top < 11f)
            {
                Vector3 foot = m.W(n * (WallInner - 1.2f) + a * u);
                Rubble(m.g, new Vector3(foot.x, 0f, foot.z), 0.8f, 0.4f, 9, Ashlar);
            }
        }

        private static void PitPitWalls(MiniModule m)
        {
            Vector3 up = Vector3.up;
            float h = -PitY;
            Skin(m.g, m.W(-PitR, PitY, PitR), Vector3.right, up, Vector3.back, 12f, h, 1.4f, 0.75f, Ashlar);
            Skin(m.g, m.W(-PitR, PitY, -PitR), Vector3.right, up, Vector3.forward, 12f, h, 1.4f, 0.75f, Ashlar);
            Skin(m.g, m.W(PitR, PitY, -PitR), Vector3.forward, up, Vector3.left, 12f, h, 1.4f, 0.75f, Ashlar);
            Skin(m.g, m.W(-PitR, PitY, -PitR), Vector3.forward, up, Vector3.right, 12f, h, 1.4f, 0.75f, Ashlar);
            PitSolid(m, "PitWallN", -6.6f, PitY - 0.1f, 6f, 6.6f, -0.4f, 6.6f);
            PitSolid(m, "PitWallS", -6.6f, PitY - 0.1f, -6.6f, 6.6f, -0.4f, -6f);
            PitSolid(m, "PitWallE", 6f, PitY - 0.1f, -6f, 6.6f, -0.4f, 6f);
            PitSolid(m, "PitWallW", -6.6f, PitY - 0.1f, -6f, -6f, -0.4f, 6f);
            // beam stubs left in the pit walls by an older scaffold
            float[] sy = { -2.1f, -3.3f, -4.4f, -2.7f, -3.9f };
            float[] sx = { -3.4f, 2.6f, 4.8f, -1.2f, 1.1f };
            for (int i = 0; i < sx.Length; i++)
            {
                float len = R(0.5f, 1.1f);
                PitBox(m, sx[i] - 0.15f, sy[i] - 0.15f, -PitR, sx[i] + 0.15f, sy[i] + 0.15f, -PitR + len, Pick(PitWoodOld));
            }
        }

        // ------------------------------------------------------------------ kerb and fence round the pit rim

        private static void PitKerb(MiniModule m)
        {
            PitKerbRun(m, true, 6f, 6.45f, -6.45f, 6.45f, 0.65f, 1.625f);   // north rim: the gap is where the stair starts
            PitKerbRun(m, true, -6.45f, -6f, -6.45f, 6.45f, 0f, 0f);
            PitKerbRun(m, false, 6f, 6.45f, -6f, 6f, 0f, 0f);
            PitKerbRun(m, false, -6.45f, -6f, -6f, 6f, 0f, 0f);
            PitFenceRun(m, true, 6.225f, -6.2f, 6.2f, 0.65f, 1.625f);
            PitFenceRun(m, true, -6.225f, -6.2f, 6.2f, 0f, 0f);
            PitFenceRun(m, false, 6.225f, -5.6f, 5.6f, 0f, 0f);
            PitFenceRun(m, false, -6.225f, -5.6f, 5.6f, 0f, 0f);
        }

        /// <summary>Stone kerb pieces c0..c1 across, a0..a1 along (alongX: along local x); a gap g0..g1 is left open.</summary>
        private static void PitKerbRun(MiniModule m, bool alongX, float c0, float c1, float a0, float a1, float g0, float g1)
        {
            var spans = new List<Vector2>();
            if (g1 > g0) { spans.Add(new Vector2(a0, g0)); spans.Add(new Vector2(g1, a1)); }
            else spans.Add(new Vector2(a0, a1));
            foreach (Vector2 sp in spans)
            {
                if (sp.y - sp.x < 0.1f) continue;
                float s = sp.x;
                while (s < sp.y - 0.02f)
                {
                    float e = Mathf.Min(sp.y, s + R(0.9f, 1.5f));
                    if (sp.y - e < 0.5f) e = sp.y;
                    float h = R(0.45f, 0.58f);
                    Color32 col = Pick(Trim);
                    if (alongX) PitBox(m, s, 0f, c0, e - 0.02f, h, c1, col, 0.02f);
                    else PitBox(m, c0, 0f, s, c1, h, e - 0.02f, col, 0.02f);
                    s = e;
                }
                if (alongX) PitSolid(m, "Kerb", sp.x, 0f, c0, sp.y, 0.6f, c1);
                else PitSolid(m, "Kerb", c0, 0f, sp.x, c1, 0.6f, sp.y);
            }
        }

        /// <summary>Broken wooden fence on the kerb (visual only; the kerb is the barrier).</summary>
        private static void PitFenceRun(MiniModule m, bool alongX, float c, float a0, float a1, float g0, float g1)
        {
            Color32 col = Pick(PitWoodOld);
            float prev = float.NaN;
            for (float s = a0; s <= a1 + 0.01f; s += 1.9f)
            {
                bool inGap = g1 > g0 && s > g0 - 0.3f && s < g1 + 0.3f;
                if (inGap) { prev = float.NaN; continue; }
                bool tall = R(0f, 1f) > 0.2f;
                float top = tall ? 1.55f : R(0.9f, 1.2f);
                if (alongX) PitBox(m, s - 0.05f, 0.45f, c - 0.05f, s + 0.05f, top, c + 0.05f, col);
                else PitBox(m, c - 0.05f, 0.45f, s - 0.05f, c + 0.05f, top, s + 0.05f, col);
                if (!float.IsNaN(prev) && tall)
                    foreach (float ry in new[] { 0.95f, 1.35f })
                    {
                        if (R(0f, 1f) < 0.25f) continue;
                        if (alongX) PitBox(m, prev, ry, c - 0.035f, s, ry + 0.07f, c + 0.035f, col);
                        else PitBox(m, c - 0.035f, ry, prev, c + 0.035f, ry + 0.07f, s, col);
                    }
                prev = tall ? s : float.NaN;
            }
        }

        // ------------------------------------------------------------------ the pit: wooden stair, floor dressing

        private static void PitTread(MiniModule m, float x0, float z0, float x1, float z1, float top, bool westFront)
        {
            Color32 col = Pick(PitWood);
            PitBox(m, x0, top - 0.1f, z0, x1, top, z1, col);
            if (westFront) PitBox(m, x0, top - 0.2f, z0, x0 + 0.04f, top - 0.1f, z1, Shade(col, 0.8f));
            else PitBox(m, x0, top - 0.2f, z0, x1, top - 0.1f, z0 + 0.04f, Shade(col, 0.8f));
            PitSolid(m, "PitStep", x0, top - 0.3f, z0, x1, top, z1);
        }

        /// <summary>Stair of 29 steps spiralling down along the north then the west pit wall (see the header).</summary>
        private static void PitPitStairs(MiniModule m)
        {
            for (int i = 1; i <= 20; i++)
            {
                float xb = 1.625f - 0.25f * (i - 1), xa = xb - 0.25f;
                PitTread(m, xa, 4.375f, xb, PitR, -0.2f * i, true);
            }
            // landing in the north-west corner
            PitBox(m, -PitR, -4.3f, 4.375f, -3.375f, -4.2f, PitR, Pick(PitWood));
            PitSolid(m, "PitLanding", -PitR, -4.5f, 4.375f, -3.375f, -4.2f, PitR);
            for (int j = 1; j <= 8; j++)
            {
                float zb = 4.375f - 0.25f * (j - 1), za = zb - 0.25f;
                PitTread(m, -PitR, za, -4.375f, zb, -4.2f - 0.2f * j, false);
            }
            // stringers under the inner edges and posts to the floor
            Color32 wood = Pick(PitWoodOld);
            PitBeam(m, new Vector3(1.625f, -0.25f, 4.45f), new Vector3(-3.375f, -4.25f, 4.45f), 0.08f, wood);
            foreach (float px in new[] { 0.375f, -1.125f, -2.625f })
            {
                float yt = -0.1f - 0.8f * (1.625f - px) - 0.15f - 0.08f;
                PitBox(m, px - 0.09f, PitY, 4.36f, px + 0.09f, yt, 4.54f, wood);
            }
            PitBeam(m, new Vector3(-4.45f, -4.45f, 4.375f), new Vector3(-4.45f, -5.95f, 2.375f), 0.08f, wood);
            PitBox(m, -4.54f, PitY, 4.36f, -4.36f, -4.45f, 4.54f, wood);
            PitBox(m, -3.54f, PitY, 4.36f, -3.36f, -4.3f, 4.54f, wood);
            // handrails on the open edges
            PitSlopeRail(m, true, 4.43f, 1.625f, -3.375f, -0.1f, -4.1f);
            PitSlopeRail(m, true, 4.43f, -3.375f, -4.375f, -4.2f, -4.2f);
            PitSlopeRail(m, false, -4.43f, 4.375f, 2.375f, -4.3f, -5.9f);
            // a ragged tread or two (ruin): loose boards on the steps, not blocking them
            for (int i = 0; i < 3; i++)
            {
                float lx = R(-3f, 1f), ly = -0.8f * (1.625f - lx) - 0.2f;
                Block(m.g, m.W(lx, ly, 5.2f), new Vector3(0.12f, 0.03f, R(0.6f, 1.0f)), Quaternion.Euler(0f, R(-8f, 8f), 0f), Pick(PitWoodOld), 0f);
            }
        }

        /// <summary>Handrail along a sloping stair side: posts, top and middle rail, stepped collider. Coordinates are LOCAL.</summary>
        private static void PitSlopeRail(MiniModule m, bool alongX, float c, float s0, float s1, float y0, float y1)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(s1 - s0) / 1.25f));
            Color32 col = Pick(PitWood);
            Vector3 P(float s, float y) { return alongX ? new Vector3(s, y, c) : new Vector3(c, y, s); }
            for (int k = 0; k <= n; k++)
            {
                float t = (float)k / n, s = Mathf.Lerp(s0, s1, t), y = Mathf.Lerp(y0, y1, t);
                PitBeam(m, P(s, y), P(s, y + 1.05f), 0.05f, col);
            }
            foreach (float h in new[] { 1.0f, 0.5f })
                PitBeam(m, P(s0, y0 + h), P(s1, y1 + h), 0.035f, col);
            for (int k = 0; k < n; k++)
            {
                float t0 = (float)k / n, t1 = (float)(k + 1) / n;
                float sa = Mathf.Lerp(s0, s1, t0), sb = Mathf.Lerp(s0, s1, t1);
                float ya = Mathf.Lerp(y0, y1, t0), yb = Mathf.Lerp(y0, y1, t1);
                float lo = Mathf.Min(ya, yb) - 0.1f, hi = Mathf.Max(ya, yb) + 1.1f;
                if (alongX) PitSolid(m, "SlopeRail", Mathf.Min(sa, sb), lo, c - 0.07f, Mathf.Max(sa, sb), hi, c + 0.07f);
                else PitSolid(m, "SlopeRail", c - 0.07f, lo, Mathf.Min(sa, sb), c + 0.07f, hi, Mathf.Max(sa, sb));
            }
        }

        private static void PitPitFloorDressing(MiniModule m)
        {
            // fallen ceiling under the hole, bones, broken stores
            Rubble(m.g, m.W(0.5f, PitY, -0.3f), 2.3f, 1.9f, 52, Ashlar);
            PitSolid(m, "PitHeap", -0.9f, PitY, -1.6f, 1.9f, PitY + 1.2f, 1.0f);
            Rubble(m.g, m.W(-3.2f, PitY, -4.2f), 0.9f, 0.45f, 12, Ashlar);
            for (int i = 0; i < 6; i++)
                Block(m.g, m.W(R(-2.6f, 3.0f), PitY + R(0.3f, 1.4f), R(-2.2f, 1.6f)), new Vector3(R(1.4f, 2.6f), 0.09f, R(0.22f, 0.3f)), Tumble(35f), Pick(PitWoodOld), 0f);
            KitBonePile(m, new Vector3(3.4f, PitY, -3.2f), 0.6f);
            KitBonePile(m, new Vector3(-2.2f, PitY, -4.7f), 0.5f);
            KitBonePile(m, new Vector3(4.0f, PitY, 3.8f), 0.45f);
            KitBonePile(m, new Vector3(1.0f, PitY, 4.7f), 0.4f);
            KitBonePile(m, new Vector3(0.7f, PitY + 1.15f, -0.4f), 0.35f);
            KitBarrel(m, new Vector3(-4.2f, PitY, -1.4f), 30f, true, true);
            KitCrate(m, new Vector3(4.6f, PitY, 0.9f), 20f, 1f, true);
            KitCrate(m, new Vector3(5.0f, PitY, -0.2f), -35f, 0.8f, false);
            float[,] chipBoxes = { { -5.5f, -5.5f, -1f, -1f }, { 1.5f, -5.5f, 5.5f, 0f }, { -1f, 2f, 5.5f, 5.5f } };
            for (int i = 0; i < chipBoxes.GetLength(0); i++)
                Chips(m.g, m.W(chipBoxes[i, 0], PitY, chipBoxes[i, 1]), m.W(chipBoxes[i, 2], PitY, chipBoxes[i, 3]), 8, Floor);
        }

        // ------------------------------------------------------------------ the scaffold ring at y = +4

        private static void PitPlanks(MiniModule m, bool alongX, float a0, float a1, float c0, float c1, float yTop, float missing, bool ragLo, bool ragHi)
        {
            float a = a0;
            while (a < a1 - 0.05f)
            {
                float w = Mathf.Min(R(0.24f, 0.3f), a1 - a);
                float lo = c0, hi = c1;
                bool rag = (ragLo && a < a0 + 1.2f) || (ragHi && a + w > a1 - 1.2f);
                if (rag)
                {
                    float len = R(0.7f, c1 - c0);
                    if (R(0f, 1f) < 0.5f) hi = lo + len; else lo = hi - len;
                }
                bool gone = R(0f, 1f) < missing && a > a0 + 0.8f && a + w < a1 - 0.8f;
                if (!gone)
                {
                    Color32 col = Shade(Pick(PitWood), R(0.85f, 1.05f));
                    if (alongX) PitBox(m, a, yTop - 0.1f, lo, a + w, yTop, hi, col);
                    else PitBox(m, lo, yTop - 0.1f, a, hi, yTop, a + w, col);
                }
                a += w + 0.025f;
            }
        }

        /// <summary>Rail (posts every ~2 m, top and middle board) along a straight deck edge at local c; a0..a1 along, gaps pairs left open.</summary>
        private static void PitRail(MiniModule m, bool ruin, bool alongX, float c, float a0, float a1, float y, params float[] gaps)
        {
            var spans = new List<Vector2>();
            float s0 = a0;
            for (int i = 0; i + 1 < gaps.Length; i += 2)
            {
                if (gaps[i] > s0) spans.Add(new Vector2(s0, gaps[i]));
                s0 = Mathf.Max(s0, gaps[i + 1]);
            }
            if (a1 > s0) spans.Add(new Vector2(s0, a1));
            foreach (Vector2 iv in spans)
            {
                if (iv.y - iv.x < 0.25f) continue;
                int n = Mathf.Max(1, Mathf.CeilToInt((iv.y - iv.x) / 2.1f));
                float step = (iv.y - iv.x) / n;
                Color32 col = Pick(PitWood);
                for (int k = 0; k <= n; k++)
                {
                    float p = iv.x + k * step;
                    if (alongX) PitBox(m, p - 0.06f, y, c - 0.06f, p + 0.06f, y + 1.1f, c + 0.06f, col);
                    else PitBox(m, c - 0.06f, y, p - 0.06f, c + 0.06f, y + 1.1f, p + 0.06f, col);
                }
                for (int k = 0; k < n; k++)
                {
                    float p0 = iv.x + k * step + 0.06f, p1 = iv.x + (k + 1) * step - 0.06f;
                    bool top = !ruin || R(0f, 1f) > 0.12f, mid = !ruin || R(0f, 1f) > 0.25f;
                    if (top)
                    {
                        if (alongX) PitBox(m, p0, y + 1.0f, c - 0.04f, p1, y + 1.08f, c + 0.04f, col);
                        else PitBox(m, c - 0.04f, y + 1.0f, p0, c + 0.04f, y + 1.08f, p1, col);
                    }
                    if (mid)
                    {
                        if (alongX) PitBox(m, p0, y + 0.5f, c - 0.04f, p1, y + 0.57f, c + 0.04f, col);
                        else PitBox(m, c - 0.04f, y + 0.5f, p0, c + 0.04f, y + 0.57f, p1, col);
                    }
                    if (top || mid)
                    {
                        if (alongX) PitSolid(m, "Rail", p0 - 0.06f, y, c - 0.07f, p1 + 0.06f, y + 1.1f, c + 0.07f);
                        else PitSolid(m, "Rail", c - 0.07f, y, p0 - 0.06f, c + 0.07f, y + 1.1f, p1 + 0.06f);
                    }
                }
            }
        }

        private static void PitDeckAndPosts(MiniModule m)
        {
            float y = PitDeck;
            // ---- planks (south row ragged at its east end, east row ragged at its south end: the collapsed corner)
            PitPlanks(m, true, -PitDo, 5f, -PitDo, -PitDi, y, 0.06f, false, true);
            PitPlanks(m, false, -PitDi, PitDi, -PitDo, -PitDi, y, 0.06f, false, false);
            PitPlanks(m, true, -PitDo, PitDo, PitDi, PitDo, y, 0.06f, false, false);
            PitPlanks(m, false, -3.5f, PitDi, PitDi, PitDo, y, 0.06f, true, false);
            PitSolid(m, "DeckS", -PitDo, y - 0.4f, -PitDo, 5f, y, -PitDi);
            PitSolid(m, "DeckW", -PitDo, y - 0.4f, -PitDi, -PitDi, y, PitDi);
            PitSolid(m, "DeckN", -PitDo, y - 0.4f, PitDi, PitDo, y, PitDo);
            PitSolid(m, "DeckE", PitDi, y - 0.4f, -3.5f, PitDo, y, PitDi);

            // ---- longitudinal beams (outer at 8.4, inner at 6.9), cross ties at the stations
            Color32 bc = Pick(PitWoodOld);
            PitBox(m, -8.5f, 3.64f, -8.5f, 5f, 3.9f, -8.3f, bc);
            PitBox(m, -8.5f, 3.64f, -8.3f, -8.3f, 3.9f, 8.3f, bc);
            PitBox(m, -8.5f, 3.64f, 8.3f, 8.5f, 3.9f, 8.5f, bc);
            PitBox(m, 8.3f, 3.64f, -3.5f, 8.5f, 3.9f, 8.3f, bc);
            PitBox(m, -6.8f, 3.64f, -7.0f, 5f, 3.9f, -6.8f, bc);
            PitBox(m, -7.0f, 3.64f, -6.8f, -6.8f, 3.9f, 6.8f, bc);
            PitBox(m, -6.8f, 3.64f, 6.8f, 6.8f, 3.9f, 7.0f, bc);
            PitBox(m, 6.8f, 3.64f, -3.5f, 7.0f, 3.9f, 6.8f, bc);
            foreach (float s in new[] { -4.2f, 0f, 4.2f })
            {
                Color32 tc = Pick(PitWoodOld);
                PitBox(m, -8.4f, 3.62f, s - 0.08f, -6.9f, 3.88f, s + 0.08f, tc);
                if (s > -3f) PitBox(m, 6.9f, 3.62f, s - 0.08f, 8.4f, 3.88f, s + 0.08f, tc);
                PitBox(m, s - 0.08f, 3.62f, -8.4f, s + 0.08f, 3.88f, -6.9f, tc);
                PitBox(m, s - 0.08f, 3.62f, 6.9f, s + 0.08f, 3.88f, 8.4f, tc);
            }

            // ---- posts: outer and inner, standing on the hall floor, with X braces between the outer ones
            float[,] outer = { { -8.4f, -8.4f }, { -4.2f, -8.4f }, { 0f, -8.4f }, { 4.2f, -8.4f }, { -8.4f, -4.2f }, { -8.4f, 0f }, { -8.4f, 4.2f }, { -8.4f, 8.4f },
                { -4.2f, 8.4f }, { 0f, 8.4f }, { 4.2f, 8.4f }, { 8.4f, 8.4f }, { 8.4f, 4.2f }, { 8.4f, 0f } };
            float[,] inner = { { -6.9f, -6.9f }, { -6.9f, -3.5f }, { -6.9f, 3.5f }, { -6.9f, 6.9f }, { -3.5f, 6.9f }, { 3.5f, 6.9f }, { 6.9f, 6.9f }, { 6.9f, 3.5f },
                { -3.5f, -6.9f }, { 3.5f, -6.9f } };
            foreach (float[,] pts in new[] { outer, inner })
                for (int i = 0; i < pts.GetLength(0); i++)
                {
                    float px = pts[i, 0], pz = pts[i, 1];
                    PitBox(m, px - 0.14f, 0f, pz - 0.14f, px + 0.14f, 3.64f, pz + 0.14f, Pick(PitWood));
                    PitSolid(m, "ScaffoldPost", px - 0.14f, 0f, pz - 0.14f, px + 0.14f, 3.6f, pz + 0.14f);
                }
            Color32 br = Pick(PitWoodOld);
            float[] ax = { -8.4f, -4.2f, 0f, 4.2f, 8.4f };
            for (int i = 0; i < 4; i++)
            {
                float a = ax[i] + 0.16f, b = ax[i + 1] - 0.16f;
                // Short knee braces open the central sightlines from each approach.
                void Bay(Vector3 left, Vector3 right)
                {
                    bool framed = i==1 || i==2;
                    Vector3 u=framed ? Vector3.up*2.35f : Vector3.up*.4f;
                    Vector3 span=(right-left)*(framed ? .27f : 1f);
                    PitBeam(m,left+u,left+span+Vector3.up*3.59f,.071f,br);
                    PitBeam(m,right+u,right-span+Vector3.up*3.59f,.071f,br);
                }
                Bay(new Vector3(-8.4f,0,a-.05f),new Vector3(-8.4f,0,b+.05f));
                Bay(new Vector3(a-.05f,0,8.4f),new Vector3(b+.05f,0,8.4f));
                if (i<3) Bay(new Vector3(a-.05f,0,-8.4f),new Vector3(b+.05f,0,-8.4f));
                if (i>=2) Bay(new Vector3(8.4f,0,a-.05f),new Vector3(8.4f,0,b+.05f));
            }

            // ---- rails: outer and inner, gaps for the stair and the bridge heads
            PitRail(m, true, false, -8.55f, -8.55f, 8.55f, y);
            PitRail(m, true, true, 8.55f, -8.38f, 8.38f, y);
            PitRail(m, true, true, -8.55f, -8.38f, 5f, y, 1.9f, 4.1f);
            PitRail(m, true, false, 8.55f, -3.5f, 8.55f, y);
            PitRail(m, true, false, -6.7f, -6.7f, 6.7f, y, -1.05f, 1.05f);
            PitRail(m, true, true, 6.7f, -6.55f, 6.55f, y);
            PitRail(m, true, true, -6.7f, -6.55f, 5f, y);
            PitRail(m, true, false, 6.7f, -3.5f, 6.7f, y, -1.05f, 1.05f);
        }

        // ------------------------------------------------------------------ bridge over the pit

        private static void PitBridge(MiniModule m)
        {
            float y = PitDeck;
            PitPlanks(m, true, -PitDi, -0.9f, -1f, 1f, y, 0.04f, false, true);
            PitPlanks(m, true, 2.6f, PitDi, -1f, 1f, y, 0.04f, true, false);
            Color32 sc = Pick(PitWoodOld);
            foreach (float z in new[] { -0.85f, 0.65f })
            {
                PitBox(m, -PitDi, 3.58f, z, -0.95f, 3.9f, z + 0.2f, sc);
                PitBox(m, 2.65f, 3.58f, z, PitDi, 3.9f, z + 0.2f, sc);
            }
            PitSolid(m, "BridgeW", -PitDi, y - 0.4f, -1f, -0.9f, y, 1f);
            PitSolid(m, "BridgeE", 2.6f, y - 0.4f, -1f, PitDi, y, 1f);
            // rails on both sides of each half and across both broken ends: nobody walks into the gap by accident
            PitRail(m, false, true, -0.95f, -PitDi, -0.9f, y);
            PitRail(m, false, true, 0.95f, -PitDi, -0.9f, y);
            PitRail(m, false, false, -1.0f, -0.95f, 0.95f, y);
            PitRail(m, false, true, -0.95f, 2.6f, PitDi, y);
            PitRail(m, false, true, 0.95f, 2.6f, PitDi, y);
            PitRail(m, false, false, 2.7f, -0.95f, 0.95f, y);
            // loose boards hanging from the broken ends
            for (int i = 0; i < 3; i++)
            {
                Block(m.g, m.W(-1.05f - 0.1f * i, y - 0.6f - 0.4f * i, R(-0.7f, 0.7f)), new Vector3(0.26f, 0.08f, R(0.9f, 1.6f)), Quaternion.Euler(R(60f, 80f), 0f, R(-10f, 10f)), Pick(PitWoodOld), 0f);
                Block(m.g, m.W(2.75f + 0.1f * i, y - 0.6f - 0.4f * i, R(-0.7f, 0.7f)), new Vector3(0.26f, 0.08f, R(0.9f, 1.6f)), Quaternion.Euler(R(60f, 80f), 0f, R(-10f, 10f)), Pick(PitWoodOld), 0f);
            }
            PitTrestle(m, -3.5f);
            PitTrestle(m, 4.3f);
            // lantern hung from the west trestle's cross beam, lighting the pit
            KitHangingLantern(m, new Vector3(-3.5f, -0.4f, 0f), new Vector3(-3.5f, 0.9f, 0f), PitLowMin, PitLowMax);
        }

        /// <summary>Trestle from the pit floor to the underside of the bridge: two posts, two cross beams, X braces.</summary>
        private static void PitTrestle(MiniModule m, float x)
        {
            Color32 col = Pick(PitWood);
            foreach (float z in new[] { -0.8f, 0.8f })
            {
                PitBox(m, x - 0.15f, PitY, z - 0.15f, x + 0.15f, 3.58f, z + 0.15f, col);
                PitSolid(m, "TrestlePost", x - 0.15f, PitY, z - 0.15f, x + 0.15f, 3.5f, z + 0.15f);
            }
            PitBox(m, x - 0.15f, 0.9f, -0.95f, x + 0.15f, 1.2f, 0.95f, col);
            PitBox(m, x - 0.15f, -2.6f, -0.95f, x + 0.15f, -2.3f, 0.95f, col);
            Color32 br = Pick(PitWoodOld);
            PitBeam(m, new Vector3(x, PitY + 0.2f, -0.8f), new Vector3(x, -2.45f, 0.8f), 0.06f, br);
            PitBeam(m, new Vector3(x, PitY + 0.2f, 0.8f), new Vector3(x, -2.45f, -0.8f), 0.06f, br);
            PitBeam(m, new Vector3(x, -2.3f, -0.8f), new Vector3(x, 0.9f, 0.8f), 0.06f, br);
            PitBeam(m, new Vector3(x, -2.3f, 0.8f), new Vector3(x, 0.9f, -0.8f), 0.06f, br);
        }

        // ------------------------------------------------------------------ stair from the hall floor to the deck

        private static void PitHallStair(MiniModule m)
        {
            for (int i = 1; i <= 20; i++)
            {
                float za = -13.625f + 0.25f * (i - 1), zb = za + 0.25f, top = 0.2f * i;
                Color32 col = Pick(PitWood);
                float lip = .022f+.009f*(i%3);
                PitBox(m, 2f, top - 0.1f, za-lip, 4f, top, zb, col);
                foreach(float x in new[]{2.1f,3.9f})
                    PitBox(m,x-.018f,top-.009f,za+.055f,x+.018f,top+.004f,za+.091f,C(63,55,47));
                PitBox(m, 2f, top - 0.2f, za, 4f, top - 0.1f, za + 0.04f, Shade(col, 0.8f));
                PitSolid(m, "HallStair", 2f, Mathf.Max(-0.2f, top - 0.6f), za, 4f, top, zb);
            }
            Color32 wood = Pick(PitWoodOld);
            foreach (float x in new[] { 2.1f, 3.9f })
            {
                PitBeam(m, new Vector3(x, .05f, -13.51f), new Vector3(x, 3.88f, -8.72f), .123f, wood);
                float post = x<3f ? 1.93f : 4.07f;
                for (int k=0;k<=4;k++)
                {
                    float z=-13.625f+k*1.25f;
                    if (miniRaidLook)
                    {
                        // Strap the outboard post to the tread, including the last post at the landing.
                        float y = k == 4 ? 3.94f : k+.145f;
                        float heel = k == 4 ? z-.055f : z+.025f;
                        FacedBlock(m.g,m.W((post+x)*.5f,y,heel),V3(.286f,.076f,.115f),
                            Quaternion.identity,Wrought,Forging,.006f);
                        if (k == 4)
                            RailTimber(m.g,m.W(post-.05f,y,z-.05f),m.W(post+.05f,4.1f,z+.05f),wood);
                    }
                    else PitBox(m,post-.066f,k+.22f,z-.066f,post+.066f,k+.33f,z+.066f,C(67,61,51));
                    if (!miniRaidLook) PitBox(m,post-.064f,k+.98f,z-.064f,post+.064f,k+1.04f,z+.064f,C(128,87,46));
                }
            }
            PitSlopeRail(m, false, 1.93f, -13.625f, -8.625f, 0.1f, 4.1f);
            PitSlopeRail(m, false, 4.07f, -13.625f, -8.625f, 0.1f, 4.1f);
        }

        // ------------------------------------------------------------------ winch / hoist frame, chains, cage

        private static void PitHoist(MiniModule m)
        {
            const float cx = 0.85f;
            Color32 wood = Pick(PitWood), old = Pick(PitWoodOld);
            // two posts on the north row, boom beams over the pit, cross beam at the tip
            foreach (float x in new[] { cx - 1.2f, cx + 1.2f })
            {
                PitBox(m, x - 0.17f, PitDeck, 7.43f, x + 0.17f, 9.95f, 7.77f, wood);
                PitBox(m, x - 0.13f, 9.55f, -0.15f, x + 0.13f, 9.85f, 7.6f, old);
                PitBeam(m, new Vector3(x, 6.8f, 7.6f), new Vector3(x, 9.55f, 4.4f), 0.1f, old);
                PitSolid(m, "HoistPost", x - 0.17f, PitDeck, 7.43f, x + 0.17f, 9.95f, 7.77f);
            }
            PitBox(m, cx - 1.33f, 9.5f, -0.15f, cx + 1.33f, 9.8f, 0.15f, wood);
            PitBox(m, cx - 1.2f, 3.64f, 7.45f, cx + 1.2f, 3.9f, 7.75f, old);
            PitBox(m, cx - 1.07f, 9.5f, 2.9f, cx + 1.07f, 9.8f, 3.1f, wood);
            // winch drum with axle and crank
            KitTubeW(m.g, m.W(cx - 1.03f, 8.4f, 7.6f), m.W(cx + 1.03f, 8.4f, 7.6f), 0.34f, 0.34f, 8, Pick(PitWood), true, true, Vector3.up);
            PitBeam(m, new Vector3(cx - 1.35f, 8.4f, 7.6f), new Vector3(cx + 1.75f, 8.4f, 7.6f), 0.05f, Shade(Iron, 1.1f));
            PitBeam(m, new Vector3(cx + 1.75f, 8.4f, 7.6f), new Vector3(cx + 1.75f, 9.0f, 7.6f), 0.04f, Shade(Iron, 1.1f));
            PitBeam(m, new Vector3(cx + 1.75f, 9.0f, 7.6f), new Vector3(cx + 1.75f, 9.0f, 7.95f), 0.04f, Shade(Iron, 1.1f));
            // pulley under the tip beam and the two chains
            KitTubeW(m.g, m.W(cx - 0.1f, 9.0f, 0f), m.W(cx + 0.1f, 9.0f, 0f), 0.4f, 0.4f, 8, Shade(Iron, 1.1f), true, true, Vector3.up);
            PitBeam(m, new Vector3(cx, 9.0f, 0f), new Vector3(cx, 9.5f, 0f), 0.04f, Shade(Iron, 1.1f));
            KitChain(m, new Vector3(cx, 8.75f, 7.3f), new Vector3(cx, 9.4f, 0f), 37);
            KitChain(m, new Vector3(cx, 9.0f, -0.4f), new Vector3(cx, 3.8f, -0.4f), 26);
            PitCage(m, cx, -0.4f, 1.0f, 3.2f);
            // spare hook hanging from the boom
            KitChain(m, new Vector3(cx + 0.6f, 9.5f, 3.0f), new Vector3(cx + 0.6f, 6.9f, 3.0f), 14);
            PitBeam(m, new Vector3(cx + 0.6f, 6.9f, 3.0f), new Vector3(cx + 0.6f, 6.6f, 3.0f), 0.06f, Shade(Iron, 1.1f));
        }

        private static void PitCage(MiniModule m, float cx, float cz, float yb, float yt)
        {
            Color32 iron = Shade(Iron, 1.15f);
            PitBox(m, cx - 0.55f, yb, cz - 0.55f, cx + 0.55f, yb + 0.08f, cz + 0.55f, iron);
            float[] o = { -0.5f, 0.5f };
            foreach (float sx in o)
                foreach (float sz in o)
                {
                    PitBeam(m, new Vector3(cx + sx, yb + 0.08f, cz + sz), new Vector3(cx + sx, yt, cz + sz), 0.035f, iron);
                    PitBeam(m, new Vector3(cx + sx, yt, cz + sz), new Vector3(cx, yt + 0.6f, cz), 0.03f, iron);
                }
            foreach (float h in new[] { yt - 0.03f, (yb + yt) * 0.5f })
            {
                PitBox(m, cx - 0.53f, h, cz - 0.53f, cx + 0.53f, h + 0.05f, cz - 0.47f, iron);
                PitBox(m, cx - 0.53f, h, cz + 0.47f, cx + 0.53f, h + 0.05f, cz + 0.53f, iron);
                PitBox(m, cx - 0.53f, h, cz - 0.47f, cx - 0.47f, h + 0.05f, cz + 0.47f, iron);
                PitBox(m, cx + 0.47f, h, cz - 0.47f, cx + 0.53f, h + 0.05f, cz + 0.47f, iron);
            }
            foreach (float s in new[] { -0.17f, 0.17f })
            {
                PitBeam(m, new Vector3(cx + s, yb + 0.08f, cz - 0.5f), new Vector3(cx + s, yt, cz - 0.5f), 0.018f, iron);
                PitBeam(m, new Vector3(cx + s, yb + 0.08f, cz + 0.5f), new Vector3(cx + s, yt, cz + 0.5f), 0.018f, iron);
                PitBeam(m, new Vector3(cx - 0.5f, yb + 0.08f, cz + s), new Vector3(cx - 0.5f, yt, cz + s), 0.018f, iron);
                if (s > 0f) PitBeam(m, new Vector3(cx + 0.5f, yb + 0.08f, cz + s), new Vector3(cx + 0.5f, yt - 0.7f, cz + s), 0.018f, iron);   // one bar bent away
            }
            PitBox(m, cx - 0.07f, yt + 0.55f, cz - 0.07f, cx + 0.07f, yt + 0.68f, cz + 0.07f, iron);
            KitBonePile(m, new Vector3(cx, yb + 0.08f, cz), 0.4f);
        }

        // ------------------------------------------------------------------ collapsed scaffold corner (south-east)

        private static void PitCollapse(MiniModule m)
        {
            Rubble(m.g, m.W(8.2f, 0f, -6.6f), 1.5f, 1.2f, 28, Ashlar);
            PitSolid(m, "CollapseHeap", 7.5f, 0f, -7.3f, 8.9f, 0.9f, -5.9f);
            for (int i = 0; i < 9; i++)
                Block(m.g, m.W(R(6.8f, 10.5f), R(0.08f, 0.5f), R(-9.8f, -3.9f)), new Vector3(R(1.4f, 2.8f), 0.09f, R(0.22f, 0.3f)), Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-20f, 20f)), Pick(PitWoodOld), 0f);
            Color32 w = Pick(PitWoodOld);
            PitBeam(m, new Vector3(9.8f, 0.1f, -5.0f), new Vector3(8.5f, 2.7f, -6.1f), 0.14f, w);          // leaning post
            PitBeam(m, new Vector3(5.6f, 0.15f, -8.2f), new Vector3(7.4f, 1.5f, -9.2f), 0.1f, w);          // fallen brace
            PitBeam(m, new Vector3(8.4f, 3.64f, -3.5f), new Vector3(8.4f, 1.3f, -4.0f), 0.08f, w);         // beam hanging from the east row's end
            PitBeam(m, new Vector3(5.0f, 3.64f, -8.4f), new Vector3(5.9f, 1.8f, -8.4f), 0.08f, w);         // beam hanging from the south row's end
            // post stubs of the lost bays
            PitBox(m, 8.26f, 0f, -4.34f, 8.54f, 1.6f, -4.06f, w);
            PitBox(m, 8.26f, 0f, -8.54f, 8.54f, 0.9f, -8.26f, w);
            Chips(m.g, m.W(5.5f, 0f, -9.5f), m.W(10f, 0f, -4f), 8, Ashlar);
        }

        // ------------------------------------------------------------------ furnishing: altar, crosses, stores, floor boards

        private static void PitCross(MiniModule m, float x, float z, bool candles)
        {
            Color32 w = Pick(PitWoodOld);
            PitBox(m, x - 0.35f, 0f, z - 0.35f, x + 0.35f, 0.25f, z + 0.35f, Pick(Trim), 0.03f);
            PitBox(m, x - 0.09f, 0.25f, z - 0.09f, x + 0.09f, 2.6f, z + 0.09f, w);
            PitBox(m, x - 0.55f, 1.8f, z - 0.07f, x + 0.55f, 1.97f, z + 0.07f, w);
            PitSolid(m, "Cross", x - 0.35f, 0f, z - 0.35f, x + 0.35f, 2.6f, z + 0.35f);
            if (candles) KitCandles(m, new Vector3(x + 0.9f, 0f, z), 0.25f, 5, PitHallMin, PitHallMax);
        }

        /// <summary>Boards of a ruined wooden floor lying on the paving (0.07..0.13 m high, visual only).</summary>
        private static void PitWoodPatch(MiniModule m, float cx, float cz, float w, float d, float yaw)
        {
            Quaternion q0 = Quaternion.Euler(0f, yaw, 0f);
            int n = Mathf.Max(2, Mathf.RoundToInt(w / 0.3f));
            for (int i = 0; i < n; i++)
            {
                if (R(0f, 1f) < 0.12f) continue;
                float len = d * R(0.55f, 1f);
                Vector3 off = q0 * new Vector3(-w * 0.5f + (i + 0.5f) * (w / n), 0f, R(-0.12f, 0.12f) * d);
                Block(m.g, m.W(cx + off.x, 0.1f + R(0f, 0.03f), cz + off.z), new Vector3(w / n - 0.03f, 0.06f, len), q0 * Quaternion.Euler(0f, R(-3f, 3f), 0f), Shade(Pick(PitWoodOld), R(0.9f, 1.1f)), 0f);
            }
        }

        private static void PitFurnish(MiniModule m)
        {
            // altar against the north wall with a wooden cross above it
            KitAltarTable(m, new Vector3(0f, 0f, 14.55f), 180f);
            Color32 w = Pick(PitWoodOld);
            PitBox(m, -0.1f, 1.6f, 15.2f, 0.1f, 4.5f, 15.45f, w);
            PitBox(m, -0.8f, 3.4f, 15.2f, 0.8f, 3.6f, 15.45f, w);
            KitCandles(m, new Vector3(-0.6f, 1.0f, 14.6f), 0.16f, 4, PitHallMin, PitHallMax);
            KitCandles(m, new Vector3(0.55f, 1.0f, 14.55f), 0.14f, 3, PitHallMin, PitHallMax);
            PitCross(m, -1.5f, -13.8f, true);

            // stores along the south wall, broken cart
            KitCart(m, new Vector3(-12.2f, 0f, -13.3f), 20f);
            KitBarrel(m, new Vector3(-6.1f, 0f, -14.7f));
            KitBarrel(m, new Vector3(-6.2f, 0f, -13.7f), 40f, true, false);
            KitCrate(m, new Vector3(-4.7f, 0f, -14.0f), 8f);
            KitCrate(m, new Vector3(-4.0f, 0f, -14.2f), -25f, 0.8f, true);
            KitSack(m, new Vector3(-5.2f, 0f, -12.8f), 30f);
            KitCrate(m, new Vector3(11.0f, 0f, 13.9f), 15f);
            KitBarrel(m, new Vector3(10.3f, 0f, 14.6f), 0f, false, true);

            // ruined wooden floor pieces
            PitWoodPatch(m, -12.8f, -2.2f, 2.6f, 1.8f, 15f);
            PitWoodPatch(m, 10.6f, -6.2f, 3.0f, 2.0f, -20f);
            PitWoodPatch(m, -4.0f, 10.5f, 3.0f, 1.8f, 5f);
            PitWoodPatch(m, 12.5f, 11.0f, 2.2f, 1.6f, 40f);

            // bones and rubble in the hall
            KitBonePile(m, new Vector3(-13.2f, 0f, 9.5f), 0.55f);
            KitBonePile(m, new Vector3(13.0f, 0f, -4.4f), 0.45f);
            float[,] heaps = { { -11.2f, -13.0f }, { 13.3f, 3.5f }, { 5.5f, 12.8f }, { -6.5f, -11.8f } };
            for (int i = 0; i < heaps.GetLength(0); i++)
                Rubble(m.g, m.W(heaps[i, 0], 0f, heaps[i, 1]), R(0.5f, 0.9f), R(0.2f, 0.3f), 11, Ashlar);
            Chips(m.g, m.W(-14f, 0f, -5f), m.W(-6.5f, 0f, 5f), 10, Floor);
            Chips(m.g, m.W(6.5f, 0f, 6.5f), m.W(14f, 0f, 14f), 10, Floor);
            Chips(m.g, m.W(-4f, 0f, -14f), m.W(4f, 0f, -7f), 8, Floor);
        }

        // ------------------------------------------------------------------ light

        /// <summary>Hanging lantern on an arm at the top of a short post on the deck.</summary>
        private static void PitLanternPost(MiniModule m, float px, float pz, float dx, float dz)
        {
            Color32 col = Pick(PitWoodOld);
            float top = PitDeck + 2.5f;
            PitBox(m, px - 0.09f, PitDeck, pz - 0.09f, px + 0.09f, top, pz + 0.09f, col);
            PitSolid(m, "LanternPost", px - 0.1f, PitDeck, pz - 0.1f, px + 0.1f, top, pz + 0.1f);
            float tx = px + dx * 0.75f, tz = pz + dz * 0.75f;
            PitBeam(m, new Vector3(px, top - 0.1f, pz), new Vector3(tx, top - 0.1f, tz), 0.05f, col);
            PitBeam(m, new Vector3(px, top - 0.9f, pz), new Vector3(px + dx * 0.5f, top - 0.15f, pz + dz * 0.5f), 0.04f, col);
            KitHangingLantern(m, new Vector3(tx, top - 0.85f, tz), new Vector3(tx, top - 0.15f, tz), PitUpMin, PitUpMax);
        }

        private static void PitLanterns(MiniModule m)
        {
            PitLanternPost(m, -8.3f, 8.3f, 1f, 0f);
            PitLanternPost(m, 8.3f, 8.3f, -1f, 0f);
            PitLanternPost(m, -8.3f, -8.3f, 1f, 0f);
            PitLanternPost(m, -8.3f, 0f, 0f, 1f);
            PitLanternPost(m, 8.3f, 3.0f, 0f, 1f);
            // lantern on the boom over the pit
            KitHangingLantern(m, new Vector3(0.05f, 8.65f, 3.0f), new Vector3(0.05f, 9.5f, 3.0f), PitUpMin, PitUpMax);
        }

        private static void PitLightAndPosts(MiniModule m)
        {
            // braziers on the hall floor
            KitBrazier(m, new Vector3(-14.3f, 0f, -13.5f), PitHallMin, PitHallMax);
            KitBrazier(m, new Vector3(14.3f, 0f, -13.5f), PitHallMin, PitHallMax);
            KitBrazier(m, new Vector3(-14.3f, 0f, 6f), PitHallMin, PitHallMax);
            KitBrazier(m, new Vector3(14.3f, 0f, 13.5f), PitHallMin, PitHallMax);
            KitBrazier(m, new Vector3(0f, 0f, -14.4f), PitHallMin, PitHallMax);
            // ground lamps on small plinths outside each pillar
            foreach (float x in new[] { -12.3f, 12.3f })
                foreach (float z in new[] { -10.5f, 0f, 10.5f })
                {
                    PitBox(m, x - 0.25f, 0f, z - 0.25f, x + 0.25f, 0.3f, z + 0.25f, Pick(Trim), 0.02f);
                    PitSolid(m, "LampPlinth", x - 0.25f, 0f, z - 0.25f, x + 0.25f, 0.3f, z + 0.25f);
                    KitOilLamp(m, new Vector3(x, 0.3f, z), PitHallMin, PitHallMax);
                }
            // moonlight through the roof hole: one lamp for the pit, one for the hall and scaffold
            Vector3 moon = new Vector3(0.24f, 1.29f, 1.61f);
            m.Lamp(new Vector3(0f, 11.2f, 0f), new Vector3(0.35f, 1.0f, 1.45f), 0.10f, 0f, PitLowMin, PitLowMax);
            m.Lamp(new Vector3(0f, 11.2f, 0f), moon, 0.2f, 0f, new Vector3(-9f, -0.5f, -9f), new Vector3(9f, 12.2f, 9f));
            m.Shaft(new Vector3(0f, 3.0f, 0f), new Vector3(2.8f, 9.5f, 2.8f), Vector2.zero, 0.16f);

            // monsters on the y = 0 floor, well clear of the rim and the landings
            m.Post(new Vector3(-12.8f, 0f, 3.6f), 90f, "WestHall");
            m.Post(new Vector3(11.8f, 0f, -3.7f), 270f, "EastHall");
            m.Post(new Vector3(2.5f, 0f, 12.6f), 180f, "NorthHall");
            m.Chest(new Vector3(14.3f, 0f, 0f));
        }

        // ------------------------------------------------------------------ detail pass

        /// <summary>Wear on a stretch of perimeter wall (side 0 S, 1 E, 2 N, 3 W; u along the wall, w wide).</summary>
        private static void PitWear(MiniModule m, int side, float u, float w, bool bricks, bool damp)
        {
            Vector3 n = SideOut(side), a = SideAlong(side), inn = -n;
            Vector3 foot = n * WallInner + a * u;
            foot.y = 0f;
            DetWallCracks(m, foot + Vector3.up * 1.0f, inn, w, 7f, 3);
            if (bricks) DetMissingBricks(m, foot, inn, w, 4f, 2);
            DetSaltStain(m, foot + Vector3.up * 2.5f, inn, w * 0.5f, 6f);
            if (damp) DetMossWall(m, foot, inn, w, 1.8f);
        }

        private static void PitDetails(MiniModule m)
        {
            // ---- extra light: wall torches, camp fire, pit candles, a lantern over the stair top
            KitWallTorch(m, new Vector3(-15.5f, 2.4f, -1.8f), 270f, PitHallMin, PitHallMax);
            KitWallTorch(m, new Vector3(15.5f, 2.4f, 3.0f), 90f, PitHallMin, PitHallMax);
            KitWallTorch(m, new Vector3(5.4f, 2.4f, -15.5f), 180f, PitHallMin, PitHallMax);
            KitWallTorch(m, new Vector3(5.5f, 2.4f, 15.5f), 0f, PitHallMin, PitHallMax);
            m.Lamp(new Vector3(12.4f, 0.7f, -13f), KitFireTint * 0.7f, 0.6f, 3.1f, PitHallMin, PitHallMax);   // the dead camp's fire
            KitCandles(m, new Vector3(2.4f, PitY, -5.0f), 0.2f, 5, PitLowMin, PitLowMax);
            KitCandles(m, new Vector3(-5.0f, -4.2f, 5.2f), 0.18f, 4, PitLowMin, PitLowMax);
            KitOilLamp(m, new Vector3(4.9f, PitY, 2.4f), PitLowMin, PitLowMax);
            PitLanternPost(m, 4.5f, -8.3f, -1f, 0f);

            // ---- hall walls
            PitWear(m, 0, 0f, 6f, true, true);
            PitWear(m, 0, -8f, 5f, true, false);
            PitWear(m, 0, 8f, 5f, true, true);
            PitWear(m, 3, 0f, 6f, true, false);
            PitWear(m, 3, 8f, 6f, true, true);
            PitWear(m, 1, 0f, 6f, false, true);
            PitWear(m, 1, -12f, 4.5f, true, false);
            PitWear(m, 2, 0f, 6f, false, false);
            // focal wall behind the altar
            DetFrieze(m, new Vector3(0f, 0f, 15.5f), Vector3.back, 6.5f, 6.0f);
            DetCarvedRunes(m, new Vector3(0f, 4.45f, 15.5f), Vector3.back, 2.4f, 1.4f);
            DetEmptySconce(m, new Vector3(-15.5f, 2.4f, 2.0f), Vector3.right);
            DetEmptySconce(m, new Vector3(15.5f, 2.4f, -3.0f), Vector3.left);
            DetEmptySconce(m, new Vector3(-10.8f, 2.4f, -15.5f), Vector3.forward);
            DetWebStrands(m, new Vector3(-15.5f, 11.97f, -12f), Vector3.right, Vector3.down, 1.6f);
            DetWebStrands(m, new Vector3(15.5f, 11.97f, 11f), Vector3.left, Vector3.down, 1.6f);
            DetWebStrands(m, new Vector3(12f, 11.97f, 15.5f), Vector3.back, Vector3.down, 1.6f);
            DetWebStrands(m, new Vector3(-12f, 11.97f, -15.5f), Vector3.forward, Vector3.down, 1.6f);

            // ---- hall floor
            DetWallBaseDebris(m, new Vector3(-12.4f, 0f, -15.5f), Vector3.forward, 4f);
            DetWallBaseDebris(m, new Vector3(12.2f, 0f, -15.5f), Vector3.forward, 3f);
            DetWallBaseDebris(m, new Vector3(-15.5f, 0f, 0f), Vector3.right, 4f);
            DetWallBaseDebris(m, new Vector3(-15.5f, 0f, 8f), Vector3.right, 4f);
            DetWallBaseDebris(m, new Vector3(15.5f, 0f, -12f), Vector3.left, 4f);
            DetFloorDebris(m, new Vector3(-14.5f, 0f, -5f), new Vector3(-11.5f, 0f, 1.5f), 1.2f);
            DetFloorDebris(m, new Vector3(12f, 0f, -11.8f), new Vector3(14.8f, 0f, -9.6f), 1f);
            DetFloorDebris(m, new Vector3(4f, 0f, 8.5f), new Vector3(8f, 0f, 11.5f), 1f);
            DetFloorDebris(m, new Vector3(-14f, 0f, 8f), new Vector3(-9f, 0f, 13f), 1f);
            DetIronGrate(m, new Vector3(-2.5f, 0f, -11f), 0.8f, 1.2f);
            DetIronGrate(m, new Vector3(7.5f, 0f, 11.5f), 0.8f, 1.2f);
            DetMossFloor(m, new Vector3(-14.4f, 0f, -12.0f), 1.1f);
            DetMossFloor(m, new Vector3(13.8f, 0f, 11.0f), 1.0f);

            // ---- pit walls and floor
            DetWallCracks(m, new Vector3(-2f, PitY + 0.8f, -PitR), Vector3.forward, 5f, 4.5f, 3);
            DetWallCracks(m, new Vector3(PitR, PitY + 0.8f, -1f), Vector3.left, 6f, 4.5f, 3);
            DetWallCracks(m, new Vector3(3.5f, PitY + 0.8f, PitR), Vector3.back, 4f, 4.5f, 2);
            DetWallCracks(m, new Vector3(-PitR, PitY + 0.4f, -2.5f), Vector3.right, 5f, 3.5f, 2);
            DetMissingBricks(m, new Vector3(4.2f, PitY, -PitR), Vector3.forward, 2.5f, 3f, 2);
            DetMissingBricks(m, new Vector3(PitR, PitY, 2.5f), Vector3.left, 3f, 3f, 2);
            DetMossWall(m, new Vector3(-2f, PitY, -PitR), Vector3.forward, 5f, 2.5f);
            DetMossWall(m, new Vector3(PitR, PitY, 2f), Vector3.left, 5f, 2.5f);
            DetMossWall(m, new Vector3(3.5f, PitY, PitR), Vector3.back, 3f, 2.5f);
            DetMossWall(m, new Vector3(-PitR, PitY, -3f), Vector3.right, 4f, 2.2f);
            DetSaltStain(m, new Vector3(4.5f, PitY + 1f, -PitR), Vector3.forward, 3f, 4.5f);
            DetSaltStain(m, new Vector3(PitR, PitY + 1f, -3.5f), Vector3.left, 3f, 4.5f);
            DetFloorDebris(m, new Vector3(-5.5f, PitY, -5.5f), new Vector3(5.5f, PitY, -1.5f), 1.5f);
            DetPuddle(m, new Vector3(-2.4f, PitY, 1.6f), 1.8f, 1.4f);
            DetPuddle(m, new Vector3(4.2f, PitY, -0.6f), 1.4f, 1.0f);
            DetPuddle(m, new Vector3(-3.2f, PitY, -2.4f), 1.2f, 0.9f);
            DetMossFloor(m, new Vector3(-4.4f, PitY, -3.0f), 1.2f);
            DetMossFloor(m, new Vector3(4.6f, PitY, 5.0f), 1.0f);
            DetWallBaseDebris(m, new Vector3(-2f, PitY, -PitR), Vector3.forward, 3f);
            DetWallBaseDebris(m, new Vector3(PitR, PitY, 3f), Vector3.left, 3f);

            // ---- under the roof hole and old vault: roots and dripstone
            DetRoots(m, new Vector3(-2f, 11.97f, 4.2f), 4f, 3);
            DetRoots(m, new Vector3(2f, 11.97f, -4.2f), 3f, 2);
            DetStalactites(m, new Vector3(-6f, 11.97f, -6f), 2f, 5);
            DetStalactites(m, new Vector3(7f, 11.97f, 5f), 2f, 4);
            DetStalactites(m, new Vector3(-6f, 11.97f, 8f), 1.8f, 4);

            // ---- story: a dead adventurer under the broken bridge (wall 0.4 m behind), a dead camp, two rat nests
            DetDeadAdventurer(m, new Vector3(0.9f, PitY, -PitR + 0.4f), 0f, false);
            DetDeadCamp(m, new Vector3(12.4f, 0f, -13.0f), 0f);
            DetRatNest(m, new Vector3(-14.7f, 0f, -5.4f));
            DetRatNest(m, new Vector3(5.0f, PitY, -5.0f));
        }
    }
}
