using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DakaDaka.CryptDemo.EditorTools
{
    // ===================================================================================================================
    // MASONRY RULES: the crypt demo's two-storey module rebuilt with the construction the owner picked on 1 Dec 2026 in
    // the low-poly test crypt (Assets/DakaDakaLowPolyTest, LowPolyCryptBuilder): its wall masonry, the loose stones at
    // the wall foot, its stone tombs and arches. Plan, colliders, navigation, player and enemies are the demo's
    // own (the same Architecture() calls); only the primitives draw differently while masonryStyle is on:
    //  - every stone is its own block with eased edges: chamfer 20 % of the shortest side, at most 5.5 cm, and each
    //    chamfer carries the normals of the two faces it joins, so faces stay flat while every edge reads as rounded;
    //  - wall stones stand out of the wall line by -2..+4.5 cm, so the face is uneven and catches the light;
    //  - look (owner, 1 Dec 2026, after comparing both): the demo's own, kept as it was: its Faceted Surface shader with
    //    vertex colours from the demo's palettes (walls Ashlar, floors Floor, trim Trim, ceilings and vaults Web, niches
    //    Niche), its pixel grit, its boxed lamps, haze pools and shafts, its torch and ambient. Only the forms are new.
    //    The first look (masonryUrpLook, its own menu item) drew the same forms in URP Lit with three textured stone
    //    tones picked 40/30/30, point lights with shadows and a haze volume (CryptHaze.shader); the owner preferred the
    //    demo's stone and light;
    //  - everything stone is laid in those blocks, not only the walls: parapets, stair walls, string courses and copings
    //    in 0.45 m courses; vaults in courses along the arc; flat ceilings as slabs on stone beams (owner, 1 Dec 2026:
    //    the first version had left parapets as monoliths and the ceilings as smooth brick);
    //  - arches: voussoirs with a larger sand keystone; gallery piers stay the demo's stacked stones (round turned columns
    //    were tried and rejected by the owner on 1 Dec 2026); tombs: stepped plinth, panelled body, cornice, half-barrel
    //    lid, candles;
    //  - URP look only: point lights with soft shadows on the torch, the corona, the braziers and the closed rooms' lamps,
    //    amber fire, the demo's air (lamp pools, window shafts, distance mist) as a haze volume.
    // Textures (URP look) and the tomb and candle shapes are ported from LowPolyCryptBuilder (same numbers).
    // ===================================================================================================================
    public static partial class CryptDemoBuilder
    {
        public const string MasonryScenePath = Root + "/CryptDemoMasonry.unity";
        public const string MasonryGeneratedPath = Root + "/CryptDemoMasonry_Generated.asset";
        public const string MasonrySentryPrefabPath = Root + "/CryptDemoMasonrySentry.prefab";

        private static bool masonryStyle;
        /// <summary>The masonry forms in URP Lit with the low-poly crypt's textures and real lights (first look, 1 Dec
        /// 2026). Off: the demo's own faceted vertex-colour look and lamps, which the owner kept.</summary>
        private static bool masonryUrpLook;
        // demo look: colour of the block or turned shape being drawn, chosen at its start from (in order) the one colour the
        // demo passed for it (Tile, Hexa, a single Box), the palette its stones are picked from (Skin, Ring, Vault, a split
        // Box), or the palette its stone kind stands for (tombs, rubble)
        private static Color32 mColour;
        private static Color32? mFixed;
        private static Color32[] mPal, lastPickPal;

        // The masonry draws its stones from its own generator, and every primitive it replaces (Skin, Ring, Vault) is
        // first run dry (mDry: the demo's code without geometry), so the builders' own generator gives the same numbers
        // as before: a module keeps its layout, ruin, dressing and chests, and only its stone changes.
        private static System.Random mrng = new System.Random(20261201);
        private static bool mDry;
        /// <summary>Build without the stone material pass of 1 Dec (study props keep their own colours).</summary>
        private static bool mStoneLookOff;
        /// <summary>
        /// Owner, 2 Dec 2026, for the mini-map: the new form only where there are stone walls. Vertical stone Skins are
        /// laid as masonry; floors, ceilings, vaults, arches, piers, boxes and props keep the demo's own forms.
        /// </summary>
        private static bool masonryWallsOnly;

        private static bool MIsStoneWall(Vector3 n, Color32[] pal)
        {
            return Mathf.Abs(Vector3.Dot(n, Vector3.up)) < 0.5f && MIsStonePalette(pal);
        }

        private static void MResetRandom() { mrng = new System.Random(20261201); }

        private static float MR(float a, float b) { return a + (float)mrng.NextDouble() * (b - a); }

        /// <summary>Pick from a palette with the masonry's own generator (the same ±6 % brightness as Pick).</summary>
        private static Color32 MPick(Color32[] pal)
        {
            Color32 p = pal[mrng.Next(pal.Length)];
            float k = MR(0.94f, 1.06f);
            return new Color32((byte)Mathf.Clamp(p.r * k, 0, 255), (byte)Mathf.Clamp(p.g * k, 0, 255), (byte)Mathf.Clamp(p.b * k, 0, 255), p.a);
        }

        /// <summary>Runs a replaced primitive of the demo without geometry, only to use up its random numbers.</summary>
        private static void MDryRun(System.Action demoPrimitive)
        {
            mDry = true;
            try { demoPrimitive(); }
            finally { mDry = false; }
        }

        private const int MStoneA = 0, MStoneB = 1, MStoneC = 2, MBrick = 3, MWood = 4, MIron = 5, MFlame = 6, MCloth = 7,
            MMoss = 8, MDark = 9, MGlass = 10, MWax = 11, MFlameCore = 12, MSlots = 13;
        private const float MUv = 16f / 64f, MBevelFrac = 0.2f, MBevelMax = 0.055f;
        private static int lastPickSlot = -1;
        private static Color32 lastPickColor;

        private static List<int>[] NewSlots()
        {
            var s = new List<int>[16];
            for (int i = 0; i < s.Length; i++) s[i] = new List<int>();
            return s;
        }

        // ------------------------------------------------------------------ material choice

        private static int MStone()
        {
            int k = mrng.Next(10);
            return k < 4 ? MStoneA : (k < 7 ? MStoneB : MStoneC);
        }

        /// <summary>Palettes that are stone (or brick): their blocks are rounded, laid as masonry and get the stone detail.
        /// Clay, bone, wax, burlap, leather, cloth, straw, books, glaze and the like are not.</summary>
        private static bool MIsStonePalette(Color32[] pal)
        {
            return ReferenceEquals(pal, Ashlar) || ReferenceEquals(pal, Floor) || ReferenceEquals(pal, Trim) || ReferenceEquals(pal, Web) ||
                   ReferenceEquals(pal, Niche) || ReferenceEquals(pal, Moss) || ReferenceEquals(pal, Grim) ||
                   ReferenceEquals(pal, DetCalcite) || ReferenceEquals(pal, UrnBrick);
        }

        private static bool MIsStoneSlot(int slot)
        {
            return slot == MStoneA || slot == MStoneB || slot == MStoneC || slot == MBrick || slot == MMoss;
        }

        /// <summary>Not stone, not one of the URP look's own materials (kit props in clay, bone, cloth and so on).</summary>
        private const int MOther = MCloth;

        private static int MSlotForPalette(Color32[] pal)
        {
            if (ReferenceEquals(pal, Trim)) return MStoneC;
            if (ReferenceEquals(pal, Web)) return MBrick;
            if (ReferenceEquals(pal, Niche)) return MStoneB;
            if (ReferenceEquals(pal, Moss)) return MMoss;
            if (ReferenceEquals(pal, Grim)) return MStoneA;
            return MIsStonePalette(pal) ? MStone() : MOther;
        }

        /// <summary>Called by Shade: a shaded last pick keeps its palette (Shade(Pick(Ashlar), 1.05) is still ashlar).</summary>
        private static void MNoteShade(Color32 from, Color32 to)
        {
            if (lastPickSlot >= 0 && from.r == lastPickColor.r && from.g == lastPickColor.g && from.b == lastPickColor.b) lastPickColor = to;
        }

        /// <summary>Called by Pick: remembers which material the picked colour stands for.</summary>
        private static void MNotePick(Color32[] pal, Color32 picked)
        {
            lastPickSlot = MSlotForPalette(pal);
            lastPickColor = picked;
            lastPickPal = pal;
        }

        /// <summary>Demo look: the colour of the next block or turned shape, from the demo's palettes.</summary>
        private static Color32 MDemoColour(int slot)
        {
            if (mFixed.HasValue) return mFixed.Value;
            if (mPal != null) return MPick(mPal);
            switch (slot)
            {
                case MStoneB: return MPick(Niche);
                case MStoneC: return MPick(Trim);
                case MBrick: return MPick(Web);
                case MWood: return Oak;
                case MIron: return Iron;
                case MMoss: return MPick(Moss);
                case MDark: return C(24, 24, 26);
                case MWax: return C(206, 192, 156);
                case MFlame: case MFlameCore: return Ember;
                case MCloth: return C(110, 24, 20);
                case MGlass: return C(60, 110, 120, 7);
                default: return MPick(Ashlar);
            }
        }

        /// <summary>Stone detail of the environment style (CryptStoneDetail.hlsl), set on the demo-look stone material.</summary>
        public static float MRelief = 2.2f, MCracks = 0.35f, MWear = 0.6f, MMossAmount = 0.7f;

        private static void MStoneDetailOn(Material m)
        {
            m.SetFloat("_StoneDetail", 1f);
            m.SetFloat("_Relief", MRelief);
            m.SetFloat("_Cracks", MCracks);
            m.SetFloat("_Wear", MWear);
            m.SetFloat("_Moss", MMossAmount);
        }

        /// <summary>
        /// Study props in the masonry look: their stone (vertex kind 0) takes the masonry's ashlar tone, keeping the study's
        /// own light and dark, and the stone marker, so sarcophagi, reliefs and plinths match the walls.
        /// </summary>
        private static void MRestoneHarvest(Geo g)
        {
            if (!masonryStyle || masonryUrpLook || mStoneLookOff) return;
            Color32 ash = Ashlar[0];
            float ashL = (ash.r + ash.g + ash.b) / 3f;
            for (int i = 0; i < g.c.Count; i++)
            {
                Color32 c = g.c[i];
                if (Mathf.RoundToInt(c.a / 25.5f) != 0) continue;
                float k = Mathf.Clamp((c.r + c.g + c.b) / 3f / ashL, 0.55f, 1.45f);
                g.c[i] = new Color32((byte)Mathf.Clamp(ash.r * k, 0, 255), (byte)Mathf.Clamp(ash.g * k, 0, 255), (byte)Mathf.Clamp(ash.b * k, 0, 255), c.a);
                g.uv[i] = new Vector2(0f, 1f);
            }
        }

        /// <summary>Hexa (pier blocks, newels, the corona chain, ...): one eased block in the colour the demo picked.</summary>
        private static void MHexa(Geo g, Vector3[] p, Color32 col, float bevel)
        {
            mFixed = col;
            int slot = MSlotOf(col);
            // stone is always rounded (owner, 1 Dec 2026: every stone in the same form); other blocks keep their bevel
            MBlock(g, slot, p, bevel <= 0.004f && !MIsStoneSlot(slot) ? 0f : -1f);
            mFixed = null;
        }

        /// <summary>Material for a colour passed to a primitive: by its surface kind, else by the palette it was picked from.</summary>
        private static int MSlotOf(Color32 col)
        {
            switch (Mathf.RoundToInt(col.a / 25.5f))
            {
                case 1: return MWood;
                case 2: return MIron;
                case 4: return MFlame;
                case 5: return MCloth;
                case 7: return MGlass;
            }
            if (lastPickSlot >= 0 && col.r == lastPickColor.r && col.g == lastPickColor.g && col.b == lastPickColor.b) return lastPickSlot;
            return MOther;
        }

        // ------------------------------------------------------------------ triangles with normals and texture coordinates

        private static Vector2 MOff() { return new Vector2(mrng.Next(64) / 64f, mrng.Next(64) / 64f); }

        /// <summary>Box projection on the axis the face looks along: 16 texels per metre.</summary>
        private static Vector2 MAuto(Vector3 q, Vector3 n, Vector2 off)
        {
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            Vector2 uv = ax >= ay && ax >= az ? new Vector2(q.z, q.y) : (ay >= az ? new Vector2(q.x, q.z) : new Vector2(q.x, q.y));
            return uv * MUv + off;
        }

        /// <summary>One triangle into a material slot, wound to face along <paramref name="facing"/>.</summary>
        private static void MTri(Geo g, int slot, Vector3 a, Vector3 b, Vector3 d, Vector3 na, Vector3 nb, Vector3 nd, Vector2 ua, Vector2 ub, Vector2 ud, Vector3 facing)
        {
            Vector3 nn = Vector3.Cross(b - a, d - a);
            if (nn.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(nn, facing) < 0f)
            {
                (b, d) = (d, b); (nb, nd) = (nd, nb); (ub, ud) = (ud, ub);
            }
            int i = g.v.Count;
            g.v.Add(a); g.v.Add(b); g.v.Add(d);
            g.n.Add(na); g.n.Add(nb); g.n.Add(nd);
            // URP look: white vertices, textured per material slot. Demo look: the shape's colour (its alpha the surface
            // kind), one slot, and no texture coordinates (the demo shader sways flames by uv.x)
            Color32 col = masonryUrpLook ? new Color32(255, 255, 255, 0) : mColour;
            g.c.Add(col); g.c.Add(col); g.c.Add(col);
            if (!masonryUrpLook)
            {
                // demo look: uv.y = 1 marks stone for the shader's stone detail (moss, cracks, relief); uv.x stays 0
                ua = ub = ud = MIsStoneSlot(slot) ? new Vector2(0f, 1f) : Vector2.zero;
                slot = 0;
            }
            g.uv.Add(ua); g.uv.Add(ub); g.uv.Add(ud);
            List<int> t = g.tm[slot];
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        /// <summary>Flat triangle with box-projected texture (used by Geo.Tri while the masonry look is on).</summary>
        private static void MFlatTri(Geo g, int slot, Vector3 a, Vector3 b, Vector3 d, Vector3 facing, Vector2 off)
        {
            Vector3 nn = Vector3.Cross(b - a, d - a);
            if (nn.sqrMagnitude < 1e-14f) return;
            nn /= nn.magnitude;   // see Geo.Tri
            if (Vector3.Dot(nn, facing) < 0f) nn = -nn;
            MTri(g, slot, a, b, d, nn, nn, nn, MAuto(a, nn, off), MAuto(b, nn, off), MAuto(d, nn, off), nn);
        }

        private static void MFlatQuad(Geo g, int slot, Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector3 facing, Vector2 off)
        {
            MFlatTri(g, slot, a, b, d, facing, off);
            MFlatTri(g, slot, a, d, e, facing, off);
        }

        /// <summary>Quad with its own vertex normals (smooth surfaces, eased edges).</summary>
        private static void MQuadN(Geo g, int slot, Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector3 na, Vector3 nb, Vector3 nd, Vector3 ne, Vector2 off)
        {
            Vector3 facing = (na + nb + nd + ne);
            Vector3 geo = Vector3.Cross(d - a, e - b);
            Vector3 fn = geo.sqrMagnitude > 1e-12f ? (Vector3.Dot(geo, facing) < 0f ? -geo.normalized : geo.normalized) : facing.normalized;
            MTri(g, slot, a, b, d, na, nb, nd, MAuto(a, fn, off), MAuto(b, fn, off), MAuto(d, fn, off), facing);
            MTri(g, slot, a, d, e, na, nd, ne, MAuto(a, fn, off), MAuto(d, fn, off), MAuto(e, fn, off), facing);
        }

        /// <summary>
        /// Masonry meshes share vertices: corners with the same position, normal, colour and texture coordinates are one
        /// vertex (an eased block keeps 24 of its 132 triangle corners), so the mesh stays about as heavy in memory and on
        /// disk as the demo's faceted one although it has more triangles. The rendered surface is the same.
        /// </summary>
        private static Mesh MWeldedMesh(Geo g, string name)
        {
            var map = new Dictionary<(Vector3, Vector3, Color32, Vector2), int>();
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color32>(); var uv = new List<Vector2>();
            var remap = new int[g.v.Count];
            for (int i = 0; i < g.v.Count; i++)
            {
                var key = (g.v[i], g.n[i], g.c[i], g.uv[i]);
                if (!map.TryGetValue(key, out int k))
                {
                    k = v.Count; map[key] = k;
                    v.Add(g.v[i]); n.Add(g.n[i]); c.Add(g.c[i]); uv.Add(g.uv[i]);
                }
                remap[i] = k;
            }
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetColors(c);
            mesh.SetUVs(0, uv);
            int slots = 1;
            for (int i = 1; i < g.tm.Length; i++) if (g.tm[i].Count > 0) slots = i + 1;
            mesh.subMeshCount = slots;
            for (int i = 0; i < slots; i++)
            {
                var t = new List<int>(g.tm[i].Count);
                foreach (int idx in g.tm[i]) t.Add(remap[idx]);
                mesh.SetTriangles(t, i);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------ blocks

        /// <summary>
        /// Hexahedron with eased edges (p0..3 one ring, p4..7 the opposite ring). Each chamfer carries the normals of the
        /// two faces it joins, so the faces stay flat while every edge reads as rounded. A negative bevel is chosen from
        /// the size: 20 % of the shortest side, at most 5.5 cm. <paramref name="openBack"/> leaves out the p0..3 face with
        /// its chamfers and corners (30 triangles instead of 44): for facing stones whose back is buried in the wall,
        /// floor or vault, as the demo's own dressed stone (Tile) had no back either.
        /// </summary>
        private static void MBlock(Geo g, int slot, Vector3[] p, float bevel = -1f, bool openBack = false)
        {
            if (!masonryUrpLook) mColour = MDemoColour(slot);
            Vector3 c = Vector3.zero;
            for (int i = 0; i < 8; i++) c += p[i] / 8f;
            Vector2 off = MOff();
            float shortest = float.MaxValue;
            foreach (int[] loop in HexFaces)
                for (int k = 0; k < 4; k++) shortest = Mathf.Min(shortest, (p[loop[k]] - p[loop[(k + 1) % 4]]).magnitude);
            if (bevel < 0f) bevel = Mathf.Min(MBevelMax, shortest * MBevelFrac);
            bevel = Mathf.Min(bevel, shortest * 0.45f);
            if (bevel < 0.003f)
            {
                foreach (int[] loop in HexFaces)
                {
                    if (openBack && ReferenceEquals(loop, HexFaces[0])) continue;
                    Vector3 fc = (p[loop[0]] + p[loop[1]] + p[loop[2]] + p[loop[3]]) / 4f;
                    MFlatQuad(g, slot, p[loop[0]], p[loop[1]], p[loop[2]], p[loop[3]], fc - c, off);
                }
                return;
            }
            var q = new Vector3[6][];
            var fn = new Vector3[6];
            for (int f = 0; f < 6; f++)
            {
                int[] loop = HexFaces[f];
                q[f] = new Vector3[8];
                Vector3 fc = Vector3.zero;
                for (int k = 0; k < 4; k++)
                {
                    int vi = loop[k];
                    fc += p[vi] / 4f;
                    q[f][vi] = p[vi] + bevel * ((p[loop[(k + 3) % 4]] - p[vi]).normalized + (p[loop[(k + 1) % 4]] - p[vi]).normalized);
                }
                Vector3 nn = Vector3.Cross(p[loop[1]] - p[loop[0]], p[loop[3]] - p[loop[0]]).normalized;
                if (Vector3.Dot(nn, fc - c) < 0f) nn = -nn;
                fn[f] = nn;
                if (openBack && f == 0) continue;
                MQuadN(g, slot, q[f][loop[0]], q[f][loop[1]], q[f][loop[2]], q[f][loop[3]], nn, nn, nn, nn, off);
            }
            for (int f = openBack ? 1 : 0; f < 6; f++)
                for (int k = 0; k < 4; k++)
                {
                    int u = HexFaces[f][k], w = HexFaces[f][(k + 1) % 4];
                    for (int h = f + 1; h < 6; h++)
                        if (System.Array.IndexOf(HexFaces[h], u) >= 0 && System.Array.IndexOf(HexFaces[h], w) >= 0)
                            MQuadN(g, slot, q[f][u], q[f][w], q[h][w], q[h][u], fn[f], fn[f], fn[h], fn[h], off);
                }
            for (int vi = openBack ? 4 : 0; vi < 8; vi++)
            {
                int a = -1, b = -1, d = -1;
                for (int f = 0; f < 6; f++)
                    if (System.Array.IndexOf(HexFaces[f], vi) >= 0)
                    {
                        if (a < 0) a = f; else if (b < 0) b = f; else d = f;
                    }
                Vector3 facing = p[vi] - c;
                Vector3 geo = Vector3.Cross(q[b][vi] - q[a][vi], q[d][vi] - q[a][vi]);
                Vector3 tn = Vector3.Dot(geo, facing) < 0f ? -geo.normalized : geo.normalized;
                MTri(g, slot, q[a][vi], q[b][vi], q[d][vi], fn[a], fn[b], fn[d], MAuto(q[a][vi], tn, off), MAuto(q[b][vi], tn, off), MAuto(q[d][vi], tn, off), facing);
            }
        }

        /// <summary>One stone on a surface: the face rectangle a-b-d-e (on the surface) pushed out by <paramref name="front"/>, back to <paramref name="back"/>.</summary>
        private static void MStoneOn(Geo g, int slot, Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector3 N, float front, float back)
        {
            MBlock(g, slot, new[] { a - N * back, b - N * back, d - N * back, e - N * back, a + N * front, b + N * front, d + N * front, e + N * front }, -1f, true);
        }

        // ------------------------------------------------------------------ the primitives, masonry versions

        /// <summary>A single dressed stone face (Tile): a shallow block standing proud of the surface.</summary>
        private static void MTile(Geo g, Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector3 N, Color32 col)
        {
            mFixed = col;
            MStoneOn(g, MSlotOf(col), a, b, d, e, N.normalized, MR(0.004f, 0.03f), 0.06f);
            mFixed = null;
        }

        private static Vector3[] MCorners(Vector3 lo, Vector3 hi)
        {
            return new[]
            {
                V3(lo.x, lo.y, lo.z), V3(hi.x, lo.y, lo.z), V3(hi.x, lo.y, hi.z), V3(lo.x, lo.y, hi.z),
                V3(lo.x, hi.y, lo.z), V3(hi.x, hi.y, lo.z), V3(hi.x, hi.y, hi.z), V3(lo.x, hi.y, hi.z)
            };
        }

        /// <summary>
        /// Box (parapets, stair walls, string courses, copings, treads, ceiling beams). A stone box longer than a stone or
        /// taller than a course is laid like the walls: courses of 0.45 m from its foot (a remainder under 0.2 m joins the
        /// top course), stones of about 0.9 m in running bond along its longer horizontal side, each its own eased block,
        /// 0..2.5 cm thicker than the box and shifted by up to 1 cm, so its faces are uneven like a wall's. Sand trim stays
        /// sand; other stone takes the three tones 40/30/30. Small stones, iron and wood stay one block.
        /// </summary>
        private static void MCoursedBox(Geo g, Vector3 min, Vector3 max, Color32 col, float bevel)
        {
            int slot = MSlotOf(col);
            Color32[] boxPal = lastPickPal != null && col.r == lastPickColor.r && col.g == lastPickColor.g && col.b == lastPickColor.b ? lastPickPal : null;
            Vector3 s = max - min;
            bool stone = MIsStoneSlot(slot);
            bool alongX = s.x >= s.z;
            float len = alongX ? s.x : s.z, thick = alongX ? s.z : s.x;
            // single block: not stone, thin or small; stone is always rounded and laid as masonry, whatever its bevel
            if (!stone || Mathf.Min(s.x, Mathf.Min(s.y, s.z)) < 0.06f || (len <= 1.3f && s.y <= 0.75f))
            {
                mFixed = col;
                MBlock(g, slot, MCorners(min, max), bevel <= 0.004f && !stone ? 0f : -1f);
                mFixed = null;
                return;
            }
            // demo look: the stones take the palette the box's colour was picked from, else that colour
            if (boxPal != null) mPal = boxPal; else mFixed = col;
            const float course = 0.45f, unit = 0.9f;
            bool sand = slot == MStoneC;
            if (thick > 1.3f)
            {
                if (s.y <= 0.75f) MSlabs(g, min, max, sand, unit);
                else MFaceMass(g, min, max, boxPal ?? new[] { col });
                mPal = null; mFixed = null;
                return;
            }
            float bond0 = MR(0f, unit);
            int r = 0;
            for (float y0 = min.y; y0 < max.y - 0.01f; r++)
            {
                float y1 = s.y <= 0.75f ? max.y : y0 + course;
                if (max.y - y1 < 0.2f) y1 = max.y;
                float bond = bond0 + (r % 2) * unit * 0.5f;
                for (float a = 0f; a < len - 0.02f;)
                {
                    float e = len <= 1.3f ? len : (Mathf.Floor((a + bond) / unit) + 1f) * unit - bond + MR(-0.08f, 0.08f) * unit;
                    if (e < a + 0.25f * unit) e = a + 0.25f * unit;
                    if (e > len - 0.25f * unit) e = len;
                    float grow = MR(0f, 0.025f), shift = MR(-0.01f, 0.01f);
                    float t0 = shift - grow, t1 = thick + shift + grow;
                    Vector3 lo = alongX ? V3(min.x + a, y0, min.z + t0) : V3(min.x + t0, y0, min.z + a);
                    Vector3 hi = alongX ? V3(min.x + e, y1, min.z + t1) : V3(min.x + t1, y1, min.z + e);
                    MBlock(g, sand ? MStoneC : MStone(), MCorners(lo, hi));
                    a = e;
                }
                y0 = y1;
            }
            mPal = null; mFixed = null;
        }

        /// <summary>
        /// A wide flat stone box (platform, step, landing): slabs of about <paramref name="unit"/> laid in running bond
        /// over its plan, each the box's full height with its own eased edges; the top stays at the box's top.
        /// </summary>
        private static void MSlabs(Geo g, Vector3 min, Vector3 max, bool sand, float unit)
        {
            int rows = Mathf.Max(1, Mathf.RoundToInt((max.z - min.z) / unit));
            float rz = (max.z - min.z) / rows, w = max.x - min.x;
            for (int r = 0; r < rows; r++)
            {
                float bond = r % 2 == 0 ? 0f : unit * 0.5f;
                for (float a = 0f; a < w - 0.02f;)
                {
                    float e = (Mathf.Floor((a + bond) / unit) + 1f) * unit - bond + MR(-0.08f, 0.08f) * unit;
                    if (e < a + 0.25f * unit) e = a + 0.25f * unit;
                    if (e > w - 0.25f * unit) e = w;
                    MBlock(g, sand ? MStoneC : MStone(), MCorners(V3(min.x + a, min.y, min.z + r * rz), V3(min.x + e, max.y, min.z + (r + 1) * rz)));
                    a = e;
                }
            }
        }

        /// <summary>
        /// A stone mass wider and taller than a stone (plinth, pyramid step, pier block): faced on its four sides with
        /// coursed stones and on its top with slabs, as the walls and floors are; nothing inside.
        /// </summary>
        private static void MFaceMass(Geo g, Vector3 min, Vector3 max, Color32[] pal)
        {
            Vector3 s = max - min;
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            MSkin(g, V3(min.x, min.y, min.z), X, Y, -Z, s.x, s.y, 0.9f, 0.45f, pal, null);
            MSkin(g, V3(max.x, min.y, max.z), -X, Y, Z, s.x, s.y, 0.9f, 0.45f, pal, null);
            MSkin(g, V3(min.x, min.y, max.z), -Z, Y, -X, s.z, s.y, 0.9f, 0.45f, pal, null);
            MSkin(g, V3(max.x, min.y, min.z), Z, Y, X, s.z, s.y, 0.9f, 0.45f, pal, null);
            MSkin(g, V3(min.x, max.y, min.z), X, Z, Y, s.x, s.z, 1.1f, 0.9f, pal, null);
        }

        /// <summary>
        /// Wall, floor or flat ceiling over a rectangle (Skin). Masonry: courses of separate stones in running bond, each
        /// pushed out of the line by -2..+4.5 cm; floors and flat ceilings are slabs standing 0..3.5 cm proud. Ceilings
        /// (the demo's brick "web") are stone slabs in the three tones like the floors.
        /// </summary>
        private static void MSkin(Geo g, Vector3 o, Vector3 U, Vector3 V, Vector3 N, float w, float h, float tw, float th, Color32[] pal, Arch[] arches)
        {
            bool web = ReferenceEquals(pal, Web);
            bool floor = Mathf.Abs(Vector3.Dot(N, Vector3.up)) > 0.9f;
            mPal = pal;
            int rows = Mathf.Max(1, Mathf.RoundToInt(h / th));
            float rh = h / rows;
            for (int r = 0; r < rows; r++)
            {
                float v0 = r * rh, v1 = v0 + rh;
                var ex = new List<Vector2>();
                if (arches != null)
                    foreach (Arch a in arches)
                    {
                        float half;
                        if (v0 < a.spring - 0.01f) half = a.hw;
                        else
                        {
                            float rr = a.hw + 0.2f, dy = v1 - a.spring;
                            if (dy >= rr) continue;
                            half = Mathf.Sqrt(rr * rr - dy * dy);
                        }
                        ex.Add(new Vector2(a.uc - half, a.uc + half));
                    }
                ex.Sort((p, q) => p.x.CompareTo(q.x));
                float bond = r % 2 == 0 ? 0f : tw * 0.5f;
                float start = 0f;
                for (int k = 0; k <= ex.Count; k++)
                {
                    float end = k < ex.Count ? Mathf.Min(ex[k].x, w) : w;
                    float s = start;
                    while (s < end - 0.02f)
                    {
                        // the low-poly crypt's running bond: joints on the stone grid, shifted by half a stone every
                        // other course, each joint moved by up to 8 % of a stone; no stone shorter than a quarter
                        float e = (Mathf.Floor((s + bond) / tw) + 1f) * tw - bond + MR(-0.08f, 0.08f) * tw;
                        if (e < s + 0.25f * tw) e = s + 0.25f * tw;
                        if (e > end - 0.25f * tw) e = end;
                        float front = floor ? MR(0f, 0.035f) : MR(-0.02f, 0.045f);
                        MStoneOn(g, web ? MStone() : MSlotForPalette(pal), o + U * s + V * v0, o + U * e + V * v0, o + U * e + V * v1, o + U * s + V * v1, N, front, floor ? 0.1f : 0.12f);
                        s = e;
                    }
                    if (k < ex.Count) start = Mathf.Max(start, ex[k].y);
                }
            }
            mPal = null;
        }

        /// <summary>
        /// Voussoirs (Ring): eleven stones round the arch and a larger sand keystone. No impost blocks: as in the low-poly
        /// crypt the arch springs straight from the pier's cap stone or the wall.
        /// </summary>
        private static void MRing(Geo g, Vector3 o, Vector3 U, Vector3 V, Vector3 N, Arch a, Color32[] pal, float width, float front)
        {
            const int n = 11;
            mPal = pal;
            front = Mathf.Max(front, 0.07f);
            Vector3 Pt(float rad, float ang, float d) { return o + U * (a.uc + rad * Mathf.Cos(ang)) + V * (a.spring + rad * Mathf.Sin(ang)) + N * d; }
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * i / n, a1 = Mathf.PI * (i + 1) / n;
                bool key = i == n / 2;
                float ro = a.hw + width + (key ? 0.08f : 0f) + MR(-0.02f, 0.03f);
                float f = front + (key ? 0.04f : 0f) + MR(0f, 0.02f);
                MBlock(g, key ? MStoneC : MStone(), new[]
                {
                    Pt(a.hw, a0, -0.04f), Pt(ro, a0, -0.04f), Pt(ro, a1, -0.04f), Pt(a.hw, a1, -0.04f),
                    Pt(a.hw, a0, f), Pt(ro, a0, f), Pt(ro, a1, f), Pt(a.hw, a1, f)
                });
            }
            mPal = null;
        }

        /// <summary>
        /// Barrel vault (Vault) laid like the walls: courses of equal arc length, about 0.45 m, in an odd count so one
        /// course runs along the crown; each course of stones about 0.9 m long in running bond, every stone its own eased
        /// block hanging 0..3.5 cm below the vault line, 10 cm deep. Transverse ribs: eased sand stones over the courses.
        /// </summary>
        private static void MVault(Geo g, Vector3 origin, Vector3 axis, float length, Vector3 across, float span, float rise, int n, Color32[] web, Color32[] ribPal, float[] ribs)
        {
            float half = span / 2f;
            mPal = web;
            Vector3 In(float th) { return (across * (Mathf.Cos(th) / half) - Vector3.up * (Mathf.Sin(th) / rise)).normalized; }
            Vector3 P(float th, float t, float inset) { return origin + axis * t + across * (half - half * Mathf.Cos(th)) + Vector3.up * (rise * Mathf.Sin(th)) + In(th) * inset; }
            const int samples = 128;
            var cum = new float[samples + 1];
            for (int i = 1; i <= samples; i++) cum[i] = cum[i - 1] + (P(Mathf.PI * i / samples, 0, 0) - P(Mathf.PI * (i - 1) / samples, 0, 0)).magnitude;
            float ThAt(float arcLen)
            {
                for (int i = 1; i <= samples; i++)
                    if (cum[i] >= arcLen)
                        return Mathf.PI * (i - 1 + Mathf.InverseLerp(cum[i - 1], cum[i], arcLen)) / samples;
                return Mathf.PI;
            }
            int courses = Mathf.Max(3, Mathf.RoundToInt(cum[samples] / 0.45f));
            if (courses % 2 == 0) courses++;
            const float unit = 0.9f;
            for (int c = 0; c < courses; c++)
            {
                float th0 = ThAt(cum[samples] * c / courses), th1 = ThAt(cum[samples] * (c + 1) / courses);
                float bond = c % 2 == 0 ? MR(0f, 0.1f) : unit * 0.5f + MR(0f, 0.1f);
                for (float a = 0f; a < length - 0.02f;)
                {
                    float e = (Mathf.Floor((a + bond) / unit) + 1f) * unit - bond + MR(-0.08f, 0.08f) * unit;
                    if (e < a + 0.25f * unit) e = a + 0.25f * unit;
                    if (e > length - 0.25f * unit) e = length;
                    float front = MR(0f, 0.035f);
                    MBlock(g, MStone(), new[]
                    {
                        P(th0, a, -0.1f), P(th0, e, -0.1f), P(th1, e, -0.1f), P(th1, a, -0.1f),
                        P(th0, a, front), P(th0, e, front), P(th1, e, front), P(th1, a, front)
                    }, -1f, true);
                    a = e;
                }
            }
            mPal = ribPal;
            if (ribs == null) { mPal = null; return; }
            foreach (float at in ribs)
                for (int k = 0; k < n; k++)
                {
                    float t0 = Mathf.PI * k / n, t1 = Mathf.PI * (k + 1) / n;
                    float dd = 0.2f + MR(0f, 0.03f);
                    MBlock(g, MStoneC, new[]
                    {
                        P(t0, at - 0.2f, -0.03f), P(t0, at + 0.2f, -0.03f), P(t1, at + 0.2f, -0.03f), P(t1, at - 0.2f, -0.03f),
                        P(t0, at - 0.2f, dd), P(t0, at + 0.2f, dd), P(t1, at + 0.2f, dd), P(t1, at - 0.2f, dd)
                    });
                }
            mPal = null;
        }

        // ------------------------------------------------------------------ turned shapes: tombs, candles

        private static Vector2 MV(float r, float y) { return new Vector2(r, y); }

        /// <summary>
        /// Smooth surface of revolution about +Y at <paramref name="at"/>, profile (radius, height) scaled by
        /// (<paramref name="sr"/>, <paramref name="sy"/>); segments meeting at less than <paramref name="crease"/>
        /// degrees share normals. <paramref name="axis"/> rotates the whole shape (the tomb lid lies along X).
        /// </summary>
        private static void MLathe(Geo g, int slot, Vector3 at, Vector2[] prof, int n, float sr = 1f, float sy = 1f, float crease = 50f, Quaternion? axis = null)
        {
            if (!masonryUrpLook) mColour = MDemoColour(slot);
            Quaternion rot = axis ?? Quaternion.identity;
            Vector2 off = MOff();
            int k = prof.Length - 1;
            var pr = new Vector2[prof.Length];
            for (int i = 0; i < prof.Length; i++) pr[i] = new Vector2(prof[i].x * sr, prof[i].y * sy);
            var sn = new Vector2[k];
            float rMax = 0f;
            for (int i = 0; i < k; i++)
            {
                Vector2 d = pr[i + 1] - pr[i];
                sn[i] = d.sqrMagnitude > 1e-12f ? new Vector2(d.y, -d.x).normalized : Vector2.zero;
            }
            foreach (var q in pr) rMax = Mathf.Max(rMax, q.x);
            Vector3 Rev(Vector2 q, float a) { return rot * new Vector3(q.x * Mathf.Cos(a), q.y, q.x * Mathf.Sin(a)); }
            float v = 0f;
            for (int i = 0; i < k; i++)
            {
                float len = (pr[i + 1] - pr[i]).magnitude;
                if (len < 1e-6f) continue;
                Vector2 n0 = i > 0 && sn[i - 1] != Vector2.zero && Vector2.Angle(sn[i - 1], sn[i]) < crease ? (sn[i - 1] + sn[i]).normalized : sn[i];
                Vector2 n1 = i < k - 1 && sn[i + 1] != Vector2.zero && Vector2.Angle(sn[i], sn[i + 1]) < crease ? (sn[i] + sn[i + 1]).normalized : sn[i];
                if (pr[i].x < 1e-5f && Mathf.Abs(sn[i].y) > 0.05f) n0 = new Vector2(0f, Mathf.Sign(sn[i].y));
                if (pr[i + 1].x < 1e-5f && Mathf.Abs(sn[i].y) > 0.05f) n1 = new Vector2(0f, Mathf.Sign(sn[i].y));
                bool cap = Mathf.Abs(sn[i].y) > 0.75f;
                for (int j = 0; j < n; j++)
                {
                    float a0 = Mathf.PI * 2f * j / n, a1 = Mathf.PI * 2f * (j + 1) / n;
                    Vector3 p00 = at + Rev(pr[i], a0), p01 = at + Rev(pr[i], a1), p10 = at + Rev(pr[i + 1], a0), p11 = at + Rev(pr[i + 1], a1);
                    Vector3 m00 = Rev(n0, a0), m01 = Rev(n0, a1), m10 = Rev(n1, a0), m11 = Rev(n1, a1);
                    Vector2 u00, u01, u10, u11;
                    if (cap)
                    {
                        Vector3 l00 = Rev(pr[i], a0), l01 = Rev(pr[i], a1), l10 = Rev(pr[i + 1], a0), l11 = Rev(pr[i + 1], a1);
                        u00 = new Vector2(l00.x, l00.z) * MUv + off; u01 = new Vector2(l01.x, l01.z) * MUv + off;
                        u10 = new Vector2(l10.x, l10.z) * MUv + off; u11 = new Vector2(l11.x, l11.z) * MUv + off;
                    }
                    else
                    {
                        float ua = a0 * rMax * MUv, ub = a1 * rMax * MUv;
                        u00 = new Vector2(ua, v * MUv) + off; u01 = new Vector2(ub, v * MUv) + off;
                        u10 = new Vector2(ua, (v + len) * MUv) + off; u11 = new Vector2(ub, (v + len) * MUv) + off;
                    }
                    MTri(g, slot, p00, p10, p11, m00, m10, m11, u00, u10, u11, m00 + m10 + m11);
                    MTri(g, slot, p00, p11, p01, m00, m11, m01, u00, u11, u01, m00 + m11 + m01);
                }
                v += len;
            }
        }

        /// <summary>Axis-aligned eased box from its centre and size, with an optional yaw about <paramref name="pivot"/>.</summary>
        private static void MBox(Geo g, int slot, Vector3 centre, Vector3 size, Quaternion rot, Vector3 pivot)
        {
            Vector3 h = size / 2f;
            var p = new Vector3[8];
            Vector3[] corners =
            {
                new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z),
                new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z)
            };
            for (int i = 0; i < 8; i++) p[i] = pivot + rot * (centre - pivot + corners[i]);
            MBlock(g, slot, p);
        }

        private static void MCandle(Geo g, Vector3 p, float h)
        {
            MLathe(g, MWax, p, new[] { MV(0, 0), MV(0.03f, 0), MV(0.027f, h), MV(0.012f, h + 0.008f), MV(0, h + 0.008f) }, 6);
            MLathe(g, MFlameCore, p, new[] { MV(0, h + 0.012f), MV(0.014f, h + 0.026f), MV(0.011f, h + 0.045f), MV(0, h + 0.08f) }, 5, 1f, 1f, 180f);
        }

        /// <summary>
        /// The low-poly crypt's stone tomb, long side along local X, scaled by <paramref name="s"/>: stepped plinth,
        /// body with five panels on the front (-Z), cornice slab, half-barrel lid, votive candles.
        /// Returns the footprint half size for its collider.
        /// </summary>
        private static Vector3 MTomb(Geo g, Vector3 at, float yaw, float s)
        {
            Quaternion r = Quaternion.Euler(0, yaw, 0);
            Vector3 L(float x, float y, float z) { return at + r * new Vector3(x * s, y * s, z * s); }
            MBox(g, MStoneB, L(0, 0.125f, 0), new Vector3(2.4f, 0.25f, 1.2f) * s, r, L(0, 0.125f, 0));
            MBox(g, MStoneA, L(0, 0.55f, 0), new Vector3(2.1f, 0.6f, 0.95f) * s, r, L(0, 0.55f, 0));
            for (int i = -2; i <= 2; i++) MBox(g, MStoneC, L(i * 0.42f, 0.55f, -0.49f), new Vector3(0.3f, 0.4f, 0.05f) * s, r, L(i * 0.42f, 0.55f, -0.49f));
            MBox(g, MStoneC, L(0, 0.93f, 0), new Vector3(2.3f, 0.16f, 1.15f) * s, r, L(0, 0.93f, 0));
            // rounded lid: a half barrel lying along the tomb (the original squashes a 12-sided lathe to 0.58 in height)
            Quaternion lie = r * Quaternion.FromToRotation(Vector3.up, Vector3.right);
            var lid = new[] { MV(0, -0.9f), MV(0.33f, -0.9f), MV(0.36f, -0.86f), MV(0.36f, 0.86f), MV(0.33f, 0.9f), MV(0, 0.9f) };
            int before = g.v.Count;
            MLathe(g, MStoneA, L(0, 1.01f, 0), lid, 12, s, s, 50f, lie);
            // squash the lid vertically (0.58) about its axis, as the original's local scale does; keep it above the cornice
            float axisY = L(0, 1.01f, 0).y;
            for (int i = before; i < g.v.Count; i++)
            {
                Vector3 p = g.v[i];
                if (p.y < axisY) p.y = axisY - (axisY - p.y) * 0.58f; else p.y = axisY + (p.y - axisY) * 0.58f;
                g.v[i] = p;
                Vector3 nn = g.n[i]; nn.y /= 0.58f; g.n[i] = nn.normalized;
            }
            MCandle(g, L(-0.98f, 1.01f, -0.38f), 0.22f * s);
            MCandle(g, L(-0.86f, 1.01f, -0.44f), 0.14f * s);
            MCandle(g, L(-1.02f, 1.01f, -0.22f), 0.17f * s);
            MCandle(g, L(1.0f, 1.01f, -0.4f), 0.19f * s);
            MCandle(g, L(1.38f, 0f, -0.75f), 0.28f * s);
            MCandle(g, L(1.5f, 0f, -0.62f), 0.18f * s);
            MCandle(g, L(1.3f, 0f, -0.6f), 0.12f * s);
            return new Vector3(1.2f * s, 1.0f * s, 0.6f * s);
        }

        /// <summary>The demo's three sarcophagi as low-poly crypt tombs in the same bays, and stones fallen at two wall feet.</summary>
        private static void MasonryTombsAndRubble(Geo g)
        {
            // same bays as the sarcophagi; the third tomb is smaller and set back, clear of the brazier and the pier
            foreach ((Vector3 at, float yaw, float s) in new[] { (V3(3.3f, 0, 3.5f), 90f, 0.86f), (V3(-3.3f, 0, 6.5f), -90f, 0.86f), (V3(3.4f, 0, 9.3f), 90f, 0.8f) })
            {
                Vector3 half = MTomb(g, at, yaw, s);
                AddSolid("Tomb", V3(at.x - half.z, 0, at.z - half.x), V3(at.x + half.z, half.y * 1.15f, at.z + half.x));
            }
            // loose stones at the foot of a wall, as at the low-poly crypt's broken arch: by the entrance and in the undercroft
            void Heap(Vector3 p)
            {
                MBox(g, MStoneA, p + V3(0, 0.27f, 0), V3(0.62f, 0.54f, 0.6f), Quaternion.Euler(0, 6, 0), p + V3(0, 0.27f, 0));
                MBox(g, MStoneC, p + V3(0.05f, 0.77f, 0.07f), V3(0.5f, 0.46f, 0.5f), Quaternion.Euler(0, -9, 3), p + V3(0.05f, 0.77f, 0.07f));
                MBox(g, MStoneB, p + V3(0.6f, 0.2f, -0.05f), V3(0.5f, 0.4f, 0.46f), Quaternion.Euler(0, 14, 0), p + V3(0.6f, 0.2f, -0.05f));
                MBox(g, MStoneB, p + V3(-0.5f, 0.11f, -0.05f), V3(0.36f, 0.22f, 0.3f), Quaternion.Euler(0, 31, 5), p + V3(-0.5f, 0.11f, -0.05f));
                AddSolid("Fallen stones", p + V3(-0.72f, 0, -0.35f), p + V3(0.9f, 0.95f, 0.38f));
            }
            Heap(V3(-3.3f, 0, 0.8f));
            Heap(V3(-6.3f, 0, 3.05f));
            // the galleries' slab ceilings rest on stone beams from every gallery pier to the outer wall
            foreach (float sx in new[] { -1f, 1f })
                foreach (float zc in new[] { 2f, 5f, 8f, 11f, 14f, 17f })
                {
                    // the masonry's own generator, so the demo's props keep their random numbers
                    Color32 beam = MPick(Trim);
                    MNotePick(Trim, beam);
                    Box(g, V3(Mathf.Min(sx * 4.35f, sx * 7.02f), TOP - 0.32f, zc - 0.21f), V3(Mathf.Max(sx * 4.35f, sx * 7.02f), TOP + 0.04f, zc + 0.21f), beam);
                }
        }

        // ------------------------------------------------------------------ textures and materials (LowPolyCryptBuilder's)

        private static float MH(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 974711);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        private static float MGrain(int x, int y, int s, float contrast)
        {
            float v = 0.5f * MH(x >> 2, y >> 2, s) + 0.3f * MH(x >> 1, y >> 1, s + 1) + 0.2f * MH(x, y, s + 2);
            v = 1f + (v - 0.5f) * contrast;
            return Mathf.Round(v * 12f) / 12f;
        }

        private static Texture2D MTex(string name, System.Func<int, int, Color> f)
        {
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, false, false) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, anisoLevel = 0 };
            var px = new Color[64 * 64];
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++) { Color c = f(x, y); c.a = 1f; px[y * 64 + x] = c; }
            t.SetPixels(px);
            t.Apply(false, false);
            generated.Add(t);
            return t;
        }

        private static Texture2D MGrainTex(string name, Color baseColor, int seed, float contrast)
        {
            return MTex(name, (x, y) =>
            {
                Color c = baseColor * MGrain(x, y, seed, contrast);
                c.r *= 1f + 0.08f * (MH(x >> 2, y >> 2, seed + 9) - 0.5f);
                return c;
            });
        }

        private static Texture2D MBrickTex(string name, Color baseColor, int seed)
        {
            return MTex(name, (x, y) =>
            {
                int row = y / 8;
                int xx = (x + (row % 2) * 8) % 64;
                if (xx % 16 == 0 || y % 8 == 0) return baseColor * 0.38f;
                float tone = 0.78f + 0.4f * MH(xx / 16, row, seed + 20);
                return baseColor * tone * MGrain(x, y, seed, 0.5f);
            });
        }

        private static Texture2D MWoodTex(string name, Color baseColor, int seed)
        {
            return MTex(name, (x, y) =>
            {
                float plank = 0.85f + 0.3f * MH(x / 16, 0, seed);
                if (x % 16 == 0) return baseColor * 0.45f;
                float streak = 0.9f + 0.2f * MH(x, y >> 3, seed + 1);
                return baseColor * plank * streak;
            });
        }

        private static Material MLit(string name, Texture2D tex, Color color, float smoothness = 0f, float metallic = 0f, Color? emission = null)
        {
            var m = new Material(Shader.Find("Emberdelve/Lit Speckle")) { name = name };
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (smoothness < 0.1f) { m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
            m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            generated.Add(m);
            return m;
        }

        private static Material MUnlit(string name, Color hdr)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
            m.SetColor("_BaseColor", hdr);
            generated.Add(m);
            return m;
        }

        /// <summary>The material per slot, in slot order.</summary>
        private static Material[] MasonryMaterials()
        {
            var mats = new Material[MSlots];
            mats[MStoneA] = MLit("Masonry_StoneA", MGrainTex("Masonry_Tex_StoneA", new Color(0.50f, 0.46f, 0.42f), 1, 0.55f), Color.white);
            mats[MStoneB] = MLit("Masonry_StoneB", MGrainTex("Masonry_Tex_StoneB", new Color(0.41f, 0.39f, 0.37f), 2, 0.55f), Color.white);
            // the sand tone darkened (light pass of 1 Dec): next to the torch it read nearly white
            mats[MStoneC] = MLit("Masonry_StoneC", MGrainTex("Masonry_Tex_StoneC", new Color(0.57f, 0.50f, 0.42f), 3, 0.6f), Color.white * MSand);
            mats[MBrick] = MLit("Masonry_Brick", MBrickTex("Masonry_Tex_Brick", new Color(0.46f, 0.43f, 0.40f), 4), Color.white);
            mats[MWood] = MLit("Masonry_Wood", MWoodTex("Masonry_Tex_Wood", new Color(0.36f, 0.21f, 0.11f), 6), Color.white);
            mats[MIron] = MLit("Masonry_Iron", MGrainTex("Masonry_Tex_Iron", new Color(0.23f, 0.22f, 0.21f), 7, 0.6f), Color.white, 0.25f, 0.6f);
            mats[MFlame] = MUnlit("Masonry_Flame", new Color(2.6f, 0.85f, 0.1f));
            mats[MCloth] = MLit("Masonry_Cloth", MGrainTex("Masonry_Tex_Cloth", new Color(0.42f, 0.07f, 0.06f), 11, 0.5f), Color.white);
            mats[MMoss] = MLit("Masonry_Moss", MGrainTex("Masonry_Tex_Moss", new Color(0.24f, 0.30f, 0.19f), 12, 0.6f), Color.white);
            mats[MDark] = MLit("Masonry_Dark", null, new Color(0.02f, 0.02f, 0.025f));
            mats[MGlass] = MUnlit("Masonry_Glass", new Color(0.10f, 0.42f, 0.50f));
            mats[MWax] = MLit("Masonry_Wax", null, new Color(0.80f, 0.74f, 0.58f), 0f, 0f, new Color(0.25f, 0.14f, 0.04f));
            mats[MFlameCore] = MUnlit("Masonry_FlameCore", new Color(3.0f, 1.9f, 0.32f));
            return mats;
        }

        // ------------------------------------------------------------------ light

        // Light levels, second pass (owner, 1 Dec 2026: the first pass was brighter and warmer than the original demo and
        // further from the owner's lighting reference of 25 Nov: mean 0.106, p95 0.37, crushed 44 %, warm 38 %). Tuned on
        // the review walk's stops; the measured numbers are in Docs/CURRENT_WORK.md.
        private const float MTorch = 1.8f, MTorchRange = 8f, MHand = 0.35f, MWarmLamps = 0.75f, MCoolLamps = 2.4f, MCarriers = 0.9f;
        private const float MHazePools = 0.8f, MHazeShafts = 0.8f, MHazeTorch = 1f, MHazeMist = 1f, MAmber = 0.6f, MSand = 0.8f;
        private static readonly Color MAmbient = new Color(0.035f, 0.04f, 0.055f);
        /// <summary>Fire colour the warm lamps are pulled towards (MAmber of the way): golden amber, as in the reference, where
        /// the demo's tints read red-orange once URP converts them to linear light.</summary>
        private static readonly Color MAmberFire = new Color(1f, 0.74f, 0.46f);

        /// <summary>
        /// Flat cool ambient and the demo's own blue-grey distance mist (in the haze volume, instead of Unity's fog). The URP
        /// lights beside the demo's lamps take amber fire colours and are kept
        /// out of the spaces their lamp did not light in the demo (the demo's shader boxed each lamp into its room):
        /// lamps in closed rooms (undercroft, vestibule) and the four that carry the hall (corona, braziers) throw soft
        /// shadows; the gallery lamps and the tomb candles reach only as far as their own space. The demo's air comes
        /// back as a haze volume reading the same lamp data: warm pools round the fires and the torch, cool window shafts.
        /// </summary>
        private static void MasonryLighting(CryptDemoLamps lamps, Camera camera)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = MAmbient;
            RenderSettings.fog = false;

            if (lamps != null)
            {
                foreach (Light light in lamps.GetComponentsInChildren<Light>(true))
                {
                    Vector3 p = light.transform.position;
                    bool warm = light.color.r > light.color.b;
                    bool carrier = (Mathf.Abs(p.x) < 0.1f && Mathf.Abs(p.z - 6.5f) < 0.1f) || (Mathf.Abs(Mathf.Abs(p.x) - 2.7f) < 0.1f && Mathf.Abs(p.z - 9.9f) < 0.1f);
                    bool undercroft = p.x < -4.5f && p.y < 3f;
                    bool vestibule = p.z < 0f;
                    bool gallery = Mathf.Abs(p.x) > 6f && p.y > GY;
                    bool tomb = Mathf.Abs(p.x - 3.3f) < 0.1f && Mathf.Abs(p.z - 3.5f) < 0.1f;
                    bool shadowed = carrier || undercroft || vestibule;
                    // gallery lamps stop short of the bay niches and the undercroft under the gallery floor, the tomb
                    // candles short of the gallery ceiling above them; the cross hall's cool lamps reach its far ends
                    light.range = carrier ? 11f : (undercroft || vestibule || tomb ? 4.5f : (gallery ? 5f : (warm ? 7f : 9f)));
                    light.intensity *= carrier ? MCarriers : (warm ? MWarmLamps : MCoolLamps);
                    if (warm) light.color = Color.Lerp(light.color, MAmberFire, MAmber);
                    light.shadows = shadowed ? LightShadows.Soft : LightShadows.None;
                    light.shadowBias = 0.05f; light.shadowNormalBias = 0.3f; light.shadowNearPlane = 0.1f;
                }

                var haze = new GameObject("Demo_Haze");
                haze.transform.SetParent(lamps.transform.parent, false);
                haze.transform.position = V3(0f, 4.2f, 7f);
                haze.transform.localScale = V3(17f, 12f, 30f);
                haze.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                var mr = haze.AddComponent<MeshRenderer>();
                var mat = new Material(Shader.Find("DakaDaka/Crypt Demo/Haze Volume")) { name = "Masonry_Haze" };
                mat.SetFloat("_Warm", MHazePools); mat.SetFloat("_Cool", MHazeShafts); mat.SetFloat("_TorchHaze", MHazeTorch); mat.SetFloat("_Mist", MHazeMist);
                generated.Add(mat);
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            // the held torch: soft shadows as in the low-poly crypt, at the original demo's brightness
            Transform torch = camera != null ? camera.transform.Find("Demo_TorchLight") : null;
            if (torch != null)
            {
                var l = torch.GetComponent<Light>();
                l.color = new Color(1f, 0.76f, 0.52f);
                l.intensity = MTorch; l.range = MTorchRange;
                l.shadows = LightShadows.Soft; l.shadowBias = 0.05f; l.shadowNormalBias = 0.3f; l.shadowNearPlane = 0.1f;
                var hand = new GameObject("Demo_HandLight");
                hand.transform.SetParent(camera.transform, false);
                hand.transform.localPosition = new Vector3(-0.2f, -0.15f, 0.45f);
                var h = hand.AddComponent<Light>();
                h.type = LightType.Point; h.color = new Color(1f, 0.82f, 0.62f); h.intensity = MHand; h.range = 3f; h.shadows = LightShadows.None;
            }
            if (camera != null)
            {
                UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                data.renderShadows = true;
            }
        }

        [MenuItem("DakaDaka/Crypt Demo/Build Playable Demo (Masonry Rules)")]
        public static void BuildMasonryMenu() { Debug.Log(Build(false, false, false, true)); }

        /// <summary>The same forms in the first look (URP Lit, textures, point lights, haze volume) into the same scene.</summary>
        [MenuItem("DakaDaka/Crypt Demo/Build Playable Demo (Masonry Rules, URP Light)")]
        public static void BuildMasonryUrpMenu() { Debug.Log(Build(false, false, false, true, true)); }
    }
}
