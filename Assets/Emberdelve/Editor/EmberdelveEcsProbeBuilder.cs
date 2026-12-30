#if UNITY_EDITOR
using System;
using System.IO;
using Emberdelve.App;
using Emberdelve.Authoring;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.EditorTools
{
    // One-time asset creation. Re-running never overwrites an authored scene.
    public static class EmberdelveEcsProbeBuilder
    {
        private const string Root = "Assets/Emberdelve/ECS/Scenes";
        public const string MainScene = Root + "/WorldProbe.unity";
        public const string ContentScene = Root + "/ProbeContent.unity";

        public static void Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("The Editor must be idle.");
            if (!AssetDatabase.IsValidFolder(Root))
                AssetDatabase.CreateFolder("Assets/Emberdelve/ECS", "Scenes");
            if (!File.Exists(ContentScene))
                WriteScene(ContentScene, () => new GameObject("Probe marker").AddComponent<BootstrapProbeAuthoring>());
            if (!File.Exists(MainScene))
            {
                var asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ContentScene);
                if (asset == null) throw new InvalidDataException(ContentScene);
                WriteScene(MainScene, () =>
                {
                    new GameObject("Verify worlds").AddComponent<EcsWorldProbe>();
                    var content = new GameObject("Probe content");
                    content.SetActive(false);
                    var scene = content.AddComponent<SubScene>();
                    scene.SceneAsset = asset;
                    scene.AutoLoadScene = true;
                    content.SetActive(true);
                });
            }
        }

        private static void WriteScene(string path, Action populate)
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                if (SceneManager.GetActiveScene() != scene && !SceneManager.SetActiveScene(scene))
                    throw new InvalidOperationException(path);
                populate();
                if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException(path);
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
