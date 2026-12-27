using Emberdelve.Components;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

namespace Emberdelve.Authoring
{
    public interface IFloorImporter
    {
        BlobAssetReference<FloorDefinitions> Build(System.Action<Object> track);
    }

    public sealed class FloorCatalogBaker : Baker<SliceRoomAuthoring>
    {
        public override void Bake(SliceRoomAuthoring source)
        {
#if UNITY_EDITOR
            var types = UnityEditor.TypeCache.GetTypesDerivedFrom<IFloorImporter>();
            if (types.Count != 1) throw new System.InvalidOperationException("Floor importer required");
            var importer = (IFloorImporter)System.Activator.CreateInstance(types[0]);
            var definitions = importer.Build(asset => DependsOn(asset));
            AddBlobAsset(ref definitions,out _);
            var room = GetEntity(TransformUsageFlags.None);
            AddComponent(room,new FloorCatalog { Value = definitions });
            var templates = AddBuffer<RoomTemplate>(room);
            for (int i = 0; i < definitions.Value.Floors.Length; ++i)
            {
                ref var floor = ref definitions.Value.Floors[i];
                for (int j = 0; j < floor.Modules.Length; ++j)
                {
                    var template = CreateAdditionalEntity(TransformUsageFlags.ManualOverride);
                    AddComponent<Prefab>(template);
                    AddComponent(template,new RoomPlacement { Module = floor.Modules[j].Id, Floor = i+1, Cell = -1 });
                    AddComponent(template,LocalTransform.Identity);
                    AddComponent<LocalToWorld>(template);
                    AddBuffer<RoomLink>(template);
                    templates.Add(new RoomTemplate { Prefab = template });
                }
            }
#endif
        }
    }
}
