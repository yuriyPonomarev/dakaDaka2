using System.Collections.Generic;
using Emberdelve.Feedback;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.View
{
    /// <summary>The light of the lamps of the rooms on the floor mist. It is stored in a map of the whole floor, so no lamp switches on as
    /// the camera comes closer. Walls of the rooms stop it, doors and plugs do not. There is one value per spot, for the floor in
    /// <see cref="MistGround.Floor"/>: where two tiers lie over each other, both take the light of that one. A worker thread adds and
    /// takes away single lamps.</summary>
    internal sealed class MistLamps
    {
        private const int Size = MistGround.MapSize;
        /// <summary>How strongly lamps light the mist.</summary>
        private const float Glow = .06f;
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
        private readonly Texture2D texture;
        private NativeArray<float4> light;
        private NativeArray<half4> pixels;
        private JobHandle shining;
        private bool shines;

        public MistLamps(MistGround ground)
        {
            this.ground = ground;
            light = new NativeArray<float4>(Size * Size, Allocator.Persistent);
            pixels = new NativeArray<half4>(Size * Size, Allocator.Persistent);
            texture = new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true)
                { name = "Floor mist light", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Upload();
        }

        public void Release()
        {
            shining.Complete();
            if (light.IsCreated) light.Dispose();
            if (pixels.IsCreated) pixels.Dispose();
            CoreUtils.Destroy(texture);
        }

        private void Upload()
        {
            texture.SetPixelData(pixels, 0);
            texture.Apply(false);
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

        /// <summary>Takes over the work of the last job, starts the next one where a lamp has changed and returns the map.</summary>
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
            shining = new Shine { Beams = beams, Wall = ground.Wall, Floor = ground.Floor, Origin = ground.Origin, Width = ground.Width, Light = light, Pixels = pixels }.Schedule();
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
            return new Beam { Place = source.transform.position, Range = range, Power = (Vector4)(source.color.linear * (power * Glow)) };
        }

        private struct Beam
        {
            public float3 Place;
            public float Range;
            public float4 Power;
            public Beam Negative => new() { Place = Place, Range = Range, Power = -Power };
        }

        // Adds the light the lamps throw on the layer. Walls stop it.
        [BurstCompile]
        private struct Shine : IJob
        {
            /// <summary>Half a metre finds every wall and keeps a wide lamp cheap.</summary>
            private const float Stride = .5f;
            /// <summary>The light is taken a little over the floor, in the middle of the layer.</summary>
            private const float Middle = .25f;

            [ReadOnly] public NativeList<Beam> Beams;
            [ReadOnly] public NativeArray<bool>.ReadOnly Wall;
            [ReadOnly] public NativeArray<float>.ReadOnly Floor;
            public float2 Origin;
            public float Width;
            public NativeArray<float4> Light;
            [WriteOnly] public NativeArray<half4> Pixels;

            private int Column(float2 at) => MistGround.ColumnAt(at, Origin, Width / MistGround.Size);

            public void Execute()
            {
                foreach (var lamp in Beams) Add(lamp);
                for (int i = 0; i < Light.Length; ++i) Pixels[i] = new half4(Light[i]);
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
                        float rise = Floor[Column(at)] + Middle - lamp.Place.y;
                        float dd = math.distancesq(at, place) + rise * rise, window = 1 - dd / (lamp.Range * lamp.Range);
                        if (window > 0 && !Shaded(open, at)) Light[v * Size + u] += lamp.Power * (window * window / (dd + .6f));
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
#endif
    }
}
