using UnityEditor;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===============================================================================================================
        // STEPPED ALTAR (low pyramid). Reference: Edge/LowPyramid. Centre world (32, 0, 0).
        //
        // Local plan (metres, +X east, +Z north, floor y = 0, ceiling y = 14):
        // - Pyramid |x|,|z| < 7: tiers 0..1.0 (half 7), 1..2 (5.5), 2..3 (4), core and altar platform to 3.5 (half 2.2).
        //   A 3 m wide stair (18 steps, riser 0.194, tread 0.3) climbs each side from d = 7.6 to the platform. The south
        //   stair is collapsed (steps 5..12 gone, rubble heap with a collider). Tiers are built per quadrant from blocks,
        //   some blocks missing or lowered (ruin). Sacrificial altar, 4 ember braziers on the third tier corners.
        // - Lower crypt at y = -4: chamber x 9.5..14.8, z -4..4, entered by a 1.4 m wide stair trench (21 steps) from
        //   the floor at x 11.3..12.7, z 10.3 down to z 4 (player only; below the navigation band).
        // - Giant skull at (0, 9.3, 0), facing west, hung by 8 chains from ceiling hooks. No collider.
        // - Gallery ledge at y 8 along the four walls with a broken parapet, 4 crosses on the wall faces, ceiling ribs.
        // - Ruin: broken tiers, fallen blocks, two broken freestanding arches on the west door axes, chips, cracked floor.
        // ===============================================================================================================
        private const float PyrCh = 1.5f;     // stair channel half width (stair boxes are 1.48)
        private const int PyrSteps = 20;
        private const float PyrRiser = 3.5f / PyrSteps;   // 0.175
        private const float PyrBase = 7.125f;  // outer edge of the first step; tread edges at .125/.375/.625/.875 down to 2.125
        private const float PyrTread = 0.25f;
        private static readonly Vector3 PyrHallMin = new Vector3(-15.5f, -0.5f, -15.5f), PyrHallMax = new Vector3(15.5f, 14f, 15.5f);
        private static readonly Vector3 PyrCryptMin = new Vector3(9.1f, -4.4f, -4.4f), PyrCryptMax = new Vector3(15.2f, -0.3f, 10.4f);

        /// <summary>Pyramid module: stepped altar, lower crypt, hanging skull, gallery ledge.</summary>
        private static void MM_Pyramid(MiniModule m)
        {
            m.wallHeight = 14f;
            m.ruin = 0.5f;
            m.wallCap = false;

            PyrFloor(m);
            MiniCeiling(m, -15.5f, -15.5f, 15.5f, 15.5f, 14f);
            PyrBeams(m);
            PyrTiers(m);
            PyrStairs(m);
            PyrAltar(m);
            PyrCrypt(m);
            PyrGiantSkull(m);
            PyrGallery(m);
            PyrRuin(m);
            PyrLights(m);

            m.Post(new Vector3(-10.5f, 0f, 0f), 90f, "AltarW");
            m.Post(new Vector3(3f, 0f, -11f), 0f, "AltarS");
            m.Post(new Vector3(0f, 3.5f, 1.5f), 180f, "AltarTop");
            m.Chest(new Vector3(13.4f, 0f, -10.8f));
            PyrDetails(m);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Local point: d outward along the side (0 S, 1 E, 2 N, 3 W), p along it, y up.</summary>
        private static Vector3 PyrP(int side, float d, float p, float y) { return SideOut(side) * d + SideAlong(side) * p + Vector3.up * y; }

        /// <summary>Box between two local corners (any order); optional collider with the same extent.</summary>
        private static void PyrBox(MiniModule m, Vector3 a, Vector3 b, Color32 col, float bevel, string solid = null)
        {
            Vector3 lo = Vector3.Min(a, b), hi = Vector3.Max(a, b);
            if (solid is "Step" or "CryptStep" or "GalStep")
                MasonStep(m.g, m.W(lo), m.W(hi), col, bevel);
            else if (miniRaidLook && solid is "GalRail" or "GalStairRail" or "BridgeRail")
                Parapet(m.g, m.W(lo), m.W(hi), col);
            else Box(m.g, m.W(lo), m.W(hi), col, bevel);
            if (solid != null) m.Solid(solid, lo, hi);
        }

        private static bool PyrNearDoor(MiniModule m, int side, float p)
        {
            for (int k = 0; k < 2; k++)
                if (m.At(side, k) != Socket.Wall && Mathf.Abs(p - (k == 0 ? -SocketOffset : SocketOffset)) < 3.2f) return true;
            return false;
        }

        /// <summary>Little skull relief; +Z of q is the way it looks, c is the middle of its back half.</summary>
        private static void PyrSkullGlyph(MiniModule m, Vector3 c, Quaternion q, float s, bool onShelf = false)
        {
            var g = m.g;
            Color32 bone = Pick(Grim), dark = new Color32(20, 20, 18, 0);
            if (miniRaidLook)
            {
                // The carved masks stand proud of the tier. Loose skulls sit on the niche bed.
                var basePoint = c - m.c - Vector3.up * (onShelf ? .14f : s * .43f);
                float scale = onShelf ? 1.18f : s * 4.12f;
                Remains(new KitXf(m,basePoint,q,scale), "Skull", onShelf ? C(201,188,162) : C(173,154,122), onShelf ? 1 : .79f);
                return;
            }
            Vector3 P(float x, float y, float z) { return c + q * new Vector3(x * s, y * s, z * s); }
            Block(g, P(0f, 0.15f, 0f), new Vector3(s, s * 0.8f, s * 0.7f), q, bone, 0f);
            Block(g, P(-0.24f, 0.2f, 0.36f), new Vector3(s * 0.28f, s * 0.26f, s * 0.06f), q, dark, 0f);
            Block(g, P(0.24f, 0.2f, 0.36f), new Vector3(s * 0.28f, s * 0.26f, s * 0.06f), q, dark, 0f);
            Block(g, P(0f, -0.05f, 0.36f), new Vector3(s * 0.12f, s * 0.2f, s * 0.06f), q, dark, 0f);
            Block(g, P(0f, -0.38f, 0.1f), new Vector3(s * 0.6f, s * 0.22f, s * 0.5f), q, Shade(bone, 0.9f), 0f);
            Block(g, P(0f, -0.38f, 0.37f), new Vector3(s * 0.5f, s * 0.06f, s * 0.04f), q, dark, 0f);
        }

        /// <summary>Loose bones on a floor patch (world centre).</summary>
        private static void PyrBones(MiniModule m, Vector3 c, float radius, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 p = c + new Vector3(R(-radius, radius), 0.04f, R(-radius, radius));
                if (i % 4 == 0)
                {
                    float yaw = Tumble(40f).eulerAngles.y;
                    Pick(Grim);
                    Remains(new KitXf(m,RestOnPaving(m,p-m.c-Vector3.up*.04f),yaw), "Skull", C(196,187,153));
                }
                else
                {
                    float len = R(0.25f, 0.5f);
                    Vector3 d = Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f)) * Vector3.forward;
                    Pick(Grim);
                    var centre = RestOnPaving(m,p-m.c-Vector3.up*.04f) + Vector3.up*(.021f+Mathf.Abs(d.y)*len*.5f);
                    Remains(new KitXf(m,centre-d*(len*.5f),Quaternion.LookRotation(d)), "LongBone", C(188,178,154), len/.36f);
                }
            }
        }

        // ------------------------------------------------------------------ floor, ceiling ribs

        private static void PyrFloor(MiniModule m)
        {
            const float cr = 0.3f;
            // everything outside the pyramid inner mass (|x|,|z| < 5.8), with the crypt stair hole left open
            MiniBeddedFloor(m, -15.5f, -15.5f, -5.8f, 15.5f, 0f, Floor, cr);
            MiniBeddedFloor(m, -5.8f, -15.5f, 5.8f, -5.8f, 0f, Floor, cr);
            MiniBeddedFloor(m, -5.8f, 5.8f, 5.8f, 15.5f, 0f, Floor, cr);
            MiniBeddedFloor(m, 5.8f, -15.5f, 15.5f, 4f, 0f, Floor, cr);
            MiniBeddedFloor(m, 5.8f, 4f, 11.3f, 15.5f, 0f, Floor, cr);
            MiniBeddedFloor(m, 12.7f, 4f, 15.5f, 15.5f, 0f, Floor, cr);
            MiniBeddedFloor(m, 11.3f, 10.3f, 12.7f, 15.5f, 0f, Floor, cr);
            // floor in the collapsed south stair channel (the missing steps leave it bare)
            MiniBeddedFloor(m, -1.5f, -5.8f, 1.5f, -2.2f, 0f, Floor, cr);
            // the tiers stand on a bevel and the stairs 2 cm clear of them: ground under the whole mass, so neither
            // joint looks out of the map (a little under the channel floor's own bed, never in its plane)
            if (!mDry) m.pavingBacking.Add((m.W(-5.85f, -0.12f, -5.85f), m.W(-5.85f, -0.12f, 5.85f), m.W(5.85f, -0.12f, 5.85f), m.W(5.85f, -0.12f, -5.85f), Vector3.up));
        }

        private static void PyrBeams(MiniModule m)
        {
            foreach (float z in new[] { -12f, -4f, 4f, 12f })
                PyrBox(m, new Vector3(-15.6f, 13.5f, z - 0.25f), new Vector3(15.6f, 14f, z + 0.25f), Pick(Web), 0.02f);
            foreach (float x in new[] { -12f, -4f, 4f, 12f })
                PyrBox(m, new Vector3(x - 0.25f, 13.56f, -15.6f), new Vector3(x + 0.25f, 14f, 15.6f), Pick(Web), 0.02f);
        }

        // ------------------------------------------------------------------ the pyramid

        private static void PyrTiers(MiniModule m)
        {
            PyrTier(m, 7f, 1.2f, 0f, 1f, 0.22f, 0.25f, Ashlar);
            PyrTier(m, 5.5f, 1.2f, 1f, 2f, 0.2f, 0.25f, Ashlar);
            PyrTier(m, 4f, 1f, 2f, 3f, 0f, 0f, Trim);
            // core under the altar platform (fills the stair axes), platform on top
            PyrBox(m, new Vector3(-2.125f, 0f, -2.125f), new Vector3(2.125f, 3f, 2.125f), Pick(Ashlar), 0.04f);
            PyrBox(m, new Vector3(-2.125f, 3f, -2.125f), new Vector3(2.125f, 3.5f, 2.125f), Pick(Trim), 0.04f);
            m.Solid("Core", new Vector3(-2.125f, 0f, -2.125f), new Vector3(2.125f, 3.5f, 2.125f));
            Chips(m.g, m.W(-2.0f, 3.5f, -2.0f), m.W(2.0f, 3.5f, 2.0f), 8, Trim);
            // skull reliefs on the third tier faces (never damaged)
            for (int side = 0; side < 4; side++)
                foreach (float p in new[] { -2.75f, 2.75f })
                    PyrSkullGlyph(m, m.W(PyrP(side, 4f, p, 2.5f)), Quaternion.LookRotation(SideOut(side)), 0.7f);
            // A broken bronze cornice returns around each intact apex corner.
            for(int side=0;side<4;side++)
                foreach(float sign in new[]{-1f,1f})
                {
                    var turn=Quaternion.LookRotation(SideOut(side));
                    Block(m.g,m.W(PyrP(side,4.018f,sign*2.75f,2.911f)),V3(2.48f,.093f,.092f),turn,C(137,90,49),.01f);
                    for(int j=0;j<6;j++)
                        Block(m.g,m.W(PyrP(side,4.025f,sign*(1.73f+.4f*j),2.812f)),
                            V3(.145f,.106f,.087f),turn,C(106,72,41),.007f);
                }
            // ember braziers on the third tier corners (each registers its own lamp and haze)
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    KitBrazier(m, new Vector3(sx * 3.1f, 3f, sz * 3.1f), PyrHallMin, PyrHallMax);
            // offering urns on the third tier (clear of the stair channels and the corner braziers)
            KitUrn(m, new Vector3(3.4f, 3f, 2.2f), 20f, 0.8f);
            KitUrn(m, new Vector3(-3.4f, 3f, -2.2f), 80f, 0.8f, true);
            KitUrn(m, new Vector3(2.2f, 3f, -3.4f), 140f, 0.8f);
            KitUrn(m, new Vector3(-2.2f, 3f, 3.4f), 200f, 0.8f, true);
        }

        /// <summary>One tier as four quadrant masses (the stair channels stay open), the outer strip cut into blocks.</summary>
        private static void PyrTier(MiniModule m, float h, float w, float y0, float y1, float pDrop, float pDmg, Color32[] pal)
        {
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    int ix = sx, iz = sz;
                    Vector3 L(float x, float y, float z) { return new Vector3(ix * x, y, iz * z); }
                    PyrBox(m, L(PyrCh, y0, PyrCh), L(h - w, y1, h - w), Pick(pal), 0.04f, "Tier");
                    int na = Mathf.Max(1, Mathf.RoundToInt((h - PyrCh) / 1.5f));
                    float la = (h - PyrCh) / na;
                    for (int i = 0; i < na; i++)
                        PyrCell(m, L(h - w, y0, PyrCh + i * la), L(h, y1, PyrCh + (i + 1) * la), pDrop, pDmg, pal);
                    int nb = Mathf.Max(1, Mathf.RoundToInt((h - w - PyrCh) / 1.5f));
                    float lb = (h - w - PyrCh) / nb;
                    for (int i = 0; i < nb; i++)
                        PyrCell(m, L(PyrCh + i * lb, y0, h - w), L(PyrCh + (i + 1) * lb, y1, h), pDrop, pDmg, pal);
                }
        }

        private static void PyrCell(MiniModule m, Vector3 a, Vector3 b, float pDrop, float pDmg, Color32[] pal)
        {
            float r = (float)rng.NextDouble();
            if (r < pDrop)
            {
                Rubble(m.g, m.W((a.x + b.x) * 0.5f, a.y, (a.z + b.z) * 0.5f), 0.7f, 0.3f, 5, Ashlar);
                return;
            }
            float top = b.y;
            if (r < pDrop + pDmg) top = Mathf.Max(a.y + 0.25f, b.y - R(0.25f, 0.6f));
            PyrBox(m, a, new Vector3(b.x, top, b.z), Pick(pal), 0.035f, "TierCell");
        }

        private static void PyrStairs(MiniModule m)
        {
            for (int side = 0; side < 4; side++)
            {
                for (int i = 0; i < PyrSteps; i++)
                {
                    if (side == 0 && i >= 5 && i <= 14) continue; // collapsed south stair
                    float dHi = PyrBase - i * PyrTread, dLo = dHi - PyrTread, top = (i + 1) * PyrRiser;
                    PyrBox(m, PyrP(side, dLo, -1.48f, 0f), PyrP(side, dHi, 1.48f, top), Shade(Pick(Trim), 0.9f), 0.015f, "Step");
                }
            }
            // south: the heap that took the missing steps; it blocks the way up (steps 13..17 stand high above it)
            Rubble(m.g, m.W(PyrP(0, 4.6f, 0f, 0f)), 1.5f, 1.3f, 30, Ashlar);
            m.Solid("StairRubble", PyrP(0, 3.4f, -1.45f, 0f), PyrP(0, 5.85f, 1.45f, 1.5f));
            Chips(m.g, m.W(PyrP(0, 6.5f, -1.4f, 0f)), m.W(PyrP(0, 8.5f, 1.4f, 0f)), 6, Ashlar);
        }

        private static void PyrAltar(MiniModule m)
        {
            Geo g = m.g;
            // sacrificial block with a split capstone
            PyrBox(m, new Vector3(-0.95f, 3.5f, -0.65f), new Vector3(0.95f, 4.15f, 0.65f), Pick(Ashlar), 0.03f, "Altar");
            Block(g, m.W(-0.5f, 4.29f, 0f), new Vector3(0.95f, 0.28f, 1.4f), Quaternion.Euler(0f, 0f, 3f), Pick(Trim), 0.025f);
            Block(g, m.W(0.5f, 4.26f, 0.1f), new Vector3(0.9f, 0.26f, 1.35f), Quaternion.Euler(0f, 10f, -6f), Pick(Trim), 0.025f);
            m.Solid("AltarTop", new Vector3(-0.95f, 4.15f, -0.65f), new Vector3(0.95f, 4.4f, 0.65f));
            Block(g, m.W(1.5f, 3.62f, 1.7f), new Vector3(0.55f, 0.24f, 0.4f), Tumble(25f), Shade(Pick(Trim), 0.85f), 0.02f);
            Block(g, m.W(-1.5f, 3.58f, -1.7f), new Vector3(0.45f, 0.16f, 0.35f), Tumble(25f), Shade(Pick(Trim), 0.85f), 0.02f);
            // dark stain on the capstone
            Block(g, m.W(-0.5f, 4.435f, 0.1f), new Vector3(0.7f, 0.02f, 0.5f), Quaternion.Euler(0f, 20f, 3f), new Color32(58, 20, 16, 0), 0f);
            foreach (float x in new[] { -0.4f, 0.4f })
            {
                PyrSkullGlyph(m, m.W(x, 3.85f, 0.65f), Quaternion.LookRotation(Vector3.forward), 0.5f);
                PyrSkullGlyph(m, m.W(x, 3.85f, -0.65f), Quaternion.LookRotation(Vector3.back), 0.5f);
            }
        }

        // ------------------------------------------------------------------ the lower crypt

        private static void PyrCrypt(MiniModule m)
        {
            Geo g = m.g;
            const float x0 = 9.5f, x1 = 14.8f, z0 = -4f, z1 = 4f, fy = -4f, cy = -0.4f, h = cy - fy;
            const float sx0 = 11.3f, sx1 = 12.7f, zTop = 10.3f;
            Vector3 up = Vector3.up;

            MiniFloor(m, x0, z0, x1, z1, fy, Floor, 0.2f);
            MiniCeiling(m, x0, z0, x1, z1, cy);
            // chamber walls (facing in)
            Skin(g, m.W(x0, fy, z0), Vector3.forward, up, Vector3.right, z1 - z0, h, 1.1f, 0.55f, Niche);
            Skin(g, m.W(x1, fy, z0), Vector3.forward, up, Vector3.left, z1 - z0, h, 1.1f, 0.55f, Niche);
            Skin(g, m.W(x0, fy, z0), Vector3.right, up, Vector3.forward, x1 - x0, h, 1.1f, 0.55f, Niche);
            var door = new Arch((sx0 + sx1) * 0.5f - x0, 0.7f, 2.2f);
            Vector3 on = m.W(x0, fy, z1);
            Skin(g, on, Vector3.right, up, Vector3.back, x1 - x0, h, 1.1f, 0.55f, Niche, new[] { door });
            Ring(g, on, Vector3.right, up, Vector3.back, door, Trim, 0.3f, 0.05f, 7);
            // stair trench: walls facing in, steps, low broken curbs
            Skin(g, m.W(sx0, fy, z1), Vector3.forward, up, Vector3.right, zTop - z1, -fy, 1.1f, 0.55f, Niche);
            Skin(g, m.W(sx1, fy, z1), Vector3.forward, up, Vector3.left, zTop - z1, -fy, 1.1f, 0.55f, Niche);
            const int n = 21;
            float riser = -fy / n;
            for (int j = 0; j < n; j++)
            {
                float zHi = zTop - j * 0.3f, zLo = zHi - 0.3f, top = fy + (n - 1 - j) * riser + 0f;
                top = -(j + 1) * riser;
                PyrBox(m, new Vector3(sx0 + 0.02f, fy - 0.4f, zLo), new Vector3(sx1 - 0.02f, top, zHi), Shade(Pick(Floor), 1.1f), 0.015f, "CryptStep");
            }
            // the edge of the hall floor above the first step, open to the dark before
            MiniOwnRandom(241226, () => Skin(g, m.W(sx0, -riser, zTop), Vector3.right, up, Vector3.back, sx1 - sx0, riser, sx1 - sx0, riser, Trim));
            StepJoint(m, new Vector3(sx0, -riser, zTop), new Vector3(sx1, -riser, zTop), Vector3.back);
            // collision: chamber shell and trench walls (the main floor slab roofs the chamber)
            m.Solid("CryptW", new Vector3(x0 - 0.4f, fy - 0.4f, z0 - 0.4f), new Vector3(x0, cy, z1 + 0.4f));
            m.Solid("CryptE", new Vector3(x1, fy - 0.4f, z0 - 0.4f), new Vector3(x1 + 0.4f, cy, z1 + 0.4f));
            m.Solid("CryptS", new Vector3(x0 - 0.4f, fy - 0.4f, z0 - 0.4f), new Vector3(x1 + 0.4f, cy, z0));
            m.Solid("CryptNa", new Vector3(x0 - 0.4f, fy - 0.4f, z1), new Vector3(sx0, cy, z1 + 0.4f));
            m.Solid("CryptNb", new Vector3(sx1, fy - 0.4f, z1), new Vector3(x1 + 0.4f, cy, z1 + 0.4f));
            m.Solid("CryptNLintel", new Vector3(sx0, -1.5f, z1), new Vector3(sx1, cy, z1 + 0.4f));
            m.Solid("TrenchW", new Vector3(sx0 - 0.4f, fy - 0.4f, z1), new Vector3(sx0, 0f, zTop));
            m.Solid("TrenchE", new Vector3(sx1, fy - 0.4f, z1), new Vector3(sx1 + 0.4f, 0f, zTop));
            for (float z = 4.7f; z < zTop - 0.4f;)
            {
                float len = R(0.8f, 1.5f);
                float z2 = Mathf.Min(z + len, zTop - 0.3f);
                if (rng.NextDouble() > 0.3)
                {
                    float hh = R(0.3f, 0.5f);
                    PyrBox(m, new Vector3(sx0 - 0.45f, 0f, z), new Vector3(sx0 - 0.02f, hh, z2), Pick(Ashlar), 0.02f, "Curb");
                }
                if (rng.NextDouble() > 0.3)
                {
                    float hh = R(0.3f, 0.5f);
                    PyrBox(m, new Vector3(sx1 + 0.02f, 0f, z), new Vector3(sx1 + 0.45f, hh, z2), Pick(Ashlar), 0.02f, "Curb");
                }
                z = z2 + 0.15f;
            }
            // sarcophagus, bone racks, bones, brazier
            KitCoffin(m, new Vector3(12f, fy, -1.2f), 0f, true);
            KitCoffin(m, new Vector3(10.8f, fy, 0.5f), 0f, false);
            KitBrazier(m, new Vector3(14.1f, fy, -3.2f), PyrCryptMin, PyrCryptMax);
            KitCandles(m, new Vector3(10.9f, fy, -3.0f), 0.3f, 3, PyrCryptMin, PyrCryptMax);
            KitOilLamp(m, new Vector3(x0 + 0.25f, -2.4f, 0.55f), PyrCryptMin, PyrCryptMax);
            KitBonePile(m, new Vector3(10.7f, fy, -1.9f), 0.5f);
            PyrBox(m, new Vector3(x0, fy, -3.8f), new Vector3(x0 + 0.5f, -3.4f, 3.8f), Pick(Ashlar), 0f, "BoneRack");
            PyrBox(m, new Vector3(x0, -2.55f, -3.8f), new Vector3(x0 + 0.45f, -2.4f, 3.8f), Pick(Ashlar), 0f);
            Quaternion toRoom = Quaternion.LookRotation(Vector3.right);
            for (float z = -3.5f; z <= 3.5f; z += 0.7f)
            {
                PyrSkullGlyph(m, m.W(x0 + 0.3f, -3.4f + 0.14f, z), toRoom, 0.28f, true);
                PyrSkullGlyph(m, m.W(x0 + 0.3f, -2.4f + 0.14f, z + 0.2f), toRoom, 0.26f, true);
            }
            PyrBones(m, m.W(14.1f, fy, -0.6f), 0.7f, 8);
            Chips(g, m.W(x0 + 0.8f, fy, z0 + 0.2f), m.W(x1 - 0.2f, fy, z1 - 0.2f), 10, Floor);
        }

        // ------------------------------------------------------------------ the hanging skull

        private static void PyrGiantSkull(MiniModule m)
        {
            Geo g = m.g;
            Vector3 centre = new Vector3(0f, 10.0f, 0f); // jaw ~6.2 m, 1.1 m over a player's head on the altar top
            Vector3 c = m.W(centre);
            // The skull itself is the Blender model (Tools/Art/GiantSkull/build_giant_skull.py): metres, Y up, face
            // toward +Z, vertex colours in the demo shader's kinds. Yaw -90 turns its face west, toward the doors.
            var skullMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Root + "/Models/GiantSkull.fbx");
            if (skullMesh != null)
            {
                m.Put("Giant skull", skullMesh, centre, -90f);
                // The skull turns to watch the player about a pivot at its crown (CryptSkullGaze, added by the
                // builder at centre + 2.9 m), so the chains all meet in one small iron ring there.
                Vector3 crownRing = c + Vector3.up * 3.05f;
                Disc(g, crownRing, Vector3.right, Vector3.forward, 0.45f, 8, Vector3.up, Iron);
                Drum(g, crownRing - Vector3.up * 0.05f, 0.3f, 0.45f, -0.12f, 0.3f, 0.45f, 0.08f, 8, new[] { Iron }, true, 0f);
                for (int k = 0; k < 8; k++)
                {
                    float a = (k + 0.5f) * Mathf.PI * 0.25f;
                    Vector3 attach = crownRing + new Vector3(Mathf.Cos(a) * 0.4f, 0.05f, Mathf.Sin(a) * 0.4f);
                    Vector3 hook = m.W(Mathf.Cos(a) * 6f, 13.8f, Mathf.Sin(a) * 6f);
                    Block(g, attach + Vector3.up * 0.1f, new Vector3(0.3f, 0.3f, 0.3f), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), Iron, 0f);
                    Block(g, hook, new Vector3(0.5f, 0.4f, 0.5f), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), Iron, 0f);
                    PyrChain(g, hook - Vector3.up * 0.2f, attach + Vector3.up * 0.2f);
                }
                return;
            }
            Debug.LogWarning("[MiniMap] GiantSkull.fbx missing; building the old block skull.");
            Quaternion q = Quaternion.Euler(0f, -90f, 0f);   // looks west
            Color32 dark = new Color32(16, 16, 14, 0);
            Vector3 P(float x, float y, float z) { return c + q * new Vector3(x, y, z); }

            Color32 crev = new Color32(60, 62, 56, 0);
            // cranium: stacked 12-sided drums, widest at the temples, narrowing to crown and occiput
            Drum(g, c, 0f, 1.7f, -1.4f, 0f, 2.3f, -0.6f, 12, Grim, false, 0f);
            Drum(g, c, 0f, 2.3f, -0.6f, 0f, 2.7f, 0.4f, 12, Grim, false, 0f);
            Drum(g, c, 0f, 2.7f, 0.4f, 0f, 2.55f, 1.4f, 12, Grim, false, 0f);
            Drum(g, c, 0f, 2.55f, 1.4f, 0f, 1.9f, 2.2f, 12, Grim, false, 0f);
            Drum(g, c, 0f, 1.9f, 2.2f, 0f, 1.0f, 2.8f, 12, Grim, false, 0f);
            Drum(g, c, 0f, 1.0f, 2.8f, 0f, 0.3f, 3.1f, 12, Grim, false, 0f);
            // brow ridge, nasal bridge, orbit walls; the eye sockets are the gaps between them, backed by a dark plate
            Block(g, P(0f, 0.8f, 2.35f), new Vector3(4.2f, 0.55f, 0.9f), q * Quaternion.Euler(-8f, 0f, 0f), Pick(Grim), 0.05f);
            Block(g, P(0f, 0.1f, 1.95f), new Vector3(3.9f, 1.1f, 0.2f), q, dark, 0f);
            Block(g, P(0f, 0.05f, 2.3f), new Vector3(0.5f, 1.0f, 0.8f), q, Pick(Grim), 0.04f);
            foreach (float s in new[] { -1f, 1f })
            {
                Block(g, P(s * 1.95f, 0.1f, 2.15f), new Vector3(0.5f, 1.0f, 0.8f), q, Pick(Grim), 0.04f);
                Block(g, P(s * 1.0f, -0.05f, 2.05f), new Vector3(0.28f, 0.28f, 0.1f), q, Ember, 0f);
                // zygomatic arch flaring sideways to the temple
                Block(g, P(s * 2.35f, -0.5f, 1.4f), new Vector3(0.5f, 0.45f, 2.4f), q * Quaternion.Euler(0f, -s * 12f, 0f), Pick(Grim), 0.04f);
                // dark crevices
                Block(g, P(s * 0.9f, 2.3f, 1.2f), new Vector3(0.08f, 0.9f, 0.1f), q * Quaternion.Euler(20f, 0f, s * 15f), crev, 0f);
            }
            // maxilla (narrower than the cranium) with the triangular nasal cavity
            Block(g, P(0f, -0.75f, 2.15f), new Vector3(2.6f, 0.9f, 0.9f), q, Pick(Grim), 0.05f);
            Block(g, P(0f, -0.35f, 2.62f), new Vector3(0.5f, 0.35f, 0.1f), q, dark, 0f);
            Block(g, P(0f, -0.7f, 2.62f), new Vector3(0.3f, 0.4f, 0.1f), q, dark, 0f);
            // upper teeth
            for (int i2 = 0; i2 < 8; i2++)
                Block(g, P(-1.05f + i2 * 0.3f, -1.35f, 2.3f), new Vector3(0.26f, 0.5f, 0.28f), q, Shade(Pick(Grim), 1.08f), 0f);
            // lower jaw hanging open: chin forward, rami up to the hinge, lower teeth
            Block(g, P(0f, -3.0f, 2.45f), new Vector3(2.2f, 0.7f, 0.7f), q, Pick(Grim), 0.05f);
            Block(g, P(0f, -3.0f, 0.5f), new Vector3(2.6f, 0.4f, 0.5f), q, Pick(Grim), 0.04f);
            foreach (float s in new[] { -1f, 1f })
            {
                Block(g, P(s * 1.25f, -2.9f, 1.4f), new Vector3(0.5f, 0.6f, 2.2f), q * Quaternion.Euler(0f, s * 8f, 0f), Pick(Grim), 0.04f);
                Block(g, P(s * 2.0f, -2.0f, 0.4f), new Vector3(0.5f, 1.9f, 0.6f), q, Pick(Grim), 0.04f);
            }
            for (int i2 = 0; i2 < 7; i2++)
                Block(g, P(-0.9f + i2 * 0.3f, -2.55f, 2.3f), new Vector3(0.24f, 0.4f, 0.26f), q, Shade(Pick(Grim), 1.05f), 0f);
            // chains to the ceiling hooks
            for (int k = 0; k < 8; k++)
            {
                float a = (k + 0.5f) * Mathf.PI * 0.25f;
                Vector3 attach = c + new Vector3(Mathf.Cos(a) * 1.9f, 1.9f, Mathf.Sin(a) * 1.9f);
                Vector3 hook = m.W(Mathf.Cos(a) * 6f, 13.8f, Mathf.Sin(a) * 6f);
                Block(g, attach + Vector3.up * 0.1f, new Vector3(0.3f, 0.3f, 0.3f), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), Iron, 0f);
                Block(g, hook, new Vector3(0.5f, 0.4f, 0.5f), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), Iron, 0f);
                PyrChain(g, hook - Vector3.up * 0.2f, attach + Vector3.up * 0.2f);
            }
        }

        private static void PyrChain(Geo g, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            Vector3 dn = d / len;
            int n = Mathf.RoundToInt(len / 0.2f);
            Quaternion look = Quaternion.LookRotation(dn, Vector3.up);
            for (int i = 0; i < n; i++)
            {
                Quaternion q = Quaternion.AngleAxis((i % 2) * 90f, dn) * look;
                Block(g, a + dn * (len * (i + 0.5f) / n), new Vector3(0.1f, 0.045f, 0.24f), q, Iron, 0f);
            }
        }

        // ------------------------------------------------------------------ gallery, crosses, sconces

        private const float GalY = 5.0f, GalIn = 13.3f;

        /// <summary>
        /// Walkable gallery at y 5 (slab 4.6..5.0, d 13.3..15.62) along the walls: north and west (north half) intact,
        /// east broken in the middle (p -3..3), south with random fallen sections, west south half cut by the stair.
        /// Stair up along the west wall: x -15.6..-13.9, z from -6.375 to -0.125, 25 steps (riser 0.2, tread 0.25).
        /// Short broken bridge stub from the north gallery toward the pyramid.
        /// </summary>
        private static void PyrGallery(MiniModule m)
        {
            Geo g = m.g;
            for (int side = 0; side < 4; side++)
            {
                float[][] spans;
                switch (side)
                {
                    case 0: spans = new[] { new[] { -15.62f, 15.62f } }; break;
                    case 1: spans = new[] { new[] { -13.3f, -3f }, new[] { 3f, 13.3f } }; break;
                    case 2: spans = new[] { new[] { -15.62f, 15.62f } }; break;
                    default: spans = new[] { new[] { -13.3f, -7f }, new[] { -0.125f, 13.3f } }; break;
                }
                foreach (float[] span in spans)
                {
                    int n = Mathf.Max(1, Mathf.RoundToInt((span[1] - span[0]) / 3.1f));
                    float len = (span[1] - span[0]) / n;
                    for (int i = 0; i < n; i++)
                    {
                        float p0 = span[0] + i * len, p1 = p0 + len, pm = (p0 + p1) * 0.5f;
                        if (side == 0 && rng.NextDouble() < 0.2)
                        {
                            Rubble(g, m.W(PyrP(side, 14.5f, pm, 0f)), 0.9f, 0.5f, 8, Ashlar);
                            continue;
                        }
                        PyrBox(m, PyrP(side, GalIn, p0 + 0.02f, GalY - 0.4f), PyrP(side, 15.62f, p1 - 0.02f, GalY), Pick(Ashlar), 0f, "GalSlab");
                        PyrBox(m, PyrP(side, 14.6f, pm - 0.35f, GalY - 1.0f), PyrP(side, 15.62f, pm + 0.35f, GalY - 0.4f), Pick(Trim), 0f);
                        for (int k = 0; k < 2; k++)
                        {
                            if (rng.NextDouble() < 0.22) continue;
                            float q0 = p0 + 0.1f + k * len * 0.5f, q1 = q0 + len * 0.5f - 0.2f;
                            if (side == 2 && q1 > -1.15f && q0 < 1.15f) continue; // opening to the bridge
                            float hh = rng.NextDouble() < 0.3 ? R(0.4f, 0.6f) : 0.8f;
                            PyrBox(m, PyrP(side, GalIn, q0, GalY), PyrP(side, GalIn + 0.4f, q1, GalY + hh), Pick(Ashlar), 0f, "GalRail");
                        }
                    }
                }
                // cross on the wall face above the gallery
                PyrBox(m, PyrP(side, 15.28f, -1.4f, 6.4f), PyrP(side, 15.62f, 1.4f, 9.8f), new Color32(40, 40, 38, 0), 0f);
                PyrBox(m, PyrP(side, 15.1f, -0.17f, 6.7f), PyrP(side, 15.28f, 0.17f, 9.5f), Pick(Trim), 0f);
                PyrBox(m, PyrP(side, 15.1f, -0.9f, 8.1f), PyrP(side, 15.28f, 0.9f, 8.44f), Pick(Trim), 0f);
            }
            // east gap: fallen stone below
            Rubble(g, m.W(PyrP(1, 14.2f, 0f, 0f)), 1.3f, 0.6f, 12, Ashlar);

            // stair up the west wall (steps from the floor, collider each)
            for (int j = 0; j < 25; j++)
            {
                float z0 = -6.375f + 0.25f * j, top = 0.2f * (j + 1);
                PyrBox(m, new Vector3(-15.6f, 0f, z0), new Vector3(-13.9f, top, z0 + 0.25f), Shade(Pick(Trim), 0.9f), 0.01f, "GalStep");
            }
            for (int grp = 0; grp < 5; grp++)
            {
                float z0 = -6.375f + 1.25f * grp, zt = z0 + 1.25f;
                float yLo = 0.2f * (grp * 5 + 1), yHi = 0.2f * (grp * 5 + 5) + 0.8f;
                PyrBox(m, new Vector3(-14.05f, yLo, z0), new Vector3(-13.9f, yHi, zt), Pick(Ashlar), 0f, "GalStairRail");
            }
            // bridge stub from the north gallery toward the pyramid (rails on both sides and at the broken end)
            PyrBox(m, new Vector3(-1f, GalY - 0.4f, 9.6f), new Vector3(1f, GalY, GalIn), Pick(Ashlar), 0.02f, "Bridge");
            PyrBox(m, new Vector3(-0.8f, 3.8f, 11.8f), new Vector3(0.8f, GalY - 0.4f, GalIn), Pick(Trim), 0f);
            PyrBox(m, new Vector3(-0.8f, 4.2f, 10.6f), new Vector3(0.8f, GalY - 0.4f, 11.8f), Pick(Trim), 0f);
            PyrBox(m, new Vector3(-1f, GalY, 9.9f), new Vector3(-0.8f, GalY + 0.8f, GalIn), Pick(Ashlar), 0f, "BridgeRail");
            PyrBox(m, new Vector3(0.8f, GalY, 9.9f), new Vector3(1f, GalY + 0.8f, GalIn), Pick(Ashlar), 0f, "BridgeRail");
            PyrBox(m, new Vector3(-1f, GalY, 9.6f), new Vector3(1f, GalY + 0.7f, 9.9f), Pick(Ashlar), 0f, "BridgeRail");
            Rubble(g, m.W(0f, 0f, 9.4f), 1.1f, 0.5f, 9, Ashlar);

            // gallery dressing (every lamp has a source)
            KitUrn(m, new Vector3(-6f, GalY, 14.6f), 10f, 0.9f);
            KitUrn(m, new Vector3(6f, GalY, 14.7f), 100f, 0.9f, true);
            KitUrn(m, new Vector3(14.6f, GalY, -6f), 30f, 0.9f);
            KitSkull(m, new Vector3(-12f, GalY, 14.4f), 200f);
            KitSkull(m, new Vector3(14.5f, GalY, 6f), 250f);
            KitSkull(m, new Vector3(-14.4f, GalY, 11.5f), 80f, 1.1f);
            KitBonePile(m, new Vector3(14.4f, GalY, -11f), 0.5f);
            KitCandelabrum(m, new Vector3(-9.5f, GalY, 14.3f), PyrHallMin, PyrHallMax);
            KitChain(m, new Vector3(-8f, 13.8f, 13.5f), new Vector3(-8f, 9.5f, 13.5f));
            KitChain(m, new Vector3(11f, 13.8f, 13.5f), new Vector3(11f, 10.5f, 13.5f));
            Block(g, m.W(-8f, 13.85f, 13.5f), new Vector3(0.4f, 0.3f, 0.4f), Quaternion.identity, Iron, 0f);
            Block(g, m.W(11f, 13.85f, 13.5f), new Vector3(0.4f, 0.3f, 0.4f), Quaternion.identity, Iron, 0f);
            // wall torches at the three open doors and on the walls above the gallery ledge
            KitWallTorch(m, new Vector3(-15.5f, 2.4f, -9.8f), 270f, PyrHallMin, PyrHallMax);
            KitWallTorch(m, new Vector3(-15.5f, 2.4f, 9.8f), 270f, PyrHallMin, PyrHallMax);
            KitWallTorch(m, new Vector3(15.5f, 2.4f, -5.6f), 90f, PyrHallMin, PyrHallMax);
            KitWallTorch(m, new Vector3(9.8f, 2.4f, 15.5f), 0f, PyrHallMin, PyrHallMax);
            KitWallTorch(m, new Vector3(15.5f, 6.4f, -9f), 90f, PyrHallMin, PyrHallMax);
            KitWallTorch(m, new Vector3(-15.5f, 6.4f, 9f), 270f, PyrHallMin, PyrHallMax);
        }

        // ------------------------------------------------------------------ ruin

        private static void PyrRuin(MiniModule m)
        {
            Geo g = m.g;
            // fallen blocks around the base (first five are solid)
            float[,] fall = { { -8.6f, -6.2f }, { -8f, 5.6f }, { -5.5f, -9f }, { 6.2f, -11.4f }, { 9.5f, -3.6f }, { 8.5f, 7.6f }, { 5.2f, 10.6f }, { -3.6f, -9.6f }, { -5.8f, 10.4f } };
            for (int i = 0; i < fall.GetLength(0); i++)
            {
                float x = fall[i, 0], z = fall[i, 1];
                Block(g, m.W(x, 0.3f, z), new Vector3(R(0.8f, 1.3f), R(0.45f, 0.7f), R(0.6f, 0.9f)), Tumble(14f), Shade(Pick(Ashlar), 0.9f), 0.04f);
                if (i < 5) m.Solid("Fallen", new Vector3(x - 0.6f, 0f, z - 0.6f), new Vector3(x + 0.6f, 0.6f, z + 0.6f));
                Chips(g, m.W(x - 1f, 0f, z - 1f), m.W(x + 1f, 0f, z + 1f), 4, Ashlar);
            }
            Chips(g, m.W(-14.5f, 0f, -14.5f), m.W(-6.5f, 0f, 14.5f), 10, Floor);
            Chips(g, m.W(-5.5f, 0f, -14.5f), m.W(5.5f, 0f, -7.5f), 8, Floor);
            Chips(g, m.W(-5.5f, 0f, 7.5f), m.W(5.5f, 0f, 14.5f), 6, Floor);
            Chips(g, m.W(7.5f, 0f, -14.5f), m.W(14.5f, 0f, 3.5f), 8, Floor);
            PyrFurnish(m);
            // broken freestanding arches on the west door axes
            PyrArch(m, new Vector3(-9.5f, 0f, 4.5f), 0f, 1f, 2.4f, 20f, 70f, 2.4f, 1.2f);
            PyrArch(m, new Vector3(-9.5f, 0f, -4.5f), 0f, 1f, 2.4f, 60f, 160f, 1.8f, 2.4f);
        }

        /// <summary>
        /// Freestanding arch: two pillars (heights leftH, rightH, <= spring) and a ring of voussoirs from 0 to 180 degrees
        /// with the range [missLo, missHi] missing. Opening is along local x of the yawed frame, depth along z.
        /// </summary>
        private static void PyrArch(MiniModule m, Vector3 centre, float yaw, float hw, float spring, float missLo, float missHi, float leftH, float rightH)
        {
            Quaternion yq = Quaternion.Euler(0f, yaw, 0f);
            float r = hw + 0.3f;
            Vector3 Lp(float x, float y, float z) { return centre + yq * new Vector3(x, y, z); }
            for (int s = -1; s <= 1; s += 2)
            {
                float hgt = s < 0 ? leftH : rightH;
                Vector3 pc = Lp(s * r, 0f, 0f);
                Block(m.g, m.W(pc + Vector3.up * (hgt * 0.5f)), new Vector3(0.6f, hgt, 0.6f), yq, Pick(Ashlar), 0.03f);
                m.Solid("ArchPillar", pc + new Vector3(-0.3f, 0f, -0.3f), pc + new Vector3(0.3f, hgt, 0.3f));
                if (hgt < spring - 0.1f) Rubble(m.g, m.W(pc), 0.8f, 0.35f, 7, Ashlar);
            }
            for (int a = 0; a <= 180; a += 20)
            {
                if (a >= missLo && a <= missHi)
                {
                    if (a == Mathf.RoundToInt(missLo / 20f) * 20)
                        Rubble(m.g, m.W(Lp(r * Mathf.Cos(a * Mathf.Deg2Rad) * 0.9f, 0f, 0.4f)), 0.7f, 0.3f, 6, Ashlar);
                    continue;
                }
                float rad = a * Mathf.Deg2Rad;
                Vector3 p = Lp(r * Mathf.Cos(rad), spring + r * Mathf.Sin(rad), 0f);
                Block(m.g, m.W(p), new Vector3(0.44f, 0.5f, 0.6f), yq * Quaternion.Euler(0f, 0f, a - 90f), Pick(Trim), 0.03f);
            }
        }

        // ------------------------------------------------------------------ light

        private static void PyrFurnish(MiniModule m)
        {
            Geo g = m.g;
            // ritual candles on the step edges (not on tread centres): unlit-light flames, no lamp
            foreach (int side in new[] { 0, 1, 2, 3 })
                foreach (int i in side == 0 ? new[] { 3 } : new[] { 3, 9, 15 })
                    foreach (float p in new[] { -1.35f, 1.35f })
                    {
                        float dm = PyrBase - (i + 0.5f) * PyrTread;
                        KitCandle(m, PyrP(side, dm, p, (i + 1) * PyrRiser), R(0.14f, 0.26f));
                    }
            // altar candles
            KitCandles(m, new Vector3(-0.5f, 4.42f, 0.2f), 0.3f, 3, PyrHallMin, PyrHallMax);
            KitCandle(m, new Vector3(0.55f, 4.4f, -0.3f), 0.2f);
            // skulls and bones around the base
            KitBonePile(m, new Vector3(7.7f, 0f, 4.8f), 0.6f);
            KitBonePile(m, new Vector3(-7.7f, 0f, -4.3f), 0.6f);
            KitBonePile(m, new Vector3(3.2f, 0f, -10.6f), 0.5f);
            KitBonePile(m, new Vector3(-5.0f, 0f, 7.6f), 0.5f);
            KitSkull(m, new Vector3(7.3f, 0f, 3.9f), 200f);
            KitSkull(m, new Vector3(-7.2f, 0f, -3.5f), 20f, 1.1f);
            KitSkull(m, new Vector3(3.8f, 0f, -10.0f), 150f);
            KitSkull(m, new Vector3(-4.2f, 0f, 7.1f), 330f);
            KitSkull(m, new Vector3(7.9f, 0f, 5.6f), 100f, 0.9f);
            // statues flank the north stair foot, facing the arrivals
            KitStatue(m, new Vector3(-3.1f, 0f, 8.5f), 0f);
            KitStatue(m, new Vector3(3.1f, 0f, 8.5f), 0f);
            // chains from ceiling hooks, one carrying an empty cage
            foreach (Vector3 h in new[] { new Vector3(-6f, 0f, -9f), new Vector3(-13f, 0f, -3f), new Vector3(9f, 0f, -8.5f) })
            {
                Block(g, m.W(h.x, 13.85f, h.z), new Vector3(0.4f, 0.3f, 0.4f), Quaternion.identity, Iron, 0f);
            }
            KitChain(m, new Vector3(-6f, 13.8f, -9f), new Vector3(-6f, 10.2f, -9f));
            KitChain(m, new Vector3(-13f, 13.8f, -3f), new Vector3(-13f, 11.0f, -3f));
            KitChain(m, new Vector3(9f, 13.8f, -8.5f), new Vector3(9f, 11.4f, -8.5f));
            PyrBox(m, new Vector3(8.6f, 9.6f, -8.9f), new Vector3(9.4f, 9.7f, -8.1f), Iron, 0f);
            PyrBox(m, new Vector3(8.6f, 11.3f, -8.9f), new Vector3(9.4f, 11.4f, -8.1f), Iron, 0f);
            foreach (float cx in new[] { 8.6f, 9.36f })
                foreach (float cz in new[] { -8.9f, -8.14f })
                    PyrBox(m, new Vector3(cx, 9.7f, cz), new Vector3(cx + 0.04f, 11.3f, cz + 0.04f), Iron, 0f);
            PyrBox(m, new Vector3(8.6f, 10.5f, -8.9f), new Vector3(9.4f, 10.55f, -8.1f), Iron, 0f);
        }

        // ------------------------------------------------------------------ detail pass

        private static void PyrDetails(MiniModule m)
        {
            Vector3 hMin = PyrHallMin, hMax = PyrHallMax;
            Vector3 S = Vector3.forward, N = Vector3.back, Wn = Vector3.right, E = Vector3.left;
            const float fy = -4f;

            // ---- light first: floor level torches along the long walls, gallery torches
            KitWallTorch(m, new Vector3(-5f, 2.4f, -15.5f), 180f, hMin, hMax);
            KitWallTorch(m, new Vector3(5f, 2.4f, -15.5f), 180f, hMin, hMax);
            KitWallTorch(m, new Vector3(-4f, 2.4f, 15.5f), 0f, hMin, hMax);
            KitWallTorch(m, new Vector3(15.5f, 2.4f, 8.5f), 90f, hMin, hMax);
            KitWallTorch(m, new Vector3(5f, 6.4f, 15.5f), 0f, hMin, hMax);
            KitWallTorch(m, new Vector3(-6f, 6.4f, -15.5f), 180f, hMin, hMax);
            KitWallTorch(m, new Vector3(15.5f, 6.4f, 8.5f), 90f, hMin, hMax);

            // ---- walls (hall)
            DetWallCracks(m, new Vector3(-9f, 0f, -15.5f), S, 6f, 8f, 3);
            DetWallCracks(m, new Vector3(8f, 0f, -15.5f), S, 6f, 8f, 3);
            DetMissingBricks(m, new Vector3(-2.5f, 0f, -15.5f), S, 3.5f, 3f, 2);
            DetMissingBricks(m, new Vector3(12f, 0f, -15.5f), S, 3f, 3f, 1);
            DetSaltStain(m, new Vector3(3f, 0f, -15.5f), S, 3f, 4f);
            DetMossWall(m, new Vector3(-13f, 0f, -15.5f), S, 4f, 2.5f);
            DetWallCracks(m, new Vector3(0f, 0f, 15.5f), N, 8f, 5f, 3);
            DetMissingBricks(m, new Vector3(4f, 0f, 15.5f), N, 3f, 3f, 1);
            DetMossWall(m, new Vector3(-13f, 0f, 15.5f), N, 4f, 2.5f);
            DetSaltStain(m, new Vector3(13f, 0f, 15.5f), N, 3f, 4f);
            DetWallCracks(m, new Vector3(-15.5f, 0f, -12.5f), Wn, 4f, 5f, 3);
            DetWallCracks(m, new Vector3(-15.5f, 5.3f, 3f), Wn, 5f, 3f, 3);
            DetMissingBricks(m, new Vector3(-15.5f, 0f, 13f), Wn, 3f, 3f, 1);
            DetWallCracks(m, new Vector3(15.5f, 0f, 5f), E, 5f, 5f, 3);
            DetWallCracks(m, new Vector3(15.5f, 0f, 13f), E, 4f, 5f, 2);
            DetMissingBricks(m, new Vector3(15.5f, 0f, 1f), E, 3f, 3f, 1);
            DetSaltStain(m, new Vector3(15.5f, 0f, -13f), E, 3f, 4f);
            DetMossWall(m, new Vector3(15.5f, 0f, 11f), E, 3f, 2.5f);
            DetFrieze(m, new Vector3(0f, 0f, -15.5f), S, 26f, 3.9f);
            DetFrieze(m, new Vector3(0f, 0f, 15.5f), N, 26f, 3.9f);
            DetEmptySconce(m, new Vector3(-10f, 2.4f, -15.5f), S);
            DetEmptySconce(m, new Vector3(10f, 2.4f, -15.5f), S);
            DetEmptySconce(m, new Vector3(-12.5f, 2.4f, 15.5f), N);
            DetEmptySconce(m, new Vector3(15.5f, 2.4f, 2f), E);
            // carved runes on the third tier faces beside the skull reliefs
            for (int side = 0; side < 4; side++)
                foreach (float p in new[] { -3.55f, 3.55f })
                    DetCarvedRunes(m, PyrP(side, 4f, p, 2.07f), SideOut(side), .7f, .67f);

            // ---- floors and wall feet
            DetWallBaseDebris(m, new Vector3(0f, 0f, -15.5f), S, 14f);
            DetWallBaseDebris(m, new Vector3(0f, 0f, 15.5f), N, 11f);
            DetWallBaseDebris(m, new Vector3(-15.5f, 0f, -12.5f), Wn, 4f);
            DetWallBaseDebris(m, new Vector3(15.5f, 0f, 3f), E, 8f);
            DetFloorDebris(m, new Vector3(-14f, 0f, -14f), new Vector3(-8f, 0f, -10f), 1.5f);
            DetFloorDebris(m, new Vector3(-14f, 0f, 10.5f), new Vector3(-11f, 0f, 14f), 1.5f);
            DetFloorDebris(m, new Vector3(13.3f, 0f, 6f), new Vector3(15f, 0f, 12f), 1.5f);
            DetPuddle(m, new Vector3(-12f, 0f, -12f), 1.6f, 1.2f);
            DetPuddle(m, new Vector3(12f, 0f, -0.5f), 1.4f, 1f);
            DetIronGrate(m, new Vector3(-13f, 0f, -2f), 1f, 1.4f);
            DetMossFloor(m, new Vector3(-13f, 0f, -13f), 1.2f);
            // dark old stains round the altar (dark stone tone, flat slivers on the platform top)
            Color32 stain = C(44, 30, 28);
            Block(m.g, m.W(0.2f, 3.512f, 1.0f), new Vector3(0.9f, 0.012f, 0.5f), Quaternion.Euler(0f, 15f, 0f), stain, 0f);
            Block(m.g, m.W(1.4f, 3.512f, 0.2f), new Vector3(0.6f, 0.012f, 0.8f), Quaternion.Euler(0f, -20f, 0f), stain, 0f);
            Block(m.g, m.W(-1.3f, 3.512f, -0.9f), new Vector3(0.7f, 0.012f, 0.5f), Quaternion.Euler(0f, 40f, 0f), stain, 0f);

            // ---- ceiling
            DetRoots(m, new Vector3(-10f, 14f, -9f), 3.5f, 3);
            DetRoots(m, new Vector3(10.5f, 14f, -5.5f), 3.2f, 2);
            DetStalactites(m, new Vector3(5f, 14f, -9f), 1.5f, 4);
            DetStalactites(m, new Vector3(-12f, 14f, 7f), 1.5f, 4);
            // cobwebs in the upper corners above the gallery
            DetWebStrands(m, new Vector3(-15.5f, 7.5f, 15.5f), Vector3.right, Vector3.back, 1.2f);
            DetWebStrands(m, new Vector3(15.5f, 7.5f, 15.5f), Vector3.left, Vector3.back, 1.2f);
            DetWebStrands(m, new Vector3(-15.5f, 7.5f, -15.5f), Vector3.right, Vector3.forward, 1.2f);
            DetWebStrands(m, new Vector3(15.5f, 7.5f, -15.5f), Vector3.left, Vector3.forward, 1.2f);

            // ---- story: hall
            DetDeadCamp(m, new Vector3(9f, 0f, -12.4f), 0f);
            DetDeadAdventurer(m, new Vector3(15.1f, 0f, -13.6f), 270f, true);
            DetOfferingShrine(m, new Vector3(0f, 0f, -15.5f), 0f, hMin, hMax);
            DetRatNest(m, new Vector3(-14.3f, 0f, 13.6f));
            // ---- story: gallery
            DetDeadAdventurer(m, new Vector3(-15.1f, GalY, 4.5f), 90f, false);
            DetRatNest(m, new Vector3(14.5f, GalY, 14.5f));

            // ---- lower crypt
            Vector3 cMin = PyrCryptMin, cMax = PyrCryptMax;
            DetWallCracks(m, new Vector3(14.8f, fy, 0f), E, 6f, 3f, 3);
            DetMissingBricks(m, new Vector3(12f, fy, -4f), S, 3f, 2.5f, 1);
            DetSaltStain(m, new Vector3(10.8f, fy, -4f), S, 2f, 3f);
            DetWallCracks(m, new Vector3(13.5f, fy, 4f), N, 2.5f, 3f, 2);
            DetWallShackles(m, new Vector3(14.8f, fy + 1.9f, -0.8f), E);
            DetWallBaseDebris(m, new Vector3(12.2f, fy, -4f), S, 4f);
            DetFloorDebris(m, new Vector3(12.9f, fy, -2.6f), new Vector3(14.5f, fy, -1.6f), 1.5f);
            DetPuddle(m, new Vector3(12.4f, fy, -3.1f), 1f, 0.8f);
            DetMossFloor(m, new Vector3(10.6f, fy, -3.4f), 0.7f);
            DetWebStrands(m, new Vector3(14.8f, -0.4f, -1.5f), Vector3.left, Vector3.down, 0.9f);
            // The landing is too short to get around a barricade across the stair mouth.
            DetBarricade(m, new Vector3(12f, fy, 2.9f), 0f, 4f, centreGap: true);
            DetRatNest(m, new Vector3(14.4f, fy, 3.3f));
            if (cMin.x > cMax.x) return; // keeps cMin/cMax referenced
        }

        private static void PyrLights(MiniModule m)
        {
            Vector3 hallMin = PyrHallMin, hallMax = PyrHallMax;
            Vector3 cool = new Vector3(0.35f, 0.75f, 1.0f);
            // the cold lights from above the skull have no source on purpose; every other lamp comes from a kit light
            m.Lamp(new Vector3(0f, 13.2f, 0f), cool, 0.5f, 0f, hallMin, hallMax);
            m.Lamp(new Vector3(-6f, 9f, 0f), new Vector3(0.24f, 0.9f, 1.1f), 0.6f, 0f, hallMin, hallMax);
            m.Pool(new Vector3(0f, 4.4f, 0f), new Vector3(3.2f, 1.4f, 3.2f), 0.12f, 2.5f);
            m.Shaft(new Vector3(0f, 10.5f, 0f), new Vector3(1.6f, 3.5f, 1.6f), Vector2.zero, 0.14f);
        }
    }
}
