using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    // One draw per ornament. Only generated meshes/materials are owned by this component.
    public sealed class CryptInlay : MonoBehaviour
    {
        Mesh _mesh;
        Material _owned;

        internal static void Build(Transform parent, string label, List<Vector3> vertices,
            List<int> indices, List<Color> colors, Material surface)
        {
            var go = new GameObject(label);
            go.transform.SetParent(parent,false);
            var owner = go.AddComponent<CryptInlay>();
            var mesh = owner._mesh = new Mesh { name = label };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices,0);
            if (colors != null) mesh.SetColors(colors);
            // The vault's coins share a single mesh. Project in local space so each
            // crown samples a different patch, including the rims of stacked coins.
            if (surface != null)
                mesh.SetUVs(0,vertices.ConvertAll(p => new Vector2(p.x + p.y, p.z) * 5f));
            mesh.RecalculateNormals();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (surface == null) surface = owner._owned = new Material(Resources.Load<Shader>("Emberdelve/CryptInlay"));
            renderer.sharedMaterial = surface;
        }

        void OnDestroy()
        {
            if (_mesh != null) { if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh); }
            if (_owned != null) { if (Application.isPlaying) Destroy(_owned); else DestroyImmediate(_owned); }
        }
    }
}
