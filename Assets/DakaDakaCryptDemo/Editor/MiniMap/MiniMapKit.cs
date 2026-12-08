using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    // ===================================================================================================================
    // Mini-map prop and light-source kit. Everything is built in code from the Geo primitives (no raid art), low-poly,
    // vertex colours, flat shading, real-world scale (metres). All functions take the MiniModule first; every position
    // is in the module's LOCAL frame (like m.Lamp / m.Solid). `yaw` in degrees: 0 = the object's front faces +Z.
    // "intoWallYaw" (wall mounted things): the object's +Z points INTO the wall, pos = point on the wall face where it
    // is mounted; the object sticks out along -Z. So for a wall on the +X side (outward normal -X for the room), the
    // direction into the wall is +X, yaw = 90; wall on -X: yaw = 270; wall on +Z: yaw = 0; wall on -Z: yaw = 180.
    // Floor items: pos.y = the floor level. The paved floor has slabs raising up to ~0.07 above the nominal level, so
    // props are embedded 0.0 and flat things (rug, wax) are lifted; do not put your own flat quads on the floor.
    //
    // LIGHT SOURCES (geometry + m.Lamp [+ m.Pool where a fire makes haze]; boxMin/boxMax = the lamp's local influence box,
    // pass the room's box so light stops at its walls; lamp flicker seeds are varied with R()):
    //   KitCandle(m, pos, height)                          single wax candle + flame, NO lamp (for groups).       ~27 tris
    //   KitCandles(m, pos, radius, count, boxMin, boxMax)  cluster of count candles + wax mound + one lamp.     ~25 + 27*count
    //   KitCandelabrum(m, pos, boxMin, boxMax)             standing iron candelabrum 1.6 m, 3-5 candles, lamp, collider.  ~340
    //   KitWallTorch(m, pos, intoWallYaw, boxMin, boxMax)  iron bracket + wooden torch + flame, lamp + small pool. ~140
    //   KitBrazier(m, pos, boxMin, boxMax, cold=false)     iron tripod bowl, coals, big flame, lamp + pool (cold: blue-white
    //                                                      spectral fire, cool lamp, no pool), collider.          ~250
    //   KitHangingLantern(m, pos, chainTop, boxMin, boxMax) caged candle lantern (pos = lantern centre) on a chain up to
    //                                                      chainTop (a point on the ceiling), lamp.               ~100 + chain (<=240)
    //   KitChandelier(m, pos, radius, candles, chainTop, boxMin, boxMax) iron ring (pos = ring centre) with candles, three
    //                                                      struts, chain to chainTop, lamp.   ~(50*candles + 120) +chain (<=120)
    //   KitOilLamp(m, pos, boxMin, boxMax)                 small clay oil lamp (0.12 m) on a ledge/table, lamp.   ~80
    //   KitGlowCrystal(m, pos, size, boxMin, boxMax)       faceted crystal (kind 7 glass colour, self lit) on a stone stand,
    //                                                      cool lamp (steady). size 1 = 1.2 m tall; collider when size>=0.8. ~125
    // FURNISHING (geometry; collider where it blocks; no lamps):
    //   KitBarrel(m, pos, yaw=0, lying=false, broken=false)           0.9 m barrel (broken: stave stumps + loose staves)  ~80
    //   KitCrate(m, pos, yaw=0, scale=1, broken=false)                0.7 x 0.5 x 0.56 m crate (broken: open, planks)     ~110
    //   KitTable(m, pos, yaw, w, d)                                    table 0.8 m high, footprint w (local X) x d (Z)      ~116
    //   KitBench(m, pos, yaw, length=1.6)                              plank bench 0.45 m high                              ~48
    //   KitStool(m, pos, yaw)                                          three-legged stool 0.46 m                            ~60
    //   KitUrn(m, pos, yaw=0, scale=1, broken=false)                   clay pot 0.7 m (broken: jagged rim + shards)         ~80..120
    //   KitUrnCluster(m, pos, radius, count)                           scatter of urns, some broken                         ~100*count
    //   KitSkull(m, pos, yaw, scale=1)                                 human skull 0.19 m on its base, face toward +Z       ~92
    //   KitBonePile(m, pos, radius)                                    heap of long bones (+ a skull when radius>=0.45)     ~30*bones
    //   KitCoffin(m, pos, yaw, open)                                   wooden coffin 1.9 m (open: lid on floor, skeleton)   ~50 / ~190
    //   KitChain(m, a, b, maxLinks=24)                                 hanging chain between two LOCAL points, 12 tris/link
    //   KitWeaponRack(m, pos, yaw)                                     freestanding rack 1.4 m wide with spears/sword/axe    ~220
    //   KitBookStack(m, pos, count)                                    stack of count books on a surface at pos.y            24*count
    //   KitScroll(m, pos, yaw)                                         rolled parchment lying on a surface                   ~84
    //   KitBanner(m, pos, intoWallYaw, w, h, col)                      cloth banner hanging from a rod, torn bottom; pos = top
    //                                                                  centre on the wall face; col multiplies the study's
    //                                                                  crimson cloth texture (kind 5), pass C(255,255,255,5)  ~48
    //   KitRug(m, pos, yaw, w, d)                                      flat crimson rug with gold border, top 0.09 above floor ~92
    //   KitSack(m, pos, yaw=0)                                         burlap sack 0.55 m                                    ~70
    //   KitCart(m, pos, yaw)                                           small broken two-wheel cart, 1.1 x 1.5 m, collider   ~330
    //   KitStatue(m, pos, yaw, scale=1)                                robed praying statue on a plinth, 2.0 m, collider     ~215
    //   KitAltarTable(m, pos, yaw)                                     stone altar table 2.0 x 1.0 m, 1.0 m high, cloth      ~190
    // Flames: KitFlame(Geo, baseWorld, height, radius, cold, tongues, core) builds tongues whose vertices carry
    // uv.x = height fraction (0 at the root: no sway) and uv.y = a sway seed, which is what the shader's bendFlame needs.
    // ===================================================================================================================
    public static partial class CryptDemoBuilder
    {
        // ------------------------------------------------------------------ palettes (literals only: static init order across files is undefined)

        private static readonly Color32[] KitWaxPal = { C(214, 200, 162), C(200, 186, 148), C(222, 210, 176) };
        private static readonly Color32[] KitClayPal = { C(150, 86, 54), C(138, 78, 48), C(162, 96, 60), C(128, 72, 46) };
        private static readonly Color32[] KitBonePal = { C(206, 198, 172), C(190, 182, 156), C(214, 206, 182) };
        private static readonly Color32[] KitBurlapPal = { C(150, 124, 82), C(138, 114, 76), C(160, 134, 90) };
        private static readonly Color32[] KitLeatherPal = { C(84, 44, 34), C(52, 60, 78), C(60, 78, 52), C(98, 74, 40), C(70, 40, 60), C(110, 90, 60) };
        private static readonly Color32[] KitPlank = { C(104, 64, 30, 1), C(92, 58, 28, 1), C(116, 74, 36, 1), C(84, 52, 26, 1) };
        private static readonly Color32[] KitCrystalPal = { C(90, 200, 255, 7), C(120, 215, 255, 7), C(70, 170, 240, 7) };
        private static readonly Color32 KitIronDark = C(54, 50, 46, 2);
        private static readonly Color32 KitSteel = C(150, 152, 154, 2);
        private static readonly Color32 KitCoal = C(40, 28, 24);
        private static readonly Color32 KitColdCoal = C(40, 48, 62);
        private static readonly Color32 KitDark = C(22, 20, 18);
        private static readonly Color32 KitPitch = C(46, 34, 26, 1);
        private static readonly Color32 KitParchment = C(206, 190, 150);
        private static readonly Color32 KitRope = C(96, 72, 44);
        private static readonly Color32 KitFlameWarm = C(255, 100, 20, 4);
        private static readonly Color32 KitFlameCore = C(255, 214, 90, 4);
        private static readonly Color32 KitFlameCold = C(120, 190, 255, 4);
        private static readonly Color32 KitFlameColdCore = C(210, 236, 255, 4);
        private static readonly Vector3 KitCandleTint = new Vector3(1.45f, 0.88f, 0.38f);
        private static readonly Vector3 KitFireTint = new Vector3(2.86f, 1.48f, 0.59f);
        private static readonly Vector3 KitCoolTint = new Vector3(0.35f, 0.75f, 1.0f);

        // ------------------------------------------------------------------ transform and primitive helpers

        /// <summary>Object frame: module-local origin, rotation and scale; P gives world points for the module's geometry.</summary>
        private sealed class KitXf
        {
            public readonly MiniModule m;
            public readonly Vector3 o;
            public readonly Quaternion q;
            public readonly float s;
            public KitXf(MiniModule m, Vector3 o, Quaternion q, float s = 1f) { this.m = m; this.o = o; this.q = q; this.s = s; }
            public KitXf(MiniModule m, Vector3 o, float yaw, float s = 1f) : this(m, o, Quaternion.Euler(0f, yaw, 0f), s) { }
            public Vector3 L(Vector3 p) { return o + q * (p * s); }
            public Vector3 L(float x, float y, float z) { return L(new Vector3(x, y, z)); }
            public Vector3 P(Vector3 p) { return m.W(L(p)); }
            public Vector3 P(float x, float y, float z) { return m.W(L(new Vector3(x, y, z))); }
            public Vector3 Inv(Vector3 world) { return Quaternion.Inverse(q) * (world - m.W(o)) / s; }
            public KitXf Child(Vector3 off, Quaternion extra) { return new KitXf(m, L(off), q * extra, s); }
        }

        private static Color32 KitKind(Color32 col, int kind) { return new Color32(col.r, col.g, col.b, (byte)Mathf.RoundToInt(kind * 25.5f)); }
        private static float KitSeed() { return R(1.2f, 7.8f); }

        private static void KitBox(KitXf x, Vector3 mn, Vector3 mx, Color32 col, float bevel = 0f)
        {
            Hexa(x.m.g, new[]
            {
                x.P(mn.x, mn.y, mn.z), x.P(mx.x, mn.y, mn.z), x.P(mx.x, mn.y, mx.z), x.P(mn.x, mn.y, mx.z),
                x.P(mn.x, mx.y, mn.z), x.P(mx.x, mx.y, mn.z), x.P(mx.x, mx.y, mx.z), x.P(mn.x, mx.y, mx.z)
            }, col, bevel * x.s);
        }

        private static void KitBoxC(KitXf x, Vector3 c, Vector3 size, Color32 col, float bevel = 0f)
        {
            KitBox(x, c - size * 0.5f, c + size * 0.5f, col, bevel);
        }

        private static void KitLimb(KitXf x, Vector3 a, Vector3 b, float ra, float rb, Color32 col)
        {
            Limb(x.m.g, x.P(a), x.P(b), ra * x.s, rb * x.s, col, 0f);
        }

        private static void KitTubeW(Geo g, Vector3 A, Vector3 B, float ra, float rb, int n, Color32 col, bool capA, bool capB, Vector3 refAxis)
        {
            Vector3 axis = B - A;
            if (axis.sqrMagnitude < 1e-10f) return;
            Vector3 d = axis.normalized;
            Vector3 u = Vector3.Cross(d, refAxis);
            if (u.sqrMagnitude < 1e-6f) u = Vector3.Cross(d, Vector3.right);
            u.Normalize();
            Vector3 v = Vector3.Cross(d, u);
            var pa = new Vector3[n];
            var pb = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / n;
                Vector3 o = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                pa[i] = A + o * ra;
                pb[i] = B + o * rb;
            }
            Vector3 mid = (A + B) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 f = (pa[i] + pa[j] + pb[i] + pb[j]) * 0.25f - mid;
                f -= d * Vector3.Dot(f, d);
                g.Quad(pa[i], pa[j], pb[j], pb[i], f, (i & 1) == 0 ? col : Shade(col, 0.9f));
                if (capA) g.Tri(A, pa[i], pa[j], -d, col);
                if (capB) g.Tri(B, pb[i], pb[j], d, col);
            }
        }

        /// <summary>Faceted n-gon tube/cone between two object-local points (radii in object units).</summary>
        private static void KitTube(KitXf x, Vector3 a, Vector3 b, float ra, float rb, int n, Color32 col, bool capA = true, bool capB = true)
        {
            Vector3 A = x.P(a), B = x.P(b);
            Vector3 dir = B - A;
            Vector3 refAxis = (dir.sqrMagnitude > 1e-10f && Mathf.Abs(dir.normalized.y) > 0.9f) ? x.q * Vector3.right : Vector3.up;
            KitTubeW(x.m.g, A, B, ra * x.s, rb * x.s, n, col, capA, capB, refAxis);
        }

        /// <summary>Extruded polygon (xz outline in object space) between two heights.</summary>
        private static void KitSlab(KitXf x, Vector2[] pts, float y0, float y1, Color32 col, bool capTop, bool capBot, bool inward = false)
        {
            Geo g = x.m.g;
            int n = pts.Length;
            float cx = 0f, cz = 0f;
            for (int i = 0; i < n; i++) { cx += pts[i].x / n; cz += pts[i].y / n; }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector2 a = pts[i], b = pts[j];
                Vector3 p0 = x.P(a.x, y0, a.y), p1 = x.P(b.x, y0, b.y), p2 = x.P(b.x, y1, b.y), p3 = x.P(a.x, y1, a.y);
                Vector3 f = (p0 + p1) * 0.5f - x.P(cx, y0, cz);
                f.y = 0f;
                if (inward) f = -f;
                g.Quad(p0, p1, p2, p3, f, Shade(col, (i & 1) == 0 ? 1f : 0.92f));
                if (capTop) g.Tri(x.P(cx, y1, cz), p3, p2, Vector3.up, col);
                if (capBot) g.Tri(x.P(cx, y0, cz), p0, p1, Vector3.down, col);
            }
        }

        private static Vector2[] KitScale(Vector2[] pts, float k)
        {
            float cx = 0f, cz = 0f;
            foreach (Vector2 p in pts) { cx += p.x / pts.Length; cz += p.y / pts.Length; }
            var r = new Vector2[pts.Length];
            for (int i = 0; i < pts.Length; i++) r[i] = new Vector2(cx + (pts[i].x - cx) * k, cz + (pts[i].y - cz) * k);
            return r;
        }

        private static void KitSolid(KitXf x, string name, Vector3 mn, Vector3 mx)
        {
            Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = x.L(new Vector3((i & 1) == 0 ? mn.x : mx.x, (i & 2) == 0 ? mn.y : mx.y, (i & 4) == 0 ? mn.z : mx.z));
                lo = Vector3.Min(lo, c);
                hi = Vector3.Max(hi, c);
            }
            x.m.Solid("Kit" + name, lo, hi);
        }

        private static void KitUvRange(Geo g, int from, int to, Vector2 uv)
        {
            for (int i = from; i < to && i < g.uv.Count; i++) g.uv[i] = uv;
        }

        /// <param name="raidKind">The fitting's light in the raid's palette (DungeonLightPalette.Kind) for the raid look; -1: by tint.</param>
        private static void KitLight(MiniModule m, Vector3 pos, Vector3 tint, float falloff, Vector3 boxMin, Vector3 boxMax, int raidKind = -1)
        {
            raidLampKind = raidKind;
            try { m.Lamp(pos, tint, falloff, KitSeed(), boxMin, boxMax); }
            finally { raidLampKind = -1; }
        }

        // ------------------------------------------------------------------ flames

        /// <summary>
        /// One four-sided flame tongue rooted at world point b. After the triangles are added their vertices get
        /// uv.x = fraction of the height (0 at the root: the shader's bendFlame leaves it still, more sway towards the tip)
        /// and uv.y = the sway seed. Cold fire starts at uv.x 0.5 so the shader's yellow root colour does not show.
        /// </summary>
        private static void KitTongue(Geo g, Vector3 b, float h, float r, Vector2 lean, float seed, bool cold, Color32 col)
        {
            if (h <= 0.001f) return;
            int s0 = g.v.Count;
            var ra = new Vector3[4];
            var rb = new Vector3[4];
            Vector3 mid = b + new Vector3(lean.x * 0.35f, h * 0.4f, lean.y * 0.35f);
            Vector3 tip = b + new Vector3(lean.x, h, lean.y);
            for (int i = 0; i < 4; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 0.5f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                ra[i] = b + d * r;
                rb[i] = mid + d * r * 0.8f;
            }
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Vector3 f = (ra[i] + ra[j]) * 0.5f - b;
                f.y = 0f;
                g.Quad(ra[i], ra[j], rb[j], rb[i], f, col);
                g.Tri(rb[i], rb[j], tip, f + Vector3.up * 0.3f, col);
            }
            for (int k = s0; k < g.v.Count; k++)
            {
                float t = Mathf.Clamp01((g.v[k].y - b.y) / h);
                g.uv[k] = new Vector2(cold ? 0.5f + 0.5f * t : t, seed);
            }
        }

        private static void KitFlame(Geo g, Vector3 b, float h, float r, bool cold = false, int tongues = 1, bool core = true)
        {
            if (RaidTakesFlame(b, h, cold))
            {
                // raid look: the raid's particle fire burns here; the tongues are drawn dry (the same random draws)
                mDry = true;
                try { KitFlame(g, b, h, r, cold, tongues, core); }
                finally { mDry = false; }
                return;
            }
            Color32 outer = cold ? KitFlameCold : KitFlameWarm, inner = cold ? KitFlameColdCore : KitFlameCore;
            float seed = R(0f, 6f);
            KitTongue(g, b, h, r, new Vector2(R(-0.1f, 0.1f) * h, R(-0.1f, 0.1f) * h), seed, cold, outer);
            if (core) KitTongue(g, b + Vector3.up * (h * 0.02f), h * 0.6f, r * 0.55f, Vector2.zero, seed + 0.7f, cold, inner);
            for (int t = 1; t < tongues; t++)
            {
                float a = R(0f, Mathf.PI * 2f);
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                KitTongue(g, b + new Vector3(dir.x, 0f, dir.y) * r * 0.6f, h * R(0.45f, 0.75f), r * R(0.45f, 0.6f), dir * h * 0.12f, seed + t * 1.7f, cold, outer);
            }
        }

        // ------------------------------------------------------------------ candles

        private static void KitCandleG(Geo g, Vector3 w, float height, float rad, int n, bool lit)
        {
            Color32 wax = Pick(KitWaxPal);
            KitTubeW(g, w, w + Vector3.up * height, rad * 1.1f, rad, n, wax, false, true, Vector3.up);
            if (lit) KitFlame(g, w + Vector3.up * (height + 0.004f), 0.05f, rad * 0.75f, false, 1, false);
        }

        private static void KitCandle(MiniModule m, Vector3 pos, float height)
        {
            KitCandleG(m.g, m.W(pos), height, 0.012f, 5, true);
        }

        private static void KitCandles(MiniModule m, Vector3 pos, float radius, int count, Vector3 boxMin, Vector3 boxMax)
        {
            Geo g = m.g;
            Vector3 w = m.W(pos);
            KitTubeW(g, w, w + Vector3.up * 0.05f, radius * 0.95f, radius * 0.85f, 8, Shade(Pick(KitWaxPal), 0.92f), false, true, Vector3.up);
            var placed = new List<Vector2>();
            int tries = 0;
            while (placed.Count < count && tries < count * 14)
            {
                tries++;
                float a = R(0f, Mathf.PI * 2f), rr = radius * 0.75f * Mathf.Sqrt(R(0f, 1f));
                var p = new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr);
                bool ok = true;
                foreach (Vector2 o in placed) if ((o - p).sqrMagnitude < 0.07f * 0.07f) ok = false;
                if (!ok) continue;
                placed.Add(p);
                KitCandleG(g, w + new Vector3(p.x, 0.04f, p.y), R(0.06f, 0.3f), R(0.011f, 0.016f), 5, R(0f, 1f) > 0.12f);
            }
            float k = Mathf.Lerp(0.75f, 1.25f, Mathf.Clamp01(count / 7f));
            KitLight(m, pos + new Vector3(0f, 0.45f, 0f), KitCandleTint * k, 0.66f, boxMin, boxMax, (int)Emberdelve.EditorTools.DungeonLightPalette.Kind.Candle);
        }

        private static void KitCandelabrum(MiniModule m, Vector3 pos, Vector3 boxMin, Vector3 boxMax)
        {
            var x = new KitXf(m, pos, R(0f, 360f));
            Geo g = m.g;
            Color32 iron = Shade(Iron, 1.05f);
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f + 15f) * Mathf.Deg2Rad;
                KitLimb(x, new Vector3(Mathf.Cos(a) * 0.28f, 0.03f, Mathf.Sin(a) * 0.28f), new Vector3(Mathf.Cos(a) * 0.04f, 0.24f, Mathf.Sin(a) * 0.04f), 0.018f, 0.022f, iron);
            }
            KitTube(x, new Vector3(0, 0.2f, 0), new Vector3(0, 1.3f, 0), 0.03f, 0.02f, 6, iron, false, false);
            KitTube(x, new Vector3(0, 0.42f, 0), new Vector3(0, 0.52f, 0), 0.05f, 0.05f, 6, iron);
            KitTube(x, new Vector3(0, 0.82f, 0), new Vector3(0, 0.9f, 0), 0.045f, 0.045f, 6, iron);
            int candles = rng.Next(3, 6);
            int arms = candles - 1;
            float start = R(0f, 6.28f);
            for (int i = 0; i < arms; i++)
            {
                float a = start + i * Mathf.PI * 2f / arms;
                Vector3 p1 = new Vector3(Mathf.Cos(a) * 0.22f, 1.2f, Mathf.Sin(a) * 0.22f);
                Vector3 p2 = new Vector3(p1.x, 1.36f, p1.z);
                KitLimb(x, new Vector3(0, 1.08f, 0), p1, 0.011f, 0.011f, iron);
                KitLimb(x, p1, p2, 0.011f, 0.011f, iron);
                KitTube(x, p2, p2 + new Vector3(0, 0.04f, 0), 0.035f, 0.028f, 5, iron, false, true);
                KitCandleG(g, x.P(p2 + new Vector3(0, 0.04f, 0)), R(0.14f, 0.24f) * x.s, 0.013f, 5, true);
            }
            KitTube(x, new Vector3(0, 1.3f, 0), new Vector3(0, 1.35f, 0), 0.04f, 0.03f, 5, iron, false, true);
            KitCandleG(g, x.P(0, 1.35f, 0), R(0.18f, 0.28f), 0.014f, 5, true);
            KitSolid(x, "Candelabrum", new Vector3(-0.22f, 0f, -0.22f), new Vector3(0.22f, 1.6f, 0.22f));
            KitLight(m, pos + new Vector3(0f, 1.75f, 0f), KitCandleTint * (0.8f + 0.1f * candles), 0.5f, boxMin, boxMax, (int)Emberdelve.EditorTools.DungeonLightPalette.Kind.SocketCandles);
        }

        // ------------------------------------------------------------------ wall torch, brazier

        private static void KitWallTorch(MiniModule m, Vector3 pos, float intoWallYaw, Vector3 boxMin, Vector3 boxMax)
        {
            var x = new KitXf(m, pos, intoWallYaw);
            Geo g = m.g;
            Color32 iron = Shade(Iron, 1.1f);
            KitBox(x, new Vector3(-0.05f, -0.09f, -0.012f), new Vector3(0.05f, 0.09f, 0.02f), iron);
            KitLimb(x, new Vector3(0, -0.01f, -0.01f), new Vector3(0, -0.03f, -0.22f), 0.014f, 0.014f, iron);
            KitTube(x, new Vector3(0, -0.07f, -0.26f), new Vector3(0, 0.05f, -0.26f), 0.05f, 0.07f, 6, iron, false, false);
            Vector3 sa = new Vector3(0, -0.2f, -0.22f), sb = new Vector3(0, 0.55f, -0.34f);
            KitLimb(x, sa, sb, 0.024f, 0.03f, Pick(KitPlank));
            Vector3 dn = (sb - sa).normalized;
            Vector3 h0 = sb - dn * 0.1f, h1 = sb + dn * 0.04f;
            KitTube(x, h0, h1, 0.04f, 0.058f, 6, KitPitch, true, true);
            KitTube(x, sb - dn * 0.12f, sb - dn * 0.1f, 0.036f, 0.036f, 6, iron, false, false);
            KitFlame(g, x.P(h1 + dn * 0.0f), 0.36f * x.s, 0.055f, false, 3, true);
            Vector3 lp = new Vector3(0, 0.8f, -0.5f);
            KitLight(m, x.L(lp), KitFireTint * 0.8f, 0.62f, boxMin, boxMax, (int)Emberdelve.EditorTools.DungeonLightPalette.Kind.WallTorch);
            float seed = KitSeed();
            m.Pool(x.L(0, 0.72f, -0.42f), new Vector3(0.55f, 0.7f, 0.55f), 0.13f, seed);
        }

        private static void KitBrazier(MiniModule m, Vector3 pos, Vector3 boxMin, Vector3 boxMax, bool cold = false)
        {
            var x = new KitXf(m, pos, R(0f, 360f));
            Geo g = m.g;
            Color32 iron = Shade(Iron, 1.1f);
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f + 15f) * Mathf.Deg2Rad;
                Vector3 foot = new Vector3(Mathf.Cos(a) * 0.36f, 0f, Mathf.Sin(a) * 0.36f);
                Vector3 top = new Vector3(Mathf.Cos(a) * 0.2f, 0.72f, Mathf.Sin(a) * 0.2f);
                KitLimb(x, foot, top, 0.022f, 0.02f, iron);
            }
            for (int i = 0; i < 3; i++)
            {
                float a0 = (i * 120f + 15f) * Mathf.Deg2Rad, a1 = ((i + 1) * 120f + 15f) * Mathf.Deg2Rad;
                KitLimb(x, new Vector3(Mathf.Cos(a0) * 0.295f, 0.29f, Mathf.Sin(a0) * 0.295f), new Vector3(Mathf.Cos(a1) * 0.295f, 0.29f, Mathf.Sin(a1) * 0.295f), 0.012f, 0.012f, iron);
            }
            KitTube(x, new Vector3(0, 0.62f, 0), new Vector3(0, 0.84f, 0), 0.15f, 0.34f, 8, iron, true, false);
            KitTube(x, new Vector3(0, 0.82f, 0), new Vector3(0, 0.86f, 0), 0.34f, 0.35f, 8, iron, false, false);
            KitTube(x, new Vector3(0, 0.72f, 0), new Vector3(0, 0.86f, 0), 0.28f, 0.26f, 8, cold ? KitColdCoal : KitCoal, false, true);
            for (int i = 0; i < 4; i++)
            {
                float a = R(0f, 6.28f), r = R(0.03f, 0.2f), s = R(0.05f, 0.09f);
                int s0 = g.v.Count;
                KitBoxC(x, new Vector3(Mathf.Cos(a) * r, 0.87f, Mathf.Sin(a) * r), new Vector3(s, s * 0.7f, s), cold ? C(120, 190, 255, 4) : C(255, 90, 20, 4));
                KitUvRange(g, s0, g.v.Count, new Vector2(cold ? 0.7f : 0.45f, R(0f, 6f)));
            }
            KitFlame(g, x.P(0, 0.88f, 0), 0.75f * x.s, 0.2f, cold, 3, true);
            KitSolid(x, cold ? "ColdBrazier" : "Brazier", new Vector3(-0.38f, 0f, -0.38f), new Vector3(0.38f, 0.95f, 0.38f));
            if (cold)
            {
                KitLight(m, pos + new Vector3(0f, 1.2f, 0f), new Vector3(0.5f, 1.05f, 1.5f), 0.5f, boxMin, boxMax);
            }
            else
            {
                float seed = KitSeed();
                m.Lamp(pos + new Vector3(0f, 1.2f, 0f), KitFireTint, 0.54f, seed, boxMin, boxMax);
                m.Pool(pos + new Vector3(0f, 1.15f, 0f), new Vector3(1.12f, 1.32f, 1.12f), 0.22f, seed);
            }
        }

        // ------------------------------------------------------------------ chain, lantern, chandelier

        private static void KitChain(MiniModule m, Vector3 a, Vector3 b, int maxLinks = 24)
        {
            Vector3 A = m.W(a), B = m.W(b);
            float len = Vector3.Distance(A, B);
            if (len < 0.05f) return;
            Vector3 d = (B - A) / len;
            float pitch = Mathf.Max(0.085f, len / maxLinks);
            int n = Mathf.Max(1, Mathf.FloorToInt(len / pitch));
            pitch = len / n;
            float w = Mathf.Clamp(pitch * 0.42f, 0.03f, 0.08f);
            Vector3 up = Mathf.Abs(d.y) > 0.95f ? Vector3.forward : Vector3.up;
            Quaternion q0 = Quaternion.LookRotation(d, up);
            for (int i = 0; i < n; i++)
            {
                Quaternion q = (i & 1) == 0 ? q0 : q0 * Quaternion.Euler(0f, 0f, 90f);
                Block(m.g, A + d * (pitch * (i + 0.5f)), new Vector3(w, w * 0.38f, pitch * 1.12f), q, Shade(Iron, R(0.9f, 1.1f)), 0f);
            }
        }

        private static void KitHangingLantern(MiniModule m, Vector3 pos, Vector3 chainTop, Vector3 boxMin, Vector3 boxMax)
        {
            var x = new KitXf(m, pos, R(0f, 360f));
            Color32 iron = Shade(Iron, 1.1f);
            KitBox(x, new Vector3(-0.09f, -0.15f, -0.09f), new Vector3(0.09f, -0.13f, 0.09f), iron);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f, sz = (i & 2) == 0 ? -1f : 1f;
                KitLimb(x, new Vector3(sx * 0.075f, -0.13f, sz * 0.075f), new Vector3(sx * 0.075f, 0.1f, sz * 0.075f), 0.007f, 0.007f, iron);
            }
            KitTube(x, new Vector3(0, 0.1f, 0), new Vector3(0, 0.2f, 0), 0.115f, 0.02f, 4, iron, false, true);
            KitCandleG(m.g, x.P(0, -0.13f, 0), 0.12f * x.s, 0.014f, 4, true);
            KitChain(m, x.L(0, 0.21f, 0), chainTop, 20);
            miniHighLamp = true;
            KitLight(m, pos, KitCandleTint, 0.7f, boxMin, boxMax, (int)Emberdelve.EditorTools.DungeonLightPalette.Kind.Torch);   // a hanging lantern lights its hall
            miniHighLamp = false;
        }

        private static void KitChandelier(MiniModule m, Vector3 pos, float radius, int candles, Vector3 chainTop, Vector3 boxMin, Vector3 boxMax)
        {
            var x = new KitXf(m, pos, 0f);
            Color32 iron = Shade(Iron, 1.1f);
            int n = Mathf.Clamp(candles, 4, 8);
            var pts = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                pts[i] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            }
            for (int i = 0; i < n; i++) KitLimb(x, pts[i], pts[(i + 1) % n], 0.02f, 0.02f, iron);
            for (int i = 0; i < n; i++) KitCandleG(m.g, x.P(pts[i] + new Vector3(0f, 0.02f, 0f)), R(0.12f, 0.2f), 0.014f, 4, true);
            Vector3 apex = new Vector3(0f, 0.55f, 0f);
            for (int i = 0; i < 3; i++) KitLimb(x, pts[(i * n) / 3], apex, 0.008f, 0.008f, iron);
            KitChain(m, pos + apex, chainTop, 10);
            miniHighLamp = true;
            KitLight(m, pos + new Vector3(0f, 0.35f, 0f), KitCandleTint * (0.9f + 0.05f * n), 0.42f, boxMin, boxMax, (int)Emberdelve.EditorTools.DungeonLightPalette.Kind.SocketChandelier);
            miniHighLamp = false;
        }

        private static void KitOilLamp(MiniModule m, Vector3 pos, Vector3 boxMin, Vector3 boxMax)
        {
            var x = new KitXf(m, pos, R(0f, 360f));
            Color32 clay = Pick(KitClayPal);
            KitTube(x, new Vector3(0, 0, 0), new Vector3(0, 0.035f, 0), 0.045f, 0.06f, 6, clay, true, true);
            KitTube(x, new Vector3(0, 0.035f, 0), new Vector3(0, 0.05f, 0), 0.06f, 0.03f, 6, clay, false, true);
            KitLimb(x, new Vector3(0.05f, 0.04f, 0), new Vector3(0.11f, 0.05f, 0), 0.014f, 0.01f, clay);
            KitBox(x, new Vector3(-0.095f, 0.02f, -0.008f), new Vector3(-0.05f, 0.05f, 0.008f), Shade(clay, 0.9f));
            KitFlame(m.g, x.P(0.11f, 0.058f, 0), 0.05f * x.s, 0.009f, false, 1, false);
            KitLight(m, x.L(0.1f, 0.12f, 0f), KitCandleTint * 0.85f, 0.8f, boxMin, boxMax, (int)Emberdelve.EditorTools.DungeonLightPalette.Kind.SocketLamp);
        }

        private static void KitCrystalShard(KitXf x, float h, float r, Color32 col)
        {
            KitTube(x, new Vector3(0, 0, 0), new Vector3(0, h * 0.2f, 0), 0f, r, 6, col, false, false);
            KitTube(x, new Vector3(0, h * 0.2f, 0), new Vector3(0, h * 0.78f, 0), r, r, 6, col, false, false);
            KitTube(x, new Vector3(0, h * 0.78f, 0), new Vector3(r * 0.2f, h, 0), r, 0f, 6, Shade(col, 1.1f), false, false);
        }

        private static void KitGlowCrystal(MiniModule m, Vector3 pos, float size, Vector3 boxMin, Vector3 boxMax)
        {
            var x = new KitXf(m, pos, R(0f, 360f), size);
            KitTube(x, new Vector3(0, 0, 0), new Vector3(0, 0.3f, 0), 0.22f, 0.15f, 6, Pick(Grim), true, false);
            KitBox(x, new Vector3(-0.2f, 0.3f, -0.2f), new Vector3(0.2f, 0.34f, 0.2f), Pick(Trim));
            KitCrystalShard(x.Child(new Vector3(0, 0.34f, 0), Quaternion.identity), 0.86f, 0.12f, Pick(KitCrystalPal));
            KitCrystalShard(x.Child(new Vector3(0.1f, 0.34f, 0.04f), Quaternion.Euler(0, 40, 24)), 0.45f, 0.06f, Pick(KitCrystalPal));
            KitCrystalShard(x.Child(new Vector3(-0.09f, 0.34f, -0.05f), Quaternion.Euler(0, 200, 20)), 0.38f, 0.05f, Pick(KitCrystalPal));
            if (size >= 0.8f) KitSolid(x, "Crystal", new Vector3(-0.22f, 0f, -0.22f), new Vector3(0.22f, 0.4f, 0.22f));
            m.Lamp(x.L(0, 0.8f, 0), KitCoolTint * 1.2f, 0.45f, 0f, boxMin, boxMax);
        }

        // ------------------------------------------------------------------ furnishing

        private static void KitBarrel(MiniModule m, Vector3 pos, float yaw = 0f, bool lying = false, bool broken = false)
        {
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            KitXf x = lying ? new KitXf(m, pos + new Vector3(0f, 0.34f, 0f), q * Quaternion.Euler(0f, 0f, 90f)) : new KitXf(m, pos + new Vector3(0f, 0.45f, 0f), q);
            Color32 wood = Pick(KitPlank);
            KitTube(x, new Vector3(0, -0.45f, 0), new Vector3(0, 0, 0), 0.26f, 0.33f, 8, wood, true, false);
            if (!broken)
            {
                KitTube(x, new Vector3(0, 0, 0), new Vector3(0, 0.45f, 0), 0.33f, 0.26f, 8, wood, false, true);
            }
            else
            {
                for (int i = 0; i < 8; i++)
                {
                    if (R(0f, 1f) < 0.25f) continue;
                    float h = R(0.12f, 0.45f);
                    float a0 = i * Mathf.PI / 4f, a1 = (i + 1) * Mathf.PI / 4f;
                    float rt = Mathf.Lerp(0.33f, 0.26f, h / 0.45f);
                    Vector3 p0 = x.P(Mathf.Cos(a0) * 0.33f, 0f, Mathf.Sin(a0) * 0.33f), p1 = x.P(Mathf.Cos(a1) * 0.33f, 0f, Mathf.Sin(a1) * 0.33f);
                    Vector3 p2 = x.P(Mathf.Cos(a1) * rt, h, Mathf.Sin(a1) * rt), p3 = x.P(Mathf.Cos(a0) * rt, h + R(-0.05f, 0.05f), Mathf.Sin(a0) * rt);
                    m.g.Quad(p0, p1, p2, p3, (p0 + p1) * 0.5f - x.P(0, 0, 0), Shade(wood, i % 2 == 0 ? 1f : 0.9f));
                }
                for (int i = 0; i < 3; i++)
                {
                    Vector3 c = m.W(pos) + new Vector3(R(-0.5f, 0.5f), 0.02f, R(-0.5f, 0.5f));
                    Block(m.g, c + new Vector3(0, 0.03f, 0), new Vector3(0.07f, 0.015f, 0.45f), Quaternion.Euler(R(-6f, 6f), R(0f, 360f), 0f), Shade(wood, 0.9f), 0f);
                }
            }
            if (!broken)
            {
                KitTube(x, new Vector3(0, -0.35f, 0), new Vector3(0, -0.3f, 0), 0.292f, 0.292f, 8, Shade(Iron, 1.05f), false, false);
                KitTube(x, new Vector3(0, 0.3f, 0), new Vector3(0, 0.35f, 0), 0.3f, 0.3f, 8, Shade(Iron, 1.05f), false, false);
            }
            KitTube(x, new Vector3(0, -0.06f, 0), new Vector3(0, 0.0f, 0), 0.335f, 0.335f, 8, Shade(Iron, 1.0f), false, false);
            KitSolid(x, "Barrel", new Vector3(-0.34f, -0.45f, -0.34f), new Vector3(0.34f, 0.45f, 0.34f));
        }

        private static void KitCrate(MiniModule m, Vector3 pos, float yaw = 0f, float scale = 1f, bool broken = false)
        {
            var x = new KitXf(m, pos, yaw, scale);
            Color32 wood = Pick(KitPlank), dark = Shade(wood, 0.8f);
            Vector3 mn = new Vector3(-0.35f, 0f, -0.28f), mx = new Vector3(0.35f, 0.5f, 0.28f);
            if (!broken)
            {
                KitBox(x, mn, mx, wood);
            }
            else
            {
                KitBox(x, mn, new Vector3(mx.x, 0.04f, mx.z), dark);
                KitBox(x, new Vector3(mn.x, 0f, mn.z), new Vector3(mn.x + 0.03f, 0.5f, mx.z), wood);
                KitBox(x, new Vector3(mx.x - 0.03f, 0f, mn.z), new Vector3(mx.x, 0.38f, mx.z), wood);
                KitBox(x, new Vector3(mn.x, 0f, mn.z), new Vector3(mx.x, 0.5f, mn.z + 0.03f), wood);
                KitBoxC(x, new Vector3(0.1f, 0.2f, mx.z - 0.01f), new Vector3(0.45f, 0.08f, 0.03f), wood);
                for (int i = 0; i < 2; i++)
                    Block(m.g, m.W(pos) + new Vector3(R(-0.55f, 0.55f), 0.04f, R(-0.5f, -0.2f)), new Vector3(0.1f, 0.025f, 0.55f), Quaternion.Euler(R(-5f, 5f), R(0f, 360f), 0f), dark, 0f);
            }
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f, sz = (i & 2) == 0 ? -1f : 1f;
                if (broken && i == 3) continue;
                KitBox(x, new Vector3(sx * 0.35f - 0.025f, 0f, sz * 0.28f - 0.025f), new Vector3(sx * 0.35f + 0.025f, broken ? 0.4f : 0.5f, sz * 0.28f + 0.025f), dark);
            }
            if (!broken)
            {
                KitBox(x, new Vector3(-0.36f, 0.08f, -0.295f), new Vector3(0.36f, 0.14f, -0.275f), dark);
                KitBox(x, new Vector3(-0.36f, 0.36f, -0.295f), new Vector3(0.36f, 0.42f, -0.275f), dark);
                KitBox(x, new Vector3(-0.36f, 0.08f, 0.275f), new Vector3(0.36f, 0.14f, 0.295f), dark);
                KitBox(x, new Vector3(-0.36f, 0.36f, 0.275f), new Vector3(0.36f, 0.42f, 0.295f), dark);
            }
            KitSolid(x, "Crate", new Vector3(-0.38f, 0f, -0.31f), new Vector3(0.38f, 0.5f, 0.31f));
        }

        private static void KitTable(MiniModule m, Vector3 pos, float yaw, float w, float d)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank), dark = Shade(wood, 0.82f);
            KitBox(x, new Vector3(-w * 0.5f, 0.76f, -d * 0.5f), new Vector3(w * 0.5f, 0.82f, d * 0.5f), wood, 0.01f);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f, sz = (i & 2) == 0 ? -1f : 1f;
                float cx = sx * (w * 0.5f - 0.1f), cz = sz * (d * 0.5f - 0.1f);
                KitBox(x, new Vector3(cx - 0.035f, 0f, cz - 0.035f), new Vector3(cx + 0.035f, 0.76f, cz + 0.035f), dark);
            }
            KitBox(x, new Vector3(-w * 0.5f + 0.1f, 0.62f, -d * 0.5f + 0.085f), new Vector3(w * 0.5f - 0.1f, 0.72f, -d * 0.5f + 0.115f), dark);
            KitBox(x, new Vector3(-w * 0.5f + 0.1f, 0.62f, d * 0.5f - 0.115f), new Vector3(w * 0.5f - 0.1f, 0.72f, d * 0.5f - 0.085f), dark);
            KitSolid(x, "Table", new Vector3(-w * 0.5f, 0f, -d * 0.5f), new Vector3(w * 0.5f, 0.82f, d * 0.5f));
        }

        private static void KitBench(MiniModule m, Vector3 pos, float yaw, float length = 1.6f)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank), dark = Shade(wood, 0.82f);
            float hl = length * 0.5f;
            KitBox(x, new Vector3(-hl, 0.4f, -0.14f), new Vector3(hl, 0.45f, 0.14f), wood);
            for (int i = 0; i < 2; i++)
            {
                float cx = (i == 0 ? -1f : 1f) * (hl - 0.1f);
                KitBox(x, new Vector3(cx - 0.025f, 0f, -0.12f), new Vector3(cx + 0.025f, 0.4f, 0.12f), dark);
            }
            KitBox(x, new Vector3(-hl + 0.12f, 0.15f, -0.015f), new Vector3(hl - 0.12f, 0.19f, 0.015f), dark);
            KitSolid(x, "Bench", new Vector3(-hl, 0f, -0.15f), new Vector3(hl, 0.45f, 0.15f));
        }

        private static void KitStool(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank);
            KitTube(x, new Vector3(0, 0.42f, 0), new Vector3(0, 0.46f, 0), 0.16f, 0.16f, 6, wood, true, true);
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f + 20f) * Mathf.Deg2Rad;
                KitLimb(x, new Vector3(Mathf.Cos(a) * 0.17f, 0f, Mathf.Sin(a) * 0.17f), new Vector3(Mathf.Cos(a) * 0.11f, 0.43f, Mathf.Sin(a) * 0.11f), 0.018f, 0.022f, Shade(wood, 0.82f));
            }
            KitSolid(x, "Stool", new Vector3(-0.18f, 0f, -0.18f), new Vector3(0.18f, 0.46f, 0.18f));
        }

        private static void KitUrn(MiniModule m, Vector3 pos, float yaw = 0f, float scale = 1f, bool broken = false)
        {
            var x = new KitXf(m, pos, yaw, scale);
            Color32 clay = Pick(KitClayPal);
            float[] ys = { 0f, 0.1f, 0.32f, 0.5f, 0.62f, 0.7f };
            float[] rs = { 0.1f, 0.19f, 0.24f, 0.17f, 0.105f, 0.125f };
            const int n = 8;
            var ring = new Vector3[ys.Length][];
            int cut = rng.Next(0, n);
            for (int k = 0; k < ys.Length; k++)
            {
                ring[k] = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    float a = (i + 0.5f) * Mathf.PI * 2f / n;
                    float y = ys[k];
                    if (broken && k >= 3 && ((i - cut + n) % n) < 4) y = Mathf.Lerp(ys[2], ys[k], R(0.05f, 0.65f));
                    ring[k][i] = x.P(Mathf.Cos(a) * rs[k], y, Mathf.Sin(a) * rs[k]);
                }
            }
            Vector3 axis0 = x.P(0, 0.3f, 0);
            for (int k = 0; k < ys.Length - 1; k++)
            {
                Color32 bandCol = Shade(clay, k == 3 ? 0.82f : 1f);
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector3 f = (ring[k][i] + ring[k][j]) * 0.5f - axis0;
                    f.y = 0f;
                    m.g.Quad(ring[k][i], ring[k][j], ring[k + 1][j], ring[k + 1][i], f, Shade(bandCol, (i & 1) == 0 ? 1f : 0.92f));
                }
            }
            KitTube(x, new Vector3(0, 0, 0), new Vector3(0, 0.01f, 0), 0.1f, 0.1f, 8, Shade(clay, 0.8f), true, false);
            if (broken)
            {
                for (int i = 0; i < 3; i++)
                    Block(m.g, m.W(pos) + new Vector3(R(-0.3f, 0.3f), 0.025f, R(-0.3f, 0.3f)) * scale, new Vector3(R(0.06f, 0.12f), 0.02f, R(0.06f, 0.1f)) * scale, Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f)), Shade(clay, R(0.8f, 1f)), 0f);
            }
            KitSolid(x, "Urn", new Vector3(-0.22f, 0f, -0.22f), new Vector3(0.22f, 0.62f, 0.22f));
        }

        private static void KitUrnCluster(MiniModule m, Vector3 pos, float radius, int count)
        {
            var placed = new List<Vector3>();
            int tries = 0;
            while (placed.Count < count && tries < count * 10)
            {
                tries++;
                float a = R(0f, Mathf.PI * 2f), r = radius * Mathf.Sqrt(R(0f, 1f));
                float sc = R(0.65f, 1.05f);
                Vector3 p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                bool ok = true;
                foreach (Vector3 o in placed) if (new Vector2(o.x - p.x, o.z - p.z).magnitude < 0.2f + 0.2f * (o.y + sc) * 0.5f + 0.1f) ok = false;
                if (!ok) continue;
                placed.Add(new Vector3(p.x, sc, p.z));
                KitUrn(m, pos + p, R(0f, 360f), sc, R(0f, 1f) < 0.3f);
            }
        }

        private static void KitSkull(MiniModule m, Vector3 pos, float yaw, float scale = 1f)
        {
            var x = new KitXf(m, pos, yaw, scale);
            Color32 bone = Pick(KitBonePal);
            Hexa(m.g, new[]
            {
                x.P(-0.055f, 0.04f, -0.075f), x.P(0.055f, 0.04f, -0.075f), x.P(0.045f, 0.04f, 0.075f), x.P(-0.045f, 0.04f, 0.075f),
                x.P(-0.07f, 0.14f, -0.07f), x.P(0.07f, 0.14f, -0.07f), x.P(0.06f, 0.14f, 0.06f), x.P(-0.06f, 0.14f, 0.06f)
            }, bone, 0.012f * scale);
            KitBox(x, new Vector3(-0.04f, 0f, -0.01f), new Vector3(0.04f, 0.045f, 0.07f), Shade(bone, 0.9f));
            KitBox(x, new Vector3(-0.045f, 0.075f, 0.058f), new Vector3(-0.015f, 0.1f, 0.07f), KitDark);
            KitBox(x, new Vector3(0.015f, 0.075f, 0.058f), new Vector3(0.045f, 0.1f, 0.07f), KitDark);
            KitBox(x, new Vector3(-0.007f, 0.05f, 0.062f), new Vector3(0.007f, 0.07f, 0.074f), KitDark);
        }

        private static void KitBonePile(MiniModule m, Vector3 pos, float radius)
        {
            int bones = Mathf.Clamp(Mathf.RoundToInt(radius * 7f), 4, 8);
            Vector3 w = m.W(pos);
            for (int i = 0; i < bones; i++)
            {
                float a = R(0f, Mathf.PI * 2f), r = radius * Mathf.Sqrt(R(0f, 1f)) * 0.8f;
                float y = R(0.02f, 0.02f + 0.12f * (1f - r / Mathf.Max(0.05f, radius)));
                float yawB = R(0f, Mathf.PI), half = R(0.12f, 0.2f), tilt = R(-0.12f, 0.12f);
                Vector3 c = w + new Vector3(Mathf.Cos(a) * r, y + 0.015f, Mathf.Sin(a) * r);
                Vector3 d = new Vector3(Mathf.Cos(yawB), tilt, Mathf.Sin(yawB)).normalized * half;
                Color32 bone = Pick(KitBonePal);
                Limb(m.g, c - d, c + d, 0.012f, 0.012f, bone, 0f);
                Block(m.g, c - d, new Vector3(0.035f, 0.03f, 0.03f), Quaternion.Euler(0f, R(0f, 180f), 0f), bone, 0f);
                if (i % 2 == 0) Block(m.g, c + d, new Vector3(0.035f, 0.03f, 0.03f), Quaternion.Euler(0f, R(0f, 180f), 0f), bone, 0f);
            }
            if (radius >= 0.45f) KitSkull(m, pos + new Vector3(R(-0.1f, 0.1f), 0.02f, R(-0.1f, 0.1f)), R(0f, 360f), 1f);
        }

        private static void KitCoffin(MiniModule m, Vector3 pos, float yaw, bool open)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank);
            Vector2[] outline = { new Vector2(-0.17f, -0.95f), new Vector2(0.17f, -0.95f), new Vector2(0.3f, -0.25f), new Vector2(0.24f, 0.95f), new Vector2(-0.24f, 0.95f), new Vector2(-0.3f, -0.25f) };
            const float hBox = 0.42f;
            if (!open)
            {
                KitSlab(x, outline, 0f, hBox, wood, false, false);
                KitSlab(x, KitScale(outline, 1.04f), hBox, hBox + 0.05f, Shade(wood, 1.05f), true, false);
                KitSlab(x, KitScale(outline, 0.7f), hBox + 0.05f, hBox + 0.08f, Shade(wood, 0.9f), true, false);
            }
            else
            {
                Vector2[] inner = KitScale(outline, 0.86f);
                KitSlab(x, outline, 0f, hBox, wood, false, false);
                KitSlab(x, inner, 0.06f, hBox, Shade(wood, 0.7f), false, false, true);
                float cx = 0f, cz = 0f;
                for (int i = 0; i < outline.Length; i++) { cx += outline[i].x / outline.Length; cz += outline[i].y / outline.Length; }
                for (int i = 0; i < outline.Length; i++)
                {
                    int j = (i + 1) % outline.Length;
                    m.g.Quad(x.P(outline[i].x, hBox, outline[i].y), x.P(outline[j].x, hBox, outline[j].y), x.P(inner[j].x, hBox, inner[j].y), x.P(inner[i].x, hBox, inner[i].y), Vector3.up, Shade(wood, 1.05f));
                    m.g.Tri(x.P(cx, 0.06f, cz), x.P(inner[i].x, 0.06f, inner[i].y), x.P(inner[j].x, 0.06f, inner[j].y), Vector3.up, Shade(wood, 0.6f));
                }
                KitXf lid = x.Child(new Vector3(0.95f, 0.0f, -0.1f), Quaternion.Euler(0f, 18f, 0f));
                KitSlab(lid, KitScale(outline, 1.04f), 0.04f, 0.09f, Shade(wood, 1.05f), true, false);
                KitSkull(m, x.L(0f, 0.1f, 0.68f), yaw + 180f, 0.9f);
                Color32 bone = Pick(KitBonePal);
                Limb(m.g, x.P(-0.1f, 0.1f, -0.55f), x.P(-0.12f, 0.1f, 0.3f), 0.014f, 0.012f, bone, 0f);
                Limb(m.g, x.P(0.1f, 0.1f, -0.5f), x.P(0.13f, 0.1f, 0.35f), 0.014f, 0.012f, bone, 0f);
                Limb(m.g, x.P(-0.12f, 0.1f, 0.15f), x.P(0.12f, 0.1f, 0.12f), 0.012f, 0.012f, bone, 0f);
            }
            KitSolid(x, "Coffin", new Vector3(-0.32f, 0f, -0.97f), new Vector3(0.32f, 0.5f, 0.97f));
        }

        private static void KitWeaponRack(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank), dark = Shade(wood, 0.82f), steel = KitSteel;
            for (int i = 0; i < 2; i++)
            {
                float px = i == 0 ? -0.65f : 0.65f;
                KitBox(x, new Vector3(px - 0.03f, 0f, -0.03f), new Vector3(px + 0.03f, 1.5f, 0.03f), wood);
                KitBox(x, new Vector3(px - 0.04f, 0f, -0.2f), new Vector3(px + 0.04f, 0.05f, 0.2f), dark);
            }
            foreach (float ry in new[] { 0.45f, 1.0f, 1.45f }) KitBox(x, new Vector3(-0.65f, ry, -0.02f), new Vector3(0.65f, ry + 0.05f, 0.02f), dark);
            KitLimb(x, new Vector3(-0.5f, 0f, 0.07f), new Vector3(-0.46f, 1.8f, 0.04f), 0.014f, 0.014f, wood);
            KitLimb(x, new Vector3(-0.46f, 1.8f, 0.04f), new Vector3(-0.456f, 1.98f, 0.036f), 0.03f, 0.004f, steel);
            KitBox(x, new Vector3(-0.22f, 0.1f, 0.05f), new Vector3(-0.18f, 0.95f, 0.06f), steel);
            KitBox(x, new Vector3(-0.29f, 0.95f, 0.045f), new Vector3(-0.11f, 0.975f, 0.065f), dark);
            KitBox(x, new Vector3(-0.212f, 0.975f, 0.047f), new Vector3(-0.188f, 1.15f, 0.063f), dark);
            KitBox(x, new Vector3(-0.22f, 1.15f, 0.045f), new Vector3(-0.18f, 1.19f, 0.065f), steel);
            KitLimb(x, new Vector3(0.2f, 0f, 0.07f), new Vector3(0.22f, 1.25f, 0.05f), 0.015f, 0.015f, wood);
            KitBox(x, new Vector3(0.22f, 1.0f, 0.03f), new Vector3(0.36f, 1.22f, 0.07f), steel);
            KitLimb(x, new Vector3(0.5f, 0f, 0.07f), new Vector3(0.5f, 1.1f, 0.05f), 0.014f, 0.014f, wood);
            KitBox(x, new Vector3(0.46f, 1.1f, 0.02f), new Vector3(0.54f, 1.2f, 0.08f), KitIronDark);
            KitSolid(x, "WeaponRack", new Vector3(-0.72f, 0f, -0.22f), new Vector3(0.72f, 1.6f, 0.22f));
        }

        private static void KitBookStack(MiniModule m, Vector3 pos, int count)
        {
            var x = new KitXf(m, pos, R(0f, 360f));
            float y = 0f;
            for (int i = 0; i < count; i++)
            {
                float w = 0.19f * R(0.85f, 1.15f), t = R(0.03f, 0.055f), d = 0.14f * R(0.85f, 1.15f);
                KitXf b = x.Child(new Vector3(R(-0.012f, 0.012f), y, R(-0.012f, 0.012f)), Quaternion.Euler(0f, R(-18f, 18f), 0f));
                KitBox(b, new Vector3(-w * 0.5f, 0f, -d * 0.5f), new Vector3(w * 0.5f, t, d * 0.5f), Pick(KitLeatherPal));
                KitBox(b, new Vector3(-w * 0.5f + 0.006f, 0.004f, -d * 0.5f + 0.01f), new Vector3(w * 0.5f - 0.006f, t - 0.004f, d * 0.5f + 0.006f), KitParchment);
                y += t;
            }
        }

        private static void KitScroll(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            KitTube(x, new Vector3(-0.17f, 0.03f, 0), new Vector3(0.17f, 0.03f, 0), 0.028f, 0.028f, 6, KitParchment, true, true);
            Color32 wood = Pick(KitPlank);
            KitTube(x, new Vector3(-0.19f, 0.03f, 0), new Vector3(-0.17f, 0.03f, 0), 0.04f, 0.04f, 6, wood, true, true);
            KitTube(x, new Vector3(0.17f, 0.03f, 0), new Vector3(0.19f, 0.03f, 0), 0.04f, 0.04f, 6, wood, true, true);
            KitTube(x, new Vector3(-0.02f, 0.03f, 0), new Vector3(0.02f, 0.03f, 0), 0.033f, 0.033f, 6, C(120, 40, 36), false, false);
        }

        private static void KitBanner(MiniModule m, Vector3 pos, float intoWallYaw, float w, float h, Color32 col)
        {
            var x = new KitXf(m, pos, intoWallYaw);
            Geo g = m.g;
            Color32 cloth = KitKind(col, 5);
            Color32 wood = Pick(KitPlank);
            KitLimb(x, new Vector3(-w * 0.5f - 0.05f, 0f, -0.04f), new Vector3(w * 0.5f + 0.05f, 0f, -0.04f), 0.015f, 0.015f, wood);
            KitBoxC(x, new Vector3(-w * 0.5f - 0.06f, 0f, -0.04f), new Vector3(0.035f, 0.035f, 0.035f), Shade(Iron, 1.1f));
            KitBoxC(x, new Vector3(w * 0.5f + 0.06f, 0f, -0.04f), new Vector3(0.035f, 0.035f, 0.035f), Shade(Iron, 1.1f));
            const int n = 5;
            float sw = w / n;
            var bot = new float[n + 1];
            for (int i = 0; i <= n; i++) bot[i] = -h * R(0.78f, 1f);
            Vector3 outDir = x.q * Vector3.back;
            int s0 = g.v.Count;
            var zt = new float[n];
            for (int i = 0; i < n; i++)
            {
                float xl = -w * 0.5f + i * sw, xr = xl + sw;
                zt[i] = -0.05f - 0.012f * Mathf.Sin(i * 1.7f);
                float zb = zt[i] - R(0.005f, 0.03f);
                g.Quad(x.P(xl, -0.02f, zt[i]), x.P(xr, -0.02f, zt[i]), x.P(xr, bot[i + 1], zb), x.P(xl, bot[i], zb), outDir, cloth);
                if (R(0f, 1f) > 0.45f)
                    g.Tri(x.P(xl + sw * 0.2f, bot[i], zb), x.P(xr - sw * 0.2f, bot[i + 1], zb), x.P((xl + xr) * 0.5f, Mathf.Min(bot[i], bot[i + 1]) - h * R(0.05f, 0.14f), zb), outDir, cloth);
            }
            KitUvRange(g, s0, g.v.Count, new Vector2(0.18f, 0.5f));
            int s1 = g.v.Count;
            float sx0 = -sw * 0.275f, sx1 = sw * 0.275f;
            float bl = Mathf.Lerp(bot[2], bot[3], 0.225f), br = Mathf.Lerp(bot[2], bot[3], 0.775f);
            float zs = zt[2] - 0.006f;
            g.Quad(x.P(sx0, -0.02f, zs), x.P(sx1, -0.02f, zs), x.P(sx1, br, zs - 0.004f), x.P(sx0, bl, zs - 0.004f), outDir, cloth);
            KitUvRange(g, s1, g.v.Count, new Vector2(0.5f, 0.55f));
        }

        private static void KitRug(MiniModule m, Vector3 pos, float yaw, float w, float d)
        {
            var x = new KitXf(m, pos, yaw);
            Geo g = m.g;
            const float y0 = 0.03f, y1 = 0.09f;
            Color32 cloth = C(255, 255, 255, 5);
            int s0 = g.v.Count;
            KitBox(x, new Vector3(-w * 0.5f, y0, -d * 0.5f), new Vector3(w * 0.5f, y1, d * 0.5f), cloth, 0.012f);
            KitUvRange(g, s0, g.v.Count, new Vector2(0.2f, 0.5f));
            int s1 = g.v.Count;
            float b0 = 0.14f, bw = 0.07f, top = y1 + 0.004f;
            KitBox(x, new Vector3(-w * 0.5f + b0, y1, -d * 0.5f + b0), new Vector3(w * 0.5f - b0, top, -d * 0.5f + b0 + bw), cloth);
            KitBox(x, new Vector3(-w * 0.5f + b0, y1, d * 0.5f - b0 - bw), new Vector3(w * 0.5f - b0, top, d * 0.5f - b0), cloth);
            KitBox(x, new Vector3(-w * 0.5f + b0, y1, -d * 0.5f + b0 + bw), new Vector3(-w * 0.5f + b0 + bw, top, d * 0.5f - b0 - bw), cloth);
            KitBox(x, new Vector3(w * 0.5f - b0 - bw, y1, -d * 0.5f + b0 + bw), new Vector3(w * 0.5f - b0, top, d * 0.5f - b0 - bw), cloth);
            KitUvRange(g, s1, g.v.Count, new Vector2(0.5f, 0.55f));
        }

        private static void KitSack(MiniModule m, Vector3 pos, float yaw = 0f)
        {
            var x = new KitXf(m, pos, Quaternion.Euler(R(-5f, 5f), yaw, R(-5f, 5f)));
            Color32 c = Pick(KitBurlapPal);
            KitTube(x, new Vector3(0, 0, 0), new Vector3(0, 0.22f, 0), 0.17f, 0.22f, 6, c, true, false);
            KitTube(x, new Vector3(0, 0.22f, 0), new Vector3(0, 0.4f, 0), 0.22f, 0.12f, 6, Shade(c, 0.95f), false, false);
            KitTube(x, new Vector3(0, 0.4f, 0), new Vector3(0, 0.5f, 0), 0.12f, 0.07f, 6, c, false, false);
            KitTube(x, new Vector3(0, 0.44f, 0), new Vector3(0, 0.47f, 0), 0.085f, 0.085f, 6, KitRope, false, false);
            KitTube(x, new Vector3(0, 0.5f, 0), new Vector3(0, 0.58f, 0), 0.07f, 0.1f, 6, Shade(c, 1.05f), false, true);
            KitSolid(x, "Sack", new Vector3(-0.23f, 0f, -0.23f), new Vector3(0.23f, 0.56f, 0.23f));
        }

        private static void KitWheel(KitXf x, Vector3 c, float r, int segs, bool broken, Color32 wood)
        {
            var pts = new Vector3[segs];
            for (int i = 0; i < segs; i++)
            {
                float a = i * Mathf.PI * 2f / segs;
                pts[i] = c + new Vector3(0f, Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            }
            int rimCount = broken ? segs - 3 : segs;
            for (int i = 0; i < rimCount; i++) KitLimb(x, pts[i], pts[(i + 1) % segs], 0.035f, 0.035f, wood);
            for (int i = 0; i < segs / 2; i++)
            {
                if (broken && i == 2) continue;
                KitLimb(x, pts[i], pts[i + segs / 2], 0.015f, 0.015f, Shade(wood, 0.9f));
            }
            KitTube(x, c + new Vector3(-0.05f, 0, 0), c + new Vector3(0.05f, 0, 0), 0.05f, 0.05f, 6, Shade(Iron, 1.1f), true, true);
        }

        private static void KitCart(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank), dark = Shade(wood, 0.8f);
            KitXf b = x.Child(new Vector3(0.55f, 0.35f, 0f), Quaternion.Euler(0f, 0f, 16f));
            KitLimb(b, new Vector3(0, 0, 0), new Vector3(-1.1f, 0, 0), 0.025f, 0.025f, Shade(Iron, 1.1f));
            KitWheel(b, new Vector3(0, 0, 0), 0.35f, 6, false, wood);
            KitBox(b, new Vector3(-1.03f, 0.04f, -0.7f), new Vector3(-0.07f, 0.09f, 0.7f), wood);
            KitBox(b, new Vector3(-1.03f, 0.09f, -0.7f), new Vector3(-0.07f, 0.4f, -0.67f), dark);
            KitBox(b, new Vector3(-0.1f, 0.09f, -0.7f), new Vector3(-0.07f, 0.4f, 0.7f), dark);
            KitBox(b, new Vector3(-1.03f, 0.09f, -0.7f), new Vector3(-1.0f, 0.3f, -0.1f), dark);
            KitBox(b, new Vector3(-1.03f, 0.09f, 0.35f), new Vector3(-1.0f, 0.2f, 0.7f), dark);
            KitLimb(b, new Vector3(-0.25f, 0.06f, 0.7f), new Vector3(-0.3f, -0.28f, 1.55f), 0.025f, 0.025f, wood);
            KitLimb(b, new Vector3(-0.85f, 0.06f, 0.7f), new Vector3(-0.8f, -0.1f, 1.45f), 0.025f, 0.025f, wood);
            KitXf lost = x.Child(new Vector3(-1.15f, 0.06f, 0.5f), Quaternion.Euler(0f, 20f, 84f));
            KitWheel(lost, Vector3.zero, 0.35f, 6, true, dark);
            for (int i = 0; i < 2; i++)
                Block(m.g, x.P(R(-0.9f, -0.2f), 0.03f, R(-0.9f, -0.5f)), new Vector3(0.1f, 0.025f, 0.6f) * x.s, Quaternion.Euler(R(-4f, 4f), R(0f, 360f), 0f), dark, 0f);
            KitSolid(x, "Cart", new Vector3(-0.9f, 0f, -0.8f), new Vector3(0.95f, 0.75f, 1.55f));
        }

        private static void KitStatue(MiniModule m, Vector3 pos, float yaw, float scale = 1f)
        {
            var x = new KitXf(m, pos, yaw, scale);
            Color32 st = Pick(Grim);
            KitBox(x, new Vector3(-0.45f, 0f, -0.45f), new Vector3(0.45f, 0.35f, 0.45f), Pick(Trim), 0.03f);
            KitBox(x, new Vector3(-0.5f, 0.35f, -0.5f), new Vector3(0.5f, 0.4f, 0.5f), Pick(Trim));
            KitTube(x, new Vector3(0, 0.4f, 0), new Vector3(0, 1.3f, 0), 0.34f, 0.2f, 6, st, false, false);
            KitTube(x, new Vector3(0, 1.3f, 0), new Vector3(0, 1.62f, 0), 0.2f, 0.24f, 6, Shade(st, 0.95f), false, false);
            KitBox(x, new Vector3(-0.27f, 1.5f, -0.14f), new Vector3(0.27f, 1.68f, 0.14f), st, 0.02f);
            KitTube(x, new Vector3(0, 1.66f, 0), new Vector3(0, 1.96f, 0), 0.13f, 0.05f, 6, Shade(st, 1.05f), false, true);
            KitBox(x, new Vector3(-0.05f, 1.72f, 0.08f), new Vector3(0.05f, 1.84f, 0.12f), Shade(st, 0.45f));
            KitLimb(x, new Vector3(0.27f, 1.6f, 0f), new Vector3(0.16f, 1.22f, 0.2f), 0.06f, 0.05f, Shade(st, 0.92f));
            KitLimb(x, new Vector3(-0.27f, 1.6f, 0f), new Vector3(-0.16f, 1.22f, 0.2f), 0.06f, 0.05f, Shade(st, 0.92f));
            KitBox(x, new Vector3(-0.07f, 1.17f, 0.15f), new Vector3(0.07f, 1.27f, 0.27f), Shade(st, 1.08f));
            KitLimb(x, new Vector3(0, 0.45f, 0.24f), new Vector3(0, 1.2f, 0.24f), 0.018f, 0.012f, KitSteel);
            KitBox(x, new Vector3(-0.12f, 1.2f, 0.22f), new Vector3(0.12f, 1.235f, 0.26f), Shade(st, 0.8f));
            KitBox(x, new Vector3(-0.02f, 1.235f, 0.23f), new Vector3(0.02f, 1.3f, 0.25f), Shade(st, 0.8f));
            KitSolid(x, "Statue", new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 2.0f, 0.5f));
        }

        private static void KitAltarTable(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            Geo g = m.g;
            KitBox(x, new Vector3(-1.1f, 0f, -0.6f), new Vector3(1.1f, 0.08f, 0.6f), Pick(Ashlar), 0.02f);
            KitBox(x, new Vector3(-0.85f, 0.08f, -0.4f), new Vector3(-0.55f, 0.82f, 0.4f), Pick(Ashlar), 0.02f);
            KitBox(x, new Vector3(0.55f, 0.08f, -0.4f), new Vector3(0.85f, 0.82f, 0.4f), Pick(Ashlar), 0.02f);
            KitBox(x, new Vector3(-1.0f, 0.82f, -0.5f), new Vector3(1.0f, 0.98f, 0.5f), Pick(Trim), 0.03f);
            int s0 = g.v.Count;
            KitBox(x, new Vector3(-1.04f, 0.981f, -0.3f), new Vector3(1.04f, 0.987f, 0.3f), C(255, 255, 255, 5));
            KitBox(x, new Vector3(1.034f, 0.55f, -0.3f), new Vector3(1.04f, 0.987f, 0.3f), C(255, 255, 255, 5));
            KitBox(x, new Vector3(-1.04f, 0.55f, -0.3f), new Vector3(-1.034f, 0.987f, 0.3f), C(255, 255, 255, 5));
            KitUvRange(g, s0, g.v.Count, new Vector2(0.2f, 0.5f));
            KitSolid(x, "Altar", new Vector3(-1.1f, 0f, -0.6f), new Vector3(1.1f, 1.0f, 0.6f));
        }
    }
}
