#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using DakaDaka.CryptDemo;
using Emberdelve.Authoring;
using Emberdelve.Components;
using Emberdelve.Level;
using Emberdelve.Rules;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    internal sealed partial class FloorCatalogImporter : IFloorImporter
    {
        public BlobAssetReference<FloorDefinitions> Build(Action<Object> track)
        {
            var layout = AssetDatabase.LoadAssetAtPath<DungeonLayoutData>("Assets/Emberdelve/Data/DungeonLayout_AshenHalls.asset");
            if (!layout) throw new InvalidOperationException("Floor layout is missing");
            track(layout);
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<FloorDefinitions>();
            var floors = builder.Allocate(ref root.Floors,3);
            int first = 0;
            for (int i = 0; i < floors.Length; ++i)
            {
                var path = "Assets/Emberdelve/Resources/" + RoyaleFloorCatalogs.ResourceFor(i+1) + ".asset";
                var source = AssetDatabase.LoadAssetAtPath<DungeonModuleCatalog>(path);
                if (!source || source.Modules.Length == 0) throw new InvalidOperationException(path);
                track(source);
                ref var spec = ref floors[i];
                spec.FirstTemplate = first;
                spec.Mini = MiniMapRaidPlan.IsMiniMapCatalog(source.Modules);
                spec.Size = spec.Mini ? MiniMapPlanner.ModuleSize : DungeonModulePlan.ModuleWidthCells * layout.CellSize;
                spec.Offset = spec.Mini ? 0 : spec.Size * .5f;
                var modules = builder.Allocate(ref spec.Modules,source.Modules.Length);
                var posts = new List<MonsterPost>();
                var names = new HashSet<string>(StringComparer.Ordinal);
                var keys = new HashSet<uint>();
                uint hash = 2166136261, content = (uint)spec.Size;
                void Add(int b) => hash = unchecked((hash ^ (byte)b) * 16777619);
                for (int j = 0; j < modules.Length; ++j)
                {
                    var sourceRoom = source.Modules[j];
                    if (!sourceRoom || !names.Add(sourceRoom.ModuleId) || !sourceRoom.HasValidSockets(out _) ||
                        sourceRoom.WidthCells != DungeonModulePlan.ModuleWidthCells || sourceRoom.HeightCells != DungeonModulePlan.ModuleHeightCells)
                        throw new InvalidOperationException(path + " invalid module " + j);
                    track(sourceRoom);
                    var mini = sourceRoom.GetComponent<MiniMapModuleData>();
                    if (spec.Mini != (mini != null)) throw new InvalidOperationException("Mixed module formats in " + path);
                    if (mini) track(mini);
                    var rule = new ModuleRule
                    {
                        Id = AssetIdentity.Number(AssetIdentity.Key(sourceRoom)), Kind = (int)sourceRoom.Kind,
                        Sides = (int)sourceRoom.AvailableSockets, Role = mini ? (int)mini.role : 0,
                        Sockets = mini ? mini.usableSockets : 0, Library = mini && mini.moduleId == "Library",
                        AmbushCorner = mini && CryptPostPlan.Corner(mini.moduleId)
                    };
                    if (!keys.Add(rule.Id)) throw new InvalidOperationException("Module key collision in " + path);
                    modules[j] = rule;
                    // Reproduce the original wire catalog byte order. Include connection metadata separately.
                    byte[] id = Encoding.UTF8.GetBytes(sourceRoom.ModuleId);
                    Add(id.Length); Add(id.Length >> 8);
                    foreach (byte value in id) Add(value);
                    Add(rule.Kind); Add(rule.Sides);
                    Add(sourceRoom.WidthCells); Add(sourceRoom.WidthCells >> 8);
                    Add(sourceRoom.HeightCells); Add(sourceRoom.HeightCells >> 8);
                    content = FloorPlanCodec.Mix(content,rule.Id);
                    content = FloorPlanCodec.Mix(content,(uint)rule.Sockets);
                    content = FloorPlanCodec.Mix(content,(uint)rule.Role);
                    content = FloorPlanCodec.Mix(content,rule.Library ? 1u : 0u);
                    if (!mini) continue;
                    content = FloorPlanCodec.Mix(content,rule.AmbushCorner ? 1u : 0u);
                    content = FloorPlanCodec.Mix(content,(uint)mini.posts.Length);
                    foreach (var post in mini.posts)
                    {
                        posts.Add(new MonsterPost { Module = j, Position = post.position, Yaw = post.yaw, Boss = post.boss });
                        content = FloorPlanCodec.Mix(content,Unity.Mathematics.math.asuint(post.position.x));
                        content = FloorPlanCodec.Mix(content,Unity.Mathematics.math.asuint(post.position.y));
                        content = FloorPlanCodec.Mix(content,Unity.Mathematics.math.asuint(post.position.z));
                        content = FloorPlanCodec.Mix(content,Unity.Mathematics.math.asuint(post.yaw));
                        content = FloorPlanCodec.Mix(content,post.boss ? 1u : 0u);
                    }
                }
                var authored = builder.Allocate(ref spec.Posts,posts.Count);
                for (int j = 0; j < posts.Count; ++j) authored[j] = posts[j];
                spec.CatalogHash = hash;
                spec.ContentHash = content;
                first += modules.Length;
            }
            return builder.CreateBlobAssetReference<FloorDefinitions>(Allocator.Persistent);
        }
    }
}
#endif
