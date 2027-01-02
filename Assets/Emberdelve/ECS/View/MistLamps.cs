using System.Collections.Generic;
using Emberdelve.Level;
using Emberdelve.Feedback;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.View
{
    /// <summary>The light of the lamps of the rooms on the floor mist, and the heat of the fires among them, which dries it up. Both are
    /// stored in maps of the whole floor, so no lamp switches on as the camera comes closer. Walls of the rooms stop them, doors and plugs
    /// do not. Light has one value per spot, for the floor in <see cref="MistGround.Floor"/>: where two tiers lie over each other, both take
    /// the light of that one. Heat is kept for both. A worker thread adds and takes away single lamps.</summary>
    internal sealed class MistLamps
    {
        private const int Size = MistGround.MapSize;
        /// <summary>How strongly lamps light the mist.</summary>
        private const float Glow = .06f;
        /// <summary>How strongly a full fire dries the mist up: e to the power of minus this is left right at the flame.</summary>
        private const float Drying = 3;
        /// <summary>A lamp this bright is a full fire. Candles do little.</summary>
        private const float FullFire = 3;
        /// <summary>How far the heat reaches, as a share of the range of the light, and its limits in metres.</summary>
        private const float HeatShare = .3f, ShortestHeat = 1.2f, LongestHeat = 3.2f;
        /// <summary>Sconces move to their wall in their first frames.</summary>
        private const int SettlingFrames = 3;
        /// <summary>A quarter of the lamps is looked at per frame: nobody sees that the mist follows a lamp some frames later.</summary>
        private const int Turns = 4;
        /// <summary>Most lamps one job works on.</summary>
        private const int Batch = 16;

        private sealed class Lamp
        {
            public Light Source;
            public int Ready;
            public bool Lit = true;
            /// <summary>The light that is in the map now, to take away the same amount later.</summary>
            public bool Baked;
            public Beam Beam;
        }

        private readonly MistGround ground;
        private readonly List<Lamp> lamps = new();
        private readonly Texture2D texture, heatTexture;
        private NativeArray<float4> light;
        private NativeArray<half4> pixels;
        private NativeArray<float2> heat;
        private NativeArray<half2> heatPixels;
        private JobHandle shining;
        private bool shines;

        public MistLamps(MistGround ground)
        {
            this.ground = ground;
            light = new NativeArray<float4>(Size * Size, Allocator.Persistent);
            pixels = new NativeArray<half4>(Size * Size, Allocator.Persistent);
            heat = new NativeArray<float2>(Size * Size, Allocator.Persistent);
            heatPixels = new NativeArray<half2>(Size * Size, Allocator.Persistent);
            texture = Map("Floor mist light", TextureFormat.RGBAHalf);
            heatTexture = Map("Floor mist heat", TextureFormat.RGHalf);
            Upload();
        }

        private static Texture2D Map(string name, TextureFormat format) => new(Size, Size, format, false, true)
            { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };

        /// <summary>How much the fires dry the mist up. r on the main floor, g on the lowest floor.</summary>
        public Texture Heat => heatTexture;

        public void Release()
        {
            shining.Complete();
            if (light.IsCreated) light.Dispose();
            if (pixels.IsCreated) pixels.Dispose();
            if (heat.IsCreated) heat.Dispose();
            if (heatPixels.IsCreated) heatPixels.Dispose();
            CoreUtils.Destroy(texture);
            CoreUtils.Destroy(heatTexture);
        }

        private void Upload()
        {
            texture.SetPixelData(pixels, 0);
            texture.Apply(false);
            heatTexture.SetPixelData(heatPixels, 0);
            heatTexture.Apply(false);
        }

        public void Add(Transform source)
        {
            foreach (var lamp in source.GetComponentsInChildren<Light>(true))
                if (lamp.type == LightType.Point) lamps.Add(new Lamp { Source = lamp, Ready = Time.frameCount + SettlingFrames });
        }

        public void SetLit(Transform source, bool lit)
        {
            foreach (var lamp in lamps) if (lamp.Source && lamp.Source.transform.IsChildOf(source)) lamp.Lit = lit;
        }

        /// <summary>Takes over the work of the last job, starts the next one where a lamp has changed and returns the map of the light.</summary>
        public Texture Bake()
        {
            if (shines)
            {
                if (!shining.IsCompleted) return texture;
                shining.Complete();
                shines = false;
                Upload();
            }
            NativeList<Beam> beams = default;
            for (int i = Time.frameCount % Turns; i < lamps.Count; i += Turns)
            {
                var lamp = lamps[i];
                bool burns = lamp.Source && lamp.Lit;
                if (Time.frameCount < lamp.Ready || burns == lamp.Baked) continue;
                if (burns) lamp.Beam = BeamOf(lamp.Source);
                if (!beams.IsCreated) beams = new NativeList<Beam>(Batch, Allocator.TempJob);
                beams.Add(burns ? lamp.Beam : lamp.Beam.Negative);
                lamp.Baked = burns;
                if (beams.Length == Batch) break;
            }
            if (!beams.IsCreated) return texture;
            shining = new Shine { Beams = beams, Wall = ground.Wall, Floor = ground.Floor, Lower = ground.Lower, Origin = ground.Origin, Width = ground.Width,
                Light = light, Pixels = pixels, Heat = heat, HeatPixels = heatPixels }.Schedule();
            beams.Dispose(shining);
            shines = true;
            return texture;
        }

        // The steady light of a flame. At a random moment of its flicker equal torches would light the mist differently.
        private static Beam BeamOf(Light source)
        {
            float power = source.intensity, range = source.range;
            if (source.TryGetComponent<TorchFlicker>(out var flame) && flame.SteadyRange > 0)
            {
                power = flame.SteadyIntensity;
                range = flame.SteadyRange;
            }
            // Cold crystals give no heat, and neither do the helper lights that stand for reflections.
            bool fire = source.color.r > source.color.b && !source.TryGetComponent<CryptGuideLight>(out _);
            return new Beam
            {
                Place = source.transform.position, Range = range, Power = (Vector4)(source.color.linear * (power * Glow)),
                Reach = math.min(range, math.clamp(range * HeatShare, ShortestHeat, LongestHeat)), Heat = fire ? Drying * math.saturate(power / FullFire) : 0
            };
        }

        private struct Beam
        {
            public float3 Place;
            public float Range;
            public float4 Power;
            /// <summary>How far the heat reaches, not further than the light, and how strong it is.</summary>
            public float Reach, Heat;
            public Beam Negative => new() { Place = Place, Range = Range, Power = -Power, Reach = Reach, Heat = -Heat };
        }

        // Adds the light and the heat the lamps throw on the layers. Walls stop both.
        [BurstCompile]
        private struct Shine : IJob
        {
            /// <summary>Half a metre finds every wall and keeps a wide lamp cheap.</summary>
            private const float Stride = .5f;
            /// <summary>The light is taken a little over the floor, in the middle of the layer.</summary>
            private const float Middle = .25f;

            [ReadOnly] public NativeList<Beam> Beams;
            [ReadOnly] public NativeArray<bool>.ReadOnly Wall;
            [ReadOnly] public NativeArray<float>.ReadOnly Floor, Lower;
            public float2 Origin;
            public float Width;
            public NativeArray<float4> Light;
            [WriteOnly] public NativeArray<half4> Pixels;
            public NativeArray<float2> Heat;
            [WriteOnly] public NativeArray<half2> HeatPixels;

            private int Column(float2 at) => MistGround.ColumnAt(at, Origin, Width / MistGround.Size);

            public void Execute()
            {
                foreach (var lamp in Beams) Add(lamp);
                for (int i = 0; i < Light.Length; ++i)
                {
                    Pixels[i] = new half4(Light[i]);
                    HeatPixels[i] = new half2(Heat[i]);
                }
            }

            private void Add(Beam lamp)
            {
                float texel = Width / Size;
                float2 place = lamp.Place.xz, open = FreeSpot(place);
                int2 first = math.clamp((int2)((place - lamp.Range - Origin) / texel), 0, Size - 1);
                int2 last = math.clamp((int2)((place + lamp.Range - Origin) / texel), 0, Size - 1);
                for (int v = first.y; v <= last.y; ++v)
                    for (int u = first.x; u <= last.x; ++u)
                    {
                        float2 at = Origin + (new float2(u, v) + .5f) * texel;
                        int column = Column(at);
                        // The main floor and the lowest one.
                        float2 rise = new float2(Floor[column], Lower[column]) + Middle - lamp.Place.y;
                        float2 dd = math.distancesq(at, place) + rise * rise;
                        float window = 1 - dd.x / (lamp.Range * lamp.Range);
                        // A floor over the fire stays cold.
                        float2 warm = math.select(math.saturate(1 - dd / (lamp.Reach * lamp.Reach)), 0, rise > Middle);
                        if (window <= 0 && math.cmax(warm) <= 0 || Shaded(open, at)) continue;
                        if (window > 0) Light[v * Size + u] += lamp.Power * (window * window / (dd.x + .6f));
                        Heat[v * Size + u] += lamp.Heat * warm * warm;
                    }
            }

            // A sconce hangs inside its wall cell. Its light starts from the free cell in front.
            private float2 FreeSpot(float2 place)
            {
                float gap = float.MaxValue;
                float2 open = place;
                for (int z = -5; z <= 5; ++z)
                    for (int x = -5; x <= 5; ++x)
                    {
                        float2 at = Origin + (math.floor((place - Origin) / Stride) + new float2(x, z) + .5f) * Stride;
                        if (Wall[Column(at)] || math.distancesq(at, place) >= gap) continue;
                        gap = math.distancesq(at, place);
                        open = at;
                    }
                return open;
            }

            private bool Shaded(float2 from, float2 to)
            {
                int steps = (int)(math.distance(to, from) / Stride) + 1;
                for (int k = 1; k < steps; ++k) if (Wall[Column(math.lerp(from, to, k / (float)steps))]) return true;
                return false;
            }
        }

#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
        /// <summary>Brightness of the lamp light on the mist at this spot.</summary>
        internal float ReviewLight(Vector3 at)
        {
            shining.Complete();
            int2 cell = math.clamp((int2)((((float3)at).xz - ground.Origin) / (ground.Width / Size)), 0, Size - 1);
            return math.csum(light[cell.y * Size + cell.x].xyz);
        }

        /// <summary>Heat on the main floor at this spot.</summary>
        internal float ReviewHeat(Vector3 at)
        {
            shining.Complete();
            int2 cell = math.clamp((int2)((((float3)at).xz - ground.Origin) / (ground.Width / Size)), 0, Size - 1);
            return heat[cell.y * Size + cell.x].x;
        }
#endif
    }
}
