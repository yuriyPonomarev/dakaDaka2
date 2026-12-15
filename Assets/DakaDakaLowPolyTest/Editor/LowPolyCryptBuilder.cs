using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace DakaDaka.LowPolyTest.EditorTools
{
    /// <summary>
    /// Builds the standalone low-poly crypt test scene (rounded low-poly forms, point-filtered pixel textures,
    /// warm torch against cool teal light). Nothing here touches raid scenes, prefabs or build settings.
    /// </summary>
    public static class LowPolyCryptBuilder
    {
        public const string Root = "Assets/DakaDakaLowPolyTest";
        public const string ScenePath = Root + "/LowPolyCrypt.unity";
        public const string AssetPath = Root + "/LowPolyCrypt_Generated.asset";
        public const string TorchAccentsPrefabPath = "Assets/Emberdelve/Prefabs/VFX/Pixelfx/PixelFx_TorchAccents.prefab";
        private const ulong CaptureMask = 1UL << 20;

        // ------------------------------------------------------------------ geometry accumulator

        private sealed class Part
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
        }

        private sealed class Geo
        {
            public readonly Dictionary<string, Part> parts = new Dictionary<string, Part>();
            public Matrix4x4 M = Matrix4x4.identity;
            private readonly System.Random r;
            private const float UvScale = 16f / 64f; // 16 texels per metre on 64 px tiles

            public Geo(System.Random r) { this.r = r; }

            private Part P(string m)
            {
                if (!parts.TryGetValue(m, out var p)) { p = new Part(); parts[m] = p; }
                return p;
            }

            public Vector2 RandOff() { return new Vector2(r.Next(64) / 64f, r.Next(64) / 64f); }

            public void TriUV(string m, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                var p = P(m);
                a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c);
                Vector3 nn = Vector3.Cross(b - a, c - a);
                if (nn.sqrMagnitude < 1e-12f) return;
                nn.Normalize();
                int i = p.v.Count;
                p.v.Add(a); p.v.Add(b); p.v.Add(c);
                p.n.Add(nn); p.n.Add(nn); p.n.Add(nn);
                p.uv.Add(ua); p.uv.Add(ub); p.uv.Add(uc);
                p.t.Add(i); p.t.Add(i + 1); p.t.Add(i + 2);
            }

            private static Vector2 Auto(Vector3 q, Vector3 nl, Vector2 off)
            {
                float ax = Mathf.Abs(nl.x), ay = Mathf.Abs(nl.y), az = Mathf.Abs(nl.z);
                Vector2 uv = ax >= ay && ax >= az ? new Vector2(q.z, q.y) : (ay >= az ? new Vector2(q.x, q.z) : new Vector2(q.x, q.y));
                return uv * UvScale + off;
            }

            /// <summary>Triangle wound so that it faces away from <paramref name="inside"/>.</summary>
            public void Tri(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Vector2 off)
            {
                Vector3 nl = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(nl, (a + b + c) / 3f - inside) < 0f) { var t = b; b = c; c = t; nl = -nl; }
                TriUV(m, a, b, c, Auto(a, nl, off), Auto(b, nl, off), Auto(c, nl, off));
            }

            public void Quad(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Vector2 off)
            {
                Tri(m, a, b, c, inside, off);
                Tri(m, a, c, d, inside, off);
            }

            /// <summary>Flat quad facing the point <paramref name="toward"/>, with a continuous texture.</summary>
            public void Plane(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 toward)
            {
                Vector3 centre = (a + b + c + d) / 4f;
                Quad(m, a, b, c, d, centre * 2f - toward, Vector2.zero);
            }

            public float BevelFrac = 0.2f, BevelMax = 0.055f;

            /// <summary>Runs <paramref name="body"/> with a local transform appended to the current one.</summary>
            public void With(Matrix4x4 local, Action body)
            {
                Matrix4x4 saved = M;
                M = saved * local;
                body();
                M = saved;
            }

            /// <summary>Triangle with explicit vertex normals; the winding follows the normals.</summary>
            public void TriN(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                Vector3 nl = Vector3.Cross(b - a, c - a);
                if (nl.sqrMagnitude < 1e-16f) return;
                if (Vector3.Dot(nl, na + nb + nc) < 0f)
                {
                    var t = b; b = c; c = t;
                    t = nb; nb = nc; nc = t;
                    var u = ub; ub = uc; uc = u;
                }
                var p = P(m);
                Matrix4x4 nm = M.inverse.transpose;
                int i = p.v.Count;
                p.v.Add(M.MultiplyPoint3x4(a)); p.v.Add(M.MultiplyPoint3x4(b)); p.v.Add(M.MultiplyPoint3x4(c));
                p.n.Add(nm.MultiplyVector(na).normalized); p.n.Add(nm.MultiplyVector(nb).normalized); p.n.Add(nm.MultiplyVector(nc).normalized);
                p.uv.Add(ua); p.uv.Add(ub); p.uv.Add(uc);
                p.t.Add(i); p.t.Add(i + 1); p.t.Add(i + 2);
            }

            public void TriNA(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector2 off)
            {
                Vector3 nl = Vector3.Cross(b - a, c - a);
                TriN(m, a, b, c, na, nb, nc, Auto(a, nl, off), Auto(b, nl, off), Auto(c, nl, off));
            }

            public void QuadN(string m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Vector2 off)
            {
                Vector3 nl = Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a);
                TriN(m, a, b, c, na, nb, nc, Auto(a, nl, off), Auto(b, nl, off), Auto(c, nl, off));
                TriN(m, a, c, d, na, nc, nd, Auto(a, nl, off), Auto(c, nl, off), Auto(d, nl, off));
            }

            private static readonly int[][] HexFaces =
            {
                new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 1, 2, 6, 5 }, new[] { 2, 3, 7, 6 }, new[] { 3, 0, 4, 7 }
            };

            /// <summary>
            /// Hexahedron with eased edges. Each chamfer carries the normals of the two faces it joins, so the
            /// faces stay flat while every edge reads as rounded. A negative bevel is chosen from the size.
            /// </summary>
            public void Hexa(string m, Vector3[] p, bool jitter = true, float bevel = -1f)
            {
                Vector3 c = Vector3.zero;
                for (int i = 0; i < 8; i++) c += p[i];
                c /= 8f;
                Vector2 off = jitter ? RandOff() : Vector2.zero;
                float shortest = float.MaxValue;
                foreach (var loop in HexFaces)
                    for (int k = 0; k < 4; k++) shortest = Mathf.Min(shortest, (p[loop[k]] - p[loop[(k + 1) % 4]]).magnitude);
                if (bevel < 0f) bevel = Mathf.Min(BevelMax, shortest * BevelFrac);
                bevel = Mathf.Min(bevel, shortest * 0.45f);
                if (bevel < 0.003f)
                {
                    Quad(m, p[0], p[1], p[2], p[3], c, off);
                    Quad(m, p[4], p[5], p[6], p[7], c, off);
                    for (int i = 0; i < 4; i++)
                    {
                        int j = (i + 1) % 4;
                        Quad(m, p[i], p[j], p[j + 4], p[i + 4], c, off);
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
                        int v = loop[k];
                        fc += p[v] / 4f;
                        q[f][v] = p[v] + bevel * ((p[loop[(k + 3) % 4]] - p[v]).normalized + (p[loop[(k + 1) % 4]] - p[v]).normalized);
                    }
                    Vector3 nn = Vector3.Cross(p[loop[1]] - p[loop[0]], p[loop[3]] - p[loop[0]]).normalized;
                    if (Vector3.Dot(nn, fc - c) < 0f) nn = -nn;
                    fn[f] = nn;
                    QuadN(m, q[f][loop[0]], q[f][loop[1]], q[f][loop[2]], q[f][loop[3]], nn, nn, nn, nn, off);
                }
                for (int f = 0; f < 6; f++)
                    for (int k = 0; k < 4; k++)
                    {
                        int u = HexFaces[f][k], v = HexFaces[f][(k + 1) % 4];
                        for (int h = f + 1; h < 6; h++)
                            if (Array.IndexOf(HexFaces[h], u) >= 0 && Array.IndexOf(HexFaces[h], v) >= 0)
                                QuadN(m, q[f][u], q[f][v], q[h][v], q[h][u], fn[f], fn[f], fn[h], fn[h], off);
                    }
                for (int v = 0; v < 8; v++)
                {
                    int a = -1, b = -1, d = -1;
                    for (int f = 0; f < 6; f++)
                        if (Array.IndexOf(HexFaces[f], v) >= 0)
                        {
                            if (a < 0) a = f; else if (b < 0) b = f; else d = f;
                        }
                    TriNA(m, q[a][v], q[b][v], q[d][v], fn[a], fn[b], fn[d], off);
                }
            }

            public void Box(string m, Vector3 c, Vector3 s, float topX = 1f, float topZ = 1f, float bevel = -1f)
            {
                float x = s.x / 2f, y = s.y / 2f, z = s.z / 2f;
                Hexa(m, new[]
                {
                    c + new Vector3(-x, -y, -z), c + new Vector3(x, -y, -z), c + new Vector3(x, -y, z), c + new Vector3(-x, -y, z),
                    c + new Vector3(-x * topX, y, -z * topZ), c + new Vector3(x * topX, y, -z * topZ),
                    c + new Vector3(x * topX, y, z * topZ), c + new Vector3(-x * topX, y, z * topZ)
                }, true, bevel);
            }

            /// <summary>Four-sided diamond prism along Y (blade section): half width w, half thickness t. Kept sharp.</summary>
            public void Diamond(string m, float y0, float y1, float w0, float t0, float w1, float t1)
            {
                Hexa(m, new[]
                {
                    new Vector3(-w0, y0, 0), new Vector3(0, y0, -t0), new Vector3(w0, y0, 0), new Vector3(0, y0, t0),
                    new Vector3(-w1, y1, 0), new Vector3(0, y1, -t1), new Vector3(w1, y1, 0), new Vector3(0, y1, t1)
                }, true, 0f);
            }

            private static Vector3 Rev(Vector2 q, float a) { return new Vector3(q.x * Mathf.Cos(a), q.y, q.x * Mathf.Sin(a)); }

            /// <summary>
            /// Smooth surface of revolution about local Y. The profile is (radius, height) points walked with the
            /// outside on the right: up the outer wall, inwards across a top. Neighbouring segments that meet at
            /// less than <paramref name="crease"/> degrees share normals, sharper ones keep a hard edge.
            /// </summary>
            public void Lathe(string m, Vector2[] prof, int n, float crease = 50f, float texScale = 1f)
            {
                Vector2 off = RandOff();
                int k = prof.Length - 1;
                var sn = new Vector2[k];
                float rMax = 0f;
                for (int i = 0; i < k; i++)
                {
                    Vector2 d = prof[i + 1] - prof[i];
                    sn[i] = d.sqrMagnitude > 1e-12f ? new Vector2(d.y, -d.x).normalized : Vector2.zero;
                }
                foreach (var q in prof) rMax = Mathf.Max(rMax, q.x);
                float ts = UvScale * texScale, v = 0f;
                for (int i = 0; i < k; i++)
                {
                    float len = (prof[i + 1] - prof[i]).magnitude;
                    if (len < 1e-6f) continue;
                    Vector2 n0 = i > 0 && sn[i - 1] != Vector2.zero && Vector2.Angle(sn[i - 1], sn[i]) < crease ? (sn[i - 1] + sn[i]).normalized : sn[i];
                    Vector2 n1 = i < k - 1 && sn[i + 1] != Vector2.zero && Vector2.Angle(sn[i], sn[i + 1]) < crease ? (sn[i] + sn[i + 1]).normalized : sn[i];
                    if (prof[i].x < 1e-5f && Mathf.Abs(sn[i].y) > 0.05f) n0 = new Vector2(0f, Mathf.Sign(sn[i].y));
                    if (prof[i + 1].x < 1e-5f && Mathf.Abs(sn[i].y) > 0.05f) n1 = new Vector2(0f, Mathf.Sign(sn[i].y));
                    bool cap = Mathf.Abs(sn[i].y) > 0.75f;
                    for (int j = 0; j < n; j++)
                    {
                        float a0 = Mathf.PI * 2f * j / n, a1 = Mathf.PI * 2f * (j + 1) / n;
                        Vector3 p00 = Rev(prof[i], a0), p01 = Rev(prof[i], a1), p10 = Rev(prof[i + 1], a0), p11 = Rev(prof[i + 1], a1);
                        Vector3 m00 = Rev(n0, a0), m01 = Rev(n0, a1), m10 = Rev(n1, a0), m11 = Rev(n1, a1);
                        Vector2 u00, u01, u10, u11;
                        if (cap)
                        {
                            u00 = new Vector2(p00.x, p00.z) * ts + off; u01 = new Vector2(p01.x, p01.z) * ts + off;
                            u10 = new Vector2(p10.x, p10.z) * ts + off; u11 = new Vector2(p11.x, p11.z) * ts + off;
                        }
                        else
                        {
                            float ua = a0 * rMax * ts, ub = a1 * rMax * ts;
                            u00 = new Vector2(ua, v * ts) + off; u01 = new Vector2(ub, v * ts) + off;
                            u10 = new Vector2(ua, (v + len) * ts) + off; u11 = new Vector2(ub, (v + len) * ts) + off;
                        }
                        TriN(m, p00, p10, p11, m00, m10, m11, u00, u10, u11);
                        TriN(m, p00, p11, p01, m00, m11, m01, u00, u11, u01);
                    }
                    v += len;
                }
            }

            /// <summary>Round limb from a to b; <paramref name="round"/> closes it with domed ends instead of flat caps.</summary>
            public void Tube(string m, Vector3 a, Vector3 b, float ra, float rb, int n, bool round = false)
            {
                Vector3 d = b - a;
                float len = d.magnitude;
                With(Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.up, d / len), Vector3.one), () =>
                {
                    if (round)
                        Lathe(m, new[]
                        {
                            new Vector2(0, -ra), new Vector2(ra * 0.707f, -ra * 0.707f), new Vector2(ra, 0),
                            new Vector2(rb, len), new Vector2(rb * 0.707f, len + rb * 0.707f), new Vector2(0, len + rb)
                        }, n, 180f);
                    else
                        Lathe(m, new[] { new Vector2(0, 0), new Vector2(ra, 0), new Vector2(rb, len), new Vector2(0, len) }, n);
                });
            }

            /// <summary>Low-poly ellipsoid.</summary>
            public void Ball(string m, Vector3 c, Vector3 radii, int n, int rings)
            {
                var prof = new Vector2[rings + 1];
                for (int i = 0; i <= rings; i++)
                {
                    float f = -Mathf.PI / 2f + Mathf.PI * i / rings;
                    prof[i] = new Vector2(i == 0 || i == rings ? 0f : Mathf.Cos(f), Mathf.Sin(f));
                }
                With(Matrix4x4.TRS(c, Quaternion.identity, radii), () => Lathe(m, prof, n, 180f, (radii.x + radii.y + radii.z) / 3f));
            }

            /// <summary>N-sided disc with its axis along Z.</summary>
            public void Disc(string m, Vector3 c, float radius, float thick, int n)
            {
                Vector2 off = RandOff();
                Vector3 f = c + Vector3.back * thick / 2f, b = c + Vector3.forward * thick / 2f;
                for (int i = 0; i < n; i++)
                {
                    float a0 = Mathf.PI * 2f * i / n, a1 = Mathf.PI * 2f * (i + 1) / n;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0) * radius, d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0) * radius;
                    Tri(m, f, f + d0, f + d1, c, off);
                    Tri(m, b, b + d0, b + d1, c, off);
                    Quad(m, f + d0, f + d1, b + d1, b + d0, c, off);
                }
            }
        }

        // ------------------------------------------------------------------ textures and materials

        private static float H(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 974711);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        private static float Grain(int x, int y, int s, float contrast)
        {
            float v = 0.5f * H(x >> 2, y >> 2, s) + 0.3f * H(x >> 1, y >> 1, s + 1) + 0.2f * H(x, y, s + 2);
            v = 1f + (v - 0.5f) * contrast;
            return Mathf.Round(v * 12f) / 12f;
        }

        private static Texture2D Tex(string name, int w, int h, Func<int, int, Color> f)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, anisoLevel = 0
            };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color c = f(x, y);
                    c.a = 1f;
                    px[y * w + x] = c;
                }
            t.SetPixels(px);
            t.Apply(false, false);
            return t;
        }

        private static Texture2D GrainTex(string name, Color baseColor, int seed, float contrast)
        {
            return Tex(name, 64, 64, (x, y) =>
            {
                Color c = baseColor * Grain(x, y, seed, contrast);
                c.r *= 1f + 0.08f * (H(x >> 2, y >> 2, seed + 9) - 0.5f);
                return c;
            });
        }

        private static Texture2D BrickTex(string name, Color baseColor, int seed)
        {
            return Tex(name, 64, 64, (x, y) =>
            {
                int row = y / 8;
                int xx = (x + (row % 2) * 8) % 64;
                if (xx % 16 == 0 || y % 8 == 0) return baseColor * 0.38f;
                float tone = 0.78f + 0.4f * H(xx / 16, row, seed + 20);
                return baseColor * tone * Grain(x, y, seed, 0.5f);
            });
        }

        private static readonly int[][] SlabCuts =
        {
            new[] { 0, 24, 48, 64 }, new[] { 0, 16, 40, 64 }, new[] { 0, 32, 48, 64 }, new[] { 0, 20, 44, 64 }
        };

        private static Texture2D FloorTex(string name, Color baseColor, int seed)
        {
            return Tex(name, 64, 64, (x, y) =>
            {
                int row = y / 16;
                int[] cuts = SlabCuts[row];
                int slab = 0;
                for (int i = 0; i < cuts.Length - 1; i++) if (x >= cuts[i] && x < cuts[i + 1]) slab = i;
                if (x == cuts[slab] || y % 16 == 0) return baseColor * 0.4f;
                float tone = 0.8f + 0.38f * H(slab, row, seed + 31);
                return baseColor * tone * Grain(x, y, seed, 0.45f);
            });
        }

        private static Texture2D WoodTex(string name, Color baseColor, int seed)
        {
            return Tex(name, 64, 64, (x, y) =>
            {
                if (y % 8 == 0) return baseColor * 0.5f;
                float tone = 0.82f + 0.3f * H(0, y / 8, seed + 3);
                float streak = 0.9f + 0.2f * H(x / 6, y, seed + 4);
                return baseColor * tone * streak;
            });
        }

        private static Texture2D BannerTex(string name)
        {
            Color cloth = new Color(0.42f, 0.07f, 0.06f), mark = new Color(0.86f, 0.74f, 0.52f);
            return Tex(name, 32, 64, (x, y) =>
            {
                Color bg = cloth * Grain(x, y, 77, 0.45f);
                if (x < 2 || x > 29) bg *= 0.7f;
                float dx = x - 15.5f, dy = y - 40f;
                float rad = Mathf.Sqrt(dx * dx + dy * dy);
                bool ring = Mathf.Abs(rad - 7f) < 1.1f;
                bool axis = (Mathf.Abs(dx) < 1f && dy < 14f && dy > -30f) || (Mathf.Abs(dy) < 1f && Mathf.Abs(dx) < 13f);
                bool diag = Mathf.Abs(Mathf.Abs(dx) - Mathf.Abs(dy)) < 1f && rad > 3f && rad < 11f;
                bool hub = rad < 2.2f;
                return ring || axis || diag || hub ? mark * Grain(x, y, 78, 0.2f) : bg;
            });
        }

        private static Material Lit(string name, Texture2D tex, Color color, float smoothness = 0f, float metallic = 0f, Color? emission = null, bool twoSided = false)
        {
            var m = new Material(Shader.Find("Emberdelve/Lit Speckle")) { name = name };
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (smoothness < 0.1f)
            {
                m.SetFloat("_SpecularHighlights", 0f);
                m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            }
            m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            if (twoSided) m.SetFloat("_Cull", 0f);
            return m;
        }

        private static Material Unlit(string name, Color hdr)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
            m.SetColor("_BaseColor", hdr);
            return m;
        }

        // ------------------------------------------------------------------ build state

        private static Dictionary<string, Material> mats;
        private static List<UnityEngine.Object> generated;
        private static System.Random rng;

        private static float R(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

        private static string Stone()
        {
            int k = rng.Next(10);
            return k < 4 ? "StoneA" : (k < 7 ? "StoneB" : "StoneC");
        }

        private static void MakeMaterials()
        {
            mats = new Dictionary<string, Material>();
            void Add(Material m, Texture2D t = null)
            {
                mats[m.name] = m;
                if (t != null) generated.Add(t);
                generated.Add(m);
            }
            Texture2D T(Texture2D t) { return t; }

            var sa = T(GrainTex("Tex_StoneA", new Color(0.50f, 0.46f, 0.42f), 1, 0.55f));
            var sb = T(GrainTex("Tex_StoneB", new Color(0.41f, 0.39f, 0.37f), 2, 0.55f));
            var sc = T(GrainTex("Tex_StoneC", new Color(0.57f, 0.50f, 0.42f), 3, 0.6f));
            var brick = T(BrickTex("Tex_Brick", new Color(0.46f, 0.43f, 0.40f), 4));
            var floor = T(FloorTex("Tex_Floor", new Color(0.43f, 0.40f, 0.37f), 5));
            var wood = T(WoodTex("Tex_Wood", new Color(0.36f, 0.21f, 0.11f), 6));
            var iron = T(GrainTex("Tex_Iron", new Color(0.23f, 0.22f, 0.21f), 7, 0.6f));
            var blade = T(GrainTex("Tex_Blade", new Color(0.60f, 0.61f, 0.63f), 8, 0.35f));
            var bone = T(GrainTex("Tex_Bone", new Color(0.80f, 0.74f, 0.60f), 9, 0.3f));
            var gold = T(GrainTex("Tex_Gold", new Color(0.95f, 0.70f, 0.18f), 10, 0.7f));
            var cloth = T(GrainTex("Tex_Cloth", new Color(0.42f, 0.07f, 0.06f), 11, 0.5f));
            var banner = T(BannerTex("Tex_Banner"));

            Add(Lit("StoneA", sa, Color.white), sa);
            Add(Lit("StoneB", sb, Color.white), sb);
            Add(Lit("StoneC", sc, Color.white), sc);
            Add(Lit("Brick", brick, Color.white), brick);
            Add(Lit("Floor", floor, Color.white), floor);
            Add(Lit("Wood", wood, Color.white), wood);
            Add(Lit("Iron", iron, Color.white, 0.25f, 0.6f), iron);
            Add(Lit("Blade", blade, Color.white, 0.4f, 0.8f), blade);
            Add(Lit("Bone", bone, Color.white), bone);
            Add(Lit("Gold", gold, Color.white, 0.45f, 0.9f, new Color(0.35f, 0.22f, 0.03f)), gold);
            Add(Lit("Cloth", cloth, Color.white, 0f, 0f, null, true), cloth);
            Add(Lit("Banner", banner, Color.white, 0f, 0f, null, true), banner);
            Add(Lit("Skin", null, new Color(0.82f, 0.61f, 0.49f)));
            Add(Lit("Wax", null, new Color(0.80f, 0.74f, 0.58f), 0f, 0f, new Color(0.25f, 0.14f, 0.04f)));
            Add(Lit("Dark", null, new Color(0.02f, 0.02f, 0.025f)));
            Add(Unlit("Flame", new Color(2.6f, 0.85f, 0.1f)));
            Add(Unlit("FlameCore", new Color(3.0f, 1.9f, 0.32f)));
            Add(Unlit("FlameTip", new Color(1.9f, 0.32f, 0.06f)));
        }

        private static GameObject Emit(Geo g, string name, Transform parent, bool collider, bool shadows, uint renderingLayer = 1u)
        {
            var root = new GameObject(name);
            if (parent != null) root.transform.SetParent(parent, false);
            foreach (var kv in g.parts)
            {
                if (kv.Value.v.Count == 0) continue;
                var mesh = new Mesh { name = name + "_" + kv.Key };
                if (kv.Value.v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(kv.Value.v);
                mesh.SetNormals(kv.Value.n);
                mesh.SetUVs(0, kv.Value.uv);
                mesh.SetTriangles(kv.Value.t, 0);
                mesh.RecalculateBounds();
                generated.Add(mesh);

                var go = new GameObject(kv.Key);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                Material mat = mats[kv.Key];
                mr.sharedMaterial = mat;
                mr.renderingLayerMask = renderingLayer;
                bool unlit = mat.shader.name.Contains("Unlit");
                mr.shadowCastingMode = shadows && !unlit ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (collider && !unlit) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            return root;
        }

        private static Light PointLight(string name, Transform parent, Vector3 pos, Color color, float intensity, float range, bool shadows)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowBias = 0.05f;
            l.shadowNormalBias = 0.3f;
            l.shadowNearPlane = 0.1f;
            return l;
        }

        // ------------------------------------------------------------------ architecture

        private struct Opening
        {
            public float uc, hw, spring;
            public Opening(float uc, float hw, float spring) { this.uc = uc; this.hw = hw; this.spring = spring; }
        }

        /// <summary>Wall of individual blocks along dirU with round-arched openings ringed by voussoirs.</summary>
        private static void BuildWall(Geo g, Vector3 origin, Vector3 dirU, float length, float height, float thick,
            Opening[] ops, Func<float, float, bool> skipBrick = null, Func<float, bool> skipVoussoir = null)
        {
            Matrix4x4 saved = g.M;
            g.M = Matrix4x4.TRS(origin, Quaternion.LookRotation(Vector3.Cross(dirU, Vector3.up), Vector3.up), Vector3.one);
            const float ch = 0.5f;
            int courses = Mathf.CeilToInt(height / ch - 0.001f);
            for (int c = 0; c < courses; c++)
            {
                float y0 = c * ch, y1 = Mathf.Min(height, y0 + ch);
                var ex = new List<Vector2>();
                if (ops != null)
                    foreach (var o in ops)
                    {
                        float half;
                        if (y0 < o.spring) half = o.hw;
                        else
                        {
                            float rr = o.hw + 0.25f, dy = y1 - o.spring;
                            if (dy >= rr) continue;
                            half = Mathf.Sqrt(rr * rr - dy * dy);
                        }
                        ex.Add(new Vector2(o.uc - half, o.uc + half));
                    }
                ex.Sort((p, q) => p.x.CompareTo(q.x));
                float bond = c % 2 == 0 ? 0f : 0.5f;
                float start = 0f;
                for (int k = 0; k <= ex.Count; k++)
                {
                    float end = k < ex.Count ? ex[k].x : length;
                    float s = start;
                    while (s < end - 0.02f)
                    {
                        float e = Mathf.Floor(s + bond + 1f) - bond + R(-0.08f, 0.08f);
                        if (e < s + 0.25f) e = s + 0.25f;
                        if (e > end - 0.25f) e = end;
                        float um = (s + e) / 2f, ym = (y0 + y1) / 2f;
                        if (skipBrick == null || !skipBrick(um, ym))
                            g.Box(Stone(), new Vector3(um, ym, R(-0.03f, 0.03f)), new Vector3(e - s, y1 - y0, thick + R(0f, 0.04f)));
                        s = e;
                    }
                    if (k < ex.Count) start = ex[k].y;
                }
            }
            if (ops != null)
                foreach (var o in ops)
                {
                    const int n = 11;
                    for (int i = 0; i < n; i++)
                    {
                        float a0 = Mathf.PI * i / n, a1 = Mathf.PI * (i + 1) / n;
                        if (skipVoussoir != null && skipVoussoir((a0 + a1) * 0.5f * Mathf.Rad2Deg)) continue;
                        bool key = i == n / 2;
                        float ri = o.hw, ro = o.hw + 0.5f + R(-0.03f, 0.05f) + (key ? 0.1f : 0f);
                        float t = (thick + 0.14f + (key ? 0.08f : 0f) + R(0f, 0.04f)) / 2f;
                        Vector3 Pt(float rad, float a, float z) { return new Vector3(o.uc + rad * Mathf.Cos(a), o.spring + rad * Mathf.Sin(a), z); }
                        g.Hexa(key ? "StoneC" : Stone(), new[]
                        {
                            Pt(ri, a0, -t), Pt(ro, a0, -t), Pt(ro, a1, -t), Pt(ri, a1, -t),
                            Pt(ri, a0, t), Pt(ro, a0, t), Pt(ro, a1, t), Pt(ri, a1, t)
                        });
                    }
                }
            g.M = saved;
        }

        private static Vector2 V(float r, float y) { return new Vector2(r, y); }

        /// <summary>Short solid cylinder with eased rims around local Y.</summary>
        private static void Band(Geo g, string m, float y0, float h, float r, int n)
        {
            float e = Mathf.Min(0.007f, h * 0.25f);
            g.Lathe(m, new[] { V(0, y0), V(r - e, y0), V(r, y0 + e), V(r, y0 + h - e), V(r - e, y0 + h), V(0, y0 + h) }, n);
        }

        /// <summary>Round hoop around local Y.</summary>
        private static void Hoop(Geo g, string m, float y, float radius, float t, int n)
        {
            g.Lathe(m, new[] { V(radius - t, y), V(radius, y - t), V(radius + t, y), V(radius, y + t), V(radius - t, y) }, n, 180f);
        }

        private static void Candle(Geo g, Vector3 p, float h)
        {
            g.With(Matrix4x4.Translate(p), () =>
            {
                g.Lathe("Wax", new[] { V(0, 0), V(0.03f, 0), V(0.027f, h), V(0.012f, h + 0.008f), V(0, h + 0.008f) }, 6);
                g.Lathe("FlameCore", new[] { V(0, h + 0.012f), V(0.014f, h + 0.026f), V(0.011f, h + 0.045f), V(0, h + 0.08f) }, 5, 180f);
            });
        }

        /// <summary>Barrel vault: a half ellipse of the given span and rise swept along <paramref name="axis"/>.</summary>
        private static void Vault(Geo g, string m, Vector3 origin, Vector3 axis, float length, Vector3 across, float span, float rise, int n)
        {
            const float uvs = 16f / 64f;
            float half = span / 2f, arc = 0f;
            Vector3 P(float th, float t) { return origin + axis * t + across * (half - half * Mathf.Cos(th)) + Vector3.up * (rise * Mathf.Sin(th)); }
            Vector3 N(float th) { return (across * (Mathf.Cos(th) / half) - Vector3.up * (Mathf.Sin(th) / rise)).normalized; }
            for (int k = 0; k < n; k++)
            {
                float t0 = Mathf.PI * k / n, t1 = Mathf.PI * (k + 1) / n;
                float seg = (P(t1, 0) - P(t0, 0)).magnitude;
                Vector3 a = P(t0, 0), b = P(t0, length), c = P(t1, length), d = P(t1, 0);
                Vector2 ua = new Vector2(0, arc) * uvs, ub = new Vector2(length, arc) * uvs, uc = new Vector2(length, arc + seg) * uvs, ud = new Vector2(0, arc + seg) * uvs;
                g.TriN(m, a, b, c, N(t0), N(t0), N(t1), ua, ub, uc);
                g.TriN(m, a, c, d, N(t0), N(t1), N(t1), ua, uc, ud);
                arc += seg;
            }
        }

        /// <summary>Round column with a moulded base and capital under a square abacus (top at 2.3 m).</summary>
        private static void Column(Geo g, Vector3 at)
        {
            g.With(Matrix4x4.Translate(at), () =>
            {
                g.Box("StoneB", new Vector3(0, 0.09f, 0), new Vector3(0.9f, 0.18f, 0.9f));
                g.Lathe("StoneC", new[] { V(0, 0.18f), V(0.41f, 0.18f), V(0.44f, 0.23f), V(0.41f, 0.29f), V(0.35f, 0.32f), V(0.33f, 0.4f), V(0, 0.4f) }, 10);
                g.Lathe("StoneA", new[] { V(0.33f, 0.4f), V(0.33f, 1.15f), V(0.31f, 1.92f) }, 10);
                g.Lathe("StoneC", new[] { V(0.31f, 1.92f), V(0.35f, 1.95f), V(0.31f, 1.99f), V(0.36f, 2.06f), V(0.44f, 2.14f), V(0.44f, 2.16f), V(0, 2.16f) }, 10);
                g.Box("StoneB", new Vector3(0, 2.23f, 0), new Vector3(0.94f, 0.14f, 0.96f));
            });
        }

        private static void Tomb(Geo g, Vector3 at, float yaw)
        {
            Matrix4x4 saved = g.M;
            g.M = Matrix4x4.TRS(at, Quaternion.Euler(0, yaw, 0), Vector3.one);
            g.Box("StoneB", new Vector3(0, 0.125f, 0), new Vector3(2.4f, 0.25f, 1.2f));
            g.Box("StoneA", new Vector3(0, 0.55f, 0), new Vector3(2.1f, 0.6f, 0.95f));
            for (int i = -2; i <= 2; i++) g.Box("StoneC", new Vector3(i * 0.42f, 0.55f, -0.49f), new Vector3(0.3f, 0.4f, 0.05f));
            g.Box("StoneC", new Vector3(0, 0.93f, 0), new Vector3(2.3f, 0.16f, 1.15f));
            // rounded lid: a half barrel lying along the tomb
            g.With(Matrix4x4.TRS(new Vector3(0, 1.01f, 0), Quaternion.FromToRotation(Vector3.up, Vector3.right), new Vector3(0.58f, 1f, 1f)), () =>
                g.Lathe("StoneA", new[] { V(0, -0.9f), V(0.33f, -0.9f), V(0.36f, -0.86f), V(0.36f, 0.86f), V(0.33f, 0.9f), V(0, 0.9f) }, 12));
            Candle(g, new Vector3(-0.98f, 1.01f, -0.38f), 0.22f);
            Candle(g, new Vector3(-0.86f, 1.01f, -0.44f), 0.14f);
            Candle(g, new Vector3(-1.02f, 1.01f, -0.22f), 0.17f);
            Candle(g, new Vector3(1.0f, 1.01f, -0.4f), 0.19f);
            Candle(g, new Vector3(1.38f, 0f, -0.75f), 0.28f);
            Candle(g, new Vector3(1.5f, 0f, -0.62f), 0.18f);
            Candle(g, new Vector3(1.3f, 0f, -0.6f), 0.12f);
            g.M = saved;
        }

        /// <summary>Irregular flagstones, each its own block with a slightly different height.</summary>
        private static void Slabs(Geo g, float x0, float x1, float z0, float z1)
        {
            float z = z0;
            int row = 0;
            while (z < z1 - 0.05f)
            {
                float d = R(0.9f, 1.4f);
                if (z + d > z1 - 0.5f) d = z1 - z;
                float x = x0 - (row % 2 == 0 ? 0f : R(0.3f, 0.7f));
                while (x < x1 - 0.05f)
                {
                    float xe = Mathf.Min(x1, x + R(0.9f, 1.8f));
                    if (x1 - xe < 0.5f) xe = x1;
                    float xs = Mathf.Max(x0, x);
                    float top = R(0f, 0.035f);
                    g.Box(Stone(), new Vector3((xs + xe) / 2f, (top - 0.1f) / 2f, z + d / 2f), new Vector3(xe - xs - 0.035f, 0.1f + top, d - 0.035f));
                    x = xe;
                }
                z += d;
                row++;
            }
        }

        private static void Architecture(Geo g)
        {
            // floors and ceilings
            g.Plane("StoneB", new Vector3(-9, -0.03f, -4), new Vector3(9, -0.03f, -4), new Vector3(9, -0.03f, 20), new Vector3(-9, -0.03f, 20), new Vector3(0, 5, 8));
            Slabs(g, -2.2f, 3.8f, -3.2f, 3.5f);
            Slabs(g, -1.4f, 1.6f, 3.5f, 4.3f);
            Slabs(g, -7f, 7f, 4.3f, 19f);
            // barrel vaults: one over the entry chamber, one over each bay of the hall
            Vault(g, "Brick", new Vector3(-2.27f, 3.3f, -3.27f), Vector3.forward, 6.84f, Vector3.right, 6.14f, 1.3f, 10);
            Vault(g, "Brick", new Vector3(-7.02f, 4.1f, 4.3f), Vector3.right, 14.04f, Vector3.forward, 6.42f, 0.9f, 10);
            Vault(g, "Brick", new Vector3(-7.02f, 4.1f, 11.28f), Vector3.right, 14.04f, Vector3.forward, 3.44f, 0.9f, 8);
            Vault(g, "Brick", new Vector3(-7.02f, 4.1f, 15.28f), Vector3.right, 14.04f, Vector3.forward, 3.74f, 0.9f, 8);

            // entry chamber: three block walls and the broken archway
            BuildWall(g, new Vector3(-2.5f, 0, -3.3f), Vector3.forward, 6.9f, 4.6f, 0.6f, null);
            BuildWall(g, new Vector3(4.1f, 0, -3.3f), Vector3.forward, 6.9f, 4.6f, 0.6f, null);
            BuildWall(g, new Vector3(-2.5f, 0, -3.5f), Vector3.right, 6.6f, 4.6f, 0.6f, null);
            BuildWall(g, new Vector3(-2.2f, 0, 3.9f), Vector3.right, 6.0f, 4.8f, 0.8f,
                new[] { new Opening(2.3f, 1.5f, 2.2f) },
                (u, y) => (u - 3.75f) * (u - 3.75f) + (y - 3.45f) * (y - 3.45f) < 0.85f * 0.85f,
                deg => deg > 12f && deg < 62f);

            // jagged remains hanging in the break
            Matrix4x4 saved = g.M;
            g.M = Matrix4x4.TRS(new Vector3(1.32f, 3.82f, 3.9f), Quaternion.Euler(4, 0, 22), Vector3.one);
            g.Box("StoneA", Vector3.zero, new Vector3(0.62f, 0.42f, 0.86f));
            g.M = Matrix4x4.TRS(new Vector3(1.98f, 3.22f, 3.88f), Quaternion.Euler(-3, 6, -17), Vector3.one);
            g.Box("StoneB", Vector3.zero, new Vector3(0.56f, 0.4f, 0.9f));
            g.M = Matrix4x4.TRS(new Vector3(0.98f, 4.12f, 3.92f), Quaternion.Euler(0, -4, 9), Vector3.one);
            g.Box("StoneC", Vector3.zero, new Vector3(0.7f, 0.42f, 0.84f));
            g.M = Matrix4x4.TRS(new Vector3(2.02f, 3.86f, 3.9f), Quaternion.Euler(6, 3, 31), Vector3.one);
            g.Box("StoneA", Vector3.zero, new Vector3(0.5f, 0.36f, 0.8f));
            g.M = saved;

            // the square pier with plinth and cornice
            g.Box("StoneB", new Vector3(2.3f, 0.175f, 3.9f), new Vector3(1.72f, 0.35f, 1.62f));
            for (float y = 0.35f; y < 3.55f; y += 0.5f)
            {
                float hgt = Mathf.Min(0.5f, 3.6f - y);
                if (rng.Next(3) == 0)
                    g.Box(Stone(), new Vector3(2.3f + R(-0.02f, 0.02f), y + hgt / 2f, 3.9f + R(-0.02f, 0.02f)), new Vector3(1.4f, hgt, 1.3f));
                else
                {
                    float cut = R(-0.25f, 0.25f);
                    g.Box(Stone(), new Vector3((1.6f + 2.3f + cut) / 2f, y + hgt / 2f, 3.9f + R(-0.03f, 0.03f)), new Vector3(0.7f + cut, hgt, 1.3f + R(0f, 0.04f)));
                    g.Box(Stone(), new Vector3((3.0f + 2.3f + cut) / 2f, y + hgt / 2f, 3.9f + R(-0.03f, 0.03f)), new Vector3(0.7f - cut, hgt, 1.3f + R(0f, 0.04f)));
                }
            }
            g.Box("StoneC", new Vector3(2.3f, 3.72f, 3.9f), new Vector3(1.76f, 0.24f, 1.66f));
            g.Box("StoneA", new Vector3(2.3f, 3.95f, 3.9f), new Vector3(1.56f, 0.22f, 1.46f));
            g.Box("StoneB", new Vector3(2.3f, 4.43f, 3.9f), new Vector3(1.42f, 0.74f, 1.32f));

            // banner on the pier
            g.Tube("Iron", new Vector3(1.8f, 3.34f, 3.19f), new Vector3(2.8f, 3.34f, 3.19f), 0.022f, 0.022f, 6);
            g.Ball("Iron", new Vector3(1.79f, 3.34f, 3.19f), Vector3.one * 0.04f, 6, 3);
            g.Ball("Iron", new Vector3(2.81f, 3.34f, 3.19f), Vector3.one * 0.04f, 6, 3);
            g.Tube("Iron", new Vector3(1.9f, 3.34f, 3.19f), new Vector3(1.9f, 3.34f, 3.28f), 0.016f, 0.016f, 5);
            g.Tube("Iron", new Vector3(2.7f, 3.34f, 3.19f), new Vector3(2.7f, 3.34f, 3.28f), 0.016f, 0.016f, 5);
            float[] tatter = { 1.62f, 1.38f, 1.7f, 1.3f, 1.55f };
            for (int i = 0; i < 5; i++)
            {
                float x0 = 1.9f + i * 0.16f, x1 = x0 + 0.16f, top = 3.33f, bot = 3.33f - tatter[i];
                float z = 3.17f - 0.012f * Mathf.Sin(i * 1.3f);
                float u0 = i / 5f, u1 = (i + 1) / 5f, vb = 1f - tatter[i] / 1.7f;
                g.TriUV("Banner", new Vector3(x0, bot, z), new Vector3(x0, top, z), new Vector3(x1, top, z), new Vector2(u0, vb), new Vector2(u0, 1), new Vector2(u1, 1));
                g.TriUV("Banner", new Vector3(x0, bot, z), new Vector3(x1, top, z), new Vector3(x1, bot + 0.06f, z), new Vector2(u0, vb), new Vector2(u1, 1), new Vector2(u1, vb + 0.035f));
            }

            // great hall shell
            g.Plane("Brick", new Vector3(-7, 0, 4.3f), new Vector3(-7, 0, 19), new Vector3(-7, 5.0f, 19), new Vector3(-7, 5.0f, 4.3f), new Vector3(0, 2, 10));
            g.Plane("Brick", new Vector3(7, 0, 4.3f), new Vector3(7, 0, 19), new Vector3(7, 5.0f, 19), new Vector3(7, 5.0f, 4.3f), new Vector3(0, 2, 10));
            g.Plane("Brick", new Vector3(-7, 0, 19), new Vector3(7, 0, 19), new Vector3(7, 4.8f, 19), new Vector3(-7, 4.8f, 19), new Vector3(0, 2, 10));
            g.Plane("Brick", new Vector3(-7, 0, 4.32f), new Vector3(-2.2f, 0, 4.32f), new Vector3(-2.2f, 4.8f, 4.32f), new Vector3(-7, 4.8f, 4.32f), new Vector3(-4, 2, 10));
            g.Plane("Brick", new Vector3(3.8f, 0, 4.32f), new Vector3(7, 0, 4.32f), new Vector3(7, 4.8f, 4.32f), new Vector3(3.8f, 4.8f, 4.32f), new Vector3(5, 2, 10));

            // two arcades
            var arches = new[] { new Opening(2.5f, 1.15f, 2.3f), new Opening(5.5f, 1.15f, 2.3f), new Opening(8.5f, 1.15f, 2.3f), new Opening(11.5f, 1.15f, 2.3f) };
            foreach (float z in new[] { 11f, 15f })
            {
                // the piers between the arches are round columns, so the wall leaves them out below the spring
                BuildWall(g, new Vector3(-7, 0, z), Vector3.right, 14f, 4.8f, 0.7f, arches,
                    (u, y) => y < 2.3f && (Mathf.Abs(u - 4f) < 0.36f || Mathf.Abs(u - 7f) < 0.36f || Mathf.Abs(u - 10f) < 0.36f));
                foreach (float x in new[] { -3f, 0f, 3f }) Column(g, new Vector3(x, 0, z));
            }

            // stair rising into the teal light behind the second arcade
            for (int i = 0; i < 9; i++)
            {
                float zf = 15.7f + 0.36f * i;
                g.Box(i % 2 == 0 ? "StoneB" : "StoneA", new Vector3(1.6f, 0.1f + 0.2f * i, (zf + 19f) / 2f), new Vector3(2.5f, 0.2f, 19f - zf));
            }
            g.Box("StoneC", new Vector3(0.22f, 1.0f, 17.4f), new Vector3(0.3f, 2.0f, 3.2f));
            g.Box("StoneC", new Vector3(2.98f, 1.0f, 17.4f), new Vector3(0.3f, 2.0f, 3.2f));

            // tombs with votive candles
            Tomb(g, new Vector3(0.5f, 0, 8.8f), 0f);
            Tomb(g, new Vector3(3.3f, 0, 9.7f), -12f);

            // rubble and stacked blocks at the foot of the arch
            g.Box("StoneA", new Vector3(-1.75f, 0.27f, 3.05f), new Vector3(0.62f, 0.54f, 0.6f));
            g.Box("StoneC", new Vector3(-1.7f, 0.78f, 3.12f), new Vector3(0.5f, 0.46f, 0.5f));
            g.Box("StoneB", new Vector3(-1.15f, 0.2f, 2.85f), new Vector3(0.5f, 0.4f, 0.46f));
            Vector3[] spots =
            {
                new Vector3(-0.85f, 0, 2.4f), new Vector3(-1.3f, 0, 2.2f), new Vector3(-0.6f, 0, 3.1f), new Vector3(-1.9f, 0, 2.3f),
                new Vector3(1.75f, 0, 2.6f), new Vector3(2.1f, 0, 2.9f), new Vector3(1.9f, 0, 3.0f), new Vector3(0.3f, 0, 3.3f),
                new Vector3(1.2f, 0, 4.9f), new Vector3(1.75f, 0, 5.2f), new Vector3(0.9f, 0, 5.6f), new Vector3(2.4f, 0, 5.0f),
                new Vector3(-1.0f, 0, 4.9f), new Vector3(2.6f, 0, 2.4f), new Vector3(3.1f, 0, 2.9f)
            };
            foreach (var sp in spots)
            {
                float sz = R(0.14f, 0.4f);
                g.M = Matrix4x4.TRS(sp + Vector3.up * sz * 0.38f, Quaternion.Euler(R(-12, 12), R(0, 360), R(-12, 12)), Vector3.one);
                g.Box(Stone(), Vector3.zero, new Vector3(sz * R(0.9f, 1.4f), sz * 0.8f, sz * R(0.8f, 1.2f)), 0.8f, 0.8f, sz * 0.22f);
            }
            g.M = saved;
        }

        // ------------------------------------------------------------------ props

        private static void Chest(Geo g)
        {
            g.Box("Wood", new Vector3(0, 0.25f, 0), new Vector3(0.9f, 0.5f, 0.55f));
            foreach (float x in new[] { -0.36f, 0f, 0.36f })
                g.Box("Iron", new Vector3(x, 0.25f, 0), new Vector3(0.07f, 0.52f, 0.58f));
            g.Box("Iron", new Vector3(0, 0.03f, 0), new Vector3(0.93f, 0.06f, 0.58f));
            g.Box("Iron", new Vector3(0, 0.36f, -0.29f), new Vector3(0.12f, 0.16f, 0.04f));
            g.Box("Gold", new Vector3(0, 0.47f, 0), new Vector3(0.8f, 0.08f, 0.46f));
            Matrix4x4 chest = g.M;
            Vector2[] coin = { V(0, -0.007f), V(0.031f, -0.007f), V(0.037f, 0f), V(0.031f, 0.007f), V(0, 0.007f) };
            for (int i = 0; i < 46; i++)
            {
                float x = R(-0.36f, 0.36f), z = R(-0.19f, 0.19f);
                float heap = 0.07f * (1f - Mathf.Abs(x) / 0.4f) + R(0f, 0.03f);
                g.M = chest * Matrix4x4.TRS(new Vector3(x, 0.52f + heap, z), Quaternion.Euler(R(-35, 35), R(0, 360), R(-35, 35)), Vector3.one);
                g.Lathe("Gold", coin, 8);
            }
            Vector3[] spilled = { new Vector3(-0.3f, 0.012f, -0.42f), new Vector3(0.12f, 0.012f, -0.5f), new Vector3(0.4f, 0.012f, -0.4f), new Vector3(-0.62f, 0.012f, -0.2f) };
            foreach (var sp in spilled)
            {
                g.M = chest * Matrix4x4.TRS(sp, Quaternion.Euler(0, R(0, 360), 0), Vector3.one);
                g.Lathe("Gold", coin, 8);
            }

            // domed lid thrown open on its back hinge
            Vector3 hinge = new Vector3(0, 0.5f, 0.275f);
            g.M = chest * Matrix4x4.Translate(hinge) * Matrix4x4.Rotate(Quaternion.Euler(105, 0, 0)) * Matrix4x4.Translate(-hinge);
            Vector3 Rad(float th) { return new Vector3(0, Mathf.Sin(th), -Mathf.Cos(th)); }
            Vector3 Pt(float x, float th, float rad) { return new Vector3(x, 0.5f, 0) + Rad(th) * rad; }
            void Shell(string m, float xa, float xb, float ri, float ro, float a0, float a1, bool sides)
            {
                Vector3 r0 = Rad(a0), r1 = Rad(a1);
                g.QuadN(m, Pt(xa, a0, ro), Pt(xb, a0, ro), Pt(xb, a1, ro), Pt(xa, a1, ro), r0, r0, r1, r1, Vector2.zero);
                g.QuadN(m, Pt(xa, a0, ri), Pt(xb, a0, ri), Pt(xb, a1, ri), Pt(xa, a1, ri), -r0, -r0, -r1, -r1, Vector2.zero);
                if (!sides) return;
                g.QuadN(m, Pt(xa, a0, ri), Pt(xa, a0, ro), Pt(xa, a1, ro), Pt(xa, a1, ri), Vector3.left, Vector3.left, Vector3.left, Vector3.left, Vector2.zero);
                g.QuadN(m, Pt(xb, a0, ri), Pt(xb, a0, ro), Pt(xb, a1, ro), Pt(xb, a1, ri), Vector3.right, Vector3.right, Vector3.right, Vector3.right, Vector2.zero);
            }
            void Rim(string m, float xa, float xb, float ri, float ro)
            {
                foreach (float a in new[] { 0f, Mathf.PI })
                    g.QuadN(m, Pt(xa, a, ri), Pt(xb, a, ri), Pt(xb, a, ro), Pt(xa, a, ro), Vector3.down, Vector3.down, Vector3.down, Vector3.down, Vector2.zero);
            }
            const int seg = 8;
            Vector3 mid = new Vector3(0, 0.6f, 0);
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * i / seg, a1 = Mathf.PI * (i + 1) / seg;
                Shell("Wood", -0.45f, 0.45f, 0.235f, 0.275f, a0, a1, false);
                foreach (float x in new[] { -0.36f, 0f, 0.36f }) Shell("Iron", x - 0.035f, x + 0.035f, 0.225f, 0.29f, a0, a1, true);
                foreach (float x in new[] { -0.45f, 0.45f })
                {
                    g.Tri("Wood", new Vector3(x, 0.5f, 0), Pt(x, a0, 0.275f), Pt(x, a1, 0.275f), mid, Vector2.zero);
                    g.Tri("Wood", new Vector3(x * 0.98f, 0.5f, 0), Pt(x * 0.98f, a0, 0.275f), Pt(x * 0.98f, a1, 0.275f), new Vector3(x * 2f, 0.6f, 0), Vector2.zero);
                }
            }
            Rim("Wood", -0.45f, 0.45f, 0.235f, 0.275f);
            foreach (float x in new[] { -0.36f, 0f, 0.36f }) Rim("Iron", x - 0.035f, x + 0.035f, 0.225f, 0.29f);
            g.M = chest;
        }

        private static void Skeleton(Geo g)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                g.Ball("Bone", new Vector3(0.11f * s, 0.035f, 0.05f), new Vector3(0.045f, 0.035f, 0.12f), 6, 3);
                g.Tube("Bone", new Vector3(0.11f * s, 0.08f, 0), new Vector3(0.11f * s, 0.5f, 0), 0.024f, 0.03f, 6, true);
                g.Ball("Bone", new Vector3(0.11f * s, 0.52f, 0.008f), Vector3.one * 0.046f, 6, 3);
                g.Tube("Bone", new Vector3(0.11f * s, 0.55f, 0), new Vector3(0.11f * s, 0.95f, 0), 0.03f, 0.037f, 6, true);
                g.Ball("Bone", new Vector3(0.2f * s, 1.5f, 0), Vector3.one * 0.05f, 6, 3);
                g.Tube("Bone", new Vector3(0.21f * s, 1.46f, 0), new Vector3(0.21f * s, 1.2f, 0), 0.026f, 0.022f, 6, true);
                g.Ball("Bone", new Vector3(0.21f * s, 1.18f, 0), Vector3.one * 0.034f, 6, 3);
                g.Tube("Bone", new Vector3(0.21f * s, 1.18f, 0.02f), new Vector3(0.21f * s, 1.18f, 0.26f), 0.022f, 0.019f, 6, true);
                g.Ball("Bone", new Vector3(0.21f * s, 1.18f, 0.29f), new Vector3(0.034f, 0.042f, 0.036f), 6, 3);
                g.Ball("Dark", new Vector3(0.04f * s, 1.712f, 0.098f), new Vector3(0.027f, 0.029f, 0.02f), 6, 3);
            }
            g.Ball("Bone", new Vector3(0, 0.98f, 0), new Vector3(0.165f, 0.08f, 0.09f), 8, 4);
            g.Tube("Bone", new Vector3(0, 1.04f, -0.035f), new Vector3(0, 1.5f, -0.035f), 0.026f, 0.024f, 6, true);
            for (int i = 0; i < 5; i++)
            {
                float rad = 0.125f + 0.016f * Mathf.Sin(i * 0.8f + 0.4f);
                g.With(Matrix4x4.TRS(new Vector3(0, 1.2f + 0.062f * i, 0.01f), Quaternion.identity, new Vector3(1f, 1f, 0.72f)),
                    () => Hoop(g, "Bone", 0f, rad, 0.016f, 10));
            }
            g.Box("Bone", new Vector3(0, 1.33f, 0.1f), new Vector3(0.05f, 0.28f, 0.02f));
            g.Ball("Dark", new Vector3(0, 1.32f, 0.01f), new Vector3(0.1f, 0.17f, 0.062f), 8, 4);
            g.Tube("Bone", new Vector3(-0.18f, 1.49f, 0), new Vector3(0.18f, 1.49f, 0), 0.02f, 0.02f, 6, true);
            g.Tube("Bone", new Vector3(0, 1.5f, 0), new Vector3(0, 1.62f, 0), 0.023f, 0.023f, 6);
            g.Box("Bone", new Vector3(0, 1.59f, 0.04f), new Vector3(0.12f, 0.05f, 0.12f), 1.1f, 1f);
            g.Ball("Bone", new Vector3(0, 1.715f, 0.012f), new Vector3(0.095f, 0.1f, 0.112f), 8, 5);
            g.Ball("Dark", new Vector3(0, 1.662f, 0.112f), new Vector3(0.012f, 0.02f, 0.012f), 5, 3);
            g.Box("Dark", new Vector3(0, 1.612f, 0.1f), new Vector3(0.1f, 0.012f, 0.02f));

            // spear in the right hand
            g.Tube("Wood", new Vector3(0.21f, 0f, 0.29f), new Vector3(0.21f, 2.2f, 0.29f), 0.017f, 0.015f, 6);
            g.Ball("Iron", new Vector3(0.21f, 2.22f, 0.29f), new Vector3(0.028f, 0.036f, 0.028f), 6, 3);
            Matrix4x4 body = g.M;
            g.M = body * Matrix4x4.Translate(new Vector3(0.21f, 0, 0.29f));
            g.Diamond("Blade", 2.25f, 2.36f, 0.012f, 0.008f, 0.05f, 0.012f);
            g.Diamond("Blade", 2.36f, 2.62f, 0.05f, 0.012f, 0.002f, 0.002f);
            g.M = body;

            // round domed shield on the left arm
            g.With(Matrix4x4.TRS(new Vector3(-0.25f, 1.12f, 0.35f), Quaternion.FromToRotation(Vector3.up, Vector3.forward), Vector3.one), () =>
            {
                g.Lathe("Iron", new[] { V(0, -0.015f), V(0.325f, -0.015f), V(0.335f, 0f), V(0.325f, 0.022f), V(0.29f, 0.026f) }, 12);
                g.Lathe("Wood", new[] { V(0.29f, 0.026f), V(0.16f, 0.05f), V(0, 0.06f) }, 12, 180f);
                g.Ball("Iron", new Vector3(0, 0.06f, 0), new Vector3(0.075f, 0.04f, 0.075f), 8, 3);
            });

            // tattered loincloth
            float[] len = { 0.36f, 0.5f, 0.3f, 0.44f };
            for (int i = 0; i < 4; i++)
            {
                g.Box("Cloth", new Vector3(-0.105f + 0.07f * i, 0.93f - len[i] / 2f, 0.085f), new Vector3(0.068f, len[i], 0.012f));
                g.Box("Cloth", new Vector3(-0.105f + 0.07f * i, 0.93f - len[3 - i] * 0.4f, -0.085f), new Vector3(0.068f, len[3 - i] * 0.8f, 0.012f));
            }
            g.With(Matrix4x4.TRS(new Vector3(0, 0.95f, 0), Quaternion.identity, new Vector3(1f, 1f, 0.58f)), () => Band(g, "Wood", -0.024f, 0.048f, 0.17f, 10));
        }

        private static void Fist(Geo g, float side)
        {
            // local frame of the held shaft: Y along the shaft, -Z towards the eye; side = +1 puts the palm on +X
            g.Ball("Skin", new Vector3(0.05f * side, -0.002f, 0.008f), new Vector3(0.036f, 0.062f, 0.052f), 8, 4);
            for (int i = 0; i < 4; i++)
            {
                float y = -0.04f + 0.0245f * i;
                float reach = i == 0 ? 0.062f : (i == 3 ? 0.066f : 0.074f);
                float r = i == 0 ? 0.0118f : 0.013f;
                float x1 = (0.034f - reach + 0.006f) * side;
                Vector3 knuckle = new Vector3(0.036f * side, y, -0.046f);
                Vector3 bend = new Vector3(x1, y, -0.04f);
                g.Ball("Skin", knuckle, Vector3.one * (r * 1.25f), 6, 3);
                g.Tube("Skin", knuckle, bend, r, r * 0.95f, 6, true);
                g.Tube("Skin", bend, new Vector3(x1, y, 0.012f), r * 0.95f, r * 0.85f, 6, true);
            }
            // thumb lying over the index finger
            Vector3 t0 = new Vector3(0.042f * side, 0.048f, -0.018f), t1 = new Vector3(-0.004f * side, 0.066f, -0.042f), t2 = new Vector3(-0.04f * side, 0.058f, -0.038f);
            g.Tube("Skin", t0, t1, 0.017f, 0.0145f, 6, true);
            g.Tube("Skin", t1, t2, 0.0145f, 0.012f, 6, true);
        }

        private static void Forearm(Geo g, Vector3 wrist, Vector3 elbow)
        {
            Vector3 d = wrist - elbow;
            float l = d.magnitude;
            g.With(Matrix4x4.TRS(elbow, Quaternion.FromToRotation(Vector3.up, d.normalized), new Vector3(1f, 1f, 0.9f)), () =>
                g.Lathe("Skin", new[] { V(0, 0), V(0.092f, 0), V(0.098f, l * 0.25f), V(0.08f, l * 0.6f), V(0.058f, l * 0.93f), V(0.05f, l), V(0, l) }, 8));
        }

        private static bool AttachTorchAccents(Transform flameBase)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TorchAccentsPrefabPath);
            if (prefab == null || flameBase.parent.Find(prefab.name) != null) return false;
            var accents = (GameObject)PrefabUtility.InstantiatePrefab(prefab, flameBase.parent);
            accents.transform.localPosition = flameBase.localPosition;
            return true;
        }

        public static string InstallTorchAccents()
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (scene.isLoaded && scene.isDirty)
                throw new InvalidOperationException("Save the open LowPolyCrypt scene before installing torch accents.");
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var torch = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<LowPolyFlicker>(true))
                    .Single(flicker => flicker.tongues.Length > 0);
                if (!AttachTorchAccents(torch.tongues[0])) return $"{ScenePath} already has torch accents";
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException($"Could not save {ScenePath}.");
                return $"{ScenePath} now has torch accents";
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }

        private static void Hands(Transform cameraT, out Light torchLight, out Transform[] tongues)
        {
            const uint handLayer = 2u; // lit only by the dedicated hand light, never blown out by the torch
            var hands = new GameObject("Hands");
            hands.transform.SetParent(cameraT, false);

            // --- left hand with the torch
            Vector3 tBase = new Vector3(-0.70f, -0.58f, 0.78f), tTop = new Vector3(-0.62f, 0.07f, 0.87f);
            Vector3 tDir = (tTop - tBase).normalized;
            float len = (tTop - tBase).magnitude;
            Matrix4x4 torchM = Matrix4x4.TRS(tBase, Quaternion.FromToRotation(Vector3.up, tDir), Vector3.one);
            var g = new Geo(rng) { M = torchM };
            g.Lathe("Wood", new[] { V(0, 0), V(0.023f, 0), V(0.029f, 0.012f), V(0.03f, len * 0.5f), V(0.036f, len), V(0, len) }, 8);
            Band(g, "Iron", len - 0.175f, 0.035f, 0.046f, 8);
            Band(g, "Iron", len - 0.06f, 0.045f, 0.053f, 8);
            // flared fire bowl, four bars and a hoop around the flame
            g.Lathe("Iron", new[] { V(0, len - 0.02f), V(0.05f, len - 0.02f), V(0.062f, len + 0.02f), V(0.09f, len + 0.1f), V(0.076f, len + 0.1f), V(0.052f, len + 0.03f), V(0, len + 0.03f) }, 8);
            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * (0.25f + 0.5f * i);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                g.Tube("Iron", dir * 0.083f + Vector3.up * (len + 0.09f), dir * 0.094f + Vector3.up * (len + 0.16f), 0.009f, 0.009f, 5, true);
                g.Tube("Iron", dir * 0.094f + Vector3.up * (len + 0.16f), dir * 0.082f + Vector3.up * (len + 0.215f), 0.009f, 0.008f, 5, true);
            }
            Hoop(g, "Iron", len + 0.215f, 0.082f, 0.011f, 8);
            float hold = 0.36f;
            g.M = torchM * Matrix4x4.TRS(new Vector3(0, hold, 0), Quaternion.identity, Vector3.one * 1.3f);
            Fist(g, -1f);
            g.M = Matrix4x4.identity;
            Forearm(g, torchM.MultiplyPoint3x4(new Vector3(-0.07f, hold - 0.01f, 0.03f)), new Vector3(-1.3f, -0.9f, 0.5f));
            Emit(g, "LeftHand_Torch", hands.transform, false, false, handLayer);

            // flame tongues, each its own object so the flicker can stretch them
            Vector3 fire = torchM.MultiplyPoint3x4(new Vector3(0, len + 0.1f, 0));
            var defs = new (Vector3 p, float w, float h, string m)[]
            {
                (new Vector3(0, 0, 0), 0.13f, 0.16f, "FlameCore"),
                (new Vector3(0.015f, 0.08f, 0.0f), 0.125f, 0.3f, "Flame"),
                (new Vector3(-0.055f, 0.1f, 0.01f), 0.075f, 0.3f, "Flame"),
                (new Vector3(0.06f, 0.12f, -0.01f), 0.065f, 0.26f, "FlameTip"),
                (new Vector3(-0.01f, 0.3f, 0.0f), 0.055f, 0.24f, "FlameTip"),
                (new Vector3(-0.065f, 0.02f, -0.035f), 0.05f, 0.16f, "FlameCore"),
                (new Vector3(0.035f, 0.03f, -0.05f), 0.055f, 0.24f, "FlameCore"),
                (new Vector3(-0.02f, 0.14f, -0.045f), 0.045f, 0.2f, "FlameCore")
            };
            var list = new List<Transform>();
            foreach (var d in defs)
            {
                // teardrop tongue, slightly leaning
                var fg = new Geo(rng) { M = Matrix4x4.Rotate(Quaternion.Euler(R(-7f, 7f), R(0f, 360f), R(-7f, 7f))) };
                float w = d.w * 0.56f, h = d.h;
                fg.Lathe(d.m, new[] { V(0, 0), V(w * 0.85f, h * 0.06f), V(w, h * 0.25f), V(w * 0.88f, h * 0.5f), V(w * 0.56f, h * 0.76f), V(w * 0.22f, h * 0.93f), V(0, h) }, 6, 180f);
                var go = Emit(fg, "Tongue", hands.transform, false, false, handLayer);
                go.transform.localPosition = fire + d.p;
                list.Add(go.transform);
            }
            tongues = list.ToArray();
            AttachTorchAccents(tongues[0]);
            torchLight = PointLight("TorchLight", hands.transform, fire + new Vector3(0.05f, 0.12f, -0.1f), new Color(1f, 0.76f, 0.52f), 6.5f, 13f, true);
            Light handLight = PointLight("HandLight", hands.transform, new Vector3(-0.2f, 0.35f, 0.15f), new Color(1f, 0.82f, 0.62f), 1.0f, 3.5f, false);
            handLight.GetUniversalAdditionalLightData().renderingLayers = handLayer;

            // --- right hand with the sword
            Vector3 grip = new Vector3(0.7f, -0.27f, 0.8f);
            Vector3 sDir = new Vector3(0.2f, 1f, 0.26f).normalized;
            Matrix4x4 swordM = Matrix4x4.TRS(grip, Quaternion.LookRotation(Vector3.ProjectOnPlane(new Vector3(0.38f, 0f, 1f), sDir), sDir), Vector3.one * 1.2f);
            var s = new Geo(rng) { M = swordM };
            s.With(Matrix4x4.Scale(new Vector3(1f, 1f, 0.88f)), () =>
                s.Lathe("Wood", new[] { V(0, -0.09f), V(0.016f, -0.09f), V(0.021f, -0.02f), V(0.018f, 0.09f), V(0, 0.09f) }, 8));
            s.Ball("Iron", new Vector3(0, -0.122f, 0), new Vector3(0.036f, 0.036f, 0.03f), 8, 4);
            s.Tube("Iron", new Vector3(-0.125f, 0.105f, 0), new Vector3(0.125f, 0.105f, 0), 0.015f, 0.015f, 6);
            s.Ball("Iron", new Vector3(-0.13f, 0.105f, 0), Vector3.one * 0.022f, 6, 3);
            s.Ball("Iron", new Vector3(0.13f, 0.105f, 0), Vector3.one * 0.022f, 6, 3);
            s.Ball("Iron", new Vector3(0, 0.105f, 0), new Vector3(0.036f, 0.026f, 0.03f), 8, 4);
            s.Diamond("Blade", 0.122f, 0.72f, 0.04f, 0.01f, 0.03f, 0.008f);
            s.Diamond("Blade", 0.72f, 0.86f, 0.03f, 0.008f, 0.001f, 0.001f);
            s.M = swordM * Matrix4x4.Scale(Vector3.one * 1.08f);
            Fist(s, 1f);
            s.M = Matrix4x4.identity;
            Forearm(s, swordM.MultiplyPoint3x4(new Vector3(0.062f, -0.01f, 0.025f)), new Vector3(1.32f, -0.92f, 0.5f));
            Emit(s, "RightHand_Sword", hands.transform, false, false, handLayer);
        }

        // ------------------------------------------------------------------ scene assembly

        [MenuItem("DakaDaka/Low Poly Test/Build Crypt Scene")]
        public static void BuildMenu() { Debug.Log(Build(false)); }

        /// <summary>Builds and saves the scene additively, then closes it unless <paramref name="keepOpen"/>.</summary>
        public static string Build(bool keepOpen)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene old = SceneManager.GetSceneByPath(ScenePath);
            if (old.IsValid() && old.isLoaded)
            {
                if (SceneManager.sceneCount == 1) return "The test scene is the only open scene; open another scene first.";
                EditorSceneManager.CloseScene(old, true);
            }

            rng = new System.Random(20261128);
            generated = new List<UnityEngine.Object>();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            int tris = 0;
            try
            {
                MakeMaterials();

                RenderSettings.skybox = null;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.05f, 0.06f, 0.08f);
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogColor = new Color(0.012f, 0.03f, 0.04f);
                RenderSettings.fogDensity = 0.035f;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.reflectionIntensity = 0f;

                var world = new GameObject("Crypt");
                var arch = new Geo(rng);
                Architecture(arch);
                Emit(arch, "Architecture", world.transform, true, true);

                var chest = new Geo(rng);
                Chest(chest);
                var chestGo = Emit(chest, "Chest", world.transform, true, true);
                chestGo.transform.SetPositionAndRotation(new Vector3(1.0f, 0.03f, 2.7f), Quaternion.Euler(0, 20, 0));

                var skeleton = new Geo(rng);
                Skeleton(skeleton);
                var skeletonGo = Emit(skeleton, "SkeletonSentry", world.transform, false, true);
                skeletonGo.transform.SetPositionAndRotation(new Vector3(-1.1f, 0.03f, 6.4f), Quaternion.Euler(0, 172, 0));

                var lights = new GameObject("Lights");
                var candle = PointLight("Candles_Tomb1", lights.transform, new Vector3(-0.3f, 1.55f, 8.35f), new Color(1f, 0.68f, 0.34f), 3.2f, 6.5f, true);
                PointLight("Candles_Tomb1_Floor", lights.transform, new Vector3(1.9f, 0.5f, 8.0f), new Color(1f, 0.62f, 0.26f), 1.6f, 3.5f, false);
                PointLight("Candles_Tomb2", lights.transform, new Vector3(3.1f, 1.5f, 9.2f), new Color(1f, 0.68f, 0.34f), 2.2f, 5.5f, false);
                PointLight("Teal_Stair", lights.transform, new Vector3(1.6f, 3.7f, 17.6f), new Color(0.12f, 0.85f, 0.9f), 34f, 11f, true);
                PointLight("Teal_Fill", lights.transform, new Vector3(-2.2f, 3.6f, 13f), new Color(0.12f, 0.7f, 0.85f), 7f, 9f, false);
                PointLight("Gold_Glint", lights.transform, new Vector3(1.0f, 0.95f, 2.6f), new Color(1f, 0.8f, 0.35f), 0.7f, 1.7f, false);
                var candleFlicker = candle.gameObject.AddComponent<LowPolyFlicker>();
                candleFlicker.fire = candle;
                candleFlicker.tongues = new Transform[0];
                candleFlicker.amount = 0.12f;

                var player = new GameObject("Player");
                player.transform.position = new Vector3(-0.3f, 0.06f, 0f);
                var cc = player.AddComponent<CharacterController>();
                cc.height = 1.8f; cc.radius = 0.33f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.3f;
                var camGo = new GameObject("Eyes");
                camGo.tag = "MainCamera";
                camGo.transform.SetParent(player.transform, false);
                camGo.transform.localPosition = new Vector3(0, 1.65f, 0);
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 68f; cam.nearClipPlane = 0.04f; cam.farClipPlane = 60f;
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
                cam.allowHDR = true;
                camGo.AddComponent<AudioListener>();
                var camData = cam.GetUniversalAdditionalCameraData();
                camData.renderPostProcessing = true;
                camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

                Hands(camGo.transform, out Light torch, out Transform[] tongues);
                var flicker = torch.gameObject.AddComponent<LowPolyFlicker>();
                flicker.fire = torch;
                flicker.tongues = tongues;
                var walker = player.AddComponent<LowPolyWalker>();
                walker.eyes = camGo.transform;
                walker.hands = camGo.transform.Find("Hands");

                // post-processing
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "LowPolyCrypt_Generated";
                var bloom = profile.Add<Bloom>(true);
                bloom.threshold.Override(1.0f); bloom.intensity.Override(0.7f); bloom.scatter.Override(0.6f);
                var tone = profile.Add<Tonemapping>(true);
                tone.mode.Override(TonemappingMode.Neutral);
                var vig = profile.Add<Vignette>(true);
                vig.intensity.Override(0.33f); vig.smoothness.Override(0.45f);
                var grade = profile.Add<ColorAdjustments>(true);
                grade.contrast.Override(10f); grade.saturation.Override(-4f); grade.postExposure.Override(0f);
                var volGo = new GameObject("PostVolume");
                var vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true; vol.priority = 10f; vol.sharedProfile = profile;

                // persist generated objects in one container asset
                if (AssetDatabase.LoadMainAssetAtPath(AssetPath) != null) AssetDatabase.DeleteAsset(AssetPath);
                AssetDatabase.CreateAsset(profile, AssetPath);
                foreach (var comp in profile.components) AssetDatabase.AddObjectToAsset(comp, profile);
                foreach (var o in generated)
                {
                    AssetDatabase.AddObjectToAsset(o, profile);
                    if (o is Mesh m) tris += m.triangles.Length / 3;
                }
                AssetDatabase.SaveAssets();

                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            if (!keepOpen && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);
            return "Built " + ScenePath + " (" + tris + " triangles)";
        }

        /// <summary>
        /// Renders the scene's own camera to a PNG. The scene is loaded additively and isolated with its own
        /// scene culling mask, so the scene the user has open is neither replaced nor rendered.
        /// </summary>
        public static string Capture(string outPath, int width, int height, Vector3 playerPos, float yaw, float pitch)
        {
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = false;
            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                opened = true;
            }
            Scene previous = SceneManager.GetActiveScene();
            Camera cam = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                cam = root.GetComponentInChildren<Camera>();
                if (cam != null) break;
            }
            if (cam == null) return "No camera in " + ScenePath;

            Transform player = cam.transform.parent;
            Vector3 p0 = player.position; Quaternion r0 = player.rotation, c0 = cam.transform.localRotation;
            RenderTexture rt = null;
            try
            {
                SceneManager.SetActiveScene(scene);
                EditorSceneManager.SetSceneCullingMask(scene, CaptureMask);
                player.SetPositionAndRotation(playerPos, Quaternion.Euler(0, yaw, 0));
                cam.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
                DynamicGI.UpdateEnvironment();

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
                cam.transform.localRotation = c0;
                EditorSceneManager.SetSceneCullingMask(scene, EditorSceneManager.DefaultSceneCullingMask);
                if (rt != null) rt.Release();
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
            return "Captured " + outPath;
        }
    }
}
