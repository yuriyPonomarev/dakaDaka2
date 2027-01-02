using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.View
{
    /// <summary>The map of what the floor mist creeps up around. r walls nearby, g props standing here, b how far this spot lies under the
    /// main floor, a low mist (<see cref="MistGround.Surroundings"/>).</summary>
    internal sealed class MistProps
    {
        private const int Size = MistGround.MapSize;
        /// <summary>How far around a prop the mist rises, in metres.</summary>
        private const float Margin = .8f;
        /// <summary>A prop this high has the full effect.</summary>
        private const float FullHeight = 1.1f;

        private readonly struct Prop
        {
            public readonly float2 Low, High;
            public readonly float Height;

            public Prop(float2 low, float2 high, float height)
            {
                Low = low;
                High = high;
                Height = height;
            }
        }

        private readonly MistGround ground;
        private readonly Color32[] map;
        private readonly float texel;
        private readonly List<Prop> props = new();
        private readonly Texture2D texture;
        private bool changed = true;

        public MistProps(MistGround ground)
        {
            this.ground = ground;
            map = ground.Surroundings;
            texel = ground.Width / Size;
            texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true)
                { name = "Floor mist map", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        }

        public void Release() => CoreUtils.Destroy(texture);

        public Texture2D Map
        {
            get
            {
                if (!changed) return texture;
                texture.SetPixels32(map);
                texture.Apply(false);
                changed = false;
                return texture;
            }
        }

        public void Wrap(Transform source, Matrix4x4 toWorld)
        {
            foreach (var filter in source.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                // The vessels of a room share one mesh and break one by one. The mist stays level around them.
                if (!mesh || filter.TryGetComponent<Emberdelve.Interaction.CryptPropBatch>(out _)) continue;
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
            const float widest = 6;
            if (high.x - low.x > widest || high.z - low.z > widest) return;
            float2 from = ((float3)low).xz, to = ((float3)high).xz, middle = (from + to) * .5f;
            int2 texelAt = (int2)((middle - ground.Origin) / texel);
            if (math.any(texelAt < 0 | texelAt >= Size)) return;
            float floor = ground.Under(low);
            // Nothing creeps up around the props of a gallery.
            if (ground.OnGallery(middle, floor)) return;
            // Slabs under the feet, hanging lamps and full-height masonry are not props.
            float height = high.y - floor;
            if (height < .18f || height > 2.4f || low.y - floor > .6f) return;
            var prop = new Prop(from, to, height);
            props.Add(prop);
            Draw(prop);
            changed = true;
        }

        /// <summary>Forgets the barrel-sized props around this point and draws what else stands there anew.</summary>
        public void Remove(Vector3 at)
        {
            const float near = .35f, widest = 1.6f;
            float2 point = ((float3)at).xz;
            bool Gone(Prop prop) => math.distance((prop.Low + prop.High) * .5f, point) < near && math.cmax(prop.High - prop.Low) < widest;
            float2 low = float.MaxValue, high = float.MinValue;
            foreach (var prop in props)
            {
                if (!Gone(prop)) continue;
                low = math.min(low, prop.Low);
                high = math.max(high, prop.High);
            }
            if (low.x > high.x) return;
            props.RemoveAll(Gone);
            var (first, last) = Texels(low, high);
            for (int v = first.y; v <= last.y; ++v)
                for (int u = first.x; u <= last.x; ++u) map[v * Size + u].g = 0;
            foreach (var prop in props)
                if (math.all(prop.Low - Margin * 2 - texel < high) && math.all(prop.High + Margin * 2 + texel > low)) Draw(prop);
            changed = true;
        }

        private (int2 First, int2 Last) Texels(float2 low, float2 high) =>
            (math.clamp((int2)math.floor((low - Margin - ground.Origin) / texel), 0, Size - 1),
             math.clamp((int2)math.ceil((high + Margin - ground.Origin) / texel), 0, Size - 1));

        private void Draw(Prop prop)
        {
            var (first, last) = Texels(prop.Low, prop.High);
            for (int v = first.y; v <= last.y; ++v)
                for (int u = first.x; u <= last.x; ++u)
                {
                    float2 at = ground.Origin + (new float2(u, v) + .5f) * texel;
                    float2 outside = math.max(math.max(prop.Low - at, at - prop.High), 0);
                    float near = 1 - math.saturate(math.length(outside) / Margin);
                    byte mark = (byte)(255 * near * near * math.saturate(prop.Height / FullHeight));
                    ref var cell = ref map[v * Size + u];
                    if (mark > cell.g) cell.g = mark;
                }
        }

#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
        /// <summary>0 to 1: how much the mist rises here for a prop.</summary>
        internal float ReviewMark(Vector3 at)
        {
            int2 cell = math.clamp((int2)((((float3)at).xz - ground.Origin) / texel), 0, Size - 1);
            return map[cell.y * Size + cell.x].g / 255f;
        }
#endif
    }
}
