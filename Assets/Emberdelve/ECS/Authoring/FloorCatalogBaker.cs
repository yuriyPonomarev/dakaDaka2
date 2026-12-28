using Emberdelve.Components;
using Unity.Entities;
using Unity.Transforms;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;

namespace Emberdelve.Authoring
{
    public interface IFloorImporter
    {
        RoomTerrain Terrain(int floor, int module, System.Action<Object> track);
        EnemyProfile Enemy(Rules.CryptPostPlan.Kind kind, System.Action<Object> track);
        RaidSettings Raid(System.Action<Object> track);
        BlobAssetReference<FloorDefinitions> Build(System.Action<Object> track);
    }

    public sealed class FloorCatalogBaker : Baker<SliceRoomAuthoring>
    {
        private BlobAssetReference<Unity.Physics.Collider> Shape(float3 size, float3 offset = default)
        {
            var shape = Unity.Physics.BoxCollider.Create(new BoxGeometry
            { Size = size, Center = offset, Orientation = quaternion.identity, BevelRadius = 0 },
                CollisionMatrix.For(CollisionLayers.World));
            AddBlobAsset(ref shape,out _);
            return shape;
        }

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
            if (source.Dungeon)
            {
                // The profiles come from editor adapters discovered by reflection.
                // Their assembly is outside the baker's automatic version tracking.
                DependsOn(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.MonoScript>(
                    "Assets/Emberdelve/Editor/FloorTerrainImporter.cs"));
                DependsOn(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.MonoScript>(
                    "Assets/Emberdelve/Editor/CombatProfileImporter.cs"));
                AddComponent(room,importer.Raid(asset => DependsOn(asset)));
                AddComponent<RaidState>(room);
                AddComponent<RaidSeed>(room);
                AddComponent<RaidClock>(room);
                AddComponent<PopulationTarget>(room);
                AddComponent<FloorPhase>(room);
                AddBuffer<RosterEntry>(room);
                AddComponent<ZoneState>(room);
                AddComponent<FloorTransit>(room);
                AddComponent<DescentPortal>(room);
                AddComponent<ExtractionPoint>(room);
                AddBuffer<GroupHold>(room);
                var monsters = AddBuffer<EnemyProfile>(room);
                for (int i = 1; i <= (int)Rules.CryptPostPlan.Kind.Knight; ++i)
                {
                    var monster = importer.Enemy((Rules.CryptPostPlan.Kind)i,asset => DependsOn(asset));
                    AddBlobAsset(ref monster.Kit,out _);
                    monsters.Add(monster);
                }
                AddComponent(room,new FloorShapes
                {
                    Door = Shape(new float3(1.86f,2.38f,.16f)),
                    Jamb = Shape(new float3(.16f,2.38f,.18f),new float3(-.86f,0,0)),
                    // Plug_Wall's pivot lies on the seam. The masonry projects 0.47 m into the
                    // room and its authored box occupies [0, 0.5] along the local forward axis.
                    Wall = Shape(new float3(2,5,.5f),new float3(0,0,.25f)),
                    Closure = Shape(new float3(4,5,.5f),new float3(0,0,.25f)),
                    Barrel = Shape(new float3(.76f,1.22f,.76f)), Lamp = Shape(new float3(.24f,1.6f,.24f))
                });
            }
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
                    if (source.Dungeon)
                    {
                        var terrain = importer.Terrain(i+1,j,asset => DependsOn(asset));
                        AddBlobAsset(ref terrain.Surface,out _);
                        AddBlobAsset(ref terrain.Solid,out _);
                        AddComponent(template,terrain);
                        AddComponent<RoomVisibility>(template);
                    }
                    AddBuffer<RoomLink>(template);
                    templates.Add(new RoomTemplate { Prefab = template });
                }
            }
#endif
        }
    }
}
