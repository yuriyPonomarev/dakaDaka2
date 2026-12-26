using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        /// <summary>
        /// Cemetery / columbarium, the start module (local frame, y = 0 hall floor):
        /// niche walls lining the perimeter (|x|,|z| 15.0..15.5, doorways and their landings left free), a sunken burial
        /// pit |x|,|z| &lt; 5.5 with its floor at y = -5 (two stone stairs along its east and west walls, niche rows on its
        /// north and south walls, sarcophagi, bone heaps, an opened coffin), a broken kerb round its rim, a ring of 12
        /// columns at |x| or |z| = 8 (10 broken, 2 intact holding beam fragments), and a ceiling at 6 m with three
        /// collapsed holes (over the pit, west hall, east hall) with rubble heaps below and moon shafts through them.
        /// Start (-11, 0.1, -11) with two braziers; chest in the west alcove (-14.3, 3); two monster posts.
        /// </summary>
        private static void MM_Cemetery(MiniModule m)
        {
            m.wallHeight = 9f;
            m.ruin = 0.6f;
            m.plinth = false;      // the niche lining stands there
            m.footRubble = false;  // placed by hand below, clear of the lining
            m.start = m.W(-11f, 0.1f, -11f);
            float wh = m.wallHeight;
            const float pitY = -5f;
            Vector3 up = Vector3.up;

            // ---- floor: hall around a pit hole, pit floor below
            MiniBeddedHall(m, 5.5f, longRunsAlongZ: true, crack: 0.3f, tile: 1f, collider: true);
            MiniFloor(m, -5.5f, -5.5f, 5.5f, 5.5f, pitY, Floor, 0.3f);

            // ---- pit walls (ashlar) and their colliders
            Skin(m.g, m.W(-5.5f, pitY, 5.5f), Vector3.right, up, Vector3.back, 11f, 5f, 1.3f, 0.8f, Ashlar);
            Skin(m.g, m.W(-5.5f, pitY, -5.5f), Vector3.right, up, Vector3.forward, 11f, 5f, 1.3f, 0.8f, Ashlar);
            Skin(m.g, m.W(5.5f, pitY, -5.5f), Vector3.forward, up, Vector3.left, 11f, 5f, 1.3f, 0.8f, Ashlar);
            Skin(m.g, m.W(-5.5f, pitY, -5.5f), Vector3.forward, up, Vector3.right, 11f, 5f, 1.3f, 0.8f, Ashlar);
            m.Solid("PitWallN", new Vector3(-6.0f, pitY - 0.1f, 5.5f), new Vector3(6.0f, -0.4f, 6.0f));
            m.Solid("PitWallS", new Vector3(-6.0f, pitY - 0.1f, -6.0f), new Vector3(6.0f, -0.4f, -5.5f));
            m.Solid("PitWallE", new Vector3(5.5f, pitY - 0.1f, -5.5f), new Vector3(6.0f, -0.4f, 5.5f));
            m.Solid("PitWallW", new Vector3(-6.0f, pitY - 0.1f, -5.5f), new Vector3(-5.5f, -0.4f, 5.5f));

            // niche rows on the pit's north and south walls (the stairs hide the other two)
            CemNiches(m, new Vector3(0f, pitY, 5.5f), Vector3.right, Vector3.back, -3.2f, 3.2f, 3);
            CemNiches(m, new Vector3(0f, pitY, -5.5f), Vector3.right, Vector3.forward, -3.2f, 3.2f, 3);

            // ---- two stairs: east (top at the north rim, going south) and west (top at the south rim, going north)
            for (int i = 0; i < 24; i++)
            {
                float top = -0.2f * (i + 1);
                float hiE = 5.5f - i * 0.36f, loE = hiE - 0.36f;
                MasonStep(m.g, m.W(3.4f, pitY, loE), m.W(5.5f, top, hiE), Shade(Pick(Ashlar), 1.05f), 0f);
                m.Solid("StairE", new Vector3(3.4f, pitY - 0.1f, loE), new Vector3(5.5f, top, hiE));
                float loW = -5.5f + i * 0.36f, hiW = loW + 0.36f;
                MasonStep(m.g, m.W(-5.5f, pitY, loW), m.W(-3.4f, top, hiW), Shade(Pick(Ashlar), 1.05f), 0f);
                m.Solid("StairW", new Vector3(-5.5f, pitY - 0.1f, loW), new Vector3(-3.4f, top, hiW));
            }

            // ---- pit contents
            m.Put("Sarcophagus", miniKit.sarcA, new Vector3(-1.9f, pitY, -3.4f), 90f);
            m.Solid("SarcA", new Vector3(-2.45f, pitY, -4.2f), new Vector3(-1.35f, pitY + 1.1f, -2.6f));
            m.Put("Sarcophagus", miniKit.sarcB, new Vector3(2.0f, pitY, -3.0f), 90f);
            m.Solid("SarcB", new Vector3(1.35f, pitY, -4.05f), new Vector3(2.65f, pitY + 1.15f, -1.95f));
            m.Put("Sarcophagus", miniKit.sarcC, new Vector3(-1.3f, pitY, 3.6f), 70f);
            m.Solid("SarcC", new Vector3(-2.0f, pitY, 2.8f), new Vector3(-0.6f, pitY + 1.1f, 4.4f));
            // heap of fallen ceiling under the big hole
            Rubble(m.g, m.W(-0.4f, pitY, 0f), 1.7f, 1.6f, 46, Ashlar);
            m.Solid("PitHeap", new Vector3(-1.4f, pitY, -1.0f), new Vector3(0.6f, pitY + 1.1f, 1.0f));
            // bone heaps
            Rubble(m.g, m.W(-2.5f, pitY, 0.9f), 0.7f, 0.3f, 12, Grim);
            Rubble(m.g, m.W(2.4f, pitY, -0.1f), 0.8f, 0.32f, 13, Grim);
            Rubble(m.g, m.W(0.2f, pitY, -4.2f), 0.7f, 0.3f, 12, Grim);
            Rubble(m.g, m.W(0.9f, pitY, 4.3f), 0.6f, 0.28f, 10, Grim);
            KitCoffin(m, new Vector3(1.9f, pitY, 2.7f), 0f, true);

            // ---- kerb round the pit rim (broken, with the stair entries left open)
            CemKerbRun(m, new Vector3(0f, 0f, 5.5f), Vector3.right, Vector3.forward, -5.95f, 5.95f, 3.2f, 5.95f);
            CemKerbRun(m, new Vector3(0f, 0f, -5.5f), Vector3.right, Vector3.back, -5.95f, 5.95f, -5.95f, -3.2f);
            CemKerbRun(m, new Vector3(5.5f, 0f, 0f), Vector3.forward, Vector3.right, -5.5f, 5.5f, 99f, 99f);
            CemKerbRun(m, new Vector3(-5.5f, 0f, 0f), Vector3.forward, Vector3.left, -5.5f, 5.5f, 99f, 99f);

            // ---- niche walls round the hall (gaps at the doorways E z-+8, N x-+8 and W z-+8 (owner, 2 Dec 2026: no dead-end rooms); west alcove)
            CemNiches(m, new Vector3(15.5f, 0f, 0f), Vector3.forward, Vector3.left, -15f, -9.8f, 4);
            CemNiches(m, new Vector3(15.5f, 0f, 0f), Vector3.forward, Vector3.left, -6.2f, 5.8f, 4);
            CemNiches(m, new Vector3(15.5f, 0f, 0f), Vector3.forward, Vector3.left, 10.2f, 15f, 4);
            CemNiches(m, new Vector3(0f, 0f, 15.5f), Vector3.right, Vector3.back, -15f, -9.8f, 4);
            CemNiches(m, new Vector3(0f, 0f, 15.5f), Vector3.right, Vector3.back, -6.2f, 5.8f, 4);
            CemNiches(m, new Vector3(0f, 0f, 15.5f), Vector3.right, Vector3.back, 10.2f, 15f, 4);
            CemNiches(m, new Vector3(0f, 0f, -15.5f), Vector3.right, Vector3.forward, -15f, 15f, 4);
            CemNiches(m, new Vector3(-15.5f, 0f, 0f), Vector3.forward, Vector3.right, -15f, -9.8f, 4);
            CemNiches(m, new Vector3(-15.5f, 0f, 0f), Vector3.forward, Vector3.right, -6.2f, 1.8f, 4);
            CemNiches(m, new Vector3(-15.5f, 0f, 0f), Vector3.forward, Vector3.right, 4.2f, 5.8f, 4);
            CemNiches(m, new Vector3(-15.5f, 0f, 0f), Vector3.forward, Vector3.right, 10.2f, 15f, 4);
            // west alcove: a lintel over the gap, the chest below
            CemBox(m, new Vector3(-15.5f, 0f, 0f), Vector3.forward, Vector3.right, 1.6f, 4.4f, 0f, 0.5f, 2.3f, 2.7f, Pick(Trim));
            m.Solid("AlcoveLintel", new Vector3(-15.5f, 2.3f, 1.6f), new Vector3(-15.0f, 2.7f, 4.4f));
            m.Chest(new Vector3(-14.3f, 0f, 3.0f));

            // ---- colonnade: 12 columns on the square ring at 8 m (2.5 m outside the pit rim), most of them broken
            float[] px = { -8f, -2.7f, 2.7f, 8f, 8f, 8f, 8f, 2.7f, -2.7f, -8f, -8f, -8f };
            float[] pz = { -8f, -8f, -8f, -8f, -2.7f, 2.7f, 8f, 8f, 8f, 8f, 2.7f, -2.7f };
            for (int i = 0; i < 12; i++)
            {
                if (i >= 10) { Column(m.g, m.c.x + px[i], m.c.z + pz[i]); continue; }
                CemStump(m, px[i], pz[i], R(0.6f, 2.5f));
            }
            // beam fragments cantilevered from the two intact columns
            Box(m.g, m.W(-8.22f, 2.4f, -3.0f), m.W(-7.78f, 2.85f, -0.2f), Pick(Trim), 0f);
            Box(m.g, m.W(-8.22f, 2.4f, 0.9f), m.W(-7.78f, 2.85f, 3.0f), Pick(Trim), 0f);
            Block(m.g, m.W(-7.4f, 0.2f, 0.4f), new Vector3(0.45f, 0.4f, 1.5f), Quaternion.Euler(0f, 12f, 0f), Pick(Trim), 0f);
            m.Solid("FallenBeam", new Vector3(-7.9f, 0f, -0.45f), new Vector3(-6.9f, 0.4f, 1.25f));
            // drums lying where they fell (axis-aligned runs, away from the pit)
            CemDrums(m, -8f, -8f, 0f, 1f);
            CemDrums(m, 2.7f, -8f, 0f, -1f);
            CemDrums(m, 8f, -2.7f, 0f, -1f);
            CemDrums(m, 8f, 8f, -1f, 0f);
            CemDrums(m, -2.7f, 8f, 0f, 1f);

            // ---- ceiling at 6 m with three collapsed holes
            Rect h1 = Rect.MinMaxRect(-3.2f, -2.8f, 2.4f, 2.6f);
            Rect h2 = Rect.MinMaxRect(-12.5f, 4f, -9.5f, 7.5f);
            Rect h3 = Rect.MinMaxRect(9.5f, -3f, 12.5f, 0.5f);
            CemCeiling(m, new List<Rect> { h1, h2, h3 }, wh);
            CemHoleEdge(m, h1, wh);
            CemHoleEdge(m, h2, wh);
            CemHoleEdge(m, h3, wh);
            // heaps of fallen vault below the side holes
            Rubble(m.g, m.W(-11f, 0f, 5.75f), 1.6f, 1.3f, 40, Ashlar);
            m.Solid("HeapW", new Vector3(-12.0f, 0f, 4.75f), new Vector3(-10.0f, 1.0f, 6.75f));
            Rubble(m.g, m.W(11f, 0f, -1.25f), 1.6f, 1.3f, 40, Ashlar);
            m.Solid("HeapE", new Vector3(10.0f, 0f, -2.25f), new Vector3(12.0f, 1.0f, -0.25f));

            // ---- scattered ruin on the hall floor (low heaps need no collider), chips and moss
            float[,] heaps = { { -4f, -11f }, { 6f, -12f }, { 12.5f, -12f }, { -13f, 12f }, { 3f, 12f }, { -13.5f, -3f }, { 3.5f, -9f } };
            for (int i = 0; i < heaps.GetLength(0); i++)
                Rubble(m.g, m.W(heaps[i, 0], 0f, heaps[i, 1]), R(0.5f, 0.9f), R(0.2f, 0.3f), 12, Ashlar);
            float[,] chipBoxes = { { -14f, -14f, -4f, -6f }, { 6.5f, -14f, 14f, -4f }, { -14f, 5f, -6.5f, 14f }, { 6.5f, 5f, 12f, 14f }, { -4f, -14f, 4f, -7f }, { -4f, 7f, 4f, 14f } };
            for (int i = 0; i < chipBoxes.GetLength(0); i++)
                Chips(m.g, m.W(chipBoxes[i, 0], 0f, chipBoxes[i, 1]), m.W(chipBoxes[i, 2], 0f, chipBoxes[i, 3]), 10, Floor);
            float[,] moss = { { -14.2f, -14.2f }, { 14.2f, -14.2f }, { 14.2f, 14.2f }, { -14.2f, 14.2f }, { 5f, -14.4f }, { -3.5f, 14.4f }, { 14.4f, -2f }, { -14.4f, -3.5f } };
            for (int i = 0; i < moss.GetLength(0); i++)
                for (int k = 0; k < 3; k++)
                    Block(m.g, m.W(moss[i, 0] + R(-0.5f, 0.5f), 0.03f, moss[i, 1] + R(-0.5f, 0.5f)), new Vector3(R(0.7f, 1.4f), 0.06f, R(0.6f, 1.2f)), Quaternion.Euler(0f, R(0f, 360f), 0f), Pick(Moss), 0f);

            Vector3 hallMin = new Vector3(-15.5f, -0.4f, -15.5f), hallMax = new Vector3(15.5f, 8.9f, 15.5f);
            Vector3 pitMin = new Vector3(-5.6f, -5.4f, -5.6f), pitMax = new Vector3(5.6f, 8.9f, 5.6f);

            // ---- light sources (each registers its own lamp): braziers by the start, candle groups, wall torches, lanterns, crystals
            KitBrazier(m, new Vector3(-9.2f, 0f, -12.8f), hallMin, hallMax);
            KitBrazier(m, new Vector3(-12.8f, 0f, -9.2f), hallMin, hallMax);
            float[,] candles = { { 14.2f, -3.8f }, { 14.2f, 2.6f }, { -14.2f, -3.5f }, { -14.2f, 9.5f }, { 3.0f, -14.2f }, { 11.0f, -14.2f } };
            for (int i = 0; i < candles.GetLength(0); i++)
            {
                float cx = candles[i, 0], cz = candles[i, 1];
                KitCandles(m, new Vector3(cx, 0.04f, cz), 0.2f, 5,
                    new Vector3(Mathf.Max(-15.5f, cx - 3.5f), -0.4f, Mathf.Max(-15.5f, cz - 3.5f)),
                    new Vector3(Mathf.Min(15.5f, cx + 3.5f), 3.6f, Mathf.Min(15.5f, cz + 3.5f)));
            }
            // torches on the wall faces above the niche rows (lining top 3.2 m)
            KitWallTorch(m, new Vector3(15.5f, 4.0f, -12.2f), 90f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(15.5f, 4.0f, 1.0f), 90f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(-12.2f, 6.4f, 15.5f), 0f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(4.5f, 4.0f, 15.5f), 0f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(-3.5f, 4.0f, -15.5f), 180f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(8.5f, 4.0f, -15.5f), 180f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(-15.5f, 4.0f, -5.5f), 270f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(-15.5f, 6.4f, 11.0f), 270f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(15.5f, 6.5f, -4.0f), 90f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(15.5f, 6.5f, 11.5f), 90f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(-8.0f, 6.5f, -15.5f), 180f, hallMin, hallMax);
            KitWallTorch(m, new Vector3(4.0f, 6.5f, -15.5f), 180f, hallMin, hallMax);
            // lanterns on chains from the ceiling beside the big hole, hanging over the pit
            KitHangingLantern(m, new Vector3(-4.3f, 3.2f, -3.9f), new Vector3(-4.3f, wh, -3.9f), pitMin, pitMax);
            KitHangingLantern(m, new Vector3(3.7f, 3.2f, 3.9f), new Vector3(3.7f, wh, 3.9f), pitMin, pitMax);
            KitHangingLantern(m, new Vector3(-4.2f, 3.2f, 3.9f), new Vector3(-4.2f, wh, 3.9f), pitMin, pitMax);
            // cold glow crystals in the pit corners
            KitGlowCrystal(m, new Vector3(3.9f, pitY, -4.4f), 0.9f, pitMin, new Vector3(5.6f, 0.6f, 5.6f));
            KitGlowCrystal(m, new Vector3(-4.1f, pitY, 4.4f), 0.9f, pitMin, new Vector3(5.6f, 0.6f, 5.6f));

            // ---- columbarium furnishing: coffins by the rim, urns and bone piles at the niche walls
            KitCoffin(m, new Vector3(-6.9f, 0f, 4.5f), 0f, false);
            KitCoffin(m, new Vector3(7.0f, 0f, -1.2f), 0f, true);
            KitCoffin(m, new Vector3(0f, 0f, -7.0f), 90f, false);
            float[,] urns = { { 14.2f, -13.2f }, { 14.2f, -0.5f }, { -14.2f, -4.9f }, { 6.5f, -14.2f }, { 13f, 14.2f } };
            for (int i = 0; i < urns.GetLength(0); i++)
                KitUrnCluster(m, new Vector3(urns[i, 0], 0f, urns[i, 1]), 0.45f, 3);
            float[,] piles = { { 14.3f, -11.2f }, { 14.3f, 4.8f }, { -14.3f, -1f }, { -14.3f, 13f }, { -12f, 14.3f }, { 9.5f, -14.3f }, { 0f, -14.3f } };
            for (int i = 0; i < piles.GetLength(0); i++)
                KitBonePile(m, new Vector3(piles[i, 0], 0.03f, piles[i, 1]), 0.5f);
            // gravedigger's corner on the south wall near the start
            KitCart(m, new Vector3(-6.2f, 0f, -13.6f), 20f);
            KitSack(m, new Vector3(-8.0f, 0f, -14.4f), 30f);
            KitSack(m, new Vector3(-8.6f, 0f, -13.7f), 80f);
            KitSack(m, new Vector3(-8.1f, 0f, -13.3f), 10f);
            KitCrate(m, new Vector3(-4.2f, 0f, -14.4f), 0f, 1f, true);
            KitBench(m, new Vector3(-2.0f, 0f, -14.4f), 0f);
            KitBarrel(m, new Vector3(-9.0f, 0f, -14.7f), 0f, true, false);

            CemGallery(m, hallMin, hallMax);

            // ---- monsters
            m.Post(new Vector3(9.5f, 0f, 5.5f), -90f, "Post_East");
            m.Post(new Vector3(-11f, 0f, 9.6f), 90f, "Post_West");   // beside the W z+8 doorway, clear of the gallery pier

            // ---- light
            // moonlight through the roof holes (the only source-less lamps)
            Vector3 moon = new Vector3(0.24f, 1.29f, 1.61f);
            m.Lamp(new Vector3(-0.4f, 8.0f, 0f), new Vector3(0.35f, 1.0f, 1.45f), 0.10f, 0f, pitMin, pitMax);
            m.Lamp(new Vector3(-11f, 8.2f, 5.75f), moon, 0.16f, 0f, new Vector3(-15.5f, -0.4f, 0f), new Vector3(-6.5f, 8.9f, 12f));
            m.Lamp(new Vector3(11f, 8.2f, -1.25f), moon, 0.16f, 0f, new Vector3(6.5f, -0.4f, -7f), new Vector3(15.5f, 8.9f, 5f));
            m.Shaft(new Vector3(-0.4f, 2.0f, 0f), new Vector3(2.8f, 7.0f, 2.7f), Vector2.zero, 0.16f);
            m.Shaft(new Vector3(-11f, 4.5f, 5.75f), new Vector3(1.5f, 4.5f, 1.8f), Vector2.zero, 0.15f);
            m.Shaft(new Vector3(11f, 4.5f, -1.25f), new Vector3(1.5f, 4.5f, 1.8f), Vector2.zero, 0.15f);
            CemDetails(m);
        }

        // ------------------------------------------------------------------ detail pass

        private static void CemDetails(MiniModule m)
        {
            Vector3 hallMin = new Vector3(-15.5f, -0.4f, -15.5f), hallMax = new Vector3(15.5f, 8.9f, 15.5f);
            const float pitY = -5f, gy = 4.2f;
            Vector3 nE = Vector3.left, nW = Vector3.right, nN = Vector3.back, nS = Vector3.forward;

            // ---- light first: braziers and candelabra in the dark middle of the hall
            KitBrazier(m, new Vector3(11.5f, 0f, -5.5f), hallMin, hallMax);
            KitBrazier(m, new Vector3(-11.5f, 0f, 0.5f), hallMin, hallMax);
            KitBrazier(m, new Vector3(1.5f, 0f, 10.8f), hallMin, hallMax);
            KitBrazier(m, new Vector3(10f, 0f, 10.5f), hallMin, hallMax);
            KitCandelabrum(m, new Vector3(5.5f, 0f, -9.8f), hallMin, hallMax);
            KitCandelabrum(m, new Vector3(-4.8f, 0f, -9.5f), hallMin, hallMax);
            KitCandelabrum(m, new Vector3(-8f, 0f, 11f), hallMin, hallMax);
            KitCandelabrum(m, new Vector3(6.8f, 0f, 5.2f), hallMin, hallMax);

            // ---- walls above the niche rows: cracks, bare sconces, friezes, runes
            DetWallCracks(m, new Vector3(15.5f, 3.5f, -12f), nE, 5f, 4.5f, 2);
            DetWallCracks(m, new Vector3(15.5f, 3.5f, -2f), nE, 5f, 4.5f, 3);
            DetWallCracks(m, new Vector3(15.5f, 3.5f, 3f), nE, 4f, 4.5f, 2);
            DetWallCracks(m, new Vector3(-9f, 6.2f, 15.5f), nN, 10f, 2.6f, 3);
            DetWallCracks(m, new Vector3(4f, 3.5f, 15.5f), nN, 5f, 4.5f, 2);
            DetWallCracks(m, new Vector3(-15.5f, 6.2f, 10f), nW, 8f, 2.6f, 2);
            DetWallCracks(m, new Vector3(-15.5f, 3.5f, -3f), nW, 6f, 4.5f, 2);
            DetWallCracks(m, new Vector3(-9f, 3.5f, -15.5f), nS, 6f, 4.5f, 2);
            DetWallCracks(m, new Vector3(4f, 3.5f, -15.5f), nS, 6f, 4.5f, 2);
            DetFrieze(m, new Vector3(15.5f, 0f, 0f), nE, 28f, 3.4f, false);
            DetFrieze(m, new Vector3(0f, 0f, -15.5f), nS, 28f, 3.4f, true);
            DetCarvedRunes(m, new Vector3(-15.5f, 0.3f, 3f), nW, 2.0f, 1.9f);
            DetEmptySconce(m, new Vector3(15.5f, 4f, 6.5f), nE);
            DetEmptySconce(m, new Vector3(-12f, 4f, -15.5f), nS);
            DetEmptySconce(m, new Vector3(13f, 4f, -15.5f), nS);
            DetEmptySconce(m, new Vector3(-15.5f, 4f, -12f), nW);
            DetEmptySconce(m, new Vector3(11f, 4f, 15.5f), nN);

            // ---- water seeping down the niche walls: salt streaks and moss on the lining fronts, puddles at their feet
            DetSaltStain(m, new Vector3(15f, 0.4f, -2.5f), nE, 3f, 3.2f);
            DetSaltStain(m, new Vector3(-15f, 0.4f, -12.4f), nW, 3f, 3.2f);   // off the W z-8 doorway
            DetSaltStain(m, new Vector3(5f, 0.4f, -15f), nS, 3f, 3.2f);
            DetSaltStain(m, new Vector3(-12.5f, 0.4f, 15f), nN, 3f, 3.2f);
            DetMossWall(m, new Vector3(15f, 0f, -2.5f), nE, 3f, 1.2f);
            DetMossWall(m, new Vector3(-15f, 0f, -4.4f), nW, 3f, 1.2f);
            DetMossWall(m, new Vector3(5f, 0f, -15f), nS, 3f, 1.2f);
            DetMossWall(m, new Vector3(-12.5f, 0f, 15f), nN, 3f, 1.2f);
            DetMossFloor(m, new Vector3(14.1f, 0f, -2.5f), 0.8f);
            DetMossFloor(m, new Vector3(5f, 0f, -14.1f), 0.8f);
            DetPuddle(m, new Vector3(13.9f, 0f, -2.5f), 1.2f, 0.8f);
            DetPuddle(m, new Vector3(-8.8f, 0f, 5.7f), 1.4f, 1.2f);
            DetPuddle(m, new Vector3(11f, 0f, 1.4f), 1.2f, 1.0f);
            DetPuddle(m, new Vector3(-0.4f, pitY, -2.4f), 1.4f, 1.0f);
            DetPuddle(m, new Vector3(0.2f, pitY, 2.2f), 1.0f, 1.0f);
            DetIronGrate(m, new Vector3(8.5f, 0f, -11f), 1.0f, 0.8f);
            DetIronGrate(m, new Vector3(-1f, 0f, 11f), 1.0f, 0.8f);

            // ---- pit walls
            DetSaltStain(m, new Vector3(5.5f, pitY, -4.3f), nE, 2.4f, 4.8f);
            DetSaltStain(m, new Vector3(-5.5f, pitY, 4.3f), nW, 2.4f, 4.8f);
            DetWallCracks(m, new Vector3(5.5f, pitY, -4.3f), nE, 2.4f, 4.5f, 2);
            DetWallCracks(m, new Vector3(-5.5f, pitY, 4.3f), nW, 2.4f, 4.5f, 2);
            DetMissingBricks(m, new Vector3(5.5f, pitY, -4.3f), nE, 2.4f, 3.5f, 2);
            DetMissingBricks(m, new Vector3(-5.5f, pitY, 4.3f), nW, 2.4f, 3.5f, 2);
            DetMossFloor(m, new Vector3(-2.9f, pitY, -0.4f), 0.6f);

            // ---- foot debris, floor scatter, the alcove
            DetWallBaseDebris(m, new Vector3(15f, 0f, -1f), nE, 6f);
            DetWallBaseDebris(m, new Vector3(-12.5f, 0f, 15f), nN, 4f);
            DetWallBaseDebris(m, new Vector3(-15f, 0f, -12.6f), nW, 4f);
            DetWallBaseDebris(m, new Vector3(2f, 0f, -15f), nS, 6f);
            DetWallBaseDebris(m, new Vector3(-9f, gy, 15f), nN, 8f);
            DetFloorDebris(m, new Vector3(6f, 0f, -14.5f), new Vector3(14f, 0f, -11f), 1.5f);
            DetFloorDebris(m, new Vector3(-5f, 0f, -14.5f), new Vector3(5f, 0f, -10.5f), 1.2f);
            DetFloorDebris(m, new Vector3(-14.5f, gy, 12.4f), new Vector3(-3f, gy, 13.5f), 1.0f);

            // ---- ceilings: roots through the holes, dripstone under the gallery, webs in the corners
            DetRoots(m, new Vector3(-9.3f, 9f, 5.75f), 5f, 3);
            DetRoots(m, new Vector3(2.6f, 9f, 0f), 5f, 3);
            DetRoots(m, new Vector3(9.3f, 9f, -1.25f), 5f, 2);
            DetStalactites(m, new Vector3(-14f, 3.8f, 10.9f), 1.0f, 3);
            DetStalactites(m, new Vector3(-7f, 3.8f, 14f), 1.5f, 3);
            DetWebStrands(m, new Vector3(-5f, 9f, 15.5f), nN, Vector3.down, 1.6f);
            DetWebStrands(m, new Vector3(-15.5f, 8f, 15.5f), nW, nN, 1.6f);
            DetWebStrands(m, new Vector3(-12.5f, 3.8f, 15.5f), nN, Vector3.down, 1.0f);
            DetWebStrands(m, new Vector3(-15.5f, 3.8f, 11.2f), nW, Vector3.down, 1.0f);

            // ---- story: a dead grave robber with his pack leaning on a stump at the pit's south rim, an offering shrine at
            //      the north niche wall, rat nests on the gallery and in the pit
            DetDeadAdventurer(m, new Vector3(-2.7f, 0f, -7.29f), 0f, false);
            DetOfferingShrine(m, new Vector3(-4.2f, 0f, 15f), 180f, new Vector3(-7.5f, -0.4f, 11f), new Vector3(-1.5f, 3.7f, 15.5f));
            DetRatNest(m, new Vector3(-3f, gy, 14.5f));
            DetRatNest(m, new Vector3(-3f, pitY, -4.4f));
        }

        // ------------------------------------------------------------------ Cem helpers

        /// <summary>
        /// Upper level: an L-shaped ossuary gallery with its slab top at y = 4.2: north arm x -15.5..-1.625, z 12..15.5, west arm
        /// x -15.5..-12, z 6.4..12 (its south end is the collapsed section). Piers carry it, a broken rail guards the open edges,
        /// one stair (hall floor to gallery) runs along the north wall at x -1.625..3.125, z 13.2..15.0.
        /// </summary>
        private static void CemGallery(MiniModule m, Vector3 boxMin, Vector3 boxMax)
        {
            const float gy = 4.2f, under = 3.8f;
            MiniFloor(m, -15.5f, 12f, -1.625f, 15.5f, gy, Floor, 0.25f);
            MiniCeiling(m, -15.5f, 12f, -1.625f, 15.5f, under, 1.8f);
            MiniFloor(m, -15.5f, 6.4f, -12f, 12f, gy, Floor, 0.25f);
            MiniCeiling(m, -15.5f, 6.4f, -12f, 12f, under, 1.8f);
            // fascia on the open edges (the south end of the west arm is broken off)
            CemBox(m, Vector3.zero, Vector3.right, Vector3.forward, -12f, -1.625f, 11.85f, 12f, under, gy - 0.05f, Pick(Trim));
            CemBox(m, Vector3.zero, Vector3.forward, Vector3.right, 12f, 13.2f, -1.625f, -1.475f, under, gy - 0.05f, Pick(Trim));
            CemBox(m, Vector3.zero, Vector3.forward, Vector3.right, 6.4f, 11.85f, -12f, -11.85f, under, gy - 0.05f, Pick(Trim));
            CemBox(m, Vector3.zero, Vector3.right, Vector3.forward, -15.5f, -13.8f, 6.25f, 6.4f, under, gy - 0.05f, Pick(Trim));
            Block(m.g, m.W(-14.5f, 3.55f, 6.0f), new Vector3(0.9f, 0.3f, 0.6f), Quaternion.Euler(20f, 25f, 35f), Pick(Ashlar), 0f);
            Block(m.g, m.W(-12.9f, 3.65f, 6.2f), new Vector3(0.6f, 0.25f, 0.5f), Quaternion.Euler(-25f, 70f, 10f), Pick(Ashlar), 0f);
            // piers with capitals
            float[,] piers = { { -10f, 11.75f }, { -5f, 11.75f }, { -2.3f, 11.75f }, { -12.2f, 10.3f } };
            for (int i = 0; i < piers.GetLength(0); i++)
            {
                float px = piers[i, 0], pz = piers[i, 1];
                Box(m.g, m.W(px - 0.25f, 0f, pz - 0.25f), m.W(px + 0.25f, 3.55f, pz + 0.25f), Pick(Ashlar), 0f);
                Box(m.g, m.W(px - 0.35f, 3.55f, pz - 0.35f), m.W(px + 0.35f, under, pz + 0.35f), Pick(Trim), 0f);
                m.Solid("GalleryPier", new Vector3(px - 0.28f, 0f, pz - 0.28f), new Vector3(px + 0.28f, under, pz + 0.28f));
            }
            // the collapsed section: fallen slab pieces and a heap below
            Rubble(m.g, m.W(-13.4f, 0f, 5.6f), 1.1f, 0.9f, 28, Ashlar);
            m.Solid("GalleryHeap", new Vector3(-14.2f, 0f, 4.7f), new Vector3(-12.6f, 0.8f, 6.5f));
            Block(m.g, m.W(-14.0f, 0.2f, 4.3f), new Vector3(1.1f, 0.4f, 0.8f), Tumble(14f), Pick(Ashlar), 0f);
            // stair: tread edges at x = k*0.25 + 0.125 along the axis, risers 0.2, 20 steps with tops 4.0 .. 0.2
            for (int j = 0; j < 20; j++)
            {
                float x0 = -1.625f + 0.25f * j, x1 = x0 + 0.25f, top = gy - 0.2f * (j + 1);
                MasonStep(m.g, m.W(x0, 0f, 13.2f), m.W(x1, top, 15.0f), Shade(Pick(Ashlar), 1.05f), 0f);
                m.Solid("GalleryStair", new Vector3(x0, -0.1f, 13.2f), new Vector3(x1, top, 15.0f));
                Box(m.g, m.W(x0, top, 13.2f), m.W(x1, top + 0.85f, 13.4f), Pick(Ashlar), 0f);
                m.Solid("GalleryStairWall", new Vector3(x0, top, 13.2f), new Vector3(x1, top + 0.85f, 13.4f));
            }
            // rails (continuous low kerb, broken balusters above) on the open edges
            CemRail(m, new Vector3(0f, gy, 12f), Vector3.right, Vector3.forward, -11.8f, -1.95f);
            CemRail(m, new Vector3(-12f, gy, 0f), Vector3.forward, Vector3.left, 6.6f, 11.9f);
            CemRail(m, new Vector3(-1.625f, gy, 0f), Vector3.forward, Vector3.left, 12f, 13.2f);
            // niche rows on the gallery walls
            CemNiches(m, new Vector3(0f, gy, 15.5f), Vector3.right, Vector3.back, -15f, -2.5f, 2);
            CemNiches(m, new Vector3(-15.5f, gy, 0f), Vector3.forward, Vector3.right, 8f, 15f, 2);
            // furnishing
            KitBonePile(m, new Vector3(-13.5f, gy + 0.03f, 14.3f), 0.5f);
            KitBonePile(m, new Vector3(-4.5f, gy + 0.03f, 14.3f), 0.5f);
            KitBonePile(m, new Vector3(-14.3f, gy + 0.03f, 7.6f), 0.5f);
            KitUrnCluster(m, new Vector3(-11.5f, gy, 14.3f), 0.45f, 3);
            KitUrnCluster(m, new Vector3(-7.5f, gy, 14.3f), 0.45f, 3);
            KitUrnCluster(m, new Vector3(-14.2f, gy, 12.8f), 0.4f, 2);
            KitCoffin(m, new Vector3(-14.2f, gy, 9.5f), 0f, true);
            KitCandles(m, new Vector3(-6.0f, gy + 0.04f, 13.6f), 0.2f, 5, new Vector3(-9.5f, 3.9f, 10.1f), new Vector3(-2.5f, 7.6f, 15.5f));
            KitCandles(m, new Vector3(-14.1f, gy + 0.04f, 11.2f), 0.2f, 5, new Vector3(-15.5f, 3.9f, 7.7f), new Vector3(-10.6f, 7.6f, 15.5f));
        }

        /// <summary>A low continuous kerb with broken balusters on top, along an open slab edge (frame O on the edge at slab level, n inward).</summary>
        private static void CemRail(MiniModule m, Vector3 O, Vector3 a, Vector3 n, float s0, float s1)
        {
            CemBox(m, O, a, n, s0, s1, 0f, 0.3f, 0f, 0.3f, Pick(Ashlar));
            m.Solid("RailBase", O + a * s0, O + a * s1 + n * 0.3f + Vector3.up * 0.3f);
            for (float s = s0; s < s1 - 0.05f;)
            {
                float len = Mathf.Min(R(0.5f, 1.0f), s1 - s);
                if (R(0f, 1f) < 0.62f)
                {
                    float h = R(0.65f, 1.0f);
                    Color32 cap = Pick(Trim);
                    if (miniRaidLook)
                    {
                        Vector3 p = m.W(O+a*s+ n*.04f+Vector3.up*.3f);
                        Vector3 q = m.W(O+a*(s+len)+ n*.26f+Vector3.up*(.3f+h));
                        Parapet(m.g,Vector3.Min(p,q),Vector3.Max(p,q),cap);
                    }
                    else CemBox(m, O, a, n, s, s + len, .04f, .26f, .3f, .3f + h, cap);
                    m.Solid("Rail", O + a * s + n * 0.04f + Vector3.up * 0.3f, O + a * (s + len) + n * 0.26f + Vector3.up * (0.3f + h));
                }
                s += len;
            }
        }

        /// <summary>Unchamfered box between two points given in a wall frame (origin O, along a, inward n), local module coordinates.</summary>
        private static void CemBox(MiniModule m, Vector3 O, Vector3 a, Vector3 n, float s0, float s1, float d0, float d1, float y0, float y1, Color32 col)
        {
            if (Mathf.Abs(s1 - s0) < 0.001f) return;
            Vector3 p = m.W(O + a * s0 + n * d0 + Vector3.up * y0), q = m.W(O + a * s1 + n * d1 + Vector3.up * y1);
            Box(m.g, Vector3.Min(p, q), Vector3.Max(p, q), col, 0f);
        }

        /// <summary>
        /// A 0.5 m deep lining of grave niches standing in front of a wall. Frame: O = point on the wall face at floor level,
        /// a = along the wall, n = into the room; the run covers s0..s1. Cells 0.5 m high, tiers every 0.7 m from 0.4 m; about
        /// 36% of the plates are broken (some with bones in the dark recess), 12% cracked.
        /// </summary>
        private static void CemNiches(MiniModule m, Vector3 O, Vector3 a, Vector3 n, float s0, float s1, int tiers)
        {
            float len = s1 - s0;
            int nb = Mathf.FloorToInt((len - 0.2f) / 0.9f);
            if (nb < 1) return;
            float pitch = (len - 0.2f) / nb, w = pitch - 0.2f, top = 0.4f + 0.7f * tiers;
            Vector3 up = Vector3.up;
            var foundation = Shade(Pick(Ashlar), .9f);
            if (miniRaidLook)
            {
                for (int j = 0; j < nb; j++)
                    CarvedSlab(m, O, a, n, s0 + j * pitch, j == nb - 1 ? s1 : s0 + (j + 1) * pitch,
                        0, .5f, 0, .4f, foundation, Sill);
            }
            else CemBox(m, O, a, n, s0, s1, 0f, .5f, 0f, .4f, foundation);
            for (int k = 0; k <= nb; k++)
            {
                float x = s0 + k * pitch;
                Color32 pier = Shade(Pick(Ashlar), .95f);
                if (!miniRaidLook) CemBox(m, O, a, n, x, x+.2f, 0f, .5f, .4f, top, pier);
                else for (int t = 0; t < tiers; t++)
                {
                    float y = .4f + t * .7f;
                    CarvedSlab(m,O,a,n,x,x+.2f,0,.457f,y,y+.5f,pier,Flutes);
                    CarvedSlab(m,O,a,n,x,x+.2f,0,.5f,y+.5f,y+.7f,pier,GateRose);
                }
            }
            for (int j = 0; j < nb; j++)
            {
                float c0 = s0 + j * pitch + 0.2f, c1 = c0 + w, cm = (c0 + c1) * 0.5f;
                for (int t = 0; t < tiers; t++)
                {
                    float y0 = 0.4f + 0.7f * t;
                    Color32 lintel = Shade(Pick(Ashlar), .9f);
                    if (miniRaidLook)
                    {
                        CarvedSlab(m,O,a,n,c0,c1,0,.44f,y0+.5f,y0+.62f,lintel,t == tiers-1 ? LeafCourse : Sill);
                        CarvedSlab(m,O,a,n,c0,c1,0,.5f,y0+.62f,y0+.7f,lintel,Beads);
                    }
                    else CemBox(m, O, a, n, c0, c1, 0f, .5f, y0 + .5f, y0 + .7f, lintel);
                    // dark back of the cell
                    m.g.Quad(m.W(O + a * c0 + n * 0.06f + up * y0), m.W(O + a * c1 + n * 0.06f + up * y0),
                        m.W(O + a * c1 + n * 0.06f + up * (y0 + 0.5f)), m.W(O + a * c0 + n * 0.06f + up * (y0 + 0.5f)), n, Shade(Pick(Niche), 0.45f));
                    // The seals and broken fragments move with the lid. Keep the outer sill on the solid.
                    Vector3 lid = miniRaidLook ? O - n*.23f : O;
                    Color32 plate = Shade(Pick(Trim), 0.78f);
                    float r = R(0f, 1f);
                    if (r < 0.52f)
                    {
                        if (miniRaidLook)
                            CarvedSlab(m, lid, a, n, c0 + .02f, c1 - .02f, .40f, .48f, y0 + .03f, y0 + .47f,
                                plate, j % 3 == 2 ? VotiveRose : Tablet);
                        else CemBox(m, O, a, n, c0 + .02f, c1 - .02f, .40f, .48f, y0 + .03f, y0 + .47f, plate);
                        // Family seals vary by burial bay. Keep the broken and open bays empty.
                        if (miniRaidLook && j % 3 != 2)
                        {
                            var centre = lid + a * cm + n * .48f + up * (y0 + .25f);
                            int inscription = 14 + (j + 3 * t + Mathf.Abs(Mathf.RoundToInt(s0))) % 8;
                            InscribedPanel(DetFrame(m,centre,n), j % 3 == 0 ? .27f : .354f, .17f, inscription, plate);
                        }
                        else if (j % 3 != 2)
                        {
                            float wide=j%3==0 ? .12f : .19f;
                            CemBox(m,lid,a,n,cm-wide,cm+wide,.477f,.503f,y0+.17f,y0+.33f,C(89,64,43));
                            CemBox(m,lid,a,n,cm-.015f,cm+.015f,.503f,.517f,y0+.186f,y0+.314f,C(175,133,67));
                            if (j%3==0) CemBox(m,lid,a,n,cm-.066f,cm+.066f,.517f,.528f,y0+.249f,y0+.274f,C(175,133,67));
                        }
                    }
                    else if (r < 0.64f)
                    {
                        float f = c0 + 0.02f + (w - 0.04f) * R(0.35f, 0.65f);
                        CemBox(m, lid, a, n, c0 + 0.02f, f - 0.01f, 0.40f, 0.48f, y0 + 0.03f, y0 + 0.47f, plate);
                        CemBox(m, lid, a, n, f + 0.01f, c1 - 0.02f, 0.36f, 0.44f, y0, y0 + 0.43f, Shade(plate, 0.92f));
                    }
                    else
                    {
                        if (r < 0.80f)
                            CemBox(m, lid, a, n, c0 + 0.04f, c0 + 0.04f + w * R(0.35f, 0.6f), 0.40f, 0.48f, y0 + 0.03f, y0 + 0.03f + R(0.12f, 0.26f), plate);
                        if (R(0f, 1f) < 0.6f)
                        {
                            int bones = R(0f, 1f) < 0.5f ? 2 : 3;
                            for (int b = 0; b < bones; b++)
                            {
                                float s = R(0.15f, 0.22f);
                                Vector3 c = m.W(O + a * (cm + R(-0.2f, 0.2f)) + n * R(0.16f, 0.34f) + up * (y0 + s * 0.5f + 0.01f));
                                Block(m.g, c, new Vector3(s * R(1f, 1.8f), s * R(0.6f, 1f), s), Tumble(30f), Shade(Pick(Grim), 0.85f), 0f);
                            }
                        }
                        if (R(0f, 1f) < 0.25f)
                            KitSkull(m, O + a * (cm + R(-0.12f, 0.12f)) + n * 0.28f + up * (y0 + 0.01f), Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg + R(-25f, 25f), 0.85f);
                        if (R(0f, 1f) < 0.35f)
                            Chips(m.g, m.W(O + a * (cm - 0.3f) + n * 0.55f), m.W(O + a * (cm + 0.3f) + n * 0.9f), 2, Ashlar);
                    }
                }
            }
            m.Solid("Niches", O + a * s0, O + a * s1 + n * 0.5f + up * top);
        }

        /// <summary>A square-section column stump with a plinth, a broken top and a collider.</summary>
        private static void CemStump(MiniModule m, float x, float z, float h)
        {
            Vector3 b = m.W(x, 0f, z);
            Box(m.g, b + new Vector3(-0.31f, 0f, -0.31f), b + new Vector3(0.31f, 0.3f, 0.31f), Pick(Trim), 0f);
            BrokenShaft(m.g, b, 0.26f, h, Ashlar);
            m.Solid("Stump", new Vector3(x - 0.32f, 0f, z - 0.32f), new Vector3(x + 0.32f, h, z + 0.32f));
        }

        /// <summary>Three drums lying from beside a stump along an axis direction (dx, dz), with one box collider.</summary>
        private static void CemDrums(MiniModule m, float x, float z, float dx, float dz)
        {
            Vector3 dir = new Vector3(dx, 0f, dz);
            Vector3 start = m.W(x + dx * 0.6f, 0f, z + dz * 0.6f);
            FallenDrums(m.g, start, dir, 0.28f, 0.9f, 3, Ashlar);
            float x0 = x + dx * 0.5f, z0 = z + dz * 0.5f, x1 = x + dx * 3.9f, z1 = z + dz * 3.9f;
            m.Solid("Drums", new Vector3(Mathf.Min(x0, x1) - 0.5f, 0f, Mathf.Min(z0, z1) - 0.5f), new Vector3(Mathf.Max(x0, x1) + 0.5f, 0.56f, Mathf.Max(z0, z1) + 0.5f));
        }

        /// <summary>Low broken kerb with a few taller balusters along one side of the pit; run in frame (O, a, n outward). A gap [gapLo, gapHi] is kept open.</summary>
        private static void CemKerbRun(MiniModule m, Vector3 O, Vector3 a, Vector3 n, float s0, float s1, float gapLo, float gapHi)
        {
            for (float s = s0; s < s1 - 0.05f;)
            {
                float len = Mathf.Min(R(0.7f, 1.4f), s1 - s);
                bool inGap = s + len > gapLo && s < gapHi;
                if (!inGap && R(0f, 1f) > 0.38f)
                {
                    float h = R(0f, 1f) < 0.2f ? R(0.8f, 1.0f) : R(0.35f, 0.5f);
                    float d1 = h > 0.6f ? 0.4f : 0.45f;
                    CemBox(m, O, a, n, s, s + len, 0f, d1, 0f, h, Pick(Trim));
                    m.Solid("Kerb", O + a * s, O + a * (s + len) + n * d1 + Vector3.up * h);
                }
                s += len;
            }
        }

        /// <summary>An opened coffin on the floor: floor board, sides, ends, a lid thrown aside, bones inside. Collider included.</summary>
        private static void CemCoffin(MiniModule m, float x, float y, float z)
        {
            float hx = 0.45f, hz = 1.0f;
            Box(m.g, m.W(x - hx, y + 0.02f, z - hz), m.W(x + hx, y + 0.1f, z + hz), Shade(Oak, R(0.9f, 1.1f)), 0f);
            Box(m.g, m.W(x - hx, y + 0.1f, z - hz), m.W(x - hx + 0.06f, y + 0.4f, z + hz), Shade(Oak, R(0.9f, 1.1f)), 0f);
            Box(m.g, m.W(x + hx - 0.06f, y + 0.1f, z - hz), m.W(x + hx, y + 0.4f, z + hz), Shade(Oak, R(0.9f, 1.1f)), 0f);
            Box(m.g, m.W(x - hx + 0.06f, y + 0.1f, z - hz), m.W(x + hx - 0.06f, y + 0.4f, z - hz + 0.06f), Shade(Oak, R(0.9f, 1.1f)), 0f);
            Box(m.g, m.W(x - hx + 0.06f, y + 0.1f, z + hz - 0.06f), m.W(x + hx - 0.06f, y + 0.4f, z + hz), Shade(Oak, R(0.9f, 1.1f)), 0f);
            Block(m.g, m.W(x + 0.55f, y + 0.18f, z - 0.2f), new Vector3(0.9f, 0.07f, 1.9f), Quaternion.Euler(10f, 24f, 14f), Shade(Oak, R(0.9f, 1.1f)), 0f);
            for (int i = 0; i < 4; i++)
            {
                float s = R(0.12f, 0.2f);
                Block(m.g, m.W(x + R(-0.25f, 0.25f), y + 0.14f + s * 0.5f, z + R(-0.7f, 0.7f)), new Vector3(s * R(1.2f, 2.2f), s * 0.7f, s), Tumble(30f), Shade(Pick(Grim), 0.85f), 0f);
            }
            m.Solid("Coffin", new Vector3(x - hx - 0.1f, y, z - hz - 0.1f), new Vector3(x + hx + 0.35f, y + 0.4f, z + hz + 0.1f));
        }

        /// <summary>Flat ceiling at <paramref name="y"/> with rectangular holes (local x/z rects, disjoint in x).</summary>
        private static void CemCeiling(MiniModule m, List<Rect> holes, float y)
        {
            var xs = new List<float> { -15.5f, 15.5f };
            foreach (Rect h in holes) { xs.Add(h.xMin); xs.Add(h.xMax); }
            xs.Sort();
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                float xa = xs[i], xb = xs[i + 1];
                if (xb - xa < 0.02f) continue;
                var cuts = new List<Vector2>();
                foreach (Rect h in holes)
                    if (h.xMin <= xa + 0.001f && h.xMax >= xb - 0.001f) cuts.Add(new Vector2(h.yMin, h.yMax));
                cuts.Sort((p, q) => p.x.CompareTo(q.x));
                float zc = -15.5f;
                foreach (Vector2 c in cuts)
                {
                    if (c.x - zc > 0.05f) MiniCeiling(m, xa, zc, xb, c.x, y, 1.8f);
                    zc = Mathf.Max(zc, c.y);
                }
                if (15.5f - zc > 0.05f) MiniCeiling(m, xa, zc, xb, 15.5f, y, 1.8f);
            }
        }

        /// <summary>Ragged thickness round a ceiling hole: broken stones hanging from its rim.</summary>
        private static void CemHoleEdge(MiniModule m, Rect r, float y)
        {
            for (float x = r.xMin - 0.4f; x < r.xMax + 0.4f - 0.05f;)
            {
                float len = Mathf.Min(R(0.6f, 1.2f), r.xMax + 0.4f - x);
                if (R(0f, 1f) > 0.25f)
                {
                    float lo = y - R(0.3f, 0.6f);
                    Box(m.g, m.W(x, lo, r.yMin - R(0.3f, 0.45f)), m.W(x + len, y + 0.05f, r.yMin), Pick(Ashlar), 0f);
                }
                if (R(0f, 1f) > 0.25f)
                {
                    float lo = y - R(0.3f, 0.6f);
                    Box(m.g, m.W(x, lo, r.yMax), m.W(x + len, y + 0.05f, r.yMax + R(0.3f, 0.45f)), Pick(Ashlar), 0f);
                }
                x += len;
            }
            for (float z = r.yMin; z < r.yMax - 0.05f;)
            {
                float len = Mathf.Min(R(0.6f, 1.2f), r.yMax - z);
                if (R(0f, 1f) > 0.25f)
                {
                    float lo = y - R(0.3f, 0.6f);
                    Box(m.g, m.W(r.xMin - R(0.3f, 0.45f), lo, z), m.W(r.xMin, y + 0.05f, z + len), Pick(Ashlar), 0f);
                }
                if (R(0f, 1f) > 0.25f)
                {
                    float lo = y - R(0.3f, 0.6f);
                    Box(m.g, m.W(r.xMax, lo, z), m.W(r.xMax + R(0.3f, 0.45f), y + 0.05f, z + len), Pick(Ashlar), 0f);
                }
                z += len;
            }
        }

        /// <summary>A few melted candle stubs on the floor at local (x, z).</summary>
        private static void CemCandles(MiniModule m, float x, float z)
        {
            Color32 wax = Shade(Pick(Trim), 1.2f);
            for (int i = 0; i < 3; i++)
            {
                float cx = x + R(-0.25f, 0.25f), cz = z + R(-0.25f, 0.25f), h = R(0.08f, 0.16f);
                Box(m.g, m.W(cx - 0.035f, 0.03f, cz - 0.035f), m.W(cx + 0.035f, 0.03f + h, cz + 0.035f), wax, 0f);
                if (i == 0) Box(m.g, m.W(cx - 0.012f, 0.03f + h, cz - 0.012f), m.W(cx + 0.012f, 0.03f + h + 0.045f, cz + 0.012f), Ember, 0f);
            }
            Block(m.g, m.W(x, 0.03f, z), new Vector3(0.4f, 0.03f, 0.35f), Quaternion.Euler(0f, R(0f, 360f), 0f), Shade(wax, 0.8f), 0f);
        }
    }
}
