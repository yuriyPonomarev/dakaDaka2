#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Inventory icons for every catalog item, rendered from the model the game shows: a weapon from the first-person view model the
    /// player holds (WeaponViewModelSet), a potion or bandage from its procedural visual, everything else from the item's world model
    /// (ItemVisualCatalog.worldPrefab). The icon has the item's grid aspect (256 px per cell, transparent), and the model is turned in
    /// the picture plane (0, +-45, 90 degrees ...) to the angle that fills that footprint best: a sword stands up in a 1x3 slot,
    /// a crossbow lies diagonally in a 2x2 one. Written to Art/Models/Equipment/Icons/&lt;itemId&gt;.png and assigned to the
    /// item's ItemVisualCatalog entry (created with only an icon for items that have no world model, e.g. potions).
    /// Menu Emberdelve/Visual/Bake Item Icons, or Bake().
    /// </summary>
    public static class EmberdelveItemIcons
    {
        const string CatalogPath = "Assets/Emberdelve/Resources/Emberdelve/ItemVisualCatalog.asset";
        public const string Folder = "Assets/Emberdelve/Art/Models/Equipment/Icons";
        public const string Evidence = "Logs/acceptance/item-icons-20261126";
        const int CellPixels = 256;
        static readonly float[] Angles = { 0f, 90f, -90f, 45f, -45f, 30f, -30f, 60f, -60f };

        [MenuItem("Emberdelve/Visual/Bake Item Icons")]
        public static void Bake()
        {
            var report = BakeCore(null);
            File.WriteAllLines(Evidence + "/icons.txt", report);
        }

        /// <summary>Re-bakes the icons of these items only (e.g. after their models changed); returns one report line per item.</summary>
        public static List<string> Bake(ICollection<string> itemIds, string evidenceFolder)
        {
            var report = BakeCore(itemIds);
            Directory.CreateDirectory(evidenceFolder);
            File.WriteAllLines(evidenceFolder + "/icons.txt", report);
            return report;
        }

        static List<string> BakeCore(ICollection<string> only)
        {
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(Evidence);
            var items = AssetDatabase.LoadAssetAtPath<ItemCatalog>(EmberdelveAssetLibrary.ItemCatalogPath).Items
                .Where(i => i != null && (only == null || only.Contains(i.itemId))).ToList();
            if (only != null && items.Count != only.Count) throw new InvalidOperationException("Not in the item catalog: " + string.Join(", ", only.Where(id => items.All(i => i.itemId != id))));
            var catalog = AssetDatabase.LoadAssetAtPath<ItemVisualCatalog>(CatalogPath);
            var entries = catalog.entries.ToList();
            var report = new List<string>();
            foreach (var item in items)
            {
                string path = Folder + "/" + item.itemId + ".png";
                string how = Render(item, entries.FirstOrDefault(e => e != null && e.itemId == item.itemId), path);
                if (how == null) { report.Add(item.itemId + " skipped (no model)"); continue; }
                Import(path);
                var entry = entries.FirstOrDefault(e => e != null && e.itemId == item.itemId);
                if (entry == null) { entry = new ItemVisualCatalog.Entry { itemId = item.itemId }; entries.Add(entry); }
                entry.icon = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (entry.icon == null) throw new InvalidOperationException("Icon did not import: " + path);
                report.Add(item.itemId + " " + item.gridFootprint.x + "x" + item.gridFootprint.y + " " + how);
            }
            catalog.entries = entries.ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log("[ItemIcons] baked " + report.Count(r => !r.Contains("skipped")) + " of " + items.Count);
            return report;
        }

        static void Import(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
        }

        /// <summary>Builds the shown model under <paramref name="root"/>; returns how it was sourced, or null.</summary>
        static string Model(ItemData item, ItemVisualCatalog.Entry entry, Transform root, out Quaternion presentation)
        {
            presentation = Quaternion.Euler(8f, -18f, 0f);
            var weapon = item.grantedWeapon;
            if (weapon != null)
            {
                var view = WeaponViewModelSet.Load()?.Find(weapon.weaponId);
                if (view != null && view.prefab != null)
                {
                    var shown = (GameObject)PrefabUtility.InstantiatePrefab(view.prefab);
                    shown.transform.SetParent(root, false);
                    // View models: grip at the origin, tip +Y, blade face +Z: the flat of the blade faces the camera.
                    presentation = Quaternion.Euler(0f, 160f, 0f);
                    return "view model " + view.prefab.name;
                }
            }
            if (item.IsBandage) { BandageVisual.Create(item, root); return "bandage visual"; }
            if (item.healAmount > 0) { PotionBottleVisual.Create(item, root); presentation = Quaternion.Euler(6f, -15f, 0f); return "potion visual"; }
            if (EmberdelveAmmunitionModels.TryIconModel(item, root, out Quaternion upright)) { presentation = upright; return EmberdelveAmmunitionModels.HandfulIcon; }
            if (entry != null && entry.worldPrefab != null)
            {
                var shown = (GameObject)PrefabUtility.InstantiatePrefab(entry.worldPrefab);
                shown.transform.SetParent(root, false);
                if (item.equipSlot == EquipmentSlot.Head) presentation = Quaternion.Euler(10f, -25f, 0f);
                return "world model " + entry.worldPrefab.name;
            }
            return null;
        }

        static string Render(ItemData item, ItemVisualCatalog.Entry entry, string path)
        {
            var preview = new PreviewRenderUtility();
            var root = new GameObject("Icon_" + item.itemId);
            Texture2D texture = null;
            try
            {
                var pivot = new GameObject("Pivot").transform; pivot.SetParent(root.transform, false);
                string how = Model(item, entry, pivot, out Quaternion presentation);
                if (how == null) return null;
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
                foreach (var collider in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
                preview.AddSingleGO(root);

                int columns = Mathf.Max(1, item.gridFootprint.x), rows = Mathf.Max(1, item.gridFootprint.y);
                float aspect = columns / (float)rows;
                // Choose the in-plane angle that fills the footprint best (a small bias keeps the authored pose on ties).
                float bestScore = -1f, bestAngle = 0f; Vector2 bestMin = default, bestMax = default;
                // Long gear (weapons, ammunition) may turn to fill its slot; worn pieces, bottles and trinkets stand upright.
                // Loose arrows and bolts stand upright in their tall slot (owner, 7 Dec 2026), never along its diagonal.
                bool turn = how != EmberdelveAmmunitionModels.HandfulIcon &&
                    (item.kind == ItemKind.AmmoPack || item.IsRecoveredAmmo || item.equipSlot == EquipmentSlot.Weapon);
                foreach (float angle in turn ? Angles : new[] { 0f })
                {
                    root.transform.rotation = Quaternion.Euler(0f, 0f, angle) * presentation;
                    Extents(root, out Vector2 min, out Vector2 max);
                    Vector2 size = max - min;
                    float score = Mathf.Min(aspect / Mathf.Max(1e-4f, size.x), 1f / Mathf.Max(1e-4f, size.y)) * (angle == 0f ? 1.04f : 1f);
                    if (score > bestScore) { bestScore = score; bestAngle = angle; bestMin = min; bestMax = max; }
                }
                root.transform.rotation = Quaternion.Euler(0f, 0f, bestAngle) * presentation;
                Vector2 center = (bestMin + bestMax) * .5f, extent = bestMax - bestMin;

                var camera = preview.camera;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(extent.y * .5f, extent.x * .5f / aspect) * 1.1f;
                camera.nearClipPlane = .01f; camera.farClipPlane = 40f;
                camera.transform.SetPositionAndRotation(new Vector3(center.x, center.y, 10f), Quaternion.Euler(0f, 180f, 0f));
                preview.lights[0].intensity = 2.4f;
                preview.lights[0].color = new Color(1f, .88f, .72f);
                preview.lights[0].transform.rotation = Quaternion.LookRotation(new Vector3(.55f, -.6f, -.6f));
                preview.lights[1].intensity = 1.3f;
                preview.lights[1].color = new Color(.62f, .72f, 1f);
                preview.lights[1].transform.rotation = Quaternion.LookRotation(new Vector3(-.6f, .1f, .8f));
                preview.ambientColor = new Color(.30f, .29f, .28f);

                int width = columns * CellPixels, height = rows * CellPixels;
                preview.BeginStaticPreview(new Rect(0, 0, width, height));
                preview.Render(true);
                var target = camera.targetTexture;
                var previous = RenderTexture.active;
                RenderTexture.active = target;
                texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, true);
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply();
                RenderTexture.active = previous;
                Object.DestroyImmediate(preview.EndStaticPreview());
                var pixels = texture.GetPixels();
                if (QualitySettings.activeColorSpace == ColorSpace.Linear && !target.sRGB)
                    for (int i = 0; i < pixels.Length; i++) { var a = pixels[i].a; pixels[i] = pixels[i].gamma; pixels[i].a = a; }
                // The preview target can be larger than asked (display scaling): resample to the exact footprint size.
                var final = Resample(pixels, target.width, target.height, width, height);
                var output = new Texture2D(width, height, TextureFormat.RGBA32, false);
                output.SetPixels(final); output.Apply();
                File.WriteAllBytes(path, output.EncodeToPNG());
                Object.DestroyImmediate(output);
                return how + " angle " + bestAngle;
            }
            finally
            {
                if (texture != null) Object.DestroyImmediate(texture);
                Object.DestroyImmediate(root);
                preview.Cleanup();
            }
        }

        /// <summary>Picture-plane extents (camera looks down -Z from +Z, so screen x is world -x).</summary>
        static void Extents(GameObject root, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue); max = new Vector2(float.MinValue, float.MinValue);
            bool any = false;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<Renderer>() == null || !filter.GetComponent<Renderer>().enabled) continue;
                var m = filter.transform.localToWorldMatrix;
                foreach (var v in filter.sharedMesh.vertices) { var p = m.MultiplyPoint3x4(v); Add(ref min, ref max, p); any = true; }
            }
            foreach (var skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skinned.sharedMesh == null) continue;
                var baked = new Mesh(); skinned.BakeMesh(baked, true);
                var m = skinned.transform.localToWorldMatrix;
                foreach (var v in baked.vertices) { Add(ref min, ref max, m.MultiplyPoint3x4(v)); any = true; }
                Object.DestroyImmediate(baked);
            }
            if (!any) { min = -Vector2.one * .1f; max = Vector2.one * .1f; }
        }

        static void Add(ref Vector2 min, ref Vector2 max, Vector3 p)
        {
            // Screen right = world -x for a camera at +Z looking toward -Z.
            var s = new Vector2(p.x, p.y);
            min = Vector2.Min(min, s); max = Vector2.Max(max, s);
        }

        /// <summary>Box-filtered resample with premultiplied alpha (no dark fringes on the transparent edge).</summary>
        static Color[] Resample(Color[] source, int sw, int sh, int dw, int dh)
        {
            if (sw == dw && sh == dh) return source;
            var result = new Color[dw * dh];
            float fx = sw / (float)dw, fy = sh / (float)dh;
            for (int y = 0; y < dh; y++)
                for (int x = 0; x < dw; x++)
                {
                    int x0 = Mathf.FloorToInt(x * fx), x1 = Mathf.Max(x0 + 1, Mathf.FloorToInt((x + 1) * fx));
                    int y0 = Mathf.FloorToInt(y * fy), y1 = Mathf.Max(y0 + 1, Mathf.FloorToInt((y + 1) * fy));
                    float r = 0, g = 0, b = 0, a = 0; int n = 0;
                    for (int yy = y0; yy < Mathf.Min(y1, sh); yy++)
                        for (int xx = x0; xx < Mathf.Min(x1, sw); xx++)
                        {
                            var c = source[yy * sw + xx];
                            r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a; n++;
                        }
                    result[y * dw + x] = a > 1e-5f ? new Color(r / a, g / a, b / a, a / n) : Color.clear;
                }
            return result;
        }

        /// <summary>Review sheet: every icon on a dark slot grid at its footprint, as the inventory lays them out.</summary>
        public static string Sheet()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemVisualCatalog>(CatalogPath);
            var items = AssetDatabase.LoadAssetAtPath<ItemCatalog>(EmberdelveAssetLibrary.ItemCatalogPath).Items.Where(i => i != null).ToList();
            const int cell = 96, columns = 16;
            // Shelf packing of footprints into a 16-cell-wide board.
            var placed = new List<(ItemData item, int x, int y)>();
            int cx = 0, cy = 0, rowHeight = 0;
            foreach (var item in items.OrderByDescending(i => i.gridFootprint.y).ThenBy(i => i.itemId))
            {
                int w = item.gridFootprint.x, h = item.gridFootprint.y;
                if (cx + w > columns) { cx = 0; cy += rowHeight; rowHeight = 0; }
                placed.Add((item, cx, cy)); cx += w; rowHeight = Mathf.Max(rowHeight, h);
            }
            int boardH = (cy + rowHeight) * cell, boardW = columns * cell;
            var board = new Color[boardW * boardH];
            for (int i = 0; i < board.Length; i++) board[i] = new Color(.075f, .066f, .058f, 1f);
            foreach (var (item, gx, gy) in placed)
            {
                int w = item.gridFootprint.x * cell, h = item.gridFootprint.y * cell;
                int ox = gx * cell, oy = boardH - (gy * cell + h);
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    bool edge = x < 2 || y < 2 || x >= w - 2 || y >= h - 2;
                    board[(oy + y) * boardW + ox + x] = edge ? new Color(.35f, .30f, .22f, 1f) : new Color(.12f, .105f, .09f, 1f);
                }
                if (!catalog.TryGet(item.itemId, out var entry) || entry.icon == null) continue;
                var src = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/" + item.itemId + ".png");
                if (src == null) continue;
                var copy = new Texture2D(2, 2); copy.LoadImage(File.ReadAllBytes(Folder + "/" + item.itemId + ".png"));
                var pixels = Resample(copy.GetPixels(), copy.width, copy.height, w - 8, h - 8);
                for (int y = 0; y < h - 8; y++) for (int x = 0; x < w - 8; x++)
                {
                    var c = pixels[y * (w - 8) + x];
                    int index = (oy + 4 + y) * boardW + ox + 4 + x;
                    board[index] = Color.Lerp(board[index], new Color(c.r, c.g, c.b, 1f), c.a);
                }
                Object.DestroyImmediate(copy);
            }
            var texture = new Texture2D(boardW, boardH, TextureFormat.RGBA32, false);
            texture.SetPixels(board); texture.Apply();
            Directory.CreateDirectory(Evidence);
            string path = Evidence + "/inventory-icons.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            return path;
        }
    }
}
#endif
