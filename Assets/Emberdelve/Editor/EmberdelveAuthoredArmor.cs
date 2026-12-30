#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.Items;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Original authored player armor (26 November 2026): three helmets, three leg pieces, two body pieces. Everything is built
    /// in code on the project Human (Innerscene); no generated models or textures are referenced.
    ///
    ///  - Helmets are rigid shells on the Head bone. Each shell is an analytic dome + wall fitted around the measured head
    ///    points; the fit grows until no covered head point lies outside it and the build fails if one does.
    ///  - Leg and body pieces are one skinned garment each (ItemVisualCatalog.WearSkin). The cloth is derived from the body mesh
    ///    itself: the covered body triangles are subdivided, cut along garment edges, pushed out along the body normals and
    ///    relaxed. Every cloth vertex keeps the interpolated skin weights of the body under it, so it deforms exactly as the
    ///    body does. Skirts, belts, collars, plates, straps and trims are added on top and take the weights of the nearest
    ///    body point (plates take one bone so they stay rigid).
    ///  - Surfaces are procedural tiling textures (wool, quilting, mail, dark iron) plus the existing leather/steel materials.
    /// Item data (stats, footprints) stays in EmberdelveMeshyArmor.EnsureItems. Icons are baked by EmberdelveItemIcons.
    /// Builder: menu Emberdelve/Visual/Build Authored Armor, or Build() from a script.
    /// </summary>
    public static class EmberdelveAuthoredArmor
    {
        const string Art = "Assets/Emberdelve/Art/Models/Equipment/AuthoredArmor";
        const string SharedArt = "Assets/Emberdelve/Art/Models/Equipment";
        const string Prefabs = "Assets/Emberdelve/Prefabs/Visual/Equipment";
        const string CatalogPath = "Assets/Emberdelve/Resources/Emberdelve/ItemVisualCatalog.asset";
        public const string Evidence = "Logs/acceptance/meshy-armor-20261126";
        /// <summary>Bumped on every change of the builder; lets a script confirm the Editor runs the current code before it builds.</summary>
        public const int Revision = 6;
        const int TriangleBudget = 18000;
        const float Pi = Mathf.PI;

        public static readonly string[] ItemIds =
            { "leather_cap", "kettle_hat", "barbute", "cloth_trousers", "padded_leggings", "plate_legs", "padded_gambeson", "mail_hauberk" };

        // ------------------------------------------------------------------ build

        [MenuItem("Emberdelve/Visual/Build Authored Armor")]
        public static void Build() => Build(null);

        /// <summary>Builds all eight items, or only the listed ids (faster iteration).</summary>
        public static void Build(string[] only)
        {
            EmberdelveVisualSetup.EnsureFolder(Art);
            EmberdelveVisualSetup.EnsureFolder(Prefabs);
            var catalog = AssetDatabase.LoadAssetAtPath<ItemVisualCatalog>(CatalogPath);
            if (catalog == null) throw new InvalidOperationException("Missing " + CatalogPath);
            var entries = catalog.entries.ToList();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveUnifiedHuman.ModelPath);
            var mannequin = Object.Instantiate(source);
            mannequin.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                rig = mannequin.GetComponentInChildren<Animator>();
                if (rig == null) rig = mannequin.AddComponent<Animator>();
                rig.avatar = AssetDatabase.LoadAllAssetsAtPath(EmberdelveUnifiedHuman.ModelPath).OfType<Avatar>().First(a => a.isHuman);
                rig.Rebind();
                ReadBody();
                var builders = new (string id, Func<Model> build, bool helmet)[]
                {
                    ("leather_cap", LeatherCap, true), ("kettle_hat", KettleHat, true), ("barbute", Barbute, true),
                    ("cloth_trousers", ClothTrousers, false), ("padded_leggings", PaddedLeggings, false), ("plate_legs", PlateLegs, false),
                    ("padded_gambeson", Gambeson, false), ("mail_hauberk", Hauberk, false),
                };
                foreach (var (id, build, helmet) in builders)
                {
                    if (only != null && !only.Contains(id)) continue;
                    var entry = entries.FirstOrDefault(e => e != null && e.itemId == id);
                    if (entry == null) { entry = new ItemVisualCatalog.Entry { itemId = id }; entries.Add(entry); }
                    Finish(id, build(), helmet, entry);
                }
            }
            finally { Object.DestroyImmediate(mannequin); rig = null; body = null; sample = null; }
            catalog.entries = entries.ToArray();
            EditorUtility.SetDirty(catalog);
            EmberdelveMeshyArmor.EnsureItems();
            AssetDatabase.SaveAssets();
            Debug.Log("[AuthoredArmor] built " + (only == null ? ItemIds.Length : only.Length) + " items");
        }

        static void Finish(string id, Model model, bool helmet, ItemVisualCatalog.Entry entry)
        {
            int triangles = model.Triangles;
            if (triangles > TriangleBudget) throw new InvalidOperationException("Item mesh budget exceeded: " + id + " triangles=" + triangles);
            var materials = model.materials.ToArray();
            var shown = SaveMesh(model.Build(Matrix4x4.identity, false), id + "_Display");
            if (helmet)
            {
                var anchor = rig.GetBoneTransform(HumanBodyBones.Head);
                var worn = SaveMesh(model.Build(anchor.worldToLocalMatrix, false), id + "_Worn");
                entry.worn = new[] { new ItemVisualCatalog.WearPart { bone = HumanBodyBones.Head, mesh = worn, materials = materials, localScale = Vector3.one } };
                entry.skin = null;
            }
            else
            {
                var worn = SaveMesh(model.Build(body.transform.worldToLocalMatrix, true), id + "_Skin");
                entry.worn = new ItemVisualCatalog.WearPart[0];
                entry.skin = new ItemVisualCatalog.WearSkin { rendererName = body.name, mesh = worn, boneNames = boneNames, materials = materials, localScale = Vector3.one };
            }
            var root = new GameObject("IV_" + id);
            try
            {
                var child = new GameObject(id, typeof(MeshFilter), typeof(MeshRenderer));
                child.transform.SetParent(root.transform, false);
                child.GetComponent<MeshFilter>().sharedMesh = shown;
                child.GetComponent<MeshRenderer>().sharedMaterials = materials;
                // Centred pivot, front +Z: drops and icon cameras frame every item the same way.
                child.transform.localPosition = -shown.bounds.center;
                entry.worldPrefab = PrefabUtility.SaveAsPrefabAsset(root, Prefabs + "/IV_" + id + ".prefab");
            }
            finally { Object.DestroyImmediate(root); }
            Debug.Log("[AuthoredArmor] " + id + " triangles=" + triangles + " vertices=" + shown.vertexCount + " materials=" + materials.Length);
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = Art + "/" + name + ".asset";
            mesh.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            // Rewrite through the Mesh API: CopySerialized left the GPU copy of an already loaded mesh stale in editor renders.
            existing.Clear();
            existing.indexFormat = mesh.indexFormat;
            existing.SetVertices(mesh.vertices);
            existing.SetNormals(mesh.normals);
            existing.SetTangents(mesh.tangents);
            existing.SetUVs(0, mesh.uv);
            existing.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++) existing.SetTriangles(mesh.GetTriangles(i), i);
            if (mesh.bindposes.Length > 0) { existing.boneWeights = mesh.boneWeights; existing.bindposes = mesh.bindposes; }
            existing.RecalculateBounds();
            existing.UploadMeshData(false);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // ------------------------------------------------------------------ body

        enum Zone { Head, Neck, Trunk, ArmUp, ArmLow, Hand, Leg, Foot }

        static Animator rig;
        static SkinnedMeshRenderer body;
        static string[] boneNames;
        static Zone[] boneZone;
        // Body welded by position (the source mesh is split along its texture seams), in world space, bind pose.
        static Vector3[] bPos, bNrm;
        static BoneWeight[] bW;
        static Zone[] bZone;
        static float[] bArm, bLeg;
        static int[] bTri;
        /// <summary>The body under any garment, one subdivision finer: hull shapes and the nearest-point skin weights of add-ons.</summary>
        static Cloth sample;
        static Func<Vector3, BoneWeight> sampleSkin;

        static class L
        {
            public static readonly Vector3[] hip = new Vector3[2], knee = new Vector3[2], ankle = new Vector3[2], shoulder = new Vector3[2], elbow = new Vector3[2];
            public static readonly Vector3[] legAxis = new Vector3[2], shinUp = new Vector3[2], cuff = new Vector3[2], armAxis = new Vector3[2];
            public static Vector3 neck, head, neckAxis;
            public static float zc, waist;
        }

        static Zone ZoneOf(string bone)
        {
            string b = bone.ToLowerInvariant();
            if (b.StartsWith("neck")) return Zone.Neck;
            if (b.StartsWith("spine") || b.StartsWith("pelvis") || b == "root" || b.StartsWith("breast") || b.StartsWith("clavicle") || b.StartsWith("shoulder")) return Zone.Trunk;
            if (b.StartsWith("upperarm")) return Zone.ArmUp;
            if (b.StartsWith("lowerarm")) return Zone.ArmLow;
            if (b.StartsWith("wrist") || b.StartsWith("finger") || b.StartsWith("metacarpal")) return Zone.Hand;
            if (b.StartsWith("upperleg") || b.StartsWith("lowerleg")) return Zone.Leg;
            if (b.StartsWith("foot") || b.StartsWith("toe")) return Zone.Foot;
            return Zone.Head;
        }

        static Vector3 Bone(HumanBodyBones bone)
        {
            var t = rig.GetBoneTransform(bone);
            if (t == null) throw new InvalidOperationException("Missing humanoid bone " + bone);
            return t.position;
        }

        static void ReadBody()
        {
            body = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh != null ? r.sharedMesh.vertexCount : 0).First();
            var mesh = body.sharedMesh;
            boneNames = body.bones.Select(b => b.name).ToArray();
            boneZone = boneNames.Select(ZoneOf).ToArray();
            var vs = mesh.vertices; var ns = mesh.normals; var ws = mesh.boneWeights; var tris = mesh.triangles;
            var map = new Dictionary<Vector3Int, int>(); var remap = new int[vs.Length];
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var wts = new List<BoneWeight>();
            for (int i = 0; i < vs.Length; i++)
            {
                Vector3 p = body.transform.TransformPoint(vs[i]);
                var key = new Vector3Int(Mathf.RoundToInt(p.x * 20000f), Mathf.RoundToInt(p.y * 20000f), Mathf.RoundToInt(p.z * 20000f));
                if (!map.TryGetValue(key, out int index)) { index = pos.Count; map[key] = index; pos.Add(p); nrm.Add(Vector3.zero); wts.Add(ws[i]); }
                nrm[index] += body.transform.TransformDirection(ns[i]);
                remap[i] = index;
            }
            bPos = pos.ToArray(); bNrm = nrm.Select(n => n.normalized).ToArray(); bW = wts.ToArray();
            bZone = bW.Select(w => boneZone[EmberdelveFirstPersonArms.DominantBone(w)]).ToArray();
            bArm = bW.Select(w => Share(w, z => z == Zone.ArmUp || z == Zone.ArmLow || z == Zone.Hand)).ToArray();
            bLeg = bW.Select(w => Share(w, z => z == Zone.Leg || z == Zone.Foot)).ToArray();
            var welded = new List<int>(tris.Length);
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = remap[tris[t]], b = remap[tris[t + 1]], c = remap[tris[t + 2]];
                if (a == b || b == c || a == c) continue;
                welded.Add(a); welded.Add(b); welded.Add(c);
            }
            bTri = welded.ToArray();

            for (int s = 0; s < 2; s++)
            {
                L.hip[s] = Bone(s == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                L.knee[s] = Bone(s == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                L.ankle[s] = Bone(s == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                L.shoulder[s] = Bone(s == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                L.elbow[s] = Bone(s == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                L.legAxis[s] = (L.ankle[s] - L.hip[s]).normalized;
                L.shinUp[s] = (L.knee[s] - L.ankle[s]).normalized;
                L.cuff[s] = L.ankle[s] + L.shinUp[s] * .055f;
                L.armAxis[s] = (L.elbow[s] - L.shoulder[s]).normalized;
            }
            L.neck = Bone(HumanBodyBones.Neck); L.head = Bone(HumanBodyBones.Head);
            L.neckAxis = (L.head - L.neck).normalized;
            L.waist = L.hip[0].y + .07f;
            var belly = Enumerable.Range(0, bPos.Length).Where(i => bZone[i] == Zone.Trunk && Mathf.Abs(bPos[i].y - L.hip[0].y) < .05f).Select(i => bPos[i].z).ToList();
            L.zc = (belly.Min() + belly.Max()) * .5f;

            sample = Cloth.From(i => bZone[i] == Zone.Trunk || bZone[i] == Zone.Neck || bZone[i] == Zone.Leg || bZone[i] == Zone.ArmUp, 1);
            sampleSkin = Nearest(sample.basePos, sample.w, 5);
        }

        static float Share(BoneWeight w, Func<Zone, bool> zone)
        {
            float s = 0;
            if (w.weight0 > 0 && zone(boneZone[w.boneIndex0])) s += w.weight0;
            if (w.weight1 > 0 && zone(boneZone[w.boneIndex1])) s += w.weight1;
            if (w.weight2 > 0 && zone(boneZone[w.boneIndex2])) s += w.weight2;
            if (w.weight3 > 0 && zone(boneZone[w.boneIndex3])) s += w.weight3;
            return s;
        }

        // ------------------------------------------------------------------ skin weights

        static readonly Dictionary<int, float> mixScratch = new Dictionary<int, float>();

        static void Accumulate(BoneWeight w, float f)
        {
            void Add(int bone, float weight) { if (weight <= 0) return; mixScratch.TryGetValue(bone, out float s); mixScratch[bone] = s + weight * f; }
            Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
        }

        static BoneWeight Resolve()
        {
            var top = mixScratch.OrderByDescending(kv => kv.Value).Take(4).ToArray();
            mixScratch.Clear();
            float total = top.Sum(kv => kv.Value);
            var r = new BoneWeight();
            if (top.Length > 0) { r.boneIndex0 = top[0].Key; r.weight0 = top[0].Value / total; }
            if (top.Length > 1) { r.boneIndex1 = top[1].Key; r.weight1 = top[1].Value / total; }
            if (top.Length > 2) { r.boneIndex2 = top[2].Key; r.weight2 = top[2].Value / total; }
            if (top.Length > 3) { r.boneIndex3 = top[3].Key; r.weight3 = top[3].Value / total; }
            return r;
        }

        static BoneWeight Mix(BoneWeight a, BoneWeight b, float t)
        {
            mixScratch.Clear(); Accumulate(a, 1f - t); Accumulate(b, t); return Resolve();
        }

        sealed class PointGrid
        {
            const float Cell = .04f;
            readonly Dictionary<Vector3Int, List<int>> cells = new Dictionary<Vector3Int, List<int>>();
            readonly IList<Vector3> points;
            public PointGrid(IList<Vector3> points)
            {
                this.points = points;
                for (int i = 0; i < points.Count; i++)
                {
                    var key = Key(points[i]);
                    if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<int>();
                    list.Add(i);
                }
            }
            static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));
            public List<(int index, float distance)> Near(Vector3 p, int k, int reach = 6)
            {
                var found = new List<(int, float)>();
                var key = Key(p);
                for (int r = 1; r <= reach && found.Count < k; r++)
                {
                    found.Clear();
                    for (int x = -r; x <= r; x++) for (int y = -r; y <= r; y++) for (int z = -r; z <= r; z++)
                        if (cells.TryGetValue(new Vector3Int(key.x + x, key.y + y, key.z + z), out var list))
                            foreach (int i in list) found.Add((i, (points[i] - p).sqrMagnitude));
                }
                found.Sort((a, b) => a.Item2.CompareTo(b.Item2));
                if (found.Count > k) found.RemoveRange(k, found.Count - k);
                return found.Select(f => (f.Item1, Mathf.Sqrt(f.Item2))).ToList();
            }
        }

        /// <summary>Skin weights of a point = distance-weighted blend of its nearest weighted points.</summary>
        static Func<Vector3, BoneWeight> Nearest(IList<Vector3> points, IList<BoneWeight> weights, int k)
        {
            var grid = new PointGrid(points);
            return p =>
            {
                var near = grid.Near(p, k);
                if (near.Count == 0) throw new InvalidOperationException("No skinned point near " + p);
                mixScratch.Clear();
                foreach (var (index, distance) in near) Accumulate(weights[index], 1f / Mathf.Max(.004f, distance));
                return Resolve();
            };
        }

        /// <summary>One bone only: the dominant bone of the body under the point. Plates stay rigid.</summary>
        static Func<Vector3, BoneWeight> RigidAt(Vector3 p)
        {
            var w = sampleSkin(p);
            var rigid = new BoneWeight { boneIndex0 = EmberdelveFirstPersonArms.DominantBone(w), weight0 = 1f };
            return _ => rigid;
        }

        // ------------------------------------------------------------------ cloth derived from the body

        sealed class Cloth
        {
            public List<Vector3> basePos = new List<Vector3>(), baseNrm = new List<Vector3>();
            public List<BoneWeight> w = new List<BoneWeight>();
            public List<float> arm = new List<float>(), leg = new List<float>();
            public List<int> tri = new List<int>();
            /// <summary>Garment surface (set by Offset): the body point pushed out along its normal, then relaxed.</summary>
            public Vector3[] pos;
            float[] target;
            public int Count => basePos.Count;

            int Add(Vector3 p, Vector3 n, BoneWeight weight, float a, float l)
            {
                basePos.Add(p); baseNrm.Add(n); w.Add(weight); arm.Add(a); leg.Add(l);
                return basePos.Count - 1;
            }

            /// <summary>Body triangles whose three corners pass, subdivided (each level quarters every triangle).</summary>
            public static Cloth From(Func<int, bool> pick, int levels)
            {
                var c = new Cloth();
                var index = new Dictionary<int, int>();
                int Map(int i)
                {
                    if (!index.TryGetValue(i, out int k)) { k = c.Add(bPos[i], bNrm[i], bW[i], bArm[i], bLeg[i]); index[i] = k; }
                    return k;
                }
                for (int t = 0; t < bTri.Length; t += 3)
                {
                    if (!pick(bTri[t]) || !pick(bTri[t + 1]) || !pick(bTri[t + 2])) continue;
                    c.tri.Add(Map(bTri[t])); c.tri.Add(Map(bTri[t + 1])); c.tri.Add(Map(bTri[t + 2]));
                }
                for (int level = 0; level < levels; level++) c.Subdivide();
                return c;
            }

            void Subdivide()
            {
                var middle = new Dictionary<long, int>();
                var next = new List<int>(tri.Count * 4);
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (middle.TryGetValue(key, out int k)) return k;
                    // Phong tessellation: the midpoint is pulled toward the tangent planes of both ends, which rounds the
                    // coarse body facets instead of repeating them.
                    Vector3 m = (basePos[a] + basePos[b]) * .5f;
                    Vector3 pa = m - Vector3.Dot(m - basePos[a], baseNrm[a]) * baseNrm[a];
                    Vector3 pb = m - Vector3.Dot(m - basePos[b], baseNrm[b]) * baseNrm[b];
                    k = Add(Vector3.Lerp(m, (pa + pb) * .5f, .75f), (baseNrm[a] + baseNrm[b]).normalized, Mix(w[a], w[b], .5f), (arm[a] + arm[b]) * .5f, (leg[a] + leg[b]) * .5f);
                    middle[key] = k;
                    return k;
                }
                for (int t = 0; t < tri.Count; t += 3)
                {
                    int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                }
                tri = next;
            }

            /// <summary>Keeps the part where the field is positive; edges are cut where it crosses zero.</summary>
            public void Clip(Func<int, float> field)
            {
                int n = Count;
                var f = new float[n];
                for (int i = 0; i < n; i++) f[i] = field(i);
                var cut = new Dictionary<long, int>();
                var next = new List<int>(tri.Count);
                var polygon = new List<int>(4);
                int Cut(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cut.TryGetValue(key, out int k)) return k;
                    float t = f[a] / (f[a] - f[b]);
                    k = Add(Vector3.Lerp(basePos[a], basePos[b], t), Vector3.Lerp(baseNrm[a], baseNrm[b], t).normalized, Mix(w[a], w[b], t),
                        Mathf.Lerp(arm[a], arm[b], t), Mathf.Lerp(leg[a], leg[b], t));
                    cut[key] = k;
                    return k;
                }
                for (int t = 0; t < tri.Count; t += 3)
                {
                    polygon.Clear();
                    for (int e = 0; e < 3; e++)
                    {
                        int a = tri[t + e], b = tri[t + (e + 1) % 3];
                        if (f[a] >= 0) polygon.Add(a);
                        if ((f[a] >= 0) != (f[b] >= 0)) polygon.Add(Cut(a, b));
                    }
                    for (int k = 1; k + 1 < polygon.Count; k++)
                    {
                        if ((basePos[polygon[k]] - basePos[polygon[0]]).sqrMagnitude < 1e-10f || (basePos[polygon[k + 1]] - basePos[polygon[0]]).sqrMagnitude < 1e-10f ||
                            (basePos[polygon[k]] - basePos[polygon[k + 1]]).sqrMagnitude < 1e-10f) continue;
                        next.Add(polygon[0]); next.Add(polygon[k]); next.Add(polygon[k + 1]);
                    }
                }
                tri = next;
                Compact();
            }

            void Compact()
            {
                var map = new int[Count];
                for (int i = 0; i < map.Length; i++) map[i] = -1;
                var p = new List<Vector3>(); var nn = new List<Vector3>(); var ww = new List<BoneWeight>(); var aa = new List<float>(); var ll = new List<float>();
                for (int t = 0; t < tri.Count; t++)
                {
                    int i = tri[t];
                    if (map[i] < 0) { map[i] = p.Count; p.Add(basePos[i]); nn.Add(baseNrm[i]); ww.Add(w[i]); aa.Add(arm[i]); ll.Add(leg[i]); }
                    tri[t] = map[i];
                }
                basePos = p; baseNrm = nn; w = ww; arm = aa; leg = ll;
            }

            public void Offset(Func<int, float> offset)
            {
                pos = new Vector3[Count]; target = new float[Count];
                for (int i = 0; i < Count; i++) { target[i] = offset(i); pos[i] = basePos[i] + baseNrm[i] * target[i]; }
            }

            /// <summary>
            /// Laplacian relaxation of the garment surface. It irons the anatomy out of loose cloth; a vertex never comes closer
            /// to the body than a share of its intended offset, and open edges only slide along themselves.
            /// </summary>
            public void Smooth(int iterations, float lambda, float keep = .6f)
            {
                var edges = new Dictionary<long, int>();
                for (int t = 0; t < tri.Count; t += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = tri[t + e], b = tri[t + (e + 1) % 3];
                        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                        edges.TryGetValue(key, out int n); edges[key] = n + 1;
                    }
                var all = new List<int>[Count]; var rim = new List<int>[Count];
                foreach (var kv in edges)
                {
                    int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff);
                    (all[a] ?? (all[a] = new List<int>())).Add(b); (all[b] ?? (all[b] = new List<int>())).Add(a);
                    if (kv.Value == 1) { (rim[a] ?? (rim[a] = new List<int>())).Add(b); (rim[b] ?? (rim[b] = new List<int>())).Add(a); }
                }
                var next = new Vector3[Count];
                for (int pass = 0; pass < iterations; pass++)
                {
                    for (int i = 0; i < Count; i++)
                    {
                        var around = rim[i] ?? all[i];
                        if (around == null) { next[i] = pos[i]; continue; }
                        Vector3 sum = Vector3.zero;
                        foreach (int j in around) sum += pos[j];
                        Vector3 p = Vector3.Lerp(pos[i], sum / around.Count, lambda);
                        float d = Vector3.Dot(p - basePos[i], baseNrm[i]);
                        float floor = Mathf.Max(.0035f, target[i] * keep);
                        if (d < floor) p += baseNrm[i] * (floor - d);
                        next[i] = p;
                    }
                    Array.Copy(next, pos, Count);
                }
            }

            /// <summary>Open edges as closed vertex loops (waist, cuffs, hem, neckline).</summary>
            public List<List<int>> BoundaryLoops()
            {
                var count = new Dictionary<long, int>();
                for (int t = 0; t < tri.Count; t += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = tri[t + e], b = tri[t + (e + 1) % 3];
                        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                        count.TryGetValue(key, out int n); count[key] = n + 1;
                    }
                var follow = new Dictionary<int, int>();
                for (int t = 0; t < tri.Count; t += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = tri[t + e], b = tri[t + (e + 1) % 3];
                        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                        if (count[key] == 1) follow[a] = b;
                    }
                var loops = new List<List<int>>();
                var seen = new HashSet<int>();
                foreach (int start in follow.Keys.ToList())
                {
                    if (seen.Contains(start)) continue;
                    var loop = new List<int>(); int at = start;
                    while (seen.Add(at)) { loop.Add(at); if (!follow.TryGetValue(at, out at)) break; }
                    if (loop.Count >= 8) loops.Add(loop);
                }
                return loops;
            }
        }

        // ------------------------------------------------------------------ model assembly

        delegate void UvMap(Vector3 a, Vector3 b, Vector3 c, float arm, Vector2[] uv);

        sealed class Model
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<BoneWeight> w = new List<BoneWeight>();
            public readonly List<Material> materials = new List<Material>();
            readonly List<List<int>> faces = new List<List<int>>();
            /// <summary>Skin weights of the vertices added by the shape helpers (null on rigid helmets).</summary>
            public Func<Vector3, BoneWeight> skin;
            public int Triangles => faces.Sum(f => f.Count) / 3;

            public int Mat(Material material)
            {
                int i = materials.IndexOf(material);
                if (i >= 0) return i;
                materials.Add(material); faces.Add(new List<int>());
                return materials.Count - 1;
            }

            int Add(Vector3 p, Vector2 t)
            {
                v.Add(p); uv.Add(t); w.Add(skin != null ? skin(p) : default(BoneWeight));
                return v.Count - 1;
            }

            void Orient(int mat, int from, Func<Vector3, Vector3> inside)
            {
                var f = faces[mat]; float facing = 0;
                for (int t = from; t < f.Count; t += 3)
                {
                    Vector3 a = v[f[t]], b = v[f[t + 1]], c = v[f[t + 2]];
                    Vector3 centre = (a + b + c) / 3f;
                    facing += Vector3.Dot(Vector3.Cross(b - a, c - a), centre - inside(centre));
                }
                if (facing >= 0) return;
                for (int t = from; t < f.Count; t += 3) { int k = f[t + 1]; f[t + 1] = f[t + 2]; f[t + 2] = k; }
            }

            /// <summary>Quad sheet. Faces are wound to look away from the inside point; cells can be left out.</summary>
            public void Grid(int rows, int cols, Func<int, int, Vector3> point, int mat, Func<Vector3, Vector3> inside,
                Func<int, int, bool> hole = null, Func<int, int, Vector2> uvAt = null, float uTiles = 2f, float vTiles = 2f)
            {
                int start = v.Count, from = faces[mat].Count;
                for (int r = 0; r <= rows; r++)
                    for (int c = 0; c <= cols; c++)
                        Add(point(r, c), uvAt != null ? uvAt(r, c) : new Vector2(c / (float)cols * uTiles, r / (float)rows * vTiles));
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++)
                    {
                        if (hole != null && hole(r, c)) continue;
                        int a = start + r * (cols + 1) + c, b = a + cols + 1;
                        faces[mat].AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                    }
                Orient(mat, from, inside);
            }

            public void Grid(int rows, int cols, Func<int, int, Vector3> point, int mat, Vector3 inside,
                Func<int, int, bool> hole = null, Func<int, int, Vector2> uvAt = null, float uTiles = 2f, float vTiles = 2f)
                => Grid(rows, cols, point, mat, _ => inside, hole, uvAt, uTiles, vTiles);

            /// <summary>Round bead along a line (rolled edge, cord, seam). A closed line joins its ends.</summary>
            public void Tube(IReadOnlyList<Vector3> line, float radius, int mat, int sides = 6, bool closed = false)
            {
                int n = line.Count;
                if (n < 2) return;
                var centres = new List<Vector3>(line);
                if (closed) centres.Add(line[0]);
                int count = centres.Count;
                Vector3 Tangent(int i)
                {
                    if (closed) return (line[(i + 1) % n] - line[(i - 1 + n) % n]).normalized;
                    return (centres[Mathf.Min(i + 1, count - 1)] - centres[Mathf.Max(i - 1, 0)]).normalized;
                }
                Vector3 t0 = Tangent(0);
                Vector3 u = Vector3.Cross(t0, Mathf.Abs(t0.y) > .9f ? Vector3.right : Vector3.up).normalized;
                var ring = new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    Vector3 t = Tangent(i);
                    u = (u - t * Vector3.Dot(u, t)).normalized;   // parallel transport: no sudden twist where the line turns
                    ring[i] = u;
                }
                int index = 0;
                Grid(count - 1, sides, (r, c) =>
                {
                    Vector3 t = Tangent(r), a = ring[r], b = Vector3.Cross(t, a);
                    float angle = c * 2f * Pi / sides;
                    return centres[r] + radius * (a * Mathf.Cos(angle) + b * Mathf.Sin(angle));
                }, mat, p => { index = Closest(centres, p, index); return centres[index]; }, null, null, 1f, count * .25f);
            }

            static int Closest(List<Vector3> line, Vector3 p, int hint)
            {
                int best = hint; float d = (line[hint] - p).sqrMagnitude;
                for (int i = 0; i < line.Count; i++) { float e = (line[i] - p).sqrMagnitude; if (e < d) { d = e; best = i; } }
                return best;
            }

            /// <summary>Flat strap along a line; half width per point.</summary>
            public void Ribbon(IReadOnlyList<Vector3> line, Func<int, Vector3> halfWidth, int mat, Func<Vector3, Vector3> inside, float vTiles = 1f)
            {
                Grid(line.Count - 1, 1, (r, c) => line[r] + halfWidth(r) * (c == 0 ? -1f : 1f), mat, inside, null, null, 1f, vTiles);
            }

            public void Ellipsoid(Vector3 centre, Vector3 size, int mat, int sides = 8, int rings = 5, Quaternion? rotation = null)
            {
                Quaternion q = rotation ?? Quaternion.identity;
                Grid(rings, sides, (r, c) =>
                {
                    float a = c * 2f * Pi / sides, b = r * Pi / rings;
                    return centre + q * Vector3.Scale(size, new Vector3(Mathf.Sin(b) * Mathf.Sin(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Cos(a)));
                }, mat, centre, null, null, 1f, 1f);
            }

            public void Buckle(Vector3 centre, Vector3 right, Vector3 up, float width, float height, int mat)
            {
                Vector3 x = right * (width * .5f), y = up * (height * .5f);
                Tube(new[] { centre - x - y, centre + x - y, centre + x + y, centre - x + y }, .0026f, mat, 5, true);
                Tube(new[] { centre - x * .9f, centre + x * .9f }, .0018f, mat, 5);
            }

            /// <summary>Adds the cloth with its own weights. Texture coordinates are decided per triangle, so a pattern can wrap a limb without a smeared seam.</summary>
            public void AddCloth(Cloth cloth, int mat, UvMap map)
            {
                var index = new Dictionary<(int, int, int), int>();
                var corner = new Vector2[3];
                for (int t = 0; t < cloth.tri.Count; t += 3)
                {
                    int a = cloth.tri[t], b = cloth.tri[t + 1], c = cloth.tri[t + 2];
                    map(cloth.basePos[a], cloth.basePos[b], cloth.basePos[c], (cloth.arm[a] + cloth.arm[b] + cloth.arm[c]) / 3f, corner);
                    for (int e = 0; e < 3; e++)
                    {
                        int i = cloth.tri[t + e];
                        var key = (i, Mathf.RoundToInt(corner[e].x * 2048f), Mathf.RoundToInt(corner[e].y * 2048f));
                        if (!index.TryGetValue(key, out int k)) { k = v.Count; v.Add(cloth.pos[i]); uv.Add(corner[e]); w.Add(cloth.w[i]); index[key] = k; }
                        faces[mat].Add(k);
                    }
                }
            }

            public Mesh Build(Matrix4x4 matrix, bool skinned)
            {
                // Normals per position, not per vertex: texture seams and shape joins stay smooth.
                var group = new Dictionary<Vector3Int, Vector3>();
                Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 10000f), Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f));
                foreach (var f in faces)
                    for (int t = 0; t < f.Count; t += 3)
                    {
                        Vector3 n = Vector3.Cross(v[f[t + 1]] - v[f[t]], v[f[t + 2]] - v[f[t]]);
                        for (int e = 0; e < 3; e++) { var key = Key(v[f[t + e]]); group.TryGetValue(key, out var sum); group[key] = sum + n; }
                    }
                var mesh = new Mesh();
                mesh.indexFormat = v.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(v.Select(p => matrix.MultiplyPoint3x4(p)).ToList());
                mesh.SetNormals(v.Select(p => { group.TryGetValue(Key(p), out var n); return n.sqrMagnitude > 0 ? matrix.MultiplyVector(n).normalized : Vector3.up; }).ToList());
                mesh.SetUVs(0, uv);
                mesh.subMeshCount = materials.Count;
                for (int i = 0; i < faces.Count; i++) mesh.SetTriangles(faces[i], i);
                if (skinned) { mesh.boneWeights = w.ToArray(); mesh.bindposes = body.sharedMesh.bindposes; }
                mesh.RecalculateTangents(); mesh.RecalculateBounds();
                return mesh;
            }
        }

        // ------------------------------------------------------------------ measuring helpers

        static float Curve(float x, params float[] xy)
        {
            if (x <= xy[0]) return xy[1];
            for (int i = 2; i < xy.Length; i += 2)
                if (x <= xy[i]) return Mathf.Lerp(xy[i - 1], xy[i + 1], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(xy[i - 2], xy[i], x)));
            return xy[xy.Length - 1];
        }

        /// <summary>
        /// Outer radius of a point set around an axis, per distance along the axis and angle around it. Shapes laid on it
        /// (bands, plates, straps) clear everything they wrap.
        /// </summary>
        sealed class Wrap
        {
            public readonly Vector3 o, axis, f, s;
            readonly float t0, dt; readonly int nt; const int NA = 36; readonly float[,] r;

            public Wrap(IEnumerable<Vector3> points, Vector3 origin, Vector3 axisDirection, Vector3 forward, float tMin, float tMax, int blur = 0, float step = .02f)
            {
                o = origin; axis = axisDirection.normalized;
                f = (forward - axis * Vector3.Dot(forward, axis)).normalized; s = Vector3.Cross(axis, f);
                t0 = tMin; dt = step; nt = Mathf.CeilToInt((tMax - tMin) / step) + 1;
                r = new float[nt, NA];
                for (int k = 0; k < nt; k++) for (int j = 0; j < NA; j++) r[k, j] = -1f;
                int used = 0;
                foreach (var p in points)
                {
                    Vector3 d = p - o; float t = Vector3.Dot(d, axis);
                    int k = Mathf.RoundToInt((t - t0) / dt);
                    if (k < 0 || k >= nt) continue;
                    float x = Vector3.Dot(d, f), y = Vector3.Dot(d, s);
                    int j = ((Mathf.RoundToInt(Mathf.Atan2(y, x) / (2f * Pi) * NA) % NA) + NA) % NA;
                    r[k, j] = Mathf.Max(r[k, j], Mathf.Sqrt(x * x + y * y)); used++;
                }
                if (used < 8) throw new InvalidOperationException("Wrap has no points around " + origin);
                for (int guard = 0; guard < 64; guard++)
                {
                    bool empty = false; var copy = (float[,])r.Clone();
                    for (int k = 0; k < nt; k++) for (int j = 0; j < NA; j++)
                    {
                        if (copy[k, j] >= 0) continue;
                        float best = -1f;
                        best = Mathf.Max(best, copy[k, (j + 1) % NA]); best = Mathf.Max(best, copy[k, (j + NA - 1) % NA]);
                        if (k > 0) best = Mathf.Max(best, copy[k - 1, j]); if (k < nt - 1) best = Mathf.Max(best, copy[k + 1, j]);
                        if (best >= 0) r[k, j] = best; else empty = true;
                    }
                    if (!empty) break;
                }
                // Each pass: never below a measured radius, and no dents narrower than three bins.
                for (int pass = 0; pass <= blur; pass++)
                {
                    var copy = (float[,])r.Clone();
                    for (int k = 0; k < nt; k++) for (int j = 0; j < NA; j++)
                    {
                        float sum = 0; int n = 0;
                        for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++)
                        {
                            int kk = k + a; if (kk < 0 || kk >= nt) continue;
                            sum += copy[kk, (j + b + NA) % NA]; n++;
                        }
                        r[k, j] = Mathf.Max(copy[k, j], sum / n);
                    }
                }
            }

            public float R(float t, float angle)
            {
                float fk = Mathf.Clamp((t - t0) / dt, 0f, nt - 1); int k = Mathf.Min(nt - 2 < 0 ? 0 : nt - 2, Mathf.FloorToInt(fk)); float tk = fk - k;
                float fj = Mathf.Repeat(angle / (2f * Pi) * NA, NA); int j = Mathf.FloorToInt(fj) % NA; float tj = fj - Mathf.Floor(fj);
                int k1 = Mathf.Min(nt - 1, k + 1), j1 = (j + 1) % NA;
                return Mathf.Lerp(Mathf.Lerp(r[k, j], r[k, j1], tj), Mathf.Lerp(r[k1, j], r[k1, j1], tj), tk);
            }
            public Vector3 Dir(float angle) => f * Mathf.Cos(angle) + s * Mathf.Sin(angle);
            public Vector3 P(float t, float angle, float extra = 0f) => o + axis * t + Dir(angle) * (R(t, angle) + extra);
            public Vector3 Centre(float t) => o + axis * t;
            public Vector3 Inside(Vector3 p) => o + axis * Vector3.Dot(p - o, axis);
            public float Angle(Vector3 direction) => Mathf.Atan2(Vector3.Dot(direction, s), Vector3.Dot(direction, f));
            public List<Vector3> Loop(float t, float extra, int n = 40, float a0 = -Pi, float a1 = Pi)
            {
                var line = new List<Vector3>();
                bool full = Mathf.Abs(a1 - a0 - 2f * Pi) < .001f;
                for (int i = 0; i < (full ? n : n + 1); i++) line.Add(P(t, Mathf.Lerp(a0, a1, i / (float)n), extra));
                return line;
            }
        }

        static void Band(Model m, Wrap w, float tA, float tB, float extra, float bulge, int mat, int cols = 48, int rows = 2, float a0 = -Pi, float a1 = Pi, float uTiles = 6f)
        {
            m.Grid(rows, cols, (r, c) => w.P(Mathf.Lerp(tA, tB, r / (float)rows), Mathf.Lerp(a0, a1, c / (float)cols), extra + bulge * Mathf.Sin(Pi * r / rows)),
                mat, w.Inside, null, null, uTiles, .5f);
        }

        static List<Vector2> Hull(List<Vector2> points)
        {
            var p = points.OrderBy(a => a.x).ThenBy(a => a.y).ToList();
            float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            var h = new List<Vector2>();
            foreach (var q in p) { while (h.Count >= 2 && Cross(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
            int lower = h.Count + 1;
            for (int i = p.Count - 2; i >= 0; i--) { var q = p[i]; while (h.Count >= lower && Cross(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
            h.RemoveAt(h.Count - 1);
            return h;
        }

        /// <summary>Distance from the centre to the hull outline along a direction (x = sin, z = cos of the angle).</summary>
        static float HullRadius(List<Vector2> hull, Vector2 centre, float angle)
        {
            var d = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)); float best = 0f;
            for (int i = 0; i < hull.Count; i++)
            {
                Vector2 a = hull[i] - centre, e = hull[(i + 1) % hull.Count] - hull[i];
                float det = d.x * -e.y - d.y * -e.x;
                if (Mathf.Abs(det) < 1e-9f) continue;
                float t = (a.x * -e.y - a.y * -e.x) / det, u = (d.x * a.y - d.y * a.x) / det;
                if (t > 0 && u >= -.001f && u <= 1.001f) best = Mathf.Max(best, t);
            }
            return best;
        }

        /// <summary>Outline of the body (trunk and legs, no arms) at a height: the taut shape of cloth hanging around it.</summary>
        static List<Vector2> BodyHull(float y, float slab = .03f)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i < sample.Count; i++)
                if (sample.arm[i] < .3f && Mathf.Abs(sample.basePos[i].y - y) < slab) pts.Add(new Vector2(sample.basePos[i].x, sample.basePos[i].z));
            if (pts.Count < 6) throw new InvalidOperationException("No body outline at height " + y);
            return Hull(pts);
        }

        static float Near(float value, float reference) => value - Mathf.Round(value - reference);

        // ------------------------------------------------------------------ surfaces

        static Material Shared(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SharedArt + "/" + name + ".mat");
            if (material == null) throw new InvalidOperationException("Missing shared equipment material " + name + " (run the item armor models builder first)");
            return material;
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
            }
        }

        /// <summary>Tiling value noise: u, v in tile units, the given number of cells per tile.</summary>
        static float Noise(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi; fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = ((xi % cells) + cells) % cells, x1 = (x0 + 1) % cells, y0 = ((yi % cells) + cells) % cells, y1 = (y0 + 1) % cells;
            return Mathf.Lerp(Mathf.Lerp(Hash(x0, y0, seed), Hash(x1, y0, seed), fx), Mathf.Lerp(Hash(x0, y1, seed), Hash(x1, y1, seed), fx), fy);
        }

        static float Fbm(float u, float v, int cells, int seed) =>
            Noise(u, v, cells, seed) * .5f + Noise(u, v, cells * 2, seed + 1) * .3f + Noise(u, v, cells * 4, seed + 2) * .2f;

        /// <summary>Tiling albedo + normal map from one function (colour, height); height is in texels of relief.</summary>
        static Material Surface(string name, int size, Func<float, float, (Color colour, float height)> paint, float metallic, float smoothness, float bump)
        {
            string path = Art + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shader.Find("Emberdelve/Lit Speckle")); AssetDatabase.CreateAsset(material, path); }
            var colours = new Color[size * size]; var heights = new float[size * size]; var normals = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var (colour, height) = paint((x + .5f) / size, (y + .5f) / size);
                    colour.a = 1f; colours[y * size + x] = colour; heights[y * size + x] = height;
                }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = heights[y * size + (x + 1) % size] - heights[y * size + (x + size - 1) % size];
                    float dy = heights[((y + 1) % size) * size + x] - heights[((y + size - 1) % size) * size + x];
                    var n = new Vector3(-dx, -dy, 2f).normalized;
                    normals[y * size + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1f);
                }
            var albedo = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = name + "Albedo", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var normal = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = name + "Normal", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            albedo.SetPixels(colours); albedo.Apply(true); normal.SetPixels(normals); normal.Apply(true);
            material.SetTexture("_BaseMap", SaveTexture(albedo, name + "Albedo")); material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BumpMap", SaveTexture(normal, name + "Normal")); material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_BumpScale", bump); material.SetFloat("_Metallic", metallic); material.SetFloat("_Smoothness", smoothness);
            // Single-walled cloth and open helmets are seen from both sides.
            material.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Texture2D SaveTexture(Texture2D texture, string name)
        {
            string path = Art + "/" + name + ".asset";
            var old = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (old == null) { AssetDatabase.CreateAsset(texture, path); return texture; }
            EditorUtility.CopySerialized(texture, old); EditorUtility.SetDirty(old); Object.DestroyImmediate(texture);
            return old;
        }

        static Material Lining() => Plain("DarkLining", new Color(.085f, .075f, .065f), .05f);

        static Color Shade(Color c, float f) => new Color(c.r * f, c.g * f, c.b * f, 1f);

        /// <summary>Coarse twill: diagonal ribs, uneven dye, a few slubs.</summary>
        static Material Wool(string name, Color colour) => Surface(name, 256, (u, v) =>
        {
            float rib = Mathf.Sin((u + v) * 2f * Pi * 40f) * .5f + .5f;
            float cross = Mathf.Sin((u - v) * 2f * Pi * 40f) * .5f + .5f;
            float mottled = Fbm(u, v, 6, 11), slub = Mathf.Pow(Noise(u, v * 3f, 24, 5), 6f);
            float shade = .74f + .2f * mottled + .1f * rib * cross + .25f * slub;
            return (Shade(colour, shade), rib * 1.1f + cross * .5f + slub * 2f + Noise(u, v, 64, 3) * .8f);
        }, 0f, .06f, .9f);

        /// <summary>Quilting: two padded channels per tile running along v, a stitched groove between them.</summary>
        static Material Quilt(string name, Color colour) => Surface(name, 256, (u, v) =>
        {
            float x = Mathf.Repeat(u * 2f, 1f);
            float pillow = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Pi * x)), .45f);
            float groove = Mathf.Min(x, 1f - x) * 2f;                       // 0 at the seam
            bool stitch = groove < .07f && Mathf.Repeat(v * 14f, 1f) < .55f;
            float weave = Noise(u, v, 96, 7), worn = Fbm(u, v, 5, 21);
            float shade = (.58f + .34f * pillow) * (.82f + .22f * worn) * (.94f + .1f * weave);
            Color c = Shade(colour, shade);
            if (stitch) c = Color.Lerp(c, new Color(.42f, .36f, .26f), .55f);
            return (c, pillow * 9f + weave * .7f + (stitch ? 1.2f : 0f));
        }, 0f, .09f, 1.1f);

        /// <summary>Riveted mail: staggered rows of overlapping rings over a dark gap.</summary>
        static Material Mail(string name, Color colour) => Surface(name, 256, (u, v) =>
        {
            const int cols = 12, rowsN = 20;
            float best = 0f, tilt = 0f;
            int row = Mathf.FloorToInt(v * rowsN);
            for (int dr = -1; dr <= 1; dr++)
            {
                int j = row + dr; float cy = (j + .5f) / rowsN; float shift = (((j % 2) + 2) % 2) * .5f;
                int col = Mathf.FloorToInt(u * cols - shift);
                for (int dc = -1; dc <= 2; dc++)
                {
                    float cx = (col + dc + .5f + shift) / cols;
                    float du = (u - cx) * cols, dv = (v - cy) * rowsN * .62f;
                    float ringDistance = Mathf.Abs(Mathf.Sqrt(du * du + dv * dv) - .56f);
                    float h = Mathf.Clamp01(1f - ringDistance / .2f);
                    // Rings of neighbouring rows lean opposite ways; the upper half of each ring lies over the row above.
                    h *= .75f + .25f * Mathf.Clamp01(.5f + dv * 1.4f);
                    if (h > best) { best = h; tilt = du * (shift > 0 ? 1f : -1f); }
                }
            }
            float wire = Mathf.Sqrt(best);
            float tarnish = Fbm(u, v, 5, 31);
            float shade = (.12f + .78f * wire) * (.8f + .3f * tarnish) * (1f + .12f * tilt);
            return (Shade(colour, shade), wire * 4.5f);
        }, .82f, .38f, 1.0f);

        /// <summary>Hammered, darkened iron: soft dents, patina blotches, faint scratches.</summary>
        static Material Iron(string name, Color colour, float smoothness) => Surface(name, 256, (u, v) =>
        {
            float dent = Fbm(u, v, 7, 41), patina = Fbm(u, v, 3, 43);
            float scratch = Mathf.Pow(Noise(u * 1f, v * 9f, 32, 47), 9f);
            float shade = .8f + .16f * dent + .14f * patina - .25f * scratch;
            return (Shade(colour, shade), dent * 2.2f - scratch * 1.5f);
        }, .9f, smoothness, .35f);

        static Material Plain(string name, Color colour, float smoothness) => Surface(name, 64, (u, v) =>
        {
            float grain = Fbm(u, v, 8, 51);
            return (Shade(colour, .82f + .3f * grain), grain * 1.2f);
        }, 0f, smoothness, .6f);

        // ------------------------------------------------------------------ helmets

        /// <summary>
        /// Helmet shell around the head: an ellipsoid dome above its widest line (the equator) and a wall hanging below it.
        /// Front and back depths differ (a head is longer than it is wide, and a closed helm must clear the nose).
        /// </summary>
        sealed class Shell
        {
            public Vector3 c; public float a, cf, cb, b, flare;
            public float Equator(float th)
            {
                float cz = Mathf.Cos(th) >= 0 ? cf : cb, sx = Mathf.Sin(th) / a, sz = Mathf.Cos(th) / cz;
                return 1f / Mathf.Sqrt(sx * sx + sz * sz);
            }
            /// <summary>Horizontal radius of the shell at an angle (0 = front) and a height.</summary>
            public float Radius(float th, float y)
            {
                if (y >= c.y) { float h = (y - c.y) / b; return h >= 1f ? 0f : Equator(th) * Mathf.Sqrt(1f - h * h); }
                return Equator(th) * (1f + flare * (c.y - y));
            }
            /// <summary>k 0..1: crown to equator along the dome; above 1: down the wall, one unit per 10 cm.</summary>
            public Vector3 P(float th, float k, float extra = 0f)
            {
                var radial = new Vector3(Mathf.Sin(th), 0f, Mathf.Cos(th));
                if (k <= 1f)
                {
                    float phi = k * Pi * .5f, e = Equator(th);
                    Vector3 p = c + radial * (e * Mathf.Sin(phi)) + Vector3.up * (b * Mathf.Cos(phi));
                    return p + (p - c).normalized * extra;
                }
                float y = c.y - (k - 1f) * .1f;
                return new Vector3(c.x, y, c.z) + radial * (Radius(th, y) + extra);
            }
            public Vector3 Inside(Vector3 p) => new Vector3(c.x, Mathf.Min(p.y, c.y), c.z);
            public static float Angle(Vector3 p, Vector3 c) => Mathf.Atan2(p.x - c.x, p.z - c.z);
        }

        static List<Vector3> HeadPoints() => Enumerable.Range(0, bPos.Length).Where(i => bZone[i] == Zone.Head).Select(i => bPos[i]).ToList();

        /// <summary>
        /// Grows the shell until every covered head point is inside it with the margin, then verifies it. This is the
        /// guarantee that a head never pokes through a helmet.
        /// </summary>
        static Shell FitShell(string name, float flare, float margin, Func<Vector3, Shell, bool> covered)
        {
            var head = HeadPoints();
            if (head.Count < 200) throw new InvalidOperationException("Head vertices not found");
            float top = head.Max(p => p.y);
            var cranium = head.Where(p => p.y > top - .075f).ToList();
            var shell = new Shell { flare = flare };
            shell.c = new Vector3(0f, top - .088f, (cranium.Max(p => p.z) + cranium.Min(p => p.z)) * .5f);
            shell.a = cranium.Max(p => Mathf.Abs(p.x)) + margin;
            shell.cf = cranium.Max(p => p.z) - shell.c.z + margin; shell.cb = shell.c.z - cranium.Min(p => p.z) + margin;
            shell.b = top - shell.c.y + margin;
            int Outside(bool grow)
            {
                int outside = 0;
                foreach (var p in head)
                {
                    if (!covered(p, shell)) continue;
                    float th = Shell.Angle(p, shell.c);
                    float need = new Vector2(p.x - shell.c.x, p.z - shell.c.z).magnitude + margin;
                    float have = shell.Radius(th, p.y);
                    if (have >= need) continue;
                    outside++;
                    if (!grow) continue;
                    float ratio = Mathf.Min(need / Mathf.Max(have, .001f), 1.01f);
                    if (p.y > shell.c.y + shell.b * .55f) shell.b *= 1.006f;
                    else if (Mathf.Abs(Mathf.Sin(th)) > .75f) shell.a *= ratio;
                    else if (Mathf.Cos(th) > 0) shell.cf *= ratio;
                    else shell.cb *= ratio;
                }
                return outside;
            }
            for (int pass = 0; pass < 400 && Outside(true) > 0; pass++) { }
            int left = Outside(false), total = head.Count(p => covered(p, shell));
            Debug.Log("[AuthoredArmor] " + name + " shell width=" + (shell.a * 2f).ToString("F3") + " front=" + shell.cf.ToString("F3") + " back=" + shell.cb.ToString("F3") +
                " crown=" + shell.b.ToString("F3") + " outside=" + left + "/" + total);
            if (left > 0) throw new InvalidOperationException(name + ": " + left + " head points outside the helmet shell");
            return shell;
        }

        const int HelmCols = 48;
        static float HelmAngle(int c, int cols = HelmCols) => (c / (float)cols * 2f - 1f) * Pi;   // seam at the back, front in the middle

        static Model LeatherCap()
        {
            var m = new Model();
            int leather = m.Mat(Shared("WaxedBrownLeather")), seam = m.Mat(Shared("DarkSeamLeather")), cord = m.Mat(Shared("FlaxStitch")), brass = m.Mat(Shared("OxidisedBrass"));
            // Depth of the lower edge below the equator: a brow band in front, flaps over the ears, a neck guard behind.
            float Drop(float th)
            {
                float a = Mathf.Abs(th) * Mathf.Rad2Deg;
                return Curve(a, 48f, .004f, 70f, .082f, 108f, .086f, 132f, .05f, 180f, .046f);
            }
            var shell = FitShell("leather_cap", 1.6f, .007f, (p, s) => p.y >= s.c.y - Drop(Shell.Angle(p, s.c)) + .006f);
            m.Grid(10, HelmCols, (r, c) => shell.P(HelmAngle(c), r / 10f), leather, shell.Inside, null, null, 6f, 2f);
            m.Grid(6, HelmCols, (r, c) => { float th = HelmAngle(c); return shell.P(th, 1f + r / 6f * Drop(th) * 10f); }, leather, shell.Inside, null, null, 6f, 1.2f);
            // Dark lining inside the flaps (they stand off the neck and are seen from below and behind).
            m.Grid(6, HelmCols, (r, c) => { float th = HelmAngle(c); return shell.P(th, 1f + r / 6f * Drop(th) * 10f, -.002f); }, m.Mat(Lining()), p => p + (p - shell.Inside(p)));
            // Brow band over the join of dome and flaps, panel seams from the crown, a bound lower edge.
            m.Grid(2, HelmCols, (r, c) => shell.P(HelmAngle(c), r == 0 ? .86f : r == 1 ? 1.0f : 1.16f, .0028f), seam, shell.Inside, null, null, 8f, .4f);
            for (int k = 0; k < 6; k++)
            {
                float th = (k * 60f + 30f) * Mathf.Deg2Rad - Pi;
                var line = new List<Vector3>();
                for (int i = 1; i <= 12; i++) line.Add(shell.P(th, i / 12f * .88f, .0012f));
                m.Tube(line, .0022f, seam, 5);
            }
            m.Ellipsoid(shell.P(0f, 0f, .002f), new Vector3(.008f, .004f, .008f), brass, 8, 4);
            var rim = new List<Vector3>();
            for (int c = 0; c < 72; c++) { float th = HelmAngle(c, 72); rim.Add(shell.P(th, 1f + Drop(th) * 10f, .0005f)); }
            m.Tube(rim, .003f, seam, 6, true);
            for (int k = 0; k < HelmCols; k += 2) m.Ellipsoid(shell.P(HelmAngle(k), 1.0f, .0045f), new Vector3(.0024f, .0024f, .0024f), cord, 6, 3);
            foreach (float sign in new[] { -1f, 1f })
            {
                float th = sign * 90f * Mathf.Deg2Rad;
                Vector3 from = shell.P(th, 1f + Drop(th) * 10f);
                m.Tube(new[] { from, from + new Vector3(sign * .004f, -.022f, .006f), from + new Vector3(sign * .002f, -.05f, .014f), from + new Vector3(sign * -.002f, -.07f, .018f) }, .0019f, cord, 5);
            }
            return m;
        }

        static Model KettleHat()
        {
            var m = new Model();
            int iron = m.Mat(Iron("BlackenedIron", new Color(.30f, .31f, .33f), .46f)), bright = m.Mat(Shared("BurnishedSteelEdges"));
            int leather = m.Mat(Shared("DarkSeamLeather")), brass = m.Mat(Shared("OxidisedBrass"));
            const float wall = .014f;
            var shell = FitShell("kettle_hat", 0f, .008f, (p, s) => p.y >= s.c.y - wall + .004f);
            m.Grid(10, HelmCols, (r, c) => shell.P(HelmAngle(c), r / 10f), iron, shell.Inside, null, null, 4f, 2f);
            m.Grid(1, HelmCols, (r, c) => shell.P(HelmAngle(c), 1f + r * wall * 10f), iron, shell.Inside, null, null, 4f, .3f);
            // Wide brim sloping down and out, a little deeper at the back; rolled outer edge.
            Vector3 Brim(float th, float t)
            {
                float width = .072f + .012f * Mathf.Max(0f, -Mathf.Cos(th));
                Vector3 from = shell.P(th, 1f + wall * 10f);
                var radial = new Vector3(Mathf.Sin(th), 0f, Mathf.Cos(th));
                return from + radial * (width * t) + Vector3.down * (.036f * t * (.55f + .45f * t));
            }
            m.Grid(4, HelmCols, (r, c) => Brim(HelmAngle(c), r / 4f), iron, p => new Vector3(shell.c.x, p.y - .5f, shell.c.z), null, null, 4f, .5f);
            // Underside of the brim, facing down.
            m.Grid(4, HelmCols, (r, c) => Brim(HelmAngle(c), r / 4f) + Vector3.down * .0028f, iron, p => new Vector3(shell.c.x, p.y + .5f, shell.c.z), null, null, 4f, .5f);
            var edge = new List<Vector3>(); var root = new List<Vector3>();
            for (int c = 0; c < 72; c++) { float th = HelmAngle(c, 72); edge.Add(Brim(th, 1f)); root.Add(shell.P(th, 1f + wall * 10f, .001f)); }
            m.Tube(edge, .0034f, bright, 6, true);
            m.Tube(root, .003f, bright, 6, true);
            // Low comb from brow to nape, and the rivets of the lining band.
            var comb = new List<Vector3>();
            for (int i = 0; i <= 14; i++) comb.Add(shell.P(0f, 1f - i / 14f, -.0015f));
            for (int i = 1; i <= 14; i++) comb.Add(shell.P(Pi, i / 14f, -.0015f));
            m.Tube(comb, .0052f, bright, 6);
            for (int k = 0; k < 16; k++) m.Ellipsoid(shell.P(HelmAngle(k * 3 + 1), .9f, .0012f), new Vector3(.0034f, .0034f, .0034f), bright, 6, 3);
            ChinStrap(m, shell, leather, brass);
            return m;
        }

        /// <summary>Leather strap from the temples under the chin, laid on the measured cheeks and jaw.</summary>
        static void ChinStrap(Model m, Shell shell, int leather, int brass)
        {
            var head = HeadPoints();
            float low = head.Where(p => p.z > shell.c.z + .03f).Min(p => p.y);
            Vector3 chin = new Vector3(0f, low + .004f, head.Where(p => p.y < low + .012f && p.z > shell.c.z).Average(p => p.z));
            Vector3 temple = shell.P(100f * Mathf.Deg2Rad, 1.05f, -.006f);
            Vector3 centre = new Vector3(0f, (temple.y + chin.y) * .5f, (temple.z + chin.z) * .5f);
            Vector3 normal = Vector3.Cross(Vector3.right, (chin - new Vector3(0f, temple.y, temple.z)).normalized).normalized;
            var w = new Wrap(head, centre, normal, chin - centre, -.012f, .012f, 1, .012f);
            float end = Mathf.Abs(w.Angle(temple - centre));
            var line = w.Loop(0f, .003f, 28, -end, end);
            line[0] = Vector3.Lerp(line[0], shell.P(-100f * Mathf.Deg2Rad, 1.05f, -.004f), .7f); line[line.Count - 1] = Vector3.Lerp(line[line.Count - 1], temple, .7f);
            m.Ribbon(line, _ => normal * .0075f, leather, w.Inside, 6f);
            Vector3 at = line[6];
            m.Buckle(at + (at - centre).normalized * .002f, normal, Vector3.Cross(normal, (at - centre).normalized), .02f, .016f, brass);
        }

        static Model Barbute()
        {
            var m = new Model();
            int steel = m.Mat(Shared("TemperedSteel")), bright = m.Mat(Shared("BurnishedSteelEdges"));
            var head = HeadPoints();
            float chinY = head.Min(p => p.y);
            // The helm reaches the base of the jaw; the whole head above its lower rim is inside, the face included.
            const int cols = 80, wallRows = 16;
            float bottom = chinY + .012f;
            var shell = FitShell("barbute", .25f, .008f, (p, s) => p.y >= bottom + .004f);
            float depth = shell.c.y - bottom;
            // T-shaped face opening: an eye slit and a slot down to the rim, in whole grid cells so its edge is clean.
            var eyes = Enumerable.Range(0, bPos.Length).Where(i => bZone[i] == Zone.Head && boneNames[EmberdelveFirstPersonArms.DominantBone(bW[i])].StartsWith("eye")).Select(i => bPos[i]).ToList();
            float eyeTop = eyes.Max(p => p.y) + .012f, eyeLow = eyes.Min(p => p.y) - .008f;
            int rowTop = Mathf.Clamp(Mathf.RoundToInt((shell.c.y - eyeTop) / depth * wallRows), 0, wallRows - 3);
            int rowLow = Mathf.Clamp(Mathf.RoundToInt((shell.c.y - eyeLow) / depth * wallRows), rowTop + 2, wallRows - 2);
            const int eyeHalf = 6, slotHalf = 2;
            bool Open(int r, int c)
            {
                int fromFront = c >= cols / 2 ? c - cols / 2 : cols / 2 - 1 - c;
                if (r >= rowTop && r < rowLow) return fromFront < eyeHalf;
                return r >= rowLow && fromFront < slotHalf;
            }
            // The lower edge flares slightly, more at the nape.
            float Tail(float th, float t) => .012f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.72f, 1f, t)) * (.55f + .45f * Mathf.Max(0f, -Mathf.Cos(th)));
            Vector3 Wall(float th, float t, float extra = 0f) => shell.P(th, 1f + t * depth * 10f, Tail(th, t) + extra);
            m.Grid(12, cols, (r, c) => shell.P(HelmAngle(c, cols), r / 12f), steel, shell.Inside, null, null, 4f, 2f);
            m.Grid(wallRows, cols, (r, c) => Wall(HelmAngle(c, cols), r / (float)wallRows), steel, shell.Inside, Open, null, 4f, 2f);
            // Dark lining: the inside of the helm is seen through the face opening.
            m.Grid(wallRows, cols, (r, c) => Wall(HelmAngle(c, cols), r / (float)wallRows, -.0025f), m.Mat(Lining()), p => p + (p - shell.Inside(p)), Open);
            // Rolled edges: the opening outline and the lower rim.
            float Th(int fromFront, float sign) => sign * fromFront / (float)cols * 2f * Pi;
            float T(int row) => row / (float)wallRows;
            var outline = new List<Vector3>();
            void Run(float thA, float tA, float thB, float tB, int steps) { for (int i = 0; i < steps; i++) { float f = i / (float)steps; outline.Add(Wall(Mathf.Lerp(thA, thB, f), Mathf.Lerp(tA, tB, f), .0008f)); } }
            Run(Th(slotHalf, -1), 1f, Th(slotHalf, -1), T(rowLow), 10);
            Run(Th(slotHalf, -1), T(rowLow), Th(eyeHalf, -1), T(rowLow), 6);
            Run(Th(eyeHalf, -1), T(rowLow), Th(eyeHalf, -1), T(rowTop), 6);
            Run(Th(eyeHalf, -1), T(rowTop), Th(eyeHalf, 1), T(rowTop), 16);
            Run(Th(eyeHalf, 1), T(rowTop), Th(eyeHalf, 1), T(rowLow), 6);
            Run(Th(eyeHalf, 1), T(rowLow), Th(slotHalf, 1), T(rowLow), 6);
            Run(Th(slotHalf, 1), T(rowLow), Th(slotHalf, 1), 1f, 10);
            // ... and on around the lower rim, back to the start.
            Run(Th(slotHalf, 1), 1f, Pi, 1f, 30);
            Run(-Pi, 1f, Th(slotHalf, -1), 1f, 30);
            m.Tube(outline, .0036f, bright, 6, true);
            // Medial ridge from the brow over the crown to the nape, lining rivets around the back.
            var ridge = new List<Vector3>();
            for (int i = 0; i <= 12; i++) ridge.Add(shell.P(0f, .95f - i / 12f * .95f, -.0012f));
            for (int i = 1; i <= 12; i++) ridge.Add(shell.P(Pi, i / 12f, -.0012f));
            for (int i = 1; i <= 8; i++) ridge.Add(Wall(Pi, i / 8f * .9f, -.0012f));
            m.Tube(ridge, .0042f, bright, 6);
            for (int k = 0; k < 14; k++)
            {
                float th = Mathf.Lerp(.75f, 2f * Pi - .75f, k / 13f);
                m.Ellipsoid(Wall(th, .1f, .0012f), new Vector3(.003f, .003f, .003f), bright, 6, 3);
            }
            return m;
        }

        // ------------------------------------------------------------------ leg pieces

        static UvMap LegUV(float uTiles, float vTile) => (a, b, c, arm, uv) =>
        {
            int s = a.x + b.x + c.x < 0 ? 0 : 1;
            Vector3 o = L.hip[s], ax = L.legAxis[s];
            Vector3 f = (Vector3.forward - ax * Vector3.Dot(Vector3.forward, ax)).normalized, sd = Vector3.Cross(ax, f);
            float Turn(Vector3 p) { Vector3 d = p - o; return Mathf.Atan2(Vector3.Dot(d, sd), Vector3.Dot(d, f)) / (2f * Pi); }
            float t0 = Turn(a), t1 = Near(Turn(b), t0), t2 = Near(Turn(c), t0);
            // Mirrored left and right: the pattern meets itself along the centre seam, as cut cloth does.
            float mirror = s == 0 ? -1f : 1f;
            uv[0] = new Vector2(t0 * uTiles * mirror, Vector3.Dot(a - o, ax) / vTile);
            uv[1] = new Vector2(t1 * uTiles * mirror, Vector3.Dot(b - o, ax) / vTile);
            uv[2] = new Vector2(t2 * uTiles * mirror, Vector3.Dot(c - o, ax) / vTile);
        };

        /// <summary>
        /// Trousers from the waist to above the ankle. Thickness by height; "bag" adds hanging folds. Kept thin at the waist so
        /// every body piece closes over it, and thin below the calf so boots close over it.
        /// </summary>
        static Cloth LegCloth(Func<float, float> thickness, int relax, float bag)
        {
            var c = Cloth.From(i => (bZone[i] == Zone.Trunk || bZone[i] == Zone.Leg || bZone[i] == Zone.Foot) && bPos[i].y < L.waist + .09f, 1);
            c.Clip(i => L.waist - c.basePos[i].y);
            c.Clip(i =>
            {
                if (c.leg[i] < .5f) return 1f;
                int s = c.basePos[i].x < 0 ? 0 : 1;
                return Vector3.Dot(c.basePos[i] - L.cuff[s], L.shinUp[s]);
            });
            c.Offset(i =>
            {
                Vector3 p = c.basePos[i]; int s = p.x < 0 ? 0 : 1;
                float o = thickness(p.y);
                // Inner thighs face each other: the cloth cannot be thicker than the gap between them.
                float inward = c.baseNrm[i].x * (p.x < 0 ? -1f : 1f);
                if (inward < -.25f) o = Mathf.Min(o, Mathf.Max(.004f, Mathf.Abs(p.x) * .75f));
                return o;
            });
            c.Smooth(relax, .5f);
            // Hanging folds, added after the relaxation so it does not iron them out: long ridges down the leg that drift
            // around it, none on the seat or under the calf tie.
            if (bag > 0f)
                for (int i = 0; i < c.Count; i++)
                {
                    Vector3 p = c.basePos[i]; int s = p.x < 0 ? 0 : 1;
                    Vector3 axis = Vector3.Lerp(L.hip[s], L.ankle[s], Mathf.InverseLerp(L.hip[s].y, L.ankle[s].y, p.y));
                    float th = Mathf.Atan2(p.z - axis.z, p.x - axis.x);
                    float loose = Curve(p.y, L.ankle[s].y + .29f, 0f, L.ankle[s].y + .37f, 1f, L.hip[s].y - .30f, 1f, L.hip[s].y - .16f, 0f);
                    float fold = Mathf.Sin(th * 3f + p.y * 7f + Mathf.Sin(p.y * 17f) * .6f) * .75f + Mathf.Sin(th * 5f - p.y * 11f) * .25f;
                    c.pos[i] += c.baseNrm[i] * (bag * .006f * loose * fold);
                }
            return c;
        }

        static Wrap WaistWrap(Cloth c) => new Wrap(c.pos, new Vector3(0f, L.waist, L.zc), Vector3.up, Vector3.forward, -.08f, .01f);
        static Wrap LegWrap(Cloth c, int s, Vector3 origin, Vector3 axis, float t0, float t1, int blur = 0) =>
            new Wrap(Enumerable.Range(0, c.Count).Where(i => c.leg[i] > .5f && (c.pos[i].x < 0 ? 0 : 1) == s).Select(i => c.pos[i]), origin, axis, Vector3.forward, t0, t1, blur);

        static Model ClothTrousers()
        {
            var m = new Model();
            int wool = m.Mat(Wool("UndyedWool", new Color(.29f, .265f, .22f))), band = m.Mat(Wool("UndyedWoolDark", new Color(.17f, .15f, .125f))), cord = m.Mat(Shared("FlaxStitch"));
            float ankle = L.ankle[0].y, hip = L.hip[0].y;
            // Loose from hip to calf, drawn in by a tie under the calf and wrapped close down to the ankle.
            var c = LegCloth(y => Curve(y, ankle + .255f, .0055f, ankle + .30f, .010f, ankle + .365f, .042f, ankle + .46f, .032f, hip - .34f, .033f,
                hip - .20f, .020f, hip - .10f, .016f, hip - .01f, .010f, hip + .04f, .006f), 6, 1f);
            m.AddCloth(c, wool, LegUV(6f, .09f));
            m.skin = Nearest(c.pos, c.w, 3);
            var waist = WaistWrap(c);
            Band(m, waist, -.03f, .002f, .0015f, .003f, band, 48, 3);
            foreach (float sign in new[] { -1f, 1f })
            {
                Vector3 from = waist.P(-.015f, sign * .06f, .0055f);
                m.Tube(new[] { from, from + new Vector3(sign * .008f, -.03f, .004f), from + new Vector3(sign * .014f, -.07f, .002f), from + new Vector3(sign * .012f, -.105f, -.002f) }, .0026f, cord, 5);
                m.Ellipsoid(from + new Vector3(sign * .012f, -.109f, -.002f), new Vector3(.004f, .006f, .004f), cord, 6, 4);
            }
            m.Ellipsoid(waist.P(-.015f, 0f, .006f), new Vector3(.011f, .006f, .004f), cord, 8, 4);
            for (int s = 0; s < 2; s++)
            {
                Vector3 axis = L.ankle[s] - L.knee[s]; float length = axis.magnitude;
                var shin = LegWrap(c, s, L.knee[s], axis, 0f, length);
                float tie = length - .285f;
                m.Tube(shin.Loop(tie, .0015f, 24), .003f, band, 5, true);
                m.Tube(shin.Loop(tie + .012f, .001f, 24), .0026f, band, 5, true);
                float outer = shin.Angle(new Vector3(s == 0 ? -1f : 1f, 0f, .4f));
                Vector3 knot = shin.P(tie + .006f, outer, .004f);
                m.Ellipsoid(knot, new Vector3(.006f, .006f, .006f), cord, 6, 4);
                m.Tube(new[] { knot, knot + new Vector3(0f, -.025f, .004f), knot + new Vector3(0f, -.05f, .002f) }, .002f, cord, 5);
            }
            return m;
        }

        static Model PaddedLeggings()
        {
            var m = new Model();
            int quilt = m.Mat(Quilt("OchreQuilt", new Color(.33f, .29f, .21f))), pad = m.Mat(Quilt("OchreQuiltDark", new Color(.21f, .18f, .13f)));
            int seam = m.Mat(Shared("DarkSeamLeather")), cord = m.Mat(Shared("FlaxStitch"));
            float ankle = L.ankle[0].y, hip = L.hip[0].y;
            var c = LegCloth(y => Curve(y, ankle + .24f, .006f, ankle + .32f, .010f, hip - .08f, .011f, hip - .01f, .008f, hip + .04f, .0055f), 2, 0f);
            m.AddCloth(c, quilt, LegUV(7f, .07f));
            m.skin = Nearest(c.pos, c.w, 3);
            var waist = WaistWrap(c);
            Band(m, waist, -.028f, .002f, .0015f, .002f, seam, 48, 2);
            // Front lacing under the waistband.
            for (int k = 0; k < 3; k++)
            {
                float t = -.04f - k * .022f;
                m.Tube(new[] { waist.P(t, -.1f, .003f), waist.P(t - .01f, 0f, .004f), waist.P(t - .02f, .1f, .003f) }, .0018f, cord, 4);
                m.Tube(new[] { waist.P(t, .1f, .003f), waist.P(t - .01f, 0f, .0045f), waist.P(t - .02f, -.1f, .003f) }, .0018f, cord, 4);
            }
            for (int s = 0; s < 2; s++)
            {
                // Padded knee: a raised cushion quilted across the leg, with a stitched border.
                var knee = LegWrap(c, s, L.knee[s], L.legAxis[s], -.13f, .13f, 1);
                const int rows = 8, cols = 10; const float half = 1.2f;
                Vector3 Pad(int r, int col, float lift = 0f)
                {
                    float t = Mathf.Lerp(-.078f, .078f, r / (float)rows), a = Mathf.Lerp(-half, half, col / (float)cols);
                    float swell = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Pi * r / rows)), .55f) * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(a / half * Pi * .5f)), .5f);
                    return knee.P(t, a, .0015f + .009f * swell + lift);
                }
                m.Grid(rows, cols, (r, col) => Pad(r, col), pad, knee.Inside, null, (r, col) => new Vector2(r / (float)rows * 3f, col / (float)cols * 1.5f));
                var border = new List<Vector3>();
                for (int col = 0; col < cols; col++) border.Add(Pad(0, col, .001f));
                for (int r = 0; r < rows; r++) border.Add(Pad(r, cols, .001f));
                for (int col = cols; col > 0; col--) border.Add(Pad(rows, col, .001f));
                for (int r = rows; r > 0; r--) border.Add(Pad(r, 0, .001f));
                m.Tube(border, .0024f, seam, 5, true);
            }
            return m;
        }

        static Model PlateLegs()
        {
            var m = new Model();
            int padding = m.Mat(Quilt("SootQuilt", new Color(.16f, .15f, .14f))), steel = m.Mat(Shared("TemperedSteel")), bright = m.Mat(Shared("BurnishedSteelEdges"));
            int leather = m.Mat(Shared("DarkSeamLeather")), brass = m.Mat(Shared("OxidisedBrass"));
            float ankle = L.ankle[0].y, hip = L.hip[0].y;
            var c = LegCloth(y => Curve(y, ankle + .24f, .0055f, ankle + .32f, .008f, hip - .08f, .009f, hip - .01f, .007f, hip + .04f, .005f), 2, 0f);
            m.AddCloth(c, padding, LegUV(7f, .07f));
            var cloth = Nearest(c.pos, c.w, 3);
            m.skin = cloth;
            var waist = WaistWrap(c);
            Band(m, waist, -.034f, -.006f, .002f, .0015f, leather, 48, 2);
            m.Buckle(waist.P(-.02f, 0f, .0045f), Vector3.right, Vector3.up, .026f, .03f, brass);

            void Rim(Func<int, int, Vector3> point, int rows, int cols, float radius)
            {
                var line = new List<Vector3>();
                for (int col = 0; col < cols; col++) line.Add(point(0, col));
                for (int r = 0; r < rows; r++) line.Add(point(r, cols));
                for (int col = cols; col > 0; col--) line.Add(point(rows, col));
                for (int r = rows; r > 0; r--) line.Add(point(r, 0));
                m.Tube(line, radius, bright, 5, true);
            }
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                // Cuisse: front and outer thigh, higher on the outside, a shallow medial ridge.
                Vector3 thighAxis = L.knee[s] - L.hip[s]; float thigh = thighAxis.magnitude;
                var upper = LegWrap(c, s, L.hip[s], thighAxis, .09f, thigh + .1f, 1);
                float outer = upper.Angle(new Vector3(side, 0f, 0f));
                float mid = outer * .2f; const float half = 1.7f;
                const int rows = 9, cols = 14;
                Vector3 Cuisse(int r, int col, float lift = 0f)
                {
                    float u = col / (float)cols * 2f - 1f, a = mid + u * half;
                    float outside = Mathf.Clamp01(u * Mathf.Sign(outer) * .5f + .5f);
                    float top = Mathf.Lerp(.20f, .125f, Mathf.SmoothStep(0f, 1f, outside)), low = thigh - .072f + .012f * u * u;
                    float t = Mathf.Lerp(top, low, r / (float)rows);
                    return upper.P(t, a, .007f + .004f * Mathf.Exp(-u * u * 18f) + lift);
                }
                m.skin = RigidAt(upper.Centre(thigh * .55f));
                m.Grid(rows, cols, (r, col) => Cuisse(r, col), steel, upper.Inside, null, null, 2f, 2f);
                Rim((r, col) => Cuisse(r, col, .0006f), rows, cols, .0028f);
                foreach (int row in new[] { 1, rows - 1 })
                    foreach (int col in new[] { 1, cols - 1 }) m.Ellipsoid(Cuisse(row, col, .001f), new Vector3(.003f, .003f, .003f), bright, 6, 3);
                // Straps around the back of the thigh follow the cloth.
                m.skin = cloth;
                foreach (float t in new[] { .24f, thigh - .13f })
                    Band(m, upper, t - .011f, t + .011f, .004f, .001f, leather, 18, 1, mid + half - .12f, mid - half + .12f + 2f * Pi, 3f);
                // A leather point from the belt carries the cuisse.
                Vector3 hook = Cuisse(0, cols / 2 + (int)Mathf.Sign(outer) * 3);
                Vector3 belt = waist.P(-.03f, side * .62f, .0035f);
                var point = new List<Vector3>();
                for (int i = 0; i <= 6; i++) { Vector3 p = Vector3.Lerp(belt, hook, i / 6f); point.Add(p + (p - new Vector3(0f, p.y, L.zc)).normalized * (.012f * Mathf.Sin(Pi * i / 6f))); }
                m.Ribbon(point, _ => new Vector3(.009f * -Mathf.Cos(side * .62f), 0f, .009f * Mathf.Sin(side * .62f) * side), leather, p => new Vector3(0f, p.y, L.zc), 3f);

                // Greave: the shin and both sides of the calf, strapped behind.
                Vector3 shinAxis = L.ankle[s] - L.knee[s]; float shin = shinAxis.magnitude;
                var lower = LegWrap(c, s, L.knee[s], shinAxis, -.13f, shin, 1);
                const float greaveHalf = 1.85f;
                Vector3 Greave(int r, int col, float lift = 0f)
                {
                    float u = col / (float)cols * 2f - 1f, a = u * greaveHalf;
                    float t = Mathf.Lerp(.082f - .01f * u * u, shin - .062f, r / (float)rows);
                    return lower.P(t, a, .0065f + .0035f * Mathf.Exp(-u * u * 20f) + lift);
                }
                m.skin = RigidAt(lower.Centre(shin * .5f));
                m.Grid(rows, cols, (r, col) => Greave(r, col), steel, lower.Inside, null, null, 2f, 2f);
                Rim((r, col) => Greave(r, col, .0006f), rows, cols, .0026f);
                m.skin = cloth;
                foreach (float t in new[] { .15f, .27f })
                    Band(m, lower, t - .01f, t + .01f, .0035f, .001f, leather, 14, 1, greaveHalf - .12f, -greaveHalf + .12f + 2f * Pi, 3f);

                // Knee cop with its side wing, carried by the shin so it never shrinks in a bend.
                var knee = LegWrap(c, s, L.knee[s], L.legAxis[s], -.13f, .13f, 1);
                const int copRows = 8, copCols = 12; const float copHalf = 1.5f;
                Vector3 Cop(int r, int col, float lift = 0f)
                {
                    float v = r / (float)copRows * 2f - 1f, u = col / (float)copCols * 2f - 1f;
                    float dome = Mathf.Sqrt(Mathf.Max(0f, 1f - v * v)) * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(u * Pi * .5f)), .6f);
                    return knee.P(v * .066f, u * copHalf, .008f + .02f * dome + lift);
                }
                var rigid = RigidAt(lower.Centre(.1f));
                m.skin = rigid;
                m.Grid(copRows, copCols, (r, col) => Cop(r, col), steel, knee.Inside, null, null, 1f, 1f);
                Rim((r, col) => Cop(r, col, .0006f), copRows, copCols, .0028f);
                float wingAngle = knee.Angle(new Vector3(side, 0f, .12f));
                Vector3 wing = knee.P(0f, wingAngle, .017f), radial = knee.Dir(wingAngle);
                var facing = Quaternion.LookRotation(Vector3.Cross(knee.axis, radial), -knee.axis);
                m.Ellipsoid(wing, new Vector3(.0035f, .043f, .037f), steel, 12, 6, facing);
                var wingRim = new List<Vector3>();
                for (int i = 0; i < 20; i++) { float a = i / 20f * 2f * Pi; wingRim.Add(wing + facing * new Vector3(0f, Mathf.Cos(a) * .043f, Mathf.Sin(a) * .037f)); }
                m.Tube(wingRim, .0026f, bright, 5, true);
                m.Ellipsoid(wing + radial * .004f, new Vector3(.004f, .004f, .004f), bright, 6, 3);
                m.skin = cloth;
            }
            return m;
        }

        // ------------------------------------------------------------------ body pieces

        static UvMap TorsoUV(float trunkTiles, float armTiles, float vTile, bool planarShoulders) => (a, b, c, arm, uv) =>
        {
            if (arm > .5f)
            {
                int s = a.x + b.x + c.x < 0 ? 0 : 1;
                Vector3 o = L.shoulder[s], ax = L.armAxis[s];
                Vector3 f = (Vector3.forward - ax * Vector3.Dot(Vector3.forward, ax)).normalized, sd = Vector3.Cross(ax, f);
                float Turn(Vector3 p) { Vector3 d = p - o; return Mathf.Atan2(Vector3.Dot(d, sd), Vector3.Dot(d, f)) / (2f * Pi); }
                float t0 = Turn(a), t1 = Near(Turn(b), t0), t2 = Near(Turn(c), t0);
                uv[0] = new Vector2(t0 * armTiles, Vector3.Dot(a - o, ax) / vTile);
                uv[1] = new Vector2(t1 * armTiles, Vector3.Dot(b - o, ax) / vTile);
                uv[2] = new Vector2(t2 * armTiles, Vector3.Dot(c - o, ax) / vTile);
                return;
            }
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            if (planarShoulders && Mathf.Abs(n.y) > .72f)
            {
                // Isotropic patterns (mail) would stretch where the surface lies flat on the shoulders: lay them from above.
                uv[0] = new Vector2(a.x, a.z) / vTile; uv[1] = new Vector2(b.x, b.z) / vTile; uv[2] = new Vector2(c.x, c.z) / vTile;
                return;
            }
            float Around(Vector3 p) => Mathf.Atan2(p.x, p.z - L.zc) / (2f * Pi);
            float r0 = Around(a), r1 = Near(Around(b), r0), r2 = Near(Around(c), r0);
            uv[0] = new Vector2(r0 * trunkTiles, a.y / vTile); uv[1] = new Vector2(r1 * trunkTiles, b.y / vTile); uv[2] = new Vector2(r2 * trunkTiles, c.y / vTile);
        };

        sealed class Coat
        {
            public Cloth c; public float bottom; public Func<Vector3, BoneWeight> skin;
        }

        /// <summary>
        /// Shirt from the waist up the neck with short sleeves, derived from the body. The neckline is cut across the neck
        /// itself (metres along the neck from the neck joint), above the slope of the shoulders, so it is a clean ring;
        /// sleeve is the sleeve length from the shoulder joint.
        /// </summary>
        static Coat CoatCloth(float neckline, float sleeve, Func<float, float> trunk, Func<float, float> arm, int relax)
        {
            var coat = new Coat { bottom = L.waist + .005f };
            var c = Cloth.From(i =>
            {
                if (bPos[i].y < coat.bottom - .09f) return false;
                if (bZone[i] == Zone.Trunk || bZone[i] == Zone.Neck || bZone[i] == Zone.ArmUp) return true;
                if (bZone[i] != Zone.ArmLow) return false;
                int s = bPos[i].x < 0 ? 0 : 1;
                return Vector3.Dot(bPos[i] - L.elbow[s], L.armAxis[s]) < .09f;
            }, 1);
            c.Clip(i => c.basePos[i].y - coat.bottom);
            c.Clip(i => neckline - Vector3.Dot(c.basePos[i] - L.neck, L.neckAxis));
            c.Clip(i =>
            {
                if (c.arm[i] < .5f) return 1f;
                int s = c.basePos[i].x < 0 ? 0 : 1;
                return sleeve - Vector3.Dot(c.basePos[i] - L.shoulder[s], L.armAxis[s]);
            });
            c.Offset(i =>
            {
                Vector3 p = c.basePos[i]; int s = p.x < 0 ? 0 : 1;
                float along = Mathf.Clamp01(Vector3.Dot(p - L.shoulder[s], L.armAxis[s]) / sleeve);
                return Mathf.Lerp(trunk(p.y), arm(along), Mathf.SmoothStep(0f, 1f, c.arm[i]));
            });
            c.Smooth(relax, .5f);
            coat.c = c; coat.skin = Nearest(c.pos, c.w, 3);
            return coat;
        }

        /// <summary>
        /// Skirt hanging from the waist over the hips and thighs: at each height the taut outline around both legs plus an
        /// offset. It takes its weights from the body under it, so each side swings with its thigh and the middle hangs between.
        /// </summary>
        static void Skirt(Model m, int mat, int trim, int lining, float top, float hem, float topOffset, float hemOffset, int frontSlit, int backSlit, float uTiles, float vTile)
        {
            const int rows = 10, cols = 72;
            var radius = new float[rows + 1, cols + 1];
            var centre = new Vector2(0f, L.zc);
            for (int r = 0; r <= rows; r++)
            {
                float y = Mathf.Lerp(top, hem, r / (float)rows);
                var hull = BodyHull(y);
                float offset = Mathf.Lerp(topOffset, hemOffset, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(r / (rows * .6f))));
                for (int c = 0; c <= cols; c++) radius[r, c] = HullRadius(hull, centre, HelmAngle(c, cols)) + offset;
            }
            Vector3 At(int r, int c)
            {
                float th = HelmAngle(c, cols), y = Mathf.Lerp(top, hem, r / (float)rows);
                // A slit opens slightly toward the hem.
                float open = 0f;
                if (frontSlit > 0 && r > rows - frontSlit) open += .012f * (r - (rows - frontSlit)) / frontSlit * (c == cols / 2 - 1 ? -1f : c == cols / 2 + 1 ? 1f : 0f);
                if (backSlit > 0 && r > rows - backSlit) open += .012f * (r - (rows - backSlit)) / backSlit * (c == 1 ? 1f : c == cols - 1 ? -1f : 0f);
                th += open / Mathf.Max(.05f, radius[r, c]);
                return new Vector3(Mathf.Sin(th) * radius[r, c], y, L.zc + Mathf.Cos(th) * radius[r, c]);
            }
            bool Hole(int r, int c) =>
                (frontSlit > 0 && r >= rows - frontSlit && (c == cols / 2 - 1 || c == cols / 2)) || (backSlit > 0 && r >= rows - backSlit && (c == 0 || c == cols - 1));
            // The back of the skirt follows the thighs only partly: a thigh lifting forward would otherwise swing the cloth
            // behind it up and out. The front follows fully, so a raised thigh never comes through it.
            var topHull = BodyHull(top);
            m.skin = p =>
            {
                float th = Mathf.Atan2(p.x, p.z - L.zc);
                float behind = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(100f, 160f, Mathf.Abs(th) * Mathf.Rad2Deg));
                var w = sampleSkin(p);
                if (behind <= 0f) return w;
                float r0 = HullRadius(topHull, centre, th);
                var hips = sampleSkin(new Vector3(Mathf.Sin(th) * r0, top, L.zc + Mathf.Cos(th) * r0));
                return Mix(w, hips, .65f * behind);
            };
            m.Grid(rows, cols, At, mat, p => new Vector3(0f, p.y, L.zc), Hole, (r, c) => new Vector2((c / (float)cols - .5f) * uTiles, Mathf.Lerp(top, hem, r / (float)rows) / vTile));
            // Lining: the inside of the skirt shows whenever a leg lifts it.
            Vector3 Inner(int r, int c) { Vector3 p = At(r, c); return p - new Vector3(p.x, 0f, p.z - L.zc).normalized * .003f; }
            m.Grid(rows, cols, Inner, lining, p => new Vector3(p.x * 3f, p.y, L.zc + (p.z - L.zc) * 3f), Hole);
            // Bound hem and slit edges.
            var runs = new List<List<Vector3>>();
            List<Vector3> Hem(int from, int to) { var line = new List<Vector3>(); for (int c = from; c <= to; c++) line.Add(At(rows, c)); return line; }
            List<Vector3> Edge(int c, int slit) { var line = new List<Vector3>(); for (int r = rows - slit; r <= rows; r++) line.Add(At(r, c)); return line; }
            if (frontSlit > 0) { runs.Add(Edge(cols / 2 - 1, frontSlit)); runs.Add(Edge(cols / 2 + 1, frontSlit)); }
            if (backSlit > 0) { runs.Add(Edge(1, backSlit)); runs.Add(Edge(cols - 1, backSlit)); }
            if (frontSlit > 0 && backSlit > 0) { runs.Add(Hem(1, cols / 2 - 1)); runs.Add(Hem(cols / 2 + 1, cols - 1)); }
            else if (frontSlit > 0) { var line = Hem(cols / 2 + 1, cols); line.AddRange(Hem(1, cols / 2 - 1)); runs.Add(line); }
            else if (backSlit > 0) runs.Add(Hem(1, cols - 1));
            else { var line = Hem(0, cols - 1); m.Tube(line, .0036f, trim, 5, true); }
            foreach (var run in runs) m.Tube(run, .0036f, trim, 5);
        }

        static void WaistBelt(Model m, int leather, int brass, Cloth coat, float y, float width, bool tail)
        {
            const int cols = 72;
            var centre = new Vector2(0f, L.zc);
            // The belt lies on the coat itself: the coat's own outline just above its lower edge.
            var ring = new Wrap(coat.pos, new Vector3(0f, y, L.zc), Vector3.up, Vector3.forward, 0f, .04f, 1);
            Vector3 At(float th, float dy, float extra) { float r = ring.R(.012f, th) + .0005f + extra; return new Vector3(Mathf.Sin(th) * r, y + dy, L.zc + Mathf.Cos(th) * r); }
            m.skin = sampleSkin;
            m.Grid(2, cols, (r, c) => At(HelmAngle(c, cols), (1 - r) * width * .5f, r == 1 ? .0025f : 0f), leather, p => new Vector3(0f, p.y, L.zc), null, null, 12f, .5f);
            m.Buckle(At(0f, 0f, .005f), Vector3.right, Vector3.up, width * .9f, width * 1.25f, brass);
            if (!tail) return;
            // The free end passes the buckle and hangs down the left hip.
            var line = new List<Vector3>();
            for (int i = 0; i <= 4; i++) line.Add(At(.05f + i * .05f, 0f, .006f));
            for (int i = 1; i <= 4; i++)
            {
                float yy = y - i * .022f; var h = BodyHull(yy);
                float th = .27f; float r = Mathf.Max(ring.R(.012f, th) + .004f, HullRadius(h, centre, th) + .022f + i * .0025f);
                line.Add(new Vector3(Mathf.Sin(th) * r, yy, L.zc + Mathf.Cos(th) * r));
            }
            m.Ribbon(line, i => i <= 4 ? Vector3.up * (width * .38f) : new Vector3(Mathf.Cos(.27f), 0f, -Mathf.Sin(.27f)) * (width * .38f), leather, p => new Vector3(0f, p.y, L.zc), 4f);
        }

        static Wrap NeckWrap()
        {
            var points = new List<Vector3>();
            for (int i = 0; i < sample.Count; i++) if (sample.arm[i] < .3f && sample.basePos[i].y > L.neck.y - .2f) points.Add(sample.basePos[i]);
            return new Wrap(points, L.neck, L.neckAxis, Vector3.forward, -.13f, .1f, 2, .015f);
        }

        /// <summary>
        /// Standing collar: a tube around the neck that starts just under the neckline of the coat (cut at neckline metres
        /// along the neck from the neck joint) and rises by height. A gap leaves the front open.
        /// </summary>
        static void Collar(Model m, int mat, int trim, float neckline, float height, float topExtra, bool openFront, float uTiles)
        {
            var neck = NeckWrap();
            const int rows = 6, cols = 40;
            float from = neckline - .03f;
            Vector3 At(int r, int c)
            {
                float f = r / (float)rows, a = HelmAngle(c, cols), t = Mathf.Lerp(from, neckline + height, f);
                return neck.P(t, a, Mathf.Lerp(.005f, topExtra, f) + .003f * f * f * f);
            }
            bool Hole(int r, int c) => openFront && r >= 3 && (c == cols / 2 - 1 || c == cols / 2);
            m.skin = sampleSkin;
            m.Grid(rows, cols, At, mat, neck.Inside, Hole, (r, c) => new Vector2((c / (float)cols - .5f) * uTiles, r / (float)rows * .6f));
            var rim = new List<Vector3>();
            if (openFront)
            {
                for (int r = 3; r <= rows; r++) rim.Add(At(r, cols / 2 + 1));
                for (int c = cols / 2 + 2; c <= cols; c++) rim.Add(At(rows, c));
                for (int c = 1; c <= cols / 2 - 1; c++) rim.Add(At(rows, c));
                for (int r = rows - 1; r >= 3; r--) rim.Add(At(r, cols / 2 - 1));
                m.Tube(rim, .003f, trim, 5);
            }
            else
            {
                for (int c = 0; c < cols; c++) rim.Add(At(rows, c));
                m.Tube(rim, .003f, trim, 5, true);
            }
        }

        static void BindEdges(Model m, Cloth c, int trim, float radius, Func<List<Vector3>, bool> which, Func<List<Vector3>, bool> turnIn)
        {
            foreach (var loop in c.BoundaryLoops())
            {
                var line = loop.Select(i => c.pos[i]).ToList();
                if (!which(line)) continue;
                m.Tube(line, radius, trim, 5, true);
                // Turned-in hem: closes the gap between the edge and the body, so nobody looks up a sleeve into nothing.
                if (!turnIn(line)) continue;
                var inner = loop.Select(i => c.basePos[i] + c.baseNrm[i] * .002f).ToList();
                Vector3 middle = line.Aggregate(Vector3.zero, (a, b) => a + b) / line.Count;
                m.Grid(1, loop.Count, (r, k) => r == 0 ? line[k % line.Count] : inner[k % line.Count], trim, _ => middle);
            }
        }

        static Model Gambeson()
        {
            var m = new Model();
            int quilt = m.Mat(Quilt("MadderQuilt", new Color(.34f, .125f, .085f))), trim = m.Mat(Quilt("MadderQuiltDark", new Color(.20f, .075f, .055f)));
            int leather = m.Mat(Shared("DarkSeamLeather")), cord = m.Mat(Shared("FlaxStitch")), horn = m.Mat(Plain("HornToggle", new Color(.62f, .55f, .42f), .35f));
            int brass = m.Mat(Shared("OxidisedBrass")), lining = m.Mat(Lining());
            float hip = L.hip[0].y;
            var coat = CoatCloth(.012f, .19f, y => Curve(y, hip + .08f, .0155f, hip + .2f, .0135f, L.neck.y - .06f, .012f, L.neck.y, .009f), t => Mathf.Lerp(.013f, .019f, t * t), 2);
            m.AddCloth(coat.c, quilt, TorsoUV(16f, 5f, .07f, false));
            m.skin = coat.skin;
            // Bound sleeve cuffs and neckline (the waist edge sits under the belt).
            BindEdges(m, coat.c, trim, .0042f, line => Mathf.Abs(line.Average(p => p.x)) > .12f || line.Average(p => p.y) > L.neck.y - .1f, line => Mathf.Abs(line.Average(p => p.x)) > .12f);
            Collar(m, quilt, trim, .012f, .04f, .0085f, true, 6f);
            float top = coat.bottom + .012f, hem = L.hip[0].y - .16f;
            Skirt(m, quilt, trim, lining, top, hem, .0155f, .035f, 3, 0, 16f, .07f);
            WaistBelt(m, leather, brass, coat.c, coat.bottom + .004f, .026f, false);
            // Front placket with horn toggles on cord loops.
            m.skin = coat.skin;
            var grid = new PointGrid(coat.c.pos);
            float Front(float x, float y)
            {
                float z = float.MinValue;
                foreach (var (index, _) in grid.Near(new Vector3(x, y, L.zc + .14f), 12)) { var p = coat.c.pos[index]; if (Mathf.Abs(p.x - x) < .03f && Mathf.Abs(p.y - y) < .03f) z = Mathf.Max(z, p.z); }
                return z;
            }
            var placket = new List<Vector3>(); float neckY = L.neck.y - .055f;
            for (float y = neckY; y > coat.bottom + .02f; y -= .02f) placket.Add(new Vector3(0f, y, Front(0f, y) + .0025f));
            for (int pass = 0; pass < 2; pass++) for (int i = 1; i + 1 < placket.Count; i++) placket[i] = new Vector3(0f, placket[i].y, (placket[i - 1].z + placket[i].z * 2f + placket[i + 1].z) * .25f + (pass == 1 ? .0006f : 0f));
            m.Ribbon(placket, _ => Vector3.right * .013f, trim, p => new Vector3(0f, p.y, L.zc), placket.Count * .25f);
            for (int k = 0; k < 4; k++)
            {
                float y = Mathf.Lerp(neckY - .04f, coat.bottom + .06f, k / 3f);
                var loop = new List<Vector3>();
                for (int i = 0; i <= 6; i++) { float x = Mathf.Lerp(-.04f, .028f, i / 6f); loop.Add(new Vector3(x, y, Mathf.Max(Front(x, y), Front(0f, y)) + .006f)); }
                m.Tube(loop, .0026f, cord, 5);
                m.Ellipsoid(new Vector3(.014f, y, Front(0f, y) + .0105f), new Vector3(.006f, .019f, .006f), horn, 6, 4);
            }
            return m;
        }

        static Model Hauberk()
        {
            var m = new Model();
            int mail = m.Mat(Mail("RivetedMail", new Color(.36f, .37f, .39f))), leather = m.Mat(Shared("WaxedBrownLeather")), edge = m.Mat(Shared("DarkSeamLeather"));
            int brass = m.Mat(Shared("OxidisedBrass")), padding = m.Mat(Quilt("SootQuilt", new Color(.16f, .15f, .14f))), lining = m.Mat(Lining());
            float hip = L.hip[0].y;
            var coat = CoatCloth(.008f, .175f, y => Curve(y, hip + .08f, .0145f, hip + .2f, .0115f, L.neck.y - .06f, .011f, L.neck.y, .009f), t => Mathf.Lerp(.012f, .022f, t * t), 2);
            m.AddCloth(coat.c, mail, TorsoUV(10f, 3f, .10f, true));
            m.skin = coat.skin;
            BindEdges(m, coat.c, edge, .0036f, line => Mathf.Abs(line.Average(p => p.x)) > .12f || line.Average(p => p.y) > L.neck.y - .1f, line => Mathf.Abs(line.Average(p => p.x)) > .12f);
            // The collar of the padded coat worn under the mail.
            Collar(m, padding, edge, .008f, .038f, .0075f, false, 6f);
            float top = coat.bottom + .012f, hem = L.hip[0].y - .17f;
            Skirt(m, mail, edge, lining, top, hem, .0145f, .034f, 5, 5, 10f, .10f);
            WaistBelt(m, leather, brass, coat.c, coat.bottom + .004f, .034f, true);
            return m;
        }

        // ------------------------------------------------------------------ review

        /// <summary>
        /// One review still of the Warrior body in an outfit (head, chest, legs ids): animator state at a normalized time
        /// (empty state = bind pose), camera yaw around the body (0 = front), framed on a height band.
        /// </summary>
        public static void Shot(string file, string[] outfit, string state, float time, float yaw, float focusY, float halfHeight, int size = 900)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Resources/Emberdelve/PlayerVisuals/Warrior.prefab");
            var preview = new PreviewRenderUtility();
            Texture2D texture = null;
            try
            {
                var model = Object.Instantiate(prefab); preview.AddSingleGO(model);
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var view = model.AddComponent<Emberdelve.Player.EquippedArmorView>();
                view.BindVisualIds(outfit[0], outfit[1], outfit[2], outfit.Length > 3 ? outfit[3] : "graspwrap_gloves", outfit.Length > 4 ? outfit[4] : "footpad_boots", null);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                if (!string.IsNullOrEmpty(state)) { animator.Play(state, 0, time); animator.Update(0); }
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips).position;
                var focus = new Vector3(hips.x, focusY, hips.z);
                var camera = preview.camera;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.16f, .16f, .17f, 1);
                camera.orthographic = true; camera.orthographicSize = halfHeight;
                camera.nearClipPlane = .01f; camera.farClipPlane = 30;
                var direction = Quaternion.Euler(0, yaw, 0) * new Vector3(0f, .12f, 1f);
                camera.transform.position = focus + direction.normalized * 4f;
                camera.transform.LookAt(focus);
                preview.lights[0].intensity = 2.4f; preview.lights[0].color = new Color(1, .93f, .84f);
                preview.lights[0].transform.rotation = camera.transform.rotation * Quaternion.Euler(28, -32, 0);
                preview.lights[1].intensity = 1.1f; preview.lights[1].color = new Color(.75f, .82f, 1);
                preview.lights[1].transform.rotation = camera.transform.rotation * Quaternion.Euler(-10, 150, 0);
                preview.ambientColor = new Color(.34f, .34f, .36f);
                preview.BeginStaticPreview(new Rect(0, 0, size, size));
                preview.Render(true);
                texture = preview.EndStaticPreview();
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, texture.EncodeToPNG());
            }
            finally
            {
                if (texture != null) Object.DestroyImmediate(texture);
                preview.Cleanup();
            }
        }

        public static readonly string[][] ReviewOutfits =
        {
            new[] { "leather_cap", "padded_gambeson", "cloth_trousers" },
            new[] { "kettle_hat", "mail_hauberk", "padded_leggings" },
            new[] { "barbute", "boiled_cuirass", "plate_legs" },
            new[] { "barbute", "mail_hauberk", "plate_legs" },
        };

        /// <summary>
        /// Stills of the armor worn by the Warrior body: four outfits in Idle / Walk / Run / Block from the front, the side and
        /// the back (worn-&lt;outfit&gt;-&lt;state&gt;-&lt;yaw&gt;.png), plus helmet close-ups (head-&lt;id&gt;-&lt;yaw&gt;.png).
        /// </summary>
        public static void Review()
        {
            Directory.CreateDirectory(Evidence);
            var states = new (string name, float time)[] { ("Idle", .3f), ("Walk", .3f), ("Run", .55f), ("Block", .3f) };
            int count = 0;
            for (int o = 0; o < ReviewOutfits.Length; o++)
                foreach (var (name, time) in states)
                    foreach (int yaw in new[] { 20, 110, 200 })
                    { Shot(Evidence + "/worn-" + o + "-" + name + "-" + yaw + ".png", ReviewOutfits[o], name, time, yaw, .92f, 1.0f, 800); count++; }
            foreach (string helmet in new[] { "leather_cap", "kettle_hat", "barbute" })
                foreach (int yaw in new[] { 0, 60, 120, 180 })
                { Shot(Evidence + "/head-" + helmet + "-" + yaw + ".png", new[] { helmet, "padded_gambeson", null }, "Idle", .3f, yaw, 1.66f, .24f, 700); count++; }
            Debug.Log("[AuthoredArmor] review stills: " + count);
        }
    }
}
#endif
