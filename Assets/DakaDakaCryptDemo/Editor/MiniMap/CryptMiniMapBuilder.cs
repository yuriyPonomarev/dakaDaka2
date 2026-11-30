using System;
using System.Collections.Generic;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Feedback;
using Emberdelve.Flow;
using Emberdelve.Interaction;
using Emberdelve.Level;
using Emberdelve.Player;
using Emberdelve.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DakaDaka.CryptDemo.EditorTools
{
    /// <summary>
    /// The crypt mini-map: six 32 m modules in a 3 x 2 grid (south row: Cemetery (start), Corridors, Low Pyramid;
    /// north row: Library, Chapel, Vault (boss, exit portal)) in the Processional Crypt study look, wired to the raid's
    /// offline game like the demo scenes. Module footprint, wall height and the socket convention follow the decoded
    /// reference (see MiniMapFrame.cs); the arrangement and which doorways are open or collapsed are our own plan.
    /// </summary>
    public static partial class CryptDemoBuilder
    {
        public const string MiniScenePath = Root + "/CryptMiniMap.unity";
        public const string MiniGeneratedPath = Root + "/CryptMiniMap_Generated.asset";
        // 30 Nov: grown from 3 x 2 to 5 x 2 with the east wing (pit hall, prison tower, torture rooms, urn chamber)
        private const int MiniCols = 5, MiniRows = 2;
        /// <summary>The giant skull turns to watch the player (off: the owner asked to keep it still for now).</summary>
        private static readonly bool SkullGaze = false;
        private static readonly Vector3 MiniOrigin = new Vector3(-48f, 0f, -16f);

        /// <summary>Study props harvested once per build, shared by every module.</summary>
        private static Kit miniKit;

        private static readonly (string id, int col, int row, Action<MiniModule> build)[] MiniPlan =
        {
            ("Cemetery", 0, 0, MM_Cemetery), ("Corridors", 1, 0, MM_Corridors), ("Pyramid", 2, 0, MM_Pyramid),
            ("Library", 0, 1, MM_Library), ("Chapel", 1, 1, MM_Chapel), ("Vault", 2, 1, MM_Vault),
            ("PitHall", 3, 0, MM_PitHall), ("Torture", 4, 0, MM_Torture),
            ("Prison", 3, 1, MM_Prison), ("Urns", 4, 1, MM_Urns)
        };

        /// <summary>
        /// Shared edges: module a's side (E or N) against module b; state of socket k0 (-8 m along) and k1 (+8 m).
        /// Both modules use the same along axis on a shared edge, so the socket indices match.
        /// </summary>
        private static readonly (string a, int side, string b, Socket k0, Socket k1)[] MiniEdges =
        {
            ("Cemetery", 1, "Corridors", Socket.Open, Socket.Collapsed),
            ("Corridors", 1, "Pyramid", Socket.Open, Socket.Open),
            ("Library", 1, "Chapel", Socket.Collapsed, Socket.Open),
            ("Chapel", 1, "Vault", Socket.Open, Socket.Collapsed),
            ("Cemetery", 2, "Library", Socket.Open, Socket.Collapsed),
            ("Corridors", 2, "Chapel", Socket.Collapsed, Socket.Open),
            ("Pyramid", 2, "Vault", Socket.Collapsed, Socket.Open),
            // east wing: one way in from the stepped altar, then a loop pit hall -> prison -> urns -> torture -> pit hall
            ("Pyramid", 1, "PitHall", Socket.Open, Socket.Wall),
            ("PitHall", 2, "Prison", Socket.Open, Socket.Collapsed),
            ("PitHall", 1, "Torture", Socket.Collapsed, Socket.Open),
            ("Prison", 1, "Urns", Socket.Open, Socket.Wall),
            ("Torture", 2, "Urns", Socket.Wall, Socket.Open)
        };

        [MenuItem("DakaDaka/Crypt Demo/Build Mini Map")]
        public static void BuildMiniMapMenu() { Debug.Log(BuildMiniMap(false)); }

        public static string BuildMiniMap(bool keepOpen)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Leave Play mode first.";
            if (Shader.Find("DakaDaka/Crypt Demo/Faceted Surface") == null) return "The demo shader is not imported yet.";
            int gridWidth = MiniCols * 32, gridHeight = MiniRows * 32;
            Scene previous = SceneManager.GetActiveScene();
            Scene old = SceneManager.GetSceneByPath(MiniScenePath);
            if (old.IsValid() && old.isLoaded)
            {
                if (SceneManager.sceneCount == 1) return "The mini-map scene is the only open scene; open another scene first.";
                EditorSceneManager.CloseScene(old, true);
            }

            raidStyle = false;
            currentMat = 0;
            rng = new System.Random(20261130);
            generated = new List<UnityEngine.Object>();
            solids = new List<Solid>();
            var report = new System.Text.StringBuilder();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var config = AssetDatabase.LoadAssetAtPath<GameConfig>(Data + "/EmberdelveGameConfig.asset");
                var warrior = AssetDatabase.LoadAssetAtPath<CharacterClassData>(Data + "/Class_Warrior.asset");
                var archerClass = AssetDatabase.LoadAssetAtPath<CharacterClassData>(Data + "/Class_Archer.asset");
                var servitor = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_HollowServitor.asset");
                if (config == null || warrior == null || servitor == null) return "Raid data assets are missing.";

                var layout = ScriptableObject.CreateInstance<DungeonLayoutData>();
                layout.name = "CryptMiniMap_Layout";
                layout.levelName = "Crypt Mini Map";
                layout.gridWidth = gridWidth; layout.gridHeight = gridHeight; layout.cellSize = 1;
                layout.origin = MiniOrigin;

                if (AssetDatabase.LoadMainAssetAtPath(MiniGeneratedPath) != null) AssetDatabase.DeleteAsset(MiniGeneratedPath);
                stoneMat = MakeMaterial("CryptMiniMap_Stone", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/ProcessionalStandard.png"), 0.40f);
                castMat = MakeMaterial("CryptMiniMap_Cast", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/Cast/CastPalette.png"), 0.40f);
                handsMat = MakeMaterial("CryptMiniMap_Hands", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/ProcessionalStandard.png"), 0.145f);
                var portalMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "CryptMiniMap_Portal" };
                portalMat.SetColor("_BaseColor", new Color(0.35f, 0.85f, 0.95f, 1f));
                UnityEngine.Object container = stoneMat;
                AssetDatabase.CreateAsset(stoneMat, MiniGeneratedPath);
                AssetDatabase.AddObjectToAsset(castMat, stoneMat);
                AssetDatabase.AddObjectToAsset(handsMat, stoneMat);
                AssetDatabase.AddObjectToAsset(portalMat, stoneMat);
                AssetDatabase.AddObjectToAsset(layout, stoneMat);
                GameObject enemyVisual = BuildSentryPrefab();

                RenderSettings.skybox = null;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.10f, 0.12f, 0.15f);
                RenderSettings.fog = false;
                RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                RenderSettings.reflectionIntensity = 0f;

                // ---- modules: sockets, the module's own method, then its shell
                miniKit = LoadKit();
                var world = new GameObject("CryptMiniMap");
                var modules = new Dictionary<string, MiniModule>();
                foreach (var plan in MiniPlan)
                {
                    var root = new GameObject("Module_" + plan.id);
                    root.transform.SetParent(world.transform, false);
                    var props = new GameObject("Props");
                    props.transform.SetParent(root.transform, false);
                    modules[plan.id] = new MiniModule
                    {
                        id = plan.id,
                        c = MiniOrigin + new Vector3(plan.col * 32f + 16f, 0f, plan.row * 32f + 16f),
                        props = props.transform
                    };
                }
                foreach (var e in MiniEdges)
                {
                    MiniModule a = modules[e.a], b = modules[e.b];
                    int opposite = (e.side + 2) % 4;
                    a.sockets[e.side * 2] = e.k0; a.sockets[e.side * 2 + 1] = e.k1;
                    b.sockets[opposite * 2] = e.k0; b.sockets[opposite * 2 + 1] = e.k1;
                }

                int totalTris = 0;
                foreach (var plan in MiniPlan)
                {
                    MiniModule m = modules[plan.id];
                    int solidsBefore = solids.Count;
                    plan.build(m);
                    MiniFogs(m);
                    Shell(m);
                    Mesh mesh = m.g.ToMesh("CryptMiniMap_" + m.id);
                    generated.Add(mesh);
                    Transform root = m.props.parent;
                    Prop(root, "Architecture", mesh, stoneMat, Vector3.zero, Quaternion.identity);
                    int tris = mesh.triangles.Length / 3;
                    totalTris += tris;
                    report.Append(" " + m.id + ": " + tris + " architecture triangles, " + (solids.Count - solidsBefore) + " colliders, "
                        + m.lamps.Count + " lamps, " + m.posts.Count + " posts, " + m.chests.Count + " chests" + (tris > 120000 ? " OVER BUDGET" : "") + ".");
                }

                // ---- the giant skull watching the player: built (CryptSkullGaze) but switched off by the owner for now
                // (30 Nov, "давай пока не поворачивать череп"). Set SkullGaze = true to re-hang it on its crown pivot.
                Transform skullProp = SkullGaze ? modules["Pyramid"].props.Find("Giant skull") : null;
                if (skullProp != null)
                {
                    const float crown = 2.9f;
                    var pivot = new GameObject("Giant skull (gaze pivot)");
                    pivot.transform.SetParent(skullProp.parent, false);
                    pivot.transform.SetPositionAndRotation(skullProp.position + Vector3.up * crown, skullProp.rotation);
                    skullProp.SetParent(pivot.transform, true);
                    skullProp.localPosition = new Vector3(0f, -crown, 0f);
                    skullProp.localRotation = Quaternion.identity;
                    pivot.AddComponent<CryptSkullGaze>();
                }

                // ---- colliders
                int levelLayer = LayerMask.NameToLayer(GameConfig.LevelLayerName);
                var collision = new GameObject("Collision");
                collision.transform.SetParent(world.transform, false);
                foreach (Solid s in solids)
                {
                    var go = new GameObject(s.name);
                    go.transform.SetParent(collision.transform, false);
                    go.transform.position = (s.min + s.max) / 2f;
                    if (levelLayer >= 0) go.layer = levelLayer;
                    go.AddComponent<BoxCollider>().size = s.max - s.min;
                }
                Physics.SyncTransforms();

                // ---- start and exit
                MiniModule startModule = modules["Cemetery"], exitModule = modules["Vault"];
                Vector3 start = float.IsNaN(startModule.start.x) ? startModule.c + Vector3.up * 0.1f : startModule.start;
                Vector3 exit = float.IsNaN(exitModule.exit.x) ? exitModule.c : exitModule.exit;
                Vector2Int startCell = layout.CellFromWorld(start), exitCell = layout.CellFromWorld(exit);
                layout.playerStartCell = startCell;
                layout.playerSpawns.Add(startCell);
                layout.extractionCell = exitCell;

                // ---- navigation
                var grid = ScriptableObject.CreateInstance<NavGridData>();
                grid.name = "CryptMiniMap_NavGrid";
                grid.width = gridWidth; grid.height = gridHeight; grid.cellSize = 1f; grid.origin = MiniOrigin; grid.navPlaneHeight = 0f;
                grid.mask = new string('.', grid.width * grid.height);
                int levelMask = config.levelMask.value != 0 ? config.levelMask.value : LayerMask.GetMask(GameConfig.LevelLayerName);
                NavGridSurface.Bake(grid, collision.transform, levelMask);
                AssetDatabase.AddObjectToAsset(grid, container);
                HashSet<VectorInt> reach = MiniReach(grid, start);
                report.Append(" Nav: " + reach.Count + " cells reachable from the start;");
                foreach (var plan in MiniPlan)
                {
                    int count = 0;
                    foreach (VectorInt c in reach)
                        if (c.x / 32 == plan.col && c.y / 32 == plan.row) count++;
                    report.Append(" " + plan.id + " " + count + ";");
                }
                report.Append(" exit " + (reach.Contains(grid.CellFromWorld(exit)) ? "reachable" : "NOT REACHABLE") + ".");

                // ---- the raid's managers and player
                var master = new GameObject("Game_Master");
                var authority = master.AddComponent<LocalCombatAuthority>();
                SetRef(authority, "config", config);
                master.AddComponent<HudController>();
                master.AddComponent<ResultScreenController>();
                master.AddComponent<FeedbackDirector>();
                PlayerRig rig = BuildPlayer(config, start, out Camera camera);
                BuildFirstPerson(camera, rig);
                var director = master.AddComponent<RunDirector>();
                SetRef(director, "config", config);
                SetRef(director, "fallbackClass", warrior);
                SetRef(director, "playerRig", rig);
                SetRef(director, "layout", layout);
                var so = new SerializedObject(director);
                SerializedProperty approved = so.FindProperty("approvedClasses");
                if (approved != null)
                {
                    approved.arraySize = archerClass != null ? 2 : 1;
                    approved.GetArrayElementAtIndex(0).objectReferenceValue = warrior;
                    if (archerClass != null) approved.GetArrayElementAtIndex(1).objectReferenceValue = archerClass;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // ---- exit portal: the raid's own extraction interactable on the vault's portal
                var portal = GameObject.CreatePrimitive(PrimitiveType.Quad);
                portal.name = "Gate_Portal";
                portal.transform.SetParent(world.transform, false);
                portal.transform.SetPositionAndRotation(exit + Vector3.up * 1.25f, Quaternion.Euler(0, exitModule.exitYaw, 0));
                portal.transform.localScale = new Vector3(1.6f, 2.4f, 1f);
                UnityEngine.Object.DestroyImmediate(portal.GetComponent<Collider>());
                portal.GetComponent<MeshRenderer>().sharedMaterial = portalMat;
                var gate = new GameObject("ExtractionPoint");
                gate.transform.SetParent(portal.transform, false);
                int interactLayer = LayerMask.NameToLayer(GameConfig.InteractLayerName);
                if (interactLayer >= 0) gate.layer = interactLayer;
                var trigger = gate.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(1f, 1f, 0.8f);
                var glow = new GameObject("Glow").AddComponent<Light>();
                glow.transform.SetParent(gate.transform, false);
                glow.transform.localPosition = new Vector3(0, 0, -0.4f);
                glow.type = LightType.Point; glow.color = new Color(0.45f, 0.85f, 1f); glow.range = 7f; glow.intensity = 3f;
                var point = gate.AddComponent<ExtractionPoint>();
                SetRef(point, "config", config);
                SetRef(point, "sinkBehaviour", director);
                SetRef(point, "glowLight", glow);
                SetRef(point, "portalRenderer", portal.GetComponent<MeshRenderer>());

                // ---- chests: the loot table and materials of the raid's first Ashen Halls chest
                var raidLayout = AssetDatabase.LoadAssetAtPath<DungeonLayoutData>(Data + "/DungeonLayout_AshenHalls.asset");
                ChestSpawnSpec template = raidLayout != null && raidLayout.chestSpawns != null && raidLayout.chestSpawns.Count > 0 ? raidLayout.chestSpawns[0] : null;
                int seed = 401;
                foreach (var plan in MiniPlan)
                    foreach (Vector3 c in modules[plan.id].chests)
                    {
                        Vector2Int cell = layout.CellFromWorld(c);
                        bool ok = grid.IsWalkable(cell.x, cell.y) && reach.Contains(new VectorInt(cell.x, cell.y));
                        if (template == null) { report.Append(" no chest template;"); break; }
                        layout.chestSpawns.Add(new ChestSpawnSpec { cell = cell, variant = template.variant, seed = seed++, lootTable = template.lootTable, bodyMaterial = template.bodyMaterial, lidMaterial = template.lidMaterial });
                        if (!ok) report.Append(" chest " + plan.id + " " + cell + " NOT REACHABLE;");
                    }

                // ---- monsters
                var knight = AssetDatabase.LoadAssetAtPath<EnemyData>(KnightDataPath);
                var knightVisual = AssetDatabase.LoadAssetAtPath<GameObject>(KnightPrefabPath);
                var enemies = new GameObject("Enemies");
                foreach (var plan in MiniPlan)
                    foreach (var post in modules[plan.id].posts)
                    {
                        bool isKnight = post.boss && knight != null && knightVisual != null;
                        EnemyAgent agent = EnemyAgent.CreateForFloor(isKnight ? knight : servitor, grid, config, director,
                            enemies.transform, post.p, isKnight ? knightVisual : enemyVisual, post.n);
                        if (agent == null) { report.Append(" FAILED to create " + post.n + "."); continue; }
                        agent.transform.rotation = Quaternion.Euler(0, post.yaw, 0);
                        var tuning = new SerializedObject(agent);
                        SerializedProperty tolerance = tuning.FindProperty("waypointTolerance");
                        if (tolerance != null) { tolerance.floatValue = 0.25f; tuning.ApplyModifiedPropertiesWithoutUndo(); }
                        if (agent.GetComponent<HealthComponent>() == null) agent.gameObject.AddComponent<HealthComponent>();
                        VectorInt cell = grid.CellFromWorld(post.p);
                        if (!grid.IsWalkable(cell.x, cell.y) || !reach.Contains(cell)) report.Append(" " + post.n + " " + cell + " NOT ON REACHABLE NAV.");
                    }

                // ---- lamps: all of them on the streamer, which hands the shader the nearest
                var lampsGo = new GameObject("Lamps");
                lampsGo.transform.SetParent(world.transform, false);
                var lamps = lampsGo.AddComponent<CryptDemoLamps>();
                var stream = lampsGo.AddComponent<CryptMiniMapLamps>();
                var allLamps = new List<CryptDemoLamps.Lamp>();
                var allPools = new List<CryptDemoLamps.Pool>();
                var allShafts = new List<CryptDemoLamps.Shaft>();
                var allFogs = new List<CryptDemoLamps.Fog>();
                foreach (var plan in MiniPlan)
                {
                    allLamps.AddRange(modules[plan.id].lamps);
                    allPools.AddRange(modules[plan.id].pools);
                    allShafts.AddRange(modules[plan.id].shafts);
                    allFogs.AddRange(modules[plan.id].fogs);
                }
                lamps.lamps = allLamps.ToArray();
                FinishLamps(lampsGo, lamps);
                stream.allLamps = allLamps.ToArray();
                stream.allPools = allPools.ToArray();
                stream.allShafts = allShafts.ToArray();
                // fog is rendered by particles now (MiniFogParticles); the shader's analytic banks get none
                stream.allFogs = new CryptDemoLamps.Fog[0];
                MiniFogParticles(world.transform, modules.Values, container);
                var camData = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(camera);
                if (camData != null) camData.requiresDepthTexture = true; // soft fog particles where they meet the floor
                stream.Select(start + Vector3.up * 1.6f);

                foreach (UnityEngine.Object o in generated) AssetDatabase.AddObjectToAsset(o, container);
                EditorUtility.SetDirty(layout);
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene, MiniScenePath);
                report.Insert(0, "Built " + MiniScenePath + " (" + totalTris + " architecture triangles, " + solids.Count + " colliders, "
                    + allLamps.Count + " lamps, " + layout.chestSpawns.Count + " chests).");
            }
            finally
            {
                miniKit = null;
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            if (!keepOpen && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);
            return report.ToString();
        }

        private static HashSet<VectorInt> MiniReach(NavGridData grid, Vector3 from)
        {
            VectorInt start = grid.CellFromWorld(from);
            var seen = new HashSet<VectorInt>();
            if (!grid.IsWalkable(start.x, start.y)) return seen;
            seen.Add(start);
            var queue = new Queue<VectorInt>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                VectorInt c = queue.Dequeue();
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        var nx = new VectorInt(c.x + dx, c.y + dy);
                        if (seen.Contains(nx) || !grid.CanTraverse(c.x, c.y, nx.x, nx.y)) continue;
                        seen.Add(nx);
                        queue.Enqueue(nx);
                    }
            }
            return seen;
        }

        /// <summary>
        /// Still from the mini-map's own camera at a world position: the lamp streamer picks the lamps for that spot first.
        /// </summary>
        public static string MiniCapture(string outPath, int width, int height, Vector3 playerPos, float yaw, float pitch)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Leave Play mode first.";
            Scene scene = SceneManager.GetSceneByPath(MiniScenePath);
            bool opened = false;
            if (!scene.IsValid() || !scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(MiniScenePath, OpenSceneMode.Additive);
                opened = true;
            }
            try
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    var stream = root.GetComponentInChildren<CryptMiniMapLamps>();
                    if (stream != null) { stream.Select(playerPos + Vector3.up * 1.6f); break; }
                }
                // particle fog does not run in edit mode: advance it so the still shows settled puffs
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (var ps in root.GetComponentsInChildren<ParticleSystem>())
                        if (ps.name.Contains(" fog ")) ps.Simulate(20f, true, true, true);
                return Capture(outPath, width, height, playerPos, yaw, pitch, MiniScenePath);
            }
            finally
            {
                if (opened && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
