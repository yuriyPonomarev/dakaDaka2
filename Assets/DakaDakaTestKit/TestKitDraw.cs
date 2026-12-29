#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DakaDaka.TestKit
{
    /// <summary>
    /// Per-frame debug lines and world labels for the test kit. Lines are gathered during Update and submitted as
    /// two line meshes (depth-tested and see-through), so they are drawn by the render pipeline like any other
    /// geometry and need no renderer feature.
    /// </summary>
    public static class TestKitDraw
    {
        private sealed class Batch
        {
            public readonly List<Vector3> v = new List<Vector3>(8192);
            public readonly List<Color32> c = new List<Color32>(8192);
            public readonly List<int> i = new List<int>(8192);
            public Mesh mesh;
            public Material material;
        }

        public struct WorldLabel
        {
            public Vector3 position;
            public string text;
            public Color colour;
            public int size;
        }

        private const int MaxVertices = 120000;
        private static readonly Batch Tested = new Batch(), SeeThrough = new Batch();
        public static readonly List<WorldLabel> Labels = new List<WorldLabel>(64);

        public static void Line(Vector3 a, Vector3 b, Color colour, bool seeThrough = false)
        {
            Batch t = seeThrough ? SeeThrough : Tested;
            if (t.v.Count >= MaxVertices) return;
            Color32 c = colour;
            t.v.Add(a); t.v.Add(b);
            t.c.Add(c); t.c.Add(c);
        }

        public static void Label(Vector3 position, string text, Color colour, int size = 13)
        {
            if (Labels.Count < 256) Labels.Add(new WorldLabel { position = position, text = text, colour = colour, size = size });
        }

        public static void Cross(Vector3 p, float size, Color colour, bool seeThrough = false)
        {
            Line(p - Vector3.right * size, p + Vector3.right * size, colour, seeThrough);
            Line(p - Vector3.up * size, p + Vector3.up * size, colour, seeThrough);
            Line(p - Vector3.forward * size, p + Vector3.forward * size, colour, seeThrough);
        }

        public static void Box(Matrix4x4 m, Vector3 centre, Vector3 size, Color colour, bool seeThrough = false)
        {
            Vector3 h = size * 0.5f;
            var p = new Vector3[8];
            for (int k = 0; k < 8; k++)
                p[k] = m.MultiplyPoint3x4(centre + new Vector3((k & 1) == 0 ? -h.x : h.x, (k & 2) == 0 ? -h.y : h.y, (k & 4) == 0 ? -h.z : h.z));
            Line(p[0], p[1], colour, seeThrough); Line(p[2], p[3], colour, seeThrough); Line(p[4], p[5], colour, seeThrough); Line(p[6], p[7], colour, seeThrough);
            Line(p[0], p[2], colour, seeThrough); Line(p[1], p[3], colour, seeThrough); Line(p[4], p[6], colour, seeThrough); Line(p[5], p[7], colour, seeThrough);
            Line(p[0], p[4], colour, seeThrough); Line(p[1], p[5], colour, seeThrough); Line(p[2], p[6], colour, seeThrough); Line(p[3], p[7], colour, seeThrough);
        }

        public static void Circle(Vector3 centre, Vector3 u, Vector3 v, float radius, Color colour, bool seeThrough = false, int segments = 16, float from = 0f, float sweep = Mathf.PI * 2f)
        {
            Vector3 previous = centre + u * (Mathf.Cos(from) * radius) + v * (Mathf.Sin(from) * radius);
            for (int k = 1; k <= segments; k++)
            {
                float a = from + sweep * k / segments;
                Vector3 next = centre + u * (Mathf.Cos(a) * radius) + v * (Mathf.Sin(a) * radius);
                Line(previous, next, colour, seeThrough);
                previous = next;
            }
        }

        public static void Sphere(Vector3 centre, float radius, Color colour, bool seeThrough = false)
        {
            Circle(centre, Vector3.right, Vector3.up, radius, colour, seeThrough);
            Circle(centre, Vector3.right, Vector3.forward, radius, colour, seeThrough);
            Circle(centre, Vector3.up, Vector3.forward, radius, colour, seeThrough);
        }

        /// <summary>Capsule between the centres of its two end spheres.</summary>
        public static void Capsule(Vector3 a, Vector3 b, float radius, Color colour, bool seeThrough = false)
        {
            Vector3 axis = b - a;
            if (axis.sqrMagnitude < 1e-6f) { Sphere(a, radius, colour, seeThrough); return; }
            axis.Normalize();
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(axis, u);
            Circle(a, u, v, radius, colour, seeThrough);
            Circle(b, u, v, radius, colour, seeThrough);
            Line(a + u * radius, b + u * radius, colour, seeThrough); Line(a - u * radius, b - u * radius, colour, seeThrough);
            Line(a + v * radius, b + v * radius, colour, seeThrough); Line(a - v * radius, b - v * radius, colour, seeThrough);
            Circle(b, u, axis, radius, colour, seeThrough, 8, 0f, Mathf.PI); Circle(b, v, axis, radius, colour, seeThrough, 8, 0f, Mathf.PI);
            Circle(a, u, -axis, radius, colour, seeThrough, 8, 0f, Mathf.PI); Circle(a, v, -axis, radius, colour, seeThrough, 8, 0f, Mathf.PI);
        }

        /// <summary>Hands this frame's lines to the renderer for <paramref name="camera"/> (all cameras when null) and starts a new frame.</summary>
        internal static void Flush(Camera camera)
        {
            Submit(Tested, camera, (int)CompareFunction.LessEqual);
            Submit(SeeThrough, camera, (int)CompareFunction.Always);
        }

        internal static void ClearLabels() { Labels.Clear(); }

        private static void Submit(Batch b, Camera camera, int zTest)
        {
            if (b.mesh == null)
            {
                b.mesh = new Mesh { name = "TestKit lines", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
                b.mesh.MarkDynamic();
                Shader shader = Shader.Find("Hidden/Internal-Colored");
                if (shader != null)
                {
                    b.material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3500 };
                    b.material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    b.material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    b.material.SetInt("_Cull", (int)CullMode.Off);
                    b.material.SetInt("_ZWrite", 0);
                    b.material.SetInt("_ZTest", zTest);
                }
            }
            b.mesh.Clear();
            if (b.v.Count == 0 || b.material == null) { b.v.Clear(); b.c.Clear(); return; }
            b.i.Clear();
            for (int k = 0; k < b.v.Count; k++) b.i.Add(k);
            b.mesh.SetVertices(b.v);
            b.mesh.SetColors(b.c);
            b.mesh.SetIndices(b.i, MeshTopology.Lines, 0, false);
            b.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            Graphics.DrawMesh(b.mesh, Matrix4x4.identity, b.material, 0, camera, 0, null, false, false);
            b.v.Clear();
            b.c.Clear();
        }
    }
}
#endif
