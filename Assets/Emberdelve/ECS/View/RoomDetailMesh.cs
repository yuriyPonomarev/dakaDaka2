using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.View
{
    // The lower-floor catalog uses thousands of individual primitives per room.
    // Only the renderer-only conversion goes through this path. Use exactly the
    // TRS of the old flattened hierarchy, including each primitive's lossyScale.
    internal static class RoomDressing
    {
        // All four authored panels are active in the catalog. Only a closed edge in the
        // replicated floor plan gets a panel, shared by the rooms on either side.
        private static readonly string[] Panels = { "Closure_North", "Closure_East", "Closure_South", "Closure_West" };

        public static Transform Panel(Transform room, int side, int turns)
        {
            var name = Panels[(side - turns) & 3];
            var source = room.Find(name);
            if (!source) throw new System.InvalidOperationException(room.name + " missing " + name);
            return source;
        }

        private readonly struct Piece
        {
            public readonly MeshRenderer Source;
            public readonly Mesh Shape;
            public readonly Vector3 At, Scale;
            public readonly Quaternion Rotation;

            public Piece(Transform root, MeshRenderer source, Mesh shape)
            {
                Source = source;
                Shape = shape;
                var t = source.transform;
                At = root.InverseTransformPoint(t.position);
                Rotation = Quaternion.Inverse(root.rotation)*t.rotation;
                Scale = t.lossyScale;
            }

            public void Copy(Transform parent)
            {
                var item = new GameObject(Source.name);
                item.transform.SetParent(parent,false);
                item.transform.SetLocalPositionAndRotation(At,Rotation);
                item.transform.localScale = Scale;
                item.AddComponent<MeshFilter>().sharedMesh = Shape;
                var view = item.AddComponent<MeshRenderer>();
                view.sharedMaterials = Source.sharedMaterials;
                view.shadowCastingMode = Source.shadowCastingMode;
                if (Source.TryGetComponent<Interaction.CryptPropBatch>(out _))
                    item.AddComponent<Interaction.CryptPropBatch>();
            }
        }

        public static void Copy(Transform root, Transform parent, List<Mesh> owned, List<BoxCollider> barrels = null)
        {
            // The same anchor traversal as the baker. Standalone vessels get a
            // separate removable visual, never a second copy in a static batch.
            HashSet<MeshRenderer> exclude = null;
            if (barrels != null)
            {
                int level = LayerMask.NameToLayer(Components.LegacyLayers.Level);
                foreach (var box in root.GetComponentsInChildren<BoxCollider>())
                {
                    if (!box.enabled || box.isTrigger || box.gameObject.layer != level ||
                        !Interaction.PropDebris.IsBarrelAnchor(box.transform)) continue;
                    barrels.Add(box);
                    exclude ??= new HashSet<MeshRenderer>();
                    foreach (var visual in box.GetComponentsInChildren<MeshRenderer>()) exclude.Add(visual);
                }
            }
            // Keep each material in local sectors, for frustum and point-light culling.
            var batches = owned == null ? null : new Dictionary<(Material material, Mesh mesh, ShadowCastingMode shadows, int x, int z),List<Piece>>();
            var materials = owned == null ? null : new List<Material>(4);
            var shader = owned == null ? null : Shader.Find("Emberdelve/Lit Speckle");
            var panels = batches == null ? null : System.Array.ConvertAll(Panels,root.Find);
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                if (exclude != null && exclude.Contains(renderer)) continue;
                if (panels != null && System.Array.IndexOf(panels,renderer.transform) >= 0) continue;
                var shape = filter.sharedMesh;
                var piece = new Piece(root,renderer,shape);
                if (batches == null) { piece.Copy(parent); continue; }
                renderer.GetSharedMaterials(materials);
                var material = materials.Count == 1 ? materials[0] : null;
                if (!material || !shader || material.shader != shader || material.renderQueue > 2500 ||
                    !shape.isReadable || shape.subMeshCount != 1 || shape.vertexCount > 1024 ||
                    shape.GetTopology(0) != MeshTopology.Triangles ||
                    piece.Scale.x <= 0 || piece.Scale.y <= 0 || piece.Scale.z <= 0)
                {
                    piece.Copy(parent);
                    continue;
                }
                var key = (material,shape,renderer.shadowCastingMode,
                    Mathf.FloorToInt(piece.At.x/8f), Mathf.FloorToInt(piece.At.z/8f));
                if (!batches.TryGetValue(key,out var items)) batches.Add(key,items=new List<Piece>());
                items.Add(piece);
            }
            if (batches == null) return;
            foreach (var pair in batches)
            {
                var items = pair.Value;
                if (items.Count < 4)
                {
                    foreach (var piece in items) piece.Copy(parent);
                    continue;
                }
                var input = new CombineInstance[items.Count];
                for (int i = 0; i < items.Count; ++i)
                {
                    var item = items[i];
                    input[i] = new CombineInstance { mesh = item.Shape,
                        transform = Matrix4x4.TRS(item.At,item.Rotation,item.Scale) };
                }
                var mesh = new Mesh { name = "Room props" };
                owned.Add(mesh);
                if (pair.Key.mesh.vertexCount * items.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.CombineMeshes(input,true,true,false);
                mesh.UploadMeshData(true);
                var group = new GameObject(mesh.name);
                group.transform.SetParent(parent,false);
                group.AddComponent<MeshFilter>().sharedMesh = mesh;
                var combined = group.AddComponent<MeshRenderer>();
                combined.sharedMaterial = pair.Key.material;
                combined.shadowCastingMode = pair.Key.shadows;
            }
        }
    }

    // One room-wide renderer sends every piece of furniture to every shadow face.
    // Partition the opaque detail slot only. The room shell, floor, ceiling, cast
    // and their per-renderer material indices stay on the original renderer.
    internal static class RoomDetailMesh
    {
        private const int Cells = 3;
        private const int Groups = 1 + Cells * Cells;
        private const int MinDetailTriangles = 5000;
        private const int Detail = 3;

        private struct Corner
        {
            public float3 Position, Normal;
            public uint Colour;
            public float2 UV;
        }

        private struct Region
        {
            public int IndexStart, IndexCount, VertexStart, VertexCount;
            public float3 Min, Max;
        }

        // All scratch and output are owned by one construction call. No actor, camera
        // or game object may be retained by the worker.
        [BurstCompile]
        private struct GroupTriangles : IJob
        {
            [ReadOnly] public NativeArray<Corner> Source;
            [ReadOnly] public NativeArray<int> Triangles;
            public int DetailStart, DetailEnd;
            public NativeArray<int> Order, Cursor, LastGroup, Remap, Indices;
            public NativeArray<Region> Regions;
            public NativeList<Corner> Vertices;

            public void Execute()
            {
                for (int i = 0; i < Triangles.Length; i += 3)
                {
                    int group = 0;
                    if (i >= DetailStart && i < DetailEnd)
                    {
                        // Local module bounds span -16..16 on each horizontal axis.
                        float2 a = Source[Triangles[i]].Position.xz;
                        float2 b = Source[Triangles[i+1]].Position.xz;
                        float2 c = Source[Triangles[i+2]].Position.xz;
                        float2 span = math.max(a, math.max(b, c)) - math.min(a, math.min(b, c));
                        // Keep long beams with the shell so their bounds do not
                        // pull all the small props next to them into a lamp's range.
                        int2 cell = math.clamp((int2)(((a+b+c) / (3f * 32f) + .5f) * Cells), new int2(0), new int2(Cells - 1));
                        group = math.cmax(span) > 1.5f ? 0 : 1 + cell.y * Cells + cell.x;
                    }
                    Order[i/3] = group;
                    Cursor[group] += 3;
                }

                // Use the existing room detail slot for long beams and sparse
                // cells. A separate draw on every shadow face costs more than
                // the geometry saved on these small batches.
                for (int i = 1; i < Groups; ++i)
                {
                    if (Cursor[i] >= 3 * MinDetailTriangles) continue;
                    Cursor[0] += Cursor[i];
                    Cursor[i] = 0;
                }
                int next = 0;
                for (int i = 0; i < Groups; ++i)
                {
                    int count = Cursor[i];
                    Regions[i] = new Region { IndexStart = next, IndexCount = count };
                    Cursor[i] = next;
                    next += count;
                }
                // Stable scatter keeps every triangle intact, including UV and normal seams.
                for (int i = 0; i < Triangles.Length; i += 3)
                {
                    int group = Order[i/3];
                    if (Regions[group].IndexCount == 0) group = 0;
                    int k = Cursor[group];
                    Indices[k] = Triangles[i];
                    Indices[k+1] = Triangles[i+1];
                    Indices[k+2] = Triangles[i+2];
                    Cursor[group] = k + 3;
                }
                for (int i = 0; i < Groups; ++i)
                {
                    Region region = Regions[i];
                    region.VertexStart = Vertices.Length;
                    region.Min = new float3(float.MaxValue);
                    region.Max = new float3(float.MinValue);
                    for (int k = region.IndexStart; k < region.IndexStart + region.IndexCount; ++k)
                    {
                        int old = Indices[k];
                        if (LastGroup[old] != i + 1)
                        {
                            LastGroup[old] = i + 1;
                            Remap[old] = Vertices.Length - region.VertexStart;
                            Corner corner = Source[old];
                            region.Min = math.min(region.Min, corner.Position);
                            region.Max = math.max(region.Max, corner.Position);
                            Vertices.Add(corner);
                        }
                        Indices[k] = Remap[old];
                    }
                    region.VertexCount = Vertices.Length - region.VertexStart;
                    Regions[i] = region;
                }
            }
        }

        private static bool Supported(Mesh mesh)
        {
            if (!mesh || !mesh.isReadable || mesh.subMeshCount != 5 || mesh.vertexBufferCount != 1 ||
                mesh.indexFormat != IndexFormat.UInt32 || mesh.GetVertexBufferStride(0) != 36 ||
                mesh.GetVertexAttributeOffset(VertexAttribute.Position) != 0 ||
                mesh.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32 ||
                mesh.GetVertexAttributeDimension(VertexAttribute.Position) != 3 ||
                mesh.GetIndexCount(Detail) < 90000) return false;
            uint start = 0;
            for (int i = 0; i < mesh.subMeshCount; ++i)
            {
                if (mesh.GetTopology(i) != MeshTopology.Triangles || mesh.GetIndexStart(i) != start || mesh.GetBaseVertex(i) != 0)
                    return false;
                start += mesh.GetIndexCount(i);
            }
            return true;
        }

        public static void Build(Transform room, List<Mesh> owned)
        {
            var root = room.Find("Architecture");
            if (!root || !root.TryGetComponent<MeshFilter>(out var filter) || !root.TryGetComponent<MeshRenderer>(out var renderer))
                return;
            var source = filter.sharedMesh;
            if (!Supported(source) || !source.name.StartsWith("CryptMiniMap_",System.StringComparison.Ordinal)) return;
            var materials = renderer.sharedMaterials;
            if (materials.Length != 5 || !materials[Detail] || materials[Detail].shader.name != "Emberdelve/Dungeon Vertex Colour") return;
            using var input = Mesh.AcquireReadOnlyMeshData(source);
            var vertices = input[0].GetVertexData<Corner>();
            var triangles = input[0].GetIndexData<int>();
            if (triangles.Length != source.GetIndexStart(4) + source.GetIndexCount(4)) return;
            using var order = new NativeArray<int>(triangles.Length/3, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            using var cursor = new NativeArray<int>(Groups, Allocator.TempJob);
            using var lastGroup = new NativeArray<int>(vertices.Length, Allocator.TempJob);
            using var remap = new NativeArray<int>(vertices.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            using var indices = new NativeArray<int>(triangles.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            using var output = new NativeList<Corner>(vertices.Length + vertices.Length/8, Allocator.TempJob);
            using var regions = new NativeArray<Region>(Groups, Allocator.TempJob);
            new GroupTriangles
            {
                Source = vertices, Triangles = triangles, Order = order, Cursor = cursor,
                LastGroup = lastGroup, Remap = remap, Indices = indices, Vertices = output, Regions = regions,
                DetailStart = (int)source.GetIndexStart(Detail), DetailEnd = (int)source.GetIndexStart(Detail+1)
            }.Run();

            if (regions[0].IndexCount == triangles.Length) return;
            var layout = source.GetVertexAttributes();
            var data = output.AsArray();
            for (int group = 0; group < Groups; ++group)
            {
                var chunk = regions[group];
                if (chunk.IndexCount == 0) continue;
                var mesh = new Mesh { name = source.name + (group == 0 ? " surfaces" : " detail " + group) };
                owned.Add(mesh);
                mesh.SetVertexBufferParams(chunk.VertexCount, layout);
                mesh.SetVertexBufferData(data, chunk.VertexStart, 0, chunk.VertexCount);
                mesh.SetIndexBufferParams(chunk.IndexCount, IndexFormat.UInt32);
                mesh.SetIndexBufferData(indices, chunk.IndexStart, 0, chunk.IndexCount);
                mesh.subMeshCount = group == 0 ? source.subMeshCount : 1;
                int first = 0;
                for (int s = 0; s < mesh.subMeshCount; ++s)
                {
                    int count = group != 0 ? chunk.IndexCount : (int)source.GetIndexCount(s);
                    // Stable scatter preserves surface order 0,1,2,3,4 even
                    // when only a subset of the detail slot stays in the room.
                    if (group == 0 && s == Detail) count -= triangles.Length - chunk.IndexCount;
                    mesh.SetSubMesh(s, new SubMeshDescriptor(first,count));
                    first += count;
                }
                var bounds = new Bounds();
                bounds.SetMinMax(chunk.Min,chunk.Max);
                mesh.bounds = group == 0 ? source.bounds : bounds;
                mesh.UploadMeshData(true);
                if (group == 0) filter.sharedMesh = mesh;
                else
                {
                    var child = new GameObject(mesh.name) { layer = root.gameObject.layer };
                    child.transform.SetParent(root,false);
                    child.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var piece = child.AddComponent<MeshRenderer>();
                    piece.sharedMaterial = materials[Detail];
                    piece.shadowCastingMode = renderer.shadowCastingMode;
                    piece.receiveShadows = renderer.receiveShadows;
                    piece.renderingLayerMask = renderer.renderingLayerMask;
                    piece.lightProbeUsage = renderer.lightProbeUsage;
                    piece.reflectionProbeUsage = renderer.reflectionProbeUsage;
                    piece.enabled = renderer.enabled;
                }
            }
        }
    }
}
