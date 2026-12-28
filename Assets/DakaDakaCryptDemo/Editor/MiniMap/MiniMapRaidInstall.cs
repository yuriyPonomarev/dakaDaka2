using System.Collections.Generic;
using System.IO;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.Level;

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // The crypt mini-map's modules as the network raid's rooms (owner, 2 Dec 2026: "replace the raid's rooms"). The raid
        // look's module prefabs also carry the raid's room passport (DungeonModuleDefinition), so they can stand in the
        // raid's floor catalog; DungeonModulePlanner and DungeonModuleSceneAssembler see the MiniMapModuleData on them and
        // plan and build the floor through the mini-map (MiniMapRaidPlan, MiniMapAssembler.AssembleForRaid).
        // ===================================================================================================================
        private static CryptRoomDetails RaidRoomDetails()
        {
            var details = new CryptRoomDetails();
            details.bench = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Art/Generated/PrimitiveProps/PH_StoneBench.prefab");
            details.books = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Art/Generated/PrimitiveProps/PH_BookPile.prefab");
            details.prisoner = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Art/Generated/PrimitiveProps/PH_SkeletonSitting_Wall.prefab");
            details.statue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Art/Generated/PrimitiveProps/PH_RobedStatue.prefab");
            details.cage = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Art/Generated/PrimitiveProps/PH_Cage_Hanging.prefab");
            details.chains = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Art/Generated/PrimitiveProps/PH_Chains_Wall.prefab");
            details.skulls = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Art/Generated/PrimitiveProps/PH_SkullHeap_Small.prefab");
            details.iron = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Iron_Dark.mat");
            details.gold = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Loot_Coin.mat");
            details.wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Wood_Planks.mat");
            return details;
        }

        public const string RaidCatalogPath = "Assets/Emberdelve/Resources/Emberdelve/DungeonModuleCatalog.asset";
        public const string RaidScenePathModular = "Assets/Emberdelve/Scenes/Emberdelve_ModularCrypts.unity";

        /// <summary>Raid room kinds of the ten modules (start and exit fixed by role, the rest for room variety).</summary>
        private static DungeonModuleKind RaidKind(string id, MiniMapModuleData.Role role)
        {
            if (role == MiniMapModuleData.Role.Start) return DungeonModuleKind.Entry;
            if (role == MiniMapModuleData.Role.Exit) return DungeonModuleKind.Extraction;
            switch (id)
            {
                case "Corridors": return DungeonModuleKind.Passage;
                case "Chapel": case "Pyramid": return DungeonModuleKind.Shrine;
                case "Torture": case "Urns": return DungeonModuleKind.Ossuary;
                case "Prison": return DungeonModuleKind.Vault;
                default: return DungeonModuleKind.Hall;
            }
        }

        /// <summary>The raid's room passport on a raid-look module: kind, the sides with a usable doorway, sockets, closures, spawn.</summary>
        private static void RaidModuleDefinition(GameObject root, MiniMapModuleData data)
        {
            var def = root.AddComponent<DungeonModuleDefinition>();
            string[] names = { "South", "East", "North", "West" };   // the mini-map's side order (0 S, 1 E, 2 N, 3 W)
            DungeonModuleSockets[] flags = { DungeonModuleSockets.South, DungeonModuleSockets.East, DungeonModuleSockets.North, DungeonModuleSockets.West };
            Vector3[] outward = { Vector3.back, Vector3.right, Vector3.forward, Vector3.left };
            DungeonModuleSockets available = DungeonModuleSockets.None;
            var sockets = new Transform[4];
            for (int side = 0; side < 4; side++)
            {
                if ((data.usableSockets & (3 << (side * 2))) != 0) available |= flags[side];
                var socket = new GameObject("Socket_" + names[side]).transform;
                socket.SetParent(root.transform, false);
                socket.localPosition = outward[side] * (MiniMapPlanner.ModuleSize * 0.5f);
                sockets[side] = socket;
                // the mini-map closes its doorways with its own plugs; the raid's closure panels are empty markers
                new GameObject("Closure_" + names[side]).transform.SetParent(root.transform, false);
            }
            var spawn = new GameObject("PlayerSpawn").transform;
            spawn.SetParent(root.transform, false);
            spawn.localPosition = data.hasStart ? data.start : Vector3.up * 0.1f;
            var so = new SerializedObject(def);
            so.FindProperty("moduleId").stringValue = "minimap_" + data.moduleId.ToLowerInvariant();
            so.FindProperty("kind").enumValueIndex = (int)RaidKind(data.moduleId, data.role);
            so.FindProperty("availableSockets").intValue = (int)available;
            so.FindProperty("widthCells").intValue = DungeonModulePlan.ModuleWidthCells;    // the plan's logical footprint
            so.FindProperty("heightCells").intValue = DungeonModulePlan.ModuleHeightCells;
            so.FindProperty("southSocket").objectReferenceValue = sockets[0];
            so.FindProperty("eastSocket").objectReferenceValue = sockets[1];
            so.FindProperty("northSocket").objectReferenceValue = sockets[2];
            so.FindProperty("westSocket").objectReferenceValue = sockets[3];
            so.FindProperty("playerSpawnAnchor").objectReferenceValue = spawn;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("DakaDaka/Crypt Demo/Install Mini Map In Modular Crypts")]
        public static void InstallMiniMapInRaidMenu() { Debug.Log(InstallMiniMapInRaid()); }

        /// <summary>
        /// Puts the raid-look modules (build them first: Build Mini Map (Raid Look)) in the raid's floor catalog and the
        /// mini-map's raid-hosted assembler, light budget and dust in Emberdelve_ModularCrypts.
        /// </summary>
        public static string InstallMiniMapInRaid()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Leave Play mode first.";
            string folder = Root + "/MiniMapModules_Raid";
            var data = new List<MiniMapModuleData>();
            var defs = new List<DungeonModuleDefinition>();
            foreach (var entry in MiniCatalog)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/" + entry.id + ".prefab");
                MiniMapModuleData d = prefab != null ? prefab.GetComponent<MiniMapModuleData>() : null;
                DungeonModuleDefinition def = prefab != null ? prefab.GetComponent<DungeonModuleDefinition>() : null;
                if (d == null || def == null) return "Raid-look module " + entry.id + " is missing or has no room passport: build the raid look first.";
                if (!def.HasValidSockets(out string why)) return entry.id + ": " + why;
                data.Add(d); defs.Add(def);
            }
            var catalog = AssetDatabase.LoadAssetAtPath<DungeonModuleCatalog>(RaidCatalogPath);
            if (catalog == null) return "The raid's floor catalog is missing: " + RaidCatalogPath;
            var cso = new SerializedObject(catalog);
            SerializedProperty modules = cso.FindProperty("modules");
            modules.arraySize = defs.Count;
            for (int i = 0; i < defs.Count; i++) modules.GetArrayElementAtIndex(i).objectReferenceValue = defs[i];
            cso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);
            if (!DungeonModulePlanner.TryCreate(1, defs, out DungeonModulePlan probe, out string planReason)) return "The raid cannot plan the mini-map catalog: " + planReason;

            Scene scene = SceneManager.GetSceneByPath(RaidScenePathModular);
            bool opened = false;
            if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(RaidScenePathModular, OpenSceneMode.Additive); opened = true; }
            try
            {
                RunDirector director = null;
                var stale = new List<GameObject>();
                foreach (GameObject r in scene.GetRootGameObjects())
                {
                    if (director == null) director = r.GetComponentInChildren<RunDirector>(true);
                    if (r.name == "MiniMap_Raid_Host" || r.name == "Light_Budget" || r.name == "Dust_Motes") stale.Add(r);
                }
                foreach (GameObject r in stale) Object.DestroyImmediate(r);   // an earlier install
                if (director == null) return "Emberdelve_ModularCrypts has no RunDirector.";
                var config = AssetDatabase.LoadAssetAtPath<GameConfig>(Data + "/EmberdelveGameConfig.asset");
                var raidLayout = AssetDatabase.LoadAssetAtPath<DungeonLayoutData>(Data + "/DungeonLayout_AshenHalls.asset");

                var hostGo = new GameObject("MiniMap_Raid_Host");
                SceneManager.MoveGameObjectToScene(hostGo, scene);
                var asm = hostGo.AddComponent<MiniMapAssembler>();
                asm.raidHosted = true;
                asm.details = RaidRoomDetails();
                asm.modules = data.ToArray();
                asm.plugWall = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/Plug_Wall.prefab");
                asm.plugRubble = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/Plug_Rubble.prefab");
                asm.plugDoor = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/Plug_Door.prefab");
                asm.director = director;
                asm.config = config;
                asm.layoutTemplate = raidLayout;
                asm.chestTemplate = raidLayout != null && raidLayout.chestSpawns != null && raidLayout.chestSpawns.Count > 0 ? raidLayout.chestSpawns[0] : null;
                asm.supplyTable = AssetDatabase.LoadAssetAtPath<LootTable>(Data + "/Loot_SupplyChest.asset");
                asm.emberTable = AssetDatabase.LoadAssetAtPath<LootTable>(Data + "/Loot_EmberChest.asset");
                asm.sealedTable = AssetDatabase.LoadAssetAtPath<LootTable>(Data + "/Loot_SealedChest.asset");
                asm.jewelerTable = AssetDatabase.LoadAssetAtPath<LootTable>(Data + "/Loot_JewelerCache.asset");
                const string visuals = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/";
                asm.servitor = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_HollowServitor.asset");
                // the servitor has no model of its own: the skeleton axeman's body (the old mannequin skeletons are out of the game, owner 8 Dec 2026)
                asm.servitorVisual = AssetDatabase.LoadAssetAtPath<GameObject>(visuals + "EnemyVisual_" + EnemyData.SkeletonAxemanVisual + ".prefab");
                asm.archer = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_HollowBowman.asset");
                asm.archerVisual = AssetDatabase.LoadAssetAtPath<GameObject>(visuals + "EnemyVisual_Archer.prefab");
                asm.bellKeeper = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_BellKeeper.asset");
                asm.bellKeeperVisual = AssetDatabase.LoadAssetAtPath<GameObject>(visuals + "EnemyVisual_BellKeeper.prefab");
                asm.emberKeeper = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_EmberKeeper.asset");
                asm.emberKeeperVisual = AssetDatabase.LoadAssetAtPath<GameObject>(visuals + "EnemyVisual_EmberKeeper.prefab");
                asm.templeWidow = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_TempleWidow.asset");
                asm.templeWidowVisual = AssetDatabase.LoadAssetAtPath<GameObject>(visuals + "EnemyVisual_TempleWidow.prefab");
                asm.skeletonAxeman = AssetDatabase.LoadAssetAtPath<EnemyData>(Data + "/Enemy_SkeletonAxeman.asset");
                asm.skeletonAxemanVisual = AssetDatabase.LoadAssetAtPath<GameObject>(visuals + "EnemyVisual_SkeletonAxeman.prefab");
                // the Oathbroken Knight with its network visual (wire kind 9; the proxy drives OathbrokenKnightVisual)
                asm.boss = AssetDatabase.LoadAssetAtPath<EnemyData>(KnightDataPath);
                asm.bossVisual = AssetDatabase.LoadAssetAtPath<GameObject>(visuals + "EnemyVisual_OathbrokenKnight.prefab");

                var budget = new GameObject("Light_Budget");
                SceneManager.MoveGameObjectToScene(budget, scene);
                budget.AddComponent<CryptLightBudget>();
                Material dustMat = null;
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(Root + "/CryptMiniMap_RaidLook_Generated.asset"))
                    if (o is Material m && m.name == "CryptMiniMap_Raid_Dust") dustMat = m;
                if (dustMat != null)
                {
                    var dust = new GameObject("Dust_Motes");
                    SceneManager.MoveGameObjectToScene(dust, scene);
                    CryptRaidDust.Configure(dust.AddComponent<ParticleSystem>(), dustMat);
                    dust.AddComponent<CryptRaidDust>();
                }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                return "Installed the mini-map in " + RaidScenePathModular + ": catalog of " + defs.Count + " modules, probe plan seed 1 " + probe.LayoutHash +
                       " (start " + defs[probe.Placements[0].ModuleIndex].ModuleId + ", exit " + defs[probe.Placements[8].ModuleIndex].ModuleId + ").";
            }
            finally
            {
                if (opened && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
