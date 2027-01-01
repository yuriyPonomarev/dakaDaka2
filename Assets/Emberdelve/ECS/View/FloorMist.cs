using System.Collections.Generic;
using Emberdelve.Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Emberdelve.View
{
    /// <summary>
    /// Mist lying on the crypt floors: low and dense in the middle of a room, taller and thinner along the walls,
    /// creeping up around props. It covers the main floor and the pits, a little higher there, runs down the stairs into them in a thin layer
    /// and rolls about half a metre down over open edges (<see cref="MistGround"/>). Galleries and the stairs up to them stay bare. It is the only fog of the raid floors. The J panel sets its <see cref="Amount"/>.
    /// </summary>
    public sealed class FloorMist : MonoBehaviour
    {
        /// <summary>How strongly lamps light the mist.</summary>
        public float Glow = .06f;

        /// <summary>Neutral grey with a trace of warmth. A cooler grey reads as blue next to the torches.</summary>
        public Color Tint = new Color(.29f, .282f, .268f);
        /// <summary>Share of the density the player keeps in the J panel. At 0 nothing is drawn.</summary>
        public float Amount = 1f;
        /// <summary>Density per metre at the floor.</summary>
        public float Density = .5f;
        /// <summary>How many times denser it is on the tiers below the main floor.</summary>
        public float Deep = 1f;
        /// <summary>Typical height of the layer in metres. It is lower in the middle of a room and higher along the walls.</summary>
        public float Height = .33f;
        /// <summary>0 is an even layer. 1 tears it into drifting banks with tongues and gaps, without a straight top edge.</summary>
        public float Ragged = 1f;
        /// <summary>Share of the light behind the mist that it picks up, so it glows near lamps and stays dark in corners.</summary>
        public float Pickup = .45f;

        private static readonly int TintId = Shader.PropertyToID("_MistTint"), ShapeId = Shader.PropertyToID("_MistShape"),
            NoiseId = Shader.PropertyToID("_MistNoise"), MapId = Shader.PropertyToID("_MistMap"),
            RoomId = Shader.PropertyToID("_MistRoom"), GroundId = Shader.PropertyToID("_MistGround"),
            LightId = Shader.PropertyToID("_MistLight"),
            FloorId = Shader.PropertyToID("_MistFloor"), BanksId = Shader.PropertyToID("_MistBanks"), GlowId = Shader.PropertyToID("_MistGlow"),
            StepsId = Shader.PropertyToID("_MistSteps"), DepthId = Shader.PropertyToID("_MistDepth"),
            PictureId = Shader.PropertyToID("_MistPicture"), PickupId = Shader.PropertyToID("_MistPickup"), ScreenId = Shader.PropertyToID("_MistScreen");
        private Camera eye;
        private Pass pass;

        /// <summary>Fixed time for recordings that are slower than real time. Null in the game.</summary>
        public float? Clock;

        private const int MapSize = 256;
        private Color32[] map;
        private Texture2D mapTexture;
        private float2 origin;
        private float size;
        private bool dirty;
        private MistGround ground;

        /// <summary>Tiers, stairs and edges of this level.</summary>
        public MistGround Ground => ground;

        /// <summary>Reads the floors and walls of a new level from the collision of its rooms. Runs once per level.</summary>
        public void Lay(Camera camera, NavGrid grid, NativeArray<MistGround.Room> rooms)
        {
            eye = camera;
            ground?.Release();
            ground = new MistGround(grid, rooms);
            origin = ground.Origin;
            size = grid.Width * grid.Pitch;
            map = new Color32[MapSize * MapSize];
            using (var pixels = new NativeArray<Color32>(map.Length, Allocator.TempJob))
            {
                new Lowered { WallGap = ground.WallGap, Base = ground.Base, Pixels = pixels }.Schedule(map.Length, 1024).Complete();
                pixels.CopyTo(map);
            }
            lampLight = new NativeArray<float4>(map.Length, Allocator.Persistent);
            lightPixels = new NativeArray<half4>(map.Length, Allocator.Persistent);
            dirty = true;
        }

        // r walls nearby. b lowered floors, which gather mist: over about a metre, so that no step shows as a line in it. The pits always do.
        [BurstCompile]
        private struct Lowered : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float> WallGap, Base;
            [WriteOnly] public NativeArray<Color32> Pixels;

            public void Execute(int i)
            {
                const int fine = MistGround.Size / MapSize, reach = 4;
                int u = i % MapSize, v = i / MapSize;
                float sum = 0, all = 0;
                for (int dv = -reach; dv <= reach; ++dv)
                    for (int du = -reach; du <= reach; ++du)
                    {
                        int x = u + du, z = v + dv;
                        float near = reach + 1 - math.length(new float2(du, dv));
                        if (near <= 0 || x < 0 || z < 0 || x >= MapSize || z >= MapSize) continue;
                        float height = Base[z * fine * MistGround.Size + x * fine];
                        if (height < -1.5f) continue;
                        all += near;
                        sum += near * math.smoothstep(.1f, .6f, -height);
                    }
                Pixels[i] = new Color32((byte)(255 * (1 - math.smoothstep(1f, 6.5f, WallGap[v * fine * MistGround.Size + u * fine]))), 0, all > 0 ? (byte)(255 * sum / all) : (byte)0, 255);
            }
        }

        /// <summary>Marks the props of a room, or one prop, so that the mist creeps up around them.</summary>
        public void Wrap(Transform source, Matrix4x4 toWorld)
        {
            foreach (var filter in source.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (!mesh) continue;
                var place = toWorld * filter.transform.localToWorldMatrix;
                Vector3 middle = place.MultiplyPoint3x4(mesh.bounds.center), half = mesh.bounds.extents, reach = Vector3.zero;
                for (int axis = 0; axis < 3; ++axis)
                {
                    Vector3 side = place.GetColumn(axis) * half[axis];
                    reach += new Vector3(Mathf.Abs(side.x), Mathf.Abs(side.y), Mathf.Abs(side.z));
                }
                Mark(middle - reach, middle + reach);
            }
        }

        public void Mark(Vector3 low, Vector3 high)
        {
            const float margin = .8f;
            if (map == null || high.x - low.x > 6 || high.z - low.z > 6) return;
            float2 from = (new float2(low.x, low.z) - origin) / size, to = (new float2(high.x, high.z) - origin) / size;
            int2 middle = (int2)((from + to) * .5f * MapSize);
            if (math.any(middle < 0 | middle >= MapSize)) return;
            // Nothing creeps up around the props of a gallery.
            float floor = ground.Under(low);
            int column = ground.Column(new float2(low.x + high.x, low.z + high.z) * .5f);
            if (ground.Bare[column] && floor > ground.Base[column] + .5f) return;
            // Slabs under the feet, hanging lamps and full-height masonry are not props.
            float height = high.y - floor;
            if (height < .18f || height > 2.4f || low.y - floor > .6f) return;
            float texel = size / MapSize;
            int2 first = math.clamp((int2)math.floor(from * MapSize - margin / texel), 0, MapSize - 1);
            int2 last = math.clamp((int2)math.ceil(to * MapSize + margin / texel), 0, MapSize - 1);
            for (int v = first.y; v <= last.y; ++v)
                for (int u = first.x; u <= last.x; ++u)
                {
                    float2 at = origin + (new float2(u, v) + .5f) * texel;
                    float2 outside = math.max(math.max(new float2(low.x, low.z) - at, at - new float2(high.x, high.z)), 0);
                    float near = 1 - math.saturate(math.length(outside) / margin);
                    byte mark = (byte)(255 * near * near * math.saturate(height / 1.1f));
                    ref var cell = ref map[v * MapSize + u];
                    if (mark > cell.g) cell.g = mark;
                }
            dirty = true;
        }

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;
        private void OnDestroy()
        {
            shining.Complete();
            pass?.Dispose();
            CoreUtils.Destroy(mapTexture);
            CoreUtils.Destroy(lightTexture);
            if (lampLight.IsCreated) { lampLight.Dispose(); lightPixels.Dispose(); }
            ground?.Release();
        }

        private void Draw(ScriptableRenderContext context, Camera camera)
        {
            // The inventory portrait and other helper cameras stay clear.
            if (map == null || camera != eye || Density * Amount <= 0) return;
            pass ??= new Pass();
            if (pass.Material == null) return;
            if (dirty)
            {
                if (!mapTexture)
                    mapTexture = new Texture2D(MapSize, MapSize, TextureFormat.RGBA32, false, true)
                        { name = "Floor mist map", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                mapTexture.SetPixels32(map);
                mapTexture.Apply(false);
                dirty = false;
            }
            BakeLamps();
            var tint = Tint.linear;
            tint.a = Pickup;
            pass.Material.SetColor(TintId, tint);
            pass.Material.SetVector(ShapeId, new Vector4(Density * Amount, Mathf.Max(.05f, Height), Mathf.Clamp01(Ragged), Mathf.Max(1, Deep)));
            pass.Material.SetTexture(MapId, mapTexture);
            pass.Material.SetTexture(LightId, lightTexture ? lightTexture : Texture2D.blackTexture);
            pass.Material.SetVector(RoomId, new Vector4(origin.x, origin.y, 1 / size, Clock ?? Time.time));
            pass.Material.SetTexture(FloorId, ground.Map);
            pass.Material.SetVector(GroundId, ground.Span);
            pass.Material.SetTexture(StepsId, ground.Steps);
            pass.Flow = ground.Flow;
            pass.Falls = ground.Falls;
            pass.Pits = ground.Span.z <= ground.Span.w;
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        private sealed class Lamp
        {
            public Light Source;
            public Emberdelve.Interaction.ISceneLight Switch;
            public int Ready;
            public bool Baked, Out, Looked;
            public Vector3 Place;
            public float Range;
            public Color Power;
        }
        private readonly List<Lamp> lamps = new();
        private NativeArray<float4> lampLight;
        private NativeArray<half4> lightPixels;
        private JobHandle shining;
        private bool shines;
        private Texture2D lightTexture;

        /// <summary>Lets the lamps of a room, or one lamp, light the mist. Their light is stored in a map of the whole floor,
        /// so no lamp switches on as the camera comes closer.</summary>
        public void Kindle(Transform source)
        {
            // Sconces move to their wall in their first frames.
            foreach (var lamp in source.GetComponentsInChildren<Light>(true))
                if (lamp.type == LightType.Point) lamps.Add(new Lamp { Source = lamp, Ready = Time.frameCount + 3 });
        }

        /// <summary>A broken lamp no longer lights the mist.</summary>
        public void Douse(Transform source)
        {
            foreach (var lamp in lamps) if (!lamp.Out && lamp.Source && lamp.Source.transform.IsChildOf(source)) lamp.Out = true;
        }

        private void BakeLamps()
        {
            if (map == null) return;
            if (shines)
            {
                if (!shining.IsCompleted) return;
                shining.Complete();
                shines = false;
                if (!lightTexture)
                    lightTexture = new Texture2D(MapSize, MapSize, TextureFormat.RGBAHalf, false, true)
                        { name = "Floor mist light", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                lightTexture.SetPixelData(lightPixels, 0);
                lightTexture.Apply(false);
            }
            // A quarter of the lamps a frame: nobody sees that the mist follows a lamp some frames later.
            const int turns = 4, budget = 16;
            NativeList<Beam> beams = default;
            for (int i = Time.frameCount % turns; i < lamps.Count; i += turns)
            {
                var lamp = lamps[i];
                if (Time.frameCount < lamp.Ready) continue;
                if (!lamp.Looked && lamp.Source)
                {
                    lamp.Switch = lamp.Source.GetComponentInChildren<Emberdelve.Interaction.ISceneLight>(true);
                    lamp.Looked = true;
                }
                bool burns = lamp.Source && !lamp.Out && (!(lamp.Switch is Component own) || !own || lamp.Switch.IsLit);
                if (burns == lamp.Baked) continue;
                if (burns)
                {
                    lamp.Place = lamp.Source.transform.position;
                    lamp.Range = lamp.Source.range;
                    lamp.Power = lamp.Source.color.linear * (lamp.Source.intensity * Glow);
                }
                if (!beams.IsCreated) beams = new NativeList<Beam>(budget, Allocator.TempJob);
                beams.Add(new Beam { Place = lamp.Place, Range = lamp.Range, Power = (Vector4)lamp.Power * (burns ? 1 : -1) });
                lamp.Baked = burns;
                if (beams.Length == budget) break;
            }
            if (!beams.IsCreated) return;
            shining = new Shine { Beams = beams, Wall = ground.Wall, Base = ground.Base, Origin = origin, Size = size, Light = lampLight, Pixels = lightPixels }.Schedule();
            beams.Dispose(shining);
            shines = true;
        }

        private struct Beam
        {
            public float3 Place;
            public float Range;
            public float4 Power;
        }

        // Adds the light the lamps throw on the layer. Walls stop it.
        [BurstCompile]
        private struct Shine : IJob
        {
            [ReadOnly] public NativeList<Beam> Beams;
            [ReadOnly] public NativeArray<bool> Wall;
            [ReadOnly] public NativeArray<float> Base;
            public float2 Origin;
            public float Size;
            public NativeArray<float4> Light;
            [WriteOnly] public NativeArray<half4> Pixels;

            private int Column(float2 at)
            {
                int2 c = math.clamp((int2)math.floor((at - Origin) / (Size / MistGround.Size)), 0, MistGround.Size - 1);
                return c.y * MistGround.Size + c.x;
            }

            public void Execute()
            {
                foreach (var lamp in Beams) Add(lamp);
                for (int i = 0; i < Light.Length; ++i) Pixels[i] = new half4(Light[i]);
            }

            private void Add(Beam lamp)
            {
                // Half a metre finds every wall and keeps a wide lamp cheap.
                float texel = Size / MapSize, pitch = .5f, gap = float.MaxValue;
                float2 place = lamp.Place.xz, open = place;
                // A sconce hangs inside its wall cell. Its light starts from the free cell in front.
                for (int z = -5; z <= 5; ++z)
                    for (int x = -5; x <= 5; ++x)
                    {
                        float2 at = Origin + (math.floor((place - Origin) / pitch) + new float2(x, z) + .5f) * pitch;
                        if (Wall[Column(at)] || math.distancesq(at, place) >= gap) continue;
                        gap = math.distancesq(at, place);
                        open = at;
                    }
                int2 first = math.clamp((int2)((place - lamp.Range - Origin) / texel), 0, MapSize - 1);
                int2 last = math.clamp((int2)((place + lamp.Range - Origin) / texel), 0, MapSize - 1);
                for (int v = first.y; v <= last.y; ++v)
                    for (int u = first.x; u <= last.x; ++u)
                    {
                        float2 at = Origin + (new float2(u, v) + .5f) * texel;
                        float rise = Base[Column(at)] + .25f - lamp.Place.y;
                        float dd = math.distancesq(at, place) + rise * rise, window = 1 - dd / (lamp.Range * lamp.Range);
                        if (window <= 0) continue;
                        int steps = (int)(math.distance(at, open) / pitch) + 1;
                        bool shaded = false;
                        for (int k = 1; k < steps && !shaded; ++k) shaded = Wall[Column(math.lerp(open, at, k / (float)steps))];
                        if (!shaded) Light[v * MapSize + u] += lamp.Power * (window * window / (dd + .6f));
                    }
            }
        }

        private sealed class Pass : ScriptableRenderPass
        {
            private const int NoiseSize = 64;
            public Mesh Flow, Falls;
            public bool Pits;
            public readonly Material Material;
            private readonly Texture2D noise;
            private readonly GraphicsBuffer grid;

            public Pass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                ConfigureInput(ScriptableRenderPassInput.Depth);
                var shader = Resources.Load<Shader>("Emberdelve/FloorMist");
                if (shader == null) return;
                Material = CoreUtils.CreateEngineMaterial(shader);
                noise = new Texture2D(NoiseSize, NoiseSize, TextureFormat.R8, false, true)
                    { name = "Floor mist noise", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
                var lattice = new byte[NoiseSize * NoiseSize];
                new System.Random(7).NextBytes(lattice);
                noise.SetPixelData(lattice, 0);
                noise.Apply(false, true);
                Material.SetTexture(NoiseId, noise);
                var corners = new ushort[Cells * Cells * 6];
                for (int i = 0, n = 0; i < Cells * Cells; ++i)
                {
                    int at = i / Cells * (Cells + 1) + i % Cells;
                    foreach (int corner in new[] { at, at + 1, at + Cells + 1, at + Cells + 1, at + 1, at + Cells + 2 }) corners[n++] = (ushort)corner;
                }
                grid = new GraphicsBuffer(GraphicsBuffer.Target.Index, corners.Length, sizeof(ushort));
                grid.SetData(corners);
            }

            public void Dispose()
            {
                CoreUtils.Destroy(Material);
                CoreUtils.Destroy(noise);
                grid?.Dispose();
            }

            private sealed class Data
            {
                public Material Material;
                public Mesh Flow, Falls;
                public GraphicsBuffer Grid;
                public bool Pits;
                public Vector4 Screen;
                public TextureHandle Banks, Glow, Depth, Picture, Pickup;
            }

            private const int Cells = 40; // as in the shader, like the sheets below
            // Eighteen centimetres a texel. The finest wisps are half a metre wide.
            private const int DriftSize = 512;

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (!resources.cameraDepthTexture.IsValid()) return;
                var size = new TextureDesc(DriftSize, DriftSize) { name = "Floor mist banks", colorFormat = GraphicsFormat.R16G16B16A16_SFloat, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var banks = graph.CreateTexture(size);
                size.name = "Floor mist glow";
                var glow = graph.CreateTexture(size);
                using (var drift = graph.AddRasterRenderPass<Data>("Floor mist drift", out var maps))
                {
                    maps.Material = Material;
                    drift.SetRenderAttachment(banks, 0, AccessFlags.WriteAll);
                    drift.SetRenderAttachment(glow, 1, AccessFlags.WriteAll);
                    drift.SetRenderFunc(static (Data d, RasterGraphContext ctx) => ctx.cmd.DrawProcedural(Matrix4x4.identity, d.Material, 4, MeshTopology.Triangles, 3));
                }

                var screen = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
                var half = new TextureDesc((screen.width + 1) / 2, (screen.height + 1) / 2)
                    { name = "Floor mist depth", colorFormat = GraphicsFormat.R32_SFloat, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var sizes = new Vector4(screen.width, screen.height, half.width, half.height);
                var depth = graph.CreateTexture(half);
                using (var pick = graph.AddRasterRenderPass<Data>("Floor mist depth", out var data))
                {
                    data.Material = Material;
                    data.Screen = sizes;
                    pick.AllowGlobalStateModification(true);
                    pick.UseTexture(resources.cameraDepthTexture);
                    pick.SetRenderAttachment(depth, 0, AccessFlags.WriteAll);
                    pick.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.SetGlobalVector(ScreenId, d.Screen);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.Material, 5, MeshTopology.Triangles, 3);
                    });
                }

                half.name = "Floor mist picture";
                half.colorFormat = GraphicsFormat.R16G16B16A16_SFloat;
                half.filterMode = FilterMode.Bilinear;
                half.clearBuffer = true;
                half.clearColor = new Color(0, 0, 0, 1);
                var picture = graph.CreateTexture(half);
                half.name = "Floor mist pickup";
                half.colorFormat = GraphicsFormat.R16_SFloat;
                half.clearColor = Color.clear;
                var pickup = graph.CreateTexture(half);
                using (var mist = graph.AddRasterRenderPass<Data>("Floor mist", out var data))
                {
                    data.Banks = banks;
                    data.Glow = glow;
                    data.Depth = depth;
                    data.Material = Material;
                    data.Flow = Flow;
                    data.Falls = Falls;
                    data.Pits = Pits;
                    data.Grid = grid;
                    mist.UseTexture(banks);
                    mist.UseTexture(glow);
                    mist.UseTexture(depth);
                    mist.AllowGlobalStateModification(true);
                    mist.SetRenderAttachment(picture, 0);
                    mist.SetRenderAttachment(pickup, 1);
                    mist.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.SetGlobalTexture(BanksId, d.Banks);
                        ctx.cmd.SetGlobalTexture(GlowId, d.Glow);
                        ctx.cmd.SetGlobalTexture(DepthId, d.Depth);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.Material, 0, MeshTopology.Triangles, 3);
                        // 7 sheets for the main floor and 4 for the pits, if there are any.
                        ctx.cmd.DrawProcedural(d.Grid, Matrix4x4.identity, d.Material, 1, MeshTopology.Triangles, Cells * Cells * 6, d.Pits ? 7 + 4 : 7);
                        if (d.Flow.vertexCount > 0) ctx.cmd.DrawMesh(d.Flow, Matrix4x4.identity, d.Material, 0, 2);
                        if (d.Falls.vertexCount > 0) ctx.cmd.DrawMesh(d.Falls, Matrix4x4.identity, d.Material, 0, 3);
                    });
                }

                using (var over = graph.AddRasterRenderPass<Data>("Floor mist over the scene", out var data))
                {
                    data.Material = Material;
                    data.Depth = depth;
                    data.Picture = picture;
                    data.Pickup = pickup;
                    data.Screen = sizes;
                    over.UseTexture(depth);
                    over.UseTexture(picture);
                    over.UseTexture(pickup);
                    over.UseTexture(resources.cameraDepthTexture);
                    over.AllowGlobalStateModification(true);
                    over.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    over.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.SetGlobalVector(ScreenId, d.Screen);
                        ctx.cmd.SetGlobalTexture(DepthId, d.Depth);
                        ctx.cmd.SetGlobalTexture(PictureId, d.Picture);
                        ctx.cmd.SetGlobalTexture(PickupId, d.Pickup);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.Material, 6, MeshTopology.Triangles, 3);
                    });
                }
            }
        }
    }
}
