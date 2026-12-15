using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DakaDaka.LowPolyTest.EditorTools;
using Emberdelve.Feedback;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class BuildPixelFxVoxelTorch
{
    private const float VoxelSize = 1f / 61f;
    private const int FlameSides = 24;
    private const int EmberSides = 8;
    private const string Output = "Assets/Emberdelve/Art/Generated/Pixelfx";
    private const string MaterialShader = "Emberdelve/Pixelfx Voxel Fire";
    private const string Prefabs = "Assets/Emberdelve/Prefabs/VFX/Pixelfx/";

    private static readonly (Vector3Int Normal, Vector3 U, Vector3 V, float Shade)[] Faces =
    {
        (Vector3Int.right, Vector3.back, Vector3.up, .88f),
        (Vector3Int.left, Vector3.forward, Vector3.up, .94f),
        (Vector3Int.up, Vector3.right, Vector3.back, 1f),
        (Vector3Int.down, Vector3.left, Vector3.back, .84f),
        (Vector3Int.forward, Vector3.right, Vector3.up, 1f),
        (Vector3Int.back, Vector3.left, Vector3.up, .95f)
    };

    public static string Build(string atlasDirectory) => BuildFrames(atlasDirectory, false);

    public static string BuildAccents(string atlasDirectory)
    {
        string result = BuildFrames(atlasDirectory, true);
        return result + " | " + LowPolyCryptBuilder.InstallTorchAccents();
    }

    private static string BuildFrames(string atlasDirectory, bool accentsOnly)
    {
        string meshPath = Output + (accentsOnly ? "/TorchAccentFrames.asset" : "/VoxelTorchFrames.asset");
        string prefabPath = accentsOnly ? LowPolyCryptBuilder.TorchAccentsPrefabPath : Prefabs + "PixelFx_VoxelTorch.prefab";
        string jsonPath = Path.Combine(atlasDirectory, "torch-flame.json");
        var sheet = JObject.Parse(File.ReadAllText(jsonPath));
        var meta = sheet["meta"]["pixelfx"];
        int[] pivot = meta["pivot"].Values<int>().ToArray();
        if (meta.Value<string>("id") != "fire/torch" || !meta.Value<bool>("loop") || pivot.Length != 2)
            throw new InvalidOperationException("Expected the Pixelfx fire/torch flame-only export.");
        var frames = sheet["frames"].ToArray();
        if (frames.Length != 60 || frames.Any(frame => frame.Value<int>("duration") <= 0))
            throw new InvalidOperationException("Expected 60 frames with positive durations.");

        var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!atlas.LoadImage(File.ReadAllBytes(Path.Combine(atlasDirectory, "torch-flame.png"))))
                throw new InvalidOperationException("Could not load torch-flame.png.");
            var pixels = atlas.GetPixels32();
            var sizes = new int[frames.Length];
            var meshes = new Mesh[frames.Length];
            var mainMesh = AssetDatabase.LoadMainAssetAtPath(meshPath) as Mesh;
            var previous = AssetDatabase.LoadAllAssetsAtPath(meshPath).OfType<Mesh>().ToDictionary(mesh => mesh.name);
            int time = 0;
            for (int i = 0; i < frames.Length; i++)
            {
                var box = frames[i]["frame"];
                int x = box.Value<int>("x"), w = box.Value<int>("w");
                int h = box.Value<int>("h"), y = atlas.height - box.Value<int>("y") - h;
                var sample = new SheetFrame(pixels, atlas.width, new RectInt(x, y, w, h), pivot);
                float phase = i * (2 * Mathf.PI / frames.Length);
                var smoke = ProjectSmoke(sample, phase);

                string name = $"TorchFrame{i:00}";
                Mesh mesh = i == 0 ? mainMesh : previous.GetValueOrDefault(name);
                if (mesh == null)
                {
                    mesh = new Mesh { name = name };
                    if (i == 0) AssetDatabase.CreateAsset(mesh, meshPath);
                    else AssetDatabase.AddObjectToAsset(mesh, meshPath);
                }
                FillMesh(mesh, sample, phase, smoke, accentsOnly);
                EditorUtility.SetDirty(mesh);
                meshes[i] = mesh;
                time += frames[i].Value<int>("duration");
                sizes[i] = time;
            }
            AssetDatabase.SaveAssetIfDirty(meshes[0]);
            SavePrefab(prefabPath, meshes, sizes);
            return $"{prefabPath} | frames={meshes.Length} duration={time}ms | vertices per frame={meshes.Min(m => m.vertexCount)}-{meshes.Max(m => m.vertexCount)}";
        }
        finally { Object.DestroyImmediate(atlas); }
    }

    private readonly struct SheetFrame
    {
        private readonly Color32[] _pixels;
        private readonly int _stride;
        private readonly RectInt _rect;
        public readonly int PivotX;
        public readonly int PivotY;
        public int Width => _rect.width;
        public int Height => _rect.height;

        public SheetFrame(Color32[] pixels, int stride, RectInt rect, int[] pivot)
        {
            _pixels = pixels;
            _stride = stride;
            _rect = rect;
            PivotX = pivot[0];
            PivotY = pivot[1];
        }

        public Color32 At(int x, int row) => _pixels[(_rect.yMax - row - 1) * _stride + _rect.x + x];
    }

    private static bool FirePixel(Color32 color) => color.a >= 154 && color.r >= 145 &&
        color.r >= color.g && (color.r - color.b >= 15 || color.g >= 219);

    private static bool SmokePixel(Color32 color) => color.a >= 58 && color.r >= 36 && color.r < 145 &&
        color.r - color.b < 48 && color.g + 12 >= color.b;

    private static Dictionary<Vector3Int, Color32> ProjectSmoke(SheetFrame sheet, float phase)
    {
        var cells = new Dictionary<Vector3Int, Color32>();
        for (int row = 0; row < sheet.PivotY - 17; row++)
        {
            int height = sheet.PivotY - row - 1;
            for (int x = 0; x < sheet.Width;)
            {
                if (!SmokePixel(sheet.At(x, row))) { x++; continue; }
                int first = x;
                do { x++; } while (x < sheet.Width && SmokePixel(sheet.At(x, row)));
                int width = x - first;
                float centre = (first + x) * .5f;
                float depth = width * .39f;
                float drift = Mathf.Min(6f, height * .17f);
                int midDepth = Mathf.RoundToInt(drift * (.67f * Mathf.Sin(phase + height * .16f + centre * .27f) +
                    .33f * Mathf.Sin(phase * 2f - height * .11f + centre * .12f)));
                for (int column = first; column < x; column++)
                {
                    var colour = sheet.At(column, row);
                    colour.a = (byte)Mathf.Min(102, Mathf.RoundToInt(colour.a * .46f));
                    float radial = (column + .5f - centre) / (width * .5f);
                    int halfDepth = Mathf.FloorToInt(depth * Mathf.Sqrt(1f - radial * radial) + .38f);
                    for (int z = midDepth - halfDepth; z <= midDepth + halfDepth; z++)
                        cells.Add(new Vector3Int(column - sheet.PivotX, height, z), colour);
                }
            }
        }
        return cells;
    }

    private static void FillMesh(Mesh mesh, SheetFrame sheet, float phase, Dictionary<Vector3Int, Color32> smoke, bool accentsOnly)
    {
        var vertices = new List<Vector3>();
        var colours = new List<Color32>();
        var fireIndices = new List<int>();
        var smokeIndices = new List<int>();
        var fire = new HashSet<Vector2Int>();
        for (int row = 0; row < sheet.Height; row++)
            for (int x = 0; x < sheet.Width; x++)
                if (FirePixel(sheet.At(x, row))) fire.Add(new Vector2Int(x, row));

        // The connected silhouette at the wick provides the diameter at each height.
        var fuel = fire.Where(pixel => Mathf.Abs(pixel.x - sheet.PivotX) <= 7 && Mathf.Abs(pixel.y - sheet.PivotY) <= 2).ToArray();
        var main = TakeConnected(fire, fuel);
        if (!accentsOnly) AddMainFlame(sheet, phase, main, smoke, vertices, colours, fireIndices);

        while (fire.Count > 0)
        {
            var pixels = TakeConnected(fire, new[] { fire.First() });
            float x = (float)pixels.Average(pixel => pixel.x + .5f) - sheet.PivotX;
            float y = sheet.PivotY - (float)pixels.Average(pixel => pixel.y + .5f);
            float spread = Mathf.Clamp(y * .16f, 0f, 7f);
            float z = spread * Mathf.Sin(phase + y * .14f + x * .33f);
            var centre = new Vector3(x, accentsOnly ? AccentHeight(y) : y, z);
            float size = Mathf.Clamp(.45f * Mathf.Sqrt(pixels.Count), .35f, accentsOnly ? .95f : 1.5f);
            var colour = sheet.At(pixels[0].x, pixels[0].y);
            colour.a = 255;
            AddRoundBand(vertices, colours, fireIndices, centre - Vector3.up * size, centre, 0f, size, EmberSides, _ => colour);
            AddRoundBand(vertices, colours, fireIndices, centre, centre + Vector3.up * size, size, 0f, EmberSides, _ => colour);
        }

        int smokeStart = vertices.Count;
        AddFaces(smoke, vertices, colours, smokeIndices);
        if (accentsOnly)
        {
            for (int i = smokeStart; i < vertices.Count; i++)
            {
                Vector3 point = vertices[i];
                point.y = AccentHeight(point.y / VoxelSize) * VoxelSize;
                vertices[i] = point;
                Color32 colour = colours[i];
                colour.a = (byte)(colour.a * .72f);
                colours[i] = colour;
            }
        }
        if (fireIndices.Count == 0 || vertices.Count >= 65535)
            throw new InvalidOperationException("Unexpected flame frame size.");
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colours);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(fireIndices, 0, false);
        mesh.SetTriangles(smokeIndices, 1, false);
        mesh.RecalculateBounds();
    }

    // Fit the wisps and embers to the screen-space height of the original low-poly hand flame.
    private static float AccentHeight(float sourceY) => 7f + sourceY * .45f;

    private static void AddMainFlame(SheetFrame sheet, float phase, List<Vector2Int> main,
        Dictionary<Vector3Int, Color32> smoke, List<Vector3> vertices, List<Color32> colours, List<int> fireIndices)
    {
        var rings = main.GroupBy(pixel => pixel.y).OrderByDescending(row => row.Key).Select(row =>
        {
            int left = row.Min(pixel => pixel.x), right = row.Max(pixel => pixel.x);
            float y = sheet.PivotY - row.Key - .5f;
            float x = Mathf.Lerp(0f, .5f * (left + right + 1) - sheet.PivotX, Mathf.Clamp01((y + 1.5f) / 3f));
            float z = Mathf.Clamp(y * .14f, 0f, 2.4f) * Mathf.Sin(phase + y * .2f);
            return (Centre: new Vector3(x, y, z), Radius: .5f * (right - left + 1), Row: row.Key, Left: left, Right: right);
        }).ToArray();
        if (rings.Length < 3) throw new InvalidOperationException("The source flame is detached from its wick.");

        // Smooth changes in the silhouette while retaining its asymmetric lean and pointed tip.
        var radius = rings.Select((ring, i) => .18f * rings[Mathf.Max(0, i - 1)].Radius +
            .64f * ring.Radius + .18f * rings[Mathf.Min(rings.Length - 1, i + 1)].Radius).ToArray();
        for (int i = -1; i < rings.Length; i++)
        {
            int a = Mathf.Max(i, 0), b = Mathf.Min(i + 1, rings.Length - 1);
            Vector3 bottom = rings[a].Centre, top = rings[b].Centre;
            if (i < 0) bottom.y -= .55f;
            if (i == rings.Length - 1) top.y += .75f;
            var colourRing = i >= 0 ? rings[a] : rings[b];
            AddRoundBand(vertices, colours, fireIndices, bottom, top,
                i < 0 ? 0f : radius[a], i == rings.Length - 1 ? 0f : radius[b], FlameSides, azimuth =>
                {
                    int sampleX = Mathf.RoundToInt(Mathf.Lerp(colourRing.Left, colourRing.Right, .5f + .5f * Mathf.Cos(azimuth)));
                    var colour = sheet.At(sampleX, colourRing.Row);
                    for (int distance = 1; !FirePixel(colour) && distance <= colourRing.Right - colourRing.Left; distance++)
                    {
                        if (sampleX - distance >= colourRing.Left) colour = sheet.At(sampleX - distance, colourRing.Row);
                        if (!FirePixel(colour) && sampleX + distance <= colourRing.Right) colour = sheet.At(sampleX + distance, colourRing.Row);
                    }
                    float shade = .93f + .07f * Mathf.Sin(azimuth + .7f);
                    return new Color32((byte)(colour.r * shade), (byte)(colour.g * shade), (byte)(colour.b * shade), 255);
                });
        }

        foreach (var cell in smoke.Keys.ToArray())
        {
            int index = Mathf.Clamp(Mathf.RoundToInt(cell.y + .5f - rings[0].Centre.y), 0, rings.Length - 1);
            var ring = rings[index];
            float dx = cell.x + .5f - ring.Centre.x, dz = cell.z - ring.Centre.z;
            if (Mathf.Abs(cell.y + .5f - ring.Centre.y) <= .51f && dx * dx + dz * dz < radius[index] * radius[index])
                smoke.Remove(cell);
        }
    }

    private static List<Vector2Int> TakeConnected(HashSet<Vector2Int> pixels, IEnumerable<Vector2Int> seeds)
    {
        var component = new List<Vector2Int>();
        foreach (var seed in seeds)
            if (pixels.Remove(seed)) component.Add(seed);
        for (int i = 0; i < component.Count; i++)
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    var adjacent = component[i] + new Vector2Int(x, y);
                    if (pixels.Remove(adjacent)) component.Add(adjacent);
                }
        return component;
    }

    private static void AddRoundBand(List<Vector3> vertices, List<Color32> colours, List<int> indices,
        Vector3 bottom, Vector3 top, float radiusBottom, float radiusTop, int sides, Func<float, Color32> sample)
    {
        float step = 2 * Mathf.PI / sides;
        for (int i = 0; i < sides; i++)
        {
            float angle = i * step;
            var a = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var b = new Vector3(Mathf.Cos(angle + step), 0f, Mathf.Sin(angle + step));
            int first = vertices.Count;
            vertices.Add((bottom + a * radiusBottom) * VoxelSize);
            vertices.Add((top + a * radiusTop) * VoxelSize);
            vertices.Add((top + b * radiusTop) * VoxelSize);
            vertices.Add((bottom + b * radiusBottom) * VoxelSize);
            Color32 colour = sample(angle + step * .5f);
            for (int vertex = 0; vertex < 4; vertex++) colours.Add(colour);
            if (radiusTop > 0f) { indices.Add(first); indices.Add(first + 1); indices.Add(first + 2); }
            if (radiusBottom > 0f) { indices.Add(first); indices.Add(first + 2); indices.Add(first + 3); }
        }
    }

    private static void AddFaces(Dictionary<Vector3Int, Color32> cells, List<Vector3> vertices,
        List<Color32> colours, List<int> indices)
    {
        foreach (var (position, colour) in cells)
        {
            var center = new Vector3(position.x + .5f, position.y + .5f, position.z);
            foreach (var (normal, u, v, shade) in Faces)
            {
                if (cells.ContainsKey(position + normal)) continue;
                Vector3 middle = center + (Vector3)normal * .5f;
                int first = vertices.Count;
                vertices.Add((middle - (u + v) * .5f) * VoxelSize);
                vertices.Add((middle + (u - v) * .5f) * VoxelSize);
                vertices.Add((middle + (u + v) * .5f) * VoxelSize);
                vertices.Add((middle + (v - u) * .5f) * VoxelSize);
                var face = new Color32((byte)(colour.r * shade), (byte)(colour.g * shade), (byte)(colour.b * shade), colour.a);
                for (int i = 0; i < 4; i++) colours.Add(face);
                indices.Add(first); indices.Add(first + 1); indices.Add(first + 2);
                indices.Add(first); indices.Add(first + 2); indices.Add(first + 3);
            }
        }
    }

    private static void SavePrefab(string prefabPath, Mesh[] frames, int[] frameEnds)
    {
        var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
        try
        {
            var loop = root.AddComponent<VoxelTorchLoop>();
            var serialized = new SerializedObject(loop);
            var meshProperty = serialized.FindProperty("frames");
            var timeProperty = serialized.FindProperty("frameEndMilliseconds");
            meshProperty.arraySize = timeProperty.arraySize = frames.Length;
            for (int i = 0; i < frames.Length; i++)
            {
                meshProperty.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
                timeProperty.GetArrayElementAtIndex(i).intValue = frameEnds[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            root.GetComponent<MeshFilter>().sharedMesh = frames[0];
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterials = new[] { MaterialFor("VoxelTorchFire", false), MaterialFor("VoxelTorchSmoke", true) };
            if (PrefabUtility.SaveAsPrefabAsset(root, prefabPath) == null)
                throw new InvalidOperationException($"Could not save {prefabPath}.");
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static Material MaterialFor(string name, bool transparent)
    {
        string path = $"{Output}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            var shader = Shader.Find(MaterialShader);
            if (shader == null) throw new InvalidOperationException($"Could not load {MaterialShader}.");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetFloat("_Brightness", transparent ? 1f : 1.35f);
        material.SetFloat("_SrcBlend", (int)(transparent ? BlendMode.SrcAlpha : BlendMode.One));
        material.SetFloat("_DstBlend", (int)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
        material.SetFloat("_ZWrite", transparent ? 0f : 1f);
        material.SetOverrideTag("RenderType", transparent ? "Transparent" : "Opaque");
        // Render both materials after URP depth priming. The flame writes depth before the smoke blends.
        material.renderQueue = (int)RenderQueue.Transparent - (transparent ? 0 : 10);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }
}
