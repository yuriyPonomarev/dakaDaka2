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
    //   KitCandles(m, pos, radius, count, boxMin, boxMax)  candle cluster, wax or tray, one lamp.            ~25 + 27*count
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
    //   KitTable(m, pos, yaw, w, d)                                    oak table 0.82 m high, footprint w (local X) x d (Z)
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
    //   KitRug(m, pos, yaw, w, d)                                      woven medallion or runner, bound ends, top 0.064 above floor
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

        // CryptRelics is a 2048 x 1024 sRGB sheet. Rects are in pixels from its top left.
        private static Vector2 RelicUV(float px, float py) => new Vector2(px / 2048f, 1f - py / 1024f);

        // a,b are the lower edge. Geo.Tri can reverse the winding independently for each triangle.
        private static void RelicQuad(Geo g, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal,
            Color32 fallback, Rect pixels, Color32 tint)
        {
            if (mDry) return;
            int first = g.v.Count;
            g.Quad(a, b, c, d, normal, miniRaidLook ? KitKind(tint, 3) : fallback);
            if (!miniRaidLook) return;
            for (int i = first; i < g.v.Count; i++)
            {
                Vector3 v = g.v[i];
                g.uv[i] = RelicUV(v.Equals(a) || v.Equals(d) ? pixels.xMin : pixels.xMax,
                    v.Equals(a) || v.Equals(b) ? pixels.yMax : pixels.yMin);
            }
        }

        // Continuous glaze across the joins. Each fragment retains its place in the unbroken vessel.
        private static void KitGlaze(Geo g, Vector3[][] ring, float[] levels, Vector3 axis, Color32 clay, bool broken)
        {
            if (mDry) return;
            int last = levels.Length - 1, n = ring[0].Length;
            float Y(int k) => 504f - 496f * levels[k] / levels[last];
            Color32 glaze = clay.b > clay.r ? C(155, 214, 235) : C(255, 227, 203);
            for (int k = 0; k < last; k++)
            {
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector3 a = ring[k][i], b = ring[k][j];
                    Vector3 normal = (a + b) * .5f - axis;
                    normal.y = 0f;
                    var cut = new Rect(1032f + i * 496f / n, Y(k + 1), 496f / n, Y(k) - Y(k + 1));
                    RelicQuad(g, a, b, ring[k + 1][j], ring[k + 1][i], normal, clay, cut,
                        Shade(glaze, (i & 1) == 0 ? 1f : .91f));
                }
            }

            // Give the mouth a thickness and close the inside against the foot.
            Vector3 Inner(Vector3 v) => new Vector3(Mathf.Lerp(axis.x, v.x, .85f), v.y, Mathf.Lerp(axis.z, v.z, .85f));
            Color32 inside = KitKind(Shade(clay, .32f), 1);
            Vector3 floor = new Vector3(axis.x, ring[0][0].y, axis.z);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 a = ring[last][i], b = ring[last][j];
                Vector3 p = Inner(a), q = Inner(b);
                g.Quad(a, b, q, p, Vector3.up, KitKind(Shade(clay, 1.24f), 1));
                Vector3 nrm = axis - (a + b) * .5f;
                nrm.y = 0;
                if (broken)
                {
                    g.Quad(p, q, ring[0][j], ring[0][i], nrm, inside);
                    g.Tri(ring[0][i], ring[0][j], floor, Vector3.up, inside);
                }
                else
                {
                    Vector3 lip = Vector3.up * ((a.y - floor.y) * .12f);
                    g.Quad(p, q, q - lip, p - lip, nrm, inside);
                    g.Tri(p - lip, q - lip, floor, Vector3.up, KitDark);
                }
            }
        }

        private static void KitTubeW(Geo g, Vector3 A, Vector3 B, float ra, float rb, int n, Color32 col, bool capA, bool capB,
            Vector3 refAxis, Rect? wrap = null)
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
                Color32 facet = (i & 1) == 0 ? col : Shade(col, .9f);
                if (wrap.HasValue)
                {
                    Rect r = wrap.Value;
                    float w = r.width / n;
                    RelicQuad(g, pa[i], pa[j], pb[j], pb[i], f, facet,
                        new Rect(r.x + w * i, r.y, w, r.height), (i & 1) == 0 ? C(247, 235, 220) : C(220, 207, 194));
                }
                else g.Quad(pa[i], pa[j], pb[j], pb[i], f, facet);
                if (capA) g.Tri(A, pa[i], pa[j], -d, col);
                if (capB) g.Tri(B, pb[i], pb[j], d, col);
            }
        }

        /// <summary>Faceted n-gon tube/cone between two object-local points (radii in object units).</summary>
        private static void KitTube(KitXf x, Vector3 a, Vector3 b, float ra, float rb, int n, Color32 col,
            bool capA = true, bool capB = true, Rect? wrap = null)
        {
            Vector3 A = x.P(a), B = x.P(b);
            Vector3 dir = B - A;
            Vector3 refAxis = (dir.sqrMagnitude > 1e-10f && Mathf.Abs(dir.normalized.y) > 0.9f) ? x.q * Vector3.right : Vector3.up;
            KitTubeW(x.m.g, A, B, ra * x.s, rb * x.s, n, col, capA, capB, refAxis, wrap);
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

        // CryptCandlework: upper half beeswax, middle band engraved iron, bottom hammered brass.
        // All three share the prop submesh. Keep UVs off the boundaries for the smaller mips.
        private static void KitRoundBand(Geo g, Vector3 bottom, float height, float lower, float upper,
            int sides, Color32 tint, float v0, float v1, int repeats = 1, float phase = 0f, bool inside = false)
        {
            if (mDry) return;
            Vector3 Radial(int side)
            {
                float a = phase + 2f * Mathf.PI * side / sides;
                return V3(Mathf.Cos(a), 0, Mathf.Sin(a));
            }
            Vector3 axis = Vector3.up * height;
            for (int i = 0; i < sides; i++)
            {
                Vector3 p = Radial(i), q = Radial((i + 1) % sides);
                Vector3 a = bottom + p * lower, b = bottom + axis + p * upper;
                Vector3 c = bottom + axis + q * upper, d = bottom + q * lower;
                int first = g.v.Count;
                g.Quad(a, b, c, d, (p + q) * (inside ? -1 : 1), miniRaidLook ? KitKind(tint, 6) : tint);
                if (!miniRaidLook) continue;
                float u0 = .02f + .96f * ((i * repeats) % sides) / sides;
                float u1 = u0 + .96f * repeats / sides;
                for (int k = first; k < g.v.Count; k++)
                {
                    Vector3 v = g.v[k];
                    g.uv[k] = new Vector2(v.Equals(a) || v.Equals(b) ? u0 : u1,
                        v.Equals(a) || v.Equals(d) ? v0 : v1);
                }
            }
        }

        // Tilted facets around a shallow pool, a dark wick and a few raised drips on larger candles.
        private static void KitWax(Geo g, Vector3 w, float height, float rad, int n, Color32 wax, bool lit)
        {
            if (mDry) return;
            float rotation = (w.x * 17f + w.z * 11f) % (2 * Mathf.PI);
            Vector3 top = w + Vector3.up * height;
            // Share the candle's height gradient along the lip and drips. A plain vertex colour
            // here leaves black stripes across the hot wax in shadow.
            float rimV = lit ? .98f : .805f;
            KitRoundBand(g, w, height, rad * 1.07f, rad, n, wax, .525f, rimV, 1, rotation);
            Color32 lip = KitKind(Shade(wax, 1.09f), miniRaidLook ? 6 : 1);
            for (int k = 0; k < n; k++)
            {
                Vector3 Rim(int i)
                {
                    float angle = rotation + Mathf.PI * 2 * i / n;
                    return top + rad * V3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                }
                int first = g.v.Count;
                Vector3 a = Rim(k), b = Rim((k + 1) % n);
                g.Tri(a, b, top - Vector3.up * rad * .18f, Vector3.up, lip);
                if (rad >= .016f && (k == 0 || k == n / 2))
                {
                    Vector3 dir = ((a + b) * .5f - top).normalized;
                    float len = Mathf.Min(height * .72f, rad * (k == 0 ? 2.5f : 1.25f));
                    Vector3 start = top + dir * (rad * .9f);
                    Vector3 side = (b - a).normalized * (rad * .19f);
                    Vector3 bead = start + dir * (.19f * rad) - Vector3.up * (len * .8f);
                    Vector3 end = start + dir * (.015f * rad) - Vector3.up * len;
                    Vector3 crown = start + dir * (.17f * rad);
                    g.Tri(start - side, start + side, crown, Vector3.up, lip);
                    g.Tri(start - side, crown, bead, dir, lip);
                    g.Tri(start + side, crown, bead, dir, lip);
                    g.Tri(start - side, bead, end, dir, lip);
                    g.Tri(start + side, bead, end, dir, lip);
                }
                if (!miniRaidLook) continue;
                float u = .02f + .96f * (k + .5f) / n;
                for (int j = first; j < g.v.Count; j++)
                {
                    float t = Mathf.Clamp01((g.v[j].y - w.y) / height);
                    float v = Mathf.Lerp(.525f, rimV, t);
                    g.uv[j] = new Vector2(u, lit ? Mathf.Min(.983f, v + .014f) : v);
                }
            }
            if (rad >= .016f || !lit)
                Limb(g, top - Vector3.up * (.2f * rad), top + V3(.002f, .011f, 0), .0025f, .0018f, C(44, 27, 21, 1), 0);
        }

        private static void KitCandleG(Geo g, Vector3 w, float height, float rad, int n, bool lit)
        {
            KitWax(g, w, height, rad, n, Pick(KitWaxPal), lit);
            if (lit) KitFlame(g, w + Vector3.up * (height + .004f), .05f, rad * .75f, false, 1, false);
        }

        // Hammered tray with a raised, rolled brass edge. The UVs stay on the hammered strip.
        private static void KitDripPan(Geo g, Vector3 w, float radius, float height, int n, bool underside = false)
        {
            if (mDry) return;
            Color32 brass = C(199, 144, 78, 2);
            KitRoundBand(g, w, height, radius * .78f, radius, n, C(224, 206, 177, 2), .035f, .22f);
            Vector3 center = w + Vector3.up * height;
            for (int i = 0; i < n; i++)
            {
                Vector3 Edge(int j)
                {
                    float a = Mathf.PI * 2f * (j % n) / n;
                    return center + V3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius;
                }
                Vector3 a = Edge(i), b = Edge(i + 1);
                if (underside) g.Tri(w, w + (a - center) * .78f, w + (b - center) * .78f, Vector3.down, C(77, 60, 42, 2));
                int start = g.v.Count;
                g.Tri(center, a, b, Vector3.up, miniRaidLook ? C(255, 222, 164, 6) : brass);
                if (miniRaidLook)
                    for (int j = start; j < g.v.Count; j++)
                    {
                        Vector3 v = (g.v[j] - center) / radius;
                        g.uv[j] = new Vector2(.5f + v.x * .47f, .125f + v.z * .096f);
                    }
                Vector3 pull = Vector3.up * (.03f * radius);
                Vector3 ra = a + pull, rb = b + pull;
                g.Quad(a, b, rb, ra, a - center, brass);
                Vector3 ia = Vector3.Lerp(ra, center + pull, .052f), ib = Vector3.Lerp(rb, center + pull, .052f);
                g.Quad(ra, rb, ib, ia, Vector3.up, brass);
                g.Quad(ia, ib, ib - pull, ia - pull, center - a, Shade(brass, .69f));
            }
        }

        private static void KitCandle(MiniModule m, Vector3 pos, float height)
        {
            KitCandleG(m.g, m.W(pos), height, 0.012f, 5, true);
        }

        private static void KitCandles(MiniModule m, Vector3 pos, float radius, int count, Vector3 boxMin, Vector3 boxMax,
            bool readingTray = false)
        {
            Geo g = m.g;
            Vector3 w = m.W(pos);
            Color32 wax = Shade(Pick(KitWaxPal), .92f);
            KitDripPan(g, w, radius * .96f, .041f, readingTray ? 16 : 8);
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
                Vector3 foot = w + V3(p.x, .04f, p.y);
                if (readingTray)
                    KitTubeW(g, foot, foot + Vector3.up * .012f, .041f, .033f, 7, wax, false, true, Vector3.up);
                float height = R(.06f, .3f), width = R(.011f, .016f);
                KitCandleG(g, foot, height, readingTray ? width * 1.55f : width, readingTray ? 7 : 5, R(0f, 1f) > .12f);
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

        private static void KitWheel(Geo g, Vector3 c, float r, float halfWidth, float bottom, float top,
            int sides, int n, Color32 brass, Color32 dark)
        {
            if (mDry) return;
            // One hollow, faceted wheel. The patterned frieze is the outer surface.
            Vector3 At(float y) => c + Vector3.up * y;
            Vector3 Dir(float angle) => V3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            float inner = r - halfWidth, outer = r + halfWidth;
            KitRoundBand(g, At(bottom), top - bottom, outer, outer, sides, C(235, 230, 211, 2), .274f, .477f, n);
            KitRoundBand(g, At(bottom), top - bottom, inner, inner, sides, C(177, 176, 171, 2), .035f, .219f, n, 0, true);
            for (int i = 0; i < sides; i++)
            {
                Vector3 u = Dir(i * 2 * Mathf.PI / sides), v = Dir((i + 1) % sides * 2 * Mathf.PI / sides);
                void Edge(float y, Vector3 facing, Color32 tint)
                {
                    Vector3 p = At(y);
                    g.Quad(p + u * inner, p + u * outer, p + v * outer, p + v * inner, facing, tint);
                }
                Edge(top, Vector3.up, brass);
                Edge(bottom, Vector3.down, dark);
            }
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
            KitWheel(m.g, x.P(Vector3.zero), radius, .033f, -.058f, .036f, n, n, C(181, 134, 74, 2), iron);
            for (int i = 0; i < n; i++)
            {
                Vector3 seat = x.P(pts[i] + Vector3.up * .032f);
                KitDripPan(m.g, seat, .071f, .029f, 8, true);
                KitCandleG(m.g, seat + Vector3.up * .029f, R(.12f, .2f), .022f, 6, true);
            }
            Vector3 apex = new Vector3(0f, 0.55f, 0f);
            for (int i = 0; i < 3; i++) KitLimb(x, (pts[i * n / 3] + pts[i * n / 3 + 1]) * .5f + Vector3.up * .027f, apex, .012f, .012f, iron);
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
            int first = m.g.v.Count;
            KitTube(x, new Vector3(0, -0.45f, 0), new Vector3(0, 0, 0), 0.26f, 0.33f, 8, wood, true, false, new Rect(8, 768, 752, 247));
            if (!broken)
            {
                KitTube(x, new Vector3(0, 0, 0), new Vector3(0, 0.45f, 0), 0.33f, 0.26f, 8, wood, false, true, new Rect(8, 521, 752, 247));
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
                    float len = h * 247f / .45f;
                    RelicQuad(m.g, p0, p1, p2, p3, (p0 + p1) * .5f - x.P(0, 0, 0), wood,
                        new Rect(8 + i * 94, 768 - len, 94, len), C(233, 211, 190));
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
            if (miniRaidLook)
                for (int i = first; i < m.g.v.Count; i++)
                {
                    Vector3 v = x.Inv(m.g.v[i]);
                    if (Mathf.Abs(v.y) < .449f || Mathf.Abs(Vector3.Dot(m.g.n[i], x.q * Vector3.up)) < .999f) continue;
                    m.g.c[i] = C(199, 186, 163, 3);
                    m.g.uv[i] = RelicUV(384 + v.x * 1390, 766 + v.z * 920);
                }
            KitSolid(x, "Barrel", new Vector3(-0.34f, -0.45f, -0.34f), new Vector3(0.34f, 0.45f, 0.34f));
        }

        private static void KitCrate(MiniModule m, Vector3 pos, float yaw = 0f, float scale = 1f, bool broken = false)
        {
            var x = new KitXf(m, pos, yaw, scale);
            Color32 wood = Pick(KitPlank), dark = Shade(wood, 0.8f);
            void Board(Vector3 a, Vector3 b, Color32 tint) => KitTimber(x, (a + b) * .5f, b - a, tint);
            Vector3 mn = new Vector3(-0.35f, 0f, -0.28f), mx = new Vector3(0.35f, 0.5f, 0.28f);
            if (!broken)
            {
                int first = m.g.v.Count;
                KitBox(x, mn, mx, miniRaidLook ? C(216, 205, 194, 3) : wood);
                if (miniRaidLook)
                    for (int i = first; i < m.g.v.Count; i++)
                    {
                        Vector3 v = x.Inv(m.g.v[i]), n = Quaternion.Inverse(x.q) * m.g.n[i];
                        float u = Mathf.Abs(n.x) > .5f ? v.z / .56f : v.x / .7f;
                        float t = Mathf.Abs(n.y) > .5f ? v.z / .56f + .5f : v.y * 2;
                        m.g.uv[i] = RelicUV(384 + u * 746, 1014 - t * 490);
                    }
            }
            else
            {
                Board(mn, new Vector3(mx.x, 0.04f, mx.z), dark);
                Board(new Vector3(mn.x, 0f, mn.z), new Vector3(mn.x + 0.03f, 0.5f, mx.z), wood);
                Board(new Vector3(mx.x - 0.03f, 0f, mn.z), new Vector3(mx.x, 0.38f, mx.z), wood);
                Board(new Vector3(mn.x, 0f, mn.z), new Vector3(mx.x, 0.5f, mn.z + 0.03f), wood);
                KitTimber(x, new Vector3(0.1f, 0.2f, mx.z - 0.01f), new Vector3(0.45f, 0.08f, 0.03f), wood);
                for (int i = 0; i < 2; i++)
                    Block(m.g, m.W(pos) + new Vector3(R(-0.55f, 0.55f), 0.04f, R(-0.5f, -0.2f)), new Vector3(0.1f, 0.025f, 0.55f), Quaternion.Euler(R(-5f, 5f), R(0f, 360f), 0f), dark, 0f);
            }
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f, sz = (i & 2) == 0 ? -1f : 1f;
                if (broken && i == 3) continue;
                Board(new Vector3(sx * 0.35f - 0.025f, 0f, sz * 0.28f - 0.025f), new Vector3(sx * 0.35f + 0.025f, broken ? 0.4f : 0.5f, sz * 0.28f + 0.025f), dark);
            }
            if (!broken)
            {
                Board(new Vector3(-0.36f, 0.08f, -0.295f), new Vector3(0.36f, 0.14f, -0.275f), dark);
                Board(new Vector3(-0.36f, 0.36f, -0.295f), new Vector3(0.36f, 0.42f, -0.275f), dark);
                Board(new Vector3(-0.36f, 0.08f, 0.275f), new Vector3(0.36f, 0.14f, 0.295f), dark);
                Board(new Vector3(-0.36f, 0.36f, 0.275f), new Vector3(0.36f, 0.42f, 0.295f), dark);
            }
            KitSolid(x, "Crate", new Vector3(-0.38f, 0f, -0.31f), new Vector3(0.38f, 0.5f, 0.31f));
        }

        // CryptFurnishings is a 2048-square sRGB atlas. Pixel rectangles use a top-left origin.
        // Kind 9 shares the existing prop slot. The study palette still uses vertex colour.
        private static Vector2 FurnishingUV(float px, float py) => new Vector2(px / 2048f, 1f - py / 2048f);

        private static void KitTimber(KitXf x, Vector3 center, Vector3 size, Color32 wood, float bevel = 0f)
        {
            if (mDry) return;
            Geo g = x.m.g;
            int first = g.v.Count;
            int value = Mathf.Clamp(wood.r * 2 + 19, 80, 255);
            KitBoxC(x, center, size, miniRaidLook ? C(value, value - 9, value - 16, 9) : wood, bevel);
            if (!miniRaidLook) return;

            // Project along the board, including tilted shelves. Sample a different cut for each piece.
            int axis = size.y > size.x ? 1 : 0;
            if (size.z > size[axis]) axis = 2;
            int b = (axis + 1) % 3, c = (axis + 2) % 3;
            Vector3 p = x.L(center);
            int seed = Mathf.Abs(Mathf.RoundToInt(p.x * 241 + p.y * 173 + p.z * 317));
            float length = Mathf.Min(2000, size[axis] * 670);
            float start = 24 + (2000 - length) * ((seed % 47) / 46f);
            float row = 1152 + 256 * (seed % 4);
            Quaternion inv = Quaternion.Inverse(x.q);
            Vector3 origin = x.P(center);
            for (int i = first; i < g.v.Count; i++)
            {
                Vector3 v = inv * (g.v[i] - origin) / x.s;
                Vector3 n = inv * g.n[i];
                int across = Mathf.Abs(n[b]) > Mathf.Abs(n[c]) ? c : b;
                float u = Mathf.Abs(n[axis]) > .95f ? v[b] / size[b] : v[axis] / size[axis];
                float t = Mathf.Abs(n[axis]) > .95f ? v[c] / size[c] : v[across] / size[across];
                g.uv[i] = FurnishingUV(start + length * (.5f + u), row + t * 224);
            }
        }

        // Map the actual top face, never a second coplanar sheet. Leave bindings and bevels solid.
        private static void KitPrint(KitXf x, Vector3 size, Color32 edge, Rect pixels, float bevel = 0f)
        {
            if (mDry) return;
            Geo g = x.m.g;
            int first = g.v.Count;
            KitBoxC(x, Vector3.zero, size, edge, bevel);
            if (!miniRaidLook) return;
            Vector3 up = x.q * Vector3.up;
            for (int i = first; i < g.v.Count; i++)
            {
                if (Vector3.Dot(g.n[i], up) < .999f) continue;
                Vector3 v = x.Inv(g.v[i]);
                g.c[i] = C(255, 255, 255, 9);
                g.uv[i] = FurnishingUV(pixels.x + pixels.width * (.5f + v.x / (size.x - 2 * bevel)),
                    pixels.y + pixels.height * (.5f - v.z / (size.z - 2 * bevel)));
            }
        }

        private static void KitJoinery(KitXf x, float width, float depth, float top, Color32 wood)
        {
            if (mDry) return;
            float hx = width * .5f - .12f, hz = depth * .5f - .12f;
            float under = top - .078f;
            Color32 dark = Shade(wood, .79f), iron = C(80, 71, 60, 2);
            int boards = Mathf.Max(3, Mathf.RoundToInt(depth / .22f));
            float pitch = depth / boards;
            for (int i = 0; i < boards; i++)
            {
                float z = (i + .5f) * pitch - depth * .5f;
                KitTimber(x, V3(0, top - .039f, z), V3(width, .078f, pitch - .003f),
                    Shade(wood, .95f + .06f * ((i * 2 + 1) % 3)), .006f);
                foreach (float end in new[] { -hx, hx })
                    KitTube(x, V3(end, top - .003f, z), V3(end, top + .002f, z), .012f, .010f, 6, iron, false, true);
            }
            foreach (float end in new[] { -hx, hx })
            {
                foreach (float side in new[] { -hz, hz })
                {
                    KitTimber(x, V3(end, under * .5f, side), V3(.112f, under, .112f), dark, .009f);
                    KitBoxC(x, V3(end, .076f, side), V3(.124f, .048f, .124f), iron, .005f);
                }
                KitTimber(x, V3(end, under - .067f, 0), V3(.085f, .134f, 2 * hz - .11f), wood);
                KitTimber(x, V3(end, .218f, 0), V3(.085f, .092f, 2 * hz - .11f), dark);
            }
            foreach (float side in new[] { -hz, hz })
            {
                KitTimber(x, V3(0, under - .074f, side), V3(hx * 2 - .11f, .148f, .064f), dark);
                KitTimber(x, V3(0, under - .123f, side), V3(hx * 2 - .11f, .026f, .078f), wood, .005f);
            }
            KitTimber(x, V3(0, .218f, 0), V3(width - .06f, .082f, .075f), dark, .006f);
        }

        private static void KitTable(MiniModule m, Vector3 pos, float yaw, float w, float d)
        {
            var x = new KitXf(m, pos, yaw);
            KitJoinery(x, w, d, .82f, Pick(KitPlank));
            KitSolid(x, "Table", new Vector3(-w * .5f, 0f, -d * .5f), new Vector3(w * .5f, .82f, d * .5f));
        }

        private static void KitBench(MiniModule m, Vector3 pos, float yaw, float length = 1.6f)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank), dark = Shade(wood, .82f);
            float hl = length * .5f;
            KitTimber(x, V3(0, .425f, 0), V3(length, .05f, .28f), wood, .008f);
            foreach (float end in new[] { .1f - hl, hl - .1f })
                KitTimber(x, V3(end, .2f, 0), V3(.065f, .4f, .24f), dark, .006f);
            KitTimber(x, V3(0, .17f, 0), V3(length - .12f, .06f, .04f), dark);
            KitSolid(x, "Bench", new Vector3(-hl, 0f, -0.15f), new Vector3(hl, 0.45f, 0.15f));
        }

        private static void KitStool(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank);
            int first = m.g.v.Count;
            KitTube(x, V3(0, .42f, 0), V3(0, .46f, 0), .16f, .16f, 8, wood, true, true);
            if (miniRaidLook)
                for (int i = first; i < m.g.v.Count; i++)
                {
                    if (Mathf.Abs(m.g.n[i].y) < .95f) continue;
                    Vector3 v = x.Inv(m.g.v[i]);
                    m.g.c[i] = C(191, 176, 147, 3);
                    m.g.uv[i] = RelicUV(384 + 1490 * v.x, 769 - 1480 * v.z);
                }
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
            KitGlaze(m.g, ring, ys, x.P(0, .3f, 0), clay, broken);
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
            if (mDry) return;
            // Small carved cranium. Keep the texture seam at the back and the jaw on the table.
            const int n = 10;
            float[] heights = { 0, .029f, .059f, .098f, .132f, .151f };
            float[] half = { .034f, .044f, .058f, .07f, .061f, .032f };
            float[] depth = { .038f, .04f, .062f, .078f, .069f, .038f };
            float[] forward = { .036f, .038f, .014f, -.004f, -.009f, -.012f };
            Vector3 P(int j, int i)
            {
                float a = ((i % n) * 2f / n - 1f) * Mathf.PI;
                return x.P(Mathf.Sin(a) * half[j], heights[j], forward[j] + Mathf.Cos(a) * depth[j]);
            }
            int top = heights.Length - 1;
            for (int j = 0; j < top; j++)
            {
                float y = 1012 - 234 * heights[j + 1] / .151f;
                float h = 234 * (heights[j + 1] - heights[j]) / .151f;
                for (int i = 0; i < n; i++)
                {
                    Vector3 a = P(j, i), b = P(j, i + 1);
                    Vector3 facing = (a + b) * .5f - x.P(0, heights[j], forward[j]);
                    RelicQuad(m.g, a, b, P(j + 1, i + 1), P(j + 1, i), facing, bone,
                        new Rect(904 + 112f * i / n, y, 112f / n, h), Shade(bone, 1.18f));
                    if (j == top - 1)
                        m.g.Tri(P(top, i), P(top, i + 1), x.P(0, .156f, -.012f), Vector3.up, KitKind(bone, 1));
                    if (j == 0)
                        m.g.Tri(a, b, x.P(0, 0, .036f), Vector3.down, KitKind(Shade(bone, .68f), 1));
                }
            }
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
                Color32 binding = KitKind(Pick(KitLeatherPal), 1);
                KitBoxC(b, V3(0, .002f, 0), V3(w, .004f, d), binding);
                KitBoxC(b, V3(0, t * .5f, .002f), V3(w - .009f, t - .008f, d - .012f), KitParchment);
                KitBoxC(b, V3(0, t * .5f, -.5f * d + .004f), V3(w, t - .008f, .008f), binding);
                KitPrint(b.Child(V3(0, t - .002f, 0), Quaternion.identity), V3(w, .004f, d),
                    binding, new Rect(1550, 526, 484, 484));
                y += t;
            }
        }

        private static void KitScroll(MiniModule m, Vector3 pos, float yaw)
        {
            var x = new KitXf(m, pos, yaw);
            Color32 wood = Pick(KitPlank);
            const int sides = 8;
            Vector3 P(float end, int j)
            {
                float a = (j % sides + .5f) * Mathf.PI * 2f / sides;
                return x.P(end, .036f + Mathf.Cos(a) * .029f, Mathf.Sin(a) * .029f);
            }
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = P(-.17f, i), b = P(.17f, i), c = P(.17f, i + 1), d = P(-.17f, i + 1);
                Vector3 f = (a + c) * .5f - x.P(0, .036f, 0);
                RelicQuad(m.g, a, b, c, d, f, KitParchment, new Rect(1543, 263 + 30 * i, 498, 30), C(255, 242, 214));
            }
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 End(float u) => V3(s * u, .036f, 0);
                KitTube(x, End(.17f), End(.179f), .037f, .037f, sides, C(188, 132, 66, 2), true, false);
                KitTube(x, End(.179f), End(.19f), .037f, .026f, sides, wood, false, true);
            }
            KitTube(x, V3(-.018f, .036f, 0), V3(.018f, .036f, 0), .032f, .032f, sides, C(122, 40, 35, 1), false, false);
            KitTube(x, V3(0, .064f, 0), V3(0, .074f, 0), .025f, .022f, 9, C(155, 44, 37, 1), false, true);
            KitTube(x, V3(0, .074f, 0), V3(0, .076f, 0), .012f, .009f, 6, C(195, 126, 62, 2), false, true);
        }

        private static void KitBanner(MiniModule m, Vector3 pos, float intoWallYaw, float w, float h, Color32 col)
        {
            var x = new KitXf(m, pos, intoWallYaw);
            Geo g = m.g;
            Color32 cloth = KitKind(col, miniRaidLook ? 3 : 5);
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
            // Share the two ends of each fold. One continuous weave even at the ragged hem.
            float z = -.04f, tip = z;
            for (int i = 0; i < n; i++)
            {
                float xl = -w * .5f + i * sw, xr = xl + sw;
                float zNext = -.041f - .011f * Mathf.Sin((i + 1) * 1.7f);
                float tipNext = zNext - R(.005f, .03f);
                Vector3 left = x.P(xl, bot[i], tip), right = x.P(xr, bot[i + 1], tipNext);
                g.Quad(x.P(xl, -.012f, z), x.P(xr, -.012f, zNext), right, left, outDir, cloth);
                if (R(0f, 1f) > .45f)
                    g.Tri(Vector3.Lerp(left, right, .2f), Vector3.Lerp(left, right, .8f),
                        x.P((xl + xr) * .5f, Mathf.Min(bot[i], bot[i + 1]) - h * R(.05f, .14f), (tip + tipNext) * .5f),
                        outDir, cloth);
                z = zNext;
                tip = tipNext;
            }
            if (!miniRaidLook) { KitUvRange(g, s0, g.v.Count, new Vector2(.18f, .5f)); return; }
            for (int i = s0; i < g.v.Count; i++)
            {
                Vector3 v = x.Inv(g.v[i]);
                g.uv[i] = RelicUV(1920 + 240 * v.x / w, 520 - 434 * v.y / h);
            }
        }

        private static void KitRug(MiniModule m, Vector3 pos, float yaw, float w, float d)
        {
            if (mDry) return;
            if (w > d) { (w, d) = (d, w); yaw += 90f; }
            var x = new KitXf(m, pos + Vector3.up * .045f, yaw);
            Rect pattern = d > w * 1.6f ? new Rect(1035, 11, 490, 1002) : new Rect(11, 11, 1002, 1002);
            KitPrint(x, V3(w, .038f, d), C(100, 34, 31, 1), pattern, .006f);
            // Bound ends with small irregular groups of wool, inside the original footprint.
            int threads = Mathf.RoundToInt(w / .049f);
            for (int i = 0; i < threads; i++)
            {
                float u = w * ((i + .5f) / threads - .5f);
                float len = .029f + .004f * (i * 13 % 5);
                foreach (float sign in new[] { -1f, 1f })
                    KitBoxC(x, V3(u, .018f, sign * (d * .5f - len * .5f)), V3(.033f, .009f, len),
                        i % 3 == 0 ? C(148, 99, 55, 1) : C(192, 152, 96, 1));
            }
        }

        private static void KitSack(MiniModule m, Vector3 pos, float yaw = 0f)
        {
            var x = new KitXf(m, pos, Quaternion.Euler(R(-5f, 5f), yaw, R(-5f, 5f)));
            Color32 c = Pick(KitBurlapPal);
            // Coarse fabric, gathered neck and twisted cord. Two repeats around the body.
            const int n = 10;
            float[] ys = { 0, .11f, .31f, .425f, .46f, .495f, .56f };
            float[] rs = { .167f, .212f, .204f, .134f, .061f, .058f, .11f };
            Vector3 P(int k, int i)
            {
                float a = (i % n) * Mathf.PI * 2f / n;
                float r = rs[k] * (1f + ((i & 1) == 0 ? 1f : -1f) * (k > 4 ? .19f : .042f));
                float lift = k == 6 ? .023f * Mathf.Cos(3 * a) : 0f;
                return x.P(r * Mathf.Sin(a), ys[k] + lift, r * .88f * Mathf.Cos(a));
            }
            int last = ys.Length - 1;
            for (int k = 0; k < last; k++)
            {
                float y = 756 - 420 * ys[k + 1];
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = P(k, i), r = P(k, i + 1);
                    Vector3 normal = (p + r) * .5f - x.P(0, ys[k], 0);
                    RelicQuad(m.g, p, r, P(k + 1, i + 1), P(k + 1, i), normal, c,
                        new Rect(905 + i % 5 * 22, y, 22, (ys[k + 1] - ys[k]) * 420), Shade(c, 1.38f));
                    if (k == 0) m.g.Tri(p, r, x.P(0, 0, 0), Vector3.down, c);
                    if (k == last - 1)
                        m.g.Tri(P(last, i), P(last, i + 1), x.P(0, .49f, 0), Vector3.up, KitKind(Shade(c, .4f), 1));
                }
            }
            KitTube(x, V3(0, .454f, 0), V3(0, .471f, 0), .078f, .071f, 9, KitRope, false, false);
            KitTube(x, V3(0, .471f, 0), V3(0, .486f, 0), .071f, .066f, 9, Shade(KitRope, .78f), false, false);
            KitLimb(x, V3(0, .472f, .06f), V3(.065f, .369f, .157f), .012f, .009f, KitRope);
            KitLimb(x, V3(0, .472f, .06f), V3(-.03f, .39f, .154f), .01f, .008f, KitRope);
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
            // Recessed face, pointed cowl, overlapping mantle and carved radial folds.
            KitTube(x,V3(0,1.67f,.02f),V3(0,1.88f,.074f),.156f,.115f,8,st);
            KitTube(x,V3(0,1.88f,.074f),V3(0,2.01f,-.046f),.115f,.028f,8,st);
            KitTube(x,V3(0,1.72f,.135f),V3(0,1.86f,.155f),.069f,.082f,7,Shade(st,.32f));
            for(int j=-3;j<=3;j++)
            {
                Vector3 v=Quaternion.Euler(0,25*j,0)*Vector3.forward;
                KitTube(x,v*.323f+Vector3.up*.407f,v*.185f+Vector3.up*1.29f,.043f,.022f,5,Shade(st,.83f));
            }
            foreach(float s in new[]{-1f,1f})
            {
                KitTube(x,V3(.14f*s,1.61f,0),V3(.286f*s,1.45f,-.03f),.151f,.112f,7,st);
                KitTube(x,V3(.286f*s,1.45f,-.03f),V3(.27f*s,1.04f,-.17f),.112f,.035f,7,st);
                KitTube(x,V3(.246f*s,1.61f,.07f),V3(0,1.31f,.205f),.041f,.024f,5,Shade(st,1.17f));
            }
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
            // Wrap the cloth over the two ends of the stone slab, with a continuous border.
            Color32 textile = miniRaidLook ? C(217, 207, 190, 3) : C(255, 255, 255, 5);
            KitBox(x, V3(-1.032f, .981f, -.3f), V3(1.032f, .987f, .3f), textile);
            foreach (float s in new[] { -1f, 1f })
                KitBoxC(x, V3(s * 1.028f, .7655f, 0), V3(.008f, .431f, .6f), textile);
            for (int i = s0; i < g.v.Count; i++)
            {
                Vector3 v = x.Inv(g.v[i]);
                float along = v.x + Mathf.Sign(v.x) * Mathf.Max(0, .981f - v.y);
                g.uv[i] = miniRaidLook ? RelicUV(1408 + along * 256, 768 - v.z * 790) : new Vector2(.2f, .5f);
            }
            KitSolid(x, "Altar", new Vector3(-1.1f, 0f, -0.6f), new Vector3(1.1f, 1.0f, 0.6f));
        }
    }
}
