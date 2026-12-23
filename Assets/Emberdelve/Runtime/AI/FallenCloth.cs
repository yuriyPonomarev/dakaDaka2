using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.AI
{
    // A single support surface for all the garments of one body. The gameplay
    // colliders are smaller than the rendered bones and omit armour overhangs.
    internal sealed class ClothSupport
    {
        const int Width = 128;
        const float Cell = .03f;
        readonly float[] height = new float[Width * Width];
        readonly float[] padded = new float[Width * Width];
        readonly float[] row = new float[Width * Width];
        readonly Vector3 origin;
        readonly List<(Transform body, Rigidbody motion, Vector3[] samples)> pieces = new();
        readonly List<(Transform bone, float half, float radius)> limbs = new();
        readonly List<(Vector3 start, Vector3 axis, float inverse, float radius)> capsules = new();
        public bool Separated { get; private set; }

        public ClothSupport(Vector3 feet, GameObject puppet)
        {
            origin = feet - new Vector3(Width / 2, 0, Width / 2) * Cell;
            if (puppet)
                foreach (var cap in puppet.GetComponentsInChildren<CapsuleCollider>())
                    limbs.Add((cap.transform, Mathf.Max(0, cap.height * .5f - cap.radius), cap.radius));
        }

        public void Add(Transform body, List<Vector3> vertices, List<List<int>> faces)
        {
            // Retain surface samples, including the interiors of large metal plates.
            // Weld shading seams and thin out dense anatomical meshes only once.
            var occupied = new HashSet<Vector3Int>();
            var samples = new List<Vector3>();
            void Sample(Vector3 p)
            {
                if (occupied.Add(Vector3Int.RoundToInt(p / .014f))) samples.Add(p);
            }
            foreach (var indices in faces)
            for (int i = 0; i < indices.Count; i += 3)
            {
                var a = vertices[indices[i]];
                var b = vertices[indices[i+1]] - a;
                var c = vertices[indices[i+2]] - a;
                // Some skins hide accessories by collapsing them to a point
                // well away from the visible fragment. They carry no cloth.
                if (Vector3.Cross(b, c).sqrMagnitude < 1e-14f) continue;
                Sample(a);
                Sample(vertices[indices[i+1]]);
                Sample(vertices[indices[i+2]]);
                float size = Mathf.Max((b - c).sqrMagnitude, Mathf.Max(b.sqrMagnitude, c.sqrMagnitude));
                if (size < Cell * Cell) continue;
                int n = Mathf.CeilToInt(Mathf.Sqrt(size) / Cell);
                for (int u = 0; u <= n; u++)
                for (int v = 0; v <= n - u; v++)
                    Sample(a + (b * u + c * v) / n);
            }
            pieces.Add((body, body.GetComponent<Rigidbody>(), samples.ToArray()));
        }

        public bool AtRest { get; private set; }

        public void Refresh()
        {
            capsules.Clear();
            if (pieces.Count == 0)
            {
                foreach (var limb in limbs)
                {
                    if (!limb.bone) continue;
                    Vector3 d = limb.bone.up * limb.half;
                    capsules.Add((limb.bone.position - d, d * 2, 1f / Mathf.Max(.000001f, 4 * d.sqrMagnitude), limb.radius));
                }
                return;
            }
            if (AtRest)
            {
                foreach (var piece in pieces)
                    if (piece.motion && !piece.motion.IsSleeping()) { AtRest = false; break; }
                if (AtRest) return;
            }
            Separated = true;
            AtRest = true;
            limbs.Clear();
            System.Array.Fill(height, float.NegativeInfinity);
            foreach (var piece in pieces)
            {
                if (!piece.body) continue;
                if (piece.motion && !piece.motion.IsSleeping()) AtRest = false;
                var transform = piece.body.localToWorldMatrix;
                foreach (var sample in piece.samples)
                {
                    var p = transform.MultiplyPoint3x4(sample) - origin;
                    int x = Mathf.FloorToInt(p.x / Cell), z = Mathf.FloorToInt(p.z / Cell);
                    if ((uint)x >= Width || (uint)z >= Width) continue;
                    int index = z * Width + x;
                    if (p.y > height[index]) height[index] = p.y;
                }
            }

            // Bridge a small gap between ribs. Limit the footprint in BOTH
            // directions so an upright bow cannot lift the entire cloak.
            const float slope = Cell * .9f;
            for (int i = 0; i < height.Length; i++)
            {
                int column = i % Width;
                float h = height[i];
                if (column > 0) h = Mathf.Max(h, height[i - 1] - slope);
                if (column < Width - 1) h = Mathf.Max(h, height[i + 1] - slope);
                row[i] = h;
            }
            for (int i = 0; i < height.Length; i++)
            {
                float h = row[i];
                if (i >= Width) h = Mathf.Max(h, row[i - Width] - slope);
                if (i < height.Length - Width) h = Mathf.Max(h, row[i + Width] - slope);
                padded[i] = h;
            }
        }

        public float Top(Vector3 p, bool particle)
        {
            float x = (p.x - origin.x) / Cell - .5f, z = (p.z - origin.z) / Cell - .5f;
            int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
            if ((uint)ix >= Width - 1 || (uint)iz >= Width - 1) return float.NegativeInfinity;
            int i = iz * Width + ix;
            // The coarse particles bridge gaps. A fine render vertex follows
            // the actual surface only, or an adjacent rib one stair up can
            // pull a single corner of the hem all the way back up the riser.
            var grid = particle ? padded : height;
            float a = Mathf.Max(grid[i], grid[i+1]);
            float b = Mathf.Max(grid[i+Width], grid[i+Width+1]);
            return origin.y + Mathf.Max(a, b) + .019f;
        }

        public void Wrap(ref Vector3 p)
        {
            foreach (var cap in capsules)
            {
                Vector3 v = p - cap.start;
                v -= cap.axis * Mathf.Clamp01(Vector3.Dot(v, cap.axis) * cap.inverse);
                float r = cap.radius + .012f;
                if (v.sqrMagnitude >= r * r) continue;
                float length = v.magnitude;
                if (length > .00001f) p += v * (Mathf.Min(.018f, r - length) / length);
            }
        }
    }

    // One garment. Follow the collar or belt until impact, then let it drop.
    // Each live particle carries a patch of the original mesh.
    internal sealed class FallenCloth
    {
        const float Step = 1f / 60f;
        const float Clearance = .018f;
        readonly Mesh mesh;
        readonly PhysicsScene world;
        readonly int terrain;
        readonly Vector3[] points, previous, before, vertices, local;
        readonly float[] attachment, support;
        readonly List<Plane> walls;
        readonly List<Bounds> steps;
        Transform anchor;
        Matrix4x4 lastAnchor;
        readonly Binding[] bindings;
        readonly List<(int a, int b, float length, float stiffness)> links = new();
        readonly List<(int a, int mid, int b, float weight, float limit)> bends = new();
        float pending, elapsed, bearingTime;
        int still;


        struct Binding
        {
            public int a, b, c;
            public Vector3 weights, detail;
            public Vector3 Center(Vector3[] p) => p[a] * weights.x + p[b] * weights.y + p[c] * weights.z;
        }

        // Cache level steps once per fall. A vertex can hang below the tread next to
        // its particle. Resolve against the closest face, including the vertical riser.
        public static List<Bounds> FindSteps(PhysicsScene scene, Vector3 feet, int mask)
        {
            var steps = new List<Bounds>();
            var nearby = new Collider[64];
            int count = scene.OverlapBox(feet + Vector3.down * .6f, new Vector3(2.5f, 1.7f, 2.5f),
                nearby, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (nearby[i] is not BoxCollider box || box.attachedRigidbody) continue;
                var tr = box.transform;
                if (Mathf.Abs(tr.up.y) < .99999f ||
                    Mathf.Max(Mathf.Abs(tr.right.x), Mathf.Abs(tr.right.z)) < .99999f) continue;
                var bounds = box.bounds;
                if (bounds.max.y <= feet.y + .5f) steps.Add(bounds);
            }
            // After sliding off the high edge, the next lower step can still catch it.
            steps.Sort((a, b) => b.max.y.CompareTo(a.max.y));
            return steps;
        }

        void ResolveEdges(ref Vector3 p, float margin)
        {
            foreach (var box in steps)
            {
                var hi = box.max;
                if (p.y >= hi.y + margin) break;
                var lo = box.min;
                if (p.y < lo.y || p.x < lo.x || p.x > hi.x || p.z < lo.z || p.z > hi.z) continue;
                float dx = Mathf.Min(p.x - lo.x, hi.x - p.x);
                float dz = Mathf.Min(p.z - lo.z, hi.z - p.z);
                if (hi.y - p.y <= Mathf.Min(dx, dz)) p.y = hi.y + margin;
                else if (dx <= dz) p.x = p.x < box.center.x ? lo.x - margin : hi.x + margin;
                else p.z = p.z < box.center.z ? lo.z - margin : hi.z + margin;
            }
        }

        // Keep the original silhouette, UV seams and material slots. A wide
        // triangle can cross a shin even if all three corners pass above it.
        static void Refine(Mesh target)
        {
            const float edge = .038f;
            var positions = new List<Vector3>(target.vertexCount);
            var uv = new List<Vector2>(target.vertexCount);
            var colors = new List<Color32>();
            var rest = new List<Vector4>();
            target.GetVertices(positions);
            target.GetUVs(0, uv);
            target.GetUVs(3, rest);
            target.GetColors(colors);
            var midpoints = new Dictionary<(int, int), int>();
            var parts = new List<int>[target.subMeshCount];
            for (int sub = 0; sub < target.subMeshCount; sub++)
            {
                var triangles = target.GetTriangles(sub);
                var output = parts[sub] = new List<int>(triangles.Length);
                for (int i = 0; i < triangles.Length; i += 3)
                    Divide(triangles[i], triangles[i+1], triangles[i+2], output);
            }
            if (positions.Count == target.vertexCount) return;
            target.SetVertices(positions);
            if (uv.Count > 0) target.SetUVs(0, uv);
            if (rest.Count > 0) target.SetUVs(3, rest);
            if (colors.Count > 0) target.SetColors(colors);
            for (int sub = 0; sub < parts.Length; sub++) target.SetTriangles(parts[sub], sub, false);

            void Divide(int a, int b, int c, List<int> output)
            {
                float ab = (positions[a] - positions[b]).sqrMagnitude;
                float bc = (positions[b] - positions[c]).sqrMagnitude;
                float ca = (positions[c] - positions[a]).sqrMagnitude;
                if (Mathf.Max(ab, Mathf.Max(bc, ca)) <= edge * edge || positions.Count >= 65000)
                {
                    output.Add(a); output.Add(b); output.Add(c);
                    return;
                }
                if (bc > ab && bc >= ca) (a,b,c) = (b,c,a);
                else if (ca > ab) (a,b,c) = (c,a,b);
                var key = (Mathf.Min(a, b), Mathf.Max(a, b));
                if (!midpoints.TryGetValue(key, out int m))
                {
                    m = positions.Count;
                    midpoints.Add(key, m);
                    positions.Add((positions[a] + positions[b]) * .5f);
                    if (uv.Count > 0) uv.Add((uv[a] + uv[b]) * .5f);
                    if (rest.Count > 0) rest.Add((rest[a] + rest[b]) * .5f);
                    if (colors.Count > 0) colors.Add(Color32.Lerp(colors[a], colors[b], .5f));
                }
                Divide(a,m,c,output);
                Divide(m,b,c,output);
            }
        }

        public bool Covers(Vector3 p)
        {
            var b = mesh.bounds;
            return p.y < b.max.y + .05f && p.y > b.min.y - .28f &&
                Mathf.Abs(p.x - b.center.x) <= b.extents.x + .02f &&
                Mathf.Abs(p.z - b.center.z) <= b.extents.z + .02f;
        }

        public FallenCloth(Mesh fabric, PhysicsScene scene, int mask, Transform mount, List<Plane> barriers,
            List<Bounds> terrainSteps)
        {
            mesh = fabric;
            world = scene;
            terrain = mask;
            walls = barriers;
            steps = terrainSteps;
            anchor = mount;
            if (anchor) lastAnchor = anchor.localToWorldMatrix;
            Refine(mesh);
            mesh.MarkDynamic();
            vertices = mesh.vertices;
            // Keep the solver independent of triangle density and split UV seams.
            float cell = Mathf.Clamp(mesh.bounds.size.magnitude / 18f, .043f, .095f);
            var cells = new Dictionary<Vector3Int, int>();
            var sum = new List<Vector3>();
            var count = new List<int>();
            var index = new int[vertices.Length];
            Vector3 origin = mesh.bounds.min;
            for (int i = 0; i < vertices.Length; i++)
            {
                var key = Vector3Int.FloorToInt((vertices[i] - origin) / cell);
                if (!cells.TryGetValue(key, out int slot))
                {
                    slot = cells.Count;
                    cells.Add(key, slot);
                    sum.Add(Vector3.zero);
                    count.Add(0);
                }
                index[i] = slot;
                sum[slot] += vertices[i];
                count[slot]++;
            }

            var rest = sum.ToArray();
            for (int i = 0; i < rest.Length; i++) rest[i] /= count[i];
            points = (Vector3[])rest.Clone();
            previous = new Vector3[points.Length];
            before = new Vector3[points.Length];
            support = new float[points.Length];
            local = new Vector3[points.Length];
            attachment = new float[points.Length];
            var pairs = new HashSet<(int, int)>();
            void Join(int a, int b, float stiffness)
            {
                if (a == b || !pairs.Add((Mathf.Min(a, b), Mathf.Max(a, b)))) return;
                links.Add((a, b, Vector3.Distance(rest[a], rest[b]), stiffness));
            }
            // Build bends only along the fabric, before adding proximity links.
            // Opposite faces of a folded hood can be close in space.
            var tri = mesh.triangles;
            for (int i = 0; i < tri.Length; i += 3)
            {
                int a = index[tri[i]], b = index[tri[i + 1]], c = index[tri[i + 2]];
                Join(a, b, .85f);
                Join(b, c, .85f);
                Join(c, a, .85f);
            }
            BuildBends(rest, cell);
            var neighbours = new List<int>[rest.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                neighbours[i] = new List<int>();
                for (int j = 0; j < rest.Length; j++)
                {
                    float d = (rest[i] - rest[j]).sqrMagnitude;
                    if (i == j || d > 3.2f * cell * cell) continue;
                    neighbours[i].Add(j);
                    if (i < j) Join(i, j, d < .6f * cell * cell ? .6f : .065f);
                }
                previous[i] = points[i];
                if (anchor)
                {
                    local[i] = anchor.InverseTransformPoint(points[i]);
                    float height = Mathf.InverseLerp(mesh.bounds.min.y, mesh.bounds.max.y, points[i].y);
                    attachment[i] = .012f + .98f * Mathf.Pow(height, 6);
                }
            }

            bindings = new Binding[vertices.Length];
            for (int k = 0; k < vertices.Length; k++)
            {
                var v = vertices[k];
                int a = index[k], b = a, c = a;
                float second = float.PositiveInfinity, third = float.PositiveInfinity;
                foreach (int j in neighbours[a])
                {
                    float d = (v - rest[j]).sqrMagnitude;
                    if (d < second) { c = b; third = second; b = j; second = d; }
                    else if (d < third) { c = j; third = d; }
                }
                float soft = cell * cell * .045f;
                var w = new Vector3(1 / (soft + (v - rest[a]).sqrMagnitude), 1 / (soft + second), 1 / (soft + third));
                var bind = new Binding { a = a, b = b, c = c, weights = w / (w.x + w.y + w.z) };
                bind.detail = v - bind.Center(rest);
                bindings[k] = bind;
            }
        }

        // A strip can sag, but a sharp kink across two edges resists bending.
        // Measure the middle patch against its chord at the original ratio,
        // preserving existing pleats and allowing the garment to rotate freely.
        void BuildBends(Vector3[] rest, float cell)
        {
            var adjacent = new List<int>[rest.Length];
            for (int i = 0; i < rest.Length; i++) adjacent[i] = new List<int>();
            foreach (var link in links)
            {
                adjacent[link.a].Add(link.b);
                adjacent[link.b].Add(link.a);
            }
            for (int i = 0; i < rest.Length; i++)
            {
                var edges = adjacent[i];
                int start = bends.Count;
                foreach (int a in edges)
                {
                    Vector3 u = rest[a] - rest[i];
                    int b = -1;
                    float best = -.78f;
                    foreach (int j in edges)
                    {
                        Vector3 v = rest[j] - rest[i];
                        float score = Vector3.Dot(u.normalized, v.normalized);
                        if (score >= best || (u - v).sqrMagnitude < 1.96f * cell * cell) continue;
                        best = score;
                        b = j;
                    }
                    if (b < 0 || a > b) continue;
                    float weight = u.magnitude / (u.magnitude + (rest[b] - rest[i]).magnitude);
                    float offset = Vector3.Distance(rest[i], Vector3.Lerp(rest[a], rest[b], weight));
                    bends.Add((a, i, b, weight, Mathf.Max(offset, .12f * cell)));
                    if (bends.Count - start == 3) break;
                }
            }
        }

        // Release the top row without discarding the velocity of the falling folds.
        public void Unpin()
        {
            anchor = null;
            elapsed = 0;
            still = 0;
            for (int i = 0; i < points.Length; i++)
                previous[i] = points[i] - Vector3.ClampMagnitude(points[i] - previous[i], 4.5f * Step);
        }

        public void Advance(float dt, ClothSupport surface)
        {
            if (surface.AtRest && still >= 12) return;
            pending += Mathf.Min(.1f, dt);
            if (pending < Step - 1e-6f) return;
            var current = anchor ? anchor.localToWorldMatrix : lastAnchor;
            int steps = Mathf.FloorToInt((pending + 1e-6f) / Step);
            for (int s = 1; s <= steps; s++)
            {
                pending -= Step;
                Solve(current, s / (float)steps, surface);
                elapsed += Step;
            }
            lastAnchor = current;
            for (int k = 0; k < vertices.Length; k++)
            {
                var bind = bindings[k];
                var detail = bind.detail;
                // Soften the residual thickness as the fibres relax onto the floor.
                if (!anchor) detail.y *= Mathf.Lerp(1f, .64f, elapsed * 2f);
                var p = bind.Center(points) + detail;
                p.y = Mathf.Max(p.y, support[bind.a]);
                foreach (var wall in walls)
                {
                    float gap = wall.GetDistanceToPoint(p);
                    if (gap < .006f) p += wall.normal * (.006f - gap);
                }
                ResolveEdges(ref p, .004f);
                if (surface.Separated)
                {
                    float top = surface.Top(p, false);
                    if (p.y < top) p.y = Mathf.Min(top, vertices[k].y + .056f * steps);
                }
                vertices[k] = p;
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }

        // Tangential friction must act on the position correction too. Damping
        // velocity alone lets small elastic corrections walk across a tread.
        static void ResistSlip(ref Vector3 p, Vector3 old, float load)
        {
            var slip = new Vector3(p.x - old.x, 0, p.z - old.z);
            float grip = Mathf.Min(.005f, .85f * load);
            p -= slip.sqrMagnitude <= grip * grip ? slip : slip.normalized * (.65f * grip);
        }

        void Solve(Matrix4x4 current, float fraction, ClothSupport surface)
        {
            // The weight of a supported panel resists sideways pull through
            // the weave. Ramp it in after impact and release it if the support
            // rolls away. Free hems can still drop onto a lower tread.
            float grip = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .72f, bearingTime));
            int bearing = 0;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 p = points[i];
                before[i] = p;
                points[i] += (p - previous[i]) * (.94f - .31f * grip) + Physics.gravity * (Step * Step);
                previous[i] = p;
                if (anchor)
                {
                    var attached = Vector3.Lerp(lastAnchor.MultiplyPoint3x4(local[i]),
                        current.MultiplyPoint3x4(local[i]), fraction);
                    points[i] = Vector3.Lerp(points[i], attached, attachment[i]);
                }
            }
            for (int pass = 0; pass < 4; pass++)
            {
                foreach (var link in links)
                {
                    Vector3 delta = points[link.b] - points[link.a];
                    float length = delta.magnitude;
                    if (length < .00001f) continue;
                    Vector3 correction = delta * (.5f * link.stiffness * (1f - link.length / length));
                    points[link.a] += correction;
                    points[link.b] -= correction;
                }
                foreach (var bend in bends)
                {
                    float t = bend.weight;
                    var offset = points[bend.mid] - Vector3.LerpUnclamped(points[bend.a], points[bend.b], t);
                    if (offset.sqrMagnitude <= bend.limit * bend.limit) continue;
                    var correction = offset * (.16f * (1f - bend.limit / offset.magnitude));
                    points[bend.mid] -= correction;
                    points[bend.a] += correction * (1f - t);
                    points[bend.b] += correction * t;
                }
            }

            float fastest = 0;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 p = points[i], old = before[i];
                if (!surface.Separated) surface.Wrap(ref p);
                if (grip > 0)
                {
                    // Elastic corrections are displacements too. Repeating them
                    // at full strength on a stationary rib keeps a cape rotating.
                    var slide = new Vector3(p.x - old.x, 0, p.z - old.z);
                    float drag = slide.sqrMagnitude < .01f * .01f ? 1f : .94f;
                    p -= slide * (drag * grip);
                }
                Vector3 travel = Vector3.ClampMagnitude(p - old, .105f);
                p = old + travel;
                float distance = travel.magnitude;
                if (distance > .00001f && world.Raycast(old, travel / distance, out var hit,
                    distance + .006f, terrain, QueryTriggerInteraction.Ignore))
                {
                    float gap = Vector3.Dot(p - hit.point, hit.normal);
                    if (gap < .006f) p += hit.normal * (.006f - gap);
                }
                // Independent supports let a single garment span several stair treads.
                float lift = .09f;
                if (!anchor)
                {
                    float top = support[i] + Clearance - .004f;
                    if (surface.Separated) top = Mathf.Max(top, surface.Top(old, true) + .006f);
                    if (Mathf.Abs(old.y - top) < .002f && p.y < top)
                    {
                        bearing++;
                        ResistSlip(ref p, old, top - p.y);
                    }
                }
                support[i] = float.NegativeInfinity;
                if (world.Raycast(p + Vector3.up * lift, Vector3.down, out var floor, lift + Clearance,
                    terrain, QueryTriggerInteraction.Ignore) && floor.normal.y > .45f)
                {
                    support[i] = floor.point.y + .004f;
                    p.y = floor.point.y + Clearance;
                    previous[i] = Vector3.Lerp(old, p, .68f);
                    previous[i].y = p.y;
                }
                foreach (var wall in walls)
                {
                    float gap = wall.GetDistanceToPoint(p);
                    if (gap < Clearance) p += wall.normal * (Clearance - gap);
                }
                ResolveEdges(ref p, Clearance);
                if (surface.Separated)
                {
                    float top = surface.Top(p, true) + .006f;
                    if (p.y < top)
                    {
                        // Limit the initial lift at release, and do not feed a
                        // departing fragment's upward impulse back into the cloth.
                        p.y = Mathf.Min(top, old.y + .047f);
                        previous[i] = Vector3.Lerp(old, p, .60f);
                        previous[i].y = p.y;
                    }
                }
                points[i] = p;
                fastest = Mathf.Max(fastest, (p - old).sqrMagnitude);
            }
            bearingTime = Mathf.Clamp(bearingTime + (bearing * 12 >= points.Length ? Step : -3 * Step), 0, .8f);
            still = fastest < .00000016f ? still + 1 : 0;
        }
    }
}
