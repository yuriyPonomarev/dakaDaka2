#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    // Architectural relief for the flat module walls: plinth, cornice, pilasters, blind arches and rough
    // stones, built from primitives on every exposed wall run and merged into a few meshes per room.
    // No colliders, default layer: navigation and furniture collision ignore it.
    public static class DungeonWallRelief
    {
        public const string GroupName = "Wall_Relief";
        const string Folder = "Assets/Emberdelve/Art/Generated/WallRelief";
        const string SurfaceFolder = "Assets/Emberdelve/Art/Generated/DungeonSurfaces";
        const float Step = .5f;
        const float MinRun = 1.5f;
        const float DoorClear = 2.6f;
        const float LeverClear = 1.2f;
        const float Tol = .01f;
        const float Foot = .43f;

        sealed class Face
        {
            public Vector3 o, u, n;
            public float length, bottomY, topY;
            public bool ruin, basalt;
            public HashSet<Collider> owners = new();
            public HashSet<Renderer> ownerRenderers = new();
            public float[] smax, smin;
        }
        sealed class Run { public float a, b, yF; }
        sealed class Piece { public Vector3 c; public Quaternion q; public Vector3 size; public string mat; }
        sealed class Feature
        {
            public readonly List<Piece> pieces = new();
            public int cls; // 0 plinth, 1 cornice, 2 pilaster, 3 bay
            public int run;
            public float s;
            public Bounds b;
            public Face face;
        }

        static int Hash(string s) { unchecked { int h = 17; foreach (char c in s) h = h * 31 + c; return h; } }
        static bool Overlap(Bounds a, Bounds b, float tolerance)
            => Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x) > tolerance
            && Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y) > tolerance
            && Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z) > tolerance;

        sealed class Ctx
        {
            public GameObject room;
            public Collider[] blockers;
            public List<(Renderer r, Bounds b)> obstacles = new();
            public Vector3[] doorways;
            public List<Bounds> secret = new();
            public System.Random rng;
            public Face face;
            public int runIndex;

            public Ctx(GameObject room)
            {
                this.room = room;
                var group = room.transform.Find(GroupName);
                blockers = room.GetComponentsInChildren<Collider>(false)
                    .Where(c => c.enabled && !c.isTrigger && (group == null || !c.transform.IsChildOf(group))).ToArray();
                // Furnishing validation compares whole-item bounds, so each item (and tabletop piece) is one obstacle.
                var furniture = room.transform.Find(DungeonLayoutFurnishing.GroupName);
                if (furniture != null)
                    foreach (Transform item in furniture)
                    {
                        AddUnion(item);
                        foreach (Transform sub in item) if (sub.name.StartsWith("Top_")) AddUnion(sub);
                    }
                foreach (var r in room.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled || (group != null && r.transform.IsChildOf(group)) || (furniture != null && r.transform.IsChildOf(furniture))) continue;
                    if (r.name == "Floor" || r.name == "Worn_Flagstones" || r.name == "Roof") continue;
                    if (r is MeshRenderer || r is SkinnedMeshRenderer || r is ParticleSystemRenderer) obstacles.Add((r, r.bounds));
                }
                var t = room.transform;
                doorways = new[] { t.TransformPoint(new Vector3(0, 0, 18)), t.TransformPoint(new Vector3(0, 0, -18)), t.TransformPoint(new Vector3(18, 0, 0)), t.TransformPoint(new Vector3(-18, 0, 0)) };
                foreach (var tr in room.GetComponentsInChildren<Transform>(true))
                    if (tr.name == "Secret_Lever" || tr.name == "Concealed_Stone_Panel")
                    {
                        var b = new Bounds(tr.position, Vector3.zero);
                        foreach (var r in tr.GetComponentsInChildren<Renderer>(true)) b.Encapsulate(r.bounds);
                        foreach (var c in tr.GetComponentsInChildren<Collider>(true)) b.Encapsulate(c.bounds);
                        b.Expand(LeverClear * 2f);
                        secret.Add(b);
                    }
            }

            void AddUnion(Transform item)
            {
                var rs = item.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled).ToArray();
                if (rs.Length == 0) return;
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                obstacles.Add((null, b));
            }

            public bool FirstHit(Ray ray, float max, out Collider hitC, out float dist, out Vector3 normal)
            {
                hitC = null; dist = max; normal = Vector3.up; bool any = false;
                foreach (var c in blockers)
                {
                    if (!c.bounds.IntersectRay(ray, out float bd) || bd > max) continue;
                    if (c.Raycast(ray, out var h, max) && h.distance < dist) { dist = h.distance; hitC = c; normal = h.normal; any = true; }
                }
                return any;
            }

            public bool InsideBox(Vector3 p)
            {
                foreach (var c in blockers)
                    if (c is BoxCollider && c.bounds.Contains(p) && (c.ClosestPoint(p) - p).sqrMagnitude < 1e-6f) return true;
                return false;
            }

            public bool NearDoorway(Vector3 p, float radius)
            {
                foreach (var d in doorways) if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(d.x, d.z)) < radius) return true;
                return false;
            }

            public bool Clear(Bounds b)
            {
                foreach (var d in doorways)
                    if (b.SqrDistance(new Vector3(d.x, b.center.y, d.z)) < DoorClear * DoorClear) return false;
                foreach (var s in secret) if (Overlap(b, s, 0f)) return false;
                foreach (var (r, ob) in obstacles)
                {
                    if (face.ownerRenderers.Contains(r)) continue;
                    if (Overlap(b, ob, Tol)) return false;
                }
                return true;
            }
        }

        // ---------------------------------------------------------------- faces

        static bool Skip(Transform t, Transform room)
        {
            for (var p = t; p != null && p != room; p = p.parent)
            {
                string n = p.name;
                if (n.StartsWith("Layout_Furnishings") || n.StartsWith("Layout_Lighting") || n == GroupName || n.StartsWith("Hidden_Reliquary")
                    || n.StartsWith("Closure_") || n.StartsWith("Socket_") || n.StartsWith("Arch_") || n.StartsWith("Layout_Stairs")
                    || n.EndsWith("Stairs") || n.Contains("Tread") || n.Contains("Gallery_Deck") || n.StartsWith("Step_") || n.StartsWith("Chamfered"))
                    return true;
                foreach (var mb in p.GetComponents<MonoBehaviour>())
                {
                    if (mb == null) continue;
                    string tn = mb.GetType().Name;
                    if (tn.Contains("Door") || tn.Contains("Secret") || tn.Contains("Lever")) return true;
                }
            }
            return false;
        }

        static bool IsBasalt(Renderer r) => r != null && r.sharedMaterial != null && (r.sharedMaterial.name.Contains("Basalt") || r.sharedMaterial.name.Contains("Infernal"));

        static List<Face> CollectFaces(GameObject room)
        {
            var faces = new List<Face>();
            var rt = room.transform;
            foreach (var box in room.GetComponentsInChildren<BoxCollider>(false))
            {
                if (box.isTrigger || !box.enabled || Skip(box.transform, rt)) continue;
                var t = box.transform;
                if (Mathf.Abs(t.up.y) < .99f) continue;
                var sc = t.lossyScale;
                var size = Vector3.Scale(box.size, new Vector3(Mathf.Abs(sc.x), Mathf.Abs(sc.y), Mathf.Abs(sc.z)));
                if (size.y < 2.8f) continue;
                Vector3 cw = t.TransformPoint(box.center);
                var rend = box.GetComponent<Renderer>();
                for (int ax = 0; ax < 2; ax++)
                    for (int sg = -1; sg <= 1; sg += 2)
                    {
                        Vector3 axis = ax == 0 ? t.right : t.forward; axis.y = 0; axis.Normalize();
                        float half = (ax == 0 ? size.x : size.z) / 2f, other = ax == 0 ? size.z : size.x;
                        if (other < MinRun) continue;
                        Vector3 n = axis * sg, fc = cw + n * half;
                        var ln = rt.InverseTransformDirection(n); var lc = rt.InverseTransformPoint(fc);
                        if ((Mathf.Abs(ln.x) > .7f && ln.x * lc.x > 0 && Mathf.Abs(lc.x) > 17.9f) || (Mathf.Abs(ln.z) > .7f && ln.z * lc.z > 0 && Mathf.Abs(lc.z) > 17.9f)) continue;
                        var u = Vector3.Cross(Vector3.up, n);
                        var f = new Face
                        {
                            n = n, u = u, o = new Vector3(fc.x, 0, fc.z) - u * other / 2f, length = other,
                            bottomY = cw.y - size.y / 2f, topY = cw.y + size.y / 2f, basalt = IsBasalt(rend)
                        };
                        f.owners.Add(box);
                        foreach (var r in box.GetComponentsInChildren<Renderer>(true)) f.ownerRenderers.Add(r);
                        faces.Add(f);
                    }
            }
            foreach (var g in rt.GetComponentsInChildren<Transform>(false))
            {
                if (!g.name.StartsWith("RuinedWall_")) continue;
                Vector3 nl;
                switch (g.name.Substring("RuinedWall_".Length))
                {
                    case "H_P": nl = new Vector3(0, 0, -1); break;
                    case "H_N": nl = new Vector3(0, 0, 1); break;
                    case "V_P": nl = new Vector3(-1, 0, 0); break;
                    case "V_N": nl = new Vector3(1, 0, 0); break;
                    default: continue;
                }
                var meshes = g.GetComponentsInChildren<MeshCollider>(false).Where(c => c.enabled && !c.isTrigger).ToArray();
                if (meshes.Length == 0) continue;
                Vector3 n = rt.TransformDirection(nl).normalized, u = Vector3.Cross(Vector3.up, n);
                Vector3 centre = rt.TransformPoint(-nl * 17.55f);
                var f = new Face
                {
                    n = n, u = u, o = new Vector3(centre.x, 0, centre.z) - u * 17f, length = 34f, ruin = true,
                    bottomY = rt.position.y, topY = float.NaN
                };
                foreach (var c in meshes) f.owners.Add(c);
                foreach (var r in g.GetComponentsInChildren<Renderer>(true)) f.ownerRenderers.Add(r);
                f.basalt = IsBasalt(g.GetComponentInChildren<Renderer>());
                faces.Add(f);
            }
            return faces;
        }

        static readonly float[] RuinHeights = { .3f, 1f, 2f, 3f };

        static List<Run> Sample(Ctx ctx, Face f)
        {
            int count = Mathf.FloorToInt(f.length / Step);
            var ok = new bool[count]; var floor = new float[count];
            f.smax = new float[count]; f.smin = new float[count];
            for (int i = 0; i < count; i++) ok[i] = SampleOk(ctx, f, i, out floor[i], out f.smax[i], out f.smin[i]);
            var runs = new List<Run>();
            int start = -1; float y0 = 0, sum = 0; int n = 0;
            void Close(int endIndex)
            {
                if (start >= 0 && (endIndex - start) * Step >= MinRun - 1e-4f)
                    runs.Add(new Run { a = (start + .5f) * Step, b = (endIndex + .5f) * Step, yF = sum / n });
                start = -1; n = 0; sum = 0;
            }
            for (int i = 0; i < count; i++)
            {
                if (!ok[i]) { Close(i - 1); continue; }
                if (start >= 0 && Mathf.Abs(floor[i] - y0) > .06f) Close(i - 1);
                if (start < 0) { start = i; y0 = floor[i]; }
                sum += floor[i]; n++;
            }
            Close(count - 1);
            return runs;
        }

        static bool SampleOk(Ctx ctx, Face f, int i, out float floorY, out float smax, out float smin)
        {
            floorY = 0; smax = -9; smin = 9;
            float s = (i + .5f) * Step;
            Vector3 baseP = f.o + f.u * s;
            if (ctx.NearDoorway(baseP, DoorClear + .3f)) return false;
            foreach (var sb in ctx.secret) if (sb.Contains(new Vector3(baseP.x, sb.center.y, baseP.z))) return false;
            float[] hs = f.ruin ? RuinHeights : new[] { f.bottomY + .3f, f.bottomY + 2f };
            float startD = f.ruin ? .9f : .6f, reach = startD + (f.ruin ? .9f : .4f);
            foreach (float h in hs)
            {
                var origin = baseP + Vector3.up * h + f.n * startD;
                if (ctx.InsideBox(origin)) return false;
                if (!ctx.FirstHit(new Ray(origin, -f.n), reach, out var c, out float dist, out var normal)) return false;
                if (!f.owners.Contains(c) || Vector3.Dot(normal, f.n) < .8f) return false;
                float surf = startD - dist;
                if (!f.ruin && Mathf.Abs(surf) > .03f) return false;
                if (f.ruin && Mathf.Abs(surf) > .5f) return false;
                smax = Mathf.Max(smax, surf); smin = Mathf.Min(smin, surf);
            }
            if (f.ruin) { if (smax - smin > .3f) return false; } else { smax = 0; smin = 0; }
            var fo = baseP + Vector3.up * (f.bottomY + 1f) + f.n * .6f;
            if (ctx.InsideBox(fo)) return false;
            if (!ctx.FirstHit(new Ray(fo, Vector3.down), 1.5f, out _, out float fd, out var fn)) return false;
            floorY = fo.y - fd;
            return fn.y > .7f && Mathf.Abs(floorY - f.bottomY) <= .2f;
        }

        static void Span(Face f, float s0, float s1, out float mx, out float mn)
        {
            mx = 0; mn = 0;
            if (!f.ruin) return;
            int lo = Mathf.Clamp(Mathf.FloorToInt(s0 / Step), 0, f.smax.Length - 1), hi = Mathf.Clamp(Mathf.FloorToInt(s1 / Step), 0, f.smax.Length - 1);
            mx = -9; mn = 9;
            for (int i = lo; i <= hi; i++)
            {
                if (f.smax[i] < -5) continue;
                mx = Mathf.Max(mx, f.smax[i]); mn = Mathf.Min(mn, f.smin[i]);
            }
            if (mx < -5) { mx = 0; mn = 0; }
        }

        // ---------------------------------------------------------------- geometry

        static Feature NewFeature(int cls, float s, int run) => new Feature { cls = cls, s = s, run = run };

        static void Box(Face f, Feature feat, string mat, float s0, float s1, float y0, float y1, float back, float front, float roll = 0)
        {
            var baseQ = Quaternion.LookRotation(f.n, Vector3.up);
            feat.pieces.Add(new Piece
            {
                c = f.o + f.u * ((s0 + s1) / 2f) + Vector3.up * ((y0 + y1) / 2f) + f.n * ((back + front) / 2f),
                q = Quaternion.AngleAxis(roll, f.n) * baseQ,
                size = new Vector3(s1 - s0, y1 - y0, front - back),
                mat = mat
            });
        }

        static Bounds PieceBounds(Piece p)
        {
            var b = new Bounds(p.c, Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(p.c + p.q * Vector3.Scale(p.size * .5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
            return b;
        }

        static void BuildRun(Ctx ctx, Face f, Run r, List<Feature> output, ref int pieceRejected)
        {
            var rng = ctx.rng;
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            string stone = f.basalt ? "basalt" : "stone";
            float yF = r.yF, a = r.a, b = r.b, len = b - a;
            float back0 = f.ruin ? .06f : .002f;
            var feats = new List<Feature>();
            float yT = f.topY;
            bool cornice = !f.ruin && !float.IsNaN(yT) && yT - yF <= 6f;
            float hP = R(.42f, .5f);

            // pilaster centres
            var pil = new List<float>();
            if (len > 5f)
            {
                float u0 = a + .8f, u1 = b - .8f, U = u1 - u0;
                if (U < 0) U = 0;
                int kMin = Mathf.CeilToInt(U / 6.5f) + 1, kMax = Mathf.FloorToInt(U / 4.5f) + 1;
                int k = kMax < 2 ? 1 : (kMin <= kMax ? kMin : kMax);
                if (k == 1) pil.Add((a + b) / 2f);
                else for (int i = 0; i < k; i++) pil.Add(u0 + U * i / (k - 1));
            }

            // plinth between pilaster feet
            var cursor = a;
            var spans = new List<(float, float)>();
            foreach (float p in pil) { spans.Add((cursor, p - Foot - .006f)); cursor = p + Foot + .006f; }
            spans.Add((cursor, b));
            foreach (var (s0, s1) in spans)
            {
                float L = s1 - s0;
                if (L < .3f) continue;
                int n = Mathf.Max(1, Mathf.RoundToInt(L / 1f));
                var w = new float[n]; float wsum = 0;
                for (int i = 0; i < n; i++) { w[i] = R(.8f, 1.2f); wsum += w[i]; }
                float x = s0;
                for (int i = 0; i < n; i++)
                {
                    float x1 = i == n - 1 ? s1 : x + L * w[i] / wsum;
                    float lo = x + (i > 0 ? .006f : 0), hi = x1 - (i < n - 1 ? .006f : 0);
                    Span(f, lo, hi, out float mx, out float mn);
                    var feat = NewFeature(0, (lo + hi) / 2f, ctx.runIndex);
                    Box(f, feat, stone, lo, hi, yF - .008f, yF + hP + R(-.03f, .03f), mn - back0, mx + .16f + R(-.02f, .02f));
                    feats.Add(feat);
                    x = x1;
                }
            }

            // cornice
            float bandBot = cornice ? yT - .39f : 0;
            if (cornice)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(len / 3f));
                for (int i = 0; i < n; i++)
                {
                    float lo = a + len * i / n + (i > 0 ? .006f : 0), hi = a + len * (i + 1) / n - (i < n - 1 ? .006f : 0);
                    Span(f, lo, hi, out float mx, out float mn);
                    var feat = NewFeature(1, (lo + hi) / 2f, ctx.runIndex);
                    Box(f, feat, stone, lo, hi, yT - .39f, yT - .10f, mn - back0, mx + .2f);
                    Box(f, feat, stone, lo, hi, yT - .11f, yT - .01f, mn - back0, mx + .28f);
                    feats.Add(feat);
                }
            }

            // pilasters
            foreach (float p in pil)
            {
                Span(f, p - Foot, p + Foot, out float mx, out float mn);
                float capBot = cornice ? bandBot - .17f : yF + 3.4f, capTop = cornice ? bandBot + .01f : capBot + .18f;
                var feat = NewFeature(2, p, ctx.runIndex);
                Box(f, feat, stone, p - Foot, p + Foot, yF - .008f, yF + hP + .06f, mn - back0, mx + .26f);
                Box(f, feat, stone, p - .35f, p + .35f, yF + hP + .03f, capBot + .03f, mn - back0, mx + .22f);
                Box(f, feat, stone, p - Foot, p + Foot, capBot, capTop, mn - back0, mx + .30f);
                feats.Add(feat);
            }

            // bays
            var edges = new List<float> { a };
            foreach (float p in pil) { edges.Add(p - Foot); edges.Add(p + Foot); }
            edges.Add(b);
            int bay = 0;
            for (int e = 0; e + 1 < edges.Count; e += 2)
            {
                float bs = edges[e], be = edges[e + 1], W = be - bs;
                if (W <= 3f) continue;
                float top = float.IsNaN(yT) ? yF + 4f : yT;
                if (bay % 2 == 0 && top - yF >= 3f) ArchBay(ctx, f, feats, stone, bs, be, yF, top, hP, back0, R);
                else
                {
                    StoneBay(ctx, f, feats, stone, bs, be, yF, top, back0, R, rng);
                    if (rng.NextDouble() < .25) DamageBay(ctx, f, feats, stone, bs, be, yF, top, back0, R);
                }
                bay++;
            }

            foreach (var feat in feats)
            {
                feat.b = PieceBounds(feat.pieces[0]);
                foreach (var p in feat.pieces) feat.b.Encapsulate(PieceBounds(p));
                ctx.face = f; feat.face = f;
                if (ctx.Clear(feat.b)) output.Add(feat); else pieceRejected++;
            }
        }

        static void ArchBay(Ctx ctx, Face f, List<Feature> feats, string stone, float bs, float be, float yF, float top, float hP, float back0, Func<float, float, float> R)
        {
            float W = be - bs, cx = (bs + be) / 2f;
            float A = Mathf.Min(2.8f, W - .9f), rx = A / 2f - .15f, ry = .5f * rx;
            float ySp = Mathf.Min(yF + 2f, top - .6f - ry - .15f);
            if (rx < .6f || ySp < yF + 1.2f) return;
            Span(f, cx - A / 2f, cx + A / 2f, out float mx, out float mn);
            float back = mn - back0;
            var feat = NewFeature(3, cx, ctx.runIndex);
            foreach (int sg in new[] { -1, 1 })
                Box(f, feat, stone, cx + sg * rx - .15f, cx + sg * rx + .15f, yF + .3f, ySp, back, mx + .12f);
            int nV = 5 + (int)(R(0f, 3f)); if (nV > 7) nV = 7;
            for (int i = 0; i < nV; i++)
            {
                float t0 = Mathf.PI - i * Mathf.PI / nV, t1 = Mathf.PI - (i + 1) * Mathf.PI / nV, tm = (t0 + t1) / 2f;
                var e0 = new Vector2(rx * Mathf.Cos(t0), ry * Mathf.Sin(t0)); var e1 = new Vector2(rx * Mathf.Cos(t1), ry * Mathf.Sin(t1));
                float chord = Vector2.Distance(e0, e1) * 1.04f;
                float ang = Mathf.Atan2(ry * Mathf.Cos(tm), -rx * Mathf.Sin(tm)) * Mathf.Rad2Deg;
                var mid = new Vector2(rx * Mathf.Cos(tm), ry * Mathf.Sin(tm));
                var baseQ = Quaternion.LookRotation(f.n, Vector3.up);
                feat.pieces.Add(new Piece
                {
                    c = f.o + f.u * (cx + mid.x) + Vector3.up * (ySp + mid.y) + f.n * ((back + mx + .12f) / 2f),
                    q = Quaternion.AngleAxis(ang, f.n) * baseQ,
                    size = new Vector3(chord, .3f, mx + .12f - back),
                    mat = stone
                });
            }
            float win = rx - .15f - .01f, ryIn = ry - .15f;
            Box(f, feat, "shadow", cx - win, cx + win, yF + .3f, ySp, back, mx + .03f);
            float[] ts = { 0f, .55f, .85f, .98f };
            if (ryIn > .05f)
                for (int k = 0; k < 3; k++)
                    Box(f, feat, "shadow", cx - win * Mathf.Sqrt(1f - ts[k + 1] * ts[k + 1]) * .98f, cx + win * Mathf.Sqrt(1f - ts[k + 1] * ts[k + 1]) * .98f,
                        ySp + ryIn * ts[k], ySp + ryIn * ts[k + 1], back, mx + .031f + .001f * k);
            feats.Add(feat);
        }

        static void StoneBay(Ctx ctx, Face f, List<Feature> feats, string stone, float bs, float be, float yF, float top, float back0, Func<float, float, float> R, System.Random rng)
        {
            int target = 4 + rng.Next(5);
            var placed = new List<Rect>();
            float maxY = Mathf.Min(3.2f, top - yF - .6f);
            for (int attempt = 0; attempt < 40 && placed.Count < target; attempt++)
            {
                float w = R(.25f, .6f), h = R(.18f, .4f), proud = R(.04f, .12f);
                if (be - bs < w + .5f || maxY - h < .6f) continue;
                float sc = R(bs + .25f + w / 2f, be - .25f - w / 2f), y0 = R(.6f, maxY - h);
                var rect = new Rect(sc - w / 2f - .1f, y0 - .1f, w + .2f, h + .2f);
                if (placed.Any(p => p.Overlaps(rect))) continue;
                placed.Add(rect);
                Span(f, sc - w / 2f, sc + w / 2f, out float mx, out float mn);
                var feat = NewFeature(3, sc, ctx.runIndex);
                Box(f, feat, stone, sc - w / 2f, sc + w / 2f, yF + y0, yF + y0 + h, mn - back0, mx + proud, R(-5f, 5f));
                feats.Add(feat);
            }
        }

        static void DamageBay(Ctx ctx, Face f, List<Feature> feats, string stone, float bs, float be, float yF, float top, float back0, Func<float, float, float> R)
        {
            float cx = R(bs + .8f, be - .8f), cy = R(1f, Mathf.Max(1.1f, Mathf.Min(2.6f, top - yF - .8f)));
            Span(f, cx - .9f, cx + .9f, out float mx, out float mn);
            var feat = NewFeature(3, cx, ctx.runIndex);
            int n = 2 + (R(0, 1) > .5f ? 1 : 0);
            for (int i = 0; i < n; i++)
            {
                float w = R(.35f, .6f), h = R(.25f, .4f), proud = .15f + .017f * i + R(0, .01f);
                float sc = cx + (i - (n - 1) / 2f) * .75f + R(-.1f, .1f), y0 = cy + R(-.35f, .35f);
                Box(f, feat, stone, sc - w / 2f, sc + w / 2f, yF + y0, yF + y0 + h, mn - back0, mx + proud, R(-12f, 12f));
            }
            feats.Add(feat);
        }

        // ---------------------------------------------------------------- mesh + materials

        static Material Mat(string name, string srcName, float r, float g, float b)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Emberdelve/Art/Generated", "WallRelief");
            string path = Folder + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            var src = AssetDatabase.LoadAssetAtPath<Material>(SurfaceFolder + "/" + srcName + ".mat");
            if (src == null) throw new InvalidOperationException("Missing source material " + srcName);
            m = new Material(src) { name = name };
            var c = src.GetColor("_BaseColor");
            m.SetColor("_BaseColor", new Color(Mathf.Min(1, c.r * r), Mathf.Min(1, c.g * g), Mathf.Min(1, c.b * b), c.a));
            m.SetFloat("_BumpScale", 1.2f);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Material MaterialFor(string key) => key switch
        {
            "basalt" => Mat("WallRelief_DressedBasalt", "World_Infernal_Basalt", .83f, .85f, .88f),
            "shadow" => Mat("WallRelief_Shadow", "World_Stone_Wall", .52f, .55f, .58f),
            _ => Mat("WallRelief_DressedStone", "World_Stone_Wall", .83f, .85f, .88f)
        };

        static readonly (Vector3 n, Vector3 a, Vector3 b)[] BoxFaces =
        {
            (Vector3.right, Vector3.forward, Vector3.up), (Vector3.left, Vector3.up, Vector3.forward),
            (Vector3.up, Vector3.right, Vector3.forward), (Vector3.down, Vector3.forward, Vector3.right),
            (Vector3.forward, Vector3.up, Vector3.right), (Vector3.back, Vector3.right, Vector3.up)
        };

        static Mesh BuildMesh(string name, List<Piece> pieces, Matrix4x4 toLocal)
        {
            var verts = new List<Vector3>(pieces.Count * 24); var norms = new List<Vector3>(pieces.Count * 24); var tris = new List<int>(pieces.Count * 36);
            foreach (var p in pieces)
            {
                var half = p.size * .5f;
                foreach (var (n, a, b) in BoxFaces)
                {
                    float hn = Vector3.Dot(Abs(n), half), ha = Vector3.Dot(Abs(a), half), hb = Vector3.Dot(Abs(b), half);
                    int i0 = verts.Count;
                    var wn = toLocal.MultiplyVector(p.q * n).normalized;
                    foreach (var (sa, sb) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
                    {
                        verts.Add(toLocal.MultiplyPoint3x4(p.c + p.q * (n * hn + a * (sa * ha) + b * (sb * hb))));
                        norms.Add(wn);
                    }
                    tris.AddRange(new[] { i0, i0 + 2, i0 + 1, i0 + 2, i0 + 3, i0 + 1 });
                }
            }
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        // ---------------------------------------------------------------- entry

        public static void Apply(GameObject room)
        {
            var old = room.transform.Find(GroupName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Physics.SyncTransforms();
            var ctx = new Ctx(room);
            var accepted = new List<Feature>();
            int runs = 0, rejected = 0, hash = Hash(room.name);
            foreach (var face in CollectFaces(room))
            {
                foreach (var run in Sample(ctx, face))
                {
                    ctx.face = face; ctx.runIndex = runs;
                    ctx.rng = new System.Random(hash * 397 + runs);
                    BuildRun(ctx, face, run, accepted, ref rejected);
                    runs++;
                }
            }

            // chunk per run/material/class/bucket; a chunk whose bounds touch furniture splits back into its features
            var chunks = new List<(string mat, List<Feature> feats)>();
            foreach (var g in accepted.GroupBy(x => (x.run, x.cls, bucket: Mathf.FloorToInt(x.s / (x.cls <= 1 ? 6f : 4f)))))
                foreach (var matKey in g.SelectMany(x => x.pieces.Select(p => p.mat)).Distinct())
                {
                    var feats = g.Where(x => x.pieces.Any(p => p.mat == matKey)).ToList();
                    var sub = feats.SelectMany(x => x.pieces.Where(p => p.mat == matKey)).ToList();
                    var cb = PieceBounds(sub[0]); foreach (var p in sub) cb.Encapsulate(PieceBounds(p));
                    bool clear = true;
                    foreach (var (r, ob) in ctx.obstacles) if (Overlap(cb, ob, Tol) && !feats[0].face.ownerRenderers.Contains(r)) { clear = false; break; }
                    if (clear && feats.Count > 1) chunks.Add((matKey, feats));
                    else foreach (var x in feats) chunks.Add((matKey, new List<Feature> { x }));
                }

            var groupT = new GameObject(GroupName).transform;
            groupT.SetParent(room.transform, false);
            groupT.localPosition = Vector3.zero; groupT.localRotation = Quaternion.identity; groupT.localScale = Vector3.one;
            var toLocal = room.transform.worldToLocalMatrix;
            string safe = room.name.Replace("(Clone)", "").Trim();
            int totalPieces = 0, totalVerts = 0, rendererCount = 0;
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Emberdelve/Art/Generated", "WallRelief");
            foreach (var matGroup in chunks.GroupBy(c => c.mat))
            {
                var meshes = new List<Mesh>(); int k = 0;
                foreach (var (mat, feats) in matGroup)
                {
                    var pieces = feats.SelectMany(x => x.pieces.Where(p => p.mat == mat)).ToList();
                    var m = BuildMesh(safe + "_" + mat + "_" + k++, pieces, toLocal);
                    meshes.Add(m); totalPieces += pieces.Count; totalVerts += m.vertexCount;
                }
                string path = Folder + "/" + safe + "_" + (matGroup.Key == "shadow" ? "Shadow" : matGroup.Key == "basalt" ? "DressedBasalt" : "DressedStone") + ".asset";
                if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(meshes[0], path);
                for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], path);
                var material = MaterialFor(matGroup.Key);
                for (int i = 0; i < meshes.Count; i++)
                {
                    var go = new GameObject("Relief_" + matGroup.Key + "_" + i);
                    go.transform.SetParent(groupT, false);
                    go.layer = 0;
                    go.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = material;
                    mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
                    rendererCount++;
                }
            }
            string line = "[WallRelief] " + room.name + " runs=" + runs + " pieces=" + totalPieces + " vertices=" + totalVerts + " renderers=" + rendererCount + " featuresRejected=" + rejected;
            Directory.CreateDirectory("Logs/acceptance/wall-relief-20261126");
            File.WriteAllText("Logs/acceptance/wall-relief-20261126/" + safe + ".txt", line + "\n");
            Debug.Log(line);
            if (groupT.GetComponentsInChildren<Collider>(true).Length != 0) throw new InvalidOperationException("Wall relief must not add colliders: " + room.name);
        }

        [MenuItem("Emberdelve/Visual/Apply Wall Relief")]
        public static void ApplySaved()
        {
            if (!Application.dataPath.Replace('\\', '/').EndsWith("/DakaDaka_clean_handoff/Assets", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Author only in clean_handoff");
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Emberdelve/Prefabs/DungeonModules" }).OrderBy(AssetDatabase.GUIDToAssetPath))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid); var root = PrefabUtility.LoadPrefabContents(path);
                try { Apply(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }
    }
}
#endif
