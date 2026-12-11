using System.Collections.Generic;
using System.Linq;
using Emberdelve.Data;
using Emberdelve.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    public sealed class BodyContactVolumeTests
    {
        // The source face crosses both of these ray-facing sheets, with its first vertex between them.
        private static readonly Vector3 RayA = new Vector3(.91f, .31f, .27f).normalized;
        private static readonly Vector3 RayB = new Vector3(-.29f, .33f, .90f).normalized;
        private static readonly Vector3[] Probe = { Vector3.zero, .07f * RayA, .08f * RayB };

        [TestCase(false)]
        [TestCase(true)]
        public void CrossedClosedLayersStillReportDepth(bool nested)
        {
            // Both layers use a single renderer. A point inside both has two pooled crossings per ray.
            var target = new MeshData();
            target.Box(.05f);
            if (nested) target.Box(.02f);
            Assert.That(Measure(target).Depth, Is.EqualTo(.05f).Within(.0001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IndependentOpenSheetsCannotPoolTheirRayVotes(bool sameRenderer)
        {
            var a = new MeshData();
            var b = sameRenderer ? a : new MeshData();
            a.Sheet(RayA);
            b.Sheet(RayB);
            EmberdelveBodyContacts.Hit hit = sameRenderer ? Measure(a) : Measure(a, b);
            Assert.That(hit.Crossings, Is.EqualTo(2), "each sheet really crosses the source face");
            Assert.That(hit.Depth, Is.Zero);
        }

        [Test]
        public void AClosedVolumeThatDidNotCrossTheSourceFaceCannotLendItDepth()
        {
            var target = new MeshData();
            target.Box(.12f);
            target.Sheet(RayA);
            EmberdelveBodyContacts.Hit hit = Measure(target);
            Assert.That(hit.Crossings, Is.EqualTo(1), "only the sheet crosses the source face");
            Assert.That(hit.Depth, Is.Zero);
        }

        private static EmberdelveBodyContacts.Hit Measure(params MeshData[] targets)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
            Assert.That(data?.characterVisual, Is.Not.Null);
            GameObject actor = Object.Instantiate(data.characterVisual);
            var scene = new GameObject("Contact volumes");
            var meshes = new List<Mesh>();
            EmberdelveBodyContacts audit = null;
            try
            {
                void Add(string name, MeshData geometry)
                {
                    var item = new GameObject(name);
                    item.transform.SetParent(scene.transform, false);
                    var mesh = new Mesh();
                    meshes.Add(mesh);
                    mesh.SetVertices(geometry.Vertices);
                    mesh.SetTriangles(geometry.Indices, 0);
                    item.AddComponent<MeshFilter>().sharedMesh = mesh;
                    item.AddComponent<MeshRenderer>();
                }

                var source = new MeshData();
                source.Face(Probe);
                Add("HeldSword", source);
                foreach (MeshData target in targets) Add("HeldOffhand", target);
                audit = new EmberdelveBodyContacts(actor.GetComponentInChildren<Animator>(), scene.transform);
                audit.Sample();
                return audit.Test().Single(hit => hit.A == EmberdelveBodyContacts.Part.HeldR && hit.B == EmberdelveBodyContacts.Part.HeldL);
            }
            finally
            {
                audit?.Dispose();
                Object.DestroyImmediate(scene);
                Object.DestroyImmediate(actor);
                foreach (Mesh mesh in meshes) Object.DestroyImmediate(mesh);
            }
        }

        private sealed class MeshData
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<int> Indices = new List<int>();

            public void Face(params Vector3[] vertices)
            {
                int start = Vertices.Count;
                Vertices.AddRange(vertices);
                for (int i = 1; i < vertices.Length - 1; i++) Indices.AddRange(new[] { start, start + i, start + i + 1 });
            }

            public void Box(float radius)
            {
                foreach (Vector3 normal in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
                {
                    Basis(normal, out Vector3 u, out Vector3 v);
                    // Duplicate vertices across the six face seams like a mesh with hard normals.
                    Face(radius * (normal - u - v), radius * (normal + u - v), radius * (normal + u + v), radius * (normal - u + v));
                }
            }

            public void Sheet(Vector3 normal)
            {
                Basis(normal, out Vector3 u, out Vector3 v);
                Vector3 center = .03f * normal;
                Face(center - .013f * u + .008f * v, center - .015f * v, center + .013f * u + .008f * v);
            }

            private static void Basis(Vector3 normal, out Vector3 u, out Vector3 v)
            {
                Vector3 axis = Mathf.Abs(normal.y) > .95f ? Vector3.forward : Vector3.up;
                u = Vector3.Cross(axis, normal).normalized;
                v = Vector3.Cross(normal, u);
            }
        }
    }
}
