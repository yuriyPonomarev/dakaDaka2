#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Ground and inventory models of the arrow and bolt items, built from the same low-poly arrow and bolt the game draws in flight,
    /// on the string, in the hip quiver and in the crossbow (<see cref="AmmunitionGeometry"/>): one shaft on the ground, an upright
    /// handful of three in the icon. Saves Art/Models/Loot/&lt;itemId&gt;_Ammunition.asset and overwrites the existing
    /// Prefabs/Items/Loot/Loot_&lt;itemId&gt;.prefab (same GUID, so the visual catalog keeps pointing at it), then re-bakes the two
    /// inventory icons (<see cref="EmberdelveItemIcons"/>). Batch: <see cref="BuildBatch"/>; review: <see cref="RenderReview"/>.
    /// </summary>
    public static class EmberdelveAmmunitionModels
    {
        const string Art = "Assets/Emberdelve/Art/Models/Loot";
        const string Prefabs = "Assets/Emberdelve/Prefabs/Items/Loot";
        const string MaterialPath = "Assets/Emberdelve/Resources/" + AmmunitionGeometry.MaterialResource + ".mat";
        public const string Review = "Logs/review/ammunition-20261207";

        static readonly (string id, AmmunitionKind kind)[] Items =
        {
            ("recovered_arrow", AmmunitionKind.Arrow), ("recovered_bolt", AmmunitionKind.Bolt),
        };

        /// <summary>Items whose ground model this builder owns (EmberdelveLootModels leaves them alone).</summary>
        public static bool Owns(string itemId) => Items.Any(i => i.id == itemId);

        /// <summary>How <see cref="EmberdelveItemIcons"/> reports an icon built by <see cref="TryIconModel"/>; such an icon is never turned.</summary>
        public const string HandfulIcon = "loose handful";

        /// <summary>
        /// The inventory icon of loose arrows and bolts (one round per item, a tall 1x3 or 1x2 slot): a handful of three shafts standing
        /// upright, heads up, the nocks gathered at the bottom and the heads fanned a few degrees, each shaft rolled differently so the
        /// vanes read. The ground model stays one shaft. False for any other item.
        /// </summary>
        public static bool TryIconModel(ItemData item, Transform root, out Quaternion presentation)
        {
            presentation = Quaternion.Euler(4f, -16f, 0f);
            if (item == null || !item.IsRecoveredAmmo) return false;
            var match = Items.FirstOrDefault(i => i.id == item.itemId);
            if (match.id == null) return false;
            bool arrow = match.kind == AmmunitionKind.Arrow;
            float length = arrow ? AmmunitionGeometry.ArrowLength : AmmunitionGeometry.BoltLength;
            float fan = arrow ? 2.4f : 4.2f, spacing = arrow ? .016f : .017f;
            for (int i = 0; i < 3; i++)
            {
                float k = i - 1;
                var shaft = new GameObject("Shaft" + i).transform;
                shaft.SetParent(root, false);
                // Outer shafts a little behind the middle one, so the vanes overlap on screen instead of passing through each other.
                shaft.localPosition = new Vector3(k * spacing, -length * .5f + (k == 0 ? .018f : k * .006f), k == 0 ? .010f : -.006f);
                // Nock to head along +Y, vanes facing the camera (+Z), fanned outwards in the picture plane, rolled on the shaft.
                shaft.localRotation = Quaternion.AngleAxis(-k * fan, Vector3.forward)
                    * Quaternion.LookRotation(Vector3.up, Vector3.forward) * Quaternion.AngleAxis(i * 52f + 24f, Vector3.forward);
                AmmunitionGeometry.CreateModel(shaft, match.kind, length, null);
            }
            return true;
        }

        public static void BuildBatch()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Emberdelve/Scenes/Lobby.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
            Build();
            RenderReview();
        }

        public static void RenderReviewBatch()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Emberdelve/Scenes/Lobby.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
            RenderReview();
        }

        [MenuItem("Emberdelve/Visual/Build Ammunition Models And Icons")]
        public static void Build()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null) throw new InvalidOperationException("Missing " + MaterialPath);
            Directory.CreateDirectory(Review);
            var report = new List<string>();
            foreach (var (id, kind) in Items)
            {
                float length = kind == AmmunitionKind.Arrow ? AmmunitionGeometry.ArrowLength : AmmunitionGeometry.BoltLength;
                Mesh built = AmmunitionGeometry.Build(kind, length);
                Mesh mesh = SaveMesh(built, Art + "/" + id + "_Ammunition.asset");
                // Refill the existing prefab, so its root keeps the file ID the visual catalog points at.
                string path = Prefabs + "/Loot_" + id + ".prefab";
                bool existed = File.Exists(path);
                GameObject root = existed ? PrefabUtility.LoadPrefabContents(path) : new GameObject("Loot_" + id);
                try
                {
                    for (int c = root.transform.childCount - 1; c >= 0; c--) Object.DestroyImmediate(root.transform.GetChild(c).gameObject);
                    var model = new GameObject("Ammunition", typeof(MeshFilter), typeof(MeshRenderer));
                    model.transform.SetParent(root.transform, false);
                    // The shaft along +Y: the ground pickup turns +Z up (LootPickup), so it lies flat. The arrow is rolled
                    // 60 degrees so both its broadhead and its fletching read.
                    model.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward)
                        * Quaternion.AngleAxis(kind == AmmunitionKind.Arrow ? 60f : 0f, Vector3.forward);
                    model.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = model.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    Bounds bounds = renderer.bounds;
                    model.transform.localPosition -= bounds.center - root.transform.position;
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    report.Add(id + ": " + kind + " " + length.ToString("0.00") + " m, triangles "
                        + AmmunitionGeometry.TriangleCount(mesh) + ", bounds " + bounds.size.ToString("F3") + ", prefab " + path);
                }
                finally { if (existed) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root); }
                // The per-material meshes of the earlier ground model (EmberdelveLootModels) are no longer used.
                foreach (string old in new[] { "AshWood", "ForgedIron", "GreyFeather", "FlaxCord" })
                    if (AssetDatabase.LoadAssetAtPath<Mesh>(Art + "/" + id + "_" + old + ".asset") != null) AssetDatabase.DeleteAsset(Art + "/" + id + "_" + old + ".asset");
            }
            var catalog = ItemVisualCatalog.Load();
            foreach (var (id, kind) in Items)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "/Loot_" + id + ".prefab");
                if (catalog == null || !catalog.TryGet(id, out var entry) || entry.worldPrefab != prefab)
                    throw new InvalidOperationException("The visual catalog does not point at the rebuilt ground model of " + id);
            }
            foreach (var kind in new[] { AmmunitionKind.Arrow, AmmunitionKind.Bolt })
                foreach (float length in kind == AmmunitionKind.Arrow ? new[] { AmmunitionGeometry.NockedArrowLength, .85f, .45f } : new[] { .5f, AmmunitionGeometry.BoltLength })
                {
                    Mesh m = AmmunitionGeometry.Build(kind, length);
                    report.Add("in game: " + kind + " " + length.ToString("0.00") + " m, " + AmmunitionGeometry.TriangleCount(m) + " triangles, " + m.vertexCount + " vertices");
                    Object.DestroyImmediate(m);
                }
            AssetDatabase.SaveAssets();
            report.AddRange(EmberdelveItemIcons.Bake(Items.Select(i => i.id).ToArray(), Review));
            File.WriteAllLines(Review + "/assets.txt", report);
            Debug.Log("[Ammunition] " + string.Join(" | ", report));
        }

        /// <summary>Writes the mesh to <paramref name="path"/>: a new asset, or the existing one refilled through the Mesh API (its GUID stays).</summary>
        static Mesh SaveMesh(Mesh built, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                built.name = Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(built, path);
                return built;
            }
            existing.Clear();
            existing.SetVertices(built.vertices);
            existing.SetNormals(built.normals);
            existing.SetColors(built.colors);
            var rest = new List<Vector3>(); built.GetUVs(1, rest); existing.SetUVs(1, rest);
            existing.SetTriangles(built.triangles, 0);
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(built);
            return existing;
        }

        // ----------------------------------------------------------------------------------------------------------- review
        /// <summary>
        /// Review frames (Logs/review/ammunition-20261207): the old box arrow against the new arrow and bolt from the side and from above,
        /// close-ups of heads, fletching and nock, the sheaves, the first-person bow (nocking and full draw) and loaded crossbow, both
        /// shafts in flight, the two ground models at a standing player's eye, and the icons on inventory slots.
        /// </summary>
        [MenuItem("Emberdelve/Debug/Render Ammunition Review (Edit Mode)")]
        public static void RenderReview()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[Ammunition] leave Play mode first"); return; }
            Directory.CreateDirectory(Review);
            WeaponData bow = EmberdelveViewmodelPreview.FindWeapon("hollow_bow"), crossbow = EmberdelveViewmodelPreview.FindWeapon("ember_crossbow");
            var bg = new Color(.16f, .16f, .17f);
            var models = new List<string>();

            // Side and top: the old box arrow (as it was built until today), the new arrow at the nocked length and the bolt at the
            // crossbow's length, with a 10 cm scale.
            foreach (bool top in new[] { false, true })
            {
                string path = Review + (top ? "/lineup-top.png" : "/lineup-side.png");
                EmberdelveViewmodelPreview.Capture(path, 1600, 700, 24f, false, (root, camera) =>
                {
                    root.position = MacroOrigin;
                    Vector3 at = root.position + Vector3.up * 1.3f, up = top ? Vector3.forward : Vector3.up;
                    Quaternion along = Quaternion.LookRotation(Vector3.right, Vector3.up);
                    var old = OldBoxArrow(bow, .85f); old.transform.SetParent(root, false);
                    old.transform.SetPositionAndRotation(at + up * .16f, along);
                    var arrow = AmmunitionGeometry.CreateModel(root, AmmunitionKind.Arrow, AmmunitionGeometry.NockedArrowLength, bow.shaftMaterial);
                    arrow.transform.SetPositionAndRotation(at + up * .03f - Vector3.right * .345f, along);
                    var bolt = AmmunitionGeometry.CreateModel(root, AmmunitionKind.Bolt, Mathf.Max(.3f, crossbow.projectileLength), crossbow.shaftMaterial);
                    bolt.transform.SetPositionAndRotation(at - up * .10f - Vector3.right * .25f, along);
                    Scale(root, at - up * .20f - Vector3.right * .345f);
                    Vector3 eye = top ? new Vector3(0f, 1.9f, 0f) : new Vector3(0f, 0f, -1.9f);
                    camera.transform.SetPositionAndRotation(at + eye, Quaternion.LookRotation(-eye, up));
                    camera.backgroundColor = bg;
                    Macro(root, camera);
                }, .02f);
                models.Add(path);
            }
            // Close-ups (camera relative to a point on the shaft, nock at the origin, point along +X).
            var close = new List<(string name, AmmunitionKind kind, float length, float at, Vector3 eye, float fov)>
            {
                ("arrow-head", AmmunitionKind.Arrow, AmmunitionGeometry.NockedArrowLength, .66f, new Vector3(-.05f, .07f, -.16f), 22f),
                ("arrow-head-flat", AmmunitionKind.Arrow, AmmunitionGeometry.NockedArrowLength, .66f, new Vector3(0f, 0f, -.20f), 18f),
                ("arrow-fletching", AmmunitionKind.Arrow, AmmunitionGeometry.NockedArrowLength, .10f, new Vector3(.08f, .10f, -.22f), 30f),
                ("arrow-nock-end", AmmunitionKind.Arrow, AmmunitionGeometry.NockedArrowLength, .0f, new Vector3(-.10f, .015f, -.012f), 20f),
                ("bolt-head", AmmunitionKind.Bolt, .5f, .46f, new Vector3(-.05f, .08f, -.16f), 22f),
                ("bolt-fletching", AmmunitionKind.Bolt, .5f, .06f, new Vector3(.06f, .10f, -.20f), 28f),
            };
            foreach (var c in close)
            {
                string path = Review + "/" + c.name + ".png";
                EmberdelveViewmodelPreview.Capture(path, 960, 960, c.fov, false, (root, camera) =>
                {
                    root.position = MacroOrigin;
                    Vector3 origin = root.position + Vector3.up * 1.3f;
                    var model = AmmunitionGeometry.CreateModel(root, c.kind, c.length, bow.shaftMaterial);
                    model.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(Vector3.right, Vector3.up));
                    Vector3 target = origin + Vector3.right * c.at;
                    camera.transform.SetPositionAndRotation(target + c.eye, Quaternion.LookRotation(-c.eye, Vector3.up));
                    camera.backgroundColor = bg;
                    Macro(root, camera);
                }, .005f);
                models.Add(path);
            }
            // The two ground models, three-quarters from above (as the icon camera sees them, then tilted).
            foreach (var (id, kind) in Items)
            {
                string path = Review + "/model-" + id + ".png";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "/Loot_" + id + ".prefab");
                EmberdelveViewmodelPreview.Capture(path, 960, 960, 26f, false, (root, camera) =>
                {
                    root.position = MacroOrigin;
                    Vector3 at = root.position + Vector3.up * 1.3f;
                    var shown = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    shown.transform.SetParent(root, false);
                    shown.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, 0f, -45f));
                    float d = kind == AmmunitionKind.Arrow ? 1.55f : 1.0f;
                    Vector3 eye = new Vector3(.25f, .35f, .9f).normalized * d;
                    camera.transform.SetPositionAndRotation(at + eye, Quaternion.LookRotation(-eye, Vector3.up));
                    camera.backgroundColor = bg;
                    Macro(root, camera);
                }, .02f);
                models.Add(path);
            }
            EmberdelveViewmodelPreview.Sheet(Review + "/models-sheet.png", models, 4, 480, 480);

            // In the game's cameras.
            var game = new List<string>();
            float fov = 68f;
            var config = AssetDatabase.LoadAssetAtPath<Emberdelve.Core.GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
            if (config != null) fov = config.fieldOfView;
            foreach (var shot in new[] { ("fp-bow-nocking", .17f), ("fp-bow-half", .6f), ("fp-bow-full", 1f) })
            {
                string path = Review + "/" + shot.Item1 + ".png";
                float draw = shot.Item2;
                EmberdelveViewmodelPreview.Capture(path, 960, 540, fov, true, (root, camera) =>
                {
                    camera.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin + new Vector3(0f, 1.66f, 0f), Quaternion.identity);
                    var (driver, rig) = Arms(camera, bow);
                    rig.SetDrawProgress(draw);
                    driver.PoseBow(camera.transform, rig.GetComponentInChildren<BowPresentation>(), draw, -1f);
                }, .05f);
                game.Add(path);
            }
            {
                string path = Review + "/fp-crossbow-loaded.png";
                EmberdelveViewmodelPreview.Capture(path, 960, 540, fov, true, (root, camera) =>
                {
                    camera.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin + new Vector3(0f, 1.66f, 0f), Quaternion.identity);
                    var (driver, rig) = Arms(camera, crossbow);
                    rig.SetCrossbowState(true, false, 0f);
                    driver.PoseCrossbow(camera.transform, rig.transform, false, 0f);
                }, .05f);
                game.Add(path);
            }
            // In flight as ProjectileVisual draws them (thicker than at rest), seen from 3 m beside the line of flight and from behind.
            foreach (var view in new[] { ("flight-side", new Vector3(0f, .2f, -3f)), ("flight-behind", new Vector3(-1.6f, .35f, -.5f)) })
            {
                string path = Review + "/" + view.Item1 + ".png";
                EmberdelveViewmodelPreview.Capture(path, 960, 540, 40f, true, (root, camera) =>
                {
                    Vector3 at = root.position + Vector3.up * 1.5f;
                    var a = ProjectileVisual.SpawnArrow(at + new Vector3(.4f, .25f, 0f), at + new Vector3(30f, .25f, 0f), bow);
                    var b = ProjectileVisual.SpawnArrow(at + new Vector3(.3f, -.25f, 0f), at + new Vector3(30f, -.25f, 0f), crossbow);
                    foreach (var shown in new[] { a, b }) if (shown != null) { shown.transform.SetParent(root, true); Object.DestroyImmediate(shown); }
                    camera.transform.SetPositionAndRotation(at + view.Item2, Quaternion.LookRotation(-view.Item2 + new Vector3(.1f, -.2f, 0f), Vector3.up));
                }, .05f);
                game.Add(path);
            }
            // On the floor as LootPickup lays them (+Z up), from a standing player 1.4 m away.
            {
                string path = Review + "/ground.png";
                EmberdelveViewmodelPreview.Capture(path, 960, 540, 50f, true, (root, camera) =>
                {
                    int i = 0;
                    foreach (var (id, kind) in Items)
                    {
                        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "/Loot_" + id + ".prefab");
                        var shown = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                        shown.transform.SetParent(root, false);
                        shown.transform.localRotation = Quaternion.Euler(0f, 75f + i * 8f, 0f) * Quaternion.Euler(-90f, 0f, 0f);
                        shown.transform.localPosition = new Vector3(0f, .03f, (i - .5f) * .17f + .1f);
                        i++;
                    }
                    Vector3 eye = new Vector3(0f, 1.62f, -1.4f);
                    camera.transform.SetPositionAndRotation(root.position + eye, Quaternion.LookRotation(new Vector3(0f, -1.5f, 1.4f), Vector3.up));
                }, .05f);
                game.Add(path);
            }
            EmberdelveViewmodelPreview.Sheet(Review + "/game-sheet.png", game, 3, 640, 360);
            string icons = EmberdelveItemIcons.Sheet();
            if (File.Exists(icons)) File.Copy(icons, Review + "/inventory-icons.png", true);
            Debug.Log("[Ammunition] review frames in " + Review);
        }

        // The preview scene sits 4 km out (EmberdelveViewmodelPreview.Origin). There the shader's facet normals, taken from screen
        // derivatives of the world position, turn to per-pixel noise once a pixel covers less than a millimetre. The close frames are
        // therefore rendered near the world origin, on a layer of their own that hides the open scene (its lights stay out of reach).
        static readonly Vector3 MacroOrigin = new Vector3(-60f, 0f, -60f);
        const int MacroLayer = 31;

        static void Macro(Transform root, Camera camera)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = MacroLayer;
            camera.cullingMask = 1 << MacroLayer;
        }

        static (FirstPersonArmsDriver driver, WeaponVisualRig rig) Arms(Camera camera, WeaponData weapon)
        {
            WeaponViewModelSet set = WeaponViewModelSet.Load();
            var arms = (GameObject)PrefabUtility.InstantiatePrefab(set.ArmsFor("archer") ?? set.armsPrefab);
            arms.transform.SetParent(camera.transform, false);
            var driver = arms.GetComponent<FirstPersonArmsDriver>();
            driver.Bind(null, camera, set);
            driver.SetWeapons(weapon, null);
            WeaponVisualRig rig = WeaponVisualBuilder.Build(weapon, camera.transform, camera.transform);
            driver.SetVisual(rig);
            var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(EmberdelveFirstPersonArms.ClipPath(FirstPersonArmsDriver.IdleState));
            EmberdelveFirstPersonArms.PoseInstance(arms, idle, .3f);
            return (driver, rig);
        }

        /// <summary>The box arrow ProjectileVisual built until 7 Dec 2026, for the before/after frames.</summary>
        static GameObject OldBoxArrow(WeaponData weapon, float length)
        {
            var root = new GameObject("OldBoxArrow");
            float head = Mathf.Min(.10f, length * .18f);
            Box(root.transform, new Vector3(0, 0, -head * .5f), new Vector3(.012f, .012f, length - head), weapon.shaftMaterial);
            Box(root.transform, new Vector3(0, 0, -length * .5f + .07f), new Vector3(.065f, .003f, .105f), weapon.gripMaterial);
            Box(root.transform, new Vector3(0, 0, -length * .5f + .07f), new Vector3(.003f, .065f, .105f), weapon.gripMaterial);
            Box(root.transform, new Vector3(0, 0, length * .5f - head * .5f), new Vector3(.045f, .011f, head), weapon.edgeMaterial);
            return root;
        }

        static void Box(Transform parent, Vector3 at, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = at; part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>A 10 cm scale bar of 1 cm ticks, starting at <paramref name="start"/> and running along +X.</summary>
        static void Scale(Transform root, Vector3 start)
        {
            var white = new Material(Shader.Find("Universal Render Pipeline/Unlit")); white.SetColor("_BaseColor", new Color(.85f, .82f, .75f));
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(bar.GetComponent<Collider>());
            bar.transform.SetParent(root, true);
            bar.transform.position = start + new Vector3(.05f, 0f, 0f); bar.transform.localScale = new Vector3(.10f, .002f, .002f);
            bar.GetComponent<Renderer>().sharedMaterial = white;
            for (int i = 0; i <= 10; i++)
            {
                var tick = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(tick.GetComponent<Collider>());
                tick.transform.SetParent(root, true);
                tick.transform.position = start + new Vector3(i * .01f, i % 5 == 0 ? .006f : .003f, 0f);
                tick.transform.localScale = new Vector3(.0015f, i % 5 == 0 ? .012f : .006f, .0015f);
                tick.GetComponent<Renderer>().sharedMaterial = white;
            }
        }
    }
}
#endif
