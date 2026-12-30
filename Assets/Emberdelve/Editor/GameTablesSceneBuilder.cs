#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.Authoring;
using Emberdelve.Feedback;
using Emberdelve.Level;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    public static class GameTablesSceneBuilder
    {
        public const string ScenePath = "Assets/Emberdelve/ECS/Scenes/GameTables.unity";
        internal static readonly Type[] Sources =
        {
            typeof(Emberdelve.Level.DungeonLayoutData),
            typeof(Emberdelve.Level.DungeonModuleCatalog),
            typeof(Emberdelve.Items.ItemCatalog),
            typeof(Emberdelve.Items.ItemVisualCatalog),
            typeof(Emberdelve.Data.AffixDefinition),
            typeof(Emberdelve.Data.AttributeCurveProfile),
            typeof(Emberdelve.Data.CharacterClassData),
            typeof(Emberdelve.Data.EnemyData),
            typeof(Emberdelve.Data.HitLocationTable),
            typeof(Emberdelve.Data.ItemData),
            typeof(Emberdelve.Data.LootTable),
            typeof(Emberdelve.Data.SkillData),
            typeof(Emberdelve.Data.SkillPool),
            typeof(Emberdelve.Data.SwingPatternData),
            typeof(Emberdelve.Data.WeaponData),
            typeof(Emberdelve.Core.GameConfig),
            typeof(Emberdelve.Core.NavGridData),
        };

        // Search only while authoring. A worker baking the scene always consumes its serialized inputs.
        internal static Object[] Discover()
        {
            var assets = new HashSet<Object>();
            foreach (var type in Sources)
            {
                var guids = AssetDatabase.FindAssets("t:" + type.Name, new[] { "Assets/Emberdelve" });
                if (guids.Length == 0) throw new InvalidDataException("No sources for " + type.Name);
                foreach (string guid in guids)
                    assets.Add(AssetDatabase.LoadAssetAtPath(AssetDatabase.GUIDToAssetPath(guid), type));
            }
            foreach (var catalog in assets.OfType<DungeonModuleCatalog>().ToArray())
                foreach (var module in catalog.Modules)
                    assets.Add(module.gameObject);

            assets.Add(Resources.Load<TextAsset>("Emberdelve/WeaponContactPaths"));
            foreach (WorldSound cue in Enum.GetValues(typeof(WorldSound)))
                for (int i = 0; i < GameSoundBank.VariantCount(cue); i++)
                {
                    var clip = GameSoundBank.Get(cue, i);
                    if (!clip) throw new InvalidDataException($"Missing clip {cue} variant {i}");
                    assets.Add(clip);
                }
            if (assets.Any(asset => !asset)) throw new InvalidDataException("Unresolved asset in tables");
            return assets.OrderBy(AssetIdentity.Key, StringComparer.Ordinal).ToArray();
        }

        [MenuItem("Emberdelve/ECS/Rebuild game tables SubScene")]
        public static void Rebuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                SceneManager.GetSceneByPath(ScenePath).isLoaded)
                throw new InvalidOperationException("Close the game tables SubScene and wait for an idle Editor.");
            var inputs = Discover();
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                if (SceneManager.GetActiveScene() != scene && !SceneManager.SetActiveScene(scene))
                    throw new InvalidOperationException(ScenePath);
                var tables = new GameObject("Game tables").AddComponent<GameTablesAuthoring>();
                tables.Sources = inputs;
                if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException(ScenePath);
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
#endif
