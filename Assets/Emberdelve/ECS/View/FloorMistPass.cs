using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Emberdelve.View
{
    /// <summary>Draws the floor mist (FloorMist.shader) into a picture of half the width and height and lays it over the scene.</summary>
    internal sealed class FloorMistPass : ScriptableRenderPass
    {
        /// <summary>The passes of the shader, in its order.</summary>
        internal enum Stage { Body, Sheets, Stairs, Falls, Drift, Depth, Over }

#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
        /// <summary>Only this part of the mist, to see what it adds. Null in the game.</summary>
        internal Stage? ReviewPart;
        private bool Draws(Stage part) => ReviewPart == null || ReviewPart == part;
#else
        private static bool Draws(Stage part) => true;
#endif

        // The same numbers stand in the shader: CELLS, SHEETS, PIT_SHEETS and NOISE_SIZE.
        private const int Cells = 40, Sheets = 7, PitSheets = 4, NoiseSize = 64;
        /// <summary>Texels of the drifting banks, eighteen centimetres each. The finest wisps are half a metre wide.</summary>
        private const int DriftSize = 512;

        private static readonly int TintId = Shader.PropertyToID("_MistTint"), ShapeId = Shader.PropertyToID("_MistShape"),
            RoomId = Shader.PropertyToID("_MistRoom"), GroundId = Shader.PropertyToID("_MistGround"),
            NoiseId = Shader.PropertyToID("_MistNoise"), MapId = Shader.PropertyToID("_MistMap"), LightId = Shader.PropertyToID("_MistLight"),
            HeatId = Shader.PropertyToID("_MistHeat"),
            FloorId = Shader.PropertyToID("_MistFloor"), StepsId = Shader.PropertyToID("_MistSteps"),
            BanksId = Shader.PropertyToID("_MistBanks"), GlowId = Shader.PropertyToID("_MistGlow"), DepthId = Shader.PropertyToID("_MistDepth"),
            PictureId = Shader.PropertyToID("_MistPicture"), PickupId = Shader.PropertyToID("_MistPickup"), ScreenId = Shader.PropertyToID("_MistScreen");

        private readonly Material material;
        private readonly Texture2D noise;
        private readonly GraphicsBuffer grid;
        private Mesh flow, falls;
        private bool pits;

        public FloorMistPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            var shader = Resources.Load<Shader>("Emberdelve/FloorMist");
            if (!shader)
            {
                Debug.LogError("Missing floor mist shader");
                return;
            }
            material = CoreUtils.CreateEngineMaterial(shader);
            noise = BuildNoise();
            material.SetTexture(NoiseId, noise);
            grid = BuildGrid();
        }

        public void Release()
        {
            CoreUtils.Destroy(material);
            CoreUtils.Destroy(noise);
            grid?.Dispose();
        }

        private static Texture2D BuildNoise()
        {
            var texture = new Texture2D(NoiseSize, NoiseSize, TextureFormat.R8, false, true)
                { name = "Floor mist noise", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
            var lattice = new byte[NoiseSize * NoiseSize];
            new System.Random(7).NextBytes(lattice);
            texture.SetPixelData(lattice, 0);
            texture.Apply(false, true);
            return texture;
        }

        // Two triangles for every cell of a sheet.
        private static GraphicsBuffer BuildGrid()
        {
            var corners = new ushort[Cells * Cells * 6];
            for (int i = 0, n = 0; i < Cells * Cells; ++i)
            {
                int at = i / Cells * (Cells + 1) + i % Cells;
                foreach (int corner in new[] { at, at + 1, at + Cells + 1, at + Cells + 1, at + 1, at + Cells + 2 }) corners[n++] = (ushort)corner;
            }
            var buffer = new GraphicsBuffer(GraphicsBuffer.Target.Index, corners.Length, sizeof(ushort));
            buffer.SetData(corners);
            return buffer;
        }

        /// <summary>Hands the shader what it needs for the next picture. False if there is no shader.</summary>
        /// <param name="tint">a: share of the light behind the mist that it picks up.</param>
        /// <param name="shape">Density, height, raggedness, and how many times denser it is below the main floor.</param>
        public bool Prepare(MistGround ground, Texture props, Texture lamps, Texture heat, Color tint, Vector4 shape, float clock)
        {
            if (!material) return false;
            material.SetColor(TintId, tint);
            material.SetVector(ShapeId, shape);
            material.SetVector(RoomId, new Vector4(ground.Origin.x, ground.Origin.y, 1 / ground.Width, clock));
            material.SetVector(GroundId, ground.Span);
            material.SetTexture(MapId, props);
            material.SetTexture(LightId, lamps);
            material.SetTexture(HeatId, heat);
            material.SetTexture(FloorId, ground.Map);
            material.SetTexture(StepsId, ground.Steps);
            flow = ground.Flow;
            falls = ground.Falls;
            pits = ground.HasPits;
            return true;
        }

        private sealed class Data
        {
            public Material Material;
            public Mesh FlowMesh, FallsMesh;
            public GraphicsBuffer Grid;
            public int SheetCount;
            public bool Body, Stairs, Falls;
            public Vector4 Screen;
            public TextureHandle Banks, Glow, Depth, Picture, Pickup;
        }

        private static void FullScreen(RasterCommandBuffer cmd, Material material, Stage stage) =>
            cmd.DrawProcedural(Matrix4x4.identity, material, (int)stage, MeshTopology.Triangles, 3);

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (!resources.cameraDepthTexture.IsValid()) return;
            var screen = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
            var half = new TextureDesc((screen.width + 1) / 2, (screen.height + 1) / 2);
            var sizes = new Vector4(screen.width, screen.height, half.width, half.height);
            var (banks, glow) = DrawDrift(graph);
            var depth = PickDepth(graph, resources.cameraDepthTexture, half, sizes);
            var (picture, pickup) = DrawMist(graph, banks, glow, depth, half);
            LayOver(graph, resources, picture, pickup, depth, sizes);
        }

        // The drifting banks and the lamp light on them, two maps of the whole floor.
        private (TextureHandle Banks, TextureHandle Glow) DrawDrift(RenderGraph graph)
        {
            var desc = new TextureDesc(DriftSize, DriftSize)
                { name = "Floor mist banks", colorFormat = GraphicsFormat.R16G16B16A16_SFloat, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var banks = graph.CreateTexture(desc);
            desc.name = "Floor mist glow";
            var glow = graph.CreateTexture(desc);
            using var builder = graph.AddRasterRenderPass<Data>("Floor mist drift", out var data);
            data.Material = material;
            builder.SetRenderAttachment(banks, 0, AccessFlags.WriteAll);
            builder.SetRenderAttachment(glow, 1, AccessFlags.WriteAll);
            builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) => FullScreen(ctx.cmd, d.Material, Stage.Drift));
            return (banks, glow);
        }

        private TextureHandle PickDepth(RenderGraph graph, TextureHandle scene, TextureDesc half, Vector4 sizes)
        {
            half.name = "Floor mist depth";
            half.colorFormat = GraphicsFormat.R32_SFloat;
            half.filterMode = FilterMode.Point;
            half.wrapMode = TextureWrapMode.Clamp;
            var depth = graph.CreateTexture(half);
            using var builder = graph.AddRasterRenderPass<Data>("Floor mist depth", out var data);
            data.Material = material;
            data.Screen = sizes;
            builder.AllowGlobalStateModification(true);
            builder.UseTexture(scene);
            builder.SetRenderAttachment(depth, 0, AccessFlags.WriteAll);
            builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
            {
                ctx.cmd.SetGlobalVector(ScreenId, d.Screen);
                FullScreen(ctx.cmd, d.Material, Stage.Depth);
            });
            return depth;
        }

        // Picture: light of the mist and the share of the scene left uncovered. Pickup: the share it takes its colour from.
        private (TextureHandle Picture, TextureHandle Pickup) DrawMist(RenderGraph graph, TextureHandle banks, TextureHandle glow, TextureHandle depth, TextureDesc half)
        {
            half.name = "Floor mist picture";
            half.colorFormat = GraphicsFormat.R16G16B16A16_SFloat;
            half.filterMode = FilterMode.Bilinear;
            half.wrapMode = TextureWrapMode.Clamp;
            half.clearBuffer = true;
            half.clearColor = new Color(0, 0, 0, 1);
            var picture = graph.CreateTexture(half);
            half.name = "Floor mist pickup";
            half.colorFormat = GraphicsFormat.R16_SFloat;
            half.clearColor = Color.clear;
            var pickup = graph.CreateTexture(half);
            using var builder = graph.AddRasterRenderPass<Data>("Floor mist", out var data);
            data.Banks = banks;
            data.Glow = glow;
            data.Depth = depth;
            data.Material = material;
            data.FlowMesh = flow;
            data.FallsMesh = falls;
            data.SheetCount = !Draws(Stage.Sheets) ? 0 : pits ? Sheets + PitSheets : Sheets;
            data.Body = Draws(Stage.Body);
            data.Stairs = flow.vertexCount > 0 && Draws(Stage.Stairs);
            data.Falls = falls.vertexCount > 0 && Draws(Stage.Falls);
            data.Grid = grid;
            builder.UseTexture(banks);
            builder.UseTexture(glow);
            builder.UseTexture(depth);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderAttachment(picture, 0);
            builder.SetRenderAttachment(pickup, 1);
            builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
            {
                ctx.cmd.SetGlobalTexture(BanksId, d.Banks);
                ctx.cmd.SetGlobalTexture(GlowId, d.Glow);
                ctx.cmd.SetGlobalTexture(DepthId, d.Depth);
                if (d.Body) FullScreen(ctx.cmd, d.Material, Stage.Body);
                if (d.SheetCount > 0) ctx.cmd.DrawProcedural(d.Grid, Matrix4x4.identity, d.Material, (int)Stage.Sheets, MeshTopology.Triangles, Cells * Cells * 6, d.SheetCount);
                if (d.Stairs) ctx.cmd.DrawMesh(d.FlowMesh, Matrix4x4.identity, d.Material, 0, (int)Stage.Stairs);
                if (d.Falls) ctx.cmd.DrawMesh(d.FallsMesh, Matrix4x4.identity, d.Material, 0, (int)Stage.Falls);
            });
            return (picture, pickup);
        }

        private void LayOver(RenderGraph graph, UniversalResourceData resources, TextureHandle picture, TextureHandle pickup, TextureHandle depth, Vector4 sizes)
        {
            using var builder = graph.AddRasterRenderPass<Data>("Floor mist over the scene", out var data);
            data.Material = material;
            data.Depth = depth;
            data.Picture = picture;
            data.Pickup = pickup;
            data.Screen = sizes;
            builder.UseTexture(depth);
            builder.UseTexture(picture);
            builder.UseTexture(pickup);
            builder.UseTexture(resources.cameraDepthTexture);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
            builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
            {
                ctx.cmd.SetGlobalVector(ScreenId, d.Screen);
                ctx.cmd.SetGlobalTexture(DepthId, d.Depth);
                ctx.cmd.SetGlobalTexture(PictureId, d.Picture);
                ctx.cmd.SetGlobalTexture(PickupId, d.Pickup);
                FullScreen(ctx.cmd, d.Material, Stage.Over);
            });
        }
    }
}
