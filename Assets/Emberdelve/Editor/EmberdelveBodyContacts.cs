#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Where a posed human body's own meshes pass through each other: a held weapon or shield through the body, the head or
    /// the other arm, the forearms and hands through each other or the trunk, the legs through each other
    /// (.agents/skills/dakadaka-animation-contacts, Docs/AI-Pipeline/ASSET_STANDARDS.md: checked on the mesh surface, not on
    /// sparse vertices). Every renderer of the body is baked as it stands; each triangle belongs to the body part of the bone
    /// that weighs most on it (a rigid mesh to the bone it hangs from); held items are the meshes hanging below a hand that are
    /// not the hand. A pair of parts passes through each other where a triangle edge of one crosses a triangle of the other;
    /// the depth is how far the deepest crossing vertex inside the other part lies from its surface (a crossing with no vertex
    /// inside, a thin edge grazing, reads 0).
    /// Parts that meet at a joint (upper arm and forearm, trunk and upper arm, trunk and thigh...) are not paired.
    /// </summary>
    public sealed class EmberdelveBodyContacts
    {
        public enum Part { None, Head, Trunk, UpperArmR, UpperArmL, ForearmR, ForearmL, HandR, HandL, ThighR, ThighL, ShinR, ShinL, FootR, FootL, HeldR, HeldL }

        public struct Hit { public Part A, B; public int Crossings; public float Depth; }

        /// <summary>The pairs that must not pass through each other.</summary>
        public static readonly (Part A, Part B)[] Pairs = BuildPairs();

        private static (Part, Part)[] BuildPairs()
        {
            var list = new List<(Part, Part)>();
            Part[] body = { Part.Head, Part.Trunk, Part.ThighR, Part.ThighL, Part.ShinR, Part.ShinL, Part.FootR, Part.FootL };
            foreach (Part p in body) { list.Add((Part.HeldR, p)); list.Add((Part.HeldL, p)); }
            list.Add((Part.HeldR, Part.UpperArmL)); list.Add((Part.HeldR, Part.ForearmL)); list.Add((Part.HeldR, Part.HandL));
            list.Add((Part.HeldL, Part.UpperArmR)); list.Add((Part.HeldL, Part.ForearmR)); list.Add((Part.HeldL, Part.HandR));
            list.Add((Part.HeldR, Part.UpperArmR)); list.Add((Part.HeldR, Part.ForearmR));   // own arm: the hilt in the fist is left out
            list.Add((Part.HeldL, Part.UpperArmL)); list.Add((Part.HeldL, Part.ForearmL));
            list.Add((Part.HeldR, Part.HeldL));
            list.Add((Part.ForearmR, Part.ForearmL)); list.Add((Part.ForearmR, Part.HandL)); list.Add((Part.HandR, Part.ForearmL)); list.Add((Part.HandR, Part.HandL));
            list.Add((Part.UpperArmR, Part.ForearmL)); list.Add((Part.UpperArmR, Part.HandL)); list.Add((Part.UpperArmL, Part.ForearmR)); list.Add((Part.UpperArmL, Part.HandR));
            foreach (Part arm in new[] { Part.ForearmR, Part.ForearmL, Part.HandR, Part.HandL })
            { list.Add((arm, Part.Trunk)); list.Add((arm, Part.Head)); list.Add((arm, Part.ThighR)); list.Add((arm, Part.ThighL)); }
            list.Add((Part.UpperArmR, Part.Head)); list.Add((Part.UpperArmL, Part.Head));
            list.Add((Part.ThighR, Part.ThighL)); list.Add((Part.ShinR, Part.ShinL)); list.Add((Part.FootR, Part.FootL));
            list.Add((Part.ShinR, Part.ThighL)); list.Add((Part.ShinL, Part.ThighR)); list.Add((Part.FootR, Part.ShinL)); list.Add((Part.FootL, Part.ShinR));
            return list.ToArray();
        }

        /// <summary>Held weapon and shield names (a bone or object below a hand that is not a finger).</summary>
        private static readonly Regex HeldName = new Regex("weapon|sword|blade|shield|buckler|bow|axe|mace|club|staff|spear|dagger|torch|held|remotemainhand|remoteoffhand|prop|socket|grip|hilt|crossbow|hammer|flail|lantern", RegexOptions.IgnoreCase);

        private sealed class Source
        {
            public Renderer Renderer; public Mesh Baked; public int[] Triangles; public Part[] TrianglePart; public bool Skinned;
            public Mesh Shared;
            public Surface[] TriangleSurface;
            public readonly List<Surface> Surfaces = new List<Surface>();
        }

        // A connected patch of one renderer within one body part. Independent layers must each supply their own
        // crossing, nearest normal and ray votes. The indices reference the current frame's part-wide triangle list.
        private sealed class Surface
        {
            public readonly List<int> Triangles = new List<int>();
        }

        private readonly List<Source> _sources = new List<Source>();
        private readonly Dictionary<Transform, Part> _boneParts = new Dictionary<Transform, Part>();
        private readonly Transform _handR, _handL;
        private readonly List<Vector3>[] _points = new List<Vector3>[17];
        private readonly List<int>[] _tris = new List<int>[17];
        private readonly List<Surface>[] _triangleSurfaces = new List<Surface>[17];
        private readonly List<Vector3> _scratch = new List<Vector3>();

        public string Coverage { get; private set; }

        public EmberdelveBodyContacts(Animator animator, Transform root)
        {
            for (int i = 0; i < _points.Length; i++)
            {
                _points[i] = new List<Vector3>(); _tris[i] = new List<int>(); _triangleSurfaces[i] = new List<Surface>();
            }
            void Map(HumanBodyBones b, Part p) { Transform t = animator.GetBoneTransform(b); if (t != null) _boneParts[t] = p; }
            Map(HumanBodyBones.Head, Part.Head); Map(HumanBodyBones.Neck, Part.Head); Map(HumanBodyBones.Jaw, Part.Head);
            Map(HumanBodyBones.LeftEye, Part.Head); Map(HumanBodyBones.RightEye, Part.Head);
            Map(HumanBodyBones.Hips, Part.Trunk); Map(HumanBodyBones.Spine, Part.Trunk); Map(HumanBodyBones.Chest, Part.Trunk); Map(HumanBodyBones.UpperChest, Part.Trunk);
            Map(HumanBodyBones.RightShoulder, Part.Trunk); Map(HumanBodyBones.LeftShoulder, Part.Trunk);
            Map(HumanBodyBones.RightUpperArm, Part.UpperArmR); Map(HumanBodyBones.LeftUpperArm, Part.UpperArmL);
            Map(HumanBodyBones.RightLowerArm, Part.ForearmR); Map(HumanBodyBones.LeftLowerArm, Part.ForearmL);
            Map(HumanBodyBones.RightHand, Part.HandR); Map(HumanBodyBones.LeftHand, Part.HandL);
            for (int b = (int)HumanBodyBones.LeftThumbProximal; b <= (int)HumanBodyBones.LeftLittleDistal; b++) Map((HumanBodyBones)b, Part.HandL);
            for (int b = (int)HumanBodyBones.RightThumbProximal; b <= (int)HumanBodyBones.RightLittleDistal; b++) Map((HumanBodyBones)b, Part.HandR);
            Map(HumanBodyBones.RightUpperLeg, Part.ThighR); Map(HumanBodyBones.LeftUpperLeg, Part.ThighL);
            Map(HumanBodyBones.RightLowerLeg, Part.ShinR); Map(HumanBodyBones.LeftLowerLeg, Part.ShinL);
            Map(HumanBodyBones.RightFoot, Part.FootR); Map(HumanBodyBones.LeftFoot, Part.FootL);
            Map(HumanBodyBones.RightToes, Part.FootR); Map(HumanBodyBones.LeftToes, Part.FootL);
            _handR = animator.GetBoneTransform(HumanBodyBones.RightHand); _handL = animator.GetBoneTransform(HumanBodyBones.LeftHand);

            int skinned = 0, rigid = 0, skipped = 0, badWeights = 0;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) { skipped++; continue; }
                if (!IsLodZero(renderer)) { skipped++; continue; }
                if (renderer is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    Mesh mesh = smr.sharedMesh;
                    var weights = mesh.boneWeights;
                    Transform[] bones = smr.bones;
                    if (weights == null || weights.Length != mesh.vertexCount || bones == null || bones.Length == 0)
                    {
                        Part whole = PartOf(smr.rootBone != null ? smr.rootBone : smr.transform);
                        if (whole == Part.None) { skipped++; continue; }
                        _sources.Add(Rigid(renderer, mesh, whole, true)); skinned++; continue;
                    }
                    var boneParts = new Part[bones.Length];
                    for (int i = 0; i < bones.Length; i++) boneParts[i] = bones[i] != null ? PartOf(bones[i]) : Part.None;
                    int[] triangles = mesh.triangles;
                    int past = -1, pastVertex = -1;
                    for (int v = 0; v < weights.Length && past < 0; v++)
                    {
                        int d = Dominant(weights[v]);
                        if (d < 0 || d >= bones.Length) { past = d; pastVertex = v; }
                    }
                    if (past >= 0 || pastVertex >= 0)
                    {
                        // A mesh whose weights name a bone the renderer does not list cannot be split into parts; it is left out, loudly
                        // (an error when it is shown; a warning for a switched-off one, such as the rig's own body inside a built visual).
                        string what = "[BodyContacts] " + Path(renderer.transform, root) + " (mesh '" + mesh.name + "', " + mesh.vertexCount + " vertices, " +
                                      mesh.bindposes.Length + " bind poses): vertex " + pastVertex + " weighs most on bone " + past + ", the renderer lists " + bones.Length + " bones; not checked.";
                        if (renderer.gameObject.activeInHierarchy) { Debug.LogError(what); badWeights++; }
                        else Debug.LogWarning(what);
                        skipped++; continue;
                    }
                    var parts = new Part[triangles.Length / 3];
                    for (int t = 0; t < parts.Length; t++)
                    {
                        Part a = boneParts[Dominant(weights[triangles[3 * t]])], b = boneParts[Dominant(weights[triangles[3 * t + 1]])], c = boneParts[Dominant(weights[triangles[3 * t + 2]])];
                        parts[t] = a == b || a == c ? a : b == c ? b : a;
                    }
                    _sources.Add(new Source { Renderer = renderer, Shared = mesh, Baked = new Mesh(), Triangles = triangles, TrianglePart = parts, Skinned = true });
                    skinned++;
                }
                else if (renderer is MeshRenderer)
                {
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) { skipped++; continue; }
                    Part part = PartOf(renderer.transform);
                    if (part == Part.None) { skipped++; continue; }
                    _sources.Add(Rigid(renderer, filter.sharedMesh, part, false)); rigid++;
                }
                else skipped++;
            }
            foreach (Source source in _sources) BindSurfaces(source);
            Coverage = skinned + " skinned, " + rigid + " rigid meshes, " + skipped + " renderers not checked" +
                       (badWeights > 0 ? " (" + badWeights + " with weights past their bones, see the log)" : "");
        }

        private static string Path(Transform t, Transform root)
        {
            string path = t.name;
            for (Transform x = t.parent; x != null && x != root; x = x.parent) path = x.name + "/" + path;
            return path;
        }

        private static bool IsLodZero(Renderer renderer)
        {
            LODGroup group = renderer.GetComponentInParent<LODGroup>();
            if (group == null) return true;
            LOD[] lods = group.GetLODs();
            for (int i = 1; i < lods.Length; i++) foreach (Renderer r in lods[i].renderers) if (r == renderer) return false;
            return true;
        }

        private static Source Rigid(Renderer renderer, Mesh mesh, Part part, bool skinned)
        {
            int[] triangles = mesh.triangles;
            var parts = new Part[triangles.Length / 3];
            for (int i = 0; i < parts.Length; i++) parts[i] = part;
            return new Source { Renderer = renderer, Shared = mesh, Baked = skinned ? new Mesh() : null, Triangles = triangles, TrianglePart = parts, Skinned = skinned };
        }

        private static void BindSurfaces(Source source)
        {
            int count = source.TrianglePart.Length;
            source.TriangleSurface = new Surface[count];
            var parent = new int[count];
            for (int i = 0; i < count; i++) parent[i] = i;
            int Root(int i)
            {
                while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
                return i;
            }

            // A UV/normal seam can duplicate the vertices of a physical edge. Match its exact rest positions,
            // leaving mere point contacts, different renderers and different body parts disconnected.
            Vector3[] vertices = source.Shared.vertices;
            var coincident = new Dictionary<Vector3, int>();
            var welded = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                if (!coincident.TryGetValue(vertices[i], out int id)) coincident.Add(vertices[i], id = i);
                welded[i] = id;
            }
            var incident = new Dictionary<(Part Part, int A, int B), int>();
            for (int i = 0; i < count; i++)
            {
                Part part = source.TrianglePart[i];
                if (part == Part.None) continue;
                for (int edge = 0; edge < 3; edge++)
                {
                    int a = welded[source.Triangles[3 * i + edge]], b = welded[source.Triangles[3 * i + (edge + 1) % 3]];
                    if (a == b) continue;
                    var key = (part, Mathf.Min(a, b), Mathf.Max(a, b));
                    if (incident.TryGetValue(key, out int other)) parent[Root(i)] = Root(other);
                    else incident.Add(key, i);
                }
            }
            var groups = new Dictionary<int, Surface>();
            for (int i = 0; i < count; i++)
            {
                if (source.TrianglePart[i] == Part.None) continue;
                int root = Root(i);
                if (!groups.TryGetValue(root, out Surface surface))
                {
                    groups.Add(root, surface = new Surface());
                    source.Surfaces.Add(surface);
                }
                source.TriangleSurface[i] = surface;
            }
        }

        private static int Dominant(BoneWeight w)
        {
            int best = w.boneIndex0; float weight = w.weight0;
            if (w.weight1 > weight) { best = w.boneIndex1; weight = w.weight1; }
            if (w.weight2 > weight) { best = w.boneIndex2; weight = w.weight2; }
            if (w.weight3 > weight) best = w.boneIndex3;
            return best;
        }

        // The body part a bone or object belongs to: its nearest mapped ancestor; below a hand, anything that is not a finger
        // and is named like a held item is the item.
        private Part PartOf(Transform t)
        {
            bool held = false;
            for (Transform x = t; x != null; x = x.parent)
            {
                if (_boneParts.TryGetValue(x, out Part part))
                {
                    if (held && (part == Part.HandR || part == Part.HandL)) return part == Part.HandR ? Part.HeldR : Part.HeldL;
                    return part;
                }
                if (HeldName.IsMatch(x.name)) held = true;
            }
            if (held) return t.name.ToLowerInvariant().Contains("off") || t.name.ToLowerInvariant().Contains("shield") ? Part.HeldL : Part.HeldR;
            return Part.None;
        }

        /// <summary>Bakes every mesh as the body stands now.</summary>
        public void Sample()
        {
            for (int i = 0; i < _points.Length; i++) { _points[i].Clear(); _tris[i].Clear(); _triangleSurfaces[i].Clear(); _grid[i] = null; }
            foreach (Source s in _sources)
            {
                foreach (Surface surface in s.Surfaces) surface.Triangles.Clear();
                if (s.Renderer == null || !s.Renderer.enabled || !s.Renderer.gameObject.activeInHierarchy) continue;
                Matrix4x4 m;
                if (s.Skinned)
                {
                    ((SkinnedMeshRenderer)s.Renderer).BakeMesh(s.Baked, true);
                    s.Baked.GetVertices(_scratch);
                    m = Matrix4x4.TRS(s.Renderer.transform.position, s.Renderer.transform.rotation, Vector3.one);
                }
                else
                {
                    s.Shared.GetVertices(_scratch);
                    m = s.Renderer.transform.localToWorldMatrix;
                }
                var remap = new Dictionary<int, int>[17];
                for (int t = 0; t < s.TrianglePart.Length; t++)
                {
                    int p = (int)s.TrianglePart[t];
                    if (p == 0) continue;
                    Surface surface = s.TriangleSurface[t];
                    surface.Triangles.Add(_tris[p].Count);
                    _triangleSurfaces[p].Add(surface);
                    if (remap[p] == null) remap[p] = new Dictionary<int, int>();
                    for (int k = 0; k < 3; k++)
                    {
                        int v = s.Triangles[3 * t + k];
                        if (!remap[p].TryGetValue(v, out int index))
                        {
                            index = _points[p].Count; remap[p][v] = index;
                            _points[p].Add(m.MultiplyPoint3x4(_scratch[v]));
                        }
                        _tris[p].Add(index);
                    }
                }
            }
        }

        /// <summary>
        /// The pairs passing through each other in the last <see cref="Sample"/>. <paramref name="hiltRadius"/>: a held item's
        /// triangles this close to its own wrist are its hilt in the fist and are not checked against that arm.
        /// </summary>
        public List<Hit> Test(float hiltRadius = .15f)
        {
            var hits = new List<Hit>();
            foreach (var (a, b) in Pairs)
            {
                List<Vector3> pa = _points[(int)a], pb = _points[(int)b];
                List<int> ta = _tris[(int)a], tb = _tris[(int)b];
                if (ta.Count == 0 || tb.Count == 0) continue;
                Transform ownHand = null;
                if (a == Part.HeldR && (b == Part.UpperArmR || b == Part.ForearmR)) ownHand = _handR;
                if (a == Part.HeldL && (b == Part.UpperArmL || b == Part.ForearmL)) ownHand = _handL;
                if (a == Part.HeldR && b == Part.HeldL) ownHand = null;
                Bounds ba = BoundsOf(pa), bb = BoundsOf(pb);
                if (!ba.Intersects(bb)) continue;
                int crossings = 0; float depth = 0f;
                var crossingA = new Dictionary<Surface, HashSet<int>>(); var crossingB = new Dictionary<Surface, HashSet<int>>();
                for (int i = 0; i < ta.Count; i += 3)
                {
                    Vector3 a0 = pa[ta[i]], a1 = pa[ta[i + 1]], a2 = pa[ta[i + 2]];
                    if (ownHand != null && ((a0 + a1 + a2) / 3f - ownHand.position).sqrMagnitude < hiltRadius * hiltRadius) continue;
                    Bounds tri = TriBounds(a0, a1, a2);
                    if (!tri.Intersects(bb)) continue;
                    Candidates((int)b, tri.min, tri.max, tb.Count / 3, _candidates);
                    foreach (int j in _candidates)
                    {
                        Vector3 b0 = pb[tb[j]], b1 = pb[tb[j + 1]], b2 = pb[tb[j + 2]];
                        if (!tri.Intersects(TriBounds(b0, b1, b2))) continue;
                        if (!TrianglesCross(a0, a1, a2, b0, b1, b2)) continue;
                        crossings++;
                        RecordCrossing(crossingA, _triangleSurfaces[(int)b][j / 3], i);
                        RecordCrossing(crossingB, _triangleSurfaces[(int)a][i / 3], j);
                    }
                }
                if (crossings == 0) continue;
                depth = Mathf.Max(DepthBehind(pa, ta, crossingA, pb, tb, (int)b), DepthBehind(pb, tb, crossingB, pa, ta, (int)a));
                hits.Add(new Hit { A = a, B = b, Crossings = crossings, Depth = depth });
            }
            return hits;
        }

        private static void RecordCrossing(Dictionary<Surface, HashSet<int>> crossings, Surface target, int triangle)
        {
            if (!crossings.TryGetValue(target, out HashSet<int> triangles)) crossings.Add(target, triangles = new HashSet<int>());
            triangles.Add(triangle);
        }

        // The deepest vertex of the crossing triangles of one part that lies inside the other part: its depth is the distance to
        // the other part's nearest surface. The nearest surface is looked for in the grid cells within NearReach of the vertex
        // first; a vertex with nothing that near (a deep crossing of a large triangle) is measured against every triangle of the
        // other part. "Behind the nearest surface" alone misjudged a vertex far from the other part (7 Dec 2026: the far end of a
        // long blade face read 50 cm inside the head, its nearest point on the head part's open neck rim), so a vertex behind the
        // surface counts only inside the crossed layer's bounds and when most of three rays cross that same layer an odd number
        // of times. Deepest first; the first one inside gives the depth.
        private float DepthBehind(List<Vector3> points, List<int> tris, Dictionary<Surface, HashSet<int>> crossings, List<Vector3> otherPoints, List<int> otherTris, int otherPart)
        {
            _behind.Clear();
            var near = new Vector3(NearReach, NearReach, NearReach);
            List<Surface> surfaces = _triangleSurfaces[otherPart];
            foreach (var (surface, crossing) in crossings)
            {
                var bounds = new Bounds(otherPoints[otherTris[surface.Triangles[0]]], Vector3.zero);
                foreach (int j in surface.Triangles)
                    for (int k = 0; k < 3; k++) bounds.Encapsulate(otherPoints[otherTris[j + k]]);
                _depthVertices.Clear();
                foreach (int i in crossing)
                for (int k = 0; k < 3; k++)
                {
                    int vertex = tris[i + k];
                    Vector3 v = points[vertex];
                    if (!_depthVertices.Add(vertex) || !bounds.Contains(v)) continue;
                    float best = float.MaxValue; Vector3 normal = Vector3.zero, closest = v;
                    Candidates(otherPart, v - near, v + near, otherTris.Count / 3, _nearby);
                    Nearest(v, _nearby, otherPoints, otherTris, surfaces, surface, ref best, ref closest, ref normal);
                    if (best > NearReach * NearReach)
                    {
                        best = float.MaxValue;
                        Nearest(v, surface.Triangles, otherPoints, otherTris, surfaces, surface, ref best, ref closest, ref normal);
                    }
                    if (best < float.MaxValue && Vector3.Dot(v - closest, normal) < 0f) _behind.Add((Mathf.Sqrt(best), v, surface));
                }
            }
            if (_behind.Count == 0) return 0f;
            _behind.Sort((x, y) => y.Depth.CompareTo(x.Depth));
            int tried = 0;
            foreach (var (depth, v, surface) in _behind)
            {
                if (InsidePart(v, otherPoints, otherTris, surface.Triangles)) return depth;
                if (++tried >= MaxInsideTests) break;
            }
            return 0f;
        }

        private readonly List<(float Depth, Vector3 Point, Surface Surface)> _behind = new List<(float, Vector3, Surface)>();
        private readonly HashSet<int> _depthVertices = new HashSet<int>();
        /// <summary>Vertices behind the surface tried with rays, deepest first, before the pair is called a graze (depth 0).</summary>
        private const int MaxInsideTests = 48;
        // Three directions off the axes (a ray along an axis can run through the shared edges of a box-like low-poly mesh).
        private static readonly Vector3[] InsideRays = { new Vector3(.91f, .31f, .27f).normalized, new Vector3(-.29f, .33f, .90f).normalized, new Vector3(-.31f, -.91f, -.27f).normalized };

        /// <summary>
        /// Whether the point is inside the part: at least two of three rays from it cross the part's triangles an odd number of times.
        /// A part's mesh is open where it meets the next part (the head at the neck, the trunk at the neck, arms and legs); one ray
        /// may leave through such an opening, the vote keeps the answer.
        /// </summary>
        private static bool InsidePart(Vector3 v, List<Vector3> points, List<int> tris, List<int> surface)
        {
            int odd = 0;
            for (int r = 0; r < InsideRays.Length; r++)
            {
                Vector3 dir = InsideRays[r];
                int crossings = 0;
                foreach (int j in surface)
                    if (RayCrosses(v, dir, points[tris[j]], points[tris[j + 1]], points[tris[j + 2]])) crossings++;
                if ((crossings & 1) == 1 && ++odd >= 2) return true;
                if (odd + (InsideRays.Length - 1 - r) < 2) return false;
            }
            return false;
        }

        // Möller-Trumbore, both faces: does the ray from `o` along `d` cross the triangle ahead of `o`?
        private static bool RayCrosses(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (det > -1e-12f && det < 1e-12f) return false;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float w = Vector3.Dot(d, q) * inv;
            if (w < 0f || u + w > 1f) return false;
            return Vector3.Dot(e2, q) * inv > 0f;
        }

        private static void Nearest(Vector3 v, List<int> candidates, List<Vector3> otherPoints, List<int> otherTris,
            List<Surface> surfaces, Surface target, ref float best, ref Vector3 closest, ref Vector3 normal)
        {
            foreach (int j in candidates)
            {
                if (surfaces[j / 3] != target) continue;
                Vector3 b0 = otherPoints[otherTris[j]], b1 = otherPoints[otherTris[j + 1]], b2 = otherPoints[otherTris[j + 2]];
                Vector3 c = ClosestOnTriangle(v, b0, b1, b2);
                float d = (c - v).sqrMagnitude;
                if (d < best) { best = d; closest = c; normal = Vector3.Cross(b1 - b0, b2 - b0); }
            }
        }

        // ---- A uniform grid of each part's triangles, built on first use after each Sample (the tests were all pairs before:
        // hours for a clip library). Cell 4 cm: a triangle sits in the cells its bounds overlap.
        private const float Cell = .04f, NearReach = .12f;
        private readonly Dictionary<long, List<int>>[] _grid = new Dictionary<long, List<int>>[17];
        // Triangles whose bounds span more than MaxCells cells (a long blade face, a vertex flung far by a broken pose) are kept
        // out of the cells and always offered; a query box that large takes every triangle. Walking such boxes cell by cell
        // took minutes a frame.
        private const long MaxCells = 512;
        private readonly List<int>[] _big = new List<int>[17];
        private readonly List<int> _candidates = new List<int>(), _nearby = new List<int>();
        private int[] _mark = new int[0];
        private int _markId;

        private static int CellOf(float v) => Mathf.FloorToInt(v / Cell);
        /// <summary>Cells a box spans; long.MaxValue for a box that is not finite.</summary>
        private static long CellCount(Vector3 min, Vector3 max)
        {
            if (!(Finite(min) && Finite(max))) return long.MaxValue;
            double nx = System.Math.Floor(max.x / Cell) - System.Math.Floor(min.x / Cell) + 1, ny = System.Math.Floor(max.y / Cell) - System.Math.Floor(min.y / Cell) + 1,
                   nz = System.Math.Floor(max.z / Cell) - System.Math.Floor(min.z / Cell) + 1;
            double n = nx * ny * nz;
            return n > long.MaxValue / 2 ? long.MaxValue : (long)n;
        }

        private static bool Finite(Vector3 v) => !(float.IsNaN(v.x) || float.IsInfinity(v.x) || float.IsNaN(v.y) || float.IsInfinity(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.z));

        private static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);

        private Dictionary<long, List<int>> Grid(int part)
        {
            if (_grid[part] != null) return _grid[part];
            var grid = new Dictionary<long, List<int>>();
            var big = _big[part] ?? (_big[part] = new List<int>());
            big.Clear();
            List<Vector3> p = _points[part]; List<int> t = _tris[part];
            for (int j = 0; j < t.Count; j += 3)
            {
                Vector3 a = p[t[j]], b = p[t[j + 1]], c = p[t[j + 2]];
                Vector3 min = Vector3.Min(a, Vector3.Min(b, c)), max = Vector3.Max(a, Vector3.Max(b, c));
                if (CellCount(min, max) > MaxCells) { big.Add(j); continue; }
                for (int x = CellOf(min.x); x <= CellOf(max.x); x++)
                    for (int y = CellOf(min.y); y <= CellOf(max.y); y++)
                        for (int z = CellOf(min.z); z <= CellOf(max.z); z++)
                        {
                            long key = Key(x, y, z);
                            if (!grid.TryGetValue(key, out List<int> list)) grid[key] = list = new List<int>(4);
                            list.Add(j);
                        }
            }
            return _grid[part] = grid;
        }

        // The triangles (first index) of a grid whose cells overlap the box, each once.
        private void Candidates(int part, Vector3 min, Vector3 max, int triangleCount, List<int> into)
        {
            into.Clear();
            if (CellCount(min, max) > MaxCells)
            {
                for (int t = 0; t < triangleCount; t++) into.Add(3 * t);
                return;
            }
            Dictionary<long, List<int>> grid = Grid(part);
            if (_mark.Length < triangleCount) _mark = new int[Mathf.Max(triangleCount, _mark.Length * 2)];
            _markId++;
            foreach (int j in _big[part])
            {
                _mark[j / 3] = _markId;
                into.Add(j);
            }
            for (int x = CellOf(min.x); x <= CellOf(max.x); x++)
                for (int y = CellOf(min.y); y <= CellOf(max.y); y++)
                    for (int z = CellOf(min.z); z <= CellOf(max.z); z++)
                    {
                        if (!grid.TryGetValue(Key(x, y, z), out List<int> list)) continue;
                        foreach (int j in list)
                        {
                            if (_mark[j / 3] == _markId) continue;
                            _mark[j / 3] = _markId;
                            into.Add(j);
                        }
                    }
        }

        private static Bounds BoundsOf(List<Vector3> points)
        {
            var b = new Bounds(points[0], Vector3.zero);
            for (int i = 1; i < points.Count; i++) b.Encapsulate(points[i]);
            return b;
        }

        private static Bounds TriBounds(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 min = Vector3.Min(a, Vector3.Min(b, c)), max = Vector3.Max(a, Vector3.Max(b, c));
            var bounds = new Bounds(); bounds.SetMinMax(min, max); return bounds;
        }

        /// <summary>The interiors cross along a segment. Adjacent faces of a skinned shoulder can share a folded edge.</summary>
        public static bool TrianglesCross(Vector3 a0, Vector3 a1, Vector3 a2, Vector3 b0, Vector3 b1, Vector3 b2)
        {
            Vector3 na = Vector3.Cross(a1 - a0, a2 - a0), nb = Vector3.Cross(b1 - b0, b2 - b0);
            Vector3 da = new Vector3(Vector3.Dot(nb, a0 - b0), Vector3.Dot(nb, a1 - b0), Vector3.Dot(nb, a2 - b0));
            Vector3 db = new Vector3(Vector3.Dot(na, b0 - a0), Vector3.Dot(na, b1 - a0), Vector3.Dot(na, b2 - a0));
            if (!Straddles(da, nb) || !Straddles(db, na)) return false;

            // Both polygons cut the other's plane. Their intervals on the planes' common line must overlap.
            Vector3 line = Vector3.Cross(na, nb);
            int axis = Mathf.Abs(line.x) > Mathf.Abs(line.y) ? 0 : 1;
            if (Mathf.Abs(line.z) > Mathf.Abs(line[axis])) axis = 2;
            float origin = a0[axis];
            Vector2 a = Section(da, new Vector3(0f, a1[axis] - origin, a2[axis] - origin));
            Vector2 b = Section(db, new Vector3(b0[axis] - origin, b1[axis] - origin, b2[axis] - origin));
            return Mathf.Min(a.y, b.y) - Mathf.Max(a.x, b.x) > PlaneEpsilon;
        }

        private const float PlaneEpsilon = .000001f; // metres; rejects round-off at a shared edge

        private static bool Straddles(Vector3 distance, Vector3 normal)
        {
            float epsilon = PlaneEpsilon * normal.magnitude;
            return Mathf.Min(distance.x, Mathf.Min(distance.y, distance.z)) < -epsilon &&
                   Mathf.Max(distance.x, Mathf.Max(distance.y, distance.z)) > epsilon;
        }

        private static Vector2 Section(Vector3 distance, Vector3 position)
        {
            // The lone vertex on one side of the plane has two edges reaching the other side.
            int lone = (distance.x > 0f) == (distance.y > 0f) ? 2 : (distance.x > 0f) == (distance.z > 0f) ? 1 : 0;
            int j = (lone + 1) % 3, k = (lone + 2) % 3;
            float d = distance[lone], p = position[lone];
            float start = p + (position[j] - p) * (d / (d - distance[j]));
            float end = p + (position[k] - p) * (d / (d - distance[k]));
            return new Vector2(Mathf.Min(start, end), Mathf.Max(start, end));
        }

        private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float denom = 1f / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }

        public void Dispose()
        {
            foreach (Source s in _sources) if (s.Baked != null) Object.DestroyImmediate(s.Baked);
            _sources.Clear();
        }
    }
}
#endif
