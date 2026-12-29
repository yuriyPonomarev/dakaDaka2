using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    // ===================================================================================================================
    // Mini-map DETAIL KIT: surface wear (cracks, moss, stains, roots, debris ...) and small story vignettes. Code-built
    // from the Geo primitives, vertex colours, flat shading, no transparency (everything is geometry), metres, module-LOCAL
    // positions like MiniMapKit. Names are prefixed Det. Reuses MiniMapKit (KitXf, KitBox, KitTube, KitCrate ...).
    //
    // WALL CONVENTION (all wall-attached functions): p = point ON the wall face at the BOTTOM CENTRE of the area (p.y = the
    // lowest edge: the floor for a full wall, otherwise the sill); n = the INWARD normal of the wall (unit, horizontal,
    // pointing into the room, e.g. (0,0,-1) for a wall on the +Z side); w = width along the wall (centred on p), h = height
    // above p.y. Layers sit off the wall (the dressed ashlar tiles rise up to 0.04): salt 0.047, moss 0.05, holes 0.045-0.075,
    // cracks 0.055, inset plaques seated in the wall, face 0.114. FLOOR CONVENTION: p.y = nominal floor level; slabs rise to ~0.07, so flat
    // floor layers are lifted: moss 0.08 (spec said 0.05: it would be buried), puddle 0.09, debris 0.06-0.09.
    //
    // SURFACE WEAR (visual only; triangle cost is approximate):
    //   DetWallCracks(m, p, n, w, h, count)           jagged branching dark crack slivers, ~35 tris per crack
    //   DetMissingBricks(m, p, n, w, h, count)        dark recesses (24 tris) + fallen block (44) + chips (36) at the foot (p.y = floor)
    //   DetMossWall(m, p, n, w, h)                    low moss plates, denser near the foot, ~10 tris per patch, ~2 per m2... up to 90
    //   DetMossFloor(m, p, radius)                    moss plates in a disc, 30-100 tris
    //   DetSaltStain(m, p, n, w, h)                   pale streaks running down the wall + tide band, ~60-120 tris
    //   DetRoots(m, ceilingPoint, length, count)      roots hanging from a ceiling crack; root 0 (and every 3rd) reaches
    //                                                 `length` (pass ceiling.y - floorY to reach the floor), the rest are
    //                                                 35-100 % of it; ~50-90 tris per root + a dirt lump
    //   DetStalactites(m, ceilingPoint, radius, count) dripstone cones under a vault, ~24 tris each
    //   DetPuddle(m, p, w, d)                         dark water puddle (Water, kind 2), centre p, ~30 tris
    //   DetFloorDebris(m, min, max, density)          mixed small scatter on a floor rectangle at min.y; density = items per m2
    //                                                 (cap 160 items), 2-12 tris each
    //   DetWallBaseDebris(m, p, n, length)            dust heaps + stones along a wall foot (p.y = floor, centred), ~60 tris/m
    //   DetWebStrands(m, cornerPoint, nA, nB, size)   corner cobweb of 13 thin strands (156 tris); nA, nB = the INWARD normals of
    //                                                 the two meeting surfaces (wall+wall, or wall+ceiling with nB = down)
    //   DetCarvedRunes(m, p, n, w, h)                 mitred bronze frame and inscribed panel, 176 tris
    //   DetFrieze(m, p, n, length, y, rope=false)     cornice with dentils (~60 tris/m) or rope moulding (rope=true, ~85/m), centred
    //                                                 on p, at ABSOLUTE local height y (p.y ignored), +132 tris fixed
    //   DetIronGrate(m, p, w, d)                      floor drain grate, p = centre at floor level, axis aligned, bars along Z,
    //                                                 ~100-170 tris, no collider (top 0.115 above floor)
    //   DetWallShackles(m, p, n)                      two wall rings 0.9 m apart centred on p (p.y = ring height, e.g. 1.9),
    //                                                 chains and cuffs hanging to p.y - 0.55; ~270 tris
    //   DetEmptySconce(m, p, n)                       unlit iron bracket + burnt torch stub, p = mount point on the wall; ~100 tris
    // VIGNETTES (yaw in degrees; frame +Z = the front; p = floor level; each <= 1500 tris, all include their colliders):
    //   DetDeadAdventurer(m, p, yaw, withTorch)       sits at p FACING yaw; the WALL must be 0.4 m BEHIND p (opposite to the
    //                                                 facing direction). Legs reach 1.1 m ahead. Pack at +0.5 m to its right.
    //                                                 Footprint ~1.3 x 1.8 m, collider on torso and pack only (~850 tris)
    //   DetDeadCamp(m, p, yaw)                        p = fire centre, ~4 x 4 m free area (crate seat at -1.05 m, bedroll at
    //                                                 +1.55 m, sack at -1.05 m): ~900 tris. Crate, sack, urn have colliders.
    //   DetBarricade(m, p, yaw, width)                p = centre of the line, spans local X; attackers come from +Z (stakes and
    //                                                 table legs point +Z). width > 1.5: a 1.2 m gap is left at the +X END of
    //                                                 the span. Colliders per segment. ~120 tris per metre (max 10 segments).
    //   DetOfferingShrine(m, p, yaw, boxMin, boxMax)  p = floor point at the wall foot (wall behind, room towards +Z), 1.25 m
    //                                                 wide, 0.55 m deep, 1.65 m high; ONE lamp (KitCandles, influence box
    //                                                 boxMin..boxMax) ~850 tris, collider on the base
    //   DetCollapsedShelf(m, p, yaw)                  p = floor point, shelf lies on its face, back panel up, top end at +1.7 m;
    //                                                 spilled jars/scrolls/bones to +2.5 m; 1.8 m wide; 3 colliders (~900 tris)
    //   DetRatNest(m, p)                              straw/cloth heap 0.8 m across with tiny bones (~260 tris), no collider
    // ===================================================================================================================
    public static partial class CryptDemoBuilder
    {
        private static readonly Color32 DetCrack = C(9, 9, 8);
        private static readonly Color32 DetHole = C(7, 7, 7);
        private static readonly Color32 DetVoid = C(5, 5, 6);
        private static readonly Color32 DetDust = C(104, 98, 84);
        private static readonly Color32 DetAsh = C(54, 52, 50);
        private static readonly Color32 DetGold = C(214, 176, 64, 2);
        private static readonly Color32 DetStraw = C(168, 146, 84);
        private static readonly Color32 DetWebCol = C(180, 180, 172);
        private static readonly Color32 DetCharred = C(26, 22, 20, 1);
        private static readonly Color32 DetWax = C(206, 192, 156);
        private static readonly Color32[] DetClothPal = { C(88, 76, 60), C(70, 66, 54), C(96, 84, 64), C(58, 56, 50), C(80, 72, 84), C(100, 90, 70) };
        private static readonly Color32[] DetCalcite = { C(158, 152, 136), C(148, 142, 126), C(166, 160, 144) };

        // ------------------------------------------------------------------ helpers

        private static KitXf DetFrame(MiniModule m, Vector3 p, Vector3 n)
        {
            n.y = 0f;
            if (n.sqrMagnitude < 1e-6f) n = Vector3.back;
            return new KitXf(m, p, Quaternion.LookRotation(n.normalized, Vector3.up));
        }

        private static Vector3 DetU(KitXf f) { return f.q * Vector3.right; }
        private static Vector3 DetN(KitXf f) { return f.q * Vector3.forward; }

        /// <summary>Fan polygon in a plane (o, U, V, N all module-LOCAL), lifted along N, centre bumped for a faceted pillow.</summary>
        private static void DetPoly(MiniModule m, Vector3 o, Vector3 U, Vector3 V, Vector3 N, Vector2[] pts, float lift, float bump, Color32 col)
        {
            int n = pts.Length;
            if (n < 3) return;
            Vector2 c2 = Vector2.zero;
            for (int i = 0; i < n; i++) c2 += pts[i] / n;
            Vector3 centre = m.W(o + U * c2.x + V * c2.y + N * (lift + bump));
            var ring = new Vector3[n];
            for (int i = 0; i < n; i++) ring[i] = m.W(o + U * pts[i].x + V * pts[i].y + N * lift);
            for (int i = 0; i < n; i++) m.g.Tri(centre, ring[i], ring[(i + 1) % n], N, (i & 1) == 0 ? col : Shade(col, 0.93f));
        }

        private static void DetWallPoly(KitXf f, Vector2[] pts, float d, float bump, Color32 col)
        {
            DetPoly(f.m, f.o, DetU(f), Vector3.up, DetN(f), pts, d, bump, col);
        }

        private static void DetFloorPoly(MiniModule m, Vector3 o, Vector2[] pts, float lift, float bump, Color32 col)
        {
            DetPoly(m, o, Vector3.right, Vector3.forward, Vector3.up, pts, lift, bump, col);
        }

        /// <summary>Flat strip between two module-local points (widths wa, wb), facing N.</summary>
        private static void DetStripL(MiniModule m, Vector3 a, Vector3 b, float wa, float wb, Vector3 N, Color32 col)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-8f) return;
            Vector3 s = Vector3.Cross(N, d);
            if (s.sqrMagnitude < 1e-10f) return;
            s.Normalize();
            m.g.Quad(m.W(a - s * wa * 0.5f), m.W(a + s * wa * 0.5f), m.W(b + s * wb * 0.5f), m.W(b - s * wb * 0.5f), N, col);
        }

        private static void DetWallStrip(KitXf f, Vector2 a, Vector2 b, float wa, float wb, float d, Color32 col)
        {
            DetStripL(f.m, f.L(a.x, a.y, d), f.L(b.x, b.y, d), wa, wb, DetN(f), col);
        }

        private static Vector2[] DetBlob(Vector2 c, float rx, float ry, int n, float jit)
        {
            var r = new Vector2[n];
            float off = R(0f, 6.28f);
            for (int i = 0; i < n; i++)
            {
                float a = off + i * Mathf.PI * 2f / n + R(-0.12f, 0.12f);
                float k = 1f + R(-jit, jit);
                r[i] = c + new Vector2(Mathf.Cos(a) * rx * k, Mathf.Sin(a) * ry * k);
            }
            return r;
        }

        private static void DetClampWall(Vector2[] pts, float w, float h)
        {
            for (int i = 0; i < pts.Length; i++)
                pts[i] = new Vector2(Mathf.Clamp(pts[i].x, -w * 0.5f, w * 0.5f), Mathf.Clamp(pts[i].y, 0.01f, h));
        }

        private static Color32 DetCloth() { return Shade(Pick(DetClothPal), R(0.85f, 1.05f)); }

        private static void DetLimb(MiniModule m, Vector3 a, Vector3 b, float ra, float rb, Color32 col)
        {
            Limb(m.g, m.W(a), m.W(b), ra, rb, col, 0f);
        }

        private static void DetCoin(MiniModule m, Vector3 pos)
        {
            Disc(m.g, m.W(pos), Vector3.right, Vector3.forward, R(0.011f, 0.015f), 6, Vector3.up, Shade(DetGold, R(0.85f, 1.1f)));
        }

        // ------------------------------------------------------------------ surface wear

        private static void DetWallCracks(MiniModule m, Vector3 p, Vector3 n, float w, float h, int count)
        {
            KitXf f = DetFrame(m, p, n);
            for (int c = 0; c < count; c++)
            {
                Vector2 start = new Vector2(R(-w * 0.4f, w * 0.4f), R(h * 0.5f, h * 0.97f));
                float ang = -Mathf.PI * 0.5f + R(-0.6f, 0.6f);
                DetCrackRun(f, w, h, start, ang, rng.Next(5, 9), R(0.026f, 0.04f), true);
            }
        }

        private static void DetCrackRun(KitXf f, float w, float h, Vector2 pos, float ang, int steps, float width, bool branch)
        {
            for (int i = 0; i < steps; i++)
            {
                float step = R(0.14f, 0.3f);
                ang += R(-0.55f, 0.55f);
                Vector2 next = pos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * step;
                if (next.x < -w * 0.5f || next.x > w * 0.5f || next.y < 0.02f || next.y > h) return;
                float k0 = 1f - 0.7f * i / steps, k1 = 1f - 0.7f * (i + 1) / steps;
                DetWallStrip(f, pos, next, width * k0, width * k1, 0.055f, DetCrack);
                if (branch && i > 0 && R(0f, 1f) < 0.32f)
                    DetCrackRun(f, w, h, pos, ang + (R(0f, 1f) < 0.5f ? 1f : -1f) * R(0.6f, 1.1f), rng.Next(2, 4), width * 0.6f, false);
                pos = next;
            }
        }

        private static void DetMissingBricks(MiniModule m, Vector3 p, Vector3 n, float w, float h, int count)
        {
            KitXf f = DetFrame(m, p, n);
            for (int i = 0; i < count; i++)
            {
                float bw = R(0.35f, 0.7f), bh = R(0.22f, 0.4f);
                float u = R(-w * 0.5f + bw * 0.6f, w * 0.5f - bw * 0.6f);
                float v = R(Mathf.Min(0.35f, h * 0.3f), Mathf.Max(0.5f, h - 0.4f));
                KitBox(f, new Vector3(u - bw * 0.5f, v, 0.045f), new Vector3(u + bw * 0.5f, v + bh, 0.075f), DetHole, 0f);
                // lower sill: the block below the hole shows its top edge
                KitBox(f, new Vector3(u - bw * 0.5f, v - 0.025f, 0.045f), new Vector3(u + bw * 0.5f, v, 0.1f), Shade(Pick(Ashlar), 1.05f), 0f);
                if (R(0f, 1f) < 0.7f)
                {
                    Vector3 c = f.L(u + R(-0.25f, 0.25f), 0.07f + bh * 0.5f, R(0.3f, 0.7f));
                    c.y = p.y + 0.08f + bh * 0.5f;
                    Block(m.g, m.W(c), new Vector3(bw * 0.95f, bh, R(0.3f, 0.45f)), Tumble(16f), Shade(Pick(Ashlar), R(0.8f, 1f)), 0.02f);
                }
                Vector3 lo = m.W(f.L(u - 0.45f, 0f, 0.15f)), hi = m.W(f.L(u + 0.45f, 0f, 0.7f));
                Chips(m.g, new Vector3(Mathf.Min(lo.x, hi.x), p.y + m.c.y + 0.05f, Mathf.Min(lo.z, hi.z)),
                    new Vector3(Mathf.Max(lo.x, hi.x), p.y + m.c.y + 0.05f, Mathf.Max(lo.z, hi.z)), 3, Ashlar);
            }
        }

        private static void DetMossWall(MiniModule m, Vector3 p, Vector3 n, float w, float h)
        {
            KitXf f = DetFrame(m, p, n);
            int patches = Mathf.Clamp(Mathf.RoundToInt(w * h * 0.5f), 2, 9);
            for (int i = 0; i < patches; i++)
            {
                float r = R(0.18f, 0.5f);
                float u = R(-w * 0.5f + r * 0.5f, w * 0.5f - r * 0.5f);
                float v = h * Mathf.Pow(R(0f, 1f), 1.8f);
                Vector2[] pts = DetBlob(new Vector2(u, v), r * R(0.8f, 1.4f), r * R(0.6f, 1.1f), 7, 0.3f);
                DetClampWall(pts, w, h);
                Color32 col = Shade(Pick(Moss), R(0.85f, 1.1f));
                DetWallPoly(f, pts, 0.05f, 0.015f, col);
                if (R(0f, 1f) < 0.5f)
                {
                    Vector2[] lump = DetBlob(new Vector2(u + R(-0.08f, 0.08f), v + R(-0.05f, 0.05f)), r * 0.45f, r * 0.35f, 6, 0.25f);
                    DetClampWall(lump, w, h);
                    DetWallPoly(f, lump, 0.062f, 0.012f, Shade(col, 1.15f));
                }
            }
        }

        private static void DetMossFloor(MiniModule m, Vector3 p, float radius)
        {
            int patches = Mathf.Clamp(3 + Mathf.RoundToInt(radius * 3f), 3, 10);
            for (int i = 0; i < patches; i++)
            {
                float a = R(0f, Mathf.PI * 2f), rr = radius * 0.7f * Mathf.Sqrt(R(0f, 1f));
                float s = R(0.2f, 0.45f) * Mathf.Clamp(radius, 0.5f, 1.6f);
                Vector2[] pts = DetBlob(new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr), s * R(0.9f, 1.4f), s * R(0.6f, 1f), 7, 0.3f);
                Color32 col = Shade(Pick(Moss), R(0.85f, 1.1f));
                DetFloorPoly(m, p, pts, 0.08f, 0.012f, col);
                if (R(0f, 1f) < 0.4f)
                    DetFloorPoly(m, p, DetBlob(new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr), s * 0.4f, s * 0.3f, 6, 0.2f), 0.092f, 0.01f, Shade(col, 1.15f));
            }
        }

        private static void DetSaltStain(MiniModule m, Vector3 p, Vector3 n, float w, float h)
        {
            KitXf f = DetFrame(m, p, n);
            int streaks = Mathf.Clamp(Mathf.RoundToInt(w * 1.6f), 2, 7);
            float bandY = R(h * 0.15f, h * 0.45f);
            for (int i = 0; i < streaks; i++)
            {
                float u0 = R(-w * 0.45f, w * 0.45f);
                float yTop = R(h * 0.7f, h), yBot = R(0.0f, h * 0.35f);
                float wd = R(0.05f, 0.14f);
                const int k = 5;
                var pts = new Vector2[k * 2];
                float cx = u0;
                for (int j = 0; j < k; j++)
                {
                    float t = j / (float)(k - 1);
                    float y = Mathf.Lerp(yTop, yBot, t);
                    cx += R(-0.03f, 0.03f);
                    float half = wd * Mathf.Lerp(0.45f, 1f, t) * R(0.8f, 1.2f);
                    pts[j] = new Vector2(cx - half, y);
                    pts[k * 2 - 1 - j] = new Vector2(cx + half, y);
                }
                DetClampWall(pts, w, h);
                Color32 col = Shade(Pick(Grim), R(0.82f, 0.95f));
                DetWallPoly(f, pts, 0.047f, 0.004f, col);
                // tide crust where the water ends
                DetWallPoly(f, DetBlob(new Vector2(cx, yBot), wd * 2.2f, 0.09f, 7, 0.25f), 0.047f, 0.006f, Shade(col, 1.08f));
            }
            // one faint horizontal tide band
            DetWallStrip(f, new Vector2(-w * 0.45f, bandY), new Vector2(w * 0.45f, bandY + R(-0.06f, 0.06f)), 0.06f, 0.05f, 0.046f, Shade(Pick(Grim), 0.78f));
        }

        private static void DetRoots(MiniModule m, Vector3 ceilingPoint, float length, int count)
        {
            Geo g = m.g;
            Block(g, m.W(ceilingPoint + new Vector3(0f, -0.04f, 0f)), new Vector3(R(0.3f, 0.5f), 0.1f, R(0.3f, 0.5f)), Tumble(8f), C(54, 40, 30), 0f);
            for (int i = 0; i < count; i++)
            {
                Vector3 a = ceilingPoint + new Vector3(R(-0.3f, 0.3f), -0.06f, R(-0.3f, 0.3f));
                float len = (i % 3 == 0) ? length : length * R(0.35f, 0.9f);
                int segs = Mathf.Clamp(Mathf.CeilToInt(len / 0.7f), 3, 7);
                float r0 = R(0.03f, 0.055f);
                Color32 col = Shade(Oak, R(0.4f, 0.6f));
                Vector3 off = Vector3.zero, prev = a;
                for (int s = 1; s <= segs; s++)
                {
                    float t = s / (float)segs;
                    off += new Vector3(R(-0.12f, 0.12f), 0f, R(-0.12f, 0.12f));
                    Vector3 next = a + off + Vector3.down * (len * t);
                    float ra = Mathf.Lerp(r0, r0 * 0.15f, (s - 1) / (float)segs), rb = Mathf.Lerp(r0, r0 * 0.15f, t);
                    DetLimb(m, prev, next, ra, rb, col);
                    if (s == 2 && R(0f, 1f) < 0.7f)
                        DetLimb(m, next, next + new Vector3(R(-0.3f, 0.3f), -R(0.15f, 0.3f), R(-0.3f, 0.3f)), 0.012f, 0.005f, Shade(col, 0.9f));
                    prev = next;
                }
            }
        }

        private static void DetStalactites(MiniModule m, Vector3 ceilingPoint, float radius, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float a = R(0f, Mathf.PI * 2f), rr = radius * Mathf.Sqrt(R(0f, 1f));
                Vector3 top = ceilingPoint + new Vector3(Mathf.Cos(a) * rr, -0.005f, Mathf.Sin(a) * rr);
                float len = R(0.15f, 0.7f), rb = R(0.05f, 0.11f);
                Color32 col = Shade(Pick(DetCalcite), R(0.85f, 1.05f));
                KitTubeW(m.g, m.W(top), m.W(top + Vector3.down * 0.07f), rb * 1.3f, rb, 6, Shade(col, 0.95f), false, false, Vector3.up);
                KitTubeW(m.g, m.W(top + Vector3.down * 0.07f), m.W(top + Vector3.down * len), rb, 0.005f, 6, col, false, false, Vector3.up);
            }
        }

        private static void DetPuddle(MiniModule m, Vector3 p, float w, float d)
        {
            Vector2[] rim = DetBlob(Vector2.zero, w * 0.55f, d * 0.55f, 10, 0.22f);
            DetFloorPoly(m, p, rim, 0.086f, 0f, C(40, 40, 38));
            Vector2[] body = new Vector2[rim.Length];
            for (int i = 0; i < rim.Length; i++) body[i] = rim[i] * 0.88f;
            DetFloorPoly(m, p, body, 0.09f, 0f, Shade(Water, 0.8f));
            Vector2[] deep = new Vector2[rim.Length];
            for (int i = 0; i < rim.Length; i++) deep[i] = rim[i] * 0.5f;
            DetFloorPoly(m, p, deep, 0.093f, 0f, Shade(Water, 0.55f));
        }

        private static void DetFloorDebris(MiniModule m, Vector3 min, Vector3 max, float density)
        {
            Geo g = m.g;
            float area = Mathf.Abs((max.x - min.x) * (max.z - min.z));
            int count = Mathf.Clamp(Mathf.RoundToInt(area * density), 1, 160);
            for (int i = 0; i < count; i++)
            {
                float k = R(0f, 1f);
                Vector3 l = new Vector3(R(min.x, max.x), min.y, R(min.z, max.z));
                float ya = R(0f, Mathf.PI);
                Vector3 dir = new Vector3(Mathf.Cos(ya), 0f, Mathf.Sin(ya));
                if (k < 0.4f)
                {
                    float s = R(0.05f, 0.14f);
                    Block(g, m.W(l + Vector3.up * (0.06f + s * 0.2f)), new Vector3(s * R(1f, 1.8f), s * 0.5f, s), Tumble(14f), Shade(Pick(Ashlar), R(0.75f, 1f)), 0f);
                }
                else if (k < 0.62f)
                {
                    Vector3 c = l + Vector3.up * 0.075f, e = dir * R(0.05f, 0.14f);
                    Color32 bone = Pick(KitBonePal);
                    DetLimb(m, c - e, c + e, 0.009f, 0.009f, bone);
                }
                else if (k < 0.82f)
                {
                    float s = R(0.08f, 0.2f);
                    Vector3 side = new Vector3(-dir.z, 0f, dir.x);
                    Vector3 c = l + Vector3.up * 0.085f;
                    Vector3 a0 = c - dir * s * 0.5f - side * s * 0.35f, a1 = c + dir * s * 0.5f - side * s * 0.25f;
                    Vector3 a2 = c + dir * s * 0.4f + side * s * 0.4f, a3 = c - dir * s * 0.45f + side * s * 0.3f;
                    g.Quad(m.W(a0), m.W(a1), m.W(a2), m.W(a3), Vector3.up, DetCloth());
                }
                else
                {
                    Vector3 c = l + Vector3.up * 0.065f, e = dir * R(0.05f, 0.14f);
                    DetLimb(m, c - e, c + e + Vector3.up * R(0f, 0.03f), 0.008f, 0.004f, Shade(Oak, R(0.7f, 1f)));
                }
            }
        }

        private static void DetWallBaseDebris(MiniModule m, Vector3 p, Vector3 n, float length)
        {
            KitXf f = DetFrame(m, p, n);
            for (float u = -length * 0.5f + 0.3f; u < length * 0.5f - 0.2f; u += R(0.6f, 1.1f))
            {
                float rx = R(0.2f, 0.45f), rz = R(0.12f, 0.25f);
                Vector2[] pts = DetBlob(Vector2.zero, rx, rz, 8, 0.25f);
                var world = new Vector2[pts.Length];
                Vector3 o = f.L(u, 0f, 0.2f);
                DetPoly(m, o, DetU(f), DetN(f), Vector3.up, pts, 0.082f, 0.1f, Shade(DetDust, R(0.85f, 1.1f)));
                int stones = rng.Next(2, 5);
                for (int s = 0; s < stones; s++)
                {
                    float sz = R(0.08f, 0.2f);
                    Block(m.g, m.W(f.L(u + R(-rx, rx) * 0.7f, 0.075f + sz * 0.3f, R(0.12f, 0.4f))), new Vector3(sz * R(1f, 1.5f), sz * 0.6f, sz), Tumble(20f), Shade(Pick(Ashlar), R(0.75f, 1f)), 0f);
                }
                if (R(0f, 1f) < 0.35f)
                {
                    Vector3 c = f.L(u + R(-0.2f, 0.2f), 0.09f, R(0.15f, 0.45f));
                    Vector3 e = new Vector3(R(-1f, 1f), 0f, R(-1f, 1f)).normalized * 0.1f;
                    DetLimb(m, c - e, c + e, 0.01f, 0.01f, Pick(KitBonePal));
                }
            }
        }

        private static void DetWebStrands(MiniModule m, Vector3 cornerPoint, Vector3 nA, Vector3 nB, float size)
        {
            nA.Normalize();
            nB.Normalize();
            Vector3 c = cornerPoint + (nA + nB) * 0.05f;
            const int radial = 5;
            var dirs = new Vector3[radial];
            var lens = new float[radial];
            for (int i = 0; i < radial; i++)
            {
                float th = i / (float)(radial - 1) * Mathf.PI * 0.5f;
                dirs[i] = (nB * Mathf.Cos(th) + nA * Mathf.Sin(th)).normalized;
                lens[i] = size * R(0.85f, 1f);
                DetLimb(m, c, c + dirs[i] * lens[i] + Vector3.down * (size * 0.05f * Mathf.Sin(2f * th)), 0.006f, 0.003f, DetWebCol);
            }
            float[] rings = { 0.4f, 0.72f };
            foreach (float r in rings)
                for (int i = 0; i < radial - 1; i++)
                {
                    Vector3 a = c + dirs[i] * lens[i] * r + Vector3.down * (0.02f * r);
                    Vector3 b = c + dirs[i + 1] * lens[i + 1] * r + Vector3.down * (0.02f * r);
                    DetLimb(m, a, b, 0.004f, 0.004f, DetWebCol);
                }
        }

        private static void DetCarvedRunes(MiniModule m, Vector3 p, Vector3 n, float w, float h, float fitWidth = 0)
        {
            Color32 stone = Pick(Trim);
            if (miniRaidLook)
            {
                // Consume exactly the former glyph choices, even in a socket probe.
                int columns = Mathf.Clamp(Mathf.FloorToInt((w - .2f) / .2f), 1, 8);
                int lines = Mathf.Clamp(Mathf.FloorToInt((h - .2f) / .3f), 1, 3);
                for (int i = 0; i < columns * lines; i++)
                    if (R(0f, 1f) >= .1f) rng.Next(0, 5);

                var centre = p + Vector3.up * (h * .5f);
                InscribedPanel(DetFrame(m,centre,n), fitWidth > 0 ? fitWidth : w, h, WallLegend(m.id,centre,w,h), stone);
                return;
            }

            // Vertex-only masonry preview has no inscription atlas.
            KitXf f = DetFrame(m, p, n);
            KitBox(f, new Vector3(-w * 0.5f, 0f, 0.05f), new Vector3(w * 0.5f, h, 0.11f), Shade(stone, 0.95f), 0.012f);
            // relief frame
            float b = 0.045f;
            KitBox(f, new Vector3(-w * 0.5f, 0f, 0.1f), new Vector3(w * 0.5f, b, 0.13f), stone, 0f);
            KitBox(f, new Vector3(-w * 0.5f, h - b, 0.1f), new Vector3(w * 0.5f, h, 0.13f), stone, 0f);
            KitBox(f, new Vector3(-w * 0.5f, b, 0.1f), new Vector3(-w * 0.5f + b, h - b, 0.13f), stone, 0f);
            KitBox(f, new Vector3(w * 0.5f - b, b, 0.1f), new Vector3(w * 0.5f, h - b, 0.13f), stone, 0f);
            int cols = Mathf.Clamp(Mathf.FloorToInt((w - 0.2f) / 0.2f), 1, 8), rows = Mathf.Clamp(Mathf.FloorToInt((h - 0.2f) / 0.3f), 1, 3);
            float cw = (w - 0.2f) / cols, ch = (h - 0.2f) / rows;
            const float dz = 0.118f;
            for (int r = 0; r < rows; r++)
            {
                float cy = 0.1f + ch * (r + 0.5f);
                for (int c = 0; c < cols; c++)
                {
                    if (R(0f, 1f) < 0.1f) continue;
                    float cx = -w * 0.5f + 0.1f + cw * (c + 0.5f);
                    float hw = Mathf.Min(0.05f, cw * 0.28f), hh = Mathf.Min(0.1f, ch * 0.3f);
                    switch (rng.Next(0, 5))
                    {
                        case 0:
                            DetWallStrip(f, new Vector2(cx, cy - hh), new Vector2(cx, cy + hh), 0.014f, 0.014f, dz, DetCrack);
                            break;
                        case 1:
                            DetWallStrip(f, new Vector2(cx, cy - hh), new Vector2(cx, cy + hh), 0.014f, 0.014f, dz, DetCrack);
                            DetWallStrip(f, new Vector2(cx - hw, cy + hh), new Vector2(cx + hw, cy + hh), 0.014f, 0.014f, dz, DetCrack);
                            break;
                        case 2:
                            DetWallStrip(f, new Vector2(cx - hw, cy + hh), new Vector2(cx, cy - hh), 0.014f, 0.014f, dz, DetCrack);
                            DetWallStrip(f, new Vector2(cx + hw, cy + hh), new Vector2(cx, cy - hh), 0.014f, 0.014f, dz, DetCrack);
                            break;
                        case 3:
                            DetWallStrip(f, new Vector2(cx, cy - hh), new Vector2(cx, cy + hh), 0.014f, 0.014f, dz, DetCrack);
                            DetWallStrip(f, new Vector2(cx - hw, cy), new Vector2(cx + hw, cy), 0.014f, 0.014f, dz, DetCrack);
                            break;
                        default:
                            DetWallStrip(f, new Vector2(cx - hw, cy - hh), new Vector2(cx + hw, cy + hh), 0.014f, 0.014f, dz, DetCrack);
                            DetWallStrip(f, new Vector2(cx - hw, cy - hh * 0.2f), new Vector2(cx + hw * 0.2f, cy - hh * 0.2f), 0.012f, 0.012f, dz, DetCrack);
                            break;
                    }
                }
                if (r < rows - 1)
                    DetWallStrip(f, new Vector2(-w * 0.5f + 0.09f, 0.1f + ch * (r + 1)), new Vector2(w * 0.5f - 0.09f, 0.1f + ch * (r + 1)), 0.01f, 0.01f, dz, DetCrack);
            }
        }

        private static void DetFrieze(MiniModule m, Vector3 p, Vector3 n, float length, float y, bool rope = false)
        {
            KitXf f = DetFrame(m, new Vector3(p.x, y, p.z), n);
            float h = length * 0.5f;
            Color32 trim = Pick(Trim);
            KitBox(f, new Vector3(-h, -0.08f, 0f), new Vector3(h, 0f, 0.1f), Shade(trim, 0.95f), 0.01f);
            KitBox(f, new Vector3(-h, 0.09f, 0f), new Vector3(h, 0.15f, 0.17f), trim, 0.01f);
            KitBox(f, new Vector3(-h, 0.15f, 0f), new Vector3(h, 0.19f, 0.15f), Shade(trim, 1.05f), 0.01f);
            if (!rope)
            {
                for (float u = -h + 0.1f; u < h - 0.05f; u += 0.2f)
                {
                    if (R(0f, 1f) < 0.08f) continue;
                    KitBox(f, new Vector3(u - 0.045f, 0f, 0f), new Vector3(u + 0.045f, 0.09f, 0.12f), Shade(trim, R(0.85f, 1f)), 0f);
                }
            }
            else
            {
                Color32 rc = Shade(trim, 0.8f);
                for (float u = -h + 0.05f; u < h - 0.1f; u += 0.14f)
                    Limb(m.g, m.W(f.L(u, 0.0f, 0.07f)), m.W(f.L(u + 0.1f, 0.09f, 0.07f)), 0.022f, 0.022f, rc, 0f);
            }
        }

        private static void DetIronGrate(MiniModule m, Vector3 p, float w, float d)
        {
            Vector2[] rect = { new Vector2(-w * 0.5f, -d * 0.5f), new Vector2(w * 0.5f, -d * 0.5f), new Vector2(w * 0.5f, d * 0.5f), new Vector2(-w * 0.5f, d * 0.5f) };
            DetFloorPoly(m, p, rect, 0.082f, 0f, DetVoid);
            Color32 iron = Shade(Iron, R(0.95f, 1.1f));
            float x0 = p.x - w * 0.5f, x1 = p.x + w * 0.5f, z0 = p.z - d * 0.5f, z1 = p.z + d * 0.5f, y0 = p.y + 0.075f, y1 = p.y + 0.115f, t = 0.05f;
            Geo g = m.g;
            Box(g, m.W(x0, y0, z0), m.W(x1, y1, z0 + t), iron, 0f);
            Box(g, m.W(x0, y0, z1 - t), m.W(x1, y1, z1), iron, 0f);
            Box(g, m.W(x0, y0, z0 + t), m.W(x0 + t, y1, z1 - t), iron, 0f);
            Box(g, m.W(x1 - t, y0, z0 + t), m.W(x1, y1, z1 - t), iron, 0f);
            for (float xi = x0 + t + 0.05f; xi < x1 - t - 0.02f; xi += 0.09f)
                Box(g, m.W(xi - 0.014f, y0 + 0.005f, z0 + t), m.W(xi + 0.014f, y1 - 0.003f, z1 - t), Shade(iron, R(0.9f, 1.05f)), 0f);
            Box(g, m.W(x0 + t, y0, (z0 + z1) * 0.5f - 0.015f), m.W(x1 - t, y1 - 0.012f, (z0 + z1) * 0.5f + 0.015f), Shade(iron, 0.9f), 0f);
        }

        private static void DetWallShackles(MiniModule m, Vector3 p, Vector3 n)
        {
            KitXf f = DetFrame(m, p, n);
            Color32 iron = Shade(Iron, 1.05f);
            for (int s = -1; s <= 1; s += 2)
            {
                float cx = s * 0.45f;
                KitBox(f, new Vector3(cx - 0.07f, -0.07f, 0f), new Vector3(cx + 0.07f, 0.07f, 0.04f), iron, 0f);
                // diamond ring standing out of the plate
                Vector3[] ring = { new Vector3(cx, 0.07f, 0.07f), new Vector3(cx + 0.06f, 0f, 0.07f), new Vector3(cx, -0.07f, 0.07f), new Vector3(cx - 0.06f, 0f, 0.07f) };
                for (int i = 0; i < 4; i++) Limb(m.g, m.W(f.L(ring[i])), m.W(f.L(ring[(i + 1) % 4])), 0.01f, 0.01f, iron, 0f);
                Vector3 end = new Vector3(cx + s * 0.05f, -0.55f, 0.14f);
                KitChain(m, f.L(new Vector3(cx, -0.07f, 0.07f)), f.L(end), 5);
                KitTube(f, end + new Vector3(-0.05f, 0f, 0f), end + new Vector3(0.05f, 0f, 0f), 0.05f, 0.05f, 6, Shade(iron, 0.95f), false, false);
                if (R(0f, 1f) < 0.5f)
                    KitBox(f, end + new Vector3(-0.012f, -0.1f, -0.012f), end + new Vector3(0.012f, 0f, 0.012f), Pick(KitBonePal), 0f);
            }
        }

        private static void DetEmptySconce(MiniModule m, Vector3 p, Vector3 n)
        {
            KitXf f = DetFrame(m, p, n);
            Color32 iron = Shade(Iron, R(0.95f, 1.1f));
            KitBox(f, new Vector3(-0.05f, -0.12f, 0f), new Vector3(0.05f, 0.12f, 0.04f), iron, 0f);
            KitBox(f, new Vector3(-0.02f, -0.03f, 0.02f), new Vector3(0.02f, 0.0f, 0.3f), iron, 0f);
            KitLimb(f, new Vector3(0f, -0.12f, 0.04f), new Vector3(0f, -0.015f, 0.22f), 0.012f, 0.012f, iron);
            KitTube(f, new Vector3(0f, 0.0f, 0.3f), new Vector3(0f, 0.11f, 0.3f), 0.04f, 0.065f, 6, iron, true, false);
            KitTube(f, new Vector3(0f, 0.07f, 0.3f), new Vector3(0f, 0.09f, 0.3f), 0.07f, 0.07f, 6, iron, false, false);
            KitTube(f, new Vector3(0f, 0.04f, 0.3f), new Vector3(0.015f, 0.19f, 0.295f), 0.032f, 0.026f, 5, KitPitch, false, true);
            KitTube(f, new Vector3(0.012f, 0.17f, 0.296f), new Vector3(0.015f, 0.19f, 0.295f), 0.028f, 0.024f, 5, C(16, 14, 12, 1), false, true);
            Disc(m.g, m.W(f.L(0f, 0.105f, 0.3f)), DetU(f), DetN(f), 0.055f, 6, Vector3.up, DetAsh);
        }

        // ------------------------------------------------------------------ vignettes

        // Owner (30 Nov): the vignettes are remodelled in Blender (Tools/Art/Vignettes, brief there). Each function
        // places the model when its FBX exists and keeps the box version below as a fallback. Measured export
        // facts: Blender -Y is Unity +Z (front), Blender +X is Unity -X.
        private const string DetModels = Root + "/Models/Vignettes/";

        private static Mesh DetModel(string name) { return UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(DetModels + name + ".fbx"); }

        private static bool DetPut(MiniModule m, string name, Vector3 p, float yaw)
        {
            Mesh mesh = DetModel(name);
            if (mesh == null) return false;
            m.Put(name, mesh, p, yaw);
            return true;
        }

        private static void DetDeadAdventurer(MiniModule m, Vector3 p, float yaw, bool withTorch)
        {
            var x = new KitXf(m, p, yaw);
            if (R(0f, 1f) < 0.3f && DetModel("DeadAdventurer_Lying") != null)
            {
                // lying along the wall, 0.6 m out from it
                DetPut(m, "DeadAdventurer_Lying", x.L(0f, 0f, 0.6f), yaw + 90f);
                KitSolid(x, "DeadAdvLying", new Vector3(-0.7f, 0f, 0.25f), new Vector3(0.7f, 0.4f, 0.95f));
                return;
            }
            if (DetPut(m, "DeadAdventurer_Sitting", p, yaw))
            {
                KitSolid(x, "DeadAdv", new Vector3(-0.35f, 0f, -0.4f), new Vector3(0.35f, 0.75f, 0.15f));
                return;
            }
            Geo g = m.g;
            Color32 bone = Pick(KitBonePal), tunic = DetCloth(), trous = DetCloth(), leather = Shade(Pick(KitLeatherPal), 0.8f);
            Color32 dark = Shade(leather, 0.55f);
            KitXf t = x.Child(new Vector3(0f, 0.1f, -0.16f), Quaternion.Euler(-14f, 0f, 0f));
            // torso in torn tunic, belt, ribs showing through a hole
            KitBox(t, new Vector3(-0.17f, 0f, -0.1f), new Vector3(0.17f, 0.5f, 0.1f), tunic, 0.02f);
            KitBox(t, new Vector3(-0.175f, 0.02f, -0.105f), new Vector3(0.175f, 0.08f, 0.105f), dark, 0f);
            KitBox(t, new Vector3(-0.1f, 0.2f, 0.1f), new Vector3(0.1f, 0.42f, 0.108f), DetHole, 0f);
            for (int k = 0; k < 3; k++)
                KitBox(t, new Vector3(-0.1f, 0.22f + k * 0.07f, 0.108f), new Vector3(0.1f, 0.245f + k * 0.07f, 0.125f), bone, 0f);
            KitBox(x, new Vector3(-0.15f, 0.02f, -0.22f), new Vector3(0.15f, 0.13f, 0.0f), trous, 0f);
            KitSkull(m, t.L(0.03f, 0.52f, 0.02f), yaw + R(-30f, 30f), 1.15f);
            // arms: sleeve, bone forearm, hand
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 sh = t.L(s * 0.21f, 0.45f, 0f);
                Vector3 el = x.L(s * 0.3f, 0.2f, s < 0 ? 0.1f : 0.14f);
                Vector3 hd = s < 0 ? x.L(-0.16f, 0.22f, 0.38f) : x.L(0.38f, 0.075f, 0.42f);
                DetLimb(m, sh, el, 0.05f, 0.042f, tunic);
                DetLimb(m, el, hd, 0.02f, 0.016f, bone);
                Block(g, m.W(hd), new Vector3(0.08f, 0.025f, 0.1f), x.q, Shade(bone, 0.95f), 0f);
            }
            // legs: one stretched out, one drawn up; cloth thigh and shin, bone shin ends, boots
            Vector3 hipL = x.L(-0.1f, 0.1f, -0.02f), hipR = x.L(0.1f, 0.1f, -0.02f);
            Vector3 kneeL = x.L(-0.13f, 0.14f, 0.5f), ankL = x.L(-0.16f, 0.07f, 0.98f);
            Vector3 kneeR = x.L(0.12f, 0.4f, 0.4f), ankR = x.L(0.14f, 0.07f, 0.7f);
            DetLimb(m, hipL, kneeL, 0.065f, 0.052f, trous);
            DetLimb(m, kneeL, Vector3.Lerp(kneeL, ankL, 0.5f), 0.05f, 0.045f, trous);
            DetLimb(m, Vector3.Lerp(kneeL, ankL, 0.5f), ankL, 0.02f, 0.018f, bone);
            KitBox(x, new Vector3(-0.21f, 0f, 0.93f), new Vector3(-0.11f, 0.1f, 1.1f), leather, 0f);
            DetLimb(m, hipR, kneeR, 0.065f, 0.052f, trous);
            DetLimb(m, kneeR, Vector3.Lerp(kneeR, ankR, 0.5f), 0.05f, 0.045f, trous);
            DetLimb(m, Vector3.Lerp(kneeR, ankR, 0.5f), ankR, 0.02f, 0.018f, bone);
            KitBox(x, new Vector3(0.09f, 0f, 0.64f), new Vector3(0.19f, 0.1f, 0.82f), leather, 0f);
            // backpack at his side (bedroll on top, straps, buckle)
            var b = new KitXf(m, x.L(0.52f, 0f, -0.12f), Quaternion.Euler(R(-4f, 4f), yaw + R(-25f, 25f), R(-10f, 10f)));
            KitBox(b, new Vector3(-0.17f, 0f, -0.1f), new Vector3(0.17f, 0.42f, 0.1f), leather, 0.03f);
            KitBox(b, new Vector3(-0.175f, 0.28f, -0.105f), new Vector3(0.175f, 0.44f, 0.112f), Shade(leather, 0.85f), 0.015f);
            KitBox(b, new Vector3(-0.11f, 0.05f, 0.1f), new Vector3(-0.07f, 0.3f, 0.114f), dark, 0f);
            KitBox(b, new Vector3(0.07f, 0.05f, 0.1f), new Vector3(0.11f, 0.3f, 0.114f), dark, 0f);
            KitBox(b, new Vector3(-0.025f, 0.29f, 0.112f), new Vector3(0.025f, 0.33f, 0.12f), KitSteel, 0f);
            KitTube(b, new Vector3(-0.2f, 0.5f, 0f), new Vector3(0.2f, 0.5f, 0f), 0.07f, 0.07f, 6, Pick(KitBurlapPal), true, true);
            // weapon
            Vector3 wb = x.L(-0.55f, 0.075f, 0.35f);
            Quaternion wq = Quaternion.Euler(0f, yaw + R(-50f, 50f), 0f);
            Vector3 fw = wq * Vector3.forward;
            if (R(0f, 1f) < 0.5f)
            {
                Block(g, m.W(wb + fw * 0.4f), new Vector3(0.05f, 0.014f, 0.8f), wq, Shade(KitSteel, 0.7f), 0f);
                Block(g, m.W(wb - fw * 0.02f), new Vector3(0.2f, 0.025f, 0.03f), wq, KitIronDark, 0f);
                Block(g, m.W(wb - fw * 0.1f), new Vector3(0.03f, 0.03f, 0.18f), wq, dark, 0f);
                Block(g, m.W(wb - fw * 0.2f), new Vector3(0.05f, 0.05f, 0.05f), wq, KitIronDark, 0f);
            }
            else
            {
                Block(g, m.W(wb + fw * 0.35f), new Vector3(0.035f, 0.035f, 0.8f), wq, Shade(Oak, 0.9f), 0f);
                Block(g, m.W(wb + fw * 0.7f), new Vector3(0.03f, 0.1f, 0.16f), wq, KitIronDark, 0f);
                Block(g, m.W(wb + fw * 0.7f + wq * new Vector3(0.05f, 0f, 0f)), new Vector3(0.03f, 0.15f, 0.12f), wq, Shade(KitSteel, 0.7f), 0f);
            }
            // coin pouch and spilled coins
            var pf = new KitXf(m, x.L(0.52f, 0.075f, 0.62f), R(0f, 360f));
            KitTube(pf, new Vector3(0f, 0f, 0f), new Vector3(0f, 0.06f, 0f), 0.045f, 0.07f, 6, leather, true, false);
            KitTube(pf, new Vector3(0f, 0.06f, 0f), new Vector3(0f, 0.1f, 0f), 0.07f, 0.025f, 6, leather, false, false);
            KitTube(pf, new Vector3(0f, 0.09f, 0f), new Vector3(0f, 0.1f, 0f), 0.03f, 0.03f, 6, KitRope, false, false);
            for (int i = 0; i < 5; i++) DetCoin(m, x.L(0.52f + R(-0.25f, 0.2f), 0.078f, 0.7f + R(-0.1f, 0.25f)));
            // burnt-out torch: only the stub, no light
            if (withTorch)
            {
                Vector3 a = x.L(-0.38f, 0.085f, 0.18f), e = x.L(-0.62f, 0.08f, 0.5f);
                KitTubeW(g, m.W(a), m.W(e), 0.018f, 0.022f, 5, KitPitch, false, true, Vector3.up);
                Vector3 hd = e + (e - a).normalized * 0.1f;
                KitTubeW(g, m.W(e), m.W(hd), 0.036f, 0.028f, 5, C(22, 18, 16), false, true, Vector3.up);
            }
            KitBonePile(m, x.L(-0.15f, 0f, 1.3f), 0.3f);
            Vector3 dc = x.L(0f, 0f, 0.4f);
            DetFloorDebris(m, new Vector3(dc.x - 0.9f, p.y, dc.z - 0.9f), new Vector3(dc.x + 0.9f, p.y, dc.z + 0.9f), 4.5f);
            KitSolid(x, "DeadAdv", new Vector3(-0.3f, 0f, -0.42f), new Vector3(0.3f, 0.7f, 0.1f));
            KitSolid(b, "DeadPack", new Vector3(-0.17f, 0f, -0.1f), new Vector3(0.17f, 0.55f, 0.1f));
        }

        private static void DetDeadCamp(MiniModule m, Vector3 p, float yaw)
        {
            var x = new KitXf(m, p, yaw);
            if (DetPut(m, "DeadCamp", p, yaw))
            {
                // crate seat and sack (Blender (0.25, 1.25) and (-0.28, 1.34) -> Unity (-0.25, -1.25), (0.28, -1.34))
                KitSolid(x, "CampCrate", new Vector3(-0.55f, 0f, -1.6f), new Vector3(0.6f, 0.55f, -1.0f));
                return;
            }
            Geo g = m.g;
            Vector3 up = Vector3.up;
            // ring of stones
            for (int i = 0; i < 9; i++)
            {
                float a = i * 40f + R(-8f, 8f), ar = a * Mathf.Deg2Rad;
                Block(g, m.W(x.L(Mathf.Cos(ar) * 0.5f, 0.1f, Mathf.Sin(ar) * 0.5f)), new Vector3(R(0.18f, 0.26f), R(0.12f, 0.18f), R(0.14f, 0.2f)),
                    Quaternion.Euler(R(-8f, 8f), -(a + 90f) + yaw, R(-8f, 8f)), Shade(Pick(Ashlar), R(0.6f, 0.9f)), 0f);
            }
            // ash bed and charred logs
            Vector3 fc = x.L(0f, 0f, 0f);
            Vector3 xu = DetU(x), xv = x.q * Vector3.forward;
            DetPoly(m, fc, xu, xv, up, DetBlob(Vector2.zero, 0.42f, 0.42f, 9, 0.12f), 0.085f, 0.01f, DetAsh);
            DetPoly(m, fc, xu, xv, up, DetBlob(Vector2.zero, 0.24f, 0.24f, 7, 0.15f), 0.098f, 0.008f, Shade(DetAsh, 0.6f));
            for (int i = 0; i < 3; i++)
            {
                Vector3 d = x.q * Quaternion.Euler(0f, i * 60f + R(-15f, 15f), 0f) * Vector3.forward * 0.3f;
                Vector3 c = x.L(R(-0.08f, 0.08f), 0.14f + 0.03f * i, R(-0.08f, 0.08f));
                DetLimb(m, c - d, c + d, 0.045f, 0.04f, DetCharred);
            }
            for (int i = 0; i < 5; i++)
                Block(g, m.W(x.L(R(-0.3f, 0.3f), 0.11f, R(-0.3f, 0.3f))), new Vector3(0.05f, 0.03f, 0.04f), Tumble(25f), C(38, 30, 28), 0f);
            // tripod and pot
            Vector3 apex = x.L(0f, 1.15f, 0f);
            for (int i = 0; i < 3; i++)
            {
                float a = (90f + i * 120f) * Mathf.Deg2Rad;
                DetLimb(m, x.L(Mathf.Cos(a) * 0.75f, 0.07f, Mathf.Sin(a) * 0.75f), apex, 0.022f, 0.018f, Shade(Oak, 0.8f));
            }
            KitBox(x, new Vector3(-0.04f, 1.12f, -0.04f), new Vector3(0.04f, 1.2f, 0.04f), dark3(), 0f);
            KitChain(m, x.L(0f, 1.12f, 0f), x.L(0f, 0.64f, 0f), 5);
            KitTube(x, new Vector3(0f, 0.36f, 0f), new Vector3(0f, 0.6f, 0f), 0.13f, 0.17f, 8, KitIronDark, true, false);
            KitTube(x, new Vector3(0f, 0.6f, 0f), new Vector3(0f, 0.625f, 0f), 0.17f, 0.18f, 8, KitIronDark, false, false);
            Disc(g, m.W(x.L(0f, 0.57f, 0f)), xu, xv, 0.15f, 8, up, C(34, 28, 22));
            // bedroll: cloth blanket, rolled pillow, straps
            KitXf bf = x.Child(new Vector3(1.55f, 0f, 0.2f), Quaternion.Euler(0f, R(60f, 120f), 0f));
            KitBox(bf, new Vector3(-0.34f, 0.03f, -0.9f), new Vector3(0.34f, 0.095f, 0.9f), C(200, 190, 180, 5), 0.02f);
            KitBox(bf, new Vector3(-0.3f, 0.095f, -0.1f), new Vector3(0.36f, 0.12f, 0.75f), C(170, 160, 150, 5), 0f);
            KitTube(bf, new Vector3(-0.26f, 0.15f, -0.76f), new Vector3(0.26f, 0.15f, -0.76f), 0.085f, 0.085f, 6, Pick(KitBurlapPal), true, true);
            // sack, crate seat, bones, mug
            KitSack(m, x.L(-1.05f, 0f, 0.55f), yaw + R(0f, 360f));
            KitCrate(m, x.L(0.15f, 0f, -1.05f), yaw + R(-12f, 12f));
            KitBonePile(m, x.L(-0.8f, 0f, -0.9f), 0.3f);
            KitSkull(m, x.L(-1.3f, 0.07f, -0.2f), yaw + R(0f, 360f), 1f);
            KitTube(x, new Vector3(0.72f, 0.075f, 0.3f), new Vector3(0.72f, 0.145f, 0.3f), 0.04f, 0.045f, 6, KitSteel, true, false);
            DetFloorDebris(m, p + new Vector3(-1.8f, 0f, -1.8f), p + new Vector3(1.8f, 0f, 1.8f), 1.6f);
        }

        private static Color32 dark3() { return C(30, 24, 20, 1); }

        /// <summary>
        /// The defenders' lights (owner, 30 Nov: the barricades were almost invisible): a lantern hung from a pole lashed
        /// behind the -X end, its arm reaching over the attackers' side, and a pitch torch jammed into the top of the last
        /// segment. Both stay inside the segments' collider footprint (z -0.45..0.45) except the lantern above head height.
        /// Lamps are clipped to the barricade's surroundings (line +-1.5 m, -2.5..+3 m across), inside the module walls.
        /// </summary>
        private static void DetBarricadeLights(MiniModule m, KitXf x, float x0, float x1, float halfLine)
        {
            Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = x.L(new Vector3((i & 1) == 0 ? -halfLine - 1.5f : halfLine + 1.5f, (i & 2) == 0 ? -0.3f : 3.6f, (i & 4) == 0 ? -2.5f : 3f));
                lo = Vector3.Min(lo, c);
                hi = Vector3.Max(hi, c);
            }
            lo.x = Mathf.Max(lo.x, -WallInner); lo.z = Mathf.Max(lo.z, -WallInner);
            hi.x = Mathf.Min(hi.x, WallInner); hi.z = Mathf.Min(hi.z, WallInner);

            // lantern pole: a rough post lashed behind the first segment, arm over the front
            float px = x0 + 0.2f;
            Color32 post = Shade(Pick(KitPlank), 0.85f);
            KitLimb(x, new Vector3(px, 0f, -0.42f), new Vector3(px + 0.03f, 2.4f, -0.4f), 0.045f, 0.036f, post);
            KitLimb(x, new Vector3(px + 0.03f, 2.28f, -0.44f), new Vector3(px + 0.03f, 2.22f, 0.4f), 0.028f, 0.024f, post);
            KitLimb(x, new Vector3(px + 0.03f, 1.95f, -0.4f), new Vector3(px + 0.03f, 2.2f, -0.05f), 0.018f, 0.016f, post);   // brace
            foreach (float y in new[] { 0.95f, 1.25f, 2.26f })
                KitTube(x, new Vector3(px - 0.005f, y - 0.03f, -0.41f), new Vector3(px - 0.005f, y + 0.03f, -0.41f), 0.055f, 0.055f, 6, KitRope, false, false);
            KitHangingLantern(m, x.L(px + 0.03f, 1.92f, 0.36f), x.L(px + 0.03f, 2.2f, 0.36f), lo, hi);
            m.Pool(x.L(px + 0.03f, 1.75f, 0.4f), new Vector3(0.7f, 0.8f, 0.7f), 0.12f, KitSeed());

            // pitch torch jammed into the last segment, leaning toward the attackers
            float tx = x1 - 0.35f;
            Vector3 ta = new Vector3(tx, 0.75f, -0.3f), tb = new Vector3(tx + 0.06f, 1.68f, -0.06f);
            KitLimb(x, ta, tb, 0.026f, 0.03f, Pick(KitPlank));
            Vector3 dn = (tb - ta).normalized;
            KitTube(x, tb - dn * 0.12f, tb + dn * 0.03f, 0.042f, 0.058f, 6, KitPitch, true, true);
            KitTube(x, tb - dn * 0.15f, tb - dn * 0.12f, 0.036f, 0.036f, 6, Shade(Iron, 1.1f), false, false);
            KitFlame(m.g, x.P(tb + dn * 0.03f), 0.36f, 0.055f, false, 3, true);
            float seed = KitSeed();
            m.Lamp(x.L(tb + dn * .03f + Vector3.up * .16f), KitFireTint * 0.85f, 0.6f, seed, lo, hi);
            m.Pool(x.L(tx + 0.08f, 1.85f, 0.1f), new Vector3(0.6f, 0.7f, 0.6f), 0.15f, seed);
        }

        private static void DetBarricade(MiniModule m, Vector3 p, float yaw, float width, bool centreGap = false)
        {
            var x = new KitXf(m, p, yaw);
            Geo g = m.g;
            float x0 = -width * 0.5f, x1 = width * 0.5f;
            bool gap = width > 1.5f;
            if (gap) x1 -= 1.2f;
            if (DetModel("Barricade_A") != null)
            {
                // 1.2 m Blender segments side by side, the 1.2 m gap kept at the +X end
                int n = Mathf.Max(1, Mathf.FloorToInt((x1 - x0) / 1.2f + 0.2f));
                int v = rng.Next(0, 3);
                // Keep the passage on the stair axis. The mesh, solid and the torch
                // on the final section must all use the same end of the line.
                float opening = centreGap && n >= 2 ? width - n * 1.2f : 0f;
                for (int i = 0; i < n; i++)
                {
                    float cx = x0 + 0.6f + i * 1.2f + (i >= n / 2 ? opening : 0f);
                    DetPut(m, "Barricade_" + (char)('A' + (v + i) % 3), x.L(cx, 0f, 0f), yaw);
                    KitSolid(x, "Barricade" + i, new Vector3(cx - 0.6f, 0f, -0.45f), new Vector3(cx + 0.6f, 1.2f, 0.45f));
                }
                DetBarricadeLights(m, x, x0, x0 + n * 1.2f + opening, width * 0.5f);
                return;
            }
            float cur = x0;
            int guard = 0, kind = rng.Next(0, 5);
            while (x1 - cur > 0.25f && guard++ < 10)
            {
                float room = x1 - cur;
                kind = (kind + 1 + rng.Next(0, 2)) % 5;
                float seg;
                switch (kind)
                {
                    case 0: // crate stack
                    {
                        seg = Mathf.Min(room, 0.76f);
                        float cx = cur + seg * 0.5f;
                        KitCrate(m, x.L(cx, 0f, R(-0.05f, 0.05f)), yaw + R(-10f, 10f), 1f, R(0f, 1f) < 0.4f);
                        if (seg > 0.7f) KitCrate(m, x.L(cx + R(-0.06f, 0.06f), 0.5f, 0f), yaw + R(-18f, 18f), 0.9f, true);
                        break;
                    }
                    case 1: // plank wall between two posts
                    {
                        seg = Mathf.Min(room, 1.3f);
                        float cx = cur + seg * 0.5f;
                        KitBox(x, new Vector3(cx - seg * 0.5f, 0f, -0.04f), new Vector3(cx - seg * 0.5f + 0.08f, R(0.9f, 1.2f), 0.04f), Pick(KitPlank), 0f);
                        KitBox(x, new Vector3(cx + seg * 0.5f - 0.08f, 0f, -0.04f), new Vector3(cx + seg * 0.5f, R(0.8f, 1.1f), 0.04f), Pick(KitPlank), 0f);
                        for (int i = 0; i < 5; i++)
                        {
                            if (i == 3 && R(0f, 1f) < 0.5f) continue;
                            float y = 0.12f + i * 0.2f;
                            Block(g, m.W(x.L(cx + R(-0.04f, 0.04f), y, 0.055f)), new Vector3(seg - R(0.05f, 0.2f), 0.14f, 0.03f), x.q * Quaternion.Euler(0f, 0f, R(-6f, 6f)), Pick(KitPlank), 0f);
                        }
                        KitSolid(x, "BarrPlank" + guard, new Vector3(cx - seg * 0.5f, 0f, -0.1f), new Vector3(cx + seg * 0.5f, 1.1f, 0.1f));
                        break;
                    }
                    case 2: // table on its edge, legs towards the attackers
                    {
                        seg = Mathf.Min(room, 1.25f);
                        KitXf tf = x.Child(new Vector3(cur + seg * 0.5f, 0f, 0f), Quaternion.Euler(0f, R(-12f, 12f), 0f));
                        float hw = Mathf.Min(0.6f, seg * 0.5f);
                        Color32 wood = Pick(KitPlank);
                        KitBox(tf, new Vector3(-hw, 0f, -0.04f), new Vector3(hw, 0.8f, 0.04f), wood, 0.01f);
                        for (int i = 0; i < 4; i++)
                        {
                            float lx = (i & 1) == 0 ? -hw + 0.08f : hw - 0.08f, ly = (i & 2) == 0 ? 0.12f : 0.68f;
                            float ll = (i == 3) ? 0.35f : 0.76f;
                            KitBox(tf, new Vector3(lx - 0.035f, ly - 0.035f, 0.04f), new Vector3(lx + 0.035f, ly + 0.035f, 0.04f + ll), Shade(wood, 0.8f), 0f);
                        }
                        KitSolid(tf, "BarrTable" + guard, new Vector3(-hw, 0f, -0.06f), new Vector3(hw, 0.82f, 0.8f));
                        break;
                    }
                    case 3: // barrel
                    {
                        seg = Mathf.Min(room, 0.78f);
                        KitBarrel(m, x.L(cur + seg * 0.5f, 0f, R(-0.05f, 0.05f)), R(0f, 360f), false, R(0f, 1f) < 0.5f);
                        break;
                    }
                    default: // rubble heap
                    {
                        seg = Mathf.Min(room, 1.0f);
                        float cx = cur + seg * 0.5f;
                        for (int i = 0; i < 8; i++)
                        {
                            float a = R(0f, Mathf.PI * 2f), r = R(0f, seg * 0.4f);
                            float s = R(0.15f, 0.3f);
                            float hgt = Mathf.Max(0f, 0.35f * (1f - r / (seg * 0.5f)));
                            Block(g, m.W(x.L(cx + Mathf.Cos(a) * r, 0.07f + hgt + s * 0.25f, Mathf.Sin(a) * r * 0.8f)), new Vector3(s * R(1f, 1.6f), s * 0.7f, s), Tumble(25f), Shade(Pick(Ashlar), R(0.75f, 1f)), 0f);
                        }
                        KitSolid(x, "BarrRubble" + guard, new Vector3(cx - seg * 0.45f, 0f, -0.4f), new Vector3(cx + seg * 0.45f, 0.5f, 0.4f));
                        break;
                    }
                }
                cur += seg + R(0f, 0.05f);
            }
            // sharpened stakes leaning towards the attackers
            int stakes = Mathf.Clamp(Mathf.RoundToInt((x1 - x0) * 1.2f), 2, 6);
            for (int i = 0; i < stakes; i++)
            {
                float sx = R(x0 + 0.1f, Mathf.Max(x0 + 0.2f, x1 - 0.1f));
                DetLimb(m, x.L(sx, 0.05f, -0.1f), x.L(sx + R(-0.15f, 0.15f), R(1.1f, 1.35f), R(0.5f, 0.8f)), 0.03f, 0.008f, Shade(Pick(KitPlank), 0.9f));
            }
            // fallen planks, splinters and rubble in the breach
            float gx = gap ? x1 + 0.6f : x1 - 0.3f;
            for (int i = 0; i < 3; i++)
                Block(g, m.W(x.L(gx + R(-0.5f, 0.5f), 0.1f, R(-0.2f, 0.5f))), new Vector3(0.12f, 0.03f, R(0.6f, 1.1f)), x.q * Quaternion.Euler(R(-6f, 6f), R(-70f, 70f), R(-5f, 5f)), Pick(KitPlank), 0f);
            DetFloorDebris(m, p + new Vector3(-width * 0.5f, 0f, 0.2f), p + new Vector3(width * 0.5f, 0f, 0.9f), 2.5f);
        }

        private static void DetOfferingShrine(MiniModule m, Vector3 p, float yaw, Vector3 boxMin, Vector3 boxMax)
        {
            var x = new KitXf(m, p, yaw);
            if (DetPut(m, "OfferingShrine", p, yaw))
            {
                // the lit candle cluster (Blender (0.18, -0.18, 0.535) -> Unity (-0.18, 0.535, 0.18))
                m.Lamp(x.L(-0.18f, 0.66f, 0.26f), new Vector3(1.45f, 0.88f, 0.38f), 0.66f, R(1.5f, 8f), boxMin, boxMax);
                // Centimetres from the wax, a full floor-cluster lamp clips every highlight.
                if (miniRaidLook && !mDry) m.lampGain[m.lamps.Count - 1] = .045f;
                KitSolid(x, "Shrine", new Vector3(-0.62f, 0f, 0f), new Vector3(0.62f, 0.55f, 0.6f));
                return;
            }
            Geo g = m.g;
            Color32 trim = Pick(Trim);
            KitBox(x, new Vector3(-0.62f, 0f, 0.02f), new Vector3(0.62f, 0.3f, 0.55f), Shade(trim, 0.9f), 0.02f);
            KitBox(x, new Vector3(-0.5f, 0.3f, 0.05f), new Vector3(0.5f, 0.52f, 0.48f), Shade(Pick(Ashlar), 1.1f), 0.02f);
            // aedicule: dark recess, pilasters, lintel, one pilaster broken
            KitBox(x, new Vector3(-0.4f, 0.52f, 0f), new Vector3(0.4f, 1.5f, 0.06f), DetHole, 0f);
            KitBox(x, new Vector3(-0.5f, 0.52f, 0f), new Vector3(-0.4f, 1.55f, 0.14f), trim, 0.015f);
            KitBox(x, new Vector3(0.4f, 0.52f, 0f), new Vector3(0.5f, 1.2f, 0.14f), trim, 0.015f);
            KitBox(x, new Vector3(-0.56f, 1.5f, 0f), new Vector3(0.56f, 1.65f, 0.16f), Shade(trim, 1.05f), 0.015f);
            Chips(g, m.W(x.L(0.3f, 0.05f, 0.1f)), m.W(x.L(0.6f, 0.05f, 0.4f)), 4, Trim);
            // skulls: two on the step, one on the floor
            KitSkull(m, x.L(-0.3f, 0.52f, 0.2f), yaw + R(-30f, 30f), 1f);
            KitSkull(m, x.L(0.05f, 0.52f, 0.12f), yaw + R(-30f, 30f), 0.95f);
            KitSkull(m, x.L(0.48f, 0.3f, 0.45f), yaw + R(-50f, 50f), 1f);
            // melted candles: ONE lamp
            KitCandles(m, x.L(0.28f, 0.52f, 0.28f), 0.13f, 4, boxMin, boxMax);
            KitCandleG(g, m.W(x.L(-0.05f, 0.52f, 0.34f)), 0.05f, 0.015f, 5, false);
            KitCandleG(g, m.W(x.L(0.12f, 0.3f, 0.5f)), 0.03f, 0.015f, 5, false);
            for (int i = 0; i < 3; i++)
            {
                float u = R(0.1f, 0.4f);
                DetStripL(m, x.L(u, 0.52f, 0.485f), x.L(u + R(-0.02f, 0.02f), 0.52f - R(0.06f, 0.18f), 0.485f), 0.03f, 0.015f, x.q * Vector3.forward, DetWax);
            }
            // coins, cracked bowl, shard
            for (int i = 0; i < 6; i++)
            {
                bool step = i < 4;
                DetCoin(m, x.L(R(-0.4f, 0.4f), (step ? 0.52f : 0.3f) + 0.005f, step ? R(0.1f, 0.4f) : R(0.35f, 0.5f)));
            }
            KitXf bf = new KitXf(m, x.L(-0.05f, 0.52f, 0.3f), yaw + R(0f, 360f));
            Color32 clay = Pick(KitClayPal);
            KitTube(bf, new Vector3(0f, 0f, 0f), new Vector3(0f, 0.06f, 0f), 0.04f, 0.09f, 8, clay, true, false);
            KitBox(bf, new Vector3(0.07f, 0.045f, -0.02f), new Vector3(0.1f, 0.065f, 0.02f), DetHole, 0f);
            Block(g, m.W(x.L(0.2f, 0.53f, 0.3f)), new Vector3(0.05f, 0.012f, 0.04f), Tumble(15f), Shade(clay, 0.9f), 0f);
            KitSolid(x, "Shrine", new Vector3(-0.62f, 0f, 0f), new Vector3(0.62f, 0.55f, 0.55f));
        }

        private static void DetCollapsedShelf(MiniModule m, Vector3 p, float yaw)
        {
            var x = new KitXf(m, p, yaw);
            if (DetPut(m, "CollapsedShelf", p, yaw))
            {
                KitSolid(x, "ShelfNear", new Vector3(-0.9f, 0f, 0f), new Vector3(0.9f, 0.9f, 0.9f));
                KitSolid(x, "ShelfFar", new Vector3(-0.9f, 0f, 0.9f), new Vector3(0.9f, 0.45f, 1.8f));
                return;
            }
            KitXf sf = x.Child(new Vector3(0f, 0.3f, 0.1f), Quaternion.Euler(62f, 0f, 0f));
            Color32 w1 = Pick(KitPlank);
            KitBox(sf, new Vector3(-0.84f, 0f, 0f), new Vector3(-0.78f, 1.9f, 0.34f), w1, 0f);
            KitBox(sf, new Vector3(0.78f, 0f, 0f), new Vector3(0.84f, 1.1f, 0.34f), Shade(w1, 0.9f), 0f);
            for (int i = 0; i < 4; i++)
            {
                float y = 0.05f + i * 0.55f;
                if (i == 2)
                {
                    KitBox(sf, new Vector3(-0.8f, y, 0f), new Vector3(0.1f, y + 0.03f, 0.34f), Pick(KitPlank), 0f);
                    continue;
                }
                KitBox(sf, new Vector3(-0.8f, y, 0f), new Vector3(0.8f, y + 0.03f, 0.34f), Pick(KitPlank), 0f);
            }
            for (int i = 0; i < 4; i++)
            {
                if (i == 2) continue;
                float u0 = -0.8f + i * 0.4f;
                KitBox(sf, new Vector3(u0, 0f, -0.02f), new Vector3(u0 + 0.38f, i == 3 ? 1.0f : 1.9f, 0.005f), Shade(Pick(KitPlank), 0.9f), 0f);
            }
            // the detached shelf board lying separately
            Block(m.g, m.W(x.L(0.7f, 0.06f, 1.0f)), new Vector3(0.34f, 0.03f, 0.9f), x.q * Quaternion.Euler(R(-4f, 4f), R(-30f, 30f), 0f), Pick(KitPlank), 0f);
            KitSolid(sf, "ShelfA", new Vector3(-0.85f, 0f, 0f), new Vector3(0.85f, 0.65f, 0.34f));
            KitSolid(sf, "ShelfB", new Vector3(-0.85f, 0.65f, 0f), new Vector3(0.85f, 1.3f, 0.34f));
            KitSolid(sf, "ShelfC", new Vector3(-0.85f, 1.3f, 0f), new Vector3(0.85f, 1.9f, 0.34f));
            for (int i = 0; i < 3; i++)
                KitUrn(m, x.L(R(-0.8f, 0.8f), 0f, R(1.8f, 2.4f)), R(0f, 360f), 0.45f, R(0f, 1f) < 0.5f);
            for (int i = 0; i < 2; i++)
                KitScroll(m, x.L(R(-0.7f, 0.7f), 0.075f, R(1.2f, 2.0f)), R(0f, 360f));
            KitBonePile(m, x.L(0f, 0f, 2.2f), 0.28f);
            DetFloorDebris(m, p + new Vector3(-1f, 0f, 0.5f), p + new Vector3(1f, 0f, 2.6f), 2f);
        }

        /// <summary>Bedding height at a nest-local point: the mean of the upper half of the nest vertices within 6 cm.</summary>
        private static float DetBeddingHeight(Vector3[] verts, Vector2 xz)
        {
            var ys = new List<float>();
            foreach (Vector3 v in verts)
                if ((new Vector2(v.x, v.z) - xz).sqrMagnitude < 0.06f * 0.06f) ys.Add(v.y);
            if (ys.Count == 0) return 0f;
            ys.Sort();
            float sum = 0f;
            int from = ys.Count / 2;
            for (int i = from; i < ys.Count; i++) sum += ys[i];
            return sum / (ys.Count - from);
        }

        private static void DetRatNest(MiniModule m, Vector3 p)
        {
            Mesh nest = DetModel("RatNest");
            if (nest != null)
            {
                // live rats (owner, 30 Nov): they rest on the bedding and scatter, squeaking, when a player comes near
                GameObject go = m.Put("RatNest", nest, p, R(0f, 360f));
                Mesh idle = DetModel("Rat_Idle"), runA = DetModel("Rat_RunA"), runB = DetModel("Rat_RunB");
                if (go != null && idle != null && runA != null && runB != null)
                {
                    Vector3[] verts = nest.vertices;
                    go.AddComponent<Emberdelve.Level.RatNest>().Configure(idle, runA, runB, stoneMat, rng.Next(3, 6), rng.Next(),
                        xz => DetBeddingHeight(verts, xz));
                }
                return;
            }
            Vector2[] mound = DetBlob(Vector2.zero, 0.4f, 0.36f, 8, 0.2f);
            DetFloorPoly(m, p, mound, 0.08f, 0.12f, C(58, 46, 34));
            for (int i = 0; i < 36; i++)
            {
                float a = R(0f, Mathf.PI * 2f), r = R(0f, 0.38f);
                float h = 0.1f + 0.1f * (1f - r / 0.4f);
                Vector3 c = p + new Vector3(Mathf.Cos(a) * r, h + R(-0.02f, 0.03f), Mathf.Sin(a) * r);
                float ya = R(0f, Mathf.PI * 2f);
                Vector3 e = new Vector3(Mathf.Cos(ya), R(-0.2f, 0.2f), Mathf.Sin(ya)) * R(0.08f, 0.2f);
                DetStripL(m, c - e, c + e, 0.014f, 0.01f, Vector3.up, Shade(DetStraw, R(0.75f, 1.1f)));
            }
            for (int i = 0; i < 5; i++)
            {
                float a = R(0f, Mathf.PI * 2f), r = R(0.05f, 0.3f), s = R(0.08f, 0.16f);
                Vector3 c = p + new Vector3(Mathf.Cos(a) * r, 0.14f + 0.06f * (1f - r / 0.4f), Mathf.Sin(a) * r);
                Vector3 u = new Vector3(Mathf.Cos(a + 1f), R(-0.2f, 0.2f), Mathf.Sin(a + 1f)) * s;
                Vector3 v = new Vector3(-u.z, R(-0.1f, 0.1f), u.x) * 0.8f;
                m.g.Quad(m.W(c - u - v), m.W(c + u - v), m.W(c + u + v), m.W(c - u + v), Vector3.up, DetCloth());
            }
            for (int i = 0; i < 6; i++)
            {
                float a = R(0f, Mathf.PI * 2f), r = R(0.05f, 0.3f);
                Vector3 c = p + new Vector3(Mathf.Cos(a) * r, 0.17f + 0.05f * (1f - r / 0.4f), Mathf.Sin(a) * r);
                float ya = R(0f, Mathf.PI);
                Vector3 e = new Vector3(Mathf.Cos(ya), R(-0.2f, 0.2f), Mathf.Sin(ya)).normalized * R(0.03f, 0.06f);
                DetLimb(m, c - e, c + e, 0.005f, 0.005f, Pick(KitBonePal));
            }
            KitSkull(m, p + new Vector3(R(-0.12f, 0.12f), 0.15f, R(-0.12f, 0.12f)), R(0f, 360f), 0.35f);
        }
    }
}
