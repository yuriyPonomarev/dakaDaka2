#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Meshy-generated player weapons (25 November 2026): short sword, rapier, two-handed sword and crossbow. Source downloads, prompts,
    /// task IDs and hashes live in SourceArt/AI/Meshy/PlayerWeapons/manifest.json; the FBX and PBR maps here are byte copies of them.
    /// Import: readable mesh (the weapon normaliser measures it), no imported materials, no animation. Material: URP Lit with the
    /// Meshy base color and normal map and a metallic/smoothness map packed from the metallic and roughness maps (smoothness = 1 - roughness).
    /// </summary>
    public sealed class EmberdelveMeshyWeapons : AssetPostprocessor
    {
        public const string Root = "Assets/Emberdelve/Art/Models/AI/Meshy/PlayerWeapons";
        public const string ShortSwordModel = Root + "/ShortSword/ShortSword.fbx";
        public const string RapierModel = Root + "/Rapier/Rapier.fbx";
        public const string TwoHandedSwordModel = Root + "/TwoHandedSword/TwoHandedSword.fbx";
        public const string CrossbowModel = Root + "/Crossbow/Crossbow.fbx";
        public static readonly string[] Models = { ShortSwordModel, RapierModel, TwoHandedSwordModel, CrossbowModel };

        private const string PackedName = "MetallicSmoothness.png";

        public static bool IsMeshyWeapon(string assetPath) { return assetPath != null && assetPath.StartsWith(Root + "/", StringComparison.Ordinal); }

        /// <summary>Meshy player armor (EmberdelveMeshyArmor) shares this import and material path.</summary>
        public const string ArmorRoot = "Assets/Emberdelve/Art/Models/AI/Meshy/PlayerArmor";

        private static bool IsMeshyImport(string assetPath) { return IsMeshyWeapon(assetPath) || (assetPath != null && assetPath.StartsWith(ArmorRoot + "/", StringComparison.Ordinal)); }

        private void OnPreprocessModel()
        {
            if (!IsMeshyImport(assetPath)) return;
            ModelImporter importer = (ModelImporter)assetImporter;
            EmberdelveOpenGameArtImport.ApplyModelSettings(importer);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        private void OnPreprocessTexture()
        {
            if (!IsMeshyImport(assetPath)) return;
            TextureImporter importer = (TextureImporter)assetImporter;
            string file = Path.GetFileName(assetPath);
            importer.maxTextureSize = 2048;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.textureType = file == "normal.png" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = file == "base_color.png";
            importer.isReadable = file == "metallic.png" || file == "roughness.png";
            if (file == PackedName) importer.alphaSource = TextureImporterAlphaSource.FromInput;
        }

        private static string Folder(string modelPath) { return Path.GetDirectoryName(modelPath).Replace('\\', '/'); }

        public static string MaterialPath(string modelPath)
        {
            return Folder(modelPath) + "/" + Path.GetFileNameWithoutExtension(modelPath) + ".mat";
        }

        /// <summary>The URP Lit material of one Meshy weapon model; created (with its packed metallic/smoothness map) when missing.</summary>
        public static Material MaterialFor(string modelPath)
        {
            string path = MaterialPath(modelPath);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            string textures = Folder(modelPath) + "/Textures";
            string packedPath = textures + "/" + PackedName;
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath) == null) WritePacked(textures, packedPath);

            material = new Material(Shader.Find("Emberdelve/Lit Speckle")) { name = Path.GetFileNameWithoutExtension(path) };
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "/base_color.png"));
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "/normal.png"));
            material.SetFloat("_BumpScale", 1f);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath));
            material.SetFloat("_Smoothness", 1f);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void WritePacked(string textures, string packedPath)
        {
            Texture2D metallic = AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "/metallic.png");
            Texture2D roughness = AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "/roughness.png");
            if (metallic == null || roughness == null) throw new InvalidOperationException("Meshy weapon maps missing in " + textures);
            Color32[] metals = metallic.GetPixels32();
            Color32[] roughs = roughness.GetPixels32();
            Color32[] pixels = new Color32[metals.Length];
            for (int y = 0; y < metallic.height; y++)
                for (int x = 0; x < metallic.width; x++)
                {
                    int rx = x * roughness.width / metallic.width;
                    int ry = y * roughness.height / metallic.height;
                    byte metal = metals[y * metallic.width + x].r;
                    pixels[y * metallic.width + x] = new Color32(metal, metal, metal, (byte)(255 - roughs[ry * roughness.width + rx].r));
                }

            Texture2D packed = new Texture2D(metallic.width, metallic.height, TextureFormat.RGBA32, false, true);
            try
            {
                packed.SetPixels32(pixels);
                packed.Apply();
                File.WriteAllBytes(packedPath, packed.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(packed); }
            AssetDatabase.ImportAsset(packedPath, ImportAssetOptions.ForceSynchronousImport);
        }

        /// <summary>Creates the four materials (idempotent).</summary>
        public static void EnsureMaterials()
        {
            for (int i = 0; i < Models.Length; i++)
                if (AssetDatabase.LoadAssetAtPath<GameObject>(Models[i]) != null) MaterialFor(Models[i]);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Mirror batch review (-executeMethod): first-person stills of the Meshy blades at rest and through their first swing pattern,
        /// written to Logs/acceptance/meshy-weapons-20261125/first-person. Stills only; not a motion review.
        /// </summary>
        public static void CaptureReview()
        {
            if (Application.isBatchMode)
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Emberdelve/Scenes/Lobby.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
            const string evidence = "Logs/acceptance/meshy-weapons-20261125/first-person";
            Directory.CreateDirectory(evidence);
            var files = new System.Collections.Generic.List<string>();
            foreach (string weaponId in new[] { "ashen_short_sword", "ember_rapier", "two_handed_sword" })
            {
                var weapon = EmberdelveViewmodelPreview.FindWeapon(weaponId);
                string shield = weaponId == "ashen_short_sword" ? "emberbulwark_shield" : null;
                files.Add(EmberdelveViewmodelPreview.FirstPersonPattern(evidence + "/" + weaponId + "-rest.png", weaponId, shield, null, -1f, 0f));
                Emberdelve.Data.SwingPatternData pattern = null;
                foreach (var p in weapon.swingPatterns) if (p != null) { pattern = p; break; }
                if (pattern == null) continue;
                var timing = pattern.Timing;
                float[] samples = { timing.Windup, timing.Windup + timing.Active * .5f, timing.ActiveEnd };
                for (int i = 0; i < samples.Length; i++)
                    files.Add(EmberdelveViewmodelPreview.FirstPersonPattern(evidence + "/" + weaponId + "-swing" + i + ".png", weaponId, shield, pattern, samples[i], 0f));
            }
            EmberdelveViewmodelPreview.Sheet(evidence + "/sheet.png", files, 4, 640, 360);
            Debug.Log("[Emberdelve][MeshyWeapons] review captured: " + files.Count + " frames");
        }

        // ------------------------------------------------------------------ crossbow

        public const string CrossbowFittedMesh = Root + "/Crossbow/Crossbow_Fitted.asset";
        public const string CrossbowPrefab = "Assets/Emberdelve/Prefabs/Visual/Weapons/WV_meshy_crossbow.prefab";
        /// <summary>
        /// Model metres -> crossbow root metres. 0.70 puts the prod span (0.77 m) on the authoritative limb box (0.52 m) and keeps the
        /// stock short enough to stay in front of the first-person camera.
        /// </summary>
        public const float CrossbowScale = .70f;
        /// <summary>Where the model's modelled string meets the stock (model metres, measured on this download): the string is cut out.</summary>
        static readonly Vector3 CrossbowNut = new Vector3(-.045f, .02f, 0f);
        /// <summary>The +Z prod tip knob the modelled string is tied to (model metres, measured on this download).</summary>
        static readonly Vector3 CrossbowNock = new Vector3(.139f, .010f, .357f);

        /// <summary>
        /// Fits the generated crossbow over the procedural one (WeaponVisualBuilder), which stays the authority's shape:
        /// - the modelled string is removed (every connected piece lying along the two lines from the prod tips to the nut; the tip knobs
        ///   stay), because the game draws its own string that the reload pulls back to the cocked nock;
        /// - the model is turned into the crossbow root frame (+Z muzzle, X across the prod, Y up), scaled by <see cref="CrossbowScale"/>,
        ///   with the prod tips on the string's rest line (z -0.025, y 0);
        /// - the prefab gets the model's material and no collider; the set records the prefab and the prod tip for the string.
        /// Idempotent. Menu: Emberdelve/Visual/Build Meshy Crossbow.
        /// </summary>
        [MenuItem("Emberdelve/Visual/Build Meshy Crossbow")]
        public static string BuildCrossbow()
        {
            var source = AssetDatabase.LoadAllAssetsAtPath(CrossbowModel);
            Mesh raw = null; float unit = 1f;
            foreach (var asset in source) if (asset is Mesh m) raw = m;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(CrossbowModel);
            if (raw == null || model == null) throw new InvalidOperationException("Crossbow model missing: " + CrossbowModel);
            var filter = model.GetComponentInChildren<MeshFilter>(true);
            if (filter != null) unit = filter.transform.lossyScale.x;

            Vector3[] v = raw.vertices; Vector3[] n = raw.normals; Vector2[] uv = raw.uv; int[] t = raw.triangles;
            for (int i = 0; i < v.Length; i++) v[i] *= unit;

            // Connected pieces (vertices welded by position).
            var weld = new System.Collections.Generic.Dictionary<Vector3Int, int>(); var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 1e5f), Mathf.RoundToInt(v[i].y * 1e5f), Mathf.RoundToInt(v[i].z * 1e5f));
                if (!weld.TryGetValue(k, out id[i])) { id[i] = weld.Count; weld[k] = id[i]; }
            }
            var parent = new int[weld.Count]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int i = 0; i < t.Length; i += 3) { int a = Find(id[t[i]]); parent[Find(id[t[i + 1]])] = a; parent[Find(id[t[i + 2]])] = a; }
            var bounds = new System.Collections.Generic.Dictionary<int, Bounds>();
            for (int i = 0; i < t.Length; i++)
            {
                int r = Find(id[t[i]]);
                if (bounds.TryGetValue(r, out var b)) { b.Encapsulate(v[t[i]]); bounds[r] = b; } else bounds[r] = new Bounds(v[t[i]], Vector3.zero);
            }

            Vector3 tip = CrossbowNock;

            // String pieces: centred on a tip-to-nut line seen from above (within 12 mm), between 15 % and 95 % of the way to the tip.
            var cut = new System.Collections.Generic.HashSet<int>();
            foreach (var pair in bounds)
            {
                Vector3 c = pair.Value.center;
                Vector3 end = new Vector3(tip.x, tip.y, Mathf.Sign(c.z == 0f ? 1f : c.z) * tip.z);
                Vector3 axis = end - CrossbowNut;
                float along = Vector3.Dot(c - CrossbowNut, axis) / axis.sqrMagnitude;
                Vector3 miss = c - (CrossbowNut + axis * along); miss.y = 0f;
                if (along > .15f && along < .95f && miss.magnitude < .012f && pair.Value.size.x < .3f) cut.Add(pair.Key);
            }

            // Into the crossbow root frame: model +X (front) -> +Z, model Z (across) -> -X, prod tips on (+-x, 0, -0.025).
            Quaternion turn = Quaternion.Euler(0f, -90f, 0f);
            Vector3 pivot = new Vector3(tip.x, tip.y, 0f);
            Vector3 place = new Vector3(0f, 0f, -.025f);
            var keep = new System.Collections.Generic.List<int>(); var remap = new int[v.Length];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            var verts = new System.Collections.Generic.List<Vector3>(); var norms = new System.Collections.Generic.List<Vector3>(); var uvs = new System.Collections.Generic.List<Vector2>();
            int removed = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                if (cut.Contains(Find(id[t[i]]))) { removed++; continue; }
                for (int k = 0; k < 3; k++)
                {
                    int s = t[i + k];
                    if (remap[s] < 0)
                    {
                        remap[s] = verts.Count;
                        verts.Add(turn * ((v[s] - pivot) * CrossbowScale) + place);
                        norms.Add(n != null && n.Length == v.Length ? turn * n[s] : Vector3.up);
                        uvs.Add(uv != null && uv.Length == v.Length ? uv[s] : Vector2.zero);
                    }
                    keep.Add(remap[s]);
                }
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(CrossbowFittedMesh);
            bool create = mesh == null;
            if (create) mesh = new Mesh();
            mesh.Clear(); mesh.name = "Crossbow_Fitted";
            mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(keep, 0);
            mesh.RecalculateBounds(); mesh.RecalculateTangents(); mesh.UploadMeshData(false);
            if (create) AssetDatabase.CreateAsset(mesh, CrossbowFittedMesh); else EditorUtility.SetDirty(mesh);

            var go = new GameObject("Crossbow_Model", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(CrossbowModel);
                PrefabUtility.SaveAsPrefabAsset(go, CrossbowPrefab);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }

            Vector3 stringTip = turn * ((new Vector3(tip.x, tip.y, -tip.z) - pivot) * CrossbowScale) + place; // the +X tip
            var set = Emberdelve.Player.WeaponViewModelSet.Load();
            set.crossbowModel = AssetDatabase.LoadAssetAtPath<GameObject>(CrossbowPrefab);
            set.crossbowStringTip = new Vector3(Mathf.Abs(stringTip.x), stringTip.y, stringTip.z);
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            var fitted = mesh.bounds;
            return "crossbow fitted: cut " + cut.Count + " string pieces (" + removed + " of " + t.Length / 3 + " triangles), tip " + set.crossbowStringTip.ToString("F3")
                + ", bounds " + fitted.min.ToString("F3") + ".." + fitted.max.ToString("F3");
        }

        /// <summary>Assigns the weapon's material to every slot of every renderer of an unpacked instance of its model.</summary>
        public static void ApplyMaterial(string modelPath, GameObject instance)
        {
            Material material = MaterialFor(modelPath);
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] materials = renderers[r].sharedMaterials;
                if (materials.Length == 0) materials = new Material[1];
                for (int m = 0; m < materials.Length; m++) materials[m] = material;
                renderers[r].sharedMaterials = materials;
            }
        }
    }
}
#endif
