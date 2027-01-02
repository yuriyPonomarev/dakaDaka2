using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace DakaDaka.CryptDemo
{
    /// <summary>Draws the fullscreen contact shading of floor 1 (CisternMist.shader) under the floor mist. As an ordinary transparent
    /// object it would come after it and darken the mist in front of the stone.</summary>
    internal sealed class ContactShadingPass : ScriptableRenderPass
    {
        private readonly Mesh quad;
        private readonly Renderer source;
        private readonly MaterialPropertyBlock values = new();

        /// <param name="source">The quad of the scene. Its material and values are used, it is not drawn itself.</param>
        public ContactShadingPass(Renderer source)
        {
            this.source = source;
            quad = source.GetComponent<MeshFilter>().sharedMesh;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents - 1;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        private sealed class Data
        {
            public Mesh Quad;
            public Material Material;
            public MaterialPropertyBlock Values;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (!source || !resources.cameraDepthTexture.IsValid()) return;
            source.GetPropertyBlock(values);
            using var builder = graph.AddRasterRenderPass<Data>("Contact shading", out var data);
            data.Quad = quad;
            data.Material = source.sharedMaterial;
            data.Values = values;
            builder.UseTexture(resources.cameraDepthTexture);
            builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
            builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) => ctx.cmd.DrawMesh(d.Quad, Matrix4x4.identity, d.Material, 0, 0, d.Values));
        }
    }
}
