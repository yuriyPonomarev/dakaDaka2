using System.Collections.Generic;
using Emberdelve.Core;
using Emberdelve.Interaction;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // Keep intact items in one draw per room. Copy the original flat triangles
        // verbatim, including the atlas coordinates and per-face material codes.
        private sealed class VesselBatch
        {
            readonly Geo batch = new Geo();
            readonly List<(int first, int count, int sides, int rows, int solid, Bounds bounds)> items = new();

            public void Take(Geo g, int first, int solid, int sides = 0, int rows = 0)
            {
                if (!miniRaidLook || mDry || first == g.v.Count) return;
                int count = g.v.Count - first;
                int start = batch.v.Count;
                var bounds = new Bounds(g.v[first], Vector3.zero);
                for (int i = first; i < g.v.Count; i++)
                {
                    bounds.Encapsulate(g.v[i]);
                    batch.v.Add(g.v[i]);
                    batch.n.Add(g.n[i]);
                    batch.c.Add(g.c[i]);
                    batch.uv.Add(g.uv[i]);
                }
                // Geo.Tri appends three unshared vertices in winding order.
                foreach (var slot in g.tm)
                {
                    int end = slot.Count;
                    while (end > 0 && slot[end - 1] >= first) end--;
                    slot.RemoveRange(end, slot.Count - end);
                }
                g.v.RemoveRange(first, count);
                g.n.RemoveRange(first, count);
                g.c.RemoveRange(first, count);
                g.uv.RemoveRange(first, count);
                items.Add((start, count, sides, rows, solid, bounds));
            }

            public int Bake(GameObject root, Material material, Mesh mesh)
            {
                if (items.Count == 0) return 0;
                if (!mesh)
                {
                    mesh = new Mesh { name = "Vessels_" + root.name };
                    PersistGenerated(mesh);
                }
                mesh.Clear();
                if (batch.v.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(batch.v);
                mesh.SetNormals(batch.n);
                mesh.SetColors(batch.c);
                mesh.SetUVs(0, batch.uv);
                int[] indices = new int[batch.v.Count];
                for (int i = 0; i < indices.Length; i++) indices[i] = i;
                mesh.SetTriangles(indices, 0);
                UnityEditor.EditorUtility.SetDirty(mesh);
                var group = new GameObject("Breakables");
                group.transform.SetParent(root.transform, false);
                group.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = group.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
                var owner = group.AddComponent<CryptPropBatch>();
                Transform collision = root.transform.Find("Collision");
                foreach (var item in items)
                {
                    GameObject target;
                    if (item.solid >= 0)
                    {
                        target = collision.GetChild(item.solid).gameObject;
                        if (!target.name.EndsWith(item.sides == 0 ? "_KitBarrel" : "_KitUrn") ||
                            Vector3.Distance(target.transform.localPosition, item.bounds.center) > .12f)
                            throw new System.InvalidOperationException("Vessel collider mismatch in " + root.name + " " + target.name);
                    }
                    else
                    {
                        target = new GameObject("Clay");
                        target.transform.SetParent(group.transform, false);
                        target.transform.localPosition = item.bounds.center;
                        target.layer = LayerMask.NameToLayer(GameConfig.LevelLayerName);
                        var box = target.AddComponent<BoxCollider>();
                        box.size = Vector3.Scale(item.bounds.size, new Vector3(.84f, 1, .84f));
                    }
                    // Siblings originally shared their names. IDs must distinguish
                    // each vessel even when the same prefab is used more than once.
                    target.name += "_" + item.first;
                    target.AddComponent<BreakableBarrel>().Configure(owner, item.first, item.count, item.sides, item.rows);
                }
                return indices.Length / 3;
            }
        }
    }
}
