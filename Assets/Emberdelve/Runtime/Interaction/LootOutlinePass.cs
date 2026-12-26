using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Emberdelve.Interaction
{
    // A chest model may be a sibling of its collider. A corpse trigger can be a separate object entirely.
    public interface ILootOutlineTarget
    {
        Transform LootVisual { get; }
    }

    internal sealed class LootOutlinePass : ScriptableRenderPass
    {
        private readonly Material _material;
        private readonly List<Renderer> _parts = new();
        private Transform _root;

        public LootOutlinePass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            var shader = Resources.Load<Shader>("Emberdelve/LootOutline");
            if (shader != null) _material = CoreUtils.CreateEngineMaterial(shader);
        }

        public void Dispose() => CoreUtils.Destroy(_material);

        public void Enqueue(Camera camera, Transform root)
        {
            if (_material == null || root == null || !root.gameObject.activeInHierarchy) return;
            if (root != _root)
            {
                _root = root;
                root.GetComponentsInChildren(true, _parts);
            }
            if (_parts.Count > 0) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
        }

        private sealed class MaskData
        {
            public List<Renderer> Parts;
            public int Layers;
            public Material Material;
        }

        private sealed class EdgeData
        {
            public TextureHandle Mask;
            public Material Material;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            var desc = graph.GetTextureDesc(resources.activeColorTexture);
            desc.name = "Visible loot";
            desc.format = GraphicsFormat.R8G8_UNorm;
            desc.clearBuffer = true;
            desc.clearColor = Color.clear;
            var mask = graph.CreateTexture(desc);

            // One mask for all parts so lid seams and equipment intersections stay unlit.
            using (var builder = graph.AddRasterRenderPass<MaskData>("Loot silhouette", out var data))
            {
                data.Parts = _parts;
                data.Layers = frame.Get<UniversalCameraData>().camera.cullingMask;
                data.Material = _material;
                builder.SetRenderAttachment(mask, 0);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                builder.SetRenderFunc(static (MaskData pass, RasterGraphContext ctx) =>
                {
                    foreach (var part in pass.Parts)
                    {
                        if (part == null || !part.enabled || part.forceRenderingOff || !part.gameObject.activeInHierarchy ||
                            part.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                            (pass.Layers & (1 << part.gameObject.layer)) == 0) continue;

                        Mesh mesh = part is SkinnedMeshRenderer skin ? skin.sharedMesh :
                            part is MeshRenderer && part.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                        if (mesh == null) continue;
                        for (int i = 0; i < mesh.subMeshCount; ++i)
                        {
                            ctx.cmd.DrawRenderer(part, pass.Material, i, 0); // visible pixels
                            ctx.cmd.DrawRenderer(part, pass.Material, i, 1); // exclude occluders inside the silhouette
                        }
                    }
                });
            }

            using (var builder = graph.AddRasterRenderPass<EdgeData>("Loot outline", out var data))
            {
                data.Mask = mask;
                data.Material = _material;
                builder.UseTexture(mask);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (EdgeData pass, RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd, pass.Mask, new Vector4(1, 1, 0, 0), pass.Material, 2));
            }
        }
    }
}
