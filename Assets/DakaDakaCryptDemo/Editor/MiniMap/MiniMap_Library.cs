using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // DARK LIBRARY (module centre world (-32,0,32)). Local frame: +X east, +Z north.
        // Open sockets: S x=-8, E z=+8, W z=-8 and W z=+8 (landings at y=0; the west pair owner, 2 Dec 2026: no dead-end rooms).
        // Collapsed: S x=+8, E z=-8.
        //
        // Plan: ground floor y=0, balcony ring at y=+5 (deck slab 0.4 m, underside at 4.6), flat ceiling at 10 m.
        // Reading well |x|,|z| <= 7 open to the ceiling; balcony ring 7..15.5 m deep. Stone stair 24 steps on the east edge of
        // the well (x 5.4..7, z -6.6..0.6) arrives on the east deck; a wooden ladder (visual only) leans on the north fascia.
        // Ruin: the north-west deck corner (x -15.5..-10, z 10..15.5) has collapsed onto the floor.
        // ===================================================================================================================

        private static readonly Color32[] LibBooks =
        {
            C(122, 46, 40), C(146, 58, 46), C(56, 92, 62), C(64, 104, 72), C(100, 68, 44), C(122, 86, 54),
            C(54, 74, 112), C(72, 90, 128), C(132, 112, 72), C(88, 42, 62), C(76, 64, 52)
        };

        private static void MM_Library(MiniModule m)
        {
            m.wallHeight = 10f;
            m.ruin = 0.3f;

            // ---- ground floor and ceiling
            // ground floor, split around the stair opening to the archive (x 10..11.6, z -10.125..-7.375)
            MiniBeddedFloor(m, -15.5f, -15.5f, 10f, 15.5f, 0f, Floor, 0.2f);
            MiniBeddedFloor(m, 11.6f, -15.5f, 15.5f, 15.5f, 0f, Floor, 0.2f);
            MiniBeddedFloor(m, 10f, -15.5f, 11.6f, -10.125f, 0f, Floor, 0.2f);
            MiniBeddedFloor(m, 10f, -7.375f, 11.6f, 15.5f, 0f, Floor, 0.2f);
            MiniCeiling(m, -15.5f, -15.5f, 15.5f, 15.5f, 10f, 2.0f);
            Color32 beamCol = Shade(Oak, 0.62f);
            for (int i = 0; i < 7; i++)
            {
                float p = -12.9f + i * 4.3f;
                LibAA(m, -15.5f, 9.62f, p - 0.2f, 15.5f, 9.98f, p + 0.2f, beamCol);
            }
            for (int i = 0; i < 7; i++)
            {
                float p = -12.9f + i * 4.3f;
                // run between the long beams so no two beam faces are coplanar: shorter in y
                LibAA(m, p - 0.2f, 9.66f, -15.5f, p + 0.2f, 9.94f, 15.5f, Shade(Oak, 0.55f));
            }

            // ---- balcony deck (five rectangles; the north-west corner is missing: collapsed)
            float[][] decks =
            {
                new[] { -15.5f, -15.5f, 15.5f, -7f },   // south
                new[] { 7f, -7f, 15.5f, 7f },           // east
                new[] { -10f, 7f, 15.5f, 15.5f },       // north
                new[] { -15.5f, -7f, -7f, 7f },         // west
                new[] { -15.5f, 7f, -10f, 10f }         // west of the hole
            };
            foreach (float[] d in decks)
            {
                MiniFloor(m, d[0], d[1], d[2], d[3], 5f, Floor, 0.12f, 1.4f);
                Skin(m.g, m.W(d[0], 4.6f, d[3]), Vector3.right, Vector3.back, Vector3.down, d[2] - d[0], d[3] - d[1], 2.0f, 1.6f, Web);
            }
            // ragged broken edges of the deck round the hole
            LibAA(m, -15.5f, 4.62f, 9.85f, -10f, 4.98f, 10f, Shade(Oak, 0.5f));
            LibAA(m, -10f, 4.62f, 10f, -9.85f, 4.98f, 15.5f, Shade(Oak, 0.5f));

            for (int s = 0; s < 4; s++) LibEdges(m, s);
            LibStair(m);
            LibLadder(m);

            // ---- bookshelves, ground floor (h 3.6, 5 levels). Landings S x -9.5..-6.5, E z 6.5..9.5, W z -9.5..-6.5 and
            //      z 6.5..9.5 stay clear.
            Vector3 X = Vector3.right, Z = Vector3.forward;
            // south wall (faces +z); the shelf standing at x -1.7..0.3 has toppled forward
            LibRun(m, V3(-15f, 0, -15.5f), X, 4.6f, Z, 0f, 3.6f, 5);
            LibRun(m, V3(-5.7f, 0, -15.5f), X, 10f, Z, 0f, 3.6f, 5, 2);
            LibRun(m, V3(11.7f, 0, -15.5f), X, 3.3f, Z, 0f, 3.6f, 5);
            // east wall (faces -x); at z 10.4..12.7 toppled, at 12.7..15.0 leaning
            LibRun(m, V3(15.5f, 0, -4.3f), Z, 9.9f, -X, 0f, 3.6f, 5);
            LibRun(m, V3(15.5f, 0, 10.4f), Z, 4.6f, -X, 0f, 3.6f, 5, 0, 1);
            // north wall (faces -z), from the collapse zone eastwards
            LibRun(m, V3(-9f, 0, 15.5f), X, 24f, -Z, 0f, 3.6f, 5);
            // west wall (faces +x), broken by the two doorways; the last shelf leans
            LibRun(m, V3(-15.5f, 0, -15f), Z, 5.2f, X, 0f, 3.6f, 5);
            LibRun(m, V3(-15.5f, 0, -6.2f), Z, 12f, X, 0f, 3.6f, 5, -1, 5);

            // free-standing double rows (aisles >= 1.5 m)
            LibRow(m, V3(9.9f, 0, -3f), Z, 8f, X, 3.6f, 5);
            LibRow(m, V3(12.5f, 0, -3f), Z, 8f, X, 3.6f, 5);
            LibRow(m, V3(-12.5f, 0, -5.6f), Z, 8.6f, X, 3.6f, 5);
            LibRow(m, V3(-4f, 0, -10.2f), X, 8f, Z, 3.6f, 5);
            LibRow(m, V3(-4f, 0, 12.8f), X, 12.7f, Z, 3.6f, 5);
            // cross shelf closing the dead-end aisle z 13.3..15.0 at x 8.2 (faces west); the chest waits behind the row
            LibRun(m, V3(8.7f, 0, 13.3f), Z, 1.7f, -X, 0f, 3.6f, 5);

            // ---- bookshelves, balcony level (h 3.2, 4 levels, every fifth bay left open)
            LibRun(m, V3(-15f, 5f, -15.5f), X, 30f, Z, 0f, 3.2f, 3, -1, -1, 2);
            LibRun(m, V3(15.5f, 5f, -15f), Z, 30f, -X, 0f, 3.2f, 3, -1, -1, 2);
            LibRun(m, V3(-9.5f, 5f, 15.5f), X, 24.5f, -Z, 0f, 3.2f, 3, -1, -1, 2);
            LibRun(m, V3(-15.5f, 5f, -15f), Z, 24f, X, 0f, 3.2f, 3, -1, -1, 2);

            // ---- piers, statues, furniture in the reading well
            LibStatue(m, -5.8f, -5.8f);
            LibStatue(m, -5.8f, 5.8f);
            LibStatue(m, 5.8f, 5.8f);
            LibStatue(m, 4.0f, -5.8f);

            LibTable(m, -2.0f, -3.2f, 0f, true, 3.2f);
            LibTable(m, -2.0f, 3.2f, 0f, true, 3.2f);
            LibBook(m, V3(-2.5f, 0.88f, -2.95f), 20f);
            LibBook(m, V3(-1.6f, 0.88f, 3.45f), -35f);
            LibBottle(m, V3(-3.4f, 0.86f, 3.0f));
            LibBottle(m, V3(-0.5f, 0.86f, -3.4f));

            LibLectern(m, -5.0f, 0f, 0f, 90f);
            LibLectern(m, 3.6f, 0f, 0.4f, 270f);
            LibLectern(m, 0.5f, 0f, -5.8f, 0f);
            LibLectern(m, 0.5f, 0f, 5.8f, 180f);
            LibSpill(m, V3(-4.0f, 0f, -1.8f), 0.8f, 16, 0.2f);
            LibSpill(m, V3(2.2f, 0f, 5.0f), 0.7f, 12, 0.15f);

            // chandeliers (ring of candles on chains)
            LibChandelier(m, -3.6f, 3.6f, 0.9f, 6, 7.2f);
            LibChandelier(m, 3.6f, 3.6f, 0.9f, 6, 7.2f);
            LibChandelier(m, -3.6f, -3.6f, 0.9f, 6, 7.2f);
            LibChandelier(m, 3.6f, -3.6f, 0.9f, 6, 7.2f);

            // ---- balcony furniture
            LibTable(m, 11.5f, -3.0f, 5f, false, 3.0f);
            LibTable(m, -3.0f, 11.5f, 5f, true, 3.0f);
            LibBook(m, V3(11.4f, 5.88f, -3.0f), 70f);
            LibBottle(m, V3(-3.0f, 5.86f, 11.3f));
            LibLectern(m, 11.0f, 5f, 3.5f, 270f);
            LibLectern(m, -11.0f, 5f, 0f, 90f);
            LibLectern(m, 5.0f, 5f, 11.0f, 180f);
            LibSpill(m, V3(-11.5f, 5f, 8.6f), 1.0f, 16, 0.15f);

            // ---- ruin: the north-west balcony corner has fallen
            Block(m.g, m.W(-12.3f, 3.27f, 11.29f), V3(3.8f, 0.4f, 4.0f), Quaternion.Euler(50f, 0f, 0f), Pick(Floor), 0.03f);   // slab still hinged on the deck
            Block(m.g, m.W(-11.0f, 0.45f, 13.9f), V3(2.6f, 0.35f, 2.2f), Quaternion.Euler(12f, 35f, 8f), Pick(Trim), 0.03f);
            Block(m.g, m.W(-14.0f, 0.4f, 14.3f), V3(2.0f, 0.35f, 1.6f), Quaternion.Euler(-10f, 70f, 12f), Pick(Floor), 0.03f);
            Rubble(m.g, m.W(-12.2f, 0f, 12.6f), 2.4f, 1.6f, 30, Ashlar);
            Rubble(m.g, m.W(-10.6f, 0f, 10.7f), 1.0f, 0.4f, 10, Ashlar);
            LibSpill(m, V3(-11.0f, 0f, 11.0f), 1.9f, 45, 0.5f);
            LibSpill(m, V3(-12.4f, 0f, 10.3f), 0.9f, 24, 0.25f);
            for (int i = 0; i < 14; i++)   // shattered shelves
            {
                Block(m.g, m.W(R(-14.5f, -10f), R(0.15f, 1.6f), R(10.6f, 14.8f)), V3(R(0.9f, 1.9f), 0.045f, R(0.22f, 0.32f)),
                    Quaternion.Euler(R(-30f, 30f), R(0f, 360f), R(-30f, 30f)), Shade(Oak, R(0.7f, 1f)), 0f);
            }
            for (int i = 0; i < 4; i++)
            {
                Block(m.g, m.W(R(-14f, -10.5f), R(0.4f, 1.3f), R(10.8f, 14.5f)), V3(0.06f, R(1.2f, 2.2f), R(0.4f, 0.5f)),
                    Quaternion.Euler(R(-40f, 40f), R(0f, 360f), R(-25f, 25f)), Shade(Oak, 0.8f), 0f);
            }
            m.Solid("CollapsedHeap", V3(-14.5f, 0f, 10.8f), V3(-9.8f, 1.0f, 15.0f));
            // broken railing at the edge of the hole: posts, one bar, one bar hanging
            Color32 railCol = Shade(Oak, 0.9f);
            foreach (float pz in new[] { 10.4f, 11.3f, 12.2f })
                LibAA(m, -9.95f, 5.0f, pz - 0.05f, -9.85f, 6.0f, pz + 0.05f, railCol);
            Limb(m.g, m.W(-9.9f, 6.0f, 10.4f), m.W(-9.9f, 6.0f, 11.3f), 0.04f, 0.04f, railCol, 0f);
            Limb(m.g, m.W(-9.9f, 6.0f, 11.3f), m.W(-10.5f, 4.4f, 12.6f), 0.04f, 0.035f, railCol, 0f);
            Limb(m.g, m.W(-9.9f, 5.5f, 10.4f), m.W(-10.2f, 4.9f, 11.5f), 0.03f, 0.03f, railCol, 0f);

            // ---- light: cool-blue magical lamps, warm candles, blue haze in the well
            Vector3 fMin = V3(-15.5f, -0.5f, -15.5f), fMax = V3(15.5f, 10f, 15.5f);
            Vector3 gMin = V3(-15.5f, -0.5f, -15.5f), gMax = V3(15.5f, 4.7f, 15.5f);
            Vector3 bMin = V3(-15.5f, 4.7f, -15.5f), bMax = V3(15.5f, 10f, 15.5f);
            Vector3 blue = V3(0.6f, 1.3f, 1.8f), candle = V3(0.72f, 0.44f, 0.19f);
            // arcane light sources: the hanging crystal orb, crystals on stands (ground) and on the deck (balcony)
            m.Lamp(V3(0f, 6.2f, 0f), blue, 0.2f, 0f, fMin, fMax);
            var orb = new KitXf(m, V3(0f, 5.9f, 0f), 0f, 1f);
            KitCrystalShard(orb, 0.95f, 0.3f, Pick(KitCrystalPal));
            KitCrystalShard(orb.Child(V3(0.12f, 0.45f, 0.05f), Quaternion.Euler(0f, 40f, 40f)), 0.5f, 0.1f, Pick(KitCrystalPal));
            KitCrystalShard(orb.Child(V3(-0.1f, 0.45f, -0.06f), Quaternion.Euler(0f, 200f, -38f)), 0.45f, 0.09f, Pick(KitCrystalPal));
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    KitChain(m, V3(0f, 6.85f, 0f), V3(sx * 0.9f, 9.98f, sz * 0.9f), 12);
            KitGlowCrystal(m, V3(-6.6f, 0f, -4.3f), 1.3f, gMin, gMax);
            KitGlowCrystal(m, V3(-6.6f, 0f, 4.3f), 1.3f, gMin, gMax);
            KitGlowCrystal(m, V3(9.9f, 0f, 5.45f), 1.2f, gMin, gMax);
            KitGlowCrystal(m, V3(-12.5f, 0f, 3.5f), 1.2f, gMin, gMax);
            KitGlowCrystal(m, V3(3.0f, 0f, -13.0f), 1.2f, gMin, gMax);
            KitGlowCrystal(m, V3(-9.0f, 0f, 13.0f), 1.2f, gMin, gMax);
            KitGlowCrystal(m, V3(13.0f, 5f, 13.0f), 1.4f, bMin, bMax);
            KitGlowCrystal(m, V3(-13.0f, 5f, -13.0f), 1.4f, bMin, bMax);
            KitGlowCrystal(m, V3(13.0f, 5f, -13.0f), 1.4f, bMin, bMax);
            KitGlowCrystal(m, V3(-13.0f, 5f, 3.0f), 1.4f, bMin, bMax);
            KitGlowCrystal(m, V3(0f, 5f, -13.0f), 1.4f, bMin, bMax);
            KitGlowCrystal(m, V3(13.0f, 5f, 6.0f), 1.4f, bMin, bMax);
            // warm accents: candle clusters on the tables (the kit registers their lamps) and the four chandeliers
            KitCandles(m, V3(-2.0f, 0.86f, -3.2f), 0.3f, 5, fMin, fMax);
            KitCandles(m, V3(-2.0f, 0.86f, 3.2f), 0.3f, 5, fMin, fMax);
            KitCandles(m, V3(11.5f, 5.86f, -3.0f), 0.3f, 5, bMin, bMax);
            KitCandles(m, V3(-3.0f, 5.86f, 11.5f), 0.3f, 5, bMin, bMax);
            m.Lamp(V3(-3.6f, 6.7f, 3.6f), candle, 0.4f, 4.4f, fMin, fMax);
            m.Lamp(V3(3.6f, 6.7f, 3.6f), candle, 0.4f, 5.3f, fMin, fMax);
            m.Lamp(V3(-3.6f, 6.7f, -3.6f), candle, 0.4f, 3.1f, fMin, fMax);
            m.Lamp(V3(3.6f, 6.7f, -3.6f), candle, 0.4f, 6.0f, fMin, fMax);
            // dressing: rug, stools, benches, books, scrolls, skulls, statues
            KitRug(m, V3(-1.5f, 0f, 0f), 0f, 4.0f, 3.0f);
            foreach (float sx in new[] { -2.8f, -1.2f })
            {
                KitStool(m, V3(sx, 0f, -4.1f), R(0f, 360f));
                KitStool(m, V3(sx, 0f, 4.1f), R(0f, 360f));
            }
            KitBench(m, V3(10.4f, 5f, -3.0f), 90f, 1.8f);
            KitBench(m, V3(-3.0f, 5f, 10.4f), 0f, 1.8f);
            KitBookStack(m, V3(-3.5f, 0.86f, -3.3f), 4);
            KitBookStack(m, V3(-0.6f, 0.86f, 3.1f), 3);
            KitScroll(m, V3(-1.0f, 0.86f, -3.0f), 25f);
            KitScroll(m, V3(-3.2f, 0.86f, 3.4f), -40f);
            KitSkull(m, V3(-0.5f, 0.86f, -3.4f), 200f, 1f);
            KitBookStack(m, V3(11.6f, 5.86f, -2.2f), 3);
            KitScroll(m, V3(11.3f, 5.86f, -3.9f), 80f);
            KitSkull(m, V3(-2.3f, 5.86f, 11.4f), 160f, 1f);
            KitBookStack(m, V3(-6.4f, 0f, 1.5f), 5);
            KitBookStack(m, V3(4.2f, 0f, -3.2f), 4);
            KitBookStack(m, V3(-12.0f, 5f, 6.0f), 4);
            KitStatue(m, V3(7.5f, 5f, 13.0f), Mathf.Atan2(-7.5f, -13f) * Mathf.Rad2Deg);
            KitStatue(m, V3(-8.0f, 5f, -13.0f), Mathf.Atan2(8f, 13f) * Mathf.Rad2Deg);
            // the demo shader's haze pools are always warm: the well gets a cool shaft instead (coordinator, 30 Nov)
            m.Shaft(V3(0f, 5.0f, 0f), V3(5.5f, 5.0f, 5.5f), Vector2.zero, 0.1f);
            m.Pool(V3(-11.5f, 1.5f, 12.5f), V3(3f, 2f, 3f), 0.1f);

            LibArchive(m);
            LibDetails(m);

            // ---- monsters and the chest
            m.Post(V3(-2.0f, 0f, 0.2f), 90f, "Reader");
            m.Post(V3(6.2f, 0f, -11f), 200f, "Keeper");
            m.Chest(V3(7.0f, 0f, 14.2f));
        }

        // ------------------------------------------------------------------ detail pass: light, wear, vignettes

        private static void LibDetails(MiniModule m)
        {
            Vector3 gMin = V3(-15.5f, -0.5f, -15.5f), gMax = V3(15.5f, 4.7f, 15.5f);
            Vector3 bMin = V3(-15.5f, 4.7f, -15.5f), bMax = V3(15.5f, 10f, 15.5f);

            // LIGHT: hanging lanterns from the deck underside warm the dark aisles under the balcony
            foreach (Vector2 lp in new[] { new Vector2(11.2f, 1.0f), new Vector2(-9.85f, -4.0f), new Vector2(-14.0f, -2.0f), new Vector2(-3.0f, -12.8f),
                                           new Vector2(2.0f, 14.1f), new Vector2(6.4f, 14.0f), new Vector2(12.0f, 8.5f) })
                KitHangingLantern(m, V3(lp.x, 3.2f, lp.y), V3(lp.x, 4.58f, lp.y), gMin, gMax);

            // WELL: runes on the fascia of each side, a floor drain, puddles
            DetCarvedRunes(m, V3(0f, 4.5f, 6.7f), V3(0f, 0f, -1f), 1.6f, 0.45f);
            DetCarvedRunes(m, V3(0f, 4.5f, -6.7f), V3(0f, 0f, 1f), 1.6f, 0.45f);
            DetCarvedRunes(m, V3(-6.7f, 4.5f, 0f), V3(1f, 0f, 0f), 1.6f, 0.45f);
            DetCarvedRunes(m, V3(6.7f, 4.5f, 4.2f), V3(-1f, 0f, 0f), 1.6f, 0.45f);
            DetIronGrate(m, V3(-1.0f, 0f, -5.0f), 0.8f, 0.6f);
            DetPuddle(m, V3(-9.4f, 0f, 8.3f), 1.4f, 1.0f);
            DetPuddle(m, V3(-13.2f, 0f, 9.8f), 1.1f, 0.8f);

            // BALCONY: wear on the bare wall bays (every second bay has no shelf)
            Vector3[] bp =
            {
                V3(-8f, 5f, -15.5f), V3(4f, 5f, -15.5f), V3(15.5f, 5f, -4f), V3(15.5f, 5f, 8f),
                V3(-6.44f, 5f, 15.5f), V3(9.88f, 5f, 15.5f), V3(-15.5f, 5f, -4f), V3(-15.5f, 5f, 8f)
            };
            Vector3[] bn = { V3(0, 0, 1), V3(0, 0, 1), V3(-1, 0, 0), V3(-1, 0, 0), V3(0, 0, -1), V3(0, 0, -1), V3(1, 0, 0), V3(1, 0, 0) };
            for (int i = 0; i < bp.Length; i++)
            {
                DetWallCracks(m, bp[i], bn[i], 1.8f, 3.0f, 2);
                DetMissingBricks(m, bp[i], bn[i], 1.8f, 3.0f, 1);
                DetWallBaseDebris(m, bp[i], bn[i], 1.8f);
            }
            DetSaltStain(m, bp[0], bn[0], 1.6f, 2.6f);
            DetSaltStain(m, bp[3], bn[3], 1.6f, 2.6f);
            DetMossWall(m, bp[5], bn[5], 1.6f, 1.4f);
            DetOfferingShrine(m, V3(1.72f, 5f, 15.5f), 180f, bMin, bMax);
            DetRatNest(m, V3(-14.7f, 5f, 4.0f));
            DetFloorDebris(m, V3(8f, 5f, 8f), V3(14f, 5f, 14f), 1.0f);

            // CEILING: webs high in corners, roots and dripstone over the collapse
            DetWebStrands(m, V3(-15.5f, 9.0f, -15.5f), V3(1, 0, 0), V3(0, 0, 1), 1.2f);
            DetWebStrands(m, V3(15.5f, 9.0f, -15.5f), V3(-1, 0, 0), V3(0, 0, 1), 1.2f);
            DetWebStrands(m, V3(15.5f, 9.0f, 15.5f), V3(-1, 0, 0), V3(0, 0, -1), 1.2f);
            DetRoots(m, V3(-12.5f, 10f, 12.5f), 3.5f, 3);
            DetStalactites(m, V3(-12.5f, 10f, 11.5f), 2.0f, 5);

            // GROUND: dust in quiet aisle ends, a dead camp in the south-west corner (its fire lit), moss by the damp collapse
            DetFloorDebris(m, V3(-9f, 0f, 13.5f), V3(-4.5f, 0f, 14.9f), 2.0f);
            DetFloorDebris(m, V3(12f, 0f, 3f), V3(14.5f, 0f, 5f), 1.5f);
            DetMossFloor(m, V3(-8.8f, 0f, 9.6f), 1.0f);
            DetDeadCamp(m, V3(-12.5f, 0f, -12.0f), 0f);
            KitLight(m, V3(-12.5f, 0.8f, -12.0f), V3(1.3f, 0.65f, 0.22f), 0.6f, gMin, gMax);

            // ARCHIVE: a dead scholar slumped against the north shelves, dust and a puddle
            DetDeadAdventurer(m, V3(8.5f, -4f, -6.9f), 180f, false);
            DetFloorDebris(m, V3(5f, -4f, -13.5f), V3(9.5f, -4f, -12.6f), 1.5f);
            DetPuddle(m, V3(12.8f, -4f, -10.8f), 1.0f, 0.8f);
        }

        // ------------------------------------------------------------------ the lower level: forbidden archive at y=-4
        // Extents x 4..14.5, z -14.5..-6, floor y=-4, ceiling plate y=-0.45 (under the ground slab, collider -0.4..0).
        // Stair: x 10..11.6, 19 steps (risers 0.2, treads 0.25) running south from the opening; tread edges z=-7.375, -7.625 ... -12.125.
        // Opening in the ground floor: x 10..11.6, z -10.125..-7.375, railed on the W, E and S sides, entered from the north.

        private static void LibArchive(MiniModule m)
        {
            Vector3 aMin = V3(3.95f, -4.5f, -14.45f), aMax = V3(14.45f, -0.45f, -6.05f);
            MiniFloor(m, 4f, -14.5f, 14.5f, -6f, -4f, Floor, 0.1f, 1.5f);
            // walls (inner faces)
            Skin(m.g, m.W(4f, -4f, -14.5f), Vector3.forward, Vector3.up, Vector3.right, 8.5f, 3.6f, 1.1f, 0.55f, Ashlar);
            Skin(m.g, m.W(14.5f, -4f, -14.5f), Vector3.forward, Vector3.up, Vector3.left, 8.5f, 3.6f, 1.1f, 0.55f, Ashlar);
            Skin(m.g, m.W(4f, -4f, -14.5f), Vector3.right, Vector3.up, Vector3.forward, 10.5f, 3.6f, 1.1f, 0.55f, Ashlar);
            Skin(m.g, m.W(4f, -4f, -6f), Vector3.right, Vector3.up, Vector3.back, 10.5f, 3.6f, 1.1f, 0.55f, Ashlar);
            // ceiling plate, with the stair opening left out
            float[][] ceil = { new[] { 4f, -14.5f, 10f, -6f }, new[] { 11.6f, -14.5f, 14.5f, -6f }, new[] { 10f, -14.5f, 11.6f, -10.125f }, new[] { 10f, -7.375f, 11.6f, -6f } };
            foreach (float[] c in ceil)
                Skin(m.g, m.W(c[0], -0.45f, c[3]), Vector3.right, Vector3.back, Vector3.down, c[2] - c[0], c[3] - c[1], 1.8f, 1.4f, Web);
            Color32 beam = Shade(Oak, 0.6f);
            foreach (float bx in new[] { 5.5f, 8.5f, 13f })
                LibAA(m, bx - 0.15f, -0.85f, -14.4f, bx + 0.15f, -0.47f, -6.1f, beam);
            LibAA(m, 4.1f, -0.82f, -8.35f, 9.9f, -0.5f, -8.05f, Shade(Oak, 0.55f));
            LibAA(m, 4.1f, -0.82f, -12.95f, 9.9f, -0.5f, -12.65f, Shade(Oak, 0.55f));

            // stair down
            for (int i = 0; i < 19; i++)
            {
                float zh = -7.375f - 0.25f * i, zl = zh - 0.25f, top = -0.2f * (i + 1);
                Vector3 a = V3(10f, -4f, zl), b = V3(11.6f, top, zh);
                Box(m.g, m.c + a, m.c + b, Pick(i % 3 == 0 ? Trim : Ashlar), 0.012f);
                m.Solid("DownStair", a, b);
            }
            // curbs on the slab edges round the opening, and railings on its open sides
            Color32 stone = Pick(Trim), wood = Shade(Oak, 0.95f);
            LibAA(m, 9.9f, -0.45f, -10.225f, 10f, 0.05f, -7.375f, stone);
            LibAA(m, 11.6f, -0.45f, -10.225f, 11.7f, 0.05f, -7.375f, stone);
            LibAA(m, 10f, -0.45f, -10.225f, 11.6f, 0.05f, -10.125f, stone);
            foreach (float pz in new[] { -7.45f, -8.3f, -9.2f, -10.15f })
            {
                LibAA(m, 9.9f, 0.05f, pz - 0.04f, 9.98f, 1.0f, pz + 0.04f, wood);
                LibAA(m, 11.62f, 0.05f, pz - 0.04f, 11.7f, 1.0f, pz + 0.04f, wood);
            }
            LibAA(m, 9.92f, 0.93f, -10.2f, 9.97f, 1.02f, -7.4f, wood);
            LibAA(m, 11.63f, 0.93f, -10.2f, 11.68f, 1.02f, -7.4f, wood);
            LibAA(m, 10.05f, 0.05f, -10.21f, 10.13f, 1.0f, -10.14f, wood);
            LibAA(m, 11.47f, 0.05f, -10.21f, 11.55f, 1.0f, -10.14f, wood);
            LibAA(m, 10.13f, 0.93f, -10.2f, 11.47f, 1.02f, -10.15f, wood);
            m.Solid("OpeningRail", V3(9.9f, 0f, -10.225f), V3(10f, 1.1f, -7.375f));
            m.Solid("OpeningRail", V3(11.6f, 0f, -10.225f), V3(11.7f, 1.1f, -7.375f));
            m.Solid("OpeningRail", V3(10f, 0f, -10.225f), V3(11.6f, 1.1f, -10.125f));

            // sealed iron-bound door in the west wall, with a barred transom
            Color32 trim = Pick(Trim), plank = Shade(Oak, 0.55f);
            LibAA(m, 4f, -4f, -11.6f, 4.22f, -1.55f, -11.35f, trim);
            LibAA(m, 4f, -4f, -9.65f, 4.22f, -1.55f, -9.4f, trim);
            LibAA(m, 4f, -1.8f, -11.6f, 4.22f, -1.55f, -9.4f, trim);
            LibAA(m, 4f, -4f, -11.35f, 4.15f, -2.3f, -9.65f, plank);
            LibAA(m, 4f, -2.3f, -11.35f, 4.12f, -1.8f, -9.65f, Shade(plank, 0.6f));
            for (float z = -11.25f; z < -9.7f; z += 0.2f) LibAA(m, 4.12f, -2.3f, z - 0.025f, 4.17f, -1.8f, z + 0.025f, Iron);
            LibAA(m, 4.15f, -3.6f, -11.35f, 4.19f, -3.45f, -9.65f, Iron);
            LibAA(m, 4.15f, -2.95f, -11.35f, 4.19f, -2.8f, -9.65f, Iron);
            LibAA(m, 4.19f, -3.3f, -10.58f, 4.26f, -3.1f, -10.42f, Iron);

            // shelves (h 2.7, 3 levels): door and stair lanes kept clear; the east run's first bay has toppled
            Vector3 X = Vector3.right, Z = Vector3.forward;
            LibRun(m, V3(4f, 0f, -14.2f), Z, 2.2f, X, -4f, 2.7f, 3);
            LibRun(m, V3(4f, 0f, -9.0f), Z, 2.5f, X, -4f, 2.7f, 3);
            LibRun(m, V3(14.5f, 0f, -14.2f), Z, 8f, -X, -4f, 2.7f, 3, 0, 2);
            LibRun(m, V3(4.6f, 0f, -14.5f), X, 9.4f, Z, -4f, 2.7f, 3);
            LibRun(m, V3(4.6f, 0f, -6f), X, 4.9f, -Z, -4f, 2.7f, 3);
            LibRun(m, V3(12f, 0f, -6f), X, 2f, -Z, -4f, 2.7f, 3);

            // reading desk with chained tomes, stools, scrolls, a chained lectern
            KitTable(m, V3(7.4f, -4f, -11.2f), 0f, 2.2f, 0.9f);
            KitStool(m, V3(7.0f, -4f, -12.1f), 0f);
            KitStool(m, V3(8.0f, -4f, -10.3f), 90f);
            KitBookStack(m, V3(6.6f, -3.18f, -11.2f), 4);
            KitBookStack(m, V3(8.3f, -3.18f, -11.4f), 3);
            KitScroll(m, V3(7.5f, -3.18f, -11.0f), 15f);
            KitScroll(m, V3(7.0f, -3.18f, -11.5f), -50f);
            KitChain(m, V3(6.6f, -0.85f, -11.2f), V3(6.6f, -2.95f, -11.2f), 12);
            LibLectern(m, 6.0f, -4f, -8.2f, 270f);
            KitChain(m, V3(6.0f, -0.8f, -8.2f), V3(6.0f, -2.75f, -8.2f), 12);
            KitBookStack(m, V3(13.0f, -4f, -9.5f), 5);

            // light: crystals, candles on the desk, a candelabrum, an oil lamp (all lamp boxes inside the archive)
            KitGlowCrystal(m, V3(11f, -4f, -6.6f), 1.2f, aMin, aMax);
            KitGlowCrystal(m, V3(5.3f, -4f, -13.2f), 1.2f, aMin, aMax);
            KitGlowCrystal(m, V3(13.5f, -4f, -6.9f), 1.2f, aMin, aMax);
            KitCandles(m, V3(7.4f, -3.18f, -10.9f), 0.25f, 4, aMin, aMax);
            KitOilLamp(m, V3(8.4f, -3.18f, -10.9f), aMin, aMax);
            KitCandelabrum(m, V3(5.2f, -4f, -8.8f), aMin, aMax);
            LibSpill(m, V3(8.5f, -4f, -13.3f), 0.8f, 14, 0.15f);
        }

        // ------------------------------------------------------------------ box helpers (local coordinates)

        /// <summary>Axis-aligned unchamfered box in module-local coordinates.</summary>
        private static void LibAA(MiniModule m, float x0, float y0, float z0, float x1, float y1, float z1, Color32 col)
        {
            Vector3 a = m.c + V3(x0, y0, z0), b = m.c + V3(x1, y1, z1);
            Box(m.g, Vector3.Min(a, b), Vector3.Max(a, b), col, 0f);
        }

        /// <summary>Unchamfered block in a rotated unit frame: a along the unit, f out of the back, y up.</summary>
        private static void LibB(MiniModule m, Vector3 o, Quaternion q, float a0, float a1, float f0, float f1, float y0, float y1, Color32 col)
        {
            Block(m.g, m.c + o + q * V3((a0 + a1) * 0.5f, (y0 + y1) * 0.5f, (f0 + f1) * 0.5f), V3(a1 - a0, y1 - y0, f1 - f0), q, col, 0f);
        }

        // ------------------------------------------------------------------ bookshelves

        private static void LibShelf(MiniModule m, Vector3 o, Quaternion q, float w, float h, int levels, float depth = 0.5f)
        {
            Color32 wood = Shade(Oak, R(0.82f, 1f)), dark = Shade(wood, 0.78f);
            float hw = w * 0.5f;
            LibB(m, o, q, -hw, hw, 0.03f, 0.08f, 0f, h, dark);                       // back
            LibB(m, o, q, -hw, -hw + 0.06f, 0.08f, depth, 0f, h, wood);             // sides
            LibB(m, o, q, hw - 0.06f, hw, 0.08f, depth, 0f, h, wood);
            LibB(m, o, q, -hw, hw, 0.03f, depth + 0.04f, h, h + 0.05f, wood);       // cap
            LibB(m, o, q, -hw + 0.06f, hw - 0.06f, 0.08f, depth - 0.04f, 0f, 0.12f, dark); // kick plate
            float s = (h - 0.12f) / levels;
            for (int k = 0; k < levels; k++)
            {
                float yb = 0.12f + k * s;
                LibB(m, o, q, -hw + 0.06f, hw - 0.06f, 0.08f, depth, yb, yb + 0.04f, wood);   // board
                if (R(0f, 1f) < 0.1f) continue;                                                // empty level
                float avail = s - 0.09f, a = -hw + 0.1f, aEnd = hw - 0.1f;
                while (a < aEnd - 0.1f)
                {
                    if (R(0f, 1f) < 0.1f) { a += R(0.12f, 0.4f); continue; }
                    float gw = Mathf.Min(R(0.25f, 0.8f), aEnd - a);   // a group of several books as one block
                    float bh = avail * R(0.62f, 0.97f), bd = R(0.26f, 0.36f), fo = depth - 0.04f - R(0f, 0.04f);
                    LibB(m, o, q, a, a + gw, fo - bd, fo, yb + 0.04f, yb + 0.04f + bh, Pick(LibBooks));
                    a += gw;
                }
            }
        }

        /// <summary>
        /// A run of shelf bays along a wall or row. <paramref name="start"/> is on the wall (back of the shelves), runs along
        /// <paramref name="along"/>, shelves face <paramref name="facing"/>. fall: bay index toppled forward, lean: bay leaning,
        /// skipEvery: leave every n-th bay out. One collider per unbroken span.
        /// </summary>
        private static void LibRun(MiniModule m, Vector3 start, Vector3 along, float length, Vector3 facing, float baseY, float h, int levels,
            int fall = -1, int lean = -1, int skipEvery = 0)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(length / 2f));
            float w = length / n;
            Quaternion q = Quaternion.LookRotation(facing, Vector3.up);
            Vector3 up = Vector3.up;
            int span = -1;
            for (int i = 0; i <= n; i++)
            {
                bool present = i < n && i != fall && !(skipEvery > 0 && i % skipEvery == skipEvery - 1);
                if (present)
                {
                    Vector3 o = start + along * (w * (i + 0.5f)) + up * baseY;
                    if (i == lean) LibShelf(m, o + up * (w * 0.5f * Mathf.Sin(9f * Mathf.Deg2Rad)), q * Quaternion.Euler(0f, 0f, 9f), w, h, levels);
                    else LibShelf(m, o, q, w, h, levels);
                    if (span < 0) span = i;
                    continue;
                }
                if (span >= 0)
                {
                    Vector3 p0 = start + along * (w * span) + up * baseY, p1 = start + along * (w * i) + facing * 0.5f + up * (baseY + h);
                    m.Solid("Shelf", Vector3.Min(p0, p1), Vector3.Max(p0, p1));
                    span = -1;
                }
                if (i < n && i == fall)
                {
                    Vector3 o = start + along * (w * (i + 0.5f)) + up * (baseY + 0.5f);
                    LibShelf(m, o, q * Quaternion.Euler(75f, 0f, 0f), w, h, levels);
                    Vector3 p0 = start + along * (w * i) + up * baseY, p1 = start + along * (w * (i + 1)) + facing * Mathf.Min(3.4f, h * 0.95f) + up * (baseY + 1.0f);
                    m.Solid("ShelfFallen", Vector3.Min(p0, p1), Vector3.Max(p0, p1));
                    LibSpill(m, start + along * (w * (i + 0.5f)) + facing * 2.9f + up * baseY, 1.3f, 26, 0.3f);
                }
            }
        }

        /// <summary>Double-sided row: <paramref name="centre"/> is the middle line, bays face +normal and -normal.</summary>
        private static void LibRow(MiniModule m, Vector3 centre, Vector3 along, float length, Vector3 normal, float h, int levels)
        {
            LibRun(m, centre, along, length, normal, 0f, h, levels);
            LibRun(m, centre, along, length, -normal, 0f, h, levels);
        }

        /// <summary>Books spilled over the floor: small tumbled blocks heaped towards the middle.</summary>
        private static void LibSpill(MiniModule m, Vector3 c, float radius, int count, float heap)
        {
            for (int i = 0; i < count; i++)
            {
                float rr = radius * Mathf.Sqrt(R(0f, 1f)), ang = R(0f, 6.2832f);
                float y = c.y + 0.03f + heap * Mathf.Max(0f, 1f - rr / radius) * R(0.3f, 1f);
                Block(m.g, m.c + V3(c.x + Mathf.Cos(ang) * rr, y, c.z + Mathf.Sin(ang) * rr), V3(R(0.14f, 0.3f), R(0.04f, 0.09f), R(0.1f, 0.22f)),
                    Quaternion.Euler(R(-22f, 22f), R(0f, 360f), R(-22f, 22f)), Pick(LibBooks), 0f);
            }
        }

        // ------------------------------------------------------------------ balcony edge, stair, ladder

        private static Vector3 LibP(int side, float a, float d, float y)
        {
            switch (side)
            {
                case 0: return V3(7f + d, y, a);
                case 1: return V3(a, y, 7f + d);
                case 2: return V3(-7f - d, y, a);
                default: return V3(a, y, -7f - d);
            }
        }

        /// <summary>Box on a well edge: a along the edge, d outward from the well edge (towards the wall), y up.</summary>
        private static void LibE(MiniModule m, int side, float a0, float a1, float d0, float d1, float y0, float y1, Color32 col)
        {
            Vector3 p = m.c + LibP(side, a0, d0, y0), q = m.c + LibP(side, a1, d1, y1);
            Box(m.g, Vector3.Min(p, q), Vector3.Max(p, q), col, 0f);
        }

        private static void LibES(MiniModule m, int side, float a0, float a1, float d0, float d1, float y0, float y1)
        {
            Vector3 p = LibP(side, a0, d0, y0), q = LibP(side, a1, d1, y1);
            m.Solid("Balcony", Vector3.Min(p, q), Vector3.Max(p, q));
        }

        /// <summary>Piers, edge beam, cross beams, fascia, posts and rails along one side of the well (0 E, 1 N, 2 W, 3 S).</summary>
        private static void LibEdges(MiniModule m, int s)
        {
            bool even = (s % 2 == 0);
            bool east = (s == 0);
            Color32 beam = Shade(Oak, 0.62f);
            float aMax = even ? 7.7f : 7.0f;
            LibE(m, s, -aMax, aMax, 0f, 0.7f, 4.2f, 4.62f, beam);                       // edge beam over the piers
            foreach (float cb in new[] { -5.25f, -1.75f, 1.75f, 5.25f })
                LibE(m, s, cb - 0.18f, cb + 0.18f, 0.7f, 8.45f, 4.3f, 4.62f, beam);     // cross beams under the deck

            float[] pierA = even ? new[] { -7f, -3.5f, 0f, 3.5f, 7f } : new[] { -3.5f, 0f, 3.5f };
            foreach (float a in pierA)
            {
                Color32 col = Pick(Ashlar);
                LibE(m, s, a - 0.3f, a + 0.3f, 0.05f, 0.65f, 0f, 4.2f, col);
                LibE(m, s, a - 0.38f, a + 0.38f, 0.0f, 0.7f, 0f, 0.3f, Pick(Trim));
                LibES(m, s, a - 0.38f, a + 0.38f, 0f, 0.7f, 0f, 4.2f);
            }

            // fascia on the well edge (the east one stops for the stair top)
            float f0 = even ? -7f : -6.7f, f1 = even ? 7f : 6.7f;
            if (east)
            {
                LibE(m, s, f0, -1.2f, -0.3f, 0f, 4.45f, 5.0f, Pick(Trim));
                LibE(m, s, 0.6f, f1, -0.3f, 0f, 4.45f, 5.0f, Pick(Trim));
            }
            else LibE(m, s, f0, f1, -0.3f, 0f, 4.45f, 5.0f, Pick(Trim));

            // balustrade: posts, top rail, mid rail
            Color32 wood = Shade(Oak, 0.95f);
            float r0 = even ? -7.1f : -7.0f, r1 = even ? 7.1f : 7.0f;
            for (int k = even ? 0 : 1; k <= (even ? 10 : 9); k++)
            {
                float a = -7f + 1.4f * k;
                if (east && a > -1.2f && a < 0.6f) continue;
                LibE(m, s, a - 0.06f, a + 0.06f, 0.07f, 0.21f, 5.0f, 6.0f, wood);
            }
            if (east)
            {
                LibE(m, s, r0, -1.2f, 0.06f, 0.22f, 5.95f, 6.07f, wood);
                LibE(m, s, 0.6f, r1, 0.06f, 0.22f, 5.95f, 6.07f, wood);
                LibE(m, s, r0, -1.2f, 0.08f, 0.20f, 5.45f, 5.52f, wood);
                LibE(m, s, 0.6f, r1, 0.08f, 0.20f, 5.45f, 5.52f, wood);
                LibE(m, s, -1.26f, -1.14f, 0.07f, 0.21f, 5.0f, 6.0f, wood);   // posts closing the gap
                LibE(m, s, 0.54f, 0.66f, 0.07f, 0.21f, 5.0f, 6.0f, wood);
                LibES(m, s, r0, -1.2f, 0.06f, 0.22f, 5.0f, 6.1f);
                LibES(m, s, 0.6f, r1, 0.06f, 0.22f, 5.0f, 6.1f);
            }
            else
            {
                LibE(m, s, r0, r1, 0.06f, 0.22f, 5.95f, 6.07f, wood);
                LibE(m, s, r0, r1, 0.08f, 0.20f, 5.45f, 5.52f, wood);
                LibES(m, s, r0, r1, 0.06f, 0.22f, 5.0f, 6.1f);
            }
        }

        /// <summary>Stone stair of 24 risers of 0.2 m and treads of 0.3 m on the east edge of the well, arriving on the east deck.</summary>
        private static void LibStair(MiniModule m)
        {
            for (int i = 0; i < 24; i++)
            {
                float za = -6.6f + 0.3f * i, zb = za + 0.3f, top = 0.2f * (i + 1);
                Vector3 a = V3(5.4f, 0f, za), b = V3(7f, top, zb);
                Box(m.g, m.c + a, m.c + b, Pick(i % 3 == 0 ? Trim : Ashlar), 0.012f);
                m.Solid("Stair", a, b);
            }
        }

        /// <summary>Wooden ladder leaning on the north fascia of the balcony (visual only, no collider).</summary>
        private static void LibLadder(MiniModule m)
        {
            Color32 wood = Shade(Oak, 0.85f);
            const float x = 2.2f;
            Vector3 P(float dx, float y) { return m.W(x + dx, y, 5.2f + 1.45f * y / 5.7f); }
            Limb(m.g, P(-0.3f, 0f), P(-0.3f, 5.7f), 0.03f, 0.03f, wood, 0f);
            Limb(m.g, P(0.3f, 0f), P(0.3f, 5.7f), 0.03f, 0.03f, wood, 0f);
            for (float y = 0.3f; y < 5.5f; y += 0.33f)
                Limb(m.g, P(-0.3f, y), P(0.3f, y), 0.022f, 0.022f, wood, 0f);
        }

        // ------------------------------------------------------------------ furniture and props

        private static void LibStatue(MiniModule m, float x, float z)
        {
            LibE0(m, x - 0.62f, 0f, z - 0.62f, x + 0.62f, 0.25f, z + 0.62f, Pick(Trim));
            LibE0(m, x - 0.48f, 0.25f, z - 0.48f, x + 0.48f, 1.25f, z + 0.48f, Pick(Ashlar));
            LibE0(m, x - 0.6f, 1.25f, z - 0.6f, x + 0.6f, 1.4f, z + 0.6f, Pick(Trim));
            m.Solid("Plinth", V3(x - 0.62f, 0f, z - 0.62f), V3(x + 0.62f, 1.4f, z + 0.62f));
            Vector3 fwd = new Vector3(-x, 0f, -z).normalized;
            Vector3 pos = V3(x, 1.75f, z) - fwd * 0.55f;
            Gargoyle(m.g, Matrix4x4.TRS(m.W(pos), Quaternion.LookRotation(fwd, Vector3.up), Vector3.one));
        }

        private static void LibE0(MiniModule m, float x0, float y0, float z0, float x1, float y1, float z1, Color32 col)
        {
            Box(m.g, m.c + V3(x0, y0, z0), m.c + V3(x1, y1, z1), col, 0.02f);
        }

        private static void LibTable(MiniModule m, float x, float z, float baseY, bool alongX, float len)
        {
            float hl = len * 0.5f, hw = 0.45f;
            float ex = alongX ? hl : hw, ez = alongX ? hw : hl;
            Color32 wood = Shade(Oak, R(0.85f, 1f));
            LibAA(m, x - ex, baseY + 0.78f, z - ez, x + ex, baseY + 0.86f, z + ez, wood);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    LibAA(m, x + sx * (ex - 0.12f) - 0.05f, baseY, z + sz * (ez - 0.12f) - 0.05f,
                        x + sx * (ex - 0.12f) + 0.05f, baseY + 0.78f, z + sz * (ez - 0.12f) + 0.05f, Shade(wood, 0.85f));
            m.Solid("Table", V3(x - ex, baseY, z - ez), V3(x + ex, baseY + 0.86f, z + ez));
        }

        private static void LibCandle(MiniModule m, Vector3 b)
        {
            LibAA(m, b.x - 0.03f, b.y, b.z - 0.03f, b.x + 0.03f, b.y + 0.16f, b.z + 0.03f, C(222, 212, 184));
            LibAA(m, b.x - 0.02f, b.y + 0.16f, b.z - 0.02f, b.x + 0.02f, b.y + 0.23f, b.z + 0.02f, Ember);
        }

        private static void LibBook(MiniModule m, Vector3 c, float yaw)
        {
            Block(m.g, m.c + c, V3(0.26f, 0.05f, 0.19f), Quaternion.Euler(0f, yaw, 0f), Pick(LibBooks), 0f);
        }

        private static void LibBottle(MiniModule m, Vector3 b)
        {
            Limb(m.g, m.c + b, m.c + b + V3(0f, 0.2f, 0f), 0.04f, 0.04f, C(48, 92, 70), 0f);
            Limb(m.g, m.c + b + V3(0f, 0.2f, 0f), m.c + b + V3(0f, 0.3f, 0f), 0.018f, 0.018f, C(48, 92, 70), 0f);
        }

        /// <summary>Lectern with a slanted desk and an open book. yaw rotates it about its own axis (reader stands at local -z).</summary>
        private static void LibLectern(MiniModule m, float x, float baseY, float z, float yaw)
        {
            Quaternion r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 c = V3(x, baseY, z);
            Vector3 P(float px, float py, float pz) { return m.c + c + r * V3(px, py, pz); }
            Color32 wood = Shade(Oak, R(0.8f, 1f));
            Hexa(m.g, new[] { P(-0.24f, 0f, -0.2f), P(0.24f, 0f, -0.2f), P(0.24f, 0f, 0.2f), P(-0.24f, 0f, 0.2f),
                              P(-0.24f, 0.08f, -0.2f), P(0.24f, 0.08f, -0.2f), P(0.24f, 0.08f, 0.2f), P(-0.24f, 0.08f, 0.2f) }, wood, 0f);
            Hexa(m.g, new[] { P(-0.07f, 0.08f, -0.07f), P(0.07f, 0.08f, -0.07f), P(0.07f, 0.08f, 0.07f), P(-0.07f, 0.08f, 0.07f),
                              P(-0.07f, 1.0f, -0.07f), P(0.07f, 1.0f, -0.07f), P(0.07f, 1.0f, 0.07f), P(-0.07f, 1.0f, 0.07f) }, Shade(wood, 0.9f), 0f);
            Hexa(m.g, new[] { P(-0.32f, 1.0f, -0.24f), P(0.32f, 1.0f, -0.24f), P(0.32f, 1.0f, 0.24f), P(-0.32f, 1.0f, 0.24f),
                              P(-0.32f, 1.1f, -0.24f), P(0.32f, 1.1f, -0.24f), P(0.32f, 1.32f, 0.24f), P(-0.32f, 1.32f, 0.24f) }, wood, 0f);
            Block(m.g, P(0f, 1.235f, 0f), V3(0.4f, 0.04f, 0.28f), r * Quaternion.Euler(-24.6f, 0f, 0f), Pick(LibBooks), 0f);
            m.Solid("Lectern", c + V3(-0.3f, 0f, -0.3f), c + V3(0.3f, 1.35f, 0.3f));
        }

        /// <summary>Chandelier: iron ring with candles, four chains meeting at an apex and one chain to the ceiling.</summary>
        private static void LibChandelier(MiniModule m, float x, float z, float r, int n, float yRing)
        {
            Vector3 c = m.W(x, yRing, z);
            Drum(m.g, c, r - 0.04f, r + 0.04f, 0f, r - 0.04f, r + 0.04f, 0.07f, 14, new[] { Iron }, true, 0f);
            Vector3 apex = m.W(x, yRing + 1.6f, z);
            for (int k = 0; k < 4; k++)
            {
                float ang = (45f + 90f * k) * Mathf.Deg2Rad;
                Limb(m.g, c + V3(Mathf.Cos(ang) * r, 0.035f, Mathf.Sin(ang) * r), apex, 0.012f, 0.012f, Iron, 0f);
            }
            Limb(m.g, apex, m.W(x, 9.98f, z), 0.02f, 0.02f, Iron, 0f);
            Color32 wax = C(222, 212, 184);
            for (int i = 0; i < n; i++)
            {
                float ang = Mathf.PI * 2f * i / n;
                Vector3 p = c + V3(Mathf.Cos(ang) * r, 0.07f, Mathf.Sin(ang) * r);
                Box(m.g, p + V3(-0.03f, 0f, -0.03f), p + V3(0.03f, 0.2f, 0.03f), wax, 0f);
                Box(m.g, p + V3(-0.02f, 0.2f, -0.02f), p + V3(0.02f, 0.27f, 0.02f), Ember, 0f);
            }
        }
    }
}
