using System;
using System.Collections.Generic;
using System.IO;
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
    /// The random crypt mini-map (owner, 30 Nov: "modules shuffled at random like the network game", a 3 x 3 grid,
    /// doors closed at the start and never opened by monsters).
    ///
    /// The builder bakes every module ONCE, at the origin, into its own prefab (Assets/DakaDakaCryptDemo/MiniMapModules)
    /// with a <see cref="MiniMapModuleData"/> passport, and bakes the three doorway fillers (bricked, rubble, door).
    /// Which of a module's eight doorways can be used is not hand-written: each module is first built with all eight
    /// open, and a socket counts as usable only if a body fits through the doorway and 2.5 m into the room and the
    /// landing joins the room's main floor on the module's own navigation grid. Unusable sockets are then built as
    /// plain wall. The scene holds the raid's offline game and a <see cref="MiniMapAssembler"/>, which plans, places,
    /// fills the doorways, bakes navigation and raises the monsters when the run starts (seed 0: new map every run).
    /// </summary>
    public static partial class CryptDemoBuilder
    {
        public const string MiniScenePath = Root + "/CryptMiniMap.unity";
        public const string MiniGeneratedPath = Root + "/CryptMiniMap_Generated.asset";
        public const string MiniModulesFolder = Root + "/MiniMapModules";
        /// <summary>The same map without the stone material pass (owner, 1 Dec 2026, to compare): its own scene, module
        /// prefabs and generated asset, so the main mini-map is not touched.</summary>
        public const string MiniNoDetailScenePath = Root + "/CryptMiniMap_NoDetail.unity";
        private static string miniScenePath = MiniScenePath, miniGeneratedPath = MiniGeneratedPath, miniModulesFolder = MiniModulesFolder;
        private static string MiniPlugPath(string name) { return miniModulesFolder + "/" + name + ".prefab"; }

        /// <summary>Study props harvested once per build, shared by every module.</summary>
        private static Kit miniKit;
        private static UnityEngine.Object miniContainer;

        private static readonly (string id, MiniMapModuleData.Role role, Action<MiniModule> build)[] MiniCatalog =
        {
            ("Cemetery", MiniMapModuleData.Role.Start, MM_Cemetery), ("Corridors", MiniMapModuleData.Role.Normal, MM_Corridors),
            ("Pyramid", MiniMapModuleData.Role.Normal, MM_Pyramid), ("Library", MiniMapModuleData.Role.Normal, MM_Library),
            ("Chapel", MiniMapModuleData.Role.Normal, MM_Chapel), ("Vault", MiniMapModuleData.Role.Exit, MM_Vault),
            ("PitHall", MiniMapModuleData.Role.Normal, MM_PitHall), ("Torture", MiniMapModuleData.Role.Normal, MM_Torture),
            ("Prison", MiniMapModuleData.Role.Normal, MM_Prison), ("Urns", MiniMapModuleData.Role.Normal, MM_Urns)
        };

        private static void PersistGenerated(UnityEngine.Object o)
        {
            if (o != null && miniContainer != null && !AssetDatabase.Contains(o)) AssetDatabase.AddObjectToAsset(o, miniContainer);
        }

        private static void PersistAllGenerated()
        {
            foreach (UnityEngine.Object o in generated) PersistGenerated(o);
            generated.Clear();
        }

        [MenuItem("DakaDaka/Crypt Demo/Build Mini Map")]
        public static void BuildMiniMapMenu() { Debug.Log(BuildMiniMap(false)); }

        [MenuItem("DakaDaka/Crypt Demo/Build Mini Map (No Stone Detail)")]
        public static void BuildMiniMapNoDetailMenu() { Debug.Log(BuildMiniMap(false, 1, false)); }

        /// <summary>
        /// <paramref name="stoneDetail"/> false: the same forms and light, without the last pass on the stone's material
        /// (relief, cracks, wear, moss; study props keep their own colours), into CryptMiniMap_NoDetail.unity with its own
        /// prefabs (MiniMapModules_NoDetail) and generated asset. That scene is not added to the build.
        /// </summary>
        public static string BuildMiniMap(bool keepOpen, int previewSeed = 1, bool stoneDetail = true)
        {
            miniScenePath = stoneDetail ? MiniScenePath : MiniNoDetailScenePath;
            miniGeneratedPath = stoneDetail ? MiniGeneratedPath : Root + "/CryptMiniMap_NoDetail_Generated.asset";
            miniModulesFolder = stoneDetail ? MiniModulesFolder : Root + "/MiniMapModules_NoDetail";
            // neither map has the 1 Dec stone material pass (relief, cracks, wear, moss, study props re-toned)
            mStoneLookOff = true;
            // the main map (owner, 2 Dec 2026): the new form only on stone walls, the demo's own light and material;
            // the comparison scene keeps the 1 Dec iteration's forms and light without the stone material pass
            masonryWallsOnly = stoneDetail;
            float wg = MiniWarmGain, wr = MiniWarmReach, cg = MiniCoolGain, hg = MiniHighGain, hr = MiniHighReach;
            if (stoneDetail) { MiniWarmGain = 1f; MiniWarmReach = 1f; MiniCoolGain = 1f; MiniHighGain = 1f; MiniHighReach = 1f; }
            // the stone detail pass (CryptStoneDetail) is off in both
            try { return BuildMiniMapAt(keepOpen, previewSeed, false); }
            finally
            {
                miniScenePath = MiniScenePath; miniGeneratedPath = MiniGeneratedPath; miniModulesFolder = MiniModulesFolder;
                mStoneLookOff = false;
                masonryWallsOnly = false;
                MiniWarmGain = wg; MiniWarmReach = wr; MiniCoolGain = cg; MiniHighGain = hg; MiniHighReach = hr;
            }
        }

        private static string BuildMiniMapAt(bool keepOpen, int previewSeed, bool stoneDetail)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Leave Play mode first.";
            if (Shader.Find("DakaDaka/Crypt Demo/Faceted Surface") == null) return "The demo shader is not imported yet.";
            Scene previous = SceneManager.GetActiveScene();
            Scene old = SceneManager.GetSceneByPath(miniScenePath);
            if (old.IsValid() && old.isLoaded)
            {
                if (SceneManager.sceneCount == 1) return "The mini-map scene is the only open scene; open another scene first.";
                EditorSceneManager.CloseScene(old, true);
            }

            // the raid look (MiniMapRaidLook.cs) dresses the same modules in the raid's materials, flat
            raidStyle = miniRaidLook;
            // the crypt environment style (Docs/Art/ENVIRONMENT_STYLE.md, owner 1 Dec 2026): masonry forms in the demo's look
            masonryStyle = !miniRaidLook;
            masonryUrpLook = false;
            MResetRandom();
            currentMat = 0;
            rng = new System.Random(20261130);
            generated = new List<UnityEngine.Object>();
            solids = new List<Solid>();
            miniFogMat = null;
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

                // generated assets: everything a prefab references must be an asset before the prefab is saved
                if (AssetDatabase.LoadMainAssetAtPath(miniGeneratedPath) != null) AssetDatabase.DeleteAsset(miniGeneratedPath);
                if (!AssetDatabase.IsValidFolder(miniModulesFolder)) AssetDatabase.CreateFolder(Root, Path.GetFileName(miniModulesFolder));
                stoneMat = MakeMaterial("CryptMiniMap_Stone", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/ProcessionalStandard.png"), 0.40f);
                if (stoneDetail) MStoneDetailOn(stoneMat);
                castMat = MakeMaterial("CryptMiniMap_Cast", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/Cast/CastPalette.png"), 0.40f);
                handsMat = MakeMaterial("CryptMiniMap_Hands", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/ProcessionalStandard.png"), 0.145f);
                if (miniRaidLook)
                {
                    // props and casts in their own colours under URP light, as the raid's placeholder props
                    stoneMat = RaidVertexMaterial("CryptMiniMap_Raid_Props", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/ProcessionalStandard.png"));
                    castMat = RaidVertexMaterial("CryptMiniMap_Raid_Cast", AssetDatabase.LoadAssetAtPath<Texture>(Study + "/Cast/CastPalette.png"));
                }
                var portalMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "CryptMiniMap_Portal" };
                portalMat.SetColor("_BaseColor", new Color(0.35f, 0.85f, 0.95f, 1f));
                AssetDatabase.CreateAsset(stoneMat, miniGeneratedPath);
                miniContainer = stoneMat;
                AssetDatabase.AddObjectToAsset(castMat, stoneMat);
                AssetDatabase.AddObjectToAsset(handsMat, stoneMat);
                AssetDatabase.AddObjectToAsset(portalMat, stoneMat);
                if (miniRaidLook)
                {
                    string missing = RaidArchMaterials(stoneMat);
                    if (missing != null) return missing;
                }
                var layout = ScriptableObject.CreateInstance<DungeonLayoutData>();
                layout.name = "CryptMiniMap_Layout";
                layout.levelName = "Crypt";
                layout.gridWidth = 96; layout.gridHeight = 96; layout.cellSize = 1; layout.origin = new Vector3(-16f, 0f, -16f);
                AssetDatabase.AddObjectToAsset(layout, stoneMat);
                GameObject enemyVisual = BuildSentryPrefab();

                RenderSettings.skybox = null;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.10f, 0.12f, 0.15f);
                RenderSettings.fog = false;
                RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
                RenderSettings.reflectionIntensity = 0f;
                if (miniRaidLook) RaidEnvironment(null);

                miniKit = LoadKit();
                PersistAllGenerated();

                // ---- modules: probe the doorways, then bake the prefab
                var baked = new List<MiniMapModuleData>();
                for (int i = 0; i < MiniCatalog.Length; i++)
                {
                    int usable = ProbeSockets(i, config);
                    MiniMapModuleData data = BakeModule(i, usable, out int tris);
                    baked.Add(data);
                    report.Append(" " + MiniCatalog[i].id + ": " + tris + " tris, doorways " + SocketList(usable) + (probeWhy.Length > 0 ? " (closed" + probeWhy + ")" : "") + ";");
                }
                BuildPlugPrefabs();
                PersistAllGenerated();

                // ---- the raid's managers and player
                var master = new GameObject("Game_Master");
                var authority = master.AddComponent<LocalCombatAuthority>();
                SetRef(authority, "config", config);
                master.AddComponent<HudController>();
                master.AddComponent<ResultScreenController>();
                master.AddComponent<FeedbackDirector>();
                PlayerRig rig = BuildPlayer(config, new Vector3(0f, 0.1f, 0f), out Camera camera);
                if (miniRaidLook) RaidEnvironment(camera);   // the raid's own arms are built at run start, as in the raid
                if (miniRaidLook) new GameObject("Light_Budget").AddComponent<CryptLightBudget>();   // URP draws 32 additional lights in view
                if (miniRaidLook && raidDustMat != null)
                {
                    // dust in the air around the camera, lit by the lamps
                    var dust = new GameObject("Dust_Motes");
                    CryptRaidDust.Configure(dust.AddComponent<ParticleSystem>(), raidDustMat);
                    dust.AddComponent<CryptRaidDust>();
                }
                else BuildFirstPerson(camera, rig);
                var camData = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(camera);
                if (camData != null) camData.requiresDepthTexture = true; // soft fog particles where they meet the floor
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

                // ---- exit portal: the raid's own extraction interactable; the assembler moves it to the vault's portal
                var portal = GameObject.CreatePrimitive(PrimitiveType.Quad);
                portal.name = "Gate_Portal";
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

                // ---- lamps: the streamer hands the shader the nearest of the assembled map's lamps
                // (the raid look lights with URP lamps baked into the modules: no shader lamps, no extra fills)
                CryptDemoLamps lamps = null;
                CryptMiniMapLamps stream = null;
                if (!miniRaidLook)
                {
                    var lampsGo = new GameObject("Lamps");
                    lamps = lampsGo.AddComponent<CryptDemoLamps>();
                    stream = lampsGo.AddComponent<CryptMiniMapLamps>();
                }

                // ---- the assembler: chest loot and materials of the raid's first Ashen Halls chest
                var raidLayout = AssetDatabase.LoadAssetAtPath<DungeonLayoutData>(Data + "/DungeonLayout_AshenHalls.asset");
                var asm = new GameObject("MiniMap_Assembler").AddComponent<MiniMapAssembler>();
                asm.modules = baked.ToArray();
                asm.plugWall = AssetDatabase.LoadAssetAtPath<GameObject>(MiniPlugPath("Plug_Wall"));
                asm.plugRubble = AssetDatabase.LoadAssetAtPath<GameObject>(MiniPlugPath("Plug_Rubble"));
                asm.plugDoor = AssetDatabase.LoadAssetAtPath<GameObject>(MiniPlugPath("Plug_Door"));
                asm.director = director;
                asm.config = config;
                asm.layoutTemplate = layout;
                asm.chestTemplate = raidLayout != null && raidLayout.chestSpawns != null && raidLayout.chestSpawns.Count > 0 ? raidLayout.chestSpawns[0] : null;
                // low-poly chests of every kind (owner, 30 Nov 2026): models, and one loot table per kind
                asm.chestVisuals = miniRaidLook ? null : CryptChestVisuals.Ensure();   // the raid look keeps the raid's chests
                asm.supplyTable = AssetDatabase.LoadAssetAtPath<LootTable>(Data + "/Loot_SupplyChest.asset");
                asm.emberTable = AssetDatabase.LoadAssetAtPath<LootTable>(Data + "/Loot_EmberChest.asset");
                asm.sealedTable = AssetDatabase.LoadAssetAtPath<LootTable>(Data + "/Loot_SealedChest.asset");
                asm.jewelerTable = AssetDatabase.LoadAssetAtPath<LootTable>(Data + "/Loot_JewelerCache.asset");
                asm.servitor = servitor;
                asm.servitorVisual = enemyVisual;
                asm.archer = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_HollowBowman.asset");
                asm.archerVisual = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_Archer.prefab");
                asm.bellKeeper = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_BellKeeper.asset");
                asm.bellKeeperVisual = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_BellKeeper.prefab");
                asm.emberKeeper = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_EmberKeeper.asset");
                asm.emberKeeperVisual = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_EmberKeeper.prefab");
                asm.templeWidow = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_TempleWidow.asset");
                asm.templeWidowVisual = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_TempleWidow.prefab");
                asm.skeletonAxeman = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_SkeletonAxeman.asset");
                asm.skeletonAxemanVisual = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_SkeletonAxeman.prefab");
                asm.boss = AssetDatabase.LoadAssetAtPath<EnemyData>(KnightDataPath);
                asm.bossVisual = AssetDatabase.LoadAssetAtPath<GameObject>(KnightPrefabPath);
                asm.playerRig = rig.transform;
                asm.exitPortal = portal.transform;
                asm.lamps = lamps;
                asm.stream = stream;

                // ---- check a few seeds in the editor (plan, placement, doors, navigation), then keep the scene empty
                foreach (int s in new[] { previewSeed, previewSeed + 1, previewSeed + 2 })
                {
                    report.Append("\n  " + asm.Assemble(s, false));
                    asm.Clear();
                }

                EditorUtility.SetDirty(layout);
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene, miniScenePath);
                report.Insert(0, "Built " + miniScenePath + " with " + baked.Count + " module prefabs.");
            }
            finally
            {
                masonryStyle = false;
                miniKit = null;
                miniContainer = null;
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            if (!keepOpen && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);
            return report.ToString();
        }

        private static string SocketList(int usable)
        {
            string[] side = { "S", "E", "N", "W" };
            var sb = new System.Text.StringBuilder();
            for (int s = 0; s < 8; s++) if ((usable & (1 << s)) != 0) sb.Append(side[s / 2]).Append(s % 2 == 0 ? "-" : "+").Append(' ');
            return sb.Length == 0 ? "none" : sb.ToString().TrimEnd();
        }

        private static MiniModule NewMiniModule(int index, Transform props, int openMask)
        {
            var m = new MiniModule { id = MiniCatalog[index].id, c = Vector3.zero, props = props };
            for (int s = 0; s < 8; s++) m.sockets[s] = (openMask & (1 << s)) != 0 ? Socket.Open : Socket.Wall;
            rng = new System.Random(20261130 + index * 7919); // the same module content in the probe and the bake
            return m;
        }

        private static System.Text.StringBuilder probeWhy;

        /// <summary>Builds a module with all eight doorways open and returns the bits of those a body can use.</summary>
        private static int ProbeSockets(int index, GameConfig config)
        {
            int solidsBefore = solids.Count, generatedBefore = generated.Count;
            var root = new GameObject("Probe_" + MiniCatalog[index].id);
            var props = new GameObject("Props");
            props.transform.SetParent(root.transform, false);
            MiniModule m = NewMiniModule(index, props.transform, 0xFF);
            MiniCatalog[index].build(m);
            Shell(m);
            int level = LayerMask.NameToLayer(GameConfig.LevelLayerName);
            var collision = new GameObject("Collision");
            collision.transform.SetParent(root.transform, false);
            for (int i = solidsBefore; i < solids.Count; i++)
            {
                var go = new GameObject(solids[i].name);
                go.transform.SetParent(collision.transform, false);
                go.transform.position = (solids[i].min + solids[i].max) * 0.5f;
                go.transform.localRotation = solids[i].rotation ?? Quaternion.identity;
                go.layer = level;
                go.AddComponent<BoxCollider>().size = solids[i].max - solids[i].min;
            }
            Physics.SyncTransforms();

            int mask = config.levelMask.value != 0 ? config.levelMask.value : LayerMask.GetMask(GameConfig.LevelLayerName);
            var grid = ScriptableObject.CreateInstance<NavGridData>();
            grid.width = 32; grid.height = 32; grid.cellSize = 1f; grid.origin = new Vector3(-16f, 0f, -16f);
            grid.mask = new string('.', 32 * 32);
            NavGridSurface.Bake(grid, collision.transform, mask);
            // the room's main floor: the largest joined set of cells on the entry plane
            var label = new int[32 * 32];
            int best = 0, bestSize = 0, next = 1;
            for (int c0 = 0; c0 < label.Length; c0++)
            {
                if (label[c0] != 0 || !grid.IsWalkable(c0 % 32, c0 / 32)) continue;
                int id = next++, size = 0;
                var q = new Queue<int>(); q.Enqueue(c0); label[c0] = id;
                while (q.Count > 0)
                {
                    int c = q.Dequeue(); int x = c % 32, y = c / 32;
                    if (Mathf.Abs(grid.surfaceHeights[c]) < 0.3f) size++;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy, n = ny * 32 + nx;
                            if ((dx == 0 && dy == 0) || nx < 0 || ny < 0 || nx >= 32 || ny >= 32 || label[n] != 0 || !grid.CanTraverse(x, y, nx, ny)) continue;
                            label[n] = id; q.Enqueue(n);
                        }
                }
                if (size > bestSize) { bestSize = size; best = id; }
            }
            int usable = 0;
            var hits = new Collider[16];
            probeWhy = new System.Text.StringBuilder();
            for (int s = 0; s < 8; s++)
            {
                Vector3 p = MiniModule.SocketLocal(s / 2, s % 2), outward = SideOut(s / 2);
                bool clear = true;
                string blocker = null;
                for (float d = 0.25f; d <= 2.26f && clear; d += 0.25f)
                {
                    Vector3 f = p - outward * d;
                    int n = Physics.OverlapCapsuleNonAlloc(f + Vector3.up * 0.45f, f + Vector3.up * 1.7f, 0.3f, hits, mask, QueryTriggerInteraction.Ignore);
                    for (int h = 0; h < n; h++) if (hits[h].transform.IsChildOf(collision.transform)) { clear = false; blocker = hits[h].name; }
                }
                Vector3 inner = p - outward * 2.5f;
                int cx = Mathf.FloorToInt(inner.x + 16f), cz = Mathf.FloorToInt(inner.z + 16f);
                bool joined = cx >= 0 && cz >= 0 && cx < 32 && cz < 32 && label[cz * 32 + cx] == best && grid.IsWalkable(cx, cz)
                              && Mathf.Abs(grid.surfaceHeights[cz * 32 + cx]) < 0.3f;
                if (clear && joined) usable |= 1 << s;
                // why a doorway is closed, for the build report
                else probeWhy.Append(' ').Append(SocketList(1 << s)).Append(':').Append(!clear ? blocker : "off the main floor");
            }

            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(grid);
            solids.RemoveRange(solidsBefore, solids.Count - solidsBefore);
            for (int i = generated.Count - 1; i >= generatedBefore; i--)
            {
                if (!AssetDatabase.Contains(generated[i])) UnityEngine.Object.DestroyImmediate(generated[i]);
                generated.RemoveAt(i);
            }
            return usable;
        }

        private static Mesh ModuleArchitecture(MiniModule m)
        {
            string name = "CryptMiniMap_" + m.id;
            if (!miniRaidLook) return m.g.ToMesh(name);

            // Share only identical corners. Preserve triangle order, material slots,
            // hard normals, tints and UV seams in every room and its shadow passes.
            Mesh mesh = MWeldedMesh(m.g, name);
            if (mesh.subMeshCount < RaidSlots) mesh.subMeshCount = RaidSlots;
            return mesh;
        }

        /// <summary>Builds a module with only its usable doorways open and saves it as a prefab with its passport.</summary>
        private static MiniMapModuleData BakeModule(int index, int usable, out int tris)
        {
            int solidsBefore = solids.Count;
            var root = new GameObject(MiniCatalog[index].id);
            var props = new GameObject("Props");
            props.transform.SetParent(root.transform, false);
            MiniModule m = NewMiniModule(index, props.transform, usable);
            m.solidStart = solidsBefore;
            raidFlames.Clear();   // the probe built this module too
            MiniCatalog[index].build(m);
            if (!miniRaidLook) MiniFogs(m);
            Shell(m);
            if (miniRaidLook) BakeGuideLamps(m);
            Mesh mesh = ModuleArchitecture(m);
            PersistGenerated(mesh);
            tris = mesh.triangles.Length / 3;
            var arch = Prop(root.transform, "Architecture", mesh, stoneMat, Vector3.zero, Quaternion.identity);
            arch.transform.SetSiblingIndex(0);
            int level = LayerMask.NameToLayer(GameConfig.LevelLayerName);
            var collision = new GameObject("Collision");
            collision.transform.SetParent(root.transform, false);
            for (int i = solidsBefore; i < solids.Count; i++)
            {
                var go = new GameObject(solids[i].name);
                go.transform.SetParent(collision.transform, false);
                go.transform.localPosition = (solids[i].min + solids[i].max) * 0.5f;
                go.transform.localRotation = solids[i].rotation ?? Quaternion.identity;
                go.layer = level;
                go.AddComponent<BoxCollider>().size = solids[i].max - solids[i].min;
            }
            solids.RemoveRange(solidsBefore, solids.Count - solidsBefore);
            if (miniRaidLook)
            {
                // The raid has FloorMist instead of fog particles.
                RaidModule(root, m);
                tris += m.vessels.Bake(root, stoneMat, null);
            }
            else
            {
                if (miniFogMat == null) miniFogMat = MiniFogMaterial(miniContainer);
                MiniFogBanks(root.transform, new[] { m }, miniFogMat);
            }

            var data = root.AddComponent<MiniMapModuleData>();
            data.moduleId = m.id;
            data.role = MiniCatalog[index].role;
            data.usableSockets = usable;
            data.wallHeight = m.wallHeight;
            data.lamps = m.lamps.ToArray();
            data.pools = m.pools.ToArray();
            data.shafts = m.shafts.ToArray();
            var posts = new List<MiniMapModuleData.Post>();
            foreach (var p in m.posts) posts.Add(new MiniMapModuleData.Post { position = p.p, yaw = p.yaw, name = p.n, boss = p.boss });
            data.posts = posts.ToArray();
            data.chests = m.chests.ToArray();
            data.hasStart = !float.IsNaN(m.start.x); if (data.hasStart) data.start = m.start;
            data.hasExit = !float.IsNaN(m.exit.x); if (data.hasExit) { data.exit = m.exit; data.exitYaw = m.exitYaw; }

            if (miniRaidLook) RaidModuleDefinition(root, data);   // the raid's room passport (MiniMapRaidInstall.cs)
            PersistAllGenerated();
            string path = miniModulesFolder + "/" + m.id + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab.GetComponent<MiniMapModuleData>();
        }

        /// <summary>
        /// Assembles the map for <paramref name="seed"/> in the editor (nothing saved), takes stills of the start room,
        /// the exit room and the first door, and clears it again.
        /// </summary>
        public static string MiniCaptureSeed(int seed, string outDir, int width = 960, int height = 540)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Leave Play mode first.";
            Scene scene = SceneManager.GetSceneByPath(MiniScenePath);
            bool opened = false;
            if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(MiniScenePath, OpenSceneMode.Additive); opened = true; }
            MiniMapAssembler asm = null;
            CryptMiniMapLamps stream = null;
            foreach (GameObject r in scene.GetRootGameObjects())
            {
                if (asm == null) asm = r.GetComponentInChildren<MiniMapAssembler>();
                if (stream == null) stream = r.GetComponentInChildren<CryptMiniMapLamps>();
            }
            if (asm == null) return "No assembler in " + MiniScenePath;
            var report = new System.Text.StringBuilder(asm.Assemble(seed, false));
            try
            {
                foreach (var ps in asm.GetComponentsInChildren<ParticleSystem>()) ps.Simulate(20f, true, true, true);
                MiniMapPlan plan = asm.Plan;
                void Shot(string name, Vector3 pos, float yaw, float pitch)
                {
                    if (stream != null) stream.Select(pos + Vector3.up * 1.6f);
                    report.Append("\n" + Capture(Path.Combine(outDir, name + ".png"), width, height, pos, yaw, pitch, MiniScenePath));
                }
                if (plan != null)
                {
                    foreach (int cell in new[] { plan.startCell, plan.exitCell })
                    {
                        Vector3 c = plan.CellCentre(cell);
                        Shot("seed" + seed + "-cell" + cell + "-" + asm.modules[plan.cellModule[cell]].moduleId, c + new Vector3(-9f, 0.1f, -9f), 45f, -5f);
                    }
                    int shots = 0;
                    foreach (PlannedSocket s in plan.sockets)
                    {
                        if (s.fill != SocketFill.Door && s.fill != SocketFill.Open) continue;
                        Vector3 eye = s.position + s.intoA * 3.5f + Vector3.up * 0.1f;
                        float yaw = Mathf.Atan2(-s.intoA.x, -s.intoA.z) * Mathf.Rad2Deg;
                        Shot("seed" + seed + "-" + s.fill + (shots + 1), eye, yaw, 0f);
                        if (++shots >= 2) break;
                    }
                }
            }
            finally
            {
                asm.Clear();
                if (opened && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
            return report.ToString();
        }
    }
}
