using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // Torture module: four torture rooms either side of a deep chasm, a covered bridge across it, a gallery with cells.
        // (reference FourRooms: SM_Bridge_04, SM_Barrel_Ceiling_01, SM_Arch_8m_06/10, SM_Gibbet_Cage/_Open/_Wall_Mount,
        //  SM_Decor_Chains_A/B, SM_Handcuff, SM_Ladder_02; the layout, stairs and furniture are our own.)
        //
        // Plan (local metres, centre 0,0; +X east, +Z north):
        //  - CHASM x[-4,4] over the whole z range, floor y = -6 (player only). Rim ledges x[-6.5,-4] and x[4,6.5] at y = 0.
        //    Down-stair along the west chasm wall: landing x[-4,-2.4] z[-15.5,-13.875], 29 steps north (rise 0.2, tread 0.25,
        //    edges at z = -13.875 + 0.25 i), foot at z = -6.625 on the chasm floor.
        //  - BRIDGE at y = 0, x[-4,4] z[6.5,9.5] on two piers, parapets with gaps (the north one fallen at x[0.8,2.9]),
        //    covered by a barrel vault strip (springs at 5.5, crown 7.0) on four rim columns. The y = 0 route: west door
        //    (-15.5,8) -> NW room lane z 8 -> arch -> bridge -> arch -> NE room -> north door (8,15.5).
        //  - Four rooms (y = 0, walls x +-[6.5,7] with arches toward the chasm, partition z[-0.25,0.25] with a doorway):
        //    NW x[-15.5,-7] z[0.25,15.5], NE x[7,15.5] z[0.25,15.5] (both vault spring 3.2, crown 4.6),
        //    SW x[-15.5,-7] z[-15.5,-2.3] (vault spring 2.6, crown 3.6, gallery above), SE x[7,15.5] z[-15.5,-0.25]
        //    (vault fallen in at z[-12.5,-7]).
        //  - Stair bay z[-2,-0.25] x[-15.5,-7] beside the SW room: 19 steps west (tread 0.25, edges at x = -7.375 - 0.25 i)
        //    from y = 0 up to the gallery.
        //  - GALLERY y = +4 over the SW room x[-15.5,-6.5] z[-15.5,-2] (+ x[-15.5,-12.125] z[-2,-0.25]), rail toward the
        //    chasm, two cells x[-15.5,-11.5] at z[-15.5,-10.2] and z[-9.8,-4.7] (ceiling 8).
        //  - Collapsed west socket z-8: shell rubble in the SW room (kept clear).
        //  - Doorways S x-8, S x+8 and N x-8 kept free of furniture (owner, 2 Dec 2026: no dead-end rooms).
        // ===================================================================================================================
        private const float TorDeep = -6f, TorLip = 4f, TorFace = 6.5f, TorBack = 7f, TorGal = 4f, TorRoof = 5f;

        /// <summary>Torture module: chasm hall with covered bridge, four torture rooms and a cell gallery.</summary>
        private static void MM_Torture(MiniModule m)
        {
            m.wallHeight = 10f;
            m.ruin = 0.5f;
            m.plinth = false;       // the wall foot spans the chasm
            m.footRubble = false;

            MiniCeiling(m, -15.5f, -15.5f, 15.5f, 15.5f, 10f, 2.2f);
            TorFloors(m);
            TorChasm(m);
            TorBridge(m);
            TorRims(m);

            TorPartition(m, -1f);
            TorPartition(m, 1f);
            TorRoomNW(m);
            TorRoomNE(m);
            TorRoomSW(m);
            TorRoomSE(m);
            TorStairBay(m);
            TorGallery(m);
            TorCells(m);
            TorChasmBottom(m);

            m.Post(V3(12.4f, 0f, 9.0f), 270f, "Gaoler");
            m.Post(V3(-11.0f, 0f, -8.5f), 90f, "Torturer");
            m.Chest(V3(-14.0f, 0f, 2.8f));
            TorDetails(m);
        }

        // ------------------------------------------------------------------ helpers

        private static Color32 TorIron() { return Shade(Iron, 1.15f); }

        // In the raid the wall is flat with world-projected masonry. Cut its edge
        // along the very same eight chords as Reveal, including the untrimmed side.
        private static void TorSkin(Geo g, Vector3 o, Vector3 u, Vector3 n, float w, float h,
            float tw, float th, Arch[] arches)
        {
            void Courses() => Skin(g, o, u, Vector3.up, n, w, h, tw, th, Ashlar, arches);
            if (!miniRaidLook || mDry || arches == null) { Courses(); return; }
            MDryRun(Courses); // keep the furnishing and lighting random stream unchanged
            Vector3 Top(float x) => o + u * x + Vector3.up * h;
            void Panel(float left, float right)
            {
                if (right > left) g.Quad(o + u * left, o + u * right, Top(right), Top(left), n, Ashlar[0]);
            }
            float cursor = 0f;
            foreach (Arch a in arches)
            {
                Panel(cursor, a.uc - a.hw);
                for (int i = 0; i < 8; ++i)
                {
                    float t0 = Mathf.PI * i / 8, t1 = Mathf.PI * (i + 1) / 8;
                    float x0 = a.uc + a.hw * Mathf.Cos(t0), x1 = a.uc + a.hw * Mathf.Cos(t1);
                    Vector3 p0 = o + u * x0 + Vector3.up * (a.spring + a.hw * Mathf.Sin(t0));
                    Vector3 p1 = o + u * x1 + Vector3.up * (a.spring + a.hw * Mathf.Sin(t1));
                    g.Quad(p0, p1, Top(x1), Top(x0), n, Ashlar[0]);
                }
                cursor = a.uc + a.hw;
            }
            Panel(cursor, w);
        }

        /// <summary>Dressed wall at constant x over z0..z1, y0..y1, facing x direction <paramref name="nx"/> (+1 / -1). Arch uc is relative to z0, spring to y0.</summary>
        private static void TorWallX(MiniModule m, float x, float z0, float z1, float y0, float y1, float nx, Arch[] arches = null, float tw = 1.1f, float th = 0.55f)
        {
            if (z1 - z0 < 0.05f || y1 - y0 < 0.05f) return;
            TorSkin(m.g, m.W(x, y0, z0), Vector3.forward, new Vector3(nx, 0f, 0f), z1 - z0, y1 - y0, tw, th, arches);
        }

        /// <summary>Dressed wall at constant z over x0..x1, y0..y1, facing z direction <paramref name="nz"/>. Arch uc is relative to x0.</summary>
        private static void TorWallZ(MiniModule m, float z, float x0, float x1, float y0, float y1, float nz, Arch[] arches = null, float tw = 1.1f, float th = 0.55f)
        {
            if (x1 - x0 < 0.05f || y1 - y0 < 0.05f) return;
            TorSkin(m.g, m.W(x0, y0, z), Vector3.right, new Vector3(0f, 0f, nz), x1 - x0, y1 - y0, tw, th, arches);
        }

        /// <summary>Collider of a wall with arched openings. The wall runs along t0..t1 (z when alongZ, else x) and has thickness c0..c1 across.</summary>
        private static void TorWallCol(MiniModule m, string nm, bool alongZ, float c0, float c1, float t0, float t1, float h, Arch[] arches)
        {
            Vector3 A(float c, float y, float t) { return alongZ ? V3(c, y, t) : V3(t, y, c); }
            float cur = t0;
            if (arches != null)
                foreach (Arch ar in arches)
                {
                    float a0 = t0 + ar.uc - ar.hw, a1 = t0 + ar.uc + ar.hw;
                    if (a0 - cur > 0.01f) m.Solid(nm, A(c0, 0f, cur), A(c1, h, a0));
                    if (h > ar.spring + ar.hw) m.Solid(nm + "Lintel", A(c0, ar.spring + ar.hw, a0), A(c1, h, a1));
                    cur = a1;
                }
            if (t1 - cur > 0.01f) m.Solid(nm, A(c0, 0f, cur), A(c1, h, t1));
        }

        private static void TorRing(MiniModule m, Vector3 o, Vector3 u, Vector3 n, Arch a)
        {
            Ring(m.g, o, u, Vector3.up, n, a, Trim, 0.3f, 0.06f, 8);
        }

        /// <summary>Front wall of a room (toward the chasm): outer face toward the chasm to hOut, inner face to hIn, arches cut through.</summary>
        private static void TorFront(MiniModule m, float s, float z0, float z1, float hOut, float hIn, Arch[] arches, bool[] rings)
        {
            float xo = s * TorFace, xi = s * TorBack;
            TorWallX(m, xo, z0, z1, 0f, hOut, -s, arches);
            TorWallX(m, xi, z0, z1, 0f, hIn, s, arches);
            Vector3 o = m.W(xo, 0f, z0), n = new Vector3(-s, 0f, 0f);
            for (int i = 0; i < arches.Length; i++)
            {
                if (rings != null && rings[i]) TorRing(m, o, Vector3.forward, n, arches[i]);
                Reveal(m.g, o, Vector3.forward, Vector3.up, n, arches[i], 0.5f, Trim, true, 8);
            }
            TorWallCol(m, "TorFront", true, Mathf.Min(xo, xi), Mathf.Max(xo, xi), z0, z1, hOut, arches);
        }

        /// <summary>Partition wall between the north and south rooms of one side (x[-15.5,-7] or x[7,15.5], z +-0.25), doorway at x = door.</summary>
        private static void TorPartition(MiniModule m, float s)
        {
            float x0 = s < 0f ? -15.5f : 7f, x1 = x0 + 8.5f;
            float door = s < 0f ? -14f : 11.5f;
            var ar = new[] { new Arch(door - x0, 1f, 1.5f) };
            TorWallZ(m, 0.25f, x0, x1, 0f, TorRoof, 1f, ar);
            TorWallZ(m, -0.25f, x0, x1, 0f, TorRoof, -1f, ar);
            TorRing(m, m.W(x0, 0f, 0.25f), Vector3.right, Vector3.forward, ar[0]);
            TorRing(m, m.W(x0, 0f, -0.25f), Vector3.right, Vector3.back, ar[0]);
            Reveal(m.g, m.W(x0, 0f, 0.25f), Vector3.right, Vector3.up, Vector3.forward, ar[0], 0.5f, Trim, true, 8);
            TorWallCol(m, "TorPartition", false, -0.25f, 0.25f, x0, x1, TorRoof, ar);
        }

        /// <summary>Hole end above a fallen-in stretch of vault (closes the masonry above the curve), facing along z.</summary>
        private static void TorHoleEnd(MiniModule m, float x0, float span, float z, float springY, float rise, float topY, float faceZ)
        {
            const int n = 8;
            float half = span * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float t0 = Mathf.PI * i / n, t1 = Mathf.PI * (i + 1) / n;
                float s0 = half - half * Mathf.Cos(t0), s1 = half - half * Mathf.Cos(t1);
                float y0 = springY + rise * Mathf.Sin(t0), y1 = springY + rise * Mathf.Sin(t1);
                m.g.Quad(m.W(x0 + s0, y0, z), m.W(x0 + s1, y1, z), m.W(x0 + s1, topY, z), m.W(x0 + s0, topY, z), new Vector3(0f, 0f, faceZ), Shade(Pick(Ashlar), 0.85f));
            }
        }

        /// <summary>A parapet run (local rectangle, the long side is the run) in pieces, with gaps and low broken stretches.</summary>
        private static void TorParapet(MiniModule m, float x0, float z0, float x1, float z1, float y)
        {
            bool alongX = (x1 - x0) >= (z1 - z0);
            float a = alongX ? x0 : z0, b = alongX ? x1 : z1;
            while (a < b - 0.05f)
            {
                float a1 = Mathf.Min(b, a + R(1.0f, 1.8f));
                float roll = (float)rng.NextDouble();
                if (roll < 0.2f) { a = a1 + R(0.5f, 0.9f); continue; }
                float h = roll < 0.45f ? R(0.3f, 0.6f) : 0.9f;
                Vector3 mn = alongX ? V3(a, y, z0) : V3(x0, y, a), mx = alongX ? V3(a1, y + h, z1) : V3(x1, y + h, a1);
                Box(m.g, m.W(mn), m.W(mx), Pick(Trim), 0.02f);
                if (h > 0.8f) m.Solid("TorParapet", mn, mx);
                a = a1 + 0.02f;
            }
        }

        /// <summary>Stone balustrade between two local points on a floor at y (posts, top and middle rail, collider).</summary>
        private static void TorRail(MiniModule m, float x0, float z0, float x1, float z1, float y)
        {
            Vector3 a = V3(x0, y, z0), b = V3(x1, y, z1);
            float len = Vector3.Distance(a, b);
            if (len < 0.2f) return;
            Vector3 d = (b - a) / len;
            int posts = Mathf.Max(2, Mathf.CeilToInt(len / 1.1f) + 1);
            for (int i = 0; i < posts; i++)
            {
                Vector3 p = a + d * (len * i / (posts - 1));
                Color32 pier = Pick(Trim);
                Limb(m.g, m.W(p), m.W(p + V3(0f, 0.95f, 0f)), .045f, .04f, pier, 0f);
                if (miniRaidLook)
                {
                    FacedBlock(m.g,m.W(p)+Vector3.up*.085f,V3(.166f,.17f,.166f),Quaternion.identity,CutTint(pier),GateRose,.01f);
                    FacedBlock(m.g,m.W(p)+Vector3.up*.845f,V3(.15f,.105f,.15f),Quaternion.identity,CutTint(pier),Beads,.01f);
                }
            }
            var cap = Pick(Trim);
            if (miniRaidLook) Coping(m.g,m.W(a)+Vector3.up*.95f,m.W(b)+Vector3.up*.95f,.133f,.11f,cap);
            else Limb(m.g, m.W(a + V3(0f, 0.95f, 0f)), m.W(b + V3(0f, 0.95f, 0f)), .055f, .055f, cap, 0f);
            Limb(m.g, m.W(a + V3(0f, 0.45f, 0f)), m.W(b + V3(0f, 0.45f, 0f)), 0.03f, 0.03f, Pick(Trim), 0f);
            Vector3 mn = Vector3.Min(a, b) - V3(0.1f, 0f, 0.1f), mx = Vector3.Max(a, b) + V3(0.1f, 1.0f, 0.1f);
            m.Solid("TorRail", mn, mx);
        }

        // ------------------------------------------------------------------ floors, chasm, bridge, rims

        private static void TorFloors(MiniModule m)
        {
            MiniFloor(m, -15.5f, -15.5f, -TorLip, 15.5f, 0f, Floor, 0.22f);
            MiniBeddedFloor(m, TorLip, -15.5f, 15.5f, 15.5f, 0f, Floor, 0.22f, includeFooting: false);
            MiniFloor(m, -TorLip, -15.5f, 4f, 15.5f, TorDeep, Floor, 0.5f, 1.3f);
        }

        private static void TorChasm(MiniModule m)
        {
            // walls of the chasm, floor to rim
            TorWallX(m, -TorLip, -15.5f, 15.5f, TorDeep, 0f, 1f, null, 1.6f, 0.8f);
            TorWallX(m, TorLip, -15.5f, 15.5f, TorDeep, 0f, -1f, null, 1.6f, 0.8f);
            TorWallZ(m, -15.5f, -TorLip, TorLip, TorDeep, 0f, 1f, null, 1.6f, 0.8f);
            TorWallZ(m, 15.5f, -TorLip, TorLip, TorDeep, 0f, -1f, null, 1.6f, 0.8f);
            m.Solid("TorChasmW", V3(-4.6f, TorDeep - 0.4f, -15.5f), V3(-TorLip, -0.4f, 15.5f));
            m.Solid("TorChasmE", V3(TorLip, TorDeep - 0.4f, -15.5f), V3(4.6f, -0.4f, 15.5f));
            m.Solid("TorChasmS", V3(-TorLip, TorDeep - 0.4f, -15.5f), V3(TorLip, -0.4f, -15.0f));
            m.Solid("TorChasmN", V3(-TorLip, TorDeep - 0.4f, 15.0f), V3(TorLip, -0.4f, 15.5f));

            // down-stair: landing at the south end, then 29 steps north along the west wall
            const float zs = -13.875f;
            MiniFloor(m, -TorLip, -15.5f, -2.4f, zs, 0f, Floor, 0.2f, 1f, false);
            Box(m.g, m.W(-TorLip, -5.9f, -15.5f), m.W(-2.4f, -0.02f, zs), Pick(Ashlar), 0.03f);
            m.Solid("TorLanding", V3(-TorLip, TorDeep, -15.5f), V3(-2.4f, 0f, zs));
            Box(m.g, m.W(-2.6f, 0f, -15.5f), m.W(-2.4f, 0.9f, zs), Pick(Trim), 0.02f);
            m.Solid("TorLandingRail", V3(-2.6f, 0f, -15.5f), V3(-2.4f, 1.0f, zs));
            for (int i = 1; i <= 29; i++)
            {
                float z0 = zs + 0.25f * (i - 1), z1 = z0 + 0.25f, top = -0.2f * i;
                MasonStep(m.g, m.W(-TorLip, TorDeep, z0), m.W(-2.4f, top, z1), Pick(i % 2 == 0 ? Trim : Ashlar), 0.012f);
                m.Solid("TorChasmStep", V3(-TorLip, TorDeep, z0), V3(-2.4f, top, z1));
                Box(m.g, m.W(-2.6f, top, z0), m.W(-2.4f, top + 0.9f, z1), Pick(Trim), 0f);
                if (i % 3 == 1)
                    m.Solid("TorChasmStepRail", V3(-2.6f, top - 0.6f, z0), V3(-2.4f, top + 1.0f, z0 + 0.75f));
            }
        }

        private static void TorBridge(MiniModule m)
        {
            Vector3 hMin = V3(-6.6f, -6.5f, -15.5f), hMax = V3(6.6f, 10f, 15.5f);
            // deck: four slabs with paving on top
            for (int i = 0; i < 4; i++)
            {
                float x0 = -4f + i * 2f;
                Box(m.g, m.W(x0 + 0.02f, -0.55f, 6.5f), m.W(x0 + 1.98f, -0.02f, 9.5f), Pick(Ashlar), 0.03f);
            }
            MiniFloor(m, -4f, 6.5f, 4f, 9.5f, 0f, Floor, 0.3f, 1f, false);
            m.Solid("TorBridge", V3(-4f, -0.55f, 6.5f), V3(4f, 0f, 9.5f));

            // two piers down to the chasm floor
            foreach (float cx in new[] { -2f, 2f })
            {
                int courses = 6;
                float ch = (-0.57f - TorDeep) / courses;
                for (int c = 0; c < courses; c++)
                {
                    float y0 = TorDeep + c * ch, y1 = y0 + ch;
                    bool cap = c == courses - 1;
                    float gr = cap ? 0.06f : 0f;
                    Box(m.g, m.W(cx - 0.6f - gr + R(-0.02f, 0.02f), y0, 6.95f - gr), m.W(cx + 0.6f + gr + R(-0.02f, 0.02f), y1, 9.05f + gr), cap ? Pick(Trim) : Pick(Ashlar), 0.025f);
                }
                m.Solid("TorPier", V3(cx - 0.6f, TorDeep, 6.95f), V3(cx + 0.6f, -0.57f, 9.05f));
            }

            // parapets: south side with gaps, north side with a fallen section
            TorParapet(m, -4f, 6.5f, 4f, 6.8f, 0f);
            TorParapet(m, -4f, 9.2f, 0.8f, 9.5f, 0f);
            TorParapet(m, 2.9f, 9.2f, 4f, 9.5f, 0f);
            Block(m.g, m.W(1.5f, 0.17f, 9.33f), V3(0.9f, 0.34f, 0.3f), Quaternion.Euler(0f, 12f, 4f), Pick(Trim), 0.02f);
            Block(m.g, m.W(2.5f, 0.12f, 9.35f), V3(0.5f, 0.24f, 0.28f), Quaternion.Euler(3f, -20f, 0f), Pick(Trim), 0.02f);
            Chips(m.g, m.W(0.8f, 0f, 9.2f), m.W(2.9f, 0f, 9.5f), 4, Trim);
            Rubble(m.g, m.W(1.9f, TorDeep, 10.6f), 1.3f, 0.8f, 16, Ashlar);
            m.Solid("TorFallenHeap", V3(0.9f, TorDeep, 9.6f), V3(2.9f, TorDeep + 0.7f, 11.6f));

            // covered strip: four rim columns, two beams, a barrel vault over the bridge
            foreach (float sx in new[] { -1f, 1f })
                foreach (float cz in new[] { 6.05f, 9.95f })
                {
                    float xa = sx < 0f ? -4.6f : TorLip, xb = xa + 0.6f;
                    Box(m.g, m.W(xa - 0.04f, 0f, cz - 0.34f), m.W(xb + 0.04f, 0.3f, cz + 0.34f), Pick(Trim), 0.03f);
                    Box(m.g, m.W(xa, 0.3f, cz - 0.3f), m.W(xb, 5.1f, cz + 0.3f), Pick(Ashlar), 0.03f);
                    m.Solid("TorBridgeColumn", V3(xa - 0.04f, 0f, cz - 0.34f), V3(xb + 0.04f, 5.2f, cz + 0.34f));
                }
            foreach (float cz in new[] { 6.05f, 9.95f })
                Box(m.g, m.W(-4.64f, 5.1f, cz - 0.34f), m.W(4.64f, 5.5f, cz + 0.34f), Pick(Trim), 0.03f);
            Vault(m.g, m.W(-4.6f, 5.5f, 6f), Vector3.right, 9.2f, Vector3.forward, 4f, 1.5f, 8, Web, Trim, new[] { 2.3f, 4.6f, 6.9f });

            // Iron collars anchor hanging chains outside the walking width.
            foreach (float side in new[]{-1f,1f})
                foreach(float z in new[]{6.05f,9.95f})
                {
                    var c=V3(side*4.3f,0,z);
                    foreach(float y in new[]{.38f,3.54f,4.88f})
                        Box(m.g,m.W(c+V3(-.328f,y,-.328f)),m.W(c+V3(.328f,y+.14f,.328f)),KitIronDark,.013f);
                    MiniOwnRandom(842,()=>KitChain(m,c+V3(-side*.299f,3.6f,0),V3(side*2.71f,5.13f,z),12));
                }
            // light: a chandelier and two lanterns under the vault
            KitChandelier(m, V3(0f, 3.9f, 8f), 0.7f, 6, V3(0f, 6.98f, 8f), hMin, hMax);
            KitHangingLantern(m, V3(-2.8f, 4.3f, 8f), V3(-2.8f, 6.98f, 8f), hMin, hMax);
            KitHangingLantern(m, V3(2.8f, 4.3f, 8f), V3(2.8f, 6.98f, 8f), hMin, hMax);
            KitWallTorch(m, V3(0f, 5.2f, 15.5f), 0f, hMin, hMax);
            KitWallTorch(m, V3(0f, 5.2f, -15.5f), 180f, hMin, hMax);
        }

        private static void TorRims(MiniModule m)
        {
            // parapets along both rims, open at the bridge and at the stair landing
            TorParapet(m, -4.3f, -13.6f, -TorLip, 5.5f, 0f);
            TorParapet(m, -4.3f, 10.5f, -TorLip, 15.3f, 0f);
            TorParapet(m, TorLip, -15.3f, 4.3f, 5.5f, 0f);
            TorParapet(m, TorLip, 10.5f, 4.3f, 15.3f, 0f);
            // gibbet cages hanging over the chasm on arms from the front walls
            TorGibbet(m, -1f, 10.7f, 4.4f, 3.4f, false);
            TorGibbet(m, -1f, -7.7f, 3.7f, 3.4f, true);
            TorGibbet(m, 1f, 5.3f, 4.4f, 3.4f, false);
            TorGibbet(m, 1f, -5.5f, 4.4f, 3.4f, false);
        }

        // ------------------------------------------------------------------ gibbet cage and torture furniture

        /// <summary>Hexagonal iron gibbet cage around the local origin of <paramref name="x"/> (1.9 m tall). <paramref name="open"/>: one bar side missing.</summary>
        private static void TorCage(KitXf x, bool open)
        {
            Color32 iron = TorIron();
            float[] ys = { -0.95f, -0.25f, 0.5f, 0.95f };
            float[] rs = { 0.34f, 0.40f, 0.36f, 0.08f };
            Vector3 Pt(int k, int i)
            {
                float a = i * Mathf.PI / 3f;
                return new Vector3(Mathf.Cos(a) * rs[k], ys[k], Mathf.Sin(a) * rs[k]);
            }
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < 6; i++)
                    KitLimb(x, Pt(k, i), Pt(k, (i + 1) % 6), 0.02f, 0.02f, iron);
            for (int i = 0; i < 6; i++)
            {
                if (open && i == 0) continue;
                for (int k = 0; k < 3; k++)
                    KitLimb(x, Pt(k, i), Pt(k + 1, i), 0.016f, 0.016f, iron);
            }
            for(int i=0; i<6; i++)
            {
                if(open && i==0) continue;
                var panel=x.Child(Vector3.zero,Quaternion.Euler(0,-60*i,0));
                foreach(int k in new[]{0,1,2})
                {
                    KitBoxC(panel,V3(rs[k],ys[k],0),V3(.055f,.079f,.062f),iron,.006f);
                    KitTube(panel,V3(rs[k]+.026f,ys[k],0),V3(rs[k]+.039f,ys[k],0),.016f,.011f,5,C(143,96,60,2));
                }
            }
            KitTube(x, new Vector3(0f, -0.97f, 0f), new Vector3(0f, -0.93f, 0f), 0.34f, 0.34f, 6, Shade(iron, 0.9f), true, true);
            KitTube(x, new Vector3(0f, 0.95f, 0f), new Vector3(0f, 1.08f, 0f), 0.05f, 0.03f, 5, iron, false, true);
        }

        /// <summary>Cage on a wall-mounted arm over the chasm. s: -1 west front wall, +1 east; arm at height armY, reach metres from the wall face.</summary>
        private static void TorGibbet(MiniModule m, float s, float z, float armY, float reach, bool open)
        {
            Color32 iron = TorIron();
            float wx = s * TorFace, dir = -s, tx = wx + dir * reach;
            Limb(m.g, m.W(wx, armY, z), m.W(tx, armY, z), 0.07f, 0.05f, iron, 0f);
            Box(m.g, m.W(Mathf.Min(wx, wx + dir * 0.07f), armY - 0.35f, z - 0.22f), m.W(Mathf.Max(wx, wx + dir * 0.07f), armY + 0.2f, z + 0.22f), iron, 0f);
            Limb(m.g, m.W(wx + dir * 0.05f, armY - 1.1f, z), m.W(wx + dir * 2.0f, armY - 0.06f, z), 0.04f, 0.04f, iron, 0f);
            KitChain(m, V3(tx, armY - 0.07f, z), V3(tx, armY - 1.25f, z), 8);
            Vector3 c = V3(tx, armY - 2.3f, z);
            TorCage(new KitXf(m, c, Quaternion.Euler(R(-3f, 3f), R(0f, 360f), R(-3f, 3f))), open);
            KitBonePile(m, c + V3(0f, -0.9f, 0f), 0.2f);
        }

        private static void TorCorpse(MiniModule m, Vector3 pos, float yaw)
        {
            var bone = Pick(KitBonePal);
            Pick(KitLeatherPal);
            R(60,120);
            Pick(KitBonePal);
            var basePoint = RestOnPaving(m,pos-Vector3.up*.08f);
            Remains(new KitXf(m,basePoint-Vector3.up*.003f,yaw),"Fallen",bone);
        }

        /// <summary>Stretching rack: frame on four legs with a roller and ratchet at each end, optionally with a skeleton strapped on.</summary>
        private static void TorRack(MiniModule m, Vector3 pos, float yaw, bool victim)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank), dark = Shade(wood, 0.78f), iron = TorIron(), bone = Pick(KitBonePal);
            Pick(KitLeatherPal);
            foreach (float sx in new[] { -0.95f, 0.95f })
                foreach (float sz in new[] { -0.4f, 0.4f })
                    KitBox(x, V3(sx - 0.05f, -.09f, sz - 0.05f), V3(sx + 0.05f, 0.6f, sz + 0.05f), dark,.008f);
            KitBox(x, V3(-1.15f, 0.6f, -0.5f), V3(1.15f, 0.72f, -0.38f), wood);
            KitBox(x, V3(-1.15f, 0.6f, 0.38f), V3(1.15f, 0.72f, 0.5f), wood);
            KitBox(x, V3(-1.15f, 0.6f, -0.38f), V3(-1.03f, 0.72f, 0.38f), wood);
            KitBox(x, V3(1.03f, 0.6f, -0.38f), V3(1.15f, 0.72f, 0.38f), wood);
            foreach (float end in new[]{-1f,1f})
                foreach (float side in new[]{-1f,1f})
                    KitBoxC(x,V3(.98f*end,.82f,.45f*side),V3(.152f,.2f,.1f),dark,.012f);
            RackFittings(x,wood,iron,victim);
            if (victim)
            {
                Pick(KitBonePal); // retain the original skull draw
                Remains(x.Child(V3(0,.677f,0),Quaternion.identity),"Rack",bone);
            }
            KitSolid(x, "TorRack", V3(-1.2f, 0f, -0.55f), V3(1.2f, 0.95f, 0.55f));
        }

        /// <summary>Breaking wheel on a post: a spoked wooden wheel with iron hub, 1.9 m across.</summary>
        private static void TorWheel(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank), dark = Shade(wood, 0.78f), iron = TorIron();
            KitBox(x, V3(-0.55f, 0f, -0.12f), V3(0.55f, 0.14f, 0.12f), dark);
            KitBox(x, V3(-0.1f, 0.14f, -0.1f), V3(0.1f, 1.4f, 0.1f), wood);
            const int n = 12;
            const float rad = 0.95f, cy = 1.4f, zf = 0.2f;
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * 2f * i / n, a1 = Mathf.PI * 2f * (i + 1) / n;
                KitLimb(x, V3(Mathf.Cos(a0) * rad, cy + Mathf.Sin(a0) * rad, zf), V3(Mathf.Cos(a1) * rad, cy + Mathf.Sin(a1) * rad, zf), 0.05f, 0.05f, wood);
            }
            for (int k = 0; k < 4; k++)
            {
                float a = Mathf.PI * k / 4f;
                float r2 = rad - 0.05f;
                KitLimb(x, V3(-Mathf.Cos(a) * r2, cy - Mathf.Sin(a) * r2, zf), V3(Mathf.Cos(a) * r2, cy + Mathf.Sin(a) * r2, zf), 0.03f, 0.03f, dark);
            }
            KitTube(x, V3(0f, cy, 0.1f), V3(0f, cy, 0.32f), 0.11f, 0.11f, 8, iron, true, true);
            var bronze = C(154,108,58,2);
            for (int i=0; i<n; i++)
            {
                var joint=x.Child(V3(0,cy,zf),Quaternion.Euler(0,0,i*30));
                KitBoxC(joint,V3(0,rad-.015f,0),V3(.083f,.137f,.13f),iron,.009f);
                KitTube(joint,V3(0,rad-.015f,.063f),V3(0,rad-.015f,.079f),.022f,.016f,6,bronze);
                joint=joint.Child(Vector3.zero,Quaternion.Euler(0,0,15));
                float r=rad*Mathf.Cos(Mathf.PI/12)+.047f;
                KitTube(joint,V3(-.26f,r,0),V3(.26f,r,0),.017f,.017f,5,iron);
            }
            KitTube(x,V3(0,cy,.31f),V3(0,cy,.346f),.085f,.074f,8,bronze);
            KitTube(x,V3(0,cy,.34f),V3(0,cy,.385f),.051f,.042f,6,iron);
            KitSolid(x, "TorWheel", V3(-1.0f, 0f, -0.35f), V3(1.0f, 2.4f, 0.45f));
        }

        /// <summary>Stretching table: a plank table with leather straps across it and a winch roller at one end.</summary>
        private static void TorStretch(MiniModule m, Vector3 pos, float yaw, float w, float d)
        {
            KitTable(m, pos, yaw, w, d);
            var x = new KitXf(m, pos, yaw);
            Color32 strap = Pick(KitLeatherPal), wood = Pick(KitPlank), iron = TorIron();
            foreach (float sx in new[] { -w * 0.5f + 0.3f, -w * 0.5f + 0.5f, w * 0.5f - 0.5f })
                KitBox(x, V3(sx - 0.045f, 0.8f, -d * 0.5f - 0.025f), V3(sx + 0.045f, 0.841f, d * 0.5f + 0.025f), KitKind(strap,1),.005f);
            float wx = w * 0.5f + 0.14f;
            KitBox(x, V3(wx - 0.05f, 0f, -d * 0.5f - 0.1f), V3(wx + 0.05f, 1.0f, -d * 0.5f), Shade(wood, 0.8f));
            KitBox(x, V3(wx - 0.05f, 0f, d * 0.5f), V3(wx + 0.05f, 1.0f, d * 0.5f + 0.1f), Shade(wood, 0.8f));
            KitTube(x,V3(wx,.92f,-d*.5f-.1f),V3(wx,.92f,d*.5f+.1f),.06f,.06f,10,wood);
            foreach (float side in new[]{-1f,1f})
            {
                float z=side*(d*.5f+.1f);
                KitTube(x,V3(wx,.92f,z),V3(wx,.92f,z+side*.041f),.083f,.074f,10,iron);
                KitBoxC(x,V3(wx-.12f,.737f,z-side*.07f),V3(.26f,.09f,.09f),iron,.006f);
                foreach(float dx in new[]{.3f,.5f,w-.5f})
                {
                    float cx=dx-w*.5f;
                    KitBoxC(x,V3(cx,.755f,z-side*.085f),V3(.089f,.134f,.022f),KitKind(strap,1),.005f);
                    KitBoxC(x,V3(cx,.73f,z-side*.071f),V3(.102f,.037f,.012f),iron);
                    KitTube(x,V3(cx,.73f,z-side*.067f),V3(cx,.73f,z-side*.056f),.01f,.009f,6,C(176,126,69,2));
                }
            }
            KitLimb(x, V3(wx, 0.92f, d * 0.5f + 0.1f), V3(wx, 1.2f, d * 0.5f + 0.2f), 0.016f, 0.016f, iron);
            KitLimb(x, V3(w * 0.5f - 0.5f, 0.82f, 0f), V3(wx, 0.92f, 0f), 0.012f, 0.012f, Pick(KitLeatherPal));
        }

        /// <summary>Pair of wrist shackles on chains from an iron bar on a wall (position on the wall face, intoWallYaw as the kit's wall props).</summary>
        private static void TorShackles(MiniModule m, Vector3 wallPos, float intoWallYaw)
        {
            var x = new KitXf(m, wallPos, intoWallYaw);
            Color32 iron = TorIron();
            KitBox(x, V3(-0.5f, -0.05f, -0.04f), V3(0.5f, 0.05f, 0f), iron);
            foreach (float sx in new[] { -1f, 1f })
            {
                KitBox(x, V3(sx * 0.4f - 0.03f, -0.09f, -0.07f), V3(sx * 0.4f + 0.03f, 0.0f, -0.03f), iron);
                KitChain(m, x.L(sx * 0.4f, -0.09f, -0.05f), x.L(sx * 0.4f, -0.85f, -0.1f), 8);
                var ring=x.Child(V3(sx*.4f,-.923f,-.1f),Quaternion.Euler(90,0,0));
                IronEye(ring,.065f,.081f,.012f,iron);
                KitBoxC(x,V3(sx*.467f,-.923f,-.1f),V3(.029f,.05f,.04f),iron,.005f);
                KitTube(x,V3(sx*.467f,-.923f,-.119f),V3(sx*.467f,-.923f,-.13f),.012f,.008f,6,C(158,112,64,2));
            }
        }

        /// <summary>Brazier with irons heating in it (pokers and a pair of tongs, glowing tips).</summary>
        private static void TorBrazierIrons(MiniModule m, Vector3 pos, Vector3 boxMin, Vector3 boxMax)
        {
            KitBrazier(m, pos, boxMin, boxMax);
            var x = new KitXf(m, pos, R(0f, 360f));
            Color32 iron = TorIron();
            KitLimb(x, V3(0.08f, 0.9f, 0.02f), V3(0.58f, 1.5f, 0.1f), 0.014f, 0.012f, iron);
            KitBoxC(x, V3(0.1f, 0.92f, 0.02f), V3(0.05f, 0.05f, 0.05f), C(248, 200, 88, 4));
            KitLimb(x, V3(-0.05f, 0.9f, 0.08f), V3(-0.5f, 1.45f, 0.3f), 0.014f, 0.012f, iron);
            KitBoxC(x, V3(-0.07f, 0.92f, 0.09f), V3(0.05f, 0.05f, 0.05f), C(248, 200, 88, 4));
            KitLimb(x, V3(0.0f, 0.88f, -0.1f), V3(0.2f, 1.5f, -0.5f), 0.012f, 0.01f, iron);
        }

        // ------------------------------------------------------------------ rooms

        private static void TorRoomNW(MiniModule m)
        {
            Vector3 mn = V3(-15.5f, -0.5f, 0.25f), mx = V3(-6.4f, 5f, 15.5f);
            var ar = new[] { new Arch(2.75f, 1.2f, 1.6f), new Arch(7.75f, 1.6f, 1.2f), new Arch(12.75f, 1.2f, 1.6f) };
            TorFront(m, -1f, 0.25f, 15.5f, TorRoof, 3.2f, ar, new[] { true, true, true });
            Vault(m.g, m.W(-15.5f, 3.2f, 0.25f), Vector3.forward, 15.25f, Vector3.right, 8.5f, 1.4f, 8, Web, Trim, new[] { 3.5f, 7.6f, 11.7f });
            Box(m.g, m.W(-15.45f, 4.6f, 0.3f), m.W(-6.55f, TorRoof, 15.45f), Pick(Ashlar), 0f);

            TorRack(m, V3(-11.3f, 0f, 13.3f), 0f, true);
            TorWheel(m, V3(-14.5f, 0f, 12.0f), 90f);
            TorBrazierIrons(m, V3(-9.2f, 0f, 11.9f), mn, mx);
            KitTable(m, V3(-14.2f, 0f, 14.4f), 0f, 1.4f, 0.7f);
            KitCandles(m, V3(-14.2f, 0.8f, 14.4f), 0.1f, 3, mn, mx);
            TorShackles(m, V3(-10.3f, 1.8f, 15.5f), 0f);
            TorShackles(m, V3(-12.6f, 1.8f, 15.5f), 0f);
            KitHangingLantern(m, V3(-11.25f, 3.4f, 10.8f), V3(-11.25f, 4.58f, 10.8f), mn, mx);
            KitWallTorch(m, V3(-15.5f, 2.3f, 5.0f), 270f, mn, mx);
            KitWallTorch(m, V3(-TorBack, 2.3f, 10.7f), 90f, mn, mx);
            KitChain(m, V3(-11.2f, 4.45f, 4.8f), V3(-11.2f, 3.0f, 4.8f));
            KitTube(new KitXf(m, V3(-11.2f, 2.88f, 4.8f), 0f), V3(0f, 0f, 0f), V3(0f, 0.12f, 0f), 0.09f, 0.09f, 6, TorIron(), false, false);
            KitBarrel(m, V3(-8.0f, 0f, 1.2f), 0f);
            KitCrate(m, V3(-9.0f, 0f, 1.0f), 10f, 1f, true);
            KitBonePile(m, V3(-10.5f, 0f, 3.8f), 0.4f);
            TorCorpse(m, V3(-9.4f, 0.08f, 5.0f), 25f);
        }

        private static void TorRoomNE(MiniModule m)
        {
            Vector3 mn = V3(6.4f, -0.5f, 0.25f), mx = V3(15.5f, 5f, 15.5f);
            var ar = new[] { new Arch(2.75f, 1.2f, 1.6f), new Arch(7.75f, 1.6f, 1.2f), new Arch(13.75f, 1.5f, 1.4f) };
            TorFront(m, 1f, 0.25f, 15.5f, TorRoof, 3.2f, ar, new[] { true, true, false });
            Vault(m.g, m.W(7f, 3.2f, 0.25f), Vector3.forward, 15.25f, Vector3.right, 8.5f, 1.4f, 8, Web, Trim, new[] { 3.5f, 7.6f, 11.7f });
            Box(m.g, m.W(6.55f, 4.6f, 0.3f), m.W(15.45f, TorRoof, 15.45f), Pick(Ashlar), 0f);

            TorRack(m, V3(12.8f, 0f, 13.0f), 90f, false);
            TorWheel(m, V3(14.8f, 0f, 6.2f), 90f);
            TorStretch(m, V3(11.8f, 0f, 3.0f), 0f, 2.2f, 0.9f);
            KitCandles(m, V3(11.5f, 0.82f, 3.0f), 0.1f, 3, mn, mx);
            TorBrazierIrons(m, V3(14.2f, 0f, 2.0f), mn, mx);
            TorShackles(m, V3(15.5f, 1.8f, 10.8f), 90f);
            TorShackles(m, V3(15.5f, 1.8f, 3.9f), 90f);
            KitHangingLantern(m, V3(11.25f, 3.4f, 6.5f), V3(11.25f, 4.58f, 6.5f), mn, mx);
            KitWallTorch(m, V3(TorBack, 2.3f, 10.8f), 270f, mn, mx);
            KitWallTorch(m, V3(15.5f, 2.3f, 8.5f), 90f, mn, mx);
            KitChain(m, V3(11.4f, 4.45f, 11.0f), V3(11.4f, 3.0f, 11.0f));
            KitTube(new KitXf(m, V3(11.4f, 2.88f, 11.0f), 0f), V3(0f, 0f, 0f), V3(0f, 0.12f, 0f), 0.09f, 0.09f, 6, TorIron(), false, false);
            KitBarrel(m, V3(15.0f, 0f, 14.8f), 0f);
            KitBarrel(m, V3(14.2f, 0f, 14.9f), 0f, false, true);
            KitSkull(m, V3(13.4f, 0.1f, 9.6f), 200f, 1f);
            TorCorpse(m, V3(13.2f, 0.08f, 11.2f), 70f);
        }

        private static void TorRoomSW(MiniModule m)
        {
            Vector3 mn = V3(-15.5f, -0.5f, -15.5f), mx = V3(-6.4f, 4f, -0.25f);
            var ar = new[] { new Arch(5.0f, 1.2f, 1.1f), new Arch(10.5f, 1.2f, 1.1f), new Arch(14.25f, 0.85f, 1.2f) };
            TorFront(m, -1f, -15.5f, -0.25f, TorGal, 2.6f, ar, new[] { true, true, false });
            Vault(m.g, m.W(-15.5f, 2.6f, -15.5f), Vector3.forward, 13.2f, Vector3.right, 8.5f, 1.0f, 8, Web, Trim, new[] { 3.3f, 6.6f, 9.9f });
            // wall between the room and the stair bay, doorway at x = -14
            var ae = new[] { new Arch(1.5f, 0.9f, 1.2f) };
            TorWallZ(m, -2.3f, -15.5f, -7f, 0f, 3.6f, -1f, ae);
            TorWallZ(m, -2.0f, -15.5f, -7f, 0f, TorGal, 1f, ae);
            TorRing(m, m.W(-15.5f, 0f, -2.3f), Vector3.right, Vector3.back, ae[0]);
            Reveal(m.g, m.W(-15.5f, 0f, -2.0f), Vector3.right, Vector3.up, Vector3.forward, ae[0], 0.3f, Trim, true, 8);
            TorWallCol(m, "TorBayWall", false, -2.3f, -2.0f, -15.5f, -7f, TorGal, ae);

            TorWheel(m, V3(-14.5f, 0f, -13.2f), 90f);
            TorStretch(m, V3(-11.0f, 0f, -13.8f), 0f, 2.0f, 0.8f);
            KitCandles(m, V3(-10.6f, 0.82f, -13.8f), 0.1f, 3, mn, mx);
            TorRack(m, V3(-10.3f, 0f, -3.9f), 0f, true);
            TorBrazierIrons(m, V3(-9.0f, 0f, -10.6f), mn, mx);
            TorShackles(m, V3(-12.5f, 1.7f, -2.3f), 180f);
            KitHangingLantern(m, V3(-11.25f, 2.3f, -9.5f), V3(-11.25f, 3.58f, -9.5f), mn, mx);
            KitHangingLantern(m, V3(-11.25f, 2.3f, -6.0f), V3(-11.25f, 3.58f, -6.0f), mn, mx);
            KitWallTorch(m, V3(-11.0f, 2.1f, -15.5f), 180f, mn, mx);
            KitBarrel(m, V3(-14.9f, 0f, -10.9f), 0f);
            KitCrate(m, V3(-14.8f, 0f, -9.9f), -15f);
            TorCorpse(m, V3(-8.8f, 0.08f, -7.2f), 100f);
            KitBonePile(m, V3(-12.0f, 0f, -5.8f), 0.35f);
        }

        private static void TorRoomSE(MiniModule m)
        {
            Vector3 mn = V3(6.4f, -0.5f, -15.5f), mx = V3(15.5f, 5f, -0.25f);
            var aA = new[] { new Arch(1.5f, 1.0f, 1.8f) };
            var aB = new[] { new Arch(2.75f, 1.6f, 1.2f) };
            var aC = new[] { new Arch(1.8f, 1.1f, 1.6f), new Arch(5.1f, 1.1f, 1.6f) };
            TorFront(m, 1f, -15.5f, -12.5f, TorRoof, 3.2f, aA, new[] { false });
            TorFront(m, 1f, -12.5f, -7f, 3.4f, 3.4f, aB, new[] { true });
            TorFront(m, 1f, -7f, -0.25f, TorRoof, 3.2f, aC, new[] { true, true });
            // end faces of the broken wall section
            Skin(m.g, m.W(TorFace, 3.4f, -12.5f), Vector3.right, Vector3.up, Vector3.forward, 0.5f, TorRoof - 3.4f, 0.5f, 0.5f, Ashlar);
            Skin(m.g, m.W(TorFace, 3.4f, -7f), Vector3.right, Vector3.up, Vector3.back, 0.5f, TorRoof - 3.4f, 0.5f, 0.5f, Ashlar);
            // vault in two pieces round the fall
            Vault(m.g, m.W(7f, 3.2f, -15.5f), Vector3.forward, 3f, Vector3.right, 8.5f, 1.4f, 8, Web, Trim, new[] { 1.5f });
            Vault(m.g, m.W(7f, 3.2f, -7f), Vector3.forward, 6.75f, Vector3.right, 8.5f, 1.4f, 8, Web, Trim, new[] { 2.2f, 4.9f });
            TorHoleEnd(m, 7f, 8.5f, -12.5f, 3.2f, 1.4f, TorRoof, 1f);
            TorHoleEnd(m, 7f, 8.5f, -7f, 3.2f, 1.4f, TorRoof, -1f);
            Box(m.g, m.W(6.55f, 4.6f, -15.45f), m.W(15.45f, TorRoof, -12.55f), Pick(Ashlar), 0f);
            Box(m.g, m.W(6.55f, 4.6f, -6.95f), m.W(15.45f, TorRoof, -0.3f), Pick(Ashlar), 0f);

            // fallen masonry
            Rubble(m.g, m.W(11.2f, 0f, -9.8f), 2.2f, 1.4f, 40, Ashlar);
            Rubble(m.g, m.W(14.2f, 0f, -8.0f), 1.0f, 0.5f, 12, Ashlar);
            Chips(m.g, m.W(8f, 0f, -12.4f), m.W(15f, 0f, -7.2f), 10, Ashlar);
            m.Solid("TorHeap", V3(9.4f, 0f, -11.8f), V3(13.2f, 1.0f, -7.8f));

            TorRack(m, V3(12.8f, 0f, -3.8f), 0f, false);
            TorWheel(m, V3(14.8f, 0f, -5.8f), 90f);
            TorStretch(m, V3(13.0f, 0f, -14.4f), 0f, 2.0f, 0.9f);
            KitCandles(m, V3(12.6f, 0.82f, -14.4f), 0.1f, 3, mn, mx);
            TorBrazierIrons(m, V3(10.4f, 0f, -14.4f), mn, mx);
            TorShackles(m, V3(15.5f, 1.8f, -13.0f), 90f);
            KitHangingLantern(m, V3(11.25f, 3.4f, -3.0f), V3(11.25f, 4.58f, -3.0f), mn, mx);
            KitWallTorch(m, V3(15.5f, 2.3f, -2.0f), 90f, mn, mx);
            KitWallTorch(m, V3(TorBack, 2.3f, -13.4f), 270f, mn, mx);
            KitWallTorch(m, V3(TorBack, 2.3f, -5.2f), 270f, mn, mx);
            TorCorpse(m, V3(13.4f, 0.08f, -7.4f), 20f);
            KitBonePile(m, V3(9.0f, 0f, -6.4f), 0.4f);
            KitSkull(m, V3(10.8f, 0.55f, -9.4f), 300f, 1f);
            KitBarrel(m, V3(15.0f, 0f, -1.2f), 0f);
            KitCrate(m, V3(14.0f, 0f, -0.9f), 20f, 1f, true);
        }

        // ------------------------------------------------------------------ stair bay, gallery, cells

        private static void TorStairBay(MiniModule m)
        {
            // 19 steps west from the front wall to the gallery slab; edges at x = -7.375 - 0.25 i
            for (int i = 1; i <= 19; i++)
            {
                float xe = -7.375f - 0.25f * (i - 1), xw = xe - 0.25f, top = 0.2f * i;
                MasonStep(m.g, m.W(xw, 0f, -2.0f), m.W(xe, top, -0.25f), Pick(i % 2 == 0 ? Trim : Ashlar), 0.012f);
                m.Solid("TorBayStep", V3(xw, 0f, -2.0f), V3(xe, top, -0.25f));
            }
            Vector3 bMin = V3(-12.2f, -0.5f, -2.0f), bMax = V3(-6.5f, 6f, -0.25f);
            KitWallTorch(m, V3(-9.5f, 3.4f, -0.25f), 0f, bMin, bMax);
            KitWallTorch(m, V3(-14.0f, 2.2f, -2.0f), 180f, V3(-15.5f, -0.5f, -2.0f), V3(-12.2f, 3.6f, -0.25f));
            KitBarrel(m, V3(-15.0f, 0f, -1.1f), 0f);
            KitSack(m, V3(-12.9f, 0f, -0.7f), 40f);
        }

        private static void TorGallery(MiniModule m)
        {
            MiniFloor(m, -15.5f, -15.5f, -TorFace, -2.0f, TorGal, Floor, 0.2f);
            MiniFloor(m, -15.5f, -2.0f, -12.125f, -0.25f, TorGal, Floor, 0.2f);
            MiniCeiling(m, -15.5f, -2.0f, -12.125f, -0.25f, 3.6f, 1.2f);
            // rails: toward the chasm and along the stair opening
            TorRail(m, -6.65f, -15.4f, -6.65f, -2.0f, TorGal);
            TorRail(m, -12.1f, -2.1f, -6.65f, -2.1f, TorGal);

            Vector3 gMin = V3(-15.5f, 3.7f, -15.5f), gMax = V3(-6.4f, 10f, -0.25f);
            KitBrazier(m, V3(-9.0f, TorGal, -8.0f), gMin, gMax);
            KitCandelabrum(m, V3(-9.0f, TorGal, -13.0f), gMin, gMax);
            KitChandelier(m, V3(-10.5f, 7.0f, -9.0f), 0.8f, 6, V3(-10.5f, 9.95f, -9.0f), gMin, gMax);
            KitWallTorch(m, V3(-9.0f, 6.0f, -15.5f), 180f, gMin, gMax);
            KitTable(m, V3(-8.6f, TorGal, -4.0f), 0f, 1.6f, 0.8f);
            KitCandles(m, V3(-8.3f, TorGal + 0.82f, -4.0f), 0.1f, 2, gMin, gMax);
            KitBarrel(m, V3(-7.8f, TorGal, -14.8f), 0f);
            KitCrate(m, V3(-7.7f, TorGal, -13.6f), 15f);
            KitWeaponRack(m, V3(-12.5f, TorGal, -3.0f), 180f);
            TorCorpse(m, V3(-9.5f, TorGal + 0.08f, -6.0f), 160f);
        }

        private static void TorCells(MiniModule m)
        {
            const float y0 = TorGal, y1 = 8f, fx = -11.5f;
            Color32 iron = TorIron();
            MiniCeiling(m, -15.5f, -15.5f, fx, -4.4f, y1, 1.2f);
            // walls between and behind the cells
            TorWallZ(m, -10.2f, -15.5f, fx, y0, y1, -1f);
            TorWallZ(m, -9.8f, -15.5f, fx, y0, y1, 1f);
            TorWallZ(m, -4.7f, -15.5f, fx, y0, y1, -1f);
            TorWallZ(m, -4.4f, -15.5f, fx, y0, y1, 1f);
            m.Solid("TorCellWall", V3(-15.5f, y0, -10.2f), V3(fx, y1, -9.8f));
            m.Solid("TorCellWall", V3(-15.5f, y0, -4.7f), V3(fx, y1, -4.4f));
            // bar fronts with a doorway each
            float[,] cells = { { -15.5f, -10.2f, -12.85f }, { -9.8f, -4.7f, -7.25f } };
            for (int c = 0; c < 2; c++)
            {
                float za = cells[c, 0], zb = cells[c, 1], zd = cells[c, 2];
                float g0 = zd - 0.6f, g1 = zd + 0.6f;
                for (float z = za + 0.15f; z < zb - 0.1f; z += 0.28f)
                {
                    if (z > g0 - 0.05f && z < g1 + 0.05f) continue;
                    Limb(m.g, m.W(fx, y0, z), m.W(fx, y1, z), 0.018f, 0.018f, iron, 0f);
                }
                foreach (float ry in new[] { y0 + 0.15f, 6.0f, y1 - 0.12f })
                {
                    Limb(m.g, m.W(fx, ry, za), m.W(fx, ry, g0), 0.025f, 0.025f, iron, 0f);
                    Limb(m.g, m.W(fx, ry, g1), m.W(fx, ry, zb), 0.025f, 0.025f, iron, 0f);
                }
                Limb(m.g, m.W(fx, y0, g0), m.W(fx, y1, g0), 0.04f, 0.04f, iron, 0f);
                Limb(m.g, m.W(fx, y0, g1), m.W(fx, y1, g1), 0.04f, 0.04f, iron, 0f);
                Limb(m.g, m.W(fx, y0 + 2.3f, g0), m.W(fx, y0 + 2.3f, g1), 0.035f, 0.035f, iron, 0f);
                m.Solid("TorCellBars", V3(fx - 0.05f, y0, za), V3(fx + 0.05f, y1, g0));
                m.Solid("TorCellBars", V3(fx - 0.05f, y0, g1), V3(fx + 0.05f, y1, zb));
            }
            Vector3 aMin = V3(-15.5f, 3.7f, -15.5f), aMax = V3(fx, y1, -10.2f);
            Vector3 bMin = V3(-15.5f, 3.7f, -9.8f), bMax = V3(fx, y1, -4.7f);
            KitWallTorch(m, V3(-15.5f, 6.0f, -12.85f), 270f, aMin, aMax);
            KitWallTorch(m, V3(-15.5f, 6.0f, -7.25f), 270f, bMin, bMax);
            KitBonePile(m, V3(-14.3f, y0, -14.3f), 0.5f);
            TorShackles(m, V3(-13.3f, 5.8f, -15.5f), 180f);
            TorCorpse(m, V3(-13.6f, y0 + 0.08f, -11.4f), 80f);
            KitBench(m, V3(-14.5f, y0, -8.6f), 90f, 1.5f);
            KitBarrel(m, V3(-14.6f, y0, -5.5f), 0f, true, false);
            KitCandles(m, V3(-13.0f, y0 + 0.05f, -6.2f), 0.1f, 2, bMin, bMax);
            KitSkull(m, V3(-12.3f, y0 + 0.1f, -9.2f), 250f, 1f);
        }

        // ------------------------------------------------------------------ the chasm floor

        private static void TorChasmBottom(MiniModule m)
        {
            const float fy = TorDeep;
            Vector3 cMin = V3(-4.2f, -6.5f, -15.5f), cMax = V3(4.2f, 0.3f, 15.5f);
            float[,] heaps = { { 2.2f, -9.5f, 1.4f, 0.9f }, { -1.2f, 1.5f, 1.2f, 0.8f }, { 0.5f, 13.5f, 1.6f, 1.0f } };
            for (int i = 0; i < heaps.GetLength(0); i++)
            {
                float hx = heaps[i, 0], hz = heaps[i, 1], hr = heaps[i, 2], hh = heaps[i, 3];
                Rubble(m.g, m.W(hx, fy, hz), hr, hh, 22, Ashlar);
                m.Solid("TorBottomHeap", V3(hx - hr * 0.8f, fy, hz - hr * 0.8f), V3(hx + hr * 0.8f, fy + hh * 0.75f, hz + hr * 0.8f));
            }
            Chips(m.g, m.W(-3.8f, fy, -6f), m.W(3.8f, fy, 14f), 14, Ashlar);

            // a cage that fell with its prisoner
            Vector3 cc = V3(1.6f, fy + 0.42f, -3.0f);
            var cx = new KitXf(m, cc, Quaternion.Euler(0f, 35f, 90f));
            TorCage(cx, true);
            m.Solid("TorFallenCage", V3(0.6f, fy, -4.1f), V3(2.6f, fy + 0.85f, -1.9f));
            KitChain(m, V3(2.4f, fy + 0.05f, -2.4f), V3(3.3f, fy + 0.05f, 0.3f), 10);
            TorCorpse(m, V3(-2.3f, fy + 0.08f, -1.8f), 30f);
            TorCorpse(m, V3(3.0f, fy + 0.08f, 5.0f), 120f);
            TorCorpse(m, V3(-0.5f, fy + 0.08f, -12.0f), 80f);
            TorCorpse(m, V3(-2.8f, fy + 0.08f, 11.8f), 200f);
            KitBonePile(m, V3(1.0f, fy, 4.0f), 0.5f);
            KitBonePile(m, V3(-1.0f, fy, -9.0f), 0.45f);
            KitSkull(m, V3(0.3f, fy + 0.02f, 8.0f), 140f, 1f);

            // cold light from below: spectral brazier, crystal on a heap, torches on the walls
            KitBrazier(m, V3(3.0f, fy, 3.0f), cMin, cMax, true);
            KitGlowCrystal(m, V3(0.5f, fy + 0.7f, 13.5f), 0.7f, cMin, cMax);
            KitWallTorch(m, V3(TorLip, -3.2f, -9.5f), 90f, cMin, cMax);
            KitWallTorch(m, V3(-TorLip, -3.2f, 5.0f), 270f, cMin, cMax);
        }

        // ------------------------------------------------------------------ detail pass

        /// <summary>Wear on one wall face: p = bottom centre on the face, n = inward normal.</summary>
        private static void TorWear(MiniModule m, Vector3 p, Vector3 n, float w, float h, int cracks, int bricks, bool salt, bool moss)
        {
            if (cracks > 0) DetWallCracks(m, p, n, w, h, cracks);
            if (bricks > 0) DetMissingBricks(m, p, n, w, h, bricks);
            if (salt) DetSaltStain(m, p, n, w, h);
            if (moss) DetMossWall(m, p, n, w, Mathf.Min(h, 1.6f));
        }

        private static void TorDetails(MiniModule m)
        {
            Vector3 E = V3(1f, 0f, 0f), Wn = V3(-1f, 0f, 0f), N = V3(0f, 0f, -1f), S = V3(0f, 0f, 1f);
            Vector3 nwMin = V3(-15.5f, -0.5f, 0.25f), nwMax = V3(-6.4f, 5f, 15.5f);
            Vector3 seMin = V3(6.4f, -0.5f, -15.5f), seMax = V3(15.5f, 5f, -0.25f);

            // light first: two more torches where the rooms were dark
            KitWallTorch(m, V3(-9.5f, 2.3f, 0.25f), 180f, nwMin, nwMax);
            KitWallTorch(m, V3(15.5f, 2.3f, -10.0f), 90f, seMin, seMax);

            // ---- chasm walls: salt and moss run down from the rims, cracks and holes
            DetSaltStain(m, V3(-TorLip, TorDeep, 3f), E, 5f, 6f);
            DetSaltStain(m, V3(-TorLip, TorDeep, 13f), E, 4f, 6f);
            DetWallCracks(m, V3(-TorLip, TorDeep, -1f), E, 4f, 5f, 3);
            DetMossWall(m, V3(-TorLip, TorDeep, 10.5f), E, 4f, 3f);
            DetSaltStain(m, V3(TorLip, TorDeep, -5f), Wn, 5f, 6f);
            DetWallCracks(m, V3(TorLip, TorDeep, -12f), Wn, 5f, 5f, 3);
            DetMissingBricks(m, V3(TorLip, TorDeep, 7f), Wn, 3f, 4f, 2);
            DetMossWall(m, V3(TorLip, TorDeep, 12f), Wn, 6f, 3f);
            DetWallBaseDebris(m, V3(TorLip, TorDeep, 10f), Wn, 6f);
            DetFloorDebris(m, V3(-3.5f, TorDeep, -6f), V3(3.5f, TorDeep, 12f), 0.4f);
            DetPuddle(m, V3(0f, TorDeep, 8.5f), 1.6f, 1.2f);
            DetMossFloor(m, V3(-3.2f, TorDeep, 10.5f), 1.2f);
            // hall ends above the void: a carved plaque and a frieze
            DetCarvedRunes(m, V3(0f, 1f, 15.5f), N, 2f, 2.8f);
            DetFrieze(m, V3(0f, 0f, 15.5f), N, 7.4f, 4.4f);
            DetFrieze(m, V3(0f, 0f, -15.5f), S, 7.4f, 4.4f, true);

            // ---- NW room
            TorWear(m, V3(-15.5f, 0f, 12.5f), E, 5f, 3.5f, 3, 1, false, false);
            TorWear(m, V3(-11.4f, 0f, 0.25f), V3(0f, 0f, 1f), 2.6f, 4f, 2, 0, true, false);
            TorWear(m, V3(-TorBack, 0f, 10.7f), Wn, 1.6f, 3f, 0, 1, true, true);
            DetMossWall(m, V3(-14f, 0f, 15.5f), N, 3f, 1.2f);
            DetWallShackles(m, V3(-15.5f, 1.9f, 3.0f), E);
            // Between the two hanging cuffs at x = -12.2 and -10.7.
            DetCarvedRunes(m, V3(-11.45f, 0.9f, 15.5f), N, 1.4f, 1.8f, fitWidth: 1.26f);
            DetFrieze(m, V3(-11.5f, 0f, 15.5f), N, 8f, 3.0f);
            DetEmptySconce(m, V3(-15.5f, 2.3f, 10.8f), E);
            DetWallBaseDebris(m, V3(-11.5f, 0f, 15.5f), N, 7f);
            DetFloorDebris(m, V3(-12.5f, 0f, 4.5f), V3(-9.5f, 0f, 6.0f), 2f);
            DetIronGrate(m, V3(-9.5f, 0f, 3.0f), 1f, 1f);
            DetPuddle(m, V3(-9.6f, 0f, 8.4f), 1.4f, 1.1f);
            DetWebStrands(m, V3(-15.5f, 3.2f, 15.5f), E, N, 0.9f);

            // ---- NE room
            TorWear(m, V3(11.5f, 0f, 15.5f), N, 4f, 3.5f, 3, 1, false, false);
            TorWear(m, V3(14f, 0f, 0.25f), V3(0f, 0f, 1f), 2.8f, 3.5f, 2, 0, false, true);
            TorWear(m, V3(TorBack, 0f, 5.3f), E, 1.6f, 3f, 0, 0, true, true);
            DetWallShackles(m, V3(15.5f, 1.9f, 12.6f), Wn);
            DetEmptySconce(m, V3(15.5f, 2.3f, 5.0f), Wn);
            DetWallBaseDebris(m, V3(15.5f, 0f, 9.5f), Wn, 4f);
            DetFloorDebris(m, V3(12.5f, 0f, 0.6f), V3(15f, 0f, 1.6f), 2f);
            DetIronGrate(m, V3(10.0f, 0f, 1.8f), 1f, 1f);
            DetStalactites(m, V3(11.25f, 4.6f, 10.0f), 1.0f, 4);
            DetWebStrands(m, V3(15.5f, 3.0f, 0.25f), Wn, S, 0.9f);
            DetRatNest(m, V3(14.9f, 0f, 0.8f));

            // ---- SW room
            TorWear(m, V3(-15.5f, 0f, -13.0f), E, 4f, 2.5f, 2, 0, false, false);
            TorWear(m, V3(-12f, 0f, -15.5f), S, 6f, 3f, 2, 1, true, false);
            TorWear(m, V3(-10f, 0f, -2.3f), N, 3f, 2.6f, 2, 0, false, false);
            DetWallShackles(m, V3(-15.5f, 1.9f, -3.8f), E);
            DetEmptySconce(m, V3(-12.5f, 2.1f, -15.5f), S);
            DetWallBaseDebris(m, V3(-11f, 0f, -15.5f), S, 6f);
            DetFloorDebris(m, V3(-12.5f, 0f, -6f), V3(-9.5f, 0f, -4.6f), 1.5f);
            DetIronGrate(m, V3(-12.2f, 0f, -11.0f), 1f, 1f);
            DetMossFloor(m, V3(-10.4f, 0f, -15.0f), 0.9f);
            DetWebStrands(m, V3(-15.5f, 2.5f, -15.5f), E, S, 0.8f);

            // ---- SE room: fallen vault, roots, puddle
            TorWear(m, V3(14f, 0f, -0.25f), N, 2.8f, 3.5f, 2, 0, false, false);
            TorWear(m, V3(12f, 0f, -15.5f), S, 5f, 3f, 2, 1, true, false);
            TorWear(m, V3(15.5f, 0f, -6.5f), Wn, 3f, 3.5f, 2, 0, false, true);
            DetWallShackles(m, V3(15.5f, 1.9f, -11.6f), Wn);
            DetEmptySconce(m, V3(15.5f, 2.3f, -4.0f), Wn);
            DetFloorDebris(m, V3(8f, 0f, -12.4f), V3(15f, 0f, -7.2f), 1f);
            DetWallBaseDebris(m, V3(12f, 0f, -15.5f), S, 5f);
            DetIronGrate(m, V3(11.0f, 0f, -1.5f), 1f, 1f);
            DetPuddle(m, V3(14.0f, 0f, -11.2f), 1.3f, 1.0f);
            DetMossFloor(m, V3(14.0f, 0f, -11.2f), 1.1f);
            DetRoots(m, V3(11.2f, 10f, -9.8f), 4.5f, 5);
            DetRoots(m, V3(13.2f, 10f, -8.2f), 3.5f, 3);
            DetStalactites(m, V3(11.25f, 4.6f, -4.5f), 1.0f, 4);
            DetWebStrands(m, V3(15.5f, 3.0f, -15.5f), Wn, S, 0.9f);

            // ---- stair bay and gallery
            TorWear(m, V3(-9.5f, 0f, -2.0f), V3(0f, 0f, 1f), 3f, 3.5f, 2, 0, true, false);
            TorWear(m, V3(-7.7f, TorGal, -15.5f), S, 2.4f, 3.5f, 2, 0, false, true);
            DetFloorDebris(m, V3(-14f, TorGal, -14f), V3(-8f, TorGal, -5f), 0.8f);
            DetWallBaseDebris(m, V3(-8f, TorGal, -15.5f), S, 3f);
            DetWallShackles(m, V3(-15.5f, TorGal + 1.9f, -5.7f), E);
            DetOfferingShrine(m, V3(-10.4f, TorGal, -15.5f), 0f, V3(-15.5f, 3.7f, -15.5f), V3(-6.4f, 10f, -0.25f));

            // ---- vignettes: barricade on the bridge (a 1.2 m gap stays open at its south end), a dead adventurer on the chasm floor
            DetBarricade(m, V3(-2.9f, 0f, 8.0f), 90f, 2.4f);
            DetDeadAdventurer(m, V3(3.6f, TorDeep, 0f), 270f, true);
        }
    }
}
