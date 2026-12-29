using System;
using System.Collections.Generic;
using System.IO;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Feedback;
using Emberdelve.Flow;
using Emberdelve.InputLayer;
using Emberdelve.Interaction;
using Emberdelve.Items;
using Emberdelve.Level;
using Emberdelve.Movement;
using Emberdelve.Player;
using Emberdelve.Skills;
using Emberdelve.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace DakaDaka.CryptDemo.EditorTools
{
    /// <summary>
    /// Builds the playable crypt demo: a two-storey test module in the Processional Crypt study style (faceted
    /// stone, vertex-colour palette, study props and cast), wired to the raid's own offline game: RunDirector,
    /// PlayerRig with its movement and combat, LocalCombatAuthority, EnemyAgent with the Hollow Servitor data and
    /// animator. Nothing here touches raid scenes, prefabs, data assets or build settings.
    /// </summary>
    public static partial class CryptDemoBuilder
    {
        public const string Root = "Assets/DakaDakaCryptDemo";
        public const string ScenePath = Root + "/CryptDemo.unity";
        public const string GeneratedPath = Root + "/CryptDemo_Generated.asset";
        public const string SentryPrefabPath = Root + "/CryptDemoSentry.prefab";
        public const string CourtScenePath = Root + "/CryptDemoCourtyard.unity";
        public const string CourtGeneratedPath = Root + "/CryptDemoCourtyard_Generated.asset";
        public const string RaidScenePath = Root + "/CryptDemoRaidStyle.unity";
        public const string RaidGeneratedPath = Root + "/CryptDemoRaidStyle_Generated.asset";
        private const string RaidProps = "Assets/Emberdelve/Art/Generated/PrimitiveProps";
        private const string Study = "Assets/DakaDakaCryptStudy";
        private const string Data = "Assets/Emberdelve/Data";
        private const string KnightDataPath = "Assets/Emberdelve/Resources/Emberdelve/Developer/Enemy_OathbrokenKnight.asset";
        private const string KnightPrefabPath = "Assets/Emberdelve/Art/Models/Original/OathbrokenKnight/OathbrokenKnight-AnimationStudy.prefab";
        private const ulong CaptureMask = 1UL << 21;
        private const float GY = 3.2f, TOP = 6.6f;

        // ------------------------------------------------------------------ geometry accumulator

        private sealed class Geo
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Color32> c = new List<Color32>();
            public readonly List<Vector2> uv = new List<Vector2>();
            /// <summary>Triangles per material slot: one slot for the study look; wall, floor and ceiling for the raid look; one per material for the masonry look.</summary>
            public readonly List<int>[] tm = NewSlots();

            /// <summary>Flat triangle wound to face along <paramref name="facing"/>.</summary>
            public void Tri(Vector3 a, Vector3 b, Vector3 d, Vector3 facing, Color32 col)
            {
                if (mDry) return;
                if (masonryStyle && masonryUrpLook) { MFlatTri(this, MSlotOf(col), a, b, d, facing, Vector2.zero); return; }
                Vector3 nn = Vector3.Cross(b - a, d - a);
                if (nn.sqrMagnitude < 1e-14f) return;
                nn /= nn.magnitude;   // Normalize() makes the normal of a face under 3 mm zero, and a zero normal shades to NaN
                if (Vector3.Dot(nn, facing) < 0f) { var s = b; b = d; d = s; nn = -nn; }
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(d);
                n.Add(nn); n.Add(nn); n.Add(nn);
                c.Add(col); c.Add(col); c.Add(col);
                Vector2 mark = masonryStyle && MIsStoneSlot(MSlotOf(col)) ? new Vector2(0f, 1f) : Vector2.zero;
                uv.Add(mark); uv.Add(mark); uv.Add(mark);
                List<int> t = tm[raidStyle ? (miniRaidLook ? RaidSlotFacing(RaidSlot(col), nn) : currentMat) : 0];
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector3 facing, Color32 col)
            {
                Tri(a, b, d, facing, col);
                Tri(a, d, e, facing, col);
            }

            public Mesh ToMesh(string name)
            {
                if (masonryStyle) return MWeldedMesh(this, name);
                var mesh = new Mesh { name = name };
                if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                if (!raidStyle || miniRaidLook) mesh.SetColors(c);
                mesh.SetUVs(0, uv);
                int slots = 1;
                for (int i = 1; i < tm.Length; i++) if (tm[i].Count > 0) slots = i + 1;
                if (miniRaidLook) slots = RaidSlots;   // every builder mesh of the raid look carries the same five slots
                mesh.subMeshCount = slots;
                for (int i = 0; i < slots; i++) mesh.SetTriangles(tm[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private struct Arch
        {
            public float uc, hw, spring;
            public Arch(float uc, float hw, float spring) { this.uc = uc; this.hw = hw; this.spring = spring; }
        }

        private struct Solid
        {
            public string name; public Vector3 min, max; public Quaternion? rotation;
        }

        // ------------------------------------------------------------------ build state

        private static System.Random rng;
        private static List<UnityEngine.Object> generated;
        private static List<Solid> solids;
        private static Material stoneMat, castMat, handsMat;
        /// <summary>Raid look: the same plan as plain flat masonry in the raid's own stone materials, no chamfers.</summary>
        private static bool raidStyle;
        private static int currentMat;

        private static float R(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }
        private static Vector3 V3(float x, float y, float z) { return new Vector3(x, y, z); }

        private static Color32 C(int r, int g, int b, int kind = 0) { return new Color32((byte)r, (byte)g, (byte)b, (byte)Mathf.RoundToInt(kind * 25.5f)); }

        private static readonly Color32[] Ashlar = { C(104, 104, 96), C(96, 96, 88), C(88, 88, 80), C(112, 112, 104), C(104, 104, 96), C(80, 80, 72), C(120, 120, 112) };
        private static readonly Color32[] Floor = { C(88, 88, 88), C(72, 72, 72), C(80, 80, 80), C(80, 88, 80), C(88, 96, 88), C(96, 96, 96), C(64, 72, 64) };
        private static readonly Color32[] Trim = { C(144, 136, 112), C(144, 136, 120), C(152, 136, 120), C(136, 128, 112), C(128, 120, 104) };
        private static readonly Color32[] Web = { C(80, 88, 80), C(80, 80, 80), C(72, 80, 72), C(88, 88, 80), C(72, 72, 72) };
        private static readonly Color32[] Niche = { C(72, 72, 66), C(64, 66, 60), C(80, 80, 72), C(60, 62, 58) };
        private static readonly Color32 Iron = C(72, 66, 58, 2);
        private static readonly Color32[] Moss = { C(70, 86, 62), C(62, 78, 58), C(78, 90, 70), C(58, 70, 54), C(72, 80, 66) };
        private static readonly Color32[] Grim = { C(138, 142, 130), C(126, 132, 122), C(148, 148, 136), C(120, 126, 118) };
        private static readonly Color32 Water = C(34, 84, 96, 2);
        private static readonly Color32 Ember = C(248, 200, 88, 4);
        private static readonly Color32 Oak = C(104, 64, 30, 1);

        private static Color32 Pick(Color32[] pal)
        {
            if (raidStyle) currentMat = ReferenceEquals(pal, Floor) ? 1 : (ReferenceEquals(pal, Web) ? 2 : 0);
            Color32 p = pal[rng.Next(pal.Length)];
            float k = R(0.94f, 1.06f);
            var picked = new Color32((byte)Mathf.Clamp(p.r * k, 0, 255), (byte)Mathf.Clamp(p.g * k, 0, 255), (byte)Mathf.Clamp(p.b * k, 0, 255), p.a);
            if (masonryStyle || miniRaidLook) MNotePick(pal, picked);
            return picked;
        }

        private static Color32 Shade(Color32 p, float k)
        {
            var shaded = new Color32((byte)Mathf.Clamp(p.r * k, 0, 255), (byte)Mathf.Clamp(p.g * k, 0, 255), (byte)Mathf.Clamp(p.b * k, 0, 255), p.a);
            if (masonryStyle || miniRaidLook) MNoteShade(p, shaded);
            return shaded;
        }

        // ------------------------------------------------------------------ faceted primitives

        /// <summary>One dressed stone face: a raised flat top with four chamfers falling back to the joint plane.</summary>
        private static void Tile(Geo g, Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector3 N, Color32 col, float bevel, float raise)
        {
            if (masonryStyle && !mDry && !masonryWallsOnly) { MTile(g, a, b, d, e, N, col); return; }
            if (raidStyle) { bevel = 0f; raise = 0f; }
            Vector3[] p = { a, b, d, e };
            var top = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                Vector3 prev = p[(i + 3) % 4] - p[i], next = p[(i + 1) % 4] - p[i];
                top[i] = p[i] + (prev.normalized + next.normalized) * bevel + N * raise;
            }
            g.Quad(top[0], top[1], top[2], top[3], N, col);
            Color32 side = Shade(col, 0.78f);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                g.Quad(p[i], p[j], top[j], top[i], N, side);
            }
        }

        /// <summary>
        /// Dressed masonry over a rectangle: courses along V, stones along U in running bond. Arched openings are
        /// left out course by course; their ragged edge is covered by the voussoirs of <see cref="Ring"/>.
        /// </summary>
        private static void Skin(Geo g, Vector3 o, Vector3 U, Vector3 V, Vector3 N, float w, float h, float tw, float th, Color32[] pal, Arch[] arches = null)
        {
            if (masonryStyle && !mDry && (!masonryWallsOnly || MIsStoneWall(N, pal)))
            {
                MDryRun(() => Skin(g, o, U, V, N, w, h, tw, th, pal, arches));
                MSkin(g, o, U, V, N, w, h, tw, th, pal, arches);
                return;
            }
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
                float start = 0f;
                for (int k = 0; k <= ex.Count; k++)
                {
                    float end = k < ex.Count ? Mathf.Min(ex[k].x, w) : w;
                    float s = start;
                    bool first = true;
                    while (s < end - 0.04f)
                    {
                        float len = tw * R(0.8f, 1.2f);
                        if (first && r % 2 == 1) len *= 0.5f;
                        first = false;
                        float e = s + len;
                        if (e > end - tw * 0.35f) e = end;
                        float bevel = Mathf.Min(0.03f, 0.2f * Mathf.Min(e - s, rh));
                        Tile(g, o + U * s + V * v0, o + U * e + V * v0, o + U * e + V * v1, o + U * s + V * v1, N, Pick(pal), bevel, R(0.012f, 0.04f));
                        s = e;
                    }
                    if (k < ex.Count) start = Mathf.Max(start, ex[k].y);
                }
            }
        }

        private static readonly int[][] HexFaces =
        {
            new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 1, 2, 6, 5 }, new[] { 2, 3, 7, 6 }, new[] { 3, 0, 4, 7 }
        };

        /// <summary>Flat-shaded hexahedron with chamfered edges (p0..3 one ring, p4..7 the opposite ring).</summary>
        private static void Hexa(Geo g, Vector3[] p, Color32 col, float bevel)
        {
            if (masonryStyle && !mDry && !masonryWallsOnly) { MHexa(g, p, col, bevel); return; }
            Vector3 c = Vector3.zero;
            for (int i = 0; i < 8; i++) c += p[i] / 8f;
            float shortest = float.MaxValue;
            foreach (int[] loop in HexFaces)
                for (int k = 0; k < 4; k++) shortest = Mathf.Min(shortest, (p[loop[k]] - p[loop[(k + 1) % 4]]).magnitude);
            bevel = raidStyle && !miniRaidLook ? 0f : Mathf.Min(bevel, shortest * 0.4f);
            if (bevel < 0.004f)
            {
                foreach (int[] loop in HexFaces)
                {
                    Vector3 fc = (p[loop[0]] + p[loop[1]] + p[loop[2]] + p[loop[3]]) / 4f;
                    g.Quad(p[loop[0]], p[loop[1]], p[loop[2]], p[loop[3]], fc - c, col);
                }
                return;
            }
            var q = new Vector3[6][];
            Color32 edge = Shade(col, 0.8f);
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
                g.Quad(q[f][loop[0]], q[f][loop[1]], q[f][loop[2]], q[f][loop[3]], fc - c, col);
            }
            for (int f = 0; f < 6; f++)
                for (int k = 0; k < 4; k++)
                {
                    int u = HexFaces[f][k], w = HexFaces[f][(k + 1) % 4];
                    for (int h = f + 1; h < 6; h++)
                        if (Array.IndexOf(HexFaces[h], u) >= 0 && Array.IndexOf(HexFaces[h], w) >= 0)
                            g.Quad(q[f][u], q[f][w], q[h][w], q[h][u], (p[u] + p[w]) / 2f - c, edge);
                }
            for (int vi = 0; vi < 8; vi++)
            {
                int a = -1, b = -1, d = -1;
                for (int f = 0; f < 6; f++)
                    if (Array.IndexOf(HexFaces[f], vi) >= 0)
                    {
                        if (a < 0) a = f; else if (b < 0) b = f; else d = f;
                    }
                g.Tri(q[a][vi], q[b][vi], q[d][vi], p[vi] - c, edge);
            }
        }

        private static void Box(Geo g, Vector3 min, Vector3 max, Color32 col, float bevel = -1f)
        {
            Vector3 s = max - min;
            if (bevel < 0f) bevel = Mathf.Min(0.04f, 0.18f * Mathf.Min(s.x, Mathf.Min(s.y, s.z)));
            if (masonryStyle && !mDry && !masonryWallsOnly) { MCoursedBox(g, min, max, col, bevel); return; }
            Hexa(g, new[]
            {
                V3(min.x, min.y, min.z), V3(max.x, min.y, min.z), V3(max.x, min.y, max.z), V3(min.x, min.y, max.z),
                V3(min.x, max.y, min.z), V3(max.x, max.y, min.z), V3(max.x, max.y, max.z), V3(min.x, max.y, max.z)
            }, col, bevel);
        }

        /// <summary>Voussoirs around an arched opening on a wall face, with a keystone and two impost blocks.</summary>
        private static void Ring(Geo g, Vector3 o, Vector3 U, Vector3 V, Vector3 N, Arch a, Color32[] pal, float width = 0.36f, float front = 0.06f, int n = 9)
        {
            if (masonryStyle && !mDry && !masonryWallsOnly)
            {
                MDryRun(() => Ring(g, o, U, V, N, a, pal, width, front, n));
                MRing(g, o, U, V, N, a, pal, width, front);
                return;
            }
            Vector3 Pt(float rad, float ang, float d) { return o + U * (a.uc + rad * Mathf.Cos(ang)) + V * (a.spring + rad * Mathf.Sin(ang)) + N * d; }
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * i / n, a1 = Mathf.PI * (i + 1) / n;
                bool key = i == n / 2;
                float ro = a.hw + width + (key ? 0.08f : 0f) + R(-0.02f, 0.03f);
                float f = front + (key ? 0.035f : 0f) + R(0f, 0.015f);
                if (miniRaidLook && !mDry)
                {
                    var stone = Pick(pal);
                    // The keystone stands proud of the ring. At each springing the impost
                    // still touches the original inside edge and the reveal.
                    CarvedWedge(g,Pt(a.hw,a0,-.03f),Pt(a.hw,a1,-.03f),Pt(ro,a1,-.03f),Pt(ro,a0,-.03f),
                        N, f + .044f, CutTint(stone), key ? GateRose : i % 2 == 0 ? GateLeaf : Limestone);
                    continue;
                }
                Hexa(g, new[]
                {
                    Pt(a.hw, a0, -0.03f), Pt(ro, a0, -0.03f), Pt(ro, a1, -0.03f), Pt(a.hw, a1, -0.03f),
                    Pt(a.hw, a0, f), Pt(ro, a0, f), Pt(ro, a1, f), Pt(a.hw, a1, f)
                }, Pick(pal), 0.025f);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 c0 = o + U * (a.uc + s * (a.hw + width * 0.5f)) + V * (a.spring - 0.09f);
                Vector3 hu = U * (width * 0.5f + 0.05f), hv = V * 0.09f;
                Hexa(g, new[]
                {
                    c0 - hu - hv - N * 0.03f, c0 + hu - hv - N * 0.03f, c0 + hu + hv - N * 0.03f, c0 - hu + hv - N * 0.03f,
                    c0 - hu - hv + N * (front + 0.03f), c0 + hu - hv + N * (front + 0.03f), c0 + hu + hv + N * (front + 0.03f), c0 - hu + hv + N * (front + 0.03f)
                }, Pick(pal), 0.02f);
            }
        }

        /// <summary>The inside of an opening: jambs and the curved soffit, going <paramref name="depth"/> back from the face.</summary>
        private static void Reveal(Geo g, Vector3 o, Vector3 U, Vector3 V, Vector3 N, Arch a, float depth, Color32[] pal, bool jambs = true, int n = 9)
        {
            if (jambs)
            {
                Skin(g, o + U * (a.uc - a.hw) - N * depth, N, V, U, depth, a.spring, depth, 0.45f, pal);
                Skin(g, o + U * (a.uc + a.hw) - N * depth, N, V, -U, depth, a.spring, depth, 0.45f, pal);
            }
            Vector3 P(float ang, float d) { return o + U * (a.uc + a.hw * Mathf.Cos(ang)) + V * (a.spring + a.hw * Mathf.Sin(ang)) - N * d; }
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * i / n, a1 = Mathf.PI * (i + 1) / n, am = (a0 + a1) / 2f;
                Vector3 inward = -(U * Mathf.Cos(am) + V * Mathf.Sin(am));
                Tile(g, P(a0, 0), P(a0, depth), P(a1, depth), P(a1, 0), inward, Pick(pal), 0.02f, 0.012f);
            }
        }

        /// <summary>Faceted barrel vault (half ellipse swept along <paramref name="axis"/>) with transverse ribs.</summary>
        private static void Vault(Geo g, Vector3 origin, Vector3 axis, float length, Vector3 across, float span, float rise, int n, Color32[] web, Color32[] ribPal, float[] ribs)
        {
            if (masonryStyle && !mDry && !masonryWallsOnly)
            {
                MDryRun(() => Vault(g, origin, axis, length, across, span, rise, n, web, ribPal, ribs));
                MVault(g, origin, axis, length, across, span, rise, n, web, ribPal, ribs);
                return;
            }
            float half = span / 2f;
            Vector3 In(float th) { return (across * (Mathf.Cos(th) / half) - Vector3.up * (Mathf.Sin(th) / rise)).normalized; }
            Vector3 P(float th, float t, float inset) { return origin + axis * t + across * (half - half * Mathf.Cos(th)) + Vector3.up * (rise * Mathf.Sin(th)) + In(th) * inset; }
            int pieces = Mathf.Max(1, Mathf.RoundToInt(length / 1.3f));
            for (int k = 0; k < n; k++)
            {
                float t0 = Mathf.PI * k / n, t1 = Mathf.PI * (k + 1) / n;
                Vector3 inward = In((t0 + t1) / 2f);
                for (int j = 0; j < pieces; j++)
                {
                    float s0 = length * j / pieces, s1 = length * (j + 1) / pieces;
                    Tile(g, P(t0, s0, 0), P(t0, s1, 0), P(t1, s1, 0), P(t1, s0, 0), inward, Pick(web), 0.03f, R(0.006f, 0.03f));
                }
            }
            if (ribs == null) return;
            foreach (float at in ribs)
                for (int k = 0; k < n; k++)
                {
                    float t0 = Mathf.PI * k / n, t1 = Mathf.PI * (k + 1) / n;
                    float d = 0.2f + R(0f, 0.03f);
                    Hexa(g, new[]
                    {
                        P(t0, at - 0.2f, -0.02f), P(t0, at + 0.2f, -0.02f), P(t1, at + 0.2f, -0.02f), P(t1, at - 0.2f, -0.02f),
                        P(t0, at - 0.2f, d), P(t0, at + 0.2f, d), P(t1, at + 0.2f, d), P(t1, at - 0.2f, d)
                    }, Pick(ribPal), 0.03f);
                }
        }

        private static void AddSolid(string name, Vector3 a, Vector3 b)
        {
            solids.Add(new Solid { name = name, min = Vector3.Min(a, b), max = Vector3.Max(a, b) });
        }

        // ------------------------------------------------------------------ the two-storey module

        /// <summary>
        /// Plan (metres): vestibule z -6..0, nave x -4..4 z 0.3..14 open through both storeys, stair of 16 risers
        /// from z 10.5 up to the upper floor at 3.2 m, galleries x 4..7 on both sides joined by a cross hall behind
        /// the stair, and an undercroft below the front of the left gallery.
        /// </summary>
        private static void Architecture(Geo g)
        {
            Vector3 X = Vector3.right, Z = Vector3.forward, Y = Vector3.up;

            // ---- floors
            Skin(g, V3(-2, 0, -6), X, Z, Y, 4f, 5.7f, 1.1f, 0.9f, Floor);
            Skin(g, V3(-1.4f, 0, -0.3f), X, Z, Y, 2.8f, 0.6f, 1.4f, 0.6f, Trim);
            Skin(g, V3(-4, 0, 0.3f), X, Z, Y, 8f, 13.7f, 1.1f, 0.9f, Floor);
            Skin(g, V3(-7, 0, 2.4f), X, Z, Y, 2.5f, 5.2f, 1.1f, 0.9f, Floor);
            Skin(g, V3(-4.5f, 0, 2.4f), X, Z, Y, 0.5f, 2.2f, 0.5f, 1.1f, Trim);
            Skin(g, V3(-7, GY, 0.3f), X, Z, Y, 3f, 19.7f, 1.1f, 0.9f, Floor);
            Skin(g, V3(4, GY, 0.3f), X, Z, Y, 3f, 19.7f, 1.1f, 0.9f, Floor);
            Skin(g, V3(-4, GY, 16.6f), X, Z, Y, 8f, 3.4f, 1.1f, 0.85f, Floor);
            Skin(g, V3(-4, GY, 14f), X, Z, Y, 2.5f, 2.6f, 1.1f, 0.87f, Floor);
            Skin(g, V3(1.5f, GY, 14f), X, Z, Y, 2.5f, 2.6f, 1.1f, 0.87f, Floor);
            AddSolid("Ground", V3(-8, -0.5f, -7), V3(8, 0, 21));

            // ---- vestibule
            var entry = new Arch(2f, 1.4f, 2.1f);
            Skin(g, V3(-2, 0, -6), Z, Y, X, 5.7f, 2.6f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(2, 0, -6), Z, Y, -X, 5.7f, 2.6f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(-2, 0, -6), X, Y, Z, 4f, 3.9f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(-2, 0, -0.3f), X, Y, -Z, 4f, 3.9f, 0.9f, 0.45f, Ashlar, new[] { entry });
            Ring(g, V3(-2, 0, -0.3f), X, Y, -Z, entry, Trim);
            Reveal(g, V3(-2, 0, -0.3f), X, Y, -Z, entry, 0.6f, Trim);
            Vault(g, V3(-2, 2.6f, -6), Z, 5.7f, X, 4f, 1.2f, 8, Web, Trim, new[] { 1.9f, 3.8f });
            AddSolid("Vestibule wall", V3(-2.6f, 0, -6.6f), V3(-2, 3.9f, -0.3f));
            AddSolid("Vestibule wall", V3(2, 0, -6.6f), V3(2.6f, 3.9f, -0.3f));
            AddSolid("Vestibule wall", V3(-2.6f, 0, -6.6f), V3(2.6f, 3.9f, -6));
            AddSolid("Vestibule roof", V3(-2.6f, 3.9f, -6.6f), V3(2.6f, 4.3f, -0.3f));

            // ---- front wall of the hall
            var entryIn = new Arch(4f, 1.4f, 2.1f);
            Skin(g, V3(-4, 0, 0.3f), X, Y, Z, 8f, 8.5f, 0.9f, 0.45f, Ashlar, new[] { entryIn });
            Ring(g, V3(-4, 0, 0.3f), X, Y, Z, entryIn, Trim);
            Skin(g, V3(-7, GY, 0.3f), X, Y, Z, 3f, 3.4f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(4, GY, 0.3f), X, Y, Z, 3f, 3.4f, 0.9f, 0.45f, Ashlar);
            AddSolid("Front wall", V3(-7.6f, 0, -0.3f), V3(-1.4f, 8.8f, 0.3f));
            AddSolid("Front wall", V3(1.4f, 0, -0.3f), V3(7.6f, 8.8f, 0.3f));
            AddSolid("Front lintel", V3(-1.4f, 3.3f, -0.3f), V3(1.4f, 8.8f, 0.3f));

            // ---- both long sides
            var lowerArch = new Arch(1.1f, 1.1f, 1.7f);
            var upperArch = new Arch(1.1f, 1.1f, 2.2f);
            foreach (float sx in new[] { -1f, 1f })
            {
                Vector3 In = V3(-sx, 0, 0), Out = V3(sx, 0, 0);
                float x4 = sx * 4f;

                // lower storey: blind arcade against the mass that carries the gallery
                Skin(g, V3(x4, 0, 0.3f), Z, Y, In, 1.3f, 3.0f, 0.9f, 0.45f, Ashlar);
                Box(g, V3(Mathf.Min(sx * 3.86f, sx * 4.02f), 3.0f, 0.3f), V3(Mathf.Max(sx * 3.86f, sx * 4.02f), 3.2f, 1.6f), Pick(Trim));
                for (int k = 0; k < 4; k++)
                {
                    float z0 = 2.4f + 3f * k;
                    bool door = sx < 0f && k == 0;
                    float depth = door ? 0.5f : 0.45f;
                    Vector3 o = V3(x4, 0, z0);
                    Skin(g, o, Z, Y, In, 2.2f, 3.0f, 0.9f, 0.45f, Ashlar, new[] { lowerArch });
                    Ring(g, o, Z, Y, In, lowerArch, Trim, 0.32f);
                    Reveal(g, o, Z, Y, In, lowerArch, depth, Trim);
                    Box(g, V3(Mathf.Min(sx * 3.86f, sx * 4.02f), 3.0f, z0), V3(Mathf.Max(sx * 3.86f, sx * 4.02f), 3.2f, z0 + 2.2f), Pick(Trim));
                    if (!door)
                    {
                        Skin(g, V3(sx * (4f + depth), 0, z0), Z, Y, In, 2.2f, 2.85f, 0.75f, 0.4f, Niche);
                        Skin(g, V3(sx > 0 ? 4f : -4f - depth, 0, z0), X, Z, Y, depth, 2.2f, depth, 1.1f, Trim);
                    }
                }

                // piers: the projecting lower half, then the free-standing gallery piers
                foreach (float zc in new[] { 2f, 5f, 8f, 11f, 14f, 17f })
                {
                    bool lower = zc < 14.5f;
                    // 0.1 m into the wall: the chamfered rear edges would otherwise leave a slit beside the wall face
                    float xa = Mathf.Min(sx * 3.8f, sx * 4.1f), xb = Mathf.Max(sx * 3.8f, sx * 4.1f);
                    float ua = Mathf.Min(sx * 3.8f, sx * 4.35f), ub = Mathf.Max(sx * 3.8f, sx * 4.35f);
                    if (lower)
                    {
                        Box(g, V3(xa - (sx > 0 ? 0.05f : 0f), 0, zc - 0.45f), V3(xb + (sx < 0 ? 0.05f : 0f), 0.3f, zc + 0.45f), Pick(Trim));
                        for (float y = 0.3f; y < 2.99f; y += 0.45f)
                            Box(g, V3(xa, y, zc - 0.4f), V3(xb, y + 0.45f, zc + 0.4f), Pick(rng.Next(3) == 0 ? Trim : Ashlar));
                        Box(g, V3(xa - (sx > 0 ? 0.05f : 0f), 3.0f, zc - 0.45f), V3(xb + (sx < 0 ? 0.05f : 0f), 3.2f, zc + 0.45f), Pick(Trim));
                    }
                    // gallery piers of stacked stones; the masonry rules keep them (owner, 1 Dec 2026: round turned columns
                    // were tried and rejected), each block eased like the walls
                    for (float y = GY; y < 5.19f; y += 0.5f)
                        Box(g, V3(ua, y, zc - 0.4f), V3(ub, y + 0.5f, zc + 0.4f), Pick(rng.Next(3) == 0 ? Trim : Ashlar));
                    Box(g, V3(ua - 0.05f, 5.2f, zc - 0.45f), V3(ub + 0.05f, 5.4f, zc + 0.45f), Pick(Trim));
                    for (float y = 5.4f; y < TOP - 0.01f; y += 0.6f)
                        Box(g, V3(ua, y, zc - 0.4f), V3(ub, y + 0.6f, zc + 0.4f), Pick(Ashlar));
                    AddSolid("Pier", V3(ua, lower ? 0f : GY, zc - 0.4f), V3(ub, TOP, zc + 0.4f));
                }

                // upper storey: open arcade with a parapet towards the nave
                float xn = sx * 3.9f, xg = sx * 4.2f;
                Skin(g, V3(xn, GY, 0.3f), Z, Y, In, 1.3f, 3.4f, 0.9f, 0.45f, Ashlar);
                Skin(g, V3(xg, GY, 0.3f), Z, Y, Out, 1.3f, 3.4f, 0.9f, 0.45f, Ashlar);
                Skin(g, V3(xn, GY, 19.6f), Z, Y, In, 0.4f, 3.4f, 0.4f, 0.45f, Ashlar);
                Skin(g, V3(xg, GY, 19.6f), Z, Y, Out, 0.4f, 3.4f, 0.4f, 0.45f, Ashlar);
                AddSolid("Arcade end", V3(xn, GY, 0.3f), V3(xg, TOP, 1.6f));
                for (int k = 0; k < 6; k++)
                {
                    float z0 = 2.4f + 3f * k;
                    Skin(g, V3(xn, GY, z0), Z, Y, In, 2.2f, 3.4f, 0.9f, 0.45f, Ashlar, new[] { upperArch });
                    Ring(g, V3(xn, GY, z0), Z, Y, In, upperArch, Trim, 0.3f);
                    Skin(g, V3(xg, GY, z0), Z, Y, Out, 2.2f, 3.4f, 0.9f, 0.45f, Ashlar, new[] { upperArch });
                    Ring(g, V3(xg, GY, z0), Z, Y, Out, upperArch, Trim, 0.3f);
                    Reveal(g, V3(xn, GY, z0), Z, Y, In, upperArch, 0.3f, Trim, false);
                    if (k < 4)
                    {
                        float pa = Mathf.Min(sx * 3.9f, sx * 4.1f), pb = Mathf.Max(sx * 3.9f, sx * 4.1f);
                        Box(g, V3(pa, GY, z0), V3(pb, GY + 0.92f, z0 + 2.2f), Pick(Ashlar));
                        Box(g, V3(pa - 0.04f, GY + 0.92f, z0), V3(pb + 0.04f, GY + 1.0f, z0 + 2.2f), Pick(Trim));
                        AddSolid("Parapet", V3(pa, GY, z0), V3(pb, GY + 1.0f, z0 + 2.2f));
                    }
                }

                // gallery shell
                Skin(g, V3(sx * 7f, GY, 0.3f), Z, Y, In, 19.7f, 3.4f, 0.9f, 0.45f, Ashlar);
                Skin(g, V3(sx > 0 ? 4.2f : -7f, TOP, 0.3f), X, Z, -Y, 2.8f, 19.7f, 1.4f, 0.95f, Web);
                AddSolid("Gallery wall", V3(sx * 7f, GY, 0.3f), V3(sx * 7.6f, 8.8f, 20.6f));
            }

            // ---- back wall, the mass behind the nave and the stair
            Skin(g, V3(-7, GY, 20), X, Y, -Z, 14f, 5.4f, 0.9f, 0.45f, Ashlar);
            AddSolid("Back wall", V3(-7.6f, GY, 20), V3(7.6f, 8.8f, 20.6f));
            Skin(g, V3(-4, 0, 14), X, Y, -Z, 2.5f, 3.0f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(1.5f, 0, 14), X, Y, -Z, 2.5f, 3.0f, 0.9f, 0.45f, Ashlar);
            Box(g, V3(-4, 3.0f, 13.86f), V3(-1.5f, 3.2f, 14.02f), Pick(Trim));
            Box(g, V3(1.5f, 3.0f, 13.86f), V3(4, 3.2f, 14.02f), Pick(Trim));
            Skin(g, V3(-1.5f, 0, 14), Z, Y, X, 2.6f, GY, 0.9f, 0.4f, Ashlar);
            Skin(g, V3(1.5f, 0, 14), Z, Y, -X, 2.6f, GY, 0.9f, 0.4f, Ashlar);
            AddSolid("Left mass", V3(-7.6f, 0, 0.3f), V3(-4, GY, 2.4f));
            AddSolid("Left mass", V3(-7.6f, 0, 2.4f), V3(-7, GY, 7.6f));
            AddSolid("Left mass", V3(-7.6f, 0, 7.6f), V3(-4, GY, 20.6f));
            AddSolid("Undercroft wall", V3(-4.5f, 0, 4.5f), V3(-4, GY, 7.6f));
            AddSolid("Undercroft lintel", V3(-4.5f, 2.6f, 2.4f), V3(-4, GY, 4.6f));
            AddSolid("Undercroft ceiling", V3(-7, 2.9f, 2.4f), V3(-4.5f, GY, 7.6f));
            AddSolid("Right mass", V3(4, 0, 0.3f), V3(7.6f, GY, 20.6f));
            AddSolid("Back mass", V3(-4, 0, 14), V3(-1.5f, GY, 20.6f));
            AddSolid("Back mass", V3(1.5f, 0, 14), V3(4, GY, 20.6f));
            AddSolid("Back mass", V3(-1.5f, 0, 16.6f), V3(1.5f, GY, 20.6f));

            for (int i = 0; i < 16; i++)
            {
                // starts at 10.6: no 1 m nav cell centre falls on a joint between treads or on the first, 0.2 m tread
                float z = 10.6f + 0.375f * i;
                Box(g, V3(-1.5f, 0.2f * i, z), V3(1.5f, 0.2f * (i + 1), z + 0.41f), Pick(Trim), 0.02f);
                // one column per tread: nested boxes would let the nav bake stand a monster inside a higher step
                AddSolid("Stair", V3(-1.5f, 0, z), V3(1.5f, 0.2f * (i + 1), z + 0.375f));
            }
            foreach (float sx in new[] { -1f, 1f })
            {
                float xa = Mathf.Min(sx * 1.5f, sx * 1.9f), xb = Mathf.Max(sx * 1.5f, sx * 1.9f);
                Box(g, V3(xa - 0.05f, 0, 10.25f), V3(xb + 0.05f, 1.5f, 10.6f), Pick(Trim));
                Box(g, V3(xa - 0.09f, 1.5f, 10.21f), V3(xb + 0.09f, 1.62f, 10.64f), Pick(Trim));
                AddSolid("Newel", V3(xa - 0.05f, 0, 10.25f), V3(xb + 0.05f, 1.62f, 10.6f));
                for (int j = 0; j < 5; j++)
                {
                    float z0 = 10.6f + 0.68f * j;
                    float top = Mathf.Min(GY + 1.0f, 0.2f * Mathf.Ceil(0.68f * (j + 1) / 0.375f) + 0.9f);
                    Box(g, V3(xa, 0, z0), V3(xb, top, z0 + 0.68f), Pick(Ashlar));
                    Box(g, V3(xa - 0.04f, top, z0), V3(xb + 0.04f, top + 0.1f, z0 + 0.68f), Pick(Trim));
                    AddSolid("Stair wall", V3(xa, 0, z0), V3(xb, top + 0.1f, z0 + 0.68f));
                }
                // parapets of the upper floor: over the nave and along the stair well
                float fa = Mathf.Min(sx * 1.5f, sx * 3.8f), fb = Mathf.Max(sx * 1.5f, sx * 3.8f);
                Box(g, V3(fa, GY, 13.9f), V3(fb, GY + 0.92f, 14.1f), Pick(Ashlar));
                Box(g, V3(fa, GY + 0.92f, 13.86f), V3(fb, GY + 1.0f, 14.14f), Pick(Trim));
                AddSolid("Parapet", V3(fa, GY, 13.9f), V3(fb, GY + 1.0f, 14.1f));
                float wa = Mathf.Min(sx * 1.6f, sx * 1.8f), wb = Mathf.Max(sx * 1.6f, sx * 1.8f);
                Box(g, V3(wa, GY, 14.1f), V3(wb, GY + 0.92f, 16.6f), Pick(Ashlar));
                Box(g, V3(wa - 0.04f, GY + 0.92f, 14.1f), V3(wb + 0.04f, GY + 1.0f, 16.64f), Pick(Trim));
                AddSolid("Parapet", V3(wa, GY, 14.1f), V3(wb, GY + 1.0f, 16.6f));
            }

            // ---- undercroft below the left gallery
            Skin(g, V3(-7, 0, 2.4f), Z, Y, X, 5.2f, 2.9f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(-7, 0, 2.4f), X, Y, Z, 2.5f, 2.9f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(-7, 0, 7.6f), X, Y, -Z, 2.5f, 2.9f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(-4.5f, 0, 2.4f), Z, Y, -X, 5.2f, 2.9f, 0.9f, 0.45f, Ashlar, new[] { lowerArch });
            Skin(g, V3(-7, 2.9f, 2.4f), X, Z, -Y, 2.5f, 5.2f, 1.25f, 0.9f, Web);

            // ---- the great vault over the nave, the stair and the cross hall
            Vault(g, V3(-3.9f, TOP, 0.3f), Z, 19.7f, X, 7.8f, 1.8f, 12, Web, Trim, new[] { 1.7f, 4.7f, 7.7f, 10.7f, 13.7f, 16.7f });
            // chain of the corona
            Box(g, V3(-0.025f, 6.0f, 6.475f), V3(0.025f, 8.4f, 6.525f), Iron, 0f);
        }

        // ------------------------------------------------------------------ study props

        // Harvested candles have zero UVs and duplicated vertices at every hard edge.
        // Flood each connected flame, keeping the base ring fixed to the wax.
        private static void MarkCandleFlames(Geo g)
        {
            var indices = g.tm[RaidFlameSlot];
            var adjacent = new Dictionary<Vector3, List<int>>();
            foreach (int i in indices)
            {
                if (g.uv[i] != Vector2.zero) continue;
                if (!adjacent.TryGetValue(g.v[i], out var group)) adjacent[g.v[i]] = group = new List<int>();
                group.Add(i);
            }
            var stack = new Stack<int>();
            var verts = new List<int>();
            foreach (int start in indices)
            {
                if (!adjacent.ContainsKey(g.v[start])) continue;
                var bounds = new Bounds(g.v[start], Vector3.zero);
                verts.Clear();
                stack.Push(start);
                while (stack.Count > 0)
                {
                    Vector3 point = g.v[stack.Pop()];
                    if (!adjacent.TryGetValue(point, out var group)) continue;
                    adjacent.Remove(point);
                    bounds.Encapsulate(point);
                    foreach (int i in group)
                    {
                        verts.Add(i);
                        int tri = i - i % 3;
                        for (int j = tri; j < tri + 3; ++j) stack.Push(j);
                    }
                }
                if (bounds.size.y < .03f) continue;
                // Reserve phases below -50 for tall harvested tongues.
                float seed = -64f - Mathf.Repeat(bounds.center.x * 31f + bounds.center.z * 17f, 6.283185f);
                foreach (int i in verts)
                    g.uv[i] = new Vector2(Mathf.InverseLerp(bounds.min.y + .006f, bounds.max.y, g.v[i].y), seed);
            }
        }

        /// <summary>Cuts one prop out of a merged study mesh, moves <paramref name="pivot"/> to the origin and turns it.</summary>
        private static Mesh Harvest(string name, Mesh src, Vector3 centre, Vector3 size, Vector3 pivot, float yaw)
        {
            Vector3[] v = src.vertices, nrm = src.normals;
            Color32[] col = src.colors32;
            Vector2[] uv = src.uv;
            int[] tr = src.triangles;
            var bounds = new Bounds(centre, size + Vector3.one * 0.06f);
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            var g = new Geo();
            for (int t = 0; t < tr.Length; t += 3)
            {
                if (!bounds.Contains(v[tr[t]]) || !bounds.Contains(v[tr[t + 1]]) || !bounds.Contains(v[tr[t + 2]])) continue;
                int slot = miniRaidLook ? (col.Length > 0 ? RaidSlotOfColour(col[tr[t]]) : RaidPropSlot) : 0;
                for (int k = 0; k < 3; k++)
                {
                    int i = tr[t + k];
                    g.tm[slot].Add(g.v.Count);
                    g.v.Add(q * (v[i] - pivot));
                    g.n.Add(q * nrm[i]);
                    g.c.Add(col[i]);
                    g.uv.Add(uv[i]);
                }
            }
            if (miniRaidLook) MarkCandleFlames(g);
            MRestoneHarvest(g);
            Mesh mesh = g.ToMesh(name);
            generated.Add(mesh);
            return mesh;
        }

        private static GameObject Prop(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, float scale = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private static Mesh StudyMesh(string file) { return AssetDatabase.LoadAssetAtPath<Mesh>(Study + "/" + file + ".asset"); }

        /// <summary>The study's props, cut once out of its merged meshes and shared by every module.</summary>
        private sealed class Kit
        {
            public Mesh sarcA, sarcB, sarcC, plinth, brazier, sconce, relief, windowBack, windowSide, inlayBig, inlaySmall, corona, coffer, standard, warrior, archer;
        }

        private static Kit LoadKit()
        {
            Mesh votives = StudyMesh("Geometry/07_Reliquaries_and_votives"), fires = StudyMesh("Geometry/15_Sconce_and_braziers"), reliefs = StudyMesh("Geometry/16_Nave_reliefs_and_corona");
            Mesh Floored(string n, Mesh src, Vector3 c, Vector3 s) { return Harvest(n, src, c, s, V3(c.x, c.y - s.y / 2f, c.z), 0f); }
            Mesh Walled(string n, Mesh src, Vector3 c, Vector3 s) { return Harvest(n, src, c, s, V3(c.x, c.y, c.z + s.z / 2f), 0f); }
            Mesh cofferSrc = StudyMesh("Geometry/09_Gilt_offering_coffer"), standardSrc = StudyMesh("Geometry/08_Standard_of_the_sun");
            return new Kit
            {
                sarcA = Floored("Sarcophagus_A", votives, V3(-0.85f, 0.71f, 8.42f), V3(1.57f, 1.42f, 0.95f)),
                sarcB = Floored("Sarcophagus_B", votives, V3(-4.00f, 0.72f, 9.26f), V3(2.06f, 1.51f, 1.29f)),
                sarcC = Floored("Sarcophagus_C", votives, V3(-4.43f, 0.74f, 1.83f), V3(1.57f, 1.53f, 0.95f)),
                plinth = Floored("Plinth", votives, V3(1.39f, 0.07f, 3.36f), V3(1.07f, 0.20f, 1.03f)),
                brazier = Floored("Brazier", fires, V3(-2.81f, 1.02f, 4.88f), V3(0.49f, 2.03f, 0.51f)),
                sconce = Walled("Sconce", fires, V3(1.54f, 1.61f, 15.79f), V3(1.38f, 0.40f, 0.31f)),
                relief = Walled("Memorial_relief", reliefs, V3(-0.53f, 2.05f, 10.01f), V3(1.46f, 1.94f, 0.37f)),
                windowBack = Walled("Leaded_window", reliefs, V3(2.20f, 2.81f, 16.35f), V3(1.48f, 1.79f, 0.31f)),
                windowSide = Harvest("Leaded_window_wide", reliefs, V3(4.87f, 2.27f, 7.30f), V3(0.48f, 2.71f, 2.87f), V3(4.87f + 0.24f, 2.27f, 7.30f), -90f),
                inlayBig = Floored("Sun_inlay_large", reliefs, V3(-0.99f, 0.01f, 2.78f), V3(1.68f, 0.04f, 1.68f)),
                inlaySmall = Floored("Sun_inlay_small", reliefs, V3(-0.99f, 0.01f, 6.62f), V3(1.26f, 0.04f, 1.26f)),
                corona = Harvest("Candle_corona", reliefs, V3(-1.20f, 3.74f, 5.72f), V3(1.74f, 1.72f, 1.65f), V3(-1.20f, 3.74f, 5.72f), 0f),
                coffer = Floored("Gilt_coffer", cofferSrc, V3(1.65f, 0.65f, 3.14f), V3(1.15f, 1.11f, 0.89f)),
                standard = Walled("Standard_of_the_sun", standardSrc, V3(2.08f, 2.50f, 3.41f), V3(1.58f, 1.85f, 0.14f)),
                warrior = StudyMesh("Cast/Warrior"),
                archer = StudyMesh("Cast/Archer")
            };
        }

        private static void Props(Transform parent)
        {
            Kit k = LoadKit();
            Mesh sarcA = k.sarcA, sarcB = k.sarcB, sarcC = k.sarcC, plinth = k.plinth, brazier = k.brazier, sconce = k.sconce, relief = k.relief;
            Mesh windowBack = k.windowBack, windowSide = k.windowSide, inlayBig = k.inlayBig, inlaySmall = k.inlaySmall, corona = k.corona;
            Mesh coffer = k.coffer, standard = k.standard, warrior = k.warrior, archer = k.archer;

            Quaternion faceX = Quaternion.Euler(0, 90, 0), intoLeft = Quaternion.LookRotation(Vector3.left), intoRight = Quaternion.LookRotation(Vector3.right);

            if (!masonryStyle) // masonry rules: the low-poly crypt's tombs stand in these bays (MasonryTombsAndRubble)
            {
                Prop(parent, "Sarcophagus (right bay 1)", sarcA, stoneMat, V3(3.3f, 0, 3.5f), faceX);
                AddSolid("Sarcophagus", V3(2.82f, 0, 2.72f), V3(3.78f, 1.1f, 4.28f));
                Prop(parent, "Sarcophagus (left bay 2)", sarcC, stoneMat, V3(-3.3f, 0, 6.5f), faceX);
                AddSolid("Sarcophagus", V3(-3.78f, 0, 5.72f), V3(-2.82f, 1.1f, 7.28f));
                Prop(parent, "Sarcophagus (right bay 3)", sarcB, stoneMat, V3(3.15f, 0, 9.3f), faceX);
                AddSolid("Sarcophagus", V3(2.5f, 0, 8.27f), V3(3.8f, 1.15f, 10.33f));
            }

            Prop(parent, "Memorial (right bay 2)", relief, stoneMat, V3(4.45f, 1.45f, 6.5f), intoRight);
            Prop(parent, "Memorial (left bay 3)", relief, stoneMat, V3(-4.45f, 1.45f, 9.5f), intoLeft);
            Prop(parent, "Memorial (left bay 4)", relief, stoneMat, V3(-4.45f, 1.45f, 12.5f), intoLeft);
            Prop(parent, "Memorial (right bay 4)", relief, stoneMat, V3(4.45f, 1.45f, 12.5f), intoRight);

            Prop(parent, "Great window", windowBack, stoneMat, V3(0, 5.75f, 20f), Quaternion.identity, 2.2f);
            Prop(parent, "Gallery window (left)", windowSide, stoneMat, V3(-7f, 4.9f, 9.5f), intoLeft);
            Prop(parent, "Gallery window (right)", windowSide, stoneMat, V3(7f, 4.9f, 6.5f), intoRight);

            Prop(parent, "Sun inlay", inlayBig, stoneMat, V3(0, 0.035f, 6.5f), Quaternion.identity);
            Prop(parent, "Sun inlay (entry)", inlaySmall, stoneMat, V3(0, 0.035f, 2.3f), Quaternion.identity);
            Prop(parent, "Candle corona", corona, stoneMat, V3(0, 5.2f, 6.5f), Quaternion.identity);

            foreach (float sx in new[] { -1f, 1f })
            {
                Prop(parent, "Brazier", brazier, stoneMat, V3(sx * 2.7f, 0, 9.9f), Quaternion.identity);
                AddSolid("Brazier", V3(sx * 2.7f - 0.25f, 0, 9.65f), V3(sx * 2.7f + 0.25f, 1.3f, 10.15f));
                Prop(parent, "Standard", standard, stoneMat, V3(sx * 2.95f, 1.8f, 13.97f), Quaternion.identity);
                Prop(parent, "Effigy plinth", plinth, stoneMat, V3(sx * 2.95f, 0, 12.6f), Quaternion.identity);
                AddSolid("Effigy", V3(sx * 2.95f - 0.5f, 0, 12.1f), V3(sx * 2.95f + 0.5f, 1.9f, 14f)); // up to the wall: no pocket behind it that monsters cannot reach
            }
            Prop(parent, "Effigy of the delver", warrior, castMat, V3(-2.95f, 0.2f, 12.6f), Quaternion.identity); // the cast models face -Z
            Prop(parent, "Effigy of the archer", archer, castMat, V3(2.95f, 0.2f, 12.6f), Quaternion.identity);

            Prop(parent, "Sconce (vestibule)", sconce, stoneMat, V3(2f, 2.0f, -3f), intoRight);
            Prop(parent, "Sconce (left gallery)", sconce, stoneMat, V3(-7f, 5.0f, 15f), intoLeft);
            Prop(parent, "Sconce (right gallery)", sconce, stoneMat, V3(7f, 5.0f, 12f), intoRight);
            Prop(parent, "Sconce (undercroft)", sconce, stoneMat, V3(-7f, 1.95f, 5f), intoLeft);

            Prop(parent, "Coffer plinth", plinth, stoneMat, V3(-5.75f, 0, 6.85f), Quaternion.identity);
            Prop(parent, "Gilt coffer", coffer, stoneMat, V3(-5.75f, 0.2f, 6.85f), Quaternion.identity);
            AddSolid("Coffer", V3(-6.33f, 0, 6.4f), V3(-5.17f, 1.1f, 7.3f));
        }

        // ------------------------------------------------------------------ raid-style dressing

        private static Light RaidLight(Transform parent, string name, Vector3 pos, Color color, float intensity, float range, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowBias = 0.05f;
            l.shadowNormalBias = 0.3f;
            l.shadowNearPlane = 0.45f;
            return l;
        }

        /// <summary>The same furnishing as the study version, with the raid's placeholder props and its fire palette.</summary>
        private static void RaidDressing(Transform parent, Transform lights)
        {
            Color fire = new Color(1f, 0.66f, 0.30f), candle = new Color(1f, 0.70f, 0.36f), ghost = new Color(0.52f, 0.68f, 1f);
            GameObject Put(string prefab, Vector3 pos, float yaw)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(RaidProps + "/" + prefab + ".prefab");
                if (asset == null) { Debug.LogWarning("[CryptDemo] missing raid prop " + prefab); return null; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
                return go;
            }

            Put("PH_Sarcophagus", V3(3.15f, 0, 3.5f), 90f);
            AddSolid("Sarcophagus", V3(2.55f, 0, 2.27f), V3(3.75f, 1.1f, 4.73f));
            Put("PH_SkullCandles", V3(3.15f, 1.11f, 3.5f), 20f);
            RaidLight(lights, "Candles_Sarcophagus", V3(3.15f, 1.55f, 3.5f), candle, 2.5f, 5f, false);
            Put("PH_Sarcophagus", V3(-3.15f, 0, 6.5f), 90f);
            AddSolid("Sarcophagus", V3(-3.75f, 0, 5.27f), V3(-2.55f, 1.1f, 7.73f));
            Put("PH_Sarcophagus", V3(3.15f, 0, 8.2f), 90f);
            AddSolid("Sarcophagus", V3(2.55f, 0, 6.97f), V3(3.75f, 1.1f, 9.43f));
            Put("PH_CandleCluster", V3(4.2f, 0, 6.5f), 0f);
            Put("PH_CandleCluster", V3(-4.2f, 0, 9.5f), 0f);
            Put("PH_CandleCluster", V3(-4.2f, 0, 12.5f), 0f);
            Put("PH_CandleCluster", V3(4.2f, 0, 12.5f), 0f);
            Put("PH_Rug", V3(0, 0.01f, 6.5f), 90f);

            Put("PH_Chandelier_Hanging", V3(0, 6.2f, 6.5f), 0f);
            RaidLight(lights, "Chandelier", V3(0, 5.2f, 6.5f), candle, 9f, 12f, true);
            foreach (float sx in new[] { -1f, 1f })
            {
                Put("PH_IronBrazier", V3(sx * 2.7f, 0, 9.9f), 0f);
                AddSolid("Brazier", V3(sx * 2.7f - 0.38f, 0, 9.52f), V3(sx * 2.7f + 0.38f, 1.06f, 10.28f));
                RaidLight(lights, "Brazier", V3(sx * 2.7f, 1.5f, 9.9f), fire, 12f, 12f, true);
                Put("PH_Banner_Wall", V3(sx * 2.95f, 0, 13.98f), 180f);
                Put("PH_RobedStatue", V3(sx * 2.95f, 0, 12.6f), 180f);
                AddSolid("Statue", V3(sx * 2.95f - 0.57f, 0, 12.03f), V3(sx * 2.95f + 0.57f, 2.6f, 14f));
                // cold fire at the head of the stair stands in for the study's great window
                Put("PH_IronBrazier", V3(sx * 3.0f, GY, 19.4f), 0f);
                AddSolid("Brazier", V3(sx * 3.0f - 0.38f, GY, 19.02f), V3(sx * 3.0f + 0.38f, GY + 1.06f, 19.78f));
                RaidLight(lights, "GhostBrazier", V3(sx * 3.0f, GY + 1.5f, 19.4f), ghost, 10f, 13f, true);
                RaidLight(lights, "GhostFill_Gallery", V3(sx * 6.3f, 5.0f, sx < 0 ? 9.5f : 6.5f), ghost, 3f, 8f, false);
            }

            // the nave braziers are hidden from the stair by its side walls: a cold fill keeps the treads readable
            RaidLight(lights, "GhostFill_Stair", V3(0, 5.4f, 14.5f), ghost, 4f, 11f, false);
            (Vector3 p, float yaw)[] lamps =
            {
                (V3(2f, 0, -3f), -90f), (V3(-7f, GY, 15f), 90f), (V3(7f, GY, 12f), -90f), (V3(-7f, 0, 5f), 90f),
                (V3(-7f, GY, 6f), 90f), (V3(7f, GY, 17f), -90f)
            };
            foreach (var lamp in lamps)
            {
                Put("PH_OilLamp_Wall", lamp.p, lamp.yaw);
                Vector3 outward = Quaternion.Euler(0, lamp.yaw, 0) * Vector3.forward;
                RaidLight(lights, "OilLamp", lamp.p + outward * 0.35f + Vector3.up * 1.95f, fire, 4.5f, 7f, false);
            }
        }

        // ------------------------------------------------------------------ lamps

        private static CryptDemoLamps Lamps(Transform parent)
        {
            var go = new GameObject("Lamps");
            go.transform.SetParent(parent, false);
            var lamps = go.AddComponent<CryptDemoLamps>();
            Vector3 hallMin = V3(-7.4f, -0.4f, 0f), hallMax = V3(7.4f, 8.8f, 20.4f);
            Vector3 cryptMin = V3(-7.3f, -0.4f, 2.1f), cryptMax = V3(-3.6f, 3.1f, 7.9f);
            Vector3 vestMin = V3(-2.4f, -0.4f, -6.4f), vestMax = V3(2.4f, 4.2f, 0.6f);
            CryptLightingData.Lamp L(Vector3 p, Vector3 tint, float falloff, float flicker, Vector3 mn, Vector3 mx)
            {
                return new CryptLightingData.Lamp { position = p, tint = tint, falloff = falloff, flicker = flicker, boxMin = mn, boxMax = mx };
            }
            Vector3 candle = V3(1.45f, 0.88f, 0.38f), fire = V3(2.86f, 1.48f, 0.59f);
            lamps.lamps = new[]
            {
                L(V3(0, 5.0f, 6.5f), V3(2.07f, 1.24f, 0.53f), 0.30f, 2f, hallMin, hallMax),
                L(V3(-2.7f, 2.0f, 9.9f), fire, 0.54f, 4f, hallMin, hallMax),
                L(V3(2.7f, 2.0f, 9.9f), fire, 0.54f, 5.3f, hallMin, hallMax),
                L(V3(0, 6.4f, 19.7f), V3(0.24f, 1.29f, 1.61f), 0.12f, 0f, hallMin, hallMax),
                L(V3(0, 3.6f, 15.2f), V3(0.12f, 0.73f, 0.87f), 0.30f, 0f, hallMin, hallMax),
                L(V3(-6.5f, 5.0f, 9.5f), V3(0.35f, 0.75f, 1.0f), 0.45f, 0f, hallMin, hallMax),
                L(V3(6.5f, 5.0f, 6.5f), V3(0.35f, 0.75f, 1.0f), 0.45f, 0f, hallMin, hallMax),
                L(V3(-6.6f, 5.2f, 15f), candle, 0.66f, 2.7f, hallMin, hallMax),
                L(V3(6.6f, 5.2f, 12f), candle, 0.66f, 3.9f, hallMin, hallMax),
                L(V3(3.3f, 1.7f, 3.5f), V3(1.0f, 0.6f, 0.25f), 0.9f, 1.9f, hallMin, hallMax),
                L(V3(-6.6f, 2.1f, 5f), candle, 0.66f, 6.1f, cryptMin, cryptMax),
                L(V3(-5.75f, 1.0f, 6.2f), V3(0.73f, 0.39f, 0.18f), 0.8f, 0f, cryptMin, cryptMax),
                L(V3(1.7f, 2.2f, -3f), V3(1.2f, 0.72f, 0.3f), 0.7f, 7.7f, vestMin, vestMax)
            };
            lamps.pools = new[]
            {
                new CryptLightingData.Pool { centre = V3(-2.7f, 2.1f, 9.9f), radii = V3(1.12f, 1.32f, 1.12f), strength = 0.23f, flicker = 4f },
                new CryptLightingData.Pool { centre = V3(2.7f, 2.1f, 9.9f), radii = V3(1.12f, 1.32f, 1.12f), strength = 0.23f, flicker = 5.3f },
                new CryptLightingData.Pool { centre = V3(0, 5.3f, 6.5f), radii = V3(1.5f, 0.8f, 1.5f), strength = 0.125f, flicker = 2f }
            };
            lamps.shafts = new[]
            {
                new CryptLightingData.Shaft { centre = V3(0, 4.3f, 15.8f), radii = V3(1.3f, 0.7f, 3.6f), slope = new Vector2(0f, 0.5f), strength = 0.20f },
                new CryptLightingData.Shaft { centre = V3(-5.6f, 4.6f, 9.5f), radii = V3(1.6f, 0.45f, 0.65f), slope = new Vector2(-0.47f, 0f), strength = 0.22f },
                new CryptLightingData.Shaft { centre = V3(5.6f, 4.6f, 6.5f), radii = V3(1.6f, 0.45f, 0.65f), slope = new Vector2(0.47f, 0f), strength = 0.22f }
            };
            return FinishLamps(go, lamps);
        }

        /// <summary>The raid's own URP-lit objects (dropped loot, effects) get a plain point light next to every lamp.</summary>
        private static CryptDemoLamps FinishLamps(GameObject go, CryptDemoLamps lamps)
        {
            for (int i = 0; i < lamps.lamps.Length; i++)
            {
                var lg = new GameObject("URP light " + i);
                lg.transform.SetParent(go.transform, false);
                lg.transform.position = lamps.lamps[i].position;
                var light = lg.AddComponent<Light>();
                light.type = LightType.Point;
                Vector3 tint = lamps.lamps[i].tint;
                float peak = Mathf.Max(tint.x, Mathf.Max(tint.y, tint.z));
                light.color = new Color(tint.x / peak, tint.y / peak, tint.z / peak);
                light.intensity = 3f * peak;
                light.range = 9f;
                light.shadows = LightShadows.None;
            }
            return lamps;
        }

        // ------------------------------------------------------------------ the cloister court module

        /// <summary>Ring of n blocks between two radii at the bottom and at the top: a drum, a basin wall, a flared bowl.</summary>
        private static void Drum(Geo g, Vector3 c, float in0, float out0, float y0, float in1, float out1, float y1, int n, Color32[] pal, bool oneColour = false, float bevel = 0.02f)
        {
            Color32 col = Pick(pal);
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * 2f * (i + 0.5f) / n, a1 = Mathf.PI * 2f * (i + 1.5f) / n;
                Vector3 P(float r, float a, float y) { return c + new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a)); }
                Hexa(g, new[]
                {
                    P(in0, a0, y0), P(out0, a0, y0), P(out0, a1, y0), P(in0, a1, y0),
                    P(in1, a0, y1), P(out1, a0, y1), P(out1, a1, y1), P(in1, a1, y1)
                }, oneColour ? col : Pick(pal), bevel);
            }
        }

        /// <summary>Flat n-sided disc facing <paramref name="facing"/>.</summary>
        private static void Disc(Geo g, Vector3 c, Vector3 u, Vector3 v, float r, int n, Vector3 facing, Color32 col)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * 2f * (i + 0.5f) / n, a1 = Mathf.PI * 2f * (i + 1.5f) / n;
                g.Tri(c, c + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * r, c + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * r, facing, col);
            }
        }

        /// <summary>Square, tapered limb between two points.</summary>
        private static void Limb(Geo g, Vector3 a, Vector3 b, float ra, float rb, Color32 col, float bevel = 0.012f)
        {
            Vector3 d = (b - a).normalized;
            Vector3 u = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(d, u);
            Hexa(g, new[]
            {
                a - u * ra - v * ra, a + u * ra - v * ra, a + u * ra + v * ra, a - u * ra + v * ra,
                b - u * rb - v * rb, b + u * rb - v * rb, b + u * rb + v * rb, b - u * rb + v * rb
            }, col, bevel);
        }

        /// <summary>Octagonal column on a square base, with a flared capital under a square abacus at 2.4 m.</summary>
        private static void Column(Geo g, float x, float z)
        {
            Vector3 c = V3(x, 0, z);
            Box(g, V3(x - 0.31f, 0.04f, z - 0.31f), V3(x + 0.31f, 0.48f, z + 0.31f), Pick(Trim));
            Drum(g, c, 0f, 0.27f, 0.48f, 0f, 0.25f, 1.05f, 8, Ashlar, true);
            Drum(g, c, 0f, 0.25f, 1.05f, 0f, 0.24f, 1.6f, 8, Ashlar, true);
            Drum(g, c, 0f, 0.24f, 1.6f, 0f, 0.235f, 2.1f, 8, Ashlar, true);
            Drum(g, c, 0f, 0.24f, 2.1f, 0f, 0.37f, 2.25f, 8, Trim, true);
            Box(g, V3(x - 0.39f, 2.25f, z - 0.39f), V3(x + 0.39f, 2.4f, z + 0.39f), Pick(Trim));
            AddSolid("Column", V3(x - 0.2f, 0, z - 0.2f), V3(x + 0.2f, 2.4f, z + 0.2f));
        }

        /// <summary>Crouching winged gargoyle on a corbel. Local frame: +Z out of the wall, origin on the wall face at the seat.</summary>
        private static void Gargoyle(Geo g, Matrix4x4 m)
        {
            Vector3 L(float x, float y, float z) { return m.MultiplyPoint3x4(new Vector3(x, y, z)); }
            void Slab(float z0, float lo0, float hi0, float w0, float z1, float lo1, float hi1, float w1, Color32 col, float bevel = 0.02f)
            {
                Hexa(g, new[]
                {
                    L(-w0, lo0, z0), L(w0, lo0, z0), L(w0, hi0, z0), L(-w0, hi0, z0),
                    L(-w1, lo1, z1), L(w1, lo1, z1), L(w1, hi1, z1), L(-w1, hi1, z1)
                }, col, bevel);
            }
            Color32 body = Pick(Grim), dark = Shade(body, 0.86f);
            Slab(-0.05f, -0.34f, 0f, 0.27f, 0.56f, -0.12f, 0f, 0.21f, Pick(Trim));     // corbel
            Slab(0f, 0f, 0.64f, 0.31f, 0.76f, 0.1f, 0.6f, 0.24f, body);                // haunches and back
            Slab(0.68f, 0.2f, 0.68f, 0.2f, 1.1f, 0.2f, 0.52f, 0.15f, body);            // chest and neck
            Slab(1.04f, 0.16f, 0.56f, 0.17f, 1.44f, 0.1f, 0.36f, 0.095f, dark);        // head and snout
            Slab(1.1f, 0.05f, 0.16f, 0.12f, 1.38f, 0.02f, 0.1f, 0.075f, dark, 0.01f);  // jaw
            foreach (float s in new[] { -1f, 1f })
            {
                Limb(g, L(0.1f * s, 0.52f, 1.12f), L(0.21f * s, 0.84f, 0.9f), 0.05f, 0.012f, dark);       // horn
                Limb(g, L(0.21f * s, 0.4f, 0.82f), L(0.2f * s, 0.03f, 0.5f), 0.075f, 0.055f, body);       // foreleg
                Limb(g, L(0.2f * s, 0.05f, 0.5f), L(0.2f * s, -0.02f, 0.66f), 0.05f, 0.03f, dark);        // claws over the edge
                Limb(g, L(0.3f * s, 0.34f, 0.26f), L(0.31f * s, 0.02f, 0.14f), 0.1f, 0.07f, body);        // hind leg
                Limb(g, L(0.27f * s, 0.56f, 0.2f), L(1.02f * s, 1.2f, 0.02f), 0.05f, 0.02f, dark);        // wing arm
                Hexa(g, new[]
                {
                    L(0.27f * s, 0.46f, 0.14f), L(0.27f * s, 0.46f, 0.6f), L(0.27f * s, 0.56f, 0.6f), L(0.27f * s, 0.56f, 0.14f),
                    L(0.98f * s, 1.1f, -0.02f), L(0.86f * s, 0.62f, 0.3f), L(0.87f * s, 0.67f, 0.31f), L(0.99f * s, 1.15f, -0.01f)
                }, body, 0.008f);                                                                             // wing membrane
                Hexa(g, new[]
                {
                    L(0.08f * s - 0.02f, 0.4f, 1.27f), L(0.08f * s + 0.02f, 0.4f, 1.27f), L(0.08f * s + 0.02f, 0.44f, 1.27f), L(0.08f * s - 0.02f, 0.44f, 1.27f),
                    L(0.08f * s - 0.02f, 0.4f, 1.31f), L(0.08f * s + 0.02f, 0.4f, 1.31f), L(0.08f * s + 0.02f, 0.44f, 1.31f), L(0.08f * s - 0.02f, 0.44f, 1.31f)
                }, Ember, 0f);                                                                                // ember eyes
            }
        }

        /// <summary>
        /// One side of the cloister, 11 m long: a solid metre at each end, then three arches on four columns, and
        /// above them the keep wall with a string course, four gargoyles, a cornice and merlons.
        /// <paramref name="start"/> is a corner of the garth on the arcade line, <paramref name="dir"/> runs along
        /// it, <paramref name="inward"/> points into the garth.
        /// The arcade lines and the columns sit on the centres of the 1 m nav cells, and there is no raised kerb.
        /// In Play, columns on cell borders left 3 cm of clearance on the diagonal links round them and sentries
        /// wedged on the corners; a 0.2 m kerb under a cell centre is baked as floor and cuts the arcade off.
        /// </summary>
        private static void ArcadeSide(Geo g, Vector3 start, Vector3 dir, Vector3 inward)
        {
            Vector3 Y = Vector3.up;
            float[] edge = { 0f, 1f, 4f, 7f, 10f, 11f };
            var arches = new[] { new Arch(2.5f, 1.2f, 0f), new Arch(5.5f, 1.2f, 0f), new Arch(8.5f, 1.2f, 0f) };
            Vector3 garth = start + inward * 0.25f, walk = start - inward * 0.25f;
            void Along(float t0, float t1, float half, float y0, float y1, Color32 col, float bevel = -1f)
            {
                Vector3 a = start + dir * t0 - inward * half + Y * y0, b = start + dir * t1 + inward * half + Y * y1;
                Box(g, Vector3.Min(a, b), Vector3.Max(a, b), col, bevel);
            }

            Skin(g, garth + Y * 2.4f, dir, Y, inward, 11f, 2.2f, 0.9f, 0.44f, Ashlar, arches);
            Skin(g, walk + Y * 2.4f, dir, Y, -inward, 11f, 2.2f, 0.9f, 0.44f, Ashlar, arches);
            foreach (Arch a in arches)
            {
                Ring(g, garth + Y * 2.4f, dir, Y, inward, a, Trim, 0.25f);
                Ring(g, walk + Y * 2.4f, dir, Y, -inward, a, Trim, 0.25f);
                Reveal(g, garth + Y * 2.4f, dir, Y, inward, a, 0.5f, Trim, false);
            }
            // the solid ends, which meet the next side as the corner of the cloister
            foreach (float t in new[] { 0f, 10f })
            {
                Skin(g, garth + dir * t, dir, Y, inward, 1f, 2.4f, 0.5f, 0.4f, Ashlar);
                Skin(g, walk + dir * t, dir, Y, -inward, 1f, 2.4f, 0.5f, 0.4f, Ashlar);
                Vector3 ea = start + dir * t - inward * 0.25f, eb = start + dir * (t + 1f) + inward * 0.25f + Y * 2.4f;
                AddSolid("Cloister corner", Vector3.Min(ea, eb), Vector3.Max(ea, eb));
            }
            Skin(g, start + dir * 1f - inward * 0.25f, inward, Y, dir, 0.5f, 2.4f, 0.5f, 0.4f, Ashlar);
            Skin(g, start + dir * 10f - inward * 0.25f, inward, Y, -dir, 0.5f, 2.4f, 0.5f, 0.4f, Ashlar);
            for (int k = 0; k < 5; k++) Along(edge[k], edge[k + 1], 0.25f, -0.03f, 0.045f, Pick(Trim), 0.01f);   // flush sill, no collider
            for (int k = 1; k < 5; k++)
            {
                Vector3 at = start + dir * edge[k];
                Column(g, at.x, at.z);
                // larger than life and leaning out, so the head and wings read from the court floor
                Gargoyle(g, Matrix4x4.TRS(garth + dir * edge[k] + Y * 4.9f, Quaternion.LookRotation(inward) * Quaternion.Euler(16f, 0f, 0f), Vector3.one * 1.45f));
            }

            // the keep above the walk
            Skin(g, garth + Y * 4.6f, dir, Y, inward, 11f, 4.4f, 0.9f, 0.44f, Ashlar);
            for (int k = 0; k < 5; k++)
            {
                Along(edge[k], edge[k + 1], 0.37f, 4.6f, 4.8f, Pick(Trim));
                Along(edge[k], edge[k + 1], 0.34f, 8.8f, 9.0f, Pick(Trim));
            }
            for (float t = 0.3f; t < 10.6f; t += 1.6f) Along(t, t + 0.8f, 0.27f, 9.0f, 9.75f, Pick(Ashlar));
            Vector3 sa = start - inward * 0.25f + Y * 2.4f, sb = start + dir * 11f + inward * 0.25f + Y * 9.75f;
            AddSolid("Keep wall", Vector3.Min(sa, sb), Vector3.Max(sa, sb));
        }

        /// <summary>
        /// Plan (metres): vestibule z -7.3..-1.6, a cloister walk 3.25 wide all round (outer walls x = +-9, z = -1 and
        /// 17), and in the middle a garth 10.5 x 10.5 open to the night sky with a two-tier fountain at (0, 8).
        /// </summary>
        private static void Courtyard(Geo g)
        {
            Vector3 X = Vector3.right, Z = Vector3.forward, Y = Vector3.up;
            AddSolid("Ground", V3(-10, -0.5f, -8), V3(10, 0, 18));

            // ---- vestibule
            var entry = new Arch(2f, 1.4f, 2.1f);
            Skin(g, V3(-2, 0, -7.3f), X, Z, Y, 4f, 5.7f, 1.1f, 0.9f, Floor);
            Skin(g, V3(-1.4f, 0, -1.6f), X, Z, Y, 2.8f, 0.6f, 1.4f, 0.6f, Trim);
            Skin(g, V3(-2, 0, -7.3f), Z, Y, X, 5.7f, 2.6f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(2, 0, -7.3f), Z, Y, -X, 5.7f, 2.6f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(-2, 0, -7.3f), X, Y, Z, 4f, 3.9f, 0.9f, 0.45f, Ashlar);
            Skin(g, V3(-2, 0, -1.6f), X, Y, -Z, 4f, 3.9f, 0.9f, 0.45f, Ashlar, new[] { entry });
            Ring(g, V3(-2, 0, -1.6f), X, Y, -Z, entry, Trim);
            Reveal(g, V3(-2, 0, -1.6f), X, Y, -Z, entry, 0.6f, Trim);
            Vault(g, V3(-2, 2.6f, -7.3f), Z, 5.7f, X, 4f, 1.2f, 8, Web, Trim, new[] { 1.9f, 3.8f });
            AddSolid("Vestibule wall", V3(-2.6f, 0, -7.9f), V3(-2, 3.9f, -1.6f));
            AddSolid("Vestibule wall", V3(2, 0, -7.9f), V3(2.6f, 3.9f, -1.6f));
            AddSolid("Vestibule wall", V3(-2.6f, 0, -7.9f), V3(2.6f, 3.9f, -7.3f));
            AddSolid("Vestibule roof", V3(-2.6f, 3.9f, -7.9f), V3(2.6f, 4.3f, -1.6f));

            // ---- outer walls of the walk
            var entryIn = new Arch(9f, 1.4f, 2.1f);
            Skin(g, V3(-9, 0, -1), X, Y, Z, 18f, 4.6f, 0.9f, 0.46f, Ashlar, new[] { entryIn });
            Ring(g, V3(-9, 0, -1), X, Y, Z, entryIn, Trim);
            Skin(g, V3(-9, 0, 17), X, Y, -Z, 18f, 4.6f, 0.9f, 0.46f, Ashlar);
            Skin(g, V3(-9, 0, -1), Z, Y, X, 18f, 4.6f, 0.9f, 0.46f, Ashlar);
            Skin(g, V3(9, 0, -1), Z, Y, -X, 18f, 4.6f, 0.9f, 0.46f, Ashlar);
            AddSolid("South wall", V3(-9.6f, 0, -1.6f), V3(-1.4f, 9.75f, -1));
            AddSolid("South wall", V3(1.4f, 0, -1.6f), V3(9.6f, 9.75f, -1));
            AddSolid("South lintel", V3(-1.4f, 3.3f, -1.6f), V3(1.4f, 9.75f, -1));
            AddSolid("North wall", V3(-9.6f, 0, 17), V3(9.6f, 9.75f, 17.6f));
            AddSolid("West wall", V3(-9.6f, 0, -1.6f), V3(-9, 9.75f, 17.6f));
            AddSolid("East wall", V3(9, 0, -1.6f), V3(9.6f, 9.75f, 17.6f));

            // ---- floors: flagged walk, mossy garth quartered by two paths
            Skin(g, V3(-9, 0, -1), X, Z, Y, 18f, 3.25f, 1.1f, 0.82f, Floor);
            Skin(g, V3(-9, 0, 13.75f), X, Z, Y, 18f, 3.25f, 1.1f, 0.82f, Floor);
            Skin(g, V3(-9, 0, 2.25f), X, Z, Y, 3.25f, 11.5f, 0.82f, 1.1f, Floor);
            Skin(g, V3(5.75f, 0, 2.25f), X, Z, Y, 3.25f, 11.5f, 0.82f, 1.1f, Floor);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    Skin(g, V3(sx > 0 ? 0.8f : -5.25f, 0, sz > 0 ? 8.8f : 2.75f), X, Z, Y, 4.45f, 4.45f, 0.74f, 0.74f, Moss);
            Skin(g, V3(-0.8f, 0, 2.75f), X, Z, Y, 1.6f, 10.5f, 0.8f, 0.96f, Trim);
            Skin(g, V3(-5.25f, 0, 7.2f), X, Z, Y, 4.45f, 1.6f, 0.89f, 0.8f, Trim);
            Skin(g, V3(0.8f, 0, 7.2f), X, Z, Y, 4.45f, 1.6f, 0.89f, 0.8f, Trim);

            // ---- the four sides of the cloister
            ArcadeSide(g, V3(-5.5f, 0, 2.5f), X, Z);
            ArcadeSide(g, V3(-5.5f, 0, 13.5f), X, -Z);
            ArcadeSide(g, V3(-5.5f, 0, 2.5f), Z, X);
            ArcadeSide(g, V3(5.5f, 0, 2.5f), Z, -X);
            foreach (float cx in new[] { -5.5f, 5.5f })
                foreach (float cz in new[] { 2.5f, 13.5f })
                {
                    Box(g, V3(cx - 0.27f, 0, cz - 0.27f), V3(cx + 0.27f, 2.42f, cz + 0.27f), Pick(Ashlar));
                    AddSolid("Cloister corner", V3(cx - 0.27f, 0, cz - 0.27f), V3(cx + 0.27f, 2.4f, cz + 0.27f));
                }

            // ---- timber ceiling of the walk
            Skin(g, V3(-9, 4.6f, -1), X, Z, -Y, 18f, 3.25f, 1.5f, 1.08f, Web);
            Skin(g, V3(-9, 4.6f, 13.75f), X, Z, -Y, 18f, 3.25f, 1.5f, 1.08f, Web);
            Skin(g, V3(-9, 4.6f, 2.25f), X, Z, -Y, 3.25f, 11.5f, 1.08f, 1.5f, Web);
            Skin(g, V3(5.75f, 4.6f, 2.25f), X, Z, -Y, 3.25f, 11.5f, 1.08f, 1.5f, Web);
            for (float t = -7.5f; t < 8f; t += 3f)
            {
                Box(g, V3(t - 0.11f, 4.34f, -1), V3(t + 0.11f, 4.6f, 2.25f), Oak, 0.02f);
                Box(g, V3(t - 0.11f, 4.34f, 13.75f), V3(t + 0.11f, 4.6f, 17), Oak, 0.02f);
            }
            for (float t = 3.5f; t < 13f; t += 3f)
            {
                Box(g, V3(-9, 4.34f, t - 0.11f), V3(-5.75f, 4.6f, t + 0.11f), Oak, 0.02f);
                Box(g, V3(5.75f, 4.34f, t - 0.11f), V3(9, 4.6f, t + 0.11f), Oak, 0.02f);
            }

            // ---- the fountain
            Vector3 f = V3(0, 0, 8);
            Drum(g, f, 1.72f, 2.02f, 0f, 1.72f, 2.02f, 0.6f, 8, Ashlar);
            Drum(g, f, 1.64f, 2.1f, 0.6f, 1.64f, 2.1f, 0.72f, 8, Trim);
            Disc(g, f + Y * 0.5f, X, Z, 1.75f, 8, Y, Water);
            Drum(g, f, 0f, 0.5f, 0f, 0f, 0.42f, 0.7f, 8, Trim, true);
            Drum(g, f, 0f, 0.36f, 0.7f, 0f, 0.3f, 1.5f, 8, Ashlar, true);
            Drum(g, f, 0.26f, 0.42f, 1.5f, 0.86f, 1.02f, 1.78f, 8, Trim);
            Disc(g, f + Y * 1.7f, X, Z, 0.9f, 8, Y, Water);
            Drum(g, f, 0f, 0.2f, 1.5f, 0f, 0.14f, 2.3f, 8, Ashlar, true);
            Drum(g, f, 0f, 0.14f, 2.3f, 0f, 0.3f, 2.42f, 8, Trim, true);
            Drum(g, f, 0f, 0.3f, 2.42f, 0f, 0.02f, 2.8f, 8, Trim, true);
            // three boxes follow the octagon: a single square left corners that stick out past the basin
            AddSolid("Fountain", V3(-1.94f, 0, 7.2f), V3(1.94f, 0.72f, 8.8f));
            AddSolid("Fountain", V3(-0.8f, 0, 6.06f), V3(0.8f, 0.72f, 9.94f));
            AddSolid("Fountain", V3(-1.4f, 0, 6.6f), V3(1.4f, 0.72f, 9.4f));
            AddSolid("Fountain stem", V3(-0.5f, 0, 7.5f), V3(0.5f, 2.4f, 8.5f));

            // ---- a pale moon over the north range
            Vector3 moon = V3(-5f, 34f, 34f), toCourt = (V3(0, 0, 8) - moon).normalized;
            Vector3 mu = Vector3.Cross(Vector3.up, toCourt).normalized, mv = Vector3.Cross(toCourt, mu);
            Disc(g, moon, mu, mv, 2.4f, 10, toCourt, C(206, 218, 214, 7));
        }

        private static void CourtProps(Transform parent)
        {
            Kit k = LoadKit();
            Quaternion faceX = Quaternion.Euler(0, 90, 0), intoLeft = Quaternion.LookRotation(Vector3.left), intoRight = Quaternion.LookRotation(Vector3.right), intoSouth = Quaternion.Euler(0, 180, 0);

            foreach (float sx in new[] { -1f, 1f })
                foreach (float z in new[] { 4.5f, 11.5f })
                {
                    Prop(parent, "Brazier", k.brazier, stoneMat, V3(sx * 3.5f, 0, z), Quaternion.identity);
                    AddSolid("Brazier", V3(sx * 3.5f - 0.2f, 0, z - 0.2f), V3(sx * 3.5f + 0.2f, 1.3f, z + 0.2f));
                }

            // props against the walls stand on whole nav cells, so the lane beside them stays half a metre clear
            Prop(parent, "Sarcophagus (west walk)", k.sarcA, stoneMat, V3(-8.5f, 0, 5f), faceX);
            AddSolid("Sarcophagus", V3(-9f, 0, 4f), V3(-8f, 1.1f, 6f));
            Prop(parent, "Sarcophagus (west walk)", k.sarcC, stoneMat, V3(-8.5f, 0, 11f), faceX);
            AddSolid("Sarcophagus", V3(-9f, 0, 10f), V3(-8f, 1.1f, 12f));
            Prop(parent, "Sarcophagus (east walk)", k.sarcA, stoneMat, V3(8.5f, 0, 8f), faceX);
            AddSolid("Sarcophagus", V3(8f, 0, 7f), V3(9f, 1.1f, 9f));
            Prop(parent, "Memorial (west)", k.relief, stoneMat, V3(-8.98f, 1.5f, 8f), intoLeft);
            Prop(parent, "Memorial (east)", k.relief, stoneMat, V3(8.98f, 1.5f, 4f), intoRight);
            Prop(parent, "Memorial (east)", k.relief, stoneMat, V3(8.98f, 1.5f, 12f), intoRight);

            // north walk: the coffer between two effigies
            Prop(parent, "Coffer plinth", k.plinth, stoneMat, V3(0, 0, 16.48f), Quaternion.identity);
            Prop(parent, "Gilt coffer", k.coffer, stoneMat, V3(0, 0.2f, 16.48f), Quaternion.identity);
            AddSolid("Coffer", V3(-1f, 0, 16f), V3(1f, 1.1f, 17f));
            Prop(parent, "Effigy plinth", k.plinth, stoneMat, V3(-2.5f, 0, 16.48f), Quaternion.identity);
            Prop(parent, "Effigy plinth", k.plinth, stoneMat, V3(2.5f, 0, 16.48f), Quaternion.identity);
            Prop(parent, "Effigy of the delver", k.warrior, castMat, V3(-2.5f, 0.2f, 16.48f), Quaternion.identity);
            Prop(parent, "Effigy of the archer", k.archer, castMat, V3(2.5f, 0.2f, 16.48f), Quaternion.identity);
            AddSolid("Effigy", V3(-3f, 0, 16f), V3(-2f, 1.9f, 17f));
            AddSolid("Effigy", V3(2f, 0, 16f), V3(3f, 1.9f, 17f));
            foreach (float sx in new[] { -1f, 1f })
            {
                Prop(parent, "Standard (north)", k.standard, stoneMat, V3(sx * 4.6f, 1.9f, 16.97f), Quaternion.identity);
                Prop(parent, "Standard (entrance)", k.standard, stoneMat, V3(sx * 3.3f, 1.9f, -0.97f), intoSouth);
                Prop(parent, "Sconce (north)", k.sconce, stoneMat, V3(sx * 7f, 2.2f, 17f), Quaternion.identity);
                Prop(parent, "Sconce (south)", k.sconce, stoneMat, V3(sx * 6.4f, 2.2f, -1f), intoSouth);
                Prop(parent, "Sconce (side)", k.sconce, stoneMat, V3(sx * 9f, 2.2f, sx < 0 ? 14.6f : 1.4f), sx < 0 ? intoLeft : intoRight);
                // leaded windows of the keep, looking down into the court
                Prop(parent, "Keep window (north)", k.windowBack, stoneMat, V3(sx * 3f, 7.4f, 13.25f), Quaternion.identity, 1.25f);
                Prop(parent, "Keep window (south)", k.windowBack, stoneMat, V3(sx * 3f, 7.4f, 2.75f), intoSouth, 1.25f);
                Prop(parent, "Keep window (side)", k.windowBack, stoneMat, V3(sx * 5.25f, 7.4f, 5f), sx < 0 ? intoLeft : intoRight, 1.25f);
                Prop(parent, "Keep window (side)", k.windowBack, stoneMat, V3(sx * 5.25f, 7.4f, 11f), sx < 0 ? intoLeft : intoRight, 1.25f);
            }
            Prop(parent, "Sconce (vestibule)", k.sconce, stoneMat, V3(2f, 2.0f, -4.4f), intoRight);
            Prop(parent, "Sun inlay", k.inlaySmall, stoneMat, V3(0, 0.035f, 0.4f), Quaternion.identity);
        }

        private static CryptDemoLamps CourtLamps(Transform parent)
        {
            var go = new GameObject("Lamps");
            go.transform.SetParent(parent, false);
            var lamps = go.AddComponent<CryptDemoLamps>();
            Vector3 courtMin = V3(-9.3f, -0.4f, -1.3f), courtMax = V3(9.3f, 10.5f, 17.3f);
            Vector3 garthMin = V3(-5.6f, -0.4f, 2.4f), garthMax = V3(5.6f, 12f, 13.6f);
            Vector3 vestMin = V3(-2.4f, -0.4f, -7.7f), vestMax = V3(2.4f, 4.2f, -0.7f);
            CryptLightingData.Lamp L(Vector3 p, Vector3 tint, float falloff, float flicker, Vector3 mn, Vector3 mx)
            {
                return new CryptLightingData.Lamp { position = p, tint = tint, falloff = falloff, flicker = flicker, boxMin = mn, boxMax = mx };
            }
            Vector3 candle = V3(1.45f, 0.88f, 0.38f), fire = V3(2.86f, 1.48f, 0.59f);
            lamps.lamps = new[]
            {
                // moonlight falls only into the open garth; the roofed walk keeps its own warm lamps
                L(V3(0, 11f, 8f), V3(0.50f, 1.05f, 1.40f), 0.022f, 0f, garthMin, garthMax),
                // the lit water throws a cold glow up the walls, onto the undersides of the gargoyles
                L(V3(0, 3.1f, 8f), V3(0.20f, 1.05f, 1.30f), 0.14f, 0f, courtMin, courtMax),
                L(V3(-1.15f, 0.75f, 8f), V3(0.16f, 0.80f, 1.0f), 0.9f, 0f, courtMin, courtMax),
                L(V3(1.15f, 0.75f, 8f), V3(0.16f, 0.80f, 1.0f), 0.9f, 0f, courtMin, courtMax),
                L(V3(-3.5f, 2.0f, 4.5f), fire, 0.54f, 4f, courtMin, courtMax),
                L(V3(3.5f, 2.0f, 4.5f), fire, 0.54f, 5.3f, courtMin, courtMax),
                L(V3(-3.5f, 2.0f, 11.5f), fire, 0.54f, 2.2f, courtMin, courtMax),
                L(V3(3.5f, 2.0f, 11.5f), fire, 0.54f, 6.4f, courtMin, courtMax),
                L(V3(-7f, 2.4f, 16.6f), candle, 0.66f, 2.7f, courtMin, courtMax),
                L(V3(7f, 2.4f, 16.6f), candle, 0.66f, 3.9f, courtMin, courtMax),
                L(V3(-6.4f, 2.4f, -0.6f), candle, 0.66f, 1.9f, courtMin, courtMax),
                L(V3(6.4f, 2.4f, -0.6f), candle, 0.66f, 6.1f, courtMin, courtMax),
                L(V3(-8.6f, 2.4f, 14.6f), candle, 0.66f, 4.6f, courtMin, courtMax),
                L(V3(8.6f, 2.4f, 1.4f), candle, 0.66f, 5.2f, courtMin, courtMax),
                L(V3(0, 1.0f, 15.9f), V3(0.73f, 0.39f, 0.18f), 0.8f, 0f, courtMin, courtMax),
                L(V3(1.7f, 2.2f, -4.4f), V3(1.2f, 0.72f, 0.3f), 0.7f, 7.7f, vestMin, vestMax)
            };
            lamps.pools = new[]
            {
                new CryptLightingData.Pool { centre = V3(-3.5f, 2.1f, 4.5f), radii = V3(1.12f, 1.32f, 1.12f), strength = 0.21f, flicker = 4f },
                new CryptLightingData.Pool { centre = V3(3.5f, 2.1f, 4.5f), radii = V3(1.12f, 1.32f, 1.12f), strength = 0.21f, flicker = 5.3f },
                new CryptLightingData.Pool { centre = V3(-3.5f, 2.1f, 11.5f), radii = V3(1.12f, 1.32f, 1.12f), strength = 0.21f, flicker = 2.2f },
                new CryptLightingData.Pool { centre = V3(3.5f, 2.1f, 11.5f), radii = V3(1.12f, 1.32f, 1.12f), strength = 0.21f, flicker = 6.4f }
            };
            lamps.shafts = new[]
            {
                // moonlight standing over the fountain, and one beam slanting down from the north range
                new CryptLightingData.Shaft { centre = V3(0, 4.6f, 8f), radii = V3(2.3f, 4.6f, 2.3f), slope = Vector2.zero, strength = 0.13f },
                new CryptLightingData.Shaft { centre = V3(-2.2f, 4.8f, 10.5f), radii = V3(1.1f, 0.9f, 3.2f), slope = new Vector2(0f, 0.75f), strength = 0.14f }
            };
            return FinishLamps(go, lamps);
        }

        // ------------------------------------------------------------------ the raid's offline game

        private static void SetRef(Component target, string property, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null) { Debug.LogWarning("[CryptDemo] " + target.GetType().Name + " has no serialized field '" + property + "'."); return; }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetMask(Component target, string property, int mask)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null) { Debug.LogWarning("[CryptDemo] " + target.GetType().Name + " has no serialized field '" + property + "'."); return; }
            p.intValue = mask;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The same rig EmberdelveLevelBuilder.BuildPlayer assembles for the offline raid scenes.</summary>
        private static PlayerRig BuildPlayer(GameConfig config, Vector3 position, out Camera camera)
        {
            var inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(Data + "/EmberdelveInputActions.inputactions");
            var rigGo = new GameObject("Player_Rig");
            int playerLayer = LayerMask.NameToLayer(GameConfig.PlayerLayerName);
            if (playerLayer >= 0) rigGo.layer = playerLayer;
            rigGo.transform.position = position;

            var controller = rigGo.AddComponent<CharacterController>();
            controller.height = 1.8f; controller.radius = 0.34f; controller.center = new Vector3(0f, 0.9f, 0f);
            controller.skinWidth = 0.03f; controller.slopeLimit = 52f; controller.stepOffset = 0.32f;

            var input = rigGo.AddComponent<EmberdelveInput>();
            var movement = rigGo.AddComponent<PlayerMovement>();
            var look = rigGo.AddComponent<PlayerLook>();
            var health = rigGo.AddComponent<HealthComponent>();
            var inventory = rigGo.AddComponent<Inventory>();
            var loadout = rigGo.AddComponent<ClassLoadout>();
            var rig = rigGo.AddComponent<PlayerRig>();
            var melee = rigGo.AddComponent<MeleeCombat>();
            var ranged = rigGo.AddComponent<RangedCombat>();
            var interactor = rigGo.AddComponent<Interactor>();
            var hotbar = rigGo.AddComponent<HotbarController>();
            ManaComponent mana = ManaComponent.Ensure(rigGo);
            StatusComponent status = StatusComponent.Ensure(rigGo);
            Equipment equipment = Equipment.Ensure(rigGo);
            SkillCaster skills = rigGo.GetComponent<SkillCaster>();
            if (skills == null) skills = rigGo.AddComponent<SkillCaster>();

            var pivot = new GameObject("Look_Pivot");
            pivot.transform.SetParent(rigGo.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 1.66f, 0f);
            var cameraGo = new GameObject("MainCamera");
            cameraGo.transform.SetParent(pivot.transform, false);
            cameraGo.tag = "MainCamera";
            camera = cameraGo.AddComponent<Camera>();
            cameraGo.AddComponent<AudioListener>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.095f, 0.139f, 0.175f, 1f);
            camera.nearClipPlane = 0.03f;
            camera.farClipPlane = 120f;
            camera.fieldOfView = config.fieldOfView;
            camera.allowHDR = true;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            var torchGo = new GameObject("Demo_TorchLight");
            torchGo.transform.SetParent(cameraGo.transform, false);
            torchGo.transform.localPosition = new Vector3(-0.38f, 0.12f, 0.6f);
            var torchLight = torchGo.AddComponent<Light>();
            torchLight.type = LightType.Point;
            torchLight.color = new Color(1f, 0.7f, 0.42f, 1f);
            torchLight.range = 9f; torchLight.intensity = 6f; torchLight.shadows = LightShadows.None;

            var weaponAnchor = new GameObject("Weapon_Anchor");
            weaponAnchor.transform.SetParent(pivot.transform, false);

            SetRef(input, "actions", inputActions);
            SetRef(movement, "input", input);
            SetRef(movement, "controller", controller);
            SetMask(movement, "groundMask", LayerMask.GetMask(GameConfig.LevelLayerName));
            SetRef(look, "input", input);
            SetRef(look, "movement", movement);
            SetRef(look, "lookPivot", pivot.transform);
            SetRef(look, "cameraTransform", cameraGo.transform);
            SetRef(rig, "input", input);
            SetRef(rig, "movement", movement);
            SetRef(rig, "look", look);
            SetRef(rig, "health", health);
            SetRef(rig, "mana", mana);
            SetRef(rig, "status", status);
            SetRef(rig, "skills", skills);
            SetRef(rig, "inventory", inventory);
            SetRef(rig, "equipment", equipment);
            SetRef(rig, "loadout", loadout);
            SetRef(loadout, "weaponAnchor", weaponAnchor.transform);
            SetRef(loadout, "meleeCombat", melee);
            SetRef(loadout, "rangedCombat", ranged);
            SetRef(loadout, "targetCamera", camera);
            SetRef(melee, "rig", rig);
            SetRef(melee, "config", config);
            SetRef(ranged, "rig", rig);
            SetRef(ranged, "config", config);
            SetRef(interactor, "rig", rig);
            SetRef(interactor, "config", config);
            SetRef(hotbar, "rig", rig);
            SetRef(hotbar, "inventory", inventory);
            return rig;
        }

        /// <summary>The study's first-person hands, torch and sword, hung on the raid camera at the study's own offsets.</summary>
        private static void BuildFirstPerson(Camera camera, PlayerRig rig)
        {
            var root = new GameObject("CryptDemo_FirstPerson");
            root.transform.SetParent(camera.transform, false);
            var models = new GameObject("First-person models");
            models.transform.SetParent(root.transform, false);
            models.transform.localPosition = new Vector3(0f, 0.022f, 0.055f);
            Vector3 lp = new Vector3(-0.029f, -0.168f, 0f);
            Quaternion lr = Quaternion.Euler(0f, 0f, 336f);
            Prop(models.transform, "Left torch hand", StudyMesh("Geometry/11_Left_torch_hand"), handsMat, Vector3.zero, Quaternion.identity).transform.SetLocalPositionAndRotation(lp, lr);
            Prop(models.transform, "Pitch torch", StudyMesh("Geometry/13_Pitch_torch"), handsMat, Vector3.zero, Quaternion.identity).transform.SetLocalPositionAndRotation(lp, lr);

            var grip = new GameObject("Sword grip");
            grip.transform.SetParent(root.transform, false);
            grip.transform.SetLocalPositionAndRotation(new Vector3(0.357f, -0.196f, 0.505f), Quaternion.Euler(305.8f, 53.1f, 301.3f));
            Vector3 rp = new Vector3(-0.373f, 0.457f, -0.061f);
            Quaternion rr = Quaternion.Euler(69.4f, 0f, 16f);
            Prop(grip.transform, "Right sword hand", StudyMesh("Geometry/12_Right_sword_hand"), handsMat, Vector3.zero, Quaternion.identity).transform.SetLocalPositionAndRotation(rp, rr);
            Prop(grip.transform, "Arming sword", StudyMesh("Cast/Sword"), castMat, Vector3.zero, Quaternion.identity).transform.SetLocalPositionAndRotation(rp, rr);

            var hands = root.AddComponent<CryptDemoHands>();
            hands.rig = rig;
            hands.swordGrip = grip.transform;
            hands.models = models.transform;
        }

        /// <summary>The study's skinned sentry driven by the raid's Hollow Servitor animator and visual driver.</summary>
        private static GameObject BuildSentryPrefab(string path = SentryPrefabPath)
        {
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Study + "/Cast/SentryRig.prefab");
            var minion = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Prefabs/Visual/EnemyVisual_Minion.prefab");
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Emberdelve/Prefabs/Visual/EnemyVisual_Minion.controller");
            var root = new GameObject("CryptDemoSentry");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
            // by name: the study folder is not part of this change, and the builder must compile without it
            Component study = model.GetComponent("CryptSentry");
            if (study != null) UnityEngine.Object.DestroyImmediate(study);
            var animator = model.GetComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var skin = model.GetComponent<SkinnedMeshRenderer>();
            skin.sharedMaterial = castMat;
            skin.updateWhenOffscreen = true;
            skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var driver = root.AddComponent<EnemyVisualDriver>();
            SetRef(driver, "animator", animator);
            var strides = root.AddComponent<LocomotionStrides>();
            var source = minion != null ? minion.GetComponent<LocomotionStrides>() : null;
            if (source != null) EditorUtility.CopySerialized(source, strides);
            Transform blood = minion != null ? minion.transform.Find("BloodHit") : null;
            if (blood != null)
            {
                var copy = UnityEngine.Object.Instantiate(blood.gameObject, root.transform, false);
                copy.name = "BloodHit";
                SetRef(driver, "bloodEffect", copy.GetComponent<ParticleSystem>());
            }
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        private static Material MakeMaterial(string name, Texture texture, float flameScale)
        {
            var m = new Material(Shader.Find("DakaDaka/Crypt Demo/Faceted Surface")) { name = name };
            m.SetTexture("_Standard", texture);
            m.SetFloat("_FlameScale", flameScale);
            return m;
        }

        // ------------------------------------------------------------------ scene assembly

        [MenuItem("DakaDaka/Crypt Demo/Build Playable Demo")]
        public static void BuildMenu() { Debug.Log(Build(false)); }

        [MenuItem("DakaDaka/Crypt Demo/Build Courtyard Module")]
        public static void BuildCourtyardMenu() { Debug.Log(Build(false, false, true)); }

        [MenuItem("DakaDaka/Crypt Demo/Build Playable Demo (Raid Style)")]
        public static void BuildRaidStyleMenu() { Debug.Log(Build(false, true)); }

        /// <summary>
        /// Builds and saves a demo scene additively, then closes it unless <paramref name="keepOpen"/>. With
        /// <paramref name="raidLook"/> the same module and game are dressed in the raid's own look: its stone
        /// materials, shadowed fire lights, placeholder props, the Hollow Servitor body and the raid's own
        /// first-person arms.
        /// </summary>
        public static string Build(bool keepOpen, bool raidLook = false, bool courtyard = false, bool masonry = false, bool masonryUrp = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Leave Play mode first.";
            if (courtyard && raidLook) return "The courtyard module exists in the study look only.";
            if (masonry && (courtyard || raidLook)) return "The masonry rules are built for the two-storey module in its own look only.";
            if (!raidLook && Shader.Find("DakaDaka/Crypt Demo/Faceted Surface") == null) return "The demo shader is not imported yet.";
            string scenePath = courtyard ? CourtScenePath : (raidLook ? RaidScenePath : (masonry ? MasonryScenePath : ScenePath));
            string generatedPath = courtyard ? CourtGeneratedPath : (raidLook ? RaidGeneratedPath : (masonry ? MasonryGeneratedPath : GeneratedPath));
            int gridWidth = courtyard ? 20 : 16, gridHeight = courtyard ? 26 : 28;
            Vector3 gridOrigin = courtyard ? V3(-10, 0, -8) : V3(-8, 0, -7);
            Vector3 start = courtyard ? V3(0, 0.1f, -5.9f) : V3(0, 0.1f, -4.6f);
            var startCell = new Vector2Int(Mathf.FloorToInt(start.x - gridOrigin.x), Mathf.FloorToInt(start.z - gridOrigin.z));
            Scene previous = SceneManager.GetActiveScene();
            Scene old = SceneManager.GetSceneByPath(scenePath);
            if (old.IsValid() && old.isLoaded)
            {
                if (SceneManager.sceneCount == 1) return "The demo scene is the only open scene; open another scene first.";
                EditorSceneManager.CloseScene(old, true);
            }

            raidStyle = raidLook;
            masonryStyle = masonry;
            masonryUrpLook = masonry && masonryUrp;
            MResetRandom();
            lastPickSlot = -1;
            currentMat = 0;
            rng = new System.Random(20261129);
            generated = new List<UnityEngine.Object>();
            solids = new List<Solid>();
            var report = new System.Text.StringBuilder();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var config = AssetDatabase.LoadAssetAtPath<GameConfig>(Data + "/EmberdelveGameConfig.asset");
                var warrior = AssetDatabase.LoadAssetAtPath<CharacterClassData>(Data + "/Class_Warrior.asset");
                var archerClass = AssetDatabase.LoadAssetAtPath<CharacterClassData>(Data + "/Class_Archer.asset");
                var servitor = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_HollowServitor.asset");
                if (config == null || warrior == null || servitor == null) return "Raid data assets are missing.";

                var layout = ScriptableObject.CreateInstance<DungeonLayoutData>();
                layout.name = "CryptDemo_Layout";
                layout.levelName = "Crypt Demo";
                layout.gridWidth = gridWidth; layout.gridHeight = gridHeight; layout.cellSize = 1;
                layout.origin = gridOrigin;
                layout.playerStartCell = startCell;
                layout.extractionCell = startCell;
                layout.playerSpawns.Add(startCell);

                // generated assets: the container first, so the sentry prefab can reference its materials
                if (AssetDatabase.LoadMainAssetAtPath(generatedPath) != null) AssetDatabase.DeleteAsset(generatedPath);
                UnityEngine.Object container;
                GameObject enemyVisual;
                Material[] moduleMaterials;
                if (raidLook)
                {
                    container = layout;
                    AssetDatabase.CreateAsset(layout, generatedPath);
                    const string surfaces = "Assets/Emberdelve/Art/Generated/DungeonSurfaces/";
                    moduleMaterials = new[]
                    {
                        AssetDatabase.LoadAssetAtPath<Material>(surfaces + "World_Stone_Wall.mat"),
                        AssetDatabase.LoadAssetAtPath<Material>(surfaces + "World_Stone_Floor.mat"),
                        AssetDatabase.LoadAssetAtPath<Material>(surfaces + "World_Stone_Ceiling.mat")
                    };
                    enemyVisual = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Prefabs/Visual/EnemyVisual_Minion.prefab");
                    if (moduleMaterials[0] == null || moduleMaterials[1] == null || moduleMaterials[2] == null || enemyVisual == null) return "Raid materials or the Minion prefab are missing.";

                    // one real chest in the undercroft, with the loot table and materials of the raid's first chest
                    var raidLayout = AssetDatabase.LoadAssetAtPath<DungeonLayoutData>(Data + "/DungeonLayout_AshenHalls.asset");
                    if (raidLayout != null && raidLayout.chestSpawns != null && raidLayout.chestSpawns.Count > 0 && layout.chestSpawns != null)
                    {
                        ChestSpawnSpec src = raidLayout.chestSpawns[0];
                        layout.chestSpawns.Add(new ChestSpawnSpec { cell = new Vector2Int(2, 13), variant = src.variant, seed = 303, lootTable = src.lootTable, bodyMaterial = src.bodyMaterial, lidMaterial = src.lidMaterial });
                    }

                    RenderSettings.skybox = null;
                    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                    RenderSettings.ambientLight = new Color(0.055f, 0.064f, 0.09f, 1f);
                    RenderSettings.fog = true;
                    RenderSettings.fogMode = FogMode.Exponential;
                    RenderSettings.fogColor = new Color(0.075f, 0.067f, 0.075f, 1f);
                    RenderSettings.fogDensity = 0.028f;
                }
                else
                {
                    stoneMat = MakeMaterial("CryptDemo_Stone", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/ProcessionalStandard.png"), 0.40f);
                    if (masonryStyle && !masonryUrpLook) MStoneDetailOn(stoneMat);
                    castMat = MakeMaterial("CryptDemo_Cast", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/Cast/CastPalette.png"), 0.40f);
                    handsMat = MakeMaterial("CryptDemo_Hands", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/ProcessionalStandard.png"), 0.145f);
                    container = stoneMat;
                    AssetDatabase.CreateAsset(stoneMat, generatedPath);
                    AssetDatabase.AddObjectToAsset(castMat, stoneMat);
                    AssetDatabase.AddObjectToAsset(handsMat, stoneMat);
                    AssetDatabase.AddObjectToAsset(layout, stoneMat);
                    moduleMaterials = masonryUrpLook ? MasonryMaterials() : new[] { stoneMat };
                    enemyVisual = BuildSentryPrefab(masonry ? MasonrySentryPrefabPath : SentryPrefabPath);

                    RenderSettings.skybox = null;
                    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                    RenderSettings.ambientLight = new Color(0.10f, 0.12f, 0.15f);
                    RenderSettings.fog = false;
                }
                RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                RenderSettings.reflectionIntensity = 0f;

                // module
                var world = new GameObject("CryptDemo_Module");
                var geo = new Geo();
                if (courtyard) Courtyard(geo); else Architecture(geo);
                if (masonry) MasonryTombsAndRubble(geo);
                Mesh moduleMesh = geo.ToMesh("CryptDemo_Architecture");
                generated.Add(moduleMesh);
                var architecture = Prop(world.transform, "Architecture", moduleMesh, moduleMaterials[0], Vector3.zero, Quaternion.identity).GetComponent<MeshRenderer>();
                var props = new GameObject("Props");
                props.transform.SetParent(world.transform, false);
                CryptDemoLamps lamps = null;
                if (raidLook)
                {
                    var slots = new Material[moduleMesh.subMeshCount];
                    for (int i = 0; i < slots.Length; i++) slots[i] = moduleMaterials[Mathf.Min(i, moduleMaterials.Length - 1)];
                    architecture.sharedMaterials = slots;
                    architecture.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
                    architecture.receiveShadows = true;
                    var lights = new GameObject("Lights");
                    lights.transform.SetParent(world.transform, false);
                    RaidDressing(props.transform, lights.transform);
                }
                else if (courtyard)
                {
                    CourtProps(props.transform);
                    lamps = CourtLamps(world.transform);
                }
                else
                {
                    Props(props.transform);
                    lamps = Lamps(world.transform);
                }
                if (masonryUrpLook)
                {
                    var slots = new Material[moduleMesh.subMeshCount];
                    for (int i = 0; i < slots.Length; i++) slots[i] = moduleMaterials[Mathf.Min(i, moduleMaterials.Length - 1)];
                    architecture.sharedMaterials = slots;
                    architecture.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    architecture.receiveShadows = true;
                }

                int levelLayer = LayerMask.NameToLayer(GameConfig.LevelLayerName);
                var collision = new GameObject("Collision");
                collision.transform.SetParent(world.transform, false);
                foreach (Solid s in solids)
                {
                    var go = new GameObject(s.name);
                    go.transform.SetParent(collision.transform, false);
                    go.transform.position = (s.min + s.max) / 2f;
                    if (levelLayer >= 0) go.layer = levelLayer;
                    go.AddComponent<BoxCollider>().size = s.max - s.min;
                }
                Physics.SyncTransforms();

                // navigation: one surface over both storeys, joined by the stair
                var grid = ScriptableObject.CreateInstance<NavGridData>();
                grid.name = "CryptDemo_NavGrid";
                grid.width = gridWidth; grid.height = gridHeight; grid.cellSize = 1f; grid.origin = gridOrigin; grid.navPlaneHeight = 0f;
                grid.mask = new string('.', grid.width * grid.height);
                int levelMask = config.levelMask.value != 0 ? config.levelMask.value : LayerMask.GetMask(GameConfig.LevelLayerName);
                NavGridSurface.Bake(grid, collision.transform, levelMask);
                AssetDatabase.AddObjectToAsset(grid, container);
                report.Append(NavReport(grid, start));

                // the raid's managers and player
                var master = new GameObject("Game_Master");
                var authority = master.AddComponent<LocalCombatAuthority>();
                SetRef(authority, "config", config);
                master.AddComponent<HudController>();
                master.AddComponent<ResultScreenController>();
                master.AddComponent<FeedbackDirector>();
                PlayerRig rig = BuildPlayer(config, start, out Camera camera);
                if (raidLook)
                {
                    // the raid's own camera setup, post volume and first-person arms; no study hands, no camera light
                    Transform torch = camera.transform.Find("Demo_TorchLight");
                    if (torch != null) UnityEngine.Object.DestroyImmediate(torch.gameObject);
                    camera.backgroundColor = new Color(0.015f, 0.015f, 0.02f, 1f);
                    camera.nearClipPlane = 0.05f;
                    UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                    data.renderShadows = true;
                    data.requiresDepthTexture = true;
                    data.dithering = true;
                    data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    data.antialiasingQuality = AntialiasingQuality.High;
                    var profile = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>("Assets/Emberdelve/Settings/Emberdelve_Dungeon_Volume.asset");
                    if (profile != null)
                    {
                        var volume = new GameObject("Post_Volume_Dungeon").AddComponent<UnityEngine.Rendering.Volume>();
                        volume.isGlobal = true;
                        volume.sharedProfile = profile;
                    }
                }
                else BuildFirstPerson(camera, rig);
                if (masonryUrpLook) MasonryLighting(lamps, camera);
                var director = master.AddComponent<RunDirector>();
                SetRef(director, "config", config);
                SetRef(director, "fallbackClass", warrior);
                SetRef(director, "playerRig", rig);
                SetRef(director, "layout", layout);
                var so = new SerializedObject(director);
                SerializedProperty approved = so.FindProperty("approvedClasses");
                if (approved != null)
                {
                    approved.arraySize = archerClass != null ? 2 : 1;
                    approved.GetArrayElementAtIndex(0).objectReferenceValue = warrior;
                    if (archerClass != null) approved.GetArrayElementAtIndex(1).objectReferenceValue = archerClass;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // sentries: the raid's Hollow Servitor, with the study's body or its own
                var enemies = new GameObject("Enemies");
                (Vector3 p, float yaw, string n)[] posts = courtyard
                    ? new (Vector3 p, float yaw, string n)[]
                    {
                        (V3(2.9f, 0f, 8.5f), 200f, "Sentry_Fountain"),
                        (V3(-4.5f, 0f, 15.6f), 150f, "Sentry_NorthWalk"),
                        (V3(7.6f, 0f, 11.5f), 180f, "Sentry_EastWalk"),
                        (V3(-7.6f, 0f, 8f), 180f, "Sentry_WestWalk")
                    }
                    : new (Vector3 p, float yaw, string n)[]
                    {
                        (V3(0.5f, 0f, 8.5f), 180f, "Sentry_Nave"),
                        (V3(-2.5f, GY, 18.5f), 180f, "Sentry_CrossHall"),
                        (V3(5.5f, GY, 7.5f), 0f, "Sentry_Gallery")
                    };
                // Low-poly crypt only: the nave guard is the Oathbroken Knight (greatsword, eight Mixamo clips,
                // attack windows and bone-following damage zones from Emberdelve/Art/Rebuild Oathbroken Knight
                // Animation Study). The upper sentries stay Hollow Servitors.
                var knight = AssetDatabase.LoadAssetAtPath<EnemyData>(KnightDataPath);
                var knightVisual = AssetDatabase.LoadAssetAtPath<GameObject>(KnightPrefabPath);
                foreach (var post in posts)
                {
                    bool isKnight = !courtyard && !raidLook && post.n == "Sentry_Nave" && knight != null && knightVisual != null;
                    string agentName = isKnight ? "Knight_Nave" : post.n;
                    EnemyAgent agent = EnemyAgent.CreateForFloor(isKnight ? knight : servitor, grid, config, director,
                        enemies.transform, post.p, isKnight ? knightVisual : enemyVisual, agentName);
                    if (agent == null) { report.Append(" FAILED to create " + agentName + "."); continue; }
                    agent.transform.rotation = Quaternion.Euler(0, post.yaw, 0);
                    // The raid walks 2 m cells and turns for the next waypoint 0.85 m early. On this 1 m grid that cuts
                    // every corner: in Play two sentries wedged against the fountain and a column and never moved again.
                    var tuning = new SerializedObject(agent);
                    SerializedProperty tolerance = tuning.FindProperty("waypointTolerance");
                    if (tolerance != null) { tolerance.floatValue = 0.25f; tuning.ApplyModifiedPropertiesWithoutUndo(); }
                    else report.Append(" waypointTolerance not found on EnemyAgent.");
                    if (agent.GetComponent<HealthComponent>() == null) agent.gameObject.AddComponent<HealthComponent>();
                    VectorInt cell = grid.CellFromWorld(post.p);
                    report.Append(" " + agentName + " cell " + cell + (grid.IsWalkable(cell.x, cell.y) ? " walkable" : " NOT WALKABLE") + ".");
                }

                int tris = 0;
                foreach (UnityEngine.Object o in generated)
                {
                    AssetDatabase.AddObjectToAsset(o, container);
                    if (o is Mesh m) tris += m.triangles.Length / 3;
                }
                EditorUtility.SetDirty(layout);
                AssetDatabase.SaveAssets();
                if (lamps != null) lamps.Apply();
                EditorSceneManager.SaveScene(scene, scenePath);
                report.Insert(0, "Built " + scenePath + " (" + tris + " triangles, " + solids.Count + " colliders). ");
            }
            finally
            {
                raidStyle = false;
                masonryStyle = false;
                masonryUrpLook = false;
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            if (!keepOpen && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);
            return report.ToString();
        }

        /// <summary>Walkable cells per storey and whether the two storeys are joined for the monsters.</summary>
        private static string NavReport(NavGridData grid, Vector3 from)
        {
            int lower = 0, upper = 0, stair = 0;
            for (int y = 0; y < grid.height; y++)
                for (int x = 0; x < grid.width; x++)
                {
                    if (!grid.IsWalkable(x, y)) continue;
                    float h = grid.surfaceHeights[y * grid.width + x];
                    if (h < 0.1f) lower++; else if (h > GY - 0.1f && h < GY + 0.1f) upper++; else stair++;
                }
            VectorInt start = grid.CellFromWorld(from);
            var seen = new HashSet<VectorInt> { start };
            var queue = new Queue<VectorInt>();
            queue.Enqueue(start);
            int reachedUpper = 0;
            while (queue.Count > 0)
            {
                VectorInt c = queue.Dequeue();
                if (grid.surfaceHeights[c.y * grid.width + c.x] > GY - 0.1f) reachedUpper++;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        var nx = new VectorInt(c.x + dx, c.y + dy);
                        if (seen.Contains(nx) || !grid.CanTraverse(c.x, c.y, nx.x, nx.y)) continue;
                        seen.Add(nx);
                        queue.Enqueue(nx);
                    }
            }
            return "Nav: " + lower + " lower, " + stair + " stair/other, " + upper + " upper cells; from the start " + seen.Count + " cells are reachable, " + reachedUpper + " of them upstairs.";
        }

        /// <summary>
        /// Renders the demo camera to a PNG. The scene is loaded additively and isolated with its own scene culling
        /// mask, so the scene the user has open is neither replaced nor rendered.
        /// </summary>
        public static string Capture(string outPath, int width, int height, Vector3 playerPos, float yaw, float pitch, string scenePath = ScenePath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Leave Play mode first.";
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool opened = false;
            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                opened = true;
            }
            Scene previous = SceneManager.GetActiveScene();
            Camera cam = null;
            CryptDemoLamps lamps = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (cam == null) cam = root.GetComponentInChildren<Camera>();
                if (lamps == null) lamps = root.GetComponentInChildren<CryptDemoLamps>();
            }
            if (cam == null) return "No camera in " + scenePath;
            Transform pivot = cam.transform.parent, player = pivot.parent;
            Vector3 p0 = player.position;
            Quaternion r0 = player.rotation, c0 = pivot.localRotation;
            RenderTexture rt = null;
            try
            {
                SceneManager.SetActiveScene(scene);
                EditorSceneManager.SetSceneCullingMask(scene, CaptureMask);
                player.SetPositionAndRotation(playerPos, Quaternion.Euler(0, yaw, 0));
                pivot.localRotation = Quaternion.Euler(pitch, 0, 0);
                if (lamps != null) lamps.Apply();
                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                cam.overrideSceneCullingMask = CaptureMask;
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            finally
            {
                cam.targetTexture = null;
                cam.overrideSceneCullingMask = 0;
                player.SetPositionAndRotation(p0, r0);
                pivot.localRotation = c0;
                EditorSceneManager.SetSceneCullingMask(scene, EditorSceneManager.DefaultSceneCullingMask);
                if (rt != null) rt.Release();
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
            return "Captured " + outPath;
        }
    }
}
