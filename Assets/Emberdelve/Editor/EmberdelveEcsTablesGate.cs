#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Emberdelve.Authoring;
using Emberdelve.Components;
using Emberdelve.Core;
using Unity.Entities;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    // Test the real scene importer and WorldSetupSystem. Do not compare two in-memory builds.
    [InitializeOnLoad]
    public static class EmberdelveEcsTablesGate
    {
        private const string Pending = "Emberdelve.EcsTables.Pending";
        private static double _start;

        static EmberdelveEcsTablesGate()
        {
            if (Application.isBatchMode && SessionState.GetBool(Pending, false))
                EditorApplication.update += Poll;
        }

        public static void Run()
        {
            EcsProbeGates.RequireBatch();
            var scene = EditorSceneManager.OpenScene(GameTablesSceneBuilder.ScenePath);
            var tables = scene.GetRootGameObjects().Single().GetComponent<GameTablesAuthoring>();
            if (!tables.Sources.SequenceEqual(GameTablesSceneBuilder.Discover()))
                throw new InvalidDataException("Stale sources. Run Emberdelve/ECS/Rebuild game tables SubScene.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var content = new GameObject("Test game tables");
            content.SetActive(false);
            var sub = content.AddComponent<SubScene>();
            sub.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(GameTablesSceneBuilder.ScenePath);
            sub.AutoLoadScene = true;
            content.SetActive(true);
            _start = 0;
            SessionState.SetBool(Pending, true);
            EditorApplication.update += Poll;
            try { EditorApplication.EnterPlaymode(); }
            catch { Clear(); throw; }
        }

        private static void Clear()
        {
            EditorApplication.update -= Poll;
            SessionState.EraseBool(Pending);
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            try
            {
                if (_start == 0) _start = EditorApplication.timeSinceStartup;
                if (EditorApplication.timeSinceStartup - _start > 150)
                    throw new TimeoutException("Game tables did not stream. Check the SubScene import log.");
                var world = World.DefaultGameObjectInjectionWorld;
                if (world == null || !world.IsCreated) return;
                var manager = world.EntityManager;
                using var ready = manager.CreateEntityQuery(ComponentType.ReadOnly<MovementConfig>());
                if (ready.IsEmptyIgnoreFilter) return;
                Clear();
                int fields = CheckSchema();
                var inputs = GameTablesSceneBuilder.Discover();
                var importer = new LegacyTableImporter();
                importer.Read(inputs);
                importer.Verify(Read<MovementConfig>(manager).Value);
                importer.Verify(Read<CombatConfig>(manager).Value);
                importer.Verify(Read<LootConfig>(manager).Value);
                importer.Verify(Read<RaidConfig>(manager).Value);
                importer.Verify(Read<ItemCatalogRef>(manager).Value);
                importer.Verify(Read<WeaponCatalogRef>(manager).Value);
                importer.Verify(Read<SkillCatalogRef>(manager).Value);
                importer.Verify(Read<EnemyCatalogRef>(manager).Value);
                importer.Verify(Read<ModuleCatalogRef>(manager).Value);
                importer.Verify(Read<CueSoundMapRef>(manager).Value);
                var catalog = Read<ModuleCatalogRef>(manager).Value;
                ref var rooms = ref catalog.Value;
                Debug.Log($"[EcsTables] sources={inputs.Length} fields={fields} comparisons={importer.Checks} " +
                          $"rooms={rooms.Modules.Length} grids={rooms.RoomNavigation.Length}");
                EcsProbeGates.Report("EcsTables", true, importer.Checks + fields + 1);
            }
            catch (Exception ex)
            {
                Clear();
                Debug.LogError("[EcsTables] " + ex);
                EcsProbeGates.Report("EcsTables", false, 1);
            }
        }

        private static T Read<T>(EntityManager manager) where T : unmanaged, IComponentData
        {
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<T>());
            return manager.GetComponentData<T>(query.GetSingletonEntity());
        }

        private static int CheckSchema()
        {
            int fields = CheckFields(typeof(GameConfig), typeof(MovementBlob), typeof(CombatBlob),
                typeof(LootBlob), typeof(RaidBlob));
            foreach (var method in typeof(LegacyTableImporter).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (method.Name != "Copy") continue;
                var args = method.GetParameters();
                fields += CheckFields(args[1].ParameterType, args[0].ParameterType.GetElementType());
            }
            return fields;
        }

        private static int CheckFields(Type source, params Type[] targets)
        {
            int count = 0;
            foreach (var field in source.GetFields(BindingFlags.Instance | BindingFlags.DeclaredOnly |
                                                     BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.IsNotSerialized || field.IsInitOnly || !field.IsPublic &&
                    !field.IsDefined(typeof(SerializeField)) && !field.IsDefined(typeof(SerializeReference))) continue;
                if (targets.Count(t => t.GetField(field.Name) != null) != 1)
                    throw new InvalidDataException($"Missing or ambiguous field {source.Name}.{field.Name}");
                count++;
            }
            return count;
        }
    }
}
#endif
