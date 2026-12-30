#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Filter = Unity.Physics.CollisionFilter;

namespace Emberdelve.EditorTools
{
    public static class EmberdelveEcsCollisionGate
    {
        private static readonly string[] Roots = { "Assets/Emberdelve", "Assets/DakaDakaCryptDemo/MiniMapModules_Raid" };

        public static void Run()
        {
            EcsProbeGates.RequireBatch();
            var args = Environment.GetCommandLineArgs();
            int output = Array.IndexOf(args, "-emberOut");
            if (output < 0) throw new InvalidOperationException("Missing suite output path");
            var inputs = GameTablesSceneBuilder.Discover();
            var audit = new Audit(inputs.OfType<GameConfig>().Single());
            audit.CheckFilters();
            var sources = AssetDatabase.FindAssets("t:Prefab", Roots).Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)).ToHashSet();
            foreach (var module in inputs.OfType<GameObject>())
                sources.Add(AssetDatabase.GetAssetPath(module));
            foreach (string path in sources.OrderBy(p => p, StringComparer.Ordinal))
                audit.Inspect(path, AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var scenes = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Emberdelve/Scenes" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            foreach (string path in scenes)
            {
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    foreach (var root in scene.GetRootGameObjects()) audit.Inspect(path, root);
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            audit.Report(args[output + 1], sources.Count, scenes.Length);
        }

        private sealed class Audit
        {
            private readonly GameConfig _config;
            private readonly List<string> _rows = new() { "source\tobject\tcomponent\tlegacy\tecs\ttrigger\ttriangles\tdynamic" };
            private readonly List<string> _errors = new();
            private int _colliders, _meshes, _dynamic, _pairs;
            private long _triangles;

            public Audit(GameConfig config) => _config = config;

            public void CheckFilters()
            {
                if (_config.hitMask.value != (_config.playerMask.value | _config.enemyMask.value) ||
                    _config.levelMask.value != LayerMask.GetMask(GameConfig.LevelLayerName) ||
                    _config.playerMask.value != LayerMask.GetMask(GameConfig.PlayerLayerName) ||
                    _config.enemyMask.value != LayerMask.GetMask(GameConfig.EnemyLayerName) ||
                    _config.interactMask.value != LayerMask.GetMask(GameConfig.InteractLayerName, GameConfig.LootLayerName) ||
                    _config.projectileMask.value != LayerMask.GetMask(GameConfig.ProjectileLayerName))
                    _errors.Add("GameConfig masks disagree with project layers");
                var layers = Enum.GetValues(typeof(CollisionLayers)).Cast<CollisionLayers>()
                    .Where(layer => layer != CollisionLayers.None).ToArray();
                foreach (var a in layers)
                foreach (var b in layers)
                {
                    var first = CollisionMatrix.For(a);
                    var second = CollisionMatrix.For(b);
                    bool requested = (first.CollidesWith & (uint)b) != 0;
                    if (first.BelongsTo != (uint)a || first.CollidesWith == 0 ||
                        requested != Filter.IsCollisionEnabled(first, second))
                        _errors.Add($"Invalid or asymmetric pair {a}/{b}");
                    _pairs++;
                }
            }

            private CollisionLayers Resolve(Collider collider)
            {
                int bit = 1 << collider.gameObject.layer;
                if ((_config.hitMask.value & bit) != 0)
                    return collider.GetComponentInParent<ICombatant>(true)?.HeadCollider == collider
                        ? CollisionLayers.Hitbox : CollisionLayers.Body;
                if ((_config.interactMask.value & bit) != 0) return CollisionLayers.Interact;
                if ((_config.projectileMask.value & bit) != 0) return CollisionLayers.Projectile;
                if ((_config.levelMask.value & bit) != 0) return CollisionLayers.World;
                // The assembler reads this shape only for containment. Keep it out of aim queries
                // and solid geometry. Ignore Raycast by itself never implies interaction.
                if (collider is BoxCollider && collider.isTrigger && collider.gameObject.layer == LayerMask.NameToLayer("Ignore Raycast") &&
                    collider.GetComponentInParent<DungeonDoorInteractable>(true) is { } door)
                {
                    using var data = new SerializedObject(door);
                    if (data.FindProperty("secretRoomVolume")?.objectReferenceValue == collider)
                        return CollisionLayers.Interact;
                }
                return CollisionLayers.None;
            }

            private static string PathOf(Transform t) =>
                (t.parent ? PathOf(t.parent) + "/" : "") + t.name + "[" + t.GetSiblingIndex() + "]";

            public void Inspect(string path, GameObject root)
            {
                if (!root) throw new InvalidDataException("Could not load " + path);
                foreach (var body in root.GetComponentsInChildren<Rigidbody>(true))
                {
                    if (body.isKinematic) continue;
                    _dynamic++;
                    _rows.Add($"{path}\t{PathOf(body.transform)}\tRigidbody\t\t\t\t\ttrue");
                    _errors.Add($"Review dynamic body {path} {PathOf(body.transform)}");
                }
                foreach (var col in root.GetComponentsInChildren<Collider>(true))
                {
                    _colliders++;
                    var layer = Resolve(col);
                    string at = PathOf(col.transform);
                    string legacy = LayerMask.LayerToName(col.gameObject.layer);
                    if (layer == CollisionLayers.None) _errors.Add($"Unmapped {path} {at} ({legacy})");
                    string count = "";
                    if (col is MeshCollider mesh && !mesh.convex)
                    {
                        _meshes++;
                        var geometry = mesh.sharedMesh;
                        long tris = 0;
                        if (geometry)
                            for (int i = 0; i < geometry.subMeshCount; i++)
                                if (geometry.GetTopology(i) == MeshTopology.Triangles)
                                    tris += geometry.GetIndexCount(i) / 3;
                        if (tris == 0) _errors.Add($"No triangles {path} {at}");
                        count = tris.ToString();
                        _triangles += tris;
                    }
                    _rows.Add($"{path}\t{at}\t{col.GetType().Name}\t{legacy}\t{layer}\t{col.isTrigger}\t{count}\t");
                }
            }

            public void Report(string output, int prefabs, int scenes)
            {
                File.WriteAllLines(Path.Combine(output, "ecs-colliders.tsv"), _rows);
                if (prefabs == 0 || scenes == 0 || _colliders == 0) _errors.Add("Empty collider audit");
                Debug.Log($"[EcsCollision] prefabs={prefabs} scenes={scenes} colliders={_colliders} " +
                          $"nonconvex={_meshes} triangles={_triangles} dynamic={_dynamic} errors={_errors.Count}");
                foreach (var error in _errors.Take(10)) Debug.LogError("[EcsCollision] " + error);
                EcsProbeGates.Report("EcsCollision", _errors.Count == 0, _colliders + _pairs + 1);
            }
        }
    }
}
#endif
