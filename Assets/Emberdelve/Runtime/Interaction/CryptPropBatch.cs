using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Interaction
{
    // One small mesh per room, shared by every instance until its first break.
    // The architecture mesh and the prefab asset never change during a raid.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CryptPropBatch : MonoBehaviour
    {
        private Mesh _instance;
        private int[] _indices;
        private Vector3[] _points;
        private Color32[] _colors;
        private Vector2[] _uv;

        internal void Break(int first, int count, int sides, int rows, Vector3 direction, bool scatter)
        {
            if (!_instance)
            {
                var filter = GetComponent<MeshFilter>();
                _instance = Instantiate(filter.sharedMesh);
                filter.sharedMesh = _instance;
                _indices = _instance.triangles;
            }
            System.Array.Clear(_indices, first, count);
            _instance.SetTriangles(_indices, 0, false);
            if (!scatter) return;

            _points ??= _instance.vertices;
            _colors ??= _instance.colors32;
            _uv ??= _instance.uv;

            var centre = new Bounds(_points[first], Vector3.zero);
            for (int i = first + 1; i < first + count; i++) centre.Encapsulate(_points[i]);
            var debris = PropDebris.Create(transform, centre.center);
            var material = GetComponent<MeshRenderer>().sharedMaterial;
            var pieces = new Dictionary<int, Shell>();

            // KitTube emits two side triangles then one cap triangle per stave
            // in each half, followed by three bands of eight quads.
            int Board(int triangle)
            {
                if (triangle >= 48) return 12 + (triangle - 48) / 8;
                int stave = triangle % 24 / 3;
                return triangle % 3 < 2 ? stave : 8 + 2 * (triangle / 24) + stave / 4;
            }

            // Offset the vertical breaks between rings. Split some quads on
            // their diagonal so the edges of a shard are irregular.
            int Shard(int triangle)
            {
                int row = triangle / (2 * sides);
                int column = triangle / 2 % sides;
                // The first triangle touches the bottom ring, the other the top.
                // Keep that order so no chip floats apart from its rigid body.
                int band = Mathf.Min(2, (row * 3 + column % 2 + triangle % 2) / rows);
                return band * sides + ((column + band) % sides) / 2;
            }

            // The dark disc in the throat of the intact pot is a shading aid.
            // Replace it and its false interior with actual broken clay edges.
            int end = sides == 0 ? count : rows * sides * 6;
            for (int i = 0; i < end; i += 3)
            {
                int key = sides == 0 ? Board(i / 3) : Shard(i / 3);
                if (!pieces.TryGetValue(key, out var shell)) pieces.Add(key, shell = new Shell());
                int v = first + i;
                shell.Add(_points, _colors, _uv, v);
            }
            foreach (var pair in pieces)
            {
                bool metal = sides == 0 && pair.Key >= 12;
                float thickness = sides > 0 ? Mathf.Clamp(centre.size.y * .022f, .008f, .016f) : metal ? .012f : .03f;
                var inside = sides > 0 ? new Color32(164, 92, 54, 25) :
                    metal ? new Color32(62, 59, 52, 51) : new Color32(129, 83, 47, 25);
                Mesh mesh = pair.Value.Close(thickness, inside, out Vector3 pivot, out Quaternion alignment);
                mesh.name = sides > 0 ? "Clay shard" : metal ? "Iron hoop" : pair.Key >= 8 ? "Lid" : "Stave";
                debris.Throw(mesh, material, pivot - centre.center, alignment, direction, sides > 0, metal);
            }
            debris.Settle();
        }

        private void OnDestroy()
        {
            if (!_instance) return;
            if (Application.isPlaying) Destroy(_instance);
            else DestroyImmediate(_instance);
        }

        // Extrude the actual atlas-mapped exterior. Share offsets along a fold
        // and cap only its open edges so the cut does not split into paper faces.
        private sealed class Shell
        {
            readonly List<Vector3> vertices = new();
            readonly List<Vector2> uv = new();
            readonly List<Color32> colors = new();
            readonly Dictionary<Vector3, Vector3> normals = new();
            readonly HashSet<(Vector3 a, Vector3 b)> boundary = new();
            Vector3 outward;

            public void Add(Vector3[] p, Color32[] c, Vector2[] tex, int i)
            {
                var normal = Vector3.Cross(p[i + 1] - p[i], p[i + 2] - p[i]).normalized;
                outward += normal;
                for (int j = 0; j < 3; j++)
                {
                    var a = p[i + j];
                    var b = p[i + (j + 1) % 3];
                    if (!boundary.Remove((b, a))) boundary.Add((a, b));
                    normals.TryGetValue(a, out var sum);
                    normals[a] = sum + normal;
                    vertices.Add(a);
                    uv.Add(tex[i + j]);
                    colors.Add(c[i + j]);
                }
            }

            public Mesh Close(float depth, Color32 tint, out Vector3 centre, out Quaternion alignment)
            {
                Vector3 Inner(Vector3 v) => v - normals[v].normalized * depth;
                void Face(Vector3 a, Vector3 b, Vector3 c)
                {
                    vertices.Add(a); vertices.Add(b); vertices.Add(c);
                    for (int i = 0; i < 3; i++) { colors.Add(tint); uv.Add(Vector2.zero); }
                }
                int exterior = vertices.Count;
                for (int i = 0; i < exterior; i += 3)
                    Face(Inner(vertices[i]), Inner(vertices[i + 2]), Inner(vertices[i + 1]));
                foreach (var (a,b) in boundary)
                {
                    Face(b, a, Inner(a));
                    Face(b, Inner(a), Inner(b));
                }
                Vector3 normal = outward.normalized;
                alignment = Quaternion.LookRotation(normal, Mathf.Abs(normal.y) > .95f ? Vector3.forward : Vector3.up);
                var inverse = Quaternion.Inverse(alignment);
                var bounds = new Bounds(inverse * vertices[0], Vector3.zero);
                for (int i = 0; i < vertices.Count; i++) bounds.Encapsulate(inverse * vertices[i]);
                centre = alignment * bounds.center;
                int[] tri = new int[vertices.Count];
                for (int i = 0; i < tri.Length; i++)
                {
                    vertices[i] = inverse * (vertices[i] - centre);
                    tri[i] = i;
                }
                var mesh = new Mesh();
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(tri, 0);
                mesh.RecalculateNormals();
                return mesh;
            }
        }
    }
}
