using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // CHAPEL (built as a ruin on 30 Nov; owner, 2 Dec 2026: "fix the chapel's roof and clear the rubble". The vault,
        // the aisle roofs, the fallen arcade bays, the two snapped columns and the west gallery's fallen stretch are whole
        // again, and the heaps, fallen arch stones, chips, roots under the holes and the moonlight through them are gone.
        // The removed pieces still run dry (MDryRun) and the added ones draw on their own random numbers, so every other
        // module keeps its dressing. The notes below describe the ruin as first built.)
        // RUINED CHAPEL. Local frame: +X east, +Z north, Y up; interior |x|,|z| < 15.5.
        //   Nave   x -4.05..4.05, running south-north, altar platform at its north end (z 10.2..15.5, top y 0.95).
        //   Arcade free-standing columns at x = +-4.4 (z -10,-6,-2,2,6,10, capitals at y 4), clerestory wall above them
        //          (x 4.05..4.75, y 4..9) with round arches, solid end walls |z| 10..15.5 (y 0..9).
        //   Vault  ribbed barrel from y 9 (spring) to 13 (crown); holes z -9.5..-1.5 and z 2.5..10.5 (collapsed).
        //   Aisles x +-4.75..15.5, flat roof at y 9 (holes over the west gallery fall and the east aisle at x 7..11).
        //   Galleries at y 4 on x +-11.5..15.5: east z -4.5..15.5, west z -15.5..-8.5 and -4.5..3 (collapsed between).
        //   Stair to the west gallery: two flights of ten risers around the west landing.
        // ===================================================================================================================
        private const float ChaSpring = 9f, ChaRise = 4f, ChaCapY = 4f, ChaHalf = 4.05f;

        /// <summary>South edge of the opening over the stair to the crypt. It was at 6.875, 1.9 m above the steps: only a crouched
        /// body got under the slab (owner, 24 Dec 2026: passable standing). Here the slab is 2.5 m above them.</summary>
        private const float CryptLip = 6.125f;

        private static void MM_Chapel(MiniModule m)
        {
            m.wallHeight = 10f;
            m.ruin = 0.7f;
            Geo g = m.g;
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;

            // ---------------------------------------------------------------- floors (y = 0 everywhere but the altar platform)
            MiniBeddedFloor(m, -15.5f, -15.5f, 5.5f, 10.2f, 0f, Floor, 0.35f, 1.2f);
            MiniBeddedFloor(m, 6.9f, -15.5f, 15.5f, 10.2f, 0f, Floor, 0.35f, 1.2f);
            MDryRun(() => MiniBeddedFloor(m, 5.5f, -15.5f, 6.9f, 6.875f, 0f, Floor, 0.35f, 1.2f));
            MiniOwnRandom(241230, () => MiniBeddedFloor(m, 5.5f, -15.5f, 6.9f, CryptLip, 0f, Floor, 0.35f, 1.2f));
            MiniBeddedFloor(m, 5.5f, 9.875f, 6.9f, 10.2f, 0f, Floor, 0.35f, 1.2f);
            MiniBeddedFloor(m, -15.5f, 10.2f, -4.75f, 15.5f, 0f, Floor, 0.35f, 1.2f);
            MiniBeddedFloor(m, 4.75f, 10.2f, 15.5f, 15.5f, 0f, Floor, 0.35f, 1.2f);

            // ---------------------------------------------------------------- arcade: solid end walls, bays, columns, stubs
            foreach (float sx in new[] { -1f, 1f })
            {
                foreach (float z0 in new[] { -15.5f, 10f })
                {
                    Skin(g, m.W(sx * 4.05f, 0f, z0), Z, Y, -sx * X, 5.5f, 9f, 1.5f, 0.75f, Ashlar);
                    Skin(g, m.W(sx * 4.75f, 0f, z0), Z, Y, sx * X, 5.5f, 9f, 1.5f, 0.75f, Ashlar);
                    m.Solid("ArcadeEnd", new Vector3(sx * 4.05f, 0f, z0), new Vector3(sx * 4.75f, 9f, z0 + 5.5f));
                }
            }
            // intact arches: east bays starting z -2, 2, 6; west bays starting z -10, -6, -2
            foreach (float zA in new[] { -2f, 2f, 6f }) ChaBay(m, 1f, zA);
            foreach (float zA in new[] { -10f, -6f, -2f }) ChaBay(m, -1f, zA);
            // the ragged stubs and caps of the fallen bays run dry; the four bays stand again
            MDryRun(() =>
            {
                ChaStub(m, 1f, -10f, -8.8f, 3.2f);
                ChaStub(m, 1f, -3.2f, -2f, 2.0f);
                ChaStub(m, -1f, 2f, 3.1f, 2.4f);
                ChaStub(m, -1f, 8.9f, 10f, 3.4f);
                ChaCap(m, -1f, -9.5f, -1.5f);
                ChaCap(m, 1f, -2f, -1.5f);
                ChaCap(m, 1f, 2.5f, 10.5f);
                ChaCap(m, -1f, 2f, 3.1f);
            });
            MiniOwnRandom(9106, () =>
            {
                foreach (float zA in new[] { -10f, -6f }) ChaBay(m, 1f, zA);
                foreach (float zA in new[] { 2f, 6f }) ChaBay(m, -1f, zA);
            });

            foreach (float sx in new[] { -1f, 1f })
                foreach (float z in new[] { -10f, -6f, -2f, 2f, 6f, 10f })
                {
                    bool brokenEast = sx > 0f && Mathf.Approximately(z, -6f);
                    bool brokenWest = sx < 0f && Mathf.Approximately(z, 6f);
                    float cx = sx * 4.4f, cz = z;
                    if (brokenEast) { MDryRun(() => ChaBrokenColumn(m, cx, cz, 1.5f, new Vector3(1f, 0f, 0.15f), 3)); MiniOwnRandom(9101, () => ChaColumn(m, cx, cz, 4f)); }
                    else if (brokenWest) { MDryRun(() => ChaBrokenColumn(m, cx, cz, 1.9f, new Vector3(-1f, 0f, -0.4f), 3)); MiniOwnRandom(9102, () => ChaColumn(m, cx, cz, 4f)); }
                    else ChaColumn(m, sx * 4.4f, z, 4f);
                }

            // ---------------------------------------------------------------- vault: three intact stretches, two holes
            ChaVaultSeg(m, -15.5f, -9.5f, new[] { 3f });
            ChaVaultSeg(m, -1.5f, 2.5f, new[] { 2f });
            ChaVaultSeg(m, 10.5f, 15.5f, new[] { 2.5f });
            MDryRun(() =>
            {
                ChaRibStub(m, -9.3f, -1f, 0.9f); ChaRibStub(m, -9.3f, 1f, 0.5f);
                ChaRibStub(m, -6.0f, -1f, 0.8f); ChaRibStub(m, -6.0f, 1f, 0.6f);
                ChaRibStub(m, -2.0f, 1f, 0.9f); ChaRibStub(m, -1.7f, -1f, 0.5f);
                ChaRibStub(m, 2.8f, 1f, 0.9f); ChaRibStub(m, 6.0f, -1f, 0.8f);
                ChaRibStub(m, 6.0f, 1f, 0.5f); ChaRibStub(m, 10.2f, 1f, 0.7f); ChaRibStub(m, 10.2f, -1f, 0.9f);
            });
            // the two holes vaulted over again, ribs over the columns
            MiniOwnRandom(9103, () =>
            {
                ChaVaultSeg(m, -9.5f, -1.5f, new[] { 3.5f, 7.5f });
                ChaVaultSeg(m, 2.5f, 10.5f, new[] { 3.5f, 7.5f });
            });

            // ---------------------------------------------------------------- aisle roofs (flat, y 9) with holes
            MiniCeiling(m, 4.75f, -15.5f, 7f, 15.5f, ChaSpring, 1.8f);
            MiniCeiling(m, 11f, -15.5f, 15.5f, 15.5f, ChaSpring, 1.8f);
            MiniCeiling(m, 7f, -15.5f, 11f, 8.5f, ChaSpring, 1.8f);
            MiniCeiling(m, 7f, 12.5f, 11f, 15.5f, ChaSpring, 1.8f);
            MiniCeiling(m, -15.5f, -15.5f, -4.75f, -8.5f, ChaSpring, 1.8f);
            MiniCeiling(m, -15.5f, -3f, -4.75f, 15.5f, ChaSpring, 1.8f);
            MiniCeiling(m, -15.5f, -8.5f, -13.5f, -3f, ChaSpring, 1.8f);
            MiniCeiling(m, -8.5f, -8.5f, -4.75f, -3f, ChaSpring, 1.8f);
            MiniOwnRandom(9104, () =>
            {
                MiniCeiling(m, 7f, 8.5f, 11f, 12.5f, ChaSpring, 1.8f);
                MiniCeiling(m, -13.5f, -8.5f, -8.5f, -3f, ChaSpring, 1.8f);
            });

            // ---------------------------------------------------------------- galleries at y 4
            ChaGallerySlab(m, 1f, -4.5f, 15.5f);
            ChaGallerySlab(m, -1f, -15.5f, -8.5f);
            ChaGallerySlab(m, -1f, -4.5f, 3f);
            foreach (float z in new[] { -2.5f, 1.5f, 5.5f, 9.5f, 13.5f }) ChaColumn(m, 11.9f, z, 3.6f);
            ChaColumn(m, -11.9f, -14f, 3.6f);
            ChaColumn(m, -11.9f, -8.8f, 3.6f);
            ChaColumn(m, -11.9f, -3f, 3.6f);
            ChaColumn(m, -11.9f, 1.5f, 3.6f);
            MDryRun(() => ChaBrokenColumn(m, -11.9f, -6.5f, 1.2f, new Vector3(1f, 0f, 0.3f), 2));
            MiniOwnRandom(9105, () =>
            {
                ChaGallerySlab(m, -1f, -8.5f, -4.5f);
                ChaColumn(m, -11.9f, -6.5f, 3.6f);
                ChaBalustrade(m, -1f, -8.5f, -4.5f, 99f, 99f);
            });
            ChaBalustrade(m, 1f, -4.5f, 15.5f, 3f, 6.5f);
            ChaBalustrade(m, -1f, -15.5f, -8.5f, -11.7f, -9.2f);
            ChaBalustrade(m, -1f, -4.5f, 3f, 99f, 99f);
            ChaStair(m);

            // ---------------------------------------------------------------- altar platform, 5 risers of 0.19
            for (int i = 0; i < 4; i++)
            {
                float z0 = 10.2f + 0.55f * i, h = 0.19f * (i + 1);
                MasonStep(g, m.W(-ChaHalf, 0f, z0), m.W(ChaHalf, h, z0 + 0.55f), Pick(Trim), 0.02f);
                m.Solid("AltarStep", new Vector3(-ChaHalf, 0f, z0), new Vector3(ChaHalf, h, z0 + 0.55f));
            }
            ChaBox(g, m.W(-ChaHalf, 0f, 12.4f), m.W(ChaHalf, 0.95f, 15.5f), Pick(Trim), 0.03f);
            m.Solid("AltarPlatform", new Vector3(-ChaHalf, 0f, 12.4f), new Vector3(ChaHalf, 0.95f, 15.5f));
            // the altar, broken in two, and its fallen slab
            Color32 stone = Pick(Trim);
            Block(g, m.W(-0.75f, 1.45f, 14.0f), new Vector3(1.4f, 1.0f, 1.0f), Quaternion.Euler(0f, 3f, 0f), stone, 0.03f);
            Block(g, m.W(0.9f, 1.36f, 14.15f), new Vector3(1.2f, 0.8f, 0.95f), Quaternion.Euler(4f, -8f, 12f), Shade(stone, 0.92f), 0.03f);
            Block(g, m.W(-1.9f, 1.06f, 13.2f), new Vector3(1.3f, 0.18f, 0.8f), Quaternion.Euler(0f, 25f, -6f), Shade(stone, 0.85f), 0.02f);
            m.Solid("Altar", new Vector3(-1.5f, 0.95f, 13.45f), new Vector3(1.6f, 1.95f, 14.65f));
            m.Put("Sun inlay", miniKit.inlayBig, new Vector3(0f, 0.985f, 12.9f), 0f);
            m.Put("Great window", miniKit.windowBack, new Vector3(0f, 5.4f, 15.5f), 0f, 2.6f);
            m.Put("Window (NW)", miniKit.windowBack, new Vector3(-9f, 6.2f, 15.5f), 0f, 1.5f);
            m.Put("Window (NE)", miniKit.windowBack, new Vector3(9f, 6.2f, 15.5f), 0f, 1.5f);

            // ---------------------------------------------------------------- the blocked main door in the south wall
            {
                var door = new Arch(15.5f, 1.5f, 3.2f);
                Vector3 o = m.W(-15.5f, 0f, -15.5f);
                Ring(g, o, X, Y, Z, door, Trim, 0.32f, 0.06f, 9);
                if (miniRaidLook) BarredEntrance(g,m.W(0,0,-15.47f),Quaternion.identity,true);
                else
                {
                    ChaBox(g, m.W(-1.45f, 0f, -15.47f), m.W(-0.03f, 3.2f, -15.3f), Shade(Oak, 0.9f), 0.02f);
                    ChaBox(g, m.W(0.03f, 0f, -15.47f), m.W(1.45f, 3.2f, -15.3f), Oak, 0.02f);
                    ChaBox(g, m.W(-1.5f, 1.0f, -15.3f), m.W(1.5f, 1.14f, -15.22f), Iron, 0f);
                    ChaBox(g, m.W(-1.5f, 2.2f, -15.3f), m.W(1.5f, 2.34f, -15.22f), Iron, 0f);
                }
            }

            // ---------------------------------------------------------------- rubble, fallen stone
            // the heaps under the old holes, the fallen gallery, fallen arch stones and chips: cleared (run dry, no colliders)
            MDryRun(() =>
            {
                Rubble(g, m.W(-0.6f, 0f, -5.5f), 2.5f, 1.7f, 42, Ashlar);
                Rubble(g, m.W(0.3f, 0f, 7.0f), 2.4f, 1.6f, 40, Ashlar);
                Rubble(g, m.W(-10.6f, 0f, -5.7f), 2.3f, 1.6f, 36, Ashlar);
                Block(g, m.W(-11.7f, 0.65f, -6.4f), new Vector3(2.0f, 0.28f, 1.1f), Quaternion.Euler(10f, 15f, -20f), Pick(Floor), 0.02f);
                Block(g, m.W(-9.4f, 0.55f, -4.8f), new Vector3(1.5f, 0.26f, 0.9f), Quaternion.Euler(-8f, -35f, 14f), Pick(Floor), 0.02f);
                Rubble(g, m.W(9f, 0f, 10.5f), 1.8f, 1.1f, 20, Ashlar);
                ChaVoussoirs(m, new Vector3(2.4f, 0f, -7.6f), 8);
                ChaVoussoirs(m, new Vector3(6.0f, 0f, -4.0f), 6);
                ChaVoussoirs(m, new Vector3(-6.4f, 0f, 4.6f), 7);
                ChaVoussoirs(m, new Vector3(-6.0f, 0f, 9.0f), 6);
                Chips(g, m.W(-14f, 0f, -14f), m.W(14f, 0f, 14f), 40, Ashlar);
                Rubble(g, m.W(-7.0f, 0f, -12.2f), 0.9f, 0.5f, 10, Ashlar);
            });

            // ---------------------------------------------------------------- pews (some broken, some overturned)
            ChaPew(m, -2.45f, -13.6f, 0f, 0);
            ChaPew(m, -2.45f, -12.0f, 0f, 1);
            ChaPew(m, -2.4f, -10.6f, 3f, 2);
            ChaPew(m, 2.45f, -13.6f, 0f, 0);
            ChaPew(m, 2.5f, -12.0f, -2f, 0);
            ChaPew(m, 2.45f, -10.4f, 0f, 2);
            ChaPew(m, -2.6f, 9.6f, 0f, 0);
            ChaPew(m, 2.8f, 9.8f, 2f, 1);

            // ---------------------------------------------------------------- moss
            for (int i = 0; i < 26; i++)
            {
                float x = R(-14.8f, 14.8f), z = R(-14.8f, 14.8f);
                if (Mathf.Abs(x) < 4.2f && z > 10.1f) continue;
                if (x < -5.2f && x > -11.8f && z > -11.7f && z < -9.1f) continue;
                float w = R(0.5f, 1.3f), d = R(0.5f, 1.2f);
                Vector3 c = m.W(x, 0.075f, z);
                void Lay() => Tile(g, c + new Vector3(-w, 0, -d * R(0.7f, 1f)), c + new Vector3(w * R(0.7f, 1f), 0, -d), c + new Vector3(w, 0, d * R(0.7f, 1f)), c + new Vector3(-w * R(0.7f, 1f), 0, d), Y, Pick(Moss), 0.04f, 0.01f);
                // none across the stair to the crypt: a sheet of moss hung in the air there, level with the eyes on the way down
                if (x + w > 5.25f && x - w < 7.15f && z + d > CryptLip - 0.075f && z - d < 9.95f) MDryRun(Lay); else Lay();
            }

            // ---------------------------------------------------------------- study props
            m.Put("Sarcophagus (alcove)", miniKit.sarcA, new Vector3(14.8f, 0f, 10.8f), 90f);
            m.Solid("Sarcophagus", new Vector3(14.32f, 0f, 10.02f), new Vector3(15.28f, 1.1f, 11.58f));
            m.Put("Sarcophagus (east)", miniKit.sarcC, new Vector3(14.8f, 0f, 1.5f), 90f);
            m.Solid("Sarcophagus", new Vector3(14.32f, 0f, 0.72f), new Vector3(15.28f, 1.1f, 2.28f));
            m.Put("Sarcophagus (west)", miniKit.sarcB, new Vector3(-14.7f, 0f, 12.5f), 90f);
            m.Solid("Sarcophagus", new Vector3(-15.35f, 0f, 11.47f), new Vector3(-14.05f, 1.15f, 13.53f));
            m.Put("Window (E)", miniKit.windowSide, new Vector3(15.5f, 7.0f, 4f), 90f);
            m.Put("Window (E)", miniKit.windowSide, new Vector3(15.5f, 7.0f, 11.5f), 90f);
            m.Put("Window (W)", miniKit.windowSide, new Vector3(-15.5f, 7.0f, -11f), -90f);
            m.Put("Window (W)", miniKit.windowSide, new Vector3(-15.5f, 7.0f, -1f), -90f);

            // ---------------------------------------------------------------- monsters and chest (all on y = 0)
            m.Post(new Vector3(0f, 0f, -8.6f), 0f, "Nave");
            m.Post(new Vector3(9.5f, 0f, 5.5f), 90f, "EastAisle");
            m.Post(new Vector3(-8.0f, 0f, 12.5f), 180f, "WestAisle");
            m.Chest(new Vector3(13.8f, 0f, 12.8f));

            // ---------------------------------------------------------------- light
            Vector3 naveMin = new Vector3(-4.1f, -0.5f, -15.5f), naveMax = new Vector3(4.1f, 14f, 15.5f);
            Vector3 eastMin = new Vector3(4.1f, -0.5f, -15.5f), eastMax = new Vector3(15.5f, 9.2f, 15.5f);
            Vector3 westMin = new Vector3(-15.5f, -0.5f, -15.5f), westMax = new Vector3(-4.1f, 9.2f, 15.5f);
            Vector3 candle = new Vector3(1.45f, 0.88f, 0.38f), fire = new Vector3(2.86f, 1.48f, 0.59f);
            Vector3 cool = new Vector3(0.35f, 0.75f, 1.0f), moon = new Vector3(0.50f, 1.05f, 1.40f);
            // nave: moon through the holes, cool window glow, altar candles, sconces
            m.Lamp(new Vector3(0f, 6.5f, 0f), cool, 0.12f, 0f, naveMin, naveMax);
            m.Lamp(new Vector3(0f, 5.2f, 14.0f), cool, 0.16f, 0f, naveMin, naveMax);
            // east aisle and gallery
            m.Lamp(new Vector3(13.5f, 7.5f, 5.0f), new Vector3(0.30f, 0.70f, 1.0f), 0.14f, 0f, eastMin, eastMax);
            // west aisle and gallery
            m.Lamp(new Vector3(-13.5f, 7.5f, -11.0f), new Vector3(0.30f, 0.70f, 1.0f), 0.14f, 0f, westMin, westMax);

            m.Pool(new Vector3(0f, 1.9f, 13.7f), new Vector3(1.6f, 1.1f, 1.0f), 0.2f, 2f);

            ChaCrypt(m);
            ChaDress(m, naveMin, naveMax, eastMin, eastMax, westMin, westMax);

            ChaDetails(m);
        }

        // ------------------------------------------------------------------ chapel helpers

        /// <summary>Box between any two world corners.</summary>
        private static void ChaBox(Geo g, Vector3 a, Vector3 b, Color32 col, float bevel)
        {
            Box(g, Vector3.Min(a, b), Vector3.Max(a, b), col, bevel);
        }

        /// <summary>One intact round-arched bay of the clerestory (both faces, voussoirs, soffit); the bay starts at z = zA, 4 m long.</summary>
        private static void ChaBay(MiniModule m, float sx, float zA)
        {
            Geo g = m.g;
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            var arch = new Arch(2f, 1.6f, 0f);
            Vector3 nn = -sx * X, na = sx * X;
            Vector3 on = m.W(sx * ChaHalf, ChaCapY, zA), oa = m.W(sx * 4.75f, ChaCapY, zA);
            Skin(g, on, Z, Y, nn, 4f, 5f, 1.6f, 0.83f, Ashlar, new[] { arch });
            Skin(g, oa, Z, Y, na, 4f, 5f, 1.6f, 0.83f, Ashlar, new[] { arch });
            Ring(g, on, Z, Y, nn, arch, Trim, 0.3f, 0.06f, 7);
            Ring(g, oa, Z, Y, na, arch, Trim, 0.3f, 0.06f, 7);
            Reveal(g, on, Z, Y, nn, arch, 0.7f, Trim, false, 7);
            m.Solid("Spandrel", new Vector3(sx * ChaHalf, 5.9f, zA), new Vector3(sx * 4.75f, ChaSpring, zA + 4f));
        }

        /// <summary>Broken wall remains over a capital: both faces from y 4 up to 4 + h.</summary>
        private static void ChaStub(MiniModule m, float sx, float z0, float z1, float h)
        {
            Geo g = m.g;
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            Skin(g, m.W(sx * ChaHalf, ChaCapY, z0), Z, Y, -sx * X, z1 - z0, h, 0.7f, 0.6f, Ashlar);
            Skin(g, m.W(sx * 4.75f, ChaCapY, z0), Z, Y, sx * X, z1 - z0, h, 0.7f, 0.6f, Ashlar);
            Block(g, m.W(sx * 4.4f, ChaCapY + h + 0.08f, (z0 + z1) * 0.5f), new Vector3(0.8f, 0.18f, (z1 - z0) * 0.8f), Tumble(14f), Shade(Pick(Ashlar), 0.9f), 0.02f);
        }

        /// <summary>Cap course along the top of the clerestory (y 9) where the vault is gone, with gaps.</summary>
        private static void ChaCap(MiniModule m, float sx, float z0, float z1)
        {
            for (float z = z0; z < z1 - 0.05f;)
            {
                float len = Mathf.Min(R(0.7f, 1.2f), z1 - z);
                if (rng.NextDouble() > 0.3)
                    ChaBox(m.g, m.W(sx * ChaHalf, ChaSpring, z), m.W(sx * 4.75f, ChaSpring + R(0.15f, 0.45f), z + len), Pick(Trim), 0.02f);
                z += len;
            }
        }

        private static void ChapelPier(MiniModule m, Vector3 c, float x, float z, float y, float h)
        {
            // Same palette sequence as the two boxes and two single-colour drums.
            var foot = Pick(Trim);
            var shaft = Pick(Ashlar);
            Pick(Trim);
            Pick(Trim);
            StonePier(m.g, c, h, .41f, .41f, shaft, foot, true);
            m.Solid("Column", V3(x - .35f, y, z - .35f), V3(x + .35f, y + h, z + .35f));
        }

        /// <summary>Octagonal column h high (capital at the top), at local x,z, with its collider.</summary>
        private static void ChaColumn(MiniModule m, float lx, float lz, float h)
        {
            Geo g = m.g;
            Vector3 c = m.W(lx, 0f, lz);
            if (miniRaidLook)
            {
                ChapelPier(m, c, lx, lz, 0f, h);
                return;
            }
            ChaBox(g, c + new Vector3(-0.4f, 0f, -0.4f), c + new Vector3(0.4f, 0.35f, 0.4f), Pick(Trim), 0.03f);
            Drum(g, c, 0f, 0.3f, 0.35f, 0f, 0.26f, h - 0.3f, 8, Ashlar, true, 0f);
            Drum(g, c, 0f, 0.26f, h - 0.3f, 0f, 0.42f, h - 0.12f, 8, Trim, true, 0f);
            ChaBox(g, c + new Vector3(-0.46f, h - 0.12f, -0.46f), c + new Vector3(0.46f, h, 0.46f), Pick(Trim), 0.03f);
            // Paired collars terminate the shaft below the gallery corbel.
            MiniOwnRandom(8723,() =>
            {
                Drum(g,c,0,.341f,.36f,0,.301f,.5f,8,Trim,true,0);
                Drum(g,c,0,.308f,h-.47f,0,.308f,h-.365f,8,Trim,true,0);
                for (int j=0;j<8;j++)
                {
                    Vector3 v=Quaternion.Euler(0,45*j,0)*Vector3.forward;
                    Limb(g,c+v*.277f+Vector3.up*.458f,c+v*.246f+Vector3.up*(h-.43f),.034f,.028f,Ashlar[0],0f);
                }
            });
            m.Solid("Column", new Vector3(lx - 0.35f, 0f, lz - 0.35f), new Vector3(lx + 0.35f, h, lz + 0.35f));
        }

        /// <summary>A column snapped at <paramref name="stub"/> m, its drums lying along <paramref name="fall"/> and a small heap.</summary>
        private static void ChaBrokenColumn(MiniModule m, float lx, float lz, float stub, Vector3 fall, int drums)
        {
            Geo g = m.g;
            Vector3 c = m.W(lx, 0f, lz);
            fall.y = 0f; fall.Normalize();
            ChaBox(g, c + new Vector3(-0.4f, 0f, -0.4f), c + new Vector3(0.4f, 0.35f, 0.4f), Pick(Trim), 0.03f);
            BrokenShaft(g, c + Vector3.up * 0.35f, 0.26f, stub, Ashlar);
            m.Solid("ColumnStub", new Vector3(lx - 0.35f, 0f, lz - 0.35f), new Vector3(lx + 0.35f, stub + 0.4f, lz + 0.35f));
            FallenDrums(g, c + fall * 0.9f, fall, 0.27f, 0.85f, drums, Ashlar);
            Rubble(g, c + fall * 1.2f, 0.9f, 0.5f, 9, Ashlar);
        }

        private static void ChaVaultSeg(MiniModule m, float z0, float z1, float[] ribs)
        {
            Vault(m.g, m.W(-ChaHalf, ChaSpring, z0), Vector3.forward, z1 - z0, Vector3.right, ChaHalf * 2f, ChaRise, 10, Web, Trim, ribs);
        }

        /// <summary>Broken rib end springing from one side of the vault; side -1 west, +1 east; <paramref name="th"/> radians of arc.</summary>
        private static void ChaRibStub(MiniModule m, float z, float side, float th)
        {
            float half = ChaHalf;
            Vector3 P(float t, float zz, float inset)
            {
                Vector3 inn = (Vector3.right * (Mathf.Cos(t) / half) - Vector3.up * (Mathf.Sin(t) / ChaRise)).normalized;
                return m.W(-half * Mathf.Cos(t),ChaSpring + ChaRise * Mathf.Sin(t), zz) + inn * inset;
            }
            const int steps = 3;
            for (int s = 0; s < steps; s++)
            {
                float t0 = th * s / steps, t1 = th * (s + 1) / steps;
                if (side > 0f) { t0 = Mathf.PI - t0; t1 = Mathf.PI - t1; }
                Hexa(m.g, new[]
                {
                    P(t0, z - 0.2f, -0.02f), P(t0, z + 0.2f, -0.02f), P(t1, z + 0.2f, -0.02f), P(t1, z - 0.2f, -0.02f),
                    P(t0, z - 0.2f, 0.2f), P(t0, z + 0.2f, 0.2f), P(t1, z + 0.2f, 0.2f), P(t1, z - 0.2f, 0.2f)
                }, Pick(Trim), 0f);
            }
        }

        /// <summary>Gallery slab on x 11.5..15.5 (east) or -15.5..-11.5 (west) between z0 and z1: floor at y 4, underside at 3.6, front and end faces.</summary>
        private static void ChaGallerySlab(MiniModule m, float sx, float z0, float z1)
        {
            Geo g = m.g;
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            float xa = sx > 0f ? 11.5f : -15.5f, xb = sx > 0f ? 15.5f : -11.5f;
            MiniFloor(m, xa, z0, xb, z1, 4f, Floor, 0.3f, 1.25f);
            MiniCeiling(m, xa, z0, xb, z1, 3.6f, 1.8f);
            Skin(g, m.W(sx * 11.5f, 3.6f, z0), Z, Y, -sx * X, z1 - z0, 0.4f, 1.3f, 0.55f, Trim);
            Skin(g, m.W(xa, 3.6f, z0), X, Y, -Z, 4f, 0.4f, 1.3f, 0.55f, Trim);
            Skin(g, m.W(xa, 3.6f, z1), X, Y, Z, 4f, 0.4f, 1.3f, 0.55f, Trim);
        }

        /// <summary>Balustrade along a gallery edge: 1 m balusters under a rail, runs broken at random and over [gapA, gapB]. Each run has a collider.</summary>
        private static void ChaBalustrade(MiniModule m, float sx, float z0, float z1, float gapA, float gapB)
        {
            Geo g = m.g;
            float x = sx * 11.66f, y = 4f;
            int n = Mathf.Max(1, Mathf.RoundToInt(z1 - z0));
            float seg = (z1 - z0) / n;
            float runStart = float.NaN;
            for (int k = 0; k <= n; k++)
            {
                float zs = z0 + k * seg, mid = zs + seg * 0.5f;
                bool keep = k < n && !(mid > gapA && mid < gapB) && rng.NextDouble() > 0.28;
                if (keep)
                {
                    if (float.IsNaN(runStart)) runStart = zs;
                    Color32 cut=Pick(Trim);
                    ChaBox(g,m.W(x-.115f,y,mid-.12f),m.W(x+.115f,y+.15f,mid+.12f),cut,.014f);
                    if (miniRaidLook)
                        FacedBlock(g,m.W(x,y+.42f,mid),V3(.152f,.54f,.148f),Quaternion.identity,CutTint(cut),Flutes,.015f);
                    else ChaBox(g,m.W(x-.076f,y+.15f,mid-.074f),m.W(x+.076f,y+.69f,mid+.074f),cut,.019f);
                    ChaBox(g,m.W(x-.115f,y+.69f,mid-.12f),m.W(x+.115f,y+.82f,mid+.12f),cut,.014f);
                }
                else if (!float.IsNaN(runStart))
                {
                    float runEnd = zs;
                    Color32 cap = Pick(Trim);
                    if (miniRaidLook) Coping(g,m.W(x,y+.91f,runStart),m.W(x,y+.91f,runEnd),.24f,.18f,cap);
                    else ChaBox(g, m.W(x - .12f, y + .82f, runStart), m.W(x + .12f, y + 1f, runEnd), cap, 0f);
                    ChaBox(g, m.W(x - 0.14f, y, runStart - 0.06f), m.W(x + 0.14f, y + 1.05f, runStart + 0.12f), Pick(Trim), 0f);
                    ChaBox(g, m.W(x - 0.14f, y, runEnd - 0.12f), m.W(x + 0.14f, y + 1.05f, runEnd + 0.06f), Pick(Trim), 0f);
                    m.Solid("Balustrade", new Vector3(x - 0.14f, y, runStart), new Vector3(x + 0.14f, y + 1.0f, runEnd));
                    runStart = float.NaN;
                }
            }
        }

        private static void ChaStair(MiniModule m)
        {
            // Turn the foot away from the south portal. Leave a 1.75 m lane by the arcade.
            ArchiveFlight(m,new Vector3(-7.5f,0,-6.4f),Vector3.back,2f,10);
            ChaBox(m.g,m.W(-8.5f,0,-11.4f),m.W(-6.5f,2,-9.4f),Ashlar[0],.02f);
            m.Solid("Landing",new Vector3(-8.5f,0,-11.4f),new Vector3(-6.5f,2,-9.4f));
            ArchiveFlight(m,new Vector3(-8.5f,2,-10.4f),Vector3.left,2f,10);
            ChaBox(m.g,m.W(-11.5f,0,-11.4f),m.W(-8.5f,2,-9.4f),Ashlar[1],.015f);
            m.Solid("StairBase",new Vector3(-11.5f,0,-11.4f),new Vector3(-8.5f,2,-9.4f));
        }

        /// <summary>
        /// Lower level: a barrel-vaulted crypt under the north nave (x -5.5..5.5, z 1..14, floor y -4, vault crown -0.55, under the
        /// floor slab -0.4..0) entered by a stair from the east aisle (x 5.5..6.9, top edge z 9.875 going south, 19 risers of 0.2,
        /// treads 0.25 with edges at .125/.375/.625/.875) to a landing (z 3..5.125) and a doorway in the crypt east wall.
        /// </summary>
        private static void ChaCrypt(MiniModule m)
        {
            Geo g = m.g;
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            const float fy = -4f;
            Vector3 crMin = new Vector3(-5.6f, -4.5f, 0.9f), crMax = new Vector3(7.0f, -0.45f, 14.3f);

            // floors
            MiniFloor(m, -5.5f, 1f, 5.5f, 14f, fy, Floor, 0.3f, 1.25f);
            MiniFloor(m, 5.5f, 3f, 6.9f, 5.125f, fy, Floor, 0.3f, 1.2f);

            // hall walls up to the vault spring (-1.6), end walls to the slab underside (-0.5)
            Skin(g, m.W(-5.5f, fy, 1f), Z, Y, X, 13f, 2.4f, 1.1f, 0.6f, Ashlar);
            Skin(g, m.W(5.5f, fy, 1f), Z, Y, -X, 2.6f, 2.4f, 1.1f, 0.6f, Ashlar);
            Skin(g, m.W(5.5f, -2f, 3.6f), Z, Y, -X, 1.2f, 0.4f, 1.1f, 0.6f, Ashlar);
            Skin(g, m.W(5.5f, fy, 4.8f), Z, Y, -X, 9.2f, 2.4f, 1.1f, 0.6f, Ashlar);
            Skin(g, m.W(-5.5f, fy, 1f), X, Y, Z, 11f, 3.5f, 1.1f, 0.55f, Ashlar);
            Skin(g, m.W(-5.5f, fy, 14f), X, Y, -Z, 11f, 3.5f, 1.1f, 0.55f, Ashlar);
            // landing and stairwell, faces towards the stair
            Skin(g, m.W(5.5f, fy, 3f), Z, Y, X, 0.6f, 3.5f, 1.1f, 0.55f, Ashlar);
            Skin(g, m.W(5.5f, -2f, 3.6f), Z, Y, X, 1.2f, 1.5f, 1.1f, 0.55f, Ashlar);
            // the walls reach the aisle floor along the opening and stop at the slab under it
            void Well(float lip)
            {
                Skin(g, m.W(5.5f, fy, 4.8f), Z, Y, X, lip - 4.8f, 3.5f, 1.1f, 0.55f, Ashlar);
                Skin(g, m.W(5.5f, fy, lip), Z, Y, X, 9.875f - lip, 4f, 1.1f, 0.55f, Ashlar);
                Skin(g, m.W(6.9f, fy, 3f), Z, Y, -X, lip - 3f, 3.5f, 1.1f, 0.55f, Ashlar);
                Skin(g, m.W(6.9f, fy, lip), Z, Y, -X, 9.875f - lip, 4f, 1.1f, 0.55f, Ashlar);
            }
            MDryRun(() => Well(6.875f));
            Skin(g, m.W(5.5f, fy, 3f), X, Y, Z, 1.4f, 3.5f, 1.1f, 0.55f, Ashlar);
            MDryRun(() => MiniCeiling(m, 5.5f, 3f, 6.9f, 6.875f, -0.5f, 1.4f));
            MiniOwnRandom(241231, () =>
            {
                Well(CryptLip);
                MiniCeiling(m, 5.5f, 3f, 6.9f, CryptLip, -0.5f, 1.4f);
            });
            // wall colliders (outside the visible hall, thin at the stair)
            m.Solid("CryptWall", new Vector3(-5.9f, fy - 0.4f, 1f), new Vector3(-5.5f, -0.5f, 14f));
            m.Solid("CryptWall", new Vector3(-5.9f, fy - 0.4f, 0.6f), new Vector3(7.1f, -0.5f, 1f));
            m.Solid("CryptWall", new Vector3(-5.9f, fy - 0.4f, 14f), new Vector3(5.5f, -0.5f, 14.4f));
            m.Solid("CryptWall", new Vector3(5.4f, fy - 0.4f, 1f), new Vector3(5.5f, -0.5f, 3.6f));
            m.Solid("CryptWall", new Vector3(5.4f, -2f, 3.6f), new Vector3(5.5f, -0.5f, 4.8f));
            m.Solid("CryptWall", new Vector3(5.4f, fy - 0.4f, 4.8f), new Vector3(5.5f, 0f, 14f));
            m.Solid("StairWall", new Vector3(5.5f, fy - 0.4f, 2.9f), new Vector3(6.9f, -0.5f, 3f));
            m.Solid("StairWall", new Vector3(6.9f, fy - 0.4f, 2.9f), new Vector3(7.1f, 0f, 9.875f));

            // the stair: step k covers z (9.875 - 0.25k, 9.875 - 0.25(k-1)), top y = -0.2k
            for (int k = 1; k <= 19; k++)
            {
                float z1 = 9.875f - 0.25f * (k - 1), z0 = z1 - 0.25f, top = -0.2f * k;
                MasonStep(g, m.W(5.5f, fy, z0), m.W(6.9f, top, z1), Pick(Trim), 0.01f);
                m.Solid("CryptStep", new Vector3(5.5f, fy, z0), new Vector3(6.9f, top, z1));
            }
            // kerbs round the opening in the aisle floor
            const float kerb = CryptLip - 0.075f;
            ChaBox(g, m.W(5.3f, 0f, CryptLip), m.W(5.5f, 0.9f, 9.875f), Pick(Trim), 0.02f);
            ChaBox(g, m.W(6.9f, 0f, CryptLip), m.W(7.1f, 0.9f, 9.875f), Pick(Trim), 0.02f);
            ChaBox(g, m.W(5.25f, 0.9f, kerb), m.W(5.55f, 1.05f, 9.95f), Pick(Trim), 0.02f);
            ChaBox(g, m.W(6.85f, 0.9f, kerb), m.W(7.15f, 1.05f, 9.95f), Pick(Trim), 0.02f);
            m.Solid("Kerb", new Vector3(5.25f, 0f, kerb), new Vector3(5.5f, 1.05f, 9.95f));
            m.Solid("Kerb", new Vector3(6.9f, 0f, kerb), new Vector3(7.15f, 1.05f, 9.95f));
            // the edges of the aisle floor over the foot of the stair and above its first step, open to the dark before
            MiniOwnRandom(241225, () =>
            {
                Skin(g, m.W(5.5f, -0.5f, CryptLip), X, Y, Z, 1.4f, 0.5f, 1.1f, 0.5f, Ashlar);
                Skin(g, m.W(5.5f, -0.2f, 9.875f), X, Y, -Z, 1.4f, 0.2f, 1.4f, 0.2f, Trim);
            });
            StepJoint(m, new Vector3(5.5f, -0.2f, 9.875f), new Vector3(6.9f, -0.2f, 9.875f), -Z);

            // vault: ribs over the pier rows; piers along x = +-2.4
            Vault(g, m.W(-5.5f, -1.6f, 1f), Z, 13f, X, 11f, 1.05f, 12, Web, Trim, new[] { 3f, 6.5f, 10f });
            foreach (float sx in new[] { -1f, 1f })
                foreach (float z in new[] { 4f, 7.5f, 11f })
                    ChaColumnY(m, sx * 2.4f, z, fy, 3.1f);

            // blind tomb arches over the west and north tombs
            {
                Vector3 ow = m.W(-5.5f, fy, 1f);
                Ring(g, ow, Z, Y, X, new Arch(2.5f, 0.6f, 1.2f), Trim, 0.3f, 0.06f, 5);
                Ring(g, ow, Z, Y, X, new Arch(6.0f, 0.6f, 1.2f), Trim, 0.3f, 0.06f, 5);
                Vector3 on = m.W(-5.5f, fy, 14f);
                Ring(g, on, X, Y, -Z, new Arch(5.5f, 0.6f, 1.2f), Trim, 0.3f, 0.06f, 5);
                Ring(g, on, X, Y, -Z, new Arch(9.0f, 0.6f, 1.2f), Trim, 0.3f, 0.06f, 5);
            }
            m.Put("Tomb", miniKit.sarcC, new Vector3(-4.85f, fy, 3.5f), 90f);
            m.Solid("Tomb", new Vector3(-5.33f, fy, 2.72f), new Vector3(-4.37f, fy + 1.1f, 4.28f));
            m.Put("Tomb", miniKit.sarcA, new Vector3(-4.85f, fy, 7.0f), 90f);
            m.Solid("Tomb", new Vector3(-5.33f, fy, 6.22f), new Vector3(-4.37f, fy + 1.1f, 7.78f));
            KitSkull(m, new Vector3(-4.85f, fy + 1.5f, 3.5f), 90f);
            KitCandles(m, new Vector3(-4.85f, fy + 1.42f, 7.0f), 0.2f, 4, crMin, crMax);
            KitCoffin(m, new Vector3(0f, fy, 13.0f), 90f, false);
            KitCoffin(m, new Vector3(3.9f, fy, 12.7f), 90f, true);
            KitUrnCluster(m, new Vector3(4.2f, fy, 8.5f), 0.9f, 3);
            KitBonePile(m, new Vector3(3.6f, fy, 2.4f), 0.5f);
            KitBonePile(m, new Vector3(-3.0f, fy, 5.0f), 0.4f);
            KitSkull(m, new Vector3(-2.6f, fy, 9.0f), 160f);

            // collapsed north-west corner: its heap and fallen blocks cleared (run dry)
            MDryRun(() =>
            {
                Rubble(g, m.W(-4.2f, fy, 12.3f), 2.3f, 1.5f, 26, Ashlar);
                m.Solid("CryptHeap", new Vector3(-5.4f, fy, 11.2f), new Vector3(-3.0f, fy + 1.2f, 13.8f));
                for (int i = 0; i < 5; i++)
                    Block(g, m.W(R(-3.6f, -1.8f), fy + 0.22f, R(9.8f, 12.6f)), new Vector3(R(0.7f, 0.95f), R(0.4f, 0.5f), R(0.35f, 0.45f)), Tumble(25f), Pick(Trim), 0.02f);
            });

            // light: every lamp has its source
            KitCandelabrum(m, new Vector3(1.3f, fy, 10.0f), crMin, crMax);
            KitCandelabrum(m, new Vector3(-1.3f, fy, 3.0f), crMin, crMax);
            KitHangingLantern(m, new Vector3(0f, -1.55f, 7.5f), new Vector3(0f, -0.62f, 7.5f), crMin, crMax);
            KitHangingLantern(m, new Vector3(6.2f, -1.55f, 4.0f), new Vector3(6.2f, -0.5f, 4.0f), crMin, crMax);
            m.lampGain[m.lamps.Count - 1] = 0.21f;   // the stair is 1.4 m wide: at full strength its walls burned out
            KitWallTorch(m, new Vector3(-5.5f, -2.4f, 5.2f), 270f, crMin, crMax);
            KitWallTorch(m, new Vector3(6.9f, -1.0f, 7.8f), 90f, crMin, crMax);
            // merged with the lantern below, its light stood under the floor behind the slab's edge: the edge beside the torch
            // stayed dark and sparkled in the cracks of its stone
            m.ownLamps.Add(m.lamps.Count - 1);
            m.lampGain[m.lamps.Count - 1] = 0.2f;
        }

        /// <summary>ChaColumn with its base at local y0.</summary>
        private static void ChaColumnY(MiniModule m, float lx, float lz, float y0, float h)
        {
            Geo g = m.g;
            Vector3 c = m.W(lx, y0, lz);
            if (miniRaidLook)
            {
                ChapelPier(m, c, lx, lz, y0, h);
                return;
            }
            ChaBox(g, c + new Vector3(-0.4f, 0f, -0.4f), c + new Vector3(0.4f, 0.35f, 0.4f), Pick(Trim), 0.03f);
            Drum(g, c, 0f, 0.3f, 0.35f, 0f, 0.26f, h - 0.3f, 8, Ashlar, true, 0f);
            Drum(g, c, 0f, 0.26f, h - 0.3f, 0f, 0.42f, h - 0.12f, 8, Trim, true, 0f);
            ChaBox(g, c + new Vector3(-0.46f, h - 0.12f, -0.46f), c + new Vector3(0.46f, h, 0.46f), Pick(Trim), 0.03f);
            m.Solid("Column", new Vector3(lx - 0.35f, y0, lz - 0.35f), new Vector3(lx + 0.35f, y0 + h, lz + 0.35f));
        }

        /// <summary>Detail pass: extra light first, then wall wear, floor layers, ceiling growth and vignettes on every level.</summary>
        private static void ChaDetails(MiniModule m)
        {
            Vector3 nMin = new Vector3(-4.1f, -0.5f, -15.5f), nMax = new Vector3(4.1f, 14f, 15.5f);
            Vector3 eMin = new Vector3(4.1f, -0.5f, -15.5f), eMax = new Vector3(15.5f, 9.2f, 15.5f);
            Vector3 wMin = new Vector3(-15.5f, -0.5f, -15.5f), wMax = new Vector3(-4.1f, 9.2f, 15.5f);
            Vector3 toS = new Vector3(0f, 0f, 1f), toE = new Vector3(1f, 0f, 0f), toW = new Vector3(-1f, 0f, 0f), toN = new Vector3(0f, 0f, -1f);
            const float fy = -4f;

            // ---- light first: nothing walkable farther than about 6 m from a source
            KitWallTorch(m, new Vector3(-12.0f, 2.2f, -15.5f), 180f, wMin, wMax);
            KitWallTorch(m, new Vector3(12.0f, 2.2f, -15.5f), 180f, eMin, eMax);
            KitWallTorch(m, new Vector3(15.5f, 2.2f, -12.5f), 90f, eMin, eMax);
            KitWallTorch(m, new Vector3(-15.5f, 2.2f, -12.0f), 270f, wMin, wMax);
            KitWallTorch(m, new Vector3(15.5f, 2.4f, 13.8f), 90f, eMin, eMax);
            KitWallTorch(m, new Vector3(-15.5f, 2.4f, 14.8f), 270f, wMin, wMax);
            KitWallTorch(m, new Vector3(-15.5f, 5.8f, -12.5f), 270f, wMin, wMax);
            KitWallTorch(m, new Vector3(15.5f, 5.8f, -2.0f), 90f, eMin, eMax);
            KitHangingLantern(m, new Vector3(0f, 6.8f, -11.5f), new Vector3(0f, 12.9f, -11.5f), nMin, nMax);

            // ---- walls: cracks, missing bricks, salt, moss
            DetWallCracks(m, new Vector3(-13f, 0f, -15.5f), toS, 4f, 8f, 3);
            DetWallCracks(m, new Vector3(12.5f, 0f, -15.5f), toS, 5f, 8f, 3);
            DetMissingBricks(m, new Vector3(12.5f, 0f, -15.5f), toS, 3f, 3f, 2);
            DetWallCracks(m, new Vector3(15.5f, 0f, -13f), toW, 4f, 8f, 3);
            DetWallCracks(m, new Vector3(15.5f, 4.2f, 0.5f), toW, 3.5f, 5f, 2);
            DetMissingBricks(m, new Vector3(15.5f, 0f, -3f), toW, 3f, 3f, 2);
            DetSaltStain(m, new Vector3(15.5f, 4.2f, 4f), toW, 2.4f, 1.45f);
            DetSaltStain(m, new Vector3(15.5f, 4.2f, 11.5f), toW, 2.4f, 1.45f);
            DetWallCracks(m, new Vector3(-15.5f, 0f, -13.5f), toE, 3f, 3.2f, 2);
            DetWallCracks(m, new Vector3(-15.5f, 4.2f, 2f), toE, 2f, 5f, 2);
            DetMissingBricks(m, new Vector3(-15.5f, 0f, 3f), toE, 3f, 3f, 2);
            DetMossWall(m, new Vector3(-15.5f, 0f, -4.6f), toE, 2.6f, 4f);
            DetSaltStain(m, new Vector3(-15.5f, 4.2f, -11f), toE, 2.4f, 1.45f);
            DetSaltStain(m, new Vector3(-15.5f, 4.2f, -1f), toE, 2.4f, 1.45f);
            DetWallCracks(m, new Vector3(10.5f, 0f, 15.5f), toN, 4f, 8f, 2);
            DetWallCracks(m, new Vector3(-11f, 0f, 15.5f), toN, 4f, 8f, 2);
            DetMissingBricks(m, new Vector3(-11f, 0f, 15.5f), toN, 3f, 3f, 2);
            DetSaltStain(m, new Vector3(-9f, 0.5f, 15.5f), toN, 2f, 4.3f);
            DetSaltStain(m, new Vector3(9f, 0.5f, 15.5f), toN, 2f, 4.3f);
            // arcade: above the arch rings, both faces
            DetWallCracks(m, new Vector3(4.05f, 6.4f, 4f), toW, 10f, 2.4f, 3);
            DetWallCracks(m, new Vector3(-4.05f, 6.4f, -4f), toE, 10f, 2.4f, 3);
            DetMissingBricks(m, new Vector3(4.05f, 6.4f, 0f), toW, 6f, 2.4f, 2);
            DetWallCracks(m, new Vector3(4.75f, 6.4f, 6f), toE, 10f, 2.4f, 2);
            DetWallCracks(m, new Vector3(-4.75f, 6.4f, -4f), toW, 10f, 2.4f, 2);
            DetWallCracks(m, new Vector3(4.05f, 1.0f, 12.75f), toW, 5f, 6f, 3);
            DetWallCracks(m, new Vector3(-4.05f, 1.0f, 12.75f), toE, 5f, 6f, 3);
            DetWallCracks(m, new Vector3(4.05f, 0f, -12.75f), toW, 5f, 8f, 3);
            DetWallCracks(m, new Vector3(-4.05f, 0f, -12.75f), toE, 5f, 8f, 3);
            DetWallCracks(m, new Vector3(4.75f, 0f, -12.75f), toE, 5f, 8f, 2);
            DetWallCracks(m, new Vector3(-4.75f, 0f, -12.75f), toW, 5f, 8f, 2);
            DetWallCracks(m, new Vector3(4.75f, 0f, 12.75f), toE, 5f, 8f, 2);
            DetWallCracks(m, new Vector3(-4.75f, 0f, 12.75f), toW, 5f, 8f, 2);
            // focal wall: runes beside the window, friezes along the clerestory and the altar wall
            DetCarvedRunes(m, new Vector3(-3.0f, 1.3f, 15.5f), toN, 1.6f, 2.2f);
            DetCarvedRunes(m, new Vector3(3.0f, 1.3f, 15.5f), toN, 1.6f, 2.2f);
            DetFrieze(m, new Vector3(0f, 0f, 15.5f), toN, 14f, 8.4f);
            DetFrieze(m, new Vector3(ChaHalf, 0f, 4f), toW, 12f, 8.9f);
            DetFrieze(m, new Vector3(-ChaHalf, 0f, -4f), toE, 12f, 8.9f, true);
            // empty sconces between the lit ones
            DetEmptySconce(m, new Vector3(-5.2f, 2.5f, -15.5f), toS);
            DetEmptySconce(m, new Vector3(5.2f, 2.5f, -15.5f), toS);
            DetEmptySconce(m, new Vector3(15.5f, 2.4f, -5.0f), toW);
            DetEmptySconce(m, new Vector3(-15.5f, 2.4f, 2.0f), toE);
            DetEmptySconce(m, new Vector3(-6.0f, 2.5f, 15.5f), toN);
            DetEmptySconce(m, new Vector3(6.5f, 2.5f, 15.5f), toN);

            // ---- floors: wall-foot debris, scatter, puddles, drains, moss, webs
            DetWallBaseDebris(m, new Vector3(-13f, 0f, -15.5f), toS, 4f);
            DetWallBaseDebris(m, new Vector3(13f, 0f, -15.5f), toS, 4f);
            DetWallBaseDebris(m, new Vector3(15.5f, 0f, -13f), toW, 4f);
            DetWallBaseDebris(m, new Vector3(-15.5f, 0f, 3.5f), toE, 4f);
            DetWallBaseDebris(m, new Vector3(10f, 0f, 15.5f), toN, 5f);
            DetWallBaseDebris(m, new Vector3(-9f, 0f, 15.5f), toN, 5f);
            DetWallBaseDebris(m, new Vector3(0f, fy, 14f), toN, 5f);
            DetFloorDebris(m, new Vector3(-15f, 0f, -15f), new Vector3(-10.5f, 0f, -12f), 2f);
            DetFloorDebris(m, new Vector3(10f, 0f, -15f), new Vector3(15f, 0f, -11.5f), 1.5f);
            DetFloorDebris(m, new Vector3(9.5f, 0f, 11f), new Vector3(12.5f, 0f, 15f), 1.5f);
            DetFloorDebris(m, new Vector3(-15f, 0f, 10.5f), new Vector3(-9.5f, 0f, 15f), 1.5f);
            DetFloorDebris(m, new Vector3(12f, 4f, -4f), new Vector3(15f, 4f, 15f), 1.5f);
            DetFloorDebris(m, new Vector3(-15f, 4f, -15f), new Vector3(-12f, 4f, -9f), 2f);
            DetFloorDebris(m, new Vector3(-4.5f, fy, 1.5f), new Vector3(4.5f, fy, 12f), 1f);
            DetPuddle(m, new Vector3(2.0f, 0f, -2.8f), 1.6f, 1.0f);
            DetPuddle(m, new Vector3(-2.3f, 0f, 5.0f), 1.5f, 1.1f);
            DetPuddle(m, new Vector3(-8.0f, 0f, -2.2f), 1.4f, 1.0f);
            DetPuddle(m, new Vector3(7.8f, 0f, 12.6f), 1.2f, 1.0f);
            DetPuddle(m, new Vector3(2.0f, fy, 6.0f), 1.2f, 0.9f);
            DetPuddle(m, new Vector3(6.2f, fy, 3.6f), 0.9f, 0.7f);
            DetIronGrate(m, new Vector3(0f, 0f, -14.4f), 0.8f, 1.2f);
            DetIronGrate(m, new Vector3(0f, fy, 5.0f), 0.7f, 1.0f);
            DetMossFloor(m, new Vector3(-9.0f, 0f, -8.0f), 1.6f);
            DetMossFloor(m, new Vector3(3.6f, 0f, 5.0f), 1.2f);
            DetMossFloor(m, new Vector3(10.0f, 0f, 7.6f), 1.4f);
            DetMossFloor(m, new Vector3(2.5f, fy, 6.5f), 1.2f);
            DetWebStrands(m, new Vector3(15.5f, 9f, 10f), toW, Vector3.down, 1.2f);
            DetWebStrands(m, new Vector3(-15.5f, 9f, 12f), toE, Vector3.down, 1.2f);
            DetWebStrands(m, new Vector3(-5.5f, -1.8f, 1f), toE, toS, 0.9f);
            DetWebStrands(m, new Vector3(5.5f, -1.8f, 14f), toW, toN, 0.9f);
            DetWebStrands(m, new Vector3(-5.5f, -1.8f, 14f), toE, toN, 0.9f);

            // ---- ceilings: roots and drip stone under the open roofs
            MDryRun(() =>
            {
                DetRoots(m, new Vector3(-8.7f, 9f, -5.8f), 6f, 3);
                DetRoots(m, new Vector3(11.2f, 9f, 10.5f), 5f, 3);
                DetRoots(m, new Vector3(1.0f, 12.85f, -9.6f), 6f, 3);
                DetRoots(m, new Vector3(1.2f, 12.8f, 10.7f), 5f, 3);
                DetRoots(m, new Vector3(-1.2f, 12.8f, -1.4f), 5f, 2);
            });
            DetRoots(m, new Vector3(-3.5f, -0.8f, 11.0f), 2.2f, 3);
            DetStalactites(m, new Vector3(0.5f, -0.6f, 3.5f), 1.0f, 4);
            DetStalactites(m, new Vector3(-6.0f, 9f, -7.0f), 1.5f, 4);
            DetStalactites(m, new Vector3(13.0f, 9f, -12.0f), 2.0f, 4);

            // ---- story: a dead adventurer against the stair kerb, an offering shrine, collapsed shelves, a rat nest
            DetDeadAdventurer(m, new Vector3(7.55f, 0f, 8.4f), 90f, true);
            DetOfferingShrine(m, new Vector3(-15.5f, 0f, 4.5f), 90f, wMin, wMax);
            DetCollapsedShelf(m, new Vector3(-4.2f, fy, 8.1f), 0f);
            DetRatNest(m, new Vector3(-3.5f, fy, 2.0f));
            DetCollapsedShelf(m, new Vector3(-13.6f, 4f, -15.2f), 0f);
        }

        /// <summary>Dressing pass: light sources with visible bodies (each registers its own lamp), banners, rugs, coffins, statues, urns, bones.</summary>
        private static void ChaDress(MiniModule m, Vector3 nMin, Vector3 nMax, Vector3 eMin, Vector3 eMax, Vector3 wMin, Vector3 wMax)
        {
            Color32 white = C(255, 255, 255, 5);
            // altar: candle clusters on the two halves, candelabra at the platform corners, lectern table with books
            KitCandles(m, new Vector3(-0.75f, 1.95f, 14.0f), 0.3f, 5, nMin, nMax);
            KitCandles(m, new Vector3(0.9f, 1.76f, 14.15f), 0.2f, 3, nMin, nMax);
            KitCandelabrum(m, new Vector3(-3.0f, 0.95f, 14.5f), nMin, nMax);
            KitCandelabrum(m, new Vector3(3.0f, 0.95f, 14.5f), nMin, nMax);
            KitAltarTable(m, new Vector3(2.7f, 0.95f, 13.05f), 0f);
            KitBookStack(m, new Vector3(2.3f, 1.93f, 13.05f), 3);
            KitScroll(m, new Vector3(3.2f, 1.93f, 13.1f), 20f);
            // wall torches: nave south wall, nave faces and aisle faces of the arcade end walls, gallery walls
            KitWallTorch(m, new Vector3(-3.2f, 2.5f, -15.5f), 180f, nMin, nMax);
            KitWallTorch(m, new Vector3(3.2f, 2.5f, -15.5f), 180f, nMin, nMax);
            KitWallTorch(m, new Vector3(ChaHalf, 2.6f, 12.8f), 90f, nMin, nMax);
            KitWallTorch(m, new Vector3(-ChaHalf, 2.6f, 12.8f), 270f, nMin, nMax);
            KitWallTorch(m, new Vector3(4.75f, 2.6f, 12.8f), 270f, eMin, eMax);
            KitWallTorch(m, new Vector3(-4.75f, 2.6f, 12.8f), 90f, wMin, wMax);
            KitWallTorch(m, new Vector3(15.5f, 5.8f, 9f), 90f, eMin, eMax);
            KitWallTorch(m, new Vector3(-15.5f, 5.8f, -1f), 270f, wMin, wMax);
            // braziers in the aisles, hanging lanterns under the aisle roofs, the chandelier in the intact nave stretch
            KitBrazier(m, new Vector3(6.3f, 0f, -3.0f), eMin, eMax);
            KitBrazier(m, new Vector3(-6.0f, 0f, -5.0f), wMin, wMax);
            KitHangingLantern(m, new Vector3(9.0f, 5.6f, -9.0f), new Vector3(9.0f, 9f, -9.0f), eMin, eMax);
            KitHangingLantern(m, new Vector3(9.0f, 5.6f, 3.0f), new Vector3(9.0f, 9f, 3.0f), eMin, eMax);
            KitHangingLantern(m, new Vector3(-8.0f, 5.6f, -9.0f), new Vector3(-8.0f, 9f, -9.0f), wMin, wMax);
            KitHangingLantern(m, new Vector3(-8.5f, 5.6f, 9.0f), new Vector3(-8.5f, 9f, 9.0f), wMin, wMax);
            KitChandelier(m, new Vector3(0f, 8.4f, 0.5f), 0.75f, 6, new Vector3(0f, 12.9f, 0.5f), nMin, nMax);
            // candles on pews and by the chest
            KitCandles(m, new Vector3(-2.0f, 0.49f, -13.6f), 0.12f, 3, nMin, nMax);
            KitCandles(m, new Vector3(2.9f, 0.49f, -12.0f), 0.12f, 3, nMin, nMax);
            KitCandles(m, new Vector3(13.2f, 0f, 12.0f), 0.25f, 4, eMin, eMax);
            // the fallen chandelier that lay in the nave rubble: cleared with it (run dry)
            MDryRun(() =>
            {
                var x = new KitXf(m, new Vector3(0.7f, 0.75f, -4.0f), Quaternion.Euler(14f, 30f, 11f));
                const int n = 7;
                for (int i = 0; i < n - 1; i++)
                {
                    float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                    KitLimb(x, new Vector3(Mathf.Cos(a0) * 0.75f, 0f, Mathf.Sin(a0) * 0.75f), new Vector3(Mathf.Cos(a1) * 0.75f, 0f, Mathf.Sin(a1) * 0.75f), 0.02f, 0.02f, Shade(Iron, 1.1f));
                    KitCandleG(m.g, x.P(Mathf.Cos(a0) * 0.75f, 0.02f, Mathf.Sin(a0) * 0.75f), R(0.04f, 0.12f), 0.014f, 4, false);
                }
                KitLimb(x, new Vector3(0.75f, 0f, 0f), new Vector3(0.2f, 0.45f, 0.1f), 0.008f, 0.008f, Shade(Iron, 1.1f));
                KitChain(m, new Vector3(0.9f, 0.55f, -3.3f), new Vector3(2.0f, 0.35f, -2.2f), 8);
            });
            // banners on the nave faces of the clerestory above intact piers
            foreach (float z in new[] { 2f, 6f, 10f }) KitBanner(m, new Vector3(ChaHalf, 8.6f, z), 90f, 0.75f, 2.8f, white);
            foreach (float z in new[] { -10f, -6f, -2f }) KitBanner(m, new Vector3(-ChaHalf, 8.6f, z), 270f, 0.75f, 2.8f, white);
            // rug up the nave in the stretches the rubble leaves free, and on the platform
            KitRug(m, new Vector3(0f, 0f, -12.0f), 0f, 1.8f, 3.4f);
            KitRug(m, new Vector3(0f, 0f, 0.5f), 0f, 1.8f, 3.6f);
            KitRug(m, new Vector3(0f, 0f, 9.55f), 0f, 1.8f, 1.2f);
            KitRug(m, new Vector3(0f, 0.95f, 12.95f), 0f, 1.6f, 0.8f);
            // coffins, statues
            KitCoffin(m, new Vector3(14.4f, 0f, 4.3f), 0f, true);
            KitCoffin(m, new Vector3(-14.3f, 0f, 0.5f), 0f, false);
            KitStatue(m, new Vector3(5.8f, 0f, 12.5f), 90f);
            KitStatue(m, new Vector3(-5.8f, 0f, 12.5f), 270f);
            KitStatue(m, new Vector3(5.6f, 0f, -12.0f), 90f);
            // urns, bones, stores
            KitUrnCluster(m, new Vector3(14.2f, 0f, -13.5f), 1.0f, 3);
            KitUrnCluster(m, new Vector3(-14.0f, 0f, 14.0f), 1.0f, 3);
            KitUrnCluster(m, new Vector3(10.5f, 0f, 14.2f), 0.8f, 2);
            KitBonePile(m, new Vector3(-8.2f, 0f, -4.0f), 0.55f);
            KitSkull(m, new Vector3(-8.0f, 0f, -6.6f), 200f);
            KitSkull(m, new Vector3(-12.9f, 0f, -3.7f), 140f);
            KitBonePile(m, new Vector3(-12.5f, 0f, -8.0f), 0.35f);
            KitBarrel(m, new Vector3(-14.5f, 0f, -13.5f), 0f, false, true);
            KitCrate(m, new Vector3(-13.4f, 0f, -14.4f), 20f, 1f, true);
            KitSack(m, new Vector3(-14.4f, 0f, -12.2f), 30f);
        }

        /// <summary>Iron candelabrum with three candle arms.</summary>
        private static void ChaCandelabrum(Geo g, Vector3 b, float h)
        {
            Limb(g, b, b + Vector3.up * h, 0.07f, 0.05f, Iron, 0f);
            ChaBox(g, b + new Vector3(-0.18f, 0f, -0.18f), b + new Vector3(0.18f, 0.1f, 0.18f), Iron, 0f);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 2.094f + 0.5f;
                Vector3 tip = b + Vector3.up * (h - 0.1f) + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.28f;
                Limb(g, b + Vector3.up * (h - 0.2f), tip, 0.025f, 0.02f, Iron, 0f);
                ChaBox(g, tip + new Vector3(-0.03f, 0f, -0.03f), tip + new Vector3(0.03f, 0.14f, 0.03f), Ember, 0f);
            }
            Vector3 top = b + Vector3.up * h;
            ChaBox(g, top + new Vector3(-0.03f, 0f, -0.03f), top + new Vector3(0.03f, 0.16f, 0.03f), Ember, 0f);
        }

        /// <summary>Fallen arch stones: wedge-like blocks scattered round a point.</summary>
        private static void ChaVoussoirs(MiniModule m, Vector3 local, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 p = m.W(local.x + R(-1.4f, 1.4f), 0.22f, local.z + R(-1.4f, 1.4f));
                Block(m.g, p, new Vector3(R(0.7f, 0.95f), R(0.4f, 0.5f), R(0.35f, 0.45f)), Tumble(25f), Pick(Trim), 0.02f);
            }
        }

        /// <summary>Pew. state 0 intact, 1 broken (short, one end gone, a plank on the floor), 2 overturned. Long axis along X before yaw.</summary>
        private static void ChaPew(MiniModule m, float lx, float lz, float yaw, int state)
        {
            Geo g = m.g;
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            float roll = state == 2 ? (rng.NextDouble() < 0.5 ? 82f : -82f) : 0f;
            Quaternion qr = q * Quaternion.Euler(roll, 0f, state == 1 ? R(-5f, 5f) : 0f);
            Vector3 o = m.W(lx, state == 2 ? 0.42f : 0f, lz);
            Color32 wood = Shade(Oak, R(0.8f, 1.1f));
            float len = state == 1 ? 1.7f : 2.6f;
            Vector3 shift = state == 1 ? new Vector3(-0.45f, 0f, 0f) : Vector3.zero;
            void Part(Vector3 off, Vector3 size) { Block(g, o + qr * (off + shift), size, qr, wood, 0f); }
            Part(new Vector3(0f, 0.45f, 0f), new Vector3(len, 0.07f, 0.42f));
            Part(new Vector3(0f, 0.82f, 0.2f), new Vector3(len, 0.42f, 0.06f));
            Part(new Vector3(-len * 0.5f + 0.04f, 0.22f, 0f), new Vector3(0.07f, 0.45f, 0.44f));
            if (state != 1) Part(new Vector3(len * 0.5f - 0.04f, 0.22f, 0f), new Vector3(0.07f, 0.45f, 0.44f));
            else Block(g, m.W(lx + 1.3f, 0.05f, lz + 0.3f), new Vector3(1.1f, 0.05f, 0.35f), Quaternion.Euler(0f, R(-30f, 30f), 0f) * q, wood, 0f);
            float hh = state == 2 ? 0.8f : 0.9f;
            m.Solid("Pew", new Vector3(lx - len * 0.5f - (state == 1 ? 0.45f : 0f), 0f, lz - 0.3f), new Vector3(lx + len * 0.5f - (state == 1 ? 0.45f : 0f), hh, lz + 0.3f));
        }
    }
}
