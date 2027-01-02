using System.Collections.Generic;
using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.View
{
    /// <summary>
    /// The ground the floor mist lies on, read once per level from the collision of the rooms. The walk grid knows neither the
    /// tiers deeper than 2 m nor a floor under another one. Holds two tiers per column, the stairs with their way down and
    /// the open edges the mist falls from. The main floor and the pits get a layer each, which ends softly at its borders.
    /// Galleries and the stairs up to them stay bare.
    /// Parts: Survey finds the floors, Layers turns them into maps, Stairs and Edges build the mist that runs and falls.
    /// </summary>
    internal sealed partial class MistGround
    {
        public struct Room
        {
            public BlobAssetReference<Unity.Physics.Collider> Solid;
            public RigidTransform Place;
        }

        /// <summary>Columns along each side of the level.</summary>
        public const int Size = 512;
        /// <summary>Texels along each side of the coarser maps: <see cref="Surroundings"/>, props and lamp light.</summary>
        public const int MapSize = 256;
        private const int ColumnCount = Size * Size;

        /// <summary>A floor at this height or lower is a pit and has a layer of its own.</summary>
        private const float Deep = -1.5f;
        /// <summary>A pit that is not deeper than this is only a sunken hall. Its mist is thinner and stays under the blocks that stand there.</summary>
        private const float SunkenHall = -2f;
        /// <summary>A gallery or a platform higher than this stays bare.</summary>
        private const float UpperLevel = 1.2f;
        /// <summary>Blocks and parapets of a sunken hall have their tops lower than this.</summary>
        private const float BlocksBelow = -.3f;
        /// <summary>A surface between these heights closes a column at the main floor, whether one can stand on it or not.</summary>
        private const float MainFrom = -1.2f, MainTo = 1.5f;
        /// <summary>How much of a stair a column has to be (<see cref="Stairs"/>) to touch, to belong to and to be one.</summary>
        private const float TouchesStairs = .05f, PartOfStairs = .3f, OnStairs = .5f;

        public readonly float2 Origin;
        /// <summary>Width of a column, and of the whole level, in metres.</summary>
        public readonly float Texel, Width;

        private NativeArray<bool> wall;
        private NativeArray<float> floor, lower;
        private readonly float[] upper = new float[ColumnCount];
        private readonly bool[] bare = new bool[ColumnCount];

        /// <summary>Walls, without furniture.</summary>
        public NativeArray<bool>.ReadOnly Wall => wall.AsReadOnly();
        /// <summary>The floor the mist lies on here: the main floor, or else the pit.</summary>
        public NativeArray<float>.ReadOnly Floor => floor.AsReadOnly();
        /// <summary>The lowest floor here. The same as <see cref="Floor"/> where there is one.</summary>
        public NativeArray<float>.ReadOnly Lower => lower.AsReadOnly();
        /// <summary>r walls nearby. b lowered floors, which gather mist. a low mist: a sunken hall, or stairs down into a pit nearby. g is left for the props.</summary>
        public Color32[] Surroundings { get; private set; }

        /// <summary>r height of the main floor, g how much of its layer is here, b and a the same for the pits. Heights go on
        /// beyond their floor, so the map can be read smoothly.</summary>
        public Texture2D Map { get; private set; }
        /// <summary>Lowest and highest main floor, lowest and highest pit. The lowest is above the highest where there is none.</summary>
        public Vector4 Span { get; private set; }
        public bool HasPits => Span.z <= Span.w;
        /// <summary>A slanted box around the mist of every flight of stairs. UV: way down, row of the flight in <see cref="Steps"/>.</summary>
        public Mesh Flow { get; private set; }
        /// <summary>Three rows per flight, columns go down it. 1: height, right and left side, strength. 2: what is at these sides,
        /// see <see cref="StairFlight"/>. 3: three texels with the measures of the box.</summary>
        public Texture2D Steps { get; private set; }
        /// <summary>Puffs that roll over the open edges, four points each at the edge itself.
        /// UV0: corner, seed, strength. UV1: way out, depth of the fall.</summary>
        public Mesh Falls { get; private set; }

#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
        // Only for the recordings (Review/Showcase).
        internal float[] ReviewUpper => upper;
        internal NativeArray<float>.ReadOnly ReviewLower => Lower;
        internal bool[] ReviewBare => bare;
        internal readonly bool[] ReviewOpen = new bool[ColumnCount];
        internal readonly List<(Vector3 Top, Vector3 Bottom, float Width, float OpenRight, float OpenLeft)> ReviewFlights = new();
#endif

        public MistGround(NavGrid grid, NativeArray<Room> rooms)
        {
            Origin = grid.Origin;
            Width = grid.Width * grid.Pitch;
            Texel = Width / Size;
            try
            {
                wall = new NativeArray<bool>(ColumnCount, Allocator.Persistent);
                floor = new NativeArray<float>(ColumnCount, Allocator.Persistent);
                lower = new NativeArray<float>(ColumnCount, Allocator.Persistent);
                Read(grid, rooms);
            }
            catch
            {
                Release();
                throw;
            }
        }

        private void Read(NavGrid grid, NativeArray<Room> rooms)
        {
            using var heights = new NativeArray<float>(ColumnCount * MaxSurfaces, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            using var counts = new NativeArray<byte>(ColumnCount, Allocator.TempJob);
            using var upperTier = new NativeArray<float>(ColumnCount, Allocator.TempJob);
            using var open = new NativeArray<bool>(ColumnCount, Allocator.TempJob);
            using var wallGap = new NativeArray<float>(ColumnCount, Allocator.TempJob);
            using var slopes = new NativeArray<float4>(ColumnCount * 2, Allocator.TempJob);
            using var stairs = new NativeArray<float4>(ColumnCount * 2, Allocator.TempJob);
            using var pixels = new NativeArray<half4>(ColumnCount, Allocator.TempJob);
            using var edges = new NativeList<Edge>(4096, Allocator.TempJob);
            using var lid = new NativeArray<bool>(ColumnCount, Allocator.TempJob);
            using var bareTiers = new NativeArray<bool>(ColumnCount * 2, Allocator.TempJob);
            using var spans = new NativeArray<float4>(1, Allocator.TempJob);
            using var nearMain = new NativeArray<float2>(ColumnCount, Allocator.TempJob);
            using var nearPit = new NativeArray<float2>(ColumnCount, Allocator.TempJob);
            using var nearNothing = new NativeArray<float2>(ColumnCount, Allocator.TempJob);
            using var surroundings = new NativeArray<Color32>(MapSize * MapSize, Allocator.TempJob);

            var probe = new Probe { Rooms = rooms, Origin = Origin, Texel = Texel };
            var tiers = new Tiers { Upper = upperTier, Lower = lower, Open = open };
            var job = new Columns { Probe = probe, Heights = heights, Counts = counts, Lid = lid }.Schedule(Size, 8);
            job = new Reach { Grid = grid, Origin = Origin, Texel = Texel, Heights = heights, Counts = counts, Upper = upperTier, Lower = lower,
                Open = open, Wall = wall, WallGap = wallGap }.Schedule(job);
            job = new Slopes { Texel = Texel, Tiers = tiers, Result = slopes }.Schedule(Size, 8, job);
            job = new Stairs { Tiers = tiers, Slope = slopes, Result = stairs }.Schedule(Size, 8, job);
            job = new Galleries { Tiers = tiers, Stairs = stairs, Bare = bareTiers }.Schedule(job);
            var rims = new Edges { Probe = probe, Tiers = tiers, Stairs = stairs, Bare = bareTiers, Lid = lid, Found = edges }.Schedule(job);
            job = new AssignLayers { Texel = Texel, Tiers = tiers, Stairs = stairs, Bare = bareTiers, Lid = lid,
                Main = nearMain, Pit = nearPit, Nothing = nearNothing, Spans = spans }.Schedule(job);
            job = JobHandle.CombineDependencies(new Spread { Texel = Texel, Near = nearMain }.Schedule(job),
                new Spread { Texel = Texel, Near = nearPit }.Schedule(job), new Spread { Texel = Texel, Near = nearNothing }.Schedule(job));
            job = new Paint { Tiers = tiers, Main = nearMain, Pit = nearPit, Nothing = nearNothing, Lid = lid, Pixels = pixels, Floor = floor }.Schedule(ColumnCount, 4096, job);
            job = new Surround { WallGap = wallGap, Floor = floor, Pixels = surroundings }.Schedule(surroundings.Length, 1024, job);
            JobHandle.CombineDependencies(rims, job).Complete();

            upperTier.CopyTo(upper);
            for (int i = 0; i < ColumnCount; ++i) bare[i] = bareTiers[i * 2];
#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
            open.CopyTo(ReviewOpen);
#endif
            Surroundings = surroundings.ToArray();
            Span = spans[0];
            Map = new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true)
                { name = "Floor mist ground", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Map.SetPixelData(pixels, 0);
            Map.Apply(false, true);
            var puffs = new PuffList();
            RunDownStairs(probe, tiers, slopes, stairs, bareTiers, puffs);
            RollOverEdges(edges, puffs);
            Falls = puffs.Build();
        }

        public void Release()
        {
            CoreUtils.Destroy(Map);
            CoreUtils.Destroy(Flow);
            CoreUtils.Destroy(Steps);
            CoreUtils.Destroy(Falls);
            if (wall.IsCreated) wall.Dispose();
            if (floor.IsCreated) floor.Dispose();
            if (lower.IsCreated) lower.Dispose();
        }

        /// <summary>The floor something with its foot at this height stands on.</summary>
        public float Under(float3 foot)
        {
            int i = ColumnAt(foot.xz);
            return foot.y > upper[i] - .35f ? upper[i] : lower[i];
        }

        /// <summary>Whether a floor at this height is a gallery, or a stair up to one, over the floor of the mist.</summary>
        public bool OnGallery(float2 at, float height)
        {
            int i = ColumnAt(at);
            return bare[i] && height > floor[i] + .5f;
        }

        private int ColumnAt(float2 at) => ColumnAt(at, Origin, Texel);

        // ---------------------------------------------------------------- shared by the jobs

        public static int ColumnAt(float2 at, float2 origin, float texel)
        {
            int2 c = math.clamp((int2)math.floor((at - origin) / texel), 0, Size - 1);
            return c.y * Size + c.x;
        }

        private static readonly int2[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

        private static bool Inside(int x, int z) => x >= 0 && z >= 0 && x < Size && z < Size;

        /// <summary>The column so many steps away on one of the four <see cref="Sides"/>. False outside the level.</summary>
        private static bool Beside(int i, int side, int steps, out int beside)
        {
            int x = i % Size + Sides[side].x * steps, z = i / Size + Sides[side].y * steps;
            beside = z * Size + x;
            return Inside(x, z);
        }

        /// <summary>One of the four neighbours a sweep over all columns has just passed, and how many columns away it is.
        /// Two sweeps, one forwards (step -1) and one backwards (step 1), carry a distance through the whole level.</summary>
        private static bool Passed(int i, int step, int n, out int passed, out float away)
        {
            int x = i % Size + (n == 1 ? 0 : n == 3 ? -step : step), z = i / Size + (n == 0 ? 0 : step);
            passed = z * Size + x;
            away = n < 2 ? 1 : 1.414f;
            return Inside(x, z);
        }

        /// <summary>The upper and the lower floor of every column. Equal where there is one. Continued under walls and props.
        /// Tiers are numbered column * 2, and one more for the lower one.</summary>
        private struct Tiers
        {
            [ReadOnly] public NativeArray<float> Upper, Lower;
            /// <summary>Somebody can stand in this column.</summary>
            [ReadOnly] public NativeArray<bool> Open;

            public float Height(int node) => (node & 1) == 0 ? Upper[node / 2] : Lower[node / 2];
            public bool Exists(int node) => Open[node / 2] && ((node & 1) == 0 || Lower[node / 2] != Upper[node / 2]);
            public int Nearest(int i, float height) => math.abs(Upper[i] - height) <= math.abs(Lower[i] - height) ? 0 : 1;
            public float Near(int i, float height) => Height(i * 2 + Nearest(i, height));
        }

        private static Mesh BuildMesh(string name, List<Vector3> points, List<Vector4> first, List<Vector4> second, List<int> faces)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            if (faces.Count == 0) return mesh;
            mesh.SetVertices(points);
            mesh.SetUVs(0, first);
            if (second != null) mesh.SetUVs(1, second);
            mesh.SetTriangles(faces, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
